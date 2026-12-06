using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;

namespace SmartMediaDiscovery.ChannelPoC
{
    /// <summary>Sonarr 1 API integration. Uses the v3 API supported by Sonarr v3 and v4.</summary>
    internal static class SonarrClient
    {
        private static readonly ConcurrentDictionary<string, object> AddLocks = new ConcurrentDictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        private static readonly object CacheSync = new object();
        private static readonly SemaphoreSlim RefreshGate = new SemaphoreSlim(1, 1);
        private static List<SonarrSeries> _cachedSeries;
        private static DateTime _cacheRetrievedUtc;
        private static string _cacheUrl;
        private static string _cacheApiKey;
        private static DateTime _lastFailureUtc;
        private static string _lastFailureMessage;
        private static string _lastFailureUrl;
        private static string _lastFailureApiKey;
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(2);
        private static readonly TimeSpan CacheMaxStale = TimeSpan.FromMinutes(15);
        private static readonly TimeSpan FailureBackoff = TimeSpan.FromSeconds(45);
        private const int SeriesListTimeoutMs = 45000;

        private static HttpWebRequest CreateRequest(PluginConfiguration c, string path, string method, int timeoutMs = 15000)
        {
            if (c == null) throw new InvalidOperationException("Sonarr-Konfiguration fehlt.");
            var baseUrl = (c.SonarrUrl ?? string.Empty).Trim().TrimEnd('/');
            var key = (c.SonarrApiKey ?? string.Empty).Trim();
            if (baseUrl.Length == 0 || key.Length == 0) throw new InvalidOperationException("Sonarr-URL oder API-Key fehlt.");
            Uri uri;
            if (!Uri.TryCreate(baseUrl + path, UriKind.Absolute, out uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                throw new InvalidOperationException("Sonarr-URL ist ungültig.");
            var request = (HttpWebRequest)WebRequest.Create(uri);
            request.Method = method;
            request.Accept = "application/json";
            request.UserAgent = "SmartMediaDiscovery/7";
            request.Headers["X-Api-Key"] = key;
            request.Timeout = timeoutMs;
            request.ReadWriteTimeout = timeoutMs;
            request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            return request;
        }

        private static T Read<T>(PluginConfiguration c, string path, CancellationToken token, int timeoutMs = 15000)
        {
            var request = CreateRequest(c, path, "GET", timeoutMs);
            using (token.Register(() => request.Abort()))
            using (var response = (HttpWebResponse)request.GetResponse())
            using (var stream = response.GetResponseStream())
            {
                if (stream == null) throw new InvalidOperationException("Sonarr hat eine leere Antwort geliefert.");
                return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(stream);
            }
        }

        public static List<SonarrQualityProfile> GetQualityProfiles(PluginConfiguration c)
        {
            return Read<List<SonarrQualityProfile>>(c, "/api/v3/qualityprofile", CancellationToken.None) ?? new List<SonarrQualityProfile>();
        }

        public static List<SonarrRootFolder> GetRootFolders(PluginConfiguration c)
        {
            return Read<List<SonarrRootFolder>>(c, "/api/v3/rootfolder", CancellationToken.None) ?? new List<SonarrRootFolder>();
        }

        public static List<SonarrHistoryRecord> GetSeriesHistory(PluginConfiguration c, int seriesId, CancellationToken token)
        {
            if (seriesId <= 0) return new List<SonarrHistoryRecord>();
            return Read<List<SonarrHistoryRecord>>(c,
                "/api/v3/history/series?seriesId=" + seriesId.ToString(CultureInfo.InvariantCulture) +
                "&includeSeries=false&includeEpisode=true", token, 30000) ?? new List<SonarrHistoryRecord>();
        }

        public static List<SonarrEpisodeRecord> GetEpisodesForSeries(PluginConfiguration c, int seriesId, CancellationToken token)
        {
            if (seriesId <= 0) return new List<SonarrEpisodeRecord>();
            return Read<List<SonarrEpisodeRecord>>(c,
                "/api/v3/episode?seriesId=" + seriesId.ToString(CultureInfo.InvariantCulture), token, SeriesListTimeoutMs)
                ?? new List<SonarrEpisodeRecord>();
        }

        public static List<SonarrCommandRecord> GetCommands(PluginConfiguration c, CancellationToken token)
        {
            return Read<List<SonarrCommandRecord>>(c, "/api/v3/command", token, 20000)
                ?? new List<SonarrCommandRecord>();
        }

        public static List<SonarrQueueRecord> GetQueue(PluginConfiguration c, CancellationToken token)
        {
            const int pageSize = 500;
            var all = new List<SonarrQueueRecord>();
            for (var page = 1; page <= 5; page++)
            {
                var result = Read<SonarrQueueResponse>(c,
                    "/api/v3/queue?page=" + page.ToString(CultureInfo.InvariantCulture) +
                    "&pageSize=" + pageSize.ToString(CultureInfo.InvariantCulture) +
                    "&includeSeries=false&includeEpisode=true", token, 20000);
                if (result == null || result.Records == null) break;
                all.AddRange(result.Records.Where(x => x != null));
                if (all.Count >= result.TotalRecords || result.Records.Count == 0) break;
            }
            return all;
        }

        /// <summary>Search Sonarr's series catalog without adding or monitoring any result.</summary>
        public static List<SonarrSeriesLookup> SearchSeries(PluginConfiguration c, string term, CancellationToken token)
        {
            if (c == null || !c.SonarrEnabled)
                throw new InvalidOperationException("Die Sonarr-Verbindung ist in den SMD-Einstellungen nicht aktiviert.");
            term = (term ?? string.Empty).Trim();
            if (term.Length < 2) throw new ArgumentException("Bitte mindestens zwei Zeichen eingeben.");
            if (term.Length > 100) throw new ArgumentException("Der Suchbegriff darf höchstens 100 Zeichen lang sein.");

            var rows = Read<List<SonarrSeriesLookup>>(c,
                "/api/v3/series/lookup?term=" + Uri.EscapeDataString(term), token, SeriesListTimeoutMs)
                ?? new List<SonarrSeriesLookup>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            return rows.Where(x => x != null && !string.IsNullOrWhiteSpace(x.Title))
                .Where(x => seen.Add(x.TvdbId > 0
                    ? "tvdb:" + x.TvdbId.ToString(CultureInfo.InvariantCulture)
                    : "title:" + (MoviePresenceService.CreateTitleYearKey(x.Title, x.Year) ?? Uri.EscapeDataString(x.Title.Trim().ToLowerInvariant()))))
                .Take(50).ToList();
        }

        public static SonarrSeriesCacheResult GetSeriesForPresence(PluginConfiguration c, CancellationToken token)
        {
            if (c == null || !c.SonarrEnabled)
                return new SonarrSeriesCacheResult { Series = new List<SonarrSeries>(), RetrievedAtUtc = DateTime.UtcNow };

            var cached = GetCacheResult(c, false);
            if (cached != null && cached.Age <= CacheDuration) return cached;

            RefreshGate.Wait(token);
            try
            {
                cached = GetCacheResult(c, false);
                if (cached != null && cached.Age <= CacheDuration) return cached;

                bool insideBackoff;
                string recentFailure;
                lock (CacheSync)
                {
                    insideBackoff = _lastFailureUtc != DateTime.MinValue &&
                        string.Equals(_lastFailureUrl, NormalizeUrl(c.SonarrUrl), StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(_lastFailureApiKey, (c.SonarrApiKey ?? string.Empty).Trim(), StringComparison.Ordinal) &&
                        DateTime.UtcNow - _lastFailureUtc < FailureBackoff;
                    recentFailure = _lastFailureMessage;
                }
                if (insideBackoff)
                {
                    cached = GetCacheResult(c, true);
                    if (cached != null && cached.Age <= CacheMaxStale) { cached.IsStale = true; return cached; }
                    throw new TimeoutException("Sonarr-Bestandsabfrage für " + (c.SonarrUrl ?? "(URL fehlt)") +
                        " war kürzlich fehlgeschlagen; Wiederholungsabstand aktiv. " + (recentFailure ?? string.Empty));
                }

                var timer = Stopwatch.StartNew();
                try
                {
                    var series = Read<List<SonarrSeries>>(c, "/api/v3/series", token, SeriesListTimeoutMs) ?? new List<SonarrSeries>();
                    timer.Stop();
                    lock (CacheSync)
                    {
                        _cachedSeries = series;
                        _cacheRetrievedUtc = DateTime.UtcNow;
                        _cacheUrl = NormalizeUrl(c.SonarrUrl);
                        _cacheApiKey = (c.SonarrApiKey ?? string.Empty).Trim();
                        _lastFailureUtc = DateTime.MinValue; _lastFailureMessage = null; _lastFailureUrl = null; _lastFailureApiKey = null;
                    }
                    return new SonarrSeriesCacheResult { Series = new List<SonarrSeries>(series), RetrievedAtUtc = DateTime.UtcNow, FetchDuration = timer.Elapsed, FromCache = false, IsStale = false };
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    if (token.IsCancellationRequested) token.ThrowIfCancellationRequested();
                    lock (CacheSync)
                    {
                        _lastFailureUtc = DateTime.UtcNow; _lastFailureMessage = ex.GetType().Name + ": " + ex.Message;
                        _lastFailureUrl = NormalizeUrl(c.SonarrUrl); _lastFailureApiKey = (c.SonarrApiKey ?? string.Empty).Trim();
                    }
                    cached = GetCacheResult(c, true);
                    if (cached != null && cached.Age <= CacheMaxStale) { cached.IsStale = true; cached.FetchDuration = timer.Elapsed; return cached; }
                    throw new InvalidOperationException("Sonarr-Serienbestand unter " + (c.SonarrUrl ?? "(URL fehlt)") +
                        " konnte innerhalb von " + (SeriesListTimeoutMs / 1000).ToString(CultureInfo.InvariantCulture) + " Sekunden nicht gelesen werden.", ex);
                }
            }
            finally { RefreshGate.Release(); }
        }

        private static string NormalizeUrl(string value) => (value ?? string.Empty).Trim().TrimEnd('/');

        private static SonarrSeriesCacheResult GetCacheResult(PluginConfiguration c, bool allowStale)
        {
            lock (CacheSync)
            {
                if (c == null || !string.Equals(_cacheUrl, NormalizeUrl(c.SonarrUrl), StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(_cacheApiKey, (c.SonarrApiKey ?? string.Empty).Trim(), StringComparison.Ordinal) ||
                    _cachedSeries == null || _cacheRetrievedUtc == DateTime.MinValue) return null;
                var age = DateTime.UtcNow - _cacheRetrievedUtc;
                if (age < TimeSpan.Zero || (!allowStale && age > CacheDuration)) return null;
                return new SonarrSeriesCacheResult { Series = new List<SonarrSeries>(_cachedSeries), RetrievedAtUtc = _cacheRetrievedUtc,
                    Age = age, FromCache = true, IsStale = age > CacheDuration };
            }
        }

        public static void InvalidatePresenceCache()
        {
            lock (CacheSync)
            {
                _cachedSeries = null; _cacheRetrievedUtc = DateTime.MinValue; _cacheUrl = null; _cacheApiKey = null;
                _lastFailureUtc = DateTime.MinValue; _lastFailureMessage = null; _lastFailureUrl = null; _lastFailureApiKey = null;
            }
        }

        public static bool AddSeries(PluginConfiguration c, DiscoverySeries candidate, CancellationToken token,
            out string duplicateReason, out string lookupMethod, out int sonarrSeriesId, out DateTime sonarrRequestStartedUtc)
        {
            duplicateReason = null;
            lookupMethod = null;
            sonarrSeriesId = 0;
            sonarrRequestStartedUtc = DateTime.MinValue;
            if (c == null || !c.SonarrEnabled || !c.SonarrAddEnabled)
                throw new InvalidOperationException("Sonarr-Serienübergabe ist nicht aktiviert.");
            if (candidate == null || string.IsNullOrWhiteSpace(candidate.Title))
                throw new InvalidOperationException("Der Serientitel fehlt.");
            if (string.IsNullOrWhiteSpace(c.SonarrQualityProfileId) || string.IsNullOrWhiteSpace(c.SonarrRootFolderPath))
                throw new InvalidOperationException("Bitte Qualitätsprofil und Speicherordner in den Sonarr-Einstellungen auswählen.");

            var tvdb = candidate.Ids == null ? (int?)null : candidate.Ids.Tvdb;
            var imdb = candidate.Ids == null ? null : candidate.Ids.Imdb;
            var tmdb = candidate.Ids == null ? (int?)null : candidate.Ids.Tmdb;
            var lockKey = tvdb.HasValue && tvdb.Value > 0 ? "tvdb:" + tvdb.Value :
                (!string.IsNullOrWhiteSpace(imdb) ? "imdb:" + imdb : "title:" + MoviePresenceService.CreateTitleYearKey(candidate.Title, candidate.Year.GetValueOrDefault()));
            if (string.IsNullOrWhiteSpace(lockKey)) throw new InvalidOperationException("Die Serie hat keine eindeutige Kennung.");

            lock (AddLocks.GetOrAdd(lockKey, _ => new object()))
            {
                var current = Read<List<SonarrSeries>>(c, "/api/v3/series", token, SeriesListTimeoutMs) ?? new List<SonarrSeries>();
                duplicateReason = FindDuplicate(current, tvdb, imdb, tmdb, candidate.Title, candidate.Year);
                if (duplicateReason != null) return false;

                SonarrSeriesLookup match = null;
                if (tvdb.HasValue && tvdb.Value > 0)
                {
                    var byTvdb = Read<List<SonarrSeriesLookup>>(c, "/api/v3/series/lookup?term=" + Uri.EscapeDataString("tvdb:" + tvdb.Value.ToString(CultureInfo.InvariantCulture)), token);
                    match = FindByTvdb(byTvdb, tvdb.Value);
                    if (match != null) lookupMethod = "TVDB-ID " + tvdb.Value.ToString(CultureInfo.InvariantCulture);
                }
                if (match == null && !string.IsNullOrWhiteSpace(imdb))
                {
                    var byImdb = Read<List<SonarrSeriesLookup>>(c, "/api/v3/series/lookup?term=" + Uri.EscapeDataString("imdb:" + imdb.Trim()), token);
                    match = FindByImdb(byImdb, imdb, tvdb);
                    if (match != null) lookupMethod = "IMDb-ID " + imdb.Trim();
                }
                if (match == null)
                {
                    var byTitle = Read<List<SonarrSeriesLookup>>(c, "/api/v3/series/lookup?term=" + Uri.EscapeDataString(candidate.Title.Trim()), token);
                    match = FindSafeTitleYear(byTitle, candidate.Title, candidate.Year, tvdb, imdb);
                    if (match != null) lookupMethod = "Titel/Jahr-Fallback";
                }
                if (match == null || match.TvdbId <= 0)
                    throw new InvalidOperationException("Sonarr konnte die Serie nicht eindeutig über TVDB-ID, IMDb-ID oder Titel/Jahr auflösen. Es wurde nichts hinzugefügt.");

                // Re-read Sonarr immediately before the POST to close the race between lookup and add.
                current = Read<List<SonarrSeries>>(c, "/api/v3/series", token, SeriesListTimeoutMs) ?? new List<SonarrSeries>();
                duplicateReason = FindDuplicate(current, match.TvdbId, match.ImdbId ?? imdb, match.TmdbId > 0 ? (int?)match.TmdbId : tmdb, match.Title, match.Year);
                if (duplicateReason == null) duplicateReason = FindDuplicate(current, tvdb, imdb, tmdb, candidate.Title, candidate.Year);
                if (duplicateReason != null) return false;

                var payload = new SonarrSeriesAdd
                {
                    Title = match.Title,
                    Year = match.Year > 0 ? match.Year : candidate.Year.GetValueOrDefault(),
                    TvdbId = match.TvdbId,
                    TmdbId = match.TmdbId > 0 ? match.TmdbId : tmdb.GetValueOrDefault(),
                    ImdbId = string.IsNullOrWhiteSpace(match.ImdbId) ? imdb : match.ImdbId,
                    TitleSlug = match.TitleSlug,
                    Images = match.Images,
                    QualityProfileId = int.Parse(c.SonarrQualityProfileId, CultureInfo.InvariantCulture),
                    RootFolderPath = c.SonarrRootFolderPath,
                    Monitored = true,
                    SeasonFolder = true,
                    MonitorNewItems = "all",
                    SeriesType = string.IsNullOrWhiteSpace(match.SeriesType) ? "standard" : match.SeriesType,
                    AddOptions = new SonarrAddOptions { SearchForMissingEpisodes = true, Monitor = "all", IgnoreEpisodesWithFiles = true }
                };
                // Capture the timestamp before POST: Sonarr may start searching before
                // it returns the newly created series resource to this caller.
                sonarrRequestStartedUtc = DateTime.UtcNow;
                var request = CreateRequest(c, "/api/v3/series", "POST", SeriesListTimeoutMs);
                request.ContentType = "application/json";
                var bytes = Encoding.UTF8.GetBytes(Serialize(payload));
                request.ContentLength = bytes.Length;
                using (token.Register(() => request.Abort()))
                {
                    using (var stream = request.GetRequestStream()) stream.Write(bytes, 0, bytes.Length);
                    using (var response = (HttpWebResponse)request.GetResponse())
                    using (var responseStream = response.GetResponseStream())
                    {
                        if (responseStream != null)
                        {
                            try
                            {
                                var created = new DataContractJsonSerializer(typeof(SonarrSeries)).ReadObject(responseStream) as SonarrSeries;
                                if (created != null) sonarrSeriesId = created.Id;
                            }
                            catch (Exception ex)
                            {
                                if (token.IsCancellationRequested) throw;
                                // A successful POST must not be reported as a failed add merely
                                // because a compatible Sonarr response omitted or changed its body.
                                // Resolve the new series from the authoritative inventory below.
                                Trace.TraceWarning("Sonarr add response could not be parsed; resolving the created series by TVDB ID. {0}", ex.Message);
                            }
                        }
                    }
                }
                if (sonarrSeriesId <= 0)
                {
                    // Sonarr normally returns the created series resource. Fall back to
                    // an inventory re-read instead of losing the notification correlation.
                    var afterAdd = Read<List<SonarrSeries>>(c, "/api/v3/series", token, SeriesListTimeoutMs) ?? new List<SonarrSeries>();
                    var matchByTvdb = afterAdd.Where(x => x != null && x.TvdbId == match.TvdbId).ToList();
                    if (matchByTvdb.Count == 1) sonarrSeriesId = matchByTvdb[0].Id;
                }
                if (sonarrSeriesId <= 0)
                    throw new InvalidOperationException("Sonarr hat die Serie angelegt, aber die neue Sonarr-Series-ID konnte nicht ermittelt werden.");
                InvalidatePresenceCache();
                return true;
            }
        }

        private static SonarrSeriesLookup FindByTvdb(List<SonarrSeriesLookup> rows, int id)
        {
            if (rows == null) return null;
            var matches = rows.Where(x => x != null && x.TvdbId == id).ToList();
            return matches.Count == 1 ? matches[0] : null;
        }

        private static SonarrSeriesLookup FindByImdb(List<SonarrSeriesLookup> rows, string id, int? expectedTvdbId)
        {
            if (rows == null) return null;
            var matches = rows.Where(x => x != null && string.Equals(x.ImdbId, id, StringComparison.OrdinalIgnoreCase) &&
                (!expectedTvdbId.HasValue || expectedTvdbId.Value <= 0 || x.TvdbId == expectedTvdbId.Value)).ToList();
            return matches.Count == 1 ? matches[0] : null;
        }

        private static SonarrSeriesLookup FindSafeTitleYear(List<SonarrSeriesLookup> rows, string title, int? year, int? tvdb, string imdb)
        {
            if (rows == null || !year.HasValue || year.Value <= 0 || string.IsNullOrWhiteSpace(title)) return null;
            var key = MoviePresenceService.CreateTitleYearKey(title, year.Value);
            var matches = rows.Where(x => x != null && x.TvdbId > 0 && x.Year == year.Value &&
                string.Equals(MoviePresenceService.CreateTitleYearKey(x.Title, x.Year), key, StringComparison.Ordinal) &&
                (!tvdb.HasValue || tvdb.Value <= 0 || x.TvdbId == tvdb.Value) &&
                (string.IsNullOrWhiteSpace(imdb) || string.IsNullOrWhiteSpace(x.ImdbId) || string.Equals(x.ImdbId, imdb, StringComparison.OrdinalIgnoreCase)))
                .GroupBy(x => x.TvdbId).Select(g => g.First()).ToList();
            return matches.Count == 1 ? matches[0] : null;
        }

        public static string FindDuplicate(List<SonarrSeries> rows, int? tvdb, string imdb, int? tmdb, string title, int? year)
        {
            if (rows == null) return null;
            var titleKey = year.HasValue && year.Value > 0 ? MoviePresenceService.CreateTitleYearKey(title, year.Value) : null;
            foreach (var row in rows)
            {
                if (row == null) continue;
                if (tvdb.HasValue && tvdb.Value > 0 && row.TvdbId == tvdb.Value) return "TVDB-ID " + tvdb.Value.ToString(CultureInfo.InvariantCulture);
                if (!string.IsNullOrWhiteSpace(imdb) && string.Equals(row.ImdbId, imdb, StringComparison.OrdinalIgnoreCase)) return "IMDb-ID " + imdb;
                if (tmdb.HasValue && tmdb.Value > 0 && row.TmdbId == tmdb.Value) return "TMDb-ID " + tmdb.Value.ToString(CultureInfo.InvariantCulture);
                if (titleKey != null && row.Year > 0 && string.Equals(MoviePresenceService.CreateTitleYearKey(row.Title, row.Year), titleKey, StringComparison.Ordinal))
                    return "Titel/Jahr " + row.Title + " (" + row.Year.ToString(CultureInfo.InvariantCulture) + ")";
            }
            return null;
        }

        private static string Serialize<T>(T value)
        {
            using (var stream = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(T)).WriteObject(stream, value);
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }
    }

    internal sealed class SonarrSeriesCacheResult
    {
        public List<SonarrSeries> Series { get; set; }
        public DateTime RetrievedAtUtc { get; set; }
        public TimeSpan Age { get; set; }
        public TimeSpan FetchDuration { get; set; }
        public bool FromCache { get; set; }
        public bool IsStale { get; set; }
    }

    [DataContract]
    internal sealed class SonarrSeries
    {
        [DataMember(Name="id")] public int Id { get; set; }
        [DataMember(Name="tvdbId")] public int TvdbId { get; set; }
        [DataMember(Name="tmdbId")] public int TmdbId { get; set; }
        [DataMember(Name="imdbId")] public string ImdbId { get; set; }
        [DataMember(Name="title")] public string Title { get; set; }
        [DataMember(Name="year")] public int Year { get; set; }
        [DataMember(Name="monitored")] public bool Monitored { get; set; }
        [DataMember(Name="path")] public string Path { get; set; }
    }

    [DataContract]
    internal sealed class SonarrSeriesLookup
    {
        [DataMember(Name="title")] public string Title { get; set; }
        [DataMember(Name="alternateTitles")] public List<SonarrAlternateTitle> AlternateTitles { get; set; }
        [DataMember(Name="year")] public int Year { get; set; }
        [DataMember(Name="overview")] public string Overview { get; set; }
        [DataMember(Name="tvdbId")] public int TvdbId { get; set; }
        [DataMember(Name="tmdbId")] public int TmdbId { get; set; }
        [DataMember(Name="imdbId")] public string ImdbId { get; set; }
        [DataMember(Name="titleSlug")] public string TitleSlug { get; set; }
        [DataMember(Name="seriesType")] public string SeriesType { get; set; }
        [DataMember(Name="images")] public List<SonarrImage> Images { get; set; }
    }

    [DataContract]
    internal sealed class SonarrSeriesAdd
    {
        [DataMember(Name="title")] public string Title { get; set; }
        [DataMember(Name="year")] public int Year { get; set; }
        [DataMember(Name="tvdbId")] public int TvdbId { get; set; }
        [DataMember(Name="tmdbId")] public int TmdbId { get; set; }
        [DataMember(Name="imdbId", EmitDefaultValue=false)] public string ImdbId { get; set; }
        [DataMember(Name="titleSlug")] public string TitleSlug { get; set; }
        [DataMember(Name="images")] public List<SonarrImage> Images { get; set; }
        [DataMember(Name="qualityProfileId")] public int QualityProfileId { get; set; }
        [DataMember(Name="rootFolderPath")] public string RootFolderPath { get; set; }
        [DataMember(Name="monitored")] public bool Monitored { get; set; }
        [DataMember(Name="seasonFolder")] public bool SeasonFolder { get; set; }
        [DataMember(Name="monitorNewItems")] public string MonitorNewItems { get; set; }
        [DataMember(Name="seriesType")] public string SeriesType { get; set; }
        [DataMember(Name="addOptions")] public SonarrAddOptions AddOptions { get; set; }
    }

    [DataContract]
    internal sealed class SonarrAddOptions
    {
        [DataMember(Name="searchForMissingEpisodes")] public bool SearchForMissingEpisodes { get; set; }
        [DataMember(Name="monitor")] public string Monitor { get; set; }
        [DataMember(Name="ignoreEpisodesWithFiles")] public bool IgnoreEpisodesWithFiles { get; set; }
    }

    [DataContract]
    internal sealed class SonarrImage
    {
        [DataMember(Name="coverType")] public string CoverType { get; set; }
        [DataMember(Name="remoteUrl")] public string RemoteUrl { get; set; }
        [DataMember(Name="url")] public string Url { get; set; }
    }

    [DataContract]
    internal sealed class SonarrAlternateTitle
    {
        [DataMember(Name="title")] public string Title { get; set; }
    }

    [DataContract]
    internal sealed class SonarrQualityProfile
    {
        [DataMember(Name="id")] public int Id { get; set; }
        [DataMember(Name="name")] public string Name { get; set; }
    }

    [DataContract]
    internal sealed class SonarrRootFolder
    {
        [DataMember(Name="path")] public string Path { get; set; }
    }
}
