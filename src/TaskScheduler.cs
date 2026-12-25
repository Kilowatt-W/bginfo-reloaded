using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text;
using System.Xml.Linq;

namespace BgInfoReloaded;

/// <summary>
/// Registriert/entfernt die Autostart-Automatisierung ueber schtasks.exe - bewusst kein
/// Register-ScheduledTask aus PowerShell, damit die exe wirklich vollstaendig eigenstaendig ist und
/// keine PowerShell-Abhaengigkeit mehr hat. Zwei Tasks: einer bei Anmeldung, optional einer fuer ein
/// periodisches Refresh - beide bewusst NICHT als SYSTEM, weil SYSTEM keinen sichtbaren Desktop hat.
///
/// Die Tasks werden als XML-Definition angelegt (schtasks /Create /XML), weil sich nur so die
/// Standardwerte abschalten lassen, die hier stoeren: "nur im Netzbetrieb starten" (Notebooks) und
/// "nach 3 Tagen beenden" (wuerde eine dauerhaft laufende --watch-Instanz abschiessen).
/// </summary>
[SupportedOSPlatform("windows")]
public static class AppTaskScheduler
{
    private const string LogonTaskName = "BGInfo-Reloaded - Logon";
    private const string RefreshTaskName = "BGInfo-Reloaded - Refresh";

    private static readonly XNamespace Ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";

    public static void Register(int refreshMinutes, string? configSource = null, bool watch = false)
    {
        var exePath = Environment.ProcessPath
            ?? throw new InvalidOperationException(L.T("Konnte den eigenen Programmpfad nicht ermitteln.", "Could not determine the program's own path."));
        var user = $"{Environment.UserDomainName}\\{Environment.UserName}";

        // Lokale/UNC-Pfade absolut machen - der Task startet spaeter mit einem anderen Arbeitsverzeichnis.
        var arguments = "";
        if (!string.IsNullOrWhiteSpace(configSource))
        {
            var source = AppConfig.IsUrl(configSource) ? configSource : Path.GetFullPath(configSource);
            arguments = $"--config \"{source}\"";
        }

        var logonTrigger = new XElement(Ns + "LogonTrigger",
            new XElement(Ns + "Enabled", "true"),
            new XElement(Ns + "UserId", user));
        var logonArguments = watch ? $"{arguments} --watch".Trim() : arguments;
        CreateTask(LogonTaskName, user, exePath, logonArguments, logonTrigger,
            watch
                ? L.T("Aktualisiert das BGInfo-Reloaded-Wallpaper bei der Anmeldung und danach bei jeder Aenderung von Aufloesung oder Skalierung.",
                    "Updates the BGInfo-Reloaded wallpaper at logon and then on every change of resolution or scaling.")
                : L.T("Aktualisiert das BGInfo-Reloaded-Wallpaper bei der Anmeldung.", "Updates the BGInfo-Reloaded wallpaper at logon."),
            longRunning: watch);
        Console.WriteLine(watch
            ? L.T($"Task '{LogonTaskName}' registriert (startet bei jeder Anmeldung von {user} und bleibt aktiv, um auf Aufloesungswechsel zu reagieren).",
                $"Task '{LogonTaskName}' registered (starts at every logon of {user} and stays active to react to resolution changes).")
            : L.T($"Task '{LogonTaskName}' registriert (laeuft bei jeder Anmeldung von {user}).", $"Task '{LogonTaskName}' registered (runs at every logon of {user})."));

        if (refreshMinutes > 0)
        {
            var refreshTrigger = new XElement(Ns + "TimeTrigger",
                new XElement(Ns + "Repetition",
                    new XElement(Ns + "Interval", $"PT{refreshMinutes}M"),
                    new XElement(Ns + "StopAtDurationEnd", "false")),
                new XElement(Ns + "StartBoundary", DateTime.Today.ToString("yyyy-MM-dd'T'HH:mm:ss")),
                new XElement(Ns + "Enabled", "true"));
            CreateTask(RefreshTaskName, user, exePath, arguments, refreshTrigger,
                L.T($"Aktualisiert das BGInfo-Reloaded-Wallpaper alle {refreshMinutes} Minuten.", $"Updates the BGInfo-Reloaded wallpaper every {refreshMinutes} minutes."), longRunning: false);
            Console.WriteLine(L.T($"Task '{RefreshTaskName}' registriert (Refresh alle {refreshMinutes} Minuten).", $"Task '{RefreshTaskName}' registered (refresh every {refreshMinutes} minutes)."));
        }
        else
        {
            // Ein frueher registrierter Refresh-Task soll bei "nur bei Anmeldung" nicht weiterlaufen.
            TryDelete(RefreshTaskName, quietIfMissing: true);
        }
    }

    public static void Unregister()
    {
        TryDelete(LogonTaskName);
        TryDelete(RefreshTaskName);
    }

    private const string LockScreenTaskName = "BGInfo-Reloaded - Lockscreen";

    /// <summary>
    /// Sperrbildschirm: ein Task als SYSTEM (die Ausnahme von der Regel oben - der Sperrbildschirm braucht
    /// keinen Desktop, aber Schreibrechte unter HKLM), beim Systemstart und danach alle
    /// <paramref name="minutes"/> Minuten. Braucht Administratorrechte.
    /// </summary>
    public static void RegisterLockScreen(int minutes, string? configSource)
    {
        var exePath = Environment.ProcessPath
            ?? throw new InvalidOperationException(L.T("Konnte den eigenen Programmpfad nicht ermitteln.", "Could not determine the program's own path."));
        var arguments = "--lockscreen";
        if (!string.IsNullOrWhiteSpace(configSource))
        {
            var source = AppConfig.IsUrl(configSource) ? configSource : Path.GetFullPath(configSource);
            arguments += $" --config \"{source}\"";
        }
        var triggers = new List<XElement>
        {
            new(Ns + "BootTrigger", new XElement(Ns + "Enabled", "true"))
        };
        if (minutes > 0)
        {
            triggers.Add(new XElement(Ns + "TimeTrigger",
                new XElement(Ns + "Repetition",
                    new XElement(Ns + "Interval", $"PT{minutes}M"),
                    new XElement(Ns + "StopAtDurationEnd", "false")),
                new XElement(Ns + "StartBoundary", DateTime.Today.ToString("yyyy-MM-dd'T'HH:mm:ss")),
                new XElement(Ns + "Enabled", "true")));
        }
        var principal = new XElement(Ns + "Principal", new XAttribute("id", "Author"),
            new XElement(Ns + "UserId", "S-1-5-18"),
            new XElement(Ns + "RunLevel", "HighestAvailable"));
        try
        {
            CreateTask(LockScreenTaskName, principal, exePath, arguments, triggers,
                minutes > 0
                    ? L.T($"Setzt das BGInfo-Reloaded-Panel auf den Sperrbildschirm - beim Systemstart und alle {minutes} Minuten.",
                        $"Sets the BGInfo-Reloaded panel on the lock screen - at system startup and every {minutes} minutes.")
                    : L.T("Setzt das BGInfo-Reloaded-Panel auf den Sperrbildschirm - beim Systemstart.", "Sets the BGInfo-Reloaded panel on the lock screen - at system startup."),
                longRunning: false);
        }
        catch (InvalidOperationException ex) when (!IsElevated())
        {
            throw new InvalidOperationException(L.T($"Den Task für den Sperrbildschirm (als SYSTEM) darf nur ein Administrator einrichten - in einer Konsole „Als Administrator“ starten. ({ex.Message.Trim()})",
                $"Only an administrator may set up the lock screen task (as SYSTEM) - start it in a console with \"Run as administrator\". ({ex.Message.Trim()})"));
        }
        Console.WriteLine(minutes > 0
            ? L.T($"Task '{LockScreenTaskName}' registriert (als SYSTEM, beim Systemstart und alle {minutes} Minuten).",
                $"Task '{LockScreenTaskName}' registered (as SYSTEM, at system startup and every {minutes} minutes).")
            : L.T($"Task '{LockScreenTaskName}' registriert (als SYSTEM, beim Systemstart).", $"Task '{LockScreenTaskName}' registered (as SYSTEM, at system startup)."));
        try
        {
            RunSchtasks($"/Run /TN \"{LockScreenTaskName}\"");
            Console.WriteLine(L.T("Der Task läuft jetzt einmal. Sein Log: %SystemRoot%\\System32\\config\\systemprofile\\AppData\\Local\\BGInfo-Reloaded\\bginfo.log",
                "The task now runs once. Its log: %SystemRoot%\\System32\\config\\systemprofile\\AppData\\Local\\BGInfo-Reloaded\\bginfo.log"));
        }
        catch (InvalidOperationException ex)
        {
            Console.WriteLine(L.T($"Warnung: Task nicht sofort gestartet: {ex.Message.Trim()}", $"Warning: task not started immediately: {ex.Message.Trim()}"));
        }
    }

    public static void UnregisterLockScreen()
    {
        TryDelete(LockScreenTaskName);
    }

    public static bool IsElevated()
    {
        using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
        return new System.Security.Principal.WindowsPrincipal(identity).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
    }

    /// <summary>Ein eingerichteter Task, wie er in der Aufgabenplanung steht.</summary>
    public sealed record TaskInfo(bool Enabled, string Command, string Arguments, TimeSpan? Interval)
    {
        /// <summary>Die Konfiguration aus "--config" - null = Suche wie ohne Angabe.</summary>
        public string? Config
        {
            get
            {
                var match = System.Text.RegularExpressions.Regex.Match(Arguments, "--config\\s+(?:\"([^\"]+)\"|(\\S+))");
                return match.Success ? (match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value) : null;
            }
        }

        public bool Watch => Arguments.Contains("--watch", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Zustand des Autostarts fuer den angemeldeten Benutzer.</summary>
    public sealed record AutostartStatus(TaskInfo? Logon, TaskInfo? Refresh, bool WatchRunning)
    {
        public bool Active => Logon is { Enabled: true } || Refresh is { Enabled: true };

        /// <summary>Kurzform fuer die Fusszeile.</summary>
        public string Summary => !Active
            ? (Logon != null || Refresh != null ? L.T("Autostart: deaktiviert", "Autostart: disabled") : L.T("Autostart: aus", "Autostart: off"))
            : L.T("Autostart: aktiv", "Autostart: active") + (Logon is { Watch: true } ? (WatchRunning ? L.T(" (überwacht, läuft)", " (monitoring, running)") : L.T(" (überwacht)", " (monitoring)")) : "")
              + (Refresh is { Enabled: true, Interval: { } every } ? L.T($", alle {Minutes(every)} min", $", every {Minutes(every)} min") : "");

        /// <summary>Ausfuehrlich, eine Angabe je Zeile.</summary>
        public IEnumerable<string> Details()
        {
            if (Logon == null && Refresh == null)
            {
                yield return L.T("Kein Autostart eingerichtet – das Wallpaper wird nur aktualisiert, wenn BGInfo-Reloaded.exe von Hand oder per Skript läuft.",
                    "No autostart set up – the wallpaper is only updated when BGInfo-Reloaded.exe runs manually or from a script.");
                yield break;
            }
            if (Logon != null)
            {
                yield return L.T($"Bei der Anmeldung: {(Logon.Enabled ? "eingerichtet" : "eingerichtet, aber in der Aufgabenplanung deaktiviert")}",
                        $"At logon: {(Logon.Enabled ? "set up" : "set up, but disabled in Task Scheduler")}")
                    + (Logon.Watch
                        ? L.T($", bleibt danach aktiv und reagiert auf Auflösungswechsel (--watch) – {(WatchRunning ? "läuft gerade" : "läuft gerade nicht")}",
                            $", then stays active and reacts to resolution changes (--watch) – {(WatchRunning ? "currently running" : "currently not running")}")
                        : "");
            }
            else
            {
                yield return L.T("Bei der Anmeldung: nicht eingerichtet", "At logon: not set up");
            }
            yield return Refresh == null
                ? L.T("Regelmäßig: nicht eingerichtet (nur bei der Anmeldung)", "Periodically: not set up (only at logon)")
                : L.T($"Regelmäßig: alle {(Refresh.Interval is { } every ? Minutes(every) : "?")} Minuten{(Refresh.Enabled ? "" : " – in der Aufgabenplanung deaktiviert")}",
                    $"Periodically: every {(Refresh.Interval is { } every2 ? Minutes(every2) : "?")} minutes{(Refresh.Enabled ? "" : " – disabled in Task Scheduler")}");
            var task = Logon ?? Refresh!;
            yield return L.T($"Programm: {task.Command}", $"Program: {task.Command}");
            yield return L.T($"Konfiguration: {task.Config ?? "ohne --config (Gruppenrichtlinie, BGINFORELOADED_CONFIG, Startverzeichnis, Programmordner, dann %ProgramData%)"}",
                $"Configuration: {task.Config ?? "without --config (group policy, BGINFORELOADED_CONFIG, start directory, program folder, then %ProgramData%)"}");
        }

        private static string Minutes(TimeSpan span) => ((int)span.TotalMinutes).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Liest beide Tasks aus der Aufgabenplanung und sieht nach, ob eine --watch-Instanz laeuft. Wirft nie.</summary>
    public static AutostartStatus QueryStatus() => new(TryQuery(LogonTaskName), TryQuery(RefreshTaskName), IsWatchRunning());

    private static TaskInfo? TryQuery(string taskName)
    {
        try
        {
            // /XML liefert die Definition unabhaengig von der Sprache von Windows.
            var xml = XDocument.Parse(RunSchtasks($"/Query /TN \"{taskName}\" /XML"));
            var exec = xml.Descendants(Ns + "Exec").FirstOrDefault();
            var enabled = xml.Root?.Element(Ns + "Settings")?.Element(Ns + "Enabled")?.Value;
            var interval = xml.Descendants(Ns + "Repetition").Elements(Ns + "Interval").FirstOrDefault()?.Value;
            return new TaskInfo(
                !string.Equals(enabled, "false", StringComparison.OrdinalIgnoreCase),
                exec?.Element(Ns + "Command")?.Value.Trim('"') ?? "",
                exec?.Element(Ns + "Arguments")?.Value ?? "",
                interval != null ? System.Xml.XmlConvert.ToTimeSpan(interval) : null);
        }
        catch
        {
            return null; // nicht eingerichtet (oder nicht lesbar)
        }
    }

    private static bool IsWatchRunning()
    {
        try
        {
            return ValueResolver.QueryWmi(
                    $"SELECT CommandLine FROM Win32_Process WHERE Name = '{FolderUpdater.MainExe}' AND SessionId = {Process.GetCurrentProcess().SessionId}")
                .Any(process => (process["CommandLine"] as string ?? "").Contains("--watch", StringComparison.OrdinalIgnoreCase));
        }
        catch
        {
            return false;
        }
    }

    /// <param name="longRunning">
    /// true nur fuer die --watch-Instanz, die bis zur Abmeldung laeuft (kein Zeitlimit). Ein einzelner Lauf
    /// bekommt ein Limit: haengt er (WMI-Provider, Share, Shell), beendet ihn die Aufgabenplanung - sonst
    /// blockierte er wegen IgnoreNew jeden weiteren Start des Tasks bis zur Abmeldung.
    /// </param>
    private static void CreateTask(string name, string user, string exePath, string arguments, XElement trigger, string description, bool longRunning) =>
        CreateTask(name,
            new XElement(Ns + "Principal", new XAttribute("id", "Author"),
                new XElement(Ns + "UserId", user),
                new XElement(Ns + "LogonType", "InteractiveToken"),
                new XElement(Ns + "RunLevel", "LeastPrivilege")),
            exePath, arguments, new[] { trigger }, description, longRunning);

    private static void CreateTask(string name, XElement principal, string exePath, string arguments, IEnumerable<XElement> triggers, string description, bool longRunning)
    {
        var exec = new XElement(Ns + "Exec", new XElement(Ns + "Command", exePath));
        if (arguments.Length > 0)
        {
            exec.Add(new XElement(Ns + "Arguments", arguments));
        }

        var task = new XElement(Ns + "Task", new XAttribute("version", "1.2"),
            new XElement(Ns + "RegistrationInfo", new XElement(Ns + "Description", description)),
            new XElement(Ns + "Triggers", triggers),
            new XElement(Ns + "Principals", principal),
            new XElement(Ns + "Settings",
                new XElement(Ns + "MultipleInstancesPolicy", "IgnoreNew"),
                new XElement(Ns + "DisallowStartIfOnBatteries", "false"),
                new XElement(Ns + "StopIfGoingOnBatteries", "false"),
                new XElement(Ns + "StartWhenAvailable", "true"),
                new XElement(Ns + "Enabled", "true"),
                new XElement(Ns + "ExecutionTimeLimit", longRunning ? "PT0S" : "PT15M")),
            new XElement(Ns + "Actions", new XAttribute("Context", "Author"), exec));

        var xmlFile = Path.Combine(Path.GetTempPath(), $"BGInfo-Reloaded-task-{Guid.NewGuid():N}.xml");
        try
        {
            // schtasks erwartet die Datei in der Kodierung, die die XML-Deklaration nennt.
            File.WriteAllText(xmlFile, "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" + task, Encoding.Unicode);
            RunSchtasks($"/Create /TN \"{name}\" /XML \"{xmlFile}\" /F");
        }
        finally
        {
            File.Delete(xmlFile);
        }
    }

    private static void TryDelete(string taskName, bool quietIfMissing = false)
    {
        try
        {
            // Erst beenden: /Delete entfernt nur die Definition, eine laufende --watch-Instanz liefe sonst weiter.
            RunSchtasks($"/End /TN \"{taskName}\"");
        }
        catch
        {
            // Task existiert nicht oder laeuft nicht - das klaert der Delete-Aufruf.
        }

        try
        {
            RunSchtasks($"/Delete /TN \"{taskName}\" /F");
            Console.WriteLine(L.T($"Task '{taskName}' entfernt.", $"Task '{taskName}' removed."));
        }
        catch (Exception ex)
        {
            if (!quietIfMissing)
            {
                Console.WriteLine(L.T($"Task '{taskName}' konnte nicht entfernt werden (existierte er?): {ex.Message}", $"Task '{taskName}' could not be removed (did it exist?): {ex.Message}"));
            }
        }
    }

    private static string RunSchtasks(string arguments)
    {
        var psi = new ProcessStartInfo("schtasks.exe", arguments)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        using var process = Process.Start(psi) ?? throw new InvalidOperationException(L.T("schtasks.exe konnte nicht gestartet werden.", "Could not start schtasks.exe."));
        var stdout = process.StandardOutput.ReadToEnd();
        var stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(L.T($"schtasks.exe {arguments} fehlgeschlagen (Exit {process.ExitCode}): {stderr}{stdout}", $"schtasks.exe {arguments} failed (exit {process.ExitCode}): {stderr}{stdout}"));
        }
        return stdout;
    }
}
