using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace BgInfoReloaded;

/// <summary>
/// Die Zeilen des Panels als Text - fuer --print-info (Konsole) und --copy-info (Zwischenablage), damit
/// Benutzer die Daten ins Ticket einfuegen koennen, statt sie vom Bildschirm abzuschreiben. Dazu die
/// Verknuepfung "Systeminfos kopieren" im Startmenue (--register-shortcut).
/// </summary>
[SupportedOSPlatform("windows")]
public static class InfoText
{
    public const string ShortcutName = "Systeminfos kopieren.lnk";

    /// <summary>
    /// Kopfzeile (Rechner und Zeitpunkt), dann die Zeilen wie im Panel: Ueberschriften als eigene Zeile,
    /// "Bezeichnung: Wert", Leerraum und Trennstrich als Leerzeile. Mit "split" geteilte Werte stehen
    /// wieder in einer Zeile (mit Komma). Balken, QR-Codes und Bilder entfallen. Zeilenenden CRLF.
    /// </summary>
    public static string Format(IReadOnlyList<InfoLine> lines, string hostName, string timestamp)
    {
        var rows = new List<string> { $"{hostName} – {timestamp}" };
        var blankPending = true;

        void Blank()
        {
            blankPending = true;
        }

        void Add(string text)
        {
            if (blankPending && rows.Count > 0 && rows[^1].Length > 0)
            {
                rows.Add("");
            }
            blankPending = false;
            rows.Add(text.TrimEnd());
        }

        foreach (var line in lines)
        {
            switch (line.Kind)
            {
                case LineKind.Section when line.Separator || string.IsNullOrWhiteSpace(line.Label):
                    Blank();
                    break;
                case LineKind.Section:
                    Blank();
                    Add(line.Label.Trim());
                    break;
                case LineKind.Value when string.IsNullOrEmpty(line.Label):
                    // Fortsetzung eines geteilten Werts: an die vorige Zeile haengen.
                    if (string.IsNullOrWhiteSpace(line.Value))
                    {
                        break;
                    }
                    if (!blankPending && rows.Count > 1 && rows[^1].Length > 0)
                    {
                        rows[^1] = rows[^1] + (rows[^1].EndsWith(':') ? " " : ", ") + line.Value.Trim();
                    }
                    else
                    {
                        Add(line.Value.Trim());
                    }
                    break;
                case LineKind.Value:
                    // Endet die Bezeichnung schon mit ":" (z. B. "Laufwerk C:"), keinen zweiten anhaengen.
                    var label = line.Label.Trim();
                    var head = label.EndsWith(':') ? label : label + ":";
                    Add(string.IsNullOrWhiteSpace(line.Value) ? head : $"{head} {line.Value.Trim()}");
                    break;
                // QR-Codes und Bilder haben keinen Text.
            }
        }
        return string.Join("\r\n", rows) + "\r\n";
    }

    /// <summary>Text in die Zwischenablage (Unicode). Wirft bei Fehlern, z. B. wenn ein anderes Programm sie belegt.</summary>
    public static void CopyToClipboard(string text)
    {
        // SetClipboardData braucht einen Besitzer: ohne Fenster setzt EmptyClipboard den Besitzer auf
        // NULL, und das Setzen schlaegt fehl. Deshalb ein unsichtbares Nachrichtenfenster.
        var window = CreateWindowEx(0, "STATIC", "", 0, 0, 0, 0, 0, HWND_MESSAGE, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        try
        {
            var opened = false;
            for (var attempt = 0; attempt < 10 && !opened; attempt++)
            {
                opened = OpenClipboard(window);
                if (!opened)
                {
                    Thread.Sleep(100); // ein anderes Programm liest gerade
                }
            }
            if (!opened)
            {
                throw new InvalidOperationException(L.T("Die Zwischenablage ist von einem anderen Programm belegt.",
                    "The clipboard is in use by another program."));
            }
            try
            {
                EmptyClipboard();
                var bytes = (text.Length + 1) * 2;
                var memory = GlobalAlloc(GMEM_MOVEABLE, (UIntPtr)bytes);
                if (memory == IntPtr.Zero)
                {
                    throw new OutOfMemoryException(L.T("Kein Speicher für die Zwischenablage.", "No memory for the clipboard."));
                }
                var target = GlobalLock(memory);
                Marshal.Copy(text.ToCharArray(), 0, target, text.Length);
                Marshal.WriteInt16(target, text.Length * 2, 0);
                GlobalUnlock(memory);
                if (SetClipboardData(CF_UNICODETEXT, memory) == IntPtr.Zero)
                {
                    GlobalFree(memory);
                    var error = Marshal.GetLastWin32Error();
                    throw new InvalidOperationException(L.T($"Zwischenablage: Fehler {error}.", $"Clipboard: error {error}."));
                }
                // Ab hier gehoert der Speicher der Zwischenablage.
            }
            finally
            {
                CloseClipboard();
            }
        }
        finally
        {
            if (window != IntPtr.Zero)
            {
                DestroyWindow(window);
            }
        }
    }

    /// <summary>Kleines Hinweisfenster - die exe hat sonst keins. Immer im Vordergrund, damit es nicht hinter anderen verschwindet.</summary>
    public static void ShowNotice(string text, bool error)
    {
        const uint MB_ICONERROR = 0x10, MB_ICONINFORMATION = 0x40, MB_SETFOREGROUND = 0x10000, MB_TOPMOST = 0x40000;
        MessageBox(IntPtr.Zero, text, "BGInfo-Reloaded", (error ? MB_ICONERROR : MB_ICONINFORMATION) | MB_SETFOREGROUND | MB_TOPMOST);
    }

    public const string ToggleShortcutName = "Systeminfos aus-einblenden.lnk";

    /// <summary>Die Verknuepfungen im Startmenue des Benutzers: Dateiname, Argument, Beschreibung.</summary>
    private static (string Name, string Argument, string Description)[] Shortcuts => new[]
    {
        (ShortcutName, "--copy-info", L.T("Systeminfos dieses Rechners in die Zwischenablage kopieren (BGInfo-Reloaded)",
            "Copy the system info of this computer to the clipboard (BGInfo-Reloaded)")),
        (ToggleShortcutName, "--toggle", L.T("Systeminfos auf dem Hintergrund aus- bzw. wieder einblenden (BGInfo-Reloaded)",
            "Hide or show the system info on the background (BGInfo-Reloaded)"))
    };

    private static string StartMenuPath(string name) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), name);

    /// <summary>Pfad der Verknuepfung "Systeminfos kopieren" im Startmenue des Benutzers.</summary>
    public static string ShortcutPath => StartMenuPath(ShortcutName);

    /// <summary>
    /// Verknuepfungen "Systeminfos kopieren" (--copy-info) und "Systeminfos aus-einblenden" (--toggle) im
    /// Startmenue des Benutzers, jeweils mit der angegebenen Konfiguration. Vorhandene werden ersetzt.
    /// </summary>
    public static List<string> RegisterShortcut(string? configSource)
    {
        var exe = Environment.ProcessPath ?? throw new InvalidOperationException(L.T("Pfad der exe nicht ermittelbar.", "Path of the exe cannot be determined."));
        var config = "";
        if (!string.IsNullOrWhiteSpace(configSource))
        {
            var isUrl = configSource.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || configSource.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
            config = $" --config \"{(isUrl ? configSource : Path.GetFullPath(configSource))}\"";
        }

        var shellType = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException(L.T("WScript.Shell ist auf diesem Rechner nicht verfügbar.",
            "WScript.Shell is not available on this computer."));
        dynamic shell = Activator.CreateInstance(shellType)!;
        var created = new List<string>();
        try
        {
            foreach (var (name, argument, description) in Shortcuts)
            {
                var path = StartMenuPath(name);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                dynamic link = shell.CreateShortcut(path);
                try
                {
                    link.TargetPath = exe;
                    link.Arguments = argument + config;
                    link.WorkingDirectory = Path.GetDirectoryName(exe);
                    link.IconLocation = exe + ",0";
                    link.Description = description;
                    link.Save();
                }
                finally
                {
                    Marshal.FinalReleaseComObject(link);
                }
                created.Add(path);
            }
        }
        finally
        {
            Marshal.FinalReleaseComObject(shell);
        }
        return created;
    }

    /// <summary>Entfernt die Verknuepfungen; liefert die Pfade der tatsaechlich entfernten.</summary>
    public static List<string> UnregisterShortcut()
    {
        var removed = new List<string>();
        foreach (var (name, _, _) in Shortcuts)
        {
            var path = StartMenuPath(name);
            if (File.Exists(path))
            {
                File.Delete(path);
                removed.Add(path);
            }
        }
        return removed;
    }

    private const uint CF_UNICODETEXT = 13;
    private const uint GMEM_MOVEABLE = 0x0002;
    private static readonly IntPtr HWND_MESSAGE = new(-3);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool OpenClipboard(IntPtr owner);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool CloseClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool EmptyClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetClipboardData(uint format, IntPtr memory);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalLock(IntPtr memory);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalUnlock(IntPtr memory);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalFree(IntPtr memory);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowEx(uint exStyle, string className, string windowName, uint style, int x, int y, int width, int height,
        IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyWindow(IntPtr window);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBox(IntPtr owner, string text, string caption, uint type);
}
