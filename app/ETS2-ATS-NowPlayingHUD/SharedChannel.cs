using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;

namespace NowPlayingHud;

/// <summary>
/// Shared memory to the in-game plugin (native/nowplaying_hud.c). Layout must match native/nph_shared.h.
/// </summary>
public sealed unsafe class SharedChannel : IDisposable
{
    public const string MappingName = @"Local\ETS2-ATS-NowPlayingHUD.frame";
    public const uint Magic = 0x3148504E; // 'NPH1'
    public const int MaxW = 2048;
    public const int MaxH = 1024;
    public const long BufBytes = (long)MaxW * MaxH * 4;
    public const int HeaderBytes = 64;
    public const long MapBytes = HeaderBytes + 2 * BufBytes;
    public const int DefaultW = 1024, DefaultH = 512;

    [StructLayout(LayoutKind.Sequential)]
    private struct Header
    {
        public uint magic, version;
        public uint texWidth, texHeight, texFormat, consumerTick;
        public uint producerTick, frontIndex, frameWidth, frameHeight, frameStride, consumerFlags;
        public long frameId;
        public long reserved;
    }

    private readonly MemoryMappedFile _mmf;
    private readonly MemoryMappedViewAccessor _view;
    private readonly byte* _base;
    private Header* H => (Header*)_base;

    public SharedChannel()
    {
        if (sizeof(Header) != HeaderBytes) throw new InvalidOperationException("header size mismatch");
        _mmf = MemoryMappedFile.CreateOrOpen(MappingName, MapBytes, MemoryMappedFileAccess.ReadWrite);
        _view = _mmf.CreateViewAccessor(0, MapBytes);
        byte* p = null;
        _view.SafeMemoryMappedViewHandle.AcquirePointer(ref p);
        _base = p;
        if (H->magic != Magic) { H->version = 1; H->magic = Magic; }
    }

    private static uint Now => (uint)Environment.TickCount;

    /// <summary>True while the game is drawing this channel's screen.</summary>
    public bool GameActive => H->consumerTick != 0 && unchecked(Now - Volatile.Read(ref H->consumerTick)) < 3000;

    /// <summary>Texture size reported by the game, or the default until the game reports it.</summary>
    public (int W, int H, bool Rgba, bool Reported, bool FlipV) Target
    {
        get
        {
            int w = (int)H->texWidth, h = (int)H->texHeight;
            bool ok = w > 0 && h > 0 && w <= MaxW && h <= MaxH;
            bool flip = (H->consumerFlags & 1) != 0; // NPH_TAGF_FLIPV: the texture is sampled upside down
            return ok ? (w, h, H->texFormat == 1, true, flip) : (DefaultW, DefaultH, false, false, false);
        }
    }

    public byte* BackBuffer(out int index)
    {
        index = (int)(1 - (H->frontIndex & 1));
        return _base + HeaderBytes + index * BufBytes;
    }

    public byte* FrontBuffer(out int w, out int h, out int stride)
    {
        w = (int)H->frameWidth; h = (int)H->frameHeight; stride = (int)H->frameStride;
        return _base + HeaderBytes + (H->frontIndex & 1) * BufBytes;
    }

    public long FrameId => Interlocked.Read(ref H->frameId);

    public void Publish(int index, int w, int h, int stride)
    {
        H->frameWidth = (uint)w;
        H->frameHeight = (uint)h;
        H->frameStride = (uint)stride;
        Thread.MemoryBarrier();
        H->frontIndex = (uint)index;
        Interlocked.Increment(ref H->frameId);
        H->producerTick = Now;
    }

    public void Heartbeat() => H->producerTick = Now == 0 ? 1u : Now;

    /// <summary>Tell the game we stopped, so it shows the placeholder again.</summary>
    public void MarkStopped() => H->producerTick = 0;

    public void Dispose()
    {
        _view.SafeMemoryMappedViewHandle.ReleasePointer();
        _view.Dispose();
        _mmf.Dispose();
    }
}
