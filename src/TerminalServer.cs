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
            : $"Terminalserver-Modus (Dienst '{ServiceName}' ist eingerichtet): {what} abgeschaltet - der Dienst bedient alle Sitzungen. Erlauben: \"terminalServer\": {{ \"{option}\": true }}.";
    }

    public static void Register(string? configSource)
    {
        if (!AppTaskScheduler.IsElevated())
        {
            throw new InvalidOperationException("Den Dienst darf nur ein Administrator einrichten - in einer Konsole „Als Administrator“ starten.");
        }
        var exePath = Environment.ProcessPath
            ?? throw new InvalidOperationException("Pfad der laufenden exe konnte nicht ermittelt werden.");
        if (exePath.StartsWith(@"\\", StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Der Dienst muss von einer lokalen exe laufen, nicht von einem Share ({exePath}) - exe zuerst lokal ablegen (z. B. unter Programme).");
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
        RunSc("description", ServiceName, "Setzt das BGInfo-Reloaded-Panel in allen Benutzersitzungen (Terminalserver-Modus): bei Anmeldung, Wiederverbinden und regelmäßig.");
        // Nach einem Absturz - und nach einem Selbst-Update, nach dem der Dienst sich mit Fehlercode beendet - neu starten.
        RunSc("failure", ServiceName, "reset=", "86400", "actions=", "restart/60000/restart/60000/restart/300000");
        RunSc("failureflag", ServiceName, "1");
        RunSc("start", ServiceName);
        Console.WriteLine($"Dienst '{ServiceName}' eingerichtet und gestartet: {command}");
        Console.WriteLine("Er bedient ab jetzt alle Sitzungen. Autostart-Tasks einzelner Benutzer laufen leer, solange terminalServer.userAutostart aus ist -");
        Console.WriteLine("entfernen lassen sie sich je Benutzer mit BGInfo-Reloaded.exe --unregister-task (z. B. im Anmeldeskript).");
        Console.WriteLine($"Log des Diensts: {LogFile}");
    }

    public static void Unregister()
    {
        if (!IsServiceInstalled())
        {
            Console.WriteLine($"Dienst '{ServiceName}' ist nicht eingerichtet.");
            return;
        }
        if (!AppTaskScheduler.IsElevated())
        {
            throw new InvalidOperationException("Den Dienst darf nur ein Administrator entfernen - in einer Konsole „Als Administrator“ starten.");
        }
        RunSc("stop", ServiceName);
        WaitForStop();
        RunSc("delete", ServiceName);
        Console.WriteLine($"Dienst '{ServiceName}' entfernt - der Terminalserver-Modus ist aus.");
    }

    /// <summary>Zeilen fuer --task-status.</summary>
    public static IEnumerable<string> Describe()
    {
        if (!IsServiceInstalled())
        {
            yield return "Terminalserver-Modus: aus (kein Dienst eingerichtet)";
            yield break;
        }
        yield return $"Terminalserver-Modus: Dienst '{ServiceName}' ist eingerichtet ({ServiceState()})";
        if (InstalledCommand() is { } command)
        {
            yield return $"  Dienst: {command}";
        }
        yield return $"  Log: {LogFile}";
        yield return MachineValues.FileAge() is { } age
            ? $"  Maschinenwerte: {MachineValues.FilePath} (vor {(int)age.TotalMinutes} min abgelegt)"
            : "  Maschinenwerte: noch nicht abgelegt";
    }

    /// <summary>Zustand laut sc.exe query ("läuft", "beendet", ...).</summary>
    private static string ServiceState()
    {
        try
        {
            var output = RunSc("query", ServiceName);
            return output.Contains("RUNNING", StringComparison.Ordinal) ? "läuft"
                : output.Contains("STOPPED", StringComparison.Ordinal) ? "beendet"
                : output.Contains("PENDING", StringComparison.Ordinal) ? "startet bzw. endet gerade"
                : "Zustand unbekannt";
        }
        catch (InvalidOperationException)
        {
            return "Zustand nicht abfragbar";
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
        using var process = Process.Start(psi) ?? throw new InvalidOperationException("sc.exe konnte nicht gestartet werden.");
        var stdout = process.StandardOutput.ReadToEnd();
        var stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();
        // 1062 = Dienst laeuft nicht (bei "stop")
        if (process.ExitCode != 0 && !(arguments[0] == "stop" && process.ExitCode == 1062))
        {
            throw new InvalidOperationException($"sc.exe {string.Join(' ', arguments)} fehlgeschlagen (Exit {process.ExitCode}): {stdout.Trim()} {stderr.Trim()}");
        }
        return stdout;
    }
}
