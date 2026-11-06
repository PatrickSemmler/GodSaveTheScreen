namespace GodSaveTheScreen.Core.Capture;

public enum CaptureMode
{
    Rectangle,
    Window,
    FullScreen,
    Freeform,

    /// <summary>Text aus einem Bereich erkennen (Ergebnisfenster statt Editor); steht am Ende, damit gespeicherte Werte gültig bleiben.</summary>
    Text,

    /// <summary>Scroll-Aufnahme: langer Inhalt als ein Bild; steht am Ende, damit gespeicherte Werte gültig bleiben.</summary>
    Scrolling,

    /// <summary>Letzten Bereich erneut aufnehmen (feste Bildschirmposition); steht am Ende, damit gespeicherte Werte gültig bleiben.</summary>
    LastRegion,

    /// <summary>Bereich mit fester Pixelgröße, der nur noch positioniert wird; steht am Ende, damit gespeicherte Werte gültig bleiben.</summary>
    FixedSize,
}
