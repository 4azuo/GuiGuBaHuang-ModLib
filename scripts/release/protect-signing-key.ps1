<#
.SYNOPSIS
  Encrypts a signing key of a mod with DPAPI, or exports a backup of it (docs/guide/10-Signing.md).

.DESCRIPTION
  Without -Export: the plain key %USERPROFILE%\.modsign\<KeyId>.xml (made by new-signing-key.ps1 before 2.4.13, or with
  -NoProtect) is encrypted for the current Windows user into <KeyId>.dpapi (_signing-key.ps1), read back, then the plain
  file is deleted (-Keep keeps it). The scripts that sign (sign-mod.ps1 by copy-to-steam, set-signing-secrets.ps1) read
  either file.

  -Export <file>: writes the plain XML of the key to <file>, outside any git repository, for a backup (an offline disk, a
  password manager). DPAPI ties the .dpapi file to this Windows user: without a backup, a new Windows install loses the key.

.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File scripts/release/protect-signing-key.ps1 -KeyId 2026-12
.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File scripts/release/protect-signing-key.ps1 -KeyId 2026-12 -Export E:\backup\2026-12.xml
#>
param(
    [Parameter(Mandatory = $true)][string]$KeyId,
    [string]$Export,
    [switch]$Keep,
    [switch]$Force
)

$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "_signing-key.ps1")

$file = Get-SigningKeyFile $KeyId
if (-not $file) { throw "Key $KeyId not found in $($script:SIGNING_KEY_DIR)" }
$xml = Read-SigningKeyXml $file

# a private RSA key
$rsa = [System.Security.Cryptography.RSA]::Create()
try {
    $rsa.FromXmlString($xml)
    if (-not $rsa.ExportParameters($true).D) { throw "$file holds no private key" }
} finally { $rsa.Dispose() }

if ($Export) {
    $Export = [System.IO.Path]::GetFullPath($Export)
    $dir = Split-Path -Parent $Export
    if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
    if ((Test-InGitRepository $dir) -and -not $Force) { throw "$dir is inside a git repository: choose a folder outside any repository" }
    if ((Test-Path -LiteralPath $Export) -and -not $Force) { throw "$Export exists (or -Force)" }
    [System.IO.File]::WriteAllText($Export, $xml, (New-Object System.Text.UTF8Encoding $false))
    Write-Host "Backup of key $KeyId (plain XML): $Export. Keep it offline; anyone reading it can sign as you." -ForegroundColor Yellow
    return
}

if ($file.EndsWith('.dpapi', [System.StringComparison]::OrdinalIgnoreCase)) {
    Write-Host "Key $KeyId is already protected: $file" -ForegroundColor Green
    return
}
$out = Join-Path $script:SIGNING_KEY_DIR "$KeyId.dpapi"
if ((Test-Path -LiteralPath $out) -and -not $Force) { throw "$out exists (or -Force)" }
Write-ProtectedSigningKey $xml $out
if (-not $Keep) {
    Remove-Item -LiteralPath $file -Force
    Write-Host "Plain key deleted: $file" -ForegroundColor Green
}
Write-Host "Key $KeyId protected (DPAPI, Windows user $($env:USERNAME)): $out" -ForegroundColor Green
Write-Host "Keep a backup: -Export <offline disk>\$KeyId.xml" -ForegroundColor Yellow
