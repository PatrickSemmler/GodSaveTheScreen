# GodSaveTheScreen

[English](README.md) · **Deutsch**

Screenshot- und Annotationstool für Windows (.NET 10, WPF). Es läuft im Infobereich der Taskleiste, nimmt Bildschirmbereiche per Hotkey auf und öffnet das Ergebnis in einem Editor. Formen, Text, Pfeile, Sprechblasen, Stempel, Unschärfe und mehr liegen als Objekte über dem Bild und bleiben jederzeit bearbeitbar – auch nach dem erneuten Öffnen eines gespeicherten Projekts.

![Editor mit nummerierten Markern, Sprechblase, Stempel, Pfeil und unkenntlich gemachter E-Mail-Adresse](docs/help/de/images/editor-overview.png)

## Download

Die aktuelle Version gibt es unter [Releases](../../releases), jeweils für `win-x64` und `win-arm64`:

| Datei | Zweck |
|---|---|
| `GodSaveTheScreen-<Version>-<Plattform>-Setup.exe` | Setup mit Wahl „Nur für mich“ (ohne Adminrechte) oder „Für alle Benutzer“, Zielordner und Startmenü-Verknüpfung |
| `GodSaveTheScreen-<Version>-<Plattform>.msi` | Für Softwareverteilung (GPO, Intune, SCCM); Deutsch/Englisch automatisch |
| `GodSaveTheScreen-<Version>-<Plattform>.zip` | Portabel, ohne Installation |

Voraussetzung: Windows 10 (Version 2004) oder neuer. Die .NET-Laufzeit ist enthalten. Die Texterkennung nutzt die in Windows installierten Sprachpakete.

## Funktionen

### Aufnahme

![Startfenster](docs/help/de/images/start-window.png)

- Rechteck, Fenster (mit Fenstererkennung), Freiform (Lasso), Vollbild (aktueller Monitor oder alle Monitore)
- Frei einstellbarer Timer, mehrere Monitore mit unterschiedlicher Skalierung
- Globale Hotkeys, Tray-Symbol, Startfenster, Windows-Sprungliste
- Nach der Aufnahme optional: in die Zwischenablage kopieren, automatisch speichern, Editor öffnen
- **Scroll-Aufnahme:** Lange Inhalte – Webseiten, Dokumente, Listen – werden zu einem Bild (bis 16.384 px Höhe). Das Programm wird automatisch gescrollt (UI-Automation, Mausrad, Fensternachrichten oder Tastatur, was wirkt) oder Sie scrollen selbst, und die Bilder werden laufend zusammengesetzt. Feststehende Kopf- und Fußzeilen erscheinen einmal, Seitenleisten und Bildlaufleisten stören nicht. `Strg+Umschalt+6`, Tray, Startfenster oder `--capture scroll`.
- **Ohne Editor:** Unter *Einstellungen → Nach der Aufnahme* wählen Sie, was nach einer Aufnahme geschieht: Editor öffnen (Standard), ein kleiner Hinweis mit Vorschau und Schaltflächen für Bearbeiten, Kopieren, Speichern und Speichern unter oder ein Menü am Mauszeiger, das nach dem Ziel fragt (Tasten `E`, `K`, `S`, `U`, `Esc`). Ein Bild, das noch nicht kopiert oder gespeichert ist, verschwindet nie von allein.
- **Letzten Bereich erneut aufnehmen:** `Strg+Umschalt+7` (auch Tray, Startfenster oder `--capture last`) nimmt denselben Bildschirmbereich noch einmal auf, ohne neue Auswahl – für Vorher/Nachher-Bilder und Serien, die genau deckungsgleich sein müssen. Fenster wiederholen ihre Fläche an fester Position, Freiform die Form; der Bereich bleibt über einen Neustart erhalten. Liegt er nicht mehr vollständig auf dem Bildschirm, öffnet sich die normale Auswahl mit Hinweis.
- **Feste Aufnahmemaße:** `Strg+Umschalt+8` (auch Tray, Startfenster oder `--capture fixed`) nimmt einen Bereich mit genau eingestellten Pixelmaßen auf, z. B. 1280 × 720 – unabhängig von der Skalierung. Der Rahmen hängt am Zeiger, ein Klick nimmt auf; eine Leiste bietet Favoriten und freie Eingabe, die Pfeiltasten verschieben pixelweise. Dieselbe Leiste gibt es auch bei der normalen Rechteckaufnahme.
- **Streifen ausschneiden:** Das Werkzeug *Streifen ausschneiden* (`Q`) entfernt einen waagerechten oder senkrechten Streifen aus der Bildmitte, die Enden rücken zusammen – mit gerader, ausgerissener, Sägezahn- oder Wellenkante und wahlweise transparenter Lücke. Ideal für lange Scroll-Aufnahmen. Objekte werden nie gelöscht oder verformt, Schnitte lassen sich jederzeit zurücknehmen (auch nach Speichern und erneutem Öffnen: das Original bleibt in der Projektdatei, nicht aber in Exporten).
- **Mauszeiger als Objekt:** Ist *Mauszeiger aufnehmen* eingeschaltet, steht der Zeiger als eigene Ebene im Bild statt fest eingezeichnet – er lässt sich danach verschieben, vergrößern, drehen oder löschen.
- **Text aufnehmen (OCR):** Bereich aufziehen, und der Text darin wird lokal mit der Windows-Texterkennung erkannt und in einem Ergebnisfenster zum Prüfen, Korrigieren und Kopieren angezeigt (auch als Tabelle mit Tabulatoren); im Editor mit `Strg+Umschalt+T` für das ganze Bild oder den ausgewählten Bereich. Braucht ein installiertes Windows-Sprachpaket (Einstellungen → Zeit und Sprache → Sprache und Region); nichts verlässt den Rechner.

### Editor

- **Formen:** Rechteck, Ellipse, Linie, Pfeil, Dreieck, Polygon – mit Kontur, Strichelung, Pfeilspitzen, Schatten und Drehung
- **Text und Sprechblasen:** Text mit (auch weicher) Kontur, Hintergrund und Schatten; Sprech-, Oval- und Gedankenblasen mit frei ziehbarer, auf Wunsch gebogener Spitze, drehbar
- **Stempel:** „GENEHMIGT“, „ENTWURF“ oder eigene Texte, mit realistisch abgenutztem Stempel-Look, Neigung und Tinten-Effekt
- **Nummerierte Marker**, Stift, Textmarker, Radierer, virtuelles Lineal
- **Unschärfe** (Weichzeichnen, Verpixeln, Schwärzen) und **Lupe**
- **Farbige Emojis** (alle Windows-Emojis außer Länderflaggen) mit Suche auf Deutsch und Englisch, Kategorien, Favoriten und Hauttönen
- **Bilder als Objekte:** alle WIC-Formate und SVG per Werkzeug, Drag & Drop oder `Strg+Umschalt+V` einfügen, drehbar, spiegelbar, mit Kontur und Schatten
- **Rahmen und Kanteneffekte:** Rand (je Seite), Schatten, abgerundete Ecken, abgerissene Kante, Vignette und Graustufen für das ganze Bild - nicht-destruktiv, mit Vorlagen wie Polaroid
- **Bild verschönern:** Screenshot auf einfarbigem, verlaufendem oder eigenem Bildhintergrund mit Innenabstand, runden Ecken, Schatten und auf Wunsch festem Seitenverhältnis (16:9, 4:3, 1:1, 9:16) - Vorlagen mit einem Klick für Folien und soziale Medien
- **Bildbereiche entfernen:** Bereiche per Rechteck, Ellipse, Lasso oder Zauberstab bzw. mit dem Hintergrundradierer transparent machen – nicht-destruktiv und jederzeit wiederherstellbar
- **Die Zeichenfläche wächst mit**, wenn Objekte über den Bildrand hinausragen; der zusätzliche Bereich wird transparent exportiert
- Alle Objekte bleiben bearbeitbar: Auswahl, Griffe, Ebenenliste, Z-Reihenfolge, Sperren, Undo/Redo
- Vorlagen für jedes Zeichenwerkzeug; jedes Werkzeug merkt sich seine letzten Einstellungen, „Standard wiederherstellen“ setzt sie zurück

<table>
  <tr>
    <td><img src="docs/help/de/images/panel-callout.png" alt="Eigenschaften der Sprechblase" width="260"></td>
    <td><img src="docs/help/de/images/panel-stamp.png" alt="Eigenschaften des Stempels" width="260"></td>
    <td><img src="docs/help/de/images/panel-emoji.png" alt="Emoji-Auswahl" width="260"></td>
  </tr>
  <tr>
    <td align="center">Sprechblase</td>
    <td align="center">Stempel</td>
    <td align="center">Emoji</td>
  </tr>
</table>

### Zuschneiden und Export

![Zuschneiden](docs/help/de/images/crop-mode.png)

- Zuschneiden wie im Snipping Tool: nicht-destruktiv und später wieder erweiterbar, mit Seitenverhältnissen, Pixel-Eingabe, Einrasten, „Auf Objekte zuschneiden“ und „Leeren Rand entfernen“
- Zoom und Verschieben, Bild per Drag & Drop ein- und ausgeben
- Speichern als PNG, JPEG, BMP, GIF, TIFF und JPEG XR; Laden aller von Windows (WIC) unterstützten Formate

### Projekte (`.gsts`)

- Originalbild, Zuschnitt, Maske und alle Objekte in einer ZIP-Datei – Bearbeitung nach dem Schließen fortsetzen
- Zuletzt verwendete Dateien in Startfenster, Tray, Editor und Sprungliste
- Automatische Sicherung ungespeicherter Arbeit und Wiederherstellung nach einem Absturz

### Bedienung

![Einstellungen](docs/help/de/images/settings-capture.png)

- Deutsch und Englisch, Hell/Dunkel/Hochkontrast
- Alle Funktionen per Tastatur erreichbar; `Strg+F1` zeigt alle Tastenkürzel
- Ausführliche Benutzeranleitung auf Deutsch und Englisch (HTML neben der EXE): `F1` öffnet sie, `Umschalt+F1` springt zum Abschnitt des aktuellen Werkzeugs bzw. der Einstellungsseite

## Tastenkürzel (Auszug)

| Taste | Funktion |
|---|---|
| `Strg+Umschalt+1` … `6` | Aufnahme: Rechteck / Fenster / Freiform / Vollbild / Text / Scroll-Aufnahme (Standard, änderbar) |
| `V` `R` `E` `L` `A` `G` `P` | Auswahl, Rechteck, Ellipse, Linie, Pfeil, Dreieck, Polygon |
| `T` `K` `S` `M` `J` `I` | Text, Sprechblase, Stempel, Marker, Emoji, Bild |
| `B` `H` `X` `U` `Z` `C` | Stift, Textmarker, Radierer, Unschärfe, Lupe, Zuschneiden |
| `W` / `D` | Bereich auswählen und entfernen / Hintergrundradierer |
| `Strg+Z` / `Strg+Y` | Rückgängig / Wiederholen |
| `Strg+C` / `Strg+Umschalt+C` | Auswahl bzw. Bild kopieren / Bild immer kopieren |
| `Strg+V` / `Strg+Umschalt+V` | Einfügen / Bild als Objekt einfügen |
| `Strg+S` / `Strg+Umschalt+S` | Speichern / Speichern unter (Projekt oder Bild) |
| `[` / `]` | Ausgewähltes Objekt drehen |
| Pfeiltasten (+`Umschalt`) | Auswahl um 1 px (10 px) verschieben, mit `Alt` Größe ändern |
| `F1` / `Umschalt+F1` | Hilfe / Hilfe zum aktuellen Werkzeug |
| `Strg+F1` | Alle Tastenkürzel |

## Installation im Detail

Stille Installation:

```powershell
msiexec /i GodSaveTheScreen-1.10.1.0-win-x64.msi /qn ALLUSERS=1   # für alle Benutzer (Admin)
msiexec /i GodSaveTheScreen-1.10.1.0-win-x64.msi /qn              # nur aktueller Benutzer
GodSaveTheScreen-1.10.1.0-win-x64-Setup.exe /quiet InstallScope=PerMachine
```

- MSI-Properties: `ALLUSERS=1` (für alle Benutzer), `MSIINSTALLPERUSER=1` (nur Benutzer, Standard), `INSTALLFOLDER`, `STARTMENUSHORTCUT=0`, `DISABLEUPDATECHECK=1` (siehe [Datenschutz und Netzwerk](#datenschutz-und-netzwerk))
- Setup-EXE: `InstallScope=PerMachine|PerUser`, `InstallFolder=<Ordner>`, `StartMenuShortcut=0`, `DisableUpdateCheck=1`. Burns eigene Schalter `/permachine`/`/peruser` wirken nicht.
- Updates ersetzen eine Installation derselben Art und übernehmen Ordner und Startmenü-Wahl; ein Wechsel zwischen „Benutzer“ und „alle Benutzer“ ergibt zwei Installationen.
- „Mit Windows starten“ stellt jeder Benutzer in der App ein, nicht das Setup.

**Portabel (ZIP):** entpacken und `GodSaveTheScreen.exe` starten; die HTML-Dateien der Benutzeranleitung im selben Ordner lassen. Einstellungen liegen in `%APPDATA%\GodSaveTheScreen`, Logs und Sicherungen in `%LOCALAPPDATA%\GodSaveTheScreen`. Mit einer leeren Datei `portable.txt` neben der EXE liegen alle Daten im Ordner `data` daneben (z. B. für USB-Sticks).

**SmartScreen:** EXE und Installer sind noch nicht signiert. Beim ersten Start zeigt Windows deshalb unter Umständen „Der Computer wurde durch Windows geschützt“: *Weitere Informationen → Trotzdem ausführen*.

**Taste `Druck`:** Unter Windows 11 kann sie vom System belegt sein (*Einstellungen → Barrierefreiheit → Tastatur → „Schaltfläche ‚Druck‘ zum Öffnen der Bildschirmaufnahme verwenden“*). Erst nach dem Ausschalten lässt sie sich in GodSaveTheScreen einem Aufnahmemodus zuweisen.

## Datenschutz und Netzwerk

GodSaveTheScreen arbeitet lokal: Bildschirmfotos, Texterkennung und Projekte verlassen Ihren Rechner nie. Der einzige Netzwerkzugriff ist ein optionaler **Update-Hinweis**, und er findet nur mit Ihrer Zustimmung statt:

- Beim ersten Start fragt das Programm einmal, ob es nach neuen Versionen suchen darf. **Ohne Ihre Zustimmung wird keine Verbindung aufgebaut.** Ändern können Sie das unter *Einstellungen → Info*.
- Bei Zustimmung fragt es höchstens einmal täglich die öffentliche Release-Liste auf GitHub (`api.github.com`) ab. GitHub erfährt Ihre IP-Adresse sowie Programmname und -version – sonst wird nichts gesendet. Es wird nie etwas heruntergeladen oder installiert; Sie erfahren nur, dass eine neuere Version existiert, mit einem Link zur Downloadseite.
- Administratoren können die Prüfung ganz sperren: DWORD-Wert `DisableUpdateCheck` = 1 unter `HKLM\Software\Policies\GodSaveTheScreen` (oder `HKCU`) oder Installation mit `DISABLEUPDATECHECK=1` / `DisableUpdateCheck=1`. Dann gibt es weder Frage noch Verbindung.

## Aus dem Quelltext bauen

Voraussetzung: [.NET 10 SDK](https://dotnet.microsoft.com/download) (mindestens 10.0.100, neuere Feature-Bänder werden akzeptiert), Windows 10 (2004) oder neuer.

```powershell
dotnet build GodSaveTheScreen.slnx                     # Bauen (Warnungen sind Fehler)
dotnet run --project src/GodSaveTheScreen.App
.\build\release.ps1                                    # Tests + je Plattform Publish, ZIP, MSI, Setup-EXE in dist\
.\build\release.ps1 -Runtime win-x64 -SkipInstaller    # nur x64, nur ZIP
```

Tests (xUnit v3, Microsoft.Testing.Platform):

```powershell
dotnet test GodSaveTheScreen.slnx
```

Hinweise:
- Läuft die App, sperrt sie die DLLs in `bin\`; für parallele Builds `-p:ArtifactsPath=…` verwenden.
- Die Versionsnummer steht in `Directory.Build.props` (vierstellig, `Major.Minor.Patch.Fix`); der Git-Hash wird an die `InformationalVersion` gehängt.
- Die Installer entstehen mit WiX Toolset 7 (`installer/`) über `build\build-installer.ps1`. WiX 7 verlangt die Annahme seiner OSMF-EULA (`<AcceptEula>wix7</AcceptEula>` in den Projekten).
- `build\generate-notices.ps1` erzeugt `THIRD-PARTY-NOTICES.txt` nach Paketänderungen neu; `pwsh build/generate-help-screenshots.ps1` erzeugt die Bildschirmfotos der Benutzeranleitung.

## Dokumentation

- Benutzeranleitung: Quellen in [docs/help](docs/help/) (der Build bündelt sie zu je einer HTML-Datei pro Sprache)
- Lizenzseite: Quellen in [docs/license](docs/license/) (`GodSaveTheScreen-Lizenz.html`/`-License.html` neben der EXE, aufrufbar unter Einstellungen → Info)
- [Architektur für KI-Agenten](docs/agent/architecture.md) – das Projekt entsteht mit Unterstützung von Claude Code, siehe auch [CLAUDE.md](CLAUDE.md)
- [Änderungen](CHANGELOG.md)

## Lizenz

GodSaveTheScreen ist freie Software unter der [Apache License 2.0](LICENSE) – Copyright © 2026 Patrick Semmler. Nutzung, Weitergabe, Änderungen und Forks sind erlaubt; bitte dabei `LICENSE` und [NOTICE](NOTICE) mitgeben, geänderte Dateien kennzeichnen und für Forks einen eigenen Namen verwenden. Die Lizenzen der verwendeten Komponenten stehen in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).
