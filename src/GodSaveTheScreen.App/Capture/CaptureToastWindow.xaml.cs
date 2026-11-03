using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using GodSaveTheScreen.App.Services;
using GodSaveTheScreen.App.ViewModels;
using GodSaveTheScreen.Core.Geometry;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace GodSaveTheScreen.App.Capture;

/// <summary>
/// Hinweis nach einer Aufnahme: Vorschau, Abmessungen, Status und Schaltflächen für die Ziele. Das Fenster nimmt nie den Fokus
/// (das aktive Programm tippt weiter) und schließt sich nach 8 s nur, wenn das Bild gesichert ist; der Zeiger darüber hält den Ablauf an.
/// </summary>
public partial class CaptureToastWindow : Window, ICaptureToastView, INotHiddenWhileCapturing
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(8);

    private const int WsExNoActivate = 0x08000000;
    private const int WsExToolWindow = 0x80;

    private readonly DispatcherTimer _timer = new() { Interval = Lifetime };
    private PixelRect _placement = PixelRect.Empty;

    public CaptureToastWindow(CaptureResultSession session, IReadOnlyList<ICaptureDestination> destinations)
    {
        Session = session;
        var viewModel = new CaptureResultViewModel(session, destinations, d => DestinationInvoked?.Invoke(this, d), (int)Math.Ceiling(VisualTreeHelper.GetDpi(this).DpiScaleX));
        DataContext = viewModel;
        InitializeComponent();

        _timer.Tick += OnTick;
        session.Changed += OnSessionChanged;
        MouseEnter += (_, _) => _timer.Stop();
        MouseLeave += (_, _) => StartTimerIfSecured();
        Loaded += (_, _) => StartTimerIfSecured();
        Closed += (_, _) =>
        {
            _timer.Stop();
            session.Changed -= OnSessionChanged;
        };
    }

    public CaptureResultSession Session { get; }

    public event Action<ICaptureToastView, ICaptureDestination>? DestinationInvoked;

    public event Action<ICaptureToastView>? CloseRequested;

    public event Action<ICaptureToastView>? Expired;

    void ICaptureToastView.Show() => Show();

    void ICaptureToastView.Close() => Close();

    public void MoveTo(PixelRect rect)
    {
        _placement = rect;
        var handle = new WindowInteropHelper(this).Handle;
        if (handle != 0)
        {
            Apply(new HWND(handle));
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new HWND(new WindowInteropHelper(this).Handle);
        var exStyle = PInvoke.GetWindowLong(hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        _ = PInvoke.SetWindowLong(hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE, exStyle | WsExNoActivate | WsExToolWindow);
        Apply(hwnd);
    }

    private void Apply(HWND hwnd)
    {
        if (_placement.Width > 0)
        {
            PInvoke.SetWindowPos(hwnd, HWND.HWND_TOPMOST, _placement.X, _placement.Y, _placement.Width, _placement.Height, SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        }
    }

    private void OnSessionChanged(object? sender, EventArgs e) =>
        // Ein soeben gesichertes Bild darf nach der Anzeigedauer verschwinden (der Aufrufer kann auf einem anderen Thread sein).
        Dispatcher.BeginInvoke(StartTimerIfSecured);

    private void StartTimerIfSecured()
    {
        if (Session.IsSecured && !IsMouseOver)
        {
            _timer.Stop();
            _timer.Start();
        }
    }

    private void OnTick(object? sender, EventArgs e)
    {
        _timer.Stop();
        Expired?.Invoke(this);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => CloseRequested?.Invoke(this);
}
