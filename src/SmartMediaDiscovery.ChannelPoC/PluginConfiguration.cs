using System.Collections.Generic;
using System.ComponentModel;
using Emby.Web.GenericEdit;
using Emby.Web.GenericEdit.Common;
using MediaBrowser.Model.Attributes;

namespace SmartMediaDiscovery.ChannelPoC
{
    public sealed class PluginConfiguration : EditableOptionsBase
    {
        public override string EditorTitle => "Smart Media Discovery – Filme, Serien & Musik";
        public override string EditorDescription =>
            "Filme: bewährte Film-Entdeckung mit Emby-/Radarr-Abgleich. Serien: MDBList-Serienlisten mit Emby-/Sonarr-Abgleich. " +
            "Qualitätsprofile und Speicherordner werden jeweils direkt aus Radarr, Sonarr bzw. Lidarr geladen. " +
            "Ein Herz-Favorit übergibt nur noch nicht vorhandene Einträge und fordert die Suche an. " +
            "Die globale Emby-Suche kann zusätzlich Radarr-/Sonarr-/Lidarr-Treffer anzeigen; Bibliothekssuchen bleiben unverändert. " +
            "Der SMD-Gateway übernimmt automatisch Embys bisherigen HTTP-Client-Port und leitet intern an einen separat ermittelten freien Emby-Port weiter. Die Portzuordnung wird vom Installer verwaltet. " +
            "Film- und Serienlisten werden in ihren bisherigen Bereichen getrennt verwaltet. Filme + Serien ist ein zusätzlicher gemeinsamer Bereich für gemischte MDBList-Listen; er verwendet dieselbe bestehende Film-/Serienverarbeitung und einen eigenen Cache. Der MDBList-API-Key gilt für alle drei Bereiche. " +
            "Lidarr ergänzt Musik als eigenständige Künstler-Suche: ausschließlich Lidarr-Bestandsprüfung, grüne L/NEU-Banner und Herz-Übergabe; kein Emby-Musikabgleich und keine Album-/Songkacheln. " +
            "SMD protokolliert nur Film-, Serien- und Künstleraufträge, die über SMD an Radarr, Sonarr oder Lidarr übergeben wurden. " +
            "Emby-Client-Pop-ups sind optional und benötigen einen separaten Emby-API-Key.";

        public PluginConfiguration()
        {
            TraktClientId = string.Empty;
            RadarrUrl = "http://127.0.0.1:7878";
            RadarrApiKey = string.Empty;
            RadarrEnabled = false;
            RadarrAddEnabled = false;
            RadarrQualityProfileId = string.Empty;
            RadarrRootFolderPath = string.Empty;
            ClearRadarrApiKey = false;
            SonarrUrl = "http://127.0.0.1:8989";
            SonarrApiKey = string.Empty;
            SonarrEnabled = false;
            SonarrAddEnabled = false;
            SonarrQualityProfileId = string.Empty;
            SonarrRootFolderPath = string.Empty;
            ClearSonarrApiKey = false;
            LidarrUrl = "http://127.0.0.1:8686";
            LidarrApiKey = string.Empty;
            LidarrEnabled = false;
            LidarrAddEnabled = false;
            LidarrQualityProfileId = string.Empty;
            LidarrRootFolderPath = string.Empty;
            ClearLidarrApiKey = false;
            MDBListApiKey = string.Empty;
            EmbyApiKey = string.Empty;
            EmbyNotificationsEnabled = true;
            ClearEmbyApiKey = false;
            MDBListUrls = string.Empty;
            MDBListSeriesUrls = string.Empty;
            MDBListMixedUrls = string.Empty;
            ClearMDBListApiKey = false;
            SearchGatewayEnabled = true;
            SearchGatewayPort = 8096;
            SearchGatewayBackendPort = 8097;
            SearchGatewayDebounceMilliseconds = 500;
            QualityProfiles = new List<EditorSelectOption>();
            RootFolders = new List<EditorSelectOption>();
            SonarrQualityProfiles = new List<EditorSelectOption>();
            SonarrRootFolders = new List<EditorSelectOption>();
            LidarrQualityProfiles = new List<EditorSelectOption>();
            LidarrRootFolders = new List<EditorSelectOption>();
        }

        [DisplayName("Trakt Client ID (optional – Movies)")]
        [Description("Leer lassen, wenn Trakt nicht verwendet werden soll.")]
        public string TraktClientId { get; set; }

        [DisplayName("Radarr-Bestandsprüfung aktivieren")]
        public bool RadarrEnabled { get; set; }
        [DisplayName("Radarr-URL")]
        [Description("Radarr 1, zum Beispiel http://127.0.0.1:7878")]
        public string RadarrUrl { get; set; }
        [DisplayName("Radarr-API-Key")]
        [IsPassword]
        public string RadarrApiKey { get; set; }
        [DisplayName("Filme über Herz-Favorit an Radarr übergeben")]
        [Description("Beim Favorisieren wird ein noch nicht vorhandener Film zu Radarr hinzugefügt und die Suche direkt gestartet. Bereits in Emby oder Radarr vorhandene Filme werden übersprungen.")]
        public bool RadarrAddEnabled { get; set; }
        [Browsable(false)]
        public IEnumerable<EditorSelectOption> QualityProfiles { get; set; }
        [DisplayName("Radarr-Standard-Qualitätsprofil")]
        [Description("Wird beim Öffnen der Einstellungen direkt aus Radarr geladen.")]
        [SelectItemsSource(nameof(QualityProfiles))]
        public string RadarrQualityProfileId { get; set; }
        [Browsable(false)]
        public IEnumerable<EditorSelectOption> RootFolders { get; set; }
        [DisplayName("Radarr-Standard-Speicherordner")]
        [Description("Root Folder wird direkt aus Radarr geladen.")]
        [SelectItemsSource(nameof(RootFolders))]
        public string RadarrRootFolderPath { get; set; }
        [DisplayName("Gespeicherten Radarr-API-Key löschen")]
        public bool ClearRadarrApiKey { get; set; }

        [DisplayName("Sonarr-Bestandsprüfung aktivieren")]
        public bool SonarrEnabled { get; set; }
        [DisplayName("Sonarr-URL")]
        [Description("Sonarr 1, zum Beispiel http://127.0.0.1:8989")]
        public string SonarrUrl { get; set; }
        [DisplayName("Sonarr-API-Key")]
        [IsPassword]
        public string SonarrApiKey { get; set; }
        [DisplayName("Serien über Herz-Favorit an Sonarr übergeben")]
        [Description("Beim Favorisieren wird eine noch nicht vorhandene komplette Serie zu Sonarr hinzugefügt. Sonarr wird angewiesen, nach fehlenden Episoden zu suchen. Bereits in Emby oder Sonarr vorhandene Serien werden übersprungen.")]
        public bool SonarrAddEnabled { get; set; }
        [Browsable(false)]
        public IEnumerable<EditorSelectOption> SonarrQualityProfiles { get; set; }
        [DisplayName("Sonarr-Standard-Qualitätsprofil")]
        [Description("Wird beim Öffnen der Einstellungen direkt aus Sonarr geladen.")]
        [SelectItemsSource(nameof(SonarrQualityProfiles))]
        public string SonarrQualityProfileId { get; set; }
        [Browsable(false)]
        public IEnumerable<EditorSelectOption> SonarrRootFolders { get; set; }
        [DisplayName("Sonarr-Standard-Speicherordner")]
        [Description("Root Folder wird direkt aus Sonarr geladen.")]
        [SelectItemsSource(nameof(SonarrRootFolders))]
        public string SonarrRootFolderPath { get; set; }
        [DisplayName("Gespeicherten Sonarr-API-Key löschen")]
        public bool ClearSonarrApiKey { get; set; }

        [DisplayName("Lidarr-Bestandsprüfung aktivieren")]
        [Description("Aktiviert die Lidarr-Künstlersuche und den Abgleich ausschließlich mit dem Lidarr-Künstlerbestand. Es findet kein Emby-Musikbestandsabgleich statt.")]
        public bool LidarrEnabled { get; set; }
        [DisplayName("Lidarr-URL")]
        [Description("Lidarr-Instanz, zum Beispiel http://127.0.0.1:8686")]
        public string LidarrUrl { get; set; }
        [DisplayName("Lidarr-API-Key")]
        [IsPassword]
        public string LidarrApiKey { get; set; }
        [DisplayName("Künstler über Herz-Favorit an Lidarr übergeben")]
        [Description("Beim Favorisieren wird ein noch nicht in Lidarr vorhandener Künstler vollständig hinzugefügt. Lidarr sucht anschließend nach fehlenden Alben. Emby wird für diese Übergabe nicht geprüft.")]
        public bool LidarrAddEnabled { get; set; }
        [Browsable(false)]
        public IEnumerable<EditorSelectOption> LidarrQualityProfiles { get; set; }
        [DisplayName("Lidarr-Standard-Qualitätsprofil")]
        [Description("Die verfügbaren Qualitätsprofile werden beim Öffnen der Einstellungen direkt aus Lidarr geladen.")]
        [SelectItemsSource(nameof(LidarrQualityProfiles))]
        public string LidarrQualityProfileId { get; set; }
        [Browsable(false)]
        public IEnumerable<EditorSelectOption> LidarrRootFolders { get; set; }
        [DisplayName("Lidarr-Standard-Speicherordner")]
        [Description("Der Speicherpfad wird direkt aus Lidarr geladen. Das zugehörige Metadatenprofil wird automatisch aus dem gewählten Lidarr-Root-Folder übernommen.")]
        [SelectItemsSource(nameof(LidarrRootFolders))]
        public string LidarrRootFolderPath { get; set; }
        [DisplayName("Gespeicherten Lidarr-API-Key löschen")]
        public bool ClearLidarrApiKey { get; set; }

        [DisplayName("MDBList-API-Key (Movies und Serien)")]
        [Description("Ein gemeinsamer MDBList-API-Key für beide Medienbereiche. Der Schlüssel wird lokal in der Emby-Plugin-Konfiguration gespeichert.")]
        [IsPassword]
        public string MDBListApiKey { get; set; }
        [DisplayName("MDBList-Filmlisten")]
        [Description("Eine öffentliche MDBList-Filmliste pro Zeile. Benutzerlisten und offizielle Filmlisten werden unterstützt. Zum Entfernen die Zeile löschen.")]
        [EditMultiline(5)]
        public string MDBListUrls { get; set; }
        [DisplayName("MDBList-Serienlisten")]
        [Description("Eine öffentliche MDBList-Serienliste pro Zeile. Benutzerlisten und offizielle Serienlisten verwenden. Offizielle Listen haben den Pfad /lists/official/shows/...")]
        [EditMultiline(5)]
        public string MDBListSeriesUrls { get; set; }
        [DisplayName("MDBList – Filme + Serien")]
        [Description("Eine öffentliche MDBList-URL pro Zeile. Reine Film-, reine Serien- und gemischte Listen werden unterstützt. Der Bereich verwendet einen eigenen Listen- und Cachebereich; Film- und Serienlisten oben bleiben unverändert.")]
        [EditMultiline(5)]
        public string MDBListMixedUrls { get; set; }
        [DisplayName("Gespeicherten MDBList-API-Key löschen")]
        public bool ClearMDBListApiKey { get; set; }

        [DisplayName("Emby-Clientbenachrichtigungen aktivieren")]
        [Description("SMD blendet Statusmeldungen auf dem auslösenden Emby-Client ein, sofern dieser DisplayMessage unterstützt. Gemeldet werden ausschließlich von SMD übergebene Film-, Serien- und Künstleraufträge (Radarr/Sonarr/Lidarr).")]
        public bool EmbyNotificationsEnabled { get; set; }

        [DisplayName("Emby-API-Key für Clientbenachrichtigungen")]
        [Description("Einen Emby-API-Key mit ausreichenden Rechten eintragen. Die Meldungshistorie funktioniert auch ohne Key; dann werden keine Client-Popups versendet.")]
        [IsPassword]
        public string EmbyApiKey { get; set; }

        [DisplayName("Gespeicherten Emby-API-Key löschen")]
        public bool ClearEmbyApiKey { get; set; }

        // The Gateway is a required component of the 4.0.0 global-search path. Keep
        // the switch out of the ordinary settings UI so users cannot disable it while
        // Emby's backend is migrated behind the installer-selected Gateway ports.
        [Browsable(false)]
        public bool SearchGatewayEnabled { get; set; }

        [Browsable(false)]
        public int SearchGatewayPort { get; set; }

        [Browsable(false)]
        public int SearchGatewayBackendPort { get; set; }

        [Browsable(false)]
        public int SearchGatewayDebounceMilliseconds { get; set; }
    }
}
