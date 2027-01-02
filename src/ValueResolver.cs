using System.Management;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace BgInfoReloaded;

/// <summary>
/// Ersetzt {platzhalter} in den Label-/Value-Texten der Konfiguration. Neben den eingebauten Namen
/// ({hostname}, {cpu}, ...) gibt es generische Quellen, ueber die sich das Panel ohne Neubau erweitern
/// laesst: {env:NAME}, {reg:HKLM\Pfad\Wertname}, {wmi:Klasse.Eigenschaft [where ...]} bzw.
/// {wmi:SELECT ...}, {file:Pfad}, {filever:Pfad}, {filetime:Pfad}, {now:Format}. Wie im Rest der App gilt: eine fehlgeschlagene Abfrage ergibt "n/a", keinen Absturz.
/// Unbekannte Platzhalter bleiben woertlich stehen, damit Tippfehler auf dem Wallpaper auffallen.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class ValueResolver
{
    public const string NotAvailable = "n/a";

    private static readonly Regex TokenPattern = new(@"\{([^{}]+)\}", RegexOptions.Compiled);

    private readonly Dictionary<string, string?> _cache = new(StringComparer.OrdinalIgnoreCase);

    // Eigene, benannte Platzhalter aus "fields" der Konfiguration.
    private readonly Dictionary<string, string> _fields = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _resolving = new(StringComparer.OrdinalIgnoreCase);

    private readonly string? _configVersion;

    // {name,20} kuerzt auf 20 Zeichen, {name,20...} mit Auslassungszeichen, {name,-8} behaelt die letzten 8.
    private static readonly Regex CutPattern = new(@",\s*(-?\d+)\s*(\.\.\.|…)?$", RegexOptions.Compiled);

    /// <summary>Mit den eigenen Feldern und der Version der Konfiguration, fuer die aufgeloest wird.</summary>
    public ValueResolver(AppConfig config) : this(config, config.Format)
    {
    }

    /// <summary>Wie <see cref="ValueResolver(AppConfig)"/>, aber mit eigenem Datums- und Zahlenformat (Inventar-Bericht: neutral).</summary>
    public ValueResolver(AppConfig config, FormatConfig format) : this(config.Fields, config.Version, format)
    {
        _profileName = config.ActiveProfile;
        _http = config.Http;
    }

    /// <summary>Einstellungen fuer {http:...} und die Antworten dieses Laufs (je Adresse einmal abrufen).</summary>
    private readonly HttpConfig? _http;
    private readonly Dictionary<string, string?> _httpBodies = new(StringComparer.Ordinal);

    /// <summary>Das Profil, aus dem die Konfiguration stammt - null = Standardprofil.</summary>
    private readonly string? _profileName;

    public const string StandardProfileName = "Standardprofil";

    /// <summary>Englischer Name des Standardprofils - in der Konfiguration gleichwertig zu <see cref="StandardProfileName"/>.</summary>
    public const string StandardProfileNameEnglish = "Default profile";

    /// <summary>Name des Standardprofils in der aktuellen Sprache (Wert von {profile}).</summary>
    public static string StandardProfileCaption => L.T(StandardProfileName, StandardProfileNameEnglish);

    /// <summary>Meint der Name das Standardprofil? "Standardprofil" und "Default profile" gelten beide (seit 2.32.0).</summary>
    public static bool IsStandardProfile(string? name) =>
        name?.Trim() is { } trimmed
        && (trimmed.Equals(StandardProfileName, StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals(StandardProfileNameEnglish, StringComparison.OrdinalIgnoreCase));

    // Datums- und Zahlenformat dieser Konfiguration; gilt auf dem Thread, auf dem aufgeloest wird.
    private readonly FormatConfig _format;

    public ValueResolver(IEnumerable<KeyValuePair<string, string>>? fields = null, string? configVersion = null, FormatConfig? format = null)
    {
        _format = format ?? new FormatConfig();
        ValueFormat.Current = _format;
        _configVersion = configVersion;
        foreach (var (name, definition) in fields ?? Enumerable.Empty<KeyValuePair<string, string>>())
        {
            _fields[name.Trim().Trim('{', '}')] = definition;
        }
    }

    /// <summary>Ein eingebauter Platzhalter; die Beschreibung steht in beiden Sprachen, <see cref="Description"/> liefert die aktuelle.</summary>
    public sealed record BuiltIn(string Name, string GermanDescription, string EnglishDescription, Func<string> Read)
    {
        public string Description => L.T(GermanDescription, EnglishDescription);
    }

    /// <summary>Platzhalter, die nur in "drives"-Zeilen gelten (ersetzt von SystemInfoCollector.FormatDrive).</summary>
    public static IReadOnlyList<(string Tag, string Description)> DriveTags => new[]
    {
        ("{drive}", L.T("Laufwerksbuchstabe", "Drive letter")),
        ("{volume}", L.T("Datenträgername", "Volume label")),
        ("{used}", L.T("Belegt in GB", "Used in GB")),
        ("{total}", L.T("Größe in GB", "Size in GB")),
        ("{free}", L.T("Frei in GB", "Free in GB")),
        ("{percent}", L.T("Belegt in Prozent", "Used in percent"))
    };

    /// <summary>
    /// Die generischen Quellen als Muster - fuer --list-tags und die Platzhalter-Liste der
    /// Beispielkonfiguration. Kommt in <see cref="ResolveUncached"/> eine Quelle dazu, hier ergaenzen.
    /// </summary>
    public static IReadOnlyList<(string Tag, string Description)> GenericTags => new[]
    {
        ("{env:NAME}", L.T("Umgebungsvariable", "Environment variable")),
        ("{reg:HIVE\\Pfad\\Wertname}", L.T("Registry-Wert", "Registry value")),
        ("{wmi:Klasse.Eigenschaft}", L.T("WMI-Eigenschaft", "WMI property")),
        ("{wmi:Klasse.Eigenschaft where Bedingung}", L.T("WMI mit Filter", "WMI with filter")),
        ("{wmi:SELECT Eigenschaft FROM Klasse ...}", L.T("Ganze WQL-Abfrage (wie in BGInfo)", "Full WQL query (as in BGInfo)")),
        ("{file:Pfad}", L.T("Erste nicht-leere Zeile einer Datei", "First non-empty line of a file")),
        ("{filever:Pfad}", L.T("Dateiversion", "File version")),
        ("{filetime:Pfad}", L.T("Änderungsdatum einer Datei", "Last modified date of a file")),
        ("{name,20}  {name,20...}  {name,-8}", L.T("Kürzen: Anfang, mit …, bzw. Ende behalten", "Truncate: keep the start, with …, or keep the end")),
        ("{now:Format}", L.T("Datum/Uhrzeit mit eigenem Format", "Date/time with a custom format")),
        ("{uptime:Format}", L.T("Laufzeit mit eigenem Format", "Uptime with a custom format")),
        ("{unexpectedshutdowns:30d}", L.T("Unerwartete Abschaltungen (Kernel-Power 41) im Zeitraum: 30m, 24h, 7d", "Unexpected shutdowns (Kernel-Power 41) in the period: 30m, 24h, 7d")),
        ("{eventcount:System,Error,24h}", L.T("Anzahl Ereignisse je Protokoll, Stufe (Critical, Error, Warning, Information, *) und Zeitraum", "Number of events by log, level (Critical, Error, Warning, Information, *) and period")),
        ("{lastevent:Application,1000}", L.T("Zeitpunkt und Quelle des letzten Ereignisses mit dieser ID (leer, wenn keins)", "Time and source of the last event with this ID (empty if none)")),
        ("{certexpiry:Filter}", L.T("Ablauf eines Rechnerzertifikats, dessen Antragsteller, Aussteller, Anzeigename oder Vorlage den Text enthält", "Expiry of a computer certificate whose subject, issuer, friendly name or template contains the text")),
        ("{certdays:Filter}", L.T("Tage bis zum Ablauf dieses Rechnerzertifikats", "Days until this computer certificate expires")),
        ("{http:https://server/api?pc={hostname}|$.owner}", L.T("Wert aus einer HTTP-Antwort (JSON-Pfad nach |, ohne | die erste Zeile)", "Value from an HTTP response (JSON path after |, without | the first line)"))
    };

    /// <summary>
    /// Einzige Quelle fuer die eingebauten Platzhalter - sowohl die Aufloesung als auch --list-tags
    /// lesen aus dieser Liste. Neue Werte hier ergaenzen.
    /// </summary>
    public static IReadOnlyList<BuiltIn> BuiltIns { get; } = new BuiltIn[]
    {
        new("hostname", "Rechnername", "Computer name", () => Environment.MachineName),
        new("fqdn", "Voll qualifizierter Rechnername", "Fully qualified computer name", GetFqdn),
        new("user", "Angemeldeter Benutzer mit Domäne", "Logged-on user with domain", () => $"{Environment.UserDomainName}\\{Environment.UserName}"),
        new("username", "Benutzername", "User name", () => Environment.UserName),
        new("domain", "Domäne des Benutzers", "Domain of the user", () => Environment.UserDomainName),
        new("machinedomain", "Domäne bzw. Arbeitsgruppe des Rechners", "Domain or workgroup of the computer", () => ReadWmi("Win32_ComputerSystem", "Domain", null)),
        new("logonserver", "Anmeldeserver", "Logon server", () => Environment.GetEnvironmentVariable("LOGONSERVER")?.TrimStart('\\') is { Length: > 0 } server ? server : NotAvailable),
        new("systemtype", "Rolle des Rechners (Workstation, Server, Domänencontroller)", "Role of the computer (Workstation, Server, Domain controller)", GetSystemType),
        new("ipv4", "Erste IPv4-Adresse eines aktiven Adapters", "First IPv4 address of an active adapter", () => GetPrimaryAddress(AddressFamily.InterNetwork)),
        new("ipv6", "Erste IPv6-Adresse eines aktiven Adapters", "First IPv6 address of an active adapter", () => GetPrimaryAddress(AddressFamily.InterNetworkV6)),
        new("subnet", "Subnetzmaske zur IPv4-Adresse", "Subnet mask of the IPv4 address", GetSubnetMask),
        new("mac", "MAC-Adresse des aktiven Adapters", "MAC address of the active adapter", GetMacAddress),
        new("gateway", "Standardgateway", "Default gateway", GetGateway),
        new("dns", "DNS-Server", "DNS servers", GetDnsServers),
        new("dhcp", "DHCP-Server", "DHCP server", GetDhcpServer),
        new("nic", "Name des aktiven Netzwerkadapters", "Name of the active network adapter", () => PrimaryAdapter()?.Description ?? NotAvailable),
        new("netspeed", "Geschwindigkeit des aktiven Netzwerkadapters", "Speed of the active network adapter", GetNetworkSpeed),
        new("nettype", "Art des aktiven Netzwerkadapters", "Type of the active network adapter", GetNetworkType),
        new("os", "Windows-Edition", "Windows edition", () => ReadWmi("Win32_OperatingSystem", "Caption", null)),
        new("osversion", "Windows-Versionsnummer", "Windows version number", () => ReadWmi("Win32_OperatingSystem", "Version", null)),
        new("displayversion", "Windows-Release (z.B. 24H2)", "Windows release (e.g. 24H2)", () => ReadRegistry(@"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\DisplayVersion")),
        new("build", "Windows-Buildnummer", "Windows build number", () => ReadWmi("Win32_OperatingSystem", "BuildNumber", null)),
        new("arch", "Architektur des Betriebssystems", "Operating system architecture", () => ReadWmi("Win32_OperatingSystem", "OSArchitecture", null)),
        new("boot", "Letzter Systemstart", "Last system start", () => ReadWmi("Win32_OperatingSystem", "LastBootUpTime", null)),
        new("uptime", "Laufzeit seit dem letzten Start", "Uptime since the last start", GetUptime),
        new("timezone", "Zeitzone", "Time zone", () => TimeZoneInfo.Local.DisplayName),
        new("cpu", "Prozessor", "Processor", () => ReadWmi("Win32_Processor", "Name", null)),
        new("cores", "Logische Prozessorkerne", "Logical processor cores", () => Environment.ProcessorCount.ToString()),
        new("ram", "Arbeitsspeicher", "Memory", GetTotalRam),
        new("ramfree", "Freier Arbeitsspeicher", "Free memory", GetFreeRam),
        new("ramspeed", "Takt des Arbeitsspeichers", "Memory speed", () => WithUnit(ReadWmi("Win32_PhysicalMemory", "Speed", null), "MHz")),
        new("bios", "BIOS-Version", "BIOS version", () => ReadWmi("Win32_BIOS", "SMBIOSBIOSVersion", null)),
        new("serial", "Seriennummer des Geräts", "Serial number of the device", () => ReadWmi("Win32_BIOS", "SerialNumber", null)),
        new("manufacturer", "Hersteller", "Manufacturer", () => ReadWmi("Win32_ComputerSystem", "Manufacturer", null)),
        new("model", "Modell", "Model", () => ReadWmi("Win32_ComputerSystem", "Model", null)),
        new("resolution", "Auflösung des primären Monitors", "Resolution of the primary monitor", () => { var (w, h) = WallpaperInterop.GetPrimaryScreenResolution(); return $"{w} x {h}"; }),
        new("scaling", "Windows-Skalierung des primären Monitors", "Windows scaling of the primary monitor", () => $"{WallpaperInterop.GetPrimaryScreenDpi() * 100 / 96} %"),
        new("allips", "Alle IPv4-Adressen der aktiven Adapter", "All IPv4 addresses of the active adapters", GetAllAddresses),
        new("adsite", "Active-Directory-Standort des Rechners", "Active Directory site of the computer", () => ReadRegistry(@"HKLM\SYSTEM\CurrentControlSet\Services\Netlogon\Parameters\DynamicSiteName")),
        new("ou", "Organisationseinheit des Rechners im Active Directory", "Organizational unit of the computer in Active Directory", GetOrganizationalUnit),
        new("session", "Art der Sitzung (Konsole oder RDP)", "Session type (Konsole or RDP)", GetSessionType),
        new("rdpclient", "Name des Rechners, von dem die RDP-Sitzung kommt", "Name of the computer the RDP session comes from", () => Environment.GetEnvironmentVariable("CLIENTNAME") is { Length: > 0 } client ? client : NotAvailable),
        new("language", "Anzeigesprache von Windows", "Windows display language", () => ReadWmi("Win32_OperatingSystem", "MUILanguages", null)),
        new("installdate", "Installationsdatum von Windows", "Windows installation date", () => ReadWmi("Win32_OperatingSystem", "InstallDate", null)),
        new("lastupdate", "Zuletzt installiertes Windows-Update", "Most recently installed Windows update", GetLastUpdate),
        new("lastupdatedays", "Tage seit dem zuletzt installierten Update (Zahl, z. B. für colorWhen)", "Days since the most recently installed update (number, e.g. for colorWhen)", GetLastUpdateDays),
        new("lastbsod", "Letzter Bluescreen laut Ereignisprotokoll (leer, wenn keiner)", "Last blue screen according to the event log (empty if none)", EventLogTags.LastBugCheck),
        new("unexpectedshutdowns", "Unerwartete Abschaltungen der letzten 7 Tage (Kernel-Power 41)", "Unexpected shutdowns in the last 7 days (Kernel-Power 41)", () => EventLogTags.UnexpectedShutdowns(null)),
        new("pendingreboot","Steht ein Neustart aus (Updates, Komponentenwartung)?", "Is a restart pending (updates, component servicing)?", GetPendingReboot),
        new("secureboot", "Secure Boot", "Secure Boot", GetSecureBoot),
        new("antivirus", "Registrierter Virenschutz (nur Client-Windows)", "Registered antivirus (client Windows only)", GetAntivirus),
        new("bitlocker", "BitLocker-Schutz des Systemlaufwerks (true/false, Verschlüsselung, Entschlüsselung, Angehalten)", "BitLocker protection of the system drive (true/false, Encrypting, Decrypting, Suspended)", DeviceTags.BitLocker),
        new("tpm", "Version des TPM (2.0, 1.2), ohne TPM false", "TPM version (2.0, 1.2), false without a TPM", DeviceTags.Tpm),
        new("defender", "Echtzeitschutz von Microsoft Defender aktiv?", "Microsoft Defender real-time protection active?", DeviceTags.Defender),
        new("defendersig", "Alter der Defender-Virensignaturen in Tagen (Zahl, z. B. für colorWhen)", "Age of the Defender virus signatures in days (number, e.g. for colorWhen)", DeviceTags.DefenderSignatureAge),
        new("activation", "Windows aktiviert? (true/false, Kulanzzeit)", "Windows activated? (true/false, Grace)", DeviceTags.Activation),
        new("joinstate", "Mitgliedschaft des Rechners: Domäne, Entra, Hybrid oder Arbeitsgruppe", "Membership of the computer: Domain, Entra, Hybrid or Workgroup", DeviceTags.JoinState),
        new("mdm", "In einer MDM-Verwaltung (z. B. Intune) registriert?", "Enrolled in an MDM (e.g. Intune)?", DeviceTags.Mdm),
        new("wifi", "Name (SSID) des verbundenen WLANs, leer ohne WLAN", "Name (SSID) of the connected Wi-Fi, empty without Wi-Fi", DeviceTags.Wifi),
        new("wifisignal", "Signalqualität des WLANs in Prozent, leer ohne WLAN", "Wi-Fi signal quality in percent, empty without Wi-Fi", DeviceTags.WifiSignal),
        new("vpn", "Aktive VPN-Verbindung, leer ohne VPN", "Active VPN connection, empty without VPN", DeviceTags.Vpn),
        new("proxy", "Proxy des Benutzers (PAC-Adresse oder Server), leer ohne Proxy", "Proxy of the user (PAC address or server), empty without proxy", DeviceTags.Proxy),
        new("pwdexpires", "Ablauf des Kennworts des Domänenbenutzers (Datum oder nie)", "Expiry of the domain user's password (date or never)", DeviceTags.PasswordExpires),
        new("pwddays", "Tage bis zum Ablauf des Kennworts (Zahl oder nie, z. B. für colorWhen)", "Days until the password expires (number or never, e.g. for colorWhen)", DeviceTags.PasswordDays),
        new("certexpiry", "Ablauf des Rechnerzertifikats (Clientauthentifizierung), leer ohne", "Expiry of the computer certificate (client authentication), empty without", () => DeviceTags.CertificateExpiry(null)),
        new("certdays", "Tage bis zum Ablauf des Rechnerzertifikats (Zahl)", "Days until the computer certificate expires (number)", () => DeviceTags.CertificateDays(null)),
        new("virtual", "Virtuelle Maschine?", "Virtual machine?", GetVirtualization),
        new("chassis", "Bauform (Desktop, Notebook, Server ...)", "Chassis type (Desktop, Notebook, Server ...)", GetChassis),
        new("assettag", "Asset-Tag aus dem BIOS", "Asset tag from the BIOS", () => ReadWmi("Win32_SystemEnclosure", "SMBIOSAssetTag", null)),
        new("uuid", "UUID des Geräts", "UUID of the device", () => ReadWmi("Win32_ComputerSystemProduct", "UUID", null)),
        new("biosdate", "Datum des BIOS", "BIOS date", () => ValueFormat.AsDateOnly(() => ReadWmi("Win32_BIOS", "ReleaseDate", null))),
        new("gpu", "Grafikkarte", "Graphics card", GetGraphicsAdapters),
        new("disk", "Physische Datenträger mit Größe", "Physical disks with size", GetDisks),
        new("rampercent", "Belegter Arbeitsspeicher in Prozent", "Used memory in percent", GetRamPercent),
        new("battery", "Ladestand des Akkus", "Battery charge level", () => WithUnit(ReadWmi("Win32_Battery", "EstimatedChargeRemaining", null), "%")),
        new("monitors", "Anzahl und Auflösung aller Monitore", "Number and resolution of all monitors", () => { var all = WallpaperInterop.GetMonitors(); return $"{all.Count}: {string.Join(", ", all.Select(m => $"{m.Width} x {m.Height}"))}"; }),
        new("monitorcount", "Anzahl der Monitore (Zahl, z. B. für monitors.layouts)", "Number of monitors (number, e.g. for monitors.layouts)", () => WallpaperInterop.GetMonitors().Count.ToString()),
        new("externalmonitors", "Anzahl der Monitore, die nicht eingebaut sind (Notebook angedockt: > 0)", "Number of monitors that are not built in (docked notebook: > 0)", () => WallpaperInterop.CountExternalMonitors().ToString()),
        new("now", "Aktuelles Datum und Uhrzeit", "Current date and time", () => ValueFormat.FormatDateTime(DateTime.Now)),
        new("appversion", "Version von BGInfo-Reloaded", "Version of BGInfo-Reloaded", () => GitHubUpdater.CurrentVersion.ToString()),
        // Den Wert liefert ResolveUncached aus der Konfiguration; hier steht nur der Rueckfall ohne Angabe.
        new("configversion", "Version der Konfigurationsdatei (\"version\")", "Version of the configuration file (\"version\")", () => NotAvailable),
        // Wie configversion: den Namen liefert ResolveUncached aus der Konfiguration.
        new("profile", "Profil, das auf diesem Rechner gilt (sonst \"Standardprofil\")", "Profile that applies on this computer (otherwise \"Default profile\")", () => StandardProfileCaption)
    };

    public string Expand(string? template) => Expand(template, null);

    /// <summary>
    /// Wie <see cref="Expand(string?)"/>; <paramref name="encode"/> wird auf jeden eingesetzten Wert
    /// angewandt (z. B. URL-Kodierung), nicht auf den festen Text dazwischen.
    /// </summary>
    public string Expand(string? template, Func<string, string>? encode)
    {
        if (string.IsNullOrEmpty(template))
        {
            return "";
        }
        // Vor jedem Aufloesen: ein anderer Resolver kann auf diesem Thread inzwischen seine gesetzt haben.
        ValueFormat.Current = _format;
        if (template.Contains("{http:", StringComparison.OrdinalIgnoreCase))
        {
            return ExpandWithHttp(template, encode);
        }
        return ExpandSimple(template, encode);
    }

    private string ExpandSimple(string template, Func<string, string>? encode) =>
        TokenPattern.Replace(template, match =>
            Resolve(match.Groups[1].Value.Trim()) is { } value ? encode?.Invoke(value) ?? value : match.Value);

    /// <summary>
    /// {http:...} darf selbst Platzhalter enthalten ({http:https://srv/api?pc={hostname}|$.owner}) - die
    /// werden zuerst URL-kodiert eingesetzt, dann wird abgerufen. Das Ergebnis wird nicht noch einmal
    /// nach Platzhaltern durchsucht (eine Antwort darf geschweifte Klammern enthalten).
    /// </summary>
    private string ExpandWithHttp(string template, Func<string, string>? encode)
    {
        var result = new System.Text.StringBuilder();
        var position = 0;
        while (position < template.Length)
        {
            var start = template.IndexOf("{http:", position, StringComparison.OrdinalIgnoreCase);
            if (start < 0)
            {
                break;
            }
            // Passende schliessende Klammer suchen (innere Platzhalter mitzaehlen).
            var depth = 0;
            var end = -1;
            for (var i = start; i < template.Length; i++)
            {
                if (template[i] == '{')
                {
                    depth++;
                }
                else if (template[i] == '}' && --depth == 0)
                {
                    end = i;
                    break;
                }
            }
            if (end < 0)
            {
                break;
            }
            result.Append(ExpandSimple(template[position..start], encode));
            var inner = template[(start + "{http:".Length)..end];
            var (url, path) = HttpTags.Split(inner);
            // Ein angehaengtes Kuerzen ({http:...|$.a,20}) gehoert zum Pfad bzw. zur Adresse - abtrennen.
            var cutSuffix = "";
            var cutSource = path ?? url;
            if (CutPattern.Match(cutSource) is { Success: true } cut)
            {
                cutSuffix = cutSource[cut.Index..];
                if (path != null)
                {
                    path = path[..cut.Index];
                }
                else
                {
                    url = url[..cut.Index];
                }
            }
            var token = "http:" + ExpandSimple(url, UrlEncode) + (path != null ? "|" + path : "") + cutSuffix;
            var value = Resolve(token) ?? NotAvailable;
            result.Append(encode?.Invoke(value) ?? value);
            position = end + 1;
        }
        result.Append(ExpandSimple(template[position..], encode));
        return result.ToString();
    }

    /// <summary>URL-Kodierung eines eingesetzten Werts fuer "urlEncode" (Leerzeichen als %20).</summary>
    public static string UrlEncode(string value) => Uri.EscapeDataString(value);

    private string? Resolve(string token)
    {
        if (_cache.TryGetValue(token, out var cached))
        {
            return cached;
        }

        string? value;
        try
        {
            var cut = CutPattern.Match(token);
            // {lastevent:Application,1000} sieht aus wie Kuerzen ({name,20}) - die ID gehoert dort zum
            // Platzhalter. Gekuerzt wird erst mit einer weiteren Zahl: {lastevent:Application,1000,30}.
            if (cut.Success && token[..cut.Index].TrimStart().StartsWith("lastevent:", StringComparison.OrdinalIgnoreCase)
                && !token[..cut.Index].Contains(','))
            {
                cut = Match.Empty;
            }
            value = cut.Success && Resolve(token[..cut.Index].Trim()) is { } full
                ? Cut(full, int.Parse(cut.Groups[1].Value), cut.Groups[2].Success)
                : ResolveUncached(token);
        }
        catch
        {
            value = NotAvailable;
        }

        _cache[token] = value;
        return value;
    }

    /// <summary>Positive Laenge: Anfang behalten, negative: Ende behalten. "n/a" bleibt unangetastet.</summary>
    private static string Cut(string value, int length, bool ellipsis)
    {
        var keep = Math.Abs(length);
        if (value.Length <= keep || value == NotAvailable)
        {
            return value;
        }
        if (ellipsis && keep > 0)
        {
            keep--;
        }
        var mark = ellipsis ? "…" : "";
        return length >= 0 ? value[..keep].TrimEnd() + mark : mark + value[^keep..].TrimStart();
    }

    private string? ResolveUncached(string token)
    {
        if (token.Equals("configversion", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(_configVersion))
        {
            return _configVersion.Trim();
        }
        if (token.Equals("profile", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(_profileName))
        {
            return _profileName;
        }

        // Eigene Felder haben Vorrang vor eingebauten Namen. Innerhalb der eigenen Definition meint
        // derselbe Name wieder den eingebauten Wert ("ipv4": "{ipv4} /24") - das verhindert zugleich
        // Endlosschleifen bei Feldern, die sich gegenseitig benutzen.
        if (_fields.TryGetValue(token, out var definition) && _resolving.Add(token))
        {
            try
            {
                return Expand(definition);
            }
            finally
            {
                _resolving.Remove(token);
            }
        }

        // Terminalserver-Modus: Werte des Rechners aus dem Dienst (bzw. fuer ihn aufnehmen) - siehe MachineValues.
        if (MachineValues.Current is { } machine && MachineValues.IsMachineToken(token))
        {
            _formatKey ??= L.Code + System.Text.Json.JsonSerializer.Serialize(_format);
            if (machine.TryGet(_formatKey, token, out var stored))
            {
                return stored;
            }
            var value = ResolveSource(token);
            machine.Record(_formatKey, token, value);
            return value;
        }
        return ResolveSource(token);
    }

    /// <summary>Kennung des Formats fuer <see cref="MachineValues"/> (der Text eines Werts haengt davon ab).</summary>
    private string? _formatKey;

    /// <summary>Generische Quellen und eingebaute Platzhalter - ohne eigene Felder.</summary>
    private string? ResolveSource(string token)
    {
        var separator = token.IndexOf(':');
        if (separator > 0)
        {
            var argument = token[(separator + 1)..].Trim();
            switch (token[..separator].Trim().ToLowerInvariant())
            {
                case "env": return Environment.GetEnvironmentVariable(argument) ?? "";
                case "reg": return ReadRegistry(argument);
                case "wmi": return ReadWmiExpression(argument);
                // Pfade duerfen in Anfuehrungszeichen stehen ({file:"C:\Mit Leerzeichen\x.txt"}).
                case "file": return ReadFirstLine(Unquote(argument));
                case "filever": return System.Diagnostics.FileVersionInfo.GetVersionInfo(Environment.ExpandEnvironmentVariables(Unquote(argument))).FileVersion ?? NotAvailable;
                case "filetime": return ReadFileTime(Unquote(argument));
                case "now": return ValueFormat.FormatWith(DateTime.Now, argument);
                case "uptime": return FormatUptime(TimeSpan.FromMilliseconds(Environment.TickCount64), argument);
                case "unexpectedshutdowns": return EventLogTags.UnexpectedShutdowns(argument);
                case "eventcount": return EventLogTags.EventCount(argument);
                case "lastevent": return EventLogTags.LastEvent(argument);
                case "certexpiry": return DeviceTags.CertificateExpiry(Unquote(argument));
                case "certdays": return DeviceTags.CertificateDays(Unquote(argument));
                // Der Dienst nimmt nur Werte des Rechners auf - Abrufe macht jede Sitzung selbst.
                case "http": return MachineValues.Current is { Recording: true } ? "" : HttpTags.Read(argument, _http, _httpBodies);
                default: return null;
            }
        }

        return BuiltIns.FirstOrDefault(b => string.Equals(b.Name, token, StringComparison.OrdinalIgnoreCase))?.Read();
    }

    /// <summary>Hoechstens so lange wartet eine WMI-Abfrage auf das naechste Ergebnis.</summary>
    private static readonly TimeSpan WmiTimeout = TimeSpan.FromSeconds(15);

    /// <summary>
    /// WMI-Abfrage mit Zeitlimit; jedes Ergebnis wird nach Gebrauch freigegeben (auch bei vorzeitigem
    /// Abbruch der Schleife). Ohne Zeitlimit blockierte ein haengender WMI-Provider den ganzen Lauf - und
    /// ohne Freigeben sammeln sich in --watch und im Editor COM-Objekte an. Ein Zeitlimit endet mit einer
    /// ManagementException, die Aufrufer wie jeden anderen WMI-Fehler behandeln.
    /// </summary>
    internal static IEnumerable<ManagementBaseObject> QueryWmi(string wql, string scope = @"root\cimv2")
    {
        var options = new System.Management.EnumerationOptions { Timeout = WmiTimeout, ReturnImmediately = true, Rewindable = false };
        using var searcher = new ManagementObjectSearcher(scope, wql, options);
        using var results = searcher.Get();
        foreach (ManagementBaseObject obj in results)
        {
            using (obj)
            {
                yield return obj;
            }
        }
    }

    /// <summary>Alle Eigenschaften einer WMI-Klasse (erste Instanz) als fertige Platzhalter mit aktuellem Wert.</summary>
    public static List<(string Tag, string Value)> ListWmiClass(string className, string? where = null)
    {
        var result = new List<(string, string)>();
        var suffix = string.IsNullOrWhiteSpace(where) ? "" : $" where {where.Trim()}";
        foreach (var obj in QueryWmi($"SELECT * FROM {className}{suffix}"))
        {
            foreach (var property in obj.Properties.Cast<PropertyData>().OrderBy(p => p.Name))
            {
                result.Add(($"{{wmi:{className}.{property.Name}{suffix}}}", FormatWmiValue(property) ?? ""));
            }
            break;
        }
        return result;
    }

    /// <summary>
    /// Namen der WMI-Klassen in root\cimv2, die sich sinnvoll abfragen lassen (fuer die Auswahl im Editor).
    /// Ohne Leistungsindikatoren und ohne Win32_Product - dessen Abfrage stoesst eine Konsistenzpruefung
    /// aller installierten MSI-Pakete an.
    /// </summary>
    public static List<string> ListWmiClasses()
    {
        var result = new List<string>();
        foreach (var obj in QueryWmi("SELECT * FROM meta_class WHERE __CLASS LIKE 'Win32[_]%'"))
        {
            var name = obj["__CLASS"]?.ToString();
            if (name != null && !name.StartsWith("Win32_Perf", StringComparison.OrdinalIgnoreCase)
                && !name.StartsWith("Win32_Product", StringComparison.OrdinalIgnoreCase))
            {
                result.Add(name);
            }
        }
        result.Sort(StringComparer.OrdinalIgnoreCase);
        return result;
    }

    /// <summary>Alle Werte eines Registry-Schluessels als fertige Platzhalter mit aktuellem Wert.</summary>
    public static List<(string Tag, string Value)> ListRegistryKey(string keyPath)
    {
        keyPath = keyPath.TrimEnd('\\');
        var result = new List<(string, string)>();
        using var key = OpenRegistryKey(keyPath + "\\") ?? throw new InvalidOperationException(L.T($"Registry-Schluessel '{keyPath}' nicht gefunden.", $"Registry key '{keyPath}' not found."));
        foreach (var name in key.GetValueNames().Where(n => n.Length > 0).OrderBy(n => n))
        {
            result.Add(($"{{reg:{keyPath}\\{name}}}", FormatRegistryValue(key.GetValue(name))));
        }
        return result;
    }

    private static string GetUptime() => FormatUptime(TimeSpan.FromMilliseconds(Environment.TickCount64), null);

    /// <summary>
    /// Laufzeit als Text: ab einem Tag Tage und Stunden, darunter Stunden und Minuten. Die Woerter
    /// richten sich nach "format.culture" - deutsch "3 Tage 4 Std.", englisch "3 days 4 hours"; ohne
    /// Angabe (und fuer andere Sprachen) die sprachneutrale Kurzform "3 d 4 h". Mit eigenem Format
    /// ({uptime:d' Tage 'h' Std.'}) gilt dieses, in der Schreibweise von TimeSpan.
    /// </summary>
    public static string FormatUptime(TimeSpan uptime, string? format)
    {
        if (!string.IsNullOrWhiteSpace(format))
        {
            try
            {
                return uptime.ToString(format, ValueFormat.Culture);
            }
            catch (FormatException)
            {
                // ungueltiges Format - dann die Standardform
            }
        }

        var days = (int)uptime.TotalDays;
        var language = ValueFormat.ResolveCulture(ValueFormat.Current.Culture)?.TwoLetterISOLanguageName;
        switch (language)
        {
            case "de":
                return days >= 1
                    ? $"{days} {(days == 1 ? "Tag" : "Tage")} {uptime.Hours} Std."
                    : $"{uptime.Hours} Std. {uptime.Minutes} Min.";
            case "en":
                static string Unit(int count, string word) => $"{count} {word}{(count == 1 ? "" : "s")}";
                return days >= 1
                    ? $"{Unit(days, "day")} {Unit(uptime.Hours, "hour")}"
                    : $"{Unit(uptime.Hours, "hour")} {Unit(uptime.Minutes, "minute")}";
            default:
                return days >= 1 ? $"{days} d {uptime.Hours} h" : $"{uptime.Hours} h {uptime.Minutes} min";
        }
    }

    private static IEnumerable<NetworkInterface> ActiveAdapters() =>
        NetworkInterface.GetAllNetworkInterfaces().Where(nic =>
            nic.OperationalStatus == OperationalStatus.Up &&
            nic.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel));

    /// <summary>Der Adapter, dessen Adresse {ipv4} liefert; ohne IPv4-Adresse der erste aktive.</summary>
    private static NetworkInterface? PrimaryAdapter()
    {
        var adapters = ActiveAdapters().ToList();
        return adapters.FirstOrDefault(nic => nic.GetIPProperties().UnicastAddresses.Any(a => a.Address.AddressFamily == AddressFamily.InterNetwork))
            ?? adapters.FirstOrDefault();
    }

    private static string GetDhcpServer()
    {
        var server = PrimaryAdapter()?.GetIPProperties().DhcpServerAddresses.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
        return server?.ToString() ?? NotAvailable;
    }

    private static string GetNetworkSpeed()
    {
        var speed = PrimaryAdapter()?.Speed ?? -1;
        if (speed <= 0)
        {
            return NotAvailable;
        }
        return speed >= 1_000_000_000 ? $"{ValueFormat.FormatNumber(speed / 1_000_000_000.0)} Gbit/s" : $"{ValueFormat.FormatNumber(speed / 1_000_000.0)} Mbit/s";
    }

    private static string GetNetworkType() => PrimaryAdapter()?.NetworkInterfaceType switch
    {
        null => NotAvailable,
        NetworkInterfaceType.Wireless80211 => L.T("WLAN", "Wi-Fi"),
        NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet or NetworkInterfaceType.FastEthernetT or NetworkInterfaceType.FastEthernetFx => "Ethernet",
        { } other => other.ToString()
    };

    private static string GetSystemType() => ReadWmi("Win32_OperatingSystem", "ProductType", null) switch
    {
        "1" => "Workstation",
        "2" => L.T("Domänencontroller", "Domain controller"),
        "3" => "Server",
        _ => NotAvailable
    };

    private static string GetAllAddresses()
    {
        var addresses = ActiveAdapters()
            .SelectMany(nic => nic.GetIPProperties().UnicastAddresses)
            .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
            .Select(a => a.Address.ToString())
            .Distinct()
            .ToList();
        return addresses.Count > 0 ? string.Join(", ", addresses) : NotAvailable;
    }

    /// <summary>
    /// OU-Pfad von oben nach unten ("Berlin/Clients"), gelesen aus dem Distinguished Name, den die
    /// Gruppenrichtlinien-Verarbeitung in der Registry hinterlegt - ohne LDAP-Abfrage, funktioniert
    /// also auch ohne Verbindung zum Domaenencontroller.
    /// </summary>
    private static string GetOrganizationalUnit()
    {
        var dn = ReadRegistry(@"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Group Policy\State\Machine\Distinguished-Name");
        var units = Regex.Split(dn, @"(?<!\\),")
            .Where(part => part.TrimStart().StartsWith("OU=", StringComparison.OrdinalIgnoreCase))
            .Select(part => part.Trim()[3..].Replace("\\,", ","))
            .Reverse()
            .ToList();
        return units.Count > 0 ? string.Join("/", units) : NotAvailable;
    }

    private static string GetSessionType()
    {
        var name = Environment.GetEnvironmentVariable("SESSIONNAME");
        if (string.IsNullOrEmpty(name))
        {
            return NotAvailable;
        }
        return name.StartsWith("RDP", StringComparison.OrdinalIgnoreCase) ? "RDP"
            : name.Equals("Console", StringComparison.OrdinalIgnoreCase) ? L.T("Konsole", "Console")
            : name;
    }

    /// <summary>Juengster Eintrag aus Win32_QuickFixEngineering: "2026-09-12 (KB5031234)".</summary>
    private static string GetLastUpdate() =>
        FindLastUpdate() is { } found ? $"{ValueFormat.FormatDate(found.Date)} ({found.Id})" : NotAvailable;

    /// <summary>Tage seit dem zuletzt installierten Update - eine nackte Zahl, damit Bedingungen wie "{lastupdatedays} > 30" rechnen koennen.</summary>
    private static string GetLastUpdateDays() =>
        FindLastUpdate() is { } found ? Math.Max(0, (DateTime.Today - found.Date.Date).Days).ToString(System.Globalization.CultureInfo.InvariantCulture) : NotAvailable;

    private static (DateTime Date, string Id)? FindLastUpdate()
    {
        (DateTime Date, string Id)? latest = null;
        foreach (var obj in QueryWmi("SELECT HotFixID, InstalledOn FROM Win32_QuickFixEngineering"))
        {
            // InstalledOn kommt als Text im US-Format (M/d/yyyy).
            if (DateTime.TryParse(obj["InstalledOn"]?.ToString(), System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var date) && (latest == null || date > latest.Value.Date))
            {
                latest = (date, obj["HotFixID"]?.ToString() ?? "");
            }
        }
        return latest;
    }

    private static bool RegistryKeyExists(string path)
    {
        using var key = OpenRegistryKey(path + "\\");
        return key != null;
    }

    private static string GetPendingReboot() =>
        RegistryKeyExists(@"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending") ||
        RegistryKeyExists(@"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired")
            ? "true"
            : "false";

    private static string GetSecureBoot() =>
        ReadRegistry(@"HKLM\SYSTEM\CurrentControlSet\Control\SecureBoot\State\UEFISecureBootEnabled") switch
        {
            "1" => "true",
            "0" => "false",
            _ => NotAvailable
        };

    private static string GetAntivirus()
    {
        var names = new List<string>();
        foreach (var obj in QueryWmi("SELECT displayName FROM AntiVirusProduct", @"root\SecurityCenter2"))
        {
            if (obj["displayName"]?.ToString() is { Length: > 0 } name && !names.Contains(name))
            {
                names.Add(name);
            }
        }
        return names.Count > 0 ? string.Join(", ", names) : NotAvailable;
    }

    /// <summary>Am Hersteller/Modell erkannt - HypervisorPresent waere auch auf echter Hardware mit Hyper-V/VBS wahr.</summary>
    private static string GetVirtualization()
    {
        var system = $"{ReadWmi("Win32_ComputerSystem", "Manufacturer", null)} {ReadWmi("Win32_ComputerSystem", "Model", null)}";
        foreach (var (marker, product) in new[]
                 {
                     ("VMware", "VMware"), ("VirtualBox", "VirtualBox"), ("Virtual Machine", "Hyper-V"), ("KVM", "KVM"),
                     ("QEMU", "QEMU"), ("Xen", "Xen"), ("Parallels", "Parallels"), ("Amazon EC2", "AWS"), ("Google", "Google Cloud")
                 })
        {
            if (system.Contains(marker, StringComparison.OrdinalIgnoreCase))
            {
                return $"true ({product})";
            }
        }
        return "false";
    }

    private static string GetChassis()
    {
        var first = ReadWmi("Win32_SystemEnclosure", "ChassisTypes", null).Split(',')[0].Trim();
        return int.TryParse(first, out var type)
            ? type switch
            {
                3 or 4 or 5 or 6 or 7 or 13 or 15 or 16 or 24 or 35 or 36 => "Desktop",
                8 or 9 or 10 or 11 or 12 or 14 or 18 or 21 or 31 or 32 => "Notebook",
                30 => "Tablet",
                17 or 23 or 25 or 28 or 29 => "Server",
                _ => L.T("Sonstige", "Other")
            }
            : NotAvailable;
    }

    /// <summary>Alle Grafikadapter; Spiegeltreiber von Fernwartungsprogrammen nur, wenn es sonst keinen gibt.</summary>
    private static string GetGraphicsAdapters()
    {
        var names = new List<string>();
        foreach (var obj in QueryWmi("SELECT Name FROM Win32_VideoController"))
        {
            if (obj["Name"]?.ToString()?.Trim() is { Length: > 0 } name && !names.Contains(name))
            {
                names.Add(name);
            }
        }
        var real = names.Where(name => !name.Contains("Mirror", StringComparison.OrdinalIgnoreCase)).ToList();
        return names.Count == 0 ? NotAvailable : string.Join(", ", real.Count > 0 ? real : names);
    }

    private static string GetDisks()
    {
        var disks = new List<string>();
        foreach (var obj in QueryWmi("SELECT Model, Size FROM Win32_DiskDrive"))
        {
            var size = long.TryParse(obj["Size"]?.ToString(), out var bytes) ? $" ({bytes / 1024.0 / 1024.0 / 1024.0:0} GB)" : "";
            disks.Add($"{obj["Model"]?.ToString()?.Trim()}{size}");
        }
        return disks.Count > 0 ? string.Join(", ", disks) : NotAvailable;
    }

    private static string GetRamPercent()
    {
        var total = ReadWmi("Win32_OperatingSystem", "TotalVisibleMemorySize", null);
        var free = ReadWmi("Win32_OperatingSystem", "FreePhysicalMemory", null);
        return double.TryParse(total, out var totalKb) && double.TryParse(free, out var freeKb) && totalKb > 0
            ? $"{(totalKb - freeKb) / totalKb * 100:0} %"
            : NotAvailable;
    }

    private static string GetFreeRam()
    {
        var raw = ReadWmi("Win32_OperatingSystem", "FreePhysicalMemory", null); // in KB
        return long.TryParse(raw, out var freeKb) ? $"{ValueFormat.FormatNumber(freeKb / 1024.0 / 1024.0)} GB" : NotAvailable;
    }

    private static string GetMacAddress()
    {
        var bytes = ActiveAdapters().Select(nic => nic.GetPhysicalAddress().GetAddressBytes()).FirstOrDefault(b => b.Length > 0);
        return bytes != null ? string.Join("-", bytes.Select(b => b.ToString("X2"))) : NotAvailable;
    }

    private static string GetGateway()
    {
        var gateway = ActiveAdapters()
            .SelectMany(nic => nic.GetIPProperties().GatewayAddresses)
            .FirstOrDefault(g => g.Address.AddressFamily == AddressFamily.InterNetwork);
        return gateway?.Address.ToString() ?? NotAvailable;
    }

    private static string GetDnsServers()
    {
        var servers = ActiveAdapters()
            .SelectMany(nic => nic.GetIPProperties().DnsAddresses)
            .Where(a => a.AddressFamily == AddressFamily.InterNetwork)
            .Select(a => a.ToString())
            .Distinct()
            .ToList();
        return servers.Count > 0 ? string.Join(", ", servers) : NotAvailable;
    }

    private static string WithUnit(string value, string unit) =>
        value == NotAvailable ? value : $"{value} {unit}";

    private static string GetTotalRam()
    {
        var raw = ReadWmi("Win32_ComputerSystem", "TotalPhysicalMemory", null);
        return long.TryParse(raw, out var totalBytes)
            ? $"{ValueFormat.FormatNumber(totalBytes / 1024.0 / 1024.0 / 1024.0)} GB"
            : NotAvailable;
    }

    private static string GetFqdn()
    {
        var properties = IPGlobalProperties.GetIPGlobalProperties();
        var host = properties.HostName;
        var domain = properties.DomainName;
        return string.IsNullOrWhiteSpace(domain) ? host : $"{host}.{domain}";
    }

    private static string GetPrimaryAddress(AddressFamily family)
    {
        var address = ActiveAdapters()
            .SelectMany(nic => nic.GetIPProperties().UnicastAddresses)
            .Select(a => a.Address)
            .FirstOrDefault(a => a.AddressFamily == family && !a.IsIPv6LinkLocal);
        return address?.ToString() ?? NotAvailable;
    }

    /// <summary>Maske derselben Adresse, die {ipv4} liefert.</summary>
    private static string GetSubnetMask()
    {
        var address = ActiveAdapters()
            .SelectMany(nic => nic.GetIPProperties().UnicastAddresses)
            .FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork);
        return address?.IPv4Mask.ToString() ?? NotAvailable;
    }

    /// <summary>
    /// "Klasse.Eigenschaft", "Klasse.Eigenschaft where Bedingung" oder - wie in BGInfo - eine ganze
    /// WQL-Abfrage ("SELECT Eigenschaft FROM Klasse ..."); dann zaehlt die erste Eigenschaft mit Wert.
    /// </summary>
    private static string ReadWmiExpression(string expression)
    {
        if (expression.StartsWith("select ", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var obj in QueryWmi(expression))
            {
                foreach (PropertyData property in obj.Properties)
                {
                    if (FormatWmiValue(property) is { } value)
                    {
                        return value;
                    }
                }
            }
            return NotAvailable;
        }

        string? where = null;
        var whereIndex = expression.IndexOf(" where ", StringComparison.OrdinalIgnoreCase);
        if (whereIndex > 0)
        {
            where = expression[(whereIndex + 7)..].Trim();
            expression = expression[..whereIndex].Trim();
        }

        var dot = expression.IndexOf('.');
        if (dot <= 0 || dot == expression.Length - 1)
        {
            return NotAvailable;
        }
        return ReadWmi(expression[..dot].Trim(), expression[(dot + 1)..].Trim(), where);
    }

    private static string ReadWmi(string className, string propertyName, string? where)
    {
        try
        {
            var wql = $"SELECT {propertyName} FROM {className}" + (where != null ? $" WHERE {where}" : "");
            foreach (var obj in QueryWmi(wql))
            {
                var value = FormatWmiValue(obj.Properties[propertyName]);
                if (value != null)
                {
                    return value;
                }
            }
        }
        catch
        {
            // WMI-Provider nicht verfuegbar / Zugriff verweigert - dann gibt's halt "n/a" statt Absturz.
        }
        return NotAvailable;
    }

    /// <summary>null, wenn die Eigenschaft keinen Wert hat.</summary>
    private static string? FormatWmiValue(PropertyData property)
    {
        if (property.Value == null)
        {
            return null;
        }
        if (property.Type == CimType.DateTime && property.Value is string wmiDate)
        {
            return ValueFormat.FormatWmiDate(ManagementDateTimeConverter.ToDateTime(wmiDate));
        }
        if (property.Value is Array array)
        {
            return string.Join(", ", array.Cast<object>());
        }
        return property.Value.ToString()?.Trim() ?? NotAvailable;
    }

    /// <summary>"HKLM\Pfad\zum\Schluessel\Wertname" - das letzte Segment ist der Wertname.</summary>
    private static string ReadRegistry(string path)
    {
        if (!path.Contains('\\'))
        {
            path = path.Replace('/', '\\');
        }

        using var key = OpenRegistryKey(path);
        return FormatRegistryValue(key?.GetValue(path[(path.LastIndexOf('\\') + 1)..]));
    }

    /// <summary>Oeffnet den Schluessel vor dem letzten Backslash ("HIVE\Pfad\Rest" -> "HIVE\Pfad").</summary>
    private static RegistryKey? OpenRegistryKey(string path)
    {
        var firstSeparator = path.IndexOf('\\');
        var lastSeparator = path.LastIndexOf('\\');
        if (firstSeparator <= 0 || lastSeparator <= firstSeparator)
        {
            return null;
        }

        RegistryHive hive;
        switch (path[..firstSeparator].ToUpperInvariant())
        {
            case "HKLM" or "HKEY_LOCAL_MACHINE": hive = RegistryHive.LocalMachine; break;
            case "HKCU" or "HKEY_CURRENT_USER": hive = RegistryHive.CurrentUser; break;
            case "HKCR" or "HKEY_CLASSES_ROOT": hive = RegistryHive.ClassesRoot; break;
            case "HKU" or "HKEY_USERS": hive = RegistryHive.Users; break;
            default: return null;
        }

        using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        return baseKey.OpenSubKey(path[(firstSeparator + 1)..lastSeparator]);
    }

    private static string FormatRegistryValue(object? value) => value switch
    {
        null => NotAvailable,
        string[] multi => string.Join(", ", multi),
        byte[] bytes => Convert.ToHexString(bytes),
        _ => value.ToString() ?? NotAvailable
    };

    private static string ReadFileTime(string path)
    {
        path = Environment.ExpandEnvironmentVariables(path);
        return File.Exists(path) ? ValueFormat.FormatDateTime(File.GetLastWriteTime(path)) : NotAvailable;
    }

    /// <summary>Einfache oder doppelte Anfuehrungszeichen um einen Pfad entfernen.</summary>
    private static string Unquote(string text)
    {
        var trimmed = text.Trim();
        return trimmed.Length >= 2 && (trimmed[0] == '"' && trimmed[^1] == '"' || trimmed[0] == '\'' && trimmed[^1] == '\'')
            ? trimmed[1..^1].Trim()
            : trimmed;
    }

    private static string ReadFirstLine(string path)
    {
        path = Environment.ExpandEnvironmentVariables(path);
        return File.ReadLines(path).FirstOrDefault(line => !string.IsNullOrWhiteSpace(line))?.Trim() ?? "";
    }
}
