$ErrorActionPreference = 'Stop'

# Product and assembly versions are always read from the plugin project.
# This keeps direct builds aligned with the package and assembly version without
# requiring a second manual version edit in this script.
$ProjectDir = Join-Path $PSScriptRoot 'src\SmartMediaDiscovery.ChannelPoC'
$ProjectFile = Join-Path $ProjectDir 'SmartMediaDiscovery.ChannelPoC.csproj'
if (-not (Test-Path -LiteralPath $ProjectFile -PathType Leaf)) {
    throw "Plugin-Projektdatei fehlt: $ProjectFile"
}
$PluginProjectXml = New-Object System.Xml.XmlDocument
$PluginProjectXml.Load($ProjectFile)
$ProductVersionNode = $PluginProjectXml.SelectSingleNode('/Project/PropertyGroup/Version')
$AssemblyVersionNode = $PluginProjectXml.SelectSingleNode('/Project/PropertyGroup/AssemblyVersion')
if ($null -eq $ProductVersionNode -or $null -eq $AssemblyVersionNode) {
    throw 'Version oder AssemblyVersion fehlt in der Plugin-Projektdatei.'
}
$ProductVersion = $ProductVersionNode.InnerText.Trim()
$PluginAssemblyVersion = $AssemblyVersionNode.InnerText.Trim()
if ([string]::IsNullOrWhiteSpace($ProductVersion) -or [string]::IsNullOrWhiteSpace($PluginAssemblyVersion)) {
    throw 'Produktversion oder AssemblyVersion ist in der Plugin-Projektdatei leer.'
}

$GatewayVersion = '0.9.0'
$GatewayPort = 0
$GatewayBackendPort = 0
$GatewayDebounceMilliseconds = 500

$BuildOutput = Join-Path $ProjectDir 'bin\Release\netstandard2.0\SmartMediaDiscovery.ChannelPoC.dll'
$BuildOutputDir = Split-Path $BuildOutput
$GatewayProjectDir = Join-Path $PSScriptRoot 'gateway\SMD.SearchGateway'
$GatewayProjectFile = Join-Path $GatewayProjectDir 'SMD.SearchGateway.csproj'
$GatewayPublishDir = Join-Path $GatewayProjectDir 'bin\Release\net10.0\win-x64\publish'
$GatewayExecutable = Join-Path $GatewayPublishDir 'SMD.SearchGateway.exe'

$ProgramDataFolder = Join-Path $env:APPDATA 'Emby-Server\programdata'
$PluginFolder = Join-Path $ProgramDataFolder 'plugins'
$TargetDll = Join-Path $PluginFolder 'SmartMediaDiscovery.ChannelPoC.dll'
$NativeFolderName = 'SmartMediaDiscovery.ChannelPoC.Native'
$NativeTargetDir = Join-Path $ProgramDataFolder ($NativeFolderName + '\x64')
$NativeTarget = Join-Path $NativeTargetDir 'libSkiaSharp.dll'
$SmdDataDirectory = Join-Path $ProgramDataFolder 'SmartMediaDiscovery'
$GatewayTargetDir = Join-Path $SmdDataDirectory 'SearchGateway'
$GatewayTargetExe = Join-Path $GatewayTargetDir 'SMD.SearchGateway.exe'
$SystemXmlPath = Join-Path $ProgramDataFolder 'config\system.xml'
$PortMigrationStatePath = Join-Path $SmdDataDirectory 'PortMigration.json'
$GatewayPortSettingsPath = Join-Path $SmdDataDirectory 'gateway-ports.json'
$NativePackageRelativePath = 'skiasharp.nativeassets.win32\2.88.9\runtimes\win-x64\native\libSkiaSharp.dll'

function Test-NativeLibraryX64 {
    param([Parameter(Mandatory = $true)][string]$Path)

    $stream = [System.IO.File]::OpenRead($Path)
    $reader = $null
    try {
        $reader = New-Object System.IO.BinaryReader($stream)
        if ($reader.ReadUInt16() -ne 0x5A4D) { throw "Keine gültige PE-Datei (MZ-Signatur fehlt): $Path" }
        $stream.Position = 0x3C
        $peOffset = $reader.ReadInt32()
        if ($peOffset -lt 64 -or $peOffset -gt ($stream.Length - 6)) { throw "Ungültiger PE-Header-Offset in: $Path" }
        $stream.Position = $peOffset
        if ($reader.ReadUInt32() -ne 0x00004550) { throw "PE-Signatur fehlt in: $Path" }
        $machine = $reader.ReadUInt16()
        if ($machine -ne 0x8664) {
            throw ("Native Skia-Datei ist nicht Windows x64 (PE Machine=0x{0:X4}): {1}" -f $machine, $Path)
        }
    }
    finally {
        if ($reader) { $reader.Dispose() } else { $stream.Dispose() }
    }
}

function Test-FileSha256Equal {
    param([string]$Source, [string]$Target)
    if (-not (Test-Path -LiteralPath $Target -PathType Leaf)) { return $false }
    $sourceHash = (Get-FileHash -LiteralPath $Source -Algorithm SHA256).Hash
    $targetHash = (Get-FileHash -LiteralPath $Target -Algorithm SHA256).Hash
    return [string]::Equals($sourceHash, $targetHash, [System.StringComparison]::OrdinalIgnoreCase)
}

function Assert-FileCanBeReplaced {
    param([string]$Path, [string]$DisplayName)
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return }
    $stream = $null
    try {
        $stream = [System.IO.File]::Open($Path, [System.IO.FileMode]::Open, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::None)
    }
    catch [System.IO.IOException] {
        throw "Die vorhandene Datei '$Path' ($DisplayName) wird noch von einem anderen Prozess verwendet. Bitte Emby und alle weiteren Programme, die diese SMD-Laufzeit verwenden, vollständig beenden. Es wurden noch keine Installationsdateien geändert."
    }
    finally { if ($null -ne $stream) { $stream.Dispose() } }
}

function Restore-FileSafely {
    param([string]$Target, [string]$Backup, [bool]$ExistedBefore)
    if ($Backup -and (Test-Path -LiteralPath $Backup -PathType Leaf)) {
        Copy-Item -LiteralPath $Backup -Destination $Target -Force -ErrorAction Stop
    }
    elseif (-not $ExistedBefore -and (Test-Path -LiteralPath $Target -PathType Leaf)) {
        Remove-Item -LiteralPath $Target -Force
    }
}

function Get-XmlElement {
    param([xml]$XmlDocument, [string]$Name)
    $nodes = $XmlDocument.SelectNodes("//*[local-name()='$Name']")
    if ($nodes.Count -gt 1) { throw "Emby-system.xml enthält das Feld '$Name' mehrfach. Aus Sicherheitsgründen wird abgebrochen." }
    if ($nodes.Count -eq 0) { return $null }
    return $nodes.Item(0)
}

function Get-XmlElementValue {
    param([xml]$XmlDocument, [string]$Name)
    $node = Get-XmlElement -XmlDocument $XmlDocument -Name $Name
    if ($null -eq $node) { return $null }
    return [string]$node.InnerText
}

function Set-XmlElementValue {
    param([xml]$XmlDocument, [string]$Name, [string]$Value)
    $node = Get-XmlElement -XmlDocument $XmlDocument -Name $Name
    if ($null -eq $node) {
        $node = $XmlDocument.CreateElement($Name)
        [void]$XmlDocument.DocumentElement.AppendChild($node)
    }
    $node.InnerText = $Value
}

function Save-XmlDocumentAtomically {
    param([xml]$XmlDocument, [string]$Path)
    $tempPath = $Path + '.smd-tmp'
    $settings = New-Object System.Xml.XmlWriterSettings
    $settings.Encoding = New-Object -TypeName System.Text.UTF8Encoding -ArgumentList @($false)
    $settings.Indent = $false
    $settings.OmitXmlDeclaration = $false
    $writer = [System.Xml.XmlWriter]::Create($tempPath, $settings)
    try { $XmlDocument.Save($writer) }
    finally { $writer.Dispose() }
    Move-Item -LiteralPath $tempPath -Destination $Path -Force
}

function Test-PortListening {
    param([int]$Port)

    try {
        $listeners = @(Get-NetTCPConnection -State Listen -LocalPort $Port -ErrorAction Stop)
        if ($listeners.Count -gt 0) { return $true }
    }
    catch {
        # The bind test below also covers systems without Get-NetTCPConnection.
    }

    # A successful bind is a stronger availability test than trying to connect:
    # it also catches excluded/reserved ports and listeners bound to non-loopback IPs.
    $probe = $null
    try {
        $probe = [System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::Any, $Port)
        $probe.ExclusiveAddressUse = $true
        $probe.Start()
        return $false
    }
    catch {
        return $true
    }
    finally {
        if ($null -ne $probe) { try { $probe.Stop() } catch { } }
    }
}

function Get-AvailableBackendPort {
    param([int]$ClientPort, [int[]]$ReservedPorts = @())

    for ($candidate = 8097; $candidate -le 65535; $candidate++) {
        if ($candidate -eq $ClientPort -or $ReservedPorts -contains $candidate) { continue }
        if (-not (Test-PortListening -Port $candidate)) { return $candidate }
    }
    throw 'Es konnte kein freier TCP-Port für das interne Emby-Backend gefunden werden.'
}

function Get-GatewayPortPlan {
    param([string]$SystemPath, [string]$StatePath)

    if (-not (Test-Path -LiteralPath $SystemPath -PathType Leaf)) {
        throw "Emby-Systemkonfiguration wurde nicht gefunden: $SystemPath"
    }

    [xml]$xml = Get-Content -LiteralPath $SystemPath -Raw
    $currentText = Get-XmlElementValue -XmlDocument $xml -Name 'HttpServerPortNumber'
    $currentPort = 0
    if ([string]::IsNullOrWhiteSpace($currentText) -or -not [int]::TryParse($currentText, [ref]$currentPort) -or $currentPort -lt 1024 -or $currentPort -gt 65535) {
        throw "Embys HttpServerPortNumber '$currentText' ist ungültig. Es wurde nichts installiert."
    }

    $reservedPorts = @()
    foreach ($portName in @('HttpsPortNumber')) {
        $reservedText = Get-XmlElementValue -XmlDocument $xml -Name $portName
        $reservedValue = 0
        if (-not [string]::IsNullOrWhiteSpace($reservedText) -and [int]::TryParse($reservedText, [ref]$reservedValue) -and $reservedValue -ge 1024 -and $reservedValue -le 65535) {
            $reservedPorts += $reservedValue
        }
    }

    $state = $null
    if (Test-Path -LiteralPath $StatePath -PathType Leaf) {
        try { $state = Get-Content -LiteralPath $StatePath -Raw | ConvertFrom-Json }
        catch { throw "Vorhandene SMD-Portmigrationsdatei ist nicht lesbar: $StatePath" }
    }

    if ($null -ne $state) {
        $previousPort = [int]$state.PreviousHttpServerPortNumber
        $backendPort = [int]$state.TargetHttpServerPortNumber
        $clientPort = if ($state.PSObject.Properties.Name -contains 'GatewayClientPort' -and [int]$state.GatewayClientPort -gt 0) { [int]$state.GatewayClientPort } else { $previousPort }

        if ($currentPort -ne $backendPort -and $currentPort -ne $previousPort) {
            throw "Emby verwendet aktuell HTTP-Port $currentPort. Die vorhandene SMD-Portmigration erwartet $previousPort (vorher) oder $backendPort (intern). Aus Sicherheitsgründen wird keine manuelle Portänderung überschrieben."
        }
        if ($clientPort -lt 1024 -or $clientPort -gt 65535 -or $backendPort -lt 1024 -or $backendPort -gt 65535 -or $clientPort -eq $backendPort) {
            throw 'Die vorhandene SMD-Portmigration enthält ungültige oder identische Ports.'
        }
        if ($reservedPorts -contains $clientPort) {
            throw "Der gespeicherte SMD-Gateway-Client-Port $clientPort kollidiert inzwischen mit Embys konfiguriertem lokalem HTTPS-Port. Bitte die Portkonfiguration vor dem Update prüfen; SMD ändert sie nicht automatisch."
        }
        if ($reservedPorts -contains $backendPort) {
            throw "Der gespeicherte SMD-Backend-Port $backendPort kollidiert inzwischen mit Embys konfiguriertem lokalem HTTPS-Port. Bitte die Portkonfiguration vor dem Update prüfen; SMD ändert sie nicht automatisch."
        }
    }
    else {
        if ((Test-Path -LiteralPath $TargetDll -PathType Leaf) -or (Test-Path -LiteralPath $GatewayTargetExe -PathType Leaf)) {
            throw 'Eine vorhandene SMD-Installation wurde erkannt, aber PortMigration.json fehlt. Bitte die Portmigration wiederherstellen oder SMD sauber deinstallieren; die Installation wird zum Schutz der Emby-Konfiguration abgebrochen.'
        }
        $clientPort = $currentPort
        if ($reservedPorts -contains $clientPort) {
            throw "Embys bisheriger HTTP-Port $clientPort ist identisch mit dem konfigurierten lokalen HTTPS-Port. Die Gateway-Installation wird aus Sicherheitsgründen abgebrochen."
        }
        $backendPort = Get-AvailableBackendPort -ClientPort $clientPort -ReservedPorts $reservedPorts
    }

    if (Test-PortListening -Port $clientPort) {
        throw "Der vorgesehene Gateway-Client-Port $clientPort ist noch belegt. Bitte den belegenden Prozess prüfen; es wurde nichts installiert."
    }
    if (Test-PortListening -Port $backendPort) {
        throw "Der vorgesehene interne Emby-Backend-Port $backendPort ist noch belegt. Bitte den belegenden Prozess prüfen; es wurde nichts installiert."
    }

    return [pscustomobject]@{ ClientPort = $clientPort; BackendPort = $backendPort; PreviousEmbyPort = $currentPort }
}

function Save-GatewayPortSettings {
    param([string]$Path, [int]$ClientPort, [int]$BackendPort)

    $directory = Split-Path -Parent $Path
    New-Item -ItemType Directory -Path $directory -Force | Out-Null
    $settings = [ordered]@{
        SchemaVersion = 1
        ProductVersion = $ProductVersion
        ClientPort = $ClientPort
        BackendPort = $BackendPort
        UpdatedUtc = (Get-Date).ToUniversalTime().ToString('o')
    }
    $tempPath = $Path + '.tmp'
    $settings | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $tempPath -Encoding UTF8
    Move-Item -LiteralPath $tempPath -Destination $Path -Force
}

function Test-GatewayFirewallRule {
    param(
        $Rule,
        [string]$Direction,
        [string]$Action,
        [string]$Profile,
        [int]$Port,
        [string]$RemoteAddress
    )

    if ($null -eq $Rule) { return $false }
    try {
        $portFilter = Get-NetFirewallPortFilter -AssociatedNetFirewallRule $Rule -ErrorAction Stop
        $addressFilter = Get-NetFirewallAddressFilter -AssociatedNetFirewallRule $Rule -ErrorAction Stop
        $profileText = [string]$Rule.Profile
        $portValues = @($portFilter.LocalPort | ForEach-Object { [string]$_ })
        $remoteValues = @($addressFilter.RemoteAddress | ForEach-Object { [string]$_ })

        return ([string]$Rule.Enabled -eq 'True' -and
            [string]$Rule.Direction -eq $Direction -and
            [string]$Rule.Action -eq $Action -and
            ($profileText -eq $Profile -or $profileText.Contains($Profile)) -and
            [string]$portFilter.Protocol -eq 'TCP' -and
            ($portValues -contains [string]$Port) -and
            ($remoteValues -contains $RemoteAddress))
    }
    catch {
        return $false
    }
}

function Ensure-GatewayFirewallRules {
    $helper = Join-Path $PSScriptRoot 'tools\Configure-SmdGatewayFirewall.ps1'
    if (-not (Test-Path -LiteralPath $helper -PathType Leaf)) {
        Write-Warning "Firewall-Helfer fehlt: $helper."
        return $false
    }

    $allowRuleName = 'SMDSearchGateway' + $GatewayPort
    $blockRuleName = 'SMDSearchGatewayBackend' + $GatewayBackendPort
    $allow = Get-NetFirewallRule -Name $allowRuleName -ErrorAction SilentlyContinue | Select-Object -First 1
    $block = Get-NetFirewallRule -Name $blockRuleName -ErrorAction SilentlyContinue | Select-Object -First 1
    $legacy = Get-NetFirewallRule -Name 'SMDSearchGateway18096' -ErrorAction SilentlyContinue
    $allowValid = Test-GatewayFirewallRule -Rule $allow -Direction 'Inbound' -Action 'Allow' -Profile 'Any' -Port $GatewayPort -RemoteAddress 'Any'
    $blockValid = Test-GatewayFirewallRule -Rule $block -Direction 'Inbound' -Action 'Block' -Profile 'Any' -Port $GatewayBackendPort -RemoteAddress 'Any'
    if ($allowValid -and $blockValid -and -not $legacy) {
        Write-Host 'Windows-Firewallregeln für LAN-/Remote-Gateway und internes Backend sind vorhanden und geprüft.' -ForegroundColor Green
        return $true
    }

    $logDirectory = Join-Path $SmdDataDirectory 'logs'
    New-Item -ItemType Directory -Path $logDirectory -Force | Out-Null
    $logPath = Join-Path $logDirectory ('Firewall-Setup-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '.log')

    Write-Host ''
    Write-Host 'Für den LAN- und externen Emby-Zugriff müssen die Windows-Firewallregeln eingerichtet werden:' -ForegroundColor Cyan
    Write-Host "  Erlauben: TCP $GatewayPort für Emby-Clients über IPv4 und IPv6" -ForegroundColor Gray
    Write-Host "  Sperren:  TCP $GatewayBackendPort für eingehende Direktzugriffe" -ForegroundColor Gray
    Write-Host 'Windows fragt einmalig per UAC nach Administratorrechten.' -ForegroundColor Gray

    $powershellExe = (Get-Command powershell.exe -ErrorAction Stop).Source
    $arguments = '-NoProfile -ExecutionPolicy Bypass -File "' + $helper + '" -ClientPort ' + $GatewayPort + ' -BackendPort ' + $GatewayBackendPort + ' -LogPath "' + $logPath + '"'
    try {
        $elevated = Start-Process -FilePath $powershellExe -ArgumentList $arguments -Verb RunAs -Wait -PassThru
        if ($elevated.ExitCode -eq 0) {
            $allow = Get-NetFirewallRule -Name $allowRuleName -ErrorAction SilentlyContinue | Select-Object -First 1
            $block = Get-NetFirewallRule -Name $blockRuleName -ErrorAction SilentlyContinue | Select-Object -First 1
            $allowValid = Test-GatewayFirewallRule -Rule $allow -Direction 'Inbound' -Action 'Allow' -Profile 'Any' -Port $GatewayPort -RemoteAddress 'Any'
            $blockValid = Test-GatewayFirewallRule -Rule $block -Direction 'Inbound' -Action 'Block' -Profile 'Any' -Port $GatewayBackendPort -RemoteAddress 'Any'
            if ($allowValid -and $blockValid) {
                Write-Host 'Windows-Firewall wurde eingerichtet und beide Regeln wurden erneut geprüft.' -ForegroundColor Green
                Write-Host "Firewall-Protokoll: $logPath" -ForegroundColor Gray
                return $true
            }
            Write-Warning 'Firewall-Helfer meldete Erfolg, aber die abschließende Prüfung der Regeln ist fehlgeschlagen.'
        }
        else {
            Write-Warning "Firewall-Helfer wurde mit ExitCode $($elevated.ExitCode) beendet. Das Fehlerprotokoll folgt."
        }
    }
    catch {
        Write-Warning ('Firewall-UAC/Start fehlgeschlagen: ' + $_.Exception.Message)
    }

    if (Test-Path -LiteralPath $logPath -PathType Leaf) {
        Write-Host "Letzte Zeilen aus $logPath :" -ForegroundColor Yellow
        Get-Content -LiteralPath $logPath -Tail 25 | ForEach-Object { Write-Host $_ -ForegroundColor DarkGray }
    }
    else {
        Write-Warning "Kein Helferprotokoll vorhanden. Erwarteter Pfad: $logPath"
    }

    Write-Host 'Manuelle Einrichtung in einer administrativen PowerShell:' -ForegroundColor Yellow
    Write-Host "New-NetFirewallRule -Name 'SMDSearchGateway$GatewayPort' -DisplayName 'SMD Gateway TCP $GatewayPort (Emby LAN + Remote)' -Direction Inbound -Action Allow -Protocol TCP -LocalPort $GatewayPort -Profile Any -RemoteAddress Any" -ForegroundColor Gray
    Write-Host "New-NetFirewallRule -Name 'SMDSearchGatewayBackend$GatewayBackendPort' -DisplayName 'SMD Backend TCP $GatewayBackendPort (direct access block)' -Direction Inbound -Action Block -Protocol TCP -LocalPort $GatewayBackendPort -Profile Any -RemoteAddress Any" -ForegroundColor Gray
    Write-Warning 'Ohne bestätigte Firewallregeln wird die Installation abgebrochen, damit der externe Emby-Zugriff nicht unbemerkt unvollständig bleibt.'
    return $false
}

function Apply-EmbyPortMigration {
    param([string]$SystemPath, [string]$StatePath, [string]$Timestamp, [int]$ClientPort, [int]$BackendPort)

    if (-not (Test-Path -LiteralPath $SystemPath -PathType Leaf)) {
        throw "Emby-Systemkonfiguration nicht gefunden: $SystemPath. Die Portumstellung kann nicht sicher ausgeführt werden."
    }
    if ($ClientPort -lt 1024 -or $ClientPort -gt 65535 -or $BackendPort -lt 1024 -or $BackendPort -gt 65535 -or $ClientPort -eq $BackendPort) {
        throw 'Gateway-Client-Port und internes Emby-Backend müssen gültige, unterschiedliche TCP-Ports sein.'
    }

    [xml]$xml = Get-Content -LiteralPath $SystemPath -Raw
    $currentHttpPortText = Get-XmlElementValue -XmlDocument $xml -Name 'HttpServerPortNumber'
    $currentHttpPort = 0
    if ([string]::IsNullOrWhiteSpace($currentHttpPortText) -or -not [int]::TryParse($currentHttpPortText, [ref]$currentHttpPort)) {
        throw "HttpServerPortNumber '$currentHttpPortText' ist ungültig. Es wurde nichts an Emby geändert."
    }

    $existingState = $null
    if (Test-Path -LiteralPath $StatePath -PathType Leaf) {
        try { $existingState = Get-Content -LiteralPath $StatePath -Raw | ConvertFrom-Json }
        catch { throw "Vorhandene SMD-Portmigrationsdatei ist nicht lesbar: $StatePath" }
    }

    if ($null -ne $existingState) {
        $existingClientPort = if ($existingState.PSObject.Properties.Name -contains 'GatewayClientPort' -and [int]$existingState.GatewayClientPort -gt 0) { [int]$existingState.GatewayClientPort } else { [int]$existingState.PreviousHttpServerPortNumber }
        if ([int]$existingState.TargetHttpServerPortNumber -ne $BackendPort -or $existingClientPort -ne $ClientPort) {
            throw 'Die ausgewählten Gateway-Ports stimmen nicht mit der gespeicherten SMD-Portmigration überein. Aus Sicherheitsgründen wird kein bestehendes Netzwerk-Setup überschrieben.'
        }
        if ($currentHttpPort -eq $BackendPort) {
            $changed = $false
            $upnpValue = Get-XmlElementValue -XmlDocument $xml -Name 'EnableUPnP'
            if ($upnpValue -match '^(?i:true|1)$') {
                Set-XmlElementValue -XmlDocument $xml -Name 'EnableUPnP' -Value 'false'
                $changed = $true
            }
            $behindProxyValue = Get-XmlElementValue -XmlDocument $xml -Name 'IsBehindProxy'
            if ($behindProxyValue -ne 'true') {
                Set-XmlElementValue -XmlDocument $xml -Name 'IsBehindProxy' -Value 'true'
                $changed = $true
            }
            $proxyModeValue = Get-XmlElementValue -XmlDocument $xml -Name 'ProxyHeaderMode'
            if ($proxyModeValue -ne 'LanAddressesOnly') {
                Set-XmlElementValue -XmlDocument $xml -Name 'ProxyHeaderMode' -Value 'LanAddressesOnly'
                $changed = $true
            }
            $backupPath = $null
            if ($changed) {
                $backupPath = $SystemPath + '.smd-' + $ProductVersion + '-' + $Timestamp + '.bak'
                Copy-Item -LiteralPath $SystemPath -Destination $backupPath -Force
            }

            if (-not ($existingState.PSObject.Properties.Name -contains 'GatewayClientPort')) {
                $existingState | Add-Member -NotePropertyName GatewayClientPort -NotePropertyValue $ClientPort -Force
            }
            $existingState | Add-Member -NotePropertyName SchemaVersion -NotePropertyValue 2 -Force
            $existingState | Add-Member -NotePropertyName ProductVersion -NotePropertyValue $ProductVersion -Force
            $existingState | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $StatePath -Encoding UTF8

            if ($changed) {
                try { Save-XmlDocumentAtomically -XmlDocument $xml -Path $SystemPath }
                catch {
                    if ($backupPath -and (Test-Path -LiteralPath $backupPath -PathType Leaf)) {
                        Copy-Item -LiteralPath $backupPath -Destination $SystemPath -Force
                    }
                    throw
                }
            }
            Write-Host "Bestehende Portmigration erkannt und beibehalten: Gateway $ClientPort, internes Emby-Backend $BackendPort." -ForegroundColor Green
            return [pscustomobject]@{ Changed = $changed; BackupPath = $backupPath; StateCreated = $false }
        }

        if ($currentHttpPort -ne [int]$existingState.PreviousHttpServerPortNumber) {
            throw "Emby verwendet aktuell Port $currentHttpPort; erwartet wird $BackendPort (migriert) oder $($existingState.PreviousHttpServerPortNumber) (ursprünglich). Es wurde nichts geändert."
        }
    }
    elseif ($currentHttpPort -ne $ClientPort) {
        throw "Emby verwendet aktuell HTTP-Port $currentHttpPort. Der ermittelte Gateway-Port ist $ClientPort. Bitte die Konfiguration prüfen; es wurde nichts geändert."
    }

    $backupPath = $SystemPath + '.smd-' + $ProductVersion + '-' + $Timestamp + '.bak'
    Copy-Item -LiteralPath $SystemPath -Destination $backupPath -Force

    $previousBehindProxyNode = Get-XmlElement -XmlDocument $xml -Name 'IsBehindProxy'
    $previousProxyModeNode = Get-XmlElement -XmlDocument $xml -Name 'ProxyHeaderMode'
    $previousBehindProxy = if ($null -eq $previousBehindProxyNode) { $null } else { [string]$previousBehindProxyNode.InnerText }
    $previousProxyMode = if ($null -eq $previousProxyModeNode) { $null } else { [string]$previousProxyModeNode.InnerText }

    if ($null -eq $existingState) {
        $state = [ordered]@{
            SchemaVersion = 2
            ProductVersion = $ProductVersion
            CreatedUtc = (Get-Date).ToUniversalTime().ToString('o')
            SystemXmlPath = $SystemPath
            BackupPath = $backupPath
            PreviousHttpServerPortNumber = $currentHttpPort
            GatewayClientPort = $ClientPort
            TargetHttpServerPortNumber = $BackendPort
            PreviousIsBehindProxyPresent = ($null -ne $previousBehindProxyNode)
            PreviousIsBehindProxy = $previousBehindProxy
            PreviousProxyHeaderModePresent = ($null -ne $previousProxyModeNode)
            PreviousProxyHeaderMode = $previousProxyMode
            PreviousEnableUPnPPresent = ($null -ne (Get-XmlElement -XmlDocument $xml -Name 'EnableUPnP'))
            PreviousEnableUPnP = Get-XmlElementValue -XmlDocument $xml -Name 'EnableUPnP'
            AppliedIsBehindProxy = 'true'
            AppliedProxyHeaderMode = 'LanAddressesOnly'
        }
        New-Item -ItemType Directory -Path (Split-Path $StatePath) -Force | Out-Null
        $state | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $StatePath -Encoding UTF8
        $stateCreated = $true
    }
    else {
        $stateCreated = $false
        if (-not ($existingState.PSObject.Properties.Name -contains 'GatewayClientPort')) {
            $existingState | Add-Member -NotePropertyName GatewayClientPort -NotePropertyValue $ClientPort -Force
        }
        $existingState | Add-Member -NotePropertyName SchemaVersion -NotePropertyValue 2 -Force
        $existingState | Add-Member -NotePropertyName ProductVersion -NotePropertyValue $ProductVersion -Force
        $existingState | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $StatePath -Encoding UTF8
    }

    try {
        Set-XmlElementValue -XmlDocument $xml -Name 'HttpServerPortNumber' -Value ([string]$BackendPort)
        Set-XmlElementValue -XmlDocument $xml -Name 'IsBehindProxy' -Value 'true'
        Set-XmlElementValue -XmlDocument $xml -Name 'ProxyHeaderMode' -Value 'LanAddressesOnly'
        Set-XmlElementValue -XmlDocument $xml -Name 'EnableUPnP' -Value 'false'
        Save-XmlDocumentAtomically -XmlDocument $xml -Path $SystemPath
    }
    catch {
        Copy-Item -LiteralPath $backupPath -Destination $SystemPath -Force
        if ($stateCreated -and (Test-Path -LiteralPath $StatePath)) { Remove-Item -LiteralPath $StatePath -Force }
        throw
    }

    Write-Host "Emby-Portmigration vorbereitet: Client/Gateway $ClientPort -> internes Emby-Backend $BackendPort. PublicPort bleibt unverändert." -ForegroundColor Green
    Write-Host "Sicherung der ursprünglichen system.xml: $backupPath" -ForegroundColor Gray
    return [pscustomobject]@{ Changed = $true; BackupPath = $backupPath; StateCreated = $stateCreated }
}

Write-Host ''
Write-Host "Smart Media Discovery $ProductVersion – Build und Installation" -ForegroundColor Cyan
Write-Host 'Emby Server 4.10.2.0 | SMD 7.0 bleibt die unveränderte Funktionsbasis.' -ForegroundColor Gray
Write-Host 'Gateway-Client-Port wird aus Embys bisherigem HTTP-Port übernommen; der interne Backend-Port wird frei ermittelt.' -ForegroundColor Gray
Write-Host "Globale Suche: maximal 15 Sekunden SMD-Vorwartezeit; danach wird Emby freigegeben und SMD arbeitet im Hintergrund weiter; Debounce $GatewayDebounceMilliseconds ms." -ForegroundColor Gray
Write-Host ''

foreach ($required in @($ProjectFile, $GatewayProjectFile)) {
    if (-not (Test-Path -LiteralPath $required -PathType Leaf)) {
        throw "Projektdatei fehlt: $required"
    }
}

$RequiredAssets = @(
    (Join-Path $ProjectDir 'Assets\nav-filme.png'),
    (Join-Path $ProjectDir 'Assets\nav-serien.png'),
    (Join-Path $ProjectDir 'Assets\nav-filme-serien.png'),
    (Join-Path $ProjectDir 'Assets\nav-musik.png'),
    (Join-Path $ProjectDir 'Assets\nav-benachrichtigungen.png'),
    (Join-Path $ProjectDir 'Assets\nav-suche.png'),
    (Join-Path $ProjectDir 'Assets\nav-sonstige-listen.png'),
    (Join-Path $ProjectDir 'Assets\nav-mdblist.png'),
    (Join-Path $ProjectDir 'Assets\smd-fallback-poster.png'),
    (Join-Path $ProjectDir 'Assets\smd-fallback-photo.png'),
    (Join-Path $ProjectDir 'Assets\about-smd.png'),
    (Join-Path $ProjectDir 'Assets\help-settings.png'),
    (Join-Path $ProjectDir 'Assets\help-movies.png'),
    (Join-Path $ProjectDir 'Assets\help-series.png'),
    (Join-Path $ProjectDir 'Assets\help-music.png'),
    (Join-Path $ProjectDir 'Assets\help-mixed.png'),
    (Join-Path $ProjectDir 'Assets\help-global-search.png'),
    (Join-Path $ProjectDir 'Assets\help-notifications.png'),
    (Join-Path $ProjectDir 'Assets\help-technical.png'),
    (Join-Path $ProjectDir 'Assets\help-sources.png')
)
foreach ($Asset in $RequiredAssets) {
    if (-not (Test-Path -LiteralPath $Asset -PathType Leaf)) {
        throw "Eingebettete Bilddatei fehlt: $Asset"
    }
}

$Dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
if (-not $Dotnet) { throw 'dotnet wurde nicht gefunden. Bitte .NET SDK 10 installieren.' }
$SdkList = dotnet --list-sdks
$Sdk10 = $false
foreach ($SdkLine in $SdkList) {
    if ($SdkLine -match '^(\d+)\.') {
        if ([int]$Matches[1] -ge 10) { $Sdk10 = $true; break }
    }
}
if (-not $Sdk10) { throw 'Für den selbstenthaltenden Gateway wird .NET SDK 10 oder neuer benötigt.' }

if (-not [Environment]::Is64BitOperatingSystem) {
    throw 'Diese Installation enthält native Skia- und Gateway-Laufzeit für Windows x64. Ein 64-Bit-Windows ist erforderlich.'
}

if (Get-Process -Name 'EmbyServer' -ErrorAction SilentlyContinue) {
    throw 'Emby Server läuft noch. Bitte Emby vollständig beenden und das Installationsskript erneut starten.'
}

# Emby is confirmed stopped. End any previous SMD prototype/managed Gateway now,
# before resolving the configured Emby HTTP and backend ports. This avoids a
# stale test process looking like a port conflict while keeping Emby untouched.
Get-Process -Name 'SMD.SearchGateway' -ErrorAction SilentlyContinue | ForEach-Object {
    try {
        Write-Host "Beende vorhandenen SMD-Gateway-Prozess (PID $($_.Id)) vor dem Portcheck ..." -ForegroundColor Yellow
        Stop-Process -Id $_.Id -Force
        try { Wait-Process -Id $_.Id -Timeout 5 -ErrorAction SilentlyContinue } catch { }
    }
    catch { throw "Vorhandener SMD-Gateway-Prozess $($_.Id) konnte nicht beendet werden: $($_.Exception.Message)" }
}

if (-not (Test-Path -LiteralPath $SystemXmlPath -PathType Leaf)) {
    throw "Emby-Systemkonfiguration wurde nicht gefunden: $SystemXmlPath"
}

$PortPlan = Get-GatewayPortPlan -SystemPath $SystemXmlPath -StatePath $PortMigrationStatePath
$GatewayPort = [int]$PortPlan.ClientPort
$GatewayBackendPort = [int]$PortPlan.BackendPort
Write-Host "Ermittelte Portkonfiguration: Gateway-Client $GatewayPort | internes Emby-Backend $GatewayBackendPort." -ForegroundColor Green

if ([string]::IsNullOrWhiteSpace($env:NUGET_PACKAGES)) {
    $NuGetPackageRoot = Join-Path $env:USERPROFILE '.nuget\packages'
}
else {
    $NuGetPackageRoot = $env:NUGET_PACKAGES
}

# Build the Emby plugin.
Push-Location $ProjectDir
try {
    Write-Host '[1/6] Plugin-NuGet-Pakete wiederherstellen ...' -ForegroundColor Cyan
    dotnet restore
    if ($LASTEXITCODE -ne 0) { throw 'Plugin dotnet restore ist fehlgeschlagen. Es wurde nichts installiert.' }

    Write-Host '[2/6] SMD-Plugin kompilieren ...' -ForegroundColor Cyan
    dotnet build -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'Plugin-Build ist fehlgeschlagen. Es wurde nichts installiert.' }
}
finally { Pop-Location }

# Build the standalone .NET 10 Gateway. The published folder is private to SMD and
# never copied into Emby's top-level plugin scan directory.
Push-Location $GatewayProjectDir
try {
    Write-Host '[3/6] Eigenständigen Gateway für Windows x64 veröffentlichen ...' -ForegroundColor Cyan
    dotnet publish $GatewayProjectFile -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true -o $GatewayPublishDir
    if ($LASTEXITCODE -ne 0) { throw 'Gateway-Publish ist fehlgeschlagen. Es wurde nichts installiert.' }
}
finally { Pop-Location }

if (-not (Test-Path -LiteralPath $BuildOutput -PathType Leaf)) { throw "Plugin-Buildausgabe fehlt: $BuildOutput" }
if (-not (Test-Path -LiteralPath $GatewayExecutable -PathType Leaf)) { throw "Gateway-EXE fehlt: $GatewayExecutable" }

$BuiltAssemblyVersion = [System.Reflection.AssemblyName]::GetAssemblyName($BuildOutput).Version.ToString()
if ($BuiltAssemblyVersion -ne $PluginAssemblyVersion) {
    throw "Unerwartete Plugin-Assemblyversion '$BuiltAssemblyVersion'. Erwartet wird $PluginAssemblyVersion. Es wurde nichts installiert."
}

$ManagedDependency = Join-Path $BuildOutputDir 'SkiaSharp.dll'
if (-not (Test-Path -LiteralPath $ManagedDependency -PathType Leaf)) {
    throw "SkiaSharp.dll fehlt in der Build-Ausgabe: $ManagedDependency"
}

$NativeCandidates = @(
    (Join-Path $BuildOutputDir 'runtimes\win-x64\native\libSkiaSharp.dll'),
    (Join-Path $NuGetPackageRoot $NativePackageRelativePath)
)
$NativeSource = $NativeCandidates | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
if (-not $NativeSource) { throw ('Native Skia-Bibliothek fehlt. Geprüft wurden: ' + ($NativeCandidates -join '; ')) }
Test-NativeLibraryX64 -Path $NativeSource

# Preflight the shared runtime files before changing firewall rules or any installed files.
# Identical Skia binaries are intentionally left alone; only differing binaries need an exclusive handle.
$ManagedTarget = Join-Path $PluginFolder 'SkiaSharp.dll'
$ManagedNeedsUpdate = -not (Test-FileSha256Equal -Source $ManagedDependency -Target $ManagedTarget)
$NativeNeedsUpdate = -not (Test-FileSha256Equal -Source $NativeSource -Target $NativeTarget)
if ($ManagedNeedsUpdate) { Assert-FileCanBeReplaced -Path $ManagedTarget -DisplayName 'SkiaSharp.dll' }
else { Write-Host 'SkiaSharp.dll ist byte-identisch und wird nicht überschrieben.' -ForegroundColor Gray }
if ($NativeNeedsUpdate) { Assert-FileCanBeReplaced -Path $NativeTarget -DisplayName 'native Skia-DLL' }
else { Write-Host 'libSkiaSharp.dll ist byte-identisch und wird nicht überschrieben.' -ForegroundColor Gray }
if (Test-Path -LiteralPath $TargetDll -PathType Leaf) { Assert-FileCanBeReplaced -Path $TargetDll -DisplayName 'SMD-Plugin-DLL' }

# The firewall is required for reliable LAN and Emby Connect access. If UAC is
# declined or the rules cannot be verified, stop before changing Emby's ports.
$FirewallConfigured = Ensure-GatewayFirewallRules
if (-not $FirewallConfigured) {
    throw 'Firewallregeln wurden nicht bestätigt. Emby-Port, Plugin und Gateway wurden nicht installiert/verändert. Bitte Ursache aus dem Firewall-Protokoll beheben und Installation erneut starten.'
}

$InstallTimestamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
$StagingDir = Join-Path $env:TEMP ('SMD-' + $ProductVersion + '-' + [Guid]::NewGuid().ToString('N'))
$StagedPlugin = Join-Path $StagingDir 'SmartMediaDiscovery.ChannelPoC.dll'
$StagedManaged = Join-Path $StagingDir 'SkiaSharp.dll'
$StagedNative = Join-Path $StagingDir 'libSkiaSharp.dll'
$StagedGatewayDir = Join-Path $StagingDir 'SearchGateway'
New-Item -ItemType Directory -Path $StagedGatewayDir -Force | Out-Null

$SystemXmlBackupThisRun = $null
$PortStateCreatedThisRun = $false
$PortMigrationAppliedThisRun = $false
$StagingInstallSucceeded = $false
$GatewayPortSettingsBackup = $null

try {
    Write-Host '[4/6] Plugin, Skia-Laufzeit und Gateway vorbereiten ...' -ForegroundColor Cyan
    Copy-Item -LiteralPath $BuildOutput -Destination $StagedPlugin -Force
    Copy-Item -LiteralPath $ManagedDependency -Destination $StagedManaged -Force
    Copy-Item -LiteralPath $NativeSource -Destination $StagedNative -Force
    Copy-Item -Path (Join-Path $GatewayPublishDir '*') -Destination $StagedGatewayDir -Recurse -Force

    foreach ($StagedFile in @($StagedPlugin, $StagedManaged, $StagedNative, (Join-Path $StagedGatewayDir 'SMD.SearchGateway.exe'), (Join-Path $StagedGatewayDir 'appsettings.json'))) {
        if (-not (Test-Path -LiteralPath $StagedFile -PathType Leaf) -or (Get-Item -LiteralPath $StagedFile).Length -le 0) {
            throw "Staging-Datei fehlt oder ist leer: $StagedFile"
        }
    }

    # Re-check the staged bytes before deployment in case the build output changed after preflight.
    if ($ManagedNeedsUpdate -and -not (Test-FileSha256Equal -Source $StagedManaged -Target $ManagedDependency)) {
        throw 'SkiaSharp.dll im Staging stimmt nicht mit der vorab geprüften Builddatei überein. Es wurden noch keine Plugin-Dateien geändert.'
    }
    if ($NativeNeedsUpdate -and -not (Test-FileSha256Equal -Source $StagedNative -Target $NativeSource)) {
        throw 'libSkiaSharp.dll im Staging stimmt nicht mit der vorab geprüften Builddatei überein. Es wurden noch keine Plugin-Dateien geändert.'
    }

    New-Item -ItemType Directory -Path $PluginFolder -Force | Out-Null
    New-Item -ItemType Directory -Path (Split-Path $GatewayTargetDir) -Force | Out-Null

    $PluginBackup = $null
    $ManagedBackup = $null
    $NativeBackup = $null
    $GatewayBackup = $null
    $LegacyMoved = New-Object System.Collections.Generic.List[object]
    $PluginExistedBefore = Test-Path -LiteralPath $TargetDll -PathType Leaf
    $ManagedExistedBefore = Test-Path -LiteralPath $ManagedTarget -PathType Leaf
    $NativeExistedBefore = Test-Path -LiteralPath $NativeTarget -PathType Leaf
    $PluginMutationStarted = $false
    $ManagedMutationStarted = $false
    $NativeMutationStarted = $false

    if ($PluginExistedBefore) {
        $PluginBackup = $TargetDll + '.backup-' + $InstallTimestamp
        Copy-Item -LiteralPath $TargetDll -Destination $PluginBackup -Force
    }
    if ($ManagedNeedsUpdate -and $ManagedExistedBefore) {
        $ManagedBackup = $ManagedTarget + '.backup-' + $InstallTimestamp
        Copy-Item -LiteralPath $ManagedTarget -Destination $ManagedBackup -Force
    }
    if ($NativeNeedsUpdate -and $NativeExistedBefore) {
        $NativeBackup = $NativeTarget + '.backup-' + $InstallTimestamp
        Copy-Item -LiteralPath $NativeTarget -Destination $NativeBackup -Force
    }
    if (Test-Path -LiteralPath $GatewayTargetDir -PathType Container) {
        $GatewayBackup = $GatewayTargetDir + '.backup-' + $InstallTimestamp
        Move-Item -LiteralPath $GatewayTargetDir -Destination $GatewayBackup
    }

    try {
        $LegacyRootDependencies = @('libSkiaSharp.dll', 'libHarfBuzzSharp.dll', 'ShimSkiaSharp.dll', 'Svg.Skia.dll', 'Svg.Custom.dll', 'Svg.Model.dll')
        foreach ($LegacyName in $LegacyRootDependencies) {
            $LegacyPath = Join-Path $PluginFolder $LegacyName
            if (Test-Path -LiteralPath $LegacyPath -PathType Leaf) {
                $LegacyBackup = $LegacyPath + '.smd-legacy-' + $InstallTimestamp
                Move-Item -LiteralPath $LegacyPath -Destination $LegacyBackup
                $LegacyMoved.Add([pscustomobject]@{ Original = $LegacyPath; Backup = $LegacyBackup })
                Write-Host "Veraltete SMD-Abhängigkeit aus dem Emby-DLL-Scan entfernt (gesichert): $LegacyName" -ForegroundColor Gray
            }
        }

        Write-Host '[5/6] Plugin und Gateway installieren ...' -ForegroundColor Cyan
        Copy-Item -LiteralPath $StagedPlugin -Destination $TargetDll -Force -ErrorAction Stop
        $PluginMutationStarted = $true
        if ($ManagedNeedsUpdate) {
            Copy-Item -LiteralPath $StagedManaged -Destination $ManagedTarget -Force -ErrorAction Stop
            $ManagedMutationStarted = $true
        }
        if ($NativeNeedsUpdate) {
            New-Item -ItemType Directory -Path $NativeTargetDir -Force | Out-Null
            Copy-Item -LiteralPath $StagedNative -Destination $NativeTarget -Force -ErrorAction Stop
            $NativeMutationStarted = $true
        }
        New-Item -ItemType Directory -Path $GatewayTargetDir -Force | Out-Null
        Copy-Item -Path (Join-Path $StagedGatewayDir '*') -Destination $GatewayTargetDir -Recurse -Force

        foreach ($InstalledFile in @($TargetDll, $ManagedTarget, $NativeTarget, $GatewayTargetExe, (Join-Path $GatewayTargetDir 'appsettings.json'))) {
            if (-not (Test-Path -LiteralPath $InstalledFile -PathType Leaf) -or (Get-Item -LiteralPath $InstalledFile).Length -le 0) {
                throw "Installationsprüfung fehlgeschlagen; Datei fehlt oder ist leer: $InstalledFile"
            }
        }
        foreach ($ForbiddenName in @('libSkiaSharp.dll', 'libHarfBuzzSharp.dll')) {
            $ForbiddenPath = Join-Path $PluginFolder $ForbiddenName
            if (Test-Path -LiteralPath $ForbiddenPath -PathType Leaf) {
                throw "Sicherheitsprüfung fehlgeschlagen: Native DLL liegt weiterhin im Plugin-Stammordner: $ForbiddenPath"
            }
        }

        # Emby moves behind the Gateway. The existing public HTTP setting is kept;
        # the router forwards that public port to the Gateway's local client port.
        $migration = Apply-EmbyPortMigration -SystemPath $SystemXmlPath -StatePath $PortMigrationStatePath -Timestamp $InstallTimestamp -ClientPort $GatewayPort -BackendPort $GatewayBackendPort
        $PortMigrationAppliedThisRun = $migration.Changed
        $PortStateCreatedThisRun = $migration.StateCreated
        $SystemXmlBackupThisRun = $migration.BackupPath

        if (Test-Path -LiteralPath $GatewayPortSettingsPath -PathType Leaf) {
            $GatewayPortSettingsBackup = $GatewayPortSettingsPath + '.backup-' + $InstallTimestamp
            Copy-Item -LiteralPath $GatewayPortSettingsPath -Destination $GatewayPortSettingsBackup -Force
        }
        Save-GatewayPortSettings -Path $GatewayPortSettingsPath -ClientPort $GatewayPort -BackendPort $GatewayBackendPort
        $StagingInstallSucceeded = $true
    }
    catch {
        $InstallError = $_
        Write-Host 'Installation fehlgeschlagen. Stelle Plugin, Gateway und Emby-Portkonfiguration wieder her ...' -ForegroundColor Red
        try {
            if ($PortMigrationAppliedThisRun -and $SystemXmlBackupThisRun -and (Test-Path -LiteralPath $SystemXmlBackupThisRun)) {
                Copy-Item -LiteralPath $SystemXmlBackupThisRun -Destination $SystemXmlPath -Force
            }
            if ($PortStateCreatedThisRun -and (Test-Path -LiteralPath $PortMigrationStatePath)) {
                Remove-Item -LiteralPath $PortMigrationStatePath -Force
            }
            if ($GatewayPortSettingsBackup -and (Test-Path -LiteralPath $GatewayPortSettingsBackup -PathType Leaf)) {
                Copy-Item -LiteralPath $GatewayPortSettingsBackup -Destination $GatewayPortSettingsPath -Force
            }
            elseif (-not $GatewayPortSettingsBackup -and (Test-Path -LiteralPath $GatewayPortSettingsPath -PathType Leaf)) {
                Remove-Item -LiteralPath $GatewayPortSettingsPath -Force
            }

            if ($PluginMutationStarted) { Restore-FileSafely -Target $TargetDll -Backup $PluginBackup -ExistedBefore $PluginExistedBefore }
            if ($ManagedMutationStarted) { Restore-FileSafely -Target $ManagedTarget -Backup $ManagedBackup -ExistedBefore $ManagedExistedBefore }
            if ($NativeMutationStarted) { Restore-FileSafely -Target $NativeTarget -Backup $NativeBackup -ExistedBefore $NativeExistedBefore }

            if (Test-Path -LiteralPath $GatewayTargetDir -PathType Container) { Remove-Item -LiteralPath $GatewayTargetDir -Recurse -Force }
            if ($GatewayBackup -and (Test-Path -LiteralPath $GatewayBackup -PathType Container)) {
                Move-Item -LiteralPath $GatewayBackup -Destination $GatewayTargetDir
            }
            foreach ($MovedDependency in $LegacyMoved) {
                if (Test-Path -LiteralPath $MovedDependency.Backup -PathType Leaf) {
                    Move-Item -LiteralPath $MovedDependency.Backup -Destination $MovedDependency.Original -Force
                }
            }
            Write-Host 'Rollback abgeschlossen.' -ForegroundColor Yellow
        }
        catch { Write-Host ('Rollback hatte einen zusätzlichen Fehler: ' + $_.Exception.Message) -ForegroundColor Red }
        throw $InstallError
    }

    Write-Host '[6/6] Installation geprüft.' -ForegroundColor Cyan
    Write-Host "Plugin: $TargetDll" -ForegroundColor Gray
    Write-Host "Gateway: $GatewayTargetExe" -ForegroundColor Gray
    Write-Host "Gateway-Client-Port: $GatewayPort | interner Emby-Port: $GatewayBackendPort" -ForegroundColor Gray
    Write-Host "Emby system.xml: $SystemXmlPath" -ForegroundColor Gray
}
finally {
    if (Test-Path -LiteralPath $StagingDir -PathType Container) { Remove-Item -LiteralPath $StagingDir -Recurse -Force }
}

Write-Host ''
Write-Host ('Smart Media Discovery ' + $ProductVersion + ' wurde installiert.') -ForegroundColor Green
Write-Host 'Bitte Emby Server starten. Das Plugin startet und beendet den Gateway-Begleitprozess automatisch.' -ForegroundColor Cyan
Write-Host ('Client-Adresse im LAN: http://<PC-LAN-IP>:' + $GatewayPort) -ForegroundColor Yellow
Write-Host ('Emby-Backend: http://127.0.0.1:' + $GatewayBackendPort + ' (nur intern verwenden).') -ForegroundColor Gray
$PublicPortText = 'nicht separat gesetzt'
try { [xml]$installedSystemXml = Get-Content -LiteralPath $SystemXmlPath -Raw; $publicValue = Get-XmlElementValue -XmlDocument $installedSystemXml -Name 'PublicPort'; if (-not [string]::IsNullOrWhiteSpace($publicValue)) { $PublicPortText = $publicValue } } catch { }
Write-Host "Embys PublicPort ($PublicPortText) bleibt unverändert. Für externen Zugriff muss der Router den öffentlichen Port auf den lokalen Gateway-Port $GatewayPort weiterleiten." -ForegroundColor Yellow
Write-Host 'UPnP ist für die SMD-Portmigration deaktiviert; den HTTPS-Port 8920 verändert SMD nicht.' -ForegroundColor Gray
if (-not $FirewallConfigured) { Write-Warning 'Firewall-Konfiguration nicht bestätigt.' }
Write-Host 'Rollback-Informationen liegen in SmartMediaDiscovery\PortMigration.json; gateway-ports.json enthält die aktiven Ports.' -ForegroundColor Gray
Write-Host 'Plugin-ID, gespeicherte Einstellungen und API-Schlüssel bleiben erhalten. Die bestehende SMD-3.0.0-Funktionalität bleibt die Basis.' -ForegroundColor Gray
