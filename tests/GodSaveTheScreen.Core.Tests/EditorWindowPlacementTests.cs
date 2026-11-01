using GodSaveTheScreen.Core.Settings;
using Shouldly;

namespace GodSaveTheScreen.Core.Tests;

public sealed class EditorWindowPlacementTests
{
    [Fact]
    public void FitTo_BegrenztAufArbeitsbereich()
    {
        var placement = new EditorWindowPlacement(3000, 2000, false);

        placement.FitTo(1920, 1040, 720, 480).ShouldBe((1920, 1040));
    }

    [Fact]
    public void FitTo_BleibtMindestens_Mindestgroesse()
    {
        var placement = new EditorWindowPlacement(100, 100, false);

        placement.FitTo(1920, 1040, 720, 480).ShouldBe((720, 480));
    }

    [Fact]
    public void FitTo_KleinerArbeitsbereich_VerletztMindestgroesseNicht()
    {
        new EditorWindowPlacement(900, 700, true).FitTo(600, 400, 720, 480).ShouldBe((720, 480));
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(100, -1)]
    [InlineData(double.NaN, 100)]
    [InlineData(100, double.PositiveInfinity)]
    public void Ungueltig_WirdInNormalizedVerworfen(double width, double height)
    {
        var settings = new AppSettings { EditorWindow = new EditorWindowPlacement(width, height, false) };

        settings.Normalized().EditorWindow.ShouldBeNull();
    }

    [Fact]
    public void Gueltig_BleibtInNormalizedErhalten()
    {
        var placement = new EditorWindowPlacement(1400, 900, true);

        new AppSettings { EditorWindow = placement }.Normalized().EditorWindow.ShouldBe(placement);
    }
}
