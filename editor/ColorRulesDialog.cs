namespace BgInfoReloaded.Editor;

/// <summary>
/// Bearbeitet "colorWhen" einer Zeile: je Regel eine Bedingung und bis zu drei Farben (Wert, Balken,
/// Bezeichnung). Die erste zutreffende Regel gilt - deshalb laesst sich die Reihenfolge verschieben.
/// Farben per Doppelklick aus dem Farbwaehler oder als #RRGGBB / #RRGGBBAA eintippen.
/// </summary>
public sealed class ColorRulesDialog : Form
{
    private const int WhenColumn = 0;
    private static (string Name, string Caption)[] ColorColumns =>
    [
        ("color", L.T("Farbe Wert", "Value color")),
        ("barColor", L.T("Farbe Balken", "Bar color")),
        ("labelColor", L.T("Farbe Bezeichnung", "Label color"))
    ];

    private readonly DataGridView _grid = new()
    {
        Dock = DockStyle.Fill,
        AllowUserToAddRows = false,
        AllowUserToResizeRows = false,
        RowHeadersWidth = 30,
        SelectionMode = DataGridViewSelectionMode.CellSelect,
        MultiSelect = false,
        BackgroundColor = SystemColors.Window,
        BorderStyle = BorderStyle.FixedSingle
    };

    private readonly Label _status = new() { AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(3, 6, 3, 6) };

    /// <summary>Die Regeln nach "OK" - null, wenn keine uebrig ist.</summary>
    public List<ColorRule>? Rules { get; private set; }

    public ColorRulesDialog(IEnumerable<ColorRule>? rules, bool drives)
    {
        Text = L.T("Farbe je Bedingung (colorWhen)", "Color by condition (colorWhen)");
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = SystemFonts.MessageBoxFont ?? Font;
        Size = new Size(LogicalToDeviceUnits(860), LogicalToDeviceUnits(440));
        MinimumSize = new Size(620, 320);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;

        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "when", HeaderText = L.T("Bedingung", "Condition"), AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, FillWeight = 100 });
        foreach (var (name, caption) in ColorColumns)
        {
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = name, HeaderText = caption, Width = LogicalToDeviceUnits(130) });
        }
        foreach (var rule in rules ?? Enumerable.Empty<ColorRule>())
        {
            _grid.Rows.Add(rule.When ?? "", rule.Color ?? "", rule.BarColor ?? "", rule.LabelColor ?? "");
        }

        // Farbfelder: Hintergrund in der eingetragenen Farbe, Doppelklick oeffnet den Farbwaehler.
        _grid.CellFormatting += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex == WhenColumn || e.CellStyle == null)
            {
                return;
            }
            if (TryParse(e.Value as string, out var color))
            {
                e.CellStyle.BackColor = Color.FromArgb(255, color);
                e.CellStyle.ForeColor = color.GetBrightness() > 0.55f ? Color.Black : Color.White;
                e.CellStyle.SelectionBackColor = e.CellStyle.BackColor;
                e.CellStyle.SelectionForeColor = e.CellStyle.ForeColor;
            }
        };
        _grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.ColumnIndex > WhenColumn)
            {
                PickColor(_grid.Rows[e.RowIndex].Cells[e.ColumnIndex]);
            }
        };
        _grid.KeyDown += (_, e) =>
        {
            // Entf leert ein Farbfeld (dann gilt die Panel-Farbe).
            if (e.KeyCode == Keys.Delete && _grid.CurrentCell is { ColumnIndex: > WhenColumn } cell && !_grid.IsCurrentCellInEditMode)
            {
                cell.Value = "";
                e.Handled = true;
            }
        };

        var add = new Button { Text = L.T("+ Regel", "+ Rule"), AutoSize = true };
        var remove = new Button { Text = L.T("Entfernen", "Remove"), AutoSize = true };
        var up = new Button { Text = "▲", AutoSize = true };
        var down = new Button { Text = "▼", AutoSize = true };
        var pick = new Button { Text = L.T("Farbe wählen …", "Choose color …"), AutoSize = true };
        add.Click += (_, _) =>
        {
            var index = _grid.Rows.Add(drives ? "{percent} > 90" : "", "#FF5050", "", "");
            _grid.CurrentCell = _grid.Rows[index].Cells[WhenColumn];
            _grid.BeginEdit(true);
        };
        remove.Click += (_, _) =>
        {
            if (_grid.CurrentRow is { } row)
            {
                _grid.Rows.Remove(row);
            }
        };
        up.Click += (_, _) => MoveRule(-1);
        down.Click += (_, _) => MoveRule(1);
        pick.Click += (_, _) =>
        {
            if (_grid.CurrentCell is { ColumnIndex: > WhenColumn } cell)
            {
                PickColor(cell);
            }
            else
            {
                _status.Text = L.T("Zuerst ein Farbfeld markieren.", "Select a color cell first.");
            }
        };

        var tools = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false };
        tools.Controls.AddRange(new Control[] { add, remove, up, down, pick });

        var hint = new Label
        {
            AutoSize = true,
            ForeColor = SystemColors.GrayText,
            Margin = new Padding(3, 6, 3, 6),
            Text = L.T("Von oben nach unten geprüft – die erste zutreffende Regel färbt die Zeile. Leere Farbe = Panel-Farbe.\r\n",
                       "Checked from top to bottom – the first matching rule colors the row. Empty color = panel color.\r\n") +
                   L.T("Bedingungen wie bei „Nur wenn“: = und != vergleichen Text (rechts mit * und ?), > >= < <= vergleichen Zahlen.\r\n",
                       "Conditions as in \"Only if\": = and != compare text (right side with * and ?), > >= < <= compare numbers.\r\n") +
                   (drives
                       ? L.T("Bei Laufwerken je Laufwerk ausgewertet, z. B.  {percent} > 90  oder  {free} < 20.\r\n",
                             "For drives evaluated per drive, e.g.  {percent} > 90  or  {free} < 20.\r\n")
                       : L.T("Beispiele:  {rampercent} > 85   {pendingreboot} = true   {lastupdatedays} > 30\r\n",
                             "Examples:  {rampercent} > 85   {pendingreboot} = true   {lastupdatedays} > 30\r\n")) +
                   L.T("Farben als #RRGGBB oder #RRGGBBAA; Doppelklick auf ein Farbfeld öffnet den Farbwähler, Entf leert es.",
                       "Colors as #RRGGBB or #RRGGBBAA; double-click a color cell to open the color picker, Del clears it.")
        };

        var ok = new Button { Text = "OK", AutoSize = true };
        var cancel = new Button { Text = L.T("Abbrechen", "Cancel"), AutoSize = true, DialogResult = DialogResult.Cancel };
        CancelButton = cancel;
        ok.Click += (_, _) =>
        {
            var (result, error) = Collect();
            if (error != null)
            {
                _status.Text = error;
                return;
            }
            Rules = result;
            DialogResult = DialogResult.OK;
        };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);

        var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(10) };
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.Controls.Add(tools);
        table.Controls.Add(_grid);
        table.Controls.Add(hint);
        table.Controls.Add(_status);
        table.Controls.Add(buttons);
        Controls.Add(table);
    }

    private void MoveRule(int delta)
    {
        if (_grid.CurrentRow is not { } row)
        {
            return;
        }
        var index = row.Index;
        var target = index + delta;
        if (target < 0 || target >= _grid.Rows.Count)
        {
            return;
        }
        var column = _grid.CurrentCell?.ColumnIndex ?? WhenColumn;
        _grid.Rows.RemoveAt(index);
        _grid.Rows.Insert(target, row);
        _grid.CurrentCell = _grid.Rows[target].Cells[column];
    }

    private void PickColor(DataGridViewCell cell)
    {
        _grid.EndEdit();
        using var dialog = new ColorDialog { FullOpen = true, AnyColor = true };
        var current = cell.Value as string;
        var alpha = "";
        if (TryParse(current, out var color))
        {
            dialog.Color = Color.FromArgb(255, color);
            // Die Deckkraft (#RRGGBBAA) bietet der Farbwaehler nicht an - sie bleibt erhalten.
            if (color.A < 255)
            {
                alpha = color.A.ToString("X2");
            }
        }
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            cell.Value = $"#{dialog.Color.R:X2}{dialog.Color.G:X2}{dialog.Color.B:X2}{alpha}";
        }
    }

    private static bool TryParse(string? hex, out Color color)
    {
        color = Color.Empty;
        if (string.IsNullOrWhiteSpace(hex))
        {
            return false;
        }
        try
        {
            color = WallpaperRenderer.ParseColor(hex, "colorWhen");
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>Die Regeln aus der Tabelle - oder ein Hinweis, was noch nicht stimmt.</summary>
    private (List<ColorRule>? Rules, string? Error) Collect()
    {
        _grid.EndEdit();
        var rules = new List<ColorRule>();
        foreach (DataGridViewRow row in _grid.Rows)
        {
            string? Cell(int column) => (row.Cells[column].Value as string)?.Trim() is { Length: > 0 } text ? text : null;
            var rule = new ColorRule { When = Cell(WhenColumn), Color = Cell(1), BarColor = Cell(2), LabelColor = Cell(3) };
            if (rule.When == null && !rule.HasColor)
            {
                continue; // leere Zeile
            }
            var number = row.Index + 1;
            if (rule.When == null)
            {
                return (null, L.T($"Regel {number}: Bedingung fehlt.", $"Rule {number}: condition is missing."));
            }
            if (!rule.HasColor)
            {
                return (null, L.T($"Regel {number}: mindestens eine Farbe angeben.", $"Rule {number}: specify at least one color."));
            }
            for (var column = 1; column <= ColorColumns.Length; column++)
            {
                if (Cell(column) is { } hex && !TryParse(hex, out _))
                {
                    return (null, L.T($"Regel {number}: „{hex}“ ist keine Farbe (erwartet #RRGGBB oder #RRGGBBAA).", $"Rule {number}: \"{hex}\" is not a color (expected #RRGGBB or #RRGGBBAA)."));
                }
            }
            rules.Add(rule);
        }
        return (rules.Count > 0 ? rules : null, null);
    }
}
