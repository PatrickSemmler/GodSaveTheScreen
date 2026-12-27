# GodSaveTheScreen

Screenshot- und Annotationstool, .NET 10 / C# / WPF (MVVM). Umsetzungsplan: `docs/Umsetzungsplan.md`, Meilensteine: `docs/meilensteine/` (beide nur lokal, per `.gitignore` nicht im Repository).

- Sprache für Doku und UI-Texte: Deutsch (UI zusätzlich Englisch über `.resx`)
- Commit-Nachrichten auf Englisch, Präfix nach Art der Änderung: `Feature:`, `Fix:`, `Docs:`, `Chore:` (ältere Commits sind deutsch)
- Arbeit erfolgt meilensteinweise; vor Beginn das jeweilige Meilenstein-Dokument lesen und Checkboxen beim Abschluss abhaken

## Versionierung
- Version vierstellig (`Major.Minor.Patch.Fix`) in `Directory.Build.props` (`<Version>`); `build/release.ps1` akzeptiert nur dieses Format
- Bei jedem Commit mit Code-/Funktionsänderung im selben Commit erhöhen:
  - Sehr umfangreiche Änderungen: 1. Stelle erhöhen
  - Neues Feature: 2. Stelle erhöhen
  - Bestehendes Feature erweitert / geändert: 3. Stelle erhöhen
  - Bugfix: 4. Stelle erhöhen
- Alle Stellen hinter der erhöhten Stelle auf 0 setzen (z. B. 1.2.3.4 + neues Feature → 1.3.0.0)
- Neue Version im Eintrag der Änderungshistorie angeben (Zeile **Version**)

## Agent-Architekturdoku
- Pfad: `docs/agent/architecture.md` (Index auf weitere Dateien in `docs/agent/`)
- Lesen vor: Änderungen an Modulstruktur, Abhängigkeiten, übergreifenden Features; bei Unsicherheit über Konventionen
- Pflicht: Bei Änderung von Modulstruktur, Abhängigkeiten oder Konventionen die Doku im selben Commit aktualisieren (Skill `agent-architecture-doc`)
- Stand: M0–M13 gegen den Code verifiziert (Skill bei Änderungen im Update-Modus nutzen)

## Verbesserungsliste (Skill `find-improvements`)
- Datei: `Verbesserungsliste.html` im Projektstamm (eigenständig, `file://`-tauglich)
- Nach jeder umgesetzten Änderung: Status-Badge des Eintrags auf „In Arbeit“ bzw. „Erledigt“ setzen (CSS-Klasse `badge-inprogress` / `badge-erledigt` UND Text), Datum im Kopf und Footer aktualisieren; Zähler und Fortschrittsbalken berechnet das eingebettete JavaScript
- IDs sind stabil, nie neu vergeben; nicht mehr zutreffende Punkte auf „Obsolet“ setzen statt löschen
- Pro Änderungspunkt ein eigener Commit (Code + Liste + Eintrag in der Änderungshistorie zusammen)
- Tests: `dotnet test GodSaveTheScreen.slnx` im Solution-Root (Microsoft.Testing.Platform); bei laufender App mit `-p:ArtifactsPath=C:/Temp/gsts-art`
- Baseline 19.10.2026: Core.Tests 266 grün; App.Tests 448, 1 Fehler (inzwischen behoben, #5)

## Änderungshistorie

### Settings-Speichern fängt IO-Fehler ab – 19.10.2026
- **Kategorie**: Stabilität
- **Verbesserungsliste-ID**: #1
- **Geänderte Dateien**: `src/GodSaveTheScreen.Core/Settings/JsonSettingsService.cs`, `tests/GodSaveTheScreen.Core.Tests/JsonSettingsServiceTests.cs`
- **Was wurde gemacht**: `SaveAsync` fängt `IOException`/`UnauthorizedAccessException` und protokolliert sie
- **Warum**: Aufrufer starten `SaveAsync` fire-and-forget (`_ = ...`); Fehler waren unbeobachtet und unsichtbar
- **Seiteneffekte / Hinweise**: `SaveAsync` wirft bei diesen Fehlern nicht mehr; der Benutzer bekommt keine Meldung, nur Log-Eintrag

### Instabilen Cache-Test repariert – 19.10.2026
- **Kategorie**: Technik
- **Verbesserungsliste-ID**: #5
- **Geänderte Dateien**: `src/GodSaveTheScreen.Rendering/RegionEffects.cs`, `tests/GodSaveTheScreen.App.Tests/M11Tests.cs`
- **Was wurde gemacht**: `EffectCache.CountFor(baseId)` ergänzt; der Test prüft nur noch Einträge des eigenen Bildes und ruft `RemoveImage` nicht mehr selbst auf (das hatte die Prüfung von `Dispose` verdeckt)
- **Warum**: Vergleich des globalen Zählers von `EffectCache.Shared` war durch parallele Tests unzuverlässig
- **Seiteneffekte / Hinweise**: App.Tests 448/448 grün in 3 Läufen

### Drag-Temp-Dateien werden aufgeräumt – 19.10.2026
- **Kategorie**: Stabilität
- **Verbesserungsliste-ID**: #2
- **Geänderte Dateien**: `src/GodSaveTheScreen.App/Services/DragTempFiles.cs` (neu), `App.xaml.cs`, `ViewModels/EditorViewModel.cs`, `tests/GodSaveTheScreen.App.Tests/DragTempFilesTests.cs` (neu), `docs/agent/architecture.md`
- **Was wurde gemacht**: Beim Start löscht ein Hintergrund-Task PNGs älter als 1 Tag im Drag-Temp-Ordner
- **Warum**: Die Dateien aus „Bild ziehen“ wurden nie gelöscht
- **Seiteneffekte / Hinweise**: App.Tests 451/451 grün. `EditorViewModel.cs` enthielt fremde, uncommittete Änderungen des Nutzers; nur die eigene Zeile wurde gestaged

### Zeichenfläche wächst um überstehende Objekte – 20.10.2026
- **Kategorie**: Funktionserweiterung
- **Verbesserungsliste-ID**: – (Nutzerwunsch, Verhalten wie Screenpresso)
- **Geänderte Dateien**: `src/GodSaveTheScreen.Core/Imaging/ImageDocument.cs`, `src/GodSaveTheScreen.App/Controls/EditorCanvas.xaml(.cs)`, `Controls/AnnotationLayer.cs`, `Editor/CropState.cs`, `Services/ClipboardService.cs`, `ViewModels/EditorViewModel.cs`, `tests/…/CanvasBoundsTests.cs` (neu), `tests/…/CanvasExpansionTests.cs` (neu), `docs/agent/architecture.md`
- **Was wurde gemacht**: `ImageDocument.CanvasBounds` (Bild ∪ sichtbare Objekte); `EffectiveBounds` nutzt sie ohne Zuschnitt. Editor zeigt den erweiterten Bereich als Schachbrett, Export liefert ihn transparent
- **Warum**: Objekte über den Bildrand hinaus wurden abgeschnitten
- **Seiteneffekte / Hinweise**: Anpassung erst nach Loslassen/Undo (Ziehen zeigt das Objekt ungeschnitten als Vorschau). Mit Zuschnitt keine Erweiterung. JPG/BMP/`CF_DIB` füllen den Bereich weiß. Max. 8192 px Überstand je Seite. Tests: Core 275, App 454 grün; manuelle Prüfung im laufenden Editor steht noch aus

### Schatten und weiche Textkontur – 20.10.2026
- **Kategorie**: Funktionserweiterung
- **Verbesserungsliste-ID**: – (Nutzerwunsch)
- **Geänderte Dateien**: `src/GodSaveTheScreen.Core/Annotations/ShadowStyle.cs` (neu), `Annotation.cs`, `Shapes.cs`, `TextAnnotation.cs`, `MarkerAnnotation.cs`, `EmojiAnnotation.cs`, `Settings/ToolDefaults.cs`, `Settings/ToolPresets.cs`, `Settings/AppSettings.cs`, `src/GodSaveTheScreen.Rendering/SoftLayer.cs` (neu), `AnnotationRenderer.cs`, `RegionEffects.cs`, `src/GodSaveTheScreen.App/ViewModels/ShadowPropertiesViewModel.cs` (neu), `TextPropertiesViewModel.cs`, `EditorViewModel.cs`, `Controls/PropertyPanel.xaml`, `Controls/AnnotationLayer.cs`, `Editor/StyleConversions.cs`, `Editor/PresetStyles.cs`, `Editor/EmojiToolState.cs`, `Editor/Tools/TextTools.cs`, `Resources/Strings*.resx`, `Strings.Designer.cs`, Tests (`ShadowTests.cs` in Core und App, Golden-Dateien), `docs/agent/architecture.md`
- **Was wurde gemacht**: Schattenfarbe, -größe (Versatz nach rechts unten) und -unschärfe für Formen, Linien/Pfeile, Text, Marker und Emoji; Kontur-Unschärfe für Text (nur die Kontur wird weich). Panel-Abschnitt „Schatten“, Standardwerte je Werkzeug, Vorlagen übernehmen die Werte
- **Warum**: Nutzerwunsch
- **Seiteneffekte / Hinweise**: Schatten ist aus, solange die Farbe transparent ist (Standard). Freihand-Stift/Textmarker haben keinen Schatten. Projektformat bleibt v1 (optionale Felder), Golden-Dateien neu erzeugt. Effekte werden gerastert (Auflösung = Zoom bzw. 1 im Export) und je Objekt gecacht. Tests: Core 284, App 467 grün; manuelle Prüfung im laufenden Editor steht noch aus

### Vierstellige Versionsnummer und Erhöhungsregel – 20.10.2026
- **Kategorie**: Technik
- **Verbesserungsliste-ID**: – (Nutzerwunsch)
- **Version**: 1.2.0.0
- **Geänderte Dateien**: `Directory.Build.props`, `Directory.Build.targets` (Kommentar), `build/release.ps1`, `src/GodSaveTheScreen.App/ViewModels/SettingsViewModel.cs`, `docs/agent/architecture.md`, `CLAUDE.md`
- **Was wurde gemacht**: Version auf 1.2.0.0 gesetzt, Regel zur Erhöhung im Abschnitt „Versionierung“ festgehalten; Einstellungsdialog zeigt vier Stellen, Release-Skript akzeptiert nur noch vierstellige Versionen
- **Warum**: Nutzerwunsch, einheitliches Versionsschema
- **Seiteneffekte / Hinweise**: ZIP-Name jetzt `GodSaveTheScreen-1.2.0.0-win-x64.zip`; SemVer-Suffixe (`-beta`) werden vom Release-Skript nicht mehr akzeptiert

### Bildbereiche entfernen (Transparenz) – 20.10.2026
- **Kategorie**: Funktionserweiterung
- **Verbesserungsliste-ID**: – (Nutzerwunsch)
- **Version**: 1.3.0.0
- **Geänderte Dateien**: `src/GodSaveTheScreen.Core/Imaging/AlphaMask.cs`, `AreaSelection.cs`, `MaskBrush.cs` (alle neu), `PolygonMask.cs`, `ImageDocument.cs`, `Undo/MaskEditAction.cs` (neu), `Project/ProjectSerializer.cs`, `Settings/AppSettings.cs`, `Settings/ToolPresets.cs`, `src/GodSaveTheScreen.Rendering/DocumentExporter.cs`, `ProjectService.cs`, `src/GodSaveTheScreen.App/Editor/Tools/MaskTools.cs` (neu), `ToolRegistry.cs`, `Editor/EditorContext.cs`, `Editor/ShortcutCatalog.cs`, `Controls/EditorCanvas.xaml.cs`, `AnnotationLayer.cs`, `InteractionLayer.cs`, `PropertyPanel.xaml`, `ViewModels/MaskToolsViewModel.cs` (neu), `EditorViewModel.cs`, `CropViewModel.cs`, `Resources/Strings*.resx`, `Strings.Designer.cs`, Tests (`AlphaMaskTests.cs`, `MaskToolTests.cs`), `Directory.Build.props`, `docs/agent/architecture.md`
- **Was wurde gemacht**: Werkzeug „Bereich auswählen und entfernen“ (W: Rechteck, Ellipse, Lasso, Zauberstab; Umschalt/Alt kombinieren; Entf macht transparent; weiche Kante, Auswahl umkehren) und „Hintergrundradierer“ (D: Größe, Härte, Alt = wiederherstellen, `[`/`]`). Dazu „Ganzen Screenshot wiederherstellen“ und „Auf sichtbaren Bereich zuschneiden“. Umsetzung als nicht-destruktive Transparenzmaske des Basisbilds
- **Warum**: Nutzerwunsch
- **Seiteneffekte / Hinweise**: Nur der Screenshot wird transparent, Objekte bleiben darüber; Unschärfe und Lupe sehen den entfernten Bereich ebenfalls nicht. Projektdatei bekommt optional `mask.bin` (Format bleibt v1; ältere Programmversionen ignorieren die Maske und zeigen das volle Bild). Die Bereichsauswahl ist nicht im Undo-Verlauf und wird beim Werkzeugwechsel aufgehoben. JPG/BMP/`CF_DIB` füllen transparente Stellen weiß. Test `Version_IstSemVer` vorher separat auf vierstellige Versionen korrigiert. Tests: Core 314, App 481 grün; manuelle Prüfung im laufenden Editor steht noch aus

### Stempel-Werkzeug – 20.10.2026
- **Kategorie**: Funktionserweiterung
- **Verbesserungsliste-ID**: – (Nutzerwunsch)
- **Version**: 1.4.0.0
- **Geänderte Dateien**: `src/GodSaveTheScreen.Core/Annotations/StampAnnotation.cs` (neu), `Annotation.cs`, `TextAnnotation.cs`, `EmojiAnnotation.cs`, `Settings/ToolDefaults.cs`, `Settings/AppSettings.cs`, `src/GodSaveTheScreen.Rendering/StampRenderer.cs` (neu), `AnnotationRenderer.cs`, `TextLayout.cs`, `src/GodSaveTheScreen.App/Editor/Tools/StampTool.cs` (neu), `Editor/StampToolState.cs` (neu), `ViewModels/StampPropertiesViewModel.cs` (neu), `Editor/EditorContext.cs`, `Editor/Tools/SelectTool.cs`, `ShapeTools.cs`, `ToolRegistry.cs`, `Controls/EditorCanvas.xaml.cs`, `AnnotationLayer.cs`, `PropertyPanel.xaml`, `ViewModels/EditorViewModel.cs`, `Resources/Strings*.resx`, `Strings.Designer.cs`, Tests (`StampTests.cs`, `StampToolTests.cs`, `M6Tests.cs`), `Directory.Build.props`, `docs/agent/architecture.md`
- **Was wurde gemacht**: Werkzeug „Stempel“ (S): einfarbiger Rahmen (Rechteck, abgerundet, Doppelrahmen, Oval) mit mehrzeiligem Text, der sich an den Text anpasst. Regler für Stempel-Look (ausgefranste Kanten, Fehlstellen, Sprenkel, Kratzer, Ausreißer am Rahmen) mit festem Muster je Stempel und „Neu würfeln“, Rahmenstärke, Neigung (Standard −8°), Schrift/Schnitt/Größe, Tinten-Look (Multiplizieren), Deckkraft, Schnellauswahl von sechs Texten. Text wird direkt im Objekt bearbeitet; Eckgriffe skalieren Rahmen und Schrift proportional
- **Warum**: Nutzerwunsch
- **Seiteneffekte / Hinweise**: Tinten-Look multipliziert nur mit dem Screenshot, nicht mit Objekten darunter. Stempel haben keine Vorlagen und keinen Schatten. Auswahländerungen im Panel werden auch Vorgabe neuer Stempel; der zuletzt gestempelte Text wird Standardtext. Projektformat bleibt v1 (neuer Typ `stamp`; ältere Programmversionen überspringen Stempel mit Warnung). Textbearbeitung (`TextEditSession`) und `IRotatableAnnotation.Rotation` (jetzt settable) verallgemeinert. Tests: Core 324, App 496 grün; manuelle Prüfung im laufenden Editor steht noch aus

### Stempel: Schriftauszeichnungen und Standardschrift – 21.10.2026
- **Kategorie**: Funktionserweiterung
- **Verbesserungsliste-ID**: – (Nutzerwunsch)
- **Version**: 1.4.1.0
- **Geänderte Dateien**: `src/GodSaveTheScreen.Core/Annotations/StampAnnotation.cs`, `Settings/ToolDefaults.cs`, `src/GodSaveTheScreen.Rendering/StampRenderer.cs`, `src/GodSaveTheScreen.App/Editor/StampToolState.cs`, `ViewModels/StampPropertiesViewModel.cs`, `Controls/PropertyPanel.xaml`, `Controls/EditorCanvas.xaml.cs`, Tests (`StampTests.cs`, `StampToolTests.cs`), `Directory.Build.props`
- **Was wurde gemacht**: Schaltflächen Fett, Kursiv, Unterstrichen, Durchgestrichen im Stempel-Panel (wie beim Text). Neue Eigenschaft `Decorations` am Stempel; Unter-/Durchstreichung werden kräftiger gezeichnet als die Linien der Schrift (7,5 % der Schriftgröße), damit sie den Stempel-Look überstehen. Standardschrift jetzt Bahnschrift Bold (bei jedem Windows 10/11 vorhanden, DIN-artig, auch abgenutzt gut lesbar) statt Arial Black
- **Warum**: Nutzerwunsch
- **Seiteneffekte / Hinweise**: Wer schon Einstellungen mit dem bisherigen Standard gespeichert hat, behält Arial Black (gespeicherte Vorgaben werden nicht überschrieben). Rockwell/Stencil sähen ebenfalls gut aus, kommen aber nur mit Office. Projektformat bleibt v1 (optionales Feld). Tests: Core 325, App 498 grün; manuelle Prüfung im laufenden Editor steht noch aus

### Werkzeug-Einstellungen zurücksetzen – 21.10.2026
- **Kategorie**: Funktionserweiterung
- **Verbesserungsliste-ID**: – (Nutzerwunsch)
- **Version**: 1.5.0.0
- **Geänderte Dateien**: `src/GodSaveTheScreen.App/Editor/ToolDefaultsReset.cs` (neu), `Editor/ToolDefaultsService.cs`, `Editor/EmojiToolState.cs`, `ViewModels/EditorViewModel.cs`, `Controls/PropertyPanel.xaml`, `Resources/Strings*.resx`, `Strings.Designer.cs`, `tests/GodSaveTheScreen.App.Tests/ToolDefaultsResetTests.cs` (neu), `Directory.Build.props`, `docs/agent/architecture.md`
- **Was wurde gemacht**: Schaltfläche „Standard wiederherstellen“ im Eigenschaftenpanel (über der Vorlagenliste) für alle Werkzeuge mit Einstellungen: Formen, Linie/Pfeil, Stift, Textmarker, Radierer, Text, Marker (inkl. Startnummer), Unschärfe, Lupe, Bereichsauswahl, Hintergrundradierer, Emoji, Stempel. Nach Rückfrage werden die gespeicherten Werte durch die eingebauten Standardwerte ersetzt
- **Warum**: Nutzerwunsch
- **Seiteneffekte / Hinweise**: Nur sichtbar, wenn nichts ausgewählt ist (dann zeigt das Panel die Werkzeug-Vorgaben); kein Undo, daher Rückfrage. Stift und Textmarker teilen sich Glättung/Druck – Zurücksetzen des einen setzt diese auch beim anderen zurück. Emoji behält den Hautton, Stempel bekommt wieder den lokalisierten Standardtext. Vorlagen, zuletzt verwendete Farben/Schriften/Emojis und „Textmarker hinter Objekten“ (Dokumentoption) bleiben unverändert. Auswahl, Zuschneiden und Pipette haben keinen Button. Tests: Core 325, App 505 grün; manuelle Prüfung im laufenden Editor steht noch aus

### Sprechblasen-Werkzeug – 21.10.2026
- **Kategorie**: Funktionserweiterung
- **Verbesserungsliste-ID**: – (Nutzerwunsch, Verhalten wie Screenpresso)
- **Version**: 1.6.0.0
- **Geänderte Dateien**: `src/GodSaveTheScreen.Core/Annotations/CalloutAnnotation.cs`, `CalloutGeometry.cs` (beide neu), `Annotation.cs`, `Settings/ToolDefaults.cs`, `Settings/AppSettings.cs`, `Settings/ToolPresets.cs`, `src/GodSaveTheScreen.Rendering/CalloutRenderer.cs` (neu), `AnnotationRenderer.cs`, `src/GodSaveTheScreen.App/Editor/Tools/CalloutTool.cs` (neu), `Editor/CalloutToolState.cs` (neu), `ViewModels/CalloutPropertiesViewModel.cs` (neu), `Editor/EditorContext.cs`, `Editor/PresetStyles.cs`, `Editor/ToolDefaultsReset.cs`, `Editor/Tools/SelectTool.cs`, `ShapeTools.cs`, `TextTools.cs`, `ToolRegistry.cs`, `Controls/EditorCanvas.xaml.cs`, `AnnotationLayer.cs`, `InteractionLayer.cs`, `PropertyPanel.xaml(.cs)`, `ViewModels/EditorViewModel.cs`, `PresetListViewModel.cs`, `ShadowPropertiesViewModel.cs`, `Resources/Strings*.resx`, `Strings.Designer.cs`, Tests (`CalloutTests.cs`, `CalloutToolTests.cs`, `CalloutRenderTests.cs`), `Directory.Build.props`, `docs/agent/architecture.md`
- **Was wurde gemacht**: Werkzeug „Sprechblase“ (K): Körper aufziehen (Klick = Standardgröße), Text direkt in der Blase eingeben (umbrochen, mittig; Blase wächst nach unten, wenn der Text nicht passt). Die Spitze wird im Auswahlwerkzeug am runden Griff frei gezogen und wandert dabei auf die Seite, zu der sie zeigt. Formen: abgerundetes Rechteck (Eckenradius), Ellipse, Gedankenblase (Wolke mit Kreisen als Spitze); Breite der Spitze, gebogene Spitze. Schrift wie beim Text (Schriftart, Schnitt, Größe, Fett/Kursiv/Unter-/Durchgestrichen, Ausrichtung), Textfarbe, Hintergrund, Leuchtfarbe (Rahmen außen) mit Breite und Unschärfe, Innenabstand, Schatten, Deckkraft, Vorlagen und „Standard wiederherstellen“
- **Warum**: Nutzerwunsch
- **Seiteneffekte / Hinweise**: Eckgriffe skalieren nur den Körper (Schrift bleibt, Text wird neu umbrochen; Spitze bleibt stehen); Verschieben bewegt Körper und Spitze. Liegt die Spitze im Körper, wird keine gezeichnet. Gebogene Spitze gilt nicht für die Gedankenblase. Projektformat bleibt v1 (neuer Typ `callout`; ältere Programmversionen überspringen Sprechblasen mit Warnung). Tests: Core 344, App 530 grün; manuelle Prüfung im laufenden Editor steht noch aus

### Sprechblase: Drehen und Biegung umkehren – 21.10.2026
- **Kategorie**: Funktionserweiterung
- **Verbesserungsliste-ID**: – (Nutzerwunsch)
- **Version**: 1.6.0.0 (gemeinsamer Commit mit dem Sprechblasen-Werkzeug)
- **Geänderte Dateien**: `src/GodSaveTheScreen.Core/Annotations/CalloutAnnotation.cs`, `CalloutGeometry.cs`, `Settings/ToolDefaults.cs`, `src/GodSaveTheScreen.Rendering/CalloutRenderer.cs`, `src/GodSaveTheScreen.App/Editor/Tools/SelectTool.cs`, `TextTools.cs`, `Editor/PresetStyles.cs`, `Controls/EditorCanvas.xaml.cs`, `PropertyPanel.xaml`, `ViewModels/CalloutPropertiesViewModel.cs`, `Resources/Strings*.resx`, `Strings.Designer.cs`, Tests (`CalloutTests.cs`, `CalloutToolTests.cs`, `CalloutRenderTests.cs`), `Directory.Build.props`, `docs/agent/architecture.md`
- **Was wurde gemacht**: Sprechblasen lassen sich drehen: Körper und Text drehen sich um die Körpermitte, der Zielpunkt der Spitze bleibt im Bild stehen. Bedienung über Drehgriff an der Auswahl (Umschalt = 15°-Schritte), Regler/Zahlenfeld „Drehung“ mit „Zurücksetzen“ im Panel sowie `[`/`]`. Eck- und Kantengriffe skalieren im gedrehten System, die Texteingabe wird mitgedreht. Statt „Spiegeln“ gibt es den Schalter „Biegung umkehren“ für die gebogene Spitze (Werkzeug-Vorgabe und Vorlagen übernehmen ihn)
- **Warum**: Nutzerwunsch. Spiegeln wurde nach Rückfrage durch „Biegung umkehren“ ersetzt: Alle Körperformen sind symmetrisch, bei festem Zielpunkt hätte horizontales und vertikales Spiegeln nur dieselbe Krümmung umgekehrt
- **Seiteneffekte / Hinweise**: Drehung ist keine Werkzeug-Vorgabe (neue Blasen entstehen ungedreht; Regler nur bei Auswahl sichtbar). Wächst eine gedrehte Blase beim Tippen, bleibt ihre Oberkante stehen. Gruppen-Skalierung mehrerer Objekte skaliert eine gedrehte Blase achsparallel (Drehung bleibt). Projektformat bleibt v1 (optionale Felder Drehung und Biegungsumkehr; ältere Programmversionen zeigen die Blase ungedreht). Tests: Core 352, App 537 grün; manuelle Prüfung im laufenden Editor steht noch aus

### Formen, Polygone, Freihandstriche und Text drehen – 21.10.2026
- **Kategorie**: Funktionserweiterung
- **Verbesserungsliste-ID**: – (Nutzerwunsch)
- **Version**: 1.6.1.0
- **Geänderte Dateien**: `src/GodSaveTheScreen.Core/Annotations/EmojiAnnotation.cs` (`RotationMath`), `Shapes.cs`, `StrokeAnnotation.cs`, `TextAnnotation.cs`, `src/GodSaveTheScreen.Rendering/AnnotationRenderer.cs`, `src/GodSaveTheScreen.App/Editor/Tools/SelectTool.cs`, `Editor/EditorContext.cs`, `Editor/StyleEditing.cs`, `Editor/PresetStyles.cs`, `Controls/EditorCanvas.xaml.cs`, `Controls/PropertyPanel.xaml`, `ViewModels/RotationPropertiesViewModel.cs` (neu), `ViewModels/EditorViewModel.cs`, `ViewModels/SelectionPropertiesViewModel.cs`, `Resources/Strings*.resx`, `Strings.Designer.cs`, Tests (`RotationTests.cs` in Core, `RotationToolTests.cs` in App), `Directory.Build.props`, `docs/agent/architecture.md`
- **Was wurde gemacht**: Rechteck, Ellipse, Dreieck, Polygon, Stift/Textmarker und Text lassen sich drehen: Drehgriff an der Auswahl (Umschalt = 15°-Schritte; beim Polygon zusätzlich zu den Eckpunkt-Griffen), `[`/`]` und Abschnitt „Drehung“ im Panel mit Regler, Zahlenfeld und „Zurücksetzen“. Die Drehung ist eine gespeicherte Eigenschaft (Rahmen bleibt gedreht, Winkel jederzeit änderbar); Griffe skalieren im gedrehten System, Polygon-Eckpunkte werden direkt im Bild gezogen bzw. per Doppelklick eingefügt, Text wird gedreht bearbeitet
- **Warum**: Nutzerwunsch. Entscheidungen nach Rückfrage: Drehung als Eigenschaft statt in die Punkte eingerechnet; Polygon bekommt zusätzlich einen Drehgriff; bei Mehrfachauswahl dreht sich jedes Objekt um die eigene Mitte; Schatten fällt immer nach rechts unten; Textmarker ist mit drehbar (gleicher Objekttyp wie der Stift); Linie/Pfeil, Marker, Unschärfe und Lupe bleiben ungedreht
- **Seiteneffekte / Hinweise**: Gedrehter Text wächst beim Tippen und bei Schriftänderungen von seiner linken oberen Ecke aus (die Ecke bleibt im Bild stehen). Keine Werkzeug-Vorgabe (neue Objekte entstehen ungedreht). Gruppen-Skalieren mehrerer Objekte bzw. `Alt+Pfeil` skaliert gedrehte Objekte achsparallel (Drehung bleibt). `Umschalt+H/V` reagiert nur noch, wenn ein Emoji ausgewählt ist. Projektformat bleibt v1 (optionales Feld, nur bei Drehung ≠ 0 geschrieben; ältere Programmversionen zeigen die Objekte ungedreht). Tests: Core 366, App 554 grün; manuelle Prüfung im laufenden Editor steht noch aus

### Kontur für Pfeil und Linie – 21.10.2026
- **Kategorie**: Funktionserweiterung
- **Verbesserungsliste-ID**: – (Nutzerwunsch)
- **Version**: 1.6.2.0
- **Geänderte Dateien**: `src/GodSaveTheScreen.Core/Annotations/Shapes.cs`, `Settings/ToolDefaults.cs`, `src/GodSaveTheScreen.Rendering/AnnotationRenderer.cs`, `src/GodSaveTheScreen.App/ViewModels/SelectionPropertiesViewModel.cs`, `Controls/PropertyPanel.xaml`, `Controls/AnnotationLayer.cs`, `Editor/StyleConversions.cs`, `Editor/PresetStyles.cs`, `Editor/Tools/ShapeTools.cs`, Tests (`LineOutlineTests.cs` in Core und App), `Directory.Build.props`, `docs/agent/architecture.md`
- **Was wurde gemacht**: Pfeil und Linie bekommen im Panel (unter den Linienenden) „Kontur“ mit Farbe und Stärke sowie „Kontur-Unschärfe“, wie beim Text. Die Kontur umschließt Linie und Spitzen, folgt bei gestrichelten Linien den Strichen und wird vom Schatten mit erfasst. Werkzeug-Vorgaben (je Werkzeug Linie/Pfeil getrennt), Vorlagen und „Standard wiederherstellen“ übernehmen die Werte
- **Warum**: Nutzerwunsch. Entscheidungen nach Rückfrage: auch für die Linie (gleicher Objekttyp); Kontur folgt der Strichelung; Schatten schließt die Kontur ein
- **Seiteneffekte / Hinweise**: Standard ohne Kontur (Weiß, Stärke 0). Wie beim Text liegt die innere Hälfte der Kontur unter der Linie – bei halbtransparenter Linienfarbe scheint sie durch. Projektformat bleibt v1 (Felder nur geschrieben, wenn gesetzt; ältere Programmversionen zeigen die Linie ohne Kontur; Golden-Dateien unverändert). Tests: Core 372, App 563 grün; manuelle Prüfung im laufenden Editor steht noch aus

### Bilder als Objekte einfügen – 21.10.2026
- **Kategorie**: Funktionserweiterung
- **Verbesserungsliste-ID**: – (Nutzerwunsch)
- **Version**: 1.7.0.0
- **Geänderte Dateien**: `src/GodSaveTheScreen.Core/Annotations/ImageAnnotation.cs`, `Imaging/ImageAsset.cs` (beide neu), `Annotation.cs`, `EmojiAnnotation.cs`, `Project/ProjectSerializer.cs`, `Services/Interfaces.cs`, `Settings/ToolDefaults.cs`, `Settings/AppSettings.cs`, `Settings/ToolPresets.cs`, `src/GodSaveTheScreen.Rendering/AnnotationRenderer.Images.cs`, `ImageImport.cs`, `ImageAssetCache.cs`, `SvgRasterizer.cs` (alle neu), `AnnotationRenderer.cs`, `SoftLayer.cs`, `ImageCodecService.cs`, `GodSaveTheScreen.Rendering.csproj`, `src/GodSaveTheScreen.App/Editor/Tools/ImageTool.cs`, `Editor/ImageToolState.cs`, `ViewModels/ImagePropertiesViewModel.cs`, `Services/ImageInsertService.cs`, `Views/FramePickerDialog.xaml(.cs)` (alle neu), `Editor/EditorContext.cs`, `Editor/PresetStyles.cs`, `Editor/ToolDefaultsReset.cs`, `Editor/ShortcutCatalog.cs`, `Editor/Tools/SelectTool.cs`, `ShapeTools.cs`, `ToolRegistry.cs`, `Controls/AnnotationLayer.cs`, `EditorCanvas.xaml(.cs)`, `PropertyPanel.xaml`, `Services/ClipboardService.cs`, `Hosting/AppServiceCollectionExtensions.cs`, `ViewModels/EditorViewModel.cs`, `LayersViewModel.cs`, `PresetListViewModel.cs`, `ShadowPropertiesViewModel.cs`, `Views/EditorWindow.xaml.cs`, `Resources/Strings*.resx`, `Strings.Designer.cs`, Tests (`ImageAnnotationTests.cs` in Core, `ImageObjectTests.cs` in App, `M4Tests.cs`), `Directory.Packages.props`, `Directory.Build.props`, `THIRD-PARTY-NOTICES.txt`, `docs/agent/architecture.md`
- **Was wurde gemacht**: Neues Objekt „Bild“ für alle WIC-Formate und SVG: Werkzeug „Bild“ (I; Klick = Originalgröße, höchstens 80 % des Screenshots, Aufziehen = in den Bereich eingepasst), „Bild einfügen…“ im Panel und Kontextmenü, Drop auf die Zeichenfläche, `Strg+Umschalt+V` (Dateien, SVG oder Bild aus der Zwischenablage). Mehrbilddateien (animiertes GIF, mehrseitiges TIFF) fragen per Vorschau-Dialog nach dem Einzelbild. Bilder sind frei drehbar, spiegelbar, haben Deckkraft, Schatten und Kontur (Farbe, Stärke, Unschärfe); Schatten und Kontur folgen den deckenden Bildteilen (Transparenz). Panel: Größe mit „Seitenverhältnis beibehalten“, „Originalgröße“/„Originalverhältnis“, Drehung, Spiegeln; Vorgaben, Vorlagen und „Standard wiederherstellen“ für Kontur/Schatten/Deckkraft
- **Warum**: Nutzerwunsch. Entscheidungen nach Rückfrage: Einfügen über Werkzeug/Befehl, Drop und `Strg+Umschalt+V` (`Strg+V` bleibt unverändert); Bilder eingebettet im Projekt; SVG über Svg.Skia, bei jedem Zoom scharf neu gerastert; Startgröße Original, aber eingepasst; Mehrbilddateien mit Auswahl
- **Seiteneffekte / Hinweise**: Neue Abhängigkeit Svg.Skia 5.2.3 (+ SkiaSharp/HarfBuzzSharp, native DLLs im Bundle; EXE ~89 statt 76 MB). SVGs laden aus Sicherheitsgründen keine externen Dateien/URLs (eingebettete `data:`-Bilder gehen; blockierte erscheinen grau). PNG/JPEG werden im Original gespeichert, andere Formate als PNG. Projektformat bleibt v1 (neuer Typ `image`, Einträge `image-<sha256>.*`; ältere Programmversionen überspringen Bilder mit Warnung); in der Objekt-Zwischenablage stehen die Bytes inline. Drop außerhalb der Zeichenfläche oder mit Strg öffnet weiterhin ein neues Fenster. Treffer und Auswahl nutzen den Bildrahmen, nicht die Transparenz. Tests: Core 386, App 586 grün; manuelle Prüfung im laufenden Editor steht noch aus

### Eigenschaftenpanel überarbeitet: Karten, Ein/Aus-Schalter, einheitliches UpDown – 21.10.2026
- **Kategorie**: Usability
- **Verbesserungsliste-ID**: – (Nutzerwunsch, Variante A aus zwei Mockups + Schalter aus Variante B)
- **Version**: 1.7.1.0
- **Geänderte Dateien**: `src/GodSaveTheScreen.Core/Settings/PanelSectionMap.cs` (neu), `Settings/AppSettings.cs`, `src/GodSaveTheScreen.App/Controls/PanelSection.cs`, `SpinBox.xaml(.cs)`, `ArgbColorBrushConverter.cs`, `Editor/PanelSectionStore.cs`, `ViewModels/EffectSwitch.cs` (alle neu), `Controls/PropertyPanel.xaml(.cs)`, `Controls/CropPanel.xaml`, `ViewModels/EditorViewModel.cs`, `TextPropertiesViewModel.cs`, `CalloutPropertiesViewModel.cs`, `SelectionPropertiesViewModel.cs`, `ImagePropertiesViewModel.cs`, `ShadowPropertiesViewModel.cs`, `Resources/Strings*.resx`, `Strings.Designer.cs`, Tests (`PropertyPanelLayoutTests.cs` neu, `M6Tests.cs`, `WindowSmokeTests.cs`), `Directory.Build.props`, `docs/agent/architecture.md`
- **Was wurde gemacht**: Alle Einstellungen im Eigenschaftenpanel stehen in aufklappbaren Karten (z. B. Darstellung, Schrift, Kontur, Hintergrund, Leuchten, Schatten, Drehung, Größe & Lage, Nummerierung, Zeichnen, Effekt, Lupe, Auswahl, Pinsel). Zugeklappt zeigt der Kopf eine Kurzfassung (Farbfeld, Stärke, Schrift, Winkel). Kontur, Schatten, Hintergrund (Text) und Leuchten (Sprechblase) haben einen Ein/Aus-Schalter im Kopf; Einschalten stellt die zuletzt genutzten Werte wieder her und klappt die Karte auf. Neues schmales UpDown (`SpinBox`) für alle Zahlenfelder im Panel und beim Zuschneiden: gestapelte Pfeile, Einheit im Feld, Pfeiltasten, Bild↑/↓, Mausrad. Zusammengehörige Werte nebeneinander (z. B. Schatten: Farbe | Größe | Unschärfe), Farbwahl kompakt; Schriftgröße bei Text und Sprechblase ist jetzt ebenfalls ein UpDown
- **Warum**: Nutzerwunsch, Panel wirkte überfrachtet
- **Seiteneffekte / Hinweise**: Auf-/Zugeklappt wird je Abschnittsart in den Einstellungen gemerkt und gilt für alle Werkzeuge (`AppSettings.PanelSections`). Effekte sind standardmäßig zugeklappt. Die Schalter haben kein eigenes Modellfeld („aus“ = transparente Farbe bzw. Stärke 0); der gemerkte Wert zum Wiedereinschalten gilt nur bis zum Schließen des Editors. Mausrad ändert Werte nur, wenn das Feld den Fokus hat. Die Liste fester Schriftgrößen (8–144) entfällt. Tests: Core 386, App 595 grün; Panel per Smoke-Test-Aufnahmen für alle Werkzeuge geprüft, manuelle Prüfung im laufenden Editor steht noch aus

### Standard-Hotkeys Strg+Umschalt+1–4 registrierten falsche Taste – 21.10.2026
- **Kategorie**: Bugfix
- **Verbesserungsliste-ID**: – (Nutzermeldung)
- **Version**: 1.7.1.1
- **Geänderte Dateien**: `src/GodSaveTheScreen.Core/Hotkeys/HotkeyGesture.cs`, `Settings/AppSettings.cs`, `src/GodSaveTheScreen.App/Services/HotkeyService.cs`, `tests/GodSaveTheScreen.Core.Tests/HotkeyGestureTests.cs`, `Directory.Build.props`
- **Was wurde gemacht**: Die Standardwerte standen als `Ctrl+Shift+1` statt `Ctrl+Shift+D1` in den Einstellungen; `Enum.TryParse<Key>("1")` lieferte `(Key)1` = `Cancel` statt der Ziffer (bei „2“–„4“: Back, Tab, LineFeed). Aufnahme „Rechteck“ löste dadurch schon bei Strg+Umschalt aus. `HotkeyGesture.TryParse` normalisiert jetzt nackte Ziffern auf `D0`–`D9` (greift auch für bereits gespeicherte Einstellungen), Defaults korrigiert, `HotkeyService` lehnt numerische Tastennamen ab
- **Warum**: Nutzermeldung
- **Seiteneffekte / Hinweise**: Hotkeys, die über den Recorder aufgenommen wurden, waren nicht betroffen (der schreibt `D1`). Tests: Core 388, App 595 grün; manuelle Prüfung der globalen Hotkeys steht noch aus

### Benutzeranleitung (F1-Hilfe) auf Deutsch und Englisch – 21.10.2026
- **Kategorie**: Funktionserweiterung
- **Verbesserungsliste-ID**: – (Nutzerwunsch)
- **Version**: 1.8.0.0
- **Geänderte Dateien**: `docs/help/de/index.html`, `docs/help/en/index.html`, `docs/help/help.css`, `docs/help/help.js`, `docs/help/{de,en}/images/*.png` (alle neu), `build/HelpBundle.targets`, `build/generate-help-screenshots.ps1` (neu), `build/release.ps1`, `src/GodSaveTheScreen.App/Services/HelpService.cs` (neu), `GodSaveTheScreen.App.csproj`, `Services/AppShell.cs`, `Services/CaptureServices.cs`, `Services/TrayService.cs`, `Hosting/AppServiceCollectionExtensions.cs`, `Editor/ShortcutCatalog.cs`, `ViewModels/StartViewModel.cs`, `Views/EditorWindow.xaml(.cs)`, `Views/StartWindow.xaml(.cs)`, `Views/SettingsWindow.xaml(.cs)`, `Views/ShortcutsWindow.xaml.cs`, `Resources/Strings*.resx`, `Strings.Designer.cs`, Tests (`HelpTests.cs`, `HelpScreenshotGenerator.cs` neu, `WindowSmokeTests.cs`), `Directory.Build.props`, `README.md`, `CHANGELOG.md`, `docs/agent/architecture.md`
- **Was wurde gemacht**: Ausführliche Benutzeranleitung (roter Faden: Erste Schritte → Aufnehmen → Editor → Werkzeuge → Speichern/Weitergeben → Einstellungen → Tastenkürzel → Tipps) als moderne Single-File-HTML je Sprache mit Inhaltsverzeichnis (automatisch nummeriert), Suche, hell/dunkel, Druckansicht und Bildschirmfotos (Base64). Quellen in `docs/help`, der Build bettet CSS/JS/Bilder ein und legt `GodSaveTheScreen-Hilfe.html`/`GodSaveTheScreen-Help.html` neben die EXE (auch Single-File-Publish und Release-ZIP). Bildschirmfotos erzeugt ein Generator-Test mit den echten Fenstern und einer erfundenen Beispielseite (`pwsh build/generate-help-screenshots.ps1`). `F1` öffnet die Hilfe in der Programmsprache, `Umschalt+F1` springt zum Abschnitt des aktiven Werkzeugs, der ausgewählten Objekte, der Ebenenliste oder der angezeigten Einstellungsseite; Hilfe-Schaltflächen in Startfenster, Editor, Einstellungen (zur aktuellen Seite) und im Tray-Menü
- **Warum**: Nutzerwunsch. Entscheidungen nach Rückfrage: `F1` = Hilfe, Tastenkürzel-Übersicht wandert auf `Strg+F1`; Bildschirmfotos automatisch per Testlauf; Quellen in `docs/help` mit Build-Bündelung; Sprache nach Programmsprache
- **Seiteneffekte / Hinweise**: Tastenkürzel-Fenster jetzt `Strg+F1` (`Strg+?` im Editor weiterhin). Sprung zu einem Abschnitt läuft über eine Weiterleitungsdatei `%TEMP%\GodSaveTheScreen\help.html` (Windows verwirft Anker bei `file:`-URLs). Hilfedateien je ca. 2,7 MB. Neue Werkzeuge brauchen einen Abschnitt `tool-<id>` in beiden Sprachen (Test). Bei UI-Änderungen Bildschirmfotos neu erzeugen. Tests: Core 388, App 615 grün; Hilfe im Browser (Sprungziele, Suche, schmale Ansicht) geprüft; manuelle Prüfung von F1/Umschalt+F1 im laufenden Programm steht noch aus

### Hilfe: Werkzeugsymbole waren abgeschnitten – 21.10.2026
- **Kategorie**: Bugfix
- **Verbesserungsliste-ID**: – (Nutzermeldung)
- **Version**: 1.8.0.1
- **Geänderte Dateien**: `tests/GodSaveTheScreen.App.Tests/HelpScreenshotGenerator.cs`, `docs/help/{de,en}/images/*.png`, `Directory.Build.props`
- **Was wurde gemacht**: Die Symbole `icon-<id>.png` werden eigenständig aus `ToolBase.Symbol`/`IconPath` gerendert (32 × 32, mittig) statt den Listeneintrag der Werkzeugleiste abzubilden; alle Bildschirmfotos neu erzeugt
- **Warum**: Das Abbild des Listeneintrags war um dessen Versatz verschoben, sichtbar war nur die linke obere Ecke des Symbols
- **Seiteneffekte / Hinweise**: Die Werkzeugleiste in der Editor-Übersicht wird dadurch nicht mehr gescrollt. Tests: App 615 grün

### Hilfe landete im Unterordner, Release-Tests scheiterten – 21.10.2026
- **Kategorie**: Bugfix
- **Verbesserungsliste-ID**: – (Nutzermeldung)
- **Version**: 1.8.0.2
- **Geänderte Dateien**: `build/HelpBundle.targets`, `tests/GodSaveTheScreen.App.Tests/WindowSmokeTests.cs`, `PropertyPanelLayoutTests.cs`, `HelpScreenshotGenerator.cs`, `Directory.Build.props`, `docs/agent/architecture.md`
- **Was wurde gemacht**: Die gebündelten Hilfedateien bekommen `Link` = Dateiname, damit sie direkt neben der EXE landen. Tests, die eine WPF-`Application` anlegen oder WPF-UI-Steuerelemente erzeugen (`WindowSmokeTests`, `PropertyPanelLayoutTests`, `HelpScreenshotGenerator`), laufen in der gemeinsamen Collection `WpfApplicationTests` nacheinander
- **Warum**: Liegt `obj` im Projektordner (normaler Build ohne `ArtifactsPath`, also auch `release.ps1`), berechnete MSBuild den Zielpfad relativ zum Projekt -> `bin\…\obj\…\help\`; `Hilfe_LiegtGebuendeltNebenDerAnwendung` schlug fehl. Zusätzlich scheiterte sporadisch `SpinBox_BegrenztRundetUndSchrittweite` bzw. die Smoke-Tests („concurrent update“, „"" ist kein gültiger Wert für FontSize“): WPF-UI liest beim Erzeugen eines `SymbolIcon` die Ressourcen der `Application`, die ein paralleler Test gerade befüllt
- **Seiteneffekte / Hinweise**: Vorher 4 von 10 Läufen mit Fehler, danach 12 von 12 grün

### Lizenz Apache-2.0 und Lizenzseite – 21.10.2026
- **Kategorie**: Funktionserweiterung
- **Verbesserungsliste-ID**: – (Nutzerwunsch)
- **Version**: 1.9.0.0
- **Geänderte Dateien**: `LICENSE`, `NOTICE`, `docs/license/de/index.html`, `docs/license/en/index.html`, `docs/license/license.css`, `docs/license/texts/MIT.txt`, `MS-PL.txt` (alle neu), `build/HelpBundle.targets`, `build/generate-notices.ps1`, `build/release.ps1`, `build/README.txt`, `THIRD-PARTY-NOTICES.txt`, `src/GodSaveTheScreen.App/Services/HelpService.cs`, `ViewModels/SettingsViewModel.cs`, `Views/Settings/AboutPage.xaml`, `Resources/Strings*.resx`, `Strings.Designer.cs`, `docs/help/{de,en}/index.html`, `docs/help/{de,en}/images/settings-about.png`, Tests (`HelpTests.cs`, `M3Tests.cs`, `WindowSmokeTests.cs`, `HelpScreenshotGenerator.cs`), `Directory.Build.props`, `README.md`, `CHANGELOG.md`, `docs/agent/architecture.md`
- **Was wurde gemacht**: Projekt steht unter der Apache License 2.0 (Copyright 2026 Patrick Semmler; `LICENSE` unverändert vom Original, Rechteinhaber in `NOTICE` und `<Copyright>`). Lizenzseite je Sprache (`GodSaveTheScreen-Lizenz.html`/`-License.html` neben der EXE) mit unverbindlicher Kurzfassung, Hinweisen für Forks, Originaltext und Tabelle aller Drittanbieter-Komponenten samt MIT-/MS-PL-Text; der Build setzt `LICENSE`, die Lizenztexte und `THIRD-PARTY-NOTICES.txt` ein. Einstellungen → Info zeigt Copyright, Lizenzhinweis und „Lizenz und Drittanbieter-Lizenzen anzeigen“ statt der festen, veralteten Paketliste. Release-ZIP enthält `LICENSE`, `NOTICE` und die Lizenzseiten
- **Warum**: Nutzerwunsch. Entscheidungen nach Rückfrage (Gegenüberstellung MIT, Apache-2.0, MPL-2.0, GPLv3, EUPL-1.2): Apache-2.0, weil freizügig wie MIT, aber mit Patentlizenz und ohne Recht am Programmnamen; GPLv2 schied wegen Apache-2.0 (NHotkey, Serilog) aus, GPLv3 wäre wegen Svg.Custom (MS-PL) nur mit Zusatzerlaubnis gegangen. Je eine Datei DE/EN, Drittlizenzen eingebettet
- **Seiteneffekte / Hinweise**: `generate-notices.ps1` erkennt MIT-Lizenzdateien in Paketen (PixiEditor) und schreibt die Beschreibungen fester Abschnitte als `Beschreibung:`/`Description:`. Nach Paketänderungen Notices neu erzeugen, die Lizenzseite folgt beim nächsten Build. Quelldateien haben keine Lizenzköpfe (bei Apache-2.0 nicht vorgeschrieben). README.txt im ZIP nennt jetzt `Strg+F1` für die Tastenkürzel. Tests: Core 388, App 620 grün; Lizenzseite im Browser geprüft; manuelle Prüfung der Schaltfläche im laufenden Programm steht noch aus

### Setup (Setup-EXE und MSI) mit WiX 7 – 21.10.2026
- **Kategorie**: Funktionserweiterung
- **Verbesserungsliste-ID**: – (Nutzerwunsch)
- **Version**: 1.10.0.0
- **Geänderte Dateien**: `installer/GodSaveTheScreen.Msi/*` (`GodSaveTheScreen.Msi.wixproj`, `Package.wxs`, `UI.wxs`, `Package.de-DE.wxl`, `Package.en-US.wxl`), `installer/GodSaveTheScreen.Setup/*` (`GodSaveTheScreen.Setup.wixproj`, `Bundle.wxs`, `Theme.xml`, `Theme.de-DE.wxl`, `Theme.en-US.wxl`) (alle neu), `build/build-installer.ps1` (neu), `build/release.ps1`, `Directory.Packages.props`, `Directory.Build.props`, `.gitignore`, `docs/help/{de,en}/index.html`, `README.md`, `CHANGELOG.md`, `docs/agent/installer.md` (neu), `docs/agent/architecture.md`
- **Was wurde gemacht**: Setup-EXE (Burn-Bundle) und MSI je Plattform (x64, ARM64) in `dist\`, zusammen mit ZIP und `.sha256`. Installation „Nur für mich“ (`%LOCALAPPDATA%\Programs`, ohne Adminrechte) oder „Für alle Benutzer“ (`Program Files`), wählbar in beiden Oberflächen; Startmenü-Verknüpfung, Dateizuordnung `.gsts`, App-Paths-Eintrag, „Programm starten“ am Ende. Ein MSI für Deutsch und Englisch (eingebettete Sprachumwandlung, Windows wählt automatisch), Setup-EXE ebenfalls zweisprachig mit eigenem Theme (Lizenzanzeige, Optionsseite). Stille Installation: MSI `ALLUSERS=1`, `INSTALLFOLDER`; Setup-EXE `/quiet InstallScope=PerMachine`. Updates ersetzen die Installation derselben Art; Deinstallation entfernt auch den von der App gesetzten Autostart (HKCU), Benutzerdaten bleiben. `release.ps1` baut standardmäßig beide Plattformen und schreibt nach `dist\` (neu: `-SkipInstaller`)
- **Warum**: Nutzerwunsch (gesteuerte Installation im Firmenumfeld). Entscheidungen nach Rückfrage: WiX Toolset statt Velopack/Inno Setup; WiX 7 mit Annahme der OSMF-EULA (nur v7 erlaubt die Wahl der Installationsart in der EXE); ein mehrsprachiges MSI; Startmenü, `.gsts`; x64 und ARM64. „Mit Windows starten“ nach Rückmeldung wieder aus dem Setup entfernt, weil es in der App eingestellt wird
- **Seiteneffekte / Hinweise**: Keine Desktop-Verknüpfung, kein Autostart im Setup. Wechsel zwischen „Benutzer“ und „alle Benutzer“ ergibt zwei Installationen. Burns `/permachine`/`/peruser` wirken nicht (WixStdBA gibt die Installationsart vor), daher `InstallScope=`. Installer und Updates sind unsigniert (SmartScreen). Release-ZIP liegt jetzt in `dist\` statt `artifacts\release\`. Installer-Projekte gehören nicht zur Solution. Tests: Core 388, App 620 grün. Getestet: MSI und Setup-EXE still pro Benutzer (Installation, Update 1.10.0.0 → 1.10.0.1 (von der App gesetzter Autostart bleibt erhalten), Deinstallation ohne Rückstände inkl. dieses Autostart-Eintrags, deutsche Sprachauswahl), Oberflächen per Bildschirmfoto, ARM64-Build über `release.ps1`; offen: Installation pro Computer (UAC) und Start der ARM64-Pakete auf ARM-Hardware

### Setup: Zielordner und Startmenü-Verknüpfung wählbar – 22.10.2026
- **Kategorie**: Funktionserweiterung
- **Verbesserungsliste-ID**: – (Nutzerwunsch)
- **Version**: 1.10.1.0
- **Geänderte Dateien**: `installer/GodSaveTheScreen.Msi/Package.wxs`, `UI.wxs`, `Package.de-DE.wxl`, `Package.en-US.wxl`, `installer/GodSaveTheScreen.Setup/Bundle.wxs`, `Theme.xml`, `Theme.de-DE.wxl`, `Theme.en-US.wxl`, `GodSaveTheScreen.Setup.wixproj`, `Directory.Build.props`, `docs/help/{de,en}/index.html`, `README.md`, `CHANGELOG.md`, `docs/agent/installer.md`
- **Was wurde gemacht**: Setup-EXE: Optionsseite mit je einem Zielordner-Feld (mit „Durchsuchen“) für „Nur für mich“ und „Für alle Benutzer“ sowie Kontrollkästchen „Verknüpfung im Startmenü erstellen“; still `InstallFolder=…`, `StartMenuShortcut=0`. MSI: neuer Dialog „Zielordner“ nach der Installationsart (Ändern…, Pfadprüfung, Startmenü-Kontrollkästchen); still `INSTALLFOLDER=…`, `STARTMENUSHORTCUT=0`. Updates übernehmen ohne Angabe Ordner und Startmenü-Wahl der vorhandenen Installation (MSI und Setup-EXE lesen `Software\GodSaveTheScreen\Installer`)
- **Warum**: Nutzerwunsch
- **Seiteneffekte / Hinweise**: Ein selbst gewählter Ordner im MSI-Dialog bleibt beim Zurückgehen erhalten, solange die Installationsart gleich bleibt. Die Setup-EXE übergibt beide Ordner (`PERUSERFOLDER`/`PERMACHINEFOLDER`), das MSI nimmt den passenden. Getestet (pro Benutzer): MSI still mit Ordner/ohne Startmenü und Update mit zweitem Build (Wahl bleibt, `STARTMENUSHORTCUT=1` stellt Verknüpfung her), Setup-EXE still (Ordner mit Leerzeichen, Update übernimmt Wahl, Standardinstallation), Setup-EXE- und MSI-Oberfläche per UI Automation durchgeklickt (Ordner ändern, Häkchen entfernen, Zurück/Weiter, Vorbelegung beim Update), Deinstallation ohne Rückstände. Offen: pro Computer (UAC). App-Tests nicht neu ausgeführt (keine Code-Änderung an der App)

### README auf Englisch und Deutsch mit Screenshots – 22.10.2026
- **Kategorie**: Dokumentation
- **Verbesserungsliste-ID**: – (Nutzerwunsch, Vorbereitung der Veröffentlichung auf GitHub)
- **Version**: 1.10.1.0 (unverändert, keine Code-Änderung)
- **Geänderte Dateien**: `README.md` (jetzt Englisch), `README.de.md` (neu), `docs/meilensteine/M11-Feinschliff-Release.md`
- **Was wurde gemacht**: README in zwei Sprachen mit Sprachumschalter, Download-Abschnitt (Link auf GitHub-Releases), Bildschirmfotos aus `docs/help/{en,de}/images` (Editor, Startfenster, Panels Sprechblase/Stempel/Emoji, Zuschneiden, Einstellungen). Funktionsliste um Sprechblase, Stempel, Bilder als Objekte, Bildbereiche entfernen, wachsende Zeichenfläche, Drehung, Schatten/Kontur ergänzt; Tastenkürzel um K, S, I, W, D und `Strg+Umschalt+V`; Testaufruf über die Test-EXE statt `dotnet test`
- **Warum**: Nutzerwunsch
- **Seiteneffekte / Hinweise**: README nutzt dieselben Bilder wie die Hilfe – nach `generate-help-screenshots.ps1` sind sie automatisch aktuell. Der Releases-Link ist relativ (`../../releases`) und funktioniert nur auf GitHub

### Info-Seite: Entwickler und Link zur Projektseite – 22.10.2026
- **Kategorie**: Funktionserweiterung
- **Verbesserungsliste-ID**: – (Nutzerwunsch)
- **Version**: 1.10.2.0
- **Geänderte Dateien**: `Directory.Build.props`, `src/GodSaveTheScreen.App/Views/Settings/AboutPage.xaml`, `ViewModels/SettingsViewModel.cs`, `Resources/Strings*.resx`, `Strings.Designer.cs`, `tests/GodSaveTheScreen.App.Tests/M11Tests.cs`, `docs/help/{de,en}/index.html`, `docs/help/{de,en}/images/settings-about.png`, `CHANGELOG.md`, `docs/agent/architecture.md`
- **Was wurde gemacht**: Einstellungen → Info zeigt „Entwickelt von Patrick Semmler“ und unter „Projektseite (Quellcode, Releases, Fehlermeldungen)“ einen Link auf https://github.com/PatrickSemmler/GodSaveTheScreen. Name und URL stehen als `<Authors>`/`<RepositoryUrl>` in `Directory.Build.props` und gelangen per `AssemblyMetadata` in die Assembly. Hilfe (Abschnitt Info, Problembehebung) und Bildschirmfoto der Info-Seite aktualisiert
- **Warum**: Nutzerwunsch vor der Veröffentlichung auf GitHub; ersetzt das Release v1.10.1.0, das diese Angaben noch nicht hatte
- **Seiteneffekte / Hinweise**: Der Link öffnet sich nur bei `https`-URLs (Schutz gegen versehentlich andere Ziele). Beim Erzeugen der Hilfe-Bildschirmfotos ändern sich auch `crop-mode`, `editor-overview` und `panel-emoji` geringfügig (nicht deterministisch); diese wurden zurückgesetzt

### Rahmen und Kanteneffekte (M14) – 31.10.2026
- **Kategorie**: Funktionserweiterung
- **Verbesserungsliste-ID**: – (Nutzerwunsch, Feature-Vorschlag Nr. 9)
- **Version**: 1.11.0.0
- **Geänderte Dateien**: `src/GodSaveTheScreen.Core/Imaging/FrameStyle.cs`, `FrameLayout.cs`, `FrameGeometry.cs`, `Grayscale.cs` (alle neu), `ImageDocument.cs`, `ImageCodec.cs`, `Project/ProjectSerializer.cs`, `Settings/AppSettings.cs`, `Settings/ToolPresets.cs`, `src/GodSaveTheScreen.Rendering/FrameRenderer.cs` (neu), `DocumentExporter.cs`, `ProjectService.cs`, `src/GodSaveTheScreen.App/Editor/Tools/FrameTool.cs`, `Editor/FrameToolState.cs`, `Controls/FrameLayers.cs`, `ViewModels/FramePropertiesViewModel.cs` (alle neu), `Editor/EditorContext.cs`, `Editor/PresetStyles.cs`, `Editor/ToolDefaultsReset.cs`, `Editor/Tools/ToolRegistry.cs`, `Controls/EditorCanvas.xaml(.cs)`, `Controls/PropertyPanel.xaml`, `ViewModels/EditorViewModel.cs`, `PresetListViewModel.cs`, `Views/EditorWindow.xaml.cs`, `Resources/Strings*.resx`, `Strings.Designer.cs`, Tests (`FrameTests.cs` in Core, `FrameToolTests.cs` in App, `HelpScreenshotGenerator.cs`), Hilfe (`docs/help/{de,en}/index.html`, Bilder `icon-frame`/`panel-frame`, neu erzeugte Bilder mit Werkzeugleiste), `README.md`, `README.de.md`, `CHANGELOG.md`, `Directory.Build.props`, `docs/agent/architecture.md`, `docs/meilensteine/M14-Rahmen-Kanteneffekte.md`
- **Was wurde gemacht**: Werkzeug „Rahmen“ (`F`) mit Karten und Ein/Aus-Schaltern für Rand (je Seite), Schatten, abgerundete Ecken, abgerissene Kante (Seiten, Tiefe, Zackenbreite, „Neu würfeln“), Vignette und Graustufen, „Rahmen entfernen“ und fünf eingebauten Vorlagen (`FramePresets.BuiltIn`, nicht löschbar) neben eigenen Vorlagen (`PresetKind.Frame`). Modell `ImageDocument.Frame` (`FrameStyle?`, leer → `null`), `OutputBounds` (Ergebnisbild) neben `EffectiveBounds` (Inhalt), `EffectiveImage` (maskiertes Bild, bei Graustufen grau). Eine gemeinsame Zeichenroutine (`FrameRenderer`) für Anzeige (`FrameBackLayer`, `FrameOverLayer`, Clip auf `BaseImage` und `Annotations`) und Export (`DocumentExporter.Render` = `RenderContent` + Rahmen)
- **Warum**: Nutzerwunsch; legt die Grundlage für M15 (Bild verschönern)
- **Seiteneffekte / Hinweise**: Das exportierte Bild ist um Rand und Schatten größer (Bildgröße in der Statusleiste, Fenstergröße, Zoom-Anpassung folgen `OutputBounds`); Mausposition und Pipette bleiben relativ zum Inhalt (`RenderContent`). Bei abgerissener Kante hat der Rand überall die größte eingestellte Breite. Schatten folgt der Deckung des gerenderten Inhalts, wird in der Anzeige nach jedem Undo-Schritt verzögert neu berechnet (Full HD ca. 110–220 ms). Graustufen färben `EffectiveImage`, `MaskedImage` bleibt farbig (Zauberstab, Rand-Erkennung). Undo über `PropertyChangeAction<FrameStyle?>` (Schlüssel `Frame`, Entfernen und Vorlagen mit eigenem Schlüssel). `AppSettings.FrameDefaults` merkt die zuletzt genutzten Werte je Effekt. Projektformat bleibt v1 (Feld `frame` nur bei gesetztem Rahmen; Golden-Dateien unverändert; ältere Programmversionen zeigen das Bild ohne Rahmen und in Farbe). Tests: Core 414, App 660 grün; Anzeige für Polaroid, alle Effekte und Zuschnitt plus Rahmen per Bildschirmfoto geprüft, manuelle Prüfung der Bedienung im laufenden Editor steht noch aus

### Bild verschönern (M15) – 31.10.2026
- **Kategorie**: Funktionserweiterung
- **Verbesserungsliste-ID**: – (Nutzerwunsch, Feature-Vorschlag Nr. 10)
- **Version**: 1.12.0.0
- **Geänderte Dateien**: `src/GodSaveTheScreen.Core/Imaging/FrameBackground.cs` (neu), `FrameStyle.cs`, `FrameLayout.cs`, `Project/ProjectSerializer.cs`, `Settings/AppSettings.cs`, `src/GodSaveTheScreen.Rendering/FrameRenderer.cs`, `src/GodSaveTheScreen.App/Editor/FrameToolState.cs`, `Editor/FramePresetThumbnails.cs` (neu), `Editor/PresetStyles.cs`, `Controls/FrameLayers.cs`, `Controls/PropertyPanel.xaml`, `Controls/PresetList.xaml`, `ViewModels/FramePropertiesViewModel.cs`, `ViewModels/PresetListViewModel.cs`, `ViewModels/EditorViewModel.cs`, `Resources/Strings*.resx`, `Strings.Designer.cs`, Tests (`FrameBackgroundTests.cs` in Core und App, `FrameToolTests.cs`, `HelpScreenshotGenerator.cs`), Hilfe (`docs/help/{de,en}/index.html`, `panel-frame.png`), `README.md`, `README.de.md`, `CHANGELOG.md`, `Directory.Build.props`, `docs/agent/architecture.md`, `docs/meilensteine/M15-Bild-verschoenern.md`, `docs/Umsetzungsplan.md`
- **Was wurde gemacht**: Das Rahmen-Werkzeug bekommt Hintergrund (einfarbig, Verlauf aus zwei Farben mit Winkel, eigenes Bild als Füllung), Innenabstand und festes Seitenverhältnis (16:9, 4:3, 1:1, 9:16, benutzerdefiniert; die Ausgabe wird nur vergrößert). Sechs neue eingebaute Vorlagen (Präsentation Blau, Sonnenuntergang, Neutral Grau, Dunkel, Social 1:1, Folie 16:9), Rahmenvorlagen als Raster mit Vorschaubildern. Das Hintergrundbild liegt als Eintrag `image-<sha256>.*` im Projekt (geteilt mit Bildobjekten)
- **Warum**: Nutzerwunsch; Screenshots mit einem Klick für Folien und soziale Medien aufbereiten
- **Seiteneffekte / Hinweise**: Einstellungen und eigene Vorlagen speichern nur die Art des Hintergrunds, nie das Bild; eine Bild-Vorlage ohne vorhandenes Bild wird einfarbig. Zu große Ergebnisse verhindern das Seitenverhältnis (Hinweis im Panel). Die berechneten Eigenschaften von `FrameStyle` tragen jetzt `[JsonIgnore]` (vorher standen `HasBorder` & Co. im Projekt-JSON; beim Lesen egal). Ältere Programmversionen zeigen Projekte ohne Hintergrund. Tests: Core 444, App 688 grün; manuelle Prüfung der Bedienung im laufenden Editor steht noch aus

### Texterkennung (M16) – 31.10.2026
- **Kategorie**: Funktionserweiterung
- **Verbesserungsliste-ID**: – (Nutzerwunsch, Feature-Vorschlag Nr. 13)
- **Version**: 1.13.0.0
- **Geänderte Dateien**: `src/GodSaveTheScreen.Ocr/*` (neues Projekt: `WindowsOcrService`), `GodSaveTheScreen.slnx`, `src/GodSaveTheScreen.Core/Ocr/*` (`OcrTypes`, `OcrTextBuilder`, `OcrTiling`, `OcrImagePrep`), `Capture/CaptureMode.cs`, `Settings/AppSettings.cs`, `Services/Interfaces.cs` (`SetText`), `src/GodSaveTheScreen.App/GodSaveTheScreen.App.csproj` (TFM `net10.0-windows10.0.19041.0`, Verweis auf `Ocr`), `Capture/CaptureCoordinator.cs`, `CaptureModeNames.cs`, `SelectionService.cs`, `SelectionOverlayWindow.xaml.cs`, `Services/OcrResultPresenter.cs`, `ClipboardService.cs`, `CaptureServices.cs`, `HotkeyService.cs`, `TrayService.cs`, `HelpService.cs`, `Hosting/CommandLine.cs`, `AppServiceCollectionExtensions.cs`, `Editor/OcrSource.cs`, `ShortcutCatalog.cs`, `ViewModels/OcrResultViewModel.cs`, `EditorViewModel.cs`, `SettingsViewModel.cs`, `StartViewModel.cs`, `Views/OcrResultWindow.xaml(.cs)`, `EditorWindow.xaml(.cs)`, `Settings/CapturePage.xaml`, `Controls/EditorCanvas.xaml`, `Resources/Strings*.resx`, `Strings.Designer.cs`, Tests (`OcrTests.cs` in Core und App, `M2Tests.cs`, `M4Tests.cs`, `M11Tests.cs`, `WindowSmokeTests.cs`, `HelpScreenshotGenerator.cs`, `App.Tests.csproj`), `build/generate-notices.ps1`, `THIRD-PARTY-NOTICES.txt`, Hilfe (`docs/help/{de,en}/index.html`, neue/neu erzeugte Bilder), `README.md`, `README.de.md`, `CHANGELOG.md`, `Directory.Build.props`, `docs/agent/architecture.md`, `docs/Umsetzungsplan.md`, `docs/meilensteine/M16-Texterkennung.md`
- **Was wurde gemacht**: Neue Aufnahmeart „Text aufnehmen“ (Hotkey `Strg+Umschalt+5`, Tray, Startfenster, `--capture text`) und Editor-Befehl „Text erkennen“ (`Strg+Umschalt+T`): lokale Erkennung über `Windows.Media.Ocr` in einem neuen Projekt `GodSaveTheScreen.Ocr`, Ergebnisfenster mit bearbeitbarem Text, Sprachwahl, Tabulator-Schalter, Kopieren und „Im Editor öffnen“. Lange Bilder werden in überlappenden Streifen erkannt, kleine Schrift (< 10 px Wortrechteckhöhe) zusätzlich 2× bzw. 3× vergrößert (an selbst gerenderten Mustern gemessen)
- **Warum**: Nutzerwunsch; Text aus Bildschirmbereichen ohne Abtippen übernehmen
- **Seiteneffekte / Hinweise**: `App` und `App.Tests` haben jetzt das Zielframework `net10.0-windows10.0.19041.0`; die Programmdatei wird rund 17 MB größer (x64 84,8 → 102,5 MB). Erkannt werden nur installierte Windows-Sprachpakete. `CaptureCoordinator` und `EditorViewModel` haben einen optionalen Konstruktorparameter für den Presenter, `ISelectionService` einen zusätzlichen Overload mit Hinweistext, `IClipboardService.SetText`. Die Tray-Linksklick-Aktion und die Standardmodus-Liste kennen „Text“ bewusst nicht. Tests: Core 490, App 744 grün; manuelle Prüfung im laufenden Programm steht noch aus

### Scroll-Aufnahme (M17) – 31.10.2026
- **Kategorie**: Funktionserweiterung
- **Verbesserungsliste-ID**: – (Nutzerwunsch, Feature-Vorschlag Nr. 16)
- **Version**: 1.14.0.0
- **Geänderte Dateien**: `src/GodSaveTheScreen.Core/Imaging/ScrollStitcher.cs`, `FrameCompare.cs` (neu), `Capture/CaptureMode.cs`, `Settings/AppSettings.cs`, `src/GodSaveTheScreen.Capture/Scrolling/*` (neu: `IScrollDriver`, `ScrollDrivers` = Mausrad/Nachricht/Tastatur, `UiaScrollDriver` samt `UiaScrollable`, `ScrollInput`, `ScrollDriverSelector` samt `RegionSettler`, `ScrollTargetResolver`, `ScrollCaptureEngine`), `ScreenCaptureService.cs`, `Services.cs` (`CaptureRegion`), `NativeMethods.txt`, `CaptureServiceCollectionExtensions.cs`, `src/GodSaveTheScreen.App/Capture/ScrollCaptureSession.cs`, `ScrollCaptureView.cs`, `ScrollCaptureBar.xaml(.cs)`, `ScrollCaptureFrame.xaml(.cs)` (neu), `CaptureCoordinator.cs`, `CaptureModeNames.cs`, `Services/WindowExclusionService.cs` (`RegisterAlwaysExcluded`), `HotkeyService.cs`, `TrayService.cs`, `Hosting/CommandLine.cs`, `AppServiceCollectionExtensions.cs`, `Editor/ShortcutCatalog.cs`, `ViewModels/StartViewModel.cs`, `SettingsViewModel.cs`, `Views/EditorWindow.xaml`, `Views/Settings/CapturePage.xaml`, `Resources/Strings*.resx`, `Strings.Designer.cs`, Tests (`ScrollStitcherTests.cs` in Core, `ScrollCaptureTests.cs` in App, `WindowSmokeTests.cs`, `M2Tests.cs`, `M11Tests.cs`, `OcrTests.cs`), Hilfe (`docs/help/{de,en}/index.html`), `README.md`, `README.de.md`, `CHANGELOG.md`, `Directory.Build.props`, `docs/agent/architecture.md`, `docs/Umsetzungsplan.md`, `docs/meilensteine/M17-Scroll-Capture.md`
- **Was wurde gemacht**: Neue Aufnahmeart „Scroll-Aufnahme“ (`Strg+Umschalt+6`, Tray, Startfenster, Editor-Menü, `--capture scroll`): Fenster anklicken (größtes scrollbares UIA-Element, sonst Clientbereich) oder Bereich aufziehen; lange Inhalte werden bis 16.384 px (oder der Texturgrenze der Grafikkarte) als ein Bild aufgenommen. Treiber in der Reihenfolge UI-Automation, Mausrad, `WM_VSCROLL`, Tastatur; der erste, der den Inhalt bewegt, gewinnt. `ScrollStitcher` (rein, in Core) setzt die Bilder zusammen: Zeilen-Hash und Helligkeitskorrelation, pixelweise Prüfung, feste Kopf-/Fußzeilen einmal, Seitenleisten ignoriert, Bildlaufleiste abgeschnitten, Vergleich gegen das Ende des Ergebnisses. Steuerleiste (Status, Höhe, Vorschau, Auto/Manuell, „Zuerst zum Anfang scrollen“, Fertig, Abbrechen) und Rahmen sind immer von der Aufnahme ausgeschlossen; `Eingabe` beendet, `Esc` verwirft. Reagiert das Programm nicht, geht es im manuellen Modus weiter; bei Limit, Zeitlimit oder Bruch gibt es das bisherige Ergebnis mit Hinweis. Einstellungen: Hotkey, Zusatzwartezeit (0–2000 ms), „Zuerst zum Anfang scrollen“
- **Warum**: Nutzerwunsch
- **Seiteneffekte / Hinweise**: Kein Freeze-Frame in diesem Modus (der Snapshot dient nur der Auswahl). Das Mausrad bewegt den Zeiger kurz über den Bereich und zurück (ein `SendInput`-Aufruf), im Bild ist er nie. Programme mit höheren Rechten lassen sich nicht automatisch scrollen (manueller Modus). Vorversuch an Chrome und Notepad++ (Edge und Firefox blockierten Willkommensdialoge frischer Profile); Anlaufzeit von 120 ms nach Scrollbefehlen und mehrfache UIA-Suche waren dabei nötig. `CaptureMode.Scrolling` steht am Enum-Ende; `Text` bleibt 4. Projektformat unverändert. Tests: Core 516, App 769 grün; echte Sitzung gegen Chrome (31 Bilder, 16.384 px, ohne Naht, Leiste und Rahmen nicht im Bild); Hotkey-Durchlauf im laufenden Programm 31.10.2026 geprüft (siehe nächster Eintrag); offen: übrige Programme, 125/150 %, Mehrmonitor, Adminfenster, `Esc`/`Eingabe` und manueller Modus im echten Ablauf, Edge, Testkatalog

### Fensterauswahl übergeht durchklickbare Überlagerungen – 31.10.2026
- **Kategorie**: Bugfix
- **Verbesserungsliste-ID**: – (Fund beim Durchspielen der Scroll-Aufnahme)
- **Version**: 1.14.0.1
- **Geänderte Dateien**: `src/GodSaveTheScreen.Capture/WindowEnumerator.cs`, `tests/GodSaveTheScreen.App.Tests/WindowEnumeratorTests.cs` (neu), `CHANGELOG.md`, `Directory.Build.props`
- **Was wurde gemacht**: `WindowEnumerator` lässt Fenster mit `WS_EX_LAYERED` und `WS_EX_TRANSPARENT` aus (`IsClickThroughOverlay`)
- **Warum**: Ein vollflächiges, durchklickbares Fenster eines anderen Programms (hier die Bildschirmüberlagerung der Claude-App) lag über dem Ziel; die Fensterauswahl nahm es als Treffer, und die Scroll-Aufnahme lief auf dem ganzen Bildschirm statt auf Chrome
- **Seiteneffekte / Hinweise**: Gilt für alle Fenster-Aufnahmen. Fenster mit beiden Stilen sind nicht mehr wählbar (Windows trifft sie bei der Mausauswahl ebenfalls nicht)

### Karten im Eigenschaftenpanel klappen per Klick auf – 1.11.2026
- **Kategorie**: Bugfix
- **Verbesserungsliste-ID**: – (Nutzermeldung)
- **Version**: 1.14.0.2
- **Geänderte Dateien**: `src/GodSaveTheScreen.App/Controls/PropertyPanel.xaml`, `tests/GodSaveTheScreen.App.Tests/WindowSmokeTests.cs`, `CHANGELOG.md`, `Directory.Build.props`
- **Was wurde gemacht**: Der Kopf-`ToggleButton` der `PanelSection`-Vorlage füllt jetzt den ganzen Kopf (`HorizontalAlignment`/`VerticalAlignment` = Stretch, `MinHeight`/`Padding`/`Margin` = 0) und liegt über Titel und Kurzfassung, unter dem Ein/Aus-Schalter
- **Warum**: Der implizite WPF-UI-Stil des `ToggleButton` richtet ihn links aus; die Vorlage hat keinen Inhalt, daher war der Button nur 2 × 2 Pixel groß (Rahmenstärke) und Klicks auf den Kopf erreichten ihn nicht. Nur Karten mit Schalter klappten auf/zu (über `OnSwitchClick` bzw. den `IsOn`-Trigger)
- **Seiteneffekte / Hinweise**: Regressionsprüfung im Editor-Smoke-Test (`HeaderClickToggles`: Kopfbreite = Kartenbreite, `InputHitTest` links/Mitte/rechts trifft den Button, Umschalten über die Automation setzt `IsExpanded`). Tests: App 774 grün; manuelle Prüfung der Mausbedienung im laufenden Editor steht noch aus

### Meilensteine und Umsetzungsplan nur noch lokal – 1.11.2026
- **Kategorie**: Technik
- **Verbesserungsliste-ID**: – (Nutzerwunsch)
- **Version**: unverändert (keine Code-Änderung)
- **Geänderte Dateien**: `.gitignore`, `README.md`, `README.de.md`, `docs/agent/architecture.md`, `CLAUDE.md`; aus dem Repository entfernt: `docs/Umsetzungsplan.md`, `docs/meilensteine/*`
- **Was wurde gemacht**: Beide per `git rm --cached` aus dem Repository genommen und in die `.gitignore` eingetragen; Links in den READMEs entfernt
- **Warum**: Nutzerwunsch
- **Seiteneffekte / Hinweise**: Die Dateien liegen weiter lokal, frische Klone haben sie nicht. In der Git-Historie bleiben die alten Stände erhalten


### Speicherzustand: neue Screenshots und Änderungen beim Speichern – 1.11.2026
- **Kategorie**: Bugfix
- **Verbesserungsliste-ID**: #9, #10
- **Version**: 1.14.0.3
- **Geänderte Dateien**: `src/GodSaveTheScreen.Core/Undo/UndoManager.cs`, `Imaging/ImageDocument.cs`, `src/GodSaveTheScreen.App/ViewModels/EditorViewModel.cs`, `tests/GodSaveTheScreen.Core.Tests/UndoManagerTests.cs`, `Directory.Build.props`
- **Was wurde gemacht**: `ImageDocument.IsDirty = true` bei Undo-Stand am Speicherpunkt entwertet den Speicherpunkt (`UndoManager.InvalidateSavePoint`), sodass „Objekt hinzufügen → Rückgängig“ ein nie gespeichertes Dokument nicht sauber macht (neue Aufnahme, Zwischenablage, OCR, wiederhergestellte Sicherung). `UndoManager.Revision` zählt Änderungen; Speichern merkt sich die Revision vor dem Schreiben und `MarkSaved(revision)` lässt das Dokument dirty, wenn sich währenddessen etwas geändert hat. Speichern (Bild/Projekt) läuft pro Editor nacheinander (`SemaphoreSlim`), `ConfirmCloseAsync` wartet auf einen laufenden Vorgang
- **Warum**: Beim Schließen wurde nicht nachgefragt bzw. spätere Änderungen galten als mitgespeichert; die Sicherung ignorierte sie
- **Seiteneffekte / Hinweise**: Die Revision wird beim Projektspeichern vor dem Kodieren erfasst; Änderungen während des Kodierens bleiben konservativ „ungespeichert“, auch wenn sie schon in der Datei sind. Nach einer Änderung während des Speicherns macht Rückgängig das Dokument nicht mehr sauber (bis zum nächsten Speichern). Tests: Core 520, App 774 grün

### Sicherungen bei fehlgeschlagener Wiederherstellung behalten – 1.11.2026
- **Kategorie**: Bugfix
- **Verbesserungsliste-ID**: #8
- **Version**: 1.14.0.4
- **Geänderte Dateien**: `src/GodSaveTheScreen.App/Services/AutoBackupService.cs`, `Resources/Strings*.resx`, `Strings.Designer.cs`, `tests/GodSaveTheScreen.App.Tests/M10Tests.cs`, `Directory.Build.props`
- **Was wurde gemacht**: `RecoverAsync` löscht eine Sicherung nur noch nach erfolgreichem Öffnen oder ausdrücklichem „Verwerfen“. Lesefehler (IO) lassen die Datei unverändert für den nächsten Start liegen; ein beschädigtes Archiv (`ProjectFormatException`) wird zu `<name>.gsts.<Zeitstempel>.defekt` umbenannt. Danach meldet ein Dialog Anzahl und Ordner; übrige Sicherungen werden trotzdem wiederhergestellt
- **Warum**: Ein vorübergehender Lesefehler zerstörte bisher die einzige Kopie ungespeicherter Arbeit
- **Seiteneffekte / Hinweise**: `.defekt`-Dateien bleiben dauerhaft im Sicherungsordner (keine Bereinigung). Tests: App 775 grün

### Automatische Sicherung: Lebenszyklus und frühe Registrierung – 1.11.2026
- **Kategorie**: Bugfix
- **Verbesserungsliste-ID**: #11, #14
- **Version**: 1.14.0.5
- **Geänderte Dateien**: `src/GodSaveTheScreen.App/Services/AutoBackupService.cs`, `EditorService.cs`, `tests/GodSaveTheScreen.App.Tests/AutoBackupLifecycleTests.cs` (neu), `Directory.Build.props`, `docs/agent/architecture.md`
- **Was wurde gemacht**: Je Dokument ein Gate (`SemaphoreSlim`), das Schreiben und Löschen der Sicherung ordnet; nach dem Schreiben wird neu geprüft (gespeichert oder geschlossen → die neue Datei wird sofort wieder entfernt). Schließen markiert den Zustand als `Closed`, löst die Abonnements und löscht erst nach dem laufenden Schreibvorgang. Neues Ereignis `IEditorService.DocumentOpened`: der Dienst registriert neue Dokumente sofort (statt erst im 60-s-Lauf) und startet für ungespeichert geöffnete den Idle-Timer; beim Start werden schon offene Dokumente registriert. `BackupAllAsync` überspringt zwischenzeitlich geschlossene Dokumente
- **Warum**: Gespeicherte oder verworfene Arbeit tauchte als Absturz-Wiederherstellung wieder auf; Änderungen kurz nach dem Öffnen blieben bis zu 60 s ungesichert
- **Seiteneffekte / Hinweise**: Der Dienst nutzt `Dispatcher.CurrentDispatcher`, wenn es keine `Application` gibt (Tests). Tests: App 781 grün

### Automatisches Speichern schreibt atomar – 1.11.2026
- **Kategorie**: Bugfix
- **Verbesserungsliste-ID**: #3
- **Version**: 1.14.0.6
- **Geänderte Dateien**: `src/GodSaveTheScreen.App/Capture/PostCaptureActions.cs`, `tests/GodSaveTheScreen.App.Tests/M3Tests.cs`, `Directory.Build.props`
- **Was wurde gemacht**: `AutoSaveAction` schreibt in `<Ziel>.<Guid>.tmp` und ersetzt dann per `File.Move(overwrite)`; die Temp-Datei wird im Fehlerfall entfernt
- **Warum**: Ein Abbruch (Absturz, voller Datenträger) hinterließ eine abgeschnittene Bilddatei unter dem Zielnamen
- **Seiteneffekte / Hinweise**: Dateinamenslogik unverändert. Tests: Core 520, App 782 grün

### Beschädigte Einstellungsdatei wird gesichert – 1.11.2026
- **Kategorie**: Bugfix
- **Verbesserungsliste-ID**: #4
- **Version**: 1.14.0.7
- **Geänderte Dateien**: `src/GodSaveTheScreen.Core/Settings/JsonSettingsService.cs`, `tests/GodSaveTheScreen.Core.Tests/JsonSettingsServiceTests.cs`, `Directory.Build.props`
- **Was wurde gemacht**: Bei ungültigem JSON wird `settings.json` zu `settings.json.<Zeitstempel>-<id>.bad` umbenannt; die App startet mit Standardwerten. Gelingt das Beiseitelegen nicht oder war der Zugriff nur vorübergehend gestört (IO), merkt sich der Dienst die Datei als „nicht lesbar“ und `SaveAsync` überschreibt sie nicht, bis sie gesichert werden konnte (dann beim nächsten Speichern)
- **Warum**: Beim ersten Speichern gingen sonst alle Vorlagen und Einstellungen unbemerkt verloren
- **Seiteneffekte / Hinweise**: Der Benutzer bekommt keinen Dialog, nur Log-Einträge. Bei einem vorübergehenden Lesefehler wird die (evtl. gültige) Datei beim ersten Speichern ebenfalls als `.bad` weggelegt und durch die Standardwerte plus aktuelle Änderungen ersetzt. `.bad`-Dateien werden nicht aufgeräumt. Tests: Core 522, App 782 grün

### SDK-Auswahl in global.json gültig – 1.11.2026
- **Kategorie**: Technik
- **Verbesserungsliste-ID**: #12 (und #7 Dokumentation)
- **Version**: 1.14.0.8
- **Geänderte Dateien**: `global.json`, `README.md`, `README.de.md`, `CLAUDE.md`, `Directory.Build.props`
- **Was wurde gemacht**: `sdk.version` = 10.0.100 mit `rollForward: latestFeature`; Testhinweise in READMEs und CLAUDE.md auf `dotnet test GodSaveTheScreen.slnx` berichtigt
- **Warum**: Die Datei ohne `version` wurde vom SDK als ungültig ignoriert; die Aussage „dotnet test führt 0 Tests aus“ stimmte nicht mehr
- **Seiteneffekte / Hinweise**: Mindestens SDK 10.0.100 nötig. Tests: `dotnet test` im Solution-Root 1304 grün (Core + App)

### Originalinhalt-Hinweis auch bei Zuschnitt und Maske – 1.11.2026
- **Kategorie**: Sicherheit
- **Verbesserungsliste-ID**: #15
- **Version**: 1.14.1.0
- **Geänderte Dateien**: `ViewModels/EditorViewModel.cs`, `Resources/Strings*.resx`, `docs/help/{de,en}/index.html`, `tests/…/M10Tests.cs`, `Directory.Build.props`
- **Was wurde gemacht**: Der einmalige Hinweis nach dem Projektspeichern erscheint auch bei Zuschnitt und entfernten (transparenten) Bereichen, nicht nur bei Unschärfe; Texte (DE/EN) und Hilfe nennen alle drei Fälle
- **Warum**: Weggeschnittene oder radierte Inhalte bleiben im Projekt lesbar, ohne dass der Benutzer es erfuhr
- **Seiteneffekte / Hinweise**: Hinweis weiterhin nur einmal je Editor. Tests: Speichern-Tests 24 grün

### Beispieldateiname unter dem Dateinamensmuster – 1.11.2026
- **Kategorie**: Funktionserweiterung
- **Verbesserungsliste-ID**: #16
- **Version**: 1.14.2.0
- **Geänderte Dateien**: `ViewModels/SettingsViewModel.cs`, `Views/Settings/PostCapturePage.xaml`, `Resources/Strings*.resx`, `Strings.Designer.cs`, `tests/…/M3Tests.cs`, `Directory.Build.props`
- **Was wurde gemacht**: Einstellungen → Nach der Aufnahme zeigt unter dem Muster einen Beispielnamen (Datum jetzt, Modus „Rechteck“, Beispiel-Fenstertitel, Zähler 001, gewählte Endung); `FileNamePreview` nutzt `FileNamePattern.Render`
- **Warum**: Wirkung eigener Muster sofort sichtbar
- **Seiteneffekte / Hinweise**: Das Musterfeld übernimmt jetzt bei jedem Tastendruck (vorher beim Verlassen) und speichert dabei die Einstellungen. Keine Kollisionssuche, keine Dateien. Tests: App 786 grün

### Editor-Fenster merkt sich Größe und Zustand – 1.11.2026
- **Kategorie**: Usability
- **Verbesserungsliste-ID**: #6
- **Version**: 1.14.3.0
- **Geänderte Dateien**: `Core/Settings/EditorWindowPlacement.cs` (neu), `AppSettings.cs`, `App/Views/EditorWindow.xaml.cs`, `Services/EditorService.cs`, Tests (`EditorWindowPlacementTests.cs` neu, `M11Tests.cs`), `Directory.Build.props`, `docs/agent/architecture.md`
- **Was wurde gemacht**: Beim Schließen speichert der Editor Größe (normaler Zustand) und Maximiert-Zustand in `AppSettings.EditorWindow`; der nächste Editor übernimmt sie, begrenzt auf den Arbeitsbereich des Monitors am Mauszeiger (Mindestgröße bleibt)
- **Warum**: Nutzerwunsch aus der Verbesserungsliste: wiederholtes Vergrößern entfällt
- **Seiteneffekte / Hinweise**: Gemerkt wird nur die Größe, nicht die Position (Fenster erscheint weiter zentriert auf dem Monitor am Mauszeiger). Mit gemerktem Wert entfällt die bildabhängige Startgröße. Tests: Core 524+, App 786 grün (gesamt 1316); manuelle Prüfung im laufenden Editor steht noch aus

### GIF-Einzelbildauswahl mit begrenztem Speicher – 1.11.2026
- **Kategorie**: Performance
- **Verbesserungsliste-ID**: #13
- **Version**: 1.14.4.0
- **Geänderte Dateien**: `src/GodSaveTheScreen.Rendering/ImageImport.cs`, `App/Views/FramePickerDialog.xaml(.cs)`, `Resources/Strings*.resx`, `Strings.Designer.cs`, `tests/…/ImageObjectTests.cs`, `Directory.Build.props`
- **Was wurde gemacht**: `ImageImport.ComposeGif` merkt nur noch das zuletzt zusammengesetzte Bild (ein Rückwärtssprung beginnt neu) statt ein Vollbild je Einzelbild. Der Auswahldialog erzeugt die Vorschauen in Portionen zu 8 Bildern über den Dispatcher, zeigt „Vorschauen werden geladen … x von y“ und bricht beim Schließen ab
- **Warum**: Bis zu 500 Vollbilder (rechnerisch ca. 3,9 GiB bei Full HD) und ein blockierter Oberflächenthread beim Öffnen
- **Seiteneffekte / Hinweise**: Reihenfolge der Vorschauen ist fortlaufend, daher keine Neuberechnung; wird später ein früheres Einzelbild eingefügt, wird bis dorthin neu zusammengesetzt (GIF-Disposal 2/3 unverändert). Test für beliebige Zugriffsreihenfolge ergänzt. Tests: 1317 grün; Speicherverbrauch und Ladezustand nicht an einem großen GIF gemessen

### Letzten Bereich erneut aufnehmen (M18) – 3.11.2026
- **Kategorie**: Funktionserweiterung
- **Verbesserungsliste-ID**: – (Nutzerwunsch, Feature-Vorschlag Nr. 1)
- **Version**: 1.15.0.0
- **Geänderte Dateien**: `src/GodSaveTheScreen.Core/Capture/CaptureMode.cs`, `Settings/AppSettings.cs`, `IAppPaths.cs`, `AppPaths.cs`, `src/GodSaveTheScreen.App/Capture/LastRegionStore.cs` (neu), `CaptureCoordinator.cs`, `CaptureModeNames.cs`, `Hosting/AppServiceCollectionExtensions.cs`, `CommandLine.cs`, `Services/HotkeyService.cs`, `TrayService.cs`, `Editor/ShortcutCatalog.cs`, `ViewModels/StartViewModel.cs`, `SettingsViewModel.cs`, `Views/EditorWindow.xaml`, `Resources/Strings*.resx`, `Strings.Designer.cs`, Tests (`LastRegionTests.cs` neu, `M2Tests.cs`, `M11Tests.cs`, `ScrollCaptureTests.cs`, `OcrTests.cs`), Hilfe (`docs/help/{de,en}/index.html`), `README.md`, `README.de.md`, `CHANGELOG.md`, `Directory.Build.props`, `docs/agent/architecture.md`, `docs/meilensteine/M18-Letzter-Bereich.md`
- **Was wurde gemacht**: Neue Aufnahmeart `LastRegion` (`Strg+Umschalt+7`, Tray, Startfenster, Editor-Menü, `--capture last`): nimmt den zuletzt aufgenommenen Bereich ohne neue Auswahl erneut auf. Gemerkt werden Rechteck, Fenster (dessen Fläche), Freiform (mit Polygon) und Vollbild in `last-region.json` (nur Koordinaten, übersteht Neustart). Fehlt der Bereich oder liegt er nicht voll auf den Monitoren (`LastRegionCheck`), öffnet sich die Rechteckauswahl mit Hinweis
- **Warum**: Nutzerwunsch; deckungsgleiche Vorher/Nachher-Bilder und Bildfolgen
- **Seiteneffekte / Hinweise**: Fenster werden bei der Wiederholung als Snapshot-Ausschnitt aufgenommen (kein `PrintWindow`, keine transparenten Ecken). Vollbild über alle Monitore mit toten Zonen fällt immer auf die Auswahl zurück. Text und Scroll-Aufnahme ändern den Bereich nicht. Tests: gesamt 1342 grün (Core + App); manuelle Prüfung (zwei Monitore, Monitor trennen, Neustart) steht noch aus

### Aufnahme ohne Editor, mit Zielauswahl (M19) – 3.11.2026
- **Kategorie**: Funktionserweiterung
- **Verbesserungsliste-ID**: – (Nutzerwunsch, Feature-Vorschlag Nr. 3)
- **Version**: 1.16.0.0
- **Geänderte Dateien**: `src/GodSaveTheScreen.Core/Settings/AppSettings.cs`, `src/GodSaveTheScreen.App/Capture/CaptureDestinations.cs`, `CaptureToastHost.cs`, `CaptureResultViewFactory.cs`, `CaptureToastWindow.xaml(.cs)`, `CaptureMenuWindow.xaml(.cs)` (alle neu), `PostCaptureActions.cs`, `CaptureCoordinator.cs`, `Services/CaptureServices.cs`, `WindowVisibilityService.cs`, `Hosting/AppServiceCollectionExtensions.cs`, `App.xaml.cs`, `NativeMethods.txt`, `ViewModels/CaptureResultViewModel.cs` (neu), `SettingsViewModel.cs`, `Views/Settings/PostCapturePage.xaml`, `Resources/Strings*.resx`, `Strings.Designer.cs`, Tests (`AfterCaptureTests.cs` neu, `JsonSettingsServiceTests.cs`, `WindowSmokeTests.cs`, `M2Tests.cs`, `M3Tests.cs`), Hilfe (`docs/help/{de,en}/index.html`), `README.md`, `README.de.md`, `CHANGELOG.md`, `Directory.Build.props`, `docs/agent/architecture.md`
- **Was wurde gemacht**: Einstellung `AfterCapture` (Editor/Hinweis/Menü) ersetzt das gesperrte Kontrollkästchen; `OpenEditorAction` wurde `PresentCaptureAction`. Hinweis (unten rechts, ohne Fokus, Stapel bis 4) und Menü (am Mauszeiger, Tastatur) bieten Bearbeiten, Kopieren, Speichern, Speichern unter … als `ICaptureDestination`. Zwischenablage und Auto-Speichern rendern über `IDocumentExporter` (Objekte und Rahmen im Bild)
- **Warum**: Nutzerwunsch; nach einer Aufnahme soll nicht zwingend der Editor aufgehen
- **Seiteneffekte / Hinweise**: Standard bleibt Editor. Ungesicherte Bilder werden bei Überlauf und Beenden in den Standardordner gespeichert. Im Hinweis- und Menümodus keine Tray-Meldung „Gespeichert unter“. Bildschirmfotos der Hilfe (`settings-postcapture.png`) noch nicht neu erzeugt. Tests: gesamt 1376 grün; manuelle Prüfung (Fokus, 100/150 %, Mehrmonitor, Serie mit `Strg+Umschalt+7`, Sprachausgabe) steht noch aus

### Mauszeiger als verschiebbares Objekt (M20) – 3.11.2026
- **Kategorie**: Funktionserweiterung
- **Verbesserungsliste-ID**: – (Nutzerwunsch, Feature-Vorschlag Nr. 4)
- **Version**: 1.16.1.0
- **Geänderte Dateien**: `src/GodSaveTheScreen.Core/Imaging/CursorMatting.cs` (neu), `src/GodSaveTheScreen.Capture/CursorCapture.cs` (neu), `ScreenCaptureService.cs`, `ScreenSnapshot.cs`, `Services.cs`, `NativeMethods.txt`, `src/GodSaveTheScreen.App/Capture/CursorPlacement.cs` (neu), `CaptureCoordinator.cs`, `Resources/Strings*.resx`, `Strings.Designer.cs`, Tests (`CursorMattingTests.cs` in Core, `CursorObjectTests.cs` neu, `ScrollCaptureTests.cs`), Hilfe (`docs/help/{de,en}/index.html`), `README.md`, `README.de.md`, `CHANGELOG.md`, `Directory.Build.props`, `docs/agent/architecture.md`
- **Was wurde gemacht**: Der Zeiger wird nicht mehr ins Bild gezeichnet (`DrawCursor` entfernt, `CaptureRegion` ohne `includeCursor`), sondern mit Transparenz erfasst (zweimal `DrawIconEx` auf Schwarz und Weiß, `CursorMatting`) und als `ImageAnnotation` „Mauszeiger“ eingefügt (`ScreenSnapshot.Cursor`, `CursorPlacement`, `CaptureCoordinator.AddCursor`). Spitze außerhalb des Bereichs bzw. der Freiform = entfällt, Überstand wird beschnitten, damit die Bildgröße dem Bereich entspricht
- **Warum**: Nutzerwunsch; der Zeiger soll sich nachträglich verschieben, skalieren, drehen oder löschen lassen
- **Seiteneffekte / Hinweise**: Vorversuch mit Pfeil, Textcursor, Hand, Fadenkreuz, Warten (Einzelbild 0) und Verschieben auf hellem und dunklem Grund: Matting stimmt, invertierende Zeiger (Textcursor, Fadenkreuz) erscheinen schwarz mit weißem Rand und sind lesbar. Das ist die einzige sichtbare Änderung zum bisherigen Bild. `PrintWindow`-Fensteraufnahmen haben jetzt ebenfalls den Zeiger (vorher fehlte er). Größe = tatsächliche Pixelgröße des Zeigers (bei sehr stark vergrößerten Zeigern weicher). Hilfe-Screenshot `settings-capture.png` (geänderte Beschriftung) nicht neu erzeugt. Tests: Core 539, App 863 grün; manuelle Prüfung (alle Zeigerarten im echten Ablauf, 125/150 %, gemischte Monitore, große/farbige Windows-Zeiger, Timer) steht noch aus

### Feste Aufnahmemaße (M21) – 6.11.2026
- **Kategorie**: Funktionserweiterung
- **Verbesserungsliste-ID**: – (Nutzerwunsch, Feature-Vorschlag Nr. 7)
- **Version**: 1.17.0.0
- **Geänderte Dateien**: `src/GodSaveTheScreen.Core/Geometry/Geometry.cs`, `GeometryJson.cs` (`SizeI`), `Capture/CaptureMode.cs`, `Settings/AppSettings.cs`, `Settings/FixedSizeList.cs` (neu), `src/GodSaveTheScreen.App/Capture/SelectionState.cs`, `SelectionOverlayViewModel.cs`, `SelectionOverlayWindow.xaml(.cs)`, `SelectionService.cs`, `SelectionSizeBar.xaml(.cs)` (neu), `CaptureCoordinator.cs`, `CaptureModeNames.cs`, `Services/CaptureServices.cs`, `HotkeyService.cs`, `TrayService.cs`, `Hosting/CommandLine.cs`, `Editor/ShortcutCatalog.cs`, `ViewModels/StartViewModel.cs`, `SettingsViewModel.cs`, `Views/EditorWindow.xaml`, `Views/Settings/CapturePage.xaml`, `Resources/Strings*.resx`, `Strings.Designer.cs`, Tests (`FixedSizeTests.cs` neu, `M2Tests.cs`, `M11Tests.cs`, `OcrTests.cs`, `ScrollCaptureTests.cs`), Hilfe (`docs/help/{de,en}/index.html`), `README.md`, `README.de.md`, `CHANGELOG.md`, `Directory.Build.props`, `docs/agent/architecture.md`
- **Was wurde gemacht**: Neue Aufnahmeart `FixedSize` (`Strg+Umschalt+8`, Tray, Startfenster, Editor-Menü, `--capture fixed`): Rechteck mit fester Pixelgröße hängt am Zeiger (Mitte), Klick/`Eingabe` nimmt auf. Leiste im Overlay (`SelectionSizeBar`) mit „Frei“, Favoriten (`AppSettings.FixedSizes`, vorbelegt), Eingabe, „Merken“/Entfernen; auch in der normalen Rechteckaufnahme, die frei beginnt. `SelectionState.PlaceFixed`/`MoveFixed`, `SelectionOptions` als Parameter von `ISelectionService.SelectAsync`, `SelectionResult.FixedSize`, `LastFixedSize` wird gemerkt. Favoriten auch in Einstellungen → Aufnahme
- **Warum**: Nutzerwunsch; exakte Maße für Dokumentation, Präsentationen und Bildserien
- **Seiteneffekte / Hinweise**: Maße sind physische Pixel (Skalierung egal). Rahmen wird geklemmt, nie verkleinert; Eingabe auf den virtuellen Desktop begrenzt, passende Favoriten sonst gesperrt; rote Anzeige in toten Zonen versetzter Monitore. Lupe und Fadenkreuz sind in diesem Modus aus. `CaptureMode.FixedSize` steht am Enum-Ende. Hilfe-Bildschirmfoto der Leiste noch nicht erzeugt. Tests: Core 539, App siehe Lauf; manuelle Prüfung (150 %, gemischte Skalierung, versetzte Monitore, Tippen im Feld, Timer) steht noch aus

### Ausschneiden mit Kanteneffekt (M22) – 6.11.2026
- **Kategorie**: Funktionserweiterung
- **Verbesserungsliste-ID**: – (Nutzerwunsch, Feature-Vorschlag Nr. 25)
- **Version**: 1.18.0.0
- **Geänderte Dateien**: `src/GodSaveTheScreen.Core/Imaging/CutOperation.cs`, `CutEdgeProfile.cs`, `CutComposer.cs` (alle neu), `ImageDocument.cs`, `AreaSelection.cs`, `FrameGeometry.cs` (`TornProfile`), `Undo/CutActions.cs` (neu), `Project/ProjectSerializer.cs`, `Settings/AppSettings.cs`, `src/GodSaveTheScreen.Rendering/ProjectService.cs`, `src/GodSaveTheScreen.App/Editor/CutToolState.cs`, `Editor/Tools/CutTool.cs`, `ViewModels/CutPropertiesViewModel.cs` (alle neu), `Editor/EditorContext.cs`, `Editor/ToolDefaultsReset.cs`, `Editor/Tools/ToolRegistry.cs`, `Controls/EditorCanvas.xaml.cs`, `AnnotationLayer.cs`, `InteractionLayer.cs`, `PropertyPanel.xaml`, `ViewModels/EditorViewModel.cs`, `Services/AutoBackupService.cs`, `Resources/Strings*.resx`, `Strings.Designer.cs`, Tests (`CutTests.cs` in Core, `CutToolTests.cs` in App, `WindowSmokeTests.cs`), Hilfe (`docs/help/{de,en}/index.html`), `README.md`, `README.de.md`, `CHANGELOG.md`, `Directory.Build.props`, `docs/agent/architecture.md`
- **Was wurde gemacht**: Werkzeug „Streifen ausschneiden“ (`Q`): waagerechter/senkrechter Streifen wird entfernt, die Enden rücken zusammen; Kante gerade, Riss, Sägezahn oder Welle mit Zackenmaß und transparenter Lücke. Streifen aufziehen, Kanten per Griff anpassen, `Eingabe`/Schaltfläche schneidet, `Esc` verwirft; Vorschau im Editor, Panel mit Richtung, Kante, Lücke, Schnittstapel. `ImageDocument.BaseImage`/`Mask` ersetzt `ReplaceBase` (nur `CutAction`/`UncutAction`), `OriginalImage` + `Cuts` bleiben im Dokument. Objekte werden starr verschoben (Mitte hinter dem Streifen: mit, im Streifen: an die Kante), Zuschnitt und Maske mitgeschnitten. „Letzten Schnitt zurücknehmen“ und „Alle Schnitte entfernen“ bauen das Bild aus dem Original neu auf
- **Warum**: Nutzerwunsch; lange Screenshots (besonders Scroll-Aufnahmen) auf das Wesentliche kürzen, jederzeit umkehrbar
- **Seiteneffekte / Hinweise**: Das Projekt enthält neben `base.png` (geschnitten) ein `original.png` und das Feld `cuts`; die `.gsts`-Datei wird größer und enthält den entfernten Inhalt (Export, Zwischenablage nicht). Einzelne Schnitte aus der Mitte des Stapels lassen sich nicht entfernen. Maske: Bei der Rücknahme ist der Streifen wieder voll sichtbar (dort zuvor Entferntes taucht wieder auf). Ältere Programmversionen zeigen das geschnittene Bild samt Objekten korrekt, ohne Rücknahme. Die Risskante des Rahmens ist pixelgleich geblieben (Referenztest). Undo hält je Schnitt das Bild vor und nach dem Schnitt (Verweise; bei 2000 × 16.384 px je ca. 131 MB, das Original wird geteilt); Rechenzeit Debug-Build 0,39 s für dieses Bild. Keine Bildschirmfotos für Hilfe erzeugt (`icon-cut`, `panel-cut` offen). Tests: Core 594, App 930 grün; manuelle Prüfung (16.384-px-Scroll-Aufnahme, hoher Zoom, Optik der Kanten, Projekt in älterer Version öffnen) steht noch aus

### Update-Hinweis (M23) – 6.11.2026
- **Kategorie**: Funktionserweiterung
- **Verbesserungsliste-ID**: – (Nutzerwunsch, Feature-Vorschlag Nr. 29)
- **Version**: 1.19.0.0
- **Geänderte Dateien**: `src/GodSaveTheScreen.Core/Updates/AppVersionNumber.cs`, `UpdatePolicy.cs` (beide neu), `Settings/AppSettings.cs`, `src/GodSaveTheScreen.App/Services/GitHubReleaseClient.cs`, `UpdateCheckService.cs`, `UpdateCheckLock.cs`, `TrayNoticeRouter.cs` (alle neu), `TrayService.cs`, `CaptureServices.cs` (`ShowUpdateAvailable`), `Capture/CaptureCoordinator.cs` (`ICaptureLauncher.IsCapturing`), `Hosting/AppServiceCollectionExtensions.cs`, `ViewModels/StartViewModel.cs`, `SettingsViewModel.cs`, `Views/StartWindow.xaml`, `Views/Settings/AboutPage.xaml`, `Resources/Strings*.resx`, `Strings.Designer.cs`, `installer/GodSaveTheScreen.Msi/Package.wxs`, `installer/GodSaveTheScreen.Setup/Bundle.wxs`, `build/release.ps1`, Tests (`UpdateTests.cs` in Core, `UpdateCheckTests.cs` in App), Hilfe (`docs/help/{de,en}/index.html`), `README.md`, `README.de.md`, `CHANGELOG.md`, `Directory.Build.props`, `docs/agent/architecture.md`, `docs/agent/installer.md`, `docs/Umsetzungsplan.md` (lokal)
- **Was wurde gemacht**: Optionaler Update-Hinweis: einmalige Frage (Nein/Schließen = keine Verbindung), höchstens tägliche Abfrage der GitHub-Releases (`releases/latest`, ohne Anmeldung, 10 s, 256 KB, ETag), Hinweis per Tray (einmal je Version), Startfenster-Balken und Info-Seite („Zur Downloadseite“, „Überspringen“, „Jetzt prüfen“, Schalter). Pure Entscheidungen in `UpdatePolicy`, Versionsvergleich `AppVersionNumber`. Sperre über Registry (`DisableUpdateCheck` = 1 unter `Software\Policies\GodSaveTheScreen` oder `Software\GodSaveTheScreen\Installer`, je HKLM/HKCU) und Installer (`DISABLEUPDATECHECK=1` / `DisableUpdateCheck=1`, bleibt bei Updates erhalten). Link nur unter `{Repo}/releases/`. `release.ps1` prüft das Tag `v<Version>`
- **Warum**: Nutzerwunsch; neue Versionen bemerken, ohne dass die App selbst lädt oder installiert, und im Firmenumfeld vollständig abschaltbar
- **Seiteneffekte / Hinweise**: Erster Netzwerkzugriff der App, nur mit Zustimmung. `INotificationService` hat `ShowUpdateAvailable`, `ICaptureLauncher` `IsCapturing`; `StartViewModel` und `SettingsViewModel` bekommen den Dienst als optionalen letzten Konstruktorparameter. Ein fehlgeschlagener Abruf zählt nicht als Prüfung (nächster Versuch beim stündlichen Durchlauf). Bestehende Installationen werden beim ersten Start nach dem Update einmal gefragt. Hilfe-Bildschirmfoto der Info-Seite (`settings-about.png`) nicht neu erzeugt. Tests: Core 594+, App insgesamt 1680 grün, ohne echtes Netz (`StubHandler`, `FakeClient`). MSI und Setup-EXE bauen fehlerfrei; **offen**: Installationstest (still mit/ohne Sperre, Update, Deinstallation, pro Computer/UAC) – auf dem Entwicklungsrechner liegt eine echte Installation, daher nicht ausgeführt –, echter Abruf gegen GitHub ohne Anmeldung, Firmenproxy, Gruppenrichtlinie, Tray-Meldung nur einmal je Version

### Stempel-Vorlagen – 10.12.2026
- **Kategorie**: Funktionserweiterung
- **Verbesserungsliste-ID**: – (Nutzerwunsch)
- **Version**: 1.19.1.0
- **Geänderte Dateien**: `src/GodSaveTheScreen.Core/Settings/ToolPresets.cs`, `src/GodSaveTheScreen.App/Editor/PresetStyles.cs`, `Editor/StampToolState.cs`, `Editor/StampPresetThumbnails.cs` (neu), `ViewModels/PresetListViewModel.cs`, `ViewModels/StampPropertiesViewModel.cs`, `Controls/PropertyPanel.xaml`, `Resources/Strings*.resx`, `Strings.Designer.cs`, Tests (`StampPresetTests.cs` neu, `StampToolTests.cs`, `HelpScreenshotGenerator.cs`), Hilfe (`docs/help/{de,en}/index.html`, `panel-stamp.png`), `CHANGELOG.md`, `Directory.Build.props`, `docs/agent/architecture.md`
- **Was wurde gemacht**: Vorlagen für das Stempel-Werkzeug (`PresetKind.Stamp`, `ToolPreset.Stamp` = `StampStyle`) mit allen Attributen inkl. Text: Schrift, Schnitt, Auszeichnungen, Größe, Farbe, Rahmenform/-stärke, Stempel-Look, Neigung, Tinten-Look, Deckkraft. Ohne Auswahl wird die Vorlage Vorgabe neuer Stempel, mit Auswahl ersetzt sie alle Werte samt Text (ein Undo-Schritt) und wird zugleich Vorgabe. Anzeige als Raster mit Vorschaubildern (`StampPresetThumbnails`). Sechs eingebaute Vorlagen (`StampPresets.BuiltIn`: GENEHMIGT, ERLEDIGT, VERTRAULICH, ENTWURF, ABGELEHNT, WICHTIG mit eigener Farbe/Rahmenform, nicht umbenenn- oder löschbar) ersetzen die Schnellauswahl der Texte
- **Warum**: Nutzerwunsch. Entscheidungen nach Rückfrage: Vorlage ersetzt auch den Text ausgewählter Stempel; Abnutzungsmuster (`Seed`) wird nicht gespeichert (jeder Stempel bekommt ein eigenes); eingebaute Vorlagen statt Schnellauswahl; Raster mit Vorschau
- **Seiteneffekte / Hinweise**: Eingebaute Vorlagen sind lokalisiert (Name = Text in der Programmsprache); eigene Vorlagen dürfen deren Namen nicht verwenden (`PresetStyles.IsBuiltInName`, gilt jetzt allgemein für Rahmen und Stempel). Die Vorschau zeigt jeden Stempel mit einheitlicher Schriftgröße und festem Muster, ohne Tinten-Look. Einstellungsformat abwärtskompatibel (neues optionales Feld). Hilfe-Bildschirmfoto `panel-stamp.png` neu erzeugt; die übrigen bei diesem Lauf veränderten Bilder (u. a. `settings-*`, `icon-cut` neu) wurden nicht übernommen. Tests: gesamt 1688 grün; manuelle Prüfung im laufenden Editor steht noch aus

### Esc im Wiederherstellungsdialog löscht keine Sicherungen mehr – 24.12.2026
- **Kategorie**: Bugfix
- **Verbesserungsliste-ID**: #17
- **Version**: 1.19.1.1
- **Geänderte Dateien**: `src/GodSaveTheScreen.Core/Services/Interfaces.cs`, `src/GodSaveTheScreen.App/Services/AppServices.cs`, `AutoBackupService.cs`, `Resources/Strings*.resx`, `Strings.Designer.cs`, `tests/GodSaveTheScreen.App.Tests/M10Tests.cs`, `docs/help/{de,en}/index.html`, `CHANGELOG.md`, `Directory.Build.props`
- **Was wurde gemacht**: `IDialogService.AskRecovery` liefert `RecoveryAnswer` (Wiederherstellen, Verwerfen, Später). „Später“ ist die Abbruch-Antwort; `RecoverAsync` lässt die Dateien dann unberührt
- **Warum**: Wer den Dialog wegklickte, verlor die einzige Kopie ungespeicherter Arbeit
- **Seiteneffekte / Hinweise**: Zurückgestellte Sicherungen werden beim nächsten Start erneut angeboten

### Windows-Abmeldung verwirft keine ungespeicherte Arbeit mehr – 24.12.2026
- **Kategorie**: Bugfix
- **Verbesserungsliste-ID**: #18
- **Version**: 1.19.1.2
- **Geänderte Dateien**: `src/GodSaveTheScreen.App/App.xaml.cs`, `Services/AutoBackupService.cs`, `Resources/Strings*.resx`, `tests/GodSaveTheScreen.App.Tests/AutoBackupLifecycleTests.cs`, `docs/help/{de,en}/index.html`, `CHANGELOG.md`, `Directory.Build.props`
- **Was wurde gemacht**: `App.OnSessionEnding` ruft `IAutoBackupService.SecureForSessionEnd`: Sicherungen werden synchron (zeitlich begrenzt) geschrieben und beim anschließenden Schließen nicht gelöscht. Text der Wiederherstellungsfrage angepasst
- **Warum**: Nach einem Neustart durch Windows Update war offene Arbeit verloren
- **Seiteneffekte / Hinweise**: Reicht die Zeit (4 s) bei sehr großen, noch nie gesicherten Bildern nicht, fehlt deren Sicherung (Protokolleintrag). Mit einer echten Windows-Abmeldung nicht geprüft

### „Verwerfen“ im Aufnahmemenü sperrt die Anwendung nicht mehr – 24.12.2026
- **Kategorie**: Bugfix
- **Verbesserungsliste-ID**: #19
- **Version**: 1.19.1.3
- **Geänderte Dateien**: `src/GodSaveTheScreen.App/Capture/CaptureToastHost.cs`, `tests/GodSaveTheScreen.App.Tests/AfterCaptureTests.cs`, `CHANGELOG.md`, `Directory.Build.props`
- **Was wurde gemacht**: `OnMenuDiscard` setzt `_busyMenu` während der Rückfrage
- **Warum**: Verwerfen war nicht ausführbar und sperrte offene Editoren
- **Seiteneffekte / Hinweise**: Mit dem echten Fenster nicht erneut nachgestellt

### Speichern ersetzt mehrseitige TIFFs und animierte GIFs nicht mehr ungefragt – 24.12.2026
- **Kategorie**: Bugfix
- **Verbesserungsliste-ID**: #20
- **Version**: 1.19.1.4
- **Geänderte Dateien**: `src/GodSaveTheScreen.Core/Imaging/ImageDocument.cs`, `src/GodSaveTheScreen.App/Services/EditorService.cs`, `ViewModels/EditorViewModel.cs`, `Resources/Strings*.resx`, `tests/GodSaveTheScreen.App.Tests/M4Tests.cs`, `docs/help/{de,en}/index.html`, `CHANGELOG.md`, `Directory.Build.props`
- **Was wurde gemacht**: `ImageDocument.MultiFrameSourcePath` merkt das Original mit mehreren Bildern; `TrySaveAsync` fragt dann nach dem Ziel und schlägt den bisherigen Dateinamen vor
- **Warum**: Seiten und Animationen gingen durch einen gewohnten Tastendruck verloren
- **Seiteneffekte / Hinweise**: Wer im Dialog dieselbe Datei wählt und das Überschreiben bestätigt, ersetzt sie weiterhin

### Aufnahme-Hotkey bricht offene Dialoge nicht mehr ab – 24.12.2026
- **Kategorie**: Bugfix
- **Verbesserungsliste-ID**: #21
- **Version**: 1.19.1.5
- **Geänderte Dateien**: `src/GodSaveTheScreen.App/Services/ModalDialogProbe.cs` (neu), `Capture/CaptureCoordinator.cs`, `Hosting/AppServiceCollectionExtensions.cs`, `NativeMethods.txt`, `tests/GodSaveTheScreen.App.Tests/ModalDialogTests.cs` (neu), `docs/help/{de,en}/index.html`, `CHANGELOG.md`, `Directory.Build.props`
- **Was wurde gemacht**: `IModalDialogProbe` erkennt WPF-Dialoge (`ComponentDispatcher.IsThreadModal`) und Windows-Dialoge (Fensterklasse `#32770`); `CaptureCoordinator` startet dann keine Aufnahme
- **Warum**: Ein Hotkey zur falschen Zeit beantwortete Fragen im Namen des Benutzers
- **Seiteneffekte / Hinweise**: Gilt für alle Startwege (Hotkey, Tray, `--capture`). Die Windows-Dialoge (Speichern unter, Ordnerwahl) sind nicht automatisiert geprüft

### Aufnahmen bleiben nach einem Fehler beim Aus- oder Einblenden nicht gesperrt – 24.12.2026
- **Kategorie**: Bugfix
- **Verbesserungsliste-ID**: #22
- **Version**: 1.19.1.6
- **Geänderte Dateien**: `src/GodSaveTheScreen.App/Capture/CaptureCoordinator.cs`, `Services/WindowVisibilityService.cs`, `tests/GodSaveTheScreen.App.Tests/CaptureRobustnessTests.cs` (neu), `CHANGELOG.md`, `Directory.Build.props`
- **Was wurde gemacht**: `DemoteMenu` und `HideAll` liegen im `try`; `IsCapturing` wird in einem eigenen `finally` zurückgesetzt. Das Einblenden fängt Fehler je Fenster ab
- **Warum**: Ein einzelner Fehler legte die Hauptfunktion lahm
- **Seiteneffekte / Hinweise**: Fehler aus `DemoteMenu`/`HideAll` erscheinen jetzt als normale Aufnahme-Fehlermeldung

### Laufende Texteingabe wird beim Speichern und Schließen übernommen – 24.12.2026
- **Kategorie**: Bugfix
- **Verbesserungsliste-ID**: #23
- **Version**: 1.19.1.7
- **Geänderte Dateien**: `src/GodSaveTheScreen.App/Editor/EditorContext.cs`, `ViewModels/EditorViewModel.cs`, `Controls/EditorCanvas.xaml.cs`, `Views/EditorWindow.xaml.cs`, `Services/EditorService.cs`, `AutoBackupService.cs`, `tests/GodSaveTheScreen.App.Tests/WindowSmokeTests.cs`, `CHANGELOG.md`, `Directory.Build.props`
- **Was wurde gemacht**: `EditorContext.CommitPendingText` als zentrale Stelle; die Zeichenfläche liefert den Inhalt des Eingabefelds
- **Warum**: Was auf dem Bildschirm steht, muss auch in der Datei stehen
- **Seiteneffekte / Hinweise**: `Esc` verhält sich wie bisher – es **übernimmt** den Text (die Verbesserungsliste ging irrtümlich von Verwerfen aus)

### Ausschneiden löscht nur, wenn das Kopieren gelungen ist – 24.12.2026
- **Kategorie**: Bugfix
- **Verbesserungsliste-ID**: #24
- **Version**: 1.19.1.8
- **Geänderte Dateien**: `src/GodSaveTheScreen.App/ViewModels/EditorViewModel.cs`, `tests/GodSaveTheScreen.App.Tests/M4Tests.cs`, `CHANGELOG.md`, `Directory.Build.props`
- **Was wurde gemacht**: `RunClipboard` und `CopyObjects` melden den Erfolg; `Cut` löscht nur dann
- **Warum**: Objekte gingen verloren (nur noch per Rückgängig)
- **Seiteneffekte / Hinweise**: –

### Defekte Bilddatei in der Zwischenablage wird verständlich gemeldet – 24.12.2026
- **Kategorie**: Bugfix
- **Verbesserungsliste-ID**: #25
- **Version**: 1.19.1.9
- **Geänderte Dateien**: `src/GodSaveTheScreen.App/Services/ImageReadErrors.cs` (neu), `EditorService.cs`, `ViewModels/EditorViewModel.cs`, `tests/GodSaveTheScreen.App.Tests/ClipboardReadTests.cs` (neu), `CHANGELOG.md`, `Directory.Build.props`
- **Was wurde gemacht**: Ein gemeinsamer Ausnahmefilter `ImageReadErrors.IsExpected` für Öffnen, „Neu aus Zwischenablage“, Einfügen und „Als Bild einfügen“
- **Warum**: Lesefehler liefen bis zum globalen Fehlerhandler
- **Seiteneffekte / Hinweise**: Auch ein Lesefehler beim Holen kopierter Objekte (`Strg+V`) wird jetzt gemeldet

### Einzelinstanz läuft auch bei zwei Sitzungen desselben Benutzers ruhig – 24.12.2026
- **Kategorie**: Bugfix
- **Verbesserungsliste-ID**: #28
- **Version**: 1.19.1.10
- **Geänderte Dateien**: `src/GodSaveTheScreen.App/Hosting/SingleInstanceService.cs`, `tests/GodSaveTheScreen.App.Tests/SingleInstanceTests.cs` (neu), `CHANGELOG.md`, `Directory.Build.props`
- **Was wurde gemacht**: Sitzungs-ID im Pipe-Namen, wachsende Wartezeit, `UnauthorizedAccessException` an Mutex, Client und Server behandelt
- **Warum**: Die Schleife lief ohne Pause und füllte das Protokoll
- **Seiteneffekte / Hinweise**: Eine laufende ältere Version nutzt den alten Pipe-Namen: bis zu ihrem Beenden erreichen neue Argumente sie nicht. Terminalserver und Instanz mit Adminrechten nicht praktisch geprüft

### Update-Frage stapelt sich nicht mehr – 24.12.2026
- **Kategorie**: Bugfix
- **Verbesserungsliste-ID**: #29
- **Version**: 1.19.1.11
- **Geänderte Dateien**: `src/GodSaveTheScreen.App/Services/UpdateCheckService.cs`, `tests/GodSaveTheScreen.App.Tests/UpdateCheckTests.cs`, `CHANGELOG.md`, `Directory.Build.props`
- **Was wurde gemacht**: `_asking` sperrt weitere Durchläufe und Fragen, solange der Dialog offen ist
- **Warum**: Nach langer Pause sollte höchstens eine Frage warten
- **Seiteneffekte / Hinweise**: –

### Rückmeldung beim Einfügen ohne Bild in der Zwischenablage – 24.12.2026
- **Kategorie**: Usability
- **Verbesserungsliste-ID**: #26
- **Version**: 1.19.2.0
- **Geänderte Dateien**: `src/GodSaveTheScreen.App/Services/EditorService.cs`, `ViewModels/EditorViewModel.cs`, `ViewModels/StartViewModel.cs`, `tests/GodSaveTheScreen.App.Tests/M4Tests.cs`, `ClipboardReadTests.cs`, `docs/help/{de,en}/index.html`, `CHANGELOG.md`, `Directory.Build.props`
- **Was wurde gemacht**: `IEditorService.OpenFromClipboard` liefert `ClipboardOpenResult` (Geöffnet, Kein Bild, Fehlgeschlagen); der Editor zeigt bei „Kein Bild“ `Clipboard_NoImage` im Hinweisbalken
- **Warum**: Die Taste wirkte defekt
- **Seiteneffekte / Hinweise**: –

### Große Bilder im Hintergrund kodieren und laden – 24.12.2026
- **Kategorie**: Performance
- **Verbesserungsliste-ID**: #27
- **Version**: 1.19.3.0
- **Geänderte Dateien**: `src/GodSaveTheScreen.Rendering/ImageCodecService.cs`, `ProjectService.cs`, `src/GodSaveTheScreen.App/Capture/PostCaptureActions.cs`, `CaptureDestinations.cs`, `tests/GodSaveTheScreen.App.Tests/AfterCaptureTests.cs`, `CHANGELOG.md`, `Directory.Build.props`
- **Was wurde gemacht**: `ImageCodecService.LoadAsync`/`SaveAsync`, `CaptureFileWriter.WriteAsync`, „Speichern unter …“ und das Dekodieren im Projekt laufen per `Task.Run`. Gerade geschriebene Dateinamen sind reserviert, ein laufendes Speichern wird nicht doppelt gestartet
- **Warum**: Beim Speichern langer Scroll-Aufnahmen stand die Oberfläche rund eine Sekunde
- **Seiteneffekte / Hinweise**: Das Rendern der Objekte bleibt auf dem Oberflächenthread. Zwischenablage und „Bild ziehen“ kodieren weiterhin dort. Die Dauer wurde nach der Änderung nicht erneut im laufenden Programm gemessen

### Hilfe-Bildschirmfotos für Release 1.19.3.0 aktualisiert – 27.12.2026
- **Kategorie**: Dokumentation
- **Verbesserungsliste-ID**: – (Nutzerwunsch)
- **Version**: 1.19.3.0 (unverändert, keine Funktionsänderung)
- **Geänderte Dateien**: `docs/help/{de,en}/images/*.png` (u. a. `icon-cut.png` neu), `docs/help/{de,en}/index.html`, `tests/GodSaveTheScreen.App.Tests/HelpScreenshotGenerator.cs`, `CHANGELOG.md`
- **Was wurde gemacht**: Bildschirmfotos neu erzeugt; der Generator übergibt jetzt einen Update-Dienst, damit die Info-Seite den Abschnitt „Updates“ zeigt; Werkzeugsymbol „Streifen ausschneiden“ in der Hilfe ergänzt
- **Warum**: Die Bilder zeigten den Stand vor dem Release nicht mehr
- **Seiteneffekte / Hinweise**: Ein Bild des Panels „Streifen ausschneiden“ (`panel-cut`) gibt es weiterhin nicht

### Instabilen Fenstertest repariert – 27.12.2026
- **Kategorie**: Technik
- **Verbesserungsliste-ID**: – (beim Release-Build aufgefallen)
- **Version**: 1.19.3.0 (unverändert, nur Testcode)
- **Geänderte Dateien**: `tests/GodSaveTheScreen.App.Tests/CaptureRobustnessTests.cs`, `ModalDialogTests.cs`
- **Was wurde gemacht**: Die nackten Testfenster bekommen einen eigenen leeren `Style`
- **Warum**: Hatte ein anderer Test die `Application` mit den WPF-UI-Stilen angelegt, griff deren impliziter Fensterstil und `Show()` warf „AllowsTransparency kann nach der Anzeige … nicht geändert werden“ (abhängig von der Testreihenfolge)
- **Seiteneffekte / Hinweise**: Neue Tests mit nacktem `Window` brauchen denselben Stil
