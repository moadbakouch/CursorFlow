using System.Text.RegularExpressions;
using CursorChanger.Core.Models;

namespace CursorChanger.Core.Parsing;

/// <summary>
/// Intelligently maps unindexed .cur and .ani files in a folder to all 17 Windows cursor roles
/// using exact stem matching, token matching, and substring heuristics.
/// </summary>
public static partial class FuzzyRoleMapper
{
    private sealed record AliasRule(CursorRole Role, string Pattern, int ExactScore, int TokenScore, int SubstringScore);

    private static readonly IReadOnlyList<AliasRule> Rules =
    [
        // Normal Select (Arrow)
        new(CursorRole.Arrow, "normal", 100, 85, 65),
        new(CursorRole.Arrow, "arrow", 100, 80, 60),
        new(CursorRole.Arrow, "pointer", 95, 78, 55),
        new(CursorRole.Arrow, "default", 95, 80, 60),
        new(CursorRole.Arrow, "left_ptr", 100, 90, 75),

        // Link Select / Hover (Hand)
        new(CursorRole.Hand, "link", 100, 90, 75),
        new(CursorRole.Hand, "hover", 100, 90, 75),
        new(CursorRole.Hand, "hand", 96, 86, 68),
        new(CursorRole.Hand, "hand2", 98, 88, 70),
        new(CursorRole.Hand, "pointing_hand", 100, 92, 80),
        new(CursorRole.Hand, "url", 92, 82, 0),

        // Text Select (IBeam)
        new(CursorRole.IBeam, "ibeam", 100, 92, 80),
        new(CursorRole.IBeam, "text", 100, 90, 75),
        new(CursorRole.IBeam, "beam", 95, 86, 70),
        new(CursorRole.IBeam, "xterm", 100, 90, 75),
        new(CursorRole.IBeam, "edit", 88, 78, 0),

        // Busy (Wait)
        new(CursorRole.Wait, "busy", 100, 90, 75),
        new(CursorRole.Wait, "wait", 100, 90, 75),
        new(CursorRole.Wait, "loading", 94, 84, 70),
        new(CursorRole.Wait, "spinner", 92, 82, 68),
        new(CursorRole.Wait, "watch", 92, 82, 65),

        // Working in Background (AppStarting)
        new(CursorRole.AppStarting, "appstarting", 100, 95, 85),
        new(CursorRole.AppStarting, "working", 100, 90, 78),
        new(CursorRole.AppStarting, "work", 96, 86, 70),
        new(CursorRole.AppStarting, "background", 94, 85, 72),
        new(CursorRole.AppStarting, "progress", 96, 88, 74),
        new(CursorRole.AppStarting, "left_ptr_watch", 100, 95, 85),

        // Help Select
        new(CursorRole.Help, "helpsel", 100, 94, 82),
        new(CursorRole.Help, "help", 100, 90, 75),
        new(CursorRole.Help, "question", 95, 86, 72),
        new(CursorRole.Help, "whats_this", 100, 92, 80),

        // Precision Select (Crosshair)
        new(CursorRole.Crosshair, "crosshair", 100, 94, 82),
        new(CursorRole.Crosshair, "precision", 100, 92, 80),
        new(CursorRole.Crosshair, "cross", 96, 88, 72),
        new(CursorRole.Crosshair, "tcross", 96, 88, 74),

        // Handwriting (NWPen)
        new(CursorRole.NWPen, "handwriting", 100, 95, 85),
        new(CursorRole.NWPen, "nwpen", 100, 95, 85),
        new(CursorRole.NWPen, "pencil", 96, 88, 75),
        new(CursorRole.NWPen, "pen", 96, 88, 0),

        // Unavailable (No)
        new(CursorRole.No, "unavailable", 100, 95, 82),
        new(CursorRole.No, "unavailiable", 100, 95, 82),
        new(CursorRole.No, "unavail", 100, 94, 82),
        new(CursorRole.No, "forbidden", 98, 90, 78),
        new(CursorRole.No, "not_allowed", 100, 95, 85),
        new(CursorRole.No, "nodrop", 96, 88, 76),
        new(CursorRole.No, "crossed_circle", 98, 90, 80),
        new(CursorRole.No, "no", 98, 86, 0),

        // Vertical Resize (SizeNS)
        new(CursorRole.SizeNS, "sizens", 100, 95, 85),
        new(CursorRole.SizeNS, "vertical", 98, 90, 78),
        new(CursorRole.SizeNS, "vert", 98, 90, 76),
        new(CursorRole.SizeNS, "vresize", 98, 90, 80),
        new(CursorRole.SizeNS, "sb_v_double_arrow", 100, 95, 85),
        new(CursorRole.SizeNS, "ns", 98, 88, 0),
        new(CursorRole.SizeNS, "n_s", 98, 90, 78),

        // Horizontal Resize (SizeWE)
        new(CursorRole.SizeWE, "sizewe", 100, 95, 85),
        new(CursorRole.SizeWE, "horizontal", 98, 90, 78),
        new(CursorRole.SizeWE, "horz", 98, 90, 76),
        new(CursorRole.SizeWE, "horiz", 98, 90, 76),
        new(CursorRole.SizeWE, "hresize", 98, 90, 80),
        new(CursorRole.SizeWE, "sb_h_double_arrow", 100, 95, 85),
        new(CursorRole.SizeWE, "ew", 98, 88, 0),
        new(CursorRole.SizeWE, "we", 98, 88, 0),

        // Diagonal Resize 1 (SizeNWSE)
        new(CursorRole.SizeNWSE, "sizenwse", 100, 95, 88),
        new(CursorRole.SizeNWSE, "nwse", 100, 94, 84),
        new(CursorRole.SizeNWSE, "dgn1", 100, 94, 84),
        new(CursorRole.SizeNWSE, "diag1", 100, 94, 84),
        new(CursorRole.SizeNWSE, "diagonal1", 100, 94, 84),
        new(CursorRole.SizeNWSE, "fd_double_arrow", 100, 95, 85),

        // Diagonal Resize 2 (SizeNESW)
        new(CursorRole.SizeNESW, "sizenesw", 100, 95, 88),
        new(CursorRole.SizeNESW, "nesw", 100, 94, 84),
        new(CursorRole.SizeNESW, "dgn2", 100, 94, 84),
        new(CursorRole.SizeNESW, "diag2", 100, 94, 84),
        new(CursorRole.SizeNESW, "diagonal2", 100, 94, 84),
        new(CursorRole.SizeNESW, "bd_double_arrow", 100, 95, 85),

        // Move (SizeAll)
        new(CursorRole.SizeAll, "sizeall", 100, 95, 85),
        new(CursorRole.SizeAll, "move", 100, 92, 78),
        new(CursorRole.SizeAll, "fleur", 100, 92, 80),
        new(CursorRole.SizeAll, "all_scroll", 100, 92, 80),

        // Alternate Select (UpArrow)
        new(CursorRole.UpArrow, "uparrow", 100, 95, 85),
        new(CursorRole.UpArrow, "alternate", 100, 92, 80),
        new(CursorRole.UpArrow, "center_ptr", 100, 92, 80),
        new(CursorRole.UpArrow, "alt", 96, 86, 0),
        new(CursorRole.UpArrow, "up", 96, 86, 0),

        // Location Select (Pin)
        new(CursorRole.Pin, "location", 100, 92, 80),
        new(CursorRole.Pin, "pin", 100, 92, 0),

        // Person Select
        new(CursorRole.Person, "person", 100, 92, 80),
        new(CursorRole.Person, "user", 94, 84, 0)
    ];

    [GeneratedRegex(@"[^a-z0-9]+")]
    private static partial Regex NonAlphaNumRegex();

    public static Dictionary<CursorRole, string> MapDirectoryFiles(
        string packDirectory,
        IReadOnlyDictionary<CursorRole, string>? existingMappings = null)
    {
        var result = existingMappings is not null
            ? new Dictionary<CursorRole, string>(existingMappings)
            : new Dictionary<CursorRole, string>();

        if (!Directory.Exists(packDirectory))
            return result;

        var cursorFiles = Directory.EnumerateFiles(packDirectory, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".cur", StringComparison.OrdinalIgnoreCase) ||
                        f.EndsWith(".ani", StringComparison.OrdinalIgnoreCase))
            .Select(f => Path.GetRelativePath(packDirectory, f))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var usedFiles = new HashSet<string>(result.Values, StringComparer.OrdinalIgnoreCase);

        // Score all (unmappedRole, unusedFile) pairs and assign greedily from highest confidence down
        var candidates = new List<(CursorRole Role, string RelFile, int Score)>();

        foreach (var meta in CursorRoleCatalog.All)
        {
            if (result.ContainsKey(meta.Role))
                continue;

            foreach (var relFile in cursorFiles)
            {
                var score = ScoreFileForRole(relFile, meta.Role);
                if (score > 0)
                    candidates.Add((meta.Role, relFile, score));
            }
        }

        foreach (var candidate in candidates.OrderByDescending(c => c.Score))
        {
            if (result.ContainsKey(candidate.Role) || usedFiles.Contains(candidate.RelFile))
                continue;

            result[candidate.Role] = candidate.RelFile;
            usedFiles.Add(candidate.RelFile);
        }

        // Fallback for anime/character packs with non-standard filenames (e.g. "himari.ani", "gojo.ani"):
        // Ensure Arrow (Normal Select) and key roles always get assigned so the pack actually works on 1-click apply!
        var remainingUnused = cursorFiles
            .Where(f => !usedFiles.Contains(f))
            .OrderByDescending(f => f.EndsWith(".ani", StringComparison.OrdinalIgnoreCase))
            .ThenBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (remainingUnused.Count > 0)
        {
            CursorRole[] fallbackPriority =
            [
                CursorRole.Arrow,
                CursorRole.Hand,
                CursorRole.Wait,
                CursorRole.AppStarting,
                CursorRole.IBeam,
                CursorRole.Help,
                CursorRole.Crosshair,
                CursorRole.SizeAll,
                CursorRole.No
            ];

            int idx = 0;
            foreach (var fallbackRole in fallbackPriority)
            {
                if (idx >= remainingUnused.Count)
                    break;
                if (result.ContainsKey(fallbackRole))
                    continue;

                // Only fill Arrow unconditionally; fill extra roles if pack had very few/zero standard role names
                if (fallbackRole == CursorRole.Arrow || result.Count < 5)
                {
                    result[fallbackRole] = remainingUnused[idx];
                    usedFiles.Add(remainingUnused[idx]);
                    idx++;
                }
            }
        }

        return result;
    }

    public static int ScoreFileForRole(string relativeFilePath, CursorRole role)
    {
        var fileName = Path.GetFileName(relativeFilePath);
        var ext = Path.GetExtension(fileName);
        var stem = Path.GetFileNameWithoutExtension(fileName).ToLowerInvariant();
        var tokens = NonAlphaNumRegex().Split(stem).Where(t => t.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var normalizedFull = string.Join("_", tokens);

        int best = 0;
        foreach (var rule in Rules)
        {
            if (rule.Role != role)
                continue;

            // Prevent matching "handwriting" to Hand (Hover)
            if (role == CursorRole.Hand && stem.Contains("handwriting", StringComparison.Ordinal))
                continue;
            // Prevent matching "uparrow" to Arrow
            if (role == CursorRole.Arrow && (stem.Contains("uparrow", StringComparison.Ordinal) || tokens.Contains("up") || tokens.Contains("alt") || tokens.Contains("alternate")))
                continue;

            if (stem == rule.Pattern || normalizedFull == rule.Pattern)
            {
                best = Math.Max(best, rule.ExactScore);
            }
            else if (tokens.Contains(rule.Pattern))
            {
                best = Math.Max(best, rule.TokenScore);
            }
            else if (rule.SubstringScore > 0 && stem.Contains(rule.Pattern, StringComparison.Ordinal))
            {
                best = Math.Max(best, rule.SubstringScore);
            }
        }

        // Slight bonus for .ani on animated roles (Wait / AppStarting)
        if (best > 0 && ext.Equals(".ani", StringComparison.OrdinalIgnoreCase) &&
            (role == CursorRole.Wait || role == CursorRole.AppStarting))
        {
            best += 4;
        }

        return best;
    }
}
