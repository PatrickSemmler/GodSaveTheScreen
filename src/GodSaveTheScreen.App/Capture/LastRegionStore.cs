using System.IO;
using System.Text.Json;
using GodSaveTheScreen.Core.Geometry;
using GodSaveTheScreen.Core.Settings;
using Microsoft.Extensions.Logging;

namespace GodSaveTheScreen.App.Capture;

/// <summary>Zuletzt aufgenommener Bereich in virtuellen Desktop-Pixeln; <see cref="Polygon"/> nur bei Freiform.</summary>
public sealed record LastCaptureRegion(PixelRect Bounds, IReadOnlyList<PointD>? Polygon = null)
{
    public bool IsValid => !Bounds.IsEmpty && (Polygon is null || Polygon.Count >= 3);
}

/// <summary>Merkt sich den zuletzt aufgenommenen Bereich (nur Koordinaten, nie Bildinhalte), auch über einen Neustart.</summary>
public interface ILastRegionStore
{
    /// <summary>Der gemerkte Bereich oder <c>null</c> (nichts gemerkt oder Datei defekt).</summary>
    LastCaptureRegion? Get();

    /// <summary>Merkt den Bereich; das Schreiben der Datei läuft im Hintergrund.</summary>
    void Set(LastCaptureRegion region);
}

/// <summary>Datei <c>last-region.json</c> im Datenordner; Fehler werden nur protokolliert.</summary>
public sealed class LastRegionStore : ILastRegionStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = false };

    private readonly string _path;
    private readonly ILogger<LastRegionStore> _logger;
    private readonly object _gate = new();
    private readonly object _writeLock = new();
    private LastCaptureRegion? _current;
    private bool _loaded;
    private int _version;
    private Task _lastWrite = Task.CompletedTask;

    public LastRegionStore(IAppPaths paths, ILogger<LastRegionStore> logger)
    {
        ArgumentNullException.ThrowIfNull(paths);
        _path = paths.LastRegionPath;
        _logger = logger;
    }

    public LastCaptureRegion? Get()
    {
        lock (_gate)
        {
            if (!_loaded)
            {
                _current = Load();
                _loaded = true;
            }

            return _current;
        }
    }

    public void Set(LastCaptureRegion region)
    {
        ArgumentNullException.ThrowIfNull(region);
        if (!region.IsValid)
        {
            return;
        }

        int version;
        lock (_gate)
        {
            _current = region;
            _loaded = true;
            version = ++_version;
            _lastWrite = Task.Run(() => Write(region, version));
        }
    }

    /// <summary>Wartet auf das Schreiben (für Tests und das Beenden).</summary>
    public Task FlushAsync()
    {
        lock (_gate)
        {
            return _lastWrite;
        }
    }

    private LastCaptureRegion? Load()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return null;
            }

            var region = JsonSerializer.Deserialize<LastCaptureRegion>(File.ReadAllText(_path), Options);
            return region is { IsValid: true } ? region : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            _logger.LogWarning(ex, "Gemerkter Aufnahmebereich konnte nicht gelesen werden");
            return null;
        }
    }

    private void Write(LastCaptureRegion region, int version)
    {
        lock (_writeLock)
        {
            try
            {
                // Ein neuerer Bereich hat sich inzwischen angemeldet: dessen Schreibvorgang gilt.
                lock (_gate)
                {
                    if (version != _version)
                    {
                        return;
                    }
                }

                var directory = Path.GetDirectoryName(_path);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                var temp = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.WriteAllText(temp, JsonSerializer.Serialize(region, Options));
                    File.Move(temp, _path, overwrite: true);
                }
                finally
                {
                    if (File.Exists(temp))
                    {
                        File.Delete(temp);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(ex, "Aufnahmebereich konnte nicht gespeichert werden");
            }
        }
    }
}

/// <summary>Prüft, ob ein gemerkter Bereich noch vollständig auf einem Monitor liegt.</summary>
public static class LastRegionCheck
{
    /// <summary>
    /// <c>true</c>, wenn die Summe der Schnittflächen mit allen Monitoren der Fläche des Bereichs entspricht. Das Rechteck des virtuellen
    /// Desktops taugt nicht dafür: Bei versetzten Monitoren enthält es Zonen ohne Bildschirm.
    /// </summary>
    public static bool IsFullyVisible(PixelRect region, IEnumerable<PixelRect> monitors)
    {
        if (region.IsEmpty)
        {
            return false;
        }

        long covered = 0;
        foreach (var monitor in monitors)
        {
            var part = region.Intersect(monitor);
            covered += (long)part.Width * part.Height;
        }

        return covered >= (long)region.Width * region.Height;
    }
}
