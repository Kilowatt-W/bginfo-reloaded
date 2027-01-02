# Projektkontext für Agenten

Diese Datei ist die maßgebliche Anleitung für Agenten (Claude Code liest sie über `CLAUDE.md`).
Lies zuerst `Übergabe.md` für die vollständige Entstehungsgeschichte (welche Alternativen verworfen
wurden, welche Bugs schon gefunden/gefixt wurden). Diese Datei hier ist die knappe Arbeitsanleitung
für Änderungen am Code.

## Was dieses Repo ist

**bginfo-reloaded** (Produktname „BGInfo-Reloaded“, bis Version 1.4.0 „BgInfoNative“): Ersatz für
Sysinternals BGInfo – Systeminfos auf dem Desktop-Wallpaper.

**Schreibweise:** nach außen überall „BGInfo-Reloaded“ mit Bindestrich (exe-Namen, `.csproj`,
`BGInfo-Reloaded.json`, Ordner unter `%LOCALAPPDATA%`/`%ProgramData%`, Aufgabennamen). Ausnahmen, die
so bleiben müssen: der C#-Namespace `BgInfoReloaded` (Bindestrich dort nicht erlaubt) und die
Umgebungsvariable `BGINFORELOADED_CONFIG`.

- **`src/`** – die verteilte Anwendung `BGInfo-Reloaded.exe` (.NET 10, fensterlos): Wallpaper rendern
  via System.Drawing/GDI+, Systeminfos via WMI, Scheduled Task via `schtasks.exe`, Selbst-Update
  via GitHub Releases oder `git clone`/`git pull` + Neubau.
- **`editor/`** – `BGInfo-Reloaded-Editor.exe`, grafischer Editor für die `BGInfo-Reloaded.json` (wird nicht
  verteilt).
- **`NOTICE.md`** – Herkunft des Quellcodes und der Vorbilder; bei neuen Fremdanteilen ergänzen.

- **`icons/`** – Programm-Icons, per `ApplicationIcon` in beide Projekte eingebettet; der Editor
  holt sein Fenster-Icon zur Laufzeit aus der eigenen exe.
- **`backgrounds/`** – Demo-Hintergründe je Auflösung; die Beispielkonfiguration verweist darauf.
  Ein `background.jpg` ohne Auflösung gibt es dort absichtlich nicht (siehe
  `WallpaperState.ResolveResolutionVariant`: dann gilt `background_1920x1080.jpg` als Standardbild,
  erst ohne dieses das am besten passende Bild).

Hinweise, die nur für den Entwicklungsrechner gelten (lokaler Projektordner, Dateisynchronisation,
Aufgabenverwaltung), stehen in `CLAUDE.local.md` – die Datei wird nicht eingecheckt. In dieses
Repository gehören **keine** Firmen-, Domänen-, Rechner- oder Benutzernamen und keine echten
Server- oder Sharepfade: Beispiele immer mit `\\fileserver.example.com\share\…`, `FIRMA\benutzer`,
`firma.local`. Vor jedem Commit den Diff daraufhin prüfen (die Git-Historie ist seit 2.9.1 bereinigt).

Die frühere zweite Lösung (`powerbginfo/`, Setup-Skripte für EvotecIT/PowerBGInfo) ist nicht mehr
Teil des Repos. Rückwärtskompatibilität zu den alten Namen (Zustandsordner, Aufgaben,
Umgebungsvariable) gibt es bewusst nicht – der Nutzer hat sie ausdrücklich abgelehnt.

## Build & Test

```bash
# .NET SDK 10 (oder neuer) wird gebraucht (auch zum Cross-Compilen von Linux/macOS aus moeglich):
cd src
dotnet build -c Release
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o ../publish_tmp
```

Ergebnis ist eine ~39 MB `BGInfo-Reloaded.exe` (PE32+, win-x64). **Cross-Kompilieren von Linux aus
funktioniert nachweislich** (wurde in der Entwicklungsumgebung so gemacht) – NuGet lädt automatisch
die win-x64-Runtime-Pakete, kein Windows-Host zum Bauen nötig.

Für PowerShell-Syntaxprüfung ohne echtes Windows (funktioniert unter Linux mit installiertem
`pwsh`):
```bash
pwsh -NoLogo -NoProfile -Command '
  $errors = $null; $tokens = $null
  [System.Management.Automation.Language.Parser]::ParseFile("pfad/zur/datei.ps1", [ref]$tokens, [ref]$errors)
  $errors
'
```

Für einen groben Laufzeit-Smoketest der .exe ohne echtes Windows: `wine BGInfo-Reloaded.exe --help`
funktioniert überraschend gut für CLI-Pfade (Argumentparsing, Fehlermeldungen), aber **nicht** für die
eigentliche WMI-/Wallpaper-Funktionalität (Wine hat dafür keine echte Implementierung) – dafür ist
echtes Windows nötig, das in dieser Entwicklungsumgebung nicht zur Verfügung stand.

## Wichtige Stolperfallen (bitte nicht versehentlich rückgängig machen)

- **Rendering läuft über `System.Drawing.Common` (GDI+, MIT), nicht mehr über SixLabors ImageSharp**
  (umgestellt am 2026-10-01). Nicht zu ImageSharp zurückwechseln: Es steht unter der "Six Labors
  Split License" (ab 1 Mio. USD Jahresumsatz kostenpflichtig), und ab `ImageSharp.Drawing` 3.x
  bricht der Build ohne Lizenzschlüssel mit "No Six Labors license found" ab. Seitdem gibt es keine
  bewusst gepinnten Pakete mehr – alle Abhängigkeiten dürfen auf den neuesten Stand.
- **GDI+-Eigenheiten in `WallpaperRenderer.cs`**: Schriftgröße in `GraphicsUnit.Pixel` (sonst hängt
  sie von der DPI-Angabe des Hintergrundbilds ab), Messen und Zeichnen mit demselben
  `StringFormat.GenericTypographic` (sonst stimmen die automatischen Spaltenbreiten nicht), Bild über
  Stream in eine eigene 32-Bit-Bitmap kopieren (sonst bleibt die Quelldatei gesperrt). GDI+ liest
  kein WebP – dann greift der einfarbige Hintergrund.
- **Panel-Layout (`WallpaperRenderer.Measure`/`PanelLayout`)**: alle Maße des Panels hängen an einem
  Skalierungsfaktor. Bei `panel.screenFraction` wird zuerst in normaler Größe gemessen und dann mit
  Zielbreite/Naturbreite skaliert (mit Nachverkleinerung, weil Textbreiten nicht exakt linear
  wachsen). Neue Maße deshalb in `Measure` aufnehmen und mit `scale` multiplizieren, nicht mit der
  DPI. `margin` wird absichtlich nur mit der DPI skaliert. Texte immer über `DrawTextIfAny` in ein
  Rechteck zeichnen – so werden sie mit „…“ gekürzt statt über das Panel hinauszulaufen. Mit
  `panel.textOverflow = Wrap` wird stattdessen umbrochen; die Höhe jeder Zeile steht dann in
  `rowHeights` (nicht mehr `layout.LineHeight` allein). Bei `screenFraction` wird nie umbrochen.
  Balken (`bar` einer Zeile, `InfoLine.Bar`, `DrawBar`): mit Text kommt die Höhe über
  `PanelLayout.BarBlock` zur Zeile dazu, ohne Text nicht – deshalb steckt sie in `LineHeight`.
  Rahmen (`border`, `DrawBorders`) liegen absichtlich im vorhandenen Innen- und Zeilenabstand und
  verändern die Maße des Panels nicht – sie richten sich nach den tatsächlich gezeichneten Zeilen.
- **TargetFramework ist `net10.0-windows`** (seit 2.23.0, vorher `net8.0-windows`; .NET 8 ist seit
  2026-11-10 ohne Support), nicht `net10.0` – das schaltet den
  `SupportedOSPlatform("windows")`-Analyzer sauber frei für die WMI/Registry/P-Invoke-Aufrufe, ohne
  eine echte Windows-Desktop-SDK-Abhängigkeit (WPF/WinForms) zu brauchen. Nicht auf `net10.0` zurück
  ändern, sonst tauchen CA1416-Warnungen für jeden Windows-API-Aufruf auf. Beim nächsten Wechsel
  (.NET 12 LTS, Ende 2027) Workflow (`dotnet-version`) und die Paketversionen mitziehen. .NET 11 (STS) bringt
  nichts: gleiches Support-Ende 2028-11-14 wie .NET 10.
- **Self-contained: die Laufzeit kommt vom Build-SDK.** Die exe enthält die .NET-Laufzeit, die das SDK beim
  `dotnet publish` als neueste kennt (2.26.0 mit SDK 11.0.100: 10.0.15; 2.26.1 mit SDK 11.0.101: 10.0.16).
  Monatliche .NET-Sicherheitspatches erreichen die Clients also nur über ein aktuelles SDK auf dem
  Build-Rechner und einen neuen Build. Der Release-Workflow holt mit `dotnet-version: 10.0.x` immer das neueste.
- **Single-File ohne `IncludeAllContentForSelfExtract`** (seit 2.23.0): die Assemblys laufen aus dem
  Speicher, nicht mehr aus einem Entpackordner unter `%TEMP%` (SDK-Warnung NETSDK1244, schnellerer
  Start). `AppContext.BaseDirectory` zeigt trotzdem nicht verlässlich auf den Programmordner – weiter
  `Environment.ProcessPath` nehmen.
- **Pakete**: `Microsoft.Win32.Registry` ist Teil der Laufzeit (kein Paket mehr). Der Editor
  referenziert `System.Drawing.Common` nicht selbst – es kommt mit Windows Forms (sonst NU1510).
- **Scheduled Tasks laufen bewusst NICHT als SYSTEM** (`AppTaskScheduler`/`TaskScheduler.cs` bzw.
  `03-Register-BGInfoTask.ps1`) – SYSTEM hat keine interaktive Desktop-Session und kann daher kein
  sichtbares Wallpaper setzen. Immer `LogonType Interactive` / `/IT /RU <User>` verwenden. Ausnahmen, die
  trotzdem nie selbst ein Wallpaper setzen: der Sperrbildschirm-Task und der Dienst des Terminalserver-Modus
  (startet den Lauf im Token des Benutzers in dessen Sitzung) – siehe unten.
- **`WallpaperState.cs` merkt sich das Original-Wallpaper** (`%LOCALAPPDATA%\BGInfo-Reloaded\original.txt`),
  damit jeder Lauf vom sauberen Original aus rendert statt Text auf Text zu stapeln. Beim Ändern der
  Render-Logik darauf achten, dass dieser Mechanismus nicht umgangen wird.
- **Font-Fallback in `WallpaperRenderer.cs`** (`CreateFontSafe`) hat eine Kette
  (Consolas → Segoe UI → Tahoma → Arial → Verdana → erste verfügbare Systemschrift → klare
  Fehlermeldung). Das ist kein Overengineering, sondern ein real reproduzierter Bug-Fix: auf einem
  System ganz ohne installierte Schriftarten (z.B. schlankes Windows Server Core, unter Wine
  reproduziert) crashte die ursprüngliche Fassung mit einer kryptischen Fehlermeldung. Die Kette
  prüft ausdrücklich gegen `InstalledFontCollection`, weil GDI+ eine unbekannte Schrift sonst
  stillschweigend durch "Microsoft Sans Serif" ersetzt.
- **Selbst-Update aus einem Ordner (`FolderUpdater.cs`, `update.path`/`update.auto`)**: vergleicht
  die Dateiversion der exe im Ordner mit der eigenen, kopiert erst vollständig neben die eigene exe
  (`.new`) und tauscht dann über `ExecutableSwap` – nie direkt vom Share über die laufende Datei.
  Läuft eine `.old` aus einem früheren Update noch (z. B. die `--watch`-Instanz des Autostarts),
  lässt sie sich nicht löschen; `Replace` legt die exe dann als `<exe>.<Zeitstempel>.old` ab, und
  `CleanupOldBinary` räumt die eigenen `*.exe*.old` auf (eigener Name oder `BGInfo-Reloaded*`). Scheitert
  das Hinlegen der neuen Datei, legt `Replace` die alte zurück.
  **Signaturprüfung (seit 2.24.0, `CodeSignature.cs`, `FolderUpdater.RejectedSignature`)**: ist die
  installierte exe gültig signiert (WinVerifyTrust, ohne Sperrlistenabfrage), muss die `.new` gültig
  und mit gleichem Zertifikats-Subject signiert sein – geprüft wird die lokale Kopie, nicht die Datei
  auf dem Share (sonst Austausch zwischen Prüfen und Kopieren möglich). Unsignierte Installationen
  nehmen weiter alles. Nur beim Ordner-Update, nicht beim GitHub-Update (Release-Assets unsigniert).
  `X509Certificate.CreateFromSignedFile` ist SYSLIB0057 – bewusst unterdrückt, es gibt keinen Ersatz.
  `update.config` geht über `.new` + `AppConfig.FromJson` (`ValidateConfigFile`), nie direkt.
  `update.path`/`auto` aus einer `http://`-Quelle verwirft `IgnoreUpdateFromInsecureSource` – nur für
  den Lauf (`Load`, `LoadWithoutInclude(…, forRun: true)` bei `--update`), nie beim Exportieren.
  Eingespielt wird eine höhere Version – oder dieselbe Version, wenn die Datei im Ordner jünger ist
  und eine andere Größe hat (neu gebaut ohne erhöhte Nummer); nie eine ältere. Der automatische Weg in `RunOnceLocked` läuft nicht bei
  `--preview` und darf den Lauf nie scheitern lassen (nur Warnung). `--update` ohne `--repo` nimmt
  zuerst `update.path`, dann `update.repo`, dann das gemerkte GitHub-Repository. Was aus dem Ordner
  geholt wird (verglichen wird mit den Dateien im Programmordner, nicht mit dem laufenden Prozess –
  `FolderUpdater.Run` läuft so auch im Editor, der es beim Start aufruft und das Ergebnis als
  Meldung zeigt; beide exe werden per Umbenennen getauscht, auch wenn sie gerade laufen), steuern
  `update.program`/`editor` (nach Dateiversion) und `update.config`/
  `backgrounds` (nach Änderungsdatum, `SyncFile`: nur neuere oder fehlende Dateien, nie löschen).
  Den automatischen Weg bündelt `EntryPoint.RunAutomaticUpdate` (auch für den Dienst): Ordner, sonst
  `update.repo` über `GitHubUpdater.RunAutomatic` – höchstens alle 20 h (`AutomaticInterval`, Zeitpunkt in
  `github-update-check.txt`, auch nach einem Fehlschlag geschrieben; Rate-Limit von GitHub: 60 anonyme
  Abfragen je Stunde und Anschluss). Die Dateinamen stehen als Konstanten in `FolderUpdater`; die Tooltips im
  Editor benutzen dieselben.
- **Update aus GitHub**: `update.repo` hat als Vorgabe (seit 2.33.0) das gemeinsame Release-Repository
  `Kilowatt-W/kw-releases` (`UpdateConfig.DefaultRepo`); leer muss als `""` gespeichert werden, sonst käme die
  Vorgabe zurück. Dort liegen Releases mehrerer Werkzeuge: `GitHubUpdater.FindReleaseAsync` nimmt deshalb nicht
  `releases/latest`, sondern das höchste Release (ohne Entwurf/Vorabversion) mit Tag `v<x>`, `<x>` oder
  `bginfo-reloaded-v<x>` (`ParseVersion`, `ReleaseTagPrefix`) und Asset `BGInfo-Reloaded.exe`. Den Tag-Vorsatz
  setzt der Schritt „In kw-releases veroeffentlichen“ in `release.yml` (Secret `RELEASE_TOKEN`) – beide
  zusammen ändern. Der Download prüft `digest` (SHA-256), wenn GitHub ihn liefert, und legt die `.new` vor dem
  Laden an (nicht beschreibbarer Programmordner → kein Download).
  Der Editor übergibt der exe die Kurzform (`GitHubUpdater.NormalizeRepo`), weil eine ältere exe die
  volle Adresse nicht versteht.
- **`--update` (GitHubUpdater.cs) erwartet ein Release-Asset, das exakt `BGInfo-Reloaded.exe` heißt.**
  Wird der Dateiname im Release-Workflow geändert, muss `AssetName` in `GitHubUpdater.cs`
  mitgezogen werden.

- **Konfiguration (`AppConfig.cs`, `ValueResolver.cs`)**: Panel-Inhalt und -Layout kommen aus
  `BGInfo-Reloaded.json` (Suchreihenfolge und Platzhalter siehe `HOWTO.md`; die Datei ohne Angabe
  bestimmt allein `AppConfig.FindDefaultFile()` – Startverzeichnis, dann exe-Ordner, dann
  `%ProgramData%` – und gilt für exe und Editor gleich). Die eingebauten
  Standardwerte in `AppConfig` müssen ohne Datei weiter ein vollständiges Panel ergeben. Den
  exe-Ordner über `Environment.ProcessPath` bestimmen, **nicht** `AppContext.BaseDirectory` – das
  zeigt bei Single-File mit Self-Extract ins Temp-Entpackverzeichnis.
- **Erster Start (`AppConfig.TryCreateInitialFile`/`CreateInitial`, `WallpaperState.AdoptCurrentWallpaper`)**:
  gibt es gar keine Konfiguration, kopiert die exe (nicht bei `--preview`) bzw. der Editor (bei
  „Standard-Konfiguration erstellen“) das gesetzte Wallpaper nach `backgrounds\background_user.*`
  neben die Konfiguration und trägt es relativ ein; `wallpaper.originalPath` ist reine Anzeige.
  Der Name `background_user` ist vom Nutzer so gewünscht. Nie vorhandene Dateien überschreiben,
  und ein Fehlschlag (Ordner schreibgeschützt) darf den Lauf nicht verhindern.
- **Datums- und Zahlenformat (`ValueFormat.cs`, `format` in der Konfiguration)**: beide Programme
  rufen als Erstes `ValueFormat.PinInvariantCulture()` auf – `InvariantGlobalization` ist seit 2.10.0
  aus (Kulturdaten für `format.culture`), ohne das Festlegen würde alles plötzlich der Kultur von
  Windows folgen (Komma statt Punkt). Datums- und Zahlenwerte von Platzhaltern immer über
  `ValueFormat.FormatDate/FormatDateTime/FormatNumber` ausgeben, nie mit festem Format. Die
  Einstellungen gelten je Thread; der `ValueResolver` setzt sie vor jedem `Expand`.
- **Signieren (`Build.ps1 -SignCertThumbprint`, seit 2.22.2)**: nur lokal, der Fingerabdruck kommt
  ausschließlich als Parameter (keine Einstellungsdatei im Repo, weil das Zertifikat Firmennamen
  trägt; welches Zertifikat, steht in `CLAUDE.local.md`). Der Release-Workflow baut unsigniert.
  Immer mit `-TimestampServer` signieren (seit 2.26.1): ohne Zeitstempel wird die Signatur aller
  verteilten exe mit Ablauf des Zertifikats ungültig, und das Ordner-Update vergleicht Signaturen.
  `$OutputDirectory` wird erst im Rumpf vorbelegt – Windows PowerShell 5.1 lässt `$PSScriptRoot`
  im param-Block bei `-File` leer.
- **`src/nuget.config`** bindet nuget.org projektlokal ein, weil auf dem
  Windows-Entwicklungsrechner global nur die "Visual Studio Offline Packages" konfiguriert sind.
- **`OutputType` ist `WinExe`**, nicht `Exe` – sonst blitzt bei jedem Lauf des Scheduled Tasks ein
  Konsolenfenster auf. `Program.cs` ruft dafür `AttachConsole` auf, aber nur wenn stdout nicht
  bereits umgeleitet ist (sonst geht die Ausgabe von `> datei` verloren). Die Shell wartet nicht auf
  eine GUI-exe: in Skripten `Start-Process -Wait -PassThru` bzw. `start /wait` für den Exit-Code.
  Weil der Prompt der Shell schon vor unserer Ausgabe steht, legt `ReleaseParentConsole()` am Ende
  ein Enter in den Eingabepuffer der Konsole (`WriteConsoleInput` auf `CONIN$`) – nur wenn
  `AttachConsole` gelungen ist. Nicht entfernen, sonst wirkt die Konsole wieder wie eingefroren.
  Umgeleitete Ausgabe wird über eigene UTF-8-Writer geschrieben (sonst ANSI-Codepage, Umlaute
  kaputt); nicht über `Console.OutputEncoding` lösen – das will die Codepage einer Konsole umstellen.
  Texte für Benutzer dürfen Umlaute enthalten.
- **`RunLog.cs`** hängt sich per `Console.SetOut/SetError` an die Konsolenausgabe und schreibt sie
  nach `%LOCALAPPDATA%\BGInfo-Reloaded\bginfo.log` (einzige Fehleranzeige im Task-Betrieb). Meldungen
  deshalb weiter über `Console.WriteLine`/`Console.Error.WriteLine` ausgeben, dann landen sie
  automatisch im Log.
- **Auflösung/DPI**: `WallpaperInterop.EnableDpiAwareness()` muss in `Main` vor jeder Abfrage von
  Auflösung oder DPI laufen, sonst meldet Windows bei Skalierung virtuelle Pixel. DPI immer über
  `GetPrimaryScreenDpi()` (pro Aufruf frisch) lesen, nicht über `GetDpiForSystem` – der Systemwert
  ändert sich für eine laufende `--watch`-Instanz nicht.
- **Mehrmonitor** (`monitors.mode = PerMonitor`, Standard): gesetzt wird über `IDesktopWallpaper`
  (COM), mit Rückfall auf `SystemParametersInfo`. Dabei gilt: (1) die Ausgabedatei braucht je Lauf
  einen neuen Namen (`WallpaperState.NewMonitorOutputPath`), sonst lädt die Shell nicht neu;
  (2) danach steht in der Registry nur `Themes\TranscodedWallpaper` – den aktuellen Pfad deshalb
  über `WallpaperInterop.GetCurrentWallpaperPath()` (fragt zuerst die Shell) holen und eigene
  Ausgaben über `IsOwnOutput` ausschließen, sonst wird das eigene Bild als "Original" gemerkt.
  Der Entwicklungsrechner hat nur einen Monitor: echte Mehrmonitor-Zuordnung ist ungetestet.
- **`--unregister-task`** beendet den Task (`/End`) vor dem Löschen – `/Delete` allein lässt eine
  laufende `--watch`-Instanz weiterlaufen (real beobachtet).
- **`--watch`** darf nicht auf `SystemEvents.UserPreferenceChanged` reagieren: das eigene Setzen des
  Wallpapers löst dieses Ereignis aus und ergäbe eine Endlosschleife. Nur `DisplaySettingsChanged`
  plus Zustandsvergleich (`WallpaperInterop.GetDisplayState()`, über alle Monitore).
- **Scheduled Tasks werden per XML angelegt** (`TaskScheduler.cs`), nicht mit `/SC`-Schaltern – nur
  so lassen sich Akkubetrieb-Sperre und 72-Stunden-Limit abschalten. Reihenfolge der XML-Elemente
  folgt dem Task-Schema, nicht umsortieren.
- **Editor (`editor/`)**: eigenes WinForms-Projekt, bindet `..\src\*.cs` außer
  `Program.cs` ein – Änderungen in `src/` müssen deshalb auch mit `UseWindowsForms` kompilieren
  (implizite `using System.Windows.Forms`/`System.Drawing`: keine mehrdeutigen Typnamen wie `Timer`
  einführen). Nach Änderungen an `AppConfig` beide Projekte bauen und neue Optionen in `MainForm.cs`
  ergänzen. Der Editor wird nicht verteilt.
- **Serialisierung (`AppConfig.JsonOptions`)**: `WhenWritingNull`, nicht `WhenWritingDefault` –
  mehrere Optionen haben Standardwerte ungleich `false`/0/erster Enum-Wert; mit `WhenWritingDefault`
  ginge z.B. `scaleWithDpi: false` oder `fit: None` beim Speichern verloren.
- **Welches Bild ein Monitor bekommt**, entscheidet allein `AppConfig.ResolveWallpaperFor` (eigene
  Zuordnung aus `wallpaper.byResolution`, dann Datei mit Auflösung im Namen, dann Standardbild (die
  eingetragene Datei selbst – auch mit Auflösung im Namen; sonst die Datei ohne Auflösung, sonst die
  Fassung mit 1920x1080 – `WallpaperState.FindDefaultImage`; gesucht wird immer unter dem Namen ohne
  Auflösung, `StripResolutionSuffix`), dann
  am besten passende Fassung) – exe, Editor-Vorschau und die Liste im Editor fragen dieselbe Stelle.
  Gefundene Dateien werden nie in die JSON geschrieben, nur die eigenen Zuordnungen.
- **Relative Pfade** in der Konfiguration (`wallpaper.path`) gelten relativ zu
  `AppConfig.BaseDirectory` (Ordner der Konfigurationsdatei) – immer über
  `ResolveWallpaperPath()` auflösen, nie über das Arbeitsverzeichnis.
- **Rechnergruppen (`HostsConfig.Groups`, seit 2.15.0)**: die Gruppen werden von oben nach unten
  geprüft, die erste passende entscheidet – Profil (`profile`), eigene Datei (`config`), sonst das
  Standardprofil; kein Panel nur mit `mode: Exclude` (`HostGroup.Excludes`). `AppConfig.Load` leitet über
  `ResolveGroupConfig` auf die Gruppendatei um (Cache je Quelle, keine Verschachtelung: `hosts` der
  Gruppendatei wird verworfen), sonst über `ResolveGroupProfile` auf das Profil; der Editor öffnet
  Dateien direkt und leitet nie um. Das frühere
  Format (`include`/`exclude` samt Listendateien) wird beim Laden über `MigrateLegacyLists` in
  Gruppen umgewandelt – die alten Eigenschaften sind danach `null` und werden nicht mehr geschrieben.
- **Profile (`AppConfig.Profiles`, seit 2.19.0)**: je Profil ein `JsonObject` nur mit den Abweichungen
  vom Standardprofil (der Datei ohne `profiles`). `WithProfile` setzt zusammen (`MergeInto`: Blöcke
  der obersten Ebene Wert für Wert, alles darunter und Listen als Ganzes), `StoreProfile`/`Diff`
  rechnen zurück – beide genau eine Ebene tief halten, sonst gehen z. B. Feldbezeichnungen verloren.
  Eigene Felder (`IsInheritedBlock`) gelten in jedem Profil: `Diff` schreibt dort kein `null`, und
  `MergeInto` übergeht `null` (Dateien von 2.19.0 enthalten solche Einträge). Zeilen mit
  `ItemConfig.AllProfiles` (nur im Standardprofil sinnvoll) setzt `WithProfile` vor bzw. hinter die
  eigenen Zeilen eines Profils; `StoreProfile` nimmt sie dafür vor dem Vergleich heraus. Kopien von
  Zeilen verlieren die Markierung (sonst stünden sie doppelt). Die Zeilenliste im Editor ist
  `MultiExtended` und selbst gezeichnet (`SetUpSharedItems`); `SelectedIndex` ist dort die erste
  markierte Zeile, und das Ersetzen eines Eintrags hebt seine Markierung auf (`SetSelected` danach).
  `configFormat`, `hosts`, `profiles` (`FileOnlyKeys`) gelten nur für die Datei. Fehlt
  `configFormat` beim Lesen (Datei vor 2.19), macht `UpgradeFromFormat1` aus Gruppen ohne
  `config` `mode: Exclude` – früher hieß das „kein Panel“. Der Editor schreibt für Profil und
  Standardprofil `mode: ThisConfig`, damit ältere exe wenigstens das Standardprofil zeigen. Im Editor
  ist `_root` die Datei, `_config` das gewählte Profil (im Standardprofil dasselbe Objekt; `Hosts`
  ist immer das Objekt von `_root`); vor Speichern und Profilwechsel `CommitProfile()`, nach
  Änderungen am Standardprofil aus einem Profil heraus `RebuildProfile()`. Profilcode steht in
  `editor/MainForm.Profiles.cs`.
- **Einträge der Gruppen**: ein Eintrag ist Namensmuster oder IPv4-Angabe (Adresse, CIDR,
  Bereich). `TryParseAddressRange` ist absichtlich streng (vier Zahlen mit Punkten), damit Namen wie
  `pc-10` Namensmuster bleiben. Wer prüft, ob ein Eintrag auf den Rechner passt, nimmt
  `MatchesMachine` (nicht `Matches`) – so gelten IP-Angaben auch in `onlyOn`/`notOn`. Wird ein
  Standardkommentar in `ConfigWriter` umformuliert, den alten Text in `FormerComments` eintragen.
  Listen aus `matchFile` einer Gruppe liegen nur zur Laufzeit in `MatchFromFile`
  (`[JsonIgnore]`) – wie bei `include` ruft `AppConfig.Load` das Einlesen
  (`ResolveHostFiles`) selbst auf, der Editor nur auf der Vorschau-Kopie. Der Cache je Listendatei
  trägt eine Kennung der Quelle im Namen, damit nie der Inhalt einer anderen Datei als Ersatz dient.
  Listen immer über `HostsConfig.Normalize` bereinigen (Doppelte, Leerzeilen).
- **Eigene Felder (`FieldMap`)**: `AppConfig.Fields` ist ein `Dictionary<string,string>` mit
  zusätzlichen `Labels`; `FieldMapConverter` liest die Kurzform `"name": "{…}"` und die Form
  `"name": { "value": …, "label": … }` und schreibt die Objektform nur, wenn eine Bezeichnung da ist.
  Wer Felder neu zusammenstellt, nimmt `new FieldMap()` und überträgt die Labels.
- **Editor-Teiler (`SplitContainer`)**: `Panel1MinSize`/`Panel2MinSize` nie im Initialisierer setzen –
  vor dem ersten Layout ist der Container winzig, Windows Forms wirft dann beim Start (`SetMinSizes`
  im Load-Handler). Teilerstellungen und Vorschau-Schalter merkt sich der Editor in
  `%LOCALAPPDATA%\BGInfo-Reloaded\editor-layout.txt`.
- Eingebaute Platzhalter stehen nur in `ValueResolver.BuiltIns`; `--list-tags` (`TagList.cs`) liest
  dieselbe Liste.
- **Inventar-Bericht (`InventoryReport.cs`, `report`, `--export-inventory`, seit 2.25.0)**: das JSON-Schema
  ist eine Schnittstelle (ein Inventar-Agent liest `%ProgramData%\BGInfo-Reloaded\inventory\<SID>.json`) –
  Felder nur ergänzen, bei geänderter Bedeutung `SchemaVersion` erhöhen und die Tabelle in HOWTO (de/en)
  nachziehen. Lokal je Benutzer eine Datei (unter ProgramData darf ein Benutzer fremde Dateien nicht
  ändern). Werte über einen eigenen `ValueResolver(config, new FormatConfig())` – neutral, unabhängig von
  `format`; `n/a`/leer = `null`. Geschrieben in `RunOnceLocked` auch beim Ausschluss mit `Skip`, nie bei
  `--preview`; Fehler nur als Warnung. `--export-inventory` schreibt nie auf die Konsole (Kopfzeile und
  Meldungen machten das JSON ungültig).
- **WMI nur über `ValueResolver.QueryWmi`** (seit 2.24.0): Zeitlimit 15 s je Ergebnis, jedes Objekt
  wird nach Gebrauch freigegeben. Keine eigenen `ManagementObjectSearcher` mehr anlegen – ohne Limit
  blockiert ein hängender Provider den Lauf, ohne Freigeben wachsen `--watch` und Editor. Im Editor
  heißt `EnumerationOptions` mehrdeutig (System.IO) – voll qualifizieren.
- **Zentrale Quellen und Cache** (`AppConfig.LoadFile`, `ResolveGroupConfig`, `ResolveInclude`): erst
  einlesen/prüfen, dann cachen. `IsUnavailable` entscheidet, wann der Cache einspringt – bei
  Netzquellen (URL, UNC) auch bei unlesbarem Inhalt, bei lokalen Dateien nur, wenn sie fehlen.
  `ReadSource` behandelt eine HTML-Antwort als „nicht erreichbar“ (Captive-Portal). Jeder Cache gehört zu genau
  einer Quelle (`AppConfig.SourceCacheFile`, Kennung aus der Quelle im Dateinamen) – bis 2.31.0 waren `--config`
  und `include` je eine gemeinsame Datei und lieferten beim Ausfall den Inhalt der zuletzt geladenen anderen Quelle.
- **Render-Sperre** (`RunOnce`, Mutex `Local\BGInfo-Reloaded.Render`): ohne Sperre nach 30 s wird der
  Lauf übersprungen, nur `--preview` darf trotzdem laufen.
- **Eigene Felder und zentrale Datei**: `fields` (benannte Platzhalter) gehen über den Konstruktor in
  den `ValueResolver` – wer Texte der Konfiguration auflöst, muss `new ValueResolver(config)`
  benutzen. `AppConfig.ResolveInclude()` mischt Felder und Zeilen der `include`-Datei in das
  Laufzeitobjekt; `AppConfig.Load` ruft das selbst auf. Im Editor nur auf der Vorschau-Kopie
  aufrufen, nie auf `_config` – sonst landen die zentralen Felder beim Speichern in der lokalen Datei.
  Zeilenfilter (`onlyOn`, `notOn`, `when`) wertet `SystemInfoCollector.Applies` aus.
- **Bedingungen und Farbregeln** (`SystemInfoCollector.EvaluateCondition`, seit 2.26.0): der erste
  Operator außerhalb von `{…}` entscheidet – `=`/`!=` vergleichen Text mit `*`/`?`, `>`/`>=`/`<`/`<=`
  Zahlen (`ParseNumber`: erste Zahl im Text; ohne Zahl nicht erfüllt). `colorWhen` (`ColorRule`) nimmt
  dieselbe Auswertung über `MatchColor`, bei `drives` mit `FormatDrive` je Laufwerk; die Farben reisen
  als `InfoLine.Colors` zum Renderer (leer = Panel-Farbe, `panel.opacity` gilt). Der Inventar-Bericht
  gibt die Farben nicht aus.
- **QR-Code-Zeilen** (`ItemConfig.Qr`/`Size`/`UrlEncode`, `LineKind.Qr`, seit 2.27.0): QRCoder (MIT) liefert nur
  die Modulmatrix (`QrMatrix.TryCreate`, Fehlerkorrektur M, Ruhezone inklusive); gezeichnet wird selbst
  (`WallpaperRenderer.DrawQrCode`) – ganze Pixel je Modul (mindestens 2, `PanelLayout.QrSide`), ohne
  Kantenglättung, immer schwarz auf weiß und voll deckend (bewusst ohne `panel.opacity`). Die Beschriftung steht
  zentriert darüber. `urlEncode` kodiert nur eingesetzte Werte (`ValueResolver.Expand(text, encode)`). Der
  Inventar-Bericht gibt QR-Zeilen nicht aus. Der Editor braucht das Paket ebenfalls (er bindet `src\*.cs` ein).
- **Bilder (`ItemConfig.Image`/`Height`/`Align`, `LineKind.Image`, `AppConfig.Overlays`, seit 2.28.0)**: geladen
  über `WallpaperRenderer.TryLoadPicture` (Stream, eigene 32-Bit-Kopie, keine Dateisperre; fehlt oder unlesbar →
  Warnung, Zeile bzw. Overlay entfällt), gezeichnet über `DrawPicture`. Bild-Zeilen sind immer voll deckend
  (bewusst ohne `panel.opacity`), ihre Höhe hängt am Panel-Faktor (`PanelLayout.PictureSize`). Overlays zeichnet
  `DrawOverlays` vor dem Panel (darunter), auch auf Monitoren ohne Panel; Größe und Rand nur mit der DPI skaliert,
  Lage innerhalb von `area` (also mit `avoidTaskbar`). `Render(…, drawOverlays: panelAllowed)` – auf Rechnern
  ohne Panel (Rechnergruppe) keine Overlays. Pfade über `AppConfig.ResolvePath` (wie `wallpaper.path`).
  `InfoLine.Size` ist bei QR die Kantenlänge, bei Bildern die Höhe.
- **Ereignisprotokoll (`EventLogTags.cs`, seit 2.29.0)**: `{lastbsod}`, `{unexpectedshutdowns}`, `{eventcount:…}`,
  `{lastevent:…}` über `EventLogReader` (Paket `System.Diagnostics.EventLog`, nur in `src` – im Editor kommt es mit
  Windows Forms). Gefiltert wird per XPath im Dienst (`timediff`), jede Abfrage mit Zeitlimit 15 s (`WithTimeout`,
  nimmt `ValueFormat.Current` in den Hintergrund-Thread mit). Kein Treffer = leer bzw. 0, Fehler/kein Leserecht = `n/a`.
  `{lastevent:Log,ID}` kollidiert mit dem Kürzen (`{name,20}`) – `Resolve` nimmt `lastevent:` ohne weiteres Komma
  davon aus. Die beiden eingebauten landen auch im Inventar-Bericht.
- **Panel ausblenden (`PanelVisibility.cs`, `--hide`/`--show`/`--toggle`, `panel.hideInPresentation`, seit 2.29.0)**:
  der Zustand liegt in einem **flüchtigen** Registry-Schlüssel (`HKCU\Software\BGInfo-Reloaded\Hidden`,
  `RegistryOptions.Volatile`) – Windows verwirft ihn beim Abmelden/Neustart („bis zur nächsten Anmeldung“), und er
  gilt für normale und erhöhte Prozesse gleich (eine Kennung der Anmeldesitzung täte das wegen UAC nicht). Nicht in
  eine Datei verlegen. `RunOnceLocked` rendert dann wie ohne Panel (`showPanel`, auch ohne Overlays), das Inventar
  behält die Zeilen, `--preview` ignoriert den Zustand. `--watch` vergleicht zusätzlich `HiddenReason` (Ablauf einer
  Dauer, Präsentation via `SHQueryUserNotificationState` 2/3/4) und rendert bei Änderung neu.
- **Systeminfos als Text (`InfoText.cs`, `--print-info`/`--copy-info`, seit 2.29.0)**: wird in `MainCore` vor der
  Kopfzeile behandelt und ohne Logdatei – `--print-info` gibt nur den Text aus (umleitbar); Meldungen beim Laden
  gehen nach stderr. Dieselben Zeilen wie im Panel (`SystemInfoCollector.Collect`), auch wenn eine Rechnergruppe
  das Panel abschaltet. Die Zwischenablage braucht ein Besitzerfenster (unsichtbares Nachrichtenfenster), sonst
  scheitert `SetClipboardData`. Die Verknüpfung (`--register-shortcut`) legt `WScript.Shell` im Startmenü des
  Benutzers an; `--register-task` legt sie bewusst nicht mit an.
- **Sperrbildschirm (`LockScreen.cs`, `--lockscreen`, seit 2.30.0)**: die eine Ausnahme von „Tasks nie als SYSTEM“ –
  `AppTaskScheduler.RegisterLockScreen` legt „BGInfo-Reloaded - Lockscreen“ als SYSTEM (S-1-5-18) an, weil der
  Sperrbildschirm keinen Desktop braucht, aber HKLM (`PersonalizationCSP`). Gerendert wird in fester Auflösung
  (`lockScreen.resolution`/`scaling`, `MonitorTarget` mit DPI aus der Skalierung), `fit = None` wird zu `Fill`,
  ohne `wallpaper.path` einfarbig. Je Lauf ein neuer Dateiname unter `%ProgramData%\BGInfo-Reloaded\lockscreen`
  (sonst lädt Windows nicht neu). Eine Gruppenrichtlinie (`Policies\…\Personalization\LockScreenImage`) hat Vorrang.
  `AppConfig.Load(…, lockScreen: true)` nimmt `lockScreen.profile` statt `monitors.layouts`.
- **`{http:…}` (`HttpTags.cs`, seit 2.30.0)**: `ValueResolver.Expand` sucht `{http:` mit Klammerzählung
  (`ExpandWithHttp`), weil die Adresse selbst Platzhalter enthalten darf – die werden URL-kodiert, das Ergebnis wird
  nicht erneut expandiert. Je `ValueResolver` (also je Lauf) eine Antwort je Adresse (`_httpBodies`). Cache des
  letzten Werts in `http-cache.json`, Schlüssel als SHA-256 (Adressen können Tokens tragen; im Log nur ohne
  Abfrageteil). `UseDefaultCredentials` nur für Hosts aus `http.windowsAuth`, dann ohne Weiterleitung.
- **Monitorauswahl (`PanelMonitors`, `MonitorTarget.Matches`, seit 2.30.0)**: `Largest`/`External` werden in
  `WallpaperInterop.WithSelections` einmal je Abfrage markiert; „eingebaut“ kommt aus `QueryDisplayConfig`
  (Ausgabetechnik INTERNAL/eingebettet, über `DisplayConfigGetDeviceInfo` auf `\\.\DISPLAYn` von `MONITORINFOEX`
  abgebildet – Offsets der Strukturen stehen im Code). Wer prüft, ob etwas auf einen Monitor gehört, nimmt
  `Matches` (Panel, Overlays, Bereiche). `monitors.layouts` wertet `AppConfig.ResolveLayoutProfile` nach der
  Rechnergruppe aus, genau eine Stufe, Profile aus der Datei (bzw. der Gruppendatei).
- **Bereiche (`zones`, `WallpaperRenderer.DrawZones`, seit 2.30.0)**: vor den Overlays, unabhängig von
  `drawOverlays` – sie bleiben bei ausgeblendetem und abgeschaltetem Panel (so gewünscht). Maße bei 100 % mal DPI,
  Lage in `area`.
- **Gruppenrichtlinie (`Policy.cs`, `policies/*.admx`/`*.adml`, seit 2.31.0)**: `Software\Policies\BGInfo-Reloaded`,
  HKLM vor HKCU, jeder `Policy.Read()` frisch (für `--watch`). `ConfigPath` steckt in `AppConfig.ImplicitSource`
  (nach `--config`, vor `BGINFORELOADED_CONFIG` – auch für `TryCreateInitialFile` und den Editor). Die Update-Werte
  legt `ApplyUpdatePolicy` erst am Ende von `Load` (nach Gruppendatei/Profil/`IgnoreUpdateFromInsecureSource`) bzw.
  in `LoadWithoutInclude(forRun: true)` darüber – nie beim Exportieren/Speichern. Der Editor liest die Richtlinie
  einmal beim Start, zeigt vorgegebene Felder gesperrt mit dem Richtlinienwert (Setter werden nie aufgerufen) und
  legt sie über seine Update-Kopien (`_policy.ApplyTo(snapshot.Update)`). Eine neue Einstellung braucht: Eigenschaft
  in `Policy`, Eintrag in ADMX und beiden ADML, HOWTO-Tabelle (de/en). Zum Testen ohne Adminrechte liest **nur der
  Debug-Build** mit `BGINFORELOADED_TEST_POLICY_KEY=<Schlüssel>` stattdessen `HKCU\<Schlüssel>\Machine` bzw. `\User`
  – nie in den Release-Build übernehmen (sonst ließe sich die Richtlinie umgehen).
- **Terminalserver-Modus (`SessionService.cs`, `TerminalServer.cs`, `MachineValues.cs`, seit 2.31.0)**: die zweite
  Ausnahme von „nie als SYSTEM“ – ein Dienst (`--service`, eingerichtet über `sc.exe` in `TerminalServer.Register`)
  rendert nie selbst, sondern startet je Sitzung `--session-render` mit dem Token des Benutzers
  (`SessionProcess.RunAsUser`: `WTSQueryUserToken`, `CreateProcessAsUser` auf `winsta0\default`, niedrige Priorität,
  Zeitlimit). Auslöser: `OnSessionChange` (Anmeldung – warten auf `explorer.exe` –, Wiederverbinden) und Timer
  (`terminalServer.refreshMinutes`); je Sitzung höchstens ein Lauf gleichzeitig (`_queued`), insgesamt
  `maxParallel`. Der Modus gilt, sobald der Dienst eingerichtet ist (`TerminalServer.IsServiceInstalled`, Registry);
  dann verweigern `--register-task`/`--register-shortcut`/`--register-lockscreen-task` (Exit 1) und laufen
  Benutzer-Tasks, `--watch` und `--lockscreen` leer (Exit 0), solange `terminalServer` es nicht erlaubt.
  **Maschinenwerte**: `ValueResolver.ResolveUncached` fragt nach den eigenen Feldern `MachineValues.Current` – der
  Dienst nimmt auf (`Recording`, gleiche Zeilen wie die Sitzungen über `SystemInfoCollector.Collect`, `{http:}`
  wird dabei nicht abgerufen), die Sitzung liest (`TryLoad`, höchstens 1 h alt, je Format eine eigene Tabelle).
  Was als Wert des Rechners gilt, steht nur in `MachineValues.IsMachineToken` – neue eingebaute Platzhalter dort
  einordnen (Benutzer-/Sitzungswerte nie). Die Datei liegt in `%ProgramData%\BGInfo-Reloaded\service` (der Dienst
  setzt dort eine geschützte ACL) und gilt nur mit Besitzer SYSTEM/Administratoren. Update und Inventar macht der
  Dienst (`sessionUpdate`/`sessionInventory`); nach einem Update mit höherer Version auf der Platte beendet er sich
  mit Exit 1, die Wiederherstellung (`sc failure`/`failureflag`) startet ihn neu. `SessionService.cs` ist nicht im
  Editor eingebunden (ServiceBase-Paket). Zum Testen ohne Adminrechte kennt **nur der Debug-Build**
  `BGINFORELOADED_TEST_SERVICE=1` (Modus an), `BGINFORELOADED_TEST_ANY_OWNER=1` (Besitzer egal),
  `--debug-record-machine-values` und `--debug-sessions`. Echter Dienstbetrieb ist auf dem Entwicklungsrechner
  ungetestet (nicht erhöht).
- **Zweisprachigkeit (`Localization.cs`, seit 2.32.0)**: jeder Text für Benutzer (Konsole, Log, Hilfe, Editor,
  Kommentare von `ConfigWriter`, Beschreibungen der Platzhalter) als Paar `L.T("deutsch", "english")` an der Stelle,
  an der er gebraucht wird – nie in statischen Feldern oder `const` festhalten, die Sprache wechselt nach dem Laden
  der Konfiguration (`AppConfig.Load` setzt `language`, nur wenn `FollowsConfiguredLanguage`; `--language`
  gewinnt; sonst `L.FromSystem()` über `GetUserDefaultUILanguage`, Deutsch erkannt, sonst Englisch). Der Editor
  stellt seine Sprache beim Start selbst ein (eigene Einstellung, wirkt nach Neustart). Nicht übersetzt werden
  Werte, die Programme lesen: Ja/Nein ist immer `true`/`false`. Werte von Windows, die es in beiden Sprachen gibt
  (`Domänencontroller`, `Konsole`, `Sonstige`, `WLAN`, `Standardprofil`), folgen der Sprache; `=`/`!=` vergleichen über
  `SystemInfoCollector.MatchesInAnyLanguage` (Tabelle `ValueSynonyms`, ganzes Wort am Anfang des Musters, auch alte
  `ja`/`nein`/`aktiv`/`aus`) – neue sprachabhängige Werte dort eintragen, sonst brechen Konfigurationen beim
  Sprachwechsel. Profilnamen nur über `ValueResolver.IsStandardProfile` prüfen. Der Inventar-Bericht wird immer
  englisch gebaut (`L.With`, `SchemaVersion` 2), Werte, die schon `format.culture` folgen (`{uptime}`), bleiben
  dabei. Der Schlüssel der Maschinenwerte enthält die Sprache. Der Release-Workflow schreibt die Beispieldatei mit
  `--language de` (der Runner ist englisch). `ConfigWriter` erkennt die Standardkommentare beider Sprachen.
- **Geräte- und Sicherheitswerte (`DeviceTags.cs`, seit 2.34.0)**: `{bitlocker}` zuerst über WMI
  (`Win32_EncryptableVolume`, nur erhöht), sonst über die Shell-Eigenschaft `System.Volume.BitLockerProtection`;
  `{tpm}` über `Tbsi_GetDeviceInfo` (ohne Adminrechte); `{joinstate}` über `NetGetAadJoinInformation` plus
  `PartOfDomain`; `{mdm}` zählt nur Einschreibungen unter `Enrollments` mit fremder `ProviderID` – die eingebauten
  (`BuiltInEnrollments`, z. B. „Deploy Authority“) gibt es auch ohne MDM. WLAN über `wlanapi` (Offsets der Strukturen
  im Code). `{pwdexpires}` liest den DN des Benutzers aus dem Group-Policy-State und fragt ADSI
  (`msDS-UserPasswordExpiryTimeComputed`) über eigene `ComImport`-Schnittstellen `IADs`/`IADsLargeInteger` –
  `dynamic` scheitert an ADSI (kein `GetTypeInfo`). Läuft mit Zeitlimit 15 s und 5 Minuten Cache. Kennwort und Proxy
  sind Benutzerwerte und stehen deshalb nicht in `MachineValues`.
- **Windows-Ereignisprotokoll (`EventLogWriter.cs`, `RunLog.WriteEvent`, `eventLog.level`, seit 2.34.0)**: geschrieben
  über `RegisterEventSource`/`ReportEvent` (advapi32), wirft nie. `RunLog` sammelt Warnungen (Zeilen mit
  „Warnung“/„Warning“) und Fehler (übrige stderr-Zeilen) und schreibt am Ende eines Laufs höchstens einen Eintrag
  (IDs 1/2/3) plus einen für Updates (`RunLog.NoteUpdate`, ID 10). Als Meldungsdatei dient die `EventLogMessages.dll`
  des .NET Framework (Einfügetext `%1`) – ohne eingetragene Quelle landen die Einträge trotzdem, die Ereignisanzeige
  zeigt dann aber „Beschreibung nicht gefunden“. Neue Update-Wege müssen `RunLog.NoteUpdate` aufrufen.
- **Automatischer Kontrast (`colors.autoContrast`, seit 2.34.0)**: `WallpaperRenderer` mittelt den Bildausschnitt
  unter dem Panel (`AverageColor`, höchstens 64×64 Stichproben), verrechnet ihn mit `panel.background` und stellt
  Farben unter dem Mindestkontrast (WCAG) auf #1E1E1E bzw. Weiß – Alpha bleibt, `colorWhen` bleibt unberührt.
- **Editor-Werkzeuge (`editor/MainForm.Tools.cs`, seit 2.34.0)**: Rückgängig hält die ganze Datei als JSON
  (`_root.ToNode()` nach `CommitProfile`), gesammelt 700 ms nach `Changed()`; `ReplaceRoot` tauscht die Datei aus
  und wählt das Profil wieder. Wer `_root` neu setzt (Öffnen, Neu), muss über `SetRoot` gehen (ruft `ResetUndo`).
  Strg+Z/Y fängt `ProcessCmdKey` nur außerhalb von Eingabefeldern ab. Der Rechner-Simulator prüft mit
  `HostsConfig.MatchesMachine(pattern, names, addresses)` auf einer Kopie mit `ResolveHostFiles()`; der
  Profilvergleich arbeitet auf den flachen Pfaden eine Ebene tief wie `AppConfig.Diff` und schreibt über
  `StoreProfile` zurück, damit nur Abweichungen bleiben.
- Test ohne Wallpaper-Änderung (geht auch mit `--watch`): `BGInfo-Reloaded.exe --preview bild.png [--config datei]`.

## Offene Punkte / nächste Schritte

Die offenen Punkte stehen in `TODO.md` (Quelle), der Teststand in `README.md` → „Teststand“.
Kurzfassung: ungetestet sind echter Mehrmonitor-Betrieb und `--watch` bei echtem Auflösungswechsel.
Geprüft sind alle Update-Wege (Ordner, GitHub, Quellcode) und der Release-Workflow (`.github/workflows/release.yml`).

## Lokal testen

Getestet wird auf dem Entwicklungsrechner selbst: `.\Build.ps1`, dann
`publish_tmp\BGInfo-Reloaded.exe --preview bild.png` bzw. der Editor aus `publish_tmp`.

## Code-Graph (graphify)

Skill `graphify`. Der Graph liegt in `graphify-out/` (gitignored, nie einchecken); Bilder, Icons und
Build-Ausgaben bleiben über `.graphifyignore` draußen. **Nach jeder Code-Änderung** (vor dem Commit)
lokal und ohne LLM aktualisieren: `graphify update .` (unter Windows in PowerShell, nicht in Git Bash);
neu aufbauen: `graphify extract . --code-only --no-cluster` und `graphify cluster-only . --no-label`.
`label`, `add` und eine Extraktion ohne `--code-only` schicken Namen bzw. Code an ein LLM und sind
ausgeschlossen. Der Graph ist eine Landkarte – vor einer Änderung im Code bestätigen.

## Projektwissen

Ausnahme, weil das Repository öffentlich ist: Das Projektwissen der Agenten (Memory) wird **nicht**
eingecheckt – es nennt Abläufe und Namen der eigenen Umgebung. Es liegt lokal im Profil des Agenten
(bei Claude Code unter `%USERPROFILE%\.claude\projects\<Projektkennung>\memory`), `.claude/` steht in
der `.gitignore`. Neutrale, für alle gültige Regeln gehören stattdessen in diese Datei.

## Veröffentlichung und Dokumentation

- Öffentliches Repository: `https://github.com/Kilowatt-W/bginfo-reloaded` (Remote `origin`, Branch
  `main`, Lizenz MIT).
- **Dokumentation ist zweisprachig**: `README.md`/`README.en.md`, `HOWTO.md`/`HOWTO.en.md`,
  `NOTICE.md`/`NOTICE.en.md`. Jede inhaltliche Änderung in beiden Sprachen nachziehen. `Übergabe.md`,
  `TODO.md` und diese Datei bleiben deutsch.
- Ein Release entsteht durch einen Tag `v<Version>`, der zur `<Version>` in
  `src/BGInfo-Reloaded.csproj` passen muss. Der Workflow hängt drei Assets an: `BGInfo-Reloaded.exe`,
  `BGInfo-Reloaded-Editor.exe` (für das Update des Editors aus GitHub – der Name muss so bleiben,
  `FolderUpdater.EditorExe`) und eine `BGInfo-Reloaded.sample.json`, die die frisch gebaute exe aus der Datei im Repository
  neu schreibt (`--export-config … --with-placeholders`). Dieselben drei Dateien stellt der Workflow als
  `bginfo-reloaded-v<Version>` in `Kilowatt-W/kw-releases` (Vorgabe von `update.repo`). Alle Optionen kommen dabei aus
  `AppConfig`/`ConfigWriter.Trailing`, alle Platzhalter aus `ValueResolver.BuiltIns`, `DriveTags`
  und `GenericTags` – neue Optionen und Platzhalter dort eintragen, dann stimmt die Beispieldatei
  von selbst. Kommentare, die `ConfigWriter` schreibt, müssen in `HasForeignComments` als Standard
  gelten, sonst fragt der Editor bei jeder Datei nach.
