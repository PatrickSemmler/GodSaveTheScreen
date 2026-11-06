namespace GodSaveTheScreen.Core.Updates;

/// <summary>Ob die App nach neuen Versionen suchen darf.</summary>
public enum UpdateCheckSetting
{
    /// <summary>Noch nicht gefragt (Standard): ohne Zustimmung findet keine Verbindung statt.</summary>
    NotAsked,

    /// <summary>Der Benutzer hat zugestimmt.</summary>
    Enabled,

    /// <summary>Der Benutzer hat abgelehnt (oder die Frage geschlossen).</summary>
    Disabled,
}

/// <summary>Sperre der Prüfung durch einen Administrator (Richtlinie oder Installer). Die Registry liest nur die App.</summary>
public interface IUpdateCheckLock
{
    /// <summary>Die Prüfung ist gesperrt: keine Verbindung, keine Frage, nichts einstellbar. Hat Vorrang vor allem.</summary>
    bool IsLocked { get; }
}

/// <summary>Entscheidungen rund um den Update-Hinweis als reine Funktionen (ohne Netz, Zeit und Registry).</summary>
public static class UpdatePolicy
{
    /// <summary>So lange nach einer erfolgreichen Prüfung wird nicht erneut abgefragt.</summary>
    public static readonly TimeSpan CheckInterval = TimeSpan.FromHours(24);

    /// <summary>Der Benutzer soll einmal gefragt werden: noch nicht gefragt und nicht gesperrt.</summary>
    public static bool ShouldAsk(UpdateCheckSetting setting, bool locked) => setting == UpdateCheckSetting.NotAsked && !locked;

    /// <summary>
    /// Es soll jetzt geprüft werden: nur mit Zustimmung, ohne Sperre und frühestens <see cref="CheckInterval"/> nach der letzten
    /// erfolgreichen Prüfung. Eine in der Zukunft liegende letzte Prüfung (Uhr zurückgestellt) zählt als fällig.
    /// </summary>
    public static bool ShouldCheck(DateTimeOffset now, DateTimeOffset? lastCheck, UpdateCheckSetting setting, bool locked)
    {
        if (locked || setting != UpdateCheckSetting.Enabled)
        {
            return false;
        }

        return lastCheck is not { } last || last > now || now - last >= CheckInterval;
    }

    /// <summary><paramref name="latest"/> ist eine gültige, höhere Version als die eigene.</summary>
    public static bool IsNewer(string? latest, AppVersionNumber own) => AppVersionNumber.TryParse(latest) is { } version && version > own;

    /// <summary>Ein Hinweis ist anzuzeigen: neuer als die eigene Version und nicht übersprungen (nur genau diese Version).</summary>
    public static bool IsAvailable(string? latest, AppVersionNumber own, string? skipped) =>
        IsNewer(latest, own) && !Same(latest, skipped);

    /// <summary>Die Tray-Meldung ist fällig: ein Hinweis liegt vor und diese Version wurde noch nicht gemeldet.</summary>
    public static bool ShouldNotify(string? latest, AppVersionNumber own, string? skipped, string? notified) =>
        IsAvailable(latest, own, skipped) && !Same(latest, notified);

    private static bool Same(string? a, string? b) =>
        AppVersionNumber.TryParse(a) is { } x && AppVersionNumber.TryParse(b) is { } y && x == y;
}
