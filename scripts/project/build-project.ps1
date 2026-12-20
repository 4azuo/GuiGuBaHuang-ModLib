# Shared by the mods using ModLib (GuiGuBaHuang-ModLib/scripts/project): run through the wrapper of the same name in
# <ProjectId>/scripts (-ProjectScripts = that folder: settings.json of the project, auto-built-errors.log).
# Build Project - Release
# -ResourcesOnly: no dotnet build, only the copy of ModConf/ModImg/ModAssets/SteamImg to debug/ (the CI, which cannot build:
# debug/<mod>/ModCode/dll is committed, the copied folders are git-ignored)
param([Parameter(Mandatory = $true)][string]$ProjectScripts, [switch]$ResourcesOnly)

# Read settings from JSON file
$settingsPath = Join-Path $ProjectScripts "settings.json"
if (!(Test-Path $settingsPath)) {
    Write-Host "❌ Settings file not found: $settingsPath" -ForegroundColor Red
    exit 1
}

$settings = Get-Content -Path $settingsPath -Raw | ConvertFrom-Json
$projectId = $settings.projectId

Write-Host "========================================" -ForegroundColor Cyan
Write-Host "Building Project $projectId - Release" -ForegroundColor Cyan
Write-Host "========================================" -ForegroundColor Cyan

# Root of the mod repository (parent of the project folder)
$rootDir = Split-Path (Split-Path $ProjectScripts -Parent) -Parent
Push-Location $rootDir

if ($ResourcesOnly) {
    Write-Host "Resources only (no build)" -ForegroundColor Yellow
    $global:LASTEXITCODE = 0
} else {
    Write-Host "Building solution..." -ForegroundColor Yellow
    # without the MSBuild hooks of the C# Dev Kit of VS Code (terminals / tasks of VS Code): its tasks need the .NET of
    # the extension and fail with MSB4062 in a build from a terminal
    foreach ($v in 'CustomAfterMicrosoftCommonTargets', 'CustomAfterMicrosoftCommonCrossTargetingTargets', 'EnableProjectDataOnBuild') {
        Remove-Item -Path "Env:$v" -ErrorAction SilentlyContinue
    }
    dotnet build "$projectId/ModProject/ModCode/ModMain/ModMain.sln" --configuration Release
}

Pop-Location

if ($LASTEXITCODE -eq 0) {
    Write-Host "✅ Project built successfully!" -ForegroundColor Green
    
    # Copy ModConf, ModImg, and SteamImg to debug folder
    Write-Host "`nCopying resources to debug folder..." -ForegroundColor Yellow
    $modName = $settings.modName
    $projectPath = Join-Path $rootDir "$projectId/ModProject"
    $debugPath = Join-Path $rootDir "$projectId/debug/$modName"
    
    # Ensure debug folder exists
    if (!(Test-Path $debugPath)) {
        New-Item -ItemType Directory -Path $debugPath -Force | Out-Null
    }
    
    # Copy ModConf folder
    $modConfSource = Join-Path $projectPath "ModConf"
    $modConfDest = Join-Path $debugPath "ModConf"
    if (Test-Path $modConfSource) {
        if (Test-Path $modConfDest) {
            Remove-Item -Path $modConfDest -Recurse -Force
        }
        Copy-Item -Path $modConfSource -Destination $modConfDest -Recurse -Force
        Write-Host "  ✓ Copied ModConf" -ForegroundColor Green
    }
    
    # Copy ModImg folder
    $modImgSource = Join-Path $projectPath "ModImg"
    $modImgDest = Join-Path $debugPath "ModImg"
    if (Test-Path $modImgSource) {
        if (Test-Path $modImgDest) {
            Remove-Item -Path $modImgDest -Recurse -Force
        }
        Copy-Item -Path $modImgSource -Destination $modImgDest -Recurse -Force
        Write-Host "  ✓ Copied ModImg" -ForegroundColor Green
    }
    
    # Copy ModAssets folder (files the mod reads itself: g.mod.GetModPathRoot(id)\ModAssets, e.g. a description)
    $modAssetsSource = Join-Path $projectPath "ModAssets"
    $modAssetsDest = Join-Path $debugPath "ModAssets"
    if (Test-Path $modAssetsSource) {
        if (Test-Path $modAssetsDest) {
            Remove-Item -Path $modAssetsDest -Recurse -Force
        }
        Copy-Item -Path $modAssetsSource -Destination $modAssetsDest -Recurse -Force
        Write-Host "  Copied ModAssets" -ForegroundColor Green
    }

    # Copy SteamImg folder
    $steamImgSource = Join-Path $projectPath "SteamImg"
    $steamImgDest = Join-Path $debugPath "SteamImg"
    if (Test-Path $steamImgSource) {
        if (Test-Path $steamImgDest) {
            Remove-Item -Path $steamImgDest -Recurse -Force
        }
        Copy-Item -Path $steamImgSource -Destination $steamImgDest -Recurse -Force
        Write-Host "  ✓ Copied SteamImg" -ForegroundColor Green
    }

    # The license of the repository goes with every build (the Workshop folder, the release zips, the signature)
    $licenseSource = Join-Path $rootDir "LICENSE"
    if (Test-Path -LiteralPath $licenseSource) {
        Copy-Item -LiteralPath $licenseSource -Destination (Join-Path $debugPath "LICENSE") -Force
        Write-Host "  ✓ Copied LICENSE" -ForegroundColor Green
    }
    
    Write-Host "✅ Resources copied successfully!" -ForegroundColor Green

    # A signature of the former build (release/sign-mod.ps1) no longer matches the new files: removed, so that a deploy
    # of this build is not reported as a changed copy (sign again before a release: docs/guide/10-Signing.md)
    if (-not $ResourcesOnly) {
        foreach ($sigFile in 'ModSignature.json', 'ModSignature.sig') {
            $p = Join-Path $debugPath $sigFile
            if (Test-Path -LiteralPath $p) {
                Remove-Item -LiteralPath $p -Force
                Write-Host "  Removed $sigFile of the former build (sign again before a release)" -ForegroundColor Yellow
            }
        }
    }

    # The version of the mod editor's project (ModProject.cache "ver" and "curUpdateDesc", sent with an upload)
    # follows the version of the source code (versionFile / versionPattern of settings.json, as the release tag).
    # Not in the CI (-ResourcesOnly): it changes a file of the repository.
    if (-not $ResourcesOnly -and $settings.versionFile -and $settings.versionPattern) {
        $versionFile = Join-Path $rootDir (Join-Path $projectId $settings.versionFile)
        $cacheFile = Join-Path $projectPath 'ModProject.cache'
        $m = if (Test-Path -LiteralPath $versionFile) { [regex]::Match((Get-Content -LiteralPath $versionFile -Raw), $settings.versionPattern) } else { $null }
        if (-not $m -or -not $m.Success) {
            Write-Host "⚠️  Version not found in ${versionFile}: ModProject.cache not updated" -ForegroundColor Yellow
        } elseif (Test-Path -LiteralPath $cacheFile) {
            $ver = "v$($m.Groups[1].Value)"
            $text = [IO.File]::ReadAllText($cacheFile)
            # only the values of "ver" and "curUpdateDesc" (the update note of an upload): the rest of the file is kept
            # byte for byte (written by the game)
            $new = [regex]::Replace($text, '("(?:ver|curUpdateDesc)"\s*:\s*")[^"]*(")', '${1}' + $ver + '$2')
            if ($new -ne $text) {
                [IO.File]::WriteAllText($cacheFile, $new, (New-Object System.Text.UTF8Encoding $false))
                Write-Host "  ✓ ModProject.cache version: $ver" -ForegroundColor Green
            }
        }
    }
} else {
    Write-Host "❌ Failed to build project!" -ForegroundColor Red
    exit $LASTEXITCODE
}