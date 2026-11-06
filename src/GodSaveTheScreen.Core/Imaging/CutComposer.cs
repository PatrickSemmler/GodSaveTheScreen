using GodSaveTheScreen.Core.Geometry;

namespace GodSaveTheScreen.Core.Imaging;

/// <summary>
/// Setzt ein Bild nach einem Schnitt (<see cref="CutOperation"/>) neu zusammen und bildet Maske, Zuschnitt und Objektlagen auf das
/// neue Bild ab. Rein, ohne WPF. Inhalte außerhalb des Streifens bleiben (bis auf den Bereich der Kantenzacken) pixelgleich.
/// </summary>
/// <remarks>
/// Je Spalte (bzw. Zeile) gibt es eine Naht: Der vordere Teil zeigt die Quellzeilen bis zur Nahtlage <c>Start + d₁</c>, der hintere ab
/// <c>Start + Lücke + d₂</c> (Zielkoordinate; Quellzeile = Zielzeile + Länge − Lücke). Ohne Lücke gilt <c>d₁ = d₂</c>, die Teile greifen
/// nahtlos ineinander. Die Kante wird über den Alphakanal um 1 Pixel geglättet.
/// </remarks>
public static class CutComposer
{
    /// <summary>Kleinste Kantenlänge des Ergebnisses.</summary>
    public const int MinResultSize = 16;

    /// <summary>Prüft den Schnitt gegen die Bildgröße; <c>null</c> = in Ordnung, sonst der Grund.</summary>
    public static string? Validate(CutOperation operation, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(operation);
        var along = AlongLength(operation.Axis, width, height);
        if (operation.Length < 1 || operation.Start < 0 || operation.End > along)
        {
            return "Der Streifen liegt nicht im Bild.";
        }

        return along - operation.Length + operation.Gap < MinResultSize ? "Das Bild würde zu klein." : null;
    }

    /// <summary>Größe des Bildes nach dem Schnitt.</summary>
    public static SizeI ResultSize(CutOperation operation, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(operation);
        var along = AlongLength(operation.Axis, width, height) - operation.Length + operation.Gap;
        return operation.Axis == CutAxis.Horizontal ? new SizeI(width, along) : new SizeI(along, height);
    }

    /// <summary>Wendet den Schnitt an (neuer Puffer).</summary>
    public static PixelBuffer Apply(PixelBuffer source, CutOperation operation)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(operation);
        if (Validate(operation, source.Width, source.Height) is { } error)
        {
            throw new ArgumentException(error, nameof(operation));
        }

        var size = ResultSize(operation, source.Width, source.Height);
        var result = new PixelBuffer(size.Width, size.Height);
        Compose(source.Pixels, source.Width, source.Height, source.Stride, PixelBuffer.BytesPerPixel, operation, result.Pixels, result.Stride);
        return result;
    }

    /// <summary>Setzt das Bild aus dem Original und den Schnitten (in der Reihenfolge des Stapels) neu zusammen.</summary>
    public static PixelBuffer Rebuild(PixelBuffer original, IEnumerable<CutOperation> operations)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(operations);
        var image = original;
        foreach (var operation in operations)
        {
            image = Apply(image, operation);
        }

        return image;
    }

    /// <summary>Bildet die Transparenzmaske auf das Bild nach dem Schnitt ab (Maske liegt immer in den Koordinaten des aktuellen Bildes).</summary>
    public static AlphaMask MapMask(AlphaMask mask, CutOperation operation)
    {
        ArgumentNullException.ThrowIfNull(mask);
        ArgumentNullException.ThrowIfNull(operation);
        if (Validate(operation, mask.Width, mask.Height) is { } error)
        {
            throw new ArgumentException(error, nameof(operation));
        }

        var size = ResultSize(operation, mask.Width, mask.Height);
        var result = new AlphaMask(size.Width, size.Height);
        Compose(mask.Values, mask.Width, mask.Height, mask.Width, 1, operation, result.Values, size.Width);
        return result;
    }

    /// <summary>
    /// Macht <see cref="MapMask"/> rückgängig: Die Maske für das Bild vor dem Schnitt (<paramref name="width"/> × <paramref name="height"/>).
    /// Der zuvor entfernte Streifen ist wieder voll sichtbar; alles andere kommt aus der Maske nach dem Schnitt.
    /// </summary>
    public static AlphaMask UnmapMask(AlphaMask mask, CutOperation operation, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(mask);
        ArgumentNullException.ThrowIfNull(operation);
        var expected = ResultSize(operation, width, height);
        if (mask.Width != expected.Width || mask.Height != expected.Height)
        {
            throw new ArgumentException("Die Maske passt nicht zum Schnitt.", nameof(mask));
        }

        var result = new AlphaMask(width, height);
        var horizontal = operation.Axis == CutAxis.Horizontal;
        var along = AlongLength(operation.Axis, width, height);
        var cross = horizontal ? width : height;
        for (var s = 0; s < along; s++)
        {
            int from;
            if (s < operation.Start)
            {
                from = s;
            }
            else if (s >= operation.End)
            {
                from = s - operation.Length + operation.Gap;
            }
            else
            {
                continue; // Streifen: bleibt sichtbar
            }

            if (horizontal)
            {
                Buffer.BlockCopy(mask.Values, from * mask.Width, result.Values, s * width, cross);
            }
            else
            {
                for (var y = 0; y < cross; y++)
                {
                    result.Values[(y * width) + s] = mask.Values[(y * mask.Width) + from];
                }
            }
        }

        return result;
    }

    /// <summary>
    /// Bildet einen Zuschnitt (Pixel des Bildes vor dem Schnitt) auf das Bild nach dem Schnitt ab. <c>null</c>, wenn er ganz im
    /// entfernten Streifen liegt (der Schnitt wäre abzulehnen) oder leer wird.
    /// </summary>
    public static PixelRect? MapRect(PixelRect rect, CutOperation operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        var horizontal = operation.Axis == CutAxis.Horizontal;
        var a0 = horizontal ? rect.Y : rect.X;
        var a1 = horizontal ? rect.Bottom : rect.Right;
        if (a0 >= operation.Start && a1 <= operation.End)
        {
            return null;
        }

        var start = a0 <= operation.Start ? a0 : a0 >= operation.End ? a0 - operation.Length + operation.Gap : operation.Start + operation.Gap;
        var end = a1 <= operation.Start ? a1 : a1 >= operation.End ? a1 - operation.Length + operation.Gap : operation.Start;
        if (end <= start)
        {
            return null;
        }

        return horizontal ? new PixelRect(rect.X, start, rect.Width, end - start) : new PixelRect(start, rect.Y, end - start, rect.Height);
    }

    /// <summary>
    /// Gegenstück zu <see cref="MapRect"/> für die Rücknahme: einen Zuschnitt des Bildes nach dem Schnitt zurück in das Bild davor. Liegt
    /// eine Kante in der Lücke, rückt sie an den Rand des wiederhergestellten Streifens; <c>null</c>, wenn nichts übrig bleibt.
    /// </summary>
    public static PixelRect? UnmapRect(PixelRect rect, CutOperation operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        var horizontal = operation.Axis == CutAxis.Horizontal;
        var a0 = horizontal ? rect.Y : rect.X;
        var a1 = horizontal ? rect.Bottom : rect.Right;
        var gapEnd = operation.Start + operation.Gap;
        var shift = operation.Length - operation.Gap;
        var start = a0 <= operation.Start ? a0 : a0 >= gapEnd ? a0 + shift : operation.End;
        var end = a1 <= operation.Start ? a1 : a1 >= gapEnd ? a1 + shift : operation.Start;
        if (end <= start)
        {
            return null;
        }

        return horizontal ? new PixelRect(rect.X, start, rect.Width, end - start) : new PixelRect(start, rect.Y, end - start, rect.Height);
    }

    /// <summary>
    /// Versatz eines Objekts durch den Schnitt, nach der Lage seiner Mitte: davor 0, dahinter um <c>Länge − Lücke</c> zurück, im
    /// Streifen an die Schnittkante (Mitte auf <c>Start</c>).
    /// </summary>
    public static VectorD ObjectShift(CutOperation operation, PointD center)
    {
        ArgumentNullException.ThrowIfNull(operation);
        var horizontal = operation.Axis == CutAxis.Horizontal;
        var c = horizontal ? center.Y : center.X;
        var d = c < operation.Start ? 0 : c >= operation.End ? -(double)(operation.Length - operation.Gap) : operation.Start - c;
        return horizontal ? new VectorD(0, d) : new VectorD(d, 0);
    }

    /// <summary>
    /// Versatz bei der Rücknahme für ein Objekt, das der Schnitt nicht kannte (später angelegt): liegt die Mitte hinter der Kante
    /// (Bild nach dem Schnitt), rückt es um <c>Länge − Lücke</c> mit.
    /// </summary>
    public static VectorD ObjectUnshiftForNew(CutOperation operation, PointD center)
    {
        ArgumentNullException.ThrowIfNull(operation);
        var horizontal = operation.Axis == CutAxis.Horizontal;
        var c = horizontal ? center.Y : center.X;
        var d = c >= operation.Start + (operation.Gap / 2.0) ? operation.Length - operation.Gap : 0;
        return horizontal ? new VectorD(0, d) : new VectorD(d, 0);
    }

    private static int AlongLength(CutAxis axis, int width, int height) => axis == CutAxis.Horizontal ? height : width;

    /// <summary>
    /// Gemeinsame Rechnung für Bild (<paramref name="bpp"/> = 4, BGRA nicht vormultipliziert) und Maske (1 Byte je Pixel).
    /// </summary>
    private static void Compose(byte[] source, int width, int height, int srcStride, int bpp, CutOperation op, byte[] target, int dstStride)
    {
        var horizontal = op.Axis == CutAxis.Horizontal;
        var along = AlongLength(op.Axis, width, height);
        var cross = horizontal ? width : height;
        var strip = op.Length;
        var gap = op.Gap;
        var newAlong = along - strip + gap;

        var topOffsets = CutEdgeProfile.Offsets(op.Style, strip, cross, 0);
        var bottomOffsets = gap == 0 ? topOffsets : CutEdgeProfile.Offsets(op.Style, strip, cross, 1);
        var topEnd = new double[cross];
        var bottomStart = new double[cross];
        var pureTop = new int[cross]; // Zeilen davor: nur der vordere Teil, Pixel unverändert
        var pureBottom = new int[cross]; // Zeilen ab hier: nur der hintere Teil, Pixel unverändert
        for (var i = 0; i < cross; i++)
        {
            topEnd[i] = op.Start + topOffsets[i];
            bottomStart[i] = op.Start + gap + bottomOffsets[i];
            pureTop[i] = (int)Math.Clamp(Math.Floor(Math.Min(topEnd[i], bottomStart[i])), 0, newAlong);
            pureBottom[i] = (int)Math.Clamp(Math.Ceiling(Math.Max(topEnd[i], bottomStart[i])), 0, newAlong);
        }

        var outer = horizontal ? newAlong : cross;
        var inner = horizontal ? cross : newAlong;
        for (var o = 0; o < outer; o++)
        {
            for (var n = 0; n < inner; n++)
            {
                var i = horizontal ? n : o; // Querposition
                var y = horizontal ? o : n; // Zielposition in Achsrichtung
                var dst = horizontal ? (y * dstStride) + (i * bpp) : (i * dstStride) + (y * bpp);

                double weightTop;
                double weightBottom;
                if (y < pureTop[i])
                {
                    weightTop = 1;
                    weightBottom = 0;
                }
                else if (y >= pureBottom[i])
                {
                    weightTop = 0;
                    weightBottom = 1;
                }
                else
                {
                    weightTop = Math.Clamp(topEnd[i] - y, 0, 1);
                    weightBottom = Math.Clamp(y + 1 - bottomStart[i], 0, 1);
                    var sum = weightTop + weightBottom;
                    if (sum > 1)
                    {
                        weightTop /= sum;
                        weightBottom /= sum;
                    }
                }

                var bottomSource = y + strip - gap;
                if (y >= along)
                {
                    weightTop = 0;
                }

                if (bottomSource < 0 || bottomSource >= along)
                {
                    weightBottom = 0;
                }

                if (weightTop <= 0 && weightBottom <= 0)
                {
                    continue; // Lücke: Bild bleibt transparent (0), Maske bleibt 255
                }

                var topOffset = horizontal ? (y * srcStride) + (i * bpp) : (i * srcStride) + (y * bpp);
                var bottomOffset = horizontal ? (bottomSource * srcStride) + (i * bpp) : (i * srcStride) + (bottomSource * bpp);
                if (bpp == 1)
                {
                    target[dst] = BlendMask(source, topOffset, bottomOffset, weightTop, weightBottom);
                }
                else if (weightTop >= 1)
                {
                    Buffer.BlockCopy(source, topOffset, target, dst, bpp);
                }
                else if (weightBottom >= 1)
                {
                    Buffer.BlockCopy(source, bottomOffset, target, dst, bpp);
                }
                else
                {
                    BlendPixel(source, topOffset, bottomOffset, weightTop, weightBottom, target, dst);
                }
            }
        }
    }

    private static byte BlendMask(byte[] source, int topOffset, int bottomOffset, double weightTop, double weightBottom)
    {
        var sum = weightTop + weightBottom;
        var top = weightTop > 0 ? source[topOffset] * weightTop : 0;
        var bottom = weightBottom > 0 ? source[bottomOffset] * weightBottom : 0;
        return (byte)Math.Clamp(Math.Round((top + bottom) / sum), 0, 255);
    }

    /// <summary>Mischt zwei Pixel mit ihren Gewichten (Alpha-gewichtet, Ergebnis nicht vormultipliziert).</summary>
    private static void BlendPixel(byte[] source, int topOffset, int bottomOffset, double weightTop, double weightBottom, byte[] target, int dst)
    {
        var alphaTop = weightTop > 0 ? source[topOffset + 3] * weightTop : 0;
        var alphaBottom = weightBottom > 0 ? source[bottomOffset + 3] * weightBottom : 0;
        var alpha = alphaTop + alphaBottom;
        if (alpha <= 0)
        {
            target[dst] = target[dst + 1] = target[dst + 2] = target[dst + 3] = 0;
            return;
        }

        for (var c = 0; c < 3; c++)
        {
            var top = alphaTop > 0 ? source[topOffset + c] * alphaTop : 0;
            var bottom = alphaBottom > 0 ? source[bottomOffset + c] * alphaBottom : 0;
            target[dst + c] = (byte)Math.Clamp(Math.Round((top + bottom) / alpha), 0, 255);
        }

        target[dst + 3] = (byte)Math.Clamp(Math.Round(alpha), 0, 255);
    }
}
