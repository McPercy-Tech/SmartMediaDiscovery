using System;
using System.Collections.Generic;
using System.Globalization;

namespace SmartMediaDiscovery.ChannelPoC
{
    /// <summary>
    /// Builds loopback URLs for static artwork embedded in the plugin assembly.
    /// The SMD artwork service exposes only a fixed whitelist of PNG resources.
    /// </summary>
    internal static class SmdArtworkUrls
    {
        private const string ArtworkRoute = "/emby/SMD/Artwork/";
        private const string UrlRevision = "610";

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

        public static string GetAssetUrl(string assetName)
        {
            string ignored;
            if (!SmdArtworkAssets.TryGetResourceName(assetName, out ignored))
                throw new ArgumentOutOfRangeException(nameof(assetName), "Unbekannte SMD-Artwork-Ressource.");

            // The installer-selected backend port is loaded once by the Gateway
            // process manager and shared with all plugin endpoints.
            var port = GatewayPortSettings.BackendPort;
            if (port < 1024 || port > 65535) port = 8097;

            return "http://127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture) +
                ArtworkRoute + Uri.EscapeDataString(assetName) + "?v=" + UrlRevision;
        }
    }
}
