using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace BgInfoReloaded;

/// <summary>
/// --lockscreen: das Panel auf den Sperrbildschirm. Gerendert wird mit lockScreen.profile in der festen
/// Aufloesung lockScreen.resolution (der Task laeuft als SYSTEM und kennt keinen Bildschirm eines
/// Benutzers) in eine Datei unter %ProgramData%\BGInfo-Reloaded\lockscreen - je Lauf mit neuem Namen,
/// sonst laedt Windows das Bild nicht neu. Gesetzt wird ueber den PersonalizationCSP-Schluessel
/// (HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\PersonalizationCSP) - dafuer braucht es
/// Administratorrechte, und Windows wertet ihn nur in Enterprise/Education (und neueren Pro-Fassungen)
/// aus. Ist der Sperrbildschirm per Gruppenrichtlinie vorgegeben, bleibt alles, wie es ist.
/// </summary>
[SupportedOSPlatform("windows")]
public static class LockScreen
{
    private const string CspKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\PersonalizationCSP";
    private const string PolicyKey = @"SOFTWARE\Policies\Microsoft\Windows\Personalization";

    public static string OutputDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "BGInfo-Reloaded", "lockscreen");

    /// <summary>"1920x1080" -> (1920, 1080); unlesbar -> Fehler mit klarer Meldung.</summary>
    public static (int Width, int Height) ParseResolution(string? text)
    {
        var match = Regex.Match(text ?? "", @"^\s*(\d{3,5})\s*[xX×]\s*(\d{3,5})\s*$");
        if (!match.Success)
        {
            throw new ArgumentException(L.T($"lockScreen.resolution '{text}' ist keine Auflösung wie 1920x1080.", $"lockScreen.resolution '{text}' is not a resolution like 1920x1080."));
        }
        return (int.Parse(match.Groups[1].Value), int.Parse(match.Groups[2].Value));
    }

    /// <summary>Gibt die Gruppenrichtlinie ein Sperrbild vor? Dann deren Pfad, sonst null.</summary>
    public static string? PolicyImage()
    {
        using var key = Registry.LocalMachine.OpenSubKey(PolicyKey);
        return key?.GetValue("LockScreenImage") is string { Length: > 0 } path ? path : null;
    }

    /// <summary>
    /// Rendert und setzt den Sperrbildschirm; mit <paramref name="previewPath"/> nur rendern (keine Rechte
    /// noetig, setzt nichts). Rueckgabe: Exit-Code.
    /// </summary>
    public static int Run(string? configSource, string? previewPath)
    {
        var preview = previewPath != null;
        if (!preview && PolicyImage() is { } policy)
        {
            Console.WriteLine(L.T($"Warnung: der Sperrbildschirm ist per Gruppenrichtlinie vorgegeben ({policy}) - BGInfo-Reloaded setzt ihn nicht.",
                $"Warning: the lock screen is set by group policy ({policy}) - BGInfo-Reloaded does not set it."));
            return 0;
        }

        var (config, loadedFrom) = AppConfig.Load(configSource, lockScreen: true);
        Console.WriteLine(L.T($"Konfiguration: {loadedFrom}", $"Configuration: {loadedFrom}"));
        var settings = config.LockScreen ?? new LockScreenConfig();
        var (width, height) = ParseResolution(settings.Resolution);
        var dpi = (int)Math.Round(96 * Math.Clamp(settings.Scaling, 50, 500) / 100.0);

        var hostNames = new[] { Environment.MachineName, new ValueResolver().Expand("{fqdn}") };
        if (!config.Hosts.Allows(hostNames, out var excludedReason))
        {
            Console.WriteLine(L.T($"Info-Panel auf diesem Rechner abgeschaltet: {Environment.MachineName} {excludedReason} - der Sperrbildschirm bleibt unverändert.",
                $"Info panel disabled on this computer: {Environment.MachineName} {excludedReason} - the lock screen remains unchanged."));
            return 0;
        }

        // Der Bildschirm des Sperrbildschirms ist gedacht: keine Taskleiste, immer auf das Bild eingepasst.
        if (config.Wallpaper.Fit == WallpaperFit.None)
        {
            config.Wallpaper.Fit = WallpaperFit.Fill;
        }
        config.Panel.AvoidTaskbar = false;
        var target = WallpaperInterop.WithSelections(new List<MonitorTarget> { new(1, 0, 0, width, height, dpi, true) })[0];

        Console.WriteLine(L.T("Sammle Systeminformationen...", "Collecting system information..."));
        var lines = SystemInfoCollector.Collect(config);
        var configured = config.ResolveWallpaperPath();
        var baseImage = configured != null && (File.Exists(configured) || (config.Wallpaper.ResolutionVariants && WallpaperState.HasAnyResolutionVariant(configured)))
            ? configured
            : null;
        var (image, _) = config.ResolveWallpaperFor(baseImage, width, height);
        Console.WriteLine(image != null
            ? L.T($"Sperrbildschirm {width}x{height} ({settings.Scaling} %), Hintergrund {Path.GetFileName(image)}",
                $"Lock screen {width}x{height} ({settings.Scaling} %), background {Path.GetFileName(image)}")
            : L.T($"Sperrbildschirm {width}x{height} ({settings.Scaling} %), ohne Hintergrundbild (wallpaper.path fehlt) - einfarbig",
                $"Lock screen {width}x{height} ({settings.Scaling} %), no background image (wallpaper.path missing) - solid color"));

        string outputPath;
        if (preview)
        {
            outputPath = Path.GetFullPath(previewPath!);
        }
        else
        {
            Directory.CreateDirectory(OutputDirectory);
            outputPath = Path.Combine(OutputDirectory, $"lockscreen_{DateTime.Now:yyyyMMdd_HHmmss_fff}.jpg");
        }
        WallpaperRenderer.Render(lines, outputPath, image, config, target);

        if (preview)
        {
            Console.WriteLine(L.T($"Vorschau des Sperrbildschirms gespeichert (nichts gesetzt): {outputPath}", $"Lock screen preview saved (nothing set): {outputPath}"));
            return 0;
        }

        try
        {
            using var key = Registry.LocalMachine.CreateSubKey(CspKey, writable: true);
            key.SetValue("LockScreenImagePath", outputPath, RegistryValueKind.String);
            key.SetValue("LockScreenImageUrl", outputPath, RegistryValueKind.String);
            key.SetValue("LockScreenImageStatus", 1, RegistryValueKind.DWord);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
        {
            File.Delete(outputPath);
            throw new UnauthorizedAccessException(L.T("Den Sperrbildschirm darf nur ein Administrator bzw. SYSTEM setzen (--register-lockscreen-task richtet das ein).",
                "Only an administrator or SYSTEM may set the lock screen (--register-lockscreen-task sets this up)."));
        }
        CleanupOldImages(outputPath);
        Console.WriteLine(L.T($"Sperrbildschirm gesetzt: {outputPath}", $"Lock screen set: {outputPath}"));
        return 0;
    }

    /// <summary>Nimmt das eigene Sperrbild zurueck (nur, wenn der Eintrag auf unseren Ordner zeigt).</summary>
    public static void Remove()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(CspKey, writable: true);
            if (key?.GetValue("LockScreenImagePath") is string path && IsOwnImage(path))
            {
                key.DeleteValue("LockScreenImagePath", false);
                key.DeleteValue("LockScreenImageUrl", false);
                key.DeleteValue("LockScreenImageStatus", false);
                Console.WriteLine(L.T("Sperrbildschirm von BGInfo-Reloaded zurückgenommen - es gilt wieder der von Windows.",
                    "BGInfo-Reloaded lock screen removed - the Windows lock screen applies again."));
            }
            CleanupOldImages(null);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            Console.WriteLine(L.T($"Warnung: Sperrbildschirm nicht zurückgenommen: {ex.Message}", $"Warning: lock screen not removed: {ex.Message}"));
        }
    }

    private static bool IsOwnImage(string path) =>
        Path.GetFullPath(path).StartsWith(Path.GetFullPath(OutputDirectory) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static void CleanupOldImages(string? keep)
    {
        if (!Directory.Exists(OutputDirectory))
        {
            return;
        }
        foreach (var file in Directory.EnumerateFiles(OutputDirectory, "lockscreen_*.jpg"))
        {
            if (keep == null || !string.Equals(Path.GetFullPath(file), Path.GetFullPath(keep), StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    File.Delete(file);
                }
                catch (IOException)
                {
                    // LogonUI hat das Bild gerade offen - beim naechsten Lauf.
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
        }
    }
}
