---
title: HTTP API and realtime events
prefix: API
status: implemented
version: 11
---

# HTTP API and realtime events

## Purpose

The contract between the backend and the [admin UI](../admin-ui/spec.md). Enums are serialized as strings; dates are UTC ISO 8601.
The exact request/response schemas are in [`openapi.json`](openapi.json), generated from the code on every build (API-004).
The endpoints are ASP.NET Core MVC controllers with attribute routing, one per area (`Api/Controllers`); actions return
typed results, so the OpenAPI document lists every response.
Every endpoint except `/health`, `/health/ready`, the webhooks and `/auth/*` needs `Authorization: Bearer <access token>` and the role
listed in [auth/spec.md](../auth/spec.md) (AUTH-020..027): 401 without a valid token, 403 without the role.

## Requirements

- **API-001** Routes with `{id}` shall accept only 24-character hex ObjectIds; anything else returns 404.
- **API-002** Errors shall be returned as RFC 7807 problem details (`application/problem+json`).
- **API-003** The endpoints below shall exist with the listed results.
- **API-006** Every route in the table below except `/health`, `/health/ready`, `/api/tenants`, `/api/tenants/{id}/icon`, `/api/me`, `/api/auth/sessions*` and `/auth/*` shall be served under the tenant prefix: `/api/system/status` is `/api/t/{tenantId}/system/status`, and so on ([TEN-020](../tenancy/spec.md)); an unknown tenant returns 404 (TEN-021) and the routes without the prefix return 404.

| Method | Route | Result |
| --- | --- | --- |
| GET | `/health` | 200 `{ status }` (liveness, NFR-010) |
| GET | `/health/ready` | 200 / 503 `{ status, checks: [{ name, status }] }` (readiness: MongoDB ping, NFR-010) |
| POST | `/auth/refresh` (refresh cookie, `X-Requested-With: SupportHub`) | `AccessTokenDto` `{ accessToken, expiresAt }` / 401 / 403 (AUTH-005) |
| POST | `/auth/logout` (`X-Requested-With: SupportHub`) | 204 / 403 (AUTH-004) |
| GET | `/api/me` | `MeDto` `{ email, name, isSuperAdmin, tenants[{ id, role }] }` (AUTH-024) |
| GET | `/api/auth/sessions` | `SessionDto[]` (SuperAdmin, AUTH-027) |
| DELETE | `/api/auth/sessions/{id}` | 204 / 404 (SuperAdmin) |
| POST | `/api/auth/sessions/revoke-user` `RevokeUserSessionsRequest { email }` | `RevokedSessionsDto` `{ revoked }` / 400 (SuperAdmin, AUTH-027) |
| GET | `/api/tenants` | `TenantDto[]` `{ id, name, description, iconUrl }` ordered by id (TEN-023), only the tenants the user may access (AUTH-023) |
| GET | `/api/tenants/{id}/icon` | `image/svg+xml` with CSP `default-src 'none'; style-src 'unsafe-inline'` and `nosniff` / 404 (TEN-028) |
| GET | `/api/system/status` | `SystemStatusDto` `{ channels, ai, embeddings, knowledgeSources }` |
| GET | `/api/conversations?status&before&limit` | `ConversationDto[]` |
| GET | `/api/conversations/{id}` | `{ conversation, contact }` / 404 |
| DELETE | `/api/conversations/{id}` | 204 / 404 (TenantAdmin; permanent, INB-030) |
| GET | `/api/conversations/{id}/messages?before&limit` | `Message[]` newest first |
| GET | `/api/conversations/{id}/draft` | pending `Draft` / 204 |
| POST | `/api/conversations/{id}/messages` `{ text }` | 202 message / 400 / 404 / 409 (CHN-062) |
| POST | `/api/conversations/{id}/messages/template` `{ name, language, parameters[] }` | 202 message / 400 / 404 (CHN-065, CHN-066) |
| GET | `/api/channels/whatsapp/templates` | `WhatsAppTemplateDto[]` `{ name, language, body, parameterCount }` (CHN-034; empty when WhatsApp isn't configured) |
| POST | `/api/conversations/{id}/read` | 204 / 404 |
| POST | `/api/conversations/{id}/status` `{ status }` | 204 / 404 |
| POST | `/api/conversations/{id}/drafts/regenerate` | 202 / 404 |
| POST | `/api/drafts/{id}/approve` `{ finalText? }` | 202 message / 400 / 404 / 409 |
| POST | `/api/drafts/{id}/reject` `{ reason? }` | 204 / 404 / 409 |
| GET | `/api/knowledge/status` | `KnowledgeStatusDto` `{ chunkCount, sources[] }` |
| POST | `/api/knowledge/sync` `{ full }` | 202 / 409 (a sync is already queued) |
| GET | `/api/knowledge/documents` | `KnowledgeDocumentDto[]` (uploaded files, without content) |
| POST | `/api/knowledge/documents` multipart, field `files` (one or more `.md`) | `KnowledgeDocumentDto[]` / 400 |
| GET | `/api/knowledge/documents/{id}/content` | the Markdown file (`text/markdown`) / 404 |
| DELETE | `/api/knowledge/documents/{id}` | 204 / 404 |
| GET | `/api/knowledge/search?q&limit` | `KnowledgeHitDto[]` / 503 |
| GET | `/api/jobs?status&limit` | `Job[]` |
| POST | `/api/jobs/{id}/retry` | 202 / 409 |

`ConversationDto`: `id, contactId, channel, title, status, lastMessageAt, lastMessagePreview, unreadCount, isDrafting, lastDraftError, replyWindow { state, endsAt }` (CHN-061). `Draft`: `id, conversationId, triggerMessageIds, text, confidence, needsHuman, reason, uncovered, language, searchQuery, citations[], status, finalText, rejectReason, reviewedAt, model, usage, createdAt` (`uncovered`: DRF-011). `Message` has `template { name, language, parameters[] }` (null for normal messages).

Channel webhooks (`/webhooks/{tenantId}/telegram`, `/webhooks/{tenantId}/viber` per tenant, TEN-041; the shared Meta `/webhooks/meta/whatsapp`, `/webhooks/meta/instagram`, CHN-029) are called by the
channels, not the admin UI; their contract is in the [channel specs](../channels/spec.md). Each authenticates the sender before
parsing: Telegram by `X-Telegram-Bot-Api-Secret-Token` (CHN-015, CHN-016), Viber by `X-Viber-Content-Signature` (CHN-050), Meta by
`X-Hub-Signature-256` (CHN-026); a missing or wrong header is 401.
The Confluence webhook `POST /webhooks/confluence` (header `X-Webhook-Secret`; body ignored, ≤ 64 KB) is called by a
Confluence Automation rule (not implemented yet: that spec is a draft) and answers 202 (sync queued or already queued) / 401 / 404 (disabled) / 409 (sync disabled) /
413; its contract is in [knowledge/confluence-webhook.md](../knowledge/confluence-webhook.md) (KNW-040..047).

- **API-004** Every build shall regenerate the OpenAPI 3.1 document `openapi.json` in this folder. A change to it is an API change: it must come with a matching change to this spec (or be reverted). Development-only endpoints (simulator) are excluded.
- **API-005** Every `/api/*` endpoint shall declare its responses with named schemas, so the admin UI's types can be generated: every `GET` declares a JSON body for 200 (file downloads declare their media type instead, e.g. `text/markdown`), numbers are plain JSON numbers (strings like `"5"` are not accepted), and every property of a schema is listed as required (null when absent).

### Realtime

- **API-010** The SignalR hub `/hubs/t/{tenantId}/inbox` shall emit `inboxChanged` `{ entity: "conversation" | "message" | "draft", id, conversationId }` for every insert, update or replace in `conversations`, `messages` and `drafts`, and for every deleted conversation (INB-030; `entity: "conversation"`, the deletes of its messages and drafts are not sent), sourced from that tenant's MongoDB change stream (TEN-053).
- **API-011** The change stream shall resume after transient errors and restart from "now" when its resume point is lost.
- **API-012** The built admin UI shall be served from `wwwroot` with fallback to `index.html`.

## Acceptance criteria

- **API-001.a** `GET /api/t/perfume/conversations/not-an-id` returns 404.
- **API-006.a** Given tenant `perfume`, then `GET /api/t/perfume/jobs` is 200 and `GET /api/jobs` is 404.
- **API-005.a** Every `/api/*` GET operation in `/openapi/v1.json` has a 200 `application/json` response schema, or `text/markdown` for a file download; no schema is anonymous and no number is typed as a string.
- **API-010.a** Given a connected client, when a customer message is ingested, then the client receives `inboxChanged` for the message and the conversation.

## Traceability

| Req | Code | Tests |
| --- | --- | --- |
| API-001 | `Api/Controllers/ObjectIdRouteConstraint.cs` | `RoutingTests.Malformed_ids_and_unknown_api_routes_return_404` |
| API-006 | `Api/Controllers/*` (`[Route("api/t/{tenantId}/…")]`), `Api/TenantResolution.cs` | `RoutingTests.Api_routes_are_served_only_under_the_tenant_prefix`, `TenantRoutingTests` |
| API-002, API-012 | `Api/Program.cs` | `ReplyTests.Empty_reply_is_rejected_with_problem_details` |
| API-003 | `Api/Controllers/*` | `RoutingTests.Health_returns_ok` and the other API tests |
| API-004 | `Api/SupportHub.Api.csproj` (`OpenApiGenerateDocuments`), `Api/Program.cs` | build |
| API-005 | `Api/Controllers/*` (typed results), `Common/Dtos/*`, `Api/Mapping/DtoMappingRegister.cs` (Mapster), `Api/Program.cs` | `OpenApiTests`, `DtoMappingTests` |
| API-010, API-011 | `Api/Realtime/*` (`InboxChangeNotifier`: one watch per tenant), `DataLayer/Mongo/InboxChangeFeed.cs` | TC-API-005, TC-API-006 (planned) |

## Open questions

- Endpoints have no summaries yet.
