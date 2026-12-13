[CmdletBinding()]
param(
    [ValidateRange(1024, 65535)] [int]$ClientPort = 8096,
    [ValidateRange(1024, 65535)] [int]$BackendPort = 8097,
    [string]$LogPath,
    [switch]$Remove
)

$ErrorActionPreference = 'Stop'
$transcriptStarted = $false
$exitCode = 0

function Test-SmdFirewallRule {
    param(
        [Parameter(Mandatory = $true)]$Rule,
        [Parameter(Mandatory = $true)][string]$Direction,
        [Parameter(Mandatory = $true)][string]$Action,
        [Parameter(Mandatory = $true)][int]$Port
    )

    $portFilter = Get-NetFirewallPortFilter -AssociatedNetFirewallRule $Rule -ErrorAction Stop
    $addressFilter = Get-NetFirewallAddressFilter -AssociatedNetFirewallRule $Rule -ErrorAction Stop
    $localPorts = @($portFilter.LocalPort | ForEach-Object { [string]$_ })
    $remoteAddresses = @($addressFilter.RemoteAddress | ForEach-Object { [string]$_ })

    return (
        [string]$Rule.Enabled -eq 'True' -and
        [string]$Rule.Direction -eq $Direction -and
        [string]$Rule.Action -eq $Action -and
        [string]$Rule.Profile -eq 'Any' -and
        [string]$portFilter.Protocol -eq 'TCP' -and
        ($localPorts -contains [string]$Port) -and
        ($remoteAddresses -contains 'Any')
    )
}

try {
    if (-not [string]::IsNullOrWhiteSpace($LogPath)) {
        $logDirectory = Split-Path -Parent $LogPath
        if (-not [string]::IsNullOrWhiteSpace($logDirectory)) {
            New-Item -ItemType Directory -Path $logDirectory -Force | Out-Null
        }
        Start-Transcript -Path $LogPath -Append -Force | Out-Null
        $transcriptStarted = $true
        Write-Host "SMD Firewall-Helfer gestartet: $(Get-Date -Format o)"
        Write-Host "Client-Port=$ClientPort; Backend-Port=$BackendPort; Remove=$([bool]$Remove)"
    }

    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw 'Der Firewall-Helfer läuft nicht mit Administratorrechten. UAC wurde nicht bestätigt oder die Erhöhung ist fehlgeschlagen.'
    }

    if ($ClientPort -eq $BackendPort) {
        throw 'Gateway-Client-Port und Emby-Backend-Port dürfen nicht identisch sein.'
    }

    $allowName = 'SMDSearchGateway' + $ClientPort
    $blockName = 'SMDSearchGatewayBackend' + $BackendPort
    $legacyName = 'SMDSearchGateway18096'

    if ($Remove) {
        foreach ($ruleName in @($allowName, $blockName, $legacyName)) {
            $rules = @(Get-NetFirewallRule -Name $ruleName -ErrorAction SilentlyContinue)
            if ($rules.Count -gt 0) {
                $rules | Remove-NetFirewallRule -ErrorAction Stop
                Write-Host "Firewallregel entfernt: $ruleName" -ForegroundColor Green
            }
        }
        Write-Host 'SMD-Firewallregeln wurden entfernt.' -ForegroundColor Green
    }
    else {
        # Reconfigure existing named rules in place; this is idempotent and avoids
        # duplicate rules with stale profiles or address filters.
        $allow = Get-NetFirewallRule -Name $allowName -ErrorAction SilentlyContinue | Select-Object -First 1
        if (-not $allow) {
            New-NetFirewallRule -Name $allowName `
                -DisplayName "Smart Media Discovery – Clientzugang TCP $ClientPort (LAN + Remote)" `
                -Group 'Smart Media Discovery' `
                -Direction Inbound -Action Allow -Protocol TCP -LocalPort $ClientPort `
                -Profile Any -RemoteAddress Any -ErrorAction Stop | Out-Null
        }
        else {
            Set-NetFirewallRule -Name $allowName -Enabled True -Direction Inbound -Action Allow -Profile Any -ErrorAction Stop | Out-Null
            $filter = Get-NetFirewallPortFilter -AssociatedNetFirewallRule $allow -ErrorAction Stop
            Set-NetFirewallPortFilter -InputObject $filter -Protocol TCP -LocalPort $ClientPort -ErrorAction Stop | Out-Null
            $address = Get-NetFirewallAddressFilter -AssociatedNetFirewallRule $allow -ErrorAction Stop
            Set-NetFirewallAddressFilter -InputObject $address -RemoteAddress Any -ErrorAction Stop | Out-Null
        }

        $block = Get-NetFirewallRule -Name $blockName -ErrorAction SilentlyContinue | Select-Object -First 1
        if (-not $block) {
            New-NetFirewallRule -Name $blockName `
                -DisplayName "Smart Media Discovery – internes Emby-Backend TCP $BackendPort (Direktzugriff sperren)" `
                -Group 'Smart Media Discovery' `
                -Direction Inbound -Action Block -Protocol TCP -LocalPort $BackendPort `
                -Profile Any -RemoteAddress Any -ErrorAction Stop | Out-Null
        }
        else {
            Set-NetFirewallRule -Name $blockName -Enabled True -Direction Inbound -Action Block -Profile Any -ErrorAction Stop | Out-Null
            $filter = Get-NetFirewallPortFilter -AssociatedNetFirewallRule $block -ErrorAction Stop
            Set-NetFirewallPortFilter -InputObject $filter -Protocol TCP -LocalPort $BackendPort -ErrorAction Stop | Out-Null
            $address = Get-NetFirewallAddressFilter -AssociatedNetFirewallRule $block -ErrorAction Stop
            Set-NetFirewallAddressFilter -InputObject $address -RemoteAddress Any -ErrorAction Stop | Out-Null
        }

        $legacyRules = @(Get-NetFirewallRule -Name $legacyName -ErrorAction SilentlyContinue)
        if ($legacyRules.Count -gt 0) {
            $legacyRules | Remove-NetFirewallRule -ErrorAction Stop
            Write-Host 'Alte Testfreigabe TCP 18096 entfernt.' -ForegroundColor Gray
        }

        $allowVerified = Test-SmdFirewallRule -Rule (Get-NetFirewallRule -Name $allowName -ErrorAction Stop | Select-Object -First 1) -Direction 'Inbound' -Action 'Allow' -Port $ClientPort
        $blockVerified = Test-SmdFirewallRule -Rule (Get-NetFirewallRule -Name $blockName -ErrorAction Stop | Select-Object -First 1) -Direction 'Inbound' -Action 'Block' -Port $BackendPort
        if (-not $allowVerified) {
            throw "Die Allow-Regel für TCP $ClientPort wurde angelegt, besteht aber die anschließende Prüfung nicht (Profil Any, RemoteAddress Any, TCP, Inbound Allow)."
        }
        if (-not $blockVerified) {
            throw "Die Block-Regel für TCP $BackendPort wurde angelegt, besteht aber die anschließende Prüfung nicht (Profil Any, RemoteAddress Any, TCP, Inbound Block)."
        }

        Write-Host "Firewall OK: TCP $ClientPort für LAN-/Remote-Clients freigegeben (IPv4 + IPv6)." -ForegroundColor Green
        Write-Host "Firewall OK: TCP $BackendPort für eingehende Direktzugriffe gesperrt." -ForegroundColor Green
        Write-Host 'Firewall-Konfiguration für Smart Media Discovery 7.0.0.12 abgeschlossen.' -ForegroundColor Green
    }
}
catch {
    $exitCode = 1
    Write-Host 'FEHLER im SMD-Firewall-Helfer:' -ForegroundColor Red
    Write-Host $_.Exception.Message -ForegroundColor Red
    if (-not [string]::IsNullOrWhiteSpace($_.ScriptStackTrace)) {
        Write-Host $_.ScriptStackTrace -ForegroundColor DarkRed
    }
}
finally {
    if ($transcriptStarted) {
        try { Stop-Transcript | Out-Null } catch { }
    }
}

exit $exitCode
