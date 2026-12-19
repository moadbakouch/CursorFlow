using System.Buffers.Binary;
using CursorChanger.Core.Library;
using CursorChanger.Core.Models;

namespace CursorChanger.Core.Parsing;

/// <summary>
/// Pure managed converter that transforms Linux Xcursor ("Xcur") static and animated cursor files
/// into native Windows 32-bit .cur and RIFF ACON .ani files!
/// Enables thousands of Pling / GNOME-Look / KDE anime & animated cursor packs to run natively on Windows.
/// </summary>
public static class XcursorConverter
{
    private const uint ImageChunkType = 0xFFFD0002u;

    private static readonly Dictionary<string, CursorRole> X11NameToWindowsRole = new(StringComparer.OrdinalIgnoreCase)
    {
        ["default"] = CursorRole.Arrow,
        ["left_ptr"] = CursorRole.Arrow,
        ["arrow"] = CursorRole.Arrow,
        ["top_left_arrow"] = CursorRole.Arrow,
        ["pointer"] = CursorRole.Hand,
        ["hand2"] = CursorRole.Hand,
        ["hand1"] = CursorRole.Hand,
        ["pointing_hand"] = CursorRole.Hand,
        ["link"] = CursorRole.Hand,
        ["text"] = CursorRole.IBeam,
        ["xterm"] = CursorRole.IBeam,
        ["ibeam"] = CursorRole.IBeam,
        ["wait"] = CursorRole.Wait,
        ["watch"] = CursorRole.Wait,
        ["progress"] = CursorRole.AppStarting,
        ["left_ptr_watch"] = CursorRole.AppStarting,
        ["half-busy"] = CursorRole.AppStarting,
        ["help"] = CursorRole.Help,
        ["question_arrow"] = CursorRole.Help,
        ["whats_this"] = CursorRole.Help,
        ["crosshair"] = CursorRole.Crosshair,
        ["cross"] = CursorRole.Crosshair,
        ["tcross"] = CursorRole.Crosshair,
        ["pencil"] = CursorRole.NWPen,
        ["not-allowed"] = CursorRole.No,
        ["no-drop"] = CursorRole.No,
        ["forbidden"] = CursorRole.No,
        ["crossed_circle"] = CursorRole.No,
        ["ns-resize"] = CursorRole.SizeNS,
        ["sb_v_double_arrow"] = CursorRole.SizeNS,
        ["size_ver"] = CursorRole.SizeNS,
        ["v_double_arrow"] = CursorRole.SizeNS,
        ["ew-resize"] = CursorRole.SizeWE,
        ["sb_h_double_arrow"] = CursorRole.SizeWE,
        ["size_hor"] = CursorRole.SizeWE,
        ["h_double_arrow"] = CursorRole.SizeWE,
        ["nwse-resize"] = CursorRole.SizeNWSE,
        ["fd_double_arrow"] = CursorRole.SizeNWSE,
        ["size_fdiag"] = CursorRole.SizeNWSE,
        ["nesw-resize"] = CursorRole.SizeNESW,
        ["bd_double_arrow"] = CursorRole.SizeNESW,
        ["size_bdiag"] = CursorRole.SizeNESW,
        ["move"] = CursorRole.SizeAll,
        ["all-scroll"] = CursorRole.SizeAll,
        ["fleur"] = CursorRole.SizeAll,
        ["size_all"] = CursorRole.SizeAll,
        ["center_ptr"] = CursorRole.UpArrow,
        ["up_arrow"] = CursorRole.UpArrow,
        ["sb_up_arrow"] = CursorRole.UpArrow
    };

    public static bool IsXcursorBytes(ReadOnlySpan<byte> data) =>
        data.Length >= 16 &&
        data[0] == (byte)'X' &&
        data[1] == (byte)'c' &&
        data[2] == (byte)'u' &&
        data[3] == (byte)'r';

    public static bool IsXcursorFile(string path)
    {
        try
        {
            using var fs = File.OpenRead(path);
            Span<byte> hdr = stackalloc byte[4];
            return fs.Read(hdr) == 4 &&
                   hdr[0] == (byte)'X' && hdr[1] == (byte)'c' && hdr[2] == (byte)'u' && hdr[3] == (byte)'r';
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Scans a directory containing Linux Xcursor files (typically under `cursors/`), converts every recognized
    /// static/animated Xcursor into a Windows .cur or .ani file in-place, and deletes the raw Xcur files.
    /// Returns the number of converted Windows cursor files.
    /// </summary>
    public static int ConvertDirectoryXcursorsInPlace(string directory)
    {
        if (!Directory.Exists(directory))
            return 0;

        int converted = 0;
        var assignedRoles = new HashSet<CursorRole>();

        var files = Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
            .Where(f => !f.EndsWith(".cur", StringComparison.OrdinalIgnoreCase) &&
                        !f.EndsWith(".ani", StringComparison.OrdinalIgnoreCase) &&
                        !f.EndsWith(".inf", StringComparison.OrdinalIgnoreCase) &&
                        !f.EndsWith(".crs", StringComparison.OrdinalIgnoreCase) &&
                        !f.EndsWith(".png", StringComparison.OrdinalIgnoreCase) &&
                        !f.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
            .ToList();

        foreach (var file in files)
        {
            byte[] bytes;
            try
            {
                bytes = File.ReadAllBytes(file);
            }
            catch
            {
                continue;
            }

            if (!IsXcursorBytes(bytes))
                continue;

            var name = Path.GetFileName(file);
            bool hasMappedRole = X11NameToWindowsRole.TryGetValue(name, out var role);
            if (hasMappedRole && assignedRoles.Contains(role))
                continue;

            var output = ConvertXcursorBytes(bytes);
            if (output is null)
                continue;

            var stem = hasMappedRole ? role.ToString().ToLowerInvariant() : SanitizeFileName(name);
            var ext = output.Value.IsAnimated ? ".ani" : ".cur";
            var destPath = Path.Combine(directory, $"{stem}{ext}");
            File.WriteAllBytes(destPath, output.Value.FileBytes);

            if (hasMappedRole)
                assignedRoles.Add(role);
            converted++;
        }

        return converted;
    }

    public static (bool IsAnimated, byte[] FileBytes)? ConvertXcursorBytes(ReadOnlySpan<byte> data)
    {
        if (!IsXcursorBytes(data))
            return null;

        uint headerSize = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(4, 4));
        uint ntoc = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(12, 4));

        var imagesByNominalSize = new Dictionary<uint, List<(int W, int H, int HotX, int HotY, uint DelayMs, byte[] Rgba)>>();

        int tocOffset = (int)headerSize;
        for (int i = 0; i < ntoc && tocOffset + 12 <= data.Length; i++, tocOffset += 12)
        {
            uint type = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(tocOffset, 4));
            uint subtype = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(tocOffset + 4, 4));
            uint pos = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(tocOffset + 8, 4));

            if (type != ImageChunkType || pos + 36 > (uint)data.Length)
                continue;

            int p = (int)pos;
            uint chunkHeader = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(p, 4));
            int width = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(p + 16, 4));
            int height = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(p + 20, 4));
            int xhot = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(p + 24, 4));
            int yhot = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(p + 28, 4));
            uint delayMs = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(p + 32, 4));

            if (width <= 0 || height <= 0 || width > 256 || height > 256)
                continue;

            int pixelOffset = p + (int)chunkHeader;
            int pixelBytes = width * height * 4;
            if (pixelOffset + pixelBytes > data.Length)
                continue;

            // Xcursor stores premultiplied ARGB in little-endian (B, G, R, A) -> un-premultiply to straight RGBA
            var rgba = new byte[pixelBytes];
            var src = data.Slice(pixelOffset, pixelBytes);
            for (int k = 0; k < pixelBytes; k += 4)
            {
                byte b = src[k];
                byte g = src[k + 1];
                byte r = src[k + 2];
                byte a = src[k + 3];

                if (a > 0 && a < 255)
                {
                    r = (byte)Math.Min(255, (r * 255) / a);
                    g = (byte)Math.Min(255, (g * 255) / a);
                    b = (byte)Math.Min(255, (b * 255) / a);
                }

                rgba[k] = r;
                rgba[k + 1] = g;
                rgba[k + 2] = b;
                rgba[k + 3] = a;
            }

            if (!imagesByNominalSize.TryGetValue(subtype, out var list))
            {
                list = [];
                imagesByNominalSize[subtype] = list;
            }
            list.Add((width, height, Math.Clamp(xhot, 0, width - 1), Math.Clamp(yhot, 0, height - 1), delayMs, rgba));
        }

        if (imagesByNominalSize.Count == 0)
            return null;

        // Pick best resolution closest to 48px (preferring 32..64px)
        var bestSize = imagesByNominalSize.Keys
            .OrderBy(sz => sz >= 32 && sz <= 64 ? 0 : 1)
            .ThenBy(sz => Math.Abs((int)sz - 48))
            .First();

        var frames = imagesByNominalSize[bestSize];
        if (frames.Count == 1)
        {
            var f = frames[0];
            var cur = BuiltInPackGenerator.BuildCurBytesFromRgba(f.Rgba, f.W, f.H, (ushort)f.HotX, (ushort)f.HotY);
            return (false, cur);
        }

        // Animated Xcursor -> Windows RIFF ACON .ani!
        var curFrames = new List<byte[]>(Math.Min(frames.Count, 90));
        uint avgDelay = 0;
        int takeCount = Math.Min(frames.Count, 90);
        for (int i = 0; i < takeCount; i++)
        {
            var f = frames[i];
            curFrames.Add(BuiltInPackGenerator.BuildCurBytesFromRgba(f.Rgba, f.W, f.H, (ushort)f.HotX, (ushort)f.HotY));
            avgDelay += f.DelayMs > 0 ? f.DelayMs : 60;
        }
        avgDelay /= (uint)takeCount;
        uint jifRate = (uint)Math.Clamp((int)Math.Round(avgDelay * 60.0 / 1000.0), 1, 60);

        return (true, BuiltInPackGenerator.BuildAniBytes(curFrames, jifRate));
    }

    private static string SanitizeFileName(string name)
    {
        var chars = name.Select(c => char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_').ToArray();
        var s = new string(chars).Trim('_');
        return string.IsNullOrWhiteSpace(s) ? "cursor" : s;
    }
}
