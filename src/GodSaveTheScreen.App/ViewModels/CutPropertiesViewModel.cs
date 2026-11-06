using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GodSaveTheScreen.App.Editor;
using GodSaveTheScreen.App.Editor.Tools;
using GodSaveTheScreen.App.Resources;
using GodSaveTheScreen.Core.Imaging;

namespace GodSaveTheScreen.App.ViewModels;

/// <summary>Panel des Werkzeugs „Ausschneiden“: Richtung, Kantenform, Zackenmaß, Lücke, Streifen und der Schnittstapel.</summary>
public sealed partial class CutPropertiesViewModel : ObservableObject, IDisposable
{
    private readonly EditorContext _context;
    private readonly Func<ToolBase?> _activeTool;

    public CutPropertiesViewModel(EditorContext context, Func<ToolBase?> activeTool)
    {
        _context = context;
        _activeTool = activeTool;
        AxisChoices =
        [
            new Choice<CutAxis>(Strings.Cut_Horizontal, CutAxis.Horizontal),
            new Choice<CutAxis>(Strings.Cut_Vertical, CutAxis.Vertical),
        ];
        EdgeChoices =
        [
            new Choice<CutEdgeStyle>(Strings.Cut_EdgeStraight, CutEdgeStyle.Straight),
            new Choice<CutEdgeStyle>(Strings.Cut_EdgeTorn, CutEdgeStyle.Torn),
            new Choice<CutEdgeStyle>(Strings.Cut_EdgeSawtooth, CutEdgeStyle.Sawtooth),
            new Choice<CutEdgeStyle>(Strings.Cut_EdgeWave, CutEdgeStyle.Wave),
        ];
        _context.Cut.Changed += OnStateChanged;
        _context.Undo.Changed += OnStateChanged;
    }

    public IReadOnlyList<Choice<CutAxis>> AxisChoices { get; }

    public IReadOnlyList<Choice<CutEdgeStyle>> EdgeChoices { get; }

    public bool IsApplicable => _activeTool() is CutTool;

    public CutAxis Axis
    {
        get => _context.Cut.Style.Axis;
        set => Update(_context.Cut.Style with { Axis = value });
    }

    public CutEdgeStyle Edge
    {
        get => _context.Cut.Style.Edge;
        set => Update(_context.Cut.Style with { Edge = value });
    }

    /// <summary>Zackenbreite und -tiefe gibt es nur bei einer Kante mit Muster.</summary>
    public bool ShowTooth => Edge != CutEdgeStyle.Straight;

    public bool ShowReroll => Edge == CutEdgeStyle.Torn;

    public double? ToothWidth
    {
        get => _context.Cut.Style.ToothWidth;
        set => Update(value, v => _context.Cut.Style with { ToothWidth = (int)v });
    }

    public double? ToothHeight
    {
        get => _context.Cut.Style.ToothHeight;
        set => Update(value, v => _context.Cut.Style with { ToothHeight = (int)v });
    }

    public double? Gap
    {
        get => _context.Cut.Style.Gap;
        set => Update(value, v => _context.Cut.Style with { Gap = (int)v });
    }

    public bool HasStrip => _context.Cut.HasStrip;

    /// <summary>Lage des Streifens, z. B. „120 – 340 (220 px)“.</summary>
    public string StripText => _context.Cut.HasStrip
        ? string.Format(CultureInfo.CurrentUICulture, Strings.Cut_StripFormat, _context.Cut.Start, _context.Cut.End, _context.Cut.Length)
        : Strings.Cut_NoStrip;

    /// <summary>Größe nach dem Schnitt.</summary>
    public string ResultText => _context.Cut.ResultSize is { } size
        ? string.Format(CultureInfo.CurrentUICulture, Strings.Cut_NewSizeFormat, size.Width, size.Height)
        : string.Empty;

    public string? Problem => _context.Cut.Problem;

    public bool HasProblem => Problem is not null;

    public bool CanApply => _context.Cut.CanApply;

    public bool HasCuts => _context.Cut.CutCount > 0;

    public string CutsText => string.Format(CultureInfo.CurrentUICulture, Strings.Cut_CountFormat, _context.Cut.CutCount);

    [RelayCommand(CanExecute = nameof(CanApply))]
    private void Apply() => _context.Cut.Apply();

    [RelayCommand(CanExecute = nameof(HasStrip))]
    private void ClearStrip() => _context.Cut.Clear();

    [RelayCommand]
    private void Reroll() => _context.Cut.Reroll();

    [RelayCommand(CanExecute = nameof(HasCuts))]
    private void UncutLast() => _context.Cut.UncutLast();

    [RelayCommand(CanExecute = nameof(HasCuts))]
    private void UncutAll() => _context.Cut.UncutAll();

    public void Refresh()
    {
        OnPropertyChanged(string.Empty);
        ApplyCommand.NotifyCanExecuteChanged();
        ClearStripCommand.NotifyCanExecuteChanged();
        UncutLastCommand.NotifyCanExecuteChanged();
        UncutAllCommand.NotifyCanExecuteChanged();
    }

    public void Dispose()
    {
        _context.Cut.Changed -= OnStateChanged;
        _context.Undo.Changed -= OnStateChanged;
    }

    /// <summary>Leere Eingabe wird ignoriert; Werte sind ganze Zahlen.</summary>
    private void Update(double? value, Func<double, CutStyle> change)
    {
        if (value is { } v && double.IsFinite(v))
        {
            Update(change(Math.Round(v)));
        }
    }

    private void Update(CutStyle style)
    {
        _context.Cut.Style = style;
        OnPropertyChanged(string.Empty);
    }

    private void OnStateChanged(object? sender, EventArgs e)
    {
        if (IsApplicable)
        {
            Refresh();
        }
    }
}
