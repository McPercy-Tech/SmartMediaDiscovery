using System.Diagnostics;

namespace SMD.Setup;

internal sealed class MainForm : Form
{
    private readonly string _packagePath = ResolvePackagePath();

    private static string ResolvePackagePath()
    {
        var setupDirectory = AppContext.BaseDirectory;
        var adjacentPackage = Path.Combine(setupDirectory, "SMD-Package.zip");
        if (File.Exists(adjacentPackage)) return adjacentPackage;

        // In the development/source tree the Setup EXE is in the project root,
        // while Build-ReleasePackage.ps1 writes the package into Release/.
        var releasePackage = Path.Combine(setupDirectory, "Release", "SMD-Package.zip");
        if (File.Exists(releasePackage)) return releasePackage;

        // Return the primary expected path so the UI can report a useful missing-file state.
        return adjacentPackage;
    }
    private readonly string _logPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SmartMediaDiscovery", "Setup", "logs", "SMD-Setup-" + DateTime.Now.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture) + ".log");
    private readonly InstallerEngine _engine;
    private readonly Label _architectureValue = new();
    private readonly Label _embyValue = new();
    private readonly Label _gatewayValue = new();
    private readonly Label _backendValue = new();
    private readonly Label _installationValue = new();
    private readonly Label _packageValue = new();
    private long _packageFileLength = -1;
    private DateTime _packageFileWriteTimeUtc = DateTime.MinValue;
    private string? _packageVersion;
    private bool _packageValidated;
    private bool _packageValidationFailed;
    private readonly TextBox _activityLog = new();
    private readonly Button _verifyButton = new();
    private readonly Button _infoButton = new();
    private readonly AccessibleActionButton _installButton = new();
    private readonly AccessibleActionButton _updateButton = new();
    private readonly AccessibleActionButton _repairButton = new();
    private readonly AccessibleActionButton _uninstallButton = new();
    private readonly List<Button> _actionButtons = [];
    private readonly System.Windows.Forms.Timer _environmentTimer = new() { Interval = 2000 };
    private bool _isBusy;
    private bool? _lastEmbyRunning;
    private string? _lastStatusRefreshError;

    private static readonly Color Canvas = Color.FromArgb(20, 25, 33);
    private static readonly Color CardBackground = Color.FromArgb(31, 39, 51);
    private static readonly Color CardLightBackground = Color.FromArgb(39, 49, 64);
    private static readonly Color Accent = Color.FromArgb(73, 157, 224);
    private static readonly Color TextMain = Color.FromArgb(238, 242, 247);
    private static readonly Color TextMuted = Color.FromArgb(161, 174, 190);
    private static readonly Color Success = Color.FromArgb(125, 205, 153);
    private static readonly Color Warning = Color.FromArgb(235, 196, 111);

    public MainForm()
    {
        _engine = new InstallerEngine(_packagePath);
        Text = "Smart Media Discovery – Setup";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(980, 760);
        Size = new Size(1180, 880);
        BackColor = Canvas;
        ForeColor = TextMain;
        Font = new Font("Segoe UI", 9.5F, FontStyle.Regular, GraphicsUnit.Point);
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true;

        BuildLayout();
        RefreshEnvironment();
        AppendLog("SMD Setup gestartet. Installieren, Aktualisieren, Reparieren und Deinstallieren verwenden dieselbe Installationsengine.");
        AppendLog("Setup-Protokoll: " + _logPath);
        AppendLog("Das Setup verändert Emby erst nach Auswahl einer Aktion und ausdrücklicher Bestätigung.");
        _environmentTimer.Tick += (_, _) =>
        {
            if (_isBusy || IsDisposed || Disposing) return;
            try
            {
                RefreshEnvironment();
            }
            catch (Exception ex)
            {
                if (!string.Equals(_lastStatusRefreshError, ex.Message, StringComparison.Ordinal))
                    AppendLog("Live-Systemprüfung fehlgeschlagen: " + ex.Message);
                _lastStatusRefreshError = ex.Message;
                _embyValue.Text = "Status nicht verfügbar";
                _embyValue.ForeColor = Warning;
                foreach (var button in _actionButtons) button.Enabled = false;
            }
        };
        Shown += (_, _) => _environmentTimer.Start();
        FormClosed += (_, _) =>
        {
            _environmentTimer.Stop();
            _environmentTimer.Dispose();
        };
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Canvas,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(24)
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 90));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 350));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 205));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(root);

        var header = new Panel { Dock = DockStyle.Fill, BackColor = Canvas };
        var title = new Label
        {
            Text = "SMART MEDIA DISCOVERY",
            Font = new Font("Segoe UI Semibold", 21F, FontStyle.Bold),
            ForeColor = TextMain,
            AutoSize = true,
            Location = new Point(0, 1)
        };
        var subtitle = new Label
        {
            Text = "SETUP  ·  INSTALLATION UND WARTUNG",
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            ForeColor = Accent,
            AutoSize = true,
            Location = new Point(2, 45)
        };
        _infoButton.Text = "INFO & HINWEISE";
        _infoButton.Size = new Size(172, 28);
        _infoButton.FlatStyle = FlatStyle.Flat;
        _infoButton.FlatAppearance.BorderColor = Color.FromArgb(65, 88, 112);
        _infoButton.FlatAppearance.BorderSize = 1;
        _infoButton.BackColor = CardBackground;
        _infoButton.ForeColor = Accent;
        _infoButton.Font = new Font("Segoe UI", 8.5F, FontStyle.Bold);
        _infoButton.Cursor = Cursors.Hand;
        _infoButton.Click += (_, _) =>
        {
            using var info = new SetupInfoForm();
            info.ShowDialog(this);
        };
        header.Controls.AddRange([title, subtitle, _infoButton]);
        void PositionHeaderActions()
        {
            _infoButton.Location = new Point(Math.Max(500, header.ClientSize.Width - _infoButton.Width), 30);
        }
        header.Resize += (_, _) => PositionHeaderActions();
        PositionHeaderActions();
        root.Controls.Add(header, 0, 0);

        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Canvas
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54));
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46));
        root.Controls.Add(content, 0, 1);

        var (actionsCard, actionsBody) = CreateCard("AKTIONEN", "Was möchtest du tun?");
        var actionStack = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = false,
            BackColor = CardBackground,
            Padding = new Padding(0, 2, 0, 2)
        };
        ConfigureActionButton(_installButton, "NEU INSTALLIEREN", "SMD erstmalig auf diesem Emby-Server einrichten", Accent);
        ConfigureActionButton(_updateButton, "AKTUALISIEREN", "Gewünschte SMD-Version einspielen; Einstellungen behalten", CardLightBackground);
        ConfigureActionButton(_repairButton, "REPARIEREN", "Fehlende oder beschädigte SMD-Dateien wiederherstellen", CardLightBackground);
        ConfigureActionButton(_uninstallButton, "DEINSTALLIEREN", "SMD entfernen und die ursprüngliche Emby-Konfiguration wiederherstellen", CardLightBackground);
        _installButton.Click += async (_, _) => await RunActionAsync(SetupAction.Install);
        _updateButton.Click += async (_, _) => await RunActionAsync(SetupAction.Update);
        _repairButton.Click += async (_, _) => await RunActionAsync(SetupAction.Repair);
        _uninstallButton.Click += async (_, _) => await RunActionAsync(SetupAction.Uninstall);
        _actionButtons.AddRange([_installButton, _updateButton, _repairButton, _uninstallButton]);
        actionStack.Controls.AddRange([_installButton, _updateButton, _repairButton, _uninstallButton]);
        actionsBody.Controls.Add(actionStack);
        content.Controls.Add(actionsCard, 0, 0);

        var (systemCard, systemBody) = CreateCard("SYSTEMCHECK", "Erkannte Umgebung");
        var systemGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 6,
            BackColor = CardBackground,
            Padding = new Padding(2, 2, 2, 2)
        };
        systemGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
        systemGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        for (var i = 0; i < 6; i++) systemGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 16.666F));
        AddStatusRow(systemGrid, 0, "Windows", _architectureValue);
        AddStatusRow(systemGrid, 1, "Emby-Prozess", _embyValue);
        AddStatusRow(systemGrid, 2, "SMD Gateway", _gatewayValue);
        AddStatusRow(systemGrid, 3, "Emby-Backend", _backendValue);
        AddStatusRow(systemGrid, 4, "SMD-Installation", _installationValue);
        AddStatusRow(systemGrid, 5, "SMD-Version", _packageValue);
        systemBody.Controls.Add(systemGrid);
        content.Controls.Add(systemCard, 1, 0);

        var (packageCard, packageBody) = CreateCard("PAKETPRÜFUNG", "Release-Paket überprüfen");
        var packagePanel = new Panel { Dock = DockStyle.Fill, BackColor = CardBackground };
        var packageInfo = new Label
        {
            Text = "SMD-Setup liest SMD-Package.zip neben der EXE oder im Unterordner Release. Das Paket ist unabhängig vom Quellcode austauschbar.",
            ForeColor = TextMuted,
            Font = new Font("Segoe UI", 9F),
            AutoSize = false,
            Location = new Point(4, 2),
            Size = new Size(760, 42),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
        _verifyButton.Text = "Paket prüfen";
        _verifyButton.Size = new Size(160, 40);
        _verifyButton.Location = new Point(4, 56);
        _verifyButton.FlatStyle = FlatStyle.Flat;
        _verifyButton.FlatAppearance.BorderSize = 0;
        _verifyButton.BackColor = Accent;
        _verifyButton.ForeColor = Color.White;
        _verifyButton.Font = new Font("Segoe UI Semibold", 9.5F, FontStyle.Bold);
        _verifyButton.Cursor = Cursors.Hand;
        _verifyButton.Click += async (_, _) => await VerifyPackageAsync();
        packagePanel.Controls.AddRange([packageInfo, _verifyButton]);
        packageBody.Controls.Add(packagePanel);
        root.Controls.Add(packageCard, 0, 2);

        var (logCard, logBody) = CreateCard("PROTOKOLL", "Aktivität");
        _activityLog.Dock = DockStyle.Fill;
        _activityLog.Multiline = true;
        _activityLog.ReadOnly = true;
        _activityLog.ScrollBars = ScrollBars.Vertical;
        _activityLog.BorderStyle = BorderStyle.None;
        _activityLog.BackColor = Color.FromArgb(15, 19, 25);
        _activityLog.ForeColor = Color.FromArgb(206, 218, 231);
        _activityLog.Font = new Font("Consolas", 9F);
        _activityLog.Margin = new Padding(0);
        logBody.Controls.Add(_activityLog);
        root.Controls.Add(logCard, 0, 3);
    }

    private static void ConfigureActionButton(AccessibleActionButton button, string heading, string description, Color background)
    {
        button.Text = heading + Environment.NewLine + description;
        button.TextAlign = ContentAlignment.MiddleLeft;
        button.Padding = new Padding(12, 4, 8, 4);
        button.Size = new Size(440, 54);
        button.Margin = new Padding(0, 0, 0, 2);
        button.FlatStyle = FlatStyle.Flat;
        button.UseVisualStyleBackColor = false;
        button.FlatAppearance.BorderSize = 1;
        button.FlatAppearance.BorderColor = Color.FromArgb(54, 67, 85);
        button.FlatAppearance.MouseOverBackColor = Color.FromArgb(48, 62, 80);
        button.FlatAppearance.MouseDownBackColor = Color.FromArgb(57, 78, 101);
        button.BackColor = background;
        button.ForeColor = Color.FromArgb(238, 242, 247);
        button.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        button.Cursor = Cursors.Hand;
        button.Enabled = false;
    }

    private (Panel Card, Panel Body) CreateCard(string eyebrow, string heading)
    {
        var card = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = CardBackground,
            Margin = new Padding(0, 0, 14, 14)
        };
        var eyebrowLabel = new Label
        {
            Text = eyebrow,
            ForeColor = Accent,
            Font = new Font("Segoe UI", 8F, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(16, 11)
        };
        var headingLabel = new Label
        {
            Text = heading,
            ForeColor = TextMain,
            Font = new Font("Segoe UI Semibold", 12F, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(16, 28)
        };
        var body = new Panel
        {
            BackColor = CardBackground,
            Location = new Point(16, 57),
            Size = new Size(Math.Max(100, card.ClientSize.Width - 32), Math.Max(40, card.ClientSize.Height - 68)),
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
        };
        card.Controls.AddRange([body, eyebrowLabel, headingLabel]);
        card.Paint += (_, e) =>
        {
            using var pen = new Pen(Color.FromArgb(54, 67, 85));
            e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
        };
        card.Resize += (_, _) =>
        {
            body.Location = new Point(16, 57);
            body.Size = new Size(Math.Max(100, card.ClientSize.Width - 32), Math.Max(40, card.ClientSize.Height - 68));
        };
        return (card, body);
    }

    private static void AddStatusRow(TableLayoutPanel grid, int row, string name, Label value)
    {
        var label = new Label
        {
            Text = name,
            ForeColor = TextMuted,
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(4, 6, 4, 4)
        };
        value.Text = "Wird geprüft …";
        value.ForeColor = TextMain;
        value.AutoSize = true;
        value.Anchor = AnchorStyles.Left;
        value.Margin = new Padding(4, 6, 4, 4);
        value.MaximumSize = new Size(300, 0);
        grid.Controls.Add(label, 0, row);
        grid.Controls.Add(value, 1, row);
    }

    private async Task RunActionAsync(SetupAction action)
    {
        var status = _engine.GetEnvironmentStatus();
        if (status.EmbyRunning)
        {
            MessageBox.Show(this, "Bitte Emby Server zuerst vollständig beenden. Danach die Aktion erneut starten.", "Emby läuft noch", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var deletePluginConfiguration = false;
        if (action == SetupAction.Uninstall)
        {
            // Show the exact detected SMD configuration file(s) before the final uninstall confirmation.
            using var uninstallOptions = new UninstallOptionsForm(_engine.GetSmdConfigurationInfo());
            if (uninstallOptions.ShowDialog(this) != DialogResult.OK)
                return;
            deletePluginConfiguration = uninstallOptions.DeleteConfigurationFiles;
        }

        var (title, prompt) = action switch
        {
            SetupAction.Install => ("Neue Installation", "Smart Media Discovery wird neu installiert. Eine vorhandene SMD-Installation wird nicht überschrieben. Fortfahren?"),
            SetupAction.Update => ("SMD-Version wechseln", "Die vorhandene SMD-Version wird durch das ausgewählte und geprüfte Paket ersetzt. Das Paket darf auch älter sein. Einstellungen, API-Schlüssel und ursprüngliche Rollback-Daten bleiben erhalten. Fortfahren?"),
            SetupAction.Repair => ("SMD reparieren", "Die SMD-Dateien werden aus dem geprüften Paket wiederhergestellt. Einstellungen und Ports bleiben erhalten. Fortfahren?"),
            SetupAction.Uninstall => ("SMD deinstallieren", deletePluginConfiguration
                ? "SMD-Plugin, Gateway und Portmigration werden entfernt bzw. zurückgesetzt. Die zuvor angezeigten SMD-Einstellungen und API-Schlüssel werden ebenfalls gelöscht. Fortfahren?"
                : "SMD-Plugin, Gateway und Portmigration werden entfernt bzw. zurückgesetzt. Deine SMD-Einstellungen, API-Schlüssel und MDBList-Listen bleiben für eine spätere Neuinstallation erhalten. Fortfahren?"),
            _ => ("SMD Setup", "Aktion ausführen?")
        };

        if (MessageBox.Show(this, prompt, title, MessageBoxButtons.YesNo, action == SetupAction.Uninstall ? MessageBoxIcon.Warning : MessageBoxIcon.Question) != DialogResult.Yes)
            return;

        // The firewall explanation is deliberately displayed before the elevated helper can trigger UAC.
        using var firewallConsent = new FirewallConsentForm(action, _engine.GetFirewallPortPreview());
        if (firewallConsent.ShowDialog(this) != DialogResult.OK || firewallConsent.Choice == FirewallChoice.Cancel)
            return;
        var firewallChoice = firewallConsent.Choice;

        SetBusy(true);
        AppendLog("------------------------------------------------------------");
        AppendLog("Aktion gestartet: " + title);
        AppendLog(firewallChoice == FirewallChoice.Automatic
            ? "Automatische Windows-Firewall-Verwaltung wurde ausgewählt. Windows kann eine UAC-Bestätigung anzeigen."
            : action == SetupAction.Uninstall
                ? "Automatische Firewall-Entfernung wurde abgewählt; vorhandene SMD-Regeln bleiben bestehen."
                : "Automatische Firewall-Einrichtung wurde abgewählt; die Installation wird ohne Firewalländerung fortgesetzt.");
        if (deletePluginConfiguration)
            AppendLog("Der Anwender hat das zusätzliche Löschen der angezeigten SMD-Konfigurationsdateien ausdrücklich bestätigt.");

        try
        {
            var result = await Task.Run(() => _engine.Execute(action, AppendLog, firewallChoice, deletePluginConfiguration));
            MessageBox.Show(this, result.Message, title + " erfolgreich", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            AppendLog("FEHLER: " + ex.Message);
            MessageBox.Show(this, ex.Message, title + " fehlgeschlagen", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            SetBusy(false);
            RefreshEnvironment();
        }
    }

    private async Task VerifyPackageAsync()
    {
        SetBusy(true);
        try
        {
            AppendLog("Prüfe SMD-Package.zip einschließlich SHA-256-Prüfsummen …");
            var result = await Task.Run(() => PackageValidator.Validate(_packagePath));
            if (result.Success)
            {
                _packageVersion = result.ProductVersion;
                _packageValidated = true;
                _packageValidationFailed = false;
                AppendLog("OK: " + result.Message);
                MessageBox.Show(this, result.Message, "Paketprüfung erfolgreich", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else
            {
                _packageValidated = false;
                _packageValidationFailed = true;
                AppendLog("FEHLER: " + result.Message);
                MessageBox.Show(this, result.Message, "Paketprüfung fehlgeschlagen", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        finally
        {
            SetBusy(false);
            RefreshEnvironment();
        }
    }

    private void SetBusy(bool busy)
    {
        _isBusy = busy;
        _verifyButton.Enabled = !busy && File.Exists(_packagePath);
        foreach (var button in _actionButtons) button.Enabled = false;
        if (!busy) RefreshEnvironment();
        UseWaitCursor = busy;
    }

    private void RefreshEnvironment()
    {
        if (_isBusy || IsDisposed || Disposing) return;
        var status = _engine.GetEnvironmentStatus();
        _lastStatusRefreshError = null;
        if (_lastEmbyRunning.HasValue && _lastEmbyRunning.Value != status.EmbyRunning)
        {
            AppendLog(status.EmbyRunning
                ? "Emby wurde gestartet. Installations- und Wartungsaktionen sind wieder gesperrt."
                : "Emby wurde beendet. Installations- und Wartungsaktionen werden automatisch neu bewertet.");
        }
        _lastEmbyRunning = status.EmbyRunning;
        _architectureValue.Text = status.Is64BitOperatingSystem ? "Windows x64" : "Nicht unterstützt";
        _architectureValue.ForeColor = status.Is64BitOperatingSystem ? Success : Color.Salmon;

        _embyValue.Text = status.EmbyRunning ? "Läuft – bitte beenden" : status.SystemXmlFound ? "Beendet" : "Nicht gefunden";
        _embyValue.ForeColor = status.EmbyRunning ? Warning : status.SystemXmlFound ? Success : Warning;

        _gatewayValue.Text = status.GatewayClientPort.HasValue ? $"HTTP {status.GatewayClientPort.Value}" : "Noch nicht eingerichtet";
        _gatewayValue.ForeColor = status.GatewayClientPort.HasValue ? Success : TextMuted;
        _backendValue.Text = status.GatewayBackendPort.HasValue
            ? $"HTTP {status.GatewayBackendPort.Value} (intern)"
            : status.ConfiguredHttpPort.HasValue ? $"HTTP {status.ConfiguredHttpPort.Value} (Emby aktuell)" : "Nicht erkannt";
        _backendValue.ForeColor = status.GatewayBackendPort.HasValue || status.ConfiguredHttpPort.HasValue ? Success : Warning;

        _installationValue.Text = status.PortMigrationFound
            ? "Installiert – Rollbackdaten vorhanden"
            : status.IsSmdInstalled ? "SMD-Dateien gefunden – Zustand prüfen" : "Nicht installiert";
        _installationValue.ForeColor = status.PortMigrationFound ? Success : status.IsSmdInstalled ? Warning : TextMuted;

        RefreshPackageStatus();

        var canRun = !_isBusy && status.Is64BitOperatingSystem && status.SystemXmlFound && !status.EmbyRunning;
        var packageAvailable = File.Exists(_packagePath);
        _installButton.Enabled = canRun && packageAvailable && !status.IsSmdInstalled;
        _updateButton.Enabled = canRun && packageAvailable && status.PortMigrationFound;
        _repairButton.Enabled = canRun && packageAvailable && status.PortMigrationFound;
        _uninstallButton.Enabled = canRun && status.PortMigrationFound;
        _verifyButton.Enabled = packageAvailable;
    }

    private void RefreshPackageStatus()
    {
        if (!File.Exists(_packagePath))
        {
            _packageFileLength = -1;
            _packageFileWriteTimeUtc = DateTime.MinValue;
            _packageVersion = null;
            _packageValidated = false;
            _packageValidationFailed = false;
            _packageValue.Text = "SMD-Package.zip fehlt";
            _packageValue.ForeColor = Warning;
            return;
        }

        var packageInfo = new FileInfo(_packagePath);
        if (_packageFileLength != packageInfo.Length ||
            _packageFileWriteTimeUtc != packageInfo.LastWriteTimeUtc)
        {
            _packageFileLength = packageInfo.Length;
            _packageFileWriteTimeUtc = packageInfo.LastWriteTimeUtc;
            _packageVersion = PackageValidator.TryReadProductVersion(_packagePath);
            _packageValidated = false;
            _packageValidationFailed = false;
        }

        if (_packageValidationFailed)
        {
            _packageValue.Text = "Paketprüfung fehlgeschlagen";
            _packageValue.ForeColor = Warning;
        }
        else if (!string.IsNullOrWhiteSpace(_packageVersion))
        {
            _packageValue.Text = $"Version {_packageVersion} – {(_packageValidated ? "geprüft" : "nicht geprüft")}";
            _packageValue.ForeColor = _packageValidated ? Success : TextMuted;
        }
        else
        {
            _packageValue.Text = "Paket vorhanden – Version nicht lesbar";
            _packageValue.ForeColor = Warning;
        }
    }

    private void AppendLog(string message)
    {
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            try { BeginInvoke(new Action(() => AppendLog(message))); } catch (InvalidOperationException) { }
            return;
        }
        var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}";
        _activityLog.AppendText(line);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_logPath)!);
            File.AppendAllText(_logPath, line, new System.Text.UTF8Encoding(false));
        }
        catch
        {
            // Logging must never interrupt an installation or rollback operation.
        }
    }

    private sealed class AccessibleActionButton : Button
    {
        // Fixed paint colors are fields rather than public control properties.
        // This avoids WinForms designer-serialization analyzer WFO1000; these values
        // are intentionally not designer-serialized or user-configurable.
        private static readonly Color DisabledBackColor = Color.FromArgb(37, 47, 61);
        private static readonly Color DisabledForeColor = Color.FromArgb(190, 202, 216);

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Enabled)
            {
                base.OnPaint(e);
                return;
            }

            var bounds = ClientRectangle;
            using (var background = new SolidBrush(DisabledBackColor))
                e.Graphics.FillRectangle(background, bounds);
            using (var border = new Pen(Color.FromArgb(54, 67, 85)))
                e.Graphics.DrawRectangle(border, 0, 0, Math.Max(0, bounds.Width - 1), Math.Max(0, bounds.Height - 1));

            var textBounds = new Rectangle(
                Padding.Left,
                Padding.Top,
                Math.Max(0, ClientSize.Width - Padding.Horizontal),
                Math.Max(0, ClientSize.Height - Padding.Vertical));
            TextRenderer.DrawText(
                e.Graphics,
                Text,
                Font,
                textBounds,
                DisabledForeColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
        }
    }
}
