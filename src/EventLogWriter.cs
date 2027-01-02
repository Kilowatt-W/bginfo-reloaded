using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace BgInfoReloaded;

/// <summary>
/// Schreibt ins Windows-Ereignisprotokoll (Anwendung, Quelle "BGInfo-Reloaded", seit 2.34.0). Geschrieben wird
/// ueber RegisterEventSource/ReportEvent: das geht auch ohne Adminrechte und ohne eingetragene Quelle (dann zeigt die
/// Ereignisanzeige den Text mit dem Hinweis "Beschreibung nicht gefunden"). Sauber angezeigt wird er, wenn die Quelle
/// eingetragen ist (<see cref="Register"/>, als Administrator) - mit der EventLogMessages.dll von .NET Framework 4,
/// die in jedem Windows steckt und fuer jede ID nur "%1" ausgibt. Wirft nie.
/// </summary>
[SupportedOSPlatform("windows")]
public static class EventLogWriter
{
    public const string Source = "BGInfo-Reloaded";

    /// <summary>IDs: 1 Lauf ohne Befund, 2 Warnungen, 3 Fehler, 10 Update eingespielt.</summary>
    public const int RunOk = 1, RunWarnings = 2, RunFailed = 3, Updated = 10;

    private const string SourceKey = @"SYSTEM\CurrentControlSet\Services\EventLog\Application\" + Source;
    private const string MessageFile = @"%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\EventLogMessages.dll";

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr RegisterEventSource(string? server, string source);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool DeregisterEventSource(IntPtr handle);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool ReportEvent(IntPtr handle, ushort type, ushort category, uint eventId, IntPtr userSid,
        ushort stringCount, uint dataSize, string[] strings, IntPtr data);

    private const ushort TypeError = 1, TypeWarning = 2, TypeInformation = 4;

    public static void Write(EventLogLevel level, int id, string text)
    {
        try
        {
            var handle = RegisterEventSource(null, Source);
            if (handle == IntPtr.Zero)
            {
                return;
            }
            try
            {
                var type = level switch { EventLogLevel.Error => TypeError, EventLogLevel.Warning => TypeWarning, _ => TypeInformation };
                // Ein Eintrag darf hoechstens 31839 Zeichen haben.
                var message = text.Length > 30000 ? text[..30000] + "…" : text;
                ReportEvent(handle, type, 0, (uint)id, IntPtr.Zero, 1, 0, new[] { message }, IntPtr.Zero);
            }
            finally
            {
                DeregisterEventSource(handle);
            }
        }
        catch
        {
            // Protokollieren ist Komfort - nie den Lauf stoeren.
        }
    }

    public static bool IsRegistered()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(SourceKey);
            return key != null;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Quelle eintragen (Administrator). Gibt eine Meldung zurueck; wirft bei fehlenden Rechten.</summary>
    public static string Register()
    {
        using var key = Registry.LocalMachine.CreateSubKey(SourceKey, writable: true)
            ?? throw new UnauthorizedAccessException(SourceKey);
        key.SetValue("EventMessageFile", MessageFile, RegistryValueKind.ExpandString);
        key.SetValue("TypesSupported", 7, RegistryValueKind.DWord);
        return L.T($"Ereignisquelle „{Source}“ im Protokoll „Anwendung“ eingetragen.", $"Event source \"{Source}\" registered in the \"Application\" log.");
    }

    /// <summary>Quelle wieder austragen (Administrator); die Eintraege im Protokoll bleiben.</summary>
    public static string Unregister()
    {
        Registry.LocalMachine.DeleteSubKeyTree(SourceKey, throwOnMissingSubKey: false);
        return L.T($"Ereignisquelle „{Source}“ ausgetragen (vorhandene Einträge bleiben).", $"Event source \"{Source}\" removed (existing entries remain).");
    }
}
