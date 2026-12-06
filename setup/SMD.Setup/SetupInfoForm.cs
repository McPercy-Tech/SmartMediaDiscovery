namespace SMD.Setup;

internal sealed class SetupInfoForm : Form
{
    private static readonly Color Canvas = Color.FromArgb(20, 25, 33);
    private static readonly Color CardBackground = Color.FromArgb(31, 39, 51);
    private static readonly Color Accent = Color.FromArgb(73, 157, 224);
    private static readonly Color TextMain = Color.FromArgb(230, 236, 243);
    private static readonly Color TextMuted = Color.FromArgb(174, 187, 202);

    private readonly RichTextBox _content = new();
    private readonly Font _headingFont = new("Segoe UI Semibold", 11F, FontStyle.Bold);
    private readonly Font _bodyFont = new("Segoe UI", 9.5F, FontStyle.Regular);
    private readonly Font _titleFont = new("Segoe UI Semibold", 19F, FontStyle.Bold);
    private readonly Font _subtitleFont = new("Segoe UI", 9.5F, FontStyle.Bold);

    public SetupInfoForm()
    {
        Text = "Smart Media Discovery – Informationen und Hinweise";
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(760, 620);
        Size = new Size(900, 760);
        BackColor = Canvas;
        ForeColor = TextMain;
        Font = _bodyFont;
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Canvas,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(20)
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
        Controls.Add(root);

        var header = new Panel { Dock = DockStyle.Fill, BackColor = Canvas };
        header.Controls.Add(new Label
        {
            Text = "INFORMATIONEN & HINWEISE",
            AutoSize = true,
            ForeColor = TextMain,
            Font = _titleFont,
            Location = new Point(0, 0)
        });
        header.Controls.Add(new Label
        {
            Text = "Was SMD Setup verändert – und was ausdrücklich unangetastet bleibt",
            AutoSize = true,
            ForeColor = Accent,
            Font = _subtitleFont,
            Location = new Point(2, 39)
        });
        root.Controls.Add(header, 0, 0);

        _content.Dock = DockStyle.Fill;
        _content.ReadOnly = true;
        _content.DetectUrls = true;
        _content.BorderStyle = BorderStyle.FixedSingle;
        _content.BackColor = CardBackground;
        _content.ForeColor = TextMain;
        _content.Font = _bodyFont;
        _content.WordWrap = true;
        _content.ScrollBars = RichTextBoxScrollBars.Vertical;
        _content.HideSelection = false;
        _content.Padding = new Padding(10);
        root.Controls.Add(_content, 0, 1);

        var footer = new Panel { Dock = DockStyle.Fill, BackColor = Canvas };
        var closeButton = new Button
        {
            Text = "Schließen",
            Size = new Size(130, 36),
            Anchor = AnchorStyles.Right | AnchorStyles.Top,
            FlatStyle = FlatStyle.Flat,
            BackColor = Accent,
            ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        closeButton.FlatAppearance.BorderSize = 0;
        closeButton.Click += (_, _) => Close();
        footer.Controls.Add(closeButton);
        footer.Resize += (_, _) => closeButton.Location = new Point(Math.Max(0, footer.ClientSize.Width - closeButton.Width), 8);
        closeButton.Location = new Point(Math.Max(0, footer.ClientSize.Width - closeButton.Width), 8);
        root.Controls.Add(footer, 0, 2);

        PopulateContent();
    }

    private void PopulateContent()
    {
        AddSection("1. Was macht SMD Setup?",
            "SMD Setup installiert und wartet ausschließlich Smart Media Discovery innerhalb der erkannten Emby-Installation. Emby selbst wird weder installiert noch aktualisiert. Vor jeder Bereitstellung prüft das Setup SMD-Package.zip neben der Setup-EXE anhand des Manifests, der Dateigrößen und der SHA-256-Prüfsummen.");

        AddSection("2. Gateway und Ports",
            "Deine Emby-Geräte verbinden sich mit dem SMD Gateway. Der Gateway leitet die Anfragen intern an Emby weiter. Bei einer Neuinstallation übernimmt der Gateway den bisherigen lokalen Emby-HTTP-Port als Client-Port. Für Emby wird ein freier interner TCP-Port gesucht; der eingestellte lokale HTTPS-Port wird dabei ausgespart. Bei Aktualisierung und Reparatur wird das bereits gespeicherte Portpaar übernommen. Die tatsächlichen Portnummern zeigt das Setup vor der Firewall-Einrichtung an.\r\n\r\nWichtig: Der interne Backend-Port ist ausschließlich für die Verbindung zwischen SMD Gateway und Emby auf demselben PC bestimmt. Er wird nicht für andere Geräte im Heimnetz oder für das Internet geöffnet. Die Windows-Firewall blockiert direkte eingehende Verbindungen auf diesen Port. Für diesen Port darf keine Router- oder FRITZ!Box-Portfreigabe eingerichtet werden. Embys PublicPort wird vom Setup nicht geändert. Eine erforderliche externe Routerweiterleitung muss auf den Gateway-Client-Port zeigen.");

        AddSection("3. Windows-Firewall und Administratorrechte",
            "Wenn du die automatische Einrichtung auswählst, erlaubt die Windows-Firewall eingehende TCP-Verbindungen zum Gateway-Client-Port und blockiert direkte eingehende Verbindungen zum internen Backend-Port. Die Regeln gelten für IPv4 und IPv6.\r\n\r\nNur für diese Firewalländerung benötigt das Setup Administratorrechte. Vor der Windows-Sicherheitsabfrage erklärt ein eigener Dialog die Änderungen. Du kannst die automatische Einrichtung ablehnen und trotzdem mit der SMD-Installation fortfahren. In diesem Fall bleiben die Firewallregeln unverändert und müssen später manuell gesetzt werden. Bis dahin können andere Emby-Clients SMD möglicherweise nicht vollständig erreichen; insbesondere die globale Suche kann eingeschränkt sein. Der interne Backend-Port bleibt auch bei manueller Einrichtung ausschließlich lokal und darf nicht im Router freigegeben werden.");

        AddSection("4. Änderungen an Embys system.xml",
            "Für die Gateway-Einbindung wird Embys lokaler HTTP-Port auf den internen Backend-Port umgestellt. Außerdem setzt das Setup IsBehindProxy auf true, ProxyHeaderMode auf LanAddressesOnly und EnableUPnP auf false. Die vorherigen Werte werden vor der Änderung gesichert und bei einer Deinstallation oder einem fehlgeschlagenen Installationslauf wiederhergestellt. PublicPort bleibt unverändert.\r\n\r\nDa UPnP für die SMD-Portmigration deaktiviert wird, richtet das Setup keine Routerfreigaben ein. Eine erforderliche externe Portfreigabe muss im Router manuell auf den Gateway-Client-Port zeigen.");

        AddSection("5. Sicherung, Rückbau und gespeicherte Einstellungen",
            "Vor Datei- und Konfigurationsänderungen legt das Setup Sicherungen der betroffenen Plugin-, Gateway-, Port- und Emby-Konfigurationsdateien an. Nach dem Kopieren werden die installierten Paketdateien erneut gegen die Paket-Prüfsummen geprüft. Schlägt die Bereitstellung fehl, versucht das Setup, den vorherigen Zustand wiederherzustellen.\r\n\r\nBei der Deinstallation kannst du wählen: Standardmäßig bleiben deine SMD-Verbindungen, API-Schlüssel und MDBList-Listen erhalten. Alternativ kannst du die eindeutig erkannten SMD-Konfigurationsdateien zusätzlich löschen lassen. Das Setup zeigt dir vorher den genauen Speicherort und die betroffenen Dateien. Wenn keine SMD-Konfigurationsdatei sicher erkannt wird, ist die Löschoption deaktiviert. Es wird niemals der gesamte Emby-Konfigurationsordner gelöscht. Das normale Löschen ist kein garantiertes sicheres Überschreiben des Datenträgers.\r\n\r\nDie gemeinsam genutzte SkiaSharp.dll im Emby-Pluginordner wird bei der Deinstallation nicht entfernt. Vorhandene Installationssicherungen bleiben erhalten.");

        AddSection("6. Voraussetzungen und Grenzen",
            "SMD Setup ist für Windows x64 vorgesehen und setzt Emby Server 4.10.0 oder neuer voraus. Für Installieren, Aktualisieren, Reparieren und Deinstallieren muss Emby vollständig beendet sein. Das Setup überwacht diesen Zustand automatisch und aktualisiert die Freigabe der Aktionen.\r\n\r\nDie veröffentlichte Setup-EXE ist eigenständig und benötigt beim Anwender weder .NET SDK noch PowerShell. Diese Werkzeuge werden nur benötigt, wenn jemand den Quellcode selbst kompilieren oder die Entwicklungs-/Buildskripte ausführen möchte.");

        AddSection("7. Copyright, Nutzung und Drittanbieter-Lizenzen",
            "Der SMD-Quellcode kann eingesehen und angepasst werden. Die private, nicht-kommerzielle Nutzung ist kostenlos erlaubt. Eigene Weiterentwicklung sowie die kostenlose Weitergabe unveränderter oder geänderter Fassungen sind ausdrücklich erwünscht. Verkauf, kostenpflichtige Lizenzen und kommerzielle Verwertung von SMD oder darauf basierenden Fassungen sind nicht gestattet.\r\n\r\nDiese Bedingungen sind eine quelloffene Bereitstellung mit nicht-kommerziellen Nutzungsbedingungen (Source-Available / Non-Commercial). Wegen des Ausschlusses kommerzieller Nutzung handelt es sich nicht um eine von der Open Source Initiative (OSI) anerkannte Open-Source-Lizenz. Der verbindliche Wortlaut steht in LICENSE.md. Drittanbieter-Komponenten haben eigene Lizenzbedingungen; alle Hinweise und mitgelieferten Runtime-Lizenzdateien stehen in THIRD-PARTY-NOTICES.md und im Ordner ThirdPartyNotices.");

        AddSection("8. Protokolle",
            "Das Setup schreibt ein lokales Aktivitätsprotokoll unter %LOCALAPPDATA%\\SmartMediaDiscovery\\Setup\\logs. Das Protokoll dokumentiert die vom Setup ausgeführten Schritte und hilft bei der Fehlersuche.");

        _content.SelectionStart = 0;
        _content.SelectionLength = 0;
        _content.ScrollToCaret();
    }

    private void AddSection(string heading, string body)
    {
        AppendStyled(heading + Environment.NewLine, _headingFont, Accent);
        AppendStyled(body + Environment.NewLine + Environment.NewLine, _bodyFont, TextMuted);
    }

    private void AppendStyled(string text, Font font, Color color)
    {
        _content.SelectionStart = _content.TextLength;
        _content.SelectionLength = 0;
        _content.SelectionFont = font;
        _content.SelectionColor = color;
        _content.AppendText(text);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _headingFont.Dispose();
            _bodyFont.Dispose();
            _titleFont.Dispose();
            _subtitleFont.Dispose();
        }
    }
}
