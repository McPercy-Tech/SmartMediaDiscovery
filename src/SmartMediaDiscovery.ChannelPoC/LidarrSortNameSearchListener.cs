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
    /// <summary>Uses the Music/Lidarr-Suche tile's SortName as the cross-client artist search input.</summary>
    public sealed class LidarrSortNameSearchListener : IServerEntryPoint
    {
        private const string SearchFolderName = "Lidarr-Suche";
        private const string SearchFolderExternalId = "lidarr-search-results";
        private const int MinimumTermLength = 2;
        private const int MaximumTermLength = 100;
        private static readonly TimeSpan DuplicateSearchWindow = TimeSpan.FromMinutes(3);
        private readonly ILibraryManager _libraryManager;
        private readonly IChannelManager _channelManager;
        private readonly ILogger _logger;
        private readonly ConcurrentDictionary<long, byte> _inFlight = new ConcurrentDictionary<long, byte>();

        public LidarrSortNameSearchListener(ILibraryManager libraryManager, IChannelManager channelManager, ILogManager logManager)
        {
            _libraryManager = libraryManager ?? throw new ArgumentNullException(nameof(libraryManager));
            _channelManager = channelManager ?? throw new ArgumentNullException(nameof(channelManager));
            _logger = (logManager ?? throw new ArgumentNullException(nameof(logManager))).GetLogger("SmartMediaDiscovery.ChannelPoC");
        }

        public void Run()
        {
            _libraryManager.ItemUpdated += OnItemUpdated;
            _logger.Info("SMD-LIDARR-SORTNAME: Listener gestartet | ExternalId='{0}' | Eingabe über Sortierungstitel.", SearchFolderExternalId);
        }

        private void OnItemUpdated(object sender, ItemChangeEventArgs e)
        {
            if (e == null || e.Item == null) return;
            var item = e.Item;
            if (!item.IsFolder || !string.Equals(item.Name, SearchFolderName, StringComparison.OrdinalIgnoreCase)) return;
            var term = (item.SortName ?? string.Empty).Trim();
            _logger.Info("SMD-LIDARR-SORTNAME-EVENT: UpdateReason={0} | ItemId={1} | InternalId={2} | Titel={3} | SortName='{4}' | ExternalId={5}",
                e.UpdateReason, item.Id, item.InternalId, item.Name, term, item.ExternalId ?? "-");
            if (!string.Equals(item.ExternalId, SearchFolderExternalId, StringComparison.Ordinal)) return;
            if ((e.UpdateReason & ItemUpdateType.MetadataEdit) == 0) return;
            if (string.IsNullOrWhiteSpace(term) || string.Equals(term, item.Name, StringComparison.OrdinalIgnoreCase)) return;
            if (term.Length < MinimumTermLength || term.Length > MaximumTermLength) return;

            var latest = LidarrSearchResultStore.GetLatest();
            if (latest != null && string.Equals(latest.Term, term, StringComparison.OrdinalIgnoreCase) &&
                DateTime.UtcNow - latest.CreatedUtc < DuplicateSearchWindow) return;
            if (!_inFlight.TryAdd(item.InternalId, 0)) return;

            var capturedTerm = term;
            var capturedId = item.InternalId;
            Task.Run(async () =>
            {
                try
                {
                    var result = await LidarrSearchRunner.ExecuteAsync(capturedTerm, _channelManager, _logger, CancellationToken.None).ConfigureAwait(false);
                    _logger.Info("SMD-LIDARR-SORTNAME: Künstler-Suche ausgelöst | Term={0} | Treffer={1} | Refresh={2} | SearchId={3}",
                        result.Term, result.ResultCount, result.ChannelRefreshTriggered, result.SearchId);
                }
                catch (Exception ex) { _logger.ErrorException("SMD-LIDARR-SORTNAME: Künstler-Suche fehlgeschlagen | Term=" + capturedTerm, ex); }
                finally { byte ignored; _inFlight.TryRemove(capturedId, out ignored); }
            });
        }

        public void Dispose()
        {
            _libraryManager.ItemUpdated -= OnItemUpdated;
            _logger.Info("SMD-LIDARR-SORTNAME: Listener beendet.");
        }
    }
}
