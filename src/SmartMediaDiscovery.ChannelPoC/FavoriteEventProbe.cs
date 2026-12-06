using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Channels;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Plugins;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Logging;

namespace SmartMediaDiscovery.ChannelPoC
{
    public sealed class FavoriteEventProbe : IServerEntryPoint
    {
        private static readonly ConcurrentDictionary<string, byte> ProcessedFavorites =
            new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
        private static readonly ConcurrentDictionary<string, byte> InFlightFavorites =
            new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);

        private readonly IApplicationPaths _applicationPaths;
        private readonly IUserDataManager _userDataManager;
        private readonly ILibraryManager _libraryManager;
        private readonly IChannelManager _channelManager;
        private readonly ILogger _logger;

        public FavoriteEventProbe(IApplicationPaths applicationPaths, IUserDataManager userDataManager, ILibraryManager libraryManager, IChannelManager channelManager, ILogManager logManager)
        {
            _applicationPaths = applicationPaths ?? throw new ArgumentNullException(nameof(applicationPaths));
            _userDataManager = userDataManager ?? throw new ArgumentNullException(nameof(userDataManager));
            _libraryManager = libraryManager ?? throw new ArgumentNullException(nameof(libraryManager));
            _channelManager = channelManager ?? throw new ArgumentNullException(nameof(channelManager));
            _logger = (logManager ?? throw new ArgumentNullException(nameof(logManager))).GetLogger("SmartMediaDiscovery.ChannelPoC");
        }

        public void Run()
        {
            try
            {
                NotificationStore.Initialize(_applicationPaths.ProgramDataPath);
            }
            catch (Exception ex)
            {
                _logger.ErrorException("SMD-NOTIFY: Benachrichtigungsspeicher konnte beim Favoriten-Listener nicht initialisiert werden", ex);
            }
            _userDataManager.UserDataSaved += OnUserDataSaved;
            _logger.Info("SMD-FAVORITE: UserDataSaved-Listener gestartet | erwartet wird SaveReason=UpdateUserRating.");
        }

        private void OnUserDataSaved(object sender, UserDataSaveEventArgs e)
        {
            if (e == null || e.Item == null || e.UserData == null) return;

            var item = e.Item;
            // Series favorites are handled by SeriesFavoriteEventProbe. Never route
            // a series channel item through the movie/Radarr listener.
            if (string.Equals(GetProviderId(item, "SmdSeriesDiscovery"), "1", StringComparison.Ordinal)) return;
            var userData = e.UserData;
            var name = item.Name ?? "(ohne Titel)";
            var imdbId = GetProviderId(item, "Imdb");
            var tmdbId = GetProviderId(item, "Tmdb");
            var marker = string.Equals(GetProviderId(item, "SmdDiscovery"), "1", StringComparison.Ordinal);
            var registryMatch = !marker && item.IsVirtualItem && DiscoveryMovieRegistry.Contains(item);
            if (e.SaveReason != UserDataSaveReason.UpdateUserRating && !marker && !item.IsVirtualItem)
                return;
            if (string.IsNullOrWhiteSpace(imdbId) && (marker || registryMatch))
            {
                string registeredImdb;
                if (DiscoveryMovieRegistry.TryGetImdbId(item, out registeredImdb))
                    imdbId = registeredImdb;
            }

            _logger.Info(
                "SMD-FAVORITE EVENT: Reason={0} | ItemId={1} | Typ={2} | Titel={3} | Favorite={4} | Virtual={5} | SmdDiscovery={6} | IMDb={7} | TMDb={8} | RegistryMatch={9}",
                e.SaveReason, item.Id, item.GetType().FullName, name, userData.IsFavorite, item.IsVirtualItem,
                marker, imdbId ?? "-", tmdbId ?? "-", registryMatch);

            if (!userData.IsFavorite)
            {
                if ((marker || registryMatch) && !string.IsNullOrWhiteSpace(imdbId))
                {
                    byte ignored;
                    ProcessedFavorites.TryRemove(imdbId.Trim(), out ignored);
                }
                return;
            }
            if (!marker && !registryMatch)
            {
                _logger.Info("SMD-FAVORITE: Favorit ignoriert | kein SMD-Kanal-Eintrag erkannt | ItemId={0} | Titel={1}", item.Id, name);
                return;
            }

            if (string.IsNullOrWhiteSpace(imdbId) || !imdbId.StartsWith("tt", StringComparison.OrdinalIgnoreCase))
            {
                _logger.Info("SMD-FAVORITE: Übergabe übersprungen | keine gültige IMDb-ID | ItemId={0} | Titel={1}", item.Id, name);
                return;
            }

            var configuration = Plugin.Instance == null ? null : Plugin.Instance.Configuration;
            if (configuration == null || !configuration.RadarrEnabled || !configuration.RadarrAddEnabled)
            {
                _logger.Info("SMD-FAVORITE: Favorit erkannt, Radarr-Übergabe aber nicht aktiviert | Titel={0} | IMDb={1}", name, imdbId);
                return;
            }

            // Copy event data before leaving the callback and suppress repeated user-data saves.
            var capturedTitle = name;
            var capturedImdb = imdbId.Trim();
            var capturedTmdb = tmdbId;
            var capturedOriginalTitle = item.OriginalTitle;
            var capturedYear = item.ProductionYear;
            if (ProcessedFavorites.ContainsKey(capturedImdb))
            {
                _logger.Info("SMD-FAVORITE: Radarr-Übergabe für diesen Film wurde bereits erfolgreich ausgeführt | Titel={0} | IMDb={1}", capturedTitle, capturedImdb);
                return;
            }
            if (!InFlightFavorites.TryAdd(capturedImdb, 0))
            {
                _logger.Info("SMD-FAVORITE: Prüfung für diesen Film läuft bereits | Titel={0} | IMDb={1}", capturedTitle, capturedImdb);
                return;
            }

            SmdNotificationOrigin capturedOrigin = null;
            if (e.User != null && NotificationOriginStore.TryTake(e.User.Id, item.InternalId, out capturedOrigin))
            {
                _logger.Info("SMD-FAVORITE: Ursprungsgerät zugeordnet | Client={0} | Gerät={1} | DeviceId={2} | ItemId={3}",
                    capturedOrigin.Client ?? "unbekannt", capturedOrigin.DeviceName ?? "unbekannt",
                    capturedOrigin.DeviceId, item.InternalId);
            }
            else
            {
                _logger.Warn("SMD-FAVORITE: Ursprungsgerät konnte nicht zugeordnet werden; Popup wird ausgelassen, Ereignis bleibt im SMD-Protokoll | ItemId={0} | UserKnown={1}",
                    item.InternalId, e.User != null);
            }

            Task.Run(() =>
            {
                try
                {
                    // Re-check the current Emby inventory at click time. A channel-page
                    // snapshot can be stale, so it must not be the only safety guard.
                    // This happens before any Radarr request: an Emby hit means Radarr
                    // is not contacted at all.
                    var embySnapshot = new MoviePresenceService(_libraryManager, _logger)
                        .CreateEmbySnapshot(CancellationToken.None);
                    var candidate = CreateCandidate(capturedTitle, capturedOriginalTitle,
                        capturedYear, capturedImdb, capturedTmdb);
                    var embyReason = embySnapshot.ExplainEmbyMatch(candidate);
                    if (embyReason != null)
                    {
                        var embyDetail = embySnapshot.DescribeEmbyMatch(candidate) ?? "Treffer ohne Detaildaten";
                        _logger.Info("SMD-RADARR ADD SKIP | Bereits in Emby vorhanden | Radarr wurde nicht kontaktiert | Grund={0} | EmbyItem={1} | Titel={2} | IMDb={3}",
                            embyReason, embyDetail, capturedTitle, capturedImdb);
                        return;
                    }

                    // RadarrClient performs its own fresh inventory check (IMDb, TMDb,
                    // then cautious title/year fallback) before it can issue a POST.
                    string duplicateReason;
                    string lookupMethod;
                    int radarrMovieId;
                    string radarrPosterUrl;
                    DateTime radarrRequestStartedUtc;
                    var added = RadarrClient.AddMovieFromImdb(configuration, capturedImdb,
                        capturedTmdb, candidate.Title, candidate.OriginalTitle, capturedYear,
                        CancellationToken.None, out duplicateReason, out lookupMethod, out radarrMovieId,
                        out radarrPosterUrl, out radarrRequestStartedUtc);
                    if (added)
                    {
                        ProcessedFavorites.TryAdd(capturedImdb, 0);
                        _logger.Info("SMD-RADARR ADD OK | Titel={0} | IMDb={1} | RadarrMovieId={2} | Lookup={3} | SearchForMovie=true (Radarr-Suche angefordert)",
                            candidate.Title, capturedImdb, radarrMovieId, lookupMethod ?? "unbekannt");
                        try
                        {
                            var notificationTitle = candidate.Title + (capturedYear.HasValue && capturedYear.Value > 0
                                ? " (" + capturedYear.Value.ToString(CultureInfo.InvariantCulture) + ")" : string.Empty);
                            var notification = NotificationStore.RegisterRadarrRequest(radarrMovieId,
                                capturedImdb, capturedTmdb, notificationTitle, capturedYear, radarrPosterUrl,
                                capturedOrigin, radarrRequestStartedUtc);
                            RadarrSearchResultStore.AdvanceDataVersion();
                            _logger.Info("SMD-NOTIFY: SMD-Radarr-Auftrag dauerhaft registriert | Film={0} | RadarrMovieId={1} | Poster={2} | Historieneinträge={3}",
                                notificationTitle, radarrMovieId, string.IsNullOrWhiteSpace(radarrPosterUrl) ? "nein" : "ja",
                                NotificationStore.GetRecentNotifications().Count);
                            NotificationChannelRefresher.Refresh(_channelManager, _libraryManager, _logger, "Radarr-Auftrag registriert");
                            EmbyNotificationClient.SendToOriginatingClient(configuration, notification, capturedOrigin,
                                message => _logger.Info(message),
                                (message, ex) => _logger.ErrorException(message, ex));
                        }
                        catch (Exception notificationError)
                        {
                            // Notification storage/sending must never undo or misreport a
                            // successful Radarr add. The request remains in Radarr.
                            _logger.ErrorException("SMD-NOTIFY: Radarr-Auftrag wurde erfolgreich angelegt, aber die Benachrichtigung konnte nicht registriert werden | Titel=" + candidate.Title, notificationError);
                        }
                    }
                    else
                        _logger.Info("SMD-RADARR ADD SKIP | Bereits in Radarr vorhanden | kein Add-POST, keine Suche | Grund={0} | Titel={1} | IMDb={2}",
                            duplicateReason ?? "Bestandstreffer", capturedTitle, capturedImdb);
                }
                catch (Exception ex)
                {
                    _logger.ErrorException("SMD-RADARR ADD ERROR | Titel=" + capturedTitle + " | IMDb=" + capturedImdb, ex);
                    try
                    {
                        var notification = NotificationStore.AddLocalNotification(capturedTitle,
                            "Übergabe an Radarr fehlgeschlagen – Details stehen im Emby-Serverlog",
                            "danger", "SMD", capturedOrigin);
                        RadarrSearchResultStore.AdvanceDataVersion();
                        NotificationChannelRefresher.Refresh(_channelManager, _libraryManager, _logger, "Radarr-Übergabefehler protokolliert");
                        EmbyNotificationClient.SendToOriginatingClient(configuration, notification, capturedOrigin,
                            message => _logger.Info(message),
                            (message, sendError) => _logger.ErrorException(message, sendError));
                    }
                    catch (Exception notificationError)
                    {
                        _logger.ErrorException("SMD-NOTIFY: Fehler bei der Radarr-Übergabe konnte nicht in der Historie gespeichert werden | Titel=" + capturedTitle, notificationError);
                    }
                }
                finally
                {
                    byte ignored;
                    InFlightFavorites.TryRemove(capturedImdb, out ignored);
                }
            });
        }

        private static DiscoveryMovie CreateCandidate(string title, string originalTitle, int? year,
            string imdbId, string tmdbId)
        {
            int parsedTmdb;
            int? tmdb = int.TryParse(tmdbId, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedTmdb) && parsedTmdb > 0
                ? (int?)parsedTmdb : null;
            var numericYear = year.GetValueOrDefault();
            return new DiscoveryMovie
            {
                Title = MoviePresenceService.StripDisplayYearSuffix(title, numericYear),
                OriginalTitle = MoviePresenceService.StripDisplayYearSuffix(originalTitle, numericYear),
                Year = year,
                Ids = new DiscoveryMovieIds { Imdb = imdbId, Tmdb = tmdb, Trakt = 0 }
            };
        }

        private static string GetProviderId(BaseItem item, string provider)
        {
            if (item == null || item.ProviderIds == null) return null;
            foreach (var pair in item.ProviderIds)
            {
                if (string.Equals(pair.Key, provider, StringComparison.OrdinalIgnoreCase))
                    return pair.Value;
            }
            return null;
        }

        public void Dispose()
        {
            _userDataManager.UserDataSaved -= OnUserDataSaved;
            _logger.Info("SMD-FAVORITE: UserDataSaved-Listener beendet.");
        }
    }

    internal static class DiscoveryMovieRegistry
    {
        private static readonly ConcurrentDictionary<string, byte> KnownKeys =
            new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
        private static readonly ConcurrentDictionary<string, string> ImdbByTitleYear =
            new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static void Register(DiscoveryMovie movie)
        {
            if (movie == null) return;
            if (movie.Ids != null)
            {
                Add("imdb:" + (movie.Ids.Imdb ?? string.Empty));
                if (movie.Ids.Tmdb.HasValue) Add("tmdb:" + movie.Ids.Tmdb.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            var year = movie.Year.GetValueOrDefault();
            AddTitle(movie.Title, year);
            AddTitle(movie.OriginalTitle, year);
            if (movie.Ids != null && !string.IsNullOrWhiteSpace(movie.Ids.Imdb))
            {
                RegisterTitleImdb(movie.Title, year, movie.Ids.Imdb);
                RegisterTitleImdb(movie.OriginalTitle, year, movie.Ids.Imdb);
            }
        }

        public static bool TryGetImdbId(BaseItem item, out string imdbId)
        {
            imdbId = null;
            if (item == null) return false;
            var direct = GetProviderId(item, "Imdb");
            if (!string.IsNullOrWhiteSpace(direct))
            {
                imdbId = direct.Trim();
                return true;
            }
            if (!item.ProductionYear.HasValue) return false;
            var key = MoviePresenceService.CreateTitleYearKey(item.Name, item.ProductionYear.Value);
            if (key != null && ImdbByTitleYear.TryGetValue(key, out imdbId)) return true;
            key = MoviePresenceService.CreateTitleYearKey(item.OriginalTitle, item.ProductionYear.Value);
            return key != null && ImdbByTitleYear.TryGetValue(key, out imdbId);
        }

        public static bool Contains(BaseItem item)
        {
            if (item == null) return false;
            var imdb = GetProviderId(item, "Imdb");
            if (!string.IsNullOrWhiteSpace(imdb) && KnownKeys.ContainsKey("imdb:" + imdb.Trim())) return true;
            var tmdb = GetProviderId(item, "Tmdb");
            if (!string.IsNullOrWhiteSpace(tmdb) && KnownKeys.ContainsKey("tmdb:" + tmdb.Trim())) return true;
            if (item.ProductionYear.HasValue)
            {
                var year = item.ProductionYear.Value;
                var nameKey = MoviePresenceService.CreateTitleYearKey(item.Name, year);
                if (nameKey != null && KnownKeys.ContainsKey("title:" + nameKey)) return true;
                var originalKey = MoviePresenceService.CreateTitleYearKey(item.OriginalTitle, year);
                if (originalKey != null && KnownKeys.ContainsKey("title:" + originalKey)) return true;
            }
            return false;
        }

        private static DiscoveryMovie CreateCandidate(string title, string originalTitle, int? year,
            string imdbId, string tmdbId)
        {
            int parsedTmdb;
            int? tmdb = int.TryParse(tmdbId, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedTmdb) && parsedTmdb > 0
                ? (int?)parsedTmdb : null;
            var numericYear = year.GetValueOrDefault();
            return new DiscoveryMovie
            {
                Title = MoviePresenceService.StripDisplayYearSuffix(title, numericYear),
                OriginalTitle = MoviePresenceService.StripDisplayYearSuffix(originalTitle, numericYear),
                Year = year,
                Ids = new DiscoveryMovieIds { Imdb = imdbId, Tmdb = tmdb, Trakt = 0 }
            };
        }

        private static string GetProviderId(BaseItem item, string provider)
        {
            if (item.ProviderIds == null) return null;
            foreach (var pair in item.ProviderIds)
                if (string.Equals(pair.Key, provider, StringComparison.OrdinalIgnoreCase)) return pair.Value;
            return null;
        }

        private static void AddTitle(string title, int year)
        {
            var key = MoviePresenceService.CreateTitleYearKey(title, year);
            if (key != null) Add("title:" + key);
        }

        private static void RegisterTitleImdb(string title, int year, string imdbId)
        {
            var key = MoviePresenceService.CreateTitleYearKey(title, year);
            if (key != null) ImdbByTitleYear.TryAdd(key, imdbId.Trim());
        }

        private static void Add(string key)
        {
            if (!string.IsNullOrWhiteSpace(key)) KnownKeys.TryAdd(key, 0);
        }
    }
}
