using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO.Compression;
using System.Runtime.InteropServices;

namespace NBA2K23ShotTrainer;

/// <summary>
/// Loads official player headshot portraits offline directly from NBA 2K23's
/// manifest + archive files (chr_gXXXX.iff headshots, with head-cropped
/// chr_rXXXX_a1.iff fallback). Zero external dependencies, async cached.
/// </summary>
internal sealed class PortraitLoader : IDisposable
{
    private readonly record struct ArchiveEntry(string Archive, long ByteOffset, int ByteSize, bool IsActionShot);

    private readonly ConcurrentDictionary<int, ArchiveEntry> _headshots = new();
    private readonly ConcurrentDictionary<int, ArchiveEntry> _actionShots = new();
    private readonly ConcurrentDictionary<string, Bitmap?> _cache = new();
    private readonly ConcurrentDictionary<string, byte> _inFlight = new();

    private string? _gameDir;
    private volatile bool _indexReady;
    private volatile bool _indexing;
    private bool _disposed;

    public bool IsReady => _indexReady;

    public void EnsureIndexedAsync(Action? onIndexReady = null)
    {
        if (_indexReady || _indexing || _disposed) return;
        _indexing = true;

        Task.Run(() =>
        {
            try
            {
                string? dir = DetectGameDirectory();
                if (string.IsNullOrEmpty(dir)) return;

                string manifestPath = Path.Combine(dir, "manifest");
                if (!File.Exists(manifestPath)) return;

                _gameDir = dir;
                ParseManifest(manifestPath);
                _indexReady = true;
                if (!_disposed) onIndexReady?.Invoke();
            }
            catch
            {
                // Silently fall back to initials avatar if manifest cannot be read.
            }
            finally
            {
                _indexing = false;
            }
        });
    }

    public Bitmap? GetCachedOrRequest(int photoId, int actionShotId, int graphicId, Action onLoaded)
    {
        if (!_indexReady || _disposed) return null;

        if (!TryResolveEntry(photoId, actionShotId, graphicId, out string key, out ArchiveEntry entry))
            return null;

        if (_cache.TryGetValue(key, out var cached))
            return cached;

        if (_inFlight.TryAdd(key, 1))
        {
            Task.Run(() =>
            {
                try
                {
                    Bitmap? bmp = LoadPortraitBitmap(entry);
                    if (_disposed)
                    {
                        bmp?.Dispose();
                        return;
                    }
                    _cache[key] = bmp;
                    if (bmp != null) onLoaded();
                }
                catch
                {
                    _cache[key] = null;
                }
                finally
                {
                    _inFlight.TryRemove(key, out _);
                }
            });
        }

        return null;
    }

    private bool TryResolveEntry(int photoId, int actionShotId, int graphicId, out string key, out ArchiveEntry entry)
    {
        // Priority 1: crisp official headshot (chr_gXXXX.iff)
        foreach (int id in new[] { photoId, actionShotId, graphicId })
        {
            if (id > 0 && _headshots.TryGetValue(id, out entry))
            {
                key = $"g_{id}";
                return true;
            }
        }

        // Priority 2: action render cropped to head/shoulders (chr_rXXXX_a1.iff)
        foreach (int id in new[] { photoId, actionShotId, graphicId })
        {
            if (id > 0 && _actionShots.TryGetValue(id, out entry))
            {
                key = $"r_{id}";
                return true;
            }
        }

        key = string.Empty;
        entry = default;
        return false;
    }

    private static string? DetectGameDirectory()
    {
        try
        {
            var procs = Process.GetProcessesByName("NBA2K23");
            foreach (var p in procs)
            {
                try
                {
                    string? exePath = p.MainModule?.FileName;
                    if (!string.IsNullOrEmpty(exePath))
                    {
                        string? dir = Path.GetDirectoryName(exePath);
                        if (!string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, "manifest")))
                            return dir;
                    }
                }
                catch { }
                finally { p.Dispose(); }
            }
        }
        catch { }

        // Common fallback locations (including known local install)
        string[] fallbacks =
        {
            @"D:\GAMES\OTHER GAME\NBA 2K23",
            @"C:\Program Files (x86)\Steam\steamapps\common\NBA 2K23",
            @"D:\SteamLibrary\steamapps\common\NBA 2K23"
        };
        foreach (var dir in fallbacks)
            if (File.Exists(Path.Combine(dir, "manifest"))) return dir;

        return null;
    }

    private void ParseManifest(string manifestPath)
    {
        var arcBase = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

        using var fs = new FileStream(manifestPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 20);
        using var sr = new StreamReader(fs, System.Text.Encoding.Latin1, detectEncodingFromByteOrderMarks: false, bufferSize: 1 << 20);

        string? line;
        while ((line = sr.ReadLine()) != null)
        {
            if (line.Length < 10) continue;

            // Format: "<ARC>\t<padded filename> <off_div8> <size_div8>"
            int tab = line.IndexOf('\t');
            if (tab <= 0) continue;

            string arc = line[..tab];
            bool hasArcBase = arcBase.TryGetValue(arc, out long baseOff);

            // Fast check before splitting unless we still need this archive's base offset
            int chrIdx = line.IndexOf("chr_", tab + 1, StringComparison.Ordinal);
            if (hasArcBase && chrIdx < 0) continue;

            ReadOnlySpan<char> rest = line.AsSpan(tab + 1).Trim();
            int sp1 = rest.IndexOf(' ');
            if (sp1 <= 0) continue;
            ReadOnlySpan<char> fnSpan = rest[..sp1];

            ReadOnlySpan<char> tail = rest[(sp1 + 1)..].TrimStart();
            int sp2 = tail.IndexOf(' ');
            if (sp2 <= 0) continue;
            if (!long.TryParse(tail[..sp2], out long offUnit)) continue;

            if (!hasArcBase)
            {
                arcBase[arc] = offUnit;
                baseOff = offUnit;
            }

            if (chrIdx < 0 || !fnSpan.EndsWith(".iff", StringComparison.OrdinalIgnoreCase))
                continue;

            ReadOnlySpan<char> szSpan = tail[(sp2 + 1)..].Trim();
            int sp3 = szSpan.IndexOf(' ');
            if (sp3 > 0) szSpan = szSpan[..sp3];
            if (!long.TryParse(szSpan, out long szUnit) || szUnit <= 0 || szUnit > 2_000_000) continue;

            long byteOff = (offUnit - baseOff) * 8L;
            int byteSz = (int)(szUnit * 8L);
            if (byteOff < 0 || byteSz <= 0) continue;

            // chr_gXXXX.iff -> official headshot
            if (fnSpan.StartsWith("chr_g", StringComparison.OrdinalIgnoreCase) && fnSpan.Length >= 10)
            {
                ReadOnlySpan<char> numSpan = fnSpan.Slice(5, fnSpan.Length - 9);
                if (int.TryParse(numSpan, out int id))
                    _headshots.TryAdd(id, new ArchiveEntry(arc, byteOff, byteSz, false));
            }
            // chr_rXXXX_a1.iff -> action shot fallback
            else if (fnSpan.StartsWith("chr_r", StringComparison.OrdinalIgnoreCase) &&
                     fnSpan.EndsWith("_a1.iff", StringComparison.OrdinalIgnoreCase) && fnSpan.Length >= 13)
            {
                ReadOnlySpan<char> numSpan = fnSpan.Slice(5, fnSpan.Length - 12);
                if (int.TryParse(numSpan, out int id))
                    _actionShots.TryAdd(id, new ArchiveEntry(arc, byteOff, byteSz, true));
            }
        }
    }

    private Bitmap? LoadPortraitBitmap(ArchiveEntry entry)
    {
        if (string.IsNullOrEmpty(_gameDir)) return null;
        string arcPath = Path.Combine(_gameDir, entry.Archive);
        if (!File.Exists(arcPath)) return null;

        byte[] zipBytes = new byte[entry.ByteSize];
        using (var fs = new FileStream(arcPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            if (entry.ByteOffset + entry.ByteSize > fs.Length) return null;
            fs.Seek(entry.ByteOffset, SeekOrigin.Begin);
            int read = 0;
            while (read < zipBytes.Length)
            {
                int n = fs.Read(zipBytes, read, zipBytes.Length - read);
                if (n <= 0) break;
                read += n;
            }
        }

        if (zipBytes.Length < 4 || zipBytes[0] != (byte)'P' || zipBytes[1] != (byte)'K')
            return null;

        using var ms = new MemoryStream(zipBytes, writable: false);
        using var zf = new ZipArchive(ms, ZipArchiveMode.Read, leaveOpen: false);
        foreach (var ze in zf.Entries)
        {
            if (!ze.Name.EndsWith(".dds", StringComparison.OrdinalIgnoreCase)) continue;
            using var es = ze.Open();
            using var ddsMs = new MemoryStream();
            es.CopyTo(ddsMs);
            byte[] dds = ddsMs.ToArray();
            return DecodeDdsToAvatar(dds, entry.IsActionShot);
        }

        return null;
    }

    /// <summary>
    /// Decodes DXT5 / DXT1 / BGRA DDS textures (picking the 128px or 256px mipmap
    /// when present for sub-millisecond speed) and returns a crisp 96x96 RGBA Bitmap.
    /// </summary>
    internal static Bitmap? DecodeDdsToAvatar(byte[] dds, bool cropHeadFromActionShot)
    {
        if (dds.Length < 128 || dds[0] != 'D' || dds[1] != 'D' || dds[2] != 'S' || dds[3] != ' ')
            return null;

        int height = BinaryPrimitives.ReadInt32LittleEndian(dds.AsSpan(12, 4));
        int width = BinaryPrimitives.ReadInt32LittleEndian(dds.AsSpan(16, 4));
        int mipCount = Math.Max(1, BinaryPrimitives.ReadInt32LittleEndian(dds.AsSpan(28, 4)));
        uint pfFlags = BinaryPrimitives.ReadUInt32LittleEndian(dds.AsSpan(80, 4));
        uint fourCc = BinaryPrimitives.ReadUInt32LittleEndian(dds.AsSpan(84, 4));

        const uint FourCcDxt1 = 0x31545844; // "DXT1"
        const uint FourCcDxt5 = 0x35545844; // "DXT5"

        int blockBytes = fourCc == FourCcDxt5 ? 16 : (fourCc == FourCcDxt1 ? 8 : 0);
        if (blockBytes == 0 && (pfFlags & 0x40) == 0) return null; // unsupported format

        int targetDim = cropHeadFromActionShot ? 256 : 128;
        int offset = 128;
        int w = width, h = height;

        // Walk mipmaps down to targetDim for fast decode without losing avatar sharpness
        if (blockBytes > 0 && mipCount > 1)
        {
            for (int m = 0; m < mipCount - 1 && w > targetDim && h > targetDim; m++)
            {
                int mipSz = Math.Max(1, (w + 3) / 4) * Math.Max(1, (h + 3) / 4) * blockBytes;
                if (offset + mipSz >= dds.Length) break;
                offset += mipSz;
                w = Math.Max(4, w >> 1);
                h = Math.Max(4, h >> 1);
            }
        }

        byte[] bgra = new byte[w * h * 4];
        if (fourCc == FourCcDxt5)
            DecodeDxt5(dds, offset, w, h, bgra);
        else if (fourCc == FourCcDxt1)
            DecodeDxt1(dds, offset, w, h, bgra);
        else
        {
            int copy = Math.Min(bgra.Length, dds.Length - offset);
            Buffer.BlockCopy(dds, offset, bgra, 0, copy);
        }

        using var rawBmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        var bd = rawBmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            Marshal.Copy(bgra, 0, bd.Scan0, bgra.Length);
        }
        finally
        {
            rawBmp.UnlockBits(bd);
        }

        // Compute smart source crop rectangle
        Rectangle srcRect;
        if (cropHeadFromActionShot)
        {
            // Find bounding box of opaque pixels in top 40% (head + upper jersey)
            int minX = w, maxX = 0, minY = h;
            int scanMaxY = Math.Min(h, (int)(h * 0.42));
            for (int y = 0; y < scanMaxY; y++)
            {
                int row = y * w * 4;
                for (int x = 0; x < w; x++)
                {
                    if (bgra[row + x * 4 + 3] > 32)
                    {
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                    }
                }
            }
            if (minX < maxX && minY < scanMaxY)
            {
                int cx = (minX + maxX) / 2;
                int cropSize = Math.Clamp((int)(w * 0.36), 48, Math.Min(w, h));
                int sx = Math.Clamp(cx - cropSize / 2, 0, w - cropSize);
                int sy = Math.Clamp(minY - cropSize / 10, 0, h - cropSize);
                srcRect = new Rectangle(sx, sy, cropSize, cropSize);
            }
            else
            {
                int cropSize = Math.Min(w, h) / 2;
                srcRect = new Rectangle((w - cropSize) / 2, 0, cropSize, cropSize);
            }
        }
        else
        {
            // Official chr_g headshots have transparent headroom above the head (~22%); trim slightly for crisp framing
            int trimTop = (int)(h * 0.14);
            int size = Math.Min(w, h - trimTop);
            srcRect = new Rectangle((w - size) / 2, trimTop, size, size);
        }

        var avatar = new Bitmap(96, 96, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(avatar))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            g.DrawImage(rawBmp, new Rectangle(0, 0, 96, 96), srcRect, GraphicsUnit.Pixel);
        }
        return avatar;
    }

    private static void DecodeDxt5(byte[] src, int offset, int width, int height, byte[] dstBgra)
    {
        int bw = (width + 3) / 4;
        int bh = (height + 3) / 4;
        Span<byte> aLut = stackalloc byte[8];
        Span<byte> cR = stackalloc byte[4];
        Span<byte> cG = stackalloc byte[4];
        Span<byte> cB = stackalloc byte[4];

        for (int by = 0; by < bh; by++)
        {
            for (int bx = 0; bx < bw; bx++)
            {
                int p = offset + (by * bw + bx) * 16;
                if (p + 16 > src.Length) return;

                byte a0 = src[p];
                byte a1 = src[p + 1];
                aLut[0] = a0;
                aLut[1] = a1;
                if (a0 > a1)
                {
                    aLut[2] = (byte)((6 * a0 + 1 * a1) / 7);
                    aLut[3] = (byte)((5 * a0 + 2 * a1) / 7);
                    aLut[4] = (byte)((4 * a0 + 3 * a1) / 7);
                    aLut[5] = (byte)((3 * a0 + 4 * a1) / 7);
                    aLut[6] = (byte)((2 * a0 + 5 * a1) / 7);
                    aLut[7] = (byte)((1 * a0 + 6 * a1) / 7);
                }
                else
                {
                    aLut[2] = (byte)((4 * a0 + 1 * a1) / 5);
                    aLut[3] = (byte)((3 * a0 + 2 * a1) / 5);
                    aLut[4] = (byte)((2 * a0 + 3 * a1) / 5);
                    aLut[5] = (byte)((1 * a0 + 4 * a1) / 5);
                    aLut[6] = 0;
                    aLut[7] = 255;
                }

                ulong aBits = src[p + 2]
                    | ((ulong)src[p + 3] << 8)
                    | ((ulong)src[p + 4] << 16)
                    | ((ulong)src[p + 5] << 24)
                    | ((ulong)src[p + 6] << 32)
                    | ((ulong)src[p + 7] << 40);

                ushort col0 = BinaryPrimitives.ReadUInt16LittleEndian(src.AsSpan(p + 8, 2));
                ushort col1 = BinaryPrimitives.ReadUInt16LittleEndian(src.AsSpan(p + 10, 2));
                uint cBits = BinaryPrimitives.ReadUInt32LittleEndian(src.AsSpan(p + 12, 4));

                UnpackRgb565(col0, out cR[0], out cG[0], out cB[0]);
                UnpackRgb565(col1, out cR[1], out cG[1], out cB[1]);
                cR[2] = (byte)((2 * cR[0] + cR[1]) / 3);
                cG[2] = (byte)((2 * cG[0] + cG[1]) / 3);
                cB[2] = (byte)((2 * cB[0] + cB[1]) / 3);
                cR[3] = (byte)((cR[0] + 2 * cR[1]) / 3);
                cG[3] = (byte)((cG[0] + 2 * cG[1]) / 3);
                cB[3] = (byte)((cB[0] + 2 * cB[1]) / 3);

                for (int py = 0; py < 4; py++)
                {
                    int y = by * 4 + py;
                    if (y >= height) continue;
                    for (int px = 0; px < 4; px++)
                    {
                        int x = bx * 4 + px;
                        int idx = py * 4 + px;
                        if (x >= width) continue;

                        int ai = (int)((aBits >> (idx * 3)) & 7);
                        int ci = (int)((cBits >> (idx * 2)) & 3);
                        int d = (y * width + x) * 4;
                        dstBgra[d]     = cB[ci];
                        dstBgra[d + 1] = cG[ci];
                        dstBgra[d + 2] = cR[ci];
                        dstBgra[d + 3] = aLut[ai];
                    }
                }
            }
        }
    }

    private static void DecodeDxt1(byte[] src, int offset, int width, int height, byte[] dstBgra)
    {
        int bw = (width + 3) / 4;
        int bh = (height + 3) / 4;
        Span<byte> cR = stackalloc byte[4];
        Span<byte> cG = stackalloc byte[4];
        Span<byte> cB = stackalloc byte[4];
        Span<byte> cA = stackalloc byte[4];

        for (int by = 0; by < bh; by++)
        {
            for (int bx = 0; bx < bw; bx++)
            {
                int p = offset + (by * bw + bx) * 8;
                if (p + 8 > src.Length) return;

                ushort col0 = BinaryPrimitives.ReadUInt16LittleEndian(src.AsSpan(p, 2));
                ushort col1 = BinaryPrimitives.ReadUInt16LittleEndian(src.AsSpan(p + 2, 2));
                uint cBits = BinaryPrimitives.ReadUInt32LittleEndian(src.AsSpan(p + 4, 4));

                UnpackRgb565(col0, out cR[0], out cG[0], out cB[0]);
                UnpackRgb565(col1, out cR[1], out cG[1], out cB[1]);
                cA[0] = 255; cA[1] = 255;
                if (col0 > col1)
                {
                    cR[2] = (byte)((2 * cR[0] + cR[1]) / 3);
                    cG[2] = (byte)((2 * cG[0] + cG[1]) / 3);
                    cB[2] = (byte)((2 * cB[0] + cB[1]) / 3);
                    cA[2] = 255;
                    cR[3] = (byte)((cR[0] + 2 * cR[1]) / 3);
                    cG[3] = (byte)((cG[0] + 2 * cG[1]) / 3);
                    cB[3] = (byte)((cB[0] + 2 * cB[1]) / 3);
                    cA[3] = 255;
                }
                else
                {
                    cR[2] = (byte)((cR[0] + cR[1]) / 2);
                    cG[2] = (byte)((cG[0] + cG[1]) / 2);
                    cB[2] = (byte)((cB[0] + cB[1]) / 2);
                    cA[2] = 255;
                    cR[3] = 0; cG[3] = 0; cB[3] = 0; cA[3] = 0;
                }

                for (int py = 0; py < 4; py++)
                {
                    int y = by * 4 + py;
                    if (y >= height) continue;
                    for (int px = 0; px < 4; px++)
                    {
                        int x = bx * 4 + px;
                        if (x >= width) continue;
                        int ci = (int)((cBits >> ((py * 4 + px) * 2)) & 3);
                        int d = (y * width + x) * 4;
                        dstBgra[d]     = cB[ci];
                        dstBgra[d + 1] = cG[ci];
                        dstBgra[d + 2] = cR[ci];
                        dstBgra[d + 3] = cA[ci];
                    }
                }
            }
        }
    }

    private static void UnpackRgb565(ushort v, out byte r, out byte g, out byte b)
    {
        r = (byte)(((v >> 11) & 31) * 255 / 31);
        g = (byte)(((v >> 5) & 63) * 255 / 63);
        b = (byte)((v & 31) * 255 / 31);
    }

    public void Dispose()
    {
        _disposed = true;
        foreach (var kv in _cache)
            kv.Value?.Dispose();
        _cache.Clear();
    }
}
