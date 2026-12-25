using System.Net;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace BgInfoReloaded;

/// <summary>
/// {http:URL|$.pfad}: ein Wert aus einer HTTP-Antwort - ohne "|" der ganze Text (erste nicht-leere
/// Zeile), mit "|$.a.b[0].c" ein Wert aus JSON. Je Lauf wird jede Adresse hoechstens einmal abgerufen
/// (Cache im <see cref="ValueResolver"/>). Ist die Quelle nicht erreichbar, gilt der zuletzt gelesene Wert
/// (http-cache.json im Zustandsordner, unbefristet); ohne einen solchen "n/a". Eine HTML-Antwort
/// (Captive-Portal, Anmeldeseite) gilt als nicht erreichbar. Die Windows-Anmeldung geht nur an Hosts aus
/// http.windowsAuth.
/// </summary>
[SupportedOSPlatform("windows")]
public static class HttpTags
{
    private static string CacheFile => Path.Combine(WallpaperState.StateDirectory, "http-cache.json");

    private static readonly object CacheLock = new();

    /// <summary>Trennt "URL|$.pfad" am letzten "|", hinter dem ein JSON-Pfad ($...) steht.</summary>
    public static (string Url, string? Path) Split(string argument)
    {
        var bar = argument.LastIndexOf('|');
        if (bar > 0 && argument[(bar + 1)..].TrimStart().StartsWith('$'))
        {
            return (argument[..bar].Trim(), argument[(bar + 1)..].Trim());
        }
        return (argument.Trim(), null);
    }

    /// <summary>
    /// Liest den Wert; <paramref name="bodies"/> haelt die Antworten dieses Laufs (null = Abruf gescheitert).
    /// </summary>
    public static string Read(string argument, HttpConfig? settings, Dictionary<string, string?> bodies)
    {
        var (url, path) = Split(argument);
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return ValueResolver.NotAvailable;
        }

        if (!bodies.TryGetValue(url, out var body))
        {
            body = Fetch(uri, settings ?? new HttpConfig());
            bodies[url] = body;
        }

        var key = CacheKey(url, path);
        if (body != null)
        {
            var value = path == null ? FirstLine(body) : SelectJson(body, path);
            if (value != null)
            {
                Remember(key, value);
                return value;
            }
            // JSON unlesbar oder Pfad gibt es nicht: kein alter Wert - der waere nicht mehr der richtige.
            return ValueResolver.NotAvailable;
        }
        return Recall(key) ?? ValueResolver.NotAvailable;
    }

    private static string? Fetch(Uri uri, HttpConfig settings)
    {
        var windowsAuth = UsesWindowsAuth(uri.Host, settings);
        try
        {
            using var handler = new HttpClientHandler
            {
                UseDefaultCredentials = windowsAuth,
                // Mit Anmeldung keine Weiterleitung - sonst ginge sie womoeglich an einen anderen Host.
                AllowAutoRedirect = !windowsAuth
            };
            using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(Math.Clamp(settings.TimeoutSeconds, 1, 120)) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd($"BGInfo-Reloaded/{GitHubUpdater.CurrentVersion}");
            using var response = http.GetAsync(uri).GetAwaiter().GetResult();
            if (!response.IsSuccessStatusCode)
            {
                Console.WriteLine(L.T($"Warnung: {{http:{Describe(uri)}}} antwortet mit {(int)response.StatusCode} {response.ReasonPhrase}.",
                    $"Warning: {{http:{Describe(uri)}}} responds with {(int)response.StatusCode} {response.ReasonPhrase}."));
                return null;
            }
            if (response.Content.Headers.ContentType?.MediaType is { } mediaType && mediaType.Contains("html", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine(L.T($"Warnung: {{http:{Describe(uri)}}} liefert eine HTML-Seite ({mediaType}) - gilt als nicht erreichbar.",
                    $"Warning: {{http:{Describe(uri)}}} returns an HTML page ({mediaType}) - treated as unreachable."));
                return null;
            }
            return response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException or IOException)
        {
            Console.WriteLine(L.T($"Warnung: {{http:{Describe(uri)}}} nicht erreichbar: {(ex is TaskCanceledException ? "Zeitlimit" : ex.Message)} - es gilt der zuletzt gelesene Wert (falls vorhanden).",
                $"Warning: {{http:{Describe(uri)}}} unreachable: {(ex is TaskCanceledException ? "timeout" : ex.Message)} - the last value read applies (if any)."));
            return null;
        }
    }

    /// <summary>Adresse fuer das Log - ohne Abfrageteil, der koennte ein Token enthalten.</summary>
    private static string Describe(Uri uri) => uri.GetLeftPart(UriPartial.Path);

    public static bool UsesWindowsAuth(string host, HttpConfig settings) =>
        settings.WindowsAuth?.Any(pattern => HostsConfig.Matches(pattern, host)) == true;

    private static string? FirstLine(string body) =>
        body.Split('\n').Select(line => line.Trim()).FirstOrDefault(line => line.Length > 0) ?? "";

    private static readonly Regex PathPart = new(@"\G(?:\.([^.\[\]]+)|\[(\d+)\]|\[['""]([^'""]+)['""]\])", RegexOptions.Compiled);

    /// <summary>
    /// Einfacher JSON-Pfad: $, $.a.b, $.liste[0].name, $['mit punkt']. Text ohne Anfuehrungszeichen,
    /// Zahlen und true/false wie geschrieben, Objekte und Listen als JSON, null als leerer Text. Null, wenn
    /// die Antwort kein JSON ist oder der Pfad nicht existiert.
    /// </summary>
    public static string? SelectJson(string body, string path)
    {
        JsonNode? node;
        try
        {
            node = JsonNode.Parse(body);
        }
        catch (JsonException)
        {
            return null;
        }
        var rest = path.Trim();
        if (!rest.StartsWith('$'))
        {
            return null;
        }
        rest = rest[1..];
        var position = 0;
        while (position < rest.Length)
        {
            var match = PathPart.Match(rest, position);
            if (!match.Success)
            {
                return null;
            }
            position += match.Length;
            if (match.Groups[2].Success)
            {
                if (node is not JsonArray array || !int.TryParse(match.Groups[2].Value, out var index) || index >= array.Count)
                {
                    return null;
                }
                node = array[index];
            }
            else
            {
                var name = match.Groups[1].Success ? match.Groups[1].Value : match.Groups[3].Value;
                if (node is not JsonObject obj)
                {
                    return null;
                }
                // Gross-/Kleinschreibung wie geschrieben, sonst die erste passende ohne Ruecksicht darauf.
                if (!obj.TryGetPropertyValue(name, out var child))
                {
                    var key = obj.Select(p => p.Key).FirstOrDefault(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase));
                    if (key == null)
                    {
                        return null;
                    }
                    child = obj[key];
                }
                node = child;
            }
        }
        return node switch
        {
            null => "",
            JsonValue value when value.TryGetValue<string>(out var text) => text,
            JsonValue value => value.ToJsonString(),
            _ => node.ToJsonString()
        };
    }

    // Schluessel als Hash: Adressen koennen Zugangsdaten im Abfrageteil tragen.
    private static string CacheKey(string url, string? path) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url + "\n" + (path ?? "")))).ToLowerInvariant();

    private static Dictionary<string, string> LoadCache()
    {
        try
        {
            return File.Exists(CacheFile)
                ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(CacheFile)) ?? new()
                : new();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new();
        }
    }

    private static void Remember(string key, string value)
    {
        lock (CacheLock)
        {
            try
            {
                var cache = LoadCache();
                if (cache.TryGetValue(key, out var old) && old == value)
                {
                    return;
                }
                cache[key] = value;
                Directory.CreateDirectory(WallpaperState.StateDirectory);
                var temp = CacheFile + ".tmp";
                File.WriteAllText(temp, JsonSerializer.Serialize(cache));
                File.Move(temp, CacheFile, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Ohne Cache geht es auch - beim naechsten Ausfall dann eben "n/a".
            }
        }
    }

    private static string? Recall(string key)
    {
        lock (CacheLock)
        {
            if (LoadCache().TryGetValue(key, out var value))
            {
                return value;
            }
            return null;
        }
    }
}
