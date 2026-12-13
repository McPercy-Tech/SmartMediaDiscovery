using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Logging;

namespace SmartMediaDiscovery.ChannelPoC
{
    internal sealed class MoviePresenceService
    {
        private readonly ILibraryManager _libraryManager;
        private readonly ILogger _logger;

        public MoviePresenceService(ILibraryManager libraryManager, ILogger logger)
        {
            _libraryManager = libraryManager ?? throw new ArgumentNullException(nameof(libraryManager));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public MoviePresenceSnapshot CreateEmbySnapshot(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var snapshotTimer = System.Diagnostics.Stopwatch.StartNew();

            var snapshot = new MoviePresenceSnapshot();
            // Do not require HasPath: Emby's library query can otherwise omit valid movie
            // records whose path is temporarily unavailable or not populated.
            var embyItems = _libraryManager.GetItemList(new InternalItemsQuery
            {
                IncludeItemTypes = new[] { "Movie" },
                Recursive = true,
                IsVirtualItem = false
            });

            var embyCount = 0;
            var ignoredDiscoveryItems = 0;
            if (embyItems != null)
            {
                foreach (var item in embyItems)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (item == null) continue;

                    // Emby can persist ChannelItemInfo entries in its item database and
                    // return them through GetItemList even when IsVirtualItem=false.
                    // Never let Smart Media Discovery match its own previous suggestions.
                    if (IsSmartMediaDiscoveryItem(item))
                    {
                        ignoredDiscoveryItems++;
                        snapshot.DiscoveryItems.Add(item);
                        continue;
                    }

                    embyCount++;
                    var tmdbId = GetProviderInt(item.ProviderIds, "Tmdb");
                    var imdbId = GetProviderString(item.ProviderIds, "Imdb");
                    var itemDetail = DescribeEmbyItem(item, imdbId, tmdbId);

                    if (tmdbId > 0)
                    {
                        snapshot.EmbyTmdbIds.Add(tmdbId);
                        var tmdbKey = tmdbId.ToString(CultureInfo.InvariantCulture);
                        AddFirst(snapshot.EmbyTmdbMatchDetails, tmdbKey, itemDetail);
                        if (!snapshot.EmbyTmdbItems.ContainsKey(tmdbId))
                            snapshot.EmbyTmdbItems.Add(tmdbId, item);
                    }

                    if (!string.IsNullOrWhiteSpace(imdbId))
                    {
                        var normalizedImdb = NormalizeImdb(imdbId);
                        snapshot.EmbyImdbIds.Add(normalizedImdb);
                        AddFirst(snapshot.EmbyImdbMatchDetails, normalizedImdb, itemDetail);
                        if (!snapshot.EmbyImdbItems.ContainsKey(normalizedImdb))
                            snapshot.EmbyImdbItems.Add(normalizedImdb, item);
                    }

                    if (item.ProductionYear.HasValue)
                    {
                        AddTitleMatch(snapshot.EmbyTitleYearKeys, snapshot.EmbyTitleYearMatchDetails,
                            item.Name, item.ProductionYear.Value, itemDetail);
                        AddTitleMatch(snapshot.EmbyTitleYearKeys, snapshot.EmbyTitleYearMatchDetails,
                            item.OriginalTitle, item.ProductionYear.Value, itemDetail);
                        var titleKey = CreateTitleYearKey(item.Name, item.ProductionYear.Value);
                        if (titleKey != null && !snapshot.EmbyTitleYearItems.ContainsKey(titleKey))
                            snapshot.EmbyTitleYearItems.Add(titleKey, item);
                        titleKey = CreateTitleYearKey(item.OriginalTitle, item.ProductionYear.Value);
                        if (titleKey != null && !snapshot.EmbyTitleYearItems.ContainsKey(titleKey))
                            snapshot.EmbyTitleYearItems.Add(titleKey, item);
                    }
                }
            }

            snapshotTimer.Stop();
            _logger.Info("SMD-PRESENCE: Emby-Bibliothek eingelesen | Filme={0} | eigene SMD-Kanaleinträge ignoriert={1} | IMDb-IDs={2} | TMDb-IDs={3} | Titel/Jahr={4} | DauerMs={5}",
                embyCount, ignoredDiscoveryItems, snapshot.EmbyImdbIds.Count, snapshot.EmbyTmdbIds.Count, snapshot.EmbyTitleYearKeys.Count,
                snapshotTimer.ElapsedMilliseconds);
            return snapshot;
        }

        internal static bool IsSmartMediaDiscoveryItem(BaseItem item)
        {
            if (item == null || item.ProviderIds == null) return false;
            foreach (var pair in item.ProviderIds)
            {
                if (string.Equals(pair.Key, "SmdDiscovery", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(pair.Value, "1", StringComparison.Ordinal))
                    return true;
                // Keep recognizing legacy channel objects even if Emby's metadata
                // refresh dropped the explicit marker but retained the status key.
                if (string.Equals(pair.Key, "SmdPresence", StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrWhiteSpace(pair.Value))
                    return true;
            }
            return false;
        }

        public MoviePresenceSnapshot CreateSnapshot(PluginConfiguration configuration, CancellationToken cancellationToken)
        {
            var snapshot = CreateEmbySnapshot(cancellationToken);
            if (configuration == null || !configuration.RadarrEnabled)
            {
                snapshot.RadarrCheckAttempted = false;
                snapshot.RadarrAvailable = false;
                _logger.Info("SMD-PRESENCE: Radarr-Abgleich übersprungen | RadarrEnabled=false");
                RefreshDiscoveryItemStatuses(snapshot);
                return snapshot;
            }

            snapshot.RadarrCheckAttempted = true;
            try
            {
                var radarrResult = RadarrClient.GetMoviesForPresence(configuration, cancellationToken);
                var radarrMovies = radarrResult == null || radarrResult.Movies == null
                    ? new List<RadarrMovie>() : radarrResult.Movies;
                snapshot.RadarrSnapshotStale = radarrResult != null && radarrResult.IsStale;
                snapshot.RadarrSnapshotAge = radarrResult == null ? TimeSpan.Zero : radarrResult.Age;
                foreach (var movie in radarrMovies)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (movie == null) continue;
                    var movieDetail = DescribeRadarrMovie(movie);
                    if (movie.TmdbId.HasValue && movie.TmdbId.Value > 0)
                    {
                        snapshot.RadarrTmdbIds.Add(movie.TmdbId.Value);
                        AddFirst(snapshot.RadarrTmdbMatchDetails, movie.TmdbId.Value.ToString(CultureInfo.InvariantCulture), movieDetail);
                    }
                    if (!string.IsNullOrWhiteSpace(movie.ImdbId))
                    {
                        var normalizedImdb = NormalizeImdb(movie.ImdbId);
                        snapshot.RadarrImdbIds.Add(normalizedImdb);
                        AddFirst(snapshot.RadarrImdbMatchDetails, normalizedImdb, movieDetail);
                    }
                    if (movie.Year.HasValue && movie.Year.Value > 0)
                        AddTitleMatch(snapshot.RadarrTitleYearKeys, snapshot.RadarrTitleYearMatchDetails,
                            movie.Title, movie.Year.Value, movieDetail);
                }

                snapshot.RadarrAvailable = true;
                var radarrSource = radarrResult != null && radarrResult.IsStale ? "letzter erfolgreicher Cache" :
                    (radarrResult != null && radarrResult.FromCache ? "Cache" : "frisch von Radarr");
                _logger.Info("SMD-PRESENCE: Radarr-Bestand verfügbar | RadarrUrl={0} | Filme={1} | IMDb-IDs={2} | TMDb-IDs={3} | Titel/Jahr={4} | Quelle={5} | CacheAlterSekunden={6} | AbrufMs={7}",
                    (configuration.RadarrUrl ?? string.Empty).Trim().TrimEnd('/'),
                    radarrMovies.Count, snapshot.RadarrImdbIds.Count, snapshot.RadarrTmdbIds.Count, snapshot.RadarrTitleYearKeys.Count,
                    radarrSource, radarrResult == null ? 0 : (int)radarrResult.Age.TotalSeconds,
                    radarrResult == null ? 0 : (int)radarrResult.FetchDuration.TotalMilliseconds);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                snapshot.RadarrAvailable = false;
                _logger.ErrorException("SMD-PRESENCE: Radarr-Bestandsabgleich fehlgeschlagen | RadarrUrl=" +
                    (configuration.RadarrUrl ?? string.Empty).Trim().TrimEnd('/'), ex);
            }

            RefreshDiscoveryItemStatuses(snapshot);
            return snapshot;
        }

        private void RefreshDiscoveryItemStatuses(MoviePresenceSnapshot snapshot)
        {
            var statuses = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var totals = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in snapshot.DiscoveryItems)
            {
                if (item == null) continue;
                var candidate = new DiscoveryMovie
                {
                    Title = item.Name,
                    OriginalTitle = item.OriginalTitle,
                    Year = item.ProductionYear,
                    Ids = new DiscoveryMovieIds
                    {
                        Imdb = GetProviderString(item.ProviderIds, "Imdb"),
                        Tmdb = GetProviderInt(item.ProviderIds, "Tmdb"),
                        Trakt = 0
                    }
                };
                var code = snapshot.GetPresenceCode(candidate);
                statuses[item.Id.ToString("N")] = code;
                int count;
                totals.TryGetValue(code, out count);
                totals[code] = count + 1;
            }
            MoviePresenceStatusRegistry.Replace(statuses, snapshot);
            _logger.Info("SMD-PRESENCE BADGE REGISTRY: gespeicherte SMD-Filme={0} | E={1} | R={2} | E+R={3} | NEU={4} | E?={5} | R?={6}",
                statuses.Count, GetTotal(totals, "E"), GetTotal(totals, "R"), GetTotal(totals, "ER"),
                GetTotal(totals, "NEW"), GetTotal(totals, "EQ"), GetTotal(totals, "RQ"));
        }

        private static int GetTotal(Dictionary<string, int> totals, string key)
        {
            int value;
            return totals.TryGetValue(key, out value) ? value : 0;
        }

        private static void AddFirst(Dictionary<string, string> map, string key, string detail)
        {
            if (map == null || string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(detail)) return;
            if (!map.ContainsKey(key)) map[key] = detail;
        }

        private static void AddTitleMatch(HashSet<string> keys, Dictionary<string, string> details,
            string title, int year, string detail)
        {
            var key = CreateTitleYearKey(title, year);
            if (key == null) return;
            keys.Add(key);
            AddFirst(details, key, detail);
        }

        private static string DescribeEmbyItem(BaseItem item, string imdbId, int tmdbId)
        {
            if (item == null) return "-";
            return "\"" + (item.Name ?? "(ohne Titel)") + "\" (Jahr=" +
                (item.ProductionYear.HasValue ? item.ProductionYear.Value.ToString(CultureInfo.InvariantCulture) : "-") +
                ", EmbyItemId=" + item.Id.ToString() + ", IMDb=" +
                (string.IsNullOrWhiteSpace(imdbId) ? "-" : imdbId.Trim()) + ", TMDb=" +
                (tmdbId > 0 ? tmdbId.ToString(CultureInfo.InvariantCulture) : "-") + ")";
        }

        private static string DescribeRadarrMovie(RadarrMovie movie)
        {
            if (movie == null) return "-";
            return "\"" + (movie.Title ?? "(ohne Titel)") + "\" (RadarrId=" +
                movie.Id.ToString(CultureInfo.InvariantCulture) + ", Jahr=" +
                (movie.Year.HasValue ? movie.Year.Value.ToString(CultureInfo.InvariantCulture) : "-") +
                ", IMDb=" + (string.IsNullOrWhiteSpace(movie.ImdbId) ? "-" : movie.ImdbId.Trim()) +
                ", TMDb=" + (movie.TmdbId.HasValue ? movie.TmdbId.Value.ToString(CultureInfo.InvariantCulture) : "-") +
                ", Datei=" + (movie.HasFile ? "ja" : "nein") +
                ", Überwacht=" + (movie.Monitored ? "ja" : "nein") + ")";
        }

        internal static int GetProviderInt(IDictionary<string, string> providerIds, string provider)
        {
            var value = GetProviderString(providerIds, provider);
            int parsed;
            return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed) ? parsed : 0;
        }

        internal static string GetProviderString(IDictionary<string, string> providerIds, string provider)
        {
            if (providerIds == null) return null;
            foreach (var pair in providerIds)
            {
                if (string.Equals(pair.Key, provider, StringComparison.OrdinalIgnoreCase))
                    return pair.Value;
            }
            return null;
        }

        private static string NormalizeImdb(string value)
        {
            return (value ?? string.Empty).Trim();
        }

        public static void AddTitleKey(HashSet<string> target, string title, int year)
        {
            if (string.IsNullOrWhiteSpace(title) || year <= 0) return;
            var normalized = NormalizeTitle(StripDisplayYearSuffix(title, year));
            if (normalized.Length > 0)
                target.Add(normalized + "|" + year.ToString(CultureInfo.InvariantCulture));
        }

        public static string CreateTitleYearKey(string title, int year)
        {
            if (string.IsNullOrWhiteSpace(title) || year <= 0) return null;
            var normalizedTitle = StripDisplayYearSuffix(title, year);
            var normalized = NormalizeTitle(normalizedTitle);
            return normalized.Length == 0 ? null : normalized + "|" + year.ToString(CultureInfo.InvariantCulture);
        }

        public static string StripStatusPrefix(string title)
        {
            var value = (title ?? string.Empty).Trim();
            // Compatibility for already-persisted 0.3.12 channel items. Never pass
            // visual status markers to Emby metadata providers or Radarr title lookup.
            string[] markers = { "[E+R]", "[NEU]", "[E?]", "[R?]", "[E]", "[R]" };
            foreach (var marker in markers)
            {
                if (value.StartsWith(marker, StringComparison.OrdinalIgnoreCase))
                    return value.Substring(marker.Length).TrimStart();
            }
            return value;
        }

        public static string StripDisplayYearSuffix(string title, int year)
        {
            var value = StripStatusPrefix(title);
            if (value.Length == 0 || year <= 0) return value;
            var suffix = "(" + year.ToString(CultureInfo.InvariantCulture) + ")";
            if (value.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                return value.Substring(0, value.Length - suffix.Length).TrimEnd();
            return value;
        }

        public static bool ContainsTitleYear(HashSet<string> keys, string title, int year)
        {
            var key = CreateTitleYearKey(title, year);
            return keys != null && key != null && keys.Contains(key);
        }

        private static string NormalizeTitle(string title)
        {
            var decomposed = title.Normalize(NormalizationForm.FormD);
            var builder = new StringBuilder(decomposed.Length);
            foreach (var character in decomposed)
            {
                var category = CharUnicodeInfo.GetUnicodeCategory(character);
                if (category == UnicodeCategory.NonSpacingMark || category == UnicodeCategory.SpacingCombiningMark)
                    continue;
                if (char.IsLetterOrDigit(character))
                    builder.Append(char.ToLowerInvariant(character));
            }
            return builder.ToString();
        }
    }

    internal sealed class MoviePresenceSnapshot
    {
        public MoviePresenceSnapshot()
        {
            EmbyTmdbIds = new HashSet<int>();
            EmbyImdbIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            EmbyTitleYearKeys = new HashSet<string>(StringComparer.Ordinal);
            RadarrTmdbIds = new HashSet<int>();
            RadarrImdbIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            RadarrTitleYearKeys = new HashSet<string>(StringComparer.Ordinal);
            EmbyTmdbMatchDetails = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            EmbyImdbMatchDetails = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            EmbyTitleYearMatchDetails = new Dictionary<string, string>(StringComparer.Ordinal);
            RadarrTmdbMatchDetails = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            RadarrImdbMatchDetails = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            RadarrTitleYearMatchDetails = new Dictionary<string, string>(StringComparer.Ordinal);
            DiscoveryItems = new List<BaseItem>();
            EmbyTmdbItems = new Dictionary<int, BaseItem>();
            EmbyImdbItems = new Dictionary<string, BaseItem>(StringComparer.OrdinalIgnoreCase);
            EmbyTitleYearItems = new Dictionary<string, BaseItem>(StringComparer.Ordinal);
        }

        public List<BaseItem> DiscoveryItems { get; private set; }
        public Dictionary<int, BaseItem> EmbyTmdbItems { get; private set; }
        public Dictionary<string, BaseItem> EmbyImdbItems { get; private set; }
        public Dictionary<string, BaseItem> EmbyTitleYearItems { get; private set; }
        public bool RadarrSnapshotStale { get; set; }
        public TimeSpan RadarrSnapshotAge { get; set; }

        public HashSet<int> EmbyTmdbIds { get; private set; }
        public HashSet<string> EmbyImdbIds { get; private set; }
        public HashSet<string> EmbyTitleYearKeys { get; private set; }
        public HashSet<int> RadarrTmdbIds { get; private set; }
        public HashSet<string> RadarrImdbIds { get; private set; }
        public HashSet<string> RadarrTitleYearKeys { get; private set; }
        public Dictionary<string, string> EmbyTmdbMatchDetails { get; private set; }
        public Dictionary<string, string> EmbyImdbMatchDetails { get; private set; }
        public Dictionary<string, string> EmbyTitleYearMatchDetails { get; private set; }
        public Dictionary<string, string> RadarrTmdbMatchDetails { get; private set; }
        public Dictionary<string, string> RadarrImdbMatchDetails { get; private set; }
        public Dictionary<string, string> RadarrTitleYearMatchDetails { get; private set; }
        public bool RadarrCheckAttempted { get; set; }
        public bool RadarrAvailable { get; set; }

        public BaseItem FindEmbyItem(DiscoveryMovie movie)
        {
            if (movie == null) return null;
            BaseItem item;
            var tmdbId = movie.Ids == null ? 0 : movie.Ids.Tmdb.GetValueOrDefault();
            var imdbId = movie.Ids == null ? null : movie.Ids.Imdb;
            var year = movie.Year.GetValueOrDefault();

            if (tmdbId > 0 && EmbyTmdbItems.TryGetValue(tmdbId, out item)) return item;
            if (!string.IsNullOrWhiteSpace(imdbId) && EmbyImdbItems.TryGetValue(imdbId.Trim(), out item)) return item;
            var titleKey = MoviePresenceService.CreateTitleYearKey(movie.Title, year);
            if (titleKey != null && EmbyTitleYearItems.TryGetValue(titleKey, out item)) return item;
            titleKey = MoviePresenceService.CreateTitleYearKey(movie.OriginalTitle, year);
            if (titleKey != null && EmbyTitleYearItems.TryGetValue(titleKey, out item)) return item;
            return null;
        }

        public string ExplainEmbyMatch(DiscoveryMovie movie)
        {
            if (movie == null) return "kein Discovery-Datensatz";
            var tmdbId = movie.Ids == null ? 0 : movie.Ids.Tmdb.GetValueOrDefault();
            var imdbId = movie.Ids == null ? null : movie.Ids.Imdb;
            var year = movie.Year.GetValueOrDefault();

            if (tmdbId > 0 && EmbyTmdbIds.Contains(tmdbId)) return "TMDb-ID " + tmdbId;
            if (!string.IsNullOrWhiteSpace(imdbId) && EmbyImdbIds.Contains(imdbId.Trim())) return "IMDb-ID " + imdbId.Trim();
            if (MoviePresenceService.ContainsTitleYear(EmbyTitleYearKeys, movie.Title, year)) return "deutscher/primärer Titel + Jahr";
            if (MoviePresenceService.ContainsTitleYear(EmbyTitleYearKeys, movie.OriginalTitle, year)) return "Originaltitel + Jahr";
            return null;
        }

        public string ExplainRadarrMatch(DiscoveryMovie movie)
        {
            if (movie == null) return "kein Discovery-Datensatz";
            var tmdbId = movie.Ids == null ? 0 : movie.Ids.Tmdb.GetValueOrDefault();
            var imdbId = movie.Ids == null ? null : movie.Ids.Imdb;
            var year = movie.Year.GetValueOrDefault();

            if (tmdbId > 0 && RadarrTmdbIds.Contains(tmdbId)) return "TMDb-ID " + tmdbId;
            if (!string.IsNullOrWhiteSpace(imdbId) && RadarrImdbIds.Contains(imdbId.Trim())) return "IMDb-ID " + imdbId.Trim();
            if (MoviePresenceService.ContainsTitleYear(RadarrTitleYearKeys, movie.Title, year)) return "Titel + Jahr";
            if (MoviePresenceService.ContainsTitleYear(RadarrTitleYearKeys, movie.OriginalTitle, year)) return "Originaltitel + Jahr";
            return null;
        }

        public string DescribeEmbyMatch(DiscoveryMovie movie)
        {
            if (movie == null) return null;
            string detail;
            var tmdbId = movie.Ids == null ? 0 : movie.Ids.Tmdb.GetValueOrDefault();
            var imdbId = movie.Ids == null ? null : movie.Ids.Imdb;
            var year = movie.Year.GetValueOrDefault();
            if (tmdbId > 0 && EmbyTmdbMatchDetails.TryGetValue(tmdbId.ToString(CultureInfo.InvariantCulture), out detail)) return detail;
            if (!string.IsNullOrWhiteSpace(imdbId) && EmbyImdbMatchDetails.TryGetValue(imdbId.Trim(), out detail)) return detail;
            var titleKey = MoviePresenceService.CreateTitleYearKey(movie.Title, year);
            if (titleKey != null && EmbyTitleYearMatchDetails.TryGetValue(titleKey, out detail)) return detail;
            titleKey = MoviePresenceService.CreateTitleYearKey(movie.OriginalTitle, year);
            if (titleKey != null && EmbyTitleYearMatchDetails.TryGetValue(titleKey, out detail)) return detail;
            return null;
        }

        public string DescribeRadarrMatch(DiscoveryMovie movie)
        {
            if (movie == null) return null;
            string detail;
            var tmdbId = movie.Ids == null ? 0 : movie.Ids.Tmdb.GetValueOrDefault();
            var imdbId = movie.Ids == null ? null : movie.Ids.Imdb;
            var year = movie.Year.GetValueOrDefault();
            if (tmdbId > 0 && RadarrTmdbMatchDetails.TryGetValue(tmdbId.ToString(CultureInfo.InvariantCulture), out detail)) return detail;
            if (!string.IsNullOrWhiteSpace(imdbId) && RadarrImdbMatchDetails.TryGetValue(imdbId.Trim(), out detail)) return detail;
            var titleKey = MoviePresenceService.CreateTitleYearKey(movie.Title, year);
            if (titleKey != null && RadarrTitleYearMatchDetails.TryGetValue(titleKey, out detail)) return detail;
            titleKey = MoviePresenceService.CreateTitleYearKey(movie.OriginalTitle, year);
            if (titleKey != null && RadarrTitleYearMatchDetails.TryGetValue(titleKey, out detail)) return detail;
            return null;
        }

        public string GetPresenceCode(DiscoveryMovie movie)
        {
            var inEmby = ExplainEmbyMatch(movie) != null;
            var inRadarr = RadarrAvailable && ExplainRadarrMatch(movie) != null;
            var radarrAbsenceWasVerified = RadarrAvailable && !RadarrSnapshotStale;
            if (inEmby && inRadarr) return "ER";
            // A stale snapshot can still confirm a positive Radarr match, but a
            // missing movie cannot safely be called E-only or NEW after Radarr may
            // have changed. Keep the question mark for negative stale matches.
            if (inEmby && (!RadarrAvailable || (RadarrSnapshotStale && !inRadarr))) return "EQ";
            if (inEmby) return "E";
            if (inRadarr) return "R";
            if (radarrAbsenceWasVerified) return "NEW";
            return "RQ";
        }

        public string GetPresenceStatus(DiscoveryMovie movie)
        {
            switch (GetPresenceCode(movie))
            {
                case "ER": return "Bereits in Emby und Radarr";
                case "EQ": return "Bereits in Emby · Radarr ungeprüft";
                case "E": return "Bereits in Emby";
                case "R": return "Bereits bei Radarr";
                case "NEW": return "Noch nicht vorhanden";
                default: return RadarrCheckAttempted ? "Radarr-Prüfung fehlgeschlagen" : "Emby nicht gefunden · Radarr ungeprüft";
            }
        }

        public bool IsInEmby(DiscoveryMovie movie) { return ExplainEmbyMatch(movie) != null; }
        public bool IsInRadarr(DiscoveryMovie movie) { return ExplainRadarrMatch(movie) != null; }
    }

    // Emby 4.10 keeps the ProviderIds of already stored ChannelItems. The provider
    // IDs delivered by a later channel refresh therefore do not reliably replace an
    // old SmdPresence value. Keep the live state separate and resolve it by stable
    // Emby item ID, without recreating items or losing favourites/user data.
    internal static class MoviePresenceStatusRegistry
    {
        private static readonly object Sync = new object();
        private static Dictionary<string, string> _statusByItemId =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static MoviePresenceSnapshot _currentPresenceSnapshot;

        public static void Replace(IDictionary<string, string> statuses, MoviePresenceSnapshot presenceSnapshot)
        {
            var next = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (statuses != null)
            {
                foreach (var pair in statuses)
                    if (!string.IsNullOrWhiteSpace(pair.Key) && !string.IsNullOrWhiteSpace(pair.Value))
                        next[pair.Key] = pair.Value;
            }
            // Swap item statuses and their source snapshot atomically. Image requests
            // can resolve by item ID, or recompute from current stable IDs/title-year
            // when Emby did not return a matching cached ChannelItem in its query.
            lock (Sync)
            {
                _statusByItemId = next;
                _currentPresenceSnapshot = presenceSnapshot;
            }
        }

        public static bool TryGetStatus(BaseItem item, out string status)
        {
            status = null;
            if (item == null) return false;

            Dictionary<string, string> itemStatuses;
            MoviePresenceSnapshot presenceSnapshot;
            lock (Sync)
            {
                itemStatuses = _statusByItemId;
                presenceSnapshot = _currentPresenceSnapshot;
            }

            // Prefer the exact status calculated while reading this same Emby
            // ChannelItem. Only use identity-based matching when Emby did not return
            // that legacy/cached item to the snapshot query.
            if (itemStatuses.TryGetValue(item.Id.ToString("N"), out status))
                return true;

            if (MoviePresenceService.IsSmartMediaDiscoveryItem(item) && presenceSnapshot != null)
            {
                var candidate = new DiscoveryMovie
                {
                    Title = item.Name,
                    OriginalTitle = item.OriginalTitle,
                    Year = item.ProductionYear,
                    Ids = new DiscoveryMovieIds
                    {
                        Imdb = MoviePresenceService.GetProviderString(item.ProviderIds, "Imdb"),
                        Tmdb = MoviePresenceService.GetProviderInt(item.ProviderIds, "Tmdb"),
                        Trakt = 0
                    }
                };
                status = presenceSnapshot.GetPresenceCode(candidate);
                if (!string.IsNullOrWhiteSpace(status)) return true;
            }

            status = null;
            return false;
        }
    }
}
