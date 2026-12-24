using System.Diagnostics;
using System.Reflection;
using System.Windows.Threading;
using GodSaveTheScreen.App.Capture;
using GodSaveTheScreen.App.Resources;
using GodSaveTheScreen.Core.Services;
using GodSaveTheScreen.Core.Settings;
using GodSaveTheScreen.Core.Updates;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace GodSaveTheScreen.App.Services;

/// <summary>Angaben der Anwendung aus der Assembly (Version, Repository).</summary>
public static class AppInfo
{
    /// <summary>Die eigene Version (vierstellig, aus <c>&lt;Version&gt;</c> in <c>Directory.Build.props</c>); nicht die <c>InformationalVersion</c> mit Hash.</summary>
    public static AppVersionNumber Version { get; } =
        AppVersionNumber.FromVersion(typeof(AppInfo).Assembly.GetName().Version ?? new Version(0, 0, 0, 0));

    /// <summary><c>RepositoryUrl</c> aus <c>Directory.Build.props</c> (über <c>AssemblyMetadata</c>); leer, wenn nicht gesetzt.</summary>
    public static string RepositoryUrl { get; } =
        typeof(AppInfo).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "RepositoryUrl")?.Value ?? string.Empty;
}

/// <summary>Eine neuere Version: Nummer und die (geprüfte) Seite zum Herunterladen.</summary>
public sealed record UpdateInfo(string Version, string Url);

public enum UpdateCheckOutcome
{
    /// <summary>Gesperrt oder nicht konfiguriert: es gab keine Verbindung.</summary>
    Locked,

    /// <summary>Keine Zustimmung: es gab keine Verbindung.</summary>
    NotAllowed,

    /// <summary>Geprüft, die eigene Version ist aktuell (oder neuer).</summary>
    UpToDate,

    /// <summary>Geprüft, es gibt eine neuere Version.</summary>
    Available,

    /// <summary>Die Abfrage ist fehlgeschlagen (kein Netz, Grenzwert …); der Benutzer bekommt keine Meldung.</summary>
    Failed,
}

/// <summary>Update-Hinweis für Oberfläche und Tray. Die Anwendung lädt und installiert nie selbst.</summary>
public interface IUpdateCheckService
{
    /// <summary>Ein Administrator hat die Prüfung gesperrt (Richtlinie oder Installer): keine Verbindung, keine Frage.</summary>
    bool IsLocked { get; }

    /// <summary>Die Prüfung ist technisch möglich (gültige GitHub-Adresse).</summary>
    bool IsSupported { get; }

    bool IsChecking { get; }

    UpdateCheckSetting Setting { get; }

    /// <summary>Die neuere Version, auf die hingewiesen wird (nicht übersprungen); <c>null</c> = keine.</summary>
    UpdateInfo? Available { get; }

    /// <summary>Zustand, Einstellung oder Sperre haben sich geändert.</summary>
    event EventHandler? Changed;

    /// <summary>Prüft sofort („Jetzt prüfen“). Fehlt die Zustimmung, wird erst gefragt; ohne Zustimmung geht keine Anfrage hinaus.</summary>
    Task<UpdateCheckOutcome> CheckNowAsync(CancellationToken cancellationToken = default);

    /// <summary>Schalter „Automatisch nach Updates suchen“; bei Sperre ohne Wirkung.</summary>
    void SetEnabled(bool enabled);

    /// <summary>Unterdrückt den Hinweis für genau die angezeigte Version.</summary>
    void SkipAvailable();

    /// <summary>Öffnet die Release-Seite im Browser (nur eine geprüfte <c>https</c>-Adresse des eigenen Repositorys).</summary>
    void OpenReleasePage();
}

/// <summary>
/// Prüft höchstens einmal täglich die GitHub-Releases (etwa 30 s nach dem Start, danach stündlich auf „länger als 24 h her“) und weist
/// einmal je Version per Tray auf eine neuere hin. Ohne Zustimmung des Benutzers oder bei Sperre geht keine Anfrage hinaus; die Frage
/// nach der Zustimmung kommt genau einmal (Schließen zählt als Nein). Nicht während einer Aufnahme und nicht bei gesperrter Sitzung.
/// </summary>
public sealed class UpdateCheckService : IUpdateCheckService, IHostedService, IDisposable
{
    public static readonly TimeSpan FirstDelay = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan TickInterval = TimeSpan.FromHours(1);

    private readonly ISettingsService _settings;
    private readonly IUpdateCheckLock _lock;
    private readonly IGitHubReleaseClient _client;
    private readonly IDialogService _dialogs;
    private readonly INotificationService _notifications;
    private readonly ILogger<UpdateCheckService> _logger;
    private readonly ICaptureLauncher? _capture;
    private readonly ISessionState? _session;
    private readonly TimeProvider _time;
    private readonly AppVersionNumber _own;
    private readonly Action<string> _openUrl;
    private DispatcherTimer? _timer;
    private bool _checking;
    private bool _asking;

    public UpdateCheckService(
        ISettingsService settings,
        IUpdateCheckLock updateLock,
        IGitHubReleaseClient client,
        IDialogService dialogs,
        INotificationService notifications,
        ILogger<UpdateCheckService> logger,
        ICaptureLauncher? capture = null,
        ISessionState? session = null,
        TimeProvider? time = null,
        AppVersionNumber? ownVersion = null,
        Action<string>? openUrl = null)
    {
        _settings = settings;
        _lock = updateLock;
        _client = client;
        _dialogs = dialogs;
        _notifications = notifications;
        _logger = logger;
        _capture = capture;
        _session = session;
        _time = time ?? TimeProvider.System;
        _own = ownVersion ?? AppInfo.Version;
        _openUrl = openUrl ?? OpenInBrowser;
    }

    public event EventHandler? Changed;

    public bool IsLocked => _lock.IsLocked;

    public bool IsSupported => _client.IsConfigured;

    public bool IsChecking => _checking;

    public UpdateCheckSetting Setting => _settings.Current.UpdateCheck;

    public UpdateInfo? Available
    {
        get
        {
            var settings = _settings.Current;
            if (!UpdatePolicy.IsAvailable(settings.LatestKnownVersion, _own, settings.SkippedUpdateVersion)
                || AppVersionNumber.TryParse(settings.LatestKnownVersion) is not { } version)
            {
                return null;
            }

            return new UpdateInfo(version.ToString(), UpdateLinks.SafeReleaseUrl(settings.LatestReleaseUrl, _client.RepositoryUrl));
        }
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        // Ohne Verbindung: eine beim letzten Mal bekannte Version wird weiter angezeigt (Available liest nur die Einstellungen).
        var dispatcher = System.Windows.Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;
        dispatcher.Invoke(() =>
        {
            _timer = new DispatcherTimer(DispatcherPriority.Background, dispatcher) { Interval = FirstDelay };
            _timer.Tick += async (_, _) =>
            {
                _timer.Interval = TickInterval;
                await TickAsync();
            };
            _timer.Start();
        });
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _timer?.Stop();
        return Task.CompletedTask;
    }

    public void Dispose() => _timer?.Stop();

    /// <summary>
    /// Ein Durchlauf des Zeitgebers: fragt gegebenenfalls einmal nach der Zustimmung und prüft, wenn es fällig ist. Gesperrt, nicht
    /// konfiguriert, während einer Aufnahme oder bei gesperrter Sitzung geschieht nichts.
    /// </summary>
    public async Task TickAsync(CancellationToken cancellationToken = default)
    {
        // Die offene Frage verarbeitet weiter Nachrichten: der Zeitgeber darf währenddessen keine zweite stellen.
        if (_asking || IsLocked || !_client.IsConfigured || _capture is { IsCapturing: true } || _session is { IsLocked: true })
        {
            return;
        }

        if (UpdatePolicy.ShouldAsk(Setting, locked: false))
        {
            AskConsent();
        }

        var settings = _settings.Current;
        if (UpdatePolicy.ShouldCheck(_time.GetUtcNow(), settings.LastUpdateCheckUtc, settings.UpdateCheck, locked: false))
        {
            await CheckCoreAsync(cancellationToken).ConfigureAwait(true);
        }
    }

    public async Task<UpdateCheckOutcome> CheckNowAsync(CancellationToken cancellationToken = default)
    {
        if (IsLocked || !_client.IsConfigured)
        {
            return UpdateCheckOutcome.Locked;
        }

        if (Setting != UpdateCheckSetting.Enabled && !AskConsent())
        {
            return UpdateCheckOutcome.NotAllowed;
        }

        return await CheckCoreAsync(cancellationToken).ConfigureAwait(true);
    }

    public void SetEnabled(bool enabled)
    {
        if (IsLocked)
        {
            return;
        }

        Update(s => s with { UpdateCheck = enabled ? UpdateCheckSetting.Enabled : UpdateCheckSetting.Disabled });
    }

    public void SkipAvailable()
    {
        if (Available is { } update)
        {
            Update(s => s with { SkippedUpdateVersion = update.Version });
        }
    }

    public void OpenReleasePage()
    {
        if (Available is { } update)
        {
            _openUrl(update.Url);
        }
    }

    /// <summary>Fragt einmal nach der Zustimmung (IP-Adresse an GitHub, keine weiteren Daten); Schließen zählt als Nein.</summary>
    private bool AskConsent()
    {
        if (_asking)
        {
            return false;
        }

        bool yes;
        _asking = true;
        try
        {
            yes = _dialogs.Confirm(Strings.Update_AskTitle, Strings.Update_AskMessage);
        }
        finally
        {
            _asking = false;
        }

        Update(s => s with { UpdateCheck = yes ? UpdateCheckSetting.Enabled : UpdateCheckSetting.Disabled });
        return yes;
    }

    private async Task<UpdateCheckOutcome> CheckCoreAsync(CancellationToken cancellationToken)
    {
        if (_checking)
        {
            return UpdateCheckOutcome.Failed;
        }

        _checking = true;
        Changed?.Invoke(this, EventArgs.Empty);
        try
        {
            var result = await _client.GetLatestAsync(_settings.Current.UpdateEtag, cancellationToken).ConfigureAwait(true);
            switch (result.Status)
            {
                case ReleaseFetchStatus.Success when result.Release is { } release && AppVersionNumber.TryParse(release.Tag) is { } version:
                    Update(s => s with
                    {
                        LastUpdateCheckUtc = _time.GetUtcNow(),
                        UpdateEtag = result.ETag,
                        LatestKnownVersion = version.ToString(),
                        LatestReleaseUrl = UpdateLinks.SafeReleaseUrl(release.Url, _client.RepositoryUrl),
                    });
                    break;
                case ReleaseFetchStatus.NotModified:
                    Update(s => s with { LastUpdateCheckUtc = _time.GetUtcNow() });
                    break;
                default:
                    // Kein Netz ist kein Fehler für den Benutzer: nur ein Log-Eintrag, der nächste Versuch kommt regulär.
                    _logger.LogInformation("Update-Prüfung ohne Ergebnis: {Reason}", result.Error ?? "ungültiger Tag");
                    return UpdateCheckOutcome.Failed;
            }

            NotifyIfNew();
            return Available is null ? UpdateCheckOutcome.UpToDate : UpdateCheckOutcome.Available;
        }
        catch (OperationCanceledException)
        {
            return UpdateCheckOutcome.Failed;
        }
        finally
        {
            _checking = false;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Tray-Meldung genau einmal je Version.</summary>
    private void NotifyIfNew()
    {
        var settings = _settings.Current;
        if (!UpdatePolicy.ShouldNotify(settings.LatestKnownVersion, _own, settings.SkippedUpdateVersion, settings.NotifiedUpdateVersion)
            || Available is not { } update)
        {
            return;
        }

        Update(s => s with { NotifiedUpdateVersion = update.Version });
        _notifications.ShowUpdateAvailable(update.Version, update.Url);
    }

    private void Update(Func<AppSettings, AppSettings> change)
    {
        var current = _settings.Current;
        var next = change(current);
        if (next == current)
        {
            return;
        }

        _settings.Current = next;
        _ = _settings.SaveAsync();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static void OpenInBrowser(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Debug.WriteLine(ex);
        }
    }
}

/// <summary>Prüfung der Adressen aus der Antwort von GitHub: eine manipulierte Antwort darf keine beliebige Adresse öffnen lassen.</summary>
public static class UpdateLinks
{
    /// <summary>Die feste Seite des neuesten Releases im Repository.</summary>
    public static string FallbackUrl(string repositoryUrl) => repositoryUrl.TrimEnd('/') + "/releases/latest";

    /// <summary>
    /// <paramref name="url"/>, wenn sie eine <c>https</c>-Adresse unter <c>{Repository}/releases/</c> ist (nach Normalisierung, also ohne
    /// Tricks mit <c>..</c> oder Benutzerangaben), sonst die feste <see cref="FallbackUrl"/>.
    /// </summary>
    public static string SafeReleaseUrl(string? url, string repositoryUrl)
    {
        if (string.IsNullOrWhiteSpace(repositoryUrl))
        {
            return string.Empty;
        }

        var prefix = repositoryUrl.TrimEnd('/') + "/releases/";
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps
            && string.IsNullOrEmpty(uri.UserInfo)
            && uri.IsDefaultPort
            && uri.AbsoluteUri.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            && uri.AbsoluteUri.Length > prefix.Length)
        {
            return uri.AbsoluteUri;
        }

        return FallbackUrl(repositoryUrl);
    }
}
