using GodSaveTheScreen.Capture;
using GodSaveTheScreen.Core.Geometry;
using GodSaveTheScreen.Core.Imaging;

namespace GodSaveTheScreen.App.Capture;

/// <summary>Zeigerbild, auf die Bildfläche beschnitten, und sein Rahmen in Pixeln des aufgenommenen Bildes.</summary>
public sealed record PlacedCursor(PixelBuffer Image, RectD Rect);

/// <summary>
/// Legt den erfassten Mauszeiger auf das aufgenommene Bild (rein, ohne Bildschirm). Nur die Spitze zählt: liegt sie außerhalb
/// des Bildes (bei Freiform: außerhalb des Polygons), entfällt der Zeiger. Ragt das Bild des Zeigers über den Rand, wird es
/// beschnitten, damit die Zeichenfläche nicht über den aufgenommenen Bereich hinauswächst.
/// </summary>
public static class CursorPlacement
{
    /// <param name="cursor">Zeiger in virtuellen Pixeln.</param>
    /// <param name="area">Bereich des aufgenommenen Bildes in virtuellen Pixeln (Ursprung und Größe des Bildes).</param>
    /// <param name="polygon">Freiformbereich in virtuellen Pixeln oder <c>null</c>.</param>
    public static PlacedCursor? Place(CapturedCursor cursor, PixelRect area, IReadOnlyList<PointD>? polygon = null)
    {
        ArgumentNullException.ThrowIfNull(cursor);
        if (area.IsEmpty || !area.Contains(cursor.ScreenX, cursor.ScreenY))
        {
            return null;
        }

        if (polygon is { Count: >= 3 } && !PolygonContains(polygon, cursor.ScreenX + 0.5, cursor.ScreenY + 0.5))
        {
            return null;
        }

        var bounds = new PixelRect(cursor.X, cursor.Y, cursor.Image.Width, cursor.Image.Height);
        var visible = bounds.Intersect(area);
        if (visible.IsEmpty)
        {
            return null;
        }

        var image = visible == bounds ? cursor.Image : cursor.Image.Crop(visible.Offset(-bounds.X, -bounds.Y));
        return new PlacedCursor(image, new RectD(visible.X - area.X, visible.Y - area.Y, visible.Width, visible.Height));
    }

    private static bool PolygonContains(IReadOnlyList<PointD> polygon, double x, double y)
    {
        var inside = false;
        for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
        {
            var a = polygon[i];
            var b = polygon[j];
            if ((a.Y > y) != (b.Y > y) && x < ((b.X - a.X) * (y - a.Y) / (b.Y - a.Y)) + a.X)
            {
                inside = !inside;
            }
        }

        return inside;
    }
}
