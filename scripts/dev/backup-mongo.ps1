# Runs one MongoDB backup now - the same backup the mongo-backup service makes every day (NFR-008, docs/backups.md).
# The archive lands in .local/backups/mongodb.
# Needs the mongodb container running (docker compose up -d mongodb).
#   ./scripts/dev/backup-mongo.ps1                                                  # whole instance: every tenant + supporthub_system
#   ./scripts/dev/backup-mongo.ps1 -Database supporthub_bags                        # one tenant database
#   ./scripts/dev/backup-mongo.ps1 -Database supporthub_bags,supporthub_perfume     # several: one archive per database
param([string[]]$Database)
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..\..')

$Database = @($Database | Where-Object { $_ } | Select-Object -Unique)
foreach ($db in $Database) {
    if ($db -notmatch '^[A-Za-z0-9_-]+$') { throw "Invalid database name '$db'." }
}

# docker writes progress to stderr, which PowerShell 5.1 would turn into an error under 'Stop'.
if ($Database.Count -eq 0) {
    & { $ErrorActionPreference = 'Continue'; docker compose run --rm --no-deps -T mongo-backup backup.sh }
    if ($LASTEXITCODE -ne 0) { throw "MongoDB backup failed (exit code $LASTEXITCODE); see the output above." }
    return
}

$failed = @()
foreach ($db in $Database) {
    & { $ErrorActionPreference = 'Continue'; docker compose run --rm --no-deps -T -e "BACKUP_DB=$db" mongo-backup backup.sh }
    if ($LASTEXITCODE -ne 0) { $failed += $db }
}
if ($failed.Count -gt 0) { throw "MongoDB backup failed for: $($failed -join ', '); see the output above." }
