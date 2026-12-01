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

## Acceptance criteria

- **NFR-005.a** Given no `Anthropic:ApiKey`, when the app starts, then it starts successfully and logs that AI drafts are disabled.
- **NFR-003.a** Given the repository, then no file under version control contains an API key or token value.

## Traceability

| Req | Code | Tests |
| --- | --- | --- |
| NFR-001 | `DataLayer/Mongo/*`, `DataLayer/Repositories/*`, `Core/Jobs/*`, `DataLayer/Repositories/LeaseRepository.cs` | — |
| NFR-002 | `Api/Program.cs`, `DataLayer/DependencyInjection.cs`, `Core/DependencyInjection.cs`, `Integrations/DependencyInjection.cs` | — |
| NFR-005 | `Integrations/DependencyInjection.cs`, `Core/DependencyInjection.cs` (`IsEnabled` checks), `DraftWorker`, `KnowledgeSyncScheduler` | — |
| NFR-006 | `Core/Http/HttpClientBuilderExtensions.cs`, `Integrations/DependencyInjection.cs` (`AddStandardResilienceHandler`) | — |
| NFR-007 | `Directory.Build.props` | build |
