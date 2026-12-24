#pragma warning disable xUnit1051 // Die Tests brauchen keine Abbruchbarkeit
using System.IO;
using GodSaveTheScreen.App.Capture;
using GodSaveTheScreen.App.Services;
using GodSaveTheScreen.Capture;
using GodSaveTheScreen.Core.Annotations;
using GodSaveTheScreen.Core.Capture;
using GodSaveTheScreen.Core.Geometry;
using GodSaveTheScreen.Core.Imaging;
using GodSaveTheScreen.Core.Project;
using GodSaveTheScreen.Core.Services;
using GodSaveTheScreen.Core.Settings;
using GodSaveTheScreen.Rendering;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using CaptureMode = GodSaveTheScreen.Core.Capture.CaptureMode;

namespace GodSaveTheScreen.App.Tests;

internal static class AfterCaptureSamples
{
    public static CaptureResultContext Context(int width = 4, int height = 3) =>
        new(new ImageDocument(new PixelBuffer(width, height)), CaptureMode.Rectangle, null, new DateTimeOffset(2026, 11, 3, 10, 0, 0, TimeSpan.Zero));

    public static CaptureResultSession Session(bool copied = false, string? saved = null)
    {
        var context = Context();
        context.IsCopied = copied;
        context.SavedPath = saved;
        return new CaptureResultSession(context, context.Document.BaseImage);
    }
}

public sealed class PresentCaptureActionTests
{
    private static (PresentCaptureAction Action, IEditorService Editors, ICaptureResultPresenter Presenter) Create(AfterCaptureSetting setting)
    {
        var editors = Substitute.For<IEditorService>();
        var presenter = Substitute.For<ICaptureResultPresenter>();
        var settings = new FakeSettings { Current = new AppSettings { AfterCapture = setting } };
        return (new PresentCaptureAction(settings, editors, new DocumentExporter(), presenter), editors, presenter);
    }

    [Fact]
    public async Task Editor_OeffnetEditorOhneHinweis()
    {
        var (action, editors, presenter) = Create(AfterCaptureSetting.Editor);
        var context = AfterCaptureSamples.Context();

        await action.ExecuteAsync(context);

        editors.Received(1).Open(context.Document);
        await presenter.DidNotReceive().PresentAsync(Arg.Any<CaptureResultSession>(), Arg.Any<CaptureSurface>());
    }

    [Theory]
    [InlineData(AfterCaptureSetting.Notification, CaptureSurface.Toast)]
    [InlineData(AfterCaptureSetting.Menu, CaptureSurface.Menu)]
    public async Task HinweisUndMenue_OeffnenKeinenEditor(AfterCaptureSetting setting, CaptureSurface surface)
    {
        var (action, editors, presenter) = Create(setting);
        var context = AfterCaptureSamples.Context();
        context.IsCopied = true;
        context.SavedPath = @"C:\x.png";

        await action.ExecuteAsync(context);

        editors.DidNotReceive().Open(Arg.Any<ImageDocument>());
        await presenter.Received(1).PresentAsync(
            Arg.Is<CaptureResultSession>(s => s.Document == context.Document && s.IsCopied && s.SavedPath == @"C:\x.png"),
            surface);
    }
}

public sealed class CaptureResultSessionTests
{
    [Fact]
    public void NeueAufnahme_IstUngesichert()
    {
        AfterCaptureSamples.Session().IsSecured.ShouldBeFalse();
    }

    [Fact]
    public void KopierenSpeichernUndEditor_SichernDasBild()
    {
        var copied = AfterCaptureSamples.Session();
        copied.MarkCopied();
        var saved = AfterCaptureSamples.Session();
        saved.MarkSaved(@"C:\a.png");
        var edited = AfterCaptureSamples.Session();
        edited.MarkInEditor();

        copied.IsSecured.ShouldBeTrue();
        saved.IsSecured.ShouldBeTrue();
        edited.IsSecured.ShouldBeTrue();
    }

    [Fact]
    public void KetteSicherungen_WerdenUebernommen()
    {
        AfterCaptureSamples.Session(copied: true).IsSecured.ShouldBeTrue();
        AfterCaptureSamples.Session(saved: @"C:\a.png").IsSecured.ShouldBeTrue();
    }

    [Fact]
    public void Aenderung_LoestChangedAus()
    {
        var session = AfterCaptureSamples.Session();
        var raised = 0;
        session.Changed += (_, _) => raised++;

        session.MarkCopied();

        raised.ShouldBe(1);
    }
}

public sealed class CaptureDestinationTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "gsts-dest-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public async Task Kopieren_LegtBildAblageUndSichert()
    {
        var clipboard = Substitute.For<IClipboardService>();
        var session = AfterCaptureSamples.Session();

        (await new CopyDestination(clipboard).ExecuteAsync(session)).ShouldBeTrue();

        clipboard.Received(1).SetImage(session.Image);
        session.IsCopied.ShouldBeTrue();
    }

    [Fact]
    public async Task Bearbeiten_OeffnetDasselbeDokument()
    {
        var editors = Substitute.For<IEditorService>();
        var session = AfterCaptureSamples.Session();

        await new EditDestination(editors).ExecuteAsync(session);

        editors.Received(1).Open(session.Document);
        session.IsInEditor.ShouldBeTrue();
    }

    [StaFact]
    public async Task Speichern_SchreibtDateiUndMerktPfad()
    {
        var settings = new FakeSettings { Current = new AppSettings { AutoSaveDirectory = _directory, FileNamePattern = "Test" } };
        var session = AfterCaptureSamples.Session();

        await new SaveDestination(settings, NullLogger<SaveDestination>.Instance).ExecuteAsync(session);

        session.SavedPath.ShouldBe(Path.Combine(_directory, "Test.png"));
        File.Exists(session.SavedPath).ShouldBeTrue();
        session.IsSecured.ShouldBeTrue();
    }

    [StaFact]
    public async Task Speichern_GleichzeitigeAufrufe_UeberschreibenNichtsUndVerdoppelnNichts()
    {
        var settings = new FakeSettings { Current = new AppSettings { AutoSaveDirectory = _directory, FileNamePattern = "Test" } };
        var destination = new SaveDestination(settings, NullLogger<SaveDestination>.Instance);
        var first = AfterCaptureSamples.Session();
        var second = AfterCaptureSamples.Session();

        // Kodiert wird im Hintergrund: alle Aufrufe starten, bevor die erste Datei sicher existiert.
        await Task.WhenAll(destination.SaveAsync(first), destination.SaveAsync(first), destination.SaveAsync(second));

        first.SavedPath.ShouldNotBe(second.SavedPath);
        Directory.GetFiles(_directory).Length.ShouldBe(2);
    }

    [Fact]
    public async Task GrosseBilder_WerdenImHintergrundKodiertUndBleibenPixelgleich()
    {
        var image = new PixelBuffer(1920, 4096);
        new Random(1).NextBytes(image.Pixels);
        var path = Path.Combine(_directory, "gross.png");
        var codec = new ImageCodecService();

        var save = codec.SaveAsync(image, 96, 96, path, new ImageSaveOptions(ImageFormatSetting.Png));

        save.IsCompleted.ShouldBeFalse("das Kodieren darf den Aufrufer nicht aufhalten");
        await save;
        var loaded = await codec.LoadAsync(path);
        loaded.Image.Pixels.AsSpan().SequenceEqual(image.Pixels).ShouldBeTrue();
    }

    [StaFact]
    public async Task Speichern_Fehler_LaesstBildUngesichert()
    {
        Directory.CreateDirectory(_directory);
        var blocker = Path.Combine(_directory, "datei");
        await File.WriteAllTextAsync(blocker, "x");
        var settings = new FakeSettings { Current = new AppSettings { AutoSaveDirectory = blocker } };
        var session = AfterCaptureSamples.Session();

        await Should.ThrowAsync<Exception>(() => new SaveDestination(settings, NullLogger<SaveDestination>.Instance).ExecuteAsync(session));

        session.IsSecured.ShouldBeFalse();
        session.SavedPath.ShouldBeNull();
    }

    [StaFact]
    public async Task SpeichernUnter_Abbruch_LaesstBildUngesichert()
    {
        var dialogs = Substitute.For<IDialogService>();
        dialogs.PickDocumentSavePath(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<ImageFormatSetting>(), Arg.Any<bool>()).Returns((ValueTuple<string, ImageFormatSetting?>?)null);
        var destination = new SaveAsDestination(new FakeSettings(), dialogs, Substitute.For<IProjectService>());
        var session = AfterCaptureSamples.Session();

        (await destination.ExecuteAsync(session)).ShouldBeFalse();

        session.IsSecured.ShouldBeFalse();
    }

    [StaFact]
    public async Task SpeichernUnter_Bildformat_SchreibtDatei()
    {
        var target = Path.Combine(_directory, "x.png");
        Directory.CreateDirectory(_directory);
        var dialogs = Substitute.For<IDialogService>();
        dialogs.PickDocumentSavePath(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<ImageFormatSetting>(), Arg.Any<bool>())
            .Returns((target, (ImageFormatSetting?)ImageFormatSetting.Png));
        var destination = new SaveAsDestination(new FakeSettings(), dialogs, Substitute.For<IProjectService>());
        var session = AfterCaptureSamples.Session();

        (await destination.ExecuteAsync(session)).ShouldBeTrue();

        File.Exists(target).ShouldBeTrue();
        session.SavedPath.ShouldBe(target);
    }

    [Fact]
    public void Tasten_SindEindeutigUndGesetzt()
    {
        var destinations = new ICaptureDestination[]
        {
            new EditDestination(Substitute.For<IEditorService>()),
            new CopyDestination(Substitute.For<IClipboardService>()),
            new SaveDestination(new FakeSettings(), NullLogger<SaveDestination>.Instance),
            new SaveAsDestination(new FakeSettings(), Substitute.For<IDialogService>(), Substitute.For<IProjectService>()),
        };

        destinations.Select(d => d.Key).Distinct().Count().ShouldBe(4);
        destinations.ShouldAllBe(d => d.Key != System.Windows.Input.Key.None && d.Name.Length > 0);
    }
}

public sealed class CaptureChainTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "gsts-chain-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [StaFact]
    public async Task Objekte_LandenInZwischenablageUndDatei()
    {
        var context = AfterCaptureSamples.Context(100, 80);
        context.Document.Annotations.Add(new RectangleAnnotation { Rect = new RectD(10, 10, 40, 30), Fill = ArgbColor.Red, Stroke = new StrokeStyle(ArgbColor.Red, 0) });
        var settings = new FakeSettings { Current = new AppSettings { CopyToClipboard = true, AutoSave = true, AutoSaveDirectory = _directory, FileNamePattern = "Obj" } };
        var clipboard = Substitute.For<IClipboardService>();
        PixelBuffer? copied = null;
        clipboard.When(c => c.SetImage(Arg.Any<PixelBuffer>())).Do(call => copied = call.Arg<PixelBuffer>());
        var exporter = new DocumentExporter();

        await new CopyToClipboardAction(settings, clipboard, exporter).ExecuteAsync(context);
        await new AutoSaveAction(settings, Substitute.For<INotificationService>(), exporter, NullLogger<AutoSaveAction>.Instance).ExecuteAsync(context);

        copied.ShouldNotBeNull();
        Pixel(copied, 20, 20).ShouldBe(ArgbColor.Red);
        Pixel(context.Document.BaseImage, 20, 20).ShouldNotBe(ArgbColor.Red);
        context.IsCopied.ShouldBeTrue();
        context.SavedPath.ShouldBe(Path.Combine(_directory, "Obj.png"));
        File.Exists(context.SavedPath).ShouldBeTrue();
    }

    private static ArgbColor Pixel(PixelBuffer buffer, int x, int y)
    {
        var i = (y * buffer.Stride) + (x * PixelBuffer.BytesPerPixel);
        return new ArgbColor(buffer.Pixels[i + 3], buffer.Pixels[i + 2], buffer.Pixels[i + 1], buffer.Pixels[i]);
    }

    [StaFact]
    public async Task AutoSpeichern_MeldetNurImEditorModusInDerTaskleiste()
    {
        foreach (var (mode, expected) in new[] { (AfterCaptureSetting.Editor, 1), (AfterCaptureSetting.Notification, 0), (AfterCaptureSetting.Menu, 0) })
        {
            var settings = new FakeSettings { Current = new AppSettings { AutoSave = true, AutoSaveDirectory = _directory, FileNamePattern = "M" + mode, AfterCapture = mode } };
            var notifications = Substitute.For<INotificationService>();

            await new AutoSaveAction(settings, notifications, new DocumentExporter(), NullLogger<AutoSaveAction>.Instance).ExecuteAsync(AfterCaptureSamples.Context());

            notifications.Received(expected).ShowSaved(Arg.Any<string>());
        }
    }
}

public sealed class CaptureToastHostTests
{
    private sealed class FakeToast : ICaptureToastView
    {
        public FakeToast(CaptureResultSession session) => Session = session;

        public CaptureResultSession Session { get; }

        public bool Closed { get; private set; }

        public bool Shown { get; private set; }

        public PixelRect Rect { get; private set; }

        public event Action<ICaptureToastView, ICaptureDestination>? DestinationInvoked;

        public event Action<ICaptureToastView>? CloseRequested;

        public event Action<ICaptureToastView>? Expired;

        public void Show() => Shown = true;

        public void Close() => Closed = true;

        public void MoveTo(PixelRect rect) => Rect = rect;

        public void Expire() => Expired?.Invoke(this);

        public void RequestClose() => CloseRequested?.Invoke(this);

        public void Invoke(ICaptureDestination destination) => DestinationInvoked?.Invoke(this, destination);
    }

    private sealed class FakeMenu : ICaptureMenuView
    {
        public FakeMenu(CaptureResultSession session) => Session = session;

        public CaptureResultSession Session { get; }

        public bool Closed { get; private set; }

        public event Action<ICaptureMenuView, ICaptureDestination>? DestinationInvoked;

        public event Action<ICaptureMenuView>? DiscardRequested;

        public event Action<ICaptureMenuView>? Deactivated;

        public void Show(MonitorInfo monitor)
        {
        }

        public void Close() => Closed = true;

        public void Lose() => Deactivated?.Invoke(this);

        public void Discard() => DiscardRequested?.Invoke(this);

        public void Invoke(ICaptureDestination destination) => DestinationInvoked?.Invoke(this, destination);
    }

    private sealed class FakeViews : ICaptureResultViewFactory
    {
        public List<FakeToast> Toasts { get; } = [];

        public List<FakeMenu> Menus { get; } = [];

        public ICaptureToastView CreateToast(CaptureResultSession session, IReadOnlyList<ICaptureDestination> destinations)
        {
            var toast = new FakeToast(session);
            Toasts.Add(toast);
            return toast;
        }

        public ICaptureMenuView CreateMenu(CaptureResultSession session, IReadOnlyList<ICaptureDestination> destinations)
        {
            var menu = new FakeMenu(session);
            Menus.Add(menu);
            return menu;
        }
    }

    private sealed class FakeSaver : ICaptureSessionSaver
    {
        public List<CaptureResultSession> Saved { get; } = [];

        public bool Fail { get; set; }

        public Task SaveAsync(CaptureResultSession session)
        {
            if (Fail)
            {
                throw new IOException("voll");
            }

            Saved.Add(session);
            session.MarkSaved(@"C:\gespeichert.png");
            return Task.CompletedTask;
        }
    }

    private sealed class Rig
    {
        public Rig(bool confirm = true)
        {
            Monitors = Substitute.For<IMonitorService>();
            Monitors.GetMonitorAtCursor().Returns(new MonitorInfo(1, new PixelRect(0, 0, 1920, 1080), new PixelRect(0, 0, 1920, 1040), 96, 96, true, "M"));
            Dialogs = Substitute.For<IDialogService>();
            Dialogs.Confirm(Arg.Any<string>(), Arg.Any<string>()).Returns(confirm);
            Destination = Substitute.For<ICaptureDestination>();
            Destination.Id.Returns("x");
            Destination.ExecuteAsync(Arg.Any<CaptureResultSession>()).Returns(true);
            Host = new CaptureToastHost(Views, [Destination], Saver, Monitors, Dialogs, NullLogger<CaptureToastHost>.Instance);
        }

        public FakeViews Views { get; } = new();

        public FakeSaver Saver { get; } = new();

        public IMonitorService Monitors { get; }

        public IDialogService Dialogs { get; }

        public ICaptureDestination Destination { get; }

        public CaptureToastHost Host { get; }
    }

    [Fact]
    public async Task Hinweise_StapelnSichUntenRechts()
    {
        var rig = new Rig();

        await rig.Host.PresentAsync(AfterCaptureSamples.Session(copied: true), CaptureSurface.Toast);
        await rig.Host.PresentAsync(AfterCaptureSamples.Session(copied: true), CaptureSurface.Toast);

        var first = rig.Views.Toasts[0];
        var second = rig.Views.Toasts[1];
        first.Shown.ShouldBeTrue();
        second.Rect.Bottom.ShouldBeLessThan(1040);
        second.Rect.Right.ShouldBeLessThan(1920);
        second.Rect.Bottom.ShouldBe(1040 - 16);
        first.Rect.Bottom.ShouldBeLessThan(second.Rect.Y);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Menue_VerwerfenRueckfrage_FokusverlustWaehrendderFrageLaesstDasMenueBestehen(bool confirm)
    {
        var rig = new Rig();
        await rig.Host.PresentAsync(AfterCaptureSamples.Session(), CaptureSurface.Menu);
        var menu = rig.Views.Menus[0];
        var closedDuringQuestion = true;
        rig.Dialogs.Confirm(Arg.Any<string>(), Arg.Any<string>()).Returns(_ =>
        {
            menu.Lose();
            closedDuringQuestion = menu.Closed;
            return confirm;
        });

        menu.Discard();

        closedDuringQuestion.ShouldBeFalse();
        menu.Closed.ShouldBe(confirm);
        rig.Host.Toasts.ShouldBeEmpty();
        (rig.Host.Menu is null).ShouldBe(confirm);

        if (!confirm)
        {
            // Danach wandelt ein Klick daneben das Menü weiterhin in einen Hinweis um.
            menu.Lose();
            rig.Host.Toasts.Count.ShouldBe(1);
        }
    }

    [Fact]
    public async Task Ueberlauf_SpeichertNurUngesicherteUndSchliesstDenAeltesten()
    {
        var rig = new Rig();
        var unsecured = AfterCaptureSamples.Session();
        await rig.Host.PresentAsync(unsecured, CaptureSurface.Toast);
        for (var i = 0; i < CaptureToastHost.MaxToasts - 1; i++)
        {
            await rig.Host.PresentAsync(AfterCaptureSamples.Session(copied: true), CaptureSurface.Toast);
        }

        await rig.Host.PresentAsync(AfterCaptureSamples.Session(copied: true), CaptureSurface.Toast);

        rig.Saver.Saved.ShouldBe([unsecured]);
        rig.Host.Toasts.Count.ShouldBe(CaptureToastHost.MaxToasts);
        rig.Views.Toasts[0].Closed.ShouldBeTrue();
        rig.Host.Toasts.ShouldNotContain(rig.Views.Toasts[0]);
    }

    [Fact]
    public async Task Ueberlauf_GesichertesBild_WirdNichtErneutGespeichert()
    {
        var rig = new Rig();
        for (var i = 0; i < CaptureToastHost.MaxToasts + 1; i++)
        {
            await rig.Host.PresentAsync(AfterCaptureSamples.Session(copied: true), CaptureSurface.Toast);
        }

        rig.Saver.Saved.ShouldBeEmpty();
        rig.Views.Toasts[0].Closed.ShouldBeTrue();
    }

    [Fact]
    public async Task Ueberlauf_MitFehlgeschlagenemSpeichern_VerliertKeinBild()
    {
        var rig = new Rig();
        rig.Saver.Fail = true;
        var first = AfterCaptureSamples.Session();
        await rig.Host.PresentAsync(first, CaptureSurface.Toast);
        for (var i = 0; i < CaptureToastHost.MaxToasts; i++)
        {
            await rig.Host.PresentAsync(AfterCaptureSamples.Session(copied: true), CaptureSurface.Toast);
        }

        rig.Views.Toasts[0].Closed.ShouldBeFalse();
        rig.Host.Toasts.Count.ShouldBe(CaptureToastHost.MaxToasts + 1);
    }

    [Fact]
    public async Task Ablauf_SchliesstNurGesicherteHinweise()
    {
        var rig = new Rig();
        await rig.Host.PresentAsync(AfterCaptureSamples.Session(), CaptureSurface.Toast);
        await rig.Host.PresentAsync(AfterCaptureSamples.Session(copied: true), CaptureSurface.Toast);

        rig.Views.Toasts[0].Expire();
        rig.Views.Toasts[1].Expire();

        rig.Views.Toasts[0].Closed.ShouldBeFalse();
        rig.Views.Toasts[1].Closed.ShouldBeTrue();
        rig.Host.Toasts.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Schliessen_UngesichertFragtNach_GesichertNicht()
    {
        var declining = new Rig(confirm: false);
        await declining.Host.PresentAsync(AfterCaptureSamples.Session(), CaptureSurface.Toast);
        declining.Views.Toasts[0].RequestClose();
        declining.Views.Toasts[0].Closed.ShouldBeFalse();

        var accepting = new Rig(confirm: true);
        await accepting.Host.PresentAsync(AfterCaptureSamples.Session(), CaptureSurface.Toast);
        accepting.Views.Toasts[0].RequestClose();
        accepting.Views.Toasts[0].Closed.ShouldBeTrue();

        var secured = new Rig(confirm: false);
        await secured.Host.PresentAsync(AfterCaptureSamples.Session(saved: @"C:\a.png"), CaptureSurface.Toast);
        secured.Views.Toasts[0].RequestClose();
        secured.Views.Toasts[0].Closed.ShouldBeTrue();
        secured.Dialogs.DidNotReceive().Confirm(Arg.Any<string>(), Arg.Any<string>());
    }

    [Fact]
    public async Task ZielImHinweis_FuehrtAusUndBleibtOffen_BearbeitenSchliesst()
    {
        var rig = new Rig();
        await rig.Host.PresentAsync(AfterCaptureSamples.Session(), CaptureSurface.Toast);

        rig.Views.Toasts[0].Invoke(rig.Destination);
        await Task.Yield();

        await rig.Destination.Received(1).ExecuteAsync(rig.Views.Toasts[0].Session);
        rig.Views.Toasts[0].Closed.ShouldBeFalse();

        rig.Destination.ClosesToast.Returns(true);
        rig.Views.Toasts[0].Invoke(rig.Destination);
        await Task.Yield();

        rig.Views.Toasts[0].Closed.ShouldBeTrue();
    }

    [Fact]
    public async Task ZielFehler_ZeigtMeldungUndBehaeltHinweis()
    {
        var rig = new Rig();
        rig.Destination.ExecuteAsync(Arg.Any<CaptureResultSession>()).Returns<Task<bool>>(_ => throw new IOException("kaputt"));
        rig.Destination.ClosesToast.Returns(true);
        await rig.Host.PresentAsync(AfterCaptureSamples.Session(), CaptureSurface.Toast);

        rig.Views.Toasts[0].Invoke(rig.Destination);
        await Task.Yield();

        rig.Dialogs.Received(1).ShowError(Arg.Any<string>(), Arg.Is<string>(m => m.Contains("kaputt")));
        rig.Views.Toasts[0].Closed.ShouldBeFalse();
    }

    [Fact]
    public async Task Menue_VerliertFokus_WirdZumHinweisOhneZuVerwerfen()
    {
        var rig = new Rig();
        var session = AfterCaptureSamples.Session();
        await rig.Host.PresentAsync(session, CaptureSurface.Menu);

        rig.Views.Menus[0].Lose();

        rig.Views.Menus[0].Closed.ShouldBeTrue();
        rig.Host.Menu.ShouldBeNull();
        rig.Views.Toasts.Count.ShouldBe(1);
        rig.Views.Toasts[0].Session.ShouldBe(session);
        rig.Saver.Saved.ShouldBeEmpty();
    }

    [Fact]
    public async Task NeuerAuftrag_MachtOffenesMenueZumHinweis()
    {
        var rig = new Rig();
        var menuSession = AfterCaptureSamples.Session();
        await rig.Host.PresentAsync(menuSession, CaptureSurface.Menu);

        rig.Host.DemoteMenu();
        await Task.Yield();

        rig.Host.Menu.ShouldBeNull();
        rig.Views.Toasts.Single().Session.ShouldBe(menuSession);
    }

    [Fact]
    public async Task Menue_ZweitesErgebnis_VerdraengtErstesAlsHinweis()
    {
        var rig = new Rig();
        var first = AfterCaptureSamples.Session();
        await rig.Host.PresentAsync(first, CaptureSurface.Menu);

        await rig.Host.PresentAsync(AfterCaptureSamples.Session(), CaptureSurface.Menu);
        await Task.Yield();

        rig.Views.Menus.Count.ShouldBe(2);
        rig.Views.Toasts.Single().Session.ShouldBe(first);
    }

    [Fact]
    public async Task Menue_Verwerfen_FragtBeiUngesichertemBildNach()
    {
        var declining = new Rig(confirm: false);
        await declining.Host.PresentAsync(AfterCaptureSamples.Session(), CaptureSurface.Menu);
        declining.Views.Menus[0].Discard();
        declining.Views.Menus[0].Closed.ShouldBeFalse();
        declining.Host.Menu.ShouldNotBeNull();

        var accepting = new Rig(confirm: true);
        await accepting.Host.PresentAsync(AfterCaptureSamples.Session(), CaptureSurface.Menu);
        accepting.Views.Menus[0].Discard();
        accepting.Views.Menus[0].Closed.ShouldBeTrue();
        accepting.Host.Menu.ShouldBeNull();
    }

    [Fact]
    public async Task Menue_Ziel_SchliesstMenueNachErfolg()
    {
        var rig = new Rig();
        await rig.Host.PresentAsync(AfterCaptureSamples.Session(), CaptureSurface.Menu);

        rig.Views.Menus[0].Invoke(rig.Destination);
        await Task.Yield();

        rig.Views.Menus[0].Closed.ShouldBeTrue();
        rig.Views.Toasts.ShouldBeEmpty();
    }

    [Fact]
    public async Task Beenden_SpeichertNurUngesicherteAusHinweisenUndMenue()
    {
        var rig = new Rig();
        var a = AfterCaptureSamples.Session();
        var b = AfterCaptureSamples.Session(copied: true);
        var c = AfterCaptureSamples.Session();
        await rig.Host.PresentAsync(a, CaptureSurface.Toast);
        await rig.Host.PresentAsync(b, CaptureSurface.Toast);
        await rig.Host.PresentAsync(c, CaptureSurface.Menu);

        await rig.Host.SecureAllAsync();

        rig.Saver.Saved.ShouldBe([a, c], ignoreOrder: true);
    }

    [Fact]
    public void Layout_NeuesteUntenRechtsUndSkaliert()
    {
        var work = new PixelRect(0, 0, 3840, 2120);

        var bottom = CaptureToastLayout.Place(work, 1.5, 0);
        var above = CaptureToastLayout.Place(work, 1.5, 1);

        bottom.Width.ShouldBe((int)Math.Round(CaptureToastLayout.Width * 1.5));
        bottom.Right.ShouldBe(3840 - 24);
        bottom.Bottom.ShouldBe(2120 - 24);
        above.Bottom.ShouldBe(bottom.Y - 12);
    }
}
