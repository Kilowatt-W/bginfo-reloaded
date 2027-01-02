using System.Runtime.Versioning;

namespace BgInfoReloaded;

/// <summary>
/// Art einer Zeile im Info-Panel: Section = Zwischenüberschrift, Value = "Label: Wert"-Zeile,
/// Qr = QR-Code aus <see cref="InfoLine.Value"/>, zentriert, mit der Bezeichnung darüber.
/// </summary>
public enum LineKind
{
    Section,
    Value,
    Qr,
    Image
}

/// <param name="Bar">Balken unter bzw. statt des Werts: Anteil 0 bis 1 (belegt), null = kein Balken.</param>
/// <param name="Colors">Farben aus der zutreffenden Regel von "colorWhen", null = die Panel-Farben.</param>
/// <param name="Size">Nur bei <see cref="LineKind.Qr"/>: Kantenlänge in Pixeln bei Skalierung 1;
/// bei <see cref="LineKind.Image"/> die Höhe des Bilds (Value ist dann der volle Pfad).</param>
/// <param name="Align">Nur bei <see cref="LineKind.Image"/>: Lage in der Zeile.</param>
public sealed record InfoLine(LineKind Kind, string Label, string Value = "", double? Bar = null, bool Separator = false,
    ColorRule? Colors = null, int Size = 0, ImageAlign Align = ImageAlign.Center);

/// <summary>
/// Baut aus den "items" der Konfiguration die fertigen Panel-Zeilen. Die eigentlichen Werte kommen
/// aus dem <see cref="ValueResolver"/> - bewusst robust: jede Einzelabfrage ist gegen Fehler
/// abgesichert, damit ein einzelner WMI-Ausfall (z.B. in einer Sandbox/VM ohne bestimmte Provider)
/// nicht das ganze Programm zum Absturz bringt. Im Zweifel steht dann eben "n/a" auf dem Wallpaper
/// statt eines Stacktrace.
/// </summary>
[SupportedOSPlatform("windows")]
public static class SystemInfoCollector
{
    public static string DefaultDriveLabel => L.T("Laufwerk {drive}", "Drive {drive}");
    public static string DefaultDriveValue => L.T("{used} GB / {total} GB belegt ({free} GB frei)", "{used} GB / {total} GB used ({free} GB free)");

    public static List<InfoLine> Collect(AppConfig config)
    {
        var resolver = new ValueResolver(config);
        var hostNames = new[] { Environment.MachineName, resolver.Expand("{fqdn}") };
        var lines = new List<InfoLine>();

        // Die Zeilen der zentralen Datei an die Stelle ihres Platzhalter-Eintrags setzen; ein Filter
        // auf diesem Eintrag gilt fuer den ganzen Block.
        var items = config.Items.SelectMany(item =>
            !item.IncludeItems ? new[] { item }
            : Applies(item, resolver, hostNames) ? config.IncludedItems : Enumerable.Empty<ItemConfig>());

        // Offene Bloecke: je Ebene, ob ihr Inhalt erscheint. Ein Block in einem ausgeblendeten Block
        // bleibt ausgeblendet, egal was sein eigener Filter sagt.
        var blocks = new Stack<bool>();

        foreach (var item in items)
        {
            if (item.EndBlock)
            {
                blocks.TryPop(out _);
                continue;
            }
            var visible = blocks.Count == 0 || blocks.Peek();
            if (item.Block != null)
            {
                blocks.Push(visible && Applies(item, resolver, hostNames));
                continue;
            }
            if (!visible || !Applies(item, resolver, hostNames))
            {
                continue;
            }

            if (item.IsGap)
            {
                // Ein Trennstrich ist ein Leerraum mit Linie - fuer Hoehe und Rahmen gilt dasselbe.
                lines.Add(new InfoLine(LineKind.Section, "", Separator: item.Separator));
            }
            else if (item.Section != null)
            {
                lines.Add(new InfoLine(LineKind.Section, resolver.Expand(item.Section)));
            }
            else if (item.Drives)
            {
                lines.AddRange(SafeGet(() => GetFixedDrives(item, resolver), new List<InfoLine>()));
            }
            else if (item.Qr != null)
            {
                if (QrLine(item, resolver) is { } qr)
                {
                    lines.Add(qr);
                }
            }
            else if (item.Image != null)
            {
                if (SafeGet(() => config.ResolvePath(resolver.Expand(item.Image)), null) is { } path)
                {
                    lines.Add(new InfoLine(LineKind.Image, "", path, Size: Math.Clamp(item.Height ?? ItemConfig.DefaultImageHeight, 4, 2000),
                        Align: item.Align ?? ImageAlign.Center));
                }
            }
            else
            {
                var value = resolver.Expand(item.Value);
                if (item.HideIfEmpty && (string.IsNullOrWhiteSpace(value) || value == ValueResolver.NotAvailable))
                {
                    continue;
                }
                AddSplit(lines, resolver.Expand(item.Label), value, item.Split, ParseBar(resolver.Expand(item.Bar)),
                    MatchColor(item, resolver, text => text));
            }
        }

        return lines;
    }

    /// <summary>
    /// Der Inhalt einer QR-Zeile: der Text mit eingesetzten Platzhaltern (mit "urlEncode" URL-kodiert).
    /// Null, wenn nichts zu codieren bleibt oder "hideIfEmpty" bei einem fehlenden Wert greift.
    /// </summary>
    public static string? QrText(ItemConfig item, ValueResolver resolver)
    {
        var text = resolver.Expand(item.Qr, item.UrlEncode ? ValueResolver.UrlEncode : null).Trim();
        if (text.Length == 0)
        {
            return null;
        }
        // "hideIfEmpty": weglassen, sobald ein Platzhalter hier keinen Wert hat - ein Code mit "n/a"
        // statt der Seriennummer hilft niemandem.
        if (item.HideIfEmpty && resolver.Expand(item.Qr).Contains(ValueResolver.NotAvailable, StringComparison.Ordinal))
        {
            return null;
        }
        return text;
    }

    private static InfoLine? QrLine(ItemConfig item, ValueResolver resolver) =>
        QrText(item, resolver) is { } text
            ? new InfoLine(LineKind.Qr, resolver.Expand(item.Label), text, Size: Math.Clamp(item.Size ?? ItemConfig.DefaultQrSize, 20, 1000))
            : null;

    /// <summary>
    /// Teilt einen Wert an den Trennzeichen aus "split" (mehrere mit | getrennt); Leerraum um die
    /// Teile und leere Teile entfallen. Ohne Angabe oder ohne Treffer: der Wert unveraendert.
    /// </summary>
    public static IReadOnlyList<string> SplitValue(string value, string? split)
    {
        if (string.IsNullOrEmpty(split) || string.IsNullOrEmpty(value))
        {
            return new[] { value };
        }
        var separators = split.Split('|').Where(separator => separator.Length > 0).ToArray();
        if (separators.Length == 0)
        {
            return new[] { value };
        }
        var parts = value.Split(separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length > 0 ? parts : new[] { value };
    }

    /// <summary>
    /// Eine Zeile je Teil: der erste mit der Bezeichnung, die weiteren darunter ohne. Ein Balken haengt an
    /// der letzten, die Farben aus "colorWhen" gelten fuer alle Teile.
    /// </summary>
    private static void AddSplit(List<InfoLine> lines, string label, string value, string? split, double? bar = null, ColorRule? colors = null)
    {
        var parts = SplitValue(value, split);
        for (var i = 0; i < parts.Count; i++)
        {
            lines.Add(new InfoLine(LineKind.Value, i == 0 ? label : "", parts[i], i == parts.Count - 1 ? bar : null, Colors: colors));
        }
    }

    /// <summary>
    /// Die erste Regel aus "colorWhen", deren Bedingung zutrifft und die eine Farbe setzt - null, wenn keine.
    /// <paramref name="prepare"/> ersetzt vorher die Platzhalter des Laufwerks ({percent} je Laufwerk).
    /// </summary>
    public static ColorRule? MatchColor(ItemConfig item, ValueResolver resolver, Func<string, string> prepare)
    {
        if (item.ColorWhen is not { Count: > 0 } rules)
        {
            return null;
        }
        foreach (var rule in rules)
        {
            if (rule.HasColor && !string.IsNullOrWhiteSpace(rule.When) && SafeGet(() => EvaluateCondition(prepare(rule.When), resolver), false))
            {
                return rule;
            }
        }
        return null;
    }

    /// <summary>
    /// Liest aus einem aufgeloesten Text den Prozentwert fuer einen Balken ("45", "45 %", "45,3 %") und
    /// liefert den Anteil 0 bis 1. Null, wenn kein Balken gewuenscht ist oder keine Zahl darin steht
    /// (z.B. "n/a" auf einem Rechner ohne Akku) - dann erscheint die Zeile ohne Balken.
    /// </summary>
    public static double? ParseBar(string? text) =>
        ParseNumber(text) is { } percent ? Math.Clamp(percent, 0, 100) / 100.0 : null;

    /// <summary>Treffen alle Filter des Eintrags (onlyOn, notOn, when) auf diesen Rechner zu?</summary>
    public static bool Applies(ItemConfig item, ValueResolver resolver, IReadOnlyCollection<string> hostNames)
    {
        if (item.OnlyOn is { Count: > 0 } only && !only.Any(pattern => HostsConfig.MatchesMachine(pattern, hostNames)))
        {
            return false;
        }
        if (item.NotOn is { Count: > 0 } not && not.Any(pattern => HostsConfig.MatchesMachine(pattern, hostNames)))
        {
            return false;
        }
        return string.IsNullOrWhiteSpace(item.When) || EvaluateCondition(item.When, resolver);
    }

    /// <summary>
    /// "links = rechts" bzw. "links != rechts" (rechts mit * und ?, Gross-/Kleinschreibung egal);
    /// "links > rechts", "&gt;=", "&lt;", "&lt;=" vergleichen Zahlen (je Seite die erste Zahl im Text,
    /// "45 %" = 45; ohne Zahl auf einer Seite nicht erfuellt). Ohne Vergleich: erfuellt, wenn der Text
    /// einen Wert liefert. Der Operator wird nur ausserhalb von {...} gesucht - in WMI-Bedingungen
    /// steht selbst ein "=" oder "&gt;"; es gilt der erste.
    /// </summary>
    public static bool EvaluateCondition(string condition, ValueResolver resolver)
    {
        var depth = 0;
        for (var i = 0; i < condition.Length; i++)
        {
            var c = condition[i];
            if (c == '{')
            {
                depth++;
            }
            else if (c == '}')
            {
                depth--;
            }
            else if (depth == 0 && c == '=')
            {
                var negate = i > 0 && condition[i - 1] == '!';
                var left = resolver.Expand(condition[..(negate ? i - 1 : i)]).Trim();
                var right = resolver.Expand(condition[(i + 1)..].TrimStart('=')).Trim();
                return (right.Length == 0 ? left.Length == 0 : MatchesInAnyLanguage(right, left)) != negate;
            }
            else if (depth == 0 && c is '>' or '<')
            {
                var orEqual = i + 1 < condition.Length && condition[i + 1] == '=';
                var left = ParseNumber(resolver.Expand(condition[..i]));
                var right = ParseNumber(resolver.Expand(condition[(i + (orEqual ? 2 : 1))..]));
                if (left is not { } l || right is not { } r)
                {
                    return false;
                }
                return c == '>' ? (orEqual ? l >= r : l > r) : (orEqual ? l <= r : l < r);
            }
        }

        var value = resolver.Expand(condition).Trim();
        return value.Length > 0 && value != ValueResolver.NotAvailable;
    }

    /// <summary>
    /// Werte, die es in beiden Sprachen gibt (seit 2.32.0). Paare (deutsch, englisch) gelten in Bedingungen in beide
    /// Richtungen; die Ja/Nein-Woerter (nur in eine Richtung) stammen aus Dateien vor 2.32.0 - seitdem liefern
    /// {pendingreboot}, {secureboot} und {virtual} immer <c>true</c>/<c>false</c>.
    /// </summary>
    private static readonly (string Word, string Other, bool BothWays)[] ValueSynonyms =
    {
        ("Domänencontroller", "Domain controller", true),
        ("Konsole", "Console", true),
        ("Sonstige", "Other", true),
        ("WLAN", "Wi-Fi", true),
        (ValueResolver.StandardProfileName, ValueResolver.StandardProfileNameEnglish, true),
        // seit 2.34.0 ({bitlocker}, {activation}, {joinstate}, {pwdexpires}/{pwddays})
        ("Verschlüsselung", "Encrypting", true),
        ("Entschlüsselung", "Decrypting", true),
        ("Angehalten", "Suspended", true),
        ("Kulanzzeit", "Grace", true),
        ("Domäne", "Domain", true),
        ("Arbeitsgruppe", "Workgroup", true),
        ("nie", "never", true),
        ("nein", "false", false),
        ("ja", "true", false),
        ("aktiv", "true", false),
        ("aus", "false", false),
        ("yes", "true", false),
        ("no", "false", false)
    };

    /// <summary>
    /// Vergleich für <c>=</c>/<c>!=</c> (mit * und ?): trifft das Muster selbst oder seine Fassung in der anderen
    /// Sprache - so gilt <c>{systemtype} = Domänencontroller</c> auch, wenn der Wert englisch ist, und umgekehrt.
    /// Ersetzt wird nur ein ganzes Wort am Anfang des Musters ("ja*" → "true*", nicht "Janus").
    /// </summary>
    public static bool MatchesInAnyLanguage(string pattern, string value)
    {
        if (HostsConfig.Matches(pattern, value))
        {
            return true;
        }
        foreach (var (word, other, bothWays) in ValueSynonyms)
        {
            if (StartsWithWord(pattern, word) && HostsConfig.Matches(other + pattern[word.Length..], value))
            {
                return true;
            }
            if (bothWays && StartsWithWord(pattern, other) && HostsConfig.Matches(word + pattern[other.Length..], value))
            {
                return true;
            }
        }
        return false;
    }

    private static bool StartsWithWord(string text, string word) =>
        text.StartsWith(word, StringComparison.OrdinalIgnoreCase)
        && (text.Length == word.Length || !char.IsLetter(text[word.Length]));
    /// <summary>Die erste Zahl in einem Text ("45", "45 %", "-3", "45,3 GB"), Komma oder Punkt als Dezimalzeichen. Null ohne Zahl.</summary>
    public static double? ParseNumber(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }
        var match = System.Text.RegularExpressions.Regex.Match(text, @"-?\d+(?:[.,]\d+)?");
        return match.Success && double.TryParse(match.Value.Replace(',', '.'), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var number)
            ? number
            : null;
    }

    private static List<InfoLine> GetFixedDrives(ItemConfig item, ValueResolver resolver)
    {
        var result = new List<InfoLine>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            if (drive.DriveType != DriveType.Fixed || !drive.IsReady)
            {
                continue;
            }

            AddSplit(result,
                resolver.Expand(FormatDrive(drive, item.Label ?? DefaultDriveLabel)),
                resolver.Expand(FormatDrive(drive, item.Value ?? DefaultDriveValue)),
                item.Split,
                string.IsNullOrWhiteSpace(item.Bar) ? null : ParseBar(resolver.Expand(FormatDrive(drive, item.Bar))),
                MatchColor(item, resolver, text => FormatDrive(drive, text)));
        }
        return result;
    }

    /// <summary>Ersetzt die laufwerksbezogenen Platzhalter ({drive}, {used}, ...) in einem Text.</summary>
    public static string FormatDrive(DriveInfo drive, string template)
    {
        var usedGb = (drive.TotalSize - drive.AvailableFreeSpace) / 1024.0 / 1024.0 / 1024.0;
        var totalGb = drive.TotalSize / 1024.0 / 1024.0 / 1024.0;
        var freeGb = drive.AvailableFreeSpace / 1024.0 / 1024.0 / 1024.0;

        return template
            .Replace("{drive}", drive.Name.TrimEnd('\\'))
            .Replace("{volume}", drive.VolumeLabel)
            .Replace("{used}", ValueFormat.FormatNumber(usedGb))
            .Replace("{total}", ValueFormat.FormatNumber(totalGb))
            .Replace("{free}", ValueFormat.FormatNumber(freeGb))
            .Replace("{percent}", $"{(totalGb > 0 ? usedGb / totalGb * 100 : 0):0}");
    }

    private static T SafeGet<T>(Func<T> getter, T fallback)
    {
        try
        {
            return getter();
        }
        catch
        {
            return fallback;
        }
    }
}
