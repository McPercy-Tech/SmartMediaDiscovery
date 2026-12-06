using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Channels;
using MediaBrowser.Model.Logging;

namespace SmartMediaDiscovery.ChannelPoC
{
    /// <summary>
    /// Serializes SMD channel refreshes. Radarr, Sonarr and Lidarr lookups may run concurrently,
    /// but Emby's same IChannel instance is refreshed one branch at a time.
    /// </summary>
    internal static class ChannelRefreshCoordinator
    {
        private static readonly SemaphoreSlim RefreshGate = new SemaphoreSlim(1, 1);

        public static async Task<ChannelRefreshMetrics> RefreshAsync(
            IChannelManager channelManager,
            string restrictTopLevelFolderId,
            string providerName,
            ILogger logger)
        {
            if (channelManager == null) throw new ArgumentNullException(nameof(channelManager));
            if (string.IsNullOrWhiteSpace(restrictTopLevelFolderId)) throw new ArgumentException("Folder-ID fehlt.", nameof(restrictTopLevelFolderId));

            var waitTimer = Stopwatch.StartNew();
            await RefreshGate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
            waitTimer.Stop();

            var refreshTimer = Stopwatch.StartNew();
            try
            {
                var channel = channelManager.GetChannel<SmartMediaDiscoveryChannel>();
                if (channel == null)
                    throw new InvalidOperationException("Smart-Media-Discovery-Channel wurde von Emby nicht gefunden.");

                // Keep the proven 2.0.2.1 refresh depth and scope. Only serialize calls
                // so simultaneous Radarr/Sonarr/Lidarr global lookups cannot refresh the same
                // Emby channel instance at the same time.
                const int refreshDepth = 3;
                await channelManager.RefreshChannelContent(
                    channel,
                    refreshDepth,
                    restrictTopLevelFolderId,
                    CancellationToken.None).ConfigureAwait(false);

                refreshTimer.Stop();
                var metrics = new ChannelRefreshMetrics
                {
                    WaitMilliseconds = waitTimer.ElapsedMilliseconds,
                    DurationMilliseconds = refreshTimer.ElapsedMilliseconds,
                    DataVersion = channel.DataVersion
                };

                if (logger != null)
                {
                    logger.Info(
                        "SMD-{0}-REFRESH: Zweig aktualisiert | MaxRefreshLevel={1} | RestrictTopLevelFolderId={2} | DataVersion={3} | GateWaitMs={4} | RefreshMs={5}",
                        providerName ?? "CHANNEL",
                        refreshDepth,
                        restrictTopLevelFolderId,
                        metrics.DataVersion,
                        metrics.WaitMilliseconds,
                        metrics.DurationMilliseconds);
                }

                return metrics;
            }
            finally
            {
                RefreshGate.Release();
            }
        }
    }

    internal sealed class ChannelRefreshMetrics
    {
        public long WaitMilliseconds { get; set; }
        public long DurationMilliseconds { get; set; }
        public string DataVersion { get; set; }
    }
}
