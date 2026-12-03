<#
.SYNOPSIS
    Makes the game assemblies of a MelonLoader version (the references to build a mod for that MelonLoader), from the
    installed game, and keeps them in GuiGuBaHuang-ModLib\game-assemblies\ml-<version> (git-ignored).

.DESCRIPTION
    MelonLoader generates the game assemblies (Il2CppAssemblies for 0.6+, Managed for 0.5) at the first start of the game,
    from GameAssembly.dll + global-metadata.dat; they are not published. This script runs the real generator of the wanted
    MelonLoader version, in a copy of the game that does not touch the installed game:
    - sandbox %LOCALAPPDATA%\ggbh-ml-<version>: the files of the game root copied, its folders as junctions, no Mods /
      Plugins / UserLibs, the MelonLoader package of the version (version.dll + MelonLoader\);
    - .NET 6 for MelonLoader 0.7 when the machine has none: a portable runtime in MelonLoader\Dependencies\dotnet;
    - the game started with --melonloader.agfregenerate, closed as soon as the generator is done (Latest.log reaches
      "Loading Mods"); the Unity log goes to the sandbox (-logFile), not to the Player.log of the game.
    Result in game-assemblies\ml-<version>:
      Il2CppAssemblies\ (or Managed\)  the game assemblies
      MelonLoader\                     the framework DLLs of the package (net6\ for 0.6+, the MelonLoader\ root for 0.5)
      manifest.json                    MelonLoader version, SHA256 of GameAssembly.dll and global-metadata.dat, date
      generate.log                     Latest.log of the generation
    Il2CppAssemblies\Assembly-CSharp.dll is a reference copy without its extension methods (Mono.Cecil of
    3385996759\CodeArtifacts; manifest.json gameExtensionsRemoved): Il2CppInterop makes extension methods of the game
    (BigFightExtensions.GetName / IsHero...) in namespace Il2Cpp, imported everywhere, ambiguous with the ones of ModLib
    (WUnitHelper.GetName / IsHero); the build for 0.5.4 binds to ModLib, so does this one. Only the reference changes:
    the game runs its own Assembly-CSharp.
    Up to date (same MelonLoader version, same hashes of the game files): nothing is done. A game update changes the hashes:
    the assemblies are made again.
    Packages: game-assemblies\packages\ml-<version> (MelonLoader.x64.zip of the GitHub release v<version>, downloaded
    once, or -PackagePath), game-assemblies\packages\dotnet-runtime-<ver> (portable .NET runtime).
    Versions: -MelonVersion, else "melonLoaderVersions" of GuiGuBaHuang-ModLib\scripts\settings.json.
    Keep ASCII-only (Windows PowerShell 5.1 reads BOM-less scripts as ANSI).

.EXAMPLE
    .\scripts\project\update-game-assemblies.ps1
    .\scripts\project\update-game-assemblies.ps1 -MelonVersion 0.7.3 -PackagePath C:\Downloads\MelonLoader.x64
    .\scripts\project\update-game-assemblies.ps1 -Check     # exit 1 when a version is missing or out of date
#>
param(
    [string[]]$MelonVersion,
    # MelonLoader.x64.zip or its extracted folder (holding version.dll + MelonLoader\), instead of the download
    [string]$PackagePath,
    [string]$GamePath,
    [switch]$Force,
    [switch]$Check,
    # make the assemblies when needed, then the sandbox ready to run (the generated MelonLoader kept); prints its path last
    [switch]$PrepareSandbox,
    [int]$TimeoutMinutes = 30,
    [string]$DotnetRuntimeVersion = '6.0.36'
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
. (Join-Path $PSScriptRoot '..\game\_game.ps1')

$modLib = $script:ModLibDir
$root = Join-Path $modLib 'game-assemblies'
$packages = Join-Path $root 'packages'

if (-not $MelonVersion) {
    $s = Read-JsonFile (Join-Path $modLib 'scripts\settings.json')
    $MelonVersion = @($s.melonLoaderVersions | Where-Object { $_ })
}
if (-not $MelonVersion) { throw 'No MelonLoader version: -MelonVersion or "melonLoaderVersions" in GuiGuBaHuang-ModLib\scripts\settings.json' }
if ($PackagePath -and @($MelonVersion).Count -gt 1) { throw '-PackagePath goes with one -MelonVersion' }

$paths = Get-GamePaths -GamePath $GamePath
$game = $paths.GamePath
if (-not $game -or -not (Test-Path -LiteralPath (Join-Path $game 'GameAssembly.dll'))) { throw "Game not found (GameAssembly.dll): '$game' (-GamePath)" }
$gameAssembly = Join-Path $game 'GameAssembly.dll'
$metadata = Join-Path $game 'guigubahuang_Data\il2cpp_data\Metadata\global-metadata.dat'
if (-not (Test-Path -LiteralPath $metadata)) { throw "global-metadata.dat not found: $metadata" }

# ------------------------------------------------------------------ helpers
function Get-Sha256([string]$Path) { return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant() }

$gameHash = Get-Sha256 $gameAssembly
$metaHash = Get-Sha256 $metadata

# The assembly folder of a MelonLoader folder: Il2CppAssemblies (0.6+) or Managed (0.5).
function Get-AssemblyFolder([string]$MelonDir) {
    foreach ($n in 'Il2CppAssemblies', 'Managed') {
        $d = Join-Path $MelonDir $n
        if (Test-Path -LiteralPath (Join-Path $d 'Assembly-CSharp.dll')) { return $d }
    }
    return $null
}

# Up to date: manifest of the same version and game files, assemblies present.
function Test-UpToDate([string]$Version) {
    $out = Join-Path $root "ml-$Version"
    $mf = Join-Path $out 'manifest.json'
    if (-not (Test-Path -LiteralPath $mf)) { return $false }
    $m = Read-JsonFile $mf
    if ($m.melonLoaderVersion -ne $Version -or $m.gameAssemblySha256 -ne $gameHash -or $m.globalMetadataSha256 -ne $metaHash) { return $false }
    return [bool](Get-AssemblyFolder $out)
}

# The MelonLoader.dll of a package (net6\ for 0.6+, the MelonLoader\ root for 0.5).
function Get-MelonDll([string]$Package) {
    foreach ($p in 'MelonLoader\net6\MelonLoader.dll', 'MelonLoader\MelonLoader.dll') {
        $f = Join-Path $Package $p
        if (Test-Path -LiteralPath $f) { return $f }
    }
    return $null
}

# Package folder of a version: -PackagePath, else game-assemblies\packages\ml-<version> (downloaded when missing).
function Get-Package([string]$Version) {
    $dir = Join-Path $packages "ml-$Version"
    if ($PackagePath) {
        $src = (Resolve-Path -LiteralPath $PackagePath).Path
        if (Test-Path -LiteralPath $dir) { Remove-Item -LiteralPath $dir -Recurse -Force }
        New-Item -ItemType Directory -Path $dir -Force | Out-Null
        if ((Get-Item -LiteralPath $src).PSIsContainer) { Copy-Item -Path (Join-Path $src '*') -Destination $dir -Recurse -Force }
        else { Expand-Archive -LiteralPath $src -DestinationPath $dir -Force }
    }
    elseif (-not (Get-MelonDll $dir)) {
        $url = "https://github.com/LavaGang/MelonLoader/releases/download/v$Version/MelonLoader.x64.zip"
        $zip = Join-Path $packages "MelonLoader-$Version.x64.zip"
        New-Item -ItemType Directory -Path $packages -Force | Out-Null
        Write-Info "Downloading $url"
        Invoke-WebRequest -Uri $url -OutFile $zip -UseBasicParsing
        if (Test-Path -LiteralPath $dir) { Remove-Item -LiteralPath $dir -Recurse -Force }
        Expand-Archive -LiteralPath $zip -DestinationPath $dir -Force
        Remove-Item -LiteralPath $zip -Force
    }
    $dll = Get-MelonDll $dir
    if (-not $dll -or -not (Test-Path -LiteralPath (Join-Path $dir 'version.dll'))) { throw "Not a MelonLoader x64 package (version.dll + MelonLoader\): $dir" }
    $fv = (Get-Item -LiteralPath $dll).VersionInfo.FileVersion
    if (-not "$fv".StartsWith($Version)) { throw "The package is MelonLoader $fv, not $Version`: $dir" }
    return $dir
}

# A .NET runtime of the major version on the machine (dotnet --list-runtimes).
function Test-DotnetRuntime([int]$Major) {
    if (-not (Test-Command 'dotnet')) { return $false }
    return [bool](& dotnet --list-runtimes 2>$null | Where-Object { $_ -match "^Microsoft\.NETCore\.App $Major\." })
}

# Portable .NET runtime (game-assemblies\packages\dotnet-runtime-<ver>), downloaded once.
function Get-PortableDotnet {
    $dir = Join-Path $packages "dotnet-runtime-$DotnetRuntimeVersion"
    if (Test-Path -LiteralPath (Join-Path $dir 'host\fxr')) { return $dir }
    $url = "https://builds.dotnet.microsoft.com/dotnet/Runtime/$DotnetRuntimeVersion/dotnet-runtime-$DotnetRuntimeVersion-win-x64.zip"
    $zip = Join-Path $packages "dotnet-runtime-$DotnetRuntimeVersion.zip"
    New-Item -ItemType Directory -Path $packages -Force | Out-Null
    Write-Info "Downloading $url"
    Invoke-WebRequest -Uri $url -OutFile $zip -UseBasicParsing
    Expand-Archive -LiteralPath $zip -DestinationPath $dir -Force
    Remove-Item -LiteralPath $zip -Force
    return $dir
}

# Removes a folder holding junctions without following them.
function Remove-Sandbox([string]$Dir) {
    if (-not (Test-Path -LiteralPath $Dir)) { return }
    Get-ChildItem -LiteralPath $Dir -Recurse -Force -Attributes ReparsePoint -ErrorAction SilentlyContinue |
        Sort-Object { $_.FullName.Length } -Descending | ForEach-Object { [IO.Directory]::Delete($_.FullName) }
    Remove-Item -LiteralPath $Dir -Recurse -Force
}

# The sandbox of a version: game root files copied (MelonLoader never writes to the game files), folders as junctions,
# without the loader parts of the installed game; the MelonLoader package; a fresh MelonLoader\ for each run (the
# generator downloads of the sandbox, Cpp2IL and the Unity dependencies, are kept).
$LoaderItems = @('MelonLoader', 'Mods', 'Plugins', 'UserLibs', 'UserData', 'dotnet', 'version.dll', 'winhttp.dll', 'Player.log')
function New-Sandbox([string]$Version, [string]$Package, [switch]$KeepMelon) {
    $dir = Join-Path $env:LOCALAPPDATA "ggbh-ml-$Version"
    if ($dir -match '[^\x00-\x7F]') { throw "The sandbox path must be ASCII (MelonLoader): $dir" }
    if ($dir.Length -gt 100) { throw "The sandbox path is too long for the generator (MAX_PATH): $dir" }
    New-Item -ItemType Directory -Path $dir -Force | Out-Null
    # guigubahuang_Data: its own folder (sub folders as junctions, files linked or copied) with globalgamemanagers without
    # "Force Single Instance": the sandbox runs next to a game already running. Made again each time (links only: a game
    # update replaces the files of the game, a hard link would keep the old ones).
    $data = Join-Path $dir 'guigubahuang_Data'
    $have = Get-Item -LiteralPath $data -Force -ErrorAction SilentlyContinue
    if ($have -and $have.LinkType -eq 'Junction') { [IO.Directory]::Delete($data) }
    elseif ($have) { Remove-Sandbox $data }
    $srcData = Join-Path $game 'guigubahuang_Data'
    New-Item -ItemType Directory -Path $data -Force | Out-Null
    foreach ($item in Get-ChildItem -LiteralPath $srcData -Force) {
        $target = Join-Path $data $item.Name
        if ($item.Name -eq 'globalgamemanagers') { continue }
        if ($item.PSIsContainer) { New-Item -ItemType Junction -Path $target -Target $item.FullName | Out-Null }
        else {
            try { New-Item -ItemType HardLink -Path $target -Target $item.FullName -ErrorAction Stop | Out-Null }
            catch { Copy-Item -LiteralPath $item.FullName -Destination $target }
        }
    }
    Copy-GgmNoSingleInstance (Join-Path $srcData 'globalgamemanagers') (Join-Path $data 'globalgamemanagers')
    foreach ($item in Get-ChildItem -LiteralPath $game -Force) {
        if ($LoaderItems -contains $item.Name -or $item.Name -eq 'guigubahuang_Data') { continue }
        $target = Join-Path $dir $item.Name
        if ($item.PSIsContainer) {
            $have = Get-Item -LiteralPath $target -Force -ErrorAction SilentlyContinue
            if ($have -and $have.LinkType -eq 'Junction' -and (Test-SamePath ($have.Target | Select-Object -First 1) $item.FullName)) { continue }
            if ($have) { Remove-Sandbox $target }
            New-Item -ItemType Junction -Path $target -Target $item.FullName | Out-Null
        }
        else {
            $have = Get-Item -LiteralPath $target -Force -ErrorAction SilentlyContinue
            if ($have -and $have.Length -eq $item.Length -and $have.LastWriteTimeUtc -eq $item.LastWriteTimeUtc) { continue }
            Copy-Item -LiteralPath $item.FullName -Destination $target -Force
        }
    }
    # the loader of the version
    Copy-Item -LiteralPath (Join-Path $Package 'version.dll') -Destination (Join-Path $dir 'version.dll') -Force
    $melon = Join-Path $dir 'MelonLoader'
    # -KeepMelon (-PrepareSandbox): the MelonLoader\ of the last generation is kept when it has the assemblies
    $fresh = -not ($KeepMelon -and (Get-AssemblyFolder $melon))
    $keep = Join-Path $dir 'generator-cache'
    $gen = Join-Path $melon 'Dependencies\Il2CppAssemblyGenerator'
    if ($fresh -and (Test-Path -LiteralPath $gen)) {
        if (Test-Path -LiteralPath $keep) { Remove-Item -LiteralPath $keep -Recurse -Force }
        Move-Item -LiteralPath $gen -Destination $keep
    }
    if ($fresh) {
        if (Test-Path -LiteralPath $melon) { Remove-Sandbox $melon }
        Copy-Item -LiteralPath (Join-Path $Package 'MelonLoader') -Destination $melon -Recurse -Force
    }
    if ($fresh -and (Test-Path -LiteralPath $keep)) {
        # the generator of the package first, then the downloads of the last run
        Copy-Item -Path (Join-Path $keep '*') -Destination $gen -Recurse -Force -ErrorAction SilentlyContinue
        Copy-Item -Path (Join-Path $Package 'MelonLoader\Dependencies\Il2CppAssemblyGenerator\*') -Destination $gen -Recurse -Force
        Remove-Item -LiteralPath $keep -Recurse -Force
    }
    foreach ($d in 'Mods', 'Plugins', 'UserLibs') { New-Item -ItemType Directory -Path (Join-Path $dir $d) -Force | Out-Null }
    # .NET 6 for MelonLoader 0.6+ (net6\) when the machine has none: the portable folder MelonLoader reads (0.7.3+)
    if (Test-Path -LiteralPath (Join-Path $melon 'net6')) {
        if (Test-DotnetRuntime 6) { Write-Info '.NET 6 runtime installed' }
        else {
            $rt = Get-PortableDotnet
            $link = Join-Path $melon 'Dependencies\dotnet'
            if (-not (Test-Path -LiteralPath $link)) { New-Item -ItemType Junction -Path $link -Target $rt | Out-Null }
            Write-Info "Portable .NET $DotnetRuntimeVersion`: $rt"
        }
    }
    return $dir
}

# Text of a log the game keeps open for writing.
function Read-SharedText([string]$Path) {
    $fs = [IO.File]::Open($Path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete)
    try { return (New-Object IO.StreamReader($fs)).ReadToEnd() } finally { $fs.Dispose() }
}

# Runs the game of the sandbox until the generator is done; returns the Latest.log text.
function Invoke-Generator([string]$Sandbox) {
    $exe = Join-Path $Sandbox 'guigubahuang.exe'
    $log = Join-Path $Sandbox 'MelonLoader\Latest.log'
    $unityLog = Join-Path $Sandbox 'Player.log'
    if (Test-Path -LiteralPath $log) { Remove-Item -LiteralPath $log -Force }
    $gameArgs = @('--melonloader.agfregenerate', '--melonloader.disablestartscreen',
        '-logFile', "`"$unityLog`"", '-screen-fullscreen', '0', '-screen-width', '800', '-screen-height', '450')
    Enable-GameKillJob
    Write-Info "Starting the game of the sandbox (generator, up to $TimeoutMinutes min)..."
    $p = Start-Process -FilePath $exe -WorkingDirectory $Sandbox -ArgumentList $gameArgs -PassThru
    Add-GameToKillJob $p
    $deadline = (Get-Date).AddMinutes($TimeoutMinutes)
    $text = ''
    $shown = 0
    try {
        while ((Get-Date) -lt $deadline) {
            Start-Sleep -Seconds 2
            if (Test-Path -LiteralPath $log) {
                $text = Read-SharedText $log
                $lines = $text -split "`r?`n"
                for ($i = $shown; $i -lt $lines.Count - 1; $i++) {
                    if ($lines[$i] -match 'Il2CppAssemblyGenerator|MelonLoader v|ERROR|Runtime Type|HostFXR') { Write-Host "  $($lines[$i])" -ForegroundColor DarkGray }
                }
                $shown = [Math]::Max($shown, $lines.Count - 1)
                if ($text -match 'Loading Mods\.\.\.') { return $text }
            }
            $p.Refresh()
            if ($p.HasExited) {
                # the game may restart itself: follow a process of the sandbox
                $next = Get-Process -Name $script:GameProcessName -ErrorAction SilentlyContinue |
                    Where-Object { "$($_.Path)".StartsWith($Sandbox, [StringComparison]::OrdinalIgnoreCase) } | Select-Object -First 1
                if (-not $next) { throw "The game of the sandbox exited (code $($p.ExitCode)) before the generator was done: $log" }
                $p = $next
            }
        }
        throw "The generator was not done after $TimeoutMinutes min: $log"
    }
    finally {
        Get-Process -Name $script:GameProcessName -ErrorAction SilentlyContinue |
            Where-Object { "$($_.Path)".StartsWith($Sandbox, [StringComparison]::OrdinalIgnoreCase) } |
            ForEach-Object { Write-Info "Closing the game of the sandbox (pid $($_.Id))"; Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue }
    }
}

# The extension methods of the game code (Assembly-CSharp.dll of Il2CppAssemblies) made plain static methods, in these
# references only (the game never loads them). Il2CppInterop puts the game types in the namespace Il2Cpp: a mod imports
# it (global using) like ModLib.Helper, and a game extension of the same name (BigFightExtensions.GetName / IsHero of
# WorldUnitBase) becomes ambiguous with the ModLib one (WUnitHelper.GetName / IsHero) that the build for 0.5.4 calls
# (the game types in the global namespace there). A mod calling a game extension as an extension fails to build: not a
# silent change. Mono.Cecil: the .NET Framework copy of ModLib (CodeArtifacts of its project). Marked in manifest.json.
function Remove-GameExtensions([string]$Out) {
    $mf = Join-Path $Out 'manifest.json'
    $m = Read-JsonFile $mf
    $dir = Join-Path $Out 'Il2CppAssemblies'
    $file = Join-Path $dir 'Assembly-CSharp.dll'
    if ($m.gameExtensionsRemoved -or -not (Test-Path -LiteralPath $file)) { return }
    $cecil = Join-Path $modLib "$((Read-JsonFile (Join-Path $modLib 'scripts\settings.json')).modProject)\CodeArtifacts\Mono.Cecil.dll"
    if (-not ('Mono.Cecil.ModuleDefinition' -as [type])) { [void][Reflection.Assembly]::Load([IO.File]::ReadAllBytes($cecil)) }
    $resolver = New-Object Mono.Cecil.DefaultAssemblyResolver
    $resolver.AddSearchDirectory($dir)
    $resolver.AddSearchDirectory((Join-Path $Out 'MelonLoader'))
    $rp = New-Object Mono.Cecil.ReaderParameters
    $rp.AssemblyResolver = $resolver
    $module = [Mono.Cecil.ModuleDefinition]::ReadModule((New-Object IO.MemoryStream(, [IO.File]::ReadAllBytes($file))), $rp)
    $n = 0
    foreach ($t in $module.GetTypes()) {
        foreach ($owner in @($t) + @($t.Methods)) {
            foreach ($ca in @($owner.CustomAttributes | Where-Object { $_.AttributeType.FullName -eq 'System.Runtime.CompilerServices.ExtensionAttribute' })) {
                [void]$owner.CustomAttributes.Remove($ca)
                if ($owner -isnot [Mono.Cecil.TypeDefinition]) { $n++ }
            }
        }
    }
    $module.Write($file)
    $module.Dispose()
    $m | Add-Member -NotePropertyName gameExtensionsRemoved -NotePropertyValue $n -Force
    $m | ConvertTo-Json | Set-Content -LiteralPath $mf -Encoding UTF8
    Write-Info "Assembly-CSharp.dll: $n game extension methods made plain static methods (references only)"
}

# ------------------------------------------------------------------ main
Write-Info "Game: $game"
Write-Info "GameAssembly.dll $gameHash"
Write-Info "global-metadata.dat $metaHash"

$stale = @()
foreach ($v in $MelonVersion) {
    if (-not $Force -and (Test-UpToDate $v)) {
        if (-not $Check) { Remove-GameExtensions (Join-Path $root "ml-$v") }
        Write-Ok "ml-$v up to date: $(Join-Path $root "ml-$v")"
        continue
    }
    $stale += $v
}
if ($Check) {
    if ($stale) { Write-Warn "Missing or out of date: $($stale -join ', ') (run without -Check)"; exit 1 }
    exit 0
}

foreach ($v in $stale) {
    Write-Title "MelonLoader $v"
    $pkg = Get-Package $v
    $sandbox = New-Sandbox $v $pkg
    $text = Invoke-Generator $sandbox

    $melon = Join-Path $sandbox 'MelonLoader'
    $asm = Get-AssemblyFolder $melon
    if ($text -match '(?i)generation failed|failed to generate' -or -not $asm) {
        throw "The generator failed (no Assembly-CSharp.dll): $(Join-Path $melon 'Latest.log')"
    }

    $out = Join-Path $root "ml-$v"
    if (Test-Path -LiteralPath $out) { Remove-Item -LiteralPath $out -Recurse -Force }
    New-Item -ItemType Directory -Path $out -Force | Out-Null
    Copy-Item -LiteralPath $asm -Destination (Join-Path $out (Split-Path $asm -Leaf)) -Recurse
    # framework references: net6\ (0.6+), else the DLLs of the MelonLoader\ root (0.5)
    $fw = Join-Path $out 'MelonLoader'
    New-Item -ItemType Directory -Path $fw -Force | Out-Null
    $net6 = Join-Path $pkg 'MelonLoader\net6'
    if (Test-Path -LiteralPath $net6) { Copy-Item -Path (Join-Path $net6 '*') -Destination $fw -Recurse }
    else { Copy-Item -Path (Join-Path $pkg 'MelonLoader\*.dll') -Destination $fw }
    Copy-Item -LiteralPath (Join-Path $melon 'Latest.log') -Destination (Join-Path $out 'generate.log')

    [ordered]@{
        melonLoaderVersion   = $v
        melonLoaderFile      = (Get-Item -LiteralPath (Get-MelonDll $pkg)).VersionInfo.ProductVersion
        assemblies           = Split-Path $asm -Leaf
        gameAssemblySha256   = $gameHash
        globalMetadataSha256 = $metaHash
        generatedAt          = (Get-Date).ToString('s')
    } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'manifest.json') -Encoding UTF8
    Remove-GameExtensions $out
    $count =@(Get-ChildItem -LiteralPath (Join-Path $out (Split-Path $asm -Leaf)) -Filter *.dll).Count
    Write-Ok "ml-$v`: $count assemblies in $out"
}

if ($PrepareSandbox) {
    $v = @($MelonVersion)[0]
    $dir = New-Sandbox $v (Get-Package $v) -KeepMelon
    if (-not (Get-AssemblyFolder (Join-Path $dir 'MelonLoader'))) { Write-Warn "The sandbox has no assemblies yet: MelonLoader makes them at its first start" }
    Write-Ok "Sandbox of MelonLoader $v`: $dir"
    Write-Output $dir
}
