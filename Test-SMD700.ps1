$ErrorActionPreference = 'Stop'
$Root = $PSScriptRoot
$Passed = 0
$Failed = 0
function Read-Source([string]$RelativePath) {
    $Path = Join-Path $Root $RelativePath
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { throw "Datei fehlt: $RelativePath" }
    return [System.IO.File]::ReadAllText($Path, [System.Text.Encoding]::UTF8)
}
function Check([string]$Name,[bool]$Ok,[string]$Detail) {
    if ($Ok) { $script:Passed++; Write-Host ("OK   {0} – {1}" -f $Name,$Detail) -ForegroundColor Green }
    else { $script:Failed++; Write-Host ("FEHLER {0} – {1}" -f $Name,$Detail) -ForegroundColor Red }
}
Write-Host 'Smart Media Discovery 7.0.0.1 – statische Paketprüfung (read-only)' -ForegroundColor Cyan
try {
    $ver=(Read-Source 'PACKAGE-VERSION.txt').Trim()
    $version=Read-Source 'VERSION.txt'
    $csproj=Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscovery.ChannelPoC.csproj'
    $build=Read-Source 'Build-And-Install.ps1'
    $store=Read-Source 'src\SmartMediaDiscovery.ChannelPoC\RadarrSearchResultStore.cs'
    $seriesClient=Read-Source 'src\SmartMediaDiscovery.ChannelPoC\MDBListSeriesClient.cs'
    $mixedClient=Read-Source 'src\SmartMediaDiscovery.ChannelPoC\MDBListMixedClient.cs'
    $urls=Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmdArtworkUrls.cs'
    $channel=Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscoveryChannel.cs'
    $help=Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmdHelpContent.cs'
    $docs=Read-Source 'Docs\09-Musik.md'
    Check 'Produkt-/Assemblyversion' ($ver -eq '7.0.0.1' -and $version.Contains('Plugin Assembly 7.0.0.1') -and $version.Contains('Channel-DataVersion 81') -and $version.Contains('Artwork-URL-Revision 610')) '7.0.0.1 / 7.0.0.1 / DataVersion 81 / Artwork 610'
    Check 'Projekt und Installer' ($csproj.Contains('<Version>7.0.0.1</Version>') -and $csproj.Contains('<AssemblyVersion>7.0.0.1</AssemblyVersion>') -and $build.Contains("`$ProductVersion = '7.0.0.1'") -and $build.Contains("`$PluginAssemblyVersion = '7.0.0.1'")) 'Projekt-, Assembly- und Installer-Version konsistent'
    $verifier=Read-Source 'Verify-Package.ps1'
    Check 'Paketverifier-Version' ($verifier.Contains("`$PackageVersion -ne '7.0.0.1'") -and $verifier.Contains('7\.0\.0\.1') -and $verifier.Contains('7.0.0.1 gesetzt')) 'Paketverifier prüft die aktuelle 7.0.0.1-Fassung'
    $uaFiles=@('TraktClient.cs','EmbyNotificationClient.cs','MDBListMixedClient.cs','MDBListClient.cs','MDBListSeriesClient.cs','WikidataClient.cs','RadarrClient.cs','LidarrClient.cs','SonarrClient.cs')
    $uaOk=$true
    foreach($f in $uaFiles){if(-not (Read-Source ('src\SmartMediaDiscovery.ChannelPoC\' + $f)).Contains('SmartMediaDiscovery/7')){$uaOk=$false}}
    Check 'User-Agent-Version' $uaOk 'Alle User-Agent-Kennungen verwenden Major-Version 7'
    Check 'Cache-Versionen' ($store.Contains('_dataVersion = 81') -and $urls.Contains('UrlRevision = "610"')) 'DataVersion 81 und URL-Revision 610'
    Check 'MDBList-Serienbeschreibungen' ($seriesClient.Contains('&append_to_response=poster,description') -and $seriesClient.Contains('[DataMember(Name="description")] public string Description { get; set; }') -and $seriesClient.Contains('string.IsNullOrWhiteSpace(raw.Description) ? raw.Overview : raw.Description') -and $seriesClient.Contains('poster-description-v2')) 'Serien-API fordert description an, mappt es auf Overview und behält overview als Rückfall'
    Check 'MDBList-gemischte Serienbeschreibungen' ($mixedClient.Contains('&unified=true&append_to_response=poster,description') -and $mixedClient.Contains('[DataMember(Name = "description")] public string Description { get; set; }') -and $mixedClient.Contains('string.IsNullOrWhiteSpace(raw.Description) ? raw.Overview : raw.Description') -and $mixedClient.Contains('poster-description-v3')) 'Gemischte Serien erhalten description; bestehender Movie-Overview-Pfad bleibt unverändert'
    Check 'Neue Emby-IDs' ($channel.Contains('AboutRootFolderId = "about-v4"') -and $channel.Contains('NotificationsRootFolderId = "notifications-root-v4"')) 'about-v4 und notifications-root-v4'
    Check 'Vorherige IDs bleiben routbar' ($channel.Contains('"about-v3"') -and $channel.Contains('"notifications-root-v3"')) 'v3-IDs als Legacy-Aliase'
    Check 'Lidarr-Hinweis bleibt erhalten' ($docs.Contains('Künstler-Suchergebnisse aus Lidarr werden in Emby mit dem Medientyp **„Video“** angezeigt.') -and $docs.Contains('Es handelt sich dabei trotzdem um Künstler-Treffer.')) 'Freigegebener kurzer Hilfetext'
    Check 'Musik-Hilfe-ID unverändert' ($help.Contains('smd-help-music-6-0-9-photo-v4')) 'Keine unnötige neue Hilfe-ID'
    $assets=Join-Path $Root 'src\SmartMediaDiscovery.ChannelPoC\Assets'
    $names=@('nav-filme.png','nav-serien.png','nav-filme-serien.png','nav-musik.png','nav-benachrichtigungen.png','nav-suche.png','nav-sonstige-listen.png','nav-mdblist.png','about-smd.png','smd-fallback-poster.png','smd-fallback-photo.png','help-settings.png','help-movies.png','help-series.png','help-music.png','help-mixed.png','help-global-search.png','help-notifications.png','help-technical.png','help-sources.png')
    $all=$true
    foreach($n in $names){$f=Join-Path $assets $n;if(-not(Test-Path -LiteralPath $f -PathType Leaf)-or(Get-Item -LiteralPath $f).Length -le 0){$all=$false}}
    Check '20 Artwork-Dateien vorhanden' $all 'Alle eingebetteten Assets vorhanden und nicht leer'
    $project=Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscovery.ChannelPoC.csproj'
    Check 'Neue Artworks eingebettet' ($project.Contains('Assets\nav-benachrichtigungen.png') -and $project.Contains('Assets\about-smd.png')) 'Beide Ressourcen weiter als EmbeddedResource eingebunden'
    $gw=Read-Source 'gateway\SMD.SearchGateway\appsettings.json'
    $opt=Read-Source 'gateway\SMD.SearchGateway\GatewayOptions.cs'
    Check 'Gateway unverändert' ($gw.Contains('"ClientHttpPort": 8096') -and $gw.Contains('"BackendHttpPort": 8097') -and $gw.Contains('"DebounceMilliseconds": 500') -and $gw.Contains('"MaximumSmdWaitMilliseconds": 15000') -and $opt.Contains('MaximumSmdWaitMilliseconds { get; set; } = 15000')) 'Ports, Debounce und Schutzgrenze unverändert'
    Check 'Endpoint-Test auf Revision 610' ((Read-Source 'Test-SMD700-Endpoint.ps1').Contains('?v=610')) 'Livetest nutzt v=610'
} catch { Check 'Prüfung ausführbar' $false $_.Exception.Message }
Write-Host "`nBestanden: $Passed | Fehlgeschlagen: $Failed"
if($Failed -eq 0){Write-Host 'Alle lokalen SMD-7.0.0.1-Quelltextprüfungen bestanden.' -ForegroundColor Green; Write-Host 'Dies ist kein .NET-Build und ersetzt keinen Windows-/Emby-/Clienttest.' -ForegroundColor Yellow; exit 0}
exit 1
