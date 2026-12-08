$ErrorActionPreference = 'Stop'
$Root = $PSScriptRoot
$RequiredFiles = @(
    'README.md',
    'CHANGELOG.md',
    'PACKAGE-MANIFEST.md',
    'PACKAGE-VERSION.txt',
    'VERSION.txt',
    'VALIDATION.txt',
    'LOCAL-STATIC-VALIDATION.txt',
    'TESTSTATUS.md',
    'REGRESSION-TESTS.md',
    'Build-And-Install.ps1',
    'Uninstall.ps1',
    'Build-ReleasePackage.ps1',
    'Build-Setup.ps1',
    'INSTALLATIONSANLEITUNG.md',
    'LICENSE.md',
    'THIRD-PARTY-NOTICES.md',
    'SETUP-ARCHITEKTUR.md',
    'scripts\Copy-ReleaseLegalFiles.ps1',
    'setup\SMD.Setup\SMD.Setup.csproj',
    'setup\SMD.Setup\Program.cs',
    'setup\SMD.Setup\MainForm.cs',
    'setup\SMD.Setup\SetupInfoForm.cs',
    'setup\SMD.Setup\FirewallConsentForm.cs',
    'setup\SMD.Setup\UninstallOptionsForm.cs',
    'setup\SMD.Setup\InstallerEngine.cs',
    'setup\SMD.Setup\InstallerModels.cs',
    'setup\SMD.Setup\FirewallManager.cs',
    'setup\SMD.Setup\PackageManifest.cs',
    'setup\SMD.Setup\PackageValidator.cs',
    'setup\SMD.Setup\app.manifest',
    'setup\SMD.Setup\README.md',
    'Verify-Package.ps1',
    'Test-SMD710.ps1',
    'Test-SMD705.ps1',
    'Test-SMDSetup.ps1',
    'Test-SMD705-Endpoint.ps1',
    'Test-SMD700.ps1',
    'Test-SMD700-Endpoint.ps1',
    'Test-SMD609.ps1',
    'Test-SMD609-Endpoint.ps1',
    'Test-SMD608.ps1',
    'Test-SMD608-Endpoint.ps1',
    'Test-SMD607.ps1',
    'Test-SMD607-Endpoint.ps1',
    'Test-SMD606.ps1',
    'Test-SMD606-Endpoint.ps1',
    'Test-SMD605.ps1',
    'Test-SMD605-Endpoint.ps1',
    'Test-SMD604.ps1',
    'ARTWORK-DIAGNOSTICS-6.0.4.md',
    'DIRECT-ARTWORK-6.0.5.md',
    'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscovery.ChannelPoC.csproj',
    'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscoveryChannel.cs',
    'src\SmartMediaDiscovery.ChannelPoC\SmdArtworkService.cs',
    'src\SmartMediaDiscovery.ChannelPoC\SmdArtworkUrls.cs',
    'src\SmartMediaDiscovery.ChannelPoC\GatewayPortSettings.cs',
    'src\SmartMediaDiscovery.ChannelPoC\SearchGatewayProcessManager.cs',
    'src\SmartMediaDiscovery.ChannelPoC\EmbyNotificationClient.cs',
    'src\SmartMediaDiscovery.ChannelPoC\MDBListSeriesClient.cs',
    'src\SmartMediaDiscovery.ChannelPoC\MDBListMixedClient.cs',
    'src\SmartMediaDiscovery.ChannelPoC\MDBListFolderImageProvider.cs',
    'src\SmartMediaDiscovery.ChannelPoC\MovieStatusImageEnhancer.cs',
    'src\SmartMediaDiscovery.ChannelPoC\VisualPipelineProbe.cs',
    'src\SmartMediaDiscovery.ChannelPoC\SmdHelpContent.cs',
    'src\SmartMediaDiscovery.ChannelPoC\RadarrSearchResultStore.cs',
    'src\SmartMediaDiscovery.ChannelPoC\LidarrClient.cs',
    'src\SmartMediaDiscovery.ChannelPoC\LidarrNotificationMonitor.cs',
    'gateway\SMD.SearchGateway\SMD.SearchGateway.csproj',
    'gateway\SMD.SearchGateway\Program.cs',
    'gateway\SMD.SearchGateway\SearchInterceptor.cs',
    'gateway\SMD.SearchGateway\SystemInfoResponseProxy.cs',
    'gateway\SMD.SearchGateway\GatewayOptions.cs',
    'gateway\SMD.SearchGateway\appsettings.json',
    'Docs\01-Einstellungen.md',
    'Docs\02-Filme.md',
    'Docs\03-Serien.md',
    'Docs\04-Globale-Suche.md',
    'Docs\05-Benachrichtigungen.md',
    'Docs\06-Technische-Hinweise.md',
    'Docs\07-Datenquellen.md',
    'Docs\08-Filme-Serien.md',
    'Docs\09-Musik.md',
    'Docs\10-Setup-und-Sicherheit.md',
    'src\SmartMediaDiscovery.ChannelPoC\Assets\nav-filme.png',
    'src\SmartMediaDiscovery.ChannelPoC\Assets\nav-serien.png',
    'src\SmartMediaDiscovery.ChannelPoC\Assets\nav-filme-serien.png',
    'src\SmartMediaDiscovery.ChannelPoC\Assets\nav-musik.png',
    'src\SmartMediaDiscovery.ChannelPoC\Assets\nav-benachrichtigungen.png',
    'src\SmartMediaDiscovery.ChannelPoC\Assets\nav-suche.png',
    'src\SmartMediaDiscovery.ChannelPoC\Assets\nav-sonstige-listen.png',
    'src\SmartMediaDiscovery.ChannelPoC\Assets\nav-mdblist.png',
    'src\SmartMediaDiscovery.ChannelPoC\Assets\smd-fallback-poster.png',
    'src\SmartMediaDiscovery.ChannelPoC\Assets\smd-fallback-photo.png',
    'src\SmartMediaDiscovery.ChannelPoC\Assets\about-smd.png',
    'src\SmartMediaDiscovery.ChannelPoC\Assets\help-settings.png',
    'src\SmartMediaDiscovery.ChannelPoC\Assets\help-movies.png',
    'src\SmartMediaDiscovery.ChannelPoC\Assets\help-series.png',
    'src\SmartMediaDiscovery.ChannelPoC\Assets\help-music.png',
    'src\SmartMediaDiscovery.ChannelPoC\Assets\help-mixed.png',
    'src\SmartMediaDiscovery.ChannelPoC\Assets\help-global-search.png',
    'src\SmartMediaDiscovery.ChannelPoC\Assets\help-notifications.png',
    'src\SmartMediaDiscovery.ChannelPoC\Assets\help-technical.png',
    'src\SmartMediaDiscovery.ChannelPoC\Assets\help-sources.png'
)
$Missing = @()
foreach ($RelativePath in $RequiredFiles) {
    $FullPath = Join-Path $Root $RelativePath
    if (-not (Test-Path -LiteralPath $FullPath -PathType Leaf)) {
        $Missing += $RelativePath
        Write-Host "FEHLT: $RelativePath" -ForegroundColor Red
        continue
    }
    $Item = Get-Item -LiteralPath $FullPath
    if ($Item.Length -le 0) {
        $Missing += $RelativePath
        Write-Host "LEER:  $RelativePath" -ForegroundColor Red
        continue
    }
    Write-Host ("OK:    {0} ({1} Bytes)" -f $RelativePath, $Item.Length) -ForegroundColor Green
}
if ($Missing.Count -gt 0) {
    Write-Host ''
    Write-Host 'Paketprüfung fehlgeschlagen. Bitte das vollständige ZIP erneut entpacken.' -ForegroundColor Red
    exit 1
}

# Check that the obsolete static MDBList root/list assets were removed from the shipped source.
$AssetsFolder = Join-Path $Root 'src\SmartMediaDiscovery.ChannelPoC\Assets'
foreach ($ObsoleteAsset in @('mdblist-root.png', 'mdblist-list.png')) {
    if (Test-Path -LiteralPath (Join-Path $AssetsFolder $ObsoleteAsset)) {
        throw "Veraltete MDBList-Artwork-Datei ist noch im Paket: $ObsoleteAsset"
    }
}
Write-Host 'OK:    Alte mdblist-root/list-PNGs sind nicht mehr im Asset-Verzeichnis enthalten.' -ForegroundColor Green

$PowerShellScripts = Get-ChildItem -LiteralPath $Root -Filter '*.ps1' -Recurse -File
$EncodingProblems = @()
foreach ($ScriptFile in $PowerShellScripts) {
    $Bytes = [System.IO.File]::ReadAllBytes($ScriptFile.FullName)
    $HasUtf8Bom = ($Bytes.Length -ge 3 -and $Bytes[0] -eq 0xEF -and $Bytes[1] -eq 0xBB -and $Bytes[2] -eq 0xBF)
    if (-not $HasUtf8Bom) {
        $EncodingProblems += ($ScriptFile.FullName.Substring($Root.Length + 1) + ' (UTF-8-BOM fehlt)')
        continue
    }
    for ($Index = 3; $Index -lt $Bytes.Length; $Index++) {
        if ($Bytes[$Index] -eq 0x0A -and $Bytes[$Index - 1] -ne 0x0D) {
            $EncodingProblems += ($ScriptFile.FullName.Substring($Root.Length + 1) + ' (LF ohne CR)')
            break
        }
    }
}
if ($EncodingProblems.Count -gt 0) {
    Write-Host ''
    Write-Host 'PowerShell-Dateien sind nicht Windows-PowerShell-5.1-kompatibel kodiert:' -ForegroundColor Red
    foreach ($Problem in $EncodingProblems) { Write-Host ('FEHLER: ' + $Problem) -ForegroundColor Red }
    exit 1
}
Write-Host ('OK:    Alle ' + $PowerShellScripts.Count + ' PowerShell-Dateien sind UTF-8 mit BOM und CRLF.') -ForegroundColor Green

$GatewayProject = Join-Path $Root 'gateway\SMD.SearchGateway\SMD.SearchGateway.csproj'
$ProjectText = Get-Content -LiteralPath $GatewayProject -Raw
if ($ProjectText -notmatch '<TargetFramework>net10\.0</TargetFramework>') {
    throw 'Die Gateway-Projektdatei enthält nicht das erwartete Ziel-Framework net10.0.'
}
Write-Host 'OK:    Gateway-Ziel-Framework net10.0.' -ForegroundColor Green

$SetupProjectText = Get-Content -LiteralPath (Join-Path $Root 'setup\SMD.Setup\SMD.Setup.csproj') -Raw
$PackageValidatorText = Get-Content -LiteralPath (Join-Path $Root 'setup\SMD.Setup\PackageValidator.cs') -Raw
$PackageManifestModelText = Get-Content -LiteralPath (Join-Path $Root 'setup\SMD.Setup\PackageManifest.cs') -Raw
$InstallerEngineText = Get-Content -LiteralPath (Join-Path $Root 'setup\SMD.Setup\InstallerEngine.cs') -Raw
$FirewallManagerText = Get-Content -LiteralPath (Join-Path $Root 'setup\SMD.Setup\FirewallManager.cs') -Raw
$MainFormText = Get-Content -LiteralPath (Join-Path $Root 'setup\SMD.Setup\MainForm.cs') -Raw
$SetupInfoFormText = Get-Content -LiteralPath (Join-Path $Root 'setup\SMD.Setup\SetupInfoForm.cs') -Raw
$ReleaseBuilderText = Get-Content -LiteralPath (Join-Path $Root 'Build-ReleasePackage.ps1') -Raw
$SetupBuilderText = Get-Content -LiteralPath (Join-Path $Root 'Build-Setup.ps1') -Raw
if ($SetupProjectText -notmatch '<TargetFramework>net10.0-windows</TargetFramework>' -or
    $SetupProjectText -notmatch '<UseWindowsForms>true</UseWindowsForms>' -or
    $SetupProjectText -notmatch '<SelfContained>true</SelfContained>' -or
    $SetupProjectText -notmatch '<RuntimeIdentifier>win-x64</RuntimeIdentifier>' -or
    $SetupProjectText -notmatch '<PublishSingleFile>true</PublishSingleFile>' -or
    $PackageValidatorText -notmatch 'SHA256.HashData' -or
    $PackageValidatorText -notmatch 'manifest.json' -or
    $InstallerEngineText -notmatch 'SetupAction.Install' -or
    $InstallerEngineText -notmatch 'SetupAction.Update' -or
    $InstallerEngineText -notmatch 'SetupAction.Repair' -or
    $InstallerEngineText -notmatch 'SetupAction.Uninstall' -or
    $FirewallManagerText -notmatch 'HNetCfg.FwPolicy2' -or
    $MainFormText -notmatch 'RunActionAsync' -or
    $ReleaseBuilderText -notmatch 'SMD-Package.zip' -or
    $ReleaseBuilderText -notmatch 'Copy-SmdReleaseLegalFiles' -or
    $SetupBuilderText -notmatch 'SMD-Setup.exe' -or
    $SetupBuilderText -notmatch 'Copy-SmdReleaseLegalFiles') {
    throw 'Das eigenständige SMD-Setup, seine vier Wartungsaktionen oder das austauschbare Release-Paket sind nicht vollständig vorbereitet.'
}
Write-Host 'OK:    Eigenständiges Setup, gemeinsame Installationsengine, vier Aktionen, SHA-256-Paketprüfung und Release-Rechtstexte vorbereitet.' -ForegroundColor Green

$PackageVersion = ([string](Get-Content -LiteralPath (Join-Path $Root 'PACKAGE-VERSION.txt') -Raw)).Trim()
$ProjectVersionText = Get-Content -LiteralPath (Join-Path $Root 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscovery.ChannelPoC.csproj') -Raw
$BuildVersionText = Get-Content -LiteralPath (Join-Path $Root 'Build-And-Install.ps1') -Raw
if ($PackageVersion -ne '7.0.0.10' -or
    $ProjectVersionText -notmatch '<Version>7\.0\.0\.10</Version>' -or
    $ProjectVersionText -notmatch '<AssemblyVersion>7\.0\.0\.10</AssemblyVersion>' -or
    $ProjectVersionText -notmatch '<FileVersion>7\.0\.0\.10</FileVersion>' -or
    $ProjectVersionText -notmatch '<InformationalVersion>7\.0\.0\.10</InformationalVersion>' -or
    $BuildVersionText -notmatch '\$ProductVersion = ''7\.0\.0\.10''' -or
    $BuildVersionText -notmatch '\$PluginAssemblyVersion = ''7\.0\.0\.10''' -or
    $BuildVersionText -notmatch 'SMD-7\.0\.0\.10-') {
    throw 'Paketversion, Plugin-Assembly und Buildskript sind nicht konsistent auf 7.0.0.10 gesetzt.'
}
$VersionFileText = Get-Content -LiteralPath (Join-Path $Root 'VERSION.txt') -Raw
$ArtworkUrlText = Get-Content -LiteralPath (Join-Path $Root 'src\SmartMediaDiscovery.ChannelPoC\SmdArtworkUrls.cs') -Raw
$CacheStoreText = Get-Content -LiteralPath (Join-Path $Root 'src\SmartMediaDiscovery.ChannelPoC\RadarrSearchResultStore.cs') -Raw
if ($VersionFileText -notmatch 'Plugin Assembly 7\.0\.0\.10' -or $VersionFileText -notmatch 'Channel-DataVersion 81' -or $VersionFileText -notmatch 'Artwork-URL-Revision 610' -or $ArtworkUrlText -notmatch 'UrlRevision = "610"' -or $CacheStoreText -notmatch '_dataVersion = 81') {
    throw 'VERSION.txt, Channel-DataVersion oder Artwork-URL-Revision passen nicht zu 7.0.0.10.'
}
Write-Host 'OK:    Paket-, Plugin-Assembly-, Buildskript- und Cache-Version 7.0.0.10 sind konsistent.' -ForegroundColor Green
$CurrentTestText = Get-Content -LiteralPath (Join-Path $Root 'Test-SMD710.ps1') -Raw
$CurrentEndpointText = Get-Content -LiteralPath (Join-Path $Root 'Test-SMD705-Endpoint.ps1') -Raw
$TechDocText = Get-Content -LiteralPath (Join-Path $Root 'Docs\06-Technische-Hinweise.md') -Raw
$TestStatusText = Get-Content -LiteralPath (Join-Path $Root 'TESTSTATUS.md') -Raw
if ($CurrentTestText -notmatch '7\.0\.0\.10' -or $CurrentEndpointText -notmatch '\?v=610' -or $CurrentEndpointText -notmatch 'gateway-ports\.json' -or $TechDocText -notmatch 'Test-SMD710\.ps1' -or $TechDocText -notmatch '7\.0\.0\.10' -or $TestStatusText -notmatch '7\.0\.0\.10') {
    throw 'Aktuelle Testskripte oder technische Dokumentation enthalten inkonsistente Versionsangaben.'
}
Write-Host 'OK:    Testskripte und technische Dokumentation verweisen auf 7.0.0.10.' -ForegroundColor Green

$LicenseText = Get-Content -LiteralPath (Join-Path $Root 'LICENSE.md') -Raw
$NoticesText = Get-Content -LiteralPath (Join-Path $Root 'THIRD-PARTY-NOTICES.md') -Raw
$ConsentText = Get-Content -LiteralPath (Join-Path $Root 'setup\SMD.Setup\FirewallConsentForm.cs') -Raw
$UninstallText = Get-Content -LiteralPath (Join-Path $Root 'setup\SMD.Setup\UninstallOptionsForm.cs') -Raw
if ($LicenseText -notmatch 'nicht-kommerziell' -or $LicenseText -notmatch 'Verkauf' -or $LicenseText -notmatch 'kostenlos') { throw 'SMD-Lizenzbedingungen sind nicht vollständig beschrieben.' }
if ($NoticesText -notmatch 'SkiaSharp 2.88.9' -or $NoticesText -notmatch 'Yarp.ReverseProxy 2.3.0' -or $NoticesText -notmatch 'System.Memory 4.6.3' -or $NoticesText -notmatch 'BSD 3-Clause') { throw 'Drittanbieter-Hinweise sind unvollständig.' }
if ($SetupProjectText -notmatch '<Version>0\.4\.1</Version>' -or $MainFormText -notmatch 'SETUP 0\.4\.1') { throw 'Setup-interne Version muss 0.4.1 sein.' }
if ($MainFormText -notmatch 'SMD-PAKET 7\.0\.0\.10' -or $InstallerEngineText -notmatch 'ProductVersion = "7\.0\.0\.10"') { throw 'Setup-Anzeige und Deinstallations-Fallback müssen auf SMD-Paket 7.0.0.10 stehen.' }
if ($PackageValidatorText -notmatch 'RequiredRootFiles' -or $PackageValidatorText -notmatch 'ThirdPartyNotices/dotnet/LICENSE.txt' -or $PackageValidatorText -notmatch 'ThirdPartyNotices/dotnet/ThirdPartyNotices.txt') { throw 'Paketprüfung verlangt die Lizenz- und .NET-Hinweise im SMD-Paket nicht.' }
if ($InstallerEngineText -notmatch 'ShouldReplaceSharedDependency' -or $InstallerEngineText -notmatch 'EnsureFileCanBeReplaced' -or $InstallerEngineText -notmatch 'CopyFileAtomically' -or $InstallerEngineText -notmatch 'File.Replace\(temporaryPath, destination' -or $InstallerEngineText -notmatch 'nativeSkiaMutationStarted = true;') { throw 'Update-/Rollback-Schutz für gesperrte Skia-DLLs fehlt.' }
if ($PackageManifestModelText -notmatch 'PackageManifest\? Manifest = null' -or $PackageValidatorText -notmatch 'manifest\);' -or $InstallerEngineText -notmatch 'validation\.Manifest') { throw 'PackageValidationResult muss das validierte Manifest an die Installationsengine weitergeben.' }
if ($ConsentText -notmatch 'NICHT für andere Geräte' -or $ConsentText -notmatch 'keine Router-' -or $ConsentText -notmatch 'Administratorrechte' -or $ConsentText -notmatch 'Ohne automatische Firewall-Einrichtung fortfahren') { throw 'Firewall-Dialog erklärt lokalen Backend-Schutz oder manuelle Alternative nicht vollständig.' }
if ($MainFormText -notmatch 'new FirewallConsentForm' -or $MainFormText -notmatch 'firewallConsent\.Choice' -or $MainFormText -notmatch '_engine\.Execute\(action, AppendLog, firewallChoice' -or $ConsentText -notmatch 'Choice = FirewallChoice\.Manual') { throw 'Firewall-Erklärungsdialog, manuelle Auswahl oder Weitergabe an die Installationsengine ist nicht vollständig angebunden.' }
if ((-not $UninstallText.Contains('Einstellungen behalten (empfohlen)')) -or (-not $UninstallText.Contains('DeleteConfigurationFiles')) -or (-not $UninstallText.Contains('Speicherort der SMD-Konfiguration'))) { throw 'Deinstallationsdialog für Behalten/Löschen und Speicherort fehlt.' }
if ($SetupBuilderText -notmatch '\$SetupOutputExe\s*=\s*Join-Path \$Root ''SMD-Setup\.exe''' -or
    $SetupBuilderText -notmatch 'Copy-Item -LiteralPath \$SetupPublishExe -Destination \$SetupOutputExe' -or
    $SetupBuilderText -match 'Copy-Item -LiteralPath \$SetupPublishExe -Destination \(Join-Path \$ReleaseDir') { throw 'Build-Setup muss SMD-Setup.exe ausschließlich im Projekt-Hauptverzeichnis ablegen.' }
if ($MainFormText -notmatch 'ResolvePackagePath' -or $MainFormText -notmatch 'Path.Combine\(setupDirectory, "Release", "SMD-Package\.zip"\)') { throw 'Setup muss SMD-Package.zip neben der EXE oder im Unterordner Release finden.' }
if ($SetupInfoFormText -notmatch 'Open Source Initiative' -or $SetupInfoFormText -notmatch 'Source-Available' -or $SetupInfoFormText -notmatch 'THIRD-PARTY-NOTICES.md') { throw 'Setup-Info enthält keine finalen Nutzungs-/Drittanbieter-Hinweise.' }
Write-Host 'OK:    Firewall-Auswahl, lokale Backend-Abschirmung, Konfigurationsoption, Lizenz und Drittanbieter-Hinweise geprüft.' -ForegroundColor Green
Write-Host ''
Write-Host ('Paketprüfung erfolgreich. {0} Pflichtdateien, 20 PNG-Ressourcen und {1} PowerShell-Scripte geprüft.' -f $RequiredFiles.Count, $PowerShellScripts.Count) -ForegroundColor Green
exit 0
