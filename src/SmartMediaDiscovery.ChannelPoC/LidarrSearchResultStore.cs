using System;
using System.Collections.Generic;
using System.Linq;

namespace SmartMediaDiscovery.ChannelPoC
{
    internal static class LidarrSearchResultStore
    {
        private static readonly object Sync = new object();
        private static LidarrSearchSnapshot _latestSnapshot;

        public static LidarrSearchSnapshot Store(string term, IList<LidarrArtistLookup> results)
        {
            var snapshot = new LidarrSearchSnapshot
            {
                SearchId = Guid.NewGuid().ToString("N"),
                Term = (term ?? string.Empty).Trim(),
                Results = (results ?? new List<LidarrArtistLookup>()).Where(x => x != null).Take(50).ToList(),
                CreatedUtc = DateTime.UtcNow
            };
            lock (Sync) _latestSnapshot = snapshot;
            RadarrSearchResultStore.AdvanceDataVersion();
            return snapshot;
        }

        public static LidarrSearchSnapshot GetLatest()
        {
            lock (Sync) return _latestSnapshot;
        }
    }

    internal sealed class LidarrSearchSnapshot
    {
        public string SearchId { get; set; }
        public string Term { get; set; }
        public List<LidarrArtistLookup> Results { get; set; }
        public DateTime CreatedUtc { get; set; }
    }
}
