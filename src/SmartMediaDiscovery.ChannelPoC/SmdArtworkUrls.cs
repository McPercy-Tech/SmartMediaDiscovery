using System;
using System.Collections.Generic;
using System.Globalization;

namespace SmartMediaDiscovery.ChannelPoC
{
    /// <summary>
    /// Builds loopback URLs for embedded SMD artwork and for an Emby Primary poster
    /// that has been resolved and registered against a matched library item.
    /// </summary>
    internal static class SmdArtworkUrls
    {
        private const string ArtworkRoute = "/emby/SMD/Artwork/";
        private const string EmbyPosterRoute = "/emby/SMD/EmbyPoster/";
        private const string StatusCanvasRoute = "/emby/SMD/StatusCanvas";
        private const string StatusCanvasRevision = "1";
        private const string UrlRevision = "611";

        public static string GetFallbackPosterUrl()
        {
            return GetAssetUrl("smd-fallback-poster.png");
        }

        public static string GetFallbackPhotoUrl()
        {
            return GetAssetUrl("smd-fallback-photo.png");
        }

        public static string GetArtworkUrl(string artworkKey)
        {
            if (string.IsNullOrWhiteSpace(artworkKey))
                throw new ArgumentException("SMD-Artwork-Key fehlt.", nameof(artworkKey));

            var assetName = artworkKey.Trim();
            if (!assetName.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                assetName += ".png";

            return GetAssetUrl(assetName);
        }

        public static string GetEmbyPosterUrl(Guid itemId, string token, DateTimeOffset imageModified)
        {
            if (itemId == Guid.Empty || string.IsNullOrWhiteSpace(token))
                throw new ArgumentException("Emby-Posterreferenz ist unvollstaendig.");
            var port = GatewayPortSettings.BackendPort;
            if (port < 1024 || port > 65535) port = 8097;
            var cacheVersion = imageModified == DateTimeOffset.MinValue
                ? UrlRevision : imageModified.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture);
            return "http://127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture) +
                EmbyPosterRoute + itemId.ToString("N") + "/" + Uri.EscapeDataString(token) + "?v=" + cacheVersion;
        }

        public static string GetStatusCanvasUrl(string itemId, string statusCode)
        {
            if (string.IsNullOrWhiteSpace(itemId) || string.IsNullOrWhiteSpace(statusCode))
                throw new ArgumentException("SMD-Statusbildreferenz ist unvollstaendig.");
            var port = GatewayPortSettings.BackendPort;
            if (port < 1024 || port > 65535) port = 8097;
            return "http://127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture) +
                StatusCanvasRoute + "?v=" + StatusCanvasRevision +
                "&id=" + Uri.EscapeDataString(itemId) +
                "&status=" + Uri.EscapeDataString(statusCode);
        }

        public static string GetAssetUrl(string assetName)
        {
            string ignored;
            if (!SmdArtworkAssets.TryGetResourceName(assetName, out ignored))
                throw new ArgumentOutOfRangeException(nameof(assetName), "Unbekannte SMD-Artwork-Ressource.");
            var port = GatewayPortSettings.BackendPort;
            if (port < 1024 || port > 65535) port = 8097;
            return "http://127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture) +
                ArtworkRoute + Uri.EscapeDataString(assetName) + "?v=" + UrlRevision;
        }
    }
}
