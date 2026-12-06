using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Drawing;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Logging;

namespace SmartMediaDiscovery.ChannelPoC
{
    /// <summary>
    /// Supplies embedded SMD navigation artwork, help artwork and neutral fallback
    /// images. The legacy class name is retained for compatibility with the proven
    /// Emby image-provider discovery path.
    /// </summary>
    public sealed class MDBListFolderImageProvider : IDynamicImageProvider
    {
        private const string ArtworkProviderId = "SmdArtwork";
        private const string AboutRootArtworkValue = "about-smd";
        private const string AboutRootResourceName = "SmartMediaDiscovery.ChannelPoC.Assets.about-smd.png";
        private static readonly Dictionary<string, string> NavigationArtworkResources =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                { "nav-filme", "SmartMediaDiscovery.ChannelPoC.Assets.nav-filme.png" },
                { "nav-serien", "SmartMediaDiscovery.ChannelPoC.Assets.nav-serien.png" },
                { "nav-filme-serien", "SmartMediaDiscovery.ChannelPoC.Assets.nav-filme-serien.png" },
                { "nav-musik", "SmartMediaDiscovery.ChannelPoC.Assets.nav-musik.png" },
                { "nav-benachrichtigungen", "SmartMediaDiscovery.ChannelPoC.Assets.nav-benachrichtigungen.png" },
                { "nav-suche", "SmartMediaDiscovery.ChannelPoC.Assets.nav-suche.png" },
                { "nav-sonstige-listen", "SmartMediaDiscovery.ChannelPoC.Assets.nav-sonstige-listen.png" },
                { "nav-mdblist", "SmartMediaDiscovery.ChannelPoC.Assets.nav-mdblist.png" }
            };
        private const string FallbackProviderId = "SmdFallbackArtwork";
        private const string FallbackProviderValue = "1";
        private const string PhotoFallbackProviderValue = "2";
        private const string FallbackResourceName = "SmartMediaDiscovery.ChannelPoC.Assets.smd-fallback-poster.png";
        private const string PhotoFallbackResourceName = "SmartMediaDiscovery.ChannelPoC.Assets.smd-fallback-photo.png";
        private static ILogger _diagnosticLogger;
        private static readonly ConcurrentDictionary<string, byte> DiagnosticLogKeys =
            new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> HelpResources = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "help-settings", "SmartMediaDiscovery.ChannelPoC.Assets.help-settings.png" },
            { "help-movies", "SmartMediaDiscovery.ChannelPoC.Assets.help-movies.png" },
            { "help-series", "SmartMediaDiscovery.ChannelPoC.Assets.help-series.png" },
            { "help-music", "SmartMediaDiscovery.ChannelPoC.Assets.help-music.png" },
            { "help-mixed", "SmartMediaDiscovery.ChannelPoC.Assets.help-mixed.png" },
            { "help-global-search", "SmartMediaDiscovery.ChannelPoC.Assets.help-global-search.png" },
            { "help-notifications", "SmartMediaDiscovery.ChannelPoC.Assets.help-notifications.png" },
            { "help-technical", "SmartMediaDiscovery.ChannelPoC.Assets.help-technical.png" },
            { "help-sources", "SmartMediaDiscovery.ChannelPoC.Assets.help-sources.png" }
        };

        public string Name => "Smart Media Discovery - Channel Artwork";

        internal static void ConfigureDiagnosticsLogger(ILogger logger)
        {
            if (logger != null) _diagnosticLogger = logger;
        }

        private static void LogDiagnosticOnce(string key, string format, params object[] args)
        {
            var logger = _diagnosticLogger;
            if (logger == null || string.IsNullOrWhiteSpace(key) || !DiagnosticLogKeys.TryAdd(key, 0)) return;
            try { logger.Info(string.Format(CultureInfo.InvariantCulture, format, args)); }
            catch { /* Diagnostics must never break Emby's image pipeline. */ }
        }

        private static string GetDiagnosticItemKey(BaseItem item)
        {
            if (item == null) return "null";
            try { return item.Id.ToString("N"); }
            catch { return item.Name ?? "unknown"; }
        }

        public bool Supports(BaseItem item)
        {
            if (item == null) return false;

            var value = GetProviderId(item, ArtworkProviderId);
            var isKnownArtwork = (!string.IsNullOrEmpty(value) && NavigationArtworkResources.ContainsKey(value)) ||
                string.Equals(value, AboutRootArtworkValue, StringComparison.Ordinal) ||
                (!string.IsNullOrEmpty(value) && HelpResources.ContainsKey(value));
            var fallbackMarker = GetProviderId(item, FallbackProviderId);
            var isFallback = string.Equals(fallbackMarker, FallbackProviderValue, StringComparison.Ordinal) ||
                string.Equals(fallbackMarker, PhotoFallbackProviderValue, StringComparison.Ordinal);
            var hasPrimary = item.HasImage(ImageType.Primary, 0);

            // A neutral poster is provided only while no primary image is attached
            // to the item. DynamicImageResponse has no fallback flag, so the real
            // Primary-image guard must remain here and in GetImage.
            var supported = isKnownArtwork || (isFallback && !hasPrimary);
            if (isKnownArtwork || isFallback)
            {
                LogDiagnosticOnce("provider-supports-" + GetDiagnosticItemKey(item),
                    "SMD-CHANNEL-ARTWORK: Supports | Titel={0} | ItemId={1} | BaseType={2} | MediaType={3} | Artwork={4} | FallbackMarker={5} | HasPrimary={6} | Ergebnis={7}",
                    item.Name ?? "(ohne Titel)", GetDiagnosticItemKey(item), item.GetType().FullName ?? item.GetType().Name,
                    item.MediaType ?? "-", value ?? "-", fallbackMarker ?? "-", hasPrimary, supported);
            }
            return supported;
        }

        public ImageType[] GetSupportedImages(BaseItem item)
        {
            return Supports(item) ? new[] { ImageType.Primary } : Array.Empty<ImageType>();
        }

        public Task<DynamicImageResponse> GetImage(BaseMetadataResult itemResult, ImageType type, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (type != ImageType.Primary || itemResult == null || itemResult.BaseItem == null)
                return Task.FromResult<DynamicImageResponse>(null);

            var baseItem = itemResult.BaseItem;
            var artworkKind = GetProviderId(baseItem, ArtworkProviderId);
            var fallbackMarker = GetProviderId(baseItem, FallbackProviderId);
            var isFallbackImage = string.Equals(fallbackMarker, FallbackProviderValue, StringComparison.Ordinal) ||
                string.Equals(fallbackMarker, PhotoFallbackProviderValue, StringComparison.Ordinal);
            var isPhotoFallback = string.Equals(fallbackMarker, PhotoFallbackProviderValue, StringComparison.Ordinal) ||
                string.Equals(baseItem.MediaType, "Photo", StringComparison.OrdinalIgnoreCase);
            var hasPrimary = baseItem.HasImage(ImageType.Primary, 0);
            if (isFallbackImage && hasPrimary)
            {
                LogDiagnosticOnce("provider-getimage-protected-" + GetDiagnosticItemKey(baseItem),
                    "SMD-CHANNEL-ARTWORK: GetImage übersprungen; echtes Primary-Bild hat Vorrang | Titel={0} | MediaType={1} | Artwork={2}",
                    baseItem.Name ?? "(ohne Titel)", baseItem.MediaType ?? "-", artworkKind ?? "-");
                return Task.FromResult<DynamicImageResponse>(null);
            }

            string resourceName;
            if (isFallbackImage)
                resourceName = isPhotoFallback ? PhotoFallbackResourceName : FallbackResourceName;
            else if (!string.IsNullOrEmpty(artworkKind) && NavigationArtworkResources.TryGetValue(artworkKind, out resourceName))
            {
                // All fixed navigation cards use the approved, embedded SMD artwork set.
            }
            else if (string.Equals(artworkKind, AboutRootArtworkValue, StringComparison.Ordinal))
                resourceName = AboutRootResourceName;
            else if (!string.IsNullOrEmpty(artworkKind) && HelpResources.TryGetValue(artworkKind, out resourceName))
            {
                // Help entries use Photo media, not Movie/Video media. Their artwork is
                // supplied locally so Emby never needs to search TMDb for documentation titles.
            }
            else
            {
                LogDiagnosticOnce("provider-getimage-unmapped-" + GetDiagnosticItemKey(baseItem),
                    "SMD-CHANNEL-ARTWORK: GetImage ohne passende SMD-Ressource | Titel={0} | BaseType={1} | MediaType={2} | Artwork={3} | Fallback={4}",
                    baseItem.Name ?? "(ohne Titel)", baseItem.GetType().FullName ?? baseItem.GetType().Name,
                    baseItem.MediaType ?? "-", artworkKind ?? "-", isFallbackImage);
                return Task.FromResult<DynamicImageResponse>(null);
            }

            var stream = typeof(MDBListFolderImageProvider).GetTypeInfo().Assembly.GetManifestResourceStream(resourceName);
            if (stream == null)
            {
                LogDiagnosticOnce("provider-resource-missing-" + resourceName,
                    "SMD-CHANNEL-ARTWORK: Eingebettete Bildressource fehlt | Resource={0} | Titel={1}", resourceName, baseItem.Name ?? "(ohne Titel)");
                throw new FileNotFoundException("Embedded SMD channel artwork is missing: " + resourceName, resourceName);
            }
            LogDiagnosticOnce("provider-getimage-ok-" + GetDiagnosticItemKey(baseItem),
                "SMD-CHANNEL-ARTWORK: GetImage liefert PNG | Titel={0} | MediaType={1} | Artwork={2} | FallbackMarker={3} | Resource={4}",
                baseItem.Name ?? "(ohne Titel)", baseItem.MediaType ?? "-", artworkKind ?? "-", fallbackMarker ?? "-", resourceName);

            // DynamicImageResponse is deliberately limited to the supported
            // Emby contract: Format and Stream. It has no HasImage or
            // IsFallbackImage property. Fallback semantics are enforced above by
            // Supports()/HasImage(), so this provider never replaces an existing
            // primary image.
            return Task.FromResult(new DynamicImageResponse
            {
                Format = ImageFormat.Png,
                Stream = stream
            });
        }

        private static string GetProviderId(BaseItem item, string provider)
        {
            if (item == null || item.ProviderIds == null) return null;
            foreach (var pair in item.ProviderIds)
            {
                if (string.Equals(pair.Key, provider, StringComparison.OrdinalIgnoreCase))
                    return pair.Value;
            }
            return null;
        }
    }
}
