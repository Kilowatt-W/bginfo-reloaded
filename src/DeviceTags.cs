using System.Globalization;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using Microsoft.Win32;

namespace BgInfoReloaded;

/// <summary>
/// Platzhalter zu Sicherheit, Verwaltung und Netz (seit 2.34.0): {bitlocker}, {tpm}, {defender}, {defendersig},
/// {activation}, {joinstate}, {mdm}, {wifi}, {wifisignal}, {vpn}, {proxy}, {pwdexpires}, {pwddays},
/// {certexpiry[:Filter]}, {certdays[:Filter]}. Alles nur lesend und ohne Adminrechte, wo Windows das zulaesst;
/// ein Fehler wird zur Ausnahme (ValueResolver macht daraus n/a). Ja/Nein ist wie ueberall true/false, Zustaende
/// in Worten folgen der Sprache und stehen in SystemInfoCollector.ValueSynonyms.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class DeviceTags
{
    private const string NotAvailable = ValueResolver.NotAvailable;

    /// <summary>Hoechstens so lange darf eine Abfrage beim Domaenencontroller dauern.</summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    // ------------------------------------------------------------------ BitLocker

    /// <summary>
    /// Schutz des Systemlaufwerks: true/false, waehrend der Umstellung "Verschlüsselung"/"Entschlüsselung",
    /// ausgesetzt "Angehalten". Zuerst WMI (braucht Adminrechte, z. B. im Dienst), sonst die Eigenschaft der
    /// Shell, die auch ein normaler Benutzer lesen darf.
    /// </summary>
    public static string BitLocker()
    {
        var drive = (Environment.GetEnvironmentVariable("SystemDrive") is { Length: 2 } d ? d : "C:").ToUpperInvariant();
        try
        {
            foreach (var volume in ValueResolver.QueryWmi(
                         $"SELECT ProtectionStatus, ConversionStatus FROM Win32_EncryptableVolume WHERE DriveLetter='{drive}'",
                         @"root\CIMV2\Security\MicrosoftVolumeEncryption"))
            {
                var protection = Convert.ToInt32(volume["ProtectionStatus"], CultureInfo.InvariantCulture);
                var conversion = Convert.ToInt32(volume["ConversionStatus"], CultureInfo.InvariantCulture);
                return conversion switch
                {
                    2 => Encrypting,
                    3 => Decrypting,
                    _ when protection == 1 => "true",
                    1 => Suspended, // voll verschluesselt, Schutz ausgesetzt
                    _ => "false"
                };
            }
        }
        catch (Exception)
        {
            // kein Leserecht (normaler Benutzer) oder BitLocker nicht installiert - Rueckfall unten
        }
        return BitLockerFromShell(drive);
    }

    private static string Encrypting => L.T("Verschlüsselung", "Encrypting");
    private static string Decrypting => L.T("Entschlüsselung", "Decrypting");
    private static string Suspended => L.T("Angehalten", "Suspended");

    /// <summary>System.Volume.BitLockerProtection: 1 an, 2 aus, 3 verschluesselt gerade, 4 entschluesselt gerade, 5 angehalten, 6 an (gesperrt).</summary>
    private static string BitLockerFromShell(string drive)
    {
        var type = Type.GetTypeFromProgID("Shell.Application") ?? throw new InvalidOperationException("Shell.Application");
        dynamic shell = Activator.CreateInstance(type)!;
        try
        {
            dynamic computer = shell.NameSpace(17); // ssfDRIVES
            dynamic item = computer.ParseName(drive + "\\");
            object? value = item?.ExtendedProperty("System.Volume.BitLockerProtection");
            return value == null ? "false" : Convert.ToInt32(value, CultureInfo.InvariantCulture) switch
            {
                1 or 6 => "true",
                3 => Encrypting,
                4 => Decrypting,
                5 => Suspended,
                _ => "false"
            };
        }
        finally
        {
            Marshal.FinalReleaseComObject(shell);
        }
    }

    // ------------------------------------------------------------------ TPM

    [StructLayout(LayoutKind.Sequential)]
    private struct TbsDeviceInfo
    {
        public uint StructVersion;
        public uint TpmVersion;
        public uint TpmInterfaceType;
        public uint TpmImpRevision;
    }

    [DllImport("tbs.dll")]
    private static extern uint Tbsi_GetDeviceInfo(uint size, out TbsDeviceInfo info);

    private const uint TbsTpmNotFound = 0x8028400F;

    /// <summary>Version des TPM ("2.0", "1.2"), ohne TPM "false". Tbsi_GetDeviceInfo braucht keine Adminrechte.</summary>
    public static string Tpm()
    {
        var result = Tbsi_GetDeviceInfo((uint)Marshal.SizeOf<TbsDeviceInfo>(), out var info);
        if (result == TbsTpmNotFound)
        {
            return "false";
        }
        if (result != 0)
        {
            throw new InvalidOperationException($"Tbsi_GetDeviceInfo 0x{result:X8}");
        }
        return info.TpmVersion switch { 1 => "1.2", 2 => "2.0", _ => "false" };
    }

    // ------------------------------------------------------------------ Defender

    /// <summary>Echtzeitschutz von Microsoft Defender an (true) oder aus bzw. passiv neben anderem Virenschutz (false).</summary>
    public static string Defender()
    {
        foreach (var status in ValueResolver.QueryWmi(
                     "SELECT AntivirusEnabled, RealTimeProtectionEnabled, AMRunningMode FROM MSFT_MpComputerStatus",
                     @"root\Microsoft\Windows\Defender"))
        {
            var passive = status["AMRunningMode"]?.ToString() is { } mode && !mode.Equals("Normal", StringComparison.OrdinalIgnoreCase);
            return !passive && status["AntivirusEnabled"] is true && status["RealTimeProtectionEnabled"] is true ? "true" : "false";
        }
        return NotAvailable;
    }

    /// <summary>Alter der Virensignaturen von Defender in Tagen (Zahl, z. B. für colorWhen).</summary>
    public static string DefenderSignatureAge()
    {
        foreach (var status in ValueResolver.QueryWmi("SELECT AntivirusSignatureAge FROM MSFT_MpComputerStatus", @"root\Microsoft\Windows\Defender"))
        {
            return Convert.ToInt32(status["AntivirusSignatureAge"], CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
        }
        return NotAvailable;
    }

    // ------------------------------------------------------------------ Aktivierung

    /// <summary>
    /// Windows aktiviert (true), nicht aktiviert (false) oder in einer Kulanzzeit ("Kulanzzeit"). Nur das Produkt
    /// "Windows" mit eingetragenem Schluessel - ohne den Filter dauert die Abfrage viele Sekunden.
    /// </summary>
    public static string Activation()
    {
        foreach (var product in ValueResolver.QueryWmi(
                     "SELECT LicenseStatus FROM SoftwareLicensingProduct WHERE ApplicationID='55c92734-d682-4d71-983e-d6ec3f16059f' AND PartialProductKey IS NOT NULL"))
        {
            return Convert.ToInt32(product["LicenseStatus"], CultureInfo.InvariantCulture) switch
            {
                1 => "true",
                2 or 3 or 4 or 6 => L.T("Kulanzzeit", "Grace"),
                _ => "false"
            };
        }
        return "false";
    }

    // ------------------------------------------------------------------ Domaene, Entra, MDM

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DsregJoinInfo
    {
        public int JoinType;
        public IntPtr JoinCertificate;
        public IntPtr DeviceId;
        public IntPtr IdpDomain;
        public IntPtr TenantId;
        public IntPtr JoinUserEmail;
        public IntPtr TenantDisplayName;
        // weitere Felder werden nicht gebraucht
    }

    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int NetGetAadJoinInformation(string? tenantId, out IntPtr joinInfo);

    [DllImport("netapi32.dll")]
    private static extern void NetFreeAadJoinInformation(IntPtr joinInfo);

    private const int DsregDeviceJoin = 1;

    /// <summary>"Hybrid" (Domäne und Entra), "Entra", "Domäne"/"Domain" oder "Arbeitsgruppe"/"Workgroup".</summary>
    public static string JoinState()
    {
        var entra = false;
        if (NetGetAadJoinInformation(null, out var pointer) == 0 && pointer != IntPtr.Zero)
        {
            try
            {
                entra = Marshal.PtrToStructure<DsregJoinInfo>(pointer).JoinType == DsregDeviceJoin;
            }
            finally
            {
                NetFreeAadJoinInformation(pointer);
            }
        }
        var domain = false;
        foreach (var system in ValueResolver.QueryWmi("SELECT PartOfDomain FROM Win32_ComputerSystem"))
        {
            domain = system["PartOfDomain"] is true;
        }
        return (domain, entra) switch
        {
            (true, true) => "Hybrid",
            (false, true) => "Entra",
            (true, false) => L.T("Domäne", "Domain"),
            _ => L.T("Arbeitsgruppe", "Workgroup")
        };
    }

    // Eintraege, die Windows selbst anlegt (auch ohne MDM), und die Bruecke von ConfigMgr.
    private static readonly string[] BuiltInEnrollments =
        { "Deploy Authority", "Cloud Authority", "Local Authority", "WMI_Bridge_SCCM_Server" };

    /// <summary>In einer MDM-Verwaltung (Intune o. ä.) registriert? Eintrag unter HKLM\SOFTWARE\Microsoft\Enrollments mit Anbieter.</summary>
    public static string Mdm()
    {
        using var enrollments = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Enrollments");
        foreach (var name in enrollments?.GetSubKeyNames() ?? Array.Empty<string>())
        {
            using var entry = enrollments!.OpenSubKey(name);
            if (entry?.GetValue("ProviderID") is string { Length: > 0 } provider
                && !BuiltInEnrollments.Contains(provider, StringComparer.OrdinalIgnoreCase)
                && entry.GetValue("EnrollmentState") is int state && state == 1)
            {
                return "true";
            }
        }
        return "false";
    }

    // ------------------------------------------------------------------ WLAN, VPN, Proxy

    [DllImport("wlanapi.dll")]
    private static extern uint WlanOpenHandle(uint clientVersion, IntPtr reserved, out uint negotiatedVersion, out IntPtr handle);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanCloseHandle(IntPtr handle, IntPtr reserved);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanEnumInterfaces(IntPtr handle, IntPtr reserved, out IntPtr interfaceList);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanQueryInterface(IntPtr handle, ref Guid interfaceGuid, int opCode, IntPtr reserved,
        out uint dataSize, out IntPtr data, IntPtr opcodeValueType);

    [DllImport("wlanapi.dll")]
    private static extern void WlanFreeMemory(IntPtr memory);

    private const int WlanIntfOpcodeCurrentConnection = 7;
    private const int WlanInterfaceStateConnected = 1;

    /// <summary>Verbundenes WLAN: (SSID, Signalqualitaet 0-100) - null ohne WLAN-Verbindung.</summary>
    private static (string Ssid, int Signal)? CurrentWifi()
    {
        if (WlanOpenHandle(2, IntPtr.Zero, out _, out var handle) != 0)
        {
            return null; // kein WLAN-Dienst (typisch auf Servern)
        }
        try
        {
            if (WlanEnumInterfaces(handle, IntPtr.Zero, out var list) != 0)
            {
                return null;
            }
            try
            {
                // WLAN_INTERFACE_INFO_LIST: 2 x DWORD, dann je Adapter GUID (16) + WCHAR[256] + Zustand (4) = 532 Byte.
                var count = Marshal.ReadInt32(list);
                for (var i = 0; i < count; i++)
                {
                    var entry = list + 8 + i * 532;
                    if (Marshal.ReadInt32(entry + 528) != WlanInterfaceStateConnected)
                    {
                        continue;
                    }
                    var guid = Marshal.PtrToStructure<Guid>(entry);
                    if (WlanQueryInterface(handle, ref guid, WlanIntfOpcodeCurrentConnection, IntPtr.Zero, out _, out var data, IntPtr.Zero) != 0)
                    {
                        continue; // z. B. Zugriff verweigert, wenn Windows 11 Desktop-Apps den Standort nicht erlaubt
                    }
                    try
                    {
                        // WLAN_CONNECTION_ATTRIBUTES: Zustand, Modus, Profilname WCHAR[256] (ab 8), DOT11_SSID (ab 520:
                        // Laenge + 32 Byte), BSS-Typ (556), BSSID (560, 6 Byte), PHY-Typ (568), PHY-Index (572), Signal (576).
                        var length = Math.Clamp(Marshal.ReadInt32(data + 520), 0, 32);
                        var bytes = new byte[length];
                        Marshal.Copy(data + 524, bytes, 0, length);
                        var ssid = System.Text.Encoding.UTF8.GetString(bytes);
                        if (ssid.Length == 0)
                        {
                            ssid = Marshal.PtrToStringUni(data + 8) ?? ""; // Profilname, meist gleich der SSID
                        }
                        return (ssid, Marshal.ReadInt32(data + 576));
                    }
                    finally
                    {
                        WlanFreeMemory(data);
                    }
                }
                return null;
            }
            finally
            {
                WlanFreeMemory(list);
            }
        }
        finally
        {
            WlanCloseHandle(handle, IntPtr.Zero);
        }
    }

    /// <summary>Name (SSID) des verbundenen WLANs, leer ohne WLAN-Verbindung.</summary>
    public static string Wifi() => CurrentWifi() is { Ssid: var ssid } ? (ssid.Length > 0 ? ssid : NotAvailable) : "";

    /// <summary>Signalqualitaet des verbundenen WLANs in Prozent, leer ohne WLAN-Verbindung.</summary>
    public static string WifiSignal() => CurrentWifi() is { Signal: var signal } ? $"{signal} %" : "";

    // Adapterbeschreibungen gaengiger VPN-Clients; Windows-eigene VPN-Verbindungen sind PPP-Adapter.
    private static readonly string[] VpnMarkers =
    {
        "VPN", "AnyConnect", "Secure Client", "GlobalProtect", "PANGP", "Fortinet", "FortiClient", "WireGuard", "OpenVPN",
        "TAP-Windows", "Wintun", "Juniper", "Pulse Secure", "Ivanti", "Zscaler", "Check Point", "SonicWall", "NordLynx"
    };

    /// <summary>Aktive VPN-Verbindung (Name des Adapters bzw. der Verbindung), leer ohne VPN.</summary>
    public static string Vpn()
    {
        foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (adapter.OperationalStatus != OperationalStatus.Up)
            {
                continue;
            }
            if (adapter.NetworkInterfaceType == NetworkInterfaceType.Ppp
                || VpnMarkers.Any(marker => adapter.Description.Contains(marker, StringComparison.OrdinalIgnoreCase)))
            {
                return adapter.NetworkInterfaceType == NetworkInterfaceType.Ppp ? adapter.Name : adapter.Description;
            }
        }
        return "";
    }

    /// <summary>Proxy des Benutzers: Adresse des PAC-Skripts, sonst Proxy-Server; leer ohne Proxy.</summary>
    public static string Proxy()
    {
        using var settings = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings");
        if (settings?.GetValue("AutoConfigURL") is string { Length: > 0 } pac)
        {
            return pac;
        }
        return settings?.GetValue("ProxyEnable") is int enabled && enabled != 0 && settings.GetValue("ProxyServer") is string { Length: > 0 } server
            ? server
            : "";
    }

    // ------------------------------------------------------------------ Kennwortablauf

    private static string Never => L.T("nie", "never");

    /// <summary>Ablauf des Kennworts des angemeldeten Domaenenbenutzers: Datum, "nie" - oder n/a ohne Domaene bzw. DC.</summary>
    public static string PasswordExpires() => PasswordExpiry() is { } expiry
        ? expiry == DateTime.MaxValue ? Never : ValueFormat.FormatDate(expiry)
        : NotAvailable;

    /// <summary>Tage bis zum Ablauf des Kennworts (Zahl, abgelaufen 0), "nie" oder n/a.</summary>
    public static string PasswordDays() => PasswordExpiry() is { } expiry
        ? expiry == DateTime.MaxValue ? Never : Math.Max(0, (expiry.Date - DateTime.Today).Days).ToString(CultureInfo.InvariantCulture)
        : NotAvailable;

    // Fuer --watch: hoechstens 5 Minuten alt (nach einer Kennwortaenderung gilt schnell das neue Datum).
    private static (DateTime? Expiry, DateTime Read)? _password;

    /// <summary>
    /// msDS-UserPasswordExpiryTimeComputed des Benutzers (berechnetes Attribut, beruecksichtigt auch feinkoernige
    /// Kennwortrichtlinien) ueber ADSI - ohne zusaetzliches Paket. Den DN nennt die Gruppenrichtlinie in der Registry.
    /// Hoechstens alle 5 Minuten neu, mit Zeitlimit (der DC ist z. B. ohne VPN nicht erreichbar).
    /// </summary>
    private static DateTime? PasswordExpiry()
    {
        if (_password is { } cached && DateTime.UtcNow - cached.Read < TimeSpan.FromMinutes(5))
        {
            return cached.Expiry;
        }
        var sid = WindowsIdentity.GetCurrent().User?.Value;
        using var state = sid == null ? null : Registry.LocalMachine.OpenSubKey($@"SOFTWARE\Microsoft\Windows\CurrentVersion\Group Policy\State\{sid}");
        if (state?.GetValue("Distinguished-Name") is not string { Length: > 0 } dn)
        {
            _password = (null, DateTime.UtcNow);
            return null; // kein Domaenenbenutzer (oder noch keine Gruppenrichtlinie verarbeitet)
        }
        var task = Task.Run(() =>
        {
            // ADSI liefert keine Typinfo - "dynamic" scheitert daran, deshalb die Schnittstellen unten.
            var user = (IADs)Marshal.BindToMoniker("LDAP://" + dn.Replace("/", "\\/"));
            try
            {
                const string attribute = "msDS-UserPasswordExpiryTimeComputed";
                user.GetInfoEx(new object[] { attribute }, 0);
                var large = (IADsLargeInteger)user.Get(attribute);
                var ticks = ((long)large.HighPart << 32) | (uint)large.LowPart;
                Marshal.FinalReleaseComObject(large);
                return ticks is 0 or long.MaxValue ? DateTime.MaxValue : DateTime.FromFileTime(ticks);
            }
            finally
            {
                Marshal.FinalReleaseComObject(user);
            }
        });
        if (!task.Wait(Timeout))
        {
            throw new TimeoutException(L.T("Active Directory: Zeitlimit überschritten", "Active Directory: timeout exceeded"));
        }
        _password = (task.Result, DateTime.UtcNow);
        return task.Result;
    }

    /// <summary>ADSI IADs - Reihenfolge der Eintraege wie in der vtable (iads.h), nicht umsortieren.</summary>
    [ComImport, Guid("FD8256D0-FD15-11CE-ABC4-02608C9E7553"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    private interface IADs
    {
        string Name { [return: MarshalAs(UnmanagedType.BStr)] get; }
        string Class { [return: MarshalAs(UnmanagedType.BStr)] get; }
        string GUID { [return: MarshalAs(UnmanagedType.BStr)] get; }
        string ADsPath { [return: MarshalAs(UnmanagedType.BStr)] get; }
        string Parent { [return: MarshalAs(UnmanagedType.BStr)] get; }
        string Schema { [return: MarshalAs(UnmanagedType.BStr)] get; }
        void GetInfo();
        void SetInfo();
        [return: MarshalAs(UnmanagedType.Struct)]
        object Get([MarshalAs(UnmanagedType.BStr)] string name);
        void Put([MarshalAs(UnmanagedType.BStr)] string name, [MarshalAs(UnmanagedType.Struct)] object value);
        [return: MarshalAs(UnmanagedType.Struct)]
        object GetEx([MarshalAs(UnmanagedType.BStr)] string name);
        void PutEx(int control, [MarshalAs(UnmanagedType.BStr)] string name, [MarshalAs(UnmanagedType.Struct)] object value);
        void GetInfoEx([MarshalAs(UnmanagedType.Struct)] object properties, int reserved);
    }

    /// <summary>ADSI IADsLargeInteger (64-Bit-Werte wie Zeitpunkte).</summary>
    [ComImport, Guid("9068270B-0939-11D1-8BE1-00C04FD8D503"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    private interface IADsLargeInteger
    {
        int HighPart { get; set; }
        int LowPart { get; set; }
    }

    // ------------------------------------------------------------------ Rechnerzertifikat

    private const string ClientAuthentication = "1.3.6.1.5.5.7.3.2";

    /// <summary>Ablaufdatum des Rechnerzertifikats (siehe <see cref="FindCertificate"/>), leer ohne passendes.</summary>
    public static string CertificateExpiry(string? filter) =>
        FindCertificate(filter) is { } certificate ? ValueFormat.FormatDate(certificate.NotAfter) : "";

    /// <summary>Tage bis zum Ablauf des Rechnerzertifikats (Zahl), leer ohne passendes.</summary>
    public static string CertificateDays(string? filter) =>
        FindCertificate(filter) is { } certificate
            ? Math.Max(0, (certificate.NotAfter.Date - DateTime.Today).Days).ToString(CultureInfo.InvariantCulture)
            : "";

    /// <summary>
    /// Zertifikat aus LocalMachine\My: gueltig, mit privatem Schluessel. Mit Filter muss der Text in Antragsteller,
    /// Aussteller, Anzeigename oder Vorlage vorkommen; ohne Filter zaehlen Zertifikate zur Clientauthentifizierung,
    /// bevorzugt solche mit dem Rechnernamen. Unter mehreren gilt das mit dem spaetesten Ablauf (die Verlaengerung).
    /// </summary>
    private static X509Certificate2? FindCertificate(string? filter)
    {
        using var store = new X509Store(StoreName.My, StoreLocation.LocalMachine);
        store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
        var now = DateTime.Now;
        var all = store.Certificates; // jeder Zugriff liefert neue Kopien
        var candidates = all.Cast<X509Certificate2>()
            .Where(c => c.HasPrivateKey && c.NotBefore <= now && c.NotAfter >= now)
            .ToList();
        if (!string.IsNullOrWhiteSpace(filter))
        {
            var text = filter.Trim();
            candidates = candidates.Where(c =>
                c.Subject.Contains(text, StringComparison.OrdinalIgnoreCase)
                || c.Issuer.Contains(text, StringComparison.OrdinalIgnoreCase)
                || c.FriendlyName.Contains(text, StringComparison.OrdinalIgnoreCase)
                || TemplateName(c).Contains(text, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        else
        {
            candidates = candidates.Where(c => c.Extensions.OfType<X509EnhancedKeyUsageExtension>()
                .Any(e => e.EnhancedKeyUsages.Cast<System.Security.Cryptography.Oid>().Any(o => o.Value == ClientAuthentication))).ToList();
            var named = candidates.Where(c => c.GetNameInfo(X509NameType.DnsName, false)
                .StartsWith(Environment.MachineName, StringComparison.OrdinalIgnoreCase)).ToList();
            if (named.Count > 0)
            {
                candidates = named;
            }
        }
        var chosen = candidates.OrderByDescending(c => c.NotAfter).FirstOrDefault();
        foreach (var other in all.Cast<X509Certificate2>().Where(c => !ReferenceEquals(c, chosen)))
        {
            other.Dispose();
        }
        return chosen;
    }

    /// <summary>Vorlage eines Zertifikats aus der Zertifizierungsstelle: Name (V1) bzw. Anzeige der OID (V2).</summary>
    private static string TemplateName(X509Certificate2 certificate)
    {
        foreach (var extension in certificate.Extensions)
        {
            if (extension.Oid?.Value is "1.3.6.1.4.1.311.20.2" or "1.3.6.1.4.1.311.21.7")
            {
                return extension.Format(false);
            }
        }
        return "";
    }
}
