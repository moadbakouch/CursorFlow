namespace CursorChanger.Core.Models;

public sealed class StoreListing
{
    public required string Id { get; set; }
    public required string ProviderId { get; set; }
    public required string ProviderName { get; set; }
    public required string Name { get; set; }
    public string Author { get; set; } = "Community";
    public string Description { get; set; } = "";
    public required string DownloadUrl { get; set; }
    public string? PageUrl { get; set; }
    public string? ThumbnailUrl { get; set; }
    public string? AccentColor { get; set; }
    public string? License { get; set; }
    public List<string> Tags { get; set; } = [];
    public bool IsAnimated { get; set; }
    public int? CursorCount { get; set; }
    public int? DownloadsCount { get; set; }
    public bool IsInstalled { get; set; }
    public string? InstalledPackId { get; set; }
}

public sealed record StoreSearchQuery(
    string? SearchText = null,
    string? ProviderId = null,
    string? Category = null,
    int Page = 1
);

public sealed record StoreSearchResult(
    IReadOnlyList<StoreListing> Items,
    int Page,
    bool HasMore,
    IReadOnlyList<string> Warnings
);

public sealed record StoreInstallProgress(
    string ListingId,
    string Stage,
    int Percent,
    string Message
);
