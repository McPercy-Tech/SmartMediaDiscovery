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
        Write-Host ("OK      {0} - {1}" -f $Name, $Detail) -ForegroundColor Green
    }
    else {
        $script:Failed++
        Write-Host ("FEHLER  {0} - {1}" -f $Name, $Detail) -ForegroundColor Red
    }
}

Write-Host 'Smart Media Discovery 7.0.0.9 - MDBList-Sprachkorrektur fuer Filme und Serien' -ForegroundColor Cyan
Write-Host 'Read-only: Es werden keine Emby-Einstellungen, Ports oder Dateien geaendert.' -ForegroundColor Gray

try {
    $packageVersion = (Read-Source 'PACKAGE-VERSION.txt').Trim()
    $version = Read-Source 'VERSION.txt'
    $project = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscovery.ChannelPoC.csproj'
    $installer = Read-Source 'Build-And-Install.ps1'
    $releaseBuilder = Read-Source 'Build-ReleasePackage.ps1'
    $movieClient = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\MDBListClient.cs'
    $seriesClient = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\MDBListSeriesClient.cs'
    $mixedClient = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\MDBListMixedClient.cs'
    $channel = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscoveryChannel.cs'
    $bridge = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmdChannelMetadataLanguageBridge.cs'
    $changelog = Read-Source 'CHANGELOG.md'

    Check 'Versionen konsistent' (
        $packageVersion -eq '7.0.0.9' -and
        $version.Contains('Plugin Assembly 7.0.0.9') -and
        $version.Contains('Paketstand 7.0.0.9') -and
        $version.Contains('MDBList-Sprachmarker v2') -and
        $project.Contains('<Version>7.0.0.9</Version>') -and
        $project.Contains('<AssemblyVersion>7.0.0.9</AssemblyVersion>') -and
        $project.Contains('<FileVersion>7.0.0.9</FileVersion>') -and
        $project.Contains('<InformationalVersion>7.0.0.9</InformationalVersion>') -and
        $installer.Contains('$ProductVersion = ''7.0.0.9''') -and
        $installer.Contains('$PluginAssemblyVersion = ''7.0.0.9''') -and
        $releaseBuilder.Contains('$ProductVersion = ''7.0.0.9''') -and
        $releaseBuilder.Contains('$PluginAssemblyVersion = ''7.0.0.9''')
    ) 'Paket, Projekt, Assembly, Marker und beide Buildwege verwenden 7.0.0.9'

    Check 'Emby-Metadatensprache wird aus der Serverkonfiguration gelesen' (
        $bridge.Contains('configuration.PreferredMetadataLanguage') -and
        $bridge.Contains('configuration.UICulture') -and
        $bridge.Contains('item.PreferredMetadataLanguage = language;') -and
        $bridge.Contains('RefreshFullItem(item, refreshOptions, CancellationToken.None)')
    ) 'Server-PreferredMetadataLanguage, mit UICulture als Rueckfall, wird beim direkten Emby-Refresh verwendet'

    Check 'Der Sprachrefresh haengt nicht an Bibliotheksereignissen' (
        -not $bridge.Contains('ItemAdding +=') -and
        -not $bridge.Contains('ItemUpdated +=') -and
        $bridge.Contains('using MediaBrowser.Controller.Channels;') -and
        $bridge.Contains('public void Schedule(IEnumerable<ChannelItemInfo> channelItems)') -and
        $bridge.Contains('candidate.ProviderIds.ContainsKey("SmdMDBList")') -and
        $bridge.Contains('candidate.ExternalId, request.ExternalId') -and
        $bridge.Contains('persistedItem.ProviderIds.ContainsKey("SmdMDBList")')
    ) 'SMD plant den Refresh selbst und findet die persistierten Channel-Items ueber ihre ExternalId'

    Check 'Der Refresh wartet auf Embys ersten Kanal-Metadatenlauf' (
        $bridge.Contains('_libraryManager.GetInternalId(item.Id)') -and
        $bridge.Contains('GetRefreshQueue().Any(x => x.Item1 == internalId)') -and
        $bridge.Contains('GetRefreshProgress(internalId).HasValue') -and
        $bridge.Contains('WaitForEmbyRefreshIdleAsync(item)')
    ) 'Der gezielte Sprachrefresh laeuft erst nach Abschluss der bereits eingereihten Emby-Aktualisierung'

    Check 'Der gezielte Refresh erzwingt Metadaten, aber keine Bildaktualisierung' (
        $bridge.Contains('MetadataRefreshMode = MetadataRefreshMode.FullRefresh') -and
        $bridge.Contains('ImageRefreshMode = MetadataRefreshMode.ValidationOnly') -and
        $bridge.Contains('ReplaceAllMetadata = false') -and
        $bridge.Contains('ForceSave = true') -and
        $bridge.Contains('item.Overview = null;') -and
        $bridge.Contains('_libraryManager.UpdateItem(item, parent, ItemUpdateType.MetadataEdit);')
    ) 'Nur Inhalts-/Metadaten werden neu bezogen; Poster bleiben unangetastet und SMD-ProviderIds bleiben erhalten'

    Check 'Der Refresh ist pro Item und Sprache einmalig markiert' (
        $bridge.Contains('smd-mdblist-language-refresh-v2') -and
        $bridge.Contains('GetMarkerPath(item, language)') -and
        $bridge.Contains('File.Exists(markerPath)') -and
        $bridge.Contains('File.WriteAllText(markerPath, language)')
    ) 'Ein persistenter ProgramData-Marker verhindert wiederholte Vollrefreshs bei jedem Listenaufruf'

    Check 'Alle drei MDBList-Pfade planen den Sprachrefresh' (
        ([regex]::Matches($channel, '_metadataLanguageBridge\.Schedule\(items\);')).Count -eq 3
    ) 'Normale Filmlisten, normale Serienlisten und gemischte Listen sind abgedeckt'

    Check 'Normale Film-MDBList fordert nur Poster an' (
        $movieClient.Contains('/movie/poster-only-v1/') -and
        $movieClient.Contains('&append_to_response=poster') -and
        -not $movieClient.Contains('&append_to_response=poster,description') -and
        $movieClient.Contains('Overview = null,')
    ) 'MDBList-Filmbeschreibungen werden nicht als sprachuneindeutiger Text uebernommen'

    Check 'Normale Serien-MDBList fordert nur Poster an' (
        $seriesClient.Contains('/show/poster-only-v1/') -and
        $seriesClient.Contains('&append_to_response=poster') -and
        -not $seriesClient.Contains('&append_to_response=poster,description') -and
        $seriesClient.Contains('Overview = null,')
    ) 'Auch Serienbeschreibungen aus MDBList werden nicht ungeprueft uebernommen'

    Check 'Gemischte MDBList fordert nur Poster fuer beide Medientypen an' (
        $mixedClient.Contains('/unified-array/poster-only-v2/') -and
        $mixedClient.Contains('&unified=true&append_to_response=poster') -and
        -not $mixedClient.Contains('&unified=true&append_to_response=poster,description') -and
        $mixedClient.Contains('Overview = null,') -and
        $mixedClient.Contains('Serien-Overview=bewusst_ignoriert')
    ) 'Gemischte Listen importieren keine Film- oder Serienbeschreibungen aus MDBList'

    Check 'Nicht-MDBList-Quellen behalten ihre bisherige Beschreibung' (
        $channel.Contains('Overview = isMDBListSource || string.IsNullOrWhiteSpace(movie.Overview) ? null : movie.Overview,') -and
        $channel.Contains('Overview = isMDBListSeriesItem || string.IsNullOrWhiteSpace(series.Overview) ? null : series.Overview,') -and
        $channel.Contains('if (hasMDBListFolderKey) providerIds["SmdMDBList"] = "1";')
    ) 'Die Aenderung beschraenkt sich auf MDBList; Sonarr-Suchergebnisse und andere Filmquellen bleiben bestehen'

    Check 'Channel- und Artwork-Kennungen bleiben unveraendert' (
        $version.Contains('Channel-DataVersion 81') -and
        $version.Contains('Artwork-URL-Revision 610') -and
        $version.Contains('ImageEnhancer-Cachekennung v20') -and
        $version.Contains('Gateway 0.9.0')
    ) 'Kein globaler Channel-DataVersion-, Artwork- oder Gateway-Reset'

    Check 'PowerShell-5.1-kompatibler Datei-Austausch bleibt erhalten' (
        $installer.Contains('Copy-Item -LiteralPath $StagedPlugin -Destination $TargetDll -Force -ErrorAction Stop') -and
        $installer.Contains('Copy-Item -LiteralPath $StagedManaged -Destination $ManagedTarget -Force -ErrorAction Stop') -and
        $installer.Contains('Copy-Item -LiteralPath $StagedNative -Destination $NativeTarget -Force -ErrorAction Stop') -and
        $installer.Contains('Copy-Item -LiteralPath $Backup -Destination $Target -Force -ErrorAction Stop') -and
        -not $installer.Contains('[System.IO.File]::Replace(')
    ) 'Bestehender Copy-Item-Installations- und Rollbackweg bleibt unveraendert'

    Check 'Changelog dokumentiert 7.0.0.9 und den offenen Serienlistenfehler' (
        $changelog.Contains('## 7.0.0.9') -and $changelog.Contains('MDBList-Metadaten') -and
        $changelog.Contains('Test-SMD709.ps1') -and
        $changelog.Contains('fehlerhafte MDBList-Serienlistenfall')
    ) 'Sprachkorrektur und separater offener Serienlistenpunkt sind dokumentiert'
}
catch {
    Check 'Pruefung ausfuehrbar' $false $_.Exception.Message
}

Write-Host ("Ergebnis: {0} bestanden | {1} fehlgeschlagen" -f $Passed, $Failed)
if ($Failed -eq 0) {
    Write-Host 'Alle statischen SMD-7.0.0.9-Regressionstests bestanden.' -ForegroundColor Green
    Write-Host 'Dies ist kein .NET-Build und ersetzt keinen Windows-/Emby-/Client-Laufzeittest.' -ForegroundColor Yellow
    exit 0
}
Write-Host 'Die Quelltextpruefung hat Fehler gefunden. Nicht installieren, bevor diese behoben sind.' -ForegroundColor Red
exit 1
