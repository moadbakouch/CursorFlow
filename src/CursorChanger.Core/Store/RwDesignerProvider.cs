using System.Net;
using System.Text.RegularExpressions;
using CursorChanger.Core.Models;

namespace CursorChanger.Core.Store;

/// <summary>
/// Live adapter for the RealWorld Graphics Open Cursor Library (rw-designer.com).
/// Parses real itemteaser cards (multi-cursor teaser PNG, author, snippet, downloads)
/// and uses direct /cursor-downloadset/<slug>.zip archives.
/// </summary>
public sealed partial class RwDesignerProvider : IStoreProvider
{
    private const string BaseUrl = "https://www.rw-designer.com";
    private readonly HttpClient _http;

    public string ProviderId => "rw-designer";
    public string DisplayName => "RealWorld Cursor Library";

    public RwDesignerProvider(HttpClient http)
    {
        _http = http;
    }

    [GeneratedRegex(@"<div\s+class=[""']itemteaser[""'][^>]*>(.*?)</div>\s*</div>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex TeaserBlockRegex();

    [GeneratedRegex(@"href=[""'](?:/|https?://(?:www\.)?rw-designer\.com/)?cursor-set/([a-zA-Z0-9_\-]+)[""']", RegexOptions.IgnoreCase)]
    private static partial Regex SetSlugRegex();

    [GeneratedRegex(@"<img\s+[^>]*src=[""']([^""']+)[""']", RegexOptions.IgnoreCase)]
    private static partial Regex ImgSrcRegex();

    [GeneratedRegex(@"<span\s+class=[""']setname[""'][^>]*>(.*?)</span>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex SetNameRegex();

    [GeneratedRegex(@"<span\s+class=[""']author[""'][^>]*>(.*?)</span>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex AuthorRegex();

    [GeneratedRegex(@"<span\s+class=[""']snippet[""'][^>]*>(.*?)</span>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex SnippetRegex();

    [GeneratedRegex(@"<span\s+class=[""']downloads[""'][^>]*>([\d,\.]+)</span>", RegexOptions.IgnoreCase)]
    private static partial Regex DownloadsRegex();

    [GeneratedRegex(@"<a\s+[^>]*href=[""'](?:/|https?://(?:www\.)?rw-designer\.com/)?cursor-set/([a-zA-Z0-9_\-]+)[""'][^>]*>(.*?)</a>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex FallbackAnchorRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex HtmlTagRegex();

    [GeneratedRegex(@"href=[""']([^""']*cursor-downloadset[^""']*)[""']", RegexOptions.IgnoreCase)]
    private static partial Regex DownloadSetHrefRegex();

    public async Task<IReadOnlyList<StoreListing>> SearchAsync(
        StoreSearchQuery query,
        CancellationToken cancellationToken = default)
    {
        var rawSearch = query.SearchText?.Trim() ?? "";
        var cat = query.Category?.Trim() ?? "";
        bool hasCategory = !string.IsNullOrWhiteSpace(cat) && !cat.Equals("All", StringComparison.OrdinalIgnoreCase);

        string searchTerm;
        if (!string.IsNullOrWhiteSpace(rawSearch) && hasCategory)
        {
            searchTerm = rawSearch.Contains(cat, StringComparison.OrdinalIgnoreCase)
                ? rawSearch
                : $"{rawSearch} {cat}";
        }
        else if (!string.IsNullOrWhiteSpace(rawSearch))
        {
            searchTerm = rawSearch;
        }
        else if (hasCategory)
        {
            searchTerm = cat;
        }
        else
        {
            searchTerm = "";
        }

        string url;
        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            // RW-Designer search returns all top matches on page 1
            if (query.Page > 1)
                return [];
            var encoded = Uri.EscapeDataString(searchTerm);
            url = $"{BaseUrl}/cursor-library?search={encoded}";
        }
        else
        {
            int offset = Math.Max(0, (query.Page - 1) * 20);
            url = $"{BaseUrl}/cursor-library/set-{offset}";
        }

        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) CursorFlow/1.0");

        using var resp = await _http.SendAsync(req, cancellationToken);
        resp.EnsureSuccessStatusCode();

        var html = await resp.Content.ReadAsStringAsync(cancellationToken);
        return ParseListingsFromHtml(html);
    }

    public static IReadOnlyList<StoreListing> ParseListingsFromHtml(string html)
    {
        var bySlug = new Dictionary<string, StoreListing>(StringComparer.OrdinalIgnoreCase);

        // Primary parser: structured <div class="itemteaser"> cards
        foreach (Match block in TeaserBlockRegex().Matches(html))
        {
            var inner = block.Groups[1].Value;
            var slugMatch = SetSlugRegex().Match(inner);
            if (!slugMatch.Success)
                continue;

            var slug = slugMatch.Groups[1].Value.Trim();
            if (string.IsNullOrWhiteSpace(slug) || bySlug.ContainsKey(slug))
                continue;

            var nameMatch = SetNameRegex().Match(inner);
            var title = nameMatch.Success
                ? CleanHtmlText(nameMatch.Groups[1].Value)
                : PrettifySlug(slug);

            var imgMatch = ImgSrcRegex().Match(inner);
            var thumbUrl = imgMatch.Success
                ? NormalizeUrl(WebUtility.HtmlDecode(imgMatch.Groups[1].Value))
                : $"{BaseUrl}/cursor-teaser/{slug}.png";

            var authorMatch = AuthorRegex().Match(inner);
            var author = authorMatch.Success
                ? CleanHtmlText(authorMatch.Groups[1].Value).TrimStart()
                : "RW-Designer Community";
            if (author.StartsWith("by ", StringComparison.OrdinalIgnoreCase))
                author = author[3..].Trim();

            var snippetMatch = SnippetRegex().Match(inner);
            var snippet = snippetMatch.Success
                ? CleanHtmlText(snippetMatch.Groups[1].Value)
                : $"Windows cursor pack '{title}' from RealWorld Cursor Library.";
            if (string.IsNullOrWhiteSpace(snippet))
                snippet = $"Windows cursor pack '{title}' from RealWorld Cursor Library.";

            int? dlCount = null;
            var dlMatch = DownloadsRegex().Match(inner);
            if (dlMatch.Success && int.TryParse(dlMatch.Groups[1].Value.Replace(",", ""), out int parsedDl))
                dlCount = parsedDl;

            bySlug[slug] = new StoreListing
            {
                Id = $"rwd-{slug.ToLowerInvariant()}",
                ProviderId = "rw-designer",
                ProviderName = "RW-Designer",
                Name = title,
                Author = string.IsNullOrWhiteSpace(author) ? "RW-Designer Community" : author,
                Description = snippet,
                DownloadUrl = $"{BaseUrl}/cursor-downloadset/{slug}.zip",
                PageUrl = $"{BaseUrl}/cursor-set/{slug}",
                ThumbnailUrl = thumbUrl,
                AccentColor = "#e4e4e7",
                License = "RW-Designer Library",
                Tags = InferTags(title, snippet),
                IsAnimated = title.Contains("anim", StringComparison.OrdinalIgnoreCase) || snippet.Contains("anim", StringComparison.OrdinalIgnoreCase),
                DownloadsCount = dlCount
            };

            if (bySlug.Count >= 30)
                break;
        }

        // Fallback parser for search pages or minimal HTML fragments
        if (bySlug.Count == 0)
        {
            foreach (Match match in FallbackAnchorRegex().Matches(html))
            {
                var slug = match.Groups[1].Value.Trim();
                if (string.IsNullOrWhiteSpace(slug) || slug.StartsWith("feed", StringComparison.OrdinalIgnoreCase))
                    continue;

                var innerHtml = match.Groups[2].Value;
                var imgMatch = ImgSrcRegex().Match(innerHtml);
                var thumbUrl = imgMatch.Success
                    ? NormalizeUrl(WebUtility.HtmlDecode(imgMatch.Groups[1].Value))
                    : $"{BaseUrl}/cursor-teaser/{slug}.png";

                var rawText = CleanHtmlText(innerHtml);
                var title = !string.IsNullOrWhiteSpace(rawText) && rawText.Length >= 2 ? rawText : PrettifySlug(slug);

                if (!bySlug.ContainsKey(slug))
                {
                    bySlug[slug] = new StoreListing
                    {
                        Id = $"rwd-{slug.ToLowerInvariant()}",
                        ProviderId = "rw-designer",
                        ProviderName = "RW-Designer",
                        Name = title,
                        Author = "RW-Designer Community",
                        Description = $"Windows cursor pack '{title}' from RealWorld Cursor Library.",
                        DownloadUrl = $"{BaseUrl}/cursor-downloadset/{slug}.zip",
                        PageUrl = $"{BaseUrl}/cursor-set/{slug}",
                        ThumbnailUrl = thumbUrl,
                        AccentColor = "#e4e4e7",
                        License = "RW-Designer Library",
                        Tags = InferTags(title, ""),
                        IsAnimated = title.Contains("anim", StringComparison.OrdinalIgnoreCase)
                    };
                }

                if (bySlug.Count >= 30)
                    break;
            }
        }

        return bySlug.Values.ToList();
    }

    public async Task<string> ResolveDownloadZipUrlAsync(
        StoreListing listing,
        CancellationToken cancellationToken = default)
    {
        if (listing.DownloadUrl.Contains("cursor-downloadset", StringComparison.OrdinalIgnoreCase) ||
            listing.DownloadUrl.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            return listing.DownloadUrl;
        }

        var pageUrl = listing.PageUrl ?? listing.DownloadUrl;
        using var req = new HttpRequestMessage(HttpMethod.Get, pageUrl);
        req.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) CursorFlow/1.0");

        using var resp = await _http.SendAsync(req, cancellationToken);
        resp.EnsureSuccessStatusCode();

        var html = await resp.Content.ReadAsStringAsync(cancellationToken);
        var dlMatch = DownloadSetHrefRegex().Match(html);
        if (dlMatch.Success)
        {
            return NormalizeUrl(WebUtility.HtmlDecode(dlMatch.Groups[1].Value));
        }

        throw new InvalidOperationException(
            $"This set page ({pageUrl}) does not provide a bundled .zip download.");
    }

    private static string CleanHtmlText(string raw)
    {
        var stripped = WebUtility.HtmlDecode(HtmlTagRegex().Replace(raw, " "));
        return Regex.Replace(stripped, @"\s+", " ").Trim();
    }

    private static string NormalizeUrl(string raw)
    {
        if (raw.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            raw.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return raw;
        if (raw.StartsWith("//"))
            return "https:" + raw;
        if (raw.StartsWith('/'))
            return BaseUrl + raw;
        return $"{BaseUrl}/{raw}";
    }

    private static string PrettifySlug(string slug) =>
        string.Join(' ', slug.Split(['-', '_'], StringSplitOptions.RemoveEmptyEntries)
            .Select(w => char.ToUpperInvariant(w[0]) + w[1..]));

    private static List<string> InferTags(string title, string snippet)
    {
        var text = $"{title} {snippet}";
        var tags = new List<string> { "Community" };
        if (text.Contains("game", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("minecraft", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("roblox", StringComparison.OrdinalIgnoreCase))
            tags.Add("Gaming");
        if (text.Contains("neon", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("glow", StringComparison.OrdinalIgnoreCase))
            tags.Add("Colorful");
        if (text.Contains("dark", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("black", StringComparison.OrdinalIgnoreCase))
            tags.Add("Dark");
        if (text.Contains("mac", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("win", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("minimal", StringComparison.OrdinalIgnoreCase))
            tags.Add("Modern");
        return tags;
    }
}
