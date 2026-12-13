using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Threading;

namespace SmartMediaDiscovery.ChannelPoC
{
    internal static class TraktClient
    {
        private const string ApiBaseUrl = "https://api.trakt.tv";
        private static readonly object CacheLock = new object();
        private static readonly Dictionary<string, CacheEntry> PageCache =
            new Dictionary<string, CacheEntry>(StringComparer.Ordinal);
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(30);

        public static DiscoveryResponse GetDiscoverPage(
            string clientId, string categoryId, int page, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(clientId))
            {
                throw new InvalidOperationException("Trakt Client ID fehlt.");
            }

            var endpoint = GetEndpoint(categoryId);
            var cacheKey = endpoint + "|" + page.ToString(CultureInfo.InvariantCulture);
            lock (CacheLock)
            {
                CacheEntry cached;
                if (PageCache.TryGetValue(cacheKey, out cached) && cached.ExpiresUtc > DateTime.UtcNow)
                {
                    return cached.Response;
                }
            }

            var url = ApiBaseUrl + endpoint +
                      "?page=" + page.ToString(CultureInfo.InvariantCulture) +
                      "&limit=20&extended=full";
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = "GET";
            request.Accept = "application/json";
            request.UserAgent = "SmartMediaDiscovery/7 (Emby Server plugin)";
            request.Headers["trakt-api-version"] = "2";
            request.Headers["trakt-api-key"] = clientId.Trim();
            request.Timeout = 15000;
            request.ReadWriteTimeout = 15000;
            request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;

            using (cancellationToken.Register(() => request.Abort()))
            using (var response = (HttpWebResponse)request.GetResponse())
            using (var stream = response.GetResponseStream())
            {
                if (stream == null)
                {
                    throw new InvalidOperationException("Trakt hat eine leere Antwort geliefert.");
                }

                var serializer = new DataContractJsonSerializer(typeof(List<DiscoveryMovieResult>));
                var rawResults = serializer.ReadObject(stream) as List<DiscoveryMovieResult>;
                var movies = new List<DiscoveryMovie>();
                if (rawResults != null)
                {
                    foreach (var result in rawResults)
                    {
                        if (result == null) continue;
                        var movie = result.Movie ?? result.ToMovie();
                        if (movie != null && !string.IsNullOrWhiteSpace(movie.Title))
                        {
                            movies.Add(movie);
                        }
                    }
                }

                int totalResults;
                if (!int.TryParse(response.GetResponseHeader("X-Pagination-Item-Count"), out totalResults))
                {
                    totalResults = string.Equals(categoryId, SmartMediaDiscoveryChannel.CategoryBoxOffice, StringComparison.Ordinal)
                        ? movies.Count
                        : (movies.Count == 0 ? 0 : page * 20);
                }

                var discoverResponse = new DiscoveryResponse
                {
                    Results = movies,
                    TotalResults = totalResults
                };

                lock (CacheLock)
                {
                    PageCache[cacheKey] = new CacheEntry
                    {
                        Response = discoverResponse,
                        ExpiresUtc = DateTime.UtcNow.Add(CacheDuration)
                    };
                }

                return discoverResponse;
            }
        }

        private static string GetEndpoint(string categoryId)
        {
            switch (categoryId)
            {
                case SmartMediaDiscoveryChannel.CategoryTrending:
                    return "/movies/trending";
                case SmartMediaDiscoveryChannel.CategoryAnticipated:
                    return "/movies/anticipated";
                case SmartMediaDiscoveryChannel.CategoryBoxOffice:
                    return "/movies/boxoffice";
                default:
                    return "/movies/popular";
            }
        }

        private sealed class CacheEntry
        {
            public DiscoveryResponse Response { get; set; }
            public DateTime ExpiresUtc { get; set; }
        }
    }

    [DataContract]
    internal sealed class DiscoveryResponse
    {
        [DataMember]
        public List<DiscoveryMovie> Results { get; set; }

        [DataMember]
        public int TotalResults { get; set; }

        [DataMember]
        public bool IsStale { get; set; }

        [DataMember]
        public bool UsedBundledFallback { get; set; }

        [DataMember]
        public bool UsedFallbackQuery { get; set; }

        [IgnoreDataMember]
        public bool UsedAlternateEndpoint { get; set; }

        [DataMember]
        public int SkippedUnnamedTitles { get; set;}

        // Runtime-only response details for complete MDBList list aggregation.
        [IgnoreDataMember]
        public bool? ApiHasMore { get; set; }

        [IgnoreDataMember]
        public int FetchedItemCount { get; set; }

        [IgnoreDataMember]
        public int ApiPages { get; set; }

        // Runtime-only diagnostics for optional MDBList artwork extraction.
        [IgnoreDataMember]
        public string PosterExtractionDiagnostic { get; set; }
    }

    [DataContract]
    internal sealed class DiscoveryMovieResult
    {
        [DataMember(Name = "movie")]
        public DiscoveryMovie Movie { get; set; }

        [DataMember(Name = "title")]
        public string Title { get; set; }

        [DataMember(Name = "year")]
        public int? Year { get; set; }

        [DataMember(Name = "overview")]
        public string Overview { get; set; }

        [DataMember(Name = "released")]
        public string Released { get; set; }

        [DataMember(Name = "rating")]
        public double Rating { get; set; }

        [DataMember(Name = "votes")]
        public int Votes { get; set; }

        [DataMember(Name = "ids")]
        public DiscoveryMovieIds Ids { get; set; }

        public DiscoveryMovie ToMovie()
        {
            return new DiscoveryMovie
            {
                Title = Title,
                Year = Year,
                Overview = Overview,
                Released = Released,
                Rating = Rating,
                Votes = Votes,
                Ids = Ids
            };
        }
    }

    [DataContract]
    internal sealed class DiscoveryMovie
    {
        [DataMember(Name = "title")]
        public string Title { get; set; }

        // For Wikidata, this carries the English/original label when available.
        [DataMember]
        public string OriginalTitle { get; set; }

        [DataMember(Name = "year")]
        public int? Year { get; set; }

        [DataMember(Name = "overview")]
        public string Overview { get; set; }

        [DataMember(Name = "released")]
        public string Released { get; set; }

        [DataMember(Name = "rating")]
        public double Rating { get; set; }

        [DataMember(Name = "votes")]
        public int Votes { get; set; }

        [DataMember(Name = "ids")]
        public DiscoveryMovieIds Ids { get; set; }

        // Shared metadata fields used by non-Trakt discovery sources and disk cache.
        [DataMember]
        public string SourceId { get; set; }

        [DataMember]
        public string ImageUrl { get; set; }

        [DataMember]
        public string SourceName { get; set; }

        [DataMember]
        public int? SourceRank { get; set; }
    }

    [DataContract]
    internal sealed class DiscoveryMovieIds
    {
        [DataMember(Name = "trakt")]
        public int Trakt { get; set; }

        [DataMember(Name = "imdb")]
        public string Imdb { get; set; }

        [DataMember(Name = "tmdb")]
        public int? Tmdb { get; set; }
    }
}
