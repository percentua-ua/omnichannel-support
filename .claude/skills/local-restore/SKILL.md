---
name: local-restore
description: Restore the local SupportHub MongoDB (Docker Compose stack) from a mongo-backup archive - one tenant as a scratch copy, one tenant in place, or everything - and check it by comparing document counts. Use when asked to restore, roll back, recover deleted data, or inspect an old copy of a tenant database. For making backups, use the local-backup skill.
---

# Local MongoDB restore

From the repo root, in PowerShell. Script: `scripts/dev/restore-mongo.ps1`; reference: `docs/backups.md` (NFR-008).

## IMPORTANT: ask before every restore

Never run `restore-mongo.ps1` until the user has answered, in chat, all of these, even when the request sounds clear:

1. **Scope**: all tenants (full restore) or only specific tenant(s)? List the tenants (below) and let the user pick.
2. **Target**: replace the live data in place, or restore into a separate copy (`-ToDatabase`) to look at first?
3. **Archive**: which file from `.local/backups/mongodb` (show the newest few with dates)?

Then repeat the exact command and what it will overwrite, and wait for a clear yes. A yes for one tenant does not
cover others or a later restore.

## Tenants

Each tenant has its own database, set in `Tenants:<id>:Mongo:Database` in
`src/backend/SupportHub.Api/appsettings.yaml`. Read that section for the current list (`.env` can add or override
tenants as `Tenants__<id>__…`; ask the user if unsure). At the time of writing:

| Tenant id | Shop | Database |
|---|---|---|
| `perfume` | Aroma Lane | `supporthub_perfume` |
| `bags` | Mira Bags | `supporthub_bags` |

A full restore also restores `supporthub_system` (shared, not per tenant).

| Goal | Command |
|---|---|
| Pick an archive | `Get-ChildItem .local/backups/mongodb` (default is the newest) |
| Copy tenants next to the live data (safe) | `./scripts/dev/restore-mongo.ps1 -Database supporthub_bags,supporthub_perfume -ToDatabase scratch_bags,scratch_perfume` (paired by position) |
| Replace one or more tenants' data | `./scripts/dev/restore-mongo.ps1 -Database supporthub_bags,supporthub_perfume` |
| Replace everything | `./scripts/dev/restore-mongo.ps1 -Archive <file name>` |

Without `-Archive`, each tenant comes from the newest archive that holds it: its own per-tenant backup
(`supporthub-<db>-<date>.archive.gz`) or a full one, whichever is newer; a full restore uses the newest full archive.
`-Archive` forces one file for every tenant listed. The script prints `Restore <db> from <archive>` per tenant; show
that plan to the user when asking for the go-ahead.

## Rules

- The script does not ask: an in-place restore replaces live data at once (`mongorestore --drop`). Before one, ask the
  user (name the archive and database) and run `./scripts/dev/backup-mongo.ps1` first. Prefer a `-ToDatabase` copy when
  the user only wants to look at or recover some data.
- In place, the script stops `api` and `knowledge-sync-cron` and starts them again; the API recreates search indexes.
- A full restore skips `admin` (restoring its users logs the restore out mid-way) and `__mdb_internal_search`.
- Report counts, not contents; never print credentials or read `.env`. Drop scratch copies when done.

## Check a copy (Bash tool; PowerShell 5.1 mangles the nested quotes)

```bash
docker compose exec -T mongodb bash -s <<'EOF'
mongosh --quiet -u "$MONGODB_INITDB_ROOT_USERNAME" -p "$MONGODB_INITDB_ROOT_PASSWORD" --authenticationDatabase admin --eval '
const s=db.getSiblingDB("supporthub_bags"), d=db.getSiblingDB("scratch_bags"); let diff=0;
s.getCollectionNames().forEach(c=>{ if (s[c].countDocuments()!==d[c].countDocuments()) { diff++; print("DIFF", c); } });
print(diff+" differences"); d.dropDatabase();'
EOF
```

Live data changed since the backup (new messages, jobs) can legitimately differ.
