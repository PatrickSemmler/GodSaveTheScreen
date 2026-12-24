#pragma warning disable xUnit1051
using System.Windows;
using GodSaveTheScreen.App.Editor.Tools;
using GodSaveTheScreen.App.Services;
using GodSaveTheScreen.App.ViewModels;
using GodSaveTheScreen.App.Views;
using GodSaveTheScreen.App.Views.Settings;
using GodSaveTheScreen.Core.Capture;
using GodSaveTheScreen.Core.Project;
using GodSaveTheScreen.Core.Services;
using GodSaveTheScreen.Core.Settings;
using NSubstitute;
using Wpf.Ui.Controls;

namespace GodSaveTheScreen.App.Tests;

/// <summary>
/// Tests, die eine WPF-<c>Application</c> anlegen oder WPF-UI-Steuerelemente erzeugen, laufen nacheinander: WPF-UI liest beim
/// Erzeugen von Steuerelementen (z. B. <c>SymbolIcon</c>) die Ressourcen der <c>Application</c>, die ein paralleler Test gerade
/// auf einem anderen Thread befüllt – sporadisch „concurrent update“ bzw. „"" ist kein gültiger Wert für FontSize“.
/// </summary>
[CollectionDefinition(Name)]
public sealed class WpfApplicationTests
{
    public const string Name = "WPF-Anwendung";
}

/// <summary>Instanziiert die neuen Fenster mit den echten XAML-Ressourcen, um Markup- und Bindungsfehler früh zu finden.</summary>
[Collection(WpfApplicationTests.Name)]
public sealed class WindowSmokeTests
{
    private static void EnsureApplication()
    {
        if (Application.Current is not null)
        {
            return;
        }

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(new Wpf.Ui.Markup.ThemesDictionary { Theme = Wpf.Ui.Appearance.ApplicationTheme.Dark });
        app.Resources.MergedDictionaries.Add(new Wpf.Ui.Markup.ControlsDictionary());
    }

    private static SettingsViewModel CreateSettingsViewModel()
    {
        var hotkeys = Substitute.For<IHotkeyService>();
        hotkeys.Statuses.Returns(new Dictionary<CaptureMode, HotkeyStatus>());
        return new SettingsViewModel(
            new FakeSettings(),
            Substitute.For<IAutostartService>(),
            hotkeys,
            Substitute.For<IThemeService>(),
            Substitute.For<IAppPaths>(),
            Substitute.For<IDialogService>(),
            Substitute.For<IHelpService>());
    }

    [StaFact]
    public void Fenster_LassenSichMitEchtenRessourcenErzeugen()
    {
        // Eine Application gehört an genau einen Thread; daher beide Fenster in einem Test.
        EnsureApplication();
        StartWindowSmoke();
        EditorWindowSmoke();
        ScrollCaptureSmoke();
        SelectionOverlaySmoke();
        CaptureResultWindowsSmoke();
        LongDocumentSmoke();
        var dialog = new MessageDialog("Titel", "Nachricht", DialogKind.Warning, [new DialogButton("OK", 0, IsPrimary: true)]);
        dialog.Show();
        dialog.Close();
        var ocrViewModel = new OcrResultViewModel(new GodSaveTheScreen.Core.Imaging.PixelBuffer(40, 30), OcrSamples.Service(null, "de-DE"), Substitute.For<IClipboardService>(), new FakeSettings());
        var ocrWindow = new OcrResultWindow(ocrViewModel, Substitute.For<IThemeService>(), Substitute.For<IAppShell>());
        ocrWindow.Show();
        ocrWindow.Close();
        var viewModel = CreateSettingsViewModel();
        var window = new SettingsWindow(viewModel, Substitute.For<IThemeService>(), Substitute.For<IAppShell>());
        window.Show();
        try
        {
            // Loaded hat bereits auf die erste Seite navigiert.
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            var navigation = (NavigationView)window.FindName("Navigation");
            foreach (var pageType in new[] { typeof(CapturePage), typeof(PostCapturePage), typeof(HotkeysPage), typeof(AboutPage), typeof(GeneralPage) })
            {
                navigation.Navigate(pageType).ShouldBeTrue(pageType.Name);
                window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            }
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Overlay der Bereichsauswahl mit Größenleiste: XAML lädt, die Leiste zeigt Frei und Favoriten, nicht passende sind gesperrt.</summary>
    private static void SelectionOverlaySmoke()
    {
        var monitor = new GodSaveTheScreen.Capture.MonitorInfo(1, new GodSaveTheScreen.Core.Geometry.PixelRect(0, 0, 640, 400), new GodSaveTheScreen.Core.Geometry.PixelRect(0, 0, 640, 400), 96, 96, true, "M");
        var snapshot = new GodSaveTheScreen.Capture.ScreenSnapshot(new GodSaveTheScreen.Core.Imaging.PixelBuffer(640, 400), 0, 0, [monitor]);
        var options = new GodSaveTheScreen.App.Capture.SelectionOptions(FixedSize: new GodSaveTheScreen.Core.Geometry.SizeI(200, 100), ShowSizeBar: true)
        {
            Favorites = [new GodSaveTheScreen.Core.Geometry.SizeI(320, 200), new GodSaveTheScreen.Core.Geometry.SizeI(800, 600)],
        };
        var viewModel = new GodSaveTheScreen.App.Capture.SelectionOverlayViewModel(
            new GodSaveTheScreen.App.Capture.SelectionState(snapshot.VirtualBounds), CaptureMode.Rectangle, null, options, [monitor.Bounds]);
        var window = new GodSaveTheScreen.App.Capture.SelectionOverlayWindow(monitor, GodSaveTheScreen.Rendering.PixelBufferExtensions.ToBitmapSource(snapshot.Image), snapshot, viewModel);
        window.Show();
        try
        {
            viewModel.PointerMove(new GodSaveTheScreen.Core.Geometry.PointD(320, 200));
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);

            var bar = (GodSaveTheScreen.App.Capture.SelectionSizeBar)window.FindName("SizeBar");
            bar.Visibility.ShouldBe(Visibility.Visible);
            var choices = (System.Windows.Controls.WrapPanel)bar.FindName("Choices");
            choices.Children.Count.ShouldBe(3);
            choices.Children[1].IsEnabled.ShouldBeTrue();
            choices.Children[2].IsEnabled.ShouldBeFalse(); // 800 × 600 passt nicht auf 640 × 400
            ((System.Windows.Controls.TextBox)bar.FindName("WidthBox")).Text.ShouldBe("200");

            viewModel.SetFixedSize(null);
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            ((System.Windows.Controls.TextBox)bar.FindName("WidthBox")).Text.ShouldBeEmpty();
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Steuerleiste und Rahmen der Scroll-Aufnahme: XAML lädt, Ausschluss von der Aufnahme gelingt, Anzeige reagiert.</summary>
    private static void ScrollCaptureSmoke()
    {
        var settings = new FakeSettings { Current = new AppSettings { ScrollCaptureToStart = true } };
        var exclusion = new WindowExclusionService(settings, Microsoft.Extensions.Logging.Abstractions.NullLogger<WindowExclusionService>.Instance);
        var view = new GodSaveTheScreen.App.Capture.ScrollCaptureView(new GodSaveTheScreen.App.Capture.ScrollCaptureBar(), new GodSaveTheScreen.App.Capture.ScrollCaptureFrame(), exclusion, settings);
        try
        {
            var monitor = new GodSaveTheScreen.Capture.MonitorInfo(1, new GodSaveTheScreen.Core.Geometry.PixelRect(0, 0, 1920, 1080), new GodSaveTheScreen.Core.Geometry.PixelRect(0, 0, 1920, 1040), 96, 96, true, "M");
            view.TryShow(new GodSaveTheScreen.Core.Geometry.PixelRect(100, 100, 800, 600), monitor).ShouldBeTrue();
            view.ToStartRequested.ShouldBeTrue();
            view.ManualMode.ShouldBeFalse();
            view.SetStatus("Status");
            view.SetProgress(1234, 16384);
            view.SetPreview(new GodSaveTheScreen.Core.Imaging.PixelBuffer(10, 20));
            view.SetManual(true);
            view.ManualMode.ShouldBeTrue();
            view.LockStartOption();
            Application.Current.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }
        finally
        {
            view.Dispose();
        }
    }

    /// <summary>Hinweis und Menü nach der Aufnahme: XAML lädt, beide lassen sich von der Aufnahme ausschließen, Tasten und Status wirken.</summary>
    private static void CaptureResultWindowsSmoke()
    {
        var settings = new FakeSettings();
        var exclusion = new WindowExclusionService(settings, Microsoft.Extensions.Logging.Abstractions.NullLogger<WindowExclusionService>.Instance);
        var context = AfterCaptureSamples.Context(200, 120);
        var session = new GodSaveTheScreen.App.Capture.CaptureResultSession(context, context.Document.BaseImage);
        GodSaveTheScreen.App.Capture.ICaptureDestination[] destinations =
        [
            new GodSaveTheScreen.App.Capture.EditDestination(Substitute.For<IEditorService>()),
            new GodSaveTheScreen.App.Capture.CopyDestination(Substitute.For<IClipboardService>()),
        ];
        var toast = new GodSaveTheScreen.App.Capture.CaptureToastWindow(session, destinations);
        var menu = new GodSaveTheScreen.App.Capture.CaptureMenuWindow(session, destinations);
        try
        {
            exclusion.RegisterAlwaysExcluded(toast).ShouldBeTrue();
            exclusion.RegisterAlwaysExcluded(menu).ShouldBeTrue();
            toast.MoveTo(new GodSaveTheScreen.Core.Geometry.PixelRect(100, 100, 340, 140));
            toast.Show();
            Idle(toast);
            toast.IsActive.ShouldBeFalse();
            ((GodSaveTheScreen.App.ViewModels.CaptureResultViewModel)toast.DataContext).StatusText.ShouldBe(GodSaveTheScreen.App.Resources.Strings.Capture_StatusUnsecured);

            var invoked = new List<string>();
            ((GodSaveTheScreen.App.Capture.ICaptureMenuView)menu).DestinationInvoked += (_, d) => invoked.Add(d.Id);
            ((GodSaveTheScreen.App.Capture.ICaptureMenuView)menu).Show(new GodSaveTheScreen.Capture.MonitorInfo(1, new GodSaveTheScreen.Core.Geometry.PixelRect(0, 0, 1920, 1080), new GodSaveTheScreen.Core.Geometry.PixelRect(0, 0, 1920, 1040), 96, 96, true, "M"));
            Idle(menu);
            ((GodSaveTheScreen.App.ViewModels.CaptureResultViewModel)menu.DataContext).Items[1].Command.Execute(null);
            invoked.ShouldBe(["copy"]);

            session.MarkCopied();
            Idle(toast);
            ((GodSaveTheScreen.App.ViewModels.CaptureResultViewModel)toast.DataContext).StatusText.ShouldBe(GodSaveTheScreen.App.Resources.Strings.Capture_StatusCopied);
        }
        finally
        {
            toast.Close();
            menu.Close();
        }
    }

    /// <summary>Ein Dokument mit der Höchstlänge der Scroll-Aufnahme (16.384 Pixel) öffnet und zeigt sich im Editor.</summary>
    private static void LongDocumentSmoke()
    {
        var document = new GodSaveTheScreen.Core.Imaging.ImageDocument(new GodSaveTheScreen.Core.Imaging.PixelBuffer(300, GodSaveTheScreen.App.Capture.ScrollCaptureSession.MaxHeightLimit));
        var h = new EditorHarness(document);
        var window = new EditorWindow(h.ViewModel, Substitute.For<IEditorService>(), Substitute.For<IThemeService>(), Substitute.For<IAppShell>());
        window.Show();
        try
        {
            Idle(window);
            h.ViewModel.ImageSizeText.ShouldContain("16384");
        }
        finally
        {
            window.Close();
        }
    }

    private static void StartWindowSmoke()
    {
        var coordinator = TestCoordinator.Create(new FakeSettings()).Coordinator;
        var viewModel = new StartViewModel(coordinator, new FakeSettings(), Substitute.For<IAppShell>(), Substitute.For<IEditorService>(), Substitute.For<IDialogService>(), TestDoubles.EmptyRecents(), Substitute.For<IProjectService>());
        var window = new StartWindow(viewModel, Substitute.For<IThemeService>());
        window.Show();
        window.Close();
    }

    /// <summary>Speichern und Schließen übernehmen den gerade getippten Text; danach ist es genau ein Undo-Schritt.</summary>
    private static void PendingTextIsCommitted(EditorHarness h, EditorWindow window)
    {
        var overlay = (System.Windows.Controls.Panel)((GodSaveTheScreen.App.Controls.EditorCanvas)window.FindName("Canvas")).FindName("Overlay");
        var text = new GodSaveTheScreen.Core.Annotations.TextAnnotation { Position = new GodSaveTheScreen.Core.Geometry.PointD(20, 20) };
        h.Context.BeginTextEdit(text, isNew: true);
        Idle(window);
        overlay.Children.OfType<System.Windows.Controls.TextBox>().Single().Text = "getippt";

        h.ViewModel.CommitPendingInput();

        h.Context.ActiveTextEdit.ShouldBeNull();
        overlay.Children.OfType<System.Windows.Controls.TextBox>().ShouldBeEmpty();
        h.Document.Annotations.ShouldContain(text);
        text.Text.ShouldBe("getippt");
        h.Document.Undo.Undo();
        h.Document.Annotations.ShouldNotContain(text);
        Idle(window);
    }

    private static void EditorWindowSmoke()
    {
        var h = new EditorHarness();
        foreach (var key in new[] { "Shadow", "Outline", "Background", "Glow", "Rotation" })
        {
            h.ViewModel.PanelSections.SetExpanded(key, true);
        }

        var window = new EditorWindow(h.ViewModel, Substitute.For<IEditorService>(), Substitute.For<IThemeService>(), Substitute.For<IAppShell>());
        window.Show();
        try
        {
            Idle(window);

            // Zeichnen mit dem Rechteckwerkzeug; Ebenenliste, Eigenschaften und Zeichenfläche reagieren.
            h.ViewModel.Activate(h.Tools.Get<RectangleTool>());
            var tool = h.ViewModel.ActiveTool;
            tool.OnPointerDown(EditorHarness.Pointer(10, 10));
            tool.OnPointerMove(EditorHarness.Pointer(80, 60));
            tool.OnPointerUp(EditorHarness.Pointer(80, 60));
            Idle(window);

            h.ViewModel.Layers.Items.Count.ShouldBe(1);
            h.ViewModel.Properties.IsApplicable.ShouldBeTrue();
            PendingTextIsCommitted(h, window);
            Screenshot(window, "panel-rectangle");
            HeaderClickToggles(window);

            // Ein/Aus-Schalter des Schattens klappt den Abschnitt auf und setzt eine sichtbare Farbe.
            h.ViewModel.ShadowProperties.IsShadowOn = true;
            Idle(window);
            h.ViewModel.ShadowProperties.ShadowColor!.Value.IsTransparent.ShouldBeFalse();
            Screenshot(window, "panel-rectangle-shadow");
            var canvas = (GodSaveTheScreen.App.Controls.EditorCanvas)window.FindName("Canvas");
            canvas.ShouldNotBeNull();

            // Zoom ändert die Skalierung der Zeichenfläche (Kontext-Maßstab = Zoom / DPI-Faktor).
            h.ViewModel.SetZoom(2);
            Idle(window);
            var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(window).DpiScaleX;
            h.Context.Scale.ShouldBe(2 / dpi, 1e-9);

            // Die Farbwahl-Popups (inkl. StandardColorPicker) lassen sich öffnen und schließen.
            var colorButtons = Descendants<GodSaveTheScreen.App.Controls.ColorButton>(window).ToList();
            colorButtons.Count.ShouldBeGreaterThanOrEqualTo(2);
            foreach (var button in colorButtons)
            {
                var toggle = (System.Windows.Controls.Primitives.ToggleButton)button.FindName("Toggle");
                toggle.IsChecked = true;
                Idle(window);
                toggle.IsChecked = false;
                Idle(window);
            }

            // Text: Eingabefeld erscheint direkt auf der Zeichenfläche und verschwindet nach dem Übernehmen.
            h.ViewModel.Activate(h.Tools.Get<TextTool>());
            Idle(window);
            h.ViewModel.TextProperties.IsApplicable.ShouldBeTrue();
            var textTool = h.ViewModel.ActiveTool;
            textTool.OnPointerDown(EditorHarness.Pointer(100, 100));
            textTool.OnPointerUp(EditorHarness.Pointer(100, 100));
            Idle(window);
            var overlay = (System.Windows.Controls.Canvas)canvas.FindName("Overlay");
            overlay.Children.Count.ShouldBe(1);
            var editor = overlay.Children[0].ShouldBeOfType<System.Windows.Controls.TextBox>();
            editor.Text = "Hallo";
            h.Context.CommitTextEdit(editor.Text);
            Idle(window);
            overlay.Children.Count.ShouldBe(0);
            h.Document.Annotations.OfType<GodSaveTheScreen.Core.Annotations.TextAnnotation>().Count().ShouldBe(1);

            // Marker setzen; Eigenschaftenbereich zeigt Marker-Abschnitt.
            h.ViewModel.Activate(h.Tools.Get<MarkerTool>());
            Idle(window);
            h.ViewModel.MarkerProperties.IsApplicable.ShouldBeTrue();
            h.ViewModel.ActiveTool.OnPointerDown(EditorHarness.Pointer(200, 60));
            h.ViewModel.ActiveTool.OnPointerUp(EditorHarness.Pointer(200, 60));
            Idle(window);
            h.Document.Annotations.OfType<GodSaveTheScreen.Core.Annotations.MarkerAnnotation>().Count().ShouldBe(1);

            // Ausschneiden: Zeichenfläche, Anzeige und Panel folgen dem neuen Basisbild; die Rücknahme stellt alles wieder her.
            var heightBefore = h.Document.BaseImage.Height;
            var surface = (FrameworkElement)canvas.FindName("Surface");
            h.ViewModel.Activate(h.Tools.Get<CutTool>());
            Idle(window);
            h.ViewModel.CutProperties.IsApplicable.ShouldBeTrue();
            var cutTool = h.ViewModel.ActiveTool;
            cutTool.OnPointerDown(EditorHarness.Pointer(50, 40));
            cutTool.OnPointerMove(EditorHarness.Pointer(50, 90));
            cutTool.OnPointerUp(EditorHarness.Pointer(50, 90));
            Idle(window);
            h.Context.Cut.HasStrip.ShouldBeTrue();
            cutTool.OnKeyDown(System.Windows.Input.Key.Enter, System.Windows.Input.ModifierKeys.None);
            Idle(window);
            h.Document.BaseImage.Height.ShouldBe(heightBefore - 50 + 12);
            surface.Height.ShouldBe(h.Document.BaseImage.Height);
            h.ViewModel.UndoCommand.Execute(null);
            Idle(window);
            surface.Height.ShouldBe(heightBefore);

            // Emoji: Auswahl lädt im Hintergrund, Emoji lässt sich einfügen, drehen und im Panel bearbeiten.
            h.ViewModel.Activate(h.Tools.Get<EmojiTool>());
            Idle(window);
            h.ViewModel.EmojiProperties.IsApplicable.ShouldBeTrue();
            for (var i = 0; i < 200 && h.ViewModel.EmojiPicker.IsLoading; i++)
            {
                Idle(window);
                Thread.Sleep(20);
            }

            h.ViewModel.EmojiPicker.IsLoading.ShouldBeFalse();
            var emojiTool = h.ViewModel.ActiveTool;
            emojiTool.OnPointerDown(EditorHarness.Pointer(120, 90));
            emojiTool.OnPointerUp(EditorHarness.Pointer(120, 90));
            Idle(window);
            var emoji = h.Document.Annotations.OfType<GodSaveTheScreen.Core.Annotations.EmojiAnnotation>().Single();
            h.ViewModel.EmojiProperties.HasEmojis.ShouldBeTrue();
            h.ViewModel.EmojiProperties.Rotation = 30;
            Idle(window);
            emoji.Rotation.ShouldBe(30);
            h.ViewModel.Layers.Items.Count.ShouldBe(4);
            Screenshot(window, "emoji-panel");

            // Alle Werkzeuge lassen sich aktivieren, ohne dass die Bindungen brechen.
            foreach (var t in h.Tools.PaletteTools)
            {
                h.ViewModel.Activate(t);
                Idle(window);
                Screenshot(window, "panel-tool-" + t.Id);
            }

            // Schließen mit ungespeicherten Änderungen und „Nicht speichern“: Fenster schließt ohne Ausnahme.
            h.Document.IsDirty.ShouldBeTrue();
            h.Dialogs.AskSaveChanges(default!, default!).ReturnsForAnyArgs(GodSaveTheScreen.Core.Services.SaveChangesAnswer.Discard);
            var closed = false;
            window.Closed += (_, _) => closed = true;
            window.Close();
            for (var i = 0; i < 50 && !closed; i++)
            {
                window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                Thread.Sleep(20);
            }

            closed.ShouldBeTrue("Fenster muss nach „Nicht speichern“ geschlossen sein");
        }
        finally
        {
            if (window.IsVisible)
            {
                window.Closing += (_, e) => e.Cancel = false;
                h.Document.MarkSaved();
                window.Close();
            }
        }
    }

    /// <summary>Ein Klick auf den Kopf einer Karte (ohne Ein/Aus-Schalter) klappt sie auf bzw. zu.</summary>
    private static void HeaderClickToggles(Window window)
    {
        var section = Descendants<GodSaveTheScreen.App.Controls.PanelSection>(window)
            .First(s => s.IsVisible && !s.HasSwitch);
        var header = Descendants<System.Windows.Controls.Primitives.ToggleButton>(section).First(b => b.Name == "HeaderButton");
        var before = section.IsExpanded;

        // Der Kopf deckt die ganze Karte ab und nimmt Klicks überall entgegen (Titel, Mitte, Pfeil).
        header.ActualWidth.ShouldBe(section.ActualWidth, 2, $"Kopf {header.ActualWidth} x {header.ActualHeight}, Karte {section.ActualWidth}");
        foreach (var fraction in new[] { 0.05, 0.5, 0.95 })
        {
            var point = header.TranslatePoint(new Point(header.ActualWidth * fraction, header.ActualHeight / 2), window);
            var hit = window.InputHitTest(point) as DependencyObject; // wie die Maus: beachtet IsHitTestVisible
            hit.ShouldNotBeNull();
            var chain = new List<string>();
            for (var node = hit; node is not null; node = System.Windows.Media.VisualTreeHelper.GetParent(node))
            {
                chain.Add(node.GetType().Name);
                if (ReferenceEquals(node, section))
                {
                    break;
                }
            }

            chain.ShouldContain("ToggleButton", string.Join(" < ", chain));
        }

        var peer = (System.Windows.Automation.Provider.IToggleProvider)System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(header);
        peer.Toggle();
        section.IsExpanded.ShouldBe(!before);
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        var count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (child is T match)
            {
                yield return match;
            }

            foreach (var nested in Descendants<T>(child))
            {
                yield return nested;
            }
        }
    }

    private static void Screenshot(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("GSTS_SHOT_DIR") is not { Length: > 0 } directory)
        {
            return;
        }

        for (var i = 0; i < 100; i++)
        {
            Idle(window); // Vorschaubilder der Emoji-Auswahl laden im Hintergrund nach
            Thread.Sleep(20);
        }

        window.UpdateLayout();
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);

        // Mica-Hintergrund fehlt beim Rendern: dunkle Fläche unterlegen, damit helle Schrift lesbar bleibt.
        var bounds = new Rect(0, 0, window.ActualWidth, window.ActualHeight);
        var backdrop = new System.Windows.Media.DrawingVisual();
        using (var dc = backdrop.RenderOpen())
        {
            dc.DrawRectangle(new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x20, 0x20, 0x20)), null, bounds);
        }

        bitmap.Render(backdrop);
        bitmap.Render(window);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using var stream = System.IO.File.Create(System.IO.Path.Combine(directory, name + ".png"));
        encoder.Save(stream);
    }

    private static void Idle(Window window) =>
        window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
}
