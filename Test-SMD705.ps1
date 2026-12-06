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

Write-Host 'Smart Media Discovery 7.0.0.5 – statische Quelltextprüfung' -ForegroundColor Cyan
Write-Host 'Read-only: Es werden keine Emby-Einstellungen, Ports oder Dateien geändert.' -ForegroundColor Gray

try {
    $packageVersion = (Read-Source 'PACKAGE-VERSION.txt').Trim()
    $version = Read-Source 'VERSION.txt'
    $project = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscovery.ChannelPoC.csproj'
    $installer = Read-Source 'Build-And-Install.ps1'
    $uninstaller = Read-Source 'Uninstall.ps1'
    $portSettings = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\GatewayPortSettings.cs'
    $processManager = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SearchGatewayProcessManager.cs'
    $artworkUrls = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\SmdArtworkUrls.cs'
    $notificationClient = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\EmbyNotificationClient.cs'
    $systemInfoProxy = Read-Source 'gateway\SMD.SearchGateway\SystemInfoResponseProxy.cs'
    $firewall = Read-Source 'tools\Configure-SmdGatewayFirewall.ps1'
    $configuration = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\PluginConfiguration.cs'
    $store = Read-Source 'src\SmartMediaDiscovery.ChannelPoC\RadarrSearchResultStore.cs'

    Check 'Paket- und Assemblyversion' (
        $packageVersion -eq '7.0.0.5' -and
        $version.Contains('Plugin Assembly 7.0.0.5') -and
        $project.Contains('<Version>7.0.0.5</Version>') -and
        $project.Contains('<AssemblyVersion>7.0.0.5</AssemblyVersion>') -and
        $project.Contains('<FileVersion>7.0.0.5</FileVersion>') -and
        $project.Contains('<InformationalVersion>7.0.0.5</InformationalVersion>') -and
        $installer.Contains("`$ProductVersion = '7.0.0.5'") -and
        $installer.Contains("`$PluginAssemblyVersion = '7.0.0.5'")
    ) '7.0.0.5 ist in Paket, Projekt, Assembly und Installer konsistent'

    Check 'Cache- und Artwork-Versionen unverändert' (
        $version.Contains('Channel-DataVersion 81') -and
        $version.Contains('Artwork-URL-Revision 610') -and
        $store.Contains('_dataVersion = 81') -and
        $artworkUrls.Contains('UrlRevision = "610"')
    ) 'Channel-DataVersion 81, Artwork-Revision 610'

    Check 'Zentrale Portdatei' (
        $portSettings.Contains('gateway-ports.json') -and
        $portSettings.Contains('ReadPort(json, "ClientPort")') -and
        $portSettings.Contains('ReadPort(json, "BackendPort")') -and
        $portSettings.Contains('ValidatePair(clientPort, backendPort)') -and
        $portSettings.Contains('clientPort == backendPort')
    ) 'Client- und Backend-Port werden zentral geladen und validiert'

    Check 'Gateway-Prozess nutzt dynamische Ports' (
        $processManager.Contains('GatewayPortSettings.Initialize') -and
        $processManager.Contains('GatewayPortSettings.ClientPort') -and
        $processManager.Contains('GatewayPortSettings.BackendPort') -and
        $processManager.Contains('--Urls=http://*:') -and
        $processManager.Contains('--ReverseProxy:Clusters:emby:Destinations:emby-local:Address=http://127.0.0.1:')
    ) 'Listener und Reverse-Proxy-Ziel kommen aus der Portdatei'

    Check 'Alle Backend-Aufrufer nutzen dynamischen Port' (
        $artworkUrls.Contains('GatewayPortSettings.BackendPort') -and
        $notificationClient.Contains('GatewayPortSettings.BackendPort') -and
        -not $notificationClient.Contains('configuration.SearchGatewayBackendPort > 0')
    ) 'Artwork-URLs und Emby-Clientbenachrichtigungen verwenden denselben Backend-Port'

    Check 'Emby-SystemInfo bleibt portdynamisch' (
        $systemInfoProxy.Contains('ClientHttpPort') -and
        $systemInfoProxy.Contains('BackendHttpPort') -and
        $systemInfoProxy.Contains('_clientPort') -and
        $systemInfoProxy.Contains('_backendPort')
    ) 'An Emby-Clients werden die Gateway-Adressen statt des internen Ports zurückgegeben'

    Check 'Installer ermittelt den bestehenden Emby-Port' (
        $installer.Contains('function Get-GatewayPortPlan') -and
        $installer.Contains('function Get-AvailableBackendPort') -and
        $installer.Contains("-Name 'HttpServerPortNumber'") -and
        $installer.Contains('$clientPort = $currentPort')
    ) 'Bei einer Neuinstallation wird Embys bisheriger lokaler HTTP-Port zum Gateway-Client-Port'

    Check 'Installer erhält vorhandene Portzuordnung' (
        $installer.Contains('GatewayClientPort') -and
        $installer.Contains('TargetHttpServerPortNumber') -and
        $installer.Contains('Get-GatewayPortPlan -SystemPath')
    ) 'Bei Updates wird das vorhandene Portpaar aus PortMigration.json übernommen'

    Check 'Backend-Portauswahl und Portdatei' (
        $installer.Contains('Get-AvailableBackendPort') -and
        $installer.Contains('ReservedPorts') -and
        $installer.Contains('HttpsPortNumber') -and
        $installer.Contains('Save-GatewayPortSettings') -and
        $installer.Contains('ClientPort = $ClientPort') -and
        $installer.Contains('BackendPort = $BackendPort')
    ) 'Ein freier interner Port wird bestimmt; Embys konfigurierte HTTP- und lokale HTTPS-Ports werden ausgespart'

    Check 'PublicPort wird nicht verändert' (
        $installer.Contains("-Name 'PublicPort'") -and
        -not ($installer -match 'Set-XmlElementValue[^\r\n]*PublicPort')
    ) 'PublicPort wird höchstens gelesen; die Migration schreibt ihn nicht um'

    Check 'Firewall folgt den ermittelten Ports' (
        $installer.Contains('-ClientPort $GatewayPort -BackendPort $GatewayBackendPort') -and
        $firewall.Contains('[int]$ClientPort = 8096') -and
        $firewall.Contains('[int]$BackendPort = 8097') -and
        $firewall.Contains('$allowName = ''SMDSearchGateway'' + $ClientPort') -and
        $firewall.Contains('$blockName = ''SMDSearchGatewayBackend'' + $BackendPort')
    ) 'Dynamische Client-/Backend-Ports werden an den Firewall-Helfer übergeben'

    Check 'Deinstallation verwendet dynamische Portwerte' (
        $uninstaller.Contains('gateway-ports.json') -and
        $uninstaller.Contains('GatewayClientPort') -and
        $uninstaller.Contains('TargetHttpServerPortNumber') -and
        ($uninstaller.Contains(' -ClientPort ') -and $uninstaller.Contains(' -BackendPort ') -and $uninstaller.Contains(' -Remove'))
    ) 'Rollback des Emby-HTTP-Ports und Firewall-Cleanup verwenden gespeicherte Werte'

    Check 'Radarr, Sonarr und Lidarr bleiben eigenständig konfigurierbar' (
        $configuration.Contains('http://127.0.0.1:7878') -and
        $configuration.Contains('http://127.0.0.1:8989') -and
        $configuration.Contains('http://127.0.0.1:8686')
    ) 'Die bisherigen Service-URLs bleiben separate SMD-Einstellungen'

    Check 'Bestehende SMD-Funktionsversionen bleiben erhalten' (
        $version.Contains('Metadatenmarker v48') -and
        $version.Contains('ImageEnhancer-Cachekennung v20') -and
        $version.Contains('Channel-DataVersion 81') -and
        $version.Contains('Artwork-URL-Revision 610')
    ) 'Keine Cache-/Artwork-Reset-Runde oder neue Designrevision'

    $setupMain = Read-Source 'setup\SMD.Setup\MainForm.cs'
    $setupBuilder = Read-Source 'Build-Setup.ps1'
    Check 'Setup-EXE wird im Hauptverzeichnis abgelegt' (
        $setupBuilder.Contains('$SetupOutputExe = Join-Path $Root ''SMD-Setup.exe''') -and
        $setupBuilder.Contains('Copy-Item -LiteralPath $SetupPublishExe -Destination $SetupOutputExe') -and
        -not $setupBuilder.Contains('Copy-Item -LiteralPath $SetupPublishExe -Destination (Join-Path $ReleaseDir ''SMD-Setup.exe'')')
    ) 'Build-Setup legt nur eine fertige Setup-EXE direkt im Projekt-Hauptverzeichnis ab'
    Check 'Setup findet das Package im Release-Unterordner' (
        $setupMain.Contains('ResolvePackagePath') -and
        $setupMain.Contains('Path.Combine(setupDirectory, "Release", "SMD-Package.zip")')
    ) 'Die EXE im Hauptverzeichnis findet SMD-Package.zip in Release; eine nebeneinander verteilte ZIP wird bevorzugt'

    $setupEngine = Read-Source 'setup\SMD.Setup\InstallerEngine.cs'
    Check 'Skia-Abhängigkeiten werden nur bei Hash-Abweichung ersetzt' (
        $setupEngine.Contains('ShouldReplaceSharedDependency') -and
        $setupEngine.Contains('byte-identisch') -and
        $setupEngine.Contains('replaceManagedSkia') -and
        $setupEngine.Contains('replaceNativeSkia')
    ) 'Gleich gebliebene SkiaSharp-2.88.9-Dateien werden bei Updates nicht angefasst'
    Check 'Dateisperren werden vor dem ersten Backup erkannt' (
        $setupEngine.IndexOf('ShouldReplaceSharedDependency') -lt $setupEngine.IndexOf('BackupFileIfPresent') -and
        $setupEngine.Contains('EnsureFileCanBeReplaced') -and
        $setupEngine.Contains('Es wurden noch keine Installationsdateien geändert')
    ) 'Ein gesperrtes, abweichendes DLL-Ziel stoppt das Update vor jeder Installationsänderung'
    Check 'DLL-Austausch ist atomar' (
        $setupEngine.Contains('CopyFileAtomically') -and
        $setupEngine.Contains('File.Replace(temporaryPath, destination')
    ) 'Die fertige Stagedatei wird atomar an die Zielposition gesetzt'
    Check 'Rollback-Mutationsflags werden nach dem Austausch gesetzt' (
        $setupEngine.IndexOf('pluginMutationStarted = true;') -gt $setupEngine.IndexOf('CopyFileFromStage(stageRoot, "payload/plugin/" + PluginFileName') -and
        $setupEngine.IndexOf('nativeSkiaMutationStarted = true;') -gt $setupEngine.IndexOf('CopyFileFromStage(stageRoot, "payload/native/x64/" + NativeSkiaFileName')
    ) 'Nicht ausgeführte oder fehlgeschlagene Kopien werden nicht als geänderte Dateien zurückgerollt'

    $assetFolder = Join-Path $Root 'src\SmartMediaDiscovery.ChannelPoC\Assets'
    $assetNames = @(
        'nav-filme.png','nav-serien.png','nav-filme-serien.png','nav-musik.png',
        'nav-benachrichtigungen.png','nav-suche.png','nav-sonstige-listen.png','nav-mdblist.png',
        'smd-fallback-poster.png','smd-fallback-photo.png','about-smd.png',
        'help-settings.png','help-movies.png','help-series.png','help-music.png',
        'help-mixed.png','help-global-search.png','help-notifications.png','help-technical.png','help-sources.png'
    )
    $assetsOk = $true
    foreach ($asset in $assetNames) {
        $assetPath = Join-Path $assetFolder $asset
        if (-not (Test-Path -LiteralPath $assetPath -PathType Leaf) -or (Get-Item -LiteralPath $assetPath).Length -le 0) {
            $assetsOk = $false
        }
    }
    Check '20 freigegebene PNG-Artworks' $assetsOk 'Alle 20 bisherigen PNG-Ressourcen sind vorhanden'
}
catch {
    Check 'Prüfung ausführbar' $false $_.Exception.Message
}

Write-Host "`nErgebnis: $Passed bestanden | $Failed fehlgeschlagen"
if ($Failed -eq 0) {
    Write-Host 'Alle statischen SMD-7.0.0.5-Quelltextprüfungen bestanden.' -ForegroundColor Green
    Write-Host 'Dies ist kein .NET-Build und ersetzt keinen Windows-/Emby-/Client-Laufzeittest.' -ForegroundColor Yellow
    exit 0
}
Write-Host 'Die Quelltextprüfung hat Fehler gefunden. Nicht installieren, bevor diese behoben sind.' -ForegroundColor Red
exit 1
