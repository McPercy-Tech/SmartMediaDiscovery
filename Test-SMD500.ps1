[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$script:Failed = 0

function Write-Check {
    param([string]$Name, [bool]$Success, [string]$Details)
    $label = if ($Success) { '[OK]' } else { '[FEHLER]' }
    $color = if ($Success) { 'Green' } else { 'Red' }
    Write-Host ('{0,-10} {1,-34} {2}' -f $label, $Name, $Details) -ForegroundColor $color
    if (-not $Success) { $script:Failed++ }
}

function Read-Source {
    param([string]$RelativePath)
    $path = Join-Path $root $RelativePath
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Datei fehlt: $RelativePath" }
    return [System.IO.File]::ReadAllText($path)
}

Write-Host 'Smart Media Discovery 5.0.0-RC1 FIX3 – statische Paketprüfung (read-only)' -ForegroundColor Cyan
try {
    [xml]$project = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscovery.ChannelPoC.csproj'
    $version = $project.Project.PropertyGroup | Where-Object { $_.AssemblyVersion } | Select-Object -First 1
    Write-Check 'Assemblyversion' ($null -ne $version -and [string]$version.AssemblyVersion -eq '5.0.0.0') ([string]$version.AssemblyVersion)

    $packageVersion = (Read-Source 'PACKAGE-VERSION.txt').Trim()
    Write-Check 'Paketversion' ($packageVersion -eq '5.0.0-RC1') $packageVersion

    $build = Read-Source 'Build-And-Install.ps1'
    Write-Check 'Installer-Version' ($build.Contains("`$ProductVersion = '5.0.0-RC1'") -and $build.Contains("`$PluginAssemblyVersion = '5.0.0.0'")) 'Installer- und Assemblyversion konsistent'

    $docs = @(
        'Docs\01-Einstellungen.md', 'Docs\02-Filme.md', 'Docs\03-Serien.md',
        'Docs\04-Globale-Suche.md', 'Docs\05-Benachrichtigungen.md',
        'Docs\06-Technische-Hinweise.md', 'Docs\07-Datenquellen.md'
    )
    $allDocsPresent = $true
    foreach ($doc in $docs) { if (-not (Test-Path -LiteralPath (Join-Path $root $doc) -PathType Leaf)) { $allDocsPresent = $false } }
    Write-Check 'Dokumente vorhanden' $allDocsPresent 'Sechs Anleitungen plus Datenquellenübersicht'

    $resourceNodes = @($project.Project.ItemGroup.EmbeddedResource | Where-Object { $_.Include -like '..\..\Docs\*' })
    $resourceCount = $resourceNodes.Count
    $resourcePathsOk = $true
    foreach ($resource in $resourceNodes) {
        $resolved = Join-Path (Split-Path (Join-Path $root 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscovery.ChannelPoC.csproj') -Parent) ([string]$resource.Include)
        if (-not (Test-Path -LiteralPath $resolved -PathType Leaf)) { $resourcePathsOk = $false }
    }
    Write-Check 'Dokumente eingebettet' ($resourceCount -eq 7 -and $resourcePathsOk) ("Embedded Resources: {0}/7; Dateien vorhanden: {1}" -f $resourceCount, $resourcePathsOk)

    $help = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmdHelpContent.cs'
    $helpNames = @('Einstellungen','Filme','Serien','Globale Suche','Benachrichtigungen','Technische Hinweise','Datenquellen')
    $helpOk = $true
    foreach ($name in $helpNames) { if (-not $help.Contains('"' + $name + '"')) { $helpOk = $false } }
    $helpOk = $helpOk -and $help.Contains('smd-help-settings-5-0-photo-v2') -and $help.Contains('smd-help-sources-5-0-photo-v2')
    Write-Check 'Hilfeverzeichnis' $helpOk 'Sieben Einträge mit neuen Photo-IDs im bestehenden Über-SMD-Bereich'

    $channel = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscoveryChannel.cs'
    Write-Check 'Hilfeintegration' ($channel.Contains('SmdHelpContent.GetDocuments()') -and -not $channel.Contains('smd-about-4-1-8')) 'Alte Einzelkachel ersetzt; About-Root bleibt bestehen'
    $aboutStart = $channel.IndexOf('private ChannelItemResult CreateAboutResult()')
    $aboutEnd = $channel.IndexOf('public Task<DynamicImageResponse>', $aboutStart)
    $aboutBlock = if ($aboutStart -ge 0 -and $aboutEnd -gt $aboutStart) { $channel.Substring($aboutStart, $aboutEnd - $aboutStart) } else { '' }
    $helpPhotoOnly = $aboutBlock.Contains('MediaType = ChannelMediaType.Photo') -and -not $aboutBlock.Contains('MediaType = ChannelMediaType.Video') -and -not $aboutBlock.Contains('ContentType = ChannelMediaContentType.Movie')
    Write-Check 'Hilfe als Fotoeinträge' $helpPhotoOnly 'Keine Video-/Movie-Klassifizierung; keine TMDb-Filmsuche für Dokumenttitel'
    $helpArtwork = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\MDBListFolderImageProvider.cs'
    $helpArtworkOk = $helpArtwork.Contains('help-settings') -and $helpArtwork.Contains('help-movies') -and $helpArtwork.Contains('help-series') -and $helpArtwork.Contains('help-global-search') -and $helpArtwork.Contains('help-notifications') -and $helpArtwork.Contains('help-technical') -and $helpArtwork.Contains('help-sources')
    $assetNodes = @($project.Project.ItemGroup.EmbeddedResource | Where-Object { $_.Include -like 'Assets\help-*.png' })
    $assetPathsOk = $assetNodes.Count -eq 7
    foreach ($asset in $assetNodes) { if (-not (Test-Path -LiteralPath (Join-Path (Join-Path $root 'src\SmartMediaDiscovery.ChannelPoC') ([string]$asset.Include)))) { $assetPathsOk = $false } }
    Write-Check 'Hilfe-Coverprovider' ($helpArtworkOk -and $assetPathsOk) ("Sieben lokale Cover, eingebettet: {0}/7" -f $assetNodes.Count)
    $visualProbe = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\VisualPipelineProbe.cs'
    Write-Check 'Bildprovider-Diagnose' ($helpArtwork.Contains('Smart Media Discovery - Channel Artwork') -and $visualProbe.Contains('Smart Media Discovery - Channel Artwork')) 'Providername stimmt mit Startdiagnose überein'
    Write-Check 'Benachrichtigungstext' ($channel.Contains('Film- und Serienaufträgen')) 'Filme und Serien werden gemeinsam beschrieben'

    $store = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\RadarrSearchResultStore.cs'
    Write-Check 'Channel-Cacheversion' ($store.Contains('_dataVersion = 67')) 'Cacheinvalidierung für zuvor falsch typisierte Hilfeeinträge'

    $config = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\PluginConfiguration.cs'
    Write-Check 'Optionale Pop-ups' ($config.Contains('Emby-Clientbenachrichtigungen') -and $config.Contains('optional') -and $config.Contains('Emby-API-Key')) 'Verlauf unabhängig vom Emby-API-Key'

    $ua = @(
        (Read-Source 'src\SmartMediaDiscovery.ChannelPoC\RadarrClient.cs'),
        (Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SonarrClient.cs'),
        (Read-Source 'src\SmartMediaDiscovery.ChannelPoC\EmbyNotificationClient.cs')
    ) -join "`n"
    Write-Check 'User-Agent' ($ua -match 'SmartMediaDiscovery/5\.0\.0-rc1' -and $ua -notmatch 'SmartMediaDiscovery/4\.1\.8') 'Neue RC-Kennung'

    $docsText = (Get-Content -Raw -LiteralPath (Join-Path $root 'Docs\06-Technische-Hinweise.md'))
    Write-Check 'Haftungsabschnitt' ($docsText.Contains('Nutzung auf eigene Gefahr') -and $docsText.Contains('soweit gesetzlich zulässig')) 'Testumfang und Haftungshinweis vorhanden'

    $sourceText = (Get-Content -Raw -LiteralPath (Join-Path $root 'Docs\07-Datenquellen.md'))
    Write-Check 'Projekttransparenz' ($sourceText.Contains('vollständig mit Unterstützung') -and $sourceText.Contains('ChatGPT')) 'Transparenzhinweis in Datenquellen'

    $technical = Read-Source 'Docs\06-Technische-Hinweise.md'
    Write-Check 'API-Key-Anleitungen' ($technical.Contains('3.1 Radarr-API-Key') -and $technical.Contains('3.2 Sonarr-API-Key') -and $technical.Contains('3.3 Optionaler Emby-API-Key')) 'Radarr, Sonarr und optionale Emby-Pop-ups'

    $settings = Read-Source 'Docs\01-Einstellungen.md'
    Write-Check 'API-Key-Querverweise' ($settings.Contains('Abschnitt 3.1') -and $settings.Contains('Abschnitt 3.2') -and $settings.Contains('Abschnitt 3.3')) 'Einstellungsanleitung verweist auf technische Anleitung'
}
catch {
    Write-Check 'Prüfung ausführbar' $false $_.Exception.Message
}

Write-Host ''
if ($script:Failed -eq 0) {
    Write-Host 'Alle lokalen SMD-5.0.0-RC1-Quelltextprüfungen bestanden.' -ForegroundColor Green
    Write-Host 'Hinweis: Dies ist kein .NET-Build und ersetzt keinen Windows-/Emby-PC1-/Clienttest.' -ForegroundColor Yellow
    exit 0
}
else {
    Write-Host ("{0} Prüfung(en) fehlgeschlagen." -f $script:Failed) -ForegroundColor Red
    exit 1
}
