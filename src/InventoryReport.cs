using System.Globalization;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace BgInfoReloaded;

/// <summary>
/// Inventar-Bericht: alle eingebauten Platzhalter, die eigenen Felder, die Laufwerke und (optional)
/// die Panel-Zeilen als JSON bzw. CSV. Gedacht fuer die Uebernahme durch einen Inventar-Agent, der als
/// SYSTEM laeuft und die lokale Datei an seinen Server meldet, oder fuer eine Ablage je Rechner auf
/// einem Share.
///
/// Lokal schreibt jeder Benutzer seine eigene Datei (%ProgramData%\BGInfo-Reloaded\inventory\&lt;SID&gt;.json):
/// unter ProgramData duerfen Benutzer in Unterordnern neue Dateien anlegen, aber keine fremden aendern.
/// Wer die Daten uebernimmt, nimmt die juengste Datei ("generated").
///
/// Die Werte kommen aus dem Benutzerkontext und sind damit selbst gemeldet - nicht manipulationssicher.
/// Das Schema ist eine Schnittstelle: Felder nur ergaenzen; aendert sich die Bedeutung, Schema-Version
/// erhoehen und in HOWTO.md/HOWTO.en.md nachziehen.
/// </summary>
[SupportedOSPlatform("windows")]
public static class InventoryReport
{
    /// <summary>2 seit 2.32.0: Werte immer englisch und Ja/Nein als true/false (vorher deutsch, ja/nein).</summary>
    public const int SchemaVersion = 2;

    /// <summary>Ordner der lokalen Berichte (je Benutzer eine Datei).</summary>
    public static string LocalDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "BGInfo-Reloaded", "inventory");

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        // Umlaute lesbar lassen - die Datei ist auch fuer Menschen gedacht.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>
    /// Schreibt den Bericht, wenn die Konfiguration es verlangt (report.local / report.path). Wirft
    /// nie - ein Fehler hier darf den Lauf nicht verhindern, er steht als Warnung im Log.
    /// </summary>
    public static void WriteConfigured(AppConfig config, string configSource, IReadOnlyList<InfoLine>? panel)
    {
        var options = config.Report;
        var folder = config.ResolveReportPath();
        if (!options.Local && folder == null)
        {
            return;
        }

        JsonObject report;
        try
        {
            report = Build(config, configSource, options.Panel ? panel : null);
        }
        catch (Exception ex)
        {
            Console.WriteLine(L.T($"Warnung: Inventar-Bericht konnte nicht erstellt werden: {ex.Message}",
                $"Warning: inventory report could not be created: {ex.Message}"));
            return;
        }

        if (options.Local)
        {
            var name = report["userSid"]?.GetValue<string>() ?? Environment.UserName;
            TryWrite(Path.Combine(LocalDirectory, $"{name}.json"), ToJson(report));
        }
        if (folder != null)
        {
            if (AppConfig.IsUrl(folder))
            {
                Console.WriteLine(L.T($"Warnung: report.path '{folder}' ist eine URL - erwartet wird ein Ordner (lokal oder UNC). Kein Bericht dorthin.",
                    $"Warning: report.path '{folder}' is a URL - a folder (local or UNC) is expected. No report written there."));
                return;
            }
            var csv = options.Format == ReportFormat.Csv;
            TryWrite(Path.Combine(folder, $"{Environment.MachineName}.{(csv ? "csv" : "json")}"), csv ? ToCsv(report) : ToJson(report));
        }
    }

    /// <summary>Stellt den Bericht zusammen. Werte im neutralen Format (yyyy-MM-dd, Punkt), "n/a" und leer = null.</summary>
    public static JsonObject Build(AppConfig config, string configSource, IReadOnlyList<InfoLine>? panel) =>
        // Eine Schnittstelle: unabhaengig von der Sprache des Programms immer englisch.
        L.With(UiLanguage.English, () => BuildCore(config, configSource, panel));

    private static JsonObject BuildCore(AppConfig config, string configSource, IReadOnlyList<InfoLine>? panel)
    {
        // Eigener Resolver mit neutralem Format: format.* der Konfiguration gilt nur fuer die Anzeige.
        var resolver = new ValueResolver(config, new FormatConfig());
        string? Value(string token)
        {
            var value = resolver.Expand("{" + token + "}");
            return string.IsNullOrWhiteSpace(value) || value == ValueResolver.NotAvailable ? null : value;
        }

        var values = new JsonObject();
        foreach (var builtIn in ValueResolver.BuiltIns)
        {
            values[builtIn.Name] = Value(builtIn.Name);
        }

        var fields = new JsonObject();
        foreach (var name in config.Fields.Keys)
        {
            var key = name.Trim().Trim('{', '}');
            fields[key] = Value(key);
        }

        string? sid = null;
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            sid = identity.User?.Value;
        }
        catch
        {
            // ohne SID geht es auch - dann heisst die lokale Datei nach dem Benutzernamen
        }

        var report = new JsonObject
        {
            ["schema"] = SchemaVersion,
            ["source"] = "BGInfo-Reloaded",
            ["version"] = GitHubUpdater.CurrentVersion.ToString(),
            ["generated"] = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
            ["host"] = Environment.MachineName,
            ["fqdn"] = Value("fqdn"),
            ["user"] = $"{Environment.UserDomainName}\\{Environment.UserName}",
            ["userSid"] = sid,
            ["config"] = new JsonObject
            {
                ["source"] = configSource,
                ["version"] = config.Version,
                ["profile"] = config.ActiveProfile
            },
            ["values"] = values,
            ["fields"] = fields,
            ["drives"] = Drives()
        };
        if (panel != null)
        {
            report["panel"] = Panel(panel);
        }
        return report;
    }

    public static string ToJson(JsonObject report) => report.ToJsonString(WriteOptions);

    /// <summary>
    /// CSV mit zwei Spalten (Name;Wert), Semikolon wie in Excel mit deutschen Einstellungen. Werte als
    /// Pfad: "values.ram", "fields.Support", "drives.C.freeGB", "panel.3.Betriebssystem".
    /// </summary>
    public static string ToCsv(JsonObject report)
    {
        var text = new StringBuilder("name;value\r\n");
        void Row(string name, JsonNode? node)
        {
            switch (node)
            {
                case JsonObject obj:
                    foreach (var (key, child) in obj)
                    {
                        Row(name.Length == 0 ? key : $"{name}.{key}", child);
                    }
                    break;
                case JsonArray array:
                    for (var i = 0; i < array.Count; i++)
                    {
                        var label = array[i]?["drive"]?.GetValue<string>()?.TrimEnd(':') ?? (i + 1).ToString(CultureInfo.InvariantCulture);
                        Row($"{name}.{label}", array[i]);
                    }
                    break;
                default:
                    text.Append(Quote(name)).Append(';').Append(Quote(node?.ToString() ?? "")).Append("\r\n");
                    break;
            }
        }
        Row("", report);
        return text.ToString();
    }

    private static string Quote(string value) =>
        value.IndexOfAny(new[] { ';', '"', '\r', '\n' }) >= 0 ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;

    private static JsonArray Drives()
    {
        var drives = new JsonArray();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.DriveType != DriveType.Fixed || !drive.IsReady || drive.TotalSize <= 0)
                {
                    continue;
                }
                const double gb = 1024.0 * 1024 * 1024;
                drives.Add(new JsonObject
                {
                    ["drive"] = drive.Name.TrimEnd('\\'),
                    ["volume"] = drive.VolumeLabel,
                    ["fileSystem"] = drive.DriveFormat,
                    ["totalGB"] = Math.Round(drive.TotalSize / gb, 1),
                    ["freeGB"] = Math.Round(drive.AvailableFreeSpace / gb, 1),
                    ["usedPercent"] = Math.Round((drive.TotalSize - drive.TotalFreeSpace) * 100.0 / drive.TotalSize, 1)
                });
            }
            catch
            {
                // Laufwerk verschwunden oder nicht lesbar - weglassen
            }
        }
        return drives;
    }

    private static JsonArray Panel(IReadOnlyList<InfoLine> lines)
    {
        var result = new JsonArray();
        foreach (var line in lines)
        {
            if (line.Kind == LineKind.Section)
            {
                if (!line.Separator && line.Label.Length > 0)
                {
                    result.Add(new JsonObject { ["section"] = line.Label });
                }
                continue;
            }
            if (line.Kind is LineKind.Qr or LineKind.Image)
            {
                continue; // QR-Codes und Bilder stehen bewusst nicht im Bericht - sie tragen keinen eigenen Wert
            }
            result.Add(new JsonObject { ["label"] = line.Label, ["value"] = line.Value });
        }
        return result;
    }

    /// <summary>Erst daneben schreiben, dann umbenennen - wer die Datei liest, sieht nie eine halbe.</summary>
    private static void TryWrite(string file, string content)
    {
        var staged = file + ".new";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(staged, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(staged, file, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine(L.T($"Warnung: Inventar-Bericht '{file}' konnte nicht geschrieben werden: {ex.Message}",
                $"Warning: inventory report '{file}' could not be written: {ex.Message}"));
            try
            {
                File.Delete(staged);
            }
            catch
            {
                // Rest der Kopie - der naechste Lauf ueberschreibt ihn
            }
        }
    }
}
