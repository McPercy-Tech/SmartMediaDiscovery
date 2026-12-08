using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Configuration;
using MediaBrowser.Controller.Channels;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Channels;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.IO;
using MediaBrowser.Model.Logging;
using MediaBrowser.Model.Tasks;

namespace SmartMediaDiscovery.ChannelPoC
{
    /// <summary>
    /// Runs one explicit Emby metadata refresh for newly created or already stored
    /// MDBList channel items. Emby's LibraryManager deliberately does not raise its
    /// ItemAdded/ItemUpdated events for SourceType.Channel, so this bridge is queued
    /// by SmartMediaDiscoveryChannel after it returns MDBList channel items.
    /// </summary>
    internal sealed class SmdChannelMetadataLanguageBridge
    {
        private const string MarkerFolderName = "smd-mdblist-language-refresh-v4";
        private static readonly string[] DiscoveryItemTypes = { "Movie", "Series" };

        private readonly ILibraryManager _libraryManager;
        private readonly IProviderManager _providerManager;
        private readonly IServerConfigurationManager _serverConfigurationManager;
        private readonly IApplicationPaths _applicationPaths;
        private readonly IFileSystem _fileSystem;
        private readonly ITaskManager _taskManager;
        private readonly Func<Task> _refreshStoredFallbacks;
        private readonly ILogger _logger;
        private readonly ConcurrentDictionary<string, byte> _inFlight =
            new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
        private readonly SemaphoreSlim _workerGate = new SemaphoreSlim(1, 1);

        public SmdChannelMetadataLanguageBridge(
            ILibraryManager libraryManager,
            IProviderManager providerManager,
            IServerConfigurationManager serverConfigurationManager,
            IApplicationPaths applicationPaths,
            IFileSystem fileSystem,
            ITaskManager taskManager,
            Func<Task> refreshStoredFallbacks,
            ILogger logger)
        {
            _libraryManager = libraryManager ?? throw new ArgumentNullException(nameof(libraryManager));
            _providerManager = providerManager ?? throw new ArgumentNullException(nameof(providerManager));
            _serverConfigurationManager = serverConfigurationManager ?? throw new ArgumentNullException(nameof(serverConfigurationManager));
            _applicationPaths = applicationPaths ?? throw new ArgumentNullException(nameof(applicationPaths));
            _fileSystem = fileSystem ?? throw new ArgumentNullException(nameof(fileSystem));
            _taskManager = taskManager ?? throw new ArgumentNullException(nameof(taskManager));
            _refreshStoredFallbacks = refreshStoredFallbacks;
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _taskManager.TaskCompleted += OnTaskCompleted;
        }

        public void Schedule(IEnumerable<ChannelItemInfo> channelItems)
        {
            var requests = new List<PendingItem>();
            foreach (var info in channelItems ?? Enumerable.Empty<ChannelItemInfo>())
            {
                if (info == null || string.IsNullOrWhiteSpace(info.Id)) continue;

                string itemType = null;
                if (info.Type == ChannelItemType.Media && info.ContentType == ChannelMediaContentType.Movie)
                    itemType = "Movie";
                else if (info.Type == ChannelItemType.Folder && info.FolderType == ChannelFolderType.Series)
                    itemType = "Series";

                if (itemType == null) continue;

                var key = itemType + "|" + info.Id;
                if (_inFlight.TryAdd(key, 0))
                {
                    requests.Add(new PendingItem
                    {
                        Key = key,
                        ExternalId = info.Id,
                        ItemType = itemType,
                        Title = info.Name ?? info.Id,
                        FallbackOverview = info.Overview
                    });
                }
            }

            if (requests.Count == 0) return;

            _logger.Info("SMD-METADATA-LANGUAGE: MDBList-Metadatenrefresh eingeplant | Einträge={0}", requests.Count);
            Task.Run(() => ProcessBatchAsync(requests));
        }

        private void OnTaskCompleted(object sender, TaskCompletionEventArgs e)
        {
            var scheduledTask = e == null || e.Task == null ? null : e.Task.ScheduledTask as IScheduledTask;
            if (scheduledTask == null ||
                !string.Equals(scheduledTask.Key, "RefreshInternetChannels", StringComparison.Ordinal) ||
                e.Result == null ||
                e.Result.Status != TaskCompletionStatus.Completed)
                return;

            _logger.Info("SMD-METADATA-LANGUAGE: Emby-Channelrefresh abgeschlossen; MDBList-Fallbacks werden neu geladen und lokalisiert.");
            Task.Run(ProcessChannelRefreshAsync);
        }

        private async Task ProcessChannelRefreshAsync()
        {
            if (_refreshStoredFallbacks != null)
            {
                try
                {
                    await _refreshStoredFallbacks().ConfigureAwait(false);
                    return;
                }
                catch (Exception ex)
                {
                    _logger.ErrorException("SMD-METADATA-LANGUAGE: MDBList-Fallbacks konnten nach Channelrefresh nicht neu geladen werden", ex);
                }
            }

            await ProcessStoredMDBListItemsAsync().ConfigureAwait(false);
        }

        private async Task ProcessStoredMDBListItemsAsync()
        {
            try
            {
                var requests = new List<PendingItem>();
                foreach (var item in GetDiscoveryItems())
                {
                    if (!IsMDBListItem(item) || string.IsNullOrWhiteSpace(item.ExternalId))
                        continue;

                    var itemType = item.GetType().Name;
                    if (!string.Equals(itemType, "Movie", StringComparison.Ordinal) &&
                        !string.Equals(itemType, "Series", StringComparison.Ordinal))
                        continue;

                    var key = itemType + "|" + item.ExternalId;
                    if (_inFlight.TryAdd(key, 0))
                    {
                        requests.Add(new PendingItem
                        {
                            Key = key,
                            ExternalId = item.ExternalId,
                            ItemType = itemType,
                            Title = item.Name ?? item.ExternalId,
                            FallbackOverview = item.Overview
                        });
                    }
                }

                if (requests.Count == 0)
                {
                    _logger.Info("SMD-METADATA-LANGUAGE: Channelrefresh: Keine gespeicherten MDBList-Film-/Serieneintraege gefunden.");
                    return;
                }

                _logger.Info("SMD-METADATA-LANGUAGE: Channelrefresh: Sprachrefresh fuer vorhandene MDBList-Eintraege eingeplant | Eintraege={0}", requests.Count);
                await ProcessBatchAsync(requests).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.ErrorException("SMD-METADATA-LANGUAGE: Fehler beim Einsammeln gespeicherter MDBList-Eintraege nach Channelrefresh", ex);
            }
        }

        private async Task ProcessBatchAsync(IList<PendingItem> requests)
        {
            try
            {
                await _workerGate.WaitAsync().ConfigureAwait(false);
                try
                {
                    await ProcessBatchCoreAsync(requests).ConfigureAwait(false);
                }
                finally
                {
                    _workerGate.Release();
                }
            }
            catch (Exception ex)
            {
                _logger.ErrorException("SMD-METADATA-LANGUAGE: Unerwarteter Fehler beim MDBList-Metadatenrefresh", ex);
            }
            finally
            {
                foreach (var request in requests)
                {
                    byte ignored;
                    _inFlight.TryRemove(request.Key, out ignored);
                }
            }
        }

        private async Task ProcessBatchCoreAsync(IList<PendingItem> requests)
        {
            var preferredLanguage = GetPreferredLanguage();
            if (string.IsNullOrWhiteSpace(preferredLanguage))
            {
                _logger.Warn("SMD-METADATA-LANGUAGE: Keine bevorzugte Emby-Metadatensprache konfiguriert; MDBList-Items bleiben ohne fremdsprachige Beschreibung.");
                return;
            }

            var pending = requests.ToDictionary(x => x.Key, x => x, StringComparer.OrdinalIgnoreCase);
            var found = new Dictionary<string, BaseItem>(StringComparer.OrdinalIgnoreCase);

            // ChannelManager creates and persists the items only after GetChannelItems
            // has returned. Poll the item repository instead of relying on library
            // events, which Emby skips for channel-source items.
            for (var attempt = 0; attempt < 50 && pending.Count > 0; attempt++)
            {
                await Task.Delay(attempt == 0 ? 750 : 400).ConfigureAwait(false);
                var inventory = GetDiscoveryItems();
                foreach (var request in pending.Values.ToList())
                {
                    var item = inventory.FirstOrDefault(candidate =>
                        candidate != null &&
                        IsMDBListItem(candidate) &&
                        string.Equals(candidate.GetType().Name, request.ItemType, StringComparison.Ordinal) &&
                        string.Equals(candidate.ExternalId, request.ExternalId, StringComparison.OrdinalIgnoreCase));

                    if (item == null) continue;
                    found[request.Key] = item;
                    pending.Remove(request.Key);
                }
            }

            foreach (var missing in pending.Values)
                _logger.Warn("SMD-METADATA-LANGUAGE: Kanalitem wurde nach 20 Sekunden noch nicht in Embys Datenbank gefunden | Titel={0} | ExternalId={1}",
                    missing.Title, missing.ExternalId);

            if (found.Count == 0) return;

            // Wait for the complete batch of channel-item metadata refreshes before
            // inspecting persisted Overviews or their language markers. Emby can still
            // overwrite a previously localized Overview with the MDBList fallback while
            // its automatic channel refresh is being finalized.
            await Task.Delay(1500).ConfigureAwait(false);
            var idleItemIds = await WaitForEmbyRefreshIdleAsync(found.Values).ConfigureAwait(false);

            foreach (var request in requests)
            {
                BaseItem item;
                if (!found.TryGetValue(request.Key, out item)) continue;

                try
                {
                    var language = GetPreferredLanguage();
                    if (string.IsNullOrWhiteSpace(language)) continue;

                    var itemId = item.Id;
                    if (!idleItemIds.Contains(itemId))
                    {
                        _logger.Warn("SMD-METADATA-LANGUAGE: Embys Kanal-Metadatenlauf ist noch aktiv; eigener Sprachrefresh wird beim nächsten MDBList-Aufruf erneut versucht | Titel={0} | ItemId={1}",
                            item.Name ?? request.Title, itemId);
                        continue;
                    }

                    // Reacquire the final persisted item only after Emby's automatic
                    // refresh has become idle. The marker must be compared with the
                    // actual stored Overview, not an earlier in-memory snapshot.
                    var persistedItem = _libraryManager.GetItemById(itemId);
                    if (persistedItem == null ||
                        !IsMDBListItem(persistedItem) ||
                        !string.Equals(persistedItem.GetType().Name, request.ItemType, StringComparison.Ordinal) ||
                        !string.Equals(persistedItem.ExternalId, request.ExternalId, StringComparison.OrdinalIgnoreCase))
                    {
                        _logger.Warn("SMD-METADATA-LANGUAGE: Kanalitem ist nach dem automatischen Refresh nicht mehr verfügbar | ExternalId={0}", request.ExternalId);
                        continue;
                    }
                    item = persistedItem;

                    var markerPath = GetMarkerPath(item, language);
                    if (IsLanguageMarkerCurrent(markerPath, language, item.Overview))
                    {
                        _logger.Debug("SMD-METADATA-LANGUAGE: Beschreibung ist für diese Sprache bereits aktuell | Titel={0} | Sprache={1}",
                            item.Name ?? request.Title, language);
                        continue;
                    }
                    if (File.Exists(markerPath))
                    {
                        _logger.Info("SMD-METADATA-LANGUAGE: Gespeicherte Beschreibung weicht vom zuletzt lokalisierten Text ab; Sprachrefresh wird wiederholt | Titel={0} | Sprache={1}",
                            item.Name ?? request.Title, language);
                    }

                    var fallbackOverview = !string.IsNullOrWhiteSpace(item.Overview)
                        ? item.Overview
                        : request.FallbackOverview;
                    item.PreferredMetadataLanguage = language;
                    item.Overview = null;
                    item.DateLastRefreshed = default(DateTimeOffset);
                    var parent = _libraryManager.GetItemById(item.ParentId);

                    var refreshOptions = new MetadataRefreshOptions(_fileSystem)
                    {
                        MetadataRefreshMode = MetadataRefreshMode.FullRefresh,
                        ImageRefreshMode = MetadataRefreshMode.ValidationOnly,
                        ReplaceAllMetadata = false,
                        ReplaceAllImages = false,
                        ForceSave = true,
                        IsAutomated = false
                    };

                    _logger.Info("SMD-METADATA-LANGUAGE: Starte gezielten Emby-Metadatenrefresh | Titel={0} | Typ={1} | Sprache={2} | TMDb={3} | IMDb={4} | TVDb={5} | Bilderrefresh=aus",
                        item.Name ?? request.Title, request.ItemType, language,
                        GetProviderId(item, "Tmdb") ?? "-",
                        GetProviderId(item, "Imdb") ?? "-",
                        GetProviderId(item, "Tvdb") ?? "-");

                    await _providerManager.RefreshFullItem(item, refreshOptions, CancellationToken.None).ConfigureAwait(false);

                    var embyOverviewFound = !string.IsNullOrWhiteSpace(item.Overview);
                    var fallbackRestored = false;
                    if (!embyOverviewFound && !string.IsNullOrWhiteSpace(fallbackOverview))
                    {
                        item.Overview = fallbackOverview;
                        _libraryManager.UpdateItem(item, parent, ItemUpdateType.MetadataEdit, null);
                        fallbackRestored = true;
                    }

                    if (embyOverviewFound)
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(markerPath));
                        File.WriteAllText(markerPath, BuildLanguageMarkerContent(language, item.Overview), Encoding.UTF8);
                    }

                    _logger.Info("SMD-METADATA-LANGUAGE: Emby-Metadatenrefresh abgeschlossen | Titel={0} | Typ={1} | Sprache={2} | Overview={3} | Quelle={4} | FallbackWiederhergestellt={5} | Zeichen={6}",
                        item.Name ?? request.Title, request.ItemType, language,
                        string.IsNullOrWhiteSpace(item.Overview) ? "fehlt" : "vorhanden",
                        embyOverviewFound ? "Emby" : (fallbackRestored ? "MDBList" : "keine"),
                        fallbackRestored,
                        item.Overview == null ? 0 : item.Overview.Length);
                }
                catch (Exception ex)
                {
                    if (item != null && string.IsNullOrWhiteSpace(item.Overview) &&
                        !string.IsNullOrWhiteSpace(request.FallbackOverview))
                    {
                        try
                        {
                            item.Overview = request.FallbackOverview;
                            var fallbackParent = _libraryManager.GetItemById(item.ParentId);
                            _libraryManager.UpdateItem(item, fallbackParent, ItemUpdateType.MetadataEdit, null);
                        }
                        catch (Exception restoreError)
                        {
                            _logger.ErrorException("SMD-METADATA-LANGUAGE: MDBList-Fallback konnte nach Refreshfehler nicht wiederhergestellt werden | Titel=" + (item.Name ?? request.Title), restoreError);
                        }
                    }
                    _logger.ErrorException("SMD-METADATA-LANGUAGE: Gezielt lokalisierter Metadatenrefresh fehlgeschlagen | Titel=" + (item.Name ?? request.Title), ex);
                }
            }
        }

        private async Task<HashSet<Guid>> WaitForEmbyRefreshIdleAsync(IEnumerable<BaseItem> items)
        {
            var pendingItems = (items ?? Enumerable.Empty<BaseItem>())
                .Where(item => item != null)
                .GroupBy(item => item.Id)
                .ToDictionary(group => group.Key, group => group.First());
            var consecutiveIdleChecks = pendingItems.Keys.ToDictionary(id => id, id => 0);
            var idleItemIds = new HashSet<Guid>();

            // Poll the whole batch together. Waiting three idle checks per item in
            // sequence would add almost a second for every stored MDBList entry.
            for (var attempt = 0; attempt < 80 && pendingItems.Count > 0; attempt++)
            {
                var refreshQueue = _providerManager.GetRefreshQueue().ToList();
                foreach (var pair in pendingItems.ToList())
                {
                    var item = pair.Value;
                    var queued = refreshQueue.Any(entry => entry.Item1 == item.InternalId);
                    var active = _providerManager.GetRefreshProgress(item.InternalId).HasValue;
                    if (queued || active)
                    {
                        consecutiveIdleChecks[pair.Key] = 0;
                        continue;
                    }

                    consecutiveIdleChecks[pair.Key]++;
                    if (consecutiveIdleChecks[pair.Key] >= 3)
                    {
                        idleItemIds.Add(pair.Key);
                        pendingItems.Remove(pair.Key);
                    }
                }

                if (pendingItems.Count > 0)
                    await Task.Delay(300).ConfigureAwait(false);
            }

            return idleItemIds;
        }

        private bool IsMDBListItem(BaseItem item)
        {
            if (item == null || item.ProviderIds == null || string.IsNullOrWhiteSpace(item.ExternalId))
                return false;

            if (string.Equals(GetProviderId(item, "SmdMDBList"), "1", StringComparison.Ordinal))
                return true;

            // Compatibility with MDBList items created by the original 7.0.0.5 package,
            // before the explicit SmdMDBList marker and list-scoped movie IDs were added.
            if (string.Equals(item.GetType().Name, "Movie", StringComparison.Ordinal) &&
                string.Equals(GetProviderId(item, "SmdDiscovery"), "1", StringComparison.Ordinal) &&
                item.ExternalId.StartsWith("mdblist", StringComparison.OrdinalIgnoreCase))
                return true;

            // Series channel IDs were already list-scoped in 7.0.0.5. Use the existing
            // series marker but exclude the separate Sonarr-search result folder.
            if (string.Equals(item.GetType().Name, "Series", StringComparison.Ordinal) &&
                string.Equals(GetProviderId(item, "SmdSeriesDiscovery"), "1", StringComparison.Ordinal) &&
                item.ExternalId.StartsWith("smd-series-v2-", StringComparison.OrdinalIgnoreCase) &&
                !item.ExternalId.StartsWith("smd-series-v2-sonarr-search-", StringComparison.OrdinalIgnoreCase))
                return true;

            return false;
        }

        private BaseItem[] GetDiscoveryItems()
        {
            return _libraryManager.GetItemList(new InternalItemsQuery
            {
                IncludeItemTypes = DiscoveryItemTypes,
                Recursive = true,
                IsVirtualItem = false
            });
        }

        private string GetPreferredLanguage()
        {
            var configuration = _serverConfigurationManager.Configuration;
            var language = configuration == null ? null : configuration.PreferredMetadataLanguage;
            if (string.IsNullOrWhiteSpace(language) && configuration != null)
                language = configuration.UICulture;
            return (language ?? string.Empty).Trim();
        }

        private string GetMarkerPath(BaseItem item, string language)
        {
            var directory = Path.Combine(_applicationPaths.ProgramDataPath, MarkerFolderName);
            var languageKey = Uri.EscapeDataString((language ?? string.Empty).ToLowerInvariant());
            return Path.Combine(directory, item.Id.ToString("N") + "-" + languageKey + ".done");
        }

        private static bool IsLanguageMarkerCurrent(string markerPath, string language, string overview)
        {
            if (string.IsNullOrWhiteSpace(overview) || !File.Exists(markerPath))
                return false;

            try
            {
                var markerLines = File.ReadAllLines(markerPath, Encoding.UTF8);
                return markerLines.Length >= 2 &&
                    string.Equals(markerLines[0].Trim(), (language ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(markerLines[1].Trim(), GetOverviewFingerprint(overview), StringComparison.Ordinal);
            }
            catch
            {
                // A missing, old-format or unreadable marker must never suppress
                // localization of the current persisted channel description.
                return false;
            }
        }

        private static string BuildLanguageMarkerContent(string language, string overview)
        {
            return (language ?? string.Empty).Trim() + Environment.NewLine +
                GetOverviewFingerprint(overview) + Environment.NewLine;
        }

        private static string GetOverviewFingerprint(string overview)
        {
            using (var sha256 = SHA256.Create())
            {
                var bytes = Encoding.UTF8.GetBytes(overview ?? string.Empty);
                return BitConverter.ToString(sha256.ComputeHash(bytes)).Replace("-", string.Empty).ToLowerInvariant();
            }
        }

        private static string GetProviderId(BaseItem item, string key)
        {
            if (item == null || item.ProviderIds == null || string.IsNullOrWhiteSpace(key))
                return null;

            string value;
            return item.ProviderIds.TryGetValue(key, out value) ? value : null;
        }

        private sealed class PendingItem
        {
            public string Key { get; set; }
            public string ExternalId { get; set; }
            public string ItemType { get; set; }
            public string Title { get; set; }
            public string FallbackOverview { get; set; }
        }
    }
}
