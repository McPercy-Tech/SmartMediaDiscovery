using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using MediaBrowser.Controller.Api;
using MediaBrowser.Controller.Net;
using MediaBrowser.Model.Services;

namespace SmartMediaDiscovery.ChannelPoC
{
    [Route("/SMD/Artwork/{Asset}", "GET")]
    public sealed class GetSmdArtworkRequest : IReturn<byte[]>
    {
        public string Asset { get; set; }
    }

    /// <summary>
    /// Serves only known, embedded SMD PNG assets. No filesystem paths or arbitrary
    /// resource names are accepted. Authentication is intentionally omitted because
    /// Emby's own image downloader fetches ChannelItemInfo.ImageUrl server-side.
    /// </summary>
    [Unauthenticated]
    public sealed class SmdArtworkService : BaseApiService, IHasResultFactory
    {
        private static readonly IDictionary<string, string> ResponseHeaders =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Cache-Control"] = "public, max-age=31536000, immutable"
            };

        public object Get(GetSmdArtworkRequest request)
        {
            var asset = request == null ? null : request.Asset;
            string resourceName;
            if (!SmdArtworkAssets.TryGetResourceName(asset, out resourceName))
                throw GetFileNotFoundException("SMD artwork asset not found");

            var stream = typeof(SmdArtworkService).Assembly.GetManifestResourceStream(resourceName);
            if (stream == null)
                throw GetFileNotFoundException("Embedded SMD artwork resource not found: " + resourceName);

            var length = stream.CanSeek ? stream.Length : -1;
            if (Logger != null)
                Logger.Info("SMD-ARTWORK-ENDPOINT: PNG ausgeliefert | Asset={0} | Bytes={1}", asset, length);

            return ResultFactory.GetResult(Request, stream, "image/png", ResponseHeaders);
        }
    }

    internal static class SmdArtworkAssets
    {
        private static readonly IDictionary<string, string> Resources =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["smd-fallback-poster.png"] = "SmartMediaDiscovery.ChannelPoC.Assets.smd-fallback-poster.png",
                ["smd-fallback-photo.png"] = "SmartMediaDiscovery.ChannelPoC.Assets.smd-fallback-photo.png",
                ["about-smd.png"] = "SmartMediaDiscovery.ChannelPoC.Assets.about-smd.png",
                ["nav-filme.png"] = "SmartMediaDiscovery.ChannelPoC.Assets.nav-filme.png",
                ["nav-serien.png"] = "SmartMediaDiscovery.ChannelPoC.Assets.nav-serien.png",
                ["nav-filme-serien.png"] = "SmartMediaDiscovery.ChannelPoC.Assets.nav-filme-serien.png",
                ["nav-musik.png"] = "SmartMediaDiscovery.ChannelPoC.Assets.nav-musik.png",
                ["nav-benachrichtigungen.png"] = "SmartMediaDiscovery.ChannelPoC.Assets.nav-benachrichtigungen.png",
                ["nav-suche.png"] = "SmartMediaDiscovery.ChannelPoC.Assets.nav-suche.png",
                ["nav-sonstige-listen.png"] = "SmartMediaDiscovery.ChannelPoC.Assets.nav-sonstige-listen.png",
                ["nav-mdblist.png"] = "SmartMediaDiscovery.ChannelPoC.Assets.nav-mdblist.png",
                ["help-settings.png"] = "SmartMediaDiscovery.ChannelPoC.Assets.help-settings.png",
                ["help-movies.png"] = "SmartMediaDiscovery.ChannelPoC.Assets.help-movies.png",
                ["help-series.png"] = "SmartMediaDiscovery.ChannelPoC.Assets.help-series.png",
                ["help-music.png"] = "SmartMediaDiscovery.ChannelPoC.Assets.help-music.png",
                ["help-mixed.png"] = "SmartMediaDiscovery.ChannelPoC.Assets.help-mixed.png",
                ["help-global-search.png"] = "SmartMediaDiscovery.ChannelPoC.Assets.help-global-search.png",
                ["help-notifications.png"] = "SmartMediaDiscovery.ChannelPoC.Assets.help-notifications.png",
                ["help-technical.png"] = "SmartMediaDiscovery.ChannelPoC.Assets.help-technical.png",
                ["help-sources.png"] = "SmartMediaDiscovery.ChannelPoC.Assets.help-sources.png"
            };

        public static bool TryGetResourceName(string assetName, out string resourceName)
        {
            resourceName = null;
            return !string.IsNullOrWhiteSpace(assetName) && Resources.TryGetValue(assetName.Trim(), out resourceName);
        }
    }
}
