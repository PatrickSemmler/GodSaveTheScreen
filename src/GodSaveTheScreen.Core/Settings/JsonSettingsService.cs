using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace GodSaveTheScreen.Core.Settings;

public sealed class JsonSettingsService : ISettingsService, IDisposable
{
    private readonly IAppPaths _paths;
    private readonly ILogger<JsonSettingsService> _logger;
    private readonly SemaphoreSlim _saveLock = new(1, 1);
    private AppSettings _current;

    // Die vorhandene Datei war nicht lesbar und konnte (noch) nicht beiseitegelegt werden: sie darf nicht überschrieben werden.
    private bool _unreadableOriginal;

    public JsonSettingsService(IAppPaths paths, ILogger<JsonSettingsService> logger)
    {
        _paths = paths;
        _logger = logger;
        _current = Load();
    }

    public event EventHandler? Changed;

    public AppSettings Current
    {
        get => _current;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _current = value;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public void Dispose() => _saveLock.Dispose();

    public async Task SaveAsync(CancellationToken cancellationToken = default)
    {
        await _saveLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Directory.CreateDirectory(_paths.DataDirectory);
            var target = _paths.SettingsFilePath;
            if (_unreadableOriginal && !TryQuarantine(target))
            {
                _logger.LogError("Einstellungen nicht gespeichert: die vorhandene, nicht lesbare Datei {Path} bleibt unverändert", target);
                return;
            }

            _unreadableOriginal = false;
            var temp = target + ".tmp";
            await using (var stream = File.Create(temp))
            {
                await JsonSerializer.SerializeAsync(stream, _current, SettingsJsonContext.Default.AppSettings, cancellationToken)
                    .ConfigureAwait(false);
            }

            if (File.Exists(target))
            {
                File.Replace(temp, target, null);
            }
            else
            {
                File.Move(temp, target);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Die meisten Aufrufer starten das Speichern ohne zu warten: der Fehler darf nicht als unbeobachtete Task-Ausnahme enden.
            _logger.LogError(ex, "Einstellungen konnten nicht gespeichert werden");
        }
        finally
        {
            _saveLock.Release();
        }
    }

    private AppSettings Load()
    {
        var path = _paths.SettingsFilePath;
        if (!File.Exists(path))
        {
            return new AppSettings();
        }

        try
        {
            using var stream = File.OpenRead(path);
            return (JsonSerializer.Deserialize(stream, SettingsJsonContext.Default.AppSettings) ?? new AppSettings()).Normalized();
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "Einstellungsdatei {Path} ist ungültig, Standardwerte werden verwendet", path);
            _unreadableOriginal = !TryQuarantine(path);
            return new AppSettings();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Vorübergehender Zugriffsfehler: die Datei ist vielleicht in Ordnung und darf beim Speichern nicht still verloren gehen.
            _logger.LogWarning(ex, "Einstellungsdatei {Path} nicht lesbar, Standardwerte werden verwendet", path);
            _unreadableOriginal = true;
            return new AppSettings();
        }
    }

    /// <summary>Legt die Datei unter einem eindeutigen, datierten <c>.bad</c>-Namen beiseite; <c>false</c>, wenn das nicht gelang.</summary>
    private bool TryQuarantine(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return true;
            }

            var backup = $"{path}.{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..6]}.bad";
            File.Move(path, backup);
            _logger.LogWarning("Nicht lesbare Einstellungsdatei als {Backup} gesichert", backup);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "Nicht lesbare Einstellungsdatei {Path} konnte nicht gesichert werden", path);
            return false;
        }
    }
}
