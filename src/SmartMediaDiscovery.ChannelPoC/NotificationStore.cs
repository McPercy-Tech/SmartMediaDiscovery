using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text.RegularExpressions;
using System.Threading;

namespace SmartMediaDiscovery.ChannelPoC
{
    /// <summary>
    /// Durable SMD-owned notification history and the Radarr movie IDs that SMD itself
    /// submitted. Only these IDs are considered by the Radarr notification monitor.
    /// </summary>
    internal static class NotificationStore
    {
        public const int MaxNotifications = 20;
        private static readonly object Sync = new object();
        private static string _filePath;
        private static SmdNotificationDatabase _database = new SmdNotificationDatabase();

        public static void Initialize(string programDataPath)
        {
            if (string.IsNullOrWhiteSpace(programDataPath))
                throw new ArgumentException("Emby ProgramDataPath ist leer.", nameof(programDataPath));

            lock (Sync)
            {
                var directory = Path.Combine(programDataPath, "SmartMediaDiscovery", "Notifications");
                Directory.CreateDirectory(directory);
                var path = Path.Combine(directory, "notifications-v1.json");
                if (string.Equals(_filePath, path, StringComparison.OrdinalIgnoreCase)) return;

                _filePath = path;
                _database = Load(path);
                var normalized = NormalizeLegacyNotificationsLocked();
                var sonarrDeduplicated = NormalizeDuplicateSonarrTrackingLocked();
                var sonarrFailuresNormalized = NormalizeSonarrFailureNotificationsLocked();
                var trimmed = _database.Notifications.Count > MaxNotifications;
                if (trimmed)
                    _database.Notifications = _database.Notifications.OrderByDescending(x => x.CreatedUtc)
                        .Take(MaxNotifications).ToList();
                if (normalized || sonarrDeduplicated || sonarrFailuresNormalized || trimmed) SaveLocked();
            }
        }

        public static SmdNotificationRecord RegisterRadarrRequest(int movieId, string imdbId,
            string tmdbId, string title, int? year)
        {
            return RegisterRadarrRequestCore(movieId, imdbId, tmdbId, title, year, null, null, false, DateTime.UtcNow);
        }

        public static SmdNotificationRecord RegisterRadarrRequest(int movieId, string imdbId,
            string tmdbId, string title, int? year, string posterUrl)
        {
            return RegisterRadarrRequestCore(movieId, imdbId, tmdbId, title, year, posterUrl, null, false, DateTime.UtcNow);
        }

        public static SmdNotificationRecord RegisterRadarrRequest(int movieId, string imdbId,
            string tmdbId, string title, int? year, string posterUrl, SmdNotificationOrigin origin)
        {
            // This overload is called by the FavoriteItems path after an origin-capture
            // attempt. A missing origin must never broadcast later.
            return RegisterRadarrRequestCore(movieId, imdbId, tmdbId, title, year, posterUrl, origin, true, DateTime.UtcNow);
        }

        public static SmdNotificationRecord RegisterRadarrRequest(int movieId, string imdbId,
            string tmdbId, string title, int? year, string posterUrl, SmdNotificationOrigin origin,
            DateTime requestStartedUtc)
        {
            return RegisterRadarrRequestCore(movieId, imdbId, tmdbId, title, year, posterUrl, origin, true, requestStartedUtc);
        }

        private static SmdNotificationRecord RegisterRadarrRequestCore(int movieId, string imdbId,
            string tmdbId, string title, int? year, string posterUrl, SmdNotificationOrigin origin,
            bool originCaptureAttempted, DateTime requestStartedUtc)
        {
            if (movieId <= 0) throw new ArgumentOutOfRangeException(nameof(movieId));
            lock (Sync)
            {
                EnsureInitialized();
                var requestedUtc = requestStartedUtc == DateTime.MinValue ? DateTime.UtcNow : requestStartedUtc.ToUniversalTime();
                var existing = _database.TrackedRadarrMovies.FirstOrDefault(x => x.RadarrMovieId == movieId);
                if (existing == null)
                {
                    existing = new SmdTrackedRadarrMovie { RadarrMovieId = movieId };
                    _database.TrackedRadarrMovies.Add(existing);
                }

                // A successful POST /movie is a new, explicit SMD request. Reusing the
                // movie ID must therefore start a fresh tracking epoch; otherwise old
                // RequestedUtc, history IDs, terminal flags and queue state hide the new
                // MoviesSearch command and leave this title stuck in its previous phase.
                existing.ImdbId = imdbId;
                existing.TmdbId = tmdbId;
                existing.Title = title;
                existing.Year = year;
                existing.RequestedUtc = requestedUtc;
                existing.LastProcessedHistoryId = 0;
                existing.LastQueueState = null;
                existing.DownloadStartedNotified = false;
                existing.HasGrabbed = false;
                existing.FailedDownloadCount = 0;
                existing.SearchNotFoundReported = false;
                existing.IsCompleted = false;
                existing.LastObservedUtc = DateTime.UtcNow;
                existing.SearchCommandSeen = false;
                existing.SearchCommandStatus = null;
                existing.SearchCommandEndedUtc = null;
                existing.SearchCommandException = null;
                existing.SearchCommandResult = null;
                existing.QueueEmptySinceUtc = null;
                if (!string.IsNullOrWhiteSpace(posterUrl)) existing.PosterUrl = posterUrl;
                existing.OriginCaptureAttempted = originCaptureAttempted;
                existing.OriginDeviceId = origin == null ? null : origin.DeviceId;
                existing.OriginClient = origin == null ? null : origin.Client;
                existing.OriginDeviceName = origin == null ? null : origin.DeviceName;

                _database.TrackedRadarrMovies = _database.TrackedRadarrMovies
                    .OrderByDescending(x => x.RequestedUtc).Take(250).ToList();
                var record = CreateRecord(title, "Film hinzugefügt", "info", "Radarr", null, existing.PosterUrl);
                CopyOrigin(record, existing);
                AddNotificationLocked(record);
                SaveLocked();
                return record;
            }
        }

        public static SmdNotificationRecord RegisterSonarrRequest(int seriesId, string tvdbId,
            string title, int? year, DateTime requestStartedUtc, SmdNotificationOrigin origin, string posterUrl)
        {
            if (seriesId <= 0) throw new ArgumentOutOfRangeException(nameof(seriesId));
            lock (Sync)
            {
                EnsureInitialized();
                var normalizedDuplicates = NormalizeDuplicateSonarrTrackingLocked();

                var matching = _database.TrackedSonarrSeries
                    .Where(x => x != null && IsSameSonarrSeries(x, seriesId, tvdbId, title, year))
                    .ToList();
                // A matching Sonarr ID takes precedence, including a completed record:
                // a deliberate re-request must reset that exact entry instead of
                // leaving a second card beside the previous result.
                var tracked = matching.Where(x => x.SonarrSeriesId == seriesId)
                    .OrderByDescending(x => x.RequestedUtc).FirstOrDefault();
                if (tracked == null)
                {
                    tracked = matching.OrderByDescending(x => x.RequestedUtc)
                        .ThenBy(x => x.IsCompleted ? 1 : 0)
                        .ThenByDescending(x => x.LastObservedUtc).FirstOrDefault();
                }

                var sameActiveRequest = tracked != null && !tracked.IsCompleted && tracked.SonarrSeriesId == seriesId;
                if (tracked == null)
                {
                    tracked = new SmdTrackedSonarrSeries();
                    tracked.NotificationId = Guid.NewGuid().ToString("N");
                    _database.TrackedSonarrSeries.Add(tracked);
                }

                // Remove every other tracking row and its linked history card for this
                // same series. Different Sonarr IDs may be created after removing and
                // re-adding a series; they must never coexist as competing status tiles.
                var duplicateIds = new HashSet<string>(matching.Where(x => !ReferenceEquals(x, tracked))
                    .Select(x => x.NotificationId).Where(x => !string.IsNullOrWhiteSpace(x)),
                    StringComparer.OrdinalIgnoreCase);
                if (matching.Count > 1)
                {
                    _database.TrackedSonarrSeries.RemoveAll(x => x != null &&
                        matching.Any(m => !ReferenceEquals(m, tracked) && ReferenceEquals(m, x)));
                    _database.Notifications.RemoveAll(x => x != null && duplicateIds.Contains(x.Id));
                }

                if (string.IsNullOrWhiteSpace(tracked.NotificationId))
                    tracked.NotificationId = Guid.NewGuid().ToString("N");
                var requestUtc = requestStartedUtc == DateTime.MinValue ? DateTime.UtcNow : requestStartedUtc;
                var cleanPoster = string.IsNullOrWhiteSpace(posterUrl) ? null : posterUrl.Trim();
                if (sameActiveRequest)
                {
                    if (!string.IsNullOrWhiteSpace(cleanPoster) && !string.Equals(tracked.PosterUrl, cleanPoster, StringComparison.Ordinal))
                    {
                        tracked.PosterUrl = cleanPoster;
                        tracked.LastObservedUtc = DateTime.UtcNow;
                        var activeRecord = _database.Notifications.FirstOrDefault(x =>
                            string.Equals(x.Id, tracked.NotificationId, StringComparison.OrdinalIgnoreCase));
                        if (activeRecord != null) activeRecord.PosterUrl = cleanPoster;
                        SaveLocked();
                    }
                    var activeExistingRecord = _database.Notifications.FirstOrDefault(x =>
                        string.Equals(x.Id, tracked.NotificationId, StringComparison.OrdinalIgnoreCase));
                    if (activeExistingRecord != null)
                    {
                        if (normalizedDuplicates) SaveLocked();
                        return Clone(activeExistingRecord);
                    }
                }
                else
                {
                    tracked.SonarrSeriesId = seriesId;
                    tracked.TvdbId = string.IsNullOrWhiteSpace(tvdbId) ? tracked.TvdbId : tvdbId.Trim();
                    tracked.Title = string.IsNullOrWhiteSpace(title) ? tracked.Title : title.Trim();
                    tracked.Year = year ?? tracked.Year;
                    tracked.RequestedUtc = requestUtc;
                    tracked.LastObservedUtc = DateTime.UtcNow;
                    tracked.TargetEpisodeIds = new List<int>();
                    tracked.TargetEpisodesCaptured = false;
                    tracked.SearchCommandSeen = false;
                    tracked.SearchCommandStatus = null;
                    tracked.SearchCommandEndedUtc = null;
                    tracked.SearchCommandException = null;
                    tracked.QueueEmptySinceUtc = null;
                    tracked.IsCompleted = false;
                    if (!string.IsNullOrWhiteSpace(cleanPoster)) tracked.PosterUrl = cleanPoster;
                    tracked.OriginDeviceId = origin == null ? null : origin.DeviceId;
                    tracked.OriginClient = origin == null ? null : origin.Client;
                    tracked.OriginDeviceName = origin == null ? null : origin.DeviceName;
                    tracked.OriginCaptureAttempted = true;
                }

                var record = _database.Notifications.FirstOrDefault(x =>
                    string.Equals(x.Id, tracked.NotificationId, StringComparison.OrdinalIgnoreCase));
                if (record == null)
                {
                    record = CreateRecord(tracked.Title, "An Sonarr übergeben", "info", "Sonarr", null, tracked.PosterUrl);
                    record.Id = tracked.NotificationId;
                    AddNotificationLocked(record);
                }
                else if (!sameActiveRequest)
                {
                    record.Title = tracked.Title;
                    record.Message = "An Sonarr übergeben";
                    record.Status = "info";
                    record.Source = "Sonarr";
                    record.CreatedUtc = requestUtc;
                    if (!string.IsNullOrWhiteSpace(tracked.PosterUrl)) record.PosterUrl = tracked.PosterUrl;
                }
                CopyOrigin(record, tracked);
                _database.TrackedSonarrSeries = _database.TrackedSonarrSeries
                    .OrderByDescending(x => x.RequestedUtc).Take(250).ToList();
                NormalizeSonarrFailureNotificationsLocked();
                _database.Notifications = _database.Notifications
                    .OrderByDescending(x => x.CreatedUtc).Take(MaxNotifications).ToList();
                SaveLocked();
                return Clone(record);
            }
        }

        public static List<SmdTrackedSonarrSeries> GetActiveSonarrSeries()
        {
            lock (Sync)
            {
                EnsureInitialized();
                var cutoff = DateTime.UtcNow.AddDays(-30);
                return _database.TrackedSonarrSeries
                    .Where(x => !x.IsCompleted && x.RequestedUtc >= cutoff)
                    .Select(Clone)
                    .ToList();
            }
        }

        public static bool CaptureSonarrTargetEpisodes(int seriesId, List<int> episodeIds)
        {
            lock (Sync)
            {
                EnsureInitialized();
                var tracked = _database.TrackedSonarrSeries.FirstOrDefault(x => x.SonarrSeriesId == seriesId);
                if (tracked == null || tracked.IsCompleted || tracked.TargetEpisodesCaptured) return false;
                tracked.TargetEpisodeIds = (episodeIds ?? new List<int>()).Where(x => x > 0).Distinct().ToList();
                tracked.TargetEpisodesCaptured = true;
                tracked.LastObservedUtc = DateTime.UtcNow;
                SaveLocked();
                return true;
            }
        }

        public static void UpdateSonarrCommand(int seriesId, string status, DateTime? endedUtc, string exception)
        {
            lock (Sync)
            {
                EnsureInitialized();
                var tracked = _database.TrackedSonarrSeries.FirstOrDefault(x => x.SonarrSeriesId == seriesId);
                if (tracked == null || tracked.IsCompleted) return;
                var changed = !tracked.SearchCommandSeen ||
                    !string.Equals(tracked.SearchCommandStatus, status, StringComparison.OrdinalIgnoreCase) ||
                    (endedUtc.HasValue && tracked.SearchCommandEndedUtc != endedUtc) ||
                    (!string.IsNullOrWhiteSpace(exception) &&
                     !string.Equals(tracked.SearchCommandException, exception, StringComparison.Ordinal));
                if (!changed) return;
                tracked.SearchCommandSeen = true;
                tracked.SearchCommandStatus = status;
                if (endedUtc.HasValue) tracked.SearchCommandEndedUtc = endedUtc;
                if (!string.IsNullOrWhiteSpace(exception)) tracked.SearchCommandException = exception;
                tracked.LastObservedUtc = DateTime.UtcNow;
                SaveLocked();
            }
        }

        public static void UpdateSonarrQueueEmptySince(int seriesId, DateTime? emptySinceUtc)
        {
            lock (Sync)
            {
                EnsureInitialized();
                var tracked = _database.TrackedSonarrSeries.FirstOrDefault(x => x.SonarrSeriesId == seriesId);
                if (tracked == null || tracked.IsCompleted) return;
                if (tracked.QueueEmptySinceUtc == emptySinceUtc) return;
                tracked.QueueEmptySinceUtc = emptySinceUtc;
                tracked.LastObservedUtc = DateTime.UtcNow;
                SaveLocked();
            }
        }

        public static SmdNotificationRecord CompleteSonarrSeriesUnavailable(int seriesId, string message, out bool changed)
        {
            changed = false;
            lock (Sync)
            {
                EnsureInitialized();
                var tracked = _database.TrackedSonarrSeries.FirstOrDefault(x => x.SonarrSeriesId == seriesId);
                if (tracked == null) return null;
                var record = _database.Notifications.FirstOrDefault(x =>
                    string.Equals(x.Id, tracked.NotificationId, StringComparison.OrdinalIgnoreCase));
                if (record == null)
                {
                    record = CreateRecord(tracked.Title, message, "warning", "Sonarr", null, tracked.PosterUrl);
                    record.Id = tracked.NotificationId;
                    CopyOrigin(record, tracked);
                    AddNotificationLocked(record);
                    changed = true;
                }
                else if (!string.Equals(record.Message, message, StringComparison.Ordinal) ||
                         !string.Equals(record.Status, "warning", StringComparison.OrdinalIgnoreCase))
                {
                    record.Message = message;
                    record.Status = "warning";
                    record.Source = "Sonarr";
                    if (!string.IsNullOrWhiteSpace(tracked.PosterUrl)) record.PosterUrl = tracked.PosterUrl;
                    record.CreatedUtc = DateTime.UtcNow;
                    changed = true;
                }
                if (!tracked.IsCompleted)
                {
                    tracked.IsCompleted = true;
                    tracked.LastObservedUtc = DateTime.UtcNow;
                    changed = true;
                }
                if (changed) SaveLocked();
                return changed ? Clone(record) : null;
            }
        }

        public static bool UpdateSonarrPosterForTvdb(string tvdbId, string posterUrl)
        {
            if (string.IsNullOrWhiteSpace(tvdbId) || string.IsNullOrWhiteSpace(posterUrl)) return false;
            var changed = false;
            lock (Sync)
            {
                // Channel items may be delivered to UserDataSaved from an older Emby
                // cache without the custom poster provider ID. A later fresh discovery
                // page can safely backfill the image using the stable TVDB identifier.
                if (string.IsNullOrWhiteSpace(_filePath)) return false;
                var matching = _database.TrackedSonarrSeries.Where(x => x != null &&
                    string.Equals((x.TvdbId ?? string.Empty).Trim(), tvdbId.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
                foreach (var tracked in matching)
                {
                    if (string.Equals(tracked.PosterUrl, posterUrl, StringComparison.Ordinal)) continue;
                    tracked.PosterUrl = posterUrl.Trim();
                    tracked.LastObservedUtc = DateTime.UtcNow;
                    var record = _database.Notifications.FirstOrDefault(x =>
                        string.Equals(x.Id, tracked.NotificationId, StringComparison.OrdinalIgnoreCase));
                    if (record != null)
                    {
                        // Keep the original event timestamp/order; the channel item
                        // carries the changed poster URL into its cache key separately.
                        record.PosterUrl = posterUrl.Trim();
                    }
                    changed = true;
                }
                if (changed) SaveLocked();
            }
            return changed;
        }

        public static SmdNotificationRecord UpdateSonarrNotification(int seriesId, string message,
            string status, bool completed, out bool changed)
        {
            changed = false;
            lock (Sync)
            {
                EnsureInitialized();
                var tracked = _database.TrackedSonarrSeries.FirstOrDefault(x => x.SonarrSeriesId == seriesId);
                if (tracked == null) return null;
                var record = _database.Notifications.FirstOrDefault(x =>
                    string.Equals(x.Id, tracked.NotificationId, StringComparison.OrdinalIgnoreCase));
                if (record == null)
                {
                    record = CreateRecord(tracked.Title, message, status, "Sonarr", null, tracked.PosterUrl);
                    record.Id = tracked.NotificationId;
                    CopyOrigin(record, tracked);
                    AddNotificationLocked(record);
                    changed = true;
                }
                else if (!string.Equals(record.Message, message, StringComparison.Ordinal) ||
                         !string.Equals(record.Status, status, StringComparison.OrdinalIgnoreCase) ||
                         (!string.IsNullOrWhiteSpace(tracked.PosterUrl) &&
                          !string.Equals(record.PosterUrl, tracked.PosterUrl, StringComparison.Ordinal)))
                {
                    record.Message = message;
                    record.Status = status;
                    record.Source = "Sonarr";
                    if (!string.IsNullOrWhiteSpace(tracked.PosterUrl)) record.PosterUrl = tracked.PosterUrl;
                    record.CreatedUtc = DateTime.UtcNow;
                    changed = true;
                    _database.Notifications = _database.Notifications
                        .OrderByDescending(x => x.CreatedUtc).Take(MaxNotifications).ToList();
                }
                if (completed && !tracked.IsCompleted)
                {
                    tracked.IsCompleted = true;
                    tracked.LastObservedUtc = DateTime.UtcNow;
                    changed = true;
                }
                if (changed) SaveLocked();
                return changed ? Clone(record) : null;
            }
        }

        public static SmdNotificationRecord RegisterLidarrRequest(int artistId, string musicBrainzId,
            string title, DateTime requestStartedUtc, SmdNotificationOrigin origin, string posterUrl)
        {
            if (artistId <= 0) throw new ArgumentOutOfRangeException(nameof(artistId));
            lock (Sync)
            {
                EnsureInitialized();
                var tracked = _database.TrackedLidarrArtists.FirstOrDefault(x => x != null &&
                    (x.LidarrArtistId == artistId || (!string.IsNullOrWhiteSpace(musicBrainzId) &&
                     string.Equals(x.MusicBrainzId, musicBrainzId, StringComparison.OrdinalIgnoreCase))));
                if (tracked == null)
                {
                    tracked = new SmdTrackedLidarrArtist();
                    _database.TrackedLidarrArtists.Add(tracked);
                }
                tracked.LidarrArtistId = artistId;
                tracked.MusicBrainzId = string.IsNullOrWhiteSpace(musicBrainzId) ? tracked.MusicBrainzId : musicBrainzId.Trim();
                tracked.Title = string.IsNullOrWhiteSpace(title) ? tracked.Title : title.Trim();
                tracked.RequestedUtc = requestStartedUtc == DateTime.MinValue ? DateTime.UtcNow : requestStartedUtc.ToUniversalTime();
                tracked.NotificationId = Guid.NewGuid().ToString("N");
                tracked.DownloadStartedNotified = false;
                tracked.IsCompleted = false;
                tracked.QueueEmptySinceUtc = null;
                tracked.LastObservedUtc = DateTime.UtcNow;
                if (!string.IsNullOrWhiteSpace(posterUrl)) tracked.PosterUrl = posterUrl.Trim();
                tracked.OriginCaptureAttempted = true;
                tracked.OriginDeviceId = origin == null ? null : origin.DeviceId;
                tracked.OriginClient = origin == null ? null : origin.Client;
                tracked.OriginDeviceName = origin == null ? null : origin.DeviceName;

                var record = CreateRecord(tracked.Title, "Künstler hinzugefügt", "info", "Lidarr", null, tracked.PosterUrl);
                CopyOrigin(record, tracked);
                AddNotificationLocked(record);
                _database.TrackedLidarrArtists = _database.TrackedLidarrArtists
                    .OrderByDescending(x => x.RequestedUtc).Take(250).ToList();
                SaveLocked();
                return Clone(record);
            }
        }

        public static List<SmdTrackedLidarrArtist> GetActiveLidarrArtists()
        {
            lock (Sync)
            {
                EnsureInitialized();
                var cutoff = DateTime.UtcNow.AddDays(-30);
                return _database.TrackedLidarrArtists
                    .Where(x => x != null && !x.IsCompleted && x.RequestedUtc >= cutoff)
                    .Select(Clone).ToList();
            }
        }

        public static void UpdateLidarrQueueEmptySince(int artistId, DateTime? emptySinceUtc)
        {
            lock (Sync)
            {
                EnsureInitialized();
                var tracked = _database.TrackedLidarrArtists.FirstOrDefault(x => x != null && x.LidarrArtistId == artistId);
                if (tracked == null || tracked.IsCompleted || tracked.QueueEmptySinceUtc == emptySinceUtc) return;
                tracked.QueueEmptySinceUtc = emptySinceUtc;
                tracked.LastObservedUtc = DateTime.UtcNow;
                SaveLocked();
            }
        }

        public static SmdNotificationRecord MarkLidarrDownloadStarted(int artistId)
        {
            lock (Sync)
            {
                EnsureInitialized();
                var tracked = _database.TrackedLidarrArtists.FirstOrDefault(x => x != null && x.LidarrArtistId == artistId);
                if (tracked == null || tracked.IsCompleted || tracked.DownloadStartedNotified) return null;
                tracked.DownloadStartedNotified = true;
                tracked.QueueEmptySinceUtc = null;
                tracked.LastObservedUtc = DateTime.UtcNow;
                var record = CreateRecord(tracked.Title, "Download läuft", "progress", "Lidarr", null, tracked.PosterUrl);
                CopyOrigin(record, tracked);
                AddNotificationLocked(record);
                SaveLocked();
                return Clone(record);
            }
        }

        public static SmdNotificationRecord MarkLidarrCompleted(int artistId)
        {
            lock (Sync)
            {
                EnsureInitialized();
                var tracked = _database.TrackedLidarrArtists.FirstOrDefault(x => x != null && x.LidarrArtistId == artistId);
                if (tracked == null || tracked.IsCompleted) return null;
                tracked.IsCompleted = true;
                tracked.QueueEmptySinceUtc = null;
                tracked.LastObservedUtc = DateTime.UtcNow;
                var record = CreateRecord(tracked.Title, "Download abgeschlossen", "success", "Lidarr", null, tracked.PosterUrl);
                CopyOrigin(record, tracked);
                AddNotificationLocked(record);
                SaveLocked();
                return Clone(record);
            }
        }

        public static SmdNotificationRecord AddLocalNotification(string title, string message, string status, string source)
        {
            return AddLocalNotification(title, message, status, source, null);
        }

        public static SmdNotificationRecord AddLocalNotification(string title, string message, string status,
            string source, SmdNotificationOrigin origin)
        {
            return AddLocalNotification(title, message, status, source, origin, null);
        }

        public static SmdNotificationRecord AddLocalNotification(string title, string message, string status,
            string source, SmdNotificationOrigin origin, string posterUrl)
        {
            lock (Sync)
            {
                EnsureInitialized();
                // A repeated favorite-save event must not create a stack of identical
                // Sonarr handoff failures for the same title. Update the existing row.
                var existingFailure = IsSonarrHandoffFailure(source, status, message)
                    ? _database.Notifications.FirstOrDefault(x => IsSonarrHandoffFailure(x) &&
                        SameNotificationTitle(x.Title, title))
                    : null;
                if (existingFailure != null)
                {
                    existingFailure.Message = message;
                    existingFailure.Status = status;
                    existingFailure.Source = source;
                    existingFailure.CreatedUtc = DateTime.UtcNow;
                    if (!string.IsNullOrWhiteSpace(posterUrl)) existingFailure.PosterUrl = posterUrl;
                    if (origin != null)
                    {
                        existingFailure.OriginDeviceId = origin.DeviceId;
                        existingFailure.OriginClient = origin.Client;
                        existingFailure.OriginDeviceName = origin.DeviceName;
                    }
                    SaveLocked();
                    return Clone(existingFailure);
                }

                var record = CreateRecord(title, message, status, source, null, posterUrl);
                if (origin != null)
                {
                    record.OriginDeviceId = origin.DeviceId;
                    record.OriginClient = origin.Client;
                    record.OriginDeviceName = origin.DeviceName;
                }
                AddNotificationLocked(record);
                SaveLocked();
                return record;
            }
        }

        public static List<SmdNotificationRecord> GetRecentNotifications()
        {
            lock (Sync)
            {
                EnsureInitialized();
                return _database.Notifications
                    .OrderByDescending(x => x.CreatedUtc)
                    .Take(MaxNotifications)
                    .Select(Clone)
                    .ToList();
            }
        }

        public static List<SmdTrackedRadarrMovie> GetActiveRadarrMovies()
        {
            lock (Sync)
            {
                EnsureInitialized();
                var cutoff = DateTime.UtcNow.AddDays(-30);
                return _database.TrackedRadarrMovies
                    .Where(x => !x.IsCompleted && x.RequestedUtc >= cutoff)
                    .Select(Clone)
                    .ToList();
            }
        }

        public static void UpdateRadarrSearchCommand(int movieId, string status, string result, DateTime? endedUtc, string exception)
        {
            lock (Sync)
            {
                EnsureInitialized();
                var tracked = _database.TrackedRadarrMovies.FirstOrDefault(x => x.RadarrMovieId == movieId);
                if (tracked == null || tracked.IsCompleted) return;
                tracked.SearchCommandSeen = true;
                if (!string.IsNullOrWhiteSpace(status)) tracked.SearchCommandStatus = status.Trim();
                if (!string.IsNullOrWhiteSpace(result)) tracked.SearchCommandResult = result.Trim();
                if (endedUtc.HasValue) tracked.SearchCommandEndedUtc = endedUtc;
                if (!string.IsNullOrWhiteSpace(exception)) tracked.SearchCommandException = exception.Trim();
                tracked.LastObservedUtc = DateTime.UtcNow;
                SaveLocked();
            }
        }

        public static SmdNotificationRecord CompleteRadarrFromLiveInventory(int movieId, string detail)
        {
            lock (Sync)
            {
                EnsureInitialized();
                var tracked = _database.TrackedRadarrMovies.FirstOrDefault(x => x.RadarrMovieId == movieId);
                if (tracked == null || tracked.IsCompleted) return null;
                tracked.IsCompleted = true;
                tracked.LastObservedUtc = DateTime.UtcNow;
                var record = CreateRecord(tracked.Title, "Download importiert", "success", "Radarr",
                    FirstNonEmpty(detail, "Radarr meldet eine vorhandene Filmdatei."), tracked.PosterUrl);
                CopyOrigin(record, tracked);
                AddNotificationLocked(record);
                SaveLocked();
                return record;
            }
        }

        public static SmdNotificationRecord MarkRadarrSearchUnverified(int movieId, string detail)
        {
            lock (Sync)
            {
                EnsureInitialized();
                var tracked = _database.TrackedRadarrMovies.FirstOrDefault(x => x.RadarrMovieId == movieId);
                if (tracked == null || tracked.IsCompleted || tracked.HasGrabbed)
                    return null;
                tracked.IsCompleted = true;
                tracked.SearchNotFoundReported = false;
                tracked.LastObservedUtc = DateTime.UtcNow;
                var record = CreateRecord(tracked.Title, "Radarr-Suchstatus nicht nachweisbar", "warning", "Radarr",
                    FirstNonEmpty(detail, "Radarr hat keinen zuordenbaren Suchbefehl und keine Folgeaktivität geliefert."), tracked.PosterUrl);
                CopyOrigin(record, tracked);
                AddNotificationLocked(record);
                SaveLocked();
                return record;
            }
        }

        public static void UpdateRadarrQueueEmptySince(int movieId, DateTime? emptySinceUtc)
        {
            lock (Sync)
            {
                EnsureInitialized();
                var tracked = _database.TrackedRadarrMovies.FirstOrDefault(x => x.RadarrMovieId == movieId);
                if (tracked == null || tracked.IsCompleted || tracked.QueueEmptySinceUtc == emptySinceUtc) return;
                tracked.QueueEmptySinceUtc = emptySinceUtc;
                tracked.LastObservedUtc = DateTime.UtcNow;
                SaveLocked();
            }
        }

        public static SmdNotificationRecord CompleteRadarrWithoutImport(int movieId, bool failed,
            bool importBlocked, bool paused, string detail)
        {
            lock (Sync)
            {
                EnsureInitialized();
                var tracked = _database.TrackedRadarrMovies.FirstOrDefault(x => x.RadarrMovieId == movieId);
                if (tracked == null || tracked.IsCompleted) return null;
                tracked.IsCompleted = true;
                tracked.LastObservedUtc = DateTime.UtcNow;
                var message = failed ? "Download fehlgeschlagen" :
                    importBlocked ? "Import blockiert" :
                    paused ? "Download pausiert" : "Download beendet – Import nicht bestätigt";
                var status = failed ? "danger" : "warning";
                var record = CreateRecord(tracked.Title, message, status, "Radarr",
                    FirstNonEmpty(detail, "Der Downloadvorgang ist beendet, Radarr bestätigt aber keine importierte Filmdatei."),
                    tracked.PosterUrl);
                CopyOrigin(record, tracked);
                AddNotificationLocked(record);
                SaveLocked();
                return Clone(record);
            }
        }

        public static SmdNotificationRecord ApplyHistoryEvent(int movieId, RadarrHistoryRecord history,
            out bool accepted)
        {
            accepted = false;
            if (history == null || history.Id <= 0) return null;

            lock (Sync)
            {
                EnsureInitialized();
                var tracked = _database.TrackedRadarrMovies.FirstOrDefault(x => x.RadarrMovieId == movieId);
                if (tracked == null || history.Id <= tracked.LastProcessedHistoryId) return null;
                if (history.MovieId > 0 && history.MovieId != movieId) return null;

                tracked.LastProcessedHistoryId = history.Id;
                // Without a parseable event timestamp we cannot safely attribute a
                // historical row to this request epoch. Advance the ID to avoid replay,
                // but do not let an old/undated import complete a new SMD request.
                if (history.Date == DateTime.MinValue || history.Date < tracked.RequestedUtc.AddSeconds(-30))
                {
                    tracked.LastObservedUtc = DateTime.UtcNow;
                    SaveLocked();
                    return null;
                }
                tracked.LastObservedUtc = DateTime.UtcNow;
                var type = (history.EventType ?? string.Empty).Trim();
                SmdNotificationRecord record = null;

                if (string.Equals(type, "grabbed", StringComparison.OrdinalIgnoreCase))
                {
                    tracked.HasGrabbed = true;
                    tracked.QueueEmptySinceUtc = null;
                    var isRetry = tracked.FailedDownloadCount > 0;
                    var detail = FirstNonEmpty(history.SourceTitle, GetData(history, "sourceTitle"));
                    record = CreateRecord(tracked.Title,
                        isRetry ? "Neuer Downloadversuch" : "Release gefunden",
                        isRetry ? "warning" : "progress", "Radarr", detail, tracked.PosterUrl);
                }
                else if (string.Equals(type, "downloadFolderImported", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(type, "movieFileImported", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(type, "downloadImported", StringComparison.OrdinalIgnoreCase))
                {
                    tracked.IsCompleted = true;
                    tracked.QueueEmptySinceUtc = null;
                    record = CreateRecord(tracked.Title, "Download importiert", "success", "Radarr",
                        FirstNonEmpty(history.SourceTitle, GetData(history, "importedPath")), tracked.PosterUrl);
                }
                else if (string.Equals(type, "downloadFailed", StringComparison.OrdinalIgnoreCase))
                {
                    tracked.HasGrabbed = true;
                    tracked.FailedDownloadCount++;
                    tracked.DownloadStartedNotified = false;
                    tracked.LastQueueState = null;
                    tracked.QueueEmptySinceUtc = null;
                    record = CreateRecord(tracked.Title, "Download fehlgeschlagen", "danger",
                        "Radarr", FirstNonEmpty(GetData(history, "message"), GetData(history, "reason"), history.SourceTitle), tracked.PosterUrl);
                }
                else if (string.Equals(type, "downloadIgnored", StringComparison.OrdinalIgnoreCase))
                {
                    // Ignored releases are common (for example an upgrade or duplicate).
                    // They are intentionally not shown as user-facing SMD alerts.
                }

                if (record != null)
                {
                    CopyOrigin(record, tracked);
                    AddNotificationLocked(record);
                    accepted = true;
                }
                SaveLocked();
                return record;
            }
        }

        public static SmdNotificationRecord ApplyQueueState(int movieId, RadarrQueueRecord queue)
        {
            if (queue == null) return null;
            lock (Sync)
            {
                EnsureInitialized();
                var tracked = _database.TrackedRadarrMovies.FirstOrDefault(x => x.RadarrMovieId == movieId);
                if (tracked == null || tracked.IsCompleted) return null;
                tracked.LastObservedUtc = DateTime.UtcNow;
                tracked.QueueEmptySinceUtc = null;

                var state = FirstNonEmpty(queue.TrackedDownloadState, queue.Status);
                if (string.IsNullOrWhiteSpace(state)) return null;
                state = state.Trim();
                if (string.Equals(state, tracked.LastQueueState, StringComparison.OrdinalIgnoreCase)) return null;

                string message;
                string status;
                var normalized = state.Replace("_", string.Empty).Replace(" ", string.Empty).ToLowerInvariant();
                switch (normalized)
                {
                    case "downloading":
                        message = "Downloads laufen";
                        status = "progress";
                        tracked.DownloadStartedNotified = true;
                        break;
                    case "queued":
                    case "delay":
                        message = "Download wartet";
                        status = "progress";
                        break;
                    case "paused":
                        message = "Download pausiert";
                        status = "warning";
                        break;
                    case "importpending":
                        message = "Import wartet";
                        status = "progress";
                        break;
                    case "importing":
                        message = "Import läuft";
                        status = "progress";
                        break;
                    case "importblocked":
                        message = "Import blockiert";
                        status = "warning";
                        break;
                    default:
                        // Unknown/aggregate queue states must not overwrite the last
                        // meaningful phase; that would hide a later missing-import result.
                        return null;
                }

                tracked.LastQueueState = state;
                tracked.HasGrabbed = true;
                tracked.QueueEmptySinceUtc = null;
                var detail = FirstNonEmpty(queue.ErrorMessage,
                    queue.StatusMessages == null ? null : queue.StatusMessages
                        .Where(x => x != null && x.Messages != null)
                        .SelectMany(x => x.Messages).FirstOrDefault(),
                    queue.Title);
                var record = CreateRecord(tracked.Title, message, status, "Radarr", detail, tracked.PosterUrl);
                CopyOrigin(record, tracked);
                AddNotificationLocked(record);
                SaveLocked();
                return Clone(record);
            }
        }

        public static SmdNotificationRecord MarkRadarrSearchFailed(int movieId, string detail)
        {
            lock (Sync)
            {
                EnsureInitialized();
                var tracked = _database.TrackedRadarrMovies.FirstOrDefault(x => x.RadarrMovieId == movieId);
                if (tracked == null || tracked.IsCompleted || tracked.HasGrabbed) return null;
                tracked.IsCompleted = true;
                tracked.LastObservedUtc = DateTime.UtcNow;
                var record = CreateRecord(tracked.Title, "Radarr-Suche fehlgeschlagen", "danger", "Radarr",
                    FirstNonEmpty(detail, "Radarr meldet einen fehlgeschlagenen Suchbefehl."), tracked.PosterUrl);
                CopyOrigin(record, tracked);
                AddNotificationLocked(record);
                SaveLocked();
                return record;
            }
        }

        public static SmdNotificationRecord MarkSearchWithoutRelease(int movieId, string detail)
        {
            lock (Sync)
            {
                EnsureInitialized();
                var tracked = _database.TrackedRadarrMovies.FirstOrDefault(x => x.RadarrMovieId == movieId);
                if (tracked == null || tracked.IsCompleted || tracked.SearchNotFoundReported || tracked.HasGrabbed)
                    return null;

                tracked.SearchNotFoundReported = true;
                tracked.IsCompleted = true;
                tracked.LastObservedUtc = DateTime.UtcNow;
                var record = CreateRecord(tracked.Title, "Kein passender Release gefunden", "warning", "Radarr", detail, tracked.PosterUrl);
                CopyOrigin(record, tracked);
                AddNotificationLocked(record);
                SaveLocked();
                return record;
            }
        }

        private static bool NormalizeDuplicateSonarrTrackingLocked()
        {
            if (_database.TrackedSonarrSeries == null)
            {
                _database.TrackedSonarrSeries = new List<SmdTrackedSonarrSeries>();
                return true;
            }

            var changed = _database.TrackedSonarrSeries.RemoveAll(x => x == null) > 0;
            if (_database.TrackedSonarrSeries.Count < 2) return changed;

            var remaining = _database.TrackedSonarrSeries.ToList();
            var processed = new HashSet<SmdTrackedSonarrSeries>();
            foreach (var seed in remaining)
            {
                if (processed.Contains(seed)) continue;
                var group = remaining.Where(x => IsSameSonarrSeries(x, seed)).ToList();
                foreach (var item in group) processed.Add(item);
                if (group.Count <= 1) continue;

                var canonical = group
                    .OrderByDescending(x => x.RequestedUtc)
                    .ThenBy(x => x.IsCompleted ? 1 : 0)
                    .ThenByDescending(x => x.LastObservedUtc)
                    .First();
                var duplicateNotificationIds = new HashSet<string>(group
                    .Where(x => !ReferenceEquals(x, canonical))
                    .Select(x => x.NotificationId)
                    .Where(x => !string.IsNullOrWhiteSpace(x)), StringComparer.OrdinalIgnoreCase);
                _database.TrackedSonarrSeries.RemoveAll(x => x != null &&
                    group.Any(g => !ReferenceEquals(g, canonical) && ReferenceEquals(g, x)));
                if (duplicateNotificationIds.Count > 0)
                    _database.Notifications.RemoveAll(x => x != null && duplicateNotificationIds.Contains(x.Id));

                var canonicalRecord = _database.Notifications.FirstOrDefault(x =>
                    string.Equals(x.Id, canonical.NotificationId, StringComparison.OrdinalIgnoreCase));
                if (canonicalRecord == null && !canonical.IsCompleted)
                {
                    if (string.IsNullOrWhiteSpace(canonical.NotificationId))
                        canonical.NotificationId = Guid.NewGuid().ToString("N");
                    canonicalRecord = CreateRecord(canonical.Title, "An Sonarr übergeben", "info", "Sonarr", null, canonical.PosterUrl);
                    canonicalRecord.Id = canonical.NotificationId;
                    CopyOrigin(canonicalRecord, canonical);
                    AddNotificationLocked(canonicalRecord);
                }
                changed = true;
            }

            if (changed)
            {
                _database.TrackedSonarrSeries = _database.TrackedSonarrSeries
                    .OrderByDescending(x => x.RequestedUtc).Take(250).ToList();
                _database.Notifications = _database.Notifications
                    .OrderByDescending(x => x.CreatedUtc).Take(MaxNotifications).ToList();
            }
            return changed;
        }

        private static bool NormalizeSonarrFailureNotificationsLocked()
        {
            if (_database.Notifications == null) _database.Notifications = new List<SmdNotificationRecord>();
            if (_database.TrackedSonarrSeries == null) _database.TrackedSonarrSeries = new List<SmdTrackedSonarrSeries>();

            var failures = _database.Notifications.Where(IsSonarrHandoffFailure).ToList();
            if (failures.Count == 0) return false;
            var removeIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // If the same series was successfully handed to Sonarr later, its older
            // orphaned "handoff failed" card is obsolete and must not compete with
            // the live/final tracked status card.
            foreach (var failure in failures)
            {
                var supersededBySuccessfulRequest = _database.TrackedSonarrSeries.Any(tracked =>
                    tracked != null && SameNotificationTitle(tracked.Title, failure.Title) &&
                    tracked.RequestedUtc >= failure.CreatedUtc);
                if (supersededBySuccessfulRequest && !string.IsNullOrWhiteSpace(failure.Id))
                    removeIds.Add(failure.Id);
            }

            // Keep just the newest failure card for each exact title when no later
            // successful Sonarr request supersedes it. Old duplicates otherwise fill
            // the small notification history and create misleading duplicate covers.
            foreach (var group in failures.Where(x => string.IsNullOrWhiteSpace(x.Id) || !removeIds.Contains(x.Id))
                .GroupBy(x => NormalizeNotificationTitle(x.Title), StringComparer.OrdinalIgnoreCase))
            {
                foreach (var duplicate in group.OrderByDescending(x => x.CreatedUtc).Skip(1))
                {
                    if (!string.IsNullOrWhiteSpace(duplicate.Id)) removeIds.Add(duplicate.Id);
                }
            }

            if (removeIds.Count == 0) return false;
            _database.Notifications.RemoveAll(x => x != null && !string.IsNullOrWhiteSpace(x.Id) && removeIds.Contains(x.Id));
            return true;
        }

        private static bool IsSonarrHandoffFailure(SmdNotificationRecord record)
        {
            return record != null && IsSonarrHandoffFailure(record.Source, record.Status, record.Message);
        }

        private static bool IsSonarrHandoffFailure(string source, string status, string message)
        {
            return string.Equals(source, "Sonarr", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(status, "danger", StringComparison.OrdinalIgnoreCase) &&
                (message ?? string.Empty).StartsWith("Übergabe an Sonarr fehlgeschlagen", StringComparison.OrdinalIgnoreCase);
        }

        private static bool SameNotificationTitle(string left, string right)
        {
            return string.Equals(NormalizeNotificationTitle(left), NormalizeNotificationTitle(right),
                StringComparison.OrdinalIgnoreCase);
        }

        private static string NormalizeNotificationTitle(string title)
        {
            return Regex.Replace((title ?? string.Empty).Trim(), @"\s+", " ");
        }

        private static bool IsSameSonarrSeries(SmdTrackedSonarrSeries left, SmdTrackedSonarrSeries right)
        {
            if (left == null || right == null) return false;
            if (left.SonarrSeriesId > 0 && left.SonarrSeriesId == right.SonarrSeriesId) return true;
            var leftTvdb = (left.TvdbId ?? string.Empty).Trim();
            var rightTvdb = (right.TvdbId ?? string.Empty).Trim();
            if (!string.IsNullOrWhiteSpace(leftTvdb) || !string.IsNullOrWhiteSpace(rightTvdb))
                return !string.IsNullOrWhiteSpace(leftTvdb) && !string.IsNullOrWhiteSpace(rightTvdb) &&
                    string.Equals(leftTvdb, rightTvdb, StringComparison.OrdinalIgnoreCase);
            return SameSonarrTitleAndYear(left.Title, left.Year, right.Title, right.Year);
        }

        private static bool IsSameSonarrSeries(SmdTrackedSonarrSeries existing, int seriesId,
            string tvdbId, string title, int? year)
        {
            if (existing == null) return false;
            if (existing.SonarrSeriesId > 0 && existing.SonarrSeriesId == seriesId) return true;
            var existingTvdb = (existing.TvdbId ?? string.Empty).Trim();
            var requestedTvdb = (tvdbId ?? string.Empty).Trim();
            if (!string.IsNullOrWhiteSpace(existingTvdb) || !string.IsNullOrWhiteSpace(requestedTvdb))
                return !string.IsNullOrWhiteSpace(existingTvdb) && !string.IsNullOrWhiteSpace(requestedTvdb) &&
                    string.Equals(existingTvdb, requestedTvdb, StringComparison.OrdinalIgnoreCase);
            return SameSonarrTitleAndYear(existing.Title, existing.Year, title, year);
        }

        private static bool SameSonarrTitleAndYear(string leftTitle, int? leftYear, string rightTitle, int? rightYear)
        {
            if (string.IsNullOrWhiteSpace(leftTitle) || string.IsNullOrWhiteSpace(rightTitle)) return false;
            if (leftYear.HasValue && rightYear.HasValue && leftYear.Value != rightYear.Value) return false;
            return string.Equals(leftTitle.Trim(), rightTitle.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        private static bool NormalizeLegacyNotificationsLocked()
        {
            var changed = false;
            var normalized = new List<SmdNotificationRecord>();
            foreach (var record in _database.Notifications ?? new List<SmdNotificationRecord>())
            {
                if (record == null) { changed = true; continue; }
                var message = record.Message ?? string.Empty;
                if (string.Equals(record.Source, "Sonarr", StringComparison.OrdinalIgnoreCase) &&
                    message.StartsWith("Sonarr-Suche abgeschlossen", StringComparison.OrdinalIgnoreCase))
                {
                    var isStillTracked = _database.TrackedSonarrSeries != null &&
                        _database.TrackedSonarrSeries.Any(x => x != null && !x.IsCompleted &&
                            string.Equals(x.NotificationId, record.Id, StringComparison.OrdinalIgnoreCase));
                    if (!isStillTracked && NormalizeLegacySonarrFinalStatus(record))
                    {
                        message = record.Message ?? string.Empty;
                        changed = true;
                    }
                }
                if (message.StartsWith("Download läuft", StringComparison.OrdinalIgnoreCase))
                {
                    // Remove the interim queue event from the previous RC. The event
                    // log intentionally keeps only meaningful milestones.
                    changed = true;
                    continue;
                }
                if (message.StartsWith("Suche gestartet – an Radarr übergeben", StringComparison.OrdinalIgnoreCase))
                {
                    record.Message = "Film hinzugefügt";
                    changed = true;
                }
                else if (message.StartsWith("Release gefunden – Download gestartet", StringComparison.OrdinalIgnoreCase))
                {
                    const string oldPrefix = "Release gefunden – Download gestartet";
                    var detail = message.Length > oldPrefix.Length ? message.Substring(oldPrefix.Length).TrimStart(' ', '–') : string.Empty;
                    record.Message = string.IsNullOrWhiteSpace(detail) ? "Release gefunden" : "Release gefunden – " + detail;
                    changed = true;
                }
                else if (message.StartsWith("Neuer Downloadversuch gestartet", StringComparison.OrdinalIgnoreCase))
                {
                    const string oldPrefix = "Neuer Downloadversuch gestartet";
                    var detail = message.Length > oldPrefix.Length ? message.Substring(oldPrefix.Length).TrimStart(' ', '–') : string.Empty;
                    record.Message = string.IsNullOrWhiteSpace(detail) ? "Neuer Downloadversuch" : "Neuer Downloadversuch – " + detail;
                    changed = true;
                }
                else if (message.StartsWith("Download abgeschlossen und Film importiert", StringComparison.OrdinalIgnoreCase))
                {
                    const string oldPrefix = "Download abgeschlossen und Film importiert";
                    var detail = message.Length > oldPrefix.Length ? message.Substring(oldPrefix.Length).TrimStart(' ', '–') : string.Empty;
                    record.Message = string.IsNullOrWhiteSpace(detail) ? "Download importiert" : "Download importiert – " + detail;
                    changed = true;
                }
                normalized.Add(record);
            }
            if (changed)
            {
                _database.Notifications = normalized.OrderByDescending(x => x.CreatedUtc)
                    .Take(MaxNotifications).ToList();
            }
            return changed;
        }

        private static bool NormalizeLegacySonarrFinalStatus(SmdNotificationRecord record)
        {
            if (record == null || string.IsNullOrWhiteSpace(record.Message)) return false;
            var importMatch = Regex.Match(record.Message,
                @"(?<imported>\d+)\s*/\s*(?<total>\d+)\s+Episoden importiert",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!importMatch.Success) return false;

            int imported;
            int total;
            if (!int.TryParse(importMatch.Groups["imported"].Value, out imported) ||
                !int.TryParse(importMatch.Groups["total"].Value, out total)) return false;

            var failedMatch = Regex.Match(record.Message,
                @"(?<failed>\d+)\s+mit aktuellem Downloadfehler",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            var failed = 0;
            if (failedMatch.Success && !int.TryParse(failedMatch.Groups["failed"].Value, out failed)) return false;

            if (total <= 0)
            {
                record.Message = "Suche abgeschlossen – keine aktuell fehlenden, bereits ausgestrahlten Episoden vorhanden";
                record.Status = "success";
                return true;
            }

            var counts = record.Message.Substring(importMatch.Index).Trim();
            if (imported >= total)
            {
                record.Message = "Alle Episoden geladen – " + counts;
                record.Status = "success";
            }
            else if (imported > 0)
            {
                record.Message = "Teilweise geladen – " + counts;
                record.Status = "warning";
            }
            else if (failed > 0)
            {
                record.Message = "Downloadfehler – " + counts;
                record.Status = "danger";
            }
            else
            {
                record.Message = "Keine Releases gefunden – " + counts;
                record.Status = "warning";
            }
            return true;
        }

        private static SmdNotificationDatabase Load(string path)
        {
            if (!File.Exists(path)) return new SmdNotificationDatabase();
            try
            {
                using (var stream = File.OpenRead(path))
                {
                    var loaded = new DataContractJsonSerializer(typeof(SmdNotificationDatabase)).ReadObject(stream)
                        as SmdNotificationDatabase;
                    if (loaded == null) return new SmdNotificationDatabase();
                    if (loaded.Notifications == null) loaded.Notifications = new List<SmdNotificationRecord>();
                    if (loaded.TrackedRadarrMovies == null) loaded.TrackedRadarrMovies = new List<SmdTrackedRadarrMovie>();
                    if (loaded.TrackedSonarrSeries == null) loaded.TrackedSonarrSeries = new List<SmdTrackedSonarrSeries>();
                    if (loaded.TrackedLidarrArtists == null) loaded.TrackedLidarrArtists = new List<SmdTrackedLidarrArtist>();
                    // Keep the full legacy list until Initialize() can detect that it
                    // exceeded MaxNotifications and persist the 20-entry migration.
                    loaded.Notifications = loaded.Notifications.Where(x => x != null)
                        .OrderByDescending(x => x.CreatedUtc).ToList();
                    return loaded;
                }
            }
            catch
            {
                var backup = path + ".corrupt-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture);
                try { File.Copy(path, backup, false); } catch { }
                return new SmdNotificationDatabase();
            }
        }

        private static void AddNotificationLocked(SmdNotificationRecord record)
        {
            _database.Notifications.Add(record);
            _database.Notifications = _database.Notifications
                .OrderByDescending(x => x.CreatedUtc).Take(MaxNotifications).ToList();
        }

        private static void CopyOrigin(SmdNotificationRecord record, SmdTrackedRadarrMovie tracked)
        {
            if (record == null || tracked == null) return;
            record.OriginDeviceId = tracked.OriginDeviceId;
            record.OriginClient = tracked.OriginClient;
            record.OriginDeviceName = tracked.OriginDeviceName;
            record.OriginCaptureAttempted = tracked.OriginCaptureAttempted;
        }

        private static SmdNotificationRecord CreateRecord(string title, string message, string status,
            string source, string detail = null, string posterUrl = null)
        {
            var fullMessage = string.IsNullOrWhiteSpace(detail) ? message : message + " – " + detail;
            return new SmdNotificationRecord
            {
                Id = Guid.NewGuid().ToString("N"),
                Title = (title ?? "Unbekannter Inhalt").Trim(),
                Message = fullMessage,
                Status = status,
                CreatedUtc = DateTime.UtcNow,
                Source = source,
                PosterUrl = posterUrl
            };
        }

        private static string GetData(RadarrHistoryRecord history, string key)
        {
            if (history == null || history.Data == null || string.IsNullOrWhiteSpace(key)) return null;
            string value;
            return history.Data.TryGetValue(key, out value) ? value : null;
        }

        private static string FirstNonEmpty(params string[] values)
        {
            return values == null ? null : values.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
        }

        private static void CopyOrigin(SmdNotificationRecord record, SmdTrackedSonarrSeries tracked)
        {
            if (record == null || tracked == null) return;
            record.OriginDeviceId = tracked.OriginDeviceId;
            record.OriginClient = tracked.OriginClient;
            record.OriginDeviceName = tracked.OriginDeviceName;
            record.OriginCaptureAttempted = tracked.OriginCaptureAttempted;
        }

        private static void CopyOrigin(SmdNotificationRecord record, SmdTrackedLidarrArtist tracked)
        {
            if (record == null || tracked == null) return;
            record.OriginDeviceId = tracked.OriginDeviceId;
            record.OriginClient = tracked.OriginClient;
            record.OriginDeviceName = tracked.OriginDeviceName;
            record.OriginCaptureAttempted = tracked.OriginCaptureAttempted;
        }

        private static SmdNotificationRecord Clone(SmdNotificationRecord source)
        {
            return new SmdNotificationRecord
            {
                Id = source.Id, Title = source.Title, Message = source.Message,
                Status = source.Status, CreatedUtc = source.CreatedUtc, Source = source.Source,
                PosterUrl = source.PosterUrl,
                OriginDeviceId = source.OriginDeviceId,
                OriginClient = source.OriginClient,
                OriginDeviceName = source.OriginDeviceName,
                OriginCaptureAttempted = source.OriginCaptureAttempted
            };
        }

        private static SmdTrackedRadarrMovie Clone(SmdTrackedRadarrMovie source)
        {
            return new SmdTrackedRadarrMovie
            {
                RadarrMovieId = source.RadarrMovieId, ImdbId = source.ImdbId, TmdbId = source.TmdbId,
                Title = source.Title, Year = source.Year, RequestedUtc = source.RequestedUtc,
                LastProcessedHistoryId = source.LastProcessedHistoryId, LastQueueState = source.LastQueueState,
                DownloadStartedNotified = source.DownloadStartedNotified, HasGrabbed = source.HasGrabbed,
                FailedDownloadCount = source.FailedDownloadCount, SearchNotFoundReported = source.SearchNotFoundReported,
                IsCompleted = source.IsCompleted, LastObservedUtc = source.LastObservedUtc,
                PosterUrl = source.PosterUrl, OriginDeviceId = source.OriginDeviceId,
                OriginClient = source.OriginClient, OriginDeviceName = source.OriginDeviceName,
                OriginCaptureAttempted = source.OriginCaptureAttempted,
                SearchCommandSeen = source.SearchCommandSeen, SearchCommandStatus = source.SearchCommandStatus,
                SearchCommandEndedUtc = source.SearchCommandEndedUtc, SearchCommandException = source.SearchCommandException,
                SearchCommandResult = source.SearchCommandResult, QueueEmptySinceUtc = source.QueueEmptySinceUtc
            };
        }

        private static SmdTrackedSonarrSeries Clone(SmdTrackedSonarrSeries source)
        {
            return new SmdTrackedSonarrSeries
            {
                SonarrSeriesId = source.SonarrSeriesId, TvdbId = source.TvdbId, Title = source.Title,
                Year = source.Year, RequestedUtc = source.RequestedUtc, NotificationId = source.NotificationId,
                TargetEpisodeIds = source.TargetEpisodeIds == null ? new List<int>() : new List<int>(source.TargetEpisodeIds),
                TargetEpisodesCaptured = source.TargetEpisodesCaptured, SearchCommandSeen = source.SearchCommandSeen,
                SearchCommandStatus = source.SearchCommandStatus, SearchCommandEndedUtc = source.SearchCommandEndedUtc,
                SearchCommandException = source.SearchCommandException, QueueEmptySinceUtc = source.QueueEmptySinceUtc,
                IsCompleted = source.IsCompleted, LastObservedUtc = source.LastObservedUtc,
                OriginDeviceId = source.OriginDeviceId, OriginClient = source.OriginClient,
                OriginDeviceName = source.OriginDeviceName, OriginCaptureAttempted = source.OriginCaptureAttempted,
                PosterUrl = source.PosterUrl
            };
        }

        private static SmdTrackedLidarrArtist Clone(SmdTrackedLidarrArtist source)
        {
            return new SmdTrackedLidarrArtist
            {
                LidarrArtistId = source.LidarrArtistId, MusicBrainzId = source.MusicBrainzId,
                Title = source.Title, RequestedUtc = source.RequestedUtc, NotificationId = source.NotificationId,
                DownloadStartedNotified = source.DownloadStartedNotified, IsCompleted = source.IsCompleted,
                QueueEmptySinceUtc = source.QueueEmptySinceUtc, LastObservedUtc = source.LastObservedUtc,
                PosterUrl = source.PosterUrl, OriginDeviceId = source.OriginDeviceId,
                OriginClient = source.OriginClient, OriginDeviceName = source.OriginDeviceName,
                OriginCaptureAttempted = source.OriginCaptureAttempted
            };
        }

        private static void EnsureInitialized()
        {
            if (string.IsNullOrWhiteSpace(_filePath))
                throw new InvalidOperationException("SMD-Benachrichtigungsspeicher wurde noch nicht initialisiert.");
        }

        private static void SaveLocked()
        {
            EnsureInitialized();
            var temp = _filePath + ".tmp";
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                new DataContractJsonSerializer(typeof(SmdNotificationDatabase)).WriteObject(stream, _database);

            if (File.Exists(_filePath))
            {
                var backup = _filePath + ".bak";
                try
                {
                    if (File.Exists(backup)) File.Delete(backup);
                    File.Replace(temp, _filePath, backup);
                }
                catch
                {
                    try { File.Delete(_filePath); } catch { }
                    File.Move(temp, _filePath);
                }
            }
            else File.Move(temp, _filePath);
        }
    }
}
