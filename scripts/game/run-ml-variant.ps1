<#
.SYNOPSIS
    Runs ModLib (and mods using it: -RepoRoot) built for another MelonLoader (default 0.7.3) in the sandbox of that
    MelonLoader and checks that they load: the game's code mod loader GGBH_MOD_ML07 starts, the DLLs are loaded,
    <namespace>.ModMain.Init runs for ModLib and each mod, the title screen shows without an error. Nothing of the
    installed game changes; it can run next to a game already running.

.DESCRIPTION
    1. build-ml-variant.ps1 for ModLib, then for each -RepoRoot (game assemblies, build, <project>\debug-ml-<version>\);
       -NoBuild: the DLLs already there.
    2. update-game-assemblies.ps1 -PrepareSandbox: %LOCALAPPDATA%\ggbh-ml-<version> (a copy of the game with that
       MelonLoader, "Force Single Instance" off).
    3. In the sandbox: Mods\GGBH_MOD_ML07.dll (the loader, from ModLib's debug-ml-<version>), Plugins\SlotDataPath.dll
       (own game data folder: ...\LocalLow\guigugame\guigubahuang-ml-<version>, the saves and mod data of the installed
       game are not touched).
    4. The game started with GGBH_ML07_DLL_OVERRIDE = the debug-ml-<version>\<mod>\ModCode\dll folders of ModLib and of
       the mods: the DLLs sent by the game for its mods (Workshop / ModExportData, built for 0.5.4) are replaced by these
       builds when the names match; the other mods built for 0.5.4 are skipped by the loader. The mods must be in the
       game's mod list (subscribed on the Workshop or in ModExportData).
    5. Waits for "InitModMain: <namespace>" of ModLib and of each mod in MelonLoader\Latest.log, then -SettleSeconds
       more (title screen), closes the game. Logs in <repository>\logs\ml-variant\<time>\ (Latest.log, Player.log, the
       logs of each mod); errors of MelonLoader and of the mods listed. Exit 0 = all loaded without an error, 1 = not.
    Keep ASCII-only (Windows PowerShell 5.1 reads BOM-less scripts as ANSI).

.EXAMPLE
    .\scripts\game\run-ml-variant.ps1                                                     (ModLib only)
    .\GuiGuBaHuang-ModLib\scripts\game\run-ml-variant.ps1 -RepoRoot .                     (ModLib + the mod of this repository)
    .\GuiGuBaHuang-ModLib\scripts\game\run-ml-variant.ps1 -RepoRoot .,C:\GitHub\GuiGuBaHuang-DaoOfCreation -NoBuild
#>
param(
    [string]$MelonVersion = '0.7.3',
    [string[]]$RepoRoot = @(),
    [switch]$NoBuild,
    [int]$TimeoutMinutes = 10,
    [int]$SettleSeconds = 60,
    [string]$GameArgs = '-screen-fullscreen 0 -screen-width 1280 -screen-height 720'
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_game.ps1')
$modLib = $script:ModLibDir
$project = Join-Path $modLib 'scripts\project'

# ModLib, then the mods: repository, DLL folder of the build, namespace, mod id (log folder)
$repos = @($modLib) + @($RepoRoot | Where-Object { $_ } | ForEach-Object { (Resolve-Path -LiteralPath $_).Path.TrimEnd('\') } | Where-Object { $_ -ne $modLib })
$mods = @(foreach ($repo in $repos) {
    $proj = (Read-JsonFile (Join-Path $repo 'scripts\settings.json')).modProject
    $folder = (Read-JsonFile (Join-Path $repo "$proj\scripts\settings.json")).modName
    [pscustomobject]@{
        Repo = $repo; Ns = ($folder -replace '^Mod_', 'MOD_'); Id = ($folder -replace '^Mod_', '')
        Variant = Join-Path $repo "$proj\debug-ml-$MelonVersion"
        DllDir = Join-Path $repo "$proj\debug-ml-$MelonVersion\$folder\ModCode\dll"
    }
})
if (-not $NoBuild) {
    foreach ($m in $mods) {
        & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $project 'build-ml-variant.ps1') -RepoRoot $m.Repo -MelonVersion $MelonVersion
        if ($LASTEXITCODE -ne 0) { throw "build-ml-variant.ps1 -RepoRoot $($m.Repo) failed ($LASTEXITCODE)" }
    }
}
$loader = Join-Path $mods[0].Variant 'Mods\GGBH_MOD_ML07.dll'
$slotDataPath = Join-Path $modLib "ModLib.ML07\bin\ml-$MelonVersion\Release\SlotDataPath.dll"
if (-not (Test-Path -LiteralPath $slotDataPath)) {
    foreach ($v in 'CustomAfterMicrosoftCommonTargets', 'CustomAfterMicrosoftCommonCrossTargetingTargets', 'EnableProjectDataOnBuild') { Remove-Item -Path "Env:$v" -ErrorAction SilentlyContinue }
    & dotnet build (Join-Path $modLib 'ModLib.ML07\SlotDataPath.ML07.csproj') -c Release "-p:MelonVersion=$MelonVersion" -nologo -v:q
    if ($LASTEXITCODE -ne 0) { throw "Build of SlotDataPath.ML07.csproj failed" }
}
foreach ($f in @($loader, $slotDataPath) + @($mods | ForEach-Object { Join-Path $_.DllDir "$($_.Ns).dll" })) {
    if (-not (Test-Path -LiteralPath $f)) { throw "Not built: $f (run without -NoBuild)" }
}

$out = & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $project 'update-game-assemblies.ps1') -MelonVersion $MelonVersion -PrepareSandbox
if ($LASTEXITCODE -ne 0) { throw "update-game-assemblies.ps1 -PrepareSandbox failed ($LASTEXITCODE)" }
$out | Select-Object -SkipLast 1 | ForEach-Object { Write-Host $_ }
$sandbox = "$(@($out)[-1])".Trim()
if (-not (Test-Path -LiteralPath (Join-Path $sandbox 'guigubahuang.exe'))) { throw "No sandbox: '$sandbox'" }

Copy-Item -LiteralPath $loader -Destination (Join-Path $sandbox 'Mods') -Force
Copy-Item -LiteralPath $slotDataPath -Destination (Join-Path $sandbox 'Plugins') -Force
$dataDir = Join-Path $env:USERPROFILE "AppData\LocalLow\guigugame\guigubahuang-ml-$MelonVersion"

$melonLog = Join-Path $sandbox 'MelonLoader\Latest.log'
$unityLog = Join-Path $sandbox 'Player.log'
foreach ($f in $melonLog, $unityLog) { if (Test-Path -LiteralPath $f) { Remove-Item -LiteralPath $f -Force } }

# Text of a log the game keeps open for writing, from byte $From.
function Read-SharedText([string]$Path, [long]$From = 0) {
    if (-not (Test-Path -LiteralPath $Path)) { return '' }
    $fs = [IO.File]::Open($Path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete)
    try {
        if ($From -gt 0 -and $From -le $fs.Length) { $null = $fs.Seek($From, [IO.SeekOrigin]::Begin) }
        return (New-Object IO.StreamReader($fs, [Text.Encoding]::UTF8)).ReadToEnd()
    }
    finally { $fs.Dispose() }
}
function Get-SandboxGame { Get-Process -Name $script:GameProcessName -ErrorAction SilentlyContinue | Where-Object { "$($_.Path)".StartsWith($sandbox, [StringComparison]::OrdinalIgnoreCase) } }

if (Get-SandboxGame) { throw "The game of the sandbox is already running" }
# the mod logs grow all day: only what this run writes (length of each file now)
$before = @{}
foreach ($m in $mods) {
    $dir = Join-Path $dataDir "mod\$($m.Id)"
    if (Test-Path -LiteralPath $dir) { Get-ChildItem -LiteralPath $dir -Filter '*.log' | ForEach-Object { $before[$_.FullName] = $_.Length } }
}
$env:GGBH_ML07_DLL_OVERRIDE = ($mods | ForEach-Object DllDir) -join ';'
Enable-GameKillJob
$start = Get-Date
Write-Info "Starting the sandbox game (MelonLoader $MelonVersion; $(($mods | ForEach-Object Ns) -join ', '))"
$p = Start-Process -FilePath (Join-Path $sandbox 'guigubahuang.exe') -WorkingDirectory $sandbox -PassThru `
    -ArgumentList (@('-logFile', "`"$unityLog`"") + ($GameArgs -split '\s+' | Where-Object { $_ }))
Add-GameToKillJob $p

$deadline = $start.AddMinutes($TimeoutMinutes)
$initAt = $null
$shown = 0
$waiting = $mods
$result = 'timeout'
try {
    while ((Get-Date) -lt $deadline) {
        Start-Sleep -Seconds 2
        $lines = (Read-SharedText $melonLog) -split "`r?`n"
        for ($i = $shown; $i -lt $lines.Count - 1; $i++) {
            if ($lines[$i] -match 'GGBH_MOD_ML07|ERROR|WARNING|SlotDataPath|Mods? [Ll]oaded|Plugins? [Ll]oaded|MelonLoader v') {
                $c = if ($lines[$i] -match 'ERROR') { 'Red' } elseif ($lines[$i] -match 'WARNING') { 'Yellow' } else { 'DarkGray' }
                Write-Host "  $($lines[$i])" -ForegroundColor $c
            }
        }
        $shown = [Math]::Max($shown, $lines.Count - 1)
        $waiting = @($mods | Where-Object { -not ($lines -match "InitModMain: $($_.Ns)\b") })
        if (-not $initAt -and $waiting.Count -eq 0) { $initAt = Get-Date; Write-Info "Initialized: $(($mods | ForEach-Object Ns) -join ', '); waiting $SettleSeconds s (title screen)" }
        if ($initAt -and ((Get-Date) - $initAt).TotalSeconds -ge $SettleSeconds) { $result = 'loaded'; break }
        if (-not (Get-SandboxGame)) {
            $p.Refresh()
            $result = "exited (code $(if ($p.HasExited) { '0x{0:X8}' -f $p.ExitCode } else { '?' }))"
            break
        }
    }
    if ($result -eq 'timeout' -and $waiting.Count -gt 0) { $result = "timeout (not initialized: $(($waiting | ForEach-Object Ns) -join ', '))" }
}
finally {
    Get-SandboxGame | ForEach-Object { Write-Info "Closing the sandbox game (pid $($_.Id))"; Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue }
    Remove-Item Env:GGBH_ML07_DLL_OVERRIDE -ErrorAction SilentlyContinue
}

# logs of the run
$run = Join-Path (Get-ModRepo) ("logs\ml-variant\" + $start.ToString('yyyyMMdd-HHmmss'))
New-Item -ItemType Directory -Path $run -Force | Out-Null
[IO.File]::WriteAllText((Join-Path $run 'melonloader.log'), (Read-SharedText $melonLog))
[IO.File]::WriteAllText((Join-Path $run 'player.log'), (Read-SharedText $unityLog))
$modErrors = @()
$modLogs = 0
foreach ($m in $mods) {
    $dir = Join-Path $dataDir "mod\$($m.Id)"
    if (-not (Test-Path -LiteralPath $dir)) { continue }
    foreach ($f in Get-ChildItem -LiteralPath $dir -Filter '*.log' | Where-Object { $_.LastWriteTime -ge $start }) {
        $text = Read-SharedText $f.FullName ([long]$before[$f.FullName])
        [IO.File]::WriteAllText((Join-Path $run "mod-$($m.Id)-$($f.Name)"), $text)
        $modLogs++
        $modErrors += @($text -split "`r?`n" | Where-Object { $_ -match '(?i)exception|\berror\b' } | ForEach-Object { "[$($m.Id)] $_" })
    }
}
$melonText = Read-SharedText $melonLog
$melonErrors = @($melonText -split "`r?`n" | Where-Object { $_ -match '\[ERROR\]' })

Write-Title "MelonLoader $MelonVersion - $(($mods | ForEach-Object Ns) -join ', ')"
Write-Info "Result: $result; MelonLoader errors: $($melonErrors.Count); mod log files: $modLogs; mod error lines: $($modErrors.Count)"
$melonErrors | Select-Object -First 15 | ForEach-Object { Write-Host "  $_" -ForegroundColor Red }
$modErrors | Select-Object -First 15 | ForEach-Object { Write-Host "  $_" -ForegroundColor Red }
Write-Info "Logs: $run"
if ($result -eq 'loaded' -and -not $melonErrors -and -not $modErrors -and $modLogs -gt 0) { Write-Ok 'Loaded without an error'; exit 0 }
Write-Err 'Did not load cleanly'
exit 1
