using System.Text.Json.Serialization;

namespace CursorChanger.Core.Models;

/// <summary>
/// Represents all 17 Windows system cursor roles in HKCU\Control Panel\Cursors.
/// The first 15 roles are ordered in the exact sequence used by Windows Scheme.Cur (.inf) and Schemes registry entries.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum CursorRole
{
    Arrow = 0,        // Normal Select
    Help = 1,         // Help Select
    AppStarting = 2,  // Working in Background
    Wait = 3,         // Busy
    Crosshair = 4,    // Precision Select
    IBeam = 5,        // Text Select
    NWPen = 6,        // Handwriting
    No = 7,           // Unavailable
    SizeNS = 8,       // Vertical Resize
    SizeWE = 9,       // Horizontal Resize
    SizeNWSE = 10,    // Diagonal Resize 1
    SizeNESW = 11,    // Diagonal Resize 2
    SizeAll = 12,     // Move
    UpArrow = 13,     // Alternate Select
    Hand = 14,        // Link Select (Hover)
    Pin = 15,         // Location Select (Win10/11)
    Person = 16       // Person Select (Win10/11)
}

public sealed record CursorRoleMetadata(
    CursorRole Role,
    string RegistryName,
    string DisplayName,
    string ShortLabel,
    string Description,
    int? SchemeOrderIndex,
    bool IsPrimaryPreview
);

public static class CursorRoleCatalog
{
    public static readonly IReadOnlyList<CursorRoleMetadata> All =
    [
        new(CursorRole.Arrow, "Arrow", "Normal Select", "Normal", "Primary pointer for general navigation and clicking", 0, true),
        new(CursorRole.Hand, "Hand", "Link Select (Hover)", "Hover / Link", "Shown when hovering over links, buttons, and interactive items", 14, true),
        new(CursorRole.IBeam, "IBeam", "Text Select", "Text", "Shown when hovering or editing selectable text", 5, true),
        new(CursorRole.Wait, "Wait", "Busy", "Busy", "Shown when an application is blocked or loading", 3, true),
        new(CursorRole.AppStarting, "AppStarting", "Working in Background", "Working", "Shown when a task runs while you can still click", 2, false),
        new(CursorRole.Help, "Help", "Help Select", "Help", "Contextual help and info pointer", 1, false),
        new(CursorRole.Crosshair, "Crosshair", "Precision Select", "Precision", "Crosshair used in graphics, screenshot, and selection tools", 4, false),
        new(CursorRole.NWPen, "NWPen", "Handwriting", "Pen", "Pen/stylus handwriting input cursor", 6, false),
        new(CursorRole.No, "No", "Unavailable", "Unavailable", "Shown over disabled drop zones or forbidden actions", 7, false),
        new(CursorRole.SizeNS, "SizeNS", "Vertical Resize", "Resize N-S", "Top and bottom window edge resize", 8, false),
        new(CursorRole.SizeWE, "SizeWE", "Horizontal Resize", "Resize W-E", "Left and right window edge resize", 9, false),
        new(CursorRole.SizeNWSE, "SizeNWSE", "Diagonal Resize 1", "Resize NW-SE", "Top-left and bottom-right corner resize", 10, false),
        new(CursorRole.SizeNESW, "SizeNESW", "Diagonal Resize 2", "Resize NE-SW", "Top-right and bottom-left corner resize", 11, false),
        new(CursorRole.SizeAll, "SizeAll", "Move", "Move", "Four-way move and drag handle cursor", 12, false),
        new(CursorRole.UpArrow, "UpArrow", "Alternate Select", "Alternate", "Upward alternate selection arrow", 13, false),
        new(CursorRole.Pin, "Pin", "Location Select", "Pin", "Map and location pin selection cursor", null, false),
        new(CursorRole.Person, "Person", "Person Select", "Person", "Contact and person selection cursor", null, false),
    ];

    /// <summary>
    /// Standard 15 roles in exact Windows Control Panel\Cursors\Schemes comma-separated order.
    /// </summary>
    public static readonly IReadOnlyList<CursorRole> StandardSchemeOrder =
    [
        CursorRole.Arrow,
        CursorRole.Help,
        CursorRole.AppStarting,
        CursorRole.Wait,
        CursorRole.Crosshair,
        CursorRole.IBeam,
        CursorRole.NWPen,
        CursorRole.No,
        CursorRole.SizeNS,
        CursorRole.SizeWE,
        CursorRole.SizeNWSE,
        CursorRole.SizeNESW,
        CursorRole.SizeAll,
        CursorRole.UpArrow,
        CursorRole.Hand
    ];

    private static readonly Dictionary<CursorRole, CursorRoleMetadata> ByRole =
        All.ToDictionary(m => m.Role);

    private static readonly Dictionary<string, CursorRole> ByRegistryName =
        All.ToDictionary(m => m.RegistryName, m => m.Role, StringComparer.OrdinalIgnoreCase);

    public static CursorRoleMetadata GetMetadata(CursorRole role) => ByRole[role];

    public static bool TryFromRegistryName(string name, out CursorRole role) =>
        ByRegistryName.TryGetValue(name, out role);
}
