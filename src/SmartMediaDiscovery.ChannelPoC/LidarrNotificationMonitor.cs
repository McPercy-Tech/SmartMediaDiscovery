using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Channels;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Plugins;
using MediaBrowser.Model.Logging;

namespace SmartMediaDiscovery.ChannelPoC
{
    /// <summary>
    /// Watches only artists explicitly added by SMD. The three user-facing events are
    /// registered, download started, and download completed; no album/song notifications
    /// are created.
    /// </summary>
    public sealed class LidarrNotificationMonitor : IServerEntryPoint
    {
        private static readonly TimeSpan CompletionQueueQuietPeriod = TimeSpan.FromSeconds(60);
        private readonly IApplicationPaths _applicationPaths;
        private readonly IChannelManager _channelManager;
        private readonly ILibraryManager _libraryManager;
        private readonly ILogger _logger;
        private Timer _timer;
        private int _polling;
        private readonly object _historyLogSync = new object();
        private readonly Dictionary<int, DateTime> _historyErrorLogTimes = new Dictionary<int, DateTime>();
        private readonly HashSet<int> _historyFallbackLogged = new HashSet<int>();
        private static readonly TimeSpan HistoryErrorLogCooldown = TimeSpan.FromMinutes(5);

        public LidarrNotificationMonitor(IApplicationPaths applicationPaths, IChannelManager channelManager,
            ILibraryManager libraryManager, ILogManager logManager)
        {
            _applicationPaths = applicationPaths ?? throw new ArgumentNullException(nameof(applicationPaths));
            _channelManager = channelManager ?? throw new ArgumentNullException(nameof(channelManager));
            _libraryManager = libraryManager ?? throw new ArgumentNullException(nameof(libraryManager));
            _logger = (logManager ?? throw new ArgumentNullException(nameof(logManager))).GetLogger("SmartMediaDiscovery.ChannelPoC");
        }

        public void Run()
        {
            try
            {
                NotificationStore.Initialize(_applicationPaths.ProgramDataPath);
                _timer = new Timer(Poll, null, TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(20));
                _logger.Info("SMD-LIDARR-NOTIFY: Künstler-Benachrichtigungsmonitor gestartet | Pollintervall=20s | Ereignisse=Künstler hinzugefügt/Download läuft/Download abgeschlossen");
            }
            catch (Exception ex) { _logger.ErrorException("SMD-LIDARR-NOTIFY: Monitor konnte nicht initialisiert werden", ex); }
        }

        private void Poll(object state)
        {
            if (Interlocked.Exchange(ref _polling, 1) != 0) return;
            try
            {
                var configuration = Plugin.Instance == null ? null : Plugin.Instance.Configuration;
                if (configuration == null || !configuration.LidarrEnabled ||
                    string.IsNullOrWhiteSpace(configuration.LidarrApiKey) || string.IsNullOrWhiteSpace(configuration.LidarrUrl)) return;
                var trackedArtists = NotificationStore.GetActiveLidarrArtists();
                if (trackedArtists.Count == 0) return;

                List<LidarrQueueRecord> queue;
                try { queue = LidarrClient.GetQueue(configuration, CancellationToken.None) ?? new List<LidarrQueueRecord>(); }
                catch (Exception ex)
                {
                    _logger.ErrorException("SMD-LIDARR-NOTIFY: Lidarr-Warteschlange konnte nicht gelesen werden; Statusbewertung wird ausgesetzt", ex);
                    return;
                }

                _logger.Info("SMD-LIDARR-NOTIFY-POLL: Aktive SMD-Künstler={0} | QueueItems={1}", trackedArtists.Count, queue.Count);
                foreach (var tracked in trackedArtists)
                {
                    try { ProcessArtist(configuration, tracked, queue); }
                    catch (Exception ex)
                    {
                        _logger.ErrorException("SMD-LIDARR-NOTIFY: Statusprüfung fehlgeschlagen | Künstler=" + tracked.Title + " | LidarrArtistId=" + tracked.LidarrArtistId, ex);
                    }
                }
            }
            catch (Exception ex) { _logger.ErrorException("SMD-LIDARR-NOTIFY: Polling-Zyklus fehlgeschlagen", ex); }
            finally { Interlocked.Exchange(ref _polling, 0); }
        }

        private void ProcessArtist(PluginConfiguration configuration, SmdTrackedLidarrArtist tracked,
            List<LidarrQueueRecord> allQueue)
        {
            if (IsHistoryRetryDeferred(tracked.LidarrArtistId)) return;
            var artistQueue = allQueue.Where(x => x != null && x.ArtistId.HasValue && x.ArtistId.Value == tracked.LidarrArtistId).ToList();
            List<LidarrHistoryRecord> history;
            bool usedPagedFallback;
            try
            {
                history = LidarrClient.GetArtistHistory(configuration, tracked.LidarrArtistId,
                    CancellationToken.None, out usedPagedFallback);
                lock (_historyLogSync) _historyErrorLogTimes.Remove(tracked.LidarrArtistId);
                if (usedPagedFallback)
                {
                    lock (_historyLogSync)
                    {
                        if (_historyFallbackLogged.Add(tracked.LidarrArtistId))
                            _logger.Warn("SMD-LIDARR-NOTIFY: Spezial-Endpunkt für Künstlerhistorie liefert HTTP 404; verwende gefilterte Gesamt-Historie | Künstler={0} | LidarrArtistId={1}",
                                tracked.Title, tracked.LidarrArtistId);
                    }
                }
            }
            catch (Exception ex)
            {
                if (ShouldLogHistoryError(tracked.LidarrArtistId))
                    _logger.ErrorException("SMD-LIDARR-NOTIFY: Künstlerhistorie konnte auch über den Fallback nicht gelesen werden | Künstler=" +
                        tracked.Title + " | LidarrArtistId=" + tracked.LidarrArtistId, ex);
                return;
            }
            var recentHistory = history.Where(x => x != null && x.Date != DateTime.MinValue &&
                x.Date >= tracked.RequestedUtc.AddSeconds(-10)).ToList();
            var grabbed = recentHistory.Any(x => IsEvent(x.EventType, "grabbed"));
            // Completion is based on actual track/download import events. An
            // artistFolderImported event only indicates folder creation/import and
            // must not be mistaken for completed music downloads.
            var imported = recentHistory.Any(x => IsEvent(x.EventType, "trackFileImported") ||
                IsEvent(x.EventType, "downloadImported"));
            var activelyDownloading = artistQueue.Any(IsActiveQueueItem);

            if (activelyDownloading || grabbed)
            {
                NotificationStore.UpdateLidarrQueueEmptySince(tracked.LidarrArtistId, null);
                var started = NotificationStore.MarkLidarrDownloadStarted(tracked.LidarrArtistId);
                if (started != null) Publish(started, true);
            }

            if (!imported) return;
            if (artistQueue.Count > 0)
            {
                NotificationStore.UpdateLidarrQueueEmptySince(tracked.LidarrArtistId, null);
                return;
            }

            if (!tracked.QueueEmptySinceUtc.HasValue)
            {
                var now = DateTime.UtcNow;
                NotificationStore.UpdateLidarrQueueEmptySince(tracked.LidarrArtistId, now);
                tracked.QueueEmptySinceUtc = now;
                return;
            }
            if (DateTime.UtcNow - tracked.QueueEmptySinceUtc.Value < CompletionQueueQuietPeriod) return;

            var completed = NotificationStore.MarkLidarrCompleted(tracked.LidarrArtistId);
            if (completed != null) Publish(completed, true);
        }

        private bool IsHistoryRetryDeferred(int artistId)
        {
            lock (_historyLogSync)
            {
                DateTime lastFailure;
                return _historyErrorLogTimes.TryGetValue(artistId, out lastFailure) &&
                    DateTime.UtcNow - lastFailure < HistoryErrorLogCooldown;
            }
        }

        private bool ShouldLogHistoryError(int artistId)
        {
            var now = DateTime.UtcNow;
            lock (_historyLogSync)
            {
                DateTime last;
                if (_historyErrorLogTimes.TryGetValue(artistId, out last) && now - last < HistoryErrorLogCooldown)
                    return false;
                _historyErrorLogTimes[artistId] = now;
                return true;
            }
        }

        private void Publish(SmdNotificationRecord notification, bool refresh)
        {
            if (notification == null) return;
            var configuration = Plugin.Instance == null ? null : Plugin.Instance.Configuration;
            RadarrSearchResultStore.AdvanceDataVersion();
            if (refresh)
                NotificationChannelRefresher.Refresh(_channelManager, _libraryManager, _logger, "Lidarr-Status aktualisiert");
            var origin = notification.OriginCaptureAttempted && !string.IsNullOrWhiteSpace(notification.OriginDeviceId)
                ? new SmdNotificationOrigin { DeviceId = notification.OriginDeviceId, Client = notification.OriginClient, DeviceName = notification.OriginDeviceName }
                : null;
            EmbyNotificationClient.SendToOriginatingClient(configuration, notification, origin,
                message => _logger.Info(message),
                (message, sendError) => _logger.ErrorException(message, sendError));
            _logger.Info("SMD-LIDARR-NOTIFY: Ereignis gespeichert | Künstler={0} | Status={1} | Meldung={2}",
                notification.Title, notification.Status, notification.Message);
        }

        private static bool IsEvent(string value, string expected)
        {
            return string.Equals((value ?? string.Empty).Trim(), expected, StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsActiveQueueItem(LidarrQueueRecord item)
        {
            if (item == null) return false;
            var state = (item.TrackedDownloadState ?? string.Empty).Trim();
            return string.Equals(state, "downloading", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(state, "importPending", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(state, "importing", StringComparison.OrdinalIgnoreCase);
        }

        public void Dispose()
        {
            _timer?.Dispose();
            _logger.Info("SMD-LIDARR-NOTIFY: Künstler-Benachrichtigungsmonitor beendet.");
        }
    }
}
