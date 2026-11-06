namespace GodSaveTheScreen.Core.Imaging;

/// <summary>
/// Kantenprofil eines Schnitts: je Spalte (bzw. Zeile) der Versatz der Naht gegen die Schnittkante, in Pixeln. Positive Werte
/// verschieben die Naht in den entfernten Streifen hinein. Deterministisch.
/// </summary>
public static class CutEdgeProfile
{
    /// <summary>Größter Betrag des Versatzes: höchstens die halbe Streifenbreite, damit nie auf nicht vorhandene Pixel zugegriffen wird.</summary>
    public static double Amplitude(CutStyle style, int stripLength) =>
        style.Edge == CutEdgeStyle.Straight ? 0 : Math.Min(Math.Max(0, style.ToothHeight), stripLength / 2.0);

    /// <summary>
    /// Versätze für <paramref name="count"/> Spalten (Zeilen). <paramref name="side"/> 0 = Ende des vorderen Teils, 1 = Anfang des
    /// hinteren Teils (bei Lücke ein eigenes Muster, ohne Lücke dasselbe, damit beide Teile nahtlos ineinandergreifen).
    /// </summary>
    public static double[] Offsets(CutStyle style, int stripLength, int count, int side)
    {
        var offsets = new double[Math.Max(0, count)];
        var amplitude = Amplitude(style, stripLength);
        if (amplitude <= 0 || offsets.Length == 0)
        {
            return offsets;
        }

        var width = Math.Max(2, style.ToothWidth);
        switch (style.Edge)
        {
            case CutEdgeStyle.Sawtooth:
            {
                // Steigt über die Zahnbreite linear an und fällt dann zurück; die Seite 1 ist um einen halben Zahn versetzt.
                var shift = side == 0 ? 0 : width / 2.0;
                for (var i = 0; i < offsets.Length; i++)
                {
                    var phase = (i + shift) % width / width;
                    offsets[i] = amplitude * ((2 * phase) - 1);
                }

                break;
            }

            case CutEdgeStyle.Wave:
            {
                var period = width * 2.0;
                var shift = side == 0 ? 0 : width / 2.0;
                for (var i = 0; i < offsets.Length; i++)
                {
                    offsets[i] = amplitude * Math.Sin(2 * Math.PI * (i + shift) / period);
                }

                break;
            }

            case CutEdgeStyle.Torn:
            {
                // Gleiches Zufallsmuster wie die Risskante des Rahmens; Tiefen 0..Amplitude, zur Mitte hin verschoben.
                var profile = FrameGeometry.TornProfile(offsets.Length, amplitude, width, style.Seed + side, 0);
                var knots = new List<(double Position, double Depth)>(profile.Count + 2) { (0, 0) };
                knots.AddRange(profile);
                knots.Add((offsets.Length, 0));
                var segment = 0;
                for (var i = 0; i < offsets.Length; i++)
                {
                    while (segment < knots.Count - 2 && knots[segment + 1].Position <= i)
                    {
                        segment++;
                    }

                    var (p0, d0) = knots[segment];
                    var (p1, d1) = knots[segment + 1];
                    var t = p1 > p0 ? Math.Clamp((i - p0) / (p1 - p0), 0, 1) : 0;
                    offsets[i] = d0 + ((d1 - d0) * t) - (amplitude / 2);
                }

                break;
            }
        }

        return offsets;
    }
}
