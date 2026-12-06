[CmdletBinding()]
param(
    [string]$ServerUrl = 'http://127.0.0.1:8096',
    [string]$Term
)

$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($Term)) {
    $Term = Read-Host 'Film suchen (mindestens 2 Zeichen)'
}
$Term = $Term.Trim()
if ($Term.Length -lt 2) { throw 'Bitte mindestens zwei Zeichen eingeben.' }
if ($Term.Length -gt 100) { throw 'Der Suchbegriff darf höchstens 100 Zeichen lang sein.' }

$SecureToken = Read-Host 'Emby-API-Schlüssel oder Benutzertoken (Eingabe bleibt verborgen)' -AsSecureString
$TokenPointer = [IntPtr]::Zero
try {
    $TokenPointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($SecureToken)
    $Token = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($TokenPointer)
    $Base = $ServerUrl.Trim().TrimEnd('/')
    $EncodedTerm = [Uri]::EscapeDataString($Term)
    $Uri = "$Base/emby/SMD/Radarr/Search?Term=$EncodedTerm"
    Write-Host ''
    Write-Host "Radarr-Suche für '$Term' wird ausgeführt ..." -ForegroundColor Cyan
    $Result = Invoke-RestMethod -Method Get -Uri $Uri -Headers @{ 'X-Emby-Token' = $Token } -TimeoutSec 45

    Write-Host "Treffer: $($Result.ResultCount)" -ForegroundColor Green
    Write-Host "SearchId: $($Result.SearchId)" -ForegroundColor Gray
    if ($Result.ChannelRefreshTriggered) {
        Write-Host 'Emby hat den SMD-Filme-Einstieg gezielt aktualisiert.' -ForegroundColor Green
    }
    elseif ($Result.ChannelRefreshError) {
        Write-Warning "Automatische Aktualisierung fehlgeschlagen: $($Result.ChannelRefreshError)"
        Write-Host 'Bitte in Emby anschließend den SMD-Kanal manuell aktualisieren.' -ForegroundColor Yellow
    }
    foreach ($Movie in $Result.Results) {
        $YearText = if ($Movie.Year -gt 0) { " ($($Movie.Year))" } else { '' }
        Write-Host (" - {0}{1} | TMDb={2} | IMDb={3}" -f $Movie.Title, $YearText, $Movie.TmdbId, $Movie.ImdbId)
    }
    Write-Host ''
    Write-Host 'Öffne nun in Emby: Smart Media Discovery > Filme > Radarr-Suche.' -ForegroundColor Cyan
}
finally {
    if ($TokenPointer -ne [IntPtr]::Zero) {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($TokenPointer)
    }
    $Token = $null
}
