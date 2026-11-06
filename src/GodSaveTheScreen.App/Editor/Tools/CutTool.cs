using System.Windows.Input;
using GodSaveTheScreen.Core.Imaging;
using Wpf.Ui.Controls;

namespace GodSaveTheScreen.App.Editor.Tools;

/// <summary>
/// Schneidet einen waagerechten oder senkrechten Streifen aus dem Bild. Der Streifen wird aufgezogen, an den Kanten per Zeiger
/// angepasst und erst mit <c>Eingabe</c> (oder der Schaltfläche) ausgeschnitten; <c>Esc</c> verwirft ihn.
/// </summary>
public sealed class CutTool : ToolBase
{
    public const string ToolId = "cut";

    /// <summary>Trefferbereich der Kanten in Bildschirm-DIPs.</summary>
    public const double EdgeHitDip = 8;

    private enum Drag
    {
        None,
        New,
        Start,
        End,
        Move,
    }

    private Drag _drag;
    private Drag _hover;
    private int _anchor;
    private int _grabOffset;
    private int _startLength;

    public CutTool(EditorContext context)
        : base(context)
    {
    }

    public override string Id => ToolId;

    public override string NameKey => "Tool_Cut";

    public override SymbolRegular Symbol => SymbolRegular.Cut24;

    public override Key ShortcutKey => Key.Q;

    /// <summary>Das Panel zeigt die Einstellungen des Schnitts; eine Auswahl wird beim Aktivieren aufgehoben.</summary>
    public override bool HasStyleDefaults => true;

    public override Cursor Cursor => (_drag != Drag.None ? _drag : _hover) switch
    {
        Drag.Start or Drag.End => Context.Cut.Style.Axis == CutAxis.Horizontal ? Cursors.SizeNS : Cursors.SizeWE,
        Drag.Move => Cursors.SizeAll,
        _ => Cursors.Cross,
    };

    private CutToolState Cut => Context.Cut;

    public override void Activate()
    {
        Context.Selection.Clear();
        Cut.IsActive = true;
        Cut.Clear();
        Context.InvalidateInteraction();
    }

    public override void Deactivate()
    {
        _drag = Drag.None;
        Cut.IsActive = false;
        Context.InvalidateInteraction();
    }

    private double Along(Core.Geometry.PointD p) => Cut.Style.Axis == CutAxis.Horizontal ? p.Y : p.X;

    private Drag HitTest(Core.Geometry.PointD point)
    {
        if (!Cut.HasStrip)
        {
            return Drag.None;
        }

        var c = Along(point);
        var tolerance = Context.ToImageUnits(EdgeHitDip);
        if (Math.Abs(c - Cut.Start) <= tolerance)
        {
            return Drag.Start;
        }

        if (Math.Abs(c - Cut.End) <= tolerance)
        {
            return Drag.End;
        }

        return c > Cut.Start && c < Cut.End ? Drag.Move : Drag.None;
    }

    public override void OnPointerDown(EditorPointerArgs args)
    {
        if (args.Button != MouseButton.Left)
        {
            return;
        }

        var c = (int)Math.Round(Along(args.Position));
        _drag = HitTest(args.Position);
        switch (_drag)
        {
            case Drag.Move:
                _grabOffset = c - Cut.Start;
                _startLength = Cut.Length;
                break;
            case Drag.Start:
                _anchor = Cut.End;
                break;
            case Drag.End:
                _anchor = Cut.Start;
                break;
            case Drag.None:
                _drag = Drag.New;
                _anchor = Math.Clamp(c, 0, Cut.AlongLength);
                Cut.Clear();
                break;
        }
    }

    public override void OnPointerMove(EditorPointerArgs args)
    {
        var c = (int)Math.Round(Along(args.Position));
        switch (_drag)
        {
            case Drag.None:
                _hover = HitTest(args.Position);
                break;
            case Drag.New or Drag.Start or Drag.End:
                // Die gegenüberliegende Kante bleibt stehen; über sie hinaus gezogen, wechseln die Rollen.
                Cut.SetStrip(Math.Min(_anchor, c), Math.Abs(c - _anchor));
                break;
            case Drag.Move:
                Cut.SetStrip(Math.Clamp(c - _grabOffset, 0, Math.Max(0, Cut.AlongLength - _startLength)), _startLength);
                break;
        }
    }

    public override void OnPointerUp(EditorPointerArgs args)
    {
        if (_drag == Drag.New && Cut.Length < CutToolState.MinDragLength)
        {
            Cut.Clear();
        }

        _drag = Drag.None;
        _hover = HitTest(args.Position);
    }

    public override void Cancel()
    {
        _drag = Drag.None;
        Cut.Clear();
    }

    public override bool OnKeyDown(Key key, ModifierKeys modifiers)
    {
        switch (key)
        {
            case Key.Enter when Cut.HasStrip:
                Cut.Apply();
                return true;
            case Key.Escape when Cut.HasStrip:
                Cut.Clear();
                return true;
            case Key.Up or Key.Left when Cut.HasStrip && NudgesAxis(key):
                Cut.SetStrip(Cut.Start - ((modifiers & ModifierKeys.Shift) != 0 ? 10 : 1), Cut.Length);
                return true;
            case Key.Down or Key.Right when Cut.HasStrip && NudgesAxis(key):
                Cut.SetStrip(Cut.Start + ((modifiers & ModifierKeys.Shift) != 0 ? 10 : 1), Cut.Length);
                return true;
            default:
                return false;
        }
    }

    /// <summary>Hoch/runter verschiebt den waagerechten, links/rechts den senkrechten Streifen.</summary>
    private bool NudgesAxis(Key key) =>
        Cut.Style.Axis == CutAxis.Horizontal ? key is Key.Up or Key.Down : key is Key.Left or Key.Right;
}
