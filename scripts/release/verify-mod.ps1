<#
.SYNOPSIS
  Checks a signed mod folder as the game does (ModSignatureHelper, docs/guide/10-Signing.md): the SHA-256 of its files
  against ModSignature.json, no unlisted file of code, and ModSignature.sig against a key source.

.DESCRIPTION
  -KeySource: the key source JSON (a file, or an https URL: the one of SIGNATURE_KEY_URL). Without it, only the files
  are checked against the manifest (not who signed it). Exit code 0: valid; 1: a problem (listed).
  Use it after sign-mod.ps1, on the Workshop folder after an upload, or on a copy found elsewhere.

.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File scripts/release/verify-mod.ps1 -ModFolder 3385996759/debug/Mod_flQrxq -KeySource https://example.org/keys/flQrxq.json
#>
param(
    [Parameter(Mandatory = $true)][string]$ModFolder,
    [string]$KeySource
)

$ErrorActionPreference = "Stop"

function ConvertFrom-Base64Url([string]$s) {
    $s = $s.Trim().Replace('-', '+').Replace('_', '/')
    switch ($s.Length % 4) { 2 { $s += "==" } 3 { $s += "=" } }
    return [Convert]::FromBase64String($s)
}

function Get-Sha256Hex([string]$Path) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    $f = [System.IO.File]::OpenRead($Path)
    try { return (($sha.ComputeHash($f) | ForEach-Object { $_.ToString("x2") }) -join "") }
    finally { $f.Dispose(); $sha.Dispose() }
}

$ModFolder = (Resolve-Path -LiteralPath $ModFolder).Path.TrimEnd('\', '/')
$mf = Join-Path $ModFolder "ModSignature.json"
$sf = Join-Path $ModFolder "ModSignature.sig"
if (-not (Test-Path -LiteralPath $mf)) { Write-Host "Not signed: no ModSignature.json in $ModFolder" -ForegroundColor Red; exit 1 }
$bytes = [System.IO.File]::ReadAllBytes($mf)
$manifest = [System.Text.Encoding]::UTF8.GetString($bytes) | ConvertFrom-Json
$problems = New-Object System.Collections.Generic.List[string]

# files
$listed = @{}
foreach ($prop in $manifest.files.PSObject.Properties) {
    $rel = $prop.Name.Replace('\', '/')
    if ($rel.StartsWith("/") -or $rel.Contains(":") -or ($rel.Split('/') -contains "..")) { $problems.Add("bad path $rel"); continue }
    $listed[$rel.ToLowerInvariant()] = $true
    $path = Join-Path $ModFolder $rel
    if (-not (Test-Path -LiteralPath $path)) { $problems.Add("missing $rel"); continue }
    if ((Get-Sha256Hex $path) -ne $prop.Value.ToLowerInvariant()) { $problems.Add("changed $rel") }
}
$root = $ModFolder + [System.IO.Path]::DirectorySeparatorChar
foreach ($f in Get-ChildItem -LiteralPath $ModFolder -Recurse -File -Force) {
    $rel = $f.FullName.Substring($root.Length).Replace('\', '/')
    if ($listed.ContainsKey($rel.ToLowerInvariant()) -or $rel -eq "ModSignature.json" -or $rel -eq "ModSignature.sig" -or $rel.StartsWith("ModProject/")) { continue }
    if ($rel.StartsWith("ModCode/") -or $rel.EndsWith(".dll")) { $problems.Add("added $rel") }
}

# signature
if ($KeySource) {
    if ($KeySource -match '^https?://') {
        [System.Net.ServicePointManager]::SecurityProtocol = [System.Net.ServicePointManager]::SecurityProtocol -bor [System.Net.SecurityProtocolType]::Tls12
        $sourceText = (Invoke-WebRequest -Uri $KeySource -UseBasicParsing -MaximumRedirection 0).Content
    } else { $sourceText = Get-Content -LiteralPath $KeySource -Raw }
    $source = $sourceText | ConvertFrom-Json
    if ($source.modId -ne $manifest.modId) { $problems.Add("key source of $($source.modId), manifest of $($manifest.modId)") }
    $key = @($source.keys | Where-Object { $_.id -ceq $manifest.keyId })[0]
    if (-not $key) { $problems.Add("key $($manifest.keyId) not in the key source") }
    elseif (-not (Test-Path -LiteralPath $sf)) { $problems.Add("no ModSignature.sig") }
    else {
        $rsa = [System.Security.Cryptography.RSA]::Create()
        try {
            $p = New-Object System.Security.Cryptography.RSAParameters
            $p.Modulus = ConvertFrom-Base64Url $key.publicKey
            $p.Exponent = [byte[]](1, 0, 1)
            $rsa.ImportParameters($p)
            $sig = ConvertFrom-Base64Url (Get-Content -LiteralPath $sf -Raw)
            if (-not $rsa.VerifyData($bytes, $sig, [System.Security.Cryptography.HashAlgorithmName]::SHA256, [System.Security.Cryptography.RSASignaturePadding]::Pkcs1)) {
                $problems.Add("bad signature (not key $($manifest.keyId))")
            }
        } finally { $rsa.Dispose() }
        if ($key.revoked) { $problems.Add("key $($manifest.keyId) revoked") }
        if (@($source.revokedVersions) -contains $manifest.version) { $problems.Add("version $($manifest.version) revoked") }
    }
} else { Write-Host "No -KeySource: the files are checked, not who signed them" -ForegroundColor Yellow }

if ($problems.Count -eq 0) {
    Write-Host "Valid: $($manifest.modId) $($manifest.version), key $($manifest.keyId), $(@($manifest.files.PSObject.Properties).Count) files" -ForegroundColor Green
    exit 0
}
Write-Host "Problems of $($manifest.modId) $($manifest.version):" -ForegroundColor Red
$problems | ForEach-Object { Write-Host "  $_" }
exit 1
