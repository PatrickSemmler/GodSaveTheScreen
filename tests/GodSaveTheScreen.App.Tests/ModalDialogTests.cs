#pragma warning disable xUnit1051 // Die Tests brauchen keine Abbruchbarkeit
using System.Windows;
using System.Windows.Threading;
using GodSaveTheScreen.App.Capture;
using GodSaveTheScreen.App.Services;
using GodSaveTheScreen.Capture;
using GodSaveTheScreen.Core.Capture;
using GodSaveTheScreen.Core.Services;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace GodSaveTheScreen.App.Tests;

/// <summary>Aufnahme-Aufträge dürfen offene Dialoge nicht beenden.</summary>
[Collection(WpfApplicationTests.Name)]
public sealed class ModalDialogTests
{
    [StaFact]
    public async Task OffenerDialog_StartetKeineAufnahme()
    {
        var probe = Substitute.For<IModalDialogProbe>();
        probe.ActivateOpenDialog().Returns(true);
        var visibility = Substitute.For<IWindowVisibilityService>();
        var capture = Substitute.For<IScreenCaptureService>();
        var coordinator = new CaptureCoordinator(
            capture,
            Substitute.For<IMonitorService>(),
            Substitute.For<IWindowContentCapture>(),
            visibility,
            Substitute.For<ICountdownService>(),
            Substitute.For<ISelectionService>(),
            [],
            new FakeSettings(),
            Substitute.For<IDialogService>(),
            NullLogger<CaptureCoordinator>.Instance,
            modalDialogs: probe);

        await coordinator.StartAsync(new CaptureRequest(CaptureMode.Rectangle));

        visibility.DidNotReceive().HideAll();
        capture.DidNotReceiveWithAnyArgs().CaptureVirtualScreen(default);
        coordinator.IsCapturing.ShouldBeFalse();
    }

    [StaFact]
    public void Probe_ErkenntEinenOffenenWpfDialog()
    {
        var probe = new ModalDialogProbe();
        probe.ActivateOpenDialog().ShouldBeFalse();
        var dialog = new Window { Style = new Style(typeof(Window)), Width = 200, Height = 100, ShowInTaskbar = false };
        var open = false;
        dialog.Loaded += (_, _) => dialog.Dispatcher.BeginInvoke(
            DispatcherPriority.ApplicationIdle,
            () =>
            {
                try
                {
                    open = probe.ActivateOpenDialog();
                }
                finally
                {
                    dialog.Close();
                }
            });

        dialog.ShowDialog();

        open.ShouldBeTrue();
        probe.ActivateOpenDialog().ShouldBeFalse();
    }
}
