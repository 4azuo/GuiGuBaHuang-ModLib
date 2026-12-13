<#
.SYNOPSIS
  Puts the private signing key of a mod into the GitHub secrets of its repository (MOD_SIGNING_KEY, MOD_SIGNING_KEY_ID),
  read by package-release.ps1 -Sign in the release CI (docs/guide/10-Signing.md). Shared by the repositories using ModLib.

.DESCRIPTION
  Key: -KeyFile (XML made by new-signing-key.ps1), else %USERPROFILE%\.modsign\<KeyId>.xml. Key id: -KeyId, else the
  name of the key file. The key is sent to GitHub with the gh CLI (gh auth login first) as base64, through the standard
  input of gh: it is never on a command line, in a file of the repository or in the output. The public key and the
  SIGNATURE_TRUSTS anchor of the mod are printed (they are public).
  Repository: -Repo <owner>/<name>, else the GitHub remote "origin" of -RepoRoot (else the git repository of the current
  folder). Secrets MOD_SIGNING_KEY / MOD_SIGNING_KEY_ID; with -PerMod, MOD_SIGNING_KEY_<ModId> /
  MOD_SIGNING_KEY_ID_<ModId> (a repository releasing several mods with different keys). -ModId also prints the
  SIGNATURE_TRUSTS anchor of the mod. -WhatIf: checks and prints only.

.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File scripts/release/set-signing-secrets.ps1 -KeyId 2026-12-modlib
  powershell -NoProfile -ExecutionPolicy Bypass -File GuiGuBaHuang-ModLib/scripts/release/set-signing-secrets.ps1 -KeyFile $env:USERPROFILE\.modsign\2026-12-taoist.xml
#>
param(
    [string]$RepoRoot,
    [string]$Repo,
    [string]$KeyFile,
    [string]$KeyId,
    [string]$ModId,
    [switch]$PerMod,
    [switch]$WhatIf
)

$ErrorActionPreference = "Stop"

function ConvertTo-Base64Url([byte[]]$Bytes) {
    return [Convert]::ToBase64String($Bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_')
}

# gh CLI, signed in
if (-not (Get-Command gh -ErrorAction SilentlyContinue)) { throw "gh (GitHub CLI) not found: install it, then gh auth login" }
& gh auth status *> $null
if ($LASTEXITCODE -ne 0) { throw "gh is not signed in: run gh auth login" }

# repository: -Repo, else the GitHub remote origin
if (-not $Repo) {
    if (-not $RepoRoot) {
        try { $RepoRoot = (& git rev-parse --show-toplevel 2>$null) } catch { $RepoRoot = $null }
        if (-not $RepoRoot) { throw "Not in a git repository: pass -Repo <owner>/<name> or -RepoRoot" }
    }
    $url = (& git -C $RepoRoot remote get-url origin 2>$null)
    $m = [regex]::Match("$url", 'github\.com[:/]([^/]+)/([^/]+?)(\.git)?/?$')
    if (-not $m.Success) { throw "The remote origin of $RepoRoot ($url) is not a GitHub repository: pass -Repo <owner>/<name>" }
    $Repo = "$($m.Groups[1].Value)/$($m.Groups[2].Value)"
}

# key: -KeyFile, else %USERPROFILE%\.modsign\<KeyId>.xml
if (-not $KeyFile) {
    if (-not $KeyId) { throw "Pass -KeyFile or -KeyId (the key of %USERPROFILE%\.modsign\<KeyId>.xml)" }
    $KeyFile = Join-Path (Join-Path $env:USERPROFILE ".modsign") "$KeyId.xml"
}
if (-not (Test-Path -LiteralPath $KeyFile)) { throw "$KeyFile not found (new-signing-key.ps1 makes it)" }
if (-not $KeyId) { $KeyId = [System.IO.Path]::GetFileNameWithoutExtension($KeyFile) }
$bytes = [System.IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $KeyFile).Path)
$xml = [System.Text.Encoding]::UTF8.GetString($bytes).Trim([char]0xFEFF, ' ', "`r", "`n", "`t")

# a private RSA key of the right kind (as sign-mod.ps1 needs it)
$rsa = [System.Security.Cryptography.RSA]::Create()
try {
    $rsa.FromXmlString($xml)
    $p = $rsa.ExportParameters($true)
    if (-not $p.D) { throw "$KeyFile holds no private key" }
    if ($p.Modulus.Length -lt 256) { throw "The key is not RSA-2048 or larger" }
    if ((ConvertTo-Base64Url $p.Exponent) -ne "AQAB") { throw "The exponent of the key is not 65537" }
    $pub = ConvertTo-Base64Url $p.Modulus
} finally { $rsa.Dispose() }

if ($PerMod -and -not $ModId) { throw "-PerMod needs -ModId" }
$suffix = if ($PerMod) { "_$ModId" } else { "" }
$keyName = "MOD_SIGNING_KEY$suffix"
$idName = "MOD_SIGNING_KEY_ID$suffix"

Write-Host "Repository: $Repo"
Write-Host "Key:        $KeyFile (id $KeyId)"
Write-Host "Secrets:    $keyName, $idName"
if ($WhatIf) { Write-Host "WhatIf: nothing sent" -ForegroundColor Yellow }
else {
    # the key through the standard input of gh (never on a command line)
    [Convert]::ToBase64String($bytes) | & gh secret set $keyName --repo $Repo
    if ($LASTEXITCODE -ne 0) { throw "gh secret set $keyName failed" }
    & gh secret set $idName --repo $Repo --body $KeyId
    if ($LASTEXITCODE -ne 0) { throw "gh secret set $idName failed" }
    Write-Host "Secrets set on $Repo" -ForegroundColor Green
}
Write-Host ""
Write-Host "Public key (key source, keys[].publicKey with id $KeyId):" -ForegroundColor Cyan
Write-Output $pub
if ($ModId) {
    Write-Host "Anchor for the SIGNATURE_TRUSTS of a mod that trusts this one:" -ForegroundColor Cyan
    Write-Output "$ModId=key:$pub"
}
