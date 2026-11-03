#pragma warning disable xUnit1051 // Die Tests brauchen keine Abbruchbarkeit
using System.IO;
using GodSaveTheScreen.App.Capture;
using GodSaveTheScreen.App.Hosting;
using GodSaveTheScreen.App.Resources;
using GodSaveTheScreen.App.Services;
using GodSaveTheScreen.Capture;
using GodSaveTheScreen.Core.Capture;
using GodSaveTheScreen.Core.Geometry;
using GodSaveTheScreen.Core.Hotkeys;
using GodSaveTheScreen.Core.Imaging;
using GodSaveTheScreen.Core.Services;
using GodSaveTheScreen.Core.Settings;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace GodSaveTheScreen.App.Tests;

public sealed class LastRegionStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gsts-lastregion-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, true);
        }
    }

    private LastRegionStore Create()
    {
        var paths = Substitute.For<IAppPaths>();
        paths.LastRegionPath.Returns(Path.Combine(_dir, "last-region.json"));
        return new LastRegionStore(paths, NullLogger<LastRegionStore>.Instance);
    }

    [Fact]
    public async Task Rechteck_UeberstehtNeustart()
    {
        var first = Create();
        first.Get().ShouldBeNull();
        first.Set(new LastCaptureRegion(new PixelRect(-1920, 40, 300, 200)));
        await first.FlushAsync();

        var second = Create().Get();

        second.ShouldNotBeNull();
        second.Bounds.ShouldBe(new PixelRect(-1920, 40, 300, 200));
        second.Polygon.ShouldBeNull();
    }

    [Fact]
    public async Task Freiform_BehaeltDieEckpunkte()
    {
        var store = Create();
        PointD[] polygon = [new(10, 10), new(110, 20), new(60, 90.5)];
        store.Set(new LastCaptureRegion(new PixelRect(10, 10, 100, 80), polygon));
        await store.FlushAsync();

        var loaded = Create().Get();

        loaded.ShouldNotBeNull();
        loaded.Polygon.ShouldNotBeNull();
        loaded.Polygon.ShouldBe(polygon);
    }

    [Fact]
    public async Task DefekteDatei_GiltAlsKeinBereich()
    {
        Directory.CreateDirectory(_dir);
        await File.WriteAllTextAsync(Path.Combine(_dir, "last-region.json"), "{ kaputt");

        Create().Get().ShouldBeNull();
    }

    [Fact]
    public async Task LeererBereichInDerDatei_GiltAlsKeinBereich()
    {
        Directory.CreateDirectory(_dir);
        await File.WriteAllTextAsync(Path.Combine(_dir, "last-region.json"), """{"Bounds":[0,0,0,0],"Polygon":null}""");

        Create().Get().ShouldBeNull();
    }

    [Fact]
    public void FehlendeDatei_GiltAlsKeinBereich() => Create().Get().ShouldBeNull();

    [Fact]
    public async Task UngueltigerBereich_WirdNichtGemerkt()
    {
        var store = Create();
        store.Set(new LastCaptureRegion(new PixelRect(0, 0, 0, 10)));
        await store.FlushAsync();

        store.Get().ShouldBeNull();
        File.Exists(Path.Combine(_dir, "last-region.json")).ShouldBeFalse();
    }

    [Fact]
    public async Task SchnelleFolgeVonAenderungen_LaesstDenLetztenStehen()
    {
        var store = Create();
        for (var i = 1; i <= 20; i++)
        {
            store.Set(new LastCaptureRegion(new PixelRect(i, i, 50, 50)));
        }

        await store.FlushAsync();

        Create().Get()!.Bounds.ShouldBe(new PixelRect(20, 20, 50, 50));
        Directory.GetFiles(_dir, "*.tmp").ShouldBeEmpty();
    }
}

public sealed class LastRegionCheckTests
{
    private static readonly PixelRect Left = new(0, 0, 1920, 1080);

    [Fact]
    public void VollSichtbar_AufEinemMonitor() =>
        LastRegionCheck.IsFullyVisible(new PixelRect(100, 100, 400, 300), [Left]).ShouldBeTrue();

    [Fact]
    public void TeilweiseAusserhalb_IstNichtSichtbar() =>
        LastRegionCheck.IsFullyVisible(new PixelRect(1800, 100, 400, 300), [Left]).ShouldBeFalse();

    [Fact]
    public void MonitorGetrennt_IstNichtSichtbar() =>
        LastRegionCheck.IsFullyVisible(new PixelRect(2000, 100, 400, 300), [Left]).ShouldBeFalse();

    [Fact]
    public void UeberZweiNebeneinanderLiegendeMonitore_IstSichtbar() =>
        LastRegionCheck.IsFullyVisible(new PixelRect(1800, 100, 400, 300), [Left, new PixelRect(1920, 0, 1280, 1024)]).ShouldBeTrue();

    [Fact]
    public void ToteZoneVersetzterMonitore_IstNichtSichtbar()
    {
        // Rechter Monitor 600 px tiefer: Das Rechteck des virtuellen Desktops enthält unten links eine Zone ohne Bildschirm.
        PixelRect[] monitors = [Left, new PixelRect(1920, 600, 1280, 1024)];
        LastRegionCheck.IsFullyVisible(new PixelRect(1800, 500, 400, 300), monitors).ShouldBeFalse();
        LastRegionCheck.IsFullyVisible(new PixelRect(1800, 700, 100, 100), monitors).ShouldBeTrue();
    }

    [Fact]
    public void NegativeKoordinaten_WerdenRichtigGeprueft()
    {
        PixelRect[] monitors = [new PixelRect(-1920, 0, 1920, 1080), Left];
        LastRegionCheck.IsFullyVisible(new PixelRect(-100, 10, 200, 200), monitors).ShouldBeTrue();
        LastRegionCheck.IsFullyVisible(new PixelRect(-2000, 10, 200, 200), monitors).ShouldBeFalse();
    }

    [Fact]
    public void LeererBereich_IstNichtSichtbar() =>
        LastRegionCheck.IsFullyVisible(PixelRect.Empty, [Left]).ShouldBeFalse();
}

public sealed class LastRegionCoordinatorTests
{
    private sealed class MemoryStore : ILastRegionStore
    {
        public LastCaptureRegion? Region { get; set; }

        public int SetCalls { get; private set; }

        public LastCaptureRegion? Get() => Region;

        public void Set(LastCaptureRegion region)
        {
            Region = region;
            SetCalls++;
        }
    }

    private static (CaptureCoordinator Coordinator, ISelectionService Selection, IPostCaptureAction Action, MemoryStore Store, List<CaptureResultContext> Results)
        Create(MemoryStore store, SelectionResult? selected = null, params MonitorInfo[] monitors)
    {
        if (monitors.Length == 0)
        {
            monitors = [new MonitorInfo(1, new PixelRect(0, 0, 200, 150), new PixelRect(0, 0, 200, 150), 96, 96, true, "M")];
        }

        var capture = Substitute.For<IScreenCaptureService>();
        capture.CaptureVirtualScreen(Arg.Any<bool>()).Returns(_ => new ScreenSnapshot(new PixelBuffer(monitors.Max(m => m.Bounds.Right), 150), 0, 0, monitors));
        var monitorService = Substitute.For<IMonitorService>();
        monitorService.GetMonitorAtCursor().Returns(monitors[0]);
        var selection = Substitute.For<ISelectionService>();
        selection.SelectAsync(Arg.Any<ScreenSnapshot>(), Arg.Any<CaptureMode>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(selected));
        selection.SelectAsync(Arg.Any<ScreenSnapshot>(), Arg.Any<CaptureMode>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(selected));
        var visibility = Substitute.For<IWindowVisibilityService>();
        visibility.HideAll().Returns(Substitute.For<IDisposable>());
        var results = new List<CaptureResultContext>();
        var action = Substitute.For<IPostCaptureAction>();
        action.ExecuteAsync(Arg.Do<CaptureResultContext>(results.Add)).Returns(Task.CompletedTask);

        var coordinator = new CaptureCoordinator(
            capture,
            monitorService,
            Substitute.For<IWindowContentCapture>(),
            visibility,
            Substitute.For<ICountdownService>(),
            selection,
            [action],
            new FakeSettings { Current = new AppSettings() },
            Substitute.For<IDialogService>(),
            NullLogger<CaptureCoordinator>.Instance,
            null,
            null,
            store);
        return (coordinator, selection, action, store, results);
    }

    [Fact]
    public async Task Wiederholung_NimmtOhneAuswahlDieselbeGroesseAuf()
    {
        var t = Create(new MemoryStore(), new SelectionResult(new PixelRect(20, 30, 80, 60)));

        await t.Coordinator.StartAsync(new CaptureRequest(CaptureMode.Rectangle));
        await t.Coordinator.StartAsync(new CaptureRequest(CaptureMode.LastRegion));

        t.Results.Count.ShouldBe(2);
        t.Results[1].Document.BaseImage.Width.ShouldBe(t.Results[0].Document.BaseImage.Width);
        t.Results[1].Document.BaseImage.Height.ShouldBe(t.Results[0].Document.BaseImage.Height);
        t.Results[1].Mode.ShouldBe(CaptureMode.LastRegion);
        await t.Selection.Received(1).SelectAsync(Arg.Any<ScreenSnapshot>(), Arg.Any<CaptureMode>(), Arg.Any<CancellationToken>());
        await t.Selection.DidNotReceive().SelectAsync(Arg.Any<ScreenSnapshot>(), Arg.Any<CaptureMode>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Wiederholung_LaesstDenGemerktenBereichUnveraendert()
    {
        var store = new MemoryStore { Region = new LastCaptureRegion(new PixelRect(10, 10, 50, 40)) };
        var t = Create(store);

        await t.Coordinator.StartAsync(new CaptureRequest(CaptureMode.LastRegion));

        store.SetCalls.ShouldBe(0);
        store.Region!.Bounds.ShouldBe(new PixelRect(10, 10, 50, 40));
    }

    [Fact]
    public async Task Freiform_WiederholtDieFormMitGleicherGroesse()
    {
        PointD[] polygon = [new(20, 20), new(120, 30), new(60, 100)];
        var t = Create(new MemoryStore(), new SelectionResult(new PixelRect(20, 20, 100, 80), null, polygon));

        await t.Coordinator.StartAsync(new CaptureRequest(CaptureMode.Freeform));
        await t.Coordinator.StartAsync(new CaptureRequest(CaptureMode.LastRegion));

        t.Store.Region!.Polygon.ShouldBe(polygon);
        t.Results[1].Document.BaseImage.Width.ShouldBe(t.Results[0].Document.BaseImage.Width);
        t.Results[1].Document.BaseImage.Height.ShouldBe(t.Results[0].Document.BaseImage.Height);
    }

    [Fact]
    public async Task Fenster_MerktDieFlaecheNichtDasFenster()
    {
        var window = new SelectionResult(new PixelRect(40, 20, 100, 90), new WindowInfo(1, "Titel", "app", new PixelRect(40, 20, 100, 90), false, 0));
        var t = Create(new MemoryStore(), window);

        await t.Coordinator.StartAsync(new CaptureRequest(CaptureMode.Window));
        await t.Coordinator.StartAsync(new CaptureRequest(CaptureMode.LastRegion));

        t.Store.Region!.Bounds.ShouldBe(new PixelRect(40, 20, 100, 90));
        t.Results[1].WindowTitle.ShouldBeNull();
        t.Results[1].Document.BaseImage.Width.ShouldBe(100);
        t.Results[1].Document.BaseImage.Height.ShouldBe(90);
    }

    [Fact]
    public async Task Vollbild_WirdGemerkt()
    {
        var t = Create(new MemoryStore());

        await t.Coordinator.StartAsync(new CaptureRequest(CaptureMode.FullScreen));

        t.Store.Region!.Bounds.ShouldBe(new PixelRect(0, 0, 200, 150));
        await t.Coordinator.StartAsync(new CaptureRequest(CaptureMode.LastRegion));
        t.Results[1].Document.BaseImage.Width.ShouldBe(200);
        t.Results[1].Document.BaseImage.Height.ShouldBe(150);
    }

    [Fact]
    public async Task OhneBereich_OeffnetDieAuswahlMitHinweis_UndMerktDasErgebnis()
    {
        var t = Create(new MemoryStore(), new SelectionResult(new PixelRect(5, 5, 60, 40)));

        await t.Coordinator.StartAsync(new CaptureRequest(CaptureMode.LastRegion));

        await t.Selection.Received(1).SelectAsync(Arg.Any<ScreenSnapshot>(), CaptureMode.Rectangle, Strings.Overlay_HintNoLastRegion, Arg.Any<CancellationToken>());
        t.Results.Single().Document.BaseImage.Width.ShouldBe(60);
        t.Store.Region!.Bounds.ShouldBe(new PixelRect(5, 5, 60, 40));
    }

    [Fact]
    public async Task VerschwundenerBereich_OeffnetDieAuswahlMitHinweis()
    {
        var store = new MemoryStore { Region = new LastCaptureRegion(new PixelRect(500, 10, 100, 100)) };
        var t = Create(store, new SelectionResult(new PixelRect(5, 5, 60, 40)));

        await t.Coordinator.StartAsync(new CaptureRequest(CaptureMode.LastRegion));

        await t.Selection.Received(1).SelectAsync(Arg.Any<ScreenSnapshot>(), CaptureMode.Rectangle, Strings.Overlay_HintLastRegionGone, Arg.Any<CancellationToken>());
        t.Results.Single().Document.BaseImage.Width.ShouldBe(60);
    }

    [Fact]
    public async Task AbbruchDerAuswahl_MerktNichtsUndNimmtNichtsAuf()
    {
        var store = new MemoryStore { Region = new LastCaptureRegion(new PixelRect(500, 10, 100, 100)) };
        var t = Create(store, selected: null);

        await t.Coordinator.StartAsync(new CaptureRequest(CaptureMode.LastRegion));

        t.Results.ShouldBeEmpty();
        store.SetCalls.ShouldBe(0);
        store.Region!.Bounds.ShouldBe(new PixelRect(500, 10, 100, 100));
    }

    [Fact]
    public async Task DpiKommtVomMonitorUnterDerBereichsmitte()
    {
        var first = new MonitorInfo(1, new PixelRect(0, 0, 200, 150), new PixelRect(0, 0, 200, 150), 96, 96, true, "A");
        var second = new MonitorInfo(2, new PixelRect(200, 0, 200, 150), new PixelRect(200, 0, 200, 150), 192, 192, false, "B");
        var store = new MemoryStore { Region = new LastCaptureRegion(new PixelRect(250, 10, 100, 100)) };
        var t = Create(store, null, first, second);

        await t.Coordinator.StartAsync(new CaptureRequest(CaptureMode.LastRegion));

        t.Results.Single().Document.DpiX.ShouldBe(192);
    }

    [Fact]
    public void Aufnahmemodus_LastRegion_HatHotkeyKommandozeileUndName()
    {
        var settings = new AppSettings();
        settings.GetHotkey(CaptureMode.LastRegion).ShouldBe("Ctrl+Shift+D7");
        HotkeyGesture.TryParse(settings.HotkeyLastRegion).ShouldNotBeNull();
        settings.WithHotkey(CaptureMode.LastRegion, "Alt+L").HotkeyLastRegion.ShouldBe("Alt+L");
        settings.WithHotkey(CaptureMode.LastRegion, "Alt+L").HotkeyFullScreen.ShouldBe(settings.HotkeyFullScreen);
        (settings with { HotkeyLastRegion = null! }).Normalized().HotkeyLastRegion.ShouldBe("Ctrl+Shift+D7");
        CommandLineParser.Parse(["--capture", "last"]).Capture.ShouldBe(CaptureMode.LastRegion);
        CaptureModeNames.Get(CaptureMode.LastRegion).ShouldBe(Strings.Mode_LastRegion);
        Strings.Mode_LastRegion.ShouldNotBe("Mode_LastRegion");
        Strings.Overlay_HintNoLastRegion.ShouldNotBe("Overlay_HintNoLastRegion");
        Strings.Overlay_HintLastRegionGone.ShouldNotBe("Overlay_HintLastRegionGone");
    }

    [Fact]
    public void AppPaths_LiegtLastRegionImDatenordner()
    {
        var paths = new AppPaths(Path.GetTempPath(), @"C:\Roaming", @"C:\Local");
        paths.LastRegionPath.ShouldBe(Path.Combine(paths.DataDirectory, "last-region.json"));
    }
}
