namespace SMD.Setup;

internal sealed class FirewallConsentForm : Form
{
    private static readonly Color Canvas = Color.FromArgb(20, 25, 33);
    private static readonly Color Card = Color.FromArgb(31, 39, 51);
    private static readonly Color Accent = Color.FromArgb(73, 157, 224);
    private static readonly Color TextMain = Color.FromArgb(238, 242, 247);
    private static readonly Color TextMuted = Color.FromArgb(184, 195, 208);
    private static readonly Color Warning = Color.FromArgb(235, 196, 111);

    public FirewallChoice Choice { get; private set; } = FirewallChoice.Cancel;

    public FirewallConsentForm(SetupAction action, FirewallPortPreview ports)
    {
        var isUninstall = action == SetupAction.Uninstall;
        Text = isUninstall ? "SMD Setup – Firewallregeln entfernen" : "SMD Setup – Windows-Firewall einrichten";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(760, isUninstall ? 510 : 650);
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
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
        Controls.Add(root);

        var header = new Panel { Dock = DockStyle.Fill, BackColor = Canvas };
        header.Controls.Add(new Label
        {
            Text = isUninstall ? "SMD-FIREWALLREGELN ENTFERNEN" : "WINDOWS-FIREWALL EINRICHTEN",
            AutoSize = true,
            Font = new Font("Segoe UI Semibold", 16F, FontStyle.Bold),
            ForeColor = TextMain,
            Location = new Point(0, 0)
        });
        header.Controls.Add(new Label
        {
            Text = isUninstall ? "Du entscheidest, ob die von SMD angelegten Regeln entfernt werden." : "Vor der Windows-Sicherheitsabfrage erklären wir genau, was geändert wird.",
            AutoSize = true,
            Font = new Font("Segoe UI", 9F),
            ForeColor = Accent,
            Location = new Point(2, 38)
        });
        root.Controls.Add(header, 0, 0);

        var body = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Card,
            Padding = new Padding(18),
            AutoScroll = true
        };
        root.Controls.Add(body, 0, 1);

        var content = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = Card,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        body.Controls.Add(content);

        if (!isUninstall)
        {
            AddSection(content, "1. Verbindung für SMD erlauben",
                $"Die Windows-Firewall lässt eingehende Verbindungen über TCP-Port {ports.ClientPort} zu. So können andere Geräte in deinem Heimnetz – zum Beispiel Fernseher oder Fire TV – Emby und die SMD-Funktionen erreichen. Wenn du den externen Zugriff über deinen Router eingerichtet hast, können auch deine Emby-Clients von außerhalb diesen Gateway-Port erreichen.");

            AddSection(content, "2. Internen Emby-Port schützen – nur auf diesem PC",
                $"Der interne Emby-Port {FormatPort(ports.BackendPort)} ist ausschließlich für die Verbindung zwischen dem SMD Gateway und Emby auf demselben PC bestimmt.\r\n\r\nDieser Port wird ausdrücklich NICHT für andere Geräte im Heimnetz und NICHT für das Internet geöffnet. Die Windows-Firewall blockiert direkte eingehende Verbindungen auf diesen Port. Das Setup richtet dafür auch keine Router- oder FRITZ!Box-Portfreigabe ein. Bitte leite diesen internen Port niemals im Router weiter.");

            AddCallout(content, "Was bedeutet das für die Sicherheit?",
                "Deine Geräte verbinden sich mit dem Gateway-Port. Erst danach spricht der Gateway direkt auf demselben PC mit Emby über den internen Backend-Port. Andere Geräte bekommen keinen direkten Netzwerkzugang zu diesem internen Port. Das schirmt den direkten Backend-Zugang vom Netzwerk ab. Es ist eine gezielte Schutzmaßnahme für diesen Port, aber keine allgemeine Verschlüsselung oder Garantie gegen jedes denkbare Sicherheitsrisiko.");

            AddSection(content, "Warum fragt Windows nach Administratorrechten?",
                "Nur wenn du die automatische Firewall-Einrichtung auswählst, muss Windows die Regeln ändern. Dafür sind Administratorrechte erforderlich. Deshalb zeigt Windows anschließend seine Sicherheitsabfrage. Das Setup benötigt diese Rechte nicht, um die SMD-Dateien selbst bereitzustellen.");

            AddSection(content, "Du kannst ohne automatische Firewall-Einrichtung fortfahren",
                $"Die SMD-Installation wird trotzdem fortgesetzt und es wird keine UAC-Abfrage für die Firewall ausgelöst. Die Firewall bleibt dann unverändert. Du musst später selbst TCP-Port {ports.ClientPort} für eingehende Verbindungen erlauben und TCP-Port {FormatPort(ports.BackendPort)} für eingehende Direktverbindungen sperren. Bis dahin können andere Emby-Clients SMD möglicherweise nicht vollständig erreichen; insbesondere die globale Suche kann eingeschränkt sein. Den internen Backend-Port niemals im Router freigeben.");
        }
        else
        {
            AddSection(content, "Was wird entfernt?",
                $"Das Setup kann die von SMD angelegten Windows-Firewallregeln entfernen: die Freigabe für TCP-Port {ports.ClientPort} sowie die Sperre für den internen TCP-Port {FormatPort(ports.BackendPort)}.");
            AddSection(content, "Warum werden Administratorrechte benötigt?",
                "Nur zum Entfernen der Windows-Firewallregeln sind Administratorrechte erforderlich. Wenn du die automatische Entfernung auswählst, zeigt Windows deshalb anschließend seine Sicherheitsabfrage.");
            AddCallout(content, "Wenn du darauf verzichtest",
                "Die Deinstallation wird fortgesetzt, aber die SMD-Firewallregeln bleiben in Windows bestehen. Du kannst sie später in der Windows Defender Firewall unter den Regeln für eingehende Verbindungen manuell entfernen.");
        }

        var footer = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            BackColor = Canvas,
            Padding = new Padding(0, 12, 0, 0)
        };
        root.Controls.Add(footer, 0, 2);

        var cancel = CreateButton("Abbrechen", Color.FromArgb(52, 63, 78), TextMain, 112);
        cancel.Click += (_, _) => { Choice = FirewallChoice.Cancel; DialogResult = DialogResult.Cancel; Close(); };
        var manual = CreateButton(isUninstall ? "Regeln behalten" : "Ohne automatische Firewall-Einrichtung fortfahren", Color.FromArgb(52, 63, 78), TextMain, isUninstall ? 150 : 270);
        manual.Click += (_, _) => { Choice = FirewallChoice.Manual; DialogResult = DialogResult.OK; Close(); };
        var automatic = CreateButton(isUninstall ? "Regeln automatisch entfernen" : "Firewall automatisch einrichten (empfohlen)", Accent, Color.White, isUninstall ? 225 : 290);
        automatic.Click += (_, _) => { Choice = FirewallChoice.Automatic; DialogResult = DialogResult.OK; Close(); };
        footer.Controls.AddRange([cancel, manual, automatic]);
        AcceptButton = automatic;
        CancelButton = cancel;
    }

    private static string FormatPort(int? port) => port.HasValue ? port.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : "wird automatisch ermittelt";

    private static void AddSection(Control parent, string heading, string body)
    {
        var panel = new Panel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Width = 680, BackColor = Card, Margin = new Padding(0, 0, 0, 13) };
        panel.Controls.Add(new Label
        {
            Text = heading,
            AutoSize = true,
            MaximumSize = new Size(650, 0),
            Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold),
            ForeColor = Accent,
            Location = new Point(0, 0)
        });
        var label = new Label
        {
            Text = body,
            AutoSize = true,
            MaximumSize = new Size(650, 0),
            Font = new Font("Segoe UI", 9.2F),
            ForeColor = TextMuted,
            Location = new Point(0, 25)
        };
        panel.Controls.Add(label);
        panel.Height = label.Bottom + 4;
        parent.Controls.Add(panel);
    }

    private static void AddCallout(Control parent, string heading, string body)
    {
        var panel = new Panel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Width = 680,
            BackColor = Color.FromArgb(43, 53, 67),
            Padding = new Padding(12),
            Margin = new Padding(0, 0, 0, 14)
        };
        var title = new Label
        {
            Text = heading,
            AutoSize = true,
            MaximumSize = new Size(620, 0),
            Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold),
            ForeColor = Warning,
            Location = new Point(12, 10)
        };
        var text = new Label
        {
            Text = body,
            AutoSize = true,
            MaximumSize = new Size(620, 0),
            Font = new Font("Segoe UI", 9.2F),
            ForeColor = TextMain,
            Location = new Point(12, 35)
        };
        panel.Controls.AddRange([title, text]);
        panel.Height = text.Bottom + 12;
        parent.Controls.Add(panel);
    }

    private static Button CreateButton(string text, Color backColor, Color foreColor, int width)
    {
        var button = new Button
        {
            Text = text,
            Width = width,
            Height = 38,
            AutoSize = false,
            FlatStyle = FlatStyle.Flat,
            BackColor = backColor,
            ForeColor = foreColor,
            Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold),
            Cursor = Cursors.Hand,
            Margin = new Padding(8, 0, 0, 0)
        };
        button.FlatAppearance.BorderColor = Color.FromArgb(70, 87, 108);
        button.FlatAppearance.BorderSize = 1;
        return button;
    }
}
