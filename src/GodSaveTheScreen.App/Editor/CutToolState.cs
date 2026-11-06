using System.Globalization;
using GodSaveTheScreen.App.Resources;
using GodSaveTheScreen.Core.Geometry;
using GodSaveTheScreen.Core.Imaging;
using GodSaveTheScreen.Core.Settings;
using GodSaveTheScreen.Core.Undo;

namespace GodSaveTheScreen.App.Editor;

/// <summary>
/// Zustand des Werkzeugs „Ausschneiden“: der aufgezogene Streifen (flüchtig, nicht im Dokument), die zuletzt genutzten Werte
/// (<see cref="AppSettings.CutDefaults"/>) und die Befehle Ausschneiden, Letzten Schnitt zurücknehmen und Alle Schnitte entfernen.
/// </summary>
public sealed class CutToolState
{
    /// <summary>Kürzester Streifen, der beim Aufziehen übernommen wird (kürzere gelten als Klick).</summary>
    public const int MinDragLength = 2;

    private readonly EditorContext _context;
    private bool _isActive;

    public CutToolState(EditorContext context)
    {
        _context = context;
        context.Document.BaseImageChanged += (_, _) => Clear();
    }

    /// <summary>Der Streifen, die Werte oder der Schnittstapel haben sich geändert.</summary>
    public event EventHandler? Changed;

    /// <summary>Hinweis nach einem Schnitt für die Statuszeile (z. B. verschobene Objekte); <c>null</c> löscht ihn.</summary>
    public event Action<string?>? Notice;

    /// <summary>Das Werkzeug ist aktiv (nur dann zeigt die Zeichenfläche den Streifen).</summary>
    public bool IsActive
    {
        get => _isActive;
        set
        {
            if (_isActive == value)
            {
                return;
            }

            _isActive = value;
            if (!value)
            {
                Start = 0;
                Length = 0;
            }

            Raise();
        }
    }

    /// <summary>Zuletzt genutzte Werte; der Aufruf mit einem neuen Wert speichert sie.</summary>
    public CutStyle Style
    {
        get => (_context.Settings.Current.CutDefaults ?? new CutStyle()).Clamped();
        set
        {
            var clamped = value.Clamped();
            var old = Style;
            if (clamped == old)
            {
                return;
            }

            _context.Settings.Current = _context.Settings.Current with { CutDefaults = clamped };
            _ = _context.Settings.SaveAsync();
            if (clamped.Axis != old.Axis)
            {
                // Die Lage des Streifens gilt nur für eine Richtung.
                Start = 0;
                Length = 0;
            }

            Raise();
        }
    }

    /// <summary>Beginn des Streifens (Zeile bzw. Spalte).</summary>
    public int Start { get; private set; }

    /// <summary>Länge des Streifens; 0 = kein Streifen.</summary>
    public int Length { get; private set; }

    public bool HasStrip => Length > 0;

    public int End => Start + Length;

    /// <summary>Länge des Bildes in Richtung des Schnitts (Höhe bei waagerechtem, Breite bei senkrechtem Schnitt).</summary>
    public int AlongLength => Style.Axis == CutAxis.Horizontal ? _context.Document.BaseImage.Height : _context.Document.BaseImage.Width;

    /// <summary>Länge des Bildes quer dazu.</summary>
    public int CrossLength => Style.Axis == CutAxis.Horizontal ? _context.Document.BaseImage.Width : _context.Document.BaseImage.Height;

    public CutOperation? Operation => HasStrip ? new CutOperation(Style, Start, Length) : null;

    /// <summary>Warum sich der Streifen nicht ausschneiden lässt; <c>null</c> = möglich (oder kein Streifen).</summary>
    public string? Problem
    {
        get
        {
            if (Operation is not { } operation)
            {
                return null;
            }

            var image = _context.Document.BaseImage;
            if (CutComposer.Validate(operation, image.Width, image.Height) is { } error)
            {
                return error.Contains("klein", StringComparison.Ordinal) ? Strings.Cut_ProblemTooSmall : Strings.Cut_ProblemOutside;
            }

            if (_context.Document.CropRect is { } crop && CutComposer.MapRect(crop, operation) is null)
            {
                return Strings.Cut_ProblemCrop;
            }

            return null;
        }
    }

    public bool CanApply => HasStrip && Problem is null;

    /// <summary>Größe des Bildes nach dem Schnitt; <c>null</c> ohne gültigen Streifen.</summary>
    public SizeI? ResultSize
    {
        get
        {
            if (!CanApply || Operation is not { } operation)
            {
                return null;
            }

            var image = _context.Document.BaseImage;
            return CutComposer.ResultSize(operation, image.Width, image.Height);
        }
    }

    public int CutCount => _context.Document.Cuts.IsDefault ? 0 : _context.Document.Cuts.Length;

    /// <summary>Setzt den Streifen (an das Bild geklemmt).</summary>
    public void SetStrip(int start, int length)
    {
        var along = AlongLength;
        start = Math.Clamp(start, 0, Math.Max(0, along - 1));
        length = Math.Clamp(length, 0, along - start);
        if (start == Start && length == Length)
        {
            return;
        }

        Start = start;
        Length = length;
        Raise();
    }

    /// <summary>Verwirft den Streifen.</summary>
    public void Clear()
    {
        if (Start == 0 && Length == 0)
        {
            Raise();
            return;
        }

        Start = 0;
        Length = 0;
        Raise();
    }

    /// <summary>Würfelt das Muster der Risskante neu.</summary>
    public void Reroll() => Style = Style with { Seed = unchecked((Style.Seed * 1103515245) + 12345) & 0x7FFFFFFF };

    /// <summary>
    /// Schneidet den Streifen aus (ein Undo-Schritt). Liefert einen Hinweis für die Statuszeile, z. B. wie viele Objekte an die
    /// Schnittkante gewandert sind; <c>null</c>, wenn es nichts zu melden gibt oder der Schnitt nicht möglich ist.
    /// </summary>
    public string? Apply()
    {
        if (!CanApply || Operation is not { } operation)
        {
            return Problem;
        }

        CutAction action;
        try
        {
            action = CutAction.Create(_context.Document, operation, Strings.Cut_UndoCut);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return ex.Message;
        }

        _context.Selection.Clear();
        _context.Undo.Execute(action);
        Clear();
        var notice = action.ObjectsMovedToEdge > 0
            ? string.Format(CultureInfo.CurrentUICulture, Strings.Cut_ObjectsMovedToEdge, action.ObjectsMovedToEdge)
            : null;
        Notice?.Invoke(notice);
        return notice;
    }

    /// <summary>Nimmt den letzten Schnitt zurück (ein Undo-Schritt).</summary>
    public bool UncutLast() => Uncut(1);

    /// <summary>Nimmt alle Schnitte zurück (ein Undo-Schritt).</summary>
    public bool UncutAll() => Uncut(int.MaxValue);

    private bool Uncut(int count)
    {
        if (CutCount == 0)
        {
            return false;
        }

        UncutAction action;
        try
        {
            action = UncutAction.Create(_context.Document, count, count == 1 ? Strings.Cut_UndoUncut : Strings.Cut_UndoUncutAll);
        }
        catch (InvalidOperationException)
        {
            return false;
        }

        _context.Selection.Clear();
        _context.Undo.Execute(action);
        Clear();
        Notice?.Invoke(null);
        return true;
    }

    private void Raise()
    {
        Changed?.Invoke(this, EventArgs.Empty);
        _context.InvalidateInteraction();
    }
}
