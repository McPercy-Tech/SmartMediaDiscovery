$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$script:Passed = 0
$script:Failed = 0
function Write-Check {
    param([string]$Name, [bool]$Passed, [string]$Detail)
    if ($Passed) { $script:Passed++; Write-Host ("OK:   {0} – {1}" -f $Name, $Detail) -ForegroundColor Green }
    else { $script:Failed++; Write-Host ("FEHLER: {0} – {1}" -f $Name, $Detail) -ForegroundColor Red }
}
function Read-Source {
    param([string]$RelativePath)
    $path = Join-Path $root $RelativePath
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Datei fehlt: $RelativePath" }
    return [System.IO.File]::ReadAllText($path)
}

Write-Host 'Smart Media Discovery 6.0.1 – statische Paketprüfung (read-only)' -ForegroundColor Cyan
try {
    [xml]$project = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscovery.ChannelPoC.csproj'
    $group = $project.Project.PropertyGroup | Where-Object { $_.AssemblyVersion } | Select-Object -First 1
    Write-Check 'Assemblyversion' ($null -ne $group -and [string]$group.AssemblyVersion -eq '6.0.1.0') ([string]$group.AssemblyVersion)
    Write-Check 'Paketversion' ((Read-Source 'PACKAGE-VERSION.txt').Trim() -eq '6.0.1') ((Read-Source 'PACKAGE-VERSION.txt').Trim())

    $build = Read-Source 'Build-And-Install.ps1'
    Write-Check 'Installer-Version' ($build.Contains("`$ProductVersion = '6.0.1'") -and $build.Contains("`$PluginAssemblyVersion = '6.0.1.0'") -and $build.Contains("'SMD-6.0.1-'")) 'Installer- und Assemblyversion konsistent'

    $channel = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscoveryChannel.cs'
    $musicNav = $channel.Contains('MusicRootFolderId') -and $channel.Contains('Lidarr-Suche') -and $channel.Contains('ChannelFolderType.MusicArtist') -and $channel.Contains('ChannelMediaType.Audio')
    Write-Check 'Musik-Navigation' $musicNav 'Musik-Root, einzelne Lidarr-Suche und Künstlerordner'

    $listener = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\LidarrSortNameSearchListener.cs'
    $runner = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\LidarrSearchRunner.cs'
    Write-Check 'Sortiertitel-Suche' ($listener.Contains('item.SortName') -and $listener.Contains('lidarr-search-results') -and $runner.Contains('LidarrClient.SearchArtists')) 'SortName startet den eigenen Lidarr-Suchlauf'

    $presence = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\LidarrPresenceService.cs'
    $favorite = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\LidarrFavoriteEventProbe.cs'
    Write-Check 'Kein Emby-Musikabgleich' (-not $presence.Contains('using MediaBrowser.Controller.Library;') -and -not $presence.Contains('GetItemList') -and -not $favorite.Contains('GetItemList')) 'Lidarr-Bestand wird ausschließlich über Lidarr geprüft'
    Write-Check 'Herz-Übergabe' ($favorite.Contains('e.UserData.IsFavorite') -and $favorite.Contains('LidarrClient.AddArtist')) 'Übergabe nur durch Favorit-Ereignis'
    $lidarrClient = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\LidarrClient.cs'
    $globalSearch = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\GlobalSearchService.cs'
    Write-Check 'Globale Suche ohne Übergabe' ($globalSearch.Contains('ExecuteLidarrAsync') -and -not $globalSearch.Contains('LidarrClient.AddArtist')) 'globale Suche startet nur Suche/Refresh, keine Herz-Übergabe'
    Write-Check "Lidarr-Künstlerhistorie als JSON-Array" ($lidarrClient.Contains("Read<List<LidarrHistoryRecord>>") -and $lidarrClient.Contains("includeTrack=true") -and -not $lidarrClient.Contains("LidarrHistoryResponse")) "Direktes Arrayformat des Künstler-History-Endpunkts"

    $enhancer = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\MovieStatusImageEnhancer.cs'
    Write-Check 'Gelbe L/NEU-Banner' ($enhancer.Contains('new SKColor(242, 201, 76, 245)') -and $enhancer.Contains('case "L": return "L";') -and $enhancer.Contains('case "NEW": return "NEU";')) 'L und NEU nutzen gelb und bestehendes Banner-Rendering'

    $config = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\PluginConfiguration.cs'
    $plugin = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\Plugin.cs'
    Write-Check 'Lidarr-Einstellungen' ($config.Contains('LidarrApiKey') -and $config.Contains('LidarrQualityProfileId') -and $config.Contains('LidarrRootFolderPath') -and $config.Contains('ClearLidarrApiKey') -and $config.Contains('SelectItemsSource(nameof(LidarrQualityProfiles))') -and $config.Contains('SelectItemsSource(nameof(LidarrRootFolders))') -and $plugin.Contains('LidarrClient.GetQualityProfiles') -and $plugin.Contains('LidarrClient.GetRootFolders')) 'API-Key, Profile und Speicherpfad-Menüs plus Löschen'

    $notify = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\LidarrNotificationMonitor.cs'
    $store = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\NotificationStore.cs'
    Write-Check 'Lidarr-Benachrichtigungen' ($notify.Contains('IsEvent(x.EventType, "trackFileImported")') -and $notify.Contains('IsEvent(x.EventType, "downloadImported")') -and $notify.Contains('Download läuft') -and $notify.Contains('Download abgeschlossen') -and $store.Contains('Künstler hinzugefügt')) 'Die drei vereinbarten Künstlerereignisse sind integriert'
    Write-Check 'Keine vorzeitige Abschlussmeldung' ($notify.Contains('artistFolderImported event only indicates') -and -not $notify.Contains('IsEvent(x.EventType, "artistFolderImported")')) 'Das bloße Anlegen eines Künstlerordners zählt nicht als Downloadabschluss'

    $help = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmdHelpContent.cs'
    $provider = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\MDBListFolderImageProvider.cs'
    $resources = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscovery.ChannelPoC.csproj'
    Write-Check 'Musik-Hilfe' ($help.Contains('Docs.09-Musik.md') -and $provider.Contains('help-music') -and $resources.Contains('Docs\09-Musik.md') -and $resources.Contains('Assets\help-music.png')) 'Anleitung und Artwork eingebettet'

    $docs = @('01-Einstellungen.md','04-Globale-Suche.md','05-Benachrichtigungen.md','09-Musik.md')
    $docsPresent = $true
    foreach ($doc in $docs) { if (-not (Test-Path -LiteralPath (Join-Path $root ('Docs\' + $doc)) -PathType Leaf)) { $docsPresent = $false } }
    Write-Check 'Dokumentation' $docsPresent 'Einstellungen, globale Suche, Benachrichtigungen und Musik vorhanden'

    $storeVersion = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\RadarrSearchResultStore.cs'
    Write-Check 'Channel-DataVersion' ($storeVersion.Contains('_dataVersion = 71')) 'Cache-Invalidierung für Musik und Hilfe'

    $verify = Read-Source 'Verify-Package.ps1'
    Write-Check 'Paketprüfung' ($verify.Contains('Docs\09-Musik.md') -and $verify.Contains('LidarrClient.cs') -and $verify.Contains('Test-SMD601.ps1')) 'Paketprüfung kennt Musikdateien und neue statische Prüfung'
}
catch { Write-Check 'Prüfung ausführbar' $false $_.Exception.Message }

Write-Host ''
Write-Host ("Bestanden: {0} | Fehlgeschlagen: {1}" -f $script:Passed, $script:Failed)
if ($script:Failed -eq 0) {
    Write-Host 'Alle lokalen SMD-6.0.1-Quelltextprüfungen bestanden.' -ForegroundColor Green
    Write-Host 'Hinweis: Dies ist kein .NET-Build und ersetzt keinen Windows-/Emby-/Clienttest.' -ForegroundColor Yellow
    exit 0
}
exit 1
