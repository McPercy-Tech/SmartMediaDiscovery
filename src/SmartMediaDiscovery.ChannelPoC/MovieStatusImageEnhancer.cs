using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Threading.Tasks;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Drawing;
using MediaBrowser.Model.Logging;
using MediaBrowser.Model.Entities;
using SkiaSharp;

namespace SmartMediaDiscovery.ChannelPoC
{
    /// <summary>
    /// Adds the current Emby/Radarr, Emby/Sonarr or Lidarr-only presence state to SMD discovery posters.
    /// The native runtime is validated by an actual embedded-image decode and encode,
    /// not merely by checking whether a DLL exists on disk.
    /// </summary>
    public sealed class MovieStatusImageEnhancer : IImageEnhancer
    {
        private const string EnhancerVersion = "SMD-cover-banner-v22-transparent-status-canvas-source-diagnostics";
        // Refresh discovery and notification badge images after the unified platform
        // palette change. Banner typography and geometry are intentionally unchanged.
        private const string PresenceBadgePaletteVersion = "media-palette-v6-unified-radarr-orange-sonarr-skyblue-lidarr-green";
        private const string NativeLibraryRelativePath = "..\\SmartMediaDiscovery.ChannelPoC.Native\\x64\\libSkiaSharp.dll";
        private const string SmokeTestResource = "SmartMediaDiscovery.ChannelPoC.Assets.nav-filme.png";
        private const uint LoadWithAlteredSearchPath = 0x00000008;
        private static readonly object NativeLibraryLock = new object();
        private static bool _nativeLibraryLoadAttempted;
        private static bool _nativeLibraryLoadSucceeded;
        private static IntPtr _nativeLibraryHandle;
        private static string _nativeLibraryDiagnostic = "not yet checked";
        private static string _programDataPath;
        private static ILogger _diagnosticLogger;
        private static readonly ConcurrentDictionary<string, byte> DiagnosticLogKeys =
            new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);

        // Emby automatically discovers public IImageEnhancer implementations.
        public MovieStatusImageEnhancer() { }

        internal static void ConfigureDiagnosticsLogger(ILogger logger)
        {
            if (logger != null) _diagnosticLogger = logger;
        }

        private static void LogDiagnosticOnce(string key, string format, params object[] args)
        {
            var logger = _diagnosticLogger;
            if (logger == null || string.IsNullOrWhiteSpace(key) || !DiagnosticLogKeys.TryAdd(key, 0)) return;
            try { logger.Info(string.Format(System.Globalization.CultureInfo.InvariantCulture, format, args)); }
            catch { /* Diagnostics must never break Emby's image pipeline. */ }
        }

        private static string GetDiagnosticItemKey(BaseItem item)
        {
            if (item == null) return "null";
            try { return item.Id.ToString("N"); }
            catch { return item.Name ?? "unknown"; }
        }

        public MetadataProviderPriority Priority => MetadataProviderPriority.Last;

        public bool Supports(BaseItem item, ImageType imageType)
        {
            if (item == null || imageType != ImageType.Primary) return false;

            if (IsNotificationEvent(item))
            {
                var label = GetNotificationBadgeLabel(item);
                var revision = GetProviderId(item, "SmdNotificationRevision") ?? "0";
                var nativeReady = !string.IsNullOrWhiteSpace(label) && EnsureNativeSkiaLoaded();
                LogDiagnosticOnce("supports-notification-" + GetDiagnosticItemKey(item) + "-" + revision,
                    "SMD-IMAGE-ENHANCER: Supports für Benachrichtigung | Titel={0} | ItemId={1} | Revision={2} | ImageType={3} | Status={4} | Label={5} | NativeSkiaReady={6} | Ergebnis={7}",
                    item.Name ?? "(ohne Titel)", GetDiagnosticItemKey(item), revision, imageType,
                    GetProviderId(item, "SmdNotificationStatus") ?? "-", label ?? "-", nativeReady, nativeReady);
                return nativeReady;
            }

            // This catches a provider-ID serialization issue: a channel notification may
            // arrive with SMD metadata but without the event marker required for the banner.
            if (HasNotificationMetadata(item))
            {
                LogDiagnosticOnce("supports-notification-marker-missing-" + GetDiagnosticItemKey(item) + "-" +
                    (GetProviderId(item, "SmdNotificationRevision") ?? "0"),
                    "SMD-IMAGE-ENHANCER: Benachrichtigungs-Metadaten vorhanden, aber SmdNotificationEvent=1 fehlt | Titel={0} | ItemId={1} | Revision={2} | Source={3} | Status={4} | Badge={5}",
                    item.Name ?? "(ohne Titel)", GetDiagnosticItemKey(item),
                    GetProviderId(item, "SmdNotificationRevision") ?? "0",
                    GetProviderId(item, "SmdNotificationSource") ?? "-",
                    GetProviderId(item, "SmdNotificationStatus") ?? "-",
                    GetProviderId(item, "SmdNotificationBadge") ?? "-");
            }

            var isMovieDiscovery = MoviePresenceService.IsSmartMediaDiscoveryItem(item);
            var isSeriesDiscovery = SeriesPresenceService.IsSmartMediaDiscoverySeries(item);
            var isLidarrArtist = LidarrPresenceService.IsSmartMediaDiscoveryArtist(item);
            var isDiscoveryItem = isMovieDiscovery || isSeriesDiscovery || isLidarrArtist;
            var presence = GetEffectivePresenceCode(item);
            var badge = GetBadgeText(presence);
            var discoverySource = isMovieDiscovery
                ? (GetProviderId(item, "SmdDiscoverySource") ?? "Film-Discovery")
                : isSeriesDiscovery ? "Sonarr" : isLidarrArtist ? "Lidarr" : "-";
            var statusOnlyCanvas = string.Equals(GetProviderId(item, "SmdStatusOnlyArtwork"), "1", StringComparison.Ordinal);
            var nativeReadyForDiscovery = isDiscoveryItem && badge != null && EnsureNativeSkiaLoaded();
            if (isDiscoveryItem)
            {
                LogDiagnosticOnce("supports-discovery-" + GetDiagnosticItemKey(item),
                    "SMD-IMAGE-ENHANCER: Supports für Suchkachel | Titel={0} | ItemId={1} | BaseType={2} | MediaType={3} | Quelle={4} | Status={5} | Badge={6} | HasPrimary={7} | NativeSkiaReady={8} | Ergebnis={9} | StatusOnlyCanvas={10}",
                    item.Name ?? "(ohne Titel)", GetDiagnosticItemKey(item), item.GetType().FullName ?? item.GetType().Name,
                    item.MediaType ?? "-", discoverySource,
                    presence ?? "-", badge ?? "-", item.HasImage(ImageType.Primary, 0), nativeReadyForDiscovery, nativeReadyForDiscovery,
                    statusOnlyCanvas);
            }
            return nativeReadyForDiscovery;
        }

        public string GetConfigurationCacheKey(BaseItem item, ImageType imageType)
        {
            var itemId = item == null ? "unknown" : item.Id.ToString("N");
            if (item != null && IsNotificationEvent(item))
            {
                var revision = GetProviderId(item, "SmdNotificationRevision") ?? "0";
                var cacheKey = EnhancerVersion + "-notification-banner-v7-platform-colors-" + itemId + "-" + revision + "-" +
                    (GetProviderId(item, "SmdNotificationSource") ?? "none") + "-" +
                    (GetProviderId(item, "SmdNotificationStatus") ?? "none") + "-" +
                    Uri.EscapeDataString(GetProviderId(item, "SmdNotificationMessage") ?? string.Empty) + "-" +
                    Uri.EscapeDataString(GetProviderId(item, "SmdNotificationBadge") ?? string.Empty) + "-" +
                    Uri.EscapeDataString(GetProviderId(item, "SmdNotificationPosterUrl") ?? string.Empty);
                LogDiagnosticOnce("notification-cache-key-" + GetDiagnosticItemKey(item) + "-" + revision,
                    "SMD-IMAGE-ENHANCER: Benachrichtigungs-Cacheversion ausgewertet | Titel={0} | ItemId={1} | Revision={2} | Status={3} | Badge={4}",
                    item.Name ?? "(ohne Titel)", itemId, revision,
                    GetProviderId(item, "SmdNotificationStatus") ?? "-",
                    GetProviderId(item, "SmdNotificationBadge") ?? "-");
                return cacheKey;
            }
            var status = GetEffectivePresenceCode(item) ?? "none";
            var canvasMode = string.Equals(GetProviderId(item, "SmdStatusOnlyArtwork"), "1", StringComparison.Ordinal)
                ? "status-only" : "poster";
            return EnhancerVersion + "-" + PresenceBadgePaletteVersion + "-" + canvasMode + "-" + itemId + "-" + status;
        }

        public EnhancedImageInfo GetEnhancedImageInfo(BaseItem item, string inputFile, ImageType imageType, int imageIndex)
        {
            return new EnhancedImageInfo { RequiresTransparency = true };
        }

        public ImageSize GetEnhancedImageSize(BaseItem item, ImageType imageType, int imageIndex, ImageSize originalImageSize)
        {
            return originalImageSize;
        }

        public Task EnhanceImageAsync(BaseItem item, string inputFile, string outputFile, ImageType imageType, int imageIndex)
        {
            if (string.IsNullOrWhiteSpace(inputFile) || string.IsNullOrWhiteSpace(outputFile))
                throw new ArgumentException("Bildpfad fehlt.");

            var isNotification = IsNotificationEvent(item);
            var isMovieDiscovery = MoviePresenceService.IsSmartMediaDiscoveryItem(item);
            var isSeriesDiscovery = SeriesPresenceService.IsSmartMediaDiscoverySeries(item);
            var isLidarrArtist = LidarrPresenceService.IsSmartMediaDiscoveryArtist(item);
            var isDiscoveryItem = isMovieDiscovery || isSeriesDiscovery || isLidarrArtist;
            var discoverySource = isMovieDiscovery
                ? (GetProviderId(item, "SmdDiscoverySource") ?? "Film-Discovery")
                : isSeriesDiscovery ? "Sonarr" : isLidarrArtist ? "Lidarr" : "-";
            var statusOnlyCanvas = string.Equals(GetProviderId(item, "SmdStatusOnlyArtwork"), "1", StringComparison.Ordinal);
            var presenceCode = GetEffectivePresenceCode(item);
            var notificationStatus = GetProviderId(item, "SmdNotificationStatus");
            var notificationMessage = GetProviderId(item, "SmdNotificationMessage");
            var notificationSource = GetProviderId(item, "SmdNotificationSource");
            var notificationRevision = GetProviderId(item, "SmdNotificationRevision") ?? "0";
            var label = isNotification
                ? GetNotificationBadgeLabel(item)
                : GetBadgeText(presenceCode);
            if (isNotification)
            {
                var diagnosticKey = "enhance-notification-" + GetDiagnosticItemKey(item) + "-" + notificationRevision;
                LogDiagnosticOnce(diagnosticKey,
                    "SMD-IMAGE-ENHANCER: EnhanceImageAsync aufgerufen | Titel={0} | ItemId={1} | Revision={2} | ImageType={3} | Status={4} | Label={5} | Input={6} | Output={7}",
                    item == null ? "(null)" : item.Name ?? "(ohne Titel)", GetDiagnosticItemKey(item), notificationRevision, imageType,
                    notificationStatus ?? "-", label ?? "-", inputFile, outputFile);
            }
            else if (isDiscoveryItem)
            {
                LogDiagnosticOnce("enhance-discovery-" + GetDiagnosticItemKey(item),
                    "SMD-IMAGE-ENHANCER: EnhanceImageAsync für Suchkachel aufgerufen | Titel={0} | Quelle={1} | Status={2} | Label={3} | MediaType={4} | StatusOnlyCanvas={5} | Input={6} | Output={7}",
                    item == null ? "(null)" : item.Name ?? "(ohne Titel)", discoverySource, presenceCode ?? "-", label ?? "-",
                    item.MediaType ?? "-", statusOnlyCanvas, inputFile, outputFile);
            }
            if (string.IsNullOrWhiteSpace(label) || !EnsureNativeSkiaLoaded())
            {
                if (isNotification)
                    LogDiagnosticOnce("enhance-notification-no-label-" + GetDiagnosticItemKey(item) + "-" + notificationRevision,
                        "SMD-IMAGE-ENHANCER: Banner nicht gezeichnet; Label fehlt oder Skia ist nicht bereit | Titel={0} | Revision={1} | Label={2}",
                        item == null ? "(null)" : item.Name ?? "(ohne Titel)", notificationRevision, label ?? "-");
                return CopyImageAsync(inputFile, outputFile);
            }

            return Task.Run(() =>
            {
                SKEncodedImageFormat format;
                if (!TryGetOutputFormat(outputFile, out format))
                {
                    if (isNotification)
                        LogDiagnosticOnce("enhance-notification-format-" + GetDiagnosticItemKey(item) + "-" + notificationRevision,
                            "SMD-IMAGE-ENHANCER: Banner nicht gezeichnet; Zielformat wird nicht unterstützt | Titel={0} | Revision={1} | Output={2}",
                            item == null ? "(null)" : item.Name ?? "(ohne Titel)", notificationRevision, outputFile);
                    CopyImage(inputFile, outputFile);
                    return;
                }

                try
                {
                    using (var bitmap = DecodeSourceImage(inputFile))
                    {
                        if (bitmap == null)
                        {
                            if (isNotification)
                                LogDiagnosticOnce("enhance-notification-decode-" + GetDiagnosticItemKey(item) + "-" + notificationRevision,
                                    "SMD-IMAGE-ENHANCER: Banner nicht gezeichnet; Poster konnte nicht dekodiert werden | Titel={0} | Revision={1} | Input={2}",
                                    item == null ? "(null)" : item.Name ?? "(ohne Titel)", notificationRevision, inputFile);
                            CopyImage(inputFile, outputFile);
                            return;
                        }

                        using (var canvas = new SKCanvas(bitmap))
                        {
                            if (isNotification)
                                DrawHorizontalBanner(canvas, bitmap.Width, bitmap.Height, GetNotificationColor(notificationSource, notificationStatus), label);
                            else
                                DrawBadge(canvas, bitmap.Width, bitmap.Height, item, presenceCode);
                            canvas.Flush();
                        }
                        SaveBitmap(bitmap, outputFile, format);
                        if (isNotification)
                            LogDiagnosticOnce("enhance-notification-done-" + GetDiagnosticItemKey(item) + "-" + notificationRevision,
                                "SMD-IMAGE-ENHANCER: Banner erfolgreich gerendert | Titel={0} | Revision={1} | Label={2} | Bild={3}x{4} | Datei={5}",
                                item == null ? "(null)" : item.Name ?? "(ohne Titel)", notificationRevision, label, bitmap.Width, bitmap.Height, outputFile);
                        else if (isDiscoveryItem)
                            LogDiagnosticOnce("enhance-discovery-done-" + GetDiagnosticItemKey(item),
                                "SMD-IMAGE-ENHANCER: Suchkachel-Banner erfolgreich gerendert | Titel={0} | Quelle={1} | Status={2} | Label={3} | StatusOnlyCanvas={4} | Bild={5}x{6} | Datei={7}",
                                item == null ? "(null)" : item.Name ?? "(ohne Titel)", discoverySource, presenceCode ?? "-", label,
                                statusOnlyCanvas, bitmap.Width, bitmap.Height, outputFile);
                    }
                }
                catch (Exception ex)
                {
                    Trace.TraceError("SMD-IMAGE-ENHANCER: Poster transformation failed; original image will be used: {0}", ex);
                    if (isNotification)
                    {
                        var diagnosticLogger = _diagnosticLogger;
                        try
                        {
                            if (diagnosticLogger != null)
                                diagnosticLogger.ErrorException("SMD-IMAGE-ENHANCER: Banner-Rendering fehlgeschlagen | Titel=" +
                                    (item == null ? "(null)" : item.Name ?? "(ohne Titel)") + " | Revision=" + notificationRevision, ex);
                        }
                        catch { }
                    }
                    CopyImage(inputFile, outputFile);
                }
            });
        }

        private static SKBitmap DecodeSourceImage(string inputFile)
        {
            return SKBitmap.Decode(inputFile);
        }

        internal static bool EnsureNativeSkiaLoadedForDiagnostics(out string diagnostic)
        {
            var ready = EnsureNativeSkiaLoaded();
            lock (NativeLibraryLock)
                diagnostic = _nativeLibraryDiagnostic;
            return ready;
        }

        internal static void ConfigureProgramDataPath(string programDataPath)
        {
            lock (NativeLibraryLock)
            {
                if (_nativeLibraryLoadAttempted) return;
                _programDataPath = string.IsNullOrWhiteSpace(programDataPath) ? null : programDataPath.Trim();
            }
        }

        private static bool EnsureNativeSkiaLoaded()
        {
            lock (NativeLibraryLock)
            {
                if (_nativeLibraryLoadAttempted) return _nativeLibraryLoadSucceeded;
                _nativeLibraryLoadAttempted = true;

                if (Environment.OSVersion.Platform != PlatformID.Win32NT || !Environment.Is64BitProcess)
                {
                    _nativeLibraryDiagnostic = "Unsupported runtime: the packaged private Skia library requires Windows x64.";
                    return false;
                }

                var candidatePaths = new List<string>();
                var candidateDiagnostics = new List<string>();
                var preloadMessage = "Private native library was not preloaded.";

                // Assembly.Location can be empty for assemblies loaded by some host
                // contexts. Keep it as the first option, but do not make it a hard
                // prerequisite for the host-runtime smoke test.
                try
                {
                    var assemblyLocation = typeof(MovieStatusImageEnhancer).Assembly.Location;
                    var assemblyDirectory = string.IsNullOrWhiteSpace(assemblyLocation)
                        ? null
                        : Path.GetDirectoryName(assemblyLocation);
                    if (!string.IsNullOrWhiteSpace(assemblyDirectory))
                        AddCandidate(candidatePaths, Path.Combine(assemblyDirectory, NativeLibraryRelativePath));
                    else
                        candidateDiagnostics.Add("Assembly.Location empty");
                }
                catch (Exception ex)
                {
                    candidateDiagnostics.Add("Assembly path lookup failed: " + ex.GetType().Name + ": " + ex.Message);
                }

                // Preferred fallback: ask Emby for its actual ProgramDataPath. This
                // avoids relying on the Windows profile or a hard-coded AppData path.
                try
                {
                    if (!string.IsNullOrWhiteSpace(_programDataPath))
                    {
                        AddCandidate(candidatePaths, Path.Combine(_programDataPath,
                            "SmartMediaDiscovery.ChannelPoC.Native", "x64", "libSkiaSharp.dll"));
                    }
                    else
                    {
                        candidateDiagnostics.Add("Emby ProgramDataPath unavailable");
                    }
                }
                catch (Exception ex)
                {
                    candidateDiagnostics.Add("ProgramDataPath candidate creation failed: " + ex.GetType().Name + ": " + ex.Message);
                }

                foreach (var candidate in candidatePaths)
                {
                    try
                    {
                        var fullPath = Path.GetFullPath(candidate);
                        if (!File.Exists(fullPath))
                        {
                            candidateDiagnostics.Add("not found: " + fullPath);
                            continue;
                        }

                        var nativeInfo = new FileInfo(fullPath);
                        // LOAD_WITH_ALTERED_SEARCH_PATH lets Windows resolve native
                        // dependencies relative to this private DLL directory.
                        var handle = LoadLibraryExW(fullPath, IntPtr.Zero, LoadWithAlteredSearchPath);
                        if (handle == IntPtr.Zero)
                        {
                            var error = Marshal.GetLastWin32Error();
                            candidateDiagnostics.Add(string.Format(
                                "preload failed (Win32 {0}): {1}; bytes={2}",
                                error, fullPath, nativeInfo.Length));
                            continue;
                        }

                        _nativeLibraryHandle = handle; // Keep the module loaded for the process lifetime.
                        preloadMessage = string.Format(
                            "Private native preload succeeded: {0}; bytes={1}", fullPath, nativeInfo.Length);
                        break;
                    }
                    catch (Exception ex)
                    {
                        candidateDiagnostics.Add("preload exception: " + ex.GetType().Name + ": " + ex.Message);
                    }
                }

                if (candidatePaths.Count == 0)
                    candidateDiagnostics.Add("no native-library path could be constructed");

                // Always run this test, even when neither assembly path nor private
                // DLL can be resolved. Emby may already have a usable Skia runtime
                // loaded into the process; a real decode/draw/encode test decides.
                string smokeTestMessage;
                if (RunSkiaSmokeTest(out smokeTestMessage))
                {
                    _nativeLibraryLoadSucceeded = true;
                    var preloadDetail = _nativeLibraryHandle != IntPtr.Zero
                        ? preloadMessage
                        : "Private DLL not preloaded; an already available host Skia runtime passed the smoke test.";
                    _nativeLibraryDiagnostic = preloadDetail +
                        " | SkiaSmokeTest=OK (decode/draw/PNG-encode) | " + smokeTestMessage +
                        (candidateDiagnostics.Count == 0 ? string.Empty : " | path diagnostics: " + string.Join("; ", candidateDiagnostics));
                    return true;
                }

                _nativeLibraryDiagnostic = preloadMessage +
                    " | SkiaSmokeTest=FAILED: " + smokeTestMessage +
                    (candidateDiagnostics.Count == 0 ? string.Empty : " | path diagnostics: " + string.Join("; ", candidateDiagnostics));
                return false;
            }
        }

        private static void AddCandidate(List<string> candidates, string candidate)
        {
            if (string.IsNullOrWhiteSpace(candidate)) return;
            var normalized = candidate.Trim();
            if (!candidates.Exists(x => string.Equals(x, normalized, StringComparison.OrdinalIgnoreCase)))
                candidates.Add(normalized);
        }

        private static bool RunSkiaSmokeTest(out string diagnostic)
        {
            try
            {
                using (var stream = typeof(MovieStatusImageEnhancer).Assembly.GetManifestResourceStream(SmokeTestResource))
                {
                    if (stream == null)
                    {
                        diagnostic = "embedded smoke-test image resource is missing: " + SmokeTestResource;
                        return false;
                    }

                    using (var bitmap = SKBitmap.Decode(stream))
                    {
                        if (bitmap == null || bitmap.Width <= 0 || bitmap.Height <= 0)
                        {
                            diagnostic = "Skia returned an empty bitmap.";
                            return false;
                        }

                        using (var canvas = new SKCanvas(bitmap))
                        using (var paint = new SKPaint
                        {
                            IsAntialias = true,
                            Color = SKColors.White,
                            TextSize = 18f,
                            Typeface = SKTypeface.FromFamilyName("Arial")
                        })
                        {
                            canvas.DrawText("E+R", 12f, 28f, paint);
                            canvas.Flush();
                        }

                        using (var image = SKImage.FromBitmap(bitmap))
                        using (var encoded = image.Encode(SKEncodedImageFormat.Png, 90))
                        {
                            if (encoded == null || encoded.Size <= 0)
                            {
                                diagnostic = "Skia PNG encoding returned no data.";
                                return false;
                            }
                        }

                        diagnostic = string.Format("decoded={0}x{1}; encode=OK", bitmap.Width, bitmap.Height);
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                diagnostic = ex.GetType().FullName + ": " + ex.Message;
                return false;
            }
        }

        [DllImport("kernel32.dll", EntryPoint = "LoadLibraryExW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        private static extern IntPtr LoadLibraryExW(string lpFileName, IntPtr hFile, uint dwFlags);

        private static void DrawHorizontalBanner(SKCanvas canvas, int imageWidth, int imageHeight,
            SKColor bannerColor, string label)
        {
            // Shared Radarr/SMD cover-tag style: same full-width strip, geometry,
            // Arial Bold typography, white text, centering and shadow for every tag.
            if (imageWidth <= 0 || imageHeight <= 0 || string.IsNullOrWhiteSpace(label)) return;

            // Keep the original Radarr proportions at full poster resolution. Small
            // Sonarr posters (often only 200x300) must use the same proportional size;
            // absolute minimums made their banners and lettering disproportionately large.
            var bannerHeight = Math.Max(1f, Math.Min(imageHeight * 0.14f, imageWidth * 0.19f));
            using (var background = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = bannerColor })
            using (var text = new SKPaint
            {
                IsAntialias = true,
                Color = SKColors.White,
                Style = SKPaintStyle.Fill,
                TextAlign = SKTextAlign.Center,
                Typeface = SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold)
            })
            using (var shadow = new SKPaint { Color = new SKColor(0, 0, 0, 65), IsAntialias = true, Style = SKPaintStyle.Fill })
            {
                var shadowHeight = Math.Max(0.5f, Math.Min(4f, bannerHeight * 0.014f));
                canvas.DrawRect(new SKRect(0, 0, imageWidth, bannerHeight + shadowHeight), shadow);
                canvas.DrawRect(new SKRect(0, 0, imageWidth, bannerHeight), background);
                var targetTextSize = Math.Max(1f, Math.Min(imageWidth * 0.065f, bannerHeight * 0.60f));
                text.TextSize = targetTextSize;
                var minimumTextSize = Math.Max(1f, Math.Min(22f, targetTextSize * 0.55f));
                var textStep = targetTextSize >= 50f ? 1f : Math.Max(0.5f, targetTextSize * 0.01f);
                var maxTextWidth = imageWidth * 0.92f;
                while (text.TextSize > minimumTextSize && text.MeasureText(label) > maxTextWidth)
                    text.TextSize = Math.Max(minimumTextSize, text.TextSize - textStep);
                var baseline = (bannerHeight - (text.FontMetrics.Ascent + text.FontMetrics.Descent)) / 2f;
                canvas.DrawText(label, imageWidth / 2f, baseline, text);
            }
        }

        private static SKColor GetNotificationColor(string source, string status)
        {
            // Notification banners use the same platform palette as discovery-list
            // badges. The event status changes the text, not the owning platform color.
            if (string.Equals(source, "Radarr", StringComparison.OrdinalIgnoreCase))
                return GetPlatformColor("Radarr");
            if (string.Equals(source, "Sonarr", StringComparison.OrdinalIgnoreCase))
                return GetPlatformColor("Sonarr");
            if (string.Equals(source, "Lidarr", StringComparison.OrdinalIgnoreCase))
                return GetPlatformColor("Lidarr");

            // Backward-compatible fallback for old or source-less notification records.
            switch ((status ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "info": return new SKColor(38, 113, 196, 238);
                case "progress": return new SKColor(22, 145, 163, 238);
                case "success": return new SKColor(35, 145, 91, 240);
                case "danger": return new SKColor(185, 58, 65, 240);
                case "warning": return new SKColor(177, 119, 28, 240);
                default: return new SKColor(65, 76, 91, 238);
            }
        }

        private static SKColor GetPlatformColor(string source)
        {
            if (string.Equals(source, "Radarr", StringComparison.OrdinalIgnoreCase))
                return new SKColor(190, 105, 25, 235);
            if (string.Equals(source, "Sonarr", StringComparison.OrdinalIgnoreCase))
                return new SKColor(66, 150, 210, 245);
            if (string.Equals(source, "Lidarr", StringComparison.OrdinalIgnoreCase))
                return new SKColor(24, 132, 78, 240);
            return new SKColor(65, 76, 91, 235);
        }

        private static string GetNotificationBadgeLabel(BaseItem item)
        {
            var persistedLabel = GetProviderId(item, "SmdNotificationBadge");
            return !string.IsNullOrWhiteSpace(persistedLabel)
                ? persistedLabel
                : NotificationPresentation.GetTileBadgeLabel(
                    GetProviderId(item, "SmdNotificationStatus"),
                    GetProviderId(item, "SmdNotificationMessage"),
                    GetProviderId(item, "SmdNotificationSource"));
        }

        private static bool IsNotificationEvent(BaseItem item)
        {
            return string.Equals(GetProviderId(item, "SmdNotificationEvent"), "1", StringComparison.Ordinal);
        }

        private static bool HasNotificationMetadata(BaseItem item)
        {
            return !string.IsNullOrWhiteSpace(GetProviderId(item, "SmdNotificationSource")) ||
                !string.IsNullOrWhiteSpace(GetProviderId(item, "SmdNotificationStatus")) ||
                !string.IsNullOrWhiteSpace(GetProviderId(item, "SmdNotificationBadge"));
        }

        private static void DrawBadge(SKCanvas canvas, int imageWidth, int imageHeight, BaseItem item, string status)
        {
            var label = GetBadgeText(status);
            if (string.IsNullOrWhiteSpace(label)) return;
            DrawHorizontalBanner(canvas, imageWidth, imageHeight, GetBadgeColor(status, item), label);
        }

        private static void SaveBitmap(SKBitmap bitmap, string outputFile, SKEncodedImageFormat format)
        {
            using (var image = SKImage.FromBitmap(bitmap))
            using (var encoded = image.Encode(format, 95))
            {
                if (encoded == null) throw new InvalidOperationException("Das Status-Badge konnte nicht encodiert werden.");
                var outputDirectory = Path.GetDirectoryName(outputFile);
                if (!string.IsNullOrWhiteSpace(outputDirectory)) Directory.CreateDirectory(outputDirectory);
                using (var output = File.Open(outputFile, FileMode.Create, FileAccess.Write, FileShare.None))
                    encoded.SaveTo(output);
            }
        }

        private static bool TryGetOutputFormat(string outputFile, out SKEncodedImageFormat format)
        {
            var extension = Path.GetExtension(outputFile) ?? string.Empty;
            if (string.Equals(extension, ".png", StringComparison.OrdinalIgnoreCase))
            {
                format = SKEncodedImageFormat.Png;
                return true;
            }
            if (string.Equals(extension, ".webp", StringComparison.OrdinalIgnoreCase))
            {
                format = SKEncodedImageFormat.Webp;
                return true;
            }
            if (string.Equals(extension, ".jpg", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(extension, ".jpeg", StringComparison.OrdinalIgnoreCase))
            {
                format = SKEncodedImageFormat.Jpeg;
                return true;
            }
            format = SKEncodedImageFormat.Png;
            return false;
        }

        private static Task CopyImageAsync(string inputFile, string outputFile)
        {
            return Task.Run(() => CopyImage(inputFile, outputFile));
        }

        private static void CopyImage(string inputFile, string outputFile)
        {
            var directory = Path.GetDirectoryName(outputFile);
            if (!string.IsNullOrWhiteSpace(directory)) Directory.CreateDirectory(directory);
            if (string.Equals(Path.GetFullPath(inputFile), Path.GetFullPath(outputFile), StringComparison.OrdinalIgnoreCase)) return;
            File.Copy(inputFile, outputFile, true);
        }

        private static string GetEffectivePresenceCode(BaseItem item)
        {
            string liveStatus;
            if (LidarrPresenceService.IsSmartMediaDiscoveryArtist(item))
            {
                var lidarrStatus = LidarrPresenceService.GetProviderString(item, "SmdLidarrPresence");
                return string.Equals(lidarrStatus, "L", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(lidarrStatus, "NEW", StringComparison.OrdinalIgnoreCase) ? lidarrStatus.ToUpperInvariant() : null;
            }
            if (SeriesPresenceService.IsSmartMediaDiscoverySeries(item))
            {
                if (SeriesPresenceStatusRegistry.TryGetStatus(item, out liveStatus))
                {
                    LogPresenceCorrection(item, "SmdSeriesPresence", liveStatus, "Serie");
                    return liveStatus;
                }
                // Do not resurrect a persisted SmdSeriesPresence value when no current
                // snapshot can verify it. An absent/unknown badge is safer than stale E.
                return null;
            }
            if (MoviePresenceService.IsSmartMediaDiscoveryItem(item))
            {
                if (MoviePresenceStatusRegistry.TryGetStatus(item, out liveStatus))
                {
                    LogPresenceCorrection(item, "SmdPresence", liveStatus, "Film");
                    return liveStatus;
                }
                // Do not resurrect a persisted SmdPresence value when no current
                // snapshot can verify it. An absent/unknown badge is safer than stale E.
                return null;
            }
            return null;
        }

        private static void LogPresenceCorrection(BaseItem item, string providerKey, string liveStatus, string mediaType)
        {
            var persistedStatus = GetProviderId(item, providerKey);
            if (string.Equals(persistedStatus, liveStatus, StringComparison.OrdinalIgnoreCase)) return;
            LogDiagnosticOnce("presence-live-correction-" + GetDiagnosticItemKey(item) + "-" + liveStatus,
                "SMD-PRESENCE LIVE-REPAIR: Veraltete Kachelmarkierung ersetzt | Typ={0} | Titel={1} | ItemId={2} | Gespeichert={3} | Aktuell={4}",
                mediaType, item == null ? "(null)" : item.Name ?? "(ohne Titel)", GetDiagnosticItemKey(item),
                string.IsNullOrWhiteSpace(persistedStatus) ? "-" : persistedStatus, liveStatus ?? "-");
        }

        private static string GetBadgeText(string code)
        {
            switch ((code ?? string.Empty).Trim().ToUpperInvariant())
            {
                case "E": return "E";
                case "R": return "R";
                case "ER": return "E+R";
                case "S": return "S";
                case "ES": return "E+S";
                case "L": return "L";
                case "NEW": return "NEU";
                case "EQ": return "E?";
                case "RQ": return "R?";
                case "SQ": return "S?";
                default: return null;
            }
        }

        private static SKColor GetBadgeColor(string code, BaseItem item)
        {
            if (LidarrPresenceService.IsSmartMediaDiscoveryArtist(item) &&
                (string.Equals(code, "L", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(code, "NEW", StringComparison.OrdinalIgnoreCase)))
                return GetPlatformColor("Lidarr");

            switch ((code ?? string.Empty).Trim().ToUpperInvariant())
            {
                // Pure Emby-only results use the colour of the media type's Arr target.
                // Movie results are Radarr-orange; series results are Sonarr-light-blue.
                case "E":
                    if (MoviePresenceService.IsSmartMediaDiscoveryItem(item))
                        return GetPlatformColor("Radarr");
                    if (SeriesPresenceService.IsSmartMediaDiscoverySeries(item))
                        return GetPlatformColor("Sonarr");
                    return new SKColor(35, 105, 190, 235);
                case "R":
                case "ER":
                case "RQ": return GetPlatformColor("Radarr");

                // Sonarr-related states use a distinct light blue; Radarr remains orange.
                case "S":
                case "ES":
                case "SQ": return GetPlatformColor("Sonarr");

                // NEW has no service letter. Resolve its color from the existing Emby
                // discovery-item type so mixed and single-type lists behave identically.
                case "NEW":
                    if (SeriesPresenceService.IsSmartMediaDiscoverySeries(item))
                        return GetPlatformColor("Sonarr");
                    if (MoviePresenceService.IsSmartMediaDiscoveryItem(item))
                        return GetPlatformColor("Radarr");
                    return new SKColor(65, 76, 91, 235);

                // An uncertain Emby lookup has no Radarr/Sonarr ownership yet.
                case "L": return GetPlatformColor("Lidarr");
                case "EQ": return new SKColor(165, 115, 24, 240);
                default: return new SKColor(55, 65, 81, 235);
            }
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
