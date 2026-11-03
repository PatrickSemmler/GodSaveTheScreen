using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using GodSaveTheScreen.App.ViewModels;
using GodSaveTheScreen.Capture;

namespace GodSaveTheScreen.App.Capture;

/// <summary>
/// Menü, das nach einer Aufnahme nach dem Ziel fragt. Es aktiviert sich selbst und ist vollständig per Tastatur bedienbar
/// (Zieltasten, <c>Esc</c> verwirft). Verliert es den Fokus, wird es zum Hinweis; verworfen wird nur ausdrücklich.
/// </summary>
public partial class CaptureMenuWindow : Window, ICaptureMenuView
{
    private const double CursorOffset = 8;

    private readonly CaptureResultViewModel _viewModel;
    private bool _shown;

    public CaptureMenuWindow(CaptureResultSession session, IReadOnlyList<ICaptureDestination> destinations)
    {
        Session = session;
        _viewModel = new CaptureResultViewModel(session, destinations, d => DestinationInvoked?.Invoke(this, d), (int)Math.Ceiling(VisualTreeHelper.GetDpi(this).DpiScaleX));
        DataContext = _viewModel;
        InitializeComponent();

        PreviewKeyDown += OnPreviewKeyDown;
        Deactivated += (_, _) => RaiseDeactivated();
        ContentRendered += OnContentRendered;
    }

    public CaptureResultSession Session { get; }

    public event Action<ICaptureMenuView, ICaptureDestination>? DestinationInvoked;

    public event Action<ICaptureMenuView>? DiscardRequested;

    event Action<ICaptureMenuView>? ICaptureMenuView.Deactivated
    {
        add => MenuDeactivated += value;
        remove => MenuDeactivated -= value;
    }

    private event Action<ICaptureMenuView>? MenuDeactivated;

    void ICaptureMenuView.Show(MonitorInfo monitor)
    {
        // Am Mauszeiger, im Arbeitsbereich des Monitors gehalten (Fenstergröße in DIP, Position in physischen Pixeln).
        var scale = monitor.Scale;
        Measure(new Size(Width, double.PositiveInfinity));
        var width = (int)Math.Round(Width * scale);
        var height = (int)Math.Round(DesiredSize.Height * scale);
        var work = monitor.WorkArea;
        Windows.Win32.PInvoke.GetCursorPos(out var cursor);
        var x = Math.Clamp(cursor.X + (int)Math.Round(CursorOffset * scale), work.X, Math.Max(work.X, work.Right - width));
        var y = Math.Clamp(cursor.Y + (int)Math.Round(CursorOffset * scale), work.Y, Math.Max(work.Y, work.Bottom - height));
        SourceInitialized += (_, _) => Place(x, y, width, height);
        Show();
    }

    void ICaptureMenuView.Close() => Close();

    private void Place(int x, int y, int width, int height)
    {
        var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        Windows.Win32.PInvoke.SetWindowPos(
            new Windows.Win32.Foundation.HWND(handle),
            Windows.Win32.Foundation.HWND.HWND_TOPMOST,
            x,
            y,
            width,
            height,
            Windows.Win32.UI.WindowsAndMessaging.SET_WINDOW_POS_FLAGS.SWP_NOZORDER | Windows.Win32.UI.WindowsAndMessaging.SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
    }

    private void OnContentRendered(object? sender, EventArgs e)
    {
        _shown = true;
        // Nach einem globalen Hotkey nimmt Windows den Fokus nicht immer an; dann weicht das Menü auf den Hinweis aus.
        Activate();
        Focus();
        if (!IsActive)
        {
            RaiseDeactivated();
        }
        else
        {
            MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        }
    }

    private void RaiseDeactivated()
    {
        if (_shown)
        {
            MenuDeactivated?.Invoke(this);
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            DiscardRequested?.Invoke(this);
            return;
        }

        var item = _viewModel.Items.FirstOrDefault(i => i.Destination.Key == e.Key && Keyboard.Modifiers == ModifierKeys.None);
        if (item is not null)
        {
            e.Handled = true;
            item.Command.Execute(null);
        }
    }

    private void OnDiscardClick(object sender, RoutedEventArgs e) => DiscardRequested?.Invoke(this);
}
