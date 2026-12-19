using System.Text.Json;
using CursorChanger.Core.Models;

namespace CursorChanger.Core.Engine;

public sealed class Win32CursorEngine
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    private readonly IRegistryAdapter _registry;
    private readonly string _dataRootDir;
    private readonly string _backupFilePath;
    private readonly string _activeStateFilePath;

    public Win32CursorEngine(IRegistryAdapter registry, string dataRootDir)
    {
        _registry = registry;
        _dataRootDir = dataRootDir;
        Directory.CreateDirectory(_dataRootDir);
        var backupDir = Path.Combine(_dataRootDir, "backup");
        Directory.CreateDirectory(backupDir);
        _backupFilePath = Path.Combine(backupDir, "original-cursors.json");
        _activeStateFilePath = Path.Combine(_dataRootDir, "active-state.json");
    }

    public void EnsureInitialBackup()
    {
        if (File.Exists(_backupFilePath))
            return;

        var snapshot = new CursorBackupSnapshot
        {
            CapturedAt = DateTimeOffset.UtcNow,
            SchemeName = _registry.GetCurrentSchemeName(),
            SchemeSource = _registry.GetSchemeSource(),
            CursorBaseSize = _registry.GetCursorBaseSize(),
            RegistryValues = _registry.ReadAllCursorValues()
        };

        File.WriteAllText(_backupFilePath, JsonSerializer.Serialize(snapshot, JsonOpts));
    }

    public SystemCursorState GetCurrentState()
    {
        EnsureInitialBackup();

        string? activePackId = null;
        int? savedSize = null;
        if (File.Exists(_activeStateFilePath))
        {
            try
            {
                var doc = JsonDocument.Parse(File.ReadAllText(_activeStateFilePath));
                if (doc.RootElement.TryGetProperty("activePackId", out var prop) && prop.ValueKind == JsonValueKind.String)
                    activePackId = prop.GetString();
                if (doc.RootElement.TryGetProperty("cursorSize", out var szProp) && szProp.ValueKind == JsonValueKind.Number)
                    savedSize = Math.Clamp(szProp.GetInt32(), 16, 128);
            }
            catch
            {
                // Ignore corrupted active state hint
            }
        }

        var rawValues = _registry.ReadAllCursorValues();
        var rolePaths = new Dictionary<CursorRole, string>();
        foreach (var meta in CursorRoleCatalog.All)
        {
            if (rawValues.TryGetValue(meta.RegistryName, out var path))
                rolePaths[meta.Role] = path;
            else
                rolePaths[meta.Role] = string.Empty;
        }

        return new SystemCursorState
        {
            ActivePackId = activePackId,
            ActiveSchemeName = _registry.GetCurrentSchemeName(),
            CursorBaseSize = savedSize ?? _registry.GetCursorBaseSize(),
            HasOriginalBackup = File.Exists(_backupFilePath),
            CurrentPaths = rolePaths
        };
    }

    /// <summary>
    /// Applies all 17 cursor variations for the selected pack in one atomic pass and broadcasts SPI_SETCURSORS.
    /// Any role missing from the pack gracefully falls back to the Windows Aero system default so no role degrades to legacy Win95 cursors.
    /// </summary>
    public SystemCursorState ApplyPack(CursorPack pack)
    {
        EnsureInitialBackup();

        var systemDefaults = _registry.ReadSystemDefaultCursorValues();
        var rolePathsToWrite = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var meta in CursorRoleCatalog.All)
        {
            var resolved = pack.GetResolvedFilePath(meta.Role);
            if (!string.IsNullOrWhiteSpace(resolved) && File.Exists(resolved))
            {
                rolePathsToWrite[meta.RegistryName] = resolved;
            }
            else if (systemDefaults.TryGetValue(meta.RegistryName, out var defaultPath))
            {
                rolePathsToWrite[meta.RegistryName] = defaultPath;
            }
            else
            {
                rolePathsToWrite[meta.RegistryName] = string.Empty;
            }
        }

        // Build comma-separated 15-role scheme line for HKCU\Control Panel\Cursors\Schemes
        var schemeParts = CursorRoleCatalog.StandardSchemeOrder
            .Select(role =>
            {
                var regName = CursorRoleCatalog.GetMetadata(role).RegistryName;
                return rolePathsToWrite.TryGetValue(regName, out var p) ? p : string.Empty;
            });
        var schemeLine = string.Join(",", schemeParts);

        _registry.WriteCursorScheme(
            schemeName: pack.Name,
            schemeSource: 1, // 1 = User scheme
            rolePaths: rolePathsToWrite,
            schemeRegistrationLine: schemeLine);

        _registry.ReloadSystemCursors();

        int currentSize = GetCurrentState().CursorBaseSize;
        if (currentSize != 32)
        {
            _registry.ApplyLiveScaledCursors(rolePathsToWrite, currentSize);
        }

        SaveActiveStateHint(pack.Id, currentSize);

        return GetCurrentState();
    }

    public SystemCursorState RestoreOriginalBackup()
    {
        if (!File.Exists(_backupFilePath))
            return ResetToWindowsDefault();

        var snapshot = JsonSerializer.Deserialize<CursorBackupSnapshot>(File.ReadAllText(_backupFilePath), JsonOpts);
        if (snapshot is null)
            return ResetToWindowsDefault();

        _registry.WriteCursorScheme(
            schemeName: snapshot.SchemeName == "Windows Default" ? "@main.cpl,-1020" : snapshot.SchemeName,
            schemeSource: snapshot.SchemeSource,
            rolePaths: snapshot.RegistryValues);

        _registry.SetCursorBaseSize(snapshot.CursorBaseSize);
        _registry.ReloadSystemCursors();
        SaveActiveStateHint(null, snapshot.CursorBaseSize);

        return GetCurrentState();
    }

    public SystemCursorState ResetToWindowsDefault()
    {
        EnsureInitialBackup();

        var defaults = _registry.ReadSystemDefaultCursorValues();
        var toWrite = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var meta in CursorRoleCatalog.All)
        {
            if (defaults.TryGetValue(meta.RegistryName, out var val))
                toWrite[meta.RegistryName] = val;
            else
                toWrite[meta.RegistryName] = string.Empty;
        }

        _registry.WriteCursorScheme(
            schemeName: "@main.cpl,-1020",
            schemeSource: 2, // 2 = Windows system scheme
            rolePaths: toWrite);

        _registry.SetCursorBaseSize(32);
        _registry.ReloadSystemCursors();
        SaveActiveStateHint(null, 32);

        return GetCurrentState();
    }

    public SystemCursorState SetCursorSize(int size)
    {
        EnsureInitialBackup();
        int clamped = Math.Clamp(size, 16, 128);
        var currentActivePackId = GetCurrentState().ActivePackId;

        _registry.SetCursorBaseSize(clamped);
        _registry.ReloadSystemCursors();

        // Force immediate live pixel scaling (16px..128px) for custom .cur/.ani files via LoadImageW + SetSystemCursor
        var currentPaths = _registry.ReadAllCursorValues();
        _registry.ApplyLiveScaledCursors(currentPaths, clamped);

        SaveActiveStateHint(currentActivePackId, clamped);
        return GetCurrentState();
    }

    private void SaveActiveStateHint(string? packId, int cursorSize)
    {
        var json = JsonSerializer.Serialize(new { activePackId = packId, cursorSize, updatedAt = DateTimeOffset.UtcNow }, JsonOpts);
        File.WriteAllText(_activeStateFilePath, json);
    }
}
