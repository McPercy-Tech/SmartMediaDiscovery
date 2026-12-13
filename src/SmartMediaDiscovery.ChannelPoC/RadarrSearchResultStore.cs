using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SmartMediaDiscovery.ChannelPoC
{
    /// <summary>Holds only the latest Radarr lookup result set in memory.
    /// A new search replaces the previous result set and advances the channel data version.
    /// No Radarr library changes are made here.</summary>
    internal static class RadarrSearchResultStore
    {
        private static readonly object Sync = new object();
        private static RadarrSearchSnapshot _latestSnapshot;
        // 66 invalidates Emby's cached channel navigation for the 4.0.2 notification root.
        // 67 invalidates RC1 help items that were previously cached as Video/Movie.
        // 68 adds the isolated Movies + Series MDBList channel entry and mixed-list routes.
        // 69 fixes the mixed MDBList JSON array parsing and invalidates empty FIX1 results.
        // 70 refreshes discovery artwork after the Radarr-orange / Sonarr-green palette change.
        // 71 adds the Music/Lidarr root, Lidarr-Suche cards and Musik help entry.
        // 72 changes Lidarr artists from empty MusicArtist folders to standalone Photo detail cards
        //    and invalidates the old yellow banner palette in favor of green Lidarr / sky-blue Sonarr.
        // 73 supplies neutral artwork when any SMD discovery or notification item has no poster,
        //    and invalidates images so the platform palette is consistent across lists and notices.
        // 74 adds the About-SMD root artwork, a square Photo fallback, and image-pipeline diagnostics.
        // 75 assigns real channel ImageUrls from the SMD embedded-artwork HTTP endpoint.
        // 76 installs the approved SMD 6.0.6 navigation artwork, removes fixed MDBList
        //    images from individual list folders, and refreshes the navigation cache.
        // 77 refreshed the 6.0.7 typography-aligned About/Help artwork and notification tiles.
        // 78 uses new item IDs for revised fixed artwork so Emby cannot retain the previous Primary images.
        // 79 refreshes the Lidarr help entry with the technical note about Emby channel item types.
        // 80 refreshes the corrected Lidarr help wording and first navigation artwork revision.
        // 81 refreshes the standardized SMART MEDIA DISCOVERY headers on Notifications and About.
        // 82 refreshes the first full MDBList pagination implementation.
        // 83 refreshes mixed-list null handling and title-filtered Wikidata discovery pages.
        // 84 fixes discovery category error navigation, reuses existing Emby posters and
        //    handles duplicate stable identities inside and across MDBList API pages.
        // 85 accepts only dedicated Wikidata film posters (P3383), rejects generic stills
        //    and re-evaluates the Emby Primary fallback for category items.
        // 86 re-imports Wikidata discovery movies so Emby can populate metadata through its provider pipeline.
        // 87 re-imports Wikidata items with a status-only transparent Primary canvas when no poster exists.
        private static int _dataVersion = 87;

        public static string DataVersion
        {
            get
            {
                lock (Sync) return _dataVersion.ToString(CultureInfo.InvariantCulture);
            }
        }

        public static void AdvanceDataVersion()
        {
            lock (Sync) { unchecked { _dataVersion++; } }
        }

        public static RadarrSearchSnapshot Store(string term, IList<RadarrMovieLookup> results)
        {
            var snapshot = new RadarrSearchSnapshot
            {
                SearchId = Guid.NewGuid().ToString("N"),
                Term = (term ?? string.Empty).Trim(),
                Results = (results ?? new List<RadarrMovieLookup>()).Where(x => x != null).ToList(),
                CreatedUtc = DateTime.UtcNow
            };

            lock (Sync)
            {
                // Replace, do not retain historical result folders/snapshots.
                _latestSnapshot = snapshot;
                unchecked { _dataVersion++; }
            }

            return snapshot;
        }

        public static RadarrSearchSnapshot GetLatest()
        {
            lock (Sync) return _latestSnapshot;
        }
    }

    internal sealed class RadarrSearchSnapshot
    {
        public string SearchId { get; set; }
        public string Term { get; set; }
        public List<RadarrMovieLookup> Results { get; set; }
        public DateTime CreatedUtc { get; set; }
    }
}
