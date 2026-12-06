[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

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
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Datei fehlt: $RelativePath"
    }
    return [System.IO.File]::ReadAllText($path)
}

$script:Failed = 0
Write-Host 'Smart Media Discovery 4.1.7 – Benachrichtigungs-/Cacheprüfung (read-only)' -ForegroundColor Cyan

try {
    [xml]$project = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscovery.ChannelPoC.csproj'
    $version = $project.Project.PropertyGroup | Where-Object { $_.AssemblyVersion } | Select-Object -First 1
    $versionText = if ($null -ne $version) { [string]$version.AssemblyVersion } else { 'AssemblyVersion fehlt' }
    Write-Check 'Pluginversion' ($null -ne $version -and $versionText -eq '4.1.7.0') $versionText

    $store = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\NotificationStore.cs'
    Write-Check 'Historienlimit' ($store -match 'MaxNotifications\s*=\s*20\s*;') 'MaxNotifications = 20'
    Write-Check 'Legacy-Migration' ($store -match 'Count\s*>\s*MaxNotifications' -and $store -match 'Take\(MaxNotifications\)') 'Ältere JSON-Historien werden auf 20 Einträge gekürzt'

    $channel = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscoveryChannel.cs'
    Write-Check 'Revisions-ID' ($channel -match 'Id\s*=\s*"smd-notification-"\s*\+\s*notification\.Id\s*\+' -and $channel -match 'SmdNotificationRevision') 'Channel-Item-ID enthält Datensatz und Revision'
    Write-Check 'Verknüpfung' ($channel -match 'SmdNotificationId') 'SMD-Datensatz-ID steht in ProviderIds'

    $cleanup = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\NotificationChannelRefresher.cs'
    Write-Check 'Cacheabgleich' ($cleanup -match 'AnyProviderIdEquals' -and $cleanup -match 'SmdNotificationEvent' -and $cleanup -match 'SmdNotificationRevision') 'Nur SMD-Objekte werden gegen aktuelle Revisionen abgeglichen'
    Write-Check 'Externe Daten geschützt' ($cleanup -match 'DeleteFromExternalProvider\s*=\s*false' -and $cleanup -match 'DeleteFileLocation\s*=\s*false') 'Lokales Löschen ohne externe Provider-/Dateilöschung'
    Write-Check 'Cachebereinigung-Log' ($cleanup -match 'SMD-NOTIFY-CLEANUP') 'Bereinigungszahlen werden protokolliert'

    $radarrMonitor = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\RadarrNotificationMonitor.cs'
    Write-Check 'Startmigration' ($radarrMonitor -match '4\.1\.7-Startabgleich' -and $radarrMonitor -match 'QueueUserWorkItem') 'Erstbereinigung wird im Hintergrund angestoßen'

    $drawFile = Join-Path $root 'src\SmartMediaDiscovery.ChannelPoC\MovieStatusImageEnhancer.cs'
    $drawHash = (Get-FileHash -LiteralPath $drawFile -Algorithm SHA256).Hash.ToLowerInvariant()
    $expectedDrawHash = 'd2b773ee5c7daf888ccc84739c60a86aa2d835fefada5b2739f1c779e737f979'
    Write-Check 'Cover-Zeichnung unverändert' ($drawHash -eq $expectedDrawHash) "MovieStatusImageEnhancer SHA256=$drawHash"

    $presentationFile = Join-Path $root 'src\SmartMediaDiscovery.ChannelPoC\NotificationPresentation.cs'
    $presentationHash = (Get-FileHash -LiteralPath $presentationFile -Algorithm SHA256).Hash.ToLowerInvariant()
    $expectedPresentationHash = 'fe769a1164bda779a1850dab7f9e496d4273423a6de96fa73b82465fdb12e14e'
    Write-Check 'Statuslabels unverändert' ($presentationHash -eq $expectedPresentationHash) "NotificationPresentation SHA256=$presentationHash"

    $readme = Read-Source 'README.md'
    Write-Check 'Dokumentation' ($readme -match '20 neuesten Benachrichtigungen' -and $readme -match 'An Radarr übergeben') 'Limit 20 und bekannter Textfehler dokumentiert'
}
catch {
    Write-Check 'Prüfung ausführbar' $false $_.Exception.Message
}

Write-Host ''
if ($script:Failed -eq 0) {
    Write-Host 'Alle lokalen SMD-4.1.7-Quelltextprüfungen bestanden.' -ForegroundColor Green
    Write-Host 'Hinweis: Dies ist kein .NET-Build und ersetzt keinen Emby-PC1-/Clienttest.' -ForegroundColor Yellow
    exit 0
}
else {
    Write-Host ("{0} Prüfung(en) fehlgeschlagen." -f $script:Failed) -ForegroundColor Red
    exit 1
}
