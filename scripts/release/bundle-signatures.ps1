<#
.SYNOPSIS
  Writes ModSignatures.json: the signed builds of a release in one file (the manifest and the signature of each signed
  Mod_<id> folder), to attach to the GitHub release (a website reads it: docs/guide/10-Signing.md). Shared by the
  repositories using ModLib.

.DESCRIPTION
  Run it after sign-mod.ps1 signed every folder released. Builds: -Folders ("<path>" or "<variant>=<path>"), else every
  signed Mod_<id> folder of the project (-Project, else "modProject" of <repo>/scripts/settings.json):
  <ProjectId>/debug/Mod_<id> (variant null) and <ProjectId>/debug-ml-<ver>/Mod_<id> (variant "debug-ml-<ver>").
  A folder without ModSignature.json / .sig is refused (sign it first), as two builds of the same variant.
  Format: {"v":1,"builds":[{"variant":null|"<[A-Za-z0-9._-]{1,40}>","manifest":"<base64 of the exact bytes of
  ModSignature.json>","sig":"<ModSignature.sig text>"}]}, at most 8 builds. The file itself is not signed: each manifest
  is checked with the keys of the key source of the mod. Output: -Out, else ModSignatures.json in the temp folder.
  Repository: -RepoRoot, else the git repository of the current folder.

.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File GuiGuBaHuang-ModLib/scripts/release/bundle-signatures.ps1 -Out release/ModSignatures.json
#>
param(
    [string]$RepoRoot,
    [string]$Project,
    [string[]]$Folders,
    [string]$Out
)

$ErrorActionPreference = "Stop"

$MANIFEST_NAME = "ModSignature.json"
$SIGNATURE_NAME = "ModSignature.sig"
$MAX_BUILDS = 8

if (-not $RepoRoot) {
    try { $RepoRoot = (& git rev-parse --show-toplevel 2>$null) } catch { $RepoRoot = $null }
    if (-not $RepoRoot -and -not $Folders) { throw "Not in a git repository: pass -RepoRoot or -Folders" }
}
if ($RepoRoot) { $RepoRoot = (Resolve-Path -LiteralPath $RepoRoot).Path }

# builds: variant -> folder
$builds = New-Object System.Collections.Generic.List[object]
if ($Folders) {
    foreach ($f in $Folders) {
        $variant = $null
        $path = $f
        $eq = $f.IndexOf('=')
        if ($eq -gt 0 -and -not (Test-Path -LiteralPath $f)) { $variant = $f.Substring(0, $eq); $path = $f.Substring($eq + 1) }
        $builds.Add([pscustomobject]@{ Variant = $variant; Folder = (Resolve-Path -LiteralPath $path).Path })
    }
} else {
    if (-not $Project) {
        $common = Join-Path $RepoRoot "scripts/settings.json"
        if (Test-Path -LiteralPath $common) { $Project = (Get-Content -LiteralPath $common -Raw | ConvertFrom-Json).modProject }
    }
    if (-not $Project) { throw "No project: pass -Project or -Folders" }
    $root = Join-Path $RepoRoot $Project
    foreach ($dir in @(Get-ChildItem -LiteralPath $root -Directory | Where-Object { $_.Name -eq "debug" -or $_.Name -like "debug-ml-*" } | Sort-Object Name)) {
        $variant = $null
        if ($dir.Name -ne "debug") { $variant = $dir.Name }
        foreach ($mod in @(Get-ChildItem -LiteralPath $dir.FullName -Directory -Filter "Mod_*")) {
            if (-not (Test-Path -LiteralPath (Join-Path $mod.FullName $MANIFEST_NAME))) {
                Write-Warning "$($mod.FullName) is not signed: left out (sign-mod.ps1 -ModFolder to include it)"
                continue
            }
            $builds.Add([pscustomobject]@{ Variant = $variant; Folder = $mod.FullName })
        }
    }
}

if ($builds.Count -eq 0) { throw "No signed build found" }
if ($builds.Count -gt $MAX_BUILDS) { throw "$($builds.Count) builds: at most $MAX_BUILDS" }

$seen = @{}
$items = @()
foreach ($b in $builds) {
    $key = if ($null -eq $b.Variant) { "" } else { $b.Variant }
    if ($b.Variant -ne $null -and $b.Variant -notmatch '^[A-Za-z0-9._-]{1,40}$') { throw "Variant '$($b.Variant)': [A-Za-z0-9._-], 40 characters at most" }
    if ($seen.ContainsKey($key)) { throw "Two builds of variant '$key'" }
    $seen[$key] = $true
    $mf = Join-Path $b.Folder $MANIFEST_NAME
    $sf = Join-Path $b.Folder $SIGNATURE_NAME
    if (-not (Test-Path -LiteralPath $mf) -or -not (Test-Path -LiteralPath $sf)) { throw "$($b.Folder) is not signed ($MANIFEST_NAME / $SIGNATURE_NAME): sign-mod.ps1 first" }
    $bytes = [System.IO.File]::ReadAllBytes($mf)
    if ($bytes.Length -gt 256KB) { throw "$mf is larger than 256 KB" }
    $items += [ordered]@{
        variant  = $b.Variant
        manifest = [Convert]::ToBase64String($bytes)
        sig      = ([System.IO.File]::ReadAllText($sf)).Trim()
    }
    $name = if ($null -eq $b.Variant) { "(main)" } else { $b.Variant }
    Write-Host "  $name : $($b.Folder)"
}

$json = [ordered]@{ v = 1; builds = $items } | ConvertTo-Json -Depth 5
if (-not $Out) { $Out = Join-Path ([System.IO.Path]::GetTempPath()) "ModSignatures.json" }
$outDir = Split-Path -Parent ([System.IO.Path]::GetFullPath($Out))
if (-not (Test-Path -LiteralPath $outDir)) { New-Item -ItemType Directory -Path $outDir | Out-Null }
[System.IO.File]::WriteAllText([System.IO.Path]::GetFullPath($Out), $json, (New-Object System.Text.UTF8Encoding $false))
$size = (Get-Item -LiteralPath $Out).Length
if ($size -gt 2MB) { throw "$Out is $size bytes: at most 2 MB" }
Write-Host "Written $Out ($($items.Count) build(s), $size bytes): attach it to the GitHub release" -ForegroundColor Green
