using System;
using System.Linq;
using System.Reflection;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Plugins;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Logging;

namespace SmartMediaDiscovery.ChannelPoC
{
    /// <summary>
    /// Reports provider discovery and performs a real Skia raster decode/draw/encode test.
    /// </summary>
    public sealed class VisualPipelineProbe : IServerEntryPoint
    {
        private const string ProviderName = "Smart Media Discovery - Channel Artwork";
        private const string RootResource = "SmartMediaDiscovery.ChannelPoC.Assets.nav-filme.png";
        private const string AboutRootResource = "SmartMediaDiscovery.ChannelPoC.Assets.about-smd.png";
        private static readonly string[] NavigationArtworkResources =
        {
            "SmartMediaDiscovery.ChannelPoC.Assets.nav-filme.png",
            "SmartMediaDiscovery.ChannelPoC.Assets.nav-serien.png",
            "SmartMediaDiscovery.ChannelPoC.Assets.nav-filme-serien.png",
            "SmartMediaDiscovery.ChannelPoC.Assets.nav-musik.png",
            "SmartMediaDiscovery.ChannelPoC.Assets.nav-benachrichtigungen.png",
            "SmartMediaDiscovery.ChannelPoC.Assets.nav-suche.png",
            "SmartMediaDiscovery.ChannelPoC.Assets.nav-sonstige-listen.png",
            "SmartMediaDiscovery.ChannelPoC.Assets.nav-mdblist.png"
        };
        private const string PhotoFallbackResource = "SmartMediaDiscovery.ChannelPoC.Assets.smd-fallback-photo.png";

        private readonly IProviderManager _providerManager;
        private readonly IApplicationPaths _applicationPaths;
        private readonly ILogger _logger;

        public VisualPipelineProbe(IProviderManager providerManager, IApplicationPaths applicationPaths, ILogManager logManager)
        {
            _providerManager = providerManager ?? throw new ArgumentNullException(nameof(providerManager));
            _applicationPaths = applicationPaths ?? throw new ArgumentNullException(nameof(applicationPaths));
            MovieStatusImageEnhancer.ConfigureProgramDataPath(_applicationPaths.ProgramDataPath);
            _logger = (logManager ?? throw new ArgumentNullException(nameof(logManager)))
                .GetLogger("SmartMediaDiscovery.ChannelPoC");
            MovieStatusImageEnhancer.ConfigureDiagnosticsLogger(_logger);
            MDBListFolderImageProvider.ConfigureDiagnosticsLogger(_logger);
        }

        public void Run()
        {
            try
            {
                MovieStatusImageEnhancer.ConfigureProgramDataPath(_applicationPaths.ProgramDataPath);
                var providers = _providerManager.ImageProviders ?? Array.Empty<IImageProvider>();
                var registered = providers.Any(provider =>
                    string.Equals(provider.Name, ProviderName, StringComparison.Ordinal));
                // Notification covers are rendered by MovieStatusImageEnhancer (IImageEnhancer),
                // not by an IImageProvider. Looking for a fictional "Notification Artwork"
                // provider produced a permanent false alarm in 4.1.4.
                var enhancerType = typeof(MovieStatusImageEnhancer);
                var imageEnhancerImplemented = enhancerType.GetInterfaces().Any(contract =>
                    string.Equals(contract.FullName, "MediaBrowser.Controller.Providers.IImageEnhancer", StringComparison.Ordinal));
                var enhancerHasPublicConstructor = enhancerType.GetConstructor(Type.EmptyTypes) != null;
                var resourceNames = typeof(MDBListFolderImageProvider).GetTypeInfo().Assembly
                    .GetManifestResourceNames();
                var rootArtworkPresent = resourceNames.Contains(RootResource, StringComparer.Ordinal);
                var navigationArtworkCount = NavigationArtworkResources.Count(name => resourceNames.Contains(name, StringComparer.Ordinal));
                var aboutRootArtworkPresent = resourceNames.Contains(AboutRootResource, StringComparer.Ordinal);
                var photoFallbackPresent = resourceNames.Contains(PhotoFallbackResource, StringComparer.Ordinal);
                var helpArtworkCount = resourceNames.Count(name => name.StartsWith("SmartMediaDiscovery.ChannelPoC.Assets.help-", StringComparison.Ordinal) && name.EndsWith(".png", StringComparison.Ordinal));
                string skiaDiagnostic;
                var nativeSkiaReady = MovieStatusImageEnhancer.EnsureNativeSkiaLoadedForDiagnostics(out skiaDiagnostic);

                _logger.Info(
                    "SMD-VISUAL PIPELINE: ChannelArtworkProviderRegistered={0} | NotificationImageEnhancerTypeAvailable={1} | EnhancerPublicConstructor={2} | NavigationArtworkEmbedded={3}/8 | AboutRootArtworkEmbedded={4} | PhotoFallbackEmbedded={5} | HelpArtworkEmbedded={6}/9 | NativeSkiaReady={7} | EmbyProgramDataAvailable={8} | ImageProviderCount={9}",
                    registered, imageEnhancerImplemented, enhancerHasPublicConstructor, navigationArtworkCount,
                    aboutRootArtworkPresent, photoFallbackPresent, helpArtworkCount, nativeSkiaReady,
                    !string.IsNullOrWhiteSpace(_applicationPaths.ProgramDataPath), providers.Length);
                _logger.Info("SMD-VISUAL PIPELINE SKIA DETAIL: {0}", skiaDiagnostic);

                if (!registered || !imageEnhancerImplemented || !enhancerHasPublicConstructor || !rootArtworkPresent || navigationArtworkCount != 8 ||
                    !aboutRootArtworkPresent || !photoFallbackPresent || helpArtworkCount != 9 || !nativeSkiaReady)
                    _logger.Info("SMD-VISUAL PIPELINE: Mindestens eine visuelle Komponente ist nicht einsatzbereit. Die tatsächliche Banner-Ausführung wird zusätzlich durch SMD-IMAGE-ENHANCER-Laufzeitzeilen protokolliert.");
                else
                    _logger.Info("SMD-VISUAL PIPELINE: IImageEnhancer-Klasse ist vorhanden. Ob Emby die Benachrichtigungsbilder tatsächlich durch den Bildverbesserer führt, wird bei Supports/EnhanceImageAsync protokolliert.");
            }
            catch (Exception ex)
            {
                _logger.ErrorException("SMD-VISUAL PIPELINE: Startdiagnose fehlgeschlagen", ex);
            }
        }

        public void Dispose()
        {
        }
    }
}
