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

Write-Host 'Smart Media Discovery 7.0.0.11 - MDBList-Sprachrefresh nach Emby-Kanalrefresh' -ForegroundColor Cyan
Write-Host 'Read-only: Es werden keine Emby-Einstellungen, Ports oder Dateien geaendert.' -ForegroundColor Gray

try {
    $packageVersion = (Read-Source 'PACKAGE-VERSION.txt').Trim()
    $version = Read-Source 'VERSION.txt'
    $project = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscovery.ChannelPoC.csproj'
    $installer = Read-Source 'Build-And-Install.ps1'
    $releaseBuilder = Read-Source 'Build-ReleasePackage.ps1'
    $movieClient = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\MDBListClient.cs'
    $seriesClient = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\MDBListSeriesClient.cs'
    $badgeEnhancer = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\MovieStatusImageEnhancer.cs'
    $mixedClient = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\MDBListMixedClient.cs'
    $channel = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscoveryChannel.cs'
    $bridge = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmdChannelMetadataLanguageBridge.cs'
    $changelog = Read-Source 'CHANGELOG.md'

    Check 'Versionen konsistent' (
        $packageVersion -eq '7.0.0.11' -and
        $version.Contains('Plugin Assembly 7.0.0.11') -and
        $version.Contains('Paketstand 7.0.0.11') -and
        $version.Contains('MDBList-Sprachmarker v4') -and
        $project.Contains('<Version>7.0.0.11</Version>') -and
        $project.Contains('<AssemblyVersion>7.0.0.11</AssemblyVersion>') -and
        $project.Contains('<FileVersion>7.0.0.11</FileVersion>') -and
        $project.Contains('<InformationalVersion>7.0.0.11</InformationalVersion>') -and
        $installer.Contains('$ProductVersion = ''7.0.0.11''') -and
        $installer.Contains('$PluginAssemblyVersion = ''7.0.0.11''') -and
        $releaseBuilder.Contains('$ProductVersion = ''7.0.0.11''') -and
        $releaseBuilder.Contains('$PluginAssemblyVersion = ''7.0.0.11''')
    ) 'Paket, Projekt, Assembly, Marker und beide Buildwege verwenden 7.0.0.11'

    Check 'Emby-Metadatensprache wird aus der Serverkonfiguration gelesen' (
        $bridge.Contains('configuration.PreferredMetadataLanguage') -and
        $bridge.Contains('configuration.UICulture') -and
        $bridge.Contains('item.PreferredMetadataLanguage = language;') -and
        $bridge.Contains('RefreshFullItem(item, refreshOptions, CancellationToken.None)') -and
        $bridge.Contains('ITaskManager _taskManager') -and
        $bridge.Contains('TaskCompleted += OnTaskCompleted') -and
        $bridge.Contains('as IScheduledTask') -and $bridge.Contains('scheduledTask.Key') -and
        $bridge.Contains('RefreshInternetChannels') -and
        $bridge.Contains('TaskCompletionStatus.Completed') -and
        $bridge.Contains('_refreshStoredFallbacks()') -and $bridge.Contains('ProcessStoredMDBListItemsAsync')
    ) 'Server-PreferredMetadataLanguage, mit UICulture als Rueckfall, wird beim direkten Emby-Refresh verwendet'

    Check 'Der Sprachrefresh haengt nicht an Bibliotheksereignissen' (
        -not $bridge.Contains('ItemAdding +=') -and
        -not $bridge.Contains('ItemUpdated +=') -and
        $bridge.Contains('using MediaBrowser.Controller.Channels;') -and
        $bridge.Contains('public void Schedule(IEnumerable<ChannelItemInfo> channelItems)') -and
        $bridge.Contains('IsMDBListItem(candidate)') -and
        $bridge.Contains('candidate.ExternalId, request.ExternalId') -and
        $bridge.Contains('IsMDBListItem(persistedItem)') -and
        $bridge.Contains('SmdDiscovery') -and
        $bridge.Contains('SmdSeriesDiscovery')
    ) 'SMD plant den Refresh selbst und findet die persistierten Channel-Items ueber ihre ExternalId'

    Check 'Channelrefresh laedt Fallbacktexte fuer bereits gespeicherte Eintraege nach' (
        $channel.Contains('RefreshStoredMDBListFallbacksAsync') -and
        $channel.Contains('IsStoredMDBListItem') -and
        $channel.Contains('MDBListClient.GetMovies(list, apiKey, offset') -and
        $channel.Contains('MDBListSeriesClient.GetShows(list, apiKey, offset') -and
        $channel.Contains('MDBListMixedClient.GetItems(list, apiKey, offset') -and
        $channel.Contains('_metadataLanguageBridge.Schedule(matches)') -and
        $channel.Contains('GetMDBListMovieItemKey') -and
        $channel.Contains('GetMDBListSeriesExternalId') -and
        $channel.Contains('var hasApiKey = !string.IsNullOrWhiteSpace(apiKey);') -and
        $channel.Contains('var scheduledExternalIds = new HashSet<string>') -and
        $channel.Contains('var fallbackOnly = new List<ChannelItemInfo>();') -and
        $channel.Contains('Overview = item.Overview,') -and
        $channel.Contains('if (!hasApiKey) continue;') -and
        $bridge.Contains('await _refreshStoredFallbacks().ConfigureAwait(false);') -and
        $bridge.Contains('return;')
    ) 'Der Emby-Task Refresh Channels laedt Fallbacktexte erneut und plant uebrige gespeicherte Items aus dem Bestand ein'

    Check 'Der Refresh wartet batchweise auf Embys automatische Kanal-Metadatenläufe' (
        $bridge.Contains('WaitForEmbyRefreshIdleAsync(found.Values)') -and
        $bridge.Contains('private async Task<HashSet<Guid>> WaitForEmbyRefreshIdleAsync(IEnumerable<BaseItem> items)') -and
        $bridge.Contains('refreshQueue.Any(entry => entry.Item1 == item.InternalId)') -and
        $bridge.Contains('GetRefreshProgress(item.InternalId).HasValue') -and
        $bridge.Contains('consecutiveIdleChecks[pair.Key] >= 3')
    ) 'Der Sprachrefresh wartet für den ganzen Batch auf den Abschluss der automatischen Emby-Updates'

    Check 'Der gezielte Refresh erzwingt Metadaten, aber keine Bildaktualisierung' (
        $bridge.Contains('MetadataRefreshMode = MetadataRefreshMode.FullRefresh') -and
        $bridge.Contains('ImageRefreshMode = MetadataRefreshMode.ValidationOnly') -and
        $bridge.Contains('ReplaceAllMetadata = false') -and
        $bridge.Contains('ForceSave = true') -and
        $bridge.Contains('item.DateLastRefreshed = default(DateTimeOffset);') -and
        -not $bridge.Contains('item.DateLastRefreshed = default(DateTime);') -and
        $bridge.Contains('item.Overview = null;') -and
        $bridge.Contains('FallbackOverview = info.Overview') -and
        $bridge.Contains('fallbackRestored = true;') -and
        $bridge.Contains('_libraryManager.UpdateItem(item, parent, ItemUpdateType.MetadataEdit, null);') -and
        $bridge.Contains('_libraryManager.UpdateItem(item, fallbackParent, ItemUpdateType.MetadataEdit, null);')
    ) 'Nur Inhalts-/Metadaten werden neu bezogen; Poster bleiben unangetastet und SMD-ProviderIds bleiben erhalten'

    Check 'Sprachmarker bindet den Erfolg an den aktuellen Beschreibungstext' (
        $bridge.Contains('smd-mdblist-language-refresh-v4') -and
        $bridge.Contains('GetMarkerPath(item, language)') -and
        $bridge.Contains('File.ReadAllLines(markerPath, Encoding.UTF8)') -and
        $bridge.Contains('IsLanguageMarkerCurrent(markerPath, language, item.Overview)') -and
        $bridge.Contains('BuildLanguageMarkerContent(language, item.Overview)') -and
        $bridge.Contains('File.WriteAllText(markerPath, BuildLanguageMarkerContent(language, item.Overview), Encoding.UTF8)')
    ) 'Ein Marker überspringt nur dann, wenn Sprache und Fingerprint zur aktuell gespeicherten Overview passen'

    Check 'Alle drei MDBList-Pfade planen den Sprachrefresh' (
        ([regex]::Matches($channel, '_metadataLanguageBridge\.Schedule\(items\);')).Count -eq 3
    ) 'Normale Filmlisten, normale Serienlisten und gemischte Listen sind abgedeckt'

    Check 'Alte 7.0.0.5-MDBList-Items bleiben erkennbar' (
        $bridge.Contains('ExternalId.StartsWith("mdblist"') -and
        $bridge.Contains('ExternalId.StartsWith("smd-series-v2-"') -and
        $bridge.Contains('!item.ExternalId.StartsWith("smd-series-v2-sonarr-search-"') -and
        $channel.Contains('item.ProviderIds.TryGetValue("SmdDiscovery"') -and
        $channel.Contains('item.ProviderIds.TryGetValue("SmdSeriesDiscovery"')
    ) 'Bereits gespeicherte Eintraege aus dem bisherigen 7.0.0.5-Paket werden weiterhin erkannt'

    Check 'Normale Film-MDBList liefert Beschreibung als Fallback' (
        $movieClient.Contains('/movie/poster-description-v4/') -and
        $movieClient.Contains('&append_to_response=poster,description') -and
        $movieClient.Contains('Overview = string.IsNullOrWhiteSpace(raw.Description) ? raw.Overview : raw.Description,') -and
        $movieClient.Contains('[DataMember(Name = "description")] public string Description { get; set; }')
    ) 'MDBList-Text bleibt sichtbar, bis Emby seine sprachrichtige Overview liefert'

    Check 'Normale Serien-MDBList liefert Beschreibung als Fallback' (
        $seriesClient.Contains('/show/poster-description-v3/') -and
        $seriesClient.Contains('&append_to_response=poster,description') -and
        $seriesClient.Contains('Overview = string.IsNullOrWhiteSpace(raw.Description) ? raw.Overview : raw.Description,')
    ) 'Serienbeschreibung bleibt als Fallback sichtbar, bis Emby seine sprachrichtige Overview liefert'

    Check 'MDBList-Seriendaten vertragen fehlende und null-Zahlenfelder' (
        $seriesClient.Contains('[DataMember(Name="id")] public int? Id { get; set; }') -and
        $seriesClient.Contains('[DataMember(Name="release_year")] public int? ReleaseYear { get; set; }') -and
        $seriesClient.Contains('[DataMember(Name="year")] public int? Year { get; set; }') -and
        $seriesClient.Contains('raw.ReleaseYear.GetValueOrDefault()') -and
        $seriesClient.Contains('raw.Year.GetValueOrDefault()') -and
        $seriesClient.Contains('raw.Id.HasValue && raw.Id.Value > 0') -and
        $seriesClient.Contains('posters.TryGetValue(tmdb.Value, out poster)') -and
        $seriesClient.Contains('raw.Id.Value.ToString(CultureInfo.InvariantCulture) : null')
    ) 'Optionale MDBList-Zahlenfelder sind nullable; Poster und IDs haben sichere Rückfallpfade'

    Check 'E-Badgefarbe folgt dem Medientyp' (
        $badgeEnhancer.Contains('SMD-cover-banner-v21-smd710-media-type-e-badge') -and
        $badgeEnhancer.Contains('case "E":') -and
        $badgeEnhancer.Contains('MoviePresenceService.IsSmartMediaDiscoveryItem(item)') -and
        $badgeEnhancer.Contains('return GetPlatformColor("Radarr");') -and
        $badgeEnhancer.Contains('SeriesPresenceService.IsSmartMediaDiscoverySeries(item)') -and
        $badgeEnhancer.Contains('return GetPlatformColor("Sonarr");')
    ) 'Reines E ist bei Filmen Radarr-orange und bei Serien Sonarr-hellblau'

    Check 'ImageEnhancer-Cachekennung wird fuer die neuen Filmfarben angehoben' (
        $version.Contains('ImageEnhancer-Cachekennung v21') -and
        $badgeEnhancer.Contains('SMD-cover-banner-v21-smd710-media-type-e-badge')
    ) 'Alte gecachte Film-E-Bilder werden nicht weiterverwendet'

    Check 'Gemischte MDBList liefert Beschreibungen fuer beide Medientypen' (
        $mixedClient.Contains('/unified-array/poster-description-v5/') -and
        $mixedClient.Contains('&unified=true&append_to_response=poster,description') -and
        ([regex]::Matches($mixedClient, 'Overview = string.IsNullOrWhiteSpace\(raw.Description\) \? raw.Overview : raw.Description,')).Count -eq 2
    ) 'Gemischte Listen erhalten MDBList-Film- und Serienbeschreibungen als Fallback'

    Check 'Nicht-MDBList-Quellen behalten ihre bisherige Beschreibung' (
        $channel.Contains('Overview = string.IsNullOrWhiteSpace(movie.Overview) ? null : movie.Overview,') -and
        $channel.Contains('Overview = string.IsNullOrWhiteSpace(series.Overview) ? null : series.Overview,') -and
        $channel.Contains('if (hasMDBListFolderKey) providerIds["SmdMDBList"] = "1";') -and
        $channel.Contains('Fallbackbeschreibungen={2}') -and
        -not $channel.Contains('MDBListOverview=ignoriert')
    ) 'Die Aenderung beschraenkt sich auf MDBList; Sonarr-Suchergebnisse und andere Filmquellen bleiben bestehen'

    Check 'Channel- und Artwork-Kennungen bleiben unveraendert' (
        $version.Contains('Channel-DataVersion 81') -and
        $version.Contains('Artwork-URL-Revision 610') -and
        $version.Contains('ImageEnhancer-Cachekennung v21') -and
        $version.Contains('Gateway 0.9.0')
    ) 'Kein globaler Channel-DataVersion-, Artwork- oder Gateway-Reset'

    Check 'PowerShell-5.1-kompatibler Datei-Austausch bleibt erhalten' (
        $installer.Contains('Copy-Item -LiteralPath $StagedPlugin -Destination $TargetDll -Force -ErrorAction Stop') -and
        $installer.Contains('Copy-Item -LiteralPath $StagedManaged -Destination $ManagedTarget -Force -ErrorAction Stop') -and
        $installer.Contains('Copy-Item -LiteralPath $StagedNative -Destination $NativeTarget -Force -ErrorAction Stop') -and
        $installer.Contains('Copy-Item -LiteralPath $Backup -Destination $Target -Force -ErrorAction Stop') -and
        -not $installer.Contains('[System.IO.File]::Replace(')
    ) 'Bestehender Copy-Item-Installations- und Rollbackweg bleibt unveraendert'

    Check 'Sprachmarker ist an Sprache und aktuellen Beschreibungstext gebunden' (
        $bridge.Contains('MarkerFolderName = "smd-mdblist-language-refresh-v4";') -and
        $bridge.Contains('File.ReadAllLines(markerPath, Encoding.UTF8)') -and
        $bridge.Contains('GetOverviewFingerprint(overview)') -and
        $bridge.Contains('SHA256.Create()') -and
        $bridge.Contains('BuildLanguageMarkerContent(language, item.Overview)')
    ) 'Ein alter Sprachmarker gilt nur noch, wenn die gespeicherte Beschreibung inhaltlich dem zuletzt lokalisierten Text entspricht'

    Check 'Emby-Kanalrefresh wird vor der Markerentscheidung vollständig abgewartet' (
        $bridge.Contains('WaitForEmbyRefreshIdleAsync(found.Values)') -and
        $bridge.Contains('Task<HashSet<Guid>> WaitForEmbyRefreshIdleAsync(IEnumerable<BaseItem> items)') -and
        $bridge.Contains('consecutiveIdleChecks[pair.Key] >= 3') -and
        $bridge.IndexOf('WaitForEmbyRefreshIdleAsync(found.Values)') -ge 0 -and
        $bridge.IndexOf('IsLanguageMarkerCurrent(markerPath, language, item.Overview)') -gt $bridge.IndexOf('WaitForEmbyRefreshIdleAsync(found.Values)') -and
        $bridge.Contains('_libraryManager.GetItemById(itemId)')
    ) 'Die Markierung wird erst nach Ende der automatischen Emby-Aktualisierung mit dem erneut geladenen Datenbankeintrag verglichen'

    Check 'Veraltete Marker aus v3 werden einmalig erneuert' (
        $bridge.Contains('smd-mdblist-language-refresh-v4') -and
        -not $bridge.Contains('MarkerFolderName = "smd-mdblist-language-refresh-v3";') -and
        $version.Contains('MDBList-Sprachmarker v4')
    ) 'Der erste Start mit 7.0.0.11 lokalisiert vorhandene MDBList-Items einmalig neu'

    Check 'Changelog dokumentiert den Sprachrefresh-Fix aus 7.0.0.11' (
        $changelog.Contains('## 7.0.0.11') -and
        $changelog.Contains('Emby-Kanalrefresh') -and
        $changelog.Contains('Sprachmarker') -and
        $changelog.Contains('Test-SMD711.ps1')
    ) 'Der persistente Sprachrefresh nach automatischem Emby-Channel-Refresh ist dokumentiert'
}
catch {
    Check 'Pruefung ausfuehrbar' $false $_.Exception.Message
}

Write-Host ("Ergebnis: {0} bestanden | {1} fehlgeschlagen" -f $Passed, $Failed)
if ($Failed -eq 0) {
    Write-Host 'Alle statischen SMD-7.0.0.11-Regressionstests bestanden.' -ForegroundColor Green
    Write-Host 'Dies ist kein .NET-Build und ersetzt keinen Windows-/Emby-/Client-Laufzeittest.' -ForegroundColor Yellow
    exit 0
}
Write-Host 'Die Quelltextpruefung hat Fehler gefunden. Nicht installieren, bevor diese behoben sind.' -ForegroundColor Red
exit 1
