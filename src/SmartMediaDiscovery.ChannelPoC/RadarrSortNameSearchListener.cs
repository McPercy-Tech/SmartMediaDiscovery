using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Channels;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Plugins;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Logging;

namespace SmartMediaDiscovery.ChannelPoC
{
    /// <summary>
    /// Uses Emby's metadata editor on the persistent Radarr-Suche channel folder
    /// as a cross-client text input. Emby persists channel folders as Folder items
    /// with ExternalId set to the channel item id; IsVirtualItem may be false.
    /// </summary>
    public sealed class RadarrSortNameSearchListener : IServerEntryPoint
    {
        private const string SearchFolderName = "Radarr-Suche";
        private const string SearchFolderExternalId = "radarr-search-results";
        private const int MinimumTermLength = 2;
        private const int MaximumTermLength = 100;
        private static readonly TimeSpan DuplicateSearchWindow = TimeSpan.FromMinutes(3);

        private readonly ILibraryManager _libraryManager;
        private readonly IChannelManager _channelManager;
        private readonly ILogger _logger;
        private readonly ConcurrentDictionary<long, byte> _inFlight = new ConcurrentDictionary<long, byte>();

        public RadarrSortNameSearchListener(
            ILibraryManager libraryManager,
            IChannelManager channelManager,
            ILogManager logManager)
        {
            _libraryManager = libraryManager ?? throw new ArgumentNullException(nameof(libraryManager));
            _channelManager = channelManager ?? throw new ArgumentNullException(nameof(channelManager));
            _logger = (logManager ?? throw new ArgumentNullException(nameof(logManager))).GetLogger("SmartMediaDiscovery.ChannelPoC");
        }

        public void Run()
        {
            _libraryManager.ItemUpdated += OnItemUpdated;
            _logger.Info("SMD-RADARR-SORTNAME: Listener gestartet | erkennt die persistierte SMD-Channel-Kachel über ExternalId='{0}' (Emby kann Virtual=False melden) | erwartet wird UpdateReason=MetadataEdit.", SearchFolderExternalId);
        }

        private void OnItemUpdated(object sender, ItemChangeEventArgs e)
        {
            if (e == null || e.Item == null) return;

            var item = e.Item;
            if (!item.IsFolder ||
                !string.Equals(item.Name, SearchFolderName, StringComparison.OrdinalIgnoreCase))
                return;

            var term = (item.SortName ?? string.Empty).Trim();
            _logger.Info(
                "SMD-RADARR-SORTNAME-EVENT: UpdateReason={0} | ItemId={1} | InternalId={2} | Typ={3} | Titel={4} | SortName='{5}' | Virtual={6} | ExternalId={7}",
                e.UpdateReason,
                item.Id,
                item.InternalId,
                item.GetType().FullName,
                item.Name,
                term,
                item.IsVirtualItem,
                item.ExternalId ?? "-");

            // Emby 4.10.2.0 reports the persisted channel folder as a regular Folder
            // (Virtual=False). The exact ChannelItemInfo.Id survives as ExternalId,
            // so use that stable identity instead of IsVirtualItem.
            if (!string.Equals(item.ExternalId, SearchFolderExternalId, StringComparison.Ordinal))
            {
                _logger.Info("SMD-RADARR-SORTNAME: Ignoriert | Ordnername passt, aber ExternalId gehört nicht zur SMD-Radarr-Suche | ExternalId={0}", item.ExternalId ?? "-");
                return;
            }

            // Only a user metadata edit is an input action. Channel refreshes and
            // metadata provider updates must never launch a new Radarr lookup.
            if ((e.UpdateReason & ItemUpdateType.MetadataEdit) == 0)
            {
                _logger.Info("SMD-RADARR-SORTNAME: Ignoriert | Grund ist keine manuelle Metadatenänderung | UpdateReason={0}", e.UpdateReason);
                return;
            }

            if (string.IsNullOrWhiteSpace(term) || string.Equals(term, item.Name, StringComparison.OrdinalIgnoreCase))
            {
                _logger.Info("SMD-RADARR-SORTNAME: Ignoriert | Sortierungstitel ist leer oder entspricht dem Kacheltitel.");
                return;
            }

            if (term.Length < MinimumTermLength || term.Length > MaximumTermLength)
            {
                _logger.Info("SMD-RADARR-SORTNAME: Ungültige Eingabe | Zeichen={0} | erlaubt={1}-{2}", term.Length, MinimumTermLength, MaximumTermLength);
                return;
            }

            // Emby can raise another MetadataEdit event for the same persisted
            // channel folder while Refresh Internet Channels is processing it.
            // The first event has already started/stored this query; suppress that
            // follow-up so one save cannot launch duplicate Radarr lookups.
            var latest = RadarrSearchResultStore.GetLatest();
            if (latest != null &&
                string.Equals(latest.Term, term, StringComparison.OrdinalIgnoreCase) &&
                DateTime.UtcNow - latest.CreatedUtc < DuplicateSearchWindow)
            {
                _logger.Info("SMD-RADARR-SORTNAME: Doppelte Eingabe ignoriert | derselbe Suchbegriff wurde innerhalb von {0} Minuten bereits verarbeitet | Term={1}", DuplicateSearchWindow.TotalMinutes, term);
                return;
            }

            if (!_inFlight.TryAdd(item.InternalId, 0))
            {
                _logger.Info("SMD-RADARR-SORTNAME: Suche ignoriert | Für diese Kachel läuft bereits eine Suche | Term={0}", term);
                return;
            }

            var capturedTerm = term;
            var capturedItemId = item.InternalId;
            _logger.Info("SMD-RADARR-SORTNAME: Eingabe erkannt | Radarr-Suche wird gestartet | Term={0} | ItemId={1}", capturedTerm, item.Id);

            Task.Run(async () =>
            {
                try
                {
                    var result = await RadarrSearchRunner.ExecuteAsync(
                        capturedTerm,
                        _channelManager,
                        _logger,
                        CancellationToken.None).ConfigureAwait(false);

                    _logger.Info(
                        "SMD-RADARR-SORTNAME: Suche ausgelöst | Term={0} | Treffer={1} | ChannelRefresh={2} | SearchId={3}",
                        result.Term,
                        result.ResultCount,
                        result.ChannelRefreshTriggered,
                        result.SearchId);
                }
                catch (Exception ex)
                {
                    _logger.ErrorException("SMD-RADARR-SORTNAME: Suche fehlgeschlagen | Term=" + capturedTerm, ex);
                }
                finally
                {
                    byte ignored;
                    _inFlight.TryRemove(capturedItemId, out ignored);
                }
            });
        }

        public void Dispose()
        {
            _libraryManager.ItemUpdated -= OnItemUpdated;
            _logger.Info("SMD-RADARR-SORTNAME: Listener beendet.");
        }
    }
}
