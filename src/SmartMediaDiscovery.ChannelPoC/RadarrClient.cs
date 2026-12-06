using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Collections.Concurrent;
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
    internal static class RadarrClient
    {
        private static readonly ConcurrentDictionary<string, object> AddLocks =
            new ConcurrentDictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        private static readonly object PresenceCacheSync = new object();
        private static readonly SemaphoreSlim PresenceRefreshGate = new SemaphoreSlim(1, 1);
        private static List<RadarrMovie> _presenceMovies;
        private static DateTime _presenceMoviesRetrievedUtc;
        // Never reuse a snapshot after the user changes the Radarr endpoint or API key.
        // The API key is compared only in memory and is never included in diagnostics.
        private static string _presenceCacheUrl;
        private static string _presenceCacheApiKey;
        private static DateTime _presenceLastFailureUtc;
        private static string _presenceLastFailureMessage;
        private static string _presenceLastFailureUrl;
        private static string _presenceLastFailureApiKey;
        private static readonly TimeSpan PresenceCacheDuration = TimeSpan.FromMinutes(2);
        private static readonly TimeSpan PresenceCacheMaxStale = TimeSpan.FromMinutes(15);
        private static readonly TimeSpan PresenceFailureBackoff = TimeSpan.FromSeconds(45);
        private const int MovieListTimeoutMs = 60000;
        private const int MovieLookupTimeoutMs = 30000;
        private const int ReadRetryDelayMs = 600;

        private static HttpWebRequest CreateRequest(PluginConfiguration c, string path, string method, int timeoutMs = 15000)
        {
            if (c == null) throw new InvalidOperationException("Radarr-Konfiguration fehlt.");
            var baseUrl = (c.RadarrUrl ?? "").Trim().TrimEnd('/');
            var key = (c.RadarrApiKey ?? "").Trim();
            if (baseUrl.Length == 0 || key.Length == 0) throw new InvalidOperationException("Radarr-URL oder API-Key fehlt.");
            Uri uri;
            if (!Uri.TryCreate(baseUrl + path, UriKind.Absolute, out uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                throw new InvalidOperationException("Radarr-URL ist ungültig.");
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
            // GET requests are safe to retry once after transient Radarr availability
            // errors. POST requests are never routed through this method and are not retried.
            const int maximumAttempts = 2;
            for (var attempt = 1; attempt <= maximumAttempts; attempt++)
            {
                token.ThrowIfCancellationRequested();
                var request = CreateRequest(c, path, "GET", timeoutMs);
                try
                {
                    using (token.Register(() => request.Abort()))
                    using (var response = (HttpWebResponse)request.GetResponse())
                    using (var stream = response.GetResponseStream())
                    {
                        if (stream == null) throw new InvalidOperationException("Radarr hat eine leere Antwort geliefert.");
                        var serializer = new DataContractJsonSerializer(typeof(T),
                            new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true });
                        return (T)serializer.ReadObject(stream);
                    }
                }
                catch (WebException ex)
                {
                    if (token.IsCancellationRequested) token.ThrowIfCancellationRequested();
                    var response = ex.Response as HttpWebResponse;
                    var statusCode = response == null ? (HttpStatusCode)0 : response.StatusCode;
                    var transient = IsTransientReadFailure(ex, statusCode);
                    if (response != null) response.Dispose();
                    if (!transient || attempt >= maximumAttempts)
                        throw;

                    Trace.TraceWarning("SMD-RADARR: Vorübergehender GET-Fehler; einmaliger Wiederholungsversuch | Pfad={0} | Versuch={1}/{2} | HTTP={3} | Fehler={4}",
                        path, attempt, maximumAttempts, (int)statusCode, ex.Status);
                    if (token.WaitHandle.WaitOne(ReadRetryDelayMs))
                        token.ThrowIfCancellationRequested();
                }
            }

            throw new InvalidOperationException("Radarr-GET konnte nicht abgeschlossen werden.");
        }

        private static bool IsTransientReadFailure(WebException exception, HttpStatusCode statusCode)
        {
            if (statusCode == HttpStatusCode.RequestTimeout ||
                ((int)statusCode) == 429 ||
                statusCode == HttpStatusCode.BadGateway ||
                statusCode == HttpStatusCode.ServiceUnavailable ||
                statusCode == HttpStatusCode.GatewayTimeout)
                return true;

            switch (exception.Status)
            {
                case WebExceptionStatus.Timeout:
                case WebExceptionStatus.ConnectFailure:
                case WebExceptionStatus.ConnectionClosed:
                case WebExceptionStatus.ReceiveFailure:
                case WebExceptionStatus.SendFailure:
                case WebExceptionStatus.KeepAliveFailure:
                    return true;
                default:
                    return false;
            }
        }

        // A complete Radarr movie list can contain many thousands of records. The
        // presence snapshot is therefore shared for two minutes across channel pages.
        // AddMovieFromImdb deliberately continues to call GetMovies() for a fresh,
        // uncached duplicate check immediately before every add.
        public static RadarrMovieCacheResult GetMoviesForPresence(PluginConfiguration c, CancellationToken token)
        {
            if (c == null || !c.RadarrEnabled)
                return new RadarrMovieCacheResult { Movies = new List<RadarrMovie>(), RetrievedAtUtc = DateTime.UtcNow };

            RadarrMovieCacheResult cached = GetPresenceCacheResult(c, false);
            if (cached != null && cached.Age <= PresenceCacheDuration)
                return cached;

            PresenceRefreshGate.Wait(token);
            try
            {
                cached = GetPresenceCacheResult(c, false);
                if (cached != null && cached.Age <= PresenceCacheDuration)
                    return cached;

                bool insideFailureBackoff;
                string recentFailure;
                lock (PresenceCacheSync)
                {
                    insideFailureBackoff = _presenceLastFailureUtc != DateTime.MinValue &&
                        string.Equals(_presenceLastFailureUrl, NormalizeBaseUrl(c.RadarrUrl), StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(_presenceLastFailureApiKey, (c.RadarrApiKey ?? string.Empty).Trim(), StringComparison.Ordinal) &&
                        DateTime.UtcNow - _presenceLastFailureUtc < PresenceFailureBackoff;
                    recentFailure = _presenceLastFailureMessage;
                }
                if (insideFailureBackoff)
                {
                    cached = GetPresenceCacheResult(c, true);
                    if (cached != null && cached.Age <= PresenceCacheMaxStale)
                    {
                        cached.IsStale = true;
                        return cached;
                    }
                    throw new TimeoutException("Radarr-Bestandsabfrage für " + (c.RadarrUrl ?? "(URL fehlt)") +
                        " war kürzlich fehlgeschlagen; Wiederholungsabstand aktiv. " + (recentFailure ?? string.Empty));
                }

                var timer = Stopwatch.StartNew();
                try
                {
                    var movies = Read<List<RadarrMovie>>(c, "/api/v3/movie", token, MovieListTimeoutMs) ?? new List<RadarrMovie>();
                    timer.Stop();
                    lock (PresenceCacheSync)
                    {
                        _presenceMovies = movies;
                        _presenceMoviesRetrievedUtc = DateTime.UtcNow;
                        _presenceCacheUrl = NormalizeBaseUrl(c.RadarrUrl);
                        _presenceCacheApiKey = (c.RadarrApiKey ?? string.Empty).Trim();
                        _presenceLastFailureUtc = DateTime.MinValue;
                        _presenceLastFailureMessage = null;
                        _presenceLastFailureUrl = null;
                        _presenceLastFailureApiKey = null;
                    }
                    return new RadarrMovieCacheResult
                    {
                        Movies = new List<RadarrMovie>(movies),
                        RetrievedAtUtc = DateTime.UtcNow,
                        FetchDuration = timer.Elapsed,
                        FromCache = false,
                        IsStale = false
                    };
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    if (token.IsCancellationRequested) token.ThrowIfCancellationRequested();
                    lock (PresenceCacheSync)
                    {
                        _presenceLastFailureUtc = DateTime.UtcNow;
                        _presenceLastFailureMessage = ex.GetType().Name + ": " + ex.Message;
                        _presenceLastFailureUrl = NormalizeBaseUrl(c.RadarrUrl);
                        _presenceLastFailureApiKey = (c.RadarrApiKey ?? string.Empty).Trim();
                    }
                    cached = GetPresenceCacheResult(c, true);
                    if (cached != null && cached.Age <= PresenceCacheMaxStale)
                    {
                        cached.IsStale = true;
                        cached.FetchDuration = timer.Elapsed;
                        return cached;
                    }
                    throw new InvalidOperationException("Radarr-Filmbestand unter " +
                        (c.RadarrUrl ?? "(URL fehlt)") + " konnte innerhalb von " +
                        (MovieListTimeoutMs / 1000).ToString(CultureInfo.InvariantCulture) + " Sekunden nicht gelesen werden.", ex);
                }
            }
            finally
            {
                PresenceRefreshGate.Release();
            }
        }

        private static string NormalizeBaseUrl(string value)
        {
            return (value ?? string.Empty).Trim().TrimEnd('/');
        }

        private static RadarrMovieCacheResult GetPresenceCacheResult(PluginConfiguration configuration, bool allowStale)
        {
            lock (PresenceCacheSync)
            {
                if (configuration == null ||
                    !string.Equals(_presenceCacheUrl, NormalizeBaseUrl(configuration.RadarrUrl), StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(_presenceCacheApiKey, (configuration.RadarrApiKey ?? string.Empty).Trim(), StringComparison.Ordinal) ||
                    _presenceMovies == null || _presenceMoviesRetrievedUtc == DateTime.MinValue)
                    return null;
                var age = DateTime.UtcNow - _presenceMoviesRetrievedUtc;
                if (age < TimeSpan.Zero || (!allowStale && age > PresenceCacheDuration)) return null;
                return new RadarrMovieCacheResult
                {
                    Movies = new List<RadarrMovie>(_presenceMovies),
                    RetrievedAtUtc = _presenceMoviesRetrievedUtc,
                    Age = age,
                    FromCache = true,
                    IsStale = age > PresenceCacheDuration
                };
            }
        }

        public static void InvalidatePresenceCache()
        {
            lock (PresenceCacheSync)
            {
                _presenceMovies = null;
                _presenceMoviesRetrievedUtc = DateTime.MinValue;
                _presenceCacheUrl = null;
                _presenceCacheApiKey = null;
                _presenceLastFailureUtc = DateTime.MinValue;
                _presenceLastFailureMessage = null;
                _presenceLastFailureUrl = null;
                _presenceLastFailureApiKey = null;
            }
        }

        public static List<RadarrMovie> GetMovies(PluginConfiguration c, CancellationToken token)
        {
            if (c == null || !c.RadarrEnabled) return null;
            // Fresh read for all safety-critical duplicate checks.
            return Read<List<RadarrMovie>>(c, "/api/v3/movie", token, MovieListTimeoutMs) ?? new List<RadarrMovie>();
        }

        // Live catalog lookup used by the 2.0.1 Radarr-search prototype. This is
        // deliberately separate from the full /movie inventory snapshot: lookup
        // results are discovery candidates and are never added to Radarr here.
        public static List<RadarrMovieLookup> SearchMovies(PluginConfiguration c, string term, CancellationToken token)
        {
            if (c == null || !c.RadarrEnabled)
                throw new InvalidOperationException("Die Radarr-Verbindung bzw. Bestandsprüfung ist nicht aktiviert.");

            var normalizedTerm = (term ?? string.Empty).Trim();
            if (normalizedTerm.Length < 2)
                throw new ArgumentException("Bitte mindestens zwei Zeichen eingeben.", nameof(term));
            if (normalizedTerm.Length > 100)
                throw new ArgumentException("Der Suchbegriff darf höchstens 100 Zeichen lang sein.", nameof(term));

            var path = "/api/v3/movie/lookup?term=" + Uri.EscapeDataString(normalizedTerm);
            var results = Read<List<RadarrMovieLookup>>(c, path, token, 30000) ?? new List<RadarrMovieLookup>();
            return results
                .Where(x => x != null && !string.IsNullOrWhiteSpace(x.Title) && (x.TmdbId > 0 || !string.IsNullOrWhiteSpace(x.ImdbId)))
                .GroupBy(x => x.TmdbId > 0 ? "tmdb:" + x.TmdbId.ToString(CultureInfo.InvariantCulture) : "imdb:" + (x.ImdbId ?? string.Empty), StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .Take(50)
                .ToList();
        }

        public static List<RadarrQualityProfile> GetQualityProfiles(PluginConfiguration c)
        {
            return Read<List<RadarrQualityProfile>>(c, "/api/v3/qualityprofile", CancellationToken.None) ?? new List<RadarrQualityProfile>();
        }

        public static List<RadarrRootFolder> GetRootFolders(PluginConfiguration c)
        {
            return Read<List<RadarrRootFolder>>(c, "/api/v3/rootfolder", CancellationToken.None) ?? new List<RadarrRootFolder>();
        }

        public static RadarrMovie GetMovieById(PluginConfiguration c, int movieId, CancellationToken token)
        {
            if (movieId <= 0) return null;
            return Read<RadarrMovie>(c, "/api/v3/movie/" + movieId.ToString(CultureInfo.InvariantCulture), token, 15000);
        }

        public static List<RadarrHistoryRecord> GetMovieHistory(PluginConfiguration c, int movieId, CancellationToken token)
        {
            if (movieId <= 0) return new List<RadarrHistoryRecord>();
            return Read<List<RadarrHistoryRecord>>(c,
                "/api/v3/history/movie?movieId=" + movieId.ToString(CultureInfo.InvariantCulture), token, 20000)
                ?? new List<RadarrHistoryRecord>();
        }

        public static List<RadarrQueueRecord> GetQueueForMovie(PluginConfiguration c, int movieId, CancellationToken token)
        {
            if (movieId <= 0) return new List<RadarrQueueRecord>();
            var response = Read<RadarrQueueResponse>(c,
                "/api/v3/queue?page=1&pageSize=100&includeUnknownMovieItems=false&includeMovie=false&movieIds=" +
                movieId.ToString(CultureInfo.InvariantCulture), token, 20000);
            return response == null || response.Records == null
                ? new List<RadarrQueueRecord>()
                : response.Records.Where(x => x != null && x.MovieId.GetValueOrDefault() == movieId).ToList();
        }

        public static List<RadarrCommandRecord> GetCommands(PluginConfiguration c, CancellationToken token)
        {
            return Read<List<RadarrCommandRecord>>(c, "/api/v3/command", token, 20000)
                ?? new List<RadarrCommandRecord>();
        }

        public static bool AddMovieFromImdb(PluginConfiguration c, string imdbId, string tmdbId,
            string expectedTitle, string expectedOriginalTitle, int? expectedYear,
            CancellationToken token, out string duplicateReason, out string lookupMethod)
        {
            int ignoredMovieId;
            string ignoredPosterUrl;
            return AddMovieFromImdb(c, imdbId, tmdbId, expectedTitle, expectedOriginalTitle,
                expectedYear, token, out duplicateReason, out lookupMethod, out ignoredMovieId, out ignoredPosterUrl);
        }

        public static bool AddMovieFromImdb(PluginConfiguration c, string imdbId, string tmdbId,
            string expectedTitle, string expectedOriginalTitle, int? expectedYear,
            CancellationToken token, out string duplicateReason, out string lookupMethod, out int radarrMovieId)
        {
            string ignoredPosterUrl;
            return AddMovieFromImdb(c, imdbId, tmdbId, expectedTitle, expectedOriginalTitle,
                expectedYear, token, out duplicateReason, out lookupMethod, out radarrMovieId, out ignoredPosterUrl);
        }

        public static bool AddMovieFromImdb(PluginConfiguration c, string imdbId, string tmdbId,
            string expectedTitle, string expectedOriginalTitle, int? expectedYear,
            CancellationToken token, out string duplicateReason, out string lookupMethod,
            out int radarrMovieId, out string posterUrl)
        {
            DateTime ignoredRequestStartedUtc;
            return AddMovieFromImdb(c, imdbId, tmdbId, expectedTitle, expectedOriginalTitle,
                expectedYear, token, out duplicateReason, out lookupMethod,
                out radarrMovieId, out posterUrl, out ignoredRequestStartedUtc);
        }

        public static bool AddMovieFromImdb(PluginConfiguration c, string imdbId, string tmdbId,
            string expectedTitle, string expectedOriginalTitle, int? expectedYear,
            CancellationToken token, out string duplicateReason, out string lookupMethod,
            out int radarrMovieId, out string posterUrl, out DateTime requestStartedUtc)
        {
            duplicateReason = null;
            lookupMethod = null;
            radarrMovieId = 0;
            posterUrl = null;
            requestStartedUtc = DateTime.MinValue;
            if (c == null || !c.RadarrEnabled || !c.RadarrAddEnabled)
                throw new InvalidOperationException("Radarr-Filmübergabe ist nicht aktiviert.");
            if (string.IsNullOrWhiteSpace(imdbId) || !imdbId.Trim().StartsWith("tt", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Für diesen Film ist keine gültige IMDb-ID vorhanden.");
            imdbId = imdbId.Trim();
            expectedTitle = MoviePresenceService.StripDisplayYearSuffix(expectedTitle, expectedYear.GetValueOrDefault());
            expectedOriginalTitle = MoviePresenceService.StripDisplayYearSuffix(expectedOriginalTitle, expectedYear.GetValueOrDefault());
            var gate = AddLocks.GetOrAdd(imdbId, _ => new object());
            lock (gate)
            {
                token.ThrowIfCancellationRequested();

                // Do not search or add if the film already exists in Radarr.
                var current = GetMovies(c, token) ?? new List<RadarrMovie>();
                duplicateReason = FindDuplicate(current, imdbId, tmdbId, expectedTitle, expectedYear);
                if (duplicateReason == null && !string.IsNullOrWhiteSpace(expectedOriginalTitle))
                    duplicateReason = FindDuplicate(current, imdbId, tmdbId, expectedOriginalTitle, expectedYear);
                if (duplicateReason != null) return false;

                if (string.IsNullOrWhiteSpace(c.RadarrQualityProfileId) || string.IsNullOrWhiteSpace(c.RadarrRootFolderPath))
                    throw new InvalidOperationException("Bitte Qualitätsprofil und Speicherordner in den Radarr-Einstellungen auswählen.");

                RadarrMovieLookup match = null;
                var imdbLookup = Read<List<RadarrMovieLookup>>(c,
                    "/api/v3/movie/lookup?term=" + Uri.EscapeDataString("imdb:" + imdbId), token, MovieLookupTimeoutMs);
                match = FindByImdb(imdbLookup, imdbId);
                if (match != null) lookupMethod = "IMDb-ID";

                int knownTmdb;
                if (match == null && int.TryParse(tmdbId, NumberStyles.Integer, CultureInfo.InvariantCulture, out knownTmdb) && knownTmdb > 0)
                {
                    var tmdbLookup = Read<List<RadarrMovieLookup>>(c,
                        "/api/v3/movie/lookup?term=" + Uri.EscapeDataString("tmdb:" + knownTmdb.ToString(CultureInfo.InvariantCulture)), token, MovieLookupTimeoutMs);
                    match = FindByTmdb(tmdbLookup, knownTmdb);
                    if (match != null) lookupMethod = "bekannte TMDb-ID";
                }

                if (match == null)
                {
                    // Some IMDb IDs for new/regional releases are not resolved yet.
                    // Search clean titles as a fallback, but accept only one exact
                    // title+year candidate with no conflicting IMDb ID.
                    var titles = new List<string>();
                    AddUniqueTitle(titles, expectedTitle);
                    AddUniqueTitle(titles, expectedOriginalTitle);
                    foreach (var title in titles)
                    {
                        token.ThrowIfCancellationRequested();
                        var titleLookup = Read<List<RadarrMovieLookup>>(c,
                            "/api/v3/movie/lookup?term=" + Uri.EscapeDataString(title), token, MovieLookupTimeoutMs);
                        match = FindSafeTitleYearMatch(titleLookup, imdbId, title, expectedYear);
                        if (match != null)
                        {
                            lookupMethod = "Titel/Jahr-Fallback (" + title + ")";
                            break;
                        }
                    }
                }

                if (match == null || match.TmdbId <= 0)
                    throw new InvalidOperationException("Radarr konnte den Film weder über die IMDb-ID noch eindeutig über TMDb-ID oder exakten Titel/Jahr auflösen. Es wurde kein Film hinzugefügt.");

                // Repeat duplicate checks immediately before POST to close races.
                current = GetMovies(c, token) ?? new List<RadarrMovie>();
                duplicateReason = FindDuplicate(current, imdbId,
                    match.TmdbId.ToString(CultureInfo.InvariantCulture), match.Title, match.Year);
                if (duplicateReason == null && !string.IsNullOrWhiteSpace(expectedTitle))
                    duplicateReason = FindDuplicate(current, imdbId,
                        match.TmdbId.ToString(CultureInfo.InvariantCulture), expectedTitle, expectedYear);
                if (duplicateReason == null && !string.IsNullOrWhiteSpace(expectedOriginalTitle))
                    duplicateReason = FindDuplicate(current, imdbId,
                        match.TmdbId.ToString(CultureInfo.InvariantCulture), expectedOriginalTitle, expectedYear);
                if (duplicateReason != null) return false;

                posterUrl = RadarrSearchMovieMapper.GetPosterUrl(match);
                var payload = new RadarrAddMovie
                {
                    Title = match.Title,
                    Year = match.Year,
                    TmdbId = match.TmdbId,
                    ImdbId = string.IsNullOrWhiteSpace(match.ImdbId) ? imdbId : match.ImdbId,
                    TitleSlug = match.TitleSlug,
                    Images = match.Images == null ? null : match.Images.Select(image => new RadarrImage
                    {
                        CoverType = image.CoverType,
                        RemoteUrl = string.IsNullOrWhiteSpace(image.RemoteUrl) ? image.Url : image.RemoteUrl
                    }).ToList(),
                    QualityProfileId = int.Parse(c.RadarrQualityProfileId, CultureInfo.InvariantCulture),
                    RootFolderPath = c.RadarrRootFolderPath,
                    Monitored = true,
                    AddOptions = new RadarrAddOptions { SearchForMovie = true }
                };
                // Capture the actual add-request epoch only after all duplicate and
                // lookup checks are complete. Earlier search/history must not be
                // attributed to this SMD request if those checks take a long time.
                requestStartedUtc = DateTime.UtcNow;
                var request = CreateRequest(c, "/api/v3/movie", "POST", MovieListTimeoutMs);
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
                                var addedMovie = new DataContractJsonSerializer(typeof(RadarrMovie)).ReadObject(responseStream) as RadarrMovie;
                                if (addedMovie != null) radarrMovieId = addedMovie.Id;
                            }
                            catch
                            {
                                // Some Radarr-compatible responses may omit a JSON body.
                                // Resolve the newly created item through the fresh movie list below.
                            }
                        }
                    }
                }
                InvalidatePresenceCache();
                if (radarrMovieId <= 0)
                {
                    var afterAdd = GetMovies(c, token) ?? new List<RadarrMovie>();
                    var resolved = afterAdd.FirstOrDefault(movie =>
                        (!string.IsNullOrWhiteSpace(imdbId) && string.Equals(movie.ImdbId, imdbId, StringComparison.OrdinalIgnoreCase)) ||
                        (movie.TmdbId.HasValue && movie.TmdbId.Value == match.TmdbId));
                    if (resolved != null) radarrMovieId = resolved.Id;
                }
                if (radarrMovieId <= 0)
                    throw new InvalidOperationException("Radarr hat den Film angelegt, aber die interne Film-ID konnte nicht ermittelt werden. Die SMD-Statusüberwachung kann diesen Auftrag deshalb nicht registrieren.");
                return true;
            }
        }

        private static RadarrMovieLookup FindByImdb(List<RadarrMovieLookup> results, string imdbId)
        {
            if (results == null) return null;
            var matches = results.Where(x => x != null && x.TmdbId > 0 &&
                string.Equals(x.ImdbId, imdbId, StringComparison.OrdinalIgnoreCase)).ToList();
            return matches.Count == 1 ? matches[0] : null;
        }

        private static RadarrMovieLookup FindByTmdb(List<RadarrMovieLookup> results, int tmdbId)
        {
            if (results == null) return null;
            var matches = results.Where(x => x != null && x.TmdbId == tmdbId).ToList();
            return matches.Count == 1 ? matches[0] : null;
        }

        private static RadarrMovieLookup FindSafeTitleYearMatch(List<RadarrMovieLookup> results,
            string imdbId, string expectedTitle, int? expectedYear)
        {
            if (results == null || !expectedYear.HasValue || expectedYear.Value <= 0 ||
                string.IsNullOrWhiteSpace(expectedTitle)) return null;
            var expectedKey = MoviePresenceService.CreateTitleYearKey(expectedTitle, expectedYear.Value);
            if (expectedKey == null) return null;
            var matches = results.Where(x => x != null && x.TmdbId > 0 && x.Year == expectedYear.Value &&
                (string.IsNullOrWhiteSpace(x.ImdbId) || string.Equals(x.ImdbId, imdbId, StringComparison.OrdinalIgnoreCase)) &&
                string.Equals(MoviePresenceService.CreateTitleYearKey(x.Title, x.Year), expectedKey, StringComparison.Ordinal))
                .GroupBy(x => x.TmdbId).Select(g => g.First()).ToList();
            return matches.Count == 1 ? matches[0] : null;
        }

        private static void AddUniqueTitle(List<string> titles, string value)
        {
            var title = (value ?? string.Empty).Trim();
            if (title.Length == 0 || titles.Any(x => string.Equals(x, title, StringComparison.OrdinalIgnoreCase))) return;
            titles.Add(title);
        }

        private static string FindDuplicate(List<RadarrMovie> movies, string imdbId, string tmdbId,
            string title, int? year)
        {
            if (movies == null) return null;
            int parsedTmdb;
            var hasTmdb = int.TryParse(tmdbId, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedTmdb) && parsedTmdb > 0;
            var requestedTitleKey = year.HasValue && year.Value > 0
                ? MoviePresenceService.CreateTitleYearKey(title, year.Value) : null;

            foreach (var movie in movies)
            {
                if (movie == null) continue;
                if (hasTmdb && movie.TmdbId.HasValue && movie.TmdbId.Value == parsedTmdb)
                    return "TMDb-ID " + parsedTmdb.ToString(CultureInfo.InvariantCulture);
                if (!string.IsNullOrWhiteSpace(imdbId) &&
                    string.Equals(movie.ImdbId, imdbId, StringComparison.OrdinalIgnoreCase))
                    return "IMDb-ID " + imdbId;

                if (requestedTitleKey != null && movie.Year.HasValue && movie.Year.Value > 0)
                {
                    var existingTitleKey = MoviePresenceService.CreateTitleYearKey(movie.Title, movie.Year.Value);
                    if (string.Equals(requestedTitleKey, existingTitleKey, StringComparison.Ordinal))
                        return "Titel/Jahr " + (movie.Title ?? "(ohne Titel)") + " (" + movie.Year.Value.ToString(CultureInfo.InvariantCulture) + ")";
                }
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

    internal sealed class RadarrMovieCacheResult
    {
        public List<RadarrMovie> Movies { get; set; }
        public DateTime RetrievedAtUtc { get; set; }
        public TimeSpan Age { get; set; }
        public TimeSpan FetchDuration { get; set; }
        public bool FromCache { get; set; }
        public bool IsStale { get; set; }
    }

    [DataContract]
    internal sealed class RadarrMovie
    {
        [DataMember(Name="id")] public int Id { get; set; }
        [DataMember(Name="tmdbId")] public int? TmdbId { get; set; }
        [DataMember(Name="imdbId")] public string ImdbId { get; set; }
        [DataMember(Name="title")] public string Title { get; set; }
        [DataMember(Name="year")] public int? Year { get; set; }
        [DataMember(Name="hasFile")] public bool HasFile { get; set; }
        [DataMember(Name="monitored")] public bool Monitored { get; set; }
    }

    [DataContract]
    internal sealed class RadarrMovieLookup
    {
        [DataMember(Name="title")] public string Title { get; set; }
        [DataMember(Name="originalTitle")] public string OriginalTitle { get; set; }
        [DataMember(Name="overview")] public string Overview { get; set; }
        [DataMember(Name="year")] public int Year { get; set; }
        [DataMember(Name="tmdbId")] public int TmdbId { get; set; }
        [DataMember(Name="imdbId")] public string ImdbId { get; set; }
        [DataMember(Name="titleSlug")] public string TitleSlug { get; set; }
        [DataMember(Name="remotePoster")] public string RemotePoster { get; set; }
        [DataMember(Name="images")] public List<RadarrLookupImage> Images { get; set; }
    }

    [DataContract]
    internal sealed class RadarrAddMovie
    {
        [DataMember(Name="title")] public string Title { get; set; }
        [DataMember(Name="year")] public int Year { get; set; }
        [DataMember(Name="tmdbId")] public int TmdbId { get; set; }
        [DataMember(Name="imdbId")] public string ImdbId { get; set; }
        [DataMember(Name="titleSlug")] public string TitleSlug { get; set; }
        [DataMember(Name="images")] public List<RadarrImage> Images { get; set; }
        [DataMember(Name="qualityProfileId")] public int QualityProfileId { get; set; }
        [DataMember(Name="rootFolderPath")] public string RootFolderPath { get; set; }
        [DataMember(Name="monitored")] public bool Monitored { get; set; }
        [DataMember(Name="addOptions")] public RadarrAddOptions AddOptions { get; set; }
    }

    [DataContract]
    internal sealed class RadarrAddOptions
    {
        [DataMember(Name="searchForMovie")] public bool SearchForMovie { get; set; }
    }

    [DataContract]
    internal sealed class RadarrLookupImage
    {
        [DataMember(Name="coverType")] public string CoverType { get; set; }
        [DataMember(Name="url")] public string Url { get; set; }
        [DataMember(Name="remoteUrl")] public string RemoteUrl { get; set; }
    }

    [DataContract]
    internal sealed class RadarrImage
    {
        [DataMember(Name="coverType")] public string CoverType { get; set; }
        [DataMember(Name="remoteUrl")] public string RemoteUrl { get; set; }
    }

    [DataContract]
    internal sealed class RadarrQualityProfile
    {
        [DataMember(Name="id")] public int Id { get; set; }
        [DataMember(Name="name")] public string Name { get; set; }
    }

    [DataContract]
    internal sealed class RadarrRootFolder
    {
        [DataMember(Name="path")] public string Path { get; set; }
    }
}
