using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace SMD.SearchGateway;

/// <summary>
/// Proxies Emby's authenticated /System/Info response and rewrites the advertised
/// HTTP/WebSocket client ports to the Gateway port. Emby itself listens only on the
/// internal backend port, so advertising that port would allow clients to bypass SMD.
/// This is deliberately limited to a small JSON response; all other traffic remains
/// on the normal YARP streaming path.
/// </summary>
public sealed class SystemInfoResponseProxy
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<SystemInfoResponseProxy> _logger;
    private readonly string _embyOrigin;
    private readonly int _clientPort;
    private readonly int _backendPort;

    public SystemInfoResponseProxy(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        IOptions<GatewayOptions> options,
        ILogger<SystemInfoResponseProxy> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
        var destination = configuration["ReverseProxy:Clusters:emby:Destinations:emby-local:Address"];
        if (!Uri.TryCreate(destination, UriKind.Absolute, out var destinationUri))
            throw new InvalidOperationException("Die Emby-Zieladresse für SystemInfo ist ungültig.");
        _embyOrigin = destinationUri.GetLeftPart(UriPartial.Authority).TrimEnd('/');
        _clientPort = options.Value.ClientHttpPort > 0 ? options.Value.ClientHttpPort : 8096;
        _backendPort = options.Value.BackendHttpPort > 0 ? options.Value.BackendHttpPort : 8097;
    }

    public async Task<bool> TryHandleAsync(HttpContext context)
    {
        if (!HttpMethods.IsGet(context.Request.Method) || !IsAuthenticatedSystemInfoPath(context.Request.Path))
            return false;

        var target = _embyOrigin + context.Request.Path + context.Request.QueryString;
        using var upstreamRequest = new HttpRequestMessage(HttpMethod.Get, target);
        CopyRequestHeaders(context.Request, upstreamRequest);
        AddForwardedHeaders(context, upstreamRequest);

        try
        {
            var client = _httpClientFactory.CreateClient("EmbyInternal");
            using var upstreamResponse = await client.SendAsync(
                upstreamRequest,
                HttpCompletionOption.ResponseContentRead,
                context.RequestAborted).ConfigureAwait(false);

            var body = await upstreamResponse.Content.ReadAsByteArrayAsync(context.RequestAborted).ConfigureAwait(false);
            var contentType = upstreamResponse.Content.Headers.ContentType?.MediaType;
            var contentEncoding = upstreamResponse.Content.Headers.ContentEncoding;

            var bodyRewritten = false;
            if (upstreamResponse.IsSuccessStatusCode &&
                body.Length > 0 &&
                contentEncoding.Count == 0 &&
                IsJsonContent(contentType))
            {
                body = RewriteSystemInfo(body, out bodyRewritten);
            }

            context.Response.StatusCode = (int)upstreamResponse.StatusCode;
            CopyResponseHeaders(upstreamResponse, context.Response, bodyRewritten);
            if (bodyRewritten)
                context.Response.ContentType = "application/json; charset=utf-8";
            context.Response.ContentLength = body.Length;
            if (body.Length > 0)
                await context.Response.Body.WriteAsync(body, context.RequestAborted).ConfigureAwait(false);

            return true;
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "SMD-GATEWAY: SystemInfo konnte nicht über das interne Emby-Backend geladen werden.");
            if (!context.Response.HasStarted)
            {
                context.Response.StatusCode = StatusCodes.Status502BadGateway;
                context.Response.ContentType = "text/plain; charset=utf-8";
                await context.Response.WriteAsync("Emby SystemInfo ist über den SMD Gateway momentan nicht erreichbar.", context.RequestAborted)
                    .ConfigureAwait(false);
            }
            return true;
        }
    }

    private byte[] RewriteSystemInfo(byte[] source, out bool rewritten)
    {
        rewritten = false;
        try
        {
            var node = JsonNode.Parse(source);
            if (node is not JsonObject root)
                return source;

            var changed = false;
            changed |= SetExistingInteger(root, "HttpServerPortNumber", _clientPort);
            changed |= SetExistingInteger(root, "WebSocketPortNumber", _clientPort);
            changed |= RewriteAddressProperty(root, "LocalAddress");
            changed |= RewriteAddressArray(root, "LocalAddresses");

            if (!changed)
                return source;

            var output = Encoding.UTF8.GetBytes(root.ToJsonString(new JsonSerializerOptions
            {
                WriteIndented = false
            }));
            rewritten = true;
            return output;
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "SMD-GATEWAY: SystemInfo-Antwort war kein gültiges JSON; Antwort wird unverändert durchgereicht.");
            return source;
        }
    }

    private bool SetExistingInteger(JsonObject root, string propertyName, int value)
    {
        var key = FindKey(root, propertyName);
        if (key is null || root[key] is not JsonValue current || !current.TryGetValue<int>(out var currentValue))
            return false;

        // Only rewrite the expected migrated backend port. Do not overwrite a disabled
        // WebSocket port or an administrator's unrelated custom port configuration.
        if (currentValue != _backendPort || currentValue == value)
            return false;

        root[key] = JsonValue.Create(value);
        return true;
    }

    private bool RewriteAddressProperty(JsonObject root, string propertyName)
    {
        var key = FindKey(root, propertyName);
        if (key is null || root[key] is not JsonValue value || !value.TryGetValue<string>(out var address))
            return false;
        var rewritten = RewriteAddress(address);
        if (string.Equals(address, rewritten, StringComparison.Ordinal))
            return false;
        root[key] = JsonValue.Create(rewritten);
        return true;
    }

    private bool RewriteAddressArray(JsonObject root, string propertyName)
    {
        var key = FindKey(root, propertyName);
        if (key is null || root[key] is not JsonArray array)
            return false;

        var changed = false;
        for (var index = 0; index < array.Count; index++)
        {
            if (array[index] is not JsonValue value || !value.TryGetValue<string>(out var address))
                continue;
            var rewritten = RewriteAddress(address);
            if (!string.Equals(address, rewritten, StringComparison.Ordinal))
            {
                array[index] = JsonValue.Create(rewritten);
                changed = true;
            }
        }
        return changed;
    }

    private string RewriteAddress(string address)
    {
        if (string.IsNullOrWhiteSpace(address) || !Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Port != _backendPort)
            return address;
        var builder = new UriBuilder(uri) { Port = _clientPort };
        return builder.Uri.ToString().TrimEnd('/');
    }

    private static string? FindKey(JsonObject root, string propertyName)
    {
        foreach (var pair in root)
        {
            if (string.Equals(pair.Key, propertyName, StringComparison.OrdinalIgnoreCase))
                return pair.Key;
        }
        return null;
    }

    private static bool IsAuthenticatedSystemInfoPath(PathString path)
    {
        var value = path.Value ?? string.Empty;
        return value.EndsWith("/System/Info", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "/System/Info", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsJsonContent(string? mediaType) =>
        !string.IsNullOrWhiteSpace(mediaType) &&
        (mediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase) ||
         mediaType.EndsWith("+json", StringComparison.OrdinalIgnoreCase));

    private static void CopyRequestHeaders(HttpRequest source, HttpRequestMessage target)
    {
        var hopByHop = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Host", "Connection", "Keep-Alive", "Proxy-Authenticate", "Proxy-Authorization",
            "TE", "Trailer", "Transfer-Encoding", "Upgrade", "Accept-Encoding",
            "X-Forwarded-For", "X-Forwarded-Proto", "X-Forwarded-Host"
        };

        foreach (var header in source.Headers)
        {
            if (hopByHop.Contains(header.Key))
                continue;
            target.Headers.TryAddWithoutValidation(header.Key, header.Value.ToArray());
        }
    }

    private static void AddForwardedHeaders(HttpContext context, HttpRequestMessage target)
    {
        var remoteIp = context.Connection.RemoteIpAddress;
        if (remoteIp is not null)
            target.Headers.TryAddWithoutValidation("X-Forwarded-For", remoteIp.ToString());
        target.Headers.TryAddWithoutValidation("X-Forwarded-Proto", context.Request.Scheme);
        target.Headers.TryAddWithoutValidation("X-Forwarded-Host", context.Request.Host.Value);
    }

    private static void CopyResponseHeaders(HttpResponseMessage source, HttpResponse target, bool bodyRewritten)
    {
        target.Headers.Clear();
        var hopByHop = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Connection", "Keep-Alive", "Proxy-Authenticate", "Proxy-Authorization",
            "TE", "Trailer", "Transfer-Encoding", "Upgrade", "Content-Length"
        };

        // RFC 9110: headers named by Connection are hop-by-hop too.
        foreach (var connectionValue in source.Headers.Connection)
        {
            foreach (var token in connectionValue.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                hopByHop.Add(token);
        }

        foreach (var header in source.Headers)
        {
            if (hopByHop.Contains(header.Key) ||
                (bodyRewritten && (string.Equals(header.Key, "ETag", StringComparison.OrdinalIgnoreCase) ||
                                   string.Equals(header.Key, "Content-MD5", StringComparison.OrdinalIgnoreCase))))
                continue;
            target.Headers[header.Key] = header.Value.ToArray();
        }

        foreach (var header in source.Content.Headers)
        {
            if (hopByHop.Contains(header.Key) ||
                (bodyRewritten && (string.Equals(header.Key, "Content-Encoding", StringComparison.OrdinalIgnoreCase) ||
                                   string.Equals(header.Key, "ETag", StringComparison.OrdinalIgnoreCase) ||
                                   string.Equals(header.Key, "Content-MD5", StringComparison.OrdinalIgnoreCase))))
                continue;
            target.Headers[header.Key] = header.Value.ToArray();
        }
    }
}
