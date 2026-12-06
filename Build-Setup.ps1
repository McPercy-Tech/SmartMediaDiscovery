$ErrorActionPreference = 'Stop'
$Root = $PSScriptRoot
$SetupProject = Join-Path $Root 'setup\SMD.Setup\SMD.Setup.csproj'
$SetupPublishDir = Join-Path $Root 'setup\SMD.Setup\bin\Release\net10.0-windows\win-x64\publish'
$SetupPublishExe = Join-Path $SetupPublishDir 'SMD-Setup.exe'
$SetupOutputExe = Join-Path $Root 'SMD-Setup.exe'
$ReleaseDir = Join-Path $Root 'Release'
$LegacyReleaseSetupExe = Join-Path $ReleaseDir 'SMD-Setup.exe'

Write-Host 'SMD Setup – eigenständige Windows-x64-Anwendung bauen' -ForegroundColor Cyan
Write-Host 'Dieser Build verändert weder den SMD-Quellcode noch die Emby-Installation oder SMD-Package.zip.' -ForegroundColor Gray

if (-not [Environment]::Is64BitOperatingSystem) { throw 'Für SMD Setup ist Windows x64 erforderlich.' }
if (-not (Test-Path -LiteralPath $SetupProject -PathType Leaf)) { throw "Setup-Projekt fehlt: $SetupProject" }
$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
if (-not $dotnet) { throw 'dotnet wurde nicht gefunden. Bitte .NET SDK 10 oder neuer installieren.' }
$sdkLines = @(& dotnet --list-sdks)
$sdk10 = $false
foreach ($line in $sdkLines) {
    if ($line -match '^(\d+)\.') { if ([int]$Matches[1] -ge 10) { $sdk10 = $true; break } }
}
if (-not $sdk10) { throw 'Für SMD Setup wird .NET SDK 10 oder neuer benötigt.' }

Push-Location (Split-Path -Parent $SetupProject)
try {
    & dotnet publish $SetupProject -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o $SetupPublishDir
    if ($LASTEXITCODE -ne 0) { throw 'SMD Setup konnte nicht veröffentlicht werden.' }
}
finally { Pop-Location }

if (-not (Test-Path -LiteralPath $SetupPublishExe -PathType Leaf) -or (Get-Item -LiteralPath $SetupPublishExe).Length -le 0) {
    throw "SMD-Setup.exe fehlt nach dem Publish: $SetupPublishExe"
}
New-Item -ItemType Directory -Path $ReleaseDir -Force | Out-Null
Copy-Item -LiteralPath $SetupPublishExe -Destination $SetupOutputExe -Force
# Remove the previous, confusing location so there is one obvious Setup executable.
if (Test-Path -LiteralPath $LegacyReleaseSetupExe -PathType Leaf) {
    Remove-Item -LiteralPath $LegacyReleaseSetupExe -Force
}
$LegalHelper = Join-Path $Root 'scripts\Copy-ReleaseLegalFiles.ps1'
if (-not (Test-Path -LiteralPath $LegalHelper -PathType Leaf)) { throw "Release-Rechtstext-Helfer fehlt: $LegalHelper" }
. $LegalHelper
Copy-SmdReleaseLegalFiles -Root $Root -ReleaseDir $ReleaseDir
Write-Host ''
Write-Host 'Setup-Programm erstellt:' -ForegroundColor Green
Write-Host $SetupOutputExe -ForegroundColor Gray
Write-Host 'Die SMD-Package.zip wird separat im Unterordner Release erstellt. Das Setup findet sie dort automatisch; für eine Weitergabe können EXE und ZIP auch nebeneinander liegen.' -ForegroundColor Yellow
