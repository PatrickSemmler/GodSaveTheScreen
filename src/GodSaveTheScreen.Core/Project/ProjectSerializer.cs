using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using GodSaveTheScreen.Core.Annotations;
using GodSaveTheScreen.Core.Geometry;
using GodSaveTheScreen.Core.Imaging;

namespace GodSaveTheScreen.Core.Project;

/// <summary>Das Projekt ist beschädigt, hat ein unbekanntes Format oder überschreitet die Sicherheitsgrenzen.</summary>
public sealed class ProjectFormatException : Exception
{
    public ProjectFormatException()
    {
    }

    public ProjectFormatException(string message)
        : base(message)
    {
    }

    public ProjectFormatException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>Überführt eine ältere Formatversion auf JSON-Ebene in die nächste (vor dem Deserialisieren).</summary>
public interface IProjectMigration
{
    int FromVersion { get; }

    int ToVersion { get; }

    void Migrate(JsonObject manifest, JsonObject document);
}

/// <summary>Inhalt einer <c>.gsts</c>-Datei (Bilder als PNG-Bytes, damit <c>Core</c> frei von WPF bleibt).</summary>
public sealed record ProjectContent
{
    public string AppVersion { get; init; } = string.Empty;

    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.Now;

    public DateTimeOffset ModifiedAt { get; init; } = DateTimeOffset.Now;

    public int Width { get; init; }

    public int Height { get; init; }

    public double DpiX { get; init; } = 96;

    public double DpiY { get; init; } = 96;

    public PixelRect? CropRect { get; init; }

    public bool HighlightersBehind { get; init; } = true;

    /// <summary>Rahmen und Kanteneffekte des ganzen Bildes; <c>null</c> = keine.</summary>
    public FrameStyle? Frame { get; init; }

    public DocumentMetadata Metadata { get; init; } = new();

    public IReadOnlyList<Annotation> Annotations { get; init; } = [];

    public required byte[] BasePng { get; init; }

    public byte[]? PreviewPng { get; init; }

    /// <summary>Transparenzmaske des Basisbilds (je Pixel ein Byte, zeilenweise); <c>null</c> = nichts entfernt.</summary>
    public byte[]? Mask { get; init; }

    /// <summary>
    /// Bild vor dem ersten Schnitt als PNG; nur zusammen mit <see cref="Cuts"/>. <see cref="BasePng"/> ist dann das geschnittene Bild,
    /// Objekte und Maske liegen in dessen Koordinaten (ältere Programmversionen zeigen es korrekt und ignorieren den Rest).
    /// </summary>
    public byte[]? OriginalPng { get; init; }

    /// <summary>Schnittstapel, der älteste zuerst (leer = keine Schnitte).</summary>
    public IReadOnlyList<CutOperation> Cuts { get; init; } = [];

    /// <summary>Beim Lesen: übersprungene Objekte, neuere Version u. Ä.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];
}

/// <summary>
/// Projektformat <c>.gsts</c>: ZIP mit <c>manifest.json</c>, <c>document.json</c>, <c>base.png</c>, <c>preview.png</c>, optional <c>mask.bin</c>
/// und je eingefügter Bilddatei einem Eintrag <c>image-&lt;sha256&gt;.png|jpg|svg</c> (gleiche Dateien nur einmal).
/// Es werden nur die festen Eintragsnamen gelesen (Pfade im ZIP werden ignoriert); Größen sind begrenzt (ZIP-Bomben).
/// </summary>
public static class ProjectSerializer
{
    public const string FormatName = "GodSaveTheScreen.Project";
    public const int CurrentVersion = 1;
    public const string Extension = ".gsts";

    public const string ManifestEntry = "manifest.json";
    public const string DocumentEntry = "document.json";
    public const string BaseEntry = "base.png";
    public const string PreviewEntry = "preview.png";

    /// <summary>Optional: Transparenzmaske, ein Byte je Pixel (Breite × Höhe des Basisbilds), ZIP-komprimiert.</summary>
    public const string MaskEntry = "mask.bin";

    /// <summary>Optional, nur mit Schnitten: das Bild vor dem ersten Schnitt (PNG).</summary>
    public const string OriginalEntry = "original.png";

    public const long MaxManifestBytes = 64 * 1024;
    public const long MaxDocumentBytes = 128L * 1024 * 1024;
    public const long MaxBaseBytes = 1536L * 1024 * 1024;
    public const long MaxPreviewBytes = 16L * 1024 * 1024;

    /// <summary>Obergrenze aller eingebetteten Bilddateien zusammen (Bildobjekte).</summary>
    public const long MaxImageAssetBytes = 1536L * 1024 * 1024;
    public const int MaxDimension = 32768;
    public const long MaxPixels = 16384L * 16384;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = false,
        Converters = { new JsonStringEnumConverter() },
        IncludeFields = false,
    };

    private static readonly JsonSerializerOptions IndentedOptions = new(Options) { WriteIndented = true };

    // ---- Objektlisten (auch Objekt-Zwischenablage) ----

    /// <summary>JSON-Array der Objekte (Diskriminator <c>type</c>, siehe <see cref="Annotation"/>).</summary>
    public static string SerializeAnnotations(IEnumerable<Annotation> annotations)
    {
        ArgumentNullException.ThrowIfNull(annotations);
        return JsonSerializer.Serialize(annotations.ToList(), Options);
    }

    /// <summary>Liest Objekte tolerant: unbekannte oder defekte Einträge werden übersprungen und in <paramref name="warnings"/> gemeldet.</summary>
    public static IReadOnlyList<Annotation> DeserializeAnnotations(string json, ICollection<string>? warnings = null)
    {
        ArgumentNullException.ThrowIfNull(json);
        JsonNode? node;
        try
        {
            node = JsonNode.Parse(json);
        }
        catch (JsonException ex)
        {
            throw new ProjectFormatException("Die Objektliste ist kein gültiges JSON.", ex);
        }

        return node is JsonArray array ? ReadAnnotations(array, warnings) : [];
    }

    private static List<Annotation> ReadAnnotations(JsonArray array, ICollection<string>? warnings)
    {
        var result = new List<Annotation>(array.Count);
        for (var i = 0; i < array.Count; i++)
        {
            try
            {
                if (array[i].Deserialize<Annotation>(Options) is { } annotation)
                {
                    result.Add(annotation);
                }
            }
            catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException or FormatException)
            {
                var type = array[i] is JsonObject o && o["type"] is JsonValue v ? v.ToString() : "?";
                warnings?.Add($"Objekt {i + 1} (Typ „{type}“) wurde übersprungen: {ex.Message}");
            }
        }

        return result;
    }

    /// <summary>
    /// Liest den Rahmen tolerant (im Bereich der Bilddateien). Fehlt die Datei des Hintergrundbilds, entfällt nur der
    /// Hintergrund (Warnung); ein sonst defekter Rahmen wird ganz ignoriert.
    /// </summary>
    private static FrameStyle? ReadFrame(JsonNode? node, List<string> warnings)
    {
        if (node is null)
        {
            return null;
        }

        if (node is not JsonObject frameNode)
        {
            warnings.Add("Der Rahmen wurde ignoriert: ungültiges Format.");
            return null;
        }

        try
        {
            ImageAsset? image = null;
            var imageMissing = false;
            if (frameNode["Background"] is JsonObject background && background["Image"] is { } imageNode)
            {
                try
                {
                    image = imageNode.Deserialize<ImageAsset>(Options);
                }
                catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException or FormatException)
                {
                    imageMissing = true;
                    warnings.Add($"Das Hintergrundbild des Rahmens wurde ignoriert: {ex.Message}");
                }

                background.Remove("Image");
            }

            var frame = frameNode.Deserialize<FrameStyle>(Options);
            if (frame is null)
            {
                return null;
            }

            if (frame.Background is { } read)
            {
                frame = frame with { Background = image is not null ? read with { Image = image } : (imageMissing || read.Kind == FrameBackgroundKind.Image ? null : read) };
            }

            return frame.Normalized();
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException or FormatException)
        {
            warnings.Add($"Der Rahmen wurde ignoriert: {ex.Message}");
            return null;
        }
    }

    // ---- Schreiben ----

    public static void Write(Stream output, ProjectContent content)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(content);
        using var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true, Encoding.UTF8);

        var manifest = new JsonObject
        {
            ["format"] = FormatName,
            ["formatVersion"] = CurrentVersion,
            ["appVersion"] = content.AppVersion,
            ["createdAt"] = content.CreatedAt,
            ["modifiedAt"] = content.ModifiedAt,
        };
        WriteText(zip, ManifestEntry, manifest.ToJsonString(IndentedOptions));

        var document = new JsonObject
        {
            ["width"] = content.Width,
            ["height"] = content.Height,
            ["dpiX"] = content.DpiX,
            ["dpiY"] = content.DpiY,
            ["cropRect"] = content.CropRect is { } crop ? JsonSerializer.SerializeToNode(crop, Options) : null,
            ["highlightersBehind"] = content.HighlightersBehind,
            ["metadata"] = new JsonObject
            {
                ["captureMode"] = content.Metadata.CaptureMode,
                ["windowTitle"] = content.Metadata.WindowTitle,
            },
        };

        // Bilddateien der Bildobjekte und des Rahmen-Hintergrunds stehen nicht im JSON, sondern als eigene Einträge (je Hash einmal).
        IReadOnlyCollection<ImageAsset> assets;
        using (var scope = ImageAssetScope.ForWriting())
        {
            // Nur schreiben, wenn gesetzt: Projekte ohne Rahmen bleiben unverändert (ältere Versionen ignorieren das Feld).
            if (content.Frame is { } frame)
            {
                document["frame"] = JsonSerializer.SerializeToNode(frame, Options);
            }

            document["annotations"] = JsonSerializer.SerializeToNode(content.Annotations.ToList(), Options);
            assets = [.. scope.Written];
        }

        // Nur mit Original schreiben (ohne es ließen sich die Schnitte nicht zurücknehmen); ältere Versionen ignorieren das Feld.
        var withCuts = content.Cuts.Count > 0 && content.OriginalPng is { Length: > 0 };
        if (withCuts)
        {
            document["cuts"] = WriteCuts(content.Cuts);
        }

        WriteText(zip, DocumentEntry, document.ToJsonString(Options));

        // PNG ist bereits komprimiert: kein weiteres Deflate.
        WriteBytes(zip, BaseEntry, content.BasePng, CompressionLevel.NoCompression);
        if (content.PreviewPng is { Length: > 0 } preview)
        {
            WriteBytes(zip, PreviewEntry, preview, CompressionLevel.NoCompression);
        }

        if (content.Mask is { Length: > 0 } mask)
        {
            WriteBytes(zip, MaskEntry, mask, CompressionLevel.Optimal);
        }

        if (withCuts)
        {
            WriteBytes(zip, OriginalEntry, content.OriginalPng!, CompressionLevel.NoCompression);
        }

        foreach (var asset in assets)
        {
            WriteBytes(zip, asset.EntryName, asset.Data, asset.Format == ImageAssetFormat.Svg ? CompressionLevel.Optimal : CompressionLevel.NoCompression);
        }
    }

    private static JsonArray WriteCuts(IReadOnlyList<CutOperation> cuts)
    {
        var array = new JsonArray();
        foreach (var cut in cuts)
        {
            var shifts = new JsonArray();
            foreach (var shift in cut.ObjectShifts)
            {
                shifts.Add(new JsonObject { ["id"] = shift.Id.ToString(), ["dx"] = shift.Dx, ["dy"] = shift.Dy });
            }

            array.Add(new JsonObject
            {
                ["axis"] = cut.Axis == CutAxis.Horizontal ? "horizontal" : "vertical",
                ["start"] = cut.Start,
                ["length"] = cut.Length,
                ["edge"] = cut.Style.Edge.ToString().ToLowerInvariant(),
                ["toothWidth"] = cut.Style.ToothWidth,
                ["toothHeight"] = cut.Style.ToothHeight,
                ["gap"] = cut.Style.Gap,
                ["seed"] = cut.Style.Seed,
                ["shifts"] = shifts,
            });
        }

        return array;
    }

    /// <summary>
    /// Liest den Schnittstapel streng: Ein ungültiger Eintrag macht den ganzen Stapel unbrauchbar (spätere Schnitte liegen in den
    /// Koordinaten der früheren), er wird dann mit Warnung ganz ignoriert. Das geschnittene Bild bleibt unversehrt.
    /// </summary>
    private static List<CutOperation> ReadCuts(JsonNode? node, List<string> warnings)
    {
        var result = new List<CutOperation>();
        if (node is not JsonArray array)
        {
            return result;
        }

        try
        {
            foreach (var item in array)
            {
                if (item is not JsonObject o)
                {
                    throw new FormatException("Eintrag ist kein Objekt.");
                }

                var axis = o["axis"]?.GetValue<string>() switch
                {
                    "horizontal" => CutAxis.Horizontal,
                    "vertical" => CutAxis.Vertical,
                    _ => throw new FormatException("Unbekannte Richtung."),
                };
                var edge = Enum.TryParse<CutEdgeStyle>(o["edge"]?.GetValue<string>(), ignoreCase: true, out var parsedEdge) && Enum.IsDefined(parsedEdge)
                    ? parsedEdge
                    : throw new FormatException("Unbekannte Kantenform.");
                var style = new CutStyle
                {
                    Axis = axis,
                    Edge = edge,
                    ToothWidth = o["toothWidth"]?.GetValue<int>() ?? 24,
                    ToothHeight = o["toothHeight"]?.GetValue<int>() ?? 6,
                    Gap = o["gap"]?.GetValue<int>() ?? 0,
                    Seed = o["seed"]?.GetValue<int>() ?? 1,
                }.Clamped();
                var shifts = new List<CutObjectShift>();
                if (o["shifts"] is JsonArray shiftArray)
                {
                    foreach (var s in shiftArray)
                    {
                        if (s is JsonObject so && Guid.TryParse(so["id"]?.GetValue<string>(), out var id))
                        {
                            shifts.Add(new CutObjectShift(id, so["dx"]?.GetValue<double>() ?? 0, so["dy"]?.GetValue<double>() ?? 0));
                        }
                    }
                }

                var start = o["start"]?.GetValue<int>() ?? throw new FormatException("Start fehlt.");
                var length = o["length"]?.GetValue<int>() ?? throw new FormatException("Länge fehlt.");
                if (start < 0 || length < 1 || (long)start + length > MaxDimension)
                {
                    throw new FormatException("Ungültiger Streifen.");
                }

                result.Add(new CutOperation(style, start, length) { ObjectShifts = shifts });
            }
        }
        catch (Exception ex) when (ex is FormatException or InvalidOperationException or JsonException)
        {
            warnings.Add($"Die Schnitte im Projekt sind beschädigt und wurden ignoriert: {ex.Message}");
            return [];
        }

        return result;
    }

    private static void WriteText(ZipArchive zip, string name, string text) =>
        WriteBytes(zip, name, Encoding.UTF8.GetBytes(text), CompressionLevel.Optimal);

    private static void WriteBytes(ZipArchive zip, string name, byte[] data, CompressionLevel level)
    {
        var entry = zip.CreateEntry(name, level);
        using var stream = entry.Open();
        stream.Write(data);
    }

    // ---- Lesen ----

    /// <summary>Liest ein Projekt. Ältere Versionen werden mit <paramref name="migrations"/> angehoben.</summary>
    /// <exception cref="ProjectFormatException">Datei beschädigt, unbekannt oder zu groß.</exception>
    public static ProjectContent Read(Stream input, IEnumerable<IProjectMigration>? migrations = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        var warnings = new List<string>();
        try
        {
            using var zip = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true, Encoding.UTF8);

            var manifestBytes = ReadEntry(zip, ManifestEntry, MaxManifestBytes, required: true)!;
            var documentBytes = ReadEntry(zip, DocumentEntry, MaxDocumentBytes, required: true)!;
            var manifest = JsonNode.Parse(manifestBytes) as JsonObject ?? throw new ProjectFormatException("manifest.json ist ungültig.");
            var document = JsonNode.Parse(documentBytes) as JsonObject ?? throw new ProjectFormatException("document.json ist ungültig.");

            if (manifest["format"]?.GetValue<string>() != FormatName)
            {
                throw new ProjectFormatException("Das ist keine GodSaveTheScreen-Projektdatei.");
            }

            var version = manifest["formatVersion"]?.GetValue<int>() ?? throw new ProjectFormatException("Die Formatversion fehlt.");
            version = Migrate(version, manifest, document, migrations);
            if (version > CurrentVersion)
            {
                warnings.Add($"Das Projekt stammt aus einer neueren Programmversion (Format {version}); nicht erkannte Inhalte werden ignoriert.");
            }

            var width = document["width"]?.GetValue<int>() ?? 0;
            var height = document["height"]?.GetValue<int>() ?? 0;
            if (width < 1 || height < 1 || width > MaxDimension || height > MaxDimension || (long)width * height > MaxPixels)
            {
                throw new ProjectFormatException($"Ungültige oder zu große Bildgröße ({width} × {height}).");
            }

            var baseBytes = ReadEntry(zip, BaseEntry, MaxBaseBytes, required: true)!;
            var previewBytes = ReadEntry(zip, PreviewEntry, MaxPreviewBytes, required: false);
            var maskBytes = ReadEntry(zip, MaskEntry, (long)width * height, required: false);
            if (maskBytes is not null && maskBytes.Length != width * height)
            {
                warnings.Add("Die Transparenzmaske passt nicht zur Bildgröße und wurde ignoriert.");
                maskBytes = null;
            }

            // Ohne Original lassen sich Schnitte nicht zurücknehmen: dann gelten sie als endgültig.
            var originalBytes = ReadEntry(zip, OriginalEntry, MaxBaseBytes, required: false);
            var cuts = originalBytes is null ? new List<CutOperation>() : ReadCuts(document["cuts"], warnings);
            if (cuts.Count == 0)
            {
                originalBytes = null;
            }

            var crop = document["cropRect"] is { } cropNode ? cropNode.Deserialize<PixelRect>(Options) : (PixelRect?)null;
            if (crop is { } c)
            {
                var clamped = c.Intersect(new PixelRect(0, 0, width, height));
                crop = clamped.IsEmpty || clamped == new PixelRect(0, 0, width, height) ? null : clamped;
            }

            var metadata = new DocumentMetadata(
                document["metadata"]?["captureMode"]?.GetValue<string>(),
                document["metadata"]?["windowTitle"]?.GetValue<string>());

            List<Annotation> annotations;
            FrameStyle? frame = null;
            long assetBytes = 0;
            var assetCache = new Dictionary<string, byte[]?>(StringComparer.Ordinal);
            using (ImageAssetScope.ForReading((hash, format) =>
            {
                // Kopien eines Bildes verweisen auf denselben Eintrag: nur einmal lesen und zählen.
                var name = ImageAsset.EntryNameOf(hash, format);
                if (!assetCache.TryGetValue(name, out var data))
                {
                    data = ReadEntry(zip, name, ImageAsset.MaxBytes, required: false);
                    assetBytes += data?.Length ?? 0;
                    if (assetBytes > MaxImageAssetBytes)
                    {
                        throw new ProjectFormatException("Die eingebetteten Bilder sind zu groß.");
                    }

                    assetCache[name] = data;
                }

                return data;
            }))
            {
                frame = ReadFrame(document["frame"], warnings);
                annotations = document["annotations"] is JsonArray array ? ReadAnnotations(array, warnings) : [];
            }

            return new ProjectContent
            {
                AppVersion = manifest["appVersion"]?.GetValue<string>() ?? string.Empty,
                CreatedAt = manifest["createdAt"]?.GetValue<DateTimeOffset>() ?? DateTimeOffset.Now,
                ModifiedAt = manifest["modifiedAt"]?.GetValue<DateTimeOffset>() ?? DateTimeOffset.Now,
                Width = width,
                Height = height,
                DpiX = document["dpiX"]?.GetValue<double>() ?? 96,
                DpiY = document["dpiY"]?.GetValue<double>() ?? 96,
                CropRect = crop,
                HighlightersBehind = document["highlightersBehind"]?.GetValue<bool>() ?? true,
                Frame = frame,
                Metadata = metadata,
                Annotations = annotations,
                BasePng = baseBytes,
                PreviewPng = previewBytes,
                Mask = maskBytes,
                OriginalPng = originalBytes,
                Cuts = cuts,
                Warnings = warnings,
            };
        }
        catch (ProjectFormatException)
        {
            throw;
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or InvalidOperationException or FormatException or NotSupportedException or OverflowException)
        {
            throw new ProjectFormatException("Die Projektdatei ist beschädigt.", ex);
        }
    }

    /// <summary>Liest nur die Vorschau (<c>preview.png</c>) – für die Liste „Zuletzt verwendet“; <c>null</c>, wenn keine vorhanden ist.</summary>
    public static byte[]? ReadPreview(Stream input)
    {
        ArgumentNullException.ThrowIfNull(input);
        try
        {
            using var zip = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true, Encoding.UTF8);
            return ReadEntry(zip, PreviewEntry, MaxPreviewBytes, required: false);
        }
        catch (Exception ex) when (ex is InvalidDataException or ProjectFormatException)
        {
            return null;
        }
    }

    /// <summary>Liest die Bildgröße aus dem PNG-Kopf (IHDR), ohne zu dekodieren; <c>null</c>, wenn es kein PNG ist.</summary>
    public static (int Width, int Height)? ReadPngSize(byte[] png)
    {
        ArgumentNullException.ThrowIfNull(png);
        ReadOnlySpan<byte> signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        if (png.Length < 24 || !png.AsSpan(0, 8).SequenceEqual(signature) || !png.AsSpan(12, 4).SequenceEqual("IHDR"u8))
        {
            return null;
        }

        var width = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(16, 4));
        var height = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(20, 4));
        return width > int.MaxValue || height > int.MaxValue ? null : ((int)width, (int)height);
    }

    private static int Migrate(int version, JsonObject manifest, JsonObject document, IEnumerable<IProjectMigration>? migrations)
    {
        var available = (migrations ?? []).ToList();
        while (version < CurrentVersion)
        {
            var step = available.FirstOrDefault(m => m.FromVersion == version)
                ?? throw new ProjectFormatException($"Die Projektversion {version} wird nicht mehr unterstützt.");
            step.Migrate(manifest, document);
            version = step.ToVersion;
            manifest["formatVersion"] = version;
        }

        return version;
    }

    /// <summary>Liest einen Eintrag mit festem Namen und harter Größengrenze (unabhängig von der Angabe im ZIP-Verzeichnis).</summary>
    private static byte[]? ReadEntry(ZipArchive zip, string name, long limit, bool required)
    {
        // Nur exakte Namen auf oberster Ebene; alles andere (Unterordner, "..") wird ignoriert.
        var entry = zip.Entries.FirstOrDefault(e => string.Equals(e.FullName, name, StringComparison.Ordinal));
        if (entry is null)
        {
            return required ? throw new ProjectFormatException($"Der Eintrag {name} fehlt in der Projektdatei.") : null;
        }

        if (entry.Length > limit)
        {
            throw new ProjectFormatException($"Der Eintrag {name} ist zu groß.");
        }

        using var stream = entry.Open();
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        long total = 0;
        int read;
        while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
        {
            total += read;
            if (total > limit)
            {
                throw new ProjectFormatException($"Der Eintrag {name} ist zu groß.");
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }
}
