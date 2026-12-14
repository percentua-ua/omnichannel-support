# Deployment, security and privacy

Back to the [README](../README.md).

## Deployment

- **Database:** MongoDB 8.3+ replica set with `mongot` 1.70+ (`mongodb/mongodb-community-server` +
  `mongodb/mongodb-community-search`), or MongoDB Atlas. `mongodb-atlas-local` is for development and CI only.
- **App:** one container/process of `SupportHub.Api`; scale horizontally — locks and atomic claims prevent duplicate work.
- **Telegram:** use a public HTTPS URL; the webhook secret is always derived from the bot token (SHA-256), so there is nothing else to set.
- **Meta and Viber:** webhooks need a public HTTPS URL; subscribe the `messages` field in the Meta app and use a
  random `Meta:VerifyToken`.
- **Secrets:** environment variables or a secret store; nothing in config files.
- **Observability:** point `Serilog:WriteTo:Elasticsearch:Args:nodes` (plus `apiKey` or `username`/`password`) at the
  cluster and `Tracing:OtlpEndpoint` at Tempo (in production Tempo stores blocks in S3/Azure Blob/GCS). Turn on
  Elasticsearch security and Grafana login (the Compose file disables both for local use).
- **Docker image:** `src/backend/SupportHub.Api/Dockerfile` builds from the repo root (`docker compose build api`) with the
  SDK version from `global.json`; it includes the admin UI and skips analyzers (CI enforces them).
- **Backups:** regular MongoDB backups off the database host (the Compose `mongo-backup` service, [backups.md](backups.md),
  only covers a single local machine); knowledge chunks can always be rebuilt with a full re-index
  (`POST /api/t/{tenantId}/knowledge/sync { "full": true }`).

## Security and privacy

- Personal data (emails, phone numbers, card numbers, IBANs) is masked before text is sent to Claude.
- Webhook secrets are compared in constant time.
- Raw payloads expire after 90 days.
- Logs carry ids, not message text (except the simulator's own reply log). Outgoing HTTP calls send a W3C
  `traceparent` header to third parties; it carries no business data.
- Local Elasticsearch, Tempo and Grafana run without login on `127.0.0.1`; `.env` holds API keys and the
  SMTP app password and is git-ignored.
- Google sign-in with per-tenant roles from configuration (`Auth` in `appsettings.yaml`); sessions are server-side, tokens
  are stored only as SHA-256 hashes, and SuperAdmins can revoke them ([auth spec](../specs/capabilities/auth/spec.md)).
