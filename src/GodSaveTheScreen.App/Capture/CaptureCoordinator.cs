using System.Globalization;
using System.IO;
using GodSaveTheScreen.App.Resources;
using GodSaveTheScreen.App.Services;
using GodSaveTheScreen.Capture;
using GodSaveTheScreen.Core.Annotations;
using GodSaveTheScreen.Core.Capture;
using GodSaveTheScreen.Core.Geometry;
using GodSaveTheScreen.Core.Imaging;
using GodSaveTheScreen.Core.Services;
using GodSaveTheScreen.Core.Settings;
using GodSaveTheScreen.Rendering;
using Microsoft.Extensions.Logging;

namespace GodSaveTheScreen.App.Capture;

public enum FullScreenScope
{
    CurrentMonitor,
    AllMonitors,
}

/// <summary>Auftrag für eine Aufnahme. <see cref="Delay"/> = Timer vor dem Einfrieren.</summary>
public sealed record CaptureRequest(CaptureMode Mode, TimeSpan Delay = default, FullScreenScope Scope = FullScreenScope.CurrentMonitor)
{
    /// <summary>Auftrag mit dem Standard-Timer aus den Einstellungen (Hotkey, Tray).</summary>
    public static CaptureRequest FromSettings(AppSettings settings, CaptureMode mode) =>
        new(mode, TimeSpan.FromSeconds(Math.Max(0, settings.DefaultTimerSeconds)));
}

/// <summary>Startet Aufnahmen (vom Editor aus nutzbar, ohne den Koordinator zu kennen).</summary>
public interface ICaptureLauncher
{
    /// <summary>Eine Aufnahme läuft gerade (Timer, Auswahl oder Ergebnis).</summary>
    bool IsCapturing { get; }

    Task StartAsync(CaptureRequest request, CancellationToken cancellationToken = default);
}

/// <summary>
/// Steuert den Ablauf Timer → Snapshot → Overlays → Ergebnis → Nachaufnahme-Aktionen.
/// Es läuft immer nur eine Aufnahme; weitere Aufträge (z. B. Hotkey) werden währenddessen ignoriert.
/// </summary>
public sealed class CaptureCoordinator : ICaptureLauncher
{
    private const int RoundedCornerRadius = 8;
    private const int Windows11Build = 22000;

    /// <summary>Startgröße des Modus „Feste Maße“, solange noch keine Größe genutzt wurde.</summary>
    private static readonly SizeI DefaultFixedSize = new(1280, 720);

    private static readonly TimeSpan HideAnimationDelay = TimeSpan.FromMilliseconds(150);

    private readonly IScreenCaptureService _capture;
    private readonly IMonitorService _monitors;
    private readonly IWindowContentCapture _windowContent;
    private readonly IWindowVisibilityService _visibility;
    private readonly ICountdownService _countdown;
    private readonly ISelectionService _selection;
    private readonly IReadOnlyList<IPostCaptureAction> _actions;
    private readonly ISettingsService _settings;
    private readonly IDialogService _dialogs;
    private readonly ILogger<CaptureCoordinator> _logger;
    private readonly IOcrResultPresenter? _ocr;
    private readonly IScrollCaptureSession? _scroll;
    private readonly ILastRegionStore? _lastRegion;
    private readonly ICaptureResultPresenter? _presenter;
    private readonly IModalDialogProbe? _modalDialogs;
    private CancellationTokenSource? _cancellation;

    public CaptureCoordinator(
        IScreenCaptureService capture,
        IMonitorService monitors,
        IWindowContentCapture windowContent,
        IWindowVisibilityService visibility,
        ICountdownService countdown,
        ISelectionService selection,
        IEnumerable<IPostCaptureAction> actions,
        ISettingsService settings,
        IDialogService dialogs,
        ILogger<CaptureCoordinator> logger,
        IOcrResultPresenter? ocr = null,
        IScrollCaptureSession? scroll = null,
        ILastRegionStore? lastRegion = null,
        ICaptureResultPresenter? presenter = null,
        IModalDialogProbe? modalDialogs = null)
    {
        _modalDialogs = modalDialogs;
        _lastRegion = lastRegion;
        _presenter = presenter;
        _capture = capture;
        _monitors = monitors;
        _windowContent = windowContent;
        _visibility = visibility;
        _countdown = countdown;
        _selection = selection;
        _actions = actions.ToList();
        _settings = settings;
        _dialogs = dialogs;
        _logger = logger;
        _ocr = ocr;
        _scroll = scroll;
    }

    public bool IsCapturing { get; private set; }

    /// <summary>Bricht eine laufende Aufnahme ab (Countdown oder Auswahl).</summary>
    public void CancelCurrent() => _cancellation?.Cancel();

    public async Task StartAsync(CaptureRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (IsCapturing)
        {
            return;
        }

        // Das Ausblenden würde offene Dialoge mit ihrer Abbruch-Antwort beenden: erst beantworten lassen.
        if (_modalDialogs?.ActivateOpenDialog() == true)
        {
            _logger.LogInformation("Aufnahme {Mode} nicht gestartet: ein Dialog ist offen", request.Mode);
            return;
        }

        IsCapturing = true;

        CaptureResultContext? result = null;
        PixelBuffer? textImage = null;
        string? notice = null;
        IDisposable? hidden = null;
        try
        {
            // Ein offenes Menü würde das Auswahl-Overlay stören: es wird zum Hinweis.
            _presenter?.DemoteMenu();

            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _cancellation = cancellation;
            var token = cancellation.Token;
            hidden = _visibility.HideAll();

            if (request.Delay > TimeSpan.Zero && !await _countdown.RunAsync(request.Delay, token))
            {
                _logger.LogInformation("Aufnahme während des Countdowns abgebrochen");
                return;
            }

            await Task.Delay(HideAnimationDelay, token);

            var currentMonitor = _monitors.GetMonitorAtCursor();
            // „Text aufnehmen“ und die Scroll-Aufnahme nehmen ohne Mauszeiger auf: er stört die Erkennung bzw. wäre in jedem Teilbild zu sehen.
            var snapshot = _capture.CaptureVirtualScreen(request.Mode is not (CaptureMode.Text or CaptureMode.Scrolling) && _settings.Current.CaptureCursor);
            _logger.LogInformation(
                "Aufnahme {Mode}: Snapshot {Width}x{Height} bei ({Left},{Top}), {Monitors} Monitor(e), {Windows} Fenster",
                request.Mode, snapshot.Image.Width, snapshot.Image.Height, snapshot.VirtualLeft, snapshot.VirtualTop, snapshot.Monitors.Count, snapshot.Windows.Count);

            if (request.Mode == CaptureMode.Text)
            {
                textImage = await CaptureTextAsync(snapshot, token);
            }
            else if (request.Mode == CaptureMode.Scrolling)
            {
                (result, notice) = await CaptureScrollingAsync(snapshot, currentMonitor, token);
            }
            else
            {
                result = await CaptureAsync(request, snapshot, currentMonitor, token);
            }
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("Aufnahme abgebrochen");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Aufnahme fehlgeschlagen");
            _dialogs.ShowError(Strings.Error_Title, string.Format(CultureInfo.CurrentUICulture, Strings.Error_CaptureFailed, ex.Message));
        }
        finally
        {
            // IsCapturing muss in jedem Fall zurückgehen, sonst startet bis zum Neustart keine Aufnahme mehr.
            try
            {
                hidden?.Dispose();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Fenster konnten nach der Aufnahme nicht eingeblendet werden");
            }
            finally
            {
                _cancellation = null;
                IsCapturing = false;
            }
        }

        if (textImage is not null)
        {
            // Erst nach dem Einblenden der Fenster: das Ergebnisfenster soll sichtbar bleiben. Die Kette der Nachaufnahme-Aktionen entfällt.
            ShowText(textImage);
        }
        else if (result is not null)
        {
            if (notice is not null)
            {
                _dialogs.ShowInfo(Strings.Mode_Scrolling, notice);
            }

            await RunActionsAsync(result);
        }
    }

    /// <summary>
    /// Scroll-Aufnahme: Fenster oder Bereich wählen (Fenstermodus der Auswahl), danach nimmt die Sitzung scrollend auf. Das Ergebnis
    /// läuft wie jede Aufnahme durch die Nachaufnahme-Aktionen. Der Einfrier-Snapshot dient nur der Auswahl.
    /// </summary>
    private async Task<(CaptureResultContext? Result, string? Notice)> CaptureScrollingAsync(
        ScreenSnapshot snapshot, MonitorInfo monitor, CancellationToken token)
    {
        if (_scroll is null)
        {
            return (null, null);
        }

        var selection = await _selection.SelectAsync(snapshot, CaptureMode.Window, Strings.Overlay_HintScroll, token);
        if (selection is null)
        {
            return (null, null);
        }

        var outcome = await _scroll.RunAsync(selection, token);
        if (outcome is null)
        {
            return (null, null);
        }

        var document = new ImageDocument(outcome.Image, monitor.DpiX, monitor.DpiY)
        {
            IsDirty = true,
            Metadata = new DocumentMetadata(CaptureMode.Scrolling.ToString(), selection.Window?.Title),
        };
        return (new CaptureResultContext(document, CaptureMode.Scrolling, selection.Window?.Title, DateTimeOffset.Now), outcome.Notice);
    }

    /// <summary>Bereich wählen (immer als Rechteck) und zuschneiden; <c>null</c> bei Abbruch.</summary>
    private async Task<PixelBuffer?> CaptureTextAsync(ScreenSnapshot snapshot, CancellationToken token)
    {
        var selection = await _selection.SelectAsync(snapshot, CaptureMode.Rectangle, Strings.Overlay_HintText, token);
        if (selection is null)
        {
            return null;
        }

        var image = snapshot.Crop(selection.Bounds);
        return image is { Width: > 0, Height: > 0 } ? image : null;
    }

    private void ShowText(PixelBuffer image)
    {
        if (_ocr is null)
        {
            return;
        }

        try
        {
            _ocr.Show(image);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ergebnisfenster der Texterkennung konnte nicht geöffnet werden");
            _dialogs.ShowError(Strings.Error_Title, string.Format(CultureInfo.CurrentUICulture, Strings.Error_CaptureFailed, ex.Message));
        }
    }

    private async Task<CaptureResultContext?> CaptureAsync(
        CaptureRequest request, ScreenSnapshot snapshot, MonitorInfo currentMonitor, CancellationToken token)
    {
        PixelBuffer? image;
        string? windowTitle = null;
        LastCaptureRegion? toRemember = null;
        PixelRect source; // Ursprung des Bildes auf dem virtuellen Desktop (für den Mauszeiger)
        IReadOnlyList<PointD>? sourcePolygon = null;

        if (request.Mode == CaptureMode.FullScreen)
        {
            var bounds = request.Scope == FullScreenScope.AllMonitors ? snapshot.VirtualBounds : currentMonitor.Bounds;
            source = bounds;
            image = request.Scope == FullScreenScope.AllMonitors ? snapshot.Image : snapshot.Crop(currentMonitor.Bounds);
            toRemember = new LastCaptureRegion(bounds);
        }
        else if (request.Mode == CaptureMode.LastRegion)
        {
            var remembered = _lastRegion?.Get();
            string? hint = null;
            if (remembered is null)
            {
                hint = Strings.Overlay_HintNoLastRegion;
            }
            else if (!LastRegionCheck.IsFullyVisible(remembered.Bounds, snapshot.Monitors.Select(m => m.Bounds)))
            {
                _logger.LogInformation("Gemerkter Bereich {Bounds} liegt nicht mehr vollständig auf den Monitoren", remembered.Bounds);
                hint = Strings.Overlay_HintLastRegionGone;
            }

            if (hint is null && remembered is not null)
            {
                // Feste Bildschirmposition: immer ein Ausschnitt des Snapshots, damit die Bilder einer Serie deckungsgleich sind.
                image = BuildImage(snapshot, new SelectionResult(remembered.Bounds, null, remembered.Polygon));
                source = remembered.Bounds;
                sourcePolygon = remembered.Polygon;
                currentMonitor = MonitorAt(snapshot, remembered.Bounds) ?? currentMonitor;
            }
            else
            {
                var selection = await _selection.SelectAsync(snapshot, CaptureMode.Rectangle, hint, token);
                if (selection is null)
                {
                    return null;
                }

                image = BuildImage(snapshot, selection);
                source = selection.Bounds;
                sourcePolygon = selection.Polygon;
                currentMonitor = MonitorAt(snapshot, selection.Bounds) ?? currentMonitor;
                toRemember = new LastCaptureRegion(selection.Bounds, selection.Polygon);
            }
        }
        else
        {
            // Feste Maße: Rechteckauswahl mit der zuletzt genutzten Größe (ohne Wert 1280 × 720). Die normale Rechteckaufnahme beginnt immer frei.
            var selection = request.Mode == CaptureMode.FixedSize
                ? await _selection.SelectAsync(
                    snapshot,
                    CaptureMode.Rectangle,
                    new SelectionOptions(FixedSize: _settings.Current.LastFixedSize ?? DefaultFixedSize, ShowSizeBar: true),
                    token)
                : await _selection.SelectAsync(snapshot, request.Mode, token);
            if (selection is null)
            {
                return null;
            }

            RememberFixedSize(selection.FixedSize);
            windowTitle = selection.Window?.Title;
            image = BuildImage(snapshot, selection);
            source = selection.Bounds;
            sourcePolygon = selection.Polygon;
            toRemember = new LastCaptureRegion(selection.Bounds, selection.Polygon);
        }

        if (image is not { Width: > 0, Height: > 0 })
        {
            return null;
        }

        if (toRemember is not null)
        {
            _lastRegion?.Set(toRemember);
        }

        var document = new ImageDocument(image, currentMonitor.DpiX, currentMonitor.DpiY)
        {
            IsDirty = true,
            Metadata = new DocumentMetadata(request.Mode.ToString(), windowTitle),
        };
        AddCursor(document, snapshot.Cursor, new PixelRect(source.X, source.Y, image.Width, image.Height), sourcePolygon);
        return new CaptureResultContext(document, request.Mode, windowTitle, DateTimeOffset.Now);
    }

    /// <summary>
    /// Fügt den Mauszeiger als Bildobjekt ein (Ausgangszustand des Dokuments, daher ohne Undo-Eintrag). Das Basisbild bleibt
    /// frei vom Zeiger; liegt die Spitze außerhalb des Bildes, entfällt er.
    /// </summary>
    private void AddCursor(ImageDocument document, CapturedCursor? cursor, PixelRect area, IReadOnlyList<PointD>? polygon)
    {
        if (cursor is null || CursorPlacement.Place(cursor, area, polygon) is not { } placed)
        {
            return;
        }

        try
        {
            document.Annotations.Add(new ImageAnnotation
            {
                Source = new ImageAsset(ImageAssetFormat.Png, placed.Image.EncodePng()),
                Rect = placed.Rect,
                OriginalSize = new SizeD(placed.Image.Width, placed.Image.Height),
                Name = Strings.Cursor_ObjectName,
            });
            document.UpdateCanvasBounds();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or NotSupportedException or ArgumentException)
        {
            _logger.LogWarning(ex, "Der Mauszeiger konnte nicht als Objekt eingefügt werden");
        }
    }

    /// <summary>Merkt die zuletzt aufgenommene feste Größe (auch wenn sie in der Leiste der normalen Rechteckaufnahme gewählt wurde).</summary>
    private void RememberFixedSize(SizeI? size)
    {
        if (size is not { IsValid: true } value || _settings.Current.LastFixedSize == value)
        {
            return;
        }

        _settings.Current = _settings.Current with { LastFixedSize = value };
        _ = _settings.SaveAsync();
    }

    /// <summary>Monitor unter der Mitte des Bereichs (bestimmt die DPI des Dokuments).</summary>
    private static MonitorInfo? MonitorAt(ScreenSnapshot snapshot, PixelRect bounds) =>
        snapshot.Monitors.FirstOrDefault(m => m.Bounds.Contains(bounds.X + (bounds.Width / 2), bounds.Y + (bounds.Height / 2)));

    private PixelBuffer BuildImage(ScreenSnapshot snapshot, SelectionResult selection)
    {
        if (selection.Polygon is { } polygon)
        {
            var local = polygon.Select(p => new PointD(p.X - snapshot.VirtualLeft, p.Y - snapshot.VirtualTop)).ToList();
            return PolygonMask.Apply(snapshot.Image, local, _settings.Current.FreeformAntiAlias);
        }

        if (selection.Window is { } window)
        {
            return BuildWindowImage(snapshot, selection, window);
        }

        return snapshot.Crop(selection.Bounds);
    }

    private PixelBuffer BuildWindowImage(ScreenSnapshot snapshot, SelectionResult selection, WindowInfo window)
    {
        var settings = _settings.Current;
        PixelBuffer? image = null;
        if (settings.WindowSource == WindowSourceSetting.WindowContent)
        {
            image = _windowContent.TryCapture(window);
            if (image is null)
            {
                _logger.LogInformation("PrintWindow lieferte kein Bild für {Window}; Snapshot wird verwendet", window.Title);
            }
        }

        image ??= snapshot.Crop(selection.Bounds);

        if (settings.RoundedCornersTransparent && !window.IsMaximized && Environment.OSVersion.Version.Build >= Windows11Build)
        {
            var monitor = snapshot.Monitors.FirstOrDefault(m => m.Bounds.Contains(window.Bounds.X + (window.Bounds.Width / 2), window.Bounds.Y + (window.Bounds.Height / 2)));
            var scale = monitor?.Scale ?? 1.0;
            CornerMask.Apply(image, (int)Math.Round(RoundedCornerRadius * scale));
        }

        return image;
    }

    private async Task RunActionsAsync(CaptureResultContext result)
    {
        foreach (var action in _actions)
        {
            try
            {
                await action.ExecuteAsync(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Nachaufnahme-Aktion {Action} fehlgeschlagen", action.GetType().Name);
                _dialogs.ShowError(Strings.Error_Title, string.Format(CultureInfo.CurrentUICulture, Strings.Error_ActionFailed, ex.Message));
            }
        }
    }
}
