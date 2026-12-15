<#
.SYNOPSIS
  Makes the RSA-2048 key pair that signs the releases of a mod (ModSignatureHelper, docs/guide/10-Signing.md).

.DESCRIPTION
  The private key is written to -Out (default %USERPROFILE%\.modsign\<KeyId>.dpapi), outside any git repository: it never
  goes into a repository, a Workshop item or a zip. By default it is encrypted with DPAPI for the current Windows user
  (_signing-key.ps1): a copy of the file is useless on another account or machine. -NoProtect writes the plain XML
  (<KeyId>.xml) instead. Keep a backup of it (protect-signing-key.ps1 -Export, then an offline disk or a password
  manager): a lost key is replaced by a new one (a new "id" in the key source), never recovered. For the CI, store it in
  a secret (set-signing-secrets.ps1: MOD_SIGNING_KEY and MOD_SIGNING_KEY_ID).

  A mod that already has a key: -EndorseWith <id of the key of before> signs the new key with it ("endorsedBy" and
  "endorsement" of the key entry). The players pinned the keys of before: a new key not endorsed is warned as KeyChanged
  (the domain of the key source may have been taken over), an endorsed one is trusted at once.

  Prints the public key and the key source JSON to publish over HTTPS at the SIGNATURE_KEY_URL of the mod.

.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File scripts/release/new-signing-key.ps1 -KeyId 2026-12 -ModId rLvJjS -WorkshopIds 3844723387
.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File scripts/release/new-signing-key.ps1 -KeyId 2027-06 -ModId rLvJjS -EndorseWith 2026-12
#>
param(
    [string]$KeyId = (Get-Date -Format "yyyy-MM"),
    [string]$Out,
    [string]$ModId = "<mod id>",
    [string[]]$WorkshopIds = @(),
    # id of the key of before (in %USERPROFILE%\.modsign) or its key file: it endorses the new key
    [string]$EndorseWith,
    [switch]$NoProtect,
    [switch]$Force
)

$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "_signing-key.ps1")

if ($EndorseWith -and $ModId -eq "<mod id>") { throw "-EndorseWith needs -ModId (the endorsement names the mod)" }
if (-not $Out) { $Out = Join-Path $script:SIGNING_KEY_DIR ("$KeyId" + $(if ($NoProtect) { '.xml' } else { '.dpapi' })) }
$Out = [System.IO.Path]::GetFullPath($Out)
$dir = Split-Path -Parent $Out
if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }

# never inside a git working tree (a commit would publish the private key)
if ((Test-InGitRepository $dir) -and -not $Force) { throw "$dir is inside a git repository: choose -Out outside any repository (or -Force)" }
if ((Test-Path -LiteralPath $Out) -and -not $Force) { throw "$Out exists: choose another -KeyId / -Out (or -Force to replace it)" }
if (-not $NoProtect -and -not $Out.EndsWith('.dpapi', [System.StringComparison]::OrdinalIgnoreCase)) { throw "-Out of a protected key ends with .dpapi (or pass -NoProtect)" }

# the key of before that endorses the new one
$signerXml = $null
if ($EndorseWith) {
    $signerFile = if (Test-Path -LiteralPath $EndorseWith) { $EndorseWith } else { Get-SigningKeyFile $EndorseWith }
    if (-not $signerFile) { throw "Key $EndorseWith not found in $($script:SIGNING_KEY_DIR) (pass its key file)" }
    $signerXml = Read-SigningKeyXml $signerFile
    $signerId = if (Test-Path -LiteralPath $EndorseWith) { Get-SigningKeyIdOfFile $EndorseWith } else { $EndorseWith }
}

$rsa = New-Object System.Security.Cryptography.RSACng 2048
try {
    $xml = $rsa.ToXmlString($true)
    $p = $rsa.ExportParameters($false)
    $pub = ConvertTo-SigningBase64Url $p.Modulus
} finally { $rsa.Dispose() }

if ($NoProtect) {
    [System.IO.File]::WriteAllText($Out, $xml, (New-Object System.Text.UTF8Encoding $false))
    Set-SigningKeyAcl $Out
}
else { Write-ProtectedSigningKey $xml $Out }

$entry = [ordered]@{ id = $KeyId; publicKey = $pub; revoked = $false }
if ($signerXml) {
    $entry.endorsedBy = $signerId
    $entry.endorsement = New-KeyEndorsement $signerXml $ModId $KeyId $pub
}

$source = [ordered]@{
    modId           = $ModId
    workshopIds     = @($WorkshopIds)
    keys            = @($entry)
    revokedVersions = @()
}

Write-Host "Private key: $Out ($(if ($NoProtect) { 'plain XML' } else { 'DPAPI, this Windows user only' }); never commit it)" -ForegroundColor Green
Write-Host "Backup:      powershell -NoProfile -ExecutionPolicy Bypass -File $(Join-Path $PSScriptRoot 'protect-signing-key.ps1') -KeyId $KeyId -Export <offline disk>\$KeyId.xml" -ForegroundColor Yellow
Write-Host "Key id:      $KeyId"
Write-Host "Public key:  $pub"
if ($signerXml) { Write-Host "Endorsed by: $signerId" }
Write-Host ""
if ($signerXml) {
    Write-Host "Key entry to ADD to the keys of the key source at SIGNATURE_KEY_URL (keep the keys of before):" -ForegroundColor Cyan
    Write-Output ($entry | ConvertTo-Json -Depth 5)
}
else {
    Write-Host "Key source to publish at SIGNATURE_KEY_URL (HTTPS). A mod that already has a key: make it with -EndorseWith <id of that key>, else the players are warned (KeyChanged):" -ForegroundColor Cyan
    Write-Output ($source | ConvertTo-Json -Depth 5)
}
Write-Host ""
Write-Host "Anchor for the SIGNATURE_TRUSTS of another mod that trusts this one (add ',steam:<SteamID64>' for the publisher):" -ForegroundColor Cyan
Write-Output "$ModId=key:$pub"
