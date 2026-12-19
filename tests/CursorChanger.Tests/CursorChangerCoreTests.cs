using System.IO.Compression;
using System.Net;
using System.Text;
using CursorChanger.Core.Engine;
using CursorChanger.Core.Library;
using CursorChanger.Core.Models;
using CursorChanger.Core.Parsing;
using CursorChanger.Core.Store;
using CursorChanger.Core.Studio;

namespace CursorChanger.Tests;

public sealed class CursorChangerCoreTests : IDisposable
{
    private readonly string _tempRoot;

    public CursorChangerCoreTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"CursorFlowTests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
                Directory.Delete(_tempRoot, recursive: true);
        }
        catch
        {
            // Ignore temp cleanup
        }
    }

    [Fact]
    public void InfSchemeParser_MapsBibataStyleSchemeRegAndDisambiguatesHandVsLink()
    {
        var packDir = Path.Combine(_tempRoot, "bibata-sample");
        Directory.CreateDirectory(packDir);

        string[] files =
        [
            "Pointer.cur", "Help.cur", "Work.ani", "Busy.ani", "Cross.cur",
            "Text.cur", "Handwriting.cur", "Unavailable.cur", "Vert.cur", "Horz.cur",
            "Dgn1.cur", "Dgn2.cur", "Move.cur", "Alternate.cur", "Link.cur",
            "Pin.cur", "Person.cur"
        ];
        foreach (var f in files)
            File.WriteAllBytes(Path.Combine(packDir, f), [0, 0, 2, 0]);

        const string inf = """
            [Version]
            signature="$CHICAGO$"

            [DefaultInstall]
            CopyFiles = Scheme.Cur
            AddReg    = Scheme.Reg

            [Scheme.Reg]
            HKCU,"Control Panel\Cursors\Schemes","%SCHEME_NAME%",0x00020000,"%10%\%CUR_DIR%\%pointer%,%10%\%CUR_DIR%\%help%,%10%\%CUR_DIR%\%work%,%10%\%CUR_DIR%\%busy%,%10%\%CUR_DIR%\%cross%,%10%\%CUR_DIR%\%text%,%10%\%CUR_DIR%\%hand%,%10%\%CUR_DIR%\%unavailiable%,%10%\%CUR_DIR%\%vert%,%10%\%CUR_DIR%\%horz%,%10%\%CUR_DIR%\%dgn1%,%10%\%CUR_DIR%\%dgn2%,%10%\%CUR_DIR%\%move%,%10%\%CUR_DIR%\%alternate%,%10%\%CUR_DIR%\%link%"

            [Strings]
            CUR_DIR       = "Cursors\Bibata"
            SCHEME_NAME   = "Bibata Modern Ice"
            pointer       = "Pointer.cur"
            help          = "Help.cur"
            work          = "Work.ani"
            busy          = "Busy.ani"
            cross         = "Cross.cur"
            text          = "Text.cur"
            hand          = "Handwriting.cur"
            unavailiable  = "Unavailable.cur"
            vert          = "Vert.cur"
            horz          = "Horz.cur"
            dgn1          = "Dgn1.cur"
            dgn2          = "Dgn2.cur"
            move          = "Move.cur"
            alternate     = "Alternate.cur"
            link          = "Link.cur"
            pin           = "Pin.cur"
            person        = "Person.cur"
            """;

        var parsed = InfSchemeParser.ParseContent(inf, packDir);

        Assert.Equal("Bibata Modern Ice", parsed.SchemeName);
        Assert.Equal(17, parsed.RoleFiles.Count);
        Assert.Equal("Pointer.cur", parsed.RoleFiles[CursorRole.Arrow]);
        Assert.Equal("Link.cur", parsed.RoleFiles[CursorRole.Hand]); // Hover link
        Assert.Equal("Handwriting.cur", parsed.RoleFiles[CursorRole.NWPen]); // Handwriting pen
        Assert.Equal("Text.cur", parsed.RoleFiles[CursorRole.IBeam]);
        Assert.Equal("Busy.ani", parsed.RoleFiles[CursorRole.Wait]);
        Assert.Equal("Unavailable.cur", parsed.RoleFiles[CursorRole.No]);
        Assert.Equal("Pin.cur", parsed.RoleFiles[CursorRole.Pin]);
        Assert.Equal("Person.cur", parsed.RoleFiles[CursorRole.Person]);
    }

    [Fact]
    public void FuzzyRoleMapper_MapsUnindexedFilesAccuratelyWithoutCollisions()
    {
        var dir = Path.Combine(_tempRoot, "fuzzy-pack");
        Directory.CreateDirectory(dir);

        string[] rawNames =
        [
            "normal_select.cur",
            "hover_link.cur",
            "ibeam_edit.cur",
            "loading_spinner.ani",
            "working_bg.ani",
            "handwriting_pen.cur",
            "uparrow_alt.cur",
            "forbidden.cur",
            "diag1.cur",
            "diag2.cur",
            "horiz.cur",
            "vert.cur",
            "all_scroll.cur",
            "crosshair.cur",
            "question_help.cur"
        ];

        foreach (var n in rawNames)
            File.WriteAllBytes(Path.Combine(dir, n), [0, 0, 2, 0]);

        var mapped = FuzzyRoleMapper.MapDirectoryFiles(dir);

        Assert.Equal("normal_select.cur", mapped[CursorRole.Arrow]);
        Assert.Equal("hover_link.cur", mapped[CursorRole.Hand]);
        Assert.Equal("ibeam_edit.cur", mapped[CursorRole.IBeam]);
        Assert.Equal("loading_spinner.ani", mapped[CursorRole.Wait]);
        Assert.Equal("working_bg.ani", mapped[CursorRole.AppStarting]);
        Assert.Equal("handwriting_pen.cur", mapped[CursorRole.NWPen]);
        Assert.Equal("uparrow_alt.cur", mapped[CursorRole.UpArrow]);
        Assert.Equal("forbidden.cur", mapped[CursorRole.No]);
        Assert.Equal("diag1.cur", mapped[CursorRole.SizeNWSE]);
        Assert.Equal("diag2.cur", mapped[CursorRole.SizeNESW]);
        Assert.Equal("horiz.cur", mapped[CursorRole.SizeWE]);
        Assert.Equal("vert.cur", mapped[CursorRole.SizeNS]);
        Assert.Equal("all_scroll.cur", mapped[CursorRole.SizeAll]);
        Assert.Equal("crosshair.cur", mapped[CursorRole.Crosshair]);
        Assert.Equal("question_help.cur", mapped[CursorRole.Help]);
    }

    [Fact]
    public void SafeArchiveExtractor_BlocksPathTraversalAndSkipsExecutables()
    {
        using var zipMem = new MemoryStream();
        using (var archive = new ZipArchive(zipMem, ZipArchiveMode.Create, leaveOpen: true))
        {
            var evil = archive.CreateEntry("../../outside.cur");
            using (var s = evil.Open()) s.Write([1, 2, 3]);
        }
        zipMem.Position = 0;

        var dest1 = Path.Combine(_tempRoot, "extract-traversal");
        Assert.Throws<InvalidDataException>(() => SafeArchiveExtractor.ExtractZipSafely(zipMem, dest1));

        // Now verify dangerous executables/scripts are skipped while valid .cur/.inf are extracted
        using var safeZipMem = new MemoryStream();
        using (var archive = new ZipArchive(safeZipMem, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var s = archive.CreateEntry("theme/arrow.cur").Open()) s.Write([0, 0, 2, 0]);
            using (var s = archive.CreateEntry("theme/install.bat").Open()) s.Write("del *.*"u8);
            using (var s = archive.CreateEntry("theme/malware.exe").Open()) s.Write([0x4D, 0x5A]);
        }
        safeZipMem.Position = 0;

        var dest2 = Path.Combine(_tempRoot, "extract-clean");
        SafeArchiveExtractor.ExtractZipSafely(safeZipMem, dest2);

        Assert.True(File.Exists(Path.Combine(dest2, "theme", "arrow.cur")));
        Assert.False(File.Exists(Path.Combine(dest2, "theme", "install.bat")));
        Assert.False(File.Exists(Path.Combine(dest2, "theme", "malware.exe")));
    }

    [Fact]
    public void BuiltInGeneratorAndCurAniDecoder_RoundTripAll17RolesIncludingAnimatedAni()
    {
        var spec = BuiltInPackGenerator.Themes[0];
        var pack = BuiltInPackGenerator.GenerateThemePack(spec, _tempRoot);

        Assert.Equal(17, pack.RoleFiles.Count);

        var arrowPath = pack.GetResolvedFilePath(CursorRole.Arrow)!;
        var arrowPreview = CurAniDecoder.DecodeFile(arrowPath, CursorRole.Arrow);
        Assert.NotNull(arrowPreview);
        Assert.False(arrowPreview!.IsAnimated);
        Assert.Equal(32, arrowPreview.Width);
        Assert.Equal(32, arrowPreview.Height);
        Assert.Equal(3, arrowPreview.HotspotX);
        Assert.Equal(3, arrowPreview.HotspotY);
        Assert.StartsWith("data:image/png;base64,", arrowPreview.Frames[0].DataUrl);

        var waitPath = pack.GetResolvedFilePath(CursorRole.Wait)!;
        var waitPreview = CurAniDecoder.DecodeFile(waitPath, CursorRole.Wait);
        Assert.NotNull(waitPreview);
        Assert.True(waitPreview!.IsAnimated);
        Assert.Equal(12, waitPreview.Frames.Count);
        Assert.Equal(50, waitPreview.Frames[0].DurationMs);
    }

    [Fact]
    public void Win32CursorEngine_SnapshotsOriginalAppliesPackAndRestoresCleanly()
    {
        var fakeReg = new FakeRegistryAdapter();
        var engine = new Win32CursorEngine(fakeReg, Path.Combine(_tempRoot, "engine-data"));

        var initialState = engine.GetCurrentState();
        Assert.True(initialState.HasOriginalBackup);
        Assert.Equal("PreExistingScheme", initialState.ActiveSchemeName);

        var pack = BuiltInPackGenerator.GenerateThemePack(BuiltInPackGenerator.Themes[1], _tempRoot);
        var appliedState = engine.ApplyPack(pack);

        Assert.Equal(pack.Id, appliedState.ActivePackId);
        Assert.Equal(pack.Name, appliedState.ActiveSchemeName);
        Assert.Equal(1, fakeReg.ReloadCount);
        Assert.EndsWith("hand.cur", appliedState.CurrentPaths[CursorRole.Hand], StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith("wait.ani", appliedState.CurrentPaths[CursorRole.Wait], StringComparison.OrdinalIgnoreCase);

        // Restore original backup
        var restored = engine.RestoreOriginalBackup();
        Assert.Null(restored.ActivePackId);
        Assert.Equal("PreExistingScheme", restored.ActiveSchemeName);
        Assert.Equal(@"C:\Original\my_arrow.cur", restored.CurrentPaths[CursorRole.Arrow]);

        // Reset to Windows Aero default
        var winDefault = engine.ResetToWindowsDefault();
        Assert.Equal("Windows Default", winDefault.ActiveSchemeName);
        Assert.Equal(@"C:\WINDOWS\cursors\aero_link.cur", winDefault.CurrentPaths[CursorRole.Hand]);
    }

    [Fact]
    public async Task StoreAggregator_OnePressDownloadExtractMapAndApplyWorksEndToEnd()
    {
        // Build an in-memory .zip containing a simulated community pack
        var sourceTheme = BuiltInPackGenerator.GenerateThemePack(BuiltInPackGenerator.Themes[2], Path.Combine(_tempRoot, "src-theme"));
        byte[] zipBytes;
        using (var ms = new MemoryStream())
        {
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            {
                foreach (var file in Directory.GetFiles(sourceTheme.DirectoryPath))
                {
                    var entry = zip.CreateEntry($"SolarPack/{Path.GetFileName(file)}");
                    using var es = entry.Open();
                    var bytes = await File.ReadAllBytesAsync(file);
                    await es.WriteAsync(bytes);
                }
            }
            zipBytes = ms.ToArray();
        }

        const string sampleRwHtml = """
            <div class="itemteaser"><a class="item" href="/cursor-set/solar-tactical"><img src="/cursor-teaser/solar-tactical.png" alt="Solar Tactical Teaser"><span class="setname">Solar Tactical Cursors</span></a><div><span class="author">by <a class="name" href="/user/42">SolarCreator</a></span><span class="downloads">1,250</span><span class="snippet">Clean amber tactical pack</span></div></div>
            """;

        var parsedListings = RwDesignerProvider.ParseListingsFromHtml(sampleRwHtml);
        Assert.Single(parsedListings);
        Assert.Equal("rwd-solar-tactical", parsedListings[0].Id);
        Assert.Equal("Solar Tactical Cursors", parsedListings[0].Name);
        Assert.Equal("SolarCreator", parsedListings[0].Author);
        Assert.Equal("Clean amber tactical pack", parsedListings[0].Description);
        Assert.Equal(1250, parsedListings[0].DownloadsCount);
        Assert.Equal("https://www.rw-designer.com/cursor-teaser/solar-tactical.png", parsedListings[0].ThumbnailUrl);
        Assert.Equal("https://www.rw-designer.com/cursor-downloadset/solar-tactical.zip", parsedListings[0].DownloadUrl);

        var handler = new FakeHttpMessageHandler(req =>
        {
            if (req.RequestUri!.AbsoluteUri.Contains("/cursor-set/solar-tactical"))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""<html><a href="/cursor-downloadset.php?id=solar-tactical">Download solar.zip</a></html>""")
                };
            }
            if (req.RequestUri.AbsoluteUri.Contains("cursor-downloadset"))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(zipBytes)
                };
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        using var http = new HttpClient(handler);
        var appRoot = Path.Combine(_tempRoot, "store-appdata");
        var lib = new CursorLibraryManager(appRoot);
        var fakeReg = new FakeRegistryAdapter();
        var engine = new Win32CursorEngine(fakeReg, appRoot);
        var store = new StoreAggregator(http, lib, engine, [new CuratedGitHubProvider(), new RwDesignerProvider(http)]);

        var (imported, state) = await store.InstallFromStoreAsync(parsedListings[0], applyImmediately: true);

        Assert.Single(imported);
        Assert.Equal(17, imported[0].RoleFiles.Count);
        Assert.Equal(imported[0].Id, state.ActivePackId);
        Assert.Equal(1, fakeReg.ReloadCount);
    }

    [Fact]
    public void CursorRecolorEngine_RecolorsStaticCurAndAnimatedAniPreservingHotspotsAndFrames()
    {
        var basePack = BuiltInPackGenerator.GenerateThemePack(BuiltInPackGenerator.Themes[0], Path.Combine(_tempRoot, "recolor-src"));
        var opts = new RecolorOptions(
            Mode: "duotone",
            HueShiftDeg: 0,
            SaturationScale: 1.0,
            BrightnessScale: 1.0,
            FillHex: "#101014",
            OutlineHex: "#22c55e");

        var previews = CursorRecolorEngine.PreviewRecoloredPack(basePack, opts, primaryRolesOnly: true);
        Assert.Equal(4, previews.Count);

        var recolored = CursorRecolorEngine.CreateRecoloredPack(basePack, opts, "Emerald Custom", Path.Combine(_tempRoot, "recolor-out"));
        Assert.Equal(17, recolored.RoleFiles.Count);
        Assert.True(recolored.HasAnimatedCursors);

        var waitPrev = CurAniDecoder.DecodeFile(recolored.GetResolvedFilePath(CursorRole.Wait)!, CursorRole.Wait);
        Assert.NotNull(waitPrev);
        Assert.True(waitPrev!.IsAnimated);
        Assert.Equal(12, waitPrev.Frames.Count);

        var arrowPrev = CurAniDecoder.DecodeFile(recolored.GetResolvedFilePath(CursorRole.Arrow)!, CursorRole.Arrow);
        Assert.NotNull(arrowPrev);
        Assert.Equal(3, arrowPrev!.HotspotX);
        Assert.Equal(3, arrowPrev.HotspotY);
    }

    [Fact]
    public void CursorStudioEngine_GeneratesAll17RolesExportsPixelCurAndAssemblesHybridKit()
    {
        var appRoot = Path.Combine(_tempRoot, "studio-appdata");
        var lib = new CursorLibraryManager(appRoot);

        // 1. Parametric Suite Designer
        var spec = new StudioDesignSpec(
            Name: "Stealth Studio Dart",
            PointerStyle: "dart",
            AnimationStyle: "orbit",
            FillHex: "#18181b",
            OutlineHex: "#fafafa",
            AccentHex: "#34d399",
            OutlineWidth: 1.6,
            Scale: 1.0,
            DropShadow: true,
            Resolution: 32);

        var livePreviews = CursorStudioEngine.PreviewDesign(spec, allRoles: false);
        Assert.Equal(6, livePreviews.Count);

        var created = CursorStudioEngine.BuildAndSavePack(spec, lib.PacksRootDirectory);
        lib.RegisterPack(created);
        Assert.Equal(17, created.RoleFiles.Count);
        Assert.True(File.Exists(created.GetResolvedFilePath(CursorRole.Wait)));

        // 2. Pixel & Hotspot Editor export
        var rgba = new byte[32 * 32 * 4];
        rgba[0] = 255; rgba[1] = 255; rgba[2] = 255; rgba[3] = 255;
        var pixelPack = CursorStudioEngine.SaveCustomPixelCursor(lib, null, "Pixel Test", CursorRole.Arrow, 32, 32, 1, 1, rgba);
        var decodedPixel = CurAniDecoder.DecodeFile(pixelPack.GetResolvedFilePath(CursorRole.Arrow)!, CursorRole.Arrow);
        Assert.NotNull(decodedPixel);
        Assert.Equal(1, decodedPixel!.HotspotX);
        Assert.Equal(1, decodedPixel.HotspotY);

        // 3. Mix-and-Match Kit Picker
        var builtInId = BuiltInPackGenerator.Themes[0].Id;
        var kit = CursorStudioEngine.AssembleCustomKit(lib, "Hybrid Mix", new Dictionary<CursorRole, string>
        {
            [CursorRole.Arrow] = created.Id,
            [CursorRole.Hand] = builtInId,
            [CursorRole.Wait] = created.Id
        });
        Assert.Equal(3, kit.RoleFiles.Count);
        Assert.True(kit.HasAnimatedCursors);
    }

    [Fact]
    public void CrsParserAndAnimeFallback_MapsRwDesignerCrsAndUnindexedAnimePacks()
    {
        var dir = Path.Combine(_tempRoot, "anime-crs");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, "himari.ani"), [0, 0, 2, 0]);
        File.WriteAllBytes(Path.Combine(dir, "kanba.ani"), [0, 0, 2, 0]);
        File.WriteAllBytes(Path.Combine(dir, "penguin.ani"), [0, 0, 2, 0]);

        const string crs = """
            [Arrow]
            Path=himari.ani

            [Wait]
            Path=penguin.ani
            """;

        var mapped = CrsSchemeParser.ParseContent(crs, dir);
        Assert.Equal("himari.ani", mapped[CursorRole.Arrow]);
        Assert.Equal("penguin.ani", mapped[CursorRole.Wait]);

        // Test completely unindexed anime character filenames with no .inf/.crs
        var dir2 = Path.Combine(_tempRoot, "anime-unindexed");
        Directory.CreateDirectory(dir2);
        File.WriteAllBytes(Path.Combine(dir2, "gojo.ani"), [0, 0, 2, 0]);
        File.WriteAllBytes(Path.Combine(dir2, "sukuna.ani"), [0, 0, 2, 0]);
        var fallbackMapped = FuzzyRoleMapper.MapDirectoryFiles(dir2);
        Assert.True(fallbackMapped.ContainsKey(CursorRole.Arrow));
        Assert.True(fallbackMapped.ContainsKey(CursorRole.Hand));
    }

    [Fact]
    public void XcursorConverter_ConvertsAnimatedLinuxXcursorIntoWindowsAni()
    {
        // Build a valid 2-frame 16x16 animated Linux Xcursor ("Xcur") in memory
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms, Encoding.ASCII, leaveOpen: true);

        int w = 16, h = 16;
        int imgChunkSize = 36 + w * h * 4;
        int headerSize = 16;
        int tocSize = 2 * 12;
        int pos0 = headerSize + tocSize;
        int pos1 = pos0 + imgChunkSize;

        // Xcur header
        bw.Write("Xcur"u8);
        bw.Write((uint)headerSize);
        bw.Write(0x00010000u);
        bw.Write(2u); // ntoc = 2 frames

        // TOC entries
        bw.Write(0xFFFD0002u); bw.Write((uint)w); bw.Write((uint)pos0);
        bw.Write(0xFFFD0002u); bw.Write((uint)w); bw.Write((uint)pos1);

        // 2 Image chunks (premultiplied BGRA)
        for (int f = 0; f < 2; f++)
        {
            bw.Write(36u);
            bw.Write(0xFFFD0002u);
            bw.Write((uint)w);
            bw.Write(1u);
            bw.Write((uint)w);
            bw.Write((uint)h);
            bw.Write(2u); // xhot
            bw.Write(3u); // yhot
            bw.Write(67u); // 67ms delay (~4 jiffies)
            var pixels = new byte[w * h * 4];
            pixels[0] = 255; pixels[1] = 128; pixels[2] = 64; pixels[3] = 255;
            bw.Write(pixels);
        }
        bw.Flush();

        var converted = XcursorConverter.ConvertXcursorBytes(ms.ToArray());
        Assert.NotNull(converted);
        Assert.True(converted!.Value.IsAnimated);

        var decoded = CurAniDecoder.DecodeBytes(converted.Value.FileBytes, "anime.ani", CursorRole.Arrow);
        Assert.NotNull(decoded);
        Assert.True(decoded!.IsAnimated);
        Assert.Equal(2, decoded.Frames.Count);
        Assert.Equal(2, decoded.HotspotX);
        Assert.Equal(3, decoded.HotspotY);
    }

    [Fact]
    public void CursorStudioEngine_LoadsExistingNonAnimatedCurAndSavesMultiRolePixelPack()
    {
        var appRoot = Path.Combine(_tempRoot, "pixel-load-appdata");
        var lib = new CursorLibraryManager(appRoot);
        var builtIn = lib.GetPackById(BuiltInPackGenerator.Themes[0].Id)!;

        // Non-animated .cur loads cleanly
        var loadedArrow = CursorStudioEngine.LoadRolePixelsForEditor(builtIn, CursorRole.Arrow, 32);
        Assert.Equal(32, loadedArrow.Width);
        Assert.Equal(32, loadedArrow.Height);
        Assert.Equal(32 * 32 * 4, loadedArrow.Rgba.Length);

        // Animated .ani Wait cursor is cleanly rejected for pixel editor
        Assert.Throws<InvalidOperationException>(() =>
            CursorStudioEngine.LoadRolePixelsForEditor(builtIn, CursorRole.Wait, 32));

        // Multi-role pixel save creates a pack with both edited roles
        var loadedText = CursorStudioEngine.LoadRolePixelsForEditor(builtIn, CursorRole.IBeam, 32);
        var saved = CursorStudioEngine.SaveMultiRolePixelCursors(lib, null, "Multi Pixel Suite",
        [
            (CursorRole.Arrow, 32, 32, (ushort)loadedArrow.HotspotX, (ushort)loadedArrow.HotspotY, loadedArrow.Rgba),
            (CursorRole.IBeam, 32, 32, (ushort)loadedText.HotspotX, (ushort)loadedText.HotspotY, loadedText.Rgba)
        ]);
        Assert.Equal(2, saved.RoleFiles.Count);
        Assert.True(File.Exists(saved.GetResolvedFilePath(CursorRole.IBeam)));
    }

    private sealed class FakeRegistryAdapter : IRegistryAdapter
    {
        public string SchemeName { get; private set; } = "PreExistingScheme";
        public int SchemeSource { get; private set; } = 1;
        public int BaseSize { get; private set; } = 32;
        public int ReloadCount { get; private set; }

        private readonly Dictionary<string, string> _values = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Arrow"] = @"C:\Original\my_arrow.cur",
            ["Hand"] = @"C:\Original\my_hand.cur"
        };

        public string GetCurrentSchemeName() =>
            SchemeName.StartsWith("@main.cpl", StringComparison.OrdinalIgnoreCase) ? "Windows Default" : SchemeName;

        public int GetSchemeSource() => SchemeSource;
        public int GetCursorBaseSize() => BaseSize;
        public Dictionary<string, string> ReadAllCursorValues() => new(_values, StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, string> ReadSystemDefaultCursorValues() => new(StringComparer.OrdinalIgnoreCase)
        {
            ["Arrow"] = @"C:\WINDOWS\cursors\aero_arrow.cur",
            ["Hand"] = @"C:\WINDOWS\cursors\aero_link.cur",
            ["IBeam"] = "",
            ["Wait"] = @"C:\WINDOWS\cursors\aero_busy.ani"
        };

        public void WriteCursorScheme(string schemeName, int schemeSource, IReadOnlyDictionary<string, string> rolePaths, string? schemeRegistrationLine = null)
        {
            SchemeName = schemeName;
            SchemeSource = schemeSource;
            _values.Clear();
            foreach (var (k, v) in rolePaths)
                _values[k] = v;
        }

        public void SetCursorBaseSize(int size) => BaseSize = size;
        public void ApplyLiveScaledCursors(IReadOnlyDictionary<string, string> rolePaths, int targetSize) => BaseSize = targetSize;
        public void ReloadSystemCursors() => ReloadCount++;
    }

    private sealed class FakeHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }
}
