using System.Windows;
using System.Windows.Interop;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace GodSaveTheScreen.App.Services;

/// <summary>Erkennt offene modale Dialoge, die eine Aufnahme abbrechen würde (sie blendet alle Fenster aus).</summary>
public interface IModalDialogProbe
{
    /// <summary><c>true</c>, wenn ein Dialog offen ist; er wird dabei in den Vordergrund geholt und blinkt.</summary>
    bool ActivateOpenDialog();
}

/// <summary>
/// WPF-Dialoge (<c>ShowDialog</c>) und Windows-Dialoge (Speichern unter, Ordnerwahl) des UI-Threads.
/// Muss auf dem UI-Thread aufgerufen werden.
/// </summary>
public sealed class ModalDialogProbe : IModalDialogProbe
{
    /// <summary>Fensterklasse der Windows-Standarddialoge.</summary>
    private const string Win32DialogClass = "#32770";

    public bool ActivateOpenDialog()
    {
        var modal = ComponentDispatcher.IsThreadModal;
        HWND dialog = default;
        PInvoke.EnumThreadWindows(
            PInvoke.GetCurrentThreadId(),
            (window, _) =>
            {
                if (!PInvoke.IsWindowVisible(window) || !PInvoke.IsWindowEnabled(window))
                {
                    return true;
                }

                if (IsWin32Dialog(window)
                    || (modal && HwndSource.FromHwnd(window)?.RootVisual is Window and not INotHiddenWhileCapturing))
                {
                    dialog = window;
                    return false;
                }

                return true;
            },
            default);

        if (dialog == default)
        {
            return modal;
        }

        PInvoke.SetForegroundWindow(dialog);
        var flash = new FLASHWINFO
        {
            cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<FLASHWINFO>(),
            hwnd = dialog,
            dwFlags = FLASHWINFO_FLAGS.FLASHW_ALL,
            uCount = 4,
        };
        PInvoke.FlashWindowEx(in flash);
        System.Media.SystemSounds.Asterisk.Play();
        return true;
    }

    private static bool IsWin32Dialog(HWND window)
    {
        Span<char> name = stackalloc char[16];
        var length = PInvoke.GetClassName(window, name);
        return name[..length].SequenceEqual(Win32DialogClass);
    }
}
