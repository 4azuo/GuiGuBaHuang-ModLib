<#
.SYNOPSIS
    Delete the logs of a mod repository older than a number of days, after a confirmation.
.DESCRIPTION
    Lists what would be deleted in logs\ of the repository: the files at the top of logs\, and the items inside its
    folders (a run of logs\autotest, logs\game-runs, logs\unittests...), whose creation date is older than -Days days,
    with their creation date and size, and the total; then asks before deleting (y / N).
    Never deleted: a pinned run (pinned.json in its folder: pin-test-run.ps1), the generated pages logs\test-viewer and
    logs\promo-viewer (their data is written again: test-viewer\update-data.ps1 runs after a deletion), the lock files
    (*.lock) and what is in use (a file of a running game or run cannot be removed: reported, the rest goes on).
    Keep ASCII-only (Windows PowerShell 5.1 reads BOM-less scripts as ANSI).
.PARAMETER Days
    Delete what was created more than this many days ago (default 7; 0: everything but the kept items).
.PARAMETER Yes
    Delete without asking (scripts).
.PARAMETER List
    Only list, delete nothing.
.PARAMETER IncludePinned
    Pinned runs too (same as -Pinned delete).
.PARAMETER Pinned
    keep (default) or delete: the pinned runs older than -Days are deleted too (VS Code task).
.PARAMETER KeepLatest
    Keep the newest this many items of each kind whatever their age (0: none kept). The kind of an item inside a folder
    of logs\ is that folder (logs\autotest, logs\game-runs...), the kind of a file at the top of logs\ its name without
    the numbers / date at its end (balance-check-20261207-131802.out, balance-check-20261208-005037.out: balance-check).
    A pinned run kept anyway does not count.
.PARAMETER RepoRoot
    The mod repository (default: the one holding ModLib, or the git repository of the current folder).
.EXAMPLE
    .\GuiGuBaHuang-ModLib\scripts\clean-logs.ps1 -Days 7
    .\GuiGuBaHuang-ModLib\scripts\clean-logs.ps1 -Days 7 -KeepLatest 3 -Pinned delete
    .\GuiGuBaHuang-ModLib\scripts\clean-logs.ps1 -Days 30 -List
#>
param(
    [ValidateRange(0, 3650)][int]$Days = 7,
    [switch]$Yes,
    [switch]$List,
    [switch]$IncludePinned,
    [ValidateSet('keep', 'delete')][string]$Pinned = 'keep',
    [ValidateRange(0, 10000)][int]$KeepLatest = 0,
    [string]$RepoRoot
)

$ErrorActionPreference = 'Stop'
if ($Pinned -eq 'delete') { $IncludePinned = [switch]$true }
if ($RepoRoot) { $env:MOD_REPO = (Resolve-Path -LiteralPath $RepoRoot).Path }
. (Join-Path $PSScriptRoot 'game\_game.ps1')
$repo = (Get-GamePaths).Repo
$logs = Join-Path $repo 'logs'
if (-not (Test-Path -LiteralPath $logs)) { Write-Host "No logs folder: $logs"; exit 0 }

# generated pages and locks: never deleted
$keepFolders = @('test-viewer', 'promo-viewer')
$limit = (Get-Date).AddDays(-$Days)

function Get-Size([System.IO.FileSystemInfo]$item) {
    if (-not $item.PSIsContainer) { return [int64]$item.Length }
    $sum = 0L
    foreach ($f in Get-ChildItem -LiteralPath $item.FullName -Recurse -File -Force -ErrorAction SilentlyContinue) { $sum += $f.Length }
    return $sum
}

function Format-Size([int64]$bytes) {
    if ($bytes -ge 1GB) { return '{0:N2} GB' -f ($bytes / 1GB) }
    if ($bytes -ge 1MB) { return '{0:N1} MB' -f ($bytes / 1MB) }
    if ($bytes -ge 1KB) { return '{0:N0} KB' -f ($bytes / 1KB) }
    return "$bytes B"
}

# the kind of a file at the top of logs\: its name without the numbers / date at its end (and its extension)
function Get-Kind([System.IO.FileSystemInfo]$item) {
    $name = [System.IO.Path]::GetFileNameWithoutExtension($item.Name)
    $kind = $name -replace '([-_.]?[0-9][0-9a-zA-Z]*)+$', ''
    if (-not $kind) { $kind = $name }
    return "logs\$kind$($item.Extension)"
}

function Test-Pinned([System.IO.FileSystemInfo]$item) {
    return $item.PSIsContainer -and (Test-Path -LiteralPath (Join-Path $item.FullName 'pinned.json'))
}

# every item that may go: the files at the top of logs\, the items inside its folders, with its kind
$all = New-Object System.Collections.Generic.List[object]
foreach ($top in Get-ChildItem -LiteralPath $logs -Force) {
    if ($top.PSIsContainer) {
        if ($keepFolders -contains $top.Name) { continue }
        foreach ($item in Get-ChildItem -LiteralPath $top.FullName -Force) {
            if ($item.Name -like '*.lock') { continue }
            $all.Add([pscustomobject]@{ Item = $item; Kind = "logs\$($top.Name)"; Pin = (Test-Pinned $item) })
        }
    }
    elseif ($top.Name -notlike '*.lock') {
        $all.Add([pscustomobject]@{ Item = $top; Kind = (Get-Kind $top); Pin = $false })
    }
}

# the newest -KeepLatest of each kind stay (a pinned run kept anyway does not count)
$latest = @{}
if ($KeepLatest -gt 0) {
    foreach ($grp in $all | Where-Object { $IncludePinned -or -not $_.Pin } | Group-Object Kind) {
        foreach ($x in $grp.Group | Sort-Object { $_.Item.CreationTime } -Descending | Select-Object -First $KeepLatest) { $latest[$x.Item.FullName] = $true }
    }
}

$candidates = New-Object System.Collections.Generic.List[object]
$pinnedKept = 0
$keptLatest = 0
foreach ($x in $all) {
    if ($x.Item.CreationTime -ge $limit) { continue }
    if ($x.Pin -and -not $IncludePinned) { $pinnedKept++; continue }
    if ($latest.ContainsKey($x.Item.FullName)) { $keptLatest++; continue }
    $candidates.Add($x)
}

Write-Host ("Logs of {0} created before {1:yyyy-MM-dd HH:mm} ({2} days):" -f $logs, $limit, $Days) -ForegroundColor Cyan
if ($candidates.Count -eq 0) {
    Write-Host 'Nothing to delete.' -ForegroundColor Green
    if ($pinnedKept -gt 0) { Write-Host "$pinnedKept pinned run(s) kept (-Pinned delete to delete them too)." }
    if ($keptLatest -gt 0) { Write-Host "$keptLatest item(s) kept as the newest $KeepLatest of their kind." }
    exit 0
}

$rows = foreach ($x in $candidates) {
    $c = $x.Item
    [pscustomobject]@{
        Created = $c.CreationTime
        Size    = Get-Size $c
        Type    = if ($x.Pin) { 'PINNED' } elseif ($c.PSIsContainer) { 'folder' } else { 'file' }
        Path    = $c.FullName.Substring($logs.Length + 1)
        Item    = $c
    }
}
$rows = @($rows | Sort-Object Created)
$total = ($rows | Measure-Object -Property Size -Sum).Sum
$rows | Format-Table @{ Label = 'Created'; Expression = { $_.Created.ToString('yyyy-MM-dd HH:mm') } },
    @{ Label = 'Size'; Expression = { Format-Size $_.Size }; Align = 'Right' }, Type, Path -AutoSize | Out-Host
Write-Host ("{0} item(s), {1} in all." -f $rows.Count, (Format-Size $total)) -ForegroundColor Yellow
$pinnedOut = @($rows | Where-Object { $_.Type -eq 'PINNED' }).Count
if ($pinnedOut -gt 0) { Write-Host "$pinnedOut of them PINNED (-Pinned delete)." -ForegroundColor Red }
if ($pinnedKept -gt 0) { Write-Host "$pinnedKept pinned run(s) kept (-Pinned delete to delete them too)." }
if ($keptLatest -gt 0) { Write-Host "$keptLatest item(s) kept as the newest $KeepLatest of their kind." }
if ($List) { exit 0 }

if (-not $Yes) {
    $answer = Read-Host 'Delete them? (y / N)'
    if ($answer -notmatch '^(y|yes)$') { Write-Host 'Nothing deleted.'; exit 0 }
}

$freed = 0L
$failed = 0
foreach ($r in $rows) {
    try {
        Remove-Item -LiteralPath $r.Item.FullName -Recurse -Force -ErrorAction Stop
        $freed += $r.Size
    }
    catch {
        $failed++
        Write-Host "Not deleted (in use?): $($r.Path): $($_.Exception.Message)" -ForegroundColor Red
    }
}
Write-Host ("Deleted {0} item(s), {1} freed{2}." -f ($rows.Count - $failed), (Format-Size $freed), $(if ($failed) { ", $failed not deleted" } else { '' })) -ForegroundColor Green

# the test viewer lists the runs left
$viewer = Join-Path $PSScriptRoot '..\test-viewer\update-data.ps1'
if (Test-Path -LiteralPath $viewer) {
    Write-Host 'Updating the test viewer (logs/test-viewer: it reads every run left, a minute or two)...' -ForegroundColor Cyan
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    try { & powershell -NoProfile -ExecutionPolicy Bypass -File $viewer -RepoRoot $repo | Out-Null; Write-Host ('Test viewer updated ({0:N0} s). Done.' -f $sw.Elapsed.TotalSeconds) -ForegroundColor Green }
    catch { Write-Host "Test viewer not updated: $($_.Exception.Message)" -ForegroundColor Yellow }
}
