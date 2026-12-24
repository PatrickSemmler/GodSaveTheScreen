using System.Windows.Input;
using CaptureMode = GodSaveTheScreen.Core.Capture.CaptureMode;
using GodSaveTheScreen.App.Resources;
using GodSaveTheScreen.App.Services;
using GodSaveTheScreen.Core.Capture;
using GodSaveTheScreen.Core.Imaging;
using GodSaveTheScreen.Core.Project;
using GodSaveTheScreen.Core.Services;
using GodSaveTheScreen.Core.Settings;
using GodSaveTheScreen.Rendering;
using Microsoft.Extensions.Logging;
using Wpf.Ui.Controls;

namespace GodSaveTheScreen.App.Capture;

/// <summary>Wo das Ergebnis einer Aufnahme angezeigt wird.</summary>
public enum CaptureSurface
{
    Toast,
    Menu,
}

/// <summary>
/// Ein aufgenommenes Bild, das noch kein endgültiges Ziel hat. „Gesichert“ heißt: Das Bild liegt in der Zwischenablage, in einer Datei
/// oder im Editor – dann darf es verschwinden, ohne dass etwas verloren geht.
/// </summary>
public sealed class CaptureResultSession
{
    public CaptureResultSession(CaptureResultContext context, PixelBuffer image)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(image);
        Document = context.Document;
        Image = image;
        Mode = context.Mode;
        WindowTitle = context.WindowTitle;
        Timestamp = context.Timestamp;
        SavedPath = context.SavedPath;
        IsCopied = context.IsCopied;
    }

    public ImageDocument Document { get; }

    /// <summary>Das Ergebnisbild (Objekte und Rahmen eingerechnet).</summary>
    public PixelBuffer Image { get; }

    public CaptureMode Mode { get; }

    public string? WindowTitle { get; }

    public DateTimeOffset Timestamp { get; }

    public string? SavedPath { get; private set; }

    /// <summary>Laufender Speichervorgang ohne Rückfrage.</summary>
    internal Task? Saving { get; set; }

    public bool IsCopied { get; private set; }

    /// <summary>Das Dokument wurde in einem Editorfenster geöffnet (dessen Sicherung und Rückfrage beim Schließen greifen).</summary>
    public bool IsInEditor { get; private set; }

    public bool IsSecured => IsCopied || IsInEditor || !string.IsNullOrEmpty(SavedPath);

    public event EventHandler? Changed;

    public void MarkSaved(string path)
    {
        SavedPath = path;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void MarkCopied()
    {
        IsCopied = true;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void MarkInEditor()
    {
        IsInEditor = true;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>Ein Ziel für ein aufgenommenes Bild (Hinweisschaltfläche bzw. Menüeintrag). Neue Ziele hängen sich per DI ein.</summary>
public interface ICaptureDestination
{
    string Id { get; }

    string Name { get; }

    SymbolRegular Symbol { get; }

    /// <summary>Taste im Menü.</summary>
    Key Key { get; }

    /// <summary>Beschriftung der Taste (aus den Ressourcen, je Sprache).</summary>
    string KeyLabel { get; }

    /// <summary>Schließt den Hinweis nach erfolgreicher Ausführung (der Editor übernimmt das Bild).</summary>
    bool ClosesToast { get; }

    /// <summary>Führt das Ziel aus. Wirft bei Fehlern; das Bild bleibt dann erhalten. <c>false</c> = vom Benutzer abgebrochen.</summary>
    Task<bool> ExecuteAsync(CaptureResultSession session);
}

/// <summary>Speichert ein Bild ohne Rückfrage nach den Einstellungen (Überlauf und Beenden).</summary>
public interface ICaptureSessionSaver
{
    Task SaveAsync(CaptureResultSession session);
}

internal static class DestinationKeys
{
    public static Key Parse(string label) =>
        Enum.TryParse<Key>(label, ignoreCase: true, out var key) ? key : Key.None;
}

public sealed class EditDestination : ICaptureDestination
{
    private readonly IEditorService _editors;

    public EditDestination(IEditorService editors) => _editors = editors;

    public string Id => "edit";

    public string Name => Strings.Capture_Edit;

    public SymbolRegular Symbol => SymbolRegular.Edit24;

    public Key Key => DestinationKeys.Parse(KeyLabel);

    public string KeyLabel => Strings.Capture_EditKey;

    public bool ClosesToast => true;

    public Task<bool> ExecuteAsync(CaptureResultSession session)
    {
        _editors.Open(session.Document);
        session.MarkInEditor();
        return Task.FromResult(true);
    }
}

public sealed class CopyDestination : ICaptureDestination
{
    private readonly IClipboardService _clipboard;

    public CopyDestination(IClipboardService clipboard) => _clipboard = clipboard;

    public string Id => "copy";

    public string Name => Strings.Capture_Copy;

    public SymbolRegular Symbol => SymbolRegular.Copy24;

    public Key Key => DestinationKeys.Parse(KeyLabel);

    public string KeyLabel => Strings.Capture_CopyKey;

    public bool ClosesToast => false;

    public Task<bool> ExecuteAsync(CaptureResultSession session)
    {
        _clipboard.SetImage(session.Image);
        session.MarkCopied();
        return Task.FromResult(true);
    }
}

public sealed class SaveDestination : ICaptureDestination, ICaptureSessionSaver
{
    private readonly ISettingsService _settings;
    private readonly ILogger<SaveDestination> _logger;

    public SaveDestination(ISettingsService settings, ILogger<SaveDestination> logger)
    {
        _settings = settings;
        _logger = logger;
    }

    public string Id => "save";

    public string Name => Strings.Capture_Save;

    public SymbolRegular Symbol => SymbolRegular.Save24;

    public Key Key => DestinationKeys.Parse(KeyLabel);

    public string KeyLabel => Strings.Capture_SaveKey;

    public bool ClosesToast => false;

    public async Task<bool> ExecuteAsync(CaptureResultSession session)
    {
        await SaveAsync(session);
        return true;
    }

    public Task SaveAsync(CaptureResultSession session)
    {
        if (!string.IsNullOrEmpty(session.SavedPath))
        {
            return Task.CompletedTask;
        }

        // Ein zweiter Klick (oder das Beenden) während des Kodierens wartet auf denselben Vorgang statt eine zweite Datei anzulegen.
        if (session.Saving is { IsCompleted: false } running)
        {
            return running;
        }

        return session.Saving = SaveCoreAsync(session);
    }

    private async Task SaveCoreAsync(CaptureResultSession session)
    {
        var path = await CaptureFileWriter.WriteAsync(
            _settings.Current, session.Image, session.Document.DpiX, session.Document.DpiY, session.Mode, session.WindowTitle, session.Timestamp)
            .ConfigureAwait(false);
        _logger.LogInformation("Aufnahme gespeichert: {Path}", path);
        session.MarkSaved(path);
    }
}

public sealed class SaveAsDestination : ICaptureDestination
{
    private readonly ISettingsService _settings;
    private readonly IDialogService _dialogs;
    private readonly IProjectService _projects;

    public SaveAsDestination(ISettingsService settings, IDialogService dialogs, IProjectService projects)
    {
        _settings = settings;
        _dialogs = dialogs;
        _projects = projects;
    }

    public string Id => "saveas";

    public string Name => Strings.Capture_SaveAs;

    public SymbolRegular Symbol => SymbolRegular.SaveEdit24;

    public Key Key => DestinationKeys.Parse(KeyLabel);

    public string KeyLabel => Strings.Capture_SaveAsKey;

    public bool ClosesToast => false;

    public async Task<bool> ExecuteAsync(CaptureResultSession session)
    {
        var settings = _settings.Current;
        var suggestion = CaptureFileWriter.SuggestFileName(settings, session.Mode, session.WindowTitle, session.Timestamp);
        var directory = string.IsNullOrWhiteSpace(settings.LastSaveDirectory) ? CaptureFileWriter.ResolveDirectory(settings) : settings.LastSaveDirectory;
        if (_dialogs.PickDocumentSavePath(suggestion, directory, settings.LastSaveFormat, preferProject: false) is not { } picked)
        {
            return false;
        }

        if (picked.Format is { } format)
        {
            var (image, dpiX, dpiY) = (session.Image, session.Document.DpiX, session.Document.DpiY);
            await CaptureFileWriter.WriteAtomicAsync(picked.Path, await Task.Run(() => image.Encode(format, dpiX, dpiY)));
        }
        else
        {
            await _projects.SaveAsync(session.Document, picked.Path);
        }

        session.MarkSaved(picked.Path);
        return true;
    }
}
