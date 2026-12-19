using CursorChanger.Core.Library;
using CursorChanger.Core.Models;
using CursorChanger.Core.Parsing;

namespace CursorChanger.Core.Studio;

public sealed record StudioDesignSpec(
    string Name,
    string PointerStyle,     // "sharp" | "rounded" | "dart" | "minimal" | "pixel" | "crosshair"
    string AnimationStyle,   // "ring" | "orbit" | "pulse" | "radar" | "dots"
    string FillHex,          // e.g. "#18181b"
    string OutlineHex,       // e.g. "#fafafa"
    string AccentHex,        // e.g. "#3b82f6"
    double OutlineWidth,     // 0.6 .. 2.8
    double Scale,            // 0.75 .. 1.15
    bool DropShadow,
    int Resolution = 32,     // 32 or 48
    string HandStyle = "classic",        // "classic" | "minimal" | "ring" | "target"
    string TextStyle = "serif",          // "serif" | "slim" | "rounded" | "bracket"
    string CrosshairStyle = "open"       // "open" | "dot" | "brackets" | "plus"
);

/// <summary>
/// Full parametric cursor creation engine, pixel-editor .cur exporter, and mix-and-match Kit Picker.
/// </summary>
public static class CursorStudioEngine
{
    public static IReadOnlyList<CursorPreviewData> PreviewDesign(StudioDesignSpec spec, bool allRoles = false)
    {
        int size = Math.Clamp(spec.Resolution, 24, 64);
        var roles = allRoles
            ? CursorRoleCatalog.All.Select(m => m.Role)
            : new[] { CursorRole.Arrow, CursorRole.Hand, CursorRole.IBeam, CursorRole.Wait, CursorRole.Crosshair, CursorRole.SizeNWSE };

        var fill = CursorRecolorEngine.ParseHexColor(spec.FillHex, (24, 24, 27));
        var outline = CursorRecolorEngine.ParseHexColor(spec.OutlineHex, (250, 250, 250));
        var accent = CursorRecolorEngine.ParseHexColor(spec.AccentHex, (250, 250, 250));

        var results = new List<CursorPreviewData>();
        foreach (var role in roles)
        {
            var (hotX, hotY) = GetHotspot(role, spec.PointerStyle, size);
            bool animated = role is CursorRole.Wait or CursorRole.AppStarting;

            if (animated)
            {
                var frames = new List<CursorFrameData>(12);
                for (int f = 0; f < 12; f++)
                {
                    float phase = (float)(f * Math.PI * 2.0 / 12.0);
                    var rgba = RenderRole(role, spec, size, fill, outline, accent, phase);
                    var png = CurAniDecoder.EncodeRgbaToPng(rgba, size, size);
                    frames.Add(new CursorFrameData($"data:image/png;base64,{Convert.ToBase64String(png)}", 50));
                }

                results.Add(new CursorPreviewData(
                    Role: role,
                    FileName: $"{role.ToString().ToLowerInvariant()}.ani",
                    IsAnimated: true,
                    Width: size,
                    Height: size,
                    HotspotX: hotX,
                    HotspotY: hotY,
                    Frames: frames));
            }
            else
            {
                var rgba = RenderRole(role, spec, size, fill, outline, accent, 0f);
                var png = CurAniDecoder.EncodeRgbaToPng(rgba, size, size);
                results.Add(new CursorPreviewData(
                    Role: role,
                    FileName: $"{role.ToString().ToLowerInvariant()}.cur",
                    IsAnimated: false,
                    Width: size,
                    Height: size,
                    HotspotX: hotX,
                    HotspotY: hotY,
                    Frames: [new CursorFrameData($"data:image/png;base64,{Convert.ToBase64String(png)}", 1000)]));
            }
        }

        return results;
    }

    public static CursorPack BuildAndSavePack(StudioDesignSpec spec, string packsRootDir)
    {
        int size = Math.Clamp(spec.Resolution, 24, 64);
        var packName = string.IsNullOrWhiteSpace(spec.Name) ? "Custom Studio Cursor" : spec.Name.Trim();
        var packId = PackResolver.GeneratePackId(packName);
        var packDir = Path.Combine(packsRootDir, packId);
        Directory.CreateDirectory(packDir);

        var fill = CursorRecolorEngine.ParseHexColor(spec.FillHex, (24, 24, 27));
        var outline = CursorRecolorEngine.ParseHexColor(spec.OutlineHex, (250, 250, 250));
        var accent = CursorRecolorEngine.ParseHexColor(spec.AccentHex, (250, 250, 250));

        var roleFiles = new Dictionary<CursorRole, string>();

        foreach (var meta in CursorRoleCatalog.All)
        {
            var role = meta.Role;
            var (hotX, hotY) = GetHotspot(role, spec.PointerStyle, size);

            if (role is CursorRole.Wait or CursorRole.AppStarting)
            {
                var curFrames = new List<byte[]>(12);
                for (int f = 0; f < 12; f++)
                {
                    float phase = (float)(f * Math.PI * 2.0 / 12.0);
                    var rgba = RenderRole(role, spec, size, fill, outline, accent, phase);
                    curFrames.Add(BuiltInPackGenerator.BuildCurBytesFromRgba(rgba, size, size, (ushort)hotX, (ushort)hotY));
                }

                var fileName = $"{meta.RegistryName.ToLowerInvariant()}.ani";
                File.WriteAllBytes(Path.Combine(packDir, fileName), BuiltInPackGenerator.BuildAniBytes(curFrames, jifRate: 3));
                roleFiles[role] = fileName;
            }
            else
            {
                var rgba = RenderRole(role, spec, size, fill, outline, accent, 0f);
                var fileName = $"{meta.RegistryName.ToLowerInvariant()}.cur";
                File.WriteAllBytes(Path.Combine(packDir, fileName), BuiltInPackGenerator.BuildCurBytesFromRgba(rgba, size, size, (ushort)hotX, (ushort)hotY));
                roleFiles[role] = fileName;
            }
        }

        return new CursorPack
        {
            Id = packId,
            Name = packName,
            Author = "You (Cursor Studio)",
            Description = $"Custom {spec.PointerStyle} cursor suite with {spec.AnimationStyle} animation across all 17 Windows states.",
            SourceName = "Cursor Studio",
            License = "Custom",
            Tags = ["Studio", "Custom", "Animated", "Full Suite"],
            IsBuiltIn = false,
            HasAnimatedCursors = true,
            AccentColor = spec.AccentHex,
            DirectoryPath = Path.GetFullPath(packDir),
            RoleFiles = roleFiles,
            InstalledAt = DateTimeOffset.UtcNow
        };
    }

    /// <summary>
    /// Exports a custom-drawn 32x32 (or NxN) RGBA pixel canvas directly to a .cur file inside a target pack (or creates a new pack).
    /// </summary>
    /// <summary>
    /// Decodes an existing non-animated .cur file from a pack into a 32x32 RGBA pixel buffer + hotspot
    /// so it can be edited directly in the Pixel & Hotspot Editor.
    /// </summary>
    public static (int Width, int Height, int HotspotX, int HotspotY, byte[] Rgba, bool WasAnimated) LoadRolePixelsForEditor(
        CursorPack pack,
        CursorRole role,
        int targetSize = 32)
    {
        var path = pack.GetResolvedFilePath(role);
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            throw new FileNotFoundException($"No cursor file mapped for {role} in '{pack.Name}'.");

        var raw = CursorRecolorEngine.DecodeToRawAsset(File.ReadAllBytes(path))
            ?? throw new InvalidDataException($"Could not decode '{Path.GetFileName(path)}'.");

        if (raw.IsAnimated && raw.Frames.Count > 1)
            throw new InvalidOperationException("Only non-animated (.cur) cursors can be edited in the pixel editor. Use Recolor for animated (.ani) cursors.");

        var f = raw.Frames[0];
        if (f.Width == targetSize && f.Height == targetSize)
        {
            return (targetSize, targetSize, f.HotspotX, f.HotspotY, f.Rgba, false);
        }

        // Nearest-neighbor / bilinear-safe resample to targetSize x targetSize while scaling hotspot proportionally
        var resampled = new byte[targetSize * targetSize * 4];
        for (int y = 0; y < targetSize; y++)
        {
            int sy = Math.Clamp((int)Math.Floor(y * (double)f.Height / targetSize), 0, f.Height - 1);
            for (int x = 0; x < targetSize; x++)
            {
                int sx = Math.Clamp((int)Math.Floor(x * (double)f.Width / targetSize), 0, f.Width - 1);
                int srcIdx = (sy * f.Width + sx) * 4;
                int dstIdx = (y * targetSize + x) * 4;
                resampled[dstIdx] = f.Rgba[srcIdx];
                resampled[dstIdx + 1] = f.Rgba[srcIdx + 1];
                resampled[dstIdx + 2] = f.Rgba[srcIdx + 2];
                resampled[dstIdx + 3] = f.Rgba[srcIdx + 3];
            }
        }

        int scaledHotX = Math.Clamp((int)Math.Round(f.HotspotX * (double)targetSize / f.Width), 0, targetSize - 1);
        int scaledHotY = Math.Clamp((int)Math.Round(f.HotspotY * (double)targetSize / f.Height), 0, targetSize - 1);
        return (targetSize, targetSize, scaledHotX, scaledHotY, resampled, false);
    }

    /// <summary>
    /// Saves multiple edited pixel roles (e.g. Arrow, Hand, IBeam, Crosshair, etc.) together into one pack.
    /// </summary>
    public static CursorPack SaveMultiRolePixelCursors(
        CursorLibraryManager library,
        string? targetPackId,
        string? newPackName,
        IReadOnlyList<(CursorRole Role, int Width, int Height, ushort HotspotX, ushort HotspotY, byte[] Rgba)> editedRoles)
    {
        if (editedRoles.Count == 0)
            throw new InvalidOperationException("No edited cursor roles provided.");

        if (!string.IsNullOrWhiteSpace(targetPackId))
        {
            var existing = library.GetPackById(targetPackId)
                ?? throw new KeyNotFoundException($"Pack '{targetPackId}' not found.");

            var overridesDir = Path.Combine(existing.DirectoryPath, "_overrides");
            Directory.CreateDirectory(overridesDir);

            foreach (var item in editedRoles)
            {
                var curBytes = BuiltInPackGenerator.BuildCurBytesFromRgba(item.Rgba, item.Width, item.Height, item.HotspotX, item.HotspotY);
                var destFile = Path.Combine(overridesDir, $"{item.Role.ToString().ToLowerInvariant()}_custom.cur");
                File.WriteAllBytes(destFile, curBytes);
                existing.CustomOverrides[item.Role] = Path.GetRelativePath(existing.DirectoryPath, destFile);
            }

            library.InvalidatePackPreviewCache(existing.DirectoryPath);
            return library.RegisterPack(existing);
        }

        var name = string.IsNullOrWhiteSpace(newPackName) ? "My Custom Pixel Pack" : newPackName.Trim();
        var packId = PackResolver.GeneratePackId(name);
        var packDir = Path.Combine(library.PacksRootDirectory, packId);
        Directory.CreateDirectory(packDir);

        var roleFiles = new Dictionary<CursorRole, string>();
        foreach (var item in editedRoles)
        {
            var curBytes = BuiltInPackGenerator.BuildCurBytesFromRgba(item.Rgba, item.Width, item.Height, item.HotspotX, item.HotspotY);
            var fileName = $"{item.Role.ToString().ToLowerInvariant()}.cur";
            File.WriteAllBytes(Path.Combine(packDir, fileName), curBytes);
            roleFiles[item.Role] = fileName;
        }

        var created = new CursorPack
        {
            Id = packId,
            Name = name,
            Author = "You (Pixel Editor)",
            Description = $"Hand-crafted custom cursor pack with {roleFiles.Count} edited variations.",
            SourceName = "Pixel Studio",
            Tags = ["Studio", "Pixel", "Custom"],
            IsBuiltIn = false,
            HasAnimatedCursors = false,
            AccentColor = "#f4f4f5",
            DirectoryPath = Path.GetFullPath(packDir),
            RoleFiles = roleFiles,
            InstalledAt = DateTimeOffset.UtcNow
        };

        return library.RegisterPack(created);
    }

    public static CursorPack SaveCustomPixelCursor(
        CursorLibraryManager library,
        string? targetPackId,
        string? newPackName,
        CursorRole role,
        int width,
        int height,
        ushort hotspotX,
        ushort hotspotY,
        byte[] rgbaBytes)
    {
        if (rgbaBytes.Length != width * height * 4)
            throw new ArgumentException($"Expected {width * height * 4} RGBA bytes, got {rgbaBytes.Length}.");

        var curBytes = BuiltInPackGenerator.BuildCurBytesFromRgba(rgbaBytes, width, height, hotspotX, hotspotY);

        if (!string.IsNullOrWhiteSpace(targetPackId))
        {
            var existing = library.GetPackById(targetPackId)
                ?? throw new KeyNotFoundException($"Pack '{targetPackId}' not found.");

            var overridesDir = Path.Combine(existing.DirectoryPath, "_overrides");
            Directory.CreateDirectory(overridesDir);
            var destFile = Path.Combine(overridesDir, $"{role.ToString().ToLowerInvariant()}_custom.cur");
            File.WriteAllBytes(destFile, curBytes);

            existing.CustomOverrides[role] = Path.GetRelativePath(existing.DirectoryPath, destFile);
            library.InvalidatePackPreviewCache(existing.DirectoryPath);
            return library.RegisterPack(existing);
        }

        var name = string.IsNullOrWhiteSpace(newPackName) ? "My Pixel Cursor" : newPackName.Trim();
        var packId = PackResolver.GeneratePackId(name);
        var packDir = Path.Combine(library.PacksRootDirectory, packId);
        Directory.CreateDirectory(packDir);

        var fileName = $"{role.ToString().ToLowerInvariant()}.cur";
        File.WriteAllBytes(Path.Combine(packDir, fileName), curBytes);

        var created = new CursorPack
        {
            Id = packId,
            Name = name,
            Author = "You (Pixel Editor)",
            Description = "Hand-crafted custom cursor created in CursorFlow Pixel Studio.",
            SourceName = "Pixel Studio",
            Tags = ["Studio", "Pixel", "Custom"],
            IsBuiltIn = false,
            HasAnimatedCursors = false,
            AccentColor = "#f4f4f5",
            DirectoryPath = Path.GetFullPath(packDir),
            RoleFiles = new Dictionary<CursorRole, string> { [role] = fileName },
            InstalledAt = DateTimeOffset.UtcNow
        };

        return library.RegisterPack(created);
    }

    /// <summary>
    /// Mix-and-match Kit Picker: assembles a brand-new CursorPack by picking each role individually from any installed packs.
    /// </summary>
    public static CursorPack AssembleCustomKit(
        CursorLibraryManager library,
        string kitName,
        IReadOnlyDictionary<CursorRole, string> roleToSourcePackId)
    {
        var finalName = string.IsNullOrWhiteSpace(kitName) ? "My Custom Kit" : kitName.Trim();
        var packId = PackResolver.GeneratePackId(finalName);
        var packDir = Path.Combine(library.PacksRootDirectory, packId);
        Directory.CreateDirectory(packDir);

        var roleFiles = new Dictionary<CursorRole, string>();
        bool hasAni = false;

        foreach (var (role, srcPackId) in roleToSourcePackId)
        {
            var srcPack = library.GetPackById(srcPackId);
            var srcFile = srcPack?.GetResolvedFilePath(role);
            if (string.IsNullOrWhiteSpace(srcFile) || !File.Exists(srcFile))
                continue;

            var ext = Path.GetExtension(srcFile);
            if (ext.Equals(".ani", StringComparison.OrdinalIgnoreCase))
                hasAni = true;

            var destName = $"{role.ToString().ToLowerInvariant()}{ext}";
            File.Copy(srcFile, Path.Combine(packDir, destName), overwrite: true);
            roleFiles[role] = destName;
        }

        if (roleFiles.Count == 0)
            throw new InvalidOperationException("Select at least one cursor variation to assemble a custom kit.");

        var kit = new CursorPack
        {
            Id = packId,
            Name = finalName,
            Author = "You (Kit Picker)",
            Description = $"Hand-picked hybrid cursor kit combining {roleFiles.Count} variations from your library.",
            SourceName = "Kit Picker",
            Tags = hasAni ? ["Custom Kit", "Hybrid", "Animated"] : ["Custom Kit", "Hybrid"],
            IsBuiltIn = false,
            HasAnimatedCursors = hasAni,
            AccentColor = "#f4f4f5",
            DirectoryPath = Path.GetFullPath(packDir),
            RoleFiles = roleFiles,
            InstalledAt = DateTimeOffset.UtcNow
        };

        return library.RegisterPack(kit);
    }

    private static (int X, int Y) GetHotspot(CursorRole role, string pointerStyle, int size)
    {
        float k = size / 32f;
        if (role == CursorRole.Arrow && pointerStyle.Equals("crosshair", StringComparison.OrdinalIgnoreCase))
            return (size / 2, size / 2);

        return role switch
        {
            CursorRole.Arrow => ((int)MathF.Round(3f * k), (int)MathF.Round(3f * k)),
            CursorRole.Help => ((int)MathF.Round(3f * k), (int)MathF.Round(3f * k)),
            CursorRole.AppStarting => ((int)MathF.Round(3f * k), (int)MathF.Round(3f * k)),
            CursorRole.Hand => ((int)MathF.Round(10f * k), (int)MathF.Round(3f * k)),
            CursorRole.NWPen => ((int)MathF.Round(4f * k), (int)MathF.Round(27f * k)),
            CursorRole.UpArrow => (size / 2, (int)MathF.Round(4f * k)),
            CursorRole.Pin => (size / 2, (int)MathF.Round(28f * k)),
            _ => (size / 2, size / 2)
        };
    }

    private static byte[] RenderRole(
        CursorRole role,
        StudioDesignSpec spec,
        int size,
        (byte R, byte G, byte B) fill,
        (byte R, byte G, byte B) outline,
        (byte R, byte G, byte B) accent,
        float phase)
    {
        var rgba = new byte[size * size * 4];
        float invScale = 32f / size;
        float userScale = (float)Math.Clamp(spec.Scale, 0.72, 1.18);
        float strokeW = (float)Math.Clamp(spec.OutlineWidth, 0.5, 3.0);
        bool pixelMode = spec.PointerStyle.Equals("pixel", StringComparison.OrdinalIgnoreCase);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                // Snap to 2px virtual grid in Retro Pixel mode
                float vx = pixelMode ? (MathF.Floor(x / 2f) * 2f + 1f) * invScale : (x + 0.5f) * invScale;
                float vy = pixelMode ? (MathF.Floor(y / 2f) * 2f + 1f) * invScale : (y + 0.5f) * invScale;

                // Apply scale around anchor
                float anchorX = role is CursorRole.Arrow or CursorRole.Help or CursorRole.AppStarting ? 3f : 16f;
                float anchorY = role is CursorRole.Arrow or CursorRole.Help or CursorRole.AppStarting ? 3f : 16f;
                float sx = anchorX + (vx - anchorX) / userScale;
                float sy = anchorY + (vy - anchorY) / userScale;

                byte r = 0, g = 0, b = 0, a = 0;

                // Optional subtle soft drop shadow
                if (spec.DropShadow)
                {
                    float shadowDist = EvaluateRoleShape(role, spec, sx - 1.3f, sy - 1.6f);
                    if (shadowDist < strokeW + 1.8f)
                    {
                        float shAlpha = Math.Clamp((strokeW + 1.8f - shadowDist) / 2.2f, 0f, 1f) * 0.32f;
                        a = (byte)Math.Round(shAlpha * 255f);
                    }
                }

                float dist = EvaluateRoleShape(role, spec, sx, sy);

                if (dist <= strokeW + 0.4f)
                {
                    float outerAlpha = pixelMode
                        ? (dist <= strokeW ? 1f : 0f)
                        : Math.Clamp(strokeW + 0.4f - dist, 0f, 1f);
                    float innerBlend = pixelMode
                        ? (dist <= 0f ? 1f : 0f)
                        : Math.Clamp(0.35f - dist, 0f, 1f);

                    byte shapeR = (byte)Math.Round(outline.R * (1f - innerBlend) + fill.R * innerBlend);
                    byte shapeG = (byte)Math.Round(outline.G * (1f - innerBlend) + fill.G * innerBlend);
                    byte shapeB = (byte)Math.Round(outline.B * (1f - innerBlend) + fill.B * innerBlend);
                    byte shapeA = (byte)Math.Round(outerAlpha * 255f);

                    BlendOver(ref r, ref g, ref b, ref a, shapeR, shapeG, shapeB, shapeA);
                }

                // Accent highlight on Hand fingertip
                if (role == CursorRole.Hand)
                {
                    float dotDist = SdfCircle(sx, sy, 10f, 4.8f, 1.9f);
                    if (dotDist < 0.8f)
                    {
                        byte da = (byte)Math.Round(Math.Clamp(0.8f - dotDist, 0f, 1f) * 255f);
                        BlendOver(ref r, ref g, ref b, ref a, accent.R, accent.G, accent.B, da);
                    }
                }

                // Animated Wait & AppStarting indicator
                if (role is CursorRole.Wait or CursorRole.AppStarting)
                {
                    float cx = role == CursorRole.Wait ? 16f : 22f;
                    float cy = role == CursorRole.Wait ? 16f : 22f;
                    float rad = role == CursorRole.Wait ? 9.2f : 5.8f;
                    OverlayAnimation(ref r, ref g, ref b, ref a, vx, vy, cx, cy, rad, spec.AnimationStyle, fill, accent, phase);
                }

                int idx = (y * size + x) * 4;
                rgba[idx] = r;
                rgba[idx + 1] = g;
                rgba[idx + 2] = b;
                rgba[idx + 3] = a;
            }
        }

        return rgba;
    }

    private static void OverlayAnimation(
        ref byte r, ref byte g, ref byte b, ref byte a,
        float px, float py, float cx, float cy, float radius,
        string animStyle,
        (byte R, byte G, byte B) fill,
        (byte R, byte G, byte B) accent,
        float phase)
    {
        float dx = px - cx;
        float dy = py - cy;
        float distFromCenter = MathF.Sqrt(dx * dx + dy * dy);

        switch (animStyle.ToLowerInvariant())
        {
            case "orbit":
            {
                // Track ring + 2 opposite glowing orbiting satellites
                float track = MathF.Abs(distFromCenter - radius) - 0.9f;
                if (track < 0.8f)
                {
                    byte ta = (byte)Math.Round(Math.Clamp(0.8f - track, 0f, 1f) * 90f);
                    BlendOver(ref r, ref g, ref b, ref a, accent.R, accent.G, accent.B, ta);
                }

                for (int k = 0; k < 2; k++)
                {
                    float ang = phase + k * MathF.PI;
                    float ox = cx + MathF.Cos(ang) * radius;
                    float oy = cy + MathF.Sin(ang) * radius;
                    float d = SdfCircle(px, py, ox, oy, radius * 0.28f);
                    if (d < 0.9f)
                    {
                        byte da = (byte)Math.Round(Math.Clamp(0.9f - d, 0f, 1f) * 255f);
                        BlendOver(ref r, ref g, ref b, ref a, accent.R, accent.G, accent.B, da);
                    }
                }
                break;
            }
            case "pulse":
            {
                float p1 = (phase / (MathF.PI * 2f)) % 1f;
                float p2 = (p1 + 0.5f) % 1f;
                foreach (float p in new[] { p1, p2 })
                {
                    float curR = 1.8f + p * radius * 1.15f;
                    float ring = MathF.Abs(distFromCenter - curR) - 1.3f;
                    if (ring < 0.9f)
                    {
                        float fade = 1f - p;
                        byte pa = (byte)Math.Round(Math.Clamp(0.9f - ring, 0f, 1f) * fade * 245f);
                        BlendOver(ref r, ref g, ref b, ref a, accent.R, accent.G, accent.B, pa);
                    }
                }
                break;
            }
            case "radar":
            {
                if (distFromCenter <= radius + 1.2f)
                {
                    float theta = MathF.Atan2(dy, dx) - phase;
                    while (theta < 0) theta += MathF.PI * 2f;
                    while (theta >= MathF.PI * 2f) theta -= MathF.PI * 2f;
                    float wedge = theta / (MathF.PI * 2f);
                    if (wedge > 0.55f)
                    {
                        float strength = (wedge - 0.55f) / 0.45f;
                        float edge = Math.Clamp(radius + 0.8f - distFromCenter, 0f, 1f);
                        byte ra = (byte)Math.Round(strength * edge * 210f);
                        BlendOver(ref r, ref g, ref b, ref a, accent.R, accent.G, accent.B, ra);
                    }
                }
                float rim = MathF.Abs(distFromCenter - radius) - 0.9f;
                if (rim < 0.8f)
                {
                    byte ba = (byte)Math.Round(Math.Clamp(0.8f - rim, 0f, 1f) * 190f);
                    BlendOver(ref r, ref g, ref b, ref a, accent.R, accent.G, accent.B, ba);
                }
                break;
            }
            case "dots":
            {
                // 6 sequentially pulsing dots around a circle
                for (int k = 0; k < 6; k++)
                {
                    float ang = k * MathF.PI * 2f / 6f;
                    float dxDot = cx + MathF.Cos(ang) * radius;
                    float dyDot = cy + MathF.Sin(ang) * radius;
                    float diff = MathF.Abs(((ang - phase + MathF.PI * 3f) % (MathF.PI * 2f)) - MathF.PI);
                    float intensity = Math.Clamp(1f - diff / 2.2f, 0.25f, 1f);
                    float dotR = radius * (0.16f + 0.12f * intensity);
                    float d = SdfCircle(px, py, dxDot, dyDot, dotR);
                    if (d < 0.8f)
                    {
                        byte da = (byte)Math.Round(Math.Clamp(0.8f - d, 0f, 1f) * intensity * 255f);
                        BlendOver(ref r, ref g, ref b, ref a, accent.R, accent.G, accent.B, da);
                    }
                }
                break;
            }
            default: // "ring"
            {
                float thickness = radius * 0.25f;
                float ringDist = MathF.Abs(distFromCenter - radius) - thickness;
                if (ringDist < 1.0f)
                {
                    float ringAlpha = Math.Clamp(1.0f - ringDist, 0f, 1f);
                    float theta = MathF.Atan2(dy, dx) - phase;
                    while (theta < 0) theta += MathF.PI * 2f;
                    while (theta >= MathF.PI * 2f) theta -= MathF.PI * 2f;

                    float trail = theta / (MathF.PI * 2f);
                    byte arcR = (byte)Math.Round(fill.R * (1f - trail) + accent.R * trail);
                    byte arcG = (byte)Math.Round(fill.G * (1f - trail) + accent.G * trail);
                    byte arcB = (byte)Math.Round(fill.B * (1f - trail) + accent.B * trail);
                    byte arcA = (byte)Math.Round(ringAlpha * (60f + 195f * trail));
                    BlendOver(ref r, ref g, ref b, ref a, arcR, arcG, arcB, arcA);
                }
                break;
            }
        }
    }

    private static float EvaluateRoleShape(CursorRole role, StudioDesignSpec spec, float x, float y)
    {
        return role switch
        {
            CursorRole.Arrow => EvaluatePointerStyle(spec.PointerStyle, x, y, 1.0f),
            CursorRole.AppStarting => EvaluatePointerStyle(spec.PointerStyle, x, y, 0.80f),
            CursorRole.Help => Math.Min(
                EvaluatePointerStyle(spec.PointerStyle, x, y, 0.82f),
                Math.Min(SdfSegment(x, y, 21f, 17f, 23f, 21f, 1.4f), SdfCircle(x, y, 22.5f, 25f, 1.3f))),
            CursorRole.Hand => EvaluateHandStyle(spec.HandStyle, x, y),
            CursorRole.IBeam => EvaluateTextStyle(spec.TextStyle, x, y),
            CursorRole.Wait => SdfCircle(x, y, 16f, 16f, 2.1f),
            CursorRole.Crosshair => EvaluateCrosshairStyle(spec.CrosshairStyle, x, y),
            CursorRole.NWPen => Math.Min(
                SdfSegment(x, y, 6f, 25f, 23f, 8f, 2.1f),
                SdfSegment(x, y, 4f, 27f, 7f, 24f, 1.0f)),
            CursorRole.No => Math.Min(
                MathF.Abs(MathF.Sqrt((x - 16f) * (x - 16f) + (y - 16f) * (y - 16f)) - 9.2f) - 1.5f,
                SdfSegment(x, y, 9.6f, 9.6f, 22.4f, 22.4f, 1.5f)),
            CursorRole.SizeNS => SdfDoubleArrow(x, y, 16f, 5f, 16f, 27f),
            CursorRole.SizeWE => SdfDoubleArrow(x, y, 5f, 16f, 27f, 16f),
            CursorRole.SizeNWSE => SdfDoubleArrow(x, y, 6f, 6f, 26f, 26f),
            CursorRole.SizeNESW => SdfDoubleArrow(x, y, 26f, 6f, 6f, 26f),
            CursorRole.SizeAll => Math.Min(
                SdfDoubleArrow(x, y, 16f, 4f, 16f, 28f),
                SdfDoubleArrow(x, y, 4f, 16f, 28f, 16f)),
            CursorRole.UpArrow => Math.Min(
                SdfSegment(x, y, 16f, 6f, 16f, 26f, 1.7f),
                Math.Min(SdfSegment(x, y, 16f, 5f, 10f, 12f, 1.7f), SdfSegment(x, y, 16f, 5f, 22f, 12f, 1.7f))),
            CursorRole.Pin => Math.Min(
                SdfCircle(x, y, 16f, 12f, 6.0f),
                SdfSegment(x, y, 16f, 16f, 16f, 27f, 1.7f)),
            CursorRole.Person => Math.Min(
                SdfCircle(x, y, 16f, 10f, 4.3f),
                SdfBox(x, y, 16f, 22.5f, 7.0f, 4.0f, 3.4f)),
            _ => EvaluatePointerStyle(spec.PointerStyle, x, y, 1.0f)
        };
    }

    private static float EvaluateHandStyle(string style, float x, float y) => style.ToLowerInvariant() switch
    {
        "minimal" => Math.Min(
            SdfSegment(x, y, 10f, 4f, 10f, 20f, 2.0f),
            SdfBox(x, y, 14f, 19.5f, 5.2f, 4.4f, 2.5f)),
        "ring" => Math.Min(
            MathF.Abs(MathF.Sqrt((x - 10f) * (x - 10f) + (y - 5f) * (y - 5f)) - 4.2f) - 1.3f,
            SdfSegment(x, y, 10f, 9f, 16f, 23f, 1.9f)),
        "target" => Math.Min(
            SdfCircle(x, y, 10f, 5f, 3.2f),
            SdfSegment(x, y, 10f, 5f, 18f, 22f, 1.6f)),
        _ => Math.Min(
            Math.Min(SdfSegment(x, y, 10f, 4f, 10f, 19f, 2.2f), SdfBox(x, y, 14.5f, 18.5f, 6.2f, 5.2f, 2.6f)),
            SdfBox(x, y, 14.2f, 23.2f, 5.2f, 3.6f, 2.0f))
    };

    private static float EvaluateTextStyle(string style, float x, float y) => style.ToLowerInvariant() switch
    {
        "slim" => SdfSegment(x, y, 16f, 4f, 16f, 28f, 1.15f),
        "rounded" => Math.Min(
            SdfSegment(x, y, 16f, 6f, 16f, 26f, 1.25f),
            Math.Min(SdfCircle(x, y, 16f, 5.5f, 2.1f), SdfCircle(x, y, 16f, 26.5f, 2.1f))),
        "bracket" => Math.Min(
            SdfSegment(x, y, 16f, 5f, 16f, 27f, 1.0f),
            Math.Min(
                Math.Min(SdfSegment(x, y, 11f, 7f, 16f, 5f, 1.0f), SdfSegment(x, y, 21f, 7f, 16f, 5f, 1.0f)),
                Math.Min(SdfSegment(x, y, 11f, 25f, 16f, 27f, 1.0f), SdfSegment(x, y, 21f, 25f, 16f, 27f, 1.0f)))),
        _ => Math.Min(
            SdfSegment(x, y, 16f, 5f, 16f, 27f, 1.05f),
            Math.Min(SdfSegment(x, y, 11.5f, 5f, 20.5f, 5f, 1.05f), SdfSegment(x, y, 11.5f, 27f, 20.5f, 27f, 1.05f)))
    };

    private static float EvaluateCrosshairStyle(string style, float x, float y) => style.ToLowerInvariant() switch
    {
        "dot" => Math.Min(
            SdfCircle(x, y, 16f, 16f, 1.8f),
            Math.Min(
                Math.Min(SdfSegment(x, y, 16f, 4f, 16f, 11f, 1.05f), SdfSegment(x, y, 16f, 21f, 16f, 28f, 1.05f)),
                Math.Min(SdfSegment(x, y, 4f, 16f, 11f, 16f, 1.05f), SdfSegment(x, y, 21f, 16f, 28f, 16f, 1.05f)))),
        "brackets" => Math.Min(
            SdfCircle(x, y, 16f, 16f, 1.6f),
            Math.Min(
                Math.Min(SdfSegment(x, y, 7f, 7f, 11f, 7f, 1.1f), SdfSegment(x, y, 7f, 7f, 7f, 11f, 1.1f)),
                Math.Min(SdfSegment(x, y, 25f, 25f, 21f, 25f, 1.1f), SdfSegment(x, y, 25f, 25f, 25f, 21f, 1.1f)))),
        "plus" => Math.Min(
            SdfSegment(x, y, 16f, 5f, 16f, 27f, 1.15f),
            SdfSegment(x, y, 5f, 16f, 27f, 16f, 1.15f)),
        _ => Math.Min(
            Math.Min(SdfSegment(x, y, 16f, 4f, 16f, 12f, 1.1f), SdfSegment(x, y, 16f, 20f, 16f, 28f, 1.1f)),
            Math.Min(SdfSegment(x, y, 4f, 16f, 12f, 16f, 1.1f), SdfSegment(x, y, 20f, 16f, 28f, 16f, 1.1f)))
    };

    private static float EvaluatePointerStyle(string style, float x, float y, float scale)
    {
        switch (style.ToLowerInvariant())
        {
            case "rounded":
            {
                Span<(float X, float Y)> poly =
                [
                    (4f, 4f),
                    (4f, 4f + 19.5f * scale),
                    (4f + 5.2f * scale, 4f + 15.2f * scale),
                    (4f + 8.6f * scale, 4f + 22.5f * scale),
                    (4f + 11.4f * scale, 4f + 21.2f * scale),
                    (4f + 8.0f * scale, 4f + 14.0f * scale),
                    (4f + 14.4f * scale, 4f + 13.8f * scale)
                ];
                return SdfPolygon(x, y, poly) - 1.15f; // Soft rounded corners!
            }
            case "dart":
            {
                // Sleek stealth dart / chevron without tail stem
                Span<(float X, float Y)> poly =
                [
                    (3f, 3f),
                    (3f + 7.2f * scale, 3f + 22.5f * scale),
                    (3f + 11.2f * scale, 3f + 14.2f * scale),
                    (3f + 20.5f * scale, 3f + 11.2f * scale)
                ];
                return SdfPolygon(x, y, poly);
            }
            case "minimal":
            {
                // Thin architectural minimal pointer
                Span<(float X, float Y)> poly =
                [
                    (3f, 3f),
                    (3f, 3f + 18.5f * scale),
                    (3f + 5.2f * scale, 3f + 13.8f * scale),
                    (3f + 13.5f * scale, 3f + 13.8f * scale)
                ];
                return SdfPolygon(x, y, poly);
            }
            case "crosshair":
            {
                return Math.Min(
                    Math.Min(SdfSegment(x, y, 16f, 4f, 16f, 12.5f, 1.2f), SdfSegment(x, y, 16f, 19.5f, 16f, 28f, 1.2f)),
                    Math.Min(SdfSegment(x, y, 4f, 16f, 12.5f, 16f, 1.2f), SdfSegment(x, y, 19.5f, 16f, 28f, 16f, 1.2f)));
            }
            default: // "sharp" or "pixel"
            {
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
        }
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

    private static float SdfDoubleArrow(float x, float y, float x1, float y1, float x2, float y2)
    {
        float shaft = SdfSegment(x, y, x1, y1, x2, y2, 1.25f);
        float dx = x2 - x1;
        float dy = y2 - y1;
        float len = MathF.Sqrt(dx * dx + dy * dy);
        float ux = dx / len;
        float uy = dy / len;
        float px = -uy;
        float py = ux;

        float h = 4.6f;
        float head1A = SdfSegment(x, y, x1, y1, x1 + ux * h + px * h * 0.78f, y1 + uy * h + py * h * 0.78f, 1.25f);
        float head1B = SdfSegment(x, y, x1, y1, x1 + ux * h - px * h * 0.78f, y1 + uy * h - py * h * 0.78f, 1.25f);
        float head2A = SdfSegment(x, y, x2, y2, x2 - ux * h + px * h * 0.78f, y2 - uy * h + py * h * 0.78f, 1.25f);
        float head2B = SdfSegment(x, y, x2, y2, x2 - ux * h - px * h * 0.78f, y2 - uy * h - py * h * 0.78f, 1.25f);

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
