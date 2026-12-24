using System.Windows;
using Microsoft.Extensions.Logging;

namespace GodSaveTheScreen.App.Services;

/// <summary>Marker für Fenster, die bei einer Aufnahme sichtbar bleiben, weil sie ohnehin nie im Bild erscheinen (Ergebnishinweise).</summary>
public interface INotHiddenWhileCapturing
{
}

public sealed class WindowVisibilityService : IWindowVisibilityService
{
    private readonly ILogger<WindowVisibilityService>? _logger;

    public WindowVisibilityService(ILogger<WindowVisibilityService>? logger = null) => _logger = logger;

    public IDisposable HideAll() => Hide(Application.Current.Windows.OfType<Window>());

    /// <summary>Blendet die sichtbaren Fenster aus; <c>Dispose</c> blendet sie wieder ein.</summary>
    public IDisposable Hide(IEnumerable<Window> windows)
    {
        var hidden = windows.Where(w => w.IsVisible && w is not INotHiddenWhileCapturing).ToList();
        foreach (var window in hidden)
        {
            window.Hide();
        }

        return new Restorer(hidden, _logger);
    }

    private sealed class Restorer : IDisposable
    {
        private readonly List<Window> _windows;
        private readonly ILogger? _logger;

        public Restorer(List<Window> windows, ILogger? logger)
        {
            _windows = windows;
            _logger = logger;
        }

        public void Dispose()
        {
            foreach (var window in _windows)
            {
                try
                {
                    window.Show();
                }
                catch (InvalidOperationException ex)
                {
                    // Inzwischen geschlossen: die übrigen Fenster trotzdem einblenden.
                    _logger?.LogWarning(ex, "Fenster {Window} konnte nicht wieder eingeblendet werden", window.GetType().Name);
                }
            }

            _windows.Clear();
        }
    }
}
