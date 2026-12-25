using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;

namespace BgInfoReloaded;

/// <summary>
/// Platzhalter aus dem Ereignisprotokoll: {lastbsod}, {unexpectedshutdowns[:Zeitraum]},
/// {eventcount:Protokoll,Stufe,Zeitraum}, {lastevent:Protokoll,ID}. Nur lesend, gefiltert wird ueber
/// XPath im Dienst (nicht hier), jede Abfrage mit Zeitlimit. Kein passendes Ereignis: leer bzw. 0;
/// kein Leserecht, unbekanntes Protokoll oder Zeitlimit: Ausnahme (ValueResolver macht daraus n/a).
/// </summary>
[SupportedOSPlatform("windows")]
internal static class EventLogTags
{
    /// <summary>Hoechstens so lange darf eine Abfrage dauern (wie bei WMI).</summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    /// <summary>Zeitraum ohne Angabe bei {unexpectedshutdowns}.</summary>
    public const string DefaultShutdownPeriod = "7d";

    private static readonly Regex PeriodPattern = new(@"^\s*(\d+)\s*([mhd])\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// Letzter Bluescreen: Event 1001 von "WER-SystemErrorReporting" (aeltere Windows: Quelle "BugCheck")
    /// im System-Protokoll. Ohne Eintrag leer.
    /// </summary>
    public static string LastBugCheck() =>
        Last("System", "*[System[(EventID=1001) and Provider[@Name='Microsoft-Windows-WER-SystemErrorReporting' or @Name='BugCheck']]]",
            record => ValueFormat.FormatDateTime(Local(record)));

    /// <summary>Unerwartete Abschaltungen: Kernel-Power 41 im Zeitraum (je Vorfall genau ein Eintrag).</summary>
    public static string UnexpectedShutdowns(string? period)
    {
        var span = ParsePeriod(string.IsNullOrWhiteSpace(period) ? DefaultShutdownPeriod : period);
        return Count("System", $"*[System[Provider[@Name='Microsoft-Windows-Kernel-Power'] and (EventID=41) and {Within(span)}]]").ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>{eventcount:Protokoll,Stufe,Zeitraum} - Stufe Critical/Error/Warning/Information/Verbose (auch deutsch) oder * fuer alle.</summary>
    public static string EventCount(string argument)
    {
        var parts = argument.Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length != 3 || parts[0].Length == 0)
        {
            throw new ArgumentException(L.T("eventcount braucht Protokoll,Stufe,Zeitraum", "eventcount needs log,level,period"));
        }
        var span = ParsePeriod(parts[2]);
        var level = ParseLevel(parts[1]);
        var levelFilter = level switch
        {
            null => "",
            // "Information" schreiben manche Quellen als Stufe 0 (LogAlways).
            4 => "(Level=4 or Level=0) and ",
            _ => $"(Level={level}) and "
        };
        return Count(parts[0], $"*[System[{levelFilter}{Within(span)}]]").ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// {lastevent:Protokoll,ID} - Zeitpunkt und Quelle des letzten Ereignisses mit dieser ID, bei
    /// Anwendungsabstuerzen (Application Error, 1000) mit dem Programmnamen. Ohne Eintrag leer.
    /// </summary>
    public static string LastEvent(string argument)
    {
        var parts = argument.Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length != 2 || parts[0].Length == 0 || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var id))
        {
            throw new ArgumentException(L.T("lastevent braucht Protokoll,ID", "lastevent needs log,ID"));
        }
        return Last(parts[0], $"*[System[(EventID={id})]]", record =>
        {
            var source = record.ProviderName ?? "";
            if (id == 1000 && string.Equals(source, "Application Error", StringComparison.OrdinalIgnoreCase)
                && record.Properties.Count > 0 && record.Properties[0].Value?.ToString() is { Length: > 0 } program)
            {
                source += ": " + program;
            }
            var when = ValueFormat.FormatDateTime(Local(record));
            return source.Length > 0 ? $"{when} ({source})" : when;
        });
    }

    /// <summary>"30m", "24h", "7d" (hoechstens ein Jahr).</summary>
    public static TimeSpan ParsePeriod(string text)
    {
        var match = PeriodPattern.Match(text);
        if (!match.Success)
        {
            throw new ArgumentException(L.T($"Zeitraum '{text}' nicht lesbar (z. B. 30m, 24h, 7d)", $"Cannot read period '{text}' (e.g. 30m, 24h, 7d)"));
        }
        var amount = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        var span = char.ToLowerInvariant(match.Groups[2].Value[0]) switch
        {
            'm' => TimeSpan.FromMinutes(amount),
            'h' => TimeSpan.FromHours(amount),
            _ => TimeSpan.FromDays(amount)
        };
        return span > TimeSpan.FromDays(366) ? TimeSpan.FromDays(366) : span;
    }

    private static int? ParseLevel(string text) => text.Trim().ToLowerInvariant() switch
    {
        "*" or "all" or "alle" or "" => null,
        "critical" or "kritisch" or "1" => 1,
        "error" or "fehler" or "2" => 2,
        "warning" or "warnung" or "3" => 3,
        "information" or "info" or "informationen" or "4" => 4,
        "verbose" or "ausführlich" or "ausfuehrlich" or "5" => 5,
        _ => throw new ArgumentException(L.T($"Stufe '{text}' unbekannt (Critical, Error, Warning, Information, Verbose, *)", $"Unknown level '{text}' (Critical, Error, Warning, Information, Verbose, *)"))
    };

    private static string Within(TimeSpan span) => $"TimeCreated[timediff(@SystemTime) <= {(long)span.TotalMilliseconds}]";

    private static DateTime Local(EventRecord record) => record.TimeCreated ?? DateTime.MinValue;

    private static int Count(string log, string xpath) => WithTimeout(() =>
    {
        using var reader = new EventLogReader(new EventLogQuery(log, PathType.LogName, xpath));
        var count = 0;
        for (var record = reader.ReadEvent(); record != null; record = reader.ReadEvent())
        {
            record.Dispose();
            count++;
        }
        return count;
    });

    private static string Last(string log, string xpath, Func<EventRecord, string> format) => WithTimeout(() =>
    {
        using var reader = new EventLogReader(new EventLogQuery(log, PathType.LogName, xpath) { ReverseDirection = true });
        using var record = reader.ReadEvent();
        return record == null ? "" : format(record);
    });

    /// <summary>
    /// Fuehrt die Abfrage mit Zeitlimit aus. Ein haengender Ereignisprotokoll-Dienst blockiert so nicht den
    /// Lauf; die Abfrage laeuft dann im Hintergrund zu Ende und wird verworfen.
    /// </summary>
    private static T WithTimeout<T>(Func<T> query)
    {
        var format = ValueFormat.Current; // gilt je Thread - fuer den Hintergrund mitnehmen
        var task = Task.Run(() =>
        {
            ValueFormat.Current = format;
            return query();
        });
        if (!task.Wait(Timeout))
        {
            throw new TimeoutException(L.T("Ereignisprotokoll: Zeitlimit überschritten", "Event log: timeout exceeded"));
        }
        return task.Result;
    }
}
