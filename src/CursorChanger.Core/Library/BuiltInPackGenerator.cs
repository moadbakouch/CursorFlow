using System.Buffers.Binary;
using System.Text;
using CursorChanger.Core.Models;

namespace CursorChanger.Core.Library;

/// <summary>
/// Generates complete 17-role high-contrast 32-bit RGBA .cur and animated RIFF .ani starter packs
/// so the app works immediately out of the box (even offline) with full variation support.
/// </summary>
public static class BuiltInPackGenerator
{
    public sealed record StarterThemeSpec(
        string Id,
        string Name,
        string Description,
        string AccentHex,
        (byte R, byte G, byte B) FillColor,
        (byte R, byte G, byte B) StrokeColor,
        List<string> Tags);

    public static readonly IReadOnlyList<StarterThemeSpec> Themes =
    [
        new(
            "builtin-cyber-cyan",
            "Cyber Neon Cyan",
            "Sleek obsidian core with electric cyan edge glow and 12-frame smooth animated spinners.",
            "#06b6d4",
            (11, 18, 32),
            (34, 211, 238),
            ["Built-In", "Animated", "Neon", "Full Suite"]),
        new(
            "builtin-obsidian-minimal",
            "Obsidian Minimal",
            "Ultra-clean dark pointer with crisp snow-white border across all 17 system states.",
            "#f8fafc",
            (15, 23, 42),
            (248, 250, 252),
            ["Built-In", "Animated", "Minimal", "Full Suite"]),
        new(
            "builtin-solar-amber",
            "Solar Amber Tactical",
            "High-visibility golden amber gaming cursor set with precision crosshair and animated ring.",
            "#f59e0b",
            (24, 20, 14),
            (251, 191, 36),
            ["Built-In", "Animated", "Gaming", "Full Suite"]),
        new(
            "builtin-amethyst-pulse",
            "Amethyst Pulse",
            "Vibrant pastel-violet aesthetic cursor suite with smooth link pointer and orbit loader.",
            "#c084fc",
            (23, 15, 42),
            (192, 132, 252),
            ["Built-In", "Animated", "Aesthetic", "Full Suite"])
    ];

    public static CursorPack GenerateThemePack(StarterThemeSpec spec, string packsRootDir)
    {
        var packDir = Path.Combine(packsRootDir, spec.Id);
        Directory.CreateDirectory(packDir);

        var roleFiles = new Dictionary<CursorRole, string>();

        foreach (var meta in CursorRoleCatalog.All)
        {
            var role = meta.Role;
            if (role == CursorRole.Wait || role == CursorRole.AppStarting)
            {
                var fileName = $"{meta.RegistryName.ToLowerInvariant()}.ani";
                var fullPath = Path.Combine(packDir, fileName);
                if (!File.Exists(fullPath))
                {
                    var frames = new List<byte[]>(12);
                    var (hotX, hotY) = GetHotspot(role);
                    for (int f = 0; f < 12; f++)
                    {
                        float angleOffset = (float)(f * (Math.PI * 2.0 / 12.0));
                        var rgba = RenderRoleRgba(role, 32, spec.FillColor, spec.StrokeColor, angleOffset);
                        frames.Add(BuildCurBytesFromRgba(rgba, 32, 32, (ushort)hotX, (ushort)hotY));
                    }
                    File.WriteAllBytes(fullPath, BuildAniBytes(frames, jifRate: 3)); // 3/60s = 50ms (20 FPS)
                }
                roleFiles[role] = fileName;
            }
            else
            {
                var fileName = $"{meta.RegistryName.ToLowerInvariant()}.cur";
                var fullPath = Path.Combine(packDir, fileName);
                if (!File.Exists(fullPath))
                {
                    var (hotX, hotY) = GetHotspot(role);
                    var rgba = RenderRoleRgba(role, 32, spec.FillColor, spec.StrokeColor, 0f);
                    File.WriteAllBytes(fullPath, BuildCurBytesFromRgba(rgba, 32, 32, (ushort)hotX, (ushort)hotY));
                }
                roleFiles[role] = fileName;
            }
        }

        return new CursorPack
        {
            Id = spec.Id,
            Name = spec.Name,
            Author = "CursorFlow Studio",
            Description = spec.Description,
            SourceName = "Built-In",
            License = "MIT",
            Tags = [.. spec.Tags],
            IsBuiltIn = true,
            HasAnimatedCursors = true,
            AccentColor = spec.AccentHex,
            DirectoryPath = Path.GetFullPath(packDir),
            RoleFiles = roleFiles,
            InstalledAt = DateTimeOffset.UtcNow
        };
    }

    private static (int X, int Y) GetHotspot(CursorRole role) => role switch
    {
        CursorRole.Arrow => (3, 3),
        CursorRole.Help => (3, 3),
        CursorRole.AppStarting => (3, 3),
        CursorRole.Hand => (9, 3),
        CursorRole.NWPen => (4, 27),
        CursorRole.UpArrow => (16, 4),
        CursorRole.Pin => (16, 28),
        _ => (16, 16)
    };

    /// <summary>
    /// Writes a standard Windows 32-bit BGRA DIB .cur file universally supported by Win32 LoadCursorFromFileW.
    /// </summary>
    public static byte[] BuildCurBytesFromRgba(byte[] rgba, int width, int height, ushort hotspotX, ushort hotspotY)
    {
        int xorBytes = width * height * 4;
        int andStride = ((width + 31) / 32) * 4;
        int andBytes = andStride * height;
        int dibTotal = 40 + xorBytes + andBytes;

        var buf = new byte[6 + 16 + dibTotal];
        var span = buf.AsSpan();

        // ICONDIR (Type = 2 for CUR)
        BinaryPrimitives.WriteUInt16LittleEndian(span.Slice(0, 2), 0);
        BinaryPrimitives.WriteUInt16LittleEndian(span.Slice(2, 2), 2);
        BinaryPrimitives.WriteUInt16LittleEndian(span.Slice(4, 2), 1);

        // ICONDIRENTRY
        span[6] = (byte)(width >= 256 ? 0 : width);
        span[7] = (byte)(height >= 256 ? 0 : height);
        span[8] = 0;
        span[9] = 0;
        BinaryPrimitives.WriteUInt16LittleEndian(span.Slice(10, 2), hotspotX);
        BinaryPrimitives.WriteUInt16LittleEndian(span.Slice(12, 2), hotspotY);
        BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(14, 4), (uint)dibTotal);
        BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(18, 4), 22);

        // BITMAPINFOHEADER
        var dib = span.Slice(22);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.Slice(0, 4), 40);
        BinaryPrimitives.WriteInt32LittleEndian(dib.Slice(4, 4), width);
        BinaryPrimitives.WriteInt32LittleEndian(dib.Slice(8, 4), height * 2);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.Slice(12, 2), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.Slice(14, 2), 32);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.Slice(20, 4), (uint)(xorBytes + andBytes));

        // Bottom-up 32-bit BGRA XOR mask + 1-bit AND mask
        int xorStart = 40;
        int andStart = 40 + xorBytes;

        for (int y = 0; y < height; y++)
        {
            int dstRow = height - 1 - y;
            int xorRowOffset = xorStart + dstRow * width * 4;
            int andRowOffset = andStart + dstRow * andStride;

            for (int x = 0; x < width; x++)
            {
                int srcIdx = (y * width + x) * 4;
                byte r = rgba[srcIdx];
                byte g = rgba[srcIdx + 1];
                byte b = rgba[srcIdx + 2];
                byte a = rgba[srcIdx + 3];

                int px = xorRowOffset + x * 4;
                dib[px] = b;
                dib[px + 1] = g;
                dib[px + 2] = r;
                dib[px + 3] = a;

                if (a == 0)
                {
                    dib[andRowOffset + (x >> 3)] |= (byte)(1 << (7 - (x & 7)));
                }
            }
        }

        return buf;
    }

    /// <summary>
    /// Writes a standard RIFF ACON (.ani) animated cursor container from multiple .cur frame buffers.
    /// </summary>
    public static byte[] BuildAniBytes(IReadOnlyList<byte[]> curFrames, uint jifRate)
    {
        using var framList = new MemoryStream();
        framList.Write(Encoding.ASCII.GetBytes("fram"));
        Span<byte> sz = stackalloc byte[4];

        foreach (var frame in curFrames)
        {
            framList.Write(Encoding.ASCII.GetBytes("icon"));
            BinaryPrimitives.WriteUInt32LittleEndian(sz, (uint)frame.Length);
            framList.Write(sz);
            framList.Write(frame);
            if ((frame.Length & 1) == 1)
                framList.WriteByte(0);
        }

        var framBytes = framList.ToArray();

        using var riffBody = new MemoryStream();
        riffBody.Write(Encoding.ASCII.GetBytes("ACON"));

        // anih chunk (36 bytes)
        riffBody.Write(Encoding.ASCII.GetBytes("anih"));
        Span<byte> anihBlock = stackalloc byte[4 + 36];
        BinaryPrimitives.WriteUInt32LittleEndian(anihBlock.Slice(0, 4), 36);
        BinaryPrimitives.WriteUInt32LittleEndian(anihBlock.Slice(4, 4), 36); // cbSize
        BinaryPrimitives.WriteUInt32LittleEndian(anihBlock.Slice(8, 4), (uint)curFrames.Count); // cFrames
        BinaryPrimitives.WriteUInt32LittleEndian(anihBlock.Slice(12, 4), (uint)curFrames.Count); // cSteps
        BinaryPrimitives.WriteUInt32LittleEndian(anihBlock.Slice(32, 4), jifRate); // iDispRate
        BinaryPrimitives.WriteUInt32LittleEndian(anihBlock.Slice(36, 4), 1); // AF_ICON flag
        riffBody.Write(anihBlock);

        // LIST fram chunk
        riffBody.Write(Encoding.ASCII.GetBytes("LIST"));
        Span<byte> listLen = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(listLen, (uint)framBytes.Length);
        riffBody.Write(listLen);
        riffBody.Write(framBytes);

        var bodyBytes = riffBody.ToArray();
        using var finalStream = new MemoryStream(8 + bodyBytes.Length);
        finalStream.Write(Encoding.ASCII.GetBytes("RIFF"));
        Span<byte> riffLen = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(riffLen, (uint)bodyBytes.Length);
        finalStream.Write(riffLen);
        finalStream.Write(bodyBytes);

        return finalStream.ToArray();
    }

    private static byte[] RenderRoleRgba(
        CursorRole role,
        int size,
        (byte R, byte G, byte B) fill,
        (byte R, byte G, byte B) stroke,
        float animAngle)
    {
        var rgba = new byte[size * size * 4];

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float px = x + 0.5f;
                float py = y + 0.5f;

                float dist = EvaluateRoleSdf(role, px, py);

                byte outR = 0, outG = 0, outB = 0, outA = 0;

                // Anti-aliased fill + 1.6px outer stroke
                if (dist <= 1.65f)
                {
                    float outerAlpha = Math.Clamp(1.65f - dist, 0f, 1f);
                    float innerBlend = Math.Clamp(0.35f - dist, 0f, 1f);

                    outR = (byte)Math.Round(stroke.R * (1f - innerBlend) + fill.R * innerBlend);
                    outG = (byte)Math.Round(stroke.G * (1f - innerBlend) + fill.G * innerBlend);
                    outB = (byte)Math.Round(stroke.B * (1f - innerBlend) + fill.B * innerBlend);
                    outA = (byte)Math.Round(outerAlpha * 255f);
                }

                // Overlay animated spinner arc for Wait & AppStarting
                if (role == CursorRole.Wait || role == CursorRole.AppStarting)
                {
                    float cx = role == CursorRole.Wait ? 16f : 22f;
                    float cy = role == CursorRole.Wait ? 16f : 22f;
                    float radius = role == CursorRole.Wait ? 9.5f : 6.2f;
                    float thickness = role == CursorRole.Wait ? 2.4f : 1.8f;

                    float dx = px - cx;
                    float dy = py - cy;
                    float r = MathF.Sqrt(dx * dx + dy * dy);
                    float ringDist = MathF.Abs(r - radius) - thickness;

                    if (ringDist < 1.0f)
                    {
                        float ringAlpha = Math.Clamp(1.0f - ringDist, 0f, 1f);
                        float theta = MathF.Atan2(dy, dx) - animAngle;
                        while (theta < 0) theta += MathF.PI * 2f;
                        while (theta >= MathF.PI * 2f) theta -= MathF.PI * 2f;

                        float trail = theta / (MathF.PI * 2f); // 0..1 around ring
                        byte arcR = (byte)Math.Round(fill.R * (1f - trail) + stroke.R * trail);
                        byte arcG = (byte)Math.Round(fill.G * (1f - trail) + stroke.G * trail);
                        byte arcB = (byte)Math.Round(fill.B * (1f - trail) + stroke.B * trail);
                        byte arcA = (byte)Math.Round(ringAlpha * (80f + 175f * trail));

                        BlendOver(ref outR, ref outG, ref outB, ref outA, arcR, arcG, arcB, arcA);
                    }
                }

                // Overlay crisp hover dot on Hand cursor
                if (role == CursorRole.Hand)
                {
                    float dotDist = MathF.Sqrt((px - 9f) * (px - 9f) + (py - 4.5f) * (py - 4.5f)) - 1.8f;
                    if (dotDist < 0.8f)
                    {
                        byte dotA = (byte)Math.Round(Math.Clamp(0.8f - dotDist, 0f, 1f) * 255f);
                        BlendOver(ref outR, ref outG, ref outB, ref outA, stroke.R, stroke.G, stroke.B, dotA);
                    }
                }

                int idx = (y * size + x) * 4;
                rgba[idx] = outR;
                rgba[idx + 1] = outG;
                rgba[idx + 2] = outB;
                rgba[idx + 3] = outA;
            }
        }

        return rgba;
    }

    private static void BlendOver(ref byte dstR, ref byte dstG, ref byte dstB, ref byte dstA, byte srcR, byte srcG, byte srcB, byte srcA)
    {
        float sa = srcA / 255f;
        float da = dstA / 255f;
        float outAlpha = sa + da * (1f - sa);
        if (outAlpha <= 0.001f)
            return;

        dstR = (byte)Math.Round((srcR * sa + dstR * da * (1f - sa)) / outAlpha);
        dstG = (byte)Math.Round((srcG * sa + dstG * da * (1f - sa)) / outAlpha);
        dstB = (byte)Math.Round((srcB * sa + dstB * da * (1f - sa)) / outAlpha);
        dstA = (byte)Math.Round(outAlpha * 255f);
    }

    private static float EvaluateRoleSdf(CursorRole role, float x, float y)
    {
        return role switch
        {
            CursorRole.Arrow => SdfPointer(x, y, 1.0f),
            CursorRole.AppStarting => SdfPointer(x, y, 0.82f),
            CursorRole.Help => Math.Min(SdfPointer(x, y, 0.85f),
                Math.Min(SdfSegment(x, y, 21f, 17f, 23f, 21f, 1.5f), SdfCircle(x, y, 22.5f, 25f, 1.4f))),
            CursorRole.Hand => Math.Min(
                Math.Min(SdfSegment(x, y, 9f, 4f, 9f, 19f, 2.2f), SdfBox(x, y, 13.5f, 18.5f, 6.2f, 5.5f, 2.5f)),
                SdfBox(x, y, 13.5f, 23.0f, 5.2f, 3.8f, 2.0f)),
            CursorRole.IBeam => Math.Min(
                SdfSegment(x, y, 16f, 5f, 16f, 27f, 1.1f),
                Math.Min(SdfSegment(x, y, 11.5f, 5f, 20.5f, 5f, 1.1f), SdfSegment(x, y, 11.5f, 27f, 20.5f, 27f, 1.1f))),
            CursorRole.Wait => SdfCircle(x, y, 16f, 16f, 2.2f),
            CursorRole.Crosshair => Math.Min(
                Math.Min(SdfSegment(x, y, 16f, 4f, 16f, 12f, 1.1f), SdfSegment(x, y, 16f, 20f, 16f, 28f, 1.1f)),
                Math.Min(SdfSegment(x, y, 4f, 16f, 12f, 16f, 1.1f), SdfSegment(x, y, 20f, 16f, 28f, 16f, 1.1f))),
            CursorRole.NWPen => Math.Min(
                SdfSegment(x, y, 6f, 25f, 23f, 8f, 2.2f),
                SdfSegment(x, y, 4f, 27f, 7f, 24f, 1.0f)),
            CursorRole.No => Math.Min(
                MathF.Abs(MathF.Sqrt((x - 16f) * (x - 16f) + (y - 16f) * (y - 16f)) - 9.5f) - 1.6f,
                SdfSegment(x, y, 9.5f, 9.5f, 22.5f, 22.5f, 1.6f)),
            CursorRole.SizeNS => SdfDoubleArrow(x, y, 16f, 5f, 16f, 27f),
            CursorRole.SizeWE => SdfDoubleArrow(x, y, 5f, 16f, 27f, 16f),
            CursorRole.SizeNWSE => SdfDoubleArrow(x, y, 6f, 6f, 26f, 26f),
            CursorRole.SizeNESW => SdfDoubleArrow(x, y, 26f, 6f, 6f, 26f),
            CursorRole.SizeAll => Math.Min(
                SdfDoubleArrow(x, y, 16f, 4f, 16f, 28f),
                SdfDoubleArrow(x, y, 4f, 16f, 28f, 16f)),
            CursorRole.UpArrow => Math.Min(
                SdfSegment(x, y, 16f, 6f, 16f, 26f, 1.8f),
                Math.Min(SdfSegment(x, y, 16f, 5f, 10f, 12f, 1.8f), SdfSegment(x, y, 16f, 5f, 22f, 12f, 1.8f))),
            CursorRole.Pin => Math.Min(
                SdfCircle(x, y, 16f, 12f, 6.2f),
                SdfSegment(x, y, 16f, 16f, 16f, 27f, 1.8f)),
            CursorRole.Person => Math.Min(
                SdfCircle(x, y, 16f, 10f, 4.4f),
                SdfBox(x, y, 16f, 22.5f, 7.2f, 4.2f, 3.5f)),
            _ => SdfPointer(x, y, 1.0f)
        };
    }

    private static float SdfPointer(float x, float y, float scale)
    {
        // Classic sleek angled pointer polygon
        Span<(float X, float Y)> poly =
        [
            (3f, 3f),
            (3f, 3f + 22f * scale),
            (3f + 5.5f * scale, 3f + 17f * scale),
            (3f + 9.5f * scale, 3f + 25f * scale),
            (3f + 12.5f * scale, 3f + 23.6f * scale),
            (3f + 8.6f * scale, 3f + 15.8f * scale),
            (3f + 16f * scale, 3f + 15.5f * scale)
        ];
        return SdfPolygon(x, y, poly);
    }

    private static float SdfDoubleArrow(float x, float y, float x1, float y1, float x2, float y2)
    {
        float shaft = SdfSegment(x, y, x1, y1, x2, y2, 1.3f);
        float dx = x2 - x1;
        float dy = y2 - y1;
        float len = MathF.Sqrt(dx * dx + dy * dy);
        float ux = dx / len;
        float uy = dy / len;
        float px = -uy;
        float py = ux;

        float h = 4.6f;
        float head1A = SdfSegment(x, y, x1, y1, x1 + ux * h + px * h * 0.78f, y1 + uy * h + py * h * 0.78f, 1.3f);
        float head1B = SdfSegment(x, y, x1, y1, x1 + ux * h - px * h * 0.78f, y1 + uy * h - py * h * 0.78f, 1.3f);
        float head2A = SdfSegment(x, y, x2, y2, x2 - ux * h + px * h * 0.78f, y2 - uy * h + py * h * 0.78f, 1.3f);
        float head2B = SdfSegment(x, y, x2, y2, x2 - ux * h - px * h * 0.78f, y2 - uy * h - py * h * 0.78f, 1.3f);

        return Math.Min(shaft, Math.Min(Math.Min(head1A, head1B), Math.Min(head2A, head2B)));
    }

    private static float SdfCircle(float x, float y, float cx, float cy, float r) =>
        MathF.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) - r;

    private static float SdfSegment(float px, float py, float ax, float ay, float bx, float by, float radius)
    {
        float pax = px - ax, pay = py - ay;
        float bax = bx - ax, bay = by - ay;
        float denom = bax * bax + bay * bay;
        float h = denom > 0.0001f ? Math.Clamp((pax * bax + pay * bay) / denom, 0f, 1f) : 0f;
        float dx = pax - bax * h;
        float dy = pay - bay * h;
        return MathF.Sqrt(dx * dx + dy * dy) - radius;
    }

    private static float SdfBox(float px, float py, float cx, float cy, float hw, float hh, float cornerR)
    {
        float qx = MathF.Abs(px - cx) - (hw - cornerR);
        float qy = MathF.Abs(py - cy) - (hh - cornerR);
        float outDist = MathF.Sqrt(Math.Max(qx, 0f) * Math.Max(qx, 0f) + Math.Max(qy, 0f) * Math.Max(qy, 0f));
        float inDist = Math.Min(Math.Max(qx, qy), 0f);
        return outDist + inDist - cornerR;
    }

    private static float SdfPolygon(float px, float py, ReadOnlySpan<(float X, float Y)> v)
    {
        float d = float.MaxValue;
        float s = 1.0f;

        for (int i = 0, j = v.Length - 1; i < v.Length; j = i++)
        {
            float ex = v[j].X - v[i].X;
            float ey = v[j].Y - v[i].Y;
            float wx = px - v[i].X;
            float wy = py - v[i].Y;
            float t = Math.Clamp((wx * ex + wy * ey) / (ex * ex + ey * ey), 0f, 1f);
            float bx = wx - ex * t;
            float by = wy - ey * t;
            d = Math.Min(d, bx * bx + by * by);

            bool c1 = py >= v[i].Y;
            bool c2 = py < v[j].Y;
            bool c3 = ex * wy > ey * wx;
            if ((c1 && c2 && c3) || (!c1 && !c2 && !c3))
                s = -s;
        }

        return s * MathF.Sqrt(d);
    }
}
