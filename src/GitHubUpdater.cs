using System.Diagnostics;
using System.Net.Http.Headers;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text.Json;

namespace BgInfoReloaded;

/// <summary>
/// Selbst-Update direkt aus einem GitHub-Repository: sucht das hoechste passende Release, laedt die dort
/// hinterlegte BGInfo-Reloaded.exe herunter und ersetzt die laufende Programmdatei.
///
/// Funktioniert nach dem klassischen "rename-then-replace"-Trick: Auf Windows kann man die Datei
/// eines gerade laufenden Prozesses umbenennen (das Image liegt schon im Speicher), einfach
/// ueberschreiben geht dagegen nicht. Also: aktuelle exe -> BGInfo-Reloaded.exe.old, neue Datei an ihre
/// Stelle. Der naechste Start (naechster Anmelde-/Refresh-Task) laeuft dann automatisch mit der neuen
/// Version; die .old-Datei wird beim naechsten Lauf aufgeraeumt.
///
/// Erwartet ein GitHub-Release mit einem Asset, das exakt "BGInfo-Reloaded.exe" heisst, und einen Tag
/// wie "v1.2.0", "1.2.0" oder "bginfo-reloaded-v1.2.0". Die letzte Form kommt aus dem gemeinsamen
/// Release-Repository (<see cref="UpdateConfig.DefaultRepo"/>), in dem auch Releases anderer Werkzeuge
/// liegen - deshalb gilt nicht "latest" von GitHub, sondern das hoechste Release mit passendem Tag.
/// </summary>
[SupportedOSPlatform("windows")]
public static class GitHubUpdater
{
    private const string AssetName = "BGInfo-Reloaded.exe";

    /// <summary>Der Editor haengt als weiteres Asset am Release; geholt wird er nur, wo er schon neben der exe liegt.</summary>
    private const string EditorAssetName = FolderUpdater.EditorExe;

    /// <summary>Tag-Vorsatz im gemeinsamen Release-Repository (release.yml: "bginfo-reloaded-v&lt;Version&gt;").</summary>
    public const string ReleaseTagPrefix = "bginfo-reloaded-";

    /// <summary>
    /// Abstand der automatischen Pruefung (update.auto ohne update.path). Unter 24 h, damit die Anmeldung am
    /// naechsten Morgen wieder prueft.
    /// </summary>
    public static readonly TimeSpan AutomaticInterval = TimeSpan.FromHours(20);

    /// <summary>Seiten der Release-Liste, die hoechstens durchsucht werden (je 100 Releases, neueste zuerst).</summary>
    private const int MaxReleasePages = 3;

    /// <summary>
    /// "https://github.com/owner/name", "github.com/owner/name.git" oder "owner/name" -> "owner/name".
    /// </summary>
    public static string NormalizeRepo(string repo)
    {
        var text = repo.Trim();
        foreach (var prefix in new[] { "https://", "http://", "www.", "github.com/" })
        {
            if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                text = text[prefix.Length..];
            }
        }
        text = text.Trim('/');
        if (text.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
        {
            text = text[..^4];
        }
        // Nur owner/name - was dahinter steht (/releases, /tree/main ...), gehoert nicht dazu.
        var parts = text.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 ? $"{parts[0]}/{parts[1]}" : text;
    }

    public static string ConfigPath => Path.Combine(WallpaperState.StateDirectory, "update.json");

    /// <summary>Zeitpunkt der letzten automatischen Pruefung (auch einer gescheiterten - sonst fragte jeder Lauf erneut).</summary>
    public static string AutomaticStatePath => Path.Combine(WallpaperState.StateDirectory, "github-update-check.txt");

    /// <summary>"update.repo" der Konfiguration, oder null, wenn kein Update aus GitHub gewuenscht ist ("").</summary>
    public static string? ConfiguredRepo(UpdateConfig update) =>
        string.IsNullOrWhiteSpace(update.Repo) ? null : update.Repo.Trim();

    /// <summary>
    /// Automatisches Update aus "update.repo" (update.auto ohne update.path): hoechstens alle
    /// <see cref="AutomaticInterval"/>, beachtet update.program/editor und schreibt nur bei einer Aenderung
    /// ins Log. Fehler gehen als Ausnahme an den Aufrufer, der sie als Warnung ausgibt.
    /// </summary>
    /// <returns>true, wenn geprueft wurde; false, wenn die letzte Pruefung noch zu jung ist.</returns>
    public static bool RunAutomatic(UpdateConfig update, string repo)
    {
        var now = DateTime.UtcNow;
        // Eine Zeit in der Zukunft (Uhr zurueckgestellt) zaehlt nicht - sonst pruefte der Rechner nie wieder.
        if (ReadLastAutomaticCheck() is { } last && last <= now && now - last < AutomaticInterval)
        {
            return false;
        }
        try
        {
            Directory.CreateDirectory(WallpaperState.StateDirectory);
            File.WriteAllText(AutomaticStatePath, now.ToString("o"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Ohne Merkdatei fragte jeder Lauf GitHub - dann lieber gar nicht automatisch.
            throw new InvalidOperationException(L.T($"Zeitpunkt der Prüfung nicht speicherbar ({ex.Message}).",
                $"Cannot store the time of the check ({ex.Message})."));
        }
        RunAsync(null, checkOnly: false, repo, automatic: update).GetAwaiter().GetResult();
        return true;
    }

    private static DateTime? ReadLastAutomaticCheck()
    {
        try
        {
            return File.Exists(AutomaticStatePath)
                && DateTime.TryParse(File.ReadAllText(AutomaticStatePath).Trim(), null,
                    System.Globalization.DateTimeStyles.RoundtripKind, out var value)
                ? value.ToUniversalTime() : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <param name="repoArg">Mit --repo angegeben; wird fuer spaetere Aufrufe gemerkt.</param>
    /// <param name="configuredRepo">"update.repo" aus der Konfiguration - gilt vor dem gemerkten Repository.</param>
    /// <param name="automatic">Gesetzt beim automatischen Update: dann nur Meldungen bei einer Aenderung, und
    /// update.program/editor gelten wie beim Update aus einem Ordner.</param>
    public static async Task RunAsync(string? repoArg, bool checkOnly, string? configuredRepo = null, UpdateConfig? automatic = null)
    {
        ExecutableSwap.CleanupOldBinary();
        var quiet = automatic != null;
        void Say(string text)
        {
            if (!quiet)
            {
                Console.WriteLine(text);
            }
        }

        var repo = repoArg ?? configuredRepo ?? LoadStoredRepo()
            ?? throw new InvalidOperationException(L.T(
                "Keine Update-Quelle angegeben. In der Konfiguration \"update.path\" (Ordner) oder " +
                "\"update.repo\" (GitHub, owner/name) eintragen - oder einmalig mit --repo <owner/name> " +
                "aufrufen, z.B. --update --repo meinorg/bginfo-reloaded (wird danach gemerkt).",
                "No update source specified. Set \"update.path\" (folder) or \"update.repo\" (GitHub, owner/name) " +
                "in the configuration - or call once with --repo <owner/name>, " +
                "e.g. --update --repo myorg/bginfo-reloaded (remembered afterwards)."));

        if (repoArg != null)
        {
            SaveStoredRepo(repoArg);
        }
        repo = NormalizeRepo(repo);

        Say(L.T($"Pruefe GitHub-Repository '{repo}' auf ein neueres Release...", $"Checking GitHub repository '{repo}' for a newer release..."));

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("BGInfo-Reloaded", CurrentVersion.ToString()));
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));

        var release = await FindReleaseAsync(http, repo);
        var tagName = release.GetProperty("tag_name").GetString() ?? "";
        var remoteVersion = ParseVersion(tagName);

        Say(L.T($"Installiert: {CurrentVersion}  |  Verfuegbar: {remoteVersion} ({tagName})", $"Installed: {CurrentVersion}  |  Available: {remoteVersion} ({tagName})"));

        JsonElement? Asset(string name)
        {
            foreach (var asset in release.GetProperty("assets").EnumerateArray())
            {
                if (string.Equals(asset.GetProperty("name").GetString(), name, StringComparison.OrdinalIgnoreCase))
                {
                    return asset;
                }
            }
            return null;
        }

        // Der Editor wird nur aktualisiert, wo er schon neben der exe liegt - wie beim Update aus einem Ordner.
        var ownDirectory = Path.GetDirectoryName(Environment.ProcessPath ?? "") ?? "";
        var editorPath = Path.Combine(ownDirectory, EditorAssetName);
        Version? editorVersion = null;
        if (File.Exists(editorPath) && automatic?.Editor != false)
        {
            editorVersion = Version.TryParse(FileVersionInfo.GetVersionInfo(editorPath).FileVersion, out var parsed) ? parsed : new Version(0, 0);
            Say(L.T($"{EditorAssetName}: installiert {editorVersion}", $"{EditorAssetName}: installed {editorVersion}"));
        }

        var programNewer = remoteVersion != null && remoteVersion > CurrentVersion && automatic?.Program != false;
        var editorNewer = remoteVersion != null && editorVersion != null && remoteVersion > editorVersion;
        var editorAsset = editorNewer ? Asset(EditorAssetName) : null;
        if (editorNewer && editorAsset == null)
        {
            Say(L.T($"Hinweis: Release {tagName} enthaelt keine {EditorAssetName} - der Editor bleibt, wie er ist.",
                $"Note: release {tagName} contains no {EditorAssetName} - the editor stays as it is."));
            editorNewer = false;
        }

        if (!programNewer && !editorNewer)
        {
            Say(L.T("Bereits aktuell - kein Update noetig.", "Already up to date - no update needed."));
            return;
        }

        if (checkOnly)
        {
            Console.WriteLine(L.T("Neueres Release verfuegbar (nur geprueft, --update ohne --check-only installiert es).",
                "Newer release available (only checked, --update without --check-only installs it)."));
            return;
        }

        if (programNewer)
        {
            // FindReleaseAsync nimmt nur Releases, die diese Datei enthalten.
            var asset = Asset(AssetName)!.Value;
            Console.WriteLine(L.T($"Lade {AssetName} {tagName} aus '{repo}' herunter...", $"Downloading {AssetName} {tagName} from '{repo}'..."));
            // Neben die eigene exe laden, nicht nach %TEMP%: dort bekaeme die Datei die Rechte des
            // Benutzer-Temp-Ordners (andere Benutzer koennten sie nicht starten), und der Tausch waere auf
            // einem anderen Laufwerk kein einfaches Umbenennen.
            var ownExe = Environment.ProcessPath
                ?? throw new InvalidOperationException(L.T("Konnte den eigenen Programmpfad nicht ermitteln.", "Could not determine the program's own path."));
            var staged = ownExe + ".new";
            await DownloadAsync(http, asset, staged);

            ExecutableSwap.ReplaceRunningExecutable(staged);
            Console.WriteLine(L.T($"{AssetName} auf {tagName} aktualisiert. Wird beim naechsten Start dieser exe aktiv.",
                $"{AssetName} updated to {tagName}. Takes effect at the next start of this exe."));
            RunLog.NoteUpdate($"{AssetName} -> {tagName} (GitHub)");
        }

        if (editorNewer)
        {
            Console.WriteLine(L.T($"Lade {EditorAssetName} {tagName} herunter...", $"Downloading {EditorAssetName} {tagName}..."));
            var staged = editorPath + ".new";
            try
            {
                await DownloadAsync(http, editorAsset!.Value, staged);
                // Umbenennen statt ueberschreiben: der Editor laeuft meist gerade (er hat das Update ausgeloest).
                ExecutableSwap.Replace(editorPath, staged);
                Console.WriteLine(L.T($"{EditorAssetName} auf {tagName} aktualisiert. Wird beim naechsten Start des Editors aktiv.",
                    $"{EditorAssetName} updated to {tagName}. Takes effect at the next start of the editor."));
                RunLog.NoteUpdate($"{EditorAssetName} -> {tagName} (GitHub)");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or HttpRequestException or InvalidDataException or TaskCanceledException)
            {
                Console.WriteLine(L.T($"Warnung: {EditorAssetName} konnte nicht aktualisiert werden ({ex.Message}).", $"Warning: {EditorAssetName} could not be updated ({ex.Message})."));
            }
        }
    }

    /// <summary>
    /// Das Release mit der hoechsten Version, dessen Tag zu diesem Programm gehoert (<see cref="ParseVersion"/>)
    /// und das die exe enthaelt - ohne Entwuerfe und Vorabversionen. Durchsucht die neuesten Releases
    /// (hoechstens <see cref="MaxReleasePages"/> Seiten) und hoert nach der ersten Seite mit Treffer auf.
    /// </summary>
    private static async Task<JsonElement> FindReleaseAsync(HttpClient http, string repo)
    {
        JsonElement? best = null;
        Version? bestVersion = null;
        for (var page = 1; page <= MaxReleasePages && best == null; page++)
        {
            string json;
            try
            {
                json = await http.GetStringAsync($"https://api.github.com/repos/{repo}/releases?per_page=100&page={page}");
            }
            catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                throw new InvalidOperationException(L.T(
                    $"GitHub kennt unter '{repo}' kein oeffentliches Repository (Antwort 404). " +
                    "Schreibweise pruefen (owner/name); ein privates Repository ist ohne Anmeldung nicht erreichbar.",
                    $"GitHub knows no public repository at '{repo}' (response 404). " +
                    "Check the spelling (owner/name); a private repository cannot be reached without signing in."));
            }
            catch (HttpRequestException ex) when (ex.StatusCode is System.Net.HttpStatusCode.Forbidden or System.Net.HttpStatusCode.TooManyRequests)
            {
                throw new InvalidOperationException(L.T(
                    $"GitHub lehnt die Abfrage ab (Antwort {(int)ex.StatusCode}) - meist ist das Limit fuer anonyme Abfragen " +
                    "dieses Internet-Anschlusses (60 je Stunde) erreicht. Spaeter erneut versuchen.",
                    $"GitHub refuses the request (response {(int)ex.StatusCode}) - usually the limit for anonymous requests " +
                    "of this internet connection (60 per hour) is reached. Try again later."));
            }

            using var doc = JsonDocument.Parse(json);
            var count = 0;
            foreach (var release in doc.RootElement.EnumerateArray())
            {
                count++;
                if ((release.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True)
                    || (release.TryGetProperty("prerelease", out var pre) && pre.ValueKind == JsonValueKind.True))
                {
                    continue;
                }
                var version = ParseVersion(release.GetProperty("tag_name").GetString() ?? "");
                if (version == null || (bestVersion != null && version <= bestVersion)
                    || !release.GetProperty("assets").EnumerateArray().Any(a =>
                        string.Equals(a.GetProperty("name").GetString(), AssetName, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }
                best = release.Clone();
                bestVersion = version;
            }
            if (count < 100)
            {
                break;
            }
        }
        return best ?? throw new InvalidOperationException(L.T(
            $"In '{repo}' gibt es kein Release von BGInfo-Reloaded (Tag v<Version> oder {ReleaseTagPrefix}v<Version> mit {AssetName}).",
            $"'{repo}' has no release of BGInfo-Reloaded (tag v<version> or {ReleaseTagPrefix}v<version> with {AssetName})."));
    }

    /// <summary>
    /// Laedt ein Asset nach <paramref name="target"/>. Die Datei wird vor dem Herunterladen angelegt - ist der
    /// Programmordner nicht beschreibbar, wird gar nicht erst geladen. Nennt GitHub eine SHA-256-Pruefsumme
    /// ("digest"), muss sie passen; sonst wird die Datei verworfen.
    /// </summary>
    private static async Task DownloadAsync(HttpClient http, JsonElement asset, string target)
    {
        var url = asset.GetProperty("browser_download_url").GetString()
            ?? throw new InvalidDataException(L.T("Asset ohne Download-Adresse.", "Asset without a download address."));
        string? expected = null;
        if (asset.TryGetProperty("digest", out var digest) && digest.ValueKind == JsonValueKind.String
            && digest.GetString() is { } text && text.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
        {
            expected = text["sha256:".Length..];
        }
        try
        {
            using var cancel = new CancellationTokenSource(TimeSpan.FromMinutes(10));
            string actual;
            await using (var file = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancel.Token);
                response.EnsureSuccessStatusCode();
                await using var stream = await response.Content.ReadAsStreamAsync(cancel.Token);
                using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buffer = new byte[81920];
                int read;
                while ((read = await stream.ReadAsync(buffer, cancel.Token)) > 0)
                {
                    sha.AppendData(buffer, 0, read);
                    await file.WriteAsync(buffer.AsMemory(0, read), cancel.Token);
                }
                actual = Convert.ToHexString(sha.GetHashAndReset());
            }
            if (expected != null && !string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException(L.T(
                    $"Prüfsumme der heruntergeladenen Datei passt nicht zum Release (erwartet {expected}, erhalten {actual}).",
                    $"Checksum of the downloaded file does not match the release (expected {expected}, got {actual})."));
            }
        }
        catch
        {
            try
            {
                File.Delete(target);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Bleibt liegen; der naechste Versuch legt die Datei neu an.
            }
            throw;
        }
    }

    /// <summary>
    /// Version aus dem Tag: "v1.2.0", "1.2.0" oder "bginfo-reloaded-v1.2.0". Tags anderer Werkzeuge im
    /// selben Repository ("openboox-v0.2.21") ergeben null und werden uebergangen.
    /// </summary>
    public static Version? ParseVersion(string tagName)
    {
        var cleaned = tagName.Trim();
        if (cleaned.StartsWith(ReleaseTagPrefix, StringComparison.OrdinalIgnoreCase))
        {
            cleaned = cleaned[ReleaseTagPrefix.Length..];
        }
        cleaned = cleaned.TrimStart('v', 'V');
        return Version.TryParse(cleaned, out var v) ? v : null;
    }

    private static string? LoadStoredRepo()
    {
        if (!File.Exists(ConfigPath))
        {
            return null;
        }
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(ConfigPath));
            return doc.RootElement.TryGetProperty("repo", out var el) ? el.GetString() : null;
        }
        catch
        {
            return null;
        }
    }

    private static void SaveStoredRepo(string repo)
    {
        Directory.CreateDirectory(WallpaperState.StateDirectory);
        File.WriteAllText(ConfigPath, JsonSerializer.Serialize(new { repo }));
    }

    public static Version CurrentVersion =>
        typeof(GitHubUpdater).Assembly.GetName().Version ?? new Version(1, 0, 0, 0);
}
