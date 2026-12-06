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

Write-Host 'Smart Media Discovery 6.0.2 – statische Paketprüfung (read-only)' -ForegroundColor Cyan
try {
    $csproj = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscovery.ChannelPoC.csproj'
    $build = Read-Source 'Build-And-Install.ps1'
    $packageVersion = (Read-Source 'PACKAGE-VERSION.txt').Trim()
    $writeVersion = (Read-Source 'VERSION.txt')
    Write-Check 'Paketversion' ($packageVersion -eq '6.0.2' -and $writeVersion.Contains('Plugin Assembly 6.0.2.0')) 'Paket 6.0.2 / Assembly 6.0.2.0'
    Write-Check 'Projekt- und Installer-Version' ($csproj.Contains('<Version>6.0.2</Version>') -and $csproj.Contains('<AssemblyVersion>6.0.2.0</AssemblyVersion>') -and $csproj.Contains('<FileVersion>6.0.2.0</FileVersion>') -and $build.Contains("`$ProductVersion = '6.0.2'") -and $build.Contains("`$PluginAssemblyVersion = '6.0.2.0'") -and $build.Contains("'SMD-6.0.2-'")) 'Projekt, Build und Installer konsistent'

    $channel = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscoveryChannel.cs'
    $artistMethod = $channel.Substring($channel.IndexOf('private ChannelItemInfo CreateLidarrArtistItem'), [Math]::Min(6500, $channel.Length - $channel.IndexOf('private ChannelItemInfo CreateLidarrArtistItem')))
    Write-Check 'Lidarr-Detailobjekt' ($artistMethod.Contains('Type = ChannelItemType.Media') -and $artistMethod.Contains('MediaType = ChannelMediaType.Photo') -and -not $artistMethod.Contains('FolderType = ChannelFolderType.MusicArtist')) 'Eigenständiger Photo-Medieneintrag statt leerer MusicArtist-Ordner'
    Write-Check 'Künstlerbild und Beschreibung' ($artistMethod.Contains('ImageUrl =') -and $artistMethod.Contains('Overview =') -and $artistMethod.Contains('ProviderIds = providerIds')) 'Detaildaten und SMD-Marker bleiben am Künstlerobjekt'

    $favorite = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\LidarrFavoriteEventProbe.cs'
    Write-Check 'Herz bleibt alleinige Übergabe' ($favorite.Contains('e.UserData.IsFavorite') -and $favorite.Contains('LidarrClient.AddArtist') -and $favorite.Contains('IsSmartMediaDiscoveryArtist(item)')) 'Favorit-Ereignis übergibt den vollständigen Künstler'
    $globalSearch = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\GlobalSearchService.cs'
    Write-Check 'Globale Suche ohne automatische Übergabe' ($globalSearch.Contains('ExecuteLidarrAsync') -and -not $globalSearch.Contains('LidarrClient.AddArtist')) 'Globaler Suchlauf startet keine AddArtist-Aktion'

    $gateway = Read-Source 'gateway\SMD.SearchGateway\SearchInterceptor.cs'
    $gatewayOptions = Read-Source 'gateway\SMD.SearchGateway\GatewayOptions.cs'
    $appSettings = Read-Source 'gateway\SMD.SearchGateway\appsettings.json'
    Write-Check 'Globale Suchwartezeit' ($gateway.Contains('Math.Clamp(_options.MaximumSmdWaitMilliseconds, 1000, 30000)') -and $gatewayOptions.Contains('MaximumSmdWaitMilliseconds { get; set; } = 15000') -and $appSettings.Contains('"MaximumSmdWaitMilliseconds": 15000')) '15 Sekunden SMD-Vorwartezeit; danach Freigabe der nativen Emby-Suche'

    $enhancer = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\MovieStatusImageEnhancer.cs'
    Write-Check 'Radarr bleibt orange' ($enhancer.Contains('case "R":') -and $enhancer.Contains('new SKColor(190, 105, 25, 235)')) 'Radarr-Palette unverändert'
    Write-Check 'Sonarr hellblau' ($enhancer.Contains('media-palette-v5-radarr-orange-sonarr-skyblue-lidarr-green') -and $enhancer.Contains('case "S":') -and $enhancer.Contains('new SKColor(66, 150, 210, 245)')) 'Sonarr-Statusfarben hellblau'
    Write-Check 'Lidarr grün' ($enhancer.Contains('new SKColor(24, 132, 78, 240)') -and $enhancer.Contains('case "L": return "L";') -and $enhancer.Contains('case "NEW": return "NEU";')) 'L und NEU für Lidarr gleichfarbig grün'

    $presence = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\LidarrPresenceService.cs'
    Write-Check 'MusicBrainz-ID-Normalisierung' ($presence.Contains('NormalizeMusicBrainzId') -and $presence.Contains('Guid.TryParse') -and $presence.Contains('MusicBrainzIds.Contains(mbid)')) 'GUID-/URL-Formen werden exakt kanonisiert'

    $dataVersion = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\RadarrSearchResultStore.cs'
    Write-Check 'Channel-DataVersion' ($dataVersion.Contains('_dataVersion = 72')) 'Alte Künstlerkarten und Covers werden invalidiert'

    $sources = Read-Source 'Docs\07-Datenquellen.md'
    $musicHelp = Read-Source 'Docs\09-Musik.md'
    $settingsHelp = Read-Source 'Docs\01-Einstellungen.md'
    Write-Check 'Datenquellen nennt Lidarr' ($sources.Contains('### Lidarr') -and $sources.Contains('https://lidarr.audio/')) 'Lidarr als Systemintegration dokumentiert'
    Write-Check 'Vorhandene Musik- und Einstellungenhilfe' ($musicHelp.Contains('## 2. Musik-Kachel') -and $musicHelp.Contains('Lidarr') -and $settingsHelp.Contains('Lidarr')) 'Bestehende Hilfethemen aktualisiert, keine zusätzliche Musik-Kachel angelegt'

    $docs = Read-Source 'Docs\04-Globale-Suche.md'
    Write-Check 'Globale Suche dokumentiert' ($docs.Contains('15 Sekunden') -and $docs.Contains('Kanal-Medieneinträge') -and $docs.Contains('eigenständige Künstler-Detailansicht')) 'Neue Lidarr-Darstellung und Wartezeit beschrieben'

    $regression = Read-Source 'REGRESSION-TESTS.md'
    Write-Check 'Regressionstestliste' ($regression.Contains('## 6.0.2') -and $regression.Contains('Globale Emby-Suche') -and $regression.Contains('Radarr-Badges') -and $regression.Contains('Sonarr-Badges')) 'Alle vereinbarten Abnahmepunkte enthalten'

    $manifest = Read-Source 'PACKAGE-MANIFEST.md'
    $verify = Read-Source 'Verify-Package.ps1'
    Write-Check 'Paketprüfung' ($manifest.Contains('6.0.2') -and $verify.Contains('Test-SMD602.ps1') -and $verify.Contains('Docs\07-Datenquellen.md')) 'Paketmanifest und Verifier kennen 6.0.2'
}
catch { Write-Check 'Prüfung ausführbar' $false $_.Exception.Message }

Write-Host ''
Write-Host ("Bestanden: {0} | Fehlgeschlagen: {1}" -f $script:Passed, $script:Failed)
if ($script:Failed -eq 0) {
    Write-Host 'Alle lokalen SMD-6.0.2-Quelltextprüfungen bestanden.' -ForegroundColor Green
    Write-Host 'Hinweis: Dies ist kein .NET-Build und ersetzt keinen Windows-/Emby-/Clienttest.' -ForegroundColor Yellow
    exit 0
}
exit 1
