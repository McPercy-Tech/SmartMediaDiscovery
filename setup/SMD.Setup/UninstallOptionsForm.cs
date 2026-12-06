namespace SMD.Setup;

internal sealed class UninstallOptionsForm : Form
{
    private static readonly Color Canvas = Color.FromArgb(20, 25, 33);
    private static readonly Color Card = Color.FromArgb(31, 39, 51);
    private static readonly Color Accent = Color.FromArgb(73, 157, 224);
    private static readonly Color TextMain = Color.FromArgb(238, 242, 247);
    private static readonly Color TextMuted = Color.FromArgb(180, 193, 207);
    private readonly RadioButton _keep = new();
    private readonly RadioButton _delete = new();

    public bool DeleteConfigurationFiles => _delete.Checked && _delete.Enabled;

    public UninstallOptionsForm(SmdConfigurationInfo configurationInfo)
    {
        Text = "SMD Setup – gespeicherte Einstellungen";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(760, 550);
        BackColor = Canvas;
        ForeColor = TextMain;
        Font = new Font("Segoe UI", 9.5F);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(22),
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Canvas
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
        Controls.Add(root);

        var header = new Panel { Dock = DockStyle.Fill, BackColor = Canvas };
        header.Controls.Add(new Label
        {
            Text = "WAS SOLL MIT DEINEN SMD-EINSTELLUNGEN GESCHEHEN?",
            AutoSize = true,
            ForeColor = TextMain,
            Font = new Font("Segoe UI Semibold", 15F, FontStyle.Bold),
            Location = new Point(0, 0)
        });
        header.Controls.Add(new Label
        {
            Text = "Du entscheidest, ob Verbindungen und Listen für eine spätere Neuinstallation erhalten bleiben.",
            AutoSize = true,
            ForeColor = Accent,
            Font = new Font("Segoe UI", 9F),
            Location = new Point(2, 38)
        });
        root.Controls.Add(header, 0, 0);

        var body = new Panel { Dock = DockStyle.Fill, BackColor = Card, Padding = new Padding(18), AutoScroll = true };
        root.Controls.Add(body, 0, 1);

        _keep.Text = "Einstellungen behalten (empfohlen)";
        _keep.Checked = true;
        _keep.AutoSize = true;
        _keep.Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold);
        _keep.ForeColor = TextMain;
        _keep.Location = new Point(18, 18);
        body.Controls.Add(_keep);

        var keepDescription = new Label
        {
            Text = "Deine Radarr-, Sonarr- und Lidarr-Verbindungen, API-Schlüssel sowie MDBList-URLs und Listen bleiben gespeichert. Bei einer späteren Neuinstallation stehen sie wieder zur Verfügung.",
            AutoSize = true,
            MaximumSize = new Size(650, 0),
            ForeColor = TextMuted,
            Location = new Point(42, 48)
        };
        body.Controls.Add(keepDescription);

        _delete.Text = "SMD-Einstellungen und API-Schlüssel ebenfalls löschen";
        _delete.AutoSize = true;
        _delete.Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold);
        _delete.ForeColor = TextMain;
        _delete.Location = new Point(18, keepDescription.Bottom + 27);
        _delete.Enabled = configurationInfo.Files.Count > 0;
        body.Controls.Add(_delete);

        var deleteDescription = new Label
        {
            Text = "Entfernt die eindeutig erkannte SMD-Konfigurationsdatei aus Embys Konfigurationsordner. Darin gespeicherte API-Schlüssel, Dienstadressen und MDBList-Listen stehen danach nicht mehr für eine Neuinstallation bereit.",
            AutoSize = true,
            MaximumSize = new Size(650, 0),
            ForeColor = TextMuted,
            Location = new Point(42, _delete.Bottom + 8)
        };
        body.Controls.Add(deleteDescription);

        var locationHeading = new Label
        {
            Text = "Speicherort der SMD-Konfiguration",
            AutoSize = true,
            Font = new Font("Segoe UI Semibold", 9.5F, FontStyle.Bold),
            ForeColor = Accent,
            Location = new Point(18, deleteDescription.Bottom + 24)
        };
        body.Controls.Add(locationHeading);

        var pathsText = configurationInfo.Files.Count > 0
            ? string.Join(Environment.NewLine, configurationInfo.Files)
            : "Emby-Konfigurationsordner: " + configurationInfo.DirectoryPath + Environment.NewLine + "Es wurde keine SMD-Konfigurationsdatei eindeutig erkannt. Aus Sicherheitsgründen bietet das Setup deshalb keine Löschung an.";
        var paths = new TextBox
        {
            Text = pathsText,
            ReadOnly = true,
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Color.FromArgb(15, 19, 25),
            ForeColor = TextMuted,
            Font = new Font("Consolas", 8.5F),
            Location = new Point(18, locationHeading.Bottom + 8),
            Size = new Size(660, 82),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
        body.Controls.Add(paths);

        var note = new Label
        {
            Text = "Hinweis: Beim Löschen werden die erkannten SMD-Konfigurationsdateien normal aus dem Emby-Konfigurationsordner entfernt. Das ist kein garantiertes sicheres Überschreiben des Datenträgers.",
            AutoSize = true,
            MaximumSize = new Size(660, 0),
            ForeColor = TextMuted,
            Location = new Point(18, paths.Bottom + 10)
        };
        body.Controls.Add(note);

        var footer = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            BackColor = Canvas,
            Padding = new Padding(0, 10, 0, 0)
        };
        root.Controls.Add(footer, 0, 2);
        var cancel = new Button
        {
            Text = "Abbrechen",
            Width = 120,
            Height = 36,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(52, 63, 78),
            ForeColor = TextMain,
            Margin = new Padding(8, 0, 0, 0)
        };
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        var next = new Button
        {
            Text = "Weiter",
            Width = 120,
            Height = 36,
            FlatStyle = FlatStyle.Flat,
            BackColor = Accent,
            ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold),
            Margin = new Padding(8, 0, 0, 0)
        };
        next.Click += (_, _) =>
        {
            if (DeleteConfigurationFiles)
            {
                var confirmation = MessageBox.Show(this,
                    "Sollen die angezeigten SMD-Einstellungen und API-Schlüssel wirklich gelöscht werden? Diese Entscheidung kann durch das Setup nicht rückgängig gemacht werden.",
                    "SMD-Konfiguration endgültig löschen?",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning);
                if (confirmation != DialogResult.Yes) return;
            }
            DialogResult = DialogResult.OK;
            Close();
        };
        footer.Controls.AddRange([cancel, next]);
        AcceptButton = next;
        CancelButton = cancel;
    }
}
