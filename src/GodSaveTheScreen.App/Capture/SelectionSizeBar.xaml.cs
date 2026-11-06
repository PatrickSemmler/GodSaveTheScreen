using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using GodSaveTheScreen.App.Resources;
using GodSaveTheScreen.Core.Geometry;

namespace GodSaveTheScreen.App.Capture;

/// <summary>
/// Leiste der Bereichsauswahl: „Frei“, Favoriten für feste Größen, Eingabe von Breite und Höhe, „Merken“.
/// Gehört nur zum Overlay; das Ergebnisbild entsteht aus dem eingefrorenen Snapshot und enthält sie nie.
/// </summary>
public partial class SelectionSizeBar : UserControl
{
    private SelectionOverlayViewModel? _viewModel;
    private string _choicesKey = string.Empty;

    public SelectionSizeBar()
    {
        InitializeComponent();
    }

    /// <summary>Der Fokus soll an das Overlay zurück (nach Eingabe oder Klick auf eine Schaltfläche).</summary>
    public event EventHandler? FocusReturnRequested;

    /// <summary>Eines der Eingabefelder hat den Tastaturfokus.</summary>
    public bool IsEditing => WidthBox.IsKeyboardFocusWithin || HeightBox.IsKeyboardFocusWithin;

    public void Bind(SelectionOverlayViewModel viewModel)
    {
        _viewModel = viewModel;
        Sync();
    }

    /// <summary>Gleicht die Darstellung mit dem ViewModel ab (bei jeder Änderung der Auswahl aufgerufen, daher billig).</summary>
    public void Sync()
    {
        if (_viewModel is not { } vm)
        {
            return;
        }

        var key = string.Join(';', vm.Favorites.Select(f => $"{f.Width}x{f.Height}{(vm.CanFit(f) ? "+" : "-")}"));
        if (key != _choicesKey)
        {
            _choicesKey = key;
            RebuildChoices(vm);
        }

        FreeButton.IsChecked = !vm.IsFixedSize;
        foreach (var button in Choices.Children.OfType<ToggleButton>().Where(b => b.Tag is SizeI))
        {
            button.IsChecked = vm.FixedSize is { } current && (SizeI)button.Tag == current;
        }

        if (!IsEditing)
        {
            WidthBox.Text = vm.FixedSize is { } size ? size.Width.ToString(CultureInfo.InvariantCulture) : string.Empty;
            HeightBox.Text = vm.FixedSize is { } size2 ? size2.Height.ToString(CultureInfo.InvariantCulture) : string.Empty;
        }

        RememberButton.IsEnabled = vm.FixedSize is { } fixedSize && !vm.Favorites.Contains(fixedSize) && vm.Favorites.Count < Core.Settings.FixedSizeList.MaxCount;
        RememberButton.IsChecked = false;
    }

    /// <summary>Setzt den Fokus in das Breitenfeld (Taste Tab im Overlay).</summary>
    public void FocusWidth()
    {
        WidthBox.Focus();
        WidthBox.SelectAll();
    }

    private void RebuildChoices(SelectionOverlayViewModel vm)
    {
        for (var i = Choices.Children.Count - 1; i >= 1; i--)
        {
            Choices.Children.RemoveAt(i);
        }

        foreach (var favorite in vm.Favorites)
        {
            var button = new ToggleButton
            {
                Content = favorite.ToString().Replace(" ", string.Empty, StringComparison.Ordinal),
                Tag = favorite,
                IsEnabled = vm.CanFit(favorite),
            };
            AutomationProperties.SetName(button, favorite.ToString());
            if (!button.IsEnabled)
            {
                button.ToolTip = Strings.SizeBar_TooLarge;
            }

            button.Click += OnFavoriteClick;
            var remove = new MenuItem { Header = Strings.SizeBar_RemoveFavorite, Tag = favorite };
            remove.Click += OnRemoveFavoriteClick;
            button.ContextMenu = new ContextMenu { Items = { remove } };
            Choices.Children.Add(button);
        }
    }

    private void OnFreeClick(object sender, RoutedEventArgs e)
    {
        _viewModel?.SetFixedSize(null);
        FocusReturnRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OnFavoriteClick(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleButton { Tag: SizeI size })
        {
            _viewModel?.SetFixedSize(size);
        }

        FocusReturnRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OnRemoveFavoriteClick(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: SizeI size })
        {
            _viewModel?.RemoveFavorite(size);
        }
    }

    private void OnRememberClick(object sender, RoutedEventArgs e)
    {
        _viewModel?.AddFavorite();
        FocusReturnRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OnBoxPreviewTextInput(object sender, TextCompositionEventArgs e) =>
        e.Handled = e.Text.Any(c => !char.IsAsciiDigit(c));

    private void OnBoxPasting(object sender, DataObjectPastingEventArgs e)
    {
        if (e.DataObject.GetData(DataFormats.UnicodeText) is not string text || text.Any(c => !char.IsAsciiDigit(c)))
        {
            e.CancelCommand();
        }
    }

    private void OnBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Return)
        {
            Commit();
            FocusReturnRequested?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
        }
    }

    private void OnBoxLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        // Wandert der Fokus zwischen den beiden Feldern, wird erst beim Verlassen der Leiste übernommen.
        if (e.NewFocus is DependencyObject target && (ReferenceEquals(target, WidthBox) || ReferenceEquals(target, HeightBox)))
        {
            return;
        }

        Commit();
    }

    /// <summary>Übernimmt die eingegebene Größe (auf den Desktop begrenzt); unvollständige Eingaben werden ignoriert.</summary>
    private void Commit()
    {
        if (_viewModel is not { } vm
            || !int.TryParse(WidthBox.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var width)
            || !int.TryParse(HeightBox.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var height))
        {
            Sync();
            return;
        }

        var size = vm.ClampSize(width, height);
        if (vm.FixedSize != size)
        {
            vm.SetFixedSize(size);
        }

        WidthBox.Text = size.Width.ToString(CultureInfo.InvariantCulture);
        HeightBox.Text = size.Height.ToString(CultureInfo.InvariantCulture);
    }
}
