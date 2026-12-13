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
    /// <summary>MDBList public and official show-list reader. Kept separate from the proven movie-list path.</summary>
    internal static class MDBListSeriesClient
    {
        private const string ApiBaseUrl = "https://api.mdblist.com";
        private const int PageSize = MDBListPagination.ApiPageSize;
        private static readonly object CacheLock = new object();
        private static readonly Dictionary<string, CacheEntry> PageCache = new Dictionary<string, CacheEntry>(StringComparer.Ordinal);
        private static readonly Dictionary<string, CachedListMetadata> MetadataCache = new Dictionary<string, CachedListMetadata>(StringComparer.Ordinal);
        private static readonly TimeSpan CacheDuration = TimeSpan.FromHours(12);

        public static string NormalizeUrlLines(string value)
        {
            var normalized = new List<string>();
            foreach (var line in (value ?? string.Empty).Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                MDBListSeriesListConfig parsed;
                string error;
                if (!TryParseListUrl(line.Trim(), out parsed, out error))
                    throw new InvalidOperationException("Ungültige MDBList-Serien-URL '" + line.Trim() + "': " + error);
                if (!normalized.Any(x => string.Equals(x, parsed.CanonicalUrl, StringComparison.OrdinalIgnoreCase)))
                    normalized.Add(parsed.CanonicalUrl);
            }
            return string.Join(Environment.NewLine, normalized);
        }

        public static List<MDBListSeriesListConfig> ParseConfiguredLists(string value)
        {
            var result = new List<MDBListSeriesListConfig>();
            foreach (var line in (value ?? string.Empty).Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                MDBListSeriesListConfig parsed;
                string error;
                if (TryParseListUrl(line.Trim(), out parsed, out error) &&
                    !result.Any(x => string.Equals(x.CanonicalUrl, parsed.CanonicalUrl, StringComparison.OrdinalIgnoreCase)))
                    result.Add(parsed);
            }
            return result;
        }

        public static bool TryParseListUrl(string value, out MDBListSeriesListConfig list, out string error)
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
            if (parts.Length == 4 && string.Equals(parts[0], "lists", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(parts[1], "official", StringComparison.OrdinalIgnoreCase))
            {
                var mediaPath = Uri.UnescapeDataString(parts[2]);
                var slug = Uri.UnescapeDataString(parts[3]);
                if (!string.Equals(mediaPath, "shows", StringComparison.OrdinalIgnoreCase))
                {
                    error = "Für Serien müssen offizielle MDBList-URLs den Pfad ‚shows‘ verwenden, zum Beispiel /lists/official/shows/popular.";
                    return false;
                }
                if (string.IsNullOrWhiteSpace(slug) || slug.Contains("/") || slug.Contains(".."))
                {
                    error = "Die offizielle MDBList-Listen-URL enthält ungültige Pfadbestandteile.";
                    return false;
                }
                list = new MDBListSeriesListConfig
                {
                    Username = "official", UserName = "MDBList Official", Slug = slug,
                    OfficialSlug = slug, IsOfficial = true, CanonicalUrl = "https://mdblist.com/lists/official/shows/" + Uri.EscapeDataString(slug)
                };
                return true;
            }

            if (parts.Length != 3 || !string.Equals(parts[0], "lists", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(parts[1]) || string.IsNullOrWhiteSpace(parts[2]))
            {
                error = "Erwartet wird eine Benutzerliste https://mdblist.com/lists/benutzer/listenname oder eine offizielle Serienliste https://mdblist.com/lists/official/shows/listenname.";
                return false;
            }
            var username = Uri.UnescapeDataString(parts[1]);
            var listSlug = Uri.UnescapeDataString(parts[2]);
            if (username.Contains("/") || listSlug.Contains("/") || username.Contains("..") || listSlug.Contains(".."))
            {
                error = "Die Listen-URL enthält ungültige Pfadbestandteile.";
                return false;
            }
            list = new MDBListSeriesListConfig
            {
                Username = username, Slug = listSlug,
                CanonicalUrl = "https://mdblist.com/lists/" + Uri.EscapeDataString(username) + "/" + Uri.EscapeDataString(listSlug)
            };
            return true;
        }

        public static MDBListSeriesListConfig GetListMetadata(MDBListSeriesListConfig requested, string apiKey, CancellationToken cancellationToken)
        {
            if (requested == null) throw new ArgumentNullException(nameof(requested));
            var key = (requested.CanonicalUrl ?? (requested.Username + "/" + requested.Slug)).ToLowerInvariant() + "|" + (apiKey ?? string.Empty);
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
                ? ApiBaseUrl + "/lists/official/" + Uri.EscapeDataString(requested.OfficialSlug ?? requested.Slug) + "?apikey=" + Uri.EscapeDataString(apiKey ?? string.Empty)
                : ApiBaseUrl + "/lists/" + Uri.EscapeDataString(requested.Username) + "/" + Uri.EscapeDataString(requested.Slug) + "?apikey=" + Uri.EscapeDataString(apiKey ?? string.Empty);
            var metadata = ReadListMetadata(url, cancellationToken, requested.IsOfficial);
            if (metadata == null || metadata.Count == 0)
                throw new InvalidOperationException("MDBList hat zu dieser URL keine Serienliste gefunden.");
            var selected = metadata.FirstOrDefault(x => IsShowMediaType(x.MediaType));
            if (selected == null)
                throw new InvalidOperationException("Die MDBList-URL enthält keine Serienliste (mediatype=show). Bitte eine Serienliste verwenden.");

            // Keep the username from the configured URL stable. It forms part of the
            // Emby folder ID and the API path; metadata owner text is display-only.
            requested.Name = string.IsNullOrWhiteSpace(selected.Name)
                ? (requested.IsOfficial ? requested.Slug.Replace('-', ' ') + " Shows" : requested.Slug.Replace('-', ' '))
                : selected.Name;
            requested.Id = selected.Id;
            requested.ItemCount = selected.ItemCount;
            requested.MediaType = "show";
            if (requested.IsOfficial && string.IsNullOrWhiteSpace(requested.UserName)) requested.UserName = "MDBList Official";
            lock (CacheLock) MetadataCache[key] = new CachedListMetadata { List = Clone(requested), ExpiresUtc = DateTime.UtcNow.Add(CacheDuration) };
            return requested;
        }

        private static List<MDBListSeriesListConfig> ReadListMetadata(string url, CancellationToken token, bool official)
        {
            var bytes = ReadBytes(url, token, 15000);
            var first = bytes.FirstOrDefault(value => !char.IsWhiteSpace((char)value));
            using (var stream = new MemoryStream(bytes, false))
            {
                if (first == (byte)'[')
                {
                    if (official)
                    {
                        var officialArraySerializer = new DataContractJsonSerializer(typeof(List<MDBListSeriesOfficialMetadata>));
                        var records = officialArraySerializer.ReadObject(stream) as List<MDBListSeriesOfficialMetadata>;
                        return (records ?? new List<MDBListSeriesOfficialMetadata>()).Where(x => x != null).Select(ToOfficialListConfig).ToList();
                    }
                    var listArraySerializer = new DataContractJsonSerializer(typeof(List<MDBListSeriesListConfig>));
                    return listArraySerializer.ReadObject(stream) as List<MDBListSeriesListConfig>;
                }
                if (first == (byte)'{')
                {
                    if (official)
                    {
                        var officialObjectSerializer = new DataContractJsonSerializer(typeof(MDBListSeriesOfficialMetadata));
                        var record = officialObjectSerializer.ReadObject(stream) as MDBListSeriesOfficialMetadata;
                        return record == null ? new List<MDBListSeriesListConfig>() : new List<MDBListSeriesListConfig> { ToOfficialListConfig(record) };
                    }
                    var singleObjectSerializer = new DataContractJsonSerializer(typeof(MDBListSeriesListConfig));
                    var one = singleObjectSerializer.ReadObject(stream) as MDBListSeriesListConfig;
                    return one == null ? new List<MDBListSeriesListConfig>() : new List<MDBListSeriesListConfig> { one };
                }
            }
            throw new InvalidOperationException("MDBList hat ein unbekanntes Serienlisten-Metadatenformat geliefert.");
        }


        private static MDBListSeriesListConfig ToOfficialListConfig(MDBListSeriesOfficialMetadata record)
        {
            if (record == null) return null;
            return new MDBListSeriesListConfig
            {
                Name = record.Name,
                Slug = string.IsNullOrWhiteSpace(record.Slug) ? record.Name : record.Slug,
                Id = record.Id,
                MediaType = string.IsNullOrWhiteSpace(record.MediaType) ? "show" : record.MediaType,
                ItemCount = record.ItemCount,
                UserName = "MDBList Official",
                Username = "official",
                IsOfficial = true,
                OfficialSlug = string.IsNullOrWhiteSpace(record.Slug) ? record.Name : record.Slug
            };
        }

        private static bool IsShowMediaType(string value)
        {
            return string.Equals(value, "show", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(value, "shows", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(value, "series", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(value, "tv", StringComparison.OrdinalIgnoreCase);
        }

        public static DiscoverySeriesResponse GetShows(MDBListSeriesListConfig list, string apiKey, int offset, CancellationToken cancellationToken)
        {
            if (list == null) throw new ArgumentNullException(nameof(list));
            if (string.IsNullOrWhiteSpace(list.Name)) GetListMetadata(list, apiKey, cancellationToken);
            offset = Math.Max(0, offset);
            var cacheKey = list.CanonicalUrl + "|" + (apiKey ?? string.Empty) + "/show/poster-only-page1000-v2/" + offset.ToString(CultureInfo.InvariantCulture);
            CacheEntry cached;
            lock (CacheLock)
            {
                if (PageCache.TryGetValue(cacheKey, out cached) && cached.ExpiresUtc > DateTime.UtcNow)
                    return cached.Response;
            }

            var itemsPath = list.IsOfficial
                ? "/lists/official/" + Uri.EscapeDataString(list.OfficialSlug ?? list.Slug) + "/items"
                : "/lists/" + Uri.EscapeDataString(list.Username) + "/" + Uri.EscapeDataString(list.Slug) + "/items/show";
            var url = ApiBaseUrl + itemsPath + "?apikey=" + Uri.EscapeDataString(apiKey ?? string.Empty) +
                      "&limit=" + PageSize.ToString(CultureInfo.InvariantCulture) +
                      "&offset=" + offset.ToString(CultureInfo.InvariantCulture) +
                      (list.IsOfficial ? "&mediatype=show" : string.Empty) + "&append_to_response=poster";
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
                if (stream == null) throw new InvalidOperationException("MDBList hat eine leere Serienlisten-Antwort geliefert.");
                byte[] bytes;
                using (var buffer = new MemoryStream()) { stream.CopyTo(buffer); bytes = buffer.ToArray(); }
                MDBListSeriesItemsEnvelope envelope;
                using (var json = new MemoryStream(bytes, false))
                    envelope = new DataContractJsonSerializer(typeof(MDBListSeriesItemsEnvelope)).ReadObject(json) as MDBListSeriesItemsEnvelope;

                string posterDiagnostic;
                var posters = ExtractPosterUrls(bytes, out posterDiagnostic);
                var rawShows = envelope == null ? null : (envelope.Shows ?? envelope.Items ?? envelope.Results);
                var shows = new List<DiscoverySeries>();
                if (rawShows != null)
                {
                    foreach (var raw in rawShows)
                    {
                        if (raw == null || string.IsNullOrWhiteSpace(raw.Title)) continue;
                        var imdb = raw.Ids == null ? raw.ImdbId : raw.Ids.Imdb;
                        var tmdb = raw.Ids == null ? (int?)null : raw.Ids.Tmdb;
                        var tvdb = raw.Ids == null ? (int?)null : raw.Ids.Tvdb;
                        if (string.IsNullOrWhiteSpace(imdb)) imdb = raw.ImdbId;
                        if (!tmdb.HasValue || tmdb.Value <= 0) tmdb = raw.TmdbId;
                        if (!tvdb.HasValue || tvdb.Value <= 0) tvdb = raw.TvdbId;
                        var releaseYear = raw.ReleaseYear.GetValueOrDefault();
                        var year = releaseYear > 0 ? releaseYear : raw.Year.GetValueOrDefault();
                        string poster = null;
                        if (posters != null)
                        {
                            if (raw.Id.HasValue && raw.Id.Value > 0)
                                posters.TryGetValue(raw.Id.Value, out poster);
                            if (string.IsNullOrWhiteSpace(poster) && tmdb.HasValue && tmdb.Value > 0)
                                posters.TryGetValue(tmdb.Value, out poster);
                        }
                        shows.Add(new DiscoverySeries
                        {
                            Title = raw.Title.Trim(), Year = year > 0 ? (int?)year : null,
                            FirstAired = raw.FirstAirDate,
                            ImageUrl = poster,
                            Ids = new DiscoverySeriesIds { Imdb = imdb, Tmdb = tmdb, Tvdb = tvdb },
                            SourceId = tvdb.HasValue && tvdb.Value > 0 ? "tvdb-" + tvdb.Value.ToString(CultureInfo.InvariantCulture) :
                                (tmdb.HasValue && tmdb.Value > 0 ? "tmdb-" + tmdb.Value.ToString(CultureInfo.InvariantCulture) :
                                (!string.IsNullOrWhiteSpace(imdb) ? "imdb-" + imdb : raw.Id.HasValue && raw.Id.Value > 0 ? "mdblist-" + raw.Id.Value.ToString(CultureInfo.InvariantCulture) : null))
                        });
                    }
                }

                int total;
                if (!int.TryParse(response.GetResponseHeader("X-Matched-Items"), out total) &&
                    !int.TryParse(response.GetResponseHeader("X-Total-Items"), out total))
                    total = Math.Max(offset + shows.Count, list.ItemCount);
                var result = new DiscoverySeriesResponse
                {
                    Results = shows,
                    TotalResults = total,
                    ApiHasMore = MDBListPagination.ReadHasMoreHeader(response),
                    FetchedItemCount = rawShows == null ? 0 : rawShows.Count,
                    PosterExtractionDiagnostic = posterDiagnostic + " | MDBList-Descriptions=ignored; Emby providers own Overview"
                };
                lock (CacheLock) PageCache[cacheKey] = new CacheEntry { Response = result, ExpiresUtc = DateTime.UtcNow.Add(CacheDuration) };
                return result;
            }
        }

        public static DiscoverySeriesResponse GetAllShows(MDBListSeriesListConfig list, string apiKey, CancellationToken cancellationToken)
        {
            var aggregate = MDBListPagination.FetchAll(
                list == null ? "unbekannte Serienliste" : (list.Name ?? list.Slug),
                cancellationToken,
                offset =>
                {
                    var page = GetShows(list, apiKey, offset, cancellationToken);
                    return new MDBListPage<DiscoverySeries>
                    {
                        Items = page.Results,
                        FetchedItemCount = page.FetchedItemCount,
                        HasMore = page.ApiHasMore,
                        Diagnostic = page.PosterExtractionDiagnostic
                    };
                },
                series => !string.IsNullOrWhiteSpace(series.SourceId)
                    ? series.SourceId.Trim()
                    : (series.Title ?? string.Empty).Trim().ToLowerInvariant() + "|" +
                      series.Year.GetValueOrDefault().ToString(CultureInfo.InvariantCulture));

            return new DiscoverySeriesResponse
            {
                Results = aggregate.Items,
                TotalResults = aggregate.Items.Count,
                FetchedItemCount = aggregate.Items.Count,
                ApiPages = aggregate.ApiPages,
                PosterExtractionDiagnostic = "Vollstaendige MDBList-Serienliste | API-Seiten=" +
                    aggregate.ApiPages.ToString(CultureInfo.InvariantCulture) + " | " + aggregate.PageDiagnostics
            };
        }

        private static Dictionary<int, string> ExtractPosterUrls(byte[] bytes, out string diagnostic)
        {
            var result = new Dictionary<int, string>();
            var posterFields = 0;
            try
            {
                using (var reader = JsonReaderWriterFactory.CreateJsonReader(bytes, XmlDictionaryReaderQuotas.Max))
                {
                    var document = XDocument.Load(reader);
                    var showsNode = document.Descendants().FirstOrDefault(x => string.Equals(x.Name.LocalName, "shows", StringComparison.OrdinalIgnoreCase)) ??
                                    document.Descendants().FirstOrDefault(x => string.Equals(x.Name.LocalName, "items", StringComparison.OrdinalIgnoreCase)) ??
                                    document.Descendants().FirstOrDefault(x => string.Equals(x.Name.LocalName, "results", StringComparison.OrdinalIgnoreCase));
                    if (showsNode != null)
                    {
                        foreach (var showNode in showsNode.Elements())
                        {
                            var idText = showNode.Elements().FirstOrDefault(x => string.Equals(x.Name.LocalName, "id", StringComparison.OrdinalIgnoreCase))?.Value;
                            int id;
                            if (!int.TryParse(idText, NumberStyles.Integer, CultureInfo.InvariantCulture, out id) || id <= 0) continue;
                            var posterNode = showNode.Elements().FirstOrDefault(x => string.Equals(x.Name.LocalName, "poster", StringComparison.OrdinalIgnoreCase)) ??
                                             showNode.Elements().FirstOrDefault(x => string.Equals(x.Name.LocalName, "poster_url", StringComparison.OrdinalIgnoreCase) || string.Equals(x.Name.LocalName, "poster_path", StringComparison.OrdinalIgnoreCase));
                            if (posterNode != null) posterFields++;
                            var url = NormalizePosterUrl(posterNode == null ? null : string.Join(" ", posterNode.DescendantsAndSelf().Where(x => !x.HasElements).Select(x => x.Value)));
                            if (url != null)
                            {
                                result[id] = url;
                                var idsNode = showNode.Elements().FirstOrDefault(x => string.Equals(x.Name.LocalName, "ids", StringComparison.OrdinalIgnoreCase));
                                var tmdbText = idsNode == null ? null : idsNode.Elements().FirstOrDefault(x => string.Equals(x.Name.LocalName, "tmdb", StringComparison.OrdinalIgnoreCase))?.Value;
                                int tmdb;
                                if (int.TryParse(tmdbText, NumberStyles.Integer, CultureInfo.InvariantCulture, out tmdb) && tmdb > 0) result[tmdb] = url;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                diagnostic = "Poster-Auswertung fehlgeschlagen: " + ex.GetType().Name + ": " + ex.Message;
                return new Dictionary<int, string>();
            }
            diagnostic = string.Format(CultureInfo.InvariantCulture, "Posterfelder={0} | nutzbare HTTPS-URLs={1}", posterFields, result.Count);
            return result;
        }

        private static string NormalizePosterUrl(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            var candidate = value.Trim();
            if (candidate.StartsWith("//", StringComparison.Ordinal)) candidate = "https:" + candidate;
            else if (candidate.StartsWith("/", StringComparison.Ordinal)) candidate = candidate.StartsWith("/t/p/", StringComparison.OrdinalIgnoreCase) ? "https://image.tmdb.org" + candidate : "https://image.tmdb.org/t/p/w500" + candidate;
            Uri uri;
            if (!Uri.TryCreate(candidate, UriKind.Absolute, out uri) || !string.IsNullOrEmpty(uri.UserInfo)) return null;
            var host = uri.Host.ToLowerInvariant();
            if (host != "image.tmdb.org" && host != "img.mdblist.com" && host != "images.mdblist.com" && host != "cdn.mdblist.com") return null;
            if (uri.Scheme == Uri.UriSchemeHttp) uri = new UriBuilder(uri) { Scheme = Uri.UriSchemeHttps, Port = -1 }.Uri;
            return uri.Scheme == Uri.UriSchemeHttps ? uri.AbsoluteUri : null;
        }

        private static byte[] ReadBytes(string url, CancellationToken token, int timeoutMs)
        {
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = "GET"; request.Accept = "application/json";
            request.UserAgent = "SmartMediaDiscovery/7 (Emby Server plugin)";
            request.Timeout = timeoutMs; request.ReadWriteTimeout = timeoutMs;
            request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            using (token.Register(() => request.Abort()))
            using (var response = (HttpWebResponse)request.GetResponse())
            using (var stream = response.GetResponseStream())
            using (var buffer = new MemoryStream())
            {
                if (stream == null) throw new InvalidOperationException("MDBList hat eine leere Antwort geliefert.");
                stream.CopyTo(buffer); return buffer.ToArray();
            }
        }

        private static MDBListSeriesListConfig Clone(MDBListSeriesListConfig x) => new MDBListSeriesListConfig
        {
            Id = x.Id, UserName = x.UserName, Name = x.Name, Slug = x.Slug, MediaType = x.MediaType,
            ItemCount = x.ItemCount, Username = x.Username, CanonicalUrl = x.CanonicalUrl,
            IsOfficial = x.IsOfficial, OfficialSlug = x.OfficialSlug
        };

        private static void CopyMetadata(MDBListSeriesListConfig x, MDBListSeriesListConfig y)
        {
            y.Id = x.Id; y.UserName = x.UserName; y.Name = x.Name; y.Slug = x.Slug; y.MediaType = x.MediaType;
            y.ItemCount = x.ItemCount; y.Username = x.Username; y.IsOfficial = x.IsOfficial; y.OfficialSlug = x.OfficialSlug;
        }

        [DataContract]
        private sealed class MDBListSeriesOfficialMetadata
        {
            [DataMember(Name="id")] public int Id { get; set; }
            [DataMember(Name="name")] public string Name { get; set; }
            [DataMember(Name="slug")] public string Slug { get; set; }
            [DataMember(Name="mediatype")] public string MediaType { get; set; }
            [DataMember(Name="items")] public int ItemCount { get; set; }
        }

        [DataContract]
        private sealed class MDBListSeriesListMetadata
        {
            [DataMember(Name="id")] public int Id { get; set; }
            [DataMember(Name="user_name")] public string UserName { get; set; }
            [DataMember(Name="name")] public string Name { get; set; }
            [DataMember(Name="slug")] public string Slug { get; set; }
            [DataMember(Name="mediatype")] public string MediaType { get; set; }
            [DataMember(Name="items")] public int ItemCount { get; set; }
        }
        [DataContract]
        private sealed class MDBListSeriesItemsEnvelope
        {
            [DataMember(Name="shows")] public List<MDBListSeriesItem> Shows { get; set; }
            [DataMember(Name="items")] public List<MDBListSeriesItem> Items { get; set; }
            [DataMember(Name="results")] public List<MDBListSeriesItem> Results { get; set; }
        }
        [DataContract]
        private sealed class MDBListSeriesItem
        {
            // MDBList can omit these values or return JSON null for individual shows.
            // Nullable members keep one incomplete row from aborting deserialization of the page.
            [DataMember(Name="id")] public int? Id { get; set; }
            [DataMember(Name="title")] public string Title { get; set; }
            [DataMember(Name="imdb_id")] public string ImdbId { get; set; }
            [DataMember(Name="tmdb_id")] public int? TmdbId { get; set; }
            [DataMember(Name="tvdb_id")] public int? TvdbId { get; set; }
            [DataMember(Name="release_year")] public int? ReleaseYear { get; set; }
            [DataMember(Name="year")] public int? Year { get; set; }
            [DataMember(Name="first_air_date")] public string FirstAirDate { get; set; }
            [DataMember(Name="overview")] public string Overview { get; set; }
            [DataMember(Name="description")] public string Description { get; set; }
            [DataMember(Name="ids")] public MDBListSeriesIds Ids { get; set; }
        }
        [DataContract]
        private sealed class MDBListSeriesIds
        {
            [DataMember(Name="imdb")] public string Imdb { get; set; }
            [DataMember(Name="tmdb")] public int? Tmdb { get; set; }
            [DataMember(Name="tvdb")] public int? Tvdb { get; set; }
        }
        private sealed class CacheEntry { public DiscoverySeriesResponse Response { get; set; } public DateTime ExpiresUtc { get; set; } }
        private sealed class CachedListMetadata { public MDBListSeriesListConfig List { get; set; } public DateTime ExpiresUtc { get; set; } }
    }

    [DataContract]
    internal sealed class MDBListSeriesListConfig
    {
        [DataMember(Name="id")] public int Id { get; set; }
        [DataMember(Name="user_name")] public string UserName { get; set; }
        [DataMember(Name="name")] public string Name { get; set; }
        [DataMember(Name="slug")] public string Slug { get; set; }
        [DataMember(Name="mediatype")] public string MediaType { get; set; }
        [DataMember(Name="items")] public int ItemCount { get; set; }
        [IgnoreDataMember] public string Username { get; set; }
        [IgnoreDataMember] public string CanonicalUrl { get; set; }
        [IgnoreDataMember] public bool IsOfficial { get; set; }
        [IgnoreDataMember] public string OfficialSlug { get; set; }
        [IgnoreDataMember] public string FolderKey => IsOfficial ? "official~show~" + (OfficialSlug ?? Slug) : "show~" + Username + "~" + Slug;
    }
}
