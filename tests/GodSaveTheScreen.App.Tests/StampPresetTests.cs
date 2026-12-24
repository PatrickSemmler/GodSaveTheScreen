#pragma warning disable xUnit1051 // Die Tests brauchen keine Abbruchbarkeit
using GodSaveTheScreen.App.Editor;
using GodSaveTheScreen.App.Editor.Tools;
using GodSaveTheScreen.Core.Annotations;
using GodSaveTheScreen.Core.Geometry;
using GodSaveTheScreen.Core.Settings;
using GodSaveTheScreen.Core.Undo;
using NSubstitute;

namespace GodSaveTheScreen.App.Tests;

public sealed class StampPresetTests
{
    private static EditorHarness Harness()
    {
        var harness = new EditorHarness();
        harness.ViewModel.Activate(harness.Tools.Get<StampTool>());
        return harness;
    }

    private static StampAnnotation AddStamp(EditorHarness h, string text = "ALT")
    {
        var stamp = new StampAnnotation { Text = text, Center = new PointD(100, 75), FontSize = 20, FrameThickness = 3, Seed = 5 };
        h.Document.Undo.Execute(new AddAnnotationAction(h.Document.Annotations, stamp));
        return stamp;
    }

    [StaFact]
    public void EingebauteVorlagen_HabenTextUndEigenesAussehen()
    {
        var presets = StampPresets.BuiltIn;

        presets.Count.ShouldBe(6);
        presets.Select(p => p.Name).ShouldBeUnique();
        presets.ShouldAllBe(p => p.Stamp != null && p.Stamp.Text == p.Name);
        presets.Select(p => (p.Stamp!.Color, p.Stamp.FrameShape)).ShouldBeUnique();
        presets.All(p => PresetStyles.IsBuiltInName(StampTool.ToolId, p.Name)).ShouldBeTrue();
    }

    [StaFact]
    public void Vorlagenliste_ZeigtEingebauteAlsRasterMitVorschau_Geschuetzt()
    {
        var harness = Harness();
        var presets = harness.ViewModel.Presets;

        presets.ToolId.ShouldBe(StampTool.ToolId);
        presets.ShowGrid.ShouldBeTrue();
        presets.Items.Count(i => i.IsBuiltIn).ShouldBe(6);
        presets.Items.ShouldAllBe(i => i.HasThumbnail && i.Thumbnail != null);

        presets.SelectedItem = presets.Items[0];
        presets.RenameCommand.CanExecute(null).ShouldBeFalse();
        presets.DeleteCommand.CanExecute(null).ShouldBeFalse();
    }

    [StaFact]
    public void OhneAuswahl_VorlageWirdVorgabeInklusiveText()
    {
        var harness = Harness();
        var preset = StampPresets.BuiltIn[3];

        harness.ViewModel.Presets.ApplyCommand.Execute(harness.ViewModel.Presets.Items[3]);

        harness.Context.Stamp.Style.ShouldBe(preset.Stamp);
        harness.Context.Stamp.Text.ShouldBe(preset.Name);
        harness.Document.Undo.CanUndo.ShouldBeFalse();

        var created = harness.Context.Stamp.Create(new PointD(10, 10));
        created.Text.ShouldBe(preset.Name);
        created.Color.ShouldBe(preset.Stamp!.Color);
        created.SignedRotation.ShouldBe(preset.Stamp.Rotation, 1e-9);
    }

    [StaFact]
    public void MitAuswahl_ErsetztAlleWerteSamtText_MusterBleibt_EinUndoSchritt()
    {
        var harness = Harness();
        var stamp = AddStamp(harness);
        harness.Context.Selection.Set(stamp);
        var item = harness.ViewModel.Presets.Items.First(i => i.Preset.Stamp!.FrameShape == StampFrameShape.Oval);
        var style = item.Preset.Stamp!;

        harness.ViewModel.Presets.ApplyCommand.Execute(item);

        stamp.Text.ShouldBe(style.Text);
        stamp.Color.ShouldBe(style.Color);
        stamp.FrameShape.ShouldBe(StampFrameShape.Oval);
        stamp.FontSize.ShouldBe(style.FontSize);
        stamp.SignedRotation.ShouldBe(style.Rotation, 1e-9);
        stamp.Seed.ShouldBe(5);
        stamp.Center.ShouldBe(new PointD(100, 75));
        harness.Context.Stamp.Text.ShouldBe(style.Text);

        harness.Document.Undo.Undo();
        stamp.Text.ShouldBe("ALT");
        stamp.FrameShape.ShouldBe(StampFrameShape.Rectangle);
        stamp.FontSize.ShouldBe(20);
    }

    [StaFact]
    public void EigeneVorlage_SpeichertAlleAttributeUndText()
    {
        var harness = Harness();
        harness.Dialogs.AskPresetName(default!, default!, default!, default!).ReturnsForAnyArgs("Geprüft blau");
        var stamp = AddStamp(harness, "GEPRÜFT\nAM 10.12.");
        stamp.Color = ArgbColor.FromRgb(0, 0, 200);
        stamp.FrameShape = StampFrameShape.Rounded;
        stamp.Wear = 80;
        stamp.Rotation = 350;
        stamp.FontFamilyName = "Consolas";
        stamp.FontWeight = 400;
        stamp.Decorations = TextDecorationKind.Underline;
        stamp.InkBlend = true;
        stamp.Opacity = 0.7;
        harness.Context.Selection.Set(stamp);

        harness.ViewModel.Presets.SaveAsPresetCommand.Execute(null);

        var saved = harness.Context.Presets.GetPresets(StampTool.ToolId).ShouldHaveSingleItem().Stamp.ShouldNotBeNull();
        saved.ShouldBe(new StampStyle
        {
            Text = "GEPRÜFT\nAM 10.12.",
            FontFamilyName = "Consolas",
            FontWeight = 400,
            FontSize = 20,
            Decorations = TextDecorationKind.Underline,
            Color = ArgbColor.FromRgb(0, 0, 200),
            FrameShape = StampFrameShape.Rounded,
            FrameThickness = 3,
            Wear = 80,
            Rotation = -10,
            InkBlend = true,
            Opacity = 0.7,
        });

        // Anwenden auf einen anderen Stempel überträgt alles.
        var other = AddStamp(harness, "X");
        harness.Context.Selection.Set(other);
        harness.ViewModel.Presets.ApplyCommand.Execute(harness.ViewModel.Presets.Items.First(i => i.Name == "Geprüft blau"));
        other.Text.ShouldBe("GEPRÜFT\nAM 10.12.");
        other.FontFamilyName.ShouldBe("Consolas");
        other.Opacity.ShouldBe(0.7, 1e-9);
        other.InkBlend.ShouldBeTrue();
        other.SignedRotation.ShouldBe(-10, 1e-9);
    }

    [StaFact]
    public void EigeneVorlage_OhneAuswahl_NimmtDieVorgabenMitText()
    {
        var harness = Harness();
        harness.Dialogs.AskPresetName(default!, default!, default!, default!).ReturnsForAnyArgs("Meins");
        harness.Context.Stamp.Style = harness.Context.Stamp.Style with { Text = "BEZAHLT", Wear = 10 };

        harness.ViewModel.Presets.SaveAsPresetCommand.Execute(null);

        var saved = harness.Context.Presets.GetPresets(StampTool.ToolId).ShouldHaveSingleItem().Stamp.ShouldNotBeNull();
        saved.Text.ShouldBe("BEZAHLT");
        saved.Wear.ShouldBe(10);
    }

    [StaFact]
    public void EigeneVorlage_MitNamenEinerEingebautenWirdAbgelehnt()
    {
        var harness = Harness();
        harness.Dialogs.AskPresetName(default!, default!, default!, default!).ReturnsForAnyArgs(StampPresets.BuiltIn[0].Name.ToLowerInvariant());

        harness.ViewModel.Presets.SaveAsPresetCommand.Execute(null);

        harness.Context.Presets.GetPresets(StampTool.ToolId).ShouldBeEmpty();
    }

    [StaFact]
    public void Vorschau_HatEinheitlicheGroesseUndFestesMuster()
    {
        var big = StampPresetThumbnails.CreateSample(new StampStyle { Text = "A", FontSize = 200, FrameThickness = 20, InkBlend = true });

        big.FontSize.ShouldBe(StampPresetThumbnails.SampleFontSize);
        big.FrameThickness.ShouldBe(20 * StampPresetThumbnails.SampleFontSize / 200, 1e-9);
        big.Seed.ShouldBe(StampPresetThumbnails.SampleSeed);
        big.InkBlend.ShouldBeFalse();
        StampPresetThumbnails.Get(new StampStyle { Text = new string('W', 400) }).ShouldNotBeNull();
    }
}
