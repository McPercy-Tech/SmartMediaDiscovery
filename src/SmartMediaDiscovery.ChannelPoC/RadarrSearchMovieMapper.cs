using System;
using System.Linq;

namespace SmartMediaDiscovery.ChannelPoC
{
    internal static class RadarrSearchMovieMapper
    {
        public static string GetPosterUrl(RadarrMovieLookup lookup)
        {
            if (lookup == null) return null;
            if (!string.IsNullOrWhiteSpace(lookup.RemotePoster)) return lookup.RemotePoster;
            var images = lookup.Images ?? new System.Collections.Generic.List<RadarrLookupImage>();
            var poster = images.FirstOrDefault(x => x != null && string.Equals(x.CoverType, "poster", StringComparison.OrdinalIgnoreCase))
                ?? images.FirstOrDefault(x => x != null && (!string.IsNullOrWhiteSpace(x.RemoteUrl) || !string.IsNullOrWhiteSpace(x.Url)));
            if (poster == null) return null;
            return !string.IsNullOrWhiteSpace(poster.RemoteUrl) ? poster.RemoteUrl : poster.Url;
        }

        public static DiscoveryMovie ToDiscoveryMovie(RadarrMovieLookup lookup)
        {
            if (lookup == null) return null;
            return new DiscoveryMovie
            {
                Title = lookup.Title,
                OriginalTitle = string.IsNullOrWhiteSpace(lookup.OriginalTitle) ? lookup.Title : lookup.OriginalTitle,
                Year = lookup.Year > 0 ? (int?)lookup.Year : null,
                Overview = lookup.Overview,
                ImageUrl = GetPosterUrl(lookup),
                SourceId = "radarr-lookup-" + (lookup.TmdbId > 0 ? "tmdb-" + lookup.TmdbId.ToString(System.Globalization.CultureInfo.InvariantCulture) : "imdb-" + (lookup.ImdbId ?? Guid.NewGuid().ToString("N"))),
                SourceName = "Radarr-Suche",
                Ids = new DiscoveryMovieIds
                {
                    Tmdb = lookup.TmdbId > 0 ? (int?)lookup.TmdbId : null,
                    Imdb = lookup.ImdbId,
                    Trakt = 0
                }
            };
        }
    }
}
