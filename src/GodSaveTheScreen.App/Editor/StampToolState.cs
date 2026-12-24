using GodSaveTheScreen.App.Resources;
using GodSaveTheScreen.Core.Annotations;
using GodSaveTheScreen.Core.Geometry;
using GodSaveTheScreen.Core.Settings;

namespace GodSaveTheScreen.App.Editor;

/// <summary>Letzte Konfiguration des Stempelwerkzeugs (<see cref="AppSettings.StampDefaults"/>); jede Änderung wird gespeichert.</summary>
public sealed class StampToolState
{
    private readonly ISettingsService _settings;

    public StampToolState(ISettingsService settings) => _settings = settings;

    public event EventHandler? Changed;

    public StampStyle Style
    {
        get => _settings.Current.StampDefaults ?? new StampStyle();
        set
        {
            if (value == Style)
            {
                return;
            }

            _settings.Current = _settings.Current with { StampDefaults = value };
            _ = _settings.SaveAsync();
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Text des nächsten Stempels (zuletzt gestempelter Text bzw. Schnellauswahl).</summary>
    public string Text
    {
        get => string.IsNullOrWhiteSpace(Style.Text) ? Strings.Stamp_Text_Approved : Style.Text;
        set
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                Style = Style with { Text = value };
            }
        }
    }

    /// <summary>Neuer Stempel mit den Standardwerten und einem neuen Abnutzungsmuster, mittig auf <paramref name="center"/>.</summary>
    public StampAnnotation Create(PointD center)
    {
        var stamp = new StampAnnotation { Center = center, Seed = NewSeed() };
        Apply(stamp, Style with { Text = Text });
        return stamp;
    }

    /// <summary>
    /// Überträgt alle Werte der Vorgabe bzw. Vorlage auf den Stempel, auch Text und Neigung (leerer Text bleibt unverändert).
    /// Mitte und Abnutzungsmuster bleiben erhalten.
    /// </summary>
    public static void Apply(StampAnnotation target, StampStyle style)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(style);
        style = Normalize(style);
        if (!string.IsNullOrWhiteSpace(style.Text) && target.Text != style.Text)
        {
            target.Text = style.Text;
        }

        target.FontFamilyName = style.FontFamilyName;
        target.FontWeight = style.FontWeight;
        target.FontStyle = style.FontStyle;
        target.FontStretch = style.FontStretch;
        target.Decorations = style.Decorations;
        target.FontSize = style.FontSize;
        target.Color = style.Color;
        target.FrameShape = style.FrameShape;
        target.FrameThickness = style.FrameThickness;
        target.Wear = style.Wear;
        target.Rotation = style.Rotation;
        target.InkBlend = style.InkBlend;
        target.Opacity = style.Opacity;
    }

    /// <summary>Begrenzt die Werte auf die erlaubten Bereiche (Vorlagen aus den Einstellungen können von Hand geändert sein).</summary>
    public static StampStyle Normalize(StampStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        return style with
        {
            Text = style.Text ?? string.Empty,
            FontFamilyName = string.IsNullOrWhiteSpace(style.FontFamilyName) ? StampAnnotation.DefaultFontFamily : style.FontFamilyName,
            FontSize = Math.Clamp(style.FontSize, StampAnnotation.MinFontSize, StampAnnotation.MaxFontSize),
            FrameThickness = Math.Clamp(style.FrameThickness, 0, StampAnnotation.MaxFrameThickness),
            Wear = Math.Clamp(style.Wear, 0, StampAnnotation.MaxWear),
            Rotation = Math.Clamp(style.Rotation, -180, 180),
            Opacity = Math.Clamp(style.Opacity, 0, 1),
        };
    }

    /// <summary>Startwert für ein neues Abnutzungsmuster.</summary>
    public static int NewSeed() => Random.Shared.Next(1, int.MaxValue);
}

/// <summary>
/// Mitgelieferte Stempelvorlagen (im Code, nicht änderbar oder löschbar): die häufigen Stempeltexte in der Sprache der
/// Oberfläche, jeweils mit passendem Aussehen. Sie ersetzen die frühere Schnellauswahl der Texte.
/// </summary>
public static class StampPresets
{
    private static readonly ArgbColor Red = ArgbColor.FromRgb(0xC6, 0x28, 0x28);

    /// <summary>Eingebaute Vorlagen; Namen und Texte kommen lokalisiert aus den Strings.</summary>
    public static IReadOnlyList<ToolPreset> BuiltIn =>
    [
        Create(Strings.Stamp_Text_Approved, ArgbColor.FromRgb(0x2E, 0x7D, 0x32), StampFrameShape.DoubleLine, rotation: -8),
        Create(Strings.Stamp_Text_Done, ArgbColor.FromRgb(0x15, 0x65, 0xC0), StampFrameShape.Rounded, rotation: -5),
        Create(Strings.Stamp_Text_Confidential, Red, StampFrameShape.Rectangle, rotation: -8, thickness: 6),
        Create(Strings.Stamp_Text_Draft, ArgbColor.FromRgb(0x61, 0x61, 0x61), StampFrameShape.Rectangle, rotation: -12, wear: 60),
        Create(Strings.Stamp_Text_Rejected, Red, StampFrameShape.DoubleLine, rotation: 8),
        Create(Strings.Stamp_Text_Important, ArgbColor.FromRgb(0xE6, 0x51, 0x00), StampFrameShape.Oval, rotation: -6),
    ];

    /// <summary>Der Name gehört zu einer eingebauten Vorlage.</summary>
    public static bool IsBuiltInName(string? name) => BuiltIn.Any(p => PresetNames.AreSame(p.Name, name));

    private static ToolPreset Create(string text, ArgbColor color, StampFrameShape shape, double rotation, double thickness = 5, double wear = 50) => new()
    {
        Name = text,
        Stamp = new StampStyle { Text = text, Color = color, FrameShape = shape, Rotation = rotation, FrameThickness = thickness, Wear = wear },
    };
}
