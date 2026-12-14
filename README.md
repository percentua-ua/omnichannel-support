# OmniChannelSupport

A multi-tenant customer-support inbox with AI-drafted replies, primarily for online shops that
handle customer questions on several messengers and want to spend less time on routine answers. Each shop (tenant) has
its own channels, knowledge base and database. The AI drafts the reply, and a person sends it.

## Contents

- [Demos](#demos)
- [Features](#features)
- [Architecture](#architecture)
- [How a message flows](#how-a-message-flows)
- [Quick start](#quick-start)
- [Documentation](#documentation)
- [Known gaps](#known-gaps)

## Demos

<table>
  <tr>
    <th width="50%">The app</th>
    <th width="50%">How AI replies are tested</th>
  </tr>
  <tr>
    <td><a href="docs/media/omnichannelsupport-demo.mp4"><img src="docs/media/omnichannelsupport-demo.png" alt="Watch the app demo"></a></td>
    <td><a href="docs/media/evals-demo.mp4"><img src="docs/media/evals-demo.png" alt="Watch the evals demo"></a></td>
  </tr>
  <tr>
    <td valign="top">An Instagram question answered from Confluence, a new Markdown file used at once, a photo question,
    sign-in sessions, and Grafana dashboards, logs and traces. 3.5 min.</td>
    <td valign="top">Golden cases, code checks, an LLM judge calibrated against human labels, and the GitHub Actions
    check on every pull request (1 USD cost cap). 3 min. <a href="docs/development.md#llm-evaluations-and-the-llm-judge">More</a></td>
  </tr>
</table>

## Features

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
- **Tested AI quality.** Every change to prompts or AI code runs LLM evals in CI: golden answers, code checks and
  a calibrated LLM judge, compared with a baseline.
- **Observability.** Logs are stored in Elasticsearch, traces (MongoDB commands included) in Grafana Tempo and metrics
  (MongoDB load) in Prometheus, with Grafana dashboards, cost tables, email alerts and liveness/readiness endpoints.

> **Spec-driven.** Behaviour is defined in [`specs/`](specs/README.md) first; code and tests implement it.
> Test cases live in [`test-cases/`](test-cases/README.md). Read those before changing behaviour.

## Architecture

One deployable (`SupportHub.Api`) hosts the HTTP API, SignalR hub and all background workers. MongoDB is the only
infrastructure: data, vectors, full-text search, job queue, locks and change events
([ADR 0001](specs/decisions/0001-mongodb-only.md)). Every worker is safe to run in several instances.

```mermaid
flowchart LR
    subgraph CH["Customer channels"]
        direction LR
        IG["Instagram"]
        WA["WhatsApp"]
        TG["Telegram"]
        VB["Viber"]
        SIM["Simulator<br/>(local tests)"]
    end
    UI["Admin UI<br/>(React)"]

    subgraph api["SupportHub.Api (one deployable)"]
        direction TB
        REST["① API<br/>REST + live updates"]
        INGEST["② Inbox<br/>saves messages and replies"]
        DRAFT["③ AI drafts<br/>search knowledge, ask Claude"]
        JOBS["④ Jobs<br/>send replies, sync knowledge"]
        SYNC["⑤ Knowledge sync<br/>splits and embeds pages"]
        NOTIFY["⑥ Change notifier<br/>pushes inbox changes"]
        REST --> INGEST
    end

    MONGO[("MongoDB<br/>data, vectors, search,<br/>jobs, locks")]

    CLAUDE["Claude<br/>(Anthropic API)"]
    EMB["Voyage or Ollama<br/>embeddings, rerank"]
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

| Box | In code (`SupportHub.Api` and the projects it hosts) |
| --- | --- |
| ① API | MVC controllers, OpenAPI, SignalR hub `/hubs/t/{tenantId}/inbox` |
| ② Inbox | `InboxIngestService` (webhook messages), `ReplyService` (approve, edit, send), `InboxQueries` |
| ③ AI drafts | `DraftWorker` → `DraftService` → `KnowledgeSearchService` |
| ④ Jobs | `JobWorker` with the `send_reply` and `knowledge_sync` handlers |
| ⑤ Knowledge sync | `KnowledgeStartupSync` → `KnowledgeSyncService` |
| ⑥ Change notifier | `InboxChangeNotifier` (MongoDB change stream → SignalR), webhook registrars |
| MongoDB | MongoDB 8.3+ replica set with `mongot` (Vector Search and full-text search) |

Logs go to Elasticsearch, traces to Grafana Tempo and MongoDB load metrics to Prometheus; Grafana reads all three.
Projects, repository layout, data model and background work: [docs/architecture.md](docs/architecture.md).

## How a message flows

```mermaid
sequenceDiagram
  participant C as Customer
  participant API as SupportHub.Api
  participant DW as DraftWorker
  participant AI as Search + Claude
  participant OP as Operator
  C->>API: message (webhook)
  API->>API: store in one transaction, draft due in 5 s
  DW->>AI: rewrite query, hybrid search, draft
  AI-->>DW: answer, sources, needs_human
  DW-->>OP: draft (live via SignalR)
  OP->>API: approve, edit or reject
  API->>C: send_reply job (retried with backoff)
```

A burst of messages gets one draft, and nothing is sent until an operator approves it. Step by step, with traces and
draft states: [architecture.md → Life of a customer message](docs/architecture.md#life-of-a-customer-message).

## Quick start

Needs Docker; for host development also .NET SDK 10.0.400+ and Node 22+.

```powershell
# One command (Windows): Ollama, Compose stack, Cloudflare tunnel, Instagram/Telegram webhooks
./scripts/dev/start-local.ps1          # -NoTunnel for local only
./scripts/dev/stop-local.ps1

# Or the full stack in Docker (copy .env.example to .env and fill in the keys first)
docker compose up -d --build           # admin UI + API on http://localhost:5080, Grafana on :3000

# Or API and UI on the host (secrets via dotnet user-secrets)
docker compose up -d mongodb
cd src/backend/SupportHub.Api; dotnet run          # http://localhost:5080
cd src/frontend; npm install; npm run dev          # 2nd terminal, repo root: http://localhost:5173
```

Then click **Simulate customer** in the inbox, or run `./samples/perfume-shop/simulate.ps1`. Step-by-step setup,
secrets, Ollama, live Instagram/Telegram and every setting: [docs/getting-started.md](docs/getting-started.md).

## Documentation

| Page | What's in it |
| --- | --- |
| [Getting started](docs/getting-started.md) | Running locally step by step, Docker Compose, Ollama, live channels, configuration reference |
| [Architecture](docs/architecture.md) | Projects and repository layout, life of a message, business rules, background work, API, data model, known gaps |
| [Sign-in and roles](docs/auth.md) | Google OAuth, roles per tenant, tokens and sessions, revoking access, troubleshooting |
| [Development](docs/development.md) | Tests, LLM evals and the LLM judge, workflow, code quality, CI (GitHub Actions), secret scanning |
| [Deployment](docs/deployment.md) | Production checklist, security and privacy |
| [Multi-tenancy](docs/multi-tenancy.md) | Several shops in one app: tenant in the URL, database per tenant, per-tenant settings |
| [RAG and reranking](docs/rag-and-reranking.md) | Knowledge sources and uploads, indexing, hybrid search, reranking, tuning |
| [LLM usage](docs/llm-usage.md) | Which Claude model does what, prompts, tokens and cost, caching |
| [Observability guide](docs/observability-guide.md) | Daily Grafana check, dashboards, alerts, queries, plus how logs, traces and metrics are wired |
| [Backups](docs/backups.md) | Daily MongoDB backups of the Compose stack and restoring |
| [Prometheus plan](docs/prometheus-plan.md) | Future: request, AI and business metrics in Prometheus |
| [Future improvements](docs/future-improvements.md) | Ideas and follow-ups with their status: in progress, spec written, idea |
| [Specs](specs/README.md) | Requirements, API spec and decisions (ADRs); the source of truth for behaviour |

## Known gaps

- No operator assignment; users and roles change only with a config edit and restart.
- WhatsApp and Viber haven't been tried against live accounts yet; Instagram passed live end to end.
- Readiness checks MongoDB only; metrics cover MongoDB load, not requests or AI calls yet.

Full list: [architecture.md → Known gaps](docs/architecture.md#known-gaps).
