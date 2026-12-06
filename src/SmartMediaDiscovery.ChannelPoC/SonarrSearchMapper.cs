using System;
using System.Linq;
using System.Globalization;

namespace SmartMediaDiscovery.ChannelPoC
{
    internal static class SonarrSearchMapper
    {
        public static DiscoverySeries ToDiscoverySeries(SonarrSeriesLookup lookup)
        {
            if (lookup == null || string.IsNullOrWhiteSpace(lookup.Title)) return null;
            var images = lookup.Images ?? new System.Collections.Generic.List<SonarrImage>();
            var poster = images.FirstOrDefault(x => x != null && string.Equals(x.CoverType, "poster", StringComparison.OrdinalIgnoreCase))
                ?? images.FirstOrDefault(x => x != null && (!string.IsNullOrWhiteSpace(x.RemoteUrl) || !string.IsNullOrWhiteSpace(x.Url)));
            var imageUrl = poster == null ? null : (!string.IsNullOrWhiteSpace(poster.RemoteUrl) ? poster.RemoteUrl : poster.Url);
            var identity = lookup.TvdbId > 0 ? "tvdb-" + lookup.TvdbId.ToString(CultureInfo.InvariantCulture)
                : lookup.TmdbId > 0 ? "tmdb-" + lookup.TmdbId.ToString(CultureInfo.InvariantCulture)
                : !string.IsNullOrWhiteSpace(lookup.ImdbId) ? "imdb-" + lookup.ImdbId.Trim()
                : "title-" + Uri.EscapeDataString((lookup.Title + "-" + lookup.Year.ToString(CultureInfo.InvariantCulture)).ToLowerInvariant());
            return new DiscoverySeries
            {
                Title = lookup.Title.Trim(),
                OriginalTitle = lookup.Title.Trim(),
                Year = lookup.Year > 0 ? (int?)lookup.Year : null,
                Overview = lookup.Overview,
                ImageUrl = imageUrl,
                SourceId = "sonarr-lookup-" + identity,
                Ids = new DiscoverySeriesIds
                {
                    Tvdb = lookup.TvdbId > 0 ? (int?)lookup.TvdbId : null,
                    Tmdb = lookup.TmdbId > 0 ? (int?)lookup.TmdbId : null,
                    Imdb = lookup.ImdbId
                }
            };
        }
    }
}
