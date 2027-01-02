# BGInfo-Reloaded – Howto

[Deutsch](HOWTO.md) | **English**

`BGInfo-Reloaded.exe` writes system information (host name, IP, operating system, hardware, drives, …)
as a panel onto the desktop wallpaper – an independent replacement for Sysinternals BGInfo. Operation
needs exactly two files:

| File | Purpose |
|---|---|
| `BGInfo-Reloaded.exe` | the program (one file, includes the .NET runtime, no installation required) |
| `BGInfo-Reloaded.json` | optional: what is shown and what it looks like |

In addition there is `BGInfo-Reloaded-Editor.exe` for admins, a graphical editor for
`BGInfo-Reloaded.json`. It is not distributed.

Technical background, license notes and the comparison with PowerBGInfo are in
[README.en.md](README.en.md).

> **Language:** The program itself currently speaks German – console output, log messages, the
> editor's user interface and a few values (`ja`/`nein`, `aktiv`/`aus`) are German. Command-line
> options, configuration keys and placeholders are English. Where this guide quotes program output
> or editor labels, the German original is given.

## Features at a glance

- **One exe, no dependencies** – no PowerShell, no installer, no .NET installation on the target
  machine.
- **Configuration through JSON** – content, position, colours and font of the panel, without
  rebuilding the exe.
- **Extensible through placeholders** – show arbitrary values from WMI, the registry, environment
  variables or files.
- **Central distribution** – configuration from a UNC share or an http(s) URL, with a local cache
  for machines without a network connection.
- **Machine groups and profiles** – group machines by name pattern (`*`, `?`) or IP range; every
  group gets a profile of the same file (only the differences from the default profile), the default
  profile, its own configuration file or no panel at all.
- **Autostart** – scheduled tasks at logon and at a fixed interval, without admin rights.
- **Windowless** – no console window appears when run as a task.
- **Log file** – every run is logged, errors can be traced.
- **The original wallpaper is preserved** – every run renders from the unmodified original; text is
  never stacked on text.
- **Pixel-exact for the screen** – the background image is brought to the current resolution (fill,
  fit, stretch, center, tile), the panel follows the Windows scaling.
- **Relative panel width** – set the panel to 1/3 to 1/8 of the screen width; the content is scaled
  to match and looks the same size on every monitor.
- **A separate background image per resolution** – e.g. `wallpaper_3440x1440.jpg`, otherwise the
  default image.
- **Multiple monitors** – one image per monitor in its resolution; the panel on all monitors, only on
  the primary one, the largest one or – for a docked notebook – not on the built-in screen. A profile
  can be chosen per monitor arrangement.
- **Labelled areas** – semi-transparent areas with a title ("Projects", "Tools") on which users
  arrange their desktop icons.
- **Lock screen** – the panel on the lock screen as well, with its own profile (`--lockscreen`).
- **Group policy (ADMX)** – set the configuration and the update folder centrally (`policies/`).
- **Terminal server mode** – one service serves all sessions (RDS, Citrix), without a task per user (`--register-service`).
- **German and English** – messages, log, help and editor follow the Windows language or `language`.
- **Values from the network** – `{http:…}` takes a value from an HTTP response or a JSON field, e.g.
  the responsible support person from the CMDB.
- **Reacts to resolution changes** – in watch mode (`--watch`) the wallpaper is re-rendered
  automatically when resolution or scaling changes.
- **QR code in the panel** – computer data or a helpdesk link to photograph with a phone.
- **Logo and pictures** – a picture as a line in the panel or freely positioned on the background.
- **Event log** – last blue screen, unexpected shutdowns and errors per log as placeholders, e.g.
  with a warning color; errors, warnings and updates of BGInfo-Reloaded itself optionally as entries
  in the Windows event log (`eventLog.level`).
- **Security and state** – BitLocker, TPM, Defender with signature age, Windows activation,
  Entra/domain join, MDM, Wi-Fi, VPN, proxy, expiry of password and computer certificate as
  placeholders.
- **Automatic contrast** – text colours adapt when the background image under the panel is too
  bright or too dark (`colors.autoContrast`).
- **Copy system information** – the lines of the panel as text into the clipboard (`--copy-info`,
  start menu shortcut) or to the console (`--print-info`).
- **Hiding the panel** – before sharing the screen via a shortcut (`--toggle`) or automatically during
  presentations.
- **Placeholder list** – `--list-tags` shows all available placeholders with their current value.
- **Inventory report** – all values per machine as JSON or CSV, locally for an inventory agent or on a
  share (`report`, `--export-inventory`).
- **Preview** – render the result into an image file without touching the wallpaper.
- **Self-update** – from GitHub releases or directly from the Git source code.

## Graphical editor (`BGInfo-Reloaded-Editor.exe`)

`BGInfo-Reloaded.json` can be edited by hand or with the editor. The editor is a separate program
for admins and is **not** distributed to the target machines – only `BGInfo-Reloaded.exe` and
`BGInfo-Reloaded.json` run there.

```
BGInfo-Reloaded-Editor.exe                        open the BGInfo-Reloaded.json from the start directory (otherwise ask)
BGInfo-Reloaded-Editor.exe BGInfo-Reloaded.json   open an existing file
```

The tabs and buttons (German labels in parentheses):

- **Content (Inhalt):** add, remove and move the lines of the panel (heading, line, spacer,
  drives). Next to it is the list of all placeholders with their value on this machine; a
  double-click inserts the placeholder at the cursor.
  Below the list, the selected line shows “Bezeichnung” (label), “Value” (the text with
  placeholders as stored in the file) and “Aktueller Wert” (current value) – the result on this
  machine, display only. It also says when a line does not appear here at all (filter does not
  match, empty value with “omit”, hidden block). The table of custom fields on the tab “Datei und
  Felder” has the same column “Aktueller Wert”.
- **Appearance (Aussehen):** position, margins, width of the panel (by content, fixed, or 1/3 to 1/8
  of the screen width), split between label and value column (slider), distance measured from the
  taskbar, rounded corners, shadow, colours, opacity, font.
- **Background (Hintergrund):** image file, fit to the resolution, image per resolution, behaviour
  with multiple monitors.
- **Machines (Rechner):** machine groups with a profile, their own configuration or without a panel
  (formerly whitelist and blacklist). “Rechner prüfen” (check a computer) shows for any name or IP
  address which group and thus which profile or file applies.
- **Profile (selection in the toolbar):** which profile is being edited – see
  [Profiles](#profiles-several-configurations-in-one-file-profiles). In a profile, a blue line below
  the toolbar names where it differs from the default profile; “Abweichungen anzeigen…” (show
  differences) puts every setting next to the default profile and resets checked ones to its value.
  The menu “Profile” creates, copies, renames and deletes profiles, compares two profiles and takes
  over other configuration files as profiles.
- **Undo:** Ctrl+Z takes back the last change to the file, Ctrl+Y (or Ctrl+Shift+Z) redoes it – also
  changes in other profiles, up to 100 steps; the two arrows in the toolbar do the same. In a text
  field the field's own undo applies there. After opening or “Neu” (new) the list starts empty.
- **Copying between profiles:** in the line list several lines can be selected with Ctrl or Shift.
  Ctrl+C copies them (a block start together with its block), Ctrl+V pastes them – also in another
  profile or editor window. The context menu “In Profile kopieren…” copies them into one or more
  profiles, at the start or at the end; the field table has the same for fields (“Felder in Profile
  kopieren…”). The context menu also has “Für alle Profile: oben / unten” (see
  [Profiles](#profiles-several-configurations-in-one-file-profiles)).
- **File and fields (Datei und Felder):** version and description of the file, language
  (`language`), central file (`include`), custom fields.
- **Update:** self-update from a folder (`update.path` and the checkboxes below it) and from GitHub
  releases (`update.repo`).
- **Operations (Betrieb):** inventory report (`report`), lock screen (`lockScreen`, resolution from a
  list of common resolutions or entered freely), requests via HTTP (`http`), terminal server mode
  (`terminalServer`).
- **Name in the file:** the tooltip of every input field ends with the name of the option in the
  configuration file (e.g. “In the file: report.local”); in the tables for overlays, zones and
  profile per arrangement it is on the column header (`overlays[].margin`).
- **Autostart state:** the right side of the status bar always shows whether autostart is active
  (green), set up but disabled (orange) or off (grey); a click opens the tab “Autostart und
  Werkzeuge”. There, “Zustand” (state) shows the details – at logon, with `--watch` and whether the
  watch is running right now, interval, program and configuration of the task – including a hint when
  the task uses a different program or configuration than the editor. The fields below are preset to
  match how autostart is set up.
- **Autostart and tools (Autostart und Werkzeuge):** set up and remove the autostart tasks
  (interval, `--watch`), save the preview as an image file, open the log file and the data folder.
- **Title bar:** next to the file name, the detected resolution and Windows scaling of the primary
  monitor – the same values `BGInfo-Reloaded.exe` renders with. Above the preview they are shown for
  every monitor. If they change while the editor is open, display and preview are updated.
- **Status bar:** messages on the left; on the right this machine and what it gets according to the
  machine groups (e.g. “Rechner: PC-042 → Profil Server”; a click opens the tab “Rechner”), the
  autostart state, the name of the loaded file (full path when the mouse points at it) and the
  program version.
- **Preview (Vorschau):** the whole screen at the top right, below it the info panel. Rendering uses
  the same code as `BGInfo-Reloaded.exe`, for the primary monitor of this machine. Both images fill
  the available space; a movable splitter (grey bar) lies between them. A check box at the right of
  each image's heading (“Bildschirm”, “Info-Panel”) hides it; the other image then gets the whole
  area, and the check box moves there so the hidden one can be shown again. A double-click on the info panel switches between fitted and original
  size. Changes in number fields take effect while typing; the preview follows about a second after
  the last input.
- **Splitters:** between settings and preview, and on the tab “Inhalt” between lines and
  placeholders. The editor remembers their positions per user.
- **Choose file (Datei wählen…, tab “Inhalt”):** below the placeholder list; builds `{file:…}`,
  `{filever:…}` or `{filetime:…}` from a file chosen in the explorer and inserts it at the caret.
- **Using placeholders (tab “Inhalt”):** a double-click on a placeholder inserts into the selected
  line, depending on where the caret is: in “Value” the placeholder (and, if the label is still
  empty, its meaning as the label), in “Bezeichnung” (label) the meaning (and, if “Value” is still
  empty, the placeholder). A new line from “+ Zeile” is thus filled completely with one
  double-click. For headings, blocks and “Nur wenn” only the placeholder is inserted; if the field
  is locked for the selected line (e.g. a spacer), a hint appears. Dragging onto the list of lines creates a new line where it is dropped (label = meaning,
  value = placeholder); dragging onto a text field inserts it there.
- **100 % (toggle in the toolbar):** draws the panel as it would look without Windows scaling. It
  switches off both “Größe mit der Windows-Skalierung vergrößern” (`panel.scaleWithDpi`) and
  “Relative Breite” (`panel.screenFraction`); switching it off restores the previous values. The
  background image itself is always rendered at the real pixel resolution of the monitor anyway.
- **Excluded machine:** if the machine the editor runs on is on the blacklist (or not on the
  whitelist), the preview still shows the panel. At the bottom left, in a line of its own above the
  status bar, an orange note then says that `BGInfo-Reloaded.exe` only sets the background here or
  changes nothing – also while the preview is hidden.
- **Searching placeholders:** the field “Suchen” below “WMI-Abfrage…” filters the placeholder list
  while typing, across placeholder, meaning and value; several words must all occur. Esc or ✕ clears it.
- **Preview (Vorschau, toggle in the toolbar):** shows or hides the preview area on the right; while
  hidden nothing is rendered. The choice is remembered per user.
- **Update (Aktualisieren, button in the toolbar):** the button is grey as long as the update
  folder holds nothing newer and turns coloured as soon as there is something to fetch (checked on
  start, after saving, after an update and every five minutes). A program counts as newer if its
  version is higher – or, with the same version, if the file in the folder has a newer date and a
  different size. A click checks the update folder immediately and
  fetches newer files – even if automatic checking is off. Then as on start: a message with the
  result and, if the editor was updated, “Jetzt neu starten” (restart now); if everything is up to
  date, it says so. Without a folder but with a GitHub repository entered, the update runs through
  `BGInfo-Reloaded.exe --update`.
- **Update on start:** if the loaded configuration names an update folder (`update.path`), the editor
  checks it on start. With `update.auto` it fetches newer files like `BGInfo-Reloaded.exe` does
  (including itself – active from the next start – and a newer configuration, which it then
  reloads); without it, it only reports what is available. A message appears only if there is
  something to say (fetched, available, folder not reachable); after that the editor continues normally.
  If the editor itself was updated, the message offers “Jetzt neu starten” (restart now): the editor
  closes and starts again with the same file in the new version.
- **Show preview (Vorschau anzeigen):** shows the current result (unsaved changes included) full
  screen in the foreground – without frame, taskbar and desktop icons, on the screen the editor is
  on and rendered for its resolution. Esc, any key or a click closes it; the wallpaper stays untouched.
- **Apply now (Jetzt anwenden):** saves and runs the `BGInfo-Reloaded.exe` in the same folder with
  this file – the wallpaper is really set.
- **Apply and exit (Anwenden und beenden):** like “Jetzt anwenden”, then the editor closes. If the
  exe reports an error, it stays open and shows the message.

Please note:

- On every save the editor writes a fixed header and an explanatory default comment after every
  setting (so does `--export-config`). **Your own** comments in a hand-maintained file are lost on
  saving; the editor asks first. For your own remarks there is the field `"description"` – it is
  preserved.
- The editor writes out all settings, including those with their default value.
- If the selected background image is in the same folder as the configuration file, it is entered as
  a relative path (`.\image.jpg`).
- On saving, the editor checks whether there is a background image in a matching resolution for the
  monitors of this machine. If it is missing and the selected fit would cut off part of the
  substitute image (`None`, `Fill`, `Center`, `Tile` with a different aspect ratio), it names the
  image it looked for and the one that is used, and offers to switch to `Stretch` or `Fit` – then
  the whole image is visible. The check only covers this machine; on target machines with a
  different resolution the same note appears in the log.
- With `"fit": "None"` the preview shows the unscaled image. On the desktop, Windows then scales it
  itself and, depending on its own setting, cuts off part of it – including the panel. The status
  bar warns in this case.

## Quick start

```
BGInfo-Reloaded.exe --preview preview.png      1. see what it would look like
BGInfo-Reloaded.exe --export-config            2. create BGInfo-Reloaded.json as a template and adapt it
BGInfo-Reloaded.exe                            3. set the wallpaper now
BGInfo-Reloaded.exe --register-task            4. update automatically from now on
```

To try the demo backgrounds from the repository (folder `backgrounds/`):

```
BGInfo-Reloaded.exe --config BGInfo-Reloaded.sample.json --preview preview.png
```

## All commands

| Command | Effect |
|---|---|
| `BGInfo-Reloaded.exe` | update the wallpaper once |
| `--config <path\|url>` | load the configuration from a file, a UNC share or an http(s) URL |
| `--preview <image.png>` | only render into an image file and print the lines; the wallpaper stays unchanged |
| `--export-config [path]` | write the default configuration as a template (default: `BGInfo-Reloaded.json` in the current folder; overwrites nothing) |
| `--export-config <path> --config <path>` | rewrite an existing configuration in the current format (all options, default comments); source and target may be the same file, the old version is kept as `.bak` |
| `--export-config … --with-placeholders` | additionally write all placeholders of this program version into the file as a comment (this is how the sample configuration attached to every release is produced) |
| `--export-inventory [path]` | write the inventory report of this machine (default: `inventory.json` in the current folder; ending in `.csv` = CSV), independent of `report` – see "Inventory report" |
| `--print-info` | print the lines of the panel as text (redirectable: `> info.txt`) – see “System information as text” |
| `--copy-info` | the same into the clipboard, with a short message |
| `--register-shortcut` / `--unregister-shortcut` | create or remove the shortcuts “Systeminfos kopieren” and “Systeminfos aus-einblenden” in the user's start menu |
| `--hide [duration]` / `--show` / `--toggle` | hide the panel (until `--show`, the next logon or for `30m`/`2h`/`1d`), show it again, toggle – see “Hiding the panel” |
| `--lockscreen` | panel on the lock screen (as administrator or SYSTEM); with `--preview <image.png>` only render into a file – see "Lock screen" |
| `--register-lockscreen-task [--interval-minutes 60]` | set up a task as SYSTEM: lock screen at system start and every 60 minutes (as administrator) |
| `--unregister-lockscreen-task` | remove this task and take back the own lock screen image |
| `--register-service [--config <path\|url>]` | terminal server mode: set up a service (SYSTEM) that serves all sessions (as administrator) – see “Terminal server mode” |
| `--unregister-service` | remove the service |
| `--register-eventlog` / `--unregister-eventlog` | register or remove the event source “BGInfo-Reloaded” in the Application log (as administrator) – see “Windows event log” |
| `--register-task` | set up autostart: at logon + every 30 minutes |
| `--register-task --interval-minutes <n>` | custom interval; `0` = at logon only |
| `--register-task --config <path\|url>` | autostart with a fixed configuration source |
| `--register-task --watch` | autostart that additionally reacts to resolution changes |
| `--unregister-task` | remove autostart again |
| `--task-status` | show whether and how autostart is set up (logon, `--watch` and whether it is running, interval, program, configuration) and the group policy values; exit code 0 = active, 1 = not active |
| `--watch` | render and stay active; re-render when resolution or scaling changes |
| `--list-tags` | print all placeholders with description and current value |
| `--list-tags wmi:<class>` | all properties of a WMI class as ready-to-use placeholders |
| `--list-tags reg:<key>` | all values of a registry key as ready-to-use placeholders |
| `--update --repo <org/repo>` | install a newer GitHub release |
| `--update` | without `--repo`: update from the folder in `update.path` of the configuration, otherwise from the remembered GitHub repository |
| `--update --from <folder>` | update once from this folder |
| `--update --check-only` | only check whether a newer version exists |
| `--update-source <git-url> [--branch main]` | fetch the source code and rebuild locally |
| `--version` | show the version |
| `--help` | show help |
| `--language de` / `--language en` | language of the output for this call (before `language` of the configuration and the Windows language) – see “Language” |

`--config` can be combined with the normal run, `--preview`, `--watch` and `--register-task`.

### Behaviour in the console

The exe is windowless. Started from a console it writes its output there, but the shell does not
wait for the program to end – the prompt returns immediately and the output appears after it. So
that the console does not look as if it were hanging afterwards, the exe sends an Enter itself at
the end; the shell then shows a fresh prompt. Consequence: if you already type the next command
during the one to two seconds of runtime, this Enter submits it. This does not happen with `--watch`
(runs permanently) or with redirected output. If you need the exit code in scripts (`0` = success,
`1` = error):

```powershell
$p = Start-Process .\BGInfo-Reloaded.exe -ArgumentList '--config','\\fileserver.example.com\share\BGInfo-Reloaded.json' -Wait -PassThru
$p.ExitCode
```

```bat
start /wait BGInfo-Reloaded.exe
echo %ERRORLEVEL%
```

## Configuration: `BGInfo-Reloaded.json`

### Where the file is looked for

The first source found wins:

1. `--config <path|url>`
2. group policy “Configuration” (`ConfigPath`, see [Group policy](#group-policy-admx))
3. environment variable `BGINFORELOADED_CONFIG` (path or URL)
4. `BGInfo-Reloaded.json` in the start directory – the folder the program is called from (the
   current folder of the console, or “Start in” of a shortcut)
5. `BGInfo-Reloaded.json` in the same folder as the exe
6. `%ProgramData%\BGInfo-Reloaded\BGInfo-Reloaded.json`
7. built-in default values

Which source was used is shown in the output and in the log (`Konfiguration: …`).

The editor follows the same order: without a file argument it opens the file `BGInfo-Reloaded.exe`
would use (it skips a URL given through the environment variable). If there is none, it asks on
start: **create a default configuration** (writes a `BGInfo-Reloaded.json` with all settings at
their default values and without machine groups into the program folder and opens it),
**load an existing configuration** or **start without a file**. If the program folder is not
writable, it lets you choose where to save. The status bar shows the file name; the full path appears when the mouse points
at it.

An autostart task starts in a system folder – there is no `BGInfo-Reloaded.json` there, so the file
next to the exe or the one set up with `--config` applies.

### First start: adopting the current wallpaper

If there is no configuration at all yet (no argument, no environment variable, no file in the
places above), the first start adopts the wallpaper the user currently has set:

- The image is copied to `backgrounds\background_user.<extension>` next to the configuration and
  entered as a relative `wallpaper.path` (`.\backgrounds\background_user.jpg`). The folder can then
  be distributed together with the image. An existing file is never overwritten (then
  `background_user-2` …).
- Where the image came from is stored as `wallpaper.originalPath` in the file (for information
  only) and shown in the editor on the “Hintergrund” tab under “Übernommen von (Originalpfad)”.
- `BGInfo-Reloaded.exe` creates a `BGInfo-Reloaded.json` with the default values next to itself;
  the editor does so on **create a default configuration**. With `--preview` and on **start
  without a file** nothing is created.
- If the folder is not writable or no wallpaper is set, the previous behaviour applies: built-in
  default values, the user's wallpaper is read at run time.

### Structure

Comments (`//`) and trailing commas are allowed. Everything that is left out keeps its default
value – so a file that only contains `items` is valid. A complete, commented template is in
[BGInfo-Reloaded.sample.json](BGInfo-Reloaded.sample.json) (comments in German).

```jsonc
{
  "panel": {
    "position": "TopRight",      // TopLeft, TopCenter, TopRight, MiddleLeft, Center,
                                 // MiddleRight, BottomLeft, BottomCenter, BottomRight
    "margin": 40,                // distance to the edge in pixels
    "avoidTaskbar": true,        // measure the distance from the work area: the panel starts above or
                                 // next to the taskbar instead of behind it (false = from the monitor edge)
    "hideInPresentation": false, // true = no panel during a presentation/full screen (see “Hiding the panel”)
    "padding": 22,               // inner padding of the panel
    "screenFraction": 0,         // panel width as a fraction of the screen width: 3 to 8 = 1/3 to 1/8,
                                 // the content is scaled to match; 0 = off
    "width": 0,                  // fixed panel width in pixels; 0 = by content
    "labelShare": 0,             // share of the label column in percent (10 to 90); 0 = automatic
    "labelWidth": 0,             // width of the label column in pixels; 0 = automatic
    "columnGap": 24,             // gap between label and value when the column is automatic
    "textOverflow": "Truncate",  // overlong texts: Truncate = cut off with …, Wrap = wrap
    "background": "#0C0E12A5",   // #RRGGBBAA, AA = opacity
    "cornerRadius": 0,           // rounded corners of the panel background; 0 = square
    "shadowSize": 0,             // drop shadow: how far it shows at the bottom right; 0 = none
    "shadowColor": "#00000055",  // shadow colour, fades out softly at the edge
    "scaleWithDpi": true         // enlarge measurements and font with the Windows scaling
  },
  "font":   { "family": "Consolas", "size": 15, "headerSize": 19 },
  "colors": { "header": "#FFD700", "label": "#FFFFFF", "value": "#82DCD2" },
  "wallpaper": {
    "path": "\\\\fileserver.example.com\\share\\wallpaper.jpg",  // optional: fixed background image
    "fit": "Fill",                               // Fill, Fit, Stretch, Center, Tile or None
    "resolutionVariants": true,                  // prefer an image with the resolution appended
    "backgroundColor": "#101218"                 // colour for borders and if there is no image
  },
  "monitors": {
    "mode": "PerMonitor",                        // PerMonitor = one image per monitor, Single = one for all
    "panel": "All"                               // All = panel on every monitor, Primary = only once
  },
  "hosts": {
    "groups": [                                  // machine groups, the first matching one decides
      { "name": "Kiosk", "match": ["KIOSK-*", "PC-0??"], "mode": "Exclude" },     // no panel
      { "name": "Servers", "match": ["SRV-*"], "profile": "Server" },              // profile from "profiles"
      { "name": "Lab", "match": ["LAB-*"], "config": ".\\BGInfo-Lab.json" }        // own configuration
    ],
    "onExcluded": "BackgroundOnly"               // or "Skip"
  },
  "update": {
    "path": "\\\\fileserver.example.com\\share\\BGInfo-Reloaded", // optional: folder with the current exe for the self-update
    "auto": false                                // true = update automatically (folder: every run, GitHub: every 20 h)
  },
  "items": [
    { "section": "SYSTEM" },
    { "label": "Hostname", "value": "{hostname}" },
    { "spacer": true },
    { "drives": true }
  ]
}
```

### Width of the panel and of the columns

**Panel width** – three options, in this order of precedence:

| Setting | Effect |
|---|---|
| `"screenFraction": 3` … `8` | The panel is 1/3 … 1/8 of the screen width wide. Font, padding, column gap, corners and shadow are scaled so that the content just fills this width. The panel therefore looks the same size on every monitor, regardless of resolution and Windows scaling. |
| `"width": 600` | Fixed width in pixels. The content is not scaled; whatever does not fit is truncated or wrapped, depending on `textOverflow`. |
| both `0` (default) | Width by content: as wide as the longest line. |

With `screenFraction`, `font.size` and `font.headerSize` only determine the ratio of heading to
line, no longer the absolute size. If the panel would be taller than the screen at the requested
width, the content is reduced until it fits vertically. The distance to the edge (`margin`) is not
scaled. With multiple monitors the fraction applies per monitor.

**Columns** – how the width is divided between label and value, again in this order of precedence:

| Setting | Effect |
|---|---|
| `"labelShare": 35` | The label column gets 35 % of the inner width, the values the rest (allowed: 10 to 90). |
| `"labelWidth": 180` | Label column with a fixed width in pixels. |
| both `0` (default) | Automatic: as wide as the longest label plus `columnGap`. |

`columnGap` sets the gap between label and value when the column is automatic.

**Texts that do not fit into their column** (`textOverflow`) – this concerns a fixed panel width, a
fixed column share and a panel that reaches the edge of the screen:

| Setting | Effect |
|---|---|
| `"textOverflow": "Truncate"` (default) | The text is cut off and ends with “…”. Every line stays on one line. |
| `"textOverflow": "Wrap"` | The text wraps inside its column; the line of the panel becomes taller accordingly. Applies to headings, labels and values. |

With a relative width (`screenFraction`) nothing is ever wrapped – there the content is already
scaled to fit. `screenFraction` also takes precedence over `width`: if both are set, the relative
width applies and the panel follows the content again. If a fixed width is not enough for both
columns, the automatically sized label column gets at most 45 % of it.

### Overall opacity (`panel.opacity`)

`"panel": { "opacity": 70 }` makes the whole panel more transparent: the value in percent (0 to
100, default 100) is combined with all configured opacities – panel background, shadow, texts,
bars, border. At 50 % everything is half as opaque as configured. In the editor: tab “Aussehen”,
slider with number field “Gesamt-Deckkraft”.

### Automatic contrast (`colors.autoContrast`)

`"colors": { "autoContrast": true }` (since 2.34.0) checks on every run and per monitor how bright
the ground under the panel is – the background image at that place, combined with
`panel.background`. If header, label or value stand out too little from it (contrast below 3:1),
they are switched to near black (bright ground) or white (dark ground); separator and the free part
of bars only when they would be practically invisible. The opacity of the colours is kept, colours
from `colorWhen` stay unchanged. What was switched is in the log (“Automatic contrast: …”). Useful
with changing background images or a very transparent panel. In the editor: tab “Aussehen” below
the colours.

### Border (`border`)

```jsonc
"border": {
  "width": 2,            // line width in pixels, 0 = no border (default)
  "style": "Solid",      // Solid = line, Dotted = dots, Dashed = dashes
  "scope": "Panel",      // Panel = around the whole panel, Sections = one box per section, Rows = grid around every line
  "color": "#FFFFFF80"   // #RRGGBBAA
}
```

- `Sections`: one box per heading with its lines; a spacer (also `separator`) separates the boxes visibly, without a
  spacer they touch.
- `Rows`: a grid around every line with label and value, with a divider between the columns;
  headings stay free.
- The border lies within the existing padding and line spacing: size and position of the panel do
  not change. The line width is scaled like the panel.
- In the editor: tab “Aussehen”, section “Rahmen”.

### Date and number format (`format`)

```jsonc
"format": {
  "date": "dd.MM.yyyy",            // date only: {biosdate}, {lastupdate}
  "dateTime": "dd.MM.yyyy HH:mm",  // date with time: {boot}, {now}, {installdate}, {filetime:…}, WMI date values
  "decimals": 1,                   // at most this many decimal places: {ram}, {ramfree}, {netspeed}, drives
  "culture": "en-GB"               // separators, month and day names
}
```

- Format strings as in .NET: `d`/`dd` day, `M`/`MM` month, `MMMM` month name, `yy`/`yyyy` year,
  `ddd`/`dddd` weekday, `HH` hour (24 h), `hh` with `tt` (12 h), `mm` minute, `ss` second.
- `culture`: omitted = neutral (dot as decimal separator, English names) – this is how the panel
  looked before; `system` = like the Windows of the machine; otherwise a culture name such as
  `de-DE`, `en-GB`, `en-US`.
- A format given in a line (`{now:dd.MM.yyyy}`) takes precedence.
- The uptime (`{uptime}`) follows `culture`: German “31 Tage 21 Std.”, English “31 days 21 hours”
  (below one day hours and minutes); without a culture and for other languages the short form
  “31 d 21 h”. Custom format: `{uptime:d' days and 'h' hours'}` (`d` days, `h` hours, `m` minutes,
  fixed text in single quotes).
- An invalid format or an unknown culture falls back to the default.
- In the editor: tab “Aussehen”, section “Datum und Zahlen”, with an example line.

### Language (`language`)

Since 2.32.0 the exe and the editor speak German and English: messages, log, help, `--list-tags`, the comments
written into the configuration when saving, and the editor's user interface. Which language applies:

1. `--language de` or `--language en` on the command line,
2. `"language": "de"` or `"en"` in the configuration (in the editor: tab "Datei und Felder" / "File and fields"),
3. otherwise the display language of Windows – German if Windows displays German, English otherwise.

The editor has its own choice on the right of the toolbar (Auto/DE/EN, under » in a narrow window); it applies after restarting the
editor. Messages before the configuration is loaded (header line, search for the file) follow `--language` or
Windows.

What does **not** depend on the language:

- Yes/no values are always `true`/`false` since 2.32.0 (`{pendingreboot}`, `{secureboot}`, `{virtual}` – there
  e.g. `true (VMware)`). Conditions from older files with `ja`, `nein`, `aktiv`, `aus` keep working
  (`"{virtual} = ja*"` matches `true (VMware)`); write new conditions with `true`/`false`.
- Windows values that exist in both languages are shown in the chosen language, but conditions match both:
  `{systemtype}` Domänencontroller/Domain controller, `{session}` Konsole/Console, `{chassis}` Sonstige/Other,
  `{nettype}` WLAN/Wi-Fi, `{profile}` Standardprofil/Default profile. So `"{systemtype} = Domain controller"` also
  matches on a German computer. A whole word at the start of the comparison is translated (also followed by `*`),
  not part of a word like `Dom*`. As a profile name `Default profile` counts like `Standardprofil` everywhere
  (`lockScreen.profile`, `monitors.layouts`, host groups).
- Dates, numbers and the uptime still follow `format` (see above).
- The inventory report is always English (schema 2).
- Your own texts in the configuration (headings, labels) stay as written.

### Splitting a value into several lines (`split`)

If a placeholder returns several entries in one text – several graphics adapters, DNS servers,
disks – `split` divides the value at the given separators. The first part stands next to the
label, every further part in a line of its own below:

```jsonc
{ "label": "Graphics", "value": "{gpu}", "split": ", " }
{ "label": "DNS servers", "value": "{dns}", "split": ", |;" }   // several separators divided by |
```

Whitespace around the parts and empty parts are dropped. Works for normal lines and for `drives`.
In the editor: field “Trennen bei” below “Value”; “Aktueller Wert” shows the parts with ⏎ between them.

### Bars for percentages (`bar`)

Every line can get a bar – meant for the usage of drives, suitable for any percentage:

```jsonc
{ "drives": true, "bar": "{percent}" }                                  // per drive the text and a bar below
{ "label": "RAM", "value": "{ram} ({rampercent} used)", "bar": "{rampercent}" }
{ "label": "Battery", "value": "", "bar": "{battery}" }                 // without text: only the bar
```

- `bar` is a percentage from 0 to 100, with placeholders. The first number in the resolved text is
  taken (`45`, `45 %`, `45.3 %`); if there is none (e.g. `n/a` without a battery), the line appears
  without a bar.
- With text in `value` the bar stands below it, across the width of the value column. If `value`
  is empty, only the bar is drawn at the height of the label.
- Colours and height apply to all bars: `colors.barUsed` (used part), `colors.barFree` (free part),
  `panel.barHeight` (pixels, scaled like the panel).
- In the editor (tab “Inhalt”): the button “+ Balken” gives the selected drives line a bar or, for
  a normal line, jumps to the field “Balken” below “Trennen bei”; without a suitable line it adds a
  drives line with a bar. Colours and height are on the tab “Aussehen”. The Delete key removes the
  selected line in the list of lines.

### Colour by condition (`colorWhen`)

Since 2.26.0 every line can change its colour depending on a condition – a full drive in red, for
example, or a pending restart in orange:

```jsonc
{ "drives": true, "bar": "{percent}", "colorWhen": [
    { "when": "{percent} > 90", "color": "#FF5050", "barColor": "#FF5050" },   // above 90 %: red
    { "when": "{percent} > 75", "color": "#FFB000", "barColor": "#FFB000" }    // above 75 %: orange
] }
{ "label": "Restart", "value": "{pendingreboot}", "colorWhen": [ { "when": "{pendingreboot} = true", "color": "#FFB000" } ] }
{ "label": "Secure Boot", "value": "{secureboot}", "colorWhen": [ { "when": "{secureboot} = false", "color": "#FF5050", "labelColor": "#FF5050" } ] }
{ "label": "Last update", "value": "{lastupdate}", "colorWhen": [ { "when": "{lastupdatedays} > 30", "color": "#FFE070" } ] }
```

- The rules are checked from top to bottom, **the first one that matches** applies – so put the
  stricter level first. If none matches, the panel colours stay.
- Up to three colours per rule, each only if given: `color` (value), `barColor` (used part of the
  bar), `labelColor` (label). Colours as `#RRGGBB` or `#RRGGBBAA`; `panel.opacity` applies to them
  as well.
- `when` has the same form as the line filter, including the numeric comparisons `>`, `>=`, `<`,
  `<=` (see "Filtering lines").
- With `drives` the rules are evaluated per drive: `{percent}`, `{free}` etc. are the values of that
  drive. If the value is divided with `split`, all parts get the colour.
- For age limits: `{lastupdatedays}` returns the days since the most recently installed update as a
  number.
- `colorWhen` does not colour headings, spacers or separators.
- In the editor (tab “Inhalt”): field “Farbe wenn” below “Nur wenn”; the button “Bearbeiten …” opens
  a table with the condition and the three colours (double-click a colour cell for the colour
  picker, Delete clears it, ▲/▼ change the order). “Aktueller Wert” shows which rule applies on
  this machine.

### QR code in the panel (`qr`)

Since 2.27.0 a line can be a QR code: users take a picture with their phone, and the helpdesk gets
the computer name and serial number – or the code opens the ticket portal right away.

```jsonc
{ "qr": "https://helpdesk.example.com/new?host={hostname}&serial={serial}", "label": "Support", "urlEncode": true }
{ "qr": "{hostname} {serial} {assettag}", "size": 100 }
```

- `qr`: the text of the code, with placeholders. The code is **centered** in the panel, `label` is
  the caption above it (without `label` only the code).
- `size`: edge length in pixels including the white border (default 120). Like everything in the
  panel it grows with the Windows scaling and with `panel.screenFraction`. Every module gets whole
  pixels, at least 2 – so the actual size differs slightly.
- `urlEncode: true` encodes the **inserted** values for addresses (spaces, `&`, `?` …); the fixed
  text stays as it is. Without the option nothing is encoded.
- `hideIfEmpty: true` drops the code as soon as a placeholder in it returns `n/a`.
- The code is always black on white and fully opaque – regardless of the panel colour and
  `panel.opacity`, so every phone camera reads it. Error correction M (about 15 %).
- The more text, the finer the code: keep URL parameters short. A text that does not fit into a QR
  code is left out with a warning in the log.
- `split`, `bar` and `colorWhen` do not apply to QR lines; the inventory report does not list them.
- In the editor (tab “Inhalt”): button “+ QR-Code”, field “QR-Text”, below it size and URL encoding.
  “Aktueller Wert” shows the final text and the number of modules.

### Logo and pictures (`image`, `overlays`)

Since 2.28.0 pictures can be added – as a line in the panel or freely positioned on the background,
e.g. a company logo:

```jsonc
"items": [
  { "image": "backgrounds\\logo.png", "height": 48 },                  // picture in the panel, centered
  { "image": "backgrounds\\logo.png", "height": 32, "align": "Left" },  // left-aligned
  ...
],
"overlays": [
  { "path": "backgrounds\\logo.png", "position": "BottomLeft", "margin": 40, "height": 80, "opacity": 80 }
]
```

**In the panel (`image`):**
- `height`: height in pixels (default 48), the width follows the aspect ratio. Like everything in the
  panel it grows with the Windows scaling and with `panel.screenFraction`; a picture wider than the
  panel is scaled down as a whole.
- `align`: `Left`, `Center` (default) or `Right`.
- The picture is always fully opaque – `panel.opacity` does not apply to it.

**On the background (`overlays`):**
- `path`: the picture file. `position` as for the panel (`TopLeft` … `BottomRight`, default
  `TopLeft`), `margin` = distance to the edge (default 40).
- `height`: height in pixels, without it the original size. Margin and height apply at 100 % and grow
  with the Windows scaling; too large for the screen is scaled down.
- `opacity`: 0–100 (default 100).
- `monitors`: `All` (every monitor), `Primary` (only the primary one), `Largest` (only the largest one)
  or `External` (not the built-in screen); without it as `monitors.panel`.
- Overlays lie below the panel and with `panel.avoidTaskbar` keep clear of the taskbar as well. On
  machines where a host group switches the panel off they do not appear.

**For both:**
- PNG with transparency, also JPG, BMP and GIF. Windows (GDI+) does not read SVG and WebP here.
- Paths as for `wallpaper.path`: relative to the folder of the configuration, UNC or with environment
  variables; in the panel also with placeholders. A picture in the subfolder `backgrounds\` next to the
  configuration is distributed by `update.backgrounds`.
- A missing or unreadable picture leaves a warning in the log; the rest is drawn.
- In the editor: tab “Inhalt”, button “+ Bild” (height, alignment, choose file), and tab
  “Hintergrund”, section “Bilder auf dem Hintergrund (Overlays)”. Chosen files in or below the folder of
  the configuration are entered relatively.

### Labelled areas (`zones`)

Since 2.30.0 areas with a title can be drawn on the background – semi-transparent surfaces on which
users arrange their desktop icons (purely visual, the icons stay where they are):

```jsonc
"zones": [
  { "title": "Projects", "position": "TopLeft", "x": 40, "y": 40, "width": 420, "height": 300 },
  { "title": "Tools", "position": "TopLeft", "x": 40, "y": 370, "width": 420, "height": 220,
    "background": "#2060C040", "borderColor": "#FFFFFF60", "cornerRadius": 16 }
]
```

- `position`: corner or edge as for the panel (`TopLeft` … `BottomRight`, default `TopLeft`); `x`/`y`
  are the distance from this corner (with `TopCenter`, `Center` etc. the offset from the middle).
- `x`, `y`, `width`, `height` in pixels at 100 % – they grow with the Windows scaling. Measured inside
  the work area, so with `panel.avoidTaskbar` next to the taskbar.
- `background`: fill colour as `#RRGGBBAA` (default `#FFFFFF20`), `cornerRadius` (default 12),
  `borderColor` (without it no border).
- `title` is drawn top left in the area, bold in the panel's font; `titleColor` (default white) and
  `titleSize` (without it `font.headerSize`).
- `monitors`: as for `overlays`; without it as `monitors.panel`.
- Areas lie below overlays and panel and stay when the panel is hidden or a host group switches it
  off. They do not follow the Windows icon grid – at another resolution or scaling the icons may no
  longer sit exactly inside.
- In the editor: tab "Hintergrund", section "Beschriftete Bereiche (Zones)". Corners, border and title
  font are only in the file.

### Path of the background image (`wallpaper.path`)

Empty means: the wallpaper of the respective user. Otherwise a path that is valid on all machines –
a UNC share, a path with environment variables (`%ProgramData%\Company\wallpaper.jpg`) or a relative
path. Relative paths such as `.\\background.jpg` are relative to the folder of the configuration
file (for a configuration loaded from a URL: to the folder of the exe), not to the working
directory. This way `BGInfo-Reloaded.json` and images can be distributed together into any folder.

### Fitting the background image to the resolution (`wallpaper.fit`)

Before the text is drawn, the background image is brought to the resolution of the respective
monitor. How this is done is determined by `fit` – the values correspond to the Windows settings:

| `fit` | Windows name | Effect |
|---|---|---|
| `Fill` (default) | Fill | fills the screen, aspect ratio is kept, the excess is cropped centrally |
| `Fit` | Fit | the whole image is visible, aspect ratio is kept, borders in `backgroundColor` |
| `Stretch` | Stretch | fills the screen, the image is distorted, nothing is cropped |
| `Center` | Center | unscaled in the middle, borders in `backgroundColor` |
| `Tile` | Tile | unscaled, tiled |
| `None` | – | draw on the image in its original size; Windows scales image and panel together |

With all values except `None` the panel is pixel-exact, and with `"scaleWithDpi": true` font and
spacing grow with the Windows scaling of the monitor (by a factor of 1.5 at 150 %). If a company
wallpaper has a different aspect ratio than the screen, `Fill` crops logo or text at the edge – in
that case use `Fit` with a matching `backgroundColor`, `Stretch` or a separate image per resolution.

### A separate image per resolution (`wallpaper.resolutionVariants`)

For each monitor a file with the resolution appended is looked for first, in the same folder and
with the same extension. This is switched on by default (`"resolutionVariants": true`) and can be
switched off with `false`:

```
wallpaper.jpg              base image (wallpaper.path or the user's wallpaper)
wallpaper_3440x1440.jpg    used on a monitor with 3440 x 1440
wallpaper_1920x1080.jpg    used on a monitor with 1920 x 1080
```

`wallpaper-3440x1440.jpg` and `wallpaper3440x1440.jpg` are recognized as well. If there is no file
for a resolution, the base image is used. The base image itself may be missing: if only files per
resolution are in the folder (as with the demo backgrounds supplied in `backgrounds/`), the best
matching image is taken for a resolution that does not exist – the one with the most similar aspect
ratio, preferably not smaller than the monitor. What counts is the real resolution in pixels, not
the scaled one; `{resolution}` or the log (`Rendere Monitor …`) shows which one that is. The log
also shows which image was used.

#### Own assignment per resolution (`wallpaper.byResolution`)

For resolutions without a matching image in the folder, any image can be assigned:

```jsonc
"wallpaper": {
  "path": ".\\backgrounds\\Wallpaper.jpg",
  "byResolution": {
    "3440x1440": ".\\backgrounds\\wide.jpg",
    "2560x1600": "\\\\fileserver.example.com\\share\\bginfo\\notebook.jpg"
  }
}
```

Order per monitor: the own assignment for exactly this resolution, then the file with this
resolution in its name, then the default image, then the best fitting other version.

**The default image** is the file entered in `wallpaper.path` – even if it carries a resolution in
its own name (`Wallpaper_3840x2160.jpg`); the versions for other resolutions are then still looked
for under the name without the resolution (`Wallpaper_WxH.jpg`). If the entered file does not
exist, the file without a resolution in its name (`Wallpaper.jpg`) applies, otherwise the version
with 1920x1080 in its name. Only if none of them exists, the best fitting version is looked for. This
applies on every run – also when `--watch` renders again after a resolution change. If the file of
an assignment is missing, the log gets a warning and the next step applies.

In the editor (tab “Hintergrund”, “Bilder je Auflösung”) a list shows the default image with its
actual resolution, the own assignments, the
versions found in the folder and, for every connected monitor, which image it gets. Assignments can
be added, changed and removed there. The chosen image is entered under its own name and shown in
the list as “Standardbild (die ausgewählte Datei)” (default image, the selected file).

### Multiple monitors (`monitors`)

| Setting | Value | Effect |
|---|---|---|
| `mode` | `PerMonitor` (default) | one image per monitor in its resolution and scaling, including a separate image per resolution |
| | `Single` | one image for the primary monitor; Windows shows the same image on all monitors |
| `panel` | `All` (default) | info panel on every monitor |
| | `Primary` | info panel only once, on the primary monitor; the others only get the background |
| | `Largest` | info panel only on the largest monitor (pixel area; on a tie the primary one) |
| | `External` | not on the built-in screen: the primary one if it is external, else the largest external one; without an external monitor the primary one (for docked notebooks) |
| `layouts` | list of rules | profile per monitor arrangement, see below |

Whether a screen is built in is reported by Windows (connection type "internal" or embedded
DisplayPort). The development machine has only one monitor – real multi-monitor arrangements are not
tested.

`panel` only has an effect with `PerMonitor` – with `Single` the one image including the panel
necessarily appears on all monitors. If Windows is set to "Span", `PerMonitor` switches to "Fill",
because a spanning image is not compatible with images per monitor. If the Windows interface needed
for this is not available (e.g. Server Core), the program automatically works as with `Single`; the
log then contains a warning. With `--preview image.png` one file per monitor is created
(`image.png` for the primary one, `image_m2.png` etc. for the others).

**Profile per monitor arrangement (`monitors.layouts`, since 2.30.0):** the first rule whose
condition matches chooses a profile of the same file – e.g. a large panel at the desk with three
monitors and a small one on the road:

```jsonc
"monitors": {
  "panel": "External",
  "layouts": [
    { "when": "{monitorcount} >= 3", "profile": "Desk" },
    { "when": "{externalmonitors} > 0", "profile": "Docked" },
    { "when": "{monitorcount} = 1", "profile": "Default profile" }
  ]
}
```

- Conditions as in `when` of a row; `{monitorcount}` (number of monitors) and `{externalmonitors}`
  (number of the ones not built in) fit here.
- `profile`: a profile from `profiles` of this file, `Default profile` (or `Standardprofil`) for the file without a profile.
- Evaluated after the host group and exactly one level deep: the rules are in the default profile (or
  in the group's profile), those of the chosen profile are not checked again. For a group with its own
  file (`config`) the rules and profiles of that file apply.
- With the autostart "… reacts to resolution changes" (`--watch`) the new profile applies right after
  docking or undocking, otherwise at the next run. The log says which rule matched.
- In the editor: tab "Hintergrund", section "Mehrere Monitore".

JPG, PNG, BMP, GIF and TIFF work as background images. WebP is not read – the panel then appears on
the plain area in `backgroundColor`.

If the configured font is not installed, the program automatically falls back to Consolas, Segoe UI,
Tahoma, Arial or Verdana. Backslashes have to be doubled in JSON (`\\`).

### Machine groups: who gets which configuration (`hosts`)

With a central configuration you can control which machines get which profile or configuration –
and which get no panel at all. This is done with groups, checked from top to bottom. The first group
a machine matches decides:

```jsonc
"hosts": {
  "groups": [
    { "name": "Kiosk",     "match": ["KIOSK-*", "10.10.99.0/24"], "mode": "Exclude" },                  // no panel
    { "name": "Servers",   "match": ["SRV-*", "10.10.20.0/24"], "profile": "Server" },                 // profile of this file
    { "name": "Notebooks", "matchFile": "\\\\fileserver.example.com\\share\\bginfo\\notebooks.txt",
                           "config": "\\\\fileserver.example.com\\share\\bginfo\\notebook.json" },     // own file
    { "name": "Office",    "match": ["OF-*"] }                                                         // default profile
  ],
  "onExcluded": "BackgroundOnly"
}
```

| Entry | Effect |
|---|---|
| `name` | free text, shown in the log and in the editor |
| `match` | computer names and IP entries of the group (see below) |
| `matchFile` | further entries from a text file (path, UNC, URL; relative to the configuration file), read anew on every run |
| `profile` | a profile from `profiles` of the same file (see [Profiles](#profiles-several-configurations-in-one-file-profiles)) |
| `config` | configuration file for these machines (path, UNC, URL; relative to the main file). It applies to the group completely: content, appearance, background |
| neither `profile` nor `config` | the default profile – this file without a profile (like the former whitelist) |
| `"mode": "Exclude"` | no panel (the former blacklist), even if a profile or a file is entered |
| `"mode": "ThisConfig"` | same as no mode; the editor writes it for profile and default profile so that versions before 2.19 (which know no profiles) at least use the default profile |
| `onExcluded` | What happens on machines without a panel: `BackgroundOnly` (default) sets the background as configured, just without the panel – this also removes a panel set earlier. `Skip` leaves the wallpaper completely untouched. |

- Machines that are in no group get the default profile.
- The order decides: if a machine is in two groups, the upper one applies. A group with
  `"mode": "Exclude"` at the very top therefore works like a blacklist with precedence.
- A `*` as the only entry matches all machines. As the last group with `"mode": "Exclude"` this
  means: all remaining machines get no panel (this is how a whitelist used to work).
- **Files from before version 2.19** (without `"configFormat": 2`): there a group without `config`
  meant “no panel”. That stays so when such files are read – the groups are treated as
  `"mode": "Exclude"` and written that way on the next save.
- In the file of a group, `groups` are not evaluated – the assignment is made by the main file
  alone, there is no nesting.
- If the file of a group is not reachable, the version read last from the local cache applies; if
  there is none yet, the main configuration is used and the log gets a warning.

An entry in `match` or in the list file is either a computer name or an IP entry:

| Entry | Example | Checked against |
|---|---|---|
| name, also with `*` (any number of characters) and `?` (exactly one character), anywhere and more than once | `SRV-*`, `PC-0??`, `*-ts-*`, `mh-??-xama`, `*xama*`, `*.dmz.company.local` | computer name and fully qualified name; upper and lower case do not matter (`*-TS-*` also matches `mh-ts-01`) |
| single IP address | `10.10.1.5` | all IPv4 addresses of the active network adapters |
| network | `10.10.0.0/16` | the same |
| range | `10.10.1.10-10.10.1.50`, short `10.10.1.10-50` | the same |

If a machine has several addresses, one match is enough. IPv4 is supported. A name pattern is also
checked against the addresses as text, so `10.10.*` works as well.

**In the editor (tab “Rechner”):** a table shows the groups with their entries and effect. Groups
can be added, changed, removed and moved in their order. The effects are “Profil aus dieser Datei”
(profile from this file – a new name creates the profile), “Standardprofil” (default profile),
“Eigene Konfigurationsdatei” (own configuration file) and “Kein Panel” (no panel). “Profil / Datei
der Gruppe öffnen” selects the group's profile for editing or opens its file and, if it does not
exist yet, creates it as a copy of the open configuration. “Datei als Profil übernehmen…” (take
over file as profile) brings the selected group's file into the open file as a profile and switches
the group from the file to the profile (see
[Profiles](#profiles-several-configurations-in-one-file-profiles)). Below, “Profile dieser Datei”
(profiles of this file) lists all profiles with their differences and the groups that get them;
there they can be edited, created, renamed and deleted. The
dialog of a group offers “Importieren…” and “Exportieren…” for the entries: a text file with one
entry per line (also separated by comma or semicolon); empty lines and lines starting with `#` or
`//` are skipped, duplicates removed. Below the table the editor says which group its own machine
falls into.

**Check a computer (simulator):** below “Rechner prüfen” enter a computer name (short or fully
qualified) and/or IPv4 addresses and press “Prüfen” (check) or Enter. The editor says which group
this computer would fall into (with the entry that matched), which profile or file it would get or
whether it gets no panel – list files (`matchFile`) included. If it also matches later groups, that
is mentioned (it has no effect there). The link below selects that computer's profile for editing.

**List file (`matchFile`):** the same form as for the import. The sum of `match` and file applies.
If the file is not reachable, the version read last from a local cache applies
(`%LOCALAPPDATA%\BGInfo-Reloaded\hosts.….cache.txt`); if there is none yet, its entries are missing
and the log gets a warning. A file of its own pays off if the list changes often or is maintained by
other people than the configuration.

**Former format:** up to version 2.14 there were separate lists `include`/`exclude` (with
`includeFile`/`excludeFile`). Such files are still read: the blacklist becomes the group
“Blacklist” at the very top (`"mode": "Exclude"`), the whitelist the group “Whitelist” with `"mode": "ThisConfig"`,
followed by “Alle anderen” (all others) without a panel. After saving in the editor the file
contains groups only.

Whether and why a machine gets no panel, or which group file applies, is shown in the output and in
the log (`Info-Panel auf diesem Rechner abgeschaltet: …`, `Gruppe „…“ (passt auf …): verwende …`).
With `Skip` a panel set earlier stays until the wallpaper is changed otherwise.

### Profiles: several configurations in one file (`profiles`)

Instead of maintaining a file of its own for every group, the variants can be profiles in the same
`BGInfo-Reloaded.json`. Everything outside `profiles` is the **default profile**; a profile only
contains **what differs from it**. When the default profile changes, all profiles follow, as far as
they do not set the value themselves.

```jsonc
{
  "configFormat": 2,
  "panel": { "position": "TopRight" },
  "fields": { "department": "IT" },
  "items": [ { "label": "Computer", "value": "{hostname}" }, { "label": "Department", "value": "{department}" } ],
  "hosts": {
    "groups": [ { "name": "Servers", "match": ["SRV-*"], "profile": "Server" } ]
  },
  "profiles": {
    "Server": {
      "panel": { "position": "BottomLeft" },            // only this value differs, the rest of "panel" stays
      "fields": { "department": "Data centre" },        // per field
      "items": [                                         // lists are replaced completely
        { "label": "Server", "value": "{hostname}" },
        { "label": "OS", "value": "{os}" }
      ]
    }
  }
}
```

- Blocks like `panel`, `colors`, `font`, `wallpaper`, `format`, `border` are overlaid **value by
  value**, `fields` **per field**. Lists like `items` and all other values are replaced by the
  profile as a whole. `null` removes a value of the default profile (e.g. `"include": null`).
- **Shared lines:** lines of the default profile with `"allProfiles": "Top"` or `"Bottom"` also
  appear in every profile with its own lines – before or after them, in their order (e.g. the
  computer name at the top, boot time and uptime at the bottom). In the default profile itself they
  stay where they are. In the editor: select lines, right-click → “Für alle Profile: oben” / “unten”
  (for all profiles: top / bottom; a block start takes its block along). In a profile they appear
  grey with “[aus dem Standardprofil]” and can only be changed in the default profile.
- **Custom fields of the default profile apply in every profile.** A profile can change their value
  and add fields of its own, but cannot remove one. In the editor they appear grey in the profile's
  field table with the origin “Standardprofil” (default profile); changing the value creates a
  difference in the profile (“Profil (ändert Standard)”). They can only be deleted in the default
  profile.
- `hosts` and `profiles` apply to the whole file only and are ignored inside a profile.
- Which machine gets which profile is set in the groups (`"profile": "Name"`, upper and lower case
  do not matter). If the profile does not exist, the log gets a warning and the default profile
  applies.
- `configFormat` is written by the program itself; it shows that the file already has the meaning
  from version 2.19 on (group without anything = default profile).
- Older program versions know no profiles. So that a machine that is not updated yet does not end
  up without a panel, the editor writes `"mode": "ThisConfig"` into groups with a profile – an older
  version shows the default profile there.

**In the editor:** choose in “Profil” in the toolbar which one is edited; all tabs then show this
profile and the preview renders it. Only the differences are saved. A blue line below the toolbar
names them; “Abweichungen anzeigen…” lists every setting with its value in the default profile and
in the profile (optionally also all others that come from the default profile), and “Markierte:
Standardprofil verwenden” takes the checked ones out of the profile – they follow the default
profile again. “Alles wie im Standardprofil” discards all differences. If the own machine is in a
group with a different profile than the edited one, the orange line at the bottom says so; a click on
it selects this machine's profile. Which profile it gets is also always shown in the status bar
(“Rechner: … → Profil …”).

**Copying a profile:** “Profile” → “Profil kopieren…” (copy profile) copies the selected profile; in
the tab “Rechner” below “Profile dieser Datei” the button “Kopieren…” (or right-click → “Kopieren…”)
copies the marked one. The copy gets all differences of the original and a new name (suggested
“<name> (Kopie)”); the groups stay with the original – assign the copy to a group afterwards. A copy
of the default profile is a new profile without differences.

**Comparing profiles:** “Profile” → “Profile vergleichen…” (compare profiles), or “Vergleichen…”
below “Profile dieser Datei”, puts any two profiles A and B side by side – the default profile
included –, each setting with the value that applies in that profile. “Markierte: A → B übernehmen”
(copy checked A → B) or “B → A” copies the checked settings; the target profile then again stores
only its differences (a value equal to the default profile drops out there). Copying into the
default profile asks first, because it applies to all profiles that do not set the value
themselves.

**Merging existing files:** select the group in the tab “Rechner” and choose “Datei als Profil
übernehmen…” (name = name of the group) – or take one or more files at once via “Profile” →
“Konfigurationsdateien als Profile übernehmen…” (name = file name without a leading
`BGInfo-Reloaded-`/`BGInfo-`). First the editor asks **which parts** to take over: panel lines,
custom fields, appearance (panel, font, colours, border), date and number format, background and
monitors, central file, update settings, version and description – each with the number of values
that differ from the default profile. Parts left unchecked come from the default profile. Below are
the file's **custom fields** that the default profile does not have yet (or has with another value):
checked ones move into the default profile together with their label and then apply to all profiles.
New fields are preselected; a field with a different value changes it in the default profile for all
profiles that do not set it themselves and is therefore not preselected. Only their differences from the default profile are stored; relative
paths (background image, `include`, update folder) are rewritten for the folder of the open file.
Groups whose `config` pointed to one of the files point to the profile afterwards. The files
themselves stay unchanged and can be deleted once everything is fine.

### Lines (`items`)

| Entry | Result |
|---|---|
| `{ "section": "TEXT" }` | heading |
| `{ "spacer": true }` | spacer |
| `{ "separator": true }` | separator line: a spacer with a line through the middle across the panel width – colour `colors.separator` (default `#FFFFFF60`), thickness `panel.separatorWidth` (pixels, default 1, scaled like the panel). In the editor “+ Trennstrich” or, on a spacer, “Als Trennstrich zeichnen” (draw as separator line); colour and thickness in the tab “Aussehen” |
| `{ "label": "…", "value": "…" }` | normal line |
| `{ "label": "…", "value": "…", "hideIfEmpty": true }` | the line is omitted if the value is empty or `n/a` |
| `{ "drives": true }` | one line per hard disk |
| `{ "drives": true, "label": "…", "value": "…" }` | drive lines with custom text |
| `{ "qr": "…", "label": "…" }` | QR code, centered, caption above – see “QR code in the panel” |
| `{ "image": "logo.png", "height": 48 }` | picture in the panel, e.g. a logo – see “Logo and pictures” |
| `{ "includeItems": true }` | the lines of the central file included through `include` |
| `{ "block": "Name", "when": "…" }` … `{ "endBlock": true }` | block: the content in between only appears if the filter at the start of the block matches |

Every entry can additionally carry filters (`onlyOn`, `notOn`, `when`) – see "Filtering lines".

In drive lines there are additionally `{drive}` (e.g. `C:`), `{volume}` (volume label), `{used}`,
`{total}`, `{free}` (each in GB) and `{percent}` (used, in percent).

### Placeholders

Placeholders work in `section`, `label`, `value`, `qr` and `image` and can be mixed with free text, e.g.
`"{os} {displayversion} (Build {build})"`.

The complete, always current list with the values of the respective machine is printed by:

```
BGInfo-Reloaded.exe --list-tags
BGInfo-Reloaded.exe --list-tags wmi:Win32_ComputerSystem
BGInfo-Reloaded.exe --list-tags "reg:HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion"
```

Without an argument the built-in placeholders, the drive placeholders, the generic sources and all
environment variables are printed. With `wmi:<class>` or `reg:<key>` every property or value appears
as a ready-to-use placeholder to copy into `BGInfo-Reloaded.json`. The output contains all
environment variables in plain text – do not pass it on unchecked if credentials are stored there.

**Built-in**

| Placeholder | Content |
|---|---|
| `{hostname}`, `{fqdn}` | computer name, fully qualified name |
| `{user}`, `{username}`, `{domain}` | `DOMAIN\user`, user only, domain only |
| `{machinedomain}`, `{logonserver}` | domain or workgroup of the machine, logon server |
| `{systemtype}` | role of the machine: `Workstation`, `Server` or `Domain controller` (German `Domänencontroller`) |
| `{ipv4}`, `{ipv6}` | first IPv4 or IPv6 address of an active network adapter |
| `{subnet}` | subnet mask of the IPv4 address (e.g. `255.255.255.0`) |
| `{mac}`, `{gateway}`, `{dns}`, `{dhcp}` | MAC address, default gateway, DNS servers, DHCP server |
| `{nic}`, `{netspeed}`, `{nettype}` | name, speed and type (Ethernet/Wi-Fi, German WLAN) of the active network adapter |
| `{os}`, `{osversion}`, `{displayversion}`, `{build}`, `{arch}` | Windows name, version, release (e.g. `24H2`), build, architecture |
| `{boot}`, `{uptime}` | last system start, uptime since then |
| `{timezone}` | time zone |
| `{resolution}`, `{scaling}` | resolution and Windows scaling of the primary monitor |
| `{cpu}`, `{cores}` | processor name, logical cores |
| `{ram}`, `{ramfree}`, `{ramspeed}` | memory, free memory, clock speed |
| `{bios}`, `{serial}` | BIOS version, serial number |
| `{manufacturer}`, `{model}` | manufacturer, model |
| `{allips}` | all IPv4 addresses of the active adapters |
| `{adsite}`, `{ou}` | Active Directory site and OU path of the machine (e.g. `Berlin/Clients`) |
| `{session}`, `{rdpclient}` | type of session (Console/RDP, German Konsole), name of the RDP client |
| `{language}`, `{installdate}` | display language and installation date of Windows |
| `{lastupdate}`, `{pendingreboot}` | most recently installed Windows update with KB number; whether a restart is pending (`true`/`false`) |
| `{lastupdatedays}` | days since the most recently installed update, as a number (for `when`/`colorWhen`, e.g. `{lastupdatedays} > 30`) |
| `{lastbsod}` | time of the last blue screen according to the event log (event 1001, BugCheck); empty if there was none – see “Event log” |
| `{unexpectedshutdowns}` | number of unexpected shutdowns in the last 7 days (Kernel-Power 41), as a number |
| `{secureboot}`, `{antivirus}` | Secure Boot (`true`/`false`), registered antivirus (client Windows only) |
| `{bitlocker}` | BitLocker on the system drive: `true` (protected), `false`, `Encrypting`, `Decrypting` or `Suspended` (German `Verschlüsselung`, `Entschlüsselung`, `Angehalten`) |
| `{tpm}` | TPM version (`2.0`, `1.2`), `false` without TPM |
| `{defender}`, `{defendersig}` | Microsoft Defender active with real-time protection (`true`/`false`); age of the antivirus signatures in days, as a number (e.g. `{defendersig} > 3` in `colorWhen`) |
| `{activation}` | Windows activated: `true`, `false` or `Grace` (German `Kulanzzeit`) |
| `{joinstate}`, `{mdm}` | join state: `Hybrid`, `Entra`, `Domain` or `Workgroup` (German `Domäne`, `Arbeitsgruppe`); enrolled in an MDM such as Intune (`true`/`false`) |
| `{wifi}`, `{wifisignal}` | name (SSID) of the connected Wi-Fi and signal strength in percent; empty without a Wi-Fi connection |
| `{vpn}` | name of the active VPN connection (dial-up or adapter of AnyConnect, GlobalProtect, FortiClient, WireGuard …); empty without VPN |
| `{proxy}` | the user's proxy: address of the configuration script (PAC) or proxy server; empty without proxy |
| `{pwdexpires}`, `{pwddays}` | expiry date of the signed-in user's domain password and days left (number); `never` (German `nie`) if it does not expire; `n/a` without a domain or connection to a domain controller |
| `{certexpiry}`, `{certdays}` | expiry date of the computer certificate (client authentication in the computer store) and days left; empty without certificate – with a filter see below |
| `{virtual}`, `{chassis}` | virtual machine (`true (VMware)`/`false`), form factor (Desktop, Notebook, Tablet, Server, Other – German Sonstige) |
| `{assettag}`, `{uuid}`, `{biosdate}` | asset tag, UUID and BIOS date |
| `{gpu}`, `{disk}` | graphics card, physical disks with size |
| `{rampercent}`, `{battery}` | used memory and battery level in percent |
| `{monitors}` | number and resolution of all monitors |
| `{monitorcount}`, `{externalmonitors}` | number of monitors, or of the ones not built in, as a number (for `monitors.layouts`) |
| `{now}` | current date and time |
| `{appversion}` | version of BGInfo-Reloaded |
| `{configversion}` | version of the configuration file – the value of `"version"` at the very top of the file |
| `{profile}` | the profile that applies on this machine (see [Profiles](#profiles-several-configurations-in-one-file-profiles)), otherwise `Default profile` (German `Standardprofil`); in the editor the one being edited |

**Generic – for extending without a rebuild**

| Placeholder | Example |
|---|---|
| `{env:NAME}` | `{env:LOGONSERVER}` |
| `{reg:HIVE\path\valuename}` | `{reg:HKLM\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\RegisteredOwner}` |
| `{wmi:Class.Property}` | `{wmi:Win32_TimeZone.Caption}` |
| `{wmi:Class.Property where condition}` | `{wmi:Win32_NetworkAdapterConfiguration.DNSServerSearchOrder where IPEnabled=true}` |
| `{wmi:SELECT … FROM …}` | `{wmi:SELECT Caption FROM Win32_OperatingSystem}` – a whole WQL query as in the WMI Query field of BGInfo; the first property with a value counts |
| `{filever:path}` | `{filever:%WINDIR%\\explorer.exe}` – file version |
| `{filetime:path}` | `{filetime:%ProgramData%\\Company\\asset.txt}` – modification date of the file |
| `{file:path}` | `{file:%ProgramData%\\Company\\asset.txt}` – first non-empty line of the file; a path with spaces may be put in quotes (`{file:"C:\\With spaces\\x.txt"}`), also for `filever` and `filetime` |
| `{now:format}` | `{now:dd.MM.yyyy HH:mm}` |
| `{unexpectedshutdowns:period}` | `{unexpectedshutdowns:30d}` – unexpected shutdowns within the period (`30m`, `24h`, `7d`) |
| `{eventcount:log,level,period}` | `{eventcount:System,Error,24h}` – number of events; level `Critical`, `Error`, `Warning`, `Information`, `Verbose` (German names work too) or `*` for all |
| `{lastevent:log,ID}` | `{lastevent:Application,1000}` – time and source of the last event with this ID, e.g. `2026-12-20 14:03 (Application Error: outlook.exe)`; empty if there is none |
| `{certexpiry:filter}`, `{certdays:filter}` | `{certdays:WLAN}` – expiry date or days left of the certificate in the computer store whose subject, issuer, friendly name or template contains the text |
| `{http:URL\|$.path}` | `{http:https://cmdb.company.local/api/pc/{hostname}\|$.owner.name}` – value from an HTTP response, see below |

**Values from the network (`{http:…}`, since 2.30.0):** fetches the address and inserts a value of
the response – without `|` the first non-empty line, with `|$.path` a field from JSON:

| Path | Meaning |
|---|---|
| `$` | the whole response |
| `$.owner.name` | field `name` in the object `owner` |
| `$.rooms[0].number` | first element of a list |
| `$['with dot']` | field name with special characters |

- Placeholders in the address are inserted URL-encoded (`{hostname}`, `{serial}` …). `http://` and
  `https://` are allowed; each address is fetched only once per run, even if several rows read
  different fields from it.
- Text appears without quotes, numbers and `true`/`false` as written, objects and lists as JSON; if
  the field is missing, `n/a` is shown.
- If the source is unreachable (time limit `http.timeoutSeconds`, default 10 s, an error status, or an
  HTML page such as the sign-in page of a Wi-Fi), the last value read applies – without time limit,
  per user in `%LOCALAPPDATA%\BGInfo-Reloaded\http-cache.json`. If there was none yet, `n/a` is shown.
- The Windows sign-in (Kerberos/NTLM) is only sent to hosts from `http.windowsAuth`, e.g.
  `"http": { "windowsAuth": [ "cmdb.company.local", "*.company.local" ] }`; never to any other. With
  sign-in the request follows no redirect.
- A query part of the address (`?token=…`) does not appear in the log. Credentials still do not
  belong in a configuration that all users can read.

**Event log** (since 2.29.0): `{lastbsod}`, `{unexpectedshutdowns}`, `{eventcount:…}` and
`{lastevent:…}` read the Windows event log – read-only, at most 15 seconds per query. Without read
access (the `Security` log e.g. is for administrators only), for an unknown log or a wrong notation the
value is `n/a`. Together with `colorWhen` unstable devices become visible:

```json
{ "label": "Crashes (7 days)", "value": "{unexpectedshutdowns}", "colorWhen": [ { "when": "{unexpectedshutdowns} > 0", "color": "#FF5050" } ] },
{ "label": "Last blue screen", "value": "{lastbsod}", "hideIfEmpty": true }
```

`{lastevent}` takes any source with this ID – in the `Application` log e.g. “.NET Runtime” also
writes events with ID 1000. Truncating works here with one more number:
`{lastevent:Application,1000,30}`. `{lastbsod}` and `{unexpectedshutdowns}` are also part of the
inventory report.

**Security and state** (since 2.34.0): `{bitlocker}`, `{tpm}`, `{defender}`, `{defendersig}`,
`{activation}`, `{joinstate}`, `{mdm}`, `{wifi}`, `{wifisignal}`, `{vpn}`, `{proxy}`, `{pwdexpires}`,
`{pwddays}`, `{certexpiry}` and `{certdays}` (table above). An example with warning colours:

```json
{ "label": "BitLocker", "value": "{bitlocker}", "colorWhen": [ { "when": "{bitlocker} != true", "color": "#FF5050" } ] },
{ "label": "Password expires", "value": "{pwdexpires} ({pwddays} days)", "colorWhen": [ { "when": "{pwddays} < 7", "color": "#FFB000" } ] },
{ "label": "Wi-Fi", "value": "{wifi} ({wifisignal} %)", "hideIfEmpty": true }
```

- `{certexpiry:filter}` and `{certdays:filter}` take, instead of the computer certificate, the valid
  certificate with a private key in the computer store whose subject, issuer, friendly name or
  template contains the filter text, e.g. `{certdays:WiFi certificate}`. With several matches the
  one valid longest counts.
- `{pwdexpires}` asks the domain controller (at most 15 seconds, result kept for 5 minutes);
  offline it shows `n/a`. In terminal server mode password and proxy are values of the user, all
  others apply to the computer.
- `{bitlocker}` and `{tpm}` read without administrator rights what Windows shows the user; when
  running as administrator or SYSTEM the values come directly from WMI.

**Truncating** – works with every placeholder, including custom fields:

| Notation | Result |
|---|---|
| `{cpu,20}` | at most the first 20 characters |
| `{cpu,20...}` | at most 20 characters, with `…` at the end if truncated |
| `{serial,-8}` | only the last 8 characters (`{serial,-8...}` with `…` at the front) |

Shorter values and `n/a` stay unchanged.

Notes:

- Registry hives: `HKLM`, `HKCU`, `HKCR`, `HKU`. The last segment is the value name.
- If WMI returns several values, they are joined with commas; with several matches the first counts.
- Values that cannot be determined yield `n/a`; the run does not abort.
- Unknown placeholders stay as literal text – this way typos show up on the wallpaper.

### Custom fields (`fields`)

A WMI query (or any other source) normally stands directly in the `value` of a line. If it is to be
used several times, it gets a name under `fields` and is then available everywhere as `{name}` – the
counterpart to the "Custom" fields of BGInfo:

```json
"fields": {
  "model": "{wmi:SELECT Model FROM Win32_ComputerSystem}",
  "operatingsystem": "{os} {displayversion} (Build {build})"
},
"items": [
  { "label": "Model", "value": "{model}" },
  { "label": "System", "value": "{operatingsystem}" }
]
```

- A definition may contain placeholders, other custom fields and free text.
- Custom fields take precedence over built-in names. Within its own definition the same name refers
  to the built-in value again: `"ipv4": "{ipv4} / {subnet}"` extends `{ipv4}`.
- `BGInfo-Reloaded.exe --list-tags [--config file]` shows the custom fields with their values.
- **Label:** a field can carry a label – in the editor it appears as “Bedeutung” (meaning) in the
  placeholder list and becomes the label of a line created by double-click or drag. The field is
  then stored like this (the short form without a label remains valid):
  `"model": { "value": "{wmi:SELECT Model FROM Win32_ComputerSystem}", "label": "Model" }`
- **Copying:** on the tab “Datei und Felder”, Ctrl+C copies the selected fields (name, value,
  label) as text; Ctrl+V pastes them into the field table of another editor window. If a field
  exists already, the editor asks whether to replace or skip it.

### Including a central file (`include`)

```json
"include": "\\\\fileserver.example.com\\share\\BGInfo-Reloaded.central.json"
```

The file named (local path, UNC or http(s) URL; relative to the folder of the configuration file)
provides shared `fields` and `items` – template: `BGInfo-Reloaded.central.sample.json`.

- Its **fields** apply in addition to your own; with the same name your own definition wins.
- Its **lines** appear where the entry `{ "includeItems": true }` stands in your own `items` (also
  several times or not at all – then only the fields are used).
- Everything else (appearance, background, `hosts`) remains the business of the including file. If
  the whole configuration is to be kept centrally, keep using `--config` (see "Central
  distribution").
- The file is read on every run and cached in `%LOCALAPPDATA%\BGInfo-Reloaded\include.<id>.cache.json` (one file per source).
  If it cannot be reached, the cache applies; the log states what was used.

### Filtering lines (`onlyOn`, `notOn`, `when`)

Every entry in `items` – including heading, spacer, drives and `includeItems` – can carry filters.
If several are given, all of them have to match.

| Filter | Meaning |
|---|---|
| `"onlyOn": ["SRV-*", "*-DC??"]` | only on machines whose name (or FQDN) matches one of the patterns |
| `"notOn": ["KIOSK-*"]` | not on matching machines |
| `"when": "{systemtype} = Server"` | only if the comparison is true; `*` and `?` are allowed on the right, case does not matter |
| `"when": "{env:SITE} != Berlin"` | only if the value does not match |
| `"when": "{env:SITE}"` | without a comparison: only if the text yields a value (not empty, not `n/a`) |
| `"when": "{rampercent} > 85"` | numeric comparison with `>`, `>=`, `<`, `<=` (since 2.26.0): on each side the first number in the text counts (`45 %` = 45, comma or point); if one side has no number (e.g. `n/a`), the condition is not met |

The comparison operator is only looked for outside of `{…}`; the first one applies.

**Blocks** group several entries under one condition – e.g. lines that only make sense on physical
hardware (`{virtual}` yields the German values `nein` or `ja (…)`):

```json
{ "block": "Physical", "when": "{virtual} = false" },
  { "label": "Form factor", "value": "{chassis}" },
  { "label": "BIOS date", "value": "{biosdate}" },
{ "endBlock": true },
{ "block": "VMs only", "when": "{virtual} = true*" },
  { "label": "Hypervisor", "value": "{virtual}" },
{ "endBlock": true }
```

The text after `"block"` is only a name for orientation. At the start of a block the same filters
apply as on every line (`onlyOn`, `notOn`, `when`); blocks may be nested, and lines inside a block
can additionally carry their own filters.

This way a single central file can contain lines that only appear on servers, only at one site or
only on certain machines. The groups under `hosts`, in contrast, switch off the whole panel or assign a completely different configuration file.

### Testing the configuration

```
BGInfo-Reloaded.exe --config my.json --preview preview.png
```

Prints all lines with their resolved values and saves the image without changing the wallpaper. A
faulty file (JSON syntax, unknown position, invalid colour) leads to a clear error message and exit
code `1`.

## Distribution: which way for what

The program is a single `BGInfo-Reloaded.exe` without installation, plus the configuration
(`BGInfo-Reloaded.json`) and, if used, background images. The editor is for admins only and is not
distributed. Which way fits depends on where the panel is to appear and who may update the exe:

| Environment | exe lives in | Configuration | Start | Updating |
|---|---|---|---|---|
| Single computer, test | any folder, configuration next to it | file next to the exe | `--register-task --watch` | `--update` by hand |
| Many workstations | per user under `%LOCALAPPDATA%\Programs\BGInfo-Reloaded\` | central (share or https), via group policy | `--register-task --watch` once per user | group policy: update folder, automatic |
| Workstations, program via software distribution | `C:\Program Files\BGInfo-Reloaded\` (only admins write) | central, via group policy | `--register-task --watch` once per user | by the software distribution; self-update off |
| Terminal server (RDS, Citrix) | `C:\Program Files\BGInfo-Reloaded\` | central, group policy in the **computer** configuration or `--config` | `--register-service` once per server | the service, from the update folder |
| additionally: lock screen | as above | as above | `--register-lockscreen-task` once per computer | – |

This applies everywhere:

- **Whoever may write decides what runs.** The self-update replaces the exe in its own folder – the user it runs
  as must be able to write there. If a shared exe lives in a folder all users may write to, one user can replace
  it for all others. So either one copy per user (`%LOCALAPPDATA%`, writable only by that user) with
  self-update, or one shared exe only admins may write, updated by the software distribution or the service.
  Only admins may write to the update folder on the share as well; signed installations only accept new
  versions signed the same way (see "Updating").
- **One configuration for all.** Instead of different files, one central file with host groups and profiles
  (see "Machine groups", "Profiles"); shared lines for several files via `include`. Put background images next to
  the central file – relative paths are relative to it.
- **On the road.** If the central source cannot be reached, the version loaded last applies (cache per source,
  see "Central distribution"). `--watch` renders again when docking and undocking.
- **SYSTEM reads with the computer account.** The service of the terminal server mode and the lock screen task
  run as SYSTEM and access a share as the computer account (`COMPANY\COMPUTER$`) – grant "Domain Computers" read
  access to the configuration, images and update folder. Set the group policy for them in the computer
  configuration; SYSTEM does not see the user configuration.

### Single computer

Put `BGInfo-Reloaded.exe` into a folder and run there:

```
BGInfo-Reloaded.exe --export-config                 create BGInfo-Reloaded.json as a template (or use the editor)
BGInfo-Reloaded.exe --preview preview.png           have a look without changing the wallpaper
BGInfo-Reloaded.exe --register-task --watch         autostart: at logon, every 30 minutes, on resolution changes
BGInfo-Reloaded.exe --task-status                   check
```

### Many workstations

1. Create an **update folder** on a share, e.g. `\\fileserver.example.com\share\BGInfo-Reloaded` (admins write,
   users read), and put the current `BGInfo-Reloaded.exe` into it.
2. Put the **central configuration** next to it, e.g. `\\fileserver.example.com\share\BGInfo-Reloaded.json`, and
   check it first:

   ```
   BGInfo-Reloaded.exe --config \\fileserver.example.com\share\BGInfo-Reloaded.json --preview test.png
   ```

3. **Group policy** (see "Group policy (ADMX)"): *Configuration* = path of the central file, *Update folder* =
   the share from step 1, *Automatic update* = enabled.
4. Put the exe per user into `%LOCALAPPDATA%\Programs\BGInfo-Reloaded\` and set up the autostart **once per
   user** (without `--config` – every run takes the source from the policy):

   ```
   "%LOCALAPPDATA%\Programs\BGInfo-Reloaded\BGInfo-Reloaded.exe" --register-task --watch
   ```

   Setting it up again does no harm, it overwrites the tasks. From now on every run fetches a new version from
   the update folder; to distribute one, putting the new exe there is enough.
5. Check on one computer: `BGInfo-Reloaded.exe --task-status` shows the tasks, the configuration and the group
   policy values; the log is `%LOCALAPPDATA%\BGInfo-Reloaded\bginfo.log`.

**Program via software distribution:** distribute the exe to `C:\Program Files\BGInfo-Reloaded\`, disable
*Automatic update* in the group policy and run step 4 with this path. New versions then only come through the
software distribution.

### Terminal server (RDS, Citrix)

1. Put the exe into `C:\Program Files\BGInfo-Reloaded\`; configuration and update folder as above, the group
   policy in the **computer** configuration (or `--config` when setting up).
2. In a console "Run as administrator", once per server:

   ```
   "C:\Program Files\BGInfo-Reloaded\BGInfo-Reloaded.exe" --register-service
   ```

3. If user tasks were set up before: `--unregister-task` once per user (until then they run empty).
4. Check: `--task-status` (service running, age of the machine values) and
   `%ProgramData%\BGInfo-Reloaded\service\service.log`.

What the service does and what it switches off: see "Terminal server mode".

### Lock screen

In addition to one of the ways above, once per computer as administrator:

```
"C:\Program Files\BGInfo-Reloaded\BGInfo-Reloaded.exe" --register-lockscreen-task
```

Without `--config` the group policy of the computer configuration or the file next to the exe applies. Details
under "Lock screen".

## Central distribution

There are two ways, which can also be combined.

**Distribute the file along with the exe** – copy `BGInfo-Reloaded.json` through software
distribution/GPO next to the exe or to `%ProgramData%\BGInfo-Reloaded\`. Works without a network
connection; changes have to be distributed again.

**Reference a central source** – the file is on a share or web server; changes take effect on all
machines with the next run:

```
BGInfo-Reloaded.exe --register-task --config \\fileserver.example.com\share\BGInfo-Reloaded.json
BGInfo-Reloaded.exe --register-task --config https://intranet.example/BGInfo-Reloaded.json
```

Alternatively set the group policy “Configuration” (see below) or the environment variable
`BGINFORELOADED_CONFIG`; the call then needs no `--config`.

After every successful load a central source is copied to
`%LOCALAPPDATA%\BGInfo-Reloaded\config.<id>.cache.json` – since 2.31.1 one file per source; before, a shared `config.cache.json` would have supplied the content of another file loaded in between. If it cannot be reached (notebook on the road,
server down), this cache is used; if there is none yet, the default values apply. In both cases the
run does not fail; the log contains a warning. Since 2.24.0 the same applies when a network source
(URL, UNC) delivers something unusable – an HTML page (e.g. the sign-in page of a captive portal) or
broken JSON: only what could be read is cached. This also applies to group files, the `include` file
and list files. A local file with an error still stops the run with a clear message.

### Group policy (ADMX)

Since 2.31.0 the configuration and the update folder can be set through group policy – without task
arguments or environment variables, and users cannot change the values. The template is in the
`policies/` folder of the repository:

| File | Target |
|---|---|
| `policies/BGInfo-Reloaded.admx` | `%SystemRoot%\PolicyDefinitions\` or the central store (`\\<domain>\SYSVOL\<domain>\Policies\PolicyDefinitions\`) |
| `policies/de-DE/BGInfo-Reloaded.adml` | subfolder `de-DE` next to it |
| `policies/en-US/BGInfo-Reloaded.adml` | subfolder `en-US` next to it |

The settings appear under *Administrative Templates → BGInfo-Reloaded*, in both the computer and the
user configuration. They write to `Software\Policies\BGInfo-Reloaded` (HKLM or HKCU); if a value is
set in both, the computer's value applies. Not configured = the configuration file applies.

| Setting | Value (registry) | replaces |
|---|---|---|
| Configuration | `ConfigPath` (text, environment variables allowed) | source of the configuration – after `--config`, before `BGINFORELOADED_CONFIG` |
| Self-update → Update folder | `UpdatePath` (text) | `update.path` |
| Self-update → Automatic update | `UpdateAuto` (DWORD 1/0) | `update.auto` |
| Self-update → Take the program | `UpdateProgram` (DWORD 1/0) | `update.program` |
| Self-update → Take the editor | `UpdateEditor` (DWORD 1/0) | `update.editor` |
| Self-update → Take the configuration | `UpdateConfig` (DWORD 1/0) | `update.config` |
| Self-update → Take background images | `UpdateBackgrounds` (DWORD 1/0) | `update.backgrounds` |

The update values apply to every run and to `--update`, also when the configuration comes from a
group file or a profile; update settings dropped because of an insecure `http://` source do not
affect them – the policy always applies. Nothing changes in the file itself. Which values currently
apply is shown by `--task-status` and in the log (`Gruppenrichtlinie: …`); the editor shows a notice
at the top and locks the update fields the policy sets (the file's value is still what gets saved).

## Inventory report (`report`)

Since 2.25.0 every run can store the collected values as a file – for an inventory tool that picks
them up on the machine (e.g. an agent running as SYSTEM), or one file per machine in a folder on a
share. It is off by default.

```json
"report": {
  "local": true,                                   // %ProgramData%\BGInfo-Reloaded\inventory\<SID>.json
  "path": "\\\\fileserver.example.com\\share\\inventory",  // additionally <machine>.json or .csv
  "format": "Json",                                 // format in "path": Json or Csv
  "panel": true                                     // include the panel lines
}
```

- **Locally** every user writes a file of their own, named after their SID: under `%ProgramData%`
  users may create new files but not change other users' files. Whoever takes over the data uses
  the newest file (`generated`). SYSTEM and administrators can read all of them.
- **`path`**: one file per machine, replaced on every run. All users need write access there; a
  relative path is relative to the folder of the configuration file.
- The report is also written on machines without a panel (host group "no panel"), not with
  `--preview`. An error while writing is logged as a warning; the run continues.
- **The values come from the user context** – they are self-reported and not tamper-proof. Use
  measurements of your own for security or compliance decisions.
- In the editor all settings are on the tab “Operations (Betrieb)”, section “Inventory report”.
- To try it: `BGInfo-Reloaded.exe --export-inventory report.json --config …`, or "Save this
  computer's report…" in the editor.

**Structure (JSON, schema 2)** – fields are only added; if a meaning changes, `schema` goes up:

| Field | Content |
|---|---|
| `schema` | version of this structure: 2 since 2.32.0 (values always English, yes/no as `true`/`false`); 1 up to 2.31 (German values, `ja`/`nein`) |
| `source`, `version` | `BGInfo-Reloaded` and the program version |
| `generated` | time in UTC, `yyyy-MM-ddTHH:mm:ssZ` |
| `host`, `fqdn` | machine name and full name |
| `user`, `userSid` | logged-on user (`DOMAIN\name`) and their SID |
| `config` | `source` (loaded configuration), `version` (`version` of the file), `profile` (active profile, `null` = default profile) |
| `values` | all built-in placeholders (as in `--list-tags`) with their value; `null` = not available |
| `fields` | the custom fields (`fields`) with their value |
| `drives` | per fixed disk `drive`, `volume`, `fileSystem`, `totalGB`, `freeGB`, `usedPercent` (numbers) |
| `panel` | only with `"panel": true` and when the panel is shown: the lines as `{ "section": … }` or `{ "label": …, "value": … }` |

Date and number values in `values` and `fields` always use the neutral format (`yyyy-MM-dd`, dot as
decimal separator), independent of `format`; sizes keep their unit (e.g. `"16 GB"`). The CSV version
has two columns (`name;value`) with paths such as `values.ram`, `fields.Support`, `drives.C.freeGB`,
`panel.3.label`.

## System information as text (`--copy-info`, `--print-info`)

Since 2.29.0 users can paste the panel's data straight into a ticket instead of copying it off the
screen:

```
BGInfo-Reloaded.exe --copy-info              into the clipboard, then a short message
BGInfo-Reloaded.exe --print-info > info.txt  print as text
BGInfo-Reloaded.exe --register-shortcut      create the start menu shortcuts “Systeminfos kopieren”
                                             and “Systeminfos aus-einblenden”
BGInfo-Reloaded.exe --unregister-shortcut    and remove them again
```

- The text holds the same lines as the panel (profile, host group, filters and blocks apply the same
  way): host name and time at the top, then headings on a line of their own with `Label: value` below.
  Values split with `split` are joined into one line again; bars, QR codes and pictures are left out.
- It copies even on computers where a host group switches the panel off – the user asked for it
  explicitly.
- The shortcuts go into the signed-in user's start menu: `Systeminfos kopieren` starts the exe with
  `--copy-info`, `Systeminfos aus-einblenden` with `--toggle` (see “Hiding the panel”). With
  `--config` when creating them, they take that configuration along. No admin rights needed.
  `--register-task` does not create them – distribute them to all users e.g. with a logon script or GPO.
- If copying fails (clipboard busy), an error message is shown.

## Hiding the panel (`--hide`, `--show`, `--toggle`)

Before sharing the screen or giving a presentation, the system information (IP, user, serial
number …) can be hidden – since 2.29.0:

```
BGInfo-Reloaded.exe --hide         hide until --show or the next logon
BGInfo-Reloaded.exe --hide 60m     hide for 60 minutes (also 2h, 1d)
BGInfo-Reloaded.exe --show         show it again
BGInfo-Reloaded.exe --toggle       toggle, then a short message (start menu shortcut)
```

- Hidden means: the background without the panel and without overlays, as on a computer without a
  panel. The inventory report is still written in full; `--preview` always shows the panel.
- The state applies per user and ends at the latest with logoff or restart. The refresh task respects
  it; a `--watch` instance notices hiding, showing and the end of a duration within 15 seconds. Without
  `--watch`, only the next run after the duration shows the panel again.
- Pass the same configuration as the autostart with `--config` (the shortcut from
  `--register-shortcut` does that by itself).
- In the editor: tab “Autostart and tools (Autostart und Werkzeuge)” → “Panel auf diesem Rechner ausblenden” / “wieder einblenden”.

**Automatically during presentations:** with `"panel": { "hideInPresentation": true }` the panel is
left out while Windows is in presentation mode or a full-screen application is running (e.g. a slide
show, a full-screen video). This works with the autostart that “reacts to resolution changes”
(`--watch`) within 15 seconds, otherwise only on the next run. Windows cannot tell whether the screen
is being shared in Teams or the like – that is what `--toggle` is for.

## Lock screen (`--lockscreen`)

Since 2.30.0 the panel can also go on the lock screen – e.g. computer name and helpdesk number for
someone standing in front of a locked device. It is set up once per computer, in a console started
"As administrator":

```
BGInfo-Reloaded.exe --register-lockscreen-task --config \\fileserver.example.com\share\BGInfo-Reloaded.json
```

This creates the task "BGInfo-Reloaded - Lockscreen": as SYSTEM, at system start and then every
60 minutes (`--interval-minutes`, `0` = only at system start), and runs it once. Remove it with
`--unregister-lockscreen-task` – that also takes back the lock screen image.

```jsonc
"lockScreen": {
  "profile": "Lockscreen",   // leave out = profile of the computer (host group or default profile)
  "resolution": "1920x1080", // size of the image
  "scaling": 100             // scaling for font and spacing in percent
}
```

- The task runs without a signed-in user and does not know their screen – hence the fixed
  resolution. Windows fits the image to the screen.
- A profile of its own is recommended: placeholders such as `{username}` show `SYSTEM` there, and
  user-related values (`{http:…}` with sign-in, `HKCU`) are missing.
- The background is `wallpaper.path` of the profile; without it a plain area
  (`wallpaper.backgroundColor`) – there is no user wallpaper there.
- The image is stored under `%ProgramData%\BGInfo-Reloaded\lockscreen\` (with a new name per run) and
  set via the registry key `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\PersonalizationCSP`. Windows
  only evaluates it in Enterprise and Education (or newer Pro editions).
- If a group policy prescribes the lock screen image ("Force a specific default lock screen image"),
  BGInfo-Reloaded leaves it unchanged with a warning in the log.
- On computers for which a host group switches the panel off, the lock screen stays unchanged.
- The configuration must be readable for the computer account (share permissions for "Domain
  Computers").
- Log of the task: `%SystemRoot%\System32\config\systemprofile\AppData\Local\BGInfo-Reloaded\bginfo.log`.
- Try it without administrator rights: `BGInfo-Reloaded.exe --lockscreen --preview lock.png` only
  renders into a file. In the editor: tab "Operations (Betrieb)", section "Lock screen (Sperrbildschirm)".

## Terminal server mode (`--register-service`)

Since 2.31.0. On a terminal server (Microsoft RDS, Citrix) the normal per-user autostart would need two tasks per
user and – with `--watch` – a permanently running process. In terminal server mode **one service** serves all
sessions instead:

```
BGInfo-Reloaded.exe --register-service --config \\fileserver.example.com\share\BGInfo-Reloaded.json
```

(as administrator, from a local copy of the exe, e.g. under `C:\Program Files\BGInfo-Reloaded\`; without
`--config` the group policy, the file next to the exe or the one under `%ProgramData%` applies). The service
`BGInfo-Reloaded` runs as SYSTEM and

- renders a session as soon as someone **logs on** (once the desktop is there) or **reconnects** – also from another
  client with another resolution,
- additionally renders all active sessions every `terminalServer.refreshMinutes` minutes (default 30),
- for this starts `BGInfo-Reloaded.exe` briefly **in the user's session** (at low priority, at most
  `terminalServer.maxParallel` at a time, default 4). The process sets the image and ends – nothing stays in memory
  per user,
- skips sessions without a desktop (published applications: no `explorer.exe`) and disconnected sessions,
- determines the **machine values** (WMI, event log, `reg:HKLM\…`, network – e.g. `{os}`, `{cpu}`, `{ram}`,
  `{lastbsod}`) once per pass and stores them under `%ProgramData%\BGInfo-Reloaded\service\` (only SYSTEM and
  administrators may write there); the sessions only determine user and session values themselves (`{user}`,
  `{rdpclient}`, `{resolution}`, `reg:HKCU\…`, `{env:…}`, `{http:…}`),
- does the self-update (`update.auto`) and the inventory report for the whole computer (file `S-1-5-18.json` or
  `<computer>.json` under `report.path`) – not every session.

After a self-update the service ends and the service control manager restarts it with the new version after one
minute. Its log is `%ProgramData%\BGInfo-Reloaded\service\service.log`; the runs in the sessions write to the user's
log as before. `--task-status` shows whether the service is set up and running; `--unregister-service` removes it.

A change of resolution **within** a running session (resizing the RDP client window) is not seen by the service –
only at the next reconnect or in the next interval.

### What is switched off in terminal server mode

As long as the service is set up, everything users would otherwise set up per session is switched off – unless it
is allowed in `terminalServer` (in the editor: tab “Operations (Betrieb)”, section “Terminal server mode (Terminalserver-Modus)”):

```jsonc
"terminalServer": {
  "refreshMinutes": 30,      // all sessions every 30 minutes; 0 = only at logon/reconnect
  "maxParallel": 4,          // at most 4 sessions at a time
  "lockScreen": false,       // lock screen (--lockscreen, --register-lockscreen-task)
  "shortcuts": false,        // start menu shortcuts per user (--register-shortcut)
  "userAutostart": false,    // autostart per user (--register-task, --watch, runs from user tasks)
  "sessionUpdate": false,    // self-update in every session instead of in the service
  "sessionInventory": false  // inventory report in every session instead of in the service
}
```

Switched-off commands say so and end with exit code 1 (`--register-…`) or 0 (runs from tasks already set up – they
run empty without the task scheduler showing an error). Existing user tasks can be removed per user with
`--unregister-task` (e.g. in the logon script). `--hide`, `--show`, `--toggle`, `--copy-info`, `--print-info` and
`--preview` remain allowed.

## Autostart

```
BGInfo-Reloaded.exe --register-task
```

creates two scheduled tasks for the currently logged-on user:

| Task | Trigger |
|---|---|
| `BGInfo-Reloaded - Logon` | at every logon |
| `BGInfo-Reloaded - Refresh` | every 30 minutes (or `--interval-minutes`) |

The tasks also run on battery power. Only the logon task with `--watch` has no time limit (it runs
until logoff); every other run is stopped by the Task Scheduler after 15 minutes, so that a hanging
run (WMI, share) does not block every further start. Applies to tasks set up with 2.23.0 or later –
set up older tasks once more.

### Reacting to resolution changes

```
BGInfo-Reloaded.exe --register-task --watch
```

The logon task then starts the exe with `--watch`: it renders at logon and stays active invisibly in
the background until logoff. If resolution, scaling, number or arrangement of the monitors changes
(docking, RDP session with a different window size, switching monitors), the wallpaper is
re-rendered after about two seconds; a pure scaling change is detected after 15 seconds at the
latest. At most one such instance runs per session; the refresh task keeps working in parallel.
With `"fit": "None"` this is of no use because the result then does not depend on the resolution.
To try it without a task, `BGInfo-Reloaded.exe --watch` is enough; the instance is ended through
Task Manager or by logging off.

- Admin rights are not required; no password is stored.
- The tasks deliberately run in the user context, not as SYSTEM – SYSTEM has no visible desktop and
  cannot set a wallpaper. The call therefore has to be made per user (e.g. through a logon script).
- The tasks point to the path where the exe was when registering. If it is moved, run
  `--register-task` again.
- Registering again overwrites the existing tasks, e.g. to change the interval or `--config`.

## Log file and troubleshooting

Every run (except `--help`, `--version` and `--list-tags`) is logged to
`%LOCALAPPDATA%\BGInfo-Reloaded\bginfo.log` – when run as a task this is the only error display.
The messages are German (`FEHLER` = error, `Ende` = end):

```
2026-10-01 15:23:00 INFO   --- Start COMPANY\user: --config \\fileserver.example.com\share\BGInfo-Reloaded.json
2026-10-01 15:23:00 INFO   Konfiguration: \\fileserver.example.com\share\BGInfo-Reloaded.json
2026-10-01 15:23:00 FEHLER Fehler: Konfiguration '…' ist kein gueltiges JSON: …
2026-10-01 15:23:00 FEHLER --- Ende, Exit-Code 1
```

From 256 KB on the file becomes `bginfo.log.old`; exactly one predecessor file is kept.

| Symptom | Cause / remedy |
|---|---|
| The wallpaper does not change | check the log; if it says `FEHLER`, the configuration is usually invalid |
| `{something}` appears literally on the wallpaper | the placeholder is misspelled |
| The value is `n/a` | the source returns nothing (check the WMI class/property, registry path or file) – test with `--preview` |
| An old configuration is used | the central source cannot be reached, the cache is used (warning in the log) |
| A different background image is wanted | set `wallpaper.path`, or delete `original.txt` (see below) and choose the wallpaper again in Windows |

### Windows event log (`eventLog`)

Since 2.34.0 BGInfo-Reloaded also writes to the Windows event log “Application” (source
`BGInfo-Reloaded`) – so monitoring and event forwarding see errors without reading every user's log
file. At most one entry per run, with the header line and the messages:

```json
"eventLog": { "level": "Error" }
```

| `level` | written |
|---|---|
| `Off` | nothing |
| `Error` (default) | runs with errors – ID 3, level Error |
| `Warning` | additionally runs with warnings (ID 2, level Warning) and installed updates (ID 10, Information) |
| `Information` | additionally every run without anything special (ID 1) |

The source must be registered once per computer (`--register-eventlog` as administrator; so do
`--register-service`, `--register-lockscreen-task` and the service of the terminal server mode).
Without a registered source the entries still land in the log, but Event Viewer then shows only a
note that the description is missing, with the text below. In the editor: tab “Betrieb”,
“Windows-Ereignisprotokoll” – it also says whether the source is registered on this computer.

### Files in `%LOCALAPPDATA%\BGInfo-Reloaded\`

| File | Content |
|---|---|
| `wallpaper_bginfo_m1_….jpg` etc. | the generated wallpapers per monitor (the name changes on every run, old ones are removed); with `Single` the file is called `wallpaper_bginfo.jpg` |
| `original.txt` | path of the unmodified original wallpaper |
| `original_copy.jpg` | saved copy of the original in case Windows only knew its own working copy |
| `config.….cache.json` | the last configuration loaded successfully, per source (`--config`, group policy, environment variable; since 2.31.1 – an old `config.cache.json` is no longer used) |
| `include.….cache.json` | the last `include` file loaded successfully, per source (since 2.31.1, before `include.cache.json`) |
| `group.….cache.json`, `hosts.….cache.txt` | the last version of a host group's configuration file or list file, per source |
| `http-cache.json` | last values read by `{http:…}` (keys as a hash of the address) |
| `bginfo.log`, `bginfo.log.old` | log |
| `update.json` | remembered repository for `--update` |

For a complete reset run `--unregister-task`, delete this folder and choose the wallpaper again in
the Windows settings.

## Updating

**From a folder** (local or UNC share – for machines without access to GitHub):

```jsonc
"update": {
  "path": "\\\\fileserver.example.com\\share\\BGInfo-Reloaded",   // folder with the current files
  "auto": true,                                   // check on every run and update automatically
  "program": true,                                // BGInfo-Reloaded.exe (default: on)
  "editor": true,                                 // BGInfo-Reloaded-Editor.exe, where present (default: on)
  "config": false,                                // BGInfo-Reloaded.json (default: off)
  "backgrounds": false                            // background*.* and the subfolder backgrounds\ (default: off)
}
```

What is fetched from the folder:

| Switch | Files | When | Default |
|---|---|---|---|
| `program` | `BGInfo-Reloaded.exe` | if the one in the folder has a higher version | on |
| `editor` | `BGInfo-Reloaded-Editor.exe` | if it has a higher version – and only where the editor is already next to the exe | on |
| `config` | `BGInfo-Reloaded.json` | if the one in the folder is newer (modification date); the previous one is kept as `.bak` | off |
| `backgrounds` | `background*.*` and all files in the subfolder `backgrounds\` | whatever is newer or missing locally | off |

All files end up next to the exe (those from `backgrounds\` in the subfolder of the same name).
Locally newer files are not overwritten, and nothing is deleted. A fetched configuration applies
from the next run – the file in the folder should contain the same `update` section, otherwise the
synchronisation ends with it. In the editor the switches are on the tab “Update”;
every checkbox shows the affected files as a tooltip.

```
BGInfo-Reloaded.exe --update                    update from the folder in "update.path"
BGInfo-Reloaded.exe --update --check-only       only check
BGInfo-Reloaded.exe --update --from <folder>    once from a different folder
```

If the folder contains a `BGInfo-Reloaded.exe` with a higher file version than the running one, it
is copied next to the program's own exe and then swapped in; it becomes active on the next start.
Until then the previous version remains as `BGInfo-Reloaded.exe.old`. An older or equal version in
the folder is never installed. If the editor is also present next to the exe, it is updated from
the same folder.

- With `"auto": true` every normal run (including the autostart task) checks the folder by itself.
  If there is nothing to do, nothing is written to the log about it. If the folder is unreachable
  or the program folder is not writable, there is a warning; the run itself continues.
- With `"auto": false` (default) this only happens when `--update` is called.
- Without `update.path`, `"auto": true` checks `update.repo` (GitHub) instead, at most every 20 hours – see
  “From GitHub releases”.
- A relative path is relative to the folder of the configuration file. URLs are not supported here.
- To roll out a new version it is enough to put the new files into the folder.
- **Security:** whoever may write to this folder decides which program runs on the machines.
  Restrict write access there to the admins; users only need read access. The program folder on the
  machines must be writable for the user, otherwise the exe cannot replace itself.
- **Signature (since 2.24.0):** if the installed exe has a valid signature (Authenticode), a new
  version is only installed if it is also validly signed by the same publisher (same certificate
  name) – otherwise the old one stays, and the log states why. The local copy is checked, not the
  file in the folder. Supply signed installations from signed builds only (the exe in the GitHub
  releases are unsigned). An unsigned installation still accepts any higher version.
- If the configuration comes unsecured over `http://`, `update.path` and `update.auto` from it are
  not used (warning in the log) – otherwise whoever tampers with the connection could slip in an
  update folder of their own. `https://`, local paths and UNC paths are not affected.
- With `"config": true` the `BGInfo-Reloaded.json` from the folder is only taken over if it can be
  read; a broken file does not replace the local one.

**From GitHub releases** (no SDK needed on the target machine):

```
BGInfo-Reloaded.exe --update                    (repository from update.repo, default Kilowatt-W/kw-releases)
BGInfo-Reloaded.exe --update --repo Kilowatt-W/bginfo-reloaded   (another repository, remembered)
BGInfo-Reloaded.exe --update --check-only
```

Looks among the releases of the repository for the one with the highest version whose tag is `v1.3.0`,
`1.3.0` or `bginfo-reloaded-v1.3.0` and which has an asset `BGInfo-Reloaded.exe` – releases of other tools in the
same repository (e.g. `openboox-v…`) are skipped, as are drafts and pre-releases. If it is newer than its own
version, the asset is downloaded; if GitHub states a SHA-256 checksum, it must match. If the editor lies next to the exe and is older
than the release, `BGInfo-Reloaded-Editor.exe` is fetched too (it is never newly placed anywhere).
The new version becomes active on the next start.

The repository is part of the configuration – as an address or short `owner/name`. The default (since 2.33.0)
is the shared release repository `Kilowatt-W/kw-releases`, where the release workflow puts every version as
`bginfo-reloaded-v<version>`. The releases in the source repository `Kilowatt-W/bginfo-reloaded` continue to
exist; configurations pointing there keep working.

```jsonc
"update": { "repo": "https://github.com/Kilowatt-W/kw-releases" }   // "" = no update from GitHub
```

**In the editor:** on the tab “Update” a button with a sync symbol sits next to
the field “GitHub-Repository”. It checks the highest release immediately, fetches program and editor
if needed, shows the output and offers a restart if the editor was updated. “Vorgabe” (default)
enters the address above again. The toolbar button “Aktualisieren” takes the same route if no
update folder is entered.

**Automatically (since 2.33.0):** with `"auto": true` and without `update.path` every normal run (also
`--watch` and the service of the terminal server mode) checks `update.repo` – at most every 20 hours, so that the
logon the next morning checks again but not every run asks GitHub (without sign-in GitHub allows 60 requests per
hour and internet connection). The time is stored in `%LOCALAPPDATA%\BGInfo-Reloaded\github-update-check.txt`,
also after a failed check. A newer version is installed right away (`update.program`/`editor` apply as for the
folder); only what happens goes to the log, errors only as a warning. If `update.path` is set, only the folder
counts. **Caution:** the exe in the GitHub releases are not signed, and the signature check exists only for the
update from a folder – so supply signed installations from a folder or set `update.repo` to `""`.
A repository given with `--repo` is
still remembered per user in `%LOCALAPPDATA%\BGInfo-Reloaded\update.json`. A private repository
cannot be reached without signing in.

**From source** (requires `git.exe` and the .NET SDK 10 on the machine; `src\BGInfo-Reloaded.csproj` is
built, and a newly given address replaces the one of the existing clone):

```
BGInfo-Reloaded.exe --update-source https://github.com/Kilowatt-W/bginfo-reloaded.git --branch main
```

Without `--repo` and without `--from`: first the folder from `update.path`, otherwise `update.repo`,
otherwise the remembered GitHub repository. All three paths have been tested: from a folder, through GitHub releases and
from the source code (the last two with 2.26.0 → 2.26.1 against this repository).

## Building it yourself

```powershell
.\Build.ps1
```

Requires the [.NET SDK](https://dotnet.microsoft.com/download) (10 or newer) and puts
`BGInfo-Reloaded.exe` and `BGInfo-Reloaded-Editor.exe` into the folder `publish_tmp`. New built-in
placeholders are added in `src/ValueResolver.cs`; the version number is in
`src/BGInfo-Reloaded.csproj`. With `-SignCertThumbprint <thumbprint>` (optionally
`-TimestampServer <URL>`) both exe files are signed with a code signing certificate from the
certificate store (see README, "Signing").
