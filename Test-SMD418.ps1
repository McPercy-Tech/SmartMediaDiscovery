[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$script:Failed = 0

function Write-Check {
    param([string]$Name, [bool]$Success, [string]$Details)
    $label = if ($Success) { '[OK]' } else { '[FEHLER]' }
    $color = if ($Success) { 'Green' } else { 'Red' }
    Write-Host ('{0,-10} {1,-38} {2}' -f $label, $Name, $Details) -ForegroundColor $color
    if (-not $Success) { $script:Failed++ }
}

function Read-Source {
    param([string]$RelativePath)
    $path = Join-Path $root $RelativePath
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Datei fehlt: $RelativePath" }
    return [System.IO.File]::ReadAllText($path)
}

Write-Host 'Smart Media Discovery 4.1.8 – Cover-/Bestandsstatusprüfung (read-only)' -ForegroundColor Cyan
try {
    [xml]$project = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscovery.ChannelPoC.csproj'
    $version = $project.Project.PropertyGroup | Where-Object { $_.AssemblyVersion } | Select-Object -First 1
    $versionText = if ($null -ne $version) { [string]$version.AssemblyVersion } else { 'AssemblyVersion fehlt' }
    Write-Check 'Pluginversion' ($null -ne $version -and $versionText -eq '4.1.8.0') $versionText

    $enhancer = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\MovieStatusImageEnhancer.cs'
    Write-Check 'Cache-Neuaufbau' ($enhancer -match 'SMD-cover-banner-v16') 'Film- und Seriencover erhalten einen neuen Cache-Key'
    Write-Check 'Proportionale Banner' ($enhancer -match 'imageHeight\s*\*\s*0\.14f' -and $enhancer -match 'imageWidth\s*\*\s*0\.19f' -and $enhancer -match 'imageWidth\s*\*\s*0\.065f') 'Banner- und Schriftgröße skalieren mit Posterauflösung'
    Write-Check 'Keine starren Mindestgrößen' ($enhancer -notmatch 'Math\.Max\(68f' -and $enhancer -notmatch 'Math\.Max\(24f') 'Kleine Sonarr-Poster werden nicht durch Pixel-Floors vergrößert'
    Write-Check 'Ein Renderer' ($enhancer -match 'DrawHorizontalBanner\(canvas, bitmap\.Width, bitmap\.Height' -and $enhancer -match 'DrawHorizontalBanner\(canvas, imageWidth, imageHeight') 'Benachrichtigungsbanner und Bestandslabels verwenden dieselbe Zeichenfunktion'
    Write-Check 'Kein alter Status-Fallback' ($enhancer -match 'Do not resurrect a persisted SmdPresence' -and $enhancer -match 'Do not resurrect a persisted SmdSeriesPresence' -and $enhancer -notmatch 'return string\.IsNullOrWhiteSpace\(seriesStatus\)') 'Veraltete Provider-ID-Werte werden ohne Live-Snapshot nicht erneut angezeigt'
    Write-Check 'Statuskorrektur-Diagnose' ($enhancer -match 'SMD-PRESENCE LIVE-REPAIR') 'Unterschiede zwischen gespeichertem und aktuellem Status werden protokolliert'

    $movie = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\MoviePresenceService.cs'
    Write-Check 'Film-Snapshot-Registry' ($movie -match 'MoviePresenceStatusRegistry\.Replace\(statuses, snapshot\)' -and $movie -match '_currentPresenceSnapshot\s*=\s*presenceSnapshot') 'Aktueller Emby-/Radarr-Bestand bleibt für Bildabfragen verfügbar'
    Write-Check 'Film-ID vor Fallback' ($movie -match 'itemStatuses\.TryGetValue\(item\.Id\.ToString\("N"\), out status\)') 'Exakter Status per Item-ID hat Vorrang vor Identitäts-Fallback'
    Write-Check 'Legacy-Filmerkennung' ($movie -match 'SmdPresence' -and $movie -match 'IsSmartMediaDiscoveryItem') 'Alte Channel-Objekte mit SmdPresence bleiben erkennbar'

    $series = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SeriesPresenceService.cs'
    Write-Check 'Serien-Snapshot-Registry' ($series -match 'SeriesPresenceStatusRegistry\.Replace\(statuses, snapshot\)' -and $series -match '_currentPresenceSnapshot\s*=\s*presenceSnapshot') 'Aktueller Emby-/Sonarr-Bestand bleibt für Bildabfragen verfügbar'
    Write-Check 'Serien-ID vor Fallback' ($series -match 'itemStatuses\.TryGetValue\(item\.Id\.ToString\("N"\), out status\)') 'Exakter Serienstatus per Item-ID hat Vorrang'
    Write-Check 'Legacy-Serienerkennung' ($series -match 'SmdSeriesPresence' -and $series -match 'IsSmartMediaDiscoverySeries') 'Alte Serien-Channel-Objekte mit Status bleiben erkennbar'

    $store = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\NotificationStore.cs'
    Write-Check 'Benachrichtigungslimit' ($store -match 'MaxNotifications\s*=\s*20\s*;') 'Historie bleibt auf 20 begrenzt'

    $build = Read-Source 'Build-And-Install.ps1'
    $expectedProductVersion = [string]::Concat('$ProductVersion = ', [char]39, '4.1.8', [char]39)
    $expectedAssemblyVersion = [string]::Concat('$PluginAssemblyVersion = ', [char]39, '4.1.8.0', [char]39)
    Write-Check 'Installer-Version' ($build.Contains($expectedProductVersion) -and $build.Contains($expectedAssemblyVersion)) 'Installer und Assembly sind auf 4.1.8 gesetzt'

    $channel = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscoveryChannel.cs'
    Write-Check 'About-Kachel' ($channel -match 'smd-about-4-1-8' -and $channel -match 'VERSION 4\.1\.8') 'Emby-Info-Kachel trägt den aktuellen Stand'

    $users = @(
        (Read-Source 'src\SmartMediaDiscovery.ChannelPoC\RadarrClient.cs'),
        (Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SonarrClient.cs'),
        (Read-Source 'src\SmartMediaDiscovery.ChannelPoC\EmbyNotificationClient.cs')
    ) -join "`n"
    Write-Check 'Diagnoseversion' ($users -match 'SmartMediaDiscovery/4\.1\.8' -and $users -notmatch 'SmartMediaDiscovery/4\.1\.7') 'HTTP-User-Agent meldet 4.1.8'
}
catch {
    Write-Check 'Prüfung ausführbar' $false $_.Exception.Message
}

Write-Host ''
if ($script:Failed -eq 0) {
    Write-Host 'Alle lokalen SMD-4.1.8-Quelltextprüfungen bestanden.' -ForegroundColor Green
    Write-Host 'Hinweis: Dies ist kein .NET-Build und ersetzt keinen Emby-PC1-/Clienttest.' -ForegroundColor Yellow
    exit 0
}
else {
    Write-Host ("{0} Prüfung(en) fehlgeschlagen." -f $script:Failed) -ForegroundColor Red
    exit 1
}
