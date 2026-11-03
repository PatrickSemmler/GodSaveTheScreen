using System.Globalization;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GodSaveTheScreen.App.Capture;
using GodSaveTheScreen.App.Resources;
using GodSaveTheScreen.Rendering;
using Wpf.Ui.Controls;

namespace GodSaveTheScreen.App.ViewModels;

/// <summary>Ein Ziel als Schaltfläche (Hinweis) bzw. Menüeintrag.</summary>
public sealed class CaptureDestinationItem
{
    public CaptureDestinationItem(ICaptureDestination destination, ICommand command)
    {
        Destination = destination;
        Command = command;
    }

    public ICaptureDestination Destination { get; }

    public ICommand Command { get; }

    public string Name => Destination.Name;

    public SymbolRegular Symbol => Destination.Symbol;

    public string KeyLabel => Destination.KeyLabel;
}

/// <summary>Gemeinsame Anzeige für Hinweis und Menü: Vorschau, Abmessungen, Status und Ziele.</summary>
public sealed partial class CaptureResultViewModel : ObservableObject
{
    /// <summary>Größte Vorschau in DIP (Hinweis).</summary>
    public const int MaxPreviewWidth = 240;

    public const int MaxPreviewHeight = 135;

    private readonly CaptureResultSession _session;

    [ObservableProperty]
    private ImageSource? _preview;

    public CaptureResultViewModel(CaptureResultSession session, IReadOnlyList<ICaptureDestination> destinations, Action<ICaptureDestination> invoke, int previewScale = 1)
    {
        _session = session;
        Items = destinations.Select(d => new CaptureDestinationItem(d, new RelayCommand(() => invoke(d)))).ToList();
        _session.Changed += (_, _) => OnPropertyChanged(nameof(StatusText));
        _ = LoadPreviewAsync(Math.Max(1, previewScale));
    }

    public IReadOnlyList<CaptureDestinationItem> Items { get; }

    public CaptureDestinationItem? EditItem => Items.FirstOrDefault(i => i.Destination.Id == "edit");

    public string SizeText => string.Format(CultureInfo.CurrentUICulture, Strings.Capture_Size, _session.Image.Width, _session.Image.Height);

    /// <summary>Was mit dem Bild geschehen ist: kopiert, gespeichert (mit Pfad), im Editor – oder „Noch nicht gesichert“.</summary>
    public string StatusText
    {
        get
        {
            var parts = new List<string>();
            if (_session.IsCopied)
            {
                parts.Add(Strings.Capture_StatusCopied);
            }

            if (!string.IsNullOrEmpty(_session.SavedPath))
            {
                parts.Add(string.Format(CultureInfo.CurrentUICulture, Strings.Capture_StatusSaved, _session.SavedPath));
            }

            if (_session.IsInEditor)
            {
                parts.Add(Strings.Capture_StatusInEditor);
            }

            return parts.Count > 0 ? string.Join(Environment.NewLine, parts) : Strings.Capture_StatusUnsecured;
        }
    }

    public bool IsSecured => _session.IsSecured;

    /// <summary>Verkleinerte Vorschau im Hintergrund erzeugen, damit lange Scroll-Bilder die Oberfläche nicht blockieren.</summary>
    private async Task LoadPreviewAsync(int scale)
    {
        var image = _session.Image;
        try
        {
            Preview = await Task.Run(() =>
            {
                var source = image.ToBitmapSource();
                var factor = Math.Min(1.0, Math.Min((double)MaxPreviewWidth * scale / Math.Max(1, source.PixelWidth), (double)MaxPreviewHeight * scale / Math.Max(1, source.PixelHeight)));
                BitmapSource result = factor < 1.0 ? new TransformedBitmap(source, new ScaleTransform(factor, factor)) : source;
                result.Freeze();
                return (ImageSource)result;
            });
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or NotSupportedException or OutOfMemoryException)
        {
            // Ohne Vorschau bleibt alles bedienbar.
            Preview = null;
        }
    }
}
