using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Api;
using MediaBrowser.Controller.Channels;
using MediaBrowser.Controller.Net;
using MediaBrowser.Model.Services;

namespace SmartMediaDiscovery.ChannelPoC
{
    [Route("/SMD/Search/Global", "GET")]
    public sealed class SearchGlobalSmdRequest : IReturn<GlobalSmdSearchApiResponse>
    {
        public string Term { get; set; }
    }

    /// <summary>
    /// Global SMD search entry point. Radarr, Sonarr and Lidarr searches run concurrently;
    /// each provider stores its own latest results and refreshes only its existing root tile.
    /// No favourite/handoff action is initiated by this global search operation.
    /// </summary>
    [Authenticated]
    public sealed class GlobalSearchService : BaseApiService
    {
        private readonly IChannelManager _channelManager;

        public GlobalSearchService(IChannelManager channelManager)
        {
            _channelManager = channelManager ?? throw new ArgumentNullException(nameof(channelManager));
        }

        public async Task<object> Get(SearchGlobalSmdRequest request)
        {
            var term = request == null ? string.Empty : (request.Term ?? string.Empty).Trim();
            if (term.Length < 2) throw new ArgumentException("Bitte mindestens zwei Zeichen eingeben.");
            if (term.Length > 100) throw new ArgumentException("Der Suchbegriff darf höchstens 100 Zeichen lang sein.");
            var configuration = Plugin.Instance == null ? null : Plugin.Instance.Configuration;
            if (configuration == null) throw new InvalidOperationException("SMD-Konfiguration ist nicht verfügbar.");

            var totalTimer = Stopwatch.StartNew();
            var response = new GlobalSmdSearchApiResponse
            {
                Term = term,
                RadarrEnabled = configuration.RadarrEnabled,
                SonarrEnabled = configuration.SonarrEnabled,
                LidarrEnabled = configuration.LidarrEnabled,
                RadarrStatus = configuration.RadarrEnabled ? "Wird ausgeführt" : "Nicht aktiviert",
                SonarrStatus = configuration.SonarrEnabled ? "Wird ausgeführt" : "Nicht aktiviert",
                LidarrStatus = configuration.LidarrEnabled ? "Wird ausgeführt" : "Nicht aktiviert"
            };

            var tasks = new List<Task>();
            if (configuration.RadarrEnabled) tasks.Add(ExecuteRadarrAsync(term, response));
            if (configuration.SonarrEnabled) tasks.Add(ExecuteSonarrAsync(term, response));
            if (configuration.LidarrEnabled) tasks.Add(ExecuteLidarrAsync(term, response));
            if (tasks.Count > 0) await Task.WhenAll(tasks).ConfigureAwait(false);

            totalTimer.Stop();
            response.DurationMilliseconds = totalTimer.ElapsedMilliseconds;
            response.Completed = true;
            Logger.Info(
                "SMD-GLOBAL-SEARCH: Abgeschlossen | Term={0} | GesamtMs={1} | Radarr={2} ({3}, {4}ms) | Sonarr={5} ({6}, {7}ms) | Lidarr={8} ({9}, {10}ms)",
                term, response.DurationMilliseconds,
                response.RadarrStatus, response.RadarrResultCount, response.RadarrDurationMilliseconds,
                response.SonarrStatus, response.SonarrResultCount, response.SonarrDurationMilliseconds,
                response.LidarrStatus, response.LidarrResultCount, response.LidarrDurationMilliseconds);
            return response;
        }

        private async Task ExecuteRadarrAsync(string term, GlobalSmdSearchApiResponse response)
        {
            try
            {
                var result = await RadarrSearchRunner.ExecuteAsync(term, _channelManager, Logger, CancellationToken.None).ConfigureAwait(false);
                response.RadarrResultCount = result.ResultCount;
                response.RadarrChannelRefreshTriggered = result.ChannelRefreshTriggered;
                response.RadarrDurationMilliseconds = result.DurationMilliseconds;
                response.RadarrRefreshWaitMilliseconds = result.RefreshWaitMilliseconds;
                response.RadarrRefreshDurationMilliseconds = result.RefreshDurationMilliseconds;
                response.RadarrPresenceWarmupDurationMilliseconds = result.PresenceWarmupDurationMilliseconds;
                response.RadarrPresenceWarmupStatus = result.PresenceWarmupStatus;
                response.RadarrStatus = result.ChannelRefreshTriggered ? "OK" : "Teilweise: Radarr-Suche erfolgreich, Channel-Refresh fehlgeschlagen";
            }
            catch (Exception ex) { response.RadarrStatus = "Fehler: " + ex.GetType().Name; Logger.ErrorException("SMD-GLOBAL-SEARCH: Radarr-Suche fehlgeschlagen | Term=" + term, ex); }
        }

        private async Task ExecuteSonarrAsync(string term, GlobalSmdSearchApiResponse response)
        {
            try
            {
                var result = await SonarrSearchRunner.ExecuteAsync(term, _channelManager, Logger, CancellationToken.None).ConfigureAwait(false);
                response.SonarrResultCount = result.ResultCount;
                response.SonarrChannelRefreshTriggered = result.ChannelRefreshTriggered;
                response.SonarrDurationMilliseconds = result.DurationMilliseconds;
                response.SonarrRefreshWaitMilliseconds = result.RefreshWaitMilliseconds;
                response.SonarrRefreshDurationMilliseconds = result.RefreshDurationMilliseconds;
                response.SonarrPresenceWarmupDurationMilliseconds = result.PresenceWarmupDurationMilliseconds;
                response.SonarrPresenceWarmupStatus = result.PresenceWarmupStatus;
                response.SonarrStatus = result.ChannelRefreshTriggered ? "OK" : "Teilweise: Sonarr-Suche erfolgreich, Channel-Refresh fehlgeschlagen";
            }
            catch (Exception ex) { response.SonarrStatus = "Fehler: " + ex.GetType().Name; Logger.ErrorException("SMD-GLOBAL-SEARCH: Sonarr-Suche fehlgeschlagen | Term=" + term, ex); }
        }

        private async Task ExecuteLidarrAsync(string term, GlobalSmdSearchApiResponse response)
        {
            try
            {
                var result = await LidarrSearchRunner.ExecuteAsync(term, _channelManager, Logger, CancellationToken.None).ConfigureAwait(false);
                response.LidarrResultCount = result.ResultCount;
                response.LidarrChannelRefreshTriggered = result.ChannelRefreshTriggered;
                response.LidarrDurationMilliseconds = result.DurationMilliseconds;
                response.LidarrRefreshWaitMilliseconds = result.RefreshWaitMilliseconds;
                response.LidarrRefreshDurationMilliseconds = result.RefreshDurationMilliseconds;
                response.LidarrPresenceWarmupDurationMilliseconds = result.PresenceWarmupDurationMilliseconds;
                response.LidarrPresenceWarmupStatus = result.PresenceWarmupStatus;
                response.LidarrStatus = result.ChannelRefreshTriggered ? "OK" : "Teilweise: Lidarr-Suche erfolgreich, Channel-Refresh fehlgeschlagen";
            }
            catch (Exception ex) { response.LidarrStatus = "Fehler: " + ex.GetType().Name; Logger.ErrorException("SMD-GLOBAL-SEARCH: Lidarr-Suche fehlgeschlagen | Term=" + term, ex); }
        }
    }

    public sealed class GlobalSmdSearchApiResponse
    {
        public string Term { get; set; }
        public bool Completed { get; set; }
        public bool RadarrEnabled { get; set; }
        public bool SonarrEnabled { get; set; }
        public bool LidarrEnabled { get; set; }
        public string RadarrStatus { get; set; }
        public string SonarrStatus { get; set; }
        public string LidarrStatus { get; set; }
        public int RadarrResultCount { get; set; }
        public int SonarrResultCount { get; set; }
        public int LidarrResultCount { get; set; }
        public bool RadarrChannelRefreshTriggered { get; set; }
        public bool SonarrChannelRefreshTriggered { get; set; }
        public bool LidarrChannelRefreshTriggered { get; set; }
        public long DurationMilliseconds { get; set; }
        public long RadarrDurationMilliseconds { get; set; }
        public long SonarrDurationMilliseconds { get; set; }
        public long LidarrDurationMilliseconds { get; set; }
        public long RadarrRefreshWaitMilliseconds { get; set; }
        public long SonarrRefreshWaitMilliseconds { get; set; }
        public long LidarrRefreshWaitMilliseconds { get; set; }
        public long RadarrRefreshDurationMilliseconds { get; set; }
        public long SonarrRefreshDurationMilliseconds { get; set; }
        public long LidarrRefreshDurationMilliseconds { get; set; }
        public long RadarrPresenceWarmupDurationMilliseconds { get; set; }
        public long SonarrPresenceWarmupDurationMilliseconds { get; set; }
        public long LidarrPresenceWarmupDurationMilliseconds { get; set; }
        public string RadarrPresenceWarmupStatus { get; set; }
        public string SonarrPresenceWarmupStatus { get; set; }
        public string LidarrPresenceWarmupStatus { get; set; }
    }
}
