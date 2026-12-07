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

Write-Host 'Smart Media Discovery 7.0.0.6 – MDBList-Beschreibungsprüfung' -ForegroundColor Cyan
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
        $packageVersion -eq '7.0.0.6' -and
        $version.Contains('Plugin Assembly 7.0.0.6') -and
        $version.Contains('Paketstand 7.0.0.6') -and
        $project.Contains('<Version>7.0.0.6</Version>') -and
        $project.Contains('<AssemblyVersion>7.0.0.6</AssemblyVersion>') -and
        $project.Contains('<FileVersion>7.0.0.6</FileVersion>') -and
        $project.Contains('<InformationalVersion>7.0.0.6</InformationalVersion>') -and
        $installer.Contains('$ProductVersion = ''7.0.0.6''') -and
        $installer.Contains('$PluginAssemblyVersion = ''7.0.0.6''') -and
        $releaseBuilder.Contains('$ProductVersion = ''7.0.0.6''') -and
        $releaseBuilder.Contains('$PluginAssemblyVersion = ''7.0.0.6''')
    ) 'Paket, Projekt, Assembly und beide Buildwege verwenden 7.0.0.6'

    Check 'Normale MDBList-Filmlisten übernehmen die Beschreibung' (
        $movieClient.Contains('/movie/poster-description-v3/') -and
        $movieClient.Contains('&append_to_response=poster,description') -and
        $movieClient.Contains('Overview = string.IsNullOrWhiteSpace(raw.Description) ? raw.Overview : raw.Description') -and
        $movieClient.Contains('[DataMember(Name = "description")] public string Description { get; set; }') -and
        $movieClient.Contains('[DataMember(Name = "overview")] public string Overview { get; set; }')
    ) 'description wird angefordert, deserialisiert und mit overview-Fallback übernommen'

    Check 'Gemischte MDBList-Filmlisten übernehmen die Beschreibung' (
        $mixedClient.Contains('/unified-array/poster-description-v4/') -and
        $mixedClient.Contains('&unified=true&append_to_response=poster,description') -and
        $mixedClient.Contains('Overview = string.IsNullOrWhiteSpace(raw.Description) ? raw.Overview : raw.Description') -and
        $mixedClient.Contains('Filmbeschreibungen=') -and
        $mixedClient.Contains('Serienbeschreibungen=')
    ) 'Der Filmzweig verwirft description nicht mehr; Serienpfad bleibt diagnostiziert'

    Check 'Emby-Log zeigt Film-Beschreibungszahlen' (
        $channel.Contains('AppendToResponse=poster,description') -and
        $channel.Contains('Beschreibungen={4}') -and
        $channel.Contains('pageMovies.Count(movie => !string.IsNullOrWhiteSpace(movie.Overview))')
    ) 'Der normale MDBList-Seitenlog weist übernommene Beschreibungen aus'

    Check 'Unbeteiligte Cache-/Artwork-Kennungen bleiben erhalten' (
        $version.Contains('Channel-DataVersion 81') -and
        $version.Contains('Artwork-URL-Revision 610') -and
        $version.Contains('Metadatenmarker v48') -and
        $version.Contains('ImageEnhancer-Cachekennung v20')
    ) 'Es wird kein unnötiger globaler Emby-/Artwork-Cache-Reset ausgelöst'

    $installerSource = Read-Source 'Build-And-Install.ps1'
    Check 'PowerShell-5.1-kompatibler Datei-Austausch' (
        $installerSource.Contains('Copy-Item -LiteralPath $StagedPlugin -Destination $TargetDll -Force -ErrorAction Stop') -and
        $installerSource.Contains('Copy-Item -LiteralPath $StagedManaged -Destination $ManagedTarget -Force -ErrorAction Stop') -and
        $installerSource.Contains('Copy-Item -LiteralPath $StagedNative -Destination $NativeTarget -Force -ErrorAction Stop') -and
        $installerSource.Contains('Copy-Item -LiteralPath $Backup -Destination $Target -Force -ErrorAction Stop') -and
        -not $installerSource.Contains('[System.IO.File]::Replace(')
    ) 'Gesicherte Dateien werden wie in den früheren Installern per Copy-Item -Force installiert und zurückkopiert'

    Check 'Changelog dokumentiert die Korrektur' (
        $changelog.Contains('## 7.0.0.6 – MDBList-Filmbeschreibungen beim ersten Laden') -and
        $changelog.Contains('Test-SMD706.ps1')
    ) 'Fehlerursache, Cachekennungen und Zielsystemtests sind dokumentiert'
}
catch {
    Check 'Prüfung ausführbar' $false $_.Exception.Message
}

Write-Host ("Ergebnis: {0} bestanden | {1} fehlgeschlagen" -f $Passed, $Failed)
if ($Failed -eq 0) {
    Write-Host 'Alle statischen SMD-7.0.0.6-MDBList-Prüfungen bestanden.' -ForegroundColor Green
    Write-Host 'Dies ist kein .NET-Build und ersetzt keinen Windows-/Emby-/Client-Laufzeittest.' -ForegroundColor Yellow
    exit 0
}
Write-Host 'Die Quelltextprüfung hat Fehler gefunden. Nicht installieren, bevor diese behoben sind.' -ForegroundColor Red
exit 1
