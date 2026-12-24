using System.IO;
using System.Reflection;
using System.Windows.Threading;
using GodSaveTheScreen.App.Services;
using GodSaveTheScreen.Core.Annotations;
using GodSaveTheScreen.Core.Geometry;
using GodSaveTheScreen.Core.Imaging;
using GodSaveTheScreen.Core.Project;
using GodSaveTheScreen.Core.Services;
using GodSaveTheScreen.Core.Settings;
using GodSaveTheScreen.Core.Undo;
using GodSaveTheScreen.Rendering;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace GodSaveTheScreen.App.Tests;

/// <summary>Sicherungen beim Speichern und Schließen während laufender Schreibvorgänge sowie Registrierung neuer Dokumente.</summary>
public sealed class AutoBackupLifecycleTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "gsts-backup-" + Guid.NewGuid().ToString("N"));
    private readonly IEditorService _editors = Substitute.For<IEditorService>();
    private readonly GatedProjectService _projects = new(new ProjectService(new DocumentExporter(), new ImageCodecService()));
    private readonly List<ImageDocument> _documents = [];
    private readonly AutoBackupService _service;

    public AutoBackupLifecycleTests()
    {
        var paths = Substitute.For<IAppPaths>();
        paths.AutosaveDirectory.Returns(_directory);
        _editors.OpenDocuments.Returns(_ => _documents.ToList());
        _service = new AutoBackupService(_editors, _projects, paths, Substitute.For<IDialogService>(), NullLogger<AutoBackupService>.Instance);
    }

    public void Dispose()
    {
        _service.Dispose();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private ImageDocument OpenDirty()
    {
        var document = new ImageDocument(PixelTools.Solid(40, 30, 200, 100, 50)) { IsDirty = true };
        document.Annotations.Add(new RectangleAnnotation { Rect = new RectD(2, 2, 10, 10) });
        _documents.Add(document);
        return document;
    }

    private string PathOf(ImageDocument document) => _service.BackupPath(document);

    private bool IdleTimerRunning() =>
        ((DispatcherTimer)typeof(AutoBackupService).GetField("_idle", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_service)!).IsEnabled;

    private void StopIdleTimer() =>
        ((DispatcherTimer)typeof(AutoBackupService).GetField("_idle", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_service)!).Stop();

    [StaFact]
    public async Task SpeichernWaehrendDerSicherung_HinterlaesstKeineSicherung()
    {
        var document = OpenDirty();
        _projects.Hold();
        var backup = _service.BackupAllAsync();

        document.MarkSaved();
        _projects.Release();
        await backup;

        File.Exists(PathOf(document)).ShouldBeFalse();
    }

    [StaFact]
    public async Task SchliessenWaehrendDerSicherung_ErzeugtKeineSicherung()
    {
        await _service.StartAsync(CancellationToken.None);
        var document = OpenDirty();
        _projects.Hold();
        var backup = _service.BackupAllAsync();

        _documents.Clear();
        _editors.DocumentClosed += Raise.Event<EventHandler<ImageDocument>>(_editors, document);
        _projects.Release();
        await backup;

        File.Exists(PathOf(document)).ShouldBeFalse();
        await _service.StopAsync(CancellationToken.None);
    }

    [StaFact]
    public async Task BearbeitungNachDemSpeichern_WirdWeiterGesichert()
    {
        var document = OpenDirty();
        await _service.BackupAllAsync();
        document.MarkSaved();
        await _service.BackupAllAsync();
        File.Exists(PathOf(document)).ShouldBeFalse();

        document.Undo.Execute(new AddAnnotationAction(document.Annotations, new EllipseAnnotation { Rect = new RectD(1, 1, 5, 5) }));
        await _service.BackupAllAsync();

        File.Exists(PathOf(document)).ShouldBeTrue();
    }

    [StaFact]
    public async Task NeuGeoeffnetesUngespeichertesDokument_StartetSofortDieRuhefrist()
    {
        await _service.StartAsync(CancellationToken.None);
        StopIdleTimer();
        var document = OpenDirty();

        _editors.DocumentOpened += Raise.Event<EventHandler<ImageDocument>>(_editors, document);

        IdleTimerRunning().ShouldBeTrue();
        await _service.StopAsync(CancellationToken.None);
    }

    [StaFact]
    public async Task NeuGeoeffnetesSauberesDokument_StartetKeineRuhefrist_BearbeitungAber_Schon()
    {
        await _service.StartAsync(CancellationToken.None);
        StopIdleTimer();
        var document = new ImageDocument(PixelTools.Solid(10, 10, 1, 2, 3));
        _documents.Add(document);

        _editors.DocumentOpened += Raise.Event<EventHandler<ImageDocument>>(_editors, document);
        IdleTimerRunning().ShouldBeFalse();

        document.Undo.Execute(new AddAnnotationAction(document.Annotations, new RectangleAnnotation { Rect = new RectD(1, 1, 5, 5) }));
        IdleTimerRunning().ShouldBeTrue();
        await _service.StopAsync(CancellationToken.None);
    }

    [StaFact]
    public async Task GeschlossenesDokument_HinterlaesstKeinAbonnement_AuchBeiMehrfacherMeldung()
    {
        await _service.StartAsync(CancellationToken.None);
        var document = OpenDirty();
        _editors.DocumentOpened += Raise.Event<EventHandler<ImageDocument>>(_editors, document);
        _editors.DocumentOpened += Raise.Event<EventHandler<ImageDocument>>(_editors, document);

        _documents.Clear();
        _editors.DocumentClosed += Raise.Event<EventHandler<ImageDocument>>(_editors, document);
        StopIdleTimer();
        document.Undo.Execute(new AddAnnotationAction(document.Annotations, new RectangleAnnotation { Rect = new RectD(1, 1, 5, 5) }));

        IdleTimerRunning().ShouldBeFalse();
        await _service.StopAsync(CancellationToken.None);
    }

    [StaFact]
    public async Task Sitzungsende_SichertAktuellenStandUndSchliessenBehaeltDieSicherung()
    {
        await _service.StartAsync(CancellationToken.None);
        var document = OpenDirty();
        var saved = OpenDirty();
        await _service.BackupAllAsync();
        document.Undo.Execute(new AddAnnotationAction(document.Annotations, new EllipseAnnotation { Rect = new RectD(1, 1, 5, 5) }));
        saved.MarkSaved();

        _service.SecureForSessionEnd();
        foreach (var closed in _documents.ToList())
        {
            _documents.Remove(closed);
            _editors.DocumentClosed += Raise.Event<EventHandler<ImageDocument>>(_editors, closed);
        }

        (await _projects.LoadAsync(PathOf(document))).Document.Annotations.Count.ShouldBe(2);
        File.Exists(PathOf(saved)).ShouldBeFalse();
        await _service.StopAsync(CancellationToken.None);
    }

    [StaFact]
    public async Task Sitzungsende_SichertAuchEinNieGesichertesDokument()
    {
        var document = OpenDirty();

        _service.SecureForSessionEnd();

        (await _projects.LoadAsync(PathOf(document))).Document.Annotations.Count.ShouldBe(1);
    }

    /// <summary>Hält <see cref="WriteAsync"/> auf Wunsch an, damit sich Speichern und Schließen mitten in einer Sicherung testen lassen.</summary>
    private sealed class GatedProjectService(IProjectService inner) : IProjectService
    {
        private TaskCompletionSource? _gate;

        public void Hold() => _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Release() => _gate?.SetResult();

        public async Task WriteAsync(ProjectContent content, string path, CancellationToken cancellationToken = default)
        {
            if (_gate is not null)
            {
                await _gate.Task;
            }

            await inner.WriteAsync(content, path, cancellationToken);
        }

        public Task SaveAsync(ImageDocument document, string path, CancellationToken cancellationToken = default) => inner.SaveAsync(document, path, cancellationToken);

        public Task<LoadedProject> LoadAsync(string path, CancellationToken cancellationToken = default) => inner.LoadAsync(path, cancellationToken);

        public Task<byte[]?> ReadPreviewAsync(string path, CancellationToken cancellationToken = default) => inner.ReadPreviewAsync(path, cancellationToken);

        public ProjectContent Snapshot(ImageDocument document, byte[] basePng) => inner.Snapshot(document, basePng);

        public byte[] EncodeBase(ImageDocument document) => inner.EncodeBase(document);
    }
}
