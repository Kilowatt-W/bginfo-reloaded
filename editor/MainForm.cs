using System.Diagnostics;
using System.Drawing.Text;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace BgInfoReloaded.Editor;

internal static class EditorProgram
{
    [STAThread]
    private static void Main(string[] args)
    {
        // PerMonitorV2 macht zugleich den Prozess DPI-aware - Voraussetzung dafuer, dass die Vorschau
        // in derselben (echten) Aufloesung rendert wie BGInfo-Reloaded.exe.
        ValueFormat.PinInvariantCulture();
        // Sprache der Oberflaeche: gemerkte Wahl des Editors (editor-layout.txt), sonst die Anzeigesprache von Windows.
        L.Set(MainForm.EditorLanguage());
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        // Ohne Dateiangabe dieselbe BGInfo-Reloaded.json oeffnen, die auch BGInfo-Reloaded.exe benutzen wuerde.
        Application.Run(new MainForm(args.FirstOrDefault() ?? AppConfig.FindFileForEditor()));
    }
}

/// <summary>
/// Editor fuer BGInfo-Reloaded.json, angelehnt an das Fenster des Original-BGInfo: links die Zeilen des Panels,
/// daneben die Platzhalter zum Einfuegen, rechts eine Vorschau mit dem echten Renderer.
/// Alle Eingabefelder haengen ueber kleine get/set-Funktionen direkt am <see cref="AppConfig"/>-Objekt;
/// gespeichert wird mit derselben Serialisierung, die auch --export-config benutzt.
/// </summary>
public sealed partial class MainForm : Form
{
    private const string AppTitle = "BGInfo-Reloaded Editor";

    private AppConfig _config = new();
    private string? _path;
    private bool _dirty;
    private bool _loading;
    private bool _fileHadComments;
    private int _previewGeneration;

    // Jedes gebundene Eingabefeld traegt hier ein, wie es seinen Wert aus _config nachlaedt.
    private readonly List<Action> _loaders = new();
    private readonly System.Windows.Forms.Timer _previewTimer = new() { Interval = 800 };

    private readonly ListBox _items = new() { Dock = DockStyle.Fill, IntegralHeight = false };
    private readonly Label _labelCaption = new() { AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly Label _valueCaption = new() { AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly TextBox _itemLabel = new() { Dock = DockStyle.Fill };
    private readonly TextBox _itemValue = new() { Dock = DockStyle.Fill };
    private readonly TextBox _itemSplit = new() { Dock = DockStyle.Fill, PlaceholderText = L.T("leer = nicht teilen; z. B.  ,   oder mehrere mit | getrennt:  ,|;", "empty = do not split; e.g.  ,   or several separated by |:  ,|;") };
    private readonly TextBox _itemBar = new() { Dock = DockStyle.Fill, PlaceholderText = L.T("leer = kein Balken; Prozentwert, z. B. {percent} bei Laufwerken, {rampercent}, {battery}", "empty = no bar; percentage, e.g. {percent} for drives, {rampercent}, {battery}") };
    private readonly TextBox _itemCurrent = new() { Dock = DockStyle.Fill, ReadOnly = true, TabStop = false, BackColor = SystemColors.Control };
    private readonly System.Windows.Forms.Timer _currentTimer = new() { Interval = 350 };
    private int _currentGeneration;
    private bool _fillingFieldValues;
    private readonly CheckBox _itemHide = new() { AutoSize = true, Text = L.T("Zeile weglassen, wenn der Wert leer oder n/a ist", "Omit the line if the value is empty or n/a") };
    private readonly CheckBox _itemSeparator = new() { AutoSize = true, Text = L.T("Als Trennstrich zeichnen (sonst nur Leerraum)", "Draw as a separator line (otherwise blank space only)") };
    // QR-Code-Zeile: Kantenlaenge und URL-Kodierung der eingesetzten Werte.
    private readonly NumericUpDown _itemQrSize = new() { Minimum = 20, Maximum = 1000, Value = ItemConfig.DefaultQrSize, Width = 80 };
    private readonly CheckBox _itemUrlEncode = new() { AutoSize = true, Text = L.T("Eingesetzte Werte URL-kodieren (für Adressen)", "URL-encode inserted values (for addresses)"), Margin = new Padding(16, 4, 0, 0) };
    // Bild-Zeile: Hoehe, Ausrichtung, Datei waehlen.
    private readonly NumericUpDown _itemImageHeight = new() { Minimum = 4, Maximum = 2000, Value = ItemConfig.DefaultImageHeight, Width = 80 };
    private readonly ComboBox _itemImageAlign = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110, Margin = new Padding(16, 2, 0, 0) };
    private readonly Button _itemImageBrowse = new() { Text = L.T("Datei wählen…", "Choose file…"), AutoSize = true, Margin = new Padding(16, 0, 0, 0) };
    private static (ImageAlign Value, string Text)[] ImageAlignChoices =>
        new[] { (ImageAlign.Left, L.T("Links", "Left")), (ImageAlign.Center, L.T("Mittig", "Center")), (ImageAlign.Right, L.T("Rechts", "Right")) };
    // Reiter "Hintergrund": frei positionierte Bilder (overlays).
    private readonly DataGridView _overlays = new()
    {
        AllowUserToAddRows = false, AllowUserToResizeRows = false, RowHeadersWidth = 24, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        MultiSelect = false, BackgroundColor = SystemColors.Window, BorderStyle = BorderStyle.FixedSingle, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None
    };
    private bool _fillingOverlays;
    // Reiter "Hintergrund": beschriftete Bereiche (zones) und Regeln je Bildschirmanordnung (monitors.layouts).
    private readonly DataGridView _zones = new()
    {
        AllowUserToAddRows = false, AllowUserToResizeRows = false, RowHeadersWidth = 24, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        MultiSelect = false, BackgroundColor = SystemColors.Window, BorderStyle = BorderStyle.FixedSingle, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None
    };
    private bool _fillingZones;
    private readonly DataGridView _layouts = new()
    {
        AllowUserToAddRows = true, AllowUserToResizeRows = false, RowHeadersWidth = 24, SelectionMode = DataGridViewSelectionMode.CellSelect,
        MultiSelect = false, BackgroundColor = SystemColors.Window, BorderStyle = BorderStyle.FixedSingle, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None
    };
    private bool _fillingLayouts;
    private readonly TextBox _itemOnlyOn = new() { Dock = DockStyle.Fill, PlaceholderText = L.T("leer = überall; Muster mit Komma trennen, z. B. SRV-*, *-DC??", "empty = everywhere; separate patterns with commas, e.g. SRV-*, *-DC??") };
    private readonly TextBox _itemNotOn = new() { Dock = DockStyle.Fill, PlaceholderText = L.T("Muster mit Komma trennen, z. B. KIOSK-*", "separate patterns with commas, e.g. KIOSK-*") };
    private readonly TextBox _itemWhen = new() { Dock = DockStyle.Fill, PlaceholderText = L.T("z. B. {systemtype} = Server   oder   {env:STANDORT} != Berlin   oder   {rampercent} > 85", "e.g. {systemtype} = Server   or   {env:SITE} != Berlin   or   {rampercent} > 85") };
    // "colorWhen" der Zeile: nur Anzeige, bearbeitet wird im Dialog (Knopf daneben).
    private readonly TextBox _itemColorWhen = new() { Dock = DockStyle.Fill, ReadOnly = true, TabStop = false, BackColor = SystemColors.Control, PlaceholderText = L.T("keine – Knopf „Bearbeiten …“, z. B. Laufwerk über 90 % rot", "none – button “Edit …”, e.g. drive above 90 % red") };
    private readonly Button _itemColorWhenEdit = new() { Text = L.T("Bearbeiten …", "Edit …"), AutoSize = true, Margin = new Padding(6, 2, 0, 2) };
    private readonly DataGridView _fields = new() { Dock = DockStyle.Fill, AllowUserToResizeRows = false, RowHeadersWidth = 30, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, BackgroundColor = SystemColors.Window, BorderStyle = BorderStyle.FixedSingle };
    private bool _tagsStale;
    // Reiter "Hintergrund": gefundene Bilder je Aufloesung und eigene Zuordnungen (wallpaper.byResolution).
    private readonly ListView _resolutions = new() { View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false };
    private int _resolutionGeneration;
    private readonly TextBox _tagSearch = new() { Dock = DockStyle.Fill, PlaceholderText = L.T("in Platzhalter, Bedeutung und Wert suchen …", "search placeholder, meaning and value …") };
    // Alle Platzhalter in Listenreihenfolge; angezeigt werden die, die zur Suche passen.
    private readonly List<ListViewItem> _allTags = new();
    private readonly ListView _tags = new() { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false };
    private readonly PictureBox _preview = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.FromArgb(40, 40, 40) };
    private readonly PictureBox _detail = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.CenterImage, BackColor = Color.FromArgb(40, 40, 40) };
    private readonly ToolStripStatusLabel _status = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ToolStripStatusLabel _fileLabel = new() { BorderSides = ToolStripStatusLabelBorderSides.Left, Padding = new Padding(6, 0, 6, 0) };
    private readonly ToolStripStatusLabel _versionLabel = new() { BorderSides = ToolStripStatusLabelBorderSides.Left, Padding = new Padding(6, 0, 2, 0) };
    private readonly NumericUpDown _taskInterval = new() { Minimum = 0, Maximum = 1440, Value = 30, Width = 110 };
    private readonly CheckBox _taskWatch = new() { AutoSize = true, Text = L.T("Zusätzlich auf Wechsel von Auflösung und Skalierung reagieren (--watch)", "Also react to changes of resolution and scaling (--watch)") };
    private readonly CheckBox _taskUseConfig = new() { AutoSize = true, Checked = true, Text = L.T("Die geöffnete Konfigurationsdatei im Task verwenden (--config)", "Use the open configuration file in the task (--config)") };
    private readonly SplitContainer _split = new() { Dock = DockStyle.Fill };
    // Reiter "Inhalt": Zeilen links, Platzhalter rechts.
    private readonly SplitContainer _itemsSplit = new() { Dock = DockStyle.Fill };
    // Vorschau: oben der ganze Bildschirm, unten das Info-Panel.
    private readonly SplitContainer _previewSplit = new() { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal };
    // Unteres Bild: eingepasst (Standard) oder - per Doppelklick - in Originalgroesse.
    private bool _detailOriginalSize;
    private readonly ToolTip _tips = new() { AutoPopDelay = 30000, InitialDelay = 300, ReshowDelay = 100 };
    private readonly Label _previewCaption = new() { AutoSize = true, Margin = new Padding(3, 3, 3, 4) };
    // Eigene Zeile links unten ueber der Fusszeile, in Orange: dieser Rechner ist laut White-/Blacklist
    // ausgeschlossen. Nur sichtbar, wenn das zutrifft.
    // Gruppenrichtlinie (Software\Policies\BGInfo-Reloaded): einmal beim Start gelesen. Vorgegebene Werte
    // zeigt der Editor gesperrt an; gespeichert wird weiter der Wert der Datei.
    private readonly Policy _policy = Policy.Read();
    private readonly Label _policyNote = new()
    {
        AutoSize = false, Dock = DockStyle.Top, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, Visible = false,
        ForeColor = Color.FromArgb(0, 70, 140), BackColor = Color.FromArgb(232, 240, 250), Padding = new Padding(8, 0, 8, 0)
    };
    private readonly Label _previewHostNote = new()
    {
        AutoSize = false, Dock = DockStyle.Bottom, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, Visible = false,
        ForeColor = Color.FromArgb(190, 90, 0), BackColor = Color.FromArgb(255, 243, 224), Padding = new Padding(8, 0, 8, 0)
    };
    // Erkannte Aufloesung und Skalierung des primaeren Monitors, fuer Titelleiste und Vorschau-Ueberschrift.
    private string _displayInfo = "";
    private TextBox _lastItemTextBox;

    public MainForm(string? fileToOpen)
    {
        _root = _config;
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = SystemFonts.MessageBoxFont ?? Font;
        var workArea = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1600, 900);
        Size = new Size(Math.Min(workArea.Width * 9 / 10, LogicalToDeviceUnits(1900)), workArea.Height * 85 / 100);
        MinimumSize = new Size(1000, 600);
        StartPosition = FormStartPosition.CenterScreen;
        try
        {
            // Fenster- und Taskleisten-Icon aus der eigenen exe (dort ueber ApplicationIcon eingebettet).
            Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        }
        catch
        {
            // ohne Icon geht es auch
        }
        _lastItemTextBox = _itemValue;

        var tabs = new TabControl { Dock = DockStyle.Fill };
        tabs.TabPages.Add(BuildItemsTab());
        tabs.TabPages.Add(BuildAppearanceTab());
        tabs.TabPages.Add(BuildBackgroundTab());
        var hostsPage = BuildHostsTab();
        tabs.TabPages.Add(hostsPage);
        tabs.TabPages.Add(BuildFieldsTab());
        tabs.TabPages.Add(BuildUpdateTab());
        tabs.TabPages.Add(BuildOperationsTab());
        var toolsPage = BuildToolsTab();
        tabs.TabPages.Add(toolsPage);
        SetUpAutostartLabel(tabs, toolsPage);
        ApplyOptionKeys();
        _hostLabel.Click += (_, _) => tabs.SelectedTab = hostsPage;
        tabs.SelectedIndexChanged += (_, _) =>
        {
            if (tabs.SelectedIndex == 0 && _tagsStale)
            {
                LoadTags();
            }
        };

        // Rechts oben der ganze Bildschirm, darunter das Panel in Originalgroesse - auf breiten oder
        // hochaufloesenden Monitoren waere es in der Gesamtansicht sonst nicht lesbar.
        // Beide Bilder passen sich dem Platz an; dazwischen ein sichtbarer, verschiebbarer Teiler. Rechts in
        // der Ueberschrift jedes Bilds ein Kaestchen zum Ausblenden - das andere Bild bekommt dann die ganze
        // Flaeche, und das Kaestchen des ausgeblendeten wandert dorthin, damit man es wieder einblenden kann.
        _previewHostNote.Font = new Font(Font, FontStyle.Bold);
        _previewHostNote.Height = _previewHostNote.Font.Height + LogicalToDeviceUnits(10);
        // Bekommt dieser Rechner ein anderes Profil als das bearbeitete, fuehrt ein Klick dorthin.
        _previewHostNote.Click += (_, _) => SwitchToMachineProfile();
        var detailCaption = new Label { Text = L.T("Info-Panel – Doppelklick: Originalgröße / einpassen", "Info panel – double-click: original size / fit"), AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 3, 4) };
        var screenBoxes = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right, Margin = Padding.Empty };
        var panelBoxes = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right, Margin = Padding.Empty };
        TableLayoutPanel PreviewPane(Control caption, FlowLayoutPanel boxes, Control picture)
        {
            var header = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            caption.Anchor = AnchorStyles.Left;
            header.Controls.Add(caption);
            header.Controls.Add(boxes);
            var pane = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty, BackColor = SystemColors.Control };
            pane.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            pane.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            pane.Controls.Add(header);
            pane.Controls.Add(picture);
            return pane;
        }
        _previewSplit.Panel1.Controls.Add(PreviewPane(_previewCaption, screenBoxes, _preview));
        _previewSplit.Panel2.Controls.Add(PreviewPane(detailCaption, panelBoxes, _detail));
        // Der Teiler soll als Griff erkennbar sein: etwas breiter und abgesetzt.
        _previewSplit.SplitterWidth = LogicalToDeviceUnits(7);
        _previewSplit.BackColor = SystemColors.ControlDark;
        _previewSplit.Panel1.BackColor = _previewSplit.Panel2.BackColor = SystemColors.Control;
        _tips.SetToolTip(_previewSplit, L.T("Teiler ziehen: Platz zwischen Bildschirm-Vorschau und Info-Panel verteilen", "Drag the splitter: divide the space between screen preview and info panel"));
        _detail.Resize += (_, _) => FitDetail();
        _detail.DoubleClick += (_, _) =>
        {
            _detailOriginalSize = !_detailOriginalSize;
            FitDetail();
            _status.Text = _detailOriginalSize
                ? L.T("Info-Panel in Originalgröße (Doppelklick: einpassen).", "Info panel at original size (double-click: fit).")
                : L.T("Info-Panel eingepasst (Doppelklick: Originalgröße).", "Info panel fitted (double-click: original size).");
        };

        var layout = ReadLayout();
        var showScreen = new CheckBox { Text = L.T("Bildschirm", "Screen"), AutoSize = true, Checked = !layout.TryGetValue("preview.screen", out var s1) || s1 != "0", Margin = new Padding(8, 3, 3, 3) };
        var showPanel = new CheckBox { Text = L.T("Info-Panel", "Info panel"), AutoSize = true, Checked = !layout.TryGetValue("preview.panel", out var s2) || s2 != "0", Margin = new Padding(8, 3, 3, 3) };
        _tips.SetToolTip(showScreen, L.T("Vorschau des ganzen Bildschirms ein- oder ausblenden – das Info-Panel bekommt dann die ganze Fläche", "Show or hide the preview of the whole screen – the info panel then gets the whole area"));
        _tips.SetToolTip(showPanel, L.T("Vorschau des Info-Panels ein- oder ausblenden – der Bildschirm bekommt dann die ganze Fläche", "Show or hide the preview of the info panel – the screen then gets the whole area"));
        void PlacePreviewBoxes()
        {
            // Jedes Kaestchen steht bei seinem Bild; ist das Bild ausgeblendet, beim anderen.
            screenBoxes.Controls.Clear();
            panelBoxes.Controls.Clear();
            (showScreen.Checked ? screenBoxes : panelBoxes).Controls.Add(showScreen);
            (showPanel.Checked ? panelBoxes : screenBoxes).Controls.Add(showPanel);
        }
        void ApplyPreviewToggles(CheckBox changed)
        {
            // Eines bleibt immer sichtbar.
            if (!showScreen.Checked && !showPanel.Checked)
            {
                (changed == showScreen ? showPanel : showScreen).Checked = true;
                return;
            }
            _previewSplit.Panel1Collapsed = !showScreen.Checked;
            _previewSplit.Panel2Collapsed = !showPanel.Checked;
            PlacePreviewBoxes();
            SaveLayout("preview.screen", showScreen.Checked ? "1" : "0");
            SaveLayout("preview.panel", showPanel.Checked ? "1" : "0");
        }
        showScreen.CheckedChanged += (_, _) => ApplyPreviewToggles(showScreen);
        showPanel.CheckedChanged += (_, _) => ApplyPreviewToggles(showPanel);
        if (!showScreen.Checked && !showPanel.Checked)
        {
            showScreen.Checked = true;
        }
        _previewSplit.Panel1Collapsed = !showScreen.Checked;
        _previewSplit.Panel2Collapsed = !showPanel.Checked;
        PlacePreviewBoxes();

        var previews = new Panel { Dock = DockStyle.Fill, Padding = new Padding(6) };
        previews.Controls.Add(_previewSplit);
        _split.Panel1.Controls.Add(tabs);
        _split.Panel2.Controls.Add(previews);

        // Fusszeile: links Meldungen, rechts die geladene Datei und die Programmversion.
        var status = new StatusStrip { ShowItemToolTips = true };
        status.Items.Add(_status);
        status.Items.Add(_hostLabel);
        status.Items.Add(_autostartLabel);
        status.Items.Add(_fileLabel);
        status.Items.Add(_versionLabel);
        _versionLabel.Text = $"BGInfo-Reloaded {GitHubUpdater.CurrentVersion.ToString(3)}";
        _versionLabel.ToolTipText = L.T("Version von Editor und BGInfo-Reloaded.exe aus diesem Build", "Version of the editor and BGInfo-Reloaded.exe from this build");

        // Reihenfolge zaehlt: das fuellende Element zuerst, die Leisten danach.
        Controls.Add(_split);
        Controls.Add(BuildToolbar());
        Controls.Add(_profileStrip); // nach der Leiste hinzugefuegt, damit es darunter liegt; nur in einem Profil sichtbar
        if (_policy.Any)
        {
            var lines = _policy.Describe().ToList();
            _policyNote.Text = L.T($"Gruppenrichtlinie aktiv – {string.Join("  ·  ", lines)}", $"Group policy active – {string.Join("  ·  ", lines)}");
            _policyNote.Height = Font.Height + LogicalToDeviceUnits(10);
            _policyNote.Visible = true;
            _tips.SetToolTip(_policyNote, L.T($"Vorgegeben per Gruppenrichtlinie ({Policy.KeyPath}, Computer vor Benutzer):\r\n{string.Join("\r\n", lines)}\r\n\r\nDiese Werte gelten statt der Datei; vorgegebene Felder sind im Editor gesperrt.",
                $"Set by group policy ({Policy.KeyPath}, computer before user):\r\n{string.Join("\r\n", lines)}\r\n\r\nThese values apply instead of the file; fields set by policy are locked in the editor."));
            Controls.Add(_policyNote);
        }
        Controls.Add(_previewHostNote); // liegt ueber der Fusszeile
        Controls.Add(status);

        _previewTimer.Tick += (_, _) => RenderPreview();
        _updateStateTimer.Tick += (_, _) => RefreshUpdateState();
        _updateStateTimer.Start();
        _currentTimer.Tick += (_, _) => UpdateCurrentValues();

        // Aendert sich Aufloesung oder Skalierung, waehrend der Editor offen ist (RDP-Fenster, Docking),
        // Anzeige und Vorschau nachziehen. SystemEvents meldet auf einem eigenen Thread.
        RefreshDisplayInfo();
        void OnDisplayChanged(object? sender, EventArgs e)
        {
            if (IsHandleCreated && !IsDisposed)
            {
                BeginInvoke(() =>
                {
                    RefreshDisplayInfo();
                    UpdateTitle();
                    SchedulePreview();
                    RefreshResolutionList(); // andere Aufloesung, anderes Bild
                });
            }
        }
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        DpiChanged += (s, e) => OnDisplayChanged(s, e);
        FormClosed += (_, _) => Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;

        Load += (_, _) =>
        {
            try
            {
                _split.SplitterDistance = Math.Min(_split.Width / 2, LogicalToDeviceUnits(860));
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException or InvalidOperationException or ArgumentException)
            {
                // Kein benutzbarer Bildschirm (gesperrte oder getrennte Sitzung): Windows kann den Teiler
                // dann nicht zeichnen ("generic error in GDI+"). Die Aufteilung ist nur Komfort - der
                // Editor soll trotzdem starten.
            }
            _split.Panel2Collapsed = !_previewEnabled;
            RefreshAutostartStatus();
            // Mindestgroessen erst jetzt: vor dem ersten Layout ist ein SplitContainer winzig, und Windows
            // Forms lehnt Mindestgroessen ab, die nicht hineinpassen (Absturz beim Start).
            SetMinSizes(_itemsSplit, 200);
            SetMinSizes(_previewSplit, 60);
            RestoreSplit(_itemsSplit, "split.items", 0.5);
            RestoreSplit(_previewSplit, "split.preview", 0.45);
            if (fileToOpen != null && File.Exists(fileToOpen))
            {
                OpenFile(fileToOpen);
                BeginInvoke(CheckUpdateFolderAtStart);
            }
            else
            {
                ShowConfig();
                ResetUndo();
                // Erst nach dem Aufbau des Fensters fragen, damit der Dialog davor steht.
                BeginInvoke(() => AskForStartConfiguration(fileToOpen));
            }
        };
        FormClosing += (_, e) => e.Cancel = !_restarting && !ConfirmDiscard();
    }

    // ------------------------------------------------------------------ Aufbau der Oberflaeche

    private ToolStrip BuildToolbar()
    {
        var iconSize = LogicalToDeviceUnits(20);
        var bar = new ToolStrip
        {
            GripStyle = ToolStripGripStyle.Hidden,
            Padding = new Padding(6, 4, 6, 4),
            ImageScalingSize = new Size(iconSize, iconSize),
            RenderMode = ToolStripRenderMode.System
        };
        ToolStripButton Button(string text, char glyph, string tip, Action action)
        {
            var button = new ToolStripButton(text)
            {
                Image = GlyphIcon(glyph, iconSize),
                DisplayStyle = ToolStripItemDisplayStyle.ImageAndText,
                TextImageRelation = TextImageRelation.ImageBeforeText,
                ToolTipText = tip,
                Padding = new Padding(4, 2, 4, 2),
                Margin = new Padding(1, 1, 4, 1)
            };
            button.Click += (_, _) => action();
            return button;
        }

        // Zeichen aus der Symbolschrift von Windows (Segoe Fluent Icons bzw. Segoe MDL2 Assets).
        bar.Items.Add(Button(L.T("Neu", "New"), '\uE7C3', L.T("Mit den eingebauten Standardwerten beginnen", "Start with the built-in defaults"), NewConfig));
        bar.Items.Add(Button(L.T("Öffnen…", "Open…"), '\uE8E5', L.T("Eine BGInfo-Reloaded.json laden", "Load a BGInfo-Reloaded.json"), () =>
        {
            using var dialog = new OpenFileDialog { Filter = L.T("BgInfo-Konfiguration (*.json)|*.json|Alle Dateien|*.*", "BgInfo configuration (*.json)|*.json|All files|*.*") };
            if (ConfirmDiscard() && dialog.ShowDialog(this) == DialogResult.OK)
            {
                OpenFile(dialog.FileName);
            }
        }));
        bar.Items.Add(Button(L.T("Speichern", "Save"), '\uE74E', L.T("In die geöffnete Datei speichern", "Save to the open file"), () => Save(false)));
        bar.Items.Add(Button(L.T("Speichern unter…", "Save as…"), '\uE792', L.T("In eine neue Datei speichern", "Save to a new file"), () => Save(true)));
        bar.Items.Add(new ToolStripSeparator());
        AddUndoTools(bar, iconSize);
        bar.Items.Add(new ToolStripSeparator());
        AddProfileTools(bar, iconSize);
        bar.Items.Add(new ToolStripSeparator());
        var previewToggle = Button(L.T("Vorschau", "Preview"), '\uE7B3', L.T("Vorschaubereich rechts ein- oder ausblenden (ausgeblendet wird auch nicht gerendert)", "Show or hide the preview area on the right (when hidden, nothing is rendered)"), () => { });
        previewToggle.CheckOnClick = true;
        previewToggle.Checked = _previewEnabled;
        previewToggle.CheckedChanged += (_, _) => SetPreviewEnabled(previewToggle.Checked);
        bar.Items.Add(previewToggle);
        // "100 %": das Panel so zeichnen wie ohne Windows-Skalierung - schaltet dafuer die beiden
        // Einstellungen zusammen, die es sonst vergroessern (Skalierung mit der DPI, relative Breite).
        _scaleToggle = Button("100 %", '\uE8A3', L.T("Panel wie bei 100 % zeichnen: Windows-Skalierung und relative Breite gelten dann nicht.\r\nEntspricht im Reiter „Aussehen“: „Größe mit der Windows-Skalierung vergrößern“ aus, „Relative Breite“ aus.\r\nAusschalten stellt die vorherigen Werte wieder her.",
            "Draw the panel as at 100 %: Windows scaling and relative width do not apply.\r\nCorresponds in the “Appearance” tab to: “Enlarge with Windows scaling” off, “Relative width” off.\r\nSwitching off restores the previous values."), () => { });
        _scaleToggle.CheckOnClick = true;
        _scaleToggle.CheckedChanged += (_, _) => SetUnscaled(_scaleToggle.Checked);
        bar.Items.Add(_scaleToggle);
        bar.Items.Add(Button(L.T("Vorschau aktualisieren", "Refresh preview"), '\uE72C', L.T("Werte neu abfragen und Vorschau neu rendern", "Query values again and re-render the preview"), RenderPreview));
        bar.Items.Add(Button(L.T("Vorschau anzeigen", "Show preview"), '\uE740', L.T("Die aktuelle Darstellung als Vollbild zeigen – so, wie sie auf dem Desktop aussieht (Esc oder Klick schließt)", "Show the current result full screen – as it looks on the desktop (Esc or click closes)"), ShowFullscreenPreview));
        bar.Items.Add(Button(L.T("Jetzt anwenden", "Apply now"), '\uE768', L.T("Speichern und BGInfo-Reloaded.exe mit dieser Konfiguration ausführen", "Save and run BGInfo-Reloaded.exe with this configuration"), () => Apply(false)));
        bar.Items.Add(new ToolStripSeparator());
        _updateIconSize = iconSize;
        bar.Items.Add(_updateButton = Button(L.T("Aktualisieren", "Update"), '\uE896', L.T("Programm jetzt aktualisieren: den Update-Ordner aus der Konfiguration prüfen und Neueres holen –\r\nauch wenn das automatische Prüfen ausgeschaltet ist. Wurde der Editor selbst aktualisiert, bietet die Meldung den Neustart an.\r\nOhne Ordner, aber mit GitHub-Repository: Update über BGInfo-Reloaded.exe --update.",
            "Update the program now: check the update folder from the configuration and fetch anything newer –\r\neven if automatic checking is switched off. If the editor itself was updated, the message offers a restart.\r\nWithout a folder but with a GitHub repository: update via BGInfo-Reloaded.exe --update."), UpdateNow));
        bar.Items.Insert(bar.Items.Count - 2, Button(L.T("Anwenden und beenden", "Apply and exit"), '\uE8FB', L.T("Speichern, BGInfo-Reloaded.exe mit dieser Konfiguration ausführen und den Editor danach schließen.\r\nBei einem Fehler bleibt der Editor offen.",
            "Save, run BGInfo-Reloaded.exe with this configuration and then close the editor.\r\nOn an error the editor stays open."), () => Apply(true)));
        bar.Items.Add(BuildLanguageChooser());
        return bar;
    }

    /// <summary>
    /// Sprache des Editors (rechts in der Leiste): Automatisch (Windows), Deutsch, English. Gemerkt in editor-layout.txt
    /// ("language=auto|de|en"); gilt nach einem Neustart des Editors.
    /// </summary>
    private ToolStripComboBox BuildLanguageChooser()
    {
        var codes = new[] { "auto", "de", "en" };
        var chooser = new ToolStripComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Alignment = ToolStripItemAlignment.Right,
            AutoSize = false,
            // Schmal, damit sie auch neben der breiteren deutschen Symbolleiste Platz hat; bei schmalem Fenster im Überlauf (»).
            Width = LogicalToDeviceUnits(64),
            ToolTipText = L.T("Sprache des Editors / Language of the editor (Auto = wie Windows)",
                "Language of the editor / Sprache des Editors (Auto = like Windows)")
        };
        chooser.Items.AddRange(new object[] { "Auto", "DE", "EN" });
        chooser.SelectedIndex = SavedEditorLanguage() switch
        {
            UiLanguage.German => 1,
            UiLanguage.English => 2,
            _ => 0
        };
        chooser.SelectedIndexChanged += (_, _) =>
        {
            SaveLayout("language", codes[Math.Max(0, chooser.SelectedIndex)]);
            MessageBox.Show(this, "Die Sprache gilt nach einem Neustart des Editors.\r\nThe language applies after restarting the editor.",
                "Sprache / Language", MessageBoxButtons.OK, MessageBoxIcon.Information);
        };
        return chooser;
    }

    /// <summary>
    /// Zeichnet ein Symbol aus der Windows-Symbolschrift in ein Bild. Fehlen beide Schriften (aeltere
    /// oder abgespeckte Systeme), bleibt das Bild leer und die Schaltflaeche zeigt nur ihren Text.
    /// </summary>
    private static Bitmap GlyphIcon(char glyph, int size, Color? color = null)
    {
        var bitmap = new Bitmap(size, size);
        using var installed = new InstalledFontCollection();
        var family = new[] { "Segoe Fluent Icons", "Segoe MDL2 Assets" }
            .Select(name => installed.Families.FirstOrDefault(f => f.Name == name))
            .FirstOrDefault(f => f != null);
        if (family == null)
        {
            return bitmap;
        }

        using var graphics = Graphics.FromImage(bitmap);
        graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        using var font = new Font(family, size * 0.8f, FontStyle.Regular, GraphicsUnit.Pixel);
        using var brush = new SolidBrush(color ?? SystemColors.ControlText);
        using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        graphics.DrawString(glyph.ToString(), font, brush, new RectangleF(0, 0, size, size), format);
        return bitmap;
    }

    private TabPage BuildItemsTab()
    {
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        void Add(string text, Action action)
        {
            var button = new Button { Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(4, 2, 4, 2) };
            button.Click += (_, _) => action();
            buttons.Controls.Add(button);
        }

        Add(L.T("+ Überschrift", "+ Heading"), () => InsertItem(new ItemConfig { Section = L.T("ÜBERSCHRIFT", "HEADING") }));
        Add(L.T("+ Zeile", "+ Line"), () => InsertItem(new ItemConfig { Label = NewLineLabel, Value = "" }));
        Add(L.T("+ Leerraum", "+ Space"), () => InsertItem(new ItemConfig { Spacer = true }));
        Add(L.T("+ Trennstrich", "+ Separator"), () => InsertItem(new ItemConfig { Separator = true }));
        Add(L.T("+ Laufwerke", "+ Drives"), () => InsertItem(new ItemConfig { Drives = true }));
        Add(L.T("+ Balken", "+ Bar"), AddBar);
        Add(L.T("+ QR-Code", "+ QR code"), () => InsertItem(new ItemConfig { Qr = "{hostname} {serial}", Label = "Support" }));
        Add(L.T("+ Bild", "+ Image"), () =>
        {
            if (ChooseImageFile(L.T("Bild für das Panel wählen", "Choose an image for the panel")) is { } file)
            {
                InsertItem(new ItemConfig { Image = file });
            }
        });
        Add(L.T("+ Zentrale Zeilen", "+ Central lines"), () => InsertItem(new ItemConfig { IncludeItems = true }));
        Add("+ Block", () =>
        {
            // Anfang und Ende zusammen einfuegen; die Bedingung kommt in die Filterfelder des Anfangs.
            var index = _items.SelectedIndex + 1;
            _config.Items.Insert(index, new ItemConfig { Block = "Block" });
            _config.Items.Insert(index + 1, new ItemConfig { EndBlock = true });
            RefreshItems(index);
            Changed();
            _itemWhen.Focus();
        });
        Add(L.T("Entfernen", "Remove"), RemoveItem);
        Add("▲", () => MoveItem(-1));
        Add("▼", () => MoveItem(1));

        var detail = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2 };
        detail.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        detail.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _labelCaption.Margin = _valueCaption.Margin = new Padding(3, 6, 10, 6);
        detail.Controls.Add(_labelCaption);
        detail.Controls.Add(_itemLabel);
        detail.Controls.Add(_valueCaption);
        detail.Controls.Add(_itemValue);
        detail.Controls.Add(new Label { Text = L.T("Trennen bei", "Split at"), AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 10, 6) });
        detail.Controls.Add(_itemSplit);
        _tips.SetToolTip(_itemSplit, L.T("Teilt den Wert an diesen Zeichen: der erste Teil steht neben der Bezeichnung,\r\njeder weitere in einer eigenen Zeile darunter – z. B. bei mehreren Grafikkarten.\r\nMehrere Trennzeichen mit | trennen. Leerzeichen um die Teile entfallen.",
            "Splits the value at these characters: the first part stands next to the label,\r\neach further part in its own line below – e.g. with several graphics cards.\r\nSeparate several separators with |. Spaces around the parts are removed."));
        _itemSplit.TextChanged += (_, _) => EditSelectedItem();
        detail.Controls.Add(new Label { Text = L.T("Balken", "Bar"), AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 10, 6) });
        detail.Controls.Add(_itemBar);
        _tips.SetToolTip(_itemBar, L.T("Zeichnet einen Balken aus einem Prozentwert von 0 bis 100 (Platzhalter erlaubt):\r\n{percent} bei Laufwerken, {rampercent} für den Arbeitsspeicher, {battery} für den Akku.\r\nMit Text in „Value“ steht der Balken darunter; ist „Value“ leer, steht nur der Balken.\r\nFarben und Höhe: Reiter „Aussehen“.",
            "Draws a bar from a percentage from 0 to 100 (placeholders allowed):\r\n{percent} for drives, {rampercent} for memory, {battery} for the battery.\r\nWith text in “Value” the bar is drawn below it; if “Value” is empty, only the bar is shown.\r\nColors and height: “Appearance” tab."));
        _itemBar.TextChanged += (_, _) => EditSelectedItem();
        _itemBar.Enter += (_, _) => _lastItemTextBox = _itemBar;
        detail.Controls.Add(new Label { Text = L.T("QR-Code", "QR code"), AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 10, 6) });
        var qrRow = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
        qrRow.Controls.Add(new Label { Text = L.T("Größe in Pixeln", "Size in pixels"), AutoSize = true, Margin = new Padding(0, 6, 6, 0) });
        qrRow.Controls.Add(_itemQrSize);
        qrRow.Controls.Add(_itemUrlEncode);
        detail.Controls.Add(qrRow);
        _tips.SetToolTip(_itemQrSize, L.T("Kantenlänge des QR-Codes samt weißem Rand, bei 100 % Skalierung.\r\nWächst mit dem Panel (Windows-Skalierung, relative Panelbreite);\r\njedes Modul bekommt ganze Pixel, mindestens 2.",
            "Edge length of the QR code including the white border, at 100 % scaling.\r\nGrows with the panel (Windows scaling, relative panel width);\r\neach module gets whole pixels, at least 2."));
        _tips.SetToolTip(_itemUrlEncode, L.T("Für Adressen wie https://helpdesk.example.com/new?host={hostname}:\r\nLeerzeichen, & und ? in den eingesetzten Werten werden kodiert, der feste Text bleibt.",
            "For addresses like https://helpdesk.example.com/new?host={hostname}:\r\nspaces, & and ? in the inserted values are encoded, the fixed text stays."));
        _itemQrSize.ValueChanged += (_, _) => EditSelectedItem();
        _itemUrlEncode.CheckedChanged += (_, _) => EditSelectedItem();
        detail.Controls.Add(new Label { Text = L.T("Bild", "Image"), AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 10, 6) });
        var imageRow = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
        imageRow.Controls.Add(new Label { Text = L.T("Höhe in Pixeln", "Height in pixels"), AutoSize = true, Margin = new Padding(0, 6, 6, 0) });
        imageRow.Controls.Add(_itemImageHeight);
        imageRow.Controls.Add(_itemImageAlign);
        imageRow.Controls.Add(_itemImageBrowse);
        detail.Controls.Add(imageRow);
        _itemImageAlign.Items.AddRange(ImageAlignChoices.Select(choice => (object)choice.Text).ToArray());
        _tips.SetToolTip(_itemImageHeight, L.T("Höhe des Bilds bei 100 % Skalierung; die Breite folgt dem Seitenverhältnis.\r\nWächst mit dem Panel (Windows-Skalierung, relative Panelbreite).",
            "Height of the image at 100 % scaling; the width follows the aspect ratio.\r\nGrows with the panel (Windows scaling, relative panel width)."));
        _tips.SetToolTip(_itemImageAlign, L.T("Lage des Bilds in der Zeile", "Position of the image in the line"));
        _tips.SetToolTip(_itemImageBrowse, L.T("Bilddatei wählen (PNG mit Transparenz, JPG, BMP, GIF).\r\nLiegt sie im Ordner der Konfiguration oder darunter, wird sie relativ eingetragen –\r\nim Unterordner backgrounds\\ verteilt „update.backgrounds“ sie mit.",
            "Choose an image file (PNG with transparency, JPG, BMP, GIF).\r\nIf it is in the configuration's folder or below, it is entered as a relative path –\r\nin the subfolder backgrounds\\ “update.backgrounds” distributes it as well."));
        _itemImageHeight.ValueChanged += (_, _) => EditSelectedItem();
        _itemImageAlign.SelectedIndexChanged += (_, _) => EditSelectedItem();
        _itemImageBrowse.Click += (_, _) =>
        {
            if (ChooseImageFile(L.T("Bild für das Panel wählen", "Choose an image for the panel")) is { } file)
            {
                _itemValue.Text = file; // loest EditSelectedItem aus
            }
        };
        // Was "Value" auf diesem Rechner gerade ergibt - nur Anzeige, wird nicht gespeichert.
        detail.Controls.Add(new Label { Text = L.T("Aktueller Wert", "Current value"), AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 10, 6) });
        detail.Controls.Add(_itemCurrent);
        _tips.SetToolTip(_itemCurrent, L.T("Das Ergebnis von „Value“ auf diesem Rechner, mit aufgelösten Platzhaltern.\r\nNur zur Ansicht – auf anderen Rechnern steht hier deren Wert.",
            "The result of “Value” on this computer, with placeholders resolved.\r\nFor viewing only – on other computers their value appears here."));
        detail.Controls.Add(new Label { AutoSize = true });
        detail.Controls.Add(_itemHide);
        detail.Controls.Add(new Label { AutoSize = true });
        detail.Controls.Add(_itemSeparator);
        _tips.SetToolTip(_itemSeparator, L.T("Für Leerraum und Trennstrich: eine Linie in der Mitte über die ganze Breite des Panels.\r\nFarbe und Stärke: Reiter „Aussehen“, Abschnitt „Trennstrich“.",
            "For space and separator: a line in the middle across the whole width of the panel.\r\nColor and thickness: “Appearance” tab, section “Separator”."));
        _itemSeparator.CheckedChanged += (_, _) => EditSelectedItem();
        foreach (var (caption, box) in new[] { (L.T("Nur auf Rechnern", "Only on computers"), _itemOnlyOn), (L.T("Nicht auf Rechnern", "Not on computers"), _itemNotOn), (L.T("Nur wenn", "Only if"), _itemWhen) })
        {
            detail.Controls.Add(new Label { Text = caption, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 10, 6) });
            detail.Controls.Add(box);
            box.TextChanged += (_, _) => EditSelectedItem();
        }
        _tips.SetToolTip(_itemWhen, L.T("Bedingung mit Platzhaltern: = und != vergleichen Text (rechts mit * und ?),\r\n> >= < <= vergleichen Zahlen (die erste Zahl im Text, „45 %“ = 45).",
            "Condition with placeholders: = and != compare text (right side with * and ?),\r\n> >= < <= compare numbers (the first number in the text, “45 %” = 45)."));
        detail.Controls.Add(new Label { Text = L.T("Farbe wenn", "Color if"), AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 10, 6) });
        var colorWhenRow = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = Padding.Empty };
        colorWhenRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        colorWhenRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        colorWhenRow.Controls.Add(_itemColorWhen);
        colorWhenRow.Controls.Add(_itemColorWhenEdit);
        detail.Controls.Add(colorWhenRow);
        _tips.SetToolTip(_itemColorWhen, L.T("Farbe je Bedingung: die erste zutreffende Regel färbt Wert, Balken bzw. Bezeichnung.\r\nBei Laufwerken je Laufwerk ausgewertet ({percent}, {free} …).",
            "Color per condition: the first matching rule colors the value, bar or label.\r\nFor drives evaluated per drive ({percent}, {free} …)."));
        _itemColorWhenEdit.Click += (_, _) => EditColorRules();

        var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        left.Controls.Add(buttons);
        left.Controls.Add(_items);
        left.Controls.Add(detail);

        _tags.Columns.Add(L.T("Platzhalter", "Placeholder"), 150);
        _tags.Columns.Add(L.T("Bedeutung", "Meaning"), 210);
        _tags.Columns.Add(L.T("Wert auf diesem Rechner", "Value on this computer"), 260);
        var tagBox = new GroupBox { Text = L.T("Platzhalter", "Placeholders"), Dock = DockStyle.Fill, Padding = new Padding(8) };
        // Der Bedienhinweis steht als eigene, umbrechende Zeile ueber der Liste - im Rahmentitel wurde er abgeschnitten.
        var tagHint = new Label
        {
            Text = L.T("Doppelklick fügt in die markierte Zeile ein. Ziehen auf die Zeilenliste legt dort eine neue Zeile an, Ziehen auf ein Textfeld fügt dort ein.",
                "Double-click inserts into the selected line. Dragging onto the line list creates a new line there, dragging onto a text field inserts there."),
            Dock = DockStyle.Top,
            AutoSize = false,
            ForeColor = SystemColors.GrayText,
            Padding = new Padding(0, 0, 0, 6)
        };
        void FitTagHint() => tagHint.Height = TextRenderer.MeasureText(tagHint.Text, tagHint.Font, new Size(Math.Max(100, tagHint.Width), 0), TextFormatFlags.WordBreak).Height + tagHint.Padding.Vertical;
        tagHint.Resize += (_, _) => FitTagHint();

        // Suche unter der WMI-Abfrage: filtert die Liste beim Tippen ueber alle drei Spalten.
        _tagSearch.TextChanged += (_, _) => ApplyTagFilter();
        _tagSearch.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape)
            {
                _tagSearch.Clear();
                e.SuppressKeyPress = true;
            }
        };
        var clearSearch = new Button { Text = "✕", Dock = DockStyle.Right, Width = LogicalToDeviceUnits(32), FlatStyle = FlatStyle.System };
        clearSearch.Click += (_, _) => { _tagSearch.Clear(); _tagSearch.Focus(); };
        _tips.SetToolTip(clearSearch, L.T("Suche leeren (Esc)", "Clear search (Esc)"));
        var searchLabel = new Label { Text = L.T("Suchen", "Search"), Dock = DockStyle.Left, AutoSize = true, Padding = new Padding(0, 5, 8, 0) };
        var searchRow = new Panel { Dock = DockStyle.Bottom, Height = _tagSearch.PreferredHeight + LogicalToDeviceUnits(8), Padding = new Padding(0, LogicalToDeviceUnits(6), 0, 0) };
        searchRow.Controls.Add(_tagSearch);
        searchRow.Controls.Add(clearSearch);
        searchRow.Controls.Add(searchLabel);

        // Spaltenkoepfe hervorheben: fett auf abgesetztem Grund.
        _tags.OwnerDraw = true;
        var headerFont = new Font(Font, FontStyle.Bold);
        _tags.DrawColumnHeader += (_, e) =>
        {
            using var back = new SolidBrush(Color.FromArgb(218, 227, 240));
            e.Graphics.FillRectangle(back, e.Bounds);
            e.Graphics.DrawLine(SystemPens.ControlDark, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            e.Graphics.DrawLine(SystemPens.ControlLightLight, e.Bounds.Right - 1, e.Bounds.Top, e.Bounds.Right - 1, e.Bounds.Bottom);
            TextRenderer.DrawText(e.Graphics, e.Header?.Text, headerFont, Rectangle.Inflate(e.Bounds, -6, 0), Color.FromArgb(20, 40, 80),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        };
        _tags.DrawItem += (_, e) => e.DrawDefault = true;
        _tags.DrawSubItem += (_, e) => e.DrawDefault = true;
        var wmi = new Button { Text = L.T("WMI-Abfrage…", "WMI query…"), AutoSize = true, Dock = DockStyle.Bottom };
        wmi.Click += (_, _) =>
        {
            using var dialog = new WmiDialog();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                InsertAtCaret(dialog.Placeholder);
            }
        };
        // Platzhalter mit Dateipfad ueber den Explorer zusammenstellen und an der Schreibmarke einfuegen.
        var fileTag = new Button { Text = L.T("Datei wählen…", "Choose file…"), AutoSize = true, Dock = DockStyle.Bottom };
        _tips.SetToolTip(fileTag, L.T("Eine Datei im Explorer wählen und daraus einen Platzhalter einfügen:\r\n{file:…} erste Zeile, {filever:…} Dateiversion, {filetime:…} Änderungsdatum.\r\nPfade mit Leerzeichen gehen mit und ohne Anführungszeichen.",
            "Choose a file in Explorer and insert a placeholder from it:\r\n{file:…} first line, {filever:…} file version, {filetime:…} modification date.\r\nPaths with spaces work with and without quotes."));
        var fileMenu = new ContextMenuStrip();
        void AddFileTag(string kind, string text)
        {
            fileMenu.Items.Add(text, null, (_, _) =>
            {
                using var dialog = new OpenFileDialog { Title = text, Filter = kind == "file" ? L.T("Textdateien (*.txt;*.ini;*.log;*.csv)|*.txt;*.ini;*.log;*.csv|Alle Dateien|*.*", "Text files (*.txt;*.ini;*.log;*.csv)|*.txt;*.ini;*.log;*.csv|All files|*.*") : L.T("Alle Dateien|*.*", "All files|*.*") };
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    InsertAtCaret($"{{{kind}:{dialog.FileName}}}");
                }
            });
        }
        AddFileTag("file", L.T("Erste Zeile einer Datei – {file:…}", "First line of a file – {file:…}"));
        AddFileTag("filever", L.T("Dateiversion – {filever:…}", "File version – {filever:…}"));
        AddFileTag("filetime", L.T("Änderungsdatum einer Datei – {filetime:…}", "Modification date of a file – {filetime:…}"));
        fileTag.Click += (_, _) => fileMenu.Show(fileTag, new Point(0, fileTag.Height));

        // Reihenfolge zaehlt: das fuellende Element zuerst.
        tagBox.Controls.Add(_tags);
        tagBox.Controls.Add(fileTag);
        tagBox.Controls.Add(wmi);
        tagBox.Controls.Add(searchRow);
        tagBox.Controls.Add(tagHint);

        // Verschiebbarer Teiler zwischen Zeilen und Platzhaltern - wie der zur Vorschau; die Stellung bleibt gemerkt.
        _itemsSplit.Panel1.Controls.Add(left);
        _itemsSplit.Panel2.Controls.Add(tagBox);
        _itemsSplit.Panel2.Padding = new Padding(4, 0, 0, 0);
        _itemsSplit.SplitterWidth = LogicalToDeviceUnits(7);
        _itemsSplit.BackColor = SystemColors.ControlDark;
        _itemsSplit.Panel1.BackColor = _itemsSplit.Panel2.BackColor = SystemColors.Control;
        var root = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8) };
        root.Controls.Add(_itemsSplit);

        // Nicht waehrend _loading: beim Ersetzen eines Listeneintrags (EditSelectedItem) meldet die
        // ListBox kurz "nichts ausgewaehlt" - das wuerde die Textfelder deaktivieren, und das Feld, in
        // dem gerade getippt wird, verloere nach dem ersten Zeichen den Fokus.
        _items.SelectedIndexChanged += (_, _) =>
        {
            if (!_loading)
            {
                ShowSelectedItem();
            }
        };
        // Taste Entf in der Zeilenliste loescht die markierte Zeile - wie der Knopf "Entfernen".
        _items.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Delete && !e.Control && !e.Alt)
            {
                RemoveItem();
                e.Handled = e.SuppressKeyPress = true;
            }
            else if (e.Control && e.KeyCode == Keys.C)
            {
                CopyItems();
                e.Handled = e.SuppressKeyPress = true;
            }
            else if (e.Control && e.KeyCode == Keys.V)
            {
                PasteItems();
                e.Handled = e.SuppressKeyPress = true;
            }
        };
        // Kopieren zwischen Profilen und Editorfenstern; ein Blockanfang nimmt den ganzen Block mit.
        // Mehrere Zeilen mit Strg bzw. Umschalt markieren.
        _items.SelectionMode = SelectionMode.MultiExtended;
        SetUpSharedItems();
        var itemMenu = new ContextMenuStrip();
        itemMenu.Items.Add(L.T("Zeilen kopieren (Strg+C)", "Copy lines (Ctrl+C)"), null, (_, _) => CopyItems());
        itemMenu.Items.Add(L.T("Einfügen (Strg+V)", "Paste (Ctrl+V)"), null, (_, _) => PasteItems());
        itemMenu.Items.Add(L.T("In Profile kopieren…", "Copy to profiles…"), null, (_, _) => CopyItemsToProfiles());
        itemMenu.Items.Add(new ToolStripSeparator());
        var shareTop = itemMenu.Items.Add(L.T("Für alle Profile: oben", "For all profiles: top"), null, (_, _) => SetShared(SharedPosition.Top));
        var shareBottom = itemMenu.Items.Add(L.T("Für alle Profile: unten", "For all profiles: bottom"), null, (_, _) => SetShared(SharedPosition.Bottom));
        var shareNone = itemMenu.Items.Add(L.T("Nicht mehr für alle Profile", "No longer for all profiles"), null, (_, _) => SetShared(null));
        itemMenu.Opening += (_, _) => shareTop.Enabled = shareBottom.Enabled = shareNone.Enabled = _profile == null;
        _items.ContextMenuStrip = itemMenu;
        _items.MouseDown += (_, e) =>
        {
            // Rechtsklick auf eine nicht markierte Zeile markiert nur sie, damit das Menue fuer sie gilt;
            // auf eine markierte bleibt die Mehrfachauswahl stehen.
            var index = _items.IndexFromPoint(e.Location);
            if (e.Button == MouseButtons.Right && index >= 0 && !_items.GetSelected(index))
            {
                _items.ClearSelected();
                _items.SelectedIndex = index;
            }
        };
        _itemLabel.Enter += (_, _) => _lastItemTextBox = _itemLabel;
        _itemValue.Enter += (_, _) => _lastItemTextBox = _itemValue;
        _itemWhen.Enter += (_, _) => _lastItemTextBox = _itemWhen;
        _itemLabel.TextChanged += (_, _) => EditSelectedItem();
        _itemValue.TextChanged += (_, _) => EditSelectedItem();
        _itemHide.CheckedChanged += (_, _) => EditSelectedItem();
        _tags.DoubleClick += (_, _) =>
        {
            if (_tags.SelectedItems.Count > 0)
            {
                var chosen = _tags.SelectedItems[0];
                InsertPlaceholder(chosen.Text, chosen.SubItems.Count > 1 ? chosen.SubItems[1].Text : "");
            }
        };
        SetUpPlaceholderDragDrop();

        var page = new TabPage(L.T("Inhalt", "Content"));
        page.Controls.Add(root);
        return page;
    }

    private TabPage BuildAppearanceTab()
    {
        var table = NewFormTable();

        Heading(table, L.T("Lage und Größe", "Position and size"));
        Row(table, "Position", Combo(new[]
        {
            (PanelPosition.TopLeft, L.T("Oben links", "Top left")), (PanelPosition.TopCenter, L.T("Oben Mitte", "Top center")), (PanelPosition.TopRight, L.T("Oben rechts", "Top right")),
            (PanelPosition.MiddleLeft, L.T("Mitte links", "Middle left")), (PanelPosition.Center, L.T("Mitte", "Center")), (PanelPosition.MiddleRight, L.T("Mitte rechts", "Middle right")),
            (PanelPosition.BottomLeft, L.T("Unten links", "Bottom left")), (PanelPosition.BottomCenter, L.T("Unten Mitte", "Bottom center")), (PanelPosition.BottomRight, L.T("Unten rechts", "Bottom right"))
        }, () => _config.Panel.Position, v => _config.Panel.Position = v));
        Row(table, L.T("Abstand zum Bildschirmrand", "Distance to the screen edge"), Number(0, 2000, () => _config.Panel.Margin, v => _config.Panel.Margin = (int)v));
        Row(table, L.T("Innenabstand", "Padding"), Number(0, 500, () => _config.Panel.Padding, v => _config.Panel.Padding = (int)v));
        // Gesamt-Deckkraft: Schieberegler und Zahlenfeld, beide verbunden.
        var opacityBar = Key(new TrackBar { Minimum = 0, Maximum = 100, TickFrequency = 10, SmallChange = 1, LargeChange = 10, Width = 260, AutoSize = false, Height = LogicalToDeviceUnits(30) }, "panel.opacity");
        var opacityBox = Number(0, 100, () => _config.Panel.Opacity, v => _config.Panel.Opacity = (int)v);
        opacityBox.Width = 70;
        _loaders.Add(() => opacityBar.Value = Math.Clamp(_config.Panel.Opacity, 0, 100));
        opacityBar.ValueChanged += (_, _) =>
        {
            if (!_loading && opacityBox.Value != opacityBar.Value)
            {
                opacityBox.Value = opacityBar.Value; // meldet die Aenderung ueber das Zahlenfeld
            }
        };
        opacityBox.ValueChanged += (_, _) =>
        {
            if (opacityBar.Value != (int)opacityBox.Value)
            {
                opacityBar.Value = (int)opacityBox.Value;
            }
        };
        var opacityRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        opacityRow.Controls.Add(opacityBar);
        opacityRow.Controls.Add(opacityBox);
        opacityRow.Controls.Add(new Label { Text = "%", AutoSize = true, Margin = new Padding(4, 7, 3, 0) });
        Row(table, L.T("Gesamt-Deckkraft", "Overall opacity"), opacityRow);
        Row(table, "", Hint(L.T("Verrechnet sich mit allen eingestellten Deckkräften – Hintergrund, Schatten, Texte, Balken, Rahmen.\r\n100 % = wie eingestellt, 50 % = alles halb so deckend.",
            "Combines with all configured opacities – background, shadow, texts, bars, border.\r\n100 % = as configured, 50 % = everything half as opaque.")));
        Row(table, "", Check(L.T("Größe mit der Windows-Skalierung des Monitors vergrößern", "Enlarge with the monitor's Windows scaling"), () => _config.Panel.ScaleWithDpi, v => _config.Panel.ScaleWithDpi = v));

        Heading(table, L.T("Breite des Panels", "Panel width"));
        // Die feste Breite gilt nur ohne relative Breite - das Feld wird sonst gesperrt, damit das sichtbar ist.
        var fixedWidth = Number(0, 10000, () => _config.Panel.Width, v => _config.Panel.Width = (int)v);
        var overflow = Combo(new[]
        {
            (TextOverflow.Truncate, L.T("Abschneiden – der Text endet mit …", "Truncate – the text ends with …")),
            (TextOverflow.Wrap, L.T("Umbrechen – der Text läuft in der Spalte in die nächste Zeile", "Wrap – the text continues on the next line within the column"))
        }, () => _config.Panel.TextOverflow, v => _config.Panel.TextOverflow = v);
        void SyncWidthFields()
        {
            fixedWidth.Enabled = overflow.Enabled = _config.Panel.ScreenFraction <= 0;
        }
        _loaders.Add(SyncWidthFields);
        Row(table, L.T("Relative Breite", "Relative width"), Combo(new[]
        {
            (0, L.T("Aus – Breite nach Inhalt bzw. feste Breite unten", "Off – width by content or fixed width below")),
            (3, L.T("1/3 der Bildschirmbreite", "1/3 of the screen width")), (4, L.T("1/4 der Bildschirmbreite", "1/4 of the screen width")), (5, L.T("1/5 der Bildschirmbreite", "1/5 of the screen width")),
            (6, L.T("1/6 der Bildschirmbreite", "1/6 of the screen width")), (7, L.T("1/7 der Bildschirmbreite", "1/7 of the screen width")), (8, L.T("1/8 der Bildschirmbreite", "1/8 of the screen width"))
        }, () => _config.Panel.ScreenFraction, v =>
        {
            _config.Panel.ScreenFraction = v;
            SyncWidthFields();
        }));
        Row(table, "", Hint(L.T("Mit relativer Breite werden Schrift, Abstände, Ecken und Schatten so skaliert, dass der Inhalt genau\r\ndiese Breite füllt – das Panel wirkt dann auf jedem Monitor gleich groß. Die Schriftgrößen weiter\r\nunten bestimmen dann nur noch das Verhältnis von Überschrift zu Zeile.",
            "With relative width, font, spacing, corners and shadow are scaled so that the content fills exactly\r\nthis width – the panel then looks the same size on every monitor. The font sizes further\r\ndown then only determine the ratio of heading to line.")));
        Row(table, L.T("Feste Breite in Pixeln (0 = nach Inhalt)", "Fixed width in pixels (0 = by content)"), fixedWidth);
        Row(table, L.T("Texte, die nicht hineinpassen", "Texts that do not fit"), overflow);
        Row(table, "", Hint(L.T("Die feste Breite und diese Auswahl gelten nur ohne relative Breite – dort wird der Inhalt passend skaliert.\r\nBeim Umbrechen wird die betroffene Zeile des Panels höher; das gilt auch für eine schmal eingestellte Spalte.",
            "The fixed width and this choice only apply without relative width – there the content is scaled to fit.\r\nWhen wrapping, the affected line of the panel gets taller; this also applies to a narrow column.")));

        Heading(table, L.T("Spalten: Bezeichnung und Wert", "Columns: label and value"));
        Row(table, L.T("Anteil der Bezeichnungsspalte", "Share of the label column"), Slider(0, 90, 5,
            v => v == 0 ? L.T("automatisch (längste Bezeichnung)", "automatic (longest label)") : L.T($"{Math.Max(v, 10)} % Bezeichnung, {100 - Math.Max(v, 10)} % Wert", $"{Math.Max(v, 10)} % label, {100 - Math.Max(v, 10)} % value"),
            () => _config.Panel.LabelShare, v => _config.Panel.LabelShare = v));
        Row(table, L.T("Abstand zwischen den Spalten", "Gap between the columns"), Number(0, 500, () => _config.Panel.ColumnGap, v => _config.Panel.ColumnGap = (int)v));
        Row(table, L.T("Bezeichnungsspalte in Pixeln (0 = automatisch)", "Label column in pixels (0 = automatic)"), Number(0, 5000, () => _config.Panel.LabelWidth, v => _config.Panel.LabelWidth = (int)v));
        Row(table, "", Hint(L.T("Der Anteil hat Vorrang vor dem Pixelwert; der Abstand wirkt bei automatischer Spalte.\r\nWas nicht in seine Spalte passt, wird mit „…“ gekürzt.",
            "The share takes precedence over the pixel value; the gap applies with an automatic column.\r\nWhatever does not fit into its column is shortened with “…”.")));

        Heading(table, L.T("Taskleiste", "Taskbar"));
        Row(table, "", Check(L.T("Abstand ab der Taskleiste messen – das Panel beginnt über bzw. neben ihr statt dahinter", "Measure the distance from the taskbar – the panel starts above or beside it instead of behind it"), () => _config.Panel.AvoidTaskbar, v => _config.Panel.AvoidTaskbar = v));
        Row(table, "", Check(L.T("Bei Präsentation oder Vollbild-Anwendung ausblenden (sofort nur mit Autostart „… reagieren (--watch)“)", "Hide during presentations or full-screen applications (immediately only with autostart “… react (--watch)”)"), () => _config.Panel.HideInPresentation, v => _config.Panel.HideInPresentation = v));
        Row(table, "", Hint(L.T("Der Abstand selbst ist „Abstand zum Bildschirmrand“ oben. Ohne Haken zählt er ab der Monitorkante.", "The distance itself is “Distance to the screen edge” above. Unchecked, it counts from the monitor edge.")));

        Heading(table, L.T("Hintergrund des Panels", "Panel background"));
        Row(table, L.T("Runde Ecken – Radius (0 = eckig)", "Rounded corners – radius (0 = square)"), Number(0, 500, () => _config.Panel.CornerRadius, v => _config.Panel.CornerRadius = (int)v));
        Row(table, L.T("Schatten – Größe (0 = ohne)", "Shadow – size (0 = none)"), Number(0, 500, () => _config.Panel.ShadowSize, v => _config.Panel.ShadowSize = (int)v));
        Row(table, L.T("Schatten – Farbe", "Shadow – color"), ColorButton(() => _config.Panel.ShadowColor, v => _config.Panel.ShadowColor = v));
        Row(table, L.T("Schatten – Deckkraft (0–255)", "Shadow – opacity (0–255)"), Number(0, 255,
            () => SafeColor(_config.Panel.ShadowColor).A,
            v =>
            {
                _config.Panel.ShadowColor = ToHex(SafeColor(_config.Panel.ShadowColor), (int)v);
                ReloadControls();
            }));
        Row(table, L.T("Farbe des Panels", "Panel color"), ColorButton(() => _config.Panel.Background, v => _config.Panel.Background = v));
        Row(table, L.T("Deckkraft des Panels (0–255)", "Panel opacity (0–255)"), Number(0, 255,
            () => SafeColor(_config.Panel.Background).A,
            v =>
            {
                _config.Panel.Background = ToHex(SafeColor(_config.Panel.Background), (int)v);
                ReloadControls();
            }));

        Heading(table, L.T("Schrift", "Font"));
        var family = Key(new ComboBox { Width = 260, DropDownStyle = ComboBoxStyle.DropDown }, "font.family");
        using (var installed = new InstalledFontCollection())
        {
            family.Items.AddRange(installed.Families.Select(f => (object)f.Name).ToArray());
        }
        _loaders.Add(() => family.Text = _config.Font.Family);
        family.TextChanged += (_, _) =>
        {
            if (!_loading)
            {
                _config.Font.Family = family.Text;
                Changed();
            }
        };
        Row(table, L.T("Schriftart", "Font family"), family);
        Row(table, L.T("Schriftgröße", "Font size"), Number(4, 200, () => (decimal)_config.Font.Size, v => _config.Font.Size = (float)v, 1));
        Row(table, L.T("Schriftgröße der Überschriften", "Font size of headings"), Number(4, 200, () => (decimal)_config.Font.HeaderSize, v => _config.Font.HeaderSize = (float)v, 1));

        Heading(table, L.T("Textfarben", "Text colors"));
        Row(table, L.T("Überschriften", "Headings"), ColorButton(() => _config.Colors.Header, v => _config.Colors.Header = v));
        Row(table, L.T("Bezeichnungen", "Labels"), ColorButton(() => _config.Colors.Label, v => _config.Colors.Label = v));
        Row(table, L.T("Werte", "Values"), ColorButton(() => _config.Colors.Value, v => _config.Colors.Value = v));
        Row(table, "", Check(L.T("Automatischer Kontrast: zu schwach abgehobene Farben je Monitor auf Schwarz bzw. Weiß umstellen",
            "Automatic contrast: switch colors that stand out too little to black or white per monitor"), () => _config.Colors.AutoContrast, v => _config.Colors.AutoContrast = v));

        Heading(table, L.T("Balken", "Bars"));
        Row(table, L.T("Belegter Teil", "Used part"), ColorButton(() => _config.Colors.BarUsed, v => _config.Colors.BarUsed = v));
        Row(table, L.T("Freier Teil", "Free part"), ColorButton(() => _config.Colors.BarFree, v => _config.Colors.BarFree = v));
        Row(table, L.T("Höhe in Pixeln", "Height in pixels"), Number(1, 60, () => _config.Panel.BarHeight, v => _config.Panel.BarHeight = (int)v));

        Heading(table, L.T("Trennstrich", "Separator"));
        Row(table, L.T("Farbe", "Color"), ColorButton(() => _config.Colors.Separator, v => _config.Colors.Separator = v));
        Row(table, L.T("Stärke in Pixeln", "Thickness in pixels"), Number(1, 20, () => _config.Panel.SeparatorWidth, v => _config.Panel.SeparatorWidth = (int)v));
        Row(table, "", Hint(L.T("Zeilenart „+ Trennstrich“ im Reiter „Inhalt“ – oder bei einem Leerraum „Als Trennstrich zeichnen“ anhaken.",
            "Line type “+ Separator” in the “Content” tab – or check “Draw as a separator line” for a space.")));
        Row(table, "", Hint(L.T("Ein Balken gehört zu einer Zeile: im Reiter „Inhalt“ das Feld „Balken“ mit einem Prozentwert füllen – {percent} bei der\r\nLaufwerke-Zeile, {rampercent} für den Arbeitsspeicher, {battery} für den Akku.",
            "A bar belongs to a line: in the “Content” tab fill the field “Bar” with a percentage – {percent} for the\r\ndrives line, {rampercent} for memory, {battery} for the battery.")));

        Heading(table, L.T("Rahmen", "Border"));
        Row(table, L.T("Rahmen um", "Border around"), Combo(new[]
        {
            (BorderScope.Panel, L.T("Das ganze Panel", "The whole panel")),
            (BorderScope.Sections, L.T("Jeden Abschnitt – Überschrift mit ihren Zeilen", "Each section – heading with its lines")),
            (BorderScope.Rows, L.T("Jede Zeile – Gitter mit Trennlinie zwischen Bezeichnung und Wert", "Each line – grid with a dividing line between label and value"))
        }, () => _config.Border.Scope, v => _config.Border.Scope = v));
        Row(table, L.T("Strichstärke (0 = kein Rahmen)", "Line width (0 = no border)"), Number(0, 40, () => _config.Border.Width, v => _config.Border.Width = (int)v));
        Row(table, L.T("Art", "Style"), Combo(new[]
        {
            (BorderLine.Solid, L.T("Linie", "Solid")),
            (BorderLine.Dotted, L.T("Punkte", "Dotted")),
            (BorderLine.Dashed, L.T("Strichliert", "Dashed"))
        }, () => _config.Border.Style, v => _config.Border.Style = v));
        Row(table, L.T("Farbe", "Color"), ColorButton(() => _config.Border.Color, v => _config.Border.Color = v));
        Row(table, "", Hint(L.T("Der Rahmen liegt im vorhandenen Innen- und Zeilenabstand – Größe und Lage des Panels ändern sich nicht.\r\nFür Kästen und Gitter gegebenenfalls den Innenabstand oben etwas vergrößern.",
            "The border lies within the existing padding and line spacing – size and position of the panel do not change.\r\nFor boxes and grids, increase the padding above a little if needed.")));

        Heading(table, L.T("Datum und Zahlen", "Dates and numbers"));
        var formatSample = new Label { AutoSize = true, ForeColor = SystemColors.GrayText };
        void ShowFormatSample()
        {
            // Dieselbe Formatierung wie im Panel; ein ungueltiges Format faellt dort auf den Standard zurueck.
            ValueFormat.Current = _config.Format;
            var now = DateTime.Now;
            var unknownCulture = !string.IsNullOrWhiteSpace(_config.Format.Culture) && ValueFormat.ResolveCulture(_config.Format.Culture) == null;
            formatSample.Text = L.T("Beispiel:", "Example:") + $"  {ValueFormat.FormatDate(now)}   ·   {ValueFormat.FormatDateTime(now)}   ·   {ValueFormat.FormatNumber(1234.5678)} GB"
                + (unknownCulture ? L.T($"\r\nSprache „{_config.Format.Culture}“ ist unbekannt – es gilt die neutrale Schreibweise.", $"\r\nLanguage “{_config.Format.Culture}” is unknown – the neutral notation applies.") : "");
        }
        // Auswahlfeld mit Vorschlaegen, frei ueberschreibbar.
        ComboBox FormatCombo(string[] suggestions, Func<string> get, Action<string> set,
            [CallerArgumentExpression(nameof(get))] string? getExpression = null)
        {
            var combo = Key(new ComboBox { Width = 260, DropDownStyle = ComboBoxStyle.DropDown }, OptionKeyFrom(getExpression));
            combo.Items.AddRange(suggestions);
            _loaders.Add(() => combo.Text = get());
            combo.TextChanged += (_, _) =>
            {
                if (!_loading)
                {
                    set(combo.Text.Trim());
                    Changed();
                }
                ShowFormatSample();
            };
            return combo;
        }
        Row(table, L.T("Datum", "Date"), FormatCombo(
            new[] { "yyyy-MM-dd", "dd.MM.yyyy", "d.M.yyyy", "d. MMMM yyyy", "ddd, dd.MM.yyyy", "dd/MM/yyyy", "MM/dd/yyyy" },
            () => _config.Format.Date, v => _config.Format.Date = v));
        Row(table, L.T("Datum mit Uhrzeit", "Date with time"), FormatCombo(
            new[] { "yyyy-MM-dd HH:mm", "dd.MM.yyyy HH:mm", "dd.MM.yyyy HH:mm:ss", "d. MMMM yyyy, HH:mm", "ddd, dd.MM.yyyy HH:mm", "dd/MM/yyyy HH:mm", "MM/dd/yyyy hh:mm tt" },
            () => _config.Format.DateTime, v => _config.Format.DateTime = v));
        var decimals = Number(0, 6, () => _config.Format.Decimals, v => _config.Format.Decimals = (int)v);
        decimals.ValueChanged += (_, _) => ShowFormatSample();
        Row(table, L.T("Nachkommastellen (höchstens)", "Decimal places (at most)"), decimals);
        Row(table, L.T("Sprache für Trennzeichen und Namen", "Language for separators and names"), FormatCombo(
            new[] { "", ValueFormat.SystemCultureName, "de-DE", "de-AT", "de-CH", "en-US", "en-GB", "fr-FR", "it-IT", "es-ES", "nl-NL" },
            () => _config.Format.Culture ?? "", v => _config.Format.Culture = v.Length == 0 ? null : v));
        Row(table, "", formatSample);
        Row(table, "", Hint(L.T("Formatangaben wie in .NET: d/dd Tag, M/MM Monat, MMMM Monatsname, yy/yyyy Jahr, ddd Wochentag, HH Stunde (24 h),\r\nhh Stunde (12 h) mit tt, mm Minute, ss Sekunde. Gilt für Werte wie {boot}, {now}, {biosdate}, {lastupdate}; ein eigenes\r\n{now:Format} in einer Zeile hat Vorrang. Sprache: leer = neutral (Punkt, englische Namen), system = wie das jeweilige Windows, sonst z. B. de-DE.\r\nNachkommastellen: {ram}, {netspeed}, Laufwerke.",
            "Format strings as in .NET: d/dd day, M/MM month, MMMM month name, yy/yyyy year, ddd weekday, HH hour (24 h),\r\nhh hour (12 h) with tt, mm minute, ss second. Applies to values like {boot}, {now}, {biosdate}, {lastupdate}; a custom\r\n{now:Format} in a line takes precedence. Language: empty = neutral (dot, English names), system = like the respective Windows, otherwise e.g. de-DE.\r\nDecimal places: {ram}, {netspeed}, drives.")));
        _loaders.Add(ShowFormatSample);

        return ScrollPage(L.T("Aussehen", "Appearance"), table);
    }

    private TabPage BuildBackgroundTab()
    {
        var table = NewFormTable();

        Heading(table, L.T("Hintergrundbild", "Background image"));
        // Beim ersten Start uebernommenes Wallpaper: zeigen, woher die Kopie stammt (nur Anzeige).
        var original = new TextBox { Width = 420, ReadOnly = true, TabStop = false };
        void ShowOriginal()
        {
            var from = _config.Wallpaper.OriginalPath;
            original.Text = string.IsNullOrWhiteSpace(from) ? "–" : from;
            _tips.SetToolTip(original, string.IsNullOrWhiteSpace(from)
                ? L.T("Das Bild wurde nicht vom gesetzten Wallpaper übernommen.", "The image was not taken over from the current wallpaper.")
                : L.T($"Beim ersten Start vom gesetzten Wallpaper übernommen:\r\n{from}", $"Taken over from the current wallpaper at first start:\r\n{from}"));
        }
        _loaders.Add(ShowOriginal);
        var path = TextField(() => _config.Wallpaper.Path ?? "", v =>
        {
            _config.Wallpaper.Path = string.IsNullOrWhiteSpace(v) ? null : v.Trim();
            // Ein anderes Bild stammt nicht mehr vom uebernommenen Wallpaper.
            if (_config.Wallpaper.OriginalPath != null
                && !Path.GetFileName(_config.Wallpaper.Path ?? "").StartsWith(WallpaperState.AdoptedName, StringComparison.OrdinalIgnoreCase))
            {
                _config.Wallpaper.OriginalPath = null;
                ShowOriginal();
            }
        });
        path.Width = 420;
        var browse = new Button { Text = "…", AutoSize = true };
        browse.Click += (_, _) =>
        {
            using var dialog = new OpenFileDialog { Filter = L.T("Bilder (*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif)|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff|Alle Dateien|*.*", "Images (*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif)|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff|All files|*.*") };
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                // Liegt das Bild neben der Konfigurationsdatei, relativ eintragen - dann funktioniert
                // das Paar aus Datei und Bild in jedem Ordner, in den es verteilt wird.
                // Die ausgewaehlte Datei wird eingetragen, wie sie ist - sie gilt als Standardbild. Traegt ihr
                // Name eine Aufloesung (bild_3840x2160.jpg), werden die Fassungen fuer andere Aufloesungen
                // trotzdem unter dem Namen ohne sie gesucht (bild_BxH.jpg).
                var chosen = dialog.FileName;
                var sameFolder = _path != null && string.Equals(Path.GetDirectoryName(chosen), Path.GetDirectoryName(_path), StringComparison.OrdinalIgnoreCase);
                path.Text = sameFolder ? @".\" + Path.GetFileName(chosen) : chosen;
                var plain = WallpaperState.StripResolutionSuffix(chosen);
                if (!string.Equals(plain, chosen, StringComparison.OrdinalIgnoreCase))
                {
                    var stem = Path.GetFileNameWithoutExtension(plain);
                    _status.Text = L.T($"{Path.GetFileName(chosen)} gilt als Standardbild; Fassungen für andere Auflösungen werden als {stem}_BxH{Path.GetExtension(chosen)} im selben Ordner gesucht – siehe Liste darunter.",
                        $"{Path.GetFileName(chosen)} is the default image; versions for other resolutions are looked for as {stem}_WxH{Path.GetExtension(chosen)} in the same folder – see the list below.");
                }
            }
        };
        var pathRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        pathRow.Controls.Add(path);
        pathRow.Controls.Add(browse);
        Row(table, L.T("Bilddatei", "Image file"), pathRow);
        Row(table, L.T("Übernommen von (Originalpfad)", "Taken over from (original path)"), original);
        Row(table, "", Hint(L.T("Leer = das Wallpaper des jeweiligen Benutzers. Für die Verteilung einen Pfad angeben, der auf allen\r\nRechnern gilt: UNC-Share, %ProgramData%\\… oder relativ zur Konfigurationsdatei (.\\bild.jpg).",
            "Empty = the respective user's wallpaper. For distribution, enter a path that is valid on all\r\ncomputers: UNC share, %ProgramData%\\… or relative to the configuration file (.\\image.jpg).")));
        Row(table, L.T("Anpassung an die Auflösung", "Fit to the resolution"), Combo(new[]
        {
            (WallpaperFit.Fill, L.T("Ausfüllen – füllt den Bildschirm, Überstand wird abgeschnitten", "Fill – fills the screen, overhang is cut off")),
            (WallpaperFit.Fit, L.T("Anpassen – ganzes Bild, Ränder in der Hintergrundfarbe", "Fit – whole image, borders in the background color")),
            (WallpaperFit.Stretch, L.T("Dehnen – füllt den Bildschirm, Bild wird verzerrt", "Stretch – fills the screen, image is distorted")),
            (WallpaperFit.Center, L.T("Zentriert – unskaliert in der Mitte", "Center – unscaled in the middle")),
            (WallpaperFit.Tile, L.T("Nebeneinander – unskaliert gekachelt", "Tile – unscaled, tiled")),
            (WallpaperFit.None, L.T("Keine – Originalgröße, Windows skaliert Bild samt Panel", "None – original size, Windows scales the image including the panel"))
        }, () => _config.Wallpaper.Fit, v => _config.Wallpaper.Fit = v));
        Row(table, "", Check(L.T("Eigenes Bild je Auflösung bevorzugen (z. B. bild_3440x1440.jpg)", "Prefer a separate image per resolution (e.g. image_3440x1440.jpg)"), () => _config.Wallpaper.ResolutionVariants, v => _config.Wallpaper.ResolutionVariants = v));
        Row(table, L.T("Hintergrundfarbe (Ränder, kein Bild)", "Background color (borders, no image)"), ColorButton(() => _config.Wallpaper.BackgroundColor, v => _config.Wallpaper.BackgroundColor = v));

        Heading(table, L.T("Bilder je Auflösung", "Images per resolution"));
        _resolutions.Columns.Add(L.T("Auflösung", "Resolution"), LogicalToDeviceUnits(100));
        _resolutions.Columns.Add(L.T("Bild", "Image"), LogicalToDeviceUnits(230));
        _resolutions.Columns.Add(L.T("Herkunft", "Source"), LogicalToDeviceUnits(140));
        _resolutions.Columns.Add(L.T("Verwendung auf diesem Rechner", "Use on this computer"), LogicalToDeviceUnits(420));
        _resolutions.Size = new Size(LogicalToDeviceUnits(820), LogicalToDeviceUnits(170));
        _resolutions.DoubleClick += (_, _) => EditResolutionEntry(false);
        var resolutionButtons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        void ResolutionButton(string text, string tip, Action action)
        {
            var button = new Button { Text = text, AutoSize = true, Margin = new Padding(0, 0, 6, 0) };
            button.Click += (_, _) => action();
            _tips.SetToolTip(button, tip);
            resolutionButtons.Controls.Add(button);
        }
        ResolutionButton(L.T("Zuordnung hinzufügen…", "Add assignment…"), L.T("Für eine Auflösung ein eigenes Bild hinterlegen", "Assign a separate image to a resolution"), () => EditResolutionEntry(true));
        ResolutionButton(L.T("Ändern…", "Change…"), L.T("Die markierte Zuordnung ändern – bei einem gefundenen Bild: eine eigene Zuordnung für diese Auflösung anlegen (auch per Doppelklick)", "Change the selected assignment – for a found image: create a custom assignment for this resolution (also by double-click)"), () => EditResolutionEntry(false));
        ResolutionButton(L.T("Entfernen", "Remove"), L.T("Die markierte eigene Zuordnung entfernen (Dateien werden nicht gelöscht)", "Remove the selected custom assignment (files are not deleted)"), RemoveResolutionEntry);
        ResolutionButton(L.T("Neu einlesen", "Rescan"), L.T("Den Ordner des Bildes erneut durchsuchen", "Search the image's folder again"), RefreshResolutionList);
        Row(table, "", _resolutions);
        Row(table, "", resolutionButtons);
        Row(table, "", Hint(L.T("Als Standardbild gilt die oben ausgewählte Datei – auch wenn sie eine Auflösung im Namen trägt. Gibt es sie nicht, gilt die Datei ohne Auflösung\r\nim Namen (bild.jpg), sonst die Fassung mit 1920x1080 im Namen. Gefunden werden Dateien neben dem Bild, die dessen Namen mit angehängter\r\nAuflösung tragen (bild_3440x1440.jpg) – gesucht wird unter dem Namen ohne Auflösung.\r\nEine eigene Zuordnung hat Vorrang und gilt auch für Auflösungen ohne passende Datei. Gespeichert werden nur die eigenen Zuordnungen;\r\ndie Dateien im Ordner sucht das Programm bei jedem Lauf frisch – auch nach einem Wechsel der Auflösung.",
            "The default image is the file chosen above – even if it carries a resolution in its name. If it does not exist, the file without a resolution\r\nin its name (image.jpg) applies, otherwise the version with 1920x1080 in its name. Found are files next to the image that carry its name with an appended\r\nresolution (image_3440x1440.jpg) – the search uses the name without resolution.\r\nA custom assignment takes precedence and also applies to resolutions without a matching file. Only the custom assignments are saved;\r\nthe program searches the files in the folder afresh on every run – also after a change of resolution.")));
        _loaders.Add(RefreshResolutionList);
        path.TextChanged += (_, _) => RefreshResolutionList();

        Heading(table, L.T("Bilder auf dem Hintergrund (Overlays)", "Images on the background (overlays)"));
        SetUpOverlayGrid();
        var overlayButtons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        var addOverlay = new Button { Text = L.T("Bild hinzufügen…", "Add image…"), AutoSize = true, Margin = new Padding(0, 0, 6, 0) };
        addOverlay.Click += (_, _) => AddOverlay();
        var removeOverlay = new Button { Text = L.T("Entfernen", "Remove"), AutoSize = true, Margin = new Padding(0, 0, 6, 0) };
        removeOverlay.Click += (_, _) => RemoveOverlay();
        overlayButtons.Controls.Add(addOverlay);
        overlayButtons.Controls.Add(removeOverlay);
        Row(table, "", _overlays);
        Row(table, "", overlayButtons);
        Row(table, "", Hint(L.T("Z. B. ein Firmenlogo in einer Ecke – liegt unter dem Info-Panel. Rand und Höhe in Pixeln bei 100 % Skalierung (Höhe leer = Originalgröße),\r\nDeckkraft 0–100. PNG mit Transparenz; relativ zum Ordner der Konfiguration, im Unterordner backgrounds\\ verteilt „update.backgrounds“ es mit.",
            "E.g. a company logo in a corner – lies below the info panel. Margin and height in pixels at 100 % scaling (height empty = original size),\r\nopacity 0–100. PNG with transparency; relative to the configuration's folder, in the subfolder backgrounds\\ “update.backgrounds” distributes it as well.")));

        Heading(table, L.T("Beschriftete Bereiche (Zones)", "Labeled areas (zones)"));
        SetUpZoneGrid();
        var zoneButtons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        var addZone = new Button { Text = L.T("Bereich hinzufügen", "Add area"), AutoSize = true, Margin = new Padding(0, 0, 6, 0) };
        addZone.Click += (_, _) =>
        {
            _config.Zones ??= new List<ZoneConfig>();
            _config.Zones.Add(new ZoneConfig { Title = L.T("Neuer Bereich", "New area") });
            FillZones();
            Changed();
        };
        var removeZone = new Button { Text = L.T("Entfernen", "Remove"), AutoSize = true, Margin = new Padding(0, 0, 6, 0) };
        removeZone.Click += (_, _) =>
        {
            if (_zones.CurrentRow is { } row)
            {
                _zones.Rows.Remove(row); // RowsRemoved schreibt zurueck
            }
        };
        zoneButtons.Controls.Add(addZone);
        zoneButtons.Controls.Add(removeZone);
        Row(table, "", _zones);
        Row(table, "", zoneButtons);
        Row(table, "", Hint(L.T("Halbtransparente Flächen mit Titel, auf die Benutzer ihre Desktop-Symbole legen – rein optisch, unter Overlays und Panel.\r\nX/Y = Abstand von der gewählten Ecke, alle Maße in Pixeln bei 100 % Skalierung. Farbe als #RRGGBBAA. Ecken, Rahmen und Titelschrift\r\n(cornerRadius, borderColor, titleColor, titleSize) stehen in der Datei. Die Bereiche bleiben auch bei ausgeblendetem Panel.",
            "Semi-transparent areas with a title on which users place their desktop icons – purely visual, below overlays and panel.\r\nX/Y = distance from the chosen corner, all sizes in pixels at 100 % scaling. Color as #RRGGBBAA. Corners, border and title font\r\n(cornerRadius, borderColor, titleColor, titleSize) are set in the file. The areas remain even when the panel is hidden.")));

        Heading(table, L.T("Mehrere Monitore", "Multiple monitors"));
        Row(table, L.T("Bilder", "Images"), Combo(new[]
        {
            (MonitorMode.PerMonitor, L.T("Je Monitor ein eigenes Bild in dessen Auflösung", "A separate image per monitor in its resolution")),
            (MonitorMode.Single, L.T("Ein Bild für alle Monitore", "One image for all monitors"))
        }, () => _config.Monitors.Mode, v => _config.Monitors.Mode = v));
        Row(table, L.T("Info-Panel", "Info panel"), Combo(new[]
        {
            (PanelMonitors.All, L.T("Auf jedem Monitor", "On every monitor")),
            (PanelMonitors.Primary, L.T("Nur einmal, auf dem primären Monitor", "Only once, on the primary monitor")),
            (PanelMonitors.Largest, L.T("Nur auf dem größten Monitor", "Only on the largest monitor")),
            (PanelMonitors.External, L.T("Nicht auf dem eingebauten Bildschirm (Notebook angedockt)", "Not on the built-in screen (notebook docked)"))
        }, () => _config.Monitors.Panel, v => _config.Monitors.Panel = v));
        Row(table, "", Hint(L.T("Die Vorschau zeigt den primären Monitor dieses Rechners.", "The preview shows the primary monitor of this computer.")));
        Row(table, L.T("Profil je Anordnung", "Profile per arrangement"), _layouts);
        SetUpLayoutGrid();
        Row(table, "", Hint(L.T("Die erste Regel, deren Bedingung passt, wählt das Profil – z. B. {externalmonitors} > 0 → „Angedockt“, {monitorcount} >= 3 → „Arbeitsplatz“.\r\n„Standardprofil“ = ohne Profil. Mit Autostart „… reagieren (--watch)“ gilt das neue Profil gleich nach dem An- oder Abdocken.",
            "The first rule whose condition matches chooses the profile – e.g. {externalmonitors} > 0 → “Docked”, {monitorcount} >= 3 → “Workstation”.\r\n“Default profile” = without profile. With autostart “… react (--watch)” the new profile applies right after docking or undocking.")));

        return ScrollPage(L.T("Hintergrund", "Background"), table);
    }

    // Reiter "Rechner": die Gruppen in der Reihenfolge, in der sie geprueft werden.
    private readonly ListView _groups = new() { View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false, ShowItemToolTips = true };
    private readonly Label _groupOfThisMachine = new() { AutoSize = true, ForeColor = SystemColors.GrayText };
    // Fusszeile: dieser Rechner und was er laut Rechnergruppen bekommt (RefreshGroups schreibt den Text).
    private readonly ToolStripStatusLabel _hostLabel = new()
    {
        IsLink = true, LinkBehavior = LinkBehavior.HoverUnderline, BorderSides = ToolStripStatusLabelBorderSides.Left,
        Padding = new Padding(6, 0, 6, 0), Text = L.T($"Rechner: {Environment.MachineName}", $"Computer: {Environment.MachineName}")
    };

    private TabPage BuildHostsTab()
    {
        var table = NewFormTable();

        Heading(table, L.T("Rechnergruppen – welche Rechner welches Profil bekommen", "Host groups – which computers get which profile"));
        Row(table, "", Hint(L.T("Die Gruppen werden von oben nach unten geprüft; die erste, auf die ein Rechner passt, entscheidet:\r\n" +
            "• Profil – ein Profil dieser Datei (oben in der Leiste „Profil“): nur seine Abweichungen, alles Übrige aus dem Standardprofil\r\n" +
            "• Standardprofil – diese Datei ohne Profil (wie früher die Whitelist)\r\n" +
            "• eigene Konfigurationsdatei – sie gilt für diese Rechner vollständig (Inhalt, Aussehen, Hintergrund)\r\n" +
            "• kein Panel – wie früher die Blacklist\r\n" +
            "Rechner, die in keiner Gruppe stehen, bekommen das Standardprofil.",
            "The groups are checked from top to bottom; the first one a computer matches decides:\r\n" +
            "• Profile – a profile of this file (in the “Profile” bar at the top): only its differences, everything else from the default profile\r\n" +
            "• Default profile – this file without profile (like the former whitelist)\r\n" +
            "• own configuration file – it applies completely to these computers (content, appearance, background)\r\n" +
            "• no panel – like the former blacklist\r\n" +
            "Computers that are in no group get the default profile.")));

        _groups.Columns.Add(L.T("Gruppe", "Group"), LogicalToDeviceUnits(150));
        _groups.Columns.Add(L.T("Rechner / IP-Bereiche", "Computers / IP ranges"), LogicalToDeviceUnits(330));
        _groups.Columns.Add(L.T("Wirkung", "Effect"), LogicalToDeviceUnits(360));
        _groups.Size = new Size(LogicalToDeviceUnits(860), LogicalToDeviceUnits(210));
        _groups.DoubleClick += (_, _) => EditGroup(false);
        _loaders.Add(RefreshGroups);

        // Umbrechen statt rechts abschneiden: nicht breiter als die Tabelle darueber.
        var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = true, MaximumSize = new Size(_groups.Width, 0), Margin = Padding.Empty };
        void GroupButton(string text, string tip, Action action)
        {
            var button = new Button { Text = text, AutoSize = true, Margin = new Padding(0, 0, 6, 6) };
            button.Click += (_, _) => action();
            _tips.SetToolTip(button, tip);
            buttons.Controls.Add(button);
        }
        GroupButton(L.T("Gruppe hinzufügen…", "Add group…"), L.T("Eine neue Gruppe von Rechnern anlegen", "Create a new group of computers"), () => EditGroup(true));
        GroupButton(L.T("Ändern…", "Change…"), L.T("Die markierte Gruppe ändern (auch per Doppelklick)", "Change the selected group (also by double-click)"), () => EditGroup(false));
        GroupButton(L.T("Entfernen", "Remove"), L.T("Die markierte Gruppe entfernen (Dateien werden nicht gelöscht)", "Remove the selected group (files are not deleted)"), RemoveGroup);
        GroupButton("▲", L.T("Nach oben – wird früher geprüft", "Up – checked earlier"), () => MoveGroup(-1));
        GroupButton("▼", L.T("Nach unten – wird später geprüft", "Down – checked later"), () => MoveGroup(1));
        GroupButton(L.T("Profil / Datei der Gruppe öffnen", "Open the group's profile / file"), L.T("Das Profil der markierten Gruppe zum Bearbeiten wählen – bzw. ihre Konfigurationsdatei im Editor öffnen; gibt es die Datei noch nicht, als Kopie dieser Konfiguration anlegen",
            "Select the profile of the selected group for editing – or open its configuration file in the editor; if the file does not exist yet, create it as a copy of this configuration"), OpenGroupConfig);
        GroupButton(L.T("Datei als Profil übernehmen…", "Import file as profile…"), L.T("Die Einstellungen aus der Konfigurationsdatei der markierten Gruppe als Profil in diese Datei holen\r\n(nur die Abweichungen vom Standardprofil) und die Gruppe von der Datei auf das Profil umstellen.\r\nDie Datei selbst bleibt unverändert.",
            "Import the settings from the selected group's configuration file into this file as a profile\r\n(only the differences from the default profile) and switch the group from the file to the profile.\r\nThe file itself stays unchanged."), ImportGroupFile);
        Row(table, "", _groups);
        Row(table, "", buttons);
        Row(table, "", Hint(L.T("Einträge einer Gruppe: Rechnername mit Platzhaltern – * = beliebig viele Zeichen, ? = genau ein Zeichen, an jeder Stelle und auch mehrfach:\r\n" +
            "SRV-*, PC-0??, *-ts-*, mh-??-xama, *xama*, *.dmz.firma.local\r\n" +
            "Groß- und Kleinschreibung spielt keine Rolle: *-TS-* passt auch auf mh-ts-01.\r\n" +
            "IP-Adresse (10.10.1.5), Netz (10.10.0.0/16) oder Bereich (10.10.1.10-10.10.1.50, kurz 10.10.1.10-50).\r\n" +
            "Namen werden gegen Rechnername und voll qualifizierten Namen geprüft, IP-Angaben gegen alle IPv4-Adressen der aktiven Netzwerkadapter.",
            "Entries of a group: computer name with wildcards – * = any number of characters, ? = exactly one character, anywhere and also several times:\r\n" +
            "SRV-*, PC-0??, *-ts-*, mh-??-xama, *xama*, *.dmz.firma.local\r\n" +
            "Upper and lower case do not matter: *-TS-* also matches mh-ts-01.\r\n" +
            "IP address (10.10.1.5), network (10.10.0.0/16) or range (10.10.1.10-10.10.1.50, short 10.10.1.10-50).\r\n" +
            "Names are checked against the computer name and the fully qualified name, IP entries against all IPv4 addresses of the active network adapters.")));

        BuildProfileList(table);

        Row(table, L.T("Auf Rechnern ohne Panel", "On computers without panel"), Combo(new[]
        {
            (ExcludedAction.BackgroundOnly, L.T("Hintergrund ohne Panel setzen", "Set the background without panel")),
            (ExcludedAction.Skip, L.T("Nichts tun – Wallpaper bleibt unverändert", "Do nothing – wallpaper stays unchanged"))
        }, () => _config.Hosts.OnExcluded, v => _config.Hosts.OnExcluded = v));
        Row(table, "", _groupOfThisMachine);
        BuildHostSimulator(table);

        return ScrollPage(L.T("Rechner", "Computers"), table);
    }

    private string DescribeGroupEffect(HostGroup group) =>
        group.Excludes ? L.T("kein Panel", "no panel")
        : group.UsesOwnConfig ? L.T($"eigene Konfiguration: {group.Config}", $"own configuration: {group.Config}")
        : group.UsesProfile ? L.T($"Profil {group.Profile}", $"Profile {group.Profile}") + (_root.FindProfile(group.Profile) == null ? L.T(" (gibt es nicht – Standardprofil)", " (does not exist – default profile)") : "")
        : StandardProfileCaption;

    /// <summary>Fuellt die Gruppenliste und sagt, in welche Gruppe dieser Rechner faellt (ohne die Listendateien zu lesen).</summary>
    private void RefreshGroups()
    {
        var selected = _groups.SelectedIndices.Count > 0 ? _groups.SelectedIndices[0] : -1;
        _groups.BeginUpdate();
        _groups.Items.Clear();
        foreach (var group in _config.Hosts.Groups)
        {
            var entries = group.Match.Count == 0 ? "" : string.Join(", ", group.Match.Take(6)) + (group.Match.Count > 6 ? L.T($" … ({group.Match.Count} Einträge)", $" … ({group.Match.Count} entries)") : "");
            if (!string.IsNullOrWhiteSpace(group.MatchFile))
            {
                entries += (entries.Length > 0 ? "  +  " : "") + L.T($"Liste aus {group.MatchFile}", $"list from {group.MatchFile}");
            }
            var item = new ListViewItem(new[] { group.Name, entries.Length > 0 ? entries : L.T("(keine Einträge – passt auf keinen Rechner)", "(no entries – matches no computer)"), DescribeGroupEffect(group) })
            {
                ToolTipText = string.Join(Environment.NewLine, group.Match.Take(40)) + (group.Match.Count > 40 ? Environment.NewLine + "…" : "")
            };
            if (group.Excludes)
            {
                item.ForeColor = Color.Firebrick;
            }
            _groups.Items.Add(item);
        }
        _groups.EndUpdate();
        if (selected >= 0 && selected < _groups.Items.Count)
        {
            _groups.Items[selected].Selected = true;
        }

        var hostNames = new[] { Environment.MachineName, new ValueResolver().Expand("{fqdn}") };
        var mine = _config.Hosts.FindGroup(hostNames, out var matchedBy);
        _groupOfThisMachine.Text = L.T($"Dieser Rechner heißt {Environment.MachineName}. ", $"This computer is named {Environment.MachineName}. ") + (mine == null
            ? L.T("Er steht in keiner Gruppe und bekommt das Standardprofil.", "It is in no group and gets the default profile.")
            : L.T($"Er fällt in die Gruppe „{mine.Name}“ (passt auf \"{matchedBy}\"): {DescribeGroupEffect(mine)}.", $"It falls into the group “{mine.Name}” (matches \"{matchedBy}\"): {DescribeGroupEffect(mine)}."))
            + (_config.Hosts.Groups.Any(g => !string.IsNullOrWhiteSpace(g.MatchFile)) ? L.T("\r\nEinträge aus Listendateien sind hier nicht berücksichtigt – die orange Zeile unten im Fenster prüft sie mit.", "\r\nEntries from list files are not considered here – the orange line at the bottom of the window checks them as well.") : "");
        RefreshProfileList(); // "Bekommen" haengt an den Gruppen
        _hostLabel.Text = L.T($"Rechner: {Environment.MachineName}  →  ", $"Computer: {Environment.MachineName}  →  ") + (mine == null ? StandardProfileCaption : DescribeGroupEffect(mine));
        _hostLabel.LinkColor = _hostLabel.ActiveLinkColor = _hostLabel.VisitedLinkColor = mine is { Excludes: true } ? Color.Firebrick : SystemColors.ControlText;
        _hostLabel.ToolTipText = L.T($"Dieser Rechner: {Environment.MachineName} ({hostNames[1]})\r\n", $"This computer: {Environment.MachineName} ({hostNames[1]})\r\n")
            + (mine == null ? L.T("Er steht in keiner Rechnergruppe und bekommt das Standardprofil.", "It is in no host group and gets the default profile.") : L.T($"Gruppe „{mine.Name}“ (passt auf \"{matchedBy}\"): {DescribeGroupEffect(mine)}", $"Group “{mine.Name}” (matches \"{matchedBy}\"): {DescribeGroupEffect(mine)}"))
            + L.T("\r\nGroß- und Kleinschreibung spielt beim Vergleich der Namen keine Rolle. Klick öffnet den Reiter „Rechner“.", "\r\nUpper and lower case do not matter when comparing names. Click opens the “Computers” tab.");
    }

    private HostGroup? SelectedGroup =>
        _groups.SelectedIndices.Count > 0 && _groups.SelectedIndices[0] < _config.Hosts.Groups.Count ? _config.Hosts.Groups[_groups.SelectedIndices[0]] : null;

    private void RemoveGroup()
    {
        if (SelectedGroup is not { } group)
        {
            _status.Text = L.T("Zum Entfernen zuerst eine Gruppe markieren.", "Select a group first to remove it.");
            return;
        }
        _config.Hosts.Groups.Remove(group);
        RefreshGroups();
        Changed();
    }

    private void MoveGroup(int direction)
    {
        var index = _groups.SelectedIndices.Count > 0 ? _groups.SelectedIndices[0] : -1;
        var target = index + direction;
        var groups = _config.Hosts.Groups;
        if (index < 0 || target < 0 || target >= groups.Count)
        {
            return;
        }
        (groups[index], groups[target]) = (groups[target], groups[index]);
        RefreshGroups();
        _groups.Items[target].Selected = true;
        Changed();
    }

    /// <summary>Oeffnet die Konfigurationsdatei der markierten Gruppe; fehlt sie, wird sie auf Wunsch als Kopie dieser Konfiguration angelegt.</summary>
    private void OpenGroupConfig()
    {
        if (SelectedGroup is { UsesProfile: true } profiled)
        {
            if (_root.FindProfile(profiled.Profile) == null)
            {
                _status.Text = L.T($"Das Profil „{profiled.Profile}“ gibt es nicht – über „Profile“ → „Neues Profil…“ anlegen.", $"The profile “{profiled.Profile}” does not exist – create it via “Profiles” → “New profile…”.");
                return;
            }
            SwitchProfile(profiled.Profile);
            return;
        }
        if (SelectedGroup is not { UsesOwnConfig: true } group)
        {
            _status.Text = L.T("Die markierte Gruppe hat weder ein Profil noch eine eigene Konfigurationsdatei.", "The selected group has neither a profile nor its own configuration file.");
            return;
        }
        var source = Environment.ExpandEnvironmentVariables(group.Config!.Trim());
        if (AppConfig.IsUrl(source))
        {
            MessageBox.Show(this, L.T($"Die Konfiguration dieser Gruppe ist eine URL und lässt sich hier nicht öffnen:\r\n{source}", $"The configuration of this group is a URL and cannot be opened here:\r\n{source}"), AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var file = Path.IsPathRooted(source) ? source : Path.GetFullPath(Path.Combine(ConfigDirectory, source));
        if (!ConfirmDiscard())
        {
            return;
        }
        try
        {
            if (!File.Exists(file))
            {
                var answer = MessageBox.Show(this,
                    L.T($"Die Datei gibt es noch nicht:\r\n{file}\r\n\r\nAls Kopie dieser Konfiguration anlegen (ohne die Gruppen)?", $"The file does not exist yet:\r\n{file}\r\n\r\nCreate it as a copy of this configuration (without the groups)?"),
                    AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (answer != DialogResult.Yes)
                {
                    return;
                }
                var copy = AppConfig.FromJson(_config.ToJson(), file);
                copy.Hosts = new HostsConfig { OnExcluded = _config.Hosts.OnExcluded };
                copy.Description = L.T($"Konfiguration der Gruppe {group.Name}", $"Configuration of the group {group.Name}");
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, copy.ToJson());
            }
            OpenFile(file);
            _status.Text = L.T($"Konfiguration der Gruppe „{group.Name}“ geöffnet: {file}", $"Configuration of the group “{group.Name}” opened: {file}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, L.T($"Die Datei konnte nicht geöffnet bzw. angelegt werden:\r\n{ex.Message}", $"The file could not be opened or created:\r\n{ex.Message}"), AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    /// <summary>Dialog fuer eine Gruppe: Name, Wirkung, Konfigurationsdatei, Eintraege (mit Import/Export) und Listendatei.</summary>
    private void EditGroup(bool add)
    {
        var existing = add ? null : SelectedGroup;
        if (!add && existing == null)
        {
            _status.Text = L.T("Zum Ändern zuerst eine Gruppe markieren.", "Select a group first to change it.");
            return;
        }

        using var dialog = new Form
        {
            Text = existing == null ? L.T("Gruppe hinzufügen", "Add group") : L.T("Gruppe ändern", "Change group"),
            FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false,
            StartPosition = FormStartPosition.CenterParent, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(12), Font = Font
        };
        var name = new TextBox { Width = LogicalToDeviceUnits(260), Text = existing?.Name ?? "" };
        var effect = new ComboBox { Width = LogicalToDeviceUnits(420), DropDownStyle = ComboBoxStyle.DropDownList };
        effect.Items.AddRange(new object[]
        {
            L.T("Profil aus dieser Datei", "Profile from this file"),
            L.T("Standardprofil (wie früher die Whitelist)", "Default profile (like the former whitelist)"),
            L.T("Eigene Konfigurationsdatei für diese Rechner", "Own configuration file for these computers"),
            L.T("Kein Panel (wie früher die Blacklist)", "No panel (like the former blacklist)")
        });
        effect.SelectedIndex = existing == null ? (_root.Profiles is { Count: > 0 } ? 0 : 1)
            : existing.Excludes ? 3 : existing.UsesOwnConfig ? 2 : existing.UsesProfile ? 0 : 1;
        // Eintippen geht auch: ein neuer Name wird beim OK als Profil angelegt.
        var profile = new ComboBox { Width = LogicalToDeviceUnits(260), DropDownStyle = ComboBoxStyle.DropDown };
        profile.Items.AddRange((_root.Profiles?.Keys ?? Enumerable.Empty<string>()).Cast<object>().ToArray());
        profile.Text = existing?.Profile ?? (profile.Items.Count > 0 ? (string)profile.Items[0]! : "");
        var config = new TextBox { Width = LogicalToDeviceUnits(420), Text = existing?.Config ?? "", PlaceholderText = L.T(@"z. B. .\BGInfo-Server.json oder \\fileserver.example.com\share\bginfo\server.json", @"e.g. .\BGInfo-Server.json or \\fileserver.example.com\share\bginfo\server.json") };
        var browseConfig = new Button { Text = "…", AutoSize = true };
        browseConfig.Click += (_, _) =>
        {
            using var open = new OpenFileDialog { Filter = L.T("BgInfo-Konfiguration (*.json)|*.json|Alle Dateien|*.*", "BgInfo configuration (*.json)|*.json|All files|*.*"), CheckFileExists = false, Title = L.T("Konfigurationsdatei der Gruppe (darf noch fehlen)", "Configuration file of the group (may not exist yet)") };
            if (open.ShowDialog(dialog) == DialogResult.OK)
            {
                config.Text = ShortenPath(open.FileName, ConfigDirectory);
            }
        };
        void SyncConfigField()
        {
            config.Enabled = browseConfig.Enabled = effect.SelectedIndex == 2;
            profile.Enabled = effect.SelectedIndex == 0;
        }
        effect.SelectedIndexChanged += (_, _) => SyncConfigField();
        SyncConfigField();

        var entries = new TextBox
        {
            Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical,
            Size = new Size(LogicalToDeviceUnits(420), LogicalToDeviceUnits(170)),
            Text = string.Join(Environment.NewLine, existing?.Match ?? new List<string>())
        };
        List<string> TypedEntries() => HostsConfig.Normalize(entries.Lines);
        var import = new Button { Text = L.T("Importieren…", "Import…"), AutoSize = true };
        import.Click += (_, _) =>
        {
            using var open = new OpenFileDialog { Title = L.T("Einträge importieren", "Import entries"), Filter = L.T("Textdateien (*.txt;*.csv;*.lst)|*.txt;*.csv;*.lst|Alle Dateien|*.*", "Text files (*.txt;*.csv;*.lst)|*.txt;*.csv;*.lst|All files|*.*") };
            if (open.ShowDialog(dialog) != DialogResult.OK)
            {
                return;
            }
            try
            {
                var imported = HostsConfig.ParseList(File.ReadAllText(open.FileName));
                var current = TypedEntries();
                var result = imported;
                if (current.Count > 0)
                {
                    var answer = MessageBox.Show(dialog,
                        L.T($"Die Datei enthält {imported.Count} Einträge, die Gruppe hat bereits {current.Count}.\r\n\r\n" +
                        "Ja\t\t= anhängen (ohne Doppelte)\r\nNein\t\t= vorhandene Einträge ersetzen\r\nAbbrechen\t= nichts ändern",
                        $"The file contains {imported.Count} entries, the group already has {current.Count}.\r\n\r\n" +
                        "Yes\t\t= append (without duplicates)\r\nNo\t\t= replace existing entries\r\nCancel\t\t= change nothing"),
                        AppTitle, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                    if (answer == DialogResult.Cancel)
                    {
                        return;
                    }
                    if (answer == DialogResult.Yes)
                    {
                        result = HostsConfig.Normalize(current.Concat(imported));
                    }
                }
                entries.Text = string.Join(Environment.NewLine, result);
            }
            catch (Exception ex)
            {
                MessageBox.Show(dialog, L.T($"Import fehlgeschlagen: {ex.Message}", $"Import failed: {ex.Message}"), AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        };
        var export = new Button { Text = L.T("Exportieren…", "Export…"), AutoSize = true };
        export.Click += (_, _) =>
        {
            using var save = new SaveFileDialog { Title = L.T("Einträge exportieren", "Export entries"), Filter = L.T("Textdatei (*.txt)|*.txt|Alle Dateien|*.*", "Text file (*.txt)|*.txt|All files|*.*"), FileName = "hosts.txt" };
            if (save.ShowDialog(dialog) != DialogResult.OK)
            {
                return;
            }
            try
            {
                File.WriteAllLines(save.FileName, TypedEntries());
            }
            catch (Exception ex)
            {
                MessageBox.Show(dialog, L.T($"Export fehlgeschlagen: {ex.Message}", $"Export failed: {ex.Message}"), AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        };
        var entryButtons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = Padding.Empty };
        entryButtons.Controls.Add(import);
        entryButtons.Controls.Add(export);

        var listFile = new TextBox { Width = LogicalToDeviceUnits(420), Text = existing?.MatchFile ?? "", PlaceholderText = L.T(@"z. B. \\fileserver.example.com\share\bginfo\hosts.txt   (leer = keine Datei)", @"e.g. \\fileserver.example.com\share\bginfo\hosts.txt   (empty = no file)") };
        var browseList = new Button { Text = "…", AutoSize = true };
        browseList.Click += (_, _) =>
        {
            using var open = new OpenFileDialog { Title = L.T("Listendatei wählen", "Choose list file"), Filter = L.T("Textdateien (*.txt;*.csv;*.lst)|*.txt;*.csv;*.lst|Alle Dateien|*.*", "Text files (*.txt;*.csv;*.lst)|*.txt;*.csv;*.lst|All files|*.*") };
            if (open.ShowDialog(dialog) == DialogResult.OK)
            {
                listFile.Text = ShortenPath(open.FileName, ConfigDirectory);
            }
        };

        var accept = new Button { Text = "OK", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = L.T("Abbrechen", "Cancel"), DialogResult = DialogResult.Cancel, AutoSize = true };
        var layout = new TableLayoutPanel { AutoSize = true, ColumnCount = 3, Dock = DockStyle.Fill };
        void Line(string caption, Control control, Control? extra = null)
        {
            layout.Controls.Add(new Label { Text = caption, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 7, 12, 7) });
            layout.Controls.Add(control);
            layout.Controls.Add(extra ?? new Label());
        }
        Line(L.T("Name der Gruppe", "Group name"), name);
        Line(L.T("Wirkung", "Effect"), effect);
        Line(L.T("Profil", "Profile"), profile);
        Line(L.T("Konfigurationsdatei", "Configuration file"), config, browseConfig);
        Line(L.T("Rechner / IP-Bereiche\r\n(ein Eintrag je Zeile)", "Computers / IP ranges\r\n(one entry per line)"), entries, entryButtons);
        Line(L.T("… zusätzlich aus Datei", "… additionally from file"), listFile, browseList);
        var hint = new Label
        {
            AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(3, 4, 3, 4),
            Text = L.T("Platzhalter an jeder Stelle: * = beliebig viele Zeichen, ? = genau ein Zeichen – z. B. *-ts-*, mh-??-xama, *xama*.\r\n" +
                "Groß- und Kleinschreibung spielt keine Rolle.\r\n" +
                "Die Listendatei wird bei jedem Lauf frisch gelesen (Pfad, UNC oder URL; relativ zur Konfigurationsdatei).\r\n" +
                "Ein * als einziger Eintrag passt auf alle Rechner – als letzte Gruppe für „alle anderen“.",
                "Wildcards anywhere: * = any number of characters, ? = exactly one character – e.g. *-ts-*, mh-??-xama, *xama*.\r\n" +
                "Upper and lower case do not matter.\r\n" +
                "The list file is read afresh on every run (path, UNC or URL; relative to the configuration file).\r\n" +
                "A * as the only entry matches all computers – as the last group for “all others”.")
        };
        layout.Controls.Add(hint);
        layout.SetColumnSpan(hint, 3);
        var footer = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, Margin = new Padding(0, 12, 0, 0) };
        footer.Controls.Add(cancel);
        footer.Controls.Add(accept);
        layout.Controls.Add(footer);
        layout.SetColumnSpan(footer, 3);
        dialog.Controls.Add(layout);
        dialog.CancelButton = cancel; // kein AcceptButton: Enter gehoert dem mehrzeiligen Feld

        while (dialog.ShowDialog(this) == DialogResult.OK)
        {
            if (string.IsNullOrWhiteSpace(name.Text))
            {
                MessageBox.Show(dialog, L.T("Bitte einen Namen für die Gruppe angeben.", "Please enter a name for the group."), AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                continue;
            }
            if (effect.SelectedIndex == 2 && string.IsNullOrWhiteSpace(config.Text))
            {
                MessageBox.Show(dialog, L.T("Für „Eigene Konfigurationsdatei“ bitte eine Datei angeben – oder eine andere Wirkung wählen.", "For “Own configuration file” please enter a file – or choose a different effect."), AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                continue;
            }
            var profileName = profile.Text.Trim();
            if (effect.SelectedIndex == 0 && (profileName.Length == 0 || ValueResolver.IsStandardProfile(profileName)))
            {
                MessageBox.Show(dialog, L.T("Bitte ein Profil wählen oder einen neuen Namen eintippen – oder „Standardprofil“ als Wirkung wählen.", "Please choose a profile or type a new name – or choose “Default profile” as the effect."), AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                continue;
            }
            if (effect.SelectedIndex == 0 && _root.FindProfile(profileName) == null)
            {
                if (MessageBox.Show(dialog, L.T($"Das Profil „{profileName}“ gibt es noch nicht. Anlegen (zunächst wie das Standardprofil)?", $"The profile “{profileName}” does not exist yet. Create it (initially like the default profile)?"),
                        AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                {
                    continue;
                }
                CommitProfile();
                _root.Profiles ??= new();
                _root.Profiles[profileName] = new System.Text.Json.Nodes.JsonObject();
                RefreshProfiles();
            }

            var group = existing ?? new HostGroup();
            group.Name = name.Text.Trim();
            group.Match = TypedEntries();
            group.MatchFile = string.IsNullOrWhiteSpace(listFile.Text) ? null : listFile.Text.Trim();
            // Profil und Standardprofil als "ThisConfig": eine aeltere exe (vor 2.19) kennt keine Profile und
            // nimmt dann wenigstens das Standardprofil - mit "Auto" ohne Datei zeigte sie gar kein Panel.
            group.Mode = effect.SelectedIndex switch { 3 => HostGroupMode.Exclude, 2 => HostGroupMode.Auto, _ => HostGroupMode.ThisConfig };
            group.Config = effect.SelectedIndex == 2 ? config.Text.Trim() : null;
            group.Profile = effect.SelectedIndex == 0 ? _root.FindProfile(profileName) : null;
            if (existing == null)
            {
                // Vor "Alle anderen" (ein einzelnes *) einfuegen - dahinter wuerde die Gruppe nie erreicht.
                var groups = _config.Hosts.Groups;
                var catchAll = groups.FindIndex(g => g.Match.Count == 1 && g.Match[0] == "*" && string.IsNullOrWhiteSpace(g.MatchFile));
                groups.Insert(catchAll >= 0 ? catchAll : groups.Count, group);
            }
            RefreshGroups();
            Changed();
            return;
        }
    }

    /// <summary>
    /// In einem Profil: Felder, die unveraendert aus dem Standardprofil kommen, grau mit Hinweis; geaenderte
    /// als Abweichung kennzeichnen. Im Standardprofil bleibt alles normal.
    /// </summary>
    private void StyleFieldRow(DataGridViewRow row)
    {
        if (row.IsNewRow)
        {
            return;
        }
        var name = (row.Cells[0].Value as string ?? "").Trim().Trim('{', '}');
        string origin = "", tip = "";
        var inherited = false;
        if (_profile != null && name.Length > 0)
        {
            var inStandard = _root.Fields.TryGetValue(name, out var standardValue);
            var sameLabel = (_root.Fields.LabelOf(name) ?? "") == (row.Cells[3].Value as string ?? "").Trim();
            if (inStandard && standardValue == (row.Cells[1].Value as string ?? "") && sameLabel)
            {
                inherited = true;
                origin = StandardProfileCaption;
                tip = L.T("Kommt aus dem Standardprofil und gilt in allen Profilen. Ändern legt eine Abweichung in diesem Profil an.", "Comes from the default profile and applies in all profiles. Changing it creates a difference in this profile.");
            }
            else if (inStandard)
            {
                origin = L.T("Profil (ändert Standard)", "Profile (changes default)");
                tip = L.T($"Im Standardprofil: {standardValue}", $"In the default profile: {standardValue}");
            }
            else
            {
                origin = L.T("nur dieses Profil", "this profile only");
            }
        }
        row.Cells[4].Value = origin;
        foreach (var index in new[] { 0, 1, 3, 4 })
        {
            row.Cells[index].Style.ForeColor = inherited ? SystemColors.GrayText : Color.Empty;
            row.Cells[index].ToolTipText = tip;
        }
    }

    private TabPage BuildFieldsTab()
    {
        var include = TextField(() => _config.Include ?? "", v =>
        {
            _config.Include = string.IsNullOrWhiteSpace(v) ? null : v.Trim();
            _tagsStale = true;
        });
        include.Dock = DockStyle.Fill;
        var browse = new Button { Text = "…", AutoSize = true };
        browse.Click += (_, _) =>
        {
            using var dialog = new OpenFileDialog { Filter = L.T("JSON-Dateien (*.json)|*.json|Alle Dateien|*.*", "JSON files (*.json)|*.json|All files|*.*") };
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var sameFolder = _path != null && string.Equals(Path.GetDirectoryName(dialog.FileName), Path.GetDirectoryName(_path), StringComparison.OrdinalIgnoreCase);
                include.Text = sameFolder ? @".\" + Path.GetFileName(dialog.FileName) : dialog.FileName;
            }
        };

        _fields.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = L.T("Name (ohne Klammern)", "Name (without braces)"), FillWeight = 20 });
        _fields.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = L.T("Value – Platzhalter und freier Text", "Value – placeholders and free text"), FillWeight = 45 });
        // Nur Anzeige: was die Definition auf diesem Rechner gerade ergibt (fuellt UpdateCurrentValues).
        _fields.Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = L.T("Aktueller Wert", "Current value"),
            FillWeight = 35,
            ReadOnly = true,
            DefaultCellStyle = new DataGridViewCellStyle { BackColor = SystemColors.Control, ForeColor = SystemColors.GrayText }
        });
        // Bezeichnung: erscheint als "Bedeutung" in der Platzhalterliste und als Bezeichnung einer Zeile,
        // die per Doppelklick oder Ziehen entsteht. Spalte 3, angezeigt gleich nach dem Namen.
        _fields.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = L.T("Bezeichnung (für Zeilen)", "Label (for lines)"), FillWeight = 22, DisplayIndex = 1 });
        // Nur in einem Profil sichtbar: woher das Feld kommt (Spalte 4).
        _fields.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = L.T("Herkunft", "Source"), FillWeight = 16, ReadOnly = true, Visible = false });
        _fields.Columns[0].FillWeight = 20;
        _fields.Columns[1].FillWeight = 36;
        _fields.Columns[2].FillWeight = 22;
        void LoadFields()
        {
            _fields.Rows.Clear();
            _fields.Columns[4].Visible = _profile != null;
            foreach (var (name, definition) in _config.Fields)
            {
                var row = _fields.Rows[_fields.Rows.Add(name, definition, "", _config.Fields.LabelOf(name) ?? "")];
                StyleFieldRow(row);
            }
            ScheduleCurrentValues();
        }
        void StoreFields()
        {
            if (_loading || _fillingFieldValues)
            {
                return;
            }
            var fields = new FieldMap();
            foreach (DataGridViewRow row in _fields.Rows)
            {
                var name = (row.Cells[0].Value as string ?? "").Trim().Trim('{', '}');
                if (!row.IsNewRow && name.Length > 0)
                {
                    fields[name] = row.Cells[1].Value as string ?? "";
                    var label = (row.Cells[3].Value as string ?? "").Trim();
                    if (label.Length > 0)
                    {
                        fields.Labels[name] = label;
                    }
                }
            }
            _config.Fields = fields;
            _tagsStale = true;
            Changed();
        }
        _loaders.Add(LoadFields);
        _fields.CellValueChanged += (_, e) =>
        {
            StoreFields();
            if (!_loading && e.RowIndex >= 0 && e.ColumnIndex != 2 && e.ColumnIndex != 4)
            {
                StyleFieldRow(_fields.Rows[e.RowIndex]);
            }
        };
        _fields.RowsRemoved += (_, _) => StoreFields();
        // Felder des Standardprofils gelten in jedem Profil - dort loeschen, nicht hier.
        _fields.UserDeletingRow += (_, e) =>
        {
            var name = (e.Row?.Cells[0].Value as string ?? "").Trim().Trim('{', '}');
            if (_profile != null && name.Length > 0 && _root.Fields.ContainsKey(name))
            {
                e.Cancel = true;
                _status.Text = L.T($"Das Feld {{{name}}} kommt aus dem Standardprofil und gilt in allen Profilen – löschen lässt es sich nur im Standardprofil. Hier kann nur der Wert geändert werden.",
                    $"The field {{{name}}} comes from the default profile and applies in all profiles – it can only be deleted in the default profile. Here only the value can be changed.");
            }
        };

        // Kopieren und Einfuegen ganzer Felder - z.B. in die Tabelle eines anderen Editorfensters.
        // Format: je Feld eine Zeile "Name<Tab>Value<Tab>Bezeichnung".
        void CopyFields()
        {
            var rows = _fields.SelectedCells.Cast<DataGridViewCell>().Select(cell => cell.OwningRow).OfType<DataGridViewRow>().Distinct()
                .Where(row => !row.IsNewRow).OrderBy(row => row.Index).ToList();
            if (rows.Count == 0)
            {
                return;
            }
            var text = string.Join(Environment.NewLine, rows.Select(row =>
                string.Join('\t', (row.Cells[0].Value as string ?? "").Trim(), row.Cells[1].Value as string ?? "", (row.Cells[3].Value as string ?? "").Trim())));
            Clipboard.SetText(text);
            _status.Text = L.T($"{rows.Count} Feld(er) kopiert – mit Strg+V in der Feldtabelle eines anderen Editorfensters einfügen.", $"{rows.Count} field(s) copied – paste with Ctrl+V into the field table of another editor window.");
        }
        void PasteFields()
        {
            if (!Clipboard.ContainsText())
            {
                return;
            }
            var incoming = Clipboard.GetText().Split('\n').Select(line => line.TrimEnd('\r')).Where(line => line.Contains('\t'))
                .Select(line => line.Split('\t')).Where(parts => parts[0].Trim().Trim('{', '}').Length > 0).ToList();
            if (incoming.Count == 0)
            {
                _status.Text = L.T("In der Zwischenablage stehen keine Felder (je Zeile Name, Tabulator, Value).", "The clipboard contains no fields (per line name, tab, value).");
                return;
            }
            var existing = _fields.Rows.Cast<DataGridViewRow>().Where(row => !row.IsNewRow)
                .ToDictionary(row => (row.Cells[0].Value as string ?? "").Trim().Trim('{', '}'), row => row, StringComparer.OrdinalIgnoreCase);
            var clashes = incoming.Select(parts => parts[0].Trim().Trim('{', '}')).Where(existing.ContainsKey).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var replace = false;
            if (clashes.Count > 0)
            {
                var answer = MessageBox.Show(this,
                    L.T($"Diese Felder gibt es schon: {string.Join(", ", clashes)}\r\n\r\nJa\t\t= ersetzen\r\nNein\t\t= überspringen\r\nAbbrechen\t= nichts einfügen",
                        $"These fields already exist: {string.Join(", ", clashes)}\r\n\r\nYes\t\t= replace\r\nNo\t\t= skip\r\nCancel\t\t= paste nothing"),
                    AppTitle, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (answer == DialogResult.Cancel)
                {
                    return;
                }
                replace = answer == DialogResult.Yes;
            }
            var added = 0;
            _loading = true;
            foreach (var parts in incoming)
            {
                var name = parts[0].Trim().Trim('{', '}');
                var value = parts.Length > 1 ? parts[1] : "";
                var label = parts.Length > 2 ? parts[2].Trim() : "";
                if (existing.TryGetValue(name, out var row))
                {
                    if (!replace)
                    {
                        continue;
                    }
                    row.Cells[1].Value = value;
                    row.Cells[3].Value = label;
                }
                else
                {
                    _fields.Rows.Add(name, value, "", label);
                }
                added++;
            }
            _loading = false;
            StoreFields();
            ScheduleCurrentValues();
            _status.Text = L.T($"{added} Feld(er) eingefügt.", $"{added} field(s) pasted.");
        }
        _fields.KeyDown += (_, e) =>
        {
            if (_fields.IsCurrentCellInEditMode)
            {
                return;
            }
            if (e.Control && e.KeyCode == Keys.C)
            {
                CopyFields();
                e.Handled = e.SuppressKeyPress = true;
            }
            else if (e.Control && e.KeyCode == Keys.V)
            {
                PasteFields();
                e.Handled = e.SuppressKeyPress = true;
            }
        };
        var fieldMenu = new ContextMenuStrip();
        fieldMenu.Items.Add(L.T("Felder kopieren (Strg+C)", "Copy fields (Ctrl+C)"), null, (_, _) => CopyFields());
        fieldMenu.Items.Add(L.T("Felder einfügen (Strg+V)", "Paste fields (Ctrl+V)"), null, (_, _) => PasteFields());
        fieldMenu.Items.Add(L.T("Felder in Profile kopieren…", "Copy fields to profiles…"), null, (_, _) => CopyFieldsToProfiles(
            _fields.SelectedCells.Cast<DataGridViewCell>().Select(cell => cell.OwningRow).OfType<DataGridViewRow>().Distinct().Where(row => !row.IsNewRow)
                .Select(row => (row.Cells[0].Value as string ?? "").Trim().Trim('{', '}')).Where(_config.Fields.ContainsKey).ToList()));
        _fields.ContextMenuStrip = fieldMenu;

        var wmi = new Button { Text = L.T("WMI-Abfrage in die Definition einfügen…", "Insert WMI query into the definition…"), AutoSize = true };
        wmi.Click += (_, _) =>
        {
            using var dialog = new WmiDialog();
            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                return;
            }
            // In die aktuelle Zeile; ohne Auswahl (oder in der leeren Eingabezeile) eine neue anlegen.
            var row = _fields.CurrentRow is { IsNewRow: false } current ? current : _fields.Rows[_fields.Rows.Add("neuesfeld", "")];
            row.Cells[1].Value = (row.Cells[1].Value as string ?? "") + dialog.Placeholder;
            _fields.CurrentCell = row.Cells[0];
        };

        var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, Padding = new Padding(12) };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        for (var i = 0; i < 10; i++)
        {
            table.RowStyles.Add(new RowStyle(i == 8 ? SizeType.Percent : SizeType.AutoSize, 100));
        }

        void Span(Control control, int row)
        {
            table.Controls.Add(control, 0, row);
            table.SetColumnSpan(control, 3);
        }
        Label Caption(string text) => new() { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 7, 14, 7) };

        var version = TextField(() => _config.Version ?? "", v =>
        {
            _config.Version = string.IsNullOrWhiteSpace(v) ? null : v.Trim();
            _tagsStale = true;
        });
        version.PlaceholderText = L.T("z. B. 1.0 – als {configversion} im Panel nutzbar", "e.g. 1.0 – usable as {configversion} in the panel");
        version.Width = 320;
        var description = TextField(() => _config.Description ?? "", v => _config.Description = string.IsNullOrWhiteSpace(v) ? null : v);
        description.Dock = DockStyle.Fill;
        description.PlaceholderText = L.T("eigene Anmerkungen – bleiben beim Speichern erhalten (eigene //-Kommentare nicht)", "your own notes – kept when saving (your own // comments are not)");
        // "language": Sprache der Meldungen, des Logs und der eingebauten Werte von BGInfo-Reloaded.exe (auto/null, de, en).
        var language = Combo(new[]
        {
            (0, L.T("Automatisch (Windows)", "Automatic (Windows)")),
            (1, "Deutsch"),
            (2, "English")
        }, () => L.Parse(_config.Language) switch { UiLanguage.German => 1, UiLanguage.English => 2, _ => 0 },
            v => _config.Language = v switch { 1 => "de", 2 => "en", _ => null });
        language.Width = 320;
        _tips.SetToolTip(language, L.T("Sprache der Meldungen, des Logs und der eingebauten Werte von BGInfo-Reloaded.exe für diese Konfiguration.\r\nAutomatisch = Anzeigesprache von Windows (Deutsch, sonst Englisch); --language auf der Kommandozeile hat Vorrang.\r\nDie Sprache des Editors stellt die Auswahl rechts oben in der Leiste ein.",
            "Language of the messages, the log and the built-in values of BGInfo-Reloaded.exe for this configuration.\r\nAutomatic = Windows display language (German, otherwise English); --language on the command line takes precedence.\r\nThe editor's own language is set with the choice at the top right of the toolbar."));

        Span(new Label { Text = L.T("Diese Datei", "This file"), AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(3, 3, 3, 6) }, 0);
        table.Controls.Add(Caption("Version"), 0, 1);
        table.Controls.Add(version, 1, 1);
        table.Controls.Add(Caption(L.T("Beschreibung", "Description")), 0, 2);
        table.Controls.Add(description, 1, 2);
        table.SetColumnSpan(description, 2);
        table.Controls.Add(Caption(L.T("Sprache (language)", "Language (language)")), 0, 3);
        table.Controls.Add(language, 1, 3);
        Span(new Label { Text = L.T("Zentrale Datei", "Central file"), AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(3, 14, 3, 6) }, 4);
        table.Controls.Add(Caption(L.T("Pfad, UNC oder URL", "Path, UNC or URL")), 0, 5);
        table.Controls.Add(include, 1, 5);
        table.Controls.Add(browse, 2, 5);
        Span(Hint(L.T("Ihre „fields“ gelten zusätzlich zu den eigenen (bei gleichem Namen gewinnt die eigene Definition). Ihre „items“ erscheinen dort,\r\nwo im Reiter Inhalt ein Eintrag „Zentrale Zeilen“ steht. Die Datei wird bei jedem Lauf gelesen und lokal zwischengespeichert.",
            "Its “fields” apply in addition to your own (with the same name your own definition wins). Its “items” appear where\r\nthe Content tab has an entry “Central lines”. The file is read on every run and cached locally.")), 6);
        Span(new Label { Text = L.T("Eigene Felder dieser Datei", "Custom fields of this file"), AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(3, 14, 3, 6) }, 7);
        Span(_fields, 8);
        Span(wmi, 9);

        var page = new TabPage(L.T("Datei und Felder", "File and fields"));
        page.Controls.Add(table);
        return page;
    }

    /// <summary>
    /// Alles, was BGInfo-Reloaded.exe ueber Schalter kann und nicht in der Konfigurationsdatei steht:
    /// Autostart-Tasks, Vorschau in eine Datei, Log. Update und Betrieb (report, lockScreen, http,
    /// terminalServer) haben eigene Reiter.
    /// </summary>
    private TabPage BuildToolsTab()
    {
        var table = NewFormTable();
        Button Action(string text, Action action) => ActionButton(text, action);

        Heading(table, L.T("Autostart für den angemeldeten Benutzer", "Autostart for the signed-in user"));
        Row(table, L.T("Zustand", "Status"), BuildAutostartStatus());
        Row(table, L.T("Aktualisieren alle … Minuten (0 = nur bei Anmeldung)", "Refresh every … minutes (0 = only at sign-in)"), _taskInterval);
        Row(table, "", _taskWatch);
        Row(table, "", _taskUseConfig);
        var tasks = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        tasks.Controls.Add(Action(L.T("Autostart einrichten", "Set up autostart"), () =>
        {
            var arguments = $"--register-task --interval-minutes {(int)_taskInterval.Value}" + (_taskWatch.Checked ? " --watch" : "");
            if (_taskUseConfig.Checked)
            {
                if ((_dirty || _path == null) && !Save(false))
                {
                    return;
                }
                arguments += $" --config \"{_path}\"";
            }
            RunTool(arguments, L.T("Autostart eingerichtet.", "Autostart set up."), RefreshAutostartStatus);
        }));
        tasks.Controls.Add(Action(L.T("Autostart entfernen", "Remove autostart"), () => RunTool("--unregister-task", L.T("Autostart entfernt.", "Autostart removed."), RefreshAutostartStatus)));
        Row(table, "", tasks);
        Row(table, "", Hint(L.T("Die Tasks gelten für den Benutzer, der sie einrichtet, und laufen in dessen Sitzung – auf den Zielrechnern\r\nmuss das je Benutzer geschehen (z. B. per Anmeldeskript: BGInfo-Reloaded.exe --register-task).",
            "The tasks apply to the user who sets them up and run in that user's session – on the target computers\r\nthis must be done per user (e.g. via a logon script: BGInfo-Reloaded.exe --register-task).")));

        Heading(table, L.T("Werkzeuge", "Tools"));
        Row(table, "", Action(L.T("Vorschau als Bilddatei speichern…", "Save preview as image file…"), () =>
        {
            using var dialog = new SaveFileDialog { Filter = L.T("PNG-Bild (*.png)|*.png|JPEG-Bild (*.jpg)|*.jpg", "PNG image (*.png)|*.png|JPEG image (*.jpg)|*.jpg"), FileName = L.T("vorschau.png", "preview.png") };
            if (dialog.ShowDialog(this) == DialogResult.OK && ((!_dirty && _path != null) || Save(false)))
            {
                RunTool($"--preview \"{dialog.FileName}\" --config \"{_path}\"", L.T($"Vorschau gespeichert: {dialog.FileName}", $"Preview saved: {dialog.FileName}"));
            }
        }));
        Row(table, "", Action(L.T("Panel auf diesem Rechner ausblenden (bis „Einblenden“ oder zur nächsten Anmeldung)", "Hide the panel on this computer (until “Show” or the next sign-in)"), () =>
            RunTool("--hide" + (_path != null ? $" --config \"{_path}\"" : ""), L.T("Panel ausgeblendet.", "Panel hidden."))));
        Row(table, "", Action(L.T("Panel wieder einblenden", "Show the panel again"), () =>
            RunTool("--show" + (_path != null ? $" --config \"{_path}\"" : ""), L.T("Panel eingeblendet.", "Panel shown."))));
        Row(table, "", Action(L.T("Logdatei öffnen", "Open log file"), () => OpenWithShell(RunLog.LogFile)));
        Row(table, "", Action(L.T("Ordner mit Log, Cache und erzeugten Bildern öffnen", "Open folder with log, cache and generated images"), () => OpenWithShell(WallpaperState.StateDirectory)));
        Row(table, "", Hint(L.T("„Jetzt anwenden“ in der Symbolleiste setzt das Wallpaper sofort. Das Update selbst (--update, --update-source) und\r\n--list-tags gibt es nur auf der Kommandozeile; die Platzhalter zeigt der Reiter Inhalt.",
            "“Apply now” in the toolbar sets the wallpaper immediately. The update itself (--update, --update-source) and\r\n--list-tags are only available on the command line; the Content tab shows the placeholders.")));

        return ScrollPage(L.T("Autostart und Werkzeuge", "Autostart and tools"), table);
    }

    /// <summary>Reiter "Update": Selbst-Update aus einem Ordner und aus GitHub-Releases.</summary>
    private TabPage BuildUpdateTab()
    {
        var table = NewFormTable();
        Heading(table, L.T("Selbst-Update aus einem Ordner", "Self-update from a folder"));
        // Was die Gruppenrichtlinie vorgibt, zeigt das Feld gesperrt mit ihrem Wert; der Wert der Datei bleibt
        // unberuehrt (gesperrte Felder rufen ihren Setter nie auf).
        var updatePath = TextField(() => _policy.UpdatePath?.Value ?? _config.Update.Path ?? "", v => _config.Update.Path = string.IsNullOrWhiteSpace(v) ? null : v.Trim());
        updatePath.Width = 420;
        updatePath.PlaceholderText = L.T(@"z. B. \\fileserver.example.com\share\BGInfo-Reloaded   (leer = kein Update aus einem Ordner)", @"e.g. \\fileserver.example.com\share\BGInfo-Reloaded   (empty = no update from a folder)");
        var browseUpdate = new Button { Text = "…", AutoSize = true };
        browseUpdate.Click += (_, _) =>
        {
            using var dialog = new FolderBrowserDialog { Description = L.T("Ordner mit der aktuellen BGInfo-Reloaded.exe", "Folder with the current BGInfo-Reloaded.exe"), UseDescriptionForTitle = true };
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                updatePath.Text = dialog.SelectedPath;
            }
        };
        var updateRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        updateRow.Controls.Add(updatePath);
        updateRow.Controls.Add(browseUpdate);
        Row(table, L.T("Ordner mit den aktuellen Programmdateien", "Folder with the current program files"), updateRow);
        if (_policy.UpdatePath != null)
        {
            updatePath.ReadOnly = true;
            browseUpdate.Enabled = false;
            _tips.SetToolTip(updatePath, L.T($"Vorgegeben per Gruppenrichtlinie ({_policy.UpdatePath.Scope}) – der Ordner aus der Datei gilt nicht.", $"Set by group policy ({_policy.UpdatePath.Scope}) – the folder from the file does not apply."));
        }
        CheckBox PolicyCheck(string text, PolicyValue<bool>? policy, Func<bool> get, Action<bool> set,
            [CallerArgumentExpression(nameof(get))] string? getExpression = null)
        {
            var box = Check(text, () => policy?.Value ?? get(), set, getExpression);
            if (policy != null)
            {
                box.Enabled = false;
                box.Text += L.T($"  – Gruppenrichtlinie ({policy.Scope})", $"  – group policy ({policy.Scope})");
            }
            return box;
        }
        Row(table, "", PolicyCheck(L.T("Neueres von selbst holen (Ordner: bei jedem Lauf, sonst GitHub: höchstens alle 20 Stunden)", "Fetch anything newer automatically (folder: on every run, otherwise GitHub: at most every 20 hours)"), _policy.UpdateAuto, () => _config.Update.Auto, v => _config.Update.Auto = v));

        // Was geholt wird - die genauen Dateien stehen im Tooltip jedes Kaestchens.
        CheckBox UpdateOption(string text, string files, PolicyValue<bool>? policy, Func<bool> get, Action<bool> set,
            [CallerArgumentExpression(nameof(get))] string? getExpression = null)
        {
            var box = PolicyCheck(text, policy, get, set, getExpression);
            _tips.SetToolTip(box, files);
            return box;
        }
        Row(table, L.T("Aus dem Ordner holen", "Fetch from the folder"), UpdateOption(L.T("Programm  (Standard: an)", "Program  (default: on)"),
            L.T($"{FolderUpdater.MainExe}\r\nWird ersetzt, wenn im Ordner eine höhere Version liegt. Aktiv ab dem nächsten Lauf;\r\ndie vorherige Fassung bleibt bis dahin als {FolderUpdater.MainExe}.old liegen.",
                $"{FolderUpdater.MainExe}\r\nIs replaced if the folder holds a higher version. Active from the next run;\r\nuntil then the previous version remains as {FolderUpdater.MainExe}.old."),
            _policy.UpdateProgram, () => _config.Update.Program, v => _config.Update.Program = v));
        Row(table, "", UpdateOption(L.T("Editor  (Standard: an)", "Editor  (default: on)"),
            L.T($"{FolderUpdater.EditorExe}\r\nWird ersetzt, wenn im Ordner eine höhere Version liegt – aber nur auf Rechnern,\r\nauf denen der Editor schon neben der exe liegt. Er wird nirgends neu hingelegt.",
                $"{FolderUpdater.EditorExe}\r\nIs replaced if the folder holds a higher version – but only on computers\r\nwhere the editor already sits next to the exe. It is never placed anywhere new."),
            _policy.UpdateEditor, () => _config.Update.Editor, v => _config.Update.Editor = v));
        Row(table, "", UpdateOption(L.T("Konfiguration  (Standard: aus)", "Configuration  (default: off)"),
            L.T($"{AppConfig.FileName}\r\nWird neben die exe geholt, wenn die Datei im Ordner neuer ist (Änderungsdatum).\r\nDie vorherige bleibt als {AppConfig.FileName}.bak. Gilt ab dem nächsten Lauf.\r\nDie Datei im Ordner sollte denselben Update-Abschnitt enthalten – sonst endet der Abgleich mit ihr.",
                $"{AppConfig.FileName}\r\nIs fetched next to the exe if the file in the folder is newer (modification date).\r\nThe previous one remains as {AppConfig.FileName}.bak. Applies from the next run.\r\nThe file in the folder should contain the same update section – otherwise syncing ends with it."),
            _policy.UpdateConfig, () => _config.Update.Config, v => _config.Update.Config = v));
        Row(table, "", UpdateOption(L.T("Hintergrundbilder  (Standard: aus)", "Background images  (default: off)"),
            L.T($"{FolderUpdater.BackgroundPattern}  (z. B. background.jpg, background_3440x1440.jpg)\r\nund alle Dateien im Unterordner {FolderUpdater.BackgroundFolder}\\\r\nGeholt wird, was neuer ist oder noch fehlt. Nichts wird gelöscht.",
                $"{FolderUpdater.BackgroundPattern}  (e.g. background.jpg, background_3440x1440.jpg)\r\nand all files in the subfolder {FolderUpdater.BackgroundFolder}\\\r\nWhat is newer or still missing is fetched. Nothing is deleted."),
            _policy.UpdateBackgrounds, () => _config.Update.Backgrounds, v => _config.Update.Backgrounds = v));
        Row(table, "", Hint(L.T("Standard: nur BGInfo-Reloaded.exe und – wo vorhanden – BGInfo-Reloaded-Editor.exe.\r\nDie genauen Dateien zeigt jedes Kästchen, wenn die Maus darauf zeigt.\r\nOhne „Neueres von selbst holen“ geschieht alles nur mit BGInfo-Reloaded.exe --update.\r\nWer in den Ordner schreiben darf, bestimmt Programm und Konfiguration auf den Rechnern –\r\nSchreibrechte dort entsprechend einschränken.",
            "Default: only BGInfo-Reloaded.exe and – where present – BGInfo-Reloaded-Editor.exe.\r\nEach checkbox shows the exact files when the mouse points at it.\r\nWithout “Fetch anything newer automatically” everything happens only with BGInfo-Reloaded.exe --update.\r\nWhoever may write to the folder controls program and configuration on the computers –\r\nrestrict write permissions there accordingly.")));

        Heading(table, L.T("Selbst-Update aus GitHub-Releases", "Self-update from GitHub releases"));
        // Leer wird als "" gespeichert, nicht weggelassen - sonst kaeme beim Laden die Vorgabe zurueck.
        var updateRepo = TextField(() => _config.Update.Repo ?? "", v => _config.Update.Repo = v.Trim());
        updateRepo.Width = 420;
        updateRepo.PlaceholderText = L.T($"{UpdateConfig.DefaultRepo}   (leer = kein Update aus GitHub)", $"{UpdateConfig.DefaultRepo}   (empty = no update from GitHub)");
        _tips.SetToolTip(updateRepo, L.T($"Adresse des Repositorys (https://github.com/owner/name) oder kurz owner/name.\r\nAus dem höchsten Release mit Tag v<Version> oder {GitHubUpdater.ReleaseTagPrefix}v<Version> werden {FolderUpdater.MainExe} und – wo er schon neben der exe liegt – {FolderUpdater.EditorExe} geholt.\r\nEntspricht --update --repo …, nur zentral über die Konfiguration verteilbar.",
            $"Address of the repository (https://github.com/owner/name) or short owner/name.\r\nFrom the highest release tagged v<version> or {GitHubUpdater.ReleaseTagPrefix}v<version> {FolderUpdater.MainExe} and – where it already sits next to the exe – {FolderUpdater.EditorExe} are fetched.\r\nCorresponds to --update --repo …, just distributable centrally via the configuration."));
        var syncRepo = new Button { Text = "\uE895", Font = SyncIconFont(), AutoSize = true, Margin = new Padding(6, 0, 0, 0) };
        _tips.SetToolTip(syncRepo, L.T("Jetzt aus GitHub aktualisieren: das höchste Release von BGInfo-Reloaded in diesem Repository prüfen und,\r\nwenn es neuer ist, das Programm (und den Editor) holen. Danach bietet die Meldung den Neustart an.",
            "Update from GitHub now: check the highest BGInfo-Reloaded release in this repository and,\r\nif it is newer, fetch the program (and the editor). Afterwards the message offers a restart."));
        syncRepo.Click += (_, _) => UpdateFromGitHub(updateRepo.Text);
        var defaultRepo = new Button { Text = L.T("Vorgabe", "Default"), AutoSize = true, Margin = new Padding(6, 0, 0, 0) };
        _tips.SetToolTip(defaultRepo, L.T($"Das Release-Repository dieses Programms eintragen:\r\n{UpdateConfig.DefaultRepo}", $"Enter the release repository of this program:\r\n{UpdateConfig.DefaultRepo}"));
        defaultRepo.Click += (_, _) => updateRepo.Text = UpdateConfig.DefaultRepo;
        var repoRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        repoRow.Controls.Add(updateRepo);
        repoRow.Controls.Add(syncRepo);
        repoRow.Controls.Add(defaultRepo);
        Row(table, L.T("GitHub-Repository", "GitHub repository"), repoRow);
        Row(table, "", Hint(L.T("Benutzt mit dem Knopf daneben, mit „Aktualisieren“ in der Leiste und mit BGInfo-Reloaded.exe --update (diese beiden nur,\r\nwenn oben kein Ordner eingetragen ist) – und mit „Neueres von selbst holen“ automatisch höchstens alle 20 Stunden.\r\nDie Dateien aus GitHub sind nicht signiert. Ein privates Repository ist ohne Anmeldung nicht erreichbar.",
            "Used with the button next to it, with “Update” in the toolbar and with BGInfo-Reloaded.exe --update (these two only if no\r\nfolder is entered above) – and with “Fetch anything newer automatically” automatically at most every 20 hours.\r\nThe files from GitHub are not signed. A private repository cannot be reached without sign-in.")));

        return ScrollPage(L.T("Update", "Update"), table);
    }

    /// <summary>Reiter "Betrieb": Inventar-Bericht, Sperrbildschirm, Abrufe per HTTP, Terminalserver-Modus.</summary>
    private TabPage BuildOperationsTab()
    {
        var table = NewFormTable();
        Button Action(string text, Action action) => ActionButton(text, action);

        Heading(table, L.T("Inventar-Bericht", "Inventory report"));
        var reportLocal = Check(L.T("Bei jedem Lauf lokal ablegen (für einen Inventar-Agent)", "Store locally on every run (for an inventory agent)"), () => _config.Report.Local, v => _config.Report.Local = v);
        _tips.SetToolTip(reportLocal, L.T($"{InventoryReport.LocalDirectory}\\<SID des Benutzers>.json\r\nJeder Benutzer schreibt seine eigene Datei; wer die Daten übernimmt, nimmt die jüngste.\r\nInhalt: alle Platzhalter, eigene Felder, Laufwerke und – wenn unten an – die Panel-Zeilen.",
            $"{InventoryReport.LocalDirectory}\\<SID of the user>.json\r\nEach user writes their own file; whoever collects the data takes the newest.\r\nContent: all placeholders, custom fields, drives and – if switched on below – the panel lines."));
        Row(table, "", reportLocal);
        var reportPath = TextField(() => _config.Report.Path ?? "", v => _config.Report.Path = string.IsNullOrWhiteSpace(v) ? null : v.Trim());
        reportPath.Width = 420;
        reportPath.PlaceholderText = L.T(@"z. B. \\fileserver.example.com\share\inventar   (leer = nicht)", @"e.g. \\fileserver.example.com\share\inventory   (empty = no)");
        var browseReport = new Button { Text = "…", AutoSize = true };
        browseReport.Click += (_, _) =>
        {
            using var dialog = new FolderBrowserDialog { Description = L.T("Ordner für die Inventar-Berichte (je Rechner eine Datei)", "Folder for the inventory reports (one file per computer)"), UseDescriptionForTitle = true };
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                reportPath.Text = dialog.SelectedPath;
            }
        };
        var reportRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        reportRow.Controls.Add(reportPath);
        reportRow.Controls.Add(browseReport);
        Row(table, L.T("Zusätzlich in diesen Ordner", "Additionally to this folder"), reportRow);
        Row(table, L.T("Format im Ordner", "Format in the folder"), Combo(new[]
        {
            (ReportFormat.Json, L.T("JSON – <Rechner>.json", "JSON – <computer>.json")),
            (ReportFormat.Csv, L.T("CSV – <Rechner>.csv (Name;Wert, für Excel)", "CSV – <computer>.csv (name;value, for Excel)"))
        }, () => _config.Report.Format, v => _config.Report.Format = v));
        Row(table, "", Check(L.T("Panel-Zeilen mitgeben (so, wie sie angezeigt werden)", "Include the panel lines (as they are displayed)"), () => _config.Report.Panel, v => _config.Report.Panel = v));
        Row(table, "", Action(L.T("Bericht dieses Rechners speichern…", "Save this computer's report…"), () =>
        {
            using var dialog = new SaveFileDialog { Filter = "JSON (*.json)|*.json|CSV (*.csv)|*.csv", FileName = "inventory.json" };
            if (dialog.ShowDialog(this) == DialogResult.OK && ((!_dirty && _path != null) || Save(false)))
            {
                RunTool($"--export-inventory \"{dialog.FileName}\" --config \"{_path}\"", L.T($"Inventar-Bericht gespeichert: {dialog.FileName}", $"Inventory report saved: {dialog.FileName}"));
            }
        }));
        Row(table, "", Hint(L.T("Die Werte stammen aus dem Benutzerkontext – sie sind selbst gemeldet, nicht manipulationssicher.\r\nIn den Ordner müssen alle Benutzer schreiben dürfen; je Rechner wird die Datei bei jedem Lauf ersetzt.",
            "The values come from the user context – they are self-reported, not tamper-proof.\r\nAll users must be allowed to write to the folder; per computer the file is replaced on every run.")));

        Heading(table, L.T("Sperrbildschirm", "Lock screen"));
        var lockProfile = TextField(() => _config.LockScreen?.Profile ?? "", v =>
        {
            _config.LockScreen ??= new LockScreenConfig();
            _config.LockScreen.Profile = string.IsNullOrWhiteSpace(v) ? null : v.Trim();
        });
        lockProfile.PlaceholderText = L.T("leer = Profil des Rechners", "empty = the computer's profile");
        Row(table, L.T("Profil", "Profile"), lockProfile);
        // Gaengige Aufloesungen zur Auswahl; das Feld bleibt beschreibbar, damit andere Werte aus der Datei erhalten bleiben.
        var lockResolution = Key(new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, Width = 140 }, "lockScreen.resolution");
        lockResolution.Items.AddRange(CommonResolutions);
        _loaders.Add(() => lockResolution.Text = _config.LockScreen?.Resolution ?? "1920x1080");
        void StoreLockResolution()
        {
            if (_loading)
            {
                return;
            }
            _config.LockScreen ??= new LockScreenConfig();
            var text = lockResolution.Text.Trim();
            _config.LockScreen.Resolution = text.Length == 0 ? "1920x1080" : text;
            Changed();
        }
        lockResolution.TextChanged += (_, _) => StoreLockResolution();
        lockResolution.SelectedIndexChanged += (_, _) => StoreLockResolution();
        var screen = Screen.PrimaryScreen?.Bounds.Size;
        _tips.SetToolTip(lockResolution, L.T("Breite x Höhe in Pixeln, in der das Sperrbild gerendert wird – auswählen oder eintragen (z. B. 1920x1080)."
                + (screen is { } own ? $"\r\nBildschirm dieses Rechners: {own.Width}x{own.Height}" : ""),
            "Width x height in pixels at which the lock screen image is rendered – choose or enter (e.g. 1920x1080)."
                + (screen is { } own2 ? $"\r\nScreen of this computer: {own2.Width}x{own2.Height}" : "")));
        Row(table, L.T("Auflösung", "Resolution"), lockResolution);
        Row(table, L.T("Skalierung in %", "Scaling in %"), Number(50, 500, () => _config.LockScreen?.Scaling ?? 100, v =>
        {
            _config.LockScreen ??= new LockScreenConfig();
            _config.LockScreen.Scaling = (int)v;
        }));
        Row(table, "", Action(L.T("Vorschau des Sperrbildschirms speichern…", "Save lock screen preview…"), () =>
        {
            using var dialog = new SaveFileDialog { Filter = L.T("PNG-Bild (*.png)|*.png|JPEG-Bild (*.jpg)|*.jpg", "PNG image (*.png)|*.png|JPEG image (*.jpg)|*.jpg"), FileName = L.T("sperrbildschirm.png", "lockscreen.png") };
            if (dialog.ShowDialog(this) == DialogResult.OK && ((!_dirty && _path != null) || Save(false)))
            {
                RunTool($"--lockscreen --preview \"{dialog.FileName}\" --config \"{_path}\"", L.T($"Vorschau gespeichert: {dialog.FileName}", $"Preview saved: {dialog.FileName}"));
            }
        }));
        Row(table, "", Hint(L.T("Eingerichtet wird je Rechner in einer Konsole „Als Administrator“: BGInfo-Reloaded.exe --register-lockscreen-task --config <Datei>\r\n(Task als SYSTEM, beim Systemstart und alle 60 Minuten; die Konfiguration muss für das Computerkonto lesbar sein).\r\nWindows wertet das Sperrbild nur in Enterprise/Education (bzw. neueren Pro-Fassungen) aus; eine Gruppenrichtlinie für das Sperrbild hat Vorrang.\r\nPlatzhalter wie {username} zeigen dort SYSTEM.",
            "Set up per computer in a console “As administrator”: BGInfo-Reloaded.exe --register-lockscreen-task --config <file>\r\n(task as SYSTEM, at system start and every 60 minutes; the configuration must be readable for the computer account).\r\nWindows only evaluates the lock screen image in Enterprise/Education (or newer Pro editions); a group policy for the lock screen image takes precedence.\r\nPlaceholders like {username} show SYSTEM there.")));

        Heading(table, L.T("Abrufe per HTTP ({http:…})", "Requests via HTTP ({http:…})"));
        var windowsAuth = TextField(() => string.Join(", ", _config.Http?.WindowsAuth ?? new List<string>()), v =>
        {
            var hosts = v.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
            _config.Http ??= new HttpConfig();
            _config.Http.WindowsAuth = hosts.Count > 0 ? hosts : null;
        });
        windowsAuth.Width = 420;
        windowsAuth.PlaceholderText = L.T("z. B. cmdb.firma.local, *.firma.local   (leer = nie)", "e.g. cmdb.firma.local, *.firma.local   (empty = never)");
        Row(table, L.T("Windows-Anmeldung an", "Windows sign-in to"), windowsAuth);
        Row(table, L.T("Zeitlimit in Sekunden", "Timeout in seconds"), Number(1, 120, () => _config.Http?.TimeoutSeconds ?? 10, v =>
        {
            _config.Http ??= new HttpConfig();
            _config.Http.TimeoutSeconds = (int)v;
        }));
        Row(table, "", Hint(L.T("Nur an diese Hosts geht die Anmeldung des Benutzers (Kerberos/NTLM), an alle anderen nie. Ist eine Quelle nicht erreichbar,\r\ngilt der zuletzt gelesene Wert. Beispiel: {http:https://cmdb.firma.local/api/pc/{hostname}|$.owner}",
            "The user's sign-in (Kerberos/NTLM) goes only to these hosts, never to any other. If a source cannot be reached,\r\nthe last value read applies. Example: {http:https://cmdb.firma.local/api/pc/{hostname}|$.owner}")));

        Heading(table, L.T("Windows-Ereignisprotokoll", "Windows event log"));
        Row(table, L.T("Einträge schreiben", "Write entries"), Combo(new[]
        {
            (EventLogLevel.Off, L.T("nie", "never")),
            (EventLogLevel.Error, L.T("bei Fehlern", "on errors")),
            (EventLogLevel.Warning, L.T("bei Fehlern, Warnungen und Updates", "on errors, warnings and updates")),
            (EventLogLevel.Information, L.T("bei jedem Lauf", "on every run"))
        }, () => _config.EventLog.Level, v => _config.EventLog.Level = v));
        var eventSource = new Label { AutoSize = true, Margin = new Padding(3, 6, 3, 3) };
        eventSource.Text = EventLogWriter.IsRegistered()
            ? L.T("Ereignisquelle auf diesem Rechner eingetragen.", "Event source registered on this computer.")
            : L.T("Ereignisquelle auf diesem Rechner nicht eingetragen – Einträge erscheinen trotzdem, nur mit Hinweis der Ereignisanzeige.",
                "Event source not registered on this computer – entries appear anyway, only with a note from Event Viewer.");
        Row(table, L.T("Zustand", "Status"), eventSource);
        Row(table, "", Hint(L.T("Protokoll „Anwendung“, Quelle „BGInfo-Reloaded“, je Lauf höchstens ein Eintrag: ID 3 Fehler, ID 2 Warnungen, ID 1 ohne Befund, ID 10 Update eingespielt.\r\n" +
            "Sauber angezeigt werden die Einträge mit eingetragener Quelle: als Administrator BGInfo-Reloaded.exe --register-eventlog\r\n" +
            "(geschieht auch bei --register-service und --register-lockscreen-task). So fallen Probleme in einem zentralen Monitoring auf.",
            "Log \"Application\", source \"BGInfo-Reloaded\", at most one entry per run: ID 3 errors, ID 2 warnings, ID 1 without findings, ID 10 update installed.\r\n" +
            "Entries are displayed cleanly once the source is registered: as administrator BGInfo-Reloaded.exe --register-eventlog\r\n" +
            "(also happens with --register-service and --register-lockscreen-task). This way problems show up in a central monitoring.")));

        Heading(table, L.T("Terminalserver-Modus (Dienst)", "Terminal server mode (service)"));
        TerminalServerConfig Ts() => _config.TerminalServer ??= new TerminalServerConfig();
        Row(table, L.T("Alle Sitzungen neu rendern alle (Minuten)", "Re-render all sessions every (minutes)"), Number(0, 1440, () => _config.TerminalServer?.RefreshMinutes ?? 30, v => Ts().RefreshMinutes = (int)v));
        Row(table, L.T("Höchstens gleichzeitig", "At most simultaneously"), Number(1, 32, () => _config.TerminalServer?.MaxParallel ?? 4, v => Ts().MaxParallel = (int)v));
        Row(table, L.T("Trotzdem erlauben", "Allow anyway"), Check(L.T("Sperrbildschirm (--lockscreen)", "Lock screen (--lockscreen)"), () => _config.TerminalServer?.LockScreen ?? false, v => Ts().LockScreen = v));
        Row(table, "", Check(L.T("Startmenü-Verknüpfungen je Benutzer (--register-shortcut)", "Start menu shortcuts per user (--register-shortcut)"), () => _config.TerminalServer?.Shortcuts ?? false, v => Ts().Shortcuts = v));
        Row(table, "", Check(L.T("Autostart je Benutzer (--register-task, --watch)", "Autostart per user (--register-task, --watch)"), () => _config.TerminalServer?.UserAutostart ?? false, v => Ts().UserAutostart = v));
        Row(table, "", Check(L.T("Selbst-Update in jeder Sitzung (sonst nur der Dienst)", "Self-update in every session (otherwise only the service)"), () => _config.TerminalServer?.SessionUpdate ?? false, v => Ts().SessionUpdate = v));
        Row(table, "", Check(L.T("Inventar-Bericht in jeder Sitzung (sonst nur der Dienst)", "Inventory report in every session (otherwise only the service)"), () => _config.TerminalServer?.SessionInventory ?? false, v => Ts().SessionInventory = v));
        var serviceState = new Label { AutoSize = true, Margin = new Padding(3, 6, 3, 3) };
        void RefreshServiceState() => serviceState.Text = TerminalServer.IsServiceInstalled()
            ? L.T($"Dienst eingerichtet: {TerminalServer.InstalledCommand()}", $"Service set up: {TerminalServer.InstalledCommand()}")
            : L.T("Dienst auf diesem Rechner nicht eingerichtet – die Einstellungen wirken erst mit ihm.", "Service not set up on this computer – the settings only take effect with it.");
        RefreshServiceState();
        Row(table, L.T("Zustand", "Status"), serviceState);
        Row(table, "", Hint(L.T("Für Terminalserver (RDS, Citrix): ein Dienst (SYSTEM) bedient alle Sitzungen – bei Anmelden, Wiederverbinden und im Intervall.\r\n" +
            "Er startet je Sitzung kurz BGInfo-Reloaded.exe, ermittelt die Werte des Rechners nur einmal und braucht keinen Task je Benutzer.\r\n" +
            "Einrichten als Administrator: BGInfo-Reloaded.exe --register-service --config <Datei>   ·   entfernen: --unregister-service\r\n" +
            "Solange der Dienst eingerichtet ist, gelten die Kästchen oben; ohne Haken ist das jeweils abgeschaltet.",
            "For terminal servers (RDS, Citrix): a service (SYSTEM) serves all sessions – at sign-in, reconnect and at the interval.\r\n" +
            "It briefly starts BGInfo-Reloaded.exe per session, determines the computer's values only once and needs no task per user.\r\n" +
            "Set up as administrator: BGInfo-Reloaded.exe --register-service --config <file>   ·   remove: --unregister-service\r\n" +
            "As long as the service is set up, the checkboxes above apply; unchecked, the respective feature is switched off.")));

        return ScrollPage(L.T("Betrieb", "Operations"), table);
    }

    /// <summary>Auswahl fuer lockScreen.resolution (HD, WXGA, HD+, Full HD, WUXGA, QHD, WQXGA, UWQHD, 4K).</summary>
    private static readonly object[] CommonResolutions =
        { "1280x720", "1366x768", "1600x900", "1920x1080", "1920x1200", "2560x1440", "2560x1600", "3440x1440", "3840x2160" };

    private static Button ActionButton(string text, Action action)
    {
        var button = new Button { Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(6, 3, 6, 3) };
        button.Click += (_, _) => action();
        return button;
    }

    /// <summary>Fuehrt BGInfo-Reloaded.exe neben dem Editor mit den Argumenten aus und meldet das Ergebnis in der Fusszeile.</summary>
    private async void RunTool(string arguments, string successText, Action? done = null)
    {
        var exe = Path.Combine(Path.GetDirectoryName(Environment.ProcessPath) ?? "", "BGInfo-Reloaded.exe");
        if (!File.Exists(exe))
        {
            MessageBox.Show(this, L.T($"BGInfo-Reloaded.exe wurde nicht neben dem Editor gefunden:\r\n{exe}", $"BGInfo-Reloaded.exe was not found next to the editor:\r\n{exe}"), AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        try
        {
            _status.Text = L.T("BGInfo-Reloaded.exe läuft…", "BGInfo-Reloaded.exe is running…");
            using var process = Process.Start(new ProcessStartInfo(exe, arguments) { UseShellExecute = false })
                ?? throw new InvalidOperationException(L.T("Prozess konnte nicht gestartet werden.", "Process could not be started."));
            await process.WaitForExitAsync();
            _status.Text = process.ExitCode == 0
                ? successText
                : L.T($"BGInfo-Reloaded.exe meldet einen Fehler (Exit-Code {process.ExitCode}). Details: {RunLog.LogFile}", $"BGInfo-Reloaded.exe reports an error (exit code {process.ExitCode}). Details: {RunLog.LogFile}");
            done?.Invoke();
        }
        catch (Exception ex)
        {
            _status.Text = L.T($"Aufruf fehlgeschlagen: {ex.Message}", $"Call failed: {ex.Message}");
        }
    }

    private void OpenWithShell(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _status.Text = L.T($"Öffnen fehlgeschlagen: {ex.Message}", $"Opening failed: {ex.Message}");
        }
    }

    // ------------------------------------------------------------------ Namen der Optionen in der Datei

    /// <summary>Eingabefeld -> Name der Option in der Konfigurationsdatei (z. B. report.local); ApplyOptionKeys haengt ihn an den Tooltip.</summary>
    private readonly List<(Control Control, string Key)> _optionKeys = new();

    private static readonly Regex ConfigPathPattern = new(@"_config\.([A-Z]\w*(?:\??\.[A-Z]\w*)*)", RegexOptions.CultureInvariant);

    /// <summary>
    /// Name der Option aus dem Getter eines Eingabefelds: "() => _config.LockScreen?.Profile ?? """ wird zu
    /// "lockScreen.profile" (camelCase wie AppConfig.JsonOptions). Ohne _config.… im Getter null.
    /// </summary>
    internal static string? OptionKeyFrom(string? getter)
    {
        var match = getter == null ? null : ConfigPathPattern.Match(getter);
        if (match is not { Success: true })
        {
            return null;
        }
        return string.Join(".", match.Groups[1].Value.Replace("?", "").Split('.').Select(part => char.ToLowerInvariant(part[0]) + part[1..]));
    }

    private T Key<T>(T control, string? key) where T : Control
    {
        if (!string.IsNullOrEmpty(key))
        {
            _optionKeys.Add((control, key));
        }
        return control;
    }

    /// <summary>Haengt an den Tooltip jedes Eingabefelds an, wie die Option in der Datei heisst - nach dem Aufbau aller Reiter.</summary>
    private void ApplyOptionKeys()
    {
        // Die Felder der Zeilen im Reiter Inhalt gelten je Eintrag von "items".
        Key(_itemLabel, "items[].label / section / block");
        Key(_itemValue, "items[].value / qr / image");
        Key(_itemSplit, "items[].split");
        Key(_itemBar, "items[].bar");
        Key(_itemHide, "items[].hideIfEmpty");
        Key(_itemSeparator, "items[].separator");
        Key(_itemQrSize, "items[].size");
        Key(_itemUrlEncode, "items[].urlEncode");
        Key(_itemImageHeight, "items[].height");
        Key(_itemImageAlign, "items[].align");
        Key(_itemOnlyOn, "items[].onlyOn");
        Key(_itemNotOn, "items[].notOn");
        Key(_itemWhen, "items[].when");
        Key(_itemColorWhen, "items[].colorWhen");
        // Tabellen: die Spalten heissen wie die Eigenschaften in der Datei - der Name steht im Tooltip der Spaltenueberschrift.
        foreach (var (grid, prefix) in new[] { (_overlays, "overlays[]"), (_zones, "zones[]"), (_layouts, "monitors.layouts[]") })
        {
            foreach (DataGridViewColumn column in grid.Columns)
            {
                var line = L.T($"In der Datei: {prefix}.{column.Name}", $"In the file: {prefix}.{column.Name}");
                column.ToolTipText = string.IsNullOrEmpty(column.ToolTipText) ? line : column.ToolTipText + "\r\n\r\n" + line;
            }
        }
        foreach (var (control, key) in _optionKeys)
        {
            var tip = _tips.GetToolTip(control);
            var line = L.T($"In der Datei: {key}", $"In the file: {key}");
            _tips.SetToolTip(control, string.IsNullOrEmpty(tip) ? line : tip + "\r\n\r\n" + line);
        }
    }

    // ------------------------------------------------------------------ Bausteine fuer Eingabefelder

    private static TableLayoutPanel NewFormTable()
    {
        var table = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Padding = new Padding(12) };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return table;
    }

    private TabPage ScrollPage(string title, Control content)
    {
        var page = new TabPage(title) { AutoScroll = true };
        page.Controls.Add(content);
        // Klick auf eine freie Stelle uebernimmt die Eingabe des Felds, in dem gerade getippt wird.
        void Commit(object? sender, MouseEventArgs e)
        {
            if (ActiveControl is { } active && active.ContainsFocus)
            {
                Validate();
                page.Focus();
            }
        }
        page.MouseDown += Commit;
        content.MouseDown += Commit;
        return page;
    }

    private static void Row(TableLayoutPanel table, string caption, Control control)
    {
        table.Controls.Add(new Label { Text = caption, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 7, 14, 7) });
        control.Anchor = AnchorStyles.Left;
        if (control.Margin == new Padding(3))
        {
            control.Margin = new Padding(3, 4, 3, 4);
        }
        table.Controls.Add(control);
    }

    private void Heading(TableLayoutPanel table, string text)
    {
        var label = new Label { Text = text, AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(3, 14, 3, 6) };
        table.Controls.Add(label);
        table.SetColumnSpan(label, 2);
    }

    private static Label Hint(string text) => new() { Text = text, AutoSize = true, ForeColor = SystemColors.GrayText };

    private NumericUpDown Number(decimal min, decimal max, Func<decimal> get, Action<decimal> set, int decimals = 0,
        [CallerArgumentExpression(nameof(get))] string? getExpression = null)
    {
        var box = Key(new NumericUpDown { Minimum = min, Maximum = max, DecimalPlaces = decimals, Width = 110 }, OptionKeyFrom(getExpression));
        _loaders.Add(() => box.Value = Math.Clamp(get(), min, max));
        box.ValueChanged += (_, _) =>
        {
            if (!_loading)
            {
                set(box.Value);
                Changed();
            }
        };
        // Schon beim Tippen uebernehmen - ValueChanged kommt erst, wenn das Feld verlassen wird. Die
        // Vorschau rendert dann kurz nach der letzten Eingabe (SchedulePreview).
        box.TextChanged += (_, _) =>
        {
            if (!_loading && decimal.TryParse(box.Text, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.CurrentCulture, out var typed)
                && typed >= min && typed <= max)
            {
                set(Math.Round(typed, decimals));
                Changed();
            }
        };
        return box;
    }

    /// <summary>Schieberegler mit Klartext daneben - fuer Werte, die man am besten nach Augenmass an der Vorschau einstellt.</summary>
    private Control Slider(int min, int max, int step, Func<int, string> describe, Func<int> get, Action<int> set,
        [CallerArgumentExpression(nameof(get))] string? getExpression = null)
    {
        var bar = Key(new TrackBar { Minimum = min, Maximum = max, TickFrequency = step * 2, SmallChange = step, LargeChange = step * 2, Width = 260, AutoSize = false, Height = LogicalToDeviceUnits(30) },
            OptionKeyFrom(getExpression));
        var text = new Label { AutoSize = true, Margin = new Padding(6, 7, 3, 0) };
        _loaders.Add(() =>
        {
            bar.Value = Math.Clamp(get(), min, max);
            text.Text = describe(bar.Value);
        });
        bar.ValueChanged += (_, _) =>
        {
            text.Text = describe(bar.Value);
            if (!_loading)
            {
                // Auf die Schrittweite einrasten, damit auch mit der Maus runde Werte entstehen.
                var snapped = (int)Math.Round(bar.Value / (double)step) * step;
                if (snapped != bar.Value)
                {
                    bar.Value = Math.Clamp(snapped, min, max);
                    return;
                }
                set(bar.Value);
                Changed();
            }
        };
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        row.Controls.Add(bar);
        row.Controls.Add(text);
        return row;
    }

    private ComboBox Combo<T>((T Value, string Text)[] options, Func<T> get, Action<T> set,
        [CallerArgumentExpression(nameof(get))] string? getExpression = null) where T : struct
    {
        var box = Key(new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 420 }, OptionKeyFrom(getExpression));
        box.Items.AddRange(options.Select(o => (object)o.Text).ToArray());
        _loaders.Add(() => box.SelectedIndex = Math.Max(0, Array.FindIndex(options, o => EqualityComparer<T>.Default.Equals(o.Value, get()))));
        box.SelectedIndexChanged += (_, _) =>
        {
            if (!_loading && box.SelectedIndex >= 0)
            {
                set(options[box.SelectedIndex].Value);
                Changed();
            }
        };
        return box;
    }

    private CheckBox Check(string text, Func<bool> get, Action<bool> set, [CallerArgumentExpression(nameof(get))] string? getExpression = null)
    {
        var box = Key(new CheckBox { Text = text, AutoSize = true }, OptionKeyFrom(getExpression));
        _loaders.Add(() => box.Checked = get());
        box.CheckedChanged += (_, _) =>
        {
            if (!_loading)
            {
                set(box.Checked);
                Changed();
            }
        };
        return box;
    }

    private TextBox TextField(Func<string> get, Action<string> set, [CallerArgumentExpression(nameof(get))] string? getExpression = null)
    {
        var box = Key(new TextBox { Width = 260 }, OptionKeyFrom(getExpression));
        _loaders.Add(() => box.Text = get());
        box.TextChanged += (_, _) =>
        {
            if (!_loading)
            {
                set(box.Text);
                Changed();
            }
        };
        return box;
    }

    /// <summary>Farbfeld: zeigt die Farbe, ein Klick oeffnet den Farbdialog. Eine vorhandene Deckkraft bleibt erhalten.</summary>
    private Button ColorButton(Func<string> get, Action<string> set, [CallerArgumentExpression(nameof(get))] string? getExpression = null)
    {
        var button = Key(new Button { Width = 130, Height = 28, FlatStyle = FlatStyle.Flat }, OptionKeyFrom(getExpression));
        void Show()
        {
            var color = SafeColor(get());
            button.BackColor = Color.FromArgb(255, color);
            button.ForeColor = color.GetBrightness() > 0.55f ? Color.Black : Color.White;
            button.Text = get();
        }

        _loaders.Add(Show);
        button.Click += (_, _) =>
        {
            var current = SafeColor(get());
            using var dialog = new ColorDialog { Color = Color.FromArgb(255, current), FullOpen = true };
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var hadAlpha = get().Trim().TrimStart('#').Length == 8;
                set(ToHex(dialog.Color, hadAlpha ? current.A : null));
                Show();
                Changed();
            }
        };
        return button;
    }

    private static Color SafeColor(string hex)
    {
        try
        {
            return WallpaperRenderer.ParseColor(hex, "");
        }
        catch
        {
            return Color.Gray; // ungueltiger Wert aus einer von Hand bearbeiteten Datei
        }
    }

    private static string ToHex(Color color, int? alpha) =>
        $"#{color.R:X2}{color.G:X2}{color.B:X2}" + (alpha is { } a ? $"{a:X2}" : "");

    // ------------------------------------------------------------------ Zeilen des Panels

    private static string Describe(ItemConfig item)
    {
        var text = DescribeContent(item);
        if (item.HasFilter)
        {
            var filters = new List<string>();
            if (item.OnlyOn is { Count: > 0 }) filters.Add(L.T("nur auf ", "only on ") + string.Join(", ", item.OnlyOn));
            if (item.NotOn is { Count: > 0 }) filters.Add(L.T("nicht auf ", "not on ") + string.Join(", ", item.NotOn));
            if (!string.IsNullOrWhiteSpace(item.When)) filters.Add(L.T("wenn ", "if ") + item.When);
            text += $"   [{string.Join("; ", filters)}]";
        }
        if (item.ColorWhen is { Count: > 0 } rules)
        {
            text += rules.Count == 1 ? L.T("   [1 Farbregel]", "   [1 color rule]") : L.T($"   [{rules.Count} Farbregeln]", $"   [{rules.Count} color rules]");
        }
        return text;
    }

    /// <summary>Kurzfassung von "colorWhen" fuer das Anzeigefeld: "{percent} > 90 → Wert #FF5050, Balken #FF5050; …".</summary>
    private static string DescribeColorRules(List<ColorRule>? rules)
    {
        if (rules is not { Count: > 0 })
        {
            return "";
        }
        static string Rule(ColorRule rule)
        {
            var targets = new List<string>();
            if (!string.IsNullOrWhiteSpace(rule.Color)) targets.Add(L.T("Wert ", "value ") + rule.Color);
            if (!string.IsNullOrWhiteSpace(rule.BarColor)) targets.Add(L.T("Balken ", "bar ") + rule.BarColor);
            if (!string.IsNullOrWhiteSpace(rule.LabelColor)) targets.Add(L.T("Bezeichnung ", "label ") + rule.LabelColor);
            return $"{rule.When} → {string.Join(", ", targets)}";
        }
        return string.Join(";   ", rules.Select(Rule));
    }

    /// <summary>Regeln der ausgewaehlten Zeile im Dialog bearbeiten.</summary>
    private void EditColorRules()
    {
        var item = SelectedItem;
        if (item == null || IsLockedItem(_items.SelectedIndex) || !(item.Drives || item is { Section: null, IsGap: false, IncludeItems: false, Block: null, EndBlock: false }))
        {
            return;
        }
        using var dialog = new ColorRulesDialog(item.ColorWhen?.Select(rule => rule.Clone()), item.Drives);
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }
        item.ColorWhen = dialog.Rules;
        _itemColorWhen.Text = DescribeColorRules(item.ColorWhen);
        _loading = true;
        var shown = _items.SelectedIndex;
        _items.Items[shown] = DescribeAt(shown);
        _items.SetSelected(shown, true);
        _loading = false;
        Changed();
        ScheduleCurrentValues();
    }

    /// <summary>Welche Farbregel auf diesem Rechner greift - fuer "Aktueller Wert".</summary>
    private static string ShowColorRule(ItemConfig item, ColorRule? match) =>
        item.ColorWhen is not { Count: > 0 } ? ""
        : match == null ? L.T("   [Farbe: keine Regel trifft zu]", "   [color: no rule matches]")
        : L.T($"   [Farbe: Regel {item.ColorWhen.IndexOf(match) + 1} – {match.When}]", $"   [color: rule {item.ColorWhen.IndexOf(match) + 1} – {match.When}]");

    /// <summary>Wie tief der Eintrag in Bloecken steckt - nur fuer die Einrueckung in der Liste.</summary>
    private int BlockDepth(int index)
    {
        var depth = 0;
        for (var i = 0; i < index; i++)
        {
            depth += _config.Items[i].Block != null ? 1 : _config.Items[i].EndBlock ? -1 : 0;
        }
        if (_config.Items[index].EndBlock)
        {
            depth--;
        }
        return Math.Max(0, depth);
    }

    private string DescribeAt(int index) => new string(' ', BlockDepth(index) * 6) + Describe(_config.Items[index]) + SharedSuffix(_config.Items[index]);

    private static string DescribeContent(ItemConfig item)
    {
        if (item.EndBlock)
        {
            return L.T("└ Blockende", "└ End of block");
        }
        if (item.Block != null)
        {
            return $"┌ Block {item.Block}".TrimEnd() + (item.HasFilter ? "" : L.T("   (ohne Bedingung – immer sichtbar)", "   (no condition – always visible)"));
        }
        if (item.IncludeItems)
        {
            return L.T("      (Zeilen der zentralen Datei)", "      (lines of the central file)");
        }
        if (item.Separator)
        {
            return L.T("      ──────── (Trennstrich)", "      ──────── (separator)");
        }
        if (item.Spacer)
        {
            return L.T("      (Leerraum)", "      (space)");
        }
        if (item.Section != null)
        {
            return $"■ {item.Section}";
        }
        if (item.Image != null)
        {
            return L.T($"      ▨ Bild:  {item.Image}   ({item.Height ?? ItemConfig.DefaultImageHeight} px, ", $"      ▨ Image:  {item.Image}   ({item.Height ?? ItemConfig.DefaultImageHeight} px, ")
                + (ImageAlignChoices.First(choice => choice.Value == (item.Align ?? ImageAlign.Center)).Text.ToLowerInvariant()) + ")";
        }
        if (item.Qr != null)
        {
            return L.T("      ▣ QR-Code", "      ▣ QR code") + $"{(string.IsNullOrWhiteSpace(item.Label) ? "" : L.T($" „{item.Label}“", $" “{item.Label}”"))}:  {item.Qr}"
                + (item.UrlEncode ? L.T("   (URL-kodiert)", "   (URL-encoded)") : "") + (item.HideIfEmpty ? L.T("   (nur wenn vorhanden)", "   (only if present)") : "");
        }
        if (item.Drives)
        {
            return L.T("      Laufwerke – eine Zeile je Festplatte", "      Drives – one line per disk")
                + (item.Label != null || item.Value != null ? $":  {item.Label}  →  {item.Value}" : "")
                + (string.IsNullOrWhiteSpace(item.Bar) ? "" : L.T("   (Balken)", "   (bar)"));
        }
        return $"      {item.Label}:  {item.Value}" + (item.HideIfEmpty ? L.T("   (nur wenn vorhanden)", "   (only if present)") : "") + (string.IsNullOrEmpty(item.Split) ? "" : L.T("   (geteilt)", "   (split)")) + (string.IsNullOrWhiteSpace(item.Bar) ? "" : L.T("   (Balken)", "   (bar)"));
    }

    private void RefreshItems(int select)
    {
        var wasLoading = _loading;
        _loading = true;
        _items.BeginUpdate();
        _items.Items.Clear();
        for (var i = 0; i < _config.Items.Count; i++)
        {
            _items.Items.Add(DescribeAt(i));
        }
        _items.EndUpdate();
        _items.SelectedIndex = _config.Items.Count == 0 ? -1 : Math.Clamp(select, 0, _config.Items.Count - 1);
        _loading = wasLoading;
        ShowSelectedItem();
    }

    private ItemConfig? SelectedItem =>
        _items.SelectedIndex >= 0 && _items.SelectedIndex < _config.Items.Count ? _config.Items[_items.SelectedIndex] : null;

    private void ShowSelectedItem()
    {
        var item = SelectedItem;
        var wasLoading = _loading;
        _loading = true;

        var isBlock = item is { Block: not null, EndBlock: false };
        var isMarker = isBlock || item is { EndBlock: true };
        var isSection = !isMarker && item is { Section: not null, IsGap: false, IncludeItems: false };
        var isDrives = !isMarker && item is { Drives: true, IsGap: false, Section: null, IncludeItems: false };
        var isQr = !isMarker && item is { Qr: not null, IsGap: false, Section: null, Drives: false, IncludeItems: false };
        var isImage = !isMarker && !isQr && item is { Image: not null, IsGap: false, Section: null, Drives: false, IncludeItems: false };
        var isValue = item != null && !isMarker && !item.IsGap && !item.IncludeItems && !isSection && !isDrives && !isQr && !isImage;

        _labelCaption.Text = isBlock ? L.T("Blockname", "Block name") : isSection ? L.T("Überschrift", "Heading") : isQr ? L.T("Beschriftung", "Caption") : L.T("Bezeichnung", "Label");
        _valueCaption.Text = isQr ? L.T("QR-Text", "QR text") : isImage ? L.T("Bilddatei", "Image file") : "Value";
        _itemLabel.Enabled = isBlock || isSection || isDrives || isValue || isQr;
        _itemValue.Enabled = isDrives || isValue || isQr || isImage;
        _itemImageHeight.Enabled = _itemImageAlign.Enabled = _itemImageBrowse.Enabled = isImage;
        _itemImageHeight.Value = isImage ? Math.Clamp(item!.Height ?? ItemConfig.DefaultImageHeight, (int)_itemImageHeight.Minimum, (int)_itemImageHeight.Maximum) : ItemConfig.DefaultImageHeight;
        _itemImageAlign.SelectedIndex = isImage ? Array.FindIndex(ImageAlignChoices, choice => choice.Value == (item!.Align ?? ImageAlign.Center)) : -1;
        _itemHide.Enabled = isValue || isQr;
        _itemQrSize.Enabled = _itemUrlEncode.Enabled = isQr;
        _itemQrSize.Value = isQr ? Math.Clamp(item!.Size ?? ItemConfig.DefaultQrSize, (int)_itemQrSize.Minimum, (int)_itemQrSize.Maximum) : ItemConfig.DefaultQrSize;
        _itemUrlEncode.Checked = isQr && item!.UrlEncode;
        _itemSplit.Enabled = isDrives || isValue;
        _itemSplit.Text = isDrives || isValue ? item!.Split ?? "" : "";
        _itemBar.Enabled = isDrives || isValue;
        _itemBar.Text = isDrives || isValue ? item!.Bar ?? "" : "";
        _itemLabel.Text = isBlock ? item!.Block : isSection ? item!.Section : isMarker ? "" : item?.Label ?? "";
        _itemValue.Text = isSection || isMarker ? "" : isQr ? item!.Qr : isImage ? item!.Image : item?.Value ?? "";
        if (isImage)
        {
            _itemLabel.Text = "";
        }
        _itemHide.Checked = (isValue || isQr) && item!.HideIfEmpty;
        _itemSeparator.Enabled = !isMarker && item is { IsGap: true };
        _itemSeparator.Checked = !isMarker && item is { Separator: true };
        _itemOnlyOn.Enabled = _itemNotOn.Enabled = _itemWhen.Enabled = item is { EndBlock: false };
        _itemOnlyOn.Text = string.Join(", ", item?.OnlyOn ?? new());
        _itemNotOn.Text = string.Join(", ", item?.NotOn ?? new());
        _itemWhen.Text = item?.When ?? "";
        _itemColorWhenEdit.Enabled = isDrives || isValue;
        _itemColorWhen.Text = isDrives || isValue ? DescribeColorRules(item!.ColorWhen) : "";
        _itemLabel.PlaceholderText = isDrives ? L.T("Standard: ", "Default: ") + SystemInfoCollector.DefaultDriveLabel : "";
        _itemValue.PlaceholderText = isDrives ? L.T("Standard: ", "Default: ") + SystemInfoCollector.DefaultDriveValue
            : isQr ? L.T("z. B. https://helpdesk.example.com/new?host={hostname}   oder   {hostname} {serial}", "e.g. https://helpdesk.example.com/new?host={hostname}   or   {hostname} {serial}")
            : isImage ? L.T(@"z. B. backgrounds\logo.png – relativ zum Ordner der Konfiguration", @"e.g. backgrounds\logo.png – relative to the configuration's folder") : "";
        ShowSharedState(item);

        _loading = wasLoading;
        // Nicht den Wert der vorher gewaehlten Zeile stehen lassen, waehrend der neue ermittelt wird.
        _itemCurrent.Text = item == null || item.IsGap || item.EndBlock ? "" : L.T("wird ermittelt…", "determining…");
        ScheduleCurrentValues();
    }

    // ------------------------------------------------------------------ Aktuelle Werte

    /// <summary>Kurz warten, bis nicht mehr getippt wird - das Aufloesen fragt WMI, Registry und Dateien ab.</summary>
    private void ScheduleCurrentValues()
    {
        _currentTimer.Stop();
        _currentTimer.Start();
    }

    /// <summary>
    /// Fuellt "Aktueller Wert" der ausgewaehlten Zeile und die Spalte "Aktueller Wert" der eigenen
    /// Felder - im Hintergrund auf einer Kopie der Konfiguration, wie die Vorschau.
    /// </summary>
    private async void UpdateCurrentValues()
    {
        _currentTimer.Stop();
        var generation = ++_currentGeneration;
        var index = _items.SelectedIndex;
        var json = _config.ToJson();
        var profile = _profile;
        var baseDirectory = ConfigDirectory;

        try
        {
            var (itemText, fieldValues) = await Task.Run(() =>
            {
                var config = AppConfig.FromJson(json, "Editor");
                config.BaseDirectory = baseDirectory;
                config.ActiveProfile = profile; // {profile} zeigt das bearbeitete Profil
                var ownFields = config.Fields.Keys.ToList();
                try
                {
                    config.ResolveInclude();
                }
                catch
                {
                    // Fehler der zentralen Datei meldet die Vorschau in der Statuszeile
                }

                var resolver = new ValueResolver(config);
                var values = ownFields.ToDictionary(name => name, name => resolver.Expand($"{{{name.Trim()}}}"), StringComparer.OrdinalIgnoreCase);
                var text = index >= 0 && index < config.Items.Count ? DescribeCurrentValue(config, index, resolver) : "";
                return (text, values);
            });
            if (generation != _currentGeneration)
            {
                return; // inzwischen wurde weiter getippt oder eine andere Zeile gewaehlt
            }

            _itemCurrent.Text = itemText;
            _fillingFieldValues = true;
            foreach (DataGridViewRow row in _fields.Rows)
            {
                var name = (row.Cells[0].Value as string ?? "").Trim().Trim('{', '}');
                if (!row.IsNewRow)
                {
                    row.Cells[2].Value = fieldValues.TryGetValue(name, out var value) ? value : "";
                }
            }
        }
        catch (Exception ex)
        {
            if (generation == _currentGeneration)
            {
                _itemCurrent.Text = L.T($"nicht ermittelbar: {ex.Message}", $"cannot be determined: {ex.Message}");
            }
        }
        finally
        {
            _fillingFieldValues = false;
        }
    }

    /// <summary>Was eine Zeile der Konfiguration auf diesem Rechner ergibt - samt Hinweis, wenn sie hier gar nicht erscheint.</summary>
    private static string DescribeCurrentValue(AppConfig config, int index, ValueResolver resolver)
    {
        var item = config.Items[index];
        if (item.EndBlock || item.IsGap)
        {
            return "";
        }

        var hostNames = new[] { Environment.MachineName, resolver.Expand("{fqdn}") };

        // Liegt die Zeile in einem Block, dessen Filter hier nicht zutrifft? Dann erscheint sie nicht,
        // egal was sie selbst ergibt.
        var blocks = new Stack<bool>();
        for (var i = 0; i < index; i++)
        {
            if (config.Items[i].EndBlock)
            {
                blocks.TryPop(out _);
            }
            else if (config.Items[i].Block != null)
            {
                blocks.Push((blocks.Count == 0 || blocks.Peek()) && SystemInfoCollector.Applies(config.Items[i], resolver, hostNames));
            }
        }
        var inHiddenBlock = blocks.Count > 0 && !blocks.Peek();

        var hidden = inHiddenBlock ? L.T("   – liegt in einem Block, der auf diesem Rechner ausgeblendet ist", "   – lies in a block that is hidden on this computer")
            : SystemInfoCollector.Applies(item, resolver, hostNames) ? "" : L.T("   – auf diesem Rechner ausgeblendet (Filter trifft nicht zu)", "   – hidden on this computer (filter does not match)");

        if (item.Block != null)
        {
            return hidden.Length == 0 ? L.T("Block wird auf diesem Rechner angezeigt", "Block is shown on this computer") : L.T("Block ist auf diesem Rechner ausgeblendet (Filter trifft nicht zu)", "Block is hidden on this computer (filter does not match)");
        }
        if (item.IncludeItems)
        {
            return L.T($"{config.IncludedItems.Count} Zeilen aus der zentralen Datei{hidden}", $"{config.IncludedItems.Count} lines from the central file{hidden}");
        }
        if (item.Section != null)
        {
            return resolver.Expand(item.Section) + hidden;
        }
        if (item.Image != null)
        {
            string? file;
            try
            {
                file = config.ResolvePath(resolver.Expand(item.Image));
            }
            catch (Exception ex)
            {
                return L.T($"ungültiger Pfad: {ex.Message}", $"invalid path: {ex.Message}") + hidden;
            }
            if (file == null || !File.Exists(file))
            {
                return L.T($"Bild nicht gefunden: {file} – die Zeile entfällt", $"Image not found: {file} – the line is omitted") + hidden;
            }
            return WallpaperRenderer.TryGetImageSize(file) is { } size
                ? L.T($"{file}   [{size.Width} × {size.Height} Pixel]{hidden}", $"{file}   [{size.Width} × {size.Height} pixels]{hidden}")
                : L.T($"{file}   [kein lesbares Bild – die Zeile entfällt]{hidden}", $"{file}   [no readable image – the line is omitted]{hidden}");
        }
        if (item.Qr != null)
        {
            var text = SystemInfoCollector.QrText(item, resolver);
            if (text == null)
            {
                return L.T("QR-Code entfällt auf diesem Rechner (Text leer", "QR code is omitted on this computer (text empty") + (item.HideIfEmpty ? L.T(" oder ein Wert n/a)", " or a value n/a)") : ")") + hidden;
            }
            var modules = QrMatrix.TryCreate(text)?.GetLength(0);
            return text + (modules is { } count ? L.T($"   [{count - 8} × {count - 8} Module]", $"   [{count - 8} × {count - 8} modules]") : L.T("   [zu lang für einen QR-Code – entfällt]", "   [too long for a QR code – omitted]")) + hidden;
        }
        if (item.Drives)
        {
            var drives = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).ToList();
            if (drives.Count == 0)
            {
                return L.T("kein Laufwerk gefunden", "no drive found") + hidden;
            }
            var label = resolver.Expand(SystemInfoCollector.FormatDrive(drives[0], item.Label ?? SystemInfoCollector.DefaultDriveLabel));
            var value = resolver.Expand(SystemInfoCollector.FormatDrive(drives[0], item.Value ?? SystemInfoCollector.DefaultDriveValue));
            var driveBar = string.IsNullOrWhiteSpace(item.Bar) ? null : SystemInfoCollector.ParseBar(resolver.Expand(SystemInfoCollector.FormatDrive(drives[0], item.Bar)));
            var driveColor = SystemInfoCollector.MatchColor(item, resolver, text => SystemInfoCollector.FormatDrive(drives[0], text));
            return $"{label}   {ShowParts(value, item.Split)}" + ShowBar(item.Bar, driveBar) + ShowColorRule(item, driveColor) + (drives.Count > 1 ? L.T($"   (+ {drives.Count - 1} weitere)", $"   (+ {drives.Count - 1} more)") : "") + hidden;
        }

        var current = resolver.Expand(item.Value);
        var dropped = item.HideIfEmpty && (string.IsNullOrWhiteSpace(current) || current == ValueResolver.NotAvailable)
            ? L.T("   – Zeile entfällt auf diesem Rechner (Wert leer oder n/a)", "   – line is omitted on this computer (value empty or n/a)")
            : "";
        // Enthaelt auch die Bezeichnung Platzhalter, sie mit anzeigen.
        var labelText = item.Label != null && item.Label.Contains('{') ? resolver.Expand(item.Label) + ":  " : "";
        return labelText + ShowParts(current, item.Split) + ShowBar(item.Bar, SystemInfoCollector.ParseBar(resolver.Expand(item.Bar)))
            + ShowColorRule(item, SystemInfoCollector.MatchColor(item, resolver, text => text)) + dropped + hidden;
    }

    /// <summary>Was der Balken dieser Zeile zeigt - oder dass aus der Angabe kein Prozentwert zu lesen ist.</summary>
    private static string ShowBar(string? configured, double? fraction) =>
        string.IsNullOrWhiteSpace(configured) ? ""
        : fraction is { } value ? L.T($"   [Balken {value * 100:0} %]", $"   [bar {value * 100:0} %]")
        : L.T("   [Balken: kein Prozentwert – ohne Balken]", "   [bar: no percentage – no bar]");

    /// <summary>Den Wert so zeigen, wie "Trennen bei" ihn auf Zeilen verteilt: die Teile mit ⏎ dazwischen.</summary>
    private static string ShowParts(string value, string? split)
    {
        var parts = SystemInfoCollector.SplitValue(value, split);
        return parts.Count > 1 ? string.Join("  ⏎  ", parts) + L.T($"   ({parts.Count} Zeilen)", $"   ({parts.Count} lines)") : value;
    }

    private void EditSelectedItem()
    {
        var item = SelectedItem;
        if (_loading || item == null || IsLockedItem(_items.SelectedIndex))
        {
            return;
        }

        static List<string>? Patterns(string text)
        {
            var list = text.Split(',', ';').Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
            return list.Count > 0 ? list : null;
        }
        item.OnlyOn = Patterns(_itemOnlyOn.Text);
        item.NotOn = Patterns(_itemNotOn.Text);
        item.When = string.IsNullOrWhiteSpace(_itemWhen.Text) ? null : _itemWhen.Text.Trim();

        if (item.EndBlock)
        {
            item.OnlyOn = item.NotOn = null;
            item.When = null;
        }
        else if (item.Block != null)
        {
            item.Block = _itemLabel.Text;
        }
        else if (item.IsGap)
        {
            item.Separator = _itemSeparator.Checked;
            item.Spacer = !item.Separator;
        }
        else if (item.IncludeItems)
        {
            // nur Filter
        }
        else if (item.Section != null)
        {
            item.Section = _itemLabel.Text;
        }
        else if (item.Image != null && item.Qr == null)
        {
            item.Image = _itemValue.Text.Trim();
            item.Height = (int)_itemImageHeight.Value == ItemConfig.DefaultImageHeight ? null : (int)_itemImageHeight.Value;
            var align = _itemImageAlign.SelectedIndex >= 0 ? ImageAlignChoices[_itemImageAlign.SelectedIndex].Value : ImageAlign.Center;
            item.Align = align == ImageAlign.Center ? null : align;
        }
        else if (item.Qr != null)
        {
            item.Label = string.IsNullOrWhiteSpace(_itemLabel.Text) ? null : _itemLabel.Text;
            item.Qr = _itemValue.Text;
            item.HideIfEmpty = _itemHide.Checked;
            item.UrlEncode = _itemUrlEncode.Checked;
            // Die Vorgabe nicht ausdruecklich speichern - aendert sie sich, gilt die neue.
            item.Size = (int)_itemQrSize.Value == ItemConfig.DefaultQrSize ? null : (int)_itemQrSize.Value;
        }
        else if (item.Drives)
        {
            // Leere Felder bedeuten "Standardtext" - deshalb als null speichern, nicht als "".
            item.Label = _itemLabel.Text.Length > 0 ? _itemLabel.Text : null;
            item.Value = _itemValue.Text.Length > 0 ? _itemValue.Text : null;
            // Nicht trimmen: ein Leerzeichen kann zum Trennzeichen gehoeren.
            item.Split = _itemSplit.Text.Length > 0 ? _itemSplit.Text : null;
            item.Bar = string.IsNullOrWhiteSpace(_itemBar.Text) ? null : _itemBar.Text.Trim();
        }
        else
        {
            item.Label = _itemLabel.Text;
            item.Value = _itemValue.Text;
            item.HideIfEmpty = _itemHide.Checked;
            item.Split = _itemSplit.Text.Length > 0 ? _itemSplit.Text : null;
            item.Bar = string.IsNullOrWhiteSpace(_itemBar.Text) ? null : _itemBar.Text.Trim();
        }

        _loading = true;
        var shown = _items.SelectedIndex;
        _items.Items[shown] = DescribeAt(shown);
        // Bei Mehrfachauswahl verliert der ersetzte Eintrag seine Markierung - sonst ginge der naechste Tastendruck ins Leere.
        _items.SetSelected(shown, true);
        _loading = false;
        Changed();
    }

    private void InsertItem(ItemConfig item)
    {
        var index = _items.SelectedIndex + 1;
        _config.Items.Insert(index, item);
        RefreshItems(index);
        Changed();
        (item.Section != null || !item.IsGap && !item.Drives && !item.IncludeItems ? _itemLabel : null)?.Focus();
    }

    /// <summary>
    /// Knopf "+ Balken": gibt der markierten Zeile einen Balken, wenn sie einen tragen kann - bei
    /// Laufwerken gleich mit {percent}, bei einer normalen Zeile wird das Feld "Balken" zum Ausfuellen
    /// angesprungen. Sonst (Ueberschrift, Leerraum, nichts markiert) entsteht eine neue
    /// Laufwerke-Zeile mit Balken.
    /// </summary>
    private void AddBar()
    {
        var item = SelectedItem;
        var isMarker = item != null && (item.Block != null || item.EndBlock || item.IsGap || item.IncludeItems || item.Section != null);
        if (item is { Drives: true } && !isMarker)
        {
            if (string.IsNullOrWhiteSpace(item.Bar))
            {
                _itemBar.Text = "{percent}";
            }
            _status.Text = L.T("Balken für die Laufwerke: {percent} = belegter Anteil. Farben und Höhe im Reiter „Aussehen“, Abschnitt „Balken“.", "Bar for the drives: {percent} = used share. Colors and height in the “Appearance” tab, section “Bars”.");
            _itemBar.Focus();
            return;
        }
        if (item != null && !isMarker)
        {
            _status.Text = L.T("Im Feld „Balken“ einen Prozentwert eintragen, z. B. {rampercent} oder {battery} – Doppelklick auf einen Platzhalter fügt ihn dort ein.", "Enter a percentage in the field “Bar”, e.g. {rampercent} or {battery} – double-clicking a placeholder inserts it there.");
            _itemBar.Focus();
            return;
        }
        InsertItem(new ItemConfig { Drives = true, Bar = "{percent}" });
        _status.Text = L.T("Laufwerke-Zeile mit Balken eingefügt. Für andere Werte: Zeile markieren und das Feld „Balken“ füllen.", "Drives line with bar inserted. For other values: select a line and fill the field “Bar”.");
    }

    private void RemoveItem()
    {
        var indices = SelectedItemIndices();
        var removable = indices.Where(i => !IsLockedItem(i)).ToList();
        if (removable.Count < indices.Count)
        {
            _status.Text = L.T("Zeilen aus dem Standardprofil „für alle Profile“ lassen sich nur dort entfernen.", "Lines from the default profile “for all profiles” can only be removed there.");
        }
        if (removable.Count == 0)
        {
            return;
        }
        foreach (var index in removable.OrderByDescending(i => i))
        {
            _config.Items.RemoveAt(index);
        }
        RefreshItems(removable[0]);
        Changed();
    }

    private void MoveItem(int direction)
    {
        var index = _items.SelectedIndex;
        var target = index + direction;
        if (index >= 0 && target >= 0 && target < _config.Items.Count)
        {
            (_config.Items[index], _config.Items[target]) = (_config.Items[target], _config.Items[index]);
            RefreshItems(target);
            Changed();
        }
    }

    // ------------------------------------------------------------------ Platzhalter ziehen

    /// <summary>Der Platzhalter, der gerade aus der Liste gezogen wird (Text und Bedeutung), sonst null.</summary>
    private (string Tag, string Meaning)? _draggedTag;

    /// <summary>Einfuegestelle in der Zeilenliste waehrend des Ziehens, -1 = keine.</summary>
    private int _dropIndex = -1;

    /// <summary>
    /// Platzhalter aus der rechten Liste ziehen: auf die Zeilenliste = neue Zeile an dieser Stelle
    /// (Bezeichnung = Bedeutung, Value = Platzhalter), auf ein Textfeld = dort einfuegen.
    /// </summary>
    private void SetUpPlaceholderDragDrop()
    {
        _tags.ItemDrag += (_, e) =>
        {
            if (e.Item is ListViewItem item)
            {
                _draggedTag = (item.Text, item.SubItems.Count > 1 ? item.SubItems[1].Text : item.Text);
                try
                {
                    _tags.DoDragDrop(item.Text, DragDropEffects.Copy);
                }
                finally
                {
                    _draggedTag = null;
                    ShowDropLine(-1);
                }
            }
        };

        _items.AllowDrop = true;
        _items.DragEnter += (_, e) => e.Effect = _draggedTag != null ? DragDropEffects.Copy : DragDropEffects.None;
        _items.DragOver += (_, e) =>
        {
            e.Effect = _draggedTag != null ? DragDropEffects.Copy : DragDropEffects.None;
            if (_draggedTag != null)
            {
                ShowDropLine(DropIndexAt(new Point(e.X, e.Y)));
            }
        };
        _items.DragLeave += (_, _) => ShowDropLine(-1);
        _items.DragDrop += (_, e) =>
        {
            if (_draggedTag is not { } dragged)
            {
                return;
            }
            var index = DropIndexAt(new Point(e.X, e.Y));
            ShowDropLine(-1);
            _config.Items.Insert(index, new ItemConfig { Label = dragged.Meaning, Value = dragged.Tag });
            RefreshItems(index);
            Changed();
            _status.Text = L.T($"Zeile „{dragged.Meaning}“ mit {dragged.Tag} eingefügt – Bezeichnung unten anpassen.", $"Line “{dragged.Meaning}” with {dragged.Tag} inserted – adjust the label below.");
            _itemLabel.Focus();
            _itemLabel.SelectAll();
        };

        foreach (var box in new[] { _itemLabel, _itemValue, _itemWhen })
        {
            box.AllowDrop = true;
            box.DragEnter += (_, e) => e.Effect = _draggedTag != null && box.Enabled ? DragDropEffects.Copy : DragDropEffects.None;
            box.DragOver += (_, e) => e.Effect = _draggedTag != null && box.Enabled ? DragDropEffects.Copy : DragDropEffects.None;
            box.DragDrop += (_, e) =>
            {
                if (_draggedTag is not { } dragged || !box.Enabled)
                {
                    return;
                }
                // An der Stelle unter dem Mauszeiger einfuegen; hinter dem letzten Zeichen ans Ende.
                var point = box.PointToClient(new Point(e.X, e.Y));
                var position = box.TextLength == 0 ? 0 : box.GetCharIndexFromPosition(point);
                if (position == box.TextLength - 1 && point.X > box.GetPositionFromCharIndex(position).X + 4)
                {
                    position = box.TextLength;
                }
                box.Focus();
                box.Select(position, 0);
                box.SelectedText = dragged.Tag;
                _lastItemTextBox = box;
            };
        }
    }

    /// <summary>Stelle in der Zeilenliste, an der beim Loslassen eingefuegt wird: vor der Zeile unter dem Zeiger, in ihrer unteren Haelfte dahinter.</summary>
    private int DropIndexAt(Point screen)
    {
        var point = _items.PointToClient(screen);
        var index = _items.IndexFromPoint(point);
        if (index < 0 || index >= _items.Items.Count)
        {
            return _items.Items.Count;
        }
        var bounds = _items.GetItemRectangle(index);
        return point.Y > bounds.Top + bounds.Height / 2 ? index + 1 : index;
    }

    /// <summary>Zeichnet waehrend des Ziehens eine Linie an der Einfuegestelle.</summary>
    private void ShowDropLine(int index)
    {
        if (index == _dropIndex)
        {
            return;
        }
        _dropIndex = index;
        _items.Invalidate();
        _items.Update();
        if (index < 0)
        {
            return;
        }
        var y = _items.Items.Count == 0 ? 1
            : index < _items.Items.Count ? _items.GetItemRectangle(index).Top
            : _items.GetItemRectangle(_items.Items.Count - 1).Bottom;
        y = Math.Clamp(y, 1, _items.ClientSize.Height - 2);
        using var graphics = _items.CreateGraphics();
        using var pen = new Pen(SystemColors.Highlight, LogicalToDeviceUnits(2));
        graphics.DrawLine(pen, 0, y, _items.ClientSize.Width, y);
    }

    /// <summary>Bezeichnung einer frisch mit "+ Zeile" angelegten Zeile - gilt beim Einfuegen wie ein leeres Feld.</summary>
    private static string NewLineLabel => L.T("Bezeichnung", "Label");

    /// <summary>
    /// Doppelklick auf einen Platzhalter. Bei einer normalen Zeile (Bezeichnung + Value) richtet sich
    /// das Einfuegen nach dem Feld, in dem die Schreibmarke steht:
    /// - in "Value": der Platzhalter an der Schreibmarke; ist die Bezeichnung noch leer, kommt die
    ///   Bedeutung des Platzhalters dazu,
    /// - in "Bezeichnung": die Bedeutung an der Schreibmarke; ist "Value" noch leer, kommt der
    ///   Platzhalter dazu.
    /// In allen anderen Faellen (Ueberschrift, Blockname, Laufwerke, "Nur wenn") nur der Platzhalter.
    /// </summary>
    private void InsertPlaceholder(string tag, string meaning)
    {
        var item = SelectedItem;
        var isPlainLine = item != null && _itemLabel.Enabled && _itemValue.Enabled && !item.Drives && meaning.Length > 0;
        if (!isPlainLine || ReferenceEquals(_lastItemTextBox, _itemWhen) || ReferenceEquals(_lastItemTextBox, _itemBar))
        {
            InsertAtCaret(tag);
            return;
        }

        var labelEmpty = string.IsNullOrWhiteSpace(_itemLabel.Text) || _itemLabel.Text.Trim() == NewLineLabel;
        var valueEmpty = string.IsNullOrWhiteSpace(_itemValue.Text);
        if (ReferenceEquals(_lastItemTextBox, _itemLabel))
        {
            if (_itemLabel.Text.Trim() == NewLineLabel)
            {
                _itemLabel.Text = ""; // der Vorgabetext wird ersetzt, nicht ergaenzt
            }
            if (valueEmpty)
            {
                _itemValue.Text = tag;
            }
            InsertAtCaret(meaning);
        }
        else
        {
            if (labelEmpty)
            {
                _itemLabel.Text = meaning;
            }
            InsertAtCaret(tag);
        }
    }

    private void InsertAtCaret(string text)
    {
        if (!_lastItemTextBox.Enabled)
        {
            // Bei Leerraum, Blockende und zentralen Zeilen gibt es kein Textfeld; bei einer Ueberschrift
            // ist "Value" gesperrt. Deutlich sagen, statt scheinbar nichts zu tun.
            var item = SelectedItem;
            var field = ReferenceEquals(_lastItemTextBox, _itemValue) ? "Value" : ReferenceEquals(_lastItemTextBox, _itemWhen) ? L.T("Nur wenn", "Only if") : _labelCaption.Text;
            var reason = item == null ? L.T("Es ist keine Zeile markiert.", "No line is selected.")
                : item.IsGap ? (item.Separator ? L.T("Markiert ist ein Trennstrich – der hat keinen Text.", "A separator is selected – it has no text.") : L.T("Markiert ist ein Leerraum – der hat keinen Text.", "A space is selected – it has no text."))
                : item.EndBlock ? L.T("Markiert ist ein Blockende – das hat keinen Text.", "An end of block is selected – it has no text.")
                : item.IncludeItems ? L.T("Markiert sind die zentralen Zeilen – ihr Inhalt kommt aus der zentralen Datei.", "The central lines are selected – their content comes from the central file.")
                : L.T($"Das Feld „{field}“ ist bei dieser Zeile gesperrt.", $"The field “{field}” is locked for this line.");
            _status.Text = L.T("Zum Einfügen zuerst eine Zeile auswählen und in das Zielfeld klicken.", "To insert, first select a line and click into the target field.");
            MessageBox.Show(this,
                L.T($"{text} kann hier nicht eingefügt werden.\r\n\r\n{reason}\r\n\r\n" +
                "Eine Textzeile markieren und in das Zielfeld klicken – oder den Platzhalter auf die Liste ziehen: dort entsteht eine neue Zeile.",
                $"{text} cannot be inserted here.\r\n\r\n{reason}\r\n\r\n" +
                "Select a text line and click into the target field – or drag the placeholder onto the list: a new line is created there."),
                AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        _lastItemTextBox.SelectedText = text;
        // Schreibmarke hinter dem eingefuegten Platzhalter halten - beim ersten Fokus per
        // Focus() markiert eine TextBox sonst den ganzen Text.
        var caret = _lastItemTextBox.SelectionStart;
        _lastItemTextBox.Focus();
        _lastItemTextBox.Select(caret, 0);
    }

    /// <summary>Ordner, auf den sich relative Pfade beziehen - bei einer noch ungespeicherten Datei der Ordner des Editors.</summary>
    private string ConfigDirectory => _path != null ? Path.GetDirectoryName(_path)! : Path.GetDirectoryName(Environment.ProcessPath) ?? "";

    /// <summary>
    /// Bilddatei waehlen (Bild-Zeile, Overlay). Liegt sie im Ordner der Konfiguration oder darunter, wird
    /// sie relativ eingetragen (.\logo.png, backgrounds\logo.png) - so laesst sich das Paar aus Datei und
    /// Bild in jeden Ordner verteilen. Null bei Abbruch.
    /// </summary>
    private string? ChooseImageFile(string title)
    {
        using var dialog = new OpenFileDialog
        {
            Title = title,
            InitialDirectory = ConfigDirectory,
            Filter = L.T("Bilder (*.png;*.jpg;*.jpeg;*.bmp;*.gif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif|Alle Dateien|*.*", "Images (*.png;*.jpg;*.jpeg;*.bmp;*.gif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif|All files|*.*")
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return null;
        }
        if (_path == null)
        {
            return dialog.FileName;
        }
        var relative = Path.GetRelativePath(ConfigDirectory, dialog.FileName);
        if (relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative))
        {
            return dialog.FileName;
        }
        return relative.Contains(Path.DirectorySeparatorChar) ? relative : @".\" + relative;
    }

    // ------------------------------------------------------------------ Overlays

    private static (PanelPosition Value, string Text)[] OverlayPositions => new[]
    {
        (PanelPosition.TopLeft, L.T("Oben links", "Top left")), (PanelPosition.TopCenter, L.T("Oben Mitte", "Top center")), (PanelPosition.TopRight, L.T("Oben rechts", "Top right")),
        (PanelPosition.MiddleLeft, L.T("Mitte links", "Middle left")), (PanelPosition.Center, L.T("Mitte", "Center")), (PanelPosition.MiddleRight, L.T("Mitte rechts", "Middle right")),
        (PanelPosition.BottomLeft, L.T("Unten links", "Bottom left")), (PanelPosition.BottomCenter, L.T("Unten Mitte", "Bottom center")), (PanelPosition.BottomRight, L.T("Unten rechts", "Bottom right"))
    };

    private static (PanelMonitors? Value, string Text)[] OverlayMonitorChoices => new (PanelMonitors?, string)[]
    {
        (null, L.T("wie das Panel", "like the panel")), (PanelMonitors.All, L.T("jeder Monitor", "every monitor")), (PanelMonitors.Primary, L.T("nur primärer", "primary only")),
        (PanelMonitors.Largest, L.T("nur größter", "largest only")), (PanelMonitors.External, L.T("nicht eingebauter", "not built-in"))
    };

    // ------------------------------------------------------------------ Bereiche (zones)

    private void SetUpZoneGrid()
    {
        _zones.Columns.Add(new DataGridViewTextBoxColumn { Name = "title", HeaderText = L.T("Titel", "Title"), Width = LogicalToDeviceUnits(170) });
        var position = new DataGridViewComboBoxColumn { Name = "position", HeaderText = L.T("Ecke", "Corner"), Width = LogicalToDeviceUnits(110), FlatStyle = FlatStyle.Flat };
        position.Items.AddRange(OverlayPositions.Select(p => (object)p.Text).ToArray());
        _zones.Columns.Add(position);
        foreach (var (name, header) in new[] { ("x", "X"), ("y", "Y"), ("width", L.T("Breite", "Width")), ("height", L.T("Höhe", "Height")) })
        {
            _zones.Columns.Add(new DataGridViewTextBoxColumn { Name = name, HeaderText = header, Width = LogicalToDeviceUnits(55) });
        }
        _zones.Columns.Add(new DataGridViewTextBoxColumn { Name = "background", HeaderText = L.T("Farbe", "Color"), Width = LogicalToDeviceUnits(90), ToolTipText = L.T("#RRGGBBAA, z. B. #FFFFFF20", "#RRGGBBAA, e.g. #FFFFFF20") });
        var monitors = new DataGridViewComboBoxColumn { Name = "monitors", HeaderText = L.T("Monitore", "Monitors"), Width = LogicalToDeviceUnits(120), FlatStyle = FlatStyle.Flat };
        monitors.Items.AddRange(OverlayMonitorChoices.Select(m => (object)m.Text).ToArray());
        _zones.Columns.Add(monitors);
        _zones.Size = new Size(LogicalToDeviceUnits(820), LogicalToDeviceUnits(130));
        _zones.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_zones.IsCurrentCellDirty && _zones.CurrentCell is DataGridViewComboBoxCell)
            {
                _zones.CommitEdit(DataGridViewDataErrorContexts.Commit);
            }
        };
        _zones.CellValueChanged += (_, _) => StoreZones();
        _zones.RowsRemoved += (_, _) => StoreZones();
        _zones.DataError += (_, e) => e.ThrowException = false;
        _loaders.Add(FillZones);
    }

    private void FillZones()
    {
        _fillingZones = true;
        try
        {
            _zones.Rows.Clear();
            foreach (var zone in _config.Zones ?? new List<ZoneConfig>())
            {
                var index = _zones.Rows.Add(zone.Title ?? "",
                    OverlayPositions.First(p => p.Value == zone.Position).Text,
                    zone.X.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    zone.Y.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    zone.Width.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    zone.Height.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    zone.Background,
                    OverlayMonitorChoices.First(m => m.Value == zone.Monitors).Text);
                // Werte, die die Tabelle nicht zeigt (Ecken, Rahmen, Titelschrift), bleiben am Objekt.
                _zones.Rows[index].Tag = zone;
            }
        }
        finally
        {
            _fillingZones = false;
        }
    }

    private void StoreZones()
    {
        if (_fillingZones || _loading)
        {
            return;
        }
        static int? Number(object? value) =>
            int.TryParse(Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture)?.Trim(), out var number) ? number : null;

        var list = new List<ZoneConfig>();
        foreach (DataGridViewRow row in _zones.Rows)
        {
            var zone = row.Tag as ZoneConfig ?? new ZoneConfig();
            var position = row.Cells["position"].Value as string;
            var monitors = row.Cells["monitors"].Value as string;
            zone.Title = (row.Cells["title"].Value as string ?? "").Trim();
            zone.Position = OverlayPositions.FirstOrDefault(p => p.Text == position, OverlayPositions[0]).Value;
            zone.X = Math.Clamp(Number(row.Cells["x"].Value) ?? 40, -10000, 10000);
            zone.Y = Math.Clamp(Number(row.Cells["y"].Value) ?? 40, -10000, 10000);
            zone.Width = Math.Clamp(Number(row.Cells["width"].Value) ?? 400, 10, 10000);
            zone.Height = Math.Clamp(Number(row.Cells["height"].Value) ?? 300, 10, 10000);
            zone.Background = (row.Cells["background"].Value as string)?.Trim() is { Length: > 0 } color ? color : "#FFFFFF20";
            zone.Monitors = OverlayMonitorChoices.FirstOrDefault(m => m.Text == monitors, OverlayMonitorChoices[0]).Value;
            list.Add(zone);
        }
        _config.Zones = list.Count > 0 ? list : null;
        Changed();
    }

    // ------------------------------------------------------------------ Profil je Bildschirmanordnung

    private void SetUpLayoutGrid()
    {
        _layouts.Columns.Add(new DataGridViewTextBoxColumn { Name = "when", HeaderText = L.T("Bedingung", "Condition"), Width = LogicalToDeviceUnits(300) });
        _layouts.Columns.Add(new DataGridViewTextBoxColumn { Name = "profile", HeaderText = L.T("Profil", "Profile"), Width = LogicalToDeviceUnits(180) });
        _layouts.Size = new Size(LogicalToDeviceUnits(540), LogicalToDeviceUnits(100));
        _layouts.CellValueChanged += (_, _) => StoreLayouts();
        _layouts.RowsRemoved += (_, _) => StoreLayouts();
        _layouts.DataError += (_, e) => e.ThrowException = false;
        _loaders.Add(FillLayouts);
    }

    private void FillLayouts()
    {
        _fillingLayouts = true;
        try
        {
            _layouts.Rows.Clear();
            foreach (var rule in _config.Monitors.Layouts ?? new List<LayoutRule>())
            {
                _layouts.Rows.Add(rule.When ?? "", rule.Profile ?? "");
            }
        }
        finally
        {
            _fillingLayouts = false;
        }
    }

    private void StoreLayouts()
    {
        if (_fillingLayouts || _loading)
        {
            return;
        }
        var list = new List<LayoutRule>();
        foreach (DataGridViewRow row in _layouts.Rows)
        {
            if (row.IsNewRow)
            {
                continue;
            }
            var when = (row.Cells["when"].Value as string ?? "").Trim();
            var profile = (row.Cells["profile"].Value as string ?? "").Trim();
            if (when.Length > 0 || profile.Length > 0)
            {
                list.Add(new LayoutRule { When = when, Profile = profile });
            }
        }
        _config.Monitors.Layouts = list.Count > 0 ? list : null;
        Changed();
    }

    /// <summary>Spalten der Overlay-Tabelle anlegen und die Ereignisse verbinden (einmal beim Aufbau).</summary>
    private void SetUpOverlayGrid()
    {
        _overlays.Columns.Add(new DataGridViewTextBoxColumn { Name = "path", HeaderText = L.T("Bilddatei", "Image file"), Width = LogicalToDeviceUnits(260) });
        var position = new DataGridViewComboBoxColumn { Name = "position", HeaderText = L.T("Lage", "Position"), Width = LogicalToDeviceUnits(110), FlatStyle = FlatStyle.Flat };
        position.Items.AddRange(OverlayPositions.Select(p => (object)p.Text).ToArray());
        _overlays.Columns.Add(position);
        _overlays.Columns.Add(new DataGridViewTextBoxColumn { Name = "margin", HeaderText = L.T("Rand", "Margin"), Width = LogicalToDeviceUnits(55) });
        _overlays.Columns.Add(new DataGridViewTextBoxColumn { Name = "height", HeaderText = L.T("Höhe", "Height"), Width = LogicalToDeviceUnits(55), ToolTipText = L.T("leer = Originalgröße", "empty = original size") });
        _overlays.Columns.Add(new DataGridViewTextBoxColumn { Name = "opacity", HeaderText = L.T("Deckkraft %", "Opacity %"), Width = LogicalToDeviceUnits(80) });
        var monitors = new DataGridViewComboBoxColumn { Name = "monitors", HeaderText = L.T("Monitore", "Monitors"), Width = LogicalToDeviceUnits(120), FlatStyle = FlatStyle.Flat };
        monitors.Items.AddRange(OverlayMonitorChoices.Select(m => (object)m.Text).ToArray());
        _overlays.Columns.Add(monitors);
        _overlays.Size = new Size(LogicalToDeviceUnits(820), LogicalToDeviceUnits(130));

        // Auswahllisten sofort uebernehmen, nicht erst beim Verlassen der Zelle.
        _overlays.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_overlays.IsCurrentCellDirty && _overlays.CurrentCell is DataGridViewComboBoxCell)
            {
                _overlays.CommitEdit(DataGridViewDataErrorContexts.Commit);
            }
        };
        _overlays.CellValueChanged += (_, _) => StoreOverlays();
        _overlays.RowsRemoved += (_, _) => StoreOverlays();
        _overlays.DataError += (_, e) => e.ThrowException = false;
        _loaders.Add(FillOverlays);
    }

    private void FillOverlays()
    {
        _fillingOverlays = true;
        try
        {
            _overlays.Rows.Clear();
            foreach (var overlay in _config.Overlays ?? new List<OverlayConfig>())
            {
                _overlays.Rows.Add(overlay.Path ?? "",
                    OverlayPositions.First(p => p.Value == overlay.Position).Text,
                    overlay.Margin.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    overlay.Height?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "",
                    overlay.Opacity.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    OverlayMonitorChoices.First(m => m.Value == overlay.Monitors).Text);
            }
        }
        finally
        {
            _fillingOverlays = false;
        }
    }

    /// <summary>Die Tabelle nach _config.Overlays zurueckschreiben; unlesbare Zahlen gelten als Standardwert.</summary>
    private void StoreOverlays()
    {
        if (_fillingOverlays || _loading)
        {
            return;
        }
        static int? Number(object? value) =>
            int.TryParse(Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture)?.Trim(), out var number) ? number : null;

        var list = new List<OverlayConfig>();
        foreach (DataGridViewRow row in _overlays.Rows)
        {
            var text = row.Cells["position"].Value as string;
            var monitors = row.Cells["monitors"].Value as string;
            list.Add(new OverlayConfig
            {
                Path = (row.Cells["path"].Value as string ?? "").Trim(),
                Position = OverlayPositions.FirstOrDefault(p => p.Text == text, OverlayPositions[0]).Value,
                Margin = Math.Clamp(Number(row.Cells["margin"].Value) ?? 40, 0, 2000),
                Height = Number(row.Cells["height"].Value) is { } height and > 0 ? Math.Min(height, 4000) : null,
                Opacity = Math.Clamp(Number(row.Cells["opacity"].Value) ?? 100, 0, 100),
                Monitors = OverlayMonitorChoices.FirstOrDefault(m => m.Text == monitors, OverlayMonitorChoices[0]).Value
            });
        }
        _config.Overlays = list.Count > 0 ? list : null;
        Changed();
    }

    private void AddOverlay()
    {
        if (ChooseImageFile(L.T("Bild für den Hintergrund wählen", "Choose an image for the background")) is not { } file)
        {
            return;
        }
        _config.Overlays ??= new List<OverlayConfig>();
        _config.Overlays.Add(new OverlayConfig { Path = file });
        FillOverlays();
        Changed();
    }

    private void RemoveOverlay()
    {
        if (_overlays.CurrentRow is { } row)
        {
            _overlays.Rows.Remove(row); // RowsRemoved schreibt zurueck
        }
    }

    // ------------------------------------------------------------------ Bilder je Aufloesung

    /// <summary>
    /// Fuellt die Liste "Bilder je Aufloesung": eigene Zuordnungen, im Ordner gefundene Fassungen und -
    /// fuer jeden angeschlossenen Monitor - welches Bild er bekommt. Der Ordner wird im Hintergrund
    /// gelesen, damit ein nicht erreichbarer Share das Fenster nicht blockiert.
    /// </summary>
    private async void RefreshResolutionList()
    {
        var generation = ++_resolutionGeneration;
        var json = _config.ToJson();
        var baseDirectory = ConfigDirectory;
        try
        {
            var rows = await Task.Run(() =>
            {
                var config = AppConfig.FromJson(json, "Editor");
                config.BaseDirectory = baseDirectory;
                // Missing: Datei fehlt - die Zeile wird rot (frueher am Text "fehlt" erkannt, der jetzt zweisprachig ist).
                var result = new List<(string Resolution, string Image, string Origin, string Use, string Tag, bool Missing)>();

                // Zuerst das Standardbild selbst - mit der Aufloesung, die es wirklich hat.
                var configured = config.ResolveWallpaperPath();
                var baseImage = ResolveBaseImage(config);
                // Standardbild ist die Datei ohne Aufloesung im Namen; fehlt sie, die Fassung mit 1920x1080 im Namen.
                var standard = baseImage == null ? null : WallpaperState.FindDefaultImage(baseImage);
                if (standard != null)
                {
                    var size = WallpaperRenderer.TryGetImageSize(standard);
                    var origin = configured == null ? L.T("Standardbild – Wallpaper des Benutzers", "Default image – the user's wallpaper")
                        : string.Equals(standard, baseImage, StringComparison.OrdinalIgnoreCase) ? L.T("Standardbild (die ausgewählte Datei)", "Default image (the chosen file)")
                        : string.Equals(standard, WallpaperState.StripResolutionSuffix(configured), StringComparison.OrdinalIgnoreCase) ? L.T($"Standardbild (ohne Auflösung im Namen, kein {Path.GetFileName(configured)})", $"Default image (without resolution in the name, no {Path.GetFileName(configured)})")
                        : L.T($"Standardbild (1920 × 1080 im Namen, kein {Path.GetFileName(configured)})", $"Default image (1920 × 1080 in the name, no {Path.GetFileName(configured)})");
                    result.Add((size is { } s ? $"{s.Width}x{s.Height}" : "?", standard, origin, "", "base", false));
                }
                else if (configured != null)
                {
                    result.Add(("–", configured, L.T("Standardbild fehlt – nur Fassungen je Auflösung", "Default image missing – only versions per resolution"), "", "base", true));
                }

                var overrides = config.WallpaperOverrides();
                foreach (var (resolution, file) in overrides)
                {
                    var exists = File.Exists(file);
                    result.Add((resolution, file, exists ? L.T("eigene Zuordnung", "custom assignment") : L.T("eigene Zuordnung – Datei fehlt!", "custom assignment – file missing!"), "", "override", !exists));
                }
                if (configured != null)
                {
                    foreach (var (file, width, height) in WallpaperState.ListResolutionVariants(configured))
                    {
                        if (string.Equals(file, standard, StringComparison.OrdinalIgnoreCase))
                        {
                            continue; // steht schon oben als Standardbild
                        }
                        var key = $"{width}x{height}";
                        var covered = overrides.Any(o => o.Resolution == key && File.Exists(o.Path));
                        result.Add((key, file, covered ? L.T("im Ordner gefunden (überdeckt)", "found in the folder (overridden)") : L.T("im Ordner gefunden", "found in the folder"), "", "found", false));
                    }
                }

                // Feste Zeile: gibt es ein Bild fuer 1920 x 1080 (Zuordnung oder Datei im Ordner), steht
                // es immer direkt unter dem Standardbild - die Aufloesung, die fast ueberall vorkommt.
                const string fullHd = "1920x1080";
                var pinned = result.Where(r => r.Tag != "base" && r.Resolution == fullHd).ToList();
                if (pinned.Count > 0)
                {
                    result.RemoveAll(r => r.Tag != "base" && r.Resolution == fullHd);
                    result.InsertRange(result.FindLastIndex(r => r.Tag == "base") + 1, pinned);
                }

                // Je Monitor: bei dem Bild vermerken, das er bekommt.
                foreach (var monitor in WallpaperInterop.GetMonitors())
                {
                    var key = $"{monitor.Width}x{monitor.Height}";
                    var (image, choice) = config.ResolveWallpaperFor(baseImage, monitor.Width, monitor.Height);
                    var shownKey = key.Replace("x", " × ");
                    var use = $"Monitor {monitor.Number}: " + choice switch
                    {
                        WallpaperChoice.Override => L.T("eigene Zuordnung", "custom assignment"),
                        WallpaperChoice.ExactVariant => L.T("passt genau", "exact match"),
                        WallpaperChoice.Base or WallpaperChoice.DefaultVariant => L.T($"für {shownKey} gibt es kein eigenes Bild – Standardbild", $"no separate image for {shownKey} – default image"),
                        WallpaperChoice.BestFit => L.T($"für {shownKey} gibt es kein eigenes Bild – dieses passt am besten", $"no separate image for {shownKey} – this one fits best"),
                        _ => L.T("kein Hintergrundbild – einfarbiger Hintergrund", "no background image – solid color background")
                    };
                    // Eigene Zuordnung zuerst suchen (Tag), sonst die Zeile mit diesem Bild.
                    var index = choice == WallpaperChoice.Override
                        ? result.FindIndex(r => r.Tag == "override" && r.Resolution == key)
                        : result.FindIndex(r => r.Tag != "override" && string.Equals(r.Image, image, StringComparison.OrdinalIgnoreCase));
                    if (image != null && index >= 0)
                    {
                        var row = result[index];
                        result[index] = (row.Resolution, row.Image, row.Origin, row.Use.Length > 0 ? $"{row.Use};  {use}" : use, row.Tag, row.Missing);
                    }
                    else
                    {
                        result.Add((key, "", "–", use, "monitor", false));
                    }
                }
                return result;
            });
            if (generation != _resolutionGeneration)
            {
                return;
            }

            var selected = _resolutions.SelectedItems.Count > 0 ? _resolutions.SelectedItems[0].Text : null;
            _resolutions.BeginUpdate();
            _resolutions.Items.Clear();
            foreach (var row in rows)
            {
                var shown = row.Image.Length == 0 ? L.T("(kein eigenes Bild)", "(no separate image)") : ShortenPath(row.Image, baseDirectory);
                var item = new ListViewItem(new[] { row.Resolution.Replace("x", " × "), shown, row.Origin, row.Use }) { Tag = row.Tag, ToolTipText = row.Image };
                if (row.Tag is "found" or "monitor")
                {
                    item.ForeColor = SystemColors.GrayText;
                }
                if (row.Missing)
                {
                    item.ForeColor = Color.Firebrick;
                }
                item.Selected = item.Text == selected;
                _resolutions.Items.Add(item);
            }
            _resolutions.ShowItemToolTips = true;
            _resolutions.EndUpdate();
        }
        catch (Exception ex)
        {
            _status.Text = L.T($"Bilder je Auflösung konnten nicht ermittelt werden: {ex.Message}", $"Images per resolution could not be determined: {ex.Message}");
        }
    }

    /// <summary>Pfad relativ zum Ordner der Konfiguration zeigen, wenn er darin liegt.</summary>
    private static string ShortenPath(string file, string baseDirectory)
    {
        var prefix = baseDirectory.TrimEnd('\\') + "\\";
        return file.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? @".\" + file[prefix.Length..] : file;
    }

    /// <summary>
    /// Eigene Zuordnung anlegen oder aendern. Bei einer gefundenen Datei oder einer Monitorzeile wird
    /// fuer deren Aufloesung eine neue Zuordnung vorgeschlagen.
    /// </summary>
    private void EditResolutionEntry(bool add)
    {
        var selected = !add && _resolutions.SelectedItems.Count > 0 ? _resolutions.SelectedItems[0] : null;
        if (!add && selected == null)
        {
            _status.Text = L.T("Zum Ändern zuerst eine Zeile in „Bilder je Auflösung“ markieren.", "Select a row in “Images per resolution” first to change it.");
            return;
        }
        var oldKey = selected != null ? AppConfig.NormalizeResolution(selected.Text) : null;
        var isOverride = selected?.Tag as string == "override";
        var map = _config.Wallpaper.ByResolution ?? new Dictionary<string, string>();
        var existingKey = oldKey == null ? null : map.Keys.FirstOrDefault(k => AppConfig.NormalizeResolution(k) == oldKey);
        var file = isOverride && existingKey != null ? map[existingKey] : "";

        using var dialog = new Form
        {
            Text = isOverride ? L.T("Zuordnung ändern", "Change assignment") : L.T("Zuordnung hinzufügen", "Add assignment"),
            FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false,
            StartPosition = FormStartPosition.CenterParent, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(12), Font = Font
        };
        var resolution = new ComboBox { Width = LogicalToDeviceUnits(160), DropDownStyle = ComboBoxStyle.DropDown };
        resolution.Items.AddRange(WallpaperInterop.GetMonitors().Select(m => $"{m.Width}x{m.Height}")
            .Concat(new[] { "1920x1080", "2560x1440", "3440x1440", "3840x2160", "5120x1440", "1920x1200", "2560x1600", "1366x768" }).Distinct().Cast<object>().ToArray());
        resolution.Text = oldKey ?? (resolution.Items.Count > 0 ? (string)resolution.Items[0]! : "");
        var image = new TextBox { Width = LogicalToDeviceUnits(420), Text = file };
        var browse = new Button { Text = "…", AutoSize = true };
        browse.Click += (_, _) =>
        {
            using var open = new OpenFileDialog { Filter = L.T("Bilder (*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif)|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff|Alle Dateien|*.*", "Images (*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif)|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff|All files|*.*") };
            if (open.ShowDialog(dialog) == DialogResult.OK)
            {
                // Im Ordner der Konfiguration (oder darunter) relativ eintragen - dann wandert die Zuordnung mit.
                image.Text = ShortenPath(open.FileName, ConfigDirectory);
            }
        };
        var accept = new Button { Text = "OK", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = L.T("Abbrechen", "Cancel"), DialogResult = DialogResult.Cancel, AutoSize = true };
        var layout = new TableLayoutPanel { AutoSize = true, ColumnCount = 3, Dock = DockStyle.Fill };
        layout.Controls.Add(new Label { Text = L.T("Auflösung (Breite x Höhe)", "Resolution (width x height)"), AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 7, 12, 7) });
        layout.Controls.Add(resolution);
        layout.Controls.Add(new Label());
        layout.Controls.Add(new Label { Text = L.T("Bilddatei", "Image file"), AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 7, 12, 7) });
        layout.Controls.Add(image);
        layout.Controls.Add(browse);
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, Margin = new Padding(0, 12, 0, 0) };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(accept);
        layout.Controls.Add(buttons);
        layout.SetColumnSpan(buttons, 3);
        dialog.Controls.Add(layout);
        dialog.AcceptButton = accept;
        dialog.CancelButton = cancel;

        while (dialog.ShowDialog(this) == DialogResult.OK)
        {
            var key = AppConfig.NormalizeResolution(resolution.Text);
            if (key == null)
            {
                MessageBox.Show(dialog, L.T("Die Auflösung bitte als Breite x Höhe angeben, z. B. 3440x1440.", "Please enter the resolution as width x height, e.g. 3440x1440."), AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                continue;
            }
            if (string.IsNullOrWhiteSpace(image.Text))
            {
                MessageBox.Show(dialog, L.T("Bitte eine Bilddatei angeben.", "Please enter an image file."), AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                continue;
            }
            if (isOverride && existingKey != null)
            {
                map.Remove(existingKey);
            }
            foreach (var same in map.Keys.Where(k => AppConfig.NormalizeResolution(k) == key).ToList())
            {
                map.Remove(same);
            }
            map[key] = image.Text.Trim();
            _config.Wallpaper.ByResolution = map;
            Changed();
            RefreshResolutionList();
            return;
        }
    }

    private void RemoveResolutionEntry()
    {
        if (_resolutions.SelectedItems.Count == 0 || _resolutions.SelectedItems[0].Tag as string != "override")
        {
            _status.Text = L.T("Entfernen lassen sich nur eigene Zuordnungen – gefundene Dateien bleiben, wo sie sind.", "Only custom assignments can be removed – found files stay where they are.");
            return;
        }
        var key = AppConfig.NormalizeResolution(_resolutions.SelectedItems[0].Text);
        var map = _config.Wallpaper.ByResolution;
        if (map == null || key == null)
        {
            return;
        }
        foreach (var same in map.Keys.Where(k => AppConfig.NormalizeResolution(k) == key).ToList())
        {
            map.Remove(same);
        }
        _config.Wallpaper.ByResolution = map.Count > 0 ? map : null;
        Changed();
        RefreshResolutionList();
    }

    /// <summary>Zeigt die Platzhalter, die alle Suchwoerter enthalten (in irgendeiner Spalte, Gross-/Kleinschreibung egal).</summary>
    private void ApplyTagFilter()
    {
        var words = _tagSearch.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var shown = _allTags.Where(item => words.All(word =>
            item.SubItems.Cast<ListViewItem.ListViewSubItem>().Any(cell => cell.Text.Contains(word, StringComparison.OrdinalIgnoreCase)))).ToArray();
        _tags.BeginUpdate();
        _tags.Items.Clear();
        _tags.Items.AddRange(shown);
        _tags.EndUpdate();
        if (words.Length > 0)
        {
            _status.Text = shown.Length == 0 ? L.T($"Kein Platzhalter passt zu „{_tagSearch.Text.Trim()}“.", $"No placeholder matches “{_tagSearch.Text.Trim()}”.") : L.T($"{shown.Length} von {_allTags.Count} Platzhaltern passen zur Suche.", $"{shown.Length} of {_allTags.Count} placeholders match the search.");
        }
    }

    private async void LoadTags()
    {
        _tagsStale = false;
        var json = _config.ToJson();
        var profile = _profile;
        var baseDirectory = ConfigDirectory;
        try
        {
            var rows = await Task.Run(() =>
            {
                // Eigene Felder zuerst - samt denen der zentralen Datei, wie sie auch zur Laufzeit gelten.
                var config = AppConfig.FromJson(json, "Editor");
                config.BaseDirectory = baseDirectory;
                config.ActiveProfile = profile;
                var local = new HashSet<string>(config.Fields.Keys, StringComparer.OrdinalIgnoreCase);
                try
                {
                    config.ResolveInclude();
                }
                catch
                {
                    // Fehler der zentralen Datei meldet die Vorschau in der Statuszeile
                }

                var resolver = new ValueResolver(config);
                var list = config.Fields.Keys
                    .Where(name => name.Trim().Length > 0)
                    .Select(name => (Tag: $"{{{name.Trim()}}}", Description: config.Fields.LabelOf(name) ?? (local.Contains(name) ? L.T("Eigenes Feld", "Custom field") : L.T("Feld der zentralen Datei", "Field of the central file")), Value: resolver.Expand($"{{{name.Trim()}}}")))
                    .ToList();
                list.AddRange(ValueResolver.BuiltIns
                    .Select(b => (Tag: $"{{{b.Name}}}", b.Description, Value: resolver.Expand($"{{{b.Name}}}"))));
                list.Add(("{env:NAME}", L.T("Umgebungsvariable", "Environment variable"), L.T("z. B. {env:LOGONSERVER}", "e.g. {env:LOGONSERVER}")));
                list.Add((L.T(@"{reg:HKLM\Pfad\Wertname}", @"{reg:HKLM\Path\ValueName}"), L.T("Registry-Wert", "Registry value"), ""));
                list.Add((L.T("{wmi:Klasse.Eigenschaft}", "{wmi:Class.Property}"), L.T("WMI-Eigenschaft", "WMI property"), L.T("z. B. {wmi:Win32_TimeZone.Caption}", "e.g. {wmi:Win32_TimeZone.Caption}")));
                list.Add((L.T("{wmi:SELECT Eigenschaft FROM Klasse}", "{wmi:SELECT Property FROM Class}"), L.T("WQL-Abfrage wie in BGInfo", "WQL query as in BGInfo"), L.T("Schaltfläche „WMI-Abfrage…“", "Button “WMI query…”")));
                list.Add((L.T("{file:Pfad}", "{file:Path}"), L.T("Erste Zeile einer Datei", "First line of a file"), ""));
                list.Add((L.T("{filever:Pfad}", "{filever:Path}"), L.T("Dateiversion", "File version"), L.T(@"z. B. {filever:%WINDIR%\explorer.exe}", @"e.g. {filever:%WINDIR%\explorer.exe}")));
                list.Add((L.T("{filetime:Pfad}", "{filetime:Path}"), L.T("Änderungsdatum einer Datei", "Modification date of a file"), ""));
                list.Add(("{cpu,20}", L.T("Kürzen auf 20 Zeichen – geht mit jedem Platzhalter", "Shorten to 20 characters – works with every placeholder"), resolver.Expand("{cpu,20}")));
                list.Add(("{cpu,20...}", L.T("Kürzen mit Auslassungszeichen", "Shorten with ellipsis"), resolver.Expand("{cpu,20...}")));
                list.Add(("{serial,-8}", L.T("Nur die letzten 8 Zeichen", "Only the last 8 characters"), resolver.Expand("{serial,-8}")));
                list.Add(("{now:dd.MM.yyyy HH:mm}", L.T("Datum/Uhrzeit mit eigenem Format", "Date/time with custom format"), resolver.Expand("{now:dd.MM.yyyy HH:mm}")));
                foreach (var (tag, description) in new[]
                         {
                             ("{drive}", L.T("Laufwerksbuchstabe", "Drive letter")), ("{volume}", L.T("Datenträgername", "Volume name")), ("{used}", L.T("Belegt in GB", "Used in GB")),
                             ("{total}", L.T("Größe in GB", "Size in GB")), ("{free}", L.T("Frei in GB", "Free in GB")), ("{percent}", L.T("Belegt in Prozent", "Used in percent"))
                         })
                {
                    list.Add((tag, description, L.T("nur in Laufwerke-Zeilen", "only in drives lines")));
                }
                return list;
            });

            _allTags.Clear();
            _allTags.AddRange(rows.Select(row => new ListViewItem(new[] { row.Item1, row.Item2, row.Item3 })));
            ApplyTagFilter();
        }
        catch (Exception ex)
        {
            _status.Text = L.T($"Platzhalter konnten nicht ermittelt werden: {ex.Message}", $"Placeholders could not be determined: {ex.Message}");
        }
    }

    // ------------------------------------------------------------------ Laden, Speichern, Anwenden

    private void ReloadControls()
    {
        var wasLoading = _loading;
        _loading = true;
        foreach (var load in _loaders)
        {
            load();
        }
        _loading = wasLoading;
        SyncScaleToggle();
    }

    private ToolStripButton _scaleToggle = null!;
    private bool _syncingScaleToggle;
    // Werte vor dem Einschalten von "100 %", damit das Ausschalten sie zurueckholt.
    private (bool ScaleWithDpi, int ScreenFraction) _scaledSettings = (true, 0);

    private bool IsUnscaled => !_config.Panel.ScaleWithDpi && _config.Panel.ScreenFraction <= 0;

    /// <summary>Der Schalter "100 %" zeigt immer den Zustand der Konfiguration.</summary>
    private void SyncScaleToggle()
    {
        if (_scaleToggle == null)
        {
            return; // Leiste noch nicht aufgebaut
        }
        _syncingScaleToggle = true;
        _scaleToggle.Checked = IsUnscaled;
        _syncingScaleToggle = false;
    }

    private void SetUnscaled(bool unscaled)
    {
        if (_syncingScaleToggle || unscaled == IsUnscaled)
        {
            return;
        }
        if (unscaled)
        {
            _scaledSettings = (_config.Panel.ScaleWithDpi, _config.Panel.ScreenFraction);
            _config.Panel.ScaleWithDpi = false;
            _config.Panel.ScreenFraction = 0;
            _status.Text = L.T("100 %: Windows-Skalierung und relative Breite gelten für das Panel nicht mehr.", "100 %: Windows scaling and relative width no longer apply to the panel.");
        }
        else
        {
            // Stand vorher beides schon auf "aus" (z.B. so geladen), ist "mit Skalierung" der sinnvolle Gegenzustand.
            var previous = _scaledSettings is { ScaleWithDpi: false, ScreenFraction: <= 0 } ? (true, 0) : _scaledSettings;
            _config.Panel.ScaleWithDpi = previous.Item1;
            _config.Panel.ScreenFraction = previous.Item2;
            _status.Text = L.T("100 % aus: das Panel folgt wieder der Windows-Skalierung bzw. der relativen Breite.", "100 % off: the panel follows Windows scaling or the relative width again.");
        }
        ReloadControls();
        Changed();
    }

    private void ShowConfig()
    {
        ReloadControls();
        RefreshUpdateState();
        RefreshItems(0);
        LoadTags();
        UpdateTitle();
        SchedulePreview();
    }

    private void Changed()
    {
        _dirty = true;
        NoteChangeForUndo();
        UpdateUndoButtons();
        SyncScaleToggle();
        UpdateProfileStrip();
        UpdateTitle();
        SchedulePreview();
        ScheduleCurrentValues();
    }

    /// <summary>Liest Aufloesung und Skalierung neu - dieselbe Quelle, mit der BGInfo-Reloaded.exe rendert.</summary>
    private void RefreshDisplayInfo()
    {
        try
        {
            var monitors = WallpaperInterop.GetMonitors();
            var primary = monitors.First(m => m.IsPrimary);
            _displayInfo = L.T($"{primary.Width} × {primary.Height}, Skalierung {primary.Dpi * 100 / 96} %", $"{primary.Width} × {primary.Height}, scaling {primary.Dpi * 100 / 96} %")
                + (monitors.Count > 1 ? L.T($" (primär, {monitors.Count} Monitore)", $" (primary, {monitors.Count} monitors)") : "");
            _previewCaption.Text = L.T("Vorschau – ganzer Bildschirm:  ", "Preview – whole screen:  ") + string.Join("   |   ", monitors.Select(m =>
                $"Monitor {m.Number}{(m.IsPrimary && monitors.Count > 1 ? L.T(" (primär)", " (primary)") : "")}: {m.Width} × {m.Height}, " + L.T("Skalierung", "scaling") + $" {m.Dpi * 100 / 96} %"));
        }
        catch
        {
            _displayInfo = "";
            _previewCaption.Text = L.T("Vorschau – ganzer Bildschirm", "Preview – whole screen");
        }
    }

    private void UpdateTitle()
    {
        // Version direkt nach dem Namen: in der Fusszeile faellt sie bei Platzmangel als letzter Eintrag weg.
        Text = $"{(_path != null ? Path.GetFileName(_path) : L.T("Neue Konfiguration", "New configuration"))}{(_dirty ? "*" : "")}{(_profile != null ? L.T($" – Profil {_profile}", $" – profile {_profile}") : "")} – {AppTitle} {GitHubUpdater.CurrentVersion.ToString(3)}"
            + (_displayInfo.Length > 0 ? L.T($"   –   Bildschirm: {_displayInfo}", $"   –   screen: {_displayInfo}") : "");
        // In der Fusszeile nur der Dateiname - der volle Pfad erscheint, wenn die Maus darauf zeigt.
        _fileLabel.Text = (_path != null ? Path.GetFileName(_path) : L.T("Neue Konfiguration (noch nicht gespeichert)", "New configuration (not saved yet)")) + (_dirty ? L.T("  •  geändert", "  •  changed") : "");
        _fileLabel.ToolTipText = _path != null ? L.T($"Geladene Konfigurationsdatei:\r\n{Path.GetFullPath(_path)}", $"Loaded configuration file:\r\n{Path.GetFullPath(_path)}") : "";
    }

    private bool ConfirmDiscard()
    {
        if (!_dirty)
        {
            return true;
        }
        var answer = MessageBox.Show(this, L.T("Die Konfiguration wurde geändert. Jetzt speichern?", "The configuration was changed. Save now?"), AppTitle,
            MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
        return answer switch
        {
            DialogResult.Yes => Save(false),
            DialogResult.No => true,
            _ => false
        };
    }

    /// <summary>
    /// Start ohne Konfiguration - es wurde keine Datei angegeben (oder die angegebene gibt es nicht),
    /// und weder im Startverzeichnis noch neben der exe liegt eine BGInfo-Reloaded.json. Dann fragen:
    /// Standard-Konfiguration als Datei anlegen, eine vorhandene laden oder ohne Datei beginnen.
    /// </summary>
    private void AskForStartConfiguration(string? requestedFile)
    {
        // Die Standard-Konfiguration kommt immer in den Ordner des Programms - dort sucht auch
        // BGInfo-Reloaded.exe, egal aus welchem Verzeichnis sie gestartet wird.
        var programDirectory = Path.GetDirectoryName(Environment.ProcessPath) ?? Environment.CurrentDirectory;
        string target;
        try
        {
            target = Path.GetFullPath(requestedFile ?? Path.Combine(programDirectory, AppConfig.FileName));
        }
        catch
        {
            target = Path.Combine(programDirectory, AppConfig.FileName);
        }

        var create = new TaskDialogCommandLinkButton(L.T("Standard-Konfiguration erstellen", "Create default configuration"),
            L.T($"Legt {target} an – mit allen Einstellungen in ihren Standardwerten und ohne Rechnergruppen. " +
            $"Das gesetzte Wallpaper wird nach {WallpaperState.AdoptedFolder}\\ daneben kopiert und als Hintergrundbild eingetragen.",
            $"Creates {target} – with all settings at their defaults and without host groups. " +
            $"The current wallpaper is copied next to it into {WallpaperState.AdoptedFolder}\\ and entered as the background image."));
        var load = new TaskDialogCommandLinkButton(L.T("Vorhandene Konfiguration laden…", "Load existing configuration…"), L.T("Eine bestehende BGInfo-Reloaded.json auswählen und öffnen.", "Choose and open an existing BGInfo-Reloaded.json."));
        var none = new TaskDialogCommandLinkButton(L.T("Ohne Datei beginnen", "Start without a file"), L.T("Mit den Standardwerten arbeiten und erst beim Speichern einen Ort wählen.", "Work with the defaults and choose a location only when saving."));
        var page = new TaskDialogPage
        {
            Caption = AppTitle,
            Heading = L.T("Keine Konfiguration gefunden", "No configuration found"),
            Text = requestedFile != null
                ? L.T($"Die Datei {target} gibt es nicht.", $"The file {target} does not exist.")
                : L.T($"Weder im Startverzeichnis noch im Programmordner liegt eine {AppConfig.FileName}.\r\nProgrammordner: {programDirectory}", $"There is no {AppConfig.FileName} in the start directory or in the program folder.\r\nProgram folder: {programDirectory}"),
            Icon = TaskDialogIcon.Information,
            Buttons = { create, load, none },
            DefaultButton = create,
            AllowCancel = true
        };

        var choice = TaskDialog.ShowDialog(this, page);
        if (choice == create)
        {
            try
            {
                var directory = Path.GetDirectoryName(target)!;
                Directory.CreateDirectory(directory);
                var config = AppConfig.CreateInitial(directory, out var adoptedFrom);
                File.WriteAllText(target, config.ToJson());
                OpenFile(target);
                _status.Text = adoptedFrom != null
                    ? L.T($"Standard-Konfiguration angelegt: {target} – Wallpaper übernommen von {adoptedFrom} als {config.Wallpaper.Path}", $"Default configuration created: {target} – wallpaper taken over from {adoptedFrom} as {config.Wallpaper.Path}")
                    : L.T($"Standard-Konfiguration angelegt: {target}", $"Default configuration created: {target}");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Ordner nicht beschreibbar (z.B. unter Programme) - dann den Ort waehlen lassen.
                MessageBox.Show(this, L.T($"Die Datei konnte dort nicht angelegt werden:\r\n{ex.Message}\r\n\r\nBitte einen anderen Ort wählen.", $"The file could not be created there:\r\n{ex.Message}\r\n\r\nPlease choose a different location."), AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                Save(true);
            }
        }
        else if (choice == load)
        {
            using var dialog = new OpenFileDialog { Filter = L.T("BgInfo-Konfiguration (*.json)|*.json|Alle Dateien|*.*", "BgInfo configuration (*.json)|*.json|All files|*.*"), InitialDirectory = Path.GetDirectoryName(target) };
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                OpenFile(dialog.FileName);
            }
        }
    }

    /// <summary>
    /// Beim Start: den Update-Ordner der geladenen Konfiguration pruefen - wie BGInfo-Reloaded.exe bei
    /// jedem Lauf. Mit update.auto wird geholt, sonst nur gemeldet, was bereitliegt. Gibt es etwas zu
    /// sagen (geholt, verfuegbar, Ordner nicht erreichbar), erscheint eine Meldung; danach geht es
    /// normal weiter. Ein Fehler hier darf den Editor nie am Start hindern.
    /// </summary>
    private void CheckUpdateFolderAtStart() => CheckUpdateFolder(manual: false);

    /// <summary>Schrift fuer das Sync-Symbol (Symbolschrift von Windows); fehlt sie, zeigt der Knopf ein Ersatzzeichen.</summary>
    private Font SyncIconFont()
    {
        using var installed = new InstalledFontCollection();
        var family = new[] { "Segoe Fluent Icons", "Segoe MDL2 Assets" }
            .Select(name => installed.Families.FirstOrDefault(f => f.Name == name))
            .FirstOrDefault(f => f != null);
        return family != null ? new Font(family, Font.Size + 1) : Font;
    }

    /// <summary>
    /// Update aus den GitHub-Releases, ausgeloest im Editor: ruft BGInfo-Reloaded.exe --update --repo …
    /// auf, zeigt deren Ausgabe und bietet den Neustart an, wenn dabei der Editor ersetzt wurde.
    /// </summary>
    private async void UpdateFromGitHub(string? repo)
    {
        repo = (repo ?? "").Trim();
        if (repo.Length == 0)
        {
            MessageBox.Show(this, L.T($"Es ist kein GitHub-Repository eingetragen.\r\n\r\nVorgabe: {UpdateConfig.DefaultRepo}", $"No GitHub repository is entered.\r\n\r\nDefault: {UpdateConfig.DefaultRepo}"), AppTitle + " – Update", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var exe = Path.Combine(Path.GetDirectoryName(Environment.ProcessPath) ?? "", FolderUpdater.MainExe);
        if (!File.Exists(exe))
        {
            MessageBox.Show(this, L.T($"{FolderUpdater.MainExe} wurde nicht neben dem Editor gefunden:\r\n{exe}\r\n\r\nDas Update aus GitHub führt dieses Programm aus.", $"{FolderUpdater.MainExe} was not found next to the editor:\r\n{exe}\r\n\r\nThe update from GitHub is carried out by this program."), AppTitle + " – Update", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _status.Text = L.T($"Prüfe {GitHubUpdater.NormalizeRepo(repo)} auf ein neueres Release…", $"Checking {GitHubUpdater.NormalizeRepo(repo)} for a newer release…");
        Cursor = Cursors.WaitCursor;
        string output;
        int exitCode;
        try
        {
            var start = new ProcessStartInfo(exe)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8, StandardErrorEncoding = System.Text.Encoding.UTF8
            };
            start.ArgumentList.Add("--update");
            start.ArgumentList.Add("--repo");
            // Kurzform uebergeben: die versteht auch eine aeltere exe, die volle Adresse erst ab 2.17.0.
            start.ArgumentList.Add(GitHubUpdater.NormalizeRepo(repo));
            using var process = Process.Start(start) ?? throw new InvalidOperationException(L.T("Prozess konnte nicht gestartet werden.", "Process could not be started."));
            var standard = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            exitCode = process.ExitCode;
            output = ((await standard) + (await errors)).Trim();
        }
        catch (Exception ex)
        {
            Cursor = Cursors.Default;
            _status.Text = L.T($"Update aus GitHub fehlgeschlagen: {ex.Message}", $"Update from GitHub failed: {ex.Message}");
            MessageBox.Show(this, _status.Text, AppTitle + " – Update", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        Cursor = Cursors.Default;

        // Kopfzeilen der exe (Name, Version, Log) weglassen - es zaehlt, was das Update gemeldet hat.
        var lines = output.Split('\n').Select(line => line.TrimEnd()).Where(line => line.Length > 0
            && !line.StartsWith("BGInfo-Reloaded ", StringComparison.Ordinal) && !line.StartsWith("Version ", StringComparison.Ordinal)).ToList();
        var text = $"Repository: {GitHubUpdater.NormalizeRepo(repo)}\r\n\r\n" + (lines.Count > 0 ? string.Join("\r\n", lines) : L.T("(keine Ausgabe)", "(no output)"));
        _status.Text = lines.Count > 0 ? lines[^1] : L.T($"Update aus GitHub beendet (Exit-Code {exitCode}).", $"Update from GitHub finished (exit code {exitCode}).");
        RefreshUpdateState();

        // Liegt die bisherige Fassung des Editors als .old daneben, wurde er gerade ersetzt.
        var editorSwapped = File.Exists(Environment.ProcessPath + ".old");
        if (exitCode == 0 && editorSwapped)
        {
            var restart = new TaskDialogButton(L.T("Jetzt neu starten", "Restart now"));
            var later = new TaskDialogButton(L.T("Später", "Later"));
            var page = new TaskDialogPage
            {
                Caption = AppTitle + " – Update",
                Heading = L.T("Der Editor wurde aktualisiert", "The editor was updated"),
                Text = text + L.T("\r\n\r\nDie neue Version des Editors ist ab dem nächsten Start aktiv.", "\r\n\r\nThe new version of the editor is active from the next start."),
                Icon = TaskDialogIcon.Information,
                Buttons = { restart, later },
                DefaultButton = restart,
                AllowCancel = true
            };
            if (TaskDialog.ShowDialog(this, page) == restart)
            {
                RestartEditor();
            }
            return;
        }
        MessageBox.Show(this, text, AppTitle + " – Update", MessageBoxButtons.OK, exitCode == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
    }

    // Knopf "Aktualisieren": grau, solange nichts Neueres bereitliegt; farbig, sobald es etwas zu holen gibt.
    private ToolStripButton _updateButton = null!;
    private int _updateIconSize;
    private Bitmap? _updateIconNormal;
    private Bitmap? _updateIconAccent;
    private Font? _updateFontBold;
    private int _updateStateGeneration;
    private readonly System.Windows.Forms.Timer _updateStateTimer = new() { Interval = 5 * 60 * 1000 };
    private static readonly Color UpdateAvailableColor = Color.FromArgb(0, 120, 215);

    /// <summary>
    /// Prueft im Hintergrund, ob im Update-Ordner etwas Neueres liegt (hoehere Version, oder gleiche
    /// Version mit neuerem Datum und anderer Groesse; je nach Einstellung auch Konfiguration und
    /// Hintergruende), und faerbt danach den Knopf. Ohne Ordner: mit eingetragenem GitHub-Repository
    /// bleibt er bedienbar (das laesst sich nicht billig pruefen), sonst ist er grau.
    /// </summary>
    private async void RefreshUpdateState()
    {
        if (_updateButton == null)
        {
            return;
        }
        var generation = ++_updateStateGeneration;
        void Show(bool enabled, bool highlight, string tip)
        {
            if (generation != _updateStateGeneration)
            {
                return;
            }
            _updateButton.Enabled = enabled;
            _updateButton.ForeColor = highlight ? UpdateAvailableColor : SystemColors.ControlText;
            _updateFontBold ??= new Font(Font, FontStyle.Bold);
            _updateButton.Font = highlight ? _updateFontBold : Font;
            // Beide Symbole einmal erzeugen und nur umschalten: ein Bild freizugeben, das die Leiste
            // gerade noch zeichnet, endet in einem GDI+-Fehler.
            _updateIconNormal ??= GlyphIcon('\uE896', _updateIconSize);
            _updateIconAccent ??= GlyphIcon('\uE896', _updateIconSize, UpdateAvailableColor);
            _updateButton.Image = highlight ? _updateIconAccent : _updateIconNormal;
            _updateButton.ToolTipText = tip;
        }

        if (_path == null || string.IsNullOrWhiteSpace(EffectiveUpdatePath))
        {
            var repo = _config.Update.Repo;
            if (!string.IsNullOrWhiteSpace(repo))
            {
                Show(true, false, L.T($"Programm jetzt über das GitHub-Repository {repo} aktualisieren (BGInfo-Reloaded.exe --update).\r\nOb dort etwas Neueres liegt, wird nicht vorab geprüft.", $"Update the program now via the GitHub repository {repo} (BGInfo-Reloaded.exe --update).\r\nWhether anything newer is available there is not checked in advance."));
            }
            else
            {
                Show(false, false, L.T("Kein Update-Ordner eingetragen (Reiter „Update“).", "No update folder entered (tab “Update”)."));
            }
            return;
        }

        var file = _path;
        var json = _config.ToJson();
        try
        {
            var (result, messages, folder) = await Task.Run(() =>
            {
                var snapshot = AppConfig.FromJson(json, file);
                _policy.ApplyTo(snapshot.Update);
                var path = snapshot.ResolveUpdatePath() ?? "";
                var lines = new List<string>();
                var outcome = path.Length == 0 ? null : FolderUpdater.Run(path, snapshot.Update, checkOnly: true, quiet: true, lines.Add);
                return (outcome, lines, path);
            });
            if (result == null)
            {
                Show(false, false, L.T("Kein Update-Ordner eingetragen.", "No update folder entered."));
            }
            else if (!result.Reachable)
            {
                Show(false, false, L.T($"Update-Ordner nicht erreichbar:\r\n{folder}", $"Update folder not reachable:\r\n{folder}"));
            }
            else if (result.RestartPending)
            {
                Show(true, true, L.T("Die neue Version ist schon geholt – sie wird mit dem nächsten Start aktiv. Klick: Neustart anbieten.", "The new version has already been fetched – it becomes active at the next start. Click: offer a restart."));
            }
            else if (result.Changes > 0)
            {
                Show(true, true, L.T($"Im Update-Ordner liegt etwas Neueres – Klick holt es:\r\n{string.Join("\r\n", messages)}\r\n\r\nOrdner: {folder}", $"The update folder holds something newer – click fetches it:\r\n{string.Join("\r\n", messages)}\r\n\r\nFolder: {folder}"));
            }
            else
            {
                Show(false, false, L.T($"Alles aktuell – im Update-Ordner liegt nichts Neueres.\r\nOrdner: {folder}\r\nGeprüft wird beim Start, nach dem Speichern und alle fünf Minuten.", $"Everything up to date – the update folder holds nothing newer.\r\nFolder: {folder}\r\nChecked at start, after saving and every five minutes."));
            }
        }
        catch (Exception ex)
        {
            Show(false, false, L.T($"Update-Prüfung fehlgeschlagen: {ex.Message}", $"Update check failed: {ex.Message}"));
        }
    }

    /// <summary>
    /// Knopf "Aktualisieren": prueft den Update-Ordner sofort und holt Neueres, egal ob das automatische
    /// Pruefen eingeschaltet ist - und sagt auch, wenn alles aktuell ist. Ohne Ordner, aber mit
    /// eingetragenem GitHub-Repository laeuft das Update ueber BGInfo-Reloaded.exe --update.
    /// </summary>
    private void UpdateNow()
    {
        if (!string.IsNullOrWhiteSpace(EffectiveUpdatePath))
        {
            if (_path == null)
            {
                MessageBox.Show(this, L.T("Bitte die Konfiguration zuerst speichern – der Update-Ordner wird relativ zu ihrer Datei aufgelöst.", "Please save the configuration first – the update folder is resolved relative to its file."), AppTitle + " – Update", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            CheckUpdateFolder(manual: true);
            return;
        }
        if (!string.IsNullOrWhiteSpace(_config.Update.Repo))
        {
            UpdateFromGitHub(_config.Update.Repo);
            return;
        }
        MessageBox.Show(this,
            L.T("Es ist weder ein Update-Ordner noch ein GitHub-Repository eingetragen.\r\n\r\nBeides steht im Reiter „Update“.", "Neither an update folder nor a GitHub repository is entered.\r\n\r\nBoth are in the tab “Update”."),
            AppTitle + " – Update", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    /// <summary>Der Update-Ordner, der fuer diesen Rechner gilt: aus der Gruppenrichtlinie, sonst aus der Datei.</summary>
    private string? EffectiveUpdatePath => _policy.UpdatePath?.Value ?? _config.Update.Path;

    private async void CheckUpdateFolder(bool manual)
    {
        if (_path == null || string.IsNullOrWhiteSpace(EffectiveUpdatePath))
        {
            return;
        }

        var file = _path;
        var messages = new List<string>();
        FolderUpdateResult? result = null;
        string folder = "";
        bool auto = false;
        if (manual)
        {
            _status.Text = L.T("Update-Ordner wird geprüft…", "Checking update folder…");
        }
        try
        {
            // Eigene Kopie: der Hintergrund-Thread liest, waehrend hier schon editiert werden kann.
            var snapshot = AppConfig.FromJson(_config.ToJson(), file);
            _policy.ApplyTo(snapshot.Update);
            // Von Hand ausgeloest wird immer geholt - dafuer ist der Knopf da.
            auto = manual || snapshot.Update.Auto;
            folder = snapshot.ResolveUpdatePath() ?? "";
            if (folder.Length == 0)
            {
                return;
            }
            result = await Task.Run(() => FolderUpdater.Run(folder, snapshot.Update, checkOnly: !auto, quiet: true, message =>
            {
                lock (messages)
                {
                    messages.Add(message);
                }
            }));
        }
        catch (Exception ex)
        {
            messages.Add(L.T($"Update-Prüfung fehlgeschlagen: {ex.Message}", $"Update check failed: {ex.Message}"));
        }
        // Was jetzt noch zu holen ist (oder dass ein Neustart aussteht), zeigt der Knopf.
        RefreshUpdateState();

        if (messages.Count == 0)
        {
            // Der Editor wurde vorhin schon ersetzt und laeuft noch in der alten Fassung: Neustart erneut anbieten.
            if (manual && result is { RestartPending: true })
            {
                var restartNow = new TaskDialogButton(L.T("Jetzt neu starten", "Restart now"));
                var notYet = new TaskDialogButton(L.T("Später", "Later"));
                var pending = new TaskDialogPage
                {
                    Caption = AppTitle + " – Update",
                    Heading = L.T("Die neue Version ist schon geholt", "The new version has already been fetched"),
                    Text = L.T($"Update-Ordner: {folder}\r\n\r\nDer Editor wurde bereits aktualisiert und läuft noch in der alten Fassung. Die neue Version wird mit dem nächsten Start aktiv.",
                        $"Update folder: {folder}\r\n\r\nThe editor has already been updated and is still running in the old version. The new version becomes active at the next start."),
                    Icon = TaskDialogIcon.Information,
                    Buttons = { restartNow, notYet },
                    DefaultButton = restartNow,
                    AllowCancel = true
                };
                _status.Text = L.T("Die neue Version ist schon geholt – sie wird mit dem nächsten Start aktiv.", "The new version has already been fetched – it becomes active at the next start.");
                if (TaskDialog.ShowDialog(this, pending) == restartNow)
                {
                    RestartEditor();
                }
                return;
            }
            // alles aktuell - beim Start still, von Hand ausgeloest mit Bestaetigung
            if (manual)
            {
                _status.Text = L.T("Alles aktuell – im Update-Ordner liegt nichts Neueres.", "Everything up to date – the update folder holds nothing newer.");
                MessageBox.Show(this, L.T($"Update-Ordner: {folder}\r\n\r\nAlles aktuell – es liegt nichts Neueres bereit.", $"Update folder: {folder}\r\n\r\nEverything up to date – nothing newer is available."), AppTitle + " – Update", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            return;
        }

        // Die Konfiguration neben dem Programm wurde ersetzt: neu laden, sofern es die geoeffnete ist
        // und hier noch nichts geaendert wurde.
        var ownConfig = Path.Combine(Path.GetDirectoryName(Environment.ProcessPath) ?? "", AppConfig.FileName);
        var reloaded = false;
        if (result is { ConfigUpdated: true } && !_dirty && string.Equals(Path.GetFullPath(file), Path.GetFullPath(ownConfig), StringComparison.OrdinalIgnoreCase))
        {
            OpenFile(file);
            reloaded = true;
        }

        var text = L.T($"Update-Ordner: {folder}\r\n\r\n", $"Update folder: {folder}\r\n\r\n") + string.Join("\r\n", messages);
        if (result is { Reachable: true, Changes: > 0 })
        {
            text += auto
                ? "\r\n\r\n" + (result.SelfUpdated ? L.T("Der Editor selbst wurde aktualisiert – die neue Version ist ab dem nächsten Start aktiv.", "The editor itself was updated – the new version is active from the next start.") : L.T("Die Dateien wurden geholt.", "The files were fetched."))
                  + (reloaded ? L.T("\r\nDie Konfiguration wurde neu geladen.", "\r\nThe configuration was reloaded.") : "")
                : L.T("\r\n\r\nEs wurde nichts geholt: „Bei jedem Lauf prüfen und Neueres von selbst holen“ ist ausgeschaltet\r\n(Reiter „Update“). Von Hand: BGInfo-Reloaded.exe --update",
                    "\r\n\r\nNothing was fetched: “Check on every run and fetch anything newer automatically” is switched off\r\n(tab “Update”). Manually: BGInfo-Reloaded.exe --update");
        }
        _status.Text = messages[^1];

        // Der Editor selbst wurde ersetzt: die neue Version laeuft erst nach einem Neustart - den gleich anbieten.
        if (auto && result is { SelfUpdated: true })
        {
            var restart = new TaskDialogButton(L.T("Jetzt neu starten", "Restart now"));
            var later = new TaskDialogButton(L.T("Später", "Later"));
            var page = new TaskDialogPage
            {
                Caption = AppTitle + " – Update",
                Heading = L.T("Der Editor wurde aktualisiert", "The editor was updated"),
                Text = text,
                Icon = TaskDialogIcon.Information,
                Buttons = { restart, later },
                DefaultButton = restart,
                AllowCancel = true
            };
            if (TaskDialog.ShowDialog(this, page) == restart)
            {
                RestartEditor();
            }
            return;
        }

        MessageBox.Show(this, text, AppTitle + " – Update", MessageBoxButtons.OK,
            result is { Reachable: true } ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
    }

    // Beim Neustart nicht noch einmal nach ungespeicherten Aenderungen fragen - das ist dann schon geklaert.
    private bool _restarting;

    /// <summary>Beendet den Editor und startet ihn mit derselben Konfigurationsdatei neu (nach einem Selbst-Update).</summary>
    private void RestartEditor()
    {
        if (!ConfirmDiscard())
        {
            return;
        }
        try
        {
            var start = new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!)
            {
                UseShellExecute = false,
                WorkingDirectory = Environment.CurrentDirectory
            };
            if (_path != null)
            {
                start.ArgumentList.Add(_path);
            }
            System.Diagnostics.Process.Start(start);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, L.T($"Der Neustart ist nicht gelungen:\r\n{ex.Message}\r\n\r\nBitte den Editor von Hand neu starten.", $"The restart failed:\r\n{ex.Message}\r\n\r\nPlease restart the editor manually."), AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        _restarting = true;
        Close();
    }

    private void NewConfig()
    {
        if (ConfirmDiscard())
        {
            SetRoot(new AppConfig());
            _path = null;
            _dirty = false;
            _fileHadComments = false;
            ShowConfig();
        }
    }

    private void OpenFile(string file)
    {
        try
        {
            var json = File.ReadAllText(file);
            SetRoot(AppConfig.FromJson(json, file));
            _path = file;
            RefreshAutostartStatus(); // Hinweis, wenn der Autostart eine andere Datei nimmt
            _dirty = false;
            // Die Standardkommentare schreibt ToJson bei jedem Speichern neu. Eigene Kommentare kann die
            // Serialisierung nicht erhalten - vor dem ersten Ueberschreiben nachfragen.
            _fileHadComments = AppConfig.HasOwnComments(json);
            ShowConfig();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
            ShowConfig();
        }
    }

    private bool Save(bool askForName)
    {
        var target = _path;
        if (askForName || target == null)
        {
            using var dialog = new SaveFileDialog
            {
                Filter = L.T("BgInfo-Konfiguration (*.json)|*.json", "BgInfo configuration (*.json)|*.json"),
                FileName = _path != null ? Path.GetFileName(_path) : AppConfig.FileName,
                InitialDirectory = _path != null ? Path.GetDirectoryName(_path) : null
            };
            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                return false;
            }
            target = dialog.FileName;
        }
        else if (_fileHadComments && MessageBox.Show(this,
                     L.T("Diese Datei enthält eigene Kommentare. Der Editor schreibt beim Speichern nur seine Standardkommentare – eigene gehen verloren.\r\n" +
                     "Eigene Anmerkungen lassen sich im Reiter „Datei und Felder“ als Beschreibung eintragen; die bleibt erhalten.\r\n\r\nTrotzdem überschreiben?",
                     "This file contains its own comments. When saving, the editor writes only its standard comments – your own are lost.\r\n" +
                     "Your own notes can be entered as a description in the tab “File and fields”; that is kept.\r\n\r\nOverwrite anyway?"),
                     AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
        {
            return false;
        }

        CheckBackgroundFit(Path.GetDirectoryName(Path.GetFullPath(target)) ?? ConfigDirectory);

        // Rechnerlisten bereinigt speichern - auch wenn Doppelte schon in der geladenen Datei standen
        // oder das Feld beim Klick auf "Speichern" noch den Fokus hatte.
        _config.Hosts.MigrateLegacyLists();
        var listEntries = _config.Hosts.Groups.Sum(group => group.Match.Count);
        foreach (var group in _config.Hosts.Groups)
        {
            group.Match = HostsConfig.Normalize(group.Match);
        }
        var removedDuplicates = listEntries - _config.Hosts.Groups.Sum(group => group.Match.Count);
        if (removedDuplicates > 0)
        {
            ReloadControls();
        }

        try
        {
            // Im Profil: dessen Abweichungen in die Datei, gespeichert wird immer die ganze Datei.
            CommitProfile();
            File.WriteAllText(target, _root.ToJson());
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, L.T($"Speichern fehlgeschlagen: {ex.Message}", $"Saving failed: {ex.Message}"), AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }

        _path = target;
        _dirty = false;
        _fileHadComments = false;
        UpdateTitle();
        RefreshUpdateState();
        _status.Text = L.T($"Gespeichert: {target}", $"Saved: {target}") + (removedDuplicates > 0 ? L.T($" – {removedDuplicates} doppelte Einträge aus den Rechnerlisten entfernt", $" – {removedDuplicates} duplicate entries removed from the computer lists") : "");
        return true;
    }

    // Fuer welche Lage die Frage nach der Anpassung schon mit "beibehalten" beantwortet wurde.
    private string? _fitQuestionDeclinedFor;

    /// <summary>
    /// Vor dem Speichern: Gibt es fuer die Monitore dieses Rechners ein Hintergrundbild in passender
    /// Aufloesung? Wenn nicht und die gewaehlte Anpassung einen Teil des Ersatzbildes abschneiden
    /// wuerde, darauf hinweisen und die Anpassung auf "alles sichtbar" umstellen (Dehnen oder Anpassen).
    /// </summary>
    private void CheckBackgroundFit(string configDirectory)
    {
        try
        {
            var fit = _config.Wallpaper.Fit;
            // Auf einer Kopie pruefen: relative Pfade gelten relativ zum Ordner, in den gespeichert wird.
            var probe = AppConfig.FromJson(_config.ToJson(), "Editor");
            probe.BaseDirectory = configDirectory;
            var baseImage = ResolveBaseImage(probe);
            if (baseImage == null)
            {
                return;
            }

            foreach (var monitor in WallpaperInterop.GetMonitors())
            {
                // Eine eigene Zuordnung fuer diese Aufloesung ist eine bewusste Wahl - dann nicht nachfragen.
                var (image, choice) = probe.ResolveWallpaperFor(baseImage, monitor.Width, monitor.Height);
                if (image == null || choice == WallpaperChoice.Override || WallpaperRenderer.TryGetImageSize(image) is not { } size
                    || !WallpaperRenderer.CutsOffImage(fit, size, monitor))
                {
                    continue;
                }

                var situation = $"{image}|{monitor.Width}x{monitor.Height}|{fit}";
                if (situation == _fitQuestionDeclinedFor)
                {
                    return;
                }

                var wanted = $"{Path.GetFileNameWithoutExtension(baseImage)}_{monitor.Width}x{monitor.Height}{Path.GetExtension(baseImage)}";
                var consequence = fit switch
                {
                    WallpaperFit.None => L.T("Mit der Anpassung „Keine“ skaliert Windows das Bild samt Info-Panel selbst. Weil das Seitenverhältnis nicht zum Bildschirm passt, schneidet Windows dabei einen Teil ab – auch vom Panel. Die Vorschau zeigt das nicht.",
                        "With the fit “None”, Windows scales the image including the info panel itself. Because the aspect ratio does not match the screen, Windows cuts off a part – of the panel too. The preview does not show this."),
                    WallpaperFit.Fill => L.T("Mit der Anpassung „Ausfüllen“ wird der überstehende Teil des Bildes abgeschnitten.", "With the fit “Fill”, the overhanging part of the image is cut off."),
                    _ => L.T("Mit der gewählten Anpassung wird das Bild nicht auf den Bildschirm gebracht – ein Teil fehlt oder es bleiben Ränder.", "With the chosen fit, the image does not fit the screen – a part is missing or borders remain.")
                };
                var answer = MessageBox.Show(this,
                    L.T($"Für diesen Bildschirm ({monitor.Width} × {monitor.Height}) gibt es kein eigenes Hintergrundbild.\r\n\r\n", $"There is no separate background image for this screen ({monitor.Width} × {monitor.Height}).\r\n\r\n") +
                    (probe.Wallpaper.ResolutionVariants ? L.T($"Gesucht:\t\t{wanted}\r\n", $"Looked for:\t{wanted}\r\n") : L.T("Bilder je Auflösung sind abgeschaltet.\r\n", "Images per resolution are switched off.\r\n")) +
                    L.T($"Verwendet wird:\t{Path.GetFileName(image)} ({size.Width} × {size.Height})\r\n", $"Used:\t\t{Path.GetFileName(image)} ({size.Width} × {size.Height})\r\n") +
                    L.T($"Ordner:\t\t{Path.GetDirectoryName(image)}\r\n\r\n", $"Folder:\t\t{Path.GetDirectoryName(image)}\r\n\r\n") +
                    consequence + "\r\n\r\n" +
                    L.T("Damit das ganze Bild zu sehen ist, die Anpassung umstellen?\r\n\r\n" +
                    "Ja\t\t= „Dehnen“: füllt den Bildschirm, das Bild wird verzerrt\r\n" +
                    "Nein\t\t= „Anpassen“: unverzerrt, Ränder in der Hintergrundfarbe\r\n" +
                    "Abbrechen\t= Einstellung beibehalten",
                    "Change the fit so that the whole image is visible?\r\n\r\n" +
                    "Yes\t\t= “Stretch”: fills the screen, the image is distorted\r\n" +
                    "No\t\t= “Fit”: undistorted, borders in the background color\r\n" +
                    "Cancel\t\t= keep the setting"),
                    AppTitle, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button1);

                if (answer == DialogResult.Cancel)
                {
                    _fitQuestionDeclinedFor = situation;
                }
                else
                {
                    _config.Wallpaper.Fit = answer == DialogResult.Yes ? WallpaperFit.Stretch : WallpaperFit.Fit;
                    ReloadControls();
                    SchedulePreview();
                }
                return; // eine Frage genuegt, auch bei mehreren Monitoren
            }
        }
        catch
        {
            // Die Pruefung ist ein Hinweis - sie darf das Speichern nie verhindern.
        }
    }

    /// <summary>Speichert und laesst die eigentliche Arbeit BGInfo-Reloaded.exe tun - so wird genau der Weg benutzt, der spaeter auch auf den Zielrechnern laeuft.</summary>
    /// <summary>
    /// Speichert und fuehrt BGInfo-Reloaded.exe mit dieser Konfiguration aus. Mit
    /// <paramref name="exitAfter"/> schliesst sich der Editor danach - aber nur, wenn es geklappt hat.
    /// </summary>
    private async void Apply(bool exitAfter)
    {
        var exe = Path.Combine(Path.GetDirectoryName(Environment.ProcessPath) ?? "", "BGInfo-Reloaded.exe");
        if (!File.Exists(exe))
        {
            MessageBox.Show(this, L.T($"BGInfo-Reloaded.exe wurde nicht neben dem Editor gefunden:\r\n{exe}", $"BGInfo-Reloaded.exe was not found next to the editor:\r\n{exe}"), AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if ((_dirty || _path == null) && !Save(false))
        {
            return;
        }

        try
        {
            _status.Text = L.T("Wende an…", "Applying…");
            using var process = Process.Start(new ProcessStartInfo(exe, $"--config \"{_path}\"") { UseShellExecute = false })
                ?? throw new InvalidOperationException(L.T("Prozess konnte nicht gestartet werden.", "Process could not be started."));
            await process.WaitForExitAsync();
            _status.Text = process.ExitCode == 0
                ? L.T("Angewendet – das Wallpaper wurde gesetzt.", "Applied – the wallpaper was set.")
                : L.T($"BGInfo-Reloaded.exe meldet einen Fehler (Exit-Code {process.ExitCode}). Details: {RunLog.LogFile}", $"BGInfo-Reloaded.exe reports an error (exit code {process.ExitCode}). Details: {RunLog.LogFile}");
            if (exitAfter)
            {
                if (process.ExitCode == 0)
                {
                    Close(); // gespeichert ist schon - es folgt keine Rueckfrage
                }
                else
                {
                    MessageBox.Show(this, _status.Text + L.T("\r\n\r\nDer Editor bleibt geöffnet.", "\r\n\r\nThe editor stays open."), AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }
        catch (Exception ex)
        {
            _status.Text = L.T($"Anwenden fehlgeschlagen: {ex.Message}", $"Applying failed: {ex.Message}");
        }
    }

    // ------------------------------------------------------------------ Vorschau

    /// <summary>Zeigt bzw. verbirgt die orange Zeile "dieser Rechner ist ausgeschlossen" links unten.</summary>
    private void ShowHostNote(string note)
    {
        _previewHostNote.Text = note;
        _previewHostNote.Visible = note.Length > 0;
        _previewHostNote.Cursor = note.Contains("Klick:") || note.Contains("Click:") ? Cursors.Hand : Cursors.Default;
        _tips.SetToolTip(_previewHostNote, note);
    }

    /// <summary>Bei ausgeblendeter Vorschau: nur pruefen, ob dieser Rechner ausgeschlossen ist (im Hintergrund, wegen der Listendateien).</summary>
    private async void UpdateHostNoteWithoutPreview()
    {
        var generation = ++_previewGeneration;
        var json = _config.ToJson();
        var profile = _profile;
        var baseDirectory = ConfigDirectory;
        try
        {
            var note = await Task.Run(() =>
            {
                var config = AppConfig.FromJson(json, "Editor");
                config.BaseDirectory = baseDirectory;
                config.ActiveProfile = profile;
                config.ResolveHostFiles();
                return DescribeHostExclusion(config);
            });
            if (generation == _previewGeneration)
            {
                ShowHostNote(note);
            }
        }
        catch
        {
            // die Meldung dazu liefert die Vorschau, sobald sie wieder eingeschaltet ist
        }
    }

    /// <summary>Was BGInfo-Reloaded.exe auf diesem Rechner laut White-/Blacklist tut - leer, wenn er nicht ausgeschlossen ist.</summary>
    private static string DescribeHostExclusion(AppConfig config)
    {
        var hostNames = new[] { Environment.MachineName, new ValueResolver().Expand("{fqdn}") };
        var group = config.Hosts.FindGroup(hostNames, out var matchedBy);
        // Die Vorschau zeigt das bearbeitete Profil (config.ActiveProfile) - sagen, wenn dieser Rechner ein anderes bekommt.
        if (group is { UsesProfile: true } && !string.Equals(group.Profile, config.ActiveProfile, StringComparison.OrdinalIgnoreCase))
        {
            return L.T($"Hinweis: {Environment.MachineName} fällt in die Gruppe „{group.Name}“ (passt auf \"{matchedBy}\") – BGInfo-Reloaded.exe verwendet hier das Profil „{group.Profile}“. "
                + $"Die Vorschau zeigt {(config.ActiveProfile == null ? "das Standardprofil" : $"das Profil „{config.ActiveProfile}“")}. Klick: dieses Profil bearbeiten.",
                $"Note: {Environment.MachineName} falls into the group “{group.Name}” (matches \"{matchedBy}\") – BGInfo-Reloaded.exe uses the profile “{group.Profile}” here. "
                + $"The preview shows {(config.ActiveProfile == null ? "the default profile" : $"the profile “{config.ActiveProfile}”")}. Click: edit this profile.");
        }
        if (group is { UsesProfile: false, UsesOwnConfig: false, Excludes: false } && config.ActiveProfile != null)
        {
            return L.T($"Hinweis: {Environment.MachineName} fällt in die Gruppe „{group.Name}“ und bekommt das Standardprofil. Die Vorschau zeigt das Profil „{config.ActiveProfile}“. Klick: Standardprofil bearbeiten.",
                $"Note: {Environment.MachineName} falls into the group “{group.Name}” and gets the default profile. The preview shows the profile “{config.ActiveProfile}”. Click: edit the default profile.");
        }
        if (group == null && config.ActiveProfile != null)
        {
            return L.T($"Hinweis: {Environment.MachineName} steht in keiner Gruppe und bekommt das Standardprofil. Die Vorschau zeigt das Profil „{config.ActiveProfile}“. Klick: Standardprofil bearbeiten.",
                $"Note: {Environment.MachineName} is in no group and gets the default profile. The preview shows the profile “{config.ActiveProfile}”. Click: edit the default profile.");
        }
        if (group is { UsesOwnConfig: true })
        {
            return L.T($"Achtung: {Environment.MachineName} fällt in die Gruppe „{group.Name}“ (passt auf \"{matchedBy}\") – BGInfo-Reloaded.exe verwendet hier {group.Config}. Die Vorschau zeigt die geöffnete Datei.",
                $"Attention: {Environment.MachineName} falls into the group “{group.Name}” (matches \"{matchedBy}\") – BGInfo-Reloaded.exe uses {group.Config} here. The preview shows the open file.");
        }
        return config.Hosts.Allows(hostNames, out var reason) ? ""
            : L.T($"Achtung: {Environment.MachineName} {reason} – ", $"Attention: {Environment.MachineName} {reason} – ") + (config.Hosts.OnExcluded == ExcludedAction.Skip
                ? L.T("BGInfo-Reloaded.exe ändert hier nichts. Die Vorschau zeigt das Panel trotzdem.", "BGInfo-Reloaded.exe changes nothing here. The preview shows the panel anyway.")
                : L.T("BGInfo-Reloaded.exe setzt hier nur den Hintergrund, ohne Panel. Die Vorschau zeigt das Panel trotzdem.", "BGInfo-Reloaded.exe only sets the background here, without panel. The preview shows the panel anyway."));
    }

    // ------------------------------------------------------------------ Gemerkte Aufteilung des Fensters

    private static string LayoutFile => Path.Combine(WallpaperState.StateDirectory, "editor-layout.txt");

    /// <summary>Gemerkte Einstellungen der Oberflaeche je Benutzer ("schluessel=wert" je Zeile); leer, wenn es noch keine gibt.</summary>
    private static Dictionary<string, string> ReadLayout()
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (File.Exists(LayoutFile))
            {
                foreach (var line in File.ReadAllLines(LayoutFile))
                {
                    var equals = line.IndexOf('=');
                    if (equals > 0)
                    {
                        result[line[..equals].Trim()] = line[(equals + 1)..].Trim();
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // dann eben mit der Grundeinstellung
        }
        return result;
    }

    private static void SaveLayout(string key, string value)
    {
        try
        {
            var layout = ReadLayout();
            layout[key] = value;
            Directory.CreateDirectory(WallpaperState.StateDirectory);
            File.WriteAllLines(LayoutFile, layout.Select(pair => $"{pair.Key}={pair.Value}"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // nur Komfort
        }
    }

    /// <summary>Gemerkte Sprache des Editors ("language=de"/"en"/"auto"); null = Windows-Anzeigesprache.</summary>
    internal static UiLanguage? SavedEditorLanguage() =>
        ReadLayout().TryGetValue("language", out var value) ? L.Parse(value) : null;

    /// <summary>Sprache des Editors beim Start: gemerkte Einstellung, sonst die von Windows.</summary>
    internal static UiLanguage EditorLanguage() => SavedEditorLanguage() ?? L.FromSystem();

    private static void SetMinSizes(SplitContainer split, int pixels)
    {
        try
        {
            var size = split.Orientation == Orientation.Vertical ? split.Width : split.Height;
            if (size > pixels * 2 + split.SplitterWidth)
            {
                split.Panel1MinSize = pixels;
                split.Panel2MinSize = pixels;
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            // dann ohne Mindestgroesse
        }
    }

    /// <summary>Teiler auf einen gemerkten Anteil (0 bis 1) setzen; Fehler beim Zeichnen (gesperrte Sitzung) uebergehen.</summary>
    private static void RestoreSplit(SplitContainer split, string key, double fallback)
    {
        try
        {
            var size = split.Orientation == Orientation.Vertical ? split.Width : split.Height;
            var ratio = ReadLayout().TryGetValue(key, out var text) && double.TryParse(text, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var stored) ? stored : fallback;
            var distance = (int)Math.Round(size * Math.Clamp(ratio, 0.1, 0.9));
            if (distance > split.Panel1MinSize && distance < size - split.Panel2MinSize)
            {
                split.SplitterDistance = distance;
            }
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException or InvalidOperationException or ArgumentException)
        {
            // kein benutzbarer Bildschirm - Aufteilung ist nur Komfort
        }
        split.SplitterMoved += (_, _) =>
        {
            var size = split.Orientation == Orientation.Vertical ? split.Width : split.Height;
            if (size > 0)
            {
                SaveLayout(key, (split.SplitterDistance / (double)size).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
            }
        };
    }

    /// <summary>Merkt sich je Benutzer, ob der Vorschaubereich eingeblendet ist.</summary>
    private static string PreviewSettingFile => Path.Combine(WallpaperState.StateDirectory, "editor-preview.txt");

    private bool _previewEnabled = ReadPreviewSetting();

    private static bool ReadPreviewSetting()
    {
        try
        {
            return !File.Exists(PreviewSettingFile) || File.ReadAllText(PreviewSettingFile).Trim() != "0";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    /// <summary>Blendet den Vorschaubereich ein oder aus; ausgeblendet wird auch nicht gerendert.</summary>
    private void SetPreviewEnabled(bool enabled)
    {
        _previewEnabled = enabled;
        _split.Panel2Collapsed = !enabled;
        try
        {
            Directory.CreateDirectory(WallpaperState.StateDirectory);
            File.WriteAllText(PreviewSettingFile, enabled ? "1" : "0");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // nur eine Bequemlichkeit - dann gilt die Wahl eben bis zum Schliessen
        }
        if (enabled)
        {
            RenderPreview();
        }
        else
        {
            _previewTimer.Stop();
            _previewGeneration++; // ein noch laufendes Rendern verwerfen
            _status.Text = L.T("Vorschau ausgeblendet – „Vorschau anzeigen“ zeigt die Darstellung weiterhin als Vollbild.", "Preview hidden – “Show preview” still shows the result full screen.");
        }
    }

    private void SchedulePreview()
    {
        _previewTimer.Stop();
        // Auch ohne Vorschau laeuft der Zeitgeber: dann wird nur der Hinweis "Rechner ausgeschlossen" aktualisiert.
        _previewTimer.Start();
    }

    private async void RenderPreview()
    {
        _previewTimer.Stop();
        if (!_previewEnabled)
        {
            _status.Text = L.T("Vorschau ist ausgeblendet – oben „Vorschau“ einschalten.", "Preview is hidden – switch on “Preview” at the top.");
            UpdateHostNoteWithoutPreview();
            return;
        }
        var generation = ++_previewGeneration;
        // Als Text uebergeben: der Hintergrund-Thread arbeitet auf einer eigenen Kopie, waehrend hier weiter editiert wird.
        var json = _config.ToJson();
        var profile = _profile;
        var file = Path.Combine(Path.GetTempPath(), $"BGInfo-Reloaded-Editor-preview-{Environment.ProcessId}-{generation}.jpg");
        _status.Text = L.T("Vorschau wird gerendert…", "Rendering preview…");

        // Relative Pfade gelten relativ zur Konfigurationsdatei - bei einer noch ungespeicherten zum Ordner des Editors.
        var baseDirectory = ConfigDirectory;

        try
        {
            var (note, panel, hostNote) = await Task.Run(() =>
            {
                var config = AppConfig.FromJson(json, "Editor");
                config.BaseDirectory = baseDirectory;
                config.ActiveProfile = profile;
                var includeNote = config.ResolveInclude();
                // Auch die Listendateien nur auf der Kopie lesen - ihre Eintraege gehoeren nicht in die gespeicherte Datei.
                var notes = config.ResolveHostFiles();
                if (includeNote != null)
                {
                    notes.Insert(0, includeNote);
                }
                var (text, rectangle, host) = RenderToFile(config, file);
                return (notes.Count > 0 ? $"{text} – {string.Join(" – ", notes)}" : text, rectangle, host);
            });
            if (generation != _previewGeneration)
            {
                return; // inzwischen wurde weiter editiert, das neuere Bild folgt
            }
            ShowHostNote(hostNote);

            Bitmap image;
            using (var stream = File.OpenRead(file))
            using (var loaded = Image.FromStream(stream))
            {
                image = new Bitmap(loaded);
            }

            Bitmap? detail = null;
            if (!panel.IsEmpty)
            {
                var crop = Rectangle.Intersect(Rectangle.Inflate(panel, 24, 24), new Rectangle(Point.Empty, image.Size));
                if (crop.Width > 0 && crop.Height > 0)
                {
                    detail = image.Clone(crop, image.PixelFormat);
                }
            }

            var previous = _preview.Image;
            var previousDetail = _detail.Image;
            _preview.Image = image;
            _detail.Image = detail;
            previous?.Dispose();
            previousDetail?.Dispose();
            FitDetail();
            _status.Text = note;
        }
        catch (Exception ex)
        {
            if (generation == _previewGeneration)
            {
                _status.Text = L.T($"Vorschau nicht möglich: {ex.Message}", $"Preview not possible: {ex.Message}");
            }
        }
        finally
        {
            try
            {
                File.Delete(file);
            }
            catch
            {
                // Temp-Datei, raeumt Windows irgendwann auf
            }
        }
    }

    /// <summary>
    /// Zeigt die aktuelle Darstellung als Vollbild im Vordergrund - ohne Rahmen, Taskleiste und
    /// Desktop, auf dem Bildschirm des Editors und fuer dessen Aufloesung gerendert. Das Wallpaper
    /// des Rechners bleibt unberuehrt. Esc, eine Taste oder ein Klick schliesst.
    /// </summary>
    private async void ShowFullscreenPreview()
    {
        var json = _config.ToJson();
        var profile = _profile;
        var baseDirectory = ConfigDirectory;
        var screen = Screen.FromControl(this);
        var monitors = WallpaperInterop.GetMonitors();
        var center = new Point(screen.Bounds.Left + screen.Bounds.Width / 2, screen.Bounds.Top + screen.Bounds.Height / 2);
        var monitor = monitors.FirstOrDefault(m => center.X >= m.Left && center.X < m.Left + m.Width && center.Y >= m.Top && center.Y < m.Top + m.Height)
            ?? monitors.First(m => m.IsPrimary);
        var file = Path.Combine(Path.GetTempPath(), $"BGInfo-Reloaded-Editor-fullscreen-{Environment.ProcessId}.jpg");
        _status.Text = L.T("Vollbild-Vorschau wird gerendert…", "Rendering full-screen preview…");

        try
        {
            var (note, _, hostNote) = await Task.Run(() =>
            {
                var config = AppConfig.FromJson(json, "Editor");
                config.BaseDirectory = baseDirectory;
                config.ActiveProfile = profile;
                config.ResolveInclude();
                config.ResolveHostFiles();
                return RenderToFile(config, file, monitor);
            });
            if (hostNote.Length > 0)
            {
                note += " – " + hostNote;
            }

            Bitmap image;
            using (var stream = File.OpenRead(file))
            using (var loaded = Image.FromStream(stream))
            {
                image = new Bitmap(loaded);
            }

            using (image)
            using (var view = new Form
            {
                FormBorderStyle = FormBorderStyle.None,
                StartPosition = FormStartPosition.Manual,
                Bounds = screen.Bounds,
                TopMost = true,
                ShowInTaskbar = false,
                BackColor = Color.Black,
                KeyPreview = true,
                Cursor = Cursors.Hand,
                Text = L.T("Vorschau – ", "Preview – ") + AppTitle
            })
            {
                // Zoom: das Bild hat genau die Aufloesung des Bildschirms; nur bei Anpassung "Keine"
                // (Originalgroesse des Bildes) wird es hier eingepasst.
                var picture = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, Image = image };
                view.Controls.Add(picture);
                view.KeyDown += (_, _) => view.Close();
                picture.MouseDown += (_, _) => view.Close();
                _status.Text = note + L.T(" – Vollbild: Esc, Taste oder Klick schließt", " – full screen: Esc, any key or click closes");
                view.ShowDialog(this);
            }
            _status.Text = note;
        }
        catch (Exception ex)
        {
            _status.Text = L.T($"Vorschau nicht möglich: {ex.Message}", $"Preview not possible: {ex.Message}");
        }
        finally
        {
            try
            {
                File.Delete(file);
            }
            catch
            {
                // Temp-Datei, raeumt Windows irgendwann auf
            }
        }
    }

    /// <summary>Originalgroesse, solange das Panel in das Feld passt - sonst verkleinern statt abschneiden.</summary>
    /// <summary>Eingepasst (Standard: so gross, wie der Platz erlaubt) oder in Originalgroesse - dann nur verkleinert, wenn es nicht passt.</summary>
    private void FitDetail()
    {
        if (_detail.Image is { } image)
        {
            _detail.SizeMode = !_detailOriginalSize || image.Width > _detail.ClientSize.Width || image.Height > _detail.ClientSize.Height
                ? PictureBoxSizeMode.Zoom
                : PictureBoxSizeMode.CenterImage;
        }
    }

    /// <summary>
    /// Rendert die Vorschau. Das Panel wird immer gezeichnet - auch wenn dieser Rechner laut White-
    /// oder Blacklist keins bekaeme: wer die Konfiguration auf einem ausgeschlossenen Rechner pflegt,
    /// muss trotzdem sehen, was er einstellt. "HostNote" sagt dann, was die exe hier wirklich taete.
    /// </summary>
    private static (string Note, Rectangle Panel, string HostNote) RenderToFile(AppConfig config, string file, MonitorTarget? target = null)
    {
        var monitor = target ?? WallpaperInterop.GetMonitors().FirstOrDefault(m => m.IsPrimary) ?? WallpaperInterop.GetMonitors().First();
        var hostNames = new[] { Environment.MachineName, new ValueResolver().Expand("{fqdn}") };
        var allowed = config.Hosts.Allows(hostNames, out var reason);
        var lines = SystemInfoCollector.Collect(config);

        // Dieselbe Auswahl wie in BGInfo-Reloaded.exe: eigene Zuordnung, Bild je Aufloesung, Standardbild.
        var (image, _) = config.ResolveWallpaperFor(ResolveBaseImage(config), monitor.Width, monitor.Height);

        var panel = WallpaperRenderer.Render(lines, file, image, config, monitor);

        var note = L.T($"Vorschau für {monitor}", $"Preview for {monitor}");
        note += image != null ? L.T($" – Hintergrund: {Path.GetFileName(image)}", $" – background: {Path.GetFileName(image)}") : L.T(" – kein Hintergrundbild gefunden", " – no background image found");
        if (image != null && WallpaperRenderer.TryGetImageSize(image) is { } size && WallpaperRenderer.CutsOffImage(config.Wallpaper.Fit, size, monitor))
        {
            // Bei None zeigt die Vorschau das unskalierte Bild - auf dem Desktop skaliert Windows es noch.
            note += config.Wallpaper.Fit == WallpaperFit.None
                ? L.T($" ({size.Width} × {size.Height}) – ACHTUNG: Anpassung „Keine“, Windows skaliert und beschneidet das Bild samt Panel selbst; die Vorschau zeigt das nicht",
                    $" ({size.Width} × {size.Height}) – WARNING: fit “None”, Windows scales and crops the image including the panel itself; the preview does not show this")
                : L.T($" ({size.Width} × {size.Height}) – Achtung: passt nicht zum Bildschirm, ein Teil des Bildes ist nicht zu sehen",
                    $" ({size.Width} × {size.Height}) – attention: does not fit the screen, part of the image is not visible");
        }
        return (note, panel, DescribeHostExclusion(config));
    }

    /// <summary>
    /// Wie BGInfo-Reloaded.exe: festes Bild aus der Konfiguration, sonst das gemerkte Original, sonst das
    /// aktuelle Wallpaper - aber ohne dabei original.txt zu schreiben (der Editor soll nichts am
    /// Zustand des Rechners veraendern).
    /// </summary>
    private static string? ResolveBaseImage(AppConfig config)
    {
        var configured = config.ResolveWallpaperPath();
        if (configured != null && (File.Exists(configured) || (config.Wallpaper.ResolutionVariants && WallpaperState.HasAnyResolutionVariant(configured))))
        {
            return configured;
        }

        return WallpaperState.PeekOriginalWallpaper();
    }
}
