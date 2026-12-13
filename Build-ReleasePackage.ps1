$ErrorActionPreference = 'Stop'
$Root = $PSScriptRoot
$PluginProject = Join-Path $Root 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscovery.ChannelPoC.csproj'
if (-not (Test-Path -LiteralPath $PluginProject -PathType Leaf)) {
    throw "Plugin-Projektdatei fehlt: $PluginProject"
}
$PluginProjectXml = New-Object System.Xml.XmlDocument
$PluginProjectXml.Load($PluginProject)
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
$PluginOutputDir = Join-Path $Root 'src\SmartMediaDiscovery.ChannelPoC\bin\Release\netstandard2.0'
$PluginDll = Join-Path $PluginOutputDir 'SmartMediaDiscovery.ChannelPoC.dll'
$ManagedSkia = Join-Path $PluginOutputDir 'SkiaSharp.dll'
$GatewayProject = Join-Path $Root 'gateway\SMD.SearchGateway\SMD.SearchGateway.csproj'
$GatewayPublishDir = Join-Path $Root 'gateway\SMD.SearchGateway\bin\Release\net10.0\win-x64\publish'
$GatewayExe = Join-Path $GatewayPublishDir 'SMD.SearchGateway.exe'
$ReleaseDir = Join-Path $Root 'Release'
$StageDir = Join-Path $ReleaseDir 'SMD-Package-Staging'
$PackageZip = Join-Path $ReleaseDir 'SMD-Package.zip'
$NativeRelative = 'skiasharp.nativeassets.win32\2.88.9\runtimes\win-x64\native\libSkiaSharp.dll'

function Invoke-DotNet {
    param([string[]]$Arguments, [string]$FailureMessage)
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) { throw $FailureMessage }
}

function Test-NativeLibraryX64 {
    param([Parameter(Mandatory = $true)][string]$Path)
    $stream = [System.IO.File]::OpenRead($Path)
    $reader = $null
    try {
        $reader = [System.IO.BinaryReader]::new($stream)
        if ($reader.ReadUInt16() -ne 0x5A4D) { throw "Keine gültige PE-Datei: $Path" }
        $stream.Position = 0x3C
        $peOffset = $reader.ReadInt32()
        if ($peOffset -lt 64 -or $peOffset -gt ($stream.Length - 6)) { throw "Ungültiger PE-Header: $Path" }
        $stream.Position = $peOffset
        if ($reader.ReadUInt32() -ne 0x00004550) { throw "PE-Signatur fehlt: $Path" }
        $machine = $reader.ReadUInt16()
        if ($machine -ne 0x8664) { throw ("Native Skia-Datei ist nicht Windows x64 (PE Machine=0x{0:X4}): {1}" -f $machine, $Path) }
    }
    finally {
        if ($reader) { $reader.Dispose() } else { $stream.Dispose() }
    }
}

Write-Host ''
Write-Host "Smart Media Discovery $ProductVersion – Release-Paket erstellen" -ForegroundColor Cyan
Write-Host 'Dieser Vorgang baut die Komponenten und erstellt ein Installationspaket. Er installiert nichts in Emby.' -ForegroundColor Gray
Write-Host ''

if (-not [Environment]::Is64BitOperatingSystem) { throw 'Für dieses Release ist Windows x64 erforderlich.' }
if (-not (Test-Path -LiteralPath $PluginProject -PathType Leaf)) { throw "Plugin-Projekt fehlt: $PluginProject" }
if (-not (Test-Path -LiteralPath $GatewayProject -PathType Leaf)) { throw "Gateway-Projekt fehlt: $GatewayProject" }

$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
if (-not $dotnet) { throw 'dotnet wurde nicht gefunden. Für die Release-Erstellung .NET SDK 10 oder neuer installieren.' }
$sdkLines = @(& dotnet --list-sdks)
$sdk10 = $false
foreach ($line in $sdkLines) {
    if ($line -match '^(\d+)\.') {
        if ([int]$Matches[1] -ge 10) { $sdk10 = $true; break }
    }
}
if (-not $sdk10) { throw 'Für Plugin und Gateway wird .NET SDK 10 oder neuer benötigt.' }

Write-Host '[1/4] Plugin wiederherstellen und kompilieren ...' -ForegroundColor Cyan
Push-Location (Split-Path -Parent $PluginProject)
try {
    Invoke-DotNet -Arguments @('restore', $PluginProject) -FailureMessage 'Plugin-NuGet-Wiederherstellung fehlgeschlagen.'
    Invoke-DotNet -Arguments @('build', $PluginProject, '-c', 'Release', '--no-restore') -FailureMessage 'Plugin-Build fehlgeschlagen.'
}
finally { Pop-Location }

Write-Host '[2/4] Gateway für Windows x64 veröffentlichen ...' -ForegroundColor Cyan
Push-Location (Split-Path -Parent $GatewayProject)
try {
    Invoke-DotNet -Arguments @('publish', $GatewayProject, '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true', '-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:EnableCompressionInSingleFile=true', '-o', $GatewayPublishDir) -FailureMessage 'Gateway-Publish fehlgeschlagen.'
}
finally { Pop-Location }

Write-Host '[3/4] Buildausgaben und Versionen prüfen ...' -ForegroundColor Cyan
foreach ($file in @($PluginDll, $ManagedSkia, $GatewayExe, (Join-Path $GatewayPublishDir 'appsettings.json'))) {
    if (-not (Test-Path -LiteralPath $file -PathType Leaf) -or (Get-Item -LiteralPath $file).Length -le 0) { throw "Erforderliche Builddatei fehlt oder ist leer: $file" }
}
$assemblyVersion = [System.Reflection.AssemblyName]::GetAssemblyName($PluginDll).Version.ToString()
if ($assemblyVersion -ne $PluginAssemblyVersion) { throw "Plugin-Assemblyversion $assemblyVersion stimmt nicht mit $PluginAssemblyVersion überein." }

if ([string]::IsNullOrWhiteSpace($env:NUGET_PACKAGES)) { $nugetRoot = Join-Path $env:USERPROFILE '.nuget\packages' } else { $nugetRoot = $env:NUGET_PACKAGES }
$nativeDll = Join-Path $PluginOutputDir 'runtimes\win-x64\native\libSkiaSharp.dll'
if (-not (Test-Path -LiteralPath $nativeDll -PathType Leaf)) { $nativeDll = Join-Path $nugetRoot $NativeRelative }
if (-not (Test-Path -LiteralPath $nativeDll -PathType Leaf)) { throw 'Native x64-Skia-Bibliothek wurde nicht gefunden.' }
Test-NativeLibraryX64 -Path $nativeDll

Write-Host '[4/4] Austauschbares SMD-Paket mit Manifest und Prüfsummen erstellen ...' -ForegroundColor Cyan
if (Test-Path -LiteralPath $StageDir) { Remove-Item -LiteralPath $StageDir -Recurse -Force }
New-Item -ItemType Directory -Path $StageDir -Force | Out-Null
$payload = Join-Path $StageDir 'payload'
$pluginPayload = Join-Path $payload 'plugin'
$nativePayload = Join-Path $payload 'native\x64'
$gatewayPayload = Join-Path $payload 'gateway'
New-Item -ItemType Directory -Path $pluginPayload, $nativePayload, $gatewayPayload -Force | Out-Null
Copy-Item -LiteralPath $PluginDll -Destination (Join-Path $pluginPayload 'SmartMediaDiscovery.ChannelPoC.dll') -Force
Copy-Item -LiteralPath $ManagedSkia -Destination (Join-Path $pluginPayload 'SkiaSharp.dll') -Force
Copy-Item -LiteralPath $nativeDll -Destination (Join-Path $nativePayload 'libSkiaSharp.dll') -Force

# Copy the published Gateway tree file-by-file. This avoids wildcard-copy edge cases
# and preserves the exact relative layout expected by the package manifest.
$gatewaySourceRoot = (Resolve-Path -LiteralPath $GatewayPublishDir).Path.TrimEnd('\')
$gatewayFiles = @(Get-ChildItem -LiteralPath $gatewaySourceRoot -File -Recurse)
if ($gatewayFiles.Count -eq 0) { throw "Gateway-Publish-Verzeichnis ist leer: $gatewaySourceRoot" }
foreach ($gatewayFile in $gatewayFiles) {
    $relativeGatewayPath = $gatewayFile.FullName.Substring($gatewaySourceRoot.Length).TrimStart('\')
    $destinationGatewayFile = Join-Path $gatewayPayload $relativeGatewayPath
    $destinationGatewayDirectory = Split-Path -Parent $destinationGatewayFile
    New-Item -ItemType Directory -Path $destinationGatewayDirectory -Force | Out-Null
    Copy-Item -LiteralPath $gatewayFile.FullName -Destination $destinationGatewayFile -Force
}

$stagedAppSettings = Join-Path $gatewayPayload 'appsettings.json'
if (-not (Test-Path -LiteralPath $stagedAppSettings -PathType Leaf)) {
    throw "Gateway-Konfigurationsdatei wurde nicht in das Paket-Staging übernommen: $stagedAppSettings"
}

$files = @(Get-ChildItem -LiteralPath $payload -File -Recurse | Sort-Object FullName | ForEach-Object {
    $relative = $_.FullName.Substring($StageDir.Length + 1).Replace('\', '/')
    [ordered]@{
        path = $relative
        length = [long]$_.Length
        sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    }
})
$manifest = [ordered]@{
    schemaVersion = 1
    product = 'Smart Media Discovery'
    productVersion = $ProductVersion
    pluginAssemblyVersion = $PluginAssemblyVersion
    architecture = 'win-x64'
    minimumEmbyVersion = '4.10.0.0'
    gatewayVersion = '0.9.0'
    files = $files
}
$manifestPath = Join-Path $StageDir 'manifest.json'
$manifestJson = $manifest | ConvertTo-Json -Depth 6
[System.IO.File]::WriteAllText($manifestPath, $manifestJson, [System.Text.UTF8Encoding]::new($false))

# Add project and .NET runtime license notices beside the manifest (outside the runtime payload).
# The setup validator intentionally validates payload files from the manifest and permits these root notices.
$LegalHelper = Join-Path $Root 'scripts\Copy-ReleaseLegalFiles.ps1'
if (-not (Test-Path -LiteralPath $LegalHelper -PathType Leaf)) { throw "Release-Rechtstext-Helfer fehlt: $LegalHelper" }
. $LegalHelper
Copy-SmdReleaseLegalFiles -Root $Root -ReleaseDir $ReleaseDir -PackageStageDir $StageDir

if (Test-Path -LiteralPath $PackageZip) { Remove-Item -LiteralPath $PackageZip -Force }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($StageDir, $PackageZip, [System.IO.Compression.CompressionLevel]::Optimal, $false)

# Validate the actual ZIP archive (not only the staging folder) before reporting success.
# Windows PowerShell 5.1 / .NET Framework can expose ZIP entry names with backslashes,
# while the package manifest deliberately stores canonical forward-slash paths.
# Normalize both sides before looking up entries instead of using ZipArchive.GetEntry()
# with an exact string comparison.
$zipCheck = [System.IO.Compression.ZipFile]::OpenRead($PackageZip)
try {
    $zipEntriesByPath = @{}
    foreach ($zipEntry in $zipCheck.Entries) {
        $normalizedEntryPath = ([string]$zipEntry.FullName).Replace('\', '/').TrimStart('/')
        if ([string]::IsNullOrWhiteSpace($normalizedEntryPath)) { continue }

        if ($zipEntriesByPath.ContainsKey($normalizedEntryPath)) {
            throw "Das ZIP enthält nach Pfadnormalisierung einen doppelten Eintrag: $normalizedEntryPath"
        }
        $zipEntriesByPath[$normalizedEntryPath] = $zipEntry
    }

    foreach ($file in $files) {
        $expectedPath = ([string]$file.path).Replace('\', '/').TrimStart('/')
        if (-not $zipEntriesByPath.ContainsKey($expectedPath)) {
            $expectedLeaf = $expectedPath.Substring($expectedPath.LastIndexOf('/') + 1)
            $sameNameEntries = @($zipCheck.Entries | Where-Object {
                $candidatePath = ([string]$_.FullName).Replace('\', '/').TrimStart('/')
                $candidateLeaf = $candidatePath.Substring($candidatePath.LastIndexOf('/') + 1)
                [string]::Equals($candidateLeaf, $expectedLeaf, [System.StringComparison]::OrdinalIgnoreCase)
            } | ForEach-Object { $_.FullName })
            $detail = if ($sameNameEntries.Count -gt 0) { ' Gefundene gleichnamige Einträge: ' + ($sameNameEntries -join ', ') } else { '' }
            throw "Erstelltes ZIP ist unvollständig; Eintrag fehlt: $expectedPath.$detail"
        }

        $entry = $zipEntriesByPath[$expectedPath]
        if ([long]$entry.Length -ne [long]$file.length) {
            throw "Erstelltes ZIP enthält eine abweichende Dateigröße: $expectedPath"
        }
    }
}
finally {
    $zipCheck.Dispose()
}

# The installer executable is built separately and deliberately not touched here.

if (Test-Path -LiteralPath $StageDir) { Remove-Item -LiteralPath $StageDir -Recurse -Force }

Write-Host ''
Write-Host 'Release-Paket erstellt:' -ForegroundColor Green
Write-Host "  $PackageZip" -ForegroundColor Gray
if (Test-Path -LiteralPath (Join-Path $Root 'SMD-Setup.exe')) {
    Write-Host ("  " + (Join-Path $Root 'SMD-Setup.exe')) -ForegroundColor Gray
    Write-Host 'SMD-Setup.exe liegt im Projekt-Hauptverzeichnis und wurde von diesem Skript nicht verändert.' -ForegroundColor Gray
}
else {
    Write-Host 'SMD-Setup.exe fehlt im Projekt-Hauptverzeichnis. Einmalig oder nach Setup-Änderungen Build-Setup.ps1 ausführen.' -ForegroundColor Yellow
}
Write-Host 'Rechtstexte, Drittanbieter-Hinweise und .NET-Runtime-Notices wurden in Release und Paket aufgenommen.' -ForegroundColor Green
Write-Host 'Hinweis: Build- und Laufzeittests der veröffentlichten Setup-Version bleiben Voraussetzung für die Freigabe.' -ForegroundColor Yellow
