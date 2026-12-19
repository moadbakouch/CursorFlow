using System.Collections.Concurrent;
using System.Text.Json;
using CursorChanger.Core.Models;
using CursorChanger.Core.Parsing;

namespace CursorChanger.Core.Library;

public sealed class CursorLibraryManager
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _dataRootDir;
    private readonly string _packsRootDir;
    private readonly string _libraryJsonPath;
    private readonly object _sync = new();
    private readonly ConcurrentDictionary<string, CursorPreviewData?> _previewCache = new(StringComparer.OrdinalIgnoreCase);

    private List<CursorPack> _packs = [];

    public string DataRootDirectory => _dataRootDir;
    public string PacksRootDirectory => _packsRootDir;

    public CursorLibraryManager(string dataRootDir)
    {
        _dataRootDir = dataRootDir;
        _packsRootDir = Path.Combine(_dataRootDir, "packs");
        _libraryJsonPath = Path.Combine(_dataRootDir, "library.json");

        Directory.CreateDirectory(_dataRootDir);
        Directory.CreateDirectory(_packsRootDir);

        LoadOrInitialize();
    }

    public IReadOnlyList<CursorPack> GetAllPacks()
    {
        lock (_sync)
        {
            return _packs
                .OrderByDescending(p => p.IsFavorite)
                .ThenByDescending(p => !p.IsBuiltIn)
                .ThenByDescending(p => p.InstalledAt)
                .ToList();
        }
    }

    public CursorPack? GetPackById(string id)
    {
        lock (_sync)
        {
            return _packs.FirstOrDefault(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        }
    }

    public CursorPack ToggleFavorite(string packId)
    {
        lock (_sync)
        {
            var pack = _packs.FirstOrDefault(p => p.Id.Equals(packId, StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException($"Cursor pack '{packId}' not found.");
            pack.IsFavorite = !pack.IsFavorite;
            SaveLocked();
            return pack;
        }
    }

    public CursorPack SetRoleOverride(string packId, CursorRole role, string? customCursorFilePath)
    {
        lock (_sync)
        {
            var pack = _packs.FirstOrDefault(p => p.Id.Equals(packId, StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException($"Cursor pack '{packId}' not found.");

            if (string.IsNullOrWhiteSpace(customCursorFilePath))
            {
                pack.CustomOverrides.Remove(role);
            }
            else
            {
                if (!File.Exists(customCursorFilePath))
                    throw new FileNotFoundException("Selected cursor file does not exist.", customCursorFilePath);

                // Copy custom file into pack's overrides subfolder so it stays permanently available
                var overridesDir = Path.Combine(pack.DirectoryPath, "_overrides");
                Directory.CreateDirectory(overridesDir);
                var ext = Path.GetExtension(customCursorFilePath);
                var destName = $"{role.ToString().ToLowerInvariant()}{ext}";
                var destFull = Path.Combine(overridesDir, destName);
                File.Copy(customCursorFilePath, destFull, overwrite: true);

                pack.CustomOverrides[role] = Path.GetRelativePath(pack.DirectoryPath, destFull);
                _previewCache.TryRemove($"{destFull}|{role}", out _);
            }

            SaveLocked();
            return pack;
        }
    }

    public void DeletePack(string packId)
    {
        lock (_sync)
        {
            var pack = _packs.FirstOrDefault(p => p.Id.Equals(packId, StringComparison.OrdinalIgnoreCase));
            if (pack is null)
                return;

            if (pack.IsBuiltIn)
                throw new InvalidOperationException("Built-in starter packs cannot be deleted.");

            _packs.Remove(pack);
            SaveLocked();

            try
            {
                if (Directory.Exists(pack.DirectoryPath) &&
                    pack.DirectoryPath.StartsWith(Path.GetFullPath(_packsRootDir), StringComparison.OrdinalIgnoreCase))
                {
                    Directory.Delete(pack.DirectoryPath, recursive: true);
                }
            }
            catch
            {
                // Ignore locked file deletion failure
            }
        }
    }

    /// <summary>
    /// Imports a .zip archive, a folder, an .inf file, or a single .cur/.ani file into the permanent packs library.
    /// Returns all imported packs (a multi-variant zip like Bibata can yield 1 or more packs).
    /// </summary>
    public IReadOnlyList<CursorPack> ImportFromLocalPath(
        string inputPath,
        string? explicitId = null,
        string? explicitName = null,
        string? author = null,
        string? description = null,
        string? sourceName = null,
        string? sourceUrl = null,
        string? license = null,
        IEnumerable<string>? tags = null)
    {
        if (File.Exists(inputPath))
        {
            var ext = Path.GetExtension(inputPath).ToLowerInvariant();
            if (ext == ".zip")
            {
                using var fs = File.OpenRead(inputPath);
                var fallbackTitle = explicitName ?? Path.GetFileNameWithoutExtension(inputPath);
                return ImportFromZipStream(fs, explicitId, fallbackTitle, author, description, sourceName ?? "Local ZIP", sourceUrl, license, tags);
            }

            if (ext == ".inf")
            {
                var srcDir = Path.GetDirectoryName(inputPath)!;
                return [ImportDirectoryCopy(srcDir, explicitId, explicitName, author, description, sourceName ?? "Local INF", sourceUrl, license, tags)];
            }

            if (ext == ".cur" || ext == ".ani")
            {
                var singleId = explicitId ?? PackResolver.GeneratePackId(explicitName ?? Path.GetFileNameWithoutExtension(inputPath));
                var destDir = Path.Combine(_packsRootDir, singleId);
                Directory.CreateDirectory(destDir);
                var destFile = Path.Combine(destDir, Path.GetFileName(inputPath));
                File.Copy(inputPath, destFile, overwrite: true);
                var resolved = PackResolver.ResolveFromDirectory(destDir, singleId, explicitName ?? Path.GetFileNameWithoutExtension(inputPath), author, description, sourceName ?? "Single Cursor", sourceUrl, license, tags);
                RegisterOrReplacePack(resolved);
                return [resolved];
            }

            throw new InvalidDataException($"Unsupported file format '{ext}'. Import a .zip archive, folder, .inf, .cur, or .ani file.");
        }

        if (Directory.Exists(inputPath))
        {
            return [ImportDirectoryCopy(inputPath, explicitId, explicitName, author, description, sourceName ?? "Local Folder", sourceUrl, license, tags)];
        }

        throw new FileNotFoundException($"Path not found: {inputPath}");
    }

    public IReadOnlyList<CursorPack> ImportFromZipStream(
        Stream zipStream,
        string? explicitId = null,
        string? explicitName = null,
        string? author = null,
        string? description = null,
        string? sourceName = null,
        string? sourceUrl = null,
        string? license = null,
        IEnumerable<string>? tags = null)
    {
        var stagingId = $"staging-{Guid.NewGuid():N}";
        var stagingDir = Path.Combine(_packsRootDir, stagingId);

        try
        {
            SafeArchiveExtractor.ExtractArchiveAuto(zipStream, stagingDir);
            var candidateDirs = SafeArchiveExtractor.FindCursorPackDirectories(stagingDir);

            if (candidateDirs.Count == 0)
                throw new InvalidDataException("No supported cursor files (.cur, .ani, or Linux Xcursor) were found inside this package.");

            var imported = new List<CursorPack>();
            for (int i = 0; i < candidateDirs.Count; i++)
            {
                var candidate = candidateDirs[i];
                var folderLabel = Path.GetFileName(candidate)
                    .Replace("-Windows", "", StringComparison.OrdinalIgnoreCase)
                    .Replace("_", " ")
                    .Trim();

                string? subName;
                if (candidateDirs.Count == 1)
                {
                    subName = explicitName;
                }
                else if (string.IsNullOrWhiteSpace(explicitName))
                {
                    subName = folderLabel;
                }
                else
                {
                    // Avoid redundant "macOS White Edition (macOS-White-Regular-Windows)" -> "macOS White Edition — Regular"
                    var suffix = folderLabel.Contains("HiDPI", StringComparison.OrdinalIgnoreCase) ? "HiDPI"
                        : folderLabel.Contains("Regular", StringComparison.OrdinalIgnoreCase) ? "Regular"
                        : folderLabel.Contains("Large", StringComparison.OrdinalIgnoreCase) ? "Large"
                        : folderLabel.Contains("Small", StringComparison.OrdinalIgnoreCase) ? "Small"
                        : folderLabel;
                    subName = $"{explicitName} — {suffix}";
                }

                string? packId = (i == 0 && candidateDirs.Count == 1) ? explicitId : null;
                var pack = ImportDirectoryCopy(candidate, packId, subName, author, description, sourceName, sourceUrl, license, tags);
                imported.Add(pack);
            }

            return imported;
        }
        finally
        {
            try
            {
                if (Directory.Exists(stagingDir))
                    Directory.Delete(stagingDir, recursive: true);
            }
            catch
            {
                // Ignore temp cleanup issue
            }
        }
    }

    public IReadOnlyList<CursorPreviewData> GetPackPreviews(CursorPack pack, bool primaryRolesOnly)
    {
        var roles = primaryRolesOnly
            ? CursorRoleCatalog.All.Where(m => m.IsPrimaryPreview).Select(m => m.Role)
            : CursorRoleCatalog.All.Select(m => m.Role);

        var list = new List<CursorPreviewData>();
        foreach (var role in roles)
        {
            var resolvedPath = pack.GetResolvedFilePath(role);
            if (string.IsNullOrWhiteSpace(resolvedPath) || !File.Exists(resolvedPath))
                continue;

            var cacheKey = $"{resolvedPath}|{role}";
            var decoded = _previewCache.GetOrAdd(cacheKey, _ => CurAniDecoder.DecodeFile(resolvedPath, role));
            if (decoded is not null)
                list.Add(decoded);
        }

        return list;
    }

    private CursorPack ImportDirectoryCopy(
        string sourceDir,
        string? explicitId,
        string? explicitName,
        string? author,
        string? description,
        string? sourceName,
        string? sourceUrl,
        string? license,
        IEnumerable<string>? tags)
    {
        var tempPackInfo = PackResolver.ResolveFromDirectory(sourceDir, explicitId, explicitName, author, description, sourceName, sourceUrl, license, tags);
        var finalId = explicitId ?? tempPackInfo.Id;
        var finalDir = Path.Combine(_packsRootDir, finalId);

        if (Directory.Exists(finalDir))
            Directory.Delete(finalDir, recursive: true);

        CopyDirectoryRecursive(sourceDir, finalDir);

        var resolved = PackResolver.ResolveFromDirectory(finalDir, finalId, tempPackInfo.Name, author, description, sourceName, sourceUrl, license, tags);
        RegisterOrReplacePack(resolved);
        return resolved;
    }

    private static void CopyDirectoryRecursive(string src, string dst)
    {
        Directory.CreateDirectory(dst);
        foreach (var file in Directory.GetFiles(src))
        {
            File.Copy(file, Path.Combine(dst, Path.GetFileName(file)), overwrite: true);
        }
        foreach (var sub in Directory.GetDirectories(src))
        {
            CopyDirectoryRecursive(sub, Path.Combine(dst, Path.GetFileName(sub)));
        }
    }

    public CursorPack RegisterPack(CursorPack pack)
    {
        RegisterOrReplacePack(pack);
        return pack;
    }

    public void InvalidatePackPreviewCache(string packDirectory)
    {
        var prefix = Path.GetFullPath(packDirectory);
        foreach (var key in _previewCache.Keys)
        {
            if (key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                _previewCache.TryRemove(key, out _);
        }
    }

    private void RegisterOrReplacePack(CursorPack pack)
    {
        lock (_sync)
        {
            var existingIdx = _packs.FindIndex(p => p.Id.Equals(pack.Id, StringComparison.OrdinalIgnoreCase));
            if (existingIdx >= 0)
            {
                pack.IsFavorite = _packs[existingIdx].IsFavorite;
                _packs[existingIdx] = pack;
            }
            else
            {
                _packs.Add(pack);
            }
            SaveLocked();
        }
    }

    private void LoadOrInitialize()
    {
        lock (_sync)
        {
            if (File.Exists(_libraryJsonPath))
            {
                try
                {
                    var loaded = JsonSerializer.Deserialize<List<CursorPack>>(File.ReadAllText(_libraryJsonPath), JsonOpts);
                    if (loaded is not null)
                    {
                        _packs = loaded.Where(p => Directory.Exists(p.DirectoryPath)).ToList();
                    }
                }
                catch
                {
                    _packs = [];
                }
            }

            // Ensure all 4 built-in starter packs exist
            bool changed = false;
            foreach (var theme in BuiltInPackGenerator.Themes)
            {
                if (!_packs.Any(p => p.Id.Equals(theme.Id, StringComparison.OrdinalIgnoreCase)))
                {
                    var generated = BuiltInPackGenerator.GenerateThemePack(theme, _packsRootDir);
                    _packs.Add(generated);
                    changed = true;
                }
            }

            if (changed || !File.Exists(_libraryJsonPath))
                SaveLocked();
        }
    }

    private void SaveLocked()
    {
        File.WriteAllText(_libraryJsonPath, JsonSerializer.Serialize(_packs, JsonOpts));
    }
}
