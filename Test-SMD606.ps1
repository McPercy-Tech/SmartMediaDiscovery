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
function Test-All([string]$Text, [string[]]$Needles) {
    foreach ($Needle in $Needles) { if (-not $Text.Contains($Needle)) { return $false } }
    return $true
}

Write-Host 'Smart Media Discovery 6.0.6 – statische Paket- und Artworkprüfung (read-only)' -ForegroundColor Cyan
try {
    $csproj = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscovery.ChannelPoC.csproj'
    $build = Read-Source 'Build-And-Install.ps1'
    $packageVersion = (Read-Source 'PACKAGE-VERSION.txt').Trim()
    $version = Read-Source 'VERSION.txt'
    Write-Check 'Paketversion' ($packageVersion -eq '6.0.6' -and $version.Contains('Plugin Assembly 6.0.6.0') -and $version.Contains('Channel-DataVersion 76')) 'Paket 6.0.6 / Assembly 6.0.6.0 / Channel-DataVersion 76'
    Write-Check 'Projekt- und Installer-Version' ((Test-All $csproj @('<Version>6.0.6</Version>','<AssemblyVersion>6.0.6.0</AssemblyVersion>','<FileVersion>6.0.6.0</FileVersion>')) -and (Test-All $build @("`$ProductVersion = '6.0.6'","`$PluginAssemblyVersion = '6.0.6.0'","SMD-6.0.6-"))) 'Projekt, Assembly, Installer und Staging-Verzeichnis konsistent'

    $assetNames = @(
        'nav-filme.png','nav-serien.png','nav-filme-serien.png','nav-musik.png',
        'nav-benachrichtigungen.png','nav-suche.png','nav-sonstige-listen.png','nav-mdblist.png',
        'about-smd.png','smd-fallback-poster.png','smd-fallback-photo.png',
        'help-settings.png','help-movies.png','help-series.png','help-music.png','help-mixed.png',
        'help-global-search.png','help-notifications.png','help-technical.png','help-sources.png'
    )
    $assetsDir = Join-Path $Root 'src\SmartMediaDiscovery.ChannelPoC\Assets'
    $allAssetsExist = $true
    foreach ($Asset in $assetNames) {
        $assetPath = Join-Path $assetsDir $Asset
        if (-not (Test-Path -LiteralPath $assetPath -PathType Leaf)) { $allAssetsExist = $false }
        if (-not $csproj.Contains('Assets\' + $Asset)) { $allAssetsExist = $false }
    }
    Write-Check '20 eingebettete PNG-Ressourcen' $allAssetsExist '8 Navigation, 9 Hilfe, About-SMD und 2 Fallbacks vorhanden und im Projekt eingebettet'

    $service = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmdArtworkService.cs'
    $urls = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmdArtworkUrls.cs'
    Write-Check 'Artwork-API-Route' ($service.Contains('[Route("/SMD/Artwork/{Asset}", "GET")]') -and $service.Contains('[Unauthenticated]')) 'Interner PNG-Endpunkt ist als GET-Route registriert'
    Write-Check 'Asset-Whitelist' ((Test-All $service @('TryGetResourceName','GetManifestResourceStream(resourceName)','nav-filme.png','nav-serien.png','nav-filme-serien.png','nav-musik.png','nav-benachrichtigungen.png','nav-suche.png','nav-sonstige-listen.png','nav-mdblist.png','help-sources.png','smd-fallback-poster.png','smd-fallback-photo.png')) -and (-not $service.Contains('mdblist-root.png')) -and (-not $service.Contains('mdblist-list.png'))) 'Nur fest eingetragene neue PNG-Ressourcen; alte statische MDBList-Listenbilder entfernt'
    Write-Check 'PNG-HTTP-Antwort' ($service.Contains('ResultFactory.GetResult(Request, stream, "image/png", ResponseHeaders)') -and $service.Contains('Cache-Control')) 'Antwort setzt image/png und Cache-Control'
    Write-Check 'Artwork-URL-Revision 606' (Test-All $urls @('http://127.0.0.1:','SearchGatewayBackendPort','/emby/SMD/Artwork/','UrlRevision = "606"')) 'Loopback-URL nutzt internen Emby-Port und frische Cachekennung v=606'

    $channel = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscoveryChannel.cs'
    $rootMethod = Get-Method $channel 'private ChannelItemResult CreateRootItems()' 'private static DateTimeOffset GetLatestNotificationDate()'
    $movieRoot = Get-Method $channel 'private ChannelItemResult CreateMovieRootItems()' 'private ChannelItemResult CreateOtherMovieListItems()'
    $seriesRoot = Get-Method $channel 'private ChannelItemResult CreateSeriesRootItems()' 'private ChannelItemResult CreateMusicRootItems()'
    $musicRoot = Get-Method $channel 'private ChannelItemResult CreateMusicRootItems()' 'private ChannelItemResult CreateMovieRootItems()'
    $noticeRoot = Get-Method $channel 'private ChannelItemResult CreateNotificationItems()' 'private ChannelItemResult CreateSeriesRootItems()'
    $movieLists = Get-Method $channel 'private ChannelItemResult CreateMDBListFolders(CancellationToken cancellationToken)' 'private ChannelItemResult GetMDBListItems'
    $seriesLists = Get-Method $channel 'private ChannelItemResult CreateMDBListSeriesFolders(CancellationToken cancellationToken)' 'private ChannelItemResult GetMDBListSeriesItems'
    $mixedLists = Get-Method $channel 'private ChannelItemResult CreateMDBListMixedFolders(CancellationToken cancellationToken)' 'private ChannelItemResult GetMDBListMixedItems'

    Write-Check 'Hauptkachel-Artworks' (Test-All $rootMethod @('GetArtworkUrl("nav-filme")','GetArtworkUrl("nav-serien")','GetArtworkUrl("nav-filme-serien")','GetArtworkUrl("nav-musik")','GetArtworkUrl("nav-benachrichtigungen")','GetArtworkUrl("about-smd")')) 'Filme, Serien, Filme + Serien, Musik und Benachrichtigungen haben feste SMD-Artworks; Über SMD bleibt auf bisheriger Grafik'
    $rootNames = @([regex]::Matches($rootMethod, 'Name = "([^"]+)"') | ForEach-Object { $_.Groups[1].Value })
    $expectedRootNames = @('Filme','Serien','Filme + Serien','Musik','Benachrichtigungen','Über Smart Media Discovery')
    $rootNamesUnique = (($rootNames | Sort-Object -Unique).Count -eq 6)
    $rootNamesComplete = (($expectedRootNames | Where-Object { $rootNames -notcontains $_ }).Count -eq 0)
    Write-Check 'Keine alten oder doppelten Hauptkacheln' ($rootNames.Count -eq 6 -and $rootNamesUnique -and $rootNamesComplete) 'Genau sechs vorgesehene Hauptbereiche; keine zusätzliche oder doppelte SMD-Navigationskachel'
    $legacyArtworkCleanup = Get-Method $channel 'private void ReconcileLegacyMDBListArtworkItems()' 'private ChannelItemResult CreateNotificationItems()'
    Write-Check 'Legacy-Listenbilder aus Emby-Cache entfernen' ($rootMethod.Contains('ReconcileLegacyMDBListArtworkItems();') -and (Test-All $legacyArtworkCleanup @('"mdblist-root"','"mdblist-list"','AnyProviderIdEquals','DeleteFileLocation = false','DeleteFromExternalProvider = false','_legacyMDBListArtworkCleanupCompleted = failed == 0'))) 'Nur alte SMD-MDBList-Ordner mit den früheren Artwork-Markern werden lokal entfernt und ohne starres Cover neu aufgebaut'
    Write-Check 'Filmunterkacheln' ($movieRoot.Contains('Name = "Radarr-Suche"') -and $movieRoot.Contains('Name = "MDB-Listen"') -and $movieRoot.Contains('Name = "Sonstige Listen"')) 'Filme enthält die drei vorgesehenen Unterkacheln'
    Write-Check 'Serienunterkacheln' ($seriesRoot.Contains('Name = "Sonarr-Suche"') -and $seriesRoot.Contains('Name = "MDB-Listen"')) 'Serien enthält Suche und MDB-Listen'
    Write-Check 'Musikunterkachel' ($musicRoot.Contains('Name = "Lidarr-Suche"')) 'Musik enthält nur Lidarr-Suche'
    Write-Check 'Universelles Such-Artwork' ((Test-All $movieRoot @('GetArtworkUrl("nav-suche")')) -and (Test-All $seriesRoot @('GetArtworkUrl("nav-suche")')) -and (Test-All $musicRoot @('GetArtworkUrl("nav-suche")'))) 'Radarr-, Sonarr- und Lidarr-Suche verwenden exakt nav-suche'
    Write-Check 'MDBList einheitliche Kachel' ($movieRoot.Contains('Id = CategoryMDBListRoot, Name = "MDB-Listen"') -and $seriesRoot.Contains('Name = "MDB-Listen"') -and $movieRoot.Contains('GetArtworkUrl("nav-mdblist")') -and $seriesRoot.Contains('GetArtworkUrl("nav-mdblist")') -and -not $channel.Contains('Name = "MDBList-Filmlisten"')) 'Filme und Serien heißen sichtbar MDB-Listen und nutzen dasselbe Artwork'
    $configuration = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\PluginConfiguration.cs'
    Write-Check 'MDBList-Einstellungsfelder erhalten' ($configuration.Contains('DisplayName("MDBList-Filmlisten")') -and $configuration.Contains('DisplayName("MDBList-Serienlisten")')) 'Gespeicherte Konfigurationsfelder bleiben unverändert'
    Write-Check 'Sonstige Listen Artwork' ($movieRoot.Contains('Name = "Sonstige Listen"') -and $movieRoot.Contains('GetArtworkUrl("nav-sonstige-listen")')) 'Sonstige Listen erhalten die freigegebene eigene Grafik'
    Write-Check 'MDBList-Einzellisten dynamisch' ($movieLists.Contains('ForceUpdate = true') -and $seriesLists.Contains('ForceUpdate = true') -and $mixedLists.Contains('ForceUpdate = true') -and -not $movieLists.Contains('ImageUrl =') -and -not $seriesLists.Contains('ImageUrl =') -and -not $mixedLists.Contains('ImageUrl =') -and -not $movieLists.Contains('ProviderIds =') -and -not $seriesLists.Contains('ProviderIds =') -and -not $mixedLists.Contains('ProviderIds =') -and -not $movieLists.Contains('GetArtworkUrl(') -and -not $seriesLists.Contains('GetArtworkUrl(') -and -not $mixedLists.Contains('GetArtworkUrl(')) 'Einzelne Film-, Serien- und gemischte MDBList-Listen haben weder ImageUrl noch SMD-ProviderId; Emby kann erste Listenposter dynamisch verwenden'
    Write-Check 'Benachrichtigungs-Einzelcover erhalten' ($noticeRoot.Contains('notification.PosterUrl.Trim()') -and $noticeRoot.Contains('GetFallbackPosterUrl()') -and $noticeRoot.Contains('GetFallbackPhotoUrl()') -and $noticeRoot.Contains('ImageUrl = notificationImageUrl')) 'Einzelne Meldungen behalten Quellposter bzw. quellenabhängigen Fallback mit Statusbanner'
    Write-Check 'Hilfe-Katalog unverändert' (([regex]::Matches((Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmdHelpContent.cs'),'new SmdHelpDocument\(').Count -eq 9) -and (Test-All (Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmdHelpContent.cs') @('smd-help-settings-5-0-photo-v2','smd-help-movies-5-0-photo-v2','smd-help-series-5-0-photo-v2','smd-help-music-6-0-1-photo-v1','smd-help-mixed-5-0-1-photo-v1','smd-help-global-search-5-0-photo-v2','smd-help-notifications-5-0-photo-v2','smd-help-technical-5-0-photo-v2','smd-help-sources-5-0-photo-v2'))) 'Alle neun Hilfe-IDs und Artwork-Zuordnungen bleiben erhalten'

    $enhancer = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\MovieStatusImageEnhancer.cs'
    Write-Check 'Enhancer-Cacheversion v20' ($enhancer.Contains('SMD-cover-banner-v20-smd606-navigation-artwork')) 'Vorhandene Statusbanner werden neu gerendert'
    Write-Check 'Radarr orange' ($enhancer.Contains('GetPlatformColor("Radarr")') -and $enhancer.Contains('return new SKColor(190, 105, 25, 235);')) 'Radarr-Listen- und Benachrichtigungsbanner bleiben orange'
    Write-Check 'Sonarr hellblau' ($enhancer.Contains('GetPlatformColor("Sonarr")') -and $enhancer.Contains('return new SKColor(66, 150, 210, 245);')) 'Sonarr-Listen- und Benachrichtigungsbanner bleiben hellblau'
    Write-Check 'Lidarr grün' ($enhancer.Contains('GetPlatformColor("Lidarr")') -and $enhancer.Contains('return new SKColor(24, 132, 78, 240);')) 'Lidarr-Listen- und Benachrichtigungsbanner bleiben grün'
    Write-Check 'Banner-Typografie und Geometrie unverändert' ($enhancer.Contains('SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold)') -and $enhancer.Contains('DrawHorizontalBanner(SKCanvas canvas, int imageWidth, int imageHeight,')) 'Arial Bold und bestehende Bannerzeichenroutine bleiben erhalten'

    $store = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\RadarrSearchResultStore.cs'
    Write-Check 'Channel-DataVersion 76' ($store.Contains('_dataVersion = 76')) 'Emby-Kanalnavigation und Bildcache werden aktualisiert'
    Write-Check 'Metadatenmarker v48' ($channel.Contains('metadata-refresh-v48')) 'Bestehende Such-/Kanalobjekte erhalten einmalig den neuen ImageUrl-Pass'

    $gateway = Read-Source 'gateway\SMD.SearchGateway\SearchInterceptor.cs'
    $options = Read-Source 'gateway\SMD.SearchGateway\GatewayOptions.cs'
    $settings = Read-Source 'gateway\SMD.SearchGateway\appsettings.json'
    Write-Check 'Sucharchitektur unverändert' ($options.Contains('MaximumSmdWaitMilliseconds { get; set; } = 15000') -and $settings.Contains('"MaximumSmdWaitMilliseconds": 15000') -and $gateway.Contains('Math.Clamp(_options.MaximumSmdWaitMilliseconds, 1000, 30000)')) '15 Sekunden Schutzgrenze bleibt erhalten'
    Write-Check 'Debounce unverändert' ($settings.Contains('"DebounceMilliseconds": 500')) '500-ms-Debounce bleibt erhalten'

    $docs1 = Read-Source 'Docs\01-Einstellungen.md'
    $docs2 = Read-Source 'Docs\02-Filme.md'
    $docs3 = Read-Source 'Docs\03-Serien.md'
    $docs5 = Read-Source 'Docs\05-Benachrichtigungen.md'
    $docs6 = Read-Source 'Docs\06-Technische-Hinweise.md'
    $docs8 = Read-Source 'Docs\08-Filme-Serien.md'
    $docs9 = Read-Source 'Docs\09-Musik.md'
    Write-Check 'Hilfe Filme und Serien' ($docs2.Contains('**MDB-Listen**') -and $docs2.Contains('kein festes SMD-Cover') -and $docs3.Contains('dasselbe feste MDB-Listen-Artwork') -and $docs3.Contains('Artwork **SUCHE**')) 'MDBList-Name, dynamische Einzelcover und universelle Suche beschrieben'
    Write-Check 'Hilfe Benachrichtigungen und Musik' ($docs5.Contains('eigenes festes SMD-Artwork') -and $docs5.Contains('Cover der zuletzt eingegangenen Meldung') -and $docs9.Contains('neutrale Artwork **SUCHE**')) 'Statisches Benachrichtigungs-Artwork und universelle Lidarr-Suche dokumentiert'
    Write-Check 'Hilfe Filme + Serien und Einstellungen' ($docs8.Contains('kein festes SMD-Cover') -and $docs8.Contains('Cover des ersten enthaltenen Eintrags') -and $docs1.Contains('Die sichtbare Navigationskachel in Emby heißt **MDB-Listen**')) 'Dynamische Listen-Cover und Sichtname gegenüber Konfigurationsfeld erklärt'
    Write-Check 'Technische Hilfe aktualisiert' ($docs6.Contains('SMD 6.0.6') -and $docs6.Contains('Channel-DataVersion auf 76') -and $docs6.Contains('v=606')) 'Neue Artwork-Architektur, Cache-Revision und Releaseversion beschrieben'

    $regression = Read-Source 'REGRESSION-TESTS.md'
    $manifest = Read-Source 'PACKAGE-MANIFEST.md'
    $readme = Read-Source 'README.md'
    $endpointTest = Read-Source 'Test-SMD606-Endpoint.ps1'
    $verify = Read-Source 'Verify-Package.ps1'
    Write-Check 'Regressionstestplan' ($regression.Contains('## 6.0.6') -and $regression.Contains('erste verfügbare Cover des ersten') -and $regression.Contains('dasselbe universelle Artwork')) '6.0.6-Abnahmepunkte dokumentiert'
    Write-Check 'Paketmanifest und Readme' ($manifest.Contains('6.0.6') -and $manifest.Contains('Channel-DataVersion: `76`') -and $readme.Contains('Test-SMD606.ps1') -and $readme.Contains('Test-SMD606-Endpoint.ps1')) 'Version, Inhalte und Prüfablauf dokumentiert'
    Write-Check 'Endpoint-Laufzeittest' ($endpointTest.Contains('HttpWebRequest') -and $endpointTest.Contains('image/png') -and $endpointTest.Contains('ExpectedPngSignature') -and $endpointTest.Contains('?v=606') -and $endpointTest.Contains('nav-mdblist.png')) 'Live-Test prüft alle 20 PNG-Assets, MIME-Type und PNG-Signatur'
    Write-Check 'Paketverifier' ($verify.Contains('Test-SMD606.ps1') -and $verify.Contains('Test-SMD606-Endpoint.ps1') -and $verify.Contains('nav-mdblist.png') -and $verify.Contains("foreach (`$ObsoleteAsset in @('mdblist-root.png', 'mdblist-list.png'))")) 'Neue Tests und Assets im Paketmanifest/-verifier enthalten; alte Assets werden ausdrücklich als veraltet ausgeschlossen'
}
catch {
    Write-Check 'Prüfung ausführbar' $false $_.Exception.Message
}

Write-Host ''
Write-Host ("Bestanden: {0} | Fehlgeschlagen: {1}" -f $script:Passed, $script:Failed)
if ($script:Failed -eq 0) {
    Write-Host 'Alle lokalen SMD-6.0.6-Quelltextprüfungen bestanden.' -ForegroundColor Green
    Write-Host 'Hinweis: Dies ist kein .NET-Build und ersetzt keinen Windows-/Emby-/Clienttest.' -ForegroundColor Yellow
    exit 0
}
exit 1
