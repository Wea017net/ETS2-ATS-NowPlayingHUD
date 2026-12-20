/*
 * Offline test for living together with other programs that hook Present.
 *   overlay_test.exe <overlay.dll|-> <frames> [framegen] <plugin.dll> [more plugins...]
 * Loads the overlay (e.g. Steam's gameoverlayrenderer64.dll) first, creates a device and a swap
 * chain like the game does, initialises the plugins in the given order and presents.
 * framegen: like NVIDIA's frame generation, another device on another thread presents while the
 * game keeps using its own device.
 * Exit code 0 = all frames presented. A hook loop ends in a stack overflow (0xC00000FD).
 */
#define COBJMACROS
#define CINTERFACE
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <d3d11.h>
#include <dxgi1_2.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "../nph_shared.h"

static const char *owner(const void *p)
{
    static char buf[4][MAX_PATH]; static int k;
    char *b = buf[k++ & 3]; HMODULE m = NULL;
    GetModuleHandleExA(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, (LPCSTR)p, &m);
    if (!m) return "(no module)";
    GetModuleFileNameA(m, b, MAX_PATH);
    char *s = strrchr(b, '\\');
    return s ? s + 1 : b;
}

static void show(const char *when, IDXGISwapChain *sc)
{
    void **vt = *(void ***)sc;
    static const int slots[] = { 8, 22 };
    for (int i = 0; i < 2; i++) {
        const unsigned char *f = vt[slots[i]];
        printf("[%s] slot %2d -> %s, code", when, slots[i], owner(f));
        for (int j = 0; j < 8; j++) printf(" %02x", f[j]);
        printf("\n");
    }
}

/* like the game: make a texture and a view of it */
static ID3D11Texture2D *make_texture(ID3D11Device *dev, const void *px, UINT w, UINT h)
{
    D3D11_TEXTURE2D_DESC d = { w, h, 1, 1, DXGI_FORMAT_B8G8R8A8_UNORM_SRGB, { 1, 0 }, D3D11_USAGE_DEFAULT, D3D11_BIND_SHADER_RESOURCE, 0, 0 };
    D3D11_SUBRESOURCE_DATA sd = { px, w * 4, 0 };
    ID3D11Texture2D *tex = NULL; ID3D11ShaderResourceView *srv = NULL;
    if (FAILED(ID3D11Device_CreateTexture2D(dev, &d, px ? &sd : NULL, &tex))) { printf("FAIL: CreateTexture2D\n"); exit(1); }
    if (FAILED(ID3D11Device_CreateShaderResourceView(dev, (ID3D11Resource *)tex, NULL, &srv))) { printf("FAIL: view\n"); exit(1); }
    return tex;
}

/* Frames must reach the placeholder. If the tray app is running its frames are used, otherwise ours. */
static NphHeader *g_hdr;
static int g_publish;
static void publish(void)
{
    if (!g_publish && g_hdr->producerTick && GetTickCount() - g_hdr->producerTick < 1000) return;
    g_publish = 1;
    memset((uint8_t *)g_hdr + NPH_HEADER_BYTES, 0x77, 64 * 16 * 4);
    g_hdr->frameWidth = 64; g_hdr->frameHeight = 16; g_hdr->frameStride = 64 * 4; g_hdr->frontIndex = 0;
    g_hdr->producerTick = GetTickCount() | 1;
    g_hdr->frameId++;
}
/* 1 = the placeholder was replaced by a frame */
static int shown(ID3D11Device *dev, ID3D11DeviceContext *ctx, ID3D11Texture2D *tex)
{
    D3D11_TEXTURE2D_DESC d; ID3D11Texture2D_GetDesc(tex, &d);
    d.Usage = D3D11_USAGE_STAGING; d.BindFlags = 0; d.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
    ID3D11Texture2D *st; D3D11_MAPPED_SUBRESOURCE ms;
    ID3D11Device_CreateTexture2D(dev, &d, NULL, &st);
    ID3D11DeviceContext_CopyResource(ctx, (ID3D11Resource *)st, (ID3D11Resource *)tex);
    ID3D11DeviceContext_Map(ctx, (ID3D11Resource *)st, 0, D3D11_MAP_READ, 0, &ms);
    int v = ((uint8_t *)ms.pData)[0] != 'N';
    ID3D11DeviceContext_Unmap(ctx, (ID3D11Resource *)st, 0);
    ID3D11Texture2D_Release(st);
    return v;
}

static LONG CALLBACK on_crash(EXCEPTION_POINTERS *e)
{
    if (e->ExceptionRecord->ExceptionCode == EXCEPTION_STACK_OVERFLOW) {
        static const char msg[] = "FAIL: stack overflow (hook loop)\r\n"; DWORD n;
        WriteFile(GetStdHandle(STD_OUTPUT_HANDLE), msg, sizeof msg - 1, &n, NULL);
        TerminateProcess(GetCurrentProcess(), 0xC00000FD);
    }
    return EXCEPTION_CONTINUE_SEARCH;
}

/* framegen: the presenting side */
static volatile LONG g_fgRun, g_fgFrames, g_fgFailed;
static DWORD WINAPI framegen(void *sc)
{
    while (g_fgRun) {
        if (FAILED(IDXGISwapChain_Present((IDXGISwapChain *)sc, 0, 0))) g_fgFailed = 1;
        InterlockedIncrement(&g_fgFrames);
        Sleep(2);
    }
    return 0;
}

int main(int argc, char **argv)
{
    int fg = argc > 4 && strcmp(argv[3], "framegen") == 0;
    if (fg) { for (int i = 3; i + 1 < argc; i++) argv[i] = argv[i + 1]; argc--; }
    if (argc < 4) { printf("usage: overlay_test <overlay.dll|-> <frames> [framegen] <plugin.dll> [more plugins...]\n"); return 1; }
    setvbuf(stdout, NULL, _IONBF, 0);
    AddVectoredExceptionHandler(1, on_crash);
    if (strcmp(argv[1], "-") != 0 && !LoadLibraryA(argv[1])) { printf("FAIL: overlay %lu\n", GetLastError()); return 1; }

    WNDCLASSA wc = { 0 }; wc.lpfnWndProc = DefWindowProcA; wc.lpszClassName = "nphoverlay"; RegisterClassA(&wc);
    HWND wnd = CreateWindowExA(0, "nphoverlay", "nph overlay test", WS_OVERLAPPEDWINDOW, 0, 0, 320, 240, NULL, NULL, NULL, NULL);
    DXGI_SWAP_CHAIN_DESC sd = { 0 };
    sd.BufferDesc.Width = 320; sd.BufferDesc.Height = 240; sd.BufferDesc.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
    sd.SampleDesc.Count = 1; sd.BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT; sd.OutputWindow = wnd; sd.Windowed = TRUE;
    sd.BufferCount = 2; sd.SwapEffect = DXGI_SWAP_EFFECT_FLIP_DISCARD;
    ID3D11Device *dev; ID3D11DeviceContext *ctx; IDXGISwapChain *sc;
    if (FAILED(D3D11CreateDeviceAndSwapChain(NULL, D3D_DRIVER_TYPE_HARDWARE, NULL, 0, NULL, 0, D3D11_SDK_VERSION, &sd, &sc, &dev, NULL, &ctx))) {
        printf("FAIL: device\n"); return 1;
    }
    IDXGISwapChain_Present(sc, 0, 0);
    show("game started", sc);
    HMODULE mods[8]; int n = 0;
    for (int i = 3; i < argc && n < 8; i++) { /* the game loads all plugins first, then initialises them */
        if (!(mods[n++] = LoadLibraryA(argv[i]))) { printf("FAIL: %s %lu\n", argv[i], GetLastError()); return 1; }
    }
    for (int i = 0; i < n; i++) {
        int (__stdcall *init)(unsigned, const void *) = (void *)GetProcAddress(mods[i], "scs_telemetry_init");
        if (!init) { printf("FAIL: no scs_telemetry_init\n"); return 1; }
        init(0, NULL);
        show(owner((void *)init), sc);
    }
    int frames = atoi(argv[2]);
    HANDLE map = CreateFileMappingW(INVALID_HANDLE_VALUE, NULL, PAGE_READWRITE, 0, NPH_MAP_BYTES, NPH_MAPPING_NAME);
    g_hdr = (NphHeader *)MapViewOfFile(map, FILE_MAP_ALL_ACCESS, 0, 0, NPH_MAP_BYTES);
    if (g_hdr->magic != NPH_MAGIC) { g_hdr->version = NPH_VERSION; g_hdr->magic = NPH_MAGIC; }
    static uint8_t px[64 * 16 * 4] = { 'N','P','H','U','D','T','X','1', 0, NPH_VERSION };

    /* round 1: as started; round 2: the game makes a new swap chain (display mode changed) */
    for (int round = 1; round <= 2; round++) {
        if (round == 2) {
            HWND wnd2 = CreateWindowExA(0, "nphoverlay", "nph overlay test 2", WS_OVERLAPPEDWINDOW, 0, 0, 320, 240, NULL, NULL, NULL, NULL);
            sd.OutputWindow = wnd2;
            if (FAILED(D3D11CreateDeviceAndSwapChain(NULL, D3D_DRIVER_TYPE_HARDWARE, NULL, 0, NULL, 0, D3D11_SDK_VERSION, &sd, &sc, &dev, NULL, &ctx))) {
                printf("FAIL: second device\n"); return 1;
            }
            show("second swap chain", sc);
        }
        /* with framegen the textures live on a device that never presents */
        ID3D11Device *presentDev = dev; ID3D11DeviceContext *presentCtx = ctx; HANDLE thread = NULL;
        if (fg) {
            if (FAILED(D3D11CreateDevice(NULL, D3D_DRIVER_TYPE_HARDWARE, NULL, 0, NULL, 0, D3D11_SDK_VERSION, &dev, NULL, &ctx))) { printf("FAIL: game device\n"); return 1; }
            g_fgRun = 1;
            thread = CreateThread(NULL, 0, framegen, sc, 0, NULL);
        }
        ID3D11Texture2D *early = make_texture(dev, px, 64, 16);  /* placeholder created with its pixels */
        ID3D11Texture2D *late = make_texture(dev, NULL, 64, 16); /* placeholder filled afterwards */
        ID3D11DeviceContext_UpdateSubresource(ctx, (ID3D11Resource *)late, 0, NULL, px, 64 * 4, 0);
        ID3D11Texture2D *busyTex = make_texture(dev, px + 16, 64, 8);
        for (int i = 0; i < frames; i++) {
            publish();
            ID3D11Texture2D_Release(make_texture(dev, px + 16, 8, 8));
            HRESULT hr = S_OK;
            if (fg) /* keep the game's own context busy at the same time */
                for (int k = 0; k < 300; k++) ID3D11DeviceContext_UpdateSubresource(ctx, (ID3D11Resource *)busyTex, 0, NULL, px, 64 * 4, 0);
            if (fg) ID3D11DeviceContext_Flush(ctx); else hr = IDXGISwapChain_Present(sc, 0, 0);
            if (g_fgFailed) hr = E_FAIL;
            if (FAILED(hr)) { printf("FAIL: Present 0x%08lx at frame %d\n", (unsigned long)hr, i); return 1; }
            MSG m; while (PeekMessageA(&m, NULL, 0, 0, PM_REMOVE)) DispatchMessageA(&m);
            Sleep(5);
        }
        if (fg) { g_fgRun = 0; WaitForSingleObject(thread, 5000); printf("frame generation presented %ld frames\n", g_fgFrames); }
        show("at the end", sc);
        int a = shown(dev, ctx, early), b = shown(dev, ctx, late);
        printf("%s: round %d, %d frames presented, HUD texture: created with pixels %s, filled later %s\n",
               a && b ? "OK" : "FAIL", round, frames, a ? "updated" : "NOT updated", b ? "updated" : "NOT updated");
        HRESULT lost = ID3D11Device_GetDeviceRemovedReason(dev);
        if (lost != S_OK) { printf("FAIL: device lost 0x%08lx\n", (unsigned long)lost); TerminateProcess(GetCurrentProcess(), 1); }
        if (!a || !b) TerminateProcess(GetCurrentProcess(), 1);
        dev = presentDev; ctx = presentCtx;
    }
    TerminateProcess(GetCurrentProcess(), 0);
}
