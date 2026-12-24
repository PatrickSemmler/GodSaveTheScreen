using System.IO;
using GodSaveTheScreen.App.Services;
using GodSaveTheScreen.Core.Capture;
using GodSaveTheScreen.Core.Imaging;
using GodSaveTheScreen.Core.Naming;
using GodSaveTheScreen.Core.Services;
using GodSaveTheScreen.Core.Settings;
using GodSaveTheScreen.Rendering;
using Microsoft.Extensions.Logging;

namespace GodSaveTheScreen.App.Capture;

/// <summary>Kopiert das Bild in die Zwischenablage (Einstellung „In Zwischenablage kopieren“).</summary>
public sealed class CopyToClipboardAction : IPostCaptureAction
{
    private readonly ISettingsService _settings;
    private readonly IClipboardService _clipboard;
    private readonly IDocumentExporter _exporter;

    public CopyToClipboardAction(ISettingsService settings, IClipboardService clipboard, IDocumentExporter exporter)
    {
        _settings = settings;
        _clipboard = clipboard;
        _exporter = exporter;
    }

    public Task ExecuteAsync(CaptureResultContext context)
    {
        if (_settings.Current.CopyToClipboard)
        {
            _clipboard.SetImage(context.Render(_exporter));
            context.IsCopied = true;
        }

        return Task.CompletedTask;
    }
}

/// <summary>Schreibt ein Bild nach Dateinamensmuster und Zielordner der Einstellungen (gemeinsam für „Automatisch speichern“ und das Ziel „Speichern“).</summary>
public static class CaptureFileWriter
{
    /// <summary>Standardzielordner: <c>%USERPROFILE%\Pictures\Screenshots\GodSaveTheScreen</c>.</summary>
    public static string DefaultDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots", "GodSaveTheScreen");

    public static string ResolveDirectory(AppSettings settings) =>
        string.IsNullOrWhiteSpace(settings.AutoSaveDirectory) ? DefaultDirectory : settings.AutoSaveDirectory;

    /// <summary>Ein vorgeschlagener, noch nicht vergebener Dateiname im Zielordner (für „Speichern unter …“).</summary>
    public static string SuggestFileName(AppSettings settings, CaptureMode mode, string? windowTitle, DateTimeOffset timestamp) =>
        Path.GetFileName(FileNamePattern.BuildPath(
            settings.FileNamePattern,
            ResolveDirectory(settings),
            settings.AutoSaveFormat.FileExtension(),
            new FileNameContext(timestamp, CaptureModeNames.Get(mode), windowTitle),
            _ => false));

    // Namen, die gerade kodiert und geschrieben werden: die Datei gibt es erst nach dem Umbenennen.
    private static readonly HashSet<string> Pending = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Kodiert im Hintergrund, schreibt atomar (temporäre Datei, dann Umbenennen) und liefert den Pfad.</summary>
    public static async Task<string> WriteAsync(
        AppSettings settings, PixelBuffer image, double dpiX, double dpiY, CaptureMode mode, string? windowTitle, DateTimeOffset timestamp)
    {
        var directory = ResolveDirectory(settings);
        Directory.CreateDirectory(directory);

        var fileContext = new FileNameContext(timestamp, CaptureModeNames.Get(mode), windowTitle);
        string path;
        lock (Pending)
        {
            path = FileNamePattern.BuildPath(
                settings.FileNamePattern, directory, settings.AutoSaveFormat.FileExtension(), fileContext, p => File.Exists(p) || Pending.Contains(p));
            Pending.Add(path);
        }

        try
        {
            // Ohne Rückkehr auf den UI-Thread: App.OnExit wartet blockierend auf diesen Vorgang.
            var format = settings.AutoSaveFormat;
            var data = await Task.Run(() => image.Encode(format, dpiX, dpiY)).ConfigureAwait(false);
            await WriteAtomicAsync(path, data).ConfigureAwait(false);
            return path;
        }
        finally
        {
            lock (Pending)
            {
                Pending.Remove(path);
            }
        }
    }

    /// <summary>Über eine temporäre Datei: ein Abbruch hinterlässt keine abgeschnittene Bilddatei unter dem Zielnamen.</summary>
    public static async Task WriteAtomicAsync(string path, byte[] data)
    {
        var temp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            await File.WriteAllBytesAsync(temp, data).ConfigureAwait(false);
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
            {
                File.Delete(temp);
            }
        }
    }
}

/// <summary>Speichert das Bild automatisch nach Dateinamensmuster (Einstellung „Automatisch speichern“).</summary>
public sealed class AutoSaveAction : IPostCaptureAction
{
    private readonly ISettingsService _settings;
    private readonly INotificationService _notifications;
    private readonly IDocumentExporter _exporter;
    private readonly ILogger<AutoSaveAction> _logger;

    public AutoSaveAction(ISettingsService settings, INotificationService notifications, IDocumentExporter exporter, ILogger<AutoSaveAction> logger)
    {
        _settings = settings;
        _notifications = notifications;
        _exporter = exporter;
        _logger = logger;
    }

    /// <summary>Standardzielordner: <c>%USERPROFILE%\Pictures\Screenshots\GodSaveTheScreen</c>.</summary>
    public static string DefaultDirectory => CaptureFileWriter.DefaultDirectory;

    public static string ResolveDirectory(AppSettings settings) => CaptureFileWriter.ResolveDirectory(settings);

    public async Task ExecuteAsync(CaptureResultContext context)
    {
        var settings = _settings.Current;
        if (!settings.AutoSave)
        {
            return;
        }

        var path = await CaptureFileWriter.WriteAsync(
            settings, context.Render(_exporter), context.Document.DpiX, context.Document.DpiY, context.Mode, context.WindowTitle, context.Timestamp);
        context.SavedPath = path;

        _logger.LogInformation("Automatisch gespeichert: {Path}", path);

        // Hinweis und Menü zeigen den Pfad selbst; zwei Meldungen für dasselbe Ereignis wären zu viel.
        if (settings.AfterCapture == AfterCaptureSetting.Editor)
        {
            _notifications.ShowSaved(path);
        }
    }
}

/// <summary>Letzte Aktion der Kette: öffnet den Editor oder zeigt Hinweis bzw. Menü (Einstellung „Nach der Aufnahme“).</summary>
public sealed class PresentCaptureAction : IPostCaptureAction
{
    private readonly ISettingsService _settings;
    private readonly IEditorService _editors;
    private readonly IDocumentExporter _exporter;
    private readonly ICaptureResultPresenter _presenter;

    public PresentCaptureAction(ISettingsService settings, IEditorService editors, IDocumentExporter exporter, ICaptureResultPresenter presenter)
    {
        _settings = settings;
        _editors = editors;
        _exporter = exporter;
        _presenter = presenter;
    }

    public async Task ExecuteAsync(CaptureResultContext context)
    {
        switch (_settings.Current.AfterCapture)
        {
            case AfterCaptureSetting.Notification:
                await _presenter.PresentAsync(CreateSession(context), CaptureSurface.Toast);
                break;
            case AfterCaptureSetting.Menu:
                await _presenter.PresentAsync(CreateSession(context), CaptureSurface.Menu);
                break;
            default:
                _editors.Open(context.Document);
                break;
        }
    }

    private CaptureResultSession CreateSession(CaptureResultContext context) =>
        new(context, context.Render(_exporter));
}
