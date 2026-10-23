<#
.SYNOPSIS
    Installs MORDHUO: clones ModernUO and ClassicUO at the tested commits, applies the MORDHUO
    patches, builds both and GTUO (the living town) and writes a local configuration.

.PARAMETER UODir
    Your Ultima Online Classic client folder (the one holding the .uop/.mul data files).
    MORDHUO reads it in place and never writes to it.

.PARAMETER ClientVersion
    The client version, e.g. 7.0.114.65. Read from client.exe in UODir when omitted.

.PARAMETER NoBuild
    Clone, patch and configure only.

.PARAMETER NoGtuo
    Leave GTUO out: no townsfolk, MORDHUO's combat and movement only. Running the installer again
    without it turns GTUO back on.

.EXAMPLE
    .\install.ps1 -UODir "C:\Program Files (x86)\Electronic Arts\Ultima Online Classic"
#>
param(
    [Parameter(Mandatory = $true)][string]$UODir,
    [string]$ClientVersion,
    [switch]$NoBuild,
    [switch]$NoGtuo
)

$ErrorActionPreference = 'Stop'
$Root = $PSScriptRoot
$Repos = Join-Path $Root 'repos'

function Step($text) { Write-Host "`n== $text" -ForegroundColor Cyan }

function Run {
    param([string]$Exe, [string[]]$Arguments)
    & $Exe @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Exe $($Arguments -join ' ') failed (exit $LASTEXITCODE)" }
}

# --- Prerequisites -----------------------------------------------------------------------------

Step 'Checking prerequisites'

foreach ($tool in 'git', 'dotnet') {
    if (-not (Get-Command $tool -ErrorAction SilentlyContinue)) { throw "$tool was not found on PATH." }
}

$sdks = (& dotnet --list-sdks) -join "`n"
if ($sdks -notmatch '(?m)^10\.') { throw '.NET 10 SDK not found (dotnet --list-sdks). Install it from https://dotnet.microsoft.com/download' }

$UODir = (Resolve-Path $UODir).Path
$hasData = (Test-Path (Join-Path $UODir 'tiledata.mul')) -or (Get-ChildItem $UODir -Filter '*.uop' -ErrorAction SilentlyContinue)
if (-not $hasData) { throw "No Ultima Online data files in $UODir" }

if (-not $ClientVersion) {
    $exe = Join-Path $UODir 'client.exe'
    if (-not (Test-Path $exe)) { throw "No client.exe in $UODir to read the version from; pass -ClientVersion (e.g. 7.0.114.65)." }
    $v = (Get-Item $exe).VersionInfo
    $ClientVersion = '{0}.{1}.{2}.{3}' -f $v.FileMajorPart, $v.FileMinorPart, $v.FileBuildPart, $v.FilePrivatePart
}
Write-Host "UO data:        $UODir"
Write-Host "Client version: $ClientVersion"

# Server and client must read the same map. ModernUO prefers mapN.mul, ClassicUO the .uop.
foreach ($n in 0..5) {
    if ((Test-Path (Join-Path $UODir "map$n.mul")) -and (Test-Path (Join-Path $UODir "map${n}LegacyMUL.uop"))) {
        Write-Warning "map$n.mul and map${n}LegacyMUL.uop are both present. If the .mul is an old leftover, server and client will disagree about the map (movement refused). See README, Troubleshooting."
    }
}

# --- Clone and patch ---------------------------------------------------------------------------

$upstream = Get-Content (Join-Path $Root 'patches\upstream.json') -Raw | ConvertFrom-Json

# git am records a committer; supply one if git has no identity configured.
$identity = @()
if (-not (& git config user.email)) { $identity = @('-c', 'user.name=MORDHUO installer', '-c', 'user.email=installer@mordhuo.invalid') }

$projects = @(
    @{ Key = 'modernuo'; Dir = 'ModernUO'; Submodules = $false },
    @{ Key = 'classicuo'; Dir = 'ClassicUO'; Submodules = $true }
)

foreach ($p in $projects) {
    $info = $upstream.($p.Key)
    $dir = Join-Path $Repos $p.Dir

    if (Test-Path $dir) { throw "$dir already exists. Delete the repos folder to reinstall." }

    Step "Cloning $($p.Dir) at $($info.commit.Substring(0, 9))"
    Run git @('clone', '--quiet', $info.url, $dir)
    Run git @('-C', $dir, 'checkout', '--quiet', '-B', 'mordhuo', $info.commit)

    if ($p.Submodules) {
        Run git @('-C', $dir, 'submodule', 'update', '--init', '--recursive', '--quiet')
    }

    Step "Applying the MORDHUO patch to $($p.Dir)"
    $patches = Get-ChildItem (Join-Path $Root "patches\$($p.Key)") -Filter '*.patch' | Sort-Object Name
    Run git ($identity + @('-C', $dir, 'am', '--quiet', '--whitespace=nowarn') + ($patches | ForEach-Object { $_.FullName }))
}

# --- Build -------------------------------------------------------------------------------------

$modernuo = Join-Path $Repos 'ModernUO'
$classicuo = Join-Path $Repos 'ClassicUO'
$clientDir = Join-Path $classicuo 'bin\Release\net10.0'

if (-not $NoBuild) {
    $arch = if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'arm64' } else { 'x64' }

    Step 'Building the server (a few minutes)'
    Push-Location $modernuo
    try { Run dotnet @('run', '--project', 'Projects/BuildTool/BuildTool.csproj', '--', 'release', 'win', $arch) }
    finally { Pop-Location }

    if (-not $NoGtuo) {
        # Builds into the server's Distribution\Assemblies and installs GTUO\config beside its configuration.
        Step 'Building GTUO'
        Run dotnet @('build', (Join-Path $Root 'GTUO\server\GTUO.csproj'), '-c', 'Release', '-nologo', '-v', 'quiet')
    }

    Step 'Building the client'
    Run dotnet @('build', (Join-Path $classicuo 'src\ClassicUO.Client\ClassicUO.Client.csproj'), '-c', 'Release', '-nologo', '-v', 'quiet')
}

# --- Configure ---------------------------------------------------------------------------------

Step 'Writing configuration'

# The data path as it must appear inside a JSON string.
$jsonDir = ($UODir | ConvertTo-Json).Trim('"')

function Write-Template($template, $target) {
    if (Test-Path $target) {
        Write-Host "kept existing $target"
        return
    }
    New-Item -ItemType Directory -Force (Split-Path $target) | Out-Null
    $text = (Get-Content (Join-Path $Root "config\$template") -Raw).Replace('{{UO_DIR}}', $jsonDir).Replace('{{CLIENT_VERSION}}', $ClientVersion)
    [IO.File]::WriteAllText($target, $text)
    Write-Host "wrote $target"
}

$serverConfig = Join-Path $modernuo 'Distribution\Configuration'
Write-Template 'modernuo.json' (Join-Path $serverConfig 'modernuo.json')
Write-Template 'expansion.json' (Join-Path $serverConfig 'expansion.json')
Write-Template 'settings.json' (Join-Path $clientDir 'settings.json')

# GTUO is a content assembly of its own: ModernUO loads it when assemblies.json lists it after UOContent.dll.
$assemblies = Join-Path $modernuo 'Distribution\Data\assemblies.json'
$gtuoDll = Join-Path $modernuo 'Distribution\Assemblies\GTUO.dll'
$listed = @((Get-Content $assemblies -Raw | ConvertFrom-Json) | Where-Object { $_ -ne 'GTUO.dll' })
$gtuoOn = -not $NoGtuo -and (Test-Path $gtuoDll)
if ($gtuoOn) {
    $at = [Array]::IndexOf($listed, 'UOContent.dll') + 1
    $listed = @($listed[0..($at - 1)]) + 'GTUO.dll' + @(if ($at -lt $listed.Count) { $listed[$at..($listed.Count - 1)] })
}
$json = "[`n" + (($listed | ForEach-Object { '  "' + $_ + '"' }) -join ",`n") + "`n]`n"
[IO.File]::WriteAllText($assemblies, $json)
Write-Host ("GTUO " + $(if ($gtuoOn) { 'on' } else { 'off' }) + " ($assemblies)")

Step 'Done'
Write-Host @"
Server: $modernuo\Distribution\ModernUO.exe
        The first start asks you to create the owner (administrator) account.
Client: $clientDir\cuo.exe
        Start it from its own folder (double-click it in Explorer); log in with that account.
Then see README.md: Playing, and GTUO for the townsfolk and their voices.
"@
