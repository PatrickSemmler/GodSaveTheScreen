#pragma warning disable xUnit1051 // Die Tests brauchen keine Abbruchbarkeit
using System.IO;
using System.Windows.Input;
using GodSaveTheScreen.App.Editor;
using GodSaveTheScreen.App.Editor.Tools;
using GodSaveTheScreen.App.Resources;
using GodSaveTheScreen.Core.Annotations;
using GodSaveTheScreen.Core.Geometry;
using GodSaveTheScreen.Core.Imaging;
using GodSaveTheScreen.Core.Undo;
using GodSaveTheScreen.Rendering;

namespace GodSaveTheScreen.App.Tests;

/// <summary>Werkzeug „Ausschneiden“ (Q): Streifen aufziehen, anpassen, ausschneiden, zurücknehmen; Panel, Export, Projekt.</summary>
public sealed class CutToolTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "gsts-cut-" + Guid.NewGuid().ToString("N"));

    public CutToolTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private static PixelBuffer Striped(int width, int height)
    {
        // Jede Zeile hat eine eigene Farbe, damit sich der Schnitt im Export nachprüfen lässt.
        var buffer = new PixelBuffer(width, height);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                PixelTools.Set(buffer, x, y, (byte)(y % 251), (byte)(x % 251), (byte)((y * 3) % 251));
            }
        }

        return buffer;
    }

    private static EditorHarness Editor(int width = 100, int height = 200) => new(new ImageDocument(Striped(width, height)));

    private static CutTool Activate(EditorHarness h)
    {
        var tool = h.Tools.Get<CutTool>();
        h.ViewModel.Activate(tool);
        return tool;
    }

    private static void Drag(ToolBase tool, double fromY, double toY, double x = 50)
    {
        tool.OnPointerDown(EditorHarness.Pointer(x, fromY));
        tool.OnPointerMove(EditorHarness.Pointer(x, (fromY + toY) / 2));
        tool.OnPointerMove(EditorHarness.Pointer(x, toY));
        tool.OnPointerUp(EditorHarness.Pointer(x, toY));
    }

    [StaFact]
    public void Werkzeug_IstMitQRegistriertUndImShortcutKatalog()
    {
        var h = Editor();

        h.Tools.FindByKey(Key.Q).ShouldBeOfType<CutTool>();
        h.Tools.Find("cut").ShouldNotBeNull();
        h.Tools.Get<CutTool>().DisplayName.ShouldBe(Strings.Tool_Cut);
        Strings.Tool_Cut.ShouldNotBe("Tool_Cut");
        ShortcutCatalog.Build(h.Tools, h.Settings.Current).ShouldContain(e => e.Category == Strings.Shortcuts_Tools && e.Keys == "Q");
    }

    [StaFact]
    public void Aufziehen_SetztDenStreifenUndKlickVerwirftIhn()
    {
        var h = Editor();
        var tool = Activate(h);

        Drag(tool, 60, 100);
        h.Context.Cut.HasStrip.ShouldBeTrue();
        (h.Context.Cut.Start, h.Context.Cut.Length).ShouldBe((60, 40));
        h.Document.BaseImage.Height.ShouldBe(200, "ohne Bestätigung wird nichts geschnitten");

        // Ein Klick ohne Ziehen zieht einen neuen Streifen auf, der als Klick verworfen wird.
        tool.OnPointerDown(EditorHarness.Pointer(50, 150));
        tool.OnPointerUp(EditorHarness.Pointer(50, 150));
        h.Context.Cut.HasStrip.ShouldBeFalse();
    }

    [StaFact]
    public void Aufziehen_UeberDieKanteHinaus_WirdAnDasBildGeklemmt()
    {
        var h = Editor();
        var tool = Activate(h);

        Drag(tool, 150, 500);

        (h.Context.Cut.Start, h.Context.Cut.End).ShouldBe((150, 200));
        Drag(tool, 120, -40);
        h.Context.Cut.Start.ShouldBe(0);
    }

    [StaFact]
    public void Kanten_LassenSichPerGriffAnpassenUndStreifenVerschieben()
    {
        var h = Editor();
        var tool = Activate(h);
        Drag(tool, 60, 100);

        Drag(tool, 100, 120); // untere Kante
        (h.Context.Cut.Start, h.Context.Cut.End).ShouldBe((60, 120));

        Drag(tool, 60, 50); // obere Kante
        (h.Context.Cut.Start, h.Context.Cut.End).ShouldBe((50, 120));

        Drag(tool, 80, 100); // Mitte: verschieben um 20
        (h.Context.Cut.Start, h.Context.Cut.End).ShouldBe((70, 140));

        Drag(tool, 140, 30); // untere Kante über die obere hinaus: die Rollen wechseln
        (h.Context.Cut.Start, h.Context.Cut.End).ShouldBe((30, 70));
    }

    [StaFact]
    public void Eingabe_SchneidetAus_EscVerwirft()
    {
        var h = Editor();
        var tool = Activate(h);
        Drag(tool, 60, 100);

        tool.OnKeyDown(Key.Escape, ModifierKeys.None).ShouldBeTrue();
        h.Context.Cut.HasStrip.ShouldBeFalse();
        tool.OnKeyDown(Key.Escape, ModifierKeys.None).ShouldBeFalse("ohne Streifen gehört Esc dem Editor");

        Drag(tool, 60, 100);
        tool.OnKeyDown(Key.Enter, ModifierKeys.None).ShouldBeTrue();

        h.Document.BaseImage.Height.ShouldBe(200 - 40 + 12, "Standard: Lücke 12 px");
        h.Document.Cuts.Length.ShouldBe(1);
        h.Context.Cut.HasStrip.ShouldBeFalse();
        h.Document.Undo.UndoCount.ShouldBe(1);
    }

    [StaFact]
    public void Pfeiltasten_VerschiebenDenStreifenInSchnittrichtung()
    {
        var h = Editor();
        var tool = Activate(h);
        Drag(tool, 60, 100);

        tool.OnKeyDown(Key.Down, ModifierKeys.None).ShouldBeTrue();
        h.Context.Cut.Start.ShouldBe(61);
        tool.OnKeyDown(Key.Up, ModifierKeys.Shift).ShouldBeTrue();
        h.Context.Cut.Start.ShouldBe(51);
        tool.OnKeyDown(Key.Left, ModifierKeys.None).ShouldBeFalse("beim waagerechten Schnitt bewegen nur Hoch/Runter");
    }

    [StaFact]
    public void Senkrecht_SchneidetSpalten()
    {
        var h = Editor();
        h.Context.Cut.Style = h.Context.Cut.Style with { Axis = CutAxis.Vertical, Edge = CutEdgeStyle.Straight, Gap = 0 };
        var tool = Activate(h);

        tool.OnPointerDown(EditorHarness.Pointer(20, 50));
        tool.OnPointerMove(EditorHarness.Pointer(45, 50));
        tool.OnPointerUp(EditorHarness.Pointer(45, 50));
        tool.OnKeyDown(Key.Enter, ModifierKeys.None);

        h.Document.BaseImage.Width.ShouldBe(75);
        h.Document.BaseImage.Height.ShouldBe(200);
    }

    [StaFact]
    public void Richtungswechsel_VerwirftDenStreifen()
    {
        var h = Editor();
        var tool = Activate(h);
        Drag(tool, 60, 100);

        h.Context.Cut.Style = h.Context.Cut.Style with { Axis = CutAxis.Vertical };

        h.Context.Cut.HasStrip.ShouldBeFalse();
    }

    [StaFact]
    public void ZuKleinesErgebnis_WirdMitGrundAbgelehnt()
    {
        var h = Editor(100, 200);
        var tool = Activate(h);
        h.Context.Cut.Style = h.Context.Cut.Style with { Gap = 0 };
        Drag(tool, 0, 195);

        h.Context.Cut.CanApply.ShouldBeFalse();
        h.Context.Cut.Problem.ShouldBe(Strings.Cut_ProblemTooSmall);
        h.ViewModel.CutProperties.HasProblem.ShouldBeTrue();
        tool.OnKeyDown(Key.Enter, ModifierKeys.None);
        h.Document.Cuts.IsEmpty.ShouldBeTrue();
    }

    [StaFact]
    public void ZuschnittImStreifen_WirdAbgelehnt()
    {
        var h = Editor();
        h.Document.Undo.Execute(new CropAction(h.Document, new PixelRect(10, 62, 50, 20)));
        var tool = Activate(h);
        Drag(tool, 60, 100);

        h.Context.Cut.Problem.ShouldBe(Strings.Cut_ProblemCrop);
        h.Context.Cut.CanApply.ShouldBeFalse();
    }

    [StaFact]
    public void Panel_ZeigtDieNeueGroesseUndDenSchnittstapel()
    {
        var h = Editor();
        var tool = Activate(h);
        var panel = h.ViewModel.CutProperties;

        panel.IsApplicable.ShouldBeTrue();
        h.ViewModel.HasPanelContent.ShouldBeTrue();
        h.ViewModel.PanelHeader.ShouldBe(Strings.Tool_Cut);
        panel.HasStrip.ShouldBeFalse();
        panel.CanApply.ShouldBeFalse();
        panel.StripText.ShouldBe(Strings.Cut_NoStrip);

        Drag(tool, 60, 100);
        panel.HasStrip.ShouldBeTrue();
        panel.CanApply.ShouldBeTrue();
        panel.ResultText.ShouldBe(string.Format(System.Globalization.CultureInfo.CurrentUICulture, Strings.Cut_NewSizeFormat, 100, 172));
        panel.ApplyCommand.CanExecute(null).ShouldBeTrue();

        panel.ApplyCommand.Execute(null);
        panel.HasCuts.ShouldBeTrue();
        panel.UncutLastCommand.CanExecute(null).ShouldBeTrue();
        panel.CutsText.ShouldContain("1");

        panel.UncutLastCommand.Execute(null);
        panel.HasCuts.ShouldBeFalse();
        h.Document.BaseImage.Height.ShouldBe(200);
    }

    [StaFact]
    public void Panel_Eingaben_WerdenGeklemmtUndGespeichert()
    {
        var h = Editor();
        Activate(h);
        var panel = h.ViewModel.CutProperties;

        panel.ToothWidth = 99999;
        panel.Gap = -5;
        panel.Edge = CutEdgeStyle.Wave;
        panel.Axis = CutAxis.Vertical;

        var style = h.Settings.Current.CutDefaults;
        style.ToothWidth.ShouldBe(CutStyle.MaxTooth);
        style.Gap.ShouldBe(0);
        style.Edge.ShouldBe(CutEdgeStyle.Wave);
        style.Axis.ShouldBe(CutAxis.Vertical);
        panel.ShowTooth.ShouldBeTrue();
        panel.ShowReroll.ShouldBeFalse();

        panel.Edge = CutEdgeStyle.Torn;
        panel.ShowReroll.ShouldBeTrue();
        var seed = h.Context.Cut.Style.Seed;
        panel.RerollCommand.Execute(null);
        h.Context.Cut.Style.Seed.ShouldNotBe(seed);
    }

    [StaFact]
    public void StandardWiederherstellen_SetztDieWerteZurueck()
    {
        var h = Editor();
        var tool = Activate(h);
        h.Context.Cut.Style = new CutStyle { Axis = CutAxis.Vertical, Edge = CutEdgeStyle.Sawtooth, Gap = 40 };

        ToolDefaultsReset.Supports(tool).ShouldBeTrue();
        h.ViewModel.CanResetToolDefaults.ShouldBeTrue();
        ToolDefaultsReset.Reset(h.Context, tool);

        h.Settings.Current.CutDefaults.ShouldBe(new CutStyle());
    }

    [StaFact]
    public void Statuszeile_MeldetAnDieKanteVerschobeneObjekte()
    {
        var h = Editor();
        h.AddRectangle(10, 65, 30, 20); // Mitte y = 75 im Streifen 60–100
        h.AddRectangle(10, 150, 30, 20);
        var tool = Activate(h);
        Drag(tool, 60, 100);

        tool.OnKeyDown(Key.Enter, ModifierKeys.None);

        h.ViewModel.InfoMessage.ShouldBe(string.Format(System.Globalization.CultureInfo.CurrentUICulture, Strings.Cut_ObjectsMovedToEdge, 1));
        h.Document.Annotations.Count.ShouldBe(2);
    }

    [StaFact]
    public void Objekte_WerdenNachSchnittAnDerNeuenPositionGetroffen()
    {
        var h = Editor();
        var rectangle = h.AddRectangle(10, 150, 30, 20);
        h.Context.Cut.Style = new CutStyle { Edge = CutEdgeStyle.Straight, Gap = 0 };
        var tool = Activate(h);
        Drag(tool, 60, 100);
        tool.OnKeyDown(Key.Enter, ModifierKeys.None);

        rectangle.Rect.Y.ShouldBe(110);
        rectangle.HitTest(new PointD(20, 120), 2).ShouldBeTrue();
        rectangle.HitTest(new PointD(20, 160), 2).ShouldBeFalse();
    }

    [StaFact]
    public void Export_EntsprichtDemGeschnittenenBild_LueckeIstTransparent()
    {
        var h = Editor(60, 100);
        h.Context.Cut.Style = new CutStyle { Edge = CutEdgeStyle.Straight, Gap = 6 };
        var tool = Activate(h);
        Drag(tool, 30, 50);
        tool.OnKeyDown(Key.Enter, ModifierKeys.None);

        var export = h.Exporter.Render(h.Document);

        export.Height.ShouldBe(86);
        PixelTools.Get(export, 5, 29).ShouldBe(PixelTools.Get(h.Document.BaseImage, 5, 29));
        PixelTools.Get(export, 5, 33).A.ShouldBe((byte)0);
        PixelTools.Get(export, 5, 36).ShouldBe(PixelTools.Get(Striped(60, 100), 5, 50));
    }

    [StaFact]
    public void Rahmen_FolgtDerNeuenGroesse()
    {
        var h = Editor(60, 100);
        h.Document.Frame = new FrameStyle { BorderLeft = 5, BorderTop = 5, BorderRight = 5, BorderBottom = 5, BorderColor = ArgbColor.White };
        var before = h.Document.OutputBounds;
        h.Context.Cut.Style = new CutStyle { Edge = CutEdgeStyle.Straight, Gap = 0 };
        var tool = Activate(h);
        Drag(tool, 30, 50);
        tool.OnKeyDown(Key.Enter, ModifierKeys.None);

        h.Document.OutputBounds.Height.ShouldBe(before.Height - 20);
        h.Document.OutputBounds.Width.ShouldBe(before.Width);
    }

    [StaFact]
    public void Schnitt_LeertDieAuswahlDerBereichsauswahl()
    {
        var h = Editor();
        h.Context.AreaSelection.SelectAll();
        h.Context.AreaSelection.IsEmpty.ShouldBeFalse();
        var tool = Activate(h);
        Drag(tool, 60, 100);
        tool.OnKeyDown(Key.Enter, ModifierKeys.None);

        h.Context.AreaSelection.IsEmpty.ShouldBeTrue();
        h.Context.AreaSelection.Height.ShouldBe(h.Document.BaseImage.Height);
        h.Context.AreaSelection.Values.Length.ShouldBe(h.Document.BaseImage.Width * h.Document.BaseImage.Height);

        h.ViewModel.UndoCommand.Execute(null);
        h.Context.AreaSelection.Height.ShouldBe(200);
    }

    [StaFact]
    public async Task Projekt_SpeichertUndLaedtSchnitte_UndSieLassenSichNochZuruecknehmen()
    {
        var h = Editor(60, 100);
        h.Context.Cut.Style = new CutStyle { Edge = CutEdgeStyle.Torn, Gap = 6, ToothHeight = 5, Seed = 11 };
        var moved = h.AddRectangle(5, 70, 20, 10);
        var tool = Activate(h);
        Drag(tool, 30, 50);
        tool.OnKeyDown(Key.Enter, ModifierKeys.None);
        h.Document.Undo.Execute(new MaskEditAction(h.Document.Mask, new PixelRect(0, 0, 60, 3), Enumerable.Repeat((byte)0, 180).ToArray(), "radieren"));

        var service = new ProjectService(new DocumentExporter(), new ImageCodecService());
        var path = Path.Combine(_directory, "cut.gsts");
        await service.SaveAsync(h.Document, path);
        var loaded = await service.LoadAsync(path);

        loaded.Warnings.ShouldBeEmpty();
        var document = loaded.Document;
        document.BaseImage.Pixels.ShouldBe(h.Document.BaseImage.Pixels);
        document.Cuts.Length.ShouldBe(1);
        document.Cuts[0].SameCut(h.Document.Cuts[0]).ShouldBeTrue();
        document.Cuts[0].ObjectShifts.ShouldBe(h.Document.Cuts[0].ObjectShifts);
        document.OriginalImage.ShouldNotBeNull();
        document.OriginalImage.Height.ShouldBe(100);
        document.Mask.Values.ShouldBe(h.Document.Mask.Values);
        document.IsDirty.ShouldBeFalse();

        // Zurücknehmen nach dem Öffnen: Bild, Objekt und Maske stimmen wieder.
        var rectangle = document.Annotations.OfType<RectangleAnnotation>().Single();
        rectangle.Rect.Y.ShouldBe(moved.Rect.Y);
        document.Undo.Execute(UncutAction.Create(document));
        document.BaseImage.Pixels.ShouldBe(Striped(60, 100).Pixels);
        rectangle.Rect.Y.ShouldBe(70);
        document.Mask.Height.ShouldBe(100);
        document.Mask.Values[0].ShouldBe((byte)0);
        document.Mask.Values[40 * 60].ShouldBe((byte)255);
    }

    [StaFact]
    public async Task Projekt_ErneutesSpeichernNachSchnittSchreibtDasNeueBild()
    {
        var h = Editor(60, 100);
        var service = new ProjectService(new DocumentExporter(), new ImageCodecService());
        var path = Path.Combine(_directory, "twice.gsts");
        await service.SaveAsync(h.Document, path);
        h.Context.Cut.Style = new CutStyle { Edge = CutEdgeStyle.Straight, Gap = 0 };
        var tool = Activate(h);
        Drag(tool, 30, 50);
        tool.OnKeyDown(Key.Enter, ModifierKeys.None);
        await service.SaveAsync(h.Document, path);

        var loaded = await service.LoadAsync(path);

        loaded.Document.BaseImage.Height.ShouldBe(80);
        loaded.Document.Cuts.Length.ShouldBe(1);
    }

    [StaFact]
    public async Task Projekt_DefektesOriginal_ErgibtWarnungUndEndgueltigeSchnitte()
    {
        var h = Editor(60, 100);
        h.Context.Cut.Style = new CutStyle { Edge = CutEdgeStyle.Straight, Gap = 0 };
        var tool = Activate(h);
        Drag(tool, 30, 50);
        tool.OnKeyDown(Key.Enter, ModifierKeys.None);
        var service = new ProjectService(new DocumentExporter(), new ImageCodecService());
        var content = service.Snapshot(h.Document, service.EncodeBase(h.Document)) with { OriginalPng = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26] };
        var path = Path.Combine(_directory, "broken.gsts");
        await service.WriteAsync(content, path);

        var loaded = await service.LoadAsync(path);

        loaded.Warnings.ShouldNotBeEmpty();
        loaded.Document.Cuts.IsEmpty.ShouldBeTrue("die Schnitte gelten als endgültig");
        loaded.Document.OriginalImage.ShouldBeNull();
        loaded.Document.BaseImage.Height.ShouldBe(80, "das Bild selbst ist unversehrt");
    }

    [StaFact]
    public void Snapshot_ErkenntEinVeraltetesBasisbild()
    {
        var h = Editor(60, 100);
        var service = new ProjectService(new DocumentExporter(), new ImageCodecService());
        var stale = service.EncodeBase(h.Document);
        h.Context.Cut.Style = new CutStyle { Edge = CutEdgeStyle.Straight, Gap = 0 };
        var tool = Activate(h);
        Drag(tool, 30, 50);
        tool.OnKeyDown(Key.Enter, ModifierKeys.None);

        Should.Throw<InvalidOperationException>(() => service.Snapshot(h.Document, stale));
        service.Snapshot(h.Document, service.EncodeBase(h.Document)).OriginalPng.ShouldNotBeNull();
    }

    [StaFact]
    public void Werkzeugwechsel_VerwirftDenStreifen()
    {
        var h = Editor();
        var tool = Activate(h);
        Drag(tool, 60, 100);

        h.ViewModel.Activate(h.Tools.Get<SelectTool>());

        h.Context.Cut.HasStrip.ShouldBeFalse();
        h.Context.Cut.IsActive.ShouldBeFalse();
        h.ViewModel.CutProperties.IsApplicable.ShouldBeFalse();
    }
}
