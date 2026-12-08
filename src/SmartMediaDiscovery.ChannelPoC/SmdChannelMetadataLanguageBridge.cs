using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Plugins;
using MediaBrowser.Model.Logging;

namespace SmartMediaDiscovery.ChannelPoC
{
    /// <summary>
    /// Emby channel items do not belong to a normal CollectionFolder. Emby's
    /// LibraryManager therefore supplies empty LibraryOptions for them, which
    /// does not carry the server's preferred metadata language into TMDb/TVDb.
    /// This bridge copies the server language onto MDBList channel items before
    /// Emby queues its normal metadata refresh.
    /// </summary>
    public sealed class SmdChannelMetadataLanguageBridge : IServerEntryPoint
    {
        private const string MarkerFolderName = "smd-mdblist-language-refresh-v1";

        private readonly ILibraryManager _libraryManager;
        private readonly IServerConfigurationManager _serverConfigurationManager;
        private readonly IApplicationPaths _applicationPaths;
        private readonly ILogger _logger;
        private readonly ConcurrentDictionary<string, byte> _inFlight =
            new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);

        public SmdChannelMetadataLanguageBridge(
            ILibraryManager libraryManager,
            IServerConfigurationManager serverConfigurationManager,
            IApplicationPaths applicationPaths,
            ILogManager logManager)
        {
            _libraryManager = libraryManager ?? throw new ArgumentNullException(nameof(libraryManager));
            _serverConfigurationManager = serverConfigurationManager ?? throw new ArgumentNullException(nameof(serverConfigurationManager));
            _applicationPaths = applicationPaths ?? throw new ArgumentNullException(nameof(applicationPaths));
            _logger = (logManager ?? throw new ArgumentNullException(nameof(logManager))).GetLogger("SmartMediaDiscovery.ChannelPoC");
        }

        public void Run()
        {
            _libraryManager.ItemAdding += OnItemAdding;
            _libraryManager.ItemUpdated += OnItemUpdated;
            _logger.Info("SMD-METADATA-LANGUAGE: Bridge aktiv | Quelle=Emby Server PreferredMetadataLanguage/UICulture | Marker={0}", MarkerFolderName);
        }

        private void OnItemAdding(object sender, ItemChangeEventArgs e)
        {
            var item = e == null ? null : e.Item;
            if (!IsTargetItem(item)) return;

            var language = GetPreferredLanguage();
            if (string.IsNullOrWhiteSpace(language))
            {
                _logger.Warn("SMD-METADATA-LANGUAGE: Keine Server-Metadatensprache konfiguriert | Titel={0} | ItemId={1}",
                    item.Name ?? "-", item.Id);
                return;
            }

            try
            {
                item.PreferredMetadataLanguage = language;
                // New channel items already have no persisted metadata history. Leave
                // the default refresh path intact, but make sure it receives the language.
                WriteMarker(item, language);
                _logger.Info("SMD-METADATA-LANGUAGE: Sprache vor erstem Metadatenlauf gesetzt | Titel={0} | Sprache={1} | Typ={2}",
                    item.Name ?? "-", language, item.GetType().Name);
            }
            catch (Exception ex)
            {
                _logger.ErrorException("SMD-METADATA-LANGUAGE: Sprache für neuen Kanaleintrag konnte nicht gesetzt werden | Titel=" + (item.Name ?? "-"), ex);
            }
        }

        private void OnItemUpdated(object sender, ItemChangeEventArgs e)
        {
            var item = e == null ? null : e.Item;
            if (!IsTargetItem(item)) return;

            var language = GetPreferredLanguage();
            if (string.IsNullOrWhiteSpace(language)) return;

            item.PreferredMetadataLanguage = language;

            string markerPath;
            try
            {
                markerPath = GetMarkerPath(item, language);
                if (File.Exists(markerPath)) return;
            }
            catch (Exception ex)
            {
                _logger.ErrorException("SMD-METADATA-LANGUAGE: Refreshmarker konnte nicht geprüft werden | Titel=" + (item.Name ?? "-"), ex);
                return;
            }

            if (!_inFlight.TryAdd(markerPath, 0)) return;
            try
            {
                var hadOverview = !string.IsNullOrWhiteSpace(item.Overview);

                // Existing channel items keep their original Overview and ProviderIds:
                // Emby only copies ChannelItemInfo metadata when the item is first created.
                // Reset the metadata timestamp and overview once, so the refresh that
                // ChannelManager queues after this ItemUpdated event runs all providers again.
                item.Overview = null;
                item.DateLastRefreshed = default(DateTime);
                item.UpdateToRepository(ItemUpdateType.MetadataEdit, CancellationToken.None);

                Directory.CreateDirectory(Path.GetDirectoryName(markerPath));
                File.WriteAllText(markerPath, language);

                _logger.Info("SMD-METADATA-LANGUAGE: Bestehender MDBList-Kanaleintrag für neue Metadatenabfrage vorbereitet | Titel={0} | Sprache={1} | VorherigeBeschreibung={2} | Typ={3}",
                    item.Name ?? "-", language, hadOverview ? "vorhanden" : "leer", item.GetType().Name);
            }
            catch (Exception ex)
            {
                _logger.ErrorException("SMD-METADATA-LANGUAGE: Bestehender Kanaleintrag konnte nicht für Metadatenrefresh vorbereitet werden | Titel=" + (item.Name ?? "-"), ex);
            }
            finally
            {
                byte ignored;
                _inFlight.TryRemove(markerPath, out ignored);
            }
        }

        private string GetPreferredLanguage()
        {
            var configuration = _serverConfigurationManager.Configuration;
            var language = configuration == null ? null : configuration.PreferredMetadataLanguage;
            if (string.IsNullOrWhiteSpace(language) && configuration != null)
                language = configuration.UICulture;
            return (language ?? string.Empty).Trim();
        }

        private bool IsTargetItem(BaseItem item)
        {
            if (item == null || item.ChannelId == Guid.Empty || string.IsNullOrWhiteSpace(item.ExternalId))
                return false;

            var mdblistMarker = GetProviderId(item, "SmdMDBList");
            if (string.Equals(mdblistMarker, "1", StringComparison.Ordinal))
                return true;

            // Compatibility with MDBList items created before the explicit marker
            // was added in 7.0.0.9.
            if (string.Equals(GetProviderId(item, "SmdDiscovery"), "1", StringComparison.Ordinal) &&
                item.ExternalId.StartsWith("mdblist-", StringComparison.OrdinalIgnoreCase))
                return true;

            if (string.Equals(GetProviderId(item, "SmdSeriesDiscovery"), "1", StringComparison.Ordinal) &&
                item.ExternalId.StartsWith("smd-series-v2-", StringComparison.OrdinalIgnoreCase) &&
                !item.ExternalId.StartsWith("smd-series-v2-sonarr-search-", StringComparison.OrdinalIgnoreCase))
                return true;

            return false;
        }

        private string GetMarkerPath(BaseItem item, string language)
        {
            var directory = Path.Combine(_applicationPaths.ProgramDataPath, MarkerFolderName);
            var languageKey = Uri.EscapeDataString((language ?? string.Empty).ToLowerInvariant());
            return Path.Combine(directory, item.Id.ToString("N") + "-" + languageKey + ".done");
        }

        private void WriteMarker(BaseItem item, string language)
        {
            var markerPath = GetMarkerPath(item, language);
            Directory.CreateDirectory(Path.GetDirectoryName(markerPath));
            if (!File.Exists(markerPath))
                File.WriteAllText(markerPath, language);
        }

        private static string GetProviderId(BaseItem item, string key)
        {
            if (item == null || item.ProviderIds == null || string.IsNullOrWhiteSpace(key))
                return null;

            string value;
            return item.ProviderIds.TryGetValue(key, out value) ? value : null;
        }

        public void Dispose()
        {
            _libraryManager.ItemAdding -= OnItemAdding;
            _libraryManager.ItemUpdated -= OnItemUpdated;
            _logger.Info("SMD-METADATA-LANGUAGE: Bridge beendet.");
        }
    }
}
