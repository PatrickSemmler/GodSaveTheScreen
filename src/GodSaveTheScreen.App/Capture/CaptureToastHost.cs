using System.Globalization;
using GodSaveTheScreen.App.Resources;
using GodSaveTheScreen.Capture;
using GodSaveTheScreen.Core.Geometry;
using GodSaveTheScreen.Core.Services;
using Microsoft.Extensions.Logging;

namespace GodSaveTheScreen.App.Capture;

/// <summary>Zeigt aufgenommene Bilder als Hinweis oder Menü und sorgt dafür, dass dabei kein ungesichertes Bild verloren geht.</summary>
public interface ICaptureResultPresenter
{
    /// <summary>Zeigt das Ergebnis. Ein offenes Menü wird dabei zum Hinweis.</summary>
    Task PresentAsync(CaptureResultSession session, CaptureSurface surface);

    /// <summary>Macht ein offenes Menü zum Hinweis (bei Beginn einer neuen Aufnahme).</summary>
    void DemoteMenu();

    /// <summary>Speichert alle noch ungesicherten Bilder (beim Beenden der Anwendung, ohne Rückfrage; die Fortsetzung läuft nicht auf dem UI-Thread).</summary>
    Task SecureAllAsync();
}

/// <summary>Ein Hinweisfenster mit Vorschau und Schaltflächen.</summary>
public interface ICaptureToastView
{
    CaptureResultSession Session { get; }

    event Action<ICaptureToastView, ICaptureDestination>? DestinationInvoked;

    /// <summary>Der Benutzer hat „Schließen“ gewählt.</summary>
    event Action<ICaptureToastView>? CloseRequested;

    /// <summary>Die Anzeigedauer ist abgelaufen (ohne Zeiger darüber).</summary>
    event Action<ICaptureToastView>? Expired;

    void Show();

    void Close();

    /// <summary>Verschiebt das Fenster (physische Bildschirmpixel).</summary>
    void MoveTo(PixelRect rect);
}

/// <summary>Das Menü, das nach dem Ziel fragt.</summary>
public interface ICaptureMenuView
{
    CaptureResultSession Session { get; }

    event Action<ICaptureMenuView, ICaptureDestination>? DestinationInvoked;

    /// <summary>Verwerfen ausdrücklich gewählt (<c>Esc</c> oder Schaltfläche).</summary>
    event Action<ICaptureMenuView>? DiscardRequested;

    /// <summary>Das Menü hat den Fokus verloren oder nie bekommen.</summary>
    event Action<ICaptureMenuView>? Deactivated;

    void Show(MonitorInfo monitor);

    void Close();
}

public interface ICaptureResultViewFactory
{
    ICaptureToastView CreateToast(CaptureResultSession session, IReadOnlyList<ICaptureDestination> destinations);

    ICaptureMenuView CreateMenu(CaptureResultSession session, IReadOnlyList<ICaptureDestination> destinations);
}

/// <summary>Lage der Hinweise: unten rechts im Arbeitsbereich, neue Hinweise unten, ältere darüber.</summary>
public static class CaptureToastLayout
{
    public const double Width = 340;
    public const double Height = 140;
    public const double Margin = 16;
    public const double Gap = 8;

    /// <summary>Rechteck in physischen Pixeln; <paramref name="indexFromBottom"/> 0 = unterster Hinweis.</summary>
    public static PixelRect Place(PixelRect workArea, double scale, int indexFromBottom)
    {
        var width = (int)Math.Round(Width * scale);
        var height = (int)Math.Round(Height * scale);
        var margin = (int)Math.Round(Margin * scale);
        var gap = (int)Math.Round(Gap * scale);
        var x = workArea.Right - margin - width;
        var y = workArea.Bottom - margin - height - (indexFromBottom * (height + gap));
        return new PixelRect(Math.Max(workArea.X, x), Math.Max(workArea.Y, y), width, height);
    }
}

/// <summary>
/// Hält die offenen Hinweise (höchstens <see cref="MaxToasts"/>, neueste unten) und das eine Menü. Ein ungesichertes Bild
/// verschwindet nie von allein: Es wird erst gespeichert, wenn es verdrängt wird oder die Anwendung endet.
/// </summary>
public sealed class CaptureToastHost : ICaptureResultPresenter
{
    public const int MaxToasts = 4;

    private readonly ICaptureResultViewFactory _views;
    private readonly IReadOnlyList<ICaptureDestination> _destinations;
    private readonly ICaptureSessionSaver _saver;
    private readonly IMonitorService _monitors;
    private readonly IDialogService _dialogs;
    private readonly ILogger<CaptureToastHost> _logger;
    private readonly List<ICaptureToastView> _toasts = [];
    private ICaptureMenuView? _menu;
    private ICaptureMenuView? _busyMenu;

    public CaptureToastHost(
        ICaptureResultViewFactory views,
        IEnumerable<ICaptureDestination> destinations,
        ICaptureSessionSaver saver,
        IMonitorService monitors,
        IDialogService dialogs,
        ILogger<CaptureToastHost> logger)
    {
        _views = views;
        _destinations = destinations.ToList();
        _saver = saver;
        _monitors = monitors;
        _dialogs = dialogs;
        _logger = logger;
    }

    /// <summary>Die offenen Hinweise, ältester zuerst.</summary>
    public IReadOnlyList<ICaptureToastView> Toasts => _toasts;

    public ICaptureMenuView? Menu => _menu;

    public async Task PresentAsync(CaptureResultSession session, CaptureSurface surface)
    {
        ArgumentNullException.ThrowIfNull(session);
        DemoteMenu();

        if (surface == CaptureSurface.Menu)
        {
            ShowMenu(session);
            return;
        }

        await AddToastAsync(session);
    }

    public void DemoteMenu()
    {
        if (_menu is not { } menu)
        {
            return;
        }

        _menu = null;
        var session = menu.Session;
        menu.Close();
        _ = AddToastSafeAsync(session);
    }

    public async Task SecureAllAsync()
    {
        var sessions = _toasts.Select(t => t.Session).ToList();
        if (_menu is { } menu)
        {
            sessions.Add(menu.Session);
        }

        // Ohne Rückkehr auf den UI-Thread: Der Aufrufer (App.OnExit) wartet blockierend; die Fenster verschwinden mit der Anwendung.
        foreach (var session in sessions)
        {
            await SecureAsync(session).ConfigureAwait(false);
        }
    }

    private void ShowMenu(CaptureResultSession session)
    {
        var menu = _views.CreateMenu(session, _destinations);
        menu.DestinationInvoked += OnMenuDestination;
        menu.DiscardRequested += OnMenuDiscard;
        menu.Deactivated += OnMenuDeactivated;
        _menu = menu;
        menu.Show(_monitors.GetMonitorAtCursor());
    }

    private void OnMenuDeactivated(ICaptureMenuView menu)
    {
        // Ein Klick daneben verwirft nichts: das Menü wird zum Hinweis.
        if (ReferenceEquals(_menu, menu) && !ReferenceEquals(_busyMenu, menu))
        {
            DemoteMenu();
        }
    }

    private void OnMenuDiscard(ICaptureMenuView menu)
    {
        if (!ReferenceEquals(_menu, menu) || _busyMenu is not null)
        {
            return;
        }

        // Die Rückfrage gehört dem Menü und nimmt ihm den Fokus: ohne die Sperre würde es zum Hinweis und schlösse sie mit.
        bool discard;
        _busyMenu = menu;
        try
        {
            discard = ConfirmDiscard(menu.Session);
        }
        finally
        {
            _busyMenu = null;
        }

        if (!discard || !ReferenceEquals(_menu, menu))
        {
            return;
        }

        _menu = null;
        menu.Close();
    }

    private async void OnMenuDestination(ICaptureMenuView menu, ICaptureDestination destination)
    {
        if (!ReferenceEquals(_menu, menu) || _busyMenu is not null)
        {
            return;
        }

        // Während das Ziel läuft (Editor öffnet, Dialog „Speichern unter“), darf der Fokuswechsel das Menü nicht zum Hinweis machen.
        _busyMenu = menu;
        bool done;
        try
        {
            done = await RunAsync(menu.Session, destination);
        }
        finally
        {
            _busyMenu = null;
        }

        if (done && ReferenceEquals(_menu, menu))
        {
            _menu = null;
            menu.Close();
        }
    }

    private async Task AddToastAsync(CaptureResultSession session)
    {
        while (_toasts.Count >= MaxToasts)
        {
            // Der älteste Hinweis weicht; ungesichert wird er vorher gespeichert (lieber eine Datei zu viel als ein verlorenes Bild).
            var oldest = _toasts[0];
            await SecureAsync(oldest.Session);
            if (!oldest.Session.IsSecured)
            {
                // Speichern ist fehlgeschlagen: der Hinweis bleibt, auch über dem Limit.
                _logger.LogWarning("Ältester Hinweis konnte nicht gesichert werden und bleibt offen");
                break;
            }

            if (_toasts.Remove(oldest))
            {
                oldest.Close();
            }
        }

        var toast = _views.CreateToast(session, _destinations);
        toast.DestinationInvoked += OnToastDestination;
        toast.CloseRequested += OnToastCloseRequested;
        toast.Expired += OnToastExpired;
        _toasts.Add(toast);
        Layout();
        toast.Show();
    }

    private async Task AddToastSafeAsync(CaptureResultSession session)
    {
        try
        {
            await AddToastAsync(session);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Hinweis konnte nicht angezeigt werden");
        }
    }

    private async void OnToastDestination(ICaptureToastView toast, ICaptureDestination destination)
    {
        if (await RunAsync(toast.Session, destination) && destination.ClosesToast)
        {
            RemoveToast(toast);
        }
    }

    private void OnToastCloseRequested(ICaptureToastView toast)
    {
        if (ConfirmDiscard(toast.Session))
        {
            RemoveToast(toast);
        }
    }

    private void OnToastExpired(ICaptureToastView toast)
    {
        // Nur ein gesichertes Bild darf von allein verschwinden.
        if (toast.Session.IsSecured)
        {
            RemoveToast(toast);
        }
    }

    private void RemoveToast(ICaptureToastView toast)
    {
        if (_toasts.Remove(toast))
        {
            toast.Close();
            Layout();
        }
    }

    private void Layout()
    {
        if (_toasts.Count == 0)
        {
            return;
        }

        var monitor = _monitors.GetMonitorAtCursor();
        for (var i = 0; i < _toasts.Count; i++)
        {
            _toasts[i].MoveTo(CaptureToastLayout.Place(monitor.WorkArea, monitor.Scale, _toasts.Count - 1 - i));
        }
    }

    /// <summary>Führt ein Ziel aus; Fehler zeigen die Meldung, das Bild bleibt erhalten.</summary>
    private async Task<bool> RunAsync(CaptureResultSession session, ICaptureDestination destination)
    {
        try
        {
            return await destination.ExecuteAsync(session);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ziel {Destination} fehlgeschlagen", destination.Id);
            _dialogs.ShowError(Strings.Error_Title, string.Format(CultureInfo.CurrentUICulture, Strings.Error_ActionFailed, ex.Message));
            return false;
        }
    }

    private async Task SecureAsync(CaptureResultSession session)
    {
        if (session.IsSecured)
        {
            return;
        }

        try
        {
            await _saver.SaveAsync(session).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ungesichertes Bild konnte nicht gespeichert werden");
        }
    }

    private bool ConfirmDiscard(CaptureResultSession session) =>
        session.IsSecured || _dialogs.Confirm(Strings.Capture_DiscardTitle, Strings.Capture_DiscardMessage);
}
