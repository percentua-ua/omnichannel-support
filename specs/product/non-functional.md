---
title: Non-functional requirements
prefix: NFR
status: implemented
version: 2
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

## Acceptance criteria

- **NFR-005.a** Given no `Anthropic:ApiKey`, when the app starts, then it starts successfully and logs that AI drafts are disabled.
- **NFR-003.a** Given the repository, then no file under version control contains an API key or token value.
- **NFR-008.a** Given the stack is running, when the daily backup time passes (or `backup-mongo.ps1` runs), then a new `supporthub-<date>_<time>.archive.gz` contains every tenant database and `supporthub_system`, and earlier archives are kept.
- **NFR-008.b** Given an archive, when one tenant database is restored from it under another name, then every collection has the same document count as the source had when the backup was taken.
- **NFR-008.c** Given a failed backup, then no partial archive is left and no existing archive is deleted.

## Traceability

| Req | Code | Tests |
| --- | --- | --- |
| NFR-001 | `DataLayer/Mongo/*`, `DataLayer/Repositories/*`, `Core/Jobs/*`, `DataLayer/Repositories/LockRepository.cs` | — |
| NFR-002 | `Api/Program.cs`, `DataLayer/DependencyInjection.cs`, `Core/DependencyInjection.cs`, `Integrations/DependencyInjection.cs` | — |
| NFR-005 | `Integrations/DependencyInjection.cs`, `Core/DependencyInjection.cs` (`IsEnabled` checks), `DraftWorker`, `KnowledgeStartupSync` | — |
| NFR-006 | `Core/Http/HttpClientBuilderExtensions.cs`, `Integrations/DependencyInjection.cs` (`AddStandardResilienceHandler`) | — |
| NFR-007 | `Directory.Build.props` | build |
| NFR-008 | `docker-compose.yml` (`mongo-backup`), `docker/mongo-backup/*`, `scripts/dev/backup-mongo.ps1`, `scripts/dev/restore-mongo.ps1` | TC-NFR-007 (manual) |
