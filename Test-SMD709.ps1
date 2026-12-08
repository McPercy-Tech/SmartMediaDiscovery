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

Write-Host 'Smart Media Discovery 7.0.0.9 – MDBList-Sprachkorrektur für Filme und Serien' -ForegroundColor Cyan
Write-Host 'Read-only: Es werden keine Emby-Einstellungen, Ports oder Dateien geändert.' -ForegroundColor Gray

try {
    $packageVersion = (Read-Source 'PACKAGE-VERSION.txt').Trim()
    $version = Read-Source 'VERSION.txt'
    $project = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscovery.ChannelPoC.csproj'
    $installer = Read-Source 'Build-And-Install.ps1'
    $releaseBuilder = Read-Source 'Build-ReleasePackage.ps1'
    $seriesClient = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\MDBListSeriesClient.cs'
    $mixedClient = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\MDBListMixedClient.cs'
    $channel = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscoveryChannel.cs'
    $bridge = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmdChannelMetadataLanguageBridge.cs'
    $changelog = Read-Source 'CHANGELOG.md'

    Check 'Versionen konsistent' (
        $packageVersion -eq '7.0.0.9' -and
        $version.Contains('Plugin Assembly 7.0.0.9') -and
        $version.Contains('Paketstand 7.0.0.9') -and
        $project.Contains('<Version>7.0.0.9</Version>') -and
        $project.Contains('<AssemblyVersion>7.0.0.9</AssemblyVersion>') -and
        $project.Contains('<FileVersion>7.0.0.9</FileVersion>') -and
        $project.Contains('<InformationalVersion>7.0.0.9</InformationalVersion>') -and
        $installer.Contains('$ProductVersion = ''7.0.0.9''') -and
        $installer.Contains('$PluginAssemblyVersion = ''7.0.0.9''') -and
        $releaseBuilder.Contains('$ProductVersion = ''7.0.0.9''') -and
        $releaseBuilder.Contains('$PluginAssemblyVersion = ''7.0.0.9''')
    ) 'Paket, Projekt, Assembly und beide Buildwege verwenden 7.0.0.9'

    Check 'Emby-Server-Metadatensprache wird für MDBList-Kanaleinträge übernommen' (
        $bridge.Contains('IServerConfigurationManager') -and
        $bridge.Contains('configuration.PreferredMetadataLanguage') -and
        $bridge.Contains('configuration.UICulture') -and
        $bridge.Contains('item.PreferredMetadataLanguage = language;') -and
        $bridge.Contains('_libraryManager.ItemAdding += OnItemAdding;') -and
        $bridge.Contains('_libraryManager.ItemUpdated += OnItemUpdated;')
    ) 'Neue und bestehende Kanaleinträge erhalten die globale bevorzugte Metadatensprache'

    Check 'Bestehende englische MDBList-Inhaltsangaben werden einmalig erneuert' (
        $bridge.Contains('item.Overview = null;') -and
        $bridge.Contains('item.DateLastRefreshed = default(DateTime);') -and
        $bridge.Contains('item.UpdateToRepository(ItemUpdateType.MetadataEdit, CancellationToken.None);') -and
        $bridge.Contains('smd-mdblist-language-refresh-v1') -and
        $bridge.Contains('File.Exists(markerPath)')
    ) 'Overview wird geleert, DateLastRefreshed zurückgesetzt und Embys normaler Metadatenlauf neu ausgelöst'

    Check 'Der Sprach-Bridge sind nur SMD-MDBList-Filme und MDBList-Serien zugeordnet' (
        $bridge.Contains('item.ChannelId == Guid.Empty') -and
        $bridge.Contains('item.ExternalId.StartsWith("mdblist-"') -and
        $bridge.Contains('SmdSeriesDiscovery') -and
        $bridge.Contains('smd-series-v2-sonarr-search-') -and
        $channel.Contains('providerIds["SmdMDBList"] = "1";')
    ) 'Andere Filmquellen bleiben unangetastet; Sonarr-Suchergebnisse behalten ihren separaten Pfad'

    Check 'Normale MDBList-Serienlisten importieren keine Beschreibungen mehr' (
        $seriesClient.Contains('/show/poster-only-v1/') -and
        $seriesClient.Contains('&append_to_response=poster') -and
        -not $seriesClient.Contains('&append_to_response=poster,description') -and
        $seriesClient.Contains('Overview = null,') -and
        $seriesClient.Contains('Serien-Overview=bewusst_ignoriert')
    ) 'Es werden nur Serienkennung und Poster übernommen; keine englische MDBList-Beschreibung'

    Check 'Gemischte MDBList-Listen importieren keine Film- oder Serienbeschreibungen mehr' (
        $mixedClient.Contains('/unified-array/poster-only-v2/') -and
        $mixedClient.Contains('&unified=true&append_to_response=poster') -and
        -not $mixedClient.Contains('&unified=true&append_to_response=poster,description') -and
        $mixedClient.Contains('Overview = null,') -and
        $mixedClient.Contains('Film-Overview=bewusst_ignoriert') -and
        $mixedClient.Contains('Serien-Overview=bewusst_ignoriert')
    ) 'Gemischte Listen liefern nur Medientyp, IDs, Rangfolge und Poster'

    Check 'Film- und Serien-Overview bleiben nur für MDBList leer' (
        $channel.Contains('Overview = isMDBListSource || string.IsNullOrWhiteSpace(movie.Overview) ? null : movie.Overview,') -and
        $channel.Contains('Overview = isMDBListSeriesItem || string.IsNullOrWhiteSpace(series.Overview) ? null : series.Overview,') -and
        $channel.Contains('if (hasMDBListFolderKey) providerIds["SmdMDBList"] = "1";')
    ) 'Nicht-MDBList-Filmquellen und Sonarr-Suchergebnisse behalten ihr bisheriges Verhalten'

    Check 'Channel- und Artwork-Kennungen bleiben unverändert' (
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
    ) 'Bestehender Copy-Item-Installations- und Rollbackweg bleibt unverändert'

    Check 'Changelog dokumentiert 7.0.0.9 und den offenen Serienlistenfehler' (
        $changelog.Contains('## 7.0.0.9 – Deutsche MDBList-Metadaten für Filme und Serien') -and
        $changelog.Contains('Test-SMD709.ps1') -and
        $changelog.Contains('fehlerhafte MDBList-Serienlistenfall') 
    ) 'Sprachkorrektur und separater offener Serienlistenpunkt sind dokumentiert'
}
catch {
    Check 'Prüfung ausführbar' $false $_.Exception.Message
}

Write-Host ("Ergebnis: {0} bestanden | {1} fehlgeschlagen" -f $Passed, $Failed)
if ($Failed -eq 0) {
    Write-Host 'Alle statischen SMD-7.0.0.9-Regressionstests bestanden.' -ForegroundColor Green
    Write-Host 'Dies ist kein .NET-Build und ersetzt keinen Windows-/Emby-/Client-Laufzeittest.' -ForegroundColor Yellow
    exit 0
}
Write-Host 'Die Quelltextprüfung hat Fehler gefunden. Nicht installieren, bevor diese behoben sind.' -ForegroundColor Red
exit 1
