using System.Collections.Generic;
using System.Runtime.Serialization;

namespace SmartMediaDiscovery.ChannelPoC
{
    [DataContract]
    internal sealed class DiscoverySeriesResponse
    {
        [DataMember] public List<DiscoverySeries> Results { get; set; }
        [DataMember] public int TotalResults { get; set; }
        [IgnoreDataMember] public bool? ApiHasMore { get; set; }
        [IgnoreDataMember] public int FetchedItemCount { get; set; }
        [IgnoreDataMember] public int ApiPages { get; set; }
        [IgnoreDataMember] public string PosterExtractionDiagnostic { get; set; }
    }

    [DataContract]
    internal sealed class DiscoverySeries
    {
        [DataMember(Name = "title")] public string Title { get; set; }
        [DataMember(Name = "originalTitle")] public string OriginalTitle { get; set; }
        [DataMember(Name = "year")] public int? Year { get; set; }
        [DataMember(Name = "overview")] public string Overview { get; set; }
        [DataMember(Name = "firstAired")] public string FirstAired { get; set; }
        [DataMember(Name = "rating")] public double Rating { get; set; }
        [DataMember(Name = "ids")] public DiscoverySeriesIds Ids { get; set; }
        [DataMember] public string SourceId { get; set; }
        [DataMember] public string ImageUrl { get; set; }
    }

    [DataContract]
    internal sealed class DiscoverySeriesIds
    {
        [DataMember(Name = "imdb")] public string Imdb { get; set; }
        [DataMember(Name = "tmdb")] public int? Tmdb { get; set; }
        [DataMember(Name = "tvdb")] public int? Tvdb { get; set; }
    }
}
