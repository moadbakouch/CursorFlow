using CursorChanger.Core.Models;

namespace CursorChanger.Core.Store;

public interface IStoreProvider
{
    string ProviderId { get; }
    string DisplayName { get; }

    Task<IReadOnlyList<StoreListing>> SearchAsync(
        StoreSearchQuery query,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Resolves the final direct .zip download URL for a listing (e.g., scraping the set's download link or querying GitHub release assets).
    /// </summary>
    Task<string> ResolveDownloadZipUrlAsync(
        StoreListing listing,
        CancellationToken cancellationToken = default);
}
