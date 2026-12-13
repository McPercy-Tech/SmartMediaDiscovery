using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;
using System.Xml;
using System.Xml.Linq;

namespace SmartMediaDiscovery.ChannelPoC
{
    /// <summary>
    /// Read-only integration for public MDBList movie lists. List membership and IDs
    /// are imported, together with MDBList's optional poster URL as an artwork fallback.
    /// MDBList supplies list membership, provider IDs and poster artwork; Emby owns the localized movie overview.
    /// </summary>
    internal static class MDBListClient
    {
        private const string ApiBaseUrl = "https://api.mdblist.com";
        private const int PageSize = MDBListPagination.ApiPageSize;
        private static readonly object CacheLock = new object();
        private static readonly Dictionary<string, CacheEntry> PageCache = new Dictionary<string, CacheEntry>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, CachedListMetadata> MetadataCache = new Dictionary<string, CachedListMetadata>(StringComparer.OrdinalIgnoreCase);
        private static readonly TimeSpan CacheDuration = TimeSpan.FromHours(12);

        public static string NormalizeUrlLines(string value)
        {
            var normalized = new List<string>();
            foreach (var line in (value ?? string.Empty).Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                MDBListListConfig parsed;
                string error;
                if (!TryParseListUrl(line.Trim(), out parsed, out error))
                    throw new InvalidOperationException("Ungültige MDBList-URL '" + line.Trim() + "': " + error);
                if (!normalized.Any(x => string.Equals(x, parsed.CanonicalUrl, StringComparison.OrdinalIgnoreCase)))
                    normalized.Add(parsed.CanonicalUrl);
            }
            return string.Join(Environment.NewLine, normalized);
        }

        public static List<MDBListListConfig> ParseConfiguredLists(string value)
        {
            var result = new List<MDBListListConfig>();
            foreach (var line in (value ?? string.Empty).Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                MDBListListConfig parsed;
                string error;
                if (TryParseListUrl(line.Trim(), out parsed, out error))
                {
                    if (!result.Any(x => string.Equals(x.CanonicalUrl, parsed.CanonicalUrl, StringComparison.OrdinalIgnoreCase)))
                        result.Add(parsed);
                }
            }
            return result;
        }

        public static bool TryParseListUrl(string value, out MDBListListConfig list, out string error)
        {
            list = null;
            error = null;
            Uri uri;
            if (string.IsNullOrWhiteSpace(value) || !Uri.TryCreate(value.Trim(), UriKind.Absolute, out uri))
            {
                error = "Bitte eine vollständige HTTPS-Listen-URL angeben.";
                return false;
            }
            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
                !(string.Equals(uri.Host, "mdblist.com", StringComparison.OrdinalIgnoreCase) ||
                  string.Equals(uri.Host, "www.mdblist.com", StringComparison.OrdinalIgnoreCase)))
            {
                error = "Es sind ausschließlich HTTPS-URLs von mdblist.com erlaubt.";
                return false;
            }
            var parts = uri.AbsolutePath.Trim('/').Split('/');
            if (parts.Length == 4 &&
                string.Equals(parts[0], "lists", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(parts[1], "official", StringComparison.OrdinalIgnoreCase))
            {
                var mediaPath = Uri.UnescapeDataString(parts[2]);
                var officialSlug = Uri.UnescapeDataString(parts[3]);
                if (!string.Equals(mediaPath, "movies", StringComparison.OrdinalIgnoreCase))
                {
                    error = "Smart Media Discovery unterstützt offizielle MDBList-Filmlisten (‚movies‘), keine Show-Listen.";
                    return false;
                }
                if (string.IsNullOrWhiteSpace(officialSlug) || officialSlug.Contains("/") || officialSlug.Contains(".."))
                {
                    error = "Die offizielle MDBList-Listen-URL enthält ungültige Pfadbestandteile.";
                    return false;
                }
                list = new MDBListListConfig
                {
                    Username = "official",
                    UserName = "MDBList Official",
                    Slug = officialSlug,
                    OfficialSlug = officialSlug,
                    OfficialMediaType = "movie",
                    IsOfficial = true,
                    MediaType = "movie",
                    CanonicalUrl = "https://mdblist.com/lists/official/movies/" + Uri.EscapeDataString(officialSlug)
                };
                return true;
            }

            if (parts.Length != 3 || !string.Equals(parts[0], "lists", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(parts[1]) || string.IsNullOrWhiteSpace(parts[2]))
            {
                error = "Erwartet wird eine Benutzerliste im Format https://mdblist.com/lists/benutzer/listenname oder eine offizielle Filmliste im Format https://mdblist.com/lists/official/movies/listenname.";
                return false;
            }
            var username = Uri.UnescapeDataString(parts[1]);
            var slug = Uri.UnescapeDataString(parts[2]);
            if (username.Contains("/") || slug.Contains("/") || username.Contains("..") || slug.Contains(".."))
            {
                error = "Die Listen-URL enthält ungültige Pfadbestandteile.";
                return false;
            }
            list = new MDBListListConfig
            {
                Username = username,
                Slug = slug,
                CanonicalUrl = "https://mdblist.com/lists/" + Uri.EscapeDataString(username) + "/" + Uri.EscapeDataString(slug)
            };
            return true;
        }

        public static MDBListListConfig GetListMetadata(MDBListListConfig requested, string apiKey, CancellationToken cancellationToken)
        {
            if (requested == null) throw new ArgumentNullException(nameof(requested));
            var key = (requested.CanonicalUrl ?? (requested.Username + "/" + requested.Slug)).ToLowerInvariant();
            CachedListMetadata cached;
            lock (CacheLock)
            {
                if (MetadataCache.TryGetValue(key, out cached) && cached.ExpiresUtc > DateTime.UtcNow)
                {
                    CopyMetadata(cached.List, requested);
                    return requested;
                }
            }

            var url = requested.IsOfficial
                ? ApiBaseUrl + "/lists/official/" + Uri.EscapeDataString(requested.OfficialSlug ?? requested.Slug) +
                  "?apikey=" + Uri.EscapeDataString(apiKey ?? string.Empty)
                : ApiBaseUrl + "/lists/" + Uri.EscapeDataString(requested.Username) + "/" + Uri.EscapeDataString(requested.Slug) +
                  "?apikey=" + Uri.EscapeDataString(apiKey ?? string.Empty);

            var metadata = ReadListMetadata(url, cancellationToken, requested.IsOfficial);
            if (metadata == null || metadata.Count == 0)
                throw new InvalidOperationException("MDBList hat zu dieser URL keine Liste gefunden.");
            var selected = metadata.FirstOrDefault(x => string.Equals(x.MediaType, "movie", StringComparison.OrdinalIgnoreCase)) ?? metadata.FirstOrDefault();
            if (selected == null) throw new InvalidOperationException("MDBList hat keine gültigen Listendaten geliefert.");

            if (!string.IsNullOrWhiteSpace(selected.UserName) && !requested.IsOfficial)
                requested.Username = selected.UserName;
            requested.Name = string.IsNullOrWhiteSpace(selected.Name)
                ? (requested.IsOfficial ? (requested.Slug.Replace('-', ' ') + " Movies") : requested.Slug.Replace('-', ' '))
                : selected.Name;
            requested.Id = selected.Id;
            requested.ItemCount = selected.ItemCount;
            requested.MediaType = requested.IsOfficial ? "movie" : selected.MediaType;
            if (requested.IsOfficial && string.IsNullOrWhiteSpace(requested.UserName))
                requested.UserName = "MDBList Official";

            var saved = new CachedListMetadata { List = CloneListConfig(requested), ExpiresUtc = DateTime.UtcNow.Add(CacheDuration) };
            lock (CacheLock) MetadataCache[key] = saved;
            return requested;
        }

        private static List<MDBListListConfig> ReadListMetadata(string url, CancellationToken cancellationToken, bool official)
        {
            var bytes = ReadResponseBytes(url, cancellationToken, 15000);
            var first = bytes.FirstOrDefault(value => !char.IsWhiteSpace((char)value));
            using (var jsonStream = new MemoryStream(bytes, false))
            {
                if (first == (byte)'[')
                {
                    if (official)
                    {
                        var officialArraySerializer = new DataContractJsonSerializer(typeof(List<MDBListOfficialMetadata>));
                        var records = officialArraySerializer.ReadObject(jsonStream) as List<MDBListOfficialMetadata>;
                        return (records ?? new List<MDBListOfficialMetadata>()).Select(ToListConfig).ToList();
                    }
                    var listArraySerializer = new DataContractJsonSerializer(typeof(List<MDBListListConfig>));
                    return listArraySerializer.ReadObject(jsonStream) as List<MDBListListConfig>;
                }
                if (first == (byte)'{')
                {
                    if (official)
                    {
                        var officialObjectSerializer = new DataContractJsonSerializer(typeof(MDBListOfficialMetadata));
                        var record = officialObjectSerializer.ReadObject(jsonStream) as MDBListOfficialMetadata;
                        return record == null ? new List<MDBListListConfig>() : new List<MDBListListConfig> { ToListConfig(record) };
                    }
                    var singleObjectSerializer = new DataContractJsonSerializer(typeof(MDBListListConfig));
                    var single = singleObjectSerializer.ReadObject(jsonStream) as MDBListListConfig;
                    return single == null ? new List<MDBListListConfig>() : new List<MDBListListConfig> { single };
                }
            }
            throw new InvalidOperationException("MDBList hat ein unbekanntes Listen-Metadatenformat geliefert.");
        }

        private static MDBListListConfig ToListConfig(MDBListOfficialMetadata record)
        {
            if (record == null) return null;
            return new MDBListListConfig
            {
                Name = record.Name,
                Slug = record.Slug,
                MediaType = string.IsNullOrWhiteSpace(record.MediaType) ? "movie" : record.MediaType,
                ItemCount = record.ItemCount,
                UserName = "MDBList Official",
                Username = "official",
                IsOfficial = true,
                OfficialSlug = record.Slug,
                OfficialMediaType = "movie"
            };
        }

        private static byte[] ReadResponseBytes(string url, CancellationToken cancellationToken, int timeoutMs)
        {
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = "GET";
            request.Accept = "application/json";
            request.UserAgent = "SmartMediaDiscovery/7 (Emby Server plugin)";
            request.Timeout = timeoutMs;
            request.ReadWriteTimeout = timeoutMs;
            request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            using (cancellationToken.Register(() => request.Abort()))
            using (var response = (HttpWebResponse)request.GetResponse())
            using (var stream = response.GetResponseStream())
            {
                if (stream == null) throw new InvalidOperationException("MDBList hat eine leere Antwort geliefert.");
                using (var buffer = new MemoryStream())
                {
                    stream.CopyTo(buffer);
                    return buffer.ToArray();
                }
            }
        }

        private static MDBListListConfig CloneListConfig(MDBListListConfig source)
        {
            return new MDBListListConfig
            {
                Id = source.Id,
                UserName = source.UserName,
                Name = source.Name,
                Slug = source.Slug,
                MediaType = source.MediaType,
                ItemCount = source.ItemCount,
                Username = source.Username,
                CanonicalUrl = source.CanonicalUrl,
                IsOfficial = source.IsOfficial,
                OfficialSlug = source.OfficialSlug,
                OfficialMediaType = source.OfficialMediaType
            };
        }

        private static void CopyMetadata(MDBListListConfig source, MDBListListConfig target)
        {
            target.Name = source.Name;
            target.Id = source.Id;
            target.ItemCount = source.ItemCount;
            target.MediaType = source.MediaType;
            target.UserName = source.UserName;
            target.Username = source.Username;
            target.IsOfficial = source.IsOfficial;
            target.OfficialSlug = source.OfficialSlug;
            target.OfficialMediaType = source.OfficialMediaType;
        }

        public static DiscoveryResponse GetMovies(MDBListListConfig list, string apiKey, int offset, CancellationToken cancellationToken)
        {
            if (list == null) throw new ArgumentNullException(nameof(list));
            if (string.IsNullOrWhiteSpace(list.Name))
                GetListMetadata(list, apiKey, cancellationToken);
            offset = Math.Max(0, offset);
            var cacheKey = (list.CanonicalUrl ?? (list.Username + "/" + list.Slug)) + "/movie/poster-only-page1000-v2/" + offset.ToString(CultureInfo.InvariantCulture);
            CacheEntry cached;
            lock (CacheLock)
            {
                if (PageCache.TryGetValue(cacheKey, out cached) && cached.ExpiresUtc > DateTime.UtcNow)
                    return cached.Response;
            }

            var itemsPath = list.IsOfficial
                ? "/lists/official/" + Uri.EscapeDataString(list.OfficialSlug ?? list.Slug) + "/items"
                : "/lists/" + Uri.EscapeDataString(list.Username) + "/" + Uri.EscapeDataString(list.Slug) + "/items/movie";
            var url = ApiBaseUrl + itemsPath +
                      "?apikey=" + Uri.EscapeDataString(apiKey ?? string.Empty) +
                      "&limit=" + PageSize.ToString(CultureInfo.InvariantCulture) +
                      "&offset=" + offset.ToString(CultureInfo.InvariantCulture) +
                      (list.IsOfficial ? "&mediatype=movie" : string.Empty) +
                      "&append_to_response=poster";
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = "GET";
            request.Accept = "application/json";
            request.UserAgent = "SmartMediaDiscovery/7 (Emby Server plugin)";
            request.Timeout = 20000;
            request.ReadWriteTimeout = 20000;
            request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;

            using (cancellationToken.Register(() => request.Abort()))
            using (var response = (HttpWebResponse)request.GetResponse())
            using (var stream = response.GetResponseStream())
            {
                if (stream == null) throw new InvalidOperationException("MDBList hat eine leere Antwort geliefert.");

                // Keep one response buffer so the normal typed fields and the optional
                // poster payload can be parsed independently. MDBList documents the
                // append_to_response parameter but not a stable JSON type for `poster`;
                // it may be a URL string or a nested object containing a URL/path.
                byte[] responseBytes;
                using (var buffer = new MemoryStream())
                {
                    stream.CopyTo(buffer);
                    responseBytes = buffer.ToArray();
                }

                MDBListItemsEnvelope envelope;
                using (var jsonStream = new MemoryStream(responseBytes, false))
                {
                    var serializer = new DataContractJsonSerializer(typeof(MDBListItemsEnvelope));
                    envelope = serializer.ReadObject(jsonStream) as MDBListItemsEnvelope;
                }

                string posterExtractionDiagnostic;
                var posterUrls = ExtractPosterUrls(responseBytes, out posterExtractionDiagnostic);
                var rawMovies = envelope == null ? null : (envelope.Movies ?? envelope.Items ?? envelope.Results);
                var movies = new List<DiscoveryMovie>();
                if (rawMovies != null)
                {
                    foreach (var raw in rawMovies)
                    {
                        if (raw == null || string.IsNullOrWhiteSpace(raw.Title)) continue;
                        var imdb = raw.Ids == null ? raw.ImdbId : raw.Ids.Imdb;
                        var tmdb = raw.Ids == null ? (int?)null : raw.Ids.Tmdb;
                        if (string.IsNullOrWhiteSpace(imdb)) imdb = raw.ImdbId;
                        if (!tmdb.HasValue || tmdb.Value <= 0) tmdb = raw.TmdbId;
                        string posterUrl = null;
                        if (posterUrls != null) posterUrls.TryGetValue(raw.Id, out posterUrl);
                        movies.Add(new DiscoveryMovie
                        {
                            Title = raw.Title.Trim(),
                            Year = raw.ReleaseYear > 0 ? (int?)raw.ReleaseYear : null,
                            ImageUrl = posterUrl,
                            Ids = new DiscoveryMovieIds { Imdb = imdb, Tmdb = tmdb, Trakt = 0 },
                            SourceId = tmdb.HasValue ? "tmdb-" + tmdb.Value.ToString(CultureInfo.InvariantCulture) :
                                (!string.IsNullOrWhiteSpace(imdb) ? "imdb-" + imdb : "mdblist-" + raw.Id.ToString(CultureInfo.InvariantCulture)),
                            SourceName = "MDBList: " + (list.Name ?? list.Slug)
                        });
                    }
                }

                int total;
                if (!int.TryParse(response.GetResponseHeader("X-Matched-Items"), out total) &&
                    !int.TryParse(response.GetResponseHeader("X-Total-Items"), out total))
                    total = Math.Max(offset + movies.Count, list.ItemCount);

                var result = new DiscoveryResponse
                {
                    Results = movies,
                    TotalResults = total,
                    ApiHasMore = MDBListPagination.ReadHasMoreHeader(response),
                    FetchedItemCount = rawMovies == null ? 0 : rawMovies.Count,
                    PosterExtractionDiagnostic = posterExtractionDiagnostic + " | MDBList-Descriptions=ignored; Emby providers own Overview"
                };
                lock (CacheLock)
                    PageCache[cacheKey] = new CacheEntry { Response = result, ExpiresUtc = DateTime.UtcNow.Add(CacheDuration) };
                return result;
            }
        }


        public static DiscoveryResponse GetAllMovies(MDBListListConfig list, string apiKey, CancellationToken cancellationToken)
        {
            var aggregate = MDBListPagination.FetchAll(
                list == null ? "unbekannte Filmliste" : (list.Name ?? list.Slug),
                cancellationToken,
                offset =>
                {
                    var page = GetMovies(list, apiKey, offset, cancellationToken);
                    return new MDBListPage<DiscoveryMovie>
                    {
                        Items = page.Results,
                        FetchedItemCount = page.FetchedItemCount,
                        HasMore = page.ApiHasMore,
                        Diagnostic = page.PosterExtractionDiagnostic
                    };
                },
                movie => !string.IsNullOrWhiteSpace(movie.SourceId)
                    ? movie.SourceId.Trim()
                    : (movie.Title ?? string.Empty).Trim().ToLowerInvariant() + "|" +
                      movie.Year.GetValueOrDefault().ToString(CultureInfo.InvariantCulture));

            return new DiscoveryResponse
            {
                Results = aggregate.Items,
                TotalResults = aggregate.Items.Count,
                FetchedItemCount = aggregate.Items.Count,
                ApiPages = aggregate.ApiPages,
                PosterExtractionDiagnostic = "Vollstaendige MDBList-Filmliste | API-Seiten=" +
                    aggregate.ApiPages.ToString(CultureInfo.InvariantCulture) + " | " + aggregate.PageDiagnostics
            };
        }

        private static Dictionary<int, string> ExtractPosterUrls(byte[] jsonBytes, out string diagnostic)
        {
            var result = new Dictionary<int, string>();
            var posterFields = 0;
            try
            {
                using (var reader = JsonReaderWriterFactory.CreateJsonReader(jsonBytes, XmlDictionaryReaderQuotas.Max))
                {
                    var document = XDocument.Load(reader);
                    var moviesNode = document.Descendants().FirstOrDefault(element =>
                        string.Equals(element.Name.LocalName, "movies", StringComparison.OrdinalIgnoreCase)) ??
                        document.Descendants().FirstOrDefault(element =>
                        string.Equals(element.Name.LocalName, "items", StringComparison.OrdinalIgnoreCase)) ??
                        document.Descendants().FirstOrDefault(element =>
                        string.Equals(element.Name.LocalName, "results", StringComparison.OrdinalIgnoreCase));
                    if (moviesNode == null)
                    {
                        diagnostic = "JSON-Posterauswertung: movies-Array fehlt in der Antwort.";
                        return result;
                    }

                    foreach (var movieNode in moviesNode.Elements())
                    {
                        var idText = movieNode.Elements().FirstOrDefault(element =>
                            string.Equals(element.Name.LocalName, "id", StringComparison.OrdinalIgnoreCase))?.Value;
                        int movieId;
                        if (!int.TryParse(idText, NumberStyles.Integer, CultureInfo.InvariantCulture, out movieId) || movieId <= 0)
                            continue;

                        var posterNode = movieNode.Elements().FirstOrDefault(element =>
                            string.Equals(element.Name.LocalName, "poster", StringComparison.OrdinalIgnoreCase));
                        if (posterNode == null)
                        {
                            posterNode = movieNode.Elements().FirstOrDefault(element =>
                                string.Equals(element.Name.LocalName, "poster_url", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(element.Name.LocalName, "poster_path", StringComparison.OrdinalIgnoreCase));
                        }
                        if (posterNode != null) posterFields++;

                        var posterUrl = ExtractPosterCandidate(posterNode);
                        if (!string.IsNullOrWhiteSpace(posterUrl))
                        {
                            result[movieId] = posterUrl;

                            // Some API responses expose the list's internal item id,
                            // while the metadata block separately exposes TMDb id.
                            // Index both so the URL still maps to the typed movie record.
                            var idsNode = movieNode.Elements().FirstOrDefault(element =>
                                string.Equals(element.Name.LocalName, "ids", StringComparison.OrdinalIgnoreCase));
                            var tmdbText = idsNode == null ? null : idsNode.Elements().FirstOrDefault(element =>
                                string.Equals(element.Name.LocalName, "tmdb", StringComparison.OrdinalIgnoreCase))?.Value;
                            int tmdbId;
                            if (int.TryParse(tmdbText, NumberStyles.Integer, CultureInfo.InvariantCulture, out tmdbId) && tmdbId > 0)
                                result[tmdbId] = posterUrl;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                // Poster artwork is optional. A malformed/changed poster extension
                // must never prevent the core MDBList movie list from loading.
                diagnostic = "JSON-Posterauswertung fehlgeschlagen: " + ex.GetType().Name + ": " + ex.Message;
                return new Dictionary<int, string>();
            }

            diagnostic = string.Format(CultureInfo.InvariantCulture,
                "JSON-Posterauswertung erfolgreich | Posterfelder={0} | NutzbareHTTPS-URLs={1}",
                posterFields, result.Count);
            return result;
        }

        private static string ExtractPosterCandidate(XElement posterNode)
        {
            if (posterNode == null) return null;

            foreach (var value in posterNode.DescendantsAndSelf()
                .Where(element => !element.HasElements)
                .Select(element => element.Value))
            {
                var normalized = NormalizePosterUrl(value);
                if (!string.IsNullOrWhiteSpace(normalized)) return normalized;
            }

            return null;
        }

        private static string NormalizePosterUrl(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            var candidate = value.Trim();

            // MDBList may return a full TMDb image URL or a TMDb poster path. Never
            // accept arbitrary schemes, credentials, localhost or private endpoints.
            if (candidate.StartsWith("//", StringComparison.Ordinal))
                candidate = "https:" + candidate;
            else if (candidate.StartsWith("/", StringComparison.Ordinal))
            {
                candidate = candidate.StartsWith("/t/p/", StringComparison.OrdinalIgnoreCase)
                    ? "https://image.tmdb.org" + candidate
                    : "https://image.tmdb.org/t/p/w500" + candidate;
            }

            Uri uri;
            if (!Uri.TryCreate(candidate, UriKind.Absolute, out uri) || !string.IsNullOrEmpty(uri.UserInfo))
                return null;

            var host = uri.Host.ToLowerInvariant();
            var trustedHost = string.Equals(host, "image.tmdb.org", StringComparison.Ordinal) ||
                string.Equals(host, "img.mdblist.com", StringComparison.Ordinal) ||
                string.Equals(host, "images.mdblist.com", StringComparison.Ordinal) ||
                string.Equals(host, "cdn.mdblist.com", StringComparison.Ordinal);
            if (!trustedHost) return null;

            // If the provider ever returns an HTTP image URL, upgrade it only after
            // validating the allowlisted host. Arbitrary HTTP destinations stay blocked.
            if (string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase))
                uri = new UriBuilder(uri) { Scheme = Uri.UriSchemeHttps, Port = -1 }.Uri;
            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
                return null;

            return uri.AbsoluteUri;
        }

        [DataContract]
        private sealed class MDBListItemsEnvelope
        {
            [DataMember(Name = "movies")]
            public List<MDBListMovie> Movies { get; set; }
            [DataMember(Name = "items")]
            public List<MDBListMovie> Items { get; set; }
            [DataMember(Name = "results")]
            public List<MDBListMovie> Results { get; set; }
        }

        [DataContract]
        private sealed class MDBListMovie
        {
            [DataMember(Name = "id")] public int Id { get; set; }
            [DataMember(Name = "title")] public string Title { get; set; }
            [DataMember(Name = "imdb_id")] public string ImdbId { get; set; }
            [DataMember(Name = "tmdb_id")] public int? TmdbId { get; set; }
            [DataMember(Name = "release_year")] public int ReleaseYear { get; set; }
            [DataMember(Name = "overview")] public string Overview { get; set; }
            [DataMember(Name = "description")] public string Description { get; set; }
            // Poster artwork is extracted from the raw JSON separately. This keeps
            // the list contract tolerant of either a string or nested poster object.
            [DataMember(Name = "ids")] public MDBListMovieIds Ids { get; set; }
        }

        [DataContract]
        private sealed class MDBListMovieIds
        {
            [DataMember(Name = "imdb")] public string Imdb { get; set; }
            [DataMember(Name = "tmdb")] public int? Tmdb { get; set; }
        }

        [DataContract]
        private sealed class MDBListOfficialMetadata
        {
            [DataMember(Name = "name")] public string Name { get; set; }
            [DataMember(Name = "slug")] public string Slug { get; set; }
            [DataMember(Name = "mediatype")] public string MediaType { get; set; }
            [DataMember(Name = "items")] public int ItemCount { get; set; }
        }

        private sealed class CacheEntry
        {
            public DiscoveryResponse Response { get; set; }
            public DateTime ExpiresUtc { get; set; }
        }

        private sealed class CachedListMetadata
        {
            public MDBListListConfig List { get; set; }
            public DateTime ExpiresUtc { get; set; }
        }
    }
}

namespace SmartMediaDiscovery.ChannelPoC
{
    [DataContract]
    internal sealed class MDBListListConfig
    {
        [DataMember(Name = "id")] public int Id { get; set; }
        [DataMember(Name = "user_name")] public string UserName { get; set; }
        [DataMember(Name = "name")] public string Name { get; set; }
        [DataMember(Name = "slug")] public string Slug { get; set; }
        [DataMember(Name = "mediatype")] public string MediaType { get; set; }
        [DataMember(Name = "items")] public int ItemCount { get; set; }
        [IgnoreDataMember] public string Username { get; set; }
        [IgnoreDataMember] public string CanonicalUrl { get; set; }
        [IgnoreDataMember] public bool IsOfficial { get; set; }
        [IgnoreDataMember] public string OfficialSlug { get; set; }
        [IgnoreDataMember] public string OfficialMediaType { get; set; }
        [IgnoreDataMember] public string FolderKey => IsOfficial
            ? "official~" + (OfficialMediaType ?? "movie") + "~" + (OfficialSlug ?? Slug)
            : Username + "~" + Slug;
    }
}
