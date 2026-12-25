using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace BgInfoReloaded;

/// <summary>
/// Panel aus- und einblenden (--hide, --show, --toggle) und automatisch im Praesentationsmodus
/// (panel.hideInPresentation). Ausgeblendet heisst: Hintergrund ohne Panel und ohne Overlays, wie auf
/// einem Rechner ohne Panel.
///
/// Der Zustand liegt in einem fluechtigen Registry-Schluessel des Benutzers (RegistryOptions.Volatile):
/// Windows verwirft ihn beim Abmelden bzw. Neustart von selbst - "bis --show oder zur naechsten
/// Anmeldung". Anders als eine Kennung der Anmeldesitzung gilt er fuer normale und erhoehte Prozesse
/// desselben Benutzers gleich.
/// </summary>
[SupportedOSPlatform("windows")]
public static class PanelVisibility
{
    private const string KeyPath = @"Software\BGInfo-Reloaded\Hidden";
    private const string UntilValue = "Until";

    /// <summary>Ausblenden - ohne Dauer bis --show bzw. zur naechsten Anmeldung.</summary>
    public static void Hide(TimeSpan? duration)
    {
        Registry.CurrentUser.DeleteSubKeyTree(KeyPath, throwOnMissingSubKey: false);
        using var key = Registry.CurrentUser.CreateSubKey(KeyPath, writable: true, RegistryOptions.Volatile)
            ?? throw new InvalidOperationException(L.T("Zustand konnte nicht gespeichert werden.", "State could not be saved."));
        key.SetValue(UntilValue, duration is { } span
            ? DateTime.UtcNow.Add(span).ToString("o", CultureInfo.InvariantCulture)
            : "");
    }

    /// <summary>Wieder einblenden; true, wenn das Panel ausgeblendet war.</summary>
    public static bool Show()
    {
        var wasHidden = ManualHidden(out _);
        Registry.CurrentUser.DeleteSubKeyTree(KeyPath, throwOnMissingSubKey: false);
        return wasHidden;
    }

    /// <summary>
    /// Ausgeblendet per --hide? Eine abgelaufene Dauer raeumt den Zustand weg. <paramref name="until"/> ist
    /// das Ende (lokale Zeit) oder null fuer "bis --show".
    /// </summary>
    public static bool ManualHidden(out DateTime? until)
    {
        until = null;
        using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
        if (key?.GetValue(UntilValue) is not string text)
        {
            return false;
        }
        if (text.Length == 0)
        {
            return true;
        }
        if (DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var end) && end > DateTime.UtcNow)
        {
            until = end.ToLocalTime();
            return true;
        }
        // Abgelaufen (oder unlesbar): wieder einblenden.
        Registry.CurrentUser.DeleteSubKeyTree(KeyPath, throwOnMissingSubKey: false);
        return false;
    }

    /// <summary>
    /// Laeuft gerade eine Praesentation (Praesentationsmodus von Windows) oder eine Vollbild-Anwendung?
    /// </summary>
    public static bool Presenting()
    {
        const int QUNS_BUSY = 2, QUNS_RUNNING_D3D_FULL_SCREEN = 3, QUNS_PRESENTATION_MODE = 4;
        try
        {
            return SHQueryUserNotificationState(out var state) == 0
                && state is QUNS_BUSY or QUNS_RUNNING_D3D_FULL_SCREEN or QUNS_PRESENTATION_MODE;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Warum das Panel gerade ausgeblendet ist - null, wenn es zu sehen sein soll. Fuer das Log und als
    /// Vergleichswert in --watch (eine Aenderung loest dort neues Rendern aus).
    /// </summary>
    public static string? HiddenReason(bool hideInPresentation)
    {
        if (ManualHidden(out var until))
        {
            return until is { } end
                ? L.T($"ausgeblendet bis {ValueFormat.FormatDateTime(end)} (--show blendet früher ein)",
                    $"hidden until {ValueFormat.FormatDateTime(end)} (--show shows it earlier)")
                : L.T("ausgeblendet bis --show oder zur nächsten Anmeldung", "hidden until --show or the next logon");
        }
        if (hideInPresentation && Presenting())
        {
            return L.T("ausgeblendet wegen Präsentation bzw. Vollbild-Anwendung (panel.hideInPresentation)",
                "hidden because of a presentation or full-screen application (panel.hideInPresentation)");
        }
        return null;
    }

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int state);
}
