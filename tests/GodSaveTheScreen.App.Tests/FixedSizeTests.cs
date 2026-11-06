#pragma warning disable xUnit1051 // Die Tests brauchen keine Abbruchbarkeit
using System.Text.Json;
using GodSaveTheScreen.App.Capture;
using GodSaveTheScreen.App.Hosting;
using GodSaveTheScreen.App.Resources;
using GodSaveTheScreen.App.Services;
using GodSaveTheScreen.Capture;
using GodSaveTheScreen.Core.Capture;
using GodSaveTheScreen.Core.Geometry;
using GodSaveTheScreen.Core.Imaging;
using GodSaveTheScreen.Core.Services;
using GodSaveTheScreen.Core.Settings;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace GodSaveTheScreen.App.Tests;

public sealed class SelectionStateFixedTests
{
    private static readonly PixelRect Desktop = new(0, 0, 1000, 800);

    [Fact]
    public void PlaceFixed_ZentriertUmDieMitte()
    {
        var state = new SelectionState(Desktop);

        state.PlaceFixed(new PointD(500, 400), 200, 100);

        state.Selection.ShouldBe(new PixelRect(400, 350, 200, 100));
        state.HasSelection.ShouldBeTrue();
        state.IsSelecting.ShouldBeFalse();
        state.IsValid.ShouldBeTrue();
    }

    [Theory]
    [InlineData(0, 0, 0, 0)]
    [InlineData(999, 799, 800, 700)]
    [InlineData(5, 400, 0, 350)]
    [InlineData(995, 400, 800, 350)]
    [InlineData(500, 3, 400, 0)]
    [InlineData(500, 797, 400, 700)]
    public void PlaceFixed_KlemmtAnAllenKantenOhneGroessenaenderung(int cx, int cy, int left, int top)
    {
        var state = new SelectionState(Desktop);

        state.PlaceFixed(new PointD(cx, cy), 200, 100);

        state.Selection.ShouldBe(new PixelRect(left, top, 200, 100));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(3, 5)]
    [InlineData(201, 101)]
    [InlineData(1280, 720)]
    public void PlaceFixed_UngeradeGroessenBleibenExakt(int width, int height)
    {
        var state = new SelectionState(new PixelRect(0, 0, 2000, 1000));

        state.PlaceFixed(new PointD(1000, 500), width, height);

        state.Selection.Width.ShouldBe(width);
        state.Selection.Height.ShouldBe(height);
        // Der Zeigerpixel liegt im Rechteck (Mitte, bei geraden Größen der Pixel rechts/unterhalb davon).
        state.Selection.Contains(1000, 500).ShouldBeTrue();
    }

    [Fact]
    public void PlaceFixed_NegativeKoordinatenVirtuellerDesktop()
    {
        var state = new SelectionState(new PixelRect(-1920, -200, 3840, 1280));

        state.PlaceFixed(new PointD(-1900, -190), 400, 300);
        state.Selection.ShouldBe(new PixelRect(-1920, -200, 400, 300));

        state.PlaceFixed(new PointD(-1000, 300), 400, 300);
        state.Selection.ShouldBe(new PixelRect(-1200, 150, 400, 300));
    }

    [Fact]
    public void PlaceFixed_GroesseGleichDesktopFuelltDenDesktop()
    {
        var state = new SelectionState(Desktop);

        state.PlaceFixed(new PointD(10, 10), Desktop.Width, Desktop.Height);

        state.Selection.ShouldBe(Desktop);
    }

    [Fact]
    public void PlaceFixed_BegrenztEineZuGrosseGroesseAufDenDesktop()
    {
        var state = new SelectionState(Desktop);

        state.PlaceFixed(new PointD(10, 10), 5000, 5000);

        state.Selection.ShouldBe(Desktop);
    }

    [Fact]
    public void MoveFixed_VerschiebtOhneGroessenaenderungUndKlemmt()
    {
        var state = new SelectionState(Desktop);
        state.PlaceFixed(new PointD(500, 400), 200, 100);

        state.MoveFixed(10, -5);
        state.Selection.ShouldBe(new PixelRect(410, 345, 200, 100));

        state.MoveFixed(-10000, 10000);
        state.Selection.ShouldBe(new PixelRect(0, 700, 200, 100));
    }

    [Fact]
    public void MoveFixed_OhneRechteckTutNichts()
    {
        var state = new SelectionState(Desktop);

        state.MoveFixed(5, 5);

        state.HasSelection.ShouldBeFalse();
    }
}

public sealed class SelectionOverlayFixedTests
{
    private static readonly PixelRect Desktop = new(0, 0, 1000, 800);

    private static SelectionOverlayViewModel Create(SizeI? fixedSize = null, bool bar = true, IReadOnlyList<SizeI>? favorites = null, Action<IReadOnlyList<SizeI>>? changed = null, IReadOnlyList<PixelRect>? monitors = null) =>
        new(
            new SelectionState(Desktop),
            CaptureMode.Rectangle,
            null,
            new SelectionOptions(FixedSize: fixedSize, ShowSizeBar: bar) { Favorites = favorites ?? [], FavoritesChanged = changed },
            monitors);

    [Fact]
    public void GroesseBleibtBeiJederBewegung()
    {
        var vm = Create(new SizeI(300, 200));

        foreach (var (x, y) in new[] { (500, 400), (0, 0), (999, 799), (-50, 900), (250, 10) })
        {
            vm.PointerMove(new PointD(x, y));
            vm.State.Selection.Width.ShouldBe(300);
            vm.State.Selection.Height.ShouldBe(200);
        }

        vm.SizeText.ShouldBe("300 × 200");
    }

    [Fact]
    public void KlickNimmtErstBeimLoslassenAuf()
    {
        var vm = Create(new SizeI(300, 200));
        SelectionResult? result = null;
        var calls = 0;
        vm.Finished += r =>
        {
            result = r;
            calls++;
        };

        vm.PointerMove(new PointD(500, 400));
        vm.PointerDown(new PointD(500, 400));
        calls.ShouldBe(0);
        vm.PointerUp();

        calls.ShouldBe(1);
        result!.Bounds.ShouldBe(new PixelRect(350, 300, 300, 200));
        result.FixedSize.ShouldBe(new SizeI(300, 200));
    }

    [Fact]
    public void KlickStartetKeineAufziehauswahl()
    {
        var vm = Create(new SizeI(300, 200));

        vm.PointerMove(new PointD(500, 400));
        vm.PointerDown(new PointD(100, 100));

        vm.State.IsSelecting.ShouldBeFalse();
        vm.State.Selection.Width.ShouldBe(300);
    }

    [Fact]
    public void Pfeiltasten_VerschiebenDasRechteck()
    {
        var vm = Create(new SizeI(300, 200));
        vm.PointerMove(new PointD(500, 400));
        var before = vm.State.Selection;

        vm.Nudge(1, 0);
        vm.Nudge(0, 10);

        vm.State.Selection.ShouldBe(new PixelRect(before.X + 1, before.Y + 10, 300, 200));
    }

    [Fact]
    public void EingabeBestaetigtAnDerAktuellenPosition()
    {
        var vm = Create(new SizeI(300, 200));
        SelectionResult? result = null;
        vm.Finished += r => result = r;
        vm.PointerMove(new PointD(500, 400));

        vm.Confirm();

        result!.Bounds.Width.ShouldBe(300);
    }

    [Fact]
    public void WechselFreiUndFest()
    {
        var vm = Create();
        vm.IsFixedSize.ShouldBeFalse();
        vm.PointerMove(new PointD(500, 400));
        vm.State.HasSelection.ShouldBeFalse();

        vm.SetFixedSize(new SizeI(320, 240));
        vm.IsFixedSize.ShouldBeTrue();
        vm.State.Selection.ShouldBe(new PixelRect(340, 280, 320, 240));

        vm.SetFixedSize(null);
        vm.IsFixedSize.ShouldBeFalse();
        vm.State.HasSelection.ShouldBeFalse();

        // Danach funktioniert das Aufziehen wie bisher.
        vm.PointerDown(new PointD(10, 10));
        vm.PointerMove(new PointD(110, 60));
        vm.State.Selection.ShouldBe(new PixelRect(10, 10, 100, 50));
    }

    [Fact]
    public void FreieAuswahlLiefertKeineFesteGroesse()
    {
        var vm = Create();
        SelectionResult? result = null;
        vm.Finished += r => result = r;

        vm.PointerDown(new PointD(10, 10));
        vm.PointerMove(new PointD(110, 60));
        vm.PointerUp();

        result!.FixedSize.ShouldBeNull();
        result.Bounds.ShouldBe(new PixelRect(10, 10, 100, 50));
    }

    [Fact]
    public void Abbruch_LiefertNull()
    {
        var vm = Create(new SizeI(300, 200));
        var calls = 0;
        SelectionResult? result = new(PixelRect.Empty);
        vm.Finished += r =>
        {
            result = r;
            calls++;
        };

        vm.Cancel();
        vm.Cancel();

        calls.ShouldBe(1);
        result.ShouldBeNull();
    }

    [Fact]
    public void Eingabe_WirdAufDenDesktopBegrenzt()
    {
        var vm = Create();

        vm.ClampSize(5000, 5000).ShouldBe(new SizeI(1000, 800));
        vm.ClampSize(0, -4).ShouldBe(new SizeI(3, 3));
        vm.ClampSize(640, 480).ShouldBe(new SizeI(640, 480));
        vm.CanFit(new SizeI(1000, 800)).ShouldBeTrue();
        vm.CanFit(new SizeI(1920, 1080)).ShouldBeFalse();
        vm.CanFit(new SizeI(2, 500)).ShouldBeFalse();
    }

    [Fact]
    public void ZuGrosseStartgroesseWirdBegrenzt()
    {
        var vm = Create(new SizeI(1920, 1080));

        vm.FixedSize.ShouldBe(new SizeI(1000, 800));
    }

    [Fact]
    public void Favoriten_MerkenUndEntfernenMeldenAenderung()
    {
        IReadOnlyList<SizeI>? saved = null;
        var vm = Create(new SizeI(640, 480), favorites: [new SizeI(800, 600)], changed: list => saved = list);

        vm.AddFavorite().ShouldBeTrue();
        saved.ShouldBe([new SizeI(800, 600), new SizeI(640, 480)]);
        vm.AddFavorite().ShouldBeFalse(); // schon vorhanden

        vm.RemoveFavorite(new SizeI(800, 600)).ShouldBeTrue();
        saved.ShouldBe([new SizeI(640, 480)]);
        vm.RemoveFavorite(new SizeI(1, 1)).ShouldBeFalse();
    }

    [Fact]
    public void Favoriten_OhneFesteGroesseNichtMerkbar()
    {
        var vm = Create();

        vm.AddFavorite().ShouldBeFalse();
    }

    [Fact]
    public void ToteZone_WirdErkanntAufnahmeBleibtMoeglich()
    {
        PixelRect[] monitors = [new(0, 0, 500, 800), new(500, 300, 500, 500)];
        var vm = Create(new SizeI(300, 200), monitors: monitors);
        SelectionResult? result = null;
        vm.Finished += r => result = r;

        vm.PointerMove(new PointD(500, 200)); // das Rechteck ragt in die Zone über dem rechten Monitor
        vm.IsOutsideMonitors.ShouldBeTrue();

        vm.PointerMove(new PointD(500, 600));
        vm.IsOutsideMonitors.ShouldBeFalse();

        vm.PointerMove(new PointD(500, 200));
        vm.Confirm();
        result.ShouldNotBeNull();
    }

    [Fact]
    public void OhneLeisteOderRechteckmodusGibtEsKeineFesteGroesse()
    {
        var window = new SelectionOverlayViewModel(new SelectionState(Desktop), CaptureMode.Window, null, new SelectionOptions(FixedSize: new SizeI(300, 200), ShowSizeBar: true));
        window.IsFixedSize.ShouldBeFalse();
        window.ShowSizeBar.ShouldBeFalse();
        window.SetFixedSize(new SizeI(300, 200));
        window.IsFixedSize.ShouldBeFalse();

        new SelectionOverlayViewModel(new SelectionState(Desktop)).ShowSizeBar.ShouldBeFalse();
    }
}

public sealed class FixedSizeSettingsTests
{
    [Fact]
    public void Vorbelegung_HatVierFavoritenUndKeineLetzteGroesse()
    {
        var settings = new AppSettings();

        settings.FixedSizes.ShouldBe([new SizeI(800, 600), new SizeI(1024, 768), new SizeI(1280, 720), new SizeI(1920, 1080)]);
        settings.LastFixedSize.ShouldBeNull();
        settings.HotkeyFixedSize.ShouldBe("Ctrl+Shift+D8");
    }

    [Fact]
    public void Wertgleichheit_DerFavoritenliste()
    {
        new AppSettings().ShouldBe(new AppSettings());
        (new AppSettings() with { FixedSizes = [new SizeI(10, 10)] }).ShouldNotBe(new AppSettings());
        new FixedSizeList([new SizeI(1, 2)]).ShouldBe(new FixedSizeList([new SizeI(1, 2)]));
    }

    [Fact]
    public void AlteDateiOhneFelder_BehaeltVorbelegung()
    {
        var settings = JsonSerializer.Deserialize<AppSettings>("{\"Language\":\"de\"}")!.Normalized();

        settings.FixedSizes.Count.ShouldBe(4);
        settings.LastFixedSize.ShouldBeNull();
        settings.HotkeyFixedSize.ShouldBe("Ctrl+Shift+D8");
    }

    [Fact]
    public void NullWerteInDerDatei_WerdenNormalisiert()
    {
        var settings = JsonSerializer.Deserialize<AppSettings>("{\"FixedSizes\":null,\"HotkeyFixedSize\":null}")!.Normalized();

        settings.FixedSizes.ShouldBe(FixedSizeList.Default());
        settings.HotkeyFixedSize.ShouldBe("Ctrl+Shift+D8");
    }

    [Fact]
    public void Normalisierung_EntferntUngueltigeDoppelteUndZuVieleEintraege()
    {
        var list = new FixedSizeList(
            [new SizeI(0, 10), new SizeI(10, -1), new SizeI(100000, 10), new SizeI(640, 480), new SizeI(640, 480), .. Enumerable.Range(1, 30).Select(i => new SizeI(100 + i, 100))]);

        var settings = (new AppSettings() with { FixedSizes = list, LastFixedSize = new SizeI(0, 0) }).Normalized();

        settings.FixedSizes.Count.ShouldBe(FixedSizeList.MaxCount);
        settings.FixedSizes[0].ShouldBe(new SizeI(640, 480));
        settings.FixedSizes.Distinct().Count().ShouldBe(settings.FixedSizes.Count);
        settings.LastFixedSize.ShouldBeNull();
    }

    [Fact]
    public void LeereFavoritenListeBleibtLeer()
    {
        var settings = (new AppSettings() with { FixedSizes = [] }).Normalized();

        settings.FixedSizes.ShouldBeEmpty();
    }

    [Fact]
    public void Roundtrip_MitGroessenAlsZahlenlisten()
    {
        var settings = new AppSettings() with { LastFixedSize = new SizeI(1366, 768), FixedSizes = [new SizeI(640, 360)] };

        var json = JsonSerializer.Serialize(settings);
        json.ShouldContain("\"LastFixedSize\":[1366,768]");
        json.ShouldContain("\"FixedSizes\":[[640,360]]");

        var back = JsonSerializer.Deserialize<AppSettings>(json)!.Normalized();
        back.LastFixedSize.ShouldBe(new SizeI(1366, 768));
        back.FixedSizes.ShouldBe([new SizeI(640, 360)]);
    }

    [Fact]
    public void Aufnahmemodus_HatHotkeyKommandozeileNameUndStrings()
    {
        var settings = new AppSettings();
        settings.GetHotkey(CaptureMode.FixedSize).ShouldBe("Ctrl+Shift+D8");
        settings.WithHotkey(CaptureMode.FixedSize, "Alt+F").HotkeyFixedSize.ShouldBe("Alt+F");
        settings.WithHotkey(CaptureMode.FixedSize, "Alt+F").HotkeyLastRegion.ShouldBe(settings.HotkeyLastRegion);
        CommandLineParser.Parse(["--capture", "fixed"]).Capture.ShouldBe(CaptureMode.FixedSize);
        CaptureModeNames.Get(CaptureMode.FixedSize).ShouldBe(Strings.Mode_FixedSize);
        Strings.Mode_FixedSize.ShouldNotBe("Mode_FixedSize");
        Strings.Overlay_HintFixedSize.ShouldNotBe("Overlay_HintFixedSize");
        Strings.SizeBar_Free.ShouldNotBe("SizeBar_Free");
        ((int)CaptureMode.FixedSize).ShouldBe(((int)CaptureMode.LastRegion) + 1);
    }
}

public sealed class FixedSizeCoordinatorTests
{
    private static (CaptureCoordinator Coordinator, ISelectionService Selection, FakeSettings Settings, List<CaptureResultContext> Results) Create(SelectionResult? selected, AppSettings? settings = null)
    {
        var monitors = new[] { new MonitorInfo(1, new PixelRect(0, 0, 2000, 1200), new PixelRect(0, 0, 2000, 1200), 96, 96, true, "M") };
        var capture = Substitute.For<IScreenCaptureService>();
        capture.CaptureVirtualScreen(Arg.Any<bool>()).Returns(_ => new ScreenSnapshot(new PixelBuffer(2000, 1200), 0, 0, monitors));
        var monitorService = Substitute.For<IMonitorService>();
        monitorService.GetMonitorAtCursor().Returns(monitors[0]);
        var selection = Substitute.For<ISelectionService>();
        selection.SelectAsync(Arg.Any<ScreenSnapshot>(), Arg.Any<CaptureMode>(), Arg.Any<SelectionOptions>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(selected));
        selection.SelectAsync(Arg.Any<ScreenSnapshot>(), Arg.Any<CaptureMode>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(selected));
        var visibility = Substitute.For<IWindowVisibilityService>();
        visibility.HideAll().Returns(Substitute.For<IDisposable>());
        var results = new List<CaptureResultContext>();
        var action = Substitute.For<IPostCaptureAction>();
        action.ExecuteAsync(Arg.Do<CaptureResultContext>(results.Add)).Returns(Task.CompletedTask);
        var fake = new FakeSettings { Current = settings ?? new AppSettings() };

        var coordinator = new CaptureCoordinator(
            capture,
            monitorService,
            Substitute.For<IWindowContentCapture>(),
            visibility,
            Substitute.For<ICountdownService>(),
            selection,
            [action],
            fake,
            Substitute.For<IDialogService>(),
            NullLogger<CaptureCoordinator>.Instance);
        return (coordinator, selection, fake, results);
    }

    [Fact]
    public async Task OhneGespeicherteGroesse_StartetMit1280Mal720()
    {
        var t = Create(new SelectionResult(new PixelRect(10, 10, 1280, 720), FixedSize: new SizeI(1280, 720)));

        await t.Coordinator.StartAsync(new CaptureRequest(CaptureMode.FixedSize));

        await t.Selection.Received(1).SelectAsync(
            Arg.Any<ScreenSnapshot>(),
            CaptureMode.Rectangle,
            Arg.Is<SelectionOptions>(o => o.FixedSize == new SizeI(1280, 720) && o.ShowSizeBar),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ErgebnisHatExaktDieMasseUndMerktDieGroesse()
    {
        var t = Create(new SelectionResult(new PixelRect(100, 50, 801, 451), FixedSize: new SizeI(801, 451)));

        await t.Coordinator.StartAsync(new CaptureRequest(CaptureMode.FixedSize));

        t.Results.Count.ShouldBe(1);
        t.Results[0].Document.BaseImage.Width.ShouldBe(801);
        t.Results[0].Document.BaseImage.Height.ShouldBe(451);
        t.Results[0].Mode.ShouldBe(CaptureMode.FixedSize);
        t.Settings.Current.LastFixedSize.ShouldBe(new SizeI(801, 451));
    }

    [Fact]
    public async Task HotkeyStartetMitDerZuletztGenutztenGroesse()
    {
        var t = Create(new SelectionResult(new PixelRect(0, 0, 640, 360), FixedSize: new SizeI(640, 360)), new AppSettings { LastFixedSize = new SizeI(640, 360) });

        await t.Coordinator.StartAsync(new CaptureRequest(CaptureMode.FixedSize));

        await t.Selection.Received(1).SelectAsync(
            Arg.Any<ScreenSnapshot>(),
            CaptureMode.Rectangle,
            Arg.Is<SelectionOptions>(o => o.FixedSize == new SizeI(640, 360)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task NormaleRechteckaufnahme_BeginntFreiAuchMitGemerkterGroesse()
    {
        var t = Create(new SelectionResult(new PixelRect(0, 0, 100, 100)), new AppSettings { LastFixedSize = new SizeI(640, 360) });

        await t.Coordinator.StartAsync(new CaptureRequest(CaptureMode.Rectangle));

        await t.Selection.Received(1).SelectAsync(Arg.Any<ScreenSnapshot>(), CaptureMode.Rectangle, Arg.Any<CancellationToken>());
        await t.Selection.DidNotReceive().SelectAsync(Arg.Any<ScreenSnapshot>(), Arg.Any<CaptureMode>(), Arg.Any<SelectionOptions>(), Arg.Any<CancellationToken>());
        t.Settings.Current.LastFixedSize.ShouldBe(new SizeI(640, 360));
    }

    [Fact]
    public async Task FesteGroesseAusDerLeisteDerRechteckaufnahme_WirdGemerkt()
    {
        var t = Create(new SelectionResult(new PixelRect(0, 0, 777, 333), FixedSize: new SizeI(777, 333)));

        await t.Coordinator.StartAsync(new CaptureRequest(CaptureMode.Rectangle));

        t.Settings.Current.LastFixedSize.ShouldBe(new SizeI(777, 333));
    }

    [Fact]
    public async Task Abbruch_LiefertNichtsUndAendertNichts()
    {
        var t = Create(null);

        await t.Coordinator.StartAsync(new CaptureRequest(CaptureMode.FixedSize));

        t.Results.ShouldBeEmpty();
        t.Settings.Current.LastFixedSize.ShouldBeNull();
    }
}
