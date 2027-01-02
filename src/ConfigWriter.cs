using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace BgInfoReloaded;

/// <summary>
/// Schreibt die Konfiguration als kommentiertes JSON: fester Kopf, eine Erlaeuterung hinter jeder
/// Einstellung, jede Panel-Zeile auf einer eigenen Textzeile. Die Serialisierung von System.Text.Json
/// kann keine Kommentare erhalten - deshalb werden die Standardkommentare bei jedem Speichern neu
/// erzeugt. Eigene Kommentare gehen dabei verloren; fuer eigene Anmerkungen gibt es "description".
/// </summary>
internal static class ConfigWriter
{
    private static readonly string[] Header =
    {
        "Konfiguration für BGInfo-Reloaded. Als \"BGInfo-Reloaded.json\" neben die exe legen, nach",
        "%ProgramData%\\BGInfo-Reloaded\\ kopieren oder zentral bereitstellen und per",
        "  BGInfo-Reloaded.exe --config \\\\fileserver.example.com\\share\\BGInfo-Reloaded.json   (bzw. https://...)",
        "oder über die Umgebungsvariable BGINFORELOADED_CONFIG referenzieren.",
        "Kommentare und abschließende Kommas sind erlaubt. Alles Weggelassene behält den Standardwert.",
        "Die Kommentare schreibt der Editor bei jedem Speichern neu - eigene Anmerkungen gehören in \"description\"."
    };

    /// <summary>Kopf in Englisch - gleiche Zeilen wie <see cref="Header"/>.</summary>
    private static readonly string[] HeaderEnglish =
    {
        "Configuration for BGInfo-Reloaded. Place it next to the exe as \"BGInfo-Reloaded.json\", copy it to",
        "%ProgramData%\\BGInfo-Reloaded\\ or provide it centrally and reference it with",
        "  BGInfo-Reloaded.exe --config \\\\fileserver.example.com\\share\\BGInfo-Reloaded.json   (or https://...)",
        "or via the environment variable BGINFORELOADED_CONFIG.",
        "Comments and trailing commas are allowed. Anything omitted keeps its default value.",
        "The editor rewrites the comments on every save - put your own notes in \"description\"."
    };

    /// <summary>Erlaeuterung hinter einer Einstellung, Schluessel = Pfad ("panel.margin").</summary>
    private static readonly Dictionary<string, string> Trailing = new(StringComparer.OrdinalIgnoreCase)
    {
        ["configFormat"] = "Format dieser Datei - nicht ändern (2 = mit Profilen; Gruppe ohne Angabe = Standardprofil)",
        ["version"] = "frei wählbare Version dieser Datei, als {configversion} im Panel nutzbar",
        ["description"] = "eigene Anmerkungen zu dieser Datei (bleiben beim Speichern erhalten)",
        ["language"] = "Sprache von Meldungen, Log und eingebauten Werten: auto = wie Windows (Deutsch, sonst Englisch), de, en",
        ["include"] = "zentrale Datei (Pfad, UNC, URL) mit gemeinsam genutzten \"fields\" und \"items\"",
        ["panel.position"] = "TopLeft, TopCenter, TopRight, MiddleLeft, Center, MiddleRight, BottomLeft, BottomCenter, BottomRight",
        ["panel.margin"] = "Abstand zum Rand in Pixeln",
        ["panel.padding"] = "Innenabstand des Panels",
        ["panel.width"] = "Panelbreite, 0 = automatisch an den längsten Eintrag anpassen",
        ["panel.screenFraction"] = "Panelbreite als Bruchteil der Bildschirmbreite: 3 bis 8 = 1/3 bis 1/8, Inhalt wird passend skaliert; 0 = aus",
        ["panel.labelWidth"] = "Breite der Bezeichnungsspalte, 0 = automatisch",
        ["panel.labelShare"] = "Anteil der Bezeichnungsspalte an der Panelbreite in Prozent (10 bis 90), 0 = automatisch",
        ["panel.columnGap"] = "Abstand zwischen Bezeichnung und Wert bei automatischer Spaltenbreite",
        ["panel.textOverflow"] = "zu lange Texte: Truncate = mit … abschneiden, Wrap = in der Spalte umbrechen (nicht bei screenFraction)",
        ["panel.background"] = "#RRGGBBAA - AA ist die Deckkraft",
        ["panel.cornerRadius"] = "abgerundete Ecken des Panel-Hintergrunds, 0 = eckig",
        ["panel.shadowSize"] = "Schlagschatten: so weit schaut er rechts unten hervor, 0 = ohne",
        ["panel.shadowColor"] = "Schattenfarbe (#RRGGBBAA), läuft am Rand weich aus",
        ["panel.avoidTaskbar"] = "Abstand ab dem Arbeitsbereich: Panel beginnt über/neben der Taskleiste",
        ["panel.hideInPresentation"] = "true = ohne Panel bei Präsentation/Vollbild (wirkt mit --watch)",
        ["panel.scaleWithDpi"] = "Maße und Schrift mit der Windows-Skalierung vergrößern (nicht bei fit = None)",
        ["font.family"] = "Schriftart; fehlt sie, greift eine Ersatzschrift",
        ["font.size"] = "Schriftgröße der Zeilen in Pixeln",
        ["font.headerSize"] = "Schriftgröße der Überschriften",
        ["colors.header"] = "Überschriften",
        ["colors.label"] = "Bezeichnungen",
        ["colors.value"] = "Werte",
        ["colors.barUsed"] = "Balken (\"bar\" einer Zeile): belegter Teil",
        ["colors.barFree"] = "Balken: freier Teil",
        ["panel.barHeight"] = "Höhe der Balken in Pixeln",
        ["panel.separatorWidth"] = "Stärke der Trennstriche (\"separator\") in Pixeln",
        ["colors.separator"] = "Trennstrich zwischen Zeilen (\"separator\": true)",
        ["panel.opacity"] = "Gesamt-Deckkraft in Prozent (0 bis 100), verrechnet mit allen eingestellten Deckkräften",
        ["wallpaper.path"] = "festes Hintergrundbild; relativ zum Ordner dieser Datei; weglassen = Wallpaper des Benutzers",
        ["wallpaper.originalPath"] = "nur zur Information: von hier wurde das Bild beim ersten Start übernommen",
        ["wallpaper.byResolution"] = "eigene Zuordnung je Auflösung, z. B. {\"3440x1440\": \".\\\\backgrounds\\\\breit.jpg\"} - hat Vorrang vor bild_3440x1440.jpg",
        ["wallpaper.fit"] = "Fill, Fit, Stretch, Center, Tile oder None (Originalgröße, Windows skaliert Bild samt Panel)",
        ["wallpaper.resolutionVariants"] = "je Monitor zuerst bild_3440x1440.jpg suchen, sonst das Bild ohne Zusatz",
        ["wallpaper.backgroundColor"] = "Farbe für Ränder und falls kein Bild vorhanden ist",
        ["monitors.mode"] = "PerMonitor = je Monitor ein eigenes Bild, Single = ein Bild für alle",
        ["monitors.panel"] = "All = Panel auf jedem Monitor, Primary = nur auf dem primären, Largest = nur auf dem größten, External = nicht auf dem eingebauten Bildschirm",
        ["monitors.layouts"] = "Profil je Bildschirmanordnung: [{ \"when\": \"{externalmonitors} > 0\", \"profile\": \"Angedockt\" }, ...] - die erste passende Regel gilt",
        ["lockScreen.profile"] = "Profil für den Sperrbildschirm (--lockscreen); weglassen = Profil des Rechners",
        ["lockScreen.resolution"] = "Auflösung des Sperrbilds, z. B. 1920x1080 (der SYSTEM-Task kennt keinen Bildschirm)",
        ["lockScreen.scaling"] = "Skalierung für Schrift und Abstände in Prozent (100 = 96 DPI)",
        ["http.windowsAuth"] = "Hosts, an die {http:...} die Windows-Anmeldung schickt (*.firma.local erlaubt) - sonst nie",
        ["http.timeoutSeconds"] = "Zeitlimit je Abruf von {http:...} in Sekunden",
        ["terminalServer.refreshMinutes"] = "Terminalserver-Dienst: alle Sitzungen alle so viele Minuten neu rendern; 0 = nur bei Anmelden/Wiederverbinden",
        ["terminalServer.maxParallel"] = "so viele Sitzungen rendern höchstens gleichzeitig",
        ["terminalServer.lockScreen"] = "Sperrbildschirm (--lockscreen) auch im Terminalserver-Modus erlauben",
        ["terminalServer.shortcuts"] = "Startmenü-Verknüpfungen je Benutzer (--register-shortcut) erlauben",
        ["terminalServer.userAutostart"] = "Autostart je Benutzer (--register-task, --watch) erlauben - sonst rendert nur der Dienst",
        ["terminalServer.sessionUpdate"] = "Selbst-Update in jeder Sitzung statt nur im Dienst",
        ["terminalServer.sessionInventory"] = "Inventar-Bericht in jeder Sitzung statt nur im Dienst",
        ["hosts.include"] = "Whitelist: wenn nicht leer, Panel nur auf passenden Rechnern - Namen mit * und ?, IP (10.1.1.5), Netz (10.1.0.0/16), Bereich (10.1.1.10-50)",
        ["hosts.exclude"] = "Blacklist: auf passenden Rechnern kein Panel - hat Vorrang; Einträge wie bei include",
        ["hosts.includeFile"] = "Textdatei (Pfad, UNC, URL) mit weiteren Whitelist-Einträgen, ein Eintrag je Zeile; wird bei jedem Lauf gelesen",
        ["hosts.excludeFile"] = "Textdatei (Pfad, UNC, URL) mit weiteren Blacklist-Einträgen, ein Eintrag je Zeile; wird bei jedem Lauf gelesen",
        ["hosts.groups"] = "Rechnergruppen, von oben nach unten geprüft - die erste passende entscheidet: \"profile\" = Profil aus \"profiles\", \"config\" = eigene Datei, ohne beides = Standardprofil, \"mode\": \"Exclude\" = kein Panel. \"match\": Namen mit * und ? an jeder Stelle (*-ts-*, mh-??-xama), Groß-/Kleinschreibung egal, IP (10.1.1.5), Netz (10.1.0.0/16), Bereich (10.1.1.10-50); \"matchFile\": Liste aus einer Datei",
        ["hosts.onExcluded"] = "BackgroundOnly = Hintergrund ohne Panel setzen, Skip = Wallpaper nicht anfassen",
        ["report.local"] = "Inventar-Bericht: bei jedem Lauf %ProgramData%\\BGInfo-Reloaded\\inventory\\<SID>.json schreiben (z. B. für einen Inventar-Agent)",
        ["report.path"] = "zusätzlich in diesen Ordner (lokal oder UNC, relativ zum Ordner dieser Datei) als <Rechner>.json bzw. .csv; leer = nicht",
        ["report.format"] = "Format der Datei in report.path: Json oder Csv",
        ["report.panel"] = "die Zeilen des Panels so mitgeben, wie sie angezeigt werden",
        ["colors.autoContrast"] = "true = Farben, die sich vom Untergrund des Panels (Bild darunter plus panel.background) zu wenig abheben, je Monitor auf Schwarz bzw. Weiß umstellen",
        ["eventLog.level"] = "Windows-Ereignisprotokoll (Anwendung, Quelle BGInfo-Reloaded), je Lauf ein Eintrag: Off, Error = Läufe mit Fehlern, Warning = auch Warnungen und Updates, Information = jeder Lauf",
        ["border.color"] = "Rahmenfarbe (#RRGGBBAA)",
        ["border.width"] = "Strichstärke in Pixeln, 0 = kein Rahmen",
        ["border.style"] = "Solid = Linie, Dotted = Punkte, Dashed = strichliert",
        ["border.scope"] = "Panel = um das ganze Panel, Sections = je Abschnitt ein Kasten, Rows = Gitter um jede Zeile",
        ["format.date"] = "reines Datum (z. B. BIOS-Datum): .NET-Format, etwa dd.MM.yyyy",
        ["format.dateTime"] = "Datum mit Uhrzeit (letzter Boot, {now}, Dateidatum), etwa dd.MM.yyyy HH:mm",
        ["format.decimals"] = "höchstens so viele Nachkommastellen bei Größen und Geschwindigkeiten (GB, Gbit/s)",
        ["format.culture"] = "Schreibweise von Trennzeichen, Monats- und Tagesnamen: de-DE, en-US ...; system = wie Windows; weglassen = neutral (Punkt, englische Namen)",
        ["update.path"] = "Ordner (lokal oder UNC) mit der aktuellen BGInfo-Reloaded.exe für das Selbst-Update; relativ zum Ordner dieser Datei",
        ["update.auto"] = "true = neuere Version von selbst holen: aus update.path bei jedem Lauf, sonst aus update.repo höchstens alle 20 Stunden; false = nur mit --update",
        ["update.program"] = "BGInfo-Reloaded.exe aktualisieren (bei höherer Version im Ordner)",
        ["update.editor"] = "BGInfo-Reloaded-Editor.exe mit aktualisieren - nur wo der Editor schon neben der exe liegt",
        ["update.config"] = "BGInfo-Reloaded.json aus dem Ordner neben die exe holen, wenn dort neuer (vorherige bleibt als .bak)",
        ["update.backgrounds"] = "background*.* und den Unterordner backgrounds\\ aus dem Ordner holen (neuere und fehlende Dateien)",
        ["update.repo"] = "GitHub-Repository für das Update aus Releases (Adresse oder owner/name); automatisch nur mit update.auto und ohne update.path; \"\" = keins",
    };

    /// <summary>Kommentarzeilen vor einem Abschnitt der obersten Ebene.</summary>
    private static readonly Dictionary<string, string[]> Leading = new(StringComparer.OrdinalIgnoreCase)
    {
        ["fields"] = new[]
        {
            "Eigene, benannte Platzhalter: einmal definieren, in beliebig vielen Zeilen als {name} benutzen."
        },
        ["items"] = new[]
        {
            "Zeilen des Panels: \"section\" (Überschrift), \"spacer\" (Leerraum), \"separator\" (Trennstrich), \"drives\" (eine Zeile je Festplatte),",
            "\"label\"/\"value\" (normale Zeile, \"hideIfEmpty\" lässt sie bei leerem Wert weg), \"includeItems\" (Zeilen der zentralen Datei).",
            "Filter für jeden Eintrag: \"onlyOn\" / \"notOn\" (Rechnernamen-Muster oder IP-Angaben wie bei hosts), \"when\" (Bedingung mit Platzhaltern).",
            "\"split\" teilt den Wert an Trennzeichen in mehrere Zeilen untereinander, z. B. \", \" bei mehreren Grafikkarten (mehrere mit | getrennt).",
            "\"bar\" zeichnet einen Balken aus einem Prozentwert: \"{percent}\" bei \"drives\", \"{rampercent}\", \"{battery}\" - mit Text darunter, ohne Text statt des Werts.",
            "Bedingungen (\"when\"): \"=\" / \"!=\" vergleichen Text (rechts mit * und ?), \">\", \">=\", \"<\", \"<=\" vergleichen Zahlen (\"{percent} > 90\").",
            "\"colorWhen\": [ { \"when\": \"{percent} > 90\", \"color\": \"#FF5050\", \"barColor\": \"#FF5050\", \"labelColor\": \"#FF5050\" }, ... ] - die erste",
            "zutreffende Regel färbt Wert, Balken bzw. Bezeichnung (nur was angegeben ist); bei \"drives\" je Laufwerk.",
            "\"qr\": QR-Code aus dem Text (mit Platzhaltern), zentriert, \"label\" darüber; \"size\" = Kantenlänge in Pixeln (Standard 120),",
            "\"urlEncode\": true kodiert die eingesetzten Werte für Adressen (https://helpdesk.example.com/new?host={hostname}).",
            "\"image\": Bild im Panel (PNG mit Transparenz, Pfad relativ zur Konfiguration), \"height\" in Pixeln (Standard 48),",
            "\"align\": Left / Center / Right (Standard Center); immer voll deckend.",
            "Block: { \"block\": \"Name\", \"when\": \"{virtual} = false\" } ... { \"endBlock\": true } - der Inhalt erscheint nur, wenn der Filter zutrifft.",
            "\"allProfiles\": \"Top\" / \"Bottom\" (nur hier im Standardprofil): die Zeile steht auch in Profilen mit eigenen Zeilen - davor bzw. danach.",
            "Platzhalter mit aktuellen Werten: BGInfo-Reloaded.exe --list-tags   Kürzen: {cpu,30}  {cpu,30...}  {serial,-8}"
        },
        ["overlays"] = new[]
        {
            "Frei positionierte Bilder auf dem Hintergrund (unter dem Panel): \"path\" (relativ zur Konfiguration, z. B. backgrounds\\\\logo.png),",
            "\"position\" wie beim Panel, \"margin\" und \"height\" in Pixeln bei 100 % (ohne height: Originalgröße), \"opacity\" 0-100,",
            "\"monitors\": All / Primary / Largest / External (ohne Angabe wie monitors.panel)."
        },
        ["zones"] = new[]
        {
            "Beschriftete Bereiche (unter Overlays und Panel, auch ohne Panel): \"title\", \"position\" (Ecke wie beim Panel), \"x\"/\"y\" = Abstand von der Ecke,",
            "\"width\"/\"height\" - alles in Pixeln bei 100 %; \"background\" (#RRGGBBAA), \"cornerRadius\", \"borderColor\", \"titleColor\", \"titleSize\",",
            "\"monitors\" wie bei overlays."
        },
        ["profiles"] = new[]
        {
            "Profile: je Name nur die Abweichungen vom Standardprofil (alles oberhalb). Blöcke wie \"panel\" werden Wert für Wert",
            "überlagert, \"fields\" je Feld, Listen wie \"items\" ganz ersetzt; null = Wert des Standardprofils entfernen.",
            "Welcher Rechner welches Profil bekommt, steht in \"hosts\" -> \"groups\" (\"profile\": \"Name\")."
        }
    };

    /// <summary>Erlaeuterungen in Englisch - gleiche Schluessel wie <see cref="Trailing"/>.</summary>
    private static readonly Dictionary<string, string> TrailingEnglish = new(StringComparer.OrdinalIgnoreCase)
    {
        ["configFormat"] = "format of this file - do not change (2 = with profiles; group without settings = default profile)",
        ["version"] = "version of this file, free to choose, usable as {configversion} in the panel",
        ["description"] = "your own notes on this file (kept when saving)",
        ["language"] = "language of messages, log and built-in values: auto = like Windows (German, otherwise English), de, en",
        ["include"] = "central file (path, UNC, URL) with shared \"fields\" and \"items\"",
        ["panel.position"] = "TopLeft, TopCenter, TopRight, MiddleLeft, Center, MiddleRight, BottomLeft, BottomCenter, BottomRight",
        ["panel.margin"] = "distance from the screen edge in pixels",
        ["panel.padding"] = "inner padding of the panel",
        ["panel.width"] = "panel width, 0 = fit automatically to the longest entry",
        ["panel.screenFraction"] = "panel width as a fraction of the screen width: 3 to 8 = 1/3 to 1/8, content is scaled to fit; 0 = off",
        ["panel.labelWidth"] = "width of the label column, 0 = automatic",
        ["panel.labelShare"] = "share of the label column in the panel width in percent (10 to 90), 0 = automatic",
        ["panel.columnGap"] = "gap between label and value with automatic column width",
        ["panel.textOverflow"] = "texts that are too long: Truncate = cut off with …, Wrap = wrap within the column (not with screenFraction)",
        ["panel.background"] = "#RRGGBBAA - AA is the opacity",
        ["panel.cornerRadius"] = "rounded corners of the panel background, 0 = square",
        ["panel.shadowSize"] = "drop shadow: how far it shows at the bottom right, 0 = none",
        ["panel.shadowColor"] = "shadow color (#RRGGBBAA), fades out softly at the edge",
        ["panel.avoidTaskbar"] = "distance measured from the work area: the panel starts above/beside the taskbar",
        ["panel.hideInPresentation"] = "true = no panel during presentation/full screen (works with --watch)",
        ["panel.scaleWithDpi"] = "enlarge sizes and font with the Windows scaling (not with fit = None)",
        ["font.family"] = "font; if it is missing, a fallback font is used",
        ["font.size"] = "font size of the rows in pixels",
        ["font.headerSize"] = "font size of the headings",
        ["colors.header"] = "headings",
        ["colors.label"] = "labels",
        ["colors.value"] = "values",
        ["colors.barUsed"] = "bar (\"bar\" of a row): used part",
        ["colors.barFree"] = "bar: free part",
        ["panel.barHeight"] = "height of the bars in pixels",
        ["panel.separatorWidth"] = "thickness of the separator lines (\"separator\") in pixels",
        ["colors.separator"] = "separator line between rows (\"separator\": true)",
        ["panel.opacity"] = "overall opacity in percent (0 to 100), combined with all configured opacities",
        ["wallpaper.path"] = "fixed wallpaper image; relative to the folder of this file; omit = the user's wallpaper",
        ["wallpaper.originalPath"] = "for information only: the image was taken from here on the first start",
        ["wallpaper.byResolution"] = "own assignment per resolution, e.g. {\"3440x1440\": \".\\\\backgrounds\\\\wide.jpg\"} - takes precedence over wallpaper_3440x1440.jpg",
        ["wallpaper.fit"] = "Fill, Fit, Stretch, Center, Tile or None (original size, Windows scales image and panel)",
        ["wallpaper.resolutionVariants"] = "per monitor, look for wallpaper_3440x1440.jpg first, otherwise the image without suffix",
        ["wallpaper.backgroundColor"] = "color for borders and when there is no image",
        ["monitors.mode"] = "PerMonitor = a separate image per monitor, Single = one image for all",
        ["monitors.panel"] = "All = panel on every monitor, Primary = only on the primary one, Largest = only on the largest one, External = not on the built-in screen",
        ["monitors.layouts"] = "profile per display arrangement: [{ \"when\": \"{externalmonitors} > 0\", \"profile\": \"Docked\" }, ...] - the first matching rule applies",
        ["lockScreen.profile"] = "profile for the lock screen (--lockscreen); omit = the computer's profile",
        ["lockScreen.resolution"] = "resolution of the lock screen image, e.g. 1920x1080 (the SYSTEM task has no screen)",
        ["lockScreen.scaling"] = "scaling for font and spacing in percent (100 = 96 DPI)",
        ["http.windowsAuth"] = "hosts to which {http:...} sends the Windows logon (*.firma.local allowed) - never otherwise",
        ["http.timeoutSeconds"] = "time limit per {http:...} request in seconds",
        ["terminalServer.refreshMinutes"] = "terminal server service: re-render all sessions every this many minutes; 0 = only at logon/reconnect",
        ["terminalServer.maxParallel"] = "at most this many sessions render at the same time",
        ["terminalServer.lockScreen"] = "allow the lock screen (--lockscreen) in terminal server mode too",
        ["terminalServer.shortcuts"] = "allow Start menu shortcuts per user (--register-shortcut)",
        ["terminalServer.userAutostart"] = "allow autostart per user (--register-task, --watch) - otherwise only the service renders",
        ["terminalServer.sessionUpdate"] = "self-update in every session instead of only in the service",
        ["terminalServer.sessionInventory"] = "inventory report in every session instead of only in the service",
        ["hosts.include"] = "whitelist: if not empty, panel only on matching computers - names with * and ?, IP (10.1.1.5), network (10.1.0.0/16), range (10.1.1.10-50)",
        ["hosts.exclude"] = "blacklist: no panel on matching computers - takes precedence; entries as with include",
        ["hosts.includeFile"] = "text file (path, UNC, URL) with further whitelist entries, one entry per line; read on every run",
        ["hosts.excludeFile"] = "text file (path, UNC, URL) with further blacklist entries, one entry per line; read on every run",
        ["hosts.groups"] = "host groups, checked from top to bottom - the first match decides: \"profile\" = profile from \"profiles\", \"config\" = separate file, neither = default profile, \"mode\": \"Exclude\" = no panel. \"match\": names with * and ? anywhere (*-ts-*, mh-??-xama), case-insensitive, IP (10.1.1.5), network (10.1.0.0/16), range (10.1.1.10-50); \"matchFile\": list from a file",
        ["hosts.onExcluded"] = "BackgroundOnly = set the background without panel, Skip = leave the wallpaper untouched",
        ["report.local"] = "inventory report: write %ProgramData%\\BGInfo-Reloaded\\inventory\\<SID>.json on every run (e.g. for an inventory agent)",
        ["report.path"] = "additionally into this folder (local or UNC, relative to the folder of this file) as <computer>.json or .csv; empty = no",
        ["report.format"] = "format of the file in report.path: Json or Csv",
        ["report.panel"] = "include the panel rows as they are displayed",
        ["colors.autoContrast"] = "true = switch colors that stand out too little from the panel's background (image underneath plus panel.background) to black or white, per monitor",
        ["eventLog.level"] = "Windows event log (Application, source BGInfo-Reloaded), one entry per run: Off, Error = runs with errors, Warning = also warnings and updates, Information = every run",
        ["border.color"] = "border color (#RRGGBBAA)",
        ["border.width"] = "line width in pixels, 0 = no border",
        ["border.style"] = "Solid = line, Dotted = dots, Dashed = dashes",
        ["border.scope"] = "Panel = around the whole panel, Sections = one box per section, Rows = grid around every row",
        ["format.date"] = "date only (e.g. BIOS date): .NET format, such as dd.MM.yyyy",
        ["format.dateTime"] = "date with time (last boot, {now}, file date), such as dd.MM.yyyy HH:mm",
        ["format.decimals"] = "at most this many decimal places for sizes and speeds (GB, Gbit/s)",
        ["format.culture"] = "notation of separators, month and day names: de-DE, en-US ...; system = like Windows; omit = neutral (point, English names)",
        ["update.path"] = "folder (local or UNC) with the current BGInfo-Reloaded.exe for the self-update; relative to the folder of this file",
        ["update.auto"] = "true = fetch a newer version automatically: from update.path on every run, otherwise from update.repo at most every 20 hours; false = only with --update",
        ["update.program"] = "update BGInfo-Reloaded.exe (if a higher version is in the folder)",
        ["update.editor"] = "also update BGInfo-Reloaded-Editor.exe - only where the editor is already next to the exe",
        ["update.config"] = "fetch BGInfo-Reloaded.json from the folder next to the exe if it is newer there (the previous one is kept as .bak)",
        ["update.backgrounds"] = "fetch background*.* and the subfolder backgrounds\\ from the folder (newer and missing files)",
        ["update.repo"] = "GitHub repository for the update from releases (address or owner/name); automatically only with update.auto and without update.path; \"\" = none",
    };

    /// <summary>Kommentarzeilen vor einem Abschnitt in Englisch - gleiche Schluessel wie <see cref="Leading"/>.</summary>
    private static readonly Dictionary<string, string[]> LeadingEnglish = new(StringComparer.OrdinalIgnoreCase)
    {
        ["fields"] = new[]
        {
            "Your own named placeholders: define once, use as {name} in any number of rows."
        },
        ["items"] = new[]
        {
            "Panel rows: \"section\" (heading), \"spacer\" (empty space), \"separator\" (separator line), \"drives\" (one row per disk),",
            "\"label\"/\"value\" (normal row, \"hideIfEmpty\" omits it when the value is empty), \"includeItems\" (rows of the central file).",
            "Filters for every entry: \"onlyOn\" / \"notOn\" (computer name patterns or IP entries as in hosts), \"when\" (condition with placeholders).",
            "\"split\" splits the value at separators into several rows one below the other, e.g. \", \" for several graphics cards (several separated by |).",
            "\"bar\" draws a bar from a percentage: \"{percent}\" with \"drives\", \"{rampercent}\", \"{battery}\" - with text below it, without text instead of the value.",
            "Conditions (\"when\"): \"=\" / \"!=\" compare text (right side with * and ?), \">\", \">=\", \"<\", \"<=\" compare numbers (\"{percent} > 90\").",
            "\"colorWhen\": [ { \"when\": \"{percent} > 90\", \"color\": \"#FF5050\", \"barColor\": \"#FF5050\", \"labelColor\": \"#FF5050\" }, ... ] - the first",
            "matching rule colors the value, bar or label (only what is specified); with \"drives\" per drive.",
            "\"qr\": QR code from the text (with placeholders), centered, \"label\" above it; \"size\" = edge length in pixels (default 120),",
            "\"urlEncode\": true encodes the inserted values for addresses (https://helpdesk.example.com/new?host={hostname}).",
            "\"image\": image in the panel (PNG with transparency, path relative to the configuration), \"height\" in pixels (default 48),",
            "\"align\": Left / Center / Right (default Center); always fully opaque.",
            "Block: { \"block\": \"Name\", \"when\": \"{virtual} = false\" } ... { \"endBlock\": true } - the content only appears if the filter matches.",
            "\"allProfiles\": \"Top\" / \"Bottom\" (only here in the default profile): the row also appears in profiles with their own rows - before or after them.",
            "Placeholders with current values: BGInfo-Reloaded.exe --list-tags   Truncate: {cpu,30}  {cpu,30...}  {serial,-8}"
        },
        ["overlays"] = new[]
        {
            "Freely positioned images on the background (below the panel): \"path\" (relative to the configuration, e.g. backgrounds\\\\logo.png),",
            "\"position\" as for the panel, \"margin\" and \"height\" in pixels at 100 % (without height: original size), \"opacity\" 0-100,",
            "\"monitors\": All / Primary / Largest / External (if omitted, as monitors.panel)."
        },
        ["zones"] = new[]
        {
            "Labeled areas (below overlays and panel, also without panel): \"title\", \"position\" (corner as for the panel), \"x\"/\"y\" = distance from the corner,",
            "\"width\"/\"height\" - all in pixels at 100 %; \"background\" (#RRGGBBAA), \"cornerRadius\", \"borderColor\", \"titleColor\", \"titleSize\",",
            "\"monitors\" as for overlays."
        },
        ["profiles"] = new[]
        {
            "Profiles: per name only the differences from the default profile (everything above). Blocks such as \"panel\" are overlaid value by value,",
            "\"fields\" per field, lists such as \"items\" replaced entirely; null = remove the value of the default profile.",
            "Which computer gets which profile is set in \"hosts\" -> \"groups\" (\"profile\": \"Name\")."
        }
    };

    /// <summary>
    /// Fruehere Fassungen von Standardkommentaren. Wird ein Kommentartext oben geaendert, den alten
    /// hier eintragen - sonst gilt er in bestehenden Dateien als eigener Kommentar des Benutzers.
    /// </summary>
    private static readonly string[] FormerComments =
    {
        "Block: { \"block\": \"Name\", \"when\": \"{virtual} = nein\" } ... { \"endBlock\": true } - der Inhalt erscheint nur, wenn der Filter zutrifft.",
        "GitHub-Repository (owner/name) für --update aus Releases; nur auf Aufruf, nie automatisch",
        "true = bei jedem Lauf prüfen und neuere Version von selbst holen, false = nur mit --update",
        "GitHub-Repository für das Update aus Releases (Adresse oder owner/name), nur auf Aufruf; \"\" = keins",
        "true = check on every run and fetch a newer version automatically, false = only with --update",
        "GitHub repository for the update from releases (address or owner/name), only on request; \"\" = none",
        "All = Panel auf jedem Monitor, Primary = nur auf dem primären",
        "\"monitors\": All / Primary (ohne Angabe wie monitors.panel).",
        "Zeilen des Panels: \"section\" (Überschrift), \"spacer\" (Leerraum), \"drives\" (eine Zeile je Festplatte),",
        "Rechnergruppen, von oben nach unten geprüft - die erste passende entscheidet: \"config\" = eigene Datei, ohne \"config\" = kein Panel (Blacklist), \"mode\": \"ThisConfig\" = diese Datei. \"match\": Namen mit * und ? an jeder Stelle (*-ts-*, mh-??-xama), Groß-/Kleinschreibung egal, IP (10.1.1.5), Netz (10.1.0.0/16), Bereich (10.1.1.10-50); \"matchFile\": Liste aus einer Datei",
        "  BGInfo-Reloaded.exe --config \\\\server\\share\\BGInfo-Reloaded.json   (bzw. https://...)",
        "Whitelist: wenn nicht leer, Panel nur auf passenden Rechnern (* und ? erlaubt)",
        "Blacklist: auf passenden Rechnern kein Panel - hat Vorrang",
        "Filter für jeden Eintrag: \"onlyOn\" / \"notOn\" (Muster für Rechnernamen), \"when\" (Bedingung mit Platzhaltern)."
    };

    private static readonly HashSet<string> StandardComments =
        // Getrimmt, weil auch der Vergleich in HasForeignComments trimmt - eine eingerueckte Kopfzeile
        // galt sonst als eigener Kommentar, und der Editor fragte bei jeder Datei nach.
        // Beide Sprachen: eine auf Englisch geschriebene Datei hat im deutschen Editor keine fremden Kommentare (und umgekehrt).
        new(Header.Concat(Trailing.Values).Concat(Leading.Values.SelectMany(lines => lines))
            .Concat(HeaderEnglish).Concat(TrailingEnglish.Values).Concat(LeadingEnglish.Values.SelectMany(lines => lines))
            .Concat(FormerComments).Select(line => line.Trim()), StringComparer.Ordinal);

    private const string PlaceholderHeading = "Alle Platzhalter dieser Programmversion (für \"section\", \"label\", \"value\" und \"when\"):";
    private const string DrivePlaceholderHeading = "Nur in Zeilen mit \"drives\": true:";
    private const string GenericPlaceholderHeading = "Beliebige weitere Werte:";
    private const string PlaceholderHeadingEnglish = "All placeholders of this program version (for \"section\", \"label\", \"value\" and \"when\"):";
    private const string DrivePlaceholderHeadingEnglish = "Only in rows with \"drives\": true:";
    private const string GenericPlaceholderHeadingEnglish = "Any other values:";

    /// <summary>Kopfzeilen in der aktuellen Sprache.</summary>
    private static string[] CurrentHeader => L.English ? HeaderEnglish : Header;

    /// <summary>Erlaeuterung hinter einer Einstellung in der aktuellen Sprache; fehlt die englische, die deutsche.</summary>
    private static string? TrailingFor(string path) =>
        L.English && TrailingEnglish.TryGetValue(path, out var english) ? english
        : Trailing.TryGetValue(path, out var german) ? german : null;

    /// <summary>Kommentarzeilen vor einem Abschnitt in der aktuellen Sprache; fehlen die englischen, die deutschen.</summary>
    private static string[]? LeadingFor(string name) =>
        L.English && LeadingEnglish.TryGetValue(name, out var english) ? english
        : Leading.TryGetValue(name, out var german) ? german : null;

    /// <summary>
    /// Kommentarzeilen mit allen Platzhaltern - aus denselben Listen, aus denen auch --list-tags
    /// liest. Jede Zeile beginnt mit dem Platzhalter in geschweiften Klammern; daran erkennt
    /// <see cref="HasForeignComments"/> sie als Standardkommentar.
    /// </summary>
    private static IEnumerable<string> PlaceholderLines()
    {
        static IEnumerable<string> Table(IEnumerable<(string Tag, string Description)> rows)
        {
            var list = rows.ToList();
            var width = list.Max(r => r.Tag.Length);
            return list.Select(r => $"{r.Tag.PadRight(width)}  {r.Description}");
        }

        yield return L.T(PlaceholderHeading, PlaceholderHeadingEnglish);
        foreach (var line in Table(ValueResolver.BuiltIns.Select(b => ($"{{{b.Name}}}", b.Description))))
        {
            yield return line;
        }
        yield return L.T(DrivePlaceholderHeading, DrivePlaceholderHeadingEnglish);
        foreach (var line in Table(ValueResolver.DriveTags))
        {
            yield return line;
        }
        yield return L.T(GenericPlaceholderHeading, GenericPlaceholderHeadingEnglish);
        foreach (var line in Table(ValueResolver.GenericTags))
        {
            yield return line;
        }
    }

    public static string Write(AppConfig config, JsonSerializerOptions options, bool withPlaceholderList = false)
    {
        var compact = new JsonSerializerOptions(options) { WriteIndented = false };
        var root = JsonSerializer.SerializeToNode(config, options)!.AsObject();
        var text = new StringBuilder();

        foreach (var line in CurrentHeader)
        {
            text.Append("// ").AppendLine(line);
        }
        text.AppendLine("{");

        var properties = root.ToList();
        for (var i = 0; i < properties.Count; i++)
        {
            var (name, value) = properties[i];
            var comma = i < properties.Count - 1 ? "," : "";

            if (withPlaceholderList && name.Equals("items", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var line in PlaceholderLines())
                {
                    text.Append(line.StartsWith('{') ? "  //   " : "  // ").AppendLine(line);
                }
                text.AppendLine("  //");
            }

            if (LeadingFor(name) is { } leading)
            {
                foreach (var line in leading)
                {
                    text.Append("  // ").AppendLine(line);
                }
            }

            if (value is JsonObject profiles && profiles.Count > 0 && name.Equals("profiles", StringComparison.OrdinalIgnoreCase))
            {
                // Je Profil wie oben: ein Wert je Zeile, eine Panel-Zeile je Zeile.
                text.AppendLine($"  {Quote(name)}: {{");
                var all = profiles.ToList();
                for (var p = 0; p < all.Count; p++)
                {
                    var profileComma = p < all.Count - 1 ? "," : "";
                    if (all[p].Value is not JsonObject profile || profile.Count == 0)
                    {
                        text.AppendLine($"    {Quote(all[p].Key)}: {Compact(all[p].Value, compact)}{profileComma}");
                        continue;
                    }
                    text.AppendLine($"    {Quote(all[p].Key)}: {{");
                    var keys = profile.ToList();
                    for (var k = 0; k < keys.Count; k++)
                    {
                        var (key, part) = keys[k];
                        var keyComma = k < keys.Count - 1 ? "," : "";
                        if (part is JsonObject block && block.Count > 0)
                        {
                            text.AppendLine($"      {Quote(key)}: {{");
                            var entries = block.ToList();
                            for (var e = 0; e < entries.Count; e++)
                            {
                                text.AppendLine($"        {Quote(entries[e].Key)}: {Compact(entries[e].Value, compact)}{(e < entries.Count - 1 ? "," : "")}");
                            }
                            text.AppendLine($"      }}{keyComma}");
                        }
                        else if (part is JsonArray list && list.Count > 0)
                        {
                            text.AppendLine($"      {Quote(key)}: [");
                            for (var e = 0; e < list.Count; e++)
                            {
                                text.AppendLine($"        {Row(list[e], compact)}{(e < list.Count - 1 ? "," : "")}");
                            }
                            text.AppendLine($"      ]{keyComma}");
                        }
                        else
                        {
                            text.AppendLine($"      {Quote(key)}: {Compact(part, compact)}{keyComma}");
                        }
                    }
                    text.AppendLine($"    }}{profileComma}");
                }
                text.AppendLine($"  }}{comma}");
            }
            else if (value is JsonObject section && section.Count > 0)
            {
                text.AppendLine($"  {Quote(name)}: {{");
                var children = section.ToList();
                for (var j = 0; j < children.Count; j++)
                {
                    var (childName, childValue) = children[j];
                    var childComma = j < children.Count - 1 ? "," : "";
                    // Die Gruppen der Rechner: eine je Zeile, sonst stuende alles in einer einzigen langen.
                    if (childValue is JsonArray groups && groups.Count > 0 && $"{name}.{childName}".Equals("hosts.groups", StringComparison.OrdinalIgnoreCase))
                    {
                        text.Append("    // ").AppendLine(TrailingFor("hosts.groups"));
                        text.AppendLine($"    {Quote(childName)}: [");
                        for (var g = 0; g < groups.Count; g++)
                        {
                            text.AppendLine($"      {Compact(groups[g], compact)}{(g < groups.Count - 1 ? "," : "")}");
                        }
                        text.AppendLine($"    ]{childComma}");
                        continue;
                    }
                    AppendLine(text, "    ", $"{Quote(childName)}: {Compact(childValue, compact)}{childComma}", $"{name}.{childName}");
                }
                text.AppendLine($"  }}{comma}");
            }
            else if (value is JsonArray rows && name.Equals("items", StringComparison.OrdinalIgnoreCase) && rows.Count > 0)
            {
                text.AppendLine($"  {Quote(name)}: [");
                var depth = 0;
                for (var j = 0; j < rows.Count; j++)
                {
                    // Inhalt eines Blocks einruecken.
                    if (rows[j] is JsonObject end && end.ContainsKey("endBlock") && depth > 0)
                    {
                        depth--;
                    }
                    var indent = new string(' ', 4 + depth * 2);
                    if (rows[j] is JsonObject start && start.ContainsKey("block"))
                    {
                        depth++;
                    }
                    text.AppendLine($"{indent}{Row(rows[j], compact)}{(j < rows.Count - 1 ? "," : "")}");
                }
                text.AppendLine($"  ]{comma}");
            }
            else if (value is JsonArray overlays && (name.Equals("overlays", StringComparison.OrdinalIgnoreCase) || name.Equals("zones", StringComparison.OrdinalIgnoreCase)) && overlays.Count > 0)
            {
                // Ein Bild je Zeile, wie bei "items".
                text.AppendLine($"  {Quote(name)}: [");
                for (var j = 0; j < overlays.Count; j++)
                {
                    text.AppendLine($"    {Row(overlays[j], compact)}{(j < overlays.Count - 1 ? "," : "")}");
                }
                text.AppendLine($"  ]{comma}");
            }
            else
            {
                AppendLine(text, "  ", $"{Quote(name)}: {Compact(value, compact)}{comma}", name);
            }
        }

        text.AppendLine("}");
        return text.ToString();
    }

    private static void AppendLine(StringBuilder text, string indent, string content, string path)
    {
        text.Append(indent).Append(content);
        if (TrailingFor(path) is { } comment)
        {
            text.Append("  // ").Append(comment);
        }
        text.AppendLine();
    }

    private static string Quote(string name) => JsonSerializer.Serialize(name);

    /// <summary>Eine Zeile des Panels (oder ein anderer Listeneintrag) in einer Textzeile.</summary>
    private static string Row(JsonNode? node, JsonSerializerOptions compact) => node is JsonObject row
        ? "{ " + string.Join(", ", row.Select(cell => $"{Quote(cell.Key)}: {Compact(cell.Value, compact)}")) + " }"
        : Compact(node, compact);

    private static string Compact(JsonNode? node, JsonSerializerOptions options) =>
        node == null ? "null" : node.ToJsonString(options).Replace("\",\"", "\", \"");

    /// <summary>
    /// Enthaelt der Text Kommentare, die nicht von <see cref="Write"/> stammen? Dann wuerde ein
    /// Speichern aus dem Editor etwas vom Benutzer Geschriebenes verwerfen.
    /// </summary>
    public static bool HasForeignComments(string json)
    {
        foreach (var rawLine in json.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r');
            var inString = false;
            for (var i = 0; i < line.Length - 1; i++)
            {
                var c = line[i];
                if (c == '\\' && inString)
                {
                    i++;
                }
                else if (c == '"')
                {
                    inString = !inString;
                }
                else if (!inString && c == '/' && line[i + 1] == '*')
                {
                    return true;
                }
                else if (!inString && c == '/' && line[i + 1] == '/')
                {
                    var comment = line[(i + 2)..].Trim();
                    // Die Platzhalter-Liste der Beispielkonfiguration (--with-placeholders) zaehlt als Standard.
                    var isPlaceholderList = comment.Length == 0 || comment.StartsWith('{')
                        || comment is PlaceholderHeading or DrivePlaceholderHeading or GenericPlaceholderHeading
                            or PlaceholderHeadingEnglish or DrivePlaceholderHeadingEnglish or GenericPlaceholderHeadingEnglish;
                    if (!isPlaceholderList && !StandardComments.Contains(comment))
                    {
                        return true;
                    }
                    break;
                }
            }
        }
        return false;
    }
}
