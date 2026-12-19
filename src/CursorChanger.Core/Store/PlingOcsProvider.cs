using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using CursorChanger.Core.Models;

namespace CursorChanger.Core.Store;

/// <summary>
/// Live adapter for the Pling / GNOME-Look / KDE Store OpenDesktop OCS v1 public JSON API (category 107 = Cursors).
/// Surfaces thousands of animated anime, VTuber, Genshin, Frieren, Miku, gaming, and minimalist cursor packs
/// with real animated GIF/PNG previews. Automatically prefers Windows .zip downloads and auto-converts
/// Linux .tar.gz / .tar Xcursor packs to native Windows .cur / .ani on install!
/// </summary>
public sealed partial class PlingOcsProvider : IStoreProvider
{
    private const string ApiBase = "https://api.pling.com/ocs/v1/content/data";
    private readonly HttpClient _http;

    public string ProviderId => "pling-ocs";
    public string DisplayName => "Pling Anime & Themes";

    public PlingOcsProvider(HttpClient http)
    {
        _http = http;
    }

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex HtmlTagRegex();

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

        // OCS pages are 0-indexed
        int ocsPage = Math.Max(0, query.Page - 1);
        string sortMode = string.IsNullOrWhiteSpace(searchTerm) ? "high" : "down";
        var url = $"{ApiBase}?categories=107&sortmode={sortMode}&pagesize=24&page={ocsPage}&format=json";
        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            url += $"&search={Uri.EscapeDataString(searchTerm)}";
        }

        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) CursorFlow/1.0");

        using var resp = await _http.SendAsync(req, cancellationToken);
        resp.EnsureSuccessStatusCode();

        using var stream = await resp.Content.ReadAsStreamAsync(cancellationToken);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

        if (!doc.RootElement.TryGetProperty("data", out var dataElem) || dataElem.ValueKind != JsonValueKind.Array)
            return [];

        var results = new List<StoreListing>();
        foreach (var item in dataElem.EnumerateArray())
        {
            var id = GetStr(item, "id");
            var name = WebUtility.HtmlDecode(GetStr(item, "name")).Trim();
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(name))
                continue;

            var (bestDlUrl, bestDlName) = PickBestSupportedDownload(item);
            if (string.IsNullOrWhiteSpace(bestDlUrl))
                continue;

            var author = GetStr(item, "personid");
            var detailPage = GetStr(item, "detailpage");
            var previewPic = GetStr(item, "previewpic1");
            if (string.IsNullOrWhiteSpace(previewPic))
                previewPic = GetStr(item, "smallpreviewpic1");

            var rawDesc = GetStr(item, "description");
            var cleanDesc = CleanDescription(rawDesc);
            if (string.IsNullOrWhiteSpace(cleanDesc))
                cleanDesc = $"Cursor theme '{name}' from Pling / OpenDesktop (auto-converted for Windows).";

            int? downloads = null;
            if (int.TryParse(GetStr(item, "downloads"), out int dlNum))
                downloads = dlNum;

            bool isAnimated =
                name.Contains("anim", StringComparison.OrdinalIgnoreCase) ||
                cleanDesc.Contains("anim", StringComparison.OrdinalIgnoreCase) ||
                previewPic.EndsWith(".gif", StringComparison.OrdinalIgnoreCase);

            bool isWindowsNative =
                bestDlName.Contains("win", StringComparison.OrdinalIgnoreCase) ||
                bestDlName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

            var tags = new List<string> { isWindowsNative ? "Windows ZIP" : "Auto-Convert" };
            if (isAnimated) tags.Add("Animated");
            if (name.Contains("anime", StringComparison.OrdinalIgnoreCase) ||
                cleanDesc.Contains("anime", StringComparison.OrdinalIgnoreCase) ||
                (searchTerm?.Contains("anime", StringComparison.OrdinalIgnoreCase) ?? false))
                tags.Add("Anime");

            results.Add(new StoreListing
            {
                Id = $"pling-{id}",
                ProviderId = ProviderId,
                ProviderName = "Pling",
                Name = name,
                Author = string.IsNullOrWhiteSpace(author) ? "Pling Creator" : author,
                Description = cleanDesc,
                DownloadUrl = bestDlUrl,
                PageUrl = string.IsNullOrWhiteSpace(detailPage) ? $"https://www.pling.com/p/{id}/" : detailPage,
                ThumbnailUrl = string.IsNullOrWhiteSpace(previewPic) ? null : previewPic,
                AccentColor = "#e4e4e7",
                License = GetStr(item, "license") is { Length: > 0 } lic ? lic : "OpenDesktop",
                Tags = tags,
                IsAnimated = isAnimated,
                DownloadsCount = downloads
            });
        }

        return results;
    }

    public Task<string> ResolveDownloadZipUrlAsync(
        StoreListing listing,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(listing.DownloadUrl);
    }

    private static (string Url, string Name) PickBestSupportedDownload(JsonElement item)
    {
        string? bestWinZipUrl = null, bestWinZipName = null;
        string? bestZipUrl = null, bestZipName = null;
        string? bestTarGzUrl = null, bestTarGzName = null;

        for (int i = 1; i <= 8; i++)
        {
            var url = GetStr(item, $"downloadlink{i}");
            var name = GetStr(item, $"downloadname{i}");
            if (string.IsNullOrWhiteSpace(url))
                continue;

            var lower = name.ToLowerInvariant();
            // Skip .tar.xz / .rar / .7z since we handle .zip, .tar.gz, .tgz, .tar natively
            if (lower.EndsWith(".tar.xz") || lower.EndsWith(".txz") || lower.EndsWith(".rar") || lower.EndsWith(".7z") || lower.EndsWith(".tar.bz2"))
                continue;

            if (lower.EndsWith(".zip") && (lower.Contains("win") || lower.Contains("windows")))
            {
                bestWinZipUrl ??= url;
                bestWinZipName ??= name;
            }
            else if (lower.EndsWith(".zip"))
            {
                bestZipUrl ??= url;
                bestZipName ??= name;
            }
            else if (lower.EndsWith(".tar.gz") || lower.EndsWith(".tgz") || lower.EndsWith(".tar"))
            {
                bestTarGzUrl ??= url;
                bestTarGzName ??= name;
            }
        }

        if (bestWinZipUrl is not null) return (bestWinZipUrl, bestWinZipName ?? "");
        if (bestZipUrl is not null) return (bestZipUrl, bestZipName ?? "");
        if (bestTarGzUrl is not null) return (bestTarGzUrl, bestTarGzName ?? "");
        return ("", "");
    }

    private static string GetStr(JsonElement elem, string prop)
    {
        if (elem.TryGetProperty(prop, out var val))
        {
            if (val.ValueKind == JsonValueKind.String) return val.GetString() ?? "";
            if (val.ValueKind == JsonValueKind.Number) return val.GetRawText();
        }
        return "";
    }

    private static string CleanDescription(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        var text = WebUtility.HtmlDecode(HtmlTagRegex().Replace(raw, " "));
        text = Regex.Replace(text, @"\s+", " ").Trim();
        return text.Length > 140 ? text[..140].Trim() + "..." : text;
    }
}
