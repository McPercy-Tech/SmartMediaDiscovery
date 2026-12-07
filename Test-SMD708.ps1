$ErrorActionPreference = 'Stop'
$Root = $PSScriptRoot
$Passed = 0
$Failed = 0

function Read-Source([string]$RelativePath) {
    $Path = Join-Path $Root $RelativePath
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { throw "Datei fehlt: $RelativePath" }
    return [System.IO.File]::ReadAllText($Path, [System.Text.Encoding]::UTF8)
}

function Check([string]$Name, [bool]$Ok, [string]$Detail) {
    if ($Ok) {
        $script:Passed++
        Write-Host ("OK      {0} – {1}" -f $Name, $Detail) -ForegroundColor Green
    }
    else {
        $script:Failed++
        Write-Host ("FEHLER  {0} – {1}" -f $Name, $Detail) -ForegroundColor Red
    }
}

Write-Host 'Smart Media Discovery 7.0.0.8 – MDBList-Filmidentität und lokalisierte Emby-Metadaten' -ForegroundColor Cyan
Write-Host 'Read-only: Es werden keine Emby-Einstellungen, Ports oder Dateien geändert.' -ForegroundColor Gray

try {
    $packageVersion = (Read-Source 'PACKAGE-VERSION.txt').Trim()
    $version = Read-Source 'VERSION.txt'
    $project = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscovery.ChannelPoC.csproj'
    $installer = Read-Source 'Build-And-Install.ps1'
    $releaseBuilder = Read-Source 'Build-ReleasePackage.ps1'
    $movieClient = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\MDBListClient.cs'
    $mixedClient = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\MDBListMixedClient.cs'
    $channel = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscoveryChannel.cs'
    $changelog = Read-Source 'CHANGELOG.md'

    Check 'Versionen konsistent' (
        $packageVersion -eq '7.0.0.8' -and
        $version.Contains('Plugin Assembly 7.0.0.8') -and
        $version.Contains('Paketstand 7.0.0.8') -and
        $project.Contains('<Version>7.0.0.8</Version>') -and
        $project.Contains('<AssemblyVersion>7.0.0.8</AssemblyVersion>') -and
        $project.Contains('<FileVersion>7.0.0.8</FileVersion>') -and
        $project.Contains('<InformationalVersion>7.0.0.8</InformationalVersion>') -and
        $installer.Contains('$ProductVersion = ''7.0.0.8''') -and
        $installer.Contains('$PluginAssemblyVersion = ''7.0.0.8''') -and
        $releaseBuilder.Contains('$ProductVersion = ''7.0.0.8''') -and
        $releaseBuilder.Contains('$PluginAssemblyVersion = ''7.0.0.8''')
    ) 'Paket, Projekt, Assembly und beide Buildwege verwenden 7.0.0.8'

    Check 'Normale MDBList-Filmlisten liefern keine sprachuneindeutige Beschreibung' (
        $movieClient.Contains('/movie/poster-only-v1/') -and
        $movieClient.Contains('&append_to_response=poster') -and
        -not $movieClient.Contains('&append_to_response=poster,description') -and
        $movieClient.Contains('Overview = null,') -and
        -not $movieClient.Contains('raw.Description')
    ) 'Es werden nur Listen-/Film-IDs und Poster übernommen; das Film-Overview bleibt Emby vorbehalten'

    Check 'Gemischte Listen ignorieren MDBList-Beschreibungen nur bei Filmen' (
        $mixedClient.Contains('/unified-array/poster-description-series-v1/') -and
        $mixedClient.Contains('&unified=true&append_to_response=poster,description') -and
        $mixedClient.Contains('Overview = null,') -and
        $mixedClient.Contains('Film-Overview=bewusst_ignoriert') -and
        $mixedClient.Contains('Serienbeschreibungen=') -and
        $mixedClient.Contains('Overview = string.IsNullOrWhiteSpace(raw.Description) ? raw.Overview : raw.Description')
    ) 'Film-Overview bleibt leer für Emby; Serienbeschreibungen bleiben unverändert'

    Check 'Normale und gemischte Filmlisten übergeben ihre Listenkennung' (
        $channel.Contains('CreateMovieItem(movie, presence, source, list.FolderKey)') -and
        $channel.Contains('CreateMovieItem(entry.Movie, moviePresence, source, list.FolderKey)') -and
        $channel.Contains('var listItemKey = hasMDBListFolderKey ? listFolderKey.Trim().ToLowerInvariant() : null;') -and
        $channel.Contains('"mdblist-" + listItemKey + "-movie-" + itemId') -and
        $channel.Contains('Id = channelItemId,')
    ) 'Film-Item-IDs sind pro konfigurierter MDBList eindeutig, auch bei gleichem Listennamen'

    Check 'MDBList-Filme erhalten einen eigenen einmaligen Metadaten-Refresh' (
        $channel.Contains('metadata-refresh-mdblist-v2') -and
        $channel.Contains('var metadataRefreshKey = hasMDBListFolderKey ? listItemKey + "-" + itemId : itemId;') -and
        $channel.Contains('var forceMetadataRefresh = ShouldRequestMetadataRefresh(metadataRefreshKey, metadataRefreshMarker);') -and
        $channel.Contains('private static bool ShouldRequestMetadataRefresh(string itemId, string markerFolderName)') -and
        $channel.Contains('Path.Combine(dataFolder, markerFolderName)')
    ) 'Refresh-Marker ist pro Liste und Film getrennt; v48 bleibt für andere Filmquellen erhalten'

    Check 'MDBList-Film-Overview bleibt für Embys Sprach-Metadaten leer' (
        $channel.Contains('Overview = isMDBListSource || string.IsNullOrWhiteSpace(movie.Overview) ? null : movie.Overview,') -and
        $channel.Contains('MDBList Overview is deliberately left empty') -and
        -not $channel.Contains('LockedFields = new[] { MetadataFields.Overview')
    ) 'MDBList setzt keine englische Beschreibung; Overview wird nicht gesperrt und bleibt Emby vorbehalten'

    Check 'Pro Film wird die Sprachstrategie protokolliert' (
        $channel.Contains('SMD-MDBLIST-MOVIE-ITEM:') -and
        $channel.Contains('MDBListOverview=ignoriert') -and
        $channel.Contains('EmbyOverview=leer') -and
        $channel.Contains('ForceUpdate={3}') -and
        $channel.Contains('Metadatenmarker={4}')
    ) 'Log weist explizit aus, dass MDBList-Overview ignoriert und Emby die Beschreibung überlassen wird'

    Check 'Bestehende Cache- und Artwork-Kennungen bleiben erhalten' (
        $version.Contains('Channel-DataVersion 81') -and
        $version.Contains('Artwork-URL-Revision 610') -and
        $version.Contains('Metadatenmarker v48 (übrige Filmquellen)') -and
        $version.Contains('MDBList-Metadatenmarker v2') -and
        $version.Contains('ImageEnhancer-Cachekennung v20')
    ) 'Kein globaler DataVersion-/Artwork-Reset; separater MDBList-Marker'

    $installerSource = Read-Source 'Build-And-Install.ps1'
    Check 'PowerShell-5.1-kompatibler Datei-Austausch bleibt erhalten' (
        $installerSource.Contains('Copy-Item -LiteralPath $StagedPlugin -Destination $TargetDll -Force -ErrorAction Stop') -and
        $installerSource.Contains('Copy-Item -LiteralPath $StagedManaged -Destination $ManagedTarget -Force -ErrorAction Stop') -and
        $installerSource.Contains('Copy-Item -LiteralPath $StagedNative -Destination $NativeTarget -Force -ErrorAction Stop') -and
        $installerSource.Contains('Copy-Item -LiteralPath $Backup -Destination $Target -Force -ErrorAction Stop') -and
        -not $installerSource.Contains('[System.IO.File]::Replace(')
    ) 'Bestehender Copy-Item-Installations- und Rollbackweg bleibt unverändert'

    Check 'Changelog dokumentiert die 7.0.0.8-Korrektur' (
        $changelog.Contains('## 7.0.0.8 – Sprachrichtige MDBList-Film-Inhaltsangaben über Emby') -and
        $changelog.Contains('Test-SMD708.ps1')
    ) 'Änderungen und Zielsystem-Abnahmegrenze sind dokumentiert'
}
catch {
    Check 'Prüfung ausführbar' $false $_.Exception.Message
}

Write-Host ("Ergebnis: {0} bestanden | {1} fehlgeschlagen" -f $Passed, $Failed)
if ($Failed -eq 0) {
    Write-Host 'Alle statischen SMD-7.0.0.8-Regressionstests bestanden.' -ForegroundColor Green
    Write-Host 'Dies ist kein .NET-Build und ersetzt keinen Windows-/Emby-/Client-Laufzeittest.' -ForegroundColor Yellow
    exit 0
}
Write-Host 'Die Quelltextprüfung hat Fehler gefunden. Nicht installieren, bevor diese behoben sind.' -ForegroundColor Red
exit 1
