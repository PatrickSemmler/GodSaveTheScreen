using GodSaveTheScreen.Capture;
using GodSaveTheScreen.Core.Capture;
using GodSaveTheScreen.Core.Geometry;
using GodSaveTheScreen.Core.Settings;

namespace GodSaveTheScreen.App.Capture;

/// <summary>
/// Ergebnis der Auswahl: Rechteck (immer), optional das gewählte Fenster oder das Freiform-Polygon (virtuelle Pixel).
/// <see cref="FixedSize"/> ist gesetzt, wenn der Bereich mit fester Größe positioniert wurde.
/// </summary>
public sealed record SelectionResult(PixelRect Bounds, WindowInfo? Window = null, IReadOnlyList<PointD>? Polygon = null, SizeI? FixedSize = null);

/// <summary>
/// Zusätze zur Auswahl: eigener Hinweistext, feste Startgröße (<c>null</c> = frei aufziehen) und ob die Größenleiste
/// mit Favoriten erscheint.
/// </summary>
public sealed record SelectionOptions(string? Hint = null, SizeI? FixedSize = null, bool ShowSizeBar = false)
{
    /// <summary>Favoriten der Leiste (feste Größen).</summary>
    public IReadOnlyList<SizeI> Favorites { get; init; } = [];

    /// <summary>Wird aufgerufen, wenn der Benutzer die Favoriten in der Leiste ändert.</summary>
    public Action<IReadOnlyList<SizeI>>? FavoritesChanged { get; init; }
}

/// <summary>
/// Steuert die Auswahl über alle Overlays; liefert das Ergebnis (<c>null</c> = abgebrochen).
/// Modi: Rechteck, Fenster (Hover + Klick, Ziehen wechselt zur Rechteckauswahl) und Freiform (Lasso).
/// </summary>
public sealed class SelectionOverlayViewModel
{
    /// <summary>Ab dieser Mausbewegung (Pixel) wird im Fenstermodus eine Rechteckauswahl aufgezogen.</summary>
    public const double WindowDragThreshold = 4;

    private readonly IReadOnlyList<WindowInfo> _windows;
    private readonly IReadOnlyList<PixelRect> _monitorBounds;
    private readonly List<SizeI> _favorites;
    private readonly Action<IReadOnlyList<SizeI>>? _favoritesChanged;
    private PointD? _pendingWindowDown;
    private bool _dragSelecting;
    private bool _freeformActive;
    private bool _finished;

    public SelectionOverlayViewModel(
        SelectionState state,
        CaptureMode mode = CaptureMode.Rectangle,
        IReadOnlyList<WindowInfo>? windows = null,
        SelectionOptions? options = null,
        IReadOnlyList<PixelRect>? monitorBounds = null)
    {
        State = state;
        Mode = mode;
        _windows = windows ?? [];
        _monitorBounds = monitorBounds ?? [];
        Path = new FreeformPath(state.DesktopBounds);
        state.Changed += (_, _) => Changed?.Invoke();

        // Feste Größe und Leiste gibt es nur bei der Rechteckauswahl.
        ShowSizeBar = mode == CaptureMode.Rectangle && options is { ShowSizeBar: true };
        _favorites = [.. (options?.Favorites ?? [])];
        _favoritesChanged = options?.FavoritesChanged;
        if (mode == CaptureMode.Rectangle && options?.FixedSize is { IsValid: true } size)
        {
            FixedSize = ClampSize(size.Width, size.Height);
            State.PlaceFixed(State.Cursor, FixedSize.Value.Width, FixedSize.Value.Height);
        }
    }

    /// <summary>Wird genau einmal ausgelöst: Ergebnis oder <c>null</c> bei Abbruch.</summary>
    public event Action<SelectionResult?>? Finished;

    /// <summary>Darstellung muss aktualisiert werden (Auswahl, Hover oder Pfad geändert).</summary>
    public event Action? Changed;

    public SelectionState State { get; }

    public CaptureMode Mode { get; }

    public FreeformPath Path { get; }

    /// <summary>Feste Größe des Rechtecks (physische Pixel); <c>null</c> = frei aufziehen („Frei“).</summary>
    public SizeI? FixedSize { get; private set; }

    public bool IsFixedSize => FixedSize is not null;

    /// <summary>Die Größenleiste (Frei, Favoriten, Eingabe) wird angezeigt.</summary>
    public bool ShowSizeBar { get; }

    /// <summary>Favoriten der Leiste.</summary>
    public IReadOnlyList<SizeI> Favorites => _favorites;

    /// <summary>Das feste Rechteck liegt nicht vollständig auf den Monitoren (tote Zone bei versetzten Monitoren); die Aufnahme bleibt möglich.</summary>
    public bool IsOutsideMonitors =>
        IsFixedSize && State.HasSelection && _monitorBounds.Count > 0 && !LastRegionCheck.IsFullyVisible(State.Selection, _monitorBounds);

    /// <summary>Fenster unter dem Mauszeiger (nur im Fenstermodus ohne Ziehen).</summary>
    public WindowInfo? HoveredWindow { get; private set; }

    /// <summary>Es wird gerade eine Rechteckauswahl aufgezogen (Rechteckmodus oder Ziehen im Fenstermodus).</summary>
    public bool IsRectangleSelection => Mode == CaptureMode.Rectangle || _dragSelecting;

    public bool IsFreeform => Mode == CaptureMode.Freeform;

    /// <summary>Bereich, der im Overlay ungedimmt dargestellt wird.</summary>
    public PixelRect HighlightBounds
    {
        get
        {
            if (IsFreeform)
            {
                return Path.HasPath ? Path.Bounds : PixelRect.Empty;
            }

            if (IsRectangleSelection)
            {
                return State.HasSelection ? State.Selection : PixelRect.Empty;
            }

            return HoveredWindow?.Bounds.Intersect(State.DesktopBounds) ?? PixelRect.Empty;
        }
    }

    /// <summary>Größenanzeige, z. B. "320 × 200".</summary>
    public string SizeText
    {
        get
        {
            var bounds = HighlightBounds;
            return $"{bounds.Width} × {bounds.Height}";
        }
    }

    public void PointerDown(PointD virtualPoint)
    {
        switch (Mode)
        {
            case CaptureMode.Freeform:
                _freeformActive = true;
                Path.Begin(virtualPoint);
                State.MoveCursor(virtualPoint);
                Changed?.Invoke();
                break;
            case CaptureMode.Window:
                _pendingWindowDown = virtualPoint;
                break;
            default:
                if (IsFixedSize)
                {
                    // Das Rechteck hängt am Zeiger; erst das Loslassen nimmt auf.
                    PlaceAtCursor(virtualPoint);
                }
                else
                {
                    State.Begin(virtualPoint);
                }

                break;
        }
    }

    public void PointerMove(PointD virtualPoint)
    {
        if (IsFixedSize)
        {
            PlaceAtCursor(virtualPoint);
            return;
        }

        if (Mode == CaptureMode.Window && !_dragSelecting)
        {
            if (_pendingWindowDown is { } down && Distance(down, virtualPoint) >= WindowDragThreshold)
            {
                _dragSelecting = true;
                HoveredWindow = null;
                State.Begin(down);
            }
            else
            {
                State.MoveCursor(virtualPoint);
                HoveredWindow = WindowHitTest.Find(_windows, (int)State.Cursor.X, (int)State.Cursor.Y);
                Changed?.Invoke();
                return;
            }
        }

        State.MoveCursor(virtualPoint);
        if (_freeformActive)
        {
            Path.Add(virtualPoint);
            Changed?.Invoke();
        }
    }

    /// <summary>Loslassen übernimmt die Auswahl, wenn sie gültig ist; sonst wird sie verworfen.</summary>
    public void PointerUp()
    {
        if (_freeformActive)
        {
            _freeformActive = false;
            if (Path.IsValid)
            {
                Finish(new SelectionResult(Path.Bounds, Polygon: Path.Points.ToList()));
            }
            else
            {
                Path.Clear();
                Changed?.Invoke();
            }

            return;
        }

        if (Mode == CaptureMode.Window && !_dragSelecting)
        {
            _pendingWindowDown = null;
            ConfirmWindow();
            return;
        }

        if (IsFixedSize)
        {
            Confirm();
            return;
        }

        if (!State.IsSelecting)
        {
            return;
        }

        State.End();
        if (State.IsValid)
        {
            Confirm();
        }
        else
        {
            State.Reset();
            _dragSelecting = false;
            _pendingWindowDown = null;
        }
    }

    public void Nudge(int dx, int dy)
    {
        if (IsFixedSize)
        {
            State.MoveFixed(dx, dy);
            return;
        }

        if (IsRectangleSelection)
        {
            State.NudgeEnd(dx, dy);
        }
    }

    public void Confirm()
    {
        if (IsFreeform)
        {
            return;
        }

        if (IsRectangleSelection)
        {
            if (State.IsValid)
            {
                Finish(new SelectionResult(State.Selection, FixedSize: FixedSize));
            }

            return;
        }

        ConfirmWindow();
    }

    public void Cancel() => Finish(null);

    /// <summary>
    /// Wechselt zwischen fester Größe und „Frei“ (<c>null</c>). Die Größe wird auf den Desktop begrenzt; das Rechteck springt
    /// an die aktuelle Zeigerposition.
    /// </summary>
    public void SetFixedSize(SizeI? size)
    {
        if (Mode != CaptureMode.Rectangle)
        {
            return;
        }

        if (size is { IsValid: true } value)
        {
            FixedSize = ClampSize(value.Width, value.Height);
            State.PlaceFixed(State.Cursor, FixedSize.Value.Width, FixedSize.Value.Height);
        }
        else
        {
            FixedSize = null;
            State.Reset();
        }

        Changed?.Invoke();
    }

    /// <summary>Begrenzt eine Eingabe auf den Bereich zwischen der Mindestgröße und der Größe des virtuellen Desktops.</summary>
    public SizeI ClampSize(int width, int height)
    {
        var desktop = State.DesktopBounds;
        return new SizeI(
            Math.Clamp(width, State.MinimumSize, Math.Max(State.MinimumSize, desktop.Width)),
            Math.Clamp(height, State.MinimumSize, Math.Max(State.MinimumSize, desktop.Height)));
    }

    /// <summary>Die Größe passt in den virtuellen Desktop (sonst ist der Favorit in der Leiste gesperrt).</summary>
    public bool CanFit(SizeI size) =>
        size.Width >= State.MinimumSize && size.Height >= State.MinimumSize
        && size.Width <= State.DesktopBounds.Width && size.Height <= State.DesktopBounds.Height;

    /// <summary>Merkt die aktuelle feste Größe als Favorit; <c>false</c>, wenn keine feste Größe gilt, sie schon vorhanden ist oder die Liste voll ist.</summary>
    public bool AddFavorite()
    {
        if (FixedSize is not { } size || _favorites.Contains(size) || _favorites.Count >= FixedSizeList.MaxCount)
        {
            return false;
        }

        _favorites.Add(size);
        NotifyFavoritesChanged();
        return true;
    }

    public bool RemoveFavorite(SizeI size)
    {
        if (!_favorites.Remove(size))
        {
            return false;
        }

        NotifyFavoritesChanged();
        return true;
    }

    private void NotifyFavoritesChanged()
    {
        _favoritesChanged?.Invoke([.. _favorites]);
        Changed?.Invoke();
    }

    private void PlaceAtCursor(PointD virtualPoint)
    {
        if (FixedSize is { } size)
        {
            State.PlaceFixed(virtualPoint, size.Width, size.Height);
        }
    }

    private void ConfirmWindow()
    {
        if (HoveredWindow is { } window && window.Bounds.Intersect(State.DesktopBounds) is { IsEmpty: false } bounds)
        {
            Finish(new SelectionResult(bounds, window));
        }
    }

    private static double Distance(PointD a, PointD b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    private void Finish(SelectionResult? result)
    {
        if (_finished)
        {
            return;
        }

        _finished = true;
        Finished?.Invoke(result);
    }
}
