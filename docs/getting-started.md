# Getting started

How to run OmniChannelSupport locally: the one-command script, everything in Docker Compose, or the API and admin UI on
the host. Back to the [README](../README.md).

## Choose how to run it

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

MongoDB runs in Docker; the API and admin UI run on your machine. Embeddings come free from Ollama, and Claude writes
the drafts. Instagram and Telegram are optional and need a tunnel. Secrets go in .NET user secrets, never in the repo.

> **Shortcut:** `./scripts/dev/start-local.ps1` does all of this in Docker (Ollama, stack, tunnel, webhooks), using `.env`.

**You need:** .NET SDK 10.0.400+, Docker Desktop, [Ollama](#local-ollama-setup) with `bge-m3`, Node 22+.
For Instagram or Telegram also `cloudflared` (`winget install Cloudflare.cloudflared`).

### 1. Start MongoDB and Ollama

```powershell
docker compose up -d mongodb
ollama list            # bge-m3 must be listed; otherwise: ollama pull bge-m3
```

Port 27017 already taken (e.g. by MongoDB in WSL)? Publish the container on 27018 in an untracked
`docker-compose.override.yml` (`ports: ["127.0.0.1:27018:27017"]` under `services.mongodb`) and set
`Mongo:ConnectionString` to `mongodb://admin:supporthub-dev@localhost:27018/?directConnection=true&authSource=admin`.

### 2. Set secrets (once)

Each shop (`perfume`, `bags`) has its own settings:

```powershell
cd src/backend/SupportHub.Api
dotnet user-secrets set "Tenants:perfume:Anthropic:ApiKey" "<Anthropic API key>"
dotnet user-secrets set "Tenants:perfume:Embeddings:Provider" "Ollama"
dotnet user-secrets set "Auth:Google:ClientId" "<id>"
dotnet user-secrets set "Auth:Google:ClientSecret" "<secret>"
```

**Google sign-in:** in [Google Cloud Console](https://console.cloud.google.com/) create an OAuth client
(*Web application*) with origins `http://localhost:5080` and `http://localhost:5173`, and redirect URIs
`<origin>/signin-google` for both. On the consent screen (*Testing*), add the staff accounts as test users. Who can
sign in, and with which role, is set under `Auth` in `appsettings.yaml`; see [Sign-in and roles](auth.md).

### 3. Build the UI and run the API

```powershell
cd src/frontend; npm ci; npm run build          # into SupportHub.Api/wwwroot
cd ../backend/SupportHub.Api; dotnet run
```

Open **http://localhost:5080** and sign in there (not through the tunnel). `GET /api/t/perfume/system/status` should
show embeddings `bge-m3` and AI enabled. The sample knowledge base syncs on startup.

### 4. Try it without a messenger

Click **Simulate customer** in the inbox, or run `./samples/perfume-shop/simulate.ps1`. A draft appears about
5 seconds after the last message. Test questions: [`test-conversations.md`](../samples/perfume-shop/test-conversations.md).

### 5. Live Instagram or Telegram (optional)

Start a tunnel and keep it running. It prints `https://<random>.trycloudflare.com`, a new address on every start:

```powershell
cloudflared tunnel --url http://localhost:5080
```

**Instagram** (perfume shop):
1. Set `Tenants:perfume:Meta:AppSecret`, `Meta:VerifyToken` (any string), `Instagram:AccessToken` and `Instagram:AccountId`.
2. In the Meta app (*Instagram API → API setup*), set the webhook callback to `<tunnel>/webhooks/meta/instagram` with
   your verify token, and subscribe to `messages` and `messaging_postbacks`.
3. While the app is unpublished, add the sending account as **Instagram Tester** and accept the invite. In the
   business account, turn on *Message controls → Connected tools → Allow access to messages*.

**Telegram** (bags shop): create a test bot with [@BotFather](https://t.me/BotFather), then set
`Tenants:bags:Telegram:BotToken` and `Tenants:bags:Telegram:WebhookUrl` = `<tunnel>/webhooks/bags/telegram` and restart
the API. It registers the webhook on every start.

DM the account or bot: the conversation appears in the inbox and a draft follows a few seconds later.

**Nothing arriving?** The tunnel address probably changed. Update the Meta callback and the Telegram `WebhookUrl`, or
let `start-local.ps1` do it. `curl <tunnel>/health` must answer `ok`. For Telegram,
`Invoke-RestMethod "https://api.telegram.org/bot<token>/getWebhookInfo"` shows the last error. Stop the tunnel when
you're done, because anyone with the URL can reach the API.

### 6. Stop

`Ctrl+C` in the API and tunnel terminals, then `docker compose stop mongodb`. The data is kept; `docker compose down -v`
deletes it.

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
restore with `./scripts/dev/restore-mongo.ps1 [-Archive <name>] [-Database <db> [-ToDatabase <copy>]]`. Details: [backups.md](backups.md).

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

## Local Ollama setup

Ollama gives free, local embeddings ([ADR 0006](../specs/decisions/0006-ollama-local-embeddings.md)). It runs on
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
`Description`, `IconFile`, `Mongo:Database` and `Assistant:PromptsFile`; see [multi-tenancy.md](multi-tenancy.md).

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
`GRAFANA_PUBLIC_URL` for links in alert emails — see [Observability](observability-guide.md#setup-and-reference)
and `.env.example`.

Every integration is optional (NFR-005): missing configuration disables the feature instead of failing startup.
