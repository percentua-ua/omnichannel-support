# Tech stack

Changing anything here needs a new decision record in `../decisions/`.

| Area | Choice |
| --- | --- |
| Backend | .NET 10, ASP.NET Core minimal APIs, SignalR, `BackgroundService` workers |
| Database | MongoDB 8.3+ Community with `mongot` (vector + full-text search), replica set; dev: `mongodb/mongodb-atlas-local` (`docker-compose.yml`) |
| Driver | MongoDB.Driver 3.x |
| Telegram | Telegram.Bot 22.x, bot account, polling or webhook |
| LLM | Anthropic Messages API: `claude-sonnet-5-5` drafts, `claude-haiku-4-5` query rewrite |
| Embeddings / rerank | Voyage `voyage-3.5` (1024 dims), `rerank-2.5`; or local Ollama `bge-m3` (1024 dims) for embeddings ([0006](../decisions/0006-ollama-local-embeddings.md)) |
| Knowledge sources | Markdown folder (git), Confluence Cloud REST v2 |
| Frontend | React 19, TypeScript, Vite, TanStack Query, `@microsoft/signalr` (planned) |
| API contract | OpenAPI 3.1 generated on build → `capabilities/api/openapi.json` |
| Tests | xunit v3 on Microsoft.Testing.Platform |
| Observability | OpenTelemetry logs and traces → OTLP/gRPC → Collector → Seq; dashboards as `seqcli` templates (see [ADR 0008](../decisions/0008-opentelemetry-logs.md), [ADR 0009](../decisions/0009-tracing-and-provisioned-dashboards.md)) |

## Solution layout

```
src/SupportHub.Core            domain, contracts, pure logic (no dependencies)
src/SupportHub.Infrastructure  Mongo, channels, AI, knowledge, jobs
src/SupportHub.Api             endpoints, SignalR, hosting
tests/SupportHub.Tests
samples/perfume-shop           demo knowledge base + test conversations
web/                           admin UI (planned)
```
