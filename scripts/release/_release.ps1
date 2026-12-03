# Shared by package-release.ps1, create-release-tag.ps1 (dot-sourced). Shared by the repositories using ModLib: each
# repository releases its own projects (ModLib: 3385996759 in GuiGuBaHuang-ModLib; Taoist: 3161035078 in
# GuiGuBaHuang-Taoist...), a mod reuses the ModLib DLL of the submodule and does not release ModLib.
#
# Repository: -RepoRoot of the caller, else the git repository of the current folder (run from the root of the
# repository to release: GuiGuBaHuang-ModLib for ModLib, the mod repository for the mod).
# Projects: "projects" of <repo>/scripts/settings.json, else every <repo>/<ProjectId>/scripts/settings.json.
# Target = "releaseName" of a project (ModLib, Taoist...); tag <releaseName>-<version>, the version read from the source
# code (versionFile / versionPattern of <ProjectId>/scripts/settings.json).

function Initialize-Release([string]$RepoRoot) {
    if (-not $RepoRoot) {
        $RepoRoot = (git rev-parse --show-toplevel 2>$null)
        if (-not $RepoRoot) { throw "Not in a git repository: run from the repository to release, or pass -RepoRoot" }
    }
    $script:ReleaseRoot = (Resolve-Path -LiteralPath $RepoRoot).Path
}

# Folders of the projects of the repository (relative to the repository)
function Get-ReleaseProjectDirs {
    $common = Join-Path $script:ReleaseRoot "scripts/settings.json"
    if (Test-Path -LiteralPath $common) {
        $s = Get-Content -LiteralPath $common -Raw | ConvertFrom-Json
        if ($s.projects) { return @($s.projects) }
    }
    return @(Get-ChildItem -LiteralPath $script:ReleaseRoot -Directory | Where-Object { Test-Path (Join-Path $_.FullName "scripts/settings.json") } | ForEach-Object { $_.Name })
}

# Every project: ProjectId, Dir (relative), Name (releaseName), ModName, Version, Requires (releaseRequires)
function Get-ReleaseProjects {
    foreach ($dir in Get-ReleaseProjectDirs) {
        $s = Get-Content (Join-Path $script:ReleaseRoot "$dir/scripts/settings.json") -Raw | ConvertFrom-Json
        if (-not $s.releaseName) { continue }
        $file = Join-Path $script:ReleaseRoot (Join-Path $dir $s.versionFile)
        $m = [regex]::Match((Get-Content $file -Raw), $s.versionPattern)
        if (-not $m.Success) { throw "Version not found in $file (pattern $($s.versionPattern))" }
        [pscustomobject]@{ ProjectId = $s.projectId; Dir = $dir; Name = $s.releaseName; ModName = $s.modName; Version = $m.Groups[1].Value; Requires = $s.releaseRequires }
    }
}

# A release this repository needs ("releaseRequires", e.g. ModLib): the project of that name in a submodule
# (<root>/<submodule>/<ProjectId>/scripts/settings.json), its version (the build shipped with the mod), tag and the URL of
# its release on the repository of the submodule. $null when no submodule holds it.
function Get-RequiredRelease([string]$Name) {
    foreach ($sub in Get-ChildItem -LiteralPath $script:ReleaseRoot -Directory) {
        if (-not (Test-Path (Join-Path $sub.FullName ".git"))) { continue }
        foreach ($proj in Get-ChildItem -LiteralPath $sub.FullName -Directory) {
            $file = Join-Path $proj.FullName "scripts/settings.json"
            if (-not (Test-Path -LiteralPath $file)) { continue }
            $s = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
            if ($s.releaseName -ne $Name) { continue }
            $m = [regex]::Match((Get-Content (Join-Path $proj.FullName $s.versionFile) -Raw), $s.versionPattern)
            if (-not $m.Success) { return $null }
            $remote = "$(git -C $sub.FullName remote get-url origin 2>$null)".Trim() -replace '\.git$', '' -replace '^git@github\.com:', 'https://github.com/'
            $tag = "$Name-$($m.Groups[1].Value)"
            return [pscustomobject]@{
                Name = $Name; Version = $m.Groups[1].Value; Tag = $tag; ProjectId = $s.projectId; Dir = $sub.FullName; Remote = $remote
                Url = $(if ($remote) { "$remote/releases/tag/$tag" } else { $null })
            }
        }
    }
    return $null
}

# Target (releaseName; empty = the only project of the repository) -> Projects, Tag, Title
function Get-ReleaseTarget([string]$Target) {
    $all = @(Get-ReleaseProjects)
    if (-not $Target) {
        if ($all.Count -ne 1) { throw "Several projects in $($script:ReleaseRoot): pass -Target ($(($all | ForEach-Object Name) -join ', '))" }
        $Target = $all[0].Name
    }
    $projects = @($all | Where-Object { $_.Name -eq $Target })
    if ($projects.Count -eq 0) { throw "Unknown target '$Target' in $($script:ReleaseRoot) ($(($all | ForEach-Object Name) -join ', '))" }
    [pscustomobject]@{
        Target   = $Target
        Projects = $projects
        Tag      = "$($projects[0].Name)-$($projects[0].Version)"
        Title    = "$($projects[0].Name) $($projects[0].Version)"
    }
}

# Tag pushed by create-release-tag.ps1 -> target; $null when it is not a release tag of this repository
function Get-TargetOfTag([string]$Tag) {
    foreach ($p in Get-ReleaseProjects) {
        if ($Tag.StartsWith("$($p.Name)-")) { return $p.Name }
    }
    return $null
}

# Builds of a project for other MelonLoader versions (0.6+): "melonLoaderVersions" of <repo>/scripts/settings.json, for
# the project "modProject" of that file, built by <ModLib>/scripts/project/build-ml-variant.ps1 -RepoRoot <repo> into
# the committed folder <ProjectId>/debug-ml-<version> (build.json: modVersion, files with their SHA-256; ModLib also
# Mods/GGBH_MOD_ML07.dll, the loader; a mod: modLibVersion, the ModLib it was built against).
# -> MelonVersion, Dir (relative), Path, Stamp (build.json read, $null when missing)
function Get-MelonVariants($Project) {
    $common = Join-Path $script:ReleaseRoot "scripts/settings.json"
    if (-not (Test-Path -LiteralPath $common)) { return }
    $s = Get-Content -LiteralPath $common -Raw | ConvertFrom-Json
    if (-not $s.melonLoaderVersions -or $s.modProject -ne $Project.Dir) { return }
    foreach ($v in @($s.melonLoaderVersions)) {
        $dir = "$($Project.Dir)/debug-ml-$v"
        $path = Join-Path $script:ReleaseRoot $dir
        $stampFile = Join-Path $path "build.json"
        [pscustomobject]@{
            MelonVersion = "$v"; Dir = $dir; Path = $path
            Stamp = $(if (Test-Path -LiteralPath $stampFile) { Get-Content -LiteralPath $stampFile -Raw | ConvertFrom-Json } else { $null })
        }
    }
}

# Problems of a build for another MelonLoader (Get-MelonVariants) against the version of the project: missing,
# another version, a DLL changed since build.json. Empty = ready to release.
function Test-MelonVariant($Project, $Variant) {
    if (-not $Variant.Stamp) { return @("$($Variant.Dir)/build.json missing: run build-ml-variant.ps1 -MelonVersion $($Variant.MelonVersion)") }
    $errors = @()
    if ($Variant.Stamp.modVersion -ne $Project.Version) {
        $errors += "$($Variant.Dir) is version $($Variant.Stamp.modVersion), the source code $($Project.Version): run build-ml-variant.ps1 -MelonVersion $($Variant.MelonVersion)"
    }
    foreach ($f in $Variant.Stamp.files.PSObject.Properties) {
        $file = Join-Path $Variant.Path $f.Name
        if (-not (Test-Path -LiteralPath $file)) { $errors += "$($Variant.Dir)/$($f.Name) missing"; continue }
        if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLower() -ne $f.Value) { $errors += "$($Variant.Dir)/$($f.Name) differs from build.json (Git LFS file not pulled?)" }
    }
    return $errors
}
