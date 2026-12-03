# Restores a MongoDB backup from .local/backups/mongodb (NFR-008, docs/backups.md). Replaces the collections it restores.
#   ./scripts/dev/restore-mongo.ps1                                                    # newest full archive, every database
#   ./scripts/dev/restore-mongo.ps1 -Database supporthub_bags                          # one tenant, in place
#   ./scripts/dev/restore-mongo.ps1 -Database supporthub_bags,supporthub_perfume       # several tenants, in place
#   ./scripts/dev/restore-mongo.ps1 -Database supporthub_bags,supporthub_perfume -ToDatabase scratch_bags,scratch_perfume
#                                                                                      # copies; paired by position
#   -Archive <file name> uses that archive for every database; without it, each tenant gets the newest archive that
#   holds it (its own per-tenant backup or a full one, whichever is newer).
param([string]$Archive, [string[]]$Database, [string[]]$ToDatabase)
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..\..')

$backupDir = '.local/backups/mongodb'
$Database = @($Database | Where-Object { $_ })
$ToDatabase = @($ToDatabase | Where-Object { $_ })
foreach ($name in $Database + $ToDatabase) {
    if ($name -notmatch '^[A-Za-z0-9_-]+$') { throw "Invalid database name '$name'." }
}
if (($Database | Select-Object -Unique).Count -ne $Database.Count) { throw 'A database is listed twice in -Database.' }
if ($ToDatabase.Count -gt 0 -and $ToDatabase.Count -ne $Database.Count) {
    throw "-ToDatabase needs one name per -Database entry ($($Database.Count)), paired by position."
}
if ($Archive -and -not (Test-Path (Join-Path $backupDir $Archive))) { throw "Archive '$Archive' not found in $backupDir." }

$archives = @(Get-ChildItem $backupDir -Filter 'supporthub-*.archive.gz' -ErrorAction SilentlyContinue)
$fullArchives = @($archives | Where-Object { $_.Name -match '^supporthub-\d{4}-\d{2}-\d{2}_\d{6}\.archive\.gz$' })

function Find-NewestArchive([string]$db) {
    $candidates = @($fullArchives) + @($archives | Where-Object { $_.Name -like "supporthub-$db-*.archive.gz" })
    $newest = $candidates | Sort-Object LastWriteTime | Select-Object -Last 1
    if (-not $newest) { throw "No archive in $backupDir holds '$db'." }
    $newest.Name
}

# One mongorestore run per database: tenants may come from different archives.
$runs = @()
if ($Database.Count -eq 0) {
    if (-not $Archive) {
        $Archive = ($fullArchives | Sort-Object LastWriteTime | Select-Object -Last 1).Name
        if (-not $Archive) { throw "No full archive in $backupDir." }
    }
    # Everything except admin (restoring its users logs this restore out) and mongot's own __mdb_internal_search.
    $runs += , @{ Label = 'all databases'; Archive = $Archive
        Options = @('--drop', '--nsExclude', 'admin.*', '--nsExclude', '__mdb_internal_search.*') }
}
else {
    for ($i = 0; $i -lt $Database.Count; $i++) {
        $db = $Database[$i]
        $source = if ($Archive) { $Archive } else { Find-NewestArchive $db }
        $options = @('--drop', '--nsInclude', "$db.*")
        $label = $db
        if ($ToDatabase.Count -gt 0) {
            $options += @('--nsFrom', "$db.*", '--nsTo', "$($ToDatabase[$i]).*")
            $label = "$db -> $($ToDatabase[$i])"
        }
        $runs += , @{ Label = $label; Archive = $source; Options = $options }
    }
}

foreach ($run in $runs) { Write-Host "Restore $($run.Label) from $($run.Archive)" }

# In place: stop the API during the restore; on start it recreates the search indexes.
$inPlace = $ToDatabase.Count -eq 0
$failed = @()
try {
    if ($inPlace) { & { $ErrorActionPreference = 'Continue'; docker compose stop api knowledge-sync-cron } }
    foreach ($run in $runs) {
        # docker writes progress to stderr, which PowerShell 5.1 would turn into an error under 'Stop'.
        & { $ErrorActionPreference = 'Continue'; docker compose run --rm --no-deps -T mongo-backup restore.sh $run.Archive @($run.Options) }
        if ($LASTEXITCODE -ne 0) { $failed += $run.Label }
    }
}
finally {
    if ($inPlace) { & { $ErrorActionPreference = 'Continue'; docker compose start api knowledge-sync-cron } }
}
if ($failed.Count -gt 0) { throw "MongoDB restore failed for: $($failed -join ', '); see the output above." }
