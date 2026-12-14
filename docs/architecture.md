# SupportHub: architecture, workflow and infrastructure

Dec 2, 2026

## At a glance

SupportHub is one .NET 10 API that receives customer messages from four messaging channels, describes customer photos and drafts answers with Claude from the shop's knowledge base, and lets an operator review and send them from a web inbox. MongoDB holds all data and also serves as the job queue, the lock store and the search engine.

```mermaid
flowchart LR
  CH[Messaging channels<br/>Telegram, WhatsApp, Instagram, Viber]
  UI[Operator UI<br/>React]
  KS[Knowledge sources<br/>Confluence, Markdown folder, uploads]
  CRON["knowledge-sync-cron<br/>daily POST /api/t/{id}/knowledge/sync per tenant"]
  subgraph API["SupportHub API (.NET 10)"]
    WH[Webhooks]
    JW[JobWorker<br/>send replies, describe images, sync]
    IA[Inbox API, SignalR]
    DW[DraftWorker<br/>AI drafts]
  end
  CH --> WH
  JW --> CH
  UI <--> IA
  CRON --> API
  JW --> KS
  API <--> M[(MongoDB<br/>data, queue, locks, search)]
  DW --> CL[Claude API<br/>Haiku, Sonnet]
  JW --> CL
  DW --> EM[Voyage or Ollama<br/>embeddings, rerank]
  API -- logs --> ES[(Elasticsearch)]
  API -- traces --> TP[(Tempo)]
  ES --> GR[Grafana]
  TP --> GR
```

The workers run inside the API process; besides the API only the data, monitoring and cron containers need deploying.

## Solution layout

In code the app keeps its short name, **SupportHub**: projects (`SupportHub.Api`, `SupportHub.Core`, …), the solution
`SupportHub.slnx`, the Grafana folder and the tracing service name.

Six backend projects, each depending only on the ones to its left:

`Common` ← `DataLayer` ← `Core` ← `Integrations` / `Auth` ← `Api`

| Project | Holds | Depends on |
| --- | --- | --- |
| `SupportHub.Common` | DTOs, enums, `PiiMasker`, `WebhookSignature`, `MessageSplitter`, telemetry names | nothing |
| `SupportHub.DataLayer` | Mongo entities and repositories (the only project using the driver), `MongoContext`, `MongoIndexInitializer`, unit of work (transactions), inbox change feed; `AddDataLayer()` | Common |
| `SupportHub.Core` | Business logic: job queue and `JobWorker`, inbox (ingest, replies, reply windows), AI (`DraftService`, `DraftWorker`, Anthropic client), images, knowledge (search, sync, uploads, Voyage and Ollama clients); contracts integrations implement (`IChannelAdapter`, `IKnowledgeSource`, `IMessageTemplateCatalog`); `AddCore()` | DataLayer, Common |
| `SupportHub.Integrations` | Channel adapters, webhook processors and registrars, media downloaders, WhatsApp template catalog, Confluence and Markdown-folder knowledge sources; `AddIntegrations()` | Core |
| `SupportHub.Auth` | Google sign-in, sessions with opaque access and refresh tokens (`SessionService`, stored as hashes in `supporthub_auth`), the bearer handler, users and roles from `Auth` config, the authorization policies (`SignedIn`, `TenantOperator`, `TenantAdmin`, `SuperAdmin`), `/auth/*` and `/api/me` | Common, DataLayer |
| `SupportHub.Api` | MVC controllers (attribute routing), tenant resolution, entity → DTO mapping (Mapster), SignalR hub and notifier, Serilog and OpenTelemetry setup, hosting, OpenAPI; serves the React build from `wwwroot` | all of the above |

Tech stack and versions: [`specs/product/tech-stack.md`](../specs/product/tech-stack.md).

Every channel and knowledge source registers itself only when it is configured; a disabled channel's webhook answers 404.

Tests: `tests/backend/SupportHub.UnitTests`, `SupportHub.IntegrationTests` (MongoDB via Testcontainers), `SupportHub.ApiTests` (in-process host), and vitest tests in `tests/frontend`. Each test carries a `Req` trait linking it to a spec requirement. `workspace/SupportHub.Workspace.csproj` does not build; it only shows specs, docs and config in Visual Studio.

LLM evaluations ([evals spec](../specs/capabilities/evals/spec.md), ADR 0016): `tests/evals/SupportHub.Evals` is a console
app, built with the solution but not a test project, so `dotnet test` never calls a model. Started on demand with
`dotnet run --project tests/evals/SupportHub.Evals`, it sends the fixed YAML cases in `test-cases/eval-cases/` (draft and
golden) through the production prompt code (`DraftPrompts`, `AnthropicClient`, `DraftService.BuildDraft`) to the real
Anthropic API, without MongoDB, repeats each case, grades the drafts with code checks and compares pass rates with
`tests/evals/baseline.json`; results go to the gitignored `tests/evals/results/`. With `--judge`, an LLM judge
(`Evals:JudgeModel`) grades each draft against the rubric `test-cases/eval-cases/judge-rubric.yaml`; its verdicts count
only for criteria that `--calibrate` trusted against human labels (`test-cases/eval-cases/labels.jsonl`, imported from
the run's `review.jsonl` with `--import-labels`; result in `tests/evals/judge-calibration.json`). Runs with golden cases
also write `golden-run-log.md`, a pre-screen that a reviewer signs off. The unit tests cover the runner against a
fake HTTP handler.

### Repository layout

```
src/
  backend/                      .NET 10 API (dependency direction Api → Integrations → Core → DataLayer → Common)
    SupportHub.Common/          Enums/ Dtos/ Extensions/ Helpers/ Observability/
    SupportHub.DataLayer/       Entities/ Mongo/ Repositories/ Transactions/
    SupportHub.Core/            Inbox/ Ai/ Knowledge/ Jobs/ Integrations/ (contracts) Http/
    SupportHub.Integrations/    Telegram/ WhatsApp/ Instagram/ Viber/ Meta/ Simulator/ Confluence/ Markdown/
    SupportHub.Api/             Controllers/ Mapping/ Realtime/ Observability/ Program.cs
  frontend/                     admin UI: React 19, Vite, Tailwind + shadcn/ui, TanStack Query, SignalR
tests/
  backend/
    SupportHub.UnitTests/       pure logic + spec coverage check
    SupportHub.IntegrationTests/ real MongoDB (Testcontainers)
    SupportHub.ApiTests/        HTTP pipeline (WebApplicationFactory), no database
  frontend/                     vitest UI tests, same folders as src/frontend/src; helpers/ (setup, fakeApi)
specs/                          product context, capability specs, decisions (ADRs), templates
test-cases/                     TestRail-style cases + suites (smoke, regression, evals)
samples/perfume-shop/           demo knowledge base, test conversations, simulate.ps1
docker/grafana/                 Grafana data sources, dashboards (JSON) and alert rules, loaded at startup
docker/elasticsearch/operator/  settings.json: Elasticsearch file-based settings (log retention policy + logs template)
docker/tempo/                   tempo.yaml: trace store settings (OTLP receiver, local storage, retention)
global.json                     pinned .NET SDK (10.0.400, patches only) + Microsoft.Testing.Platform
.github/workflows/              CI: ci.yml (every push), pr.yml (PRs to master)
docker-compose.yml              full local stack: MongoDB, API (+ built UI), Elasticsearch, Tempo, Grafana
.env.example                    settings for the Docker stack (copy to .env, never commit it)
```

## Life of a customer message

A message becomes a sent reply in six steps; only step 4 needs a person.

```mermaid
flowchart LR
  S1[1. Webhook arrives<br/>signature checked, duplicates ignored] --> S2[2. Message stored<br/>waiting operator, draft due in 5 s,<br/>describe_image job per photo]
  S2 --> S3[3. Draft generated<br/>Haiku rewrite, search, Sonnet<br/>draft: Pending]
  S3 --> S4[4. Operator reviews<br/>approve, edit, reject or write]
  S4 --> S5[5. Reply queued<br/>message + send_reply job, one transaction]
  S5 --> S6[6. Sent to the channel<br/>up to 5 attempts; Sent or Failed]
  S4 -. new customer message .-> S2
```

Step 2 is one MongoDB transaction: it upserts the contact and conversation, stores the raw event and the message, sets `draftDueAt` to now + `Inbox:DraftDebounce` (5 s), and queues one `describe_image` job per photo. A burst of messages keeps pushing `draftDueAt` back, so it gets one draft.

One trace follows the message from step 1 to step 3 and from step 5 to step 6, so Grafana shows the whole path for a conversation.

### How a message flows, in detail

1. **Inbound.** A Telegram update (or simulator call) is mapped to an `InboundMessage`. `InboxIngestService`
   stores contact, conversation, raw payload and message in **one transaction**; duplicates (same channel +
   external id) are ignored. The conversation becomes `WaitingOperator` and gets `draftDueAt = now + 5 s`.
2. **Debounce.** More messages within 5 s push `draftDueAt` forward, so a burst produces one draft.
3. **Draft.** `DraftWorker` claims due conversations (1-minute lock, renewed every 20 s). `DraftService`:
   - takes the last 20 messages and masks personal data (`PiiMasker`);
   - rewrites them into one search query (`Anthropic:FastModel`);
   - retrieves the top 5 knowledge chunks (hybrid search, see [rag-and-reranking.md](rag-and-reranking.md));
   - calls Claude (`Anthropic:Model`) with a structured-output JSON schema → answer, cited source ids, confidence,
     `needs_human`, reason, language;
   - stores the draft (older pending drafts become `Obsolete`).
4. **Review.** The operator approves (as-is or edited), rejects, or regenerates. Approving or a manual reply creates
   an outbound message + a `send_reply` job in one transaction.
5. **Delivery.** `JobWorker` runs `send_reply` through the channel adapter (Telegram splits > 4096 characters),
   retries with exponential backoff, and marks the message `Sent` or finally `Failed`.
6. **Realtime.** A MongoDB change stream on conversations, messages and drafts pushes `inboxChanged` to UI clients.
7. **Telemetry.** Every step logs with `ConversationId`. Steps 1–3 form one trace and steps 4–5 another: the trace
   context is stored with the conversation and the job, so the background workers continue it
   ([observability](observability-guide.md#setup-and-reference)).

The AI's behaviour rules (grounding, escalation, tone, safety) are specified in
[`specs/capabilities/assistant-rules`](../specs/capabilities/assistant-rules/spec.md) and implemented in `Ai/DraftPrompts.cs`.

### One draft, step by step

```mermaid
sequenceDiagram
  participant DW as DraftWorker
  participant DB as MongoDB
  participant H as Claude Haiku
  participant E as Voyage (or Ollama)
  participant S as Claude Sonnet
  participant UI as Operator UI (SignalR)
  DW->>DB: claim conversation (draftDueAt passed, lock 1 min, renewed every 20 s)
  DW->>DB: read last 20 messages
  Note over DW: photo still being described (< 30 s old)? postpone 3 s
  DW->>H: PII-masked transcript, rewrite to search query
  H-->>DW: query
  DW->>E: embed query (cached 30 days)
  DW->>DB: vector search + full-text search, rank fusion
  DW->>E: rerank to top 5 (when Voyage is configured)
  Note over DW: newer customer message already? stop, save nothing
  DW->>S: top 5 sources + transcript (structured output, prompt caching)
  S-->>DW: answer, source_ids, confidence, needs_human
  DW->>DB: save draft (Pending, or Obsolete if a newer message arrived) - checks it still holds the lock
  DB-->>UI: change stream, inbox refreshes
```

Models come from configuration: `Anthropic:FastModel` (Haiku, query rewrite and image descriptions via `Anthropic:VisionModel`) and `Anthropic:Model` (Sonnet, drafts). The worker is off when `Anthropic:ApiKey` is not set. If another worker takes the conversation lock over, drafting is cancelled and the save is refused.

### Draft states

```mermaid
stateDiagram-v2
  [*] --> Pending: draft generated
  Pending --> Approved: operator sends as is
  Pending --> Edited: operator edits and sends
  Pending --> Rejected: operator rejects
  Pending --> Obsolete: newer draft or operator reply
  [*] --> Obsolete: newer message while drafting
```

## Business rules

Nothing reaches a customer without an operator: the AI only drafts, and the operator sends, edits or rejects.

- **Draft-first review.** After a burst of customer messages, one draft is made. The operator can approve it as is (Approved), edit and send (Edited), reject it (Rejected), write their own reply, or ask for a new one (`drafts/regenerate`, which makes the draft due now). Only one draft per conversation is pending; a newer draft, or any reply by the operator, marks older ones Obsolete.
- **Needs human.** Claude sets `needs_human` for refunds, account actions, legal or medical questions, upset customers, counterfeit or damage claims, and answers the knowledge base does not cover. The app also sets it when search found no sources. The inbox shows the flag and the reason.
- **Prompts and shop rules.** The LLM prompts are in `Core/Ai/prompts.yaml`. Each tenant may override any of them in its `Assistant:PromptsFile` (`samples/<shop>/prompts.yaml`); its `shop_rules` (for the perfume shop: medical and counterfeit topics) follow the shared draft rules. See [multi-tenancy.md](multi-tenancy.md).
- **Reply windows** (`ReplyWindow.cs`). Each channel decides when a free-form reply is allowed:

| Channel | Free-form reply allowed | After that |
| --- | --- | --- |
| WhatsApp | 24 hours after the customer's last message | Approved templates only |
| Instagram | 24 hours; up to 7 days as a human agent | Closed, no reply possible |
| Telegram, Viber, simulator | Always |  |

- **WhatsApp templates.** Outside the 24 hours, the operator picks an approved template (`GET /api/t/{tenantId}/channels/whatsapp/templates`, cached 10 min per tenant); name, language and parameter count are checked before sending.
- **Conversation status.** Waiting for operator, waiting for customer, or closed. A customer message sets waiting for operator; an operator reply sets waiting for customer.
- **Atomic replies.** A reply is saved as an outbound message and a `send_reply` job in one MongoDB transaction, so a reply is never lost or sent twice when the API restarts.
- **Personal data.** Transcripts, image context and image descriptions go through `PiiMasker` before they reach Claude or the logs.

## Customer photos

Photos are described by Claude so drafts can take them into account.

1. On ingest, up to `Images:MaxPerMessage` (3) images per message get a `describe_image` job; extra images and stickers are Skipped.
2. The job downloads the image through the channel's media downloader (Telegram `getFile`, WhatsApp Graph media, a shared URL downloader for Instagram and Viber; max 20 MB). The simulator has none, so its images are Skipped.
3. `ImagePreparer` (SkiaSharp) fixes orientation, scales the long edge to 1568 px and re-encodes it (JPEG, or PNG when transparent).
4. When `Images:StoreForOperators` is on, the prepared image is stored in `attachment_images` for `Images:RetentionDays` (7) so operators can open it (`GET /api/t/{tenantId}/messages/{id}/attachments/{index}/image`).
5. Claude (`Anthropic:VisionModel`, Haiku by default) returns a description, language, visible text and kind; the masked result is saved on the attachment.
6. The draft transcript shows `[photo: description]`. A draft waits for a description for up to `Images:DraftWait` (30 s), postponing itself 3 s at a time. Image jobs run once per message; a failed or skipped image is not retried by regenerating the draft.

## Knowledge base

Three sources are mirrored into `knowledge_chunks`; each implements `IKnowledgeSource` (list documents with a version, load a document as heading-scoped sections).

| Source | Content | Version used for change detection |
| --- | --- | --- |
| `confluence` | Current pages of the spaces in `Confluence:SpaceKeys` (REST API v2, storage format converted to text; images, attachments and navigation macros skipped) | Page version number |
| `markdown` | `*.md` files under `MarkdownKnowledge:Path` (in Docker: `samples/perfume-shop/knowledge`) | Content hash |
| `uploads` | Markdown files uploaded through the UI or `POST /api/t/{tenantId}/knowledge/documents` (.md only, ≤ 1 MB, same name replaces), stored in `knowledge_documents` | Content hash |

**Sync** (`KnowledgeSyncService`, a `knowledge_sync` job):

- Incremental (default): for each source, list all documents; re-chunk and re-embed only new ones, ones with a new version, or ones embedded with another model; remove chunks of documents no longer listed. Full (`{"full": true}`, *Full re-index* in the UI) re-embeds everything.
- Chunks have deterministic ids; new chunks are upserted first and leftovers trimmed after, so a document never disappears from search during a sync.
- Triggers: API startup (one instance, via a named lock), the daily `knowledge-sync-cron` container (default 03:00 UTC), *Sync now* in the UI, and every upload or delete. A sync is not queued if one is already waiting.
- Results per source (seen, changed, deleted, chunks, last error) are in `sync_state` and `GET /api/t/{tenantId}/knowledge/status`.

**Chunking and embeddings.** `TextChunker` packs sections into chunks of up to 2,400 characters with 300 characters of overlap; each chunk is embedded with its title and heading path in front. `Embeddings:Provider` is Voyage by default (`voyage-3.5`, 1024 dimensions) or Ollama (`bge-m3`). Changing the model's dimensions updates the vector index at startup, and the next sync re-embeds everything.

**Search** (`KnowledgeSearchService`): vector search and Atlas full-text search (20 candidates each) run in parallel, are merged by reciprocal rank fusion, and, when a Voyage key is set, reranked with `rerank-2.5` to the top 5 above a minimum relevance of 0.3. Without reranking the top 5 fused hits are used. Query embeddings are cached for 30 days in `embedding_cache`.

## Background work

All slow or retryable work runs in background services inside the API process, coordinated through MongoDB, so several API instances can run without double work.

| Service | What it does | Coordination | Timing |
| --- | --- | --- | --- |
| `DraftWorker` | Claims a conversation whose draft is due and generates the draft | `findOneAndUpdate` claim; lock of 1 min renewed every 20 s; save checks lock ownership | Polls every 1 s |
| `JobWorker` | Runs queued jobs: `send_reply`, `describe_image`, `knowledge_sync` | Claim lock of 1 min, then handler timeout + 30 s; expired locks are reclaimed | Polls every 1 s when idle |
| `KnowledgeStartupSync` | Queues an incremental knowledge sync | Named lock in `locks` (5 min) | At startup |
| `knowledge-sync-cron` (container) | Lists `GET /api/tenants`, then calls `POST /api/t/{id}/knowledge/sync` for each | One call and one job per tenant | `KNOWLEDGE_SYNC_CRON` (03:00 daily) |
| `MongoIndexInitializer` | Creates indexes, TTLs and search indexes | Idempotent | At startup |
| `InboxChangeNotifier` | Pushes inbox changes to the UI over SignalR | MongoDB change stream with resume token | Continuous |
| Telegram / Viber webhook registrars | Register the webhook URL with Telegram and Viber | Viber retries with backoff (5 s to 5 min) | At startup |

**Jobs.**

| Job | Timeout | Attempts | When it goes dead |
| --- | --- | --- | --- |
| `send_reply` | 60 s | 5 | The message is marked Failed |
| `describe_image` | 60 s | 3 | The attachment is marked Failed |
| `knowledge_sync` | 30 min | 3 | Error stays in `sync_state` |

A failed job is retried after 5 s × 2^(attempt − 1), capped at 10 minutes. After the last attempt, or on a permanent error such as a closed reply window, the job becomes **dead**. Dead jobs trigger the *Dead job* alert in Grafana and can be retried from the Jobs page (`POST /api/t/{tenantId}/jobs/{id}/retry`).

```mermaid
stateDiagram-v2
  [*] --> Pending: enqueued (same transaction as the message)
  Pending --> Running: JobWorker locks it
  Running --> Done: handler succeeded
  Running --> Pending: failed, retry after backoff
  Running --> Dead: attempts used up or permanent error
  Dead --> Pending: retried by an operator
  Done --> [*]: removed after 7 days
```

A draft that was being written when an operator replied or the customer wrote again is not shown: if the newer message is seen before the Sonnet call, nothing is saved; if after, the draft is saved as Obsolete. Either way the new message set a new due time, so the conversation gets a fresh draft.

## Channels

Every channel is an adapter (`src/backend/SupportHub.Integrations/<name>`) that turns the provider's events into one inbound message shape, downloads media and sends replies back; the rest of the app does not know which channel it is.

| Channel | Receives | Verified by | Sends | Notes |
| --- | --- | --- | --- | --- |
| Telegram | `POST /webhooks/{tenantId}/telegram` | `X-Telegram-Bot-Api-Secret-Token` header | Bot API | Webhook registered at startup ([ADR 0012](../specs/decisions/0012-telegram-webhook-only.md)) |
| WhatsApp | `GET`/`POST /webhooks/meta/whatsapp` (shared, routed by phone number id) | `X-Hub-Signature-256` with the Meta app secret of each routed tenant | Graph API | 24-hour window, templates |
| Instagram | `GET`/`POST /webhooks/meta/instagram` (shared, routed by account id) | `X-Hub-Signature-256` with the Meta app secret of each routed tenant | Graph API | 24-hour / 7-day window |
| Viber | `POST /webhooks/{tenantId}/viber` | `X-Viber-Content-Signature` with the auth token | Viber REST API | Webhook registered at startup |
| Simulator | `POST /api/t/{tenantId}/simulator/messages` | — | Stored only | For demos and tests without real accounts |

Meta webhooks answer the GET verification handshake with the verify token. Duplicate deliveries are detected by the provider's message id (and a unique index) and ignored. Locally, Meta, Telegram and Viber reach the API through a Cloudflare quick tunnel; `scripts/dev/start-local.ps1` re-points the webhooks at each new URL.

## API and real-time updates

| Group | Endpoints (all tenant ones under `/api/t/{tenantId}`) |
| --- | --- |
| Conversations | `GET …/conversations`, `/{id}`, `/{id}/messages`, `/{id}/draft`; `POST /{id}/messages`, `/{id}/messages/template`, `/{id}/read`, `/{id}/status`, `/{id}/drafts/regenerate` |
| Drafts | `POST …/drafts/{id}/approve`, `/{id}/reject` |
| Media and templates | `GET …/messages/{id}/attachments/{index}/image`, `GET …/channels/whatsapp/templates` |
| Knowledge | `GET …/knowledge/status`, `POST …/knowledge/sync`, `GET …/knowledge/search`; documents: `GET`/`POST …/knowledge/documents`, `GET /{id}/content`, `DELETE /{id}` |
| System | `GET /health`, `GET …/system/status` (channels, models, embeddings, sources), `GET …/jobs`, `POST …/jobs/{id}/retry` |
| Tenants | `GET /api/tenants`, `GET /api/tenants/{id}/icon` |
| Sign-in | `GET /auth/login`, `/signin-google` (Google), `POST /auth/refresh`, `POST /auth/logout`, `GET /api/me`; SuperAdmin: `GET`/`DELETE /api/auth/sessions` |
| Webhooks and simulator | See [Channels](#channels) |

The OpenAPI document is generated by the build into `specs/capabilities/api/openapi.json`, and the UI's typed client (`src/frontend/src/api/schema.ts`) is generated from it. The UI gets live updates from the tenant's SignalR hub `/hubs/t/{tenantId}/inbox`: `InboxChangeNotifier` reads a MongoDB change stream per tenant on conversations, messages and drafts and tells that tenant's clients what changed, so no backplane is needed with several instances.

- REST endpoints: [`specs/capabilities/api/spec.md`](../specs/capabilities/api/spec.md).
- Machine-readable contract: [`specs/capabilities/api/openapi.json`](../specs/capabilities/api/openapi.json),
  **regenerated on every build** — a diff in it is an API change. Served at runtime on `/openapi/v1.json`.
- Sign-in: every API call except the sign-in endpoints needs `Authorization: Bearer <access token>`
  ([auth.md](auth.md)). Anonymous: `/health`, `/webhooks/**`, the sign-in endpoints and the UI's static files; 401
  without a valid token, 403 for a role or tenant the user doesn't have.
- SignalR event: `inboxChanged { entity, id, conversationId }`.
- Errors are RFC 7807 problem details; ids must be 24-hex ObjectIds (otherwise 404).

## Data model

Everything lives in one MongoDB database; no other database is used.

| Collection | Holds | Notable indexes | Kept |
| --- | --- | --- | --- |
| `contacts` | One customer per channel identity: name, channel id | unique `identities.channel + externalId` | Forever |
| `conversations` | One thread per contact: status, last message preview, unread count, reply window, draft due time, draft lock, last draft error, trace context (`draftTraceParent`) | unique `channel + externalChatId`; `status + lastMessageAt` | Forever |
| `messages` | Inbound and outbound messages, attachments with image description status, delivery status (pending, sent, failed) | unique `channel + externalId` (dedupe) | Forever |
| `raw_events` | Original webhook payloads, for debugging and replays | TTL | 90 days |
| `drafts` | AI drafts: text, confidence, needs human, reason, citations, tokens, status | | Forever |
| `jobs` | The job queue: type, payload, status, attempts, next run, lock, trace context (`traceParent` links every attempt to the request that queued it) | TTL on completed | 7 days after done; dead jobs kept |
| `attachment_images` | Prepared customer photos for operators | | 7 days |
| `knowledge_documents` | Uploaded Markdown files (the `uploads` source) | unique `fileName` | Until deleted |
| `knowledge_chunks` | Knowledge chunks with embeddings | search indexes `knowledge_vector`, `knowledge_text` | Replaced at each sync |
| `embedding_cache` | Embeddings of search queries | TTL | 30 days |
| `sync_state` | Last knowledge sync per source | | Forever |
| `locks` | Named locks, such as the startup sync | | Until they expire (checked on acquire) |

Indexes, TTLs and search indexes are created idempotently at startup by `MongoIndexInitializer`. Enums are stored as strings, fields in camelCase. Transactions need a replica set and search needs `mongot`, which the Atlas Local container provides. There is no migration mechanism: schema changes must stay compatible with existing documents or come with a one-off script.

## Infrastructure

`docker compose up -d --build` starts six containers, with the operator UI at http://localhost:5080.

| Container | Image | Port | Role |
| --- | --- | --- | --- |
| `api` | Built from `src/backend/SupportHub.Api/Dockerfile` (UI build + .NET 10) | 5080 | API, background workers, operator UI; mounts the sample knowledge folder |
| `knowledge-sync-cron` | Built from `docker/knowledge-sync-cron` (Alpine, crond, curl) | — | Calls `POST /api/knowledge/sync` daily (`KNOWLEDGE_SYNC_CRON`, default `0 3 * * *`, in `KNOWLEDGE_SYNC_TZ`) |
| `mongodb` | MongoDB Atlas Local | 27017 | All data, vector and full-text search, transactions |
| `elasticsearch` | Elasticsearch 9 | 9200 (localhost only) | Logs (ECS, written directly by Serilog), 15 days |
| `tempo` | Grafana Tempo | 3200, 4317 (localhost only) | Traces over OTLP (webhooks and non-GET API calls), 5 days |
| `grafana` | Grafana | 3000 (localhost only) | 6 dashboards, a playlist, and alerts: dead job, drafts failing, real-time inbox broken, error spike |

Outside Docker: the **Anthropic API** (drafts, query rewrite, image descriptions), **Voyage** (embeddings and reranking; or **Ollama** on the host for embeddings), **Confluence Cloud** when configured, and a **Cloudflare tunnel** so Meta, Telegram and Viber can reach a local API. See [observability-guide.md](observability-guide.md), [rag-and-reranking.md](rag-and-reranking.md) and [llm-usage.md](llm-usage.md) for details.

**Configuration and secrets.** Settings are in `appsettings.yaml`; secrets never are. An API started with `dotnet run` reads .NET user secrets (`Section:Key`); containers read `.env` (`Section__Key`, template `.env.example`). Tenant settings are per tenant (`Tenants__<id>__Anthropic__ApiKey`, `…__Voyage__ApiKey`, `…__Meta__AppSecret`, channel tokens, Confluence credentials); the `ALERT_*` mail settings are global.

**Running.** `docker compose up -d --build` for everything, `./scripts/dev/start-local.ps1` for the local stack with tunnel and webhooks, or `dotnet run --project src/backend/SupportHub.Api` with only the data containers up. Tests: `dotnet test --solution SupportHub.slnx` and `npm test` in `src/frontend`. There is no production deployment yet.

## Sign-in and roles

Staff sign in with Google on `localhost` only (never through the tunnel); users and their roles per tenant (`Operator`, `TenantAdmin`, plus `SuperAdmins`) are listed in `appsettings.yaml` under `Auth` ([ADR 0015](../specs/decisions/0015-google-sign-in-and-config-roles.md), [auth spec](../specs/capabilities/auth/spec.md)). After the Google callback the API starts a session in `supporthub_auth` and sets a refresh token as an HttpOnly, `SameSite=Strict`, `Path=/auth` cookie; `POST /auth/refresh` rotates it and returns a 15-minute access token that the UI keeps in memory and sends as `Authorization: Bearer` (SignalR: `?access_token=` on `/hubs` only). Every request checks the token against the store and the roles against the configuration, so a revoked session or a removed user is cut off at once. A `SignedIn` fallback policy covers every endpoint except `/health`, webhooks, `/auth/*` and the UI files; tenant endpoints and the hub use `TenantOperator` / `TenantAdmin` for the route's tenant. The knowledge-sync cron container uses a service token (`Auth:ServiceToken`) that may only list tenants and queue a knowledge sync.

## Multi-tenancy

One app serves several shops (`perfume`, `bags`; [ADR 0014](../specs/decisions/0014-multi-tenancy.md), `specs/capabilities/tenancy/`): an ambient tenant context, a MongoDB database per tenant, the tenant id in the URL path, per-tenant settings, channels, knowledge and prompts. How it works: [multi-tenancy.md](multi-tenancy.md).

## Known gaps

- Users and roles change only with a config edit and restart; there is no operator assignment per conversation.
- One region, one MongoDB node. Backups are daily `mongodump` archives on the same machine ([backups.md](backups.md)); nothing is copied off it.
- No database migration mechanism.
- Reranking is off unless a Voyage key is set.
- Personal data masking misses names, addresses and local phone numbers.
- Confluence changes appear only after the next sync (nightly or *Sync now*); there is no webhook yet.
- Prometheus holds MongoDB load metrics only (90 days, [ADR 0017](../specs/decisions/0017-prometheus-metrics-over-otlp.md)); request, AI and business metrics are still to come ([the Prometheus plan](prometheus-plan.md)).
- The local setup depends on a Cloudflare quick tunnel whose URL changes on every restart, so webhooks must be re-pointed (`start-local.ps1` does it).
- WhatsApp and Viber haven't been tried against live accounts yet (smoke case TC-CHN-028; Viber webhook registration
  TC-CHN-041). Instagram (Unified-login token) passed live end to end on 2026-11-30: DMs arrive with the sender's
  profile and approved replies are delivered (TC-CHN-036).
  Media isn't downloaded, delivery/read receipts aren't shown, and templates support body parameters only.
- Many requirements are marked `planned` in `test-cases/` (integration tests for drafts, jobs, sync).
- Readiness checks MongoDB only (not Elasticsearch, Tempo or the AI providers). Prometheus holds MongoDB load metrics
  for 90 days, but the *Performance* dashboard (Claude and Ollama timings) still comes from TraceQL metrics over the
  last 5 days of traces. Moving it to Prometheus would need span metrics or app metrics for those calls. MongoDB
  server-side metrics (from `serverStatus`: cache, locks, opcounters) are not collected; the metrics are what the API
  sees as a client.
- Model names in configuration should be checked against the Anthropic model list before production.
