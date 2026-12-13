<#
.SYNOPSIS
  Makes the RSA-2048 key pair that signs the releases of a mod (ModSignatureHelper, docs/guide/10-Signing.md).

.DESCRIPTION
  The private key (XML of RSA.ToXmlString) is written to -Out, outside any git repository: it never goes into a
  repository, a Workshop item or a zip. Keep a backup of it (a password manager, an offline disk): a lost key is replaced
  by a new one (a new "id" in the key source), never recovered. For the CI, store its content in a secret
  (MOD_SIGNING_KEY) and the id in MOD_SIGNING_KEY_ID.
  Prints the public key (base64url of the modulus, exponent 65537) and a key source JSON to publish over HTTPS at the
  SIGNATURE_KEY_URL of the mod.

.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File scripts/release/new-signing-key.ps1 -KeyId 2026-12 -ModId rLvJjS -WorkshopIds 3844723387
#>
param(
    [string]$KeyId = (Get-Date -Format "yyyy-MM"),
    [string]$Out,
    [string]$ModId = "<mod id>",
    [string[]]$WorkshopIds = @(),
    [switch]$Force
)

$ErrorActionPreference = "Stop"

function ConvertTo-Base64Url([byte[]]$Bytes) {
    return [Convert]::ToBase64String($Bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_')
}

if (-not $Out) { $Out = Join-Path $env:USERPROFILE (Join-Path ".modsign" "$KeyId.xml") }
$Out = [System.IO.Path]::GetFullPath($Out)
$dir = Split-Path -Parent $Out
if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }

# never inside a git working tree (a commit would publish the private key)
$inRepo = $false
try { $top = (& git -C $dir rev-parse --show-toplevel 2>$null); if ($LASTEXITCODE -eq 0 -and $top) { $inRepo = $true } } catch { }
if ($inRepo -and -not $Force) { throw "$dir is inside the git repository $top : choose -Out outside any repository (or -Force)" }
if ((Test-Path -LiteralPath $Out) -and -not $Force) { throw "$Out exists: choose another -KeyId / -Out (or -Force to replace it)" }

$rsa = New-Object System.Security.Cryptography.RSACng 2048
try {
    $xml = $rsa.ToXmlString($true)
    [System.IO.File]::WriteAllText($Out, $xml, (New-Object System.Text.UTF8Encoding $false))
    $p = $rsa.ExportParameters($false)
    $pub = ConvertTo-Base64Url $p.Modulus
} finally { $rsa.Dispose() }

# only the current Windows user may read the private key
try {
    & icacls $Out /inheritance:r /grant:r "$($env:USERNAME):(R,W)" | Out-Null
} catch { Write-Warning "Permissions of $Out not restricted: $($_.Exception.Message)" }

$source = [ordered]@{
    modId           = $ModId
    workshopIds     = @($WorkshopIds)
    keys            = @([ordered]@{ id = $KeyId; publicKey = $pub; revoked = $false })
    revokedVersions = @()
}

Write-Host "Private key: $Out (keep a backup; never commit it)" -ForegroundColor Green
Write-Host "Key id:      $KeyId"
Write-Host "Public key:  $pub"
Write-Host ""
Write-Host "Key source to publish at SIGNATURE_KEY_URL (HTTPS); add the key to the existing list when the mod has one:" -ForegroundColor Cyan
Write-Output ($source | ConvertTo-Json -Depth 5)
Write-Host ""
Write-Host "Anchor for the SIGNATURE_TRUSTS of another mod that trusts this one (add ',steam:<SteamID64>' for the publisher):" -ForegroundColor Cyan
Write-Output "$ModId=key:$pub"
