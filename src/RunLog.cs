using System.Runtime.Versioning;
using System.Text;

namespace BgInfoReloaded;

/// <summary>
/// Schreibt alles, was die App auf stdout/stderr ausgibt, zusaetzlich mit Zeitstempel in
/// %LOCALAPPDATA%\BGInfo-Reloaded\bginfo.log. Noetig, weil die exe fensterlos ist: im Scheduled-Task-
/// Betrieb gibt es keine Konsole, ein fehlgeschlagener Lauf waere sonst unsichtbar.
/// Logging ist reiner Komfort - ein Schreibfehler darf den eigentlichen Lauf nie verhindern.
/// Seit 2.34.0 fasst <see cref="WriteEvent"/> Fehler, Warnungen und Updates eines Laufs zu einem Eintrag im
/// Windows-Ereignisprotokoll zusammen (eventLog.level).
/// </summary>
[SupportedOSPlatform("windows")]
public static class RunLog
{
    private const long MaxBytes = 256 * 1024;

    public static string LogFile => _logFile ?? Path.Combine(WallpaperState.StateDirectory, "bginfo.log");

    // Der Dienst schreibt in eine eigene Datei unter %ProgramData% (TerminalServer.LogFile).
    private static string? _logFile;

    private static string PreviousLogFile => LogFile + ".old";

    public static void Start(string[] args, string? logFile = null)
    {
        _logFile = logFile;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogFile)!);
            Rotate();
        }
        catch
        {
            // Ohne Logverzeichnis laeuft die App normal weiter, nur eben ohne Log.
        }

        // Synchronisiert: der Dienst schreibt aus mehreren Threads (je Sitzung einer).
        Console.SetOut(TextWriter.Synchronized(new TeeWriter(Console.Out, error: false)));
        Console.SetError(TextWriter.Synchronized(new TeeWriter(Console.Error, error: true)));
        _command = string.Join(' ', args);
        Append(Level(false), $"--- Start {Environment.UserDomainName}\\{Environment.UserName}: {(args.Length > 0 ? string.Join(' ', args) : L.T("(ohne Argumente)", "(no arguments)"))}");
    }

    public static void Finish(int exitCode)
    {
        Append(Level(exitCode != 0), L.T($"--- Ende, Exit-Code {exitCode}", $"--- End, exit code {exitCode}"));
        WriteEvent(exitCode != 0);
    }

    // ------------------------------------------------------------------ Ereignisprotokoll (seit 2.34.0)

    /// <summary>Stufe fuer das Ereignisprotokoll - setzt der Lauf nach dem Laden der Konfiguration (eventLog.level).</summary>
    public static EventLogLevel EventLevel { get; set; } = EventLogLevel.Error;

    private static string _command = "";
    private static readonly object Gate = new();
    private static readonly List<string> Errors = new(), Warnings = new(), Updates = new();

    /// <summary>Ein eingespieltes Update fuer den Eintrag im Ereignisprotokoll vormerken (steht ausserdem normal im Log).</summary>
    public static void NoteUpdate(string text)
    {
        lock (Gate)
        {
            Updates.Add(text.Trim());
        }
    }

    /// <summary>Warnungen erkennt man am Anfang der Zeile (auf stdout und stderr), alles andere auf stderr ist ein Fehler.</summary>
    private static void Classify(string text, bool error)
    {
        var trimmed = text.TrimStart();
        var warning = trimmed.StartsWith("Warnung", StringComparison.OrdinalIgnoreCase) || trimmed.StartsWith("Warning", StringComparison.OrdinalIgnoreCase);
        if (!warning && !error)
        {
            return;
        }
        lock (Gate)
        {
            var list = warning ? Warnings : Errors;
            if (list.Count < 200)
            {
                list.Add(trimmed);
            }
        }
    }

    /// <summary>
    /// Haelt das bisher Gesammelte im Ereignisprotokoll fest und leert die Listen: je Lauf (bzw. Durchlauf des
    /// Diensts) hoechstens ein Eintrag fuer den Lauf - Fehler (ID 3), sonst Warnungen (ID 2), sonst bei
    /// "Information" einer ohne Befund (ID 1) - und einer fuer eingespielte Updates (ID 10). Wirft nie.
    /// </summary>
    public static void WriteEvent(bool failed)
    {
        List<string> errors, warnings, updates;
        lock (Gate)
        {
            errors = new(Errors);
            warnings = new(Warnings);
            updates = new(Updates);
            Errors.Clear();
            Warnings.Clear();
            Updates.Clear();
        }
        var level = EventLevel;
        if (level == EventLogLevel.Off)
        {
            return;
        }
        var nl = Environment.NewLine;
        var header = $"{Environment.UserDomainName}\\{Environment.UserName}: BGInfo-Reloaded.exe {_command}".TrimEnd() + nl
            + L.T($"Version {GitHubUpdater.CurrentVersion}, Log: {LogFile}", $"Version {GitHubUpdater.CurrentVersion}, log: {LogFile}");
        string Block(string title, List<string> lines) => lines.Count == 0 ? "" : nl + nl + title + nl + string.Join(nl, lines);
        var details = Block(L.T("Fehler:", "Errors:"), errors) + Block(L.T("Warnungen:", "Warnings:"), warnings);
        if (failed || errors.Count > 0)
        {
            EventLogWriter.Write(EventLogLevel.Error, EventLogWriter.RunFailed, L.T("Lauf mit Fehlern.", "Run with errors.") + nl + header + details);
        }
        else if (warnings.Count > 0)
        {
            if (level >= EventLogLevel.Warning)
            {
                EventLogWriter.Write(EventLogLevel.Warning, EventLogWriter.RunWarnings, L.T("Lauf mit Warnungen.", "Run with warnings.") + nl + header + details);
            }
        }
        else if (level >= EventLogLevel.Information)
        {
            EventLogWriter.Write(EventLogLevel.Information, EventLogWriter.RunOk, L.T("Lauf ohne Befund.", "Run without findings.") + nl + header);
        }
        if (updates.Count > 0 && level >= EventLogLevel.Warning)
        {
            EventLogWriter.Write(EventLogLevel.Information, EventLogWriter.Updated,
                L.T("Update eingespielt.", "Update installed.") + nl + header + nl + nl + string.Join(nl, updates));
        }
    }

    /// <summary>Kennung der Zeile im Log (gleich breit) - erst beim Schreiben, die Sprache kann sich im Lauf aendern.</summary>
    private static string Level(bool error) => error ? L.T("FEHLER", "ERROR ") : "INFO  ";

    /// <summary>
    /// Haelt die Datei klein: ab 256 KB wird sie zu bginfo.log.old, es bleibt genau eine Vorgaengerdatei. Der
    /// Dienst ruft das je Durchlauf auf (er laeuft wochenlang). Wirft nicht.
    /// </summary>
    public static void Rotate()
    {
        try
        {
            var info = new FileInfo(LogFile);
            if (info.Exists && info.Length > MaxBytes)
            {
                File.Move(LogFile, PreviousLogFile, overwrite: true);
            }
        }
        catch
        {
            // siehe Klassenkommentar
        }
    }

    private static void Append(string level, string line)
    {
        try
        {
            // Logon- und Refresh-Task koennen sich ueberschneiden - deshalb pro Zeile oeffnen und teilen.
            using var stream = new FileStream(LogFile, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
            using var writer = new StreamWriter(stream, new UTF8Encoding(false));
            writer.WriteLine($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {level} {line}");
        }
        catch
        {
            // siehe Klassenkommentar
        }
    }

    private sealed class TeeWriter(TextWriter inner, bool error) : TextWriter
    {
        private readonly StringBuilder _line = new();

        public override Encoding Encoding => inner.Encoding;

        public override void Write(char value)
        {
            inner.Write(value);

            if (value == '\n')
            {
                var text = _line.ToString().TrimEnd('\r');
                _line.Clear();
                if (text.Length > 0)
                {
                    Append(Level(error), text);
                    Classify(text, error);
                }
            }
            else
            {
                _line.Append(value);
            }
        }

        public override void Flush() => inner.Flush();
    }
}
