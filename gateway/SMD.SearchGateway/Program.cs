using System.Diagnostics;
using System.Net;
using System.Net.WebSockets;
using Microsoft.AspNetCore.Http;
using SMD.SearchGateway;
using Yarp.ReverseProxy.Configuration;

var builder = WebApplication.CreateBuilder(args);

// Never log full YARP proxy URLs at Information level: Emby Web may include
// X-Emby-Token in query strings. Keep proxy diagnostics free of credential URLs.
builder.Logging.AddFilter("Yarp.ReverseProxy", LogLevel.Critical);

var listenerUrl = builder.Configuration["Urls"] ?? "http://*:8096";
builder.WebHost.UseUrls(listenerUrl);

builder.Services.Configure<GatewayOptions>(builder.Configuration.GetSection("SmdGateway"));
builder.Services.AddHttpClient("EmbyInternal", client =>
{
    // A complete Radarr + Sonarr + Lidarr search may require multiple API lookups and channel refreshes.
    // Keep the internal call alive even if a TV client cancels an intermediate search request.
    client.Timeout = TimeSpan.FromSeconds(150);
});
builder.Services.AddSingleton<SearchInterceptor>();
builder.Services.AddSingleton<SystemInfoResponseProxy>();
builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

var app = builder.Build();

// The Gateway is the public Emby HTTP entry point as well as the LAN entry point.
// Do not restrict client addresses here: Emby Connect and remote Emby clients arrive
// with public IPv4/IPv6 addresses. Authentication and authorization remain Emby's job.
// The diagnostic status endpoint below remains explicitly loopback-only.

// YARP supports WebSocket proxying; the middleware enables the server-side upgrade path.
app.UseWebSockets(new WebSocketOptions
{
    KeepAliveInterval = TimeSpan.FromSeconds(120)
});

app.MapGet("/__smdgateway/health", () => Results.Json(new
{
    Status = "ok",
    Component = "SMD.SearchGateway",
    Version = "0.9.0"
}));

app.MapGet("/__smdgateway/status", (HttpContext context, SearchInterceptor interceptor) =>
{
    // Detailed diagnostics may contain search terms and are therefore restricted to loopback.
    if (context.Connection.RemoteIpAddress is null || !IPAddress.IsLoopback(context.Connection.RemoteIpAddress))
        return Results.StatusCode(StatusCodes.Status403Forbidden);
    return Results.Json(interceptor.GetStatus());
});

// Emby reports its internal HTTP/WebSocket ports in the authenticated System/Info
// payload. Clients must continue to use the Gateway client port, never the private
// backend. This small JSON endpoint is proxied separately and only those port fields
// plus backend-port LocalAddress URLs are rewritten.
app.Use(async (context, next) =>
{
    var systemInfoProxy = context.RequestServices.GetRequiredService<SystemInfoResponseProxy>();
    if (await systemInfoProxy.TryHandleAsync(context))
        return;

    await next();
});

// Inspect and, when applicable, enrich only normal Emby global item-search requests.
// All requests are still forwarded unchanged after this middleware completes.
app.Use(async (context, next) =>
{
    var interceptor = context.RequestServices.GetRequiredService<SearchInterceptor>();
    var totalTimer = Stopwatch.StartNew();
    await interceptor.BeforeProxyAsync(context);

    // Time the actual upstream Emby search independently from SMD work. This lets
    // diagnostics distinguish slow Emby library search from SMD lookup/refresh time.
    var embyTimer = Stopwatch.StartNew();
    try
    {
        await next();
    }
    finally
    {
        embyTimer.Stop();
        totalTimer.Stop();
        interceptor.RecordProxyCompletion(
            context,
            totalTimer.ElapsedMilliseconds,
            embyTimer.ElapsedMilliseconds);
    }
});

app.MapReverseProxy();

app.Logger.LogInformation(
    "SMD Search Gateway 0.9.0 started. Emby destination: {Destination}; local listener: {Listener}",
    builder.Configuration["ReverseProxy:Clusters:emby:Destinations:emby-local:Address"],
    listenerUrl);

app.Run();
