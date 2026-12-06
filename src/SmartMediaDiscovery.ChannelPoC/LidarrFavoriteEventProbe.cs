using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Channels;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Plugins;
using MediaBrowser.Model.Logging;

namespace SmartMediaDiscovery.ChannelPoC
{
    /// <summary>
    /// Hands an explicitly favorited SMD Lidarr artist to Lidarr. It deliberately
    /// does not query Emby or the Emby music library before making the request.
    /// </summary>
    public sealed class LidarrFavoriteEventProbe : IServerEntryPoint
    {
        private static readonly ConcurrentDictionary<string, byte> Processed =
            new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
        private static readonly ConcurrentDictionary<string, byte> InFlight =
            new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);

        private readonly IApplicationPaths _applicationPaths;
        private readonly IUserDataManager _userDataManager;
        private readonly ILibraryManager _libraryManager;
        private readonly IChannelManager _channelManager;
        private readonly ILogger _logger;

        public LidarrFavoriteEventProbe(IApplicationPaths applicationPaths, IUserDataManager userDataManager,
            ILibraryManager libraryManager, IChannelManager channelManager, ILogManager logManager)
        {
            _applicationPaths = applicationPaths ?? throw new ArgumentNullException(nameof(applicationPaths));
            _userDataManager = userDataManager ?? throw new ArgumentNullException(nameof(userDataManager));
            _libraryManager = libraryManager ?? throw new ArgumentNullException(nameof(libraryManager));
            _channelManager = channelManager ?? throw new ArgumentNullException(nameof(channelManager));
            _logger = (logManager ?? throw new ArgumentNullException(nameof(logManager))).GetLogger("SmartMediaDiscovery.ChannelPoC");
        }

        public void Run()
        {
            try { NotificationStore.Initialize(_applicationPaths.ProgramDataPath); }
            catch (Exception ex) { _logger.ErrorException("SMD-LIDARR-NOTIFY: Benachrichtigungsspeicher konnte nicht initialisiert werden", ex); }
            _userDataManager.UserDataSaved += OnUserDataSaved;
            _logger.Info("SMD-LIDARR-FAVORITE: UserDataSaved-Listener gestartet | Übergabe ausschließlich über Herz-Favorit.");
        }

        private void OnUserDataSaved(object sender, UserDataSaveEventArgs e)
        {
            if (e == null || e.Item == null || e.UserData == null) return;
            var item = e.Item;
            if (!LidarrPresenceService.IsSmartMediaDiscoveryArtist(item)) return;

            var mbid = FirstNonEmpty(
                LidarrPresenceService.GetProviderString(item, "SmdLidarrMusicBrainzId"),
                LidarrPresenceService.GetProviderString(item, "MusicBrainzArtist"));
            var title = item.Name ?? "(ohne Künstlername)";
            var posterUrl = LidarrPresenceService.GetProviderString(item, "SmdLidarrPosterUrl");
            var key = !string.IsNullOrWhiteSpace(mbid) ? "mbid:" + mbid.Trim() :
                "name:" + LidarrPresenceService.NormalizeName(title);

            _logger.Info("SMD-LIDARR-FAVORITE EVENT: Reason={0} | ItemId={1} | Titel={2} | Favorite={3} | MusicBrainz={4}",
                e.SaveReason, item.Id, title, e.UserData.IsFavorite, mbid ?? "-");

            if (!e.UserData.IsFavorite)
            {
                if (!string.IsNullOrWhiteSpace(key)) { byte ignored; Processed.TryRemove(key, out ignored); }
                return;
            }
            if (string.IsNullOrWhiteSpace(mbid))
            {
                _logger.Warn("SMD-LIDARR-FAVORITE: Übergabe übersprungen | keine MusicBrainz-Artist-ID | Titel={0}", title);
                return;
            }

            var configuration = Plugin.Instance == null ? null : Plugin.Instance.Configuration;
            if (configuration == null || !configuration.LidarrEnabled || !configuration.LidarrAddEnabled)
            {
                _logger.Info("SMD-LIDARR-FAVORITE: Favorit erkannt, Lidarr-Übergabe aber nicht aktiviert | Titel={0}", title);
                return;
            }
            if (Processed.ContainsKey(key) || !InFlight.TryAdd(key, 0)) return;

            SmdNotificationOrigin capturedOrigin = null;
            if (e.User != null && NotificationOriginStore.TryTake(e.User.Id, item.InternalId, out capturedOrigin))
                _logger.Info("SMD-LIDARR-FAVORITE: Ursprungsgerät zugeordnet | Client={0} | Gerät={1} | DeviceId={2}",
                    capturedOrigin.Client ?? "unbekannt", capturedOrigin.DeviceName ?? "unbekannt", capturedOrigin.DeviceId ?? "-");
            else
                _logger.Info("SMD-LIDARR-FAVORITE: Ursprungsgerät nicht verfügbar; Ereignis bleibt in der Historie, Popup wird ausgelassen | ItemId={0}", item.InternalId);

            var candidate = new LidarrArtistLookup { ArtistName = title, ForeignArtistId = mbid.Trim(), MbId = mbid.Trim() };
            Task.Run(() =>
            {
                try
                {
                    string duplicateReason;
                    int lidarrArtistId;
                    string resolvedPoster;
                    DateTime requestStartedUtc;
                    var added = LidarrClient.AddArtist(configuration, candidate, CancellationToken.None,
                        out duplicateReason, out lidarrArtistId, out resolvedPoster, out requestStartedUtc);
                    if (!added)
                    {
                        _logger.Info("SMD-LIDARR ADD SKIP | Künstler bereits in Lidarr vorhanden | Titel={0} | ArtistId={1} | Grund={2}",
                            title, lidarrArtistId, duplicateReason ?? "Bestandstreffer");
                        Processed.TryAdd(key, 0);
                        return;
                    }

                    Processed.TryAdd(key, 0);
                    var notification = NotificationStore.RegisterLidarrRequest(lidarrArtistId, mbid, title,
                        requestStartedUtc, capturedOrigin, FirstNonEmpty(resolvedPoster, posterUrl));
                    RadarrSearchResultStore.AdvanceDataVersion();
                    NotificationChannelRefresher.Refresh(_channelManager, _libraryManager, _logger, "Lidarr-Künstlerauftrag registriert");
                    EmbyNotificationClient.SendToOriginatingClient(configuration, notification, capturedOrigin,
                        message => _logger.Info(message),
                        (message, sendError) => _logger.ErrorException(message, sendError));
                    _logger.Info("SMD-LIDARR ADD OK | Künstler={0} | MusicBrainz={1} | LidarrArtistId={2} | Benachrichtigung=Künstler hinzugefügt",
                        title, mbid, lidarrArtistId);
                }
                catch (Exception ex)
                {
                    _logger.ErrorException("SMD-LIDARR ADD ERROR | Künstler=" + title + " | MusicBrainz=" + mbid, ex);
                    // The agreed Lidarr lifecycle contains exactly three user-facing
                    // events. A failed handoff is logged, but does not add a fourth
                    // notification category to the shared history.
                }
                finally { byte ignored; InFlight.TryRemove(key, out ignored); }
            });
        }

        private static string FirstNonEmpty(params string[] values)
        {
            if (values == null) return null;
            foreach (var value in values) if (!string.IsNullOrWhiteSpace(value)) return value;
            return null;
        }

        public void Dispose()
        {
            _userDataManager.UserDataSaved -= OnUserDataSaved;
            _logger.Info("SMD-LIDARR-FAVORITE: UserDataSaved-Listener beendet.");
        }
    }
}
