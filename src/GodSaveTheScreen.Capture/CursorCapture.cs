using System.ComponentModel;
using System.Runtime.InteropServices;
using GodSaveTheScreen.Core.Imaging;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace GodSaveTheScreen.Capture;

/// <summary>
/// Mauszeiger zum Zeitpunkt der Aufnahme als Bild mit Transparenz. <see cref="X"/>/<see cref="Y"/> ist die linke obere Ecke
/// des Bildes in virtuellen Pixeln, <see cref="HotspotX"/>/<see cref="HotspotY"/> die Spitze innerhalb des Bildes.
/// </summary>
public sealed record CapturedCursor(PixelBuffer Image, int X, int Y, int HotspotX, int HotspotY)
{
    /// <summary>Position der Zeigerspitze in virtuellen Pixeln.</summary>
    public int ScreenX => X + HotspotX;

    public int ScreenY => Y + HotspotY;
}

/// <summary>
/// Erfasst den Mauszeiger mit Transparenz: Der Zeiger wird zweimal mit <c>DrawIconEx</c> gezeichnet (auf Schwarz und auf Weiß),
/// <see cref="CursorMatting"/> rechnet daraus Farbe und Alpha. Das Bild hat einen transparenten Rand von einem Pixel für die
/// Umrandung invertierender Zeiger. Animierte Zeiger erscheinen als Einzelbild 0.
/// </summary>
public static class CursorCapture
{
    private const int Margin = 1;

    /// <summary>Aktueller Mauszeiger; <c>null</c>, wenn er ausgeblendet ist oder sich nicht erfassen lässt.</summary>
    public static unsafe CapturedCursor? CaptureCurrent()
    {
        var info = new CURSORINFO { cbSize = (uint)sizeof(CURSORINFO) };
        if (!PInvoke.GetCursorInfo(ref info) || (info.flags & CURSORINFO_FLAGS.CURSOR_SHOWING) == 0 || info.hCursor.IsNull)
        {
            return null;
        }

        return Render((nint)info.hCursor.Value, info.ptScreenPos.X, info.ptScreenPos.Y);
    }

    /// <summary>Zeichnet den Zeiger <paramref name="cursorHandle"/> (HCURSOR) mit der Spitze bei (<paramref name="screenX"/>, <paramref name="screenY"/>).</summary>
    public static unsafe CapturedCursor? Render(nint cursorHandle, int screenX, int screenY)
    {
        var icon = new HICON(cursorHandle);
        using var iconHandle = new BorrowedHandle(cursorHandle);
        if (icon.IsNull || !PInvoke.GetIconInfo(iconHandle, out var iconInfo))
        {
            return null;
        }

        try
        {
            var source = iconInfo.hbmColor.IsNull ? iconInfo.hbmMask : iconInfo.hbmColor;
            BITMAP bitmapInfo = default;
            if (PInvoke.GetObject(source, sizeof(BITMAP), &bitmapInfo) == 0)
            {
                return null;
            }

            var width = bitmapInfo.bmWidth;
            var height = iconInfo.hbmColor.IsNull ? bitmapInfo.bmHeight / 2 : bitmapInfo.bmHeight; // Schwarzweißzeiger: AND- und XOR-Maske übereinander
            if (width <= 0 || height <= 0 || width > 1024 || height > 1024)
            {
                return null;
            }

            var size = (Width: width + (2 * Margin), Height: height + (2 * Margin));
            var (onBlack, onWhite) = DrawTwice(icon, size.Width, size.Height);
            var image = CursorMatting.Compose(onBlack, onWhite);
            if (!HasVisiblePixel(image))
            {
                return null;
            }

            var hotspotX = (int)iconInfo.xHotspot + Margin;
            var hotspotY = (int)iconInfo.yHotspot + Margin;
            return new CapturedCursor(image, screenX - hotspotX, screenY - hotspotY, hotspotX, hotspotY);
        }
        finally
        {
            if (!iconInfo.hbmColor.IsNull)
            {
                PInvoke.DeleteObject(iconInfo.hbmColor);
            }

            if (!iconInfo.hbmMask.IsNull)
            {
                PInvoke.DeleteObject(iconInfo.hbmMask);
            }
        }
    }

    private static (PixelBuffer OnBlack, PixelBuffer OnWhite) DrawTwice(HICON icon, int width, int height)
    {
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

            return (Draw(memDc, bitmap, icon, width, height, ROP_CODE.BLACKNESS), Draw(memDc, bitmap, icon, width, height, ROP_CODE.WHITENESS));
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
    }

    private static PixelBuffer Draw(HDC memDc, HBITMAP bitmap, HICON icon, int width, int height, ROP_CODE background)
    {
        var buffer = new PixelBuffer(width, height);
        var previous = PInvoke.SelectObject(memDc, bitmap);
        try
        {
            PInvoke.PatBlt(memDc, 0, 0, width, height, background);
            if (!PInvoke.DrawIconEx(memDc, Margin, Margin, icon, 0, 0, 0, HBRUSH.Null, DI_FLAGS.DI_NORMAL))
            {
                throw new Win32Exception();
            }
        }
        finally
        {
            PInvoke.SelectObject(memDc, previous);
        }

        ScreenCaptureService.ReadPixels(memDc, bitmap, buffer);
        return buffer;
    }

    private static bool HasVisiblePixel(PixelBuffer image)
    {
        var data = image.Pixels;
        for (var i = 3; i < data.Length; i += PixelBuffer.BytesPerPixel)
        {
            if (data[i] != 0)
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>Leiht ein Zeigerhandle für Aufrufe, die ein <see cref="SafeHandle"/> verlangen; gibt es nie frei (es gehört dem System).</summary>
internal sealed class BorrowedHandle : SafeHandle
{
    public BorrowedHandle(nint handle)
        : base(0, ownsHandle: false) => SetHandle(handle);

    public override bool IsInvalid => handle == 0;

    protected override bool ReleaseHandle() => true;
}
