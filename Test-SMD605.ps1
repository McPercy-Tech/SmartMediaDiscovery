# HISTORISCHER QUELLTEXTTEST für SMD 6.0.5. Der Test erwartet die damalige direkte MDBList-Artwork-Zuordnung und ist für SMD 6.0.6 nicht gültig.
$ErrorActionPreference = 'Stop'
$Root = $PSScriptRoot
$script:Passed = 0
$script:Failed = 0

function Read-Source([string]$RelativePath) {
    $Path = Join-Path $Root $RelativePath
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { throw "Datei fehlt: $RelativePath" }
    return [System.IO.File]::ReadAllText($Path, [System.Text.Encoding]::UTF8)
}
function Write-Check([string]$Name, [bool]$Passed, [string]$Detail) {
    if ($Passed) { $script:Passed++; Write-Host ("OK   {0} – {1}" -f $Name, $Detail) -ForegroundColor Green }
    else { $script:Failed++; Write-Host ("FEHLER {0} – {1}" -f $Name, $Detail) -ForegroundColor Red }
}
function Get-Method([string]$Source, [string]$Start, [string]$End) {
    $startIndex = $Source.IndexOf($Start, [System.StringComparison]::Ordinal)
    if ($startIndex -lt 0) { return '' }
    $endIndex = $Source.IndexOf($End, $startIndex + $Start.Length, [System.StringComparison]::Ordinal)
    if ($endIndex -lt 0) { return $Source.Substring($startIndex) }
    return $Source.Substring($startIndex, $endIndex - $startIndex)
}

Write-Host 'Smart Media Discovery 6.0.5 – statische Paketprüfung (read-only)' -ForegroundColor Cyan
try {
    $csproj = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscovery.ChannelPoC.csproj'
    $build = Read-Source 'Build-And-Install.ps1'
    $packageVersion = (Read-Source 'PACKAGE-VERSION.txt').Trim()
    $version = Read-Source 'VERSION.txt'
    Write-Check 'Paketversion' ($packageVersion -eq '6.0.5' -and $version.Contains('Plugin Assembly 6.0.5.0')) 'Paket 6.0.5 / Assembly 6.0.5.0'
    Write-Check 'Projekt- und Installer-Version' ($csproj.Contains('<Version>6.0.5</Version>') -and $csproj.Contains('<AssemblyVersion>6.0.5.0</AssemblyVersion>') -and $csproj.Contains('<FileVersion>6.0.5.0</FileVersion>') -and $build.Contains("`$ProductVersion = '6.0.5'") -and $build.Contains("`$PluginAssemblyVersion = '6.0.5.0'") -and $build.Contains("'SMD-6.0.5-'")) 'Projekt, Build und Installer konsistent'

    $service = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmdArtworkService.cs'
    $urls = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmdArtworkUrls.cs'
    Write-Check 'Artwork-API-Route' ($service.Contains('[Route("/SMD/Artwork/{Asset}", "GET")]') -and $service.Contains('[Unauthenticated]')) 'Interner PNG-Endpunkt ist als GET-Route registriert'
    Write-Check 'Whitelisted Assets' ($service.Contains('SmdArtworkAssets') -and $service.Contains('TryGetResourceName') -and $service.Contains('GetManifestResourceStream(resourceName)') -and $service.Contains('smd-fallback-poster.png') -and $service.Contains('smd-fallback-photo.png') -and $service.Contains('about-smd.png') -and $service.Contains('help-sources.png')) 'Nur fest eingetragene eingebettete PNGs werden ausgeliefert'
    Write-Check 'PNG-HTTP-Antwort' ($service.Contains('ResultFactory.GetResult(Request, stream, "image/png", ResponseHeaders)') -and $service.Contains('["Cache-Control"]')) 'Antwort setzt image/png und Cache-Control'
    Write-Check 'Loopback-URL und Backend-Port' ($urls.Contains('http://127.0.0.1:') -and $urls.Contains('SearchGatewayBackendPort') -and $urls.Contains('/emby/SMD/Artwork/') -and $urls.Contains('?v=') -and $urls.Contains('UrlRevision = "605"')) 'URL nutzt den internen Emby-Port und eine neue Cachekennung'

    $channel = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscoveryChannel.cs'
    $movieMethod = Get-Method $channel 'private ChannelItemInfo CreateMovieItem' 'private static bool ShouldRequestMetadataRefresh'
    $seriesMethod = Get-Method $channel 'private ChannelItemInfo CreateSeriesItem' 'private ChannelItemResult GetCategoryItems'
    $artistMethod = Get-Method $channel 'private ChannelItemInfo CreateLidarrArtistItem' 'private static ProviderIdDictionary CreateMDBListArtworkProviderIds'
    $noticeMethod = Get-Method $channel 'private ChannelItemResult CreateNotificationItems' 'private ChannelItemResult GetRadarrSearchResults'
    Write-Check 'Radarr-Fallback-ImageUrl' ($movieMethod.Contains('!string.IsNullOrWhiteSpace(movie.ImageUrl) ? movie.ImageUrl.Trim() : SmdArtworkUrls.GetFallbackPosterUrl()') -and $movieMethod.Contains('SMD-ARTWORK-IMAGEURL')) 'Originaler Quellposter bleibt erste Wahl, sonst Hochkant-Fallback'
    Write-Check 'Sonarr-Fallback-ImageUrl' ($seriesMethod.Contains('!string.IsNullOrWhiteSpace(series.ImageUrl) ? series.ImageUrl.Trim() : SmdArtworkUrls.GetFallbackPosterUrl()') -and $seriesMethod.Contains('SMD-ARTWORK-IMAGEURL')) 'Originaler Quellposter bleibt erste Wahl, sonst Hochkant-Fallback'
    Write-Check 'Lidarr-Fallback-ImageUrl' ($artistMethod.Contains('!string.IsNullOrWhiteSpace(artist.ImageUrl) ? artist.ImageUrl.Trim() : SmdArtworkUrls.GetFallbackPhotoUrl()') -and $artistMethod.Contains('SmdFallbackArtwork')) 'Originales Künstlerbild bleibt erste Wahl, sonst quadratischer Fallback'
    Write-Check 'Benachrichtigungs-Fallback nach Quelle' ($noticeMethod.Contains('notificationImageUrl') -and $noticeMethod.Contains('GetFallbackPhotoUrl()') -and $noticeMethod.Contains('GetFallbackPosterUrl()') -and $noticeMethod.Contains('notification.PosterUrl.Trim()')) 'Gespeicherte Poster bleiben erhalten, fehlende Bilder nutzen quellenabhängiges Format'
    Write-Check 'About-SMD- und Hilfe-Artwork' ($channel.Contains('ImageUrl = SmdArtworkUrls.GetArtworkUrl("about-smd")') -and $channel.Contains('ImageUrl = SmdArtworkUrls.GetArtworkUrl(document.ArtworkKey)')) 'Root-Kachel und alle neun Hilfe-Kacheln erhalten direkte Bild-URLs'
    Write-Check 'MDBList-Navigationsartwork' ($channel.Contains('GetArtworkUrl("mdblist-root")') -and $channel.Contains('GetArtworkUrl("mdblist-list")')) 'Root- und Listen-Kacheln erhalten ihre direkten eingebetteten Grafiken'

    $enhancer = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\MovieStatusImageEnhancer.cs'
    Write-Check 'Enhancer-Cacheversion v19' ($enhancer.Contains('SMD-cover-banner-v19-direct-fallback-url')) 'Fallback-Banner werden neu gerendert'
    Write-Check 'Radarr orange' ($enhancer.Contains('return new SKColor(190, 105, 25, 235);') -and $enhancer.Contains('GetPlatformColor("Radarr")')) 'Radarr-Listen- und Benachrichtigungsbanner bleiben orange'
    Write-Check 'Sonarr hellblau' ($enhancer.Contains('return new SKColor(66, 150, 210, 245);') -and $enhancer.Contains('GetPlatformColor("Sonarr")')) 'Sonarr-Listen- und Benachrichtigungsbanner bleiben hellblau'
    Write-Check 'Lidarr grün' ($enhancer.Contains('return new SKColor(24, 132, 78, 240);') -and $enhancer.Contains('GetPlatformColor("Lidarr")')) 'Lidarr-Listen- und Benachrichtigungsbanner bleiben grün'
    Write-Check 'Banner-Typografie und Geometrie unverändert' ($enhancer.Contains('SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold)') -and $enhancer.Contains('var targetTextSize = Math.Max(1f, Math.Min(imageWidth * 0.065f, bannerHeight * 0.60f));') -and $enhancer.Contains('DrawHorizontalBanner(SKCanvas canvas, int imageWidth, int imageHeight,')) 'Arial Bold, Schriftgrößenberechnung und Bannergeometrie unverändert'

    $store = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\RadarrSearchResultStore.cs'
    $channelVersion = $store.Contains('_dataVersion = 75')
    Write-Check 'Channel-DataVersion 75' $channelVersion 'Channel- und Bild-Caches werden erneuert'
    Write-Check 'Metadatenmarker v47' ($channel.Contains('metadata-refresh-v47')) 'Vorhandene Kanalobjekte erhalten einen erneuten ImageUrl-/Metadatenpass'

    $gateway = Read-Source 'gateway\SMD.SearchGateway\SearchInterceptor.cs'
    $options = Read-Source 'gateway\SMD.SearchGateway\GatewayOptions.cs'
    $settings = Read-Source 'gateway\SMD.SearchGateway\appsettings.json'
    Write-Check 'Sucharchitektur unverändert' ($options.Contains('MaximumSmdWaitMilliseconds { get; set; } = 15000') -and $settings.Contains('"MaximumSmdWaitMilliseconds": 15000') -and $gateway.Contains('Math.Clamp(_options.MaximumSmdWaitMilliseconds, 1000, 30000)')) '15 Sekunden Schutzgrenze bleibt erhalten'
    Write-Check 'Debounce unverändert' ($settings.Contains('"DebounceMilliseconds": 500')) '500-ms-Debounce bleibt erhalten'

    $regression = Read-Source 'REGRESSION-TESTS.md'
    $manifest = Read-Source 'PACKAGE-MANIFEST.md'
    $endpointTest = Read-Source 'Test-SMD605-Endpoint.ps1'
    $verify = Read-Source 'Verify-Package.ps1'
    Write-Check 'Regressionstestplan' ($regression.Contains('## 6.0.5') -and $regression.Contains('neutrale Hochkant-Ersatzgrafik') -and $regression.Contains('Photo-Ersatzgrafik') -and $regression.Contains('Banner')) 'Runtime-Abnahmepunkte für Hochkant-/Photo-Fallback und Statusbanner dokumentiert'
    Write-Check 'Paketverifier' ($verify.Contains('Test-SMD605.ps1') -and $verify.Contains('Test-SMD605-Endpoint.ps1') -and $verify.Contains('SmdArtworkService.cs') -and $manifest.Contains('6.0.5')) 'Testdateien, Endpunktcode und Versionsmanifest enthalten'
    Write-Check 'Laufzeit-Endpunkttest' ($endpointTest.Contains('HttpWebRequest') -and $endpointTest.Contains('image/png') -and $endpointTest.Contains('ExpectedPngSignature') -and $endpointTest.Contains('smd-fallback-poster.png')) 'Prüft nach Emby-Neustart HTTP 200, PNG-MIME-Type und echte PNG-Signatur für alle 14 Assets'
}
catch {
    Write-Check 'Prüfung ausführbar' $false $_.Exception.Message
}

Write-Host ''
Write-Host ("Bestanden: {0} | Fehlgeschlagen: {1}" -f $script:Passed, $script:Failed)
if ($script:Failed -eq 0) {
    Write-Host 'Alle lokalen SMD-6.0.5-Quelltextprüfungen bestanden.' -ForegroundColor Green
    Write-Host 'Hinweis: Dies ist kein .NET-Build und ersetzt keinen Windows-/Emby-/Clienttest.' -ForegroundColor Yellow
    exit 0
}
exit 1
