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

Write-Host 'Smart Media Discovery 6.0 – statische Paketprüfung (read-only)' -ForegroundColor Cyan
try {
    [xml]$project = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscovery.ChannelPoC.csproj'
    $group = $project.Project.PropertyGroup | Where-Object { $_.AssemblyVersion } | Select-Object -First 1
    Write-Check 'Assemblyversion' ($null -ne $group -and [string]$group.AssemblyVersion -eq '6.0.0.0') ([string]$group.AssemblyVersion)
    Write-Check 'Paketversion' ((Read-Source 'PACKAGE-VERSION.txt').Trim() -eq '6.0') ((Read-Source 'PACKAGE-VERSION.txt').Trim())

    $build = Read-Source 'Build-And-Install.ps1'
    Write-Check 'Installer-Version' ($build.Contains("`$ProductVersion = '6.0'") -and $build.Contains("`$PluginAssemblyVersion = '6.0.0.0'") -and $build.Contains("'SMD-6.0-'")) 'Installer- und Assemblyversion konsistent'

    $docs = @('01-Einstellungen.md','02-Filme.md','03-Serien.md','04-Globale-Suche.md','05-Benachrichtigungen.md','06-Technische-Hinweise.md','07-Datenquellen.md','08-Filme-Serien.md')
    $docsPresent = $true
    foreach ($doc in $docs) { if (-not (Test-Path -LiteralPath (Join-Path $root ('Docs\' + $doc)) -PathType Leaf)) { $docsPresent = $false } }
    $resources = @($project.Project.ItemGroup.EmbeddedResource | Where-Object { $_.Include -like '..\..\Docs\*' })
    Write-Check 'Acht Hilfedokumente' ($docsPresent -and $resources.Count -eq 8) ("Dateien vorhanden; Embedded Resources={0}/8" -f $resources.Count)

    $help = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmdHelpContent.cs'
    $helpOk = $help.Contains('"Filme + Serien"') -and $help.Contains('Docs.08-Filme-Serien.md') -and $help.Contains('help-mixed')
    Write-Check 'Hilfeverzeichnis' $helpOk 'Neuer Hilfeeintrag im bestehenden Über-SMD-Bereich'
    $art = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\MDBListFolderImageProvider.cs'
    $assetNodes = @($project.Project.ItemGroup.EmbeddedResource | Where-Object { $_.Include -like 'Assets\help-*.png' })
    $assetOk = $art.Contains('help-mixed') -and $assetNodes.Count -eq 8 -and (Test-Path -LiteralPath (Join-Path $root 'src\SmartMediaDiscovery.ChannelPoC\Assets\help-mixed.png'))
    Write-Check 'Hilfe-Cover' $assetOk ("Neue Cover-Ressource vorhanden; eingebettete Help-Assets={0}/8" -f $assetNodes.Count)

    $config = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\PluginConfiguration.cs'
    $plugin = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\Plugin.cs'
    $configOk = $config.Contains('MDBListMixedUrls') -and $plugin.Contains('MDBListMixedUrls = current.MDBListMixedUrls') -and $plugin.Contains('MDBListMixedClient.NormalizeUrlLines(options.MDBListMixedUrls)')
    Write-Check 'Einstellungsintegration' $configOk 'Feld, Laden und Speichern verbunden'

    $mixed = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\MDBListMixedClient.cs'
    $mixedOk = $mixed.Contains('&unified=true') -and $mixed.Contains('typeof(List<MixedRawItem>)') -and $mixed.Contains('Direktes Array') -and $mixed.Contains('document.Root.Elements()') -and $mixed.Contains('Rank') -and $mixed.Contains('CacheDuration = TimeSpan.FromHours(12)') -and $mixed.Contains('ExtractPosterCandidate')
    Write-Check 'MDBList-Mischclient' $mixedOk 'Direktes unified-JSON-Array, Medientyp, Rangfolge, Poster und eigener 12h-Cache'

    $channel = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscoveryChannel.cs'
    $routeOk = $channel.Contains('MixedMediaRootFolderId') -and $channel.Contains('MDBListMixedFolderPrefix') -and $channel.Contains('CreateMovieItem(entry.Movie, moviePresence, source)') -and $channel.Contains('CreateSeriesItem(entry.Series, seriesPresence, list.FolderKey)')
    Write-Check 'Getrennte Navigation und Wiederverwendung' $routeOk 'Eigene Route; bestehende Film-/Serien-Erzeugung'
    $store = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\RadarrSearchResultStore.cs'
    Write-Check 'Channel-DataVersion' ($store.Contains('_dataVersion = 70')) 'Farbpalette und Cacheversion 70 bleiben gegenüber 5.0.2 unverändert'

    $settings = Read-Source 'Docs\01-Einstellungen.md'
    $helpDoc = Read-Source 'Docs\08-Filme-Serien.md'
    Write-Check 'Dokumentation' ($settings.Contains('6.4 MDBList – Filme + Serien') -and $helpDoc.Contains('reine Filmlisten') -and $helpDoc.Contains('reine Serienlisten') -and $helpDoc.Contains('gemischte Listen')) 'Einstellungen und neue Anleitung vorhanden'

    $enhancer = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\MovieStatusImageEnhancer.cs'
    $radarrColorOk = [regex]::IsMatch($enhancer, 'case "R":\s*case "ER":\s*case "RQ": return new SKColor\(190, 105, 25, 235\);')
    $sonarrColorOk = [regex]::IsMatch($enhancer, 'case "S":\s*case "ES":\s*case "SQ": return new SKColor\(24, 132, 78, 240\);')
    $newColorOk = $enhancer.Contains('case "NEW":') -and $enhancer.Contains('SeriesPresenceService.IsSmartMediaDiscoverySeries(item)') -and $enhancer.Contains('MoviePresenceService.IsSmartMediaDiscoveryItem(item)')
    Write-Check 'Radarr-Farbpalette' $radarrColorOk 'R, E+R und R? sind orange'
    Write-Check 'Sonarr-Farbpalette' $sonarrColorOk 'S, E+S und S? sind grün'
    Write-Check 'Neu-Banner nach Medientyp' $newColorOk 'NEU wird bei Serien grün und bei Filmen orange'
    $bannerGeometryOk = $enhancer.Contains('imageHeight * 0.14f') -and $enhancer.Contains('imageWidth * 0.19f') -and $enhancer.Contains('SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold)') -and $enhancer.Contains('TextAlign = SKTextAlign.Center')
    Write-Check 'Banner-Layout unverändert' $bannerGeometryOk 'Proportionen, Arial Bold und Zentrierung bleiben bestehen'
    $notifyColorOk = $enhancer.Contains('case "info": return new SKColor(38, 113, 196, 238);') -and $enhancer.Contains('case "success": return new SKColor(35, 145, 91, 240);')
    Write-Check 'Benachrichtigungsfarben unverändert' $notifyColorOk 'Bestehende Benachrichtigungs-Farbzuordnung bleibt erhalten'

    $ua = @(
        (Read-Source 'src\SmartMediaDiscovery.ChannelPoC\RadarrClient.cs'),
        (Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SonarrClient.cs'),
        (Read-Source 'src\SmartMediaDiscovery.ChannelPoC\MDBListClient.cs'),
        (Read-Source 'src\SmartMediaDiscovery.ChannelPoC\MDBListSeriesClient.cs'),
        (Read-Source 'src\SmartMediaDiscovery.ChannelPoC\TraktClient.cs'),
        (Read-Source 'src\SmartMediaDiscovery.ChannelPoC\WikidataClient.cs'),
        (Read-Source 'src\SmartMediaDiscovery.ChannelPoC\EmbyNotificationClient.cs')
    ) -join "`n"
    Write-Check 'User-Agent-Version' ($ua.Contains('SmartMediaDiscovery/6.0') -and $ua -notmatch 'SmartMediaDiscovery/(2\.0\.1|5\.0\.0-rc1|5\.0\.2)') 'Alle aktuellen HTTP-Clients tragen 6.0; keine alten 5.0.2-User-Agents'

    $verify = Read-Source 'Verify-Package.ps1'
    Write-Check 'Paketvollständigkeit' ($verify.Contains('Docs\08-Filme-Serien.md') -and $verify.Contains('Assets\help-mixed.png') -and $verify.Contains('MDBListMixedClient.cs') -and $verify.Contains('Test-SMD600.ps1')) 'Paketprüfung kennt neue Hilfe-Ressourcen'
}
catch { Write-Check 'Prüfung ausführbar' $false $_.Exception.Message }

Write-Host ''
Write-Host ("Bestanden: {0} | Fehlgeschlagen: {1}" -f $script:Passed, $script:Failed)
if ($script:Failed -eq 0) {
    Write-Host 'Alle lokalen SMD-6.0-Quelltextprüfungen bestanden.' -ForegroundColor Green
    Write-Host 'Hinweis: Dies ist kein .NET-Build und ersetzt keinen Windows-/Emby-PC1-/Clienttest.' -ForegroundColor Yellow
    exit 0
}
exit 1
