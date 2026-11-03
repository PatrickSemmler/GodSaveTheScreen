using GodSaveTheScreen.Core.Imaging;

namespace GodSaveTheScreen.Core.Tests;

/// <summary>Transparenz eines Mauszeigers aus den Zeichnungen auf Schwarz und auf Weiß.</summary>
public sealed class CursorMattingTests
{
    private static PixelBuffer Single(byte b, byte g, byte r)
    {
        var buffer = new PixelBuffer(1, 1);
        buffer.Pixels[0] = b;
        buffer.Pixels[1] = g;
        buffer.Pixels[2] = r;
        buffer.Pixels[3] = 255;
        return buffer;
    }

    private static byte[] Compose(PixelBuffer onBlack, PixelBuffer onWhite) => CursorMatting.Compose(onBlack, onWhite).Pixels;

    [Fact]
    public void Deckend_BehaeltFarbeUndIstUndurchsichtig()
    {
        // Rot (R=200, G=40, B=10) deckend: auf beiden Untergründen gleich.
        var pixel = Compose(Single(10, 40, 200), Single(10, 40, 200));

        pixel.ShouldBe([10, 40, 200, 255]);
    }

    [Fact]
    public void Halbtransparent_RechnetAlphaUndFarbeZurueck()
    {
        // Weiß mit Alpha 128: auf Schwarz 128 grau, auf Weiß 255.
        var pixel = Compose(Single(128, 128, 128), Single(255, 255, 255));

        pixel[3].ShouldBe((byte)128);
        pixel[0].ShouldBeInRange((byte)254, (byte)255);
        pixel[1].ShouldBeInRange((byte)254, (byte)255);
        pixel[2].ShouldBeInRange((byte)254, (byte)255);
    }

    [Fact]
    public void VollstaendigTransparent_BleibtLeer()
    {
        var pixel = Compose(Single(0, 0, 0), Single(255, 255, 255));

        pixel.ShouldBe([0, 0, 0, 0]);
    }

    [Fact]
    public void Invertierend_WirdSchwarzMitWeissemRand()
    {
        // 3 × 1: transparent, invertierend (auf Schwarz weiß, auf Weiß schwarz), transparent.
        var onBlack = new PixelBuffer(3, 1);
        var onWhite = new PixelBuffer(3, 1);
        for (var x = 0; x < 3; x++)
        {
            var i = x * PixelBuffer.BytesPerPixel;
            byte black = x == 1 ? (byte)255 : (byte)0;
            byte white = x == 1 ? (byte)0 : (byte)255;
            onBlack.Pixels[i] = onBlack.Pixels[i + 1] = onBlack.Pixels[i + 2] = black;
            onWhite.Pixels[i] = onWhite.Pixels[i + 1] = onWhite.Pixels[i + 2] = white;
        }

        var result = CursorMatting.Compose(onBlack, onWhite).Pixels;

        result[4..8].ShouldBe([0, 0, 0, 255]); // Mitte: schwarz, undurchsichtig
        result[0..4].ShouldBe([255, 255, 255, 255]); // Rand links: weiß
        result[8..12].ShouldBe([255, 255, 255, 255]); // Rand rechts: weiß
    }

    [Fact]
    public void Rand_LiegtNurWoNochNichtsGezeichnetIst()
    {
        // Ein deckend roter Nachbar eines invertierenden Pixels bleibt rot.
        var onBlack = new PixelBuffer(2, 1);
        var onWhite = new PixelBuffer(2, 1);
        onBlack.Pixels[0] = onBlack.Pixels[1] = onBlack.Pixels[2] = 255;
        onWhite.Pixels[0] = onWhite.Pixels[1] = onWhite.Pixels[2] = 0;
        onBlack.Pixels[4] = onWhite.Pixels[4] = 0;
        onBlack.Pixels[5] = onWhite.Pixels[5] = 0;
        onBlack.Pixels[6] = onWhite.Pixels[6] = 255;

        var result = CursorMatting.Compose(onBlack, onWhite).Pixels;

        result[4..8].ShouldBe([0, 0, 255, 255]);
    }

    [Fact]
    public void UngleicheGroessen_WerdenAbgelehnt()
    {
        Should.Throw<ArgumentException>(() => CursorMatting.Compose(new PixelBuffer(1, 1), new PixelBuffer(2, 1)));
    }
}
