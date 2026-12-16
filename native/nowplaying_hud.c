/*
 * ETS2/ATS NowPlayingHUD - in-game plugin (SCS SDK telemetry plugin DLL)
 *
 * Put the DLL into  <game>/bin/win_x64/plugins/
 *
 * How it works
 *  - SCS UI files cannot run code, so the widget is a texture: the game-side mod
 *    adds a frame to the HUD (/ui/adviser_gps.sii) showing a placeholder texture
 *    whose first pixels contain the NPHUDTX1 tag.
 *  - On load the plugin creates a throw-away D3D11 device and patches the shared
 *    D3D11 vtables (texture creation, uploads, copies, PSSetShaderResources) of the
 *    game device found via Present. The game uses these vtables, so the patches
 *    see the game's calls. Texture creation recognises the tagged placeholder,
 *    forces it to be a 1-mip DEFAULT texture and remembers it.
 *  - Right before the game presents, the newest frame from the tray app
 *    (shared memory, see nph_shared.h) is uploaded into that texture.
 *    When the tray app is not running, the original (transparent) placeholder is shown.
 */
#define COBJMACROS
#define WIN32_LEAN_AND_MEAN
#define CINTERFACE
#include <windows.h>
#include <d3d11_3.h>
#include <dxgi1_2.h>
#include <stddef.h>
#include <stdint.h>
#include <stdio.h>
#include <stdarg.h>
#include <string.h>
#include "nph_shared.h"

#define NPH_PLUGIN_VERSION "0.1.0"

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
#define MAX_STAGING 16
#define MAX_MAPS    32

typedef struct {
    ID3D11Texture2D *tex;      /* we hold one reference */
    int channel;
    UINT width, height;
    uint32_t fmt;              /* NPH_FMT_* */
    uint32_t flags;            /* NPH_TAGF_* from the placeholder tag */
    int dynamic;               /* USAGE_DYNAMIC: written with Map(WRITE_DISCARD) */
    uint8_t *standby;          /* copy of the placeholder pixels (tightly packed) */
    int64_t lastFrameId;
    DWORD lastUpload;
    int showingStandby;
} Marker;

typedef struct {
    ID3D11ShaderResourceView *volatile srv; /* we hold one reference */
    volatile LONG marker;
} ViewSlot;

typedef struct {               /* staging texture that carried the placeholder */
    ID3D11Resource *res;       /* we hold one reference */
    int channel;
    uint32_t fmt, flags;
    UINT w, h;
    uint8_t *standby;
} StagingMarker;

static CRITICAL_SECTION g_regLock;
static Marker g_markers[MAX_MARKERS];
static volatile LONG g_markerUsed[MAX_MARKERS];
static volatile LONG g_markerCount;
static ViewSlot g_views[MAX_VIEWS];
static volatile LONG g_viewCount;   /* highest used slot + 1 */
static volatile LONG g_anyViews;
static volatile LONG g_scanViews;   /* frames left to look for views of late-found markers */
static StagingMarker g_staging[MAX_STAGING];
static volatile LONG g_stagingCount;

static volatile LONG g_stat[16];
enum { ST_TEX, ST_TEX1, ST_SRV, ST_UPD, ST_UPD1, ST_MAP, ST_COPY, ST_PSSRV, ST_EXEC, ST_BIND, ST_CAND, ST_PROBE, ST_UPLOAD, ST_PRESENT, ST_COUNT };
_Static_assert(ST_COUNT <= 16, "stats");
static const char *g_statName[] = { "CreateTexture2D", "CreateTexture2D1", "CreateSRV", "UpdateSubresource",
                                    "UpdateSubresource1", "Map(tex)", "Copy", "PSSetSRV(imm)", "ExecuteCommandList",
                                    "marker binds", "candidates", "probes", "frame uploads", "Present" };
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
        m->dynamic = d->Usage == D3D11_USAGE_DYNAMIC;
        m->standby = standby;
        m->lastFrameId = -1;
        m->showingStandby = 1;
        InterlockedExchange(&g_markerUsed[i], 1);
        InterlockedIncrement(&g_markerCount);
        InterlockedExchange(&g_scanViews, 1200);
        nph_log(0, "marker texture detected via %s: channel %d, %ux%u, %s%s, mips %u, flags 0x%x, tex=%p", how, channel,
                d->Width, d->Height, m->fmt == NPH_FMT_RGBA ? "RGBA" : "BGRA", m->dynamic ? " dynamic" : "",
                d->MipLevels, flags, (void *)tex);
        if (d->MipLevels > 1) nph_log(1, "marker texture has %u mips; only the largest one is updated", d->MipLevels);
        return i;
    }
    free(standby);
    nph_log(1, "too many marker textures, ignoring one");
    return -1;
}

/* Register a texture found after creation (copy / update / map paths). */
static void add_marker_late(ID3D11Resource *res, int ch, uint32_t fmt, uint32_t flags, const void *data, UINT pitch,
                            uint8_t *ownedStandby, const char *how)
{
    D3D11_RESOURCE_DIMENSION dim;
    ID3D11Resource_GetType(res, &dim);
    if (dim != D3D11_RESOURCE_DIMENSION_TEXTURE2D) { free(ownedStandby); return; }
    ID3D11Texture2D *t = (ID3D11Texture2D *)res;
    D3D11_TEXTURE2D_DESC d;
    ID3D11Texture2D_GetDesc(t, &d);
    if (!desc_usable(&d) || !(d.BindFlags & D3D11_BIND_SHADER_RESOURCE) || d.Usage == D3D11_USAGE_IMMUTABLE) {
        diag_texture(how, &d, data, pitch, ch);
        nph_log(1, "marker found via %s but the texture cannot be updated (fmt %d usage %d bind 0x%x)", how,
                (int)d.Format, (int)d.Usage, d.BindFlags);
        free(ownedStandby);
        return;
    }
    uint8_t *sb = ownedStandby ? ownedStandby : copy_pixels(data, pitch, d.Width, d.Height);
    EnterCriticalSection(&g_regLock);
    add_marker(t, ch, &d, fmt, flags, sb, how);
    LeaveCriticalSection(&g_regLock);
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
    InterlockedExchange(&g_anyViews, 1);
    nph_log(0, "marker view registered: channel %d srv=%p", g_markers[m].channel, (void *)v);
}

/* Render thread only: drop markers/views/staging copies nobody but us references. */
static ULONG refcount(IUnknown *u) { IUnknown_AddRef(u); return IUnknown_Release(u); }

static void collect_garbage(void)
{
    EnterCriticalSection(&g_regLock);
    for (LONG i = 0; i < g_viewCount; i++) {
        ID3D11ShaderResourceView *v = g_views[i].srv;
        if (v && refcount((IUnknown *)v) <= 1) { g_views[i].srv = NULL; ID3D11ShaderResourceView_Release(v); }
    }
    int markerWithoutView = 0;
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
        } else {
            markerWithoutView = 1;
        }
    }
    if (markerWithoutView && g_scanViews < 300) InterlockedExchange(&g_scanViews, 300);
    for (LONG i = 0; i < g_stagingCount; i++) {
        StagingMarker *s = &g_staging[i];
        if (s->res && refcount((IUnknown *)s->res) <= 1) {
            ID3D11Resource_Release(s->res);
            free(s->standby);
            memset(s, 0, sizeof *s);
        }
    }
    LeaveCriticalSection(&g_regLock);
}

/* ------------------------------------------------------------------ */
/* Hook table: originals are kept per (vtable, slot)                   */
/* ------------------------------------------------------------------ */
/* D3D11 immediate contexts have per-device vtables allocated on the heap,
 * and the game creates its device before plugins are loaded. So we hook
 * IDXGISwapChain::Present (static vtable in dxgi.dll) and, from there, patch
 * the game's real device and immediate context. */
#define MAX_HOOKS 64
typedef struct { void **vtbl; size_t slot; void *volatile orig; void *hook; const char *what; LONG rehooks; } HookEntry;
static HookEntry g_hooks[MAX_HOOKS];
static volatile LONG g_hookN;
static CRITICAL_SECTION g_hookLock;

#define VT(obj) (*(void ***)(obj))
#define SLOT(type, field) (offsetof(type, field) / sizeof(void *))

static inline void *orig_of(void *obj, size_t slot)
{
    void **vt = VT(obj);
    LONG n = g_hookN;
    for (LONG i = 0; i < n; i++)
        if (g_hooks[i].vtbl == vt && g_hooks[i].slot == slot) return g_hooks[i].orig;
    return NULL;
}

static void hook_slot(void *obj, size_t slot, void *hook, const char *what)
{
    void **vt = VT(obj);
    EnterCriticalSection(&g_hookLock);
    int known = 0;
    for (LONG i = 0; i < g_hookN; i++) if (g_hooks[i].vtbl == vt && g_hooks[i].slot == slot) { known = 1; break; }
    if (!known && g_hookN < MAX_HOOKS && vt[slot] != hook) {
        HookEntry *e = &g_hooks[g_hookN];
        e->vtbl = vt; e->slot = slot; e->orig = vt[slot]; e->hook = hook; e->what = what;
        MemoryBarrier();
        InterlockedIncrement(&g_hookN); /* publish the original before the hook goes live */
        DWORD old;
        if (VirtualProtect(&vt[slot], sizeof(void *), PAGE_EXECUTE_READWRITE, &old)) {
            InterlockedExchangePointer(&vt[slot], hook);
            VirtualProtect(&vt[slot], sizeof(void *), old, &old);
            nph_log(0, "hooked %s (vtable %p slot %u)", what, (void *)vt, (unsigned)slot);
        } else {
            nph_log(2, "VirtualProtect failed for %s", what);
        }
    }
    LeaveCriticalSection(&g_hookLock);
}

/* The D3D11 runtime rewrites some immediate-context vtable entries (e.g. the
 * copy / update functions) while presenting. Put our hooks back, adopting the
 * runtime's new function as the original. Called after every Present. */
static void reapply_hooks(void)
{
    LONG n = g_hookN;
    for (LONG i = 0; i < n; i++) {
        HookEntry *e = &g_hooks[i];
        void *cur = e->vtbl[e->slot];
        if (cur == e->hook) continue;
        e->orig = cur;
        MemoryBarrier();
        DWORD old;
        if (VirtualProtect(&e->vtbl[e->slot], sizeof(void *), PAGE_EXECUTE_READWRITE, &old)) {
            InterlockedExchangePointer(&e->vtbl[e->slot], e->hook);
            VirtualProtect(&e->vtbl[e->slot], sizeof(void *), old, &old);
        }
        if (e->rehooks++ == 0) nph_log(0, "re-hooking %s after each Present (the runtime swaps it)", e->what);
    }
}

typedef HRESULT (STDMETHODCALLTYPE *PFN_CreateTexture2D)(ID3D11Device *, const D3D11_TEXTURE2D_DESC *, const D3D11_SUBRESOURCE_DATA *, ID3D11Texture2D **);
typedef HRESULT (STDMETHODCALLTYPE *PFN_CreateTexture2D1)(ID3D11Device3 *, const D3D11_TEXTURE2D_DESC1 *, const D3D11_SUBRESOURCE_DATA *, ID3D11Texture2D1 **);
typedef HRESULT (STDMETHODCALLTYPE *PFN_CreateSRV)(ID3D11Device *, ID3D11Resource *, const D3D11_SHADER_RESOURCE_VIEW_DESC *, ID3D11ShaderResourceView **);
typedef HRESULT (STDMETHODCALLTYPE *PFN_CreateSRV1)(ID3D11Device3 *, ID3D11Resource *, const D3D11_SHADER_RESOURCE_VIEW_DESC1 *, ID3D11ShaderResourceView1 **);
typedef void (STDMETHODCALLTYPE *PFN_PSSetSRV)(ID3D11DeviceContext *, UINT, UINT, ID3D11ShaderResourceView *const *);
typedef void (STDMETHODCALLTYPE *PFN_Update)(ID3D11DeviceContext *, ID3D11Resource *, UINT, const D3D11_BOX *, const void *, UINT, UINT);
typedef void (STDMETHODCALLTYPE *PFN_Update1)(ID3D11DeviceContext1 *, ID3D11Resource *, UINT, const D3D11_BOX *, const void *, UINT, UINT, UINT);
typedef HRESULT (STDMETHODCALLTYPE *PFN_Map)(ID3D11DeviceContext *, ID3D11Resource *, UINT, D3D11_MAP, UINT, D3D11_MAPPED_SUBRESOURCE *);
typedef void (STDMETHODCALLTYPE *PFN_Unmap)(ID3D11DeviceContext *, ID3D11Resource *, UINT);
typedef void (STDMETHODCALLTYPE *PFN_CopyResource)(ID3D11DeviceContext *, ID3D11Resource *, ID3D11Resource *);
typedef void (STDMETHODCALLTYPE *PFN_CopyRegion)(ID3D11DeviceContext *, ID3D11Resource *, UINT, UINT, UINT, UINT, ID3D11Resource *, UINT, const D3D11_BOX *);
typedef void (STDMETHODCALLTYPE *PFN_CopyRegion1)(ID3D11DeviceContext1 *, ID3D11Resource *, UINT, UINT, UINT, UINT, ID3D11Resource *, UINT, const D3D11_BOX *, UINT);
typedef void (STDMETHODCALLTYPE *PFN_Exec)(ID3D11DeviceContext *, ID3D11CommandList *, BOOL);
typedef HRESULT (STDMETHODCALLTYPE *PFN_Present)(IDXGISwapChain *, UINT, UINT);
typedef HRESULT (STDMETHODCALLTYPE *PFN_Present1)(IDXGISwapChain1 *, UINT, UINT, const DXGI_PRESENT_PARAMETERS *);

#define S_CT2D   SLOT(ID3D11DeviceVtbl, CreateTexture2D)
#define S_CSRV   SLOT(ID3D11DeviceVtbl, CreateShaderResourceView)
#define S_CT2D1  SLOT(ID3D11Device3Vtbl, CreateTexture2D1)
#define S_CSRV1  SLOT(ID3D11Device3Vtbl, CreateShaderResourceView1)
#define S_PSSRV  SLOT(ID3D11DeviceContextVtbl, PSSetShaderResources)
#define S_UPD    SLOT(ID3D11DeviceContextVtbl, UpdateSubresource)
#define S_MAP    SLOT(ID3D11DeviceContextVtbl, Map)
#define S_UNMAP  SLOT(ID3D11DeviceContextVtbl, Unmap)
#define S_COPY   SLOT(ID3D11DeviceContextVtbl, CopyResource)
#define S_COPYR  SLOT(ID3D11DeviceContextVtbl, CopySubresourceRegion)
#define S_UPD1   SLOT(ID3D11DeviceContext1Vtbl, UpdateSubresource1)
#define S_COPYR1 SLOT(ID3D11DeviceContext1Vtbl, CopySubresourceRegion1)
#define S_EXEC   SLOT(ID3D11DeviceContextVtbl, ExecuteCommandList)
#define S_PRES   SLOT(IDXGISwapChain1Vtbl, Present)
#define S_PRES1  SLOT(IDXGISwapChain1Vtbl, Present1)

static const GUID kIID_ID3D11Device3 = { 0xa05c8c37, 0xd2c6, 0x4732, { 0xb3, 0xa0, 0x9c, 0xe0, 0xb0, 0xdc, 0x9a, 0xe6 } };
static const GUID kIID_ID3D11DeviceContext1 = { 0xbb2c6faa, 0xb5fb, 0x4082, { 0x8e, 0x6b, 0x38, 0x8b, 0x8c, 0xfa, 0x90, 0xe1 } };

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
    PFN_CreateTexture2D o = (PFN_CreateTexture2D)orig_of(dev, S_CT2D);
    if (!o) return E_FAIL;
    InterlockedIncrement(&g_stat[ST_TEX]);
    uint32_t fmt = 0, flags = 0;
    int ch = check_create("CreateTexture2D", desc, init, &fmt, &flags);
    if (ch < 0 || !out) {
        HRESULT r = o(dev, desc, init, out);
        if (SUCCEEDED(r) && out && *out && desc && (!init || !init[0].pSysMem) && candidate_desc(desc)) add_candidate(*out, desc);
        return r;
    }
    D3D11_TEXTURE2D_DESC d = *desc;
    d.MipLevels = 1; d.Usage = D3D11_USAGE_DEFAULT; d.CPUAccessFlags = 0;
    d.MiscFlags &= ~(UINT)D3D11_RESOURCE_MISC_GENERATE_MIPS;
    HRESULT hr = o(dev, &d, init, out);
    if (FAILED(hr)) { nph_log(2, "re-creating marker texture failed (0x%08lx)", (unsigned long)hr); return o(dev, desc, init, out); }
    EnterCriticalSection(&g_regLock);
    add_marker(*out, ch, &d, fmt, flags, copy_pixels(init[0].pSysMem, init[0].SysMemPitch, d.Width, d.Height), "CreateTexture2D");
    LeaveCriticalSection(&g_regLock);
    return hr;
}

static HRESULT STDMETHODCALLTYPE hk_CreateTexture2D1(ID3D11Device3 *dev, const D3D11_TEXTURE2D_DESC1 *desc,
                                                     const D3D11_SUBRESOURCE_DATA *init, ID3D11Texture2D1 **out)
{
    PFN_CreateTexture2D1 o = (PFN_CreateTexture2D1)orig_of(dev, S_CT2D1);
    if (!o) return E_FAIL;
    InterlockedIncrement(&g_stat[ST_TEX1]);
    uint32_t fmt = 0, flags = 0;
    int ch = check_create("CreateTexture2D1", (const D3D11_TEXTURE2D_DESC *)desc, init, &fmt, &flags);
    if (ch < 0 || !out) {
        HRESULT r = o(dev, desc, init, out);
        if (SUCCEEDED(r) && out && *out && desc && (!init || !init[0].pSysMem) && candidate_desc((const D3D11_TEXTURE2D_DESC *)desc))
            add_candidate((ID3D11Texture2D *)*out, (const D3D11_TEXTURE2D_DESC *)desc);
        return r;
    }
    D3D11_TEXTURE2D_DESC1 d = *desc;
    d.MipLevels = 1; d.Usage = D3D11_USAGE_DEFAULT; d.CPUAccessFlags = 0;
    d.MiscFlags &= ~(UINT)D3D11_RESOURCE_MISC_GENERATE_MIPS;
    HRESULT hr = o(dev, &d, init, out);
    if (FAILED(hr)) { nph_log(2, "re-creating marker texture (1) failed (0x%08lx)", (unsigned long)hr); return o(dev, desc, init, out); }
    EnterCriticalSection(&g_regLock);
    add_marker((ID3D11Texture2D *)*out, ch, (const D3D11_TEXTURE2D_DESC *)&d, fmt, flags,
               copy_pixels(init[0].pSysMem, init[0].SysMemPitch, d.Width, d.Height), "CreateTexture2D1");
    LeaveCriticalSection(&g_regLock);
    return hr;
}

static void after_create_srv(ID3D11Resource *res, ID3D11ShaderResourceView *v)
{
    InterlockedIncrement(&g_stat[ST_SRV]);
    if (!res || !v || !g_markerCount) return;
    EnterCriticalSection(&g_regLock);
    int m = find_marker_by_tex(res);
    if (m >= 0) register_view(v, m);
    LeaveCriticalSection(&g_regLock);
}

static HRESULT STDMETHODCALLTYPE hk_CreateSRV(ID3D11Device *dev, ID3D11Resource *res,
                                              const D3D11_SHADER_RESOURCE_VIEW_DESC *desc, ID3D11ShaderResourceView **out)
{
    PFN_CreateSRV o = (PFN_CreateSRV)orig_of(dev, S_CSRV);
    if (!o) return E_FAIL;
    HRESULT hr = o(dev, res, desc, out);
    if (SUCCEEDED(hr) && out) after_create_srv(res, *out);
    return hr;
}

static HRESULT STDMETHODCALLTYPE hk_CreateSRV1(ID3D11Device3 *dev, ID3D11Resource *res,
                                               const D3D11_SHADER_RESOURCE_VIEW_DESC1 *desc, ID3D11ShaderResourceView1 **out)
{
    PFN_CreateSRV1 o = (PFN_CreateSRV1)orig_of(dev, S_CSRV1);
    if (!o) return E_FAIL;
    HRESULT hr = o(dev, res, desc, out);
    if (SUCCEEDED(hr) && out) after_create_srv(res, (ID3D11ShaderResourceView *)*out);
    return hr;
}

/* ------------------------------------------------------------------ */
/* Upload paths (late detection)                                       */
/* ------------------------------------------------------------------ */
static void check_update(const char *api, ID3D11Resource *dst, UINT sub, const D3D11_BOX *box, const void *src, UINT pitch)
{
    if (!src || !dst || sub != 0 || (box && (box->left != 0 || box->top != 0))) return;
    uint32_t fmt = 0, flags = 0;
    int ch = match_marker((const uint8_t *)src, &fmt, &flags);
    if (ch < 0 && InterlockedCompareExchange(&g_diagLines, 0, 0) < 80) {
        /* diagnostics only for texture-sized uploads */
        D3D11_RESOURCE_DIMENSION dim;
        ID3D11Resource_GetType(dst, &dim);
        if (dim == D3D11_RESOURCE_DIMENSION_TEXTURE2D) {
            D3D11_TEXTURE2D_DESC d;
            ID3D11Texture2D_GetDesc((ID3D11Texture2D *)dst, &d);
            diag_texture(api, &d, src, pitch, -1);
        }
    }
    if (ch < 0 || ch >= NPH_MAX_CHANNELS) return;
    EnterCriticalSection(&g_regLock);
    int known = find_marker_by_tex(dst) >= 0;
    LeaveCriticalSection(&g_regLock);
    if (!known) add_marker_late(dst, ch, fmt, flags, src, pitch, NULL, api);
}

static void STDMETHODCALLTYPE hk_Update(ID3D11DeviceContext *ctx, ID3D11Resource *dst, UINT sub,
                                        const D3D11_BOX *box, const void *src, UINT pitch, UINT dpitch)
{
    PFN_Update o = (PFN_Update)orig_of(ctx, S_UPD);
    InterlockedIncrement(&g_stat[ST_UPD]);
    check_update("UpdateSubresource", dst, sub, box, src, pitch);
    if (o) o(ctx, dst, sub, box, src, pitch, dpitch);
}

static void STDMETHODCALLTYPE hk_Update1(ID3D11DeviceContext1 *ctx, ID3D11Resource *dst, UINT sub,
                                         const D3D11_BOX *box, const void *src, UINT pitch, UINT dpitch, UINT flags)
{
    PFN_Update1 o = (PFN_Update1)orig_of(ctx, S_UPD1);
    InterlockedIncrement(&g_stat[ST_UPD1]);
    check_update("UpdateSubresource1", dst, sub, box, src, pitch);
    if (o) o(ctx, dst, sub, box, src, pitch, dpitch, flags);
}

/* Mapped texture subresource 0 that might be receiving the placeholder. */
typedef struct { ID3D11Resource *res; void *data; UINT pitch; } MapRec;
static MapRec g_maps[MAX_MAPS];

static HRESULT STDMETHODCALLTYPE hk_Map(ID3D11DeviceContext *ctx, ID3D11Resource *res, UINT sub, D3D11_MAP type,
                                        UINT flags, D3D11_MAPPED_SUBRESOURCE *ms)
{
    PFN_Map o = (PFN_Map)orig_of(ctx, S_MAP);
    if (!o) return E_FAIL;
    HRESULT hr = o(ctx, res, sub, type, flags, ms);
    if (SUCCEEDED(hr) && ms && ms->pData && sub == 0 && res && type != D3D11_MAP_READ) {
        D3D11_RESOURCE_DIMENSION dim;
        ID3D11Resource_GetType(res, &dim);
        if (dim == D3D11_RESOURCE_DIMENSION_TEXTURE2D) {
            InterlockedIncrement(&g_stat[ST_MAP]);
            for (int i = 0; i < MAX_MAPS; i++)
                if (!g_maps[i].res || g_maps[i].res == res) { g_maps[i].res = res; g_maps[i].data = ms->pData; g_maps[i].pitch = ms->RowPitch; break; }
        }
    }
    return hr;
}

static void STDMETHODCALLTYPE hk_Unmap(ID3D11DeviceContext *ctx, ID3D11Resource *res, UINT sub)
{
    PFN_Unmap o = (PFN_Unmap)orig_of(ctx, S_UNMAP);
    if (sub == 0 && res) {
        for (int i = 0; i < MAX_MAPS; i++) {
            if (g_maps[i].res != res) continue;
            MapRec r = g_maps[i];
            g_maps[i].res = NULL;
            uint32_t fmt = 0, flags = 0;
            int ch = match_marker((const uint8_t *)r.data, &fmt, &flags);
            D3D11_TEXTURE2D_DESC d;
            ID3D11Texture2D_GetDesc((ID3D11Texture2D *)res, &d);
            diag_texture("Map", &d, r.data, r.pitch, ch);
            if (ch >= 0 && ch < NPH_MAX_CHANNELS && desc_usable(&d)) {
                if (d.Usage == D3D11_USAGE_STAGING) {
                    EnterCriticalSection(&g_regLock);
                    LONG slot = -1;
                    for (LONG k = 0; k < g_stagingCount; k++) if (g_staging[k].res == res || !g_staging[k].res) { slot = k; break; }
                    if (slot < 0 && g_stagingCount < MAX_STAGING) slot = InterlockedIncrement(&g_stagingCount) - 1;
                    if (slot >= 0 && g_staging[slot].res != res) {
                        StagingMarker *s = &g_staging[slot];
                        s->res = res; ID3D11Resource_AddRef(res);
                        s->channel = ch; s->fmt = fmt_from_dxgi(d.Format, fmt); s->flags = flags;
                        s->w = d.Width; s->h = d.Height;
                        s->standby = copy_pixels(r.data, r.pitch, d.Width, d.Height);
                        nph_log(0, "placeholder seen in staging texture %p (%ux%u), waiting for the copy", (void *)res, d.Width, d.Height);
                    }
                    LeaveCriticalSection(&g_regLock);
                } else {
                    add_marker_late(res, ch, fmt, flags, r.data, r.pitch, NULL, "Map");
                }
            }
            break;
        }
    }
    if (o) o(ctx, res, sub);
}

static void check_copy(ID3D11Resource *dst, ID3D11Resource *src, const char *api)
{
    InterlockedIncrement(&g_stat[ST_COPY]);
    if (!g_stagingCount || !dst || !src) return;
    StagingMarker found = { 0 };
    EnterCriticalSection(&g_regLock);
    for (LONG k = 0; k < g_stagingCount; k++) {
        if (g_staging[k].res == src) {
            found = g_staging[k];
            found.standby = g_staging[k].standby ? copy_pixels(g_staging[k].standby, g_staging[k].w * 4, g_staging[k].w, g_staging[k].h) : NULL;
            break;
        }
    }
    int known = find_marker_by_tex(dst) >= 0;
    LeaveCriticalSection(&g_regLock);
    if (!found.res || known) { free(found.standby); return; }
    add_marker_late(dst, found.channel, found.fmt, found.flags, NULL, 0, found.standby, api);
}

static void STDMETHODCALLTYPE hk_CopyResource(ID3D11DeviceContext *ctx, ID3D11Resource *dst, ID3D11Resource *src)
{
    PFN_CopyResource o = (PFN_CopyResource)orig_of(ctx, S_COPY);
    if (o) o(ctx, dst, src);
    check_copy(dst, src, "CopyResource");
}

static void STDMETHODCALLTYPE hk_CopyRegion(ID3D11DeviceContext *ctx, ID3D11Resource *dst, UINT dsub, UINT x, UINT y, UINT z,
                                            ID3D11Resource *src, UINT ssub, const D3D11_BOX *box)
{
    PFN_CopyRegion o = (PFN_CopyRegion)orig_of(ctx, S_COPYR);
    if (o) o(ctx, dst, dsub, x, y, z, src, ssub, box);
    if (dsub == 0 && ssub == 0 && x == 0 && y == 0) check_copy(dst, src, "CopySubresourceRegion");
}

static void STDMETHODCALLTYPE hk_CopyRegion1(ID3D11DeviceContext1 *ctx, ID3D11Resource *dst, UINT dsub, UINT x, UINT y, UINT z,
                                             ID3D11Resource *src, UINT ssub, const D3D11_BOX *box, UINT flags)
{
    PFN_CopyRegion1 o = (PFN_CopyRegion1)orig_of(ctx, S_COPYR1);
    if (o) o(ctx, dst, dsub, x, y, z, src, ssub, box, flags);
    if (dsub == 0 && ssub == 0 && x == 0 && y == 0) check_copy(dst, src, "CopySubresourceRegion1");
}

/* PSSetShaderResources on the immediate context: only used to know the screen
 * is being drawn. (ATS records most drawing on deferred contexts, whose
 * per-context vtables we cannot reach, so uploads happen at Present.) */
static void STDMETHODCALLTYPE hk_PSSetSRV(ID3D11DeviceContext *ctx, UINT start, UINT n, ID3D11ShaderResourceView *const *views)
{
    PFN_PSSetSRV o = (PFN_PSSetSRV)orig_of(ctx, S_PSSRV);
    InterlockedIncrement(&g_stat[ST_PSSRV]);
    if (views && g_anyViews) {
        LONG count = g_viewCount;
        for (UINT i = 0; i < n; i++) {
            ID3D11ShaderResourceView *v = views[i];
            if (!v) continue;
            for (LONG j = 0; j < count; j++)
                if (g_views[j].srv == v) { InterlockedIncrement(&g_stat[ST_BIND]); break; }
        }
    }
    if (o) o(ctx, start, n, views);
}

/* ------------------------------------------------------------------ */
/* Candidate textures: created without data, checked by GPU readback   */
/* ------------------------------------------------------------------ */
#define MAX_CAND 96
typedef struct {
    ID3D11Texture2D *tex;      /* we hold one reference */
    ID3D11Texture2D *probe;    /* 1-row staging copy */
    D3D11_TEXTURE2D_DESC d;
    DWORD created, issued;
    int probes;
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
    int slot = -1, oldest = 0;
    for (int i = 0; i < MAX_CAND; i++) {
        if (!g_cand[i].tex) { slot = i; break; }
        if ((LONG)(g_cand[i].created - g_cand[oldest].created) < 0) oldest = i;
    }
    if (slot < 0) { drop_candidate(&g_cand[oldest]); slot = oldest; }
    Candidate *c = &g_cand[slot];
    c->tex = tex;
    ID3D11Texture2D_AddRef(tex);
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
    PFN_CreateTexture2D o = (PFN_CreateTexture2D)orig_of(dev, S_CT2D);
    ID3D11Texture2D *t = NULL;
    HRESULT hr = o ? o(dev, &s, NULL, &t) : ID3D11Device_CreateTexture2D(dev, &s, NULL, &t);
    return SUCCEEDED(hr) ? t : NULL;
}

/* Full synchronous readback of the placeholder (once per detected marker). */
static uint8_t *read_whole(ID3D11Device *dev, ID3D11DeviceContext *ctx, ID3D11Texture2D *tex, const D3D11_TEXTURE2D_DESC *d)
{
    ID3D11Texture2D *st = make_staging(dev, d, d->Height);
    if (!st) return NULL;
    PFN_CopyResource oc = (PFN_CopyResource)orig_of(ctx, S_COPY);
    PFN_Map om = (PFN_Map)orig_of(ctx, S_MAP);
    PFN_Unmap ou = (PFN_Unmap)orig_of(ctx, S_UNMAP);
    uint8_t *px = NULL;
    if (oc && om && ou) {
        oc(ctx, (ID3D11Resource *)st, (ID3D11Resource *)tex);
        D3D11_MAPPED_SUBRESOURCE ms;
        if (SUCCEEDED(om(ctx, (ID3D11Resource *)st, 0, D3D11_MAP_READ, 0, &ms))) {
            px = copy_pixels(ms.pData, ms.RowPitch, d->Width, d->Height);
            ou(ctx, (ID3D11Resource *)st, 0);
        }
    }
    ID3D11Texture2D_Release(st);
    return px;
}

static void process_candidates(ID3D11Device *dev, ID3D11DeviceContext *ctx)
{
    PFN_CopyRegion ocr = (PFN_CopyRegion)orig_of(ctx, S_COPYR);
    PFN_Map om = (PFN_Map)orig_of(ctx, S_MAP);
    PFN_Unmap ou = (PFN_Unmap)orig_of(ctx, S_UNMAP);
    if (!ocr || !om || !ou) return;
    static const DWORD due[] = { 150, 1000, 3000, 8000 };
    DWORD now = GetTickCount();
    int issuedThisFrame = 0;
    EnterCriticalSection(&g_candLock);
    for (int i = 0; i < MAX_CAND; i++) {
        Candidate *c = &g_cand[i];
        if (!c->tex) continue;
        if (c->issued) {
            D3D11_MAPPED_SUBRESOURCE ms;
            HRESULT hr = om(ctx, (ID3D11Resource *)c->probe, 0, D3D11_MAP_READ, D3D11_MAP_FLAG_DO_NOT_WAIT, &ms);
            if (hr == DXGI_ERROR_WAS_STILL_DRAWING && (DWORD)(now - c->issued) < 2000) continue;
            int ch = -1;
            uint32_t fmt = 0, flags = 0;
            if (SUCCEEDED(hr)) {
                ch = match_marker((const uint8_t *)ms.pData, &fmt, &flags);
                ou(ctx, (ID3D11Resource *)c->probe, 0);
            }
            c->issued = 0;
            c->probes++;
            InterlockedIncrement(&g_stat[ST_PROBE]);
            if (ch >= 0 && ch < NPH_MAX_CHANNELS) {
                uint8_t *sb = read_whole(dev, ctx, c->tex, &c->d);
                if (sb) { /* our own tag pixels must not stay visible in the placeholder copy */ }
                EnterCriticalSection(&g_regLock);
                add_marker(c->tex, ch, &c->d, fmt, flags, sb, "GPU readback");
                LeaveCriticalSection(&g_regLock);
                drop_candidate(c);
            } else if (c->probes >= (int)(sizeof due / sizeof due[0])) {
                drop_candidate(c);
            }
            continue;
        }
        if (refcount((IUnknown *)c->tex) <= 1) { drop_candidate(c); continue; } /* the game freed it */
        if ((DWORD)(now - c->created) < due[c->probes] || issuedThisFrame >= 16) continue;
        if (!c->probe && !(c->probe = make_staging(dev, &c->d, 1))) { drop_candidate(c); continue; }
        D3D11_BOX box = { 0, 0, 0, c->d.Width, 1, 1 };
        ocr(ctx, (ID3D11Resource *)c->probe, 0, 0, 0, 0, (ID3D11Resource *)c->tex, 0, &box);
        c->issued = now ? now : 1;
        issuedThisFrame++;
    }
    LeaveCriticalSection(&g_candLock);
}

static void STDMETHODCALLTYPE hk_ExecuteCommandList(ID3D11DeviceContext *ctx, ID3D11CommandList *cl, BOOL restore)
{
    PFN_Exec o = (PFN_Exec)orig_of(ctx, S_EXEC);
    InterlockedIncrement(&g_stat[ST_EXEC]);
    if (o) o(ctx, cl, restore);
}

/* ------------------------------------------------------------------ */
/* Frame upload (immediate context, right before the game presents)    */
/* ------------------------------------------------------------------ */
static void write_texture(ID3D11DeviceContext *ctx, Marker *m, const uint8_t *src, UINT w, UINT h, UINT stride)
{
    if (m->dynamic) {
        PFN_Map om = (PFN_Map)orig_of(ctx, S_MAP);
        PFN_Unmap ou = (PFN_Unmap)orig_of(ctx, S_UNMAP);
        D3D11_MAPPED_SUBRESOURCE ms;
        if (!om || !ou || FAILED(om(ctx, (ID3D11Resource *)m->tex, 0, D3D11_MAP_WRITE_DISCARD, 0, &ms))) return;
        for (UINT y = 0; y < m->height; y++) {
            uint8_t *row = (uint8_t *)ms.pData + (size_t)y * ms.RowPitch;
            if (y < h) { memcpy(row, src + (size_t)y * stride, (size_t)w * 4); if (w < m->width) memset(row + w * 4, 0, (size_t)(m->width - w) * 4); }
            else memset(row, 0, (size_t)m->width * 4);
        }
        ou(ctx, (ID3D11Resource *)m->tex, 0);
    } else {
        PFN_Update o = (PFN_Update)orig_of(ctx, S_UPD);
        D3D11_BOX box = { 0, 0, 0, w, h, 1 };
        if (o) o(ctx, (ID3D11Resource *)m->tex, 0, &box, src, stride, 0);
    }
}

static void update_markers(ID3D11DeviceContext *ctx)
{
    DWORD now = GetTickCount();
    for (int i = 0; i < MAX_MARKERS; i++) {
        if (!g_markerUsed[i]) continue;
        Marker *m = &g_markers[i];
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
static ID3D11Device *g_gameDev;
static ID3D11DeviceContext *g_gameCtx;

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
    ID3D11DeviceContext *ctx = NULL;
    ID3D11Device_GetImmediateContext(dev, &ctx);
    if (!ctx) return;
    hook_slot(ctx, S_PSSRV, (void *)hk_PSSetSRV, "PSSetShaderResources");
    hook_slot(ctx, S_UPD, (void *)hk_Update, "UpdateSubresource");
    hook_slot(ctx, S_MAP, (void *)hk_Map, "Map");
    hook_slot(ctx, S_UNMAP, (void *)hk_Unmap, "Unmap");
    hook_slot(ctx, S_COPY, (void *)hk_CopyResource, "CopyResource");
    hook_slot(ctx, S_COPYR, (void *)hk_CopyRegion, "CopySubresourceRegion");
    hook_slot(ctx, S_EXEC, (void *)hk_ExecuteCommandList, "ExecuteCommandList");
    ID3D11DeviceContext1 *ctx1 = NULL;
    if (SUCCEEDED(ID3D11DeviceContext_QueryInterface(ctx, &kIID_ID3D11DeviceContext1, (void **)&ctx1)) && ctx1) {
        hook_slot(ctx1, S_UPD1, (void *)hk_Update1, "UpdateSubresource1");
        hook_slot(ctx1, S_COPYR1, (void *)hk_CopyRegion1, "CopySubresourceRegion1");
        ID3D11DeviceContext1_Release(ctx1);
    }
    /* keep the game's device and immediate context for uploads at Present */
    if (g_gameCtx) ID3D11DeviceContext_Release(g_gameCtx);
    if (g_gameDev) ID3D11Device_Release(g_gameDev);
    g_gameDev = dev; ID3D11Device_AddRef(dev);
    g_gameCtx = ctx; /* keeps the reference from GetImmediateContext */
}

static void *volatile g_lastSwapChain;
static void on_present(IDXGISwapChain *sc)
{
    InterlockedIncrement(&g_stat[ST_PRESENT]);
    if (g_lastSwapChain != sc) {
        g_lastSwapChain = sc;
        ID3D11Device *dev = NULL;
        if (SUCCEEDED(IDXGISwapChain_GetDevice(sc, &IID_ID3D11Device, (void **)&dev)) && dev) {
            nph_log(0, "game swap chain %p -> D3D11 device %p", (void *)sc, (void *)dev);
            hook_device(dev);
            ID3D11Device_Release(dev);
        } else {
            nph_log(1, "swap chain %p is not a D3D11 swap chain", (void *)sc);
        }
    }
    if (g_gameDev && g_gameCtx) {
        process_candidates(g_gameDev, g_gameCtx);
        if (g_markerCount) update_markers(g_gameCtx);
    }
    static DWORD lastGc, lastStats;
    static LONG prev[ST_COUNT];
    DWORD now = GetTickCount();
    if ((g_markerCount || g_stagingCount) && (DWORD)(now - lastGc) > 5000) { lastGc = now; collect_garbage(); }
    if ((DWORD)(now - lastStats) > 30000) {
        lastStats = now;
        char line[700]; int len = 0;
        for (int i = 0; i < ST_COUNT && len < 660; i++)
            len += snprintf(line + len, sizeof line - len, "%s %ld (+%ld), ", g_statName[i], g_stat[i], g_stat[i] - prev[i]);
        memcpy(prev, (const void *)g_stat, sizeof prev);
        nph_log(0, "stats: %smarkers %ld", line, g_markerCount);
    }
}

static HRESULT STDMETHODCALLTYPE hk_Present(IDXGISwapChain *sc, UINT sync, UINT flags)
{
    PFN_Present o = (PFN_Present)orig_of(sc, S_PRES);
    if (!(flags & DXGI_PRESENT_TEST)) on_present(sc);
    HRESULT hr = o ? o(sc, sync, flags) : E_FAIL;
    reapply_hooks();
    return hr;
}

static HRESULT STDMETHODCALLTYPE hk_Present1(IDXGISwapChain1 *sc, UINT sync, UINT flags, const DXGI_PRESENT_PARAMETERS *pp)
{
    PFN_Present1 o = (PFN_Present1)orig_of(sc, S_PRES1);
    if (!(flags & DXGI_PRESENT_TEST)) on_present((IDXGISwapChain *)sc);
    HRESULT hr = o ? o(sc, sync, flags, pp) : E_FAIL;
    reapply_hooks();
    return hr;
}

static LRESULT CALLBACK dummy_wndproc(HWND h, UINT m, WPARAM w, LPARAM l) { return DefWindowProcW(h, m, w, l); }

static int install_hooks(void)
{
    HMODULE pin;
    if (!GetModuleHandleW(L"d3d11.dll")) LoadLibraryW(L"d3d11.dll");
    GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_PIN, L"d3d11.dll", &pin);
    GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_PIN, L"dxgi.dll", &pin);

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
    HRESULT hr = D3D11CreateDeviceAndSwapChain(NULL, D3D_DRIVER_TYPE_HARDWARE, NULL, 0, NULL, 0, D3D11_SDK_VERSION,
                                               &sd, &sc, &dev, NULL, &ctx);
    if (FAILED(hr))
        hr = D3D11CreateDeviceAndSwapChain(NULL, D3D_DRIVER_TYPE_WARP, NULL, 0, NULL, 0, D3D11_SDK_VERSION,
                                           &sd, &sc, &dev, NULL, &ctx);
    if (FAILED(hr)) {
        nph_log(2, "D3D11CreateDeviceAndSwapChain failed (0x%08lx)", (unsigned long)hr);
        if (wnd) DestroyWindow(wnd);
        return 0;
    }
    IDXGISwapChain1 *sc1 = NULL;
    if (SUCCEEDED(IDXGISwapChain_QueryInterface(sc, &IID_IDXGISwapChain1, (void **)&sc1)) && sc1) {
        hook_slot(sc1, S_PRES, (void *)hk_Present, "IDXGISwapChain::Present");
        hook_slot(sc1, S_PRES1, (void *)hk_Present1, "IDXGISwapChain1::Present1");
        IDXGISwapChain1_Release(sc1);
    } else {
        nph_log(2, "IDXGISwapChain1 not available");
    }
    /* The device vtable is static and usually shared with the game's device. */
    hook_slot(dev, S_CT2D, (void *)hk_CreateTexture2D, "ID3D11Device::CreateTexture2D");
    hook_slot(dev, S_CSRV, (void *)hk_CreateSRV, "ID3D11Device::CreateShaderResourceView");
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
