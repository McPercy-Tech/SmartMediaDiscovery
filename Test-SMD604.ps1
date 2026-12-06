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

Write-Host 'Smart Media Discovery 6.0.4 – statische Paketprüfung (read-only)' -ForegroundColor Cyan
try {
    $csproj = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscovery.ChannelPoC.csproj'
    $build = Read-Source 'Build-And-Install.ps1'
    $packageVersion = (Read-Source 'PACKAGE-VERSION.txt').Trim()
    $version = Read-Source 'VERSION.txt'
    Write-Check 'Paketversion' ($packageVersion -eq '6.0.4' -and $version.Contains('Plugin Assembly 6.0.4.0')) 'Paket 6.0.4 / Assembly 6.0.4.0'
    Write-Check 'Projekt- und Installer-Version' ($csproj.Contains('<Version>6.0.4</Version>') -and $csproj.Contains('<AssemblyVersion>6.0.4.0</AssemblyVersion>') -and $csproj.Contains('<FileVersion>6.0.4.0</FileVersion>') -and $build.Contains("`$ProductVersion = '6.0.4'") -and $build.Contains("`$PluginAssemblyVersion = '6.0.4.0'") -and $build.Contains("'SMD-6.0.4-'")) 'Projekt, Build und Installer konsistent'

    $lidarrClient = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\LidarrClient.cs'
    Write-Check 'Lidarr-Payload-Serialisierung' ([regex]::IsMatch($lidarrClient, '\[DataContract\]\s+internal sealed class LidarrArtistAdd') -and $lidarrClient.Contains('private static string Serialize(object value)') -and $lidarrClient.Contains('new DataContractJsonSerializer(value.GetType()).WriteObject(stream, value)') -and -not $lidarrClient.Contains('private static string Serialize<T>(T value)')) 'Payload wird über den konkreten Laufzeittyp serialisiert'
    Write-Check 'Lidarr-Add bleibt Herz-only' ((Read-Source 'src\SmartMediaDiscovery.ChannelPoC\LidarrFavoriteEventProbe.cs').Contains('LidarrClient.AddArtist') -and (Read-Source 'src\SmartMediaDiscovery.ChannelPoC\LidarrFavoriteEventProbe.cs').Contains('e.UserData.IsFavorite')) 'Nur explizites Favorisieren ruft AddArtist auf'

    $channel = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscoveryChannel.cs'
    $movieMethod = Get-Method $channel 'private ChannelItemInfo CreateMovieItem' 'private static bool ShouldRequestMetadataRefresh'
    $seriesMethod = Get-Method $channel 'private ChannelItemInfo CreateSeriesItem' 'private ChannelItemResult GetCategoryItems'
    $artistMethod = Get-Method $channel 'private ChannelItemInfo CreateLidarrArtistItem' 'private static ProviderIdDictionary CreateMDBListArtworkProviderIds'
    $noticeMethod = Get-Method $channel 'private ChannelItemResult CreateNotificationItems' 'private ChannelItemResult GetRadarrSearchResults'
    Write-Check 'Fallback in Radarr/Film-Pfaden' ($movieMethod.Contains('SmdFallbackArtwork') -and $movieMethod.Contains('string.IsNullOrWhiteSpace(movie.ImageUrl)')) 'Fehlendes Filmcover markiert neutrale Ersatzgrafik'
    Write-Check 'Fallback in Sonarr/Serien-Pfaden' ($seriesMethod.Contains('SmdFallbackArtwork') -and $seriesMethod.Contains('string.IsNullOrWhiteSpace(series.ImageUrl)')) 'Fehlendes Seriencover markiert neutrale Ersatzgrafik'
    Write-Check 'Fallback in Lidarr-Künstlerpfad' ($artistMethod.Contains('SmdFallbackArtwork') -and $artistMethod.Contains('string.IsNullOrWhiteSpace(artist.ImageUrl)') -and $artistMethod.Contains('["SmdFallbackArtwork"] = "2"')) 'Fehlendes Künstlercover markiert neutrale Ersatzgrafik'
    Write-Check 'Fallback in Benachrichtigungen' ($noticeMethod.Contains('SmdFallbackArtwork') -and $noticeMethod.Contains('string.IsNullOrWhiteSpace(notification.PosterUrl)') -and $noticeMethod.Contains('["SmdFallbackArtwork"] = "2"')) 'Fehlendes Benachrichtigungscover markiert neutrale Ersatzgrafik'

    $imageProvider = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\MDBListFolderImageProvider.cs'
    $fallbackAsset = Join-Path $Root 'src\SmartMediaDiscovery.ChannelPoC\Assets\smd-fallback-poster.png'
    Write-Check 'Dynamischer Fallback-Bildanbieter' ($imageProvider.Contains('FallbackProviderId = "SmdFallbackArtwork"') -and $imageProvider.Contains('FallbackResourceName') -and $imageProvider.Contains('(isFallback && !hasPrimary)') -and $imageProvider.Contains('Format = ImageFormat.Png') -and $imageProvider.Contains('Stream = stream') -and -not $imageProvider.Contains('HasImage =') -and -not $imageProvider.Contains('IsFallbackImage =') -and (Test-Path -LiteralPath $fallbackAsset -PathType Leaf)) 'Neutrale PNG wird nur bereitgestellt, wenn noch kein Primary-Bild vorhanden ist; Response nutzt nur offizielle API-Eigenschaften'
    Write-Check 'Fallback-Ressource eingebettet' ($csproj.Contains('Assets\smd-fallback-poster.png') -and $csproj.Contains('Assets.smd-fallback-poster.png')) 'PNG wird in die Plugin-Assembly eingebettet'

    $enhancer = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\MovieStatusImageEnhancer.cs'
    Write-Check 'Radarr orange' ($enhancer.Contains('return new SKColor(190, 105, 25, 235);') -and $enhancer.Contains('GetPlatformColor("Radarr")')) 'Listen- und Benachrichtigungsbanner verwenden Orange'
    Write-Check 'Sonarr hellblau' ($enhancer.Contains('return new SKColor(66, 150, 210, 245);') -and $enhancer.Contains('GetPlatformColor("Sonarr")')) 'Listen- und Benachrichtigungsbanner verwenden Hellblau'
    Write-Check 'Lidarr grün' ($enhancer.Contains('return new SKColor(24, 132, 78, 240);') -and $enhancer.Contains('GetPlatformColor("Lidarr")')) 'Listen- und Benachrichtigungsbanner verwenden Grün'
    Write-Check 'Benachrichtigungen nach Quelle gefärbt' ($enhancer.Contains('GetNotificationColor(notificationSource, notificationStatus)') -and $enhancer.Contains('GetNotificationColor(string source, string status)')) 'Quellenfarbe bleibt unabhängig vom Ereignisstatus'
    Write-Check 'Banner-Typografie unverändert' ($enhancer.Contains('SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold)') -and $enhancer.Contains('var targetTextSize = Math.Max(1f, Math.Min(imageWidth * 0.065f, bannerHeight * 0.60f));') -and $enhancer.Contains('DrawHorizontalBanner(SKCanvas canvas, int imageWidth, int imageHeight,')) 'Arial Bold, Schriftgrößenberechnung und Bannergeometrie bleiben bestehen'
    Write-Check 'Bild-Cacheversionen erneuert' ($enhancer.Contains('SMD-cover-banner-v18-artwork-diagnostics') -and $enhancer.Contains('notification-banner-v7-platform-colors-') -and $enhancer.Contains('media-palette-v6-unified-radarr-orange-sonarr-skyblue-lidarr-green')) 'Vorhandene Status- und Benachrichtigungsbilder werden neu gerendert'

    $store = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\RadarrSearchResultStore.cs'
    Write-Check 'Channel-DataVersion 74' ($store.Contains('_dataVersion = 74')) 'Kanal- und Bild-Caches werden erneuert'

    $provider = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\MDBListFolderImageProvider.cs'
    $about = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscoveryChannel.cs'
    $visualProbe = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\VisualPipelineProbe.cs'
    $photoFallbackAsset = Join-Path $Root 'src\SmartMediaDiscovery.ChannelPoC\Assets\smd-fallback-photo.png'
    $aboutAsset = Join-Path $Root 'src\SmartMediaDiscovery.ChannelPoC\Assets\about-smd.png'
    Write-Check 'Quadratischer Photo-Fallback' ($provider.Contains('PhotoFallbackProviderValue = "2"') -and $provider.Contains('string.Equals(fallbackMarker, PhotoFallbackProviderValue') -and $provider.Contains('isPhotoFallback ? PhotoFallbackResourceName') -and (Test-Path -LiteralPath $photoFallbackAsset -PathType Leaf)) 'Photo-Elemente ohne Primary erhalten eine 1:1-Grafik'
    Write-Check 'About-SMD-Root-Artwork' ($about.Contains('CreateMDBListArtworkProviderIds("about-smd")') -and $provider.Contains('AboutRootArtworkValue = "about-smd"') -and (Test-Path -LiteralPath $aboutAsset -PathType Leaf)) 'Root-Kachel trägt explizite ProviderId und eigene Grafik'
    Write-Check 'Neue Assets eingebettet' ($csproj.Contains('Assets\about-smd.png') -and $csproj.Contains('Assets\smd-fallback-photo.png')) 'Beide neuen PNG-Dateien sind EmbeddedResource'
    Write-Check 'Bildprovider-Laufzeitdiagnose' ($provider.Contains('SMD-CHANNEL-ARTWORK: Supports') -and $provider.Contains('SMD-CHANNEL-ARTWORK: GetImage liefert PNG') -and $visualProbe.Contains('MDBListFolderImageProvider.ConfigureDiagnosticsLogger')) 'Provider-Aufruf, Ressourcenwahl und Bildschutz sind im Emby-Log sichtbar'
    Write-Check 'Suchkachel-Enhancer-Diagnose' ($enhancer.Contains('Supports für Suchkachel') -and $enhancer.Contains('EnhanceImageAsync für Suchkachel aufgerufen') -and $enhancer.Contains('Suchkachel-Banner erfolgreich gerendert')) 'SMD-Bannerpipeline wird für Suchkacheln protokolliert'
    Write-Check 'Help-Artwork-Sollwert' ($visualProbe.Contains('HelpArtworkEmbedded={7}/9') -and $visualProbe.Contains('helpArtworkCount != 9') -and $visualProbe.Contains('AboutRootArtworkEmbedded={5}') -and $visualProbe.Contains('PhotoFallbackEmbedded={6}')) 'Startdiagnose erwartet neun Hilfebilder'

    $gateway = Read-Source 'gateway\SMD.SearchGateway\SearchInterceptor.cs'
    $options = Read-Source 'gateway\SMD.SearchGateway\GatewayOptions.cs'
    $settings = Read-Source 'gateway\SMD.SearchGateway\appsettings.json'
    Write-Check 'Sucharchitektur unverändert' ($options.Contains('MaximumSmdWaitMilliseconds { get; set; } = 15000') -and $settings.Contains('"MaximumSmdWaitMilliseconds": 15000') -and $gateway.Contains('Math.Clamp(_options.MaximumSmdWaitMilliseconds, 1000, 30000)')) '15 Sekunden Schutzgrenze bleibt erhalten'
    Write-Check 'Debounce unverändert' ((Read-Source 'gateway\SMD.SearchGateway\appsettings.json').Contains('"DebounceMilliseconds": 500')) '500-ms-Debounce bleibt erhalten'

    $regression = Read-Source 'REGRESSION-TESTS.md'
    $manifest = Read-Source 'PACKAGE-MANIFEST.md'
    $verify = Read-Source 'Verify-Package.ps1'
    Write-Check 'Regressionstestplan' ($regression.Contains('## 6.0.4') -and $regression.Contains('Cover-Fallback') -and $regression.Contains('Lidarr-Herz-Fix') -and $regression.Contains('Plattformfarben')) 'Alle neuen und bestehenden Abnahmepunkte dokumentiert'
    Write-Check 'Paketverifier' ($verify.Contains('Test-SMD604.ps1') -and $verify.Contains('Assets\smd-fallback-poster.png') -and $manifest.Contains('6.0.4')) 'Neue Testdatei und Bildressource im Paketmanifest/-verifier enthalten'
}
catch {
    Write-Check 'Prüfung ausführbar' $false $_.Exception.Message
}

Write-Host ''
Write-Host ("Bestanden: {0} | Fehlgeschlagen: {1}" -f $script:Passed, $script:Failed)
if ($script:Failed -eq 0) {
    Write-Host 'Alle lokalen SMD-6.0.4-Quelltextprüfungen bestanden.' -ForegroundColor Green
    Write-Host 'Hinweis: Dies ist kein .NET-Build und ersetzt keinen Windows-/Emby-/Clienttest.' -ForegroundColor Yellow
    exit 0
}
exit 1
