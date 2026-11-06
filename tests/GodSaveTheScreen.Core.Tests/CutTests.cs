using System.Collections.Immutable;
using System.Diagnostics;
using System.Text.Json;
using GodSaveTheScreen.Core.Annotations;
using GodSaveTheScreen.Core.Geometry;
using GodSaveTheScreen.Core.Imaging;
using GodSaveTheScreen.Core.Project;
using GodSaveTheScreen.Core.Settings;
using GodSaveTheScreen.Core.Undo;

namespace GodSaveTheScreen.Core.Tests;

internal static class CutSamples
{
    /// <summary>Jedes Pixel hat eine eigene, aus der Lage berechnete Farbe; voll deckend.</summary>
    public static PixelBuffer Pattern(int width, int height)
    {
        var image = new PixelBuffer(width, height);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var i = (y * image.Stride) + (x * PixelBuffer.BytesPerPixel);
                image.Pixels[i] = (byte)(x * 7 % 251);
                image.Pixels[i + 1] = (byte)(y * 13 % 251);
                image.Pixels[i + 2] = (byte)(((x * 3) + (y * 5)) % 251);
                image.Pixels[i + 3] = 255;
            }
        }

        return image;
    }

    public static byte[] Pixel(PixelBuffer image, int x, int y)
    {
        var i = (y * image.Stride) + (x * PixelBuffer.BytesPerPixel);
        return image.Pixels.AsSpan(i, PixelBuffer.BytesPerPixel).ToArray();
    }

    public static CutOperation Op(CutAxis axis, int start, int length, CutEdgeStyle edge = CutEdgeStyle.Straight, int gap = 0, int toothWidth = 10, int toothHeight = 4, int seed = 1) =>
        new(new CutStyle { Axis = axis, Edge = edge, Gap = gap, ToothWidth = toothWidth, ToothHeight = toothHeight, Seed = seed }, start, length);
}

public sealed class CutComposerTests
{
    private static readonly PixelBuffer Source = CutSamples.Pattern(40, 100);

    [Fact]
    public void GeradeWaagerecht_GroesseUndInhaltAusserhalbPixelgleich()
    {
        var result = CutComposer.Apply(Source, CutSamples.Op(CutAxis.Horizontal, 30, 20));

        result.Width.ShouldBe(40);
        result.Height.ShouldBe(80);
        for (var x = 0; x < 40; x += 7)
        {
            CutSamples.Pixel(result, x, 29).ShouldBe(CutSamples.Pixel(Source, x, 29));
            CutSamples.Pixel(result, x, 30).ShouldBe(CutSamples.Pixel(Source, x, 50));
            CutSamples.Pixel(result, x, 79).ShouldBe(CutSamples.Pixel(Source, x, 99));
        }

        result.Pixels.AsSpan(0, 30 * result.Stride).SequenceEqual(Source.Pixels.AsSpan(0, 30 * Source.Stride)).ShouldBeTrue();
        result.Pixels.AsSpan(30 * result.Stride, 50 * result.Stride).SequenceEqual(Source.Pixels.AsSpan(50 * Source.Stride, 50 * Source.Stride)).ShouldBeTrue();
    }

    [Fact]
    public void GeradeSenkrecht_GroesseUndInhaltAusserhalbPixelgleich()
    {
        var result = CutComposer.Apply(Source, CutSamples.Op(CutAxis.Vertical, 10, 12));

        result.Width.ShouldBe(28);
        result.Height.ShouldBe(100);
        for (var y = 0; y < 100; y += 9)
        {
            CutSamples.Pixel(result, 9, y).ShouldBe(CutSamples.Pixel(Source, 9, y));
            CutSamples.Pixel(result, 10, y).ShouldBe(CutSamples.Pixel(Source, 22, y));
            CutSamples.Pixel(result, 27, y).ShouldBe(CutSamples.Pixel(Source, 39, y));
        }
    }

    [Fact]
    public void Luecke_IstTransparentUndVergroessertDasBild()
    {
        var result = CutComposer.Apply(Source, CutSamples.Op(CutAxis.Horizontal, 30, 20, gap: 6));

        result.Height.ShouldBe(86);
        for (var y = 30; y < 36; y++)
        {
            CutSamples.Pixel(result, 5, y).ShouldBe([0, 0, 0, 0]);
        }

        CutSamples.Pixel(result, 5, 29).ShouldBe(CutSamples.Pixel(Source, 5, 29));
        CutSamples.Pixel(result, 5, 36).ShouldBe(CutSamples.Pixel(Source, 5, 50));
    }

    [Theory]
    [InlineData(CutAxis.Horizontal, CutEdgeStyle.Torn)]
    [InlineData(CutAxis.Horizontal, CutEdgeStyle.Sawtooth)]
    [InlineData(CutAxis.Horizontal, CutEdgeStyle.Wave)]
    [InlineData(CutAxis.Vertical, CutEdgeStyle.Torn)]
    [InlineData(CutAxis.Vertical, CutEdgeStyle.Sawtooth)]
    [InlineData(CutAxis.Vertical, CutEdgeStyle.Wave)]
    public void OhneLuecke_GreifenDieTeileNahtlosInEinanderUndBleibenDeckend(CutAxis axis, CutEdgeStyle edge)
    {
        var source = CutSamples.Pattern(120, 120);
        var result = CutComposer.Apply(source, CutSamples.Op(axis, 40, 30, edge, gap: 0, toothWidth: 12, toothHeight: 8));

        var expected = axis == CutAxis.Horizontal ? new SizeI(120, 90) : new SizeI(90, 120);
        (result.Width, result.Height).ShouldBe((expected.Width, expected.Height));
        for (var i = 3; i < result.Pixels.Length; i += 4)
        {
            result.Pixels[i].ShouldBe((byte)255, $"Pixel {(i - 3) / 4} ist nicht deckend");
        }
    }

    [Theory]
    [InlineData(CutEdgeStyle.Torn)]
    [InlineData(CutEdgeStyle.Sawtooth)]
    [InlineData(CutEdgeStyle.Wave)]
    public void MitKantenmuster_BleibtInhaltAusserhalbDerZackenPixelgleich(CutEdgeStyle edge)
    {
        const int Start = 50, Length = 30, Tooth = 8;
        var source = CutSamples.Pattern(100, 160);
        var result = CutComposer.Apply(source, CutSamples.Op(CutAxis.Horizontal, Start, Length, edge, gap: 5, toothHeight: Tooth));

        for (var y = 0; y < Start - Tooth - 1; y += 3)
        {
            CutSamples.Pixel(result, 17, y).ShouldBe(CutSamples.Pixel(source, 17, y));
        }

        for (var y = Start + 5 + Tooth + 1; y < result.Height; y += 3)
        {
            CutSamples.Pixel(result, 17, y).ShouldBe(CutSamples.Pixel(source, 17, y + Length - 5));
        }
    }

    [Fact]
    public void GleicheSeedsGebenGleicheBilder_AndereSeedsAndere()
    {
        var source = CutSamples.Pattern(120, 100);
        var a = CutComposer.Apply(source, CutSamples.Op(CutAxis.Horizontal, 30, 30, CutEdgeStyle.Torn, gap: 4, seed: 5));
        var b = CutComposer.Apply(source, CutSamples.Op(CutAxis.Horizontal, 30, 30, CutEdgeStyle.Torn, gap: 4, seed: 5));
        var c = CutComposer.Apply(source, CutSamples.Op(CutAxis.Horizontal, 30, 30, CutEdgeStyle.Torn, gap: 4, seed: 6));

        a.Pixels.AsSpan().SequenceEqual(b.Pixels).ShouldBeTrue();
        a.Pixels.AsSpan().SequenceEqual(c.Pixels).ShouldBeFalse();
    }

    [Theory]
    [InlineData(CutEdgeStyle.Torn)]
    [InlineData(CutEdgeStyle.Sawtooth)]
    [InlineData(CutEdgeStyle.Wave)]
    public void Kantenversatz_IstBegrenztAufDieHalbeStreifenbreite(CutEdgeStyle edge)
    {
        var style = new CutStyle { Edge = edge, ToothHeight = 400, ToothWidth = 9, Seed = 3 };
        foreach (var length in new[] { 2, 7, 30 })
        {
            var limit = length / 2.0;
            foreach (var side in new[] { 0, 1 })
            {
                CutEdgeProfile.Offsets(style, length, 500, side).ShouldAllBe(o => Math.Abs(o) <= limit + 1e-9);
            }
        }
    }

    [Fact]
    public void GeradeKante_HatKeinenVersatz()
    {
        CutEdgeProfile.Offsets(new CutStyle { Edge = CutEdgeStyle.Straight, ToothHeight = 50 }, 100, 40, 0).ShouldAllBe(o => o == 0);
    }

    [Fact]
    public void Pruefung_LehntUngueltigeSchnitteAb()
    {
        CutComposer.Validate(CutSamples.Op(CutAxis.Horizontal, 30, 20), 40, 100).ShouldBeNull();
        CutComposer.Validate(CutSamples.Op(CutAxis.Horizontal, 90, 20), 40, 100).ShouldNotBeNull(); // ragt hinaus
        CutComposer.Validate(CutSamples.Op(CutAxis.Horizontal, -1, 20), 40, 100).ShouldNotBeNull();
        CutComposer.Validate(CutSamples.Op(CutAxis.Horizontal, 10, 0), 40, 100).ShouldNotBeNull();
        CutComposer.Validate(CutSamples.Op(CutAxis.Horizontal, 0, 90), 40, 100).ShouldNotBeNull(); // nur 10 px blieben
        CutComposer.Validate(CutSamples.Op(CutAxis.Horizontal, 0, 84), 40, 100).ShouldBeNull(); // genau 16 px
        CutComposer.Validate(CutSamples.Op(CutAxis.Horizontal, 0, 90, gap: 6), 40, 100).ShouldBeNull();
        Should.Throw<ArgumentException>(() => CutComposer.Apply(Source, CutSamples.Op(CutAxis.Horizontal, 0, 95)));
    }

    [Fact]
    public void Schnitt_AmBildrand_FunktioniertMitKantenmuster()
    {
        var top = CutComposer.Apply(Source, CutSamples.Op(CutAxis.Horizontal, 0, 40, CutEdgeStyle.Torn, gap: 3, toothHeight: 12));
        var bottom = CutComposer.Apply(Source, CutSamples.Op(CutAxis.Horizontal, 60, 40, CutEdgeStyle.Wave, gap: 3, toothHeight: 12));

        top.Height.ShouldBe(63);
        bottom.Height.ShouldBe(63);
    }

    [Fact]
    public void Rebuild_SetztDenStapelDerSchnitteInReihenfolgeZusammen()
    {
        var first = CutSamples.Op(CutAxis.Horizontal, 20, 10, CutEdgeStyle.Wave, gap: 2);
        var second = CutSamples.Op(CutAxis.Vertical, 5, 8, CutEdgeStyle.Torn, gap: 1);

        var step = CutComposer.Apply(CutComposer.Apply(Source, first), second);
        var rebuilt = CutComposer.Rebuild(Source, [first, second]);

        rebuilt.Pixels.AsSpan().SequenceEqual(step.Pixels).ShouldBeTrue();
        CutComposer.Rebuild(Source, []).ShouldBeSameAs(Source);
    }

    [Fact]
    public void Maske_HinUndZurueck_BehaeltAeusseresUndMachtDenStreifenSichtbar()
    {
        var mask = new AlphaMask(40, 100);
        mask.Write(new PixelRect(0, 10, 40, 5), Enumerable.Repeat((byte)0, 200).ToArray()); // vor dem Streifen
        mask.Write(new PixelRect(0, 32, 40, 4), Enumerable.Repeat((byte)0, 160).ToArray()); // im Streifen
        mask.Write(new PixelRect(0, 70, 40, 5), Enumerable.Repeat((byte)0, 200).ToArray()); // hinter dem Streifen
        var op = CutSamples.Op(CutAxis.Horizontal, 30, 20, gap: 4);

        var mapped = CutComposer.MapMask(mask, op);

        mapped.Height.ShouldBe(84);
        mapped.Values[12 * 40].ShouldBe((byte)0);
        mapped.Values[(70 - 20 + 4) * 40].ShouldBe((byte)0); // 74 → 54
        mapped.Values[33 * 40].ShouldBe((byte)255);

        var back = CutComposer.UnmapMask(mapped, op, 40, 100);
        back.Values[12 * 40].ShouldBe((byte)0);
        back.Values[72 * 40].ShouldBe((byte)0);
        back.Values[33 * 40].ShouldBe((byte)255); // der Streifen ist wieder voll sichtbar
        back.Values[40 * 40].ShouldBe((byte)255);
    }

    [Fact]
    public void Maske_Senkrecht_HinUndZurueck()
    {
        var mask = new AlphaMask(100, 30);
        mask.Write(new PixelRect(80, 0, 4, 30), Enumerable.Repeat((byte)0, 120).ToArray());
        var op = CutSamples.Op(CutAxis.Vertical, 20, 30, gap: 0);

        var mapped = CutComposer.MapMask(mask, op);
        mapped.Width.ShouldBe(70);
        mapped.Values[(5 * 70) + 50].ShouldBe((byte)0);

        var back = CutComposer.UnmapMask(mapped, op, 100, 30);
        back.Values[(5 * 100) + 80].ShouldBe((byte)0);
        back.Values[(5 * 100) + 25].ShouldBe((byte)255);
    }

    [Fact]
    public void Zuschnitt_WirdAbgebildetUndZurueckgebildet()
    {
        var op = CutSamples.Op(CutAxis.Horizontal, 30, 20, gap: 4);

        CutComposer.MapRect(new PixelRect(5, 0, 20, 30), op).ShouldBe(new PixelRect(5, 0, 20, 30)); // davor
        CutComposer.MapRect(new PixelRect(5, 60, 20, 30), op).ShouldBe(new PixelRect(5, 44, 20, 30)); // dahinter
        CutComposer.MapRect(new PixelRect(5, 10, 20, 70), op).ShouldBe(new PixelRect(5, 10, 20, 54)); // überspannt
        CutComposer.MapRect(new PixelRect(5, 20, 20, 20), op).ShouldBe(new PixelRect(5, 20, 20, 10)); // endet im Streifen
        CutComposer.MapRect(new PixelRect(5, 40, 20, 20), op).ShouldBe(new PixelRect(5, 34, 20, 10)); // beginnt im Streifen
        CutComposer.MapRect(new PixelRect(5, 32, 20, 10), op).ShouldBeNull(); // ganz im Streifen

        CutComposer.UnmapRect(new PixelRect(5, 10, 20, 54), op).ShouldBe(new PixelRect(5, 10, 20, 70));
        CutComposer.UnmapRect(new PixelRect(5, 44, 20, 30), op).ShouldBe(new PixelRect(5, 60, 20, 30));
    }

    [Fact]
    public void Objektversatz_NachLageDerMitte()
    {
        var op = CutSamples.Op(CutAxis.Horizontal, 30, 20, gap: 4);

        CutComposer.ObjectShift(op, new PointD(10, 10)).ShouldBe(new VectorD(0, 0));
        CutComposer.ObjectShift(op, new PointD(10, 80)).ShouldBe(new VectorD(0, -16));
        CutComposer.ObjectShift(op, new PointD(10, 40)).ShouldBe(new VectorD(0, -10)); // Mitte im Streifen → an die Kante
        CutComposer.ObjectShift(CutSamples.Op(CutAxis.Vertical, 30, 20, gap: 4), new PointD(80, 10)).ShouldBe(new VectorD(-16, 0));
        CutComposer.ObjectUnshiftForNew(op, new PointD(10, 80)).ShouldBe(new VectorD(0, 16));
        CutComposer.ObjectUnshiftForNew(op, new PointD(10, 10)).ShouldBe(new VectorD(0, 0));
    }

    [Fact]
    public void Rechenzeit_GrosserScreenshot()
    {
        var source = new PixelBuffer(2000, 16384);
        var watch = Stopwatch.StartNew();
        var result = CutComposer.Apply(source, CutSamples.Op(CutAxis.Horizontal, 6000, 3000, CutEdgeStyle.Torn, gap: 12, toothWidth: 24, toothHeight: 6));
        watch.Stop();

        result.Height.ShouldBe(16384 - 3000 + 12);
        // Ziel laut Meilenstein: unter 200 ms. Hier großzügig begrenzt (Debug-Build, parallele Tests); die Zeit steht im Fehlertext.
        watch.ElapsedMilliseconds.ShouldBeLessThan(4000, $"gemessen: {watch.ElapsedMilliseconds} ms");
    }
}

public sealed class TornProfileTests
{
    /// <summary>Die ursprüngliche Berechnung der Risskante (vor dem Herauslösen des Profils), als Vergleichswert.</summary>
    private static List<PointD> ReferenceTornOutline(RectD rect, FrameSides sides, double height, double width, int seed)
    {
        static double Noise(int seed, int side, int step, int channel)
        {
            unchecked
            {
                var x = (ulong)(uint)seed;
                x = (x * 0x9E3779B97F4A7C15UL) + ((ulong)(side + 1) * 0xBF58476D1CE4E5B9UL) + ((ulong)(step + 1) * 0x94D049BB133111EBUL) + ((ulong)(channel + 1) * 0xD6E8FEB86659FD93UL);
                x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
                x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
                x ^= x >> 31;
                return (x >> 11) * (1.0 / (1UL << 53));
            }
        }

        rect = rect.Normalize();
        height = Math.Max(0, height);
        width = Math.Max(1, width);
        var points = new List<PointD>();
        var corners = new[] { new PointD(rect.X, rect.Y), new PointD(rect.Right, rect.Y), new PointD(rect.Right, rect.Bottom), new PointD(rect.X, rect.Bottom) };
        var flags = new[] { FrameSides.Top, FrameSides.Right, FrameSides.Bottom, FrameSides.Left };
        var inward = new[] { new VectorD(0, 1), new VectorD(-1, 0), new VectorD(0, -1), new VectorD(1, 0) };
        for (var side = 0; side < 4; side++)
        {
            var from = corners[side];
            var to = corners[(side + 1) % 4];
            points.Add(from);
            if (!sides.HasFlag(flags[side]) || height <= 0)
            {
                continue;
            }

            var length = from.DistanceTo(to);
            if (length <= width)
            {
                continue;
            }

            var direction = new VectorD((to.X - from.X) / length, (to.Y - from.Y) / length);
            var step = 0;
            var position = 0.0;
            while (true)
            {
                position += width * (0.5 + Noise(seed, side, step, 0));
                if (position >= length - (width * 0.25))
                {
                    break;
                }

                var depth = height * (0.15 + (0.85 * Noise(seed, side, step, 1)));
                if (step % 2 == 1)
                {
                    depth *= 0.35;
                }

                points.Add(new PointD(from.X + (direction.X * position) + (inward[side].X * depth), from.Y + (direction.Y * position) + (inward[side].Y * depth)));
                step++;
            }
        }

        return points;
    }

    [Theory]
    [InlineData(1, 12.0, 16.0, 640, 480)]
    [InlineData(7, 30.0, 8.0, 1000, 200)]
    [InlineData(123456, 3.5, 4.0, 90, 90)]
    [InlineData(-5, 100.0, 300.0, 1200, 800)]
    public void Rahmen_BleibtPixelgleichNachDemHerausloesenDesProfils(int seed, double height, double width, int w, int h)
    {
        var rect = new RectD(3, 4, w, h);
        foreach (var sides in new[] { FrameSides.Bottom, FrameSides.Top | FrameSides.Left, FrameSides.Top | FrameSides.Right | FrameSides.Bottom | FrameSides.Left })
        {
            var actual = FrameGeometry.TornOutline(rect, sides, height, width, seed);
            var expected = ReferenceTornOutline(rect, sides, height, width, seed);

            actual.Count.ShouldBe(expected.Count);
            for (var i = 0; i < expected.Count; i++)
            {
                actual[i].ShouldBe(expected[i], $"Punkt {i}");
            }
        }
    }

    [Fact]
    public void Profil_LiegtImBereichUndIstDeterministisch()
    {
        var a = FrameGeometry.TornProfile(500, 10, 20, 9, 0);
        var b = FrameGeometry.TornProfile(500, 10, 20, 9, 0);

        a.ShouldBe(b);
        a.ShouldAllBe(p => p.Depth >= 0 && p.Depth <= 10 && p.Position > 0 && p.Position < 500);
        FrameGeometry.TornProfile(10, 10, 20, 9, 0).ShouldBeEmpty(); // Kante kürzer als ein Zahn
        FrameGeometry.TornProfile(500, 0, 20, 9, 0).ShouldBeEmpty();
    }
}

public sealed class CutDocumentTests
{
    private static ImageDocument Create(int width = 60, int height = 100) => new(CutSamples.Pattern(width, height));

    private static CutOperation Strip(int start = 30, int length = 20, int gap = 0, CutEdgeStyle edge = CutEdgeStyle.Straight, CutAxis axis = CutAxis.Horizontal) =>
        CutSamples.Op(axis, start, length, edge, gap);

    [Fact]
    public void Schnitt_ErsetztBasisbildUndBehaeltOriginal()
    {
        var document = Create();
        var original = document.BaseImage;
        BaseImageChangedEventArgs? seen = null;
        document.BaseImageChanged += (_, e) => seen = e;

        document.Undo.Execute(CutAction.Create(document, Strip()));

        document.BaseImage.Height.ShouldBe(80);
        document.Mask.Height.ShouldBe(80);
        document.OriginalImage.ShouldBeSameAs(original);
        document.Cuts.Length.ShouldBe(1);
        seen.ShouldNotBeNull();
        seen.OldImage.ShouldBeSameAs(original);
        document.EffectiveBounds.ShouldBe(new PixelRect(0, 0, 60, 80));
        document.OutputBounds.ShouldBe(new PixelRect(0, 0, 60, 80));
        document.IsDirty.ShouldBeTrue();
    }

    [Fact]
    public void Rueckgaengig_StelltAllesWiederHer_Wiederholen_SchneidetErneut()
    {
        var document = Create();
        var original = document.BaseImage;
        var rect = new RectangleAnnotation { Rect = new RectD(5, 70, 20, 10) };
        document.Annotations.Add(rect);

        document.Undo.Execute(CutAction.Create(document, Strip()));
        var cutImage = document.BaseImage;
        rect.Rect.ShouldBe(new RectD(5, 50, 20, 10));

        document.Undo.Undo();
        document.BaseImage.ShouldBeSameAs(original);
        document.Cuts.IsEmpty.ShouldBeTrue();
        document.OriginalImage.ShouldBeNull();
        rect.Rect.ShouldBe(new RectD(5, 70, 20, 10));
        document.EffectiveBounds.ShouldBe(new PixelRect(0, 0, 60, 100));

        document.Undo.Redo();
        document.BaseImage.ShouldBeSameAs(cutImage);
        document.Cuts.Length.ShouldBe(1);
        rect.Rect.ShouldBe(new RectD(5, 50, 20, 10));
    }

    [Fact]
    public void Objekte_WerdenNieGeloeschtOderVerformt_MitteImStreifenWandertAnDieKante()
    {
        var document = Create();
        var before = new RectangleAnnotation { Rect = new RectD(0, 5, 20, 10) };
        var inside = new RectangleAnnotation { Rect = new RectD(0, 35, 20, 10) }; // Mitte y = 40 im Streifen 30–50
        var behind = new RectangleAnnotation { Rect = new RectD(0, 80, 20, 10) };
        document.Annotations.Add(before);
        document.Annotations.Add(inside);
        document.Annotations.Add(behind);

        var action = CutAction.Create(document, Strip(gap: 4));
        document.Undo.Execute(action);

        document.Annotations.Count.ShouldBe(3);
        before.Rect.ShouldBe(new RectD(0, 5, 20, 10));
        inside.Rect.Size().ShouldBe(new SizeD(20, 10)); // nicht verformt
        inside.Rect.Center.Y.ShouldBe(30); // Mitte auf der Schnittkante
        behind.Rect.ShouldBe(new RectD(0, 64, 20, 10)); // um Länge − Lücke zurück
        action.ObjectsMovedToEdge.ShouldBe(1);
        action.MovedObjectCount.ShouldBe(2);
        document.Cuts[0].ObjectShifts.Count.ShouldBe(2);
    }

    [Fact]
    public void Objekte_AuchGesperrteUndAusgeblendete_RuckenMit()
    {
        var document = Create();
        var locked = new RectangleAnnotation { Rect = new RectD(0, 70, 10, 10), IsLocked = true };
        var hidden = new RectangleAnnotation { Rect = new RectD(0, 75, 10, 10), IsVisible = false };
        document.Annotations.Add(locked);
        document.Annotations.Add(hidden);

        document.Undo.Execute(CutAction.Create(document, Strip()));

        locked.Rect.Y.ShouldBe(50);
        hidden.Rect.Y.ShouldBe(55);
    }

    [Fact]
    public void Objekte_VerschiedeneTypen_RuckenStarrMit()
    {
        var document = Create(200, 300);
        Annotation[] items =
        [
            new EllipseAnnotation { Rect = new RectD(10, 250, 40, 30), Rotation = 30 },
            new LineAnnotation { Start = new PointD(10, 260), End = new PointD(80, 290) },
            new TextAnnotation { Position = new PointD(20, 270), Text = "Test" },
            new CalloutAnnotation { Rect = new RectD(30, 255, 60, 30), Tail = new PointD(40, 295) },
            new StrokeAnnotation { Points = [new StrokePoint(10, 260, 1), new StrokePoint(30, 280, 1)] },
        ];
        var sizes = items.Select(a => (a.Bounds.Width, a.Bounds.Height)).ToList();
        foreach (var item in items)
        {
            document.Annotations.Add(item);
        }

        var tops = items.Select(a => a.Bounds.Y).ToList();
        document.Undo.Execute(CutAction.Create(document, Strip(100, 50, gap: 10)));

        for (var i = 0; i < items.Length; i++)
        {
            items[i].Bounds.Y.ShouldBe(tops[i] - 40, 1e-9, $"Objekt {i}");
            (items[i].Bounds.Width, items[i].Bounds.Height).ShouldBe(sizes[i], $"Objekt {i}");
        }

        document.Undo.Undo();
        for (var i = 0; i < items.Length; i++)
        {
            items[i].Bounds.Y.ShouldBe(tops[i], 1e-9, $"Objekt {i}");
        }
    }

    [Fact]
    public void Zuschnitt_WirdMitgeschnittenUndImStreifenAbgelehnt()
    {
        var document = Create();
        document.Undo.Execute(new CropAction(document, new PixelRect(5, 10, 40, 80)));

        document.Undo.Execute(CutAction.Create(document, Strip(30, 20)));
        document.CropRect.ShouldBe(new PixelRect(5, 10, 40, 60));

        document.Undo.Undo();
        document.CropRect.ShouldBe(new PixelRect(5, 10, 40, 80));

        document.Undo.Execute(new CropAction(document, new PixelRect(5, 32, 40, 10)));
        Should.Throw<InvalidOperationException>(() => CutAction.Create(document, Strip(30, 20)));
    }

    [Fact]
    public void Maske_WirdMitgeschnitten_RuecknahmeMachtDenStreifenWiederSichtbar()
    {
        var document = Create();
        document.Undo.Execute(new MaskEditAction(document.Mask, new PixelRect(0, 32, 60, 4), Enumerable.Repeat((byte)0, 240).ToArray(), "Streifen entfernt"));
        document.Undo.Execute(new MaskEditAction(document.Mask, new PixelRect(0, 70, 60, 3), Enumerable.Repeat((byte)0, 180).ToArray(), "dahinter"));

        document.Undo.Execute(CutAction.Create(document, Strip()));
        document.Mask.Values[50 * 60].ShouldBe((byte)0); // 70 → 50
        document.Mask.Values[32 * 60].ShouldBe((byte)255);

        document.Undo.Execute(UncutAction.Create(document));
        document.BaseImage.Height.ShouldBe(100);
        document.Mask.Values[70 * 60].ShouldBe((byte)0);
        document.Mask.Values[33 * 60].ShouldBe((byte)255); // zuvor im Streifen entfernt, jetzt wieder sichtbar
    }

    [Fact]
    public void Kette_Radieren_Schneiden_Radieren_RueckwaertsUndVorwaerts()
    {
        var document = Create();
        var original = document.BaseImage;
        document.Undo.Execute(new MaskEditAction(document.Mask, new PixelRect(0, 5, 60, 5), Enumerable.Repeat((byte)0, 300).ToArray(), "radieren 1"));
        var firstMask = document.Mask;

        document.Undo.Execute(CutAction.Create(document, Strip(30, 20)));
        var cutMask = document.Mask;
        cutMask.ShouldNotBeSameAs(firstMask);
        document.Undo.Execute(new MaskEditAction(document.Mask, new PixelRect(0, 60, 60, 4), Enumerable.Repeat((byte)0, 240).ToArray(), "radieren 2"));

        for (var round = 0; round < 2; round++)
        {
            document.Undo.Undo(); // radieren 2
            document.Mask.ShouldBeSameAs(cutMask);
            document.Mask.Values[60 * 60].ShouldBe((byte)255);

            document.Undo.Undo(); // Schnitt
            document.BaseImage.ShouldBeSameAs(original);
            document.Mask.ShouldBeSameAs(firstMask);
            document.Mask.Values[6 * 60].ShouldBe((byte)0);

            document.Undo.Undo(); // radieren 1
            document.Mask.Values[6 * 60].ShouldBe((byte)255);
            document.Mask.IsOpaque.ShouldBeTrue();

            document.Undo.Redo();
            document.Undo.Redo();
            document.Undo.Redo();
            document.BaseImage.Height.ShouldBe(80);
            document.Mask.Values[60 * 60].ShouldBe((byte)0);
            document.Mask.Values[6 * 60].ShouldBe((byte)0);
        }
    }

    [Fact]
    public void MaskedImage_FolgtDemNeuenBildUndDerNeuenMaske()
    {
        var document = Create();
        document.Undo.Execute(new MaskEditAction(document.Mask, new PixelRect(0, 5, 60, 5), Enumerable.Repeat((byte)0, 300).ToArray(), "radieren"));
        var before = document.MaskedImage;
        before.Height.ShouldBe(100);
        document.EffectiveImage.Height.ShouldBe(100);

        document.Undo.Execute(CutAction.Create(document, Strip()));

        document.MaskedImage.Height.ShouldBe(80);
        document.MaskedImage.ShouldNotBeSameAs(before);
        document.EffectiveImage.Height.ShouldBe(80);
        document.MaskedImage.Pixels[(6 * document.MaskedImage.Stride) + 3].ShouldBe((byte)0); // Alpha der entfernten Zeile

        document.Undo.Undo();
        document.MaskedImage.Height.ShouldBe(100);
        document.MaskedImage.Pixels[(6 * document.MaskedImage.Stride) + 3].ShouldBe((byte)0);
    }

    [Fact]
    public void NeueMaske_MitGleicherVersion_VerwendetKeinenAltenCache()
    {
        var document = Create();
        document.Undo.Execute(new MaskEditAction(document.Mask, new PixelRect(0, 0, 60, 2), Enumerable.Repeat((byte)0, 120).ToArray(), "a"));
        var version = document.Mask.Version;
        var masked = document.MaskedImage; // Cache für diese Version

        document.Undo.Execute(CutAction.Create(document, Strip()));
        // Die neue Maske beginnt bei 0 und bekommt durch den Schnitt keine Änderung: dieselbe Version wie ein frischer Zähler.
        document.Mask.Version.ShouldBeLessThanOrEqualTo(version);
        document.MaskedImage.Height.ShouldBe(80);
        document.MaskedImage.ShouldNotBeSameAs(masked);
    }

    [Fact]
    public void Graustufen_BetreffenNachSchnittDasNeueBild()
    {
        var document = Create();
        document.Frame = new FrameStyle { Grayscale = true };
        document.EffectiveImage.Height.ShouldBe(100);

        document.Undo.Execute(CutAction.Create(document, Strip()));

        document.EffectiveImage.Height.ShouldBe(80);
        var i = (10 * document.EffectiveImage.Stride) + 8;
        var px = document.EffectiveImage.Pixels;
        (px[i] == px[i + 1] && px[i + 1] == px[i + 2]).ShouldBeTrue();
        document.MaskedImage.Height.ShouldBe(80);
    }

    [Fact]
    public void MehrereSchnitte_LassenSichNurInUmgekehrterReihenfolgeZuruecknehmen()
    {
        var document = Create();
        var original = document.BaseImage;
        var a = new RectangleAnnotation { Rect = new RectD(0, 90, 10, 6) };
        document.Annotations.Add(a);
        document.Undo.Execute(CutAction.Create(document, Strip(30, 20, gap: 2)));
        document.Undo.Execute(CutAction.Create(document, Strip(10, 10, axis: CutAxis.Vertical)));

        document.BaseImage.Width.ShouldBe(50);
        document.BaseImage.Height.ShouldBe(82);
        document.Cuts.Length.ShouldBe(2);
        document.OriginalImage.ShouldBeSameAs(original);

        document.Undo.Execute(UncutAction.Create(document));
        document.Cuts.Length.ShouldBe(1);
        document.BaseImage.Width.ShouldBe(60);
        document.BaseImage.Height.ShouldBe(82);

        document.Undo.Execute(UncutAction.Create(document));
        document.Cuts.IsEmpty.ShouldBeTrue();
        document.BaseImage.ShouldBeSameAs(original);
        document.OriginalImage.ShouldBeNull();
        a.Rect.ShouldBe(new RectD(0, 90, 10, 6));

        document.Undo.Undo();
        document.Cuts.Length.ShouldBe(1);
        document.Undo.Undo();
        document.Undo.Undo();
        document.Undo.Undo();
        document.BaseImage.ShouldBeSameAs(original);
    }

    [Fact]
    public void AlleSchnitteEntfernen_IstEinUndoSchritt()
    {
        var document = Create();
        var original = document.BaseImage;
        var a = new RectangleAnnotation { Rect = new RectD(0, 90, 10, 6) };
        document.Annotations.Add(a);
        document.Undo.Execute(CutAction.Create(document, Strip(30, 20)));
        document.Undo.Execute(CutAction.Create(document, Strip(10, 10, axis: CutAxis.Vertical)));

        document.Undo.Execute(UncutAction.Create(document, int.MaxValue));

        document.BaseImage.ShouldBeSameAs(original);
        document.Cuts.IsEmpty.ShouldBeTrue();
        a.Rect.ShouldBe(new RectD(0, 90, 10, 6));

        document.Undo.Undo();
        document.Cuts.Length.ShouldBe(2);
        document.BaseImage.Width.ShouldBe(50);
    }

    [Fact]
    public void Rücknahme_StelltAuchVomBenutzerVerschobeneUndNeueObjekteRelativKorrektZurueck()
    {
        var document = Create();
        var existing = new RectangleAnnotation { Rect = new RectD(0, 70, 10, 10) };
        document.Annotations.Add(existing);
        document.Undo.Execute(CutAction.Create(document, Strip(30, 20)));
        existing.Rect.Y.ShouldBe(50);

        existing.Translate(new VectorD(0, -5)); // vom Benutzer verschoben (45)
        var added = new RectangleAnnotation { Rect = new RectD(0, 55, 10, 10) }; // Mitte 60 hinter der Kante, nach dem Schnitt angelegt
        var before = new RectangleAnnotation { Rect = new RectD(0, 5, 10, 10) };
        document.Annotations.Add(added);
        document.Annotations.Add(before);

        document.Undo.Execute(UncutAction.Create(document));

        existing.Rect.Y.ShouldBe(65); // 45 + 20
        added.Rect.Y.ShouldBe(75); // 55 + 20
        before.Rect.Y.ShouldBe(5);

        document.Undo.Undo();
        existing.Rect.Y.ShouldBe(45);
        added.Rect.Y.ShouldBe(55);
    }

    [Fact]
    public void Ungueltiger_Schnitt_WirdAbgelehnt()
    {
        var document = Create();

        Should.Throw<ArgumentException>(() => CutAction.Create(document, Strip(90, 20)));
        Should.Throw<ArgumentException>(() => CutAction.Create(document, Strip(0, 90)));
        Should.Throw<InvalidOperationException>(() => UncutAction.Create(document));
    }

    [Fact]
    public void Zeichenflaeche_FolgtDemNeuenBild()
    {
        var document = Create();
        var wide = new RectangleAnnotation { Rect = new RectD(-10, 70, 90, 10) }; // ragt links und rechts über das Bild
        document.Annotations.Add(wide);
        document.UpdateCanvasBounds();
        document.CanvasBounds.Width.ShouldBeGreaterThan(60);
        var widthBefore = document.CanvasBounds.Width;

        document.Undo.Execute(CutAction.Create(document, Strip(30, 20)));

        document.CanvasBounds.Height.ShouldBe(80);
        document.CanvasBounds.Width.ShouldBe(widthBefore); // nur in Schnittrichtung ändert sich die Fläche
        document.CanvasBounds.Y.ShouldBe(0);
    }

    [Fact]
    public void RestoreCuts_HaengtOriginalAnOhneDasBildZuAendern()
    {
        var document = Create(60, 80);
        var original = CutSamples.Pattern(60, 100);
        var current = document.BaseImage;

        document.RestoreCuts(original, [Strip(30, 20)]);

        document.BaseImage.ShouldBeSameAs(current);
        document.OriginalImage.ShouldBeSameAs(original);
        document.Cuts.Length.ShouldBe(1);
        document.Undo.CanUndo.ShouldBeFalse();
    }
}

internal static class RectDExtensions
{
    public static SizeD Size(this RectD rect) => new(rect.Width, rect.Height);
}

public sealed class CutProjectTests
{
    private static ProjectContent Base(IReadOnlyList<CutOperation>? cuts, byte[]? original) =>
        ProjectSamples.Content([]) with
        {
            CropRect = null,
            OriginalPng = original,
            Cuts = cuts ?? [],
        };

    private static readonly CutOperation First = new(new CutStyle { Axis = CutAxis.Horizontal, Edge = CutEdgeStyle.Torn, ToothWidth = 20, ToothHeight = 7, Gap = 12, Seed = 99 }, 100, 60)
    {
        ObjectShifts = [new CutObjectShift(Guid.Parse("0f1e2d3c-4b5a-6978-8796-a5b4c3d2e1f0"), 0, -48), new CutObjectShift(Guid.NewGuid(), 1.5, -10.25)],
    };

    private static readonly CutOperation Second = new(new CutStyle { Axis = CutAxis.Vertical, Edge = CutEdgeStyle.Wave, ToothWidth = 9, ToothHeight = 3, Gap = 0, Seed = 4 }, 20, 15);

    [Fact]
    public void Roundtrip_MitMehrerenSchnitten()
    {
        var content = Base([First, Second], ProjectSamples.Png);

        var loaded = ProjectSamples.Load(ProjectSamples.Save(content));

        loaded.Warnings.ShouldBeEmpty();
        loaded.OriginalPng.ShouldBe(ProjectSamples.Png);
        loaded.Cuts.Count.ShouldBe(2);
        loaded.Cuts[0].SameCut(First).ShouldBeTrue();
        loaded.Cuts[0].ObjectShifts.ShouldBe(First.ObjectShifts);
        loaded.Cuts[1].SameCut(Second).ShouldBeTrue();
        loaded.Cuts[1].ObjectShifts.ShouldBeEmpty();
    }

    [Fact]
    public void OhneSchnitte_GibtEsWederOriginalNochFeld()
    {
        var bytes = ProjectSamples.Save(Base(null, ProjectSamples.Png));

        using var stream = new MemoryStream(bytes);
        using var zip = new System.IO.Compression.ZipArchive(stream);
        zip.GetEntry(ProjectSerializer.OriginalEntry).ShouldBeNull();
        using var document = new StreamReader(zip.GetEntry(ProjectSerializer.DocumentEntry)!.Open());
        document.ReadToEnd().ShouldNotContain("cuts");
        ProjectSamples.Load(bytes).Cuts.ShouldBeEmpty();
    }

    [Fact]
    public void SchnitteOhneOriginal_WerdenNichtGeschrieben()
    {
        var bytes = ProjectSamples.Save(Base([First], null));

        using var stream = new MemoryStream(bytes);
        using var zip = new System.IO.Compression.ZipArchive(stream);
        zip.GetEntry(ProjectSerializer.OriginalEntry).ShouldBeNull();
        ProjectSamples.Load(bytes).Cuts.ShouldBeEmpty();
    }

    [Fact]
    public void DateiOhneCutsFeld_LaesstSichLesen()
    {
        var loaded = ProjectSamples.Load(ProjectSamples.Save(ProjectSamples.Content([])));

        loaded.Cuts.ShouldBeEmpty();
        loaded.OriginalPng.ShouldBeNull();
        loaded.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void BeschaedigteSchnitte_WerdenMitWarnungIgnoriertDasBildBleibt()
    {
        var good = ProjectSamples.Save(Base([First], ProjectSamples.Png));
        using var source = new MemoryStream(good);
        using var read = new System.IO.Compression.ZipArchive(source);
        string Text(string name)
        {
            using var reader = new StreamReader(read.GetEntry(name)!.Open());
            return reader.ReadToEnd();
        }

        var document = Text(ProjectSerializer.DocumentEntry).Replace("\"axis\":\"horizontal\"", "\"axis\":\"diagonal\"", StringComparison.Ordinal);
        var broken = ProjectSamples.Zip(
            (ProjectSerializer.ManifestEntry, System.Text.Encoding.UTF8.GetBytes(Text(ProjectSerializer.ManifestEntry))),
            (ProjectSerializer.DocumentEntry, System.Text.Encoding.UTF8.GetBytes(document)),
            (ProjectSerializer.BaseEntry, ProjectSamples.Png),
            (ProjectSerializer.OriginalEntry, ProjectSamples.Png));

        var loaded = ProjectSamples.Load(broken);

        loaded.Cuts.ShouldBeEmpty();
        loaded.OriginalPng.ShouldBeNull();
        loaded.Warnings.ShouldContain(w => w.Contains("Schnitte", StringComparison.Ordinal));
        loaded.BasePng.ShouldBe(ProjectSamples.Png);
    }

    [Fact]
    public void AeltereLeser_ZeigenDasGeschnitteneBild()
    {
        // Ein Leser, der „cuts“ und „original.png“ nicht kennt, sieht nur Pflichtfelder: Größe und Bild gehören zum geschnittenen Stand.
        var bytes = ProjectSamples.Save(Base([First], ProjectSamples.Png));
        using var stream = new MemoryStream(bytes);
        using var zip = new System.IO.Compression.ZipArchive(stream);

        using var reader = new StreamReader(zip.GetEntry(ProjectSerializer.DocumentEntry)!.Open());
        var document = System.Text.Json.Nodes.JsonNode.Parse(reader.ReadToEnd())!.AsObject();
        document["width"]!.GetValue<int>().ShouldBe(640);
        document["height"]!.GetValue<int>().ShouldBe(480);
        zip.GetEntry(ProjectSerializer.BaseEntry).ShouldNotBeNull();
    }
}

public sealed class CutSettingsTests
{
    private static readonly JsonSerializerOptions EnumOptions = new() { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    [Fact]
    public void Vorgaben_SindStandardundWerdenGeklemmt()
    {
        var settings = new AppSettings();
        settings.CutDefaults.Edge.ShouldBe(CutEdgeStyle.Torn);
        settings.CutDefaults.Gap.ShouldBe(12);
        settings.CutDefaults.Axis.ShouldBe(CutAxis.Horizontal);

        var wild = (settings with { CutDefaults = new CutStyle { ToothWidth = -4, ToothHeight = 99999, Gap = -1, Edge = (CutEdgeStyle)42 } }).Normalized();
        wild.CutDefaults.ToothWidth.ShouldBe(2);
        wild.CutDefaults.ToothHeight.ShouldBe(CutStyle.MaxTooth);
        wild.CutDefaults.Gap.ShouldBe(0);
        wild.CutDefaults.Edge.ShouldBe(CutEdgeStyle.Torn);
    }

    [Fact]
    public void Vorgaben_UeberstehenSpeichernUndFehlendesFeld()
    {
        var settings = new AppSettings { CutDefaults = new CutStyle { Axis = CutAxis.Vertical, Edge = CutEdgeStyle.Sawtooth, Gap = 3 } };

        var back = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings, EnumOptions), EnumOptions)!.Normalized();
        back.CutDefaults.ShouldBe(settings.CutDefaults);

        JsonSerializer.Deserialize<AppSettings>("{}")!.Normalized().CutDefaults.ShouldBe(new CutStyle());
        JsonSerializer.Deserialize<AppSettings>("{\"CutDefaults\":null}")!.Normalized().CutDefaults.ShouldBe(new CutStyle());
    }
}
