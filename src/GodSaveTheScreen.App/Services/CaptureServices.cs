using GodSaveTheScreen.App.Capture;
using GodSaveTheScreen.Capture;
using GodSaveTheScreen.Core.Capture;
using GodSaveTheScreen.Core.Imaging;

namespace GodSaveTheScreen.App.Services;

/// <summary>Blendet beim Aufnehmen alle sichtbaren eigenen Fenster aus und zeigt sie danach wieder.</summary>
public interface IWindowVisibilityService
{
    /// <summary>Blendet aus; <c>Dispose</c> blendet die zuvor sichtbaren Fenster wieder ein.</summary>
    IDisposable HideAll();
}

/// <summary>Countdown vor der Aufnahme.</summary>
public interface ICountdownService
{
    /// <summary>Zählt herunter. <c>true</c> = abgelaufen, <c>false</c> = abgebrochen (Esc, Klick oder Token).</summary>
    Task<bool> RunAsync(TimeSpan delay, CancellationToken cancellationToken);
}

/// <summary>Interaktive Auswahl auf dem eingefrorenen Desktop.</summary>
public interface ISelectionService
{
    /// <summary>Liefert die Auswahl oder <c>null</c> bei Abbruch.</summary>
    Task<SelectionResult?> SelectAsync(ScreenSnapshot snapshot, CaptureMode mode, CancellationToken cancellationToken = default);

    /// <summary>Wie <see cref="SelectAsync(ScreenSnapshot, CaptureMode, CancellationToken)"/>, mit eigenem Hinweistext im Overlay (<c>null</c> = der zum Modus passende).</summary>
    Task<SelectionResult?> SelectAsync(ScreenSnapshot snapshot, CaptureMode mode, string? hint, CancellationToken cancellationToken = default);

    /// <summary>Auswahl mit Optionen (Hinweistext, feste Startgröße, Größenleiste). Die übrigen Überladungen leiten hierher.</summary>
    Task<SelectionResult?> SelectAsync(ScreenSnapshot snapshot, CaptureMode mode, SelectionOptions options, CancellationToken cancellationToken = default);
}

/// <summary>Ergebnis einer Aufnahme, auf dem die Nachaufnahme-Aktionen arbeiten.</summary>
public sealed record CaptureResultContext(ImageDocument Document, CaptureMode Mode, string? WindowTitle, DateTimeOffset Timestamp)
{
    /// <summary>Pfad der automatisch gespeicherten Datei (von <c>AutoSaveAction</c> gesetzt).</summary>
    public string? SavedPath { get; set; }

    /// <summary>Das Bild liegt in der Zwischenablage (von <c>CopyToClipboardAction</c> gesetzt).</summary>
    public bool IsCopied { get; set; }

    private PixelBuffer? _rendered;

    /// <summary>Das Ergebnisbild (Objekte und Rahmen eingerechnet), einmal je Aufnahme berechnet und von allen Aktionen geteilt.</summary>
    public PixelBuffer Render(IDocumentExporter exporter) => _rendered ??= exporter.Render(Document);
}

/// <summary>Aktion nach der Aufnahme (Zwischenablage, Auto-Speichern, Editor). Fehler stoppen andere Aktionen nicht.</summary>
public interface IPostCaptureAction
{
    Task ExecuteAsync(CaptureResultContext context);
}

/// <summary>Benachrichtigungen im Infobereich.</summary>
public interface INotificationService
{
    /// <summary>„Gespeichert unter …“; Klick öffnet den Ordner.</summary>
    void ShowSaved(string path);

    /// <summary>Weist auf eine neuere Version hin (einmal je Version); Klick öffnet die Release-Seite.</summary>
    void ShowUpdateAvailable(string version, string url);
}

/// <summary>Oberfläche der Anwendung (Fenster öffnen, beenden).</summary>
public interface IAppShell
{
    void ShowStartWindow();

    void ShowSettings();

    /// <summary>Zeigt die Übersicht der Tastenkürzel; mit <paramref name="tools"/> auch die Werkzeugkürzel des Editors.</summary>
    void ShowShortcuts(GodSaveTheScreen.App.Editor.Tools.ToolRegistry? tools = null);

    /// <summary>Öffnet die Benutzeranleitung, optional am Abschnitt <paramref name="topic"/> (<see cref="HelpTopics"/>).</summary>
    void ShowHelp(string? topic = null);

    /// <summary>Beendet die Anwendung; fragt bei ungespeicherten Editoren nach.</summary>
    void ExitApplication();
}
