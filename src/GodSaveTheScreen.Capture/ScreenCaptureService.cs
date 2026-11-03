using System.ComponentModel;
using GodSaveTheScreen.Core.Geometry;
using GodSaveTheScreen.Core.Imaging;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace GodSaveTheScreen.Capture;

public sealed class ScreenCaptureService : IScreenCaptureService
{
    private readonly IMonitorService _monitors;
    private readonly IWindowEnumerator _windows;

    public ScreenCaptureService(IMonitorService monitors, IWindowEnumerator windows)
    {
        _monitors = monitors;
        _windows = windows;
    }

    public ScreenSnapshot CaptureVirtualScreen(bool includeCursor = false)
    {
        var left = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_XVIRTUALSCREEN);
        var top = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_YVIRTUALSCREEN);
        var width = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXVIRTUALSCREEN);
        var height = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CYVIRTUALSCREEN);
        if (width <= 0 || height <= 0)
        {
            throw new InvalidOperationException("Die Größe des virtuellen Desktops konnte nicht ermittelt werden.");
        }

        // Fensterliste zum selben Zeitpunkt wie das Abbild.
        var windows = _windows.GetTopLevelWindows();
        var buffer = Grab(left, top, width, height);
        // Der Zeiger gehört nicht ins Bild, sondern wird als eigenes Objekt eingefügt (siehe CursorPlacement).
        var cursor = includeCursor ? TryCaptureCursor() : null;
        return new ScreenSnapshot(buffer, left, top, _monitors.GetMonitors(), windows, cursor);
    }

    public PixelBuffer CaptureRegion(PixelRect region)
    {
        if (region.Width <= 0 || region.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(region), "Der Bereich ist leer.");
        }

        return Grab(region.X, region.Y, region.Width, region.Height);
    }

    private static CapturedCursor? TryCaptureCursor()
    {
        try
        {
            return CursorCapture.CaptureCurrent();
        }
        catch (Win32Exception)
        {
            return null; // Ein Zeiger, der sich nicht erfassen lässt, darf die Aufnahme nicht verhindern.
        }
    }

    /// <summary>Kopiert ein Rechteck des virtuellen Desktops (gemeinsamer GDI-Teil von Snapshot und Bereichsaufnahme).</summary>
    private static PixelBuffer Grab(int left, int top, int width, int height)
    {
        var buffer = new PixelBuffer(width, height);
        var screenDc = PInvoke.GetDC(HWND.Null);
        if (screenDc.IsNull)
        {
            throw new Win32Exception();
        }

        HDC memDc = default;
        HBITMAP bitmap = default;
        try
        {
            memDc = PInvoke.CreateCompatibleDC(screenDc);
            bitmap = PInvoke.CreateCompatibleBitmap(screenDc, width, height);
            if (memDc.IsNull || bitmap.IsNull)
            {
                throw new Win32Exception();
            }

            var previous = PInvoke.SelectObject(memDc, bitmap);
            try
            {
                if (!PInvoke.BitBlt(memDc, 0, 0, width, height, screenDc, left, top, ROP_CODE.SRCCOPY | ROP_CODE.CAPTUREBLT))
                {
                    throw new Win32Exception();
                }
            }
            finally
            {
                PInvoke.SelectObject(memDc, previous);
            }

            ReadPixels(memDc, bitmap, buffer);
        }
        finally
        {
            if (!bitmap.IsNull)
            {
                PInvoke.DeleteObject(bitmap);
            }

            if (!memDc.IsNull)
            {
                PInvoke.DeleteDC(memDc);
            }

            _ = PInvoke.ReleaseDC(HWND.Null, screenDc);
        }

        return buffer;
    }

    internal static unsafe void ReadPixels(HDC dc, HBITMAP bitmap, PixelBuffer buffer)
    {
        var info = new BITMAPINFO();
        info.bmiHeader.biSize = (uint)sizeof(BITMAPINFOHEADER);
        info.bmiHeader.biWidth = buffer.Width;
        info.bmiHeader.biHeight = -buffer.Height; // Top-Down
        info.bmiHeader.biPlanes = 1;
        info.bmiHeader.biBitCount = 32;
        info.bmiHeader.biCompression = 0; // BI_RGB

        fixed (byte* pixels = buffer.Pixels)
        {
            var lines = PInvoke.GetDIBits(dc, bitmap, 0, (uint)buffer.Height, pixels, &info, DIB_USAGE.DIB_RGB_COLORS);
            if (lines == 0)
            {
                throw new Win32Exception();
            }
        }

        // GDI liefert Alpha = 0; das Bild ist undurchsichtig.
        var data = buffer.Pixels;
        for (var i = 3; i < data.Length; i += PixelBuffer.BytesPerPixel)
        {
            data[i] = 255;
        }
    }
}
