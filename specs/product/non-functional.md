---
title: Non-functional requirements
prefix: NFR
status: implemented
version: 3
---

# Non-functional requirements

## Requirements

- **NFR-001** The system shall use MongoDB as its only infrastructure dependency (data, vectors, jobs, locks, change events). See [ADR 0001](../decisions/0001-mongodb-only.md).
- **NFR-002** The system shall run as one deployable (`SupportHub.Api`) hosting the API and all background workers; every worker shall be safe to run in several instances.
- **NFR-003** Secrets (API keys, bot tokens) shall come from configuration providers (user secrets, environment), never from committed files.
- **NFR-004** Personal data in conversations shall be masked before it is sent to external AI providers (see AST-006).
- **NFR-005** Every integration (Telegram, Claude, Voyage, Ollama, Confluence, Markdown, Simulator) shall be optional; when it is not configured the related feature is disabled with a log message instead of failing startup.
- **NFR-006** Calls to external HTTP APIs shall use retries with backoff, timeouts and a circuit breaker.
- **NFR-007** The build shall treat compiler warnings as errors.
- **NFR-008** The Docker Compose stack shall back up every SupportHub MongoDB database once a day into a dated archive in a host folder (kept until deleted by hand), and provide scripts to back up on demand and to restore a chosen archive, either in place or under another database name. See [docs/backups.md](../../docs/backups.md).
- **NFR-009** When tracing is on, every MongoDB command run inside a traced operation (a webhook, an API call that changes state, a job, a draft) shall be recorded as a child span with the command name, collection, database and outcome. The command text (filters, documents, pipelines) shall never be recorded. MongoDB calls outside any traced operation (job polling, change streams, health probes, filtered GET requests) shall not start traces of their own.
- **NFR-010** The API shall answer `GET /health` (liveness) with 200 without touching any dependency, and `GET /health/ready` (readiness) with 200 when MongoDB answers a ping within 5 seconds and 503 otherwise, both without sign-in. The readiness body lists each check's name and status but no error details. The Compose stack's API healthcheck shall use `/health/ready`.
- **NFR-011** When `Metrics:OtlpEndpoint` is set, the API shall record MongoDB load metrics, and export them with OTLP over HTTP/protobuf: command count and duration by command, collection, database and outcome; connections in use; and the wait for a pooled connection. The Compose stack shall store them in Prometheus for 90 days and show them on a Grafana *MongoDB load* dashboard.

## Acceptance criteria

- **NFR-005.a** Given no `Anthropic:ApiKey`, when the app starts, then it starts successfully and logs that AI drafts are disabled.
- **NFR-003.a** Given the repository, then no file under version control contains an API key or token value.
- **NFR-008.a** Given the stack is running, when the daily backup time passes (or `backup-mongo.ps1` runs), then a new `supporthub-<date>_<time>.archive.gz` contains every tenant database and `supporthub_system`, and earlier archives are kept.
- **NFR-008.b** Given an archive, when one tenant database is restored from it under another name, then every collection has the same document count as the source had when the backup was taken.
- **NFR-008.c** Given a failed backup, then no partial archive is left and no existing archive is deleted.
- **NFR-009.a** Given a traced operation that runs a MongoDB `find` and `insert` whose filter and document hold customer text, then both commands appear as spans under it with `db.operation.name` and `db.collection.name`, and no span attribute contains the customer text.
- **NFR-009.b** Given a MongoDB command run outside any span, then no span from it is exported.
- **NFR-010.a** Given MongoDB is unreachable, then `/health` returns 200 and `/health/ready` returns 503 with `mongodb` `Unhealthy` and no exception text; given MongoDB is up, `/health/ready` returns 200 with `mongodb` `Healthy`.
- **NFR-011.a** Given MongoDB commands succeed and fail, then `db.client.operation.duration` gets one measurement per command tagged `db.system.name=mongodb`, `db.operation.name`, `db.collection.name`, `db.namespace` and, for a failure, `error.type`; no tag holds command text.
- **NFR-011.b** Given the Compose stack with traffic, then the *MongoDB load* dashboard shows commands per second, latency percentiles, command time and connection wait distributions (heatmaps), errors and connections in use from Prometheus.

## Traceability

| Req | Code | Tests |
| --- | --- | --- |
| NFR-001 | `DataLayer/Mongo/*`, `DataLayer/Repositories/*`, `Core/Jobs/*`, `DataLayer/Repositories/LockRepository.cs` | — |
| NFR-002 | `Api/Program.cs`, `DataLayer/DependencyInjection.cs`, `Core/DependencyInjection.cs`, `Integrations/DependencyInjection.cs` | — |
| NFR-005 | `Integrations/DependencyInjection.cs`, `Core/DependencyInjection.cs` (`IsEnabled` checks), `DraftWorker`, `KnowledgeStartupSync` | — |
| NFR-006 | `Core/Http/HttpClientBuilderExtensions.cs`, `Integrations/DependencyInjection.cs` (`AddStandardResilienceHandler`) | — |
| NFR-007 | `Directory.Build.props` | build |
| NFR-008 | `docker-compose.yml` (`mongo-backup`), `docker/mongo-backup/*`, `scripts/dev/backup-mongo.ps1`, `scripts/dev/restore-mongo.ps1` | TC-NFR-007 (manual) |
| NFR-009 | `DataLayer/Mongo/MongoClientFactory.cs`, `Api/Observability/ObservabilityExtensions.cs`, `Api/Observability/MongoRootSpanFilter.cs` | `MongoTracingTests`, `MongoRootSpanFilterTests` |
| NFR-010 | `DataLayer/Mongo/MongoHealthCheck.cs`, `Api/Controllers/SystemController.cs`, `docker-compose.yml` (`api` healthcheck) | `MongoHealthCheckTests`, `HealthTests` |
| NFR-011 | `DataLayer/Mongo/MongoMetrics.cs`, `Api/Observability/ObservabilityExtensions.cs`, `docker-compose.yml` (`prometheus`), `docker/prometheus/*`, `docker/grafana/dashboards/mongodb.json` | `MongoMetricsTests`, TC-NFR-010 (manual) |
