using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Plugins;
using MediaBrowser.Controller.Channels;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Logging;

namespace SmartMediaDiscovery.ChannelPoC
{
    /// <summary>
    /// Polls Radarr only for movie IDs that were successfully added by SMD.
    /// No general Radarr library activity is turned into SMD notifications.
    /// </summary>
    public sealed class RadarrNotificationMonitor : IServerEntryPoint
    {
        private readonly IApplicationPaths _applicationPaths;
        private readonly ILogger _logger;
        private readonly IChannelManager _channelManager;
        private readonly ILibraryManager _libraryManager;
        private Timer _timer;
        private int _polling;
        private bool _warnedMissingEmbyKey;

        public RadarrNotificationMonitor(IApplicationPaths applicationPaths, IChannelManager channelManager,
            ILibraryManager libraryManager, ILogManager logManager)
        {
            _applicationPaths = applicationPaths ?? throw new ArgumentNullException(nameof(applicationPaths));
            _channelManager = channelManager ?? throw new ArgumentNullException(nameof(channelManager));
            _libraryManager = libraryManager ?? throw new ArgumentNullException(nameof(libraryManager));
            _logger = (logManager ?? throw new ArgumentNullException(nameof(logManager)))
                .GetLogger("SmartMediaDiscovery.ChannelPoC");
        }

        public void Run()
        {
            try
            {
                NotificationStore.Initialize(_applicationPaths.ProgramDataPath);
                // Run the one-time Emby cache migration off the server entry-point thread.
                // An existing/global channel refresh may hold the coordinator for a while.
                ThreadPool.QueueUserWorkItem(_ => NotificationChannelRefresher.Refresh(
                    _channelManager, _libraryManager, _logger,
                    "7.0.0.12-Startabgleich und Bereinigung alter Benachrichtigungskacheln"));
                _timer = new Timer(Poll, null, TimeSpan.FromSeconds(8), TimeSpan.FromSeconds(20));
                _logger.Info("SMD-NOTIFY: Benachrichtigungsmanager gestartet | Speicher={0} | Quelle=Nur SMD-Radarr-Aufträge | Pollintervall=20s",
                    _applicationPaths.ProgramDataPath);
            }
            catch (Exception ex)
            {
                _logger.ErrorException("SMD-NOTIFY: Benachrichtigungsmanager konnte nicht initialisiert werden", ex);
            }
        }

        private void Poll(object state)
        {
            if (Interlocked.Exchange(ref _polling, 1) != 0) return;
            try
            {
                var configuration = Plugin.Instance == null ? null : Plugin.Instance.Configuration;
                if (configuration == null || !configuration.RadarrEnabled ||
                    string.IsNullOrWhiteSpace(configuration.RadarrApiKey) ||
                    string.IsNullOrWhiteSpace(configuration.RadarrUrl)) return;

                if (configuration.EmbyNotificationsEnabled && string.IsNullOrWhiteSpace(configuration.EmbyApiKey) && !_warnedMissingEmbyKey)
                {
                    _warnedMissingEmbyKey = true;
                    _logger.Info("SMD-NOTIFY: Emby-Clientmeldungen sind aktiviert, aber der Emby-API-Key fehlt noch. Die Historie wird trotzdem gespeichert.");
                }

                var trackedMovies = NotificationStore.GetActiveRadarrMovies();
                if (trackedMovies.Count == 0) return;
                _logger.Info("SMD-NOTIFY-POLL: Aktive SMD-Radarr-Aufträge={0} | IDs={1}",
                    trackedMovies.Count, string.Join(",", trackedMovies.Select(x => x.RadarrMovieId)));

                List<RadarrCommandRecord> commands = null;
                try
                {
                    commands = RadarrClient.GetCommands(configuration, CancellationToken.None);
                    _logger.Info("SMD-NOTIFY-POLL: Radarr-Befehle gelesen | Anzahl={0}", commands == null ? 0 : commands.Count);
                }
                catch (Exception ex)
                {
                    _logger.ErrorException("SMD-NOTIFY: Radarr-Befehle konnten nicht gelesen werden", ex);
                    commands = new List<RadarrCommandRecord>();
                }

                foreach (var tracked in trackedMovies)
                {
                    try { ProcessTrackedMovie(configuration, tracked, commands); }
                    catch (Exception ex)
                    {
                        _logger.ErrorException("SMD-NOTIFY: Statusprüfung fehlgeschlagen | Titel=" + tracked.Title +
                            " | RadarrMovieId=" + tracked.RadarrMovieId, ex);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.ErrorException("SMD-NOTIFY: Polling-Zyklus fehlgeschlagen", ex);
            }
            finally { Interlocked.Exchange(ref _polling, 0); }
        }

        private static readonly TimeSpan UnverifiedSearchWindow = TimeSpan.FromMinutes(10);

        private void ProcessTrackedMovie(PluginConfiguration configuration,
            SmdTrackedRadarrMovie tracked, List<RadarrCommandRecord> commands)
        {
            var history = RadarrClient.GetMovieHistory(configuration, tracked.RadarrMovieId, CancellationToken.None)
                ?? new List<RadarrHistoryRecord>();
            var matchingCommands = (commands ?? new List<RadarrCommandRecord>())
                .Where(command => IsMovieSearchFor(command, tracked.RadarrMovieId))
                .Where(command => CommandTimestamp(command) >= tracked.RequestedUtc.AddSeconds(-30))
                .OrderByDescending(command => command.Ended ?? command.Started ?? command.Queued)
                .ToList();

            var commandTrace = (commands ?? new List<RadarrCommandRecord>())
                .Where(IsMovieSearchCommand)
                .OrderByDescending(command => command.Ended ?? command.Started ?? command.Queued)
                .Take(12)
                .Select(command => "Id=" + command.Id + ",Name=" + (command.Name ?? command.CommandName ?? "?") +
                    ",Status=" + (command.Status ?? "?") + ",Result=" + (command.Result ?? "?") +
                    ",Queued=" + (command.QueuedRaw ?? "?") + ",MovieIds=" +
                    (command.Body == null ? "?" : (command.Body.MovieIds == null ? "" : string.Join("+", command.Body.MovieIds)) +
                        (command.Body.MovieId.HasValue ? "+" + command.Body.MovieId.Value : "")))
                .ToList();
            if (commandTrace.Count > 0)
                _logger.Info("SMD-RADARR-COMMAND-TRACE: Suchbefehle sichtbar | Film={0} | RadarrMovieId={1} | Kandidaten={2}",
                    tracked.Title, tracked.RadarrMovieId, string.Join("; ", commandTrace));

            var matchingCommand = matchingCommands.FirstOrDefault();
            if (matchingCommand != null)
            {
                NotificationStore.UpdateRadarrSearchCommand(tracked.RadarrMovieId,
                    matchingCommand.Status, matchingCommand.Result, matchingCommand.Ended,
                    matchingCommand.Exception);
                tracked.SearchCommandSeen = true;
                if (!string.IsNullOrWhiteSpace(matchingCommand.Status)) tracked.SearchCommandStatus = matchingCommand.Status;
                if (matchingCommand.Ended.HasValue) tracked.SearchCommandEndedUtc = matchingCommand.Ended;
                if (!string.IsNullOrWhiteSpace(matchingCommand.Exception)) tracked.SearchCommandException = matchingCommand.Exception;
                if (!string.IsNullOrWhiteSpace(matchingCommand.Result)) tracked.SearchCommandResult = matchingCommand.Result;
            }

            foreach (var entry in history.Where(x => x != null && x.Id > tracked.LastProcessedHistoryId)
                .OrderBy(x => x.Id))
            {
                bool accepted;
                var notification = NotificationStore.ApplyHistoryEvent(tracked.RadarrMovieId, entry, out accepted);
                // Mirror the persisted tracker only when NotificationStore accepted the
                // event for this request epoch. Older history rows are deliberately
                // consumed but must not make a fresh request look grabbed/completed.
                if (accepted)
                {
                    var historyType = (entry.EventType ?? string.Empty).Trim();
                    if (string.Equals(historyType, "grabbed", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(historyType, "downloadFailed", StringComparison.OrdinalIgnoreCase)) tracked.HasGrabbed = true;
                    if (string.Equals(historyType, "downloadFolderImported", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(historyType, "movieFileImported", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(historyType, "downloadImported", StringComparison.OrdinalIgnoreCase)) tracked.IsCompleted = true;
                }
                _logger.Info("SMD-RADARR-HISTORY-TRACE: Ereignis ausgewertet | Film={0} | HistoryId={1} | EventType={2} | Date={3} | DownloadId={4} | Accepted={5}",
                    tracked.Title, entry.Id, entry.EventType ?? "-", entry.DateRaw ?? "-", entry.DownloadId ?? "-", accepted);
                if (accepted && notification != null) Publish(configuration, notification, true);
            }

            var queue = RadarrClient.GetQueueForMovie(configuration, tracked.RadarrMovieId, CancellationToken.None)
                ?? new List<RadarrQueueRecord>();
            // A movie may briefly have more than one queue row (for example while
            // a download is being handed to the import stage). Evaluate one aggregate
            // phase per movie so the persisted state cannot oscillate between rows.
            var queueState = SelectQueueStateRecord(queue);
            if (queueState != null)
            {
                NotificationStore.UpdateRadarrQueueEmptySince(tracked.RadarrMovieId, null);
                tracked.QueueEmptySinceUtc = null;
                var queueNotification = NotificationStore.ApplyQueueState(tracked.RadarrMovieId, queueState);
                if (GetQueueStatePriority(queueState) > 1)
                {
                    tracked.LastQueueState = FirstNonEmpty(queueState.TrackedDownloadState, queueState.Status);
                    tracked.HasGrabbed = true;
                }
                if (queueNotification != null)
                    Publish(configuration, queueNotification, false);
            }

            _logger.Info("SMD-NOTIFY-POLL: Filmstatus | Film={0} | RadarrMovieId={1} | History={2} | Queue={3} | passende MoviesSearch-Befehle={4} | SearchCommandSeen={5} | CommandStatus={6} | RequestAgeMin={7}",
                tracked.Title, tracked.RadarrMovieId, history.Count, queue.Count, matchingCommands.Count,
                tracked.SearchCommandSeen, tracked.SearchCommandStatus ?? "-",
                Math.Max(0, (int)(DateTime.UtcNow - tracked.RequestedUtc).TotalMinutes));

            // The live Radarr movie resource is authoritative for the final file state.
            // This closes tracking even when a very fast import has already fallen out
            // of the queue or the corresponding history row predates the first poll.
            if (queue.Count == 0 && !tracked.IsCompleted &&
                (tracked.HasGrabbed || !string.IsNullOrWhiteSpace(tracked.LastQueueState) ||
                 (tracked.SearchCommandSeen && IsRadarrCommandTerminal(tracked.SearchCommandStatus))))
            {
                try
                {
                    var liveMovie = RadarrClient.GetMovieById(configuration, tracked.RadarrMovieId, CancellationToken.None);
                    if (liveMovie != null && liveMovie.HasFile)
                    {
                        var imported = NotificationStore.CompleteRadarrFromLiveInventory(
                            tracked.RadarrMovieId, "Radarr meldet hasFile=true; die Filmdatei ist vorhanden.");
                        if (imported != null)
                        {
                            Publish(configuration, imported, true);
                            _logger.Info("SMD-RADARR-NOTIFY: Downloadabschluss über aktuellen Radarr-Bestand bestätigt | Film={0} | RadarrMovieId={1}",
                                tracked.Title, tracked.RadarrMovieId);
                        }
                        return;
                    }
                }
                catch (Exception ex)
                {
                    _logger.Warn("SMD-RADARR-NOTIFY: Aktueller Filmstatus konnte nicht gelesen werden | Film={0} | RadarrMovieId={1} | Fehler={2}",
                        tracked.Title, tracked.RadarrMovieId, ex.Message);
                }
            }

            if (tracked.IsCompleted) return;

            // If Radarr removes a grabbed/downloaded item from its queue without
            // producing an import event, do not leave the card on "Downloads laufen"
            // forever. Require a quiet period and a settled search command first.
            if (queue.Count == 0 && (tracked.HasGrabbed || !string.IsNullOrWhiteSpace(tracked.LastQueueState)))
            {
                if (!tracked.QueueEmptySinceUtc.HasValue)
                {
                    tracked.QueueEmptySinceUtc = DateTime.UtcNow;
                    NotificationStore.UpdateRadarrQueueEmptySince(tracked.RadarrMovieId, tracked.QueueEmptySinceUtc);
                }
                else
                {
                    var requestAge = DateTime.UtcNow - tracked.RequestedUtc;
                    var commandSettled = !tracked.SearchCommandSeen || IsRadarrCommandTerminal(tracked.SearchCommandStatus) ||
                        requestAge >= UnverifiedSearchWindow;
                    if (commandSettled && DateTime.UtcNow - tracked.QueueEmptySinceUtc.Value >= TimeSpan.FromSeconds(60))
                    {
                        var latestActivity = history.Where(x => x != null && x.Date >= tracked.RequestedUtc.AddSeconds(-30))
                            .OrderByDescending(x => x.Date).ThenByDescending(x => x.Id).FirstOrDefault(IsRadarrReleaseActivity);
                        var lastType = latestActivity == null ? string.Empty : (latestActivity.EventType ?? string.Empty);
                        var failed = string.Equals(lastType, "downloadFailed", StringComparison.OrdinalIgnoreCase);
                        var importBlocked = string.Equals(tracked.LastQueueState, "importBlocked", StringComparison.OrdinalIgnoreCase);
                        var paused = string.Equals(tracked.LastQueueState, "paused", StringComparison.OrdinalIgnoreCase);
                        var detail = failed
                            ? "Die Queue ist seit mindestens 60 Sekunden leer; Radarr meldet einen fehlgeschlagenen Download. Eine importierte Filmdatei wurde nicht bestätigt."
                            : importBlocked
                                ? "Der Import war blockiert und die Queue ist seit mindestens 60 Sekunden leer. Radarr bestätigt keine importierte Filmdatei."
                                : paused
                                    ? "Der Download war pausiert und ist seit mindestens 60 Sekunden nicht mehr in der Queue. Radarr bestätigt keine importierte Filmdatei."
                                    : "Die Queue ist seit mindestens 60 Sekunden leer und Radarr meldet hasFile=false. Der Download ist nicht mehr aktiv, ein erfolgreicher Import wurde aber nicht bestätigt.";
                        var completed = NotificationStore.CompleteRadarrWithoutImport(
                            tracked.RadarrMovieId, failed, importBlocked, paused, detail);
                        if (completed != null)
                        {
                            Publish(configuration, completed, true);
                            _logger.Info("SMD-RADARR-NOTIFY: Queue-Ruhephase ohne bestätigten Import abgeschlossen | Film={0} | RadarrMovieId={1} | Fehler={2} | LetzterQueueStatus={3}",
                                tracked.Title, tracked.RadarrMovieId, failed, tracked.LastQueueState ?? "-");
                        }
                        return;
                    }
                }
            }
            else if (queue.Count > 0 && tracked.QueueEmptySinceUtc.HasValue)
            {
                tracked.QueueEmptySinceUtc = null;
                NotificationStore.UpdateRadarrQueueEmptySince(tracked.RadarrMovieId, null);
            }

            if (tracked.SearchCommandSeen && IsRadarrCommandTerminal(tracked.SearchCommandStatus) &&
                !tracked.HasGrabbed && !tracked.SearchNotFoundReported && queue.Count == 0)
            {
                var latestHistory = history.Where(x => x != null && x.Date >= tracked.RequestedUtc.AddSeconds(-30)).ToList();
                var hasReleaseActivity = latestHistory.Any(IsRadarrReleaseActivity);
                if (!hasReleaseActivity)
                {
                    if (IsRadarrCommandFailed(tracked.SearchCommandStatus, tracked.SearchCommandResult, tracked.SearchCommandException))
                    {
                        var failed = NotificationStore.MarkRadarrSearchFailed(tracked.RadarrMovieId,
                            FirstNonEmpty(tracked.SearchCommandException, "Radarr meldet einen fehlgeschlagenen Suchbefehl."));
                        if (failed != null) Publish(configuration, failed, true);
                    }
                    else if (IsRadarrCommandSuccessful(tracked.SearchCommandStatus, tracked.SearchCommandResult, tracked.SearchCommandException))
                    {
                        var hasOnlyRejectedReleases = latestHistory.Any(x =>
                            string.Equals(x.EventType, "downloadIgnored", StringComparison.OrdinalIgnoreCase));
                        var detail = hasOnlyRejectedReleases
                            ? "Radarr hat Releases geprüft, aber keinen gemäß dem gewählten Qualitätsprofil übernommen."
                            : "Radarr hat die Suche beendet, ohne einen passenden Release zu übernehmen.";
                        var notification = NotificationStore.MarkSearchWithoutRelease(tracked.RadarrMovieId, detail);
                        if (notification != null) Publish(configuration, notification, true);
                    }
                    else
                    {
                        var detail = "Radarr hat den Suchbefehl mit Status '" +
                            (tracked.SearchCommandStatus ?? "unbekannt") + "' und Ergebnis '" +
                            (tracked.SearchCommandResult ?? "unbekannt") + "' beendet. Der Abschluss ist nicht eindeutig als Erfolg oder Fehler klassifizierbar.";
                        var notification = NotificationStore.MarkRadarrSearchUnverified(tracked.RadarrMovieId, detail);
                        if (notification != null) Publish(configuration, notification, true);
                    }
                }
            }
            else if (!tracked.HasGrabbed && queue.Count == 0 &&
                DateTime.UtcNow - tracked.RequestedUtc >= UnverifiedSearchWindow)
            {
                var recentActivity = history.Any(x => x != null && x.Date >= tracked.RequestedUtc.AddSeconds(-30) &&
                    IsRadarrReleaseActivity(x));
                if (!recentActivity)
                {
                    var commandState = tracked.SearchCommandSeen
                        ? "Der zugeordnete Suchbefehl blieb bei Status '" + (tracked.SearchCommandStatus ?? "unbekannt") + "'."
                        : "Es wurde kein zuordenbarer MoviesSearch-Befehl gefunden.";
                    var notification = NotificationStore.MarkRadarrSearchUnverified(tracked.RadarrMovieId,
                        "Nach zehn Minuten liegt kein belastbarer Suchabschluss und kein Grab-, Download- oder Importereignis vor. " +
                        commandState + " SMD setzt deshalb keinen erfundenen Suchabschluss.");
                    if (notification != null) Publish(configuration, notification, true);
                }
            }
        }

        private static RadarrQueueRecord SelectQueueStateRecord(List<RadarrQueueRecord> queue)
        {
            if (queue == null || queue.Count == 0) return null;
            return queue.Where(x => x != null)
                .OrderByDescending(GetQueueStatePriority)
                .ThenByDescending(x => x.Id)
                .FirstOrDefault();
        }

        private static int GetQueueStatePriority(RadarrQueueRecord queue)
        {
            var state = FirstNonEmpty(queue.TrackedDownloadState, queue.Status);
            if (string.IsNullOrWhiteSpace(state)) return 0;
            switch (state.Replace("_", string.Empty).Replace(" ", string.Empty).ToLowerInvariant())
            {
                case "importblocked": return 7;
                case "paused": return 6;
                case "importing": return 5;
                case "importpending": return 4;
                case "downloading": return 3;
                case "queued":
                case "delay": return 2;
                default: return 1;
            }
        }

        private static DateTime CommandTimestamp(RadarrCommandRecord command)
        {
            if (command == null) return DateTime.MinValue;
            if (command.Queued != DateTime.MinValue) return command.Queued;
            if (command.Started.HasValue) return command.Started.Value;
            return command.Ended ?? DateTime.MinValue;
        }

        private static bool IsMovieSearchCommand(RadarrCommandRecord command)
        {
            if (command == null) return false;
            var name = (command.Name ?? string.Empty).Replace(" ", string.Empty);
            var displayName = (command.CommandName ?? string.Empty).Replace(" ", string.Empty);
            return IsMovieSearchName(name) || IsMovieSearchName(displayName);
        }

        private static bool IsMovieSearchName(string value)
        {
            return string.Equals(value, "MoviesSearch", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "MovieSearch", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsRadarrCommandTerminal(string status)
        {
            return string.Equals(status, "completed", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(status, "failed", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(status, "aborted", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(status, "cancelled", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(status, "orphaned", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsRadarrCommandFailed(RadarrCommandRecord command)
        {
            return command != null && IsRadarrCommandFailed(command.Status, command.Result, command.Exception);
        }

        private static bool IsRadarrCommandFailed(string status, string result, string exception)
        {
            return string.Equals(status, "failed", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(status, "aborted", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(status, "cancelled", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(status, "orphaned", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(result, "failure", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(result, "failed", StringComparison.OrdinalIgnoreCase) ||
                !string.IsNullOrWhiteSpace(exception);
        }

        private static bool IsRadarrCommandSuccessful(string status, string result, string exception)
        {
            if (IsRadarrCommandFailed(status, result, exception)) return false;
            if (!string.Equals(status, "completed", StringComparison.OrdinalIgnoreCase)) return false;
            return string.IsNullOrWhiteSpace(result) ||
                string.Equals(result, "success", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(result, "successful", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsRadarrReleaseActivity(RadarrHistoryRecord entry)
        {
            if (entry == null) return false;
            var type = (entry.EventType ?? string.Empty).Trim();
            return string.Equals(type, "grabbed", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(type, "downloadFailed", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(type, "downloadFolderImported", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(type, "movieFileImported", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(type, "downloadImported", StringComparison.OrdinalIgnoreCase);
        }

        private static string FirstNonEmpty(params string[] values)
        {
            return values == null ? null : values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
        }

        private static bool IsMovieSearchFor(RadarrCommandRecord command, int movieId)
        {
            if (!IsMovieSearchCommand(command) || command.Body == null) return false;
            return (command.Body.MovieIds != null && command.Body.MovieIds.Contains(movieId)) ||
                (command.Body.MovieId.HasValue && command.Body.MovieId.Value == movieId);
        }

        private void Publish(PluginConfiguration configuration, SmdNotificationRecord notification)
        {
            Publish(configuration, notification, true);
        }

        private void Publish(PluginConfiguration configuration, SmdNotificationRecord notification, bool sendPopup)
        {
            RadarrSearchResultStore.AdvanceDataVersion();
            NotificationChannelRefresher.Refresh(_channelManager, _libraryManager, _logger, "Statusmeldung gespeichert: " + notification.Message);
            if (sendPopup)
            {
                if (notification.OriginCaptureAttempted)
                {
                    EmbyNotificationClient.SendToOriginatingClient(configuration, notification,
                        new SmdNotificationOrigin
                        {
                            DeviceId = notification.OriginDeviceId,
                            Client = notification.OriginClient,
                            DeviceName = notification.OriginDeviceName
                        },
                        message => _logger.Info(message),
                        (message, ex) => _logger.ErrorException(message, ex));
                }
                else
                {
                    // Only legacy tracked jobs created before 4.0.6 retain all-session delivery.
                    // New 4.0.6 jobs never broadcast if origin correlation was unavailable.
                    EmbyNotificationClient.SendToConnectedClients(configuration, notification,
                        message => _logger.Info(message),
                        (message, ex) => _logger.ErrorException(message, ex));
                }
            }
            _logger.Info("SMD-NOTIFY: Meldung gespeichert und Benachrichtigungsordner aktualisiert | Film={0} | Status={1} | Meldung={2} | Popup={3}",
                notification.Title, notification.Status, notification.Message, sendPopup);
        }

        public void Dispose()
        {
            var timer = Interlocked.Exchange(ref _timer, null);
            if (timer != null) timer.Dispose();
        }
    }
}
