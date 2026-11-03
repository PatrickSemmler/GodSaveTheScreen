#pragma warning disable xUnit1051 // Die Tests brauchen keine Abbruchbarkeit
using System.IO;
using GodSaveTheScreen.App.Capture;
using GodSaveTheScreen.App.Resources;
using GodSaveTheScreen.App.Services;
using GodSaveTheScreen.Capture;
using GodSaveTheScreen.Core.Annotations;
using GodSaveTheScreen.Core.Capture;
using GodSaveTheScreen.Core.Geometry;
using GodSaveTheScreen.Core.Imaging;
using GodSaveTheScreen.Core.Services;
using GodSaveTheScreen.Core.Settings;
using GodSaveTheScreen.Rendering;
using NSubstitute;

namespace GodSaveTheScreen.App.Tests;

/// <summary>Mauszeiger als Bildobjekt: Platzierung, Einfügen bei der Aufnahme, Export und Projekt.</summary>
public sealed class CursorObjectTests : IDisposable
{
    private static readonly PixelRect Area = new(0, 0, 100, 100);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "gsts-cursor-" + Guid.NewGuid().ToString("N"));

    public CursorObjectTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private static CapturedCursor Cursor(int x, int y, int hotspotX = 0, int hotspotY = 0, int size = 10)
    {
        var image = new PixelBuffer(size, size);
        for (var i = 0; i < image.Pixels.Length; i++)
        {
            image.Pixels[i] = 255; // weiß, deckend
        }

        return new CapturedCursor(image, x, y, hotspotX, hotspotY);
    }

    [Fact]
    public void Place_MittenImBild_BehaeltGroesseUndLage()
    {
        var placed = CursorPlacement.Place(Cursor(20, 30), Area);

        placed.ShouldNotBeNull();
        placed.Rect.ShouldBe(new RectD(20, 30, 10, 10));
        placed.Image.Width.ShouldBe(10);
        placed.Image.Height.ShouldBe(10);
    }

    [Theory]
    [InlineData(95, 40, 0, 0, 95, 40, 5, 10)] // rechts überstehend
    [InlineData(-4, 40, 4, 4, 0, 40, 6, 10)] // links überstehend, Spitze am Rand
    [InlineData(40, 95, 0, 0, 40, 95, 10, 5)] // unten überstehend
    [InlineData(40, -4, 4, 4, 40, 0, 10, 6)] // oben überstehend
    public void Place_UeberstehendAnJederKante_WirdBeschnitten(int x, int y, int hotspotX, int hotspotY, int left, int top, int width, int height)
    {
        var placed = CursorPlacement.Place(Cursor(x, y, hotspotX, hotspotY), Area);

        placed.ShouldNotBeNull();
        placed.Rect.ShouldBe(new RectD(left, top, width, height));
        placed.Image.Width.ShouldBe(width);
        placed.Image.Height.ShouldBe(height);
        new PixelRect(0, 0, 100, 100).ToRectD().Contains(placed.Rect.TopLeft).ShouldBeTrue();
    }

    [Theory]
    [InlineData(100, 50)] // rechts neben dem Bild
    [InlineData(-1, 50)]
    [InlineData(50, 100)]
    [InlineData(50, -1)]
    public void Place_SpitzeAusserhalb_EntfaelltDasObjekt(int hotspotScreenX, int hotspotScreenY)
    {
        CursorPlacement.Place(Cursor(hotspotScreenX, hotspotScreenY), Area).ShouldBeNull();
    }

    [Fact]
    public void Place_NegativeVirtuelleKoordinaten_RechnetRelativZumBildUrsprung()
    {
        var area = new PixelRect(-1920, 100, 100, 100);

        var placed = CursorPlacement.Place(Cursor(-1900, 120), area);

        placed.ShouldNotBeNull();
        placed.Rect.ShouldBe(new RectD(20, 20, 10, 10));
    }

    [Fact]
    public void Place_Freiform_NurMitSpitzeImPolygon()
    {
        PointD[] triangle = [new(0, 0), new(100, 0), new(0, 100)];

        CursorPlacement.Place(Cursor(10, 10), Area, triangle).ShouldNotBeNull();
        CursorPlacement.Place(Cursor(80, 80), Area, triangle).ShouldBeNull();
    }

    private static (TestCoordinator T, List<CaptureResultContext> Results) CreateCoordinator(bool captureCursor, CapturedCursor? cursor, SelectionResult? selection = null)
    {
        var settings = new FakeSettings { Current = new AppSettings { CaptureCursor = captureCursor } };
        var results = new List<CaptureResultContext>();
        var action = Substitute.For<IPostCaptureAction>();
        action.ExecuteAsync(Arg.Do<CaptureResultContext>(results.Add)).Returns(Task.CompletedTask);
        var t = TestCoordinator.Create(settings, action);
        var monitor = new MonitorInfo(1, new PixelRect(0, 0, 100, 100), new PixelRect(0, 0, 100, 100), 96, 96, true, "M");
        t.Capture.CaptureVirtualScreen(Arg.Any<bool>())
            .Returns(call => new ScreenSnapshot(new PixelBuffer(100, 100), 0, 0, [monitor], null, call.Arg<bool>() ? cursor : null));
        if (selection is not null)
        {
            t.Selection.SelectAsync(Arg.Any<ScreenSnapshot>(), Arg.Any<CaptureMode>(), Arg.Any<CancellationToken>()).Returns(selection);
        }

        return (t, results);
    }

    [Fact]
    public async Task Aufnahme_MitEinstellung_FuegtGenauEinObjektEin()
    {
        var (t, results) = CreateCoordinator(captureCursor: true, Cursor(40, 50));

        await t.Coordinator.StartAsync(new CaptureRequest(CaptureMode.FullScreen));

        var document = results.ShouldHaveSingleItem().Document;
        var cursor = document.Annotations.ShouldHaveSingleItem().ShouldBeOfType<ImageAnnotation>();
        cursor.Name.ShouldBe(Strings.Cursor_ObjectName);
        cursor.Rect.ShouldBe(new RectD(40, 50, 10, 10));
        cursor.OriginalSize.ShouldBe(new SizeD(10, 10));
        cursor.Source!.Format.ShouldBe(ImageAssetFormat.Png);
        document.Undo.CanUndo.ShouldBeFalse();
        t.Capture.Received(1).CaptureVirtualScreen(true);
    }

    [Fact]
    public async Task Aufnahme_OhneEinstellung_HatKeinObjekt()
    {
        var (t, results) = CreateCoordinator(captureCursor: false, Cursor(40, 50));

        await t.Coordinator.StartAsync(new CaptureRequest(CaptureMode.FullScreen));

        results.ShouldHaveSingleItem().Document.Annotations.ShouldBeEmpty();
        t.Capture.Received(1).CaptureVirtualScreen(false);
    }

    [Fact]
    public async Task Aufnahme_BasisbildEnthaeltDenZeigerNie()
    {
        var (t, results) = CreateCoordinator(captureCursor: true, Cursor(40, 50));

        await t.Coordinator.StartAsync(new CaptureRequest(CaptureMode.FullScreen));

        results.Single().Document.BaseImage.Pixels.All(b => b == 0).ShouldBeTrue();
    }

    [Fact]
    public async Task Aufnahme_ZeigerAmRand_BildgroesseBleibtDerBereich()
    {
        var (t, results) = CreateCoordinator(captureCursor: true, Cursor(95, 95));

        await t.Coordinator.StartAsync(new CaptureRequest(CaptureMode.FullScreen));

        var document = results.Single().Document;
        document.BaseImage.Width.ShouldBe(100);
        document.CanvasBounds.ShouldBe(new PixelRect(0, 0, 100, 100));
        document.EffectiveBounds.ShouldBe(new PixelRect(0, 0, 100, 100));
        new DocumentExporter().Render(document).Width.ShouldBe(100);
    }

    [Fact]
    public async Task Aufnahme_Rechteck_PositionRelativZumAuswahlursprung()
    {
        var (t, results) = CreateCoordinator(captureCursor: true, Cursor(30, 40), new SelectionResult(new PixelRect(20, 30, 50, 40)));

        await t.Coordinator.StartAsync(new CaptureRequest(CaptureMode.Rectangle));

        var cursor = results.Single().Document.Annotations.ShouldHaveSingleItem().ShouldBeOfType<ImageAnnotation>();
        cursor.Rect.ShouldBe(new RectD(10, 10, 10, 10));
    }

    [Fact]
    public async Task Aufnahme_SpitzeAusserhalbDerAuswahl_HatKeinObjekt()
    {
        var (t, results) = CreateCoordinator(captureCursor: true, Cursor(5, 5), new SelectionResult(new PixelRect(20, 30, 50, 40)));

        await t.Coordinator.StartAsync(new CaptureRequest(CaptureMode.Rectangle));

        results.Single().Document.Annotations.ShouldBeEmpty();
    }

    [Fact]
    public async Task Aufnahme_Text_FordertKeinenZeigerAn()
    {
        var (t, _) = CreateCoordinator(captureCursor: true, Cursor(40, 50), new SelectionResult(new PixelRect(0, 0, 50, 40)));

        await t.Coordinator.StartAsync(new CaptureRequest(CaptureMode.Text));

        t.Capture.Received(1).CaptureVirtualScreen(false);
    }

    [StaFact]
    public async Task Export_EnthaeltDenZeigerUndNachDemLoeschenNichtMehr()
    {
        var (t, results) = CreateCoordinator(captureCursor: true, Cursor(40, 50));
        await t.Coordinator.StartAsync(new CaptureRequest(CaptureMode.FullScreen));
        var document = results.Single().Document;
        var exporter = new DocumentExporter();

        var with = exporter.Render(document);
        document.Annotations.Clear();
        var without = exporter.Render(document);

        var index = ((55 * with.Width) + 45) * PixelBuffer.BytesPerPixel;
        with.Pixels[index + 3].ShouldBe((byte)255);
        with.Pixels[index].ShouldBe((byte)255);
        without.Pixels[index + 3].ShouldBe((byte)0);
    }

    [StaFact]
    public async Task Projekt_Roundtrip_BehaeltDasObjekt_GleicheZeigerTeilenEinenEintrag()
    {
        var (t, results) = CreateCoordinator(captureCursor: true, Cursor(40, 50));
        await t.Coordinator.StartAsync(new CaptureRequest(CaptureMode.FullScreen));
        var document = results.Single().Document;
        var first = (ImageAnnotation)document.Annotations.Single();
        document.Annotations.Add(new ImageAnnotation { Source = first.Source, Rect = new RectD(70, 10, 10, 10), OriginalSize = first.OriginalSize, Name = first.Name });
        var service = new ProjectService(new DocumentExporter(), new ImageCodecService());
        var path = Path.Combine(_directory, "cursor.gsts");

        await service.SaveAsync(document, path);
        var loaded = (await service.LoadAsync(path)).Document;

        loaded.Annotations.Count.ShouldBe(2);
        loaded.Annotations.ShouldAllBe(a => a is ImageAnnotation);
        ((ImageAnnotation)loaded.Annotations[0]).Source.ShouldBe(first.Source);
        using var zip = System.IO.Compression.ZipFile.OpenRead(path);
        zip.Entries.Count(e => e.FullName.StartsWith("image-", StringComparison.Ordinal)).ShouldBe(1);
    }
}
