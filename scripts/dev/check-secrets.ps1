<#
.SYNOPSIS
    Scan git for credentials with gitleaks - the same check as the "Secret scan" GitHub workflow.
.EXAMPLE
    ./scripts/dev/check-secrets.ps1            # every commit in history
    ./scripts/dev/check-secrets.ps1 -Staged    # only what is staged for the next commit
.NOTES
    Uses a gitleaks binary on PATH if there is one (winget install Gitleaks.Gitleaks), otherwise the pinned Docker
    image. Only git content is scanned, never untracked files such as .env. Secret values are redacted.
    A false positive: add `gitleaks:allow` as a comment on that line, or a rule to .gitleaks.toml.
#>
param([switch]$Staged)

$ErrorActionPreference = 'Continue'
$image = 'ghcr.io/gitleaks/gitleaks:v8.30.1'
$repo = (git rev-parse --show-toplevel).Trim()
$mode = if ($Staged) { @('git', '--pre-commit', '--staged') } else { @('git') }
$common = @('--redact', '--no-banner', '--exit-code', '1')

if (Get-Command gitleaks -ErrorAction SilentlyContinue) {
    & gitleaks @mode $repo @common
}
elseif (Get-Command docker -ErrorAction SilentlyContinue) {
    & { docker info *> $null }
    if ($LASTEXITCODE -ne 0) {
        Write-Warning 'Secret scan skipped: Docker is not running and gitleaks is not installed. CI still checks every push.'
        exit 0
    }
    & docker run --rm -v "${repo}:/repo" -w /repo $image @mode /repo @common
}
else {
    Write-Warning 'Secret scan skipped: install gitleaks (winget install Gitleaks.Gitleaks) or Docker. CI still checks every push.'
    exit 0
}

if ($LASTEXITCODE -eq 1) {
    Write-Host ''
    Write-Host 'Credentials found (values redacted above). Remove them from the change; if one was ever pushed, rotate it at its provider.' -ForegroundColor Red
}
exit $LASTEXITCODE
