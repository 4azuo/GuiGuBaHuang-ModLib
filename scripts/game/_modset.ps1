<#
.SYNOPSIS
    The set of mods the game loads (dot-source after _game.ps1 and _slots.ps1): run-game.ps1 -RequiredModsOnly.
.DESCRIPTION
    The game keeps its enabled mods in a PlayerPrefs value of the registry, shared by every game slot:
    HKCU:\Software\guigugame\guigubahuang, "Mod_LoadData_h<hash>" (REG_BINARY, UTF-8 JSON + NUL):
    {"mods":[{"modFolderName":"<folder>","isLoad":true}, ...]}. <folder> = the folder holding the ModExportData.cache
    of the mod (a Workshop folder id, or e.g. Mod_No7L7r for <workshop>\2828126520\debug\Mod_No7L7r). A mod missing
    from the list is loaded. The game reads the list at its start AND again later (the configs of the mods are loaded
    again when a save is entered), so the short list is kept for the whole game run.

    -RequiredModsOnly writes a list with isLoad:true for the required mods only (the projects of the repository +
    ModLib 3385996759 + "requiredMods" of scripts/settings.json: Workshop folder ids) and isLoad:false for every
    other mod of the Workshop folder; the original is restored when the run ends.
    Locks (<locks> = %LOCALAPPDATA%\ggbh-locks, handles closed by Windows when a process ends):
      modset.lock               short mutex around every check / change of the list and of modset-state.json
      modset-holder-<pid>.lock  held by every run from before its game starts until the game is closed, with its list
                                ("normal" or the hash of a short list) and its slot. Runs with the same list share it
                                (the slots of one parallel run); a run with another list waits until they end. A run
                                with a short list also waits while any other game is running (old scripts, manual
                                play: they read the list again when a save is entered).
      modset-state.json         the original value and the written one: the last holder of the short list restores the
                                original; a run killed meanwhile is repaired by the next run.
    Keep ASCII-only (Windows PowerShell 5.1 reads BOM-less scripts as ANSI).
#>

$script:ModSetKey = 'HKCU:\Software\guigugame\guigubahuang'
$script:ModLibProjectId = '3385996759'
if ($null -eq $script:ModSetState) { $script:ModSetState = $null }

# Name of the registry value ("Mod_LoadData_h<hash>"), $null when the game never wrote it
function Get-ModLoadDataName {
    $item = Get-ItemProperty -LiteralPath $script:ModSetKey -ErrorAction SilentlyContinue
    if (-not $item) { return $null }
    return ($item.PSObject.Properties | Where-Object { $_.Name -match '^Mod_LoadData_h\d+$' } | Select-Object -First 1).Name
}

function Read-ModLoadData([string]$Name) {
    $v = (Get-ItemProperty -LiteralPath $script:ModSetKey -Name $Name -ErrorAction SilentlyContinue).$Name
    if ($v -is [byte[]]) { return , $v }
    return $null
}

function Write-ModLoadData([string]$Name, [byte[]]$Bytes) {
    if (-not (Test-Path -LiteralPath $script:ModSetKey)) { New-Item -Path $script:ModSetKey -Force | Out-Null }
    Set-ItemProperty -LiteralPath $script:ModSetKey -Name $Name -Value $Bytes -Type Binary
}

function ConvertTo-ModLoadBytes([string]$Json) { return , ([Text.Encoding]::UTF8.GetBytes($Json) + [byte[]](0)) }

function Test-SameBytes([byte[]]$A, [byte[]]$B) {
    if ($null -eq $A -or $null -eq $B) { return ($null -eq $A -and $null -eq $B) }
    return ([Convert]::ToBase64String($A) -eq [Convert]::ToBase64String($B))
}

# Required Workshop folder ids of the repository: its projects + ModLib + "requiredMods" of scripts/settings.json
function Get-RequiredMods([string]$Repo) {
    $s = Read-JsonFile (Join-Path $Repo 'scripts\settings.json')
    $ids = @($s.projects | ForEach-Object { Split-Path ([string]$_) -Leaf }) + @($script:ModLibProjectId) + @($s.requiredMods | Where-Object { $_ } | ForEach-Object { [string]$_ })
    return @($ids | Select-Object -Unique)
}

# Mods of the Workshop folder: Folder = modFolderName (folder of ModExportData.cache), Workshop = its Workshop folder id
function Get-WorkshopMods([string]$Workshop) {
    if (-not $Workshop -or -not (Test-Path -LiteralPath $Workshop)) { return @() }
    $root = (Resolve-Path -LiteralPath $Workshop).Path.TrimEnd('\')
    return @(Get-ChildItem -LiteralPath $root -Recurse -Depth 3 -Filter 'ModExportData.cache' -File -ErrorAction SilentlyContinue | ForEach-Object {
        [pscustomobject]@{
            Folder   = Split-Path (Split-Path $_.FullName -Parent) -Leaf
            Workshop = ($_.FullName.Substring($root.Length + 1) -split '\\')[0]
        }
    })
}

function Get-ModSetStateFile { return (Join-Path (Get-GameLockDir) 'modset-state.json') }
function Get-ModSetHolderName { return "modset-holder-$PID.lock" }

# Holders of a mod list still alive, other processes: Name, List ('normal' or the hash of a short list), Slot. The
# files of dead holders are deleted.
function Get-ModSetHolders {
    $own = Get-ModSetHolderName
    return @(Get-ChildItem -LiteralPath (Get-GameLockDir) -Filter 'modset-holder-*.lock' -File -ErrorAction SilentlyContinue | ForEach-Object {
        if ($_.Name -eq $own) { return }
        if (-not (Test-LockHeld $_.Name)) { Remove-Item -LiteralPath $_.FullName -Force -ErrorAction SilentlyContinue; return }
        $info = $null
        try { $info = Get-LockOwner $_.Name | ConvertFrom-Json } catch { }
        [pscustomobject]@{
            Name = $_.Name
            List = if ($info -and $info.list) { [string]$info.list } else { '?' }
            Slot = if ($info) { [int]$info.slot } else { 0 }
            Info = Get-LockOwner $_.Name
        }
    })
}

function Enter-ModSetMutex([int]$WaitMinutes = 5) {
    $deadline = (Get-Date).AddMinutes($WaitMinutes)
    while (-not ($fs = Open-LockFile 'modset.lock' (Get-LockInfo 'modset'))) {
        if ((Get-Date) -gt $deadline) { throw "modset.lock not free after $WaitMinutes min: $(Get-LockOwner 'modset.lock')" }
        Start-Sleep -Milliseconds 300
    }
    return $fs
}

function Read-ModSetState {
    $f = Get-ModSetStateFile
    if (-not (Test-Path -LiteralPath $f)) { return $null }
    try { return (Get-Content -LiteralPath $f -Raw | ConvertFrom-Json) } catch { return $null }
}

# Gives the original value back (state file) and deletes the state; call with the mutex, no short-list holder left
function Restore-ModSetFromState($State) {
    if ($State.original) { Write-ModLoadData $State.name ([Convert]::FromBase64String($State.original)) }
    else { Remove-ItemProperty -LiteralPath $script:ModSetKey -Name $State.name -ErrorAction SilentlyContinue }
    Remove-Item -LiteralPath (Get-ModSetStateFile) -Force -ErrorAction SilentlyContinue
}

# Slot of a game process (1: the normal game, N: %LOCALAPPDATA%\ggbh-slotN)
function Get-GameProcessSlot($Process) {
    if ("$($Process.Path)" -match '\\ggbh-slot(\d+)\\') { return [int]$Matches[1] }
    return 1
}

function Get-ListKey([byte[]]$Bytes) {
    $sha = [Security.Cryptography.SHA1]::Create()
    try { return (-join ($sha.ComputeHash($Bytes) | ForEach-Object { $_.ToString('x2') })) } finally { $sha.Dispose() }
}

# The short list of the repository (bytes) and its enabled / disabled folders
function Get-RequiredModList([string]$Repo, [string]$Workshop, [byte[]]$Original) {
    $required = Get-RequiredMods $Repo
    $mods = Get-WorkshopMods $Workshop
    if (-not $mods) { throw "No mod found in the Workshop folder ($Workshop)" }
    # the order of the list is the load order of the game: the entries of the original list first, in their order,
    # then the mods it does not name (loaded by the game too); entries not in the Workshop folder (local mods...): off
    $workshopOf = @{}
    foreach ($m in $mods) { if (-not $workshopOf.ContainsKey($m.Folder)) { $workshopOf[$m.Folder] = $m.Workshop } }
    $names = New-Object Collections.ArrayList
    if ($Original) {
        try {
            $o = [Text.Encoding]::UTF8.GetString($Original).TrimEnd([char]0) | ConvertFrom-Json
            foreach ($e in $o.mods) { if ($names -notcontains [string]$e.modFolderName) { [void]$names.Add([string]$e.modFolderName) } }
        } catch { Write-Host "Mod list of the game not readable: $($_.Exception.Message)" -ForegroundColor Yellow }
    }
    foreach ($m in $mods) { if ($names -notcontains $m.Folder) { [void]$names.Add($m.Folder) } }
    $list = @($names | ForEach-Object {
        [ordered]@{ modFolderName = $_; isLoad = ($workshopOf.ContainsKey($_) -and $required -contains $workshopOf[$_]) }
    })
    $missing = @($required | Where-Object { $_ -notin @($mods | ForEach-Object Workshop) })
    if ($missing) { Write-Host "Required mods not in the Workshop folder: $($missing -join ', ')" -ForegroundColor Yellow }
    return [pscustomobject]@{
        Bytes    = ConvertTo-ModLoadBytes (ConvertTo-Json -Compress -Depth 4 @{ mods = @($list) })
        Required = $required
        Enabled  = @($list | Where-Object { $_.isLoad } | ForEach-Object { $_.modFolderName })
        Disabled = @($list | Where-Object { -not $_.isLoad } | ForEach-Object { $_.modFolderName })
    }
}

# modset-backup.json of the first version (one run holding modset.lock until the mods were loaded): the original list
# put back when the list is still the one that run wrote; call with the mutex
function Repair-OldModSetBackup {
    $file = Join-Path (Get-GameLockDir) 'modset-backup.json'
    if (-not (Test-Path -LiteralPath $file)) { return }
    try {
        $b = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
        if ($b.written -and (Test-SameBytes (Read-ModLoadData $b.name) ([Convert]::FromBase64String($b.written)))) {
            if ($b.original) { Write-ModLoadData $b.name ([Convert]::FromBase64String($b.original)) }
            Write-Host 'Mod list of the game restored (modset-backup.json of an interrupted run)' -ForegroundColor Yellow
        }
    } catch { }
    Remove-Item -LiteralPath $file -Force -ErrorAction SilentlyContinue
}

<#
  Takes the mod list for the game of this run, held until Exit-ModSet (when the game is closed: the game reads the list
  again when a save is entered). -Short: the short list of the repository (Get-RequiredModList), written unless runs
  with the same list hold it already; waits while runs hold another list or games of other runs are running (they
  would read the short list). Without -Short: the normal list; waits while runs hold a short list (repairs the list
  of killed runs). Returns the short list (-Short).
#>
function Enter-ModSet([string]$Repo, [string]$Workshop, [switch]$Short, [int]$WaitMinutes = 120) {
    $deadline = (Get-Date).AddMinutes($WaitMinutes)
    $said = $false
    while ($true) {
        $wait = $null
        $mutex = Enter-ModSetMutex
        try {
            Repair-OldModSetBackup
            $holders = Get-ModSetHolders
            $st = Read-ModSetState
            if ($st -and -not @($holders | Where-Object { $_.List -ne 'normal' })) {
                Restore-ModSetFromState $st; $st = $null
                Write-Host 'Mod list of the game restored (left by an interrupted -RequiredModsOnly run)' -ForegroundColor Yellow
            }
            $set = $null
            if ($Short) {
                $name = Get-ModLoadDataName
                if (-not $name) { throw "The game has no mod list yet ($($script:ModSetKey)\Mod_LoadData_h*): start it once and open its mod list" }
                $original = if ($st) { if ($st.original) { [Convert]::FromBase64String($st.original) } else { $null } } else { Read-ModLoadData $name }
                $set = Get-RequiredModList $Repo $Workshop $original
                $key = Get-ListKey $set.Bytes
                $same = @($holders | Where-Object { $_.List -eq $key })
                $other = @($holders | Where-Object { $_.List -ne $key })
                $games = @(Get-Process -Name 'guigubahuang' -ErrorAction SilentlyContinue | ForEach-Object { Get-GameProcessSlot $_ } |
                    Where-Object { @($same | ForEach-Object Slot) -notcontains $_ } | Select-Object -Unique)
                if ($other) { $wait = "Other runs hold another mod list:`n" + (($other | ForEach-Object { "  $($_.Info)" }) -join "`n") }
                elseif ($games) { $wait = "Games of other runs are running (slot $($games -join ', ')): they would read the short list" }
                elseif (-not $st) {
                    [IO.File]::WriteAllText((Get-ModSetStateFile), (ConvertTo-Json -Compress @{
                        name = $name; at = (Get-Date).ToString('s'); pid = $PID
                        original = if ($original) { [Convert]::ToBase64String($original) } else { $null }
                        written = [Convert]::ToBase64String($set.Bytes)
                    }))
                    Write-ModLoadData $name $set.Bytes
                }
                elseif ($same) { Write-Host "Required mods only: same list as the game(s) of $($same.Count) other run(s)" -ForegroundColor Cyan }
            }
            else {
                $key = 'normal'
                $other = @($holders | Where-Object { $_.List -ne 'normal' })
                if ($other) { $wait = "Other runs play with the required mods only:`n" + (($other | ForEach-Object { "  $($_.Info)" }) -join "`n") }
            }
            if (-not $wait) {
                $info = ConvertTo-Json -Compress @{ pid = $PID; what = 'modset'; list = $key; slot = (Get-GameSlot); at = (Get-Date).ToString('s'); cwd = (Get-Location).Path }
                $holder = Open-LockFile (Get-ModSetHolderName) $info
                if (-not $holder) { throw "Cannot open $(Get-ModSetHolderName)" }
                $script:SlotLocks[(Get-ModSetHolderName)] = $holder
                $script:ModSetState = [pscustomobject]@{ Short = [bool]$Short; Required = if ($set) { $set.Required } else { @() }; Released = $false }
                return $set
            }
        }
        finally { $mutex.Dispose() }
        if (-not $said) { $said = $true; Write-Host "$wait`n  waiting (max $WaitMinutes min)" -ForegroundColor Yellow }
        if ((Get-Date) -gt $deadline) { throw "Mod list of the game still used by other runs after $WaitMinutes min" }
        Start-Sleep -Seconds 5
    }
}

# Leaves the mod list (the game of the run is closed); the last holder of a short list gives the original list back
function Exit-ModSet {
    $st = $script:ModSetState
    if (-not $st -or $st.Released) { return }
    $mutex = Enter-ModSetMutex
    try {
        $own = Get-ModSetHolderName
        if ($script:SlotLocks.ContainsKey($own)) { try { $script:SlotLocks[$own].Dispose() } catch { }; $script:SlotLocks.Remove($own) }
        Remove-Item -LiteralPath (Join-Path (Get-GameLockDir) $own) -Force -ErrorAction SilentlyContinue
        $state = Read-ModSetState
        if ($state -and -not @(Get-ModSetHolders | Where-Object { $_.List -ne 'normal' })) {
            Restore-ModSetFromState $state
            Write-Host 'Mod list of the game restored' -ForegroundColor Cyan
        }
        $st.Released = $true
    }
    finally { $mutex.Dispose() }
}

# Workshop folder ids of the mods the game loaded (Player.log lines "<load mod>:<workshop>\<id>\...\ModExportData.cache")
function Get-LoadedWorkshopIds([string[]]$ConfPaths, [string]$Workshop) {
    $root = if ($Workshop) { $Workshop.TrimEnd('\') } else { '' }
    return @($ConfPaths | ForEach-Object {
        $p = $_ -replace '/', '\'
        if ($root -and $p.StartsWith($root, [StringComparison]::OrdinalIgnoreCase)) { ($p.Substring($root.Length).Trim('\') -split '\\')[0] }
        else { Split-Path (Split-Path $p -Parent) -Leaf }
    } | Select-Object -Unique)
}
