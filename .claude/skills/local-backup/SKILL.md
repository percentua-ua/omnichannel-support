---
name: local-backup
description: Back up the local SupportHub MongoDB (Docker Compose stack) - run a backup now, list archives, check that the nightly mongo-backup cron ran, or change when it runs. Use when asked to back up / snapshot / dump the database or about the daily backup. For restoring, use the local-restore skill.
---

# Local MongoDB backup

From the repo root, in PowerShell. Needs the `mongodb` container running. Reference: `docs/backups.md` (NFR-008).

## IMPORTANT: ask the scope first

Before running a backup, ask the user: **all databases** (whole instance: every tenant, `supporthub_system`,
`admin`) or **only specific tenant(s)**? List the tenants so they can pick. Each tenant's database is
`Tenants:<id>:Mongo:Database` in `src/backend/SupportHub.Api/appsettings.json` (`.env` may add more as
`Tenants__<id>__…`). At the time of writing:

| Tenant id | Shop | Database |
|---|---|---|
| `perfume` | Aroma Lane | `supporthub_perfume` |
| `bags` | Mira Bags | `supporthub_bags` |

Run the backup only after the user answers. The nightly cron always backs up everything.

| Goal | Command |
|---|---|
| Back up everything now | `./scripts/dev/backup-mongo.ps1` |
| Back up specific tenants | `./scripts/dev/backup-mongo.ps1 -Database supporthub_bags,supporthub_perfume` (one or more; one file per database, `supporthub-<db>-<date>.archive.gz`) |
| List archives | `Get-ChildItem .local/backups/mongodb` |
| Did the nightly backup run? | `docker compose logs --tail 20 mongo-backup` |
| Change the schedule | set `MONGO_BACKUP_CRON` (default `30 2 * * *`) / `MONGO_BACKUP_TZ` in `.env`, then `docker compose up -d --build mongo-backup` |

## How it works

`mongo-backup` (`docker/mongo-backup`) is an Alpine image like `knowledge-sync-cron`: crond runs `backup.sh`, which runs
`mongodump --gzip` of the whole instance (every tenant database, `supporthub_system`, `admin`) into
`.local/backups/mongodb/supporthub-YYYY-MM-DD_HHMMSS.archive.gz`. The connection string is the API's
(`MONGO_URI`, YAML anchor in `docker-compose.yml`).

## Rules

- No retention: archives are kept until deleted by hand. Delete only when the user asks.
- Archives hold real customer conversations: never copy them into the repo, tests, logs or chat.
- Never print the connection string or password, and never read `.env`.
