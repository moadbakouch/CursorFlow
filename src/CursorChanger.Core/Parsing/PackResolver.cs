using CursorChanger.Core.Models;

namespace CursorChanger.Core.Parsing;

public static class PackResolver
{
    public static CursorPack ResolveFromDirectory(
        string packDirectory,
        string? explicitId = null,
        string? explicitName = null,
        string? author = null,
        string? description = null,
        string? sourceName = null,
        string? sourceUrl = null,
        string? license = null,
        IEnumerable<string>? tags = null)
    {
        string? infSchemeName = null;
        var mappedRoles = new Dictionary<CursorRole, string>();

        // 1. Check for .inf installer file(s) first for exact positional / semantic mapping
        var infFiles = Directory.Exists(packDirectory)
            ? Directory.EnumerateFiles(packDirectory, "*.inf", SearchOption.AllDirectories)
                .OrderBy(f => f.Contains("install", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                .ToList()
            : [];

        foreach (var infFile in infFiles)
        {
            try
            {
                var parsed = InfSchemeParser.ParseFile(infFile, packDirectory);
                if (!string.IsNullOrWhiteSpace(parsed.SchemeName) && string.IsNullOrWhiteSpace(infSchemeName))
                    infSchemeName = parsed.SchemeName;

                foreach (var (role, relFile) in parsed.RoleFiles)
                {
                    mappedRoles.TryAdd(role, relFile);
                }

                if (mappedRoles.Count >= 10)
                    break;
            }
            catch
            {
                // Fall back to fuzzy filename mapper if an .inf is malformed
            }
        }

        // 1b. Check for .crs Windows Cursor Scheme files (used by RealWorld Cursor Library packs)
        if (mappedRoles.Count < 15 && Directory.Exists(packDirectory))
        {
            foreach (var crsFile in Directory.EnumerateFiles(packDirectory, "*.crs", SearchOption.AllDirectories))
            {
                try
                {
                    var crsRoles = CrsSchemeParser.ParseFile(crsFile, packDirectory);
                    foreach (var (role, relFile) in crsRoles)
                        mappedRoles.TryAdd(role, relFile);
                }
                catch
                {
                    // Fall through to fuzzy matcher
                }
            }
        }

        // 2. Fill any remaining unmapped roles using FuzzyRoleMapper
        mappedRoles = FuzzyRoleMapper.MapDirectoryFiles(packDirectory, mappedRoles);

        var finalName = !string.IsNullOrWhiteSpace(explicitName)
            ? explicitName.Trim()
            : !string.IsNullOrWhiteSpace(infSchemeName)
                ? infSchemeName.Trim()
                : PrettifyFolderName(Path.GetFileName(packDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)));

        bool hasAni = mappedRoles.Values.Any(v => v.EndsWith(".ani", StringComparison.OrdinalIgnoreCase));
        var tagList = tags?.Distinct(StringComparer.OrdinalIgnoreCase).ToList() ?? [];
        if (hasAni && !tagList.Contains("Animated", StringComparer.OrdinalIgnoreCase))
            tagList.Add("Animated");
        if (mappedRoles.Count >= 15 && !tagList.Contains("Full Suite", StringComparer.OrdinalIgnoreCase))
            tagList.Add("Full Suite");

        return new CursorPack
        {
            Id = explicitId ?? GeneratePackId(finalName),
            Name = finalName,
            Author = string.IsNullOrWhiteSpace(author) ? "Community" : author,
            Description = description ?? $"Includes {mappedRoles.Count} mapped cursor variations{(hasAni ? " with animated states" : "")}.",
            SourceName = sourceName ?? "Imported",
            SourceUrl = sourceUrl,
            License = license,
            Tags = tagList,
            HasAnimatedCursors = hasAni,
            DirectoryPath = Path.GetFullPath(packDirectory),
            RoleFiles = mappedRoles,
            InstalledAt = DateTimeOffset.UtcNow
        };
    }

    public static string GeneratePackId(string name)
    {
        var slugChars = name.ToLowerInvariant()
            .Select(ch => char.IsLetterOrDigit(ch) ? ch : '-')
            .ToArray();
        var slug = string.Join("-", new string(slugChars).Split('-', StringSplitOptions.RemoveEmptyEntries));
        if (string.IsNullOrWhiteSpace(slug))
            slug = "cursor-pack";
        return $"{slug}-{Guid.NewGuid().ToString("N")[..6]}";
    }

    private static string PrettifyFolderName(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return "Custom Cursor Pack";
        return raw.Replace('_', ' ').Replace('-', ' ').Trim();
    }
}
