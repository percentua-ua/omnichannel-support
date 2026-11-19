# Omnichannel Support Assistant — Plan

Collect messages from Telegram, WhatsApp, Instagram and Viber into one inbox (MongoDB), answer them with RAG over internal knowledge (Confluence first), using Claude. **Draft-first**: AI prepares answers, a human approves; auto-send is enabled later per topic once quality is proven.

## Decisions

| Area | Choice |
|---|---|
| Backend | C# / .NET 10, ASP.NET Core, .NET Aspire (local orchestration + telemetry) |
| Frontend | React + TypeScript + Vite, TanStack Query, shadcn/ui, SignalR client |
| Database | **MongoDB only** — Community Edition 8.3+ (free, SSPL) with `mongot` for Search + Vector Search. See [MongoDB deployment](#mongodb-deployment) |
| Vector store | MongoDB Vector Search (`$vectorSearch`) + MongoDB Search (`$search`) for hybrid |
| Dedupe / locks / debounce | MongoDB (unique indexes, lease documents) — no Redis |
| Background jobs | MongoDB `jobs` collection + change streams — no RabbitMQ (can be added later behind `IJobQueue`) |
| Live UI updates | MongoDB change streams → SignalR (no backplane needed) |
| LLM | Claude via Anthropic API (official C# SDK `Anthropic` NuGet), `claude-sonnet-5-5` for answers, a Haiku model for cheap classification |
| Embeddings | Claude has no embeddings API → **Voyage AI** (`voyage-multilingual` / `voyage-3.5`) or local **bge-m3** via Ollama. Must be multilingual (UA/RU/EN) |
| Reranker | Voyage `rerank-2.5` (or local bge-reranker) |
| Knowledge source | Confluence Cloud REST API v2 (pluggable `IKnowledgeSource`) |
| Telegram | **Bot via Telegram Bot API** (`Telegram.Bot` NuGet), webhook in prod, long polling in dev |
| Reply mode | Draft → human approve/edit → send |

## Channels

| Channel | Integration | Inbound | Constraints |
|---|---|---|---|
| Telegram (bot) | Bot API, `Telegram.Bot` | Webhook (`setWebhook` with `secret_token` → verify `X-Telegram-Bot-Api-Secret-Token`); long polling (`getUpdates`) for local dev without a public URL | Bot can't start a chat — customer must open it / press Start first (use a `t.me/<bot>?start=<source>` deep link on site/emails to track origin). No 24h window. Limits: ~1 msg/s per chat, ~30 msg/s total, 20 msg/min per group. In groups, privacy mode is on by default (bot sees only commands/mentions/replies) — disable via BotFather if group support is needed. Token from @BotFather |
| WhatsApp | WhatsApp Business Cloud API | Webhook (Meta), `X-Hub-Signature-256` | Verified Meta Business; free-form replies only within 24h of last customer msg, otherwise approved templates |
| Instagram | Instagram Messaging API (Meta Graph) | Same Meta app/webhook as WhatsApp | Business/Creator account, 24h window, human-agent tag extends to 7 days |
| Viber | Viber REST Bot API | Webhook, `X-Viber-Content-Signature` | New bots require commercial agreement + paid chats — **confirm early** |

## Architecture

```
Telegram bot / WhatsApp / Instagram / Viber  (webhooks; Telegram long polling in dev)
                       │
                       ▼
        Gateway.Api: verify signature → Channels.* adapter → normalize to InboundMessage
                       │  one Mongo transaction:
                       │    insert raw_events + messages (unique channel+externalId = dedupe)
                       │    upsert conversation, set draftDueAt = now + 5s (debounce)
                       │  return 200 fast
                       ▼
        Ai.Worker (polls conversations where draftDueAt <= now, claims via lease)
          1. classify (Haiku): language, intent, is_question, is_sensitive
          2. rewrite query using last N messages
          3. retrieve: $vectorSearch + $search (hybrid, $rankFusion) → rerank → top 5 chunks
          4. generate (Sonnet, tool-forced JSON): answer, citations, confidence, needs_human
          5. save Draft
                       ▼
        Mongo change stream (messages, drafts) → SignalR → Admin UI: approve / edit / reject
                       ▼
        jobs collection: send_reply → Sender worker → Channels.* outbound → messages(outbound)

        Knowledge.Sync (scheduled job): Confluence → markdown → chunks → embeddings → knowledge_chunks
```

### Background work without a broker

- **`jobs` collection** replaces the queue: `{ type, payload, status: pending|running|done|failed|dead, runAt, attempts, maxAttempts, lockedBy, lockedUntil, lastError }`.
- Workers claim with `findOneAndUpdate({ status: "pending", runAt: { $lte: now } } → status "running", lockedUntil: now+60s)`, sorted by `runAt`.
- Wake-up: change stream on `jobs` for instant pickup + 2s polling as fallback.
- Retries: on failure set `runAt = now + backoff(attempts)`; after `maxAttempts` → `dead` (visible in admin UI, can be retried).
- Crash recovery: jobs with `status: running` and expired `lockedUntil` are reclaimed.
- Writing a message and its job happens **in one transaction** → no outbox pattern needed.
- Behind `IJobQueue`, so RabbitMQ can be plugged in later if volume grows.

### Coordination in MongoDB

| Need | How |
|---|---|
| Dedupe inbound | Unique index `messages(channel, externalId)`; duplicate-key error = already processed |
| Debounce | `conversations.draftDueAt` pushed forward on each inbound message |
| One worker per conversation | Lease fields `lockedBy` / `lockedUntil` on the conversation, claimed atomically |
| Single Telegram poller (dev long polling) | Lease document `leases/_id: "telegram-poller"` renewed every 10s (two pollers get HTTP 409) |
| Outbound rate limits | In-process `System.Threading.RateLimiting` in the single sender worker |
| Live UI across API instances | Each `Gateway.Api` instance watches change streams and pushes to its own SignalR clients |
| Caches | `HybridCache` in memory; `embedding_cache` collection (hash → vector, TTL index) |

Note: TTL indexes delete roughly every 60s — always compare `lockedUntil`/`expiresAt` in queries, use TTL only for cleanup.

### Solution layout

```
src/
  AppHost/                 .NET Aspire host (Mongo atlas-local container, services, web)
  ServiceDefaults/         OpenTelemetry, health checks, resilience
  Core/                    domain models, IChannelAdapter, IKnowledgeSource, IJobQueue, contracts
  Infrastructure/          Mongo repositories, jobs queue, leases, change-stream notifier, index setup
  Gateway.Api/             webhooks + REST API + SignalR hub
  Channels.Telegram/       Bot API webhook handler + long-polling (dev) + sender
  Channels.Meta/           WhatsApp + Instagram (shared webhook, Graph API client)
  Channels.Viber/
  Ai.Worker/               classification, retrieval, Claude generation
  Knowledge.Sync/          Confluence ingestion, chunking, embeddings
web/                       React admin UI
tests/                     unit + integration (Testcontainers with mongodb-atlas-local)
eval/                      golden question set + eval runner
```

## MongoDB deployment

Search and Vector Search are **GA and free in MongoDB Community Edition** (since July 2026, SSPL licence — free for internal use; SSPL only bites if you sell MongoDB itself as a service). They run in a separate process, `mongot` (Lucene-based), next to `mongod`; apps only connect to `mongod`.

| | Version / image | Notes |
|---|---|---|
| Server | **MongoDB 8.3.4+** | 8.2 is end of life and no longer supported as a search source |
| Search process | `mongot` **1.70.1+** | Linux x86_64 / ARM64 only — no native Windows/macOS; use Docker Desktop on Windows |
| Topology | **Replica set required** (standalone `mongod` not supported) | Also gives transactions + change streams, which this design relies on |
| Dev / CI | `mongodb/mongodb-atlas-local:preview` (pin a version tag) | One container with `mongod` + `mongot`, single-node replica set. Dev/test only, not for production |
| Production (self-hosted) | `mongodb/mongodb-community-server` + `mongodb/mongodb-community-search` containers (or Linux tarball, or Kubernetes Operator) | You run 3-node replica set, `mongot` with its own storage, keyfile auth, backups |
| Managed alternative | MongoDB Atlas | Same queries, no ops; paid beyond the free tier |

### Local dev (`docker-compose.yml`)

```yaml
services:
  mongodb:
    image: mongodb/mongodb-atlas-local:preview   # pin e.g. :8.3.x in practice
    hostname: mongodb
    environment:
      - MONGODB_INITDB_ROOT_USERNAME=admin
      - MONGODB_INITDB_ROOT_PASSWORD=change-me
    ports:
      - "27017:27017"
    volumes:
      - db:/data/db
      - configdb:/data/configdb
      - mongot:/data/mongot     # search indexes survive restarts
volumes:
  db:
  configdb:
  mongot:
```

Connection string: `mongodb://admin:change-me@localhost:27017/?directConnection=true`. In Aspire, add the same image via `AddContainer(...)` (the built-in `AddMongoDB` uses the plain image without `mongot`).

### Indexes created at startup (idempotent)

- `knowledge_chunks` vector index: `embedding` (1024 dims, `cosine`, `quantization: scalar`) + `filter` fields `spaceKey`, `labels`, `language`, `source`.
- `knowledge_chunks` search index on `title`, `text` (keyword part of hybrid search).
- Wait until index status is `READY` before serving queries (and in integration tests).
- `mongot` indexes are eventually consistent (~1s lag after writes).

### Optional: automated embedding (preview)

`mongot` can call Voyage AI itself and embed text fields on write/query (`VOYAGE_API_KEY` env). It would remove the embedding step from `Knowledge.Sync`, but it's **preview** — start with our own embedding calls behind `IEmbeddingService` and revisit once GA.

## Data model (MongoDB)

**contacts**
```json
{ "_id": "...", "displayName": "Olena K.", "language": "uk",
  "identities": [ { "channel": "telegram", "externalId": "123456", "username": "olena_k" } ],
  "tags": ["vip"], "createdAt": "...", "updatedAt": "..." }
```
Index: unique `identities.channel + identities.externalId`.

**conversations**
```json
{ "_id": "...", "contactId": "...", "channel": "whatsapp", "externalChatId": "380...",
  "status": "open | waiting_agent | waiting_customer | closed",
  "assignedTo": "userId | null", "lastMessageAt": "...", "lastInboundAt": "...",
  "replyWindowExpiresAt": "... (Meta 24h)", "unreadCount": 2, "summary": "..." }
```
Indexes: `status + lastMessageAt`, unique `channel + externalChatId`.

**messages**
```json
{ "_id": "...", "conversationId": "...", "channel": "telegram", "externalId": "tg:987",
  "direction": "inbound | outbound", "author": { "type": "customer | agent | ai", "id": "..." },
  "text": "...", "attachments": [ { "type": "image", "url": "...", "mime": "..." } ],
  "replyToExternalId": null, "sentAt": "...", "receivedAt": "...",
  "deliveryStatus": "pending | sent | delivered | read | failed", "rawEventId": "..." }
```
Indexes: unique `channel + externalId`, `conversationId + sentAt`.

**raw_events** — untouched payload per inbound event (debug/replay), TTL 30–90 days.

**drafts**
```json
{ "_id": "...", "conversationId": "...", "triggerMessageIds": ["..."],
  "text": "...", "confidence": 0.82, "needsHuman": false, "reason": "...",
  "citations": [ { "chunkId": "...", "title": "Refund policy", "url": "https://...confluence..." } ],
  "status": "pending | approved | edited | rejected | sent | superseded",
  "reviewedBy": null, "finalText": null, "model": "claude-sonnet-5-5",
  "usage": { "inputTokens": 0, "outputTokens": 0, "cacheReadTokens": 0 }, "createdAt": "..." }
```
`edited` vs `approved` + `finalText` diff = training/eval signal.

**knowledge_chunks**
```json
{ "_id": "...", "source": "confluence", "sourceId": "pageId", "spaceKey": "SUP",
  "title": "...", "headingPath": ["Refunds", "International"], "url": "...",
  "text": "...", "embedding": [0.01, ...], "embeddingModel": "voyage-multilingual-2",
  "language": "uk", "labels": ["public-support"], "version": 14, "updatedAt": "..." }
```
Vector index on `embedding` (filter fields: `spaceKey`, `labels`, `language`) + text index on `text` / `title`.

**jobs** — background work queue (see above). Indexes: `status + runAt`, TTL on `completedAt` (7 days).

**leases** — `{ _id: "telegram-poller", owner, expiresAt }` for singleton workers.

**embedding_cache** — `{ _id: sha256(model + text), vector, createdAt }`, TTL 30 days.

**sync_state** — per source/space: last sync cursor, last modified date, errors.
**users** (agents/admins, if not fully in IdP), **audit_log** (who approved/sent what).

## Contracts

### Core interfaces
```csharp
public interface IChannelAdapter
{
    ChannelType Channel { get; }
    Task<SendResult> SendAsync(OutboundMessage message, CancellationToken ct);
}

public interface IKnowledgeSource
{
    string Name { get; }
    IAsyncEnumerable<KnowledgeDocument> GetChangedAsync(DateTimeOffset since, CancellationToken ct);
    IAsyncEnumerable<string> GetDeletedIdsAsync(DateTimeOffset since, CancellationToken ct);
}

public record InboundMessage(
    ChannelType Channel, string ExternalChatId, string ExternalMessageId,
    ContactIdentity From, string? Text, IReadOnlyList<Attachment> Attachments,
    DateTimeOffset SentAt, string RawEventId);
```

### Job types (`jobs` collection)
| Job type | Created by → Processed by |
|---|---|
| `send_reply { draftId \| null, conversationId, text, agentId }` | Gateway.Api (approve / manual reply) → Sender worker |
| `knowledge_sync { source, full }` | Scheduler / Admin UI → Knowledge.Sync |
| `regenerate_draft { conversationId }` | Admin UI → Ai.Worker |

Draft generation itself is driven by `conversations.draftDueAt` (debounce), not by a job per message.
UI events (`messageReceived`, `draftCreated`, status changes) come from change streams, not jobs.

### REST API (Gateway.Api)
```
POST /webhooks/telegram        (verify X-Telegram-Bot-Api-Secret-Token)
POST /webhooks/meta            (GET for hub.challenge verification)
POST /webhooks/viber

GET  /api/conversations?status=&channel=&assignedTo=&cursor=
GET  /api/conversations/{id}
GET  /api/conversations/{id}/messages?before=&limit=
POST /api/conversations/{id}/assign        { userId }
POST /api/conversations/{id}/status        { status }
POST /api/conversations/{id}/messages      { text }            manual reply
POST /api/conversations/{id}/drafts/regenerate

POST /api/drafts/{id}/approve              { finalText? }      approve or edit+send
POST /api/drafts/{id}/reject               { reason }

GET  /api/knowledge/sources
POST /api/knowledge/sync                   { source, full }
GET  /api/knowledge/search?q=              test retrieval from UI

GET  /api/stats?from=&to=                  volumes, approval rate, edit rate, latency
```

### SignalR hub `/hubs/inbox`
Events: `messageReceived`, `draftCreated`, `messageStatusChanged`, `conversationUpdated`.

## RAG details

- **Ingestion**: Confluence storage format → Markdown (keep tables, drop macros/noise) → split by headings, 500–800 tokens, ~15% overlap, prepend `title > heading path` to each chunk before embedding.
- **Scope**: only allow-listed spaces/labels (e.g. `public-support`); never index restricted pages.
- **Incremental sync**: CQL `lastmodified > {cursor}` every 15 min; full rebuild weekly; handle deletes.
- **Retrieval**: hybrid (vector + full-text, reciprocal rank fusion) → top 20 → rerank → top 5, drop below score threshold.
- **Generation with Claude**:
  - System prompt: role, tone per channel, language = customer language, "answer only from provided sources; otherwise set needs_human".
  - Retrieved chunks passed as **document content blocks with citations enabled**, or as tagged `<source id>` blocks.
  - Force a tool (`submit_draft`) with strict JSON schema: `answer`, `citations[]`, `confidence`, `needs_human`, `reason`.
  - **Prompt caching** on system prompt + static policy block (cuts cost/latency).
  - Retries with backoff on 429/529, timeouts, circuit breaker (Polly via ServiceDefaults).
- **Guardrails**: PII masking before sending to Claude (cards, passport numbers, phones where not needed); sensitive intents (complaints, legal, payments) always `needs_human`.
- **Evaluation**: `eval/` with 50–100 real questions + expected answer/source; metrics: retrieval hit@5, answer correctness (LLM-as-judge with Claude), faithfulness to sources; run in CI on prompt/chunking changes.

## Admin UI (React)

1. **Inbox** — list by status/channel, unread, assignment, Meta 24h window countdown.
2. **Conversation** — thread, contact panel, AI draft card with citations (links to Confluence), Approve / Edit & send / Reject / Regenerate.
3. **Knowledge** — sources, sync status/errors, "test a question" retrieval view.
4. **Analytics** — volume per channel, approval vs edit rate, time to first response, top unanswered topics (= gaps in Confluence).
5. **Settings** — channel connections, Telegram bot status (webhook info), auto-send rules (later).
6. **Jobs** — failed/dead jobs with error and a Retry button.

## Cross-cutting

- **Auth**: Entra ID or Keycloak (OIDC), roles `agent`, `admin`, `knowledge-editor`.
- **Secrets**: `dotnet user-secrets` locally, Key Vault in prod. `ANTHROPIC_API_KEY`, `VOYAGE_API_KEY`, Meta tokens, Viber token, Telegram bot token + webhook secret — never in repo or `*.example` files.
- **Idempotency**: unique Mongo index on `messages(channel, externalId)`.
- **Reliability**: message + job written in one transaction, job retries with backoff, `dead` jobs surfaced in UI, per-channel outbound rate limits.
- **Observability**: OpenTelemetry → Aspire dashboard (dev), Grafana/Seq (prod); trace from inbound message → draft → sent; log Claude token usage & cost per conversation.
- **Privacy**: retention policy for messages/raw events, contact data deletion on request, audit log.
- **Deploy**: Docker images, Azure Container Apps or k8s, GitHub Actions CI (build, tests, eval).

## Phases

| # | Scope | Done when |
|---|---|---|
| 1 | Aspire solution, Mongo (atlas-local), core models, jobs/leases, **Telegram bot** (long polling locally, webhook on server), inbox UI, manual reply | Message to the bot appears live in UI and agent can reply |
| 2 | Confluence sync, chunking, Voyage embeddings, vector + text indexes, retrieval test page | Relevant chunks returned for 80%+ of eval questions (hit@5) |
| 3 | Ai.Worker with Claude, drafts with citations, approve/edit/reject flow, eval runner | Drafts generated for every question; edit rate tracked |
| 4 | WhatsApp + Instagram (Meta), then Viber | All channels in one inbox, 24h window handled |
| 5 | Auto-send for high-confidence low-risk intents, analytics, hardening, deploy | Auto-send enabled for selected topics with monitoring |

## Risks / open questions

- **Telegram bot reach**: customers must start the bot themselves — promote it via deep links / QR codes. If customers today write to a person's account, consider **Telegram Business** (bot connected to a Premium account, receives `business_message` updates and replies on its behalf) as a later option.
- **MongoDB self-hosted ops**: you run `mongod` replica set + `mongot` yourself (backups, upgrades, monitoring); Atlas is the managed alternative if that becomes a burden.
- **Viber** commercial terms/cost — confirm before Phase 4.
- **Meta Business verification** can take days–weeks → start in Phase 1.
- **Confluence quality** = answer quality; analytics on "no source found" feeds content gaps back to owners.
- **Data leaving the company**: customer messages go to Anthropic + Voyage — confirm with security/legal; PII masking required.
- Attachments (voice notes, images): out of scope for v1, or transcribe/describe later (Claude handles images).
