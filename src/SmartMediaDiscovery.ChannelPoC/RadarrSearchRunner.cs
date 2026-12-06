using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Channels;
using MediaBrowser.Model.Logging;

namespace SmartMediaDiscovery.ChannelPoC
{
    /// <summary>
    /// Executes the existing Radarr lookup and the proven targeted channel refresh.
    /// Both the authenticated API route and the SortName input listener use this path.
    /// </summary>
    internal static class RadarrSearchRunner
    {
        public static async Task<RadarrSearchApiResponse> ExecuteAsync(
            string term,
            IChannelManager channelManager,
            ILogger logger,
            CancellationToken cancellationToken)
        {
            term = (term ?? string.Empty).Trim();
            if (term.Length < 2) throw new ArgumentException("Bitte mindestens zwei Zeichen eingeben.");
            if (term.Length > 100) throw new ArgumentException("Der Suchbegriff darf höchstens 100 Zeichen lang sein.");
            if (channelManager == null) throw new ArgumentNullException(nameof(channelManager));

            var configuration = Plugin.Instance == null ? null : Plugin.Instance.Configuration;
            if (configuration == null || !configuration.RadarrEnabled)
                throw new InvalidOperationException("Die Radarr-Verbindung ist in den SMD-Einstellungen nicht aktiviert.");

            var timer = System.Diagnostics.Stopwatch.StartNew();
            List<RadarrMovieLookup> results;
            // The channel refresh immediately needs Radarr's inventory for E/R badges.
            // Start the full inventory fetch in parallel with the targeted catalogue lookup.
            var presenceWarmupTask = Task.Run(() => TimedOperationResult<RadarrMovieCacheResult>.Execute(
                () => RadarrClient.GetMoviesForPresence(configuration, CancellationToken.None)));
            try
            {
                // RadarrClient uses synchronous HttpWebRequest; run it off the event/request thread.
                var lookupTask = Task.Run(
                    () => RadarrClient.SearchMovies(configuration, term, cancellationToken),
                    cancellationToken);
                results = await lookupTask.ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                // The inventory warm-up is deliberately independent. It may finish in
                // the background and populate the shared cache for the next search.
                if (logger != null) logger.ErrorException("SMD-RADARR-SEARCH: Suche bei Radarr fehlgeschlagen | Term=" + term, ex);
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
                logger.ErrorException("SMD-RADARR-SEARCH: Bestands-Cache konnte parallel zur Suche nicht vorbereitet werden.", warmup.Error);

            var snapshot = RadarrSearchResultStore.Store(term, results);
            var refreshTriggered = false;
            string refreshError = null;
            long refreshWaitMilliseconds = 0;
            long refreshDurationMilliseconds = 0;
            try
            {
                var refresh = await ChannelRefreshCoordinator.RefreshAsync(
                    channelManager,
                    SmartMediaDiscoveryChannel.MoviesRootFolderId,
                    "RADARR",
                    logger).ConfigureAwait(false);
                refreshTriggered = true;
                refreshWaitMilliseconds = refresh.WaitMilliseconds;
                refreshDurationMilliseconds = refresh.DurationMilliseconds;
            }
            catch (Exception ex)
            {
                refreshError = ex.GetType().Name + ": " + ex.Message;
                if (logger != null) logger.ErrorException("SMD-RADARR-SEARCH: Channel-Refresh nach Suchaufruf fehlgeschlagen | SearchId=" + snapshot.SearchId, ex);
            }

            timer.Stop();
            if (logger != null)
                logger.Info("SMD-RADARR-SEARCH: Suche abgeschlossen | SearchId={0} | Term={1} | Treffer={2} | GesamtMs={3} | PresenceWarmupMs={4} | Presence={5} | ChannelRefresh={6} | RefreshWaitMs={7} | RefreshMs={8}",
                    snapshot.SearchId, term, results.Count, (int)timer.Elapsed.TotalMilliseconds,
                    presenceWarmupDurationMilliseconds, presenceWarmupStatus, refreshTriggered,
                    refreshWaitMilliseconds, refreshDurationMilliseconds);

            return new RadarrSearchApiResponse
            {
                SearchId = snapshot.SearchId,
                Term = term,
                ResultCount = results.Count,
                ChannelRefreshTriggered = refreshTriggered,
                ChannelRefreshError = refreshError,
                DurationMilliseconds = timer.ElapsedMilliseconds,
                RefreshWaitMilliseconds = refreshWaitMilliseconds,
                RefreshDurationMilliseconds = refreshDurationMilliseconds,
                PresenceWarmupDurationMilliseconds = presenceWarmupDurationMilliseconds,
                PresenceWarmupStatus = presenceWarmupStatus,
                Results = results.Select(x => new RadarrSearchMovieSummary
                {
                    Title = x.Title,
                    OriginalTitle = x.OriginalTitle,
                    Year = x.Year,
                    TmdbId = x.TmdbId,
                    ImdbId = x.ImdbId,
                    PosterUrl = RadarrSearchMovieMapper.GetPosterUrl(x)
                }).ToList()
            };
        }
    }
}
