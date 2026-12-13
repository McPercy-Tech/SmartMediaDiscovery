using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SkiaSharp;
using MediaBrowser.Controller.Channels;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Channels;
using MediaBrowser.Model.Configuration;
using MediaBrowser.Model.Drawing;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.IO;
using MediaBrowser.Model.Logging;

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
        // Recover a request that Emby no longer reports as queued/running and never refreshed.
        private const int MDBListPendingRecoveryMinutes = 15;
        private static readonly object MetadataRefreshMarkerLock = new object();
        private static readonly object EmbyProviderProbeLock = new object();
        private static readonly HashSet<string> EmbyProviderProbeLoggedTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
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
        private readonly IProviderManager _providerManager;
        private readonly IChannelManager _channelManager;
        private readonly IFileSystem _fileSystem;
        private readonly ILogger _logger;

        public SmartMediaDiscoveryChannel(
            ILibraryManager libraryManager,
            ILogManager logManager,
            IProviderManager providerManager,
            IFileSystem fileSystem,
            IChannelManager channelManager)
        {
            _libraryManager = libraryManager ?? throw new ArgumentNullException(nameof(libraryManager));
            _providerManager = providerManager ?? throw new ArgumentNullException(nameof(providerManager));
            _channelManager = channelManager ?? throw new ArgumentNullException(nameof(channelManager));
            _fileSystem = fileSystem ?? throw new ArgumentNullException(nameof(fileSystem));
            _logger = (logManager ?? throw new ArgumentNullException(nameof(logManager))).GetLogger("SmartMediaDiscovery.ChannelPoC");
        }

        public string Name => "Smart Media Discovery";
        public string Description => "Filme, Serien und Künstler entdecken, Bestände in Radarr, Sonarr und Lidarr abgleichen und ausgewählte Inhalte über das Herz-Symbol übergeben.";
        public string DataVersion => RadarrSearchResultStore.DataVersion;
        public string HomePageUrl => "https://www.wikidata.org/";
        public ChannelParentalRating ParentalRating => ChannelParentalRating.GeneralAudience;
        public bool IsEnabledFor(string userId) => true;
        public ChannelFeatures Features => new ChannelFeatures { ShowRootFoldersAtTopLevel = false };

        public Task<ChannelItemResult> GetChannelItems(InternalChannelItemQuery query, CancellationToken cancellationToken)
        {
            return GetChannelItemsWithStableModifiedDatesAsync(query, cancellationToken);
        }

        private async Task<ChannelItemResult> GetChannelItemsWithStableModifiedDatesAsync(
            InternalChannelItemQuery query,
            CancellationToken cancellationToken)
        {
            var result = await GetChannelItemsCoreAsync(query, cancellationToken).ConfigureAwait(false);
            if (result == null || result.Items == null || result.Items.Count == 0)
                return result;

            var timer = System.Diagnostics.Stopwatch.StartNew();
            var plugin = Plugin.Instance;
            var dataFolderPath = plugin == null ? null : plugin.DataFolderPath;
            var changedCount = 0;
            var unchangedCount = 0;

            foreach (var item in result.Items)
            {
                if (item == null || string.IsNullOrWhiteSpace(item.Id) || !IsRefreshableChannelItem(item))
                    continue;

                var itemKey = item.Type + "|" + item.FolderType + "|" + item.MediaType + "|" +
                    item.ContentType + "|" + item.Id;
                var fingerprint = BuildChannelItemFingerprint(item);
                bool changed;
                item.DateModified = ChannelItemModifiedDateStore.GetOrUpdate(
                    dataFolderPath, itemKey, fingerprint, _logger, out changed);

                if (changed) changedCount++;
                else unchangedCount++;
            }

            timer.Stop();
            _logger.Info(
                "SMD-CHANNEL-ITEM-MODIFIED: Ergebnis stabilisiert | Einträge={0} | NeuOderGeaendert={1} | Unveraendert={2} | DauerMs={3}",
                changedCount + unchangedCount, changedCount, unchangedCount, timer.ElapsedMilliseconds);

            return result;
        }

        private static bool IsRefreshableChannelItem(ChannelItemInfo info)
        {
            // Stabilize only leaf media and complete Series folders. Navigation/container
            // folders have their own refresh semantics and are deliberately left untouched.
            return info.Type == ChannelItemType.Media ||
                (info.Type == ChannelItemType.Folder && info.FolderType == ChannelFolderType.Series);
        }

        private static string BuildChannelItemFingerprint(ChannelItemInfo info)
        {
            var builder = new StringBuilder(512);
            AppendFingerprintField(builder, "id", info.Id);
            AppendFingerprintField(builder, "name", info.Name);
            AppendFingerprintField(builder, "overview", info.Overview);
            AppendFingerprintField(builder, "original-title", info.OriginalTitle);
            AppendFingerprintField(builder, "type", info.Type.ToString());
            AppendFingerprintField(builder, "folder-type", info.FolderType.ToString());
            AppendFingerprintField(builder, "media-type", info.MediaType.ToString());
            AppendFingerprintField(builder, "content-type", info.ContentType.ToString());
            AppendFingerprintField(builder, "production-year",
                info.ProductionYear.HasValue
                    ? info.ProductionYear.Value.ToString(CultureInfo.InvariantCulture)
                    : string.Empty);
            AppendFingerprintField(builder, "premiere-date",
                info.PremiereDate.HasValue
                    ? info.PremiereDate.Value.ToString("O", CultureInfo.InvariantCulture)
                    : string.Empty);
            AppendFingerprintField(builder, "community-rating",
                info.CommunityRating.HasValue
                    ? info.CommunityRating.Value.ToString("R", CultureInfo.InvariantCulture)
                    : string.Empty);
            AppendFingerprintField(builder, "official-rating", info.OfficialRating);
            AppendFingerprintField(builder, "image-url", info.ImageUrl);
            AppendFingerprintValues(builder, "genre", info.Genres);
            AppendFingerprintValues(builder, "tag", info.Tags);
            AppendFingerprintValues(builder, "studio", info.Studios);

            if (info.ProviderIds != null)
            {
                foreach (var providerId in info.ProviderIds.OrderBy(
                    pair => pair.Key, StringComparer.OrdinalIgnoreCase))
                {
                    AppendFingerprintField(builder, "provider:" + providerId.Key, providerId.Value);
                }
            }

            using (var sha256 = SHA256.Create())
            {
                var bytes = Encoding.UTF8.GetBytes(builder.ToString());
                return BitConverter.ToString(sha256.ComputeHash(bytes))
                    .Replace("-", string.Empty)
                    .ToLowerInvariant();
            }
        }

        private static void AppendFingerprintValues(
            StringBuilder builder,
            string fieldName,
            IEnumerable<string> values)
        {
            foreach (var value in (values ?? Enumerable.Empty<string>())
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .OrderBy(value => value, StringComparer.OrdinalIgnoreCase))
            {
                AppendFingerprintField(builder, fieldName, value);
            }
        }

        private static void AppendFingerprintField(StringBuilder builder, string fieldName, string value)
        {
            var normalizedValue = value ?? string.Empty;
            builder.Append(fieldName)
                .Append(':')
                .Append(normalizedValue.Length.ToString(CultureInfo.InvariantCulture))
                .Append(':')
                .Append(normalizedValue)
                .Append('\n');
        }

        private Task<ChannelItemResult> GetChannelItemsCoreAsync(InternalChannelItemQuery query, CancellationToken cancellationToken)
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
                var response = MDBListClient.GetAllMovies(list, apiKey, cancellationToken);
                var allMovies = response.Results ?? new List<DiscoveryMovie>();
                if (allMovies.Count == 0)
                    return CreateNoticeResult("notice-mdblist-empty-" + list.Slug, "Keine Filme in der Liste", "MDBList hat für diese Liste keine Filme geliefert.");

                var presence = new MoviePresenceService(_libraryManager, _logger).CreateSnapshot(configuration, cancellationToken);
                var source = "MDBList: " + (list.Name ?? list.Slug);
                var movies = allMovies
                    .Where(movie => movie != null && !string.IsNullOrWhiteSpace(movie.Title))
                    .ToList();
                var items = movies.Select(movie => CreateMovieItem(movie, presence, source, list.FolderKey)).ToList();

                _logger.Info("SMD-MDBLIST FULL-LIST: Liste={0} | EmbyStartIndex={1} | EmbyLimit={2} | APISeiten={3} | FilmeVollstaendig={4} | EmbyEintraegeZurueckgegeben={5} | PosterUrls={6} | OhnePosterUrl={7} | Datenquelle=MDBList; Beschreibungen=EmbyProvider",
                    list.Name ?? list.Slug, Math.Max(0, query.StartIndex.GetValueOrDefault()),
                    query.Limit.HasValue ? query.Limit.Value.ToString(CultureInfo.InvariantCulture) : "default",
                    response.ApiPages, movies.Count, items.Count,
                    movies.Count(movie => !string.IsNullOrWhiteSpace(movie.ImageUrl)),
                    movies.Count(movie => string.IsNullOrWhiteSpace(movie.ImageUrl)));

                return new ChannelItemResult { Items = items, TotalRecordCount = items.Count };
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) when (cancellationToken.IsCancellationRequested)
            {
                throw new OperationCanceledException("MDBList-Filmabruf wurde abgebrochen.", ex, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.ErrorException("SMD-MDBLIST: Liste '" + (list.Name ?? list.Slug) + "' konnte nicht vollständig geladen werden.", ex);
                return CreateNoticeResult("notice-mdblist-error-" + list.Slug, "MDBList-Liste konnte nicht vollständig geladen werden",
                    "MDBList konnte nicht alle Einträge zuverlässig liefern. Es wird keine möglicherweise unvollständige Teilliste angezeigt. Details stehen im Emby-Serverlog.");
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
            var list = MDBListSeriesClient.ParseConfiguredLists(configuration.MDBListSeriesUrls)
                .FirstOrDefault(x => string.Equals(x.FolderKey, folderKey, StringComparison.OrdinalIgnoreCase));
            _logger.Info("SMD-SERIES-LIST-REQUEST: FolderId={0} | FolderKey={1} | StartIndex={2} | FullList=true",
                query.FolderId, folderKey, Math.Max(0, query.StartIndex.GetValueOrDefault()));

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
                var response = MDBListSeriesClient.GetAllShows(list, apiKey, cancellationToken);
                var allShows = response.Results ?? new List<DiscoverySeries>();
                if (allShows.Count == 0)
                    return CreateNoticeResult("notice-mdblist-series-empty-" + list.Slug, "Keine Serien in der Liste", "MDBList hat für diese Liste keine Serien geliefert.");

                var presence = new SeriesPresenceService(_libraryManager, _logger).CreateSnapshot(configuration, cancellationToken);
                var shows = allShows
                    .Where(series => series != null && !string.IsNullOrWhiteSpace(series.Title))
                    .ToList();
                var items = shows.Select(series => CreateSeriesItem(series, presence, list.FolderKey)).ToList();

                _logger.Info("SMD-MDBLIST SERIES FULL-LIST: Liste={0} | EmbyStartIndex={1} | EmbyLimit={2} | APISeiten={3} | SerienVollstaendig={4} | EmbyEintraegeZurueckgegeben={5} | PosterUrls={6} | Beschreibungen=EmbyProvider",
                    list.Name ?? list.Slug, Math.Max(0, query.StartIndex.GetValueOrDefault()),
                    query.Limit.HasValue ? query.Limit.Value.ToString(CultureInfo.InvariantCulture) : "default",
                    response.ApiPages, shows.Count, items.Count,
                    shows.Count(series => !string.IsNullOrWhiteSpace(series.ImageUrl)));

                return new ChannelItemResult { Items = items, TotalRecordCount = items.Count };
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) when (cancellationToken.IsCancellationRequested)
            {
                throw new OperationCanceledException("MDBList-Serienabruf wurde abgebrochen.", ex, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.ErrorException("SMD-MDBLIST-SERIES: Liste '" + (list.Name ?? list.Slug) + "' konnte nicht vollständig geladen werden.", ex);
                return CreateNoticeResult("notice-mdblist-series-error-" + list.Slug, "MDBList-Serienliste konnte nicht vollständig geladen werden",
                    "MDBList konnte nicht alle Einträge zuverlässig liefern. Es wird keine möglicherweise unvollständige Teilliste angezeigt. Details stehen im Emby-Serverlog.");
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
                var response = MDBListMixedClient.GetAllItems(list, apiKey, cancellationToken);
                var entries = response.Results ?? new List<MixedMDBListEntry>();
                if (entries.Count == 0)
                    return CreateNoticeResult("notice-mdblist-mixed-empty-" + list.FolderKey, "Keine Inhalte in der Liste",
                        "MDBList hat für diese Liste keine Film- oder Serieneinträge geliefert.");

                var hasMovies = entries.Any(x => x.Movie != null);
                var hasShows = entries.Any(x => x.Series != null);
                MoviePresenceSnapshot moviePresence = hasMovies
                    ? new MoviePresenceService(_libraryManager, _logger).CreateSnapshot(configuration, cancellationToken)
                    : null;
                SeriesPresenceSnapshot seriesPresence = hasShows
                    ? new SeriesPresenceService(_libraryManager, _logger).CreateSnapshot(configuration, cancellationToken)
                    : null;

                var source = "MDBList: " + (list.Name ?? list.Slug) + " [" + list.FolderKey + "]";
                var items = new List<ChannelItemInfo>();
                foreach (var entry in entries)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (entry.Movie != null)
                        items.Add(CreateMovieItem(entry.Movie, moviePresence, source, list.FolderKey));
                    else if (entry.Series != null)
                        items.Add(CreateSeriesItem(entry.Series, seriesPresence, list.FolderKey));
                    else
                        throw new InvalidOperationException("MDBList hat einen Eintrag ohne Film- oder Serienzuordnung geliefert.");
                }

                _logger.Info("SMD-MDBLIST MIXED FULL-LIST: Liste={0} | EmbyStartIndex={1} | EmbyLimit={2} | APISeiten={3} | EintraegeVollstaendig={4} | EmbyEintraegeZurueckgegeben={5} | Filme={6} | Serien={7} | Reihenfolge=MDBList-Rank | Metadaten=unveraenderte Film-/Serienpfade",
                    list.Name ?? list.Slug, Math.Max(0, query.StartIndex.GetValueOrDefault()),
                    query.Limit.HasValue ? query.Limit.Value.ToString(CultureInfo.InvariantCulture) : "default",
                    response.ApiPages, entries.Count, items.Count,
                    items.Count(x => x.ContentType == ChannelMediaContentType.Movie),
                    items.Count(x => x.FolderType == ChannelFolderType.Series));

                return new ChannelItemResult { Items = items, TotalRecordCount = items.Count };
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) when (cancellationToken.IsCancellationRequested)
            {
                throw new OperationCanceledException("MDBList-Mischlistenabruf wurde abgebrochen.", ex, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.ErrorException("SMD-MDBLIST-MIXED: Liste '" + (list.Name ?? list.Slug) + "' konnte nicht vollständig geladen werden.", ex);
                return CreateNoticeResult("notice-mdblist-mixed-error-" + list.Slug, "MDBList-Mischliste konnte nicht vollständig geladen werden",
                    "MDBList konnte nicht alle Einträge zuverlässig liefern. Es wird keine möglicherweise unvollständige Teilliste angezeigt. Details stehen im Emby-Serverlog.");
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

            // MDBList series share the Emby provider-queue/retry policy with movies.
            // Persisted ChannelItems use IProviderManager; new items retain Emby's normal
            // channel-import path. Sonarr search results remain forced because each result set is transient.
            var metadataRefreshKey = itemId;
            var metadataRefreshMarker = isMDBListSeriesItem
                ? "metadata-refresh-mdblist-series-v3"
                : "keiner";
            if (isMDBListSeriesItem)
                providerIds["SmdMDBListItem"] = metadataRefreshKey;

            var cachedMDBListItem = isMDBListSeriesItem
                ? FindCachedMDBListItem(
                    presence.DiscoveryItems,
                    metadataRefreshKey,
                    series.Ids == null || !series.Ids.Tmdb.HasValue ? 0 : series.Ids.Tmdb.Value,
                    series.Ids == null || !series.Ids.Tvdb.HasValue ? 0 : series.Ids.Tvdb.Value,
                    series.Ids == null ? null : series.Ids.Imdb,
                    series.Title,
                    series.OriginalTitle,
                    year)
                : null;
            var hasEmbyOverview = cachedMDBListItem != null && !string.IsNullOrWhiteSpace(cachedMDBListItem.Overview);
            if (cachedMDBListItem != null)
                ProbeEmbyProviderOptions(cachedMDBListItem, "Series", series.Title);
            string metadataRefreshDecision = "Kein MDBList-Refresh";
            var forceMetadataRefresh = isMDBListSeriesItem
                ? ShouldRequestProviderMetadataRefresh(
                    metadataRefreshKey, metadataRefreshMarker, cachedMDBListItem, hasEmbyOverview,
                    series.Title, "Series", false, false, out metadataRefreshDecision)
                : true;

            var embyDetail = presence.DescribeEmbyMatch(series);
            var sonarrDetail = presence.DescribeSonarrMatch(series);
            _logger.Info("SMD-SERIES-PRESENCE DECISION: Titel={0} | Jahr={1} | TVDB={2} | IMDb={3} | TMDb={4} | Status={5} | EmbyMatch={6} | EmbyItem={7} | SonarrMatch={8} | SonarrItem={9} | SonarrAvailable={10} | SonarrSnapshotStale={11} | SonarrSnapshotAgeSeconds={12}",
                series.Title, year, series.Ids == null || !series.Ids.Tvdb.HasValue ? "-" : series.Ids.Tvdb.Value.ToString(CultureInfo.InvariantCulture),
                series.Ids == null ? "-" : (series.Ids.Imdb ?? "-"),
                series.Ids == null || !series.Ids.Tmdb.HasValue ? "-" : series.Ids.Tmdb.Value.ToString(CultureInfo.InvariantCulture),
                status, embyReason ?? "kein Treffer", embyDetail ?? "-", sonarrReason ?? "kein Treffer", sonarrDetail ?? "-",
                presence.SonarrAvailable, presence.SonarrSnapshotStale, (int)presence.SonarrSnapshotAge.TotalSeconds);

            _logger.Info("SMD-SERIES-ITEM: Titel={0} | Jahr={1} | ItemId={2} | TVDB={3} | TMDb={4} | IMDb={5} | ImageUrl={6} | FolderType=Series | MediaType=Video | EmbyOverview={7} | RefreshEntscheidung={8} | ForceUpdate={9} | Status={10} | Metadatenmarker={11}",
                series.Title, year, SeriesItemFolderPrefix + itemId,
                series.Ids == null || !series.Ids.Tvdb.HasValue ? "-" : series.Ids.Tvdb.Value.ToString(CultureInfo.InvariantCulture),
                series.Ids == null || !series.Ids.Tmdb.HasValue ? "-" : series.Ids.Tmdb.Value.ToString(CultureInfo.InvariantCulture),
                series.Ids == null ? "-" : (series.Ids.Imdb ?? "-"),
                string.IsNullOrWhiteSpace(series.ImageUrl) ? "no" : "yes",
                hasEmbyOverview, metadataRefreshDecision, forceMetadataRefresh, status, metadataRefreshMarker);
            if (string.IsNullOrWhiteSpace(series.ImageUrl))
                _logger.Info("SMD-ARTWORK-IMAGEURL: Serien-Fallback zugewiesen | Titel={0} | Asset=smd-fallback-poster.png", series.Title);
            return new ChannelItemInfo
            {
                Id = SeriesItemFolderPrefix + itemId,
                Name = series.Title.Trim(),
                OriginalTitle = string.IsNullOrWhiteSpace(series.OriginalTitle) ? null : series.OriginalTitle.Trim(),
                // MDBList contributes list membership and provider IDs, not descriptions.
                // Emby retrieves MDBList Overviews using its configured metadata providers/language.
                // Sonarr search results retain their source overview.
                Overview = isMDBListSeriesItem ? null : (string.IsNullOrWhiteSpace(series.Overview) ? null : series.Overview),
                Type = ChannelItemType.Folder,
                FolderType = ChannelFolderType.Series,
                MediaType = ChannelMediaType.Video,
                ProductionYear = year > 0 ? (int?)year : null,
                CommunityRating = series.Rating > 0 ? (float?)series.Rating : null,
                ImageUrl = !string.IsNullOrWhiteSpace(series.ImageUrl) ? series.ImageUrl.Trim() : SmdArtworkUrls.GetFallbackPosterUrl(),
                DateCreated = DateTimeOffset.UtcNow,
                DateModified = DateTimeOffset.UtcNow,
                ForceUpdate = forceMetadataRefresh,
                ProviderIds = providerIds
            };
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

        private string TryGetEmbyPrimaryPosterUrl(DiscoveryMovie movie, MoviePresenceSnapshot presence,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var embyItem = presence == null ? null : presence.FindEmbyItem(movie);
            if (embyItem == null || !embyItem.HasImage(ImageType.Primary, 0)) return null;
            try
            {
                var internalId = _libraryManager.GetInternalId(embyItem.Id);
                if (internalId <= 0) return null;
                var imageInfo = _libraryManager.GetImageInfo(internalId, ImageType.Primary, 0, cancellationToken);
                if (imageInfo == null) return null;
                var token = SmdEmbyPosterRegistry.Register(embyItem.Id, imageInfo.Path);
                if (string.IsNullOrWhiteSpace(token))
                {
                    _logger.Info("SMD-DISCOVERY-ARTWORK: passendes Emby-Primary-Bild konnte nicht registriert werden | Film={0} | EmbyItem={1}",
                        movie == null ? "-" : movie.Title, embyItem.Id);
                    return null;
                }
                _logger.Info("SMD-DISCOVERY-ARTWORK: vorhandenes Emby-Cover wiederverwendet | Film={0} | EmbyItem={1} | Datum={2}",
                    movie == null ? "-" : movie.Title, embyItem.Id, imageInfo.DateModified);
                return SmdArtworkUrls.GetEmbyPosterUrl(embyItem.Id, token, imageInfo.DateModified);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                _logger.Info("SMD-DISCOVERY-ARTWORK: Emby-Cover konnte nicht gelesen werden | Film={0} | EmbyItem={1} | Fehler={2}",
                    movie == null ? "-" : movie.Title, embyItem.Id, ex.Message);
                return null;
            }
        }

        private ChannelItemInfo CreateCategoryMovieItem(DiscoveryMovie movie, MoviePresenceSnapshot presence,
            string source, string categoryId, CancellationToken cancellationToken)
        {
            var sourceImageUrl = movie == null ? null : movie.ImageUrl;
            var hasSourcePoster = !string.IsNullOrWhiteSpace(sourceImageUrl);
            var isWikidataSource = string.Equals(source, "Wikidata", StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrWhiteSpace(source) && source.StartsWith("IMDb Top 100", StringComparison.OrdinalIgnoreCase));
            var embyPosterUrl = (string) null;

            if (hasSourcePoster)
            {
                if (isWikidataSource)
                    _logger.Info("SMD-DISCOVERY-ARTWORK: Filmplakat aus Wikidata P3383 wird verwendet | Titel={0} | Quelle={1}",
                        movie.Title, source);
            }
            else
            {
                if (isWikidataSource)
                    _logger.Info("SMD-DISCOVERY-ARTWORK: Wikidata liefert kein Filmplakat aus P3383; Emby-Primary wird geprüft | Titel={0} | TMDb={1} | IMDb={2}",
                        movie == null ? "-" : movie.Title,
                        movie == null || movie.Ids == null || !movie.Ids.Tmdb.HasValue ? "-" : movie.Ids.Tmdb.Value.ToString(CultureInfo.InvariantCulture),
                        movie == null || movie.Ids == null || string.IsNullOrWhiteSpace(movie.Ids.Imdb) ? "-" : movie.Ids.Imdb);
                embyPosterUrl = TryGetEmbyPrimaryPosterUrl(movie, presence, cancellationToken);
                if (string.IsNullOrWhiteSpace(embyPosterUrl))
                    _logger.Info("SMD-DISCOVERY-ARTWORK: Kein Poster aus Quellbild oder passendem Emby-Primary verfügbar | Titel={0} | Quelle={1}; es wird kein Szenenbild und kein SMD-Platzhalter als Filmcover ausgegeben",
                        movie == null ? "-" : movie.Title, source ?? "-");
            }

            return CreateMovieItem(movie, presence, source, null, false, embyPosterUrl, categoryId);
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
                        return new ChannelItemResult { Items = new List<ChannelItemInfo>(), TotalRecordCount = 0 };
                    var page = (startIndex / 20) + 1;
                    response = TraktClient.GetDiscoverPage(clientId, category.Id, page, cancellationToken);
                    source = "Trakt";
                }

                if (response.UsedBundledFallback)
                    _logger.Info("SMD-DISCOVERY FALLBACK: Quelle={0} | Kategorie={1} | Wikidata war nicht erreichbar; die lokale IMDb-Top-100-Liste wird verwendet.", source, category.Id);
                else if (response.IsStale)
                    _logger.Info("SMD-DISCOVERY STALE CACHE: Quelle={0} | Kategorie={1} | Es wird vorübergehend der letzte erfolgreiche Datenstand verwendet.", source, category.Id);
                if (response.UsedFallbackQuery)
                    _logger.Info("SMD-DISCOVERY FALLBACK QUERY: Kategorie={0} | Die vereinfachte Wikidata-Abfrage mit der Filmplakat-Eigenschaft P3383 hat die Vorschläge geliefert; fehlende P3383-Poster werden nicht durch allgemeine Bilder ersetzt.", category.Id);
                if (response.UsedAlternateEndpoint)
                    _logger.Info("SMD-DISCOVERY ALTERNATE ENDPOINT: Kategorie={0} | Der primaere WDQS-v1-Endpunkt war voruebergehend nicht verfuegbar; die Liste wurde ueber den offiziellen WDQS-v2-Endpunkt geladen.", category.Id);
                if (response.SkippedUnnamedTitles > 0)
                    _logger.Info("SMD-DISCOVERY: {0} Wikidata-Einträge ohne gültigen Filmtitel wurden übersprungen | Kategorie={1}.", response.SkippedUnnamedTitles, category.Id);

                var movies = response.Results ?? new List<DiscoveryMovie>();
                if (movies.Count == 0 && startIndex == 0)
                {
                    _logger.Info("SMD-DISCOVERY EMPTY: Quelle={0} | Kategorie={1} | Die Quelle lieferte keine Filme; es wird bewusst keine zusaetzliche Unterkachel erzeugt.",
                        source, category.Id);
                    return new ChannelItemResult { Items = new List<ChannelItemInfo>(), TotalRecordCount = 0 };
                }
                var skip = category.Id.StartsWith("wikidata-", StringComparison.Ordinal) ? startIndex % PageSize : startIndex % 20;
                var items = movies.Skip(skip).Take(requestedCount)
                    .Where(movie => movie != null && !string.IsNullOrWhiteSpace(movie.Title))
                    .Select(movie => CreateCategoryMovieItem(movie, presence, source, category.Id, cancellationToken)).ToList();
                var total = response.TotalResults;
                if (total < startIndex + items.Count) total = startIndex + items.Count;
                return new ChannelItemResult { Items = items, TotalRecordCount = total };
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                _logger.Info("SMD-DISCOVERY ERROR: Quelle '{0}' / Kategorie '{1}' konnte nicht geladen werden ({2}). Es wird bewusst keine zusaetzliche Unterkachel erzeugt.",
                    sourceName(category.Id), category.Id, ex.Message);
                return new ChannelItemResult { Items = new List<ChannelItemInfo>(), TotalRecordCount = 0 };
            }
        }

        private static bool HasMoviePresenceBadge(string presenceCode)
        {
            switch ((presenceCode ?? string.Empty).Trim().ToUpperInvariant())
            {
                case "E":
                case "R":
                case "ER":
                case "NEW":
                case "EQ":
                case "RQ":
                    return true;
                default:
                    return false;
            }
        }

        private bool HasCachedPrimaryArtwork(BaseItem item, string itemTitle)
        {
            if (item == null || !item.HasImage(ImageType.Primary, 0))
                return false;

            var isStatusOnlyCanvas = string.Equals(
                MoviePresenceService.GetProviderString(item.ProviderIds, "SmdStatusOnlyArtwork"),
                "1", StringComparison.Ordinal);
            if (!isStatusOnlyCanvas)
                return true;

            try
            {
                var internalId = item.InternalId > 0 ? item.InternalId : _libraryManager.GetInternalId(item.Id);
                if (internalId <= 0)
                    return false;

                var imageInfo = _libraryManager.GetImageInfo(internalId, ImageType.Primary, 0, CancellationToken.None);
                if (imageInfo == null || string.IsNullOrWhiteSpace(imageInfo.Path) || !File.Exists(imageInfo.Path))
                    return false;

                // The status canvas is fully transparent. A real poster has at least one
                // visible pixel; sampling a modest grid avoids decoding every pixel of
                // hundreds of channel entries during one list refresh.
                using (var bitmap = SKBitmap.Decode(imageInfo.Path))
                {
                    if (bitmap == null) return false;
                    var stepX = Math.Max(1, bitmap.Width / 32);
                    var stepY = Math.Max(1, bitmap.Height / 32);
                    for (var y = 0; y < bitmap.Height; y += stepY)
                    {
                        for (var x = 0; x < bitmap.Width; x += stepX)
                        {
                            if (bitmap.GetPixel(x, y).Alpha > 0)
                                return true;
                        }
                    }
                }
                return false;
            }
            catch (Exception ex)
            {
                _logger.Warn("SMD-DISCOVERY-ARTWORK: Statuscanvas konnte nicht als echtes Poster validiert werden | Titel={0} | Fehler={1}",
                    itemTitle ?? "-", ex.Message);
                return false;
            }
        }

        private ChannelItemInfo CreateMovieItem(DiscoveryMovie movie, MoviePresenceSnapshot presence, string source,
            string listFolderKey = null, bool allowFallbackArtwork = true, string imageUrlOverride = null,
            string metadataSourceKey = null)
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
            // All three Wikidata categories use the same Emby metadata-provider pipeline as MDBList.
            // "Bekannte Filme" is also sourced from Wikidata, with the IMDb Top 100 as its candidate seed.
            var isWikidataSource = string.Equals(source, "Wikidata", StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrWhiteSpace(source) && source.StartsWith("IMDb Top 100", StringComparison.OrdinalIgnoreCase));
            var usesEmbyMetadataProviders = hasMDBListFolderKey || isWikidataSource;

            // Emby's metadata providers remain responsible for title identity and plot.
            // A source poster is supplied only as a direct artwork fallback: MDBList's
            // own API poster field is requested explicitly, while Wikidata may already
            // provide a normalized Wikimedia image URL. This prevents otherwise empty
            // channel cards when Emby's asynchronous metadata lookup has no poster.
            var providerIds = new ProviderIdDictionary();
            providerIds["SmdDiscovery"] = "1";
            providerIds["SmdPresence"] = presenceCode;
            providerIds["SmdDiscoverySource"] = string.IsNullOrWhiteSpace(source) ? "unknown" : source.Trim();
            if (hasMDBListFolderKey) providerIds["SmdMDBList"] = "1";
            if (allowFallbackArtwork && string.IsNullOrWhiteSpace(movie.ImageUrl) &&
                string.IsNullOrWhiteSpace(imageUrlOverride))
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
            // A film appearing in multiple Wikidata categories has a separate channel identity
            // and provider-marker scope in each category, just like films in separate MDBLists.
            var wikidataMetadataSource = isWikidataSource
                ? (string.IsNullOrWhiteSpace(metadataSourceKey) ? "wikidata" : metadataSourceKey.Trim().ToLowerInvariant())
                : null;
            var channelItemId = hasMDBListFolderKey
                ? "mdblist-" + listItemKey + "-movie-" + itemId
                : (isWikidataSource
                    ? "wikidata-" + wikidataMetadataSource + "-movie-" + itemId
                    : (movie.SourceRank.HasValue ? "imdbtop100" : source.ToLowerInvariant()) + "-movie-" + itemId);
            // MDBList and Wikidata discovery movies share the same Emby provider queue,
            // completion check, marker state machine and stepped retry policy. Separate marker
            // namespaces keep Wikidata's first provider import independent of legacy v48 markers.
            var metadataRefreshKey = hasMDBListFolderKey
                ? listItemKey + "-" + itemId
                : (isWikidataSource ? wikidataMetadataSource + "-" + itemId : itemId);
            var metadataRefreshMarker = hasMDBListFolderKey
                ? "metadata-refresh-mdblist-v4"
                : (isWikidataSource ? "metadata-refresh-wikidata-v1" : "metadata-refresh-v48");
            if (hasMDBListFolderKey)
                providerIds["SmdMDBListItem"] = metadataRefreshKey;
            else if (isWikidataSource)
            {
                providerIds["SmdMetadataRefresh"] = "1";
                providerIds["SmdMetadataRefreshSource"] = wikidataMetadataSource;
                providerIds["SmdMetadataRefreshItem"] = metadataRefreshKey;
            }

            var cachedMetadataItem = hasMDBListFolderKey
                ? FindCachedMDBListItem(
                    presence.DiscoveryItems, metadataRefreshKey,
                    movie.Ids == null || !movie.Ids.Tmdb.HasValue ? 0 : movie.Ids.Tmdb.Value,
                    0, movie.Ids == null ? null : movie.Ids.Imdb,
                    movie.Title, movie.OriginalTitle, year)
                : (isWikidataSource
                    ? FindCachedWikidataMetadataItem(presence.DiscoveryItems, metadataRefreshKey, wikidataMetadataSource)
                    : null);
            var hasEmbyOverview = cachedMetadataItem != null && !string.IsNullOrWhiteSpace(cachedMetadataItem.Overview);
            var hasCachedPrimaryImage = HasCachedPrimaryArtwork(cachedMetadataItem, displayTitle);
            var requiresEmbyPrimary = isWikidataSource &&
                string.IsNullOrWhiteSpace(movie.ImageUrl) &&
                string.IsNullOrWhiteSpace(imageUrlOverride) &&
                !hasCachedPrimaryImage;
            var needsStatusCanvas = requiresEmbyPrimary && HasMoviePresenceBadge(presenceCode);
            if (needsStatusCanvas) providerIds["SmdStatusOnlyArtwork"] = "1";
            if (cachedMetadataItem != null)
                ProbeEmbyProviderOptions(cachedMetadataItem, "Movie", displayTitle);
            string metadataRefreshDecision = usesEmbyMetadataProviders ? "WirdGeprueft" : "AndereDatenquelle";
            var forceMetadataRefresh = usesEmbyMetadataProviders
                ? ShouldRequestProviderMetadataRefresh(
                    metadataRefreshKey, metadataRefreshMarker, cachedMetadataItem, hasEmbyOverview,
                    displayTitle, "Movie", requiresEmbyPrimary, hasCachedPrimaryImage, out metadataRefreshDecision)
                : ShouldRequestMetadataRefresh(metadataRefreshKey, metadataRefreshMarker);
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
                _logger.Info("SMD-MDBLIST-MOVIE-ITEM: Titel={0} | ListFolderKey={1} | ItemId={2} | MDBListOverview=disabled | EmbyMetadata=provider | EmbyOverview={3} | RefreshEntscheidung={4} | ForceUpdate={5} | Metadatenmarker={6}",
                    displayTitle, listItemKey ?? "-", channelItemId,
                    hasEmbyOverview, metadataRefreshDecision, forceMetadataRefresh, metadataRefreshMarker);
                _logger.Info("SMD-POSTER: Titel={0} | Quelle=MDBList | PosterUrl={1} | ChannelImageUrl={2} | TMDb={3}",
                    displayTitle,
                    string.IsNullOrWhiteSpace(movie.ImageUrl) ? "fehlt" : "vorhanden",
                    string.IsNullOrWhiteSpace(movie.ImageUrl) ? "nein" : "ja",
                    movie.Ids == null || !movie.Ids.Tmdb.HasValue ? "-" : movie.Ids.Tmdb.Value.ToString(CultureInfo.InvariantCulture));
            }
            else if (isWikidataSource)
            {
                _logger.Info("SMD-WIKIDATA-METADATA-ITEM: Titel={0} | Quelle={1} | WikidataOverview=disabled | EmbyMetadata=provider | EmbyOverview={2} | RefreshEntscheidung={3} | ForceUpdate={4} | Metadatenmarker={5}",
                    displayTitle, source, hasEmbyOverview, metadataRefreshDecision, forceMetadataRefresh, metadataRefreshMarker);
            }
            if (string.IsNullOrWhiteSpace(movie.ImageUrl) && !string.IsNullOrWhiteSpace(imageUrlOverride))
                _logger.Info("SMD-ARTWORK-IMAGEURL: vorhandenes Emby-Cover wird verwendet | Titel={0} | Quelle={1} | Poster=Emby-Primary",
                    displayTitle, source ?? "-");
            else if (allowFallbackArtwork && string.IsNullOrWhiteSpace(movie.ImageUrl))
                _logger.Info("SMD-ARTWORK-IMAGEURL: Film-Fallback zugewiesen | Titel={0} | Quelle={1} | Asset=smd-fallback-poster.png",
                    displayTitle, source ?? "-");
            else if (!allowFallbackArtwork && string.IsNullOrWhiteSpace(movie.ImageUrl) &&
                string.IsNullOrWhiteSpace(imageUrlOverride) && !needsStatusCanvas)
                _logger.Info("SMD-DISCOVERY-ARTWORK: kein Quellposter und kein zuordenbares Emby-Cover | Titel={0} | Quelle={1}; kein Poster-Fallback wird gesetzt",
                    displayTitle, source ?? "-");

            if (needsStatusCanvas)
                _logger.Info("SMD-DISCOVERY-STATUS-CANVAS: kein Filmcover verfügbar; nur transparenter Banner-Untergrund | Titel={0} | Quelle={1} | Status={2} | ChannelItem={3}",
                    displayTitle, source ?? "-", presenceCode ?? "-", channelItemId);
            if (movie.Ids == null || (!movie.Ids.Tmdb.HasValue && string.IsNullOrWhiteSpace(movie.Ids.Imdb)))
                _logger.Info("SMD-METADATA: Kein TMDb-/IMDb-Identifier vorhanden; Embys Metadatenanbieter können den Film möglicherweise nicht eindeutig zuordnen | Titel={0} | Quelle={1} | SourceId={2}", displayTitle, source, movie.SourceId ?? "-");

            var selectedImageUrl = !string.IsNullOrWhiteSpace(movie.ImageUrl)
                ? movie.ImageUrl.Trim()
                : (!string.IsNullOrWhiteSpace(imageUrlOverride) ? imageUrlOverride.Trim() :
                    (allowFallbackArtwork ? SmdArtworkUrls.GetFallbackPosterUrl() :
                        (needsStatusCanvas ? SmdArtworkUrls.GetStatusCanvasUrl(channelItemId, presenceCode) : null)));

            return new ChannelItemInfo
            {
                Id = channelItemId,
                Name = MoviePresenceService.StripDisplayYearSuffix(movie.Title, year),
                OriginalTitle = string.IsNullOrWhiteSpace(movie.OriginalTitle) ? null : MoviePresenceService.StripDisplayYearSuffix(movie.OriginalTitle, year),
                // MDBList is only a list/identity/artwork source. Emby's configured providers
                // are the sole source for the Overview of MDBList items.
                // Wikidata only decides list membership and supplies identifiers; it must not
                // become the long-term source of descriptions. Emby's configured providers own
                // the Overview for both Wikidata and MDBList discovery movies.
                Overview = usesEmbyMetadataProviders ? null : (string.IsNullOrWhiteSpace(movie.Overview) ? null : movie.Overview),
                Type = ChannelItemType.Media,
                MediaType = ChannelMediaType.Video,
                ContentType = ChannelMediaContentType.Movie,
                ProductionYear = year > 0 ? (int?)year : null,
                PremiereDate = releaseDate,
                CommunityRating = movie.Rating > 0 ? (float?)movie.Rating : null,
                // Pass a dedicated source poster when available. Wikidata contributes
                // only its film-poster property P3383; generic stills are never poster
                // substitutes. Missing artwork may use a matched Emby Primary image.
                ImageUrl = selectedImageUrl,
                DateCreated = DateTimeOffset.UtcNow,
                DateModified = DateTimeOffset.UtcNow,
                // Emby's cached Overview and provider-refresh timestamp are checked on each list refresh.
                // Persisted items use the provider queue; new items use the normal channel import.
                // Missing results stay pending and use the shared stepped backoff.
                ForceUpdate = forceMetadataRefresh,
                ProviderIds = providerIds
            };
        }

        /// <summary>
        /// Read-only diagnostic for the first persisted provider-managed Discovery Movie and Series item.
        /// Compares the options Emby associates with the virtual item and the parent Channel.
        /// No metadata, artwork, markers, or refresh queues are modified by this probe.
        /// </summary>
        private void ProbeEmbyProviderOptions(BaseItem item, string mediaType, string itemTitle)
        {
            if (item == null || string.IsNullOrWhiteSpace(mediaType))
                return;

            lock (EmbyProviderProbeLock)
            {
                if (!EmbyProviderProbeLoggedTypes.Add(mediaType))
                    return;
            }

            try
            {
                var channel = item.FindParent<Channel>();
                var itemOptions = _libraryManager.GetLibraryOptions(item);
                var channelOptions = channel == null ? null : _channelManager.GetLibraryOptions(channel);

                _logger.Info(
                    "SMD-EMBY-PROVIDER-OPTIONS-PROBE: Typ={0} | Titel={1} | EmbyItemType={2} | PathPresent={3} | ChannelRoot={4} | ItemLibraryOptions=[{5}] | ChannelLibraryOptions=[{6}]",
                    mediaType,
                    itemTitle ?? item.Name ?? "-",
                    item.GetType().Name,
                    string.IsNullOrWhiteSpace(item.Path) ? "nein" : "ja",
                    channel == null ? "nicht-gefunden" : (channel.Name ?? channel.Id.ToString("N")),
                    DescribeEmbyProviderOptions(item, itemOptions),
                    DescribeEmbyProviderOptions(item, channelOptions));
            }
            catch (Exception ex)
            {
                _logger.Warn(
                    "SMD-EMBY-PROVIDER-OPTIONS-PROBE: Diagnose konnte nicht vollständig ausgeführt werden | Typ={0} | Titel={1} | Fehler={2}",
                    mediaType, itemTitle ?? item.Name ?? "-", ex.Message);
            }
        }

        private string DescribeEmbyProviderOptions(BaseItem item, LibraryOptions options)
        {
            if (options == null)
                return "nicht-verfuegbar";

            try
            {
                var metadataProviders = _providerManager.GetEnabledMetadataProviders(item, options);
                var imageProviders = _providerManager.GetRemoteImageProviderInfo(item, options);
                var typeOptions = options.GetTypeOptions(item.GetType().Name);

                var metadataProviderNames = metadataProviders == null
                    ? "-"
                    : string.Join(",", metadataProviders.Select(provider => provider == null ? "-" : provider.Name));
                var imageProviderNames = imageProviders == null
                    ? "-"
                    : string.Join(",", imageProviders.Select(provider => provider == null ? "-" : provider.Name));
                var metadataFetcherOrder = typeOptions == null || typeOptions.MetadataFetcherOrder == null
                    ? "-"
                    : string.Join(",", typeOptions.MetadataFetcherOrder);
                var metadataFetchers = typeOptions == null || typeOptions.MetadataFetchers == null
                    ? "-"
                    : string.Join(",", typeOptions.MetadataFetchers);
                var imageFetcherOrder = typeOptions == null || typeOptions.ImageFetcherOrder == null
                    ? "-"
                    : string.Join(",", typeOptions.ImageFetcherOrder);

                return "ContentType=" + (options.ContentType ?? "-") +
                    ";PreferredMetadataLanguage=" + (options.PreferredMetadataLanguage ?? "-") +
                    ";PreferredImageLanguage=" + (options.PreferredImageLanguage ?? "-") +
                    ";MetadataCountryCode=" + (options.MetadataCountryCode ?? "-") +
                    ";MetadataProviders=" + metadataProviderNames +
                    ";ImageProviders=" + imageProviderNames +
                    ";MetadataFetcherOrder=" + metadataFetcherOrder +
                    ";MetadataFetchers=" + metadataFetchers +
                    ";ImageFetcherOrder=" + imageFetcherOrder;
            }
            catch (Exception ex)
            {
                return "FEHLER=" + ex.GetType().Name + ":" + ex.Message;
            }
        }

        private bool ShouldRequestProviderMetadataRefresh(
            string itemId,
            string markerFolderName,
            BaseItem cachedItem,
            bool hasEmbyOverview,
            string itemTitle,
            string mediaType,
            bool requiresPrimaryImage,
            bool hasEmbyPrimaryImage,
            out string decision)
        {
            var attempts = 0;
            try
            {
                var plugin = Plugin.Instance;
                var dataFolder = plugin == null ? null : plugin.DataFolderPath;
                if (string.IsNullOrWhiteSpace(dataFolder))
                {
                    decision = "MarkerpfadFehlt";
                    _logger.Warn(
                        "SMD-METADATA-RETRY: Markerspeicher fehlt | Typ={0} | Titel={1} | EmbyOverview={2} | ForceUpdate=true",
                        mediaType, itemTitle ?? "-", hasEmbyOverview);
                    return true;
                }

                var markerFolder = Path.Combine(dataFolder, markerFolderName);
                var safeId = string.IsNullOrWhiteSpace(itemId) ? Guid.NewGuid().ToString("N") : itemId;
                foreach (var invalid in Path.GetInvalidFileNameChars())
                    safeId = safeId.Replace(invalid, '_');
                var markerPath = Path.Combine(markerFolder, safeId + ".state");

                lock (MetadataRefreshMarkerLock)
                {
                    Directory.CreateDirectory(markerFolder);
                    var state = string.Empty;
                    var markerExists = File.Exists(markerPath);
                    if (markerExists)
                    {
                        var parts = File.ReadAllText(markerPath).Trim().Split('|');
                        if (parts.Length > 0) state = parts[0].Trim();
                        if (parts.Length > 1)
                            int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out attempts);
                    }

                    var markerLastWriteUtc = markerExists
                        ? File.GetLastWriteTimeUtc(markerPath)
                        : DateTime.MinValue;
                    var age = markerExists
                        ? DateTime.UtcNow - markerLastWriteUtc
                        : TimeSpan.MaxValue;
                    var providerRefreshCompleted = markerExists &&
                        cachedItem != null &&
                        cachedItem.DateLastRefreshed.UtcDateTime > markerLastWriteUtc;

                    if (string.Equals(state, "success", StringComparison.OrdinalIgnoreCase))
                    {
                        if (IsProviderMetadataReady(hasEmbyOverview, requiresPrimaryImage, hasEmbyPrimaryImage))
                        {
                            decision = "Erfolg";
                            _logger.Info(
                                "SMD-METADATA-RETRY: Typ={0} | Titel={1} | EmbyOverview=vorhanden | EmbyPrimary={2} | PrimaryErforderlich={3} | Status=Erfolgreich | ForceUpdate=false | Versuche={4}",
                                mediaType, itemTitle ?? "-", hasEmbyPrimaryImage, requiresPrimaryImage, attempts);
                            return false;
                        }

                        // A previously successful Overview or required Primary disappeared.
                        // Reopen the item and explicitly queue Emby's metadata and image providers.
                        var missingSuccessData = hasEmbyOverview ? "EmbyPrimaryFehltErneut" : "BeschreibungFehltErneut";
                        return StartProviderRefreshOrChannelImport(
                            cachedItem, markerPath, attempts + 1, itemTitle, mediaType,
                            requiresPrimaryImage, missingSuccessData, out decision);
                    }

                    if (string.Equals(state, "pending", StringComparison.OrdinalIgnoreCase))
                    {
                        if (providerRefreshCompleted)
                        {
                            if (IsProviderMetadataReady(hasEmbyOverview, requiresPrimaryImage, hasEmbyPrimaryImage))
                            {
                                File.WriteAllText(
                                    markerPath,
                                    "success|" + attempts.ToString(CultureInfo.InvariantCulture),
                                    Encoding.UTF8);
                                decision = "ProviderMetadatenUndPrimaryGespeichert";
                                _logger.Info(
                                    "SMD-METADATA-RETRY: Typ={0} | Titel={1} | EmbyOverview=vorhanden | EmbyPrimary={2} | PrimaryErforderlich={3} | ProviderRefreshNachMarker=ja | Status=Erfolgreich | ForceUpdate=false | Versuche={4}",
                                    mediaType, itemTitle ?? "-", hasEmbyPrimaryImage, requiresPrimaryImage, attempts);
                                return false;
                            }

                            // Emby completed the provider refresh but did not store all
                            // required data. Begin the same bounded backoff from completion.
                            File.WriteAllText(
                                markerPath,
                                "failed|" + attempts.ToString(CultureInfo.InvariantCulture),
                                Encoding.UTF8);
                            decision = !hasEmbyOverview
                                ? "ProviderRefreshAbgeschlossenOhneOverview"
                                : "ProviderRefreshAbgeschlossenOhnePrimary";
                            var completedRetryInterval = GetMetadataRetryInterval(attempts);
                            _logger.Info(
                                "SMD-METADATA-RETRY: Typ={0} | Titel={1} | EmbyOverview={2} | EmbyPrimary={3} | PrimaryErforderlich={4} | ProviderRefreshNachMarker=ja | Status={5} | ForceUpdate=false | Versuch={6} | NaechstesRetryIntervallMinuten={7}",
                                mediaType, itemTitle ?? "-", hasEmbyOverview ? "vorhanden" : "fehlt",
                                hasEmbyPrimaryImage, requiresPrimaryImage, decision, attempts, (int)completedRetryInterval.TotalMinutes);
                            return false;
                        }

                        var queueState = "ChannelItemNochNichtGespeichert";
                        if (cachedItem != null && cachedItem.InternalId > 0)
                        {
                            if (IsProviderRefreshPending(cachedItem, out queueState))
                            {
                                decision = "ProviderRefresh" + queueState;
                                _logger.Info(
                                    "SMD-METADATA-PROVIDER-QUEUE: Typ={0} | Titel={1} | InternalId={2} | Status={3} | MarkerAlterMinuten={4} | MarkerVersuche={5} | NeueAnforderung=false",
                                    mediaType, itemTitle ?? "-", cachedItem.InternalId, queueState,
                                    Math.Max(0, (int)age.TotalMinutes), attempts);
                                return false;
                            }

                            // If Emby's queue cannot be inspected, fail closed. Sending
                            // another request could create a duplicate while an unseen job runs.
                            if (string.Equals(queueState, "QueueStatusNichtLesbar", StringComparison.OrdinalIgnoreCase))
                            {
                                decision = "ProviderQueueStatusNichtLesbar";
                                _logger.Warn(
                                    "SMD-METADATA-PROVIDER-QUEUE: Keine neue Anforderung, weil Embys Queue-Status nicht lesbar ist | Typ={0} | Titel={1} | InternalId={2} | MarkerAlterMinuten={3}",
                                    mediaType, itemTitle ?? "-", cachedItem.InternalId, Math.Max(0, (int)age.TotalMinutes));
                                return false;
                            }
                        }

                        var pendingRecoveryInterval = TimeSpan.FromMinutes(MDBListPendingRecoveryMinutes);
                        if (age < pendingRecoveryInterval)
                        {
                            decision = "ProviderauftragImStartfenster";
                            var remainingMinutes = Math.Max(0, (int)Math.Ceiling((pendingRecoveryInterval - age).TotalMinutes));
                            _logger.Info(
                                "SMD-METADATA-RETRY: Typ={0} | Titel={1} | EmbyOverview={2} | ProviderRefreshNachMarker=false | QueueStatus={3} | Status={4} | ForceUpdate=false | WiederaufnahmeInMinuten={5} | Versuch={6}",
                                mediaType, itemTitle ?? "-", hasEmbyOverview ? "vorhanden" : "fehlt",
                                queueState, decision, remainingMinutes, attempts);
                            return false;
                        }

                        // Legacy pending markers may outlive the queue request. If Emby no
                        // longer reports a running/queued job and DateLastRefreshed has not
                        // advanced, re-submit the same logical attempt. Do not increment the
                        // provider-failure counter until a refresh has actually completed.
                        _logger.Warn(
                            "SMD-METADATA-RETRY: Verwaister Providerauftrag wird wieder aufgenommen | Typ={0} | Titel={1} | QueueStatus={2} | MarkerAlterMinuten={3} | ProviderRefreshNachMarker=false | VersuchBleibt={4}",
                            mediaType, itemTitle ?? "-", queueState, Math.Max(0, (int)age.TotalMinutes), attempts);
                        return StartProviderRefreshOrChannelImport(
                            cachedItem, markerPath, attempts, itemTitle, mediaType,
                            requiresPrimaryImage, "VerwaisterProviderauftrag", out decision);
                    }

                    if (string.Equals(state, "failed", StringComparison.OrdinalIgnoreCase))
                    {
                        if (IsProviderMetadataReady(hasEmbyOverview, requiresPrimaryImage, hasEmbyPrimaryImage))
                        {
                            File.WriteAllText(
                                markerPath,
                                "success|" + attempts.ToString(CultureInfo.InvariantCulture),
                                Encoding.UTF8);
                            decision = "ProviderDatenNachFehlerGespeichert";
                            _logger.Info(
                                "SMD-METADATA-RETRY: Typ={0} | Titel={1} | EmbyOverview=vorhanden | EmbyPrimary={2} | PrimaryErforderlich={3} | Status=Erfolgreich | Quelle=SpaeterGespeichert | ForceUpdate=false | Versuche={4}",
                                mediaType, itemTitle ?? "-", hasEmbyPrimaryImage, requiresPrimaryImage, attempts);
                            return false;
                        }

                        var elapsedRetryInterval = GetMetadataRetryInterval(attempts);
                        if (age < elapsedRetryInterval)
                        {
                            decision = "WartezeitNachProviderfehler";
                            var remainingMinutes = Math.Max(0, (int)Math.Ceiling((elapsedRetryInterval - age).TotalMinutes));
                            _logger.Info(
                                "SMD-METADATA-RETRY: Typ={0} | Titel={1} | EmbyOverview=fehlt | Status={2} | ForceUpdate=false | NaechsterVersuchInMinuten={3} | Versuche={4}",
                                mediaType, itemTitle ?? "-", decision, remainingMinutes, attempts);
                            return false;
                        }

                        return StartProviderRefreshOrChannelImport(
                            cachedItem, markerPath, attempts + 1, itemTitle, mediaType,
                            requiresPrimaryImage, "RetryNachProviderfehler", out decision);
                    }

                    // A new marker always requests one provider import, even when an
                    // older Overview is cached. Existing ChannelItems use IProviderManager;
                    // items not yet persisted are created through Emby's normal channel import.
                    return StartProviderRefreshOrChannelImport(
                        cachedItem, markerPath, attempts + 1, itemTitle, mediaType,
                        requiresPrimaryImage, attempts == 0 ? "Erstversuch" : "Wiederholung", out decision);
                }
            }
            catch (Exception ex)
            {
                decision = "Markerfehler";
                _logger.Warn(
                    "SMD-METADATA-RETRY: Marker konnte nicht verwaltet werden | Typ={0} | Titel={1} | Fehler={2} | EmbyOverview={3} | ForceUpdate=true",
                    mediaType, itemTitle ?? "-", ex.Message, hasEmbyOverview);
                return true;
            }
        }

        private bool StartProviderRefreshOrChannelImport(
            BaseItem cachedItem,
            string markerPath,
            int attempts,
            string itemTitle,
            string mediaType,
            bool refreshImages,
            string reason,
            out string decision)
        {
            var queueState = "ChannelItemNochNichtGespeichert";
            var internalId = cachedItem == null ? 0L : cachedItem.InternalId;
            var markerAlreadyPending = false;
            if (File.Exists(markerPath))
            {
                var existingMarkerParts = File.ReadAllText(markerPath).Trim().Split('|');
                markerAlreadyPending = existingMarkerParts.Length > 0 &&
                    string.Equals(existingMarkerParts[0].Trim(), "pending", StringComparison.OrdinalIgnoreCase);
            }

            if (cachedItem != null && internalId > 0)
            {
                var providerJobPending = IsProviderRefreshPending(cachedItem, out queueState);
                if (providerJobPending)
                {
                    // Preserve the original marker timestamp for an existing pending request.
                    // If this is a new retry request that found another active/queued job,
                    // start a pending marker now so its eventual completion can be observed.
                    if (!markerAlreadyPending)
                    {
                        File.WriteAllText(
                            markerPath,
                            "pending|" + attempts.ToString(CultureInfo.InvariantCulture),
                            Encoding.UTF8);
                    }

                    decision = reason + "QueueBereitsAusstehend";
                    _logger.Info(
                        "SMD-METADATA-PROVIDER-QUEUE: Typ={0} | Titel={1} | InternalId={2} | Status={3} | MarkerVersuche={4} | MarkerZeitstempel={5} | NeueAnforderung=false",
                        mediaType, itemTitle ?? "-", internalId, queueState, Math.Max(0, attempts - 1),
                        markerAlreadyPending ? "beibehalten" : "neu-gesetzt");
                    return false;
                }

                if (string.Equals(queueState, "QueueStatusNichtLesbar", StringComparison.OrdinalIgnoreCase))
                {
                    decision = reason + "QueueStatusNichtLesbar";
                    _logger.Warn(
                        "SMD-METADATA-PROVIDER-QUEUE: Keine neue Anforderung, weil Embys Queue-Status nicht lesbar ist | Typ={0} | Titel={1} | InternalId={2} | Grund={3}",
                        mediaType, itemTitle ?? "-", internalId, reason);
                    return false;
                }
            }

            File.WriteAllText(
                markerPath,
                "pending|" + attempts.ToString(CultureInfo.InvariantCulture),
                Encoding.UTF8);

            if (cachedItem != null && internalId > 0 &&
                TryQueueProviderRefresh(cachedItem, itemTitle, mediaType, refreshImages, out queueState))
            {
                decision = reason + "ProviderQueue";
                var retryInterval = GetMetadataRetryInterval(attempts);
                _logger.Info(
                    "SMD-METADATA-RETRY: Typ={0} | Titel={1} | EmbyOverview={2} | Status={3} | ForceUpdate=false | Versuch={4} | NaechstesRetryIntervallMinuten={5}",
                    mediaType, itemTitle ?? "-", string.IsNullOrWhiteSpace(cachedItem.Overview) ? "fehlt" : "vorhanden",
                    decision, attempts, (int)retryInterval.TotalMinutes);
                _logger.Info(
                    "SMD-METADATA-PROVIDER-QUEUE: Typ={0} | Titel={1} | InternalId={2} | Status={3} | MetadataMode=FullRefresh | ImageMode={4} | ReplaceAllMetadata=false | ForceSave=true | Priority=Normal",
                    mediaType, itemTitle ?? "-", internalId, queueState, refreshImages ? "FullRefresh" : "default");
                return false;
            }

            decision = reason + "ChannelImport";
            var fallbackInterval = GetMetadataRetryInterval(attempts);
            _logger.Info(
                "SMD-METADATA-RETRY: Typ={0} | Titel={1} | EmbyOverview={2} | Status={3} | ForceUpdate=true | Versuch={4} | NaechstesRetryIntervallMinuten={5}",
                mediaType, itemTitle ?? "-", cachedItem != null && !string.IsNullOrWhiteSpace(cachedItem.Overview) ? "vorhanden" : "fehlt",
                decision, attempts, (int)fallbackInterval.TotalMinutes);
            _logger.Info(
                "SMD-METADATA-PROVIDER-QUEUE: Typ={0} | Titel={1} | InternalId={2} | Status={3} | Fallback=ForceUpdate",
                mediaType, itemTitle ?? "-", internalId, queueState);
            return true;
        }

        private bool IsProviderRefreshPending(BaseItem item, out string status)
        {
            status = "NichtAusstehend";
            try
            {
                if (_providerManager == null || item == null || item.InternalId <= 0)
                    return false;

                if (_providerManager.GetRefreshProgress(item.InternalId).HasValue)
                {
                    status = "BereitsInBearbeitung";
                    return true;
                }

                var queue = _providerManager.GetRefreshQueue();
                if (queue != null && queue.Any(entry => entry != null && entry.Item1 == item.InternalId))
                {
                    status = "BereitsInWarteschlange";
                    return true;
                }
            }
            catch (Exception ex)
            {
                status = "QueueStatusNichtLesbar";
                _logger.Warn(
                    "SMD-METADATA-PROVIDER-QUEUE: Queue-Status konnte nicht gelesen werden | InternalId={0} | Fehler={1}",
                    item == null ? 0 : item.InternalId, ex.Message);
            }

            return false;
        }

        private bool TryQueueProviderRefresh(
            BaseItem item,
            string itemTitle,
            string mediaType,
            bool refreshImages,
            out string status)
        {
            status = "QueueAnforderungFehlgeschlagen";
            try
            {
                if (_providerManager == null || _fileSystem == null || item == null || item.InternalId <= 0)
                {
                    status = "ProviderManagerOderInternalIdFehlt";
                    return false;
                }

                var options = new MetadataRefreshOptions(new DirectoryService(_fileSystem))
                {
                    MetadataRefreshMode = MetadataRefreshMode.FullRefresh,
                    ReplaceAllMetadata = false,
                    ForceSave = true,
                    IsAutomated = true
                };
                if (refreshImages)
                    options.ImageRefreshMode = MetadataRefreshMode.FullRefresh;

                // Only posterless Wikidata movies request a full image refresh. MDBList
                // and series retry behavior remains unchanged.
                // Emby's provider queue accepts BaseItem.InternalId (Int64), not BaseItem.Id (Guid).
                _providerManager.QueueRefresh(item.InternalId, options, RefreshPriority.Normal);
                status = "AnforderungUebergeben";

                // The queue may start immediately, so check both its pending list and progress.
                if (IsProviderRefreshPending(item, out var observedState))
                    status = observedState;
                return true;
            }
            catch (Exception ex)
            {
                status = "QueueFehler";
                _logger.ErrorException(
                    "SMD-METADATA-PROVIDER-QUEUE: Provider-Refresh konnte nicht eingereiht werden | Typ=" +
                    mediaType + " | Titel=" + (itemTitle ?? "-") + " | InternalId=" +
                    (item == null ? 0 : item.InternalId).ToString(CultureInfo.InvariantCulture),
                    ex);
                return false;
            }
        }

        private static BaseItem FindCachedWikidataMetadataItem(
            IEnumerable<BaseItem> discoveryItems,
            string metadataRefreshKey,
            string metadataSourceKey)
        {
            if (discoveryItems == null || string.IsNullOrWhiteSpace(metadataRefreshKey) ||
                string.IsNullOrWhiteSpace(metadataSourceKey))
                return null;
            foreach (var item in discoveryItems)
            {
                if (item == null || item.ProviderIds == null ||
                    !MoviePresenceService.IsSmartMediaDiscoveryItem(item))
                    continue;
                var storedSource = MoviePresenceService.GetProviderString(item.ProviderIds, "SmdMetadataRefreshSource");
                var storedKey = MoviePresenceService.GetProviderString(item.ProviderIds, "SmdMetadataRefreshItem");
                if (string.Equals(storedSource, metadataSourceKey, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(storedKey, metadataRefreshKey, StringComparison.OrdinalIgnoreCase))
                    return item;
            }
            return null;
        }

        private static BaseItem FindCachedMDBListItem(
            IEnumerable<BaseItem> discoveryItems,
            string metadataRefreshKey,
            int tmdbId,
            int tvdbId,
            string imdbId,
            string title,
            string originalTitle,
            int year)
        {
            if (discoveryItems == null) return null;

            foreach (var item in discoveryItems)
            {
                if (item == null || item.ProviderIds == null) continue;
                if (!string.Equals(
                    MoviePresenceService.GetProviderString(item.ProviderIds, "SmdMDBList"),
                    "1",
                    StringComparison.Ordinal))
                    continue;

                var storedItemKey = MoviePresenceService.GetProviderString(item.ProviderIds, "SmdMDBListItem");
                if (!string.IsNullOrWhiteSpace(storedItemKey))
                {
                    if (!string.Equals(storedItemKey, metadataRefreshKey, StringComparison.OrdinalIgnoreCase))
                        continue;
                }
                else if (!MatchesMDBListMetadataIdentity(item, tmdbId, tvdbId, imdbId, title, originalTitle, year))
                {
                    // Legacy items have no per-list key; retain their old identity fallback.
                    continue;
                }

                return item;
            }

            return null;
        }

        private static bool MatchesMDBListMetadataIdentity(
            BaseItem item,
            int tmdbId,
            int tvdbId,
            string imdbId,
            string title,
            string originalTitle,
            int year)
        {
            var comparableIdentifierFound = false;
            if (tmdbId > 0)
            {
                var storedTmdbId = MoviePresenceService.GetProviderInt(item.ProviderIds, "Tmdb");
                if (storedTmdbId > 0)
                {
                    comparableIdentifierFound = true;
                    if (storedTmdbId == tmdbId) return true;
                }
            }

            if (tvdbId > 0)
            {
                var storedTvdbId = MoviePresenceService.GetProviderInt(item.ProviderIds, "Tvdb");
                if (storedTvdbId > 0)
                {
                    comparableIdentifierFound = true;
                    if (storedTvdbId == tvdbId) return true;
                }
            }

            if (!string.IsNullOrWhiteSpace(imdbId))
            {
                var storedImdbId = MoviePresenceService.GetProviderString(item.ProviderIds, "Imdb");
                if (!string.IsNullOrWhiteSpace(storedImdbId))
                {
                    comparableIdentifierFound = true;
                    if (string.Equals(storedImdbId.Trim(), imdbId.Trim(), StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }

            if (comparableIdentifierFound) return false;
            if (year <= 0 || !item.ProductionYear.HasValue || item.ProductionYear.Value != year)
                return false;

            return MatchesMDBListTitleYear(title, item.Name, year, item.ProductionYear.Value) ||
                MatchesMDBListTitleYear(title, item.OriginalTitle, year, item.ProductionYear.Value) ||
                MatchesMDBListTitleYear(originalTitle, item.Name, year, item.ProductionYear.Value) ||
                MatchesMDBListTitleYear(originalTitle, item.OriginalTitle, year, item.ProductionYear.Value);
        }

        private static bool MatchesMDBListTitleYear(string leftTitle, string rightTitle, int leftYear, int rightYear)
        {
            var leftKey = MoviePresenceService.CreateTitleYearKey(leftTitle, leftYear);
            var rightKey = MoviePresenceService.CreateTitleYearKey(rightTitle, rightYear);
            return leftKey != null && string.Equals(leftKey, rightKey, StringComparison.Ordinal);
        }

        private static bool IsProviderMetadataReady(bool hasOverview, bool requiresPrimaryImage, bool hasPrimaryImage)
        {
            return hasOverview && (!requiresPrimaryImage || hasPrimaryImage);
        }

        private static TimeSpan GetMetadataRetryInterval(int attempts)
        {
            // Provider-managed channel items can arrive in large batches. Give Emby's asynchronous
            // provider pipeline time to process the first batch before sending another one.
            // The same backoff is shared by MDBList entries and Wikidata discovery movies.
            if (attempts <= 1) return TimeSpan.FromHours(1);
            if (attempts == 2) return TimeSpan.FromHours(3);
            if (attempts <= 4) return TimeSpan.FromHours(12);
            return TimeSpan.FromHours(24);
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

        public Task<DynamicImageResponse> GetChannelImage(ImageType type, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (type != ImageType.Primary && type != ImageType.Thumb && type != ImageType.Banner)
                return Task.FromResult(new DynamicImageResponse());

            var stream = typeof(SmartMediaDiscoveryChannel).Assembly.GetManifestResourceStream(
                "SmartMediaDiscovery.ChannelPoC.Assets.smd-banner.png");
            if (stream == null)
                return Task.FromResult(new DynamicImageResponse());

            // Emby's DynamicImageResponse uses Stream and Format; HasImage is not
            // part of the Emby API referenced by this project.
            return Task.FromResult(new DynamicImageResponse
            {
                Stream = stream,
                Format = ImageFormat.Png
            });
        }

        public IEnumerable<ImageType> GetSupportedChannelImages() =>
            new[] { ImageType.Primary, ImageType.Thumb, ImageType.Banner };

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
