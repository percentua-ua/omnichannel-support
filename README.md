# SupportHub

Omnichannel customer support with AI drafts. Customer messages from messengers land in one inbox; for each
question the system searches the company knowledge base (RAG over MongoDB Vector Search) and Claude drafts a
reply with citations. A human agent approves, edits or rejects every draft before it is sent.

> **Spec-driven.** Behaviour is defined in [`specs/`](specs/README.md) first; code and tests implement it.
> Test cases live in [`test-cases/`](test-cases/README.md). Read those before changing behaviour.

## Contents

- [Status](#status)
- [Architecture](#architecture)
- [How a message flows](#how-a-message-flows)
- [Repository layout](#repository-layout)
- [Getting started](#getting-started)
- [Docker Compose (MongoDB + API + UI + logs)](#docker-compose-mongodb--api--ui--logs)
- [Local Ollama setup](#local-ollama-setup)
- [Configuration](#configuration)
- [Knowledge base (RAG)](#knowledge-base-rag)
- [Data model](#data-model)
- [Background work and coordination](#background-work-and-coordination)
- [HTTP API and realtime](#http-api-and-realtime)
- [Testing](#testing)
- [Development workflow](#development-workflow)
- [Code quality](#code-quality)
- [Deployment](#deployment)
- [Security and privacy](#security-and-privacy)
- [Known gaps](#known-gaps)

## Status

| Area | State |
| --- | --- |
| Telegram bot (polling + webhook) | done |
| Simulator channel (development) | done |
| Inbox, replies, delivery jobs | done |
| AI drafts (Claude) with citations and `needs_human` | done |
| Knowledge: Markdown folder, Confluence Cloud, hybrid search | done |
| Admin UI (React) | done — [`web/`](web), spec [`specs/capabilities/admin-ui`](specs/capabilities/admin-ui/spec.md) |
| WhatsApp (Cloud API), Instagram, Viber | done, incl. 24-hour window, WhatsApp templates and Instagram human agent tag — [`specs/capabilities/channels`](specs/capabilities/channels/spec.md); not yet tried against live accounts |
| Authentication | not yet — don't expose publicly |

## Architecture

One deployable (`SupportHub.Api`) hosts the HTTP API, SignalR hub and all background workers. MongoDB is the only
infrastructure: data, vectors, full-text search, job queue, locks and change events
([ADR 0001](specs/decisions/0001-mongodb-only.md)). Every worker is safe to run in several instances.

```
 Telegram ──webhook/polling──┐                                   ┌── Claude (Anthropic Messages API)
 Simulator ──HTTP────────────┤                                   │
                             ▼                                   │
                    ┌──────────────────── SupportHub.Api ────────┴──────────────┐
                    │ Endpoints (REST)   SignalR /hubs/inbox   OpenAPI           │
                    │ InboxIngestService   ReplyService   InboxQueries           │
                    │ DraftWorker ─► DraftService ─► KnowledgeSearchService ─────┼── Voyage (embeddings, rerank)
                    │ JobWorker  ─► send_reply / knowledge_sync handlers         │
                    │ KnowledgeSyncScheduler ─► KnowledgeSyncService ◄───────────┼── Markdown folder / Confluence
                    │ TelegramPollingService   InboxChangeNotifier (change stream)│
                    └───────────────────────────────┬────────────────────────────┘
                                                    ▼
                               MongoDB 8.3+ (mongod + mongot, replica set)
```

| Project | Responsibility | Depends on |
| --- | --- | --- |
| `SupportHub.Core` | Domain types, contracts (`IChannelAdapter`, `IKnowledgeSource`), pure logic (chunking, rank fusion, PII masking) | nothing |
| `SupportHub.Infrastructure` | MongoDB, channels, AI clients, knowledge sync/search, jobs, leases; `AddSupportHub()` registration | Core |
| `SupportHub.Api` | Minimal API endpoints, SignalR, hosting, OpenAPI | Core, Infrastructure |

Tech stack and versions: [`specs/product/tech-stack.md`](specs/product/tech-stack.md).

## How a message flows

1. **Inbound.** A Telegram update (or simulator call) is mapped to an `InboundMessage`. `InboxIngestService`
   stores contact, conversation, raw payload and message in **one transaction**; duplicates (same channel +
   external id) are ignored. The conversation becomes `WaitingAgent` and gets `draftDueAt = now + 5 s`.
2. **Debounce.** More messages within 5 s push `draftDueAt` forward, so a burst produces one draft.
3. **Draft.** `DraftWorker` claims due conversations (3-minute lease). `DraftService`:
   - takes the last 20 messages and masks personal data (`PiiMasker`);
   - rewrites them into one search query (`Anthropic:FastModel`);
   - retrieves the top 5 knowledge chunks (hybrid search, below);
   - calls Claude (`Anthropic:Model`) with a forced `submit_draft` tool → answer, cited source ids, confidence,
     `needs_human`, reason, language;
   - stores the draft (older pending drafts become `Superseded`).
4. **Review.** The agent approves (as-is or edited), rejects, or regenerates. Approving or a manual reply creates
   an outbound message + a `send_reply` job in one transaction.
5. **Delivery.** `JobWorker` runs `send_reply` through the channel adapter (Telegram splits > 4096 characters),
   retries with exponential backoff, and marks the message `Sent` or finally `Failed`.
6. **Realtime.** A MongoDB change stream on conversations, messages and drafts pushes `inboxChanged` to UI clients.

The AI's behaviour rules (grounding, escalation, tone, safety) are specified in
[`specs/capabilities/assistant-rules`](specs/capabilities/assistant-rules/spec.md) and implemented in `Ai/DraftPrompts.cs`.

## Repository layout

```
src/
  SupportHub.Core/              domain, contracts, pure logic
  SupportHub.Infrastructure/    Mongo/ Inbox/ Ai/ Knowledge/ Channels/ Jobs/ Coordination/
  SupportHub.Api/               Endpoints/ Realtime/ Program.cs
tests/
  SupportHub.UnitTests/         pure logic + spec coverage check
  SupportHub.IntegrationTests/  real MongoDB (Testcontainers)
  SupportHub.ApiTests/          HTTP pipeline (WebApplicationFactory), no database
web/                            admin UI: React 19, Vite, Tailwind + shadcn/ui, TanStack Query, SignalR
specs/                          product context, capability specs, decisions (ADRs), templates
test-cases/                     TestRail-style cases + suites (smoke, regression, evals)
samples/perfume-shop/           demo knowledge base, test conversations, simulate.ps1
.cursor/rules, .cursor/commands agent rules and /new-spec, /implement-spec, /verify-spec
docker-compose.yml              MongoDB + API + UI for local stack
```

## Getting started

**Fast path (all in Docker):** see [Docker Compose](#docker-compose-mongodb--api--ui).

**Local dev (API/UI on the host):** prerequisites — .NET SDK 10.0.400+, Docker (for MongoDB), Node 22+,
PowerShell 7 (sample script). Optional: Anthropic and Voyage API keys, Telegram bot token from
[@BotFather](https://t.me/BotFather).

```powershell
# 1. MongoDB with Vector Search (mongod + mongot) — skip if already running
docker compose up -d mongodb

# 2. Secrets (never in appsettings files)
cd src/SupportHub.Api
dotnet user-secrets set "Anthropic:ApiKey" "<key>"
dotnet user-secrets set "Voyage:ApiKey" "<key>"
dotnet user-secrets set "Telegram:BotToken" "<token>"     # optional

# 3. Run API (Development: Markdown sample knowledge base + Simulator enabled)
dotnet run
```

The API listens on `http://localhost:5080`. Check `GET /health` and `GET /api/system/status`.

Admin UI, in a second terminal:

```powershell
cd web
npm install
npm run dev        # http://localhost:5173, proxies /api and /hubs to the API
npm run build      # production build into src/SupportHub.Api/wwwroot, served by the API
npm run gen:api    # regenerate src/api/schema.ts after openapi.json changed
```

Try the demo shop (Aroma Lane perfume store):

```powershell
./samples/perfume-shop/simulate.ps1            # all 16 test conversations
./samples/perfume-shop/simulate.ps1 -Only 9,10 # selected ones
```

Then read conversations and drafts via `GET /api/conversations` and `GET /api/conversations/{id}/draft`.
Without API keys the app still runs: drafts and search are disabled and logged as such.

## Docker Compose (MongoDB + API + UI + logs)

Starts MongoDB (with search), the API, the admin UI, the OpenTelemetry Collector, and Seq.
If MongoDB is already up from a previous `docker compose up`, Compose reuses it.

```powershell
# Optional secrets for the API container
copy .env.example .env
# edit .env → Anthropic__ApiKey

docker compose up -d --build
```

| Service | URL |
| --- | --- |
| UI | http://localhost:5173 |
| API | http://localhost:5080 (`GET /health`) |
| Seq (logs) | http://localhost:5341 |
| OTLP gRPC | `localhost:4317` (Collector; API exports here) |
| MongoDB | `localhost:27017` (user `admin` / password `supporthub-dev`) |

Sample knowledge is mounted from `samples/perfume-shop/knowledge`. Simulator is enabled.
The API sends structured logs over **OTLP/gRPC** to the Collector, which forwards them to Seq
([ADR 0006](specs/decisions/0006-opentelemetry-logs.md)).

```powershell
docker compose logs -f api
docker compose down          # stop stack (volumes kept)
docker compose down -v       # stop and wipe Mongo + Seq data
```

Infrastructure only (host-run API/UI):

```powershell
docker compose up -d mongodb otel-collector seq
```

When the API runs on the host, `appsettings.Development.json` sets
`OTEL_EXPORTER_OTLP_ENDPOINT=http://localhost:4317`. Leave the variable unset to keep console-only logs.

## Local Ollama setup

Install and run embedding models on the host (not part of Docker Compose). Useful for local embedding
experiments; the app still uses Voyage until that integration is wired.

**Windows**

```powershell
irm https://ollama.com/install.ps1 | iex
ollama --version
```

Or download: https://ollama.com/download/windows

**Pull an embedding model**

```powershell
ollama pull nomic-embed-text
# multilingual (larger): ollama pull bge-m3
```

| Model | Approx. size | Dims |
| --- | --- | --- |
| `nomic-embed-text` | ~274 MB | 768 |
| `bge-m3` | ~1.2 GB | 1024 |

**Test**

```powershell
curl http://localhost:11434/api/embed -d "{\"model\":\"nomic-embed-text\",\"input\":\"test\"}"
```

API base: `http://localhost:11434` (`POST /api/embed`).

## Configuration

All settings live in `appsettings.json` (defaults) and `appsettings.Development.json`; secrets come from user
secrets or environment variables (`Anthropic__ApiKey=…`).

| Section | Key settings | Notes |
| --- | --- | --- |
| `Mongo` | `ConnectionString`, `Database` (`supporthub`) | required; replica set needed |
| `Inbox` | `DraftDebounce` (`00:00:05`) | wait after the last customer message |
| `Telegram` | `BotToken`, `Mode` (`Polling`/`Webhook`), `WebhookUrl`, `WebhookSecret` | disabled without token |
| `Meta` | `AppSecret`, `VerifyToken`, `GraphApiVersion` (`v24.0`) | shared by WhatsApp and Instagram webhooks |
| `WhatsApp` | `AccessToken`, `PhoneNumberId`, `BusinessAccountId` | enabled when all three are set; webhook `/webhooks/whatsapp` |
| `Instagram` | `AccessToken`, `AccountId` | enabled when both are set; webhook `/webhooks/instagram` |
| `Viber` | `AuthToken`, `SenderName` (`Support`), `WebhookUrl` | enabled with a token; the webhook URL is registered at startup |
| `Anthropic` | `ApiKey`, `Model` (`claude-sonnet-5-5`), `FastModel` (`claude-haiku-4-5`), `MaxTokens` | drafts disabled without key |
| `Voyage` | `ApiKey`, `EmbeddingModel` (`voyage-3.5`), `Dimensions` (1024), `RerankModel` (`rerank-2.5`), `MinRelevance` (0.3) | search disabled without key |
| `Knowledge` | `SyncInterval` (15 min; 2 min in Development) | |
| `MarkdownKnowledge` | `Path`, `BaseUrl` | enabled when `Path` is set |
| `Confluence` | `BaseUrl`, `Email`, `ApiToken`, `SpaceKeys` | enabled when configured |
| `Simulator` | `Enabled` | Development only |

Every integration is optional (NFR-005): missing configuration disables the feature instead of failing startup.

## Knowledge base (RAG)

**Sources** implement `IKnowledgeSource` (list documents with versions, load heading-scoped sections):

- **Markdown folder** — every `*.md` under `MarkdownKnowledge:Path`; first `# H1` is the title; version is a content
  hash. Best kept in git so changes are reviewed ([ADR 0005](specs/decisions/0005-markdown-knowledge-source.md)).
- **Confluence Cloud** — pages of `Confluence:SpaceKeys` via REST API v2; storage XHTML converted to sections.

**Sync** (startup + every `SyncInterval`, one at a time via a lease): changed documents are chunked
(≤ 2,400 characters, ~300 overlap), embedded with Voyage and upserted with deterministic ids; removed documents
are deleted. State per source is in `sync_state`.

**Search** (per draft):

```
question ─► embedding (cached 30 days)
   ├─► $vectorSearch  knowledge_vector  (cosine, 200 candidates → 20)
   └─► $search        knowledge_text    (title + text → 20)
         └─► reciprocal rank fusion (k = 60) ─► Voyage rerank ─► drop < 0.3 ─► top 5 to Claude
```

Vector search needs MongoDB 8.3+ Community with `mongot` (free) or Atlas; the dev image bundles both. Details:
[`specs/capabilities/knowledge/design.md`](specs/capabilities/knowledge/design.md).

## Data model

| Collection | Contents | Notable indexes |
| --- | --- | --- |
| `contacts` | customer identities per channel | unique `identities.channel + externalId` |
| `conversations` | one per channel chat; status, unread, preview, draft scheduling | unique `channel + externalChatId`; `status + lastMessageAt` |
| `messages` | inbound/outbound messages, delivery status | unique `channel + externalId` (dedupe) |
| `raw_events` | original payloads | TTL 90 days |
| `drafts` | AI drafts, citations, token usage, review outcome | |
| `knowledge_chunks` | chunk text, metadata, embedding | search indexes `knowledge_vector`, `knowledge_text` |
| `sync_state` | per-source sync results | |
| `embedding_cache` | query embeddings | TTL 30 days |
| `jobs` | durable job queue | TTL 7 days on completed |
| `leases` | named locks | |

Indexes are created idempotently at startup (`MongoIndexInitializer`). Enums are stored as strings, fields in camelCase.

## Background work and coordination

| Worker | What it does | Coordination |
| --- | --- | --- |
| `JobWorker` | runs `send_reply` and `knowledge_sync` jobs | atomic claim with lease; backoff `5 s × 2^(n−1)` capped at 10 min; dead-letter after max attempts |
| `DraftWorker` | generates drafts for due conversations | per-conversation lease (`draftLockedUntil`) |
| `KnowledgeSyncScheduler` | enqueues syncs on schedule | lease `knowledge-sync-scheduler` |
| `TelegramPollingService` | long-polls `getUpdates` (polling mode) | lease `telegram-poller` |
| `TelegramWebhookRegistrar` | registers the webhook (webhook mode) | — |
| `InboxChangeNotifier` | change stream → SignalR | resumes with resume token |

## HTTP API and realtime

- REST endpoints: [`specs/capabilities/api/spec.md`](specs/capabilities/api/spec.md).
- Machine-readable contract: [`specs/capabilities/api/openapi.json`](specs/capabilities/api/openapi.json),
  **regenerated on every build** — a diff in it is an API change. Served at runtime on `/openapi/v1.json`.
- SignalR hub `/hubs/inbox`, event `inboxChanged { entity, id, conversationId }`.
- Telegram webhook `POST /webhooks/telegram` with header `X-Telegram-Bot-Api-Secret-Token`.
- Meta webhooks `GET|POST /webhooks/whatsapp` and `/webhooks/instagram` (verify token handshake, `X-Hub-Signature-256`);
  Viber `POST /webhooks/viber` (`X-Viber-Content-Signature`).
- Errors are RFC 7807 problem details; ids must be 24-hex ObjectIds (otherwise 404).

## Testing

```powershell
dotnet test --solution SupportHub.slnx                                   # everything
dotnet test --solution SupportHub.slnx -- --filter-trait "Req=INB-002"   # one requirement
dotnet test --project tests/SupportHub.UnitTests                         # one level
```

| Project | Scope | Needs |
| --- | --- | --- |
| `SupportHub.UnitTests` | pure logic; spec coverage check | nothing |
| `SupportHub.ApiTests` | routing, validation, webhook auth, problem details | nothing (no database) |
| `SupportHub.IntegrationTests` | ingestion, leases, … against real MongoDB | Docker, or `SUPPORTHUB_TEST_MONGO=<connection string>`; skipped otherwise |
| `web/` (`npm test`) | admin UI behaviour against a fake backend (Vitest + Testing Library) | Node |

- Tests are tagged with the requirement they verify: `[Trait("Req", "CHN-017")]`; web test titles start with the id (`it("UI-020.a …")`).
- Manual and AI-quality checks are test cases in [`test-cases/`](test-cases/README.md); suites: smoke, regression, evals.
- xunit v3 on Microsoft.Testing.Platform (enabled in `global.json`).

## Development workflow

1. **Spec first** — change or create `specs/capabilities/<name>/spec.md` (`/new-spec` in Cursor). Status `draft`.
2. **Approve** — review requirements and acceptance criteria; set `approved`.
3. **Implement** — `/implement-spec specs/capabilities/<name>`: code, tests tagged with requirement ids, traceability table.
4. **Verify** — `/verify-spec specs/capabilities/<name>`; status `implemented`.

Project-wide choices are recorded as ADRs in [`specs/decisions/`](specs/decisions/README.md). Agent rules in
`.cursor/rules/` enforce spec-first changes and the backend conventions.

## Code quality

- `TreatWarningsAsErrors`, nullable reference types, `AnalysisLevel=latest-recommended`, code style enforced on build.
- `.editorconfig` defines style and naming; exceptions to analyzer rules are listed there with reasons.
- Central package versions in `Directory.Packages.props`; packages only from nuget.org (`nuget.config`).
- Check formatting: `dotnet format SupportHub.slnx --verify-no-changes`.
- LF line endings everywhere (`.gitattributes`).

## Deployment

- **Database:** MongoDB 8.3+ replica set with `mongot` 1.70+ (`mongodb/mongodb-community-server` +
  `mongodb/mongodb-community-search`), or MongoDB Atlas. `mongodb-atlas-local` is for development and CI only.
- **App:** one container/process of `SupportHub.Api`; scale horizontally — leases and atomic claims prevent duplicate work.
- **Telegram:** use `Webhook` mode with a public HTTPS URL and a random `WebhookSecret` in production.
- **Meta and Viber:** webhooks need a public HTTPS URL; subscribe the `messages` field in the Meta app and use a
  random `Meta:VerifyToken`.
- **Secrets:** environment variables or a secret store; nothing in config files.
- **Backups:** regular MongoDB backups; knowledge chunks can always be rebuilt with a full re-index
  (`POST /api/knowledge/sync { "full": true }`).

## Security and privacy

- Personal data (emails, phone numbers, card numbers, IBANs) is masked before text is sent to Claude.
- Webhook secrets are compared in constant time.
- Raw payloads expire after 90 days.
- No authentication yet: the API and hub must stay on a private network until it is added.

## Known gaps

- No authentication or agent assignment.
- WhatsApp, Instagram and Viber haven't been tried against live accounts yet (smoke cases TC-CHN-028, -036, -041).
  Media isn't downloaded, delivery/read receipts aren't shown, and templates support body parameters only.
- Many requirements are marked `planned` in `test-cases/` (integration tests for drafts, jobs, sync).
- OpenTelemetry **logs** ship to Seq via the Collector (OTLP/gRPC); metrics/tracing and dependency health checks are not wired yet.
- Model names in configuration should be checked against the Anthropic model list before production.
