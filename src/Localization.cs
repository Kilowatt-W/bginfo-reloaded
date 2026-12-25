using System.Globalization;
using System.Runtime.InteropServices;

namespace BgInfoReloaded;

/// <summary>Sprache der Programmtexte (Konsole, Log, Editor) und der eingebauten Werte.</summary>
public enum UiLanguage
{
    German,
    English
}

/// <summary>
/// Zweisprachigkeit (seit 2.32.0): Texte stehen als Paar direkt im Code, <c>L.T("deutsch", "english")</c>.
/// Die Sprache kommt aus (1) <c>--language</c>, (2) <c>language</c> der Konfiguration, (3) der Anzeigesprache von
/// Windows; erkannt wird Deutsch, alles andere wird Englisch. Werte, die Programme lesen (Inventar-Bericht,
/// <c>true</c>/<c>false</c>), haengen nie von der Sprache ab.
/// </summary>
public static class L
{
    private static string? _commandLine;
    private static string? _configured;

    private static UiLanguage _current = FromSystem();

    /// <summary>Vorübergehende Sprache aus <see cref="With{T1}"/> - nur im eigenen Ablauf (auch dessen Tasks), nie global.</summary>
    private static readonly AsyncLocal<UiLanguage?> Override = new();

    /// <summary>Die Sprache, in der gerade ausgegeben wird.</summary>
    public static UiLanguage Current => Override.Value ?? _current;

    public static bool English => Current == UiLanguage.English;

    /// <summary>Kurzname fuer Schluessel und Anzeige ("de", "en").</summary>
    public static string Code => English ? "en" : "de";

    /// <summary>Text in der aktuellen Sprache.</summary>
    public static string T(string german, string english) => English ? english : german;

    /// <summary>Vorgabe von der Kommandozeile (<c>--language</c>); gewinnt vor der Konfiguration.</summary>
    public static void SetCommandLine(string? value)
    {
        _commandLine = string.IsNullOrWhiteSpace(value) ? null : value;
        Apply();
    }

    /// <summary>Wurde die Sprache mit <c>--language</c> vorgegeben?</summary>
    public static bool HasCommandLine => Parse(_commandLine) != null;

    /// <summary>Wert <c>language</c> der geladenen Konfiguration (<c>auto</c>/leer = Windows).</summary>
    public static void SetConfigured(string? value)
    {
        _configured = string.IsNullOrWhiteSpace(value) ? null : value;
        Apply();
    }

    /// <summary>Fest einstellen, unabhaengig von Kommandozeile und Konfiguration (Editor, Inventar-Bericht).</summary>
    public static void Set(UiLanguage language) => _current = language;

    /// <summary>Fuehrt <paramref name="action"/> in einer festen Sprache aus und stellt die vorige danach wieder her.</summary>
    public static T1 With<T1>(UiLanguage language, Func<T1> action)
    {
        var previous = Override.Value;
        Override.Value = language;
        try
        {
            return action();
        }
        finally
        {
            Override.Value = previous;
        }
    }

    /// <summary>"de"/"deutsch"/"german" bzw. "en"/"english" - alles andere (auch "auto") = null.</summary>
    public static UiLanguage? Parse(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "de" or "de-de" or "de-at" or "de-ch" or "deutsch" or "german" => UiLanguage.German,
        "en" or "en-us" or "en-gb" or "englisch" or "english" => UiLanguage.English,
        _ => null
    };

    /// <summary>Ist der Wert eine gueltige Angabe ("auto", "de", "en" usw.)?</summary>
    public static bool IsValid(string? value) =>
        string.IsNullOrWhiteSpace(value) || value.Trim().Equals("auto", StringComparison.OrdinalIgnoreCase) || Parse(value) != null;

    private static void Apply() => _current = Parse(_commandLine) ?? Parse(_configured) ?? FromSystem();

    [DllImport("kernel32.dll")]
    private static extern ushort GetUserDefaultUILanguage();

    /// <summary>Anzeigesprache von Windows (nicht CurrentUICulture - die Programme legen die Kultur fest).</summary>
    public static UiLanguage FromSystem()
    {
        try
        {
            var culture = CultureInfo.GetCultureInfo(GetUserDefaultUILanguage());
            return culture.TwoLetterISOLanguageName == "de" ? UiLanguage.German : UiLanguage.English;
        }
        catch
        {
            return UiLanguage.English;
        }
    }
}
