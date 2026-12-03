<#
.SYNOPSIS
    Shared paths for game tools (dot-source: . (Join-Path $PSScriptRoot '_game.ps1'))
.DESCRIPTION
    The game tools (GuiGuBaHuang-ModLib/scripts/game) are shared by the mods using ModLib; they work on the mod
    repository holding ModLib as a submodule (Get-ModRepo). The mod repository provides scripts/settings.json
    ("modProject", "modName", "modId" = folder of the mod in <game data>/mod, "projects" = built/deployed in this
    order, "dependencies" = projects of other repositories deployed, not built, before them: the ModLib of the submodule) ; helpers: ../setup/_common.ps1 of ModLib (Read-JsonFile, Find-GameInstall, Write-Info...).
    Keep ASCII-only (Windows PowerShell 5.1 reads BOM-less scripts as ANSI).
#>

$script:GameToolsDir = $PSScriptRoot
$script:ModLibDir = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
# The mod repository: $env:MOD_REPO, else the folder holding the ModLib submodule.
function Get-ModRepo {
    if ($env:MOD_REPO -and (Test-Path -LiteralPath $env:MOD_REPO)) { return (Resolve-Path -LiteralPath $env:MOD_REPO).Path }
    # ModLib as a submodule: the mod repository around it; ModLib alone: ModLib itself
    $parent = Split-Path $script:ModLibDir -Parent
    if (Test-Path -LiteralPath (Join-Path $parent 'scripts\settings.json')) { return $parent }
    return $script:ModLibDir
}
. (Join-Path $PSScriptRoot '..\setup\_common.ps1')

# The mod of the repository (scripts\settings.json): project id, name, folder in <game data>\mod, deployed projects.
function Get-ModInfo {
    $repo = Get-ModRepo
    $s = Read-JsonFile (Join-Path $repo 'scripts\settings.json')
    $project = if ($s.modProject) { [string]$s.modProject } else { [string]$s.releaseAllVersionProject }
    return [pscustomobject]@{
        Repo     = $repo
        Project  = $project
        Name     = if ($s.modName) { [string]$s.modName } else { $project }
        Id       = [string]$s.modId
        Projects = @($s.projects)
        Dependencies = @($s.dependencies | Where-Object { $_ })
        Tests    = Join-Path $repo "$project\tests"
    }
}

$script:GameProcessName = 'guigubahuang'

# All folders/files the game tools care about.
# Game slot of this process (scripts/game/new-game-slot.ps1): $env:GGBH_SLOT, 1 when not set. Slot N >= 2 is the copy of
# the game in %LOCALAPPDATA%\ggbh-slotN, run next to the normal game (slot 1) for parallel autotests.
function Get-GameSlot {
    $n = 0
    if ([int]::TryParse("$env:GGBH_SLOT", [ref]$n) -and $n -ge 2) { return $n }
    return 1
}

function Get-SlotGamePath([int]$Slot) { return (Join-Path $env:LOCALAPPDATA "ggbh-slot$Slot") }

function Get-GamePaths {
    param([string]$GamePath)
    if (-not $GamePath -and (Get-GameSlot) -ge 2) { $GamePath = Get-SlotGamePath (Get-GameSlot) }

    $repo = Get-ModRepo
    $settings = Read-JsonFile (Join-Path $repo 'scripts\settings.json')

    $install = $null
    if (-not $GamePath) {
        $install = Find-GameInstall
        if ($install) { $GamePath = $install.GamePath }
    }
    if (-not $GamePath) {
        $mcSettings = Join-Path $repo 'GuiGuBaHuang-ModCreator\ModCreator\Resources\settings.json'
        if (Test-Path $mcSettings) { $GamePath = (Read-JsonFile $mcSettings).gameFolderPath }
    }

    $workshop = $settings.steamWorkshopPath
    if (-not $workshop -and $install) { $workshop = $install.WorkshopPath }

    # Unity persistent data: Player.log, ModLib logs (mod\<modId>\*.log)
    $data = Join-Path $env:USERPROFILE 'AppData\LocalLow\guigugame\guigubahuang'
    # a game slot keeps its own game data folder (tools/SlotDataPath, installed by new-game-slot.ps1)
    if ((Get-GameSlot) -ge 2) { $data += "-slot$(Get-GameSlot)" }
    $melon = if ($GamePath) { Join-Path $GamePath 'MelonLoader' } else { $null }

    return [pscustomobject]@{
        Repo            = $repo
        ModLib          = $script:ModLibDir
        Projects        = @($settings.projects)
        Mod             = Get-ModInfo
        GamePath        = $GamePath
        GameExe         = if ($GamePath) { Join-Path $GamePath 'guigubahuang.exe' } else { $null }
        Workshop        = $workshop
        GameData        = $data
        PlayerLog       = Join-Path $data 'Player.log'
        ModLogs         = Join-Path $data 'mod'
        MelonDir        = $melon
        MelonLog        = if ($melon) { Join-Path $melon 'Latest.log' } else { $null }
        MelonProxy      = if ($GamePath) { Join-Path $GamePath 'version.dll' } else { $null }
        ModLoadComplete = if ($melon) { Join-Path $melon 'GGBH_MOD_LOAD_COMPLETE.txt' } else { $null }
        GameRuns        = Join-Path $repo 'logs\game-runs'
    }
}

# MelonLoader's proxy (version.dll) refuses to start when the game path contains
# non-ASCII characters (the Steam folder name is Chinese). Starting the exe through
# a directory junction with an ASCII path works around it. Returns the junction path
# (created if needed), or the game path itself when it is already ASCII.
function Get-AsciiGamePath {
    param([string]$GamePath, [string]$Repo)
    if ($GamePath -notmatch '[^\x00-\x7F]') { return $GamePath }

    # Outside the repo on purpose: editors/indexers would follow a junction into the 29 GB game folder
    $candidates = @(
        (Join-Path $env:LOCALAPPDATA 'ggbh-game-link'),
        (Join-Path $env:PUBLIC 'ggbh-game-link')
    ) | Where-Object { $_ -notmatch '[^\x00-\x7F]' -and $_.Length -le 100 }
    # Length limit: MelonLoader's assembly generator writes paths ~150 chars below the
    # game folder and fails past MAX_PATH (260)

    foreach ($link in $candidates) {
        $item = Get-Item -LiteralPath $link -Force -ErrorAction SilentlyContinue
        if ($item) {
            if ($item.LinkType -eq 'Junction' -and (Test-SamePath ($item.Target | Select-Object -First 1) $GamePath)) { return $link }
            continue   # something else lives there, try the next candidate
        }
        try {
            New-Item -ItemType Junction -Path $link -Target $GamePath -ErrorAction Stop | Out-Null
            Write-Info "Created ASCII junction $link -> $GamePath"
            return $link
        }
        catch { Write-Warn "Could not create junction at ${link}: $($_.Exception.Message)" }
    }
    return $null
}

# The game of this slot (Get-GameSlot): slot N = the exe in ggbh-slotN, slot 1 = any other game.
function Get-GameProcess {
    $slot = Get-GameSlot
    return Get-Process -Name $script:GameProcessName -ErrorAction SilentlyContinue | Where-Object {
        $exe = "$($_.Path)"
        if ($slot -ge 2) { $exe -match "\\ggbh-slot$slot\\" } else { $exe -notmatch '\\ggbh-slot\d+\\' }
    } | Select-Object -First 1
}

# ------------------------------------------------------------------ games closed with their run (Windows job object)
# The games of an autotest run are closed by Windows when the script that started the run ends, also when it is killed
# (then no finally runs: a parallel run stopped for low memory left 4 games running all night). The first script of a
# run (Enable-GameKillJob: run-autotest-parallel.ps1, run-effect-gallery.ps1, run-autotest.ps1 without -KeepGame) makes
# a job object "kill on job close" whose handle stays open while it runs, and gives its name to its children
# (GGBH_KILL_JOB); run-game.ps1 puts the game in it (Add-GameToKillJob). run-game.ps1 alone (no GGBH_KILL_JOB) does not.
if (-not ('GgbhKillJob' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class GgbhKillJob
{
    [StructLayout(LayoutKind.Sequential)]
    struct BasicLimit
    {
        public long PerProcessUserTimeLimit; public long PerJobUserTimeLimit; public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize; public UIntPtr MaximumWorkingSetSize; public uint ActiveProcessLimit;
        public UIntPtr Affinity; public uint PriorityClass; public uint SchedulingClass;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct IoCounters { public ulong R, W, O, RB, WB, OB; }
    [StructLayout(LayoutKind.Sequential)]
    struct ExtendedLimit
    {
        public BasicLimit Basic; public IoCounters Io; public UIntPtr ProcessMemoryLimit; public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed; public UIntPtr PeakJobMemoryUsed;
    }
    const int ExtendedLimitInformation = 9;
    const uint KillOnJobClose = 0x2000, AssignAndQuery = 0x0001 | 0x0004;
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateJobObject(IntPtr attributes, string name);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr OpenJobObject(uint access, bool inherit, string name);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetInformationJobObject(IntPtr job, int infoClass, ref ExtendedLimit info, uint length);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool IsProcessInJob(IntPtr process, IntPtr job, out bool result);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);

    // never closed: Windows closes it when this process ends, then kills every process of the job
    static IntPtr held = IntPtr.Zero;

    public static void Create(string name)
    {
        if (held != IntPtr.Zero) return;
        var job = CreateJobObject(IntPtr.Zero, name);
        if (job == IntPtr.Zero) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        var info = new ExtendedLimit();
        info.Basic.LimitFlags = KillOnJobClose;
        if (!SetInformationJobObject(job, ExtendedLimitInformation, ref info, (uint)Marshal.SizeOf(typeof(ExtendedLimit))))
        {
            var err = Marshal.GetLastWin32Error();
            CloseHandle(job);
            throw new System.ComponentModel.Win32Exception(err);
        }
        held = job;
    }

    public static void Assign(string name, IntPtr process)
    {
        var job = OpenJobObject(AssignAndQuery, false, name);
        if (job == IntPtr.Zero) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        try
        {
            bool already;
            if (IsProcessInJob(process, job, out already) && already) return;   // started by a game of the job
            if (!AssignProcessToJobObject(job, process)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }
        finally { CloseHandle(job); }
    }
}
'@
}

# The games started from now on by this script and its children are killed when this script ends (no-op when a parent
# script of the run already made the job).
function Enable-GameKillJob {
    if ($env:GGBH_KILL_JOB) { return }
    $name = "Local\ggbh-games-$PID"
    try {
        [GgbhKillJob]::Create($name)
        $env:GGBH_KILL_JOB = $name
    }
    catch { Write-Warn "Games will not be closed if this script is killed (job object: $($_.Exception.Message))" }
}

# Puts a game process in the job of the run (GGBH_KILL_JOB); nothing without one. A process the game starts itself (a
# restart) is in the job too.
function Add-GameToKillJob($Process) {
    if (-not $env:GGBH_KILL_JOB -or -not $Process) { return }
    try {
        [GgbhKillJob]::Assign($env:GGBH_KILL_JOB, $Process.Handle)
        Write-Info "Game (pid $($Process.Id)) closed with the run if the run is killed"
    }
    catch { Write-Warn "Game (pid $($Process.Id)) not in the job of the run: $($_.Exception.Message)" }
}

# Ask the game to close, kill it after $TimeoutSec.
function Stop-Game {
    param([int]$TimeoutSec = 15)
    $p = Get-GameProcess
    if (-not $p) { return }
    Write-Info "Closing game (pid $($p.Id))..."
    $null = $p.CloseMainWindow()
    if (-not $p.WaitForExit($TimeoutSec * 1000)) {
        Write-Warn 'Game did not close in time - killing it'
        Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue
        $null = $p.WaitForExit(5000)
    }
}

# Copies the game's guigubahuang_Data\globalgamemanagers with Unity's "Force Single Instance" off, so a copy of the game
# (game slot: new-game-slot.ps1, MelonLoader sandbox: update-game-assemblies.ps1) runs next to the normal game.
function Copy-GgmNoSingleInstance([string]$From, [string]$To) {
    $bytes = [IO.File]::ReadAllBytes($From)
    $marker = [Text.Encoding]::ASCII.GetBytes('public.app-category')
    $at = -1
    for ($i = 0; $i -le $bytes.Length - $marker.Length; $i++) {
        $ok = $true
        for ($j = 0; $j -lt $marker.Length; $j++) { if ($bytes[$i + $j] -ne $marker[$j]) { $ok = $false; break } }
        if ($ok) { $at = $i; break }
    }
    if ($at -lt 8) { throw "PlayerSettings not recognized in $From (game updated?): the copy cannot run next to the game" }
    # ... usePlayerLog, bakeCollisionMeshes, forceSingleInstance, useFlipModelSwapchain, resizableWindow,
    # useMacAppStoreValidation, <int length of macAppStoreCategory>, "public.app-category..."
    $flag = $at - 4 - 4
    if ($bytes[$flag] -gt 1 -or $bytes[$flag - 2] -gt 1 -or $bytes[$flag + 1] -gt 1) { throw "Unexpected bytes around forceSingleInstance in $From" }
    Write-Info "forceSingleInstance at byte $flag`: $($bytes[$flag]) -> 0"
    $bytes[$flag] = 0
    [IO.File]::WriteAllBytes($To, $bytes)
}
