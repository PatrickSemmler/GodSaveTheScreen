using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using GodSaveTheScreen.App.Resources;
using GodSaveTheScreen.Core.Imaging;
using GodSaveTheScreen.Core.Project;
using GodSaveTheScreen.Core.Services;
using GodSaveTheScreen.Core.Settings;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace GodSaveTheScreen.App.Services;

/// <summary>Sichert ungespeicherte Dokumente automatisch und bietet sie nach einem Absturz zur Wiederherstellung an.</summary>
public interface IAutoBackupService
{
    /// <summary>Sucht verwaiste Sicherungen und fragt, ob sie wiederhergestellt werden sollen; liefert die Zahl der geöffneten Dokumente.</summary>
    Task<int> RecoverAsync();

    /// <summary>Sichert alle geänderten, ungespeicherten Dokumente sofort.</summary>
    Task BackupAllAsync();
}

/// <summary>
/// Alle <see cref="Interval"/> und kurz nach der letzten Änderung (<see cref="IdleDelay"/>) wird jedes ungespeicherte Dokument als
/// <c>{DocumentId}.gsts</c> im Sicherungsordner abgelegt. Der Schnappschuss entsteht auf dem UI-Thread, das Kodieren und Schreiben im Hintergrund.
/// Speichern oder Schließen löscht die Sicherung.
/// </summary>
public sealed class AutoBackupService : IHostedService, IAutoBackupService, IDisposable
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan IdleDelay = TimeSpan.FromSeconds(10);

    private readonly IEditorService _editors;
    private readonly IProjectService _projects;
    private readonly IAppPaths _paths;
    private readonly IDialogService _dialogs;
    private readonly ILogger<AutoBackupService> _logger;
    private readonly Dictionary<ImageDocument, State> _states = [];
    private DispatcherTimer? _interval;
    private DispatcherTimer? _idle;
    private bool _running;

    private static Dispatcher UiDispatcher => Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;

    public AutoBackupService(IEditorService editors, IProjectService projects, IAppPaths paths, IDialogService dialogs, ILogger<AutoBackupService> logger)
    {
        _editors = editors;
        _projects = projects;
        _paths = paths;
        _dialogs = dialogs;
        _logger = logger;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        UiDispatcher.Invoke(() =>
        {
            _interval = new DispatcherTimer(DispatcherPriority.Background, UiDispatcher) { Interval = Interval };
            _interval.Tick += async (_, _) => await BackupAllAsync();
            _interval.Start();
            _idle = new DispatcherTimer(DispatcherPriority.Background, UiDispatcher) { Interval = IdleDelay };
            _idle.Tick += async (_, _) =>
            {
                _idle.Stop();
                await BackupAllAsync();
            };
            _editors.DocumentOpened += OnDocumentOpened;
            _editors.DocumentClosed += OnDocumentClosed;
            foreach (var document in _editors.OpenDocuments)
            {
                OnDocumentOpened(this, document);
            }
        });
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        UiDispatcher.Invoke(() =>
        {
            _interval?.Stop();
            _idle?.Stop();
            _editors.DocumentOpened -= OnDocumentOpened;
            _editors.DocumentClosed -= OnDocumentClosed;
        });
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        _interval?.Stop();
        _idle?.Stop();
    }

    public string BackupPath(ImageDocument document) => Path.Combine(_paths.AutosaveDirectory, $"{document.DocumentId}{ProjectSerializer.Extension}");

    public async Task BackupAllAsync()
    {
        if (_running)
        {
            return;
        }

        _running = true;
        try
        {
            foreach (var document in _editors.OpenDocuments)
            {
                // Während der Sicherung eines anderen Dokuments kann dieses geschlossen worden sein.
                if (!_editors.OpenDocuments.Contains(document))
                {
                    continue;
                }

                var state = Track(document);
                if (!document.IsDirty)
                {
                    await DeleteBackupAsync(document, state);
                    state.Changed = false;
                    continue;
                }

                if (state.Changed || !state.HasBackup)
                {
                    await BackupAsync(document, state);
                }
            }
        }
        finally
        {
            _running = false;
        }
    }

    private async Task BackupAsync(ImageDocument document, State state)
    {
        // Je Dokument höchstens ein Schreib- oder Löschvorgang; Speichern und Schließen warten darauf.
        await state.Gate.WaitAsync();
        try
        {
            if (state.Closed || !document.IsDirty)
            {
                return;
            }

            state.Changed = false;
            // Das Basisbild ändert sich nur durch einen Schnitt (neue Instanz): dann muss es neu kodiert werden.
            if (state.BasePng is null || !ReferenceEquals(state.BaseImage, document.BaseImage))
            {
                var image = document.BaseImage;
                state.BasePng = await Task.Run(() => _projects.EncodeBase(document));
                state.BaseImage = image;
            }
            var content = _projects.Snapshot(document, state.BasePng);
            await _projects.WriteAsync(content, BackupPath(document));
            state.HasBackup = true;
            if (state.Closed || !document.IsDirty)
            {
                // Währenddessen gespeichert oder geschlossen: die eben geschriebene Sicherung ist überholt.
                DeleteFile(document);
                state.HasBackup = false;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException or OutOfMemoryException)
        {
            // Eine fehlgeschlagene Sicherung darf die Arbeit nicht stören; beim nächsten Durchlauf erneut versuchen.
            state.Changed = true;
            _logger.LogWarning(ex, "Automatische Sicherung fehlgeschlagen");
        }
        finally
        {
            state.Gate.Release();
        }
    }

    private State Track(ImageDocument document)
    {
        if (_states.TryGetValue(document, out var existing))
        {
            return existing;
        }

        var state = new State { Changed = document.IsDirty };
        _states[document] = state;
        EventHandler undoChanged = (_, _) =>
        {
            state.Changed = true;
            RestartIdleTimer();
        };
        PropertyChangedEventHandler propertyChanged = (_, e) =>
        {
            if (e.PropertyName == nameof(ImageDocument.IsDirty) && !document.IsDirty)
            {
                // Gespeichert: die Sicherung wird nicht mehr gebraucht.
                state.HasBackup = false;
                _ = DeleteBackupAsync(document, state);
            }
        };
        document.Undo.Changed += undoChanged;
        document.PropertyChanged += propertyChanged;
        state.Detach = () =>
        {
            document.Undo.Changed -= undoChanged;
            document.PropertyChanged -= propertyChanged;
        };
        return state;
    }

    private void RestartIdleTimer()
    {
        if (_idle is null)
        {
            return;
        }

        _idle.Stop();
        _idle.Start();
    }

    private void OnDocumentOpened(object? sender, ImageDocument document)
    {
        Track(document);
        if (document.IsDirty)
        {
            // Ein bereits ungespeichert geöffnetes Dokument (neue Aufnahme) bekommt die erste Sicherung nach der Ruhefrist.
            RestartIdleTimer();
        }
    }

    private void OnDocumentClosed(object? sender, ImageDocument document)
    {
        if (!_states.Remove(document, out var state))
        {
            DeleteFile(document);
            return;
        }

        state.Closed = true;
        state.Detach?.Invoke();
        state.BasePng = null;
        state.BaseImage = null;
        _ = DeleteBackupAsync(document, state);
    }

    private async Task DeleteBackupAsync(ImageDocument document, State state)
    {
        await state.Gate.WaitAsync();
        try
        {
            // Zwischenzeitlich erneut geändert (gespeichert, dann weiterbearbeitet): eine Sicherung gehört dann dem neuen Stand.
            if (state.Closed || !document.IsDirty)
            {
                DeleteFile(document);
            }
        }
        finally
        {
            state.Gate.Release();
        }
    }

    private void DeleteFile(ImageDocument document)
    {
        try
        {
            var path = BackupPath(document);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Sicherung konnte nicht gelöscht werden");
        }
    }

    public async Task<int> RecoverAsync()
    {
        string[] files;
        try
        {
            files = Directory.Exists(_paths.AutosaveDirectory)
                ? Directory.GetFiles(_paths.AutosaveDirectory, "*" + ProjectSerializer.Extension)
                : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Sicherungsordner konnte nicht gelesen werden");
            return 0;
        }

        if (files.Length == 0)
        {
            return 0;
        }

        var answer = _dialogs.AskRecovery(
            Strings.Recovery_Title,
            string.Format(CultureInfo.CurrentUICulture, Strings.Recovery_Message, files.Length));
        if (answer == RecoveryAnswer.Later)
        {
            return 0;
        }

        var opened = 0;
        var failed = 0;
        foreach (var file in files)
        {
            if (answer == RecoveryAnswer.Discard)
            {
                // Ausdrücklich verworfen.
                TryDelete(file);
                continue;
            }

            switch (await TryOpenBackupAsync(file))
            {
                case BackupOutcome.Opened:
                    opened++;
                    TryDelete(file);
                    break;
                case BackupOutcome.Corrupt:
                    // Nicht lesbar: unter anderem Namen aufheben, damit sie nicht bei jedem Start erneut angeboten wird.
                    failed++;
                    TryQuarantine(file);
                    break;
                default:
                    // Vorübergehender Fehler: die Datei bleibt unverändert für den nächsten Start liegen.
                    failed++;
                    break;
            }
        }

        if (failed > 0)
        {
            _dialogs.ShowError(
                Strings.Recovery_Title,
                string.Format(CultureInfo.CurrentUICulture, Strings.Recovery_FailedMessage, failed, _paths.AutosaveDirectory));
        }

        return opened;
    }

    private async Task<BackupOutcome> TryOpenBackupAsync(string file)
    {
        try
        {
            var loaded = await _projects.LoadAsync(file);
            var document = loaded.Document;
            // Die Sicherung ist keine Projektdatei des Anwenders: ungespeichert und unbenannt öffnen.
            document.ProjectPath = null;
            document.IsDirty = true;
            _editors.Open(document, Strings.Recovery_Info);
            return BackupOutcome.Opened;
        }
        catch (ProjectFormatException ex)
        {
            _logger.LogWarning(ex, "Sicherung {File} ist beschädigt", file);
            return BackupOutcome.Corrupt;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Sicherung {File} konnte nicht gelesen werden", file);
            return BackupOutcome.Unreadable;
        }
    }

    private void TryQuarantine(string file)
    {
        try
        {
            File.Move(file, $"{file}.{DateTime.Now:yyyyMMdd-HHmmss}.defekt", overwrite: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Sicherung {File} konnte nicht beiseitegelegt werden", file);
        }
    }

    private void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Sicherung {File} konnte nicht gelöscht werden", file);
        }
    }

    private enum BackupOutcome
    {
        Opened,
        Corrupt,
        Unreadable,
    }

    private sealed class State
    {
        public bool Changed { get; set; }

        public bool HasBackup { get; set; }

        public byte[]? BasePng { get; set; }

        /// <summary>Das Basisbild, zu dem <see cref="BasePng"/> gehört.</summary>
        public Core.Imaging.PixelBuffer? BaseImage { get; set; }

        public SemaphoreSlim Gate { get; } = new(1, 1);

        public bool Closed { get; set; }

        public Action? Detach { get; set; }
    }
}
