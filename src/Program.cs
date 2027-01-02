using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using BgInfoReloaded;
using Microsoft.Win32;

[SupportedOSPlatform("windows")]
static class EntryPoint
{
    private const int ATTACH_PARENT_PROCESS = -1;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(int dwProcessId);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetStdHandle(int nStdHandle);

    [DllImport("kernel32.dll")]
    private static extern int GetFileType(IntPtr hFile);

    private const int STD_OUTPUT_HANDLE = -11;
    private const int FILE_TYPE_UNKNOWN = 0;

    [StructLayout(LayoutKind.Explicit, CharSet = CharSet.Unicode)]
    private struct INPUT_RECORD
    {
        [FieldOffset(0)] public ushort EventType;
        [FieldOffset(4)] public int KeyDown;
        [FieldOffset(8)] public ushort RepeatCount;
        [FieldOffset(10)] public ushort VirtualKeyCode;
        [FieldOffset(12)] public ushort VirtualScanCode;
        [FieldOffset(14)] public char UnicodeChar;
        [FieldOffset(16)] public uint ControlKeyState;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateFile(string fileName, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool WriteConsoleInput(IntPtr consoleInput, INPUT_RECORD[] buffer, uint length, out uint written);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    private static bool _attachedToParentConsole;

    static int Main(string[] args)
    {
        ValueFormat.PinInvariantCulture();
        var exitCode = MainCore(args);
        ReleaseParentConsole();
        return exitCode;
    }

    /// <summary>
    /// Die Shell wartet nicht auf eine fensterlose exe: ihr Prompt steht schon da, bevor unsere Ausgabe
    /// kommt, danach blinkt die Schreibmarke in einer leeren Zeile und es sieht aus, als haenge das
    /// Programm, bis man Enter drueckt. Deshalb am Ende ein Enter in den Eingabepuffer der Konsole
    /// legen - die Shell zeichnet daraufhin ihren Prompt neu. Nur, wenn wir uns an eine fremde Konsole
    /// angehaengt haben (nicht bei Umleitung, Task oder Doppelklick).
    /// </summary>
    private static void ReleaseParentConsole()
    {
        if (!_attachedToParentConsole)
        {
            return;
        }

        try
        {
            Console.Out.Flush();
            Console.Error.Flush();

            const uint GENERIC_READ_WRITE = 0xC0000000;
            const uint FILE_SHARE_READ_WRITE = 3;
            const uint OPEN_EXISTING = 3;
            var input = CreateFile("CONIN$", GENERIC_READ_WRITE, FILE_SHARE_READ_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
            if (input == IntPtr.Zero || input == new IntPtr(-1))
            {
                return;
            }

            const ushort KEY_EVENT = 1;
            const ushort VK_RETURN = 0x0D;
            var enter = new INPUT_RECORD { EventType = KEY_EVENT, KeyDown = 1, RepeatCount = 1, VirtualKeyCode = VK_RETURN, VirtualScanCode = 0x1C, UnicodeChar = '\r' };
            var release = enter;
            release.KeyDown = 0;
            WriteConsoleInput(input, new[] { enter, release }, 2, out _);
            CloseHandle(input);
        }
        catch
        {
            // reine Kosmetik
        }
    }

    private static int MainCore(string[] args)
    {
        // Fensterlose exe (OutputType=WinExe): aus einer Konsole gestartet haengen wir uns an diese an,
        // damit Hilfe/Fehlermeldungen sichtbar bleiben. Muss vor der ersten Console-Nutzung passieren.
        // Ohne aufrufende Konsole (Scheduled Task, Doppelklick) schlaegt das fehl und die Ausgabe
        // verpufft einfach - genau das gewuenschte Verhalten.
        // Ist stdout bereits umgeleitet (Datei/Pipe), NICHT anhaengen: AttachConsole wuerde die
        // geerbten Handles durch die Konsole ersetzen und die Umleitung bliebe leer.
        var stdout = GetStdHandle(STD_OUTPUT_HANDLE);
        if (stdout == IntPtr.Zero || stdout == new IntPtr(-1) || GetFileType(stdout) == FILE_TYPE_UNKNOWN)
        {
            _attachedToParentConsole = AttachConsole(ATTACH_PARENT_PROCESS);
        }
        else
        {
            // Umgeleitete Ausgabe (Datei/Pipe) als UTF-8 schreiben - sonst landen Umlaute in der
            // ANSI-Codepage des Rechners in der Datei. Bewusst ueber eigene Writer statt
            // Console.OutputEncoding: das wuerde die Codepage einer Konsole umstellen wollen, die es
            // hier gar nicht gibt.
            var utf8 = new System.Text.UTF8Encoding(false);
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = true });
            Console.SetError(new StreamWriter(Console.OpenStandardError(), utf8) { AutoFlush = true });
        }

        // Sprache: --language vor "language" der Konfiguration (setzt AppConfig.Load) vor der Anzeigesprache von Windows.
        var language = GetStringOption(args, "--language");
        if (language != null && L.Parse(language) == null)
        {
            Console.Error.WriteLine(L.T($"Fehler: --language '{language}' ist unbekannt - erlaubt sind de, en.",
                $"Error: --language '{language}' is unknown - allowed are de, en."));
            return 1;
        }
        L.SetCommandLine(language);
        AppConfig.FollowsConfiguredLanguage = true;

        // Systeminfos als Text: vor der Kopfzeile, damit --print-info nur den Text ausgibt (umleitbar).
        if (args.Contains("--print-info") || args.Contains("--copy-info"))
        {
            WallpaperInterop.EnableDpiAwareness();
            return PrintOrCopyInfo(GetStringOption(args, "--config"), copy: args.Contains("--copy-info"));
        }

        Console.WriteLine(L.T($"BGInfo-Reloaded {GitHubUpdater.CurrentVersion} - eigenstaendiger, quelloffener BGInfo-Ersatz",
            $"BGInfo-Reloaded {GitHubUpdater.CurrentVersion} - standalone, open-source BGInfo replacement"));

        if (args.Contains("--version") || args.Contains("-v"))
        {
            // Versionsnummer wurde oben schon ausgegeben - hier reicht ein sauberer Exit.
            return 0;
        }

        if (args.Contains("--help") || args.Contains("-h") || args.Contains("/?"))
        {
            PrintHelp();
            return 0;
        }

        // Vor jeder Abfrage von Aufloesung/DPI - sonst liefert Windows bei Skalierung virtuelle Pixel.
        WallpaperInterop.EnableDpiAwareness();

        if (args.Contains("--list-tags"))
        {
            // Reine Auskunft, bewusst ohne Logdatei (die Liste wuerde das Log nur aufblaehen).
            try
            {
                TagList.Print(GetStringOption(args, "--list-tags"), GetStringOption(args, "--config"));
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(L.T($"Fehler: {ex.Message}", $"Error: {ex.Message}"));
                return 1;
            }
        }

        // Terminalserver-Dienst (von der Dienststeuerung gestartet): eigenes Log unter %ProgramData%.
        if (args.Contains("--service"))
        {
            return SessionService.RunAsService(args, GetStringOption(args, "--config"));
        }

        RunLog.Start(args);
        Console.WriteLine($"Version {GitHubUpdater.CurrentVersion}, Log: {RunLog.LogFile}");
        var exitCode = Run(args);
        RunLog.Finish(exitCode);
        return exitCode;
    }

    private static int Run(string[] args)
    {
        try
        {
            var configSource = GetStringOption(args, "--config");

            if (args.Contains("--export-config"))
            {
                ExportConfig(GetStringOption(args, "--export-config"), configSource, args.Contains("--with-placeholders"));
                return 0;
            }

            if (args.Contains("--export-inventory"))
            {
                ExportInventory(GetStringOption(args, "--export-inventory"), configSource);
                return 0;
            }

#if DEBUG
            // Nur im Debug-Build: Werte des Rechners ablegen wie der Dienst - zum Testen ohne Dienst (siehe AGENTS.md).
            if (args.Contains("--debug-record-machine-values"))
            {
                var recorder = MachineValues.StartRecording();
                MachineValues.Current = recorder;
                var (debugConfig, _) = AppConfig.Load(configSource);
                SystemInfoCollector.Collect(debugConfig);
                MachineValues.Current = null;
                recorder.TrySave();
                Console.WriteLine(L.T($"{recorder.Count} Werte abgelegt: {MachineValues.FilePath}", $"{recorder.Count} values stored: {MachineValues.FilePath}"));
                return 0;
            }
            if (args.Contains("--debug-sessions"))
            {
                foreach (var session in SessionProcess.ActiveSessions())
                {
                    var explorers = System.Diagnostics.Process.GetProcessesByName("explorer");
                    Console.WriteLine($"Sitzung {session}: {SessionProcess.UserName(session)}, Desktop: {explorers.Any(p => p.SessionId == session)}");
                }
                return 0;
            }
#endif

            if (args.Contains("--register-service"))
            {
                TerminalServer.Register(configSource);
                RegisterEventSourceQuietly();
                return 0;
            }

            if (args.Contains("--register-eventlog"))
            {
                Console.WriteLine(EventLogWriter.Register());
                return 0;
            }

            if (args.Contains("--unregister-eventlog"))
            {
                Console.WriteLine(EventLogWriter.Unregister());
                return 0;
            }

            if (args.Contains("--unregister-service"))
            {
                TerminalServer.Unregister();
                return 0;
            }

            if (args.Contains("--register-task"))
            {
                if (TerminalServer.Refusal(configSource, ts => ts.UserAutostart, L.T("Autostart je Benutzer ist", "per-user autostart is"), "userAutostart") is { } refused)
                {
                    Console.Error.WriteLine(refused);
                    return 1;
                }
                var minutes = GetIntOption(args, "--interval-minutes", 30);
                AppTaskScheduler.Register(minutes, configSource, args.Contains("--watch"));
                return 0;
            }

            if (args.Contains("--unregister-task"))
            {
                AppTaskScheduler.Unregister();
                return 0;
            }

            if (args.Contains("--register-lockscreen-task"))
            {
                if (TerminalServer.Refusal(configSource, ts => ts.LockScreen, L.T("der Sperrbildschirm ist", "the lock screen is"), "lockScreen") is { } refused)
                {
                    Console.Error.WriteLine(refused);
                    return 1;
                }
                AppTaskScheduler.RegisterLockScreen(GetIntOption(args, "--interval-minutes", 60), configSource);
                RegisterEventSourceQuietly();
                return 0;
            }

            if (args.Contains("--unregister-lockscreen-task"))
            {
                AppTaskScheduler.UnregisterLockScreen();
                LockScreen.Remove();
                return 0;
            }

            if (args.Contains("--lockscreen"))
            {
                // Ein schon eingerichteter Task laeuft im Terminalserver-Modus leer (Exit 0 - kein Fehler im Task).
                if (!args.Contains("--preview")
                    && TerminalServer.Refusal(configSource, ts => ts.LockScreen, L.T("der Sperrbildschirm ist", "the lock screen is"), "lockScreen") is { } refused)
                {
                    Console.WriteLine(refused);
                    return 0;
                }
                return LockScreen.Run(configSource, GetStringOption(args, "--preview"));
            }

            if (args.Contains("--register-shortcut"))
            {
                if (TerminalServer.Refusal(configSource, ts => ts.Shortcuts, L.T("Startmenü-Verknüpfungen je Benutzer sind", "per-user Start menu shortcuts are"), "shortcuts") is { } refused)
                {
                    Console.Error.WriteLine(refused);
                    return 1;
                }
                foreach (var path in InfoText.RegisterShortcut(configSource))
                {
                    Console.WriteLine(L.T($"Verknüpfung angelegt: {path}", $"Shortcut created: {path}"));
                }
                return 0;
            }

            if (args.Contains("--unregister-shortcut"))
            {
                var removed = InfoText.UnregisterShortcut();
                Console.WriteLine(removed.Count == 0
                    ? L.T($"Keine Verknüpfungen vorhanden in: {Path.GetDirectoryName(InfoText.ShortcutPath)}",
                        $"No shortcuts present in: {Path.GetDirectoryName(InfoText.ShortcutPath)}")
                    : string.Join(Environment.NewLine, removed.Select(path => L.T($"Verknüpfung entfernt: {path}", $"Shortcut removed: {path}"))));
                return 0;
            }

            if (args.Contains("--task-status"))
            {
                var status = AppTaskScheduler.QueryStatus();
                Console.WriteLine(status.Summary);
                foreach (var line in status.Details())
                {
                    Console.WriteLine($"  {line}");
                }
                var policy = Policy.Read();
                Console.WriteLine(policy.Any
                    ? L.T($"Gruppenrichtlinie ({Policy.KeyPath}):", $"Group policy ({Policy.KeyPath}):")
                    : L.T($"Gruppenrichtlinie: keine Werte gesetzt ({Policy.KeyPath})", $"Group policy: no values set ({Policy.KeyPath})"));
                foreach (var line in policy.Describe())
                {
                    Console.WriteLine($"  {line}");
                }
                foreach (var line in TerminalServer.Describe())
                {
                    Console.WriteLine(line);
                }
                return status.Active || TerminalServer.IsServiceInstalled() ? 0 : 1;
            }

            if (args.Contains("--update"))
            {
                var repo = GetStringOption(args, "--repo");
                var checkOnly = args.Contains("--check-only");
                // Quelle: ausdruecklich --repo (GitHub) oder --from (Ordner), sonst der Ordner aus
                // "update.path" der Konfiguration, sonst das frueher gemerkte GitHub-Repository.
                // Reihenfolge ohne Angabe: Ordner aus "update.path", dann "update.repo", dann das frueher
                // mit --repo gemerkte Repository. Was aus einem Ordner geholt wird, steht in "update".
                var folder = GetStringOption(args, "--from");
                var (updateConfig, _) = AppConfig.LoadWithoutInclude(configSource, forRun: true);
                if (repo == null)
                {
                    folder ??= updateConfig.ResolveUpdatePath();
                }
                if (repo == null && folder != null)
                {
                    FolderUpdater.Run(folder, updateConfig.Update, checkOnly, quiet: false);
                    return 0;
                }
                var configuredRepo = string.IsNullOrWhiteSpace(updateConfig.Update.Repo) ? null : updateConfig.Update.Repo.Trim();
                GitHubUpdater.RunAsync(repo, checkOnly, configuredRepo).GetAwaiter().GetResult();
                return 0;
            }

            if (args.Contains("--update-source"))
            {
                var url = GetStringOption(args, "--update-source")
                    ?? throw new ArgumentException(L.T("--update-source braucht eine Git-URL, z.B. --update-source https://github.com/org/repo.git",
                        "--update-source needs a Git URL, e.g. --update-source https://github.com/org/repo.git"));
                var branch = GetStringOption(args, "--branch") ?? "main";
                GitSourceUpdater.Run(url, branch);
                return 0;
            }

            if (args.Contains("--hide") || args.Contains("--show") || args.Contains("--toggle"))
            {
                // Im Terminalserver-Modus rendert der Benutzer hier selbst - wie ein Lauf des Diensts.
                if (TerminalServer.IsServiceInstalled())
                {
                    StartSessionRender();
                }
                return HideOrShow(args, configSource);
            }

            var previewPath = GetStringOption(args, "--preview");
            var preview = args.Contains("--preview");
            if (preview && previewPath == null)
            {
                throw new ArgumentException(L.T("--preview braucht eine Zieldatei, z.B. --preview vorschau.png",
                    "--preview needs a target file, e.g. --preview preview.png"));
            }

            if (args.Contains(TerminalServer.SessionRenderArgument))
            {
                StartSessionRender();
            }
            else if (!preview
                && TerminalServer.Refusal(configSource, ts => ts.UserAutostart,
                    L.T("das Rendern aus Tasks bzw. --watch je Benutzer ist", "per-user rendering from tasks or --watch is"), "userAutostart") is { } refused)
            {
                // Alte Benutzer-Tasks laufen leer - Exit 0, damit die Aufgabenplanung keinen Fehler meldet.
                Console.WriteLine(refused);
                return 0;
            }

            if (args.Contains("--watch"))
            {
                Watch(configSource, previewPath, preview);
                return 0;
            }

            RunOnce(configSource, previewPath, preview);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(L.T($"Fehler: {ex.Message}", $"Error: {ex.Message}"));
            return 1;
        }
    }

    /// <summary>
    /// Rendert einmal und bleibt dann aktiv: aendert sich Aufloesung oder Skalierung des primaeren
    /// Monitors, wird neu gerendert. Windows meldet das per WM_DISPLAYCHANGE (hier ueber SystemEvents);
    /// zusaetzlich wird alle 15 Sekunden nachgesehen, weil eine reine Skalierungsaenderung dieses
    /// Ereignis nicht zuverlaessig ausloest. Gerendert wird nur, wenn sich der Zustand wirklich
    /// geaendert hat. Endet mit der Abmeldung des Benutzers.
    /// </summary>
    private static void Watch(string? configSource, string? previewPath, bool preview)
    {
        // "Local\": eine Instanz je Benutzersitzung - der Logon-Task darf keine zweite starten.
        using var instance = new Mutex(true, @"Local\BGInfo-Reloaded.Watch", out var isFirst);
        if (!isFirst)
        {
            Console.WriteLine(L.T("In dieser Sitzung laeuft bereits eine --watch-Instanz - nichts zu tun.",
                "A --watch instance is already running in this session - nothing to do."));
            return;
        }

        using var displayChanged = new AutoResetEvent(false);
        SystemEvents.DisplaySettingsChanged += (_, _) => displayChanged.Set();

        var rendered = WallpaperInterop.GetDisplayState();
        Console.WriteLine(L.T($"Ueberwache Aufloesung und Skalierung (aktuell {rendered}).",
            $"Watching resolution and scaling (currently {rendered})."));
        RenderForWatch(configSource, previewPath, preview);
        // Aus- und Einblenden (--hide/--show, Ablauf einer Dauer, Praesentation) ebenfalls beobachten.
        var hidden = preview ? null : PanelVisibility.HiddenReason(_hideInPresentation);

        while (true)
        {
            if (displayChanged.WaitOne(TimeSpan.FromSeconds(15)))
            {
                // Ein Wechsel loest oft mehrere Ereignisse aus (Monitor an/ab, Docking) - kurz setzen lassen.
                Thread.Sleep(1500);
                displayChanged.Reset();
            }

            var current = WallpaperInterop.GetDisplayState();
            var currentHidden = preview ? null : PanelVisibility.HiddenReason(_hideInPresentation);
            if (current != rendered)
            {
                Console.WriteLine(L.T($"Anzeige geaendert: {rendered} -> {current}. Rendere neu.",
                    $"Display changed: {rendered} -> {current}. Rendering again."));
            }
            else if ((currentHidden == null) != (hidden == null))
            {
                Console.WriteLine(currentHidden == null
                    ? L.T("Panel wird wieder eingeblendet. Rendere neu.", "Panel is shown again. Rendering again.")
                    : L.T($"Panel {currentHidden}. Rendere neu.", $"Panel {currentHidden}. Rendering again."));
            }
            else
            {
                continue;
            }
            rendered = current;
            RenderForWatch(configSource, previewPath, preview);
            hidden = preview ? null : PanelVisibility.HiddenReason(_hideInPresentation);
        }
    }

    /// <summary>
    /// Lauf im Auftrag des Terminalserver-Diensts (bzw. --hide/--show im Modus): Werte des Rechners aus der Ablage
    /// des Diensts; Selbst-Update und Inventar nur, wenn terminalServer.sessionUpdate/sessionInventory es erlauben.
    /// </summary>
    private static bool _sessionRender;

    private static void StartSessionRender()
    {
        _sessionRender = true;
        MachineValues.Current = MachineValues.TryLoad();
        Console.WriteLine(MachineValues.Current != null
            ? L.T($"Terminalserver-Modus: Werte des Rechners vom Dienst ({MachineValues.Current.Created:HH:mm:ss}).",
                $"Terminal server mode: computer values from the service ({MachineValues.Current.Created:HH:mm:ss}).")
            : L.T("Terminalserver-Modus: keine aktuellen Werte des Dienstes - alles wird selbst ermittelt.",
                "Terminal server mode: no current values from the service - everything is determined locally."));
    }

    /// <summary>panel.hideInPresentation des letzten Laufs - fuer die Beobachtung in --watch.</summary>
    private static bool _hideInPresentation;

    /// <summary>
    /// --hide [Dauer], --show, --toggle: Zustand setzen und sofort neu rendern. Eine laufende
    /// --watch-Instanz bemerkt die Aenderung ebenfalls. --toggle (die Verknuepfung im Startmenue) meldet
    /// danach kurz, was jetzt gilt.
    /// </summary>
    private static int HideOrShow(string[] args, string? configSource)
    {
        var toggle = args.Contains("--toggle");
        bool hide;
        if (toggle)
        {
            hide = !PanelVisibility.ManualHidden(out _);
        }
        else
        {
            hide = args.Contains("--hide");
        }

        try
        {
            if (hide)
            {
                var durationText = GetStringOption(args, "--hide") ?? GetStringOption(args, "--toggle");
                var duration = durationText == null ? (TimeSpan?)null : EventLogTags.ParsePeriod(durationText);
                PanelVisibility.Hide(duration);
                Console.WriteLine(duration == null
                    ? L.T("Panel ausgeblendet - bis --show oder zur nächsten Anmeldung.", "Panel hidden - until --show or the next logon.")
                    : L.T($"Panel ausgeblendet bis {ValueFormat.FormatDateTime(DateTime.Now.Add(duration.Value))}.",
                        $"Panel hidden until {ValueFormat.FormatDateTime(DateTime.Now.Add(duration.Value))}."));
            }
            else
            {
                Console.WriteLine(PanelVisibility.Show()
                    ? L.T("Panel wird wieder eingeblendet.", "Panel is shown again.")
                    : L.T("Panel war nicht ausgeblendet.", "Panel was not hidden."));
            }
            RunOnce(configSource, null, false);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(L.T($"Fehler: {ex.Message}", $"Error: {ex.Message}"));
            if (toggle)
            {
                InfoText.ShowNotice(L.T($"Aus- bzw. Einblenden fehlgeschlagen:\r\n{ex.Message}", $"Hiding or showing failed:\r\n{ex.Message}"), error: true);
            }
            return 1;
        }

        if (toggle)
        {
            InfoText.ShowNotice(hide
                ? L.T("Die Systeminfos sind jetzt ausgeblendet –\r\nbis zum nächsten Klick auf die Verknüpfung oder zur nächsten Anmeldung.",
                    "The system info is now hidden –\r\nuntil the next click on the shortcut or the next logon.")
                : L.T("Die Systeminfos sind wieder eingeblendet.", "The system info is shown again."), error: false);
        }
        return 0;
    }

    /// <summary>Ein fehlgeschlagener Lauf (z.B. Share gerade nicht erreichbar) darf die Ueberwachung nicht beenden.</summary>
    private static void RenderForWatch(string? configSource, string? previewPath, bool preview)
    {
        try
        {
            RunOnce(configSource, previewPath, preview);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(L.T($"Fehler: {ex.Message}", $"Error: {ex.Message}"));
        }
        // --watch laeuft tagelang - je Lauf ein Eintrag im Ereignisprotokoll, nicht erst beim Beenden.
        RunLog.WriteEvent(failed: false);
    }

    /// <summary>
    /// Die Befehle fuer Administratoren tragen nebenbei die Ereignisquelle ein (dann zeigt die Ereignisanzeige die
    /// Eintraege sauber). Ohne Rechte oder bei einem Fehler nur ein Hinweis - der eigentliche Befehl ist gelungen.
    /// </summary>
    private static void RegisterEventSourceQuietly()
    {
        if (EventLogWriter.IsRegistered())
        {
            return;
        }
        try
        {
            Console.WriteLine(EventLogWriter.Register());
        }
        catch (Exception ex)
        {
            Console.WriteLine(L.T($"Hinweis: Ereignisquelle nicht eingetragen ({ex.Message}).", $"Note: event source not registered ({ex.Message})."));
        }
    }

    private static void RunOnce(string? configSource, string? previewPath, bool preview)
    {
        // --watch-Instanz und Refresh-Task koennen gleichzeitig laufen - nacheinander statt gegeneinander,
        // sonst schreiben beide dieselbe Bilddatei.
        using var renderLock = new Mutex(false, @"Local\BGInfo-Reloaded.Render");
        var locked = false;
        try
        {
            try
            {
                locked = renderLock.WaitOne(TimeSpan.FromSeconds(30));
            }
            catch (AbandonedMutexException)
            {
                locked = true;
            }
            if (!locked && !preview)
            {
                // Ein anderer Lauf haengt seit 30 Sekunden - parallel zu rendern ergaebe zwei Schreiber auf
                // dieselbe Bilddatei. Diesen Lauf auslassen; der naechste Start versucht es wieder.
                // (Eine Vorschau schreibt in eine eigene Datei und darf trotzdem laufen.)
                Console.Error.WriteLine(L.T("Warnung: ein anderer Lauf ist seit 30 Sekunden nicht fertig - dieser Lauf wird übersprungen.",
                    "Warning: another run has not finished for 30 seconds - skipping this run."));
                return;
            }
            RunOnceLocked(configSource, previewPath, preview);
        }
        finally
        {
            if (locked)
            {
                renderLock.ReleaseMutex();
            }
        }
    }

    /// <summary>
    /// Automatisches Update (update.auto): aus "update.path", wenn eingetragen, sonst aus "update.repo"
    /// (GitHub, <see cref="GitHubUpdater.RunAutomatic"/>). Nie eine Ausnahme - Fehler nur als Warnung.
    /// </summary>
    internal static void RunAutomaticUpdate(AppConfig config)
    {
        if (config.ResolveUpdatePath() is { } updateFolder)
        {
            try
            {
                FolderUpdater.Run(updateFolder, config.Update, checkOnly: false, quiet: true);
            }
            catch (Exception ex)
            {
                Console.WriteLine(L.T($"Warnung: automatisches Update aus '{updateFolder}' fehlgeschlagen: {ex.Message}",
                    $"Warning: automatic update from '{updateFolder}' failed: {ex.Message}"));
            }
        }
        else if (GitHubUpdater.ConfiguredRepo(config.Update) is { } repo)
        {
            try
            {
                GitHubUpdater.RunAutomatic(config.Update, repo);
            }
            catch (Exception ex)
            {
                Console.WriteLine(L.T($"Warnung: automatisches Update aus GitHub '{repo}' fehlgeschlagen: {ex.Message}",
                    $"Warning: automatic update from GitHub '{repo}' failed: {ex.Message}"));
            }
        }
    }

    private static void RunOnceLocked(string? configSource, string? previewPath, bool preview)
    {
        ExecutableSwap.CleanupOldBinary();

        // Erster Lauf ohne jede Konfiguration: das gesetzte Wallpaper uebernehmen und eine
        // BGInfo-Reloaded.json neben der exe anlegen. Nicht bei --preview - das aendert nichts am Rechner.
        if (!preview && !_sessionRender && string.IsNullOrWhiteSpace(configSource))
        {
            AppConfig.TryCreateInitialFile();
        }

        var (config, loadedFrom) = AppConfig.Load(configSource);
        Console.WriteLine(L.T($"Konfiguration: {loadedFrom}", $"Configuration: {loadedFrom}"));
        RunLog.EventLevel = config.EventLog.Level;

        // Terminalserver-Modus: Update und Inventar macht der Dienst, nicht jede Sitzung (sofern nicht erlaubt).
        var sessionSettings = _sessionRender ? config.TerminalServer ?? new TerminalServerConfig() : null;
        var writeInventory = !preview && (sessionSettings == null || sessionSettings.SessionInventory);

        // Automatisches Selbst-Update aus dem konfigurierten Ordner, ohne Ordner aus "update.repo" (GitHub,
        // hoechstens alle 20 Stunden). Die neue Version wird erst beim naechsten Start aktiv; ein Fehler
        // dabei (Share weg, kein Internet, keine Schreibrechte) darf den Lauf nicht verhindern.
        if (!preview && (sessionSettings == null || sessionSettings.SessionUpdate) && config.Update.Auto)
        {
            RunAutomaticUpdate(config);
        }

        // White-/Blacklist: auf ausgeschlossenen Rechnern kein Panel - je nach Einstellung nur der
        // Hintergrund oder gar keine Aenderung.
        var hostNames = new[] { Environment.MachineName, new ValueResolver().Expand("{fqdn}") };
        var panelAllowed = config.Hosts.Allows(hostNames, out var excludedReason);
        if (!panelAllowed)
        {
            Console.WriteLine(L.T($"Info-Panel auf diesem Rechner abgeschaltet: {Environment.MachineName} {excludedReason}.",
                $"Info panel disabled on this computer: {Environment.MachineName} {excludedReason}."));
            if (config.Hosts.OnExcluded == ExcludedAction.Skip)
            {
                Console.WriteLine(L.T("hosts.onExcluded = Skip - das Wallpaper bleibt unveraendert.",
                    "hosts.onExcluded = Skip - the wallpaper stays unchanged."));
                // Das Inventar betrifft den Rechner, nicht die Anzeige - auch ohne Panel schreiben.
                if (writeInventory)
                {
                    InventoryReport.WriteConfigured(config, loadedFrom, panel: null);
                }
                return;
            }
        }

        // Ausgeblendet (--hide, Praesentation): wie ohne Panel zeichnen - das Inventar behaelt die Zeilen.
        // Eine Vorschau zeigt immer das Panel.
        _hideInPresentation = config.Panel.HideInPresentation;
        var showPanel = panelAllowed;
        if (panelAllowed && !preview && PanelVisibility.HiddenReason(config.Panel.HideInPresentation) is { } hiddenReason)
        {
            Console.WriteLine(L.T($"Info-Panel {hiddenReason}.", $"Info panel {hiddenReason}."));
            showPanel = false;
        }

        List<InfoLine> lines;
        if (panelAllowed)
        {
            Console.WriteLine(L.T("Sammle Systeminformationen...", "Collecting system information..."));
            lines = SystemInfoCollector.Collect(config);
        }
        else
        {
            lines = new List<InfoLine>();
        }

        if (writeInventory)
        {
            InventoryReport.WriteConfigured(config, loadedFrom, panelAllowed ? lines : null);
        }

        Console.WriteLine(L.T("Ermittle Original-Wallpaper...", "Determining original wallpaper..."));
        var baseImage = ResolveBaseImage(config);
        Console.WriteLine(baseImage != null
            ? L.T($"Standardbild: {baseImage}", $"Default image: {baseImage}")
            : L.T("Kein bestehendes Wallpaper gefunden - erzeuge einheitlichen Hintergrund.",
                "No existing wallpaper found - creating a solid background."));

        // Single: ein Bild fuer den primaeren Monitor, Windows zeigt es auf allen. PerMonitor: je Monitor ein Bild.
        var perMonitor = config.Monitors.Mode == MonitorMode.PerMonitor;
        var monitors = WallpaperInterop.GetMonitors();
        if (!perMonitor)
        {
            monitors = monitors.Where(m => m.IsPrimary).Take(1).ToList();
        }

        if (preview)
        {
            foreach (var line in lines)
            {
                Console.WriteLine(line.Separator ? "  " + new string('-', 30) : line.Kind == LineKind.Section ? $"  {line.Label}"
                    : line.Kind == LineKind.Qr ? $"    [QR] {line.Label,-15} {line.Value}"
                    : line.Kind == LineKind.Image ? L.T($"    [Bild] {line.Value}", $"    [Image] {line.Value}") : $"    {line.Label,-20} {line.Value}");
            }
        }

        var noLines = new List<InfoLine>();
        var rendered = new List<(MonitorTarget Monitor, string ImagePath)>();
        foreach (var monitor in monitors)
        {
            var (image, choice) = config.ResolveWallpaperFor(baseImage, monitor.Width, monitor.Height);
            var withPanel = showPanel && (!perMonitor || monitor.Matches(config.Monitors.Panel));

            string outputPath;
            if (preview)
            {
                // Der primaere Monitor bekommt den angegebenen Namen, weitere "<name>_m2.png" usw.
                var previewFile = Path.GetFullPath(previewPath!);
                outputPath = monitor.IsPrimary
                    ? previewFile
                    : Path.Combine(Path.GetDirectoryName(previewFile)!,
                        $"{Path.GetFileNameWithoutExtension(previewFile)}_m{monitor.Number}{Path.GetExtension(previewFile)}");
            }
            else
            {
                outputPath = perMonitor ? WallpaperState.NewMonitorOutputPath(monitor.Number) : WallpaperState.OutputImagePath;
            }

            // Immer ausdruecklich nennen, welches Bild es wurde - und wenn es das Standardbild ist, auch
            // nach welchem Dateinamen vergeblich gesucht wurde. Sonst ist von aussen nicht erkennbar,
            // ob die Variante fehlt, falsch heisst oder die Option aus ist.
            string imageNote;
            var size = $"{monitor.Width}x{monitor.Height}";
            if (image == null)
            {
                // Mit Standardbild, aber ohne Treffer: es gibt nur Bilder fuer andere Aufloesungen bzw. gar keins.
                imageNote = baseImage == null
                    ? L.T(", ohne Hintergrundbild", ", without background image")
                    : L.T($", ohne Hintergrundbild (weder {Path.GetFileNameWithoutExtension(WallpaperState.StripResolutionSuffix(baseImage))}_{size}{Path.GetExtension(baseImage)} noch {Path.GetFileName(baseImage)} vorhanden)",
                        $", without background image (neither {Path.GetFileNameWithoutExtension(WallpaperState.StripResolutionSuffix(baseImage))}_{size}{Path.GetExtension(baseImage)} nor {Path.GetFileName(baseImage)} exists)");
            }
            else
            {
                var wanted = baseImage == null ? "" : $"{Path.GetFileNameWithoutExtension(WallpaperState.StripResolutionSuffix(baseImage))}_{size}{Path.GetExtension(baseImage)}";
                imageNote = L.T($", Hintergrund {Path.GetFileName(image)} ", $", background {Path.GetFileName(image)} ") + choice switch
                {
                    WallpaperChoice.Override => L.T($"(eigene Zuordnung fuer {size} aus wallpaper.byResolution)",
                        $"(own mapping for {size} from wallpaper.byResolution)"),
                    WallpaperChoice.ExactVariant => L.T("(eigenes Bild fuer diese Aufloesung)", "(own image for this resolution)"),
                    WallpaperChoice.DefaultVariant => L.T($"(Standardbild: kein {Path.GetFileName(baseImage)}, deshalb die Fassung mit 1920x1080 im Namen; kein eigenes Bild fuer {size})",
                        $"(default image: no {Path.GetFileName(baseImage)}, so the version with 1920x1080 in its name; no own image for {size})"),
                    WallpaperChoice.BestFit => L.T($"(kein Bild fuer {size} und kein {Path.GetFileName(baseImage)} - am besten passendes Bild gewaehlt)",
                        $"(no image for {size} and no {Path.GetFileName(baseImage)} - best matching image chosen)"),
                    _ when config.Wallpaper.ResolutionVariants => L.T($"(kein {wanted} im selben Ordner gefunden)", $"(no {wanted} found in the same folder)"),
                    _ => L.T("(wallpaper.resolutionVariants ist aus)", "(wallpaper.resolutionVariants is off)")
                };
            }
            Console.WriteLine(L.T($"Rendere {monitor}{(withPanel ? "" : ", ohne Info-Panel")}{imageNote}",
                $"Rendering {monitor}{(withPanel ? "" : ", without info panel")}{imageNote}"));
            if (image != null && WallpaperRenderer.TryGetImageSize(image) is { } imageSize
                && WallpaperRenderer.CutsOffImage(config.Wallpaper.Fit, imageSize, monitor))
            {
                Console.WriteLine(config.Wallpaper.Fit == WallpaperFit.None
                    ? L.T($"Hinweis: {Path.GetFileName(image)} ist {imageSize.Width}x{imageSize.Height}, der Monitor {monitor.Width}x{monitor.Height}. Bei wallpaper.fit = None skaliert Windows das Bild samt Panel selbst und schneidet je nach eigener Einstellung einen Teil ab - mit Fit oder Stretch bleibt alles sichtbar.",
                        $"Note: {Path.GetFileName(image)} is {imageSize.Width}x{imageSize.Height}, the monitor {monitor.Width}x{monitor.Height}. With wallpaper.fit = None, Windows scales the image including the panel itself and, depending on its own setting, cuts off part of it - with Fit or Stretch everything stays visible.")
                    : L.T($"Hinweis: {Path.GetFileName(image)} ist {imageSize.Width}x{imageSize.Height}, der Monitor {monitor.Width}x{monitor.Height}. Bei wallpaper.fit = {config.Wallpaper.Fit} ist nicht das ganze Bild zu sehen - mit Fit oder Stretch bleibt alles sichtbar.",
                        $"Note: {Path.GetFileName(image)} is {imageSize.Width}x{imageSize.Height}, the monitor {monitor.Width}x{monitor.Height}. With wallpaper.fit = {config.Wallpaper.Fit} not the whole image is visible - with Fit or Stretch everything stays visible."));
            }
            // Overlays gehoeren zur Info-Anzeige: auf einem Rechner ohne Panel (Rechnergruppe) fehlen auch sie.
            WallpaperRenderer.Render(withPanel ? lines : noLines, outputPath, image, config, monitor, drawOverlays: showPanel);
            rendered.Add((monitor, outputPath));
        }

        if (preview)
        {
            Console.WriteLine(L.T($"Vorschau gespeichert (Wallpaper NICHT geaendert): {string.Join(", ", rendered.Select(r => r.ImagePath))}",
                $"Preview saved (wallpaper NOT changed): {string.Join(", ", rendered.Select(r => r.ImagePath))}"));
            return;
        }

        Console.WriteLine(L.T("Setze Wallpaper...", "Setting wallpaper..."));
        var primaryImage = rendered.First(r => r.Monitor.IsPrimary).ImagePath;
        if (perMonitor)
        {
            try
            {
                var assigned = WallpaperInterop.SetWallpaperPerMonitor(rendered);
                if (assigned == 0)
                {
                    throw new InvalidOperationException(L.T("kein Monitor zugeordnet", "no monitor assigned"));
                }
            }
            catch (Exception ex)
            {
                // Shell-Schnittstelle nicht verfuegbar (z.B. Server Core) - dann wie im Single-Modus.
                Console.WriteLine(L.T($"Warnung: Wallpaper je Monitor nicht moeglich ({ex.Message}) - setze ein Bild fuer alle Monitore.",
                    $"Warning: wallpaper per monitor not possible ({ex.Message}) - setting one image for all monitors."));
                WallpaperInterop.SetWallpaper(primaryImage);
            }
        }
        else
        {
            WallpaperInterop.SetWallpaper(primaryImage);
        }

        WallpaperState.CleanupOldOutputs(rendered.Select(r => r.ImagePath));
        Console.WriteLine(L.T($"Fertig: {string.Join(", ", rendered.Select(r => r.ImagePath))}",
            $"Done: {string.Join(", ", rendered.Select(r => r.ImagePath))}"));
    }

    /// <summary>
    /// Ein in der Konfiguration fest vorgegebenes Bild hat Vorrang; sonst das gemerkte Original des
    /// Benutzers (WallpaperState), damit nie auf ein bereits beschriftetes Bild gerendert wird.
    /// </summary>
    private static string? ResolveBaseImage(AppConfig config)
    {
        var configured = config.ResolveWallpaperPath();
        if (configured != null)
        {
            // Das Bild selbst darf fehlen, wenn es Dateien mit angehaengter Aufloesung gibt.
            if (File.Exists(configured) || (config.Wallpaper.ResolutionVariants && WallpaperState.HasAnyResolutionVariant(configured)))
            {
                return configured;
            }
            Console.WriteLine(L.T($"Warnung: wallpaper.path '{configured}' nicht gefunden - verwende das Wallpaper des Benutzers.",
                $"Warning: wallpaper.path '{configured}' not found - using the user's wallpaper."));
        }
        return WallpaperState.ResolveOriginalWallpaper();
    }

    /// <summary>
    /// Ohne --config: die eingebauten Standardwerte als Vorlage. Mit --config: genau diese
    /// Konfiguration neu geschrieben - mit allen aktuellen Optionen und den Standardkommentaren. So
    /// laesst sich eine aeltere Datei auf den Stand der Programmversion bringen; dafuer (und nur dafuer)
    /// darf das Ziel die Quelldatei selbst sein, die vorherige Fassung bleibt als .bak liegen.
    /// </summary>
    private static void ExportConfig(string? path, string? configSource, bool withPlaceholders)
    {
        var target = Path.GetFullPath(path ?? AppConfig.FileName);
        var refresh = configSource != null && !AppConfig.IsUrl(configSource)
            && string.Equals(Path.GetFullPath(configSource), target, StringComparison.OrdinalIgnoreCase);
        if (File.Exists(target) && !refresh)
        {
            throw new InvalidOperationException(L.T($"'{target}' existiert bereits - bitte anderen Pfad angeben oder die Datei vorher entfernen.",
                $"'{target}' already exists - specify another path or remove the file first."));
        }

        if (configSource != null)
        {
            var (config, source) = AppConfig.LoadWithoutInclude(configSource);
            var json = config.ToJson(withPlaceholders);
            if (refresh)
            {
                File.Copy(target, target + ".bak", overwrite: true);
                Console.WriteLine(L.T($"Vorherige Fassung gesichert: {target}.bak", $"Previous version backed up: {target}.bak"));
            }
            File.WriteAllText(target, json);
            Console.WriteLine(L.T($"Konfiguration aus '{source}' im aktuellen Format geschrieben: {target}",
                $"Configuration from '{source}' written in the current format: {target}"));
            Console.WriteLine(L.T("Eigene Kommentare der Quelldatei werden dabei nicht uebernommen.",
                "Custom comments of the source file are not carried over."));
            return;
        }

        File.WriteAllText(target, new AppConfig().ToJson(withPlaceholders));
        Console.WriteLine(L.T($"Standard-Konfiguration geschrieben: {target}", $"Default configuration written: {target}"));
        Console.WriteLine(L.T("Alle Platzhalter mit ihren aktuellen Werten zeigt: BGInfo-Reloaded.exe --list-tags",
            "All placeholders with their current values: BGInfo-Reloaded.exe --list-tags"));
    }

    private static int GetIntOption(string[] args, string name, int fallback)
    {
        var index = Array.IndexOf(args, name);
        if (index >= 0 && index + 1 < args.Length && int.TryParse(args[index + 1], out var value))
        {
            return value;
        }
        return fallback;
    }

    /// <summary>
    /// --export-inventory [pfad]: den Inventar-Bericht auf Anforderung erzeugen - mit derselben Konfiguration
    /// (Profile, Felder, include) und denselben Panel-Zeilen wie ein normaler Lauf, aber ohne das
    /// Wallpaper anzufassen und unabhaengig von "report" in der Konfiguration.
    /// </summary>
    /// <summary>
    /// --print-info: die Zeilen des Panels als Text auf die Konsole; --copy-info: in die Zwischenablage,
    /// danach ein kurzer Hinweis (die exe hat kein Fenster, gestartet wird sie meist ueber die
    /// Verknuepfung). Dieselbe Auswahl wie im Panel (Profil, Gruppe, Filter) - auch auf Rechnern, fuer die
    /// eine Rechnergruppe das Panel abschaltet: der Benutzer hat ausdruecklich danach gefragt.
    /// </summary>
    private static int PrintOrCopyInfo(string? configSource, bool copy)
    {
        // Meldungen beim Laden (Cache, Warnungen) duerfen nicht in den Text geraten.
        var messages = new StringWriter();
        var output = Console.Out;
        string text;
        try
        {
            Console.SetOut(messages);
            var (config, _) = AppConfig.Load(configSource);
            var lines = SystemInfoCollector.Collect(config);
            var resolver = new ValueResolver(config);
            text = InfoText.Format(lines, resolver.Expand("{hostname}"), resolver.Expand("{now}"));
        }
        catch (Exception ex)
        {
            Console.SetOut(output);
            Console.Error.Write(messages.ToString());
            Console.Error.WriteLine(L.T($"Fehler: {ex.Message}", $"Error: {ex.Message}"));
            if (copy)
            {
                InfoText.ShowNotice(L.T($"Die Systeminfos konnten nicht ermittelt werden:\r\n{ex.Message}",
                    $"The system info could not be determined:\r\n{ex.Message}"), error: true);
            }
            return 1;
        }
        finally
        {
            Console.SetOut(output);
        }
        Console.Error.Write(messages.ToString());

        if (!copy)
        {
            Console.Write(text);
            return 0;
        }
        try
        {
            InfoText.CopyToClipboard(text);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(L.T($"Fehler: {ex.Message}", $"Error: {ex.Message}"));
            InfoText.ShowNotice(L.T($"Kopieren in die Zwischenablage fehlgeschlagen:\r\n{ex.Message}",
                $"Copying to the clipboard failed:\r\n{ex.Message}"), error: true);
            return 1;
        }
        Console.WriteLine(L.T("Systeminfos in die Zwischenablage kopiert.", "System info copied to the clipboard."));
        InfoText.ShowNotice(L.T("Die Systeminfos dieses Rechners sind in der Zwischenablage –\r\nmit Strg+V z. B. ins Ticket oder in eine Mail einfügen.",
            "The system info of this computer is on the clipboard –\r\npaste it with Ctrl+V, e.g. into a ticket or an email."), error: false);
        return 0;
    }

    private static void ExportInventory(string? path, string? configSource)
    {
        var (config, loadedFrom) = AppConfig.Load(configSource);
        var hostNames = new[] { Environment.MachineName, new ValueResolver().Expand("{fqdn}") };
        var panel = config.Hosts.Allows(hostNames, out _) ? SystemInfoCollector.Collect(config) : null;
        var report = InventoryReport.Build(config, loadedFrom, config.Report.Panel ? panel : null);
        // Nicht auf die Konsole: dort stehen auch Kopfzeile und Meldungen - das ergaebe kein gueltiges JSON.
        var target = Path.GetFullPath(path ?? "inventory.json");
        var csv = target.EndsWith(".csv", StringComparison.OrdinalIgnoreCase);
        File.WriteAllText(target, csv ? InventoryReport.ToCsv(report) : InventoryReport.ToJson(report), new System.Text.UTF8Encoding(false));
        Console.WriteLine(L.T($"Inventar-Bericht geschrieben: {target}", $"Inventory report written: {target}"));
    }

    private static string? GetStringOption(string[] args, string name)
    {
        var index = Array.IndexOf(args, name);
        return (index >= 0 && index + 1 < args.Length && !args[index + 1].StartsWith("--")) ? args[index + 1] : null;
    }

    private static void PrintHelp()
    {
        Console.WriteLine(L.T("""
            Verwendung:
              BGInfo-Reloaded.exe                          Wallpaper einmalig aktualisieren
              BGInfo-Reloaded.exe --version                 Installierte Version anzeigen
              BGInfo-Reloaded.exe --register-task            Autostart einrichten (Anmeldung + alle 30 Min. Refresh)
              BGInfo-Reloaded.exe --register-task --interval-minutes 15
                                                           Autostart mit eigenem Refresh-Intervall (0 = nur bei Anmeldung)
              BGInfo-Reloaded.exe --register-task --watch    Autostart, der zusaetzlich auf Aufloesungswechsel reagiert
              BGInfo-Reloaded.exe --unregister-task          Autostart-Tasks wieder entfernen
              BGInfo-Reloaded.exe --task-status              Zeigen, ob und wie der Autostart eingerichtet ist (Exit 0 = aktiv)
                                                          und welche Werte die Gruppenrichtlinie vorgibt

              BGInfo-Reloaded.exe --watch                   Rendern und aktiv bleiben: bei Aenderung von Aufloesung
                                                           oder Skalierung automatisch neu rendern
              BGInfo-Reloaded.exe --list-tags               Alle Platzhalter mit Beschreibung und aktuellem Wert
              BGInfo-Reloaded.exe --list-tags wmi:<Klasse>  Alle Eigenschaften einer WMI-Klasse als Platzhalter
              BGInfo-Reloaded.exe --list-tags reg:<Schluessel>
                                                           Alle Werte eines Registry-Schluessels als Platzhalter

              BGInfo-Reloaded.exe --config <pfad|url>       Konfiguration von Datei, UNC-Share oder http(s)-URL laden
                                                          (auch mit --register-task kombinierbar). Ohne --config:
                                                          Gruppenrichtlinie ConfigPath, dann Umgebungsvariable
                                                          BGINFORELOADED_CONFIG, dann BGInfo-Reloaded.json
                                                          im Startverzeichnis (aktueller Ordner beim Aufruf), dann
                                                          neben der exe, dann %ProgramData%\BGInfo-Reloaded\BGInfo-Reloaded.json,
                                                          sonst eingebaute Standardwerte.
              BGInfo-Reloaded.exe --export-config [pfad]    Standard-Konfiguration als Vorlage schreiben (BGInfo-Reloaded.json)
              BGInfo-Reloaded.exe --export-config <pfad> --config <pfad>
                                                          Vorhandene Konfiguration im aktuellen Format neu schreiben
                                                          (alle Optionen, Standardkommentare); gleiche Datei als Quelle
                                                          und Ziel ist erlaubt, die alte Fassung bleibt als .bak
              BGInfo-Reloaded.exe --export-config ... --with-placeholders
                                                          Zusaetzlich alle Platzhalter als Kommentar in die Datei
                                                          schreiben (so entsteht die Beispielkonfiguration eines Release)
              BGInfo-Reloaded.exe --export-inventory [pfad] Inventar-Bericht schreiben (Standard: inventory.json);
                                                          .csv am Ende des Pfads = CSV. Laufend: "report" in der Konfiguration
              BGInfo-Reloaded.exe --preview <bild.png>      Nur in Datei rendern, Wallpaper nicht aendern
              BGInfo-Reloaded.exe --print-info              Die Zeilen des Panels als Text ausgeben (umleitbar: > info.txt)
              BGInfo-Reloaded.exe --copy-info               Dasselbe in die Zwischenablage, mit kurzer Meldung
              BGInfo-Reloaded.exe --register-shortcut       Verknuepfungen "Systeminfos kopieren" (--copy-info) und
                                                          "Systeminfos aus-einblenden" (--toggle) im Startmenue des
                                                          Benutzers anlegen (mit --config kombinierbar)
              BGInfo-Reloaded.exe --unregister-shortcut     Diese Verknuepfungen wieder entfernen
              BGInfo-Reloaded.exe --hide [60m]              Panel ausblenden - bis --show, zur naechsten Anmeldung
                                                          oder fuer die angegebene Dauer (30m, 2h, 1d)
              BGInfo-Reloaded.exe --show                    Panel wieder einblenden
              BGInfo-Reloaded.exe --toggle                  Umschalten, danach eine kurze Meldung
              BGInfo-Reloaded.exe --lockscreen              Panel auf den Sperrbildschirm (Administrator/SYSTEM; Profil
                                                          und Aufloesung aus "lockScreen"); mit --preview <bild.png>
                                                          nur in Datei rendern
              BGInfo-Reloaded.exe --register-lockscreen-task [--interval-minutes 60]
                                                          Task als SYSTEM: Sperrbildschirm beim Systemstart und alle
                                                          60 Minuten (Administrator, mit --config kombinierbar)
              BGInfo-Reloaded.exe --unregister-lockscreen-task
                                                          Diesen Task entfernen und den Sperrbildschirm zuruecknehmen

              BGInfo-Reloaded.exe --register-service [--config <pfad|url>]
                                                          Terminalserver-Modus: Dienst (SYSTEM) einrichten, der alle
                                                          Sitzungen bedient - bei Anmelden, Wiederverbinden und alle
                                                          terminalServer.refreshMinutes; kein Task je Benutzer (Administrator)
              BGInfo-Reloaded.exe --unregister-service      Den Dienst entfernen (Terminalserver-Modus aus)
              BGInfo-Reloaded.exe --register-eventlog       Ereignisquelle BGInfo-Reloaded im Protokoll Anwendung eintragen
                                                          (Administrator; eventLog.level bestimmt, was geschrieben wird)
              BGInfo-Reloaded.exe --unregister-eventlog     Ereignisquelle wieder austragen

              BGInfo-Reloaded.exe --update --repo org/repo   Prueft GitHub-Releases von org/repo und installiert
                                                           ein neueres Release (Asset "BGInfo-Reloaded.exe" noetig).
                                                           Repo wird gemerkt, danach reicht --update.
              BGInfo-Reloaded.exe --update                   Ohne --repo: aus dem Ordner, der in der Konfiguration unter
                                                           "update.path" steht (lokal oder UNC-Share), sonst aus
                                                           "update.repo" (GitHub, Vorgabe Kilowatt-W/kw-releases),
                                                           sonst aus dem gemerkten Repository.
                                                           Aus einem Ordner wird geholt, was in "update" eingeschaltet
                                                           ist: program, editor, config, backgrounds. Mit
                                                           "update.auto": true prueft jeder normale Lauf den Ordner selbst,
                                                           ohne Ordner "update.repo" hoechstens alle 20 Stunden.
              BGInfo-Reloaded.exe --update --from <ordner>   Einmalig aus diesem Ordner aktualisieren.
              BGInfo-Reloaded.exe --update --check-only      Nur pruefen, nicht installieren.
              BGInfo-Reloaded.exe --update-source <git-url> [--branch main]
                                                           Quellcode per git clone/pull holen und lokal neu
                                                           bauen (braucht git.exe + .NET SDK auf der Maschine).

              BGInfo-Reloaded.exe --language de|en          Sprache der Ausgabe: de oder en (sonst language der Konfiguration, sonst Windows)
              BGInfo-Reloaded.exe --help                    Diese Hilfe anzeigen

            Jeder Lauf wird in %LOCALAPPDATA%\BGInfo-Reloaded\bginfo.log protokolliert (die exe ist
            fensterlos - im Scheduled-Task-Betrieb ist das Log die einzige Fehleranzeige).
            """, """
            Usage:
              BGInfo-Reloaded.exe                          Update the wallpaper once
              BGInfo-Reloaded.exe --version                 Show the installed version
              BGInfo-Reloaded.exe --register-task            Set up autostart (logon + refresh every 30 min.)
              BGInfo-Reloaded.exe --register-task --interval-minutes 15
                                                           Autostart with its own refresh interval (0 = only at logon)
              BGInfo-Reloaded.exe --register-task --watch    Autostart that also reacts to resolution changes
              BGInfo-Reloaded.exe --unregister-task          Remove the autostart tasks again
              BGInfo-Reloaded.exe --task-status              Show whether and how autostart is set up (exit 0 = active)
                                                          and which values the group policy sets

              BGInfo-Reloaded.exe --watch                   Render and stay active: render again automatically when
                                                           resolution or scaling changes
              BGInfo-Reloaded.exe --list-tags               All placeholders with description and current value
              BGInfo-Reloaded.exe --list-tags wmi:<class>   All properties of a WMI class as placeholders
              BGInfo-Reloaded.exe --list-tags reg:<key>
                                                           All values of a registry key as placeholders

              BGInfo-Reloaded.exe --config <path|url>       Load the configuration from a file, UNC share or http(s) URL
                                                          (can also be combined with --register-task). Without --config:
                                                          group policy ConfigPath, then environment variable
                                                          BGINFORELOADED_CONFIG, then BGInfo-Reloaded.json
                                                          in the start directory (current folder when called), then
                                                          next to the exe, then %ProgramData%\BGInfo-Reloaded\BGInfo-Reloaded.json,
                                                          otherwise built-in defaults.
              BGInfo-Reloaded.exe --export-config [path]    Write the default configuration as a template (BGInfo-Reloaded.json)
              BGInfo-Reloaded.exe --export-config <path> --config <path>
                                                          Rewrite an existing configuration in the current format
                                                          (all options, default comments); the same file as source
                                                          and target is allowed, the old version is kept as .bak
              BGInfo-Reloaded.exe --export-config ... --with-placeholders
                                                          Additionally write all placeholders as comments into the file
                                                          (this is how the sample configuration of a release is made)
              BGInfo-Reloaded.exe --export-inventory [path] Write the inventory report (default: inventory.json);
                                                          .csv at the end of the path = CSV. Ongoing: "report" in the configuration
              BGInfo-Reloaded.exe --preview <image.png>     Render to a file only, do not change the wallpaper
              BGInfo-Reloaded.exe --print-info              Output the panel rows as text (redirectable: > info.txt)
              BGInfo-Reloaded.exe --copy-info               The same to the clipboard, with a short message
              BGInfo-Reloaded.exe --register-shortcut       Create the shortcuts "Systeminfos kopieren" (--copy-info) and
                                                          "Systeminfos aus-einblenden" (--toggle) in the user's
                                                          Start menu (can be combined with --config)
              BGInfo-Reloaded.exe --unregister-shortcut     Remove these shortcuts again
              BGInfo-Reloaded.exe --hide [60m]              Hide the panel - until --show, the next logon
                                                          or for the given duration (30m, 2h, 1d)
              BGInfo-Reloaded.exe --show                    Show the panel again
              BGInfo-Reloaded.exe --toggle                  Toggle, then show a short message
              BGInfo-Reloaded.exe --lockscreen              Panel on the lock screen (administrator/SYSTEM; profile
                                                          and resolution from "lockScreen"); with --preview <image.png>
                                                          render to a file only
              BGInfo-Reloaded.exe --register-lockscreen-task [--interval-minutes 60]
                                                          Task as SYSTEM: lock screen at system start and every
                                                          60 minutes (administrator, can be combined with --config)
              BGInfo-Reloaded.exe --unregister-lockscreen-task
                                                          Remove this task and revert the lock screen

              BGInfo-Reloaded.exe --register-service [--config <path|url>]
                                                          Terminal server mode: set up a service (SYSTEM) that serves all
                                                          sessions - at logon, reconnect and every
                                                          terminalServer.refreshMinutes; no task per user (administrator)
              BGInfo-Reloaded.exe --unregister-service      Remove the service (terminal server mode off)
              BGInfo-Reloaded.exe --register-eventlog       Register the event source BGInfo-Reloaded in the Application log
                                                          (administrator; eventLog.level decides what is written)
              BGInfo-Reloaded.exe --unregister-eventlog     Remove the event source again

              BGInfo-Reloaded.exe --update --repo org/repo   Checks GitHub releases of org/repo and installs
                                                           a newer release (asset "BGInfo-Reloaded.exe" required).
                                                           The repo is remembered, after that --update is enough.
              BGInfo-Reloaded.exe --update                   Without --repo: from the folder set in the configuration under
                                                           "update.path" (local or UNC share), otherwise from
                                                           "update.repo" (GitHub, default Kilowatt-W/kw-releases),
                                                           otherwise from the remembered repository.
                                                           From a folder it fetches what is switched on in "update":
                                                           program, editor, config, backgrounds. With
                                                           "update.auto": true every normal run checks the folder itself,
                                                           without a folder "update.repo" at most every 20 hours.
              BGInfo-Reloaded.exe --update --from <folder>   Update once from this folder.
              BGInfo-Reloaded.exe --update --check-only      Only check, do not install.
              BGInfo-Reloaded.exe --update-source <git-url> [--branch main]
                                                           Fetch the source code via git clone/pull and rebuild it
                                                           locally (needs git.exe + .NET SDK on the machine).

              BGInfo-Reloaded.exe --language de|en          Output language: de or en (otherwise language of the configuration, otherwise Windows)
              BGInfo-Reloaded.exe --help                    Show this help

            Every run is logged to %LOCALAPPDATA%\BGInfo-Reloaded\bginfo.log (the exe has no
            window - when run as a scheduled task, the log is the only error display).
            """));
    }
}
