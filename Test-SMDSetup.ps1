$ErrorActionPreference = 'Stop'
$Root = $PSScriptRoot
$Setup = Join-Path $Root 'setup\SMD.Setup'

# Read project files explicitly as UTF-8. Windows PowerShell 5.1 otherwise
# treats BOM-less UTF-8 C# files as the active ANSI code page, corrupting
# characters such as ü/ä and causing false-negative source checks.
function Read-SourceText([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        throw "Prüfdatei fehlt: $Path"
    }
    return [System.IO.File]::ReadAllText($Path, [System.Text.Encoding]::UTF8)
}

$Engine = Read-SourceText (Join-Path $Setup 'InstallerEngine.cs')
$Models = Read-SourceText (Join-Path $Setup 'InstallerModels.cs')
$Firewall = Read-SourceText (Join-Path $Setup 'FirewallManager.cs')
$Consent = Read-SourceText (Join-Path $Setup 'FirewallConsentForm.cs')
$UninstallOptions = Read-SourceText (Join-Path $Setup 'UninstallOptionsForm.cs')
$Main = Read-SourceText (Join-Path $Setup 'MainForm.cs')
$Info = Read-SourceText (Join-Path $Setup 'SetupInfoForm.cs')
$Project = Read-SourceText (Join-Path $Setup 'SMD.Setup.csproj')
$Validator = Read-SourceText (Join-Path $Setup 'PackageValidator.cs')
$PackageManifestModel = Read-SourceText (Join-Path $Setup 'PackageManifest.cs')
$Legal = Read-SourceText (Join-Path $Root 'LICENSE.md')
$ThirdParty = Read-SourceText (Join-Path $Root 'THIRD-PARTY-NOTICES.md')
$Builder = Read-SourceText (Join-Path $Root 'Build-ReleasePackage.ps1')
$SetupBuilder = Read-SourceText (Join-Path $Root 'Build-Setup.ps1')
$DirectBuild = Read-SourceText (Join-Path $Root 'Build-And-Install.ps1')
$LegalHelper = Read-SourceText (Join-Path $Root 'scripts\Copy-ReleaseLegalFiles.ps1')
$TestCount = 0
$Passed = 0
$Failed = 0
function Check([string]$Name, [bool]$Condition, [string]$Detail) {
    $script:TestCount++
    if ($Condition) { $script:Passed++; Write-Host ("OK      {0} – {1}" -f $Name, $Detail) -ForegroundColor Green }
    else { $script:Failed++; Write-Host ("FEHLER  {0} – {1}" -f $Name, $Detail) -ForegroundColor Red }
}
function Has([string]$Text, [string]$Needle) { return $Text.Contains($Needle) }

Write-Host ''
Write-Host 'SMD Setup 0.4.1 – statische Installationsengine-Prüfung' -ForegroundColor Cyan
Write-Host 'Read-only: Es werden keine Emby-Einstellungen, Ports, Firewallregeln oder Dateien geändert.' -ForegroundColor Gray

Check 'Vier Aktionen modelliert' ((Has $Models 'enum SetupAction') -and (Has $Models '    Install,') -and (Has $Models '    Update,') -and (Has $Models '    Repair,') -and (Has $Models '    Uninstall')) 'Installieren, Aktualisieren, Reparieren und Deinstallieren sind vorhanden'
Check 'Vier UI-Aktionen verknüpft' ((Has $Main 'RunActionAsync(SetupAction.Install)') -and (Has $Main 'RunActionAsync(SetupAction.Update)') -and (Has $Main 'RunActionAsync(SetupAction.Repair)') -and (Has $Main 'RunActionAsync(SetupAction.Uninstall)')) 'Alle vier Schaltflächen rufen die gemeinsame Engine auf'
Check 'Gemeinsame Deploy-Engine' ((Has $Engine 'SetupAction.Install => Deploy') -and (Has $Engine 'SetupAction.Update => Deploy') -and (Has $Engine 'SetupAction.Repair => Deploy')) 'Installieren, Aktualisieren und Reparieren verwenden denselben Ablauf'
Check 'Paketprüfung vor Änderung' ((Has $Engine 'PackageValidator.Validate(_packagePath)') -and (Has $Engine 'ExtractValidatedPayload')) 'Manifest, Größen und SHA-256 werden vor Änderung geprüft'
Check 'Validator-Ergebnis enthält Paketmanifest' ((Has $PackageManifestModel 'PackageManifest? Manifest = null') -and (Has $Validator 'manifest);') -and (Has $Engine 'validation.Manifest')) 'Das validierte Manifest wird typisiert an die gemeinsame Installationsengine übergeben'
Check 'Emby muss beendet sein' (Has $Engine 'EnsureEmbyStopped();') 'Alle Wartungsaktionen prüfen den Emby-Prozess'
Check 'Neuinstallation überschreibt nichts' (Has $Engine 'Eine Neuinstallation überschreibt keine vorhandene Installation') 'Vorhandene Installationen blockieren eine zweite Neuinstallation'
Check 'Update/Reparatur benötigen Portmigration' (Has $Engine 'keine gültige SMD-Portmigration gefunden') 'Ohne Rollbackdaten wird nicht geraten'
Check 'Portpaar wird übernommen' ((Has $Engine 'existingState.GatewayClientPort') -and (Has $Engine 'existingState.TargetHttpServerPortNumber')) 'Gespeicherte Client-/Backend-Ports bleiben erhalten'
Check 'PublicPort bleibt unangetastet' (-not (Has $Engine 'SetXmlValue(document, "PublicPort"')) 'PublicPort wird nicht geschrieben'
Check 'XML-Sicherung und Rollback' ((Has $Engine 'systemXmlRunBackup') -and (Has $Engine 'TryRollback')) 'Emby-system.xml wird vor Änderungen gesichert und bei Fehlern zurückgespielt'
Check 'Staging-Prüfung' ((Has $Engine 'ValidateStagedPayload(stageRoot, manifest, paths)') -and (Has $Engine 'foreach (var file in manifest.Files)')) 'Alle Manifestdateien werden vor der Bereitstellung geprüft'
Check 'Zielprüfung' ((Has $Engine 'VerifyInstalledPayload(stageRoot, paths, manifest)') -and (Has $Engine 'GetInstalledPayloadTarget')) 'Installierte Dateien werden gegen SHA-256 geprüft'
Check 'Sicheres Entpacken' ((Has $Engine 'Paketpfad verlässt den temporären Setup-Ordner') -and (Has $Engine 'GetFullPath')) 'ZIP-Pfade können nicht aus dem Setup-Ordner ausbrechen'
Check 'XML-Rollback umfasst Proxy/UPnP' ((Has $Engine 'RestoreXmlValue(document, "HttpServerPortNumber"') -and (Has $Engine 'RestoreXmlValue(document, "IsBehindProxy"') -and (Has $Engine 'RestoreXmlValue(document, "ProxyHeaderMode"') -and (Has $Engine 'RestoreXmlValue(document, "EnableUPnP"')) 'Vorherige Emby-Port-, Proxy- und UPnP-Werte werden wiederhergestellt'
Check 'Konfiguration bleibt standardmäßig erhalten' (Has $Engine 'SMD-Plugin-Konfiguration, API-Schlüssel und gespeicherte MDBList-Listen bleiben erhalten') 'Standard-Deinstallation behält Verbindungen, Schlüssel und Listen'
Check 'Konfigurationsdateien sicher erkennen' ((Has $Engine 'FindSmdConfigurationFiles') -and (Has $Engine 'knownMarkers') -and (Has $Engine 'SearchGatewayPort')) 'Nur Dateien mit eindeutig erkennbaren SMD-Merkmalen werden auswählbar'
Check 'Gezieltes Löschen statt Ordnerlöschung' ((Has $Engine 'File.Delete(configurationFile)') -and (-not (Has $Engine 'Directory.Delete(configurationInfo.DirectoryPath'))) 'Es werden nur konkret erkannte SMD-Dateien gelöscht, nicht der gesamte Emby-Ordner'
Check 'Uninstall-Dialog zeigt Dateipfad' ((Has $UninstallOptions 'Speicherort der SMD-Konfiguration') -and (Has $UninstallOptions 'configurationInfo.Files')) 'Konkrete Konfigurationsdatei(en) werden vor dem Löschen angezeigt'
Check 'Löschen ist nicht Standard' ((Has $UninstallOptions '_keep.Checked = true') -and (Has $UninstallOptions 'DeleteConfigurationFiles')) 'Einstellungen behalten ist vorausgewählt'
Check 'Zusätzliche Löschbestätigung' (Has $UninstallOptions 'Diese Entscheidung kann durch das Setup nicht rückgängig gemacht werden') 'Konfigurationslöschung benötigt eine zweite Bestätigung'
Check 'UTF-8-Quellen korrekt lesen' (Has $UninstallOptions 'rückgängig gemacht werden') 'C#-Quelldateien werden unabhängig von der Windows-PowerShell-Standardcodierung als UTF-8 gelesen'
Check 'Identische Skia-Laufzeiten werden nicht überschrieben' ((Has $Engine 'ShouldReplaceSharedDependency') -and (Has $Engine 'byte-identisch') -and (Has $Engine 'replaceNativeSkia')) 'Bereits identische gemeinsame DLLs bleiben unangetastet'
Check 'DLL-Sperren werden vor Änderungen geprüft' ((Has $Engine 'EnsureFileCanBeReplaced') -and (Has $Engine 'Es wurden noch keine Installationsdateien geändert') -and ($Engine.IndexOf('ShouldReplaceSharedDependency') -lt $Engine.IndexOf('BackupFileIfPresent'))) 'Gesperrte geänderte Laufzeitdateien führen vor Backups und Änderungen zum Abbruch'
Check 'Dateien werden atomar ausgetauscht' ((Has $Engine 'CopyFileAtomically') -and (Has $Engine 'File.Replace(temporaryPath, destination')) 'Zieldateien werden erst nach erfolgreichem Staging atomar ersetzt'
Check 'Rollback erfolgt nur nach erfolgreichem Austausch' (($Engine.IndexOf('pluginMutationStarted = true;') -gt $Engine.IndexOf('CopyFileFromStage(stageRoot, "payload/plugin/" + PluginFileName')) -and ($Engine.IndexOf('nativeSkiaMutationStarted = true;') -gt $Engine.IndexOf('CopyFileFromStage(stageRoot, "payload/native/x64/" + NativeSkiaFileName'))) 'Fehlgeschlagene Kopierversuche lösen keine unnötige DLL-Rücksicherung aus'
Check 'Direkt-Build prüft DLL-Sperren vor Firewalländerungen' (($DirectBuild.IndexOf('Assert-FileCanBeReplaced -Path $NativeTarget') -ge 0) -and ($DirectBuild.IndexOf('Assert-FileCanBeReplaced -Path $NativeTarget') -lt $DirectBuild.IndexOf('$FirewallConfigured = Ensure-GatewayFirewallRules'))) 'Gesperrte Skia-Dateien verhindern Änderungen, bevor Firewallregeln angefasst werden'
Check 'Rollback stellt Dateien atomar wieder her' ((Has $Engine 'CopyFileAtomically(backup, target)') -and (Has $Engine 'RestoreOriginalFile')) 'Auch die Wiederherstellung überschreibt keine Zieldatei teilweise'

Check 'SkiaSharp bleibt bei Deinstallation erhalten' ((Has $Engine 'SkiaSharp.dll im Plugin-Ordner bleibt erhalten') -and (-not (Has $Engine 'MoveFileToUninstalledBackup(paths.ManagedSkia'))) 'Gemeinsam genutzte SkiaSharp.dll wird nicht entfernt'
Check 'Firewall ohne PowerShell' ((Has $Firewall 'HNetCfg.FwPolicy2') -and (Has $Firewall 'Verb = "runas"') -and (-not (Has $Firewall 'powershell.exe'))) 'Firewall wird über Windows-Schnittstelle verwaltet'
Check 'Firewall-Regeln sind TCP' ((Has $Firewall 'TcpProtocol = 6') -and (Has $Firewall 'rule.RemoteAddresses = "*"') -and (Has $Firewall 'rule.LocalAddresses = "*"')) 'Regeln gelten für IPv4/IPv6 und Windows-Firewallprofile'
Check 'UAC-Erklärung vor der Erhöhung' ((Has $Main 'new FirewallConsentForm') -and (Has $Main '_engine.Execute(action, AppendLog, firewallChoice')) 'Der Erklärungsdialog wird vor dem Firewall-Helfer angezeigt'
Check 'Manuelle Firewall-Alternative' ((Has $Consent 'FirewallChoice.Manual') -and (Has $Consent 'Ohne automatische Firewall-Einrichtung fortfahren') -and (Has $Engine 'Automatische Firewall-Einrichtung wurde auf Wunsch übersprungen')) 'Installation kann ohne UAC-Firewalländerung fortgesetzt werden'
Check 'Backend-Port nur lokal' ((Has $Consent 'NICHT für andere Geräte im Heimnetz') -and (Has $Consent 'keine Router- oder FRITZ!Box-Portfreigabe') -and (Has $Consent 'demselben PC')) 'Interner Port ist ausdrücklich nicht für LAN oder Internet geöffnet'
Check 'UAC-Grund verständlich' ((Has $Consent 'Administratorrechte erforderlich') -and (Has $Consent 'Windows-Sicherheitsabfrage')) 'Administratorrechte werden auf die Firewalländerung beschränkt'
Check 'Automatische Firewallverwaltung optional' ((Has $Engine 'firewallChoice == FirewallChoice.Automatic') -and (Has $Engine 'firewallChoice == FirewallChoice.Manual')) 'Automatische Einrichtung/Entfernung ist wählbar'
Check 'Firewallregeln beim Entfernen können bleiben' ((Has $Consent 'Regeln behalten') -and (Has $Engine 'Regeln bleiben unverändert bestehen')) 'Anwender kann Regeln bei Deinstallation behalten'
Check 'Setup-EXE im Projekt-Hauptverzeichnis' ((Has $SetupBuilder '$SetupOutputExe = Join-Path $Root ''SMD-Setup.exe''') -and (Has $SetupBuilder 'Copy-Item -LiteralPath $SetupPublishExe -Destination $SetupOutputExe') -and (Has $SetupBuilder 'Remove-Item -LiteralPath $LegacyReleaseSetupExe')) 'Die fertige SMD-Setup.exe liegt direkt im Hauptverzeichnis; eine alte Kopie in Release wird entfernt'
Check 'Paketfundort im Quellbaum und bei Weitergabe' ((Has $Main 'Path.Combine(setupDirectory, "SMD-Package.zip")') -and (Has $Main 'Path.Combine(setupDirectory, "Release", "SMD-Package.zip")') -and (Has $Main 'ResolvePackagePath')) 'Das Setup findet das Package neben sich oder im Release-Unterordner'
Check 'Eigenständiges Setup' ((Has $Project '<SelfContained>true</SelfContained>') -and (Has $Project '<RuntimeIdentifier>win-x64</RuntimeIdentifier>') -and (Has $Project '<PublishSingleFile>true</PublishSingleFile>')) 'Eine eigenständige Windows-x64-EXE wird erstellt'
Check 'Setup-Version 0.4.1 und SMD-Paketversion 7.0.0.10' ((Has $Project '<Version>0.4.1</Version>') -and (Has $Main 'SETUP 0.4.1') -and (Has $Main 'SMD-PAKET 7.0.0.10') -and (Has $Engine 'private const string ProductVersion = "7.0.0.10";')) 'Setup-Version bleibt eigenständig; Anzeige und Deinstallations-Fallback folgen dem SMD-Paketstand'
Check 'SHA-256-Paketvalidator' ((Has $Validator 'SHA256.HashData') -and (Has $Validator 'manifest.json')) 'Paketmanifest und SHA-256-Prüfsummen werden validiert'
Check 'Lizenzdateien sind Paketbestandteil' ((Has $Validator 'RequiredRootFiles') -and (Has $Validator 'ThirdPartyNotices/dotnet/LICENSE.txt') -and (Has $Validator 'ThirdPartyNotices/dotnet/ThirdPartyNotices.txt')) 'Lizenz- und .NET-Hinweise müssen auch im ZIP vorhanden sein'
Check 'Setup-Protokollierung' (Has $Main 'SMD-Setup-') 'Aktionen werden lokal protokolliert'
Check 'Gleichzeitige Aktionen gesperrt' ((Has $Engine 'Local\SmartMediaDiscovery.Setup.Installation') -and (Has $Engine 'WaitOne(0)')) 'Eine Mutex-Sperre verhindert parallele Aktionen'
Check 'Unbekannte Dateien abgewiesen' ((Has $Engine 'ValidateSupportedPayloadPath(relativePath)') -and (Has $Engine 'nicht unterstützte zusätzliche Plugin-Datei')) 'Nur erlaubte Paketdateien werden installiert'
Check 'Liveüberwachung' ((Has $Main 'Interval = 2000') -and (Has $Main 'Shown += (_, _) => _environmentTimer.Start()') -and (Has $Main 'Emby wurde beendet')) 'Emby-Status und Aktionsfreigabe werden automatisch aktualisiert'
Check 'Lesbare deaktivierte Buttons' ((Has $Main 'AccessibleActionButton') -and (Has $Main 'DisabledForeColor') -and (Has $Main 'TextRenderer.DrawText')) 'Deaktivierte Aktionen bleiben kontrastreich lesbar'
Check 'Setup-Info enthält Port-/Firewallthemen' ((Has $Info 'Gateway und Ports') -and (Has $Info 'Windows-Firewall') -and (Has $Info 'interne Backend-Port')) 'Technik und Sicherheitskonzept werden erläutert'
Check 'Lizenz ist non-commercial und klar bezeichnet' ((Has $Legal 'nicht-kommerziell') -and (Has $Legal 'Verkauf') -and (Has $Legal 'keine von der Open Source Initiative')) 'Nutzungsgrenzen sind transparent beschrieben'
Check 'Drittanbieter-Hinweise enthaltene Komponenten' ((Has $ThirdParty 'SkiaSharp 2.88.9') -and (Has $ThirdParty 'Yarp.ReverseProxy 2.3.0') -and (Has $ThirdParty 'System.Memory 4.6.3') -and (Has $ThirdParty 'BSD 3-Clause')) 'Drittanbieter-Lizenzen sind dokumentiert'
Check 'Release-Build übernimmt Rechtsdateien' ((Has $Builder 'Copy-SmdReleaseLegalFiles') -and (Has $SetupBuilder 'Copy-SmdReleaseLegalFiles') -and (Has $LegalHelper 'ThirdPartyNotices.txt')) 'SMD- und .NET-Lizenzdateien landen in Release und Paket'

Write-Host ''
Write-Host ("Ergebnis: {0} bestanden | {1} fehlgeschlagen | {2} insgesamt" -f $Passed, $Failed, $TestCount) -ForegroundColor $(if ($Failed -eq 0) { 'Green' } else { 'Red' })
if ($Failed -gt 0) {
    Write-Host 'Statische Setup-Prüfung fehlgeschlagen. Vor dem Windows-Build die gemeldeten Punkte korrigieren.' -ForegroundColor Red
    exit 1
}
Write-Host 'Alle statischen Setup-0.4.1-Prüfungen bestanden. Dies ist kein .NET-Build und ersetzt keinen Windows-Laufzeittest.' -ForegroundColor Green
exit 0
