<#
.SYNOPSIS
  Signs the build output of a mod: ModSignature.json (SHA-256 of every file) + ModSignature.sig at the root of
  Mod_<id> (ModSignatureHelper, docs/guide/10-Signing.md). Shared by the repositories using ModLib.

.DESCRIPTION
  Run it on the final files, after the last build and before the copy to the Workshop folder / the upload / the zip:
  a file changed after the signature (a rebuild, a config) is reported as changed by the game.
  Folder: -ModFolder, else the single <ProjectId>/debug/Mod_<id> of the project (-Project, else "modProject" of
  <repo>/scripts/settings.json). Every file of the folder is listed, except ModSignature.* and ModProject/ (the files of
  the game's mod editor). Version: versionFile / versionPattern of <ProjectId>/scripts/settings.json (or -Version).
  Private key: -KeyFile (made by new-signing-key.ps1: <id>.dpapi, encrypted for the Windows user, or the plain <id>.xml), else the environment variable MOD_SIGNING_KEY (that XML, or
  its base64); key id: -KeyId, else MOD_SIGNING_KEY_ID. The signature is checked again with the public key before the
  script ends; -PublicKey (base64url modulus, as in the key source) also checks that the key is the published one.
  Repository: -RepoRoot, else the git repository of the current folder.

.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File GuiGuBaHuang-ModLib/scripts/release/sign-mod.ps1 -KeyFile $env:USERPROFILE\.modsign\2026-12.dpapi -KeyId 2026-12
  powershell -NoProfile -ExecutionPolicy Bypass -File scripts/release/sign-mod.ps1 -ModFolder 3385996759/debug-ml-0.7.3/Mod_flQrxq
#>
param(
    [string]$RepoRoot,
    [string]$Project,
    [string]$ModFolder,
    [string]$KeyFile,
    [string]$KeyId,
    [string]$Version,
    [string]$PublicKey,
    # mod id of a folder not named Mod_<id> (the Workshop folder <project id> of copy-to-steam)
    [string]$ModId
)

$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "_signing-key.ps1")

$MANIFEST_NAME = "ModSignature.json"
$SIGNATURE_NAME = "ModSignature.sig"

function ConvertTo-Base64Url([byte[]]$Bytes) {
    return [Convert]::ToBase64String($Bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_')
}

function Get-Sha256Hex([string]$Path) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    $f = [System.IO.File]::OpenRead($Path)
    try { return (($sha.ComputeHash($f) | ForEach-Object { $_.ToString("x2") }) -join "") }
    finally { $f.Dispose(); $sha.Dispose() }
}

if (-not $RepoRoot) {
    try { $RepoRoot = (& git rev-parse --show-toplevel 2>$null) } catch { $RepoRoot = $null }
    if (-not $RepoRoot -and -not $ModFolder) { throw "Not in a git repository: pass -RepoRoot or -ModFolder" }
}
if ($RepoRoot) { $RepoRoot = (Resolve-Path -LiteralPath $RepoRoot).Path }

# project of the repository (settings) -> folder, version
$projSettings = $null
if ($RepoRoot) {
    if (-not $Project) {
        $common = Join-Path $RepoRoot "scripts/settings.json"
        if (Test-Path -LiteralPath $common) { $Project = (Get-Content -LiteralPath $common -Raw | ConvertFrom-Json).modProject }
    }
    if ($Project) {
        $f = Join-Path $RepoRoot "$Project/scripts/settings.json"
        if (Test-Path -LiteralPath $f) { $projSettings = Get-Content -LiteralPath $f -Raw | ConvertFrom-Json }
    }
}
if (-not $ModFolder) {
    if (-not $Project) { throw "No project: pass -Project or -ModFolder" }
    $debug = Join-Path $RepoRoot "$Project/debug"
    $mods = @(Get-ChildItem -LiteralPath $debug -Directory -Filter "Mod_*")
    if ($mods.Count -ne 1) { throw "Expected one Mod_<id> folder in $debug, found $($mods.Count)" }
    $ModFolder = $mods[0].FullName
}
$ModFolder = (Resolve-Path -LiteralPath $ModFolder).Path.TrimEnd('\', '/')
$folderName = Split-Path -Leaf $ModFolder
if ($ModId) { $modId = $ModId }
elseif ($folderName -match '^Mod_(.+)$') { $modId = $Matches[1] }
else { throw "$ModFolder is not a Mod_<id> folder: pass -ModId" }

if (-not $Version -and $projSettings -and $projSettings.versionFile) {
    $vf = Join-Path $RepoRoot (Join-Path $Project $projSettings.versionFile)
    $m = [regex]::Match((Get-Content -LiteralPath $vf -Raw), $projSettings.versionPattern)
    if ($m.Success) { $Version = $m.Groups[1].Value }
}
if (-not $Version) { throw "No version: pass -Version" }

# private key
if ($KeyFile) { $xml = Read-SigningKeyXml $KeyFile }
elseif ($env:MOD_SIGNING_KEY) {
    $xml = $env:MOD_SIGNING_KEY.Trim()
    if (-not $xml.StartsWith("<")) { $xml = [System.Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($xml)) }
}
else { throw "No private key: pass -KeyFile or set MOD_SIGNING_KEY" }
if (-not $KeyId) { $KeyId = $env:MOD_SIGNING_KEY_ID }
if (-not $KeyId) { throw "No key id: pass -KeyId or set MOD_SIGNING_KEY_ID (the id of the key in the key source)" }

# files: every file except the signature and the editor project files, '/' separators, ordinal order
$files = [ordered]@{}
$root = $ModFolder + [System.IO.Path]::DirectorySeparatorChar
$all = Get-ChildItem -LiteralPath $ModFolder -Recurse -File -Force | ForEach-Object {
    $_.FullName.Substring($root.Length).Replace('\', '/')
} | Where-Object { $_ -ne $MANIFEST_NAME -and $_ -ne $SIGNATURE_NAME -and -not $_.StartsWith("ModProject/") }
$sorted = [System.Collections.Generic.List[string]]::new()
foreach ($r in $all) { $sorted.Add($r) }
$sorted.Sort([System.StringComparer]::Ordinal)
foreach ($rel in $sorted) { $files[$rel] = Get-Sha256Hex (Join-Path $ModFolder $rel) }
if ($files.Count -eq 0) { throw "No file in $ModFolder" }

$manifest = [ordered]@{
    v       = 1
    modId   = $modId
    version = $Version
    keyId   = $KeyId
    issued  = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
    files   = $files
}
$json = $manifest | ConvertTo-Json -Depth 5
$bytes = (New-Object System.Text.UTF8Encoding $false).GetBytes($json)

# RSA.Create: Windows PowerShell 5.1 and pwsh 7 on Linux (the CI)
$rsa = [System.Security.Cryptography.RSA]::Create()
try {
    $rsa.FromXmlString($xml)
    $p = $rsa.ExportParameters($false)
    if ($p.Modulus.Length -lt 256) { throw "The key is not RSA-2048 or larger" }
    if ((ConvertTo-Base64Url $p.Exponent) -ne "AQAB") { throw "The exponent of the key is not 65537" }
    $pub = ConvertTo-Base64Url $p.Modulus
    if ($PublicKey -and $PublicKey.Trim() -ne $pub) { throw "The private key is not the one of -PublicKey" }
    $sig = $rsa.SignData($bytes, [System.Security.Cryptography.HashAlgorithmName]::SHA256, [System.Security.Cryptography.RSASignaturePadding]::Pkcs1)
    if (-not $rsa.VerifyData($bytes, $sig, [System.Security.Cryptography.HashAlgorithmName]::SHA256, [System.Security.Cryptography.RSASignaturePadding]::Pkcs1)) {
        throw "The signature does not verify"
    }
} finally { $rsa.Dispose() }

[System.IO.File]::WriteAllBytes((Join-Path $ModFolder $MANIFEST_NAME), $bytes)
[System.IO.File]::WriteAllText((Join-Path $ModFolder $SIGNATURE_NAME), (ConvertTo-Base64Url $sig), (New-Object System.Text.ASCIIEncoding))

Write-Host "Signed $modId $Version ($($files.Count) files) with key $KeyId" -ForegroundColor Green
Write-Host "  $ModFolder\$MANIFEST_NAME"
Write-Host "  $ModFolder\$SIGNATURE_NAME"
Write-Host "  public key: $pub"
