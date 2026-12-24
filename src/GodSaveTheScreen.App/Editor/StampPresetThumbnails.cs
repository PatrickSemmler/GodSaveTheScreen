using System.Windows.Media;
using System.Windows.Media.Imaging;
using GodSaveTheScreen.Core.Annotations;
using GodSaveTheScreen.Core.Settings;
using GodSaveTheScreen.Rendering;

namespace GodSaveTheScreen.App.Editor;

/// <summary>
/// Vorschaubilder der Stempelvorlagen: der Stempel selbst, über denselben <see cref="AnnotationRenderer"/> gezeichnet wie
/// im Editor, mit festem Abnutzungsmuster und einheitlicher Schriftgröße (die Liste skaliert ihn ohnehin auf ihre Kachel).
/// Jede Vorschau entsteht einmal pro Sitzung (Cache nach Stempelwerten); nur im UI-Thread aufrufen.
/// </summary>
public static class StampPresetThumbnails
{
    /// <summary>Schriftgröße der Vorschau in Pixeln; Rahmenstärke wird im selben Verhältnis angepasst.</summary>
    public const double SampleFontSize = 32;

    /// <summary>Festes Abnutzungsmuster, damit die Vorschau bei jedem Öffnen gleich aussieht.</summary>
    public const int SampleSeed = 7;

    private const int MaxSide = 1024;

    private static readonly Dictionary<StampStyle, ImageSource?> Cache = [];

    /// <summary>Vorschau der Vorlage oder <c>null</c>, wenn sie sich nicht rendern lässt.</summary>
    public static ImageSource? Get(StampStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        if (Cache.TryGetValue(style, out var cached))
        {
            return cached;
        }

        ImageSource? thumbnail = null;
        try
        {
            thumbnail = Render(style);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or OutOfMemoryException or System.Runtime.InteropServices.COMException)
        {
            thumbnail = null;
        }

        Cache[style] = thumbnail;
        return thumbnail;
    }

    /// <summary>Stempel der Vorschau: Werte der Vorlage, Schrift- und Rahmengröße auf <see cref="SampleFontSize"/> gebracht.</summary>
    public static StampAnnotation CreateSample(StampStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        var stamp = new StampAnnotation { Seed = SampleSeed, Text = "?" };
        StampToolState.Apply(stamp, style);
        var factor = SampleFontSize / stamp.FontSize;
        stamp.FontSize = SampleFontSize;
        stamp.FrameThickness = Math.Clamp(stamp.FrameThickness * factor, 0, StampAnnotation.MaxFrameThickness);

        // Tinten-Look braucht ein Bild darunter; in der Vorschau gibt es keins.
        stamp.InkBlend = false;
        return stamp;
    }

    private static RenderTargetBitmap? Render(StampStyle style)
    {
        var stamp = CreateSample(style);
        var bounds = stamp.Bounds;

        // Sehr lange Texte werden verkleinert, damit die Bitmap klein bleibt.
        var scale = Math.Min(1, MaxSide / Math.Max(bounds.Width + 4, bounds.Height + 4));
        var width = (int)Math.Ceiling((bounds.Width + 4) * scale);
        var height = (int)Math.Ceiling((bounds.Height + 4) * scale);
        if (width < 2 || height < 2)
        {
            return null;
        }

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(scale, scale));
            dc.PushTransform(new TranslateTransform(2 - bounds.X, 2 - bounds.Y));
            AnnotationRenderer.Render(dc, stamp);
            dc.Pop();
            dc.Pop();
        }

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }
}
