using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Threading;
using System.Xml;
using System.Xml.Linq;

namespace SmartMediaDiscovery.ChannelPoC
{
    /// <summary>
    /// Reads one MDBList URL through its unified endpoint. It only translates the API
    /// response into the existing DiscoveryMovie / DiscoverySeries models; matching,
    /// presence badges and favorite hand-off remain in the established SMD code paths.
    /// </summary>
    internal static class MDBListMixedClient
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
                if (string.IsNullOrWhiteSpace(line)) continue;
                MDBListListConfig parsed;
                string error;
                if (!TryParseListUrl(line.Trim(), out parsed, out error))
                    throw new InvalidOperationException("Ungültige MDBList-URL für Filme + Serien '" + line.Trim() + "': " + error);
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
                if (TryParseListUrl(line.Trim(), out parsed, out error) &&
                    !result.Any(x => string.Equals(x.CanonicalUrl, parsed.CanonicalUrl, StringComparison.OrdinalIgnoreCase)))
                    result.Add(parsed);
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
                var slug = Uri.UnescapeDataString(parts[3]);
                string mediaType;
                if (string.Equals(mediaPath, "movies", StringComparison.OrdinalIgnoreCase)) mediaType = "movie";
                else if (string.Equals(mediaPath, "shows", StringComparison.OrdinalIgnoreCase)) mediaType = "show";
                else
                {
                    error = "Offizielle MDBList-Listen müssen den Pfad ‚movies‘ oder ‚shows‘ verwenden.";
                    return false;
                }
                if (string.IsNullOrWhiteSpace(slug) || slug.Contains("/") || slug.Contains(".."))
                {
                    error = "Die offizielle MDBList-Listen-URL enthält ungültige Pfadbestandteile.";
                    return false;
                }
                list = new MDBListListConfig
                {
                    Username = "official", UserName = "MDBList Official", Slug = slug,
                    OfficialSlug = slug, OfficialMediaType = mediaType, IsOfficial = true,
                    MediaType = mediaType,
                    CanonicalUrl = "https://mdblist.com/lists/official/" + mediaPath.ToLowerInvariant() + "/" + Uri.EscapeDataString(slug)
                };
                return true;
            }

            if (parts.Length != 3 || !string.Equals(parts[0], "lists", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(parts[1]) || string.IsNullOrWhiteSpace(parts[2]))
            {
                error = "Erwartet wird eine Benutzerliste im Format https://mdblist.com/lists/benutzer/listenname oder eine offizielle Liste unter /lists/official/movies/... beziehungsweise /lists/official/shows/....";
                return false;
            }
            var username = Uri.UnescapeDataString(parts[1]);
            var slugName = Uri.UnescapeDataString(parts[2]);
            if (username.Contains("/") || slugName.Contains("/") || username.Contains("..") || slugName.Contains(".."))
            {
                error = "Die Listen-URL enthält ungültige Pfadbestandteile.";
                return false;
            }
            list = new MDBListListConfig
            {
                Username = username, Slug = slugName, MediaType = "mixed",
                CanonicalUrl = "https://mdblist.com/lists/" + Uri.EscapeDataString(username) + "/" + Uri.EscapeDataString(slugName)
            };
            return true;
        }

        public static MDBListListConfig GetListMetadata(MDBListListConfig requested, string apiKey, CancellationToken cancellationToken)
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

            var metadataUrl = requested.IsOfficial
                ? ApiBaseUrl + "/lists/official/" + Uri.EscapeDataString(requested.OfficialSlug ?? requested.Slug) + "?apikey=" + Uri.EscapeDataString(apiKey ?? string.Empty)
                : ApiBaseUrl + "/lists/" + Uri.EscapeDataString(requested.Username) + "/" + Uri.EscapeDataString(requested.Slug) + "?apikey=" + Uri.EscapeDataString(apiKey ?? string.Empty);
            var metadata = ReadListMetadata(metadataUrl, cancellationToken);
            if (metadata.Count == 0)
                throw new InvalidOperationException("MDBList hat zu dieser URL keine Liste gefunden.");

            var selected = metadata.FirstOrDefault(x => x != null);
            requested.Name = selected == null || string.IsNullOrWhiteSpace(selected.Name)
                ? requested.Slug.Replace('-', ' ')
                : selected.Name;
            if (!requested.IsOfficial && selected != null && !string.IsNullOrWhiteSpace(selected.UserName))
                requested.UserName = selected.UserName;
            requested.Id = selected == null ? 0 : selected.Id;
            requested.ItemCount = metadata.Where(x => x != null).Sum(x => Math.Max(0, x.ItemCount));
            if (requested.IsOfficial && string.IsNullOrWhiteSpace(requested.UserName))
                requested.UserName = "MDBList Official";
            requested.MediaType = requested.IsOfficial ? requested.OfficialMediaType : "mixed";

            lock (CacheLock)
                MetadataCache[key] = new CachedListMetadata { List = Clone(requested), ExpiresUtc = DateTime.UtcNow.Add(CacheDuration) };
            return requested;
        }

        private static List<MixedListMetadata> ReadListMetadata(string url, CancellationToken token)
        {
            var bytes = ReadBytes(url, token, 15000);
            var first = bytes.FirstOrDefault(value => !char.IsWhiteSpace((char)value));
            using (var stream = new MemoryStream(bytes, false))
            {
                if (first == (byte)'[')
                {
                    var serializer = new DataContractJsonSerializer(typeof(List<MixedListMetadata>));
                    return (serializer.ReadObject(stream) as List<MixedListMetadata>) ?? new List<MixedListMetadata>();
                }
                if (first == (byte)'{')
                {
                    var serializer = new DataContractJsonSerializer(typeof(MixedListMetadata));
                    var record = serializer.ReadObject(stream) as MixedListMetadata;
                    return record == null ? new List<MixedListMetadata>() : new List<MixedListMetadata> { record };
                }
            }
            throw new InvalidOperationException("MDBList hat ein unbekanntes Listen-Metadatenformat geliefert.");
        }

        public static MixedMDBListResponse GetItems(MDBListListConfig list, string apiKey, int offset, CancellationToken cancellationToken)
        {
            if (list == null) throw new ArgumentNullException(nameof(list));
            if (string.IsNullOrWhiteSpace(list.Name)) GetListMetadata(list, apiKey, cancellationToken);
            offset = Math.Max(0, offset);
            var cacheKey = (list.CanonicalUrl ?? (list.Username + "/" + list.Slug)) + "|" + (apiKey ?? string.Empty) + "/unified-array/poster-only-page1000-v2/" + offset.ToString(CultureInfo.InvariantCulture);
            CacheEntry cached;
            lock (CacheLock)
            {
                if (PageCache.TryGetValue(cacheKey, out cached) && cached.ExpiresUtc > DateTime.UtcNow)
                    return cached.Response;
            }

            var itemsPath = list.IsOfficial
                ? "/lists/official/" + Uri.EscapeDataString(list.OfficialSlug ?? list.Slug) + "/items"
                : "/lists/" + Uri.EscapeDataString(list.Username) + "/" + Uri.EscapeDataString(list.Slug) + "/items";
            var url = ApiBaseUrl + itemsPath +
                "?apikey=" + Uri.EscapeDataString(apiKey ?? string.Empty) +
                "&limit=" + PageSize.ToString(CultureInfo.InvariantCulture) +
                "&offset=" + offset.ToString(CultureInfo.InvariantCulture) +
                "&unified=true&append_to_response=poster" +
                (list.IsOfficial ? "&mediatype=" + Uri.EscapeDataString(list.OfficialMediaType ?? "movie") : string.Empty);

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
                if (stream == null) throw new InvalidOperationException("MDBList hat eine leere Antwort für die gemischte Liste geliefert.");
                byte[] bytes;
                using (var buffer = new MemoryStream()) { stream.CopyTo(buffer); bytes = buffer.ToArray(); }

                var firstContentByte = bytes.FirstOrDefault(value => !char.IsWhiteSpace((char)value));
                var responseFormat = "Objekt";
                MixedItemsEnvelope envelope = null;
                List<MixedRawItem> directItems = null;
                if (firstContentByte == (byte)'[')
                {
                    // The current unified list-items endpoint returns the media entries
                    // directly as a JSON array. It does NOT wrap them in { movies, shows }.
                    using (var json = new MemoryStream(bytes, false))
                        directItems = new DataContractJsonSerializer(typeof(List<MixedRawItem>)).ReadObject(json) as List<MixedRawItem>;
                    directItems = directItems ?? new List<MixedRawItem>();
                    responseFormat = "Direktes Array";
                }
                else if (firstContentByte == (byte)'{')
                {
                    using (var json = new MemoryStream(bytes, false))
                        envelope = new DataContractJsonSerializer(typeof(MixedItemsEnvelope)).ReadObject(json) as MixedItemsEnvelope;
                    if (envelope == null) throw new InvalidOperationException("MDBList hat eine ungültige Objektantwort für die gemischte Liste geliefert.");
                    responseFormat = "Objekt/Envelope";
                }
                else
                {
                    throw new InvalidOperationException("MDBList hat ein unbekanntes Antwortformat für die gemischte Liste geliefert.");
                }

                string posterDiagnostic;
                var posters = ExtractPosterUrls(bytes, out posterDiagnostic);
                int fetchedItemCount;
                if (directItems != null)
                    fetchedItemCount = directItems.Count;
                else if (envelope.Movies != null || envelope.Shows != null)
                    fetchedItemCount = (envelope.Movies == null ? 0 : envelope.Movies.Count) +
                        (envelope.Shows == null ? 0 : envelope.Shows.Count);
                else
                    fetchedItemCount = (envelope.Items ?? envelope.Results ?? new List<MixedRawItem>()).Count;

                var entries = new List<MixedMDBListEntry>();
                var sequence = 0;
                if (directItems != null)
                {
                    foreach (var raw in directItems)
                        AddEntry(entries, raw, raw == null ? null : raw.MediaType, posters, sequence++, list);
                }
                else if (envelope.Movies != null || envelope.Shows != null)
                {
                    foreach (var raw in envelope.Movies ?? new List<MixedRawItem>())
                        AddEntry(entries, raw, "movie", posters, sequence++, list);
                    foreach (var raw in envelope.Shows ?? new List<MixedRawItem>())
                        AddEntry(entries, raw, "show", posters, sequence++, list);
                }
                else
                {
                    var generic = envelope.Items ?? envelope.Results ?? new List<MixedRawItem>();
                    foreach (var raw in generic)
                        AddEntry(entries, raw, raw == null ? null : raw.MediaType, posters, sequence++, list);
                }

                // Unified endpoint entries carry mediatype and rank individually.
                // Sorting by rank preserves the source list order across both media types.
                entries = entries.OrderBy(x => x.Rank > 0 ? x.Rank : int.MaxValue)
                    .ThenBy(x => x.Sequence).ToList();

                int total;
                if (!int.TryParse(response.GetResponseHeader("X-Matched-Items"), out total) &&
                    !int.TryParse(response.GetResponseHeader("X-Total-Items"), out total))
                    total = Math.Max(offset + entries.Count, list.ItemCount);
                if (total < offset + entries.Count) total = offset + entries.Count;

                var result = new MixedMDBListResponse
                {
                    Results = entries,
                    TotalResults = total,
                    ApiHasMore = MDBListPagination.ReadHasMoreHeader(response),
                    FetchedItemCount = fetchedItemCount,
                    PosterExtractionDiagnostic = "Antwortformat=" + responseFormat + " | MDBList-Descriptions=ignored; Emby providers own Overview | " + posterDiagnostic
                };
                lock (CacheLock)
                    PageCache[cacheKey] = new CacheEntry { Response = result, ExpiresUtc = DateTime.UtcNow.Add(CacheDuration) };
                return result;
            }
        }

        public static MixedMDBListResponse GetAllItems(MDBListListConfig list, string apiKey, CancellationToken cancellationToken)
        {
            var aggregate = MDBListPagination.FetchAll(
                list == null ? "unbekannte gemischte Liste" : (list.Name ?? list.Slug),
                cancellationToken,
                offset =>
                {
                    var page = GetItems(list, apiKey, offset, cancellationToken);
                    return new MDBListPage<MixedMDBListEntry>
                    {
                        Items = page.Results,
                        FetchedItemCount = page.FetchedItemCount,
                        HasMore = page.ApiHasMore,
                        Diagnostic = page.PosterExtractionDiagnostic
                    };
                },
                entry => entry.Movie != null
                    ? "movie|" + (!string.IsNullOrWhiteSpace(entry.Movie.SourceId)
                        ? entry.Movie.SourceId.Trim()
                        : (entry.Movie.Title ?? string.Empty).Trim().ToLowerInvariant() + "|" +
                          entry.Movie.Year.GetValueOrDefault().ToString(CultureInfo.InvariantCulture))
                    : "series|" + (!string.IsNullOrWhiteSpace(entry.Series.SourceId)
                        ? entry.Series.SourceId.Trim()
                        : (entry.Series.Title ?? string.Empty).Trim().ToLowerInvariant() + "|" +
                          entry.Series.Year.GetValueOrDefault().ToString(CultureInfo.InvariantCulture)));

            return new MixedMDBListResponse
            {
                Results = aggregate.Items,
                TotalResults = aggregate.Items.Count,
                FetchedItemCount = aggregate.Items.Count,
                ApiPages = aggregate.ApiPages,
                PosterExtractionDiagnostic = "Vollstaendige MDBList-Mischliste | API-Seiten=" +
                    aggregate.ApiPages.ToString(CultureInfo.InvariantCulture) + " | " + aggregate.PageDiagnostics
            };
        }

        private static string BuildFallbackSourceId(int? mdblistId, string title, int? releaseYear, int? year)
        {
            if (mdblistId.HasValue && mdblistId.Value > 0)
                return "mdblist-" + mdblistId.Value.ToString(CultureInfo.InvariantCulture);

            var resolvedYear = releaseYear.GetValueOrDefault() > 0
                ? releaseYear.GetValueOrDefault()
                : year.GetValueOrDefault();
            return "title-" + (title ?? string.Empty).Trim().ToLowerInvariant() + "|" +
                resolvedYear.ToString(CultureInfo.InvariantCulture);
        }

        private static void AddEntry(List<MixedMDBListEntry> target, MixedRawItem raw, string fallbackMediaType,
            Dictionary<int, string> posters, int sequence, MDBListListConfig list)
        {
            if (raw == null || string.IsNullOrWhiteSpace(raw.Title)) return;
            var mediaType = string.IsNullOrWhiteSpace(raw.MediaType) ? fallbackMediaType : raw.MediaType;
            var mdblistId = raw.Id.GetValueOrDefault();
            var rank = raw.Rank.GetValueOrDefault();
            var releaseYear = raw.ReleaseYear.GetValueOrDefault();
            var listedYear = raw.Year.GetValueOrDefault();
            var year = releaseYear > 0 ? releaseYear : listedYear;
            string poster = null;
            if (posters != null && mdblistId > 0) posters.TryGetValue(mdblistId, out poster);

            if (IsMovie(mediaType))
            {
                var imdb = raw.Ids == null ? raw.ImdbId : raw.Ids.Imdb;
                var tmdb = raw.Ids == null ? (int?)null : raw.Ids.Tmdb;
                if (string.IsNullOrWhiteSpace(imdb)) imdb = raw.ImdbId;
                if (!tmdb.HasValue || tmdb.Value <= 0) tmdb = raw.TmdbId;
                if (string.IsNullOrWhiteSpace(poster) && tmdb.HasValue && tmdb.Value > 0 && posters != null)
                    posters.TryGetValue(tmdb.Value, out poster);
                var movie = new DiscoveryMovie
                {
                    Title = raw.Title.Trim(),
                    Year = year > 0 ? (int?)year : null,
                    ImageUrl = poster,
                    Ids = new DiscoveryMovieIds { Imdb = imdb, Tmdb = tmdb, Trakt = 0 },
                    SourceId = tmdb.HasValue && tmdb.Value > 0 ? "tmdb-" + tmdb.Value.ToString(CultureInfo.InvariantCulture) :
                        (!string.IsNullOrWhiteSpace(imdb) ? "imdb-" + imdb : BuildFallbackSourceId(raw.Id, raw.Title, raw.ReleaseYear, raw.Year)),
                    SourceName = "MDBList: " + (list.Name ?? list.Slug)
                };
                target.Add(new MixedMDBListEntry { Rank = rank, Sequence = sequence, Movie = movie });
                return;
            }

            if (IsShow(mediaType))
            {
                var imdb = raw.Ids == null ? raw.ImdbId : raw.Ids.Imdb;
                var tmdb = raw.Ids == null ? (int?)null : raw.Ids.Tmdb;
                var tvdb = raw.Ids == null ? (int?)null : raw.Ids.Tvdb;
                if (string.IsNullOrWhiteSpace(imdb)) imdb = raw.ImdbId;
                if (!tmdb.HasValue || tmdb.Value <= 0) tmdb = raw.TmdbId;
                if (!tvdb.HasValue || tvdb.Value <= 0) tvdb = raw.TvdbId;
                if (string.IsNullOrWhiteSpace(poster) && tmdb.HasValue && tmdb.Value > 0 && posters != null)
                    posters.TryGetValue(tmdb.Value, out poster);
                var series = new DiscoverySeries
                {
                    Title = raw.Title.Trim(),
                    Year = year > 0 ? (int?)year : null,
                    FirstAired = string.IsNullOrWhiteSpace(raw.FirstAirDate) ? raw.ReleaseDate : raw.FirstAirDate,
                    ImageUrl = poster,
                    Ids = new DiscoverySeriesIds { Imdb = imdb, Tmdb = tmdb, Tvdb = tvdb },
                    SourceId = tvdb.HasValue && tvdb.Value > 0 ? "tvdb-" + tvdb.Value.ToString(CultureInfo.InvariantCulture) :
                        (tmdb.HasValue && tmdb.Value > 0 ? "tmdb-" + tmdb.Value.ToString(CultureInfo.InvariantCulture) :
                        (!string.IsNullOrWhiteSpace(imdb) ? "imdb-" + imdb : BuildFallbackSourceId(raw.Id, raw.Title, raw.ReleaseYear, raw.Year)))
                };
                target.Add(new MixedMDBListEntry { Rank = rank, Sequence = sequence, Series = series });
                return;
            }

            // Do not guess a media type from the title. An unknown API entry is skipped
            // and reported; the known movie/show entries in the same list remain usable.
        }

        private static bool IsMovie(string value)
        {
            return string.Equals(value, "movie", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(value, "movies", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsShow(string value)
        {
            return string.Equals(value, "show", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(value, "shows", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(value, "series", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(value, "tv", StringComparison.OrdinalIgnoreCase);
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
                    var itemNodes = new List<XElement>();
                    foreach (var arrayName in new[] { "movies", "shows", "items", "results" })
                    {
                        foreach (var mediaArray in document.Descendants().Where(x => string.Equals(x.Name.LocalName, arrayName, StringComparison.OrdinalIgnoreCase)))
                            itemNodes.AddRange(mediaArray.Elements());
                    }

                    // With unified=true MDBList currently returns a direct root array:
                    // [{ id, mediatype, title, ..., poster, rank }, ...]. In that format
                    // the entries are root children rather than children of a named array.
                    if (itemNodes.Count == 0 && document.Root != null)
                    {
                        itemNodes.AddRange(document.Root.Elements().Where(item =>
                            !string.IsNullOrWhiteSpace(ChildValue(item, "title")) &&
                            !string.IsNullOrWhiteSpace(ChildValue(item, "mediatype"))));
                    }

                    foreach (var item in itemNodes)
                    {
                        var idText = ChildValue(item, "id");
                        int id;
                        if (!int.TryParse(idText, NumberStyles.Integer, CultureInfo.InvariantCulture, out id) || id <= 0) continue;
                        var posterNode = item.Elements().FirstOrDefault(x => string.Equals(x.Name.LocalName, "poster", StringComparison.OrdinalIgnoreCase)) ??
                            item.Elements().FirstOrDefault(x => string.Equals(x.Name.LocalName, "poster_url", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(x.Name.LocalName, "poster_path", StringComparison.OrdinalIgnoreCase));
                        if (posterNode != null) posterFields++;
                        var poster = ExtractPosterCandidate(posterNode);
                        if (poster == null) continue;
                        result[id] = poster;
                        var idsNode = item.Elements().FirstOrDefault(x => string.Equals(x.Name.LocalName, "ids", StringComparison.OrdinalIgnoreCase));
                        int tmdb;
                        if (idsNode != null && int.TryParse(ChildValue(idsNode, "tmdb"), NumberStyles.Integer, CultureInfo.InvariantCulture, out tmdb) && tmdb > 0)
                            result[tmdb] = poster;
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

        private static string ChildValue(XElement parent, string name)
        {
            if (parent == null) return null;
            var node = parent.Elements().FirstOrDefault(x => string.Equals(x.Name.LocalName, name, StringComparison.OrdinalIgnoreCase));
            return node == null ? null : node.Value;
        }

        private static string NormalizePosterUrl(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            var candidate = value.Trim();
            if (candidate.StartsWith("//", StringComparison.Ordinal)) candidate = "https:" + candidate;
            else if (candidate.StartsWith("/", StringComparison.Ordinal))
                candidate = candidate.StartsWith("/t/p/", StringComparison.OrdinalIgnoreCase)
                    ? "https://image.tmdb.org" + candidate
                    : "https://image.tmdb.org/t/p/w500" + candidate;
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
            request.Method = "GET";
            request.Accept = "application/json";
            request.UserAgent = "SmartMediaDiscovery/7 (Emby Server plugin)";
            request.Timeout = timeoutMs;
            request.ReadWriteTimeout = timeoutMs;
            request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            using (token.Register(() => request.Abort()))
            using (var response = (HttpWebResponse)request.GetResponse())
            using (var stream = response.GetResponseStream())
            using (var buffer = new MemoryStream())
            {
                if (stream == null) throw new InvalidOperationException("MDBList hat eine leere Antwort geliefert.");
                stream.CopyTo(buffer);
                return buffer.ToArray();
            }
        }

        private static MDBListListConfig Clone(MDBListListConfig source)
        {
            return new MDBListListConfig
            {
                Id = source.Id, UserName = source.UserName, Name = source.Name, Slug = source.Slug,
                MediaType = source.MediaType, ItemCount = source.ItemCount, Username = source.Username,
                CanonicalUrl = source.CanonicalUrl, IsOfficial = source.IsOfficial,
                OfficialSlug = source.OfficialSlug, OfficialMediaType = source.OfficialMediaType
            };
        }

        private static void CopyMetadata(MDBListListConfig source, MDBListListConfig target)
        {
            target.Id = source.Id; target.UserName = source.UserName; target.Name = source.Name;
            target.Slug = source.Slug; target.MediaType = source.MediaType; target.ItemCount = source.ItemCount;
            target.Username = source.Username; target.IsOfficial = source.IsOfficial;
            target.OfficialSlug = source.OfficialSlug; target.OfficialMediaType = source.OfficialMediaType;
        }

        [DataContract]
        private sealed class MixedListMetadata
        {
            [DataMember(Name = "id")] public int Id { get; set; }
            [DataMember(Name = "user_name")] public string UserName { get; set; }
            [DataMember(Name = "name")] public string Name { get; set; }
            [DataMember(Name = "mediatype")] public string MediaType { get; set; }
            [DataMember(Name = "items")] public int ItemCount { get; set; }
        }

        [DataContract]
        private sealed class MixedItemsEnvelope
        {
            [DataMember(Name = "movies")] public List<MixedRawItem> Movies { get; set; }
            [DataMember(Name = "shows")] public List<MixedRawItem> Shows { get; set; }
            [DataMember(Name = "items")] public List<MixedRawItem> Items { get; set; }
            [DataMember(Name = "results")] public List<MixedRawItem> Results { get; set; }
        }

        [DataContract]
        private sealed class MixedRawItem
        {
            // MDBList can explicitly return null for identifiers, rank and year fields.
            // Nullable DTO fields keep one sparse list entry from aborting the whole list.
            [DataMember(Name = "id")] public int? Id { get; set; }
            [DataMember(Name = "rank")] public int? Rank { get; set; }
            [DataMember(Name = "title")] public string Title { get; set; }
            [DataMember(Name = "mediatype")] public string MediaType { get; set; }
            [DataMember(Name = "imdb_id")] public string ImdbId { get; set; }
            [DataMember(Name = "tmdb_id")] public int? TmdbId { get; set; }
            [DataMember(Name = "tvdb_id")] public int? TvdbId { get; set; }
            [DataMember(Name = "release_year")] public int? ReleaseYear { get; set; }
            [DataMember(Name = "year")] public int? Year { get; set; }
            [DataMember(Name = "overview")] public string Overview { get; set; }
            [DataMember(Name = "description")] public string Description { get; set; }
            [DataMember(Name = "first_air_date")] public string FirstAirDate { get; set; }
            [DataMember(Name = "release_date")] public string ReleaseDate { get; set; }
            [DataMember(Name = "ids")] public MixedRawIds Ids { get; set; }
        }

        [DataContract]
        private sealed class MixedRawIds
        {
            [DataMember(Name = "imdb")] public string Imdb { get; set; }
            [DataMember(Name = "tmdb")] public int? Tmdb { get; set; }
            [DataMember(Name = "tvdb")] public int? Tvdb { get; set; }
        }

        private sealed class CacheEntry
        {
            public MixedMDBListResponse Response { get; set; }
            public DateTime ExpiresUtc { get; set; }
        }

        private sealed class CachedListMetadata
        {
            public MDBListListConfig List { get; set; }
            public DateTime ExpiresUtc { get; set; }
        }
    }

    internal sealed class MixedMDBListResponse
    {
        public List<MixedMDBListEntry> Results { get; set; }
        public int TotalResults { get; set; }
        public bool? ApiHasMore { get; set; }
        public int FetchedItemCount { get; set; }
        public int ApiPages { get; set; }
        public string PosterExtractionDiagnostic { get; set; }
    }

    internal sealed class MixedMDBListEntry
    {
        public int Rank { get; set; }
        public int Sequence { get; set; }
        public DiscoveryMovie Movie { get; set; }
        public DiscoverySeries Series { get; set; }
    }
}
