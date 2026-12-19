# CursorFlow

A fast, lightweight Windows 10/11 desktop app to switch **all 17 system cursor states** in one press, customize sizes and colors live, design or mix-and-match your own cursor packs, and download animated & anime cursor packs directly from an in-app Store.

## Features

- **One-Press Full Suite Switching**: Applies all 17 Windows cursor roles (`Arrow`, `Hand/Hover`, `IBeam/Text`, `Wait`, `AppStarting`, `Help`, `Crosshair`, `NWPen`, `No`, `SizeNS`, `SizeWE`, `SizeNWSE`, `SizeNESW`, `SizeAll`, `UpArrow`, `Pin`, `Person`) instantly using standard per-user registry keys (`HKCU\Control Panel\Cursors`) and Win32 APIs — **no Administrator privileges required**.
- **In-App Cursor Store**: Browse, search, and one-press **Install & Use** packs from:
  - **Featured Open-Source Releases** (*Bibata*, *macOS*, *BreezeX*, *GoogleDot*, *Hatsune Miku*, *Neco-Arc*)
  - **Pling / OpenDesktop** (live animated anime, VTuber, gaming & aesthetic packs with live GIF/PNG previews)
  - **RealWorld Open Cursor Library** (`rw-designer.com`)
- **Universal Format Engine**: Automatically handles `.zip`, `.tar.gz`, `.tar`, `.inf`, `.crs`, direct `.cur`/`.ani` files, and auto-converts static & animated Linux `Xcur` themes into native Windows `.cur` and `.ani` files.
- **Live Cursor Size Slider (`16px` – `128px`)**: Real-time system cursor scaling across all custom `.cur` and `.ani` packs.
- **Universal Color Changer**: Recolor any installed or downloaded `.cur`/`.ani` pack via Duotone Fill+Outline tinting or HSL shifts while preserving hotspots and animation timings.
- **Cursor Studio**:
  - **Suite Designer**: Procedurally generate a complete 17-role animated suite from 6 pointer shapes and 4 spinner animations.
  - **32×32 Pixel & Hotspot Editor**: Draw custom cursors pixel-by-pixel with live hover testing and exact hotspot placement.
  - **Mix-and-Match Kit Picker**: Combine individual cursor roles from any packs in your library.
- **Safety & Recovery**: Automatic first-run backup of your original cursors, 1-click **Reset Windows Default**, and **Minimize to System Tray**.

## Download & Run (v0.1.0)

1. Download `CursorFlow-v0.1.0-win-x64.zip` from the [Releases](../../releases) page.
2. Extract the folder anywhere and run `CursorFlow.exe`.
3. **Requirements**: Windows 10 or Windows 11 (x64) with [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) and Microsoft Edge WebView2 Runtime (pre-installed on Windows 11).

### Note on Windows SmartScreen

Because v0.1.0 is an open-source community release without a paid EV code-signing certificate, Windows SmartScreen may show an *"Unrecognized app"* prompt on first run.
- `CursorFlow.exe` runs strictly as `asInvoker` (no UAC/Admin prompt), uses a standard uncompressed multi-file .NET build (no packers or obfuscators), and only extracts allowlisted cursor/image/scheme extensions.
- You can verify the download against `SHA256SUMS.txt` on the Release page or build directly from source below.

## Build From Source

```powershell
# 1. Install and build the React + TypeScript UI
npm --prefix src/CursorChanger.Ui install
npm --prefix src/CursorChanger.Ui run build

# 2. Run unit tests
dotnet test

# 3. Run the app
dotnet run --project src/CursorChanger.App
```

## License

MIT — see [LICENSE](LICENSE).
