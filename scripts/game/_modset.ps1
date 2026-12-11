<#
.SYNOPSIS
    The set of mods the game loads (dot-source after _game.ps1 and _slots.ps1): run-game.ps1 -RequiredModsOnly.
.DESCRIPTION
    The game keeps its enabled mods in a PlayerPrefs value of the registry, shared by every game slot:
    HKCU:\Software\guigugame\guigubahuang, "Mod_LoadData_h<hash>" (REG_BINARY, UTF-8 JSON + NUL):
    {"mods":[{"modFolderName":"<folder>","isLoad":true}, ...]}. <folder> = the folder holding the ModExportData.cache
    of the mod (a Workshop folder id, or e.g. Mod_No7L7r for <workshop>\2828126520\debug\Mod_No7L7r). A mod missing
    from the list is loaded.

    -RequiredModsOnly writes a list with isLoad:true for the required mods only (the projects of the repository +
    ModLib 3385996759 + "requiredMods" of scripts/settings.json: Workshop folder ids) and isLoad:false for every
    other mod of the Workshop folder, then restores the original value once the game loaded the configs of its mods
    (Player.log, 10 s after the last one; run-game.ps1) and again when the run ends. Not on
    MelonLoader\GGBH_MOD_LOAD_COMPLETE.txt: the code loader writes it at its start, before the game reads the list.
    The value is shared: the run holds <locks>\modset.lock from the write to the restore; every other run waits on
    it before starting its game. The original value is kept in <locks>\modset-backup.json until restored: a run
    killed meanwhile is repaired by the next run (Repair-ModSet).
    Keep ASCII-only (Windows PowerShell 5.1 reads BOM-less scripts as ANSI).
#>

$script:ModSetKey = 'HKCU:\Software\guigugame\guigubahuang'
$script:ModLibProjectId = '3385996759'
if ($null -eq $script:ModSetState) { $script:ModSetState = $null }

function Get-ModSetBackupFile { return (Join-Path (Get-GameLockDir) 'modset-backup.json') }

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

# Restores the value left by a run killed between its write and its restore (backup file, lock free)
function Repair-ModSet {
    $file = Get-ModSetBackupFile
    if (-not (Test-Path -LiteralPath $file) -or (Test-LockHeld 'modset.lock')) { return }
    if ($script:SlotLocks.ContainsKey('modset.lock')) { return }
    try {
        $b = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
        $current = Read-ModLoadData $b.name
        if ($b.written -and (Test-SameBytes $current ([Convert]::FromBase64String($b.written)))) {
            if ($b.original) { Write-ModLoadData $b.name ([Convert]::FromBase64String($b.original)) }
            else { Remove-ItemProperty -LiteralPath $script:ModSetKey -Name $b.name -ErrorAction SilentlyContinue }
            Write-Host "Mod list of the game restored (left by an interrupted -RequiredModsOnly run, pid $($b.pid))" -ForegroundColor Yellow
        }
        Remove-Item -LiteralPath $file -Force
    }
    catch { Write-Host "Could not repair the mod list of the game from ${file}: $($_.Exception.Message)" -ForegroundColor Yellow }
}

# Waits while another run starts its game with its own mod set (before starting a game)
function Wait-ModSetFree([int]$WaitMinutes = 30) {
    $deadline = (Get-Date).AddMinutes($WaitMinutes)
    $said = $false
    while (Test-LockHeld 'modset.lock') {
        if (-not $said) { $said = $true; Write-Host "Another run starts its game with the required mods only - waiting: $(Get-LockOwner 'modset.lock')" -ForegroundColor Yellow }
        if ((Get-Date) -gt $deadline) { throw "Mod set lock not free after $WaitMinutes min" }
        Start-Sleep -Seconds 3
    }
    Repair-ModSet
}

<#
  Takes the mod set lock and writes the required-only list. Returns the list of enabled / disabled mod folders.
  Restore-ModSet gives the original back.
#>
function Enter-RequiredModsOnly([string]$Repo, [string]$Workshop, [int]$WaitMinutes = 30) {
    $deadline = (Get-Date).AddMinutes($WaitMinutes)
    $said = $false
    $lock = $null
    while (-not ($lock = Open-LockFile 'modset.lock' (Get-LockInfo 'required-mods-only'))) {
        if (-not $said) { $said = $true; Write-Host "Another run starts its game with the required mods only - waiting: $(Get-LockOwner 'modset.lock')" -ForegroundColor Yellow }
        if ((Get-Date) -gt $deadline) { throw "Mod set lock not free after $WaitMinutes min" }
        Start-Sleep -Seconds 3
    }
    $script:SlotLocks['modset.lock'] = $lock
    try {
        $required = Get-RequiredMods $Repo
        $mods = Get-WorkshopMods $Workshop
        if (-not $mods) { throw "No mod found in the Workshop folder ($Workshop)" }
        $name = Get-ModLoadDataName
        if (-not $name) { throw "The game has no mod list yet ($($script:ModSetKey)\Mod_LoadData_h*): start it once and open its mod list" }
        $original = Read-ModLoadData $name

        # the order of the list is the load order of the game: the entries of the original list first, in their order,
        # then the mods it does not name (loaded by the game too); entries not in the Workshop folder (local mods...): off
        $workshopOf = @{}
        foreach ($m in $mods) { if (-not $workshopOf.ContainsKey($m.Folder)) { $workshopOf[$m.Folder] = $m.Workshop } }
        $names = New-Object Collections.ArrayList
        if ($original) {
            try {
                $o = [Text.Encoding]::UTF8.GetString($original).TrimEnd([char]0) | ConvertFrom-Json
                foreach ($e in $o.mods) { if ($names -notcontains [string]$e.modFolderName) { [void]$names.Add([string]$e.modFolderName) } }
            } catch { Write-Host "Mod list of the game not readable: $($_.Exception.Message)" -ForegroundColor Yellow }
        }
        foreach ($m in $mods) { if ($names -notcontains $m.Folder) { [void]$names.Add($m.Folder) } }
        $list = @($names | ForEach-Object {
            [ordered]@{ modFolderName = $_; isLoad = ($workshopOf.ContainsKey($_) -and $required -contains $workshopOf[$_]) }
        })
        $json = ConvertTo-Json -Compress -Depth 4 @{ mods = @($list) }
        $written = ConvertTo-ModLoadBytes $json

        $backup = ConvertTo-Json -Compress @{
            name = $name; pid = $PID; at = (Get-Date).ToString('s')
            original = if ($original) { [Convert]::ToBase64String($original) } else { $null }
            written = [Convert]::ToBase64String($written)
        }
        [IO.File]::WriteAllText((Get-ModSetBackupFile), $backup)
        Write-ModLoadData $name $written
        $script:ModSetState = [pscustomobject]@{ Name = $name; Original = $original; Written = $written; Required = $required; Restored = $false }

        $missing = @($required | Where-Object { $_ -notin @($mods | ForEach-Object Workshop) })
        if ($missing) { Write-Host "Required mods not in the Workshop folder: $($missing -join ', ')" -ForegroundColor Yellow }
        return [pscustomobject]@{
            Required = $required
            Enabled  = @($list | Where-Object { $_.isLoad } | ForEach-Object { $_.modFolderName })
            Disabled = @($list | Where-Object { -not $_.isLoad } | ForEach-Object { $_.modFolderName })
        }
    }
    catch {
        Exit-ModSetLock
        throw
    }
}

function Exit-ModSetLock {
    if ($script:SlotLocks.ContainsKey('modset.lock')) {
        try { $script:SlotLocks['modset.lock'].Dispose() } catch { }
        $script:SlotLocks.Remove('modset.lock')
    }
}

<#
  Gives the original mod list back and frees the lock (once the game read the list). Called again at the end of
  the run: the list is written back if the game wrote the required-only list again meanwhile.
#>
function Restore-ModSet {
    $st = $script:ModSetState
    if (-not $st) { return }
    try {
        $current = Read-ModLoadData $st.Name
        # again at the end: only when the game wrote the list again and no other run is starting with its own list
        if (-not $st.Restored -or ((Test-SameBytes $current $st.Written) -and -not (Test-LockHeld 'modset.lock'))) {
            if ($st.Original) { Write-ModLoadData $st.Name $st.Original }
            else { Remove-ItemProperty -LiteralPath $script:ModSetKey -Name $st.Name -ErrorAction SilentlyContinue }
        }
        $st.Restored = $true
        Remove-Item -LiteralPath (Get-ModSetBackupFile) -Force -ErrorAction SilentlyContinue
    }
    finally { Exit-ModSetLock }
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
