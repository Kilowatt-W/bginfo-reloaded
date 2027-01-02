using System.Diagnostics;
using System.Runtime.Versioning;

namespace BgInfoReloaded;

/// <summary>Was ein Lauf von <see cref="FolderUpdater.Run"/> ergeben hat.</summary>
/// <param name="Changes">Anzahl geholter (bzw. bei "nur pruefen": verfuegbarer) Dateien.</param>
/// <param name="ConfigUpdated">Die BGInfo-Reloaded.json neben dem Programm wurde ersetzt.</param>
/// <param name="SelfUpdated">Das gerade laufende Programm wurde ersetzt - aktiv ab dem naechsten Start.</param>
/// <param name="Reachable">Der Update-Ordner war erreichbar.</param>
/// <param name="RestartPending">Das laufende Programm wurde schon frueher ersetzt und wartet nur noch auf einen Neustart.</param>
public sealed record FolderUpdateResult(int Changes, bool ConfigUpdated, bool SelfUpdated, bool Reachable, bool RestartPending = false);

/// <summary>
/// Selbst-Update aus einem Ordner (lokal oder UNC-Share), der in der Konfiguration unter
/// "update.path" steht. Laeuft in BGInfo-Reloaded.exe und im Editor gleich - verglichen wird immer
/// mit den Dateien im eigenen Programmordner, nicht mit dem laufenden Prozess. Was geholt wird,
/// bestimmen die Schalter in "update":
/// - program: BGInfo-Reloaded.exe, wenn die im Ordner eine hoehere Dateiversion hat (oder lokal fehlt).
/// - editor: BGInfo-Reloaded-Editor.exe, ebenfalls nach Dateiversion - aber nur dort, wo der Editor
///   schon neben der exe liegt (auf die Zielrechner wird er nicht verteilt).
/// - config: BGInfo-Reloaded.json, wenn die im Ordner neuer ist (Aenderungsdatum).
/// - backgrounds: background*.* und der Unterordner backgrounds\, jeweils wenn neuer oder noch nicht da.
/// Programme werden per "rename-then-replace" (siehe <see cref="ExecutableSwap"/>) getauscht - das
/// geht auch, waehrend sie laufen; die neue Fassung ist ab dem naechsten Start aktiv.
/// Fuer Umgebungen ohne Zugriff auf GitHub: der Admin legt die neuen Dateien auf den Share, die
/// Rechner holen sie sich selbst.
/// </summary>
[SupportedOSPlatform("windows")]
public static class FolderUpdater
{
    public const string MainExe = "BGInfo-Reloaded.exe";
    public const string EditorExe = "BGInfo-Reloaded-Editor.exe";
    public const string BackgroundPattern = "background*.*";
    public const string BackgroundFolder = "backgrounds";

    /// <summary>
    /// Prueft den Ordner und aktualisiert bei Bedarf. <paramref name="quiet"/> (automatische Pruefung
    /// bei jedem Lauf) meldet nur, wenn es etwas zu tun gibt oder etwas nicht stimmt. Meldungen gehen
    /// an <paramref name="log"/>, ohne Angabe an die Konsole (und damit ins Log).
    /// </summary>
    public static FolderUpdateResult Run(string folder, UpdateConfig options, bool checkOnly, bool quiet, Action<string>? log = null)
    {
        log ??= Console.WriteLine;
        ExecutableSwap.CleanupOldBinary();

        if (AppConfig.IsUrl(folder))
        {
            throw new InvalidOperationException(L.T(
                $"update.path '{folder}' ist eine URL - erwartet wird ein Ordner (lokal oder UNC-Share). " +
                "Fuer Updates aus GitHub-Releases: \"update.repo\" bzw. --update --repo <owner/name>.",
                $"update.path '{folder}' is a URL - a folder (local or UNC share) is expected. " +
                "For updates from GitHub releases: \"update.repo\" or --update --repo <owner/name>."));
        }

        var currentExe = Environment.ProcessPath
            ?? throw new InvalidOperationException(L.T("Konnte den eigenen Programmpfad nicht ermitteln.", "Could not determine the program's own path."));
        var ownDirectory = Path.GetDirectoryName(currentExe)!;

        if (!Directory.Exists(folder))
        {
            log(L.T($"Warnung: Update-Ordner '{folder}' ist nicht erreichbar - kein Update geprueft.", $"Warning: update folder '{folder}' is not reachable - no update checked."));
            return new FolderUpdateResult(0, false, false, Reachable: false);
        }
        if (string.Equals(Path.GetFullPath(folder).TrimEnd('\\'), ownDirectory.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
        {
            if (!quiet)
            {
                log(L.T($"Update-Ordner '{folder}' ist der eigene Programmordner - nichts zu tun.", $"Update folder '{folder}' is the program's own folder - nothing to do."));
            }
            return new FolderUpdateResult(0, false, false, Reachable: true);
        }

        if (!quiet)
        {
            log(L.T($"Update-Ordner: {folder}", $"Update folder: {folder}"));
        }

        var changes = 0;
        var selfUpdated = false;
        var configUpdated = false;
        var restartPending = false;
        // Das laufende Programm wurde in dieser Sitzung schon getauscht (die alte Fassung liegt als
        // .old daneben und ist noch gesperrt): nicht noch einmal versuchen. Seine Version laesst sich
        // dann auch nicht verlaesslich lesen - Windows liefert fuer den Pfad des laufenden Programms
        // die Angaben des geladenen, alten Abbilds.
        bool AlreadySwapped(string name)
        {
            if (!IsSelf(name, currentExe) || !File.Exists(currentExe + ".old"))
            {
                return false;
            }
            restartPending = true;
            if (!quiet)
            {
                log(L.T($"{name}: bereits aktualisiert - die neue Version wird mit dem naechsten Start aktiv.", $"{name}: already updated - the new version takes effect at the next start."));
            }
            return true;
        }
        if (options.Program && !AlreadySwapped(MainExe))
        {
            var done = UpdateExecutable(MainExe, folder, ownDirectory, onlyIfInstalled: false, checkOnly, quiet, log);
            changes += done;
            selfUpdated |= done > 0 && !checkOnly && IsSelf(MainExe, currentExe);
        }
        if (options.Editor && !AlreadySwapped(EditorExe))
        {
            var done = UpdateExecutable(EditorExe, folder, ownDirectory, onlyIfInstalled: true, checkOnly, quiet, log);
            changes += done;
            selfUpdated |= done > 0 && !checkOnly && IsSelf(EditorExe, currentExe);
        }
        if (options.Config)
        {
            var done = SyncFile(Path.Combine(folder, AppConfig.FileName), Path.Combine(ownDirectory, AppConfig.FileName), checkOnly, keepBackup: true, log, ValidateConfigFile);
            changes += done;
            configUpdated = done > 0 && !checkOnly;
        }
        if (options.Backgrounds)
        {
            changes += SyncBackgrounds(folder, ownDirectory, checkOnly, log);
        }

        if (!quiet && changes == 0)
        {
            log(L.T("Alles aktuell - nichts zu holen.", "Everything up to date - nothing to fetch."));
        }
        else if (checkOnly && changes > 0 && !quiet)
        {
            log(L.T("Nur geprueft - --update ohne --check-only holt die genannten Dateien.", "Only checked - --update without --check-only fetches the files listed."));
        }
        return new FolderUpdateResult(changes, configUpdated, selfUpdated, Reachable: true, restartPending);
    }

    private static bool IsSelf(string name, string currentExe) =>
        string.Equals(Path.GetFileName(currentExe), name, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Holt eine exe, wenn die im Ordner eine hoehere Dateiversion hat als die im Programmordner.
    /// <paramref name="onlyIfInstalled"/>: nur aktualisieren, wo sie schon liegt (Editor) - sonst wird
    /// eine fehlende exe auch neu hingelegt.
    /// </summary>
    private static int UpdateExecutable(string name, string folder, string ownDirectory, bool onlyIfInstalled, bool checkOnly, bool quiet, Action<string> log)
    {
        var local = Path.Combine(ownDirectory, name);
        var source = Path.Combine(folder, name);
        var installedHere = File.Exists(local);
        if (onlyIfInstalled && !installedHere)
        {
            return 0;
        }
        if (!File.Exists(source))
        {
            if (!onlyIfInstalled)
            {
                log(L.T($"Warnung: im Update-Ordner '{folder}' liegt keine {name}.", $"Warning: there is no {name} in the update folder '{folder}'."));
            }
            return 0;
        }

        var available = ReadVersion(source);
        var installed = installedHere ? ReadVersion(local) : null;
        var newer = available != null && (!installedHere || installed == null || available > installed);
        // Gleiche Version, aber eine andere Datei: zaehlt als neuer, wenn sie juenger ist UND eine andere
        // Groesse hat (ein neu gebauter Stand ohne erhoehte Versionsnummer). Nie bei aelterem Datum -
        // sonst wuerde ein alter Stand im Ordner einen neueren lokalen ersetzen.
        var rebuilt = !newer && installedHere && available != null && available == installed && IsNewerFile(source, local);
        newer |= rebuilt;
        if (!quiet || newer)
        {
            log(L.T($"{name}: installiert {(installedHere ? installed?.ToString() ?? "unbekannt" : "nicht vorhanden")}, verfuegbar {available?.ToString() ?? "unbekannt (keine Dateiversion)"}",
                    $"{name}: installed {(installedHere ? installed?.ToString() ?? "unknown" : "not present")}, available {available?.ToString() ?? "unknown (no file version)"}")
                + (rebuilt ? L.T(" - gleiche Version, aber neuere Datei (Datum und Groesse weichen ab)", " - same version, but newer file (date and size differ)") : ""));
        }
        if (!newer)
        {
            return 0;
        }
        if (checkOnly)
        {
            log(rebuilt ? L.T("  -> neuere Datei gleicher Version verfuegbar", "  -> newer file of the same version available") : L.T($"  -> neuere Version {available} verfuegbar", $"  -> newer version {available} available"));
            return 1;
        }

        // Erst vollstaendig neben das Ziel kopieren, dann tauschen: bricht die Verbindung zum Share
        // beim Kopieren ab, bleibt die vorhandene Version unangetastet. Der Tausch per Umbenennen
        // geht auch, wenn die exe gerade laeuft - als dieses oder als das andere Programm.
        var staged = local + ".new";
        try
        {
            File.Copy(source, staged, overwrite: true);
            // Geprueft wird die lokale Kopie, nicht die Datei auf dem Share - sonst koennte sie zwischen
            // Pruefen und Kopieren noch ausgetauscht werden.
            if (installedHere && RejectedSignature(local, staged) is { } reason)
            {
                log(L.T($"Warnung: {name} {available} aus '{folder}' NICHT eingespielt - {reason}.", $"Warning: {name} {available} from '{folder}' NOT installed - {reason}."));
                File.Delete(staged);
                return 0;
            }
            ExecutableSwap.Replace(local, staged);
            log(L.T($"  -> {name} auf {available} aktualisiert, aktiv ab dem naechsten Start", $"  -> {name} updated to {available}, active from the next start"));
            RunLog.NoteUpdate($"{name} {installed?.ToString() ?? "-"} -> {available} ({folder})");
            return 1;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log(L.T($"Warnung: {name} konnte nicht aktualisiert werden ({ex.Message}).", $"Warning: {name} could not be updated ({ex.Message})."));
            try
            {
                File.Delete(staged);
            }
            catch
            {
                // Rest der Kopie - stoert nicht, der naechste Versuch ueberschreibt sie
            }
            return 0;
        }
    }

    /// <summary>
    /// Ist die installierte exe gueltig signiert, muss die neue es auch sein - und vom selben Herausgeber
    /// (gleiches Zertifikats-Subject, so bleibt ein erneuertes Zertifikat gleichen Namens gueltig). Sonst
    /// koennte jeder, der in den Update-Ordner schreibt, eine beliebige exe verteilen. Eine unsignierte
    /// Installation (z. B. aus einem GitHub-Release) nimmt weiter jede Fassung an. Liefert den Grund
    /// der Ablehnung oder null.
    /// </summary>
    private static string? RejectedSignature(string installed, string candidate)
    {
        var installedSigner = CodeSignature.ValidSigner(installed);
        if (installedSigner == null)
        {
            return null;
        }
        var candidateSigner = CodeSignature.ValidSigner(candidate);
        if (candidateSigner == null)
        {
            return CodeSignature.AnySigner(candidate) is { } invalid
                ? L.T($"ihre Signatur ({invalid}) ist ungueltig oder nicht vertrauenswuerdig; die installierte ist signiert von {installedSigner}",
                    $"its signature ({invalid}) is invalid or not trusted; the installed one is signed by {installedSigner}")
                : L.T($"sie ist nicht signiert, die installierte schon ({installedSigner})", $"it is not signed, but the installed one is ({installedSigner})");
        }
        return string.Equals(candidateSigner, installedSigner, StringComparison.OrdinalIgnoreCase)
            ? null
            : L.T($"sie ist von {candidateSigner} signiert, die installierte von {installedSigner}", $"it is signed by {candidateSigner}, the installed one by {installedSigner}");
    }

    private static int SyncBackgrounds(string folder, string ownDirectory, bool checkOnly, Action<string> log)
    {
        var changes = 0;
        foreach (var source in Directory.GetFiles(folder, BackgroundPattern))
        {
            changes += SyncFile(source, Path.Combine(ownDirectory, Path.GetFileName(source)), checkOnly, keepBackup: false, log);
        }

        var sourceFolder = Path.Combine(folder, BackgroundFolder);
        if (Directory.Exists(sourceFolder))
        {
            foreach (var source in Directory.GetFiles(sourceFolder))
            {
                changes += SyncFile(source, Path.Combine(ownDirectory, BackgroundFolder, Path.GetFileName(source)), checkOnly, keepBackup: false, log);
            }
        }
        return changes;
    }

    /// <summary>
    /// Holt eine Datei, wenn es sie lokal noch nicht gibt oder die im Ordner neuer ist. Das
    /// Aenderungsdatum bleibt beim Kopieren erhalten - danach gelten beide als gleich. Eine lokal
    /// neuere Datei wird nicht ueberschrieben, und nichts wird geloescht.
    /// </summary>
    private static int SyncFile(string source, string target, bool checkOnly, bool keepBackup, Action<string> log, Func<string, string?>? validate = null)
    {
        if (!File.Exists(source))
        {
            return 0;
        }

        var exists = File.Exists(target);
        // 2 Sekunden Toleranz: Dateisysteme speichern Zeiten unterschiedlich genau.
        if (exists && File.GetLastWriteTimeUtc(source) <= File.GetLastWriteTimeUtc(target).AddSeconds(2))
        {
            return 0;
        }

        var name = Path.GetFileName(target);
        if (checkOnly)
        {
            log(L.T($"{name}: {(exists ? "neuere Fassung" : "neu")} im Update-Ordner", $"{name}: {(exists ? "newer version" : "new")} in the update folder"));
            return 1;
        }

        // Erst vollstaendig neben das Ziel kopieren (und pruefen), dann umbenennen: eine abgebrochene oder
        // kaputte Datei vom Share ersetzt so nie die lokale.
        var staged = target + ".new";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, staged, overwrite: true);
            if (validate?.Invoke(staged) is { } problem)
            {
                File.Delete(staged);
                log(L.T($"Warnung: {name} aus dem Update-Ordner NICHT übernommen - {problem}", $"Warning: {name} from the update folder NOT applied - {problem}"));
                return 0;
            }
            if (exists && keepBackup)
            {
                File.Copy(target, target + ".bak", overwrite: true);
            }
            File.Move(staged, target, overwrite: true);
            log(L.T($"{name} {(exists ? "aktualisiert" : "geholt")}{(exists && keepBackup ? $" (vorherige Fassung: {name}.bak)" : "")}.",
                $"{name} {(exists ? "updated" : "fetched")}{(exists && keepBackup ? $" (previous version: {name}.bak)" : "")}."));
            RunLog.NoteUpdate($"{name} ({source})");
            return 1;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log(L.T($"Warnung: {name} konnte nicht geholt werden ({ex.Message}).", $"Warning: {name} could not be fetched ({ex.Message})."));
            try
            {
                File.Delete(staged);
            }
            catch
            {
                // Rest der Kopie - der naechste Versuch ueberschreibt sie
            }
            return 0;
        }
    }

    /// <summary>Null, wenn die Datei eine lesbare Konfiguration ist, sonst der Fehler.</summary>
    private static string? ValidateConfigFile(string file)
    {
        try
        {
            AppConfig.FromJson(File.ReadAllText(file), file);
            return null;
        }
        catch (InvalidOperationException ex)
        {
            return ex.Message;
        }
    }

    /// <summary>Juengeres Aenderungsdatum (mit 2 Sekunden Toleranz) und andere Groesse als die lokale Datei.</summary>
    private static bool IsNewerFile(string source, string local)
    {
        var sourceInfo = new FileInfo(source);
        var localInfo = new FileInfo(local);
        return sourceInfo.Length != localInfo.Length && sourceInfo.LastWriteTimeUtc > localInfo.LastWriteTimeUtc.AddSeconds(2);
    }

    private static Version? ReadVersion(string file)
    {
        var info = FileVersionInfo.GetVersionInfo(file);
        return Version.TryParse(info.FileVersion, out var version) ? version : null;
    }
}
