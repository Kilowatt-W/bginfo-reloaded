using System.Diagnostics;
using Microsoft.Win32;

namespace BgInfoReloaded;

/// <summary>
/// Terminalserver-Modus: ein Windows-Dienst (SYSTEM) bedient alle Sitzungen (<see cref="SessionService"/>),
/// statt dass jeder Benutzer eigene Tasks und eine --watch-Instanz hat. Hier: Einrichten/Entfernen ueber sc.exe,
/// Status, und welche Befehle in den Sitzungen dann abgeschaltet sind (<see cref="TerminalServerConfig"/>).
/// Der Modus gilt, sobald der Dienst eingerichtet ist - auch wenn er gerade nicht laeuft.
/// </summary>
public static class TerminalServer
{
    public const string ServiceName = "BGInfo-Reloaded";

    /// <summary>Argument, mit dem der Dienst die exe in einer Sitzung startet.</summary>
    public const string SessionRenderArgument = "--session-render";

    /// <summary>Ordner des Diensts: Log und Werte des Rechners (%ProgramData%\BGInfo-Reloaded\service).</summary>
    public static string ServiceDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "BGInfo-Reloaded", "service");

    /// <summary>Log des Diensts (SYSTEM hat kein sinnvolles %LOCALAPPDATA%).</summary>
    public static string LogFile => Path.Combine(ServiceDirectory, "service.log");

    /// <summary>Ist der Dienst eingerichtet? (Registry - lesbar fuer jeden Benutzer, ohne Dienst-Rechte.)</summary>
    public static bool IsServiceInstalled()
    {
#if DEBUG
        // Nur im Debug-Build: Terminalserver-Modus ohne eingerichteten Dienst testen (siehe AGENTS.md).
        if (Environment.GetEnvironmentVariable("BGINFORELOADED_TEST_SERVICE") == "1")
        {
            return true;
        }
#endif
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{ServiceName}");
            return key != null;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Kommandozeile des eingerichteten Diensts (ImagePath) oder null.</summary>
    public static string? InstalledCommand()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{ServiceName}");
            return key?.GetValue("ImagePath", null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Einstellungen des Modus, wenn der Dienst eingerichtet ist - sonst null (normaler Betrieb, alles erlaubt).
    /// </summary>
    public static TerminalServerConfig? ActiveSettings(AppConfig config) =>
        IsServiceInstalled() ? config.TerminalServer ?? new TerminalServerConfig() : null;

    /// <summary>
    /// Ist im Terminalserver-Modus etwas abgeschaltet, die Meldung dazu (sonst null). Laedt die Konfiguration
    /// nur, wenn der Dienst eingerichtet ist.
    /// </summary>
    public static string? Refusal(string? configSource, Func<TerminalServerConfig, bool> allowed, string what, string option)
    {
        if (!IsServiceInstalled())
        {
            return null;
        }
        var (config, _) = AppConfig.Load(configSource);
        var settings = config.TerminalServer ?? new TerminalServerConfig();
        return allowed(settings)
            ? null
            : L.T($"Terminalserver-Modus (Dienst '{ServiceName}' ist eingerichtet): {what} abgeschaltet - der Dienst bedient alle Sitzungen. Erlauben: \"terminalServer\": {{ \"{option}\": true }}.",
                $"Terminal server mode (service '{ServiceName}' is installed): {what} disabled - the service serves all sessions. To allow: \"terminalServer\": {{ \"{option}\": true }}.");
    }

    public static void Register(string? configSource)
    {
        if (!AppTaskScheduler.IsElevated())
        {
            throw new InvalidOperationException(L.T("Den Dienst darf nur ein Administrator einrichten - in einer Konsole „Als Administrator“ starten.",
                "Only an administrator may install the service - start it in a console with \"Run as administrator\"."));
        }
        var exePath = Environment.ProcessPath
            ?? throw new InvalidOperationException(L.T("Pfad der laufenden exe konnte nicht ermittelt werden.", "Could not determine the path of the running exe."));
        if (exePath.StartsWith(@"\\", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(L.T($"Der Dienst muss von einer lokalen exe laufen, nicht von einem Share ({exePath}) - exe zuerst lokal ablegen (z. B. unter Programme).",
                $"The service must run from a local exe, not from a share ({exePath}) - copy the exe locally first (e.g. under Program Files)."));
        }
        // Die Konfiguration fest eintragen: im Dienst gibt es kein Startverzeichnis, aus dem gesucht wuerde.
        if (configSource != null && !AppConfig.IsUrl(configSource) && !configSource.StartsWith(@"\\", StringComparison.Ordinal))
        {
            configSource = Path.GetFullPath(configSource);
        }
        var command = $"\"{exePath}\" --service" + (configSource != null ? $" --config \"{configSource}\"" : "");

        if (IsServiceInstalled())
        {
            RunSc("stop", ServiceName);
            WaitForStop();
            RunSc("config", ServiceName, "binPath=", command, "start=", "auto");
        }
        else
        {
            RunSc("create", ServiceName, "binPath=", command, "start=", "auto", "DisplayName=", "BGInfo-Reloaded");
        }
        RunSc("description", ServiceName, L.T("Setzt das BGInfo-Reloaded-Panel in allen Benutzersitzungen (Terminalserver-Modus): bei Anmeldung, Wiederverbinden und regelmäßig.",
            "Sets the BGInfo-Reloaded panel in all user sessions (terminal server mode): at logon, on reconnect and periodically."));
        // Nach einem Absturz - und nach einem Selbst-Update, nach dem der Dienst sich mit Fehlercode beendet - neu starten.
        RunSc("failure", ServiceName, "reset=", "86400", "actions=", "restart/60000/restart/60000/restart/300000");
        RunSc("failureflag", ServiceName, "1");
        RunSc("start", ServiceName);
        Console.WriteLine(L.T($"Dienst '{ServiceName}' eingerichtet und gestartet: {command}", $"Service '{ServiceName}' installed and started: {command}"));
        Console.WriteLine(L.T("Er bedient ab jetzt alle Sitzungen. Autostart-Tasks einzelner Benutzer laufen leer, solange terminalServer.userAutostart aus ist -",
            "From now on it serves all sessions. Autostart tasks of individual users do nothing as long as terminalServer.userAutostart is off -"));
        Console.WriteLine(L.T("entfernen lassen sie sich je Benutzer mit BGInfo-Reloaded.exe --unregister-task (z. B. im Anmeldeskript).",
            "they can be removed per user with BGInfo-Reloaded.exe --unregister-task (e.g. in the logon script)."));
        Console.WriteLine(L.T($"Log des Diensts: {LogFile}", $"Service log: {LogFile}"));
    }

    public static void Unregister()
    {
        if (!IsServiceInstalled())
        {
            Console.WriteLine(L.T($"Dienst '{ServiceName}' ist nicht eingerichtet.", $"Service '{ServiceName}' is not installed."));
            return;
        }
        if (!AppTaskScheduler.IsElevated())
        {
            throw new InvalidOperationException(L.T("Den Dienst darf nur ein Administrator entfernen - in einer Konsole „Als Administrator“ starten.",
                "Only an administrator may remove the service - start it in a console with \"Run as administrator\"."));
        }
        RunSc("stop", ServiceName);
        WaitForStop();
        RunSc("delete", ServiceName);
        Console.WriteLine(L.T($"Dienst '{ServiceName}' entfernt - der Terminalserver-Modus ist aus.", $"Service '{ServiceName}' removed - terminal server mode is off."));
    }

    /// <summary>Zeilen fuer --task-status.</summary>
    public static IEnumerable<string> Describe()
    {
        if (!IsServiceInstalled())
        {
            yield return L.T("Terminalserver-Modus: aus (kein Dienst eingerichtet)", "Terminal server mode: off (no service installed)");
            yield break;
        }
        yield return L.T($"Terminalserver-Modus: Dienst '{ServiceName}' ist eingerichtet ({ServiceState()})", $"Terminal server mode: service '{ServiceName}' is installed ({ServiceState()})");
        if (InstalledCommand() is { } command)
        {
            yield return L.T($"  Dienst: {command}", $"  Service: {command}");
        }
        yield return $"  Log: {LogFile}";
        yield return MachineValues.FileAge() is { } age
            ? L.T($"  Maschinenwerte: {MachineValues.FilePath} (vor {(int)age.TotalMinutes} min abgelegt)", $"  Machine values: {MachineValues.FilePath} (stored {(int)age.TotalMinutes} min ago)")
            : L.T("  Maschinenwerte: noch nicht abgelegt", "  Machine values: not stored yet");
    }

    /// <summary>Zustand laut sc.exe query ("läuft", "beendet", ...).</summary>
    private static string ServiceState()
    {
        try
        {
            var output = RunSc("query", ServiceName);
            return output.Contains("RUNNING", StringComparison.Ordinal) ? L.T("läuft", "running")
                : output.Contains("STOPPED", StringComparison.Ordinal) ? L.T("beendet", "stopped")
                : output.Contains("PENDING", StringComparison.Ordinal) ? L.T("startet bzw. endet gerade", "starting or stopping")
                : L.T("Zustand unbekannt", "state unknown");
        }
        catch (InvalidOperationException)
        {
            return L.T("Zustand nicht abfragbar", "state cannot be queried");
        }
    }

    private static void WaitForStop()
    {
        for (var i = 0; i < 30; i++)
        {
            string output;
            try
            {
                output = RunSc("query", ServiceName);
            }
            catch (InvalidOperationException)
            {
                return;
            }
            if (output.Contains("STOPPED", StringComparison.Ordinal))
            {
                return;
            }
            Thread.Sleep(500);
        }
    }

    /// <summary>sc.exe aufrufen. "stop" eines schon beendeten Diensts gilt nicht als Fehler.</summary>
    private static string RunSc(params string[] arguments)
    {
        var psi = new ProcessStartInfo("sc.exe")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (var argument in arguments)
        {
            psi.ArgumentList.Add(argument);
        }
        using var process = Process.Start(psi) ?? throw new InvalidOperationException(L.T("sc.exe konnte nicht gestartet werden.", "Could not start sc.exe."));
        var stdout = process.StandardOutput.ReadToEnd();
        var stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();
        // 1062 = Dienst laeuft nicht (bei "stop")
        if (process.ExitCode != 0 && !(arguments[0] == "stop" && process.ExitCode == 1062))
        {
            throw new InvalidOperationException(L.T($"sc.exe {string.Join(' ', arguments)} fehlgeschlagen (Exit {process.ExitCode}): {stdout.Trim()} {stderr.Trim()}",
                $"sc.exe {string.Join(' ', arguments)} failed (exit {process.ExitCode}): {stdout.Trim()} {stderr.Trim()}"));
        }
        return stdout;
    }
}
