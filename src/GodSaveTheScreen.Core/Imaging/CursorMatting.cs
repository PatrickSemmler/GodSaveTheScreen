namespace GodSaveTheScreen.Core.Imaging;

/// <summary>
/// Berechnet aus zwei Zeichnungen desselben Mauszeigers – einmal auf Schwarz, einmal auf Weiß – ein Bild mit Transparenz.
/// Je Kanal gilt <c>weiß − schwarz = 255 · (1 − Alpha)</c>; die Farbe ist <c>schwarz / Alpha</c>. Invertierende Zeiger
/// (Textcursor, Fadenkreuz) zeichnen per XOR und erscheinen auf Weiß dunkler als auf Schwarz; solche Pixel werden
/// undurchsichtig schwarz und bekommen einen weißen Rand von einem Pixel, damit der Zeiger auf jedem Untergrund lesbar bleibt.
/// </summary>
public static class CursorMatting
{
    /// <summary>Ab dieser negativen Differenz (weiß − schwarz, Mittel der Kanäle) gilt ein Pixel als invertierend.</summary>
    public const int InvertThreshold = 48;

    /// <summary>Ergebnis nicht vormultipliziert (BGRA32). Beide Puffer müssen gleich groß sein; ihr Alphakanal wird ignoriert.</summary>
    public static PixelBuffer Compose(PixelBuffer onBlack, PixelBuffer onWhite)
    {
        ArgumentNullException.ThrowIfNull(onBlack);
        ArgumentNullException.ThrowIfNull(onWhite);
        if (onBlack.Width != onWhite.Width || onBlack.Height != onWhite.Height)
        {
            throw new ArgumentException("Die beiden Zeichnungen müssen gleich groß sein.", nameof(onWhite));
        }

        var width = onBlack.Width;
        var height = onBlack.Height;
        var result = new PixelBuffer(width, height);
        var black = onBlack.Pixels;
        var white = onWhite.Pixels;
        var output = result.Pixels;
        var inverted = new bool[width * height];
        var anyInverted = false;

        for (var p = 0; p < width * height; p++)
        {
            var i = p * PixelBuffer.BytesPerPixel;
            var diff = ((white[i] - black[i]) + (white[i + 1] - black[i + 1]) + (white[i + 2] - black[i + 2])) / 3;
            if (diff <= -InvertThreshold)
            {
                inverted[p] = true;
                anyInverted = true;
                output[i + 3] = 255; // Farbe schwarz (0, 0, 0)
                continue;
            }

            var alpha = Math.Clamp(255 - diff, 0, 255);
            if (alpha == 0)
            {
                continue;
            }

            output[i + 3] = (byte)alpha;
            for (var c = 0; c < 3; c++)
            {
                output[i + c] = (byte)Math.Clamp((black[i + c] * 255 + (alpha / 2)) / alpha, 0, 255);
            }
        }

        if (anyInverted)
        {
            AddOutline(output, inverted, width, height);
        }

        return result;
    }

    /// <summary>Weißer Rand (1 px, auch diagonal) um die invertierenden Pixel, soweit dort noch nichts gezeichnet ist.</summary>
    private static void AddOutline(byte[] output, bool[] inverted, int width, int height)
    {
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var p = (y * width) + x;
                var i = p * PixelBuffer.BytesPerPixel;
                if (inverted[p] || output[i + 3] != 0 || !HasInvertedNeighbour(inverted, width, height, x, y))
                {
                    continue;
                }

                output[i] = 255;
                output[i + 1] = 255;
                output[i + 2] = 255;
                output[i + 3] = 255;
            }
        }
    }

    private static bool HasInvertedNeighbour(bool[] inverted, int width, int height, int x, int y)
    {
        for (var dy = -1; dy <= 1; dy++)
        {
            for (var dx = -1; dx <= 1; dx++)
            {
                var nx = x + dx;
                var ny = y + dy;
                if ((dx != 0 || dy != 0) && nx >= 0 && ny >= 0 && nx < width && ny < height && inverted[(ny * width) + nx])
                {
                    return true;
                }
            }
        }

        return false;
    }
}
