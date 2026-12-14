# OmniChannelSupport

OmniChannelSupport is a multi-tenant customer-support inbox with AI-drafted replies. It's primarily for online shops that
handle customer questions on several messengers and want to spend less time on routine answers. Each shop (tenant) has
its own channels, knowledge base and database. The AI drafts the reply, and a person sends it.

[![Watch the demo](docs/media/omnichannelsupport-demo.png)](docs/media/omnichannelsupport-demo.mp4)

*The demo shows how customers can get answers to their Instagram questions using knowledge stored in Confluence. It also covers adding new Markdown files that become available to the AI immediately, answering questions about photos, managing customer sessions, and monitoring everything through Grafana dashboards, logs, and traces.*

- **One inbox for every channel.** Messages from Instagram, WhatsApp, Telegram and Viber arrive in a single
  real-time inbox for each business (tenant).
- **Grounded AI drafts.** For every customer question, the system searches that business's knowledge base (hybrid RAG on
  MongoDB Vector Search, with reranking). Claude then writes a draft reply that cites its sources, or flags the
  question for a human when the knowledge base has no answer.
- **A human decides.** An operator approves, edits or rejects each draft. Nothing reaches a customer without their
  approval.
- **Roles and security.** Staff sign in with Google. Each person gets a role per tenant (SuperAdmin, TenantAdmin or
  Operator), and access can be revoked at once. Every incoming webhook is checked with its channel's own signature or
  secret.
- **Observability.** Logs are stored in Elasticsearch, traces (MongoDB commands included) in Grafana Tempo and metrics
  (MongoDB load) in Prometheus, with Grafana dashboards, cost tables, email alerts and liveness/readiness endpoints.

> **Spec-driven.** Behaviour is defined in [`specs/`](specs/README.md) first; code and tests implement it.
> Test cases live in [`test-cases/`](test-cases/README.md). Read those before changing behaviour.

> **In-depth docs with diagrams:** [docs/](docs/README.md): architecture and business rules, RAG and reranking,
> LLM usage and cost, the observability guide, and a future Prometheus plan.

## Contents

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
- [Sign-in and roles (Google OAuth)](#sign-in-and-roles-google-oauth)
- [HTTP API and realtime](#http-api-and-realtime)
- [Testing](#testing)
- [Development workflow](#development-workflow)
- [Code quality](#code-quality)
- [Continuous integration (GitHub Actions)](#continuous-integration-github-actions)
- [Deployment](#deployment)
- [Security and privacy](#security-and-privacy)
- [Known gaps](#known-gaps)


## Architecture

In code the app keeps its short name, **SupportHub**: projects (`SupportHub.Api`, `SupportHub.Core`, …), the solution
`SupportHub.slnx`, the Grafana folder and the tracing service name.

One deployable (`SupportHub.Api`) hosts the HTTP API, SignalR hub and all background workers. MongoDB is the only
infrastructure: data, vectors, full-text search, job queue, locks and change events
([ADR 0001](specs/decisions/0001-mongodb-only.md)). Every worker is safe to run in several instances.

```mermaid
flowchart LR
    CH["Customer channels<br/>Instagram · WhatsApp · Telegram · Viber<br/>(+ Simulator for local tests)"]
    UI["Admin UI<br/>React, served from wwwroot"]

    subgraph api["SupportHub.Api (one deployable)"]
        direction TB
        REST["Controllers (REST) · OpenAPI<br/>SignalR /hubs/t/…/inbox"]
        INGEST["InboxIngestService · ReplyService<br/>InboxQueries"]
        DRAFT["DraftWorker → DraftService<br/>→ KnowledgeSearchService"]
        JOBS["JobWorker<br/>send_reply / knowledge_sync handlers"]
        SYNC["KnowledgeStartupSync<br/>→ KnowledgeSyncService"]
        NOTIFY["InboxChangeNotifier (change stream)<br/>webhook registrars"]
        REST --> INGEST
    end

    MONGO[("MongoDB 8.3+ (mongod + mongot, replica set)<br/>data · vectors · search · jobs · locks")]

    CLAUDE["Claude<br/>Anthropic Messages API"]
    EMB["Voyage or Ollama (embeddings)<br/>Voyage (rerank)"]
    KB["Markdown folder / Confluence"]

    subgraph obs["Observability"]
        direction TB
        ES[("Elasticsearch · logs")]
        TEMPO[("Tempo · traces")]
        PROM[("Prometheus · metrics")]
        GRAF["Grafana<br/>dashboards · alerts"]
        ES --> GRAF
        TEMPO --> GRAF
        PROM --> GRAF
    end

    CH -- "webhooks" --> REST
    JOBS -- "replies" --> CH
    UI <-->|"REST + SignalR"| REST
    NOTIFY -- "live updates" --> UI
    DRAFT -- "drafts, image descriptions" --> CLAUDE
    DRAFT -- "query embeddings, rerank" --> EMB
    SYNC -- "chunk embeddings" --> EMB
    KB -- "pages" --> SYNC
    api <--> MONGO
    api -- "logs · traces · metrics" --> obs
```

Logs go from the API straight to Elasticsearch (Serilog's Elastic sink), traces over OTLP to Grafana Tempo, and
MongoDB load metrics over OTLP to Prometheus ([ADR 0017](specs/decisions/0017-prometheus-metrics-over-otlp.md));
Grafana reads all three, and its dashboards and alerts are provisioned from files
([Observability](#observability-logs-traces-dashboards-alerts)).

| Project | Responsibility | Depends on |
| --- | --- | --- |
| `SupportHub.Common` | Enums, API DTOs, helpers (PII masking, message splitting, webhook signatures), telemetry names | nothing |
| `SupportHub.DataLayer` | Entities, MongoDB (the only project using the driver), repositories, locks, transactions (`IUnitOfWork`), change stream; `AddDataLayer()` | Common |
| `SupportHub.Core` | Business logic: inbox, replies, AI drafts, knowledge sync/search, jobs; contracts integrations implement (`IChannelAdapter`, `IKnowledgeSource`, `IMessageTemplateCatalog`); `AddCore()` | DataLayer, Common |
| `SupportHub.Integrations` | Channels (Telegram, WhatsApp, Instagram, Viber, Simulator) and knowledge sources (Markdown folder, Confluence); `AddIntegrations()` | Core |
| `SupportHub.Auth` | Authentication and authorization, bearer token issuance and revocation, refresh tokens via secure cookies, email verification via Gmail, Google OAuth integration | Common, DataLayer |
| `SupportHub.Api` | MVC controllers, tenant resolution, entity → DTO mapping, SignalR, hosting, OpenAPI | all of the above |

Tech stack and versions: [`specs/product/tech-stack.md`](specs/product/tech-stack.md).

## How a message flows

1. **Inbound.** A Telegram update (or simulator call) is mapped to an `InboundMessage`. `InboxIngestService`
   stores contact, conversation, raw payload and message in **one transaction**; duplicates (same channel +
   external id) are ignored. The conversation becomes `WaitingOperator` and gets `draftDueAt = now + 5 s`.
2. **Debounce.** More messages within 5 s push `draftDueAt` forward, so a burst produces one draft.
3. **Draft.** `DraftWorker` claims due conversations (3-minute lock). `DraftService`:
   - takes the last 20 messages and masks personal data (`PiiMasker`);
   - rewrites them into one search query (`Anthropic:FastModel`);
   - retrieves the top 5 knowledge chunks (hybrid search, below);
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
   ([Observability](#observability-logs-traces-dashboards-alerts)).

The AI's behaviour rules (grounding, escalation, tone, safety) are specified in
[`specs/capabilities/assistant-rules`](specs/capabilities/assistant-rules/spec.md) and implemented in `Ai/DraftPrompts.cs`.

## Repository layout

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

## Getting started

**Fast path (all in Docker):** see [Docker Compose](#docker-compose-full-stack).

**Everything incl. Ollama, admin UI and live Instagram:** see [Run everything locally](#run-everything-locally-step-by-step).

**One command (Windows):** `./scripts/dev/start-local.ps1` starts Ollama, a Cloudflare tunnel and the Compose stack,
then points the Instagram (Meta) and Telegram webhooks at the new tunnel URL (`-NoTunnel` for local only). Stop with
`./scripts/dev/stop-local.ps1`. Needs `Tenants__perfume__Meta__AppId` in `.env`. Claude Code: the `run-local` skill drives the same scripts.

**Local dev (API/UI on the host):** prerequisites — .NET SDK 10.0.400+, Docker (for MongoDB), Node 22+,
PowerShell 7 (sample script). Optional: Anthropic and Voyage API keys (or [Ollama](#local-ollama-setup) for free local embeddings), Telegram bot token from
[@BotFather](https://t.me/BotFather).

```powershell
# 1. MongoDB with Vector Search (mongod + mongot) — skip if already running
docker compose up -d mongodb

# 2. Secrets (never in appsettings files); every tenant (perfume, bags) has its own
cd src/backend/SupportHub.Api
dotnet user-secrets set "Tenants:perfume:Anthropic:ApiKey" "<key>"
dotnet user-secrets set "Tenants:perfume:Voyage:ApiKey" "<key>"
dotnet user-secrets set "Tenants:bags:Telegram:BotToken" "<token>"     # optional, with WebhookUrl (see "Live Telegram")

# 3. Run API (Development: Markdown sample knowledge base + Simulator enabled)
dotnet run
```

The API listens on `http://localhost:5080`. Check `GET /health`, `GET /api/tenants` and `GET /api/t/perfume/system/status`.

Admin UI, in a second terminal:

```powershell
cd src/frontend
npm install
npm run dev        # http://localhost:5173, proxies /api and /hubs to the API
npm run build      # production build into src/backend/SupportHub.Api/wwwroot, served by the API
npm run gen:api    # regenerate src/api/schema.ts after openapi.json changed
```

Try the demo shop (Aroma Lane perfume store):

```powershell
./samples/perfume-shop/simulate.ps1            # all 16 test conversations
./samples/perfume-shop/simulate.ps1 -Only 9,10 # selected ones
```

Then read conversations and drafts via `GET /api/t/perfume/conversations` and `GET /api/t/perfume/conversations/{id}/draft`.
Without API keys the app still runs: drafts and search are disabled and logged as such.

## Run everything locally (step by step)

The full stack on one Windows machine: MongoDB in Docker, the API and admin UI on the host, free local embeddings
with Ollama, Claude for drafts and, optionally, a live Instagram account or Telegram bot through a tunnel. Secrets live in
.NET user secrets (`%APPDATA%\Microsoft\UserSecrets\supporthub-api\secrets.json`), never in the repo.

**Prerequisites:** .NET SDK 10.0.400+, Docker Desktop, [Ollama](#local-ollama-setup) with `bge-m3`. For the admin
UI either Node 22+ or Docker (step 4). For Instagram or Telegram also `cloudflared` (`winget install Cloudflare.cloudflared`).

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
dotnet user-secrets set "Mongo:ConnectionString" "mongodb://admin:supporthub-dev@localhost:27018/?directConnection=true&authSource=admin" --project src/backend/SupportHub.Api
```

### 2. Make sure Ollama is running

```powershell
ollama list            # bge-m3 must be listed; otherwise: ollama pull bge-m3
```

### 3. Configure the API (once)

```powershell
cd src/backend/SupportHub.Api
dotnet user-secrets set "Embeddings:Provider" "Ollama"
dotnet user-secrets set "Anthropic:ApiKey" "<Anthropic API key>"
# Instagram (optional, see step 7)
dotnet user-secrets set "Instagram:AccessToken" "<system-user token>"
dotnet user-secrets set "Instagram:AccountId" "<Instagram account id>"
dotnet user-secrets set "Meta:AppSecret" "<Meta app secret>"
dotnet user-secrets set "Meta:VerifyToken" "<any random string>"
# Telegram (optional): token, webhook URL and secret, see step 8
dotnet user-secrets list   # check what is set
```

### 3a. Google sign-in (once)

The UI and API need a Google sign-in; users and roles are in `src/backend/SupportHub.Api/appsettings.yaml` under `Auth`
(`SuperAdmins`, `Users` with `Tenants: { <tenantId>: Operator | TenantAdmin }`). Sign in at `http://localhost:5080` (or
`http://localhost:5173` with the Vite dev server), never through the tunnel.

1. [Google Cloud Console](https://console.cloud.google.com/) → APIs & Services → OAuth consent screen: External,
   publishing status *Testing*, add the staff accounts from `Auth` as test users.
2. Credentials → Create credentials → OAuth client ID → *Web application*. Authorized JavaScript origins:
   `http://localhost:5080`, `http://localhost:5173`; authorized redirect URIs: `http://localhost:5080/signin-google`,
   `http://localhost:5173/signin-google`.
3. Store the client id and secret: `dotnet user-secrets set "Auth:Google:ClientId" "<id>"` and
   `"Auth:Google:ClientSecret" "<secret>"` (Docker: `Auth__Google__ClientId` / `Auth__Google__ClientSecret` in `.env`).
   Without them the API still starts and the sign-in page says that Google sign-in is not configured.
4. Docker only: set `Auth__ServiceToken` in `.env` to a long random value; the `knowledge-sync-cron` container uses it.

A SuperAdmin sees all sessions on the *Sessions* page and can end any of them at once. How sign-in, tokens and roles
work: [Sign-in and roles](#sign-in-and-roles-google-oauth).

### 4. Build the admin UI (once, and after changes under `src/frontend/`)

The API serves the built UI from `src/backend/SupportHub.Api/wwwroot`. With Node 22+:

```powershell
cd src/frontend
npm ci
npm run build
```

Without Node 22 (for example an older Node on the machine), build in a container from the repo root:

```powershell
docker run --rm -v "${PWD}:/repo" -v /repo/src/frontend/node_modules -w /repo/src/frontend node:22-alpine sh -c "npm ci && npx vite build"
```

### 5. Run the API

```powershell
cd src/backend/SupportHub.Api
dotnet run
```

Open **http://localhost:5080**: the shop picker, then each shop's admin UI (inbox, drafts, knowledge). `GET /api/t/perfume/system/status` should show
embeddings `bge-m3` and AI enabled. On startup the sample knowledge base is synced; after that after every upload or delete, daily from the
`knowledge-sync-cron` container (when it runs), and on
demand (Knowledge page → *Sync now* / *Full re-index*, or `POST /api/t/perfume/knowledge/sync` with `{"full": false}`).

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

1. **Configure webhooks:** callback `https://<random>.trycloudflare.com/webhooks/meta/instagram`, verify token = the
   `Tenants:perfume:Meta:VerifyToken` you set → *Verify and save*. Subscribe the `messages` and `messaging_postbacks` fields.
2. **Generate access tokens:** the Instagram account has *Webhook Subscription* on.
3. While the app is unpublished, Meta only delivers DMs from accounts with a role on the app: add the sending
   account under *App roles → Roles* as **Instagram Tester** and accept the invite in Instagram
   (*Settings → Website permissions → Apps and websites → Tester invitations*).
4. In the Instagram app of the business account: *Messages and story replies → Message controls → Connected
   tools → Allow access to messages*.

DM the business account; the conversation shows up in the inbox, the draft a few seconds later. Approving a draft
sends the reply to the real customer.

**Updating the webhook without the Meta website.** After a tunnel restart you can point Meta at the new address with
the Graph API instead of the *Configure webhooks* form (which makes you retype the verify token). It uses the app's own
credentials from **`.env` in the repository root** (`Tenants__perfume__Meta__AppSecret`, `Tenants__perfume__Meta__VerifyToken`; for a host-run API the
same values live in the user secrets, `%APPDATA%\Microsoft\UserSecrets\supporthub-api\secrets.json`). From the
repository root in PowerShell:

```powershell
$cfg    = Get-Content .env | Where-Object { $_ -match '^[A-Za-z_]+=' } | Out-String | ConvertFrom-StringData
$appId  = "1790706962009897"                              # Meta app id (App settings → Basic)
$tunnel = "https://<random>.trycloudflare.com"            # the address cloudflared printed

# Meta calls GET $tunnel/webhooks/meta/instagram with the verify token first and only saves the URL if the API answers.
Invoke-RestMethod -Method Post "https://graph.facebook.com/v23.0/$appId/subscriptions" -Body @{
    object       = "instagram"
    callback_url = "$tunnel/webhooks/meta/instagram"
    fields       = "messages,messaging_postbacks"
    verify_token = $cfg.Tenants__perfume__Meta__VerifyToken
    access_token = "$appId|$($cfg.Tenants__perfume__Meta__AppSecret)"       # app access token: proves the request comes from the app
}                                                         # → success: True

# Check what Meta has saved:
(Invoke-RestMethod "https://graph.facebook.com/v23.0/$appId/subscriptions?access_token=$appId|$($cfg.Tenants__perfume__Meta__AppSecret)").data
```

The app must be running and reachable through the tunnel while you run it, because Meta verifies the URL on the spot.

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

### 8. Live Telegram (optional)

Telegram delivers messages only by webhook ([ADR 0012](specs/decisions/0012-telegram-webhook-only.md)), so it uses
the same tunnel as Instagram:

1. Create your own test bot with [@BotFather](https://t.me/BotFather) (`/newbot`) and copy its token. Don't use a
   bot that another environment uses: registering a webhook moves all of that bot's messages to your machine.
2. Start the tunnel in a second terminal and keep it running:

   ```powershell
   cloudflared tunnel --url http://localhost:5080
   ```

3. Configure the bot with the address the tunnel printed:

   ```powershell
   cd src/backend/SupportHub.Api
   dotnet user-secrets set "Tenants:bags:Telegram:BotToken" "<token from BotFather>"
   dotnet user-secrets set "Tenants:bags:Telegram:WebhookUrl" "https://<random>.trycloudflare.com/webhooks/bags/telegram"
   ```

   There is no webhook-secret setting: the secret Telegram must send in `X-Telegram-Bot-Api-Secret-Token` is the
   SHA-256 of the bot token (lowercase hex, CHN-015), registered with the webhook on every start.

   For the Docker stack put the same values in `.env` as `Tenants__bags__Telegram__BotToken` and
   `Tenants__bags__Telegram__WebhookUrl`.
4. Start (or restart) the API. It registers the webhook on every start and logs `Telegram webhook registered at …`.

Write to the bot from your phone; the conversation shows up in the inbox, the draft a few seconds later.

**After a tunnel restart** the address is new: update `Tenants:bags:Telegram:WebhookUrl` and restart the API. To see what Telegram
has saved, including the last delivery error:

```powershell
Invoke-RestMethod "https://api.telegram.org/bot<token>/getWebhookInfo" | Select-Object -ExpandProperty result
```

### 9. Stop

`Ctrl+C` in the API and tunnel terminals, then `docker compose stop mongodb` (data is kept; `docker compose down -v`
wipes it).

## Docker Compose (full stack)

Starts MongoDB (with search), the API with the admin UI, Elasticsearch (logs), Grafana Tempo (traces), Prometheus
(metrics) and Grafana. If MongoDB is already up from a previous `docker compose up`, Compose reuses it. The stack needs
about 2 GB of memory (Elasticsearch ~0.7 GB, MongoDB ~0.4 GB, Grafana ~0.3–0.8 GB, Prometheus ~100 MB, Tempo ~70 MB).

```powershell
# Settings for the containers
copy .env.example .env
# edit .env → per tenant: Tenants__<id>__Anthropic__ApiKey, Tenants__<id>__Voyage__ApiKey or …__Embeddings__Provider=Ollama;
# optionally Tenants__perfume__Instagram__*/…__Meta__* (live Instagram), Tenants__bags__Telegram__* and ALERT_* (alert emails)

docker compose up -d --build
```

| Service | URL |
| --- | --- |
| Admin UI + API | http://localhost:5080 (`GET /health` liveness, `GET /health/ready` readiness); the API image includes the built UI; the Instagram tunnel points here too |
| Grafana (dashboards, cost tables, logs, traces, alerts) | http://localhost:3000 → folder *SupportHub*; *Explore* for log search and traces |
| Elasticsearch | http://localhost:9200 (logs) |
| Tempo | http://localhost:3200 (Grafana queries it); OTLP `localhost:4317` (the API sends traces here) |
| Prometheus | http://localhost:9090 (metrics, 90 days); OTLP/HTTP `localhost:9090/api/v1/otlp/v1/metrics` (the API pushes metrics here) |
| MongoDB | `localhost:27017` (user `admin` / password `supporthub-dev`) |

Elasticsearch, Tempo, Prometheus and Grafana listen on `127.0.0.1` only and run without login (local development).

The containers don't read `dotnet user-secrets`; everything comes from `.env` with `__` instead of `:` in key names
(`Tenants:perfume:Instagram:AccessToken` → `Tenants__perfume__Instagram__AccessToken`). After changing `.env`, recreate what uses it:
`docker compose up -d api` or `docker compose up -d grafana`.

The shops' icons, prompts files and the perfume sample knowledge are mounted read-only from `samples/`. Simulator is enabled.

**Backups.** `mongo-backup` dumps the whole MongoDB instance (every tenant database) every day at 02:30 UTC into
`.local/backups/mongodb`, keeping every archive until you delete it (`MONGO_BACKUP_CRON`/`_TZ` in `.env`). Back up now with `./scripts/dev/backup-mongo.ps1`;
restore with `./scripts/dev/restore-mongo.ps1 [-Archive <name>] [-Database <db> [-ToDatabase <copy>]]`. Details: [docs/backups.md](docs/backups.md).

```powershell
docker compose logs -f api
docker compose down          # stop stack (volumes kept)
docker compose down -v       # stop and wipe MongoDB, Elasticsearch, Tempo and Grafana data
```

Infrastructure only (host-run API/UI):

```powershell
docker compose up -d mongodb elasticsearch tempo grafana
```

When the API runs on the host, `appsettings.Development.yaml` points Serilog at `http://localhost:9200` and tracing at
`http://localhost:4317`. Without them running the API still works and logs to the console.

## Observability (logs, traces, dashboards, alerts)

> **Day-to-day guide:** [docs/observability-guide.md](docs/observability-guide.md): what to check in Grafana every
> day, every dashboard panel, following one conversation, cost tables, ready-made log and trace queries, alerts and a
> troubleshooting playbook.

Why: failures in this system are quiet. A webhook that stops receiving, a reply that never leaves or drafts that keep
failing look like "no customers wrote" until someone complains. The alerts catch those, the dashboards show trends
(retries, draft confidence, needs-human rate, AI spend) before they turn into outages, and traces turn "what happened
to this message?" into one search ([ADR 0011](specs/decisions/0011-tempo-for-traces.md)).

> **ELK?** This stack uses only the "E" of ELK.
>
> - **E – Elasticsearch:** stores the logs. It runs as a single node with security off, on `127.0.0.1:9200`.
> - **L – Logstash:** not used. Serilog writes ECS-formatted log lines straight to Elasticsearch through
>   `Elastic.Serilog.Sinks`, into the data stream `logs-supporthub-default`.
> - **K – Kibana:** not used. Grafana (`http://localhost:3000`) is the single UI for logs (Elasticsearch data source),
>   traces (Tempo) and dashboards, so one screen can go from a log line to its trace.
>
> To use Kibana anyway, run it against the same Elasticsearch: create a data view for `logs-supporthub-*`, with
> `@timestamp` as the time field. Logs are kept for 15 days (see *Storage and retention* below). In production, turn on
> Elasticsearch security and point `Serilog:WriteTo:Elasticsearch:Args:nodes` (with an API key) at the cluster (see
> [Deployment](#deployment)).

```
                 Serilog + Elastic.Serilog.Sinks (ECS)
SupportHub.Api ─────────────────────────────────► Elasticsearch ──┐   logs, dashboards, cost tables, alerts
       │                                                          ├──► Grafana ──SMTP──► alert emails
       ├── OpenTelemetry ──OTLP──────────────────► Tempo ─────────┤   traces (timeline view, TraceQL)
       └── OpenTelemetry ──OTLP http/protobuf────► Prometheus ────┘   metrics: MongoDB load (90 days, PromQL)
                                                                        log line ⇄ trace links both ways
```

Only standard packages, configured in `appsettings*.yaml`; there is no custom export code:

| What | Package | Settings section | Stored in |
| --- | --- | --- | --- |
| Logs (every `ILogger` line, ECS format) | `Serilog.AspNetCore`, `Elastic.Serilog.Sinks` | `Serilog` | Elasticsearch, data stream `logs-supporthub-default` |
| Trace id on every log line | Serilog (reads the current trace) | — | fields `trace.id`, `span.id` |
| Traces (requests, outgoing HTTP, MongoDB commands, the app's own spans) | `OpenTelemetry.*` (hosting, ASP.NET Core, HTTP, OTLP exporter); MongoDB.Driver's built-in tracing | `Tracing` | Grafana Tempo |
| Metrics (MongoDB load) | `OpenTelemetry.*` (OTLP exporter, HTTP/protobuf); `MongoMetrics` from the driver's command and pool events | `Metrics` | Prometheus (OTLP receiver) |
| Liveness / readiness | ASP.NET Core health checks (`MongoHealthCheck`) | — | `GET /health`, `GET /health/ready` |

**Where a log field ends up.** Serilog's ECS formatter puts the message template's arguments and the log scope's values
next to the standard fields: text under `labels.*` (`labels.ConversationId`, `labels.Model`, `labels.Channel`),
numbers under `metadata.*` (`metadata.InputTokens`, `metadata.EstimatedCostUsd`, `metadata.Confidence`), the rendered
text in `message`, the level in `log.level` and the logger (class) in `log.logger`. Log enums as text
(`channel.ToString()`): Serilog writes enum values as numbers.

**What is traced.** Webhooks (including Meta's GET verification) and every non-GET API call, the outgoing HTTP calls they
make (Meta, Telegram, Viber, Anthropic, Voyage, Ollama), the MongoDB commands they run (`find`, `insert`, `update`, …
with `db.collection.name` and `db.namespace`), and the app's own spans (`inbox.ingest`, `draft.generate`,
`job <type>`, `chat <model>`). GET polling from the admin UI, health checks and Serilog's calls to Elasticsearch
(`Tracing:IgnoredHosts`) are not traced. MongoDB spans exist only under one of those spans: job polling, the inbox
change stream and health pings start no traces of their own (`MongoRootSpanFilter`). The command text (filters,
documents) is never recorded (`QueryTextMaxLength = 0` in `MongoClientFactory`), so customer data stays out of Tempo
(NFR-009).

**Health checks** (NFR-010). `GET /health` is liveness: 200 as long as the process answers, nothing else is touched.
`GET /health/ready` is readiness: it pings MongoDB (one cluster-level `ping`, 5 s timeout) and answers 200
`{"status":"Healthy","checks":[{"name":"mongodb","status":"Healthy"}]}` or 503 with `Unhealthy`, never error details
(those go to the log). Both need no sign-in. Compose's API healthcheck uses `/health/ready`, so `docker compose ps`
shows the API `healthy` only once MongoDB answers, and `knowledge-sync-cron` waits for it. Elasticsearch and Tempo are
not checked: the API works without them. Anthropic is not checked because a check would be a paid call.

**Metrics: MongoDB load** (NFR-011). `MongoMetrics` listens to the driver's command and connection-pool events and
records OpenTelemetry database metrics. Every 15 s the OTLP exporter pushes them over HTTP/protobuf to Prometheus's OTLP
receiver (`--web.enable-otlp-receiver`; nothing is scraped). Prometheus keeps them for 90 days. Only names are taken
from a command (command, collection, database), never its contents.

| Metric (Prometheus name) | Labels | Meaning |
| --- | --- | --- |
| `db_client_operation_duration_seconds` (histogram; `_count` = commands) | `db_operation_name`, `db_collection_name`, `db_namespace` (tenant database), `error_type` (failures only) | duration and rate of every command |
| `db_client_connection_count{db_client_connection_state="used"}` | — | pooled connections checked out now |
| `db_client_connection_wait_time_seconds` (histogram) | — | wait for a pooled connection |

The *MongoDB load* dashboard (Prometheus data source, *Database* filter) shows commands/s overall, by command and by
collection, p50/p95 command time, failed commands, connections in use and the p95 wait for a connection. Ad hoc, in
*Explore* → *SupportHub metrics (Prometheus)*:

```
sum by (db_collection_name) (rate(db_client_operation_duration_seconds_count[5m]))          load by collection
histogram_quantile(0.95, sum by (le, db_operation_name) (rate(db_client_operation_duration_seconds_bucket[5m])))   p95 by command
```

For a `dotnet run` API set `Metrics:OtlpEndpoint` to `http://localhost:9090/api/v1/otlp/v1/metrics` (the Development
default) and start `docker compose up -d prometheus grafana`.

**Following one conversation.** Every draft, reply and job log carries `labels.ConversationId`. In Grafana open
*SupportHub · Overview* and paste the id into *Conversation id*: the *Conversation timeline* panel lists every log line,
and each line's `trace.id` opens the trace in Grafana's trace view (a timeline of every step with its duration; click a
span for its attributes, tokens and cost). From a span, *Logs for this span* goes back to the log lines. Each
conversation produces two kinds of trace:

| Trace | Spans |
| --- | --- |
| Customer message → draft | `POST /webhooks/…` → `inbox.ingest` → `draft.generate` → embeddings call, `chat claude-haiku-5-5` (query rewrite), `chat claude-sonnet-5-5` (draft) |
| Operator approval → delivery | `POST /api/t/{tenantId}/drafts/{id}/approve` → `job send_reply` (one span per attempt) → call to the channel API |

The background steps join the right trace because the trace context is stored with the work in MongoDB
(`conversations.draftTraceParent`, `jobs.traceParent`; `/api/t/{tenantId}/jobs` shows it).

**Charts from traces.** Tempo computes numbers from spans (TraceQL metrics, `metrics_generator` with the local-blocks
processor in `docker/tempo/tempo.yaml`, no Prometheus). The *Performance* dashboard uses it for Claude response time
(p50/p95) and failures by model, and Ollama embedding time; e.g.
`{ span.gen_ai.request.model != nil } | quantile_over_time(duration, .5, .95) by (span.gen_ai.request.model)`.

**Searching traces (TraceQL).** In *Explore*, pick *SupportHub traces (Tempo)* → *TraceQL*, for example:

```
{ name = "draft.generate" && duration > 10s }                                   slow drafts
{ span.gen_ai.request.model = "claude-sonnet-5-5" && span.gen_ai.usage.input_tokens > 4000 }   expensive prompts
{ status = error }                                                               anything that failed
```

**Claude token usage and cost.** Every Claude call logs `Claude {AiOperation} call to {Model} used … tokens (estimated
{EstimatedCostUsd} USD)` (`AiOperation` = `query_rewrite` or `draft`) and its span carries the same numbers
(`gen_ai.usage.*`, `supporthub.ai.estimated_cost_usd`). The cost comes from `Anthropic:Prices` in `appsettings.yaml`
(USD per 1M tokens per model), so a price change is a config change. Measured on the sample shop: about 3.3K input and
300 output tokens per draft, roughly 1.2 cents; input is most of the bill, the query rewrite about 1%. `drafts.usage`
in MongoDB holds the draft call's usage only.

**Dashboards, cost tables and alerts are files** under `docker/grafana`, loaded by Grafana at startup:

| File | What it defines |
| --- | --- |
| `provisioning/datasources/elasticsearch.yaml` | the logs data source (Elasticsearch) and the traces data source (Tempo), with the links between them |
| `provisioning/datasources/prometheus.yaml` | the metrics data source (Prometheus) |
| `provisioning/dashboards/supporthub.yaml` | "load every JSON in `dashboards/` into the folder *SupportHub*" |
| `dashboards/*.json` | *Overview*, *Delivery*, *AI drafts*, *AI usage and cost* (incl. cost per day / per month tables), *Knowledge sync* (from logs); *Performance* (from traces: Claude response time and failures by model, Ollama embedding time); *MongoDB load* (from Prometheus metrics) |
| `provisioning/alerting/supporthub.yaml` | the email contact point, the notification policy (one email per alert per 15 min) and the 4 alert rules |

**Team screen.** `docker/grafana/playlist.json` defines a playlist that rotates *Overview*, *Delivery* and *AI drafts*
every 30 s for a wall screen: http://localhost:3000/playlists/play/supporthub-wall?kiosk. Grafana cannot load
playlists from files, so create or update it with this command (also after `docker compose down -v`):

```powershell
$body = [Text.Encoding]::UTF8.GetBytes((Get-Content docker/grafana/playlist.json -Raw -Encoding UTF8))
$ct = 'application/json; charset=utf-8'
try   { Invoke-RestMethod -Method Put http://localhost:3000/api/playlists/supporthub-wall -ContentType $ct -Body $body }
catch { Invoke-RestMethod -Method Post http://localhost:3000/api/playlists -ContentType $ct -Body $body }
```

Edit the files, not the dashboards in the UI: Grafana reloads dashboard files every 30 s (alert and data source changes
need `docker compose up -d --force-recreate grafana`), and UI edits are not saved back. Tempo's settings are in
`docker/tempo/tempo.yaml`, Prometheus's in `docker/prometheus/prometheus.yml` (retention: the `--storage.tsdb.retention.time` flag in `docker-compose.yml`).

**Alerts** (*Dead job*, *Draft generation failing*, *Inbox realtime broken*, *Error spike*) are evaluated every minute
over the logs. With `ALERT_EMAIL_TO` and `ALERT_SMTP_*` set in `.env` (see `.env.example`) Grafana emails them; for
Gmail use `smtp.gmail.com:587` and an [app password](https://myaccount.google.com/apppasswords), not the account
password. Without SMTP the alerts still fire and show under *Alerting* in Grafana.

**Storage and retention.**

| Data | Where | Kept | Set by |
| --- | --- | --- | --- |
| App logs | Elasticsearch data stream `logs-supporthub-default` (volume `omnichannel-support_elasticsearch`) | new index daily, deleted after **15 days** | Elasticsearch file-based settings, `docker/elasticsearch/operator/settings.json`: ILM policy `supporthub-logs` and the `logs-supporthub` index template that attaches it to every new index; both reserved, so nothing can overwrite them through the API. To change: edit `min_age`, raise `metadata.version`, `docker compose restart elasticsearch` |
| Traces | Grafana Tempo (volume `omnichannel-support_tempo`) | **5 days** | `block_retention` in `docker/tempo/tempo.yaml` |
| Metrics | Prometheus (volume `omnichannel-support_prometheus`) | **90 days** | `--storage.tsdb.retention.time` of the `prometheus` service in `docker-compose.yml` |

Size, measured on the sample shop (upper bounds, small indices carry fixed overhead): about 2 KB per log line in
Elasticsearch; Tempo stores spans as compressed blocks, much smaller than an index. One conversation is ~7 log lines and
~8 spans. At 1,000 conversations a day that is ≈ 14 MB of logs a day, so at most ~210 MB of logs (15 days), and well
under that for traces (5 days); the knowledge sync adds ~1.5 MB of logs a day. Check with
`curl "localhost:9200/_cat/indices?v&s=store.size:desc"` and `docker system df -v`.
`docker compose down -v` wipes everything.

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
cd src/backend/SupportHub.Api
dotnet user-secrets set "Embeddings:Provider" "Ollama"
dotnet run
```

With Docker Compose, set `Tenants__<id>__Embeddings__Provider=Ollama` in `.env`. Then sync: `POST /api/t/<id>/knowledge/sync` with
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

All settings live in `appsettings.yaml` (defaults) and `appsettings.Development.yaml`; secrets come from user
secrets or environment variables. Every section below except `Mongo:ConnectionString`, `Simulator` and `Serilog` is set
**per tenant**, under `Tenants:<id>:` (`Tenants__bags__Telegram__BotToken=…`), together with the tenant's `Name`,
`Description`, `IconFile`, `Mongo:Database` and `Assistant:PromptsFile`; see [docs/multi-tenancy.md](docs/multi-tenancy.md).

| Section | Key settings | Notes |
| --- | --- | --- |
| `Mongo` | `ConnectionString` (global); `Database` per tenant | required; replica set needed |
| `Inbox` | `DraftDebounce` (`00:00:05`) | wait after the last customer message |
| `Telegram` | `BotToken`, `WebhookUrl` | enabled with a token; the webhook URL is registered at startup with a secret derived from the token (SHA-256; locally a tunnel address) |
| `Meta` | `AppId`, `AppSecret`, `VerifyToken`, `GraphApiVersion` (`v24.0`) | for the tenant's WhatsApp and Instagram (shared webhooks `/webhooks/meta/…`, routed by recipient) |
| `WhatsApp` | `AccessToken`, `PhoneNumberId`, `BusinessAccountId` | enabled when all three are set; webhook `/webhooks/meta/whatsapp` |
| `Instagram` | `AccessToken`, `AccountId`, `GraphHost` (`graph.facebook.com`; `graph.instagram.com` for Instagram-login tokens) | enabled when token and account id are set; webhook `/webhooks/meta/instagram` |
| `Viber` | `AuthToken`, `SenderName` (`Support`), `WebhookUrl` | enabled with a token; the webhook URL is registered at startup |
| `Anthropic` | `ApiKey`, `Model` (`claude-sonnet-5-5`), `FastModel` (`claude-haiku-5-5`), `FastModelEffort` (`low`; empty for models without effort, e.g. `claude-haiku-4-5`), `MaxTokens` (8000, includes thinking) | drafts disabled without key |
| `Images` | `Enabled` (true; needs `Anthropic:ApiKey`), `MaxPerMessage` (3), `MaxDownloadBytes` (20 MB), `MaxLongEdge` (1568), `DraftWait` (30 s), `StoreForOperators` (true), `RetentionDays` (7); `Anthropic:VisionModel` / `VisionModelEffort` (default: the fast model) | photo descriptions for drafts and operators, see `specs/capabilities/images` |
| `Embeddings` | `Provider` (`Voyage`/`Ollama`) | which service embeds chunks and queries |
| `Voyage` | `ApiKey`, `EmbeddingModel` (`voyage-3.5`), `Dimensions` (1024), `RerankModel` (`rerank-2.5`), `MinRelevance` (0.3) | with the Voyage provider, search is disabled without key; reranking always needs the key |
| `Ollama` | `BaseUrl` (`http://localhost:11434/`), `EmbeddingModel` (`bge-m3`), `Dimensions` (1024), `BatchSize` (32) | used when `Embeddings:Provider` is `Ollama`; no key |
| `MarkdownKnowledge` | `Path`, `BaseUrl` | enabled when `Path` is set |
| `Confluence` | `BaseUrl`, `Email`, `ApiToken`, `SpaceKeys` | enabled when configured; `BaseUrl` ends with `/`: the site for a classic token, `https://api.atlassian.com/ex/confluence/{cloudId}/` for a scoped one (see `.env.example`) |
| `Simulator` | `Enabled` | global; Development only |
| `Assistant` | `PromptsFile` | optional YAML overriding the prompts in `Core/Ai/prompts.yaml`; its `shop_rules` are the shop's assistant rules |
| `Serilog` | `MinimumLevel`, `Enrich`, `WriteTo` (`Console`; `Elasticsearch` with `nodes`, `dataStream` `logs-supporthub-default`) | logging; the Elasticsearch sink is added in Development and Docker |
| `Tracing` | `OtlpEndpoint` (empty = off; `http://localhost:4317` in Development), `ServiceName` (`SupportHub`, also the metrics' service), `IgnoredHosts` | traces over OTLP to Tempo |
| `Metrics` | `OtlpEndpoint` (empty = off; full OTLP/HTTP metrics URL, `http://localhost:9090/api/v1/otlp/v1/metrics` in Development), `ExportIntervalSeconds` (15) | metrics (MongoDB load) over OTLP/HTTP protobuf to Prometheus |
| `Anthropic:Prices` | USD per 1M tokens per model (`Input`, `Output`, `CacheRead`, `CacheWrite`) | estimated cost in the token-usage logs |

Docker-only settings in `.env` (read by Compose, not by the API): `ALERT_EMAIL_TO`, `ALERT_SMTP_ENABLED`,
`ALERT_SMTP_HOST` (`smtp.gmail.com:587`), `ALERT_SMTP_USERNAME`, `ALERT_SMTP_PASSWORD`, `ALERT_SMTP_FROM`, and
`GRAFANA_PUBLIC_URL` for links in alert emails — see [Observability](#observability-logs-traces-dashboards-alerts)
and `.env.example`.

Every integration is optional (NFR-005): missing configuration disables the feature instead of failing startup.

## Knowledge base (RAG)

**Sources** implement `IKnowledgeSource` (list documents with versions, load heading-scoped sections):

- **Markdown folder** — every `*.md` under `MarkdownKnowledge:Path`; first `# H1` is the title; version is a content
  hash. Best kept in git so changes are reviewed ([ADR 0005](specs/decisions/0005-markdown-knowledge-source.md)).
- **Confluence Cloud** — pages of `Confluence:SpaceKeys` via REST API v2; storage XHTML converted to sections.
- **Uploads** — `.md` files uploaded on the Knowledge page or with `POST /api/t/{tenantId}/knowledge/documents`, stored in
  `knowledge_documents`; always enabled. A file with an existing name replaces it; delete removes it from search
  ([ADR 0013](specs/decisions/0013-uploaded-knowledge-and-daily-sync.md)). From a terminal:

  ```powershell
  curl.exe -H "Authorization: Bearer <token>" -F "files=@shipping.md" -F "files=@returns.md" http://localhost:5080/api/t/perfume/knowledge/documents
  ```

  Up to 1 MB per file, UTF-8. Needs TenantAdmin: `<token>` is a signed-in admin's access token (the service token
  may only list tenants and queue a sync; see [Sign-in and roles](#sign-in-and-roles-google-oauth)).

**Sync** (startup, after uploads and deletes, on demand, and daily from the `knowledge-sync-cron` container; at most one queued): changed documents are chunked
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
| `knowledge_documents` | uploaded Markdown files (the `uploads` source) | unique `fileName` |
| `jobs` | durable job queue; `traceParent` links every attempt to the request that queued it | TTL 7 days on completed |
| `locks` | named locks with an expiry | |

Indexes are created idempotently at startup (`MongoIndexInitializer`). Enums are stored as strings, fields in camelCase.

## Background work and coordination

| Worker | What it does | Coordination |
| --- | --- | --- |
| `JobWorker` | runs `send_reply` and `knowledge_sync` jobs | atomic claim with a lock; backoff `5 s × 2^(n−1)` capped at 10 min; dead-letter after max attempts |
| `DraftWorker` | generates drafts for due conversations | per-conversation lock (`draftLockedUntil`) |
| `KnowledgeStartupSync` | queues a sync when the API starts | lock `knowledge-sync-startup` |
| `knowledge-sync-cron` (container) | lists `GET /api/tenants`, then calls `POST /api/t/{id}/knowledge/sync` for each on `KNOWLEDGE_SYNC_CRON` (03:00 daily) | one call and one job per tenant |
| `TelegramWebhookRegistrar` | registers `Telegram:WebhookUrl` at startup | — |
| `InboxChangeNotifier` | change stream (`InboxChangeFeed` in DataLayer) → SignalR | resumes with resume token |

## Sign-in and roles (Google OAuth)

Staff sign in with Google; the API then issues its **own** short-lived bearer tokens and keeps them server-side, so a
SuperAdmin can cut anyone off at once. Code: `src/backend/SupportHub.Auth`; behaviour:
[auth spec](specs/capabilities/auth/spec.md); one-time Google setup: [step 3a](#3a-google-sign-in-once).

**Roles** (from configuration only, read on every request):

| Role | Scope | Can |
| --- | --- | --- |
| `SuperAdmin` | all tenants | everything, plus the *Sessions* page (list and revoke sessions) |
| `TenantAdmin` | listed tenants | everything an Operator can, plus knowledge sync / upload / delete, job retry, simulator, delete chat |
| `Operator` | listed tenants | inbox, conversations, approve / reject / edit drafts, send replies and templates, read knowledge, jobs list |

```yaml
# src/backend/SupportHub.Api/appsettings.yaml
Auth:
  Google: { ClientId: "", ClientSecret: "" }     # secrets: Auth__Google__* in .env / user-secrets, never here
  ServiceToken: ""                               # secret: Auth__ServiceToken (knowledge-sync-cron)
  Database: supporthub_auth
  AccessTokenLifetime: "00:15:00"
  RefreshTokenLifetime: "7.00:00:00"
  SuperAdmins: [ admin@example.com ]
  Users:
    - Email: lead@example.com
      Tenants: { bags: TenantAdmin, perfume: TenantAdmin }
    - Email: agent@example.com
      Tenants: { perfume: Operator }
```

Emails match case-insensitively; an unknown tenant or role, a duplicate email or a user without tenants stops the API
at startup. Adding, removing or changing a user is a config edit plus restart (`docker compose up -d api`); a removed
user loses access on their next request, even with a valid token. Every account also has to be a *test user* on the
Google consent screen while the app is in *Testing*.

**Sign-in flow**

1. The UI has no access token → `GET /auth/login?returnUrl=/…` (local paths only) → Google sign-in.
2. Google returns to `/signin-google`. The API checks the email is verified and configured: unknown → `/no-access`
   (no session); known → a new session, the refresh token in a cookie, redirect to `returnUrl` (default: the list of
   tenants the user can open).
3. The UI calls `POST /auth/refresh` and gets `{ accessToken, expiresAt }`; it keeps the access token in memory only and
   sends it as `Authorization: Bearer …` (SignalR: `?access_token=…`, masked in logs and traces).
4. A minute before expiry, or after a 401, the UI refreshes again (one refresh at a time per tab). If that fails, it
   shows the sign-in page.

**Tokens and where they live**

| | Lifetime | Browser | Server (MongoDB `supporthub_auth`) |
| --- | --- | --- | --- |
| Access token | 15 min | JavaScript memory only | `auth_tokens`: SHA-256 hash, session id, expiry (TTL index) |
| Refresh token | 7 days, renewed on each refresh | cookie `SupportHub.Refresh`: HttpOnly, `SameSite=Strict`, `Path=/auth` | `auth_tokens`: SHA-256 hash, rotated-at |
| Session | until the refresh token expires | — | `auth_sessions`: email, name, user agent, created / last used / expires, revoked at + reason (TTL index) |

- Tokens are random and stored only as hashes; every API call hashes the bearer token and looks it up, so a revoked
  token stops working at once (no cache).
- Each refresh **rotates** the refresh token. Presenting an old one within 30 s (two tabs refreshing together) only
  returns an access token; later it counts as theft and revokes the whole session.
- `/auth/refresh` and `/auth/logout` require the header `X-Requested-With: SupportHub` (with `SameSite=Strict`, this
  blocks cross-site calls). API calls use the bearer header, so they need no CSRF token.

**Revoking access**

| How | Endpoint |
| --- | --- |
| Sign out (own session) | `POST /auth/logout` |
| SuperAdmin: one session | `DELETE /api/auth/sessions/{id}` (*Sessions* page) |
| SuperAdmin: every session of a user | `POST /api/auth/sessions/revoke-user` `{ "email": "…" }` |
| Automatic | refresh-token reuse; user removed from configuration |

Revoking marks the session `revokedAt` and deletes its tokens; open SignalR connections of that session are closed
within seconds (checked again every 30 s). To keep someone out for good, also remove them from `Auth`.

**Service token.** `Auth:ServiceToken` (a long random value, `Auth__ServiceToken` in `.env`) lets the `knowledge-sync-cron`
container run the daily sync. It may call exactly two endpoints, `GET /api/tenants` and
`POST /api/t/{tenantId}/knowledge/sync` (in every tenant); every other endpoint answers 403 to it. Empty = disabled.

**Troubleshooting**

| Symptom | Cause / fix |
| --- | --- |
| Google: `redirect_uri_mismatch` | You opened the UI through the tunnel or another port. Sign in at `http://localhost:5080` (or `:5173`), or add that exact `…/signin-google` URI to the OAuth client. |
| Google: `access_denied` / "app has not completed verification" | The account isn't a test user on the consent screen. |
| *No access* page after Google | The email isn't in `Auth:SuperAdmins` / `Auth:Users` (or the API wasn't restarted after the change). |
| Sign-in page says Google sign-in is not configured | `Auth__Google__ClientId` / `ClientSecret` missing; after editing `.env` run `docker compose up -d api`. |
| Sign-in fails when the API restarted while you were on Google's page | Expected: the short-lived Google state cookie is tied to the API's data-protection keys; just sign in again. Existing sessions survive restarts. |
| Nightly knowledge sync gets 401 | `Auth__ServiceToken` not set (or different) for the API and `knowledge-sync-cron`. |

## HTTP API and realtime

- REST endpoints: [`specs/capabilities/api/spec.md`](specs/capabilities/api/spec.md).
- Machine-readable contract: [`specs/capabilities/api/openapi.json`](specs/capabilities/api/openapi.json),
  **regenerated on every build** — a diff in it is an API change. Served at runtime on `/openapi/v1.json`.
- Tenant routes: `/api/t/{tenantId}/…`; tenant list `GET /api/tenants`, icons `GET /api/tenants/{id}/icon`.
- Sign-in: `GET /auth/login` (Google), `POST /auth/refresh`, `POST /auth/logout`, `GET /api/me`; every other API call
  needs `Authorization: Bearer <access token>` ([Sign-in and roles](#sign-in-and-roles-google-oauth)). Anonymous:
  `/health`, `/webhooks/**`, the sign-in endpoints and the UI's static files; 401 without a valid token, 403 for a
  role or tenant the user doesn't have.
- SignalR hub `/hubs/t/{tenantId}/inbox`, event `inboxChanged { entity, id, conversationId }`.
- Telegram webhook `POST /webhooks/{tenantId}/telegram` with header `X-Telegram-Bot-Api-Secret-Token`.
- Meta webhooks `GET|POST /webhooks/meta/whatsapp` and `/webhooks/meta/instagram`, shared by all tenants and routed by
  recipient (verify token handshake, `X-Hub-Signature-256` with each routed tenant's app secret);
  Viber `POST /webhooks/{tenantId}/viber` (`X-Viber-Content-Signature`).
- Errors are RFC 7807 problem details; ids must be 24-hex ObjectIds (otherwise 404).

## Testing

```powershell
dotnet test --solution SupportHub.slnx                                   # everything
dotnet test --solution SupportHub.slnx -- --filter-trait "Req=INB-002"   # one requirement
dotnet test --project tests/backend/SupportHub.UnitTests                         # one level
```

| Project | Scope | Needs |
| --- | --- | --- |
| `SupportHub.UnitTests` | pure logic; spec coverage check | nothing |
| `SupportHub.ApiTests` | routing, validation, webhook auth, problem details | nothing (no database) |
| `SupportHub.IntegrationTests` | ingestion, locks, … against real MongoDB | Docker, or `SUPPORTHUB_TEST_MONGO=<connection string>`; skipped otherwise |
| `src/frontend/` (`npm test`) | admin UI behaviour against a fake backend (Vitest + Testing Library) | Node |

- Tests are tagged with the requirement they verify: `[Trait("Req", "CHN-017")]`; web test titles start with the id (`it("UI-020.a …")`).
- Manual and AI-quality checks are test cases in [`test-cases/`](test-cases/README.md); suites: smoke, regression, evals.
- xunit v3 on Microsoft.Testing.Platform (enabled in `global.json`).

### LLM evaluations and the LLM judge

[![Watch the evals demo](docs/media/evals-demo.png)](docs/media/evals-demo.mp4)

*The demo shows a golden case and an eval run, then a person labelling the LLM judge's verdicts and signing off the
golden cases in [`judge-labeler.html`](tests/evals/judge-labeler.html), and `--sign-off` writing the verdicts into
`golden-run-log.md`.*

`dotnet test` never calls a model. What Claude actually drafts is checked by a separate console runner,
[`tests/evals/SupportHub.Evals`](tests/evals/SupportHub.Evals), started on demand
(spec: [`specs/capabilities/evals`](specs/capabilities/evals/spec.md), decision [0016](specs/decisions/0016-offline-llm-evals.md)).
It feeds fixed inputs from YAML cases in [`test-cases/eval-cases/`](test-cases/eval-cases) (`draft/`, and `golden/` for the
human-approved golden answers) through the production prompt code and grades each draft in three layers:

1. **Code checks** - `needs_human`, language, cited sources, regexes on the answer, style. They decide pass/fail.
2. **LLM judge** (`--judge`) - a cheaper model (`Evals:JudgeModel`, Haiku) grades each draft against the case's `judge`
   criteria from [`judge-rubric.yaml`](test-cases/eval-cases/judge-rubric.yaml) (e.g. `grounded`, `no_promise`,
   `safe_medical`, `matches_golden`) and returns `pass` / `fail` / `unsure` with an evidence quote. The conversation
   and draft are given to it as data, so instructions inside them can't change the grading.
3. **Human review** - a reviewer labels judge verdicts; only those labels make the judge count.

A judge verdict counts towards pass/fail only for criteria **trusted** in `tests/evals/judge-calibration.json`: at
least 30 human labels, agreement ≥ 0.9 and false-pass rate ≤ 0.05 for the current judge model and prompt. Until then
every verdict is reported as `uncalibrated` and affects neither the exit code nor the baseline. A golden case is never
marked passed by the runner - the reviewer signs it off in `golden-review.jsonl` and `--sign-off` copies the verdicts
into `golden-run-log.md`. Both review files open in [`tests/evals/judge-labeler.html`](tests/evals/judge-labeler.html)
(Edge or Chrome): Pass / Fail / note per item, Ctrl+S saves back into the file.

```powershell
dotnet run --project tests/evals/SupportHub.Evals -- --dry-run --judge           # free: validate cases, count calls, estimate cost
dotnet run --project tests/evals/SupportHub.Evals -- --runs 3 --judge             # PAID (~0.4 USD): all 31 cases x 3 runs
dotnet run --project tests/evals/SupportHub.Evals -- --tag golden --judge         # PAID: golden cases only
dotnet run --project tests/evals/SupportHub.Evals -- --cases "draft-off-*"        # one glob of case ids
dotnet run --project tests/evals/SupportHub.Evals -- --import-labels <review.jsonl>   # reviewer labels -> test-cases/eval-cases/labels.jsonl
dotnet run --project tests/evals/SupportHub.Evals -- --sign-off <golden-review.jsonl>   # golden verdicts -> that run's golden-run-log.md
dotnet run --project tests/evals/SupportHub.Evals -- --calibrate                  # PAID: judge vs labels -> judge-calibration.json
dotnet run --project tests/evals/SupportHub.Evals -- --runs 3 --update-baseline   # PAID: full run -> tests/evals/baseline.json
dotnet run --project tests/evals/SupportHub.Evals -- --runs 3 --judge --update-baseline --label prompt-v8 --archive   # PAID: + summary.md -> tests/evals/history/
```

The Anthropic key comes from `Anthropic__ApiKey` or the API's user secrets; the run stops at `Evals:MaxCostUsd`
(1 USD). Exit code: 0 ok, 1 a critical case below 1.00 or a regression against the baseline, 2 not completed.

Each run writes `tests/evals/results/<yyyyMMdd-HHmmss>/` (gitignored):

| File | What to look at |
| --- | --- |
| `summary.md` | start here: pass rate per case, failed checks, cost, latency, diff to the baseline |
| `runs.jsonl` | every run: raw model output, parsed draft, each check and judge verdict |
| `summary.json` | the same numbers for tools and the baseline |
| `review.md` / `review.jsonl` (`--judge`) | judge verdicts to label: `unsure`, a sample of uncalibrated ones, judge vs code-check disagreements. Fill `label` + `reviewer` in the `.jsonl`, then `--import-labels` |
| `golden-run-log.md` (golden cases) | pre-screen per golden case for the reviewer; Reviewer and Verdict are left for a person |
| `golden-review.jsonl` (golden cases) | each golden case with its golden answer and every draft. Set `verdict` + `reviewer` (in `judge-labeler.html`), then `--sign-off` |

Results are not committed. To keep an important run (a prompt or model change, a baseline update), add `--archive`: it copies
`summary.md` to [`tests/evals/history/`](tests/evals/history)`<yyyy-MM-dd>-<label>.md` (committed, never overwritten), so
the PR diff shows the run. A run that did not complete (exit 2) is not archived.

## Development workflow

1. **Spec first** — change or create `specs/capabilities/<name>/spec.md` (the `architect` agent). Status `draft`.
2. **Approve** — review requirements and acceptance criteria; set `approved`.
3. **Implement** — the `developer` agent: code, tests tagged with requirement ids, traceability table.
4. **Verify** — the `code-reviewer` agent and `SpecCoverageTests`; status `implemented`.

Project-wide choices are recorded as ADRs in [`specs/decisions/`](specs/decisions/README.md)..

## Code quality

- `TreatWarningsAsErrors`, nullable reference types, `AnalysisLevel=latest-recommended`, code style enforced on build.
- `.editorconfig` defines style and naming; exceptions to analyzer rules are listed there with reasons.
- Central package versions in `Directory.Packages.props`; packages only from nuget.org (`nuget.config`).
- Check formatting: `dotnet format SupportHub.slnx --verify-no-changes`.
- LF line endings everywhere (`.gitattributes`).
- The .NET SDK is pinned in `global.json` (`rollForward: latestPatch`), so CI and developers build with the same
  analyzers; a newer feature band (which can add analyzer rules) is a deliberate change of that file.

## Continuous integration (GitHub Actions)

Two workflows in [`.github/workflows/`](.github/workflows):

| Workflow | When | Jobs (check names) |
|---|---|---|
| [`ci.yml`](.github/workflows/ci.yml) | every push, any branch (not for Markdown/`docs/`-only changes) | **.NET build + unit tests**, **UI typecheck + tests**, **Docker build (app / knowledge-sync-cron / mongo-backup)** |
| [`pr.yml`](.github/workflows/pr.yml) | PRs to `master` (not drafts), or by hand | **Integration tests**, **Detect AI changes**, **LLM evals + judge** |

- **.NET build + unit tests** - Release build of `SupportHub.slnx` (warnings are errors), fails if the build changed
  `openapi.json` (spec not committed), then `SupportHub.UnitTests` and `SupportHub.ApiTests`. TRX results are uploaded.
- **UI typecheck + tests** - `npm ci`, `typecheck`, `npm test`, and fails if `npm run gen:api` changes `schema.ts`.
- **Docker build** - builds the three images without pushing; layers are cached in the GitHub Actions cache.
  The `app` image restores NuGet from the project files alone, so a code change reuses the restored layer, and skips
  analyzers (the .NET job enforces them).
- **Integration tests** - `SupportHub.IntegrationTests` against `mongodb-atlas-local`, started by Testcontainers.
- **LLM evals + judge** (paid) - runs only when the PR changes something that affects model output
  (`SupportHub.Core/Ai/`, `samples/*/prompts.yaml`, the API's `appsettings.yaml`, `tests/evals/` runner, baseline or
  calibration, `test-cases/eval-cases/`), when the PR has the **`run-evals`** label, or when started by hand
  (Actions → PR checks → Run workflow, with the number of runs). It prints the `--dry-run` cost estimate to the job
  summary, then runs `--judge --max-cost-usd 1` against `tests/evals/baseline.json`: exit 1 (quality below baseline)
  or 2 (run not completed) fails the check. `summary.md` goes into the job summary; the whole results folder is the
  `eval-results` artifact (30 days) - download it to label verdicts in `judge-labeler.html`. CI never updates the
  baseline or archives a run; do that locally (see [LLM evaluations](#llm-evaluations-and-the-llm-judge)).

A newer push cancels the older run of the same branch/PR, except a paid eval run in progress.

**Repository setup (once):**

1. **Environment `evals`** (Settings → Environments) with the secret `ANTHROPIC_API_KEY` - preferably its own key with a
   spend limit in the Anthropic Console. Keep *Deployment branches* at *No restriction*, or PR branches can't read the
   key; *Required reviewers* is optional (a person approves each paid run). Fork PRs never get the key.
2. **Label `run-evals`** (Issues → Labels).
3. **Branch ruleset for `master`** (Settings → Rules → Rulesets): require a pull request, block force pushes and
   deletion, and require the status checks `.NET build + unit tests`, `UI typecheck + tests`, `Docker build (app)`,
   `Docker build (knowledge-sync-cron)`, `Docker build (mongo-backup)`, `Integration tests`, `LLM evals + judge`. A
   check can be picked only after it has run once; a skipped eval job counts as passed. Renaming a job means updating
   the ruleset, or PRs wait for a check that never reports.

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
- **Backups:** regular MongoDB backups off the database host (the Compose `mongo-backup` service, [docs/backups.md](docs/backups.md),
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
  are stored only as SHA-256 hashes, and SuperAdmins can revoke them ([auth spec](specs/capabilities/auth/spec.md)).

## Known gaps

- No operator assignment; users and roles change only with a config edit and restart.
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
