using System.IO.Compression;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace NowPlayingHud;

/// <summary>Locates the game and reads files from its HashFS v2 archives (base.scs ...).</summary>
public sealed unsafe class GameArchive : IDisposable
{
    private readonly FileStream _fs;
    private readonly Dictionary<ulong, Entry> _entries = new();
    public string Path { get; }

    private struct Entry { public int W, H; public uint Info; public long Offset; public int CSize, Size, Comp; public bool Image; }

    public GameArchive(string file)
    {
        Path = file;
        _fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var h = Read(0, 64);
        if (h[0] != 'S' || h[1] != 'C' || h[2] != 'S' || h[3] != '#' || BitConverter.ToUInt16(h, 4) != 2)
            throw new InvalidDataException("not a HashFS v2 archive: " + file);
        int nEnt = BitConverter.ToInt32(h, 12), entC = BitConverter.ToInt32(h, 16), metaC = BitConverter.ToInt32(h, 24);
        var et = Inflate(Read(BitConverter.ToInt64(h, 28), entC));
        var mt = Inflate(Read(BitConverter.ToInt64(h, 36), metaC));
        for (int i = 0; i < nEnt; i++)
        {
            ulong hash = BitConverter.ToUInt64(et, i * 16);
            int mIdx = BitConverter.ToInt32(et, i * 16 + 8), mCnt = BitConverter.ToUInt16(et, i * 16 + 12);
            var e = new Entry();
            for (int j = 0; j < mCnt; j++)
            {
                uint hd = BitConverter.ToUInt32(mt, (mIdx + j) * 4);
                int p = (int)(hd & 0xffffff) * 4, type = (int)(hd >> 24);
                if (type == 1)
                {
                    e.Image = true;
                    e.W = BitConverter.ToUInt16(mt, p) + 1; e.H = BitConverter.ToUInt16(mt, p + 2) + 1;
                    e.Info = BitConverter.ToUInt32(mt, p + 4);
                }
                else if (type >= 0x80)
                {
                    uint cs = BitConverter.ToUInt32(mt, p), sz = BitConverter.ToUInt32(mt, p + 4);
                    e.Comp = (int)(cs >> 28); e.CSize = (int)(cs & 0x0fffffff); e.Size = (int)(sz & 0x0fffffff);
                    e.Offset = (long)BitConverter.ToUInt32(mt, p + 12) * 16;
                }
            }
            _entries[hash] = e;
        }
    }

    private byte[] Read(long off, int n)
    {
        var b = new byte[n];
        lock (_fs) { _fs.Position = off; _fs.ReadExactly(b); }
        return b;
    }

    private static byte[] Inflate(byte[] b)
    {
        using var z = new ZLibStream(new MemoryStream(b), CompressionMode.Decompress);
        var o = new MemoryStream();
        z.CopyTo(o);
        return o.ToArray();
    }

    public bool Exists(string path) => _entries.ContainsKey(CityHash.Hash64(path.TrimStart('/')));

    /// <summary>Plain file contents, or null.</summary>
    public byte[]? ReadFile(string path)
    {
        if (!_entries.TryGetValue(CityHash.Hash64(path.TrimStart('/')), out var e) || e.Image) return null;
        var raw = Read(e.Offset, e.CSize > 0 ? e.CSize : e.Size);
        return e.Comp switch { 0 => raw, 1 => Inflate(raw), _ => throw new NotSupportedException("compression " + e.Comp) };
    }

    /// <summary>A packed texture (.tobj entry): top-level mip as 32-bit pixels with the given row pitch.</summary>
    public (byte[] Pixels, int W, int H, int Pitch, int DxgiFormat)? ReadImage(string tobjPath, string gameDir)
    {
        if (!_entries.TryGetValue(CityHash.Hash64(tobjPath.TrimStart('/')), out var e) || !e.Image) return null;
        int fmt = (int)((e.Info >> 4) & 0xff);
        if (fmt is not (87 or 88 or 28 or 29 or 91 or 61)) throw new NotSupportedException("texture format " + fmt);
        var raw = Read(e.Offset, e.CSize > 0 ? e.CSize : e.Size);
        byte[] px = e.Comp switch
        {
            0 => raw,
            1 => Inflate(raw),
            3 => GDeflate.Decompress(raw, e.Size, gameDir),
            _ => throw new NotSupportedException("compression " + e.Comp),
        };
        int pitchAlign = 1 << (int)((e.Info >> 20) & 0xf);
        int bpp = fmt == 61 ? 1 : 4;
        int pitch = (e.W * bpp + pitchAlign - 1) / pitchAlign * pitchAlign;
        return (px, e.W, e.H, pitch, fmt);
    }

    public void Dispose() => _fs.Dispose();

    // ------------------------------------------------------------------ game folder
    public static string? FindGame(string? configured)
    {
        if (!string.IsNullOrEmpty(configured) && File.Exists(System.IO.Path.Combine(configured, "base.scs"))) return configured;
        // ATS and ETS2 ship the same fonts and radio graphics: prefer the running game, then any installed one
        var running = Games.Running();
        if (running != null && Games.InstallDir(running) is string r) return r;
        foreach (var g in Games.All)
            if (Games.InstallDir(g) is string p) return p;
        return null;
    }
}

/// <summary>GDeflate (HashFS v2 texture compression) through the game's own DirectStorage runtime.</summary>
internal static unsafe class GDeflate
{
    private static nint _codec;
    private static readonly object Lock = new();

    public static byte[] Decompress(byte[] src, int size, string gameDir)
    {
        lock (Lock)
        {
            if (_codec == 0)
            {
                var bin = Path.Combine(gameDir, "bin", "win_x64");
                NativeLibrary.Load(Path.Combine(bin, "dstoragecore.dll")); // dstorage.dll loads it by name
                var lib = NativeLibrary.Load(Path.Combine(bin, "dstorage.dll"));
                var create = (delegate* unmanaged[Stdcall]<int, uint, Guid*, nint*, int>)NativeLibrary.GetExport(lib, "DStorageCreateCompressionCodec");
                var iid = new Guid("84ef5121-9b43-4d03-b5c1-cc34606b262d"); // IDStorageCompressionCodec
                nint c;
                int hr = create(1 /* GDEFLATE */, 0, &iid, &c);
                if (hr < 0) throw new COMException("DStorageCreateCompressionCodec", hr);
                _codec = c;
            }
            var vt = *(nint**)_codec;
            var dec = (delegate* unmanaged[Stdcall]<nint, byte*, nuint, byte*, nuint, nuint*, int>)vt[4];
            var dst = new byte[size];
            nuint got;
            int r;
            fixed (byte* s = src) fixed (byte* d = dst) r = dec(_codec, s, (nuint)src.Length, d, (nuint)size, &got);
            if (r < 0) throw new COMException("GDeflate DecompressBuffer", r);
            return dst;
        }
    }
}

/// <summary>CityHash64 (v1.0.3), used by HashFS for path lookups.</summary>
internal static class CityHash
{
    private const ulong K0 = 0xc3a5c85c97cb3127, K1 = 0xb492b66fbe98f273, K2 = 0x9ae16a3b2f90404f, K3 = 0xc949d7c7509e6557;
    private static ulong F64(byte[] s, int i) => BitConverter.ToUInt64(s, i);
    private static ulong F32(byte[] s, int i) => BitConverter.ToUInt32(s, i);
    private static ulong Rot(ulong v, int s) => s == 0 ? v : (v >> s) | (v << (64 - s));
    private static ulong SMix(ulong v) => v ^ (v >> 47);
    private static ulong H16(ulong u, ulong v)
    {
        const ulong kMul = 0x9ddfea08eb382d69;
        ulong a = (u ^ v) * kMul; a ^= a >> 47;
        ulong b = (v ^ a) * kMul; b ^= b >> 47;
        return b * kMul;
    }
    private static ulong Len0to16(byte[] s)
    {
        int n = s.Length;
        if (n > 8) { ulong a = F64(s, 0), b = F64(s, n - 8); return H16(a, Rot(b + (ulong)n, n)) ^ b; }
        if (n >= 4) { ulong a = F32(s, 0); return H16((ulong)n + (a << 3), F32(s, n - 4)); }
        if (n > 0)
        {
            uint a = s[0], b = s[n >> 1], c = s[n - 1];
            uint y = a + (b << 8), z = (uint)n + (c << 2);
            return SMix(y * K2 ^ z * K3) * K2;
        }
        return K2;
    }
    private static ulong Len17to32(byte[] s)
    {
        int n = s.Length;
        ulong a = F64(s, 0) * K1, b = F64(s, 8), c = F64(s, n - 8) * K2, d = F64(s, n - 16) * K0;
        return H16(Rot(a - b, 43) + Rot(c, 30) + d, a + Rot(b ^ K3, 20) - c + (ulong)n);
    }
    private static (ulong, ulong) WH(ulong w, ulong x, ulong y, ulong z, ulong a, ulong b)
    {
        a += w; b = Rot(b + a + z, 21); ulong c = a;
        a += x; a += y; b += Rot(a, 44);
        return (a + z, b + c);
    }
    private static (ulong, ulong) WHS(byte[] s, int i, ulong a, ulong b) => WH(F64(s, i), F64(s, i + 8), F64(s, i + 16), F64(s, i + 24), a, b);
    private static ulong Len33to64(byte[] s)
    {
        int n = s.Length;
        ulong z = F64(s, 24), a = F64(s, 0) + ((ulong)n + F64(s, n - 16)) * K0;
        ulong b = Rot(a + z, 52), c = Rot(a, 37);
        a += F64(s, 8); c += Rot(a, 7); a += F64(s, 16);
        ulong vf = a + z, vs = b + Rot(a, 31) + c;
        a = F64(s, 16) + F64(s, n - 32); z = F64(s, n - 8);
        b = Rot(a + z, 52); c = Rot(a, 37); a += F64(s, n - 24); c += Rot(a, 7); a += F64(s, n - 16);
        ulong wf = a + z, ws = b + Rot(a, 31) + c;
        ulong r = SMix((vf + ws) * K2 + (wf + vs) * K0);
        return SMix(r * K0 + vs) * K2;
    }
    public static ulong Hash64(string str)
    {
        var s = System.Text.Encoding.UTF8.GetBytes(str);
        int n0 = s.Length;
        if (n0 <= 16) return Len0to16(s);
        if (n0 <= 32) return Len17to32(s);
        if (n0 <= 64) return Len33to64(s);
        ulong x = F64(s, n0 - 40), y = F64(s, n0 - 16) + F64(s, n0 - 56);
        ulong z = H16(F64(s, n0 - 48) + (ulong)n0, F64(s, n0 - 24));
        var v = WHS(s, n0 - 64, (ulong)n0, z);
        var w = WHS(s, n0 - 32, y + K1, x);
        x = x * K1 + F64(s, 0);
        int n = (n0 - 1) & ~63, i = 0;
        do
        {
            x = Rot(x + y + v.Item1 + F64(s, i + 8), 37) * K1;
            y = Rot(y + v.Item2 + F64(s, i + 48), 42) * K1;
            x ^= w.Item2; y += v.Item1 + F64(s, i + 40);
            z = Rot(z + w.Item1, 33) * K1;
            v = WHS(s, i, v.Item2 * K1, x + w.Item1);
            w = WHS(s, i + 32, z + w.Item2, y + F64(s, i + 16));
            (z, x) = (x, z); i += 64; n -= 64;
        } while (n != 0);
        return H16(H16(v.Item1, w.Item1) + SMix(y) * K1 + z, H16(v.Item2, w.Item2) + x);
    }
}
