<#
.SYNOPSIS
    Sets up a repository for a new MelonLoader version (0.6+): game assemblies, build, then the version is added to
    "melonLoaderVersions" of its scripts\settings.json (released from then on: create-release-tag.ps1 builds it,
    package-release.ps1 zips it). ModLib (GuiGuBaHuang-ModLib) or a mod using ModLib (-RepoRoot <mod repository>: the
    ModLib of its submodule must have that version committed, ModLib first).

.DESCRIPTION
    1. scripts\project\update-game-assemblies.ps1 -MelonVersion <version>: the MelonLoader package (-PackagePath: a
       folder or zip, e.g. MelonLoader.x64 downloaded by hand; empty: MelonLoader.x64.zip of its GitHub release), the
       game assemblies of that version made from the installed game (game-assemblies\ml-<version>, git-ignored).
    2. scripts\project\build-ml-variant.ps1 -RepoRoot <repository> -MelonVersion <version> (unless -NoBuild):
       <modProject>\debug-ml-<version> (to commit).
    3. "melonLoaderVersions" of <repository>\scripts\settings.json: the version added (nothing when it is there
       already). Only when 1 and 2 succeeded.
    The game's own MelonLoader is 0.5.4 (the build of debug\<mod folder>): not a version for this list.
    Keep ASCII-only (Windows PowerShell 5.1 reads BOM-less scripts as ANSI).

.EXAMPLE
    .\scripts\setup\add-melonloader-version.ps1 -MelonVersion 0.7.3
    .\scripts\setup\add-melonloader-version.ps1 -MelonVersion 0.7.3 -PackagePath C:\Downloads\MelonLoader.x64
    .\GuiGuBaHuang-ModLib\scripts\setup\add-melonloader-version.ps1 -RepoRoot . -MelonVersion 0.7.3   (in a mod repository)
#>
param(
    [Parameter(Mandatory = $true)][string]$MelonVersion,
    [string]$PackagePath,
    [string]$RepoRoot,
    [switch]$NoBuild
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
$modLib = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$project = Join-Path $modLib 'scripts\project'
if (-not $RepoRoot) { $RepoRoot = "$(git rev-parse --show-toplevel 2>$null)".Trim(); if (-not $RepoRoot) { $RepoRoot = $modLib } }
$RepoRoot = (Resolve-Path -LiteralPath $RepoRoot).Path.TrimEnd('\', '/')
$settingsFile = Join-Path $RepoRoot 'scripts\settings.json'
$modProject = (Read-JsonFile $settingsFile).modProject
$releaseName = (Read-JsonFile (Join-Path $RepoRoot "$modProject\scripts\settings.json")).releaseName

$MelonVersion = $MelonVersion.Trim().TrimStart('v', 'V')
$PackagePath = "$PackagePath".Trim().Trim('"')
if ($MelonVersion -notmatch '^\d+\.\d+\.\d+$') { throw "Not a MelonLoader version: '$MelonVersion' (e.g. 0.7.3)" }
if ([version]$MelonVersion -lt [version]'0.6.0') { throw "MelonLoader $MelonVersion`: this list is for 0.6+ (the game's 0.5.4 is the normal build, debug\Mod_flQrxq)" }
if ($PackagePath -and -not (Test-Path -LiteralPath $PackagePath)) { throw "No package at '$PackagePath'" }

Write-Title "$releaseName for MelonLoader $MelonVersion"

# 1. game assemblies (a package given: used again, the assemblies made again with it)
$args1 = @('-MelonVersion', $MelonVersion)
if ($PackagePath) { $args1 += @('-PackagePath', $PackagePath, '-Force') }
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $project 'update-game-assemblies.ps1') @args1
if ($LASTEXITCODE -ne 0) { Write-Err "update-game-assemblies.ps1 failed ($LASTEXITCODE): settings not changed"; exit 1 }

# 2. build
if (-not $NoBuild) {
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $project 'build-ml-variant.ps1') -RepoRoot $RepoRoot -MelonVersion $MelonVersion
    if ($LASTEXITCODE -ne 0) {
        Write-Err "build-ml-variant.ps1 failed ($LASTEXITCODE): settings not changed (fix the sources for MelonLoader $MelonVersion, see docs\guide\07-Build-Deploy.md)"
        exit 1
    }
}

# 3. settings (text edit: the rest of the file stays as it is)
$text = [IO.File]::ReadAllText($settingsFile)
$current = @((Read-JsonFile $settingsFile).melonLoaderVersions | Where-Object { $_ })
if ($current -contains $MelonVersion) {
    Write-Ok "MelonLoader $MelonVersion already in melonLoaderVersions ($($current -join ', '))"
}
else {
    $nl = if ($text.Contains("`r`n")) { "`r`n" } else { "`n" }
    $all = @($current + $MelonVersion | Sort-Object { [version]$_ })
    $array = "[$nl" + (($all | ForEach-Object { "        `"$_`"" }) -join ",$nl") + "$nl    ]"
    $rx = [regex]'"melonLoaderVersions"\s*:\s*\[[^\]]*\]'
    if ($rx.IsMatch($text)) { $text = $rx.Replace($text, "`"melonLoaderVersions`": $array", 1) }
    else { $text = [regex]::Replace($text, '\s*\}\s*$', ",$nl    `"melonLoaderVersions`": $array$nl}") }
    $null = $text | ConvertFrom-Json
    [IO.File]::WriteAllText($settingsFile, $text, (New-Object Text.UTF8Encoding $false))
    Write-Ok "melonLoaderVersions: $($all -join ', ') (scripts\settings.json)"
}

Write-Host ''
Write-Info "Next: commit scripts\settings.json and $modProject\debug-ml-$MelonVersion in $RepoRoot; the next release"
Write-Info "(Release: Tag $releaseName) builds and zips $releaseName-<version>-ml-$MelonVersion.zip, and asks the Nexus file id of that zip"
Write-Info "(Setup: Nexus Mods). Test in the game first: run-ml-variant.ps1 -RepoRoot $RepoRoot -MelonVersion $MelonVersion"
