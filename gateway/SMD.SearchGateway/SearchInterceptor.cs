using System.Diagnostics;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace SMD.SearchGateway;

/// <summary>
/// Intercepts only global Emby item searches. The latest incremental query is debounced;
/// superseded requests are released to Emby immediately. Once the user pauses, SMD runs
/// Radarr, Sonarr and Lidarr concurrently and refreshes their channel branches safely. The
/// original Emby request waits for a bounded interval; long SMD refreshes continue in
/// the background so native Emby search results are not held hostage by SMD.
/// </summary>
public sealed class SearchInterceptor
{
    private const string SearchTimingItemKey = "SMD.SearchGateway.SearchTiming";
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<SearchInterceptor> _logger;
    private readonly GatewayOptions _options;
    private readonly string _embyOrigin;
    private readonly object _stateLock = new();
    private readonly object _debounceLock = new();
    private readonly SemaphoreSlim _smdSearchGate = new(1, 1);

    // SMD 4.0.0 keeps one latest household snapshot. Concurrent user-specific stores
    // are intentionally not introduced; overlapping global searches are serialized.
    private long _generation;
    private CancellationTokenSource? _pendingDebounceCts;
    private string _lastProcessedTerm = string.Empty;
    private DateTime _lastProcessedUtc = DateTime.MinValue;
    private long _interceptedRequests;
    private long _skippedScopedRequests;
    private long _triggeredSearches;
    private long _supersededDebounceRequests;
    private long _smdWaitFallbacks;
    private long _notificationOriginsRecorded;
    private long _notificationOriginRecordFailures;
    private string _lastTerm = string.Empty;
    private string _lastState = "Idle – noch keine Suchanfrage erkannt";
    private string _lastRadarr = "Noch nicht ausgeführt";
    private string _lastSonarr = "Noch nicht ausgeführt";
    private string _lastLidarr = "Noch nicht ausgeführt";
    private DateTime? _lastRequestUtc;
    private DateTime? _lastCompletedUtc;
    private string _lastTokenSource = "Noch nicht geprüft";
    private string _lastRequestPath = string.Empty;
    private bool _lastHasEmbyTokenHeader;
    private bool _lastHasMediaBrowserTokenHeader;
    private bool _lastHasEmbyTokenQuery;
    private bool _lastHasMediaBrowserTokenQuery;
    private bool _lastHasApiKeyQuery;
    private bool _lastHasAuthorizationHeader;
    private bool _lastHasCookieHeader;
    private string _lastSearchScope = "Noch nicht geprüft";
    private long _lastDebounceWaitMilliseconds;
    private long _lastSmdDurationMilliseconds;
    private long _lastRadarrDurationMilliseconds;
    private long _lastSonarrDurationMilliseconds;
    private long _lastLidarrDurationMilliseconds;
    private long _lastRadarrRefreshWaitMilliseconds;
    private long _lastSonarrRefreshWaitMilliseconds;
    private long _lastLidarrRefreshWaitMilliseconds;
    private long _lastRadarrRefreshDurationMilliseconds;
    private long _lastSonarrRefreshDurationMilliseconds;
    private long _lastLidarrRefreshDurationMilliseconds;
    private long _lastRadarrPresenceWarmupDurationMilliseconds;
    private long _lastSonarrPresenceWarmupDurationMilliseconds;
    private long _lastLidarrPresenceWarmupDurationMilliseconds;
    private long _lastTotalSearchRequestDurationMilliseconds;
    private long _lastEmbyResponseDurationMilliseconds;
    private int _lastEmbyResponseStatusCode;
    private string _lastRadarrPresenceWarmupStatus = "Noch nicht gemessen";
    private string _lastSonarrPresenceWarmupStatus = "Noch nicht gemessen";
    private string _lastLidarrPresenceWarmupStatus = "Noch nicht gemessen";

    public SearchInterceptor(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        IOptions<GatewayOptions> options,
        ILogger<SearchInterceptor> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
        _options = options.Value;

        var destination = configuration["ReverseProxy:Clusters:emby:Destinations:emby-local:Address"];
        if (string.IsNullOrWhiteSpace(destination))
            throw new InvalidOperationException("In appsettings.json fehlt die Emby-Zieladresse.");

        if (!Uri.TryCreate(destination, UriKind.Absolute, out var destinationUri))
            throw new InvalidOperationException("Die Emby-Zieladresse ist ungültig.");

        _embyOrigin = destinationUri.GetLeftPart(UriPartial.Authority).TrimEnd('/');
    }

    public async Task BeforeProxyAsync(HttpContext context)
    {
        // Capture the client/device that initiated a favorite action before Emby's
        // UserDataSaved event fires. That event does not carry the HTTP device headers.
        if (HttpMethods.IsPost(context.Request.Method))
        {
            await TryRecordFavoriteOriginAsync(context).ConfigureAwait(false);
            return;
        }

        if (!HttpMethods.IsGet(context.Request.Method))
            return;

        var path = context.Request.Path.Value ?? string.Empty;
        var lastSegment = path.TrimEnd('/').Split('/', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
        if (!string.Equals(lastSegment, "Items", StringComparison.OrdinalIgnoreCase))
            return;

        var hasSearchTerm = context.Request.Query.Keys.Any(x => string.Equals(x, "SearchTerm", StringComparison.OrdinalIgnoreCase));
        var term = GetQueryValueIgnoreCase(context.Request, "SearchTerm")?.Trim();
        if (string.IsNullOrWhiteSpace(term))
        {
            if (hasSearchTerm)
                CancelPendingDebounce("Leere Sucheingabe");
            return;
        }

        // The outer Gateway middleware records end-to-end and Emby-upstream latency
        // for this request. No tokens or query strings are stored in diagnostics.
        context.Items[SearchTimingItemKey] = true;

        lock (_stateLock)
        {
            _interceptedRequests++;
            _lastRequestUtc = DateTime.UtcNow;
            _lastTerm = term;
            _lastRequestPath = path;
        }

        // Emby library searches carry a parent/collection scope. Only the root-level
        // global search should trigger SMD. Preserve all scoped searches unchanged.
        if (IsScopedSearch(context.Request))
        {
            CancelPendingDebounce("Bibliotheks-/Ordnersuche");
            lock (_stateLock)
            {
                _skippedScopedRequests++;
                _lastSearchScope = "Bibliotheks-/Ordnersuche – SMD nicht ausgeführt";
                _lastState = "Bibliothekssuche erkannt; Anfrage wird unverändert an Emby weitergeleitet";
            }
            return;
        }

        lock (_stateLock) _lastSearchScope = "Globale Suche";

        if (term.Length < _options.MinimumSearchLength || term.Length > _options.MaximumSearchLength)
        {
            CancelPendingDebounce("Suchbegriff außerhalb der erlaubten Länge");
            _logger.LogDebug("SMD-GATEWAY: Suchbegriff außerhalb der erlaubten Länge; Anfrage wird unverändert weitergeleitet.");
            return;
        }

        var token = GetEmbyUserToken(context.Request, out var tokenSource);
        lock (_stateLock)
        {
            _lastTokenSource = tokenSource;
            _lastHasEmbyTokenHeader = !string.IsNullOrWhiteSpace(context.Request.Headers["X-Emby-Token"].FirstOrDefault());
            _lastHasMediaBrowserTokenHeader = !string.IsNullOrWhiteSpace(context.Request.Headers["X-MediaBrowser-Token"].FirstOrDefault());
            _lastHasEmbyTokenQuery = !string.IsNullOrWhiteSpace(GetQueryValueIgnoreCase(context.Request, "X-Emby-Token"));
            _lastHasMediaBrowserTokenQuery = !string.IsNullOrWhiteSpace(GetQueryValueIgnoreCase(context.Request, "X-MediaBrowser-Token"));
            _lastHasApiKeyQuery = !string.IsNullOrWhiteSpace(GetQueryValueIgnoreCase(context.Request, "api_key"));
            _lastHasAuthorizationHeader = !string.IsNullOrWhiteSpace(context.Request.Headers["X-Emby-Authorization"].FirstOrDefault())
                || !string.IsNullOrWhiteSpace(context.Request.Headers["Authorization"].FirstOrDefault());
            _lastHasCookieHeader = !string.IsNullOrWhiteSpace(context.Request.Headers["Cookie"].FirstOrDefault());
        }

        if (string.IsNullOrWhiteSpace(token))
        {
            _logger.LogWarning("SMD-GATEWAY: Globale Suche erkannt, aber kein Emby-Benutzertoken gefunden. Originalsuche läuft unverändert weiter.");
            SetState("Globale Suche erkannt, aber kein Benutzertoken vorhanden – Emby-Suche läuft unverändert", null, null, null);
            return;
        }

        var generation = Interlocked.Increment(ref _generation);
        var debounce = Math.Clamp(_options.DebounceMilliseconds, 250, 3000);
        var debounceCts = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
        CancellationTokenSource? previousCts;
        lock (_debounceLock)
        {
            previousCts = _pendingDebounceCts;
            _pendingDebounceCts = debounceCts;
        }

        // When a newer letter arrives, release the old Emby request immediately instead
        // of making every keystroke wait the full debounce interval.
        if (previousCts != null)
        {
            try { previousCts.Cancel(); }
            catch (ObjectDisposedException) { }
        }

        var debounceTimer = Stopwatch.StartNew();
        try
        {
            await Task.Delay(debounce, debounceCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            if (!context.RequestAborted.IsCancellationRequested)
            {
                Interlocked.Increment(ref _supersededDebounceRequests);
                _logger.LogDebug("SMD-GATEWAY: Zwischen-Suchanfrage verworfen und sofort an Emby weitergereicht; ein neuerer Suchbegriff liegt vor.");
            }
            return;
        }
        finally
        {
            debounceTimer.Stop();
            lock (_debounceLock)
            {
                if (ReferenceEquals(_pendingDebounceCts, debounceCts))
                    _pendingDebounceCts = null;
            }
            debounceCts.Dispose();
        }

        lock (_stateLock) _lastDebounceWaitMilliseconds = debounceTimer.ElapsedMilliseconds;
        if (generation != Interlocked.Read(ref _generation))
            return;

        // Give the external searches and channel refresh a short opportunity to finish
        // before forwarding the native Emby query. TV clients have a limited request
        // lifetime; therefore the 15-second default is intentional. When SMD is slower,
        // Emby's native search is released and the independent SMD task continues in the
        // background, refreshing the channel for subsequent requests.
        var smdSearchTask = ExecuteGlobalSmdSearchAsync(term, token, generation);
        var maximumWait = Math.Clamp(_options.MaximumSmdWaitMilliseconds, 1000, 30000);
        var waitTask = Task.Delay(maximumWait, context.RequestAborted);
        var completedTask = await Task.WhenAny(smdSearchTask, waitTask).ConfigureAwait(false);

        if (completedTask == smdSearchTask)
        {
            await smdSearchTask.ConfigureAwait(false);
            return;
        }

        if (context.RequestAborted.IsCancellationRequested)
            return;

        Interlocked.Increment(ref _smdWaitFallbacks);
        lock (_stateLock)
        {
            if (generation == Interlocked.Read(ref _generation) && !smdSearchTask.IsCompleted)
                _lastState = "SMD-Suche läuft länger als " + maximumWait.ToString(CultureInfo.InvariantCulture) +
                    " ms im Hintergrund; Emby-Suche wird jetzt freigegeben";
        }
        _logger.LogWarning(
            "SMD-GATEWAY: Zeitlimit für synchrones Warten erreicht | Term={Term} | MaxWaitMs={MaxWaitMs} | SMD läuft im Hintergrund weiter; native Emby-Suche wird freigegeben.",
            term, maximumWait);
    }

    private async Task ExecuteGlobalSmdSearchAsync(string term, string token, long generation)
    {
        var gateAcquired = false;
        try
        {
            // The latest SMD snapshot is shared. Serialize writes so an older search
            // cannot overwrite a newer result store after its channel refresh finishes.
            await _smdSearchGate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
            gateAcquired = true;

            if (generation != Interlocked.Read(ref _generation))
            {
                _logger.LogDebug("SMD-GATEWAY: Wartender SMD-Suchlauf verworfen; ein neuerer Begriff ist bereits aktiv.");
                return;
            }

            var now = DateTime.UtcNow;
            lock (_stateLock)
            {
                if (string.Equals(term, _lastProcessedTerm, StringComparison.OrdinalIgnoreCase) &&
                    now - _lastProcessedUtc < TimeSpan.FromSeconds(Math.Max(1, _options.DuplicateWindowSeconds)))
                {
                    _lastState = "Identische Suchanfrage unterdrückt; der vorhandene SMD-Suchlauf bleibt gültig";
                    return;
                }

                _lastProcessedTerm = term;
                _lastProcessedUtc = now;
                _triggeredSearches++;
                _lastState = "SMD-Gesamtsuche läuft";
                _lastRadarr = "Wird ausgeführt";
                _lastSonarr = "Wird ausgeführt";
                _lastLidarr = "Wird ausgeführt";
                _lastSmdDurationMilliseconds = 0;
            }

            _logger.LogInformation("SMD-GATEWAY: Globale Emby-Suche erkannt | Scope=Global | Term={Term}", term);
            var smdTimer = Stopwatch.StartNew();
            var result = await InvokeGlobalSmdSearchAsync(term, token).ConfigureAwait(false);
            smdTimer.Stop();

            lock (_stateLock)
            {
                _lastRadarr = result.RadarrStatus;
                _lastSonarr = result.SonarrStatus;
                _lastLidarr = result.LidarrStatus;
                _lastSmdDurationMilliseconds = result.TotalDurationMilliseconds > 0
                    ? result.TotalDurationMilliseconds : smdTimer.ElapsedMilliseconds;
                _lastRadarrDurationMilliseconds = result.RadarrDurationMilliseconds;
                _lastSonarrDurationMilliseconds = result.SonarrDurationMilliseconds;
                _lastLidarrDurationMilliseconds = result.LidarrDurationMilliseconds;
                _lastRadarrRefreshWaitMilliseconds = result.RadarrRefreshWaitMilliseconds;
                _lastSonarrRefreshWaitMilliseconds = result.SonarrRefreshWaitMilliseconds;
                _lastLidarrRefreshWaitMilliseconds = result.LidarrRefreshWaitMilliseconds;
                _lastRadarrRefreshDurationMilliseconds = result.RadarrRefreshDurationMilliseconds;
                _lastSonarrRefreshDurationMilliseconds = result.SonarrRefreshDurationMilliseconds;
                _lastLidarrRefreshDurationMilliseconds = result.LidarrRefreshDurationMilliseconds;
                _lastRadarrPresenceWarmupDurationMilliseconds = result.RadarrPresenceWarmupDurationMilliseconds;
                _lastSonarrPresenceWarmupDurationMilliseconds = result.SonarrPresenceWarmupDurationMilliseconds;
                _lastLidarrPresenceWarmupDurationMilliseconds = result.LidarrPresenceWarmupDurationMilliseconds;
                _lastRadarrPresenceWarmupStatus = result.RadarrPresenceWarmupStatus ?? "Nicht gemeldet";
                _lastSonarrPresenceWarmupStatus = result.SonarrPresenceWarmupStatus ?? "Nicht gemeldet";
                _lastLidarrPresenceWarmupStatus = result.LidarrPresenceWarmupStatus ?? "Nicht gemeldet";
                _lastCompletedUtc = DateTime.UtcNow;
                _lastState = result.Success
                    ? "SMD-Suche abgeschlossen; Channel-Ergebnisse sind aktualisiert"
                    : "SMD-Suche mit Teilfehler abgeschlossen; verfügbare Channel-Ergebnisse sind aktualisiert";
            }

            _logger.LogInformation(
                "SMD-GATEWAY: Globale SMD-Suche abgeschlossen | Term={Term} | GesamtMs={TotalMs} | Radarr={Radarr} ({RadarrMs}ms) | Sonarr={Sonarr} ({SonarrMs}ms) | Lidarr={Lidarr} ({LidarrMs}ms)",
                term, result.TotalDurationMilliseconds, result.RadarrStatus, result.RadarrDurationMilliseconds,
                result.SonarrStatus, result.SonarrDurationMilliseconds, result.LidarrStatus, result.LidarrDurationMilliseconds);
        }
        catch (Exception ex)
        {
            SetState("SMD-Suche fehlgeschlagen: " + ex.GetType().Name,
                "Gateway-Fehler: " + ex.GetType().Name, "Gateway-Fehler: " + ex.GetType().Name, "Gateway-Fehler: " + ex.GetType().Name);
            _logger.LogError(ex, "SMD-GATEWAY: Hintergrund-SMD-Suche unerwartet fehlgeschlagen | Term={Term}", term);
        }
        finally
        {
            if (gateAcquired)
                _smdSearchGate.Release();
        }
    }

    private async Task TryRecordFavoriteOriginAsync(HttpContext context)
    {
        try
        {
            var segments = (context.Request.Path.Value ?? string.Empty)
                .Split('/', StringSplitOptions.RemoveEmptyEntries);
            var usersIndex = Array.FindIndex(segments, value =>
                string.Equals(value, "Users", StringComparison.OrdinalIgnoreCase));
            if (usersIndex < 0 || usersIndex + 3 >= segments.Length ||
                !string.Equals(segments[usersIndex + 2], "FavoriteItems", StringComparison.OrdinalIgnoreCase) ||
                usersIndex + 4 != segments.Length)
                return;

            if (!Guid.TryParse(segments[usersIndex + 1], out var userId) ||
                !long.TryParse(segments[usersIndex + 3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var itemId) ||
                itemId <= 0)
                return;

            var deviceId = GetHeaderOrQueryValue(context.Request, "X-Emby-Device-Id");
            if (string.IsNullOrWhiteSpace(deviceId))
                deviceId = GetHeaderOrQueryValue(context.Request, "X-MediaBrowser-Device-Id");
            var client = GetHeaderOrQueryValue(context.Request, "X-Emby-Client")
                ?? GetHeaderOrQueryValue(context.Request, "X-MediaBrowser-Client");
            var deviceName = GetHeaderOrQueryValue(context.Request, "X-Emby-Device-Name")
                ?? GetHeaderOrQueryValue(context.Request, "X-MediaBrowser-Device-Name");
            var token = GetEmbyUserToken(context.Request, out _);

            if (string.IsNullOrWhiteSpace(deviceId) || string.IsNullOrWhiteSpace(token))
            {
                _logger.LogDebug("SMD-GATEWAY: Favoriten-Ursprung nicht erfasst; Geräte-ID oder Emby-Token fehlt.");
                Interlocked.Increment(ref _notificationOriginRecordFailures);
                return;
            }

            var query = "?UserId=" + Uri.EscapeDataString(userId.ToString("D")) +
                "&ItemId=" + itemId.ToString(CultureInfo.InvariantCulture) +
                "&DeviceId=" + Uri.EscapeDataString(deviceId.Trim()) +
                "&Client=" + Uri.EscapeDataString(client ?? string.Empty) +
                "&DeviceName=" + Uri.EscapeDataString(deviceName ?? string.Empty);
            using var request = new HttpRequestMessage(HttpMethod.Post, _embyOrigin + "/emby/SMD/NotificationOrigin" + query);
            request.Headers.TryAddWithoutValidation("X-Emby-Token", token);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
            timeout.CancelAfter(TimeSpan.FromSeconds(2));
            var clientHttp = _httpClientFactory.CreateClient("EmbyInternal");
            using var response = await clientHttp.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token)
                .ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                Interlocked.Increment(ref _notificationOriginRecordFailures);
                _logger.LogWarning("SMD-GATEWAY: Favoriten-Ursprung konnte nicht registriert werden | HTTP={StatusCode}",
                    (int)response.StatusCode);
                return;
            }

            Interlocked.Increment(ref _notificationOriginsRecorded);
            _logger.LogDebug("SMD-GATEWAY: Favoriten-Ursprung registriert | Client={Client} | Gerät={DeviceName} | ItemId={ItemId}",
                client ?? "unbekannt", deviceName ?? "unbekannt", itemId);
        }
        catch (OperationCanceledException)
        {
            Interlocked.Increment(ref _notificationOriginRecordFailures);
            _logger.LogDebug("SMD-GATEWAY: Zeitüberschreitung beim Registrieren des Favoriten-Ursprungs; Favoritenaktion wird normal weitergeleitet.");
        }
        catch (Exception ex)
        {
            Interlocked.Increment(ref _notificationOriginRecordFailures);
            _logger.LogWarning(ex, "SMD-GATEWAY: Favoriten-Ursprung konnte nicht registriert werden; Favoritenaktion wird normal weitergeleitet.");
        }
    }

    private static string? GetHeaderOrQueryValue(HttpRequest request, string key)
    {
        var header = request.Headers[key].FirstOrDefault();
        return !string.IsNullOrWhiteSpace(header) ? header : GetQueryValueIgnoreCase(request, key);
    }

    private void CancelPendingDebounce(string reason)
    {
        CancellationTokenSource? pending;
        lock (_debounceLock)
        {
            pending = _pendingDebounceCts;
            _pendingDebounceCts = null;
            if (pending != null)
                Interlocked.Increment(ref _generation);
        }

        if (pending != null)
        {
            try { pending.Cancel(); }
            catch (ObjectDisposedException) { }
            _logger.LogDebug("SMD-GATEWAY: Ausstehende globale SMD-Suche verworfen | Grund={Reason}", reason);
        }
    }

    private static bool IsScopedSearch(HttpRequest request)
    {
        var path = request.Path.Value ?? string.Empty;
        if (path.IndexOf("/Sections/", StringComparison.OrdinalIgnoreCase) >= 0)
            return true;

        var scopedKeys = new[] { "ParentId", "ParentIds", "AncestorIds", "CollectionId", "SectionId" };
        foreach (var key in scopedKeys)
        {
            var value = GetQueryValueIgnoreCase(request, key);
            if (!string.IsNullOrWhiteSpace(value))
                return true;
        }
        return false;
    }

    private sealed class GlobalSearchResult
    {
        public bool Success { get; set; }
        public string RadarrStatus { get; set; } = "Nicht ausgeführt";
        public string SonarrStatus { get; set; } = "Nicht ausgeführt";
        public string LidarrStatus { get; set; } = "Nicht ausgeführt";
        public long TotalDurationMilliseconds { get; set; }
        public long RadarrDurationMilliseconds { get; set; }
        public long SonarrDurationMilliseconds { get; set; }
        public long LidarrDurationMilliseconds { get; set; }
        public long RadarrRefreshWaitMilliseconds { get; set; }
        public long SonarrRefreshWaitMilliseconds { get; set; }
        public long LidarrRefreshWaitMilliseconds { get; set; }
        public long RadarrRefreshDurationMilliseconds { get; set; }
        public long SonarrRefreshDurationMilliseconds { get; set; }
        public long LidarrRefreshDurationMilliseconds { get; set; }
        public long RadarrPresenceWarmupDurationMilliseconds { get; set; }
        public long SonarrPresenceWarmupDurationMilliseconds { get; set; }
        public long LidarrPresenceWarmupDurationMilliseconds { get; set; }
        public string RadarrPresenceWarmupStatus { get; set; } = "Nicht gemeldet";
        public string SonarrPresenceWarmupStatus { get; set; } = "Nicht gemeldet";
        public string LidarrPresenceWarmupStatus { get; set; } = "Nicht gemeldet";
    }

    private async Task<GlobalSearchResult> InvokeGlobalSmdSearchAsync(string term, string token)
    {
        var result = new GlobalSearchResult();
        var encodedTerm = Uri.EscapeDataString(term);
        var path = "/emby/SMD/Search/Global?Term=" + encodedTerm;

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, _embyOrigin + path);
            request.Headers.TryAddWithoutValidation("X-Emby-Token", token);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            var client = _httpClientFactory.CreateClient("EmbyInternal");
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseContentRead, CancellationToken.None).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(CancellationToken.None).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                var status = "HTTP " + (int)response.StatusCode + " " + response.ReasonPhrase;
                result.RadarrStatus = status;
                result.SonarrStatus = status;
                result.LidarrStatus = status;
                _logger.LogWarning("SMD-GATEWAY: Globaler SMD-Endpunkt antwortete mit {Status}. Die normale Emby-Suche wird trotzdem fortgesetzt.", status);
                return result;
            }

            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            var radarrBaseStatus = ReadJsonString(root, "RadarrStatus", "radarrStatus") ?? "Nicht gemeldet";
            var sonarrBaseStatus = ReadJsonString(root, "SonarrStatus", "sonarrStatus") ?? "Nicht gemeldet";
            var lidarrBaseStatus = ReadJsonString(root, "LidarrStatus", "lidarrStatus") ?? "Nicht gemeldet";
            var radarrCount = ReadJsonInt32(root, "RadarrResultCount", "radarrResultCount");
            var sonarrCount = ReadJsonInt32(root, "SonarrResultCount", "sonarrResultCount");
            var lidarrCount = ReadJsonInt32(root, "LidarrResultCount", "lidarrResultCount");
            var radarrRefresh = ReadJsonBoolean(root, "RadarrChannelRefreshTriggered", "radarrChannelRefreshTriggered");
            var sonarrRefresh = ReadJsonBoolean(root, "SonarrChannelRefreshTriggered", "sonarrChannelRefreshTriggered");
            var lidarrRefresh = ReadJsonBoolean(root, "LidarrChannelRefreshTriggered", "lidarrChannelRefreshTriggered");
            result.RadarrStatus = FormatProviderStatus(radarrBaseStatus, radarrCount, radarrRefresh);
            result.SonarrStatus = FormatProviderStatus(sonarrBaseStatus, sonarrCount, sonarrRefresh);
            result.LidarrStatus = FormatProviderStatus(lidarrBaseStatus, lidarrCount, lidarrRefresh);
            result.TotalDurationMilliseconds = ReadJsonInt64(root, "DurationMilliseconds", "durationMilliseconds");
            result.RadarrDurationMilliseconds = ReadJsonInt64(root, "RadarrDurationMilliseconds", "radarrDurationMilliseconds");
            result.SonarrDurationMilliseconds = ReadJsonInt64(root, "SonarrDurationMilliseconds", "sonarrDurationMilliseconds");
            result.LidarrDurationMilliseconds = ReadJsonInt64(root, "LidarrDurationMilliseconds", "lidarrDurationMilliseconds");
            result.RadarrRefreshWaitMilliseconds = ReadJsonInt64(root, "RadarrRefreshWaitMilliseconds", "radarrRefreshWaitMilliseconds");
            result.SonarrRefreshWaitMilliseconds = ReadJsonInt64(root, "SonarrRefreshWaitMilliseconds", "sonarrRefreshWaitMilliseconds");
            result.LidarrRefreshWaitMilliseconds = ReadJsonInt64(root, "LidarrRefreshWaitMilliseconds", "lidarrRefreshWaitMilliseconds");
            result.RadarrRefreshDurationMilliseconds = ReadJsonInt64(root, "RadarrRefreshDurationMilliseconds", "radarrRefreshDurationMilliseconds");
            result.SonarrRefreshDurationMilliseconds = ReadJsonInt64(root, "SonarrRefreshDurationMilliseconds", "sonarrRefreshDurationMilliseconds");
            result.LidarrRefreshDurationMilliseconds = ReadJsonInt64(root, "LidarrRefreshDurationMilliseconds", "lidarrRefreshDurationMilliseconds");
            result.RadarrPresenceWarmupDurationMilliseconds = ReadJsonInt64(root, "RadarrPresenceWarmupDurationMilliseconds", "radarrPresenceWarmupDurationMilliseconds");
            result.SonarrPresenceWarmupDurationMilliseconds = ReadJsonInt64(root, "SonarrPresenceWarmupDurationMilliseconds", "sonarrPresenceWarmupDurationMilliseconds");
            result.LidarrPresenceWarmupDurationMilliseconds = ReadJsonInt64(root, "LidarrPresenceWarmupDurationMilliseconds", "lidarrPresenceWarmupDurationMilliseconds");
            result.RadarrPresenceWarmupStatus = ReadJsonString(root, "RadarrPresenceWarmupStatus", "radarrPresenceWarmupStatus") ?? "Nicht gemeldet";
            result.SonarrPresenceWarmupStatus = ReadJsonString(root, "SonarrPresenceWarmupStatus", "sonarrPresenceWarmupStatus") ?? "Nicht gemeldet";
            result.LidarrPresenceWarmupStatus = ReadJsonString(root, "LidarrPresenceWarmupStatus", "lidarrPresenceWarmupStatus") ?? "Nicht gemeldet";
            var completed = ReadJsonBoolean(root, "Completed", "completed");
            result.Success = completed
                && !radarrBaseStatus.StartsWith("Fehler", StringComparison.OrdinalIgnoreCase)
                && !sonarrBaseStatus.StartsWith("Fehler", StringComparison.OrdinalIgnoreCase)
                && !lidarrBaseStatus.StartsWith("Fehler", StringComparison.OrdinalIgnoreCase);
            return result;
        }
        catch (Exception ex)
        {
            result.RadarrStatus = "Gateway-Fehler: " + ex.GetType().Name;
            result.SonarrStatus = "Gateway-Fehler: " + ex.GetType().Name;
            result.LidarrStatus = "Gateway-Fehler: " + ex.GetType().Name;
            _logger.LogWarning(ex, "SMD-GATEWAY: Globaler SMD-Suchaufruf fehlgeschlagen. Die normale Emby-Suche wird trotzdem fortgesetzt.");
            return result;
        }
    }

    private static string? ReadJsonString(JsonElement root, string firstName, string secondName)
    {
        if (TryGetPropertyIgnoreCase(root, firstName, out var value) || TryGetPropertyIgnoreCase(root, secondName, out value))
            return value.ValueKind == JsonValueKind.String ? value.GetString() : value.ToString();
        return null;
    }

    private static string FormatProviderStatus(string status, int count, bool refreshTriggered)
    {
        if (string.IsNullOrWhiteSpace(status)) return "Nicht gemeldet";
        if (status.StartsWith("Fehler", StringComparison.OrdinalIgnoreCase)) return status;
        if (status.Equals("Nicht aktiviert", StringComparison.OrdinalIgnoreCase)) return status;
        return status + " – Treffer=" + count + "; ChannelRefresh=" + refreshTriggered;
    }

    private static int ReadJsonInt32(JsonElement root, string firstName, string secondName)
    {
        var value = ReadJsonInt64(root, firstName, secondName);
        return value > int.MaxValue ? int.MaxValue : value < int.MinValue ? int.MinValue : (int)value;
    }

    private static long ReadJsonInt64(JsonElement root, string firstName, string secondName)
    {
        if (TryGetPropertyIgnoreCase(root, firstName, out var value) || TryGetPropertyIgnoreCase(root, secondName, out value))
        {
            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number)) return number;
            return long.TryParse(value.ToString(), out var parsed) ? parsed : 0;
        }
        return 0;
    }

    private static bool ReadJsonBoolean(JsonElement root, string firstName, string secondName)
    {
        if (TryGetPropertyIgnoreCase(root, firstName, out var value) || TryGetPropertyIgnoreCase(root, secondName, out value))
        {
            if (value.ValueKind == JsonValueKind.True) return true;
            if (value.ValueKind == JsonValueKind.False) return false;
            return bool.TryParse(value.ToString(), out var parsed) && parsed;
        }
        return false;
    }

    private static bool TryGetPropertyIgnoreCase(JsonElement element, string name, out JsonElement value)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }
        value = default;
        return false;
    }

    public void RecordProxyCompletion(HttpContext context, long totalDurationMilliseconds, long embyResponseDurationMilliseconds)
    {
        if (!context.Items.ContainsKey(SearchTimingItemKey))
            return;

        lock (_stateLock)
        {
            _lastTotalSearchRequestDurationMilliseconds = Math.Max(0, totalDurationMilliseconds);
            _lastEmbyResponseDurationMilliseconds = Math.Max(0, embyResponseDurationMilliseconds);
            _lastEmbyResponseStatusCode = context.Response.StatusCode;
        }
    }

    public object GetStatus()
    {
        lock (_stateLock)
        {
            return new
            {
                Component = "SMD.SearchGateway",
                Version = "0.9.0",
                LastTokenSource = _lastTokenSource,
                LastRequestPath = _lastRequestPath,
                LastHasEmbyTokenHeader = _lastHasEmbyTokenHeader,
                LastHasMediaBrowserTokenHeader = _lastHasMediaBrowserTokenHeader,
                LastHasEmbyTokenQuery = _lastHasEmbyTokenQuery,
                LastHasMediaBrowserTokenQuery = _lastHasMediaBrowserTokenQuery,
                LastHasApiKeyQuery = _lastHasApiKeyQuery,
                LastHasAuthorizationHeader = _lastHasAuthorizationHeader,
                LastHasCookieHeader = _lastHasCookieHeader,
                LastSearchScope = _lastSearchScope,
                EmbyOrigin = _embyOrigin,
                InterceptedSearchRequests = _interceptedRequests,
                SkippedScopedSearchRequests = _skippedScopedRequests,
                TriggeredSmdSearches = _triggeredSearches,
                SupersededDebounceRequests = _supersededDebounceRequests,
                SmdWaitFallbacks = _smdWaitFallbacks,
                MaximumSmdWaitMilliseconds = _options.MaximumSmdWaitMilliseconds,
                NotificationOriginsRecorded = _notificationOriginsRecorded,
                NotificationOriginRecordFailures = _notificationOriginRecordFailures,
                LastSearchTerm = _lastTerm,
                LastState = _lastState,
                LastRadarr = _lastRadarr,
                LastSonarr = _lastSonarr,
                LastLidarr = _lastLidarr,
                LastRequestUtc = _lastRequestUtc,
                LastCompletedUtc = _lastCompletedUtc,
                LastDebounceWaitMilliseconds = _lastDebounceWaitMilliseconds,
                LastSmdDurationMilliseconds = _lastSmdDurationMilliseconds,
                LastTotalSearchRequestDurationMilliseconds = _lastTotalSearchRequestDurationMilliseconds,
                LastEmbyResponseDurationMilliseconds = _lastEmbyResponseDurationMilliseconds,
                LastEmbyResponseStatusCode = _lastEmbyResponseStatusCode,
                LastRadarrDurationMilliseconds = _lastRadarrDurationMilliseconds,
                LastSonarrDurationMilliseconds = _lastSonarrDurationMilliseconds,
                LastLidarrDurationMilliseconds = _lastLidarrDurationMilliseconds,
                LastRadarrRefreshWaitMilliseconds = _lastRadarrRefreshWaitMilliseconds,
                LastSonarrRefreshWaitMilliseconds = _lastSonarrRefreshWaitMilliseconds,
                LastLidarrRefreshWaitMilliseconds = _lastLidarrRefreshWaitMilliseconds,
                LastRadarrRefreshDurationMilliseconds = _lastRadarrRefreshDurationMilliseconds,
                LastSonarrRefreshDurationMilliseconds = _lastSonarrRefreshDurationMilliseconds,
                LastLidarrRefreshDurationMilliseconds = _lastLidarrRefreshDurationMilliseconds,
                LastRadarrPresenceWarmupDurationMilliseconds = _lastRadarrPresenceWarmupDurationMilliseconds,
                LastSonarrPresenceWarmupDurationMilliseconds = _lastSonarrPresenceWarmupDurationMilliseconds,
                LastLidarrPresenceWarmupDurationMilliseconds = _lastLidarrPresenceWarmupDurationMilliseconds,
                LastRadarrPresenceWarmupStatus = _lastRadarrPresenceWarmupStatus,
                LastSonarrPresenceWarmupStatus = _lastSonarrPresenceWarmupStatus,
                LastLidarrPresenceWarmupStatus = _lastLidarrPresenceWarmupStatus,
                DebounceMilliseconds = _options.DebounceMilliseconds,
                DuplicateWindowSeconds = _options.DuplicateWindowSeconds
            };
        }
    }

    private void SetState(string state, string? radarr, string? sonarr, string? lidarr = null)
    {
        lock (_stateLock)
        {
            _lastState = state;
            if (radarr != null) _lastRadarr = radarr;
            if (sonarr != null) _lastSonarr = sonarr;
            if (lidarr != null) _lastLidarr = lidarr;
        }
    }

    private static string? GetEmbyUserToken(HttpRequest request, out string source)
    {
        source = "Nicht gefunden";

        var token = request.Headers["X-Emby-Token"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(token)) { source = "Header X-Emby-Token"; return token; }

        token = request.Headers["X-MediaBrowser-Token"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(token)) { source = "Header X-MediaBrowser-Token"; return token; }

        token = GetQueryValueIgnoreCase(request, "X-Emby-Token");
        if (!string.IsNullOrWhiteSpace(token)) { source = "Query X-Emby-Token"; return token; }

        token = GetQueryValueIgnoreCase(request, "X-MediaBrowser-Token");
        if (!string.IsNullOrWhiteSpace(token)) { source = "Query X-MediaBrowser-Token"; return token; }

        var authorization = request.Headers["X-Emby-Authorization"].FirstOrDefault()
            ?? request.Headers["Authorization"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(authorization))
        {
            var match = Regex.Match(
                authorization,
                "(?:^|[,;\\s])Token\\s*=\\s*(?:\\\"(?<quoted>[^\\\"]+)\\\"|(?<plain>[^,;\\s]+))",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (match.Success)
            {
                var value = match.Groups["quoted"].Success ? match.Groups["quoted"].Value : match.Groups["plain"].Value;
                if (!string.IsNullOrWhiteSpace(value)) { source = "Authorization Token"; return value; }
            }
        }

        return null;
    }

    private static string? GetQueryValueIgnoreCase(HttpRequest request, string key)
    {
        foreach (var pair in request.Query)
        {
            if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase))
                return pair.Value.FirstOrDefault();
        }
        return null;
    }
}
