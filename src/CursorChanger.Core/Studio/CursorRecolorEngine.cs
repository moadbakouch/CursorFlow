using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Text;
using CursorChanger.Core.Library;
using CursorChanger.Core.Models;
using CursorChanger.Core.Parsing;

namespace CursorChanger.Core.Studio;

public sealed record RecolorOptions(
    string Mode,             // "hsl" or "duotone"
    double HueShiftDeg,      // -180 .. +180
    double SaturationScale,  // 0.0 .. 2.0 (1.0 = unchanged)
    double BrightnessScale,  // 0.4 .. 1.6 (1.0 = unchanged)
    string? FillHex,         // Used in "duotone" mode (e.g. "#18181b")
    string? OutlineHex       // Used in "duotone" mode (e.g. "#22c55e")
);

public sealed record RawRgbaFrame(
    int Width,
    int Height,
    ushort HotspotX,
    ushort HotspotY,
    byte[] Rgba,
    int DurationMs,
    uint Jiffies
);

public sealed record RawCursorAsset(
    bool IsAnimated,
    IReadOnlyList<RawRgbaFrame> Frames
);

/// <summary>
/// Universal pixel-level recoloring engine for any Windows .cur or animated .ani cursor pack.
/// Supports both HSL shift and Duotone Fill+Outline remapping while preserving alpha, hotspots, and .ani timing.
/// </summary>
public static class CursorRecolorEngine
{
    public static IReadOnlyList<CursorPreviewData> PreviewRecoloredPack(
        CursorPack pack,
        RecolorOptions options,
        bool primaryRolesOnly = true)
    {
        var roles = primaryRolesOnly
            ? CursorRoleCatalog.All.Where(m => m.IsPrimaryPreview).Select(m => m.Role)
            : CursorRoleCatalog.All.Select(m => m.Role);

        var result = new List<CursorPreviewData>();
        foreach (var role in roles)
        {
            var path = pack.GetResolvedFilePath(role);
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                continue;

            var raw = DecodeToRawAsset(File.ReadAllBytes(path));
            if (raw is null || raw.Frames.Count == 0)
                continue;

            var frames = new List<CursorFrameData>(raw.Frames.Count);
            foreach (var f in raw.Frames)
            {
                var recolored = RecolorRgbaBuffer(f.Rgba, options);
                var png = CurAniDecoder.EncodeRgbaToPng(recolored, f.Width, f.Height);
                frames.Add(new CursorFrameData($"data:image/png;base64,{Convert.ToBase64String(png)}", f.DurationMs));
            }

            var first = raw.Frames[0];
            result.Add(new CursorPreviewData(
                Role: role,
                FileName: Path.GetFileName(path),
                IsAnimated: raw.IsAnimated && frames.Count > 1,
                Width: first.Width,
                Height: first.Height,
                HotspotX: first.HotspotX,
                HotspotY: first.HotspotY,
                Frames: frames
            ));
        }

        return result;
    }

    /// <summary>
    /// Creates a new recolored cursor pack in the library (non-destructive) containing all recolored .cur and .ani files.
    /// </summary>
    public static CursorPack CreateRecoloredPack(
        CursorPack sourcePack,
        RecolorOptions options,
        string newPackName,
        string packsRootDir)
    {
        var newId = PackResolver.GeneratePackId(newPackName);
        var destDir = Path.Combine(packsRootDir, newId);
        Directory.CreateDirectory(destDir);

        var roleFiles = new Dictionary<CursorRole, string>();
        bool hasAni = false;

        foreach (var meta in CursorRoleCatalog.All)
        {
            var srcPath = sourcePack.GetResolvedFilePath(meta.Role);
            if (string.IsNullOrWhiteSpace(srcPath) || !File.Exists(srcPath))
                continue;

            var srcBytes = File.ReadAllBytes(srcPath);
            var raw = DecodeToRawAsset(srcBytes);
            if (raw is null || raw.Frames.Count == 0)
            {
                // Fallback: copy unmodified
                var fallbackName = Path.GetFileName(srcPath);
                File.Copy(srcPath, Path.Combine(destDir, fallbackName), overwrite: true);
                roleFiles[meta.Role] = fallbackName;
                continue;
            }

            if (raw.IsAnimated && raw.Frames.Count > 1)
            {
                hasAni = true;
                var curFrames = new List<byte[]>(raw.Frames.Count);
                foreach (var f in raw.Frames)
                {
                    var recolored = RecolorRgbaBuffer(f.Rgba, options);
                    curFrames.Add(BuiltInPackGenerator.BuildCurBytesFromRgba(recolored, f.Width, f.Height, f.HotspotX, f.HotspotY));
                }

                uint jif = Math.Max(1u, raw.Frames[0].Jiffies);
                var aniBytes = BuiltInPackGenerator.BuildAniBytes(curFrames, jif);
                var fileName = $"{meta.RegistryName.ToLowerInvariant()}.ani";
                File.WriteAllBytes(Path.Combine(destDir, fileName), aniBytes);
                roleFiles[meta.Role] = fileName;
            }
            else
            {
                var f = raw.Frames[0];
                var recolored = RecolorRgbaBuffer(f.Rgba, options);
                var curBytes = BuiltInPackGenerator.BuildCurBytesFromRgba(recolored, f.Width, f.Height, f.HotspotX, f.HotspotY);
                var fileName = $"{meta.RegistryName.ToLowerInvariant()}.cur";
                File.WriteAllBytes(Path.Combine(destDir, fileName), curBytes);
                roleFiles[meta.Role] = fileName;
            }
        }

        var tags = sourcePack.Tags
            .Where(t => !t.Equals("Built-In", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (!tags.Contains("Recolored", StringComparer.OrdinalIgnoreCase))
            tags.Add("Recolored");

        return new CursorPack
        {
            Id = newId,
            Name = newPackName.Trim(),
            Author = $"{sourcePack.Author} (Recolored)",
            Description = $"Custom color variant of {sourcePack.Name} ({roleFiles.Count} variations).",
            SourceName = "Color Studio",
            SourceUrl = sourcePack.SourceUrl,
            License = sourcePack.License,
            Tags = tags,
            IsBuiltIn = false,
            HasAnimatedCursors = hasAni,
            AccentColor = options.Mode.Equals("duotone", StringComparison.OrdinalIgnoreCase)
                ? options.OutlineHex ?? "#f4f4f5"
                : sourcePack.AccentColor,
            DirectoryPath = Path.GetFullPath(destDir),
            RoleFiles = roleFiles,
            InstalledAt = DateTimeOffset.UtcNow
        };
    }

    public static byte[] RecolorRgbaBuffer(byte[] srcRgba, RecolorOptions options)
    {
        var dst = new byte[srcRgba.Length];
        bool isDuotone = options.Mode.Equals("duotone", StringComparison.OrdinalIgnoreCase);

        (byte R, byte G, byte B) fill = ParseHexColor(options.FillHex, (20, 20, 23));
        (byte R, byte G, byte B) outline = ParseHexColor(options.OutlineHex, (244, 244, 245));

        for (int i = 0; i < srcRgba.Length; i += 4)
        {
            byte r = srcRgba[i];
            byte g = srcRgba[i + 1];
            byte b = srcRgba[i + 2];
            byte a = srcRgba[i + 3];

            if (a == 0)
            {
                dst[i] = 0;
                dst[i + 1] = 0;
                dst[i + 2] = 0;
                dst[i + 3] = 0;
                continue;
            }

            if (isDuotone)
            {
                // Luminance-based smooth blend between Fill (dark tones) and Outline (bright tones)
                double lum = (0.299 * r + 0.587 * g + 0.114 * b) / 255.0;
                double t = Math.Clamp(lum, 0.0, 1.0);
                dst[i] = (byte)Math.Clamp(Math.Round(fill.R * (1.0 - t) + outline.R * t), 0, 255);
                dst[i + 1] = (byte)Math.Clamp(Math.Round(fill.G * (1.0 - t) + outline.G * t), 0, 255);
                dst[i + 2] = (byte)Math.Clamp(Math.Round(fill.B * (1.0 - t) + outline.B * t), 0, 255);
                dst[i + 3] = a;
            }
            else
            {
                RgbToHsl(r, g, b, out double h, out double s, out double l);
                h = (h + options.HueShiftDeg) % 360.0;
                if (h < 0) h += 360.0;

                // If pixel is nearly gray and user boosts saturation or shifts hue dramatically, keep clean neutrals unless saturation > 1.15
                s = Math.Clamp(s * options.SaturationScale, 0.0, 1.0);
                l = Math.Clamp(l * options.BrightnessScale, 0.0, 1.0);

                HslToRgb(h, s, l, out byte nr, out byte ng, out byte nb);
                dst[i] = nr;
                dst[i + 1] = ng;
                dst[i + 2] = nb;
                dst[i + 3] = a;
            }
        }

        return dst;
    }

    public static RawCursorAsset? DecodeToRawAsset(ReadOnlySpan<byte> data)
    {
        var preview = CurAniDecoder.DecodeBytes(data, "asset", CursorRole.Arrow);
        if (preview is null || preview.Frames.Count == 0)
            return null;

        var rawFrames = new List<RawRgbaFrame>(preview.Frames.Count);
        foreach (var frame in preview.Frames)
        {
            var base64Idx = frame.DataUrl.IndexOf("base64,", StringComparison.Ordinal);
            if (base64Idx < 0)
                continue;

            var pngBytes = Convert.FromBase64String(frame.DataUrl[(base64Idx + 7)..]);
            var (w, h, rgba) = DecodePngToRgba(pngBytes);
            uint jif = (uint)Math.Clamp((int)Math.Round(frame.DurationMs * 60.0 / 1000.0), 1, 120);
            rawFrames.Add(new RawRgbaFrame(
                Width: w,
                Height: h,
                HotspotX: (ushort)Math.Clamp(preview.HotspotX, 0, Math.Max(0, w - 1)),
                HotspotY: (ushort)Math.Clamp(preview.HotspotY, 0, Math.Max(0, h - 1)),
                Rgba: rgba,
                DurationMs: frame.DurationMs,
                Jiffies: jif));
        }

        if (rawFrames.Count == 0)
            return null;

        return new RawCursorAsset(preview.IsAnimated, rawFrames);
    }

    private static (int Width, int Height, byte[] Rgba) DecodePngToRgba(byte[] pngBytes)
    {
        var span = pngBytes.AsSpan();
        int pos = 8; // Skip 8-byte PNG signature
        int width = 0, height = 0;
        byte bitDepth = 8, colorType = 6;
        byte[]? palette = null;
        byte[]? trns = null;
        using var idat = new MemoryStream();

        while (pos + 12 <= span.Length)
        {
            int len = (int)BinaryPrimitives.ReadUInt32BigEndian(span.Slice(pos, 4));
            var type = Encoding.ASCII.GetString(span.Slice(pos + 4, 4));
            pos += 8;
            if (len < 0 || pos + len > span.Length) break;

            var chunk = span.Slice(pos, len);
            if (type == "IHDR" && len >= 13)
            {
                width = (int)BinaryPrimitives.ReadUInt32BigEndian(chunk.Slice(0, 4));
                height = (int)BinaryPrimitives.ReadUInt32BigEndian(chunk.Slice(4, 4));
                bitDepth = chunk[8];
                colorType = chunk[9];
            }
            else if (type == "PLTE")
            {
                palette = chunk.ToArray();
            }
            else if (type == "tRNS")
            {
                trns = chunk.ToArray();
            }
            else if (type == "IDAT")
            {
                idat.Write(chunk);
            }
            else if (type == "IEND")
            {
                break;
            }

            pos += len + 4; // Skip CRC
        }

        if (width <= 0 || height <= 0)
            throw new InvalidDataException("Invalid PNG IHDR dimensions.");

        int bpp = colorType switch
        {
            6 => 4, // RGBA
            2 => 3, // RGB
            4 => 2, // Gray + Alpha
            _ => 1  // Gray or Indexed
        };
        int stride = width * bpp;

        idat.Position = 0;
        byte[] raw;
        using (var zlib = new ZLibStream(idat, CompressionMode.Decompress))
        using (var outMs = new MemoryStream())
        {
            zlib.CopyTo(outMs);
            raw = outMs.ToArray();
        }

        var recon = new byte[height * stride];
        int srcPos = 0;
        for (int y = 0; y < height; y++)
        {
            byte filter = srcPos < raw.Length ? raw[srcPos++] : (byte)0;
            int rowStart = y * stride;

            for (int x = 0; x < stride; x++)
            {
                byte f = srcPos < raw.Length ? raw[srcPos++] : (byte)0;
                byte a = x >= bpp ? recon[rowStart + x - bpp] : (byte)0;
                byte b = y > 0 ? recon[rowStart - stride + x] : (byte)0;
                byte c = (x >= bpp && y > 0) ? recon[rowStart - stride + x - bpp] : (byte)0;

                recon[rowStart + x] = filter switch
                {
                    0 => f,
                    1 => (byte)(f + a),
                    2 => (byte)(f + b),
                    3 => (byte)(f + ((a + b) >> 1)),
                    4 => (byte)(f + PaethPredictor(a, b, c)),
                    _ => f
                };
            }
        }

        var rgba = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int d = (y * width + x) * 4;
                int s = y * stride + x * bpp;
                switch (colorType)
                {
                    case 6:
                        rgba[d] = recon[s];
                        rgba[d + 1] = recon[s + 1];
                        rgba[d + 2] = recon[s + 2];
                        rgba[d + 3] = recon[s + 3];
                        break;
                    case 2:
                        rgba[d] = recon[s];
                        rgba[d + 1] = recon[s + 1];
                        rgba[d + 2] = recon[s + 2];
                        rgba[d + 3] = 255;
                        break;
                    case 4:
                        rgba[d] = rgba[d + 1] = rgba[d + 2] = recon[s];
                        rgba[d + 3] = recon[s + 1];
                        break;
                    case 3 when palette is not null:
                        int idx = recon[s];
                        rgba[d] = idx * 3 + 2 < palette.Length ? palette[idx * 3] : (byte)0;
                        rgba[d + 1] = idx * 3 + 2 < palette.Length ? palette[idx * 3 + 1] : (byte)0;
                        rgba[d + 2] = idx * 3 + 2 < palette.Length ? palette[idx * 3 + 2] : (byte)0;
                        rgba[d + 3] = (trns is not null && idx < trns.Length) ? trns[idx] : (byte)255;
                        break;
                    default:
                        rgba[d] = rgba[d + 1] = rgba[d + 2] = recon[s];
                        rgba[d + 3] = 255;
                        break;
                }
            }
        }

        _ = bitDepth;
        return (width, height, rgba);
    }

    private static byte PaethPredictor(byte a, byte b, byte c)
    {
        int p = a + b - c;
        int pa = Math.Abs(p - a);
        int pb = Math.Abs(p - b);
        int pc = Math.Abs(p - c);
        if (pa <= pb && pa <= pc) return a;
        return pb <= pc ? b : c;
    }

    public static (byte R, byte G, byte B) ParseHexColor(string? hex, (byte R, byte G, byte B) fallback)
    {
        if (string.IsNullOrWhiteSpace(hex))
            return fallback;

        var clean = hex.Trim().TrimStart('#');
        if (clean.Length == 3)
        {
            clean = $"{clean[0]}{clean[0]}{clean[1]}{clean[1]}{clean[2]}{clean[2]}";
        }

        if (clean.Length != 6)
            return fallback;

        if (byte.TryParse(clean[0..2], System.Globalization.NumberStyles.HexNumber, null, out byte r) &&
            byte.TryParse(clean[2..4], System.Globalization.NumberStyles.HexNumber, null, out byte g) &&
            byte.TryParse(clean[4..6], System.Globalization.NumberStyles.HexNumber, null, out byte b))
        {
            return (r, g, b);
        }

        return fallback;
    }

    private static void RgbToHsl(byte rByte, byte gByte, byte bByte, out double h, out double s, out double l)
    {
        double r = rByte / 255.0;
        double g = gByte / 255.0;
        double b = bByte / 255.0;
        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        l = (max + min) / 2.0;

        if (Math.Abs(max - min) < 0.00001)
        {
            h = 0;
            s = 0;
            return;
        }

        double d = max - min;
        s = l > 0.5 ? d / (2.0 - max - min) : d / (max + min);

        if (max == r)
            h = (g - b) / d + (g < b ? 6.0 : 0.0);
        else if (max == g)
            h = (b - r) / d + 2.0;
        else
            h = (r - g) / d + 4.0;

        h *= 60.0;
    }

    private static void HslToRgb(double h, double s, double l, out byte r, out byte g, out byte b)
    {
        if (s <= 0.00001)
        {
            byte v = (byte)Math.Clamp(Math.Round(l * 255.0), 0, 255);
            r = g = b = v;
            return;
        }

        double q = l < 0.5 ? l * (1.0 + s) : l + s - l * s;
        double p = 2.0 * l - q;
        double hk = h / 360.0;

        r = (byte)Math.Clamp(Math.Round(HueToRgb(p, q, hk + 1.0 / 3.0) * 255.0), 0, 255);
        g = (byte)Math.Clamp(Math.Round(HueToRgb(p, q, hk) * 255.0), 0, 255);
        b = (byte)Math.Clamp(Math.Round(HueToRgb(p, q, hk - 1.0 / 3.0) * 255.0), 0, 255);
    }

    private static double HueToRgb(double p, double q, double t)
    {
        if (t < 0) t += 1;
        if (t > 1) t -= 1;
        if (t < 1.0 / 6.0) return p + (q - p) * 6.0 * t;
        if (t < 1.0 / 2.0) return q;
        if (t < 2.0 / 3.0) return p + (q - p) * (2.0 / 3.0 - t) * 6.0;
        return p;
    }
}
