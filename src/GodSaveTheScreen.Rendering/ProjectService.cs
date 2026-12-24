using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GodSaveTheScreen.Core.Imaging;
using GodSaveTheScreen.Core.Project;
using GodSaveTheScreen.Core.Settings;

namespace GodSaveTheScreen.Rendering;

/// <summary>Projektdateien lesen/schreiben: Dokument ⇄ <see cref="ProjectContent"/>, Bilder über den Codec-Dienst.</summary>
public sealed class ProjectService : IProjectService
{
    /// <summary>Längste Kante der Vorschau in Pixeln.</summary>
    public const int PreviewSize = 512;

    private static readonly string AppVersion =
        typeof(ProjectService).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0";

    private readonly IDocumentExporter _exporter;
    private readonly IImageCodecService _codec;

    public ProjectService(IDocumentExporter exporter, IImageCodecService codec)
    {
        _exporter = exporter;
        _codec = codec;
    }

    public async Task SaveAsync(ImageDocument document, string path, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        // Rendern und Kopieren der Objekte braucht den UI-Thread; Kodieren und Schreiben laufen im Hintergrund.
        var preview = BuildPreview(document);
        // Schneidet der Benutzer während des Kodierens, passt das Ergebnis nicht mehr zum Dokument: dann noch einmal.
        byte[] basePng;
        PixelBuffer encoded;
        do
        {
            encoded = document.BaseImage;
            basePng = await Task.Run(() => EncodeBaseImage(document, encoded), cancellationToken);
        }
        while (!ReferenceEquals(encoded, document.BaseImage));
        var content = Snapshot(document, basePng) with { PreviewPng = preview };
        await WriteAsync(content, path, cancellationToken);
    }

    public ProjectContent Snapshot(ImageDocument document, byte[] basePng)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(basePng);
        if (ProjectSerializer.ReadPngSize(basePng) is not { } pngSize || pngSize.Width != document.BaseImage.Width || pngSize.Height != document.BaseImage.Height)
        {
            // Das Basisbild hat sich seit dem Kodieren geändert (Schnitt): ein Zwischenstand wäre inkonsistent.
            throw new InvalidOperationException("Das Basisbild hat sich seit dem Kodieren geändert.");
        }

        return new ProjectContent
        {
            AppVersion = AppVersion,
            CreatedAt = document.CreatedAt,
            ModifiedAt = DateTimeOffset.Now,
            Width = document.BaseImage.Width,
            Height = document.BaseImage.Height,
            DpiX = document.DpiX,
            DpiY = document.DpiY,
            CropRect = document.CropRect,
            HighlightersBehind = document.HighlightersBehind,
            Frame = document.Frame,
            Metadata = document.Metadata,
            Annotations = [.. document.Annotations.Select(a => a.Snapshot())],
            BasePng = basePng,
            Mask = document.Mask.IsOpaque ? null : (byte[])document.Mask.Values.Clone(),
            OriginalPng = EncodeOriginal(document),
            Cuts = document.Cuts.IsDefaultOrEmpty ? [] : [.. document.Cuts],
        };
    }

    public byte[] EncodeBase(ImageDocument document) => EncodeBaseImage(document, document.BaseImage);

    private byte[] EncodeBaseImage(ImageDocument document, PixelBuffer image)
    {
        // Das Original eines Schnitts ist unveränderlich; es wird je Instanz einmal kodiert und für Sicherungen wiederverwendet.
        EncodeOriginal(document);
        return _codec.Encode(image, document.DpiX, document.DpiY, new ImageSaveOptions(ImageFormatSetting.Png));
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<PixelBuffer, byte[]> OriginalPngCache = [];

    private byte[]? EncodeOriginal(ImageDocument document)
    {
        if (document.OriginalImage is not { } original || document.Cuts.IsDefaultOrEmpty)
        {
            return null;
        }

        return OriginalPngCache.GetValue(original, o => _codec.Encode(o, document.DpiX, document.DpiY, new ImageSaveOptions(ImageFormatSetting.Png)));
    }

    public async Task WriteAsync(ProjectContent content, string path, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var full = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temp = $"{full}.{Guid.NewGuid():N}.tmp";
        try
        {
            await Task.Run(
                () =>
                {
                    using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        ProjectSerializer.Write(stream, content);
                    }

                    File.Move(temp, full, overwrite: true);
                },
                cancellationToken);
        }
        finally
        {
            if (File.Exists(temp))
            {
                File.Delete(temp);
            }
        }
    }

    public async Task<LoadedProject> LoadAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var content = await Task.Run(
            () =>
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                return ProjectSerializer.Read(stream);
            },
            cancellationToken);

        // Kopfdaten prüfen, bevor dekodiert wird (kleine PNG-Datei mit riesiger Bildgröße).
        if (ProjectSerializer.ReadPngSize(content.BasePng) is not { } size || size.Width != content.Width || size.Height != content.Height)
        {
            throw new ProjectFormatException("Das Originalbild im Projekt passt nicht zu den Angaben im Dokument.");
        }

        LoadedImage image;
        try
        {
            image = await Task.Run(() => _codec.Decode(content.BasePng), cancellationToken);
        }
        catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException or FileFormatException or System.Runtime.InteropServices.COMException or ArgumentException)
        {
            throw new ProjectFormatException("Das Originalbild im Projekt konnte nicht gelesen werden.", ex);
        }

        var document = new ImageDocument(image.Image, content.DpiX, content.DpiY)
        {
            CreatedAt = content.CreatedAt,
            CropRect = content.CropRect,
            HighlightersBehind = content.HighlightersBehind,
            Frame = content.Frame,
            Metadata = content.Metadata,
            ProjectPath = path,
        };
        if (content.Mask is { } mask)
        {
            document.Mask.Write(document.Mask.Bounds, mask);
        }

        foreach (var annotation in content.Annotations)
        {
            document.Annotations.Add(annotation);
        }

        IReadOnlyList<string> warnings = content.Warnings;
        if (content.Cuts.Count > 0 && content.OriginalPng is { } originalPng)
        {
            warnings = [.. warnings, .. await RestoreCutsAsync(document, content, originalPng, cancellationToken)];
        }

        return new LoadedProject(document, warnings);
    }

    /// <summary>
    /// Hängt Original und Schnittstapel an das geladene Dokument. Ist das Original defekt oder passt es nicht zu den Schnitten,
    /// bleibt es beim geschnittenen Bild (die Schnitte gelten dann als endgültig) und es gibt eine Warnung.
    /// </summary>
    private async Task<IReadOnlyList<string>> RestoreCutsAsync(
        ImageDocument document, ProjectContent content, byte[] originalPng, CancellationToken cancellationToken)
    {
        var size = ProjectSerializer.ReadPngSize(originalPng);
        if (size is not { } s || s.Width < 1 || s.Height < 1 || s.Width > ProjectSerializer.MaxDimension || s.Height > ProjectSerializer.MaxDimension
            || (long)s.Width * s.Height > ProjectSerializer.MaxPixels)
        {
            return ["Das Originalbild der Schnitte ist ungültig; die Schnitte lassen sich nicht zurücknehmen."];
        }

        // Die Schnitte müssen vom Original genau zum Basisbild führen.
        var current = new GodSaveTheScreen.Core.Geometry.SizeI(s.Width, s.Height);
        foreach (var cut in content.Cuts)
        {
            if (CutComposer.Validate(cut, current.Width, current.Height) is not null)
            {
                return ["Die Schnitte passen nicht zum Originalbild und lassen sich nicht zurücknehmen."];
            }

            current = CutComposer.ResultSize(cut, current.Width, current.Height);
        }

        if (current.Width != document.BaseImage.Width || current.Height != document.BaseImage.Height)
        {
            return ["Die Schnitte passen nicht zum Bild und lassen sich nicht zurücknehmen."];
        }

        try
        {
            var original = (await Task.Run(() => _codec.Decode(originalPng), cancellationToken)).Image;
            document.RestoreCuts(original, [.. content.Cuts]);
            return [];
        }
        catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException or FileFormatException or System.Runtime.InteropServices.COMException or ArgumentException)
        {
            return ["Das Originalbild der Schnitte konnte nicht gelesen werden; die Schnitte lassen sich nicht zurücknehmen."];
        }
    }

    public async Task<byte[]?> ReadPreviewAsync(string path, CancellationToken cancellationToken = default)
    {
        try
        {
            return await Task.Run(
                () =>
                {
                    using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    return ProjectSerializer.ReadPreview(stream);
                },
                cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Gerendertes Ergebnis (mit Zuschnitt), auf höchstens <see cref="PreviewSize"/> Pixel verkleinert, als PNG.</summary>
    private byte[]? BuildPreview(ImageDocument document)
    {
        try
        {
            var rendered = _exporter.Render(document);
            return Downscale(rendered, PreviewSize).EncodePng();
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or ArgumentException or OutOfMemoryException)
        {
            // Die Vorschau ist optional.
            return null;
        }
    }

    /// <summary>Verkleinert hochwertig auf die längste Kante <paramref name="maxSize"/> (größere Bilder bleiben unverändert).</summary>
    public static PixelBuffer Downscale(PixelBuffer source, int maxSize)
    {
        ArgumentNullException.ThrowIfNull(source);
        var longest = Math.Max(source.Width, source.Height);
        if (longest <= maxSize)
        {
            return source;
        }

        var factor = (double)maxSize / longest;
        var width = Math.Max(1, (int)Math.Round(source.Width * factor));
        var height = Math.Max(1, (int)Math.Round(source.Height * factor));
        var bitmap = source.ToBitmapSource();
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var dc = visual.RenderOpen())
        {
            dc.DrawImage(bitmap, new Rect(0, 0, width, height));
        }

        var target = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        return PixelBufferExtensions.FromBitmapSource(target);
    }
}
