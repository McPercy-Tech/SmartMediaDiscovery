using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Channels;
using MediaBrowser.Model.Logging;

namespace SmartMediaDiscovery.ChannelPoC
{
    internal static class LidarrSearchRunner
    {
        public static async Task<LidarrSearchApiResponse> ExecuteAsync(
            string term, IChannelManager channelManager, ILogger logger, CancellationToken cancellationToken)
        {
            term = (term ?? string.Empty).Trim();
            if (term.Length < 2) throw new ArgumentException("Bitte mindestens zwei Zeichen eingeben.");
            if (term.Length > 100) throw new ArgumentException("Der Suchbegriff darf höchstens 100 Zeichen lang sein.");
            if (channelManager == null) throw new ArgumentNullException(nameof(channelManager));

            var configuration = Plugin.Instance == null ? null : Plugin.Instance.Configuration;
            if (configuration == null || !configuration.LidarrEnabled)
                throw new InvalidOperationException("Die Lidarr-Verbindung ist in den SMD-Einstellungen nicht aktiviert.");

            var timer = System.Diagnostics.Stopwatch.StartNew();
            var warmupTask = Task.Run(() => TimedOperationResult<LidarrArtistCacheResult>.Execute(
                () => LidarrClient.GetArtistsForPresence(configuration, CancellationToken.None)));
            List<LidarrArtistLookup> results;
            try
            {
                results = await Task.Run(() => LidarrClient.SearchArtists(configuration, term, cancellationToken), cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                if (logger != null) logger.ErrorException("SMD-LIDARR-SEARCH: Künstler-Suche fehlgeschlagen | Term=" + term, ex);
                throw;
            }

            var warmup = await warmupTask.ConfigureAwait(false);
            var warmupStatus = warmup.Error != null ? "Fehler: " + warmup.Error.GetType().Name :
                warmup.Result == null ? "Kein Ergebnis" : warmup.Result.IsStale ? "Stale Cache" :
                warmup.Result.FromCache ? "Cache" : "Frisch geladen";
            if (warmup.Error != null && logger != null)
                logger.ErrorException("SMD-LIDARR-SEARCH: Lidarr-Bestands-Cache konnte parallel zur Suche nicht vorbereitet werden.", warmup.Error);

            var snapshot = LidarrSearchResultStore.Store(term, results);
            var refreshTriggered = false;
            string refreshError = null;
            long refreshWaitMilliseconds = 0;
            long refreshDurationMilliseconds = 0;
            try
            {
                var refresh = await ChannelRefreshCoordinator.RefreshAsync(channelManager,
                    SmartMediaDiscoveryChannel.MusicRootFolderId, "LIDARR", logger).ConfigureAwait(false);
                refreshTriggered = true;
                refreshWaitMilliseconds = refresh.WaitMilliseconds;
                refreshDurationMilliseconds = refresh.DurationMilliseconds;
            }
            catch (Exception ex)
            {
                refreshError = ex.GetType().Name + ": " + ex.Message;
                if (logger != null) logger.ErrorException("SMD-LIDARR-SEARCH: Channel-Refresh nach Künstler-Suche fehlgeschlagen | SearchId=" + snapshot.SearchId, ex);
            }

            timer.Stop();
            if (logger != null)
                logger.Info("SMD-LIDARR-SEARCH: Suche abgeschlossen | SearchId={0} | Term={1} | Künstler={2} | GesamtMs={3} | PresenceWarmupMs={4} | Presence={5} | ChannelRefresh={6} | RefreshWaitMs={7} | RefreshMs={8}",
                    snapshot.SearchId, term, results.Count, timer.ElapsedMilliseconds, warmup.DurationMilliseconds,
                    warmupStatus, refreshTriggered, refreshWaitMilliseconds, refreshDurationMilliseconds);

            return new LidarrSearchApiResponse
            {
                SearchId = snapshot.SearchId,
                Term = term,
                ResultCount = results.Count,
                ChannelRefreshTriggered = refreshTriggered,
                ChannelRefreshError = refreshError,
                DurationMilliseconds = timer.ElapsedMilliseconds,
                RefreshWaitMilliseconds = refreshWaitMilliseconds,
                RefreshDurationMilliseconds = refreshDurationMilliseconds,
                PresenceWarmupDurationMilliseconds = warmup.DurationMilliseconds,
                PresenceWarmupStatus = warmupStatus,
                Results = results.Select(x =>
                {
                    var artist = LidarrArtistMapper.ToDiscoveryArtist(x);
                    return new LidarrSearchArtistSummary
                    {
                        ArtistName = x.ArtistName,
                        MusicBrainzId = string.IsNullOrWhiteSpace(x.ForeignArtistId) ? x.MbId : x.ForeignArtistId,
                        PosterUrl = artist == null ? null : artist.ImageUrl
                    };
                }).ToList()
            };
        }
    }

    public sealed class LidarrSearchApiResponse
    {
        public string SearchId { get; set; }
        public string Term { get; set; }
        public int ResultCount { get; set; }
        public bool ChannelRefreshTriggered { get; set; }
        public string ChannelRefreshError { get; set; }
        public long DurationMilliseconds { get; set; }
        public long RefreshWaitMilliseconds { get; set; }
        public long RefreshDurationMilliseconds { get; set; }
        public long PresenceWarmupDurationMilliseconds { get; set; }
        public string PresenceWarmupStatus { get; set; }
        public List<LidarrSearchArtistSummary> Results { get; set; }
    }

    public sealed class LidarrSearchArtistSummary
    {
        public string ArtistName { get; set; }
        public string MusicBrainzId { get; set; }
        public string PosterUrl { get; set; }
    }
}
