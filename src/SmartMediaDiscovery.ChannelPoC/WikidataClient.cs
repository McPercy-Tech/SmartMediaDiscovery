using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;

namespace SmartMediaDiscovery.ChannelPoC
{
    /// <summary>
    /// Read-only discovery against Wikidata's public SPARQL endpoint.
    /// Wikidata structured data is CC0; requests are cached and kept deliberately small.
    /// </summary>
    internal static class WikidataClient
    {
        private const string Endpoint = "https://query.wikidata.org/sparql";
        private const string AlternateEndpoint = "https://query-next.wikidata.org/sparql";
        private const int PageSize = 100;
        private static readonly object CacheLock = new object();
        private static readonly Dictionary<string, CacheEntry> Cache = new Dictionary<string, CacheEntry>(StringComparer.Ordinal);
        private static readonly TimeSpan CacheDuration = TimeSpan.FromHours(12);
        private static readonly TimeSpan MaxPersistentStaleAge = TimeSpan.FromDays(14);
        private static readonly TimeSpan StaleRetryWindow = TimeSpan.FromMinutes(15);

        public static DiscoveryResponse GetMovies(string categoryId, int offset, CancellationToken cancellationToken)
        {
            if (string.Equals(categoryId, SmartMediaDiscoveryChannel.CategoryNotable, StringComparison.Ordinal))
                return GetImdbTop100Movies(offset, cancellationToken);

            offset = Math.Max(0, offset);
            var pageOffset = (offset / PageSize) * PageSize;
            var cacheKey = "wdq-v4|" + categoryId + "|" + (pageOffset / PageSize).ToString(CultureInfo.InvariantCulture);
            CacheEntry cached;
            lock (CacheLock)
            {
                Cache.TryGetValue(cacheKey, out cached);
                if (cached != null && cached.ExpiresUtc > DateTime.UtcNow)
                    return cached.Response;
            }

            // The previous cache lived only in process memory. Emby restarts (or
            // refreshes after a failed source call) therefore lost the last good list.
            // Hydrate the in-memory cache from the plugin's private data folder.
            if (cached == null)
            {
                cached = LoadPersistentCache(cacheKey);
                if (cached != null)
                {
                    lock (CacheLock) Cache[cacheKey] = cached;
                    if (cached.ExpiresUtc > DateTime.UtcNow)
                        return cached.Response;
                }
            }

            var query = BuildQuery(categoryId, pageOffset);
            WebException lastException = null;
            DiscoveryResponse freshResult = null;
            try
            {
                // Date-filter and limit the small candidate set before joining labels,
                // identifiers and poster properties. This avoids grouping the whole graph.
                freshResult = ExecuteQuery(query, categoryId, pageOffset, cancellationToken, 25000);
            }
            catch (WebException ex)
            {
                lastException = ex;
            }

            if (freshResult == null && lastException != null && IsTransient(lastException))
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    // Compact fallback keeps only the dedicated Wikidata film-poster property P3383
                    // as well as the minimum identifiers; missing images then reflect
                    // the Wikidata record itself rather than an omitted query field.
                    freshResult = ExecuteQuery(BuildFallbackQuery(categoryId, pageOffset), categoryId,
                        pageOffset, cancellationToken, 25000);
                    freshResult.UsedFallbackQuery = true;
                }
                catch (WebException fallbackException)
                {
                    lastException = fallbackException;
                }
            }

            if (freshResult == null && lastException != null && IsTransient(lastException))
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    freshResult = ExecuteQuery(query, categoryId, pageOffset, cancellationToken, 25000, AlternateEndpoint);
                    freshResult.UsedAlternateEndpoint = true;
                }
                catch (WebException alternateException)
                {
                    lastException = alternateException;
                    try
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        freshResult = ExecuteQuery(BuildFallbackQuery(categoryId, pageOffset), categoryId,
                            pageOffset, cancellationToken, 25000, AlternateEndpoint);
                        freshResult.UsedAlternateEndpoint = true;
                        freshResult.UsedFallbackQuery = true;
                    }
                    catch (WebException alternateFallbackException)
                    {
                        lastException = alternateFallbackException;
                    }
                }
            }

            if (freshResult != null)
            {
                var savedAtUtc = DateTime.UtcNow;
                SavePersistentCache(cacheKey, freshResult, savedAtUtc);
                lock (CacheLock)
                {
                    Cache[cacheKey] = new CacheEntry
                    {
                        Response = freshResult,
                        SavedAtUtc = savedAtUtc,
                        ExpiresUtc = savedAtUtc.Add(CacheDuration)
                    };
                }
                return freshResult;
            }

            // A temporary endpoint outage must not blank a category when we have
            // previously fetched data for the same page. Keep the stale response for
            // a short retry window and mark it so the channel can log that fact.
            if (cached != null && cached.Response != null && lastException != null &&
                IsTransient(lastException) && cached.SavedAtUtc != DateTime.MinValue &&
                DateTime.UtcNow - cached.SavedAtUtc <= MaxPersistentStaleAge)
            {
                var stale = new DiscoveryResponse
                {
                    Results = cached.Response.Results,
                    TotalResults = cached.Response.TotalResults,
                    SkippedUnnamedTitles = cached.Response.SkippedUnnamedTitles,
                    UsedBundledFallback = cached.Response.UsedBundledFallback,
                    UsedFallbackQuery = cached.Response.UsedFallbackQuery,
                    UsedAlternateEndpoint = cached.Response.UsedAlternateEndpoint,
                    IsStale = true
                };
                lock (CacheLock)
                {
                    Cache[cacheKey] = new CacheEntry
                    {
                        Response = stale,
                        SavedAtUtc = cached.SavedAtUtc,
                        ExpiresUtc = DateTime.UtcNow.Add(StaleRetryWindow)
                    };
                }
                return stale;
            }

            if (lastException != null) throw lastException;
            throw new InvalidOperationException("Wikidata konnte keine gültige Antwort liefern.");
        }

        private static CacheEntry LoadPersistentCache(string cacheKey)
        {
            var path = GetPersistentCachePath(cacheKey);
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;

            try
            {
                using (var stream = File.OpenRead(path))
                {
                    var serializer = new DataContractJsonSerializer(typeof(PersistedCache));
                    var persisted = serializer.ReadObject(stream) as PersistedCache;
                    if (persisted == null || persisted.Response == null || persisted.Response.Results == null)
                        return null;

                    var savedAt = DateTime.SpecifyKind(persisted.SavedAtUtc, DateTimeKind.Utc);
                    var age = DateTime.UtcNow - savedAt;
                    if (savedAt == DateTime.MinValue || age < TimeSpan.Zero || age > MaxPersistentStaleAge)
                        return null;

                    return new CacheEntry
                    {
                        Response = persisted.Response,
                        SavedAtUtc = savedAt,
                        ExpiresUtc = savedAt.Add(CacheDuration)
                    };
                }
            }
            catch
            {
                // A corrupt/old cache file must never prevent a fresh source request.
                return null;
            }
        }

        private static void SavePersistentCache(string cacheKey, DiscoveryResponse response, DateTime savedAtUtc)
        {
            var path = GetPersistentCachePath(cacheKey);
            if (string.IsNullOrWhiteSpace(path) || response == null) return;

            string temporaryPath = null;
            try
            {
                var directory = Path.GetDirectoryName(path);
                if (string.IsNullOrWhiteSpace(directory)) return;
                Directory.CreateDirectory(directory);
                temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";

                using (var stream = File.Create(temporaryPath))
                {
                    var serializer = new DataContractJsonSerializer(typeof(PersistedCache));
                    serializer.WriteObject(stream, new PersistedCache
                    {
                        SavedAtUtc = DateTime.SpecifyKind(savedAtUtc, DateTimeKind.Utc),
                        Response = response
                    });
                }

                // Replace the old cache only after the temporary JSON is complete.
                // File.Replace is atomic on the Windows filesystem used by this server;
                // Copy-overwrite is a fallback for filesystems that do not support it.
                if (File.Exists(path))
                {
                    try
                    {
                        File.Replace(temporaryPath, path, null);
                        temporaryPath = null;
                    }
                    catch
                    {
                        File.Copy(temporaryPath, path, true);
                    }
                }
                else
                {
                    File.Move(temporaryPath, path);
                    temporaryPath = null;
                }
            }
            catch
            {
                // Cache persistence is best-effort; it must not fail movie discovery.
            }
            finally
            {
                try
                {
                    if (!string.IsNullOrWhiteSpace(temporaryPath) && File.Exists(temporaryPath))
                        File.Delete(temporaryPath);
                }
                catch { }
            }
        }

        private static string GetPersistentCachePath(string cacheKey)
        {
            try
            {
                var plugin = Plugin.Instance;
                var dataFolder = plugin == null ? null : plugin.DataFolderPath;
                if (string.IsNullOrWhiteSpace(dataFolder)) return null;
                var fileName = (cacheKey ?? "wikidata").Replace('|', '-') + ".json";
                return Path.Combine(Path.Combine(dataFolder, "discovery-cache"), fileName);
            }
            catch
            {
                return null;
            }
        }

        [DataContract]
        private sealed class PersistedCache
        {
            [DataMember]
            public DateTime SavedAtUtc { get; set; }

            [DataMember]
            public DiscoveryResponse Response { get; set; }
        }

        private static DiscoveryResponse GetImdbTop100Movies(int offset, CancellationToken cancellationToken)
        {
            const string cacheKey = "imdb-top100-v3|0";
            CacheEntry cached;
            lock (CacheLock)
            {
                Cache.TryGetValue(cacheKey, out cached);
                if (cached != null && cached.ExpiresUtc > DateTime.UtcNow)
                    return SliceTop100(cached.Response, offset);
            }

            var fallback = ImdbTop100Client.CreateFallbackResponse();
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                var enriched = ExecuteQuery(BuildImdbTop100Query(), SmartMediaDiscoveryChannel.CategoryNotable, 0, cancellationToken, 25000);
                var enrichedByImdb = new Dictionary<string, DiscoveryMovie>(StringComparer.OrdinalIgnoreCase);
                if (enriched != null && enriched.Results != null)
                {
                    foreach (var movie in enriched.Results)
                    {
                        var imdb = movie == null || movie.Ids == null ? null : movie.Ids.Imdb;
                        if (!string.IsNullOrWhiteSpace(imdb) && !enrichedByImdb.ContainsKey(imdb))
                            enrichedByImdb.Add(imdb, movie);
                    }
                }

                var merged = new List<DiscoveryMovie>(ImdbTop100Client.All.Count);
                foreach (var entry in ImdbTop100Client.All)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    DiscoveryMovie movie;
                    if (!enrichedByImdb.TryGetValue(entry.ImdbId, out movie) || movie == null)
                    {
                        movie = ImdbTop100Client.CreateFallbackMovie(entry);
                    }
                    else
                    {
                        var fallbackMovie = ImdbTop100Client.CreateFallbackMovie(entry);
                        if (string.IsNullOrWhiteSpace(movie.Title)) movie.Title = fallbackMovie.Title;
                        if (!movie.Year.HasValue) movie.Year = fallbackMovie.Year;
                        if (string.IsNullOrWhiteSpace(movie.Overview)) movie.Overview = fallbackMovie.Overview;
                        if (string.IsNullOrWhiteSpace(movie.SourceId)) movie.SourceId = fallbackMovie.SourceId;
                        movie.SourceRank = entry.Rank;
                        movie.SourceName = "IMDb Top 100 + Wikidata";
                        if (movie.Ids == null) movie.Ids = fallbackMovie.Ids;
                        if (string.IsNullOrWhiteSpace(movie.Ids.Imdb)) movie.Ids.Imdb = entry.ImdbId;
                    }
                    merged.Add(movie);
                }

                var result = new DiscoveryResponse { Results = merged, TotalResults = merged.Count };
                lock (CacheLock)
                {
                    Cache[cacheKey] = new CacheEntry { Response = result, ExpiresUtc = DateTime.UtcNow.Add(CacheDuration) };
                }
                return SliceTop100(result, offset);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception)
            {
                // The ranked IMDb snapshot itself is bundled with the plugin. Wikidata
                // only enriches the list; a WDQS outage must never empty this category.
                fallback.UsedBundledFallback = true;
                lock (CacheLock)
                {
                    Cache[cacheKey] = new CacheEntry { Response = fallback, ExpiresUtc = DateTime.UtcNow.AddMinutes(15) };
                }
                return SliceTop100(fallback, offset);
            }
        }

        private static DiscoveryResponse SliceTop100(DiscoveryResponse response, int offset)
        {
            if (response == null) return ImdbTop100Client.CreateFallbackResponse();
            // The channel consumes full pages and performs its own within-page skip.
            return new DiscoveryResponse
            {
                Results = response.Results,
                TotalResults = 100,
                IsStale = response.IsStale,
                UsedBundledFallback = response.UsedBundledFallback,
                UsedFallbackQuery = response.UsedFallbackQuery
            };
        }

        private static string BuildImdbTop100Query()
        {
            return "PREFIX wd: <http://www.wikidata.org/entity/>\n" +
                   "PREFIX wdt: <http://www.wikidata.org/prop/direct/>\n" +
                   "PREFIX wikibase: <http://wikiba.se/ontology#>\n" +
                   "PREFIX bd: <http://www.bigdata.com/rdf#>\n" +
                   "PREFIX xsd: <http://www.w3.org/2001/XMLSchema#>\n" +
                   "PREFIX rdfs: <http://www.w3.org/2000/01/rdf-schema#>\n" +
                   "SELECT ?rank ?imdb ?item ?itemLabel (SAMPLE(?itemDescription) AS ?description) (MIN(?releaseDate) AS ?date) " +
                   "(SAMPLE(?englishTitleValue) AS ?englishTitle) (SAMPLE(?tmdbValue) AS ?tmdb) " +
                   "(SAMPLE(?filmPosterValue) AS ?filmPoster) WHERE {\n" +
                   "  VALUES (?rank ?imdb) {\n" + ImdbTop100Client.BuildValuesClause() + "\n  }\n" +
                   "  ?item wdt:P345 ?imdb.\n" +
                   "  OPTIONAL { ?item wdt:P577 ?releaseDate. }\n" +
                   "  OPTIONAL { ?item wdt:P4947 ?tmdbValue. }\n" +
                   "  OPTIONAL { ?item wdt:P3383 ?filmPosterValue. }\n" +
                   "  OPTIONAL { ?item rdfs:label ?englishTitleValue. FILTER(LANG(?englishTitleValue) = \"en\") }\n" +
                   "  SERVICE wikibase:label { bd:serviceParam wikibase:language \"de,en\". }\n" +
                   "} GROUP BY ?rank ?imdb ?item ?itemLabel ORDER BY ?rank";
        }

        private static DiscoveryResponse ExecuteQuery(string query, string categoryId, int offset,
            CancellationToken cancellationToken, int timeoutMs, string endpoint = null)
        {
            var request = (HttpWebRequest)WebRequest.Create(
                string.IsNullOrWhiteSpace(endpoint) ? Endpoint : endpoint);
            request.Method = "POST";
            request.ContentType = "application/x-www-form-urlencoded; charset=utf-8";
            request.Accept = "application/sparql-results+json";
            request.UserAgent = "SmartMediaDiscovery/7 (Emby personal media discovery plugin)";
            request.Timeout = timeoutMs;
            request.ReadWriteTimeout = timeoutMs;
            request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;

            var body = Encoding.UTF8.GetBytes("query=" + Uri.EscapeDataString(query));
            request.ContentLength = body.Length;

            using (cancellationToken.Register(() => request.Abort()))
            {
                using (var requestStream = request.GetRequestStream())
                    requestStream.Write(body, 0, body.Length);

                using (var response = (HttpWebResponse)request.GetResponse())
                using (var stream = response.GetResponseStream())
                {
                    if (stream == null)
                        throw new InvalidOperationException("Wikidata hat eine leere Antwort geliefert.");

                    var serializer = new DataContractJsonSerializer(typeof(WikidataSparqlResponse));
                    var payload = serializer.ReadObject(stream) as WikidataSparqlResponse;
                    var movies = new List<DiscoveryMovie>();
                    var seenItems = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    var skippedUnnamed = 0;
                    if (payload != null && payload.Results != null && payload.Results.Bindings != null)
                    {
                        foreach (var binding in payload.Results.Bindings)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            if (binding == null) continue;

                            var qid = ExtractLastSegment(binding.Item == null ? null : binding.Item.Value);
                            if (!IsQid(qid) || !seenItems.Add(qid)) continue;

                            var primaryTitle = ValidTitle(binding.ItemLabel == null ? null : binding.ItemLabel.Value);
                            var englishTitle = ValidTitle(binding.EnglishTitle == null ? null : binding.EnglishTitle.Value);
                            var title = primaryTitle ?? englishTitle;
                            var description = ValidTitle(binding.Description == null ? null : binding.Description.Value);
                            if (string.IsNullOrWhiteSpace(title))
                            {
                                skippedUnnamed++;
                                continue;
                            }

                            var date = binding.Date == null ? null : binding.Date.Value;
                            int year;
                            int? parsedYear = int.TryParse(date != null && date.Length >= 4 ? date.Substring(0, 4) : null,
                                NumberStyles.Integer, CultureInfo.InvariantCulture, out year) ? (int?)year : null;
                            int parsedTmdb;
                            int? tmdbId = int.TryParse(binding.Tmdb == null ? null : binding.Tmdb.Value,
                                NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedTmdb) && parsedTmdb > 0
                                ? (int?)parsedTmdb : null;
                            var imdbId = NormalizeImdbId(binding.Imdb == null ? null : binding.Imdb.Value);
                            // P3383 is the dedicated film-poster property. Do not substitute
                            // a generic image property here: it can be a still or unrelated photo.
                            var posterValue = binding.FilmPoster == null ? null : binding.FilmPoster.Value;

                            int parsedRank;
                            int? sourceRank = int.TryParse(binding.Rank == null ? null : binding.Rank.Value,
                                NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedRank) && parsedRank > 0
                                ? (int?)parsedRank : null;
                            var movie = new DiscoveryMovie
                            {
                                Title = title,
                                OriginalTitle = !string.IsNullOrWhiteSpace(englishTitle) &&
                                    !string.Equals(englishTitle, title, StringComparison.OrdinalIgnoreCase) ? englishTitle : null,
                                Year = parsedYear,
                                Released = date,
                                // A short Wikidata description is only a fallback. Emby's
                                // one-time forced refresh can replace it with a full synopsis.
                                Overview = description,
                                Ids = new DiscoveryMovieIds
                                {
                                    Imdb = imdbId,
                                    Tmdb = tmdbId,
                                    Trakt = 0
                                },
                                SourceId = qid,
                                ImageUrl = NormalizeImageUrl(posterValue),
                                SourceName = sourceRank.HasValue ? "IMDb Top 100 + Wikidata" : "Wikidata",
                                SourceRank = sourceRank
                            };
                            movies.Add(movie);
                        }
                    }

                    var estimatedTotal = offset + movies.Count + (movies.Count == PageSize ? PageSize : 0);
                    var result = new DiscoveryResponse { Results = movies, TotalResults = estimatedTotal };
                    if (skippedUnnamed > 0)
                    {
                        // The channel logs the aggregate when the response is consumed.
                        result.SkippedUnnamedTitles = skippedUnnamed;
                    }
                    return result;
                }
            }
        }

        private static bool IsTransient(WebException exception)
        {
            if (exception == null) return false;
            var response = exception.Response as HttpWebResponse;
            if (response != null)
            {
                var status = (int)response.StatusCode;
                return status == 408 || status == 429 || status == 500 || status == 502 ||
                    status == 503 || status == 504;
            }
            return exception.Status == WebExceptionStatus.Timeout ||
                exception.Status == WebExceptionStatus.ConnectFailure ||
                exception.Status == WebExceptionStatus.NameResolutionFailure ||
                exception.Status == WebExceptionStatus.ReceiveFailure;
        }

        private static bool IsQid(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length < 2 ||
                char.ToUpperInvariant(value[0]) != 'Q') return false;
            for (var i = 1; i < value.Length; i++)
                if (!char.IsDigit(value[i])) return false;
            return true;
        }

        private static string ValidTitle(string value)
        {
            var title = (value ?? string.Empty).Trim();
            return title.Length == 0 || IsQid(title) ? null : title;
        }

        private static string NormalizeImdbId(string value)
        {
            var imdb = (value ?? string.Empty).Trim();
            if (imdb.Length < 3 || !imdb.StartsWith("tt", StringComparison.OrdinalIgnoreCase)) return null;
            for (var i = 2; i < imdb.Length; i++)
                if (!char.IsDigit(imdb[i])) return null;
            return imdb;
        }

        private static string BuildQuery(string categoryId, int offset)
        {
            var now = DateTime.UtcNow;
            var isUpcoming = string.Equals(categoryId, SmartMediaDiscoveryChannel.CategoryUpcoming, StringComparison.Ordinal);
            string dateFilter;
            string aggregate;
            string order;
            if (isUpcoming)
            {
                var end = now.AddMonths(18).ToString("yyyy-MM-ddT23:59:59Z", CultureInfo.InvariantCulture);
                dateFilter = "FILTER(?releaseDate >= NOW() && ?releaseDate <= \"" + end + "\"^^xsd:dateTime)";
                aggregate = "MIN";
                order = "ORDER BY ASC(?date) ?item";
            }
            else
            {
                var recentStart = now.AddMonths(-12).ToString("yyyy-MM-ddT00:00:00Z", CultureInfo.InvariantCulture);
                dateFilter = "FILTER(?releaseDate >= \"" + recentStart + "\"^^xsd:dateTime && ?releaseDate <= NOW())";
                aggregate = "MAX";
                order = "ORDER BY DESC(?date) ?item";
            }

            // Filter date values before aggregation and limit the candidates before
            // label/ID/poster joins. Recent uses the latest qualifying date; upcoming
            // uses the first future date.
            var dateSelection = "  { SELECT ?item (" + aggregate + "(?releaseDate) AS ?date) WHERE { " +
                "?item wdt:P31 wd:Q11424; wdt:P577 ?releaseDate. " + "FILTER EXISTS { ?item rdfs:label ?candidateTitle. FILTER(LANG(?candidateTitle) IN ('de', 'en')) } " + dateFilter + " " +
                "} GROUP BY ?item " + order + " LIMIT " + PageSize.ToString(CultureInfo.InvariantCulture) +
                " OFFSET " + offset.ToString(CultureInfo.InvariantCulture) + " }\n";

            return "PREFIX wd: <http://www.wikidata.org/entity/>\n" +
                   "PREFIX wdt: <http://www.wikidata.org/prop/direct/>\n" +
                   "PREFIX wikibase: <http://wikiba.se/ontology#>\n" +
                   "PREFIX bd: <http://www.bigdata.com/rdf#>\n" +
                   "PREFIX xsd: <http://www.w3.org/2001/XMLSchema#>\n" +
                   "PREFIX rdfs: <http://www.w3.org/2000/01/rdf-schema#>\n" +
                   "SELECT ?item ?itemLabel ?date (SAMPLE(?itemDescription) AS ?description) " +
                   "(SAMPLE(?englishTitleValue) AS ?englishTitle) " +
                   "(SAMPLE(?imdbValue) AS ?imdb) (SAMPLE(?tmdbValue) AS ?tmdb) " +
                   "(SAMPLE(?filmPosterValue) AS ?filmPoster) WHERE {\n" +
                   dateSelection +
                   "  OPTIONAL { ?item wdt:P345 ?imdbValue. }\n" +
                   "  OPTIONAL { ?item wdt:P4947 ?tmdbValue. }\n" +
                   "  OPTIONAL { ?item wdt:P3383 ?filmPosterValue. }\n" +
                   "  OPTIONAL { ?item rdfs:label ?englishTitleValue. FILTER(LANG(?englishTitleValue) = \"en\") }\n" +
                   "  SERVICE wikibase:label { bd:serviceParam wikibase:language \"de,en\". }\n" +
                   "} GROUP BY ?item ?itemLabel ?date\n" + order;
        }

        private static string BuildFallbackQuery(string categoryId, int offset)
        {
            var now = DateTime.UtcNow;
            var isUpcoming = string.Equals(categoryId, SmartMediaDiscoveryChannel.CategoryUpcoming, StringComparison.Ordinal);
            string dateFilter;
            string aggregate;
            string order;
            if (isUpcoming)
            {
                var end = now.AddMonths(18).ToString("yyyy-MM-ddT23:59:59Z", CultureInfo.InvariantCulture);
                dateFilter = "FILTER(?releaseDate >= NOW() && ?releaseDate <= \"" + end + "\"^^xsd:dateTime)";
                aggregate = "MIN";
                order = "ORDER BY ASC(?date) ?item";
            }
            else
            {
                var recentStart = now.AddMonths(-12).ToString("yyyy-MM-ddT00:00:00Z", CultureInfo.InvariantCulture);
                dateFilter = "FILTER(?releaseDate >= \"" + recentStart + "\"^^xsd:dateTime && ?releaseDate <= NOW())";
                aggregate = "MAX";
                order = "ORDER BY DESC(?date) ?item";
            }
            var dateSelection = "  { SELECT ?item (" + aggregate + "(?releaseDate) AS ?date) WHERE { " +
                "?item wdt:P31 wd:Q11424; wdt:P577 ?releaseDate. " + "FILTER EXISTS { ?item rdfs:label ?candidateTitle. FILTER(LANG(?candidateTitle) IN ('de', 'en')) } " + dateFilter + " " +
                "} GROUP BY ?item " + order + " LIMIT " + PageSize.ToString(CultureInfo.InvariantCulture) +
                " OFFSET " + offset.ToString(CultureInfo.InvariantCulture) + " }\n";
            return "PREFIX wd: <http://www.wikidata.org/entity/>\n" +
                   "PREFIX wdt: <http://www.wikidata.org/prop/direct/>\n" +
                   "PREFIX wikibase: <http://wikiba.se/ontology#>\n" +
                   "PREFIX bd: <http://www.bigdata.com/rdf#>\n" +
                   "PREFIX xsd: <http://www.w3.org/2001/XMLSchema#>\n" +
                   "PREFIX rdfs: <http://www.w3.org/2000/01/rdf-schema#>\n" +
                   "SELECT ?item ?itemLabel ?date (SAMPLE(?itemDescription) AS ?description) " +
                   "(SAMPLE(?imdbValue) AS ?imdb) (SAMPLE(?tmdbValue) AS ?tmdb) " +
                   "(SAMPLE(?filmPosterValue) AS ?filmPoster) WHERE {\n" +
                   dateSelection +
                   "  OPTIONAL { ?item wdt:P345 ?imdbValue. }\n" +
                   "  OPTIONAL { ?item wdt:P4947 ?tmdbValue. }\n" +
                   "  OPTIONAL { ?item wdt:P3383 ?filmPosterValue. }\n" +
                   "  SERVICE wikibase:label { bd:serviceParam wikibase:language \"de,en\". }\n" +
                   "} GROUP BY ?item ?itemLabel ?date\n" + order;
        }

        private static string NormalizeImageUrl(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            var candidate = value.Trim();

            // Wikidata CommonsMedia values are normally returned as a Special:FilePath
            // URI. Keep absolute HTTP(S) image URLs and prefer HTTPS.
            Uri absolute;
            if (Uri.TryCreate(candidate, UriKind.Absolute, out absolute) &&
                (absolute.Scheme == Uri.UriSchemeHttp || absolute.Scheme == Uri.UriSchemeHttps))
            {
                if (absolute.Scheme == Uri.UriSchemeHttp)
                    return "https://" + candidate.Substring("http://".Length);
                return candidate;
            }

            // Be defensive if the endpoint/client supplies the Commons file name
            // rather than its URI (P3383 is the dedicated film-poster property).
            if (candidate.StartsWith("File:", StringComparison.OrdinalIgnoreCase))
                candidate = candidate.Substring("File:".Length);
            candidate = candidate.TrimStart('/');
            if (candidate.Length == 0) return null;
            return "https://commons.wikimedia.org/wiki/Special:FilePath/" + Uri.EscapeDataString(candidate);
        }

        private static string ExtractLastSegment(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            var index = value.LastIndexOf('/');
            return index >= 0 && index < value.Length - 1 ? value.Substring(index + 1) : value;
        }

        private sealed class CacheEntry
        {
            public DiscoveryResponse Response { get; set; }
            public DateTime SavedAtUtc { get; set; }
            public DateTime ExpiresUtc { get; set; }
        }
    }

    [DataContract]
    internal sealed class WikidataSparqlResponse
    {
        [DataMember(Name = "results")] public WikidataResults Results { get; set; }
    }

    [DataContract]
    internal sealed class WikidataResults
    {
        [DataMember(Name = "bindings")] public List<WikidataBinding> Bindings { get; set; }
    }

    [DataContract]
    internal sealed class WikidataBinding
    {
        [DataMember(Name = "item")] public WikidataValue Item { get; set; }
        [DataMember(Name = "itemLabel")] public WikidataValue ItemLabel { get; set; }
        [DataMember(Name = "description")] public WikidataValue Description { get; set; }
        [DataMember(Name = "englishTitle")] public WikidataValue EnglishTitle { get; set; }
        [DataMember(Name = "date")] public WikidataValue Date { get; set; }
        [DataMember(Name = "imdb")] public WikidataValue Imdb { get; set; }
        [DataMember(Name = "tmdb")] public WikidataValue Tmdb { get; set; }
        [DataMember(Name = "filmPoster")] public WikidataValue FilmPoster { get; set; }
        [DataMember(Name = "sitelinks")] public WikidataValue Sitelinks { get; set; }
        [DataMember(Name = "rank")] public WikidataValue Rank { get; set; }
    }

    [DataContract]
    internal sealed class WikidataValue
    {
        [DataMember(Name = "type")] public string Type { get; set; }
        [DataMember(Name = "value")] public string Value { get; set; }
    }
}
