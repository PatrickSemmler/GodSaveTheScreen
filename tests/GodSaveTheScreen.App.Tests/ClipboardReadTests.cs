using System.IO;
using GodSaveTheScreen.App.Services;
using GodSaveTheScreen.Core.Imaging;
using GodSaveTheScreen.Core.Project;
using GodSaveTheScreen.Core.Services;
using GodSaveTheScreen.Rendering;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace GodSaveTheScreen.App.Tests;

/// <summary>Nicht lesbare Bilder in der Zwischenablage werden gemeldet statt als Programmfehler zu erscheinen.</summary>
public sealed class ClipboardReadTests
{
    private static readonly Exception[] Failures =
    [
        new FileNotFoundException("weg"),
        new UnauthorizedAccessException("gesperrt"),
        new FileFormatException("defekt"),
        new NotSupportedException("kein Bild"),
    ];

    [Fact]
    public void NeuAusZwischenablage_NichtLesbar_MeldetUndOeffnetNichts()
    {
        foreach (var failure in Failures)
        {
            var clipboard = Substitute.For<IClipboardService>();
            clipboard.GetImage().Returns(_ => throw failure);
            var dialogs = Substitute.For<IDialogService>();
            var service = new EditorService(
                Substitute.For<IServiceProvider>(),
                Substitute.For<IWindowExclusionService>(),
                Substitute.For<IImageCodecService>(),
                Substitute.For<IProjectService>(),
                TestDoubles.EmptyRecents(),
                clipboard,
                dialogs,
                Substitute.For<GodSaveTheScreen.Capture.IMonitorService>(),
                new FakeSettings(),
                NullLogger<EditorService>.Instance);

            service.OpenFromClipboard().ShouldBe(ClipboardOpenResult.Failed);

            dialogs.ReceivedWithAnyArgs(1).ShowError(default!, default!);
            service.OpenDocuments.ShouldBeEmpty();
        }
    }

    [StaFact]
    public void AlsBildEinfuegen_DefekteDatei_MeldetUndLaesstDasDokumentUnveraendert()
    {
        foreach (var failure in Failures)
        {
            var h = new EditorHarness();
            h.Clipboard.GetAnnotations().Returns([]);
            h.Clipboard.GetImageFiles().Returns([]);
            h.Clipboard.GetImage().Returns(_ => throw failure);

            h.ViewModel.PasteAsImageCommand.Execute(null);

            h.Dialogs.ReceivedWithAnyArgs(1).ShowError(default!, default!);
            h.Document.Annotations.ShouldBeEmpty();
        }
    }
}
