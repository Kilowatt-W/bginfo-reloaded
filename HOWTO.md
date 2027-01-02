# BGInfo-Reloaded – Howto

**Deutsch** | [English](HOWTO.en.md)

`BGInfo-Reloaded.exe` schreibt Systeminformationen (Hostname, IP, Betriebssystem, Hardware, Laufwerke, …)
als Panel auf das Desktop-Wallpaper – ein eigenständiger Ersatz für Sysinternals BGInfo. Zum Betrieb
gehören genau zwei Dateien:

| Datei | Zweck |
|---|---|
| `BGInfo-Reloaded.exe` | das Programm (eine Datei, bringt die .NET-Runtime mit, keine Installation nötig) |
| `BGInfo-Reloaded.json` | optional: was angezeigt wird und wie es aussieht |

Dazu kommt für Admins `BGInfo-Reloaded-Editor.exe`, ein grafischer Editor für die `BGInfo-Reloaded.json`. Er wird nicht
verteilt.

Technische Hintergründe, Lizenzhinweise und der Vergleich zu PowerBGInfo stehen in
[README.md](README.md).

## Features im Überblick

- **Eine exe, keine Abhängigkeiten** – kein PowerShell, kein Installer, keine .NET-Installation auf
  dem Zielrechner.
- **Konfiguration per JSON** – Inhalt, Position, Farben und Schrift des Panels, ohne die exe neu zu
  bauen.
- **Erweiterbar über Platzhalter** – beliebige Werte aus WMI, Registry, Umgebungsvariablen oder
  Dateien anzeigen.
- **Zentral verteilbar** – Konfiguration von UNC-Share oder http(s)-URL, mit lokalem Cache für
  Rechner ohne Netzverbindung.
- **Rechnergruppen und Profile** – Rechner nach Namensmuster (`*`, `?`) oder IP-Bereich zu Gruppen
  fassen; jede Gruppe bekommt ein Profil derselben Datei (nur die Abweichungen vom Standardprofil),
  das Standardprofil, eine eigene Konfigurationsdatei oder gar kein Panel.
- **Autostart** – Scheduled Tasks bei Anmeldung und in festem Intervall, ohne Admin-Rechte.
- **Fensterlos** – im Task-Betrieb erscheint kein Konsolenfenster.
- **Logdatei** – jeder Lauf wird protokolliert, Fehler sind nachvollziehbar.
- **Original-Wallpaper bleibt erhalten** – jeder Lauf rendert vom unveränderten Original, es wird
  nie Text auf Text gestapelt.
- **Pixelgenau für den Bildschirm** – das Hintergrundbild wird auf die aktuelle Auflösung gebracht
  (Ausfüllen, Anpassen, Dehnen, Zentriert, Nebeneinander), das Panel folgt der Windows-Skalierung.
- **Relative Panelbreite** – das Panel auf 1/3 bis 1/8 der Bildschirmbreite festlegen; der Inhalt
  wird passend skaliert und wirkt auf jedem Monitor gleich groß.
- **Eigenes Hintergrundbild je Auflösung** – z. B. `wallpaper_3440x1440.jpg`, sonst das Standardbild.
- **Mehrere Monitore** – je Monitor ein eigenes Bild in dessen Auflösung; das Panel wahlweise auf
  allen Monitoren, nur auf dem primären, dem größten oder – beim angedockten Notebook – nicht auf dem
  eingebauten Bildschirm. Je Bildschirmanordnung lässt sich ein eigenes Profil wählen.
- **Beschriftete Bereiche** – halbtransparente Flächen mit Titel („Projekte“, „Werkzeuge“), auf die
  Benutzer ihre Desktop-Symbole legen.
- **Sperrbildschirm** – das Panel auch auf dem Sperrbildschirm, mit eigenem Profil (`--lockscreen`).
- **Gruppenrichtlinie (ADMX)** – Konfiguration und Update-Ordner zentral vorgeben (`policies/`).
- **Terminalserver-Modus** – ein Dienst bedient alle Sitzungen (RDS, Citrix), ohne Task je Benutzer (`--register-service`).
- **Deutsch und Englisch** – Meldungen, Log, Hilfe und Editor nach der Sprache von Windows oder `language`.
- **Werte aus dem Netz** – `{http:…}` holt einen Wert aus einer HTTP-Antwort oder einem JSON-Feld,
  z. B. den zuständigen Betreuer aus der CMDB.
- **Reagiert auf Auflösungswechsel** – im Überwachungsmodus (`--watch`) wird bei Änderung von
  Auflösung oder Skalierung automatisch neu gerendert.
- **QR-Code im Panel** – Rechnerdaten oder ein Helpdesk-Link zum Abfotografieren mit dem Handy.
- **Logo und Bilder** – ein Bild als Zeile im Panel oder frei positioniert auf dem Hintergrund.
- **Ereignisprotokoll** – letzter Bluescreen, unerwartete Abschaltungen und Fehler je Protokoll als
  Platzhalter, z. B. mit Warnfarbe; Fehler, Warnungen und Updates von BGInfo-Reloaded selbst auf
  Wunsch als Einträge im Windows-Ereignisprotokoll (`eventLog.level`).
- **Sicherheit und Zustand** – BitLocker, TPM, Defender samt Signaturalter, Windows-Aktivierung,
  Entra-/Domänenbeitritt, MDM, WLAN, VPN, Proxy, Ablauf von Kennwort und Rechnerzertifikat als
  Platzhalter.
- **Automatischer Kontrast** – Textfarben passen sich an, wenn das Hintergrundbild unter dem Panel
  zu hell oder zu dunkel ist (`colors.autoContrast`).
- **Systeminfos kopieren** – die Zeilen des Panels als Text in die Zwischenablage (`--copy-info`,
  Startmenü-Verknüpfung) oder auf die Konsole (`--print-info`).
- **Panel ausblenden** – vor einer Bildschirmfreigabe per Verknüpfung (`--toggle`) oder automatisch
  bei Präsentationen.
- **Platzhalter-Liste** – `--list-tags` zeigt alle verfügbaren Platzhalter mit ihrem aktuellen Wert.
- **Inventar-Bericht** – alle Werte je Rechner als JSON oder CSV, lokal für einen Inventar-Agent oder
  auf einem Share (`report`, `--export-inventory`).
- **Vorschau** – Ergebnis in eine Bilddatei rendern, ohne das Wallpaper anzufassen.
- **Selbst-Update** – aus GitHub-Releases oder direkt aus dem Git-Quellcode.

## Grafischer Editor (`BGInfo-Reloaded-Editor.exe`)

Die `BGInfo-Reloaded.json` lässt sich von Hand oder mit dem Editor bearbeiten. Der Editor ist ein eigenes
Programm für Admins und wird **nicht** auf die Zielrechner verteilt – dort laufen nur
`BGInfo-Reloaded.exe` und die `BGInfo-Reloaded.json`.

```
BGInfo-Reloaded-Editor.exe                  die BGInfo-Reloaded.json aus dem Startverzeichnis öffnen (sonst nachfragen)
BGInfo-Reloaded-Editor.exe BGInfo-Reloaded.json      eine vorhandene Datei öffnen
```

- **Inhalt:** die Zeilen des Panels (Überschrift, Zeile, Leerraum, Laufwerke) hinzufügen, entfernen
  und verschieben. Daneben steht die Liste aller Platzhalter mit ihrem Wert auf diesem Rechner; ein
  Doppelklick fügt den Platzhalter an der Schreibmarke ein.
  Unter der Liste stehen für die gewählte Zeile „Bezeichnung“, „Value“ (der Text mit Platzhaltern,
  wie er in der Datei steht) und „Aktueller Wert“ – das Ergebnis auf diesem Rechner, nur zur Ansicht.
  Dort steht auch, wenn eine Zeile hier gar nicht erscheint (Filter trifft nicht zu, Wert leer bei
  „weglassen“, ausgeblendeter Block). Die Tabelle der eigenen Felder im Reiter „Datei und Felder“
  hat dieselbe Spalte „Aktueller Wert“.
- **Aussehen:** Position, Abstände, Breite des Panels (nach Inhalt, fest oder 1/3 bis 1/8 der
  Bildschirmbreite), Aufteilung in Bezeichnungs- und Wertspalte (Schieberegler), Abstand ab der
  Taskleiste, runde Ecken, Schatten, Farben, Deckkraft, Schrift.
- **Hintergrund:** Bilddatei, Anpassung an die Auflösung, Bild je Auflösung, Verhalten bei mehreren
  Monitoren.
- **Rechner:** Rechnergruppen mit Profil, eigener Konfiguration bzw. ohne Panel (früher White- und
  Blacklist). „Rechner prüfen“ zeigt für einen beliebigen Namen bzw. eine IP-Adresse, welche Gruppe
  und damit welches Profil oder welche Datei gilt.
- **Profil (Auswahl in der Leiste):** welches Profil bearbeitet wird – siehe
  [Profile](#profile-mehrere-konfigurationen-in-einer-datei-profiles). Im Profil zeigt eine blaue
  Zeile unter der Leiste, worin es vom Standardprofil abweicht; „Abweichungen anzeigen…“ stellt
  jede Einstellung dem Standardprofil gegenüber und setzt markierte wieder auf dessen Wert zurück.
  Das Menü „Profile“ legt Profile an, kopiert sie, benennt sie um, löscht sie, vergleicht zwei
  Profile und übernimmt andere Konfigurationsdateien als Profile.
- **Rückgängig:** Strg+Z nimmt die letzte Änderung an der Datei zurück, Strg+Y (oder
  Strg+Umschalt+Z) wiederholt sie – auch Änderungen in anderen Profilen, bis zu 100 Schritte; die
  beiden Pfeile in der Leiste tun dasselbe. In einem Textfeld gilt dort das eigene Rückgängig des
  Felds. Nach Öffnen oder „Neu“ beginnt die Liste leer.
- **Kopieren zwischen Profilen:** in der Zeilenliste lassen sich mit Strg bzw. Umschalt mehrere
  Zeilen markieren. Strg+C kopiert sie (ein Blockanfang samt Block), Strg+V fügt sie ein – auch in
  einem anderen Profil oder Editorfenster. Das Kontextmenü „In Profile kopieren…“ kopiert sie in ein
  oder mehrere Profile, wahlweise an den Anfang oder ans Ende; in der Feldtabelle gibt es dasselbe
  für Felder („Felder in Profile kopieren…“). Dort sind auch die Einträge „Für alle Profile: oben /
  unten“ (siehe [Profile](#profile-mehrere-konfigurationen-in-einer-datei-profiles)).
- **Datei und Felder:** Version und Beschreibung der Datei, Sprache (`language`), zentrale Datei
  (`include`), eigene Felder.
- **Update:** Selbst-Update aus einem Ordner (`update.path` und die Kästchen darunter) und aus
  GitHub-Releases (`update.repo`).
- **Betrieb:** Inventar-Bericht (`report`), Sperrbildschirm (`lockScreen`, Auflösung aus einer Liste
  gängiger Auflösungen oder frei eingetragen), Abrufe per HTTP (`http`), Terminalserver-Modus
  (`terminalServer`).
- **Name in der Datei:** der Tooltip jedes Eingabefelds nennt am Ende, wie die Option in der
  Konfigurationsdatei heißt (z. B. „In der Datei: report.local“); in den Tabellen für Overlays,
  Bereiche und Profil je Anordnung steht er an der Spaltenüberschrift (`overlays[].margin`).
- **Autostart-Zustand:** rechts in der Fußzeile steht immer, ob der Autostart aktiv ist (grün),
  eingerichtet, aber deaktiviert (orange) oder aus (grau); ein Klick führt zum Reiter „Autostart und
  Werkzeuge“. Dort steht unter „Zustand“ alles Genauere – bei der Anmeldung, mit `--watch` und ob die
  Überwachung gerade läuft, Intervall, Programm und Konfiguration des Tasks – samt Hinweis, wenn der
  Task ein anderes Programm oder eine andere Konfiguration nimmt als der Editor. Die Felder darunter
  sind beim Öffnen so vorbelegt, wie der Autostart eingerichtet ist.
- **Autostart und Werkzeuge:** Autostart-Tasks einrichten und entfernen (Intervall, `--watch`),
  Vorschau als Bilddatei speichern, Logdatei und Datenordner öffnen.
- **Titelleiste:** neben dem Dateinamen die erkannte Auflösung und Windows-Skalierung des primären
  Monitors – dieselben Werte, mit denen `BGInfo-Reloaded.exe` rendert. Über der Vorschau stehen sie
  für jeden Monitor. Ändern sie sich bei geöffnetem Editor, werden Anzeige und Vorschau aktualisiert.
- **Fußzeile:** links Meldungen, rechts dieser Rechner und was er laut Rechnergruppen bekommt
  (z. B. „Rechner: PC-042 → Profil Server“; Klick öffnet den Reiter „Rechner“), der
  Autostart-Zustand, der Name der geladenen Datei (voller Pfad beim Zeigen mit der Maus) und die
  Programmversion.
- **Vorschau:** rechts oben der ganze Bildschirm, darunter das Info-Panel. Gerendert wird mit
  demselben Code wie in `BGInfo-Reloaded.exe`, für den primären Monitor dieses Rechners. Beide
  Bilder füllen den verfügbaren Platz; dazwischen liegt ein verschiebbarer Teiler (grauer Balken).
  Rechts in der Überschrift jedes Bilds blendet ein Kästchen („Bildschirm“, „Info-Panel“) es aus;
  das andere Bild bekommt dann die ganze Fläche, und das Kästchen steht dort zum Wiedereinblenden. Ein Doppelklick auf das
  Info-Panel wechselt zwischen eingepasst und Originalgröße. Änderungen in Zahlenfeldern wirken
  schon beim Tippen; die Vorschau folgt knapp eine Sekunde nach der letzten Eingabe.
- **Teiler:** zwischen Einstellungen und Vorschau sowie im Reiter „Inhalt“ zwischen Zeilen und
  Platzhaltern. Die Stellungen merkt sich der Editor je Benutzer.
- **Datei wählen… (Reiter „Inhalt“):** unter der Platzhalterliste; stellt `{file:…}`,
  `{filever:…}` oder `{filetime:…}` aus einer im Explorer gewählten Datei zusammen und fügt den
  Platzhalter an der Schreibmarke ein.
- **Platzhalter übernehmen (Reiter „Inhalt“):** Doppelklick auf einen Platzhalter fügt in die
  markierte Zeile ein, je nachdem, wo die Schreibmarke steht: in „Value“ den Platzhalter (und, wenn
  die Bezeichnung noch leer ist, dessen Bedeutung als Bezeichnung), in „Bezeichnung“ die Bedeutung
  (und, wenn „Value“ noch leer ist, den Platzhalter). Eine neue Zeile aus „+ Zeile“ wird so mit
  einem Doppelklick ganz gefüllt. Bei Überschriften, Blöcken und „Nur wenn“ kommt nur der
  Platzhalter; ist das Feld bei der markierten Zeile gesperrt (z. B. Leerraum), erscheint ein
  Hinweis. Ziehen auf die Zeilenliste legt an der Stelle, an der
  losgelassen wird, eine neue Zeile an (Bezeichnung = Bedeutung, Value = Platzhalter); Ziehen auf
  ein Textfeld fügt dort ein.
- **100 % (Schalter in der Leiste):** zeichnet das Panel so wie ohne Windows-Skalierung. Er schaltet
  dafür „Größe mit der Windows-Skalierung vergrößern“ (`panel.scaleWithDpi`) und „Relative Breite“
  (`panel.screenFraction`) zusammen aus; Ausschalten stellt die vorherigen Werte wieder her. Das
  Hintergrundbild selbst wird ohnehin immer in der echten Pixelauflösung des Monitors gerendert.
- **Ausgeschlossener Rechner:** steht der Rechner, auf dem der Editor läuft, auf der Blacklist (oder
  nicht auf der Whitelist), zeigt die Vorschau das Panel trotzdem. Links unten, in einer eigenen
  Zeile über der Fußzeile, steht dann in Orange, dass `BGInfo-Reloaded.exe` hier nur den Hintergrund
  setzt bzw. nichts ändert – auch bei ausgeblendeter Vorschau.
- **Platzhalter suchen:** das Feld „Suchen“ unter „WMI-Abfrage…“ filtert die Platzhalterliste beim
  Tippen über Platzhalter, Bedeutung und Wert; mehrere Wörter müssen alle vorkommen. Esc oder ✕ leert es.
- **Vorschau (Schalter in der Leiste):** blendet den Vorschaubereich rechts ein oder aus; ausgeblendet
  wird auch nicht gerendert. Die Wahl bleibt je Benutzer gespeichert.
- **Aktualisieren (Knopf in der Leiste):** der Knopf ist grau, solange im Update-Ordner nichts
  Neueres liegt, und wird farbig, sobald es etwas zu holen gibt (geprüft beim Start, nach dem
  Speichern, nach einem Update und alle fünf Minuten). Als neuer gilt ein Programm mit höherer
  Version – oder mit gleicher Version, wenn die Datei im Ordner ein neueres Datum und eine andere
  Größe hat. Ein Klick prüft den Update-Ordner sofort und holt Neueres – auch
  wenn das automatische Prüfen ausgeschaltet ist. Danach wie beim Start: Meldung mit dem Ergebnis,
  bei aktualisiertem Editor „Jetzt neu starten“; ist alles aktuell, sagt er das. Ohne Ordner, aber
  mit eingetragenem GitHub-Repository läuft das Update über `BGInfo-Reloaded.exe --update`.
- **Update beim Start:** steht in der geladenen Konfiguration ein Update-Ordner (`update.path`), prüft
  ihn der Editor beim Start. Mit `update.auto` holt er Neueres wie `BGInfo-Reloaded.exe` (auch sich
  selbst – aktiv ab dem nächsten Start – und eine neuere Konfiguration, die er dann neu lädt); ohne
  meldet er nur, was bereitliegt. Eine Meldung erscheint nur, wenn es etwas zu sagen gibt (geholt,
  verfügbar, Ordner nicht erreichbar); danach geht es normal weiter. Wurde der Editor selbst
  aktualisiert, bietet die Meldung „Jetzt neu starten“ an: der Editor beendet sich und startet mit
  derselben Datei in der neuen Version.
- **Vorschau anzeigen:** zeigt die aktuelle Darstellung (auch ungespeichert) als Vollbild im
  Vordergrund – ohne Rahmen, Taskleiste und Desktop-Symbole, auf dem Bildschirm des Editors und für
  dessen Auflösung gerendert. Esc, eine Taste oder ein Klick schließt; das Wallpaper bleibt unberührt.
- **Jetzt anwenden:** speichert und führt die `BGInfo-Reloaded.exe` im selben Ordner mit dieser Datei
  aus – das Wallpaper wird dabei wirklich gesetzt.
- **Anwenden und beenden:** wie „Jetzt anwenden“, danach schließt sich der Editor. Meldet die exe
  einen Fehler, bleibt er mit der Meldung offen.

Zu beachten:

- Der Editor schreibt bei jedem Speichern einen festen Kopf und hinter jede Einstellung einen
  erläuternden Standardkommentar (ebenso `--export-config`). **Eigene** Kommentare in einer von Hand
  gepflegten Datei gehen beim Speichern verloren; der Editor fragt vorher nach. Für eigene
  Anmerkungen gibt es das Feld `"description"` – es bleibt erhalten.
- Der Editor schreibt alle Einstellungen aus, auch die mit Standardwert.
- Liegt das gewählte Hintergrundbild im selben Ordner wie die Konfigurationsdatei, wird es relativ
  eingetragen (`.\bild.jpg`).
- Beim Speichern prüft der Editor, ob es für die Monitore dieses Rechners ein Hintergrundbild in
  passender Auflösung gibt. Fehlt es und würde die gewählte Anpassung einen Teil des Ersatzbildes
  abschneiden (`None`, `Fill`, `Center`, `Tile` bei anderem Seitenverhältnis), nennt er das gesuchte
  und das verwendete Bild und bietet an, auf `Stretch` (Dehnen) oder `Fit` (Anpassen)
  umzustellen – damit ist das ganze Bild zu sehen. Die Prüfung gilt nur für diesen Rechner; auf
  Zielrechnern mit anderer Auflösung steht derselbe Hinweis im Log.
- Bei `"fit": "None"` zeigt die Vorschau das unskalierte Bild. Auf dem Desktop skaliert Windows es
  danach noch selbst und schneidet dabei je nach eigener Einstellung einen Teil ab – auch vom Panel.
  Die Statuszeile warnt in diesem Fall.

## Schnellstart

```
BGInfo-Reloaded.exe --preview vorschau.png     1. ansehen, wie es aussehen würde
BGInfo-Reloaded.exe --export-config            2. BGInfo-Reloaded.json als Vorlage erzeugen und anpassen
BGInfo-Reloaded.exe                            3. Wallpaper jetzt setzen
BGInfo-Reloaded.exe --register-task            4. künftig automatisch aktualisieren
```

## Alle Aufrufe

| Aufruf | Wirkung |
|---|---|
| `BGInfo-Reloaded.exe` | Wallpaper einmalig aktualisieren |
| `--config <pfad\|url>` | Konfiguration aus Datei, UNC-Share oder http(s)-URL laden |
| `--preview <bild.png>` | nur in eine Bilddatei rendern und die Zeilen ausgeben; Wallpaper bleibt unverändert |
| `--export-config [pfad]` | Standard-Konfiguration als Vorlage schreiben (Standard: `BGInfo-Reloaded.json` im aktuellen Ordner; überschreibt nichts) |
| `--export-config <pfad> --config <pfad>` | vorhandene Konfiguration im aktuellen Format neu schreiben (alle Optionen, Standardkommentare); Quelle und Ziel dürfen dieselbe Datei sein, die alte Fassung bleibt als `.bak` |
| `--export-config … --with-placeholders` | zusätzlich alle Platzhalter dieser Programmversion als Kommentar in die Datei schreiben (so entsteht die Beispielkonfiguration, die an jedem Release hängt) |
| `--export-inventory [pfad]` | Inventar-Bericht dieses Rechners schreiben (Standard: `inventory.json` im aktuellen Ordner; `.csv` am Ende = CSV), unabhängig von `report` – siehe „Inventar-Bericht“ |
| `--print-info` | die Zeilen des Panels als Text ausgeben (umleitbar: `> info.txt`) – siehe „Systeminfos als Text“ |
| `--copy-info` | dasselbe in die Zwischenablage, mit kurzer Meldung |
| `--register-shortcut` / `--unregister-shortcut` | Verknüpfungen „Systeminfos kopieren“ und „Systeminfos aus-einblenden“ im Startmenü des Benutzers anlegen bzw. entfernen |
| `--hide [dauer]` / `--show` / `--toggle` | Panel ausblenden (bis `--show`, zur nächsten Anmeldung oder für `30m`/`2h`/`1d`), wieder einblenden, umschalten – siehe „Panel ausblenden“ |
| `--lockscreen` | Panel auf den Sperrbildschirm (als Administrator bzw. SYSTEM); mit `--preview <bild.png>` nur in eine Datei rendern – siehe „Sperrbildschirm“ |
| `--register-lockscreen-task [--interval-minutes 60]` | Task als SYSTEM einrichten: Sperrbildschirm beim Systemstart und alle 60 Minuten (als Administrator) |
| `--unregister-lockscreen-task` | diesen Task entfernen und das eigene Sperrbild zurücknehmen |
| `--register-service [--config <pfad\|url>]` | Terminalserver-Modus: Dienst (SYSTEM) einrichten, der alle Sitzungen bedient (als Administrator) – siehe „Terminalserver-Modus“ |
| `--unregister-service` | den Dienst entfernen |
| `--register-eventlog` / `--unregister-eventlog` | Ereignisquelle „BGInfo-Reloaded“ im Protokoll „Anwendung“ eintragen bzw. austragen (als Administrator) – siehe „Windows-Ereignisprotokoll“ |
| `--register-task` | Autostart einrichten: bei Anmeldung + alle 30 Minuten |
| `--register-task --interval-minutes <n>` | eigenes Intervall; `0` = nur bei Anmeldung |
| `--register-task --config <pfad\|url>` | Autostart mit fester Konfigurationsquelle |
| `--register-task --watch` | Autostart, der zusätzlich auf Auflösungswechsel reagiert |
| `--unregister-task` | Autostart wieder entfernen |
| `--task-status` | zeigen, ob und wie der Autostart eingerichtet ist (Anmeldung, `--watch` und ob es gerade läuft, Intervall, Programm, Konfiguration) und die Werte der Gruppenrichtlinie; Exit-Code 0 = aktiv, 1 = nicht aktiv |
| `--watch` | rendern und aktiv bleiben; bei Änderung von Auflösung oder Skalierung neu rendern |
| `--list-tags` | alle Platzhalter mit Beschreibung und aktuellem Wert ausgeben |
| `--list-tags wmi:<Klasse>` | alle Eigenschaften einer WMI-Klasse als fertige Platzhalter |
| `--list-tags reg:<Schlüssel>` | alle Werte eines Registry-Schlüssels als fertige Platzhalter |
| `--update --repo <org/repo>` | neueres GitHub-Release installieren |
| `--update` | ohne `--repo`: aus dem Ordner in `update.path` der Konfiguration aktualisieren, sonst aus dem gemerkten GitHub-Repository |
| `--update --from <ordner>` | einmalig aus diesem Ordner aktualisieren |
| `--update --check-only` | nur prüfen, ob eine neuere Version existiert |
| `--update-source <git-url> [--branch main]` | Quellcode holen und lokal neu bauen |
| `--version` | Version anzeigen |
| `--help` | Hilfe anzeigen |
| `--language de` / `--language en` | Sprache der Ausgabe für diesen Aufruf (vor `language` der Konfiguration und der Sprache von Windows) – siehe „Sprache“ |

`--config` lässt sich mit dem normalen Lauf, `--preview`, `--watch` und `--register-task` kombinieren.

### Verhalten in der Konsole

Die exe ist fensterlos. Aus einer Konsole gestartet schreibt sie ihre Ausgabe dorthin, die Shell
wartet aber nicht auf das Programmende – der Prompt kommt sofort zurück, die Ausgabe erscheint
dahinter. Damit die Konsole danach nicht aussieht, als hinge sie, schickt die exe am Ende selbst
ein Enter; die Shell zeigt daraufhin einen frischen Prompt. Folge: Wer während der etwa ein bis
zwei Sekunden Laufzeit schon den nächsten Befehl tippt, bekommt ihn durch dieses Enter abgeschickt.
Bei `--watch` (läuft dauerhaft) und bei umgeleiteter Ausgabe passiert das nicht. Wer in Skripten
den Exit-Code braucht (`0` = Erfolg, `1` = Fehler):

```powershell
$p = Start-Process .\BGInfo-Reloaded.exe -ArgumentList '--config','\\fileserver.example.com\share\BGInfo-Reloaded.json' -Wait -PassThru
$p.ExitCode
```

```bat
start /wait BGInfo-Reloaded.exe
echo %ERRORLEVEL%
```

## Konfiguration: `BGInfo-Reloaded.json`

### Wo die Datei gesucht wird

Die erste gefundene Quelle gewinnt:

1. `--config <pfad|url>`
2. Gruppenrichtlinie „Konfiguration“ (`ConfigPath`, siehe [Gruppenrichtlinie](#gruppenrichtlinie-admx))
3. Umgebungsvariable `BGINFORELOADED_CONFIG` (Pfad oder URL)
4. `BGInfo-Reloaded.json` im Startverzeichnis – dem Ordner, aus dem das Programm aufgerufen wird
   (aktueller Ordner der Konsole bzw. „Ausführen in“ einer Verknüpfung)
5. `BGInfo-Reloaded.json` im selben Ordner wie die exe
6. `%ProgramData%\BGInfo-Reloaded\BGInfo-Reloaded.json`
7. eingebaute Standardwerte

Welche Quelle benutzt wurde, steht in der Ausgabe und im Log (`Konfiguration: …`).

Der Editor hält sich an dieselbe Reihenfolge: Ohne Dateiangabe öffnet er die Datei, die auch
`BGInfo-Reloaded.exe` benutzen würde (eine per Umgebungsvariable genannte URL überspringt er). Gibt
es keine, fragt er beim Start: **Standard-Konfiguration erstellen** (legt eine
`BGInfo-Reloaded.json` mit allen Einstellungen in ihren Standardwerten und ohne
Rechnergruppen im Ordner des Programms an und öffnet sie), **vorhandene Konfiguration laden** oder
**ohne Datei beginnen**. Ist der Programmordner nicht beschreibbar, lässt er den Speicherort wählen. In der Fußzeile steht der Dateiname; der volle Pfad
erscheint, wenn die Maus darauf zeigt.

Ein Autostart-Task startet in einem Systemordner – dort liegt keine `BGInfo-Reloaded.json`, es gilt
also die Datei neben der exe bzw. die mit `--config` eingerichtete.

### Erster Start: gesetztes Wallpaper übernehmen

Gibt es noch gar keine Konfiguration (keine Angabe, keine Umgebungsvariable, keine Datei an den
Orten oben), wird beim ersten Start das gerade gesetzte Wallpaper des Benutzers übernommen:

- Das Bild wird nach `backgrounds\background_user.<Endung>` neben die Konfiguration kopiert und als
  `wallpaper.path` relativ eingetragen (`.\backgrounds\background_user.jpg`). Der Ordner lässt sich
  so samt Bild verteilen. Eine vorhandene Datei wird nie überschrieben (dann `background_user-2` …).
- Woher das Bild stammt, steht als `wallpaper.originalPath` in der Datei (nur zur Information) und
  im Editor im Reiter „Hintergrund“ unter „Übernommen von (Originalpfad)“.
- `BGInfo-Reloaded.exe` legt dabei eine `BGInfo-Reloaded.json` mit den Standardwerten neben sich
  an; der Editor tut es bei **Standard-Konfiguration erstellen**. Mit `--preview` und bei
  **ohne Datei beginnen** wird nichts angelegt.
- Ist der Ordner nicht beschreibbar oder kein Wallpaper gesetzt, bleibt es beim bisherigen
  Verhalten: eingebaute Standardwerte, das Wallpaper des Benutzers wird zur Laufzeit gelesen.

### Aufbau

Kommentare (`//`) und abschließende Kommas sind erlaubt. Alles, was weggelassen wird, behält seinen
Standardwert – eine Datei, die nur `items` enthält, ist also gültig. Eine vollständige, kommentierte
Vorlage liegt in [BGInfo-Reloaded.sample.json](BGInfo-Reloaded.sample.json).

```jsonc
{
  "panel": {
    "position": "TopRight",      // TopLeft, TopCenter, TopRight, MiddleLeft, Center,
                                 // MiddleRight, BottomLeft, BottomCenter, BottomRight
    "margin": 40,                // Abstand zum Rand in Pixeln
    "avoidTaskbar": true,        // Abstand ab dem Arbeitsbereich messen: das Panel beginnt über bzw.
                                 // neben der Taskleiste statt dahinter (false = ab der Monitorkante)
    "hideInPresentation": false, // true = ohne Panel bei Präsentation/Vollbild (siehe „Panel ausblenden“)
    "padding": 22,               // Innenabstand des Panels
    "screenFraction": 0,         // Panelbreite als Bruchteil der Bildschirmbreite: 3 bis 8 = 1/3 bis 1/8,
                                 // der Inhalt wird passend skaliert; 0 = aus
    "width": 0,                  // feste Panelbreite in Pixeln; 0 = nach Inhalt
    "labelShare": 0,             // Anteil der Bezeichnungsspalte in Prozent (10 bis 90); 0 = automatisch
    "labelWidth": 0,             // Breite der Bezeichnungsspalte in Pixeln; 0 = automatisch
    "columnGap": 24,             // Abstand zwischen Bezeichnung und Wert bei automatischer Spalte
    "textOverflow": "Truncate",  // zu lange Texte: Truncate = mit … abschneiden, Wrap = umbrechen
    "background": "#0C0E12A5",   // #RRGGBBAA, AA = Deckkraft
    "cornerRadius": 0,           // abgerundete Ecken des Panel-Hintergrunds; 0 = eckig
    "shadowSize": 0,             // Schlagschatten: so weit schaut er rechts unten hervor; 0 = ohne
    "shadowColor": "#00000055",  // Schattenfarbe, läuft am Rand weich aus
    "scaleWithDpi": true         // Maße und Schrift mit der Windows-Skalierung vergrößern
  },
  "font":   { "family": "Consolas", "size": 15, "headerSize": 19 },
  "colors": { "header": "#FFD700", "label": "#FFFFFF", "value": "#82DCD2" },
  "wallpaper": {
    "path": "\\\\fileserver.example.com\\share\\wallpaper.jpg",  // optional: festes Hintergrundbild
    "fit": "Fill",                               // Fill, Fit, Stretch, Center, Tile oder None
    "resolutionVariants": true,                  // Bild mit angehängter Auflösung bevorzugen
    "backgroundColor": "#101218"                 // Farbe für Ränder und falls kein Bild vorhanden ist
  },
  "monitors": {
    "mode": "PerMonitor",                        // PerMonitor = je Monitor ein Bild, Single = eines für alle
    "panel": "All"                               // All = Panel auf jedem Monitor, Primary = nur einmal
  },
  "hosts": {
    "groups": [                                  // Rechnergruppen, die erste passende entscheidet
      { "name": "Kiosk", "match": ["KIOSK-*", "PC-0??"], "mode": "Exclude" },   // kein Panel
      { "name": "Server", "match": ["SRV-*"], "profile": "Server" },              // Profil aus "profiles"
      { "name": "Labor", "match": ["LAB-*"], "config": ".\\BGInfo-Labor.json" }  // eigene Konfiguration
    ],
    "onExcluded": "BackgroundOnly"               // oder "Skip"
  },
  "update": {
    "path": "\\\\fileserver.example.com\\share\\BGInfo-Reloaded", // optional: Ordner mit der aktuellen exe für das Selbst-Update
    "auto": false                                // true = selbst aktualisieren (Ordner: jeder Lauf, GitHub: alle 20 h)
  },
  "items": [
    { "section": "SYSTEM" },
    { "label": "Hostname", "value": "{hostname}" },
    { "spacer": true },
    { "drives": true }
  ]
}
```

### Breite des Panels und der Spalten

**Panelbreite** – drei Möglichkeiten, in dieser Rangfolge:

| Einstellung | Wirkung |
|---|---|
| `"screenFraction": 3` … `8` | Das Panel ist 1/3 … 1/8 der Bildschirmbreite breit. Schrift, Innenabstand, Spaltenabstand, Ecken und Schatten werden so skaliert, dass der Inhalt diese Breite gerade füllt. Das Panel wirkt damit auf jedem Monitor gleich groß, unabhängig von Auflösung und Windows-Skalierung. |
| `"width": 600` | Feste Breite in Pixeln. Der Inhalt wird nicht skaliert; was nicht hineinpasst, wird je nach `textOverflow` abgeschnitten oder umbrochen. |
| beides `0` (Standard) | Breite nach Inhalt: so breit wie die längste Zeile. |

Bei `screenFraction` bestimmen `font.size` und `font.headerSize` nur noch das Verhältnis von
Überschrift zu Zeile, nicht mehr die absolute Größe. Wäre das Panel bei der gewünschten Breite höher
als der Bildschirm, wird der Inhalt so weit verkleinert, dass er in der Höhe passt. Der Abstand zum
Rand (`margin`) wird nicht mitskaliert. Bei mehreren Monitoren gilt der Bruchteil je Monitor.

**Spalten** – wie sich die Breite auf Bezeichnung und Wert verteilt, ebenfalls in dieser Rangfolge:

| Einstellung | Wirkung |
|---|---|
| `"labelShare": 35` | Die Bezeichnungsspalte bekommt 35 % der Innenbreite, die Werte den Rest (erlaubt: 10 bis 90). |
| `"labelWidth": 180` | Bezeichnungsspalte mit fester Breite in Pixeln. |
| beides `0` (Standard) | Automatisch: so breit wie die längste Bezeichnung plus `columnGap`. |

Mit `columnGap` lässt sich bei automatischer Spalte der Abstand zwischen Bezeichnung und Wert
einstellen.

**Texte, die nicht in ihre Spalte passen** (`textOverflow`) – das betrifft eine feste Panelbreite,
einen festen Spaltenanteil und ein Panel, das an den Bildschirmrand stößt:

| Einstellung | Wirkung |
|---|---|
| `"textOverflow": "Truncate"` (Standard) | Der Text wird abgeschnitten und endet mit „…“. Jede Zeile bleibt einzeilig. |
| `"textOverflow": "Wrap"` | Der Text wird in seiner Spalte umbrochen; die Zeile des Panels wird entsprechend höher. Gilt für Überschriften, Bezeichnungen und Werte. |

Bei relativer Breite (`screenFraction`) wird nie umbrochen – dort ist der Inhalt bereits so
skaliert, dass er passt. `screenFraction` hat außerdem Vorrang vor `width`: ist beides gesetzt, gilt
die relative Breite, und das Panel richtet sich wieder nach dem Inhalt. Reicht eine feste Breite
nicht für beide Spalten, bekommt die automatisch bemessene Bezeichnungsspalte höchstens 45 % davon.

### Gesamt-Deckkraft (`panel.opacity`)

`"panel": { "opacity": 70 }` macht das ganze Panel durchsichtiger: der Wert in Prozent (0 bis 100,
Standard 100) verrechnet sich mit allen eingestellten Deckkräften – Hintergrund des Panels,
Schatten, Texte, Balken, Rahmen. Bei 50 % ist alles halb so deckend wie eingestellt. Im Editor:
Reiter „Aussehen“, Schieberegler mit Zahlenfeld „Gesamt-Deckkraft“.

### Automatischer Kontrast (`colors.autoContrast`)

`"colors": { "autoContrast": true }` (seit 2.34.0) prüft bei jedem Lauf und je Monitor, wie hell der
Untergrund des Panels ist – das Hintergrundbild an dieser Stelle, verrechnet mit `panel.background`.
Heben sich Überschrift, Bezeichnung oder Wert zu wenig davon ab (Kontrast unter 3:1), werden sie auf
fast Schwarz (heller Untergrund) bzw. Weiß (dunkler Untergrund) gestellt; Trennstrich und freier Teil
der Balken nur, wenn sie praktisch unsichtbar wären. Die Deckkraft der Farben bleibt, Farben aus
`colorWhen` bleiben unverändert. Was umgestellt wurde, steht im Log („Automatischer Kontrast: …“).
Sinnvoll bei wechselnden Hintergrundbildern oder sehr durchsichtigem Panel. Im Editor: Reiter
„Aussehen“ unter den Farben.

### Rahmen (`border`)

```jsonc
"border": {
  "width": 2,            // Strichstärke in Pixeln, 0 = kein Rahmen (Standard)
  "style": "Solid",      // Solid = Linie, Dotted = Punkte, Dashed = strichliert
  "scope": "Panel",      // Panel = um das ganze Panel, Sections = je Abschnitt ein Kasten, Rows = Gitter um jede Zeile
  "color": "#FFFFFF80"   // #RRGGBBAA
}
```

- `Sections`: ein Kasten je Überschrift mit ihren Zeilen; ein Leerraum (`spacer`, auch `separator`) trennt die Kästen
  sichtbar, ohne Leerraum stoßen sie aneinander.
- `Rows`: Gitter um jede Zeile mit Bezeichnung und Wert, mit Trennlinie zwischen den Spalten;
  Überschriften bleiben frei.
- Der Rahmen liegt im vorhandenen Innen- und Zeilenabstand: Größe und Lage des Panels ändern sich
  nicht. Die Strichstärke wird wie das Panel skaliert.
- Im Editor: Reiter „Aussehen“, Abschnitt „Rahmen“.

### Datums- und Zahlenformat (`format`)

```jsonc
"format": {
  "date": "dd.MM.yyyy",            // reines Datum: {biosdate}, {lastupdate}
  "dateTime": "dd.MM.yyyy HH:mm",  // Datum mit Uhrzeit: {boot}, {now}, {installdate}, {filetime:…}, WMI-Datumswerte
  "decimals": 1,                   // höchstens so viele Nachkommastellen: {ram}, {ramfree}, {netspeed}, Laufwerke
  "culture": "de-DE"               // Trennzeichen, Monats- und Tagesnamen
}
```

- Formatangaben wie in .NET: `d`/`dd` Tag, `M`/`MM` Monat, `MMMM` Monatsname, `yy`/`yyyy` Jahr,
  `ddd`/`dddd` Wochentag, `HH` Stunde (24 h), `hh` mit `tt` (12 h), `mm` Minute, `ss` Sekunde.
- `culture`: weggelassen = neutral (Punkt als Dezimaltrenner, englische Namen) – so sah das Panel
  bisher aus; `system` = wie das jeweilige Windows; sonst ein Kulturname wie `de-DE`, `de-AT`, `en-US`.
- Ein eigenes Format in einer Zeile (`{now:dd.MM.yyyy}`) hat Vorrang.
- Die Laufzeit (`{uptime}`) richtet sich nach `culture`: deutsch „31 Tage 21 Std.“, englisch
  „31 days 21 hours“ (unter einem Tag Stunden und Minuten); ohne Angabe und für andere Sprachen die
  Kurzform „31 d 21 h“. Eigenes Format: `{uptime:d' Tage und 'h' Stunden'}` (`d` Tage, `h` Stunden,
  `m` Minuten, fester Text in einfachen Anführungszeichen).
- Ein ungültiges Format oder eine unbekannte Kultur fällt auf den Standard zurück.
- Im Editor: Reiter „Aussehen“, Abschnitt „Datum und Zahlen“, mit Beispielzeile.

### Sprache (`language`)

Seit 2.32.0 sprechen exe und Editor Deutsch und Englisch: Meldungen, Log, Hilfe, `--list-tags`, die Kommentare,
die beim Speichern in die Konfiguration geschrieben werden, und die Oberfläche des Editors. Welche Sprache gilt:

1. `--language de` bzw. `--language en` beim Aufruf,
2. `"language": "de"` bzw. `"en"` in der Konfiguration (im Editor: Reiter „Datei und Felder“),
3. sonst die Anzeigesprache von Windows – Deutsch, wenn Windows deutsch anzeigt, sonst Englisch.

Der Editor hat dafür eine eigene Auswahl rechts in der Symbolleiste (Auto/DE/EN, bei schmalem Fenster unter »); sie gilt nach einem
Neustart des Editors. Die Meldungen vor dem Laden der Konfiguration (Kopfzeile, Suche nach der Datei) folgen
`--language` bzw. Windows.

Was **nicht** von der Sprache abhängt:

- Ja/Nein-Werte sind seit 2.32.0 immer `true`/`false` (`{pendingreboot}`, `{secureboot}`, `{virtual}` –
  dort z. B. `true (VMware)`). Bedingungen aus älteren Dateien mit `ja`, `nein`, `aktiv`, `aus` gelten weiter
  (`"{virtual} = ja*"` trifft `true (VMware)`); neue Bedingungen mit `true`/`false` schreiben.
- Werte von Windows, die es in beiden Sprachen gibt, zeigt das Panel in der eingestellten Sprache, Bedingungen treffen
  aber in beiden: `{systemtype}` Domänencontroller/Domain controller, `{session}` Konsole/Console, `{chassis}`
  Sonstige/Other, `{nettype}` WLAN/Wi-Fi, `{profile}` Standardprofil/Default profile. `"{systemtype} = Domain controller"`
  trifft also auch auf einem deutschen Rechner. Übersetzt wird ein ganzes Wort am Anfang des Vergleichs (auch mit
  `*` dahinter), nicht ein Wortteil wie `Dom*`. Als Profilname gilt `Default profile` überall wie `Standardprofil`
  (`lockScreen.profile`, `monitors.layouts`, Rechnergruppen).
- Datum, Zahlen und die Laufzeit richten sich weiter nach `format` (siehe oben).
- Der Inventar-Bericht ist immer englisch (Schema 2).
- Eigene Texte der Konfiguration (Überschriften, Bezeichnungen) bleiben, wie sie geschrieben sind.

### Wert auf mehrere Zeilen teilen (`split`)

Liefert ein Platzhalter mehrere Angaben in einem Text – mehrere Grafikkarten, DNS-Server,
Datenträger –, teilt `split` den Wert an den angegebenen Trennzeichen. Der erste Teil steht neben
der Bezeichnung, jeder weitere in einer eigenen Zeile darunter:

```jsonc
{ "label": "Grafik", "value": "{gpu}", "split": ", " }
{ "label": "DNS-Server", "value": "{dns}", "split": ", |;" }   // mehrere Trennzeichen mit | getrennt
```

Leerraum um die Teile und leere Teile entfallen. Geht bei normalen Zeilen und bei `drives`. Im
Editor: Feld „Trennen bei“ unter „Value“; „Aktueller Wert“ zeigt die Teile mit ⏎ dazwischen.

### Balken für Prozentwerte (`bar`)

Jede Zeile kann einen Balken bekommen – gedacht für die Belegung von Laufwerken, geeignet für jeden
Prozentwert:

```jsonc
{ "drives": true, "bar": "{percent}" }                                  // je Laufwerk Text und Balken darunter
{ "label": "RAM", "value": "{ram} ({rampercent} belegt)", "bar": "{rampercent}" }
{ "label": "Akku", "value": "", "bar": "{battery}" }                    // ohne Text: nur der Balken
```

- `bar` ist ein Prozentwert von 0 bis 100, mit Platzhaltern. Aus dem aufgelösten Text wird die
  erste Zahl genommen (`45`, `45 %`, `45,3 %`); steht keine darin (z. B. `n/a` ohne Akku), erscheint
  die Zeile ohne Balken.
- Mit Text in `value` steht der Balken darunter, über die Breite der Wertespalte. Ist `value` leer,
  steht nur der Balken auf Höhe der Bezeichnung.
- Farben und Höhe gelten für alle Balken: `colors.barUsed` (belegter Teil), `colors.barFree`
  (freier Teil), `panel.barHeight` (Pixel, wird wie das Panel skaliert).
- Im Editor (Reiter „Inhalt“): der Knopf „+ Balken“ gibt der markierten Laufwerke-Zeile einen
  Balken bzw. springt bei einer normalen Zeile in das Feld „Balken“ unter „Trennen bei“; ohne
  passende Zeile legt er eine Laufwerke-Zeile mit Balken an. Farben und Höhe stehen im Reiter
  „Aussehen“. Die Taste Entf löscht in der Zeilenliste die markierte Zeile.

### Farbe je Bedingung (`colorWhen`)

Seit 2.26.0 kann jede Zeile ihre Farbe nach einer Bedingung wechseln – etwa ein volles Laufwerk in
Rot oder ein ausstehender Neustart in Orange:

```jsonc
{ "drives": true, "bar": "{percent}", "colorWhen": [
    { "when": "{percent} > 90", "color": "#FF5050", "barColor": "#FF5050" },   // über 90 %: rot
    { "when": "{percent} > 75", "color": "#FFB000", "barColor": "#FFB000" }    // über 75 %: orange
] }
{ "label": "Neustart", "value": "{pendingreboot}", "colorWhen": [ { "when": "{pendingreboot} = true", "color": "#FFB000" } ] }
{ "label": "Secure Boot", "value": "{secureboot}", "colorWhen": [ { "when": "{secureboot} = false", "color": "#FF5050", "labelColor": "#FF5050" } ] }
{ "label": "Letztes Update", "value": "{lastupdate}", "colorWhen": [ { "when": "{lastupdatedays} > 30", "color": "#FFE070" } ] }
```

- Die Regeln werden von oben nach unten geprüft, **die erste zutreffende** gilt – die strengere
  Stufe deshalb zuerst. Trifft keine zu, bleiben die Panel-Farben.
- Je Regel bis zu drei Farben, jeweils nur, was angegeben ist: `color` (Wert), `barColor` (belegter
  Teil des Balkens), `labelColor` (Bezeichnung). Farben als `#RRGGBB` oder `#RRGGBBAA`;
  `panel.opacity` wirkt auch auf sie.
- `when` hat dieselbe Form wie beim Zeilenfilter, also auch die Zahlenvergleiche `>`, `>=`, `<`,
  `<=` (siehe „Zeilen filtern“).
- Bei `drives` wird je Laufwerk ausgewertet: `{percent}`, `{free}` usw. sind die Werte des
  jeweiligen Laufwerks. Wird der Wert mit `split` geteilt, haben alle Teile die Farbe.
- Für Altersgrenzen: `{lastupdatedays}` liefert die Tage seit dem zuletzt installierten Update als
  Zahl.
- Überschriften, Leerraum und Trennstriche färbt `colorWhen` nicht.
- Im Editor (Reiter „Inhalt“): Feld „Farbe wenn“ unter „Nur wenn“, der Knopf „Bearbeiten …“ öffnet
  eine Tabelle mit Bedingung und den drei Farben (Doppelklick auf ein Farbfeld öffnet den
  Farbwähler, Entf leert es, ▲/▼ ändern die Reihenfolge). „Aktueller Wert“ zeigt, welche Regel auf
  diesem Rechner greift.

### QR-Code im Panel (`qr`)

Seit 2.27.0 kann eine Zeile ein QR-Code sein: Benutzer fotografieren ihn mit dem Handy, und der
Helpdesk hat Rechnername und Seriennummer – oder der Code öffnet gleich das Ticketportal.

```jsonc
{ "qr": "https://helpdesk.example.com/new?host={hostname}&serial={serial}", "label": "Support", "urlEncode": true }
{ "qr": "{hostname} {serial} {assettag}", "size": 100 }
```

- `qr`: der Text des Codes, mit Platzhaltern. Der Code steht **zentriert** im Panel, `label` als
  Beschriftung darüber (ohne `label` nur der Code).
- `size`: Kantenlänge in Pixeln samt weißem Rand (Standard 120). Sie wächst wie alles im Panel mit
  der Windows-Skalierung und mit `panel.screenFraction`. Jedes Modul bekommt ganze Pixel, mindestens
  2 – die tatsächliche Größe weicht deshalb etwas ab.
- `urlEncode: true` kodiert die **eingesetzten** Werte für Adressen (Leerzeichen, `&`, `?` …); der
  feste Text bleibt, wie er ist. Ohne die Option wird nichts kodiert.
- `hideIfEmpty: true` lässt den Code weg, sobald ein Platzhalter darin `n/a` liefert.
- Der Code ist immer schwarz auf weiß und voll deckend – unabhängig von Panel-Farbe und
  `panel.opacity`, damit jede Handykamera ihn liest. Fehlerkorrektur M (etwa 15 %).
- Je mehr Text, desto feiner der Code: für eine Adresse lieber kurze Parameter. Ein Text, der nicht
  in einen QR-Code passt, fehlt mit einer Warnung im Log.
- `split`, `bar` und `colorWhen` gelten für QR-Zeilen nicht; der Inventar-Bericht gibt sie nicht aus.
- Im Editor (Reiter „Inhalt“): Knopf „+ QR-Code“, Feld „QR-Text“, darunter Größe und URL-Kodierung.
  „Aktueller Wert“ zeigt den fertigen Text und die Zahl der Module.

### Logo und Bilder (`image`, `overlays`)

Seit 2.28.0 lassen sich Bilder einbinden – als Zeile im Panel oder frei positioniert auf dem
Hintergrund, z. B. ein Firmenlogo:

```jsonc
"items": [
  { "image": "backgrounds\\logo.png", "height": 48 },                  // Bild im Panel, mittig
  { "image": "backgrounds\\logo.png", "height": 32, "align": "Left" },  // links bündig
  ...
],
"overlays": [
  { "path": "backgrounds\\logo.png", "position": "BottomLeft", "margin": 40, "height": 80, "opacity": 80 }
]
```

**Im Panel (`image`):**
- `height`: Höhe in Pixeln (Standard 48), die Breite folgt dem Seitenverhältnis. Sie wächst wie alles
  im Panel mit der Windows-Skalierung und mit `panel.screenFraction`; ist das Bild breiter als das
  Panel, wird es im Ganzen verkleinert.
- `align`: `Left`, `Center` (Standard) oder `Right`.
- Das Bild ist immer voll deckend – `panel.opacity` gilt dafür nicht.

**Auf dem Hintergrund (`overlays`):**
- `path`: die Bilddatei. `position` wie beim Panel (`TopLeft` … `BottomRight`, Standard `TopLeft`),
  `margin` = Abstand zum Rand (Standard 40).
- `height`: Höhe in Pixeln, ohne Angabe die Originalgröße. Rand und Höhe gelten bei 100 % und wachsen
  mit der Windows-Skalierung; zu groß für den Bildschirm wird verkleinert.
- `opacity`: Deckkraft 0–100 (Standard 100).
- `monitors`: `All` (jeder Monitor), `Primary` (nur der primäre), `Largest` (nur der größte) oder
  `External` (nicht der eingebaute Bildschirm); ohne Angabe wie `monitors.panel`.
- Overlays liegen unter dem Panel und halten mit `panel.avoidTaskbar` ebenfalls Abstand zur Taskleiste.
  Auf Rechnern, für die eine Rechnergruppe das Panel abschaltet, erscheinen sie nicht.

**Für beide:**
- PNG mit Transparenz, außerdem JPG, BMP und GIF. SVG und WebP liest Windows (GDI+) hier nicht.
- Pfade wie bei `wallpaper.path`: relativ zum Ordner der Konfiguration, UNC oder mit
  Umgebungsvariablen; im Panel auch mit Platzhaltern. Liegt das Bild im Unterordner `backgrounds\`
  neben der Konfiguration, verteilt `update.backgrounds` es mit.
- Fehlt ein Bild oder ist es nicht lesbar, steht eine Warnung im Log; der Rest wird gezeichnet.
- Im Editor: Reiter „Inhalt“, Knopf „+ Bild“ (Höhe, Ausrichtung, Datei wählen), und Reiter
  „Hintergrund“, Abschnitt „Bilder auf dem Hintergrund (Overlays)“. Gewählte Dateien im Ordner der
  Konfiguration oder darunter werden relativ eingetragen.

### Beschriftete Bereiche (`zones`)

Seit 2.30.0 lassen sich auf dem Hintergrund Bereiche mit Titel zeichnen – halbtransparente Flächen,
auf die Benutzer ihre Desktop-Symbole ordnen (rein optisch, die Symbole bleiben, wo sie sind):

```jsonc
"zones": [
  { "title": "Projekte", "position": "TopLeft", "x": 40, "y": 40, "width": 420, "height": 300 },
  { "title": "Werkzeuge", "position": "TopLeft", "x": 40, "y": 370, "width": 420, "height": 220,
    "background": "#2060C040", "borderColor": "#FFFFFF60", "cornerRadius": 16 }
]
```

- `position`: Ecke bzw. Kante wie beim Panel (`TopLeft` … `BottomRight`, Standard `TopLeft`); `x`/`y`
  sind der Abstand von dieser Ecke (bei `TopCenter`, `Center` usw. der Versatz von der Mitte).
- `x`, `y`, `width`, `height` in Pixeln bei 100 % – sie wachsen mit der Windows-Skalierung. Gemessen
  wird im Arbeitsbereich, mit `panel.avoidTaskbar` also neben der Taskleiste.
- `background`: Füllfarbe als `#RRGGBBAA` (Standard `#FFFFFF20`), `cornerRadius` (Standard 12),
  `borderColor` (ohne Angabe kein Rahmen).
- `title` steht oben links im Bereich, fett in der Schrift des Panels; `titleColor` (Standard weiß)
  und `titleSize` (ohne Angabe `font.headerSize`).
- `monitors`: wie bei `overlays`; ohne Angabe wie `monitors.panel`.
- Bereiche liegen unter Overlays und Panel und bleiben auch, wenn das Panel ausgeblendet ist oder eine
  Rechnergruppe es abschaltet. Sie richten sich nicht nach dem Symbolraster von Windows – bei anderer
  Auflösung oder Skalierung liegen die Symbole eventuell nicht mehr genau darin.
- Im Editor: Reiter „Hintergrund“, Abschnitt „Beschriftete Bereiche (Zones)“. Ecken, Rahmen und
  Titelschrift stehen nur in der Datei.

### Pfad des Hintergrundbilds (`wallpaper.path`)

Leer bedeutet: das Wallpaper des jeweiligen Benutzers. Sonst ein Pfad, der auf allen Rechnern gilt –
ein UNC-Share, ein Pfad mit Umgebungsvariablen (`%ProgramData%\Firma\wallpaper.jpg`) oder ein
relativer Pfad. Relative Pfade wie `.\\background.jpg` gelten relativ zum Ordner der
Konfigurationsdatei (bei einer Konfiguration per URL: zum Ordner der exe), nicht zum
Arbeitsverzeichnis. So lassen sich `BGInfo-Reloaded.json` und Bilder gemeinsam in einen beliebigen Ordner
verteilen.

### Hintergrundbild an die Auflösung anpassen (`wallpaper.fit`)

Das Hintergrundbild wird vor dem Beschriften auf die Auflösung des jeweiligen Monitors gebracht.
Wie, bestimmt `fit` – die Werte entsprechen den Windows-Einstellungen:

| `fit` | Windows-Name | Wirkung |
|---|---|---|
| `Fill` (Standard) | Ausfüllen | füllt den Bildschirm, Seitenverhältnis bleibt, Überstand wird mittig abgeschnitten |
| `Fit` | Anpassen | ganzes Bild sichtbar, Seitenverhältnis bleibt, Ränder in `backgroundColor` |
| `Stretch` | Dehnen | füllt den Bildschirm, Bild wird verzerrt, nichts abgeschnitten |
| `Center` | Zentriert | unskaliert in der Mitte, Ränder in `backgroundColor` |
| `Tile` | Nebeneinander | unskaliert gekachelt |
| `None` | – | Bild in Originalgröße beschriften; Windows skaliert Bild und Panel gemeinsam |

Bei allen Werten außer `None` ist das Panel pixelgenau, und mit `"scaleWithDpi": true` wachsen
Schrift und Abstände mit der Windows-Skalierung des Monitors (bei 150 % um den Faktor 1,5). Hat ein
Firmen-Wallpaper ein anderes Seitenverhältnis als der Bildschirm, schneidet `Fill` Logo oder Text am
Rand ab – dann `Fit` mit passender `backgroundColor`, `Stretch` oder ein eigenes Bild je Auflösung
verwenden.

### Eigenes Bild je Auflösung (`wallpaper.resolutionVariants`)

Je Monitor wird zuerst eine Datei mit angehängter Auflösung gesucht, im selben Ordner und mit
derselben Endung. Das ist standardmäßig eingeschaltet (`"resolutionVariants": true`) und lässt sich
mit `false` abschalten:

```
wallpaper.jpg              Ausgangsbild (wallpaper.path bzw. das Wallpaper des Benutzers)
wallpaper_3440x1440.jpg    wird auf einem Monitor mit 3440 x 1440 verwendet
wallpaper_1920x1080.jpg    wird auf einem Monitor mit 1920 x 1080 verwendet
```

Erkannt werden auch `wallpaper-3440x1440.jpg` und `wallpaper3440x1440.jpg`. Gibt es für eine
Auflösung keine Datei, gilt das Ausgangsbild. Das Ausgangsbild selbst darf auch fehlen: Liegen nur
Dateien je Auflösung im Ordner (wie bei den mitgelieferten Demo-Hintergründen in `backgrounds/`),
wird für eine nicht vorhandene Auflösung das am besten passende Bild genommen – das mit dem
ähnlichsten Seitenverhältnis, möglichst nicht kleiner als der Monitor. Maßgeblich ist die echte Auflösung in Pixeln, nicht
die skalierte; welche das ist, zeigt `{resolution}` bzw. das Log (`Rendere Monitor …`). Welches Bild
verwendet wurde, steht ebenfalls im Log.

#### Eigene Zuordnung je Auflösung (`wallpaper.byResolution`)

Für Auflösungen, zu denen es im Ordner kein passendes Bild gibt, lässt sich ein beliebiges Bild
hinterlegen:

```jsonc
"wallpaper": {
  "path": ".\\backgrounds\\Wallpaper.jpg",
  "byResolution": {
    "3440x1440": ".\\backgrounds\\breit.jpg",
    "2560x1600": "\\\\fileserver.example.com\\share\\bginfo\\notebook.jpg"
  }
}
```

Reihenfolge je Monitor: eigene Zuordnung für genau diese Auflösung, dann die Datei mit dieser
Auflösung im Namen, dann das Standardbild, dann die am besten passende andere Fassung.

**Standardbild** ist die in `wallpaper.path` eingetragene Datei – auch wenn sie selbst eine
Auflösung im Namen trägt (`Wallpaper_3840x2160.jpg`); die Fassungen für andere Auflösungen werden
dann trotzdem unter dem Namen ohne Auflösung gesucht (`Wallpaper_BxH.jpg`). Gibt es die
eingetragene Datei nicht, gilt die Datei ohne Auflösung im Namen (`Wallpaper.jpg`), sonst die
Fassung mit 1920x1080 im Namen. Erst wenn es keine davon gibt, wird die am besten passende Fassung
gesucht. Das gilt
bei jedem Lauf – auch wenn `--watch` nach einem Wechsel der Auflösung neu rendert. Fehlt die Datei
einer Zuordnung, gibt es eine Warnung im Log und es geht mit dem nächsten Schritt weiter.

Im Editor (Reiter „Hintergrund“, „Bilder je Auflösung“) zeigt eine Liste das Standardbild mit
seiner tatsächlichen Auflösung, die eigenen Zuordnungen,
die im Ordner gefundenen Fassungen und für jeden angeschlossenen Monitor, welches Bild er bekommt.
Zuordnungen lassen sich dort hinzufügen, ändern und entfernen. Das gewählte Bild wird so
eingetragen, wie es heißt, und steht in der Liste als „Standardbild (die ausgewählte Datei)“.

### Mehrere Monitore (`monitors`)

| Einstellung | Wert | Wirkung |
|---|---|---|
| `mode` | `PerMonitor` (Standard) | je Monitor ein eigenes Bild in dessen Auflösung und Skalierung, inklusive eigenem Bild je Auflösung |
| | `Single` | ein Bild für den primären Monitor; Windows zeigt dasselbe Bild auf allen Monitoren |
| `panel` | `All` (Standard) | Info-Panel auf jedem Monitor |
| | `Primary` | Info-Panel nur einmal, auf dem primären Monitor; die übrigen bekommen nur den Hintergrund |
| | `Largest` | Info-Panel nur auf dem größten Monitor (Pixelfläche; bei Gleichstand der primäre) |
| | `External` | nicht auf dem eingebauten Bildschirm: der primäre, wenn er extern ist, sonst der größte externe; ohne externen Monitor der primäre (für angedockte Notebooks) |
| `layouts` | Liste von Regeln | Profil je Bildschirmanordnung, siehe unten |

Ob ein Bildschirm eingebaut ist, meldet Windows (Anschlussart „intern“ bzw. eingebettetes
DisplayPort). Der Entwicklungsrechner hat nur einen Monitor – echte Mehrmonitor-Anordnungen sind
nicht getestet.

`panel` wirkt nur bei `PerMonitor` – bei `Single` erscheint das eine Bild samt Panel zwangsläufig auf
allen Monitoren. Steht Windows auf „Übergreifend“, wird bei `PerMonitor` auf „Ausfüllen“ umgestellt,
weil sich ein übergreifendes Bild nicht mit Bildern je Monitor verträgt. Ist die dafür nötige
Windows-Schnittstelle nicht verfügbar (z. B. Server Core), wird automatisch wie bei `Single`
gearbeitet; im Log steht dann eine Warnung. Mit `--preview bild.png` entsteht je Monitor eine Datei
(`bild.png` für den primären, `bild_m2.png` usw. für die übrigen).

**Profil je Bildschirmanordnung (`monitors.layouts`, seit 2.30.0):** die erste Regel, deren
Bedingung passt, wählt ein Profil derselben Datei – z. B. ein großes Panel am Arbeitsplatz mit drei
Monitoren und ein kleines unterwegs:

```jsonc
"monitors": {
  "panel": "External",
  "layouts": [
    { "when": "{monitorcount} >= 3", "profile": "Arbeitsplatz" },
    { "when": "{externalmonitors} > 0", "profile": "Angedockt" },
    { "when": "{monitorcount} = 1", "profile": "Standardprofil" }
  ]
}
```

- Bedingungen wie bei `when` einer Zeile; dazu passen `{monitorcount}` (Anzahl der Monitore) und
  `{externalmonitors}` (Anzahl der nicht eingebauten).
- `profile`: ein Profil aus `profiles` dieser Datei, `Standardprofil` (oder `Default profile`) für die Datei ohne Profil.
- Ausgewertet wird nach der Rechnergruppe und genau eine Stufe tief: die Regeln stehen im
  Standardprofil (bzw. im Profil der Gruppe), die des gewählten Profils werden nicht mehr geprüft.
  Bei einer Gruppe mit eigener Datei (`config`) gelten die Regeln und Profile dieser Datei.
- Mit dem Autostart „… reagiert auf Auflösungswechsel“ (`--watch`) gilt das neue Profil gleich nach
  dem An- oder Abdocken, sonst beim nächsten Lauf. Im Log steht, welche Regel gegriffen hat.
- Im Editor: Reiter „Hintergrund“, Abschnitt „Mehrere Monitore“.

Als Hintergrundbild funktionieren JPG, PNG, BMP, GIF und TIFF. WebP wird nicht gelesen – dann
erscheint das Panel auf der einfarbigen Fläche aus `backgroundColor`.

Ist die konfigurierte Schrift nicht installiert, wird automatisch auf Consolas, Segoe UI, Tahoma,
Arial oder Verdana ausgewichen. Backslashes müssen in JSON verdoppelt werden (`\\`).

### Rechnergruppen: wer welche Konfiguration bekommt (`hosts`)

Mit einer zentralen Konfiguration lässt sich steuern, welche Rechner welches Profil bzw. welche
Konfiguration bekommen – und welche gar kein Panel. Dafür gibt es Gruppen, die von oben nach unten
geprüft werden. Die erste Gruppe, auf die ein Rechner passt, entscheidet:

```jsonc
"hosts": {
  "groups": [
    { "name": "Kiosk",      "match": ["KIOSK-*", "10.10.99.0/24"], "mode": "Exclude" },                 // kein Panel
    { "name": "Server",     "match": ["SRV-*", "10.10.20.0/24"], "profile": "Server" },                // Profil dieser Datei
    { "name": "Notebooks",  "matchFile": "\\\\fileserver.example.com\\share\\bginfo\\notebooks.txt",
                            "config": "\\\\fileserver.example.com\\share\\bginfo\\notebook.json" },    // eigene Datei
    { "name": "Verwaltung", "match": ["VW-*"] }                                                        // Standardprofil
  ],
  "onExcluded": "BackgroundOnly"
}
```

| Angabe | Wirkung |
|---|---|
| `name` | frei wählbar, erscheint im Log und im Editor |
| `match` | Rechnernamen und IP-Angaben der Gruppe (siehe unten) |
| `matchFile` | weitere Einträge aus einer Textdatei (Pfad, UNC, URL; relativ zur Konfigurationsdatei), bei jedem Lauf frisch gelesen |
| `profile` | ein Profil aus `profiles` derselben Datei (siehe [Profile](#profile-mehrere-konfigurationen-in-einer-datei-profiles)) |
| `config` | Konfigurationsdatei für diese Rechner (Pfad, UNC, URL; relativ zur Hauptdatei). Sie gilt für die Gruppe vollständig: Inhalt, Aussehen, Hintergrund |
| weder `profile` noch `config` | das Standardprofil – diese Datei ohne Profil (wie früher die Whitelist) |
| `"mode": "Exclude"` | kein Panel (die frühere Blacklist), auch wenn ein Profil oder eine Datei eingetragen ist |
| `"mode": "ThisConfig"` | wie ohne Angabe; der Editor schreibt es bei Profil und Standardprofil dazu, damit Versionen vor 2.19 (sie kennen keine Profile) wenigstens das Standardprofil nehmen |
| `onExcluded` | Was auf Rechnern ohne Panel passiert: `BackgroundOnly` (Standard) setzt den Hintergrund wie konfiguriert, nur ohne Panel – das entfernt auch ein früher gesetztes Panel. `Skip` lässt das Wallpaper völlig unangetastet. |

- Rechner, die in keiner Gruppe stehen, bekommen das Standardprofil.
- Die Reihenfolge entscheidet: steht ein Rechner in zwei Gruppen, gilt die obere. Eine Gruppe mit
  `"mode": "Exclude"` ganz oben wirkt deshalb wie eine Blacklist mit Vorrang.
- Ein `*` als einziger Eintrag passt auf alle Rechner. Als letzte Gruppe mit `"mode": "Exclude"`
  heißt das: alle übrigen Rechner bekommen kein Panel (so wirkte früher eine Whitelist).
- **Dateien vor Version 2.19** (ohne `"configFormat": 2`): dort bedeutete eine Gruppe ohne `config`
  „kein Panel“. Beim Lesen solcher Dateien bleibt das so – die Gruppen werden als
  `"mode": "Exclude"` behandelt und beim nächsten Speichern so geschrieben.
- In der Datei einer Gruppe werden `groups` nicht ausgewertet – die Zuordnung trifft allein die
  Hauptdatei, es gibt keine Verschachtelung.
- Ist die Datei einer Gruppe nicht erreichbar, gilt die zuletzt gelesene Fassung aus dem lokalen
  Cache; gibt es noch keinen, bleibt es mit einer Warnung im Log bei der Hauptkonfiguration.

Ein Eintrag in `match` oder in der Listendatei ist entweder ein Rechnername oder eine IP-Angabe:

| Eintrag | Beispiel | Geprüft gegen |
|---|---|---|
| Name, auch mit `*` (beliebig viele Zeichen) und `?` (genau ein Zeichen), an jeder Stelle und auch mehrfach | `SRV-*`, `PC-0??`, `*-ts-*`, `mh-??-xama`, `*xama*`, `*.dmz.firma.local` | Rechnername und voll qualifizierter Name; Groß- und Kleinschreibung spielt keine Rolle (`*-TS-*` passt auch auf `mh-ts-01`) |
| einzelne IP-Adresse | `10.10.1.5` | alle IPv4-Adressen der aktiven Netzwerkadapter |
| Netz | `10.10.0.0/16` | ebenso |
| Bereich | `10.10.1.10-10.10.1.50`, kurz `10.10.1.10-50` | ebenso |

Hat ein Rechner mehrere Adressen, genügt ein Treffer. Unterstützt wird IPv4. Ein Namensmuster wird
zusätzlich gegen die Adressen als Text geprüft, `10.10.*` funktioniert also auch.

**Im Editor (Reiter „Rechner“):** eine Tabelle zeigt die Gruppen mit Einträgen und Wirkung. Gruppen
lassen sich hinzufügen, ändern, entfernen und in der Reihenfolge verschieben. Als Wirkung gibt es
„Profil aus dieser Datei“ (ein neuer Name legt das Profil an), „Standardprofil“, „Eigene
Konfigurationsdatei“ und „Kein Panel“. „Profil / Datei der Gruppe öffnen“ wählt das Profil der
Gruppe zum Bearbeiten bzw. öffnet ihre Datei und legt sie, wenn es sie noch nicht gibt, als Kopie
der geöffneten Konfiguration an. „Datei als Profil übernehmen…“ holt die Datei der markierten Gruppe
als Profil in die geöffnete Datei und stellt die Gruppe von der Datei auf das Profil um (siehe
[Profile](#profile-mehrere-konfigurationen-in-einer-datei-profiles)). Darunter listet „Profile
dieser Datei“ alle Profile mit ihren Abweichungen und den Gruppen, die sie bekommen; dort lassen
sie sich bearbeiten, anlegen, umbenennen und löschen. Im Dialog einer Gruppe gibt es „Importieren…“ und „Exportieren…“ für
die Einträge: eine Textdatei mit einem Eintrag je Zeile (auch durch Komma oder Semikolon getrennt);
Leerzeilen und Zeilen, die mit `#` oder `//` beginnen, werden übergangen, Doppelte entfernt. Unter
der Tabelle steht, in welche Gruppe der eigene Rechner fällt.

**Rechner prüfen (Simulator):** unter „Rechner prüfen“ einen Rechnernamen (kurz oder voll
qualifiziert) und/oder IPv4-Adressen eingeben und „Prüfen“ (oder Enter) drücken. Der Editor sagt,
in welche Gruppe dieser Rechner fiele (mit dem Eintrag, der gepasst hat), welches Profil bzw.
welche Datei er bekäme oder ob er kein Panel bekommt – Listendateien (`matchFile`) eingeschlossen.
Passt er auch auf spätere Gruppen, steht das dabei (dort wirkt es nicht). Der Link darunter wählt
das Profil dieses Rechners zum Bearbeiten.

**Listendatei (`matchFile`):** dieselbe Form wie beim Import. Es gilt die Summe aus `match` und
Datei. Ist die Datei nicht erreichbar, gilt die zuletzt gelesene Fassung aus einem lokalen Cache
(`%LOCALAPPDATA%\BGInfo-Reloaded\hosts.….cache.txt`); gibt es noch keinen, fehlen ihre Einträge, und
im Log steht eine Warnung. Eine eigene Datei lohnt sich, wenn die Liste oft geändert oder von
anderen Personen gepflegt wird als die Konfiguration.

**Früheres Format:** bis Version 2.14 gab es getrennte Listen `include`/`exclude` (samt
`includeFile`/`excludeFile`). Solche Dateien werden weiter gelesen: aus der Blacklist wird die
Gruppe „Blacklist“ ganz oben (`"mode": "Exclude"`), aus der Whitelist die Gruppe „Whitelist“ mit
`"mode": "ThisConfig"`, gefolgt von „Alle anderen“ ohne Panel. Beim Speichern im Editor stehen danach nur noch Gruppen in
der Datei.

Ob und warum ein Rechner kein Panel bekommt oder welche Gruppendatei gilt, steht in der Ausgabe und
im Log (`Info-Panel auf diesem Rechner abgeschaltet: …`, `Gruppe „…“ (passt auf …): verwende …`).
Bei `Skip` bleibt ein früher gesetztes Panel stehen, bis das Wallpaper anderweitig geändert wird.

### Profile: mehrere Konfigurationen in einer Datei (`profiles`)

Statt für jede Gruppe eine eigene Datei zu pflegen, können die Varianten als Profile in derselben
`BGInfo-Reloaded.json` stehen. Alles außerhalb von `profiles` ist das **Standardprofil**; ein Profil
enthält nur, **was davon abweicht**. Ändert sich das Standardprofil, ziehen alle Profile mit, soweit
sie den Wert nicht selbst festlegen.

```jsonc
{
  "configFormat": 2,
  "panel": { "position": "TopRight" },
  "fields": { "abteilung": "IT" },
  "items": [ { "label": "Rechner", "value": "{hostname}" }, { "label": "Abteilung", "value": "{abteilung}" } ],
  "hosts": {
    "groups": [ { "name": "Server", "match": ["SRV-*"], "profile": "Server" } ]
  },
  "profiles": {
    "Server": {
      "panel": { "position": "BottomLeft" },            // nur dieser Wert weicht ab, der Rest von "panel" bleibt
      "fields": { "abteilung": "Rechenzentrum" },       // je Feld
      "items": [                                         // Listen werden ganz ersetzt
        { "label": "Server", "value": "{hostname}" },
        { "label": "OS", "value": "{os}" }
      ]
    }
  }
}
```

- Blöcke wie `panel`, `colors`, `font`, `wallpaper`, `format`, `border` werden **Wert für Wert**
  überlagert, `fields` **je Feld**. Listen wie `items` und alle übrigen Werte ersetzt das Profil als
  Ganzes. `null` nimmt einen Wert des Standardprofils heraus (z. B. `"include": null`).
- **Gemeinsame Zeilen:** Zeilen des Standardprofils mit `"allProfiles": "Top"` bzw. `"Bottom"` stehen
  auch in jedem Profil mit eigenen Zeilen – davor bzw. danach, in ihrer Reihenfolge (z. B. der
  Rechnername oben, Boot und Laufzeit unten). Im Standardprofil selbst bleiben sie, wo sie stehen.
  Im Editor: Zeilen markieren, Rechtsklick → „Für alle Profile: oben“ / „unten“ (ein Blockanfang
  nimmt seinen Block mit). In einem Profil erscheinen sie grau mit „[aus dem Standardprofil]“ und
  lassen sich nur im Standardprofil ändern.
- **Eigene Felder des Standardprofils gelten in jedem Profil.** Ein Profil kann ihren Wert ändern
  und eigene Felder hinzufügen, aber keines entfernen. Im Editor stehen sie in der Feldtabelle des
  Profils grau mit der Herkunft „Standardprofil“; wer den Wert ändert, legt eine Abweichung im
  Profil an („Profil (ändert Standard)“). Löschen lassen sie sich nur im Standardprofil.
- `hosts` und `profiles` gelten nur für die ganze Datei und werden in einem Profil übergangen.
- Welcher Rechner welches Profil bekommt, steht in den Gruppen (`"profile": "Name"`, Groß- und
  Kleinschreibung egal). Gibt es das Profil nicht, steht eine Warnung im Log, und es gilt das
  Standardprofil.
- `configFormat` schreibt das Programm selbst; es zeigt, dass die Datei schon die Bedeutung ab
  Version 2.19 hat (Gruppe ohne Angabe = Standardprofil).
- Ältere Programmversionen kennen keine Profile. Damit ein Rechner, der noch nicht aktualisiert ist,
  nicht ohne Panel bleibt, schreibt der Editor in Gruppen mit Profil `"mode": "ThisConfig"` – eine
  ältere Version zeigt dort das Standardprofil.

**Im Editor:** oben in der Leiste „Profil“ wählen, welches bearbeitet wird; alle Reiter zeigen dann
dieses Profil, und die Vorschau rendert es. Gespeichert werden nur die Abweichungen. Eine blaue
Zeile unter der Leiste nennt sie; „Abweichungen anzeigen…“ listet jede Einstellung mit dem Wert im
Standardprofil und im Profil (auf Wunsch auch alle übrigen, die aus dem Standardprofil kommen), und
„Markierte: Standardprofil verwenden“ nimmt sie aus dem Profil heraus – sie folgen dann wieder dem
Standardprofil. „Alles wie im Standardprofil“ verwirft alle Abweichungen. Steht der eigene Rechner
in einer Gruppe mit einem anderen Profil als dem bearbeiteten, sagt das die orange Zeile unten; ein
Klick darauf wählt das Profil dieses Rechners. Welches Profil er bekommt, steht außerdem immer in
der Fußzeile („Rechner: … → Profil …“).

**Profil kopieren:** „Profile“ → „Profil kopieren…“ kopiert das gewählte Profil; im Reiter „Rechner“
unter „Profile dieser Datei“ kopiert der Knopf „Kopieren…“ (oder Rechtsklick → „Kopieren…“) das
markierte. Die Kopie bekommt alle Abweichungen des Originals und einen neuen Namen (Vorschlag
„<Name> (Kopie)“); die Gruppen bleiben beim Original – die Kopie danach einer Gruppe zuordnen. Eine
Kopie des Standardprofils ist ein neues Profil ohne Abweichungen.

**Profile vergleichen:** „Profile“ → „Profile vergleichen…“ (oder „Vergleichen…“ unter „Profile
dieser Datei“) stellt zwei beliebige Profile A und B nebeneinander – auch das Standardprofil –, je
Einstellung mit dem Wert, der im jeweiligen Profil gilt. Angehakte Einstellungen übernimmt
„Markierte: A → B übernehmen“ bzw. „B → A“; das Zielprofil speichert danach wieder nur seine
Abweichungen (ein Wert, der dem Standardprofil entspricht, fällt dort heraus). Übernehmen ins
Standardprofil fragt vorher, weil es für alle Profile gilt, die den Wert nicht selbst festlegen.

**Bisherige Dateien zusammenführen:** im Reiter „Rechner“ die Gruppe markieren und „Datei als Profil
übernehmen…“ wählen (Name = Name der Gruppe) – oder über „Profile“ → „Konfigurationsdateien als
Profile übernehmen…“ eine oder mehrere Dateien auf einmal (Name = Dateiname, ohne
`BGInfo-Reloaded-`/`BGInfo-` davor). Vorher fragt der Editor, **welche Bereiche** übernommen werden:
Zeilen des Panels, eigene Felder, Aussehen (Panel, Schrift, Farben, Rahmen), Datums- und
Zahlenformat, Hintergrund und Monitore, zentrale Datei, Update-Einstellungen, Version und
Beschreibung – jeweils mit der Zahl der Werte, die vom Standardprofil abweichen. Nicht angehakte
Bereiche kommen im Profil aus dem Standardprofil. Darunter stehen die **eigenen Felder** der Datei,
die es im Standardprofil noch nicht (oder mit anderem Wert) gibt: angehakte wandern samt Bezeichnung
ins Standardprofil und gelten dann für alle Profile. Neue Felder sind vorausgewählt; ein Feld mit
anderem Wert ändert ihn im Standardprofil für alle Profile, die ihn nicht selbst festlegen, und ist
deshalb nicht vorausgewählt. Gespeichert werden nur ihre Abweichungen vom Standardprofil;
relative Pfade (Hintergrundbild, `include`, Update-Ordner) werden auf den Ordner der geöffneten
Datei umgeschrieben. Gruppen, deren `config` auf eine der Dateien zeigte, verweisen danach auf das
Profil. Die Dateien selbst bleiben unverändert und können gelöscht werden, sobald alles passt.

### Zeilen (`items`)

| Eintrag | Ergebnis |
|---|---|
| `{ "section": "TEXT" }` | Überschrift |
| `{ "spacer": true }` | Leerraum |
| `{ "separator": true }` | Trennstrich: Leerraum mit einer Linie in der Mitte über die Breite des Panels – Farbe `colors.separator` (Standard `#FFFFFF60`), Stärke `panel.separatorWidth` (Pixel, Standard 1, wird wie das Panel skaliert). Im Editor „+ Trennstrich“ oder bei einem Leerraum „Als Trennstrich zeichnen“; Farbe und Stärke im Reiter „Aussehen“ |
| `{ "label": "…", "value": "…" }` | normale Zeile |
| `{ "label": "…", "value": "…", "hideIfEmpty": true }` | Zeile entfällt, wenn der Wert leer oder `n/a` ist |
| `{ "drives": true }` | eine Zeile je Festplatte |
| `{ "drives": true, "label": "…", "value": "…" }` | Laufwerkszeilen mit eigenem Text |
| `{ "qr": "…", "label": "…" }` | QR-Code, zentriert, Beschriftung darüber – siehe „QR-Code im Panel“ |
| `{ "image": "logo.png", "height": 48 }` | Bild im Panel, z. B. ein Logo – siehe „Logo und Bilder“ |
| `{ "includeItems": true }` | die Zeilen der per `include` eingebundenen zentralen Datei |
| `{ "block": "Name", "when": "…" }` … `{ "endBlock": true }` | Block: der Inhalt dazwischen erscheint nur, wenn der Filter des Blockanfangs zutrifft |

Jeder Eintrag kann zusätzlich Filter tragen (`onlyOn`, `notOn`, `when`) – siehe „Zeilen filtern“.

In Laufwerkszeilen gibt es zusätzlich `{drive}` (z. B. `C:`), `{volume}` (Datenträgername),
`{used}`, `{total}`, `{free}` (jeweils GB) und `{percent}` (belegt in Prozent).

### Platzhalter

Platzhalter funktionieren in `section`, `label`, `value`, `qr` und `image` und lassen sich mit freiem Text mischen,
z. B. `"{os} {displayversion} (Build {build})"`.

Die vollständige, immer aktuelle Liste mit den Werten des jeweiligen Rechners liefert:

```
BGInfo-Reloaded.exe --list-tags
BGInfo-Reloaded.exe --list-tags wmi:Win32_ComputerSystem
BGInfo-Reloaded.exe --list-tags "reg:HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion"
```

Ohne Angabe werden die eingebauten Platzhalter, die Laufwerks-Platzhalter, die generischen Quellen
und alle Umgebungsvariablen ausgegeben. Mit `wmi:<Klasse>` bzw. `reg:<Schlüssel>` erscheint jede
Eigenschaft bzw. jeder Wert als fertiger Platzhalter zum Kopieren in die `BGInfo-Reloaded.json`. Die Ausgabe
enthält alle Umgebungsvariablen im Klartext – nicht ungeprüft weitergeben, falls dort Zugangsdaten
stehen.

**Eingebaut**

| Platzhalter | Inhalt |
|---|---|
| `{hostname}`, `{fqdn}` | Rechnername, voll qualifizierter Name |
| `{user}`, `{username}`, `{domain}` | `DOMÄNE\Benutzer`, nur Benutzer, nur Domäne |
| `{machinedomain}`, `{logonserver}` | Domäne bzw. Arbeitsgruppe des Rechners, Anmeldeserver |
| `{systemtype}` | Rolle des Rechners: Workstation, Server oder Domänencontroller (englisch Domain controller) |
| `{ipv4}`, `{ipv6}` | erste IPv4- bzw. IPv6-Adresse eines aktiven Netzwerkadapters |
| `{subnet}` | Subnetzmaske zur IPv4-Adresse (z. B. `255.255.255.0`) |
| `{mac}`, `{gateway}`, `{dns}`, `{dhcp}` | MAC-Adresse, Standardgateway, DNS-Server, DHCP-Server |
| `{nic}`, `{netspeed}`, `{nettype}` | Name, Geschwindigkeit und Art (Ethernet/WLAN, englisch Wi-Fi) des aktiven Netzwerkadapters |
| `{os}`, `{osversion}`, `{displayversion}`, `{build}`, `{arch}` | Windows-Name, Version, Release (z. B. `24H2`), Build, Architektur |
| `{boot}`, `{uptime}` | letzter Systemstart, Laufzeit seitdem |
| `{timezone}` | Zeitzone |
| `{resolution}`, `{scaling}` | Auflösung und Windows-Skalierung des primären Monitors |
| `{cpu}`, `{cores}` | Prozessorname, logische Kerne |
| `{ram}`, `{ramfree}`, `{ramspeed}` | Arbeitsspeicher, davon frei, Takt |
| `{bios}`, `{serial}` | BIOS-Version, Seriennummer |
| `{manufacturer}`, `{model}` | Hersteller, Modell |
| `{allips}` | alle IPv4-Adressen der aktiven Adapter |
| `{adsite}`, `{ou}` | Active-Directory-Standort und OU-Pfad des Rechners (z. B. `Berlin/Clients`) |
| `{session}`, `{rdpclient}` | Art der Sitzung (Konsole/RDP, englisch Console), Name des RDP-Clients |
| `{language}`, `{installdate}` | Anzeigesprache und Installationsdatum von Windows |
| `{lastupdate}`, `{pendingreboot}` | zuletzt installiertes Windows-Update mit KB-Nummer; steht ein Neustart aus (`true`/`false`) |
| `{lastupdatedays}` | Tage seit dem zuletzt installierten Update, als Zahl (für `when`/`colorWhen`, z. B. `{lastupdatedays} > 30`) |
| `{lastbsod}` | Zeitpunkt des letzten Bluescreens laut Ereignisprotokoll (Event 1001, BugCheck); leer, wenn keiner – siehe „Ereignisprotokoll“ |
| `{unexpectedshutdowns}` | Anzahl unerwarteter Abschaltungen der letzten 7 Tage (Kernel-Power 41), als Zahl |
| `{secureboot}`, `{antivirus}` | Secure Boot (`true`/`false`), registrierter Virenschutz (nur Client-Windows) |
| `{bitlocker}` | BitLocker auf dem Systemlaufwerk: `true` (geschützt), `false`, `Verschlüsselung`, `Entschlüsselung` oder `Angehalten` (englisch `Encrypting`, `Decrypting`, `Suspended`) |
| `{tpm}` | Version des TPM (`2.0`, `1.2`), `false` ohne TPM |
| `{defender}`, `{defendersig}` | Microsoft Defender aktiv mit Echtzeitschutz (`true`/`false`); Alter der Virensignaturen in Tagen, als Zahl (z. B. `{defendersig} > 3` in `colorWhen`) |
| `{activation}` | Windows aktiviert: `true`, `false` oder `Kulanzzeit` (englisch `Grace`) |
| `{joinstate}`, `{mdm}` | Beitritt: `Hybrid`, `Entra`, `Domäne` oder `Arbeitsgruppe` (englisch `Domain`, `Workgroup`); in einer MDM-Verwaltung wie Intune eingeschrieben (`true`/`false`) |
| `{wifi}`, `{wifisignal}` | Name (SSID) des verbundenen WLANs und Signalstärke in Prozent; leer ohne WLAN-Verbindung |
| `{vpn}` | Name der aktiven VPN-Verbindung (Einwahl oder Adapter von AnyConnect, GlobalProtect, FortiClient, WireGuard …); leer ohne VPN |
| `{proxy}` | Proxy des Benutzers: Adresse des Konfigurationsskripts (PAC) oder Proxyserver; leer ohne Proxy |
| `{pwdexpires}`, `{pwddays}` | Ablaufdatum des Domänenkennworts des angemeldeten Benutzers und verbleibende Tage (Zahl); `nie` (englisch `never`), wenn es nicht abläuft; `n/a` ohne Domäne oder Verbindung zum Domänencontroller |
| `{certexpiry}`, `{certdays}` | Ablaufdatum des Rechnerzertifikats (Client-Authentifizierung im Speicher des Computers) und verbleibende Tage; leer ohne Zertifikat – mit Filter siehe unten |
| `{virtual}`, `{chassis}` | virtuelle Maschine (`true (VMware)`/`false`), Bauform (Desktop, Notebook, Tablet, Server, Sonstige – englisch Other) |
| `{assettag}`, `{uuid}`, `{biosdate}` | Asset-Tag, UUID und BIOS-Datum |
| `{gpu}`, `{disk}` | Grafikkarte, physische Datenträger mit Größe |
| `{rampercent}`, `{battery}` | belegter Arbeitsspeicher und Akkustand in Prozent |
| `{monitors}` | Anzahl und Auflösung aller Monitore |
| `{monitorcount}`, `{externalmonitors}` | Anzahl der Monitore bzw. der nicht eingebauten, als Zahl (für `monitors.layouts`) |
| `{now}` | aktuelles Datum und Uhrzeit |
| `{appversion}` | Version von BGInfo-Reloaded |
| `{configversion}` | Version der Konfigurationsdatei – der Wert von `"version"` ganz oben in der Datei |
| `{profile}` | das Profil, das auf diesem Rechner gilt (siehe [Profile](#profile-mehrere-konfigurationen-in-einer-datei-profiles)), sonst `Standardprofil` (englisch `Default profile`); im Editor das gerade bearbeitete |

**Generisch – zum Erweitern ohne Neubau**

| Platzhalter | Beispiel |
|---|---|
| `{env:NAME}` | `{env:LOGONSERVER}` |
| `{reg:HIVE\Pfad\Wertname}` | `{reg:HKLM\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\RegisteredOwner}` |
| `{wmi:Klasse.Eigenschaft}` | `{wmi:Win32_TimeZone.Caption}` |
| `{wmi:Klasse.Eigenschaft where Bedingung}` | `{wmi:Win32_NetworkAdapterConfiguration.DNSServerSearchOrder where IPEnabled=true}` |
| `{wmi:SELECT … FROM …}` | `{wmi:SELECT Caption FROM Win32_OperatingSystem}` – ganze WQL-Abfrage wie im Feld WMI Query von BGInfo; es zählt die erste Eigenschaft mit Wert |
| `{filever:Pfad}` | `{filever:%WINDIR%\\explorer.exe}` – Dateiversion |
| `{filetime:Pfad}` | `{filetime:%ProgramData%\\Firma\\asset.txt}` – Änderungsdatum der Datei |
| `{file:Pfad}` | `{file:%ProgramData%\\Firma\\asset.txt}` – erste nicht-leere Zeile der Datei; ein Pfad mit Leerzeichen darf in Anführungszeichen stehen (`{file:"C:\\Mit Leerzeichen\\x.txt"}`), gilt auch für `filever` und `filetime` |
| `{now:Format}` | `{now:dd.MM.yyyy HH:mm}` |
| `{unexpectedshutdowns:Zeitraum}` | `{unexpectedshutdowns:30d}` – unerwartete Abschaltungen im Zeitraum (`30m`, `24h`, `7d`) |
| `{eventcount:Protokoll,Stufe,Zeitraum}` | `{eventcount:System,Error,24h}` – Anzahl Ereignisse; Stufe `Critical`, `Error`, `Warning`, `Information`, `Verbose` (auch deutsch) oder `*` für alle |
| `{lastevent:Protokoll,ID}` | `{lastevent:Application,1000}` – Zeitpunkt und Quelle des letzten Ereignisses mit dieser ID, z. B. `2026-12-20 14:03 (Application Error: outlook.exe)`; leer, wenn keins |
| `{certexpiry:Filter}`, `{certdays:Filter}` | `{certdays:WLAN}` – Ablaufdatum bzw. verbleibende Tage des Zertifikats im Speicher des Computers, dessen Antragsteller, Aussteller, Anzeigename oder Vorlage den Text enthält |
| `{http:URL\|$.pfad}` | `{http:https://cmdb.firma.local/api/pc/{hostname}\|$.owner.name}` – Wert aus einer HTTP-Antwort, siehe unten |

**Werte aus dem Netz (`{http:…}`, seit 2.30.0):** ruft die Adresse ab und setzt einen Wert der
Antwort ein – ohne `|` die erste nicht-leere Zeile, mit `|$.pfad` ein Feld aus JSON:

| Pfad | Bedeutung |
|---|---|
| `$` | die ganze Antwort |
| `$.owner.name` | Feld `name` im Objekt `owner` |
| `$.rooms[0].number` | erstes Element einer Liste |
| `$['mit punkt']` | Feldname mit Sonderzeichen |

- Platzhalter in der Adresse werden URL-kodiert eingesetzt (`{hostname}`, `{serial}` …). `http://`
  und `https://` sind erlaubt; je Lauf wird jede Adresse nur einmal abgerufen, auch wenn mehrere
  Zeilen verschiedene Felder daraus lesen.
- Text erscheint ohne Anführungszeichen, Zahlen und `true`/`false` wie geschrieben, Objekte und
  Listen als JSON; fehlt das Feld, steht `n/a` da.
- Ist die Quelle nicht erreichbar (Zeitlimit `http.timeoutSeconds`, Standard 10 s, Fehlerstatus,
  oder eine HTML-Seite wie die Anmeldeseite eines WLANs), gilt der zuletzt gelesene Wert – zeitlich
  unbegrenzt, je Benutzer in `%LOCALAPPDATA%\BGInfo-Reloaded\http-cache.json`. Gab es noch keinen,
  steht `n/a` da.
- Die Windows-Anmeldung (Kerberos/NTLM) geht nur an Hosts aus `http.windowsAuth`, z. B.
  `"http": { "windowsAuth": [ "cmdb.firma.local", "*.firma.local" ] }`; an alle anderen nie. Mit
  Anmeldung folgt der Abruf keiner Weiterleitung.
- Ein Abfrageteil der Adresse (`?token=…`) erscheint nicht im Log. Zugangsdaten gehören trotzdem
  nicht in eine Konfiguration, die alle Benutzer lesen.

**Ereignisprotokoll** (seit 2.29.0): `{lastbsod}`, `{unexpectedshutdowns}`, `{eventcount:…}` und
`{lastevent:…}` lesen das Windows-Ereignisprotokoll – nur lesend, je Abfrage höchstens 15 Sekunden.
Ohne Leserecht (das Protokoll `Security` z. B. nur für Administratoren), bei einem unbekannten Protokoll
oder falscher Schreibweise steht `n/a` da. Zusammen mit `colorWhen` werden instabile Geräte sichtbar:

```json
{ "label": "Abstürze (7 Tage)", "value": "{unexpectedshutdowns}", "colorWhen": [ { "when": "{unexpectedshutdowns} > 0", "color": "#FF5050" } ] },
{ "label": "Letzter Bluescreen", "value": "{lastbsod}", "hideIfEmpty": true }
```

`{lastevent}` nimmt jede Quelle mit dieser ID – im Protokoll `Application` schreibt z. B. auch
„.NET Runtime“ Ereignisse mit der ID 1000. Kürzen geht hier mit einer weiteren Zahl:
`{lastevent:Application,1000,30}`. `{lastbsod}` und `{unexpectedshutdowns}` stehen auch im
Inventar-Bericht.

**Sicherheit und Zustand** (seit 2.34.0): `{bitlocker}`, `{tpm}`, `{defender}`, `{defendersig}`,
`{activation}`, `{joinstate}`, `{mdm}`, `{wifi}`, `{wifisignal}`, `{vpn}`, `{proxy}`, `{pwdexpires}`,
`{pwddays}`, `{certexpiry}` und `{certdays}` (Tabelle oben). Ein Beispiel mit Warnfarben:

```json
{ "label": "BitLocker", "value": "{bitlocker}", "colorWhen": [ { "when": "{bitlocker} != true", "color": "#FF5050" } ] },
{ "label": "Kennwort läuft ab", "value": "{pwdexpires} ({pwddays} Tage)", "colorWhen": [ { "when": "{pwddays} < 7", "color": "#FFB000" } ] },
{ "label": "WLAN", "value": "{wifi} ({wifisignal} %)", "hideIfEmpty": true }
```

- `{certexpiry:Filter}` und `{certdays:Filter}` nehmen statt des Rechnerzertifikats das gültige
  Zertifikat mit privatem Schlüssel im Speicher des Computers, dessen Antragsteller, Aussteller,
  Anzeigename oder Vorlage den Filtertext enthält, z. B. `{certdays:WLAN-Zertifikat}`. Bei
  mehreren Treffern zählt das, das am längsten gilt.
- `{pwdexpires}` fragt den Domänencontroller (höchstens 15 Sekunden, Ergebnis 5 Minuten gemerkt);
  offline steht `n/a` da. Im Terminalserver-Modus sind Kennwort und Proxy Werte des Benutzers, alle
  anderen gelten für den Rechner.
- `{bitlocker}` und `{tpm}` lesen ohne Administratorrechte, was Windows dem Benutzer zeigt; bei einem
  als Administrator oder SYSTEM laufenden Aufruf kommen die Werte direkt aus WMI.

**Kürzen** – funktioniert mit jedem Platzhalter, auch mit eigenen Feldern:

| Schreibweise | Ergebnis |
|---|---|
| `{cpu,20}` | höchstens die ersten 20 Zeichen |
| `{cpu,20...}` | höchstens 20 Zeichen, bei Kürzung mit `…` am Ende |
| `{serial,-8}` | nur die letzten 8 Zeichen (`{serial,-8...}` mit `…` vorn) |

Kürzere Werte und `n/a` bleiben unverändert.

Hinweise:

- Registry-Hives: `HKLM`, `HKCU`, `HKCR`, `HKU`. Das letzte Segment ist der Wertname.
- Liefert WMI mehrere Werte, werden sie mit Komma verbunden; bei mehreren Treffern zählt der erste.
- Nicht ermittelbare Werte ergeben `n/a`, der Lauf bricht nicht ab.
- Unbekannte Platzhalter bleiben wörtlich stehen – so fallen Tippfehler auf dem Wallpaper auf.

### Eigene Felder (`fields`)

Eine WMI-Abfrage (oder jede andere Quelle) steht normalerweise direkt im `value` einer Zeile. Soll
sie mehrfach benutzt werden, bekommt sie unter `fields` einen Namen und ist dann überall als
`{name}` verfügbar – das Gegenstück zu den „Custom“-Feldern von BGInfo:

```json
"fields": {
  "modell": "{wmi:SELECT Model FROM Win32_ComputerSystem}",
  "betriebssystem": "{os} {displayversion} (Build {build})"
},
"items": [
  { "label": "Modell", "value": "{modell}" },
  { "label": "System", "value": "{betriebssystem}" }
]
```

- Eine Definition darf Platzhalter, andere eigene Felder und freien Text enthalten.
- Eigene Felder haben Vorrang vor eingebauten Namen. Innerhalb der eigenen Definition meint
  derselbe Name wieder den eingebauten Wert: `"ipv4": "{ipv4} / {subnet}"` erweitert `{ipv4}`.
- `BGInfo-Reloaded.exe --list-tags [--config datei]` zeigt die eigenen Felder mit ihren Werten.
- **Bezeichnung:** ein Feld kann eine Bezeichnung tragen – sie erscheint im Editor als „Bedeutung“
  in der Platzhalterliste und wird zur Bezeichnung einer Zeile, die per Doppelklick oder Ziehen
  entsteht. Dann steht das Feld so in der Datei (die Kurzform ohne Bezeichnung bleibt gültig):
  `"modell": { "value": "{wmi:SELECT Model FROM Win32_ComputerSystem}", "label": "Modell" }`
- **Kopieren:** im Reiter „Datei und Felder“ kopiert Strg+C die markierten Felder (Name, Value,
  Bezeichnung) als Text; Strg+V fügt sie in der Feldtabelle eines anderen Editorfensters ein.
  Gibt es ein Feld schon, fragt der Editor, ob ersetzt oder übersprungen werden soll.

### Zentrale Datei einbinden (`include`)

```json
"include": "\\\\fileserver.example.com\\share\\BGInfo-Reloaded.central.json"
```

Die genannte Datei (lokaler Pfad, UNC oder http(s)-URL; relativ zum Ordner der Konfigurationsdatei)
liefert gemeinsam genutzte `fields` und `items` – Vorlage: `BGInfo-Reloaded.central.sample.json`.

- Ihre **Felder** gelten zusätzlich zu den eigenen; bei gleichem Namen gewinnt die eigene Definition.
- Ihre **Zeilen** erscheinen dort, wo in den eigenen `items` der Eintrag `{ "includeItems": true }`
  steht (auch mehrfach oder gar nicht – dann werden nur die Felder genutzt).
- Alles andere (Aussehen, Hintergrund, `hosts`) bleibt Sache der einbindenden Datei. Soll die ganze
  Konfiguration zentral liegen, weiterhin `--config` verwenden (siehe „Zentrale Verteilung“).
- Die Datei wird bei jedem Lauf gelesen und nach
  `%LOCALAPPDATA%\BGInfo-Reloaded\include.<Kennung>.cache.json` zwischengespeichert (je Quelle eine Datei). Ist sie nicht erreichbar,
  gilt der Cache; das Log nennt, was verwendet wurde.

### Zeilen filtern (`onlyOn`, `notOn`, `when`)

Jeder Eintrag in `items` – auch Überschrift, Leerraum, Laufwerke und `includeItems` – kann Filter
tragen. Sind mehrere angegeben, müssen alle zutreffen.

| Filter | Bedeutung |
|---|---|
| `"onlyOn": ["SRV-*", "*-DC??"]` | nur auf Rechnern, deren Name (oder FQDN) auf eines der Muster passt |
| `"notOn": ["KIOSK-*"]` | nicht auf passenden Rechnern |
| `"when": "{systemtype} = Server"` | nur wenn der Vergleich zutrifft; rechts sind `*` und `?` erlaubt, Groß-/Kleinschreibung ist egal |
| `"when": "{env:STANDORT} != Berlin"` | nur wenn der Wert nicht passt |
| `"when": "{env:STANDORT}"` | ohne Vergleich: nur wenn der Text einen Wert liefert (nicht leer, nicht `n/a`) |
| `"when": "{rampercent} > 85"` | Zahlenvergleich mit `>`, `>=`, `<`, `<=` (seit 2.26.0): je Seite zählt die erste Zahl im Text (`45 %` = 45, Komma oder Punkt); steht auf einer Seite keine Zahl (z. B. `n/a`), trifft die Bedingung nicht zu |

Der Vergleichsoperator wird nur außerhalb von `{…}` gesucht; der erste gilt.

**Blöcke** fassen mehrere Einträge unter einer Bedingung zusammen – z. B. Zeilen, die nur auf echter
Hardware sinnvoll sind:

```json
{ "block": "Blech", "when": "{virtual} = false" },
  { "label": "Bauform", "value": "{chassis}" },
  { "label": "BIOS-Datum", "value": "{biosdate}" },
{ "endBlock": true },
{ "block": "Nur VMs", "when": "{virtual} = true*" },
  { "label": "Hypervisor", "value": "{virtual}" },
{ "endBlock": true }
```

Der Text hinter `"block"` ist nur ein Name zur Orientierung. Am Blockanfang gelten dieselben Filter
wie an jeder Zeile (`onlyOn`, `notOn`, `when`); Blöcke dürfen verschachtelt werden, und Zeilen im
Block können zusätzlich eigene Filter tragen.

So kann eine einzige zentrale Datei Zeilen enthalten, die nur auf Servern, nur an einem Standort
oder nur auf bestimmten Rechnern erscheinen. Die Gruppen unter `hosts` schalten dagegen das
ganze Panel ab oder weisen eine ganz andere Konfigurationsdatei zu.

### Konfiguration testen

```
BGInfo-Reloaded.exe --config meine.json --preview vorschau.png
```

Gibt alle Zeilen mit ihren aufgelösten Werten aus und speichert das Bild, ohne das Wallpaper zu
ändern. Eine fehlerhafte Datei (JSON-Syntax, unbekannte Position, ungültige Farbe) führt zu einer
klaren Fehlermeldung und Exit-Code `1`.

## Verteilung: welcher Weg wofür

Das Programm besteht aus einer einzigen `BGInfo-Reloaded.exe` ohne Installation; dazu kommen die
Konfiguration (`BGInfo-Reloaded.json`) und gegebenenfalls Hintergrundbilder. Der Editor ist nur für Admins
und wird nicht verteilt. Welcher Weg passt, hängt davon ab, wo das Panel erscheinen soll und wer die exe
aktualisieren darf:

| Umgebung | exe liegt | Konfiguration | Start | Aktualisierung |
|---|---|---|---|---|
| Einzelner Rechner, Test | beliebiger Ordner, Konfiguration daneben | Datei neben der exe | `--register-task --watch` | `--update` von Hand |
| Viele Arbeitsplätze | je Benutzer unter `%LOCALAPPDATA%\Programs\BGInfo-Reloaded\` | zentral (Share oder https), per Gruppenrichtlinie | `--register-task --watch` einmal je Benutzer | Gruppenrichtlinie: Update-Ordner, automatisch |
| Arbeitsplätze, Programm per Softwareverteilung | `C:\Program Files\BGInfo-Reloaded\` (nur Admins schreiben) | zentral, per Gruppenrichtlinie | `--register-task --watch` einmal je Benutzer | durch die Softwareverteilung; Selbst-Update aus |
| Terminalserver (RDS, Citrix) | `C:\Program Files\BGInfo-Reloaded\` | zentral, Gruppenrichtlinie in der **Computer**konfiguration oder `--config` | `--register-service` einmal je Server | der Dienst, aus dem Update-Ordner |
| zusätzlich: Sperrbildschirm | wie oben | wie oben | `--register-lockscreen-task` einmal je Rechner | – |

Dazu gilt überall:

- **Wer schreiben darf, bestimmt, was läuft.** Das Selbst-Update ersetzt die exe in ihrem eigenen Ordner –
  der Benutzer, unter dem sie läuft, muss dort schreiben dürfen. Liegt eine gemeinsame exe in einem Ordner, in
  den alle Benutzer schreiben dürfen, kann ein Benutzer sie für alle anderen austauschen. Deshalb: entweder je
  Benutzer eine eigene Kopie (`%LOCALAPPDATA%`, nur für ihn beschreibbar) mit Selbst-Update, oder eine
  gemeinsame exe, die nur Admins schreiben dürfen, und das Update über die Softwareverteilung bzw. den Dienst.
  Den Update-Ordner auf dem Share dürfen ebenfalls nur Admins beschreiben; signierte Installationen nehmen nur
  gleich signierte neue Versionen an (siehe „Aktualisieren“).
- **Eine Konfiguration für alle.** Statt verschiedener Dateien eine zentrale Datei mit Rechnergruppen und
  Profilen (siehe „Rechnergruppen“, „Profile“); gemeinsame Zeilen für mehrere Dateien über `include`.
  Hintergrundbilder neben die zentrale Datei legen – relative Pfade gelten relativ zu ihr.
- **Unterwegs.** Ist die zentrale Quelle nicht erreichbar, gilt die zuletzt geladene Fassung (Cache je Quelle,
  siehe „Zentrale Verteilung“). `--watch` rendert beim An- und Abdocken neu.
- **SYSTEM liest mit dem Computerkonto.** Der Dienst des Terminalserver-Modus und der Sperrbildschirm-Task
  laufen als SYSTEM und greifen auf einen Share als Computerkonto zu (`FIRMA\RECHNER$`) – Leserechte für
  „Domänencomputer“ auf Konfiguration, Bilder und Update-Ordner vergeben. Die Gruppenrichtlinie für sie in der
  Computerkonfiguration setzen; die Benutzerkonfiguration sieht SYSTEM nicht.

### Einzelner Rechner

`BGInfo-Reloaded.exe` in einen Ordner legen und dort:

```
BGInfo-Reloaded.exe --export-config                 BGInfo-Reloaded.json als Vorlage erzeugen (oder mit dem Editor)
BGInfo-Reloaded.exe --preview vorschau.png          ansehen, ohne das Wallpaper zu ändern
BGInfo-Reloaded.exe --register-task --watch         Autostart: bei Anmeldung, alle 30 Minuten, bei Auflösungswechsel
BGInfo-Reloaded.exe --task-status                   prüfen
```

### Viele Arbeitsplätze

1. **Update-Ordner** auf einem Share anlegen, z. B. `\\fileserver.example.com\share\BGInfo-Reloaded` (Admins
   schreiben, Benutzer lesen), und die aktuelle `BGInfo-Reloaded.exe` hineinlegen.
2. **Zentrale Konfiguration** daneben ablegen, z. B. `\\fileserver.example.com\share\BGInfo-Reloaded.json`, und
   vorher prüfen:

   ```
   BGInfo-Reloaded.exe --config \\fileserver.example.com\share\BGInfo-Reloaded.json --preview test.png
   ```

3. **Gruppenrichtlinie** (siehe „Gruppenrichtlinie (ADMX)“): *Konfiguration* = Pfad der zentralen Datei,
   *Update-Ordner* = der Share aus Schritt 1, *Automatisches Update* = aktiviert.
4. Die exe je Benutzer nach `%LOCALAPPDATA%\Programs\BGInfo-Reloaded\` legen und **einmal je Benutzer** den
   Autostart einrichten (ohne `--config` – die Quelle kommt bei jedem Lauf aus der Richtlinie):

   ```
   "%LOCALAPPDATA%\Programs\BGInfo-Reloaded\BGInfo-Reloaded.exe" --register-task --watch
   ```

   Erneutes Einrichten schadet nicht, es überschreibt die Tasks. Ab jetzt holt jeder Lauf eine neue Version aus
   dem Update-Ordner; zum Verteilen genügt es, die neue exe dort abzulegen.
5. Kontrolle auf einem Rechner: `BGInfo-Reloaded.exe --task-status` zeigt Tasks, Konfiguration und die Werte der
   Gruppenrichtlinie; das Log liegt unter `%LOCALAPPDATA%\BGInfo-Reloaded\bginfo.log`.

**Programm per Softwareverteilung:** die exe nach `C:\Program Files\BGInfo-Reloaded\` verteilen, in der
Gruppenrichtlinie *Automatisches Update* deaktivieren und Schritt 4 mit diesem Pfad ausführen. Neue Versionen
kommen dann nur über die Softwareverteilung.

### Terminalserver (RDS, Citrix)

1. Die exe nach `C:\Program Files\BGInfo-Reloaded\` legen; Konfiguration und Update-Ordner wie oben, die
   Gruppenrichtlinie in der **Computer**konfiguration (oder `--config` beim Einrichten).
2. In einer Konsole „Als Administrator“ einmal je Server:

   ```
   "C:\Program Files\BGInfo-Reloaded\BGInfo-Reloaded.exe" --register-service
   ```

3. Wurden vorher Benutzer-Tasks eingerichtet: je Benutzer einmal `--unregister-task` (bis dahin laufen sie leer).
4. Kontrolle: `--task-status` (Dienst läuft, Alter der Werte des Rechners) und
   `%ProgramData%\BGInfo-Reloaded\service\service.log`.

Was der Dienst tut und was er abschaltet: siehe „Terminalserver-Modus“.

### Sperrbildschirm

Zusätzlich zu einem der Wege oben, einmal je Rechner als Administrator:

```
"C:\Program Files\BGInfo-Reloaded\BGInfo-Reloaded.exe" --register-lockscreen-task
```

Ohne `--config` gilt die Gruppenrichtlinie der Computerkonfiguration bzw. die Datei neben der exe. Details
unter „Sperrbildschirm“.

## Zentrale Verteilung

Es gibt zwei Wege, die sich auch kombinieren lassen.

**Datei mitverteilen** – `BGInfo-Reloaded.json` per Softwareverteilung/GPO neben die exe oder nach
`%ProgramData%\BGInfo-Reloaded\` kopieren. Funktioniert ohne Netzverbindung; Änderungen müssen neu
verteilt werden.

**Zentrale Quelle referenzieren** – die Datei liegt auf einem Share oder Webserver, Änderungen
wirken beim nächsten Lauf auf allen Rechnern:

```
BGInfo-Reloaded.exe --register-task --config \\fileserver.example.com\share\BGInfo-Reloaded.json
BGInfo-Reloaded.exe --register-task --config https://intranet.example/BGInfo-Reloaded.json
```

Alternativ die Gruppenrichtlinie „Konfiguration“ (siehe unten) oder die Umgebungsvariable
`BGINFORELOADED_CONFIG` setzen, dann braucht der Aufruf kein `--config`.

Eine zentrale Quelle wird nach jedem erfolgreichen Laden nach
`%LOCALAPPDATA%\BGInfo-Reloaded\config.<Kennung>.cache.json` kopiert – seit 2.31.1 je Quelle eine eigene Datei, vorher eine gemeinsame `config.cache.json`, die nach dem Laden einer anderen Datei deren Inhalt als Ersatz geliefert hätte. Ist sie nicht erreichbar (Notebook
unterwegs, Server down), wird dieser Cache benutzt; gibt es noch keinen, gelten die Standardwerte.
Der Lauf schlägt in beiden Fällen nicht fehl, im Log steht eine Warnung. Seit 2.24.0 gilt dasselbe,
wenn eine Netzquelle (URL, UNC) etwas Unbrauchbares liefert – eine HTML-Seite (z. B. die Anmeldeseite
eines Captive-Portals) oder kaputtes JSON: Gecacht wird nur, was sich einlesen ließ. Das gilt auch für
Gruppendateien, die `include`-Datei und Listendateien. Eine lokale Datei mit Fehler bricht den Lauf
weiter mit einer klaren Meldung ab.

### Gruppenrichtlinie (ADMX)

Seit 2.31.0 lassen sich Konfiguration und Update-Ordner per Gruppenrichtlinie vorgeben – ohne
Task-Argumente oder Umgebungsvariablen, und Benutzer können die Werte nicht ändern. Die Vorlage liegt
im Ordner `policies/` des Repositorys:

| Datei | Ziel |
|---|---|
| `policies/BGInfo-Reloaded.admx` | `%SystemRoot%\PolicyDefinitions\` bzw. der Central Store (`\\<Domäne>\SYSVOL\<Domäne>\Policies\PolicyDefinitions\`) |
| `policies/de-DE/BGInfo-Reloaded.adml` | Unterordner `de-DE` daneben |
| `policies/en-US/BGInfo-Reloaded.adml` | Unterordner `en-US` daneben |

Die Einstellungen erscheinen unter *Administrative Vorlagen → BGInfo-Reloaded*, in der Computer- und
in der Benutzerkonfiguration. Sie schreiben nach `Software\Policies\BGInfo-Reloaded` (HKLM bzw.
HKCU); ist ein Wert in beiden gesetzt, gilt der des Computers. Nicht konfiguriert = es gilt die
Konfigurationsdatei.

| Einstellung | Wert (Registry) | ersetzt |
|---|---|---|
| Konfiguration | `ConfigPath` (Text, Umgebungsvariablen erlaubt) | Quelle der Konfiguration – nach `--config`, vor `BGINFORELOADED_CONFIG` |
| Selbst-Update → Update-Ordner | `UpdatePath` (Text) | `update.path` |
| Selbst-Update → Automatisches Update | `UpdateAuto` (DWORD 1/0) | `update.auto` |
| Selbst-Update → Programm holen | `UpdateProgram` (DWORD 1/0) | `update.program` |
| Selbst-Update → Editor holen | `UpdateEditor` (DWORD 1/0) | `update.editor` |
| Selbst-Update → Konfiguration holen | `UpdateConfig` (DWORD 1/0) | `update.config` |
| Selbst-Update → Hintergrundbilder holen | `UpdateBackgrounds` (DWORD 1/0) | `update.backgrounds` |

Die Update-Werte gelten für jeden Lauf und für `--update`, auch wenn die Konfiguration aus einer
Gruppendatei oder einem Profil kommt; aus einer ungesicherten `http://`-Quelle verworfene
Update-Einstellungen betrifft das nicht – die Richtlinie gilt immer. In der Datei selbst ändert sich
nichts. Welche Werte gerade gelten, zeigen `--task-status` und das Log (`Gruppenrichtlinie: …`);
der Editor zeigt oben einen Hinweis und sperrt die vorgegebenen Update-Felder (gespeichert wird
weiter der Wert der Datei).

## Inventar-Bericht (`report`)

Seit 2.25.0 kann jeder Lauf die ermittelten Werte als Datei ablegen – für ein Inventar-Werkzeug,
das sie auf dem Rechner abholt (z. B. einen Agent, der als SYSTEM läuft), oder je Rechner in einem
Ordner auf einem Share. Standardmäßig ist das aus.

```json
"report": {
  "local": true,                                   // %ProgramData%\BGInfo-Reloaded\inventory\<SID>.json
  "path": "\\\\fileserver.example.com\\share\\inventar",   // zusätzlich <Rechner>.json bzw. .csv
  "format": "Json",                                 // Format in "path": Json oder Csv
  "panel": true                                     // Panel-Zeilen mitgeben
}
```

- **Lokal** schreibt jeder Benutzer seine eigene Datei, benannt nach seiner SID: Unter
  `%ProgramData%` dürfen Benutzer neue Dateien anlegen, aber keine fremden ändern. Wer die Daten
  übernimmt, nimmt die jüngste Datei (`generated`). SYSTEM und Administratoren können alle lesen.
- **`path`**: je Rechner eine Datei, bei jedem Lauf ersetzt. Alle Benutzer brauchen dort
  Schreibrechte; ein relativer Pfad gilt relativ zum Ordner der Konfigurationsdatei.
- Geschrieben wird auch auf Rechnern ohne Panel (Rechnergruppe „kein Panel“), nicht bei
  `--preview`. Ein Fehler beim Schreiben steht als Warnung im Log, der Lauf geht weiter.
- **Die Werte stammen aus dem Benutzerkontext** – sie sind selbst gemeldet und nicht
  manipulationssicher. Für Sicherheits- oder Compliance-Entscheidungen eigene Messungen verwenden.
- Im Editor stehen alle Einstellungen im Reiter „Betrieb“, Abschnitt „Inventar-Bericht“.
- Zum Ausprobieren: `BGInfo-Reloaded.exe --export-inventory bericht.json --config …` bzw. im Editor
  „Bericht dieses Rechners speichern…“.

**Aufbau (JSON, Schema 2)** – Felder kommen nur dazu; ändert sich die Bedeutung, steigt `schema`:

| Feld | Inhalt |
|---|---|
| `schema` | Version dieses Aufbaus: 2 seit 2.32.0 (Werte immer englisch, Ja/Nein als `true`/`false`); 1 bis 2.31 (deutsche Werte, `ja`/`nein`) |
| `source`, `version` | `BGInfo-Reloaded` und die Programmversion |
| `generated` | Zeitpunkt in UTC, `yyyy-MM-ddTHH:mm:ssZ` |
| `host`, `fqdn` | Rechnername und voller Name |
| `user`, `userSid` | angemeldeter Benutzer (`DOMÄNE\name`) und seine SID |
| `config` | `source` (geladene Konfiguration), `version` (`version` der Datei), `profile` (aktives Profil, `null` = Standardprofil) |
| `values` | alle eingebauten Platzhalter (wie `--list-tags`) mit Wert; `null` = nicht verfügbar |
| `fields` | die eigenen Felder (`fields`) mit Wert |
| `drives` | je Festplatte `drive`, `volume`, `fileSystem`, `totalGB`, `freeGB`, `usedPercent` (Zahlen) |
| `panel` | nur mit `"panel": true` und wenn das Panel gezeigt wird: die Zeilen als `{ "section": … }` bzw. `{ "label": …, "value": … }` |

Datums- und Zahlenwerte in `values` und `fields` stehen immer im neutralen Format (`yyyy-MM-dd`,
Punkt als Dezimalzeichen), unabhängig von `format`; Größen behalten ihre Einheit (z. B. `"16 GB"`).
Die CSV-Fassung hat zwei Spalten (`name;value`) mit Pfaden wie `values.ram`, `fields.Support`,
`drives.C.freeGB`, `panel.3.label`.

## Systeminfos als Text (`--copy-info`, `--print-info`)

Seit 2.29.0 können Benutzer die Daten des Panels direkt ins Ticket einfügen, statt sie vom
Bildschirm abzuschreiben:

```
BGInfo-Reloaded.exe --copy-info              in die Zwischenablage, danach eine kurze Meldung
BGInfo-Reloaded.exe --print-info > info.txt  als Text ausgeben
BGInfo-Reloaded.exe --register-shortcut      Verknüpfungen „Systeminfos kopieren“ und
                                             „Systeminfos aus-einblenden“ im Startmenü anlegen
BGInfo-Reloaded.exe --unregister-shortcut    und wieder entfernen
```

- Der Text enthält dieselben Zeilen wie das Panel (Profil, Rechnergruppe, Filter und Blöcke gelten
  genauso): oben Rechnername und Zeitpunkt, dann Überschriften als eigene Zeile und darunter
  `Bezeichnung: Wert`. Mit `split` geteilte Werte stehen wieder in einer Zeile; Balken, QR-Codes und
  Bilder entfallen.
- Auch auf Rechnern, für die eine Rechnergruppe das Panel abschaltet, wird kopiert – der Benutzer hat
  ausdrücklich danach gefragt.
- Die Verknüpfungen liegen im Startmenü des angemeldeten Benutzers: `Systeminfos kopieren` startet
  die exe mit `--copy-info`, `Systeminfos aus-einblenden` mit `--toggle` (siehe „Panel ausblenden“).
  Mit `--config` beim Anlegen nehmen sie diese Konfiguration mit. Keine Adminrechte nötig.
  `--register-task` legt sie nicht automatisch an – für alle Benutzer z. B. per Anmeldeskript oder GPO
  verteilen.
- Schlägt das Kopieren fehl (Zwischenablage belegt), erscheint eine Fehlermeldung.

## Panel ausblenden (`--hide`, `--show`, `--toggle`)

Vor einer Bildschirmfreigabe oder Präsentation lassen sich die Systeminfos (IP, Benutzer,
Seriennummer …) ausblenden – seit 2.29.0:

```
BGInfo-Reloaded.exe --hide         ausblenden bis --show oder zur nächsten Anmeldung
BGInfo-Reloaded.exe --hide 60m     ausblenden für 60 Minuten (auch 2h, 1d)
BGInfo-Reloaded.exe --show         wieder einblenden
BGInfo-Reloaded.exe --toggle       umschalten, danach eine kurze Meldung (Verknüpfung im Startmenü)
```

- Ausgeblendet heißt: der Hintergrund ohne Panel und ohne Overlays, wie auf einem Rechner ohne Panel.
  Der Inventar-Bericht wird weiter vollständig geschrieben; `--preview` zeigt immer das Panel.
- Der Zustand gilt je Benutzer und endet spätestens mit dem Abmelden bzw. Neustart. Der Refresh-Task
  beachtet ihn; eine `--watch`-Instanz bemerkt Aus- und Einblenden sowie das Ende einer Dauer binnen
  15 Sekunden. Ohne `--watch` blendet erst der nächste Lauf nach Ablauf der Dauer wieder ein.
- Mit `--config` geben Sie dieselbe Konfiguration wie im Autostart an (die Verknüpfung aus
  `--register-shortcut` tut das von selbst).
- Im Editor: Reiter „Autostart und Werkzeuge“ → „Panel auf diesem Rechner ausblenden“ / „wieder einblenden“.

**Automatisch bei Präsentationen:** mit `"panel": { "hideInPresentation": true }` wird ohne Panel
gerendert, solange Windows im Präsentationsmodus ist oder eine Vollbild-Anwendung läuft (z. B. eine
Bildschirmpräsentation, ein Video im Vollbild). Das wirkt mit dem Autostart „reagiert auf
Auflösungswechsel“ (`--watch`) binnen 15 Sekunden, sonst erst beim nächsten Lauf. Ob gerade in Teams
o. Ä. geteilt wird, erkennt Windows nicht – dafür ist `--toggle` gedacht.

## Sperrbildschirm (`--lockscreen`)

Seit 2.30.0 kann das Panel auch auf den Sperrbildschirm – etwa Rechnername und Helpdesk-Nummer für
jemanden, der vor einem gesperrten Gerät steht. Eingerichtet wird je Rechner einmal, in einer Konsole
„Als Administrator“:

```
BGInfo-Reloaded.exe --register-lockscreen-task --config \\fileserver.example.com\share\BGInfo-Reloaded.json
```

Das legt den Task „BGInfo-Reloaded - Lockscreen“ an: als SYSTEM, beim Systemstart und danach alle
60 Minuten (`--interval-minutes`, `0` = nur beim Systemstart), und startet ihn einmal. Entfernen mit
`--unregister-lockscreen-task` – das nimmt auch das Sperrbild zurück.

```jsonc
"lockScreen": {
  "profile": "Sperrbildschirm",   // weglassen = Profil des Rechners (Rechnergruppe bzw. Standardprofil)
  "resolution": "1920x1080",      // Größe des Bilds
  "scaling": 100                  // Skalierung für Schrift und Abstände in Prozent
}
```

- Der Task läuft ohne angemeldeten Benutzer und kennt dessen Bildschirm nicht – deshalb die feste
  Auflösung. Windows passt das Bild an den Bildschirm an.
- Ein eigenes Profil empfiehlt sich: Platzhalter wie `{username}` zeigen dort `SYSTEM`, und
  benutzerbezogene Werte (`{http:…}` mit Anmeldung, `HKCU`) fehlen.
- Hintergrund ist `wallpaper.path` des Profils; ohne Angabe eine einfarbige Fläche
  (`wallpaper.backgroundColor`) – das Wallpaper eines Benutzers gibt es dort nicht.
- Das Bild liegt unter `%ProgramData%\BGInfo-Reloaded\lockscreen\` (je Lauf mit neuem Namen) und wird
  über den Registry-Schlüssel `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\PersonalizationCSP`
  gesetzt. Den wertet Windows nur in Enterprise und Education (bzw. neueren Pro-Fassungen) aus.
- Gibt eine Gruppenrichtlinie das Sperrbild vor („Bestimmtes Standardbild für den Sperrbildschirm
  erzwingen“), lässt BGInfo-Reloaded es mit einer Warnung im Log unverändert.
- Auf Rechnern, für die eine Rechnergruppe das Panel abschaltet, bleibt der Sperrbildschirm unverändert.
- Die Konfiguration muss für das Computerkonto lesbar sein (Share-Rechte für „Domänencomputer“).
- Log des Tasks: `%SystemRoot%\System32\config\systemprofile\AppData\Local\BGInfo-Reloaded\bginfo.log`.
- Ausprobieren ohne Administratorrechte: `BGInfo-Reloaded.exe --lockscreen --preview sperr.png`
  rendert nur in eine Datei. Im Editor: Reiter „Betrieb“, Abschnitt „Sperrbildschirm“.

## Terminalserver-Modus (`--register-service`)

Seit 2.31.0. Auf einem Terminalserver (Microsoft RDS, Citrix) bräuchte der normale Autostart je Benutzer zwei
Tasks und – mit `--watch` – einen dauerhaft laufenden Prozess. Im Terminalserver-Modus bedient stattdessen **ein
Dienst** alle Sitzungen:

```
BGInfo-Reloaded.exe --register-service --config \\fileserver.example.com\share\BGInfo-Reloaded.json
```

(als Administrator, von einer lokal abgelegten exe, z. B. unter `C:\Program Files\BGInfo-Reloaded\`; ohne
`--config` gilt die Gruppenrichtlinie bzw. die Datei neben der exe bzw. unter `%ProgramData%`). Der Dienst
`BGInfo-Reloaded` läuft als SYSTEM und

- rendert eine Sitzung, sobald sich jemand **anmeldet** (wenn der Desktop da ist) oder **wieder verbindet** – auch
  von einem anderen Client mit anderer Auflösung,
- rendert zusätzlich alle `terminalServer.refreshMinutes` Minuten (Standard 30) alle aktiven Sitzungen,
- startet dafür je Sitzung kurz `BGInfo-Reloaded.exe` **in der Sitzung** des Benutzers (mit niedriger Priorität,
  höchstens `terminalServer.maxParallel` gleichzeitig, Standard 4). Der Prozess setzt das Bild und endet – je
  Benutzer bleibt nichts im Speicher,
- überspringt Sitzungen ohne Desktop (veröffentlichte Anwendungen: kein `explorer.exe`) und getrennte Sitzungen,
- ermittelt die **Werte des Rechners** (WMI, Ereignisprotokoll, `reg:HKLM\…`, Netzwerk – z. B. `{os}`, `{cpu}`,
  `{ram}`, `{lastbsod}`) einmal je Durchlauf und legt sie unter `%ProgramData%\BGInfo-Reloaded\service\` ab (nur
  SYSTEM und Administratoren dürfen dort schreiben); die Sitzungen ermitteln nur noch Benutzer- und Sitzungswerte
  (`{user}`, `{rdpclient}`, `{resolution}`, `reg:HKCU\…`, `{env:…}`, `{http:…}`) selbst,
- macht das Selbst-Update (`update.auto`) und den Inventar-Bericht für den ganzen Rechner (Datei `S-1-5-18.json`
  bzw. `<Rechner>.json` unter `report.path`) – nicht jede Sitzung.

Nach einem Selbst-Update beendet sich der Dienst und die Dienststeuerung startet ihn nach einer Minute mit der
neuen Version. Sein Log steht in `%ProgramData%\BGInfo-Reloaded\service\service.log`, die Läufe in den Sitzungen
schreiben wie bisher ins Log des Benutzers. `--task-status` zeigt, ob der Dienst eingerichtet ist und läuft;
`--unregister-service` entfernt ihn wieder.

Eine Änderung der Auflösung **innerhalb** einer laufenden Sitzung (Fenster des RDP-Clients ziehen) sieht der Dienst
nicht – erst beim nächsten Wiederverbinden oder im nächsten Intervall.

### Was im Terminalserver-Modus abgeschaltet ist

Solange der Dienst eingerichtet ist, ist alles abgeschaltet, was Benutzer sonst je Sitzung einrichten – außer es
wird in `terminalServer` erlaubt (im Editor: Reiter „Betrieb“, Abschnitt „Terminalserver-Modus“):

```jsonc
"terminalServer": {
  "refreshMinutes": 30,      // alle Sitzungen alle 30 Minuten; 0 = nur bei Anmelden/Wiederverbinden
  "maxParallel": 4,          // höchstens 4 Sitzungen gleichzeitig
  "lockScreen": false,       // Sperrbildschirm (--lockscreen, --register-lockscreen-task)
  "shortcuts": false,        // Startmenü-Verknüpfungen je Benutzer (--register-shortcut)
  "userAutostart": false,    // Autostart je Benutzer (--register-task, --watch, Läufe aus Benutzer-Tasks)
  "sessionUpdate": false,    // Selbst-Update in jeder Sitzung statt im Dienst
  "sessionInventory": false  // Inventar-Bericht in jeder Sitzung statt im Dienst
}
```

Abgeschaltete Befehle melden das und enden mit Exit-Code 1 (`--register-…`) bzw. 0 (Läufe aus schon eingerichteten
Tasks – sie laufen leer, ohne dass die Aufgabenplanung einen Fehler zeigt). Vorhandene Benutzer-Tasks lassen sich je
Benutzer mit `--unregister-task` entfernen (z. B. im Anmeldeskript). `--hide`, `--show`, `--toggle`, `--copy-info`,
`--print-info` und `--preview` bleiben erlaubt.

## Autostart

```
BGInfo-Reloaded.exe --register-task
```

legt zwei Scheduled Tasks für den aktuell angemeldeten Benutzer an:

| Task | Auslöser |
|---|---|
| `BGInfo-Reloaded - Logon` | bei jeder Anmeldung |
| `BGInfo-Reloaded - Refresh` | alle 30 Minuten (bzw. `--interval-minutes`) |

Die Tasks laufen auch im Akkubetrieb. Ein Zeitlimit hat nur der Logon-Task mit `--watch` nicht (er
läuft bis zur Abmeldung); alle anderen Läufe beendet die Aufgabenplanung nach 15 Minuten, damit ein
hängender Lauf (WMI, Share) nicht jeden weiteren Start blockiert. Gilt für Tasks, die ab 2.23.0
eingerichtet wurden – ältere Tasks einmal neu einrichten.

### Auf Auflösungswechsel reagieren

```
BGInfo-Reloaded.exe --register-task --watch
```

Der Logon-Task startet die exe dann mit `--watch`: Sie rendert bei der Anmeldung und bleibt bis zur
Abmeldung unsichtbar im Hintergrund aktiv. Ändert sich Auflösung, Skalierung, Anzahl oder Anordnung
der Monitore (Docking, RDP-Sitzung mit anderer Fenstergröße, Monitorwechsel), wird nach etwa
zwei Sekunden neu gerendert; eine reine Skalierungsänderung wird spätestens nach 15 Sekunden
erkannt. Je Sitzung läuft höchstens eine solche Instanz, der Refresh-Task arbeitet parallel weiter.
Bei `"fit": "None"` bringt das nichts, weil das Ergebnis dann nicht von der Auflösung abhängt. Zum Ausprobieren ohne Task genügt `BGInfo-Reloaded.exe --watch`; beendet wird die Instanz über den
Task-Manager oder durch Abmelden.

- Admin-Rechte sind nicht nötig, es wird kein Passwort gespeichert.
- Die Tasks laufen bewusst im Benutzerkontext, nicht als SYSTEM – SYSTEM hat keinen sichtbaren
  Desktop und kann kein Wallpaper setzen. Der Aufruf muss daher je Benutzer erfolgen (z. B. per
  Anmeldeskript).
- Die Tasks verweisen auf den Pfad, an dem die exe beim Registrieren lag. Wird sie verschoben,
  `--register-task` erneut ausführen.
- Erneutes Registrieren überschreibt die bestehenden Tasks, z. B. um Intervall oder `--config` zu
  ändern.

## Logdatei und Fehlersuche

Jeder Lauf (außer `--help`, `--version` und `--list-tags`) wird nach `%LOCALAPPDATA%\BGInfo-Reloaded\bginfo.log`
protokolliert – im Task-Betrieb ist das die einzige Fehleranzeige.

```
2026-10-01 15:23:00 INFO   --- Start FIRMA\benutzer: --config \\fileserver.example.com\share\BGInfo-Reloaded.json
2026-10-01 15:23:00 INFO   Konfiguration: \\fileserver.example.com\share\BGInfo-Reloaded.json
2026-10-01 15:23:00 FEHLER Fehler: Konfiguration '…' ist kein gueltiges JSON: …
2026-10-01 15:23:00 FEHLER --- Ende, Exit-Code 1
```

Ab 256 KB wird die Datei zu `bginfo.log.old`; es bleibt genau eine Vorgängerdatei.

| Symptom | Ursache / Abhilfe |
|---|---|
| Wallpaper ändert sich nicht | Log prüfen; steht dort `FEHLER`, ist meist die Konfiguration ungültig |
| `{irgendwas}` steht wörtlich auf dem Wallpaper | Platzhalter falsch geschrieben |
| Wert ist `n/a` | Quelle liefert nichts (WMI-Klasse/-Eigenschaft, Registry-Pfad oder Datei prüfen) – mit `--preview` testen |
| Alte Konfiguration wird verwendet | zentrale Quelle nicht erreichbar, es greift der Cache (Warnung im Log) |
| Anderes Hintergrundbild gewünscht | `wallpaper.path` setzen, oder `original.txt` (siehe unten) löschen und das Wallpaper in Windows neu wählen |

### Windows-Ereignisprotokoll (`eventLog`)

Seit 2.34.0 schreibt BGInfo-Reloaded zusätzlich ins Windows-Ereignisprotokoll „Anwendung“ (Quelle
`BGInfo-Reloaded`) – so sehen Überwachung und Ereignisweiterleitung Fehler, ohne die Logdatei jedes
Benutzers zu lesen. Je Lauf höchstens ein Eintrag mit Kopfzeile und den Meldungen:

```json
"eventLog": { "level": "Error" }
```

| `level` | geschrieben wird |
|---|---|
| `Off` | nichts |
| `Error` (Standard) | Läufe mit Fehlern – ID 3, Stufe Fehler |
| `Warning` | zusätzlich Läufe mit Warnungen (ID 2, Stufe Warnung) und eingespielte Updates (ID 10, Information) |
| `Information` | zusätzlich jeder Lauf ohne Besonderheiten (ID 1) |

Die Quelle muss einmal je Rechner eingetragen sein (`--register-eventlog` als Administrator; das
erledigen auch `--register-service`, `--register-lockscreen-task` und der Dienst des
Terminalserver-Modus). Ohne eingetragene Quelle landen die Einträge trotzdem im Protokoll, die
Ereignisanzeige zeigt dann aber nur einen Hinweis, dass die Beschreibung fehlt, mit dem Text
darunter. Im Editor: Reiter „Betrieb“, „Windows-Ereignisprotokoll“ – dort steht auch, ob die Quelle
auf diesem Rechner eingetragen ist.

### Dateien unter `%LOCALAPPDATA%\BGInfo-Reloaded\`

| Datei | Inhalt |
|---|---|
| `wallpaper_bginfo_m1_….jpg` usw. | die erzeugten Wallpaper je Monitor (Name wechselt bei jedem Lauf, alte werden entfernt); bei `Single` heißt die Datei `wallpaper_bginfo.jpg` |
| `original.txt` | Pfad des unveränderten Original-Wallpapers |
| `original_copy.jpg` | gesicherte Kopie des Originals, falls Windows nur eine eigene Arbeitskopie kannte |
| `config.….cache.json` | letzte erfolgreich geladene Konfiguration je Quelle (`--config`, Gruppenrichtlinie, Umgebungsvariable; seit 2.31.1 – eine alte `config.cache.json` wird nicht mehr benutzt) |
| `include.….cache.json` | letzte erfolgreich geladene `include`-Datei je Quelle (seit 2.31.1, vorher `include.cache.json`) |
| `group.….cache.json`, `hosts.….cache.txt` | letzte Fassung der Konfigurationsdatei bzw. Listendatei einer Rechnergruppe, je Quelle |
| `http-cache.json` | zuletzt gelesene Werte von `{http:…}` (Schlüssel als Hash der Adresse) |
| `bginfo.log`, `bginfo.log.old` | Protokoll |
| `update.json` | gemerktes Repository für `--update` |

Zum vollständigen Zurücksetzen `--unregister-task` ausführen, diesen Ordner löschen und das
Wallpaper in den Windows-Einstellungen neu wählen.

## Aktualisieren

**Aus einem Ordner** (lokal oder UNC-Share – für Rechner ohne Zugriff auf GitHub):

```jsonc
"update": {
  "path": "\\\\fileserver.example.com\\share\\BGInfo-Reloaded",   // Ordner mit den aktuellen Dateien
  "auto": true,                                   // bei jedem Lauf prüfen und selbst aktualisieren
  "program": true,                                // BGInfo-Reloaded.exe (Standard: an)
  "editor": true,                                 // BGInfo-Reloaded-Editor.exe, wo vorhanden (Standard: an)
  "config": false,                                // BGInfo-Reloaded.json (Standard: aus)
  "backgrounds": false                            // background*.* und Unterordner backgrounds\ (Standard: aus)
}
```

Was aus dem Ordner geholt wird:

| Schalter | Dateien | Wann | Standard |
|---|---|---|---|
| `program` | `BGInfo-Reloaded.exe` | wenn die im Ordner eine höhere Version hat | an |
| `editor` | `BGInfo-Reloaded-Editor.exe` | wenn höhere Version – und nur dort, wo der Editor schon neben der exe liegt | an |
| `config` | `BGInfo-Reloaded.json` | wenn die im Ordner neuer ist (Änderungsdatum); die vorherige bleibt als `.bak` | aus |
| `backgrounds` | `background*.*` und alle Dateien im Unterordner `backgrounds\` | was neuer ist oder lokal fehlt | aus |

Alle Dateien landen neben der exe (die aus `backgrounds\` im gleichnamigen Unterordner). Lokal
neuere Dateien werden nicht überschrieben, und nichts wird gelöscht. Eine geholte Konfiguration gilt
ab dem nächsten Lauf – die Datei im Ordner sollte denselben `update`-Abschnitt enthalten, sonst
endet der Abgleich mit ihr. Im Editor stehen die Schalter im Reiter „Update“; die
betroffenen Dateien zeigt jedes Kästchen als Tooltip.

```
BGInfo-Reloaded.exe --update                    aus dem Ordner in "update.path" aktualisieren
BGInfo-Reloaded.exe --update --check-only       nur prüfen
BGInfo-Reloaded.exe --update --from <ordner>    einmalig aus einem anderen Ordner
```

Liegt im Ordner eine `BGInfo-Reloaded.exe` mit höherer Dateiversion als die laufende, wird sie
neben die eigene exe kopiert und dann getauscht; aktiv wird sie beim nächsten Start. Die vorherige
Fassung bleibt bis dahin als `BGInfo-Reloaded.exe.old` liegen. Eine ältere oder gleiche Version im
Ordner wird nie eingespielt. Liegt neben der eigenen exe auch der Editor, wird er aus demselben
Ordner mit aktualisiert.

- Mit `"auto": true` prüft jeder normale Lauf (also auch der Autostart-Task) den Ordner von selbst.
  Ist nichts zu tun, steht dazu nichts im Log. Ist der Ordner nicht erreichbar oder fehlen
  Schreibrechte im Programmordner, gibt es eine Warnung; der Lauf selbst geht weiter.
- Mit `"auto": false` (Standard) geschieht das nur auf Aufruf von `--update`.
- Ohne `update.path` prüft `"auto": true` stattdessen `update.repo` (GitHub), höchstens alle 20 Stunden –
  siehe „Aus GitHub-Releases“.
- Ein relativer Pfad gilt relativ zum Ordner der Konfigurationsdatei. URLs werden hier nicht
  unterstützt.
- Zum Verteilen einer neuen Version genügt es, die neuen Dateien in den Ordner zu legen.
- **Sicherheit:** Wer in diesen Ordner schreiben darf, bestimmt, welches Programm auf den Rechnern
  läuft. Schreibrechte dort auf die Admins beschränken; die Benutzer brauchen nur Leserechte. Der
  Programmordner auf den Rechnern muss für den Benutzer beschreibbar sein, sonst kann sich die exe
  nicht selbst ersetzen.
- **Signatur (seit 2.24.0):** Ist die installierte exe gültig signiert (Authenticode), wird eine neue
  Fassung nur eingespielt, wenn sie ebenfalls gültig und vom selben Herausgeber (gleicher
  Zertifikatsname) signiert ist – sonst bleibt die alte, und im Log steht der Grund. Geprüft wird die
  lokale Kopie, nicht die Datei im Ordner. Signierte Installationen deshalb nur aus signierten Builds
  versorgen (die exe aus den GitHub-Releases sind unsigniert). Eine unsignierte Installation nimmt
  weiter jede höhere Version an.
- Kommt die Konfiguration ungesichert über `http://`, gelten `update.path` und `update.auto` daraus
  nicht (Warnung im Log) – sonst könnte, wer die Verbindung manipuliert, einen eigenen Update-Ordner
  unterschieben. `https://`, lokale Pfade und UNC-Pfade sind nicht betroffen.
- Mit `"config": true` wird die `BGInfo-Reloaded.json` aus dem Ordner nur übernommen, wenn sie sich
  einlesen lässt; eine kaputte Datei ersetzt die lokale nicht.

**Aus GitHub-Releases** (kein SDK auf dem Zielrechner nötig):

```
BGInfo-Reloaded.exe --update                    (Repository aus update.repo, Vorgabe Kilowatt-W/kw-releases)
BGInfo-Reloaded.exe --update --repo Kilowatt-W/bginfo-reloaded   (anderes Repository, wird gemerkt)
BGInfo-Reloaded.exe --update --check-only
```

Sucht unter den Releases des Repositorys das mit der höchsten Version, dessen Tag `v1.3.0`, `1.3.0` oder
`bginfo-reloaded-v1.3.0` lautet und das ein Asset `BGInfo-Reloaded.exe` hat – Releases anderer Werkzeuge im
selben Repository (z. B. `openboox-v…`) werden übergangen, Entwürfe und Vorabversionen ebenso. Ist es neuer als
die eigene Version, wird das Asset geladen; nennt GitHub eine SHA-256-Prüfsumme, muss sie passen. Liegt der Editor neben der exe und ist er
älter als das Release, wird auch `BGInfo-Reloaded-Editor.exe` geholt (nirgends neu hingelegt).
Aktiv wird die neue Version beim nächsten Start.

Das Repository steht in der Konfiguration – als Adresse oder kurz `owner/name`. Vorgabe (seit 2.33.0) ist das
gemeinsame Release-Repository `Kilowatt-W/kw-releases`, in das der Release-Workflow jede Version als
`bginfo-reloaded-v<Version>` stellt. Die Releases im Quell-Repository `Kilowatt-W/bginfo-reloaded` gibt es weiter;
dort eingetragene Konfigurationen funktionieren unverändert.

```jsonc
"update": { "repo": "https://github.com/Kilowatt-W/kw-releases" }   // "" = kein Update aus GitHub
```

**Im Editor:** im Reiter „Update“ steht neben dem Feld „GitHub-Repository“ ein
Knopf mit Sync-Symbol. Er prüft das höchste Release sofort, holt bei Bedarf Programm und Editor,
zeigt die Ausgabe und bietet bei aktualisiertem Editor den Neustart an. „Vorgabe“ trägt die
Adresse oben wieder ein. Der Knopf „Aktualisieren“ in der Leiste nimmt denselben Weg, wenn kein
Update-Ordner eingetragen ist.

**Automatisch (seit 2.33.0):** mit `"auto": true` und ohne `update.path` prüft jeder normale Lauf (auch
`--watch` und der Dienst des Terminalserver-Modus) `update.repo` – höchstens alle 20 Stunden, damit die
Anmeldung am nächsten Morgen wieder prüft, aber nicht jeder Lauf GitHub fragt (GitHub erlaubt ohne Anmeldung 60
Abfragen je Stunde und Internet-Anschluss). Der Zeitpunkt steht in
`%LOCALAPPDATA%\BGInfo-Reloaded\github-update-check.txt`, auch nach einer gescheiterten Prüfung. Eine neuere
Version wird gleich installiert (`update.program`/`editor` gelten wie beim Ordner); ins Log kommt nur, was
geschieht, Fehler nur als Warnung. Ist `update.path` eingetragen, gilt allein der Ordner.
**Achtung:** die exe aus den GitHub-Releases sind nicht signiert, und die Signaturprüfung gibt es nur beim Update
aus einem Ordner – signierte Installationen deshalb über einen Ordner versorgen oder `update.repo` auf `""` setzen.
Ein mit `--repo`
angegebenes Repository merkt sich das Programm weiterhin je Benutzer in
`%LOCALAPPDATA%\BGInfo-Reloaded\update.json`. Ein privates Repository ist ohne Anmeldung nicht
erreichbar.

**Aus dem Quellcode** (braucht `git.exe` und das .NET SDK 10 auf dem Rechner; gebaut wird
`src\BGInfo-Reloaded.csproj`, eine neu angegebene Adresse ersetzt die des vorhandenen Klons):

```
BGInfo-Reloaded.exe --update-source https://github.com/Kilowatt-W/bginfo-reloaded.git --branch main
```

Ohne `--repo` und ohne `--from` gilt: zuerst der Ordner aus `update.path`, sonst `update.repo`,
sonst das gemerkte GitHub-Repository. Alle drei Wege sind getestet: aus einem Ordner, über GitHub-Releases und aus dem
Quellcode (die beiden letzten mit 2.26.0 → 2.26.1 gegen dieses Repository).

## Selbst bauen

```powershell
.\Build.ps1
```

Braucht das [.NET SDK](https://dotnet.microsoft.com/download) (10 oder neuer) und legt
`BGInfo-Reloaded.exe` und `BGInfo-Reloaded-Editor.exe` in den Ordner `publish_tmp`. Neue eingebaute Platzhalter werden in `src/ValueResolver.cs`
ergänzt, die Versionsnummer steht in `src/BGInfo-Reloaded.csproj`. Mit
`-SignCertThumbprint <Fingerabdruck>` (optional `-TimestampServer <URL>`) werden beide exe mit einem
Codesignatur-Zertifikat aus dem Zertifikatsspeicher signiert (siehe README, „Signieren“).
