function Copy-SmdReleaseLegalFiles {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)][string]$Root,
        [Parameter(Mandatory = $true)][string]$ReleaseDir,
        [string]$PackageStageDir
    )

    $ErrorActionPreference = 'Stop'
    $Root = (Resolve-Path -LiteralPath $Root).Path
    New-Item -ItemType Directory -Path $ReleaseDir -Force | Out-Null

    $requiredProjectFiles = @('LICENSE.md', 'THIRD-PARTY-NOTICES.md', 'INSTALLATIONSANLEITUNG.md')
    foreach ($name in $requiredProjectFiles) {
        $source = Join-Path $Root $name
        if (-not (Test-Path -LiteralPath $source -PathType Leaf)) {
            throw "Erforderliche Release-Rechts-/Dokumentationsdatei fehlt: $source"
        }
        Copy-Item -LiteralPath $source -Destination (Join-Path $ReleaseDir $name) -Force
    }

    $dotnetRoots = @()
    if ($env:DOTNET_ROOT) { $dotnetRoots += $env:DOTNET_ROOT }
    $dotnetCommand = Get-Command dotnet.exe -ErrorAction SilentlyContinue
    if (-not $dotnetCommand) { $dotnetCommand = Get-Command dotnet -ErrorAction SilentlyContinue }
    if ($dotnetCommand -and $dotnetCommand.Source) { $dotnetRoots += (Split-Path -Parent $dotnetCommand.Source) }
    if ($env:ProgramFiles) { $dotnetRoots += (Join-Path $env:ProgramFiles 'dotnet') }
    $dotnetRoots = @($dotnetRoots | Where-Object { $_ } | ForEach-Object { [IO.Path]::GetFullPath($_) } | Select-Object -Unique)

    $dotnetRoot = $null
    foreach ($candidate in $dotnetRoots) {
        if ((Test-Path -LiteralPath (Join-Path $candidate 'LICENSE.txt') -PathType Leaf) -and
            (Test-Path -LiteralPath (Join-Path $candidate 'ThirdPartyNotices.txt') -PathType Leaf)) {
            $dotnetRoot = $candidate
            break
        }
    }
    if (-not $dotnetRoot) {
        throw 'Die .NET-Lizenzdateien LICENSE.txt und ThirdPartyNotices.txt wurden im .NET-Installationsordner nicht gefunden. Das Release wird nicht ohne Runtime-Hinweise zusammengestellt.'
    }

    $targets = @((Join-Path $ReleaseDir 'ThirdPartyNotices\dotnet'))
    if ($PackageStageDir) { $targets += (Join-Path $PackageStageDir 'ThirdPartyNotices\dotnet') }
    foreach ($target in $targets) {
        New-Item -ItemType Directory -Path $target -Force | Out-Null
        Copy-Item -LiteralPath (Join-Path $dotnetRoot 'LICENSE.txt') -Destination (Join-Path $target 'LICENSE.txt') -Force
        Copy-Item -LiteralPath (Join-Path $dotnetRoot 'ThirdPartyNotices.txt') -Destination (Join-Path $target 'ThirdPartyNotices.txt') -Force
    }

    if ($PackageStageDir) {
        New-Item -ItemType Directory -Path $PackageStageDir -Force | Out-Null
        foreach ($name in $requiredProjectFiles) {
            Copy-Item -LiteralPath (Join-Path $Root $name) -Destination (Join-Path $PackageStageDir $name) -Force
        }
    }

    Write-Host 'Release-Dokumentation und Drittanbieter-Lizenzen wurden übernommen:' -ForegroundColor Green
    Write-Host "  $ReleaseDir" -ForegroundColor Gray
    if ($PackageStageDir) { Write-Host "  $PackageStageDir" -ForegroundColor Gray }
    Write-Host "  .NET-Herkunft: $dotnetRoot" -ForegroundColor Gray
}
