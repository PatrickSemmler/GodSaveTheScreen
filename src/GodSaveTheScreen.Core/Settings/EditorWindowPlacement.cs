namespace GodSaveTheScreen.Core.Settings;

/// <summary>Zuletzt genutzte Größe (in geräteunabhängigen Pixeln) und Zustand des Editorfensters.</summary>
public sealed record EditorWindowPlacement(double Width, double Height, bool Maximized)
{
    /// <summary>Gültig, wenn beide Maße endlich und positiv sind.</summary>
    public bool IsValid => double.IsFinite(Width) && double.IsFinite(Height) && Width > 0 && Height > 0;

    /// <summary>Begrenzt die Größe auf den sichtbaren Arbeitsbereich des Zielmonitors, mindestens aber auf die Mindestgröße.</summary>
    public (double Width, double Height) FitTo(double workAreaWidth, double workAreaHeight, double minWidth, double minHeight) =>
        (Math.Clamp(Width, minWidth, Math.Max(minWidth, workAreaWidth)),
         Math.Clamp(Height, minHeight, Math.Max(minHeight, workAreaHeight)));
}
