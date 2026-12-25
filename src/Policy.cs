using Microsoft.Win32;

namespace BgInfoReloaded;

/// <summary>Ein per Gruppenrichtlinie gesetzter Wert und woher er kommt ("Computer" = HKLM, "Benutzer" = HKCU).</summary>
public sealed record PolicyValue<T>(T Value, bool FromMachine)
{
    /// <summary>Herkunft zur Anzeige, in der aktuellen Sprache.</summary>
    public string Scope => FromMachine ? "Computer" : L.T("Benutzer", "User");
}

/// <summary>
/// Einstellungen per Gruppenrichtlinie (ADMX-Vorlage unter policies\): Werte unter
/// Software\Policies\BGInfo-Reloaded in HKLM (Computerkonfiguration) und HKCU (Benutzerkonfiguration).
/// Ist ein Wert in beiden gesetzt, gilt HKLM. Fehlt ein Wert, gilt die Konfigurationsdatei. Jeder Aufruf
/// liest frisch - eine --watch-Instanz folgt so einer geaenderten Richtlinie ohne Neustart.
/// </summary>
public sealed class Policy
{
    public const string KeyPath = @"Software\Policies\BGInfo-Reloaded";

    public PolicyValue<string>? ConfigPath { get; private init; }
    public PolicyValue<string>? UpdatePath { get; private init; }
    public PolicyValue<bool>? UpdateAuto { get; private init; }
    public PolicyValue<bool>? UpdateProgram { get; private init; }
    public PolicyValue<bool>? UpdateEditor { get; private init; }
    public PolicyValue<bool>? UpdateConfig { get; private init; }
    public PolicyValue<bool>? UpdateBackgrounds { get; private init; }

    public bool Any => ConfigPath != null || UpdatePath != null || UpdateAuto != null || UpdateProgram != null
        || UpdateEditor != null || UpdateConfig != null || UpdateBackgrounds != null;

    /// <summary>Die aktuell gesetzten Richtlinienwerte. Nie eine Ausnahme: ein unlesbarer Schluessel zaehlt als "nicht gesetzt".</summary>
    public static Policy Read()
    {
        using var machine = Open(RegistryHive.LocalMachine);
        using var user = Open(RegistryHive.CurrentUser);
        return new Policy
        {
            ConfigPath = ReadString(machine, user, "ConfigPath"),
            UpdatePath = ReadString(machine, user, "UpdatePath"),
            UpdateAuto = ReadBool(machine, user, "UpdateAuto"),
            UpdateProgram = ReadBool(machine, user, "UpdateProgram"),
            UpdateEditor = ReadBool(machine, user, "UpdateEditor"),
            UpdateConfig = ReadBool(machine, user, "UpdateConfig"),
            UpdateBackgrounds = ReadBool(machine, user, "UpdateBackgrounds"),
        };
    }

    /// <summary>Ueberschreibt die Update-Einstellungen, die die Richtlinie vorgibt (nur fuer den Lauf, nie fuer das Speichern).</summary>
    public void ApplyTo(UpdateConfig update)
    {
        if (UpdatePath != null)
        {
            update.Path = UpdatePath.Value;
        }
        if (UpdateAuto != null)
        {
            update.Auto = UpdateAuto.Value;
        }
        if (UpdateProgram != null)
        {
            update.Program = UpdateProgram.Value;
        }
        if (UpdateEditor != null)
        {
            update.Editor = UpdateEditor.Value;
        }
        if (UpdateConfig != null)
        {
            update.Config = UpdateConfig.Value;
        }
        if (UpdateBackgrounds != null)
        {
            update.Backgrounds = UpdateBackgrounds.Value;
        }
    }

    /// <summary>Eine Zeile je gesetztem Wert, z. B. fuer --task-status und den Editor.</summary>
    public IEnumerable<string> Describe(bool withConfigPath = true)
    {
        static string OnOff(bool value) => value ? L.T("an", "on") : L.T("aus", "off");
        if (withConfigPath && ConfigPath != null)
        {
            yield return L.T($"Konfiguration (ConfigPath): {ConfigPath.Value}  [{ConfigPath.Scope}]", $"Configuration (ConfigPath): {ConfigPath.Value}  [{ConfigPath.Scope}]");
        }
        if (UpdatePath != null)
        {
            yield return L.T($"Update-Ordner (UpdatePath): {UpdatePath.Value}  [{UpdatePath.Scope}]", $"Update folder (UpdatePath): {UpdatePath.Value}  [{UpdatePath.Scope}]");
        }
        if (UpdateAuto != null)
        {
            yield return L.T($"Automatisches Update (UpdateAuto): {OnOff(UpdateAuto.Value)}  [{UpdateAuto.Scope}]", $"Automatic update (UpdateAuto): {OnOff(UpdateAuto.Value)}  [{UpdateAuto.Scope}]");
        }
        if (UpdateProgram != null)
        {
            yield return L.T($"Programm holen (UpdateProgram): {OnOff(UpdateProgram.Value)}  [{UpdateProgram.Scope}]", $"Fetch program (UpdateProgram): {OnOff(UpdateProgram.Value)}  [{UpdateProgram.Scope}]");
        }
        if (UpdateEditor != null)
        {
            yield return L.T($"Editor holen (UpdateEditor): {OnOff(UpdateEditor.Value)}  [{UpdateEditor.Scope}]", $"Fetch editor (UpdateEditor): {OnOff(UpdateEditor.Value)}  [{UpdateEditor.Scope}]");
        }
        if (UpdateConfig != null)
        {
            yield return L.T($"Konfiguration holen (UpdateConfig): {OnOff(UpdateConfig.Value)}  [{UpdateConfig.Scope}]", $"Fetch configuration (UpdateConfig): {OnOff(UpdateConfig.Value)}  [{UpdateConfig.Scope}]");
        }
        if (UpdateBackgrounds != null)
        {
            yield return L.T($"Hintergrundbilder holen (UpdateBackgrounds): {OnOff(UpdateBackgrounds.Value)}  [{UpdateBackgrounds.Scope}]", $"Fetch background images (UpdateBackgrounds): {OnOff(UpdateBackgrounds.Value)}  [{UpdateBackgrounds.Scope}]");
        }
    }

    private static RegistryKey? Open(RegistryHive hive)
    {
        try
        {
#if DEBUG
            // Nur im Debug-Build: die Policies-Schluessel darf nur ein Administrator schreiben. Zum Testen
            // liest der Debug-Build stattdessen HKCU\<Testschluessel>\Machine bzw. \User. Der Release-Build
            // kennt das nicht - sonst koennte ein Benutzer die Richtlinie des Rechners umgehen.
            if (Environment.GetEnvironmentVariable("BGINFORELOADED_TEST_POLICY_KEY") is { Length: > 0 } testKey)
            {
                return Registry.CurrentUser.OpenSubKey($@"{testKey}\{(hive == RegistryHive.LocalMachine ? "Machine" : "User")}");
            }
#endif
            // 64-Bit-Sicht: die Vorlage schreibt dorthin (die exe ist ohnehin x64).
            using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            return root.OpenSubKey(KeyPath);
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    private static PolicyValue<string>? ReadString(RegistryKey? machine, RegistryKey? user, string name)
    {
        foreach (var (key, scope) in new[] { (machine, true), (user, false) })
        {
            // REG_EXPAND_SZ liefert GetValue schon aufgeloest; REG_SZ mit %VAR% loest der Aufrufer wie --config auf.
            if (key?.GetValue(name) is string text && !string.IsNullOrWhiteSpace(text))
            {
                return new PolicyValue<string>(text.Trim(), scope);
            }
        }
        return null;
    }

    private static PolicyValue<bool>? ReadBool(RegistryKey? machine, RegistryKey? user, string name)
    {
        foreach (var (key, scope) in new[] { (machine, true), (user, false) })
        {
            switch (key?.GetValue(name))
            {
                case int number:
                    return new PolicyValue<bool>(number != 0, scope);
                case long number:
                    return new PolicyValue<bool>(number != 0, scope);
                case string text when int.TryParse(text.Trim(), out var parsed):
                    return new PolicyValue<bool>(parsed != 0, scope);
            }
        }
        return null;
    }
}
