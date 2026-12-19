using CursorChanger.Core.Models;

namespace CursorChanger.Core.Parsing;

/// <summary>
/// Parses Windows Cursor Scheme (.crs) files commonly bundled in RealWorld Cursor Library (rw-designer.com) packs.
/// Format:
///   [Arrow]
///   Path=my_cursor.ani
/// </summary>
public static class CrsSchemeParser
{
    public static Dictionary<CursorRole, string> ParseFile(string crsPath, string packDirectory)
    {
        var content = File.ReadAllText(crsPath);
        return ParseContent(content, packDirectory);
    }

    public static Dictionary<CursorRole, string> ParseContent(string content, string packDirectory)
    {
        var existing = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(packDirectory))
        {
            foreach (var f in Directory.EnumerateFiles(packDirectory, "*.*", SearchOption.AllDirectories))
            {
                if (!f.EndsWith(".cur", StringComparison.OrdinalIgnoreCase) &&
                    !f.EndsWith(".ani", StringComparison.OrdinalIgnoreCase))
                    continue;
                var rel = Path.GetRelativePath(packDirectory, f);
                existing.TryAdd(Path.GetFileName(f), rel);
                existing.TryAdd(rel, rel);
            }
        }

        var result = new Dictionary<CursorRole, string>();
        CursorRole? currentRole = null;

        using var reader = new StringReader(content);
        string? raw;
        while ((raw = reader.ReadLine()) is not null)
        {
            var line = raw.Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith(';'))
                continue;

            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                var sec = line[1..^1].Trim();
                currentRole = CursorRoleCatalog.TryFromRegistryName(sec, out var role) ? role : null;
                continue;
            }

            if (currentRole is { } targetRole && line.StartsWith("Path=", StringComparison.OrdinalIgnoreCase))
            {
                var val = line[5..].Trim().Trim('"');
                var fileName = Path.GetFileName(val);
                if (existing.TryGetValue(val, out var rel) || existing.TryGetValue(fileName, out rel))
                {
                    result[targetRole] = rel;
                }
            }
        }

        return result;
    }
}
