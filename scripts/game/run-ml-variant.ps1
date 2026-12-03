<#
.SYNOPSIS
    Runs ModLib built for another MelonLoader (default 0.7.3) in the sandbox of that MelonLoader and checks that it loads:
    the game's code mod loader GGBH_MOD_ML07 starts, ModLib's DLLs are loaded, MOD_flQrxq.ModMain.Init runs, the title
    screen shows without an error. Nothing of the installed game changes; it can run next to a game already running.

.DESCRIPTION
    1. build-ml-variant.ps1 (game assemblies, build, 3385996759\debug-ml-<version>\).
    2. update-game-assemblies.ps1 -PrepareSandbox: %LOCALAPPDATA%\ggbh-ml-<version> (a copy of the game with that
       MelonLoader, "Force Single Instance" off).
    3. In the sandbox: Mods\GGBH_MOD_ML07.dll (the loader), Plugins\SlotDataPath.dll (own game data folder:
       ...\LocalLow\guigugame\guigubahuang-ml-<version>, the saves and mod data of the installed game are not touched).
    4. The game started with GGBH_ML07_DLL_OVERRIDE = <modProject>\debug-ml-<version>\<mod>\ModCode\dll: the DLLs sent by the game
       for its mods (Workshop / ModExportData, built for 0.5.4) are replaced by this build when the names match; the
       other mods built for 0.5.4 are skipped by the loader.
    5. Waits for "InitModMain: MOD_flQrxq" in MelonLoader\Latest.log, then -SettleSeconds more (title screen, ModLib's
       title events), closes the game. Logs in <mod repo>\logs\ml-variant\<time>\ (Latest.log, Player.log, ModLib logs);
       errors of MelonLoader and of ModLib listed. Exit 0 = ModLib loaded without an error, 1 = not.
    Keep ASCII-only (Windows PowerShell 5.1 reads BOM-less scripts as ANSI).

.EXAMPLE
    .\scripts\game\run-ml-variant.ps1
    .\scripts\game\run-ml-variant.ps1 -NoBuild -SettleSeconds 120
#>
param(
    [string]$MelonVersion = '0.7.3',
    [switch]$NoBuild,
    [int]$TimeoutMinutes = 10,
    [int]$SettleSeconds = 60,
    [string]$GameArgs = '-screen-fullscreen 0 -screen-width 1280 -screen-height 720'
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_game.ps1')
$modLib = $script:ModLibDir
$project = Join-Path $modLib 'scripts\project'

if (-not $NoBuild) {
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $project 'build-ml-variant.ps1') -MelonVersion $MelonVersion
    if ($LASTEXITCODE -ne 0) { throw "build-ml-variant.ps1 failed ($LASTEXITCODE)" }
}
$bin = Join-Path $modLib "ModLib.ML07\bin\ml-$MelonVersion\Release"
$modProject = (Get-Content -LiteralPath (Join-Path $modLib 'scripts\settings.json') -Raw | ConvertFrom-Json).modProject
$modFolder = (Get-Content -LiteralPath (Join-Path $modLib "$modProject\scripts\settings.json") -Raw | ConvertFrom-Json).modName
$dllDir = Join-Path $modLib "$modProject\debug-ml-$MelonVersion\$modFolder\ModCode\dll"
foreach ($f in (Join-Path $bin 'GGBH_MOD_ML07.dll'), (Join-Path $bin 'SlotDataPath.dll'), (Join-Path $dllDir 'ModLib.dll')) {
    if (-not (Test-Path -LiteralPath $f)) { throw "Not built: $f (run without -NoBuild)" }
}

$out = & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $project 'update-game-assemblies.ps1') -MelonVersion $MelonVersion -PrepareSandbox
if ($LASTEXITCODE -ne 0) { throw "update-game-assemblies.ps1 -PrepareSandbox failed ($LASTEXITCODE)" }
$out | Select-Object -SkipLast 1 | ForEach-Object { Write-Host $_ }
$sandbox = "$(@($out)[-1])".Trim()
if (-not (Test-Path -LiteralPath (Join-Path $sandbox 'guigubahuang.exe'))) { throw "No sandbox: '$sandbox'" }

Copy-Item -LiteralPath (Join-Path $bin 'GGBH_MOD_ML07.dll') -Destination (Join-Path $sandbox 'Mods') -Force
Copy-Item -LiteralPath (Join-Path $bin 'SlotDataPath.dll') -Destination (Join-Path $sandbox 'Plugins') -Force
$dataDir = Join-Path $env:USERPROFILE "AppData\LocalLow\guigugame\guigubahuang-ml-$MelonVersion"
$modLogDir = Join-Path $dataDir 'mod\flQrxq'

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
# the ModLib logs grow all day: only what this run writes (length of each file now)
$before = @{}
if (Test-Path -LiteralPath $modLogDir) { Get-ChildItem -LiteralPath $modLogDir -Filter '*.log' | ForEach-Object { $before[$_.Name] = $_.Length } }
$env:GGBH_ML07_DLL_OVERRIDE = $dllDir
Enable-GameKillJob
$start = Get-Date
Write-Info "Starting the sandbox game (MelonLoader $MelonVersion, ModLib DLLs from $dllDir)"
$p = Start-Process -FilePath (Join-Path $sandbox 'guigubahuang.exe') -WorkingDirectory $sandbox -PassThru `
    -ArgumentList (@('-logFile', "`"$unityLog`"") + ($GameArgs -split '\s+' | Where-Object { $_ }))
Add-GameToKillJob $p

$deadline = $start.AddMinutes($TimeoutMinutes)
$initAt = $null
$shown = 0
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
        if (-not $initAt -and ($lines -match 'InitModMain: MOD_flQrxq')) { $initAt = Get-Date; Write-Info "ModLib initialized; waiting $SettleSeconds s (title screen)" }
        if ($initAt -and ((Get-Date) - $initAt).TotalSeconds -ge $SettleSeconds) { $result = 'loaded'; break }
        if (-not (Get-SandboxGame)) {
            $p.Refresh()
            $result = "exited (code $(if ($p.HasExited) { '0x{0:X8}' -f $p.ExitCode } else { '?' }))"
            break
        }
    }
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
if (Test-Path -LiteralPath $modLogDir) {
    foreach ($f in Get-ChildItem -LiteralPath $modLogDir -Filter '*.log' | Where-Object { $_.LastWriteTime -ge $start }) {
        $text = Read-SharedText $f.FullName ([long]$before[$f.Name])
        [IO.File]::WriteAllText((Join-Path $run "mod-flQrxq-$($f.Name)"), $text)
        $modErrors += ($text -split "`r?`n" | Where-Object { $_ -match '(?i)exception|\berror\b' })
    }
}
$melonText = Read-SharedText $melonLog
$melonErrors = @($melonText -split "`r?`n" | Where-Object { $_ -match '\[ERROR\]' })
$modLogs = @(Get-ChildItem -LiteralPath $run -Filter 'mod-flQrxq-*').Count

Write-Title "MelonLoader $MelonVersion - ModLib"
Write-Info "Result: $result; MelonLoader errors: $($melonErrors.Count); ModLib log files: $modLogs; ModLib error lines: $($modErrors.Count)"
$melonErrors | Select-Object -First 15 | ForEach-Object { Write-Host "  $_" -ForegroundColor Red }
$modErrors | Select-Object -First 15 | ForEach-Object { Write-Host "  $_" -ForegroundColor Red }
Write-Info "Logs: $run"
if ($result -eq 'loaded' -and -not $melonErrors -and -not $modErrors -and $modLogs -gt 0) { Write-Ok 'ModLib loaded without an error'; exit 0 }
Write-Err 'ModLib did not load cleanly'
exit 1
