# 0013 — Uploaded knowledge files in MongoDB; knowledge sync once a day

- Status: accepted
- Date: 2026-12

## Context

Knowledge came only from a Markdown folder on the server or from Confluence, and was re-synced every 15 minutes.
Operators had no way to add a document themselves. The sample folder is mounted read-only in Docker, and several API
instances may run, so writing uploads to disk would not work everywhere. Frequent syncs mostly find nothing to do:
documents change a few times a week, and an operator who changes something can start a sync.

## Decision

- Markdown files can be uploaded through `POST /api/knowledge/documents` and the admin UI. They are stored in a
  `knowledge_documents` collection and indexed by a new, always-enabled `uploads` knowledge source, next to the
  Markdown folder and Confluence. A file with an existing name replaces it.
- Every upload and delete queues an incremental sync, so the change is searchable within a minute.
- The daily sync is scheduled outside the API: a small `knowledge-sync-cron` container in docker-compose calls
  `POST /api/knowledge/sync` on a cron expression (`KNOWLEDGE_SYNC_CRON`, default `0 3 * * *`, time zone
  `KNOWLEDGE_SYNC_TZ`). The API keeps only a sync at startup, so a fresh database is filled without waiting for the
  night; `Knowledge:SyncInterval` and the in-app scheduler are removed. Manual sync stays.
- A sync is refused only when another one is already queued; a sync requested while one runs is queued behind it, so
  an upload during a running sync is not missed.
- Uploads are not protected yet, like the rest of the API until sign-in exists.

## Consequences

- The schedule lives with the infrastructure and needs no locks: one call queues one job, however many API
  instances run. Deployments without docker-compose need their own scheduler (a Kubernetes CronJob, a cloud
  scheduler) calling the same endpoint. A night when the API is down is skipped; the next start syncs.
- Operators manage part of the knowledge base without server access; no writable disk is needed.
- Confluence and Markdown folder edits show up the next night unless someone presses *Sync now*.
- With several API instances, a queued sync can start on one instance while another still runs. Both write the same
  chunk ids, so the result is correct, but embeddings are computed twice.
- Anyone who can reach the API can change what the AI answers; sign-in must cover the upload endpoints.
