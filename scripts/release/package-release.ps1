<#
.SYNOPSIS
  Zips the release of a project of a repository using ModLib (shared: GuiGuBaHuang-ModLib/scripts/release).

.DESCRIPTION
  The zip is the whole build output folder <ProjectId>/debug/<modName> (DLLs, ModConf, ModImg, SteamImg,
  ModExportData.cache), named <releaseName>-<version>.zip, + dist/release-notes.md. With -PrepareResources (the CI)
  it first runs <ProjectId>/scripts/build-project.ps1 -ResourcesOnly: the committed DLLs + the copy of ModConf/ModImg/
  SteamImg. Repository, projects, targets and tags: _release.ps1 (each repository releases its own projects).
  With -Tag (the CI) the target comes from the tag and the build stops when the tag does not match the version of the
  source code.
  Builds for other MelonLoader versions ("melonLoaderVersions" of <repo>/scripts/settings.json: _release.ps1
  Get-MelonVariants): one more zip per version, <releaseName>-<version>-ml-<MelonLoader version>.zip = the mod folder
  (resources of debug/<modName>, the DLLs of <ProjectId>/debug-ml-<version>/<modName>/ModCode/dll), + Mods/ for ModLib
  (the loader of the game's code mods for that MelonLoader; a mod needs the zip of ModLib for that MelonLoader). It stops when such a build is missing, of another version or changed
  since its build.json (built and committed before the tag: build-ml-variant.ps1, checked by create-release-tag.ps1).
  The Steam Workshop gets only the build for the game's MelonLoader 0.5.4.
  With -Sign (the CI) each mod folder zipped is signed first (sign-mod.ps1: ModSignature.json + .sig, the folder of
  each zip as it is), and dist/ModSignatures.json holds every signed build (bundle-signatures.ps1, attached to the GitHub
  release). Private key: the environment variables MOD_SIGNING_KEY_<mod id> / MOD_SIGNING_KEY_ID_<mod id> (several
  mods in a repository), else MOD_SIGNING_KEY / MOD_SIGNING_KEY_ID (the secrets of the repository). No key: not signed,
  a warning (docs/guide/10-Signing.md).

.EXAMPLE
  pwsh ./scripts/release/package-release.ps1 -Tag ModLib-2.2.36 -PrepareResources -GitHubOutput      (GuiGuBaHuang-ModLib)
  pwsh ./GuiGuBaHuang-ModLib/scripts/release/package-release.ps1 -Tag Taoist-6.1.06 -PrepareResources -GitHubOutput
#>
param(
    [string]$Target,
    [string]$RepoRoot,
    [string]$Tag,
    [string]$OutDir = "dist",
    [switch]$PrepareResources,
    [switch]$Sign,
    [switch]$GitHubOutput
)

$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "_release.ps1")
Initialize-Release $RepoRoot
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

if ($Tag) {
    $Target = Get-TargetOfTag $Tag
    if (-not $Target) { throw "'$Tag' is not a release tag of $($script:ReleaseRoot) (<releaseName>-<version>)" }
}
$release = Get-ReleaseTarget $Target
if ($Tag -and $Tag -ne $release.Tag) {
    throw "Tag $Tag does not match the source code: expected $($release.Tag) ($($release.Title))"
}

$root = $script:ReleaseRoot
if (-not [System.IO.Path]::IsPathRooted($OutDir)) { $OutDir = Join-Path $root $OutDir }
if (Test-Path $OutDir) { Remove-Item $OutDir -Recurse -Force }
New-Item -ItemType Directory -Path $OutDir | Out-Null

# Zip of folders: entries "<folder name>/..." with '/' (ZipFile.CreateFromDirectory of Windows PowerShell 5.1 writes '\'),
# + files at the root of the zip ($RootFiles: entry name -> lines of text)
function New-FolderZip([string[]]$Folders, [string]$Zip, [hashtable]$RootFiles = @{}) {
    $archive = [System.IO.Compression.ZipFile]::Open($Zip, "Create")
    try {
        foreach ($name in $RootFiles.Keys) {
            $w = New-Object System.IO.StreamWriter($archive.CreateEntry($name, [System.IO.Compression.CompressionLevel]::Optimal).Open(), (New-Object System.Text.UTF8Encoding $false))
            try { $w.Write(($RootFiles[$name] -join "`r`n") + "`r`n") } finally { $w.Dispose() }
        }
        foreach ($folder in $Folders) {
            $base = (Get-Item $folder).FullName.TrimEnd('\', '/')
            $parent = Split-Path $base -Parent
            # GetFiles returns paths starting with the exact folder string given (no 8.3 / long name mismatch)
            [System.IO.Directory]::GetFiles($base, "*", [System.IO.SearchOption]::AllDirectories) | Sort-Object | ForEach-Object {
                $entry = $_.Substring($parent.Length + 1).Replace('\', '/')
                [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $_, $entry, [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
            }
        }
    } finally { $archive.Dispose() }
}

# INSTALL.txt at the root of each zip (next to the mod folder): how to install that zip. $Melon: the MelonLoader version
# of a build for another MelonLoader (zip with Mods/GGBH_MOD_ML07.dll), $null for the build of the game's MelonLoader 0.5.4.
$repoUrl = "$(git -C $root remote get-url origin 2>$null)".Trim() -replace '\.git$', '' -replace '^git@github\.com:', 'https://github.com/'
function Get-InstallText($Project, [string]$Melon, [string[]]$OtherMelons, [bool]$HasLoader) {
    $p = $Project
    $workshop = "https://steamcommunity.com/sharedfiles/filedetails/?id=$($p.ProjectId)"
    $ns = $p.ModName -replace '^Mod_', 'MOD_'
    $t = @("$($p.Name) $($p.Version)$(if ($Melon) { " for MelonLoader $Melon" }) - installation", "")
    if ($Melon -and -not $HasLoader) {
        $req = if ($p.Requires) { Get-RequiredRelease $p.Requires } else { $null }
        $lib = if ($req) { "$($req.Name)-<version>-ml-$Melon.zip ($($req.Name) $($req.Version) or newer$(if ($req.Remote) { ": $($req.Remote)/releases" }))" } else { "the zip of ModLib for MelonLoader $Melon" }
        $t += @(
            "This zip is for a game with MelonLoader 0.6 or newer (MelonLoader $Melon): the game folder has",
            "MelonLoader\net6 and MelonLoader\Il2CppAssemblies, and the first lines of MelonLoader\Latest.log show the version.",
            "The Steam game ships MelonLoader 0.5.4 (MelonLoader\Managed, Mods\GGBH_MOD.dll): it does not need this zip,",
            "subscribe on the Steam Workshop instead: $workshop",
            "",
            "Install",
            "  1. Close the game.",
            "  2. Install ModLib for this MelonLoader first: $lib.",
            "     Its INSTALL.txt: Mods\GGBH_MOD_ML07.dll into the Mods folder of the game, Mod_flQrxq into ModExportData.",
            "  3. Copy the folder $($p.ModName) of this zip into the ModExportData folder of the game (the folder of",
            "     guigubahuang.exe; create it if missing).",
            "  4. Start the game: MelonLoader\Latest.log shows ""InitModMain: $ns"" after ""InitModMain: MOD_flQrxq"".",
            "",
            "Update: close the game, delete the old $($p.ModName) folder, then copy the new one (and update ModLib when",
            "this version needs a newer one).",
            "Uninstall: delete ModExportData\$($p.ModName).",
            "",
            "Mods built for MelonLoader 0.5.4 cannot run with this MelonLoader: they are skipped (a warning in",
            "MelonLoader\Latest.log) until they have a build for it."
        )
    } elseif ($Melon) {
        $t += @(
            "This zip is for a game with MelonLoader 0.6 or newer (MelonLoader $Melon): the game folder has",
            "MelonLoader\net6 and MelonLoader\Il2CppAssemblies, and the first lines of MelonLoader\Latest.log show the version.",
            "The Steam game ships MelonLoader 0.5.4 (MelonLoader\Managed, Mods\GGBH_MOD.dll): it does not need this zip,",
            "subscribe on the Steam Workshop instead: $workshop",
            "",
            "Install",
            "  1. Close the game.",
            "  2. Copy Mods\GGBH_MOD_ML07.dll of this zip into the Mods folder of the game (the folder of guigubahuang.exe).",
            "     It loads the code mods of the game for this MelonLoader (the game's Mods\GGBH_MOD.dll is for 0.5.4 only).",
            "     Replace an older copy; keep only one.",
            "  3. Copy the folder $($p.ModName) of this zip into the ModExportData folder of the game (create it if missing).",
            "  4. Start the game: MelonLoader\Latest.log shows ""GGBH_MOD_ML07"" and ""InitModMain: $ns"".",
            "",
            "Update: close the game, delete the old $($p.ModName) folder, then steps 2 and 3 with the new zip.",
            "Uninstall: delete ModExportData\$($p.ModName) (and Mods\GGBH_MOD_ML07.dll when no other mod needs it).",
            "",
            "Other mods built for MelonLoader 0.5.4 cannot run with this MelonLoader: they are skipped (a warning in",
            "MelonLoader\Latest.log) until they have a build for it."
        )
    } else {
        $t += "For the game with its own MelonLoader 0.5.4 (the Steam game)."
        if ($OtherMelons) { $t += "A game with MelonLoader 0.6 or newer: use $($p.Name)-$($p.Version)-ml-<MelonLoader version>.zip instead ($($OtherMelons -join ', '))." }
        $t += @(
            "",
            "Steam Workshop (recommended)",
            "  Subscribe: $workshop",
            "  Steam downloads and updates the mod: nothing to copy, this zip is not needed.",
            "",
            "Without the Steam Workshop",
            "  1. Close the game.",
            "  2. Copy the folder $($p.ModName) of this zip into the ModExportData folder of the game (the folder of",
            "     guigubahuang.exe; create ModExportData if missing).",
            "  3. If you are also subscribed on the Workshop, unsubscribe: a mod must be loaded only once.",
            "",
            "Update: close the game, delete the old $($p.ModName) folder, then copy the new one.",
            "Uninstall: delete ModExportData\$($p.ModName)."
        )
    }
    if ($p.Requires -and -not ($Melon -and -not $HasLoader)) {
        $r = Get-RequiredRelease $p.Requires
        $need = if ($r) { "$($p.Requires) $($r.Version) or newer, at the top of the mod list (Steam Workshop: https://steamcommunity.com/sharedfiles/filedetails/?id=$($r.ProjectId))" } else { $p.Requires }
        $t += @("", "Requires: $need$(if ($Melon) { "; without the Workshop: its zip for MelonLoader $Melon" }).")
    }
    if ($repoUrl) { $t += @("", "Release notes and other downloads: $repoUrl/releases/tag/$($p.Name)-$($p.Version)") }
    return , $t
}

# signing (-Sign): the key of a mod (MOD_SIGNING_KEY_<mod id>, else MOD_SIGNING_KEY); $null when none
function Get-SigningKey([string]$ModId) {
    $key = [Environment]::GetEnvironmentVariable("MOD_SIGNING_KEY_$ModId")
    $id = [Environment]::GetEnvironmentVariable("MOD_SIGNING_KEY_ID_$ModId")
    if (-not $key) { $key = $env:MOD_SIGNING_KEY; $id = $env:MOD_SIGNING_KEY_ID }
    if (-not $key -or -not $id) { return $null }
    return [pscustomobject]@{ Key = $key; Id = $id }
}
$signed = @()
$sigDir = Join-Path $OutDir ".signatures"
# signs a mod folder before its zip; keeps a copy of its signature for ModSignatures.json (variant: $null = main build)
function Invoke-ModSign($Project, [string]$Folder, [string]$Variant) {
    if (-not $Sign) { return }
    $modId = $Project.ModName -replace '^Mod_', ''
    $k = Get-SigningKey $modId
    if (-not $k) { Write-Warning "$($Project.Name): no MOD_SIGNING_KEY(_$modId) / MOD_SIGNING_KEY_ID: not signed"; return }
    $old = $env:MOD_SIGNING_KEY
    try {
        $env:MOD_SIGNING_KEY = $k.Key
        & (Join-Path $PSScriptRoot "sign-mod.ps1") -RepoRoot $root -ModFolder $Folder -KeyId $k.Id -Version $Project.Version
    } finally { $env:MOD_SIGNING_KEY = $old }
    $name = if ($Variant) { $Variant } else { "main" }
    if ($release.Projects.Count -gt 1) { $name = "$($Project.ModName)-$name"; if ($Variant) { $Variant = "$($Project.ModName)-$Variant" } else { $Variant = $Project.ModName } }
    $keep = Join-Path $sigDir $name
    New-Item -ItemType Directory -Path $keep -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $Folder "ModSignature.json"), (Join-Path $Folder "ModSignature.sig") -Destination $keep -Force
    $script:signed += [pscustomobject]@{ Variant = $Variant; Folder = $keep }
}

$packages = @()
foreach ($p in $release.Projects) {
    $melons = @(Get-MelonVariants $p | ForEach-Object MelonVersion)
    Write-Host "[$($p.ProjectId)] $($p.Name) $($p.Version)" -ForegroundColor Cyan
    if ($PrepareResources) {
        & (Join-Path $root "$($p.Dir)/scripts/build-project.ps1") -ResourcesOnly
        if ($LASTEXITCODE -ne 0) { throw "build-project.ps1 -ResourcesOnly failed for $($p.ProjectId)" }
    }
    $modDir = Join-Path $root "$($p.Dir)/debug/$($p.ModName)"
    foreach ($need in @("ModCode/dll", "ModConf", "ModExportData.cache")) {
        if (-not (Test-Path (Join-Path $modDir $need))) { throw "$need missing in $modDir (run the build task first)" }
    }
    Invoke-ModSign $p $modDir $null
    $zip = Join-Path $OutDir "$($p.Name)-$($p.Version).zip"
    New-FolderZip $modDir $zip @{ "INSTALL.txt" = (Get-InstallText $p $null $melons) }
    $item = Get-Item $zip
    $packages += [pscustomobject]@{ Project = $p; Melon = $null; Zip = $item.Name; Sha256 = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLower(); Size = $item.Length }
    Write-Host ("  -> {0} ({1:N1} MB)" -f $item.Name, ($item.Length / 1MB)) -ForegroundColor Green

    # builds for other MelonLoader versions: resources of debug/<mod> + the committed DLLs of debug-ml-<version>
    foreach ($mv in Get-MelonVariants $p) {
        $errors = @(Test-MelonVariant $p $mv)
        if ($errors.Count -gt 0) { throw "MelonLoader $($mv.MelonVersion): $($errors -join '; ')" }
        $stage = Join-Path $OutDir "ml-$($mv.MelonVersion)"
        $stageMod = Join-Path $stage $p.ModName
        New-Item -ItemType Directory -Path $stageMod -Force | Out-Null
        Get-ChildItem -LiteralPath $modDir -Force | Where-Object { $_.Name -ne "ModCode" } | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $stageMod -Recurse -Force }
        Copy-Item -LiteralPath (Join-Path $mv.Path "$($p.ModName)/ModCode") -Destination $stageMod -Recurse -Force
        $folders = @($stageMod)
        $hasLoader = Test-Path -LiteralPath (Join-Path $mv.Path "Mods")
        if ($hasLoader) {
            Copy-Item -LiteralPath (Join-Path $mv.Path "Mods") -Destination $stage -Recurse -Force
            $folders += Join-Path $stage "Mods"
        }
        # the folder of this zip as it is (resources of debug/ + the DLLs of debug-ml-<version>): signed again
        Invoke-ModSign $p $stageMod "debug-ml-$($mv.MelonVersion)"
        $zip = Join-Path $OutDir "$($p.Name)-$($p.Version)-ml-$($mv.MelonVersion).zip"
        New-FolderZip $folders $zip @{ "INSTALL.txt" = (Get-InstallText $p $mv.MelonVersion $null $hasLoader) }
        Remove-Item -LiteralPath $stage -Recurse -Force
        $item = Get-Item $zip
        $packages += [pscustomobject]@{ Project = $p; Melon = $mv.MelonVersion; Zip = $item.Name; Sha256 = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLower(); Size = $item.Length }
        Write-Host ("  -> {0} ({1:N1} MB, MelonLoader {2})" -f $item.Name, ($item.Length / 1MB), $mv.MelonVersion) -ForegroundColor Green
    }
}

# every signed build in one file for the GitHub release (FPage shows the signed files of each release)
if ($signed.Count -gt 0) {
    $folders = @($signed | ForEach-Object { if ($_.Variant) { "$($_.Variant)=$($_.Folder)" } else { $_.Folder } })
    & (Join-Path $PSScriptRoot "bundle-signatures.ps1") -RepoRoot $root -Folders $folders -Out (Join-Path $OutDir "ModSignatures.json")
}
if (Test-Path -LiteralPath $sigDir) { Remove-Item -LiteralPath $sigDir -Recurse -Force }

# Release notes (Nexus links from the repository variables: env vars NEXUS_<NAME>_URL, or VARS_JSON = toJSON(vars) in
# the CI). A zip for another MelonLoader has the link of the same page when it is uploaded there (its variable
# NEXUS_<NAME>_ML_<version with _>_FILE_ID is set: release.yml job nexus-ml)
$repoVars = $null
if ($env:VARS_JSON) { try { $repoVars = $env:VARS_JSON | ConvertFrom-Json } catch { $repoVars = $null } }
function Get-RepoVariable([string]$Name) {
    $v = [Environment]::GetEnvironmentVariable($Name)
    if (-not $v -and $repoVars -and $repoVars.PSObject.Properties[$Name]) { $v = "$($repoVars.$Name)" }
    return $v
}
$lines = @("## Downloads", "", "| Mod | Version | MelonLoader | File | Steam Workshop | Nexus Mods |", "|---|---|---|---|---|---|")
foreach ($k in $packages) {
    $nexus = Get-RepoVariable "NEXUS_$($k.Project.Name.ToUpper())_URL"
    if ($k.Melon) {
        $mlFile = Get-RepoVariable "NEXUS_$($k.Project.Name.ToUpper())_ML_$($k.Melon.Replace('.', '_'))_FILE_ID"
        $nexusCell = if ($nexus -and $mlFile) { "[Nexus Mods]($nexus)" } else { "-" }
        $lines += "| $($k.Project.Name) | $($k.Project.Version) | $($k.Melon) | ``$($k.Zip)`` | - | $nexusCell |"
        continue
    }
    $nexusCell = if ($nexus) { "[Nexus Mods]($nexus)" } else { "-" }
    $lines += "| $($k.Project.Name) | $($k.Project.Version) | 0.5.4 (the game's) | ``$($k.Zip)`` | [Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=$($k.Project.ProjectId)) | $nexusCell |"
}
$lines += @(
    "",
    "## Install",
    "",
    "- **Steam** (recommended): subscribe on the Workshop, updates are automatic.",
    "- **Manual** (steps in ``INSTALL.txt`` of the zip): close the game, extract the zip and copy its ``Mod_xxx`` folder into the ``ModExportData`` folder of the game (the folder of ``guigubahuang.exe``). If you are also subscribed on the Workshop, unsubscribe: a mod must be loaded only once. Update: delete the old folder first.",
    ""
)
$melonVersions = @($packages | Where-Object Melon | ForEach-Object Melon | Sort-Object -Unique)
if ($melonVersions.Count -gt 0) {
    $lines += @(
        "### Another MelonLoader ($($melonVersions -join ', '))",
        "",
        "The game ships MelonLoader 0.5.4 (``MelonLoader\Managed`` in the game folder, ``Mods\GGBH_MOD.dll``): use the zip without ``-ml-``. A game with MelonLoader 0.6 or newer (``MelonLoader\net6``, ``MelonLoader\Il2CppAssemblies``) cannot run it: use the zip ``-ml-<version>`` of its MelonLoader version (the version is in the first lines of ``MelonLoader\Latest.log``).",
        "",
        "- close the game, copy ``Mods\GGBH_MOD_ML07.dll`` (the loader of the code mods for this MelonLoader, in the ``-ml-`` zip of ModLib) into the ``Mods`` folder of the game, and the ``Mod_xxx`` folder of each mod into ``ModExportData``; unsubscribe from the Workshop version (a mod must be loaded only once); steps in ``INSTALL.txt`` of the zip;",
        "- other mods built for MelonLoader 0.5.4 are skipped (a warning in ``MelonLoader\Latest.log``) until they have a build for this MelonLoader.",
        ""
    )
}
$lines += @("### SHA-256", "")
$lines += $packages | ForEach-Object { "- ``$($_.Zip)``: ``$($_.Sha256)``" }
# "releaseRequires" of the project settings, e.g. "ModLib": the mods it needs
# with the release of that version (the build shipped in the submodule) and its Workshop page; once per mod (not for
# each of its zips: the zips for other MelonLoader versions are packages of the same project)
$requires = @($packages | Where-Object { $_.Project.Requires -and -not $_.Melon } | ForEach-Object {
    $r = Get-RequiredRelease $_.Project.Requires
    if (-not $r) { "- $($_.Project.Name) needs $($_.Project.Requires)." }
    else {
        $name = if ($r.Url) { "[$($r.Name) $($r.Version)]($($r.Url))" } else { "$($r.Name) $($r.Version)" }
        "- $($_.Project.Name) needs $name or newer ([Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=$($r.ProjectId))), at the top of the mod list."
    }
})
if ($requires.Count -gt 0) { $at = @(0..($lines.Count - 1) | Where-Object { $lines[$_] -like "### *" })[0]; $lines = $lines[0..($at - 2)] + $requires + $lines[($at - 1)..($lines.Count - 1)] }
$lines | Set-Content (Join-Path $OutDir "release-notes.md") -Encoding UTF8

Write-Host "Tag: $($release.Tag)  ($($release.Title))" -ForegroundColor Cyan
if ($GitHubOutput -and $env:GITHUB_OUTPUT) {
    $out = @("tag=$($release.Tag)", "title=$($release.Title)")
    foreach ($k in $packages | Where-Object { -not $_.Melon }) {
        $n = $k.Project.Name.ToLower()
        $out += "${n}_version=$($k.Project.Version)"
        $out += "${n}_zip=$($k.Zip)"
        # zips for other MelonLoader versions (release.yml: one Nexus upload each, variable
        # NEXUS_<NAME>_ML_<version with _>_FILE_ID); "[]" when none
        $ml = @($packages | Where-Object { $_.Melon -and $_.Project.Name -eq $k.Project.Name } | ForEach-Object {
            [ordered]@{ melon = $_.Melon; key = $_.Melon.Replace('.', '_'); zip = $_.Zip; version = $_.Project.Version }
        })
        $out += "${n}_ml=$(if ($ml.Count -gt 0) { ConvertTo-Json -InputObject $ml -Compress } else { '[]' })"
    }
    $out | Add-Content $env:GITHUB_OUTPUT -Encoding UTF8
}
