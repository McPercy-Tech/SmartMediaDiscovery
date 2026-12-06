using System;
using System.Collections.Generic;
using System.Linq;

namespace SmartMediaDiscovery.ChannelPoC
{
    internal static class SonarrSearchResultStore
    {
        private static readonly object Sync = new object();
        private static SonarrSearchSnapshot _latestSnapshot;

        public static SonarrSearchSnapshot Store(string term, IList<SonarrSeriesLookup> results)
        {
            var snapshot = new SonarrSearchSnapshot
            {
                SearchId = Guid.NewGuid().ToString("N"),
                Term = (term ?? string.Empty).Trim(),
                Results = (results ?? new List<SonarrSeriesLookup>()).Where(x => x != null).Take(50).ToList(),
                CreatedUtc = DateTime.UtcNow
            };
            lock (Sync) { _latestSnapshot = snapshot; }
            RadarrSearchResultStore.AdvanceDataVersion();
            return snapshot;
        }

        public static SonarrSearchSnapshot GetLatest()
        {
            lock (Sync) return _latestSnapshot;
        }
    }

    internal sealed class SonarrSearchSnapshot
    {
        public string SearchId { get; set; }
        public string Term { get; set; }
        public List<SonarrSeriesLookup> Results { get; set; }
        public DateTime CreatedUtc { get; set; }
    }
}
