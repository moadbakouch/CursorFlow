using System.Collections.Concurrent;
using CursorChanger.Core.Engine;
using CursorChanger.Core.Library;
using CursorChanger.Core.Models;

namespace CursorChanger.Core.Store;

public sealed class StoreAggregator
{
    private const long MaxDownloadBytes = 50 * 1024 * 1024; // 50 MB download limit

    private readonly IReadOnlyList<IStoreProvider> _providers;
    private readonly HttpClient _http;
    private readonly CursorLibraryManager _library;
    private readonly Win32CursorEngine _engine;

    private readonly ConcurrentDictionary<string, (DateTimeOffset CachedAt, IReadOnlyList<StoreListing> Items)> _cache = new();
    private readonly ConcurrentDictionary<string, StoreListing> _knownListings = new(StringComparer.OrdinalIgnoreCase);

    public StoreAggregator(
        HttpClient http,
        CursorLibraryManager library,
        Win32CursorEngine engine,
        IEnumerable<IStoreProvider>? customProviders = null)
    {
        _http = http;
        _library = library;
        _engine = engine;
        _providers = customProviders?.ToList() ??
        [
            new CuratedGitHubProvider(),
            new PlingOcsProvider(http),
            new RwDesignerProvider(http)
        ];
    }

    public IReadOnlyList<(string Id, string Name)> GetProviders() =>
        _providers.Select(p => (p.ProviderId, p.DisplayName)).ToList();

    public async Task<StoreSearchResult> SearchAsync(
        StoreSearchQuery query,
        CancellationToken cancellationToken = default)
    {
        var activeProviders = string.IsNullOrWhiteSpace(query.ProviderId) || query.ProviderId.Equals("all", StringComparison.OrdinalIgnoreCase)
            ? _providers
            : _providers.Where(p => p.ProviderId.Equals(query.ProviderId, StringComparison.OrdinalIgnoreCase)).ToList();

        var combined = new List<StoreListing>();
        var warnings = new List<string>();

        var tasks = activeProviders.Select(async provider =>
        {
            var cacheKey = $"{provider.ProviderId}|{query.SearchText}|{query.Category}|{query.Page}";
            if (_cache.TryGetValue(cacheKey, out var cached) &&
                DateTimeOffset.UtcNow - cached.CachedAt < TimeSpan.FromMinutes(8))
            {
                return (provider, Items: cached.Items, Error: (string?)null);
            }

            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                cts.CancelAfter(TimeSpan.FromSeconds(12));
                var items = await provider.SearchAsync(query, cts.Token);
                _cache[cacheKey] = (DateTimeOffset.UtcNow, items);
                return (provider, Items: items, Error: (string?)null);
            }
            catch (Exception ex)
            {
                return (provider, Items: (IReadOnlyList<StoreListing>)[], Error: $"{provider.DisplayName}: {ex.Message}");
            }
        });

        var results = await Task.WhenAll(tasks);
        var installedPacks = _library.GetAllPacks();

        foreach (var res in results)
        {
            if (res.Error is not null)
                warnings.Add(res.Error);

            foreach (var item in res.Items)
            {
                var matchingLocal = installedPacks.FirstOrDefault(p =>
                    p.Id.Equals(item.Id, StringComparison.OrdinalIgnoreCase) ||
                    (!string.IsNullOrWhiteSpace(item.PageUrl) && string.Equals(p.SourceUrl, item.PageUrl, StringComparison.OrdinalIgnoreCase) && p.Name.StartsWith(item.Name, StringComparison.OrdinalIgnoreCase)));

                item.IsInstalled = matchingLocal is not null;
                item.InstalledPackId = matchingLocal?.Id;

                _knownListings[item.Id] = item;
                combined.Add(item);
            }
        }

        return new StoreSearchResult(
            Items: combined,
            Page: query.Page,
            HasMore: combined.Count >= 12,
            Warnings: warnings
        );
    }

    /// <summary>
    /// Downloads a pack from the Store, verifies the ZIP header, extracts safely, resolves all 17 cursor roles,
    /// saves it into My Library, and (when applyImmediately is true) activates it system-wide in one press!
    /// </summary>
    public async Task<(IReadOnlyList<CursorPack> ImportedPacks, SystemCursorState SystemState)> InstallFromStoreAsync(
        StoreListing listing,
        bool applyImmediately,
        IProgress<StoreInstallProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        _knownListings[listing.Id] = listing;

        var provider = _providers.FirstOrDefault(p => p.ProviderId.Equals(listing.ProviderId, StringComparison.OrdinalIgnoreCase));
        progress?.Report(new StoreInstallProgress(listing.Id, "resolving", 10, $"Resolving download package for {listing.Name}..."));

        var downloadUrl = provider is not null
            ? await provider.ResolveDownloadZipUrlAsync(listing, cancellationToken)
            : listing.DownloadUrl;

        progress?.Report(new StoreInstallProgress(listing.Id, "downloading", 25, "Downloading cursor pack archive..."));

        using var req = new HttpRequestMessage(HttpMethod.Get, downloadUrl);
        req.Headers.UserAgent.ParseAdd("CursorFlowDesktop/1.0");

        using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        resp.EnsureSuccessStatusCode();

        var totalLen = resp.Content.Headers.ContentLength;
        if (totalLen is > MaxDownloadBytes)
            throw new InvalidOperationException("Remote archive exceeds the 50 MB safety limit.");

        using var memStream = new MemoryStream();
        await using (var netStream = await resp.Content.ReadAsStreamAsync(cancellationToken))
        {
            var buffer = new byte[16384];
            long downloaded = 0;
            int read;
            while ((read = await netStream.ReadAsync(buffer, cancellationToken)) > 0)
            {
                downloaded += read;
                if (downloaded > MaxDownloadBytes)
                    throw new InvalidOperationException("Remote archive exceeds the 50 MB safety limit.");

                memStream.Write(buffer, 0, read);

                if (totalLen is > 0)
                {
                    int pct = 25 + (int)Math.Round(downloaded * 45.0 / totalLen.Value);
                    progress?.Report(new StoreInstallProgress(listing.Id, "downloading", Math.Clamp(pct, 25, 70), $"Downloading ({downloaded / 1024} KB)..."));
                }
            }
        }

        memStream.Position = 0;
        if (memStream.Length < 4)
            throw new InvalidDataException("Downloaded file was empty.");

        progress?.Report(new StoreInstallProgress(listing.Id, "extracting", 76, "Extracting, converting & mapping all cursor variations..."));

        var imported = _library.ImportFromZipStream(
            zipStream: memStream,
            explicitId: listing.Id,
            explicitName: listing.Name,
            author: listing.Author,
            description: listing.Description,
            sourceName: listing.ProviderName,
            sourceUrl: listing.PageUrl ?? listing.DownloadUrl,
            license: listing.License,
            tags: listing.Tags);

        foreach (var p in imported)
        {
            p.AccentColor ??= listing.AccentColor;
        }

        SystemCursorState state;
        if (applyImmediately && imported.Count > 0)
        {
            progress?.Report(new StoreInstallProgress(listing.Id, "applying", 92, $"Applying {imported[0].Name} system-wide..."));
            state = _engine.ApplyPack(imported[0]);
        }
        else
        {
            state = _engine.GetCurrentState();
        }

        progress?.Report(new StoreInstallProgress(listing.Id, "done", 100, applyImmediately ? $"Installed & activated {imported[0].Name}!" : $"Installed {imported[0].Name} to Library!"));
        return (imported, state);
    }

    public StoreListing? GetKnownListing(string id) =>
        _knownListings.TryGetValue(id, out var l) ? l : null;
}
