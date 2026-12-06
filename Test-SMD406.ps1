[CmdletBinding()]
param(
    [ValidateSet('All', 'Health', 'Status', 'Ports', 'Firewall')]
    [string]$Action = 'All',
    [string]$GatewayBaseUrl = 'http://127.0.0.1:8096',
    [string]$GatewayIPv6BaseUrl = 'http://[::1]:8096',
    [int]$ClientPort = 8096,
    [int]$BackendPort = 8097
)

$ErrorActionPreference = 'Stop'

function Write-Check {
    param([string]$Name, [bool]$Success, [string]$Details)
    $label = if ($Success) { '[OK]' } else { '[PRÜFEN]' }
    $color = if ($Success) { 'Green' } else { 'Yellow' }
    Write-Host ('{0,-12} {1,-32} {2}' -f $label, $Name, $Details) -ForegroundColor $color
}

function Test-TcpListener {
    param([int]$Port)
    try {
        $connection = Get-NetTCPConnection -State Listen -LocalPort $Port -ErrorAction SilentlyContinue |
            Select-Object -First 1
        return ($null -ne $connection)
    }
    catch {
        $client = New-Object System.Net.Sockets.TcpClient
        try {
            $async = $client.BeginConnect('127.0.0.1', $Port, $null, $null)
            $connected = $async.AsyncWaitHandle.WaitOne(500)
            return ($connected -and $client.Connected)
        }
        finally { $client.Close() }
    }
}

function Invoke-IPv6HealthCheck {
    Write-Host "`n--- IPv6 Loopback ---" -ForegroundColor Cyan
    try {
        $health = Invoke-RestMethod -Uri ($GatewayIPv6BaseUrl.TrimEnd('/') + '/__smdgateway/health') -TimeoutSec 5
        Write-Check 'IPv6-Listener' ($health.status -eq 'ok') ("{0} Version {1}" -f $health.component, $health.version)
    }
    catch {
        Write-Check 'IPv6-Listener' $false $_.Exception.Message
    }
}

function Test-FirewallRuleExact {
    param($Rule, [string]$Direction, [string]$Action, [int]$Port)
    if (-not $Rule) { return $false }
    try {
        $portFilter = Get-NetFirewallPortFilter -AssociatedNetFirewallRule $Rule -ErrorAction Stop
        $addressFilter = Get-NetFirewallAddressFilter -AssociatedNetFirewallRule $Rule -ErrorAction Stop
        $ports = @($portFilter.LocalPort | ForEach-Object { [string]$_ })
        $addresses = @($addressFilter.RemoteAddress | ForEach-Object { [string]$_ })
        return ([string]$Rule.Enabled -eq 'True' -and
            [string]$Rule.Direction -eq $Direction -and
            [string]$Rule.Action -eq $Action -and
            [string]$Rule.Profile -eq 'Any' -and
            [string]$portFilter.Protocol -eq 'TCP' -and
            ($ports -contains [string]$Port) -and
            ($addresses -contains 'Any'))
    }
    catch { return $false }
}

function Invoke-HealthCheck {
    Write-Host "`n--- Gateway Health ---" -ForegroundColor Cyan
    try {
        $health = Invoke-RestMethod -Uri ($GatewayBaseUrl.TrimEnd('/') + '/__smdgateway/health') -TimeoutSec 5
        Write-Check 'Gateway' ($health.status -eq 'ok') ("{0} Version {1}" -f $health.component, $health.version)
    }
    catch {
        Write-Check 'Gateway' $false $_.Exception.Message
        throw
    }
}

function Invoke-StatusCheck {
    Write-Host "`n--- Suchstatus ---" -ForegroundColor Cyan
    try {
        $status = Invoke-RestMethod -Uri ($GatewayBaseUrl.TrimEnd('/') + '/__smdgateway/status') -TimeoutSec 5
        $status | Format-List component, version, lastSearchScope, interceptedSearchRequests,
            skippedScopedSearchRequests, triggeredSmdSearches, supersededDebounceRequests,
            lastSearchTerm, lastState, lastRadarr, lastSonarr,
            lastDebounceWaitMilliseconds, lastSmdDurationMilliseconds,
            lastTotalSearchRequestDurationMilliseconds, lastEmbyResponseDurationMilliseconds,
            lastEmbyResponseStatusCode,
            lastRadarrDurationMilliseconds, lastSonarrDurationMilliseconds,
            lastRadarrPresenceWarmupDurationMilliseconds, lastRadarrPresenceWarmupStatus,
            lastSonarrPresenceWarmupDurationMilliseconds, lastSonarrPresenceWarmupStatus,
            lastRadarrRefreshWaitMilliseconds, lastSonarrRefreshWaitMilliseconds,
            lastRadarrRefreshDurationMilliseconds, lastSonarrRefreshDurationMilliseconds,
            smdWaitFallbacks, maximumSmdWaitMilliseconds,
            notificationOriginsRecorded, notificationOriginRecordFailures
    }
    catch {
        Write-Check 'Status' $false $_.Exception.Message
    }
}

function Invoke-PortCheck {
    Write-Host "`n--- Ports und Prozess ---" -ForegroundColor Cyan
    $clientListening = Test-TcpListener -Port $ClientPort
    $backendListening = Test-TcpListener -Port $BackendPort
    Write-Check 'Gateway-Port' $clientListening ("TCP {0}" -f $ClientPort)
    Write-Check 'Emby-Backend' $backendListening ("TCP {0}" -f $BackendPort)

    $process = Get-Process -Name 'SMD.SearchGateway' -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($process) {
        Write-Check 'Gateway-Prozess' $true ("PID {0}; gestartet {1}" -f $process.Id, $process.StartTime)
    }
    else {
        Write-Check 'Gateway-Prozess' $false 'SMD.SearchGateway.exe läuft nicht.'
    }

    $systemXml = Join-Path $env:APPDATA 'Emby-Server\programdata\config\system.xml'
    if (Test-Path -LiteralPath $systemXml) {
        try {
            [xml]$config = Get-Content -LiteralPath $systemXml -Raw
            $portNode = $config.SelectSingleNode("//*[local-name()='HttpServerPortNumber']")
            $configured = if ($portNode) { [int]$portNode.InnerText } else { -1 }
            Write-Check 'Emby-Config' ($configured -eq $BackendPort) ("HttpServerPortNumber={0}" -f $configured)
            $publicPortNode = $config.SelectSingleNode("//*[local-name()='PublicPort']")
            if ($publicPortNode) {
                $publicPort = [int]$publicPortNode.InnerText
                Write-Check 'Emby-PublicPort' ($publicPort -eq $ClientPort) ("PublicPort={0}; Emby Connect muss TCP {1} erreichen" -f $publicPort, $ClientPort)
            }
            $remoteNode = $config.SelectSingleNode("//*[local-name()='EnableRemoteAccess']")
            if ($remoteNode) {
                $remoteAllowed = ($remoteNode.InnerText -match '^(?i:true|1)$')
                Write-Check 'Emby-Remote' $remoteAllowed ("EnableRemoteAccess={0}" -f $remoteNode.InnerText)
            }
            $upnpNode = $config.SelectSingleNode("//*[local-name()='EnableUPnP']")
            $upnpEnabled = $false
            if ($upnpNode) { $upnpEnabled = ($upnpNode.InnerText -match '^(?i:true|1)$') }
            Write-Check 'Emby-UPnP' (-not $upnpEnabled) ("EnableUPnP={0}" -f $upnpEnabled)
        }
        catch { Write-Check 'Emby-Config' $false $_.Exception.Message }
    }
    else {
        Write-Check 'Emby-Config' $false 'system.xml im Benutzerprofil nicht gefunden.'
    }

    try {
        $addresses = Get-NetIPAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue |
            Where-Object { $_.IPAddress -notlike '127.*' -and $_.IPAddress -notlike '169.254.*' } |
            Select-Object -ExpandProperty IPAddress -Unique
        foreach ($address in $addresses) {
            Write-Host ("  Client-Adresse: http://{0}:{1}/web/index.html" -f $address, $ClientPort) -ForegroundColor Gray
        }
    }
    catch { }
}

function Invoke-FirewallCheck {
    Write-Host "`n--- Firewall (nur lesend) ---" -ForegroundColor Cyan
    $allow = Get-NetFirewallRule -Name ('SMDSearchGateway' + $ClientPort) -ErrorAction SilentlyContinue | Select-Object -First 1
    $block = Get-NetFirewallRule -Name ('SMDSearchGatewayBackend' + $BackendPort) -ErrorAction SilentlyContinue | Select-Object -First 1
    Write-Check 'Gateway-Firewall' (Test-FirewallRuleExact -Rule $allow -Direction 'Inbound' -Action 'Allow' -Port $ClientPort) 'TCP Client-Port, Allow, Profil Any, RemoteAddress Any'
    Write-Check 'Backend-Firewall' (Test-FirewallRuleExact -Rule $block -Direction 'Inbound' -Action 'Block' -Port $BackendPort) 'TCP Backend-Port, Block, Profil Any, RemoteAddress Any'
}

Write-Host 'Smart Media Discovery 4.0.6 – lokale Gateway-Diagnose (read-only)' -ForegroundColor Cyan
Write-Host ("Gateway: {0}" -f $GatewayBaseUrl) -ForegroundColor Gray

switch ($Action) {
    'Health' { Invoke-HealthCheck; Invoke-IPv6HealthCheck }
    'Status' { Invoke-StatusCheck }
    'Ports' { Invoke-PortCheck }
    'Firewall' { Invoke-FirewallCheck }
    'All' {
        Invoke-HealthCheck
        Invoke-IPv6HealthCheck
        Invoke-PortCheck
        Invoke-FirewallCheck
        Invoke-StatusCheck
    }
}
