using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;

namespace BgInfoReloaded.Editor;

/// <summary>
/// Werkzeuge seit 2.34.0: Rueckgaengig/Wiederholen fuer die ganze Datei, der Rechner-Simulator im Reiter "Rechner"
/// und der Vergleich zweier Profile.
/// </summary>
public sealed partial class MainForm
{
    // ------------------------------------------------------------------ Rueckgaengig / Wiederholen

    /// <summary>So viele Schritte lassen sich hoechstens zuruecknehmen.</summary>
    private const int UndoDepth = 100;

    // Zustaende der ganzen Datei (alle Profile) als JSON - _undoBase ist der zuletzt festgehaltene.
    private readonly List<string> _undo = new();
    private readonly Stack<string> _redo = new();
    private string? _undoBase;
    private bool _restoring;
    // Aenderungen kurz sammeln: Tippen in einem Feld ist ein Schritt, nicht einer je Buchstabe.
    private readonly System.Windows.Forms.Timer _undoTimer = new() { Interval = 700 };
    private ToolStripButton? _undoButton, _redoButton;

    private void AddUndoTools(ToolStrip bar, int iconSize)
    {
        ToolStripButton Tool(char glyph, string tip, Action action)
        {
            var button = new ToolStripButton
            {
                Image = GlyphIcon(glyph, iconSize),
                DisplayStyle = ToolStripItemDisplayStyle.Image,
                ToolTipText = tip,
                Enabled = false,
                Padding = new Padding(2),
                Margin = new Padding(1, 1, 2, 1)
            };
            button.Click += (_, _) => action();
            bar.Items.Add(button);
            return button;
        }
        _undoButton = Tool('', L.T("Rückgängig (Strg+Z) – nimmt die letzte Änderung an der Datei zurück, auch in anderen Profilen",
            "Undo (Ctrl+Z) – takes back the last change to the file, also in other profiles"), Undo);
        _redoButton = Tool('', L.T("Wiederholen (Strg+Y)", "Redo (Ctrl+Y)"), Redo);
        _undoTimer.Tick += (_, _) => RecordUndo();
    }

    /// <summary>Die ganze Datei als JSON - mit dem gerade bearbeiteten Profil.</summary>
    private string Snapshot()
    {
        CommitProfile();
        return _root.ToNode().ToJsonString();
    }

    /// <summary>Neue bzw. geoeffnete Datei: nichts zum Zuruecknehmen.</summary>
    private void ResetUndo()
    {
        _undoTimer.Stop();
        _undo.Clear();
        _redo.Clear();
        _undoBase = _root == null ? null : Snapshot();
        UpdateUndoButtons();
    }

    /// <summary>Aus <see cref="Changed"/>: den Zustand gleich festhalten (nach einer kurzen Pause).</summary>
    private void NoteChangeForUndo()
    {
        if (_restoring)
        {
            return;
        }
        // Notbremse, falls noch kein Ausgangszustand festgehalten ist (sonst ginge nie etwas zurueck).
        _undoBase ??= Snapshot();
        _undoTimer.Stop();
        _undoTimer.Start();
    }

    private void RecordUndo()
    {
        _undoTimer.Stop();
        if (_undoBase == null || _root == null)
        {
            return;
        }
        var now = Snapshot();
        if (now == _undoBase)
        {
            return;
        }
        _undo.Add(_undoBase);
        if (_undo.Count > UndoDepth)
        {
            _undo.RemoveAt(0);
        }
        _redo.Clear();
        _undoBase = now;
        UpdateUndoButtons();
    }

    private void Undo()
    {
        RecordUndo();
        if (_undo.Count == 0)
        {
            _status.Text = L.T("Nichts zum Rückgängigmachen.", "Nothing to undo.");
            return;
        }
        _redo.Push(_undoBase!);
        var previous = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        RestoreSnapshot(previous);
        _status.Text = L.T($"Rückgängig gemacht – noch {_undo.Count} Schritt(e) zurück möglich.", $"Undone – {_undo.Count} more step(s) back possible.");
    }

    private void Redo()
    {
        RecordUndo();
        if (_redo.Count == 0)
        {
            _status.Text = L.T("Nichts zum Wiederholen.", "Nothing to redo.");
            return;
        }
        _undo.Add(_undoBase!);
        RestoreSnapshot(_redo.Pop());
        _status.Text = L.T("Wiederholt.", "Redone.");
    }

    private void RestoreSnapshot(string json)
    {
        var root = AppConfig.FromJson(json, _path ?? "Editor");
        root.BaseDirectory = _root.BaseDirectory;
        _restoring = true;
        try
        {
            ReplaceRoot(root, _profile);
            Changed();
        }
        finally
        {
            _restoring = false;
            _undoTimer.Stop();
        }
        _undoBase = json;
        UpdateUndoButtons();
    }

    private void UpdateUndoButtons()
    {
        if (_undoButton != null && _redoButton != null)
        {
            _undoButton.Enabled = _undo.Count > 0 || _undoTimer.Enabled;
            _redoButton.Enabled = _redo.Count > 0;
        }
    }

    /// <summary>
    /// Die ganze Datei austauschen (Rueckgaengig, Werte ins Standardprofil uebernehmen) - das bearbeitete Profil
    /// bleibt gewaehlt, solange es das noch gibt. Ruft <see cref="Changed"/> nicht auf.
    /// </summary>
    private void ReplaceRoot(AppConfig root, string? profile)
    {
        _root = root;
        var key = root.FindProfile(profile);
        _config = key == null ? root : root.WithProfile(key) ?? root;
        _profile = ReferenceEquals(_config, root) ? null : key;
        RefreshProfiles();
        RefreshGroups();
        ShowConfig();
    }

    /// <summary>Strg+Z/Strg+Y fuer die Datei - ausser in Eingabefeldern, die ihr eigenes Rueckgaengig haben.</summary>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        var undo = keyData == (Keys.Control | Keys.Z);
        var redo = keyData == (Keys.Control | Keys.Y) || keyData == (Keys.Control | Keys.Shift | Keys.Z);
        if ((undo || redo) && FocusedControl() is not (TextBoxBase { ReadOnly: false } or ComboBox { DropDownStyle: not ComboBoxStyle.DropDownList }))
        {
            if (undo)
            {
                Undo();
            }
            else
            {
                Redo();
            }
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private Control? FocusedControl()
    {
        Control? control = ActiveControl;
        while (control is ContainerControl { ActiveControl: { } inner })
        {
            control = inner;
        }
        return control;
    }

    // ------------------------------------------------------------------ Rechner-Simulator (Reiter "Rechner")

    private void BuildHostSimulator(TableLayoutPanel table)
    {
        Heading(table, L.T("Rechner prüfen", "Check a computer"));
        var name = new TextBox { Width = LogicalToDeviceUnits(240), PlaceholderText = L.T("Rechnername oder voll qualifiziert", "Computer name or fully qualified") };
        var addresses = new TextBox { Width = LogicalToDeviceUnits(240), PlaceholderText = L.T("IPv4-Adresse(n), mit Komma getrennt", "IPv4 address(es), separated by commas") };
        var check = new Button { Text = L.T("Prüfen", "Check"), AutoSize = true };
        _tips.SetToolTip(name, L.T("Name wie in den Gruppen: kurz (PC-01) oder mit Domäne (pc-01.firma.local) – geprüft wird beides.",
            "Name as in the groups: short (PC-01) or with domain (pc-01.firma.local) – both are checked."));
        _tips.SetToolTip(addresses, L.T("Für Gruppen mit IP-Adressen, Netzen oder Bereichen. Leer = nur der Name zählt.",
            "For groups with IP addresses, networks or ranges. Empty = only the name counts."));
        var line = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        line.Controls.Add(name);
        line.Controls.Add(addresses);
        line.Controls.Add(check);
        var result = new Label { AutoSize = true, MaximumSize = new Size(LogicalToDeviceUnits(860), 0), Margin = new Padding(3, 6, 3, 3) };
        var edit = new LinkLabel { AutoSize = true, Visible = false };
        Action? editAction = null;
        edit.LinkClicked += (_, _) => editAction?.Invoke();

        async void Check()
        {
            var text = name.Text.Trim();
            var ips = new List<IPAddress>();
            foreach (var part in addresses.Text.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (IPAddress.TryParse(part, out var ip) && ip.AddressFamily == AddressFamily.InterNetwork)
                {
                    ips.Add(ip);
                }
                else
                {
                    result.Text = L.T($"„{part}“ ist keine IPv4-Adresse.", $"\"{part}\" is not an IPv4 address.");
                    edit.Visible = false;
                    return;
                }
            }
            if (text.Length == 0 && ips.Count == 0)
            {
                result.Text = L.T("Rechnername und/oder IP-Adresse eingeben.", "Enter a computer name and/or IP address.");
                edit.Visible = false;
                return;
            }
            var names = text.Length == 0 ? Array.Empty<string>()
                : text.Contains('.') ? new[] { text[..text.IndexOf('.')], text } : new[] { text };
            // Listendateien der Gruppen im Hintergrund lesen (Netzpfade) - auf einer Kopie, wie die Vorschau.
            var json = _config.ToJson();
            var baseDirectory = ConfigDirectory;
            check.Enabled = false;
            result.Text = L.T("Prüfe …", "Checking …");
            try
            {
                var (hits, notes) = await Task.Run(() =>
                {
                    var copy = AppConfig.FromJson(json, "Editor");
                    copy.BaseDirectory = baseDirectory;
                    var hostNotes = copy.ResolveHostFiles();
                    var found = copy.Hosts.Groups
                        .Select((group, index) => (Index: index, group.Name, By: group.Match.Concat(group.MatchFromFile)
                            .FirstOrDefault(pattern => HostsConfig.MatchesMachine(pattern, names, ips))))
                        .Where(hit => hit.By != null)
                        .ToList();
                    return (found, hostNotes);
                });
                var who = text.Length > 0 ? $"„{text}“" + (ips.Count > 0 ? $" ({string.Join(", ", ips)})" : "") : string.Join(", ", ips);
                var whoEn = text.Length > 0 ? $"\"{text}\"" + (ips.Count > 0 ? $" ({string.Join(", ", ips)})" : "") : string.Join(", ", ips);
                string? target = null;
                var standard = false;
                if (hits.Count == 0)
                {
                    result.Text = L.T($"{who} steht in keiner Gruppe und bekommt das Standardprofil.", $"{whoEn} is in no group and gets the default profile.");
                    standard = true;
                }
                else
                {
                    var first = hits[0];
                    var group = _config.Hosts.Groups[first.Index];
                    result.Text = L.T($"{who} fällt in die Gruppe „{group.Name}“ (Nr. {first.Index + 1}, passt auf \"{first.By}\"): {DescribeGroupEffect(group)}.",
                            $"{whoEn} falls into the group “{group.Name}” (no. {first.Index + 1}, matches \"{first.By}\"): {DescribeGroupEffect(group)}.")
                        + (group.Excludes ? " " + (_config.Hosts.OnExcluded == ExcludedAction.Skip
                            ? L.T("Das Wallpaper bleibt dort unverändert.", "The wallpaper stays unchanged there.")
                            : L.T("Dort wird nur der Hintergrund gesetzt.", "Only the background is set there.")) : "")
                        + (hits.Count > 1 ? L.T($"\r\nPasst auch auf {string.Join(", ", hits.Skip(1).Select(h => $"„{h.Name}“"))} – wirkt nicht, die erste passende Gruppe entscheidet.",
                            $"\r\nAlso matches {string.Join(", ", hits.Skip(1).Select(h => $"“{h.Name}”"))} – no effect, the first matching group decides.") : "");
                    if (group is { UsesProfile: true } && _root.FindProfile(group.Profile) is { } key)
                    {
                        target = key;
                    }
                    else if (!group.Excludes && !group.UsesOwnConfig)
                    {
                        standard = true; // Gruppe ohne (gueltiges) Profil
                    }
                }
                if (notes.Count > 0)
                {
                    result.Text += "\r\n" + string.Join("\r\n", notes);
                }
                if (target != null)
                {
                    edit.Text = L.T($"Profil „{target}“ bearbeiten", $"Edit profile “{target}”");
                    editAction = () => SwitchProfile(target);
                    edit.Visible = !string.Equals(target, _profile, StringComparison.OrdinalIgnoreCase);
                }
                else
                {
                    edit.Text = L.T("Standardprofil bearbeiten", "Edit the default profile");
                    editAction = () => SwitchProfile(null);
                    edit.Visible = standard && _profile != null;
                }
            }
            catch (Exception ex)
            {
                result.Text = ex.Message;
                edit.Visible = false;
            }
            finally
            {
                check.Enabled = true;
            }
        }
        check.Click += (_, _) => Check();
        name.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Check(); } };
        addresses.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Check(); } };

        Row(table, L.T("Rechner", "Computer"), line);
        Row(table, "", result);
        Row(table, "", edit);
        Row(table, "", Hint(L.T("Zeigt, welche Gruppe ein anderer Rechner bekäme und damit welches Profil bzw. welche Datei – Listendateien eingeschlossen.",
            "Shows which group another computer would get and thus which profile or file – list files included.")));
    }

    // ------------------------------------------------------------------ Zwei Profile vergleichen

    /// <summary>Eine Einstellung je Pfad ("panel.position", "fields.name", "items") - eine Ebene tief wie AppConfig.Diff.</summary>
    private static Dictionary<string, JsonNode?> FlattenConfig(JsonObject node)
    {
        var flat = new Dictionary<string, JsonNode?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in node)
        {
            if (key is "configFormat" or "profiles" or "hosts")
            {
                continue;
            }
            if (value is JsonObject section)
            {
                foreach (var (child, inner) in section)
                {
                    flat[$"{key}.{child}"] = inner;
                }
            }
            else
            {
                flat[key] = value;
            }
        }
        return flat;
    }

    private static string CaptionOf(string path) =>
        path == "items" ? L.T("Zeilen des Panels", "Panel rows")
        : path.StartsWith("fields.", StringComparison.OrdinalIgnoreCase) ? L.T($"Feld {{{path[7..]}}}", $"Field {{{path[7..]}}}")
        : path;

    /// <summary>Die wirksame Konfiguration eines Profils (null = Standardprofil) als JSON-Baum.</summary>
    private JsonObject EffectiveNode(string? profile) =>
        (profile == null ? _root : _root.WithProfile(profile) ?? _root).ToNode();

    /// <summary>Dialog: zwei beliebige Profile nebeneinander, markierte Werte von einem ins andere uebernehmen.</summary>
    private void CompareProfiles(string? first = null, string? second = null)
    {
        CommitProfile();
        var names = new List<string?> { null };
        names.AddRange(_root.Profiles?.Keys ?? Enumerable.Empty<string>());
        if (names.Count < 2)
        {
            MessageBox.Show(this, L.T("Diese Datei hat noch keine Profile – es gibt nichts zu vergleichen.", "This file has no profiles yet – there is nothing to compare."),
                AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        string Show(string? profile) => profile ?? StandardProfileCaption;

        using var dialog = new Form
        {
            Text = L.T("Profile vergleichen", "Compare profiles"), StartPosition = FormStartPosition.CenterParent, ShowInTaskbar = false,
            MinimizeBox = false, Size = new Size(LogicalToDeviceUnits(1000), LogicalToDeviceUnits(600)), Font = Font, Padding = new Padding(10)
        };
        var boxA = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = LogicalToDeviceUnits(220) };
        var boxB = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = LogicalToDeviceUnits(220) };
        foreach (var profile in names)
        {
            boxA.Items.Add(Show(profile));
            boxB.Items.Add(Show(profile));
        }
        int IndexOf(string? profile) => Math.Max(0, names.FindIndex(n => string.Equals(n, _root.FindProfile(profile), StringComparison.OrdinalIgnoreCase)));
        boxA.SelectedIndex = first != null || second != null ? IndexOf(first) : IndexOf(_profile);
        boxB.SelectedIndex = second != null ? IndexOf(second) : boxA.SelectedIndex == 0 ? 1 : 0;
        var onlyDiffering = new CheckBox { Text = L.T("nur Unterschiede", "differences only"), Checked = true, AutoSize = true, Margin = new Padding(12, 6, 3, 3) };
        var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false };
        top.Controls.Add(new Label { Text = "A", AutoSize = true, Margin = new Padding(3, 6, 3, 3) });
        top.Controls.Add(boxA);
        top.Controls.Add(new Label { Text = "B", AutoSize = true, Margin = new Padding(12, 6, 3, 3) });
        top.Controls.Add(boxB);
        top.Controls.Add(onlyDiffering);

        var list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, CheckBoxes = true, ShowItemToolTips = true };
        list.Columns.Add(L.T("Einstellung", "Setting"), LogicalToDeviceUnits(220));
        var columnA = list.Columns.Add("A", LogicalToDeviceUnits(340));
        var columnB = list.Columns.Add("B", LogicalToDeviceUnits(340));

        var summary = new Label { AutoSize = true, Margin = new Padding(3, 8, 12, 3) };
        var toB = new Button { Text = L.T("Markierte: A → B übernehmen", "Checked: copy A → B"), AutoSize = true };
        var toA = new Button { Text = L.T("Markierte: B → A übernehmen", "Checked: copy B → A"), AutoSize = true };
        var close = new Button { Text = L.T("Schließen", "Close"), DialogResult = DialogResult.Cancel, AutoSize = true };
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.LeftToRight };
        bottom.Controls.Add(summary);
        bottom.Controls.Add(toB);
        bottom.Controls.Add(toA);
        bottom.Controls.Add(close);
        dialog.Controls.Add(list);
        dialog.Controls.Add(top);
        dialog.Controls.Add(bottom);
        dialog.CancelButton = close;

        string? A() => names[boxA.SelectedIndex];
        string? B() => names[boxB.SelectedIndex];

        void Fill()
        {
            columnA.Text = "A: " + Show(A());
            columnB.Text = "B: " + Show(B());
            var a = FlattenConfig(EffectiveNode(A()));
            var b = FlattenConfig(EffectiveNode(B()));
            list.BeginUpdate();
            list.Items.Clear();
            var differing = 0;
            foreach (var path in a.Keys.Concat(b.Keys).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
            {
                a.TryGetValue(path, out var valueA);
                b.TryGetValue(path, out var valueB);
                var differs = !JsonNode.DeepEquals(valueA, valueB);
                differing += differs ? 1 : 0;
                if (onlyDiffering.Checked && !differs)
                {
                    continue;
                }
                list.Items.Add(new ListViewItem(new[] { CaptionOf(path), ShowNode(path, valueA), ShowNode(path, valueB) })
                {
                    Tag = path,
                    ForeColor = differs ? SystemColors.WindowText : SystemColors.GrayText,
                    ToolTipText = $"A: {Show(A())}{Environment.NewLine}{DescribeNode(path, valueA)}{Environment.NewLine}{Environment.NewLine}B: {Show(B())}{Environment.NewLine}{DescribeNode(path, valueB)}"
                });
            }
            list.EndUpdate();
            summary.Text = A() == B()
                ? L.T("A und B sind dasselbe Profil.", "A and B are the same profile.")
                : L.T($"{differing} Unterschied(e)", $"{differing} difference(s)");
            toA.Enabled = toB.Enabled = A() != B();
        }

        void Copy(string? from, string? to)
        {
            var paths = list.CheckedItems.Cast<ListViewItem>().Select(item => (string)item.Tag!).ToList();
            if (paths.Count == 0)
            {
                MessageBox.Show(dialog, L.T("Zuerst die Einstellungen anhaken, die übernommen werden sollen.", "First check the settings to be copied."), AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (to == null && MessageBox.Show(dialog, L.T($"{paths.Count} Einstellung(en) ins Standardprofil übernehmen? Das wirkt auf alle Profile, die den Wert nicht selbst festlegen.",
                    $"Copy {paths.Count} setting(s) into the default profile? This affects all profiles that do not set the value themselves."),
                    AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }
            CopySettings(from, to, paths);
            Fill();
            _status.Text = L.T($"{paths.Count} Einstellung(en) von {Show(from)} nach {Show(to)} übernommen.", $"{paths.Count} setting(s) copied from {Show(from)} to {Show(to)}.");
        }

        boxA.SelectedIndexChanged += (_, _) => Fill();
        boxB.SelectedIndexChanged += (_, _) => Fill();
        onlyDiffering.CheckedChanged += (_, _) => Fill();
        toB.Click += (_, _) => Copy(A(), B());
        toA.Click += (_, _) => Copy(B(), A());
        Fill();
        dialog.ShowDialog(this);
    }

    /// <summary>
    /// Uebernimmt die wirksamen Werte von <paramref name="from"/> fuer die genannten Pfade in <paramref name="to"/>
    /// (null = Standardprofil). Ein Profil speichert danach wieder nur seine Abweichungen.
    /// </summary>
    private void CopySettings(string? from, string? to, IReadOnlyCollection<string> paths)
    {
        CommitProfile();
        var source = FlattenConfig(EffectiveNode(from));
        if (to == null)
        {
            var node = _root.ToNode();
            foreach (var path in paths)
            {
                SetPath(node, path, source.TryGetValue(path, out var value) ? value?.DeepClone() : null);
            }
            var root = AppConfig.FromJson(node.ToJsonString(), _path ?? "Editor");
            root.BaseDirectory = _root.BaseDirectory;
            ReplaceRoot(root, _profile);
        }
        else
        {
            var key = _root.FindProfile(to)!;
            var overlay = _root.Profiles![key];
            foreach (var path in paths)
            {
                SetPath(overlay, path, source.TryGetValue(path, out var value) ? value?.DeepClone() : null);
            }
            // Neu zusammensetzen und zurueckrechnen: so bleiben nur echte Abweichungen im Profil.
            _root.StoreProfile(key, _root.WithProfile(key)!);
            _config = _profile == null ? _root : _root.WithProfile(_profile) ?? _root;
            RefreshProfiles();
            ShowConfig();
        }
        Changed();
    }

    /// <summary>Setzt "abschnitt.wert" bzw. "wert" in einem JSON-Baum (Gross-/Kleinschreibung der Schluessel egal).</summary>
    private static void SetPath(JsonObject node, string path, JsonNode? value)
    {
        string KeyIn(JsonObject obj, string name) => obj.Select(p => p.Key).FirstOrDefault(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase)) ?? name;
        var parts = path.Split('.', 2);
        var section = KeyIn(node, parts[0]);
        if (parts.Length == 1)
        {
            node[section] = value;
            return;
        }
        if (node[section] is not JsonObject block)
        {
            block = new JsonObject();
            node[section] = block;
        }
        block[KeyIn(block, parts[1])] = value;
    }
}
