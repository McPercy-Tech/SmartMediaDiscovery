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
    /// <summary>Uses the persistent Sonarr-Suche channel folder's SortName as cross-client input.</summary>
    public sealed class SonarrSortNameSearchListener : IServerEntryPoint
    {
        private const string SearchFolderName = "Sonarr-Suche";
        private const string SearchFolderExternalId = "sonarr-search-results";
        private const int MinimumTermLength = 2;
        private const int MaximumTermLength = 100;
        private static readonly TimeSpan DuplicateSearchWindow = TimeSpan.FromMinutes(3);
        private readonly ILibraryManager _libraryManager;
        private readonly IChannelManager _channelManager;
        private readonly ILogger _logger;
        private readonly ConcurrentDictionary<long, byte> _inFlight = new ConcurrentDictionary<long, byte>();

        public SonarrSortNameSearchListener(ILibraryManager libraryManager, IChannelManager channelManager, ILogManager logManager)
        {
            _libraryManager = libraryManager ?? throw new ArgumentNullException(nameof(libraryManager));
            _channelManager = channelManager ?? throw new ArgumentNullException(nameof(channelManager));
            _logger = (logManager ?? throw new ArgumentNullException(nameof(logManager))).GetLogger("SmartMediaDiscovery.ChannelPoC");
        }

        public void Run()
        {
            _libraryManager.ItemUpdated += OnItemUpdated;
            _logger.Info("SMD-SONARR-SORTNAME: Listener gestartet | erkennt die persistierte SMD-Channel-Kachel über ExternalId='{0}' (Emby kann Virtual=False melden) | erwartet wird UpdateReason=MetadataEdit.", SearchFolderExternalId);
        }

        private void OnItemUpdated(object sender, ItemChangeEventArgs e)
        {
            if (e == null || e.Item == null) return;
            var item = e.Item;
            if (!item.IsFolder || !string.Equals(item.Name, SearchFolderName, StringComparison.OrdinalIgnoreCase)) return;
            var term = (item.SortName ?? string.Empty).Trim();
            _logger.Info("SMD-SONARR-SORTNAME-EVENT: UpdateReason={0} | ItemId={1} | InternalId={2} | Typ={3} | Titel={4} | SortName='{5}' | Virtual={6} | ExternalId={7}",
                e.UpdateReason, item.Id, item.InternalId, item.GetType().FullName, item.Name, term, item.IsVirtualItem, item.ExternalId ?? "-");

            if (!string.Equals(item.ExternalId, SearchFolderExternalId, StringComparison.Ordinal))
            {
                _logger.Info("SMD-SONARR-SORTNAME: Ignoriert | ExternalId gehört nicht zur SMD-Sonarr-Suche | ExternalId={0}", item.ExternalId ?? "-");
                return;
            }
            if ((e.UpdateReason & ItemUpdateType.MetadataEdit) == 0)
            {
                _logger.Info("SMD-SONARR-SORTNAME: Ignoriert | Grund ist keine manuelle Metadatenänderung | UpdateReason={0}", e.UpdateReason);
                return;
            }
            if (string.IsNullOrWhiteSpace(term) || string.Equals(term, item.Name, StringComparison.OrdinalIgnoreCase))
            {
                _logger.Info("SMD-SONARR-SORTNAME: Ignoriert | Sortierungstitel ist leer oder entspricht dem Kacheltitel.");
                return;
            }
            if (term.Length < MinimumTermLength || term.Length > MaximumTermLength)
            {
                _logger.Info("SMD-SONARR-SORTNAME: Ungültige Eingabe | Zeichen={0} | erlaubt={1}-{2}", term.Length, MinimumTermLength, MaximumTermLength);
                return;
            }
            var latest = SonarrSearchResultStore.GetLatest();
            if (latest != null && string.Equals(latest.Term, term, StringComparison.OrdinalIgnoreCase) &&
                DateTime.UtcNow - latest.CreatedUtc < DuplicateSearchWindow)
            {
                _logger.Info("SMD-SONARR-SORTNAME: Doppelte Eingabe ignoriert | derselbe Suchbegriff wurde innerhalb von {0} Minuten bereits verarbeitet | Term={1}", DuplicateSearchWindow.TotalMinutes, term);
                return;
            }
            if (!_inFlight.TryAdd(item.InternalId, 0))
            {
                _logger.Info("SMD-SONARR-SORTNAME: Suche ignoriert | Für diese Kachel läuft bereits eine Suche | Term={0}", term);
                return;
            }

            var capturedTerm = term;
            var capturedItemId = item.InternalId;
            _logger.Info("SMD-SONARR-SORTNAME: Eingabe erkannt | Sonarr-Suche wird gestartet | Term={0} | ItemId={1}", capturedTerm, item.Id);
            Task.Run(async () =>
            {
                try
                {
                    var result = await SonarrSearchRunner.ExecuteAsync(capturedTerm, _channelManager, _logger, CancellationToken.None).ConfigureAwait(false);
                    _logger.Info("SMD-SONARR-SORTNAME: Suche ausgelöst | Term={0} | Treffer={1} | ChannelRefresh={2} | SearchId={3}",
                        result.Term, result.ResultCount, result.ChannelRefreshTriggered, result.SearchId);
                }
                catch (Exception ex) { _logger.ErrorException("SMD-SONARR-SORTNAME: Suche fehlgeschlagen | Term=" + capturedTerm, ex); }
                finally { byte ignored; _inFlight.TryRemove(capturedItemId, out ignored); }
            });
        }

        public void Dispose()
        {
            _libraryManager.ItemUpdated -= OnItemUpdated;
            _logger.Info("SMD-SONARR-SORTNAME: Listener beendet.");
        }
    }
}
