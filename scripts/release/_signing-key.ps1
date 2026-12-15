# Signing keys of the mods (docs/guide/10-Signing.md), dot-sourced by new-signing-key.ps1, protect-signing-key.ps1,
# sign-mod.ps1, set-signing-secrets.ps1 and scripts/project/_workshop.ps1.
#
# A private key lives in %USERPROFILE%\.modsign\<key id>.dpapi: the XML of RSA.ToXmlString encrypted with DPAPI for the
# current Windows user (another user, another machine, a copy of the file cannot read it). A key of before 2.4.13 is the
# plain XML <key id>.xml: still read, protect-signing-key.ps1 encrypts it. DPAPI ties the key to this Windows user: keep a
# backup (protect-signing-key.ps1 -Export) on an offline disk or in a password manager.

# %USERPROFILE% on Windows, $HOME elsewhere (sign-mod.ps1 on the Linux runner of a CI, which reads MOD_SIGNING_KEY)
$script:SIGNING_KEY_DIR = Join-Path $(if ($env:USERPROFILE) { $env:USERPROFILE } else { $HOME }) '.modsign'
$script:SIGNING_KEY_ENTROPY = [System.Text.Encoding]::UTF8.GetBytes('ModLib.SigningKey.v1')

function ConvertTo-SigningBase64Url([byte[]]$Bytes) {
    return [Convert]::ToBase64String($Bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_')
}

# The key file of a key id on this machine: <id>.dpapi, else <id>.xml; $null when neither exists.
function Get-SigningKeyFile([string]$KeyId) {
    foreach ($ext in @('.dpapi', '.xml')) {
        $f = Join-Path $script:SIGNING_KEY_DIR "$KeyId$ext"
        if (Test-Path -LiteralPath $f) { return $f }
    }
    return $null
}

# The key id of a key file (its name without .dpapi / .xml).
function Get-SigningKeyIdOfFile([string]$Path) {
    return [System.IO.Path]::GetFileNameWithoutExtension($Path)
}

function Initialize-Dpapi {
    if (-not ('System.Security.Cryptography.ProtectedData' -as [type])) { Add-Type -AssemblyName System.Security }
}

# The XML of a private key file: .dpapi decrypted for the current Windows user, else the text of the file.
function Read-SigningKeyXml([string]$Path) {
    $full = (Resolve-Path -LiteralPath $Path).Path
    $bytes = [System.IO.File]::ReadAllBytes($full)
    if ($full.EndsWith('.dpapi', [System.StringComparison]::OrdinalIgnoreCase)) {
        Initialize-Dpapi
        try {
            $bytes = [System.Security.Cryptography.ProtectedData]::Unprotect($bytes, $script:SIGNING_KEY_ENTROPY, [System.Security.Cryptography.DataProtectionScope]::CurrentUser)
        }
        catch { throw "$full cannot be decrypted by the Windows user $($env:USERNAME) (made by another user or machine?): $($_.Exception.Message)" }
    }
    return [System.Text.Encoding]::UTF8.GetString($bytes).Trim([char]0xFEFF, ' ', "`r", "`n", "`t")
}

# Writes the XML of a private key encrypted (DPAPI, current Windows user) to a .dpapi file, readable by this user only.
function Write-ProtectedSigningKey([string]$Xml, [string]$Path) {
    Initialize-Dpapi
    $plain = (New-Object System.Text.UTF8Encoding $false).GetBytes($Xml)
    $data = [System.Security.Cryptography.ProtectedData]::Protect($plain, $script:SIGNING_KEY_ENTROPY, [System.Security.Cryptography.DataProtectionScope]::CurrentUser)
    [System.IO.File]::WriteAllBytes($Path, $data)
    Set-SigningKeyAcl $Path
    if ((Read-SigningKeyXml $Path) -ne $Xml.Trim([char]0xFEFF, ' ', "`r", "`n", "`t")) { throw "$Path does not read back the key" }
}

# Only the current Windows user may read and write a key file.
function Set-SigningKeyAcl([string]$Path) {
    try { & icacls $Path /inheritance:r /grant:r "$($env:USERNAME):(R,W)" | Out-Null }
    catch { Write-Warning "Permissions of $Path not restricted: $($_.Exception.Message)" }
}

# A folder is inside a git working tree (a commit would publish a private key).
function Test-InGitRepository([string]$Dir) {
    try {
        $top = (& git -C $Dir rev-parse --show-toplevel 2>$null)
        return ($LASTEXITCODE -eq 0 -and $top)
    }
    catch { return $false }
}

# The bytes a key endorses a new key with: as ModSignatureHelper.EndorsementBytes (mod id in lower case, key id, public key).
function Get-EndorsementBytes([string]$ModId, [string]$KeyId, [string]$PublicKey) {
    # the public key without white space and quotes (LicenseHelper.CleanKey)
    $clean = $PublicKey -replace "[\s""']", ''
    $text = "modlib-key-endorsement/v1`n$($ModId.ToLowerInvariant())`n$KeyId`n$clean"
    return (New-Object System.Text.UTF8Encoding $false).GetBytes($text)
}

# The endorsement (base64url RSASSA-PKCS1-v1_5 SHA-256) of a new key by the private key of before (its XML).
function New-KeyEndorsement([string]$SignerXml, [string]$ModId, [string]$KeyId, [string]$PublicKey) {
    $rsa = [System.Security.Cryptography.RSA]::Create()
    try {
        $rsa.FromXmlString($SignerXml)
        $bytes = Get-EndorsementBytes $ModId $KeyId $PublicKey
        $sig = $rsa.SignData($bytes, [System.Security.Cryptography.HashAlgorithmName]::SHA256, [System.Security.Cryptography.RSASignaturePadding]::Pkcs1)
        if (-not $rsa.VerifyData($bytes, $sig, [System.Security.Cryptography.HashAlgorithmName]::SHA256, [System.Security.Cryptography.RSASignaturePadding]::Pkcs1)) {
            throw "The endorsement does not verify"
        }
        return ConvertTo-SigningBase64Url $sig
    }
    finally { $rsa.Dispose() }
}
