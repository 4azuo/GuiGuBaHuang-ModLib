<#
.SYNOPSIS
    Builds a mod for another MelonLoader version (0.6+: .NET 6, Il2CppInterop) into the committed folder
    <modProject>\debug-ml-<version>\ of its repository: ModLib (GuiGuBaHuang-ModLib) or a mod using ModLib (Taoist,
    Dao of Creation...: -RepoRoot <mod repository>, ModLib = the submodule holding this script).

.DESCRIPTION
    1. The game assemblies of the version: update-game-assemblies.ps1 (nothing done when up to date).
    2. Build (ModLib.ML07\Directory.Build.props: net6.0 against game-assemblies\ml-<version>, ML07 defined, the same
       sources as the build for the game's MelonLoader 0.5.4). The SDK builds are deterministic (no Source Link, PDB
       embedded: no path of this machine): the same sources and game give the same DLLs, in any checkout.
       - ModLib: ModLib.ML07\MOD_flQrxq.ML07.csproj (+ ModLib.ML07.csproj), GGBH_MOD_ML07.csproj (the loader of the
         game's code mods for MelonLoader 0.6+), SlotDataPath.ML07.csproj (tests in the sandbox);
       - a mod: ModLib.ML07\ModProject.ML07.csproj with the files of its ModMain.csproj, against ModLib.dll of
         <ModLib>\3385996759\debug-ml-<version> (committed in ModLib: build ModLib for that version first).
    3. <modProject>\debug-ml-<version>\ (modProject of <repository>\scripts\settings.json, mod folder = modName of its
       project settings): <mod folder>\ModCode\dll\ with the DLLs of this build only (ModLib: ModLib.dll + MOD_flQrxq.dll,
       and Mods\GGBH_MOD_ML07.dll; a mod: MOD_<id>.dll, ModLib and the loader come with the zip of ModLib), build.json
       (mod version, SHA-256 of the DLLs; a mod: the ModLib version it was built against). The CI cannot build (no game
       files): it zips these committed DLLs with the resources of debug\<mod> (scripts\release\package-release.ps1:
       <releaseName>-<version>-ml-<MelonLoader version>.zip).
    The DLLs of debug\<mod> (the build for 0.5.4, the Steam Workshop) are not touched.
    Keep ASCII-only (Windows PowerShell 5.1 reads BOM-less scripts as ANSI).

.EXAMPLE
    .\scripts\project\build-ml-variant.ps1                                                  (in GuiGuBaHuang-ModLib)
    .\GuiGuBaHuang-ModLib\scripts\project\build-ml-variant.ps1 -RepoRoot . -MelonVersion 0.7.3   (in a mod repository)
#>
param(
    [string]$MelonVersion = '0.7.3',
    [string]$RepoRoot
)

$ErrorActionPreference = 'Stop'
$modLib = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
. (Join-Path $modLib 'scripts\setup\_common.ps1')

if (-not $RepoRoot) { $RepoRoot = "$(git rev-parse --show-toplevel 2>$null)".Trim(); if (-not $RepoRoot) { $RepoRoot = $modLib } }
$RepoRoot = (Resolve-Path -LiteralPath $RepoRoot).Path.TrimEnd('\', '/')
$isModLib = Test-SamePath $RepoRoot $modLib

# the project of the repository and its version
$project = (Read-JsonFile (Join-Path $RepoRoot 'scripts\settings.json')).modProject
if (-not $project) { throw "No modProject in $RepoRoot\scripts\settings.json" }
$projSettings = Read-JsonFile (Join-Path $RepoRoot "$project\scripts\settings.json")
$modFolder = $projSettings.modName
$assembly = $modFolder -replace '^Mod_', 'MOD_'
$m = [regex]::Match((Get-Content -LiteralPath (Join-Path $RepoRoot (Join-Path $project $projSettings.versionFile)) -Raw), $projSettings.versionPattern)
if (-not $m.Success) { throw "Version not found in $project\$($projSettings.versionFile)" }
$modVersion = $m.Groups[1].Value

# ModLib for this MelonLoader (a mod builds against it)
$modLibProject = (Read-JsonFile (Join-Path $modLib 'scripts\settings.json')).modProject
$modLibFolder = (Read-JsonFile (Join-Path $modLib "$modLibProject\scripts\settings.json")).modName
$modLibVariant = Join-Path $modLib "$modLibProject\debug-ml-$MelonVersion"
$modLibDll = Join-Path $modLibVariant "$modLibFolder\ModCode\dll\ModLib.dll"
if (-not $isModLib -and -not (Test-Path -LiteralPath $modLibDll)) {
    throw "No ModLib for MelonLoader $MelonVersion in the submodule ($modLibDll): update the submodule to a ModLib with that build (ModLib: build-ml-variant.ps1 -MelonVersion $MelonVersion, committed)"
}

# 1. game assemblies
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'update-game-assemblies.ps1') -MelonVersion $MelonVersion
if ($LASTEXITCODE -ne 0) { throw "update-game-assemblies.ps1 failed ($LASTEXITCODE)" }

# 2. build (without the MSBuild hooks of the C# Dev Kit of VS Code: they fail on SDK projects built from a terminal)
foreach ($v in 'CustomAfterMicrosoftCommonTargets', 'CustomAfterMicrosoftCommonCrossTargetingTargets', 'EnableProjectDataOnBuild') {
    Remove-Item -Path "Env:$v" -ErrorAction SilentlyContinue
}
function Invoke-Build([string]$Csproj, [string[]]$Properties) {
    Write-Info "Building $(Split-Path $Csproj -Leaf) $(if (-not $isModLib) { "($assembly) " })(MelonLoader $MelonVersion)"
    & dotnet build $Csproj -c Release "-p:MelonVersion=$MelonVersion" @Properties -nologo -clp:NoSummary
    if ($LASTEXITCODE -ne 0) { throw "Build of $(Split-Path $Csproj -Leaf) failed ($LASTEXITCODE)" }
}
$ml07 = Join-Path $modLib 'ModLib.ML07'
if ($isModLib) {
    # the mod (+ ModLib.ML07.csproj), the loader of the game's mods (Mods\GGBH_MOD_ML07.dll), SlotDataPath (tests in the sandbox)
    foreach ($p in 'MOD_flQrxq.ML07.csproj', 'GGBH_MOD_ML07.csproj', 'SlotDataPath.ML07.csproj') { Invoke-Build (Join-Path $ml07 $p) @() }
    $bin = Join-Path $ml07 "bin\ml-$MelonVersion\Release"
    $dlls = @('ModLib.dll', "$assembly.dll")
}
else {
    $modMain = Join-Path $RepoRoot "$project\ModProject\ModCode\ModMain\"
    Invoke-Build (Join-Path $ml07 'ModProject.ML07.csproj') @("-p:ModAssembly=$assembly", "-p:ModMainDir=$modMain", "-p:ModLibDll=$modLibDll", "-p:ModRepoRoot=$RepoRoot\")
    $bin = Join-Path $ml07 "bin\ml-$MelonVersion\mods\$assembly\Release"
    $dlls = @("$assembly.dll")
}

# 3. committed output: <modProject>\debug-ml-<version>
$out = Join-Path $RepoRoot "$project\debug-ml-$MelonVersion"
$dllDir = Join-Path $out "$modFolder\ModCode\dll"
if (Test-Path -LiteralPath $out) { Remove-Item -LiteralPath $out -Recurse -Force }
New-Item -ItemType Directory -Path $dllDir -Force | Out-Null
foreach ($d in $dlls) { Copy-Item -LiteralPath (Join-Path $bin $d) -Destination $dllDir }
# the license of the repository, next to the DLLs of this build (the zip takes it from debug\<mod> as well)
$license = Join-Path $RepoRoot 'LICENSE'
if (Test-Path -LiteralPath $license) { Copy-Item -LiteralPath $license -Destination (Join-Path $out $modFolder) }
if ($isModLib) {
    $mods = Join-Path $out 'Mods'
    New-Item -ItemType Directory -Path $mods -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $bin 'GGBH_MOD_ML07.dll') -Destination $mods
}

# build.json: checked by create-release-tag.ps1 (version of the source code) and package-release.ps1 (the CI: version
# of the tag, SHA-256 of the committed DLLs). No time in it: an unchanged build leaves nothing to commit.
$files = [ordered]@{}
foreach ($f in Get-ChildItem -LiteralPath $out -Recurse -File -Filter '*.dll' | Sort-Object FullName) {
    $files[$f.FullName.Substring($out.Length + 1).Replace('\', '/')] = (Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256).Hash.ToLower()
}
$stamp = [ordered]@{ modVersion = $modVersion; melonLoaderVersion = $MelonVersion; modFolder = $modFolder }
if (-not $isModLib) { $stamp.modLibVersion = (Read-JsonFile (Join-Path $modLibVariant 'build.json')).modVersion }
$stamp.files = $files
[IO.File]::WriteAllText((Join-Path $out 'build.json'), ($stamp | ConvertTo-Json -Depth 4), (New-Object Text.UTF8Encoding $false))

Write-Ok "$($projSettings.releaseName) $modVersion for MelonLoader $MelonVersion`: $out (commit it; the release zips it)"
