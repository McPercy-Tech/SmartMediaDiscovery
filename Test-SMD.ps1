[CmdletBinding()]
param(
    [switch]$Build,
    [switch]$Live
)

# Smart Media Discovery - zentrale, versionsneutrale Entwicklerpruefung
# Kompatibel mit Windows PowerShell 5.1 und PowerShell 7.
# Standardlauf ist read-only. -Build kompiliert, -Live prueft ein laufendes Emby/SMD.

$ErrorActionPreference = 'Stop'
$Root = $PSScriptRoot
$script:Passed = 0
$script:Failed = 0
$script:Skipped = 0
$script:TextCache = @{}

function Write-Section([string]$Title) {
    Write-Host ''
    Write-Host ('--- ' + $Title + ' ---') -ForegroundColor Cyan
}

function Invoke-SmdCheck {
    param(
        [Parameter(Mandatory = $true)][string]$Name,
        [Parameter(Mandatory = $true)][scriptblock]$Action,
        [string]$Detail = ''
    )

    try {
        $Result = [bool](& $Action)
        if ($Result) {
            $script:Passed++
            Write-Host ('OK      ' + $Name + $(if ($Detail) { ' - ' + $Detail } else { '' })) -ForegroundColor Green
        }
        else {
            $script:Failed++
            Write-Host ('FEHLER  ' + $Name + $(if ($Detail) { ' - ' + $Detail } else { '' })) -ForegroundColor Red
        }
    }
    catch {
        $script:Failed++
        Write-Host ('FEHLER  ' + $Name + ' - ' + $_.Exception.Message) -ForegroundColor Red
    }
}

function Write-SmdSkip([string]$Name, [string]$Reason) {
    $script:Skipped++
    Write-Host ('SKIP    ' + $Name + ' - ' + $Reason) -ForegroundColor Yellow
}

function Get-SmdText([string]$RelativePath) {
    if (-not $script:TextCache.ContainsKey($RelativePath)) {
        $Path = Join-Path $Root $RelativePath
        if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
            throw ('Datei fehlt: ' + $RelativePath)
        }
        $script:TextCache[$RelativePath] = [System.IO.File]::ReadAllText($Path, [System.Text.Encoding]::UTF8)
    }
    return [string]$script:TextCache[$RelativePath]
}

function Test-SmdContains([string]$Text, [string]$Pattern) {
    return [regex]::IsMatch($Text, $Pattern, [System.Text.RegularExpressions.RegexOptions]::CultureInvariant)
}

function Get-SmdAssignment([string]$Text, [string]$VariableName) {
    $Pattern = '(?m)^\s*\$' + [regex]::Escape($VariableName) + '\s*=\s*["''](?<value>[^"''\r\n]+)["'']'
    $Match = [regex]::Match($Text, $Pattern)
    if ($Match.Success) { return $Match.Groups['value'].Value.Trim() }
    return ''
}

function Get-SmdProjectValue([xml]$Project, [string]$ElementName) {
    $Node = $Project.SelectSingleNode('/Project/PropertyGroup/' + $ElementName)
    if ($Node) { return $Node.InnerText.Trim() }
    return ''
}

Write-Host ''
Write-Host '============================================' -ForegroundColor DarkCyan
Write-Host ' Smart Media Discovery - zentrale Test-SMD' -ForegroundColor Cyan
Write-Host '============================================' -ForegroundColor DarkCyan
Write-Host ('Projektordner: ' + $Root) -ForegroundColor Gray
Write-Host 'Standardlauf: read-only. Keine Emby-Konfiguration und keine Installation werden veraendert.' -ForegroundColor Gray
Write-Host ('Optionen: Build=' + [bool]$Build + ' | Live=' + [bool]$Live) -ForegroundColor Gray

# ---------------------------------------------------------------------------
# 1. Umgebung und Quelldateien
# ---------------------------------------------------------------------------
Write-Section '1/7 - Umgebung und Quelldateien'

Invoke-SmdCheck 'Windows PowerShell 5.1 oder neuer' {
    return ($PSVersionTable.PSVersion -ge [version]'5.1')
} ('Aktuelle Version: ' + $PSVersionTable.PSVersion)

Invoke-SmdCheck 'Windows x64' {
    return ([Environment]::Is64BitOperatingSystem -and [Environment]::OSVersion.Platform -eq [System.PlatformID]::Win32NT)
} 'Emby-Zielsystem und Setup benoetigen Windows x64.'

$RequiredFiles = @(
    'README.md',
    'CHANGELOG.md',
    'TESTSTATUS.md',
    'REGRESSION-TESTS.md',
    'PACKAGE-MANIFEST.md',
    'VERSION.txt',
    'PACKAGE-VERSION.txt',
    'LICENSE.md',
    'THIRD-PARTY-NOTICES.md',
    'INSTALLATIONSANLEITUNG.md',
    'SETUP-ARCHITEKTUR.md',
    '01_Test.bat',
    '02_Install.bat',
    '03_Log.bat',
    'Test-SMD.ps1',
    'Build-And-Install.ps1',
    'Build-ReleasePackage.ps1',
    'Build-Setup.ps1',
    'Uninstall.ps1',
    'Upload-EmbyLog.ps1',
    'scripts\Copy-ReleaseLegalFiles.ps1',
    'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscovery.ChannelPoC.csproj',
    'src\SmartMediaDiscovery.ChannelPoC\Plugin.cs',
    'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscoveryChannel.cs',
    'src\SmartMediaDiscovery.ChannelPoC\MDBListPagination.cs',
    'tests\MDBListPagination.Tests\MDBListPagination.Tests.csproj',
    'tests\MDBListPagination.Tests\Program.cs',
    'src\SmartMediaDiscovery.ChannelPoC\ChannelItemModifiedDateStore.cs',
    'src\SmartMediaDiscovery.ChannelPoC\SmdArtworkUrls.cs',
    'src\SmartMediaDiscovery.ChannelPoC\RadarrSearchResultStore.cs',
    'gateway\SMD.SearchGateway\SMD.SearchGateway.csproj',
    'gateway\SMD.SearchGateway\Program.cs',
    'gateway\SMD.SearchGateway\SearchInterceptor.cs',
    'setup\SMD.Setup\SMD.Setup.csproj',
    'setup\SMD.Setup\MainForm.cs',
    'setup\SMD.Setup\InstallerEngine.cs',
    'setup\SMD.Setup\InstallerModels.cs',
    'setup\SMD.Setup\FirewallManager.cs',
    'setup\SMD.Setup\PackageValidator.cs',
    'setup\SMD.Setup\PackageManifest.cs',
    'setup\SMD.Setup\FirewallConsentForm.cs',
    'setup\SMD.Setup\UninstallOptionsForm.cs',
    'Docs\01-Einstellungen.md',
    'Docs\02-Filme.md',
    'Docs\03-Serien.md',
    'Docs\04-Globale-Suche.md',
    'Docs\06-Technische-Hinweise.md',
    'Docs\10-Setup-und-Sicherheit.md'
)
$MissingFiles = @()
foreach ($RelativePath in $RequiredFiles) {
    $FullPath = Join-Path $Root $RelativePath
    if (-not (Test-Path -LiteralPath $FullPath -PathType Leaf)) { $MissingFiles += $RelativePath }
}
Invoke-SmdCheck 'Quellpaket ist vollstaendig' { return ($MissingFiles.Count -eq 0) } $(if ($MissingFiles.Count -eq 0) {
    $RequiredFiles.Count.ToString() + ' zentrale Dateien vorhanden'
}
else {
    'Fehlend: ' + ($MissingFiles -join ', ')
})

$LogUploadScriptText = Get-SmdText 'Upload-EmbyLog.ps1'
$LogBatchText = Get-SmdText '03_Log.bat'

Invoke-SmdCheck 'Emby-Logupload ist unabhaengig vom lokalen Git-Synchronisationsstand' {
    return (
        (Test-SmdContains $LogUploadScriptText 'branch --show-current') -and
        (Test-SmdContains $LogUploadScriptText 'check-ref-format --branch \$Branch') -and
        (Test-SmdContains $LogUploadScriptText 'refs/remotes/origin/\$Branch') -and
        (Test-SmdContains $LogUploadScriptText 'GIT_INDEX_FILE') -and
        (Test-SmdContains $LogUploadScriptText 'commit-tree') -and
        (Test-SmdContains $LogUploadScriptText 'push origin') -and
        -not (Test-SmdContains $LogUploadScriptText 'HEAD:refs/heads/\$Branch') -and
        -not (Test-SmdContains $LogUploadScriptText 'diff --cached --quiet') -and
        -not (Test-SmdContains $LogUploadScriptText 'Lokaler Branch .*unterscheiden sich') -and
        -not (Test-SmdContains $LogUploadScriptText 'Pruefe, ob der lokale Stand mit GitHub synchronisiert ist') -and
        -not (Test-SmdContains $LogUploadScriptText 'origin/main')
    )
} 'Ein isolierter Commit auf Basis des GitHub-Zielbranchs uebertraegt nur das Log; lokale Aenderungen bleiben unberuehrt.'

Invoke-SmdCheck 'Logupload veraendert das lokale Arbeitsverzeichnis nicht' {
    return (
        (Test-SmdContains $LogUploadScriptText 'hash-object -w') -and
        (Test-SmdContains $LogUploadScriptText 'update-index') -and
        (Test-SmdContains $LogUploadScriptText '--cacheinfo') -and
        -not (Test-SmdContains $LogUploadScriptText 'Copy-Item') -and
        -not (Test-SmdContains $LogUploadScriptText 'git add')
    )
} 'Die Emby-Originaldatei wird direkt als Git-Blob verwendet und nur im temporaeren Index eingetragen; der lokale Logs-Pfad wird nicht beschrieben.'

Invoke-SmdCheck 'Git-Push-Ausgabe ist PowerShell-5.1-sicher' {
    return (
        (Test-SmdContains $LogUploadScriptText 'System.Diagnostics.ProcessStartInfo') -and
        (Test-SmdContains $LogUploadScriptText 'RedirectStandardOutput') -and
        (Test-SmdContains $LogUploadScriptText 'RedirectStandardError') -and
        (Test-SmdContains $LogUploadScriptText 'ReadToEndAsync') -and
        (Test-SmdContains $LogUploadScriptText '\$PushExitCode = \$PushProcess.ExitCode') -and
        -not (Test-SmdContains $LogUploadScriptText '2>&1') -and
        -not (Test-SmdContains $LogUploadScriptText '& \$script:GitExe -C \$Root push')
    )
} 'Git wird direkt ueber System.Diagnostics.Process ausgefuehrt; beide Ausgabestroeme werden ohne PowerShell-NativeCommandError gelesen und der echte Prozess-Exitcode entscheidet ueber Erfolg.'
Invoke-SmdCheck '03_Log.bat erklaert den unabhängigen Log-Upload' {
    return (
        (Test-SmdContains $LogBatchText 'unabhaengig vom lokalen Git-Synchronisationsstand') -and
        (Test-SmdContains $LogBatchText 'Lokale Projektänderungen bleiben unangetastet')
    )
} 'Der Hinweis entspricht dem tatsaechlichen Uploadverhalten.'

$TestFiles = @(Get-ChildItem -LiteralPath $Root -Filter 'Test-*.ps1' -Recurse -File | Where-Object {
    $_.FullName -notmatch '[\\/](bin|obj|\.git)[\\/]'
})
Invoke-SmdCheck 'Es gibt nur eine zentrale Testdatei' {
    return ($TestFiles.Count -eq 1 -and $TestFiles[0].Name -eq 'Test-SMD.ps1')
} ('Gefundene Testdateien: ' + ($TestFiles.Name -join ', '))

$PowerShellFiles = @(Get-ChildItem -LiteralPath $Root -Filter '*.ps1' -Recurse -File | Where-Object {
    $_.FullName -notmatch '[\\/](bin|obj|\.git)[\\/]'
})
$EncodingProblems = @()
foreach ($File in $PowerShellFiles) {
    $Bytes = [System.IO.File]::ReadAllBytes($File.FullName)
    $HasBom = ($Bytes.Length -ge 3 -and $Bytes[0] -eq 0xEF -and $Bytes[1] -eq 0xBB -and $Bytes[2] -eq 0xBF)
    if (-not $HasBom) { $EncodingProblems += $File.Name }
}
Invoke-SmdCheck 'PowerShell-Dateien sind UTF-8 mit BOM' {
    return ($EncodingProblems.Count -eq 0)
} $(if ($EncodingProblems.Count -eq 0) {
    $PowerShellFiles.Count.ToString() + ' Dateien korrekt kodiert'
}
else {
    'BOM fehlt: ' + ($EncodingProblems -join ', ')
})

# ---------------------------------------------------------------------------
# 2. Versionen - die aktuelle Nummer wird ausschliesslich aus den Projektdateien gelesen
# ---------------------------------------------------------------------------
Write-Section '2/7 - Versionen und Buildkonfiguration'

$PackageVersion = (Get-SmdText 'PACKAGE-VERSION.txt').Trim().TrimStart([char]0xFEFF)
$VersionText = Get-SmdText 'VERSION.txt'
$PluginProjectText = Get-SmdText 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscovery.ChannelPoC.csproj'
$InstallerText = Get-SmdText 'Build-And-Install.ps1'
$ReleaseBuilderText = Get-SmdText 'Build-ReleasePackage.ps1'
$SetupProjectText = Get-SmdText 'setup\SMD.Setup\SMD.Setup.csproj'

$PluginProject = New-Object System.Xml.XmlDocument
$PluginProject.LoadXml($PluginProjectText)
$ProductVersion = Get-SmdProjectValue $PluginProject 'Version'
$AssemblyVersion = Get-SmdProjectValue $PluginProject 'AssemblyVersion'
$FileVersion = Get-SmdProjectValue $PluginProject 'FileVersion'
$InformationalVersion = Get-SmdProjectValue $PluginProject 'InformationalVersion'
$InstallerVersionReadPattern = @(
    '$ProjectDir = Join-Path $PSScriptRoot ''src\SmartMediaDiscovery.ChannelPoC''',
    '$ProjectFile = Join-Path $ProjectDir ''SmartMediaDiscovery.ChannelPoC.csproj''',
    '$PluginProjectXml.Load($ProjectFile)',
    '$PluginProjectXml.SelectSingleNode(''/Project/PropertyGroup/Version'')',
    '$PluginProjectXml.SelectSingleNode(''/Project/PropertyGroup/AssemblyVersion'')',
    '$ProductVersion = $ProductVersionNode.InnerText.Trim()',
    '$PluginAssemblyVersion = $AssemblyVersionNode.InnerText.Trim()'
)
$ReleaseVersionReadPattern = @(
    '$PluginProject = Join-Path $Root ''src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscovery.ChannelPoC.csproj''',
    '$PluginProjectXml.Load($PluginProject)',
    '$PluginProjectXml.SelectSingleNode(''/Project/PropertyGroup/Version'')',
    '$PluginProjectXml.SelectSingleNode(''/Project/PropertyGroup/AssemblyVersion'')',
    '$ProductVersion = $ProductVersionNode.InnerText.Trim()',
    '$PluginAssemblyVersion = $AssemblyVersionNode.InnerText.Trim()'
)
$InstallerUsesProjectVersion = @($InstallerVersionReadPattern | Where-Object { -not $InstallerText.Contains($_) }).Count -eq 0
$ReleaseUsesProjectVersion = @($ReleaseVersionReadPattern | Where-Object { -not $ReleaseBuilderText.Contains($_) }).Count -eq 0
$VersionFileAssembly = ''
$VersionMatch = [regex]::Match($VersionText, '(?m)^Plugin Assembly\s+(?<version>[0-9.]+)')
if ($VersionMatch.Success) { $VersionFileAssembly = $VersionMatch.Groups['version'].Value }

Invoke-SmdCheck 'Produkt-, Paket- und Assemblyversion stimmen ueberein' {
    $Values = @($PackageVersion, $ProductVersion, $AssemblyVersion, $FileVersion, $InformationalVersion, $VersionFileAssembly)
    return (($Values | Where-Object { $_ -ne $ProductVersion }).Count -eq 0 -and -not [string]::IsNullOrWhiteSpace($ProductVersion))
} ('Ermittelte Produktversion: ' + $ProductVersion)

Invoke-SmdCheck 'Direkt-Build und Release-Build verwenden die Projektversion' {
    return ($InstallerUsesProjectVersion -and $ReleaseUsesProjectVersion)
} 'Beide Buildskripte lesen Version und AssemblyVersion dynamisch aus der Plugin-csproj.'

$SetupProject = New-Object System.Xml.XmlDocument
$SetupProject.LoadXml($SetupProjectText)
$SetupVersion = Get-SmdProjectValue $SetupProject 'Version'
Invoke-SmdCheck 'Setup-Version bleibt unabhaengig versioniert' {
    return ($SetupVersion -match '^\d+\.\d+\.\d+$' -and $SetupProjectText -match '<TargetFramework>net10\.0-windows</TargetFramework>')
} ('Setup-Version: ' + $SetupVersion)

Invoke-SmdCheck 'Gateway verwendet das erwartete .NET-Zielframework' {
    $GatewayProject = Get-SmdText 'gateway\SMD.SearchGateway\SMD.SearchGateway.csproj'
    return (Test-SmdContains $GatewayProject '<TargetFramework>net10\.0</TargetFramework>')
} 'net10.0'

# ---------------------------------------------------------------------------
# 3. Paket, Ressourcen und Installationsskripte
# ---------------------------------------------------------------------------
Write-Section '3/7 - Paket und Ressourcen'

$Assets = @(
    'nav-filme.png','nav-serien.png','nav-filme-serien.png','nav-musik.png',
    'nav-benachrichtigungen.png','nav-suche.png','nav-sonstige-listen.png','nav-mdblist.png',
    'smd-fallback-poster.png','smd-fallback-photo.png','about-smd.png',
    'help-settings.png','help-movies.png','help-series.png','help-music.png',
    'help-mixed.png','help-global-search.png','help-notifications.png','help-technical.png',
    'help-sources.png','smd-banner.png'
)
$AssetFolder = Join-Path $Root 'src\SmartMediaDiscovery.ChannelPoC\Assets'
$MissingAssets = @()
foreach ($Asset in $Assets) {
    $AssetPath = Join-Path $AssetFolder $Asset
    if (-not (Test-Path -LiteralPath $AssetPath -PathType Leaf) -or (Get-Item -LiteralPath $AssetPath).Length -le 0) {
        $MissingAssets += $Asset
    }
}
Invoke-SmdCheck 'Alle eingebetteten Bildressourcen sind vorhanden' {
    return ($MissingAssets.Count -eq 0)
} $(if ($MissingAssets.Count -eq 0) {
    $Assets.Count.ToString() + ' PNG-Ressourcen vorhanden'
}
else {
    'Fehlend oder leer: ' + ($MissingAssets -join ', ')
})

Invoke-SmdCheck 'Veraltete MDBList-Root-/Listen-Artworks sind entfernt' {
    return (
        -not (Test-Path -LiteralPath (Join-Path $AssetFolder 'mdblist-root.png')) -and
        -not (Test-Path -LiteralPath (Join-Path $AssetFolder 'mdblist-list.png'))
    )
} 'Keine alten statischen MDBList-Kacheln im Asset-Ordner.'

Invoke-SmdCheck 'Pluginprojekt bindet die SMD-Markenressource ein' {
    return (
        (Test-SmdContains $PluginProjectText 'Assets\\smd-banner.png') -and
        (Test-SmdContains $PluginProjectText 'SmartMediaDiscovery.ChannelPoC.Assets.smd-banner.png')
    )
} 'Banner wird als Assembly-Ressource eingebettet.'

$GatewayProjectText = Get-SmdText 'gateway\SMD.SearchGateway\SMD.SearchGateway.csproj'
$SetupBuilderText = Get-SmdText 'Build-Setup.ps1'
$InstallBatchText = Get-SmdText '02_Install.bat'
$FirewallScriptText = Get-SmdText 'Build-And-Install.ps1'
Invoke-SmdCheck '02_Install beendet Emby vor der Installation und startet es danach' {
    return (
        (Test-SmdContains $InstallBatchText 'taskkill /IM EmbyServer\.exe /T /F') -and
        (Test-SmdContains $InstallBatchText 'tasklist /FI "IMAGENAME eq EmbyServer\.exe"') -and
        $InstallBatchText.Contains('start "" "%APPDATA%\Emby-Server\system\EmbyServer.exe"')
    )
} 'Emby wird nicht mit geoeffneten Plugin-DLLs aktualisiert.'

Invoke-SmdCheck 'Setup ist eigenstaendig und fuer Windows x64 vorgesehen' {
    return (
        (Test-SmdContains $SetupProjectText '<TargetFramework>net10\.0-windows</TargetFramework>') -and
        (Test-SmdContains $SetupProjectText '<UseWindowsForms>true</UseWindowsForms>') -and
        (Test-SmdContains $SetupProjectText '<SelfContained>true</SelfContained>') -and
        (Test-SmdContains $SetupProjectText '<RuntimeIdentifier>win-x64</RuntimeIdentifier>') -and
        (Test-SmdContains $SetupProjectText '<PublishSingleFile>true</PublishSingleFile>')
    )
} 'Self-contained Windows-x64-Setup.'

Invoke-SmdCheck 'Rechtstexte und Build-Helfer sind eingebunden' {
    $Legal = Get-SmdText 'LICENSE.md'
    $Notices = Get-SmdText 'THIRD-PARTY-NOTICES.md'
    $LegalHelper = Get-SmdText 'scripts\Copy-ReleaseLegalFiles.ps1'
    return (
        (Test-SmdContains $Legal 'nicht-kommerziell') -and
        (Test-SmdContains $Legal 'kostenlos') -and
        (Test-SmdContains $Notices 'SkiaSharp') -and
        (Test-SmdContains $LegalHelper 'ThirdPartyNotices.txt') -and
        (Test-SmdContains $ReleaseBuilderText 'Copy-SmdReleaseLegalFiles') -and
        (Test-SmdContains $SetupBuilderText 'Copy-SmdReleaseLegalFiles')
    )
} 'SMD-Lizenz, Drittanbieter-Notices und Release-Kopierhilfe.'

# ---------------------------------------------------------------------------
# 4. Plugin, Emby-Kanal und Channel-Refresh
# ---------------------------------------------------------------------------
Write-Section '4/7 - Plugin und Emby-Integration'

$PluginText = Get-SmdText 'src\SmartMediaDiscovery.ChannelPoC\Plugin.cs'
$ChannelText = Get-SmdText 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscoveryChannel.cs'
$ModifiedDateStoreText = Get-SmdText 'src\SmartMediaDiscovery.ChannelPoC\ChannelItemModifiedDateStore.cs'
$ArtworkRevisionText = Get-SmdText 'src\SmartMediaDiscovery.ChannelPoC\SmdArtworkUrls.cs'
$ArtworkServiceText = Get-SmdText 'src\SmartMediaDiscovery.ChannelPoC\SmdArtworkService.cs'
$MovieEnhancerText = Get-SmdText 'src\SmartMediaDiscovery.ChannelPoC\MovieStatusImageEnhancer.cs'

Invoke-SmdCheck 'Pluginverwaltung verwendet das SMD-Markenbanner' {
    return (
        (Test-SmdContains $PluginText 'IHasThumbImage') -and
        (Test-SmdContains $PluginText 'GetThumbImage\(\)') -and
        (Test-SmdContains $PluginText 'Assets\.smd-banner\.png') -and
        (Test-SmdContains $PluginText 'ThumbImageFormat')
    )
} 'Kein generisches Plugin-Symbol.'

Invoke-SmdCheck 'SMD-Rootordner fuellen nicht mehr Embys globale Seitenleiste' {
    return (Test-SmdContains $ChannelText 'ShowRootFoldersAtTopLevel\s*=\s*false')
} 'Der SMD-Kanal bleibt als Einstieg erhalten.'

Invoke-SmdCheck 'Kanalbild verwendet den Emby-kompatiblen DynamicImageResponse-Vertrag' {
    return (
        (Test-SmdContains $ChannelText 'GetChannelImage\(ImageType type') -and
        (Test-SmdContains $ChannelText 'using\s+MediaBrowser\.Controller\.Providers;') -and
        (Test-SmdContains $ChannelText 'ImageType\.Primary') -and
        (Test-SmdContains $ChannelText 'ImageType\.Thumb') -and
        (Test-SmdContains $ChannelText 'ImageType\.Banner') -and
        (Test-SmdContains $ChannelText 'GetSupportedChannelImages') -and
        (Test-SmdContains $ChannelText 'Stream\s*=\s*stream') -and
        (Test-SmdContains $ChannelText 'Format\s*=\s*ImageFormat\.Png') -and
        -not (Test-SmdContains $ChannelText 'HasImage\s*=')
    )
} 'Stream und Format werden gesetzt; die nicht vorhandene HasImage-Eigenschaft wird nicht verwendet.'

Invoke-SmdCheck 'Channel-Eintraege durchlaufen die DateModified-Stabilisierung' {
    return (
        (Test-SmdContains $ChannelText 'GetChannelItemsWithStableModifiedDatesAsync') -and
        (Test-SmdContains $ChannelText 'ChannelItemModifiedDateStore\.GetOrUpdate') -and
        (Test-SmdContains $ChannelText 'BuildChannelItemFingerprint')
    )
} 'Unveraenderte Items behalten ihren Zeitstempel.'

Invoke-SmdCheck 'DateModified-Speicher unterscheidet neue und unveraenderte Inhalte' {
    return (
        (Test-SmdContains $ModifiedDateStoreText 'string\.Equals\(previous\.Fingerprint') -and
        (Test-SmdContains $ModifiedDateStoreText 'changed = false') -and
        (Test-SmdContains $ModifiedDateStoreText 'changed = true') -and
        (Test-SmdContains $ModifiedDateStoreText 'DateModifiedUtc\.AddTicks\(1\)')
    )
} 'Nur geaenderte Inhalte bekommen einen neueren Zeitstempel.'

Invoke-SmdCheck 'DateModified-Speicher bleibt ueber Neustarts erhalten' {
    return (
        (Test-SmdContains $ModifiedDateStoreText 'File\.ReadAllLines') -and
        (Test-SmdContains $ModifiedDateStoreText 'File\.WriteAllLines') -and
        (Test-SmdContains $ModifiedDateStoreText 'SHA256\.Create')
    )
} 'Persistenz und Item-Identitaet.'

Invoke-SmdCheck 'Artwork-Revision wird zentral und konsistent verwaltet' {
    return (
        (Test-SmdContains $ArtworkRevisionText 'UrlRevision') -and
        (Test-SmdContains $VersionText 'Artwork-URL-Revision') -and
        (Test-SmdContains $ChannelText 'SmdArtworkUrls\.GetArtworkUrl')
    )
} 'Keine versionsgebundenen Testannahmen.'

# ---------------------------------------------------------------------------
# 5. MDBList, Wikidata, Sprache und Emby-Metadatenrefresh
# ---------------------------------------------------------------------------
Write-Section '5/7 - MDBList, Wikidata und Emby-Metadaten'

$MovieClientText = Get-SmdText 'src\SmartMediaDiscovery.ChannelPoC\MDBListClient.cs'
$SeriesClientText = Get-SmdText 'src\SmartMediaDiscovery.ChannelPoC\MDBListSeriesClient.cs'
$MixedClientText = Get-SmdText 'src\SmartMediaDiscovery.ChannelPoC\MDBListMixedClient.cs'
$PaginationText = Get-SmdText 'src\SmartMediaDiscovery.ChannelPoC\MDBListPagination.cs'
$WikidataClientText = Get-SmdText 'src\SmartMediaDiscovery.ChannelPoC\WikidataClient.cs'

$MixedResponseClassMatch = [regex]::Match(
    $MixedClientText,
    '(?s)internal sealed class MixedMDBListResponse\s*\{(?<body>.*?)\n\s*\}'
)
$MixedResponseModelText = if ($MixedResponseClassMatch.Success) { $MixedResponseClassMatch.Groups['body'].Value } else { '' }

Invoke-SmdCheck 'Gemischte MDBList-Antwort enthaelt den Paginationstatus' {
    return (
        (Test-SmdContains $MixedResponseModelText 'bool\? ApiHasMore\s*\{\s*get;\s*set;\s*\}') -and
        (Test-SmdContains $MixedResponseModelText 'int FetchedItemCount\s*\{\s*get;\s*set;\s*\}') -and
        (Test-SmdContains $MixedResponseModelText 'int ApiPages\s*\{\s*get;\s*set;\s*\}')
    )
} 'Das Mischlisten-Antwortmodell stellt dieselben Paginationfelder wie Film- und Serienantworten bereit.'

Invoke-SmdCheck 'MDBList-Filmclient fordert nur Poster an und ignoriert Beschreibungen' {
    return (
        (Test-SmdContains $MovieClientText 'append_to_response=poster') -and
        -not (Test-SmdContains $MovieClientText 'append_to_response=poster,description') -and
        -not (Test-SmdContains $MovieClientText 'Overview\s*=\s*string\.IsNullOrWhiteSpace\(raw\.Description\)')
    )
} 'MDBList liefert Listen-/Poster-/ID-Daten, keine Film-Overview.'

Invoke-SmdCheck 'MDBList-Serienclient ignoriert Beschreibungen' {
    return (
        (Test-SmdContains $SeriesClientText 'append_to_response=poster') -and
        -not (Test-SmdContains $SeriesClientText 'append_to_response=poster,description') -and
        -not (Test-SmdContains $SeriesClientText 'Overview\s*=\s*string\.IsNullOrWhiteSpace\(raw\.Description\)')
    )
} 'Die Serien-Overview kommt ausschließlich aus Embys Metadatenanbietern.'

Invoke-SmdCheck 'MDBList-Mischlisten ignorieren Film- und Serienbeschreibungen' {
    return (
        (Test-SmdContains $MixedClientText 'unified=true') -and
        (Test-SmdContains $MixedClientText 'append_to_response=poster') -and
        -not (Test-SmdContains $MixedClientText 'append_to_response=poster,description') -and
        -not (Test-SmdContains $MixedClientText 'Overview\s*=\s*string\.IsNullOrWhiteSpace\(raw\.Description\)')
    )
} 'Gemischte Listen behalten Medientyp, IDs und Poster; Beschreibungen werden ignoriert.'

$MixedRawItemClassMatch = [regex]::Match(
    $MixedClientText,
    '(?s)private sealed class MixedRawItem\s*\{(?<body>.*?)\n\s*\}'
)
$MixedRawItemModelText = if ($MixedRawItemClassMatch.Success) { $MixedRawItemClassMatch.Groups['body'].Value } else { '' }

Invoke-SmdCheck 'Gemischte MDBList toleriert null in numerischen API-Feldern' {
    return (
        (Test-SmdContains $MixedRawItemModelText 'int\? Id\s*\{\s*get;\s*set;\s*\}') -and
        (Test-SmdContains $MixedRawItemModelText 'int\? Rank\s*\{\s*get;\s*set;\s*\}') -and
        (Test-SmdContains $MixedRawItemModelText 'int\? ReleaseYear\s*\{\s*get;\s*set;\s*\}') -and
        (Test-SmdContains $MixedRawItemModelText 'int\? Year\s*\{\s*get;\s*set;\s*\}') -and
        (Test-SmdContains $MixedClientText 'BuildFallbackSourceId') -and
        (Test-SmdContains $MixedClientText 'raw\.Id\.GetValueOrDefault')
    )
} 'Nullwerte in ID, Rang und Jahr brechen die Deserialisierung der gesamten Mischliste nicht mehr ab.'

$WikidataNormalizedText = [regex]::Replace($WikidataClientText, '\s+', '')
$WikidataLabelGuard = "FILTEREXISTS{?itemrdfs:label?candidateTitle.FILTER(LANG(?candidateTitle)IN('de','en'))}"
$WikidataLabelGuardCount = ([regex]::Matches($WikidataNormalizedText, [regex]::Escape($WikidataLabelGuard))).Count

Invoke-SmdCheck 'Wikidata filtert Eintraege ohne deutschen oder englischen Titel vor dem Seitenlimit' {
    return (
        $WikidataLabelGuardCount -ge 2 -and
        (Test-SmdContains $WikidataClientText 'wdq-v4\|')
    )
} 'Beide Wikidata-Abfragen waehlen erst betitelte Filme aus und fuellen dadurch 100er-Seiten mit gueltigen Vorschlaegen.'

$WikidataPosterPropertyCount = ([regex]::Matches($WikidataNormalizedText, [regex]::Escape('wdt:P3383'))).Count
Invoke-SmdCheck 'Wikidata verwendet ausschliesslich P3383 als Filmplakatquelle' {
    return (
        $WikidataPosterPropertyCount -ge 3 -and
        -not (Test-SmdContains $WikidataClientText 'wdt:P18') -and
        -not (Test-SmdContains $WikidataClientText 'FallbackImage') -and
        -not (Test-SmdContains $WikidataClientText 'fallbackImage') -and
        (Test-SmdContains $WikidataClientText 'wdq-v4\|') -and
        (Test-SmdContains $WikidataClientText 'imdb-top100-v3\|0')
    )
} 'P18-/Szenenbild-Fallback entfernt; neuer Persistenzcache verhindert die Wiederverwendung alter Bild-URLs.'

Invoke-SmdCheck 'Discovery-Logs nennen nur noch P3383 als Filmplakatquelle' {
    return (
        (Test-SmdContains $ChannelText 'Filmplakat-Eigenschaft P3383') -and
        -not (Test-SmdContains $ChannelText 'P3383/P18')
    )
} 'Auch Diagnosemeldungen behaupten nicht mehr, dass allgemeine Bilder als Filmplakate dienen.'

$CategoryPosterMethodStart = $ChannelText.IndexOf('private ChannelItemInfo CreateCategoryMovieItem(', [StringComparison]::Ordinal)
$CategoryPosterMethodEnd = $ChannelText.IndexOf('private ChannelItemResult GetCategoryItems(', [StringComparison]::Ordinal)
$CategoryPosterMethodText = if ($CategoryPosterMethodStart -ge 0 -and $CategoryPosterMethodEnd -gt $CategoryPosterMethodStart) {
    $ChannelText.Substring($CategoryPosterMethodStart, $CategoryPosterMethodEnd - $CategoryPosterMethodStart)
} else { '' }
Invoke-SmdCheck 'Fehlende Quellposter pruefen weiterhin das Emby-Primary-Cover' {
    return (
        (Test-SmdContains $CategoryPosterMethodText 'TryGetEmbyPrimaryPosterUrl\(movie, presence, cancellationToken\)') -and
        (Test-SmdContains $CategoryPosterMethodText 'string.IsNullOrWhiteSpace\(sourceImageUrl\)') -and
        (Test-SmdContains $CategoryPosterMethodText 'Kein Poster aus Quellbild oder passendem Emby-Primary')
    )
} 'Ein Szenenbild blockiert den Emby-Poster-Fallback nicht mehr.'

Invoke-SmdCheck 'Statusbanner bleiben auch ohne Filmcover sichtbar' {
    return (
        (Test-SmdContains $ChannelText 'GetStatusCanvasUrl\(channelItemId, presenceCode\)') -and
        (Test-SmdContains $ChannelText 'SmdStatusOnlyArtwork') -and
        (Test-SmdContains $ArtworkServiceText 'SmdStatusCanvasService') -and
        (Test-SmdContains $ArtworkServiceText 'canvas\.Clear\(SKColors\.Transparent\)') -and
        (Test-SmdContains $MovieEnhancerText 'StatusOnlyCanvas') -and
        (Test-SmdContains $MovieEnhancerText 'SmdDiscoverySource') -and
        ($ChannelText.IndexOf('var needsStatusCanvas = requiresEmbyPrimary && HasMoviePresenceBadge(presenceCode);', [StringComparison]::Ordinal) -ge 0) -and
        ($ChannelText.IndexOf('if (needsStatusCanvas) providerIds["SmdStatusOnlyArtwork"] = "1";', [StringComparison]::Ordinal) -gt
            $ChannelText.IndexOf('var needsStatusCanvas = requiresEmbyPrimary && HasMoviePresenceBadge(presenceCode);', [StringComparison]::Ordinal))
    )
} 'Ohne echtes Poster wird nur eine transparente Bildfläche erzeugt; sichtbar ist allein das Statusbanner.'

$MovieItemMethodStart = $ChannelText.IndexOf('private ChannelItemInfo CreateMovieItem(', [StringComparison]::Ordinal)
$MovieItemMethodEnd = $ChannelText.IndexOf('private static BaseItem FindCachedWikidataMetadataItem(', [StringComparison]::Ordinal)
$MovieItemMethodText = if ($MovieItemMethodStart -ge 0 -and $MovieItemMethodEnd -gt $MovieItemMethodStart) {
    $ChannelText.Substring($MovieItemMethodStart, $MovieItemMethodEnd - $MovieItemMethodStart)
} else { '' }

Invoke-SmdCheck 'Wikidata-Filmkategorien verwenden dieselbe Emby-Provider- und Retrypipeline wie MDBList' {
    return (
        (Test-SmdContains $MovieItemMethodText 'isWikidataSource') -and
        (Test-SmdContains $MovieItemMethodText 'StartsWith\("IMDb Top 100"') -and
        (Test-SmdContains $MovieItemMethodText 'usesEmbyMetadataProviders = hasMDBListFolderKey \|\| isWikidataSource') -and
        (Test-SmdContains $MovieItemMethodText 'ShouldRequestProviderMetadataRefresh') -and
        (Test-SmdContains $MovieItemMethodText 'metadata-refresh-wikidata-v1') -and
        (Test-SmdContains $MovieItemMethodText 'FindCachedWikidataMetadataItem') -and
        (Test-SmdContains $MovieItemMethodText 'SmdMetadataRefreshSource') -and
        (Test-SmdContains $MovieItemMethodText 'SmdMetadataRefreshItem')
    )
} 'Neue, Bekannte und Demnaechst verwenden dieselbe Providerqueue, Erfolgspruefung und Retry-State-Machine wie MDBList-Filmitems.'

Invoke-SmdCheck 'Wikidata-Beschreibungen werden nicht als Emby-Overview uebergeben' {
    return (Test-SmdContains $MovieItemMethodText 'Overview = usesEmbyMetadataProviders \? null')
} 'Wikidata bleibt Kandidaten-/Listenquelle; die vollstaendige Beschreibung kommt ausschliesslich von Embys konfigurierten Metadatenanbietern.'

Invoke-SmdCheck 'Wikidata-Metadatenmarker bleiben pro Liste getrennt' {
    return (
        (Test-SmdContains $ChannelText 'CreateCategoryMovieItem\(movie, presence, source, category\.Id, cancellationToken\)') -and
        (Test-SmdContains $MovieItemMethodText 'wikidataMetadataSource \+ "-" \+ itemId') -and
        (Test-SmdContains $MovieItemMethodText '"wikidata-" \+ wikidataMetadataSource \+ "-movie-" \+ itemId') -and
        (Test-SmdContains $MovieItemMethodText 'SmdMetadataRefreshSource"] = wikidataMetadataSource') -and
        (Test-SmdContains $ChannelText 'CreateMovieItem\(movie, presence, source, null, false, embyPosterUrl, categoryId\)') -and
        (Test-SmdContains $ChannelText 'FindCachedWikidataMetadataItem\(presence\.DiscoveryItems, metadataRefreshKey, wikidataMetadataSource\)')
    )
} 'Ein Film in mehreren Wikidata-Listen bekommt je Liste einen eigenen Refresh-/Erfolgsmarker.'

$MovieListMethodStart = $ChannelText.IndexOf('private ChannelItemResult GetMDBListItems(', [StringComparison]::Ordinal)
$MovieListMethodEnd = $ChannelText.IndexOf('private ChannelItemResult CreateMDBListSeriesFolders(', [StringComparison]::Ordinal)
$SeriesListMethodStart = $ChannelText.IndexOf('private ChannelItemResult GetMDBListSeriesItems(', [StringComparison]::Ordinal)
$SeriesListMethodEnd = $ChannelText.IndexOf('private ChannelItemResult CreateMDBListMixedFolders(', [StringComparison]::Ordinal)
$MixedListMethodStart = $ChannelText.IndexOf('private ChannelItemResult GetMDBListMixedItems(', [StringComparison]::Ordinal)
$MixedListMethodEnd = $ChannelText.IndexOf('private ChannelItemInfo CreateSeriesItem(', [StringComparison]::Ordinal)
$MovieListMethodText = if ($MovieListMethodStart -ge 0 -and $MovieListMethodEnd -gt $MovieListMethodStart) { $ChannelText.Substring($MovieListMethodStart, $MovieListMethodEnd - $MovieListMethodStart) } else { '' }
$SeriesListMethodText = if ($SeriesListMethodStart -ge 0 -and $SeriesListMethodEnd -gt $SeriesListMethodStart) { $ChannelText.Substring($SeriesListMethodStart, $SeriesListMethodEnd - $SeriesListMethodStart) } else { '' }
$MixedListMethodText = if ($MixedListMethodStart -ge 0 -and $MixedListMethodEnd -gt $MixedListMethodStart) { $ChannelText.Substring($MixedListMethodStart, $MixedListMethodEnd - $MixedListMethodStart) } else { '' }

Invoke-SmdCheck 'MDBList verwendet maximal 1.000 Eintraege pro API-Antwort' {
    return (
        (Test-SmdContains $MovieClientText 'private const int PageSize = MDBListPagination.ApiPageSize') -and
        (Test-SmdContains $SeriesClientText 'private const int PageSize = MDBListPagination.ApiPageSize') -and
        (Test-SmdContains $MixedClientText 'private const int PageSize = MDBListPagination.ApiPageSize') -and
        (Test-SmdContains $PaginationText 'internal const int ApiPageSize = 1000')
    )
} '1.000 ist ausschliesslich die Obergrenze pro MDBList-API-Aufruf.'

Invoke-SmdCheck 'MDBList-Film-, Serien- und Mischlisten werden vor Emby vollstaendig aggregiert' {
    return (
        (Test-SmdContains $MovieClientText 'GetAllMovies') -and
        (Test-SmdContains $SeriesClientText 'GetAllShows') -and
        (Test-SmdContains $MixedClientText 'GetAllItems') -and
        (Test-SmdContains $PaginationText 'FetchAll<T>') -and
        (Test-SmdContains $MovieListMethodText 'MDBListClient.GetAllMovies') -and
        (Test-SmdContains $SeriesListMethodText 'MDBListSeriesClient.GetAllShows') -and
        (Test-SmdContains $MixedListMethodText 'MDBListMixedClient.GetAllItems')
    )
} 'Alle API-Seiten werden vor dem Aufbau der Emby-ChannelItems zusammengefuehrt.'

$PaginationNormalizedText = [regex]::Replace($PaginationText, '\s+', '')
$PaginationRequiredTokens = @(
    'ReadHasMoreHeader',
    'if(page.HasMore==false)break',
    'if(pageItems.Count==0)',
    'offset+=page.FetchedItemCount',
    'Dictionary<string,string>',
    'pageItems.Count!=page.FetchedItemCount'
)
$MissingPaginationTokens = @()
foreach ($Token in $PaginationRequiredTokens) {
    if ($PaginationNormalizedText.IndexOf($Token, [StringComparison]::Ordinal) -lt 0) {
        $MissingPaginationTokens += $Token
    }
}

Invoke-SmdCheck 'MDBList-Vollabruf folgt X-Has-More und beendet ohne Gesamtlimit' {
    return ($MissingPaginationTokens.Count -eq 0)
} $(if ($MissingPaginationTokens.Count -eq 0) {
    'Alle sechs Pagination-Merkmale vorhanden; Leerzeichen und Zeilenumbrueche sind unerheblich.'
}
else {
    'Fehlende Quellmerkmale: ' + ($MissingPaginationTokens -join ', ')
})

Invoke-SmdCheck 'Emby erhaelt jede MDBList ohne kuenstlichen 100er-Deckel in einer Antwort' {
    return (
        ($MovieListMethodText.Length -gt 0) -and
        ($SeriesListMethodText.Length -gt 0) -and
        ($MixedListMethodText.Length -gt 0) -and
        (Test-SmdContains $MovieListMethodText 'TotalRecordCount = items.Count') -and
        (Test-SmdContains $SeriesListMethodText 'TotalRecordCount = items.Count') -and
        (Test-SmdContains $MixedListMethodText 'TotalRecordCount = items.Count') -and
        -not (Test-SmdContains $MovieListMethodText 'Math.Min') -and
        -not (Test-SmdContains $MovieListMethodText '\.Skip\(') -and
        -not (Test-SmdContains $MovieListMethodText '\.Take\(') -and
        -not (Test-SmdContains $SeriesListMethodText '\.Skip\(') -and
        -not (Test-SmdContains $SeriesListMethodText '\.Take\(') -and
        -not (Test-SmdContains $MixedListMethodText '\.Skip\(') -and
        -not (Test-SmdContains $MixedListMethodText '\.Take\(')
    )
} 'StartIndex und Limit erzeugen keine sichtbaren Folgeseiten.'

Invoke-SmdCheck 'Channel-Datenversion erzwingt Neuaufbau des Channel-Caches' {
    $DataVersionText = Get-SmdText 'src\SmartMediaDiscovery.ChannelPoC\RadarrSearchResultStore.cs'
    return (
        (Test-SmdContains $DataVersionText 'private static int _dataVersion = 87') -and
        (Test-SmdContains $VersionText 'Channel-DataVersion 87')
    )
} 'Emby liest die korrigierten MDBList- und Wikidata-Listen neu ein.'

$CategoryListMethodStart = $ChannelText.IndexOf('private ChannelItemResult GetCategoryItems(', [StringComparison]::Ordinal)
$CategoryListMethodEnd = $ChannelText.IndexOf('private ChannelItemInfo CreateMovieItem(', [StringComparison]::Ordinal)
$CategoryListMethodText = if ($CategoryListMethodStart -ge 0 -and $CategoryListMethodEnd -gt $CategoryListMethodStart) {
    $ChannelText.Substring($CategoryListMethodStart, $CategoryListMethodEnd - $CategoryListMethodStart)
} else { '' }

Invoke-SmdCheck 'Sonstige Listen erzeugen bei leeren/fehlgeschlagenen Quellen keine verschachtelten Fehlerkacheln' {
    return (
        $CategoryListMethodText.Length -gt 0 -and
        (Test-SmdContains $CategoryListMethodText 'return new ChannelItemResult \{ Items = new List<ChannelItemInfo>\(\), TotalRecordCount = 0 \}') -and
        -not (Test-SmdContains $CategoryListMethodText 'CreateNoticeResult')
    )
} 'Fehler werden protokolliert; jede Kategorie bleibt eine flache Liste ohne Hinweis-Unterordner.'

$PluginProjectText = Get-SmdText 'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscovery.ChannelPoC.csproj'
Invoke-SmdCheck 'Emby-SDK-Version passt zur verwendeten GetImageInfo-API' {
    return (
        $PluginProjectText.Contains('<PackageReference Include="MediaBrowser.Common" Version="4.9.1.90" />') -and
        $PluginProjectText.Contains('<PackageReference Include="MediaBrowser.Server.Core" Version="4.9.1.90" />') -and
        (Test-SmdContains $ChannelText 'GetImageInfo\(internalId, ImageType\.Primary, 0, cancellationToken\)')
    )
} 'Der Vier-Argumente-Aufruf wird gegen die passende stabile Emby-SDK-Version kompiliert.'

Invoke-SmdCheck 'Sonstige-Listen-Cover nutzen bei Bedarf das vorhandene Emby-Primary-Bild' {
    return (
        (Test-SmdContains $ChannelText 'CreateCategoryMovieItem') -and
        (Test-SmdContains $ChannelText 'TryGetEmbyPrimaryPosterUrl') -and
        (Test-SmdContains $ChannelText 'GetImageInfo\(internalId, ImageType\.Primary, 0, cancellationToken\)') -and
        (Test-SmdContains $ChannelText 'GetEmbyPosterUrl') -and
        (Test-SmdContains $ChannelText 'allowFallbackArtwork')
    )
} 'Quellposter haben Vorrang; andernfalls wird bei passendem Emby-Treffer das vorhandene Primary-Cover verwendet.'

Invoke-SmdCheck 'Die Hauptkachel Sonstige Listen behaelt ihr SMD-Logo; Kindkacheln bekommen kein fixes Artwork' {
    $RootStart = $ChannelText.IndexOf('private ChannelItemResult CreateMovieRootItems', [StringComparison]::Ordinal)
    $RootEnd = $ChannelText.IndexOf('private ChannelItemResult CreateOtherMovieListItems', [StringComparison]::Ordinal)
    $ChildEnd = $ChannelText.IndexOf('private ChannelItemResult', $RootEnd + 20, [StringComparison]::Ordinal)
    $RootText = if ($RootStart -ge 0 -and $RootEnd -gt $RootStart) { $ChannelText.Substring($RootStart, $RootEnd - $RootStart) } else { '' }
    $ChildText = if ($RootEnd -ge 0 -and $ChildEnd -gt $RootEnd) { $ChannelText.Substring($RootEnd, $ChildEnd - $RootEnd) } else { '' }
    return (
        (Test-SmdContains $RootText 'SmdArtworkUrls\.GetArtworkUrl\("nav-sonstige-listen"\)') -and
        $ChildText.Length -gt 0 -and
        -not (Test-SmdContains $ChildText 'ImageUrl\s*=')
    )
} 'Das Parent-Logo bleibt bestehen; Kindkacheln leiten ihr Bild aus den Filmeintraegen ab.'

Invoke-SmdCheck 'MDBList ignoriert doppelte Eintraege pro Liste in erster Rangreihenfolge' {
    $PaginationRuntimeText = Get-SmdText 'tests\MDBListPagination.Tests\Program.cs'
    return (
        (Test-SmdContains $PaginationText 'Dictionary<string, string>') -and
        (Test-SmdContains $PaginationText 'DuplicateCount') -and
        (Test-SmdContains $PaginationText 'offset \+= page.FetchedItemCount') -and
        (Test-SmdContains $PaginationRuntimeText 'RunDuplicateAcrossPagesScenario') -and
        (Test-SmdContains $PaginationRuntimeText 'RunDuplicateWithinPageScenario')
    )
} 'Das erste Vorkommen bleibt; der Folgeoffset basiert weiterhin auf rohen API-Datensaetzen.'

$MDBListRetryMethodStart = $ChannelText.IndexOf('private bool ShouldRequestProviderMetadataRefresh', [StringComparison]::Ordinal)
$MDBListRetryMethodEnd = $ChannelText.IndexOf('private static bool ShouldRequestMetadataRefresh', [StringComparison]::Ordinal)
$MDBListRetryMethodText = ''
if ($MDBListRetryMethodStart -ge 0 -and $MDBListRetryMethodEnd -gt $MDBListRetryMethodStart) {
    $MDBListRetryMethodText = $ChannelText.Substring($MDBListRetryMethodStart, $MDBListRetryMethodEnd - $MDBListRetryMethodStart)
}

Invoke-SmdCheck 'MDBList-Filmitems ueberlassen die Overview Emby' {
    return (
        (Test-SmdContains $ChannelText 'Overview\s*=\s*usesEmbyMetadataProviders\s*\?\s*null') -and
        (Test-SmdContains $ChannelText 'metadata-refresh-mdblist-v4') -and
        (Test-SmdContains $ChannelText 'FindCachedMDBListItem') -and
        (Test-SmdContains $ChannelText 'SmdMDBListItem') -and
        (Test-SmdContains $ChannelText 'ForceUpdate\s*=\s*forceMetadataRefresh')
    )
} 'MDBList-Film-Overviews kommen aus Emby; der gespeicherte Emby-Overview-Status steuert den Refresh.'

Invoke-SmdCheck 'MDBList-Serienitems ueberlassen die Overview Emby' {
    return (
        (Test-SmdContains $ChannelText 'Overview\s*=\s*isMDBListSeriesItem\s*\?\s*null') -and
        (Test-SmdContains $ChannelText 'metadata-refresh-mdblist-series-v3') -and
        (Test-SmdContains $ChannelText 'FindCachedMDBListItem') -and
        (Test-SmdContains $ChannelText 'ForceUpdate\s*=\s*forceMetadataRefresh')
    )
} 'Serien-Overviews kommen aus Embys Providerpipeline; Erfolgsstatus wird im Cache erkannt.'

Invoke-SmdCheck 'MDBList-Overviews verwenden einen gemeinsamen gestaffelten Retry nach abgeschlossenem Providerlauf' {
    return (
        (Test-SmdContains $MDBListRetryMethodText 'GetMetadataRetryInterval') -and
        (Test-SmdContains $MDBListRetryMethodText 'TimeSpan\.FromHours\(1\)') -and
        (Test-SmdContains $MDBListRetryMethodText 'TimeSpan\.FromHours\(3\)') -and
        (Test-SmdContains $MDBListRetryMethodText 'TimeSpan\.FromHours\(12\)') -and
        (Test-SmdContains $MDBListRetryMethodText 'TimeSpan\.FromHours\(24\)') -and
        (Test-SmdContains $MDBListRetryMethodText 'hasEmbyOverview') -and
        (Test-SmdContains $MDBListRetryMethodText '"success"') -and
        (Test-SmdContains $MDBListRetryMethodText '"pending"') -and
        (Test-SmdContains $MDBListRetryMethodText '"failed"') -and
        (Test-SmdContains $MDBListRetryMethodText 'File\.GetLastWriteTimeUtc') -and
        -not (Test-SmdContains $MDBListRetryMethodText 'TimeSpan\.FromDays')
    )
} 'Erst ein abgeschlossener Providerlauf ohne Overview startet den Backoff von 1h, 3h, 12h und danach 24h.'

Invoke-SmdCheck 'Film-, Serien- und Mischlisten verwenden dieselbe Emby-Refreshpolicy' {
    $MovieStart = $ChannelText.IndexOf('private ChannelItemInfo CreateMovieItem', [StringComparison]::Ordinal)
    $SeriesStart = $ChannelText.IndexOf('private ChannelItemInfo CreateSeriesItem', [StringComparison]::Ordinal)
    $MixedStart = $ChannelText.IndexOf('private ChannelItemResult GetMDBListMixedItems', [StringComparison]::Ordinal)
    $SeriesEnd = $ChannelText.IndexOf('private static string GetMDBListMovieItemKey', [StringComparison]::Ordinal)
    $MovieEnd = $ChannelText.IndexOf('private bool ShouldRequestProviderMetadataRefresh', [StringComparison]::Ordinal)
    $MixedEnd = $ChannelText.IndexOf('private ChannelItemInfo CreateSeriesItem', [StringComparison]::Ordinal)
    if ($MovieStart -lt 0 -or $SeriesStart -lt 0 -or $MixedStart -lt 0 -or
        $SeriesEnd -le $SeriesStart -or $MovieEnd -le $MovieStart -or $MixedEnd -le $MixedStart) {
        return $false
    }
    $MovieMethod = $ChannelText.Substring($MovieStart, $MovieEnd - $MovieStart)
    $SeriesMethod = $ChannelText.Substring($SeriesStart, $SeriesEnd - $SeriesStart)
    $MixedMethod = $ChannelText.Substring($MixedStart, $MixedEnd - $MixedStart)
    return (
        (Test-SmdContains $MovieMethod 'ShouldRequestProviderMetadataRefresh') -and
        (Test-SmdContains $SeriesMethod 'ShouldRequestProviderMetadataRefresh') -and
        (Test-SmdContains $MixedMethod 'CreateMovieItem\(entry\.Movie, moviePresence, source, list\.FolderKey\)') -and
        (Test-SmdContains $MixedMethod 'CreateSeriesItem\(entry\.Series, seriesPresence, list\.FolderKey\)') -and
        (Test-SmdContains $MovieMethod 'listItemKey') -and
        (Test-SmdContains $SeriesMethod 'listFolderKey')
    )
} 'Alle MDBList-Pfade nutzen dieselbe Retry-State-Machine; getrennte Listen-IDs bleiben für die Listenmitgliedschaft erhalten.'

Invoke-SmdCheck 'Erster MDBList-Providerimport laeuft auch bei vorhandener Altbeschreibung' {
    return (
        (Test-SmdContains $MDBListRetryMethodText 'A new marker always requests one provider import') -and
        $MDBListRetryMethodText.Contains('var markerExists = File.Exists(markerPath)') -and
        (Test-SmdContains $MDBListRetryMethodText 'ProviderauftragImStartfenster')
    )
} 'Auch vorhandene Alttexte bekommen zuerst einen Emby-Providerimport; der Erfolgsmarker wird erst bei spaeterer Pruefung gesetzt.'

Invoke-SmdCheck 'Gespeicherte MDBList-Items nutzen Embys explizite Provider-Queue' {
    return (
        (Test-SmdContains $ChannelText 'IProviderManager _providerManager') -and
        (Test-SmdContains $ChannelText 'IFileSystem _fileSystem') -and
        (Test-SmdContains $ChannelText 'FindCachedMDBListItem') -and
        (Test-SmdContains $MDBListRetryMethodText 'QueueRefresh\(item\.InternalId, options, RefreshPriority\.Normal\)') -and
        (Test-SmdContains $MDBListRetryMethodText 'new MetadataRefreshOptions\(new DirectoryService\(_fileSystem\)\)') -and
        (Test-SmdContains $MDBListRetryMethodText 'MetadataRefreshMode = MetadataRefreshMode\.FullRefresh') -and
        (Test-SmdContains $MDBListRetryMethodText 'ImageRefreshMode = MetadataRefreshMode\.FullRefresh') -and
        (Test-SmdContains $MDBListRetryMethodText 'if \(refreshImages\)') -and
        (Test-SmdContains $MDBListRetryMethodText 'TryQueueProviderRefresh\(cachedItem, itemTitle, mediaType, refreshImages, out queueState\)') -and
        (Test-SmdContains $MDBListRetryMethodText 'ReplaceAllMetadata = false') -and
        (Test-SmdContains $MDBListRetryMethodText 'ForceSave = true') -and
        (Test-SmdContains $MDBListRetryMethodText 'GetRefreshQueue\(\)') -and
        (Test-SmdContains $MDBListRetryMethodText 'GetRefreshProgress\(item\.InternalId\)')
    )
} 'Bereits gespeicherte Film-/Serien-ChannelItems werden gezielt über Emby aktualisiert; vorhandene Metadaten werden nicht pauschal ersetzt.'

Invoke-SmdCheck 'Emby-Provideroptionen fuer virtuelle MDBList-Items werden verglichen' {
    return (
        (Test-SmdContains $ChannelText 'IChannelManager _channelManager') -and
        (Test-SmdContains $ChannelText 'FindParent<Channel>') -and
        (Test-SmdContains $ChannelText 'GetLibraryOptions\(item\)') -and
        (Test-SmdContains $ChannelText 'GetLibraryOptions\(channel\)') -and
        -not (Test-SmdContains $ChannelText 'GetDefaultLibraryOptions') -and
        (Test-SmdContains $ChannelText 'GetEnabledMetadataProviders\(item, options\)') -and
        (Test-SmdContains $ChannelText 'GetRemoteImageProviderInfo\(item, options\)') -and
        (Test-SmdContains $ChannelText 'SMD-EMBY-PROVIDER-OPTIONS-PROBE') -and
        (Test-SmdContains $ChannelText 'ProbeEmbyProviderOptions\(cachedMetadataItem, "Movie"') -and
        (Test-SmdContains $ChannelText 'ProbeEmbyProviderOptions\(cachedMDBListItem, "Series"') -and
        (Test-SmdContains $ChannelText 'series.Title, "Series", false, false, out metadataRefreshDecision')
    )
} 'Read-only: vergleicht die tatsaechlich verfuegbaren Item- und Channel-Optionen samt Providerlisten.'

Invoke-SmdCheck 'Erfolg setzt einen Providerrefresh nach dem Marker voraus' {
    return (
        (Test-SmdContains $MDBListRetryMethodText 'DateLastRefreshed\.UtcDateTime\s*>\s*markerLastWriteUtc') -and
        (Test-SmdContains $MDBListRetryMethodText 'IsProviderMetadataReady') -and
        (Test-SmdContains $MDBListRetryMethodText 'requiresPrimaryImage') -and
        (Test-SmdContains $MDBListRetryMethodText 'hasEmbyPrimaryImage') -and
        (Test-SmdContains $MDBListRetryMethodText 'ProviderRefreshNachMarker=ja') -and
        (Test-SmdContains $MDBListRetryMethodText 'EmbyOverview=vorhanden')
    )
} 'Overview und abgeschlossener Providerrefresh sind Pflicht; bei Wikidata ohne Quellposter zusätzlich ein echtes Primary-Bild.'

Invoke-SmdCheck 'Ausstehende Providerjobs bewahren bestehende pending-Marker und markieren neue Retries' {
    $QueueMethodStart = $ChannelText.IndexOf('private bool StartProviderRefreshOrChannelImport', [StringComparison]::Ordinal)
    $QueueMethodEnd = $ChannelText.IndexOf('private bool IsProviderRefreshPending', [StringComparison]::Ordinal)
    if ($QueueMethodStart -lt 0 -or $QueueMethodEnd -le $QueueMethodStart) { return $false }
    $QueueMethodText = $ChannelText.Substring($QueueMethodStart, $QueueMethodEnd - $QueueMethodStart)
    return (
        (Test-SmdContains $QueueMethodText 'markerAlreadyPending') -and
        (Test-SmdContains $QueueMethodText 'if \(!markerAlreadyPending\)') -and
        $QueueMethodText.Contains('"pending|"') -and
        $QueueMethodText.Contains('markerAlreadyPending ? "beibehalten" : "neu-gesetzt"') -and
        (Test-SmdContains $QueueMethodText 'QueueBereitsAusstehend')
    )
} 'Ein bereits laufender Job erhaelt den alten Markerzeitpunkt; ein neuer Retry mit bereits laufendem Job bekommt einen frischen pending-Marker.'

Invoke-SmdCheck 'Verwaiste pending-Auftraege werden nach 15 Minuten wieder aufgenommen' {
    return (
        (Test-SmdContains $ChannelText 'MDBListPendingRecoveryMinutes = 15') -and
        (Test-SmdContains $MDBListRetryMethodText 'TimeSpan\.FromMinutes\(MDBListPendingRecoveryMinutes\)') -and
        (Test-SmdContains $MDBListRetryMethodText 'IsProviderRefreshPending\(cachedItem, out queueState\)') -and
        (Test-SmdContains $MDBListRetryMethodText 'VerwaisterProviderauftrag') -and
        (Test-SmdContains $MDBListRetryMethodText 'VersuchBleibt=') -and
        (Test-SmdContains $MDBListRetryMethodText 'ProviderRefreshNachMarker=false')
    )
} 'Wenn Emby weder einen laufenden Job meldet noch DateLastRefreshed fortschreibt, wird derselbe Versuch neu eingereiht.'

Invoke-SmdCheck 'Laufende Providerjobs werden nicht dupliziert und Queue-Lesefehler blockieren sicher' {
    return (
        (Test-SmdContains $MDBListRetryMethodText 'BereitsInBearbeitung') -and
        (Test-SmdContains $MDBListRetryMethodText 'BereitsInWarteschlange') -and
        (Test-SmdContains $MDBListRetryMethodText 'QueueStatusNichtLesbar') -and
        (Test-SmdContains $MDBListRetryMethodText 'NeueAnforderung=false') -and
        (Test-SmdContains $MDBListRetryMethodText 'Keine neue Anforderung')
    )
} 'Aktive oder nicht sicher auslesbare Queue-Zustaende loesen keine zusaetzliche Provideranforderung aus.'

Invoke-SmdCheck 'Abgeschlossene Refreshes ohne Overview wechseln in failed statt pending' {
    return (
        (Test-SmdContains $MDBListRetryMethodText 'ProviderRefreshAbgeschlossenOhneOverview') -and
        (Test-SmdContains $MDBListRetryMethodText 'failed\|') -and
        (Test-SmdContains $MDBListRetryMethodText 'WartezeitNachProviderfehler') -and
        (Test-SmdContains $MDBListRetryMethodText 'RetryNachProviderfehler') -and
        (Test-SmdContains $MDBListRetryMethodText 'ProviderRefreshNachMarker=ja')
    )
} 'Der Backoff startet erst nach einem tatsaechlich abgeschlossenen Providerlauf ohne gespeicherte Beschreibung.'

Invoke-SmdCheck 'Wiederaufnahme eines verwaisten pending-Auftrags erhoeht nicht den Provider-Fehlversuchszähler' {
    return (
        $MDBListRetryMethodText.Contains('cachedItem, markerPath, attempts, itemTitle, mediaType') -and
        (Test-SmdContains $MDBListRetryMethodText 'VerwaisterProviderauftrag')
    )
} 'Reine Queue-Übergabefehler zaehlen nicht als erfolglose Metadatenprovider-Ausfuehrung.'

Invoke-SmdCheck 'Emby erhaelt die Provider-IDs zur eindeutigen Zuordnung' {
    return (
        (Test-SmdContains $ChannelText 'providerIds\["Tmdb"\]') -and
        (Test-SmdContains $ChannelText 'providerIds\["Imdb"\]') -and
        (Test-SmdContains $ChannelText 'providerIds\["Tvdb"\]')
    )
} 'TMDb, IMDb und TVDb werden an Emby weitergegeben.'

Invoke-SmdCheck 'Es gibt keine separate MDBList-Sprachbridge mehr' {
    $BridgePath = Join-Path $Root 'src\SmartMediaDiscovery.ChannelPoC\SmdChannelMetadataLanguageBridge.cs'
    $DetectorPath = Join-Path $Root 'src\SmartMediaDiscovery.ChannelPoC\SmdMetadataLanguageDetector.cs'
    return (
        -not (Test-Path -LiteralPath $BridgePath -PathType Leaf) -and
        -not (Test-Path -LiteralPath $DetectorPath -PathType Leaf) -and
        -not (Test-SmdContains $ChannelText 'SmdChannelMetadataLanguageBridge') -and
        -not (Test-SmdContains $ChannelText 'ProcessFullInventoryMigrationAsync')
    )
} 'Keine parallelen Refreshjobs und kein zweiter gespeicherter Sprachdatenbestand.'

Invoke-SmdCheck 'Film-, Serien- und gemischte MDBList-Pfade bleiben vorhanden' {
    return (
        (Test-SmdContains $ChannelText 'GetMDBListItems') -and
        (Test-SmdContains $ChannelText 'GetMDBListSeriesItems') -and
        (Test-SmdContains $ChannelText 'GetMDBListMixedItems')
    )
} 'Listen, Poster, IDs und Bestandszuordnung bleiben getrennt von der Beschreibung.'

# ---------------------------------------------------------------------------
# 6. Setup und Installationssicherheit
# ---------------------------------------------------------------------------


$EngineText = Get-SmdText 'setup\SMD.Setup\InstallerEngine.cs'
$SetupModelsText = Get-SmdText 'setup\SMD.Setup\InstallerModels.cs'
$FirewallText = Get-SmdText 'setup\SMD.Setup\FirewallManager.cs'
$ConsentText = Get-SmdText 'setup\SMD.Setup\FirewallConsentForm.cs'
$UninstallText = Get-SmdText 'setup\SMD.Setup\UninstallOptionsForm.cs'
$MainFormText = Get-SmdText 'setup\SMD.Setup\MainForm.cs'
$SetupInfoText = Get-SmdText 'setup\SMD.Setup\SetupInfoForm.cs'
$ValidatorText = Get-SmdText 'setup\SMD.Setup\PackageValidator.cs'
$ManifestModelText = Get-SmdText 'setup\SMD.Setup\PackageManifest.cs'

Invoke-SmdCheck 'Setup bietet Installieren, Aktualisieren, Reparieren und Deinstallieren' {
    return (
        (Test-SmdContains $SetupModelsText 'enum SetupAction') -and
        (Test-SmdContains $SetupModelsText 'Install,') -and
        (Test-SmdContains $SetupModelsText 'Update,') -and
        (Test-SmdContains $SetupModelsText 'Repair,') -and
        (Test-SmdContains $SetupModelsText 'Uninstall')
    )
} 'Vier klar getrennte Wartungsaktionen.'

Invoke-SmdCheck 'Alle Setup-Aktionen verwenden die gemeinsame Engine' {
    return (
        (Test-SmdContains $MainFormText 'RunActionAsync\(SetupAction\.Install\)') -and
        (Test-SmdContains $MainFormText 'RunActionAsync\(SetupAction\.Update\)') -and
        (Test-SmdContains $MainFormText 'RunActionAsync\(SetupAction\.Repair\)') -and
        (Test-SmdContains $MainFormText 'RunActionAsync\(SetupAction\.Uninstall\)')
    )
} 'Keine parallelen Installationspfade.'

Invoke-SmdCheck 'Setup validiert Manifest und SHA-256 vor der Installation' {
    return (
        (Test-SmdContains $ValidatorText 'SHA256\.HashData') -and
        (Test-SmdContains $ValidatorText 'manifest\.json') -and
        (Test-SmdContains $EngineText 'PackageValidator\.Validate') -and
        (Test-SmdContains $EngineText 'ExtractValidatedPayload')
    )
} 'Paket wird vor jeder Aenderung geprueft.'

Invoke-SmdCheck 'Setup prueft Emby-Prozess und Staging vor dem Austausch' {
    return (
        (Test-SmdContains $EngineText 'EnsureEmbyStopped') -and
        (Test-SmdContains $EngineText 'ValidateStagedPayload') -and
        (Test-SmdContains $EngineText 'VerifyInstalledPayload')
    )
} 'Keine Plugin-DLL-Aktualisierung bei laufendem Emby.'

Invoke-SmdCheck 'Setup besitzt einen Rollback fuer Datei- und XML-Aenderungen' {
    return (
        (Test-SmdContains $EngineText 'TryRollback') -and
        (Test-SmdContains $EngineText 'systemXmlRunBackup') -and
        (Test-SmdContains $EngineText 'RestoreOriginalFile') -and
        (Test-SmdContains $EngineText 'CopyFileAtomically')
    )
} 'Ruecksicherung bei fehlgeschlagenem Austausch.'

Invoke-SmdCheck 'Setup verwendet atomaren Dateiaustausch' {
    return (
        (Test-SmdContains $EngineText 'File\.Replace\(temporaryPath, destination') -and
        (Test-SmdContains $EngineText 'EnsureFileCanBeReplaced')
    )
} 'Gesperrte Dateien werden vor dem Austausch erkannt.'

Invoke-SmdCheck 'Firewall kann automatisch oder manuell eingerichtet werden' {
    return (
        (Test-SmdContains $FirewallText 'HNetCfg\.FwPolicy2') -and
        (Test-SmdContains $ConsentText 'FirewallChoice\.Manual') -and
        (Test-SmdContains $ConsentText 'Ohne automatische Firewall-Einrichtung fortfahren')
    )
} 'Manuelle Alternative bleibt verfuegbar.'

Invoke-SmdCheck 'Interner Backend-Port wird als lokal begrenzt erklaert' {
    return (
        (Test-SmdContains $ConsentText 'NICHT für andere Geräte') -and
        (Test-SmdContains $ConsentText 'keine Router-') -and
        (Test-SmdContains $ConsentText 'Administratorrechte')
    )
} 'Keine Router- oder FRITZ!Box-Portfreigabe fuer den internen Port.'

Invoke-SmdCheck 'Deinstallation behaelt Konfiguration standardmaessig' {
    return (
        (Test-SmdContains $UninstallText 'Einstellungen behalten') -and
        (Test-SmdContains $UninstallText 'DeleteConfigurationFiles') -and
        (Test-SmdContains $EngineText 'FindSmdConfigurationFiles')
    )
} 'API-Schluessel und Listen werden nicht ungefragt geloescht.'

Invoke-SmdCheck 'Setup zeigt die Paketversion dynamisch aus dem Manifest' {
    return (
        (Test-SmdContains $MainFormText 'TryReadProductVersion') -and
        (Test-SmdContains $ValidatorText 'manifest\.ProductVersion') -and
        (Test-SmdContains $MainFormText 'SMD-Version')
    )
} 'Keine fest eingebaute Produktversionsnummer im Setup.'

Invoke-SmdCheck 'Setup-Build legt SMD-Setup.exe im Projekt-Hauptverzeichnis ab' {
    return (
        (Test-SmdContains $SetupBuilderText '\$SetupOutputExe\s*=\s*Join-Path \$Root') -and
        $SetupBuilderText.Contains('$SetupOutputExe = Join-Path $Root ''SMD-Setup.exe''') -and
        $SetupBuilderText.Contains('Copy-Item -LiteralPath $SetupPublishExe -Destination $SetupOutputExe') -and
        $SetupBuilderText.Contains('Remove-Item -LiteralPath $LegacyReleaseSetupExe')
    )
} 'Release-Unterordner ist nicht das finale Ziel.'

Invoke-SmdCheck 'Paketmanifestmodell wird an die Installationsengine weitergereicht' {
    return (
        (Test-SmdContains $ManifestModelText 'PackageManifest') -and
        (Test-SmdContains $ValidatorText 'manifest\);') -and
        (Test-SmdContains $EngineText 'validation\.Manifest')
    )
} 'Validiertes Manifest bleibt typisiert.'

Invoke-SmdCheck 'Setup-Info enthaelt Sicherheits- und Drittanbieterhinweise' {
    return (
        (Test-SmdContains $SetupInfoText 'Windows-Firewall') -and
        (Test-SmdContains $SetupInfoText 'THIRD-PARTY-NOTICES')
    )
} 'Nutzer bekommt Port- und Lizenzinformationen.'

# ---------------------------------------------------------------------------
# 7. Optionale echte Build- und Laufzeittests
# ---------------------------------------------------------------------------
Write-Section '7/7 - Optionale Build- und Laufzeittests'

if ($Build) {
    $DotNet = Get-Command dotnet -ErrorAction SilentlyContinue
    if (-not $DotNet) {
        Invoke-SmdCheck 'dotnet SDK verfuegbar' { return $false } 'dotnet wurde nicht gefunden.'
    }
    else {
        $SdkOutput = @(& dotnet --list-sdks)
        $HasSdk10 = $false
        foreach ($Sdk in $SdkOutput) {
            if ($Sdk -match '^(\d+)\.' -and [int]$Matches[1] -ge 10) { $HasSdk10 = $true }
        }
        Invoke-SmdCheck '.NET SDK 10 oder neuer' { return $HasSdk10 } ($SdkOutput -join '; ')

        if ($HasSdk10) {
            $BuildProjects = @(
                'src\SmartMediaDiscovery.ChannelPoC\SmartMediaDiscovery.ChannelPoC.csproj',
                'gateway\SMD.SearchGateway\SMD.SearchGateway.csproj',
                'setup\SMD.Setup\SMD.Setup.csproj',
                'tests\MDBListPagination.Tests\MDBListPagination.Tests.csproj'
            )
            $BuildFailuresBefore = $script:Failed
            foreach ($ProjectPath in $BuildProjects) {
                $FullProjectPath = Join-Path $Root $ProjectPath
                Invoke-SmdCheck ('Build: ' + $ProjectPath) {
                    & dotnet build $FullProjectPath --configuration Release
                    return ($LASTEXITCODE -eq 0)
                } 'Kompilierung ohne Installation.'
            }
            if ($script:Failed -eq $BuildFailuresBefore) {
                $PaginationTestProject = Join-Path $Root 'tests\MDBListPagination.Tests\MDBListPagination.Tests.csproj'
                Invoke-SmdCheck 'MDBList-Paginierungslaufzeittests' {
                    & dotnet run --no-build --configuration Release --project $PaginationTestProject
                    return ($LASTEXITCODE -eq 0)
                } 'Prueft 250, 500, 1.000, 1.001 und 2.500 Eintraege sowie fehlende Header, Duplikate und unvollstaendige Seiten.'
            }
            else {
                Write-SmdSkip 'MDBList-Paginierungslaufzeittests' 'Mindestens ein Buildprojekt ist fehlgeschlagen.'
            }
        }
    }
}
else {
    Write-SmdSkip 'Kompilierung' 'Optional mit .\Test-SMD.ps1 -Build starten.'
}

if ($Live) {
    $ProgramData = Join-Path $env:APPDATA 'Emby-Server\programdata'
    $PortFile = Join-Path (Join-Path $ProgramData 'SmartMediaDiscovery') 'gateway-ports.json'
    if (-not (Test-Path -LiteralPath $PortFile -PathType Leaf)) {
        Write-SmdSkip 'Emby/SMD-Livepruefung' 'gateway-ports.json wurde nicht gefunden; Emby/SMD ist auf diesem PC eventuell nicht installiert.'
    }
    else {
        try {
            $PortSettings = Get-Content -LiteralPath $PortFile -Raw | ConvertFrom-Json
            $ClientPort = [int]$PortSettings.ClientPort
            $BackendPort = [int]$PortSettings.BackendPort
            Invoke-SmdCheck 'Gateway-Health antwortet mit HTTP 200' {
                $Request = [System.Net.HttpWebRequest]::Create("http://127.0.0.1:$ClientPort/__smdgateway/health")
                $Request.Method = 'GET'
                $Request.Timeout = 8000
                $Response = $null
                try {
                    $Response = [System.Net.HttpWebResponse]$Request.GetResponse()
                    $Reader = New-Object System.IO.StreamReader($Response.GetResponseStream())
                    try {
                        $Payload = $Reader.ReadToEnd() | ConvertFrom-Json
                        return ([int]$Response.StatusCode -eq 200 -and $Payload.Status -eq 'ok' -and $Payload.Component -eq 'SMD.SearchGateway')
                    }
                    finally { $Reader.Dispose() }
                }
                finally { if ($Response) { $Response.Close() } }
            } ('ClientPort ' + $ClientPort)

            $ArtworkVersionMatch = [regex]::Match($VersionText, '(?m)^Artwork-URL-Revision\s+(?<revision>\d+)')
            $ArtworkRevision = if ($ArtworkVersionMatch.Success) { $ArtworkVersionMatch.Groups['revision'].Value } else { '' }
            $LiveAssets = @(
                'nav-filme.png','nav-serien.png','nav-filme-serien.png','nav-musik.png',
                'nav-benachrichtigungen.png','nav-suche.png','nav-sonstige-listen.png','nav-mdblist.png',
                'about-smd.png','smd-fallback-poster.png','smd-fallback-photo.png',
                'help-settings.png','help-movies.png','help-series.png','help-music.png',
                'help-mixed.png','help-global-search.png','help-notifications.png',
                'help-technical.png','help-sources.png'
            )
            foreach ($Asset in $LiveAssets) {
                Invoke-SmdCheck ('Artwork-Endpunkt: ' + $Asset) {
                    $Uri = "http://127.0.0.1:$BackendPort/emby/SMD/Artwork/" + [Uri]::EscapeDataString($Asset) + '?v=' + $ArtworkRevision
                    $Request = [System.Net.HttpWebRequest]::Create($Uri)
                    $Request.Method = 'GET'
                    $Request.Timeout = 8000
                    $Request.ReadWriteTimeout = 8000
                    $Response = $null
                    $Stream = $null
                    try {
                        $Response = [System.Net.HttpWebResponse]$Request.GetResponse()
                        $Stream = $Response.GetResponseStream()
                        $Signature = New-Object byte[] 8
                        $Read = $Stream.Read($Signature, 0, 8)
                        $Expected = [byte[]](137,80,78,71,13,10,26,10)
                        if ($Read -ne 8 -or $Response.ContentType -notmatch '^image/png') { return $false }
                        for ($Index = 0; $Index -lt 8; $Index++) {
                            if ($Signature[$Index] -ne $Expected[$Index]) { return $false }
                        }
                        return ([int]$Response.StatusCode -eq 200)
                    }
                    finally {
                        if ($Stream) { $Stream.Dispose() }
                        if ($Response) { $Response.Close() }
                    }
                } 'HTTP 200 und gueltige PNG-Signatur.'
            }
        }
        catch {
            Invoke-SmdCheck 'Live-Konfiguration lesbar' { return $false } $_.Exception.Message
        }
    }
}
else {
    Write-SmdSkip 'Emby/SMD-Livepruefung' 'Optional mit .\Test-SMD.ps1 -Live starten.'
}

Write-Host ''
Write-Host '============================================' -ForegroundColor DarkCyan
Write-Host ('Ergebnis: ' + $script:Passed + ' bestanden | ' + $script:Failed + ' fehlgeschlagen | ' + $script:Skipped + ' uebersprungen') -ForegroundColor $(if ($script:Failed -eq 0) { 'Green' } else { 'Red' })
Write-Host '============================================' -ForegroundColor DarkCyan

if ($script:Failed -gt 0) {
    Write-Host 'Pruefung fehlgeschlagen. Build/Installation nicht starten, bevor die Fehler behoben sind.' -ForegroundColor Red
    exit 1
}
Write-Host 'Alle ausgefuehrten Pruefungen bestanden.' -ForegroundColor Green
if (-not $Build) { Write-Host 'Hinweis: Ein .NET-Build wurde nicht ausgefuehrt. Bei Bedarf Test-SMD.ps1 -Build starten.' -ForegroundColor Yellow }
if (-not $Live) { Write-Host 'Hinweis: Emby-Livepruefungen wurden nicht ausgefuehrt. Bei Bedarf Test-SMD.ps1 -Live starten.' -ForegroundColor Yellow }
exit 0
