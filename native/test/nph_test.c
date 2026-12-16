/*
 * Offline test for the plugin: behaves like the game would.
 *   nph_test.exe <plugin.dll> <seconds> <out.bmp> [width height] [srgb|rgba]
 * Loads the plugin, creates an IMMUTABLE marker texture with initial data,
 * an SRV for it, binds it every "frame", and finally reads the texture back
 * and writes it to a BMP. Prints what the plugin did.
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

static void write_bmp(const char *path, const uint8_t *px, UINT w, UINT h, UINT pitch, int rgba)
{
    FILE *f = fopen(path, "wb");
    if (!f) return;
    uint32_t size = 54 + w * h * 4;
    uint8_t hd[54] = { 'B', 'M' };
    memcpy(hd + 2, &size, 4);
    uint32_t off = 54, dib = 40, planes_bpp = 1 | (32 << 16);
    int32_t ww = (int32_t)w, hh = -(int32_t)h;
    memcpy(hd + 10, &off, 4); memcpy(hd + 14, &dib, 4); memcpy(hd + 18, &ww, 4); memcpy(hd + 22, &hh, 4);
    memcpy(hd + 26, &planes_bpp, 4);
    fwrite(hd, 1, 54, f);
    uint8_t *row = malloc(w * 4);
    for (UINT y = 0; y < h; y++) {
        memcpy(row, px + (size_t)y * pitch, w * 4);
        if (rgba) for (UINT x = 0; x < w; x++) { uint8_t t = row[x * 4]; row[x * 4] = row[x * 4 + 2]; row[x * 4 + 2] = t; }
        fwrite(row, 1, w * 4, f);
    }
    free(row);
    fclose(f);
}

static HMODULE g_plug;
static void dump_vt(const char *when, void *ctx)
{
    void **vt = *(void ***)ctx;
    MEMORY_BASIC_INFORMATION mi; VirtualQuery(g_plug, &mi, sizeof mi);
    int slots[] = { 8, 14, 15, 46, 47, 48 };
    printf("[%s] ctx vtbl %p:", when, (void *)vt);
    for (int i = 0; i < 6; i++) {
        HMODULE owner = NULL;
        GetModuleHandleExA(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, (LPCSTR)vt[slots[i]], &owner);
        printf(" %d=%s", slots[i], owner == g_plug ? "HOOK" : "orig");
    }
    printf("\n");
}

int main(int argc, char **argv)
{
    if (argc < 4) { printf("usage: nph_test <plugin.dll> <seconds> <out.bmp> [w h] [srgb|rgba]\n"); return 1; }
    UINT W = argc > 5 ? (UINT)atoi(argv[4]) : 1024, H = argc > 5 ? (UINT)atoi(argv[5]) : 512;
    const char *mode = argc > 6 ? argv[6] : "srgb";
    int rgba = strcmp(mode, "rgba") == 0;
    DXGI_FORMAT fmt = rgba ? DXGI_FORMAT_R8G8B8A8_UNORM_SRGB : DXGI_FORMAT_B8G8R8A8_UNORM_SRGB;

    int flip = !(argc > 7 && strcmp(argv[7], "blt") == 0);
    WNDCLASSA wc = { 0 }; wc.lpfnWndProc = DefWindowProcA; wc.lpszClassName = "nphtest"; RegisterClassA(&wc);
    HWND wnd = CreateWindowExA(0, "nphtest", "nph test", WS_OVERLAPPEDWINDOW, 0, 0, 320, 240, NULL, NULL, NULL, NULL);
    ID3D11Device *dev; ID3D11DeviceContext *ctx; IDXGISwapChain *sc;
    DXGI_SWAP_CHAIN_DESC scd = { 0 };
    scd.BufferDesc.Width = 320; scd.BufferDesc.Height = 240; scd.BufferDesc.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
    scd.SampleDesc.Count = 1; scd.BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT; scd.OutputWindow = wnd; scd.Windowed = TRUE;
    scd.BufferCount = flip ? 2 : 1; scd.SwapEffect = flip ? DXGI_SWAP_EFFECT_FLIP_DISCARD : DXGI_SWAP_EFFECT_DISCARD;
    if (FAILED(D3D11CreateDeviceAndSwapChain(NULL, D3D_DRIVER_TYPE_HARDWARE, NULL, D3D11_CREATE_DEVICE_BGRA_SUPPORT, NULL, 0,
                                 D3D11_SDK_VERSION, &scd, &sc, &dev, NULL, &ctx))) { printf("FAIL: device\n"); return 1; }
    printf("game-like device created first (%s swap chain)\n", flip ? "flip" : "blt");

    HMODULE m = LoadLibraryA(argv[1]);
    if (!m) { printf("FAIL: LoadLibrary %lu\n", GetLastError()); return 1; }
    FARPROC init = GetProcAddress(m, "scs_telemetry_init");
    FARPROC shut = GetProcAddress(m, "scs_telemetry_shutdown");
    int (__stdcall *standalone)(void) = (int (__stdcall *)(void))GetProcAddress(m, "nph_init_standalone");
    printf("exports: scs_telemetry_init=%p scs_telemetry_shutdown=%p\n", (void *)init, (void *)shut);
    if (!init || !shut || !standalone) { printf("FAIL: missing exports\n"); return 1; }
    standalone();

    IDXGISwapChain_Present(sc, 0, 0); /* the plugin finds the game's device here */
    g_plug = m;
    dump_vt("after first Present", ctx);

    /* placeholder: dark blue with the tag in the first pixels (BGRA order as in the .dds) */
    uint8_t *px = malloc((size_t)W * H * 4);
    for (UINT i = 0; i < W * H; i++) { px[i * 4] = 80; px[i * 4 + 1] = 30; px[i * 4 + 2] = 20; px[i * 4 + 3] = 255; }
    static const uint8_t tag[16] = { 'N','P','H','U','D','T','X','1', 0, NPH_VERSION, NPH_TAGF_FLIPV,0,0,0,0,0 };
    memcpy(px, tag, 16);
    if (rgba) for (UINT i = 0; i < W * H; i++) { uint8_t t = px[i * 4]; px[i * 4] = px[i * 4 + 2]; px[i * 4 + 2] = t; }

    /* upload path the "game" uses: init (initial data), update (UpdateSubresource
     * after the view exists), staging (Map a staging texture, CopyResource) */
    const char *path = argc > 8 ? argv[8] : "init";
    D3D11_TEXTURE2D_DESC d = { W, H, 1, 1, fmt, { 1, 0 }, D3D11_USAGE_IMMUTABLE, D3D11_BIND_SHADER_RESOURCE, 0, 0 };
    D3D11_SUBRESOURCE_DATA sd = { px, W * 4, 0 };
    ID3D11Texture2D *tex;
    ID3D11ShaderResourceView *srv;
    HRESULT hr;
    if (strcmp(path, "init") == 0) {
        hr = ID3D11Device_CreateTexture2D(dev, &d, &sd, &tex);
        ID3D11Device_CreateShaderResourceView(dev, (ID3D11Resource *)tex, NULL, &srv);
    } else {
        d.Usage = D3D11_USAGE_DEFAULT;
        hr = ID3D11Device_CreateTexture2D(dev, &d, NULL, &tex);
        ID3D11Device_CreateShaderResourceView(dev, (ID3D11Resource *)tex, NULL, &srv);
        if (strcmp(path, "update") == 0) {
            ID3D11DeviceContext_UpdateSubresource(ctx, (ID3D11Resource *)tex, 0, NULL, px, W * 4, 0);
        } else if (strcmp(path, "deferred") == 0) {
            /* like ATS: a loader thread records the upload on a deferred context */
            ID3D11DeviceContext *def;
            ID3D11CommandList *cl;
            ID3D11Device_CreateDeferredContext(dev, 0, &def);
            Sleep(50);
            ID3D11DeviceContext_UpdateSubresource(def, (ID3D11Resource *)tex, 0, NULL, px, W * 4, 0);
            ID3D11DeviceContext_FinishCommandList(def, FALSE, &cl);
            ID3D11DeviceContext_ExecuteCommandList(ctx, cl, FALSE);
            ID3D11CommandList_Release(cl);
            ID3D11DeviceContext_Release(def);
        } else {
            D3D11_TEXTURE2D_DESC s = d;
            s.Usage = D3D11_USAGE_STAGING; s.BindFlags = 0; s.CPUAccessFlags = D3D11_CPU_ACCESS_WRITE;
            ID3D11Texture2D *st;
            ID3D11Device_CreateTexture2D(dev, &s, NULL, &st);
            D3D11_MAPPED_SUBRESOURCE ms;
            ID3D11DeviceContext_Map(ctx, (ID3D11Resource *)st, 0, D3D11_MAP_WRITE, 0, &ms);
            for (UINT y = 0; y < H; y++) memcpy((uint8_t *)ms.pData + (size_t)y * ms.RowPitch, px + (size_t)y * W * 4, W * 4);
            ID3D11DeviceContext_Unmap(ctx, (ID3D11Resource *)st, 0);
            ID3D11DeviceContext_CopyResource(ctx, (ID3D11Resource *)tex, (ID3D11Resource *)st);
            ID3D11Texture2D_Release(st);
        }
    }
    dump_vt("after upload", ctx);
    if (FAILED(hr)) { printf("FAIL: CreateTexture2D 0x%08lx\n", (unsigned long)hr); return 1; }
    D3D11_TEXTURE2D_DESC got;
    ID3D11Texture2D_GetDesc(tex, &got);
    printf("upload path '%s', texture usage: %s\n", path, got.Usage == D3D11_USAGE_DEFAULT ? "DEFAULT" : "IMMUTABLE (plugin did NOT see it)");

    /* A decoy texture that must stay untouched */
    ID3D11Texture2D *decoy; ID3D11ShaderResourceView *decoySrv;
    d.Usage = D3D11_USAGE_IMMUTABLE;
    px[0] = 'X';
    ID3D11Device_CreateTexture2D(dev, &d, &sd, &decoy);
    ID3D11Device_CreateShaderResourceView(dev, (ID3D11Resource *)decoy, NULL, &decoySrv);

    DWORD end = GetTickCount() + (DWORD)(atof(argv[2]) * 1000);
    int frames = 0;
    while (GetTickCount() < end) {
        ID3D11ShaderResourceView *views[2] = { decoySrv, srv };
        ID3D11DeviceContext_PSSetShaderResources(ctx, 0, 2, views);
        IDXGISwapChain_Present(sc, 0, 0);
        frames++;
        Sleep(16);
    }

    D3D11_TEXTURE2D_DESC sdesc = got;
    sdesc.Usage = D3D11_USAGE_STAGING; sdesc.BindFlags = 0; sdesc.CPUAccessFlags = D3D11_CPU_ACCESS_READ; sdesc.MiscFlags = 0;
    ID3D11Texture2D *staging;
    ID3D11Device_CreateTexture2D(dev, &sdesc, NULL, &staging);
    ID3D11DeviceContext_CopyResource(ctx, (ID3D11Resource *)staging, (ID3D11Resource *)tex);
    D3D11_MAPPED_SUBRESOURCE ms;
    ID3D11DeviceContext_Map(ctx, (ID3D11Resource *)staging, 0, D3D11_MAP_READ, 0, &ms);
    const uint8_t *p = ms.pData;
    printf("frames: %d; first pixel after run: %02x %02x %02x %02x (placeholder would start 4e 50 48 55)\n",
           frames, p[0], p[1], p[2], p[3]);
    write_bmp(argv[3], ms.pData, W, H, ms.RowPitch, rgba);
    ID3D11DeviceContext_Unmap(ctx, (ID3D11Resource *)staging, 0);
    printf("wrote %s\n", argv[3]);
    ((void (__stdcall *)(void))shut)();
    return 0;
}
