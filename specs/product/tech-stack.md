# Tech stack

Changing anything here needs a new decision record in `../decisions/`.

| Area | Choice |
| --- | --- |
| Backend | .NET 10, ASP.NET Core MVC controllers, SignalR, `BackgroundService` workers |
| Database | MongoDB 8.3+ Community with `mongot` (vector + full-text search), replica set; dev: `mongodb/mongodb-atlas-local` (`docker-compose.yml`) |
| Driver | MongoDB.Driver 3.x |
| Mapping | Mapster 10 (entity → API DTO, `Api/Mapping/DtoMappingRegister.cs`) |
| Telegram | Telegram.Bot 22.x, bot account, webhook only (ADR 0012) |
| LLM | Anthropic Messages API: `claude-sonnet-5-5` drafts, `claude-haiku-5-5` query rewrite (effort `low`) |
| Embeddings / rerank | Voyage `voyage-3.5` (1024 dims), `rerank-2.5`; or local Ollama `bge-m3` (1024 dims) for embeddings ([0006](../decisions/0006-ollama-local-embeddings.md)) |
| Knowledge sources | Markdown folder (git), Confluence Cloud REST v2 |
| Frontend | React 19, TypeScript, Vite, TanStack Query, `@microsoft/signalr` (planned) |
| API contract | OpenAPI 3.1 generated on build → `capabilities/api/openapi.json` |
| Tests | xunit v3 on Microsoft.Testing.Platform |
| Observability | Logs: Serilog + `Elastic.Serilog.Sinks` (ECS) → Elasticsearch 9.5. Traces: OpenTelemetry SDK 1.21 → OTLP → Grafana Tempo 2.10. Grafana 13.2 for dashboards, cost tables, logs, traces and alerts, provisioned from files (see [ADR 0010](../decisions/0010-elastic-stack-and-grafana.md), [ADR 0011](../decisions/0011-tempo-for-traces.md)) |

## Solution layout

```
src/backend/SupportHub.Common          enums, DTOs, helpers, telemetry names (no dependencies)
src/backend/SupportHub.DataLayer       entities, MongoDB, repositories, transactions (only MongoDB.Driver user)
src/backend/SupportHub.Core            business logic: inbox, AI drafts, knowledge, jobs; contracts for integrations
src/backend/SupportHub.Integrations    channels (Telegram, WhatsApp, Instagram, Viber, simulator), Markdown, Confluence
src/backend/SupportHub.Api             endpoints, DTO mapping, SignalR, hosting
tests/backend/SupportHub.UnitTests, SupportHub.IntegrationTests, SupportHub.ApiTests
samples/perfume-shop           demo knowledge base + test conversations
src/frontend/                           admin UI (planned)
```
