namespace GodSaveTheScreen.App.Services;

/// <summary>Art der letzten Tray-Meldung (bestimmt, was ein Klick darauf tut).</summary>
public enum TrayNoticeKind
{
    None,

    /// <summary>„Gespeichert unter …“: ein Klick öffnet den Ordner.</summary>
    Saved,

    /// <summary>„Neue Version verfügbar“: ein Klick öffnet die Release-Seite.</summary>
    Update,
}

/// <summary>
/// Merkt sich die zuletzt gezeigte Tray-Meldung und lenkt den Klick auf die passende Aktion. Das Verhalten für „Gespeichert“
/// bleibt wie bisher; eine Update-Meldung öffnet nie den Speicherordner.
/// </summary>
public sealed class TrayNoticeRouter
{
    private readonly Action<string> _openSaved;
    private readonly Action<string> _openUpdate;
    private readonly object _gate = new();
    private TrayNoticeKind _kind;
    private string? _target;

    public TrayNoticeRouter(Action<string> openSaved, Action<string> openUpdate)
    {
        _openSaved = openSaved;
        _openUpdate = openUpdate;
    }

    /// <summary>Die zuletzt gezeigte Meldung und ihr Ziel (Pfad bzw. Adresse).</summary>
    public void Remember(TrayNoticeKind kind, string target)
    {
        lock (_gate)
        {
            _kind = kind;
            _target = target;
        }
    }

    /// <summary>Ein Klick auf die Meldung.</summary>
    public void Click()
    {
        TrayNoticeKind kind;
        string? target;
        lock (_gate)
        {
            kind = _kind;
            target = _target;
        }

        if (target is null)
        {
            return;
        }

        switch (kind)
        {
            case TrayNoticeKind.Saved:
                _openSaved(target);
                break;
            case TrayNoticeKind.Update:
                _openUpdate(target);
                break;
        }
    }
}
