[CmdletBinding()]
param(
    [int]$BackendPort = 0,
    [int]$ClientPort = 0,
    [string]$ProgramDataFolder
)

$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($ProgramDataFolder)) {
    $ProgramDataFolder = Join-Path $env:APPDATA 'Emby-Server\programdata'
}

$PortFile = Join-Path (Join-Path $ProgramDataFolder 'SmartMediaDiscovery') 'gateway-ports.json'
if (Test-Path -LiteralPath $PortFile -PathType Leaf) {
    $PortSettings = Get-Content -LiteralPath $PortFile -Raw | ConvertFrom-Json
    if ($BackendPort -eq 0) { $BackendPort = [int]$PortSettings.BackendPort }
    if ($ClientPort -eq 0) { $ClientPort = [int]$PortSettings.ClientPort }
}
elseif ($BackendPort -eq 0) {
    throw "Dynamische Portdatei wurde nicht gefunden: $PortFile. Alternativ -BackendPort manuell angeben."
}
if ($BackendPort -lt 1024 -or $BackendPort -gt 65535) {
    throw "Ungültiger Backend-Port: $BackendPort"
}

$BaseUrl = "http://127.0.0.1:$BackendPort/emby/SMD/Artwork/"
$Assets = @(
    'nav-filme.png',
    'nav-serien.png',
    'nav-filme-serien.png',
    'nav-musik.png',
    'nav-benachrichtigungen.png',
    'nav-suche.png',
    'nav-sonstige-listen.png',
    'nav-mdblist.png',
    'about-smd.png',
    'smd-fallback-poster.png',
    'smd-fallback-photo.png',
    'help-settings.png',
    'help-movies.png',
    'help-series.png',
    'help-music.png',
    'help-mixed.png',
    'help-global-search.png',
    'help-notifications.png',
    'help-technical.png',
    'help-sources.png'
)
$ExpectedPngSignature = [byte[]](137, 80, 78, 71, 13, 10, 26, 10)
$Passed = 0
$Failed = 0

Write-Host 'SMD 7.0.0.2 – Laufzeitprüfung des Gateways und der 20 Artwork-Endpunkte' -ForegroundColor Cyan
Write-Host "Dynamischer Gateway-Client-Port: $(if ($ClientPort -ge 1024 -and $ClientPort -le 65535) { $ClientPort } else { 'nicht angegeben' })"
Write-Host "Dynamischer Emby-Backend-Port: $BackendPort"
Write-Host "Artwork-Ziel: $BaseUrl`n"

if ($ClientPort -ge 1024 -and $ClientPort -le 65535) {
    $HealthResponse = $null
    $HealthReader = $null
    try {
        $HealthUri = "http://127.0.0.1:$ClientPort/__smdgateway/health"
        $HealthRequest = [System.Net.HttpWebRequest]::Create($HealthUri)
        $HealthRequest.Method = 'GET'
        $HealthRequest.Timeout = 8000
        $HealthRequest.ReadWriteTimeout = 8000
        $HealthResponse = [System.Net.HttpWebResponse]$HealthRequest.GetResponse()
        $HealthReader = New-Object System.IO.StreamReader($HealthResponse.GetResponseStream())
        $HealthPayload = $HealthReader.ReadToEnd() | ConvertFrom-Json
        if ([int]$HealthResponse.StatusCode -eq 200 -and $HealthPayload.Status -eq 'ok' -and $HealthPayload.Component -eq 'SMD.SearchGateway') {
            $Passed++
            Write-Host "OK   Gateway-Health | HTTP 200 | ClientPort $ClientPort" -ForegroundColor Green
        }
        else {
            $Failed++
            Write-Host "FEHLER Gateway-Health | unerwartete Antwort auf Port $ClientPort" -ForegroundColor Red
        }
    }
    catch {
        $Failed++
        Write-Host "FEHLER Gateway-Health | Port $ClientPort | $($_.Exception.Message)" -ForegroundColor Red
    }
    finally {
        if ($HealthReader) { $HealthReader.Dispose() }
        if ($HealthResponse) { $HealthResponse.Close() }
    }
}
else {
    Write-Warning 'Gateway-Health wurde übersprungen; die ClientPort-Angabe fehlt. Bei regulärer Installation gateway-ports.json prüfen.'
}

foreach ($Asset in $Assets) {
    $Response = $null
    $Stream = $null
    try {
        $Uri = $BaseUrl + [Uri]::EscapeDataString($Asset) + '?v=610'
        $Request = [System.Net.HttpWebRequest]::Create($Uri)
        $Request.Method = 'GET'
        $Request.Timeout = 8000
        $Request.ReadWriteTimeout = 8000
        $Request.AllowAutoRedirect = $false
        $Response = [System.Net.HttpWebResponse]$Request.GetResponse()
        $Stream = $Response.GetResponseStream()
        $Signature = New-Object byte[] 8
        $Read = $Stream.Read($Signature, 0, 8)
        $SignatureOk = ($Read -eq 8)
        if ($SignatureOk) {
            for ($Index = 0; $Index -lt 8; $Index++) {
                if ($Signature[$Index] -ne $ExpectedPngSignature[$Index]) {
                    $SignatureOk = $false
                    break
                }
            }
        }
        $ContentTypeOk = $Response.ContentType -match '^image/png(?:;|$)'
        $StatusOk = ([int]$Response.StatusCode -eq 200)
        if ($StatusOk -and $ContentTypeOk -and $SignatureOk) {
            $Passed++
            Write-Host ("OK   {0} | HTTP {1} | {2} | PNG-Signatur gültig" -f $Asset, [int]$Response.StatusCode, $Response.ContentType) -ForegroundColor Green
        }
        else {
            $Failed++
            Write-Host ("FEHLER {0} | HTTP {1} | {2} | PNG-Signatur={3}" -f $Asset, [int]$Response.StatusCode, $Response.ContentType, $SignatureOk) -ForegroundColor Red
        }
    }
    catch {
        $Failed++
        $Status = 'keine HTTP-Antwort'
        if ($_.Exception -is [System.Net.WebException] -and $_.Exception.Response -is [System.Net.HttpWebResponse]) {
            $WebResponse = [System.Net.HttpWebResponse]$_.Exception.Response
            $Status = 'HTTP ' + [int]$WebResponse.StatusCode
            $WebResponse.Close()
        }
        Write-Host ("FEHLER {0} | {1} | {2}" -f $Asset, $Status, $_.Exception.Message) -ForegroundColor Red
    }
    finally {
        if ($Stream) { $Stream.Dispose() }
        if ($Response) { $Response.Close() }
    }
}

Write-Host "`nErgebnis: $Passed bestanden | $Failed fehlgeschlagen"
if ($Failed -eq 0) {
    Write-Host 'Alle geprüften SMD-Artwork-Assets werden vom laufenden Emby-Backend als PNG ausgeliefert.' -ForegroundColor Green
    exit 0
}
Write-Host 'Der Endpunkt ist noch nicht vollständig funktionsfähig. Bitte Emby-Log prüfen.' -ForegroundColor Red
exit 1
