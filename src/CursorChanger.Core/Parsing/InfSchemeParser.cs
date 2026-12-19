using System.Text;
using System.Text.RegularExpressions;
using CursorChanger.Core.Models;

namespace CursorChanger.Core.Parsing;

public sealed record InfParseResult(
    string? SchemeName,
    Dictionary<CursorRole, string> RoleFiles
);

/// <summary>
/// Parses Windows cursor installer .inf files safely without executing any commands or registry scripts.
/// Supports [Scheme.Reg] 15-role positional scheme lines, [Scheme.Cur] file lists, and [Strings] variable mappings.
/// </summary>
public static partial class InfSchemeParser
{
    private static readonly Dictionary<string, CursorRole> StringKeyToRole = new(StringComparer.OrdinalIgnoreCase)
    {
        ["pointer"] = CursorRole.Arrow,
        ["arrow"] = CursorRole.Arrow,
        ["normal"] = CursorRole.Arrow,
        ["help"] = CursorRole.Help,
        ["work"] = CursorRole.AppStarting,
        ["working"] = CursorRole.AppStarting,
        ["appstarting"] = CursorRole.AppStarting,
        ["busy"] = CursorRole.Wait,
        ["wait"] = CursorRole.Wait,
        ["cross"] = CursorRole.Crosshair,
        ["crosshair"] = CursorRole.Crosshair,
        ["precision"] = CursorRole.Crosshair,
        ["text"] = CursorRole.IBeam,
        ["ibeam"] = CursorRole.IBeam,
        ["beam"] = CursorRole.IBeam,
        // Note: In standard Windows cursor INF templates, %hand% is NWPen (Handwriting) while %link% is Hand (Link Select)!
        ["nwpen"] = CursorRole.NWPen,
        ["handwriting"] = CursorRole.NWPen,
        ["pen"] = CursorRole.NWPen,
        ["unavailiable"] = CursorRole.No, // Classic typo present in 80%+ of Windows cursor .inf templates!
        ["unavailable"] = CursorRole.No,
        ["no"] = CursorRole.No,
        ["vert"] = CursorRole.SizeNS,
        ["sizens"] = CursorRole.SizeNS,
        ["ns"] = CursorRole.SizeNS,
        ["horz"] = CursorRole.SizeWE,
        ["sizewe"] = CursorRole.SizeWE,
        ["we"] = CursorRole.SizeWE,
        ["ew"] = CursorRole.SizeWE,
        ["dgn1"] = CursorRole.SizeNWSE,
        ["sizenwse"] = CursorRole.SizeNWSE,
        ["nwse"] = CursorRole.SizeNWSE,
        ["dgn2"] = CursorRole.SizeNESW,
        ["sizenesw"] = CursorRole.SizeNESW,
        ["nesw"] = CursorRole.SizeNESW,
        ["move"] = CursorRole.SizeAll,
        ["sizeall"] = CursorRole.SizeAll,
        ["alternate"] = CursorRole.UpArrow,
        ["alt"] = CursorRole.UpArrow,
        ["uparrow"] = CursorRole.UpArrow,
        ["up"] = CursorRole.UpArrow,
        ["link"] = CursorRole.Hand,
        ["pin"] = CursorRole.Pin,
        ["location"] = CursorRole.Pin,
        ["person"] = CursorRole.Person
    };

    [GeneratedRegex(@"%([^%]+)%")]
    private static partial Regex PercentVarRegex();

    public static InfParseResult ParseFile(string infFilePath, string packDirectory)
    {
        var content = ReadInfTextWithAutoEncoding(infFilePath);
        return ParseContent(content, packDirectory);
    }

    public static InfParseResult ParseContent(string infContent, string packDirectory)
    {
        var sections = ParseSections(infContent);
        var strings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (sections.TryGetValue("Strings", out var stringLines))
        {
            foreach (var line in stringLines)
            {
                var eqIdx = line.IndexOf('=');
                if (eqIdx <= 0)
                    continue;

                var key = line[..eqIdx].Trim();
                var val = Unquote(line[(eqIdx + 1)..].Trim());
                strings[key] = val;
            }
        }

        string? schemeName = null;
        if (strings.TryGetValue("SCHEME_NAME", out var sn) && !string.IsNullOrWhiteSpace(sn))
            schemeName = sn;
        else if (strings.TryGetValue("SchemeName", out var sn2) && !string.IsNullOrWhiteSpace(sn2))
            schemeName = sn2;

        var existingFiles = BuildExistingFileLookup(packDirectory);
        var mapped = new Dictionary<CursorRole, string>();

        // Strategy 1: Parse [Scheme.Reg] (or any AddReg section writing Control Panel\Cursors\Schemes)
        foreach (var (secName, lines) in sections)
        {
            if (secName.Equals("Strings", StringComparison.OrdinalIgnoreCase))
                continue;

            foreach (var line in lines)
            {
                if (!line.Contains(@"Control Panel\Cursors\Schemes", StringComparison.OrdinalIgnoreCase))
                    continue;

                // Format: HKCU,"Control Panel\Cursors\Schemes","%SCHEME_NAME%",0x00020000,"%10%\%CUR_DIR%\%pointer%,..."
                var fields = SplitCsvRespectingQuotes(line);
                if (fields.Count >= 5)
                {
                    var rawSchemeTitle = ExpandVariables(Unquote(fields[2]), strings);
                    if (string.IsNullOrWhiteSpace(schemeName) && !string.IsNullOrWhiteSpace(rawSchemeTitle))
                        schemeName = rawSchemeTitle;

                    var schemePayload = Unquote(string.Join(",", fields.Skip(4)));
                    var expandedPayload = ExpandVariables(schemePayload, strings);
                    var roleEntries = expandedPayload.Split(',');

                    for (int i = 0; i < Math.Min(roleEntries.Length, CursorRoleCatalog.StandardSchemeOrder.Count); i++)
                    {
                        var candidateName = ExtractFileNameFromInfPath(roleEntries[i]);
                        var matchedRel = ResolveInDirectory(candidateName, existingFiles);
                        if (matchedRel is not null)
                        {
                            mapped[CursorRoleCatalog.StandardSchemeOrder[i]] = matchedRel;
                        }
                    }
                }
            }
        }

        // Strategy 2: Semantic keys in [Strings] (fills in Pin/Person or all roles if [Scheme.Reg] wasn't used)
        bool hasExplicitLinkKey = strings.ContainsKey("link");
        foreach (var (key, rawVal) in strings)
        {
            var expanded = ExpandVariables(rawVal, strings);
            var candidateName = ExtractFileNameFromInfPath(expanded);
            if (!IsCursorFileName(candidateName))
                continue;

            CursorRole? targetRole = null;
            if (StringKeyToRole.TryGetValue(key, out var r))
            {
                targetRole = r;
            }
            else if (key.Equals("hand", StringComparison.OrdinalIgnoreCase))
            {
                // If 'link' exists, 'hand' in INF template means Handwriting (NWPen); otherwise it means Hand (Hover)
                targetRole = hasExplicitLinkKey ? CursorRole.NWPen : CursorRole.Hand;
            }

            if (targetRole is { } role && !mapped.ContainsKey(role))
            {
                var matchedRel = ResolveInDirectory(candidateName, existingFiles);
                if (matchedRel is not null)
                    mapped[role] = matchedRel;
            }
        }

        // Strategy 3: Positional [Scheme.Cur] list if still unmapped
        if (mapped.Count == 0 && sections.TryGetValue("Scheme.Cur", out var curLines))
        {
            for (int i = 0; i < Math.Min(curLines.Count, CursorRoleCatalog.StandardSchemeOrder.Count); i++)
            {
                var expanded = ExpandVariables(Unquote(curLines[i]), strings);
                var candidateName = ExtractFileNameFromInfPath(expanded);
                var matchedRel = ResolveInDirectory(candidateName, existingFiles);
                if (matchedRel is not null)
                    mapped[CursorRoleCatalog.StandardSchemeOrder[i]] = matchedRel;
            }
        }

        return new InfParseResult(schemeName, mapped);
    }

    private static string ReadInfTextWithAutoEncoding(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length >= 2)
        {
            if (bytes[0] == 0xFF && bytes[1] == 0xFE)
                return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
            if (bytes[0] == 0xFE && bytes[1] == 0xFF)
                return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        }
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);

        // Detect UTF-16 LE without BOM (common in older Windows INF files)
        int zeroCount = 0;
        int sampleLen = Math.Min(bytes.Length, 200);
        for (int i = 1; i < sampleLen; i += 2)
        {
            if (bytes[i] == 0)
                zeroCount++;
        }
        if (sampleLen >= 20 && zeroCount > sampleLen / 4)
            return Encoding.Unicode.GetString(bytes);

        return Encoding.UTF8.GetString(bytes);
    }

    private static Dictionary<string, List<string>> ParseSections(string content)
    {
        var result = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        string currentSection = "";

        using var reader = new StringReader(content);
        string? rawLine;
        while ((rawLine = reader.ReadLine()) is not null)
        {
            var line = StripInfComment(rawLine).Trim();
            if (string.IsNullOrEmpty(line))
                continue;

            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                currentSection = line[1..^1].Trim();
                if (!result.ContainsKey(currentSection))
                    result[currentSection] = [];
                continue;
            }

            if (!result.TryGetValue(currentSection, out var list))
            {
                list = [];
                result[currentSection] = list;
            }
            list.Add(line);
        }

        return result;
    }

    private static string StripInfComment(string line)
    {
        bool inQuotes = false;
        for (int i = 0; i < line.Length; i++)
        {
            if (line[i] == '"')
                inQuotes = !inQuotes;
            else if (line[i] == ';' && !inQuotes)
                return line[..i];
        }
        return line;
    }

    private static List<string> SplitCsvRespectingQuotes(string line)
    {
        var parts = new List<string>();
        var sb = new StringBuilder();
        bool inQuotes = false;

        foreach (var ch in line)
        {
            if (ch == '"')
            {
                inQuotes = !inQuotes;
                sb.Append(ch);
            }
            else if (ch == ',' && !inQuotes)
            {
                parts.Add(sb.ToString().Trim());
                sb.Clear();
            }
            else
            {
                sb.Append(ch);
            }
        }
        parts.Add(sb.ToString().Trim());
        return parts;
    }

    private static string ExpandVariables(string input, Dictionary<string, string> strings)
    {
        string current = input;
        for (int pass = 0; pass < 3; pass++)
        {
            var next = PercentVarRegex().Replace(current, m =>
            {
                var key = m.Groups[1].Value;
                return strings.TryGetValue(key, out var val) ? val : m.Value;
            });
            if (next == current)
                break;
            current = next;
        }
        return current;
    }

    private static string ExtractFileNameFromInfPath(string rawPath)
    {
        var cleaned = Unquote(rawPath.Trim());
        if (string.IsNullOrWhiteSpace(cleaned))
            return string.Empty;

        var lastSlash = Math.Max(cleaned.LastIndexOf('\\'), cleaned.LastIndexOf('/'));
        return lastSlash >= 0 ? cleaned[(lastSlash + 1)..].Trim() : cleaned;
    }

    private static string Unquote(string value)
    {
        if (value.Length >= 2 && value.StartsWith('"') && value.EndsWith('"'))
            return value[1..^1].Trim();
        return value;
    }

    private static bool IsCursorFileName(string name) =>
        name.EndsWith(".cur", StringComparison.OrdinalIgnoreCase) ||
        name.EndsWith(".ani", StringComparison.OrdinalIgnoreCase);

    private static Dictionary<string, string> BuildExistingFileLookup(string packDirectory)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(packDirectory))
            return map;

        foreach (var fullPath in Directory.EnumerateFiles(packDirectory, "*.*", SearchOption.AllDirectories))
        {
            if (!IsCursorFileName(fullPath))
                continue;

            var rel = Path.GetRelativePath(packDirectory, fullPath);
            var fileName = Path.GetFileName(fullPath);
            map.TryAdd(fileName, rel);
            map.TryAdd(rel, rel);
        }

        return map;
    }

    private static string? ResolveInDirectory(string candidateName, Dictionary<string, string> existingLookup)
    {
        if (string.IsNullOrWhiteSpace(candidateName))
            return null;

        if (existingLookup.TryGetValue(candidateName, out var rel))
            return rel;

        // Sometimes INF specifies .cur while actual file is .ani (or vice versa)
        var stem = Path.GetFileNameWithoutExtension(candidateName);
        if (existingLookup.TryGetValue(stem + ".ani", out var aniRel))
            return aniRel;
        if (existingLookup.TryGetValue(stem + ".cur", out var curRel))
            return curRel;

        return null;
    }
}
