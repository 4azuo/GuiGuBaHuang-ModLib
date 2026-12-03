<#
.SYNOPSIS
    Builds ModLib for another MelonLoader version (0.6+: .NET 6, Il2CppInterop) into the committed folder
    <modProject>\debug-ml-<version>\: Mod_flQrxq\ModCode\dll\ (ModLib.dll, MOD_flQrxq.dll), Mods\GGBH_MOD_ML07.dll (the
    loader of the game's code mods for MelonLoader 0.6+) and build.json (mod version, SHA-256 of the DLLs).

.DESCRIPTION
    1. The game assemblies of the version: update-game-assemblies.ps1 (nothing done when up to date).
    2. ModLib.ML07\MOD_flQrxq.ML07.csproj (+ ModLib.ML07.csproj), GGBH_MOD_ML07.csproj, SlotDataPath.ML07.csproj: the
       same sources as the build for the game's MelonLoader 0.5.4, compiled for net6.0 against game-assemblies\ml-<version>
       (ModLib.ML07\Directory.Build.props). The SDK builds are deterministic (Source Link off: no commit id in them):
       the same sources and game give the same DLLs, whatever the commit (nothing to commit).
    3. <modProject>\debug-ml-<version>\ (modProject of scripts\settings.json, mod folder = modName of its settings):
       only the DLLs of this build (MelonLoader 0.7 brings Harmony, MonoMod, Mono.Cecil, Newtonsoft.Json itself). The CI
       cannot build (no game files): it zips these committed DLLs with the resources of debug\<mod>
       (scripts\release\package-release.ps1: <releaseName>-<version>-ml-<MelonLoader version>.zip).
    The DLLs of debug\<mod> (the build for 0.5.4, the Steam Workshop) are not touched.
    The game's MelonLoader 0.5.4 loads the mods with its Mods\GGBH_MOD.dll; for MelonLoader 0.6+ it is
    GGBH_MOD_ML07.dll (ModLib.ML07\Loader\GgbhModLoader.cs).
    Keep ASCII-only (Windows PowerShell 5.1 reads BOM-less scripts as ANSI).

.EXAMPLE
    .\scripts\project\build-ml-variant.ps1
    .\scripts\project\build-ml-variant.ps1 -MelonVersion 0.7.3
#>
param(
    [string]$MelonVersion = '0.7.3'
)

$ErrorActionPreference = 'Stop'
$modLib = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
. (Join-Path $modLib 'scripts\setup\_common.ps1')

$repoSettings = Get-Content -LiteralPath (Join-Path $modLib 'scripts\settings.json') -Raw | ConvertFrom-Json
$project = $repoSettings.modProject
$projSettings = Get-Content -LiteralPath (Join-Path $modLib "$project\scripts\settings.json") -Raw | ConvertFrom-Json
$modFolder = $projSettings.modName
$m = [regex]::Match((Get-Content -LiteralPath (Join-Path $modLib (Join-Path $project $projSettings.versionFile)) -Raw), $projSettings.versionPattern)
if (-not $m.Success) { throw "Version not found in $project\$($projSettings.versionFile)" }
$modVersion = $m.Groups[1].Value
$dlls = @('ModLib.dll', "$($modFolder -replace '^Mod_', 'MOD_').dll")

# 1. game assemblies
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'update-game-assemblies.ps1') -MelonVersion $MelonVersion
if ($LASTEXITCODE -ne 0) { throw "update-game-assemblies.ps1 failed ($LASTEXITCODE)" }

# 2. build (without the MSBuild hooks of the C# Dev Kit of VS Code: they fail on SDK projects built from a terminal)
foreach ($v in 'CustomAfterMicrosoftCommonTargets', 'CustomAfterMicrosoftCommonCrossTargetingTargets', 'EnableProjectDataOnBuild') {
    Remove-Item -Path "Env:$v" -ErrorAction SilentlyContinue
}
# the mod (+ ModLib.ML07.csproj), the loader of the game's mods (Mods\GGBH_MOD_ML07.dll), SlotDataPath (tests in the sandbox)
foreach ($p in 'MOD_flQrxq.ML07.csproj', 'GGBH_MOD_ML07.csproj', 'SlotDataPath.ML07.csproj') {
    $csproj = Join-Path $modLib "ModLib.ML07\$p"
    Write-Info "Building $p (MelonLoader $MelonVersion)"
    & dotnet build $csproj -c Release "-p:MelonVersion=$MelonVersion" -nologo -clp:NoSummary
    if ($LASTEXITCODE -ne 0) { throw "Build of $p failed ($LASTEXITCODE)" }
}
$bin = Join-Path $modLib "ModLib.ML07\bin\ml-$MelonVersion\Release"

# 3. committed output: <modProject>\debug-ml-<version>
$out = Join-Path $modLib "$project\debug-ml-$MelonVersion"
$dllDir = Join-Path $out "$modFolder\ModCode\dll"
$mods = Join-Path $out 'Mods'
if (Test-Path -LiteralPath $out) { Remove-Item -LiteralPath $out -Recurse -Force }
New-Item -ItemType Directory -Path $dllDir, $mods -Force | Out-Null
foreach ($d in $dlls) { Copy-Item -LiteralPath (Join-Path $bin $d) -Destination $dllDir }
Copy-Item -LiteralPath (Join-Path $bin 'GGBH_MOD_ML07.dll') -Destination $mods

# build.json: checked by create-release-tag.ps1 (version of the source code) and package-release.ps1 (the CI: version
# of the tag, SHA-256 of the committed DLLs). No time in it: an unchanged build leaves nothing to commit.
$files = [ordered]@{}
foreach ($f in Get-ChildItem -LiteralPath $out -Recurse -File -Filter '*.dll' | Sort-Object FullName) {
    $files[$f.FullName.Substring($out.Length + 1).Replace('\', '/')] = (Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256).Hash.ToLower()
}
$stamp = [ordered]@{ modVersion = $modVersion; melonLoaderVersion = $MelonVersion; modFolder = $modFolder; files = $files }
[IO.File]::WriteAllText((Join-Path $out 'build.json'), ($stamp | ConvertTo-Json -Depth 4), (New-Object Text.UTF8Encoding $false))

Write-Ok "$($projSettings.releaseName) $modVersion for MelonLoader $MelonVersion`: $out (commit it; the release zips it)"
