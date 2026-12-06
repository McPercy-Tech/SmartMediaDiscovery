using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;

namespace SmartMediaDiscovery.ChannelPoC
{
    /// <summary>Isolated Lidarr API client. It never queries Emby or the Emby music library.</summary>
    internal static class LidarrClient
    {
        private static readonly ConcurrentDictionary<string, object> AddLocks =
            new ConcurrentDictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        private static readonly object CacheSync = new object();
        private static readonly SemaphoreSlim RefreshGate = new SemaphoreSlim(1, 1);
        private static List<LidarrArtist> _cachedArtists;
        private static DateTime _cacheRetrievedUtc;
        private static string _cacheUrl;
        private static string _cacheApiKey;
        private static DateTime _lastFailureUtc;
        private static string _lastFailureMessage;
        private static string _lastFailureUrl;
        private static string _lastFailureApiKey;
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(2);
        private static readonly TimeSpan CacheMaxStale = TimeSpan.FromMinutes(15);
        private static readonly TimeSpan FailureBackoff = TimeSpan.FromSeconds(45);
        private const int ApiTimeoutMs = 30000;

        private static HttpWebRequest CreateRequest(PluginConfiguration c, string path, string method, int timeoutMs = 15000)
        {
            if (c == null) throw new InvalidOperationException("Lidarr-Konfiguration fehlt.");
            var baseUrl = (c.LidarrUrl ?? string.Empty).Trim().TrimEnd('/');
            var key = (c.LidarrApiKey ?? string.Empty).Trim();
            if (baseUrl.Length == 0 || key.Length == 0) throw new InvalidOperationException("Lidarr-URL oder API-Key fehlt.");
            Uri uri;
            if (!Uri.TryCreate(baseUrl + path, UriKind.Absolute, out uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                throw new InvalidOperationException("Lidarr-URL ist ungültig.");
            var request = (HttpWebRequest)WebRequest.Create(uri);
            request.Method = method;
            request.Accept = "application/json";
            request.UserAgent = "SmartMediaDiscovery/7";
            request.Headers["X-Api-Key"] = key;
            request.Timeout = timeoutMs;
            request.ReadWriteTimeout = timeoutMs;
            request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            return request;
        }

        private static T Read<T>(PluginConfiguration c, string path, CancellationToken token, int timeoutMs = 15000)
        {
            var request = CreateRequest(c, path, "GET", timeoutMs);
            using (token.Register(() => request.Abort()))
            using (var response = (HttpWebResponse)request.GetResponse())
            using (var stream = response.GetResponseStream())
            {
                if (stream == null) throw new InvalidOperationException("Lidarr hat eine leere Antwort geliefert.");
                return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(stream);
            }
        }

        private static T Post<T>(PluginConfiguration c, string path, object payload, CancellationToken token, int timeoutMs = ApiTimeoutMs)
        {
            var request = CreateRequest(c, path, "POST", timeoutMs);
            request.ContentType = "application/json";
            var bytes = Encoding.UTF8.GetBytes(Serialize(payload));
            request.ContentLength = bytes.Length;
            using (token.Register(() => request.Abort()))
            {
                using (var stream = request.GetRequestStream()) stream.Write(bytes, 0, bytes.Length);
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var responseStream = response.GetResponseStream())
                {
                    if (responseStream == null) return default(T);
                    return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(responseStream);
                }
            }
        }

        public static List<LidarrQualityProfile> GetQualityProfiles(PluginConfiguration c)
        {
            return Read<List<LidarrQualityProfile>>(c, "/api/v1/qualityprofile", CancellationToken.None) ?? new List<LidarrQualityProfile>();
        }

        public static List<LidarrRootFolder> GetRootFolders(PluginConfiguration c)
        {
            return Read<List<LidarrRootFolder>>(c, "/api/v1/rootfolder", CancellationToken.None) ?? new List<LidarrRootFolder>();
        }

        public static List<LidarrArtistLookup> SearchArtists(PluginConfiguration c, string term, CancellationToken token)
        {
            if (c == null || !c.LidarrEnabled)
                throw new InvalidOperationException("Die Lidarr-Verbindung ist in den SMD-Einstellungen nicht aktiviert.");
            term = (term ?? string.Empty).Trim();
            if (term.Length < 2) throw new ArgumentException("Bitte mindestens zwei Zeichen eingeben.");
            if (term.Length > 100) throw new ArgumentException("Der Suchbegriff darf höchstens 100 Zeichen lang sein.");

            var rows = Read<List<LidarrArtistLookup>>(c,
                "/api/v1/artist/lookup?term=" + Uri.EscapeDataString(term), token, ApiTimeoutMs) ?? new List<LidarrArtistLookup>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            return rows.Where(x => x != null && !string.IsNullOrWhiteSpace(x.ArtistName))
                .Where(x => seen.Add(!string.IsNullOrWhiteSpace(x.ForeignArtistId)
                    ? "mbid:" + x.ForeignArtistId.Trim()
                    : "name:" + NormalizeArtistName(x.ArtistName)))
                .Take(50).ToList();
        }

        public static LidarrArtistCacheResult GetArtistsForPresence(PluginConfiguration c, CancellationToken token)
        {
            if (c == null || !c.LidarrEnabled)
                return new LidarrArtistCacheResult { Artists = new List<LidarrArtist>(), RetrievedAtUtc = DateTime.UtcNow };

            var cached = GetCacheResult(c, false);
            if (cached != null && cached.Age <= CacheDuration) return cached;
            RefreshGate.Wait(token);
            try
            {
                cached = GetCacheResult(c, false);
                if (cached != null && cached.Age <= CacheDuration) return cached;
                bool insideBackoff;
                string failure;
                lock (CacheSync)
                {
                    insideBackoff = _lastFailureUtc != DateTime.MinValue &&
                        string.Equals(_lastFailureUrl, NormalizeUrl(c.LidarrUrl), StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(_lastFailureApiKey, (c.LidarrApiKey ?? string.Empty).Trim(), StringComparison.Ordinal) &&
                        DateTime.UtcNow - _lastFailureUtc < FailureBackoff;
                    failure = _lastFailureMessage;
                }
                if (insideBackoff)
                {
                    cached = GetCacheResult(c, true);
                    if (cached != null && cached.Age <= CacheMaxStale) { cached.IsStale = true; return cached; }
                    throw new TimeoutException("Lidarr-Bestandsabfrage war kürzlich fehlgeschlagen; Wiederholungsabstand aktiv. " + (failure ?? string.Empty));
                }

                var timer = Stopwatch.StartNew();
                try
                {
                    var artists = Read<List<LidarrArtist>>(c, "/api/v1/artist", token, ApiTimeoutMs) ?? new List<LidarrArtist>();
                    timer.Stop();
                    lock (CacheSync)
                    {
                        _cachedArtists = artists;
                        _cacheRetrievedUtc = DateTime.UtcNow;
                        _cacheUrl = NormalizeUrl(c.LidarrUrl);
                        _cacheApiKey = (c.LidarrApiKey ?? string.Empty).Trim();
                        _lastFailureUtc = DateTime.MinValue; _lastFailureMessage = null; _lastFailureUrl = null; _lastFailureApiKey = null;
                    }
                    return new LidarrArtistCacheResult { Artists = new List<LidarrArtist>(artists), RetrievedAtUtc = DateTime.UtcNow,
                        FetchDuration = timer.Elapsed, FromCache = false, IsStale = false };
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    if (token.IsCancellationRequested) token.ThrowIfCancellationRequested();
                    lock (CacheSync)
                    {
                        _lastFailureUtc = DateTime.UtcNow; _lastFailureMessage = ex.GetType().Name + ": " + ex.Message;
                        _lastFailureUrl = NormalizeUrl(c.LidarrUrl); _lastFailureApiKey = (c.LidarrApiKey ?? string.Empty).Trim();
                    }
                    cached = GetCacheResult(c, true);
                    if (cached != null && cached.Age <= CacheMaxStale) { cached.IsStale = true; cached.FetchDuration = timer.Elapsed; return cached; }
                    throw new InvalidOperationException("Lidarr-Künstlerbestand konnte nicht gelesen werden.", ex);
                }
            }
            finally { RefreshGate.Release(); }
        }

        public static List<LidarrArtist> GetArtistsFresh(PluginConfiguration c, CancellationToken token)
        {
            return Read<List<LidarrArtist>>(c, "/api/v1/artist", token, ApiTimeoutMs) ?? new List<LidarrArtist>();
        }

        public static List<LidarrQueueRecord> GetQueue(PluginConfiguration c, CancellationToken token)
        {
            const int pageSize = 500;
            var all = new List<LidarrQueueRecord>();
            for (var page = 1; page <= 5; page++)
            {
                var result = Read<LidarrQueueResponse>(c,
                    "/api/v1/queue?page=" + page.ToString(CultureInfo.InvariantCulture) +
                    "&pageSize=" + pageSize.ToString(CultureInfo.InvariantCulture) +
                    "&includeArtist=false&includeAlbum=true", token, ApiTimeoutMs);
                if (result == null || result.Records == null) break;
                all.AddRange(result.Records.Where(x => x != null));
                if (all.Count >= result.TotalRecords || result.Records.Count == 0) break;
            }
            return all;
        }

        private static readonly ConcurrentDictionary<string, byte> ArtistHistoryEndpointUnavailable =
            new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);

        public static List<LidarrHistoryRecord> GetArtistHistory(PluginConfiguration c, int artistId,
            CancellationToken token, out bool usedPagedFallback)
        {
            usedPagedFallback = false;
            if (artistId <= 0) return new List<LidarrHistoryRecord>();

            // The dedicated endpoint is preferred because it returns a compact plain
            // JSON array. Some deployed Lidarr versions/forks return HTTP 404 for this
            // route even though /api/v1/history is available. Remember that capability
            // per instance and use the documented paged endpoint as a safe fallback.
            var instanceKey = NormalizeUrl(c == null ? null : c.LidarrUrl);
            if (ArtistHistoryEndpointUnavailable.ContainsKey(instanceKey))
            {
                usedPagedFallback = true;
                return GetArtistHistoryFromPagedEndpoint(c, artistId, token);
            }

            try
            {
                return Read<List<LidarrHistoryRecord>>(c,
                    "/api/v1/history/artist?artistId=" + artistId.ToString(CultureInfo.InvariantCulture) +
                    "&includeArtist=false&includeAlbum=true&includeTrack=true", token, ApiTimeoutMs)
                    ?? new List<LidarrHistoryRecord>();
            }
            catch (WebException ex)
            {
                if (!IsHttpNotFound(ex)) throw;
                ArtistHistoryEndpointUnavailable.TryAdd(instanceKey, 0);
                usedPagedFallback = true;
                return GetArtistHistoryFromPagedEndpoint(c, artistId, token);
            }
        }

        private static List<LidarrHistoryRecord> GetArtistHistoryFromPagedEndpoint(PluginConfiguration c,
            int artistId, CancellationToken token)
        {
            // The general history route supports artistIds[] and newest-first paging.
            // One page is sufficient for the monitor: it only needs recent events after
            // the tracked SMD request, not the artist's complete lifetime history.
            var path = "/api/v1/history?page=1&pageSize=500&sortKey=date&sortDirection=descending" +
                "&artistIds=" + artistId.ToString(CultureInfo.InvariantCulture) +
                "&includeArtist=false&includeAlbum=true&includeTrack=true";
            var result = Read<LidarrHistoryResponse>(c, path, token, ApiTimeoutMs);
            if (result == null || result.Records == null) return new List<LidarrHistoryRecord>();
            return result.Records.Where(x => x != null && x.ArtistId.HasValue && x.ArtistId.Value == artistId).ToList();
        }

        private static bool IsHttpNotFound(WebException exception)
        {
            var response = exception == null ? null : exception.Response as HttpWebResponse;
            if (response == null) return false;
            try { return response.StatusCode == HttpStatusCode.NotFound; }
            finally { response.Close(); }
        }

        public static bool AddArtist(PluginConfiguration c, LidarrArtistLookup candidate, CancellationToken token,
            out string duplicateReason, out int artistId, out string posterUrl, out DateTime requestStartedUtc)
        {
            duplicateReason = null;
            artistId = 0;
            posterUrl = LidarrArtistMapper.GetPosterUrl(candidate);
            requestStartedUtc = DateTime.UtcNow;
            if (c == null || !c.LidarrEnabled || !c.LidarrAddEnabled)
                throw new InvalidOperationException("Die Lidarr-Übergabe ist in den SMD-Einstellungen nicht aktiviert.");
            if (candidate == null || string.IsNullOrWhiteSpace(candidate.ForeignArtistId))
                throw new InvalidOperationException("Lidarr benötigt eine gültige MusicBrainz-Artist-ID. Der Künstler kann nicht sicher zugeordnet werden.");

            var mbid = candidate.ForeignArtistId.Trim();
            var sync = AddLocks.GetOrAdd(mbid, _ => new object());
            lock (sync)
            {
                var artists = GetArtistsFresh(c, token);
                var existing = artists.FirstOrDefault(x => x != null &&
                    string.Equals(x.ForeignArtistId, mbid, StringComparison.OrdinalIgnoreCase));
                if (existing != null)
                {
                    duplicateReason = "MusicBrainz-ID " + mbid;
                    artistId = existing.Id;
                    posterUrl = FirstNonEmpty(existing.RemotePoster, LidarrArtistMapper.GetPosterUrl(existing), posterUrl);
                    return false;
                }

                var rootPath = (c.LidarrRootFolderPath ?? string.Empty).Trim();
                var roots = GetRootFolders(c);
                var root = roots.FirstOrDefault(x => x != null && string.Equals(x.Path, rootPath, StringComparison.OrdinalIgnoreCase));
                if (root == null)
                    throw new InvalidOperationException("Der ausgewählte Lidarr-Speicherpfad ist nicht mehr verfügbar. Bitte Einstellungen öffnen und den Pfad erneut auswählen.");

                int qualityProfileId;
                if (!int.TryParse(c.LidarrQualityProfileId, NumberStyles.Integer, CultureInfo.InvariantCulture, out qualityProfileId) || qualityProfileId <= 0)
                    qualityProfileId = root.DefaultQualityProfileId;
                var metadataProfileId = root.DefaultMetadataProfileId;
                if (qualityProfileId <= 0 || metadataProfileId <= 0)
                    throw new InvalidOperationException("Lidarr konnte das Qualitäts- oder Metadatenprofil für den gewählten Speicherpfad nicht bestimmen.");

                var payload = new LidarrArtistAdd
                {
                    ArtistName = candidate.ArtistName.Trim(),
                    ForeignArtistId = mbid,
                    QualityProfileId = qualityProfileId,
                    MetadataProfileId = metadataProfileId,
                    RootFolderPath = root.Path,
                    Monitored = true,
                    MonitorNewItems = "all",
                    AddOptions = new LidarrAddArtistOptions { SearchForMissingAlbums = true, Monitored = true, Monitor = "all" }
                };
                requestStartedUtc = DateTime.UtcNow;
                var created = Post<LidarrArtist>(c, "/api/v1/artist", payload, token, ApiTimeoutMs);
                if (created != null) artistId = created.Id;
                if (artistId <= 0)
                {
                    var afterAdd = GetArtistsFresh(c, token);
                    var resolved = afterAdd.FirstOrDefault(x => x != null &&
                        string.Equals(x.ForeignArtistId, mbid, StringComparison.OrdinalIgnoreCase));
                    if (resolved != null) artistId = resolved.Id;
                }
                if (artistId <= 0)
                    throw new InvalidOperationException("Lidarr hat den Künstler möglicherweise angelegt, aber die Artist-ID konnte nicht ermittelt werden.");
                InvalidatePresenceCache();
                posterUrl = FirstNonEmpty(created == null ? null : created.RemotePoster,
                    LidarrArtistMapper.GetPosterUrl(created), posterUrl);
                return true;
            }
        }

        public static void InvalidatePresenceCache()
        {
            lock (CacheSync)
            {
                _cachedArtists = null; _cacheRetrievedUtc = DateTime.MinValue; _cacheUrl = null; _cacheApiKey = null;
                _lastFailureUtc = DateTime.MinValue; _lastFailureMessage = null; _lastFailureUrl = null; _lastFailureApiKey = null;
            }
        }

        private static LidarrArtistCacheResult GetCacheResult(PluginConfiguration c, bool allowStale)
        {
            lock (CacheSync)
            {
                if (_cachedArtists == null || _cacheRetrievedUtc == DateTime.MinValue ||
                    !string.Equals(_cacheUrl, NormalizeUrl(c.LidarrUrl), StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(_cacheApiKey, (c.LidarrApiKey ?? string.Empty).Trim(), StringComparison.Ordinal)) return null;
                var age = DateTime.UtcNow - _cacheRetrievedUtc;
                if (!allowStale && age > CacheDuration) return null;
                return new LidarrArtistCacheResult { Artists = new List<LidarrArtist>(_cachedArtists), RetrievedAtUtc = _cacheRetrievedUtc,
                    Age = age, FromCache = true, IsStale = age > CacheDuration };
            }
        }

        private static string NormalizeUrl(string value) => (value ?? string.Empty).Trim().TrimEnd('/');
        private static string NormalizeArtistName(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            var chars = value.Trim().ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray();
            return new string(chars);
        }
        private static string FirstNonEmpty(params string[] values) => values == null ? null : values.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
        private static string Serialize(object value)
        {
            if (value == null) throw new ArgumentNullException(nameof(value));
            using (var stream = new MemoryStream())
            {
                // Post<T> receives its request body as object. Serializing typeof(T)
                // from that generic response method would therefore serialize as
                // System.Object and reject LidarrArtistAdd as an unknown runtime type.
                // Use the concrete payload type so DataContractJsonSerializer emits
                // the declared Lidarr request contract and its DataMember names.
                new DataContractJsonSerializer(value.GetType()).WriteObject(stream, value);
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }
    }

    internal static class LidarrArtistMapper
    {
        public static string GetPosterUrl(LidarrArtistLookup artist)
        {
            if (artist == null) return null;
            if (!string.IsNullOrWhiteSpace(artist.RemotePoster)) return artist.RemotePoster;
            var images = artist.Images ?? new List<LidarrImage>();
            var poster = images.FirstOrDefault(x => x != null && string.Equals(x.CoverType, "poster", StringComparison.OrdinalIgnoreCase))
                ?? images.FirstOrDefault(x => x != null && (!string.IsNullOrWhiteSpace(x.RemoteUrl) || !string.IsNullOrWhiteSpace(x.Url)));
            return poster == null ? null : (!string.IsNullOrWhiteSpace(poster.RemoteUrl) ? poster.RemoteUrl : poster.Url);
        }

        public static string GetPosterUrl(LidarrArtist artist)
        {
            if (artist == null) return null;
            if (!string.IsNullOrWhiteSpace(artist.RemotePoster)) return artist.RemotePoster;
            var images = artist.Images ?? new List<LidarrImage>();
            var poster = images.FirstOrDefault(x => x != null && string.Equals(x.CoverType, "poster", StringComparison.OrdinalIgnoreCase))
                ?? images.FirstOrDefault(x => x != null && (!string.IsNullOrWhiteSpace(x.RemoteUrl) || !string.IsNullOrWhiteSpace(x.Url)));
            return poster == null ? null : (!string.IsNullOrWhiteSpace(poster.RemoteUrl) ? poster.RemoteUrl : poster.Url);
        }

        public static DiscoveryArtist ToDiscoveryArtist(LidarrArtistLookup lookup)
        {
            if (lookup == null || string.IsNullOrWhiteSpace(lookup.ArtistName)) return null;
            return new DiscoveryArtist
            {
                ArtistName = lookup.ArtistName.Trim(),
                ForeignArtistId = (string.IsNullOrWhiteSpace(lookup.ForeignArtistId) ? lookup.MbId ?? string.Empty : lookup.ForeignArtistId).Trim(),
                Overview = lookup.Overview,
                ArtistType = lookup.ArtistType,
                Disambiguation = lookup.Disambiguation,
                SortName = lookup.SortName,
                ImageUrl = GetPosterUrl(lookup),
                Genres = lookup.Genres ?? new List<string>()
            };
        }
    }

    internal sealed class DiscoveryArtist
    {
        public string ArtistName { get; set; }
        public string ForeignArtistId { get; set; }
        public string Overview { get; set; }
        public string ArtistType { get; set; }
        public string Disambiguation { get; set; }
        public string SortName { get; set; }
        public string ImageUrl { get; set; }
        public List<string> Genres { get; set; }
    }

    internal sealed class LidarrArtistCacheResult
    {
        public List<LidarrArtist> Artists { get; set; }
        public DateTime RetrievedAtUtc { get; set; }
        public TimeSpan Age { get; set; }
        public TimeSpan FetchDuration { get; set; }
        public bool FromCache { get; set; }
        public bool IsStale { get; set; }
    }

    [DataContract]
    internal sealed class LidarrArtist
    {
        [DataMember(Name = "id")] public int Id { get; set; }
        [DataMember(Name = "artistName")] public string ArtistName { get; set; }
        [DataMember(Name = "foreignArtistId")] public string ForeignArtistId { get; set; }
        [DataMember(Name = "mbId")] public string MbId { get; set; }
        [DataMember(Name = "remotePoster")] public string RemotePoster { get; set; }
        [DataMember(Name = "images")] public List<LidarrImage> Images { get; set; }
        [DataMember(Name = "qualityProfileId")] public int QualityProfileId { get; set; }
        [DataMember(Name = "metadataProfileId")] public int MetadataProfileId { get; set; }
        [DataMember(Name = "rootFolderPath")] public string RootFolderPath { get; set; }
        [DataMember(Name = "monitored")] public bool Monitored { get; set; }
    }

    [DataContract]
    internal sealed class LidarrArtistLookup
    {
        [DataMember(Name = "id")] public int Id { get; set; }
        [DataMember(Name = "artistName")] public string ArtistName { get; set; }
        [DataMember(Name = "foreignArtistId")] public string ForeignArtistId { get; set; }
        [DataMember(Name = "mbId")] public string MbId { get; set; }
        [DataMember(Name = "overview")] public string Overview { get; set; }
        [DataMember(Name = "artistType")] public string ArtistType { get; set; }
        [DataMember(Name = "disambiguation")] public string Disambiguation { get; set; }
        [DataMember(Name = "sortName")] public string SortName { get; set; }
        [DataMember(Name = "remotePoster")] public string RemotePoster { get; set; }
        [DataMember(Name = "images")] public List<LidarrImage> Images { get; set; }
        [DataMember(Name = "genres")] public List<string> Genres { get; set; }
    }

    [DataContract]
    internal sealed class LidarrImage
    {
        [DataMember(Name = "coverType")] public string CoverType { get; set; }
        [DataMember(Name = "remoteUrl")] public string RemoteUrl { get; set; }
        [DataMember(Name = "url")] public string Url { get; set; }
    }

    [DataContract]
    internal sealed class LidarrQualityProfile
    {
        [DataMember(Name = "id")] public int Id { get; set; }
        [DataMember(Name = "name")] public string Name { get; set; }
    }

    [DataContract]
    internal sealed class LidarrRootFolder
    {
        [DataMember(Name = "path")] public string Path { get; set; }
        [DataMember(Name = "defaultQualityProfileId")] public int DefaultQualityProfileId { get; set; }
        [DataMember(Name = "defaultMetadataProfileId")] public int DefaultMetadataProfileId { get; set; }
    }

    [DataContract]
    internal sealed class LidarrArtistAdd
    {
        [DataMember(Name = "artistName")] public string ArtistName { get; set; }
        [DataMember(Name = "foreignArtistId")] public string ForeignArtistId { get; set; }
        [DataMember(Name = "qualityProfileId")] public int QualityProfileId { get; set; }
        [DataMember(Name = "metadataProfileId")] public int MetadataProfileId { get; set; }
        [DataMember(Name = "rootFolderPath")] public string RootFolderPath { get; set; }
        [DataMember(Name = "monitored")] public bool Monitored { get; set; }
        [DataMember(Name = "monitorNewItems")] public string MonitorNewItems { get; set; }
        [DataMember(Name = "addOptions")] public LidarrAddArtistOptions AddOptions { get; set; }
    }

    [DataContract]
    internal sealed class LidarrAddArtistOptions
    {
        [DataMember(Name = "searchForMissingAlbums")] public bool SearchForMissingAlbums { get; set; }
        [DataMember(Name = "monitored")] public bool Monitored { get; set; }
        [DataMember(Name = "monitor")] public string Monitor { get; set; }
    }

    [DataContract]
    internal sealed class LidarrQueueResponse
    {
        [DataMember(Name = "page")] public int Page { get; set; }
        [DataMember(Name = "pageSize")] public int PageSize { get; set; }
        [DataMember(Name = "totalRecords")] public int TotalRecords { get; set; }
        [DataMember(Name = "records")] public List<LidarrQueueRecord> Records { get; set; }
    }

    [DataContract]
    internal sealed class LidarrQueueRecord
    {
        [DataMember(Name = "id")] public int Id { get; set; }
        [DataMember(Name = "artistId")] public int? ArtistId { get; set; }
        [DataMember(Name = "albumId")] public int? AlbumId { get; set; }
        [DataMember(Name = "title")] public string Title { get; set; }
        [DataMember(Name = "status")] public string Status { get; set; }
        [DataMember(Name = "trackedDownloadStatus")] public string TrackedDownloadStatus { get; set; }
        [DataMember(Name = "trackedDownloadState")] public string TrackedDownloadState { get; set; }
        [DataMember(Name = "errorMessage")] public string ErrorMessage { get; set; }
        [DataMember(Name = "downloadId")] public string DownloadId { get; set; }
    }

    [DataContract]
    internal sealed class LidarrHistoryResponse
    {
        [DataMember(Name = "page")] public int Page { get; set; }
        [DataMember(Name = "pageSize")] public int PageSize { get; set; }
        [DataMember(Name = "totalRecords")] public int TotalRecords { get; set; }
        [DataMember(Name = "records")] public List<LidarrHistoryRecord> Records { get; set; }
    }

    [DataContract]
    internal sealed class LidarrHistoryRecord
    {
        [DataMember(Name = "id")] public long Id { get; set; }
        [DataMember(Name = "artistId")] public int? ArtistId { get; set; }
        [DataMember(Name = "albumId")] public int? AlbumId { get; set; }
        [DataMember(Name = "eventType")] public string EventType { get; set; }
        [DataMember(Name = "date")] public string DateRaw { get; set; }
        [IgnoreDataMember] public DateTime Date { get { return RadarrApiDateTime.ParseUtcOrMinValue(DateRaw); } }
        [DataMember(Name = "sourceTitle")] public string SourceTitle { get; set; }
        [DataMember(Name = "downloadId")] public string DownloadId { get; set; }
    }
}
