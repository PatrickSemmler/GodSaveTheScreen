using GodSaveTheScreen.Core.Geometry;

namespace GodSaveTheScreen.Core.Settings;

/// <summary>Liste fester Aufnahmegrößen (Favoriten) mit Wertgleichheit, damit Einstellungen sich korrekt vergleichen lassen.</summary>
public sealed class FixedSizeList : List<SizeI>
{
    /// <summary>Höchstzahl der Favoriten.</summary>
    public const int MaxCount = 12;

    /// <summary>Größte erlaubte Kantenlänge einer gemerkten Größe (Schutz vor unsinnigen Werten in der Datei).</summary>
    public const int MaxEdge = 65536;

    public FixedSizeList()
    {
    }

    public FixedSizeList(IEnumerable<SizeI> source)
        : base(source)
    {
    }

    /// <summary>Vorbelegung neuer Installationen.</summary>
    public static FixedSizeList Default() =>
        [new SizeI(800, 600), new SizeI(1024, 768), new SizeI(1280, 720), new SizeI(1920, 1080)];

    /// <summary>Entfernt ungültige und doppelte Einträge und begrenzt die Anzahl.</summary>
    public static FixedSizeList Sanitize(IEnumerable<SizeI>? source) =>
        new((source ?? []).Where(s => s.IsValid && s.Width <= MaxEdge && s.Height <= MaxEdge).Distinct().Take(MaxCount));

    public override bool Equals(object? obj) => obj is FixedSizeList other && this.SequenceEqual(other);

    public override int GetHashCode() => Count;
}
