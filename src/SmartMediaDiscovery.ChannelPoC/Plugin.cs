using System;
using System.IO;
using MediaBrowser.Common;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Controller.Plugins;
using MediaBrowser.Model.Drawing;
using System.Collections.Generic;
using Emby.Web.GenericEdit.Common;

namespace SmartMediaDiscovery.ChannelPoC
{
    /// <summary>Smart Media Discovery: shared UI, separated Movies/Radarr and Series/Sonarr modules.</summary>
    public sealed class Plugin : BasePluginSimpleUI<PluginConfiguration>, IHasThumbImage
    {
        private const string StoredSecretPlaceholder = "********";
        public static Plugin Instance { get; private set; }

        public Plugin(IApplicationHost applicationHost) : base(applicationHost) { Instance = this; }

        public override Guid Id => new Guid("D3BEA41C-58E1-46A8-83D1-2DE640A19D5C");
        public override string Name => "Smart Media Discovery";
        public override string Description => "Film-, Serien- und Künstlerentdeckung mit globaler Emby-Suche, Radarr-/Sonarr-/Lidarr-Anbindung und gemeinsamer Benachrichtigungshistorie.";

        public Stream GetThumbImage() => GetType().Assembly.GetManifestResourceStream("SmartMediaDiscovery.ChannelPoC.Assets.smd-banner.png");
        public ImageFormat ThumbImageFormat => ImageFormat.Png;
        public PluginConfiguration Configuration => GetOptions() ?? new PluginConfiguration();

        protected override PluginConfiguration OnBeforeShowUI(PluginConfiguration options)
        {
            var current = options ?? new PluginConfiguration();
            var result = new PluginConfiguration
            {
                TraktClientId = current.TraktClientId ?? string.Empty,
                RadarrEnabled = current.RadarrEnabled,
                RadarrAddEnabled = current.RadarrAddEnabled,
                RadarrUrl = string.IsNullOrWhiteSpace(current.RadarrUrl) ? "http://127.0.0.1:7878" : current.RadarrUrl,
                RadarrApiKey = string.IsNullOrEmpty(current.RadarrApiKey) ? string.Empty : StoredSecretPlaceholder,
                RadarrQualityProfileId = current.RadarrQualityProfileId ?? string.Empty,
                RadarrRootFolderPath = current.RadarrRootFolderPath ?? string.Empty,
                ClearRadarrApiKey = false,
                SonarrEnabled = current.SonarrEnabled,
                SonarrAddEnabled = current.SonarrAddEnabled,
                SonarrUrl = string.IsNullOrWhiteSpace(current.SonarrUrl) ? "http://127.0.0.1:8989" : current.SonarrUrl,
                SonarrApiKey = string.IsNullOrEmpty(current.SonarrApiKey) ? string.Empty : StoredSecretPlaceholder,
                SonarrQualityProfileId = current.SonarrQualityProfileId ?? string.Empty,
                SonarrRootFolderPath = current.SonarrRootFolderPath ?? string.Empty,
                ClearSonarrApiKey = false,
                LidarrEnabled = current.LidarrEnabled,
                LidarrAddEnabled = current.LidarrAddEnabled,
                LidarrUrl = string.IsNullOrWhiteSpace(current.LidarrUrl) ? "http://127.0.0.1:8686" : current.LidarrUrl,
                LidarrApiKey = string.IsNullOrEmpty(current.LidarrApiKey) ? string.Empty : StoredSecretPlaceholder,
                LidarrQualityProfileId = current.LidarrQualityProfileId ?? string.Empty,
                LidarrRootFolderPath = current.LidarrRootFolderPath ?? string.Empty,
                ClearLidarrApiKey = false,
                MDBListApiKey = string.IsNullOrEmpty(current.MDBListApiKey) ? string.Empty : StoredSecretPlaceholder,
                ClearMDBListApiKey = false,
                EmbyNotificationsEnabled = current.EmbyNotificationsEnabled,
                EmbyApiKey = string.IsNullOrEmpty(current.EmbyApiKey) ? string.Empty : StoredSecretPlaceholder,
                ClearEmbyApiKey = false,
                MDBListUrls = current.MDBListUrls ?? string.Empty,
                MDBListSeriesUrls = current.MDBListSeriesUrls ?? string.Empty,
                MDBListMixedUrls = current.MDBListMixedUrls ?? string.Empty,
                SearchGatewayEnabled = true,
                SearchGatewayPort = IsLegacyPreviewPortPair(current.SearchGatewayPort, current.SearchGatewayBackendPort) ? 8096 : (current.SearchGatewayPort > 0 ? current.SearchGatewayPort : 8096),
                SearchGatewayBackendPort = IsLegacyPreviewPortPair(current.SearchGatewayPort, current.SearchGatewayBackendPort) ? 8097 : (current.SearchGatewayBackendPort > 0 ? current.SearchGatewayBackendPort : 8097),
                SearchGatewayDebounceMilliseconds = 500
            };

            var radarrQuality = new List<EditorSelectOption>();
            var radarrFolders = new List<EditorSelectOption>();
            if (!string.IsNullOrWhiteSpace(current.RadarrUrl) && !string.IsNullOrWhiteSpace(current.RadarrApiKey))
            {
                try
                {
                    foreach (var profile in RadarrClient.GetQualityProfiles(current))
                        radarrQuality.Add(new EditorSelectOption { Value = profile.Id.ToString(), Name = profile.Name, IsEnabled = true });
                    foreach (var folder in RadarrClient.GetRootFolders(current))
                        radarrFolders.Add(new EditorSelectOption { Value = folder.Path, Name = folder.Path, IsEnabled = true });
                }
                catch { radarrQuality.Clear(); radarrFolders.Clear(); }
            }
            result.QualityProfiles = radarrQuality;
            result.RootFolders = radarrFolders;

            var sonarrQuality = new List<EditorSelectOption>();
            var sonarrFolders = new List<EditorSelectOption>();
            if (!string.IsNullOrWhiteSpace(current.SonarrUrl) && !string.IsNullOrWhiteSpace(current.SonarrApiKey))
            {
                try
                {
                    foreach (var profile in SonarrClient.GetQualityProfiles(current))
                        sonarrQuality.Add(new EditorSelectOption { Value = profile.Id.ToString(), Name = profile.Name, IsEnabled = true });
                    foreach (var folder in SonarrClient.GetRootFolders(current))
                        sonarrFolders.Add(new EditorSelectOption { Value = folder.Path, Name = folder.Path, IsEnabled = true });
                }
                catch { sonarrQuality.Clear(); sonarrFolders.Clear(); }
            }
            result.SonarrQualityProfiles = sonarrQuality;
            result.SonarrRootFolders = sonarrFolders;

            var lidarrQuality = new List<EditorSelectOption>();
            var lidarrFolders = new List<EditorSelectOption>();
            if (!string.IsNullOrWhiteSpace(current.LidarrUrl) && !string.IsNullOrWhiteSpace(current.LidarrApiKey))
            {
                try
                {
                    foreach (var profile in LidarrClient.GetQualityProfiles(current))
                        lidarrQuality.Add(new EditorSelectOption { Value = profile.Id.ToString(), Name = profile.Name, IsEnabled = true });
                    foreach (var folder in LidarrClient.GetRootFolders(current))
                        lidarrFolders.Add(new EditorSelectOption { Value = folder.Path, Name = folder.Path, IsEnabled = true });
                }
                catch { lidarrQuality.Clear(); lidarrFolders.Clear(); }
            }
            result.LidarrQualityProfiles = lidarrQuality;
            result.LidarrRootFolders = lidarrFolders;
            return result;
        }

        protected override bool OnOptionsSaving(PluginConfiguration options)
        {
            if (options == null) return false;
            var current = GetOptions() ?? new PluginConfiguration();
            options.RadarrApiKey = PreserveSecret(options.RadarrApiKey, current.RadarrApiKey, options.ClearRadarrApiKey);
            options.SonarrApiKey = PreserveSecret(options.SonarrApiKey, current.SonarrApiKey, options.ClearSonarrApiKey);
            options.LidarrApiKey = PreserveSecret(options.LidarrApiKey, current.LidarrApiKey, options.ClearLidarrApiKey);
            options.MDBListApiKey = PreserveSecret(options.MDBListApiKey, current.MDBListApiKey, options.ClearMDBListApiKey);
            options.EmbyApiKey = PreserveSecret(options.EmbyApiKey, current.EmbyApiKey, options.ClearEmbyApiKey);

            options.MDBListUrls = MDBListClient.NormalizeUrlLines(options.MDBListUrls);
            options.MDBListSeriesUrls = MDBListSeriesClient.NormalizeUrlLines(options.MDBListSeriesUrls);
            options.MDBListMixedUrls = MDBListMixedClient.NormalizeUrlLines(options.MDBListMixedUrls);
            // The managed Gateway is required for global search because Emby's local HTTP
            // listener is migrated behind it. Do not persist a disabled state.
            options.SearchGatewayEnabled = true;
            options.TraktClientId = (options.TraktClientId ?? string.Empty).Trim();
            options.RadarrQualityProfileId = (options.RadarrQualityProfileId ?? string.Empty).Trim();
            options.RadarrRootFolderPath = (options.RadarrRootFolderPath ?? string.Empty).Trim();
            options.RadarrUrl = (options.RadarrUrl ?? string.Empty).Trim().TrimEnd('/');
            options.SonarrQualityProfileId = (options.SonarrQualityProfileId ?? string.Empty).Trim();
            options.SonarrRootFolderPath = (options.SonarrRootFolderPath ?? string.Empty).Trim();
            options.SonarrUrl = (options.SonarrUrl ?? string.Empty).Trim().TrimEnd('/');
            options.LidarrQualityProfileId = (options.LidarrQualityProfileId ?? string.Empty).Trim();
            options.LidarrRootFolderPath = (options.LidarrRootFolderPath ?? string.Empty).Trim();
            options.LidarrUrl = (options.LidarrUrl ?? string.Empty).Trim().TrimEnd('/');
            if (IsLegacyPreviewPortPair(options.SearchGatewayPort, options.SearchGatewayBackendPort))
            {
                options.SearchGatewayPort = 8096;
                options.SearchGatewayBackendPort = 8097;
            }
            if (options.SearchGatewayPort < 1024 || options.SearchGatewayPort > 65535)
                options.SearchGatewayPort = 8096;
            if (options.SearchGatewayBackendPort < 1024 || options.SearchGatewayBackendPort > 65535)
                options.SearchGatewayBackendPort = 8097;
            if (options.SearchGatewayPort == options.SearchGatewayBackendPort)
            {
                options.SearchGatewayPort = 8096;
                options.SearchGatewayBackendPort = 8097;
            }
            options.SearchGatewayDebounceMilliseconds = 500;
            options.ClearRadarrApiKey = false;
            options.ClearSonarrApiKey = false;
            options.ClearLidarrApiKey = false;
            options.ClearMDBListApiKey = false;
            options.ClearEmbyApiKey = false;
            return true;
        }

        private static bool IsLegacyPreviewPortPair(int gatewayPort, int backendPort)
        {
            return gatewayPort == 18096 && backendPort == 8096;
        }

        private static string PreserveSecret(string submitted, string current, bool clear)
        {
            if (clear) return string.Empty;
            if (string.IsNullOrWhiteSpace(submitted) || string.Equals(submitted, StoredSecretPlaceholder, StringComparison.Ordinal))
                return current ?? string.Empty;
            return submitted.Trim();
        }
    }
}
