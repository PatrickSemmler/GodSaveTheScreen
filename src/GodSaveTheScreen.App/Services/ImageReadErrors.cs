using System.IO;
using System.Runtime.InteropServices;

namespace GodSaveTheScreen.App.Services;

/// <summary>Erwartbare Fehler beim Lesen eines Bildes (Datei, Zwischenablage): melden statt als Programmfehler behandeln.</summary>
public static class ImageReadErrors
{
    public static bool IsExpected(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException
            or ExternalException or FileFormatException or ArgumentException;
}
