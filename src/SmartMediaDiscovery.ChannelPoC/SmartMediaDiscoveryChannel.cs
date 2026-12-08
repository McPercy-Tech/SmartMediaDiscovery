using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Channels;
using MediaBrowser.Controller.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Channels;
using MediaBrowser.Model.Drawing;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.IO;
using MediaBrowser.Model.Logging;
using MediaBrowser.Model.Tasks;

namespace SmartMediaDiscovery.ChannelPoC
{
    /// <summary>
    /// Shared Smart Media Discovery channel with Movies/Radarr, MDBList Series/Sonarr and Music/Lidarr modules.
    /// Movie discovery sources and the proven movie matching/add path remain separate from series logic.
    /// </summary>
    public sealed class SmartMediaDiscoveryChannel : IChannel, IHasChannelFeatures
    {
        public const string CategoryRecent = "wikidata-recent";
        public const string CategoryNotable = "wikidata-notable";
        public const string CategoryUpcoming = "wikidata-upcoming";
        public const string CategoryTrending = "trending";
        public const string CategoryPopular = "popular";
        public const string CategoryAnticipated = "anticipated";
        public const string CategoryBoxOffice = "box-office";
        // The artwork on both MDB-Listen entry tiles changed; version the IDs so Emby
        // creates fresh channel entities and does not retain their previous Primary images.
        public const string CategoryMDBListRoot = "mdblist-lists-v3";
        public const string CategoryMDBListSeriesRoot = "mdblist-series-lists-v2";
        public const string MixedMediaRootFolderId = "mixed-media-root-v2";
        private const string MDBListMixedFolderPrefix = "mdblist-mixed-list-";
        private const string MDBListFolderPrefix = "mdblist-list-";
        private const string MDBListSeriesFolderPrefix = "mdblist-series-list-";
        private const string SeriesItemFolderPrefix = "smd-series-v2-";
        private const string LidarrArtistItemPrefix = "smd-lidarr-artist-";
        private const string AboutRootFolderId = "about-v4";
        public const string MoviesRootFolderId = "movies-root-v2";
        private const string OtherMovieListsFolderId = "other-movie-lists-v1";
        private const string RadarrSearchFolderId = "radarr-search-results";
        private const string SonarrSearchFolderId = "sonarr-search-results";
        private const string LidarrSearchFolderId = "lidarr-search-results";
        // Accept 2.0.1's former per-search IDs while Emby still has an old cached navigation node.
        private const string LegacyRadarrSearchFolderPrefix = "radarr-search-results-";
        // Series and Music navigation artwork did not change; retain their stable IDs.
        public const string SeriesRootFolderId = "series-root";
        public const string MusicRootFolderId = "music-root";
        public const string NotificationsRootFolderId = "notifications-root-v4";
        private const int PageSize = 100;
        private static readonly object MetadataRefreshMarkerLock = new object();
        private static readonly object LegacyMDBListArtworkCleanupLock = new object();
        private static bool _legacyMDBListArtworkCleanupCompleted;

        private static readonly ChannelCategory[] WikidataCategories =
        {
            new ChannelCategory(CategoryRecent, "Neue Filme", "Filme mit Veröffentlichungsdatum aus den letzten zwölf Monaten, soweit in Wikidata erfasst."),
            new ChannelCategory(CategoryNotable, "Bekannte Filme", "Die 100 höchstplatzierten Filme der IMDb Top 250 (Snapshot 01.11.2026), ergänzt um vorhandene Wikidata-Metadaten."),
            new ChannelCategory(CategoryUpcoming, "Demnächst", "Filme mit einem in Wikidata hinterlegten Veröffentlichungsdatum innerhalb der nächsten 18 Monate.")
        };

        private static readonly ChannelCategory[] TraktCategories =
        {
            new ChannelCategory(CategoryTrending, "Aktuell im Trend", "Filme, die gerade besonders häufig auf Trakt angesehen werden."),
            new ChannelCategory(CategoryPopular, "Beliebte Filme", "Populäre Filme laut Trakt."),
            new ChannelCategory(CategoryAnticipated, "Meist erwartet", "Filme, die von Trakt-Nutzern besonders häufig erwartet werden."),
            new ChannelCategory(CategoryBoxOffice, "Kinokasse", "Aktuelle Kino-Erfolge laut Trakt.")
        };

        private readonly ILibraryManager _libraryManager;
        private readonly ILogger _logger;
        private readonly SmdChannelMetadataLanguageBridge _metadataLanguageBridge;

        public SmartMediaDiscoveryChannel(
            ILibraryManager libraryManager,
            ILogManager logManager,
            IProviderManager providerManager,
            IServerConfigurationManager serverConfigurationManager,
            IApplicationPaths applicationPaths,
            IFileSystem fileSystem,
            ITaskManager taskManager)
        {
            _libraryManager = libraryManager ?? throw new ArgumentNullException(nameof(libraryManager));
            _logger = (logManager ?? throw new ArgumentNullException(nameof(logManager))).GetLogger("SmartMediaDiscovery.ChannelPoC");
            _metadataLanguageBridge = new SmdChannelMetadataLanguageBridge(
                _libraryManager, providerManager, serverConfigurationManager,
                applicationPaths, fileSystem, taskManager, RefreshStoredMDBListFallbacksAsync, _logger);
        }

        public string Name => "Smart Media Discovery";
        public string Description => "Filme, Serien und Künstler entdecken, Bestände in Radarr, Sonarr und Lidarr abgleichen und ausgewählte Inhalte über das Herz-Symbol übergeben.";
        public string DataVersion => RadarrSearchResultStore.DataVersion;
        public string HomePageUrl => "https://www.wikidata.org/";
        public ChannelParentalRating ParentalRating => ChannelParentalRating.GeneralAudience;
        public bool IsEnabledFor(string userId) => true;
        public ChannelFeatures Features => new ChannelFeatures { ShowRootFoldersAtTopLevel = true };

        public Task<ChannelItemResult> GetChannelItems(InternalChannelItemQuery query, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (query == null || string.IsNullOrWhiteSpace(query.FolderId))
            {
                _logger.Info("SMD-CHANNEL-REQUEST: Ebene=Root | DataVersion={0}", DataVersion);
                _logger.Info("SMD-ARTWORK-CACHE: Neue Primary-Bilder durch versionierte Item-IDs | Revision=610 | Neue IDs=notifications-root-v4,about-v4 | Stabile IDs=movies-root-v2,mixed-media-root-v2,mdblist-lists-v3,mdblist-series-lists-v2,series-root,music-root | Help=music-photo-v4/others=photo-v3/photo-v2");
                return Task.FromResult(CreateRootItems());
            }
            _logger.Info("SMD-CHANNEL-REQUEST: FolderId={0} | StartIndex={1} | Limit={2} | DataVersion={3}",
                query.FolderId, query.StartIndex.GetValueOrDefault(),
                query.Limit.HasValue ? query.Limit.Value.ToString(CultureInfo.InvariantCulture) : "default", DataVersion);
            if (string.Equals(query.FolderId, AboutRootFolderId, StringComparison.Ordinal) || string.Equals(query.FolderId, "about-v3", StringComparison.Ordinal) || string.Equals(query.FolderId, "about-v2", StringComparison.Ordinal) || string.Equals(query.FolderId, "about", StringComparison.Ordinal))
                return Task.FromResult(CreateAboutResult());
            if (string.Equals(query.FolderId, MoviesRootFolderId, StringComparison.Ordinal) || string.Equals(query.FolderId, "movies-root", StringComparison.Ordinal))
                return Task.FromResult(CreateMovieRootItems());
            if (string.Equals(query.FolderId, MixedMediaRootFolderId, StringComparison.Ordinal) || string.Equals(query.FolderId, "mixed-media-root-v1", StringComparison.Ordinal))
                return Task.Run(() => CreateMDBListMixedFolders(cancellationToken), cancellationToken);
            if (query.FolderId.StartsWith(MDBListMixedFolderPrefix, StringComparison.Ordinal))
                return Task.Run(() => GetMDBListMixedItems(query, cancellationToken), cancellationToken);
            if (string.Equals(query.FolderId, RadarrSearchFolderId, StringComparison.Ordinal) ||
                query.FolderId.StartsWith(LegacyRadarrSearchFolderPrefix, StringComparison.Ordinal))
                return Task.Run(() => GetRadarrSearchResults(query, cancellationToken), cancellationToken);
            if (string.Equals(query.FolderId, SonarrSearchFolderId, StringComparison.Ordinal))
                return Task.Run(() => GetSonarrSearchResults(query, cancellationToken), cancellationToken);
            if (string.Equals(query.FolderId, LidarrSearchFolderId, StringComparison.Ordinal))
                return Task.Run(() => GetLidarrSearchResults(query, cancellationToken), cancellationToken);
            if (string.Equals(query.FolderId, MusicRootFolderId, StringComparison.Ordinal))
                return Task.FromResult(CreateMusicRootItems());
            if (string.Equals(query.FolderId, NotificationsRootFolderId, StringComparison.Ordinal) || string.Equals(query.FolderId, "notifications-root-v3", StringComparison.Ordinal) || string.Equals(query.FolderId, "notifications-root-v2", StringComparison.Ordinal) || string.Equals(query.FolderId, "notifications-root-v1", StringComparison.Ordinal))
                return Task.FromResult(CreateNotificationItems());
            if (string.Equals(query.FolderId, SeriesRootFolderId, StringComparison.Ordinal))
            {
                _logger.Info("SMD-SERIES-NAV: Ebene=Serien | Modus=SonarrSucheUndMDBListZwischenkachel | FolderId={0} | DataVersion={1}",
                    query.FolderId, DataVersion);
                return Task.FromResult(CreateSeriesRootItems());
            }
            // The currently published series MDB-Listen entry uses a versioned ID.
            // Accept the previous ID as an alias for already cached client navigation.
            if (string.Equals(query.FolderId, CategoryMDBListSeriesRoot, StringComparison.Ordinal) || string.Equals(query.FolderId, "mdblist-series-lists-v1", StringComparison.Ordinal))
            {
                _logger.Info("SMD-SERIES-NAV: Ebene=MDBList-Zwischenkachel | Serienlisten werden geladen | FolderId={0}",
                    query.FolderId);
                return Task.Run(() => CreateMDBListSeriesFolders(cancellationToken), cancellationToken);
            }
            if (string.Equals(query.FolderId, OtherMovieListsFolderId, StringComparison.Ordinal))
            {
                _logger.Info("SMD-MOVIE-NAV: Ebene=SonstigeListen | Film-Entdeckungslisten werden geladen | FolderId={0} | DataVersion={1}",
                    query.FolderId, DataVersion);
                return Task.FromResult(CreateOtherMovieListItems());
            }
            if (string.Equals(query.FolderId, CategoryMDBListRoot, StringComparison.Ordinal) || string.Equals(query.FolderId, "mdblist-lists-v2", StringComparison.Ordinal))
                return Task.Run(() => CreateMDBListFolders(cancellationToken), cancellationToken);
            if (query.FolderId.StartsWith(MDBListFolderPrefix, StringComparison.Ordinal))
                return Task.Run(() => GetMDBListItems(query, cancellationToken), cancellationToken);
            if (query.FolderId.StartsWith(MDBListSeriesFolderPrefix, StringComparison.Ordinal))
                return Task.Run(() => GetMDBListSeriesItems(query, cancellationToken), cancellationToken);
            // Series are intentionally added as complete series only. Season/episode
            // browsing is a later enhancement; no individual episode actions exist here.
            // Emby exposes no Played/IsPlayed flag on ChannelItemInfo. With an empty
            // Series folder, the native UI may display its own watched indicator; do not
            // change FolderType here because Emby's native series metadata lookup depends on it.
            if (query.FolderId.StartsWith(SeriesItemFolderPrefix, StringComparison.Ordinal))
            {
                _logger.Info("SMD-SERIES-DETAIL-REQUEST: FolderId={0} | StartIndex={1} | Limit={2} | Result=0 | Reason=Serien werden in dieser Version ohne Staffel-/Episodenhierarchie bereitgestellt",
                    query.FolderId, query.StartIndex.GetValueOrDefault(), query.Limit.HasValue ? query.Limit.Value.ToString(CultureInfo.InvariantCulture) : "default");
                return Task.FromResult(new ChannelItemResult { Items = new List<ChannelItemInfo>(), TotalRecordCount = 0 });
            }
            var category = WikidataCategories.Concat(TraktCategories).FirstOrDefault(item =>
                string.Equals(item.Id, query.FolderId, StringComparison.Ordinal));
            if (category == null)
                return Task.FromResult(new ChannelItemResult { Items = new List<ChannelItemInfo>(), TotalRecordCount = 0 });
            return Task.Run(() => GetCategoryItems(category, query, cancellationToken), cancellationToken);
        }

        private ChannelItemResult CreateRootItems()
        {
            ReconcileLegacyMDBListArtworkItems();
            var items = new List<ChannelItemInfo>
            {
                new ChannelItemInfo
                {
                    Id = MoviesRootFolderId, Name = "Filme",
                    Overview = "Filmentdeckung mit IMDb/Wikidata, optional Trakt und deinen MDB-Listen. Bestandsabgleich, Übergabe und Radarr-Suche.",
                    Type = ChannelItemType.Folder, FolderType = ChannelFolderType.Container,
                    DateCreated = DateTimeOffset.UtcNow, DateModified = DateTimeOffset.UtcNow,
                    ForceUpdate = true,
                    ImageUrl = SmdArtworkUrls.GetArtworkUrl("nav-filme"),
                    ProviderIds = CreateSmdArtworkProviderIds("nav-filme")
                },
                new ChannelItemInfo
                {
                    Id = SeriesRootFolderId, Name = "Serien",
                    Overview = "Serienentdeckung mit Sonarr-Suche und deinen MDB-Listen. Bestandsabgleich und Übergabe kompletter Serien an Sonarr.",
                    Type = ChannelItemType.Folder, FolderType = ChannelFolderType.Container,
                    DateCreated = DateTimeOffset.UtcNow, DateModified = DateTimeOffset.UtcNow,
                    ForceUpdate = true,
                    ImageUrl = SmdArtworkUrls.GetArtworkUrl("nav-serien"),
                    ProviderIds = CreateSmdArtworkProviderIds("nav-serien")
                },
                new ChannelItemInfo
                {
                    Id = MixedMediaRootFolderId, Name = "Filme + Serien",
                    Overview = "Gemeinsamer MDBList-Bereich für reine Filmlisten, reine Serienlisten und gemischte Listen. SMD verwendet für jeden Eintrag unverändert die bestehende Film-/Radarr- oder Serien-/Sonarr-Verarbeitung.",
                    Type = ChannelItemType.Folder, FolderType = ChannelFolderType.Container,
                    DateCreated = DateTimeOffset.UtcNow, DateModified = DateTimeOffset.UtcNow,
                    ForceUpdate = true,
                    ImageUrl = SmdArtworkUrls.GetArtworkUrl("nav-filme-serien"),
                    ProviderIds = CreateSmdArtworkProviderIds("nav-filme-serien")
                },
                new ChannelItemInfo
                {
                    Id = MusicRootFolderId, Name = "Musik",
                    Overview = "Künstler über Lidarr suchen, den Lidarr-Bestand mit L/NEU kennzeichnen und ausgewählte Künstler über das Herz-Symbol vollständig an Lidarr übergeben. Kein Emby-Musikbestandsabgleich; keine Album- oder Songkacheln.",
                    Type = ChannelItemType.Folder, FolderType = ChannelFolderType.Container,
                    DateCreated = DateTimeOffset.UtcNow, DateModified = DateTimeOffset.UtcNow,
                    ForceUpdate = true,
                    ImageUrl = SmdArtworkUrls.GetArtworkUrl("nav-musik"),
                    ProviderIds = CreateSmdArtworkProviderIds("nav-musik")
                },
                new ChannelItemInfo
                {
                    Id = NotificationsRootFolderId, Name = "Benachrichtigungen",
                    Overview = "Die letzten 20 Statusmeldungen zu Film-, Serien- und Künstleraufträgen, die du ausdrücklich über Smart Media Discovery an Radarr, Sonarr oder Lidarr übergeben hast.",
                    Type = ChannelItemType.Folder, FolderType = ChannelFolderType.Container,
                    DateCreated = DateTimeOffset.UtcNow,
                    DateModified = GetLatestNotificationDate(),
                    ForceUpdate = true,
                    ImageUrl = SmdArtworkUrls.GetArtworkUrl("nav-benachrichtigungen"),
                    ProviderIds = CreateSmdArtworkProviderIds("nav-benachrichtigungen")
                },
                new ChannelItemInfo
                {
                    Id = AboutRootFolderId, Name = "Über Smart Media Discovery",
                    Overview = "Bedienungsanleitungen zu Einstellungen, Filmen, Serien, Musik, Filme + Serien, globaler Suche, Benachrichtigungen und technischen Hinweisen sowie den verwendeten Datenquellen.",
                    Type = ChannelItemType.Folder, FolderType = ChannelFolderType.Container,
                    DateCreated = DateTimeOffset.UtcNow, DateModified = DateTimeOffset.UtcNow,
                    ForceUpdate = true,
                    ImageUrl = SmdArtworkUrls.GetArtworkUrl("about-smd"),
                    ProviderIds = CreateSmdArtworkProviderIds("about-smd")
                }
            };
            return new ChannelItemResult { Items = items, TotalRecordCount = items.Count };
        }


        /// <summary>
        /// Removes only the legacy virtual MDBList channel folders that received fixed
        /// mdblist-root/mdblist-list artwork in SMD 6.0.5. Emby may retain the downloaded
        /// Primary image when a later ChannelItemInfo no longer supplies ImageUrl, so a
        /// cache-key bump alone is not enough to guarantee dynamic folder covers. The
        /// exact SmdArtwork markers make this migration narrow: local media and current
        /// navigation artwork are never selected. Emby recreates these virtual folders
        /// from the current channel response without a fixed image.
        /// </summary>
        private void ReconcileLegacyMDBListArtworkItems()
        {
            lock (LegacyMDBListArtworkCleanupLock)
            {
                if (_legacyMDBListArtworkCleanupCompleted) return;

                var removed = 0;
                var failed = 0;
                var examined = 0;
                try
                {
                    foreach (var legacyArtwork in new[] { "mdblist-root", "mdblist-list" })
                    {
                        var cachedItems = _libraryManager.GetItemList(new InternalItemsQuery
                        {
                            Recursive = true,
                            AnyProviderIdEquals = new List<KeyValuePair<string, string>>
                            {
                                new KeyValuePair<string, string>("SmdArtwork", legacyArtwork)
                            }
                        }) ?? Array.Empty<BaseItem>();

                        foreach (var item in cachedItems)
                        {
                            if (item == null || item.ProviderIds == null) continue;
                            string marker;
                            if (!item.ProviderIds.TryGetValue("SmdArtwork", out marker) ||
                                !string.Equals(marker, legacyArtwork, StringComparison.Ordinal))
                                continue;

                            examined++;
                            try
                            {
                                // These are virtual SMD channel entries, not files or items
                                // owned by Radarr, Sonarr, Lidarr or the user's media library.
                                _libraryManager.DeleteItem(item, new DeleteOptions
                                {
                                    DeleteFileLocation = false,
                                    DeleteFromExternalProvider = false
                                }, true);
                                removed++;
                                _logger.Info("SMD-ARTWORK-MIGRATION: Veralteter MDBList-Kanalordner entfernt | Titel={0} | Marker={1} | ItemId={2}",
                                    item.Name ?? "(ohne Titel)", legacyArtwork, item.Id);
                            }
                            catch (Exception ex)
                            {
                                failed++;
                                _logger.ErrorException("SMD-ARTWORK-MIGRATION: Alter MDBList-Kanalordner konnte nicht entfernt werden | Titel=" +
                                    (item.Name ?? "(ohne Titel)") + " | Marker=" + legacyArtwork + " | ItemId=" + item.Id, ex);
                            }
                        }
                    }

                    _legacyMDBListArtworkCleanupCompleted = failed == 0;
                    if (failed == 0)
                    {
                        _logger.Info("SMD-ARTWORK-MIGRATION: Legacy-Coverbereinigung abgeschlossen | Geprüft={0} | Entfernt={1} | Altmarker=mdblist-root,mdblist-list",
                            examined, removed);
                    }
                    else
                    {
                        _logger.Warn("SMD-ARTWORK-MIGRATION: Legacy-Coverbereinigung unvollständig; nächster Root-Aufruf versucht erneut | Geprüft={0} | Entfernt={1} | Fehler={2}",
                            examined, removed, failed);
                    }
                }
                catch (Exception ex)
                {
                    _logger.ErrorException("SMD-ARTWORK-MIGRATION: Legacy-Coverbereinigung fehlgeschlagen; nächster Root-Aufruf versucht erneut", ex);
                }
            }
        }

        private static DateTimeOffset GetLatestNotificationDate()
        {
            try
            {
                var latest = NotificationStore.GetRecentNotifications().FirstOrDefault();
                return latest == null ? DateTimeOffset.UtcNow : new DateTimeOffset(latest.CreatedUtc, TimeSpan.Zero);
            }
            catch { return DateTimeOffset.UtcNow; }
        }

        private ChannelItemResult CreateNotificationItems()
        {
            List<SmdNotificationRecord> notifications;
            try { notifications = NotificationStore.GetRecentNotifications(); }
            catch (Exception ex)
            {
                _logger.ErrorException("SMD-NOTIFY-CHANNEL: Benachrichtigungshistorie konnte nicht gelesen werden", ex);
                return CreateNoticeResult("smd-notifications-unavailable", "Benachrichtigungen nicht verfügbar",
                    "Der lokale Benachrichtigungsspeicher konnte nicht geladen werden. Details stehen im Emby-Serverlog.");
            }

            if (notifications.Count == 0)
                return CreateNoticeResult("smd-notifications-empty", "Noch keine Benachrichtigungen",
                    "Hier erscheinen die wichtigsten Ereignisse zu Filmen aus Radarr, Serien aus Sonarr und Künstlern aus Lidarr, die du über SMD übergibst.");

            var items = notifications.Select(notification =>
            {
                var timestamp = new DateTimeOffset(notification.CreatedUtc, TimeSpan.Zero)
                    .ToLocalTime().ToString("dd.MM.yyyy HH:mm", CultureInfo.GetCultureInfo("de-DE"));
                var statusLabel = NotificationPresentation.GetStatusLabel(notification);
                var detailText = NotificationPresentation.GetDetailText(notification);
                var badgeLabel = NotificationPresentation.GetTileBadgeLabel(
                    notification.Status, notification.Message, notification.Source);
                var overview = "STATUS: " + statusLabel + "\n" +
                    (string.IsNullOrWhiteSpace(detailText) ? string.Empty : detailText + "\n") +
                    timestamp + " Uhr | " + (notification.Source ?? "SMD");
                var providerIds = new ProviderIdDictionary
                {
                    ["SmdNotificationEvent"] = "1",
                    ["SmdNotificationId"] = notification.Id ?? string.Empty,
                    ["SmdNotificationTitle"] = notification.Title ?? "Unbekannter Inhalt",
                    ["SmdNotificationStatus"] = notification.Status ?? string.Empty,
                    ["SmdNotificationMessage"] = notification.Message ?? string.Empty,
                    ["SmdNotificationSource"] = notification.Source ?? string.Empty,
                    ["SmdNotificationBadge"] = badgeLabel ?? string.Empty,
                    ["SmdNotificationPosterUrl"] = notification.PosterUrl ?? string.Empty,
                    ["SmdNotificationRevision"] = notification.CreatedUtc.Ticks.ToString(CultureInfo.InvariantCulture),
                    ["SmdNotificationTimestamp"] = timestamp + " Uhr"
                };
                var hasPoster = !string.IsNullOrWhiteSpace(notification.PosterUrl);
                var isLidarrNotification = string.Equals(notification.Source, "Lidarr", StringComparison.OrdinalIgnoreCase);
                var notificationImageUrl = hasPoster
                    ? notification.PosterUrl.Trim()
                    : (isLidarrNotification ? SmdArtworkUrls.GetFallbackPhotoUrl() : SmdArtworkUrls.GetFallbackPosterUrl());
                if (!hasPoster)
                {
                    providerIds["SmdFallbackArtwork"] = isLidarrNotification ? "2" : "1";
                    _logger.Info("SMD-ARTWORK-IMAGEURL: Benachrichtigungs-Fallback zugewiesen | Titel={0} | Quelle={1} | Asset={2}",
                        notification.Title ?? "-", notification.Source ?? "-", isLidarrNotification ? "smd-fallback-photo.png" : "smd-fallback-poster.png");
                }
                return new ChannelItemInfo
                {
                    // A status change produces a new revision-specific Emby item ID.
                    // This forces Emby clients to request the new cover URL instead of
                    // reusing an image tag cached for the previous status revision.
                    Id = "smd-notification-" + notification.Id + "-" +
                        notification.CreatedUtc.Ticks.ToString(CultureInfo.InvariantCulture),
                    Name = string.IsNullOrWhiteSpace(notification.Title) ? "Unbekannter Inhalt" : notification.Title.Trim(),
                    Overview = overview,
                    // A notification is an event record, not a movie. Photo media keeps
                    // Emby from invoking Movie/TMDb metadata providers for this entry.
                    Type = ChannelItemType.Media,
                    MediaType = ChannelMediaType.Photo,
                    DateCreated = new DateTimeOffset(notification.CreatedUtc, TimeSpan.Zero),
                    DateModified = new DateTimeOffset(notification.CreatedUtc, TimeSpan.Zero),
                    ImageUrl = notificationImageUrl,
                    ForceUpdate = true,
                    ProviderIds = providerIds
                };
            }).ToList();

            _logger.Info("SMD-NOTIFY-CHANNEL: Ereigniseinträge geladen | Anzahl={0} | Medientyp=Photo | Poster mit URL={1} | Sortierung=Neueste zuerst",
                items.Count, items.Count(x => x.ImageUrl != null));
            foreach (var notification in notifications.Where(x => string.Equals(x.Source, "Sonarr", StringComparison.OrdinalIgnoreCase)))
            {
                _logger.Info("SMD-SONARR-BANNER: Kachel vorbereitet | Titel={0} | Status={1} | Banner={2} | Poster={3} | Meldung={4}",
                    notification.Title, notification.Status ?? "-",
                    NotificationPresentation.GetTileBadgeLabel(notification.Status, notification.Message, notification.Source),
                    string.IsNullOrWhiteSpace(notification.PosterUrl) ? "nein" : "ja", notification.Message ?? "-");
            }
            return new ChannelItemResult { Items = items, TotalRecordCount = items.Count };
        }

        private ChannelItemResult CreateSeriesRootItems()
        {
            var configuration = Plugin.Instance == null ? new PluginConfiguration() : Plugin.Instance.Configuration;
            var items = new List<ChannelItemInfo>();
            if (configuration.SonarrEnabled)
            {
                var latest = SonarrSearchResultStore.GetLatest();
                var folderModified = latest == null ? DateTimeOffset.UtcNow : new DateTimeOffset(latest.CreatedUtc, TimeSpan.Zero);
                var folderOverview = latest == null
                    ? "Sonarr-Suche auf Endgeräten: Metadaten dieser Kachel bearbeiten und den Suchbegriff im Feld ‚Sortierungstitel‘ speichern. Die Treffer erscheinen hier. Jede neue Suche ersetzt den bisherigen Inhalt."
                    : "Letzte Sonarr-Suche: ‚" + latest.Term + "‘ | Treffer: " + latest.Results.Count.ToString(CultureInfo.InvariantCulture) + ". Neue Suche: Metadaten dieser Kachel bearbeiten und den Suchbegriff im Feld ‚Sortierungstitel‘ ändern.";
                items.Add(new ChannelItemInfo
                {
                    Id = SonarrSearchFolderId,
                    Name = "Sonarr-Suche",
                    Overview = folderOverview,
                    Type = ChannelItemType.Folder, FolderType = ChannelFolderType.Container,
                    DateCreated = folderModified, DateModified = folderModified,
                    ForceUpdate = true,
                    ImageUrl = SmdArtworkUrls.GetArtworkUrl("nav-suche"),
                    ProviderIds = CreateSmdArtworkProviderIds("nav-suche")
                });
            }

            items.Add(new ChannelItemInfo
            {
                Id = CategoryMDBListSeriesRoot,
                Name = "MDB-Listen",
                Overview = "Deine konfigurierten MDB-Listen. Öffne diese Kachel, um die einzelnen Serienlisten aufzurufen.",
                Type = ChannelItemType.Folder, FolderType = ChannelFolderType.Container,
                DateCreated = DateTimeOffset.UtcNow, DateModified = DateTimeOffset.UtcNow,
                ForceUpdate = true, ImageUrl = SmdArtworkUrls.GetArtworkUrl("nav-mdblist"),
                ProviderIds = CreateSmdArtworkProviderIds("nav-mdblist")
            });
            return new ChannelItemResult { Items = items, TotalRecordCount = items.Count };
        }

        private ChannelItemResult CreateMusicRootItems()
        {
            var configuration = Plugin.Instance == null ? new PluginConfiguration() : Plugin.Instance.Configuration;
            var items = new List<ChannelItemInfo>();
            if (configuration.LidarrEnabled)
            {
                var latest = LidarrSearchResultStore.GetLatest();
                var modified = latest == null ? DateTimeOffset.UtcNow : new DateTimeOffset(latest.CreatedUtc, TimeSpan.Zero);
                var overview = latest == null
                    ? "Lidarr-Künstlersuche auf Endgeräten: Metadaten dieser Kachel bearbeiten und den Künstlernamen im Feld ‚Sortierungstitel‘ speichern. Die Treffer erscheinen hier. Jede neue Suche ersetzt den bisherigen Inhalt. Die Übergabe erfolgt über das Herz-Symbol."
                    : "Letzte Lidarr-Suche: ‚" + latest.Term + "‘ | Künstler: " + latest.Results.Count.ToString(CultureInfo.InvariantCulture) + ". Neue Suche: Metadaten dieser Kachel bearbeiten und den Suchbegriff im Feld ‚Sortierungstitel‘ ändern. Die Übergabe erfolgt über das Herz-Symbol.";
                items.Add(new ChannelItemInfo
                {
                    Id = LidarrSearchFolderId,
                    Name = "Lidarr-Suche",
                    Overview = overview,
                    Type = ChannelItemType.Folder,
                    FolderType = ChannelFolderType.Container,
                    DateCreated = modified,
                    DateModified = modified,
                    ForceUpdate = true,
                    ImageUrl = SmdArtworkUrls.GetArtworkUrl("nav-suche"),
                    ProviderIds = CreateSmdArtworkProviderIds("nav-suche")
                });
            }
            else
            {
                items.Add(new ChannelItemInfo
                {
                    Id = "notice-lidarr-not-configured",
                    Name = "Lidarr noch nicht eingerichtet",
                    Overview = "Aktiviere Lidarr in den SMD-Einstellungen und hinterlege URL sowie API-Key. Anschließend erscheint hier die Kachel Lidarr-Suche.",
                    Type = ChannelItemType.Folder,
                    FolderType = ChannelFolderType.Container,
                    DateCreated = DateTimeOffset.UtcNow,
                    DateModified = DateTimeOffset.UtcNow,
                    ImageUrl = SmdArtworkUrls.GetArtworkUrl("nav-suche"),
                    ProviderIds = CreateSmdArtworkProviderIds("nav-suche")
                });
            }
            _logger.Info("SMD-LIDARR-NAV: Ebene=Musik | Kacheln={0} | LidarrEnabled={1} | Unterkachel=Lidarr-Suche", items.Count, configuration.LidarrEnabled);
            return new ChannelItemResult { Items = items, TotalRecordCount = items.Count };
        }

        private ChannelItemResult CreateMovieRootItems()
        {
            var configuration = Plugin.Instance == null ? new PluginConfiguration() : Plugin.Instance.Configuration;
            var items = new List<ChannelItemInfo>();
            var latestSearch = RadarrSearchResultStore.GetLatest();
            if (configuration.RadarrEnabled)
            {
                var folderModified = latestSearch == null
                    ? DateTimeOffset.UtcNow
                    : new DateTimeOffset(latestSearch.CreatedUtc, TimeSpan.Zero);
                var folderOverview = latestSearch == null
                    ? "Radarr-Suche auf Endgeräten: Metadaten dieser Kachel bearbeiten und den Suchbegriff im Feld ‚Sortierungstitel‘ speichern. Die Treffer erscheinen hier. Jede neue Suche ersetzt den bisherigen Inhalt."
                    : "Letzte Radarr-Suche: ‚" + latestSearch.Term + "‘ | Treffer: " + latestSearch.Results.Count.ToString(CultureInfo.InvariantCulture) + ". Neue Suche: Metadaten dieser Kachel bearbeiten und den Suchbegriff im Feld ‚Sortierungstitel‘ ändern.";

                items.Add(new ChannelItemInfo
                {
                    Id = RadarrSearchFolderId,
                    Name = "Radarr-Suche",
                    Overview = folderOverview,
                    Type = ChannelItemType.Folder, FolderType = ChannelFolderType.Container,
                    DateCreated = folderModified,
                    DateModified = folderModified,
                    ForceUpdate = true,
                    ImageUrl = SmdArtworkUrls.GetArtworkUrl("nav-suche"),
                    ProviderIds = CreateSmdArtworkProviderIds("nav-suche")
                });
            }
            if (MDBListClient.ParseConfiguredLists(configuration.MDBListUrls).Count > 0)
            {
                items.Add(new ChannelItemInfo
                {
                    Id = CategoryMDBListRoot, Name = "MDB-Listen",
                    Overview = "Deine hinzugefügten MDB-Listen.",
                    Type = ChannelItemType.Folder, FolderType = ChannelFolderType.Container,
                    DateCreated = DateTimeOffset.UtcNow, DateModified = DateTimeOffset.UtcNow,
                    ForceUpdate = true, ImageUrl = SmdArtworkUrls.GetArtworkUrl("nav-mdblist"),
                    ProviderIds = CreateSmdArtworkProviderIds("nav-mdblist")
                });
            }

            items.Add(new ChannelItemInfo
            {
                Id = OtherMovieListsFolderId, Name = "Sonstige Listen",
                Overview = "Weitere Film-Entdeckungslisten: Bekannte Filme, Demnächst und Neue Filme. Diese bestehenden Listen bleiben verfügbar, werden aber nicht mehr aktiv weiterentwickelt.",
                Type = ChannelItemType.Folder, FolderType = ChannelFolderType.Container,
                DateCreated = DateTimeOffset.UtcNow, DateModified = DateTimeOffset.UtcNow,
                ForceUpdate = true,
                ImageUrl = SmdArtworkUrls.GetArtworkUrl("nav-sonstige-listen"),
                ProviderIds = CreateSmdArtworkProviderIds("nav-sonstige-listen")
            });

            _logger.Info("SMD-MOVIE-NAV: Ebene=Filme | Kacheln={0} | RadarrEnabled={1} | MDBListListen={2} | SonstigeListen=true",
                items.Count, configuration.RadarrEnabled, MDBListClient.ParseConfiguredLists(configuration.MDBListUrls).Count);
            return new ChannelItemResult { Items = items, TotalRecordCount = items.Count };
        }

        private ChannelItemResult CreateOtherMovieListItems()
        {
            var configuration = Plugin.Instance == null ? new PluginConfiguration() : Plugin.Instance.Configuration;
            var categories = WikidataCategories.ToList();
            if (!string.IsNullOrWhiteSpace(configuration.TraktClientId))
                categories.AddRange(TraktCategories);

            var items = categories.Select(category => new ChannelItemInfo
            {
                Id = category.Id, Name = category.Name,
                Overview = category.Description + "\n\nCover-Badges: E = Emby · R = Radarr · E+R = beide · NEU = in keinem Bestand · E?/R? = Radarr nicht geprüft/erreichbar.",
                Type = ChannelItemType.Folder, FolderType = ChannelFolderType.Container,
                DateCreated = DateTimeOffset.UtcNow, DateModified = DateTimeOffset.UtcNow
            }).ToList();

            _logger.Info("SMD-MOVIE-NAV: Ebene=SonstigeListen | Kategorien={0} | TraktConfigured={1}",
                items.Count, !string.IsNullOrWhiteSpace(configuration.TraktClientId));
            return new ChannelItemResult { Items = items, TotalRecordCount = items.Count };
        }

        private ChannelItemResult GetRadarrSearchResults(InternalChannelItemQuery query, CancellationToken cancellationToken)
        {
            var snapshot = RadarrSearchResultStore.GetLatest();
            if (snapshot == null)
                return CreateNoticeResult("notice-radarr-search-not-started", "Noch keine Radarr-Suche",
                    "Starte eine Radarr-Suche. Die Treffer erscheinen hier und bleiben bis zur nächsten Suche erhalten.");
            if (snapshot.Results == null || snapshot.Results.Count == 0)
                return CreateNoticeResult("notice-radarr-search-empty", "Keine Radarr-Treffer",
                    "Radarr hat für ‚" + snapshot.Term + "‘ keine passenden Filme gefunden.");

            var configuration = Plugin.Instance == null ? new PluginConfiguration() : Plugin.Instance.Configuration;
            var presence = new MoviePresenceService(_libraryManager, _logger).CreateSnapshot(configuration, cancellationToken);
            var requestedCount = query.Limit.HasValue && query.Limit.Value > 0 ? Math.Min(query.Limit.Value, 50) : 50;
            var startIndex = Math.Max(0, query.StartIndex.GetValueOrDefault());
            var movies = snapshot.Results.Skip(startIndex).Take(requestedCount)
                .Select(RadarrSearchMovieMapper.ToDiscoveryMovie)
                .Where(x => x != null && !string.IsNullOrWhiteSpace(x.Title)).ToList();
            var items = movies.Select(movie => CreateMovieItem(movie, presence, "Radarr-Suche")).ToList();
            _logger.Info("SMD-RADARR-SEARCH-CHANNEL: FolderId={0} | SearchId={1} | Term={2} | StartIndex={3} | Treffer={4} | Gesamt={5} | DataVersion={6}",
                RadarrSearchFolderId, snapshot.SearchId, snapshot.Term, startIndex, items.Count, snapshot.Results.Count, DataVersion);
            return new ChannelItemResult { Items = items, TotalRecordCount = snapshot.Results.Count };
        }

        private ChannelItemResult GetSonarrSearchResults(InternalChannelItemQuery query, CancellationToken cancellationToken)
        {
            var snapshot = SonarrSearchResultStore.GetLatest();
            if (snapshot == null)
                return CreateNoticeResult("notice-sonarr-search-not-started", "Noch keine Sonarr-Suche",
                    "Starte eine Sonarr-Suche über den Sortierungstitel der Kachel. Die Treffer erscheinen hier und bleiben bis zur nächsten Suche erhalten.");
            if (snapshot.Results == null || snapshot.Results.Count == 0)
                return CreateNoticeResult("notice-sonarr-search-empty", "Keine Sonarr-Treffer",
                    "Sonarr hat für ‚" + snapshot.Term + "‘ keine passenden Serien gefunden.");

            var configuration = Plugin.Instance == null ? new PluginConfiguration() : Plugin.Instance.Configuration;
            var presence = new SeriesPresenceService(_libraryManager, _logger).CreateSnapshot(configuration, cancellationToken);
            var requestedCount = query.Limit.HasValue && query.Limit.Value > 0 ? Math.Min(query.Limit.Value, 50) : 50;
            var startIndex = Math.Max(0, query.StartIndex.GetValueOrDefault());
            var series = snapshot.Results.Skip(startIndex).Take(requestedCount)
                .Select(SonarrSearchMapper.ToDiscoverySeries)
                .Where(x => x != null && !string.IsNullOrWhiteSpace(x.Title)).ToList();
            var items = series.Select(item => CreateSeriesItem(item, presence, "sonarr-search")).ToList();
            _logger.Info("SMD-SONARR-SEARCH-CHANNEL: FolderId={0} | SearchId={1} | Term={2} | StartIndex={3} | Treffer={4} | Gesamt={5} | DataVersion={6}",
                SonarrSearchFolderId, snapshot.SearchId, snapshot.Term, startIndex, items.Count, snapshot.Results.Count, DataVersion);
            return new ChannelItemResult { Items = items, TotalRecordCount = snapshot.Results.Count };
        }

        private ChannelItemResult GetLidarrSearchResults(InternalChannelItemQuery query, CancellationToken cancellationToken)
        {
            var snapshot = LidarrSearchResultStore.GetLatest();
            if (snapshot == null)
                return CreateNoticeResult("notice-lidarr-search-not-started", "Noch keine Lidarr-Suche",
                    "Starte eine Lidarr-Künstlersuche über den Sortierungstitel der Kachel. Die Treffer erscheinen hier und bleiben bis zur nächsten Suche erhalten.");
            if (snapshot.Results == null || snapshot.Results.Count == 0)
                return CreateNoticeResult("notice-lidarr-search-empty", "Keine Lidarr-Treffer",
                    "Lidarr hat für ‚" + snapshot.Term + "‘ keine passenden Künstler gefunden.");

            var configuration = Plugin.Instance == null ? new PluginConfiguration() : Plugin.Instance.Configuration;
            LidarrPresenceSnapshot presence;
            try
            {
                presence = new LidarrPresenceService(_logger).CreateSnapshot(configuration, cancellationToken);
                if (!presence.Available)
                    throw new InvalidOperationException("Lidarr-Bestand ist aktuell nicht verfügbar; Statuskennzeichen können nicht zuverlässig bestimmt werden.");
            }
            catch (Exception ex)
            {
                _logger.ErrorException("SMD-LIDARR-SEARCH-CHANNEL: Lidarr-Bestand konnte nicht geprüft werden | SearchId=" + snapshot.SearchId, ex);
                return CreateNoticeResult("notice-lidarr-presence-unavailable", "Lidarr-Bestand nicht verfügbar",
                    "Die Künstler wurden gefunden, aber der Lidarr-Bestand konnte gerade nicht geprüft werden. Deshalb werden keine möglicherweise falschen L/NEU-Kennzeichen angezeigt. Details stehen im Emby-Serverlog.");
            }

            var requestedCount = query.Limit.HasValue && query.Limit.Value > 0 ? Math.Min(query.Limit.Value, 50) : 50;
            var startIndex = Math.Max(0, query.StartIndex.GetValueOrDefault());
            var artists = snapshot.Results.Skip(startIndex).Take(requestedCount)
                .Select(LidarrArtistMapper.ToDiscoveryArtist)
                .Where(x => x != null && !string.IsNullOrWhiteSpace(x.ArtistName)).ToList();
            var items = artists.Select(artist => CreateLidarrArtistItem(artist, presence)).ToList();
            _logger.Info("SMD-LIDARR-SEARCH-CHANNEL: FolderId={0} | SearchId={1} | Term={2} | StartIndex={3} | Künstler={4} | Gesamt={5} | Vorhanden={6} | NEU={7} | DataVersion={8}",
                LidarrSearchFolderId, snapshot.SearchId, snapshot.Term, startIndex, items.Count, snapshot.Results.Count,
                artists.Count(presence.IsPresent), artists.Count(x => !presence.IsPresent(x)), DataVersion);
            return new ChannelItemResult { Items = items, TotalRecordCount = snapshot.Results.Count };
        }

        private ChannelItemInfo CreateLidarrArtistItem(DiscoveryArtist artist, LidarrPresenceSnapshot presence)
        {
            var isPresent = presence.IsPresent(artist);
            var statusCode = isPresent ? "L" : "NEW";
            var mbid = LidarrPresenceService.NormalizeMusicBrainzId(artist.ForeignArtistId);
            var itemKey = !string.IsNullOrWhiteSpace(mbid)
                ? mbid.ToLowerInvariant()
                : LidarrPresenceService.NormalizeName(artist.ArtistName);
            if (string.IsNullOrWhiteSpace(itemKey)) itemKey = Guid.NewGuid().ToString("N");
            var providerIds = new ProviderIdDictionary
            {
                ["SmdLidarrArtist"] = "1",
                ["SmdLidarrPresence"] = statusCode,
                ["SmdLidarrMusicBrainzId"] = mbid,
                ["SmdLidarrPosterUrl"] = artist.ImageUrl ?? string.Empty
            };
            if (!string.IsNullOrWhiteSpace(mbid)) providerIds["MusicBrainzArtist"] = mbid;
            if (string.IsNullOrWhiteSpace(artist.ImageUrl)) providerIds["SmdFallbackArtwork"] = "2";

            var overviewParts = new List<string>();
            if (!string.IsNullOrWhiteSpace(artist.ArtistType)) overviewParts.Add("Typ: " + artist.ArtistType.Trim());
            if (!string.IsNullOrWhiteSpace(artist.Disambiguation)) overviewParts.Add(artist.Disambiguation.Trim());
            if (artist.Genres != null && artist.Genres.Count > 0)
                overviewParts.Add("Genres: " + string.Join(", ", artist.Genres.Where(x => !string.IsNullOrWhiteSpace(x)).Take(8)));
            if (!string.IsNullOrWhiteSpace(artist.Overview)) overviewParts.Add(artist.Overview.Trim());
            overviewParts.Add(isPresent ? "Bereits in Lidarr vorhanden (L)." : "Noch nicht in Lidarr vorhanden (NEU). Über das Herz-Symbol kann der Künstler vollständig an Lidarr übergeben werden.");

            _logger.Info("SMD-LIDARR-ITEM: Künstler={0} | MusicBrainz={1} | Status={2} | EmbyAbgleich=aus | ItemType=Media | MediaType=Photo | HeartHandoff=true",
                artist.ArtistName, string.IsNullOrWhiteSpace(mbid) ? "-" : mbid, statusCode);
            if (string.IsNullOrWhiteSpace(artist.ImageUrl))
                _logger.Info("SMD-ARTWORK-IMAGEURL: Künstler-Fallback zugewiesen | Künstler={0} | Asset=smd-fallback-photo.png", artist.ArtistName);
            return new ChannelItemInfo
            {
                Id = LidarrArtistItemPrefix + Uri.EscapeDataString(itemKey),
                Name = artist.ArtistName.Trim(),
                OriginalTitle = string.IsNullOrWhiteSpace(artist.SortName) ? null : artist.SortName.Trim(),
                Overview = string.Join("\n\n", overviewParts),
                // Artists are standalone information cards, not browsable MusicArtist folders.
                // Photo media gives Emby a detail view and a native favorite control without
                // pretending that SMD provides albums or playable tracks.
                Type = ChannelItemType.Media,
                MediaType = ChannelMediaType.Photo,
                Genres = (artist.Genres ?? new List<string>()).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                ImageUrl = !string.IsNullOrWhiteSpace(artist.ImageUrl) ? artist.ImageUrl.Trim() : SmdArtworkUrls.GetFallbackPhotoUrl(),
                DateCreated = DateTimeOffset.UtcNow,
                DateModified = DateTimeOffset.UtcNow,
                ForceUpdate = true,
                ProviderIds = providerIds
            };
        }

        private static ProviderIdDictionary CreateSmdArtworkProviderIds(string artworkKind)
        {
            var providerIds = new ProviderIdDictionary();
            providerIds["SmdArtwork"] = artworkKind;
            return providerIds;
        }

        private ChannelItemResult CreateMDBListFolders(CancellationToken cancellationToken)
        {
            var configuration = Plugin.Instance == null ? new PluginConfiguration() : Plugin.Instance.Configuration;
            var lists = MDBListClient.ParseConfiguredLists(configuration.MDBListUrls);
            var apiKey = (configuration.MDBListApiKey ?? string.Empty).Trim();
            var items = new List<ChannelItemInfo>();
            foreach (var list in lists)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!string.IsNullOrWhiteSpace(apiKey))
                {
                    try { MDBListClient.GetListMetadata(list, apiKey, cancellationToken); }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex)
                    {
                        _logger.ErrorException("SMD-MDBLIST: Metadaten für Liste '" + list.CanonicalUrl + "' konnten nicht geladen werden.", ex);
                    }
                }
                var label = list.Name ?? (list.Slug ?? string.Empty).Replace('-', ' ');
                var owner = string.IsNullOrWhiteSpace(list.UserName) ? list.Username : list.UserName;
                items.Add(new ChannelItemInfo
                {
                    Id = MDBListFolderPrefix + list.FolderKey,
                    Name = label,
                    Overview = list.IsOfficial ? "Offizielle Filmliste von MDBList. Die Liste wird von MDBList gepflegt." : "Filme aus der MDBList von " + owner + ".",
                    Type = ChannelItemType.Folder,
                    FolderType = ChannelFolderType.Container,
                    DateCreated = DateTimeOffset.UtcNow,
                    DateModified = DateTimeOffset.UtcNow,
                    ForceUpdate = true
                });
            }
            return new ChannelItemResult { Items = items, TotalRecordCount = items.Count };
        }

        private ChannelItemResult GetMDBListItems(InternalChannelItemQuery query, CancellationToken cancellationToken)
        {
            var configuration = Plugin.Instance == null ? new PluginConfiguration() : Plugin.Instance.Configuration;
            var folderKey = query.FolderId.Substring(MDBListFolderPrefix.Length);
            var list = MDBListClient.ParseConfiguredLists(configuration.MDBListUrls)
                .FirstOrDefault(x => string.Equals(x.FolderKey, folderKey, StringComparison.OrdinalIgnoreCase));
            if (list == null)
                return new ChannelItemResult { Items = new List<ChannelItemInfo>(), TotalRecordCount = 0 };

            var apiKey = (configuration.MDBListApiKey ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(apiKey))
                return CreateNoticeResult("notice-mdblist-key", "MDBList-API-Key fehlt",
                    "Trage deinen MDBList-API-Key in den Smart-Media-Discovery-Plugin-Einstellungen ein und aktualisiere anschließend den Kanal.");

            try
            {
                var startIndex = Math.Max(0, query.StartIndex.GetValueOrDefault());
                var requestedCount = query.Limit.HasValue && query.Limit.Value > 0 ? Math.Min(query.Limit.Value, 100) : PageSize;
                var response = MDBListClient.GetMovies(list, apiKey, (startIndex / PageSize) * PageSize, cancellationToken);
                if (response.Results == null || response.Results.Count == 0)
                {
                    if (startIndex == 0)
                        return CreateNoticeResult("notice-mdblist-empty-" + list.Slug, "Keine Filme in der Liste", "MDBList hat für diese Liste keine Filme geliefert.");
                    return new ChannelItemResult { Items = new List<ChannelItemInfo>(), TotalRecordCount = response.TotalResults };
                }

                var presence = new MoviePresenceService(_libraryManager, _logger).CreateSnapshot(configuration, cancellationToken);
                var skip = startIndex % PageSize;
                var source = "MDBList: " + (list.Name ?? list.Slug);
                var pageMovies = response.Results.Skip(skip).Take(requestedCount)
                    .Where(movie => movie != null && !string.IsNullOrWhiteSpace(movie.Title)).ToList();
                var posterCount = pageMovies.Count(movie => !string.IsNullOrWhiteSpace(movie.ImageUrl));
                _logger.Info("SMD-MDBLIST PAGE: Liste={0} | Filme={1} | Fallbackbeschreibungen={2} | PosterUrls={3} | OhnePosterUrl={4} | AppendToResponse=poster,description | Parser={5}",
                    list.Name ?? list.Slug, pageMovies.Count,
                    pageMovies.Count(movie => !string.IsNullOrWhiteSpace(movie.Overview)),
                    posterCount, pageMovies.Count - posterCount,
                    response.PosterExtractionDiagnostic ?? "keine Diagnose");
                var items = pageMovies.Select(movie => CreateMovieItem(movie, presence, source, list.FolderKey)).ToList();
                _metadataLanguageBridge.Schedule(items);
                return new ChannelItemResult { Items = items, TotalRecordCount = response.TotalResults };
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                _logger.ErrorException("SMD-MDBLIST: Liste '" + (list.Name ?? list.Slug) + "' konnte nicht geladen werden.", ex);
                return CreateNoticeResult("notice-mdblist-error-" + list.Slug, "MDBList-Liste konnte nicht geladen werden",
                    "Die MDBList-API konnte die Liste nicht abrufen. Prüfe API-Key und Listen-URL. Details stehen im Emby-Serverlog.");
            }
        }

        private ChannelItemResult CreateMDBListSeriesFolders(CancellationToken cancellationToken)
        {
            var configuration = Plugin.Instance == null ? new PluginConfiguration() : Plugin.Instance.Configuration;
            var lists = MDBListSeriesClient.ParseConfiguredLists(configuration.MDBListSeriesUrls);
            var apiKey = (configuration.MDBListApiKey ?? string.Empty).Trim();
            var items = new List<ChannelItemInfo>();
            _logger.Info("SMD-SERIES-NAV: Ebene=Serienlisten | KonfigurierteListen={0} | ApiKeyConfigured={1}", lists.Count, !string.IsNullOrWhiteSpace(apiKey));
            if (lists.Count == 0)
            {
                items.Add(new ChannelItemInfo
                {
                    Id = "notice-no-series-lists", Name = "Noch keine Serienlisten eingerichtet",
                    Overview = "Füge in den Plugin-Einstellungen unter ‚MDBList-Serienlisten‘ eine öffentliche Serienlisten-URL pro Zeile hinzu. Es werden keine festen Serienkategorien vorgegeben.",
                    Type = ChannelItemType.Folder, FolderType = ChannelFolderType.Container,
                    DateCreated = DateTimeOffset.UtcNow, DateModified = DateTimeOffset.UtcNow,
                    ForceUpdate = true
                });
                return new ChannelItemResult { Items = items, TotalRecordCount = items.Count };
            }
            foreach (var list in lists)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!string.IsNullOrWhiteSpace(apiKey))
                {
                    try { MDBListSeriesClient.GetListMetadata(list, apiKey, cancellationToken); }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex) { _logger.ErrorException("SMD-MDBLIST-SERIES: Metadaten für Liste '" + list.CanonicalUrl + "' konnten nicht geladen werden.", ex); }
                }
                var label = list.Name ?? (list.Slug ?? string.Empty).Replace('-', ' ');
                var owner = string.IsNullOrWhiteSpace(list.UserName) ? list.Username : list.UserName;
                items.Add(new ChannelItemInfo
                {
                    Id = MDBListSeriesFolderPrefix + list.FolderKey,
                    Name = label,
                    Overview = list.IsOfficial ? "Offizielle Serienliste von MDBList. Die Liste wird von MDBList gepflegt." : "Serien aus der MDBList von " + owner + ".",
                    Type = ChannelItemType.Folder, FolderType = ChannelFolderType.Container,
                    DateCreated = DateTimeOffset.UtcNow, DateModified = DateTimeOffset.UtcNow,
                    ForceUpdate = true
                });
                _logger.Info("SMD-SERIES-NAV: Serienliste bereit | Name={0} | FolderId={1} | Official={2} | ForceUpdate=true",
                    label, MDBListSeriesFolderPrefix + list.FolderKey, list.IsOfficial);
            }
            return new ChannelItemResult { Items = items, TotalRecordCount = items.Count };
        }

        private ChannelItemResult GetMDBListSeriesItems(InternalChannelItemQuery query, CancellationToken cancellationToken)
        {
            var configuration = Plugin.Instance == null ? new PluginConfiguration() : Plugin.Instance.Configuration;
            var folderKey = query.FolderId.Substring(MDBListSeriesFolderPrefix.Length);
            var startIndex = Math.Max(0, query.StartIndex.GetValueOrDefault());
            _logger.Info("SMD-SERIES-LIST-REQUEST: FolderId={0} | FolderKey={1} | StartIndex={2}",
                query.FolderId, folderKey, startIndex);
            var list = MDBListSeriesClient.ParseConfiguredLists(configuration.MDBListSeriesUrls)
                .FirstOrDefault(x => string.Equals(x.FolderKey, folderKey, StringComparison.OrdinalIgnoreCase));
            if (list == null)
            {
                _logger.Info("SMD-SERIES-LIST-NOT-FOUND: FolderKey={0} | ConfiguredLists={1}",
                    folderKey, MDBListSeriesClient.ParseConfiguredLists(configuration.MDBListSeriesUrls).Count);
                return new ChannelItemResult { Items = new List<ChannelItemInfo>(), TotalRecordCount = 0 };
            }

            var apiKey = (configuration.MDBListApiKey ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(apiKey))
                return CreateNoticeResult("notice-mdblist-series-key", "MDBList-API-Key fehlt",
                    "Trage deinen gemeinsamen MDBList-API-Key in den Plugin-Einstellungen ein und aktualisiere anschließend den Kanal.");

            try
            {
                var requestedCount = query.Limit.HasValue && query.Limit.Value > 0 ? Math.Min(query.Limit.Value, 100) : PageSize;
                var response = MDBListSeriesClient.GetShows(list, apiKey, (startIndex / PageSize) * PageSize, cancellationToken);
                _logger.Info("SMD-SERIES-LIST-RESPONSE: Liste={0} | FolderKey={1} | StartIndex={2} | ResultCount={3} | Total={4}",
                    list.Name ?? list.Slug, list.FolderKey, startIndex,
                    response.Results == null ? 0 : response.Results.Count, response.TotalResults);
                if (response.Results == null || response.Results.Count == 0)
                {
                    if (startIndex == 0)
                        return CreateNoticeResult("notice-mdblist-series-empty-" + list.Slug, "Keine Serien in der Liste", "MDBList hat für diese Liste keine Serien geliefert.");
                    return new ChannelItemResult { Items = new List<ChannelItemInfo>(), TotalRecordCount = response.TotalResults };
                }

                var presence = new SeriesPresenceService(_libraryManager, _logger).CreateSnapshot(configuration, cancellationToken);
                var skip = startIndex % PageSize;
                var pageSeries = response.Results.Skip(skip).Take(requestedCount)
                    .Where(series => series != null && !string.IsNullOrWhiteSpace(series.Title)).ToList();
                _logger.Info("SMD-MDBLIST SERIES PAGE: Liste={0} | Serien={1} | Fallbackbeschreibungen={2} | PosterUrls={3} | Parser={4}",
                    list.Name ?? list.Slug, pageSeries.Count,
                    pageSeries.Count(x => !string.IsNullOrWhiteSpace(x.Overview)),
                    pageSeries.Count(x => !string.IsNullOrWhiteSpace(x.ImageUrl)),
                    response.PosterExtractionDiagnostic ?? "keine Diagnose");
                var items = pageSeries.Select(series => CreateSeriesItem(series, presence, list.FolderKey)).ToList();
                _metadataLanguageBridge.Schedule(items);
                return new ChannelItemResult { Items = items, TotalRecordCount = response.TotalResults };
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                _logger.ErrorException("SMD-MDBLIST-SERIES: Liste '" + (list.Name ?? list.Slug) + "' konnte nicht geladen werden.", ex);
                return CreateNoticeResult("notice-mdblist-series-error-" + list.Slug, "MDBList-Serienliste konnte nicht geladen werden",
                    "Die MDBList-API konnte die Serienliste nicht abrufen. Prüfe API-Key und Listen-URL. Details stehen im Emby-Serverlog.");
            }
        }

        private ChannelItemResult CreateMDBListMixedFolders(CancellationToken cancellationToken)
        {
            var configuration = Plugin.Instance == null ? new PluginConfiguration() : Plugin.Instance.Configuration;
            var lists = MDBListMixedClient.ParseConfiguredLists(configuration.MDBListMixedUrls);
            var apiKey = (configuration.MDBListApiKey ?? string.Empty).Trim();
            var items = new List<ChannelItemInfo>();
            _logger.Info("SMD-MIXED-NAV: Filme+Serien | KonfigurierteListen={0} | ApiKeyConfigured={1}", lists.Count, !string.IsNullOrWhiteSpace(apiKey));

            if (lists.Count == 0)
            {
                items.Add(new ChannelItemInfo
                {
                    Id = "notice-no-mixed-lists", Name = "Noch keine MDBList-Listen eingerichtet",
                    Overview = "Füge in den SMD-Plugin-Einstellungen unter ‚MDBList – Filme + Serien‘ eine öffentliche MDBList-URL pro Zeile hinzu. Unterstützt werden reine Film-, reine Serien- und gemischte Listen.",
                    Type = ChannelItemType.Folder, FolderType = ChannelFolderType.Container,
                    DateCreated = DateTimeOffset.UtcNow, DateModified = DateTimeOffset.UtcNow, ForceUpdate = true
                });
                return new ChannelItemResult { Items = items, TotalRecordCount = items.Count };
            }

            foreach (var list in lists)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!string.IsNullOrWhiteSpace(apiKey))
                {
                    try { MDBListMixedClient.GetListMetadata(list, apiKey, cancellationToken); }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex)
                    {
                        _logger.ErrorException("SMD-MDBLIST-MIXED: Metadaten für Liste '" + list.CanonicalUrl + "' konnten nicht geladen werden.", ex);
                    }
                }
                var label = list.Name ?? (list.Slug ?? string.Empty).Replace('-', ' ');
                var owner = string.IsNullOrWhiteSpace(list.UserName) ? list.Username : list.UserName;
                items.Add(new ChannelItemInfo
                {
                    Id = MDBListMixedFolderPrefix + list.FolderKey,
                    Name = label,
                    Overview = list.IsOfficial
                        ? "Offizielle MDBList-Liste. Film- und Serieneinträge werden anhand ihres MDBList-Medientyps verarbeitet."
                        : "MDBList von " + owner + ". Filme und Serien können innerhalb derselben Liste vorkommen.",
                    Type = ChannelItemType.Folder, FolderType = ChannelFolderType.Container,
                    DateCreated = DateTimeOffset.UtcNow, DateModified = DateTimeOffset.UtcNow,
                    ForceUpdate = true
                });
                _logger.Info("SMD-MIXED-NAV: Gemischte MDBList bereit | Name={0} | FolderId={1} | Official={2}",
                    label, MDBListMixedFolderPrefix + list.FolderKey, list.IsOfficial);
            }
            return new ChannelItemResult { Items = items, TotalRecordCount = items.Count };
        }

        private ChannelItemResult GetMDBListMixedItems(InternalChannelItemQuery query, CancellationToken cancellationToken)
        {
            var configuration = Plugin.Instance == null ? new PluginConfiguration() : Plugin.Instance.Configuration;
            var folderKey = query.FolderId.Substring(MDBListMixedFolderPrefix.Length);
            var startIndex = Math.Max(0, query.StartIndex.GetValueOrDefault());
            var configuredLists = MDBListMixedClient.ParseConfiguredLists(configuration.MDBListMixedUrls);
            var list = configuredLists.FirstOrDefault(x => string.Equals(x.FolderKey, folderKey, StringComparison.OrdinalIgnoreCase));
            if (list == null)
            {
                _logger.Info("SMD-MIXED-LIST-NOT-FOUND: FolderKey={0} | ConfiguredLists={1}", folderKey, configuredLists.Count);
                return new ChannelItemResult { Items = new List<ChannelItemInfo>(), TotalRecordCount = 0 };
            }

            var apiKey = (configuration.MDBListApiKey ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(apiKey))
                return CreateNoticeResult("notice-mdblist-mixed-key", "MDBList-API-Key fehlt",
                    "Trage den gemeinsamen MDBList-API-Key in den SMD-Plugin-Einstellungen ein und aktualisiere anschließend den Kanal.");

            try
            {
                var requestedCount = query.Limit.HasValue && query.Limit.Value > 0 ? Math.Min(query.Limit.Value, PageSize) : PageSize;
                var response = MDBListMixedClient.GetItems(list, apiKey, (startIndex / PageSize) * PageSize, cancellationToken);
                var entries = response.Results ?? new List<MixedMDBListEntry>();
                _logger.Info("SMD-MIXED-LIST-RESPONSE: Liste={0} | FolderKey={1} | StartIndex={2} | Filme={3} | Serien={4} | Gesamt={5} | PosterParser={6}",
                    list.Name ?? list.Slug, folderKey, startIndex,
                    entries.Count(x => x.Movie != null), entries.Count(x => x.Series != null), response.TotalResults,
                    response.PosterExtractionDiagnostic ?? "keine Diagnose");

                if (entries.Count == 0)
                {
                    if (startIndex == 0)
                        return CreateNoticeResult("notice-mdblist-mixed-empty-" + list.FolderKey, "Keine Inhalte in der Liste",
                            "MDBList hat für diese Liste keine Film- oder Serieneinträge geliefert.");
                    return new ChannelItemResult { Items = new List<ChannelItemInfo>(), TotalRecordCount = response.TotalResults };
                }

                var pageEntries = entries.Skip(startIndex % PageSize).Take(requestedCount).ToList();
                var hasMovies = pageEntries.Any(x => x.Movie != null);
                var hasShows = pageEntries.Any(x => x.Series != null);
                MoviePresenceSnapshot moviePresence = hasMovies
                    ? new MoviePresenceService(_libraryManager, _logger).CreateSnapshot(configuration, cancellationToken)
                    : null;
                SeriesPresenceSnapshot seriesPresence = hasShows
                    ? new SeriesPresenceService(_libraryManager, _logger).CreateSnapshot(configuration, cancellationToken)
                    : null;

                var source = "MDBList: " + (list.Name ?? list.Slug) + " [" + list.FolderKey + "]";
                var items = new List<ChannelItemInfo>();
                foreach (var entry in pageEntries)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (entry.Movie != null)
                        items.Add(CreateMovieItem(entry.Movie, moviePresence, source, list.FolderKey));
                    else if (entry.Series != null)
                        items.Add(CreateSeriesItem(entry.Series, seriesPresence, list.FolderKey));
                }
                _logger.Info("SMD-MIXED-LIST-PAGE: Liste={0} | Einträge={1} | Filme={2} | Serien={3} | Reihenfolge=MDBList-Rank | Bestandslogik=Bestandene Film-/Serienpfade",
                    list.Name ?? list.Slug, items.Count, items.Count(x => x.ContentType == ChannelMediaContentType.Movie),
                    items.Count(x => x.FolderType == ChannelFolderType.Series));
                _metadataLanguageBridge.Schedule(items);
                return new ChannelItemResult { Items = items, TotalRecordCount = response.TotalResults };
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                _logger.ErrorException("SMD-MDBLIST-MIXED: Liste '" + (list.Name ?? list.Slug) + "' konnte nicht geladen werden.", ex);
                return CreateNoticeResult("notice-mdblist-mixed-error-" + list.Slug, "MDBList-Liste konnte nicht geladen werden",
                    "Die MDBList-API konnte die Liste nicht abrufen. Prüfe API-Key und Listen-URL. Details stehen im Emby-Serverlog.");
            }
        }

        private ChannelItemInfo CreateSeriesItem(DiscoverySeries series, SeriesPresenceSnapshot presence, string listFolderKey)
        {
            var year = series.Year.GetValueOrDefault();
            var embyReason = presence.ExplainEmbyMatch(series);
            var sonarrReason = presence.SonarrAvailable ? presence.ExplainSonarrMatch(series) : null;
            var statusCode = presence.GetPresenceCode(series);
            var status = presence.GetPresenceStatus(series);
            var providerIds = new ProviderIdDictionary();
            providerIds["SmdSeriesDiscovery"] = "1";
            providerIds["SmdSeriesPresence"] = statusCode;
            var isMDBListSeriesItem = !string.IsNullOrWhiteSpace(listFolderKey) &&
                !string.Equals(listFolderKey, "sonarr-search", StringComparison.OrdinalIgnoreCase);
            if (isMDBListSeriesItem) providerIds["SmdMDBList"] = "1";
            // Preserve the exact discovery poster on the virtual item. Emby's UserDataSaved
            // event later supplies this provider data to SeriesFavoriteEventProbe, which
            // carries it into the durable Sonarr notification history.
            if (string.IsNullOrWhiteSpace(series.ImageUrl))
                providerIds["SmdFallbackArtwork"] = "1";
            if (!string.IsNullOrWhiteSpace(series.ImageUrl))
            {
                providerIds["SmdSeriesPosterUrl"] = series.ImageUrl.Trim();
                if (series.Ids != null && series.Ids.Tvdb.HasValue && series.Ids.Tvdb.Value > 0)
                {
                    try
                    {
                        if (NotificationStore.UpdateSonarrPosterForTvdb(
                            series.Ids.Tvdb.Value.ToString(CultureInfo.InvariantCulture), series.ImageUrl.Trim()))
                        {
                            RadarrSearchResultStore.AdvanceDataVersion();
                            _logger.Info("SMD-SONARR-POSTER-REPAIR: Poster für vorhandene Benachrichtigung ergänzt | Titel={0} | TVDB={1}",
                                series.Title, series.Ids.Tvdb.Value);
                        }
                    }
                    catch (Exception posterRepairError)
                    {
                        _logger.ErrorException("SMD-SONARR-POSTER-REPAIR: Vorhandene Benachrichtigung konnte nicht aktualisiert werden | Titel=" + series.Title,
                            posterRepairError);
                    }
                }
            }
            if (series.Ids != null)
            {
                if (series.Ids.Tvdb.HasValue && series.Ids.Tvdb.Value > 0) providerIds["Tvdb"] = series.Ids.Tvdb.Value.ToString(CultureInfo.InvariantCulture);
                if (series.Ids.Tmdb.HasValue && series.Ids.Tmdb.Value > 0) providerIds["Tmdb"] = series.Ids.Tmdb.Value.ToString(CultureInfo.InvariantCulture);
                if (!string.IsNullOrWhiteSpace(series.Ids.Imdb)) providerIds["Imdb"] = series.Ids.Imdb.Trim();
            }
            var fallbackTitleKey = MoviePresenceService.CreateTitleYearKey(series.Title, year) ??
                "title-" + Uri.EscapeDataString((series.Title ?? string.Empty).Trim().ToLowerInvariant());
            var itemKey = !string.IsNullOrWhiteSpace(series.SourceId) ? series.SourceId : fallbackTitleKey;
            var itemId = (listFolderKey ?? "series-list") + "-" + itemKey;
            var embyDetail = presence.DescribeEmbyMatch(series);
            var sonarrDetail = presence.DescribeSonarrMatch(series);
            _logger.Info("SMD-SERIES-PRESENCE DECISION: Titel={0} | Jahr={1} | TVDB={2} | IMDb={3} | TMDb={4} | Status={5} | EmbyMatch={6} | EmbyItem={7} | SonarrMatch={8} | SonarrItem={9} | SonarrAvailable={10} | SonarrSnapshotStale={11} | SonarrSnapshotAgeSeconds={12}",
                series.Title, year, series.Ids == null || !series.Ids.Tvdb.HasValue ? "-" : series.Ids.Tvdb.Value.ToString(CultureInfo.InvariantCulture),
                series.Ids == null ? "-" : (series.Ids.Imdb ?? "-"),
                series.Ids == null || !series.Ids.Tmdb.HasValue ? "-" : series.Ids.Tmdb.Value.ToString(CultureInfo.InvariantCulture),
                status, embyReason ?? "kein Treffer", embyDetail ?? "-", sonarrReason ?? "kein Treffer", sonarrDetail ?? "-",
                presence.SonarrAvailable, presence.SonarrSnapshotStale, (int)presence.SonarrSnapshotAge.TotalSeconds);

            _logger.Info("SMD-SERIES-ITEM: Titel={0} | Jahr={1} | ItemId={2} | TVDB={3} | TMDb={4} | IMDb={5} | ImageUrl={6} | FolderType=Series | MediaType=Video | ForceUpdate=true | Status={7}",
                series.Title, year, SeriesItemFolderPrefix + itemId,
                series.Ids == null || !series.Ids.Tvdb.HasValue ? "-" : series.Ids.Tvdb.Value.ToString(CultureInfo.InvariantCulture),
                series.Ids == null || !series.Ids.Tmdb.HasValue ? "-" : series.Ids.Tmdb.Value.ToString(CultureInfo.InvariantCulture),
                series.Ids == null ? "-" : (series.Ids.Imdb ?? "-"),
                string.IsNullOrWhiteSpace(series.ImageUrl) ? "no" : "yes", status);
            if (string.IsNullOrWhiteSpace(series.ImageUrl))
                _logger.Info("SMD-ARTWORK-IMAGEURL: Serien-Fallback zugewiesen | Titel={0} | Asset=smd-fallback-poster.png", series.Title);
            return new ChannelItemInfo
            {
                Id = SeriesItemFolderPrefix + itemId,
                Name = series.Title.Trim(),
                OriginalTitle = string.IsNullOrWhiteSpace(series.OriginalTitle) ? null : series.OriginalTitle.Trim(),
                Overview = string.IsNullOrWhiteSpace(series.Overview) ? null : series.Overview,
                Type = ChannelItemType.Folder,
                FolderType = ChannelFolderType.Series,
                MediaType = ChannelMediaType.Video,
                ProductionYear = year > 0 ? (int?)year : null,
                CommunityRating = series.Rating > 0 ? (float?)series.Rating : null,
                ImageUrl = !string.IsNullOrWhiteSpace(series.ImageUrl) ? series.ImageUrl.Trim() : SmdArtworkUrls.GetFallbackPosterUrl(),
                DateCreated = DateTimeOffset.UtcNow,
                DateModified = DateTimeOffset.UtcNow,
                ForceUpdate = true,
                ProviderIds = providerIds
            };
        }

        private Task RefreshStoredMDBListFallbacksAsync()
        {
            return Task.Run(() =>
            {
                var configuration = Plugin.Instance == null ? new PluginConfiguration() : Plugin.Instance.Configuration;
                var apiKey = (configuration.MDBListApiKey ?? string.Empty).Trim();
                var hasApiKey = !string.IsNullOrWhiteSpace(apiKey);
                if (!hasApiKey)
                    _logger.Warn("SMD-METADATA-LANGUAGE: Kein MDBList-API-Key konfiguriert; vorhandene Kanal-Overviews werden ohne erneuten MDBList-Fallback lokalisiert.");

                var storedItems = _libraryManager.GetItemList(new InternalItemsQuery
                {
                    IncludeItemTypes = new[] { "Movie", "Series" },
                    Recursive = true,
                    IsVirtualItem = false
                }).Where(IsStoredMDBListItem).ToList();

                if (storedItems.Count == 0)
                {
                    _logger.Info("SMD-METADATA-LANGUAGE: Channelrefresh-Fallback: Keine gespeicherten MDBList-Eintraege vorhanden.");
                    return;
                }

                var storedMovieIds = new HashSet<string>(
                    storedItems.Where(x => string.Equals(x.GetType().Name, "Movie", StringComparison.Ordinal))
                        .Select(x => x.ExternalId), StringComparer.OrdinalIgnoreCase);
                var storedSeriesIds = new HashSet<string>(
                    storedItems.Where(x => string.Equals(x.GetType().Name, "Series", StringComparison.Ordinal))
                        .Select(x => x.ExternalId), StringComparer.OrdinalIgnoreCase);

                var scheduled = 0;
                var scheduledExternalIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var list in MDBListClient.ParseConfiguredLists(configuration.MDBListUrls))
                {
                    if (!hasApiKey) continue;
                    if (string.IsNullOrWhiteSpace(list.Name) || list.ItemCount <= 0)
                    {
                        try { MDBListClient.GetListMetadata(list, apiKey, CancellationToken.None); }
                        catch (Exception ex) { _logger.Warn("SMD-METADATA-LANGUAGE: MDBList-Listenname konnte fuer Fallback-Zuordnung nicht geladen werden | Slug={0} | Fehler={1}", list.Slug, ex.Message); }
                    }
                    var currentPrefix = "mdblist-" + (list.FolderKey ?? string.Empty).Trim().ToLowerInvariant() + "-movie-";
                    var legacySource = "MDBList: " + (list.Name ?? list.Slug);
                    var legacyPrefix = legacySource.ToLowerInvariant() + "-movie-";
                    var targets = new HashSet<string>(storedMovieIds.Where(id =>
                        id.StartsWith(currentPrefix, StringComparison.OrdinalIgnoreCase) ||
                        id.StartsWith(legacyPrefix, StringComparison.OrdinalIgnoreCase)), StringComparer.OrdinalIgnoreCase);
                    if (targets.Count == 0) continue;

                    try
                    {
                        var offset = 0;
                        var total = int.MaxValue;
                        while (targets.Count > 0 && offset < total)
                        {
                            var response = MDBListClient.GetMovies(list, apiKey, offset, CancellationToken.None);
                            var results = response.Results ?? new List<DiscoveryMovie>();
                            if (results.Count == 0) break;

                            var matches = new List<ChannelItemInfo>();
                            foreach (var movie in results)
                            {
                                if (movie == null || string.IsNullOrWhiteSpace(movie.Title)) continue;
                                var itemKey = GetMDBListMovieItemKey(movie);
                                var currentId = currentPrefix + itemKey;
                                var legacyId = legacyPrefix + itemKey;
                                var overview = string.IsNullOrWhiteSpace(movie.Overview) ? null : movie.Overview;

                                if (targets.Remove(currentId))
                                {
                                    matches.Add(new ChannelItemInfo
                                    {
                                        Id = currentId,
                                        Name = movie.Title.Trim(),
                                        Overview = overview,
                                        Type = ChannelItemType.Media,
                                        MediaType = ChannelMediaType.Video,
                                        ContentType = ChannelMediaContentType.Movie
                                    });
                                }

                                if (targets.Remove(legacyId))
                                {
                                    matches.Add(new ChannelItemInfo
                                    {
                                        Id = legacyId,
                                        Name = movie.Title.Trim(),
                                        Overview = overview,
                                        Type = ChannelItemType.Media,
                                        MediaType = ChannelMediaType.Video,
                                        ContentType = ChannelMediaContentType.Movie
                                    });
                                }
                            }

                            if (matches.Count > 0)
                            {
                                _metadataLanguageBridge.Schedule(matches);
                                foreach (var match in matches) scheduledExternalIds.Add(match.Id);
                                scheduled += matches.Count;
                            }

                            total = response.TotalResults > 0 ? response.TotalResults : Math.Max(offset + results.Count, list.ItemCount);
                            offset += results.Count;
                        }

                        if (targets.Count > 0)
                            _logger.Warn("SMD-METADATA-LANGUAGE: MDBList-Filmfallback nicht fuer alle gespeicherten Eintraege gefunden | Liste={0} | Offen={1}",
                                list.Name ?? list.Slug, targets.Count);
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex)
                    {
                        _logger.ErrorException("SMD-METADATA-LANGUAGE: Filmfallback konnte nicht von MDBList geladen werden | Liste=" + (list.Name ?? list.Slug), ex);
                    }
                }

                foreach (var list in MDBListSeriesClient.ParseConfiguredLists(configuration.MDBListSeriesUrls))
                {
                    if (!hasApiKey) continue;
                    if (string.IsNullOrWhiteSpace(list.Name) || list.ItemCount <= 0)
                    {
                        try { MDBListSeriesClient.GetListMetadata(list, apiKey, CancellationToken.None); }
                        catch (Exception ex) { _logger.Warn("SMD-METADATA-LANGUAGE: MDBList-Serienlistenname konnte fuer Fallback-Zuordnung nicht geladen werden | Slug={0} | Fehler={1}", list.Slug, ex.Message); }
                    }
                    var prefix = SeriesItemFolderPrefix + (list.FolderKey ?? string.Empty) + "-";
                    var targets = new HashSet<string>(storedSeriesIds.Where(id =>
                        id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)), StringComparer.OrdinalIgnoreCase);
                    if (targets.Count == 0) continue;

                    try
                    {
                        var offset = 0;
                        var total = int.MaxValue;
                        while (targets.Count > 0 && offset < total)
                        {
                            var response = MDBListSeriesClient.GetShows(list, apiKey, offset, CancellationToken.None);
                            var results = response.Results ?? new List<DiscoverySeries>();
                            if (results.Count == 0) break;

                            var matches = new List<ChannelItemInfo>();
                            foreach (var series in results)
                            {
                                if (series == null || string.IsNullOrWhiteSpace(series.Title)) continue;
                                var externalId = GetMDBListSeriesExternalId(series, list.FolderKey);
                                if (!targets.Remove(externalId)) continue;

                                matches.Add(new ChannelItemInfo
                                {
                                    Id = externalId,
                                    Name = series.Title.Trim(),
                                    Overview = string.IsNullOrWhiteSpace(series.Overview) ? null : series.Overview,
                                    Type = ChannelItemType.Folder,
                                    FolderType = ChannelFolderType.Series,
                                    MediaType = ChannelMediaType.Video
                                });
                            }

                            if (matches.Count > 0)
                            {
                                _metadataLanguageBridge.Schedule(matches);
                                foreach (var match in matches) scheduledExternalIds.Add(match.Id);
                                scheduled += matches.Count;
                            }

                            total = response.TotalResults > 0 ? response.TotalResults : Math.Max(offset + results.Count, list.ItemCount);
                            offset += results.Count;
                        }

                        if (targets.Count > 0)
                            _logger.Warn("SMD-METADATA-LANGUAGE: MDBList-Serienfallback nicht fuer alle gespeicherten Eintraege gefunden | Liste={0} | Offen={1}",
                                list.Name ?? list.Slug, targets.Count);
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex)
                    {
                        _logger.ErrorException("SMD-METADATA-LANGUAGE: Serienfallback konnte nicht von MDBList geladen werden | Liste=" + (list.Name ?? list.Slug), ex);
                    }
                }

                foreach (var list in MDBListMixedClient.ParseConfiguredLists(configuration.MDBListMixedUrls))
                {
                    if (!hasApiKey) continue;
                    if (string.IsNullOrWhiteSpace(list.Name) || list.ItemCount <= 0)
                    {
                        try { MDBListMixedClient.GetListMetadata(list, apiKey, CancellationToken.None); }
                        catch (Exception ex) { _logger.Warn("SMD-METADATA-LANGUAGE: MDBList-Mixed-Listenname konnte fuer Fallback-Zuordnung nicht geladen werden | Slug={0} | Fehler={1}", list.Slug, ex.Message); }
                    }
                    var currentMoviePrefix = "mdblist-" + (list.FolderKey ?? string.Empty).Trim().ToLowerInvariant() + "-movie-";
                    var legacySource = ("MDBList: " + (list.Name ?? list.Slug) + " [" + list.FolderKey + "]").ToLowerInvariant();
                    var legacyMoviePrefix = legacySource + "-movie-";
                    var seriesPrefix = SeriesItemFolderPrefix + (list.FolderKey ?? string.Empty) + "-";
                    var movieTargets = new HashSet<string>(storedMovieIds.Where(id =>
                        id.StartsWith(currentMoviePrefix, StringComparison.OrdinalIgnoreCase) ||
                        id.StartsWith(legacyMoviePrefix, StringComparison.OrdinalIgnoreCase)), StringComparer.OrdinalIgnoreCase);
                    var seriesTargets = new HashSet<string>(storedSeriesIds.Where(id =>
                        id.StartsWith(seriesPrefix, StringComparison.OrdinalIgnoreCase)), StringComparer.OrdinalIgnoreCase);
                    if (movieTargets.Count == 0 && seriesTargets.Count == 0) continue;

                    try
                    {
                        var offset = 0;
                        var total = int.MaxValue;
                        while ((movieTargets.Count > 0 || seriesTargets.Count > 0) && offset < total)
                        {
                            var response = MDBListMixedClient.GetItems(list, apiKey, offset, CancellationToken.None);
                            var results = response.Results ?? new List<MixedMDBListEntry>();
                            if (results.Count == 0) break;

                            var matches = new List<ChannelItemInfo>();
                            foreach (var entry in results)
                            {
                                if (entry == null) continue;
                                if (entry.Movie != null && movieTargets.Count > 0)
                                {
                                    var itemKey = GetMDBListMovieItemKey(entry.Movie);
                                    var currentId = currentMoviePrefix + itemKey;
                                    var legacyId = legacyMoviePrefix + itemKey;
                                    var overview = string.IsNullOrWhiteSpace(entry.Movie.Overview) ? null : entry.Movie.Overview;

                                    if (movieTargets.Remove(currentId))
                                    {
                                        matches.Add(new ChannelItemInfo
                                        {
                                            Id = currentId,
                                            Name = entry.Movie.Title,
                                            Overview = overview,
                                            Type = ChannelItemType.Media,
                                            MediaType = ChannelMediaType.Video,
                                            ContentType = ChannelMediaContentType.Movie
                                        });
                                    }

                                    if (movieTargets.Remove(legacyId))
                                    {
                                        matches.Add(new ChannelItemInfo
                                        {
                                            Id = legacyId,
                                            Name = entry.Movie.Title,
                                            Overview = overview,
                                            Type = ChannelItemType.Media,
                                            ContentType = ChannelMediaContentType.Movie
                                        });
                                    }
                                }

                                if (entry.Series != null && seriesTargets.Count > 0)
                                {
                                    var externalId = GetMDBListSeriesExternalId(entry.Series, list.FolderKey);
                                    if (seriesTargets.Remove(externalId))
                                    {
                                        matches.Add(new ChannelItemInfo
                                        {
                                            Id = externalId,
                                            Name = entry.Series.Title,
                                            Overview = string.IsNullOrWhiteSpace(entry.Series.Overview) ? null : entry.Series.Overview,
                                            Type = ChannelItemType.Folder,
                                            FolderType = ChannelFolderType.Series,
                                            MediaType = ChannelMediaType.Video
                                        });
                                    }
                                }
                            }

                            if (matches.Count > 0)
                            {
                                _metadataLanguageBridge.Schedule(matches);
                                foreach (var match in matches) scheduledExternalIds.Add(match.Id);
                                scheduled += matches.Count;
                            }

                            total = response.TotalResults > 0 ? response.TotalResults : offset + results.Count;
                            offset += results.Count;
                        }

                        if (movieTargets.Count > 0 || seriesTargets.Count > 0)
                            _logger.Warn("SMD-METADATA-LANGUAGE: Gemischter MDBList-Fallback nicht fuer alle gespeicherten Eintraege gefunden | Liste={0} | FilmeOffen={1} | SerienOffen={2}",
                                list.Name ?? list.Slug, movieTargets.Count, seriesTargets.Count);
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex)
                    {
                        _logger.ErrorException("SMD-METADATA-LANGUAGE: Gemischter Fallback konnte nicht von MDBList geladen werden | Liste=" + (list.Name ?? list.Slug), ex);
                    }
                }

                var fallbackOnly = new List<ChannelItemInfo>();
                foreach (var item in storedItems)
                {
                    if (scheduledExternalIds.Contains(item.ExternalId)) continue;

                    if (string.Equals(item.GetType().Name, "Movie", StringComparison.Ordinal))
                    {
                        fallbackOnly.Add(new ChannelItemInfo
                        {
                            Id = item.ExternalId,
                            Name = item.Name,
                            Overview = item.Overview,
                            Type = ChannelItemType.Media,
                            MediaType = ChannelMediaType.Video,
                            ContentType = ChannelMediaContentType.Movie
                        });
                    }
                    else if (string.Equals(item.GetType().Name, "Series", StringComparison.Ordinal))
                    {
                        fallbackOnly.Add(new ChannelItemInfo
                        {
                            Id = item.ExternalId,
                            Name = item.Name,
                            Overview = item.Overview,
                            Type = ChannelItemType.Folder,
                            FolderType = ChannelFolderType.Series,
                            MediaType = ChannelMediaType.Video
                        });
                    }
                }

                if (fallbackOnly.Count > 0)
                {
                    _metadataLanguageBridge.Schedule(fallbackOnly);
                    scheduled += fallbackOnly.Count;
                }

                _logger.Info("SMD-METADATA-LANGUAGE: MDBList-Fallbacks nach Channelrefresh geladen | GespeicherteEintraege={0} | MDBListFallbacks={1} | SprachrefreshEingeplant={2}",
                    storedItems.Count, scheduledExternalIds.Count, scheduled);
            });
        }

        private bool IsStoredMDBListItem(BaseItem item)
        {
            if (item == null || item.ProviderIds == null || string.IsNullOrWhiteSpace(item.ExternalId))
                return false;

            string marker;
            if (item.ProviderIds.TryGetValue("SmdMDBList", out marker) && string.Equals(marker, "1", StringComparison.Ordinal))
                return true;

            string discoveryMarker;
            if (string.Equals(item.GetType().Name, "Movie", StringComparison.Ordinal) &&
                item.ProviderIds.TryGetValue("SmdDiscovery", out discoveryMarker) &&
                string.Equals(discoveryMarker, "1", StringComparison.Ordinal) &&
                item.ExternalId.StartsWith("mdblist", StringComparison.OrdinalIgnoreCase))
                return true;

            if (string.Equals(item.GetType().Name, "Series", StringComparison.Ordinal) &&
                item.ProviderIds.TryGetValue("SmdSeriesDiscovery", out discoveryMarker) &&
                string.Equals(discoveryMarker, "1", StringComparison.Ordinal) &&
                item.ExternalId.StartsWith(SeriesItemFolderPrefix, StringComparison.OrdinalIgnoreCase) &&
                !item.ExternalId.StartsWith(SeriesItemFolderPrefix + "sonarr-search-", StringComparison.OrdinalIgnoreCase))
                return true;

            return false;
        }

        private static string GetMDBListMovieItemKey(DiscoveryMovie movie)
        {
            if (movie == null) return string.Empty;
            if (movie.SourceRank.HasValue && movie.Ids != null && !string.IsNullOrWhiteSpace(movie.Ids.Imdb))
                return "imdb-" + movie.Ids.Imdb;
            if (!string.IsNullOrWhiteSpace(movie.SourceId))
                return movie.SourceId;
            if (movie.Ids != null && movie.Ids.Trakt > 0)
                return movie.Ids.Trakt.ToString(CultureInfo.InvariantCulture);
            return "mdblist-" + Guid.NewGuid().ToString("N");
        }

        private static string GetMDBListSeriesExternalId(DiscoverySeries series, string listFolderKey)
        {
            var year = series.Year.GetValueOrDefault();
            var fallbackTitleKey = MoviePresenceService.CreateTitleYearKey(series.Title, year) ??
                "title-" + Uri.EscapeDataString((series.Title ?? string.Empty).Trim().ToLowerInvariant());
            var itemKey = !string.IsNullOrWhiteSpace(series.SourceId) ? series.SourceId : fallbackTitleKey;
            return SeriesItemFolderPrefix + (listFolderKey ?? "series-list") + "-" + itemKey;
        }

        private ChannelItemResult GetCategoryItems(ChannelCategory category, InternalChannelItemQuery query, CancellationToken cancellationToken)
        {
            var configuration = Plugin.Instance == null ? new PluginConfiguration() : Plugin.Instance.Configuration;
            var startIndex = Math.Max(0, query.StartIndex.GetValueOrDefault());
            var requestedCount = query.Limit.HasValue && query.Limit.Value > 0 ? Math.Min(query.Limit.Value, 100) : PageSize;
            var presence = new MoviePresenceService(_libraryManager, _logger).CreateSnapshot(configuration, cancellationToken);

            try
            {
                DiscoveryResponse response;
                string source;
                if (category.Id.StartsWith("wikidata-", StringComparison.Ordinal))
                {
                    response = WikidataClient.GetMovies(category.Id, startIndex, cancellationToken);
                    source = string.Equals(category.Id, CategoryNotable, StringComparison.Ordinal)
                        ? "IMDb Top 100 + Wikidata" : "Wikidata";
                }
                else
                {
                    var clientId = (configuration.TraktClientId ?? string.Empty).Trim();
                    if (string.IsNullOrWhiteSpace(clientId))
                        return CreateNoticeResult("notice-trakt-not-configured", "Trakt ist nicht eingerichtet",
                            "Trakt ist eine optionale Datenquelle. Die drei Wikidata-Kategorien funktionieren unabhängig davon.");
                    var page = (startIndex / 20) + 1;
                    response = TraktClient.GetDiscoverPage(clientId, category.Id, page, cancellationToken);
                    source = "Trakt";
                }

                if (response.UsedBundledFallback)
                    _logger.Info("SMD-DISCOVERY FALLBACK: Quelle={0} | Kategorie={1} | Wikidata war nicht erreichbar; die lokale IMDb-Top-100-Liste wird verwendet.", source, category.Id);
                else if (response.IsStale)
                    _logger.Info("SMD-DISCOVERY STALE CACHE: Quelle={0} | Kategorie={1} | Es wird vorübergehend der letzte erfolgreiche Datenstand verwendet.", source, category.Id);
                if (response.UsedFallbackQuery)
                    _logger.Info("SMD-DISCOVERY FALLBACK QUERY: Kategorie={0} | Die vereinfachte Wikidata-Abfrage mit Posterfeldern P3383/P18 hat die Vorschläge geliefert; einzelne Cover fehlen nur, wenn Wikidata kein Bild bereitstellt.", category.Id);
                if (response.SkippedUnnamedTitles > 0)
                    _logger.Info("SMD-DISCOVERY: {0} Wikidata-Einträge ohne gültigen Filmtitel wurden übersprungen | Kategorie={1}.", response.SkippedUnnamedTitles, category.Id);

                var movies = response.Results ?? new List<DiscoveryMovie>();
                if (movies.Count == 0 && startIndex == 0)
                {
                    _logger.Info("SMD-DISCOVERY EMPTY: Quelle={0} | Kategorie={1} | Wikidata/Trakt lieferte 0 gültige Filme.", source, category.Id);
                    return CreateNoticeResult("notice-empty-" + category.Id, "Keine Filme gefunden",
                        source + " hat für diese Kategorie aktuell keine gültigen Filme geliefert. Details stehen im Emby-Serverlog.");
                }
                var skip = category.Id.StartsWith("wikidata-", StringComparison.Ordinal) ? startIndex % PageSize : startIndex % 20;
                var items = movies.Skip(skip).Take(requestedCount)
                    .Where(movie => movie != null && !string.IsNullOrWhiteSpace(movie.Title))
                    .Select(movie => CreateMovieItem(movie, presence, source)).ToList();
                var total = response.TotalResults;
                if (total < startIndex + items.Count) total = startIndex + items.Count;
                return new ChannelItemResult { Items = items, TotalRecordCount = total };
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                _logger.Info("SMD-DISCOVERY ERROR: Quelle '{0}' / Kategorie '{1}' konnte nicht geladen werden ({2}).", sourceName(category.Id), category.Id, ex.Message);
                return CreateNoticeResult("notice-source-error-" + category.Id, "Filmvorschläge konnten nicht geladen werden",
                    sourceName(category.Id) + " konnte nicht erreicht oder die Antwort nicht verarbeitet werden. Andere Kategorien bleiben davon unabhängig. Details stehen im Emby-Serverlog.");
            }
        }

        private ChannelItemInfo CreateMovieItem(DiscoveryMovie movie, MoviePresenceSnapshot presence, string source, string listFolderKey = null)
        {
            var year = movie.Year.GetValueOrDefault();
            var releaseDate = ParseDate(movie.Released);
            DiscoveryMovieRegistry.Register(movie);

            var embyReason = presence.ExplainEmbyMatch(movie);
            var radarrReason = presence.RadarrAvailable ? presence.ExplainRadarrMatch(movie) : null;
            var presenceCode = presence.GetPresenceCode(movie);
            var status = presence.GetPresenceStatus(movie);

            // The status is metadata, never part of Name. Emby's metadata providers
            // use Name for title searches; adding [NEU]/[E+R] here breaks TMDb/TVDB lookup.
            var displayTitle = BuildDisplayTitle(movie.Title, year);
            var isMDBListSource = source.StartsWith("MDBList:", StringComparison.OrdinalIgnoreCase);
            var hasMDBListFolderKey = isMDBListSource && !string.IsNullOrWhiteSpace(listFolderKey);

            // Emby's metadata providers remain responsible for title identity and plot.
            // A source poster is supplied only as a direct artwork fallback: MDBList's
            // own API poster field is requested explicitly, while Wikidata may already
            // provide a normalized Wikimedia image URL. This prevents otherwise empty
            // channel cards when Emby's asynchronous metadata lookup has no poster.
            var providerIds = new ProviderIdDictionary();
            providerIds["SmdDiscovery"] = "1";
            providerIds["SmdPresence"] = presenceCode;
            if (hasMDBListFolderKey) providerIds["SmdMDBList"] = "1";
            if (string.IsNullOrWhiteSpace(movie.ImageUrl))
                providerIds["SmdFallbackArtwork"] = "1";
            if (movie.Ids != null)
            {
                if (movie.Ids.Trakt > 0) providerIds["Trakt"] = movie.Ids.Trakt.ToString(CultureInfo.InvariantCulture);
                if (movie.Ids.Tmdb.HasValue && movie.Ids.Tmdb.Value > 0) providerIds["Tmdb"] = movie.Ids.Tmdb.Value.ToString(CultureInfo.InvariantCulture);
                if (!string.IsNullOrWhiteSpace(movie.Ids.Imdb)) providerIds["Imdb"] = movie.Ids.Imdb.Trim();
            }

            // IMDb IDs are the stable identity for the fixed ranked list, whether a
            // Wikidata match is available now or is added by a later metadata refresh.
            var itemId = movie.SourceRank.HasValue && movie.Ids != null && !string.IsNullOrWhiteSpace(movie.Ids.Imdb)
                ? "imdb-" + movie.Ids.Imdb
                : (!string.IsNullOrWhiteSpace(movie.SourceId) ? movie.SourceId :
                    (movie.Ids != null && movie.Ids.Trakt > 0 ? movie.Ids.Trakt.ToString(CultureInfo.InvariantCulture) : Guid.NewGuid().ToString("N")));
            // Mirror the series channel: the same title from two configured MDBList lists
            // must remain two distinct Emby channel items. Use the stable folder key, not
            // the display name, because different users can both have a list called "Latest Releases".
            var listItemKey = hasMDBListFolderKey ? listFolderKey.Trim().ToLowerInvariant() : null;
            var channelItemId = hasMDBListFolderKey
                ? "mdblist-" + listItemKey + "-movie-" + itemId
                : (movie.SourceRank.HasValue ? "imdbtop100" : source.ToLowerInvariant()) + "-movie-" + itemId;
            // Keep the existing refresh policy for other discovery sources. MDBList gets
            // its own one-time marker, keyed by list and title ID, so already cached items
            // receive the newly supplied description without resetting unrelated films.
            var metadataRefreshKey = hasMDBListFolderKey ? listItemKey + "-" + itemId : itemId;
            var metadataRefreshMarker = hasMDBListFolderKey ? "metadata-refresh-mdblist-v2" : "metadata-refresh-v48";
            var forceMetadataRefresh = ShouldRequestMetadataRefresh(metadataRefreshKey, metadataRefreshMarker);
            var embyDetail = presence.DescribeEmbyMatch(movie);
            var radarrDetail = presence.DescribeRadarrMatch(movie);
            _logger.Info(
                "SMD-PRESENCE DECISION: Titel={0} | Jahr={1} | IMDb={2} | TMDb={3} | Status={4} | EmbyMatch={5} | EmbyItem={6} | RadarrMatch={7} | RadarrItem={8} | RadarrAvailable={9} | RadarrSnapshotStale={10} | RadarrSnapshotAgeSeconds={11}",
                displayTitle, year, movie.Ids == null ? "-" : (movie.Ids.Imdb ?? "-"),
                movie.Ids == null || !movie.Ids.Tmdb.HasValue ? "-" : movie.Ids.Tmdb.Value.ToString(CultureInfo.InvariantCulture),
                status, embyReason ?? "kein Treffer", embyDetail ?? "-",
                radarrReason ?? "kein Treffer", radarrDetail ?? "-", presence.RadarrAvailable,
                presence.RadarrSnapshotStale, (int)presence.RadarrSnapshotAge.TotalSeconds);
            if (isMDBListSource)
            {
                _logger.Info("SMD-MDBLIST-MOVIE-ITEM: Titel={0} | ListFolderKey={1} | ItemId={2} | MDBListFallback={3} | ForceUpdate={4} | Metadatenmarker={5}",
                    displayTitle, listItemKey ?? "-", channelItemId,
                    string.IsNullOrWhiteSpace(movie.Overview) ? "fehlt" : "vorhanden",
                    forceMetadataRefresh, metadataRefreshMarker);
                _logger.Info("SMD-POSTER: Titel={0} | Quelle=MDBList | PosterUrl={1} | ChannelImageUrl={2} | TMDb={3}",
                    displayTitle,
                    string.IsNullOrWhiteSpace(movie.ImageUrl) ? "fehlt" : "vorhanden",
                    string.IsNullOrWhiteSpace(movie.ImageUrl) ? "nein" : "ja",
                    movie.Ids == null || !movie.Ids.Tmdb.HasValue ? "-" : movie.Ids.Tmdb.Value.ToString(CultureInfo.InvariantCulture));
            }
            if (string.IsNullOrWhiteSpace(movie.ImageUrl))
                _logger.Info("SMD-ARTWORK-IMAGEURL: Film-Fallback zugewiesen | Titel={0} | Quelle={1} | Asset=smd-fallback-poster.png",
                    displayTitle, source ?? "-");
            if (movie.Ids == null || (!movie.Ids.Tmdb.HasValue && string.IsNullOrWhiteSpace(movie.Ids.Imdb)))
                _logger.Info("SMD-METADATA: Kein TMDb-/IMDb-Identifier vorhanden; Embys Metadatenanbieter können den Film möglicherweise nicht eindeutig zuordnen | Titel={0} | Quelle={1} | SourceId={2}", displayTitle, source, movie.SourceId ?? "-");

            return new ChannelItemInfo
            {
                Id = channelItemId,
                Name = MoviePresenceService.StripDisplayYearSuffix(movie.Title, year),
                OriginalTitle = string.IsNullOrWhiteSpace(movie.OriginalTitle) ? null : MoviePresenceService.StripDisplayYearSuffix(movie.OriginalTitle, year),
                // MDBList supplies an immediate fallback; the language bridge subsequently
                // asks Emby's metadata providers for the server-preferred language.
                Overview = string.IsNullOrWhiteSpace(movie.Overview) ? null : movie.Overview,
                Type = ChannelItemType.Media,
                MediaType = ChannelMediaType.Video,
                ContentType = ChannelMediaContentType.Movie,
                ProductionYear = year > 0 ? (int?)year : null,
                PremiereDate = releaseDate,
                CommunityRating = movie.Rating > 0 ? (float?)movie.Rating : null,
                // Pass a source poster for all providers when available. Wikidata's
                // fallback query also asks for P3383/P18 so upcoming cards do not rely
                // exclusively on asynchronous metadata providers for their artwork.
                ImageUrl = !string.IsNullOrWhiteSpace(movie.ImageUrl) ? movie.ImageUrl.Trim() : SmdArtworkUrls.GetFallbackPosterUrl(),
                DateCreated = DateTimeOffset.UtcNow,
                DateModified = DateTimeOffset.UtcNow,
                // MDBList Overview is a visible fallback. The language bridge runs a
                // server-language metadata refresh after Emby's channel refresh; it restores
                // this fallback if the configured providers cannot supply a localized Overview.
                // Other movie sources retain the established v48 refresh policy.
                ForceUpdate = forceMetadataRefresh,
                ProviderIds = providerIds
            };
        }

        private static bool ShouldRequestMetadataRefresh(string itemId, string markerFolderName)
        {
            try
            {
                var plugin = Plugin.Instance;
                var dataFolder = plugin == null ? null : plugin.DataFolderPath;
                if (string.IsNullOrWhiteSpace(dataFolder)) return true;

                var markerFolder = Path.Combine(dataFolder, markerFolderName);
                var safeId = string.IsNullOrWhiteSpace(itemId) ? Guid.NewGuid().ToString("N") : itemId;
                foreach (var invalid in Path.GetInvalidFileNameChars())
                    safeId = safeId.Replace(invalid, '_');
                var markerPath = Path.Combine(markerFolder, safeId + ".done");

                lock (MetadataRefreshMarkerLock)
                {
                    Directory.CreateDirectory(markerFolder);
                    if (!File.Exists(markerPath))
                    {
                        File.WriteAllText(markerPath, "0");
                        return true;
                    }

                    // The plugin cannot observe completion of Emby's asynchronous
                    // metadata-provider pipeline. Therefore it records request attempts,
                    // not assumed success. Retry transient failures at most twice with
                    // a three-day cooldown; channel refresh itself never waits for them.
                    int attempts;
                    int.TryParse(File.ReadAllText(markerPath), out attempts);
                    var age = DateTime.UtcNow - File.GetLastWriteTimeUtc(markerPath);
                    if (attempts < 2 && age >= TimeSpan.FromDays(3))
                    {
                        File.WriteAllText(markerPath, (attempts + 1).ToString(CultureInfo.InvariantCulture));
                        return true;
                    }
                    return false;
                }
            }
            catch
            {
                // If marker storage is unavailable, prefer refreshing metadata so
                // Emby's native providers can restore missing artwork and overviews.
                return true;
            }
        }

        private static string BuildDisplayTitle(string title, int year)
        {
            var cleaned = (title ?? string.Empty).Trim();
            if (cleaned.Length == 0 || year <= 0) return cleaned;

            var suffix = "(" + year.ToString(CultureInfo.InvariantCulture) + ")";
            if (cleaned.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                return cleaned;

            return cleaned + " " + suffix;
        }

        private static string sourceName(string categoryId)
        {
            if (string.Equals(categoryId, CategoryNotable, StringComparison.Ordinal)) return "IMDb Top 100";
            if (categoryId.StartsWith("wikidata-", StringComparison.Ordinal)) return "Wikidata";
            if (categoryId.StartsWith(MDBListFolderPrefix, StringComparison.Ordinal)) return "MDBList";
            return "Trakt";
        }

        private static ChannelItemResult CreateNoticeResult(string id, string title, string message)
        {
            var notice = new ChannelItemInfo
            {
                Id = id, Name = title, Overview = message,
                Type = ChannelItemType.Folder, FolderType = ChannelFolderType.Container,
                DateCreated = DateTimeOffset.UtcNow, DateModified = DateTimeOffset.UtcNow
            };
            return new ChannelItemResult { Items = new List<ChannelItemInfo> { notice }, TotalRecordCount = 1 };
        }

        private ChannelItemResult CreateAboutResult()
        {
            var now = DateTimeOffset.UtcNow;
            var documents = SmdHelpContent.GetDocuments();
            var items = documents.Select(document => new ChannelItemInfo
            {
                // Versioned IDs ensure Emby replaces the previously cached Video/Movie
                // channel items created by RC1 rather than retaining their movie metadata.
                Id = document.Id,
                Name = document.Title,
                Overview = document.Content,
                // Help articles are non-playable documentation cards. Photo media mirrors
                // the proven notification-entry pattern and prevents TMDb/Movie metadata
                // lookup (including cast/actor images) for titles such as "Filme" or "Serien".
                Type = ChannelItemType.Media,
                MediaType = ChannelMediaType.Photo,
                DateCreated = now,
                DateModified = now,
                ForceUpdate = true,
                ImageUrl = SmdArtworkUrls.GetArtworkUrl(document.ArtworkKey),
                ProviderIds = new ProviderIdDictionary
                {
                    ["SmdHelpDocument"] = "1",
                    ["SmdHelpDocumentId"] = document.Id,
                    ["SmdArtwork"] = document.ArtworkKey
                }
            }).ToList();

            _logger.Info("SMD-HELP-CHANNEL: Hilfeeinträge geladen | Anzahl={0} | ItemType=Media | MediaType=Photo | ImageUrl=DirectArtworkEndpoint | ItemIdRevision=music-photo-v4/others=photo-v3/photo-v2 | ArtworkRevision=610",
                items.Count);
            return new ChannelItemResult { Items = items, TotalRecordCount = items.Count };
        }

        public Task<DynamicImageResponse> GetChannelImage(ImageType type, CancellationToken cancellationToken) =>
            Task.FromResult<DynamicImageResponse>(null);
        public IEnumerable<ImageType> GetSupportedChannelImages() => Array.Empty<ImageType>();

        private static DateTimeOffset? ParseDate(string value)
        {
            DateTime parsed;
            if (DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out parsed))
                return new DateTimeOffset(parsed, TimeSpan.Zero);
            return null;
        }

        private sealed class ChannelCategory
        {
            public ChannelCategory(string id, string name, string description) { Id = id; Name = name; Description = description; }
            public string Id { get; private set; }
            public string Name { get; private set; }
            public string Description { get; private set; }
        }
    }
}
