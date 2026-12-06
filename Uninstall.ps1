$ErrorActionPreference = 'Stop'

$ProgramDataFolder = Join-Path $env:APPDATA 'Emby-Server\programdata'
$PluginFolder = Join-Path $ProgramDataFolder 'plugins'
$TargetDll = Join-Path $PluginFolder 'SmartMediaDiscovery.ChannelPoC.dll'
$NativeFolder = Join-Path $ProgramDataFolder 'SmartMediaDiscovery.ChannelPoC.Native'
$SmdDataFolder = Join-Path $ProgramDataFolder 'SmartMediaDiscovery'
$GatewayFolder = Join-Path $SmdDataFolder 'SearchGateway'
$PortMigrationStatePath = Join-Path $SmdDataFolder 'PortMigration.json'
$GatewayPortSettingsPath = Join-Path $SmdDataFolder 'gateway-ports.json'
$GatewayClientPort = 8096
$GatewayBackendPort = 8097
$SystemXmlPath = Join-Path $ProgramDataFolder 'config\system.xml'

# Read the active dynamic port pair before the configuration files are removed.
if (Test-Path -LiteralPath $GatewayPortSettingsPath -PathType Leaf) {
    try {
        $portSettings = Get-Content -LiteralPath $GatewayPortSettingsPath -Raw | ConvertFrom-Json
        if ([int]$portSettings.ClientPort -ge 1024 -and [int]$portSettings.ClientPort -le 65535) { $GatewayClientPort = [int]$portSettings.ClientPort }
        if ([int]$portSettings.BackendPort -ge 1024 -and [int]$portSettings.BackendPort -le 65535) { $GatewayBackendPort = [int]$portSettings.BackendPort }
    }
    catch { Write-Warning "gateway-ports.json konnte nicht gelesen werden; verwende zunächst die Rückfallwerte. $($_.Exception.Message)" }
}
if (Test-Path -LiteralPath $PortMigrationStatePath -PathType Leaf) {
    try {
        $portStateForCleanup = Get-Content -LiteralPath $PortMigrationStatePath -Raw | ConvertFrom-Json
        if ($portStateForCleanup.PSObject.Properties.Name -contains 'GatewayClientPort' -and [int]$portStateForCleanup.GatewayClientPort -ge 1024 -and [int]$portStateForCleanup.GatewayClientPort -le 65535) {
            $GatewayClientPort = [int]$portStateForCleanup.GatewayClientPort
        }
        elseif ([int]$portStateForCleanup.PreviousHttpServerPortNumber -ge 1024 -and [int]$portStateForCleanup.PreviousHttpServerPortNumber -le 65535) {
            $GatewayClientPort = [int]$portStateForCleanup.PreviousHttpServerPortNumber
        }
        if ([int]$portStateForCleanup.TargetHttpServerPortNumber -ge 1024 -and [int]$portStateForCleanup.TargetHttpServerPortNumber -le 65535) {
            $GatewayBackendPort = [int]$portStateForCleanup.TargetHttpServerPortNumber
        }
    }
    catch { Write-Warning "PortMigration.json konnte nicht für die Firewall-Ermittlung gelesen werden. $($_.Exception.Message)" }
}

function Get-XmlElement {
    param([xml]$XmlDocument, [string]$Name)
    $nodes = $XmlDocument.SelectNodes("//*[local-name()='$Name']")
    if ($nodes.Count -gt 1) { throw "Emby-system.xml enthält das Feld '$Name' mehrfach. Rückbau wird abgebrochen." }
    if ($nodes.Count -eq 0) { return $null }
    return $nodes.Item(0)
}

function Restore-XmlElement {
    param([xml]$XmlDocument, [string]$Name, [bool]$WasPresent, [string]$PreviousValue)
    $node = Get-XmlElement -XmlDocument $XmlDocument -Name $Name
    if ($WasPresent) {
        if ($null -eq $node) {
            $node = $XmlDocument.CreateElement($Name)
            [void]$XmlDocument.DocumentElement.AppendChild($node)
        }
        $node.InnerText = $PreviousValue
    }
    elseif ($null -ne $node) {
        [void]$node.ParentNode.RemoveChild($node)
    }
}

function Save-XmlDocumentAtomically {
    param([xml]$XmlDocument, [string]$Path)
    $tempPath = $Path + '.smd-uninstall-tmp'
    $settings = New-Object System.Xml.XmlWriterSettings
    $settings.Encoding = New-Object -TypeName System.Text.UTF8Encoding -ArgumentList @($false)
    $settings.Indent = $false
    $settings.OmitXmlDeclaration = $false
    $writer = [System.Xml.XmlWriter]::Create($tempPath, $settings)
    try { $XmlDocument.Save($writer) }
    finally { $writer.Dispose() }
    Move-Item -LiteralPath $tempPath -Destination $Path -Force
}

if (Get-Process -Name 'EmbyServer' -ErrorAction SilentlyContinue) {
    throw 'Bitte Emby Server zuerst vollständig beenden.'
}

Get-Process -Name 'SMD.SearchGateway' -ErrorAction SilentlyContinue | ForEach-Object {
    try { Stop-Process -Id $_.Id -Force; Write-Host "SMD Search Gateway (PID $($_.Id)) beendet." -ForegroundColor Gray }
    catch { Write-Host "Gateway-Prozess $($_.Id) konnte nicht beendet werden: $($_.Exception.Message)" -ForegroundColor Yellow }
}

# Restore only SMD-managed networking values. All unrelated Emby settings made
# after installation remain intact; a full system.xml snapshot is kept as backup.
if (Test-Path -LiteralPath $PortMigrationStatePath -PathType Leaf) {
    if (-not (Test-Path -LiteralPath $SystemXmlPath -PathType Leaf)) {
        throw "Portmigration ist vorhanden, aber system.xml fehlt: $SystemXmlPath. Bitte manuell sichern und prüfen."
    }

    $state = Get-Content -LiteralPath $PortMigrationStatePath -Raw | ConvertFrom-Json
    [xml]$xml = Get-Content -LiteralPath $SystemXmlPath -Raw
    $currentPortNode = Get-XmlElement -XmlDocument $xml -Name 'HttpServerPortNumber'
    $currentPort = if ($null -eq $currentPortNode) { 0 } else { [int]$currentPortNode.InnerText }
    $targetPort = [int]$state.TargetHttpServerPortNumber
    if ($currentPort -eq $targetPort) {
        Restore-XmlElement -XmlDocument $xml -Name 'HttpServerPortNumber' -WasPresent $true -PreviousValue ([string]$state.PreviousHttpServerPortNumber)
        Restore-XmlElement -XmlDocument $xml -Name 'IsBehindProxy' -WasPresent ([bool]$state.PreviousIsBehindProxyPresent) -PreviousValue ([string]$state.PreviousIsBehindProxy)
        Restore-XmlElement -XmlDocument $xml -Name 'ProxyHeaderMode' -WasPresent ([bool]$state.PreviousProxyHeaderModePresent) -PreviousValue ([string]$state.PreviousProxyHeaderMode)
        if ($state.PSObject.Properties.Name -contains 'PreviousEnableUPnPPresent') {
            Restore-XmlElement -XmlDocument $xml -Name 'EnableUPnP' -WasPresent ([bool]$state.PreviousEnableUPnPPresent) -PreviousValue ([string]$state.PreviousEnableUPnP)
        }
        Save-XmlDocumentAtomically -XmlDocument $xml -Path $SystemXmlPath
        Write-Host "Emby-HTTP-Port wurde auf $($state.PreviousHttpServerPortNumber) zurückgestellt. Proxy-Einstellungen wurden wiederhergestellt." -ForegroundColor Green
    }
    elseif ($currentPort -eq [int]$state.PreviousHttpServerPortNumber) {
        Write-Host 'Emby verwendet bereits den ursprünglichen HTTP-Port. Portkonfiguration bleibt unverändert.' -ForegroundColor Gray
    }
    else {
        throw "Emby-HTTP-Port ist aktuell $currentPort; erwartet wird $targetPort oder $($state.PreviousHttpServerPortNumber). Aus Sicherheitsgründen wurde keine Portänderung vorgenommen."
    }

    $stateBackup = $state.BackupPath
    if ($stateBackup -and (Test-Path -LiteralPath $stateBackup -PathType Leaf)) {
        Write-Host "Ursprüngliche system.xml-Sicherung bleibt erhalten: $stateBackup" -ForegroundColor Gray
    }
    Remove-Item -LiteralPath $PortMigrationStatePath -Force
}
else {
    Write-Host 'Keine SMD-Portmigration gefunden; Emby-Portkonfiguration bleibt unverändert.' -ForegroundColor Gray
}

if (Test-Path -LiteralPath $TargetDll -PathType Leaf) {
    Remove-Item -LiteralPath $TargetDll -Force
    Write-Host 'SmartMediaDiscovery.ChannelPoC.dll wurde entfernt.' -ForegroundColor Green
}
else {
    Write-Host 'Plugin-DLL wurde nicht gefunden.' -ForegroundColor Yellow
}

if (Test-Path -LiteralPath $NativeFolder -PathType Container) {
    Remove-Item -LiteralPath $NativeFolder -Recurse -Force
    Write-Host 'Private native Skia-Laufzeit wurde entfernt.' -ForegroundColor Green
}

if (Test-Path -LiteralPath $GatewayFolder -PathType Container) {
    $backup = $GatewayFolder + '.uninstalled-' + (Get-Date -Format 'yyyyMMdd-HHmmss')
    Move-Item -LiteralPath $GatewayFolder -Destination $backup
    Write-Host "SMD Search Gateway wurde entfernt und zur Sicherheit gesichert: $backup" -ForegroundColor Green
}
if (Test-Path -LiteralPath $GatewayPortSettingsPath -PathType Leaf) {
    Remove-Item -LiteralPath $GatewayPortSettingsPath -Force
    Write-Host 'Die SMD-Gateway-Portdatei wurde entfernt.' -ForegroundColor Gray
}

Write-Host ''
Write-Host 'Die SMD-Firewallregeln werden optional entfernt.' -ForegroundColor Cyan
Write-Host 'Windows fragt einmalig per UAC nach Administratorrechten.' -ForegroundColor Gray
$firewallHelper = Join-Path $PSScriptRoot 'tools\Configure-SmdGatewayFirewall.ps1'
if (Test-Path -LiteralPath $firewallHelper -PathType Leaf) {
    try {
        $powershellExe = (Get-Command powershell.exe -ErrorAction Stop).Source
        $arguments = '-NoProfile -ExecutionPolicy Bypass -File "' + $firewallHelper + '" -ClientPort ' + $GatewayClientPort + ' -BackendPort ' + $GatewayBackendPort + ' -Remove'
        $elevated = Start-Process -FilePath $powershellExe -ArgumentList $arguments -Verb RunAs -Wait -PassThru
        if ($elevated.ExitCode -eq 0) {
            Write-Host 'SMD-Firewallregeln wurden entfernt.' -ForegroundColor Green
        }
        else {
            Write-Warning "Firewallregeln konnten nicht automatisch entfernt werden (ExitCode $($elevated.ExitCode))."
        }
    }
    catch {
        Write-Warning 'Firewall-UAC wurde abgelehnt. Entferne die SMD-Regeln bei Bedarf manuell:'
        Write-Host ("Get-NetFirewallRule -Name 'SMDSearchGateway" + $GatewayClientPort + "','SMDSearchGatewayBackend" + $GatewayBackendPort + "','SMDSearchGateway18096' -ErrorAction SilentlyContinue | Remove-NetFirewallRule") -ForegroundColor Gray
    }
}

Write-Host ''
Write-Host 'Deinstallation abgeschlossen. Plugin-Konfiguration und API-Schlüssel bleiben als Sicherung erhalten.' -ForegroundColor Green
Write-Host 'SkiaSharp.dll im Plugin-Ordner sowie Backups wurden absichtlich nicht gelöscht, da andere Plugins sie verwenden könnten.' -ForegroundColor Gray
Write-Host 'Bitte Emby anschließend starten. Der ursprüngliche HTTP-Port wurde wiederhergestellt.' -ForegroundColor Cyan
