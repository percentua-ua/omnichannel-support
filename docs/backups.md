# MongoDB backups (local / dev Compose stack)

The `mongo-backup` service in `docker-compose.yml` backs up the whole MongoDB instance once a day (NFR-008), the same
way `knowledge-sync-cron` schedules the knowledge sync: a small Alpine image ([`docker/mongo-backup`](../docker/mongo-backup))
whose cron runs `backup.sh`, which runs `mongodump`.

## What, when, where

| | |
| --- | --- |
| What | `mongodump --gzip --archive` of the whole instance: every tenant database (`supporthub_<tenant>`), `supporthub_system`, the search index catalog and `admin`. New tenants are included automatically. |
| When | Cron expression `MONGO_BACKUP_CRON` (default `30 2 * * *`: 02:30, before the 03:00 knowledge sync) in `MONGO_BACKUP_TZ` (default `UTC`). |
| Where | `.local/backups/mongodb` (git-ignored), one file per run: `supporthub-YYYY-MM-DD_HHMMSS.archive.gz`. |
| Retention | None for now: every archive is kept until you delete it (about 1-2 MB a day with the sample data). |
| Credentials | The API's own connection string (`Mongo__ConnectionString`, a YAML anchor in `docker-compose.yml`), passed in as `MONGO_URI`. |

Set `MONGO_BACKUP_CRON` / `MONGO_BACKUP_TZ` in `.env` (see `.env.example`), then `docker compose up -d --build mongo-backup`.
Each run is logged: `docker compose logs mongo-backup`.

The archives hold real customer conversations: keep them on this machine and don't commit or share them.

## Back up now

```powershell
./scripts/dev/backup-mongo.ps1
```

Same backup as the daily run. Needs the `mongodb` container running.

## Restore

```powershell
Get-ChildItem .local/backups/mongodb                       # archives
./scripts/dev/restore-mongo.ps1 -Database supporthub_bags -ToDatabase scratch_bags   # copy one tenant next to the live data
./scripts/dev/restore-mongo.ps1 -Database supporthub_bags  # replace one tenant's data
./scripts/dev/restore-mongo.ps1                            # replace everything from the newest archive
```

- `-Archive <file name>` picks an archive; the default is the newest. There is no confirmation: in-place restores
  replace live data at once, so back up first if you may want the current state back.
- Collections in the archive are dropped and recreated (`--drop`); collections that are not in it are left alone.
- A restore into live databases stops `api` and `knowledge-sync-cron` and starts them again afterwards. A `-ToDatabase`
  copy leaves everything running; drop it when you are done.
- A full restore leaves out `admin` and `__mdb_internal_search`:
  - Restoring `admin` replaces the root user the restore is logged in with, and the rest of the restore then fails.
    The image creates that user from `MONGODB_INITDB_ROOT_*` anyway.
  - `__mdb_internal_search` is mongot's own state. Search indexes (vector and text on `knowledge_chunks`) are not
    restored. The API creates them again when it starts (`MongoIndexInitializer`), and mongot rebuilds them from the
    restored chunks.
- No `--oplog`: `mongorestore --oplogReplay` refuses `--nsExclude`, so `admin` would have to be restored too (see above).
  Each collection is consistent on its own, but writes made while the dump runs (a few seconds) can be in some
  collections and not others.

## Limits

- Old archives are not deleted automatically; remove them from `.local/backups/mongodb` by hand.
- The archives are on the same disk as the database. Copy them somewhere else if you need them to survive the machine.
- A run missed while Docker is stopped is not made up later; back up by hand if needed.
- The tools come from Alpine's `mongodb-tools` package (100.9), checked against the stack's mongod 9.0.
- This covers the local / dev Compose stack. For production, see [Deployment](deployment.md#deployment).
