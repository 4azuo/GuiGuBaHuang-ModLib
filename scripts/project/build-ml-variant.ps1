<#
.SYNOPSIS
    Builds ModLib for another MelonLoader version (0.6+: .NET 6, Il2CppInterop) and packs it as a mod folder to install
    by hand: dist\ml-<version>\Mod_flQrxq\ + dist\ModLib-<mod version>-ml-<version>.zip.

.DESCRIPTION
    1. The game assemblies of the version: update-game-assemblies.ps1 (nothing done when up to date).
    2. ModLib.ML07\MOD_flQrxq.ML07.csproj (+ ModLib.ML07.csproj): the same sources as the build for the game's
       MelonLoader 0.5.4, compiled for net6.0 against game-assemblies\ml-<version> (ModLib.ML07\Directory.Build.props).
    3. The mod folder: 3385996759\debug\Mod_flQrxq (ModConf, ModImg... refreshed by build-project.ps1 -ResourcesOnly)
       with ModCode\dll holding only ModLib.dll and MOD_flQrxq.dll of this build (MelonLoader 0.7 brings Harmony,
       MonoMod, Mono.Cecil, Newtonsoft.Json itself).
    The DLLs of debug\Mod_flQrxq (the build for 0.5.4) are not touched. dist\ is git-ignored.
    The game's MelonLoader 0.5.4 loads the mods with its Mods\GGBH_MOD.dll; MelonLoader 0.6+ has no such loader: the mod
    folder alone is not enough to run ModLib there.
    Keep ASCII-only (Windows PowerShell 5.1 reads BOM-less scripts as ANSI).

.EXAMPLE
    .\scripts\project\build-ml-variant.ps1
    .\scripts\project\build-ml-variant.ps1 -MelonVersion 0.7.3 -NoZip
#>
param(
    [string]$MelonVersion = '0.7.3',
    [switch]$NoZip
)

$ErrorActionPreference = 'Stop'
$modLib = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
. (Join-Path $modLib 'scripts\setup\_common.ps1')

$project = '3385996759'
$modFolder = 'Mod_flQrxq'
$dlls = @('ModLib.dll', 'MOD_flQrxq.dll')

# 1. game assemblies
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'update-game-assemblies.ps1') -MelonVersion $MelonVersion
if ($LASTEXITCODE -ne 0) { throw "update-game-assemblies.ps1 failed ($LASTEXITCODE)" }

# 2. build (without the MSBuild hooks of the C# Dev Kit of VS Code: they fail on SDK projects built from a terminal)
foreach ($v in 'CustomAfterMicrosoftCommonTargets', 'CustomAfterMicrosoftCommonCrossTargetingTargets', 'EnableProjectDataOnBuild') {
    Remove-Item -Path "Env:$v" -ErrorAction SilentlyContinue
}
$csproj = Join-Path $modLib 'ModLib.ML07\MOD_flQrxq.ML07.csproj'
Write-Info "Building $csproj (MelonLoader $MelonVersion)"
& dotnet build $csproj -c Release "-p:MelonVersion=$MelonVersion" -nologo -clp:NoSummary
if ($LASTEXITCODE -ne 0) { throw "Build failed ($LASTEXITCODE)" }
$bin = Join-Path $modLib "ModLib.ML07\bin\ml-$MelonVersion\Release"

# 3. mod folder
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $modLib "$project\scripts\build-project.ps1") -ResourcesOnly | Out-Null
if ($LASTEXITCODE -ne 0) { throw "build-project.ps1 -ResourcesOnly failed ($LASTEXITCODE)" }
$src = Join-Path $modLib "$project\debug\$modFolder"
$out = Join-Path $modLib "dist\ml-$MelonVersion"
$dst = Join-Path $out $modFolder
if (Test-Path -LiteralPath $dst) { Remove-Item -LiteralPath $dst -Recurse -Force }
New-Item -ItemType Directory -Path $dst -Force | Out-Null
Get-ChildItem -LiteralPath $src -Force | Where-Object { $_.Name -ne 'ModCode' } |
    ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $dst -Recurse -Force }
$dllDir = Join-Path $dst 'ModCode\dll'
New-Item -ItemType Directory -Path $dllDir -Force | Out-Null
foreach ($d in $dlls) { Copy-Item -LiteralPath (Join-Path $bin $d) -Destination $dllDir }
Write-Ok "Mod folder for MelonLoader $MelonVersion`: $dst"

if (-not $NoZip) {
    $mm = Get-Content -LiteralPath (Join-Path $modLib "$project\ModProject\ModCode\ModMain\ModMain.cs") -Raw
    $ver = if ($mm -match 'Version\s*=>\s*"([^"]+)"') { $Matches[1] } else { 'dev' }
    $zip = Join-Path $modLib "dist\ModLib-$ver-ml-$MelonVersion.zip"
    if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
    Compress-Archive -Path $dst -DestinationPath $zip
    Write-Ok "Zip: $zip"
}
