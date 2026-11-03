using GodSaveTheScreen.App.Services;
using Microsoft.Extensions.Logging;

namespace GodSaveTheScreen.App.Capture;

/// <summary>Erzeugt Hinweis- und Menüfenster über <see cref="IWindowFactory"/>; beide sind immer von Aufnahmen ausgeschlossen.</summary>
public sealed class CaptureResultViewFactory : ICaptureResultViewFactory
{
    private readonly IWindowFactory _windows;
    private readonly IWindowExclusionService _exclusion;
    private readonly ILogger<CaptureResultViewFactory> _logger;

    public CaptureResultViewFactory(IWindowFactory windows, IWindowExclusionService exclusion, ILogger<CaptureResultViewFactory> logger)
    {
        _windows = windows;
        _exclusion = exclusion;
        _logger = logger;
    }

    public ICaptureToastView CreateToast(CaptureResultSession session, IReadOnlyList<ICaptureDestination> destinations)
    {
        var window = _windows.Create<CaptureToastWindow>(session, destinations);
        Exclude(window);
        return window;
    }

    public ICaptureMenuView CreateMenu(CaptureResultSession session, IReadOnlyList<ICaptureDestination> destinations)
    {
        var window = _windows.Create<CaptureMenuWindow>(session, destinations);
        Exclude(window);
        return window;
    }

    private void Exclude(System.Windows.Window window)
    {
        // Ohne Ausschluss würde der Hinweis in der nächsten Aufnahme einer Serie mitfotografiert.
        if (!_exclusion.RegisterAlwaysExcluded(window))
        {
            _logger.LogWarning("{Window} konnte nicht von Aufnahmen ausgeschlossen werden", window.GetType().Name);
        }
    }
}
