using System.Text.Json;

namespace BgInfoReloaded;

/// <summary>
/// Terminalserver-Modus: Werte, die fuer den ganzen Rechner gelten (WMI, Ereignisprotokoll, HKLM, Netzwerk),
/// ermittelt der Dienst einmal je Durchlauf und legt sie unter %ProgramData%\BGInfo-Reloaded\machine-values.json
/// ab; die Laeufe in den Sitzungen lesen sie dort, statt jede Abfrage selbst zu stellen. Werte von Benutzer und
/// Sitzung (Benutzername, Client, Aufloesung, HKCU, Umgebung) werden nie abgelegt.
/// Abgelegt wird je Datums-/Zahlenformat (der Text eines Werts haengt davon ab). Fehlt ein Wert, ermittelt die
/// Sitzung ihn selbst.
/// </summary>
public sealed class MachineValues
{
    /// <summary>Der Speicher dieses Prozesses: null = alles live (normaler Betrieb, Editor).</summary>
    public static MachineValues? Current { get; set; }

    public static string FilePath => Path.Combine(TerminalServer.ServiceDirectory, "machine-values.json");

    /// <summary>
    /// Die Datei gilt nur, wenn sie SYSTEM oder den Administratoren gehoert - unter %ProgramData% darf jeder Benutzer
    /// Dateien anlegen und koennte sonst anderen Sitzungen falsche Werte unterschieben.
    /// </summary>
    private static bool IsTrustedOwner(string path)
    {
#if DEBUG
        // Nur im Debug-Build zum Testen ohne Dienst (siehe AGENTS.md).
        if (Environment.GetEnvironmentVariable("BGINFORELOADED_TEST_ANY_OWNER") == "1")
        {
            return true;
        }
#endif
        try
        {
            var owner = new FileInfo(path).GetAccessControl().GetOwner(typeof(System.Security.Principal.SecurityIdentifier))?.Value;
            return owner is "S-1-5-18" or "S-1-5-32-544";
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Hoechstens so alt darf die Datei sein, damit eine Sitzung sie nimmt.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromHours(1);

    /// <summary>Eingebaute Platzhalter, die fuer alle Sitzungen gleich sind (und meist WMI kosten).</summary>
    private static readonly HashSet<string> MachineBuiltIns = new(StringComparer.OrdinalIgnoreCase)
    {
        "fqdn", "machinedomain", "systemtype", "ipv4", "ipv6", "subnet", "mac", "gateway", "dns", "dhcp", "nic",
        "netspeed", "nettype", "os", "osversion", "displayversion", "build", "arch", "boot", "cpu", "ram", "ramspeed",
        "bios", "serial", "manufacturer", "model", "allips", "adsite", "ou", "language", "installdate", "lastupdate",
        "lastupdatedays", "lastbsod", "unexpectedshutdowns", "pendingreboot", "secureboot", "antivirus", "virtual",
        "chassis", "assettag", "uuid", "biosdate", "gpu", "disk", "battery",
        // seit 2.34.0 (Benutzerwerte wie proxy und pwdexpires/pwddays bewusst nicht)
        "bitlocker", "tpm", "defender", "defendersig", "activation", "joinstate", "mdm", "wifi", "wifisignal", "vpn",
        "certexpiry", "certdays"
    };

    private static readonly string[] MachinePrefixes =
    {
        "wmi:", "eventcount:", "lastevent:", "unexpectedshutdowns:", @"reg:HKLM\", @"reg:HKEY_LOCAL_MACHINE\",
        "certexpiry:", "certdays:"
    };

    /// <summary>Gilt der Platzhalter (ohne Klammern, ohne Kuerzung) fuer den ganzen Rechner?</summary>
    public static bool IsMachineToken(string token)
    {
        token = token.Trim();
        return MachineBuiltIns.Contains(token)
            || MachinePrefixes.Any(prefix => token.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
    }

    private readonly Dictionary<string, Dictionary<string, string?>> _values = new(StringComparer.Ordinal);
    private readonly object _lock = new();

    /// <summary>Dienst: nimmt auf, statt nachzuschlagen.</summary>
    public bool Recording { get; private init; }

    public DateTime Created { get; private init; } = DateTime.Now;

    public static MachineValues StartRecording() => new() { Recording = true };

    public bool TryGet(string formatKey, string token, out string? value)
    {
        value = null;
        if (Recording)
        {
            return false;
        }
        lock (_lock)
        {
            return _values.TryGetValue(formatKey, out var byToken) && byToken.TryGetValue(token.Trim(), out value);
        }
    }

    public void Record(string formatKey, string token, string? value)
    {
        if (!Recording)
        {
            return;
        }
        lock (_lock)
        {
            if (!_values.TryGetValue(formatKey, out var byToken))
            {
                _values[formatKey] = byToken = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            }
            byToken[token.Trim()] = value;
        }
    }

    public int Count
    {
        get
        {
            lock (_lock)
            {
                return _values.Values.Sum(byToken => byToken.Count);
            }
        }
    }

    /// <summary>Schreibt die aufgenommenen Werte (atomar ueber eine Zwischendatei). Wirft nicht.</summary>
    public bool TrySave()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            string json;
            lock (_lock)
            {
                json = JsonSerializer.Serialize(new Stored(DateTime.Now, GitHubUpdater.CurrentVersion.ToString(), _values));
            }
            // Zufaelliger Name: eine vorab angelegte Zwischendatei (fremder Besitzer) kann so nicht untergeschoben werden.
            var temp = $"{FilePath}.{Path.GetRandomFileName()}.tmp";
            File.WriteAllText(temp, json);
            File.Move(temp, FilePath, overwrite: true);
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine(L.T($"Warnung: Maschinenwerte konnten nicht abgelegt werden ({FilePath}): {ex.Message}", $"Warning: machine values could not be stored ({FilePath}): {ex.Message}"));
            return false;
        }
    }

    /// <summary>Die abgelegten Werte, wenn sie juenger als <see cref="MaxAge"/> sind; sonst null (dann alles live).</summary>
    public static MachineValues? TryLoad()
    {
        try
        {
            var info = new FileInfo(FilePath);
            if (!info.Exists)
            {
                return null;
            }
            if (!IsTrustedOwner(FilePath))
            {
                Console.WriteLine(L.T($"Warnung: {FilePath} gehört weder SYSTEM noch den Administratoren - wird nicht verwendet.", $"Warning: {FilePath} is owned neither by SYSTEM nor by the Administrators - not used."));
                return null;
            }
            var stored = JsonSerializer.Deserialize<Stored>(File.ReadAllText(FilePath));
            if (stored?.Values == null || DateTime.Now - stored.Created > MaxAge || stored.Created > DateTime.Now.AddMinutes(5))
            {
                return null;
            }
            var result = new MachineValues { Created = stored.Created };
            foreach (var (formatKey, byToken) in stored.Values)
            {
                result._values[formatKey] = new Dictionary<string, string?>(byToken, StringComparer.OrdinalIgnoreCase);
            }
            return result;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Alter der Datei, oder null, wenn es keine (lesbare) gibt.</summary>
    public static TimeSpan? FileAge()
    {
        try
        {
            return File.Exists(FilePath) ? DateTime.Now - File.GetLastWriteTime(FilePath) : null;
        }
        catch
        {
            return null;
        }
    }

    private sealed record Stored(DateTime Created, string Version, Dictionary<string, Dictionary<string, string?>> Values);
}
