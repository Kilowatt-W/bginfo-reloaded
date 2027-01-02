# TODO – bginfo-reloaded

Editierbare Quelle der offenen Punkte (UpNote ist nur das Journal). Hintergründe in `Übergabe.md`,
Teststand in `README.md`.

## Offen

### Editor von Hand prüfen

Per UI-Automation geprüft sind: Start, alle Reiter, Vorschau, Tippen in Wert- und Filterfeldern,
WMI-Dialog, Anzeige von Blöcken und Filtern. Noch von Hand durchzuklicken:

- [ ] Speichern (auch „Speichern unter“): kommentierte Ausgabe, Nachfrage bei eigenen Kommentaren,
      Datei mit `fields`/`include`/Filtern/Blöcken unverändert wieder einlesbar
- [ ] Zeilen verschieben/entfernen, Platzhalter per Doppelklick einfügen, „+ Block“, Farbdialog
- [ ] Feldtabelle im Reiter „Datei und Felder“ bearbeiten (neu, ändern, löschen, WMI einfügen)
- [ ] Reiter „Autostart und Werkzeuge“: Autostart einrichten/entfernen, Vorschau als Bilddatei
      speichern, Log und Datenordner öffnen
- [ ] „Jetzt anwenden“
- [ ] Reiter „Aussehen“: relative Breite wählen, Schieberegler für den Spaltenanteil ziehen,
      Spaltenabstand ändern – Vorschau folgt jeweils (bisher nur per `--preview` und Bildschirmfoto
      geprüft)
- [ ] Auflösung oder Skalierung bei offenem Editor ändern: Titelleiste und Vorschau ziehen nach

### Release

- [ ] Selbst-Update aus einem Ordner (`update.path`) im echten Betrieb prüfen: UNC-Share, Lauf aus
      dem Autostart-Task mit `update.auto`, Programmordner ohne Schreibrechte für den Benutzer
- [ ] Editor, Reiter „Update“: Tooltips der vier Update-Kästchen und des
      Repository-Felds ansehen, Felder bedienen und speichern
- [ ] Automatisches Update aus `kw-releases` (2.33.0) im echten Betrieb: Rechner mit `update.auto` ohne
      `update.path` holt nach dem Release 2.33.x die neue Version beim nächsten Lauf (höchstens alle 20 Stunden);
      Verhalten hinter einem Proxy und bei erreichtem Rate-Limit von GitHub (viele Rechner an einem Anschluss)

- [ ] Editor, Reiter „Rechner“: „Importieren…“ (anhängen/ersetzen) und „Exportieren…“ bedienen,
      Listendatei über „…“ wählen
- [ ] Editor-Startabfrage: „Vorhandene Konfiguration laden…“ und „Ohne Datei beginnen“ bedienen;
      Verhalten bei nicht beschreibbarem Programmordner

### Auf anderer Hardware prüfen

- [ ] Echte Hardware (Notebook/Desktop): `{chassis}`, `{assettag}`, `{battery}`, `{gpu}`, `{virtual}`
      = nein und damit der Block „Blech“ – bisher nur auf einer VMware-VM gelaufen
- [ ] Neue Platzhalter 2.34.0 auf einem Notebook mit TPM/BitLocker, WLAN, VPN und Intune: `{bitlocker}`, `{tpm}`,
      `{wifi}`, `{wifisignal}`, `{vpn}`, `{mdm}`, `{joinstate}` (Hybrid/Entra); `{pwdexpires}` mit ablaufendem Kennwort;
      `--register-eventlog` als Administrator, danach Einträge in der Ereignisanzeige mit Text
- [ ] Windows Server: `{systemtype}`, `{antivirus}` (dort `n/a` erwartet)
- [ ] RDP-Sitzung: `{session}`, `{rdpclient}`
- [ ] Taskleiste links/rechts/oben und automatisch ausgeblendet (`panel.avoidTaskbar`) – bisher nur
      unten geprüft
- [ ] Notebook mit Dockingstation: `{externalmonitors}`, `monitors.panel = External`/`Largest`, `monitors.layouts`
      beim An- und Abdocken mit `--watch` (Erkennung des eingebauten Bildschirms über QueryDisplayConfig ungetestet)
- [ ] Sperrbildschirm auf Windows 11 Enterprise: `--register-lockscreen-task` als Administrator, Bild nach
      Neustart und nach 60 Minuten, Gruppenrichtlinie „Sperrbild erzwingen“ hat Vorrang (Entwicklungsrechner:
      Server, nicht erhöht – nur `--lockscreen --preview` geprüft)
- [ ] `{http:…}` mit `http.windowsAuth` gegen einen Server mit Windows-Anmeldung (IIS/Kerberos)
- [ ] Gruppenrichtlinie (2.31.0): ADMX/ADML im Central Store bzw. `PolicyDefinitions` laden (Gruppenrichtlinien-Editor
      zeigt „BGInfo-Reloaded“ in Computer- und Benutzerkonfiguration), per GPO auf einem Testclient setzen,
      `--task-status` und Log prüfen (Entwicklungsrechner nicht erhöht – nur mit einem Testschlüssel des Debug-Builds
      geprüft)
- [ ] Terminalserver-Modus (2.31.0) auf einem RDS-/Citrix-Server als Administrator: `--register-service`, Dienst läuft
      (`--task-status`, `service.log`), Bild bei Anmeldung und nach Wiederverbinden mit anderer Auflösung, Intervall,
      mehrere Sitzungen gleichzeitig (`maxParallel`), veröffentlichte Anwendung wird übersprungen, ACL und Besitzer von
      `%ProgramData%\BGInfo-Reloaded\service`, Sitzungen nehmen die Maschinenwerte, Update aus `update.path` mit
      Neustart des Diensts, Inventar `S-1-5-18.json`; Sperren (`--register-task` usw.) mit echtem Dienst
      (Entwicklungsrechner nicht erhöht – nur Debug-Testschalter, Sitzungsliste und Maschinenwerte geprüft)

### Sonstiges

- [ ] Cross-Build unter Linux nach der Umstellung auf `System.Drawing.Common` erneut prüfen (nur
      relevant, falls ein Linux-Buildserver/CI genutzt wird)
- [ ] Merken des Benutzer-Originals (`original.txt`, `original_copy.jpg`) im echten Betrieb prüfen –
      bisher lief der echte Betrieb nur mit festem `wallpaper.path`
- [ ] Logon-Task durch eine echte An-/Abmeldung prüfen (bisher von Hand ausgelöst)
- [ ] Mehrmonitor-Betrieb real prüfen: Zuordnung Bild ↔ Monitor, `monitors.panel = Primary`,
      unterschiedliche Auflösungen/Skalierungen, Bild je Auflösung (Testrechner hat nur einen Monitor)
- [ ] `--watch` bei echtem Auflösungs- und Skalierungswechsel prüfen (Docking, RDP, Skalierung > 100 %)

## Erledigt

- [x] 2026-10-01 Konfigurationsdatei `BGInfo-Reloaded.json` (Inhalt, Position, Farben, Schrift, Hintergrundbild)
      mit Platzhaltern für WMI, Registry, Umgebungsvariablen und Dateien
- [x] 2026-10-01 Zentrale Konfiguration per `--config` (Datei, UNC, URL) bzw. `BGINFORELOADED_CONFIG`,
      mit lokalem Cache
- [x] 2026-10-01 `--preview` und `--export-config`
- [x] 2026-10-01 Fensterlose exe (`WinExe` + `AttachConsole`)
- [x] 2026-10-01 Logdatei `%LOCALAPPDATA%\BGInfo-Reloaded\bginfo.log` mit Rotation
- [x] 2026-10-01 Erster Build und Teiltest auf echtem Windows 11 (Systemwerte, Rendering,
      Konfiguration, Log)
- [x] 2026-10-01 `HOWTO.md` geschrieben, beide READMEs aktualisiert
- [x] 2026-10-01 Abhängigkeiten geprüft, `System.Management` auf 10.0.12
- [x] 2026-10-01 Version 1.3.0: Rendern in Bildschirmauflösung (`fit`, `scaleWithDpi`), `--watch`
      für Auflösungswechsel, `--list-tags`, zusätzliche Platzhalter, Tasks per XML-Definition
- [x] 2026-10-01 `--register-task --watch`, Lauf beider Tasks und `--unregister-task` real geprüft
      (ohne Admin-Rechte); echtes Setzen des Wallpapers geprüft
- [x] 2026-10-01 Anpassungsarten `Fill`/`Fit`/`Stretch`/`Center`/`Tile`/`None`, eigenes Bild je
      Auflösung (`resolutionVariants`), Mehrmonitor-Optionen (`monitors.mode`, `monitors.panel`)
- [x] 2026-10-02 Version 1.4.0: grafischer Editor `BGInfo-Reloaded-Editor.exe` (eigenes Programm, wird nicht
      verteilt); relativer `wallpaper.path` gilt relativ zur Konfigurationsdatei; Bild je Auflösung
      standardmäßig an
- [x] 2026-10-02 Platzhalter-Beschreibungen mit Umlauten; umgeleitete Ausgabe als UTF-8; Ausgabe in
      einer interaktiven Konsole geprüft
- [x] 2026-10-02 Version 2.0.0: Umbenennung in bginfo-reloaded (`BGInfo-Reloaded.exe`,
      `BGInfo-Reloaded-Editor.exe`), flache Ordnerstruktur, `NOTICE.md` mit Herkunft und Quellen,
      Git-Repository mit erstem Commit; `powerbginfo/` nicht mehr Teil des Projekts
- [x] 2026-10-02 Schreibweise „BGInfo-Reloaded“ mit Bindestrich für Programme, Konfigurationsdatei,
      Ordner und Aufgaben (Ausnahmen: C#-Namespace, Umgebungsvariable `BGINFORELOADED_CONFIG`)
- [x] 2026-10-02 Umzug in den Projektordner `bginfo_reloaded`; Icons in beide Programme eingebettet;
      Demo-Hintergründe in `backgrounds/` angebunden (Bild ohne Auflösungszusatz darf fehlen, sonst
      am besten passendes Bild)
- [x] 2026-10-02 Konfigurationsdatei heißt standardmäßig `BGInfo-Reloaded.json` (vorher
      `bginfo.json`), Vorlage `BGInfo-Reloaded.sample.json`; ohne Rückfall auf den alten Namen
- [x] 2026-10-02 Konsole wirkt nach dem Lauf nicht mehr eingefroren (exe schickt am Ende selbst ein
      Enter, die Shell zeigt einen frischen Prompt) – in einem echten Terminal geprüft
- [x] 2026-10-02 Log nennt je Monitor das tatsächlich verwendete Hintergrundbild samt Grund; echter
      Lauf mit `background_5120x1440.jpg` geprüft
- [x] 2026-10-02 White-/Blacklist von Computernamen (`hosts.include`, `hosts.exclude`, `onExcluded`)
- [x] 2026-10-02 Platzhalter `{subnet}`; Standardpanel zeigt Subnetzmaske und Laufzeit; Editor:
      Bezeichnungs-/Wertfeld verlor nach dem ersten Tastendruck den Fokus (per UI-Automation
      nachgestellt und behoben)
- [x] 2026-10-02 Version 2.1.0: Abgleich mit der Feldliste von BGInfo – neue Platzhalter
      `{dhcp}`, `{nic}`, `{netspeed}`, `{nettype}`, `{machinedomain}`, `{logonserver}`,
      `{systemtype}`, `{ramfree}`, `{filever:}`, `{filetime:}`; ganze WQL-Abfragen
      (`{wmi:SELECT … FROM …}`); Editor mit Dialog „WMI-Abfrage…“ (Klasse, Eigenschaft, Bedingung)
- [x] 2026-10-02 Eigene, benannte Felder (`fields`), zentrale Datei per `include` (Felder und
      Zeilen, mit lokalem Cache), Zeilenfilter `onlyOn`/`notOn`/`when`; Editor: Reiter „Eigene
      Felder“, Filterfelder je Zeile, Eintrag „Zentrale Zeilen“; `--list-tags` zeigt eigene Felder
- [x] 2026-10-02 Panel mit abgerundeten Ecken (`panel.cornerRadius`) und Platzierung über bzw.
      neben der Taskleiste (`panel.avoidTaskbar`, Standard an), weicher Schatten
      (`panel.shadowSize`, `panel.shadowColor`); alles im Editor einstellbar
- [x] 2026-10-02 Weitere Platzhalter: `{allips}`, `{adsite}`, `{ou}`, `{session}`, `{rdpclient}`,
      `{language}`, `{installdate}`, `{lastupdate}`, `{pendingreboot}`, `{secureboot}`,
      `{antivirus}`, `{virtual}`, `{chassis}`, `{assettag}`, `{uuid}`, `{biosdate}`, `{gpu}`,
      `{disk}`, `{rampercent}`, `{battery}`, `{monitors}`
- [x] 2026-10-02 Platzhalter kürzen (`{name,20}`, `{name,20...}`, `{name,-8}`); `"version"` und
      `"description"` in der Konfiguration, `{configversion}`; gespeicherte Dateien bekommen
      Standardkommentare (`ConfigWriter.cs`), Nachfrage nur noch bei eigenen Kommentaren
- [x] 2026-10-02 Editor: Symbolleiste mit Symbolen, Fußzeile mit Dateiname und Programmversion,
      Reiter „Datei und Felder“ und „Autostart und Werkzeuge“, Aussehen-Reiter neu gegliedert
- [x] 2026-10-02 Bedingte Blöcke (`"block"` … `"endBlock"`): mehrere Einträge unter einem Filter,
      z. B. nur auf echter Hardware (`{virtual} = nein`); im Editor „+ Block“ mit Einrückung
- [x] 2026-10-02 Restordner `bginfonative\` ist entfernt
- [x] 2026-10-02 `--export-config <datei> --config <datei>` schreibt eine vorhandene Konfiguration
      im aktuellen Format neu (alte Fassung als `.bak`)
- [x] 2026-10-02 Version 2.2.0: Arbeitsstand aus `bginfo_ps` hierher zusammengeführt und auf die
      Schreibweise `BGInfo-Reloaded` gebracht; `README.md` und `Übergabe.md` nachgezogen
- [x] 2026-10-02 Vor der Veröffentlichung geprüft: `bginfo_ps` und `bginfo_reloaded` enthalten
      keine unzusammengeführten Commits, Branches oder Stashes; beide Projekte bauen ohne Warnungen;
      keine Zugangsdaten oder internen Namen in den versionierten Dateien
- [x] 2026-10-02 CI-Workflow `.github/workflows/release.yml`: baut bei einem Tag `v*` und hängt
      `BGInfo-Reloaded.exe` an ein GitHub-Release (prüft Tag gegen `<Version>`)
- [x] 2026-10-02 Lizenz festgelegt: MIT (`LICENSE`); `README.md` bleibt das Haupt-README, das
      englische Gerüst `README_BGInfo-Reloaded.md` ist entfernt
- [x] 2026-10-02 Demo-Motiv (Fenster mit vier Scheiben) gesichtet: es ähnelt dem Windows-Logo;
      Entscheidung des Nutzers: wird trotzdem mitveröffentlicht
- [x] 2026-10-02 Veröffentlicht auf GitHub: `https://github.com/Kilowatt-W/bginfo-reloaded`
      (Remote `origin`, Branch `main`; der dortige Erstcommit mit LICENSE und README-Platzhalter ist
      eingemischt)
- [x] 2026-10-02 Dokumentation zweisprachig: `README.en.md`, `HOWTO.en.md`, `NOTICE.en.md` neben den
      deutschen Fassungen; README zeigt und verlinkt die Demo-Hintergründe; `Übergabe.md`, `TODO.md`
      und `CLAUDE.md` bleiben als Arbeitsunterlagen deutsch
- [x] 2026-10-02 Alter Ordner `bginfo_ps` in den Papierkorb verschoben (Stand war
      vollständig übernommen; die dort zuletzt geänderte Konfiguration vorher nach `publish_tmp`
      kopiert). Commits tragen jetzt die GitHub-noreply-Adresse, Historie auf GitHub überschrieben
- [x] 2026-10-11 Version 2.3.0 (Tag `v2.3.0` am 2026-10-11 gepusht, löst den Release-Workflow aus): relative Panelbreite
      (`panel.screenFraction`, 1/3 bis 1/8 mit skaliertem Inhalt), Spaltenanteil
      (`panel.labelShare`) und Spaltenabstand (`panel.columnGap`), Kürzen zu langer Texte mit „…“;
      Editor zeigt Auflösung und Skalierung in der Titelleiste und über der Vorschau
- [x] 2026-10-11 `BGInfo-Reloaded.json` wird ohne Angabe zuerst im Startverzeichnis gesucht (exe und
      Editor gleich); Editor öffnet sie beim Start von selbst; Fußzeile zeigt den Dateinamen, der
      Pfad steht im Tooltip
- [x] 2026-10-11 Release-Workflow hängt die Beispielkonfiguration als zweites Asset an, von der exe
      neu geschrieben mit allen Optionen und einer Kommentarliste aller Platzhalter
      (`--with-placeholders`); Editor fragte fälschlich bei jeder Datei nach eigenen Kommentaren –
      behoben
- [x] 2026-10-11 Fehlendes Hintergrundbild für die Auflösung: Editor weist beim Speichern darauf hin
      und stellt die Anpassung auf Dehnen bzw. Anpassen um; Hinweis auch im Log der exe und in der
      Statuszeile der Vorschau (Anlass: abgeschnittenes Wallpaper bei `fit = None` auf 2454×960)
- [x] 2026-10-11 Release `v2.3.1` veröffentlicht: Lauf auf GitHub grün, beide Assets vorhanden
      (`BGInfo-Reloaded.exe`, `BGInfo-Reloaded.sample.json`) – vom Nutzer bestätigt
- [x] 2026-10-11 Version 2.4.0 (Tag `v2.4.0` gepusht): Selbst-Update aus einem Ordner bzw. UNC-Share
      (`update.path`, `update.auto`, `--update --from`), aktualisiert auch einen vorhandenen Editor;
      mit lokalen Ordnern von 2.3.9 auf 2.4.0 durchgetestet
- [x] 2026-10-11 Version 2.5.0 (Tag `v2.5.0` gepusht): beim Ordner-Update wählbar, was
      geholt wird (`update.program`, `editor`, `config`, `backgrounds`), GitHub-Repository in der
      Konfiguration (`update.repo`); im Editor mit Kästchen und Tooltips zu den betroffenen Dateien
- [x] 2026-10-11 Version 2.6.0 (Tag `v2.6.0` gepusht): Import/Export der White- und
      Blacklist als Textdatei im Editor; IP-Adressen, Netze und Bereiche in beiden Listen und in
      `onlyOn`/`notOn`; Release-Builds ohne `.pdb`; Doppelte in den Listen werden entfernt;
      Listen wahlweise aus einer zentralen Textdatei (`hosts.includeFile`, `hosts.excludeFile`);
      Editor: Feld „Value“ mit „Aktueller Wert“ darunter (auch für eigene Felder), Startabfrage,
      wenn keine Konfiguration gefunden wird (Standard-Konfiguration kommt in den Programmordner)
- [x] 2026-10-11 Version 2.7.0 (Tag `v2.7.0` gepusht): `panel.textOverflow` – zu lange
      Texte bei fester Breite abschneiden oder umbrechen; Editor sperrt die feste Breite, solange
      eine relative Breite gewählt ist
- [x] 2026-10-11 Version 2.7.1 (Tag `v2.7.1` gepusht): Logo `icons/BGInfo-Reloaded_logo.jpg` in
      beiden READMEs; Programm unverändert gegenüber 2.7.0
- [x] 2026-10-11 Version 2.7.2 (Tag `v2.7.2` gepusht): Release-Workflow repariert – die
      Versionsprüfung las seit der zweiten `PropertyGroup` (pdb abgeschaltet) „2.x.y “ mit
      Leerzeichen und brach ab. Läufe `v2.3.0` bis `v2.5.0` waren grün (per `gh` geprüft)
- [x] 2026-10-11 Tags `v2.6.0`, `v2.7.0` und `v2.7.1` gelöscht (lokal und auf GitHub): für sie gab es
      nie ein Release; ihre Änderungen stecken in `v2.7.2`. Release-Lauf `v2.7.2` grün, beide Assets da
- [x] 2026-10-11 Version 2.8.0: erster Start ohne Konfiguration übernimmt das gesetzte Wallpaper
      (Kopie nach `backgrounds\background_user.*`, relativer `wallpaper.path`, Herkunft in
      `wallpaper.originalPath` und im Editor unter „Übernommen von (Originalpfad)“)
- [x] 2026-10-12 Version 2.9.0: Editor-Knopf „Vorschau anzeigen“ – aktuelle Darstellung als
      randloses Vollbild im Vordergrund (per UI-Automation geprüft: Fenster in Bildschirmgröße, Esc schließt)
- [x] 2026-10-12 Version 2.9.1: Firmen-, Domänen- und Pfadbezüge aus Repository und Doku entfernt,
      Beispielpfade auf `\\fileserver.example.com\share\…`, lokale Hinweise in `CLAUDE.local.md`
      (nicht eingecheckt), Git-Historie neu begonnen
- [x] 2026-10-12 Version 2.9.1: Update aus dem Ordner läuft auch im Editor (Prüfung beim Start mit
      Meldung) und ersetzt laufende Programme per Umbenennen; Schalter „Vorschau“ blendet den
      Vorschaubereich aus (getestet mit Update-Ordner 9.9.9 gegen 2.9.1: Editor und exe, jeweils
      während das andere Programm lief)
- [x] 2026-10-12 Version 2.10.0: Platzhalter per Drag & Drop als neue Zeile an der Ablagestelle bzw. in
      ein Textfeld; Doppelklick füllt je nach Schreibmarke Bezeichnung und/oder Value; Hinweis, wenn er auf ein gesperrtes Feld trifft (mit echter
      Mauseingabe geprüft: Ablegen auf Liste und auf „Value“, Doppelklick bei Leerraum)
- [x] 2026-10-12 Version 2.10.0: Datums- und Zahlenformat einstellbar (`format.date`, `dateTime`,
      `decimals`, `culture`; Editor: Reiter „Aussehen“). Geprüft mit der exe: Standard unverändert,
      `de-DE`, `system` (de-AT), ungültige Angaben fallen auf den Standard zurück
- [x] 2026-10-12 Version 2.11.0: `split` teilt einen Wert an Trennzeichen auf mehrere Zeilen; Laufzeit nach
      Sprache und `{uptime:Format}`; Editor: Suche in der Platzhalterliste, kurzer Titel mit Hinweiszeile,
      hervorgehobene Spaltenköpfe (exe: neutral/de/en/fr und Teilen geprüft; Editor per Bildschirmfoto)
- [x] 2026-10-12 Version 2.12.0: Rahmen (`border`: Farbe, Stärke, Linie/Punkte/strichliert) um Panel,
      Abschnitte oder Zeilen; Editor: Reiter „Aussehen“ (alle drei Arten gerendert und angesehen)
- [x] 2026-10-12 Version 2.13.0: Editor rendert die Vorschau auch auf einem per White-/Blacklist
      ausgeschlossenen Rechner und weist in Orange darauf hin (Ursache der „leeren unteren Vorschau“)
- [x] 2026-10-12 Version 2.13.0: Editor-Schalter „100 %“ – Panel ohne Windows-Skalierung und ohne
      relative Breite zeichnen (schaltet `panel.scaleWithDpi` und `panel.screenFraction` zusammen)
- [x] 2026-10-12 Version 2.13.1: Update-Meldung des Editors mit „Jetzt neu starten“, wenn er sich selbst
      aktualisiert hat (geprüft: alter Prozess endet, neuer startet mit derselben Datei)
- [x] 2026-10-12 Version 2.13.2: Editor-Knopf „Anwenden und beenden“ (geprüft: exe läuft mit Exit 0, Editor schließt sich)
- [x] 2026-10-13 Version 2.14.0: Bilder je Auflösung – Liste im Editor (gefundene Fassungen, eigene Zuordnungen,
      Verwendung je Monitor), `wallpaper.byResolution`, Auflösung im Namen des gewählten Bildes wird entfernt
      (exe: Ordnerfassungen, Zuordnung, fehlende Datei geprüft; Editor: Liste per Bildschirmfoto)
- [x] 2026-10-13 Version 2.14.1: die Liste „Bilder je Auflösung“ führt auch das Standardbild mit seiner
      tatsächlichen Auflösung an und vermerkt je Monitor das verwendete Bild; ein Bild für 1920 × 1080 steht fest direkt darunter
- [x] 2026-10-13 Version 2.14.2: der Hinweis „Rechner ausgeschlossen“ steht in einer eigenen orangen Zeile
      links unten über der Fußzeile (vorher rechts neben der Vorschau-Überschrift, dort verdrängt)
- [x] 2026-10-13 Version 2.15.0: Rechnergruppen (`hosts.groups`) – je Gruppe eigene Konfigurationsdatei, diese
      Konfiguration oder kein Panel; ersetzt White- und Blacklist (altes Format wird gelesen und umgewandelt);
      Editor: Gruppentabelle im Reiter „Rechner“ (exe: neun Fälle geprüft, Editor: Tabelle per Bildschirmfoto)
- [x] 2026-10-13 Version 2.15.0: fehlt das Bild ohne Auflösung im Namen, gilt die Fassung mit 1920x1080 im Namen
      als Standardbild; der Editor sagt bei der Auswahl, welche Datei als Standard gilt
- [x] 2026-10-13 Version 2.16.0: Balken für Prozentwerte (`bar` je Zeile, `colors.barUsed`/`barFree`,
      `panel.barHeight`) – Laufwerke, RAM, Akku; mit Text darunter, ohne Text statt des Werts (drei Fälle gerendert)
- [x] 2026-11-20 Version 2.22.2: `Build.ps1 -SignCertThumbprint` (optional `-TimestampServer`) signiert beide exe
      per Authenticode; Brückenversion signiert mit dem neuen Codesignatur-Zertifikat gebaut. Nebenbei:
      `powershell.exe -File .\Build.ps1` scheiterte, weil Windows PowerShell 5.1 `$PSScriptRoot` im param-Block leer lässt
- [x] 2026-11-28 Version 2.25.0: Inventar-Bericht (`report`, `--export-inventory`) – alle Werte je Rechner als JSON/CSV,
      lokal je Benutzer unter `%ProgramData%\BGInfo-Reloaded\inventory\<SID>.json` für einen Inventar-Agent
      und/oder je Rechner in einen Ordner; Editor-Abschnitt „Inventar-Bericht“
- [x] 2026-12-23 Aufgeräumt: Release-Läufe v2.2.0/v2.3.0 überholt (seit v2.23 wird jeder Lauf geprüft), Repo ist
      öffentlich, `aus-bginfo_ps.json` und alte Autostart-Tasks/Zustandsordner gibt es nicht mehr
- [x] 2026-12-23 Version 2.26.1: Technik-Update – .NET-Laufzeit in der exe 10.0.15 → 10.0.16 (Sicherheitspatches
      Dezember, Build mit SDK 11.0.101), System.Drawing.Common/System.Management 10.0.12 → 10.0.16; Ziel bleibt net10 (LTS);
      Signatur ab jetzt mit Zeitstempel (bleibt über das Ablaufdatum des Zertifikats hinaus gültig); getestet:
      `--update` aus GitHub und `--update-source` von einer 2.26.0-Kopie aus gegen das Release v2.26.1
- [x] 2027-01-02 Version 2.34.1: Editor – Versionsnummer in der Titelleiste direkt nach dem Namen („BGInfo-Reloaded
      Editor 2.34.1“); in der Fußzeile fiel sie bei Platzmangel als letzter Eintrag weg
- [x] 2027-01-02 Version 2.34.0: Editor – Profil kopieren („Profile“ → „Profil kopieren…“, in der Profilliste im Reiter
      „Rechner“ Knopf „Kopieren…“ und Kontextmenü); die Kopie übernimmt alle Abweichungen, Gruppen bleiben beim Original.
      Außerdem: Rechner-Simulator im Reiter „Rechner“ („Rechner prüfen“: Name/IP → Gruppe, Profil/Datei, Ausschluss,
      Listendateien eingeschlossen); zwei Profile vergleichen und Werte übernehmen („Profile vergleichen…“);
      Rückgängig/Wiederholen für die ganze Datei (Strg+Z/Strg+Y, 100 Schritte); neue Platzhalter `{bitlocker}`, `{tpm}`,
      `{defender}`, `{defendersig}`, `{activation}`, `{joinstate}`, `{mdm}`, `{wifi}`, `{wifisignal}`, `{vpn}`, `{proxy}`,
      `{pwdexpires}`, `{pwddays}`, `{certexpiry[:Filter]}`, `{certdays[:Filter]}`; Einträge im Windows-Ereignisprotokoll
      (`eventLog.level`, `--register-eventlog`); automatischer Kontrast (`colors.autoContrast`). Nicht geprüft:
      `{wifi}`/`{vpn}`/`{mdm}` mit echter Verbindung bzw. Intune, `{pwdexpires}` mit ablaufendem Kennwort, Eintragen der
      Ereignisquelle als Administrator, `{bitlocker}`/`{tpm}` auf Hardware mit TPM/BitLocker
- [x] 2027-01-01 Version 2.33.1: nur Release-Workflow – beide Release-Schritte wiederholbar (vorhandenes Release → Dateien
      ersetzen), Fehler als öffentliche Annotation; 2.33.0 kam nicht in `kw-releases` an, weil das Secret `RELEASE_TOKEN`
      im Repository noch fehlte
- [x] 2027-01-01 Version 2.33.0: Release-Workflow stellt jede Version zusätzlich als `bginfo-reloaded-v<Version>` in das
      gemeinsame Release-Repository `Kilowatt-W/kw-releases` (Secret `RELEASE_TOKEN`); Vorgabe von `update.repo` ist jetzt
      dieses Repository. Der GitHub-Updater nimmt das höchste Release mit passendem Tag (`v<x>`, `bginfo-reloaded-v<x>`)
      und der exe statt „latest“, prüft die SHA-256-Prüfsumme von GitHub und lädt nur in einen beschreibbaren Ordner.
      `update.auto` ohne `update.path` prüft `update.repo` automatisch höchstens alle 20 Stunden und installiert
      (openKAN 4ecfebbc)
- [x] 2026-12-28 Version 2.32.1: Editor – Reiter „Autostart und Werkzeuge“ aufgeteilt: neu „Update“ (Ordner, GitHub) und
      „Betrieb“ (Inventar-Bericht, Sperrbildschirm, HTTP, Terminalserver-Modus); jeder Tooltip nennt den Namen der Option
      in der Datei (z. B. `report.local`, abgeleitet aus dem Getter des Felds), Spaltenüberschriften der Tabellen ebenso;
      Auflösung des Sperrbildschirms als Auswahl gängiger Auflösungen (frei überschreibbar). Abgleich aller Optionen:
      alle im Editor, nur `configFormat` und Ecken/Rahmen/Titelschrift der Bereiche bewusst nur in der Datei
      (openKAN 8bd7256d)
- [x] 2026-12-25 Version 2.32.0: zweisprachig (Deutsch/Englisch) – Meldungen, Log, Hilfe, `--list-tags`, Kommentare
      der Konfiguration und Editor; Sprache aus `--language`, `language` der Konfiguration, sonst Anzeigesprache von
      Windows (Deutsch erkannt, sonst Englisch); Editor mit eigener Einstellung (nach Neustart) und Feld `language`.
      Ja/Nein-Werte als `true`/`false` (`{pendingreboot}`, `{secureboot}`, `{virtual}`), alte Bedingungen mit
      `ja`/`nein`/`aktiv`/`aus` gelten weiter; Werte von Windows in beiden Sprachen (`Domänencontroller`/`Domain
      controller`, `Konsole`/`Console`, `Sonstige`/`Other`, `WLAN`/`Wi-Fi`, `Standardprofil`/`Default profile`) –
      Anzeige nach Sprache, Bedingungen und Profilnamen treffen beide; Inventar-Bericht immer englisch (Schema 2)
      (openKAN 8c3e0ab3)
- [x] 2026-12-24 Doku: Kapitel „Verteilung: welcher Weg wofür“ in HOWTO (de/en) – Entscheidungstabelle (einzelner Rechner,
      viele Arbeitsplätze, Softwareverteilung, Terminalserver, Sperrbildschirm), Schreibrechte und Selbst-Update,
      Computerkonto für SYSTEM, Schritte nur mit eigenen Befehlen
- [x] 2026-12-24 Version 2.31.1: Cache von `--config` und `include` je Quelle (`config.<Kennung>.cache.json`,
      `include.<Kennung>.cache.json`) – vorher eine gemeinsame Datei, die bei einer nicht erreichbaren Quelle den Inhalt
      der zuletzt geladenen, womöglich anderen Datei lieferte. Zentrale Quellen per http, https und UNC samt Cache-Rückfall
      geprüft (`--config`, `include`, Rechnerlisten). Bildschirmfotos von Panel und Editor mit Demo-Werten in der
      README (`docs/screenshots/`)
- [x] 2026-12-24 Version 2.31.0: Gruppenrichtlinie – `Software\Policies\BGInfo-Reloaded` in HKLM und HKCU (Computer
      vor Benutzer): `ConfigPath` (nach `--config`, vor `BGINFORELOADED_CONFIG`), `UpdatePath`, `UpdateAuto`,
      `UpdateProgram`/`Editor`/`Config`/`Backgrounds`; ADMX/ADML (de-DE, en-US) unter `policies/`; Anzeige in
      `--task-status` und im Log; Editor mit Hinweisbalken und gesperrten Update-Feldern. Terminalserver-Modus:
      Dienst `BGInfo-Reloaded` (`--register-service`/`--unregister-service`, SYSTEM) rendert jede Sitzung bei Anmeldung,
      Wiederverbinden und alle `terminalServer.refreshMinutes` über einen kurzen Lauf in der Sitzung
      (`--session-render`, höchstens `maxParallel` gleichzeitig, ohne Sitzungen ohne Desktop); Werte des Rechners
      einmal je Durchlauf (`machine-values.json`, nur mit Besitzer SYSTEM/Administratoren); Update und Inventar im
      Dienst; abschaltbar bzw. erlaubbar: Sperrbildschirm, Verknüpfungen, Benutzer-Autostart, Update/Inventar je Sitzung
- [x] 2026-12-23 Version 2.30.0: Sperrbildschirm (`--lockscreen`, `--register-lockscreen-task` als SYSTEM beim
      Systemstart und alle 60 Minuten, `lockScreen.profile`/`resolution`/`scaling`, PersonalizationCSP, Gruppenrichtlinie
      hat Vorrang); `{http:URL|$.pfad}` (einfacher JSON-Pfad, URL-kodierte Platzhalter, je Lauf ein Abruf je Adresse,
      letzter Wert als Cache, Windows-Anmeldung nur an `http.windowsAuth`); `monitors.panel` = `Largest`/`External`
      (eingebauter Bildschirm über QueryDisplayConfig), `monitors.layouts` (Profil je Anordnung), `{monitorcount}`,
      `{externalmonitors}`; beschriftete Bereiche (`zones`). Editor: Tabellen für Bereiche und Regeln, Abschnitte
      „Sperrbildschirm“ und „Abrufe per HTTP“
- [x] 2026-12-23 Version 2.29.0: Systeminfos als Text – `--copy-info` (Zwischenablage, kurze Meldung), `--print-info`
      (Konsole), `--register-shortcut`/`--unregister-shortcut` (Verknüpfung „Systeminfos kopieren“ im Startmenü des
      Benutzers); Zeilen wie im Panel, auch auf Rechnern ohne Panel. Dazu Platzhalter aus dem Ereignisprotokoll:
      `{lastbsod}`, `{unexpectedshutdowns[:Zeitraum]}` (Kernel-Power 41), `{eventcount:Protokoll,Stufe,Zeitraum}`,
      `{lastevent:Protokoll,ID}` (System.Diagnostics.EventLog, Zeitlimit 15 s). Dazu Panel ausblenden: `--hide [Dauer]`,
      `--show`, `--toggle` (zweite Verknüpfung „Systeminfos aus-einblenden“), Zustand bis zur nächsten Anmeldung,
      `panel.hideInPresentation` (Präsentation/Vollbild, mit `--watch`), Knöpfe im Editor
- [x] 2026-12-23 Version 2.28.0: Logo und Bilder – Zeilenart `image` (Höhe, `align`, immer voll deckend) und frei
      positionierte `overlays` auf dem Hintergrund (Lage, Rand, Höhe, Deckkraft, `monitors`); Editor: „+ Bild“ und
      Overlay-Tabelle im Reiter „Hintergrund“
- [x] 2026-12-23 Version 2.27.0: QR-Code im Panel (`qr` je Zeile mit `label` darüber, `size`, `urlEncode`; QRCoder,
      gezeichnet mit ganzen Pixeln je Modul, schwarz auf weiß); Editor: Zeilenart „QR-Code“. Mit Decoder (100/125/150 %, screenFraction 6) und Handykamera geprüft
- [x] 2026-12-04 Version 2.26.0: Farbe je Bedingung (`colorWhen` je Zeile: `color`, `barColor`, `labelColor`, erste
      zutreffende Regel; bei Laufwerken je Laufwerk), Bedingungen mit Zahlenvergleich (`>`, `>=`, `<`, `<=`, auch für
      `when`), Platzhalter `{lastupdatedays}`; Editor: Feld „Farbe wenn“ mit Regel-Tabelle und Farbwähler
- [x] 2026-11-22 Version 2.24.0: offene Punkte aus dem Code-Review – Update aus dem Ordner prüft die Signatur (signierte
      Installation nimmt nur gültig signierte Fassungen desselben Herausgebers), `update.path`/`auto` aus `http://`-Quellen
      ignoriert; zentrale Quellen erst prüfen, dann cachen, HTML-Antworten und kaputtes JSON aus Netzquellen fallen auf den
      Cache zurück; `update.config` nur nach Prüfung; WMI mit Zeitlimit 15 s und Freigabe; GitHub-Update lädt neben die
      exe; Render-Sperre: Lauf auslassen statt parallel rendern; GDI+-Schriftliste einmal je Prozess
- [x] 2026-11-22 Version 2.23.0: Umstellung auf .NET 10 (LTS bis 2028-11; .NET 8 seit 2026-11-10 ohne Support),
      Single-File ohne Entpacken nach `%TEMP%`, Paket `Microsoft.Win32.Registry` entfernt, Release-Workflow auf
      .NET 10 und aktuelle Actions. Fixes aus dem Code-Review: `--update-source` baute den Editor statt der exe
      (erste gefundene .csproj) und konnte sich beim Lesen der Ausgabe verklemmen; Update-Tausch legt die alte exe
      zurück, wenn die neue nicht an ihren Platz kommt; Aufräumen nur noch eigener `.old`; Zeitlimit 15 min für
      Tasks ohne `--watch` (vorher blockierte ein hängender Lauf den Refresh-Task bis zur Abmeldung); gesperrte
      `original.txt` lässt den Lauf nicht mehr scheitern; kein Absturz, wenn Windows keinen primären Monitor meldet
- [x] 2026-10-22 Version 2.22.1: Editor zeigt in der Fußzeile den Rechnernamen und was er laut Rechnergruppen bekommt;
      orange Hinweis, wenn dieser Rechner ein anderes Profil bekommt als das bearbeitete (fehlte seit 2.19.0), Klick wählt es
- [x] 2026-10-22 Version 2.22.0: Autostart-Zustand im Editor (Fußzeile, Reiter „Autostart und Werkzeuge“ mit
      Details und Hinweisen bei Abweichungen) und `--task-status`
- [x] 2026-10-22 Version 2.21.1: Update scheiterte mit „Access … .exe.old is denied“, wenn die .old aus einem
      früheren Update noch lief (--watch-Instanz); dann wird die exe als `.<Zeitstempel>.old` abgelegt
- [x] 2026-10-22 Version 2.21.0: gemeinsame Zeilen für alle Profile (`"allProfiles": "Top"/"Bottom"`, im Profil grau
      und gesperrt); Mehrfachauswahl in der Zeilenliste, Kopieren von Zeilen und Feldern in mehrere Profile;
      Platzhalter `{profile}` (gewähltes Profil, sonst „Standardprofil“)
- [x] 2026-10-22 Version 2.20.0: Trennstrich als Zeilenart (`"separator": true`, `colors.separator`,
      `panel.separatorWidth`); Editor „+ Trennstrich“ und Umschalten bei Leerraum; enthält 2.19.1
- [x] 2026-10-22 Version 2.19.1: eigene Felder des Standardprofils gelten in jedem Profil (beim Zusammenführen
      gingen sie in Profilen ohne das Feld verloren, `null` wird bei Feldern ignoriert); im Profil grau mit
      Herkunft „Standardprofil“, Löschen nur im Standardprofil
- [x] 2026-10-21 Version 2.19.0: Profile in derselben Datei (`profiles`, nur Abweichungen vom Standardprofil,
      `"profile"` in der Gruppe; Gruppe ohne Angabe = Standardprofil, kein Panel nur mit `"mode": "Exclude"`,
      ältere Dateien über `configFormat` unverändert); Editor: Profilauswahl, Abweichungen gegenüber dem
      Standardprofil samt Zurücksetzen, Dateien als Profile übernehmen, Zeilen und Felder zwischen Profilen kopieren
- [x] 2026-10-14 Version 2.18.0: Editor – Teiler zwischen Zeilen und Platzhaltern, Vorschaubilder passen sich an
      (Teiler, Ausblenden, Doppelklick Originalgröße), Zahlenfelder wirken beim Tippen, „Datei wählen…“ für
      Pfad-Platzhalter, Feldbezeichnungen und Kopieren/Einfügen von Feldern; `panel.opacity`; Pfade in
      Anführungszeichen bei `file`/`filever`/`filetime`
- [x] 2026-10-13 Version 2.17.0: Update aus GitHub im Editor (Sync-Knopf neben dem Repository-Feld), Adresse des
      Repositorys als Vorgabe, volle Adresse wird verstanden, Editor als drittes Release-Asset (exe: aktuell und
      alter Stand 2.0.0 gegen v2.16.2 geprüft; Editor-Update erst nach dem ersten Release mit Editor-Asset prüfbar)
- [x] 2026-10-13 Version 2.16.2: „Aktualisieren“ ist grau, solange nichts Neueres bereitliegt; als neuer gilt auch
      dieselbe Version mit neuerem Datum und anderer Größe; Editor startet auch, wenn der Teiler nicht gezeichnet
      werden kann (GDI+-Fehler bei nicht benutzbarem Bildschirm)
- [x] 2026-10-13 Version 2.16.1: Editor-Knopf „Aktualisieren“ – Update-Ordner sofort prüfen und holen, mit Meldung
      und Neustart-Angebot; ein schon getauschtes, noch laufendes Programm wird nicht erneut ersetzt
- [x] 2026-10-13 Version 2.16.0: die ausgewählte Bilddatei gilt immer als Standardbild, auch mit Auflösung im
      Namen; der Editor trägt sie unverändert ein (vorher: Name ohne Auflösung, in der Liste rot „fehlt“)
- [x] 2026-10-01 Rendering von SixLabors ImageSharp auf `System.Drawing.Common` (GDI+, MIT)
      umgestellt – Entscheidung Rendering-Bibliothek damit erledigt, kein Lizenzthema mehr
