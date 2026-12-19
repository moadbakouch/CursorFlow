using System.Diagnostics;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CursorChanger.Core.Engine;
using CursorChanger.Core.Library;
using CursorChanger.Core.Models;
using CursorChanger.Core.Store;
using CursorChanger.Core.Studio;

namespace CursorChanger.App;

public sealed record PackDto(
    CursorPack Pack,
    IReadOnlyList<CursorPreviewData> Previews,
    int MappedRoleCount
);

public sealed record AppWindowSettings(
    bool MinimizeToTray,
    bool CloseToTray
);

public sealed class RpcDispatcher
{
    public static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly CursorLibraryManager _library;
    private readonly Win32CursorEngine _engine;
    private readonly StoreAggregator _store;
    private readonly Func<string, string?, Task<string?>> _openFilePickerAsync;
    private readonly Func<Task<string?>> _openFolderPickerAsync;
    private readonly Action<string, object> _emitEvent;
    private readonly Action _onLibraryOrStateChanged;
    private readonly Func<AppWindowSettings> _getWindowSettings;
    private readonly Func<AppWindowSettings, AppWindowSettings> _updateWindowSettings;
    private readonly Action _minimizeToTray;

    public RpcDispatcher(
        CursorLibraryManager library,
        Win32CursorEngine engine,
        StoreAggregator store,
        Func<string, string?, Task<string?>> openFilePickerAsync,
        Func<Task<string?>> openFolderPickerAsync,
        Action<string, object> emitEvent,
        Action onLibraryOrStateChanged,
        Func<AppWindowSettings> getWindowSettings,
        Func<AppWindowSettings, AppWindowSettings> updateWindowSettings,
        Action minimizeToTray)
    {
        _library = library;
        _engine = engine;
        _store = store;
        _openFilePickerAsync = openFilePickerAsync;
        _openFolderPickerAsync = openFolderPickerAsync;
        _emitEvent = emitEvent;
        _onLibraryOrStateChanged = onLibraryOrStateChanged;
        _getWindowSettings = getWindowSettings;
        _updateWindowSettings = updateWindowSettings;
        _minimizeToTray = minimizeToTray;
    }

    public async Task<string> HandleMessageAsync(string rawJson)
    {
        string? reqId = null;
        try
        {
            using var doc = JsonDocument.Parse(rawJson);
            var root = doc.RootElement;
            reqId = root.TryGetProperty("id", out var idProp) ? idProp.GetString() : null;
            var method = root.TryGetProperty("method", out var mProp) ? mProp.GetString() ?? "" : "";
            var @params = root.TryGetProperty("params", out var pProp) ? pProp : default;

            var result = await DispatchMethodAsync(method, @params);
            return JsonSerializer.Serialize(new { id = reqId, ok = true, result }, JsonOpts);
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { id = reqId, ok = false, error = ex.Message }, JsonOpts);
        }
    }

    private async Task<object?> DispatchMethodAsync(string method, JsonElement p)
    {
        switch (method)
        {
            case "app.init":
            {
                var packs = await Task.Run(BuildPackDtos);
                var state = _engine.GetCurrentState();
                var providers = _store.GetProviders().Select(x => new { id = x.Id, name = x.Name }).ToList();
                return new
                {
                    roles = CursorRoleCatalog.All,
                    packs,
                    state,
                    providers,
                    dataDir = _library.DataRootDirectory,
                    appSettings = _getWindowSettings()
                };
            }

            case "library.list":
            {
                return await Task.Run(BuildPackDtos);
            }

            case "library.inspectPack":
            {
                var packId = p.GetProperty("packId").GetString() ?? "";
                var pack = _library.GetPackById(packId)
                    ?? throw new KeyNotFoundException($"Pack '{packId}' not found.");
                var allPreviews = await Task.Run(() => _library.GetPackPreviews(pack, primaryRolesOnly: false));
                return new
                {
                    pack,
                    previews = allPreviews
                };
            }

            case "library.applyPack":
            {
                var packId = p.GetProperty("packId").GetString() ?? "";
                var pack = _library.GetPackById(packId)
                    ?? throw new KeyNotFoundException($"Pack '{packId}' not found.");
                var state = await Task.Run(() => _engine.ApplyPack(pack));
                _onLibraryOrStateChanged();
                return state;
            }

            case "library.toggleFavorite":
            {
                var packId = p.GetProperty("packId").GetString() ?? "";
                var updated = _library.ToggleFavorite(packId);
                _onLibraryOrStateChanged();
                return BuildSinglePackDto(updated);
            }

            case "library.deletePack":
            {
                var packId = p.GetProperty("packId").GetString() ?? "";
                var currentState = _engine.GetCurrentState();
                if (string.Equals(currentState.ActivePackId, packId, StringComparison.OrdinalIgnoreCase))
                {
                    currentState = await Task.Run(() => _engine.ResetToWindowsDefault());
                }
                _library.DeletePack(packId);
                _onLibraryOrStateChanged();
                var packs = await Task.Run(BuildPackDtos);
                return new { packs, state = currentState };
            }

            case "library.pickAndImportZip":
            {
                bool applyNow = p.ValueKind == JsonValueKind.Object &&
                                p.TryGetProperty("applyImmediately", out var ap) &&
                                ap.GetBoolean();

                var picked = await _openFilePickerAsync(
                    "Import Cursor Pack (.zip, .inf, .cur, .ani)",
                    "Cursor Packs & Files (*.zip;*.inf;*.cur;*.ani)|*.zip;*.inf;*.cur;*.ani|ZIP Archives (*.zip)|*.zip|All Files (*.*)|*.*");

                if (string.IsNullOrWhiteSpace(picked))
                    return new { cancelled = true };

                return await ImportPathInternalAsync(picked, applyNow);
            }

            case "library.pickAndImportFolder":
            {
                var pickedDir = await _openFolderPickerAsync();
                if (string.IsNullOrWhiteSpace(pickedDir))
                    return new { cancelled = true };

                return await ImportPathInternalAsync(pickedDir, applyImmediately: false);
            }

            case "library.importDroppedPath":
            {
                var droppedPath = p.GetProperty("path").GetString() ?? "";
                bool applyNow = p.TryGetProperty("applyImmediately", out var ap) && ap.GetBoolean();
                return await ImportPathInternalAsync(droppedPath, applyNow);
            }

            case "library.pickRoleOverride":
            {
                var packId = p.GetProperty("packId").GetString() ?? "";
                var roleStr = p.GetProperty("role").GetString() ?? "";
                var role = Enum.Parse<CursorRole>(roleStr, ignoreCase: true);

                var picked = await _openFilePickerAsync(
                    $"Choose custom cursor for {CursorRoleCatalog.GetMetadata(role).DisplayName}",
                    "Windows Cursor Files (*.cur;*.ani)|*.cur;*.ani");

                if (string.IsNullOrWhiteSpace(picked))
                    return new { cancelled = true };

                var updated = await Task.Run(() => _library.SetRoleOverride(packId, role, picked));
                var currentState = _engine.GetCurrentState();
                if (string.Equals(currentState.ActivePackId, updated.Id, StringComparison.OrdinalIgnoreCase))
                {
                    currentState = await Task.Run(() => _engine.ApplyPack(updated));
                }

                var allPreviews = await Task.Run(() => _library.GetPackPreviews(updated, primaryRolesOnly: false));
                return new
                {
                    cancelled = false,
                    pack = updated,
                    previews = allPreviews,
                    packDto = BuildSinglePackDto(updated),
                    state = currentState
                };
            }

            case "library.clearRoleOverride":
            {
                var packId = p.GetProperty("packId").GetString() ?? "";
                var roleStr = p.GetProperty("role").GetString() ?? "";
                var role = Enum.Parse<CursorRole>(roleStr, ignoreCase: true);

                var updated = await Task.Run(() => _library.SetRoleOverride(packId, role, null));
                var currentState = _engine.GetCurrentState();
                if (string.Equals(currentState.ActivePackId, updated.Id, StringComparison.OrdinalIgnoreCase))
                {
                    currentState = await Task.Run(() => _engine.ApplyPack(updated));
                }

                var allPreviews = await Task.Run(() => _library.GetPackPreviews(updated, primaryRolesOnly: false));
                return new
                {
                    pack = updated,
                    previews = allPreviews,
                    packDto = BuildSinglePackDto(updated),
                    state = currentState
                };
            }

            case "system.resetDefault":
            {
                var state = await Task.Run(() => _engine.ResetToWindowsDefault());
                _onLibraryOrStateChanged();
                return state;
            }

            case "system.restoreOriginal":
            {
                var state = await Task.Run(() => _engine.RestoreOriginalBackup());
                _onLibraryOrStateChanged();
                return state;
            }

            case "system.setCursorSize":
            {
                var size = p.GetProperty("size").GetInt32();
                var state = await Task.Run(() => _engine.SetCursorSize(size));
                return state;
            }

            case "system.openExternalUrl":
            {
                var url = p.GetProperty("url").GetString() ?? "";
                if (Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
                    (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp))
                {
                    Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
                }
                return new { opened = true };
            }

            case "system.openPacksFolder":
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_library.PacksRootDirectory}\"")
                {
                    UseShellExecute = true
                });
                return new { opened = true };
            }

            case "store.search":
            {
                var searchText = p.TryGetProperty("searchText", out var st) && st.ValueKind == JsonValueKind.String ? st.GetString() : null;
                var providerId = p.TryGetProperty("providerId", out var pid) && pid.ValueKind == JsonValueKind.String ? pid.GetString() : null;
                var category = p.TryGetProperty("category", out var cat) && cat.ValueKind == JsonValueKind.String ? cat.GetString() : null;
                var page = p.TryGetProperty("page", out var pg) && pg.ValueKind == JsonValueKind.Number ? pg.GetInt32() : 1;

                return await _store.SearchAsync(new StoreSearchQuery(searchText, providerId, category, page));
            }

            case "store.install":
            {
                var listingElem = p.GetProperty("listing");
                var listing = JsonSerializer.Deserialize<StoreListing>(listingElem.GetRawText(), JsonOpts)
                    ?? throw new InvalidOperationException("Invalid store listing payload.");
                bool applyImmediately = !p.TryGetProperty("applyImmediately", out var ap) || ap.GetBoolean();

                var progress = new Progress<StoreInstallProgress>(prog =>
                {
                    _emitEvent("store.progress", prog);
                });

                var (imported, state) = await _store.InstallFromStoreAsync(listing, applyImmediately, progress);
                _onLibraryOrStateChanged();

                var dtos = await Task.Run(BuildPackDtos);
                return new
                {
                    importedIds = imported.Select(x => x.Id).ToList(),
                    packs = dtos,
                    state
                };
            }

            case "recolor.preview":
            {
                var packId = p.GetProperty("packId").GetString() ?? "";
                var pack = _library.GetPackById(packId)
                    ?? throw new KeyNotFoundException($"Pack '{packId}' not found.");
                var opts = JsonSerializer.Deserialize<RecolorOptions>(p.GetProperty("options").GetRawText(), JsonOpts)
                    ?? throw new InvalidOperationException("Invalid recolor options.");
                bool allRoles = p.TryGetProperty("allRoles", out var ar) && ar.GetBoolean();
                var previews = await Task.Run(() => CursorRecolorEngine.PreviewRecoloredPack(pack, opts, primaryRolesOnly: !allRoles));
                return new { previews };
            }

            case "recolor.save":
            {
                var packId = p.GetProperty("packId").GetString() ?? "";
                var pack = _library.GetPackById(packId)
                    ?? throw new KeyNotFoundException($"Pack '{packId}' not found.");
                var opts = JsonSerializer.Deserialize<RecolorOptions>(p.GetProperty("options").GetRawText(), JsonOpts)
                    ?? throw new InvalidOperationException("Invalid recolor options.");
                var newName = p.TryGetProperty("newPackName", out var nn) && nn.ValueKind == JsonValueKind.String
                    ? nn.GetString() ?? $"{pack.Name} (Custom Color)"
                    : $"{pack.Name} (Custom Color)";
                bool applyNow = !p.TryGetProperty("applyImmediately", out var ap) || ap.GetBoolean();

                var created = await Task.Run(() => CursorRecolorEngine.CreateRecoloredPack(pack, opts, newName, _library.PacksRootDirectory));
                _library.RegisterPack(created);
                var state = applyNow ? await Task.Run(() => _engine.ApplyPack(created)) : _engine.GetCurrentState();
                _onLibraryOrStateChanged();
                var dtos = await Task.Run(BuildPackDtos);
                return new { pack = created, packs = dtos, state };
            }

            case "studio.preview":
            {
                var spec = JsonSerializer.Deserialize<StudioDesignSpec>(p.GetProperty("spec").GetRawText(), JsonOpts)
                    ?? throw new InvalidOperationException("Invalid studio design spec.");
                bool allRoles = p.TryGetProperty("allRoles", out var ar) && ar.GetBoolean();
                var previews = await Task.Run(() => CursorStudioEngine.PreviewDesign(spec, allRoles));
                return new { previews };
            }

            case "studio.createPack":
            {
                var spec = JsonSerializer.Deserialize<StudioDesignSpec>(p.GetProperty("spec").GetRawText(), JsonOpts)
                    ?? throw new InvalidOperationException("Invalid studio design spec.");
                bool applyNow = !p.TryGetProperty("applyImmediately", out var ap) || ap.GetBoolean();

                var created = await Task.Run(() => CursorStudioEngine.BuildAndSavePack(spec, _library.PacksRootDirectory));
                _library.RegisterPack(created);
                var state = applyNow ? await Task.Run(() => _engine.ApplyPack(created)) : _engine.GetCurrentState();
                _onLibraryOrStateChanged();
                var dtos = await Task.Run(BuildPackDtos);
                return new { pack = created, packs = dtos, state };
            }

            case "studio.loadRolePixels":
            {
                var packId = p.GetProperty("packId").GetString() ?? "";
                var role = Enum.Parse<CursorRole>(p.GetProperty("role").GetString() ?? "Arrow", ignoreCase: true);
                var pack = _library.GetPackById(packId)
                    ?? throw new KeyNotFoundException($"Pack '{packId}' not found.");
                var loaded = await Task.Run(() => CursorStudioEngine.LoadRolePixelsForEditor(pack, role, 32));
                return new
                {
                    width = loaded.Width,
                    height = loaded.Height,
                    hotspotX = loaded.HotspotX,
                    hotspotY = loaded.HotspotY,
                    rgbaBase64 = Convert.ToBase64String(loaded.Rgba),
                    packName = pack.Name
                };
            }

            case "studio.saveMultiPixelCursors":
            {
                var targetPackId = p.TryGetProperty("targetPackId", out var tp) && tp.ValueKind == JsonValueKind.String ? tp.GetString() : null;
                var newPackName = p.TryGetProperty("newPackName", out var nn) && nn.ValueKind == JsonValueKind.String ? nn.GetString() : null;
                bool applyNow = !p.TryGetProperty("applyImmediately", out var ap) || ap.GetBoolean();
                var rolesArr = p.GetProperty("roles");
                var editedList = new List<(CursorRole Role, int Width, int Height, ushort HotspotX, ushort HotspotY, byte[] Rgba)>();

                foreach (var item in rolesArr.EnumerateArray())
                {
                    var role = Enum.Parse<CursorRole>(item.GetProperty("role").GetString() ?? "Arrow", ignoreCase: true);
                    int w = item.GetProperty("width").GetInt32();
                    int h = item.GetProperty("height").GetInt32();
                    ushort hx = (ushort)item.GetProperty("hotspotX").GetInt32();
                    ushort hy = (ushort)item.GetProperty("hotspotY").GetInt32();
                    var rgba = Convert.FromBase64String(item.GetProperty("rgbaBase64").GetString() ?? "");
                    editedList.Add((role, w, h, hx, hy, rgba));
                }

                var updated = await Task.Run(() =>
                    CursorStudioEngine.SaveMultiRolePixelCursors(_library, targetPackId, newPackName, editedList));
                var state = applyNow ? await Task.Run(() => _engine.ApplyPack(updated)) : _engine.GetCurrentState();
                _onLibraryOrStateChanged();
                var dtos = await Task.Run(BuildPackDtos);
                return new { pack = updated, packs = dtos, state };
            }

            case "studio.savePixelCursor":
            {
                var targetPackId = p.TryGetProperty("targetPackId", out var tp) && tp.ValueKind == JsonValueKind.String ? tp.GetString() : null;
                var newPackName = p.TryGetProperty("newPackName", out var nn) && nn.ValueKind == JsonValueKind.String ? nn.GetString() : null;
                var role = Enum.Parse<CursorRole>(p.GetProperty("role").GetString() ?? "Arrow", ignoreCase: true);
                int width = p.GetProperty("width").GetInt32();
                int height = p.GetProperty("height").GetInt32();
                ushort hotX = (ushort)p.GetProperty("hotspotX").GetInt32();
                ushort hotY = (ushort)p.GetProperty("hotspotY").GetInt32();
                var rgba = Convert.FromBase64String(p.GetProperty("rgbaBase64").GetString() ?? "");
                bool applyNow = !p.TryGetProperty("applyImmediately", out var ap) || ap.GetBoolean();

                var updated = await Task.Run(() =>
                    CursorStudioEngine.SaveCustomPixelCursor(_library, targetPackId, newPackName, role, width, height, hotX, hotY, rgba));
                var state = applyNow ? await Task.Run(() => _engine.ApplyPack(updated)) : _engine.GetCurrentState();
                _onLibraryOrStateChanged();
                var dtos = await Task.Run(BuildPackDtos);
                return new { pack = updated, packs = dtos, state };
            }

            case "studio.assembleKit":
            {
                var kitName = p.GetProperty("kitName").GetString() ?? "My Custom Kit";
                var mapObj = p.GetProperty("roleMap");
                var roleMap = new Dictionary<CursorRole, string>();
                foreach (var prop in mapObj.EnumerateObject())
                {
                    if (Enum.TryParse<CursorRole>(prop.Name, ignoreCase: true, out var r) &&
                        prop.Value.ValueKind == JsonValueKind.String &&
                        !string.IsNullOrWhiteSpace(prop.Value.GetString()))
                    {
                        roleMap[r] = prop.Value.GetString()!;
                    }
                }
                bool applyNow = !p.TryGetProperty("applyImmediately", out var ap) || ap.GetBoolean();

                var created = await Task.Run(() => CursorStudioEngine.AssembleCustomKit(_library, kitName, roleMap));
                var state = applyNow ? await Task.Run(() => _engine.ApplyPack(created)) : _engine.GetCurrentState();
                _onLibraryOrStateChanged();
                var dtos = await Task.Run(BuildPackDtos);
                return new { pack = created, packs = dtos, state };
            }

            case "settings.update":
            {
                var next = JsonSerializer.Deserialize<AppWindowSettings>(p.GetRawText(), JsonOpts)
                    ?? _getWindowSettings();
                return _updateWindowSettings(next);
            }

            case "window.minimizeToTray":
            {
                _minimizeToTray();
                return new { minimized = true };
            }

            case "feedback.submit":
            {
                var category = p.TryGetProperty("category", out var c) && c.ValueKind == JsonValueKind.String
                    ? c.GetString() ?? "Suggestion"
                    : "Suggestion";
                var title = p.TryGetProperty("title", out var t) && t.ValueKind == JsonValueKind.String
                    ? (t.GetString() ?? "").Trim()
                    : "";
                var message = p.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String
                    ? (m.GetString() ?? "").Trim()
                    : "";
                bool includeDiag = !p.TryGetProperty("includeDiagnostics", out var d) || d.GetBoolean();

                if (string.IsNullOrWhiteSpace(message))
                    throw new InvalidOperationException("Please enter your feedback or suggestion before sending.");

                var issueTitle = string.IsNullOrWhiteSpace(title)
                    ? $"[{category}] User Feedback"
                    : $"[{category}] {title}";

                var sb = new StringBuilder();
                sb.AppendLine($"### Category: {category}");
                sb.AppendLine();
                sb.AppendLine(message);
                if (includeDiag)
                {
                    var st = _engine.GetCurrentState();
                    sb.AppendLine();
                    sb.AppendLine("---");
                    sb.AppendLine($"- **App Version**: `v0.1.2`");
                    sb.AppendLine($"- **OS**: `{Environment.OSVersion}`");
                    sb.AppendLine($"- **Active Scheme**: `{st.ActiveSchemeName}`");
                    sb.AppendLine($"- **Cursor Size**: `{st.CursorBaseSize}px`");
                }
                var body = sb.ToString();

                return await SubmitFeedbackAsync(category, issueTitle, body);
            }

            default:
                throw new NotSupportedException($"Unknown RPC method '{method}'.");
        }
    }

    private async Task<object> ImportPathInternalAsync(string path, bool applyImmediately)
    {
        var imported = await Task.Run(() => _library.ImportFromLocalPath(path));
        SystemCursorState state;
        if (applyImmediately && imported.Count > 0)
        {
            state = await Task.Run(() => _engine.ApplyPack(imported[0]));
        }
        else
        {
            state = _engine.GetCurrentState();
        }

        _onLibraryOrStateChanged();
        var packs = await Task.Run(BuildPackDtos);
        return new
        {
            cancelled = false,
            importedIds = imported.Select(x => x.Id).ToList(),
            packs,
            state
        };
    }

    private IReadOnlyList<PackDto> BuildPackDtos()
    {
        return _library.GetAllPacks()
            .Select(BuildSinglePackDto)
            .ToList();
    }

    private PackDto BuildSinglePackDto(CursorPack pack)
    {
        var previews = _library.GetPackPreviews(pack, primaryRolesOnly: true);
        int mappedCount = CursorRoleCatalog.All.Count(m => pack.GetResolvedFilePath(m.Role) is not null);
        return new PackDto(pack, previews, mappedCount);
    }

    private const string PrivateFeedbackRepo = "moadbakouch/CursorFlow-Feedback";
    private const string PublicFallbackRepo = "moadbakouch/CursorFlow";
    // Optional: set to your deployed Cloudflare Worker URL (see docs/feedback-relay-worker.js)
    // so public users can also post directly to your private repo without exposing any GitHub token.
    private const string FeedbackRelayEndpoint = "";

    private static async Task<object> SubmitFeedbackAsync(string category, string title, string body)
    {
        var relayUrl = Environment.GetEnvironmentVariable("CURSORFLOW_FEEDBACK_URL");
        if (string.IsNullOrWhiteSpace(relayUrl))
            relayUrl = FeedbackRelayEndpoint;

        // 1. Direct POST to private feedback relay (if configured)
        if (!string.IsNullOrWhiteSpace(relayUrl) &&
            Uri.TryCreate(relayUrl, UriKind.Absolute, out var relayUri) &&
            relayUri.Scheme == Uri.UriSchemeHttps)
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            var payload = JsonSerializer.Serialize(new { category, title, body }, JsonOpts);
            using var content = new StringContent(payload, Encoding.UTF8, "application/json");
            using var resp = await http.PostAsync(relayUri, content);
            if (resp.IsSuccessStatusCode)
            {
                return new { mode = "private-relay", message = "Sent privately to CursorFlow Feedback!" };
            }
        }

        // 2. Direct private GitHub Issue via authenticated local gh CLI (for private inbox repo)
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "gh",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("issue");
            psi.ArgumentList.Add("create");
            psi.ArgumentList.Add("--repo");
            psi.ArgumentList.Add(PrivateFeedbackRepo);
            psi.ArgumentList.Add("--title");
            psi.ArgumentList.Add(title);
            psi.ArgumentList.Add("--body");
            psi.ArgumentList.Add(body);

            using var proc = Process.Start(psi);
            if (proc is not null)
            {
                var stdout = await proc.StandardOutput.ReadToEndAsync();
                await proc.WaitForExitAsync();
                if (proc.ExitCode == 0)
                {
                    return new
                    {
                        mode = "private-github",
                        url = stdout.Trim(),
                        message = "Sent directly to private GitHub Feedback inbox!"
                    };
                }
            }
        }
        catch
        {
            // Fall through to pre-filled GitHub issue form
        }

        // 3. Zero-setup fallback: open pre-filled GitHub issue form in browser
        var fallbackUrl = $"https://github.com/{PublicFallbackRepo}/issues/new?title={Uri.EscapeDataString(title)}&body={Uri.EscapeDataString(body)}";
        Process.Start(new ProcessStartInfo(fallbackUrl) { UseShellExecute = true });
        return new
        {
            mode = "browser",
            url = fallbackUrl,
            message = "Opened pre-filled GitHub Feedback form in your browser."
        };
    }
}
