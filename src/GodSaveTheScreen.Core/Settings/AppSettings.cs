using GodSaveTheScreen.Core.Annotations;
using GodSaveTheScreen.Core.Capture;
using GodSaveTheScreen.Core.Emoji;
using GodSaveTheScreen.Core.Geometry;
using GodSaveTheScreen.Core.Imaging;
using GodSaveTheScreen.Core.Updates;

namespace GodSaveTheScreen.Core.Settings;

public enum ThemeSetting
{
    System,
    Light,
    Dark,
}

public enum LogLevelSetting
{
    Verbose,
    Debug,
    Information,
    Warning,
    Error,
}

/// <summary>Quelle des Ergebnisbilds bei der Fensteraufnahme.</summary>
public enum WindowSourceSetting
{
    /// <summary>Ausschnitt aus dem eingefrorenen Bild – exakt das, was sichtbar war.</summary>
    Snapshot,

    /// <summary><c>PrintWindow</c>: erfasst auch verdeckte Teile (Fallback auf den Snapshot).</summary>
    WindowContent,
}

/// <summary>Aktion bei Klick auf das Tray-Symbol.</summary>
public enum TrayClickActionSetting
{
    CaptureRectangle,
    CaptureWindow,
    CaptureFreeform,
    CaptureFullScreen,
    ShowStartWindow,
    None,
}

/// <summary>Was nach einer Bildaufnahme geschieht (nach Zwischenablage und Automatisch speichern).</summary>
public enum AfterCaptureSetting
{
    /// <summary>Editor öffnen (Standard, bisheriges Verhalten).</summary>
    Editor,

    /// <summary>Kleiner Hinweis mit Vorschau und Schaltflächen für die Ziele.</summary>
    Notification,

    /// <summary>Menü, das nach dem Ziel fragt.</summary>
    Menu,
}

public enum ImageFormatSetting
{
    Png,
    Jpeg,
    Bmp,
    Gif,
    Tiff,
    JpegXr,
}

public enum TiffCompressionSetting
{
    None,
    Lzw,
    Zip,
    Rle,
}

/// <summary>Persistierte Anwendungseinstellungen. Fehlende Felder in der Datei behalten ihre Standardwerte.</summary>
public sealed record AppSettings
{
    public const int MaxRecentEmojis = 30;

    public const string DefaultFileNamePattern = "Screenshot {date:yyyy-MM-dd} {time:HH-mm-ss}";

    // Allgemein

    /// <summary><c>System</c>, <c>de</c> oder <c>en</c>.</summary>
    public string Language { get; init; } = "System";

    public ThemeSetting Theme { get; init; } = ThemeSetting.System;

    public LogLevelSetting LogLevel { get; init; } = LogLevelSetting.Information;

    public bool Autostart { get; init; }

    /// <summary>Beim Start nur im Infobereich laufen (kein Startfenster).</summary>
    public bool StartInTray { get; init; }

    public TrayClickActionSetting TrayClickAction { get; init; } = TrayClickActionSetting.CaptureRectangle;

    // Aufnahme

    /// <summary>Mauszeiger in die Aufnahme einzeichnen.</summary>
    public bool CaptureCursor { get; init; }

    public CaptureMode DefaultMode { get; init; } = CaptureMode.Rectangle;

    /// <summary>Standard-Timer in Sekunden (0 = kein Timer).</summary>
    public int DefaultTimerSeconds { get; init; }

    /// <summary>Zuletzt eingegebener benutzerdefinierter Timer in Sekunden.</summary>
    public int CustomTimerSeconds { get; init; } = 7;

    public WindowSourceSetting WindowSource { get; init; } = WindowSourceSetting.Snapshot;

    /// <summary>Abgerundete Fensterecken (Windows 11) transparent machen.</summary>
    public bool RoundedCornersTransparent { get; init; } = true;

    /// <summary>Eigene Fenster (Start, Editor, Countdown …) von Aufnahmen ausschließen.</summary>
    public bool ExcludeOwnWindows { get; init; } = true;

    public bool ShowMagnifier { get; init; } = true;

    public bool CountdownSound { get; init; }

    /// <summary>Kantenglättung der Freiform-Auswahl.</summary>
    public bool FreeformAntiAlias { get; init; } = true;

    // Nach der Aufnahme

    /// <summary>Ziel nach der Aufnahme; fehlt der Wert in alten Dateien, bleibt es beim Editor.</summary>
    public AfterCaptureSetting AfterCapture { get; init; } = AfterCaptureSetting.Editor;

    public bool CopyToClipboard { get; init; }

    public bool AutoSave { get; init; }

    /// <summary>Zielordner für Auto-Speichern; leer = Standardordner.</summary>
    public string AutoSaveDirectory { get; init; } = string.Empty;

    public string FileNamePattern { get; init; } = DefaultFileNamePattern;

    public ImageFormatSetting AutoSaveFormat { get; init; } = ImageFormatSetting.Png;

    // Speichern (Editor)

    public int JpegQuality { get; init; } = 90;

    public bool PngInterlace { get; init; }

    public TiffCompressionSetting TiffCompression { get; init; } = TiffCompressionSetting.Lzw;

    public int JxrQuality { get; init; } = 90;

    public bool JxrLossless { get; init; }

    /// <summary>Hintergrundfarbe, auf die Transparenz bei Formaten ohne Alpha (JPEG, BMP) verrechnet wird.</summary>
    public ArgbColor FlattenBackground { get; init; } = ArgbColor.White;

    public ImageFormatSetting LastSaveFormat { get; init; } = ImageFormatSetting.Png;

    /// <summary>Zuletzt im Editor verwendeter Speicherordner; leer = Standardordner.</summary>
    public string LastSaveDirectory { get; init; } = string.Empty;

    // Werkzeuge

    /// <summary>Nach dem Zeichnen eines Objekts zum Auswahlwerkzeug wechseln.</summary>
    public bool SwitchToSelectAfterDraw { get; init; }

    /// <summary>Textmarker hinter Formen und Text zeichnen.</summary>
    public bool HighlighterBehind { get; init; } = true;

    /// <summary>Standardwerte der Formwerkzeuge (Schlüssel = Werkzeug-ID).</summary>
    public ShapeDefaultsMap ShapeDefaults { get; init; } = [];

    public TextStyle TextDefaults { get; init; } = new();

    public MarkerStyle MarkerDefaults { get; init; } = new();

    /// <summary>Letzte Konfiguration des Unschärfe-Werkzeugs.</summary>
    public BlurStyle BlurDefaults { get; init; } = new();

    /// <summary>Letzte Konfiguration des Lupen-Werkzeugs.</summary>
    public MagnifierStyle MagnifierDefaults { get; init; } = new();

    /// <summary>Letzte Konfiguration von Stift und Textmarker (Glättung, Druck).</summary>
    public FreehandStyle FreehandDefaults { get; init; } = new();

    /// <summary>Letzte Konfiguration von Bereichsauswahl und Hintergrundradierer.</summary>
    public MaskToolStyle MaskToolDefaults { get; init; } = new();

    /// <summary>Letzte Konfiguration des Emoji-Werkzeugs (Deckkraft, Standardgröße, Hautton).</summary>
    public EmojiStyle EmojiDefaults { get; init; } = new();

    /// <summary>Letzte Konfiguration des Stempelwerkzeugs.</summary>
    public StampStyle StampDefaults { get; init; } = new();

    /// <summary>Letzte Konfiguration des Sprechblasen-Werkzeugs.</summary>
    public CalloutStyle CalloutDefaults { get; init; } = new();

    /// <summary>Letzte Konfiguration des Bild-Werkzeugs (Schatten, Kontur, Deckkraft neuer Bilder).</summary>
    public ImageStyle ImageDefaults { get; init; } = new();

    /// <summary>
    /// Zuletzt genutzte Werte des Rahmen-Werkzeugs je Effekt (auch wenn der Effekt gerade aus ist); das Einschalten
    /// eines Effekts stellt sie wieder her. Ein neutraler Wert bedeutet „noch nie genutzt“ (eingebauter Standard).
    /// </summary>
    public FrameStyle FrameDefaults { get; init; } = new();

    /// <summary>Letzte Konfiguration des Werkzeugs „Ausschneiden“ (Richtung, Kantenform, Zackenmaß, Lücke, Muster).</summary>
    public CutStyle CutDefaults { get; init; } = new();

    /// <summary>Zuletzt verwendete Emojis (Sequenz), neueste zuerst, höchstens <see cref="MaxRecentEmojis"/>.</summary>
    public StringList EmojiRecent { get; init; } = [];

    /// <summary>Favorisierte Emojis (Sequenz) in der Reihenfolge des Hinzufügens.</summary>
    public StringList EmojiFavorites { get; init; } = [];

    /// <summary>Benutzer-Vorlagen je Werkzeug (Schlüssel = Werkzeug-ID).</summary>
    public ToolPresetMap ToolPresets { get; init; } = [];

    /// <summary>Die mitgelieferten Vorlagen wurden einmalig angelegt.</summary>
    public bool PresetsSeeded { get; init; }

    /// <summary>Nummer des ersten Markers in einem Bild.</summary>
    public int MarkerStartNumber { get; init; } = 1;

    /// <summary>Zuletzt verwendete Schriften (Familienname), neueste zuerst.</summary>
    public StringList RecentFonts { get; init; } = [];

    /// <summary>Zuletzt verwendete Farben (<c>#AARRGGBB</c>), neueste zuerst.</summary>
    public StringList RecentColors { get; init; } = [];

    /// <summary>Der einmalige Erststart-Hinweis wurde angezeigt.</summary>
    public bool FirstRunHintShown { get; init; }

    /// <summary>Auf-/Zugeklappt-Zustand der Abschnitte im Eigenschaftenpanel (fehlender Schlüssel = Vorgabe des Abschnitts).</summary>
    public PanelSectionMap PanelSections { get; init; } = [];

    /// <summary>Zuletzt genutzte Größe des Editorfensters; <c>null</c> = noch nie gemerkt (Größe richtet sich nach dem Bild).</summary>
    public EditorWindowPlacement? EditorWindow { get; init; }

    // Globale Hotkeys (Format siehe HotkeyGesture; leer = nicht belegt)

    public string HotkeyRectangle { get; init; } = "Ctrl+Shift+D1";

    public string HotkeyWindow { get; init; } = "Ctrl+Shift+D2";

    public string HotkeyFreeform { get; init; } = "Ctrl+Shift+D3";

    public string HotkeyFullScreen { get; init; } = "Ctrl+Shift+D4";

    /// <summary>Hotkey „Text aufnehmen“ (Texterkennung).</summary>
    public string HotkeyText { get; init; } = "Ctrl+Shift+D5";

    /// <summary>Hotkey „Scroll-Aufnahme“.</summary>
    public string HotkeyScroll { get; init; } = "Ctrl+Shift+D6";

    /// <summary>Hotkey „Letzten Bereich aufnehmen“.</summary>
    public string HotkeyLastRegion { get; init; } = "Ctrl+Shift+D7";

    /// <summary>Hotkey „Bereich mit fester Größe“.</summary>
    public string HotkeyFixedSize { get; init; } = "Ctrl+Shift+D8";

    /// <summary>Favoriten für feste Aufnahmegrößen (Pixel), die Leiste der Bereichsauswahl bietet sie an.</summary>
    public FixedSizeList FixedSizes { get; init; } = FixedSizeList.Default();

    /// <summary>Zuletzt genutzte feste Größe; <c>null</c> = noch nie genutzt (1280 × 720).</summary>
    public SizeI? LastFixedSize { get; init; }

    /// <summary>Scroll-Aufnahme: zuerst an den Anfang des Inhalts scrollen (sonst ab der aktuellen Position).</summary>
    public bool ScrollCaptureToStart { get; init; }

    /// <summary>Scroll-Aufnahme: Wartezeit in Millisekunden nach dem Stillstand für nachladende Seiten (0–2000).</summary>
    public int ScrollExtraWaitMs { get; init; } = 150;

    /// <summary>Sprache der Texterkennung (BCP-47, z. B. <c>de-DE</c>); leer = automatisch (Profilsprachen von Windows).</summary>
    public string OcrLanguage { get; init; } = string.Empty;

    // Update-Hinweis (nur Hinweis mit Link; die App lädt und installiert nichts)

    /// <summary>Zustimmung zur täglichen Prüfung der GitHub-Releases; ohne Zustimmung (<c>NotAsked</c>, <c>Disabled</c>) gibt es keine Verbindung.</summary>
    public UpdateCheckSetting UpdateCheck { get; init; } = UpdateCheckSetting.NotAsked;

    /// <summary>Zeitpunkt der letzten erfolgreichen Prüfung (UTC); <c>null</c> = noch nie.</summary>
    public DateTimeOffset? LastUpdateCheckUtc { get; init; }

    /// <summary>ETag der letzten Antwort (für <c>If-None-Match</c>, schont den Grenzwert von GitHub).</summary>
    public string? UpdateEtag { get; init; }

    /// <summary>Neueste bekannte Version (Tag der letzten Antwort), auch ohne neue Abfrage anzeigbar.</summary>
    public string? LatestKnownVersion { get; init; }

    /// <summary>Seite des neuesten Releases (bereits auf das eigene Repository geprüft).</summary>
    public string? LatestReleaseUrl { get; init; }

    /// <summary>Version, für die der Hinweis unterdrückt wird („Diese Version überspringen“); eine neuere meldet sich wieder.</summary>
    public string? SkippedUpdateVersion { get; init; }

    /// <summary>Version, für die die Tray-Meldung schon erschien (je Version einmal).</summary>
    public string? NotifiedUpdateVersion { get; init; }

    /// <summary>
    /// Ersetzt Werte, die beim Lesen einer älteren Datei als <c>null</c> ankommen (der JSON-Deserialisierer
    /// übernimmt die Standardwerte fehlender Felder nicht in jedem Fall), durch Standardwerte.
    /// </summary>
    public AppSettings Normalized()
    {
        var shapes = new ShapeDefaultsMap();
        foreach (var (key, style) in ShapeDefaults ?? [])
        {
            shapes[key] = style is null ? new ShapeStyle() : style with { Stroke = style.Stroke ?? StrokeStyle.Default, Shadow = style.Shadow ?? ShadowStyle.None };
        }

        var text = TextDefaults ?? new TextStyle();
        var marker = MarkerDefaults ?? new MarkerStyle();
        var blur = BlurDefaults ?? new BlurStyle();
        var magnifier = MagnifierDefaults ?? new MagnifierStyle();
        var freehand = FreehandDefaults ?? new FreehandStyle();
        var emoji = EmojiDefaults ?? new EmojiStyle();
        var stamp = StampDefaults ?? new StampStyle();
        var callout = CalloutDefaults ?? new CalloutStyle();
        var presets = new ToolPresetMap();
        foreach (var (key, list) in ToolPresets ?? [])
        {
            presets[key] = new ToolPresetList((list ?? []).Where(p => p is not null && PresetNames.IsValid(p.Name)).Select(p => p.Frame is { Background.Image: not null } ? p with { Frame = p.Frame.WithoutImage() } : p));
        }

        return this with
        {
            ToolPresets = presets,
            BlurDefaults = blur,
            FreehandDefaults = freehand,
            MaskToolDefaults = MaskToolDefaults ?? new MaskToolStyle(),
            MagnifierDefaults = magnifier with { Border = magnifier.Border ?? new MagnifierStyle().Border },
            ShapeDefaults = shapes,
            EmojiDefaults = emoji with { DefaultSize = emoji.DefaultSize > 0 ? emoji.DefaultSize : 96, Shadow = emoji.Shadow ?? ShadowStyle.None },
            StampDefaults = stamp with
            {
                Text = stamp.Text ?? string.Empty,
                FontFamilyName = stamp.FontFamilyName ?? new StampStyle().FontFamilyName,
                FontSize = stamp.FontSize > 0 ? stamp.FontSize : new StampStyle().FontSize,
            },
            CalloutDefaults = callout.Normalized(),
            ImageDefaults = (ImageDefaults ?? new ImageStyle()).Normalized(),
            FrameDefaults = (FrameDefaults ?? new FrameStyle()).WithoutImage().Clamped(),
            CutDefaults = (CutDefaults ?? new CutStyle()).Clamped(),
            UpdateCheck = Enum.IsDefined(UpdateCheck) ? UpdateCheck : UpdateCheckSetting.NotAsked,
            EmojiRecent = EmojiRecent ?? [],
            EmojiFavorites = EmojiFavorites ?? [],
            RecentColors = RecentColors ?? [],
            RecentFonts = RecentFonts ?? [],
            PanelSections = PanelSections ?? [],
            EditorWindow = EditorWindow is { IsValid: true } ? EditorWindow : null,
            TextDefaults = text with { Stroke = text.Stroke ?? new StrokeStyle(ArgbColor.White, 0), FontFamilyName = text.FontFamilyName ?? "Segoe UI", Shadow = text.Shadow ?? ShadowStyle.None },
            MarkerDefaults = marker with { Stroke = marker.Stroke ?? new StrokeStyle(ArgbColor.White, 2), FontFamilyName = marker.FontFamilyName ?? "Segoe UI", Shadow = marker.Shadow ?? ShadowStyle.None },
            FileNamePattern = FileNamePattern ?? DefaultFileNamePattern,
            AutoSaveDirectory = AutoSaveDirectory ?? string.Empty,
            OcrLanguage = OcrLanguage ?? string.Empty,
            HotkeyText = HotkeyText ?? "Ctrl+Shift+D5",
            HotkeyScroll = HotkeyScroll ?? "Ctrl+Shift+D6",
            HotkeyLastRegion = HotkeyLastRegion ?? "Ctrl+Shift+D7",
            HotkeyFixedSize = HotkeyFixedSize ?? "Ctrl+Shift+D8",
            FixedSizes = FixedSizes is null ? FixedSizeList.Default() : FixedSizeList.Sanitize(FixedSizes),
            LastFixedSize = LastFixedSize is { IsValid: true, Width: <= FixedSizeList.MaxEdge, Height: <= FixedSizeList.MaxEdge } ? LastFixedSize : null,
            ScrollExtraWaitMs = Math.Clamp(ScrollExtraWaitMs, 0, 2000),
            LastSaveDirectory = LastSaveDirectory ?? string.Empty,
        };
    }

    public string GetHotkey(CaptureMode mode) => mode switch
    {
        CaptureMode.Rectangle => HotkeyRectangle,
        CaptureMode.Window => HotkeyWindow,
        CaptureMode.Freeform => HotkeyFreeform,
        CaptureMode.Text => HotkeyText,
        CaptureMode.Scrolling => HotkeyScroll,
        CaptureMode.LastRegion => HotkeyLastRegion,
        CaptureMode.FixedSize => HotkeyFixedSize,
        _ => HotkeyFullScreen,
    };

    public AppSettings WithHotkey(CaptureMode mode, string gesture) => mode switch
    {
        CaptureMode.Rectangle => this with { HotkeyRectangle = gesture },
        CaptureMode.Window => this with { HotkeyWindow = gesture },
        CaptureMode.Freeform => this with { HotkeyFreeform = gesture },
        CaptureMode.Text => this with { HotkeyText = gesture },
        CaptureMode.Scrolling => this with { HotkeyScroll = gesture },
        CaptureMode.LastRegion => this with { HotkeyLastRegion = gesture },
        CaptureMode.FixedSize => this with { HotkeyFixedSize = gesture },
        _ => this with { HotkeyFullScreen = gesture },
    };
}
