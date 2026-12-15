<#
.SYNOPSIS
  Endorses a new public key of a mod with a key of before (docs/guide/10-Signing.md, "A new key").

.DESCRIPTION
  The players pin the keys of the key source of a mod (ModSignatureHelper.PinKeys): a new key is trusted only when a key
  they pinned signed it. new-signing-key.ps1 -EndorseWith does it when the key is made; this script does it for a key made
  otherwise (another machine, a CI). Prints the key entry with "endorsedBy" and "endorsement" to add to the keys of the
  key source.

.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File scripts/release/endorse-signing-key.ps1 -ModId rLvJjS -KeyId 2027-06 -PublicKey <base64url> -EndorseWith 2026-12
#>
param(
    [Parameter(Mandatory = $true)][string]$ModId,
    [Parameter(Mandatory = $true)][string]$KeyId,
    [Parameter(Mandatory = $true)][string]$PublicKey,
    # id of the key of before (in %USERPROFILE%\.modsign) or its key file
    [Parameter(Mandatory = $true)][string]$EndorseWith
)

$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "_signing-key.ps1")

$signerFile = if (Test-Path -LiteralPath $EndorseWith) { $EndorseWith } else { Get-SigningKeyFile $EndorseWith }
if (-not $signerFile) { throw "Key $EndorseWith not found in $($script:SIGNING_KEY_DIR) (pass its key file)" }
$signerId = if (Test-Path -LiteralPath $EndorseWith) { Get-SigningKeyIdOfFile $EndorseWith } else { $EndorseWith }

$entry = [ordered]@{
    id          = $KeyId
    publicKey   = ($PublicKey -replace "[\s""']", '')
    revoked     = $false
    endorsedBy  = $signerId
    endorsement = New-KeyEndorsement (Read-SigningKeyXml $signerFile) $ModId $KeyId $PublicKey
}
Write-Host "Key entry to ADD to the keys of the key source of $ModId (keep the keys of before):" -ForegroundColor Cyan
Write-Output ($entry | ConvertTo-Json -Depth 5)
