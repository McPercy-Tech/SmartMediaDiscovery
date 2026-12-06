param(
    [ValidateRange(1024, 65535)]
    [int]$BackendPort = 8097
)
$ErrorActionPreference = 'Stop'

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

Write-Host "SMD 7.0.0.1 – Laufzeitprüfung des Artwork-Endpunkts" -ForegroundColor Cyan
Write-Host "Ziel: $BaseUrl`n"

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
    Write-Host 'Alle 20 SMD-Artwork-Assets werden vom laufenden Emby-Endpunkt als PNG ausgeliefert.' -ForegroundColor Green
    exit 0
}
Write-Host 'Der Endpunkt ist noch nicht vollständig funktionsfähig. Bitte Emby-Log prüfen.' -ForegroundColor Red
exit 1
