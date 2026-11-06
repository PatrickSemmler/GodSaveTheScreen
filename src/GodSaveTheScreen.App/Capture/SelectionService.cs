using System.Windows;
using GodSaveTheScreen.App.Services;
using GodSaveTheScreen.Capture;
using GodSaveTheScreen.Core.Capture;
using GodSaveTheScreen.Core.Geometry;
using GodSaveTheScreen.Core.Settings;
using GodSaveTheScreen.Rendering;

namespace GodSaveTheScreen.App.Capture;

/// <summary>Zeigt je Monitor ein <see cref="SelectionOverlayWindow"/> und liefert die gemeinsame Auswahl.</summary>
public sealed class SelectionService : ISelectionService
{
    private readonly IMonitorService _monitors;
    private readonly ISettingsService _settings;

    public SelectionService(IMonitorService monitors, ISettingsService settings)
    {
        _monitors = monitors;
        _settings = settings;
    }

    public Task<SelectionResult?> SelectAsync(ScreenSnapshot snapshot, CaptureMode mode, CancellationToken cancellationToken = default) =>
        SelectAsync(snapshot, mode, new SelectionOptions(ShowSizeBar: mode == CaptureMode.Rectangle), cancellationToken);

    public Task<SelectionResult?> SelectAsync(ScreenSnapshot snapshot, CaptureMode mode, string? hint, CancellationToken cancellationToken = default) =>
        SelectAsync(snapshot, mode, new SelectionOptions(hint), cancellationToken);

    public Task<SelectionResult?> SelectAsync(ScreenSnapshot snapshot, CaptureMode mode, SelectionOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.ShowSizeBar)
        {
            options = options with
            {
                Favorites = [.. _settings.Current.FixedSizes],
                FavoritesChanged = SaveFavorites,
            };
        }

        var completion = new TaskCompletionSource<SelectionResult?>();
        var state = new SelectionState(snapshot.VirtualBounds);
        var viewModel = new SelectionOverlayViewModel(state, mode, snapshot.Windows, options, [.. snapshot.Monitors.Select(m => m.Bounds)]);
        var bitmap = snapshot.Image.ToBitmapSource();
        var showMagnifier = _settings.Current.ShowMagnifier;

        var overlays = snapshot.Monitors
            .Select(monitor => new SelectionOverlayWindow(monitor, bitmap, snapshot, viewModel, showMagnifier, options.Hint))
            .ToList();

        viewModel.Finished += result =>
        {
            // Schließen erst nach Abschluss des aktuellen Eingabeereignisses.
            Application.Current.Dispatcher.BeginInvoke(() =>
            {
                foreach (var overlay in overlays)
                {
                    overlay.Close();
                }

                completion.TrySetResult(result);
            });
        };
        cancellationToken.Register(() => Application.Current.Dispatcher.BeginInvoke(viewModel.Cancel));

        if (viewModel.IsFixedSize && Windows.Win32.PInvoke.GetCursorPos(out var cursor))
        {
            // Das Rechteck soll vom ersten Moment an am Zeiger hängen, nicht erst nach der ersten Mausbewegung.
            viewModel.PointerMove(new PointD(cursor.X, cursor.Y));
        }

        foreach (var overlay in overlays)
        {
            overlay.Show();
        }

        var cursorMonitor = _monitors.GetMonitorAtCursor();
        var active = overlays.FirstOrDefault(o => o.Monitor.Handle == cursorMonitor.Handle) ?? overlays[0];
        active.Activate();
        active.Focus();
        return completion.Task;
    }

    private void SaveFavorites(IReadOnlyList<SizeI> favorites)
    {
        _settings.Current = _settings.Current with { FixedSizes = FixedSizeList.Sanitize(favorites) };
        _ = _settings.SaveAsync();
    }
}
