using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Threading;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Channels;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Plugins;
using MediaBrowser.Model.Logging;

namespace SmartMediaDiscovery.ChannelPoC
{
    /// <summary>
    /// Aggregates all Sonarr episode activity under the one SMD series request.
    /// Only the initial registration and the final result produce client pop-ups.
    /// </summary>
    public sealed class SonarrNotificationMonitor : IServerEntryPoint
    {
        private static readonly TimeSpan CompletionQueueQuietPeriod = TimeSpan.FromSeconds(60);
        private readonly IApplicationPaths _applicationPaths;
        private readonly IChannelManager _channelManager;
        private readonly ILibraryManager _libraryManager;
        private readonly ILogger _logger;
        private Timer _timer;
        private int _polling;

        public SonarrNotificationMonitor(IApplicationPaths applicationPaths, IChannelManager channelManager,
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
                _timer = new Timer(Poll, null, TimeSpan.FromSeconds(12), TimeSpan.FromSeconds(20));
                _logger.Info("SMD-SONARR-NOTIFY: Serien-Benachrichtigungsmonitor gestartet | Pollintervall=20s | Bündelung=pro Serie | Popup=Start und Abschluss");
            }
            catch (Exception ex)
            {
                _logger.ErrorException("SMD-SONARR-NOTIFY: Monitor konnte nicht initialisiert werden", ex);
            }
        }

        private void Poll(object state)
        {
            if (Interlocked.Exchange(ref _polling, 1) != 0) return;
            try
            {
                var configuration = Plugin.Instance == null ? null : Plugin.Instance.Configuration;
                if (configuration == null || !configuration.SonarrEnabled ||
                    string.IsNullOrWhiteSpace(configuration.SonarrApiKey) || string.IsNullOrWhiteSpace(configuration.SonarrUrl))
                    return;

                var tracked = NotificationStore.GetActiveSonarrSeries();
                if (tracked.Count == 0) return;

                List<SonarrCommandRecord> commands;
                List<SonarrQueueRecord> queue;
                try
                {
                    commands = SonarrClient.GetCommands(configuration, CancellationToken.None);
                    queue = SonarrClient.GetQueue(configuration, CancellationToken.None);
                }
                catch (Exception ex)
                {
                    _logger.ErrorException("SMD-SONARR-NOTIFY: Sonarr-Befehle oder Downloadwarteschlange konnten nicht gelesen werden; Abschlussbewertung wird ausgesetzt", ex);
                    return;
                }

                _logger.Info("SMD-SONARR-NOTIFY-POLL: Aktive SMD-Serienaufträge={0} | SonarrCommands={1} | QueueItems={2}",
                    tracked.Count, commands.Count, queue.Count);

                foreach (var item in tracked)
                {
                    try { ProcessTrackedSeries(configuration, item, commands, queue); }
                    catch (Exception ex)
                    {
                        _logger.ErrorException("SMD-SONARR-NOTIFY: Statusprüfung fehlgeschlagen | Serie=" + item.Title +
                            " | SonarrSeriesId=" + item.SonarrSeriesId, ex);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.ErrorException("SMD-SONARR-NOTIFY: Polling-Zyklus fehlgeschlagen", ex);
            }
            finally { Interlocked.Exchange(ref _polling, 0); }
        }

        private void ProcessTrackedSeries(PluginConfiguration configuration, SmdTrackedSonarrSeries tracked,
            List<SonarrCommandRecord> commands, List<SonarrQueueRecord> allQueue)
        {
            // Sonarr queues the AddOptions search only after its initial series scan.
            // Wait until that concrete command is visible before freezing the episode
            // target list, otherwise a still-running metadata scan could look partial.
            var matchingCommand = commands.Where(x => IsSeriesSearchFor(x, tracked.SonarrSeriesId))
                .Where(x => x.Queued >= tracked.RequestedUtc.AddSeconds(-30))
                .OrderByDescending(x => x.Queued).FirstOrDefault();

            if (matchingCommand != null)
            {
                _logger.Info("SMD-SONARR-NOTIFY: Suchbefehl zugeordnet | Serie={0} | CommandId={1} | Name={2} | Status={3} | Queued={4} | Ended={5}",
                    tracked.Title, matchingCommand.Id, FirstNonEmpty(matchingCommand.Name, matchingCommand.CommandName) ?? "-",
                    matchingCommand.Status ?? "-", matchingCommand.QueuedRaw ?? "-", matchingCommand.EndedRaw ?? "-");
                NotificationStore.UpdateSonarrCommand(tracked.SonarrSeriesId,
                    matchingCommand.Status, matchingCommand.Ended, FirstNonEmpty(matchingCommand.Exception,
                        IsCommandFailed(matchingCommand) ? matchingCommand.Message : null));
                tracked.SearchCommandSeen = true;
                tracked.SearchCommandStatus = matchingCommand.Status;
                if (matchingCommand.Ended.HasValue) tracked.SearchCommandEndedUtc = matchingCommand.Ended;
                tracked.SearchCommandException = FirstNonEmpty(matchingCommand.Exception,
                    IsCommandFailed(matchingCommand) ? matchingCommand.Message : null);
            }

            var episodes = SonarrClient.GetEpisodesForSeries(configuration, tracked.SonarrSeriesId, CancellationToken.None)
                ?? new List<SonarrEpisodeRecord>();

            if (!tracked.TargetEpisodesCaptured && tracked.SearchCommandSeen && episodes.Count > 0)
            {
                var targets = episodes.Where(IsSearchableMissingEpisode)
                    .Select(x => x.Id).Where(x => x > 0).Distinct().ToList();
                if (NotificationStore.CaptureSonarrTargetEpisodes(tracked.SonarrSeriesId, targets))
                {
                    tracked.TargetEpisodeIds = targets;
                    tracked.TargetEpisodesCaptured = true;
                    _logger.Info("SMD-SONARR-NOTIFY: Ziel-Episoden nach erkanntem Sonarr-Suchbefehl erfasst | Serie={0} | SonarrSeriesId={1} | Episoden={2} | Episodenbestand={3}",
                        tracked.Title, tracked.SonarrSeriesId, targets.Count, episodes.Count);
                }
            }

            List<SonarrHistoryRecord> history;
            try
            {
                history = SonarrClient.GetSeriesHistory(configuration, tracked.SonarrSeriesId, CancellationToken.None)
                    ?? new List<SonarrHistoryRecord>();
            }
            catch (WebException ex)
            {
                var response = ex.Response as HttpWebResponse;
                if (response == null || response.StatusCode != HttpStatusCode.NotFound) throw;
                response.Close();

                // A previously tracked Sonarr series can be removed manually or
                // replaced by a new series record. Do not leave its old SMD tile
                // indefinitely stuck in a stale "search running" state.
                bool unavailableChanged;
                var unavailable = NotificationStore.CompleteSonarrSeriesUnavailable(
                    tracked.SonarrSeriesId, "Serie nicht mehr in Sonarr vorhanden – veralteter Auftrag beendet", out unavailableChanged);
                if (unavailableChanged && unavailable != null)
                    RefreshHistory(unavailable, false);
                _logger.Warn("SMD-SONARR-NOTIFY: Alter Serienauftrag geschlossen | Serie={0} | SonarrSeriesId={1} | Grund=HTTP 404",
                    tracked.Title, tracked.SonarrSeriesId);
                return;
            }
            var relevantHistory = history.Where(x => x != null && x.Date >= tracked.RequestedUtc &&
                x.Date != DateTime.MinValue && x.SeriesId == tracked.SonarrSeriesId).ToList();

            // The first monitor poll can happen after a very fast import. Include
            // every episode that Sonarr actually touched after the SMD request so
            // that those early imports are not omitted from the denominator.
            var targetIds = new HashSet<int>(tracked.TargetEpisodeIds ?? new List<int>());
            foreach (var entry in relevantHistory.Where(x => x.EpisodeId.HasValue &&
                (IsImportEvent(x) || IsEvent(x, SonarrEventGrabbed) || IsEvent(x, SonarrEventDownloadFailed))))
                targetIds.Add(entry.EpisodeId.Value);

            // The live Sonarr episode resource is the source of truth for files that
            // are actually present now. History is used to identify current failures
            // and to retain fast events that happened before the first polling pass.
            var importedEpisodeIds = new HashSet<int>(episodes.Where(x => x != null && x.HasFile && targetIds.Contains(x.Id))
                .Select(x => x.Id));

            var seriesQueue = allQueue.Where(x => x != null && x.SeriesId.HasValue && x.SeriesId.Value == tracked.SonarrSeriesId).ToList();
            // Queue rows for episodes outside this request must not keep the SMD request
            // in "Downloads laufen" after all episodes that SMD actually searched are imported.
            if (targetIds.Count > 0)
                seriesQueue = seriesQueue.Where(x => !x.EpisodeId.HasValue || targetIds.Contains(x.EpisodeId.Value)).ToList();
            var activeQueue = seriesQueue.Where(IsActiveQueueRecord).ToList();
            var queuedEpisodeIds = new HashSet<int>(activeQueue.Where(x => x.EpisodeId.HasValue)
                .Select(x => x.EpisodeId.Value));
            var latestHistoryByEpisode = relevantHistory
                .Where(x => x.EpisodeId.HasValue && targetIds.Contains(x.EpisodeId.Value))
                .GroupBy(x => x.EpisodeId.Value)
                .ToDictionary(group => group.Key,
                    group => group.OrderByDescending(x => x.Date).ThenByDescending(x => x.Id).First());
            var failedEpisodeIds = new HashSet<int>(latestHistoryByEpisode
                .Where(pair => IsEvent(pair.Value, SonarrEventDownloadFailed))
                .Select(pair => pair.Key));
            // Sonarr may retain a terminal failed queue row until it is manually removed.
            // Count it only when it still represents the latest known download attempt.
            // A newer grab for the same episode must supersede an older failed queue row.
            foreach (var failedQueueItem in seriesQueue.Where(IsTerminalQueueFailure))
            {
                if (!failedQueueItem.EpisodeId.HasValue) continue;
                SonarrHistoryRecord latestHistory;
                if (!latestHistoryByEpisode.TryGetValue(failedQueueItem.EpisodeId.Value, out latestHistory))
                {
                    failedEpisodeIds.Add(failedQueueItem.EpisodeId.Value);
                    continue;
                }
                if (IsEvent(latestHistory, SonarrEventDownloadFailed) ||
                    (IsEvent(latestHistory, SonarrEventGrabbed) &&
                     !string.IsNullOrWhiteSpace(failedQueueItem.DownloadId) &&
                     string.Equals(failedQueueItem.DownloadId, latestHistory.DownloadId, StringComparison.OrdinalIgnoreCase)))
                    failedEpisodeIds.Add(failedQueueItem.EpisodeId.Value);
            }
            failedEpisodeIds.IntersectWith(targetIds);
            failedEpisodeIds.ExceptWith(importedEpisodeIds);
            failedEpisodeIds.ExceptWith(queuedEpisodeIds);
            var total = targetIds.Count;
            var imported = importedEpisodeIds.Count;
            var remaining = Math.Max(0, total - imported);
            var failed = Math.Min(failedEpisodeIds.Count, remaining);
            var withoutFile = Math.Max(0, remaining - failed);
            var importedText = imported.ToString(CultureInfo.InvariantCulture) + "/" +
                total.ToString(CultureInfo.InvariantCulture) + " Episoden importiert";

            // A complete live file inventory is stronger evidence than the command's
            // terminal timestamp or the 60-second quiet period. If every target episode
            // is already present and no target queue work remains, finalize immediately.
            if (total > 0 && imported >= total && activeQueue.Count == 0)
            {
                var completedMessage = "Alle Episoden geladen – " + BuildCounts(imported, total, failed, withoutFile);
                bool completedChanged;
                var completedRecord = NotificationStore.UpdateSonarrNotification(
                    tracked.SonarrSeriesId, completedMessage, "success", true, out completedChanged);
                NotificationStore.UpdateSonarrQueueEmptySince(tracked.SonarrSeriesId, null);
                _logger.Info("SMD-SONARR-NOTIFY-POLL: Vollständiger Import erkannt; 60-Sekunden-Ruhephase übersprungen | Serie={0} | SonarrSeriesId={1} | Ziel={2} | Importiert={3} | QueueAktiv=0",
                    tracked.Title, tracked.SonarrSeriesId, total, imported);
                if (completedChanged && completedRecord != null)
                {
                    RefreshHistory(completedRecord, true);
                    _logger.Info("SMD-SONARR-NOTIFY: Serienauftrag abgeschlossen | Serie={0} | SonarrSeriesId={1} | Meldung={2}",
                        tracked.Title, tracked.SonarrSeriesId, completedMessage);
                }
                return;
            }

            string progress;
            string progressStatus = "progress";
            if (activeQueue.Count > 0)
            {
                var importQueueCount = activeQueue.Count(IsImportQueueRecord);
                var failurePendingCount = activeQueue.Count(IsFailurePendingQueueRecord);
                var downloadQueueCount = activeQueue.Count(IsDownloadQueueRecord);
                string phase;
                if (importQueueCount > 0 && downloadQueueCount > 0)
                    phase = "Downloads und Import laufen";
                else if (importQueueCount > 0)
                    phase = "Import läuft";
                else if (failurePendingCount > 0 && downloadQueueCount == 0)
                    phase = "Downloadprüfung läuft";
                else
                    phase = "Downloads laufen";

                progress = phase + " – " + importedText + " · " +
                    activeQueue.Count.ToString(CultureInfo.InvariantCulture) + " offene Vorgänge";
            }
            else if (tracked.SearchCommandSeen && IsCommandTerminal(tracked.SearchCommandStatus))
            {
                // A completed search can hand releases to the download client a few
                // seconds later. During that quiet window do not claim that searching
                // is still running; use a neutral handoff-check state instead.
                var commandFailedForProgress = IsCommandFailed(matchingCommand) ||
                    IsCommandFailed(tracked.SearchCommandStatus, tracked.SearchCommandException);
                progressStatus = commandFailedForProgress ? "danger" : "warning";
                progress = (commandFailedForProgress
                    ? "Suche fehlgeschlagen – prüfe Ergebnis"
                    : "Übergabe prüfen – Sonarr-Suche beendet") + " · " + importedText;
            }
            else
            {
                progress = tracked.TargetEpisodesCaptured
                    ? "Suche läuft – " + importedText
                    : "Suche läuft – Episodenbestand wird noch ermittelt";
            }
            if (failed > 0)
                progress += " · " + failed.ToString(CultureInfo.InvariantCulture) + " aktuelle Downloadfehler";

            bool progressChanged;
            var progressRecord = NotificationStore.UpdateSonarrNotification(tracked.SonarrSeriesId,
                progress, progressStatus, false, out progressChanged);
            if (progressChanged && progressRecord != null) RefreshHistory(progressRecord, false);

            var bannerLabel = NotificationPresentation.GetTileBadgeLabel(progressStatus, progress, "Sonarr");
            var phaseDiagnostic = activeQueue.Count > 0
                ? (activeQueue.Count(IsImportQueueRecord) > 0 && activeQueue.Count(IsDownloadQueueRecord) > 0 ? "Downloads+Import" :
                   activeQueue.Count(IsImportQueueRecord) > 0 ? "Import" :
                   activeQueue.Count(IsFailurePendingQueueRecord) > 0 ? "Fehlerprüfung" : "Downloads")
                : (tracked.SearchCommandSeen && IsCommandTerminal(tracked.SearchCommandStatus) ? "Übergabeprüfung" : "Suche");
            _logger.Info("SMD-SONARR-NOTIFY-POLL: Serienstatus | Serie={0} | SonarrSeriesId={1} | Ziel={2} | Importiert={3} | FehlerEpisoden={4} | QueueAktiv={5} | QueueGesamt={6} | SearchCommandSeen={7} | CommandStatus={8} | Phase={9} | Banner={10} | Meldung={11}",
                tracked.Title, tracked.SonarrSeriesId, total, imported, failed, activeQueue.Count, seriesQueue.Count,
                tracked.SearchCommandSeen, tracked.SearchCommandStatus ?? "-", phaseDiagnostic, bannerLabel, progress);

            if (!tracked.SearchCommandSeen || !IsCommandTerminal(tracked.SearchCommandStatus))
                return;

            if (activeQueue.Count > 0)
            {
                NotificationStore.UpdateSonarrQueueEmptySince(tracked.SonarrSeriesId, null);
                return;
            }

            var emptySince = tracked.QueueEmptySinceUtc;
            if (!emptySince.HasValue)
            {
                NotificationStore.UpdateSonarrQueueEmptySince(tracked.SonarrSeriesId, DateTime.UtcNow);
                return;
            }
            if (DateTime.UtcNow - emptySince.Value < CompletionQueueQuietPeriod)
                return;

            var inventoryUnavailable = !tracked.TargetEpisodesCaptured;
            if (inventoryUnavailable && DateTime.UtcNow - tracked.RequestedUtc < TimeSpan.FromMinutes(5))
                return;

            var commandFailed = IsCommandFailed(matchingCommand) ||
                IsCommandFailed(tracked.SearchCommandStatus, tracked.SearchCommandException);
            string finalMessage;
            string finalStatus;
            if (commandFailed)
            {
                finalStatus = "danger";
                finalMessage = "Sonarr-Suche mit Fehler beendet" +
                    (inventoryUnavailable ? " – Episodenliste konnte nicht vollständig ausgewertet werden" : " – " + BuildCounts(imported, total, failed, withoutFile)) +
                    " · " + LimitText(FirstNonEmpty(tracked.SearchCommandException, "Sonarr meldet einen fehlgeschlagenen Suchauftrag."), 180);
            }
            else if (inventoryUnavailable)
            {
                finalStatus = "warning";
                finalMessage = "Ergebnis unvollständig – Sonarr hat keine auswertbare Episodenliste geliefert; Ergebnis nicht vollständig prüfbar";
            }
            else if (total == 0)
            {
                finalStatus = "success";
                finalMessage = "Suche abgeschlossen – keine aktuell fehlenden, bereits ausgestrahlten Episoden vorhanden";
            }
            else if (remaining == 0)
            {
                finalStatus = "success";
                finalMessage = "Alle Episoden geladen – " + BuildCounts(imported, total, failed, withoutFile);
            }
            else if (imported == 0 && failed == 0)
            {
                // No episode has a file, no current queue item exists and no
                // current failed attempt is known: this is the explicit no-release case.
                finalStatus = "warning";
                finalMessage = "Keine Releases gefunden – " + BuildCounts(imported, total, failed, withoutFile);
            }
            else if (imported == 0 && failed > 0)
            {
                finalStatus = "danger";
                finalMessage = "Downloadfehler – " + BuildCounts(imported, total, failed, withoutFile);
            }
            else
            {
                finalStatus = "warning";
                finalMessage = "Teilweise geladen – " + BuildCounts(imported, total, failed, withoutFile);
            }

            bool finalChanged;
            var finalRecord = NotificationStore.UpdateSonarrNotification(tracked.SonarrSeriesId,
                finalMessage, finalStatus, true, out finalChanged);
            if (finalChanged && finalRecord != null)
            {
                RefreshHistory(finalRecord, true);
                _logger.Info("SMD-SONARR-NOTIFY: Serienauftrag abgeschlossen | Serie={0} | SonarrSeriesId={1} | Meldung={2}",
                    tracked.Title, tracked.SonarrSeriesId, finalMessage);
            }
        }

        private void RefreshHistory(SmdNotificationRecord notification, bool sendPopup)
        {
            RadarrSearchResultStore.AdvanceDataVersion();
            NotificationChannelRefresher.Refresh(_channelManager, _libraryManager, _logger,
                "Sonarr-Status aktualisiert: " + notification.Message);
            if (!sendPopup) return;
            EmbyNotificationClient.SendToOriginatingClient(Plugin.Instance == null ? null : Plugin.Instance.Configuration,
                notification,
                new SmdNotificationOrigin
                {
                    DeviceId = notification.OriginDeviceId,
                    Client = notification.OriginClient,
                    DeviceName = notification.OriginDeviceName
                },
                message => _logger.Info(message),
                (message, ex) => _logger.ErrorException(message, ex));
        }


        private static bool IsImportQueueRecord(SonarrQueueRecord item)
        {
            if (item == null) return false;
            var state = (item.TrackedDownloadState ?? string.Empty).Trim();
            return string.Equals(state, "importBlocked", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(state, "importPending", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(state, "importing", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsFailurePendingQueueRecord(SonarrQueueRecord item)
        {
            return item != null && string.Equals((item.TrackedDownloadState ?? string.Empty).Trim(),
                "failedPending", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsDownloadQueueRecord(SonarrQueueRecord item)
        {
            if (item == null || IsImportQueueRecord(item) || IsFailurePendingQueueRecord(item)) return false;
            var state = (item.TrackedDownloadState ?? string.Empty).Trim();
            var status = (item.Status ?? string.Empty).Trim();
            if (string.Equals(state, "downloading", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(status, "downloading", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(status, "queued", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(status, "delay", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(status, "paused", StringComparison.OrdinalIgnoreCase))
                return true;
            // Unknown but still-active Sonarr queue states should not be mislabeled
            // as a search; the queue entry itself means downstream work is pending.
            return IsActiveQueueRecord(item);
        }

        private static bool IsActiveQueueRecord(SonarrQueueRecord item)
        {
            if (item == null) return false;
            var state = (item.TrackedDownloadState ?? string.Empty).Trim();
            if (string.Equals(state, "failed", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(state, "ignored", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(state, "imported", StringComparison.OrdinalIgnoreCase))
                return false;

            // FailedPending is transitional: Sonarr has detected a failure but has not
            // completed its failed-download handling. Keep it active for the quiet
            // period; only the final Failed state counts as a terminal queue failure.
            if (string.Equals(state, "downloading", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(state, "importBlocked", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(state, "importPending", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(state, "importing", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(state, "failedPending", StringComparison.OrdinalIgnoreCase))
                return true;

            var status = (item.Status ?? string.Empty).Trim();
            return !string.Equals(status, "failed", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(status, "completed", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsTerminalQueueFailure(SonarrQueueRecord item)
        {
            if (item == null) return false;
            var state = (item.TrackedDownloadState ?? string.Empty).Trim();
            return string.Equals(state, "failed", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(item.Status, "failed", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsSearchableMissingEpisode(SonarrEpisodeRecord episode)
        {
            if (episode == null || episode.Id <= 0 || !episode.Monitored || episode.HasFile) return false;
            DateTime airDate;
            var value = FirstNonEmpty(episode.AirDateUtc, episode.AirDate);
            if (string.IsNullOrWhiteSpace(value) || !DateTime.TryParse(value, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out airDate)) return false;
            return airDate <= DateTime.UtcNow.AddMinutes(1);
        }

        // Sonarr API v3 serialises EpisodeHistoryEventType as its stable string name.
        // Do not infer event meaning from the underlying C# enum's numeric value.
        private const string SonarrEventGrabbed = "grabbed";
        private const string SonarrEventSeriesFolderImported = "seriesFolderImported";
        private const string SonarrEventDownloadFolderImported = "downloadFolderImported";
        private const string SonarrEventDownloadFailed = "downloadFailed";

        private static bool IsEvent(SonarrHistoryRecord entry, string eventName)
        {
            return entry != null && string.Equals(entry.EventType, eventName, StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsImportEvent(SonarrHistoryRecord entry)
        {
            return IsEvent(entry, SonarrEventSeriesFolderImported) ||
                IsEvent(entry, SonarrEventDownloadFolderImported);
        }

        private static bool IsSeriesSearchFor(SonarrCommandRecord command, int seriesId)
        {
            if (command == null || command.Body == null) return false;
            var name = (command.Name ?? string.Empty).Replace(" ", string.Empty);
            var displayName = (command.CommandName ?? string.Empty).Replace(" ", string.Empty);
            var isSeriesSearch = IsSearchCommandName(name) || IsSearchCommandName(displayName);
            if (!isSeriesSearch) return false;
            return command.Body.SeriesId == seriesId ||
                (command.Body.SeriesIds != null && command.Body.SeriesIds.Contains(seriesId));
        }

        private static bool IsSearchCommandName(string value)
        {
            return string.Equals(value, "SeriesSearch", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "MissingEpisodeSearch", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsCommandTerminal(string status)
        {
            return string.Equals(status, "completed", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(status, "failed", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(status, "aborted", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(status, "cancelled", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(status, "orphaned", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsCommandFailed(SonarrCommandRecord command)
        {
            if (command == null) return false;
            return IsCommandFailed(command.Status, command.Exception);
        }

        private static bool IsCommandFailed(string status, string exception)
        {
            return string.Equals(status, "failed", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(status, "aborted", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(status, "cancelled", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(status, "orphaned", StringComparison.OrdinalIgnoreCase) ||
                !string.IsNullOrWhiteSpace(exception);
        }

        private static string BuildCounts(int imported, int total, int failed, int withoutFile)
        {
            return imported.ToString(CultureInfo.InvariantCulture) + "/" + total.ToString(CultureInfo.InvariantCulture) +
                " Episoden importiert · " + failed.ToString(CultureInfo.InvariantCulture) +
                " mit aktuellem Downloadfehler · " + withoutFile.ToString(CultureInfo.InvariantCulture) + " weiterhin ohne Datei";
        }

        private static string FirstNonEmpty(params string[] values)
        {
            return values == null ? null : values.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
        }

        private static string LimitText(string value, int maximumLength)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            value = value.Trim();
            return value.Length <= maximumLength ? value : value.Substring(0, maximumLength - 1) + "…";
        }

        public void Dispose()
        {
            var timer = Interlocked.Exchange(ref _timer, null);
            if (timer != null) timer.Dispose();
        }
    }
}
