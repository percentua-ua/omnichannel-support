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
- [Run everything locally (step by step)](#run-everything-locally-step-by-step)
- [Docker Compose (full stack)](#docker-compose-full-stack)
- [Observability (logs, traces, dashboards, alerts)](#observability-logs-traces-dashboards-alerts)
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
| WhatsApp (Cloud API), Instagram, Viber | done, incl. 24-hour window, WhatsApp templates and Instagram human agent tag — [`specs/capabilities/channels`](specs/capabilities/channels/spec.md); Instagram works live (DMs in, replies out), the others are not yet tried against live accounts |
| Observability: logs, traces, Seq dashboards, email alerts | done — [ADR 0008](specs/decisions/0008-opentelemetry-logs.md), [ADR 0009](specs/decisions/0009-tracing-and-provisioned-dashboards.md), see [Observability](#observability-logs-traces-dashboards-alerts) |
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
                    │ DraftWorker ─► DraftService ─► KnowledgeSearchService ─────┼── Voyage or Ollama (embeddings), Voyage (rerank)
                    │ JobWorker  ─► send_reply / knowledge_sync handlers         │
                    │ KnowledgeSyncScheduler ─► KnowledgeSyncService ◄───────────┼── Markdown folder / Confluence
                    │ TelegramPollingService   InboxChangeNotifier (change stream)│
                    └───────────────────────────────┬────────────────────────────┘
                                                    ▼
                               MongoDB 8.3+ (mongod + mongot, replica set)
```

Logs and traces leave the API over OTLP/gRPC to an OpenTelemetry Collector, which forwards them to Seq; Seq's
dashboards and alerts are provisioned from files ([Observability](#observability-logs-traces-dashboards-alerts)).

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
   - calls Claude (`Anthropic:Model`) with a structured-output JSON schema → answer, cited source ids, confidence,
     `needs_human`, reason, language;
   - stores the draft (older pending drafts become `Superseded`).
4. **Review.** The agent approves (as-is or edited), rejects, or regenerates. Approving or a manual reply creates
   an outbound message + a `send_reply` job in one transaction.
5. **Delivery.** `JobWorker` runs `send_reply` through the channel adapter (Telegram splits > 4096 characters),
   retries with exponential backoff, and marks the message `Sent` or finally `Failed`.
6. **Realtime.** A MongoDB change stream on conversations, messages and drafts pushes `inboxChanged` to UI clients.
7. **Telemetry.** Every step logs with `ConversationId`. Steps 1–3 form one trace and steps 4–5 another: the trace
   context is stored with the conversation and the job, so the background workers continue it
   ([Observability](#observability-logs-traces-dashboards-alerts)).

The AI's behaviour rules (grounding, escalation, tone, safety) are specified in
[`specs/capabilities/assistant-rules`](specs/capabilities/assistant-rules/spec.md) and implemented in `Ai/DraftPrompts.cs`.

## Repository layout

```
src/
  SupportHub.Core/              domain, contracts, pure logic
  SupportHub.Infrastructure/    Mongo/ Inbox/ Ai/ Knowledge/ Channels/ Jobs/ Coordination/ Observability/
  SupportHub.Api/               Endpoints/ Realtime/ Observability/ Program.cs
tests/
  SupportHub.UnitTests/         pure logic + spec coverage check
  SupportHub.IntegrationTests/  real MongoDB (Testcontainers)
  SupportHub.ApiTests/          HTTP pipeline (WebApplicationFactory), no database
web/                            admin UI: React 19, Vite, Tailwind + shadcn/ui, TanStack Query, SignalR
specs/                          product context, capability specs, decisions (ADRs), templates
test-cases/                     TestRail-style cases + suites (smoke, regression, evals)
samples/perfume-shop/           demo knowledge base, test conversations, simulate.ps1
.cursor/rules, .cursor/commands agent rules and /new-spec, /implement-spec, /verify-spec
docker/otel-collector/          Collector config: OTLP in, logs + traces out to Seq
docker/seq/                     setup.sh (email channel + import) and templates/ (dashboards, signals, alerts)
docker-compose.yml              full local stack: MongoDB, API, UI, Collector, Seq, seq-setup
.env.example                    settings for the Docker stack (copy to .env, never commit it)
```

## Getting started

**Fast path (all in Docker):** see [Docker Compose](#docker-compose-full-stack).

**Everything incl. Ollama, admin UI and live Instagram:** see [Run everything locally](#run-everything-locally-step-by-step).

**Local dev (API/UI on the host):** prerequisites — .NET SDK 10.0.400+, Docker (for MongoDB), Node 22+,
PowerShell 7 (sample script). Optional: Anthropic and Voyage API keys (or [Ollama](#local-ollama-setup) for free local embeddings), Telegram bot token from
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

## Run everything locally (step by step)

The full stack on one Windows machine: MongoDB in Docker, the API and admin UI on the host, free local embeddings
with Ollama, Claude for drafts and, optionally, a live Instagram account through a tunnel. Secrets live in
.NET user secrets (`%APPDATA%\Microsoft\UserSecrets\supporthub-api\secrets.json`), never in the repo.

**Prerequisites:** .NET SDK 10.0.400+, Docker Desktop, [Ollama](#local-ollama-setup) with `bge-m3`. For the admin
UI either Node 22+ or Docker (step 4). For Instagram also `cloudflared` (`winget install Cloudflare.cloudflared`).

### 1. Start MongoDB

```powershell
docker compose up -d mongodb
```

If `localhost:27017` is already taken on your machine (for example by a MongoDB in WSL), publish the container on
another port with a local, untracked `docker-compose.override.yml` and point the API at it:

```yaml
services:
  mongodb:
    ports:
      - "127.0.0.1:27018:27017"
```

```powershell
docker compose up -d mongodb
dotnet user-secrets set "Mongo:ConnectionString" "mongodb://admin:supporthub-dev@localhost:27018/?directConnection=true&authSource=admin" --project src/SupportHub.Api
```

### 2. Make sure Ollama is running

```powershell
ollama list            # bge-m3 must be listed; otherwise: ollama pull bge-m3
```

### 3. Configure the API (once)

```powershell
cd src/SupportHub.Api
dotnet user-secrets set "Embeddings:Provider" "Ollama"
dotnet user-secrets set "Anthropic:ApiKey" "<Anthropic API key>"
# Instagram (optional, see step 7)
dotnet user-secrets set "Instagram:AccessToken" "<system-user token>"
dotnet user-secrets set "Instagram:AccountId" "<Instagram account id>"
dotnet user-secrets set "Meta:AppSecret" "<Meta app secret>"
dotnet user-secrets set "Meta:VerifyToken" "<any random string>"
dotnet user-secrets list   # check what is set
```

### 4. Build the admin UI (once, and after changes under `web/`)

The API serves the built UI from `src/SupportHub.Api/wwwroot`. With Node 22+:

```powershell
cd web
npm ci
npm run build
```

Without Node 22 (for example an older Node on the machine), build in a container from the repo root:

```powershell
docker run --rm -v "${PWD}:/repo" -v /repo/web/node_modules -w /repo/web node:22-alpine sh -c "npm ci && npx vite build"
```

### 5. Run the API

```powershell
cd src/SupportHub.Api
dotnet run
```

Open **http://localhost:5080**: the admin UI (inbox, drafts, knowledge). `GET /api/system/status` should show
embeddings `bge-m3` and AI enabled. On startup the sample knowledge base is synced; after that every 2 minutes in
Development (Knowledge page → *Sync now* / *Full re-index*, or `POST /api/knowledge/sync` with `{"full": false}`).

### 6. Try it without any messenger

Use **Simulate customer** at the top of the inbox, or `./samples/perfume-shop/simulate.ps1`. A draft appears about
5 seconds after the last message; approve, edit or reject it in the conversation view. Test questions and
expected answers: [`samples/perfume-shop/test-conversations.md`](samples/perfume-shop/test-conversations.md).

### 7. Live Instagram (optional)

Meta must reach your machine over HTTPS, so start a tunnel in a second terminal (keep it running):

```powershell
cloudflared tunnel --url http://localhost:5080
```

It prints a `https://<random>.trycloudflare.com` address; the address changes on every start. Then in the Meta app
(*Use cases → Instagram API → API setup with Unified login*):

1. **Configure webhooks:** callback `https://<random>.trycloudflare.com/webhooks/instagram`, verify token = the
   `Meta:VerifyToken` you set → *Verify and save*. Subscribe the `messages` and `messaging_postbacks` fields.
2. **Generate access tokens:** the Instagram account has *Webhook Subscription* on.
3. While the app is unpublished, Meta only delivers DMs from accounts with a role on the app: add the sending
   account under *App roles → Roles* as **Instagram Tester** and accept the invite in Instagram
   (*Settings → Website permissions → Apps and websites → Tester invitations*).
4. In the Instagram app of the business account: *Messages and story replies → Message controls → Connected
   tools → Allow access to messages*.

DM the business account; the conversation shows up in the inbox, the draft a few seconds later. Approving a draft
sends the reply to the real customer.

> While the tunnel runs, anyone with its URL can reach the API, which has no login yet. Stop the tunnel when done.

**No DMs arriving?** Almost always the callback, not the token:

- The quick-tunnel address changes on every `cloudflared` start; update the callback in the Meta app each time
  (a named Cloudflare tunnel with a fixed hostname avoids this). Meta stops retrying, and may disable the
  subscription, after the callback fails for a while; DMs sent meanwhile are not delivered later.
- Check what Meta has saved: `GET https://graph.facebook.com/v24.0/<app-id>/subscriptions?access_token=<app-id>|<app-secret>`
  shows the callback URL and fields; `GET /<instagram-account-id>/subscribed_apps` (with the page/system-user token)
  shows the account subscription.
- `curl https://<tunnel>/health` must answer `{"status":"ok"}`.
- A single `The SSL connection could not be established` on sending is a network blip: the job retries after 5 s
  (visible as attempt 2 in the *Delivery* dashboard).

### 8. Stop

`Ctrl+C` in the API and tunnel terminals, then `docker compose stop mongodb` (data is kept; `docker compose down -v`
wipes it).

## Docker Compose (full stack)

Starts MongoDB (with search), the API, the admin UI, the OpenTelemetry Collector, Seq, and a one-shot `seq-setup`
that loads the Seq dashboards and alerts (and the email channel, when configured).
If MongoDB is already up from a previous `docker compose up`, Compose reuses it.

```powershell
# Optional secrets for the API container
copy .env.example .env
# edit .env → Anthropic__ApiKey, Voyage__ApiKey or Embeddings__Provider=Ollama;
# optionally Instagram__*/Meta__* (live Instagram) and SEQ_* (alert emails)

docker compose up -d --build
```

| Service | URL |
| --- | --- |
| Admin UI + API | http://localhost:5080 (`GET /health`); the API image includes the built UI; the Instagram tunnel points here too |
| UI (standalone nginx) | http://localhost:5173, same UI, proxies `/api` and `/hubs` to the API |
| Seq (logs, traces, dashboards) | http://localhost:5341 |
| OTLP gRPC | `localhost:4317` (Collector; API exports here) |
| MongoDB | `localhost:27017` (user `admin` / password `supporthub-dev`) |
| `seq-setup` | runs once and exits (`docker compose logs seq-setup`) |

The containers don't read `dotnet user-secrets`; everything comes from `.env` with `__` instead of `:` in key names
(`Instagram:AccessToken` → `Instagram__AccessToken`). After changing `.env`, recreate what uses it:
`docker compose up -d api` or `docker compose up seq-setup`.

Sample knowledge is mounted from `samples/perfume-shop/knowledge`. Simulator is enabled.
The API sends structured logs and traces over **OTLP/gRPC** to the Collector, which forwards them to Seq
([ADR 0008](specs/decisions/0008-opentelemetry-logs.md), [ADR 0009](specs/decisions/0009-tracing-and-provisioned-dashboards.md)).
See [Observability](#observability-logs-traces-dashboards-alerts) for how to follow one conversation.

```powershell
docker compose logs -f api
docker compose down          # stop stack (volumes kept)
docker compose down -v       # stop and wipe Mongo + Seq data
```

Infrastructure only (host-run API/UI):

```powershell
docker compose up -d mongodb otel-collector seq seq-setup
```

When the API runs on the host, `appsettings.Development.json` sets
`OTEL_EXPORTER_OTLP_ENDPOINT=http://localhost:4317`. Leave the variable unset to keep console-only logs.

## Observability (logs, traces, dashboards, alerts)

Why: failures in this system are quiet. A webhook that stops receiving, a reply that never leaves or drafts that keep
failing look like "no customers wrote" until someone complains. The alerts catch those, the dashboards show trends
(retries, draft confidence, needs-human rate) before they turn into outages, and traces turn "what happened to this
message?" into one search.

```
SupportHub.Api ──OTLP/gRPC :4317──► OpenTelemetry Collector ──OTLP/HTTP──► Seq :5341 ──SMTP──► alert emails
  logs (ILogger) + traces                (batching; docker/otel-collector)      ▲
                                                                     seq-setup ─┘ dashboards, signals, alerts, email channel
```

Export is on whenever `OTEL_EXPORTER_OTLP_ENDPOINT` is set. Traced: webhooks, non-GET `/api` calls, outgoing HTTP
calls (Meta, Telegram, Viber, Anthropic, Voyage, Ollama) and the app's own spans (`inbox.ingest`, `draft.generate`,
`job <type>`). Logs written inside a span carry its trace id.

**Following one conversation.** Every draft, reply and job log carries `ConversationId`; in Seq search
`ConversationId = '<id>'`. Each conversation produces two kinds of trace, both visible from those log lines
(*Trace* link on an event):

| Trace | Spans |
| --- | --- |
| Customer message → draft | `POST /webhooks/<channel>` → `inbox.ingest` → `draft.generate` → embeddings call, `chat claude-haiku-4-5` (query rewrite), `chat claude-sonnet-5-5` (draft) |
| Agent approval → delivery | `POST /api/drafts/{id}/approve` → `job send_reply` (one span per attempt) → call to the channel API |

The background steps join the right trace because the trace context is stored with the work in MongoDB
(`conversations.draftTraceParent`, `jobs.traceParent`; `/api/jobs` shows it). GET calls and health checks are not traced.

**Claude token usage and cost.** Every Claude call logs `Claude {AiOperation} call to {Model} used … tokens`
(`AiOperation` = `query_rewrite` or `draft`, plus `InputTokens`, `OutputTokens`, `CacheReadTokens`,
`CacheWriteTokens`, and the conversation's `ConversationId`) and is a `chat <model>` span with the OpenTelemetry GenAI
attributes (`gen_ai.usage.input_tokens`, …). The *AI usage* dashboard charts tokens by model and purpose and an
estimated USD cost. The prices are written into its queries (Sonnet 5.5: $2 input / $10 output / $0.10 cache read /
$2.50 cache write per 1M tokens; Haiku 4.5: $1 / $5), so update the template when prices or models change. Measured on
the sample shop: about 3.3K input and 300 output tokens per draft, roughly 1.2 cents; input is most of the bill, the
query rewrite about 1%. `drafts.usage` in MongoDB still holds the draft call's usage only.

Daily and monthly cost tables are saved queries: in Seq open **Events**, then the **Queries** tab on the right
(under *+ more*), and pick *SupportHub · AI cost per day*, *… per month* or *… per day by model*. Set the time range
(e.g. *Last 90d*) before running them. They cover calls logged since this tracking was added.

**Dashboards and alerts are files.** `docker/seq/templates` holds the Seq signals, dashboards (*Overview*,
*Delivery*, *AI drafts*, *AI usage*, *Knowledge sync*) and alerts (*Dead job*, *Draft generation failing*, *Inbox realtime broken*,
*Error spike*). `seq-setup` imports them on `docker compose up` and updates the same items on every run. To change one,
edit it in Seq, export it and commit the file, then re-run the import:

```powershell
docker run --rm --network omnichannel-support_default -v "${PWD}/docker/seq/templates:/out" datalust/seqcli:2026.1 template export -o /out -s http://seq
docker compose up seq-setup
```

The export also writes Seq's built-in items; keep only the `SupportHub ·` files.

**Alert emails.** With `SEQ_ALERT_EMAIL_TO` and `SEQ_SMTP_*` set in `.env` (see `.env.example`), `seq-setup` installs
Seq's SMTP app, creates the *SupportHub email alerts* channel and connects every alert to it; each alert then emails at
most once per 15 minutes, with the matching events and links back to Seq (`SEQ_PUBLIC_URL`, default
`http://localhost:5341`). For Gmail use `smtp.gmail.com`, port 587, `RequireTls` (STARTTLS), and an
[app password](https://myaccount.google.com/apppasswords), not the account password. Without these settings the
alerts only show their state in Seq. Apply changes with `docker compose up seq-setup`.

## Local Ollama setup

Ollama gives free, local embeddings ([ADR 0006](specs/decisions/0006-ollama-local-embeddings.md)). It runs on
the host, not in Docker Compose; the API container reaches it at `http://host.docker.internal:11434/`.

**Install (Windows)** and pull the multilingual model (UA/RU/EN):

```powershell
winget install Ollama.Ollama
ollama pull bge-m3
```

Or download: https://ollama.com/download/windows. Ollama starts in the background on `http://localhost:11434`.

| Model | Approx. size | Dims | Notes |
| --- | --- | --- | --- |
| `bge-m3` | ~1.2 GB | 1024 | default; multilingual, same size as `voyage-3.5` |
| `nomic-embed-text` | ~274 MB | 768 | mostly English; set `Ollama:Dimensions` to 768 |

**Use it in the app**

```powershell
cd src/SupportHub.Api
dotnet user-secrets set "Embeddings:Provider" "Ollama"
dotnet run
```

With Docker Compose, set `Embeddings__Provider=Ollama` in `.env`. Then sync: `POST /api/knowledge/sync` with
`{ "full": true }` (switching provider changes the model name, so every document is re-embedded anyway).

- Reranking still needs `Voyage:ApiKey`; without it results are returned in rank-fusion order.
- A model with a different vector size needs a matching `Ollama:Dimensions`; the `knowledge_vector` index is
  updated at the next startup.
- The first request after ~5 minutes idle loads the model (a few seconds).

**Test Ollama directly**

```powershell
curl http://localhost:11434/api/embed -d "{\"model\":\"bge-m3\",\"input\":\"test\"}"
```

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
| `Instagram` | `AccessToken`, `AccountId`, `GraphHost` (`graph.facebook.com`; `graph.instagram.com` for Instagram-login tokens) | enabled when token and account id are set; webhook `/webhooks/instagram` |
| `Viber` | `AuthToken`, `SenderName` (`Support`), `WebhookUrl` | enabled with a token; the webhook URL is registered at startup |
| `Anthropic` | `ApiKey`, `Model` (`claude-sonnet-5-5`), `FastModel` (`claude-haiku-4-5`), `MaxTokens` (8000, includes thinking) | drafts disabled without key |
| `Embeddings` | `Provider` (`Voyage`/`Ollama`) | which service embeds chunks and queries |
| `Voyage` | `ApiKey`, `EmbeddingModel` (`voyage-3.5`), `Dimensions` (1024), `RerankModel` (`rerank-2.5`), `MinRelevance` (0.3) | with the Voyage provider, search is disabled without key; reranking always needs the key |
| `Ollama` | `BaseUrl` (`http://localhost:11434/`), `EmbeddingModel` (`bge-m3`), `Dimensions` (1024), `BatchSize` (32) | used when `Embeddings:Provider` is `Ollama`; no key |
| `Knowledge` | `SyncInterval` (15 min; 2 min in Development) | |
| `MarkdownKnowledge` | `Path`, `BaseUrl` | enabled when `Path` is set |
| `Confluence` | `BaseUrl`, `Email`, `ApiToken`, `SpaceKeys` | enabled when configured |
| `Simulator` | `Enabled` | Development only |
| `OTEL_EXPORTER_OTLP_ENDPOINT`, `OTEL_SERVICE_NAME` | e.g. `http://localhost:4317`, `SupportHub` | logs + traces export; unset = console only |

Docker-only settings in `.env` (read by Compose, not by the API): `SEQ_ALERT_EMAIL_TO`, `SEQ_SMTP_HOST`,
`SEQ_SMTP_PORT` (587), `SEQ_SMTP_SECURITY` (`RequireTls`), `SEQ_SMTP_USERNAME`, `SEQ_SMTP_PASSWORD`, `SEQ_SMTP_FROM`
and `SEQ_PUBLIC_URL` — see [Alert emails](#observability-logs-traces-dashboards-alerts) and `.env.example`.

Every integration is optional (NFR-005): missing configuration disables the feature instead of failing startup.

## Knowledge base (RAG)

**Sources** implement `IKnowledgeSource` (list documents with versions, load heading-scoped sections):

- **Markdown folder** — every `*.md` under `MarkdownKnowledge:Path`; first `# H1` is the title; version is a content
  hash. Best kept in git so changes are reviewed ([ADR 0005](specs/decisions/0005-markdown-knowledge-source.md)).
- **Confluence Cloud** — pages of `Confluence:SpaceKeys` via REST API v2; storage XHTML converted to sections.

**Sync** (startup + every `SyncInterval`, one at a time via a lease): changed documents are chunked
(≤ 2,400 characters, ~300 overlap), embedded with the configured provider (Voyage or Ollama) and upserted with deterministic ids; removed documents
are deleted. State per source is in `sync_state`.

**Search** (per draft):

```
question ─► embedding (cached 30 days)
   ├─► $vectorSearch  knowledge_vector  (cosine, 200 candidates → 20)
   └─► $search        knowledge_text    (title + text → 20)
         └─► reciprocal rank fusion (k = 60) ─► Voyage rerank* ─► drop < 0.3 ─► top 5 to Claude
```

\* only with `Voyage:ApiKey`; otherwise the fusion order is used.

Vector search needs MongoDB 8.3+ Community with `mongot` (free) or Atlas; the dev image bundles both. Details:
[`specs/capabilities/knowledge/design.md`](specs/capabilities/knowledge/design.md).

## Data model

| Collection | Contents | Notable indexes |
| --- | --- | --- |
| `contacts` | customer identities per channel | unique `identities.channel + externalId` |
| `conversations` | one per channel chat; status, unread, preview, draft scheduling, `draftTraceParent` | unique `channel + externalChatId`; `status + lastMessageAt` |
| `messages` | inbound/outbound messages, delivery status | unique `channel + externalId` (dedupe) |
| `raw_events` | original payloads | TTL 90 days |
| `drafts` | AI drafts, citations, token usage, review outcome | |
| `knowledge_chunks` | chunk text, metadata, embedding | search indexes `knowledge_vector`, `knowledge_text` |
| `sync_state` | per-source sync results | |
| `embedding_cache` | query embeddings | TTL 30 days |
| `jobs` | durable job queue; `traceParent` links every attempt to the request that queued it | TTL 7 days on completed |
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
- **Observability:** point `OTEL_EXPORTER_OTLP_ENDPOINT` at your Collector; only the Collector config changes to swap
  Seq for another backend. Turn Seq authentication on (the Compose file disables it for local use) and give
  `seq-setup` an API key before running it against a shared Seq.
- **Docker image:** `src/SupportHub.Api/Dockerfile` builds from the repo root (`docker compose build api`); it copies
  `.editorconfig` because the analyzer severities live there.
- **Backups:** regular MongoDB backups; knowledge chunks can always be rebuilt with a full re-index
  (`POST /api/knowledge/sync { "full": true }`).

## Security and privacy

- Personal data (emails, phone numbers, card numbers, IBANs) is masked before text is sent to Claude.
- Webhook secrets are compared in constant time.
- Raw payloads expire after 90 days.
- Logs carry ids, not message text (except the simulator's own reply log). Outgoing HTTP calls send a W3C
  `traceparent` header to third parties; it carries no business data.
- Local Seq runs without authentication; `.env` holds API keys and the SMTP app password and is git-ignored.
- No authentication yet: the API and hub must stay on a private network until it is added.

## Known gaps

- No authentication or agent assignment.
- WhatsApp and Viber haven't been tried against live accounts yet (smoke case TC-CHN-028; Viber webhook registration
  TC-CHN-041). Instagram (Unified-login token) passed live end to end on 2026-11-30: DMs arrive with the sender's
  profile and approved replies are delivered (TC-CHN-036).
  Media isn't downloaded, delivery/read receipts aren't shown, and templates support body parameters only.
- Many requirements are marked `planned` in `test-cases/` (integration tests for drafts, jobs, sync).
- OpenTelemetry logs and traces ship to Seq via the Collector (OTLP/gRPC); metrics and dependency health checks are
  not wired yet.
- Model names in configuration should be checked against the Anthropic model list before production.
