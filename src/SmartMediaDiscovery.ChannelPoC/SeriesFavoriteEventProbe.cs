using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Channels;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Plugins;
using MediaBrowser.Model.Logging;

namespace SmartMediaDiscovery.ChannelPoC
{
    /// <summary>Separate favorite listener for SMD series items; never routes a series to Radarr.</summary>
    public sealed class SeriesFavoriteEventProbe : IServerEntryPoint
    {
        private static readonly ConcurrentDictionary<string, byte> Processed = new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
        private static readonly ConcurrentDictionary<string, byte> InFlight = new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
        private readonly IUserDataManager _userDataManager;
        private readonly ILibraryManager _libraryManager;
        private readonly IChannelManager _channelManager;
        private readonly ILogger _logger;

        public SeriesFavoriteEventProbe(IUserDataManager userDataManager, ILibraryManager libraryManager,
            IChannelManager channelManager, ILogManager logManager)
        {
            _userDataManager = userDataManager ?? throw new ArgumentNullException(nameof(userDataManager));
            _libraryManager = libraryManager ?? throw new ArgumentNullException(nameof(libraryManager));
            _channelManager = channelManager ?? throw new ArgumentNullException(nameof(channelManager));
            _logger = (logManager ?? throw new ArgumentNullException(nameof(logManager))).GetLogger("SmartMediaDiscovery.ChannelPoC");
        }

        public void Run()
        {
            _userDataManager.UserDataSaved += OnUserDataSaved;
            _logger.Info("SMD-SERIES-FAVORITE: UserDataSaved-Listener gestartet.");
        }

        private void OnUserDataSaved(object sender, UserDataSaveEventArgs e)
        {
            if (e == null || e.Item == null || e.UserData == null) return;
            var item = e.Item;
            var marker = SeriesPresenceService.IsSmartMediaDiscoverySeries(item);
            if (!marker) return;

            var tvdb = SeriesPresenceService.GetProviderInt(item.ProviderIds, "Tvdb");
            var tmdb = SeriesPresenceService.GetProviderInt(item.ProviderIds, "Tmdb");
            var imdb = SeriesPresenceService.GetProviderString(item.ProviderIds, "Imdb");
            var posterUrl = SeriesPresenceService.GetProviderString(item.ProviderIds, "SmdSeriesPosterUrl");
            var title = item.Name ?? "(ohne Titel)";
            _logger.Info("SMD-SERIES-FAVORITE EVENT: Reason={0} | ItemId={1} | Titel={2} | Favorite={3} | TVDB={4} | IMDb={5} | TMDb={6}",
                e.SaveReason, item.Id, title, e.UserData.IsFavorite,
                tvdb > 0 ? tvdb.ToString(CultureInfo.InvariantCulture) : "-", imdb ?? "-", tmdb > 0 ? tmdb.ToString(CultureInfo.InvariantCulture) : "-");

            // Diagnostic only: read the user's playback fields when Emby saves user data
            // for this SMD series item. Do not set or modify Played/PlayCount ourselves.
            _logger.Info("SMD-SERIES-USERDATA: Reason={0} | ItemId={1} | Titel={2} | IsFavorite={3} | Played={4} | PlayCount={5} | LastPlayedDate={6} | PlaybackPositionTicks={7} | UserDataType={8}",
                e.SaveReason, item.Id, title, e.UserData.IsFavorite,
                ReadUserDataProperty(e.UserData, "Played"),
                ReadUserDataProperty(e.UserData, "PlayCount"),
                ReadUserDataProperty(e.UserData, "LastPlayedDate"),
                ReadUserDataProperty(e.UserData, "PlaybackPositionTicks"),
                e.UserData.GetType().FullName ?? e.UserData.GetType().Name);

            var key = tvdb > 0 ? "tvdb:" + tvdb.ToString(CultureInfo.InvariantCulture) :
                (!string.IsNullOrWhiteSpace(imdb) ? "imdb:" + imdb.Trim() : "title:" + MoviePresenceService.CreateTitleYearKey(title, item.ProductionYear.GetValueOrDefault()));
            if (!e.UserData.IsFavorite)
            {
                if (!string.IsNullOrWhiteSpace(key)) { byte ignored; Processed.TryRemove(key, out ignored); }
                return;
            }
            if (string.IsNullOrWhiteSpace(key))
            {
                _logger.Info("SMD-SERIES-FAVORITE: Übergabe übersprungen | keine eindeutige Serienkennung | Titel={0}", title);
                return;
            }

            var configuration = Plugin.Instance == null ? null : Plugin.Instance.Configuration;
            if (configuration == null || !configuration.SonarrEnabled || !configuration.SonarrAddEnabled)
            {
                _logger.Info("SMD-SERIES-FAVORITE: Favorit erkannt, Sonarr-Übergabe aber nicht aktiviert | Titel={0}", title);
                return;
            }
            if (Processed.ContainsKey(key)) return;
            if (!InFlight.TryAdd(key, 0)) return;

            SmdNotificationOrigin capturedOrigin = null;
            if (e.User != null && NotificationOriginStore.TryTake(e.User.Id, item.InternalId, out capturedOrigin))
            {
                _logger.Info("SMD-SERIES-FAVORITE: Ursprungsgerät zugeordnet | Client={0} | Gerät={1} | DeviceId={2} | ItemId={3}",
                    capturedOrigin.Client ?? "unbekannt", capturedOrigin.DeviceName ?? "unbekannt",
                    capturedOrigin.DeviceId, item.InternalId);
            }
            else
            {
                _logger.Warn("SMD-SERIES-FAVORITE: Ursprungsgerät konnte nicht zugeordnet werden; Popups werden ausgelassen, Ereignis bleibt in der SMD-Historie | ItemId={0} | UserKnown={1}",
                    item.InternalId, e.User != null);
            }

            _logger.Info("SMD-SERIES-POSTER-CAPTURE: Titel={0} | PosterUrl={1}", title,
                string.IsNullOrWhiteSpace(posterUrl) ? "nicht vorhanden" : "vorhanden");

            var candidate = new DiscoverySeries
            {
                Title = title,
                OriginalTitle = item.OriginalTitle,
                Year = item.ProductionYear,
                ImageUrl = posterUrl,
                Ids = new DiscoverySeriesIds
                {
                    Tvdb = tvdb > 0 ? (int?)tvdb : null,
                    Tmdb = tmdb > 0 ? (int?)tmdb : null,
                    Imdb = imdb
                }
            };

            Task.Run(() =>
            {
                try
                {
                    var embySnapshot = new SeriesPresenceService(_libraryManager, _logger).CreateEmbySnapshot(CancellationToken.None);
                    var embyReason = embySnapshot.ExplainEmbyMatch(candidate);
                    if (embyReason != null)
                    {
                        _logger.Info("SMD-SONARR ADD SKIP | Bereits in Emby vorhanden | Sonarr wurde nicht kontaktiert | Grund={0} | EmbyItem={1} | Titel={2}",
                            embyReason, embySnapshot.DescribeEmbyMatch(candidate) ?? "Treffer ohne Detaildaten", title);
                        return;
                    }

                    string duplicateReason;
                    string lookupMethod;
                    int sonarrSeriesId;
                    DateTime sonarrRequestStartedUtc;
                    var added = SonarrClient.AddSeries(configuration, candidate, CancellationToken.None,
                        out duplicateReason, out lookupMethod, out sonarrSeriesId, out sonarrRequestStartedUtc);
                    if (added)
                    {
                        Processed.TryAdd(key, 0);
                        _logger.Info("SMD-SONARR ADD OK | Titel={0} | TVDB={1} | SonarrSeriesId={2} | Lookup={3} | SearchForMissingEpisodes=true (Suche nach fehlenden Episoden angefordert)",
                            title, tvdb > 0 ? tvdb.ToString(CultureInfo.InvariantCulture) : "-", sonarrSeriesId, lookupMethod ?? "unbekannt");
                        _logger.Info("SMD-SONARR POSTER: Titel={0} | PosterUrl={1}", title,
                            string.IsNullOrWhiteSpace(posterUrl) ? "nicht vorhanden" : "übernommen");
                        try
                        {
                            var notification = NotificationStore.RegisterSonarrRequest(sonarrSeriesId,
                                tvdb > 0 ? tvdb.ToString(CultureInfo.InvariantCulture) : null,
                                title, item.ProductionYear, sonarrRequestStartedUtc, capturedOrigin, posterUrl);
                            RadarrSearchResultStore.AdvanceDataVersion();
                            NotificationChannelRefresher.Refresh(_channelManager, _libraryManager, _logger, "Sonarr-Auftrag registriert");
                            EmbyNotificationClient.SendToOriginatingClient(configuration, notification, capturedOrigin,
                                message => _logger.Info(message),
                                (message, sendError) => _logger.ErrorException(message, sendError));
                            _logger.Info("SMD-SONARR-NOTIFY: Serienauftrag dauerhaft registriert | Serie={0} | SonarrSeriesId={1} | Historieneinträge={2}",
                                title, sonarrSeriesId, NotificationStore.GetRecentNotifications().Count);
                        }
                        catch (Exception notificationError)
                        {
                            _logger.ErrorException("SMD-SONARR-NOTIFY: Serie wurde erfolgreich angelegt, aber die Benachrichtigung konnte nicht registriert werden | Titel=" + title, notificationError);
                        }
                    }
                    else
                        _logger.Info("SMD-SONARR ADD SKIP | Bereits in Sonarr vorhanden | kein Add-POST, keine Suche | Grund={0} | Titel={1}", duplicateReason ?? "Bestandstreffer", title);
                }
                catch (Exception ex)
                {
                    // Mark this favorite transition as processed even on failure. Without
                    // this, repeated UserDataSaved events created another orphan failure
                    // notification every time while the favorite flag stayed true.
                    Processed.TryAdd(key, 0);
                    _logger.ErrorException("SMD-SONARR ADD ERROR | Titel=" + title + " | TVDB=" + (tvdb > 0 ? tvdb.ToString(CultureInfo.InvariantCulture) : "-"), ex);
                    try
                    {
                        var notification = NotificationStore.AddLocalNotification(title,
                            "Übergabe an Sonarr fehlgeschlagen – Details stehen im Emby-Serverlog",
                            "danger", "Sonarr", capturedOrigin, posterUrl);
                        RadarrSearchResultStore.AdvanceDataVersion();
                        NotificationChannelRefresher.Refresh(_channelManager, _libraryManager, _logger, "Sonarr-Übergabefehler protokolliert");
                        EmbyNotificationClient.SendToOriginatingClient(configuration, notification, capturedOrigin,
                            message => _logger.Info(message),
                            (message, sendError) => _logger.ErrorException(message, sendError));
                    }
                    catch (Exception notificationError)
                    {
                        _logger.ErrorException("SMD-SONARR-NOTIFY: Übergabefehler konnte nicht in der Historie gespeichert werden | Titel=" + title, notificationError);
                    }
                }
                finally { byte ignored; InFlight.TryRemove(key, out ignored); }
            });
        }


        private static string ReadUserDataProperty(object userData, string propertyName)
        {
            if (userData == null) return "null-userdata";
            try
            {
                var property = userData.GetType().GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public);
                if (property == null || !property.CanRead) return "not-exposed";
                var value = property.GetValue(userData, null);
                if (value == null) return "null";
                var formattable = value as IFormattable;
                return formattable != null
                    ? formattable.ToString(null, CultureInfo.InvariantCulture)
                    : Convert.ToString(value, CultureInfo.InvariantCulture);
            }
            catch (Exception ex)
            {
                return "read-error:" + ex.GetType().Name;
            }
        }

        public void Dispose()
        {
            _userDataManager.UserDataSaved -= OnUserDataSaved;
            _logger.Info("SMD-SERIES-FAVORITE: UserDataSaved-Listener beendet.");
        }
    }
}
