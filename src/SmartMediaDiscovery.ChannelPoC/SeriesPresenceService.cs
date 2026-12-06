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
    internal sealed class SeriesPresenceService
    {
        private readonly ILibraryManager _libraryManager;
        private readonly ILogger _logger;

        public SeriesPresenceService(ILibraryManager libraryManager, ILogger logger)
        {
            _libraryManager = libraryManager ?? throw new ArgumentNullException(nameof(libraryManager));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public SeriesPresenceSnapshot CreateEmbySnapshot(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var snapshotTimer = System.Diagnostics.Stopwatch.StartNew();
            var snapshot = new SeriesPresenceSnapshot();
            var items = _libraryManager.GetItemList(new InternalItemsQuery
            {
                IncludeItemTypes = new[] { "Series" },
                Recursive = true,
                IsVirtualItem = false
            });
            var count = 0;
            var ignored = 0;
            if (items != null)
            {
                foreach (var item in items)
                {
                    token.ThrowIfCancellationRequested();
                    if (item == null) continue;
                    if (IsSmartMediaDiscoverySeries(item))
                    {
                        ignored++;
                        snapshot.DiscoveryItems.Add(item);
                        continue;
                    }
                    count++;
                    var tvdb = GetProviderInt(item.ProviderIds, "Tvdb");
                    var tmdb = GetProviderInt(item.ProviderIds, "Tmdb");
                    var imdb = GetProviderString(item.ProviderIds, "Imdb");
                    var detail = DescribeEmby(item, tvdb, tmdb, imdb);
                    if (tvdb > 0) AddFirst(snapshot.EmbyTvdbDetails, tvdb.ToString(CultureInfo.InvariantCulture), detail, snapshot.EmbyTvdbIds);
                    if (tmdb > 0) AddFirst(snapshot.EmbyTmdbDetails, tmdb.ToString(CultureInfo.InvariantCulture), detail, snapshot.EmbyTmdbIds);
                    if (!string.IsNullOrWhiteSpace(imdb)) AddFirst(snapshot.EmbyImdbDetails, imdb.Trim(), detail, snapshot.EmbyImdbIds);
                    if (item.ProductionYear.HasValue && item.ProductionYear.Value > 0)
                    {
                        AddTitle(snapshot.EmbyTitleYearKeys, snapshot.EmbyTitleYearDetails, item.Name, item.ProductionYear.Value, detail);
                        AddTitle(snapshot.EmbyTitleYearKeys, snapshot.EmbyTitleYearDetails, item.OriginalTitle, item.ProductionYear.Value, detail);
                    }
                }
            }
            snapshotTimer.Stop();
            _logger.Info("SMD-SERIES-PRESENCE: Emby-Serienbibliothek eingelesen | Serien={0} | eigene SMD-Serieneinträge ignoriert={1} | TVDB-IDs={2} | IMDb-IDs={3} | TMDb-IDs={4} | Titel/Jahr={5} | DauerMs={6}",
                count, ignored, snapshot.EmbyTvdbIds.Count, snapshot.EmbyImdbIds.Count, snapshot.EmbyTmdbIds.Count, snapshot.EmbyTitleYearKeys.Count,
                snapshotTimer.ElapsedMilliseconds);
            return snapshot;
        }

        public SeriesPresenceSnapshot CreateSnapshot(PluginConfiguration configuration, CancellationToken token)
        {
            var snapshot = CreateEmbySnapshot(token);
            if (configuration == null || !configuration.SonarrEnabled)
            {
                snapshot.SonarrCheckAttempted = false;
                snapshot.SonarrAvailable = false;
                _logger.Info("SMD-SERIES-PRESENCE: Sonarr-Abgleich übersprungen | SonarrEnabled=false");
                RefreshDiscoveryStatuses(snapshot);
                return snapshot;
            }

            snapshot.SonarrCheckAttempted = true;
            try
            {
                var result = SonarrClient.GetSeriesForPresence(configuration, token);
                var shows = result == null || result.Series == null ? new List<SonarrSeries>() : result.Series;
                snapshot.SonarrSnapshotStale = result != null && result.IsStale;
                snapshot.SonarrSnapshotAge = result == null ? TimeSpan.Zero : result.Age;
                foreach (var show in shows)
                {
                    token.ThrowIfCancellationRequested();
                    if (show == null) continue;
                    var detail = DescribeSonarr(show);
                    if (show.TvdbId > 0) AddFirst(snapshot.SonarrTvdbDetails, show.TvdbId.ToString(CultureInfo.InvariantCulture), detail, snapshot.SonarrTvdbIds);
                    if (show.TmdbId > 0) AddFirst(snapshot.SonarrTmdbDetails, show.TmdbId.ToString(CultureInfo.InvariantCulture), detail, snapshot.SonarrTmdbIds);
                    if (!string.IsNullOrWhiteSpace(show.ImdbId)) AddFirst(snapshot.SonarrImdbDetails, show.ImdbId.Trim(), detail, snapshot.SonarrImdbIds);
                    if (show.Year > 0) AddTitle(snapshot.SonarrTitleYearKeys, snapshot.SonarrTitleYearDetails, show.Title, show.Year, detail);
                }
                snapshot.SonarrAvailable = true;
                var source = result != null && result.IsStale ? "letzter erfolgreicher Cache" :
                    (result != null && result.FromCache ? "Cache" : "frisch von Sonarr");
                _logger.Info("SMD-SERIES-PRESENCE: Sonarr-Bestand verfügbar | SonarrUrl={0} | Serien={1} | TVDB-IDs={2} | IMDb-IDs={3} | TMDb-IDs={4} | Titel/Jahr={5} | Quelle={6} | CacheAlterSekunden={7} | AbrufMs={8}",
                    (configuration.SonarrUrl ?? string.Empty).Trim().TrimEnd('/'), shows.Count,
                    snapshot.SonarrTvdbIds.Count, snapshot.SonarrImdbIds.Count, snapshot.SonarrTmdbIds.Count,
                    snapshot.SonarrTitleYearKeys.Count, source, result == null ? 0 : (int)result.Age.TotalSeconds,
                    result == null ? 0 : (int)result.FetchDuration.TotalMilliseconds);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                snapshot.SonarrAvailable = false;
                _logger.ErrorException("SMD-SERIES-PRESENCE: Sonarr-Bestandsabgleich fehlgeschlagen | SonarrUrl=" +
                    (configuration.SonarrUrl ?? string.Empty).Trim().TrimEnd('/'), ex);
            }
            RefreshDiscoveryStatuses(snapshot);
            return snapshot;
        }

        private void RefreshDiscoveryStatuses(SeriesPresenceSnapshot snapshot)
        {
            var statuses = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var totals = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in snapshot.DiscoveryItems)
            {
                if (item == null) continue;
                var candidate = new DiscoverySeries
                {
                    Title = item.Name,
                    OriginalTitle = item.OriginalTitle,
                    Year = item.ProductionYear,
                    Ids = new DiscoverySeriesIds
                    {
                        Tvdb = GetProviderInt(item.ProviderIds, "Tvdb"),
                        Tmdb = GetProviderInt(item.ProviderIds, "Tmdb"),
                        Imdb = GetProviderString(item.ProviderIds, "Imdb")
                    }
                };
                var code = snapshot.GetPresenceCode(candidate);
                statuses[item.Id.ToString("N")] = code;
                int count; totals.TryGetValue(code, out count); totals[code] = count + 1;
            }
            SeriesPresenceStatusRegistry.Replace(statuses, snapshot);
            _logger.Info("SMD-SERIES-PRESENCE BADGE REGISTRY: gespeicherte SMD-Serien={0} | E={1} | S={2} | E+S={3} | NEU={4} | E?={5} | S?={6}",
                statuses.Count, GetTotal(totals, "E"), GetTotal(totals, "S"), GetTotal(totals, "ES"),
                GetTotal(totals, "NEW"), GetTotal(totals, "EQ"), GetTotal(totals, "SQ"));
        }

        private static int GetTotal(Dictionary<string, int> totals, string key)
        {
            int value; return totals.TryGetValue(key, out value) ? value : 0;
        }

        internal static bool IsSmartMediaDiscoverySeries(BaseItem item) =>
            string.Equals(GetProviderString(item == null ? null : item.ProviderIds, "SmdSeriesDiscovery"), "1", StringComparison.Ordinal) ||
            !string.IsNullOrWhiteSpace(GetProviderString(item == null ? null : item.ProviderIds, "SmdSeriesPresence"));

        internal static string GetProviderString(IDictionary<string, string> values, string key)
        {
            if (values == null) return null;
            foreach (var pair in values)
                if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase)) return pair.Value;
            return null;
        }

        internal static int GetProviderInt(IDictionary<string, string> values, string key)
        {
            int value;
            return int.TryParse(GetProviderString(values, key), NumberStyles.Integer, CultureInfo.InvariantCulture, out value) ? value : 0;
        }

        private static string DescribeEmby(BaseItem item, int tvdb, int tmdb, string imdb)
        {
            return "\"" + (item.Name ?? "(ohne Titel)") + "\" (Jahr=" +
                (item.ProductionYear.HasValue ? item.ProductionYear.Value.ToString(CultureInfo.InvariantCulture) : "-") +
                ", EmbyItemId=" + item.Id + ", TVDB=" + (tvdb > 0 ? tvdb.ToString(CultureInfo.InvariantCulture) : "-") +
                ", IMDb=" + (imdb ?? "-") + ", TMDb=" + (tmdb > 0 ? tmdb.ToString(CultureInfo.InvariantCulture) : "-") + ")";
        }

        private static string DescribeSonarr(SonarrSeries show)
        {
            return "\"" + (show.Title ?? "(ohne Titel)") + "\" (SonarrId=" + show.Id.ToString(CultureInfo.InvariantCulture) +
                ", Jahr=" + show.Year.ToString(CultureInfo.InvariantCulture) + ", TVDB=" + show.TvdbId.ToString(CultureInfo.InvariantCulture) +
                ", IMDb=" + (show.ImdbId ?? "-") + ", TMDb=" + show.TmdbId.ToString(CultureInfo.InvariantCulture) +
                ", Überwacht=" + (show.Monitored ? "ja" : "nein") + ")";
        }

        private static void AddFirst(Dictionary<string, string> details, string key, string detail, HashSet<int> intSet)
        {
            int parsed;
            if (!int.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed) || parsed <= 0) return;
            intSet.Add(parsed);
            if (!details.ContainsKey(key)) details[key] = detail;
        }

        private static void AddFirst(Dictionary<string, string> details, string key, string detail, HashSet<string> stringSet)
        {
            if (string.IsNullOrWhiteSpace(key)) return;
            stringSet.Add(key.Trim());
            if (!details.ContainsKey(key.Trim())) details[key.Trim()] = detail;
        }

        private static void AddTitle(HashSet<string> keys, Dictionary<string, string> details, string title, int year, string detail)
        {
            var key = MoviePresenceService.CreateTitleYearKey(title, year);
            if (key == null) return;
            keys.Add(key);
            if (!details.ContainsKey(key)) details[key] = detail;
        }
    }

    internal sealed class SeriesPresenceSnapshot
    {
        public SeriesPresenceSnapshot()
        {
            DiscoveryItems = new List<BaseItem>();
            EmbyTvdbIds = new HashSet<int>(); EmbyTmdbIds = new HashSet<int>(); EmbyImdbIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            SonarrTvdbIds = new HashSet<int>(); SonarrTmdbIds = new HashSet<int>(); SonarrImdbIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            EmbyTitleYearKeys = new HashSet<string>(StringComparer.Ordinal); SonarrTitleYearKeys = new HashSet<string>(StringComparer.Ordinal);
            EmbyTvdbDetails = NewIntMap(); EmbyTmdbDetails = NewIntMap(); SonarrTvdbDetails = NewIntMap(); SonarrTmdbDetails = NewIntMap();
            EmbyImdbDetails = NewStringMap(); SonarrImdbDetails = NewStringMap();
            EmbyTitleYearDetails = NewStringMap(); SonarrTitleYearDetails = NewStringMap();
        }

        private static Dictionary<string, string> NewIntMap() => new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<string, string> NewStringMap() => new Dictionary<string, string>(StringComparer.Ordinal);

        public List<BaseItem> DiscoveryItems { get; private set; }
        public HashSet<int> EmbyTvdbIds { get; private set; }
        public HashSet<int> EmbyTmdbIds { get; private set; }
        public HashSet<string> EmbyImdbIds { get; private set; }
        public HashSet<int> SonarrTvdbIds { get; private set; }
        public HashSet<int> SonarrTmdbIds { get; private set; }
        public HashSet<string> SonarrImdbIds { get; private set; }
        public HashSet<string> EmbyTitleYearKeys { get; private set; }
        public HashSet<string> SonarrTitleYearKeys { get; private set; }
        public Dictionary<string, string> EmbyTvdbDetails { get; private set; }
        public Dictionary<string, string> EmbyTmdbDetails { get; private set; }
        public Dictionary<string, string> EmbyImdbDetails { get; private set; }
        public Dictionary<string, string> EmbyTitleYearDetails { get; private set; }
        public Dictionary<string, string> SonarrTvdbDetails { get; private set; }
        public Dictionary<string, string> SonarrTmdbDetails { get; private set; }
        public Dictionary<string, string> SonarrImdbDetails { get; private set; }
        public Dictionary<string, string> SonarrTitleYearDetails { get; private set; }
        public bool SonarrCheckAttempted { get; set; }
        public bool SonarrAvailable { get; set; }
        public bool SonarrSnapshotStale { get; set; }
        public TimeSpan SonarrSnapshotAge { get; set; }

        public string ExplainEmbyMatch(DiscoverySeries series) => Explain(series, EmbyTvdbIds, EmbyTmdbIds, EmbyImdbIds, EmbyTitleYearKeys);
        public string ExplainSonarrMatch(DiscoverySeries series) => Explain(series, SonarrTvdbIds, SonarrTmdbIds, SonarrImdbIds, SonarrTitleYearKeys);

        private static string Explain(DiscoverySeries series, HashSet<int> tvdbs, HashSet<int> tmds, HashSet<string> imdbs, HashSet<string> titles)
        {
            if (series == null) return null;
            var ids = series.Ids;
            if (ids != null && ids.Tvdb.HasValue && ids.Tvdb.Value > 0 && tvdbs.Contains(ids.Tvdb.Value)) return "TVDB-ID " + ids.Tvdb.Value;
            if (ids != null && ids.Tmdb.HasValue && ids.Tmdb.Value > 0 && tmds.Contains(ids.Tmdb.Value)) return "TMDb-ID " + ids.Tmdb.Value;
            if (ids != null && !string.IsNullOrWhiteSpace(ids.Imdb) && imdbs.Contains(ids.Imdb.Trim())) return "IMDb-ID " + ids.Imdb.Trim();
            var year = series.Year.GetValueOrDefault();
            var key = MoviePresenceService.CreateTitleYearKey(series.Title, year);
            if (key != null && titles.Contains(key)) return "Titel/Jahr";
            key = MoviePresenceService.CreateTitleYearKey(series.OriginalTitle, year);
            return key != null && titles.Contains(key) ? "Originaltitel/Jahr" : null;
        }

        public string DescribeEmbyMatch(DiscoverySeries series) => Describe(series, EmbyTvdbDetails, EmbyTmdbDetails, EmbyImdbDetails, EmbyTitleYearDetails);
        public string DescribeSonarrMatch(DiscoverySeries series) => Describe(series, SonarrTvdbDetails, SonarrTmdbDetails, SonarrImdbDetails, SonarrTitleYearDetails);

        private static string Describe(DiscoverySeries series, Dictionary<string, string> tvdb, Dictionary<string, string> tmdb,
            Dictionary<string, string> imdb, Dictionary<string, string> titles)
        {
            if (series == null) return null;
            var ids = series.Ids;
            string detail;
            if (ids != null && ids.Tvdb.HasValue && tvdb.TryGetValue(ids.Tvdb.Value.ToString(CultureInfo.InvariantCulture), out detail)) return detail;
            if (ids != null && ids.Tmdb.HasValue && tmdb.TryGetValue(ids.Tmdb.Value.ToString(CultureInfo.InvariantCulture), out detail)) return detail;
            if (ids != null && !string.IsNullOrWhiteSpace(ids.Imdb) && imdb.TryGetValue(ids.Imdb.Trim(), out detail)) return detail;
            var key = MoviePresenceService.CreateTitleYearKey(series.Title, series.Year.GetValueOrDefault());
            if (key != null && titles.TryGetValue(key, out detail)) return detail;
            key = MoviePresenceService.CreateTitleYearKey(series.OriginalTitle, series.Year.GetValueOrDefault());
            return key != null && titles.TryGetValue(key, out detail) ? detail : null;
        }

        public string GetPresenceCode(DiscoverySeries series)
        {
            var inEmby = ExplainEmbyMatch(series) != null;
            var inSonarr = SonarrAvailable && ExplainSonarrMatch(series) != null;
            var absenceVerified = SonarrAvailable && !SonarrSnapshotStale;
            if (inEmby && inSonarr) return "ES";
            if (inEmby && (!SonarrAvailable || (SonarrSnapshotStale && !inSonarr))) return "EQ";
            if (inEmby) return "E";
            if (inSonarr) return "S";
            if (absenceVerified) return "NEW";
            return "SQ";
        }

        public string GetPresenceStatus(DiscoverySeries series)
        {
            switch (GetPresenceCode(series))
            {
                case "ES": return "Bereits in Emby und Sonarr";
                case "EQ": return "Bereits in Emby · Sonarr ungeprüft";
                case "E": return "Bereits in Emby";
                case "S": return "Bereits in Sonarr";
                case "NEW": return "Noch nicht vorhanden";
                default: return SonarrCheckAttempted ? "Sonarr-Prüfung fehlgeschlagen" : "Emby nicht gefunden · Sonarr ungeprüft";
            }
        }
    }

    internal static class SeriesPresenceStatusRegistry
    {
        private static readonly object Sync = new object();
        private static Dictionary<string, string> _statuses = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static SeriesPresenceSnapshot _currentPresenceSnapshot;

        public static void Replace(IDictionary<string, string> statuses, SeriesPresenceSnapshot presenceSnapshot)
        {
            var next = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (statuses != null)
                foreach (var pair in statuses)
                    if (!string.IsNullOrWhiteSpace(pair.Key) && !string.IsNullOrWhiteSpace(pair.Value)) next[pair.Key] = pair.Value;
            lock (Sync)
            {
                _statuses = next;
                _currentPresenceSnapshot = presenceSnapshot;
            }
        }

        public static bool TryGetStatus(BaseItem item, out string status)
        {
            status = null;
            if (item == null) return false;

            Dictionary<string, string> itemStatuses;
            SeriesPresenceSnapshot presenceSnapshot;
            lock (Sync)
            {
                itemStatuses = _statuses;
                presenceSnapshot = _currentPresenceSnapshot;
            }

            // Prefer the exact status calculated for this same cached ChannelItem;
            // otherwise re-evaluate by stable external IDs/title-year.
            if (itemStatuses.TryGetValue(item.Id.ToString("N"), out status))
                return true;

            if (SeriesPresenceService.IsSmartMediaDiscoverySeries(item) && presenceSnapshot != null)
            {
                var candidate = new DiscoverySeries
                {
                    Title = item.Name,
                    OriginalTitle = item.OriginalTitle,
                    Year = item.ProductionYear,
                    Ids = new DiscoverySeriesIds
                    {
                        Tvdb = SeriesPresenceService.GetProviderInt(item.ProviderIds, "Tvdb"),
                        Tmdb = SeriesPresenceService.GetProviderInt(item.ProviderIds, "Tmdb"),
                        Imdb = SeriesPresenceService.GetProviderString(item.ProviderIds, "Imdb")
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
