# SupportHub: drafting workflow, business logic and infrastructure

Nov 30, 2026

## At a glance

SupportHub is one .NET 10 API that receives customer messages from four messaging channels, drafts answers with Claude from the shop's knowledge base, and lets an operator review and send them from a web inbox. MongoDB holds all data and also serves as the job queue and the search engine.

```mermaid
flowchart LR
  CH[Messaging channels<br/>Telegram, WhatsApp, Instagram, Viber]
  UI[Operator UI<br/>React]
  subgraph API["SupportHub API (.NET 10)"]
    WH[Webhooks]
    JW[JobWorker<br/>send replies, sync]
    IA[Inbox API, SignalR]
    DW[DraftWorker<br/>AI drafts]
  end
  CH --> WH
  JW --> CH
  UI <--> IA
  API <--> M[(MongoDB<br/>data, queue, locks, search)]
  DW --> CL[Claude API<br/>Haiku, Sonnet]
  DW --> EM[Ollama / Voyage<br/>embeddings, rerank]
  API -- logs --> ES[(Elasticsearch)]
  API -- traces --> TP[(Tempo)]
  ES --> GR[Grafana]
  TP --> GR
```

The workers run inside the API process; nothing else needs deploying besides the data and monitoring containers.

## Life of a customer message

A message becomes a sent reply in six steps; only step 4 needs a person, and the slowest automatic step is the draft (about 4 seconds).

```mermaid
flowchart LR
  S1[1. Webhook arrives<br/>signature checked, duplicates ignored] --> S2[2. Message stored<br/>waiting operator, draft due in 5 s]
  S2 --> S3[3. Draft generated<br/>Haiku rewrite, search, Sonnet<br/>draft: Pending]
  S3 --> S4[4. Operator reviews<br/>approve, edit, reject or write]
  S4 --> S5[5. Reply queued<br/>message + send_reply job, one transaction]
  S5 --> S6[6. Sent to the channel<br/>up to 5 attempts; Sent or Failed]
  S4 -. new customer message .-> S2
```

One trace follows the message from step 1 to step 3 and from step 5 to step 6, so Grafana shows the whole path for a conversation.

### One draft, step by step

```mermaid
sequenceDiagram
  participant DW as DraftWorker
  participant DB as MongoDB
  participant H as Claude Haiku
  participant O as Ollama bge-m3
  participant S as Claude Sonnet
  participant UI as Operator UI (SignalR)
  DW->>DB: claim conversation (draftDueAt passed, lock 3 min)
  DW->>DB: read last 20 messages
  DW->>H: masked transcript, rewrite to search query
  H-->>DW: query
  DW->>O: embed query (cached 30 days)
  DW->>DB: vector search + full-text search, rank fusion
  DW->>S: top 5 sources + transcript (structured output)
  S-->>DW: answer, source_ids, confidence, needs_human
  DW->>DB: save draft (Pending, or Obsolete if a newer message arrived)
  DB-->>UI: change stream, inbox refreshes
```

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

- **Draft-first review.** After a burst of customer messages, one draft is made. The operator can approve it as is (status Approved), edit and send (Edited), reject it (Rejected) or ask for a new one (`drafts/regenerate`). Only one draft per conversation is pending; a newer draft, or any reply by the operator, marks older ones Obsolete.
- **Needs human.** Claude sets `needs_human` for refunds, account actions, legal or medical questions, upset customers, counterfeit or damage claims, and answers the knowledge base does not cover. The app also sets it when no sources were found. The inbox shows the flag and the reason.
- **Reply windows** (`ReplyWindow.cs`). Each channel decides when a free-form reply is allowed:

| Channel | Free-form reply allowed | After that |
| --- | --- | --- |
| WhatsApp | 24 hours after the customer's last message | Approved templates only |
| Instagram | 24 hours; up to 7 days as a human agent | Closed, no reply possible |
| Telegram, Viber, simulator | Always |  |

- **WhatsApp templates.** Outside the 24 hours, the operator picks an approved template (`/api/channels/whatsapp/templates`); name, language and parameter count are checked before sending.
- **Conversation status.** Waiting for operator, waiting for customer, or closed; a new customer message puts it back to waiting for operator.
- **Atomic replies.** A reply is saved as an outbound message and a `send_reply` job in one MongoDB transaction, so a reply is never lost or sent twice when the API restarts.

## Background work

All slow or retryable work runs in background services inside the API process, coordinated through MongoDB, so several API instances can run without double work.

| Worker | What it does | Coordination | Timing |
| --- | --- | --- | --- |
| `DraftWorker` | Claims a conversation whose draft is due and generates the draft | Claim by `findOneAndUpdate`, lock of 3 minutes on the conversation | Waits 5 s after the last customer message (`Inbox:DraftDebounce`); polls every 1 s |
| `JobWorker` | Runs queued jobs: `send_reply`, `knowledge_sync` | Job is locked for the handler timeout + 30 s | Polls every 1 s when idle |
| `KnowledgeStartupSync` | Enqueues an incremental knowledge sync | Named lock in `locks`, so only one instance queues it | At startup; uploads, deletes and the daily `knowledge-sync-cron` call queue one too |
| Telegram / Viber webhook registrars | Register the webhook URL with Telegram and Viber |  | Startup |

**Job retries.** A failed job is retried after 5 s × 2^(attempt − 1), capped at 10 minutes: 5 s, 10 s, 20 s, 40 s. After the last attempt (5 for replies, 3 for knowledge sync), or on a permanent error such as a closed reply window, the job becomes **dead** and the message is marked as failed. Dead jobs trigger the *Dead job* alert in Grafana.

| Job | Timeout | Attempts |
| --- | --- | --- |
| `send_reply` | 60 s | 5 |
| `knowledge_sync` | 30 min | 3 |

```mermaid
stateDiagram-v2
  [*] --> Pending: enqueued (same transaction as the message)
  Pending --> Running: JobWorker locks it
  Running --> Done: handler succeeded
  Running --> Pending: failed, retry after backoff
  Running --> Dead: attempts used up or permanent error
  Done --> [*]: removed after 7 days
  Dead --> [*]: Dead job alert
```

A draft that was being written when an operator replied or the customer wrote again is saved as Obsolete, not shown. Messages that arrive while a draft is being written set a new due time, so the conversation gets a fresh draft afterwards.

## Channels

Every channel is an adapter (`src/backend/SupportHub.Integrations/<name>`) that turns the provider's events into one inbound message shape and sends replies back; the rest of the app does not know which channel it is.

| Channel | Receives | Sends | Notes |
| --- | --- | --- | --- |
| Telegram | Webhook `/webhooks/telegram` | Bot API | Webhook registered at startup ([ADR 0012](../specs/decisions/0012-telegram-webhook-only.md)) |
| WhatsApp | Webhook `/webhooks/whatsapp` (Meta) | Graph API | Signed with the Meta app secret; 24-hour window, templates |
| Instagram | Webhook `/webhooks/instagram` (Meta) | Graph API | Same signature check; 24-hour / 7-day window |
| Viber | Webhook `/webhooks/viber` | Viber REST API | Webhook registered at startup |
| Simulator | `/api/simulator` endpoints | Stored only | For demos and tests without real accounts |

Meta webhooks answer the GET verification handshake with the verify token and reject POSTs whose signature does not match. Duplicate deliveries are detected by the provider's message id and ignored. Locally, Meta, Telegram and Viber reach the API through a Cloudflare tunnel (see the README).

## Data model

Everything lives in one MongoDB database; no other database is used.

| Collection | Holds | Kept |
| --- | --- | --- |
| `contacts` | One customer per channel identity: name, channel id | Forever |
| `conversations` | One thread per contact: status, last message preview, reply window, draft due time, draft lock, trace context | Forever |
| `messages` | Inbound and outbound messages, attachments, delivery status (pending, sent, failed) | Forever |
| `raw_events` | Original webhook payloads, for debugging and replays | 90 days |
| `drafts` | AI drafts: text, confidence, needs human, reason, citations, tokens, status | Forever |
| `jobs` | The job queue: type, payload, status, attempts, next run, trace context | 7 days after done |
| `knowledge_chunks` | Knowledge base chunks with embeddings; vector and full-text search indexes | Replaced at each sync |
| `embedding_cache` | Embeddings of search queries | 30 days |
| `sync_state` | Last knowledge sync per source | Forever |
| `locks` | Named locks, such as the knowledge sync scheduler | Until they expire |

Indexes and TTLs are created at startup by `MongoIndexInitializer`. Transactions need a replica set, which the `mongodb` container provides.

## Infrastructure

`docker compose up -d --build` starts the whole stack: five containers, and the operator UI at http://localhost:5080.

| Container | Image | Port | Role |
| --- | --- | --- | --- |
| `api` | Built from `src/backend/SupportHub.Api/Dockerfile` | 5080 | .NET 10 API, background workers, and the built React operator UI |
| `knowledge-sync-cron` | Built from `docker/knowledge-sync-cron` (Alpine, crond, curl) | — | Calls `POST /api/knowledge/sync` daily (`KNOWLEDGE_SYNC_CRON`, default 03:00 in `KNOWLEDGE_SYNC_TZ`) |
| `mongodb` | MongoDB Atlas Local (mongot) | 27017 | All data, vector and full-text search, transactions |
| `elasticsearch` | Elasticsearch 9 | 9200 (localhost only) | Logs, 15 days |
| `tempo` | Grafana Tempo | 3200, 4317 | Traces, 5 days |
| `grafana` | Grafana | 3000 | Dashboards, alerts, playlist |

Outside Docker: **Ollama** on the host (embeddings, model `bge-m3`), the **Anthropic API** (drafts), optionally **Voyage** (reranking), and a **Cloudflare tunnel** so Meta, Telegram and Viber can reach the local API.

**Configuration and secrets.** Settings are in `appsettings.json`; secrets never are. Locally they live in .NET user secrets; for Docker in `.env` (template: `.env.example`): `Anthropic__ApiKey`, Meta app secret and verify token, channel tokens, `Voyage__ApiKey`, and the `ALERT_*` mail settings. Real-time inbox updates go to the UI over SignalR (`/hubs/inbox`), driven by MongoDB change streams.

**Running.** `docker compose up -d --build` for everything; or `dotnet run --project src/backend/SupportHub.Api` with only the data containers up. Tests: `dotnet test` (unit, API and integration, 116 in total). There is no production deployment yet.

## Known gaps

- No sign-in for the operator UI or API; anyone who can reach port 5080 can read and reply.
- One region, one MongoDB node; no backups configured.
- Reranking is off until a Voyage key is set.
- Personal data masking misses names, addresses and local phone numbers.
- No metrics store; see [the Prometheus plan](prometheus-plan.md) for when to add one.
- The local setup depends on a Cloudflare quick tunnel whose URL changes on every restart, so the Meta webhook must be updated and the API restarted with the new Telegram and Viber webhook URLs.
