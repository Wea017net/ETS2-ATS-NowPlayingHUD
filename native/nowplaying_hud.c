/*
 * ETS2/ATS NowPlayingHUD - in-game plugin (SCS SDK telemetry plugin DLL)
 *
 * Put the DLL into  <game>/bin/win_x64/plugins/
 *
 * How it works
 *  - SCS UI files cannot run code, so the widget is a texture: the game-side mod
 *    adds a frame to the HUD (/ui/adviser_gps.sii) showing a placeholder texture
 *    whose first pixels contain the NPHUDTX1 tag.
 *  - On load the plugin creates a throw-away D3D11 device to find the functions it
 *    needs. It hooks the entry of IDXGISwapChain::Present and patches the shared
 *    ID3D11Device vtable (texture and view creation), so it sees the game's calls.
 *    A placeholder created with its pixels is recognised right away; one that is
 *    filled later is found by reading back the first row of likely textures.
 *  - Right before the game presents, the newest frame from the tray app
 *    (shared memory, see nph_shared.h) is uploaded into that texture.
 *    When the tray app is not running, the original (transparent) placeholder is shown.
 */
#define COBJMACROS
#define WIN32_LEAN_AND_MEAN
#define CINTERFACE
#include <windows.h>
#include <d3d11_4.h>
#include <dxgi1_2.h>
#include <stddef.h>
#include <stdint.h>
#include <stdio.h>
#include <stdarg.h>
#include <string.h>
#include "nph_shared.h"

#define NPH_PLUGIN_VERSION "1.0.0"

_Static_assert(sizeof(NphHeader) == NPH_HEADER_BYTES, "NphHeader size");

/* ------------------------------------------------------------------ */
/* Minimal SCS SDK declarations (only what we use)                     */
/* ------------------------------------------------------------------ */
typedef int32_t scs_result_t;
typedef uint32_t scs_u32_t;
typedef int32_t scs_log_type_t;
typedef void (__stdcall *scs_log_t)(scs_log_type_t type, const char *message);
typedef struct {
    const char *game_name;
    const char *game_id;
    scs_u32_t game_version;
    scs_u32_t _padding;
    scs_log_t log;
} scs_sdk_init_params_v100_t;
#define SCS_RESULT_ok 0
#define SCS_LOG_TYPE_message 0
#define SCS_LOG_TYPE_warning 1
#define SCS_LOG_TYPE_error 2

/* ------------------------------------------------------------------ */
/* Logging                                                             */
/* ------------------------------------------------------------------ */
static HMODULE g_self;
static FILE *g_logFile;
static scs_log_t g_gameLog;
static CRITICAL_SECTION g_logLock;

static void nph_log(int level, const char *fmt, ...)
{
    char buf[1024];
    va_list ap;
    va_start(ap, fmt);
    vsnprintf(buf, sizeof buf, fmt, ap);
    va_end(ap);
    EnterCriticalSection(&g_logLock);
    if (g_logFile) {
        SYSTEMTIME t;
        GetLocalTime(&t);
        fprintf(g_logFile, "%02d:%02d:%02d.%03d %s%s\n", t.wHour, t.wMinute, t.wSecond, t.wMilliseconds,
                level == 2 ? "ERROR " : level == 1 ? "WARN  " : "", buf);
        fflush(g_logFile);
    }
    LeaveCriticalSection(&g_logLock);
    if (g_gameLog) {
        char line[1100];
        snprintf(line, sizeof line, "[nowplaying_hud] %s", buf);
        g_gameLog(level == 2 ? SCS_LOG_TYPE_error : level == 1 ? SCS_LOG_TYPE_warning : SCS_LOG_TYPE_message, line);
    }
}

static void open_log_file(void)
{
    wchar_t path[MAX_PATH];
    DWORD n = GetModuleFileNameW(g_self, path, MAX_PATH);
    if (n == 0 || n >= MAX_PATH) return;
    wchar_t *dot = wcsrchr(path, L'.');
    if (dot) wcscpy(dot, L".log"); else return;
    g_logFile = _wfopen(path, L"w");
}

/* ------------------------------------------------------------------ */
/* Shared memory channels                                              */
/* ------------------------------------------------------------------ */
typedef struct {
    HANDLE mapping;
    uint8_t *base;
    NphHeader *hdr;
} Channel;
static Channel g_channels[NPH_MAX_CHANNELS];

static NphHeader *channel_open(int ch)
{
    Channel *c = &g_channels[ch];
    if (c->hdr) return c->hdr;
    HANDLE h = CreateFileMappingW(INVALID_HANDLE_VALUE, NULL, PAGE_READWRITE, 0, NPH_MAP_BYTES, NPH_MAPPING_NAME);
    if (!h) { nph_log(2, "CreateFileMapping ch%d failed (%lu)", ch, GetLastError()); return NULL; }
    uint8_t *p = (uint8_t *)MapViewOfFile(h, FILE_MAP_ALL_ACCESS, 0, 0, NPH_MAP_BYTES);
    if (!p) { nph_log(2, "MapViewOfFile ch%d failed (%lu)", ch, GetLastError()); CloseHandle(h); return NULL; }
    NphHeader *hdr = (NphHeader *)p;
    if (hdr->magic != NPH_MAGIC) { hdr->version = NPH_VERSION; hdr->magic = NPH_MAGIC; }
    c->mapping = h; c->base = p; c->hdr = hdr;
    nph_log(0, "opened shared memory channel %d", ch);
    return hdr;
}

/* ------------------------------------------------------------------ */
/* Marker texture registry                                             */
/* ------------------------------------------------------------------ */
#define MAX_MARKERS 32
#define MAX_VIEWS   64

typedef struct {
    ID3D11Texture2D *tex;      /* we hold one reference */
    int channel;
    UINT width, height;
    uint32_t fmt;              /* NPH_FMT_* */
    uint32_t flags;            /* NPH_TAGF_* from the placeholder tag */
    ID3D11Device *dev;         /* device the texture belongs to (the texture keeps it alive) */
    uint8_t *standby;          /* copy of the placeholder pixels (tightly packed) */
    int64_t lastFrameId;
    DWORD lastUpload;
    int showingStandby;
} Marker;

typedef struct {
    ID3D11ShaderResourceView *volatile srv; /* we hold one reference */
    volatile LONG marker;
} ViewSlot;

static CRITICAL_SECTION g_regLock;
static Marker g_markers[MAX_MARKERS];
static volatile LONG g_markerUsed[MAX_MARKERS];
static volatile LONG g_markerCount;
static ViewSlot g_views[MAX_VIEWS];
static volatile LONG g_viewCount;   /* highest used slot + 1 */

enum { ST_TEX, ST_TEX1, ST_SRV, ST_CAND, ST_PROBE, ST_UPLOAD, ST_PRESENT, ST_COUNT };
static volatile LONG g_stat[ST_COUNT];
static const char *g_statName[ST_COUNT] = { "CreateTexture2D", "CreateTexture2D1", "CreateSRV", "candidates", "probes",
                                            "frame uploads", "Present" };
static volatile LONG g_diagLines;

/* Returns the channel (always 0: there is one widget) or -1. *fmt receives the detected byte order,
 * *flags the tag flags. */
static int match_marker(const uint8_t *p, uint32_t *fmt, uint32_t *flags)
{
    static const uint8_t tag[8] = { 'N','P','H','U','D','T','X','1' };
    if (!p) return -1;
    /* As stored in the .dds (BGRA) */
    if (memcmp(p, tag, 8) == 0) { *fmt = NPH_FMT_BGRA; *flags = p[10]; return 0; }
    /* Same pixels if the engine swizzled to RGBA: per-pixel swap of bytes 0 and 2 */
    if (p[0] == tag[2] && p[1] == tag[1] && p[2] == tag[0] && p[3] == tag[3] &&
        p[4] == tag[6] && p[5] == tag[5] && p[6] == tag[4] && p[7] == tag[7]) {
        *fmt = NPH_FMT_RGBA; *flags = p[8]; return 0;
    }
    return -1;
}

static uint32_t fmt_from_dxgi(DXGI_FORMAT f, uint32_t fallback)
{
    switch (f) {
    case DXGI_FORMAT_B8G8R8A8_UNORM: case DXGI_FORMAT_B8G8R8A8_UNORM_SRGB: case DXGI_FORMAT_B8G8R8A8_TYPELESS:
    case DXGI_FORMAT_B8G8R8X8_UNORM: case DXGI_FORMAT_B8G8R8X8_UNORM_SRGB: case DXGI_FORMAT_B8G8R8X8_TYPELESS:
        return NPH_FMT_BGRA;
    case DXGI_FORMAT_R8G8B8A8_UNORM: case DXGI_FORMAT_R8G8B8A8_UNORM_SRGB: case DXGI_FORMAT_R8G8B8A8_TYPELESS:
        return NPH_FMT_RGBA;
    default:
        return fallback;
    }
}

static int is_supported_format(DXGI_FORMAT f) { return fmt_from_dxgi(f, 99) != 99; }

static int desc_usable(const D3D11_TEXTURE2D_DESC *d)
{
    return d->Width >= 8 && d->Width <= NPH_MAX_W && d->Height >= 1 && d->Height <= NPH_MAX_H &&
           d->SampleDesc.Count == 1 && is_supported_format(d->Format);
}

static void hex16(const void *p, char *out)
{
    const uint8_t *b = (const uint8_t *)p;
    for (int i = 0; i < 16; i++) sprintf(out + i * 3, "%02x ", b ? b[i] : 0);
}

/* Diagnostics: describe textures that look like our placeholder (by size or tag). */
static void diag_texture(const char *api, const D3D11_TEXTURE2D_DESC *d, const void *data, UINT pitch, int ch)
{
    int interesting = ch >= 0 || (d && is_supported_format(d->Format) && d->MipLevels == 1 &&
                                    ((d->Width == 1024 && d->Height == 512) || (d->Width == 512 && d->Height == 256)));
    if (!interesting || InterlockedIncrement(&g_diagLines) > 80) return;
    char hx[64] = "(no data)";
    if (data) hex16(data, hx);
    if (d)
        nph_log(0, "diag %s: %ux%u fmt=%d mips=%u array=%u usage=%d bind=0x%x cpu=0x%x misc=0x%x pitch=%u tag=%d data: %s",
                api, d->Width, d->Height, (int)d->Format, d->MipLevels, d->ArraySize, (int)d->Usage, d->BindFlags,
                d->CPUAccessFlags, d->MiscFlags, pitch, ch, hx);
    else
        nph_log(0, "diag %s: tag=%d data: %s", api, ch, hx);
}

static uint8_t *copy_pixels(const void *data, UINT pitch, UINT w, UINT h)
{
    if (!data) return NULL;
    uint8_t *p = (uint8_t *)malloc((size_t)w * h * 4);
    if (!p) return NULL;
    if (!pitch) pitch = w * 4;
    for (UINT y = 0; y < h; y++) memcpy(p + (size_t)y * w * 4, (const uint8_t *)data + (size_t)y * pitch, (size_t)w * 4);
    return p;
}

static int find_marker_by_tex(void *res)
{
    for (int i = 0; i < MAX_MARKERS; i++)
        if (g_markerUsed[i] && (void *)g_markers[i].tex == res) return i;
    return -1;
}

/* Caller holds g_regLock. standby ownership is taken. */
static int add_marker(ID3D11Texture2D *tex, int channel, const D3D11_TEXTURE2D_DESC *d, uint32_t fmt, uint32_t flags,
                      uint8_t *standby, const char *how)
{
    int existing = find_marker_by_tex(tex);
    if (existing >= 0) { free(standby); return existing; }
    for (int i = 0; i < MAX_MARKERS; i++) {
        if (g_markerUsed[i]) continue;
        Marker *m = &g_markers[i];
        memset(m, 0, sizeof *m);
        m->tex = tex;
        ID3D11Texture2D_AddRef(tex);
        m->channel = channel;
        m->width = d->Width; m->height = d->Height;
        m->fmt = fmt_from_dxgi(d->Format, fmt);
        m->flags = flags;
        ID3D11Texture2D_GetDevice(tex, &m->dev);
        if (m->dev) ID3D11Device_Release(m->dev);
        m->standby = standby;
        m->lastFrameId = -1;
        m->showingStandby = 1;
        InterlockedExchange(&g_markerUsed[i], 1);
        InterlockedIncrement(&g_markerCount);
        nph_log(0, "marker texture detected via %s: channel %d, %ux%u, %s, mips %u, flags 0x%x, tex=%p", how, channel,
                d->Width, d->Height, m->fmt == NPH_FMT_RGBA ? "RGBA" : "BGRA", d->MipLevels, flags, (void *)tex);
        if (d->MipLevels > 1) nph_log(1, "marker texture has %u mips; only the largest one is updated", d->MipLevels);
        return i;
    }
    free(standby);
    nph_log(1, "too many marker textures, ignoring one");
    return -1;
}

/* Caller holds g_regLock. */
static void register_view(ID3D11ShaderResourceView *v, int m)
{
    for (LONG i = 0; i < g_viewCount; i++) if (g_views[i].srv == v) return;
    LONG slot = -1;
    for (LONG i = 0; i < g_viewCount; i++) if (!g_views[i].srv) { slot = i; break; }
    if (slot < 0 && g_viewCount < MAX_VIEWS) slot = g_viewCount;
    if (slot < 0) { nph_log(1, "too many marker views"); return; }
    ID3D11ShaderResourceView_AddRef(v);
    g_views[slot].marker = m;
    MemoryBarrier();
    g_views[slot].srv = v;
    if (slot == g_viewCount) InterlockedIncrement(&g_viewCount);
    nph_log(0, "marker view registered: channel %d srv=%p", g_markers[m].channel, (void *)v);
}

/* Render thread only: drop markers/views nobody but us references. */
static ULONG refcount(IUnknown *u) { IUnknown_AddRef(u); return IUnknown_Release(u); }

static void collect_garbage(void)
{
    EnterCriticalSection(&g_regLock);
    for (LONG i = 0; i < g_viewCount; i++) {
        ID3D11ShaderResourceView *v = g_views[i].srv;
        if (v && refcount((IUnknown *)v) <= 1) { g_views[i].srv = NULL; ID3D11ShaderResourceView_Release(v); }
    }
    for (int i = 0; i < MAX_MARKERS; i++) {
        if (!g_markerUsed[i]) continue;
        int referenced = 0;
        for (LONG j = 0; j < g_viewCount; j++)
            if (g_views[j].srv && g_views[j].marker == i) { referenced = 1; break; }
        if (referenced) continue;
        ID3D11Texture2D *t = g_markers[i].tex;
        if (refcount((IUnknown *)t) <= 1) {
            nph_log(0, "marker texture released: channel %d tex=%p", g_markers[i].channel, (void *)t);
            g_markerUsed[i] = 0;
            InterlockedDecrement(&g_markerCount);
            ID3D11Texture2D_Release(t);
            free(g_markers[i].standby);
            g_markers[i].standby = NULL;
            g_markers[i].tex = NULL;
        }
    }
    LeaveCriticalSection(&g_regLock);
}

/* ------------------------------------------------------------------ */
/* Living together with other hooks                                    */
/* ------------------------------------------------------------------ */
/* Overlays (Steam, RivaTuner, ...) and other plugins hook the same functions. Two things used to
 * end in an endless loop of hooks calling each other (stack overflow on the title screen):
 *  - Whenever a swap chain is created, overlays patch the entry of whatever the shared vtable's
 *    Present slot points to. If that is a plugin's hook instead of dxgi's own function, the overlay
 *    ends up calling the plugin, which calls dxgi, which calls the overlay again.
 *    => we never leave our Present hook in the vtable (it goes into the entry of dxgi's function),
 *       we hide other plugins' hooks while creating our throw-away swap chain, and a nested call
 *       goes straight to a clean copy of dxgi's function, which ends any loop that involves us.
 *  - Two plugins that put their vtable hooks back after every Present, each adopting the other's
 *    hook as "the original".
 *    => a nested call goes straight to D3D11's own function, and a slot another hook took over
 *       (which then calls us) is left to it.
 * Both need to know the functions a DLL's vtables held before anybody changed them: those are read
 * from the DLL file. */
typedef struct {
    uint8_t *base;                   /* loaded module */
    const uint8_t *file;             /* the same DLL as a plain file, NULL if unavailable */
    size_t fileSize;
    const IMAGE_NT_HEADERS64 *nt;    /* headers in the file */
} CleanImage;
static CleanImage g_dxgi, g_d3d11;
static CRITICAL_SECTION g_hookLock;

static const IMAGE_NT_HEADERS64 *nt_headers(const uint8_t *base)
{
    return (const IMAGE_NT_HEADERS64 *)(base + ((const IMAGE_DOS_HEADER *)base)->e_lfanew);
}

static void image_open(CleanImage *img, HMODULE mod)
{
    img->base = (uint8_t *)mod;
    wchar_t path[MAX_PATH];
    DWORD n = GetModuleFileNameW(mod, path, MAX_PATH);
    if (n == 0 || n >= MAX_PATH) return;
    HANDLE f = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_DELETE, NULL, OPEN_EXISTING, 0, NULL);
    if (f == INVALID_HANDLE_VALUE) { nph_log(1, "cannot read %ls (%lu)", path, GetLastError()); return; }
    LARGE_INTEGER size = { 0 };
    GetFileSizeEx(f, &size);
    HANDLE map = CreateFileMappingW(f, NULL, PAGE_READONLY, 0, 0, NULL);
    const uint8_t *p = map ? (const uint8_t *)MapViewOfFile(map, FILE_MAP_READ, 0, 0, 0) : NULL;
    if (map) CloseHandle(map);
    CloseHandle(f);
    if (!p) { nph_log(1, "cannot map %ls (%lu)", path, GetLastError()); return; }
    const IMAGE_NT_HEADERS64 *nt = nt_headers(p), *live = nt_headers(img->base);
    if (nt->FileHeader.TimeDateStamp != live->FileHeader.TimeDateStamp || nt->OptionalHeader.SizeOfImage != live->OptionalHeader.SizeOfImage) {
        nph_log(1, "%ls on disk is not the loaded version", path); /* Windows update waiting for a restart */
        UnmapViewOfFile(p);
        return;
    }
    img->nt = nt;
    img->fileSize = (size_t)size.QuadPart;
    img->file = p;
}

static const IMAGE_SECTION_HEADER *section_of(const CleanImage *img, uint64_t rva)
{
    const IMAGE_SECTION_HEADER *s = IMAGE_FIRST_SECTION(img->nt);
    for (int i = 0; i < img->nt->FileHeader.NumberOfSections; i++, s++)
        if (rva >= s->VirtualAddress && rva < (uint64_t)s->VirtualAddress + s->Misc.VirtualSize) return s;
    return NULL;
}

/* Where the file has the bytes of this address, NULL if it has none. */
static const uint8_t *file_bytes(const CleanImage *img, const void *addr, size_t len)
{
    if (!img->file) return NULL;
    uint64_t rva = (uint64_t)((const uint8_t *)addr - img->base);
    const IMAGE_SECTION_HEADER *s = section_of(img, rva);
    if (!s || rva - s->VirtualAddress + len > s->SizeOfRawData) return NULL;
    uint64_t off = rva - s->VirtualAddress + s->PointerToRawData;
    return off + len <= img->fileSize ? img->file + off : NULL;
}

/* The function pointer that the DLL itself has at this address (vtables), or NULL if it is not one. */
static void *image_original(const CleanImage *img, void *const *addr)
{
    const uint8_t *p = file_bytes(img, addr, 8);
    uint64_t v;
    if (!p) return NULL;
    memcpy(&v, p, 8);
    v -= img->nt->OptionalHeader.ImageBase;
    if (v >= img->nt->OptionalHeader.SizeOfImage) return NULL;
    const IMAGE_SECTION_HEADER *s = section_of(img, v);
    return s && (s->Characteristics & IMAGE_SCN_MEM_EXECUTE) ? img->base + v : NULL;
}

static int in_module(const CleanImage *img, const void *p)
{
    return (const uint8_t *)p >= img->base && (const uint8_t *)p < img->base + nt_headers(img->base)->OptionalHeader.SizeOfImage;
}

/* Code that is not part of Windows: an overlay or another plugin. */
static int is_foreign(const void *p)
{
    HMODULE m = NULL;
    if (!GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, (LPCWSTR)p, &m) || !m) return 1;
    wchar_t sys[MAX_PATH], path[MAX_PATH];
    UINT n = GetSystemDirectoryW(sys, MAX_PATH);
    if (!n || n >= MAX_PATH || !GetModuleFileNameW(m, path, MAX_PATH)) return 1;
    return _wcsnicmp(path, sys, n) != 0;
}

static const char *module_name(const void *p, char *buf, size_t size)
{
    char path[MAX_PATH];
    HMODULE m = NULL;
    if (!GetModuleHandleExA(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, (LPCSTR)p, &m) || !m ||
        !GetModuleFileNameA(m, path, sizeof path)) return "unknown code";
    const char *s = strrchr(path, '\\');
    snprintf(buf, size, "%s", s ? s + 1 : path);
    return buf;
}

static int write_slot(void **slot, void *value)
{
    DWORD old;
    if (!VirtualProtect(slot, sizeof(void *), PAGE_EXECUTE_READWRITE, &old)) return 0;
    InterlockedExchangePointer(slot, value);
    VirtualProtect(slot, sizeof(void *), old, &old);
    return 1;
}

/* Put the DLL's own functions back into its vtables for a moment. */
#define MAX_HIDDEN 32
typedef struct { void **slot; void *foreign, *original; } HiddenSlot;

static int hide_foreign_hooks(const CleanImage *img, HiddenSlot *out)
{
    int n = 0;
    if (!img->file) return 0;
    const IMAGE_SECTION_HEADER *s = IMAGE_FIRST_SECTION(img->nt);
    for (int i = 0; i < img->nt->FileHeader.NumberOfSections; i++, s++) {
        if ((s->Characteristics & (IMAGE_SCN_MEM_EXECUTE | IMAGE_SCN_MEM_DISCARDABLE)) || !(s->Characteristics & IMAGE_SCN_MEM_READ)) continue;
        void **p = (void **)(img->base + s->VirtualAddress), **end = p + s->Misc.VirtualSize / sizeof(void *);
        for (; p < end && n < MAX_HIDDEN; p++) {
            void *cur = *p;
            if (!cur || in_module(img, cur)) continue;
            void *original = image_original(img, p);
            if (!original || !is_foreign(cur) || !write_slot(p, original)) continue;
            char name[64];
            nph_log(0, "another hook found: %s", module_name(cur, name, sizeof name));
            out[n].slot = p; out[n].foreign = cur; out[n].original = original;
            n++;
        }
    }
    return n;
}

static void unhide_foreign_hooks(const HiddenSlot *h, int n)
{
    for (int i = 0; i < n; i++)
        if (*h[i].slot == h[i].original) write_slot(h[i].slot, h[i].foreign);
}

/* ------------------------------------------------------------------ */
/* Hooking the entry of a function (Present)                           */
/* ------------------------------------------------------------------ */
/* Length of one instruction as found at function entries, 0 = not known here.
 * *rip: offset of its rip-relative displacement, or 0. */
static int insn_length(const uint8_t *p, int *rip)
{
    const uint8_t *s = p;
    *rip = 0;
    if (p[0] == 0xF3 && p[1] == 0x0F && p[2] == 0x1E && p[3] == 0xFA) return 4; /* endbr64 */
    if ((*p & 0xF0) == 0x40) p++;                                               /* REX */
    uint8_t op = *p++;
    if (op >= 0x50 && op <= 0x57) return (int)(p - s);                          /* push reg */
    int imm;
    switch (op) {
    case 0x89: case 0x8B: case 0x8D: case 0x33: case 0x2B: case 0x85: imm = 0; break; /* mov, lea, xor, sub, test */
    case 0x83: imm = 1; break;                                                        /* sub rsp, imm8 ... */
    case 0x81: case 0xC7: imm = 4; break;                                             /* sub rsp, imm32; mov [..], imm32 */
    default: return 0;
    }
    uint8_t modrm = *p++;
    int mod = modrm >> 6, rm = modrm & 7;
    if (mod == 0 && rm == 5) { *rip = (int)(p - s); p += 4; }
    if (mod != 3 && rm == 4) { if (mod == 0 && (*p & 7) == 5) return 0; p++; }  /* SIB */
    p += (mod == 1 ? 1 : mod == 2 ? 4 : 0) + imm;
    return (int)(p - s);
}

static uint8_t *put_jump(uint8_t *p, const void *to) /* jmp [rip+0]; address */
{
    static const uint8_t op[6] = { 0xFF, 0x25, 0, 0, 0, 0 };
    memcpy(p, op, 6);
    memcpy(p + 6, &to, 8);
    return p + 14;
}

static uint8_t *alloc_near(const uint8_t *target)
{
    uintptr_t t = (uintptr_t)target & ~(uintptr_t)0xFFFF;
    for (uintptr_t d = 0x10000; d < 0x70000000; d += 0x10000) {
        void *p = VirtualAlloc((void *)(t - d), 4096, MEM_RESERVE | MEM_COMMIT, PAGE_EXECUTE_READWRITE);
        if (!p) p = VirtualAlloc((void *)(t + d), 4096, MEM_RESERVE | MEM_COMMIT, PAGE_EXECUTE_READWRITE);
        if (p) return (uint8_t *)p;
    }
    return NULL;
}

/* Copy whole instructions (at least min bytes) of the function at f and continue in f after them.
 * code: where to read them from. Returns the end of the copy, NULL if an instruction is unknown. */
static uint8_t *move_code(uint8_t *to, const uint8_t *f, const uint8_t *code, int min)
{
    int n = 0;
    while (n < min) {
        int rip, len = insn_length(code + n, &rip);
        if (!len) return NULL;
        memcpy(to + n, code + n, len);
        if (rip) {
            int32_t disp;
            memcpy(&disp, code + n + rip, 4);
            int64_t moved = (int64_t)disp + (f - to);
            if (moved != (int32_t)moved) return NULL;
            disp = (int32_t)moved;
            memcpy(to + n + rip, &disp, 4);
        }
        n += len;
    }
    return put_jump(to + n, f + n);
}

typedef struct {
    const char *what;
    void *hook;
    uint8_t *f;             /* the function in dxgi.dll */
    uint8_t jump[5];        /* what we write at its entry: a jump to the hook */
    void *volatile next;    /* what we call: the hook that was there before us, or the function itself */
    void *volatile real;    /* the function itself, past every hook; NULL if it could not be made */
    LONG rehooks;
} EntryHook;

/* Replace the five bytes in one go: the game may be calling the function right now. */
static int write_entry(const EntryHook *h)
{
    uint8_t *cell = (uint8_t *)((uintptr_t)h->f & ~(uintptr_t)7);
    size_t at = (size_t)(h->f - cell);
    DWORD old;
    if (at > 3 || !VirtualProtect(cell, 8, PAGE_EXECUTE_READWRITE, &old)) return 0;
    union { LONG64 v; uint8_t b[8]; } u;
    u.v = *(volatile LONG64 *)cell;
    memcpy(u.b + at, h->jump, 5);
    InterlockedExchange64((volatile LONG64 *)cell, u.v);
    VirtualProtect(cell, 8, old, &old);
    FlushInstructionCache(GetCurrentProcess(), cell, 8);
    return 1;
}

/* Where the jump at the entry of a hooked function goes, NULL if there is none. */
static void *jump_target(const uint8_t *f)
{
    int32_t rel;
    void *to;
    if (f[0] == 0xE9) { memcpy(&rel, f + 1, 4); return (void *)(f + 5 + rel); }
    if (f[0] == 0xFF && f[1] == 0x25) { memcpy(&rel, f + 2, 4); memcpy(&to, f + 6 + rel, 8); return to; }
    return NULL;
}

/* Hook the function that the DLL itself has in this vtable slot. An overlay's jump that is already
 * there is kept: it runs after us. */
static void hook_entry(const CleanImage *img, void *const *slot, EntryHook *h)
{
    char name[64];
    uint8_t *f = in_module(img, *slot) ? (uint8_t *)*slot : (uint8_t *)image_original(img, slot);
    if (!f) { nph_log(2, "%s belongs to %s, not hooking it", h->what, module_name(*slot, name, sizeof name)); return; }
    uint8_t *mem = alloc_near(f);
    if (!mem) { nph_log(2, "no memory near %s", h->what); return; }
    uint8_t *enter = mem, *clean = mem + 32, *moved = mem + 128;
    put_jump(enter, h->hook);
    const uint8_t *code = file_bytes(img, f, 64);
    if (code && move_code(clean, f, code, 14)) h->real = clean; /* 14 bytes: the longest jump anybody puts there */
    else nph_log(1, "no clean copy of %s", h->what);
    void *next = jump_target(f);
    if (next) nph_log(0, "%s is already hooked by an overlay, chaining", h->what);
    else if (move_code(moved, f, f, 5)) next = moved;
    else {
        nph_log(2, "cannot hook %s: unknown code %02x %02x %02x %02x %02x %02x", h->what, f[0], f[1], f[2], f[3], f[4], f[5]);
        return;
    }
    FlushInstructionCache(GetCurrentProcess(), mem, 4096);
    int32_t rel = (int32_t)(enter - (f + 5));
    h->jump[0] = 0xE9;
    memcpy(h->jump + 1, &rel, 4);
    h->f = f;
    InterlockedExchangePointer(&h->next, next); /* before the hook goes live */
    if (write_entry(h)) nph_log(0, "hooked %s (code at %p)", h->what, (void *)f);
    else nph_log(2, "cannot change the code of %s", h->what);
}

/* Put our jump back if somebody has written over it, and run what is there now after us. RivaTuner
 * does that all the time: its hook restores the function, calls it and writes its own jump again.
 * Only done when a loop would end at the clean copy, because that hook may still call us. */
static void keep_entry(EntryHook *h)
{
    if (!h->next || !h->real || memcmp(h->f, h->jump, 5) == 0) return;
    EnterCriticalSection(&g_hookLock);
    if (memcmp(h->f, h->jump, 5) != 0) {
        void *next = jump_target(h->f);
        if (h->rehooks++ == 0) nph_log(0, "%s was taken over by an overlay, hooking it again (from now on silently)", h->what);
        InterlockedExchangePointer(&h->next, next ? next : h->real);
        write_entry(h);
    }
    LeaveCriticalSection(&g_hookLock);
}

/* ------------------------------------------------------------------ */
/* Vtable hooks (ID3D11Device)                                         */
/* ------------------------------------------------------------------ */
#define MAX_HOOKS 16
typedef struct {
    void **vtbl; size_t slot;
    void *volatile orig;   /* what we call: D3D11's function or the hook that was there before us */
    void *real;            /* D3D11's own function */
    void *hook; const char *what; int displaced;
} HookEntry;
static HookEntry g_hooks[MAX_HOOKS];
static volatile LONG g_hookN;

/* >0: this thread is already inside that hook of ours, and another plugin's hook has called us again */
enum { HK_CT2D, HK_CT2D1, HK_CSRV, HK_CSRV1, HK_PRES, HK_COUNT };
static __thread int t_in[HK_COUNT];

#define VT(obj) (*(void ***)(obj))
#define SLOT(type, field) (offsetof(type, field) / sizeof(void *))

static HookEntry *entry_of(void *obj, size_t slot)
{
    void **vt = VT(obj);
    LONG n = g_hookN;
    for (LONG i = 0; i < n; i++)
        if (g_hooks[i].vtbl == vt && g_hooks[i].slot == slot) return &g_hooks[i];
    return NULL;
}

static void *real_of(void *obj, size_t slot) { HookEntry *e = entry_of(obj, slot); return e ? e->real : NULL; }
static void *next_of(void *obj, size_t slot, int k) { HookEntry *e = entry_of(obj, slot); return !e ? NULL : t_in[k] ? e->real : e->orig; }

static void hook_slot(void *obj, size_t slot, void *hook, const char *what)
{
    void **vt = VT(obj);
    EnterCriticalSection(&g_hookLock);
    if (!entry_of(obj, slot) && g_hookN < MAX_HOOKS && vt[slot] != hook) {
        void *cur = vt[slot], *real = in_module(&g_d3d11, cur) ? cur : image_original(&g_d3d11, &vt[slot]);
        char name[64];
        if (!real) {
            nph_log(2, "%s belongs to %s, not hooking it", what, module_name(cur, name, sizeof name));
        } else {
            HookEntry *e = &g_hooks[g_hookN];
            e->vtbl = vt; e->slot = slot; e->orig = cur; e->real = real; e->hook = hook; e->what = what; e->displaced = 0;
            MemoryBarrier();
            InterlockedIncrement(&g_hookN); /* publish the original before the hook goes live */
            if (write_slot(&vt[slot], hook)) nph_log(0, "hooked %s (vtable %p slot %u)", what, (void *)vt, (unsigned)slot);
            else nph_log(2, "VirtualProtect failed for %s", what);
        }
    }
    LeaveCriticalSection(&g_hookLock);
}

/* Called after every Present: look after slots that somebody else has changed. */
static void check_hooks(void)
{
    LONG n = g_hookN;
    for (LONG i = 0; i < n; i++) {
        HookEntry *e = &g_hooks[i];
        void *cur = e->vtbl[e->slot];
        if (cur == e->hook) continue;
        if (in_module(&g_d3d11, cur)) {         /* our hook was removed: put it back */
            e->orig = cur;
            write_slot(&e->vtbl[e->slot], e->hook);
            continue;
        }
        if (e->displaced) continue;
        /* Another plugin has hooked on top of us, so it calls us. Call D3D11 from here on:
         * the hook we used to call may be that very plugin's. */
        char name[64];
        e->displaced = 1;
        e->orig = e->real;
        nph_log(0, "%s is now called through %s", e->what, module_name(cur, name, sizeof name));
    }
}

typedef HRESULT (STDMETHODCALLTYPE *PFN_CreateTexture2D)(ID3D11Device *, const D3D11_TEXTURE2D_DESC *, const D3D11_SUBRESOURCE_DATA *, ID3D11Texture2D **);
typedef HRESULT (STDMETHODCALLTYPE *PFN_CreateTexture2D1)(ID3D11Device3 *, const D3D11_TEXTURE2D_DESC1 *, const D3D11_SUBRESOURCE_DATA *, ID3D11Texture2D1 **);
typedef HRESULT (STDMETHODCALLTYPE *PFN_CreateSRV)(ID3D11Device *, ID3D11Resource *, const D3D11_SHADER_RESOURCE_VIEW_DESC *, ID3D11ShaderResourceView **);
typedef HRESULT (STDMETHODCALLTYPE *PFN_CreateSRV1)(ID3D11Device3 *, ID3D11Resource *, const D3D11_SHADER_RESOURCE_VIEW_DESC1 *, ID3D11ShaderResourceView1 **);
typedef HRESULT (STDMETHODCALLTYPE *PFN_Present)(IDXGISwapChain *, UINT, UINT);
typedef HRESULT (STDMETHODCALLTYPE *PFN_Present1)(IDXGISwapChain1 *, UINT, UINT, const DXGI_PRESENT_PARAMETERS *);

#define S_CT2D   SLOT(ID3D11DeviceVtbl, CreateTexture2D)
#define S_CSRV   SLOT(ID3D11DeviceVtbl, CreateShaderResourceView)
#define S_CT2D1  SLOT(ID3D11Device3Vtbl, CreateTexture2D1)
#define S_CSRV1  SLOT(ID3D11Device3Vtbl, CreateShaderResourceView1)
#define S_PRES   SLOT(IDXGISwapChain1Vtbl, Present)
#define S_PRES1  SLOT(IDXGISwapChain1Vtbl, Present1)

static void check_present_hook(void);

static const GUID kIID_ID3D11Device3 = { 0xa05c8c37, 0xd2c6, 0x4732, { 0xb3, 0xa0, 0x9c, 0xe0, 0xb0, 0xdc, 0x9a, 0xe6 } };

static int candidate_desc(const D3D11_TEXTURE2D_DESC *d);
static void add_candidate(ID3D11Texture2D *tex, const D3D11_TEXTURE2D_DESC *d);

/* ------------------------------------------------------------------ */
/* Creation paths                                                      */
/* ------------------------------------------------------------------ */
/* Returns the channel if this creation carries the placeholder tag in a usable texture. */
static int check_create(const char *api, const D3D11_TEXTURE2D_DESC *d, const D3D11_SUBRESOURCE_DATA *init,
                        uint32_t *fmt, uint32_t *flags)
{
    if (!d) return -1;
    const void *data = init ? init[0].pSysMem : NULL;
    int ch = data ? match_marker((const uint8_t *)data, fmt, flags) : -1;
    diag_texture(api, d, data, init ? init[0].SysMemPitch : 0, ch);
    if (ch < 0) return -1;
    if (ch >= NPH_MAX_CHANNELS || !desc_usable(d) || !(d->BindFlags & D3D11_BIND_SHADER_RESOURCE)) {
        nph_log(1, "%s: placeholder tag found but texture is not usable (ch %d fmt %d %ux%u)", api, ch, (int)d->Format, d->Width, d->Height);
        return -1;
    }
    return ch;
}

static HRESULT STDMETHODCALLTYPE hk_CreateTexture2D(ID3D11Device *dev, const D3D11_TEXTURE2D_DESC *desc,
                                                    const D3D11_SUBRESOURCE_DATA *init, ID3D11Texture2D **out)
{
    PFN_CreateTexture2D o = (PFN_CreateTexture2D)next_of(dev, S_CT2D, HK_CT2D);
    if (!o) return E_FAIL;
    if (t_in[HK_CT2D]) return o(dev, desc, init, out);
    InterlockedIncrement(&g_stat[ST_TEX]);
    uint32_t fmt = 0, flags = 0;
    int ch = check_create("CreateTexture2D", desc, init, &fmt, &flags);
    if (ch < 0 || !out) {
        t_in[HK_CT2D]++;
        HRESULT r = o(dev, desc, init, out);
        t_in[HK_CT2D]--;
        if (SUCCEEDED(r) && out && *out && desc && (!init || !init[0].pSysMem) && candidate_desc(desc)) add_candidate(*out, desc);
        return r;
    }
    D3D11_TEXTURE2D_DESC d = *desc;
    d.MipLevels = 1; d.Usage = D3D11_USAGE_DEFAULT; d.CPUAccessFlags = 0;
    d.MiscFlags &= ~(UINT)D3D11_RESOURCE_MISC_GENERATE_MIPS;
    t_in[HK_CT2D]++;
    HRESULT hr = o(dev, &d, init, out);
    if (FAILED(hr)) {
        nph_log(2, "re-creating marker texture failed (0x%08lx)", (unsigned long)hr);
        hr = o(dev, desc, init, out);
        t_in[HK_CT2D]--;
        return hr;
    }
    t_in[HK_CT2D]--;
    EnterCriticalSection(&g_regLock);
    add_marker(*out, ch, &d, fmt, flags, copy_pixels(init[0].pSysMem, init[0].SysMemPitch, d.Width, d.Height), "CreateTexture2D");
    LeaveCriticalSection(&g_regLock);
    return hr;
}

static HRESULT STDMETHODCALLTYPE hk_CreateTexture2D1(ID3D11Device3 *dev, const D3D11_TEXTURE2D_DESC1 *desc,
                                                     const D3D11_SUBRESOURCE_DATA *init, ID3D11Texture2D1 **out)
{
    PFN_CreateTexture2D1 o = (PFN_CreateTexture2D1)next_of(dev, S_CT2D1, HK_CT2D1);
    if (!o) return E_FAIL;
    if (t_in[HK_CT2D1]) return o(dev, desc, init, out);
    InterlockedIncrement(&g_stat[ST_TEX1]);
    uint32_t fmt = 0, flags = 0;
    int ch = check_create("CreateTexture2D1", (const D3D11_TEXTURE2D_DESC *)desc, init, &fmt, &flags);
    if (ch < 0 || !out) {
        t_in[HK_CT2D1]++;
        HRESULT r = o(dev, desc, init, out);
        t_in[HK_CT2D1]--;
        if (SUCCEEDED(r) && out && *out && desc && (!init || !init[0].pSysMem) && candidate_desc((const D3D11_TEXTURE2D_DESC *)desc))
            add_candidate((ID3D11Texture2D *)*out, (const D3D11_TEXTURE2D_DESC *)desc);
        return r;
    }
    D3D11_TEXTURE2D_DESC1 d = *desc;
    d.MipLevels = 1; d.Usage = D3D11_USAGE_DEFAULT; d.CPUAccessFlags = 0;
    d.MiscFlags &= ~(UINT)D3D11_RESOURCE_MISC_GENERATE_MIPS;
    t_in[HK_CT2D1]++;
    HRESULT hr = o(dev, &d, init, out);
    if (FAILED(hr)) {
        nph_log(2, "re-creating marker texture (1) failed (0x%08lx)", (unsigned long)hr);
        hr = o(dev, desc, init, out);
        t_in[HK_CT2D1]--;
        return hr;
    }
    t_in[HK_CT2D1]--;
    EnterCriticalSection(&g_regLock);
    add_marker((ID3D11Texture2D *)*out, ch, (const D3D11_TEXTURE2D_DESC *)&d, fmt, flags,
               copy_pixels(init[0].pSysMem, init[0].SysMemPitch, d.Width, d.Height), "CreateTexture2D1");
    LeaveCriticalSection(&g_regLock);
    return hr;
}

static void after_create_srv(ID3D11Resource *res, ID3D11ShaderResourceView *v)
{
    InterlockedIncrement(&g_stat[ST_SRV]);
    check_present_hook();
    if (!res || !v || !g_markerCount) return;
    EnterCriticalSection(&g_regLock);
    int m = find_marker_by_tex(res);
    if (m >= 0) register_view(v, m);
    LeaveCriticalSection(&g_regLock);
}

static HRESULT STDMETHODCALLTYPE hk_CreateSRV(ID3D11Device *dev, ID3D11Resource *res,
                                              const D3D11_SHADER_RESOURCE_VIEW_DESC *desc, ID3D11ShaderResourceView **out)
{
    PFN_CreateSRV o = (PFN_CreateSRV)next_of(dev, S_CSRV, HK_CSRV);
    if (!o) return E_FAIL;
    if (t_in[HK_CSRV]) return o(dev, res, desc, out);
    t_in[HK_CSRV]++;
    HRESULT hr = o(dev, res, desc, out);
    t_in[HK_CSRV]--;
    if (SUCCEEDED(hr) && out) after_create_srv(res, *out);
    return hr;
}

static HRESULT STDMETHODCALLTYPE hk_CreateSRV1(ID3D11Device3 *dev, ID3D11Resource *res,
                                               const D3D11_SHADER_RESOURCE_VIEW_DESC1 *desc, ID3D11ShaderResourceView1 **out)
{
    PFN_CreateSRV1 o = (PFN_CreateSRV1)next_of(dev, S_CSRV1, HK_CSRV1);
    if (!o) return E_FAIL;
    if (t_in[HK_CSRV1]) return o(dev, res, desc, out);
    t_in[HK_CSRV1]++;
    HRESULT hr = o(dev, res, desc, out);
    t_in[HK_CSRV1]--;
    if (SUCCEEDED(hr) && out) after_create_srv(res, (ID3D11ShaderResourceView *)*out);
    return hr;
}

/* ------------------------------------------------------------------ */
/* Immediate contexts of the devices that own our textures             */
/* ------------------------------------------------------------------ */
/* Present does not have to come from the device the game draws with: NVIDIA's frame generation
 * (NvPresent64.dll) shows the frames with a device and swap chain of its own, possibly on a thread of
 * its own. So every texture is handled with the context of the device it belongs to, and if that is not
 * the presenting device the runtime is told to synchronise that context. */
typedef struct { ID3D11Device *dev; ID3D11DeviceContext *ctx; DWORD lastUse, readyAt; int shared, refused; } DeviceCtx;
static DeviceCtx g_ctx[4];
static const GUID kIID_ID3D11Multithread = { 0x9b7e4e00, 0x342c, 0x4106, { 0xa1, 0x9f, 0x4f, 0x27, 0x04, 0xf6, 0x89, 0xf0 } };

/* Present only, one thread at a time. NULL: not usable (yet). */
static ID3D11DeviceContext *context_of(ID3D11Device *dev, ID3D11Device *presenting, DWORD now)
{
    DeviceCtx *e = NULL, *old = &g_ctx[0];
    if (!dev) return NULL;
    for (int i = 0; i < 4 && !e; i++) {
        if (g_ctx[i].dev == dev) e = &g_ctx[i];
        else if (!g_ctx[i].dev || (old->dev && (LONG)(g_ctx[i].lastUse - old->lastUse) < 0)) old = &g_ctx[i];
    }
    if (!e) {
        ID3D11DeviceContext *ctx = NULL;
        ID3D11Device_GetImmediateContext(dev, &ctx);
        if (!ctx) return NULL;
        e = old;
        if (e->ctx) ID3D11DeviceContext_Release(e->ctx);
        if (e->dev) ID3D11Device_Release(e->dev);
        memset(e, 0, sizeof *e);
        e->dev = dev; ID3D11Device_AddRef(dev);
        e->ctx = ctx; /* keeps the reference from GetImmediateContext */
    }
    e->lastUse = now;
    if (dev == presenting || e->refused) return e->refused && dev != presenting ? NULL : e->ctx;
    if (!e->shared) {
        ID3D11Multithread *mt = NULL;
        if ((ID3D11Device_GetCreationFlags(dev) & D3D11_CREATE_DEVICE_SINGLETHREADED) ||
            FAILED(ID3D11DeviceContext_QueryInterface(e->ctx, &kIID_ID3D11Multithread, (void **)&mt)) || !mt) {
            e->refused = 1;
            nph_log(2, "the game's device %p cannot be used from the presenting thread", (void *)dev);
            return NULL;
        }
        ID3D11Multithread_SetMultithreadProtected(mt, TRUE);
        ID3D11Multithread_Release(mt);
        e->shared = 1;
        e->readyAt = now + 100; /* let calls that began without the protection finish */
        nph_log(0, "the game draws with device %p but device %p presents (frame generation?)", (void *)dev, (void *)presenting);
    }
    return (LONG)(now - e->readyAt) < 0 ? NULL : e->ctx;
}

/* ------------------------------------------------------------------ */
/* Candidate textures: created without data, checked by GPU readback   */
/* ------------------------------------------------------------------ */
#define MAX_CAND 96
typedef struct {
    ID3D11Texture2D *tex;      /* we hold one reference */
    ID3D11Device *dev;         /* device it belongs to (the texture keeps it alive) */
    ID3D11Texture2D *probe;    /* 1-row staging copy */
    D3D11_TEXTURE2D_DESC d;
    DWORD created, issued;
    int probes;
    int busy;                  /* being looked at by the presenting thread */
} Candidate;
static Candidate g_cand[MAX_CAND];
static CRITICAL_SECTION g_candLock;

static int candidate_desc(const D3D11_TEXTURE2D_DESC *d)
{
    return desc_usable(d) && d->Width >= 64 && d->Height >= 16 && d->MipLevels == 1 && d->ArraySize == 1 &&
           d->Usage == D3D11_USAGE_DEFAULT && d->BindFlags == D3D11_BIND_SHADER_RESOURCE &&
           d->CPUAccessFlags == 0 && d->MiscFlags == 0;
}

static void drop_candidate(Candidate *c)
{
    if (c->probe) ID3D11Texture2D_Release(c->probe);
    if (c->tex) ID3D11Texture2D_Release(c->tex);
    memset(c, 0, sizeof *c);
}

static void add_candidate(ID3D11Texture2D *tex, const D3D11_TEXTURE2D_DESC *d)
{
    EnterCriticalSection(&g_candLock);
    int slot = -1, oldest = -1;
    for (int i = 0; i < MAX_CAND; i++) {
        if (!g_cand[i].tex) { slot = i; break; }
        if (g_cand[i].busy) continue;
        if (oldest < 0 || (LONG)(g_cand[i].created - g_cand[oldest].created) < 0) oldest = i;
    }
    if (slot < 0) { drop_candidate(&g_cand[oldest]); slot = oldest; }
    Candidate *c = &g_cand[slot];
    c->tex = tex;
    ID3D11Texture2D_AddRef(tex);
    ID3D11Texture2D_GetDevice(tex, &c->dev);
    if (c->dev) ID3D11Device_Release(c->dev);
    c->d = *d;
    c->created = GetTickCount();
    InterlockedIncrement(&g_stat[ST_CAND]);
    LeaveCriticalSection(&g_candLock);
}

static ID3D11Texture2D *make_staging(ID3D11Device *dev, const D3D11_TEXTURE2D_DESC *src, UINT h)
{
    D3D11_TEXTURE2D_DESC s = *src;
    s.Height = h; s.MipLevels = 1; s.ArraySize = 1;
    s.Usage = D3D11_USAGE_STAGING; s.BindFlags = 0; s.CPUAccessFlags = D3D11_CPU_ACCESS_READ; s.MiscFlags = 0;
    PFN_CreateTexture2D o = (PFN_CreateTexture2D)real_of(dev, S_CT2D); /* our own texture: past all hooks */
    ID3D11Texture2D *t = NULL;
    HRESULT hr = o ? o(dev, &s, NULL, &t) : ID3D11Device_CreateTexture2D(dev, &s, NULL, &t);
    return SUCCEEDED(hr) ? t : NULL;
}

/* Full synchronous readback of the placeholder (once per detected marker). */
static uint8_t *read_whole(ID3D11Device *dev, ID3D11DeviceContext *ctx, ID3D11Texture2D *tex, const D3D11_TEXTURE2D_DESC *d)
{
    ID3D11Texture2D *st = make_staging(dev, d, d->Height);
    if (!st) return NULL;
    uint8_t *px = NULL;
    ID3D11DeviceContext_CopyResource(ctx, (ID3D11Resource *)st, (ID3D11Resource *)tex);
    D3D11_MAPPED_SUBRESOURCE ms;
    if (SUCCEEDED(ID3D11DeviceContext_Map(ctx, (ID3D11Resource *)st, 0, D3D11_MAP_READ, 0, &ms))) {
        px = copy_pixels(ms.pData, ms.RowPitch, d->Width, d->Height);
        ID3D11DeviceContext_Unmap(ctx, (ID3D11Resource *)st, 0);
    }
    ID3D11Texture2D_Release(st);
    return px;
}

/* Returns 1 when there is nothing left to do with this candidate. */
static int probe_candidate(Candidate *c, ID3D11DeviceContext *ctx, DWORD now, int *copies)
{
    static const DWORD due[] = { 150, 1000, 3000, 8000 };
    if (c->issued) {
        D3D11_MAPPED_SUBRESOURCE ms;
        HRESULT hr = ID3D11DeviceContext_Map(ctx, (ID3D11Resource *)c->probe, 0, D3D11_MAP_READ, D3D11_MAP_FLAG_DO_NOT_WAIT, &ms);
        if (hr == DXGI_ERROR_WAS_STILL_DRAWING && (DWORD)(now - c->issued) < 2000) return 0;
        int ch = -1;
        uint32_t fmt = 0, flags = 0;
        if (SUCCEEDED(hr)) {
            ch = match_marker((const uint8_t *)ms.pData, &fmt, &flags);
            ID3D11DeviceContext_Unmap(ctx, (ID3D11Resource *)c->probe, 0);
        }
        c->issued = 0;
        c->probes++;
        InterlockedIncrement(&g_stat[ST_PROBE]);
        if (ch >= 0 && ch < NPH_MAX_CHANNELS) {
            uint8_t *sb = read_whole(c->dev, ctx, c->tex, &c->d);
            EnterCriticalSection(&g_regLock);
            add_marker(c->tex, ch, &c->d, fmt, flags, sb, "GPU readback");
            LeaveCriticalSection(&g_regLock);
            return 1;
        }
        return c->probes >= (int)(sizeof due / sizeof due[0]);
    }
    if (refcount((IUnknown *)c->tex) <= 1) return 1; /* the game freed it */
    if ((DWORD)(now - c->created) < due[c->probes] || *copies >= 16) return 0;
    if (!c->probe && !(c->probe = make_staging(c->dev, &c->d, 1))) return 1;
    D3D11_BOX box = { 0, 0, 0, c->d.Width, 1, 1 };
    ID3D11DeviceContext_CopySubresourceRegion(ctx, (ID3D11Resource *)c->probe, 0, 0, 0, 0, (ID3D11Resource *)c->tex, 0, &box);
    c->issued = now ? now : 1;
    ++*copies;
    return 0;
}

static void process_candidates(ID3D11Device *presenting)
{
    DWORD now = GetTickCount();
    int copies = 0;
    for (int i = 0; i < MAX_CAND; i++) {
        Candidate *c = &g_cand[i];
        if (!c->tex) continue;
        /* not holding the lock during D3D11 calls: a thread that creates a texture may hold D3D11's own */
        EnterCriticalSection(&g_candLock);
        int use = c->tex != NULL;
        c->busy = use;
        LeaveCriticalSection(&g_candLock);
        if (!use) continue;
        ID3D11DeviceContext *ctx = context_of(c->dev, presenting, now);
        int done = ctx && probe_candidate(c, ctx, now, &copies);
        EnterCriticalSection(&g_candLock);
        c->busy = 0;
        if (done) drop_candidate(c);
        LeaveCriticalSection(&g_candLock);
    }
}

/* ------------------------------------------------------------------ */
/* Frame upload (immediate context, right before the game presents)    */
/* ------------------------------------------------------------------ */
static void write_texture(ID3D11DeviceContext *ctx, Marker *m, const uint8_t *src, UINT w, UINT h, UINT stride)
{
    D3D11_BOX box = { 0, 0, 0, w, h, 1 };
    ID3D11DeviceContext_UpdateSubresource(ctx, (ID3D11Resource *)m->tex, 0, &box, src, stride, 0);
}

static void update_markers(ID3D11Device *presenting)
{
    DWORD now = GetTickCount();
    for (int i = 0; i < MAX_MARKERS; i++) {
        if (!g_markerUsed[i]) continue;
        Marker *m = &g_markers[i];
        ID3D11DeviceContext *ctx = context_of(m->dev, presenting, now);
        if (!ctx) continue;
        NphHeader *hdr = channel_open(m->channel);
        if (!hdr) continue;
        hdr->texWidth = m->width;
        hdr->texHeight = m->height;
        hdr->texFormat = m->fmt;
        hdr->consumerFlags = m->flags;
        hdr->consumerTick = now ? now : 1;

        int alive = hdr->producerTick != 0 && (DWORD)(now - hdr->producerTick) < 2000;
        if (alive) {
            int64_t id = hdr->frameId;
            /* re-send at least once a second in case the game re-uploads the placeholder */
            if (id == m->lastFrameId && (DWORD)(now - m->lastUpload) < 1000) continue;
            MemoryBarrier();
            uint32_t front = hdr->frontIndex & 1;
            uint32_t w = hdr->frameWidth, h = hdr->frameHeight, stride = hdr->frameStride;
            if (w == 0 || h == 0 || w > NPH_MAX_W || h > NPH_MAX_H || stride < w * 4 || (uint64_t)stride * h > NPH_BUF_BYTES)
                continue;
            if (w > m->width) w = m->width;
            if (h > m->height) h = m->height;
            const uint8_t *src = g_channels[m->channel].base + NPH_HEADER_BYTES + (size_t)front * NPH_BUF_BYTES;
            write_texture(ctx, m, src, w, h, stride);
            if (m->showingStandby) nph_log(0, "channel %d: showing frames from the tray app (%ux%u)", m->channel, w, h);
            m->lastFrameId = id;
            m->lastUpload = now;
            m->showingStandby = 0;
            InterlockedIncrement(&g_stat[ST_UPLOAD]);
        } else if (!m->showingStandby) {
            if (m->standby) write_texture(ctx, m, m->standby, m->width, m->height, m->width * 4);
            m->showingStandby = 1;
            m->lastFrameId = -1;
            nph_log(0, "channel %d: tray app not running, showing placeholder", m->channel);
        }
    }
}

/* ------------------------------------------------------------------ */
/* Present: find the game's device, probe, upload, housekeeping        */
/* ------------------------------------------------------------------ */

static void hook_device(ID3D11Device *dev)
{
    hook_slot(dev, S_CT2D, (void *)hk_CreateTexture2D, "ID3D11Device::CreateTexture2D");
    hook_slot(dev, S_CSRV, (void *)hk_CreateSRV, "ID3D11Device::CreateShaderResourceView");
    ID3D11Device3 *dev3 = NULL;
    if (SUCCEEDED(ID3D11Device_QueryInterface(dev, &kIID_ID3D11Device3, (void **)&dev3)) && dev3) {
        hook_slot(dev3, S_CT2D1, (void *)hk_CreateTexture2D1, "ID3D11Device3::CreateTexture2D1");
        hook_slot(dev3, S_CSRV1, (void *)hk_CreateSRV1, "ID3D11Device3::CreateShaderResourceView1");
        ID3D11Device3_Release(dev3);
    }
}

static void on_present(IDXGISwapChain *sc)
{
    static volatile LONG working;
    static ID3D11Device *lastDev; /* only compared */
    InterlockedIncrement(&g_stat[ST_PRESENT]);
    if (InterlockedCompareExchange(&working, 1, 0)) return; /* another swap chain is at it on another thread */
    ID3D11Device *dev = NULL;
    if (SUCCEEDED(IDXGISwapChain_GetDevice(sc, &IID_ID3D11Device, (void **)&dev)) && dev) {
        if (dev != lastDev) {
            static int logged;
            if (logged++ < 10) nph_log(0, "swap chain %p presents with D3D11 device %p", (void *)sc, (void *)dev);
            lastDev = dev;
            hook_device(dev); /* normally done already: the device vtable is shared */
        }
        process_candidates(dev);
        if (g_markerCount) update_markers(dev);
        ID3D11Device_Release(dev);
    }
    static DWORD lastGc, lastStats;
    static LONG prev[ST_COUNT];
    DWORD now = GetTickCount();
    if (g_markerCount && (DWORD)(now - lastGc) > 5000) { lastGc = now; collect_garbage(); }
    if ((DWORD)(now - lastStats) > 30000) {
        lastStats = now;
        char line[700]; int len = 0;
        for (int i = 0; i < ST_COUNT && len < 660; i++)
            len += snprintf(line + len, sizeof line - len, "%s %ld (+%ld), ", g_statName[i], g_stat[i], g_stat[i] - prev[i]);
        memcpy(prev, (const void *)g_stat, sizeof prev);
        nph_log(0, "stats: %smarkers %ld", line, g_markerCount);
    }
    InterlockedExchange(&working, 0);
}

static HRESULT STDMETHODCALLTYPE hk_Present(IDXGISwapChain *sc, UINT sync, UINT flags);
static HRESULT STDMETHODCALLTYPE hk_Present1(IDXGISwapChain1 *sc, UINT sync, UINT flags, const DXGI_PRESENT_PARAMETERS *pp);
static EntryHook g_present = { .what = "IDXGISwapChain::Present", .hook = (void *)hk_Present };
static EntryHook g_present1 = { .what = "IDXGISwapChain1::Present1", .hook = (void *)hk_Present1 };

/* Present and Present1 share one nesting counter: one may be implemented with the other. */
static void *next_present(const EntryHook *h) { return t_in[HK_PRES] && h->real ? h->real : h->next; }

static void after_present(void)
{
    keep_entry(&g_present);
    keep_entry(&g_present1);
    check_hooks();
}

static HRESULT STDMETHODCALLTYPE hk_Present(IDXGISwapChain *sc, UINT sync, UINT flags)
{
    PFN_Present o = (PFN_Present)next_present(&g_present);
    if (t_in[HK_PRES]) return o(sc, sync, flags);
    t_in[HK_PRES]++;
    if (!(flags & DXGI_PRESENT_TEST)) on_present(sc);
    HRESULT hr = o(sc, sync, flags);
    after_present();
    t_in[HK_PRES]--;
    return hr;
}

static HRESULT STDMETHODCALLTYPE hk_Present1(IDXGISwapChain1 *sc, UINT sync, UINT flags, const DXGI_PRESENT_PARAMETERS *pp)
{
    PFN_Present1 o = (PFN_Present1)next_present(&g_present1);
    if (t_in[HK_PRES]) return o(sc, sync, flags, pp);
    t_in[HK_PRES]++;
    if (!(flags & DXGI_PRESENT_TEST)) on_present((IDXGISwapChain *)sc);
    HRESULT hr = o(sc, sync, flags, pp);
    after_present();
    t_in[HK_PRES]--;
    return hr;
}

/* An overlay may also write over our jump outside of Present (when the game makes a new swap chain),
 * and then Present may not reach us any more. Called from the view hook, which the game uses all the
 * time: look at the entries when no Present has come for a second. */
static void check_present_hook(void)
{
    static volatile LONG lastTick, lastCount;
    LONG now = (LONG)GetTickCount(), tick = lastTick;
    if (now - tick < 1000 || InterlockedCompareExchange(&lastTick, now, tick) != tick) return;
    LONG count = g_stat[ST_PRESENT];
    if (count && count == lastCount) { keep_entry(&g_present); keep_entry(&g_present1); }
    lastCount = count;
}

static LRESULT CALLBACK dummy_wndproc(HWND h, UINT m, WPARAM w, LPARAM l) { return DefWindowProcW(h, m, w, l); }

static int install_hooks(void)
{
    HMODULE pin;
    if (!GetModuleHandleW(L"d3d11.dll")) LoadLibraryW(L"d3d11.dll");
    GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_PIN, L"d3d11.dll", &pin);
    GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_PIN, L"dxgi.dll", &pin);
    /* our hooks stay in place until the game exits, so this DLL must stay too */
    GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_PIN | GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS, (LPCWSTR)(void *)g_self, &pin);
    image_open(&g_dxgi, GetModuleHandleW(L"dxgi.dll"));
    image_open(&g_d3d11, GetModuleHandleW(L"d3d11.dll"));

    WNDCLASSW wc = { 0 };
    wc.lpfnWndProc = dummy_wndproc;
    wc.hInstance = g_self;
    wc.lpszClassName = L"NowPlayingHUDDummy";
    RegisterClassW(&wc);
    HWND wnd = CreateWindowExW(0, wc.lpszClassName, L"", WS_OVERLAPPEDWINDOW, 0, 0, 64, 64, NULL, NULL, g_self, NULL);

    DXGI_SWAP_CHAIN_DESC sd = { 0 };
    sd.BufferDesc.Width = 64;
    sd.BufferDesc.Height = 64;
    sd.BufferDesc.Format = DXGI_FORMAT_R8G8B8A8_UNORM;
    sd.SampleDesc.Count = 1;
    sd.BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT;
    sd.BufferCount = 1;
    sd.OutputWindow = wnd;
    sd.Windowed = TRUE;
    sd.SwapEffect = DXGI_SWAP_EFFECT_DISCARD;

    ID3D11Device *dev = NULL;
    ID3D11DeviceContext *ctx = NULL;
    IDXGISwapChain *sc = NULL;
    HiddenSlot hidden[MAX_HIDDEN];
    int hiddenN = hide_foreign_hooks(&g_dxgi, hidden);
    HRESULT hr = D3D11CreateDeviceAndSwapChain(NULL, D3D_DRIVER_TYPE_HARDWARE, NULL, 0, NULL, 0, D3D11_SDK_VERSION,
                                               &sd, &sc, &dev, NULL, &ctx);
    if (FAILED(hr))
        hr = D3D11CreateDeviceAndSwapChain(NULL, D3D_DRIVER_TYPE_WARP, NULL, 0, NULL, 0, D3D11_SDK_VERSION,
                                           &sd, &sc, &dev, NULL, &ctx);
    unhide_foreign_hooks(hidden, hiddenN);
    if (FAILED(hr)) {
        nph_log(2, "D3D11CreateDeviceAndSwapChain failed (0x%08lx)", (unsigned long)hr);
        if (wnd) DestroyWindow(wnd);
        return 0;
    }
    IDXGISwapChain1 *sc1 = NULL;
    if (SUCCEEDED(IDXGISwapChain_QueryInterface(sc, &IID_IDXGISwapChain1, (void **)&sc1)) && sc1) {
        hook_entry(&g_dxgi, &VT(sc1)[S_PRES], &g_present);
        hook_entry(&g_dxgi, &VT(sc1)[S_PRES1], &g_present1);
        IDXGISwapChain1_Release(sc1);
    } else {
        nph_log(2, "IDXGISwapChain1 not available");
    }
    /* The device vtable is static and usually shared with the game's device. */
    hook_device(dev);
    nph_log(0, "hooks armed, waiting for the game's next Present");

    IDXGISwapChain_Release(sc);
    ID3D11DeviceContext_Release(ctx);
    ID3D11Device_Release(dev);
    DestroyWindow(wnd);
    return 1;
}

/* ------------------------------------------------------------------ */
/* Exports                                                             */
/* ------------------------------------------------------------------ */
static volatile LONG g_initialized;

/* SCS SDK telemetry plugin entry point. */
__declspec(dllexport) scs_result_t __stdcall scs_telemetry_init(const scs_u32_t version, const void *params)
{
    if (params && version >= 0x00010000u) {
        const scs_sdk_init_params_v100_t *p = (const scs_sdk_init_params_v100_t *)params;
        g_gameLog = p->log;
        nph_log(0, "loaded into %s (%s)", p->game_name ? p->game_name : "?", p->game_id ? p->game_id : "?");
    }
    if (InterlockedExchange(&g_initialized, 1) == 0) install_hooks();
    return SCS_RESULT_ok;
}

__declspec(dllexport) void __stdcall scs_telemetry_shutdown(void)
{
    char line[512]; int len = 0;
    for (int i = 0; i < ST_COUNT && len < 480; i++) len += snprintf(line + len, sizeof line - len, "%s %ld, ", g_statName[i], g_stat[i]);
    nph_log(0, "shutdown: %smarkers %ld", line, g_markerCount);
    /* Hooks stay installed: other code may still hold the originals we forward to. */
    g_gameLog = NULL;
}

/* Used by the test harness (no SCS SDK). */
__declspec(dllexport) int __stdcall nph_init_standalone(void)
{
    if (InterlockedExchange(&g_initialized, 1) == 0) return install_hooks();
    return 1;
}

BOOL WINAPI DllMain(HINSTANCE inst, DWORD reason, LPVOID reserved)
{
    (void)reserved;
    if (reason == DLL_PROCESS_ATTACH) {
        g_self = inst;
        DisableThreadLibraryCalls(inst);
        InitializeCriticalSection(&g_logLock);
        InitializeCriticalSection(&g_regLock);
        InitializeCriticalSection(&g_hookLock);
        InitializeCriticalSection(&g_candLock);
        open_log_file();
        nph_log(0, "ETS2/ATS NowPlayingHUD plugin v" NPH_PLUGIN_VERSION);
    }
    return TRUE;
}
