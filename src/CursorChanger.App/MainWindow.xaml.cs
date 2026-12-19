using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using CursorChanger.Core.Engine;
using CursorChanger.Core.Library;
using CursorChanger.Core.Store;
using Microsoft.Web.WebView2.Core;
using Forms = System.Windows.Forms;

namespace CursorChanger.App;

public partial class MainWindow : Window
{
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private readonly HttpClient _httpClient;
    private readonly CursorLibraryManager _library;
    private readonly Win32CursorEngine _engine;
    private readonly StoreAggregator _store;
    private readonly RpcDispatcher _rpc;
    private readonly string _settingsPath;

    private AppWindowSettings _windowSettings;
    private Forms.NotifyIcon? _trayIcon;
    private Icon? _loadedAppIcon;
    private bool _isExplicitQuit;
    private bool _shownTrayTipOnce;
    private bool _isRestoringFromTray;

    public MainWindow()
    {
        InitializeComponent();

        var appDataRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CursorFlow");

        Directory.CreateDirectory(appDataRoot);
        _settingsPath = Path.Combine(appDataRoot, "window-settings.json");
        _windowSettings = LoadWindowSettings();

        ApplyWindowIcon();

        _httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(45)
        };
        _library = new CursorLibraryManager(appDataRoot);
        _engine = new Win32CursorEngine(new WindowsRegistryAdapter(), appDataRoot);
        _engine.EnsureInitialBackup();
        _store = new StoreAggregator(_httpClient, _library, _engine);

        _rpc = new RpcDispatcher(
            library: _library,
            engine: _engine,
            store: _store,
            openFilePickerAsync: PickFileOnUiThreadAsync,
            openFolderPickerAsync: PickFolderOnUiThreadAsync,
            emitEvent: EmitEventToWebView,
            onLibraryOrStateChanged: RefreshTrayMenuSafe,
            getWindowSettings: () => _windowSettings,
            updateWindowSettings: UpdateWindowSettings,
            minimizeToTray: () => Dispatcher.InvokeAsync(HideToSystemTray));

        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
        StateChanged += OnStateChanged;
        Closing += OnWindowClosing;
        Closed += OnClosed;

        InitializeTrayIcon();
    }

    private string? FindIconFilePath()
    {
        var p1 = Path.Combine(AppContext.BaseDirectory, "Assets", "cursorflow.ico");
        if (File.Exists(p1)) return p1;
        var p2 = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Assets", "cursorflow.ico"));
        if (File.Exists(p2)) return p2;
        return null;
    }

    private void ApplyWindowIcon()
    {
        try
        {
            var icoPath = FindIconFilePath();
            if (icoPath is not null)
            {
                Icon = BitmapFrame.Create(new Uri(icoPath, UriKind.Absolute));
                _loadedAppIcon = new Icon(icoPath);
            }
        }
        catch
        {
            // Fallback to default icon
        }
    }

    private AppWindowSettings LoadWindowSettings()
    {
        try
        {
            if (File.Exists(_settingsPath))
            {
                var parsed = JsonSerializer.Deserialize<AppWindowSettings>(File.ReadAllText(_settingsPath), RpcDispatcher.JsonOpts);
                if (parsed is not null)
                    return parsed;
            }
        }
        catch
        {
            // Ignore malformed settings file
        }
        return new AppWindowSettings(MinimizeToTray: true, CloseToTray: false);
    }

    private AppWindowSettings UpdateWindowSettings(AppWindowSettings next)
    {
        _windowSettings = next;
        try
        {
            File.WriteAllText(_settingsPath, JsonSerializer.Serialize(_windowSettings, RpcDispatcher.JsonOpts));
        }
        catch
        {
            // Ignore write error
        }
        return _windowSettings;
    }

    private void OnStateChanged(object? sender, EventArgs e)
    {
        if (!_isRestoringFromTray && WindowState == WindowState.Minimized && _windowSettings.MinimizeToTray)
        {
            HideToSystemTray();
        }
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (!_isExplicitQuit && _windowSettings.CloseToTray)
        {
            e.Cancel = true;
            HideToSystemTray();
        }
    }

    private void HideToSystemTray()
    {
        Hide();
        if (_trayIcon is not null && !_shownTrayTipOnce)
        {
            _shownTrayTipOnce = true;
            _trayIcon.ShowBalloonTip(
                2200,
                "CursorFlow minimized to tray",
                "Right-click the CursorFlow tray icon to switch cursors or double-click to reopen.",
                Forms.ToolTipIcon.None);
        }
    }

    private void RestoreFromTray()
    {
        _isRestoringFromTray = true;
        try
        {
            Show();
            if (WindowState == WindowState.Minimized)
                WindowState = WindowState.Normal;
            Activate();
        }
        finally
        {
            _isRestoringFromTray = false;
        }
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        int useDark = 1;
        DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref useDark, sizeof(int));
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            var webViewDataDir = Path.Combine(_library.DataRootDirectory, "webview2-cache");
            var env = await CoreWebView2Environment.CreateAsync(null, webViewDataDir);
            await Browser.EnsureCoreWebView2Async(env);

            Browser.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            Browser.CoreWebView2.Settings.IsStatusBarEnabled = false;
            Browser.CoreWebView2.Settings.AreDevToolsEnabled = true;

            Browser.CoreWebView2.WebMessageReceived += OnWebMessageReceived;

            var wwwroot = Path.Combine(AppContext.BaseDirectory, "wwwroot");
            if (!Directory.Exists(wwwroot))
            {
                var candidate = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "wwwroot"));
                if (Directory.Exists(candidate))
                    wwwroot = candidate;
            }

            Directory.CreateDirectory(wwwroot);
            Browser.CoreWebView2.SetVirtualHostNameToFolderMapping(
                "cursorflow.local",
                wwwroot,
                CoreWebView2HostResourceAccessKind.Allow);

            Browser.CoreWebView2.Navigate("https://cursorflow.local/index.html");
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(
                $"Failed to initialize WebView2 runtime:\n{ex.Message}",
                "CursorFlow Startup Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private async void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        var rawJson = e.WebMessageAsJson;
        if (rawJson.StartsWith('"'))
        {
            rawJson = JsonSerializer.Deserialize<string>(rawJson) ?? rawJson;
        }

        var responseJson = await _rpc.HandleMessageAsync(rawJson);
        if (Browser.CoreWebView2 is not null)
        {
            Browser.CoreWebView2.PostWebMessageAsJson(responseJson);
        }
    }

    private void EmitEventToWebView(string eventName, object payload)
    {
        Dispatcher.InvokeAsync(() =>
        {
            if (Browser.CoreWebView2 is null)
                return;

            var msg = JsonSerializer.Serialize(new
            {
                type = "event",
                @event = eventName,
                data = payload
            }, RpcDispatcher.JsonOpts);

            Browser.CoreWebView2.PostWebMessageAsJson(msg);
        });
    }

    private Task<string?> PickFileOnUiThreadAsync(string title, string? filter)
    {
        return Dispatcher.InvokeAsync(() =>
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = title,
                Filter = filter ?? "All Files (*.*)|*.*",
                CheckFileExists = true
            };
            return dlg.ShowDialog(this) == true ? dlg.FileName : null;
        }).Task;
    }

    private Task<string?> PickFolderOnUiThreadAsync()
    {
        return Dispatcher.InvokeAsync(() =>
        {
            using var dlg = new Forms.FolderBrowserDialog
            {
                Description = "Select a folder containing .cur / .ani cursor files",
                UseDescriptionForTitle = true,
                ShowNewFolderButton = false
            };
            return dlg.ShowDialog() == Forms.DialogResult.OK ? dlg.SelectedPath : null;
        }).Task;
    }

    private void Window_DragOver(object sender, System.Windows.DragEventArgs e)
    {
        if (e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
        {
            e.Effects = System.Windows.DragDropEffects.Copy;
            e.Handled = true;
        }
    }

    private async void Window_Drop(object sender, System.Windows.DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
            return;

        if (e.Data.GetData(System.Windows.DataFormats.FileDrop) is not string[] files || files.Length == 0)
            return;

        e.Handled = true;
        foreach (var path in files)
        {
            try
            {
                var imported = await Task.Run(() => _library.ImportFromLocalPath(path));
                RefreshTrayMenuSafe();
                EmitEventToWebView("library.imported", new
                {
                    count = imported.Count,
                    firstPackName = imported.FirstOrDefault()?.Name ?? Path.GetFileName(path)
                });
            }
            catch (Exception ex)
            {
                EmitEventToWebView("app.toast", new { kind = "error", message = $"Import failed: {ex.Message}" });
            }
        }
    }

    private void InitializeTrayIcon()
    {
        _trayIcon = new Forms.NotifyIcon
        {
            Text = "CursorFlow Studio",
            Icon = _loadedAppIcon ?? SystemIcons.Application,
            Visible = true
        };
        _trayIcon.DoubleClick += (_, _) => RestoreFromTray();

        RefreshTrayMenu();
    }

    private void RefreshTrayMenuSafe()
    {
        Dispatcher.InvokeAsync(RefreshTrayMenu);
    }

    private void RefreshTrayMenu()
    {
        if (_trayIcon is null)
            return;

        var menu = new Forms.ContextMenuStrip();
        var openItem = new Forms.ToolStripMenuItem("Open CursorFlow");
        openItem.Font = new Font(openItem.Font, System.Drawing.FontStyle.Bold);
        openItem.Click += (_, _) => RestoreFromTray();
        menu.Items.Add(openItem);
        menu.Items.Add(new Forms.ToolStripSeparator());

        var state = _engine.GetCurrentState();
        foreach (var pack in _library.GetAllPacks().Take(10))
        {
            var item = new Forms.ToolStripMenuItem(pack.IsFavorite ? $"★ {pack.Name}" : pack.Name)
            {
                Checked = string.Equals(state.ActivePackId, pack.Id, StringComparison.OrdinalIgnoreCase)
            };
            var captured = pack;
            item.Click += (_, _) =>
            {
                var newState = _engine.ApplyPack(captured);
                RefreshTrayMenu();
                EmitEventToWebView("system.stateChanged", newState);
            };
            menu.Items.Add(item);
        }

        menu.Items.Add(new Forms.ToolStripSeparator());

        var resetItem = new Forms.ToolStripMenuItem("Reset to Windows Default");
        resetItem.Click += (_, _) =>
        {
            var newState = _engine.ResetToWindowsDefault();
            RefreshTrayMenu();
            EmitEventToWebView("system.stateChanged", newState);
        };
        menu.Items.Add(resetItem);

        var quitItem = new Forms.ToolStripMenuItem("Quit CursorFlow");
        quitItem.Click += (_, _) =>
        {
            _isExplicitQuit = true;
            Close();
        };
        menu.Items.Add(quitItem);

        _trayIcon.ContextMenuStrip = menu;
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        if (_trayIcon is not null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }
        _loadedAppIcon?.Dispose();
        _httpClient.Dispose();
    }
}
