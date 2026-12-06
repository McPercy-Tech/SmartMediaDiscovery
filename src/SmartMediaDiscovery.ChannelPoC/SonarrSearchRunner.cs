using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Channels;
using MediaBrowser.Model.Logging;

namespace SmartMediaDiscovery.ChannelPoC
{
    internal static class SonarrSearchRunner
    {
        public static async Task<SonarrSearchApiResponse> ExecuteAsync(
            string term, IChannelManager channelManager, ILogger logger, CancellationToken cancellationToken)
        {
            term = (term ?? string.Empty).Trim();
            if (term.Length < 2) throw new ArgumentException("Bitte mindestens zwei Zeichen eingeben.");
            if (term.Length > 100) throw new ArgumentException("Der Suchbegriff darf höchstens 100 Zeichen lang sein.");
            if (channelManager == null) throw new ArgumentNullException(nameof(channelManager));
            var configuration = Plugin.Instance == null ? null : Plugin.Instance.Configuration;
            if (configuration == null || !configuration.SonarrEnabled)
                throw new InvalidOperationException("Die Sonarr-Verbindung ist in den SMD-Einstellungen nicht aktiviert.");

            var timer = System.Diagnostics.Stopwatch.StartNew();
            List<SonarrSeriesLookup> results;
            // Prepare the Sonarr inventory at the same time as the catalogue lookup.
            // The subsequent channel refresh needs this list to calculate E/S badges.
            var presenceWarmupTask = Task.Run(() => TimedOperationResult<SonarrSeriesCacheResult>.Execute(
                () => SonarrClient.GetSeriesForPresence(configuration, CancellationToken.None)));
            try
            {
                var lookupTask = Task.Run(() => SonarrClient.SearchSeries(configuration, term, cancellationToken), cancellationToken);
                results = await lookupTask.ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                // The inventory warm-up is deliberately independent. It may finish in
                // the background and populate the shared cache for the next search.
                if (logger != null) logger.ErrorException("SMD-SONARR-SEARCH: Suche bei Sonarr fehlgeschlagen | Term=" + term, ex);
                throw;
            }

            var warmup = await presenceWarmupTask.ConfigureAwait(false);
            var presenceWarmup = warmup.Result;
            var presenceWarmupDurationMilliseconds = warmup.DurationMilliseconds;
            var presenceWarmupStatus = warmup.Error != null
                ? "Fehler: " + warmup.Error.GetType().Name
                : presenceWarmup == null ? "Kein Ergebnis"
                : presenceWarmup.IsStale ? "Stale Cache"
                : presenceWarmup.FromCache ? "Cache" : "Frisch geladen";
            if (warmup.Error != null && logger != null)
                logger.ErrorException("SMD-SONARR-SEARCH: Bestands-Cache konnte parallel zur Suche nicht vorbereitet werden.", warmup.Error);

            var snapshot = SonarrSearchResultStore.Store(term, results);
            var refreshTriggered = false;
            string refreshError = null;
            long refreshWaitMilliseconds = 0;
            long refreshDurationMilliseconds = 0;
            try
            {
                var refresh = await ChannelRefreshCoordinator.RefreshAsync(
                    channelManager,
                    SmartMediaDiscoveryChannel.SeriesRootFolderId,
                    "SONARR",
                    logger).ConfigureAwait(false);
                refreshTriggered = true;
                refreshWaitMilliseconds = refresh.WaitMilliseconds;
                refreshDurationMilliseconds = refresh.DurationMilliseconds;
            }
            catch (Exception ex)
            {
                refreshError = ex.GetType().Name + ": " + ex.Message;
                if (logger != null) logger.ErrorException("SMD-SONARR-SEARCH: Channel-Refresh nach Suchaufruf fehlgeschlagen | SearchId=" + snapshot.SearchId, ex);
            }

            timer.Stop();
            if (logger != null)
                logger.Info("SMD-SONARR-SEARCH: Suche abgeschlossen | SearchId={0} | Term={1} | Treffer={2} | GesamtMs={3} | PresenceWarmupMs={4} | Presence={5} | ChannelRefresh={6} | RefreshWaitMs={7} | RefreshMs={8}",
                    snapshot.SearchId, term, results.Count, (int)timer.Elapsed.TotalMilliseconds,
                    presenceWarmupDurationMilliseconds, presenceWarmupStatus, refreshTriggered,
                    refreshWaitMilliseconds, refreshDurationMilliseconds);

            return new SonarrSearchApiResponse
            {
                SearchId = snapshot.SearchId, Term = term, ResultCount = results.Count,
                ChannelRefreshTriggered = refreshTriggered, ChannelRefreshError = refreshError,
                DurationMilliseconds = timer.ElapsedMilliseconds,
                RefreshWaitMilliseconds = refreshWaitMilliseconds,
                RefreshDurationMilliseconds = refreshDurationMilliseconds,
                PresenceWarmupDurationMilliseconds = presenceWarmupDurationMilliseconds,
                PresenceWarmupStatus = presenceWarmupStatus,
                Results = results.Select(x => new SonarrSearchSeriesSummary
                {
                    Title = x.Title, Year = x.Year, TvdbId = x.TvdbId, TmdbId = x.TmdbId,
                    ImdbId = x.ImdbId, PosterUrl = SonarrSearchMapper.ToDiscoverySeries(x)?.ImageUrl
                }).ToList()
            };
        }
    }
}
