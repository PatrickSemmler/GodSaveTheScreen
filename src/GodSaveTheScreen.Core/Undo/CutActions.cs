using System.Collections.Immutable;
using GodSaveTheScreen.Core.Annotations;
using GodSaveTheScreen.Core.Geometry;
using GodSaveTheScreen.Core.Imaging;

namespace GodSaveTheScreen.Core.Undo;

/// <summary>
/// Gemeinsame Grundlage von <see cref="CutAction"/> und <see cref="UncutAction"/>: tauscht Basisbild, Maske, Schnittstapel und
/// Zuschnitt aus und verschiebt Objekte starr um die vorab berechneten Versätze. Hält nur Verweise auf Puffer (das Original wird mit dem
/// Dokument geteilt, es wird nichts kopiert); beim Rückgängigmachen steht der alte Zustand sofort wieder bereit.
/// </summary>
public abstract class BaseReplaceAction : IUndoableAction
{
    private readonly ImageDocument _document;
    private readonly State _old;
    private readonly State _new;
    private readonly IReadOnlyList<(Annotation Annotation, VectorD Delta)> _moves;

    private protected BaseReplaceAction(ImageDocument document, State old, State @new, IReadOnlyList<(Annotation Annotation, VectorD Delta)> moves, string description)
    {
        _document = document;
        _old = old;
        _new = @new;
        _moves = moves;
        Description = description;
    }

    /// <summary>Zustand von Bild, Maske, Stapel und Zuschnitt.</summary>
    private protected sealed record State(PixelBuffer Image, AlphaMask Mask, ImmutableArray<CutOperation> Cuts, PixelBuffer? Original, PixelRect? Crop);

    public string Description { get; }

    /// <summary>Anzahl der Objekte, die durch die Aktion ihre Lage ändern.</summary>
    public int MovedObjectCount => _moves.Count;

    public void Do() => Apply(_new, forward: true);

    public void Undo() => Apply(_old, forward: false);

    public bool TryMerge(IUndoableAction next) => false;

    private void Apply(State state, bool forward)
    {
        foreach (var (annotation, delta) in _moves)
        {
            annotation.Translate(forward ? delta : new VectorD(-delta.X, -delta.Y));
        }

        _document.ReplaceBase(state.Image, state.Mask, state.Cuts, state.Original);
        _document.CropRect = state.Crop;
        _document.UpdateCanvasBounds();
    }

    private protected static State Capture(ImageDocument document) =>
        new(document.BaseImage, document.Mask, document.Cuts, document.OriginalImage, document.CropRect);
}

/// <summary>
/// Entfernt einen Streifen aus dem Bild (Schnitt). Das Basisbild wird durch das zusammengesetzte Bild ersetzt, das Original bleibt
/// daneben im Dokument. Objekte werden nie gelöscht oder verformt, sondern starr verschoben; Maske und Zuschnitt werden mitgeschnitten.
/// </summary>
public sealed class CutAction : BaseReplaceAction
{
    private CutAction(ImageDocument document, State old, State @new, IReadOnlyList<(Annotation, VectorD)> moves, CutOperation operation, string description)
        : base(document, old, @new, moves, description)
    {
        Operation = operation;
    }

    /// <summary>Der Schnitt samt den tatsächlich angewendeten Objektversätzen.</summary>
    public CutOperation Operation { get; }

    /// <summary>Anzahl der Objekte, deren Mitte im Streifen lag und die an die Schnittkante gewandert sind.</summary>
    public int ObjectsMovedToEdge { get; private init; }

    /// <summary>
    /// Berechnet einen Schnitt, ohne das Dokument zu ändern (die Wirkung entsteht erst mit <see cref="IUndoableAction.Do"/>).
    /// </summary>
    /// <exception cref="ArgumentException">Der Streifen liegt nicht im Bild oder das Ergebnis wäre zu klein.</exception>
    /// <exception cref="InvalidOperationException">Der Zuschnitt liegt ganz im Streifen.</exception>
    public static CutAction Create(ImageDocument document, CutOperation operation, string description = "Ausschneiden")
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(operation);
        var image = document.BaseImage;
        if (CutComposer.Validate(operation, image.Width, image.Height) is { } error)
        {
            throw new ArgumentException(error, nameof(operation));
        }

        var size = CutComposer.ResultSize(operation, image.Width, image.Height);
        PixelRect? crop = null;
        if (document.CropRect is { } oldCrop)
        {
            var mapped = CutComposer.MapRect(oldCrop, operation)
                ?? throw new InvalidOperationException("Der Zuschnitt liegt ganz im entfernten Streifen.");
            crop = CropAction.Normalize(new PixelRect(0, 0, size.Width, size.Height), mapped);
        }

        var moves = new List<(Annotation, VectorD)>();
        var shifts = new List<CutObjectShift>();
        var toEdge = 0;
        foreach (var annotation in document.Annotations)
        {
            var delta = CutComposer.ObjectShift(operation, annotation.Bounds.Center);
            if (delta == default)
            {
                continue;
            }

            moves.Add((annotation, delta));
            shifts.Add(new CutObjectShift(annotation.Id, delta.X, delta.Y));
            var c = operation.Axis == CutAxis.Horizontal ? annotation.Bounds.Center.Y : annotation.Bounds.Center.X;
            if (c < operation.End && c >= operation.Start)
            {
                toEdge++;
            }
        }

        var recorded = operation with { ObjectShifts = shifts };
        var newImage = CutComposer.Apply(image, operation);
        var newMask = CutComposer.MapMask(document.Mask, operation);
        var original = document.OriginalImage ?? image;
        var old = Capture(document);
        var next = new State(newImage, newMask, document.Cuts.Add(recorded), original, crop);
        return new CutAction(document, old, next, moves, recorded, description) { ObjectsMovedToEdge = toEdge };
    }
}

/// <summary>
/// Nimmt Schnitte zurück (den letzten oder alle, immer in umgekehrter Reihenfolge): Das Bild wird aus dem Original und dem
/// verbleibenden Stapel neu zusammengesetzt, die Objekte werden zurückgestellt, die Maske zurückgebildet (der Streifen ist wieder voll
/// sichtbar).
/// </summary>
public sealed class UncutAction : BaseReplaceAction
{
    private UncutAction(ImageDocument document, State old, State @new, IReadOnlyList<(Annotation, VectorD)> moves, string description)
        : base(document, old, @new, moves, description)
    {
    }

    /// <summary>Zurücknehmen der letzten <paramref name="count"/> Schnitte (höchstens so viele, wie es gibt).</summary>
    /// <exception cref="InvalidOperationException">Es gibt keinen Schnitt oder das Original fehlt.</exception>
    public static UncutAction Create(ImageDocument document, int count = 1, string description = "Schnitt zurücknehmen")
    {
        ArgumentNullException.ThrowIfNull(document);
        var cuts = document.Cuts;
        if (cuts.IsDefaultOrEmpty || document.OriginalImage is not { } original)
        {
            throw new InvalidOperationException("Es gibt keinen Schnitt zurückzunehmen.");
        }

        count = Math.Clamp(count, 1, cuts.Length);
        var keep = cuts.Length - count;

        // Größe des Bildes vor jedem Schnitt.
        var sizes = new SizeI[cuts.Length + 1];
        sizes[0] = new SizeI(original.Width, original.Height);
        for (var k = 0; k < cuts.Length; k++)
        {
            sizes[k + 1] = CutComposer.ResultSize(cuts[k], sizes[k].Width, sizes[k].Height);
        }

        if (sizes[^1] != new SizeI(document.BaseImage.Width, document.BaseImage.Height))
        {
            throw new InvalidOperationException("Original und Schnitte passen nicht zum Bild.");
        }

        var remaining = cuts.Take(keep).ToImmutableArray();
        var image = keep == 0 ? original : CutComposer.Rebuild(original, remaining);

        var mask = document.Mask;
        PixelRect? crop = document.CropRect;
        var total = new Dictionary<Annotation, VectorD>();
        for (var k = cuts.Length - 1; k >= keep; k--)
        {
            var operation = cuts[k];
            mask = CutComposer.UnmapMask(mask, operation, sizes[k].Width, sizes[k].Height);
            if (crop is { } c)
            {
                crop = CropAction.Normalize(new PixelRect(0, 0, sizes[k].Width, sizes[k].Height), CutComposer.UnmapRect(c, operation));
            }

            var known = operation.ObjectShifts.ToDictionary(s => s.Id);
            foreach (var annotation in document.Annotations)
            {
                total.TryGetValue(annotation, out var moved);
                VectorD delta;
                if (known.TryGetValue(annotation.Id, out var shift))
                {
                    delta = new VectorD(-shift.Dx, -shift.Dy);
                }
                else
                {
                    var center = annotation.Bounds.Center;
                    delta = CutComposer.ObjectUnshiftForNew(operation, new PointD(center.X + moved.X, center.Y + moved.Y));
                }

                total[annotation] = new VectorD(moved.X + delta.X, moved.Y + delta.Y);
            }
        }

        var moves = total.Where(p => p.Value != default).Select(p => (p.Key, p.Value)).ToList();
        var old = Capture(document);
        var next = new State(image, mask, remaining, keep == 0 ? null : original, crop);
        return new UncutAction(document, old, next, moves, description);
    }
}
