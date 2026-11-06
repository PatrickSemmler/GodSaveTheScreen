using System.Globalization;

namespace GodSaveTheScreen.Core.Updates;

/// <summary>
/// Versionsnummer im vierstelligen Schema des Projekts (<c>Major.Minor.Patch.Fix</c>). Ein vorangestelltes <c>v</c> ist erlaubt
/// (Tag-Format <c>v1.10.2.0</c>), drei Stellen werden mit <c>.0</c> ergänzt. Alles andere (Suffixe wie <c>-beta</c>, nicht numerische
/// oder zu viele Teile, negative Zahlen) ist ungültig und wird ignoriert.
/// </summary>
public readonly record struct AppVersionNumber(int Major, int Minor, int Patch, int Fix) : IComparable<AppVersionNumber>
{
    /// <summary>Größte erlaubte Stelle (Schutz gegen Überläufe aus Fremddaten).</summary>
    public const int MaxPart = 1_000_000;

    public static bool operator <(AppVersionNumber left, AppVersionNumber right) => left.CompareTo(right) < 0;

    public static bool operator >(AppVersionNumber left, AppVersionNumber right) => left.CompareTo(right) > 0;

    public static bool operator <=(AppVersionNumber left, AppVersionNumber right) => left.CompareTo(right) <= 0;

    public static bool operator >=(AppVersionNumber left, AppVersionNumber right) => left.CompareTo(right) >= 0;

    /// <summary>Liest eine Versionsnummer; <c>null</c>, wenn der Text keine gültige ist.</summary>
    public static AppVersionNumber? TryParse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var span = text.AsSpan().Trim();
        if (span.Length > 0 && (span[0] == 'v' || span[0] == 'V'))
        {
            span = span[1..];
        }

        var parts = span.ToString().Split('.');
        if (parts.Length is < 3 or > 4)
        {
            return null;
        }

        var numbers = new int[4];
        for (var i = 0; i < parts.Length; i++)
        {
            // Nur Ziffern: kein Vorzeichen, keine Leerzeichen, keine Suffixe.
            if (parts[i].Length == 0 || parts[i].Length > 7 || !parts[i].All(char.IsAsciiDigit)
                || !int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i]) || numbers[i] > MaxPart)
            {
                return null;
            }
        }

        return new AppVersionNumber(numbers[0], numbers[1], numbers[2], numbers[3]);
    }

    /// <summary>Die Version einer <see cref="Version"/> (Assembly-Version); fehlende Stellen zählen als 0.</summary>
    public static AppVersionNumber FromVersion(Version version)
    {
        ArgumentNullException.ThrowIfNull(version);
        return new AppVersionNumber(Math.Max(0, version.Major), Math.Max(0, version.Minor), Math.Max(0, version.Build), Math.Max(0, version.Revision));
    }

    public int CompareTo(AppVersionNumber other)
    {
        var result = Major.CompareTo(other.Major);
        if (result != 0)
        {
            return result;
        }

        result = Minor.CompareTo(other.Minor);
        if (result != 0)
        {
            return result;
        }

        result = Patch.CompareTo(other.Patch);
        return result != 0 ? result : Fix.CompareTo(other.Fix);
    }

    /// <summary>Immer vierstellig, z. B. <c>1.10.2.0</c>.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Major}.{Minor}.{Patch}.{Fix}");
}
