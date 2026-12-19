using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace CursorChanger.Core.Engine;

public interface IRegistryAdapter
{
    string GetCurrentSchemeName();
    int GetSchemeSource();
    int GetCursorBaseSize();
    Dictionary<string, string> ReadAllCursorValues();
    Dictionary<string, string> ReadSystemDefaultCursorValues();

    void WriteCursorScheme(
        string schemeName,
        int schemeSource,
        IReadOnlyDictionary<string, string> rolePaths,
        string? schemeRegistrationLine = null);

    void SetCursorBaseSize(int size);
    void ApplyLiveScaledCursors(IReadOnlyDictionary<string, string> rolePaths, int targetSize);
    void ReloadSystemCursors();
}

public sealed partial class WindowsRegistryAdapter : IRegistryAdapter
{
    private const string HkcuCursorsPath = @"Control Panel\Cursors";
    private const string HkcuSchemesPath = @"Control Panel\Cursors\Schemes";
    private const string HkcuAccessibilityPath = @"Software\Microsoft\Accessibility";
    private const string HklmDefaultCursorsPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Control Panel\Cursors\Default";

    private const uint SPI_SETCURSORS = 0x0057;
    private const uint SPI_SETCURSORBASESIZE = 0x2029;
    private const uint SPIF_UPDATEINIFILE = 0x01;
    private const uint SPIF_SENDCHANGE = 0x02;

    private const uint IMAGE_CURSOR = 2;
    private const uint LR_LOADFROMFILE = 0x00000010;
    private const uint LR_DEFAULTCOLOR = 0x00000000;

    private static readonly Dictionary<string, uint> RegistryNameToOcrId = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Arrow"] = 32512,        // OCR_NORMAL
        ["IBeam"] = 32513,        // OCR_IBEAM
        ["Wait"] = 32514,         // OCR_WAIT
        ["Crosshair"] = 32515,    // OCR_CROSS
        ["UpArrow"] = 32516,      // OCR_UP
        ["SizeNWSE"] = 32642,     // OCR_SIZENWSE
        ["SizeNESW"] = 32643,     // OCR_SIZENESW
        ["SizeWE"] = 32644,       // OCR_SIZEWE
        ["SizeNS"] = 32645,       // OCR_SIZENS
        ["SizeAll"] = 32646,      // OCR_SIZEALL
        ["No"] = 32648,           // OCR_NO
        ["Hand"] = 32649,         // OCR_HAND
        ["AppStarting"] = 32650,  // OCR_APPSTARTING
        ["Help"] = 32651          // OCR_HELP
    };

    [LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SystemParametersInfoW(
        uint uiAction,
        uint uiParam,
        IntPtr pvParam,
        uint fWinIni);

    [LibraryImport("user32.dll", EntryPoint = "LoadImageW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr LoadImageW(
        IntPtr hInst,
        string name,
        uint type,
        int cx,
        int cy,
        uint fuLoad);

    [LibraryImport("user32.dll", EntryPoint = "SetSystemCursor", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetSystemCursor(
        IntPtr hcur,
        uint id);

    [LibraryImport("user32.dll", EntryPoint = "DestroyCursor", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyCursor(IntPtr hCursor);

    public string GetCurrentSchemeName()
    {
        using var key = Registry.CurrentUser.OpenSubKey(HkcuCursorsPath, writable: false);
        var val = key?.GetValue(null)?.ToString();
        if (string.IsNullOrWhiteSpace(val) || val.StartsWith("@main.cpl", StringComparison.OrdinalIgnoreCase))
            return "Windows Default";
        return val;
    }

    public int GetSchemeSource()
    {
        using var key = Registry.CurrentUser.OpenSubKey(HkcuCursorsPath, writable: false);
        return key?.GetValue("Scheme Source") is int s ? s : 2;
    }

    public int GetCursorBaseSize()
    {
        using var key = Registry.CurrentUser.OpenSubKey(HkcuCursorsPath, writable: false);
        if (key?.GetValue("CursorBaseSize") is int size && size >= 16 && size <= 256)
            return size;
        return 32;
    }

    public Dictionary<string, string> ReadAllCursorValues()
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        using var key = Registry.CurrentUser.OpenSubKey(HkcuCursorsPath, writable: false);
        if (key is null)
            return result;

        foreach (var valueName in key.GetValueNames())
        {
            if (string.IsNullOrEmpty(valueName) ||
                valueName.Equals("Scheme Source", StringComparison.OrdinalIgnoreCase) ||
                valueName.Equals("CursorBaseSize", StringComparison.OrdinalIgnoreCase) ||
                valueName.Equals("GestureVisualization", StringComparison.OrdinalIgnoreCase) ||
                valueName.Equals("ContactVisualization", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var raw = key.GetValue(valueName)?.ToString() ?? string.Empty;
            result[valueName] = Environment.ExpandEnvironmentVariables(raw);
        }

        return result;
    }

    public Dictionary<string, string> ReadSystemDefaultCursorValues()
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        using var key = Registry.LocalMachine.OpenSubKey(HklmDefaultCursorsPath, writable: false);
        if (key is not null)
        {
            foreach (var valueName in key.GetValueNames())
            {
                if (string.IsNullOrEmpty(valueName) ||
                    valueName.Equals("Scheme Source", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var raw = key.GetValue(valueName)?.ToString() ?? string.Empty;
                result[valueName] = Environment.ExpandEnvironmentVariables(raw);
            }
        }

        // Fallback if HKLM Default key is unavailable
        if (result.Count == 0)
        {
            var winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            var curDir = Path.Combine(winDir, "cursors");
            result["Arrow"] = Path.Combine(curDir, "aero_arrow.cur");
            result["Help"] = Path.Combine(curDir, "aero_helpsel.cur");
            result["AppStarting"] = Path.Combine(curDir, "aero_working.ani");
            result["Wait"] = Path.Combine(curDir, "aero_busy.ani");
            result["Crosshair"] = "";
            result["IBeam"] = "";
            result["NWPen"] = Path.Combine(curDir, "aero_pen.cur");
            result["No"] = Path.Combine(curDir, "aero_unavail.cur");
            result["SizeNS"] = Path.Combine(curDir, "aero_ns.cur");
            result["SizeWE"] = Path.Combine(curDir, "aero_ew.cur");
            result["SizeNWSE"] = Path.Combine(curDir, "aero_nwse.cur");
            result["SizeNESW"] = Path.Combine(curDir, "aero_nesw.cur");
            result["SizeAll"] = Path.Combine(curDir, "aero_move.cur");
            result["UpArrow"] = Path.Combine(curDir, "aero_up.cur");
            result["Hand"] = Path.Combine(curDir, "aero_link.cur");
            result["Pin"] = Path.Combine(curDir, "aero_pin.cur");
            result["Person"] = Path.Combine(curDir, "aero_person.cur");
        }

        return result;
    }

    public void WriteCursorScheme(
        string schemeName,
        int schemeSource,
        IReadOnlyDictionary<string, string> rolePaths,
        string? schemeRegistrationLine = null)
    {
        using var key = Registry.CurrentUser.CreateSubKey(HkcuCursorsPath, writable: true);
        key.SetValue(null, schemeName, RegistryValueKind.String);
        key.SetValue("Scheme Source", schemeSource, RegistryValueKind.DWord);

        foreach (var (regName, filePath) in rolePaths)
        {
            key.SetValue(regName, filePath ?? string.Empty, RegistryValueKind.ExpandString);
        }

        if (!string.IsNullOrWhiteSpace(schemeRegistrationLine) &&
            !string.IsNullOrWhiteSpace(schemeName) &&
            !schemeName.StartsWith("@main.cpl", StringComparison.OrdinalIgnoreCase))
        {
            using var schemesKey = Registry.CurrentUser.CreateSubKey(HkcuSchemesPath, writable: true);
            schemesKey.SetValue(schemeName, schemeRegistrationLine, RegistryValueKind.ExpandString);
        }
    }

    public void SetCursorBaseSize(int size)
    {
        var clamped = Math.Clamp(size, 16, 128);
        int regBaseSize = Math.Max(32, clamped);

        using (var key = Registry.CurrentUser.CreateSubKey(HkcuCursorsPath, writable: true))
        {
            key.SetValue("CursorBaseSize", regBaseSize, RegistryValueKind.DWord);
        }

        try
        {
            int accessibilityStep = Math.Clamp((int)Math.Round((regBaseSize - 16.0) / 16.0), 1, 15);
            using var accKey = Registry.CurrentUser.CreateSubKey(HkcuAccessibilityPath, writable: true);
            accKey.SetValue("CursorSize", accessibilityStep, RegistryValueKind.DWord);
        }
        catch
        {
            // Optional sync
        }

        SystemParametersInfoW(SPI_SETCURSORBASESIZE, 0, (IntPtr)regBaseSize, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
    }

    public void ApplyLiveScaledCursors(IReadOnlyDictionary<string, string> rolePaths, int targetSize)
    {
        var clamped = Math.Clamp(targetSize, 16, 128);
        foreach (var (regName, ocrId) in RegistryNameToOcrId)
        {
            if (!rolePaths.TryGetValue(regName, out var path) || string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                continue;

            var hCursor = LoadImageW(IntPtr.Zero, path, IMAGE_CURSOR, clamped, clamped, LR_LOADFROMFILE | LR_DEFAULTCOLOR);
            if (hCursor != IntPtr.Zero)
            {
                if (!SetSystemCursor(hCursor, ocrId))
                {
                    DestroyCursor(hCursor);
                }
            }
        }
    }

    public void ReloadSystemCursors()
    {
        SystemParametersInfoW(SPI_SETCURSORS, 0, IntPtr.Zero, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
    }
}
