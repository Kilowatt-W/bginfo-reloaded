using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.Versioning;

namespace BgInfoReloaded;

/// <summary>
/// Zeichnet die gesammelten Systeminfos als Panel (Position/Farben/Schrift aus der Konfiguration) auf
/// ein Hintergrundbild - per GDI+ (System.Drawing.Common, MIT). Das Tool laeuft ohnehin nur unter
/// Windows, daher ist die Windows-Bindung von System.Drawing hier kein Nachteil, und es gibt keine
/// lizenzpflichtige Fremdbibliothek mehr im Rendering.
/// </summary>
[SupportedOSPlatform("windows")]
public static class WallpaperRenderer
{
    private const int SectionSpacerHeight = 16;
    private const long JpegQuality = 92;

    /// <summary>
    /// Rendert das Bild fuer einen Monitor. Eine leere Zeilenliste ergibt nur den (angepassten)
    /// Hintergrund ohne Panel - fuer Monitore, auf denen die Info nicht erscheinen soll.
    /// Gibt die Lage des Panels im Bild zurueck (leer, wenn keins gezeichnet wurde).
    /// <paramref name="drawOverlays"/>: die frei positionierten Bilder ("overlays") zeichnen - nicht auf
    /// Rechnern, auf denen das Panel abgeschaltet ist.
    /// </summary>
    public static Rectangle Render(IReadOnlyList<InfoLine> lines, string outputImagePath, string? baseImagePath, AppConfig config, MonitorTarget target,
        bool drawOverlays = true)
    {
        var panel = config.Panel;
        var fallbackBackground = ParseColor(config.Wallpaper.BackgroundColor, "wallpaper.backgroundColor");
        // Gesamt-Deckkraft: wirkt auf alles, was zum Panel gehoert - nicht auf den Hintergrund des Bildes.
        var opacity = Math.Clamp(panel.Opacity, 0, 100) / 100.0;
        Color PanelColor(string hex, string name)
        {
            var color = ParseColor(hex, name);
            return Color.FromArgb((int)Math.Round(color.A * opacity), color);
        }
        var panelColor = PanelColor(panel.Background, "panel.background");
        var headerColor = PanelColor(config.Colors.Header, "colors.header");
        var labelColor = PanelColor(config.Colors.Label, "colors.label");
        var valueColor = PanelColor(config.Colors.Value, "colors.value");
        var barUsedColor = PanelColor(config.Colors.BarUsed, "colors.barUsed");
        var barFreeColor = PanelColor(config.Colors.BarFree, "colors.barFree");
        var shadowColor = PanelColor(panel.ShadowColor, "panel.shadowColor");
        var borderColor = PanelColor(config.Border.Color, "border.color");
        var separatorColor = PanelColor(config.Colors.Separator, "colors.separator");

        var toScreen = config.Wallpaper.Fit != WallpaperFit.None;
        using Bitmap image = toScreen
            ? FitToScreen(LoadBaseImage(baseImagePath, fallbackBackground, target), config.Wallpaper.Fit, fallbackBackground, target)
            : LoadBaseImage(baseImagePath, fallbackBackground, target);

        // Nur in Bildschirmaufloesung entspricht ein Bildpixel einem Bildschirmpixel - nur dann ist DPI-Skalierung sinnvoll.
        var baseScale = toScreen && panel.ScaleWithDpi ? target.Dpi / 96f : 1f;
        // Der Abstand zum Rand haengt nur an der Windows-Skalierung, nicht an einer relativen Panelbreite.
        var margin = (int)Math.Round(panel.Margin * baseScale);

        using var graphics = Graphics.FromImage(image);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        // Graustufen-Antialiasing statt ClearType: ClearType-Farbsaeume saehen auf einem halbtransparenten
        // Panel ueber einem Foto unsauber aus und passen nur zu einer bestimmten Subpixel-Anordnung.
        graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        // GenericTypographic: ohne den GDI+-Standardrand links/rechts, damit Messung und Spalten exakt passen.
        // Zu lange Texte enden mit "…" statt ueber die Spalte bzw. das Panel hinauszulaufen.
        using var format = (StringFormat)StringFormat.GenericTypographic.Clone();
        format.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;
        format.Trimming = StringTrimming.EllipsisCharacter;

        float MeasureWidth(string text, Font font) =>
            string.IsNullOrEmpty(text) ? 0 : graphics.MeasureString(text, font, PointF.Empty, format).Width;

        // Flaeche, in der das Panel platziert wird: das ganze Bild, auf Wunsch ohne die von der Taskleiste
        // belegten Raender. Diese sind in Bildschirmpixeln angegeben - bei fit = None (Windows skaliert
        // das Bild erst spaeter) deshalb auf die Bildgroesse umrechnen.
        var area = new Rectangle(0, 0, image.Width, image.Height);
        if (panel.AvoidTaskbar)
        {
            var factorX = (float)image.Width / target.Width;
            var factorY = (float)image.Height / target.Height;
            var reserved = target.Reserved;
            area = Rectangle.FromLTRB(
                (int)Math.Ceiling(reserved.Left * factorX), (int)Math.Ceiling(reserved.Top * factorY),
                image.Width - (int)Math.Ceiling(reserved.Right * factorX), image.Height - (int)Math.Ceiling(reserved.Bottom * factorY));
        }
        var maxWidth = Math.Max(1, area.Width - margin * 2);
        var maxHeight = Math.Max(1, area.Height - margin * 2);

        // Beschriftete Bereiche ganz unten - sie bleiben auch ohne Panel (ausgeblendet, Rechnergruppe).
        DrawZones(graphics, config, target, area, baseScale);

        // Overlays liegen unter dem Panel - deshalb zuerst. Auch auf Monitoren ohne Panel, wenn gewuenscht.
        if (drawOverlays)
        {
            DrawOverlays(graphics, config, target, area, baseScale);
        }

        if (lines.Count == 0)
        {
            Save(image, outputImagePath);
            return Rectangle.Empty;
        }

        // Bilder der Panel-Zeilen einmal laden; ein fehlendes oder unlesbares Bild fehlt mit Warnung.
        using var pictures = new PictureSet();
        foreach (var line in lines.Where(l => l.Kind == LineKind.Image))
        {
            if (TryLoadPicture(line.Value, L.T("Bild-Zeile", "Image row")) is { } picture)
            {
                pictures.Add(line, picture);
            }
        }
        lines = lines.Where(l => l.Kind != LineKind.Image || pictures.ContainsKey(l)).ToList();

        // QR-Codes einmal je Lauf erzeugen; ein Text, der nicht in einen QR-Code passt, fehlt mit Warnung.
        var qrCodes = new Dictionary<InfoLine, bool[,]>(ReferenceEqualityComparer.Instance);
        foreach (var line in lines.Where(l => l.Kind == LineKind.Qr))
        {
            if (QrMatrix.TryCreate(line.Value) is { } matrix)
            {
                qrCodes[line] = matrix;
            }
            else
            {
                Console.Error.WriteLine(L.T($"Warnung: QR-Code \"{line.Label}\" lässt sich nicht erzeugen (Text zu lang?) – die Zeile entfällt.",
                    $"Warning: QR code \"{line.Label}\" cannot be generated (text too long?) – the row is omitted."));
            }
        }
        lines = lines.Where(l => l.Kind != LineKind.Qr || qrCodes.ContainsKey(l)).ToList();

        var valueLines = lines.Where(l => l.Kind == LineKind.Value).ToList();
        var sectionLines = lines.Where(l => l.Kind == LineKind.Section).ToList();
        var qrLines = lines.Where(l => l.Kind == LineKind.Qr).ToList();
        var imageLines = lines.Where(l => l.Kind == LineKind.Image).ToList();
        // Anteil der Bezeichnungsspalte an der Innenbreite (0 = nicht vorgegeben).
        var labelShare = panel.LabelShare <= 0 ? 0f : Math.Clamp(panel.LabelShare, 10, 90) / 100f;

        // Alle Masse des Panels fuer einen Skalierungsfaktor. "NaturalWidth" ist die Breite, bei der
        // jede Bezeichnung und jeder Wert vollstaendig Platz hat.
        PanelLayout Measure(float scale)
        {
            var fontSize = Math.Max(4f, config.Font.Size * scale);
            var headerSize = Math.Max(4f, config.Font.HeaderSize * scale);
            var layout = new PanelLayout
            {
                Scale = scale,
                HeaderFont = CreateFontSafe(config.Font.Family, headerSize, FontStyle.Bold),
                LabelFont = CreateFontSafe(config.Font.Family, fontSize, FontStyle.Regular),
                ValueFont = CreateFontSafe(config.Font.Family, fontSize, FontStyle.Regular),
                Padding = (int)Math.Round(panel.Padding * scale),
                Gap = (int)Math.Round(Math.Max(0, panel.ColumnGap) * scale),
                ValueLineHeight = (int)Math.Round(fontSize * 1.67f),
                SectionHeaderHeight = (int)Math.Round(headerSize * 1.9f),
                SpacerHeight = (int)Math.Round(SectionSpacerHeight * scale),
                BarHeight = Math.Max(2, (int)Math.Round(Math.Max(1, panel.BarHeight) * scale)),
                BarGap = (int)Math.Round(fontSize * 0.35f),
                FontSize = fontSize,
                QrModules = qrCodes.ToDictionary(pair => pair.Key, pair => pair.Value.GetLength(0), (IEqualityComparer<InfoLine>)ReferenceEqualityComparer.Instance),
                PictureSizes = pictures.ToDictionary(pair => pair.Key, pair => pair.Value.Size, (IEqualityComparer<InfoLine>)ReferenceEqualityComparer.Instance)
            };
            layout.MaxLabel = valueLines.Select(l => MeasureWidth(l.Label, layout.LabelFont)).DefaultIfEmpty(0).Max();
            layout.MaxValue = valueLines.Select(l => MeasureWidth(l.Value, layout.ValueFont)).DefaultIfEmpty(0).Max();
            // Ein Balken braucht Breite, auch wenn daneben kein oder nur kurzer Text steht.
            if (valueLines.Any(l => l.Bar != null))
            {
                layout.MaxValue = Math.Max(layout.MaxValue, 180f * scale);
            }
            var headerWidth = sectionLines.Select(l => MeasureWidth(l.Label, layout.HeaderFont)).DefaultIfEmpty(0).Max();
            // Ein QR-Code steht zentriert ueber die ganze Innenbreite - er und seine Beschriftung muessen hineinpassen.
            headerWidth = Math.Max(headerWidth, qrLines.Select(l => Math.Max(layout.QrSide(l, int.MaxValue), MeasureWidth(l.Label, layout.LabelFont)))
                .DefaultIfEmpty(0).Max());
            // Ebenso ein Bild in seiner vollen Groesse.
            headerWidth = Math.Max(headerWidth, imageLines.Select(l => layout.PictureSize(l, int.MaxValue).Width).DefaultIfEmpty(0).Max());

            float inner;
            if (labelShare > 0)
            {
                inner = Math.Max((layout.MaxLabel + layout.Gap) / labelShare, layout.MaxValue / (1 - labelShare));
            }
            else if (panel.LabelWidth > 0)
            {
                inner = (float)Math.Round(panel.LabelWidth * scale) + layout.MaxValue;
            }
            else
            {
                inner = layout.MaxLabel + layout.Gap + layout.MaxValue;
            }
            layout.NaturalWidth = (int)Math.Ceiling(Math.Max(inner, headerWidth)) + layout.Padding * 2;
            layout.Height = layout.Padding * 2 + lines.Sum(layout.LineHeight);
            return layout;
        }

        // Relative Panelbreite: 1/3 bis 1/8 der Bildbreite. Der Inhalt wird so skaliert, dass er diese
        // Breite gerade fuellt (und in der Hoehe noch passt). Textbreiten wachsen nicht exakt linear mit
        // der Schriftgroesse, deshalb wird nach dem ersten Schritt noch bis zu zweimal nachverkleinert.
        var fraction = panel.ScreenFraction <= 0 ? 0 : Math.Clamp(panel.ScreenFraction, 3, 8);
        var targetWidth = fraction > 0 ? Math.Min(image.Width / fraction, maxWidth) : 0;
        var layout = Measure(baseScale);
        try
        {
            if (fraction > 0)
            {
                for (var pass = 0; pass < 3; pass++)
                {
                    var factor = Math.Min((float)targetWidth / layout.NaturalWidth, (float)maxHeight / layout.Height);
                    if (Math.Abs(factor - 1f) < 0.005f || (pass > 0 && factor >= 1f))
                    {
                        break;
                    }
                    var scale = layout.Scale * factor;
                    layout.Dispose();
                    layout = Measure(scale);
                }
            }

            int Scaled(int pixels) => (int)Math.Round(pixels * layout.Scale);
            var padding = layout.Padding;

            var panelWidth = fraction > 0 ? targetWidth : panel.Width > 0 ? Scaled(panel.Width) : layout.NaturalWidth;
            panelWidth = Math.Min(panelWidth, maxWidth);
            var innerWidth = Math.Max(1, panelWidth - padding * 2);

            int labelColumnWidth;
            if (labelShare > 0)
            {
                labelColumnWidth = (int)Math.Round(innerWidth * labelShare);
            }
            else if (panel.LabelWidth > 0)
            {
                labelColumnWidth = Scaled(panel.LabelWidth);
            }
            else
            {
                labelColumnWidth = (int)Math.Ceiling(layout.MaxLabel) + layout.Gap;
                // Reicht die (feste) Breite nicht fuer beide Spalten, darf die automatische
                // Bezeichnungsspalte hoechstens 45 % beanspruchen - sonst bliebe fuer die Werte kaum Platz.
                if (labelColumnWidth + layout.MaxValue > innerWidth)
                {
                    labelColumnWidth = Math.Min(labelColumnWidth, (int)Math.Round(innerWidth * 0.45));
                }
            }
            labelColumnWidth = Math.Min(labelColumnWidth, innerWidth);
            // Zwischen Bezeichnung und Wert bleibt etwas Luft, auch wenn eine Bezeichnung gekuerzt wird.
            var labelSpace = labelColumnWidth - Math.Min(layout.Gap, Scaled(8));
            var valueSpace = innerWidth - labelColumnWidth;

            // Zu lange Texte: abschneiden mit "…" (Standard) oder in der Spalte umbrechen. Umbrochen wird
            // nicht bei relativer Panelbreite - dort ist der Inhalt schon so skaliert, dass er passt.
            var wrap = panel.TextOverflow == TextOverflow.Wrap && fraction == 0;
            using var wrapFormat = (StringFormat)StringFormat.GenericTypographic.Clone();
            wrapFormat.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
            var textFormat = wrap ? wrapFormat : format;
            // Beschriftung eines QR-Codes: mittig ueber dem Code, zu lang mit "…" gekuerzt.
            using var centeredFormat = (StringFormat)format.Clone();
            centeredFormat.Alignment = StringAlignment.Center;

            int TextLines(string text, Font font, float width)
            {
                if (!wrap || string.IsNullOrWhiteSpace(text) || width <= 0)
                {
                    return 1;
                }
                graphics.MeasureString(text, font, new SizeF(width + 2, 100000f), wrapFormat, out _, out var filled);
                return Math.Max(1, filled);
            }

            // Hoehe jeder Zeile: die erste Textzeile mit dem ueblichen Zeilenabstand, jede weitere
            // (umbrochene) mit der Zeilenhoehe der Schrift.
            var rowHeights = lines.Select(line =>
            {
                if (line.Kind == LineKind.Qr)
                {
                    return layout.QrLabelHeight(line) + layout.QrSide(line, innerWidth) + layout.QrGap;
                }
                if (line.Kind == LineKind.Image)
                {
                    return layout.PictureSize(line, innerWidth).Height + layout.QrGap;
                }
                if (line.Kind == LineKind.Section)
                {
                    var extra = string.IsNullOrEmpty(line.Label) ? 0 : TextLines(line.Label, layout.HeaderFont, innerWidth) - 1;
                    return layout.LineHeight(line) + extra * (int)Math.Ceiling(layout.HeaderFont.GetHeight(graphics));
                }
                var more = Math.Max(TextLines(line.Label, layout.LabelFont, labelSpace), TextLines(line.Value, layout.ValueFont, valueSpace)) - 1;
                return layout.LineHeight(line) + more * (int)Math.Ceiling(layout.ValueFont.GetHeight(graphics));
            }).ToList();
            var panelHeight = Math.Min(padding * 2 + rowHeights.Sum(), maxHeight);

            var (panelX, panelY) = GetPanelOrigin(panel.Position, margin, area.Width, area.Height, panelWidth, panelHeight);
            panelX += area.Left;
            panelY += area.Top;

            // Automatischer Kontrast (colors.autoContrast): Farben mit zu wenig Kontrast zum tatsaechlichen
            // Untergrund - Bild unter dem Panel, darueber die Panelfarbe - auf Schwarz bzw. Weiss umstellen.
            if (config.Colors.AutoContrast)
            {
                var underneath = AverageColor(image, new Rectangle(panelX, panelY, panelWidth, panelHeight));
                var ground = Blend(panelColor, underneath);
                var light = RelativeLuminance(ground) > 0.4;
                var changed = new List<string>();
                Color Fix(Color color, string name, double minimum)
                {
                    if (ContrastRatio(Blend(color, ground), ground) >= minimum)
                    {
                        return color;
                    }
                    changed.Add(name);
                    return light ? Color.FromArgb(color.A, 0x1E, 0x1E, 0x1E) : Color.FromArgb(color.A, 0xFF, 0xFF, 0xFF);
                }
                headerColor = Fix(headerColor, "header", 3.0);
                labelColor = Fix(labelColor, "label", 3.0);
                valueColor = Fix(valueColor, "value", 3.0);
                // Linien und Balkenflaeche sind absichtlich zart - nur umdrehen, wenn sie fast verschwinden.
                separatorColor = Fix(separatorColor, "separator", 1.15);
                barFreeColor = Fix(barFreeColor, "barFree", 1.15);
                if (changed.Count > 0)
                {
                    Console.WriteLine(L.T($"Automatischer Kontrast: {(light ? "heller" : "dunkler")} Untergrund, umgestellt: {string.Join(", ", changed)}.",
                        $"Automatic contrast: {(light ? "light" : "dark")} background, changed: {string.Join(", ", changed)}."));
                }
            }

            var radius = Math.Min(Scaled(panel.CornerRadius), Math.Min(panelWidth, panelHeight) / 2);
            using (var panelPath = RoundedRectangle(panelX, panelY, panelWidth, panelHeight, radius))
            {
                var shadowSize = Scaled(panel.ShadowSize);
                if (shadowSize > 0)
                {
                    DrawShadow(graphics, panelPath, panelX, panelY, panelWidth, panelHeight, radius, shadowSize,
                        shadowColor);
                }

                using var panelBrush = new SolidBrush(panelColor);
                graphics.FillPath(panelBrush, panelPath);
            }

            using var headerBrush = new SolidBrush(headerColor);
            using var labelBrush = new SolidBrush(labelColor);
            using var valueBrush = new SolidBrush(valueColor);

            // Farben aus "colorWhen": je Farbe ein Pinsel, am Ende freigegeben. Leer = Panel-Farbe.
            var ruleBrushes = new Dictionary<string, SolidBrush>(StringComparer.OrdinalIgnoreCase);
            Brush RuleBrush(string? hex, string name, Brush fallback)
            {
                if (string.IsNullOrWhiteSpace(hex))
                {
                    return fallback;
                }
                if (!ruleBrushes.TryGetValue(hex, out var brush))
                {
                    brush = new SolidBrush(PanelColor(hex, name));
                    ruleBrushes[hex] = brush;
                }
                return brush;
            }
            Color RuleColor(string? hex, string name, Color fallback) =>
                string.IsNullOrWhiteSpace(hex) ? fallback : PanelColor(hex, name);

            // Zeichnen in ein Rechteck fester Breite: was nicht hineinpasst, wird mit "…" gekuerzt.
            // 2 Pixel Zugabe, damit ein exakt passender Text nicht durch Rundung gekuerzt wird.
            void DrawTextIfAny(string text, Font font, Brush brush, float x, float y, float width, int height)
            {
                if (!string.IsNullOrWhiteSpace(text) && width > 0)
                {
                    graphics.DrawString(text, font, brush, new RectangleF(x, y, width + 2, height), textFormat);
                }
            }

            // Lage jeder gezeichneten Zeile - danach richten sich die Rahmen um Abschnitte und Zeilen.
            var drawnRows = new List<(InfoLine Line, int Top, int Height)>();

            var y = panelY + padding;
            for (var row = 0; row < lines.Count; row++)
            {
                var line = lines[row];
                var height = rowHeights[row];
                if (y + height > panelY + panelHeight)
                {
                    break; // mehr Zeilen, als auf den Bildschirm passen
                }
                drawnRows.Add((line, y, height));

                if (line.Separator)
                {
                    // In der Mitte des Leerraums, um ein Fuenftel der Zeilenhoehe angehoben wie die Rahmen -
                    // Text steht oben in seiner Zeile, so wirkt der Strich mittig zwischen den Texten.
                    var thickness = Math.Max(1, (int)Math.Round(Math.Max(1, panel.SeparatorWidth) * layout.Scale));
                    var lineY = y + height / 2 - Math.Max(1, layout.ValueLineHeight / 5) + thickness / 2;
                    using var separatorPen = new Pen(separatorColor, thickness);
                    graphics.DrawLine(separatorPen, panelX + padding, lineY, panelX + panelWidth - padding, lineY);
                }
                else if (line.Kind == LineKind.Section)
                {
                    DrawTextIfAny(line.Label, layout.HeaderFont, headerBrush, panelX + padding, y, innerWidth, height);
                }
                else if (line.Kind == LineKind.Qr)
                {
                    var labelHeight = layout.QrLabelHeight(line);
                    if (labelHeight > 0)
                    {
                        graphics.DrawString(line.Label, layout.LabelFont, labelBrush, new RectangleF(panelX + padding, y, innerWidth, labelHeight), centeredFormat);
                    }
                    var side = layout.QrSide(line, innerWidth);
                    DrawQrCode(graphics, qrCodes[line], panelX + (panelWidth - side) / 2, y + labelHeight, side / qrCodes[line].GetLength(0));
                }
                else if (line.Kind == LineKind.Image)
                {
                    var size = layout.PictureSize(line, innerWidth);
                    var x = line.Align switch
                    {
                        ImageAlign.Left => panelX + padding,
                        ImageAlign.Right => panelX + panelWidth - padding - size.Width,
                        _ => panelX + (panelWidth - size.Width) / 2
                    };
                    // Immer voll deckend - panel.opacity gilt fuer Bilder bewusst nicht.
                    DrawPicture(graphics, pictures[line], new Rectangle(x, y, size.Width, size.Height), 1f);
                }
                else
                {
                    var colors = line.Colors;
                    DrawTextIfAny(line.Label, layout.LabelFont, RuleBrush(colors?.LabelColor, "colorWhen.labelColor", labelBrush), panelX + padding, y, labelSpace, height);
                    // Der Text bekommt nur die Hoehe ueber dem Balken, sonst liefe ein Umbruch in ihn hinein.
                    DrawTextIfAny(line.Value, layout.ValueFont, RuleBrush(colors?.Color, "colorWhen.color", valueBrush), panelX + padding + labelColumnWidth, y, valueSpace, height - layout.BarBlock(line));
                    if (line.Bar is { } barFraction && valueSpace > 0)
                    {
                        // Mit Text: unter dem Text, im Zeilenabstand. Ohne Text: auf Hoehe der Schrift der Bezeichnung.
                        var barTop = layout.BarBlock(line) > 0
                            ? y + height - layout.BarBlock(line) - (int)Math.Round(layout.FontSize * 0.25f)
                            : y + (int)Math.Round((layout.FontSize * 1.3f - layout.BarHeight) / 2f);
                        DrawBar(graphics, panelX + padding + labelColumnWidth, barTop, valueSpace, layout.BarHeight, barFraction,
                            RuleColor(colors?.BarColor, "colorWhen.barColor", barUsedColor), barFreeColor);
                    }
                }
                y += height;
            }

            DrawBorders(graphics, config.Border, borderColor, drawnRows, new Rectangle(panelX, panelY, panelWidth, panelHeight), radius,
                padding, labelColumnWidth, Math.Min(layout.Gap, Scaled(8)), layout.ValueLineHeight, layout.Scale);

            foreach (var brush in ruleBrushes.Values)
            {
                brush.Dispose();
            }

            Save(image, outputImagePath);
            return new Rectangle(panelX, panelY, panelWidth, panelHeight);
        }
        finally
        {
            layout.Dispose();
        }
    }

    /// <summary>
    /// Die frei positionierten Bilder ("overlays") auf den Hintergrund: Groesse und Rand wachsen mit der
    /// Windows-Skalierung, Lage wie beim Panel (innerhalb von <paramref name="area"/>, also auf Wunsch
    /// neben der Taskleiste). Je Overlay "monitors": All oder Primary, ohne Angabe wie monitors.panel.
    /// </summary>
    private static void DrawOverlays(Graphics graphics, AppConfig config, MonitorTarget target, Rectangle area, float scale)
    {
        foreach (var overlay in config.Overlays ?? new List<OverlayConfig>())
        {
            if (!target.Matches(overlay.Monitors ?? config.Monitors.Panel))
            {
                continue;
            }
            string? path;
            try
            {
                path = config.ResolvePath(overlay.Path);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(L.T($"Warnung: Overlay \"{overlay.Path}\": ungültiger Pfad ({ex.Message}) – wird ausgelassen.",
                    $"Warning: overlay \"{overlay.Path}\": invalid path ({ex.Message}) – skipped."));
                continue;
            }
            if (path == null)
            {
                continue;
            }
            using var picture = TryLoadPicture(path, "Overlay");
            if (picture == null)
            {
                continue;
            }
            var height = (overlay.Height is > 0 ? overlay.Height.Value : picture.Height) * scale;
            var width = height * picture.Width / Math.Max(1, picture.Height);
            var margin = (int)Math.Round(Math.Max(0, overlay.Margin) * scale);
            // Nie groesser als die Flaeche abzueglich Rand - sonst ragte es aus dem Bildschirm.
            var fit = Math.Min(1f, Math.Min((area.Width - margin * 2) / width, (area.Height - margin * 2) / height));
            var size = new Size(Math.Max(1, (int)Math.Round(width * fit)), Math.Max(1, (int)Math.Round(height * fit)));
            var (x, y) = GetPanelOrigin(overlay.Position, margin, area.Width, area.Height, size.Width, size.Height);
            DrawPicture(graphics, picture, new Rectangle(area.Left + x, area.Top + y, size.Width, size.Height), Math.Clamp(overlay.Opacity, 0, 100) / 100f);
        }
    }

    /// <summary>
    /// Beschriftete Bereiche ("zones"): halbtransparente Flaechen mit Titel oben links. Lage von der Ecke
    /// "position" aus um X/Y versetzt, alles in Pixeln bei 100 % und mit der Windows-Skalierung; innerhalb von
    /// <paramref name="area"/> (also auf Wunsch neben der Taskleiste). Ein Fehler in einem Bereich (z. B.
    /// ungueltige Farbe) laesst nur diesen aus.
    /// </summary>
    private static void DrawZones(Graphics graphics, AppConfig config, MonitorTarget target, Rectangle area, float scale)
    {
        foreach (var zone in config.Zones ?? new List<ZoneConfig>())
        {
            if (!target.Matches(zone.Monitors ?? config.Monitors.Panel))
            {
                continue;
            }
            try
            {
                var width = Math.Max(1, (int)Math.Round(zone.Width * scale));
                var height = Math.Max(1, (int)Math.Round(zone.Height * scale));
                var offsetX = (int)Math.Round(zone.X * scale);
                var offsetY = (int)Math.Round(zone.Y * scale);
                var x = zone.Position switch
                {
                    PanelPosition.TopLeft or PanelPosition.MiddleLeft or PanelPosition.BottomLeft => offsetX,
                    PanelPosition.TopRight or PanelPosition.MiddleRight or PanelPosition.BottomRight => area.Width - width - offsetX,
                    _ => (area.Width - width) / 2 + offsetX
                };
                var y = zone.Position switch
                {
                    PanelPosition.TopLeft or PanelPosition.TopCenter or PanelPosition.TopRight => offsetY,
                    PanelPosition.BottomLeft or PanelPosition.BottomCenter or PanelPosition.BottomRight => area.Height - height - offsetY,
                    _ => (area.Height - height) / 2 + offsetY
                };
                var radius = Math.Min(Math.Max(0, (int)Math.Round(zone.CornerRadius * scale)), Math.Min(width, height) / 2);
                using var path = RoundedRectangle(area.Left + x, area.Top + y, width, height, radius);
                using (var fill = new SolidBrush(ParseColor(zone.Background, "zones.background")))
                {
                    graphics.FillPath(fill, path);
                }
                if (!string.IsNullOrWhiteSpace(zone.BorderColor))
                {
                    using var pen = new Pen(ParseColor(zone.BorderColor, "zones.borderColor"), Math.Max(1f, scale));
                    graphics.DrawPath(pen, path);
                }
                if (!string.IsNullOrWhiteSpace(zone.Title))
                {
                    var size = Math.Clamp((zone.TitleSize ?? config.Font.HeaderSize) * scale, 4f, 400f);
                    using var font = CreateFontSafe(config.Font.Family, size, FontStyle.Bold);
                    using var brush = new SolidBrush(ParseColor(zone.TitleColor, "zones.titleColor"));
                    using var format = (StringFormat)StringFormat.GenericTypographic.Clone();
                    format.FormatFlags |= StringFormatFlags.NoWrap;
                    format.Trimming = StringTrimming.EllipsisCharacter;
                    var padding = Math.Max(radius / 2f, size * 0.6f);
                    var text = new RectangleF(area.Left + x + padding, area.Top + y + padding * 0.7f,
                        Math.Max(1, width - padding * 2), Math.Max(1, height - padding));
                    graphics.DrawString(zone.Title, font, brush, text, format);
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(L.T($"Warnung: Bereich \"{zone.Title}\": {ex.Message} – wird ausgelassen.", $"Warning: zone \"{zone.Title}\": {ex.Message} – skipped."));
            }
        }
    }

    /// <summary>Ein Bild in ein Rechteck, hochwertig skaliert und mit der Deckkraft <paramref name="opacity"/> (0 bis 1).</summary>
    private static void DrawPicture(Graphics graphics, Bitmap picture, Rectangle target, float opacity)
    {
        if (opacity <= 0)
        {
            return;
        }
        var state = graphics.Save();
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        graphics.CompositingQuality = CompositingQuality.HighQuality;
        // TileFlipXY: kein heller/dunkler Saum am Rand beim Skalieren (wie beim Hintergrundbild).
        using var attributes = new ImageAttributes();
        attributes.SetWrapMode(WrapMode.TileFlipXY);
        if (opacity < 1)
        {
            attributes.SetColorMatrix(new ColorMatrix { Matrix33 = opacity });
        }
        graphics.DrawImage(picture, target, 0, 0, picture.Width, picture.Height, GraphicsUnit.Pixel, attributes);
        graphics.Restore(state);
    }

    /// <summary>
    /// Laedt ein Bild wie das Hintergrundbild (Stream, eigene 32-Bit-Kopie, keine Dateisperre). Fehlt es
    /// oder ist es nicht lesbar (z. B. SVG, WebP), gibt es eine Warnung und null.
    /// </summary>
    private static Bitmap? TryLoadPicture(string path, string what)
    {
        if (!File.Exists(path))
        {
            Console.Error.WriteLine(L.T($"Warnung: {what}: Bild nicht gefunden: {path} – wird ausgelassen.", $"Warning: {what}: image not found: {path} – skipped."));
            return null;
        }
        Bitmap? copy = null;
        try
        {
            using var stream = File.OpenRead(path);
            using var source = Image.FromStream(stream);
            copy = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb);
            copy.SetResolution(96, 96);
            using (var g = Graphics.FromImage(copy))
            {
                g.DrawImage(source, 0, 0, source.Width, source.Height);
            }
            var loaded = copy;
            copy = null;
            return loaded;
        }
        catch (Exception ex)
        {
            copy?.Dispose();
            Console.Error.WriteLine(L.T($"Warnung: {what}: Bild nicht lesbar: {path} ({ex.Message}) – wird ausgelassen.", $"Warning: {what}: image not readable: {path} ({ex.Message}) – skipped."));
            return null;
        }
    }

    /// <summary>Die geladenen Bilder der Panel-Zeilen eines Laufs - am Ende alle freigegeben.</summary>
    private sealed class PictureSet : Dictionary<InfoLine, Bitmap>, IDisposable
    {
        public PictureSet() : base(ReferenceEqualityComparer.Instance)
        {
        }

        public void Dispose()
        {
            foreach (var picture in Values)
            {
                picture.Dispose();
            }
            Clear();
        }
    }

    /// <summary>
    /// QR-Code mit Ruhezone: weisse Flaeche, schwarze Module - immer voll deckend und ohne Kantenglaettung,
    /// unabhaengig von Panel-Farbe und Deckkraft, damit jede Handykamera ihn liest. Zusammenhaengende
    /// Module einer Reihe werden als ein Rechteck gezeichnet.
    /// </summary>
    private static void DrawQrCode(Graphics graphics, bool[,] matrix, int x, int y, int modulePixels)
    {
        var modules = matrix.GetLength(0);
        var side = modules * modulePixels;
        var state = graphics.Save();
        graphics.SmoothingMode = SmoothingMode.None;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        graphics.FillRectangle(Brushes.White, x, y, side, side);
        var dark = new List<Rectangle>();
        for (var row = 0; row < modules; row++)
        {
            for (var column = 0; column < modules; column++)
            {
                if (!matrix[row, column])
                {
                    continue;
                }
                var start = column;
                while (column + 1 < modules && matrix[row, column + 1])
                {
                    column++;
                }
                dark.Add(new Rectangle(x + start * modulePixels, y + row * modulePixels, (column - start + 1) * modulePixels, modulePixels));
            }
        }
        if (dark.Count > 0)
        {
            graphics.FillRectangles(Brushes.Black, dark.ToArray());
        }
        graphics.Restore(state);
    }

    /// <summary>
    /// Balken mit runden Enden: die ganze Laenge in der Farbe "frei", davon der Anteil
    /// <paramref name="fraction"/> (0 bis 1) von links in der Farbe "belegt".
    /// </summary>
    private static void DrawBar(Graphics graphics, int x, int y, int width, int height, double fraction, Color used, Color free)
    {
        var radius = height / 2;
        using (var freeBrush = new SolidBrush(free))
        using (var whole = RoundedRectangle(x, y, width, height, radius))
        {
            graphics.FillPath(freeBrush, whole);
        }
        var usedWidth = (int)Math.Round(width * Math.Clamp(fraction, 0, 1));
        if (usedWidth <= 0)
        {
            return;
        }
        // Auf die Form des ganzen Balkens beschneiden: so bleibt das linke Ende rund und ein fast
        // voller Balken laeuft sauber in das rechte Ende.
        using var usedBrush = new SolidBrush(used);
        using var clip = RoundedRectangle(x, y, width, height, radius);
        var state = graphics.Save();
        graphics.SetClip(clip, CombineMode.Intersect);
        using (var part = RoundedRectangle(x, y, Math.Max(usedWidth, height), height, radius))
        {
            graphics.FillPath(usedBrush, part);
        }
        graphics.Restore(state);
    }

    /// <summary>
    /// Zeichnet den Rahmen aus "border": um das ganze Panel, je Abschnitt (Ueberschrift mit ihren
    /// Zeilen) oder als Gitter um jede Zeile. Die Linien liegen im vorhandenen Innenabstand und
    /// Zeilenabstand - Groesse und Lage des Panels aendern sich durch den Rahmen nicht.
    /// </summary>
    private static void DrawBorders(Graphics graphics, BorderConfig border, Color color, List<(InfoLine Line, int Top, int Height)> rows, Rectangle panel,
        int radius, int padding, int labelColumnWidth, int labelGap, int valueLineHeight, float scale)
    {
        if (border.Width <= 0)
        {
            return;
        }

        var width = Math.Max(1, (int)Math.Round(border.Width * scale));
        using var pen = new Pen(color, width)
        {
            DashStyle = border.Style switch
            {
                BorderLine.Dotted => DashStyle.Dot,
                BorderLine.Dashed => DashStyle.Dash,
                _ => DashStyle.Solid
            }
        };

        if (border.Scope == BorderScope.Panel)
        {
            // Die Linie liegt ganz innerhalb der Panelflaeche: um die halbe Strichstaerke nach innen.
            var half = width / 2;
            using var path = RoundedRectangle(panel.X + half, panel.Y + half, panel.Width - width, panel.Height - width, Math.Max(0, radius - half));
            graphics.DrawPath(pen, path);
            return;
        }

        // Kasten und Gitter ragen seitlich um den halben Innenabstand ueber den Text hinaus. Der Text
        // steht oben in seiner Zeile, der Zeilenabstand darunter - die Linien liegen deshalb um ein
        // Fuenftel der Zeilenhoehe hoeher, dann sitzt der Text mittig zwischen ihnen.
        var side = Math.Max(1, padding / 2);
        var lift = Math.Max(1, valueLineHeight / 5);
        var left = panel.X + padding - side;
        var right = panel.Right - padding + side;
        var corner = Math.Min(radius / 2, side);

        if (border.Scope == BorderScope.Sections)
        {
            // Ein Abschnitt reicht von einer Ueberschrift (oder der ersten Zeile) bis vor den naechsten
            // Leerraum bzw. die naechste Ueberschrift.
            var start = -1;
            for (var i = 0; i <= rows.Count; i++)
            {
                var isSection = i < rows.Count && rows[i].Line.Kind == LineKind.Section;
                var isSpacer = isSection && string.IsNullOrEmpty(rows[i].Line.Label);
                if (start >= 0 && (i == rows.Count || isSection))
                {
                    var top = rows[start].Top - lift;
                    var bottom = rows[i - 1].Top + rows[i - 1].Height - lift;
                    using var box = RoundedRectangle(left, top, right - left, bottom - top, corner);
                    graphics.DrawPath(pen, box);
                    start = -1;
                }
                if (i < rows.Count && !isSpacer && start < 0)
                {
                    start = i;
                }
            }
            return;
        }

        // Rows: jede Wertzeile bekommt Linien oben und unten, aufeinanderfolgende Zeilen teilen sie
        // sich; dazu die Seiten und eine Trennlinie zwischen Bezeichnung und Wert.
        var divider = panel.X + padding + labelColumnWidth - labelGap / 2;
        for (var i = 0; i < rows.Count; i++)
        {
            if (rows[i].Line.Kind != LineKind.Value)
            {
                continue;
            }
            var top = rows[i].Top - lift;
            var bottom = rows[i].Top + rows[i].Height - lift;
            var firstOfRun = i == 0 || rows[i - 1].Line.Kind != LineKind.Value;
            if (firstOfRun)
            {
                graphics.DrawLine(pen, left, top, right, top);
            }
            graphics.DrawLine(pen, left, bottom, right, bottom);
            graphics.DrawLine(pen, left, top, left, bottom);
            graphics.DrawLine(pen, right, top, right, bottom);
            if (divider > left && divider < right)
            {
                graphics.DrawLine(pen, divider, top, divider, bottom);
            }
        }
    }

    /// <summary>Schriften und Masse des Panels fuer einen bestimmten Skalierungsfaktor.</summary>
    private sealed class PanelLayout : IDisposable
    {
        public float Scale;
        public Font HeaderFont = null!;
        public Font LabelFont = null!;
        public Font ValueFont = null!;
        public int Padding;
        public int Gap;
        public int ValueLineHeight;
        public int SectionHeaderHeight;
        public int SpacerHeight;
        public int BarHeight;
        public int BarGap;
        public float FontSize;

        /// <summary>Zusaetzliche Hoehe einer Zeile fuer einen Balken unter dem Text; ein Balken ohne Text braucht keine.</summary>
        public int BarBlock(InfoLine line) =>
            line.Kind == LineKind.Value && line.Bar != null && !string.IsNullOrWhiteSpace(line.Value) ? BarHeight + BarGap : 0;
        public float MaxLabel;
        public float MaxValue;
        public int NaturalWidth;
        public int Height;

        public int LineHeight(InfoLine line) => line.Kind switch
        {
            LineKind.Section => string.IsNullOrEmpty(line.Label) ? SpacerHeight : SectionHeaderHeight,
            LineKind.Qr => QrLabelHeight(line) + QrSide(line, int.MaxValue) + QrGap,
            LineKind.Image => PictureSize(line, int.MaxValue).Height + QrGap,
            _ => ValueLineHeight + BarBlock(line)
        };

        /// <summary>Originalgroesse jedes Bilds der Panel-Zeilen.</summary>
        public Dictionary<InfoLine, Size> PictureSizes = new(ReferenceEqualityComparer.Instance);

        /// <summary>
        /// Groesse eines Bilds im Panel: die eingestellte Hoehe mal Skalierung, Breite im Seitenverhaeltnis;
        /// breiter als <paramref name="maxWidth"/> wird es im Ganzen verkleinert.
        /// </summary>
        public Size PictureSize(InfoLine line, int maxWidth)
        {
            var original = PictureSizes[line];
            var height = Math.Max(1f, line.Size * Scale);
            var width = height * original.Width / Math.Max(1, original.Height);
            if (width > maxWidth)
            {
                height *= maxWidth / width;
                width = maxWidth;
            }
            return new Size(Math.Max(1, (int)Math.Round(width)), Math.Max(1, (int)Math.Round(height)));
        }

        /// <summary>Anzahl der Module je Seite (samt Ruhezone) jedes QR-Codes.</summary>
        public Dictionary<InfoLine, int> QrModules = new(ReferenceEqualityComparer.Instance);

        /// <summary>Hoehe der Beschriftung ueber einem QR-Code; ohne Beschriftung keine.</summary>
        public int QrLabelHeight(InfoLine line) => string.IsNullOrWhiteSpace(line.Label) ? 0 : ValueLineHeight;

        /// <summary>Abstand unter einem QR-Code zur naechsten Zeile.</summary>
        public int QrGap => (int)Math.Round(FontSize * 0.5f);

        /// <summary>
        /// Kantenlaenge eines QR-Codes in Pixeln: ganze Pixel je Modul (sonst verschwimmen die Kanten),
        /// mindestens 2 - kleiner liest keine Handykamera zuverlaessig. Hoechstens <paramref name="maxSide"/>,
        /// solange dabei 2 Pixel je Modul bleiben.
        /// </summary>
        public int QrSide(InfoLine line, int maxSide)
        {
            var modules = QrModules[line];
            var perModule = Math.Max(2, (int)Math.Round(line.Size * Scale / modules));
            perModule = Math.Max(2, Math.Min(perModule, maxSide / modules));
            return perModule * modules;
        }

        public void Dispose()
        {
            HeaderFont.Dispose();
            LabelFont.Dispose();
            ValueFont.Dispose();
        }
    }

    /// <summary>Groesse eines Bildes in Pixeln, ohne es ganz zu laden; null, wenn es nicht lesbar ist.</summary>
    public static Size? TryGetImageSize(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            using var image = Image.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: false);
            return image.Size;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Wuerde bei dieser Anpassung auf diesem Monitor ein Teil des Bildes fehlen? Das ist der Fall, wenn
    /// das Bild ein anderes Seitenverhaeltnis hat als der Monitor und weder eingepasst noch gedehnt
    /// wird - bei None entscheidet dann Windows, was abgeschnitten wird (auch vom Panel).
    /// </summary>
    public static bool CutsOffImage(WallpaperFit fit, Size image, MonitorTarget monitor)
    {
        if (fit is WallpaperFit.Fit or WallpaperFit.Stretch || (image.Width == monitor.Width && image.Height == monitor.Height))
        {
            return false;
        }
        if (fit is WallpaperFit.Center or WallpaperFit.Tile)
        {
            return true;
        }
        var aspectRatio = (double)image.Width / image.Height / ((double)monitor.Width / monitor.Height);
        return Math.Abs(aspectRatio - 1) > 0.01;
    }

    private static GraphicsPath RoundedRectangle(int x, int y, int width, int height, int radius)
    {
        var path = new GraphicsPath();
        if (radius <= 0)
        {
            path.AddRectangle(new Rectangle(x, y, width, height));
            return path;
        }

        var diameter = radius * 2;
        path.AddArc(x, y, diameter, diameter, 180, 90);
        path.AddArc(x + width - diameter, y, diameter, diameter, 270, 90);
        path.AddArc(x + width - diameter, y + height - diameter, diameter, diameter, 0, 90);
        path.AddArc(x, y + height - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    /// <summary>
    /// Weicher Schatten: GDI+ kennt keinen Weichzeichner, deshalb viele nach aussen wachsende Formen mit
    /// geringer Deckkraft uebereinander - am Panelrand addieren sie sich zur Schattenfarbe, nach aussen
    /// laufen sie aus. Ein Schlagschatten: die Form des Panels, schraeg nach rechts unten versetzt -
    /// der Versatz ist groesser als der weiche Rand, deshalb bleibt oben und links nichts sichtbar.
    /// Die Panelflaeche selbst wird ausgespart, sonst wuerde der Schatten durch den halbtransparenten
    /// Hintergrund scheinen und ihn abdunkeln.
    /// </summary>
    private static void DrawShadow(Graphics graphics, GraphicsPath panelPath, int x, int y, int width, int height, int radius, int size, Color color)
    {
        var blur = Math.Max(1, size * 2 / 5);
        var offset = size - blur;
        var layerAlpha = 1 - Math.Pow(1 - color.A / 255.0, 1.0 / (blur + 1));
        using var brush = new SolidBrush(Color.FromArgb(Math.Clamp((int)Math.Round(layerAlpha * 255), 1, 255), color));

        var state = graphics.Save();
        graphics.SetClip(panelPath, CombineMode.Exclude);
        for (var grow = blur; grow >= 0; grow--)
        {
            using var layer = RoundedRectangle(x - grow + offset, y - grow + offset, width + grow * 2, height + grow * 2, radius + grow);
            graphics.FillPath(brush, layer);
        }
        graphics.Restore(state);
    }

    private static void Save(Bitmap image, string outputImagePath)
    {
        var directory = Path.GetDirectoryName(outputImagePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        switch (Path.GetExtension(outputImagePath).ToLowerInvariant())
        {
            case ".png":
                image.Save(outputImagePath, ImageFormat.Png);
                break;
            case ".bmp":
                image.Save(outputImagePath, ImageFormat.Bmp);
                break;
            default:
                var jpegCodec = ImageCodecInfo.GetImageEncoders().First(codec => codec.FormatID == ImageFormat.Jpeg.Guid);
                using (var parameters = new EncoderParameters(1))
                {
                    parameters.Param[0] = new EncoderParameter(Encoder.Quality, JpegQuality);
                    image.Save(outputImagePath, jpegCodec, parameters);
                }
                break;
        }
    }

    private static (int X, int Y) GetPanelOrigin(PanelPosition position, int margin, int imageWidth, int imageHeight, int panelWidth, int panelHeight)
    {
        var left = margin;
        var center = (imageWidth - panelWidth) / 2;
        var right = imageWidth - panelWidth - margin;
        var top = margin;
        var middle = (imageHeight - panelHeight) / 2;
        var bottom = imageHeight - panelHeight - margin;

        var (x, y) = position switch
        {
            PanelPosition.TopLeft => (left, top),
            PanelPosition.TopCenter => (center, top),
            PanelPosition.MiddleLeft => (left, middle),
            PanelPosition.Center => (center, middle),
            PanelPosition.MiddleRight => (right, middle),
            PanelPosition.BottomLeft => (left, bottom),
            PanelPosition.BottomCenter => (center, bottom),
            PanelPosition.BottomRight => (right, bottom),
            _ => (right, top)
        };
        return (Math.Max(0, x), Math.Max(0, y));
    }

    /// <summary>#RRGGBB oder #RRGGBBAA (das fuehrende # ist optional).</summary>
    /// <summary>Mittlere Farbe eines Bildausschnitts - ueber ein Raster von hoechstens 64 x 64 Punkten.</summary>
    internal static Color AverageColor(Bitmap image, Rectangle region)
    {
        region.Intersect(new Rectangle(0, 0, image.Width, image.Height));
        if (region.Width <= 0 || region.Height <= 0)
        {
            return Color.Black;
        }
        long r = 0, g = 0, b = 0, n = 0;
        var stepX = Math.Max(1, region.Width / 64);
        var stepY = Math.Max(1, region.Height / 64);
        var data = image.LockBits(region, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (var y = 0; y < region.Height; y += stepY)
            {
                for (var x = 0; x < region.Width; x += stepX)
                {
                    var pixel = System.Runtime.InteropServices.Marshal.ReadInt32(data.Scan0, y * data.Stride + x * 4);
                    r += (pixel >> 16) & 0xFF;
                    g += (pixel >> 8) & 0xFF;
                    b += pixel & 0xFF;
                    n++;
                }
            }
        }
        finally
        {
            image.UnlockBits(data);
        }
        return Color.FromArgb((int)(r / n), (int)(g / n), (int)(b / n));
    }

    /// <summary>Farbe mit Deckkraft ueber einem deckenden Untergrund.</summary>
    internal static Color Blend(Color top, Color ground)
    {
        var a = top.A / 255.0;
        int Mix(int t, int u) => (int)Math.Round(t * a + u * (1 - a));
        return Color.FromArgb(Mix(top.R, ground.R), Mix(top.G, ground.G), Mix(top.B, ground.B));
    }

    /// <summary>Relative Leuchtdichte nach WCAG (0 = schwarz, 1 = weiss).</summary>
    internal static double RelativeLuminance(Color color)
    {
        static double Channel(int value)
        {
            var c = value / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(color.R) + 0.7152 * Channel(color.G) + 0.0722 * Channel(color.B);
    }

    /// <summary>Kontrastverhaeltnis nach WCAG (1 bis 21).</summary>
    internal static double ContrastRatio(Color a, Color b)
    {
        var la = RelativeLuminance(a);
        var lb = RelativeLuminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    public static Color ParseColor(string hex, string settingName)
    {
        var digits = (hex ?? "").Trim().TrimStart('#');
        if ((digits.Length == 6 || digits.Length == 8) &&
            uint.TryParse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value))
        {
            if (digits.Length == 6)
            {
                value = (value << 8) | 0xFF;
            }
            return Color.FromArgb((int)(value & 0xFF), (int)(value >> 24), (int)((value >> 16) & 0xFF), (int)((value >> 8) & 0xFF));
        }
        throw new InvalidOperationException(L.T(
            $"Konfiguration: '{hex}' bei {settingName} ist keine gueltige Farbe (erwartet #RRGGBB oder #RRGGBBAA).",
            $"Configuration: '{hex}' at {settingName} is not a valid color (expected #RRGGBB or #RRGGBBAA)."));
    }

    private static Bitmap LoadBaseImage(string? baseImagePath, Color fallbackBackground, MonitorTarget monitor)
    {
        if (baseImagePath != null && File.Exists(baseImagePath))
        {
            Bitmap? copy = null;
            try
            {
                // Ueber einen Stream laden und in eine eigene 32-Bit-Bitmap kopieren: so bleibt die
                // Quelldatei nicht gesperrt, und indizierte Formate (GIF, 8-Bit-PNG) werden zeichenbar.
                using var stream = File.OpenRead(baseImagePath);
                using var source = Image.FromStream(stream);
                copy = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(copy))
                {
                    g.DrawImage(source, 0, 0, source.Width, source.Height);
                }
                var loaded = copy;
                copy = null;
                return loaded;
            }
            catch
            {
                // Kaputtes/nicht unterstuetztes Bildformat - dann eben synthetischer Hintergrund.
                copy?.Dispose();
            }
        }

        var image = new Bitmap(monitor.Width, monitor.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(image))
        {
            g.Clear(fallbackBackground);
        }
        return image;
    }

    /// <summary>
    /// Bringt das Bild auf die Aufloesung des Monitors - wie die Windows-Einstellungen "Ausfuellen"
    /// (Fill: mittig beschnitten), "Anpassen" (Fit: ganzes Bild, Raender in der Hintergrundfarbe),
    /// "Dehnen" (Stretch), "Zentriert" (Center) und "Nebeneinander" (Tile). Uebernimmt das uebergebene Bild.
    /// </summary>
    private static Bitmap FitToScreen(Bitmap source, WallpaperFit fit, Color background, MonitorTarget monitor)
    {
        var width = monitor.Width;
        var height = monitor.Height;
        if (source.Width == width && source.Height == height)
        {
            return source;
        }

        using (source)
        {
            var result = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            using var g = Graphics.FromImage(result);
            g.Clear(background);

            if (fit == WallpaperFit.Tile)
            {
                // Quelle auf 96 DPI normieren, sonst kachelt der TextureBrush in der DPI-Groesse der Datei.
                source.SetResolution(result.HorizontalResolution, result.VerticalResolution);
                using var brush = new TextureBrush(source, WrapMode.Tile);
                g.FillRectangle(brush, 0, 0, width, height);
                return result;
            }

            var factorX = (float)width / source.Width;
            var factorY = (float)height / source.Height;
            if (fit == WallpaperFit.Fill)
            {
                factorX = factorY = Math.Max(factorX, factorY);
            }
            else if (fit == WallpaperFit.Fit)
            {
                factorX = factorY = Math.Min(factorX, factorY);
            }
            else if (fit == WallpaperFit.Center)
            {
                factorX = factorY = 1;
            }
            var scaledWidth = source.Width * factorX;
            var scaledHeight = source.Height * factorY;

            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            // TileFlipXY verhindert den hellen/dunklen Saum, den GDI+ beim Skalieren sonst am Bildrand erzeugt.
            using var attributes = new ImageAttributes();
            attributes.SetWrapMode(WrapMode.TileFlipXY);
            var corners = new PointF[]
            {
                new((width - scaledWidth) / 2, (height - scaledHeight) / 2),
                new((width + scaledWidth) / 2, (height - scaledHeight) / 2),
                new((width - scaledWidth) / 2, (height + scaledHeight) / 2)
            };
            g.DrawImage(source, corners, new RectangleF(0, 0, source.Width, source.Height), GraphicsUnit.Pixel, attributes);
            return result;
        }
    }

    private static readonly string[] FallbackFontFamilies = { "Consolas", "Segoe UI", "Tahoma", "Arial", "Verdana" };

    // Einmal je Prozess: jede InstalledFontCollection legt fuer alle Schriften neue FontFamily-Objekte an
    // (GDI+-Handles), und gerendert wird bis zu zwoelfmal je Lauf - in --watch und im Editor dauerhaft.
    // Die Sammlung bleibt absichtlich offen; die daraus erzeugten Fonts verweisen auf ihre Familien.
    private static readonly Lazy<FontFamily[]> InstalledFamilies = new(() => new InstalledFontCollection().Families);

    /// <summary>
    /// GDI+ ersetzt eine unbekannte Schrift stillschweigend durch "Microsoft Sans Serif" bzw. wirft bei
    /// ganz fehlenden Schriften eine wenig hilfreiche ArgumentException. Deshalb wird hier ausdruecklich
    /// gegen die installierten Familien geprueft: gewuenschte Schrift, dann die Fallback-Kette, dann die
    /// erste verfuegbare Systemschrift, sonst eine klare Fehlermeldung.
    /// </summary>
    private static Font CreateFontSafe(string familyName, float size, FontStyle style)
    {
        var families = InstalledFamilies.Value;

        foreach (var candidate in new[] { familyName }.Concat(FallbackFontFamilies).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var family = families.FirstOrDefault(f => string.Equals(f.Name, candidate, StringComparison.OrdinalIgnoreCase));
            if (family != null && TryCreateFont(family, size, style) is { } font)
            {
                return font;
            }
        }

        foreach (var family in families)
        {
            if (TryCreateFont(family, size, style) is { } font)
            {
                return font;
            }
        }

        throw new InvalidOperationException(L.T(
            "Auf diesem System ist keine einzige Systemschrift registriert - " +
            "das ist z.B. auf sehr schlanken Windows Server Core-Installationen ohne 'Desktop Experience' " +
            "moeglich. Bitte das Feature 'Desktop Experience' bzw. mindestens ein Sprachpaket/Schriftpaket installieren.",
            "Not a single system font is registered on this system - " +
            "this can happen e.g. on very lean Windows Server Core installations without 'Desktop Experience'. " +
            "Please install the 'Desktop Experience' feature or at least one language pack/font pack."));
    }

    private static Font? TryCreateFont(FontFamily family, float size, FontStyle style)
    {
        // Nicht jede Familie hat jeden Schnitt (manche z.B. nur Bold) - gewuenschten Stil, dann Regular, dann irgendeinen.
        foreach (var candidateStyle in new[] { style, FontStyle.Regular, FontStyle.Bold, FontStyle.Italic }.Distinct())
        {
            if (!family.IsStyleAvailable(candidateStyle))
            {
                continue;
            }
            try
            {
                // Groesse in Pixeln, damit das Ergebnis nicht von der DPI-Angabe des Hintergrundbilds abhaengt.
                return new Font(family, size, candidateStyle, GraphicsUnit.Pixel);
            }
            catch
            {
                // naechster Stil
            }
        }
        return null;
    }
}
