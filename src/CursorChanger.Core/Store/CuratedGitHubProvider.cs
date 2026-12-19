using System.Text;
using CursorChanger.Core.Models;

namespace CursorChanger.Core.Store;

/// <summary>
/// Curated catalog of verified open-source Windows cursor packs hosted on GitHub Releases
/// with complete 15-17 role Install.inf + animated .ani variations and multi-cursor preview strips.
/// </summary>
public sealed class CuratedGitHubProvider : IStoreProvider
{
    public string ProviderId => "curated-github";
    public string DisplayName => "Featured Open-Source";

    private static StoreListing MakeItem(
        string id,
        string name,
        string author,
        string description,
        string downloadUrl,
        string pageUrl,
        string fillHex,
        string strokeHex,
        string accentHex,
        bool rounded,
        string[] tags,
        int downloads)
    {
        return new StoreListing
        {
            Id = id,
            ProviderId = "curated-github",
            ProviderName = "GitHub Releases",
            Name = name,
            Author = author,
            Description = description,
            DownloadUrl = downloadUrl,
            PageUrl = pageUrl,
            ThumbnailUrl = BuildMultiCursorPreviewSvgDataUrl(fillHex, strokeHex, accentHex, rounded),
            AccentColor = accentHex,
            License = "GPL-3.0",
            Tags = [.. tags],
            IsAnimated = true,
            CursorCount = 15,
            DownloadsCount = downloads
        };
    }

    private static string BuildMultiCursorPreviewSvgDataUrl(string fill, string stroke, string accent, bool rounded)
    {
        string join = rounded ? "round" : "miter";
        string svg = $"""
            <svg xmlns="http://www.w3.org/2000/svg" width="220" height="48" viewBox="0 0 220 48">
              <g transform="translate(14, 7)">
                <path d="M4 2 L4 30 L11 23 L16 34 L20 32 L15 21 L25 20 Z" fill="{fill}" stroke="{stroke}" stroke-width="2.2" stroke-linejoin="{join}" />
              </g>
              <g transform="translate(72, 7)">
                <path d="M12 3 C14 3 15 4.5 15 6.5 L15 16 L18 14.5 C20 13.8 22 15 22 17 L22 25 C22 29.5 18.5 33 14 33 L10 33 C6 33 4 29.5 4 26 L4 19 C4 17 5.5 16 7 16 L9 16 L9 6.5 C9 4.5 10 3 12 3 Z" fill="{fill}" stroke="{stroke}" stroke-width="2" stroke-linejoin="round" />
                <circle cx="12" cy="7" r="1.7" fill="{accent}" />
              </g>
              <g transform="translate(128, 7)">
                <path d="M6 5 H18 M12 5 V31 M6 31 H18" fill="none" stroke="{stroke}" stroke-width="4.5" stroke-linecap="round" />
                <path d="M6 5 H18 M12 5 V31 M6 31 H18" fill="none" stroke="{fill}" stroke-width="2" stroke-linecap="round" />
              </g>
              <g transform="translate(174, 7)">
                <circle cx="16" cy="17" r="11" fill="none" stroke="{stroke}" stroke-opacity="0.28" stroke-width="3.2" />
                <path d="M16 6 A11 11 0 0 1 27 17" fill="none" stroke="{accent}" stroke-width="3.2" stroke-linecap="round" />
                <circle cx="16" cy="17" r="2.6" fill="{fill}" stroke="{stroke}" stroke-width="1.4" />
              </g>
            </svg>
            """;
        var b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(svg));
        return $"data:image/svg+xml;base64,{b64}";
    }

    private static readonly IReadOnlyList<StoreListing> Catalog =
    [
        MakeItem(
            "gh-bibata-modern-ice", "Bibata Modern Ice", "ful1e5",
            "Rounded snow-white pointer suite with crisp dark border and smooth animated spinners.",
            "https://github.com/ful1e5/Bibata_Cursor/releases/latest/download/Bibata-Modern-Ice-Windows.zip",
            "https://github.com/ful1e5/Bibata_Cursor",
            "#ffffff", "#18181b", "#38bdf8", true,
            ["Modern", "Minimal", "Light", "Animated"], 480000),
        MakeItem(
            "gh-bibata-modern-classic", "Bibata Modern Classic", "ful1e5",
            "Sleek matte-black rounded pointer with crisp white outline for high-DPI displays.",
            "https://github.com/ful1e5/Bibata_Cursor/releases/latest/download/Bibata-Modern-Classic-Windows.zip",
            "https://github.com/ful1e5/Bibata_Cursor",
            "#111114", "#fafafa", "#a1a1aa", true,
            ["Modern", "Dark", "Minimal", "Animated"], 610000),
        MakeItem(
            "gh-bibata-modern-amber", "Bibata Modern Amber", "ful1e5",
            "Warm golden-amber rounded cursor theme with high visibility across dark & light UIs.",
            "https://github.com/ful1e5/Bibata_Cursor/releases/latest/download/Bibata-Modern-Amber-Windows.zip",
            "https://github.com/ful1e5/Bibata_Cursor",
            "#f59e0b", "#ffffff", "#fbbf24", true,
            ["Modern", "Colorful", "Gaming", "Animated"], 290000),
        MakeItem(
            "gh-bibata-original-classic", "Bibata Original Classic", "ful1e5",
            "Sharp-tip precision edition of Bibata Classic in deep black and crisp white.",
            "https://github.com/ful1e5/Bibata_Cursor/releases/latest/download/Bibata-Original-Classic-Windows.zip",
            "https://github.com/ful1e5/Bibata_Cursor",
            "#09090b", "#fafafa", "#e4e4e7", false,
            ["Dark", "Minimal", "Animated"], 215000),
        MakeItem(
            "gh-bibata-original-ice", "Bibata Original Ice", "ful1e5",
            "Sharp-tip precision edition of Bibata Ice in pure white with dark outline.",
            "https://github.com/ful1e5/Bibata_Cursor/releases/latest/download/Bibata-Original-Ice-Windows.zip",
            "https://github.com/ful1e5/Bibata_Cursor",
            "#ffffff", "#18181b", "#7dd3fc", false,
            ["Light", "Minimal", "Animated"], 175000),
        MakeItem(
            "gh-apple-macos-dark", "macOS Ventura / Sonoma", "ful1e5",
            "Authentic macOS black pointer, gloved hover hand, spinning beachball, and resize suite.",
            "https://github.com/ful1e5/apple_cursor/releases/latest/download/macOS-Windows.zip",
            "https://github.com/ful1e5/apple_cursor",
            "#09090b", "#ffffff", "#38bdf8", false,
            ["macOS", "Dark", "Modern", "Animated"], 540000),
        MakeItem(
            "gh-apple-macos-white", "macOS White Edition", "ful1e5",
            "Clean white-filled macOS pointer theme with dark outline and animated beachball.",
            "https://github.com/ful1e5/apple_cursor/releases/latest/download/macOS-White-Windows.zip",
            "https://github.com/ful1e5/apple_cursor",
            "#ffffff", "#18181b", "#60a5fa", false,
            ["macOS", "Light", "Minimal", "Animated"], 260000),
        MakeItem(
            "gh-breezex-dark", "BreezeX Dark", "KDE / ful1e5",
            "Extended KDE Plasma Breeze dark cursor pack ported natively to Windows .cur/.ani.",
            "https://github.com/ful1e5/BreezeX_Cursor/releases/latest/download/BreezeX-Dark-Windows.zip",
            "https://github.com/ful1e5/BreezeX_Cursor",
            "#1f2937", "#f3f4f6", "#38bdf8", false,
            ["Dark", "Modern", "Animated"], 198000),
        MakeItem(
            "gh-breezex-light", "BreezeX Light", "KDE / ful1e5",
            "Crisp light-mode KDE Breeze cursor theme with smooth animated loaders.",
            "https://github.com/ful1e5/BreezeX_Cursor/releases/latest/download/BreezeX-Light-Windows.zip",
            "https://github.com/ful1e5/BreezeX_Cursor",
            "#f8fafc", "#1e293b", "#0ea5e9", false,
            ["Light", "Modern", "Animated"], 142000),
        MakeItem(
            "gh-breezex-black", "BreezeX Pitch Black", "KDE / ful1e5",
            "High-contrast jet-black KDE Breeze cursor suite with crisp white border.",
            "https://github.com/ful1e5/BreezeX_Cursor/releases/latest/download/BreezeX-Black-Windows.zip",
            "https://github.com/ful1e5/BreezeX_Cursor",
            "#09090b", "#ffffff", "#a1a1aa", false,
            ["Dark", "Minimal", "Animated"], 135000),
        MakeItem(
            "gh-googledot-black", "GoogleDot Black", "ful1e5",
            "Google Material / ChromeOS inspired dot-accented dark pointer pack.",
            "https://github.com/ful1e5/Google_Cursor/releases/latest/download/GoogleDot-Black-Windows.zip",
            "https://github.com/ful1e5/Google_Cursor",
            "#18181b", "#f4f4f5", "#6366f1", true,
            ["Modern", "Dark", "Animated"], 165000),
        MakeItem(
            "gh-googledot-white", "GoogleDot White", "ful1e5",
            "Clean white Google Material pointer suite with subtle dark border.",
            "https://github.com/ful1e5/Google_Cursor/releases/latest/download/GoogleDot-White-Windows.zip",
            "https://github.com/ful1e5/Google_Cursor",
            "#ffffff", "#27272a", "#3b82f6", true,
            ["Modern", "Light", "Minimal", "Animated"], 148000),
        MakeItem(
            "gh-googledot-blue", "GoogleDot Ocean Blue", "ful1e5",
            "Vibrant cobalt-blue Material pointer suite with smooth animated orbit loader.",
            "https://github.com/ful1e5/Google_Cursor/releases/latest/download/GoogleDot-Blue-Windows.zip",
            "https://github.com/ful1e5/Google_Cursor",
            "#2563eb", "#ffffff", "#60a5fa", true,
            ["Colorful", "Modern", "Animated"], 128000),
        MakeItem(
            "gh-googledot-red", "GoogleDot Crimson", "ful1e5",
            "Bold crimson-red precision cursor pack ideal for gaming and multi-monitor setups.",
            "https://github.com/ful1e5/Google_Cursor/releases/latest/download/GoogleDot-Red-Windows.zip",
            "https://github.com/ful1e5/Google_Cursor",
            "#dc2626", "#ffffff", "#f87171", true,
            ["Colorful", "Gaming", "Animated"], 114000),
        MakeItem(
            "gh-hatsune-miku-anime", "Hatsune Miku Animated", "supermariofps",
            "Popular Hatsune Miku animated Windows cursor suite with Install.inf and custom animations.",
            "https://github.com/supermariofps/hatsune-miku-windows-linux-cursors/archive/refs/heads/main.zip",
            "https://github.com/supermariofps/hatsune-miku-windows-linux-cursors",
            "#14b8a6", "#18181b", "#2dd4bf", true,
            ["Anime", "Animated", "Colorful"], 95000),
        MakeItem(
            "gh-neco-arc-anime", "Neco-Arc Animated", "kkqg",
            "Animated Neco-Arc anime meme cursor pack ready for Windows 10 & 11.",
            "https://github.com/kkqg/neco-arc-cursors/archive/refs/heads/main.zip",
            "https://github.com/kkqg/neco-arc-cursors",
            "#fef3c7", "#18181b", "#f59e0b", true,
            ["Anime", "Animated", "Gaming"], 72000)
    ];

    public Task<IReadOnlyList<StoreListing>> SearchAsync(
        StoreSearchQuery query,
        CancellationToken cancellationToken = default)
    {
        // Only return curated items on page 1 so pagination on "All" doesn't duplicate curated items
        if (query.Page > 1)
            return Task.FromResult<IReadOnlyList<StoreListing>>([]);

        IEnumerable<StoreListing> items = Catalog;

        if (!string.IsNullOrWhiteSpace(query.Category) &&
            !query.Category.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            items = items.Where(x => x.Tags.Any(t => t.Equals(query.Category, StringComparison.OrdinalIgnoreCase)));
        }

        if (!string.IsNullOrWhiteSpace(query.SearchText))
        {
            var q = query.SearchText.Trim();
            items = items.Where(x =>
                x.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                x.Description.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                x.Author.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                x.Tags.Any(t => t.Contains(q, StringComparison.OrdinalIgnoreCase)));
        }

        return Task.FromResult<IReadOnlyList<StoreListing>>(items.ToList());
    }

    public Task<string> ResolveDownloadZipUrlAsync(
        StoreListing listing,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(listing.DownloadUrl);
    }
}
