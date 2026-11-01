using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GodSaveTheScreen.App.Resources;
using GodSaveTheScreen.Rendering;
using Wpf.Ui.Controls;

namespace GodSaveTheScreen.App.Views;

/// <summary>Auswahl eines Einzelbilds aus einer Mehrbilddatei (animiertes GIF, mehrseitiges TIFF) mit Vorschaubildern.</summary>
public partial class FramePickerDialog : FluentWindow
{
    /// <summary>Höchstzahl angezeigter Einzelbilder (sehr lange Animationen).</summary>
    public const int MaxFrames = 500;

    /// <summary>Vorschaubilder je Portion; danach kommt die Oberfläche wieder zum Zug.</summary>
    private const int ChunkSize = 8;

    private readonly ImageImport _import;
    private readonly int _count;
    private readonly ObservableCollection<FrameItem> _items = [];
    private bool _closed;

    public FramePickerDialog(ImageImport import, string fileName)
    {
        ArgumentNullException.ThrowIfNull(import);
        InitializeComponent();
        Title = Strings.Image_PickFrameTitle;
        Bar.Title = Strings.Image_PickFrameTitle;
        PromptText.Text = string.Format(CultureInfo.CurrentUICulture, Strings.Image_PickFramePrompt, fileName, import.FrameCount);
        _import = import;
        _count = Math.Min(import.FrameCount, MaxFrames);
        Frames.ItemsSource = _items;
        Closed += (_, _) => _closed = true;
        Loaded += async (_, _) =>
        {
            Frames.Focus();
            await LoadThumbnailsAsync();
        };
    }

    /// <summary>Gewähltes Einzelbild (0-basiert); <c>null</c> bei Abbruch.</summary>
    public int? Result { get; private set; }

    /// <summary>
    /// Erzeugt die Vorschaubilder fortlaufend in Portionen (WPF-Bilder sind an den Oberflächenthread gebunden);
    /// beim Schließen bricht die Erzeugung ab.
    /// </summary>
    private async Task LoadThumbnailsAsync()
    {
        LoadingText.Visibility = Visibility.Visible;
        for (var i = 0; i < _count && !_closed; i++)
        {
            _items.Add(new FrameItem(i, string.Format(CultureInfo.CurrentUICulture, Strings.Image_FrameLabel, i + 1), _import.Thumbnail(i, 96)));
            if (i == 0)
            {
                Frames.SelectedIndex = 0;
                (Frames.ItemContainerGenerator.ContainerFromIndex(0) as UIElement)?.Focus();
            }

            if ((i + 1) % ChunkSize == 0)
            {
                LoadingText.Text = string.Format(CultureInfo.CurrentUICulture, Strings.Image_FramesLoading, i + 1, _count);
                await Dispatcher.Yield(DispatcherPriority.Background);
            }
        }

        LoadingText.Visibility = Visibility.Collapsed;
    }

    private void Accept()
    {
        if (Frames.SelectedItem is FrameItem item)
        {
            Result = item.Index;
            Close();
        }
    }

    private void OnOk(object sender, RoutedEventArgs e) => Accept();

    private void OnFrameDoubleClick(object sender, MouseButtonEventArgs e) => Accept();

    private void OnCancel(object sender, RoutedEventArgs e) => Close();

    private sealed record FrameItem(int Index, string Label, BitmapSource Thumbnail);
}
