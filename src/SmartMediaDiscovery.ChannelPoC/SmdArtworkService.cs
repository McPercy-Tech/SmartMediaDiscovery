using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.IO;
using System.Reflection;
using MediaBrowser.Controller.Api;
using MediaBrowser.Controller.Net;
using MediaBrowser.Model.Services;
using SkiaSharp;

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



    [Route("/SMD/StatusCanvas", "GET")]
    public sealed class GetSmdStatusCanvasRequest : IReturn<byte[]>
    {
        public string Id { get; set; }
        public string Status { get; set; }
    }

    /// <summary>
    /// Supplies a completely transparent portrait canvas only when a discovery film has
    /// no approved poster. Emby's normal Primary-image enhancer then draws only the
    /// presence banner; this endpoint never supplies a visible placeholder poster.
    /// </summary>
    [Unauthenticated]
    public sealed class SmdStatusCanvasService : BaseApiService, IHasResultFactory
    {
        private const int CanvasWidth = 600;
        private const int CanvasHeight = 900;
        private static readonly Lazy<byte[]> CanvasPng = new Lazy<byte[]>(CreateTransparentCanvas);
        private static readonly IDictionary<string, string> ResponseHeaders =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Cache-Control"] = "private, max-age=31536000, immutable"
            };

        public object Get(GetSmdStatusCanvasRequest request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.Id) || !IsSupportedStatus(request.Status))
                throw GetFileNotFoundException("SMD status canvas request is incomplete or invalid");

            var bytes = CanvasPng.Value;
            if (Logger != null)
                Logger.Info("SMD-STATUS-CANVAS: transparente Bildfläche ausgeliefert | Item={0} | Status={1} | Bytes={2}",
                    request.Id, request.Status, bytes.Length);

            return ResultFactory.GetResult(Request, new MemoryStream(bytes, false), "image/png", ResponseHeaders);
        }

        private static bool IsSupportedStatus(string status)
        {
            switch ((status ?? string.Empty).Trim().ToUpperInvariant())
            {
                case "E":
                case "R":
                case "ER":
                case "NEW":
                case "EQ":
                case "RQ":
                    return true;
                default:
                    return false;
            }
        }

        private static byte[] CreateTransparentCanvas()
        {
            using (var bitmap = new SKBitmap(CanvasWidth, CanvasHeight, SKColorType.Rgba8888, SKAlphaType.Premul))
            using (var canvas = new SKCanvas(bitmap))
            {
                canvas.Clear(SKColors.Transparent);
                canvas.Flush();
                using (var image = SKImage.FromBitmap(bitmap))
                using (var encoded = image.Encode(SKEncodedImageFormat.Png, 100))
                using (var output = new MemoryStream())
                {
                    if (encoded == null)
                        throw new InvalidOperationException("Das transparente SMD-Statusbild konnte nicht erstellt werden.");
                    encoded.SaveTo(output);
                    return output.ToArray();
                }
            }
        }
    }

    [Route("/SMD/EmbyPoster/{ItemId}/{Token}", "GET")]
    public sealed class GetSmdEmbyPosterRequest : IReturn<byte[]>
    {
        public string ItemId { get; set; }
        public string Token { get; set; }
    }

    /// <summary>
    /// Exposes only an Emby Primary image previously resolved from a matched library item.
    /// The caller receives a random, process-local token; no arbitrary file path is accepted.
    /// </summary>
    internal static class SmdEmbyPosterRegistry
    {
        private sealed class PosterLocation
        {
            public string Path { get; set; }
            public string ContentType { get; set; }
            public string Token { get; set; }
        }

        private static readonly ConcurrentDictionary<string, PosterLocation> Locations =
            new ConcurrentDictionary<string, PosterLocation>(StringComparer.OrdinalIgnoreCase);

        public static string Register(Guid itemId, string path)
        {
            if (itemId == Guid.Empty || string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
            var extension = Path.GetExtension(path).ToLowerInvariant();
            string contentType;
            switch (extension)
            {
                case ".jpg":
                case ".jpeg": contentType = "image/jpeg"; break;
                case ".png": contentType = "image/png"; break;
                case ".webp": contentType = "image/webp"; break;
                case ".gif": contentType = "image/gif"; break;
                default: return null;
            }
            var key = itemId.ToString("N");
            var location = Locations.AddOrUpdate(
                key,
                _ => new PosterLocation { Path = path, ContentType = contentType, Token = Guid.NewGuid().ToString("N") },
                (_, existing) => new PosterLocation { Path = path, ContentType = contentType, Token = existing.Token });
            return location.Token;
        }

        public static bool TryGet(Guid itemId, string token, out string path, out string contentType)
        {
            path = null;
            contentType = null;
            if (itemId == Guid.Empty || string.IsNullOrWhiteSpace(token)) return false;
            PosterLocation location;
            if (!Locations.TryGetValue(itemId.ToString("N"), out location) || location == null ||
                !string.Equals(location.Token, token, StringComparison.Ordinal)) return false;
            path = location.Path;
            contentType = location.ContentType;
            return !string.IsNullOrWhiteSpace(path);
        }
    }

    [Unauthenticated]
    public sealed class SmdEmbyPosterService : BaseApiService, IHasResultFactory
    {
        private static readonly IDictionary<string, string> ResponseHeaders =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Cache-Control"] = "private, max-age=3600"
            };

        public object Get(GetSmdEmbyPosterRequest request)
        {
            Guid itemId;
            string path;
            string contentType;
            if (request == null || !Guid.TryParse(request.ItemId, out itemId) ||
                !SmdEmbyPosterRegistry.TryGet(itemId, request.Token, out path, out contentType) ||
                !File.Exists(path))
                throw GetFileNotFoundException("Emby Primary image not found");
            var stream = File.OpenRead(path);
            if (Logger != null)
                Logger.Info("SMD-EMBY-POSTER: vorhandenes Emby-Primary-Bild ausgeliefert | ItemId={0} | ContentType={1}", itemId, contentType);
            return ResultFactory.GetResult(Request, stream, contentType, ResponseHeaders);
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
