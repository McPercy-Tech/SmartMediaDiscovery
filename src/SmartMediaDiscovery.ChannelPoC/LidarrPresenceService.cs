using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Model.Logging;

namespace SmartMediaDiscovery.ChannelPoC
{
    /// <summary>
    /// Lidarr-only presence lookup. Deliberately has no ILibraryManager dependency and
    /// never reads or compares the Emby music library.
    /// </summary>
    internal sealed class LidarrPresenceService
    {
        private readonly ILogger _logger;

        public LidarrPresenceService(ILogger logger)
        {
            _logger = logger;
        }

        public LidarrPresenceSnapshot CreateSnapshot(PluginConfiguration configuration, CancellationToken token)
        {
            var snapshot = new LidarrPresenceSnapshot();
            if (configuration == null || !configuration.LidarrEnabled)
            {
                _logger?.Info("SMD-LIDARR-PRESENCE: Lidarr-Abgleich übersprungen | LidarrEnabled=false");
                return snapshot;
            }

            var result = LidarrClient.GetArtistsForPresence(configuration, token);
            snapshot.Available = result != null;
            snapshot.IsStale = result != null && result.IsStale;
            snapshot.Age = result == null ? TimeSpan.Zero : result.Age;
            foreach (var artist in (result?.Artists ?? new List<LidarrArtist>()).Where(x => x != null))
            {
                var mbid = NormalizeMusicBrainzId(FirstNonEmpty(artist.ForeignArtistId, artist.MbId));
                if (!string.IsNullOrWhiteSpace(mbid)) snapshot.MusicBrainzIds.Add(mbid.Trim());
                var normalized = NormalizeName(artist.ArtistName);
                if (!string.IsNullOrWhiteSpace(normalized)) snapshot.NormalizedNames.Add(normalized);
            }
            _logger?.Info("SMD-LIDARR-PRESENCE: Lidarr-Bestand geladen | Künstler={0} | MusicBrainz-IDs={1} | Namen={2} | CacheStale={3} | CacheAlterSekunden={4}",
                result?.Artists?.Count ?? 0, snapshot.MusicBrainzIds.Count, snapshot.NormalizedNames.Count,
                snapshot.IsStale, (int)snapshot.Age.TotalSeconds);
            return snapshot;
        }

        internal static bool IsSmartMediaDiscoveryArtist(BaseItem item)
        {
            return string.Equals(GetProviderString(item, "SmdLidarrArtist"), "1", StringComparison.Ordinal) ||
                !string.IsNullOrWhiteSpace(GetProviderString(item, "SmdLidarrPresence"));
        }

        internal static string GetProviderString(BaseItem item, string key)
        {
            if (item == null || item.ProviderIds == null || string.IsNullOrWhiteSpace(key)) return null;
            foreach (var pair in item.ProviderIds)
                if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase)) return pair.Value;
            return null;
        }

        internal static string NormalizeName(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            var normalized = value.Normalize(NormalizationForm.FormKC).ToLowerInvariant();
            var chars = normalized.Where(char.IsLetterOrDigit).ToArray();
            return new string(chars);
        }

        internal static string NormalizeMusicBrainzId(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            var candidate = value.Trim();
            var queryIndex = candidate.IndexOfAny(new[] { '?', '#' });
            if (queryIndex >= 0) candidate = candidate.Substring(0, queryIndex);
            candidate = candidate.TrimEnd('/');
            var slashIndex = candidate.LastIndexOf('/');
            if (slashIndex >= 0) candidate = candidate.Substring(slashIndex + 1);
            candidate = candidate.Trim().Trim('{', '}');

            Guid parsed;
            if (Guid.TryParse(candidate, out parsed))
                return parsed.ToString("D").ToLowerInvariant();
            return candidate.ToLowerInvariant();
        }

        private static string FirstNonEmpty(params string[] values)
        {
            return values == null ? null : values.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
        }
    }

    internal sealed class LidarrPresenceSnapshot
    {
        public bool Available { get; set; }
        public bool IsStale { get; set; }
        public TimeSpan Age { get; set; }
        public HashSet<string> MusicBrainzIds { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> NormalizedNames { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public bool IsPresent(DiscoveryArtist artist)
        {
            if (!Available || artist == null) return false;
            // MusicBrainz is the authoritative identity. When the search result has
            // an MBID, do not fall back to a same-name artist with a different MBID.
            var mbid = LidarrPresenceService.NormalizeMusicBrainzId(artist.ForeignArtistId);
            if (!string.IsNullOrWhiteSpace(mbid))
                return MusicBrainzIds.Contains(mbid);
            var normalized = LidarrPresenceService.NormalizeName(artist.ArtistName);
            return !string.IsNullOrWhiteSpace(normalized) && NormalizedNames.Contains(normalized);
        }
    }
}
