#pragma warning disable xUnit1051 // Die Tests brauchen keine Abbruchbarkeit
using System.Windows;
using GodSaveTheScreen.App.Capture;
using GodSaveTheScreen.App.Services;
using GodSaveTheScreen.Capture;
using GodSaveTheScreen.Core.Capture;
using GodSaveTheScreen.Core.Services;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace GodSaveTheScreen.App.Tests;

/// <summary>Ein einzelner Fehler beim Aus- oder Einblenden darf weitere Aufnahmen nicht sperren.</summary>
[Collection(WpfApplicationTests.Name)]
public sealed class CaptureRobustnessTests
{
    private readonly IWindowVisibilityService _visibility = Substitute.For<IWindowVisibilityService>();
    private readonly ICaptureResultPresenter _presenter = Substitute.For<ICaptureResultPresenter>();
    private readonly ISelectionService _selection = Substitute.For<ISelectionService>();

    private CaptureCoordinator Coordinator() => new(
        Substitute.For<IScreenCaptureService>(),
        Substitute.For<IMonitorService>(),
        Substitute.For<IWindowContentCapture>(),
        _visibility,
        Substitute.For<ICountdownService>(),
        _selection,
        [],
        new FakeSettings(),
        Substitute.For<IDialogService>(),
        NullLogger<CaptureCoordinator>.Instance,
        presenter: _presenter);

    [StaTheory]
    [InlineData("demote")]
    [InlineData("hide")]
    [InlineData("restore")]
    public async Task FehlerBeimAusOderEinblenden_SperrtKeineWeiterenAufnahmen(string failing)
    {
        var restorer = Substitute.For<IDisposable>();
        _visibility.HideAll().Returns(restorer);
        switch (failing)
        {
            case "demote":
                _presenter.When(p => p.DemoteMenu()).Do(_ => throw new InvalidOperationException("Menü"));
                break;
            case "hide":
                _visibility.HideAll().Returns(_ => throw new InvalidOperationException("Ausblenden"));
                break;
            default:
                restorer.When(r => r.Dispose()).Do(_ => throw new InvalidOperationException("Einblenden"));
                break;
        }

        var coordinator = Coordinator();

        await coordinator.StartAsync(new CaptureRequest(CaptureMode.Rectangle));

        coordinator.IsCapturing.ShouldBeFalse();
    }

    [StaFact]
    public void Einblenden_UeberspringtGeschlosseneFenster()
    {
        var closed = new Window { Style = new Style(typeof(Window)), Width = 100, Height = 100, ShowInTaskbar = false };
        var open = new Window { Style = new Style(typeof(Window)), Width = 100, Height = 100, ShowInTaskbar = false };
        closed.Show();
        open.Show();
        var hidden = new WindowVisibilityService().Hide([closed, open]);
        open.IsVisible.ShouldBeFalse();
        closed.Close();

        hidden.Dispose();

        open.IsVisible.ShouldBeTrue();
        open.Close();
    }
}
