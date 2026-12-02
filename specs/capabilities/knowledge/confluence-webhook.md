---
title: Confluence webhook sync trigger
prefix: KNW
status: draft
version: 1
---

# Confluence webhook sync trigger

Sub-spec of [Knowledge](spec.md) (same `KNW` prefix). How it is built and how the Confluence Automation rule is set
up: [design.md](design.md#confluence-webhook).

## Purpose

Confluence edits reach the AI's knowledge only with the nightly sync (KNW-015) or when an operator presses *Sync now*.
Confluence calls SupportHub when a page changes, SupportHub queues the existing incremental sync, and the edit is
searchable within minutes. The nightly sync stays as the safety net for missed calls.

## Scope

- In: one inbound endpoint, authenticated by a shared secret, that queues an incremental `knowledge_sync` job.
  Primary sender: a Confluence Cloud Automation rule ("Send web request"); any sender that can POST with a custom
  header (Forge app, script) works, because the payload is ignored.
- Out: per-page targeted re-index (parsing page ids from the payload) - possible future; full syncs from the webhook;
  automatic creation or updating of the Automation rule (also not after the local quick-tunnel URL changes);
  HMAC-signed Data Center webhooks (Open question 2); the Markdown and uploads sources (they have their own triggers).

## Requirements

- **KNW-040** The system shall serve `POST /webhooks/confluence` only when `Confluence:WebhookSecret` is set and the Confluence source is configured (KNW-004, NFR-005); otherwise every request shall get 404 without reading the body or checking headers.
- **KNW-041** If the `X-Webhook-Secret` header is missing or not exactly equal to `Confluence:WebhookSecret` (ordinal, constant-time compare), the system shall respond 401, queue no job and not read the body.
- **KNW-042** When a request with the correct secret arrives, the system shall queue an incremental (`full: false`) `knowledge_sync` job under the queue rule of KNW-015 and respond 202, whatever the body (empty, JSON of any shape, non-JSON), content type and query string; a requested full sync (body or query `full`) shall be ignored.
- **KNW-043** If a `knowledge_sync` job is already waiting in the queue, a request with the correct secret shall get 202 and no new job shall be queued.
- **KNW-044** If no embeddings provider is configured (KNW-033), a request with the correct secret shall get 409 problem details (same message as `POST /api/knowledge/sync`) and no job shall be queued.
- **KNW-045** If the request body is larger than 64 KB, the system shall respond 413 and queue no job.
- **KNW-046** The system shall never parse, store, log or trace the request body or the `X-Webhook-Secret` value; per request it shall log one line with the outcome only (`queued`, `already queued`, `unauthorized`, `sync disabled`, `too large`).
- **KNW-047** If `Confluence:WebhookSecret` is set but shorter than 32 characters, the system shall log a warning at startup and keep the endpoint disabled (KNW-040).

## Acceptance criteria

- **KNW-040.a** Given `Confluence:WebhookSecret` is empty and Confluence is configured, when posting with any header, then the response is 404.
- **KNW-040.b** Given the secret is set but `Confluence:ApiToken` is empty, when posting with the correct secret, then the response is 404.
- **KNW-041.a** Given the endpoint is enabled, when posting without `X-Webhook-Secret`, then the response is 401 and no `knowledge_sync` job exists.
- **KNW-041.b** Given the endpoint is enabled, when posting with a wrong secret of the same length, a shorter one, or the right one in different case, then each response is 401.
- **KNW-042.a** Given no sync is queued, when posting with the correct secret and an empty body, then the response is 202 and one pending `knowledge_sync` job with `full: false` exists.
- **KNW-042.b** Given no sync is queued, when posting with the correct secret, body `not json` and `?full=true`, or body `{"full": true}`, then the response is 202 and the queued job has `full: false`.
- **KNW-043.a** Given a pending `knowledge_sync` job, when posting with the correct secret twice, then both responses are 202 and there is still exactly one pending `knowledge_sync` job.
- **KNW-044.a** Given Voyage is the provider and `Voyage:ApiKey` is empty, when posting with the correct secret, then the response is 409 and no job is queued.
- **KNW-045.a** Given the endpoint is enabled, when posting with the correct secret and a 65 KB body, then the response is 413 and no job is queued.
- **KNW-046.a** Given a body containing the marker `SECRET-PAGE-TITLE-123`, when posting with the correct secret, then neither the marker nor the secret value appears in captured log output, and one log line says `queued`.
- **KNW-047.a** Given `Confluence:WebhookSecret = "short"` and Confluence configured, when the app starts, then a warning naming `Confluence:WebhookSecret` (not its value) is logged and posting with `short` returns 404.

## Interfaces

- `POST /webhooks/confluence` - header `X-Webhook-Secret: <secret>`; body ignored (≤ 64 KB). Responses: 202 (queued or
  already queued), 401, 404 (disabled), 409 (sync disabled, problem details), 413. Listed in
  [api/spec.md](../api/spec.md) next to the channel webhooks; not called by the admin UI.
- Config: `Confluence:WebhookSecret` (secret, ≥ 32 characters, from user secrets / `.env` as `Confluence__WebhookSecret`; NFR-003).
- Job: existing `knowledge_sync` with `KnowledgeSyncPayload { full: false }`; no new collections or indexes.

## Traceability

| Req | Code | Tests |
| --- | --- | --- |
| KNW-040, KNW-041, KNW-045 | `Api/Endpoints/WebhookEndpoints.cs` (planned), `Integrations/Confluence/ConfluenceOptions.cs`, `Common/Helpers/WebhookSignature.cs` | `ConfluenceWebhookTests` (ApiTests, planned) |
| KNW-042, KNW-043 | `Api/Endpoints/WebhookEndpoints.cs`, `Core/Knowledge/KnowledgeSyncTrigger.cs` | `ConfluenceWebhookTests` (IntegrationTests, planned) |
| KNW-044 | `Api/Endpoints/WebhookEndpoints.cs` | `ConfluenceWebhookTests` (ApiTests, planned) |
| KNW-046 | `Api/Endpoints/WebhookEndpoints.cs` | `ConfluenceWebhookTests` (IntegrationTests, planned) |
| KNW-047 | `Integrations/DependencyInjection.cs` (`AddConfluence`) | `ConfluenceWebhookTests` (ApiTests, planned) |

## Open questions

1. Is "searchable within minutes" a target we should state and check (TC-KNW-033)? Proposed default: within 5 minutes of publishing, under normal load, checked manually only.
2. Must native Confluence **Data Center** webhooks work? They sign the body (HMAC) and cannot send a custom header. Proposed default: not in v1; add HMAC verification with the existing `WebhookSignature.IsValid` later if needed.
3. Minimum secret length 32 characters (KNW-047) - acceptable? Proposed default: yes (e.g. `openssl rand -hex 32` gives 64).
4. Debounce: a burst of edits queues at most one extra sync (KNW-043), but each sync lists all pages of `Confluence:SpaceKeys`. Proposed default: no extra rate limit or debounce in v1.
5. Should the Knowledge page / `GET /api/system/status` show that the webhook is enabled and when it was last called? Proposed default: not in v1 (log lines and the `sync_state` run time are enough).
