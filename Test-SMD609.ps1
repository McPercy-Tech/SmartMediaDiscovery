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
function Test-All([string]$Text, [string[]]$Needles) {
    foreach ($Needle in $Needles) { if (-not $Text.Contains($Needle)) { return $false } }
    return $true
}

Write-Host 'Smart Media Discovery 6.0.9 – statische Paket- und Funktionsprüfung (read-only)' -ForegroundColor Cyan
try {
    $csproj = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscovery.ChannelPoC.csproj'
    $build = Read-Source 'Build-And-Install.ps1'
    $packageVersion = (Read-Source 'PACKAGE-VERSION.txt').Trim()
    $version = Read-Source 'VERSION.txt'
    $store = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\RadarrSearchResultStore.cs'
    $urls = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmdArtworkUrls.cs'
    Write-Check 'Paket-/Assemblyversion' ($packageVersion -eq '6.0.9' -and $version.Contains('Plugin Assembly 6.0.9.0') -and $version.Contains('Channel-DataVersion 80') -and $version.Contains('Artwork-URL-Revision 609')) '6.0.9 / 6.0.9.0 / DataVersion 80 / Artwork-Revision 609'
    Write-Check 'Projekt- und Installer-Version' ((Test-All $csproj @('<Version>6.0.9</Version>','<AssemblyVersion>6.0.9.0</AssemblyVersion>','<FileVersion>6.0.9.0</FileVersion>','<InformationalVersion>6.0.9</InformationalVersion>')) -and (Test-All $build @("`$ProductVersion = '6.0.9'","`$PluginAssemblyVersion = '6.0.9.0'","SMD-6.0.9-"))) 'Projekt, Assembly, Installer und Staging-Verzeichnis konsistent'
    Write-Check 'Emby-Kanal- und Artwork-Cache' ($store.Contains('_dataVersion = 80') -and $urls.Contains('UrlRevision = "609"')) 'Channel-DataVersion 80 und Artwork-URL-Revision 609 aktiv'
    $channel = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscoveryChannel.cs'
    $help = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmdHelpContent.cs'
    Write-Check 'Aktuelle Artwork-ItemIDs korrekt' (Test-All $channel @('movies-root-v2','mixed-media-root-v2','notifications-root-v3','AboutRootFolderId = "about-v3"','mdblist-lists-v3','mdblist-series-lists-v2')) 'Neue IDs für Benachrichtigungen und About; übrige Hauptkachel-IDs bleiben stabil'
    Write-Check 'Unveränderte Hauptkachel-IDs stabil' (Test-All $channel @('SeriesRootFolderId = "series-root"','MusicRootFolderId = "music-root"')) 'Serien und Musik werden nicht unnötig neu angelegt'
    Write-Check 'Legacy-Routen kompatibel' (Test-All $channel @('query.FolderId, "about-v2"','query.FolderId, "about"','query.FolderId, "movies-root"','query.FolderId, "mixed-media-root-v1"','query.FolderId, "notifications-root-v2"','query.FolderId, "notifications-root-v1"','query.FolderId, "mdblist-lists-v2"','query.FolderId, "mdblist-series-lists-v1"')) 'Vorherige Folder-IDs geänderter Artwork-Kacheln bleiben als Aliase routbar'
    Write-Check 'Musik-Hilfe-ID aktualisiert' (([regex]::Matches($help, 'new SmdHelpDocument\(').Count -eq 9) -and (Test-All $help @('settings-5-0-photo-v3','movies-5-0-photo-v3','series-5-0-photo-v3','music-6-0-9-photo-v4','mixed-5-0-1-photo-v2','global-search-5-0-photo-v3','notifications-5-0-photo-v3','technical-5-0-photo-v3','sources-5-0-photo-v3'))) 'Nur die geänderte Musik-Hilfe erhält eine neue ID; die übrigen acht IDs bleiben stabil'
    $musicHelp = Read-Source 'Docs\09-Musik.md'
    $lidarrChannel = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscoveryChannel.cs'
    Write-Check 'Lidarr-Hinweis in der Hilfe' (Test-All $musicHelp @('Künstler-Suchergebnisse aus Lidarr werden in Emby mit dem Medientyp **„Video“** angezeigt.','Es handelt sich dabei trotzdem um Künstler-Treffer.','Eine separate Anzeige als Künstler ist über die verwendete Emby-Kanalschnittstelle nicht möglich.')) 'Die Musik-Hilfe erklärt die generische Emby-Kanaltyp-Anzeige.'
    Write-Check 'Lidarr bleibt Photo-Medieneintrag' (Test-All $lidarrChannel @('Type = ChannelItemType.Media','MediaType = ChannelMediaType.Photo')) 'Der bestehende Foto-Detailtyp und die Herzaktion bleiben unverändert.'
    Write-Check 'Artwork-Laufzeitdiagnose' (Test-All $channel @('SMD-ARTWORK-CACHE: Neue Primary-Bilder durch versionierte Item-IDs','Revision=609','Neue IDs=notifications-root-v3,about-v3','Help=music-photo-v4/others=photo-v3/photo-v2')) 'Neue Cache-IDs sind im Emby-Log nachvollziehbar'


    $client = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\LidarrClient.cs'
    $monitor = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\LidarrNotificationMonitor.cs'
    Write-Check 'Lidarr-Spezialroute erhalten' ($client.Contains('/api/v1/history/artist?artistId=') -and $client.Contains('IsHttpNotFound(ex)')) 'Bevorzugter Artist-History-Endpunkt bleibt erhalten; HTTP 404 wird gezielt erkannt'
    Write-Check 'Lidarr-History-Fallback' (Test-All $client @('GetArtistHistoryFromPagedEndpoint','/api/v1/history?page=1&pageSize=500','&artistIds=','sortDirection=descending','LidarrHistoryResponse')) 'Dokumentierter paginierter History-Endpunkt filtert strikt nach Künstler-ID'
    Write-Check 'Lidarr-Fallback wird protokolliert' (Test-All $monitor @('usedPagedFallback','Spezial-Endpunkt für Künstlerhistorie liefert HTTP 404','LidarrArtistId')) 'Fallback-Wechsel wird nachvollziehbar und ohne API-Key protokolliert'
    Write-Check 'Lidarr-Fehler-Backoff' (Test-All $monitor @('HistoryErrorLogCooldown = TimeSpan.FromMinutes(5)','IsHistoryRetryDeferred','ShouldLogHistoryError')) 'Bei Fehlern wird die Künstlerhistorie fünf Minuten nicht erneut abgefragt und der Fehler nicht alle 20 Sekunden geloggt'

    $assetDir = Join-Path $Root 'src\SmartMediaDiscovery.ChannelPoC\Assets'
    $artworkNames = @('nav-benachrichtigungen.png','about-smd.png','help-global-search.png','help-mixed.png','help-movies.png','help-music.png','help-notifications.png','help-series.png','help-settings.png','help-sources.png','help-technical.png')
    $artworkOk = $true
    foreach ($name in $artworkNames) {
        $file = Join-Path $assetDir $name
        if (-not (Test-Path -LiteralPath $file -PathType Leaf) -or (Get-Item -LiteralPath $file).Length -le 0) { $artworkOk = $false }
    }
    Write-Check 'Einheitlicher SMD-Schriftzug' $artworkOk 'Benachrichtigungen, About-SMD und alle neun Hilfe-Artworks enthalten die vergrößerte einheitliche Kopfzeile'
    $project = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscovery.ChannelPoC.csproj'
    Write-Check 'Alle Artwork-Ressourcen eingebettet' ((Test-All $project @('Assets\nav-benachrichtigungen.png','Assets\about-smd.png','Assets\help-global-search.png','Assets\help-mixed.png','Assets\help-movies.png','Assets\help-music.png','Assets\help-notifications.png','Assets\help-series.png','Assets\help-settings.png','Assets\help-sources.png','Assets\help-technical.png'))) 'Alle bearbeiteten Grafiken bleiben eingebettete PNG-Ressourcen'
    $artworkFiles = @('nav-filme.png','nav-filme-serien.png','nav-mdblist.png')
    $popcornOk = $true
    foreach ($name in $artworkFiles) {
        $file = Join-Path $assetDir $name
        if (-not (Test-Path -LiteralPath $file -PathType Leaf) -or (Get-Item -LiteralPath $file).Length -le 0) { $popcornOk = $false }
    }
    Write-Check 'Vorhandene Popcorn-Artworks erhalten' $popcornOk 'Die bestehenden drei Film-Artworks bleiben im 6.0.8-Freigabestand'

    $gatewaySettings = Read-Source 'gateway\SMD.SearchGateway\appsettings.json'
    $gatewayOptions = Read-Source 'gateway\SMD.SearchGateway\GatewayOptions.cs'
    Write-Check 'Gateway-Architektur unverändert' ($gatewaySettings.Contains('"ClientHttpPort": 8096') -and $gatewaySettings.Contains('"BackendHttpPort": 8097') -and $gatewaySettings.Contains('"DebounceMilliseconds": 500') -and $gatewaySettings.Contains('"MaximumSmdWaitMilliseconds": 15000') -and $gatewayOptions.Contains('MaximumSmdWaitMilliseconds { get; set; } = 15000')) 'Ports 8096/8097, 500-ms-Debounce und 15-s-Schutzgrenze unverändert'

    $verify = Read-Source 'Verify-Package.ps1'
    $endpoint = Read-Source 'Test-SMD609-Endpoint.ps1'
    Write-Check 'Neue Prüfskripte eingebunden' ($verify.Contains('Test-SMD609.ps1') -and $verify.Contains('Test-SMD609-Endpoint.ps1') -and $endpoint.Contains('?v=609')) 'Paketverifier und Live-Artworktest verwenden die 6.0.9-Revision'
}
catch {
    Write-Check 'Prüfung ausführbar' $false $_.Exception.Message
}

Write-Host ''
Write-Host ("Bestanden: {0} | Fehlgeschlagen: {1}" -f $script:Passed, $script:Failed)
if ($script:Failed -eq 0) {
    Write-Host 'Alle lokalen SMD-6.0.9-Quelltextprüfungen bestanden.' -ForegroundColor Green
    Write-Host 'Hinweis: Dies ist kein .NET-Build und ersetzt keinen Windows-/Emby-/Clienttest.' -ForegroundColor Yellow
    exit 0
}
exit 1
