<#
.SYNOPSIS
  Puts the private signing key of a mod into the GitHub secrets of its repository (MOD_SIGNING_KEY, MOD_SIGNING_KEY_ID),
  read by package-release.ps1 -Sign in the release CI (docs/guide/10-Signing.md). Shared by the repositories using ModLib.

.DESCRIPTION
  Key: -KeyFile (made by new-signing-key.ps1), else %USERPROFILE%\.modsign\<KeyId>.dpapi (or the plain <KeyId>.xml). Key id: -KeyId, else the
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
    # GitHub Environment of the secrets (release.yml: environment "release"): only a job of that environment reads them,
    # after the approval of its required reviewers. Made when missing, with the signed-in gh user as required reviewer and
    # the tags only.
    [string]$Environment,
    # with -Environment: delete the repository secrets of the same names (any job could read them)
    [switch]$RemoveRepoSecrets,
    [switch]$WhatIf
)

$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "_signing-key.ps1")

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

# key: -KeyFile, else %USERPROFILE%\.modsign\<KeyId>.dpapi (or the plain <KeyId>.xml)
if (-not $KeyFile) {
    if (-not $KeyId) { throw "Pass -KeyFile or -KeyId (the key of %USERPROFILE%\.modsign\<KeyId>.dpapi or .xml)" }
    $KeyFile = Get-SigningKeyFile $KeyId
    if (-not $KeyFile) { throw "Key $KeyId not found in $($script:SIGNING_KEY_DIR) (new-signing-key.ps1 makes it)" }
}
if (-not (Test-Path -LiteralPath $KeyFile)) { throw "$KeyFile not found (new-signing-key.ps1 makes it)" }
if (-not $KeyId) { $KeyId = Get-SigningKeyIdOfFile $KeyFile }
$xml = Read-SigningKeyXml $KeyFile
# the plain XML is what the CI needs (a .dpapi file is readable on this Windows user only)
$bytes = (New-Object System.Text.UTF8Encoding $false).GetBytes($xml)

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
Write-Host "Secrets:    $keyName, $idName$(if ($Environment) { " (environment $Environment)" })"
if ($RemoveRepoSecrets -and -not $Environment) { throw "-RemoveRepoSecrets needs -Environment (else the key would be removed)" }
if ($WhatIf) { Write-Host "WhatIf: nothing sent" -ForegroundColor Yellow }
else {
    $envArgs = @()
    if ($Environment) {
        # the environment: made when missing (required reviewer: the gh user; deployments from tags only)
        & gh api "repos/$Repo/environments/$Environment" *> $null
        if ($LASTEXITCODE -ne 0) {
            $userId = (& gh api user --jq .id)
            if ($LASTEXITCODE -ne 0 -or -not $userId) { throw "gh api user failed" }
            $body = @{
                reviewers                = @(@{ type = 'User'; id = [long]$userId })
                deployment_branch_policy = @{ protected_branches = $false; custom_branch_policies = $true }
            } | ConvertTo-Json -Depth 5
            $body | & gh api -X PUT "repos/$Repo/environments/$Environment" --input - | Out-Null
            if ($LASTEXITCODE -ne 0) { throw "environment $Environment not made on $Repo" }
            '{"name":"*","type":"tag"}' | & gh api -X POST "repos/$Repo/environments/$Environment/deployment-branch-policies" --input - | Out-Null
            if ($LASTEXITCODE -ne 0) { Write-Warning "Deployment policy (tags only) of $Environment not set: set it in Settings > Environments" }
            Write-Host "Environment $Environment made on $Repo (required reviewer: you; tags only)" -ForegroundColor Green
        }
        $envArgs = @('--env', $Environment)
    }
    # the key through the standard input of gh (never on a command line)
    [Convert]::ToBase64String($bytes) | & gh secret set $keyName --repo $Repo @envArgs
    if ($LASTEXITCODE -ne 0) { throw "gh secret set $keyName failed" }
    & gh secret set $idName --repo $Repo --body $KeyId @envArgs
    if ($LASTEXITCODE -ne 0) { throw "gh secret set $idName failed" }
    Write-Host "Secrets set on $Repo$(if ($Environment) { " (environment $Environment)" })" -ForegroundColor Green
    if ($RemoveRepoSecrets) {
        foreach ($n in @($keyName, $idName)) {
            & gh secret delete $n --repo $Repo *> $null
            if ($LASTEXITCODE -eq 0) { Write-Host "Repository secret $n deleted" -ForegroundColor Green }
        }
    }
}
Write-Host ""
Write-Host "Public key (key source, keys[].publicKey with id $KeyId):" -ForegroundColor Cyan
Write-Output $pub
if ($ModId) {
    Write-Host "Anchor for the SIGNATURE_TRUSTS of a mod that trusts this one:" -ForegroundColor Cyan
    Write-Output "$ModId=key:$pub"
}
