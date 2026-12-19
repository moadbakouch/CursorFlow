namespace CursorChanger.Core.Models;

public sealed class CursorPack
{
    public required string Id { get; set; }
    public required string Name { get; set; }
    public string Author { get; set; } = "Community";
    public string Description { get; set; } = "";
    public string SourceName { get; set; } = "Local";
    public string? SourceUrl { get; set; }
    public string? License { get; set; }
    public List<string> Tags { get; set; } = [];
    public bool IsBuiltIn { get; set; }
    public bool IsFavorite { get; set; }
    public bool HasAnimatedCursors { get; set; }
    public string? AccentColor { get; set; }
    public required string DirectoryPath { get; set; }
    public DateTimeOffset InstalledAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>
    /// Relative filenames inside DirectoryPath for each mapped role (e.g., "pointer.cur", "busy.ani").
    /// </summary>
    public Dictionary<CursorRole, string> RoleFiles { get; set; } = new();

    /// <summary>
    /// Optional user-customized absolute or relative overrides per role.
    /// </summary>
    public Dictionary<CursorRole, string> CustomOverrides { get; set; } = new();

    public string? GetResolvedFilePath(CursorRole role)
    {
        if (CustomOverrides.TryGetValue(role, out var custom) && !string.IsNullOrWhiteSpace(custom))
        {
            var resolvedCustom = Path.IsPathRooted(custom) ? custom : Path.Combine(DirectoryPath, custom);
            if (File.Exists(resolvedCustom))
                return Path.GetFullPath(resolvedCustom);
        }

        if (RoleFiles.TryGetValue(role, out var rel) && !string.IsNullOrWhiteSpace(rel))
        {
            var resolved = Path.IsPathRooted(rel) ? rel : Path.Combine(DirectoryPath, rel);
            if (File.Exists(resolved))
                return Path.GetFullPath(resolved);
        }

        return null;
    }
}

public sealed record CursorFrameData(
    string DataUrl,
    int DurationMs
);

public sealed record CursorPreviewData(
    CursorRole Role,
    string FileName,
    bool IsAnimated,
    int Width,
    int Height,
    int HotspotX,
    int HotspotY,
    IReadOnlyList<CursorFrameData> Frames
);

public sealed class CursorBackupSnapshot
{
    public DateTimeOffset CapturedAt { get; set; } = DateTimeOffset.UtcNow;
    public string SchemeName { get; set; } = "";
    public int SchemeSource { get; set; } = 2;
    public int CursorBaseSize { get; set; } = 32;
    public Dictionary<string, string> RegistryValues { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class SystemCursorState
{
    public string? ActivePackId { get; set; }
    public string ActiveSchemeName { get; set; } = "Windows Default";
    public int CursorBaseSize { get; set; } = 32;
    public bool HasOriginalBackup { get; set; }
    public Dictionary<CursorRole, string> CurrentPaths { get; set; } = new();
}
