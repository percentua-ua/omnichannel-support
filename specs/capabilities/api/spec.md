---
title: HTTP API and realtime events
prefix: API
status: implemented
version: 3
---

# HTTP API and realtime events

## Purpose

The contract between the backend and the [admin UI](../admin-ui/spec.md). Enums are serialized as strings; dates are UTC ISO 8601.
The exact request/response schemas are in [`openapi.json`](openapi.json), generated from the code on every build (API-004).

## Requirements

- **API-001** Routes with `{id}` shall accept only 24-character hex ObjectIds; anything else returns 404.
- **API-002** Errors shall be returned as RFC 7807 problem details.
- **API-003** The endpoints below shall exist with the listed results.

| Method | Route | Result |
| --- | --- | --- |
| GET | `/health` | 200 `{ status }` |
| GET | `/api/system/status` | `SystemStatusDto` `{ channels, ai, embeddings, knowledgeSources }` |
| GET | `/api/conversations?status&before&limit` | `ConversationDto[]` |
| GET | `/api/conversations/{id}` | `{ conversation, contact }` / 404 |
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

`ConversationDto`: `id, contactId, channel, title, status, lastMessageAt, lastMessagePreview, unreadCount, isDrafting, lastDraftError, replyWindow { state, endsAt }` (CHN-061). `Message` has `template { name, language, parameters[] }` (null for normal messages).

Channel webhooks (`/webhooks/telegram`, `/webhooks/whatsapp`, `/webhooks/instagram`, `/webhooks/viber`) are called by the
channels, not the admin UI; their contract is in the [channel specs](../channels/spec.md).

- **API-004** Every build shall regenerate the OpenAPI 3.1 document `openapi.json` in this folder. A change to it is an API change: it must come with a matching change to this spec (or be reverted). Development-only endpoints (simulator) are excluded.
- **API-005** Every `/api/*` endpoint shall declare its responses with named schemas, so the admin UI's types can be generated: every `GET` declares a JSON body for 200 (file downloads declare their media type instead, e.g. `text/markdown`), numbers are plain JSON numbers (strings like `"5"` are not accepted), and every property of a schema is listed as required (null when absent).

### Realtime

- **API-010** The SignalR hub `/hubs/inbox` shall emit `inboxChanged` `{ entity: "conversation" | "message" | "draft", id, conversationId }` for every insert, update or replace in `conversations`, `messages` and `drafts`, sourced from a MongoDB change stream.
- **API-011** The change stream shall resume after transient errors and restart from "now" when its resume point is lost.
- **API-012** The built admin UI shall be served from `wwwroot` with fallback to `index.html`.

## Acceptance criteria

- **API-001.a** `GET /api/conversations/not-an-id` returns 404.
- **API-005.a** Every `/api/*` GET operation in `/openapi/v1.json` has a 200 `application/json` response schema, or `text/markdown` for a file download; no schema is anonymous and no number is typed as a string.
- **API-010.a** Given a connected client, when a customer message is ingested, then the client receives `inboxChanged` for the message and the conversation.

## Traceability

| Req | Code | Tests |
| --- | --- | --- |
| API-001 | `Api/Endpoints/ObjectIdRouteConstraint.cs` | — |
| API-002, API-012 | `Api/Program.cs` | — |
| API-003 | `Api/Endpoints/*` | — |
| API-004 | `Api/SupportHub.Api.csproj` (`OpenApiGenerateDocuments`), `Api/Program.cs` | build |
| API-005 | `Api/Endpoints/*` (typed results), `Common/Dtos/*`, `Api/Mapping/DtoMappingRegister.cs` (Mapster), `Api/Program.cs` | `OpenApiTests`, `DtoMappingTests` |
| API-010, API-011 | `Api/Realtime/*`, `DataLayer/Mongo/InboxChangeFeed.cs` | — |

## Open questions

- Endpoints have no summaries yet (`WithSummary`).
