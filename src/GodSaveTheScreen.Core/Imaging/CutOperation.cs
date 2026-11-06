namespace GodSaveTheScreen.Core.Imaging;

/// <summary>Richtung des Schnitts: <see cref="Horizontal"/> entfernt einen waagerechten Streifen (Zeilen), <see cref="Vertical"/> einen senkrechten (Spalten).</summary>
public enum CutAxis
{
    Horizontal,
    Vertical,
}

/// <summary>Form der Schnittkanten.</summary>
public enum CutEdgeStyle
{
    /// <summary>Gerade Kante.</summary>
    Straight,

    /// <summary>Zufällig ausgerissen (gleiches Muster wie die Risskante des Rahmens).</summary>
    Torn,

    /// <summary>Sägezahn.</summary>
    Sawtooth,

    /// <summary>Sinuswelle.</summary>
    Wave,
}

/// <summary>
/// Aussehen eines Schnitts (auch die zuletzt genutzten Werte des Werkzeugs): Richtung, Kantenform, Zackenmaß, Lücke und das
/// Zufallsmuster der Risskante.
/// </summary>
public sealed record CutStyle
{
    public const int MaxGap = 512;
    public const int MaxTooth = 512;

    public CutAxis Axis { get; init; } = CutAxis.Horizontal;

    public CutEdgeStyle Edge { get; init; } = CutEdgeStyle.Torn;

    /// <summary>Mittlere Zackenbreite in Pixeln (Länge einer Welle bzw. eines Zahns).</summary>
    public int ToothWidth { get; init; } = 24;

    /// <summary>Tiefe der Kante in Pixeln (Ausschlag zur Mitte hin).</summary>
    public int ToothHeight { get; init; } = 6;

    /// <summary>Transparente Lücke zwischen den beiden Teilen in Pixeln.</summary>
    public int Gap { get; init; } = 12;

    /// <summary>Muster der Risskante (nur zusammen mit den übrigen Werten wirksam).</summary>
    public int Seed { get; init; } = 1;

    /// <summary>Werte in den zulässigen Bereich bringen.</summary>
    public CutStyle Clamped() => this with
    {
        Axis = Enum.IsDefined(Axis) ? Axis : CutAxis.Horizontal,
        Edge = Enum.IsDefined(Edge) ? Edge : CutEdgeStyle.Torn,
        ToothWidth = Math.Clamp(ToothWidth, 2, MaxTooth),
        ToothHeight = Math.Clamp(ToothHeight, 0, MaxTooth),
        Gap = Math.Clamp(Gap, 0, MaxGap),
    };
}

/// <summary>Tatsächlicher Versatz eines Objekts durch einen Schnitt (Bildpixel).</summary>
public readonly record struct CutObjectShift(Guid Id, double Dx, double Dy);

/// <summary>
/// Ein Schnitt: der Streifen <see cref="Start"/> bis <see cref="Start"/> + <see cref="Length"/> (Zeilen bei waagerechtem, Spalten bei
/// senkrechtem Schnitt) im Bild <b>vor</b> diesem Schnitt wird entfernt. Mit dem Original und dem Stapel aller Schnitte ist das
/// Bild eindeutig reproduzierbar (Zufall nur über <see cref="CutStyle.Seed"/>).
/// </summary>
public sealed record CutOperation(CutStyle Style, int Start, int Length)
{
    /// <summary>Objekte, die der Schnitt verschoben hat (nur die mit Versatz ≠ 0), damit die Rücknahme sie zurückstellen kann.</summary>
    public IReadOnlyList<CutObjectShift> ObjectShifts { get; init; } = [];

    public CutAxis Axis => Style.Axis;

    public int End => Start + Length;

    /// <summary>Lücke, die tatsächlich entsteht (ohne Streifen kein Sinn, aber nie negativ).</summary>
    public int Gap => Math.Max(0, Style.Gap);

    /// <summary>Wertgleichheit ohne die Objektversätze (die gehören zur Rücknahme, nicht zur Form des Schnitts).</summary>
    public bool SameCut(CutOperation? other) => other is not null && Style == other.Style && Start == other.Start && Length == other.Length;
}
