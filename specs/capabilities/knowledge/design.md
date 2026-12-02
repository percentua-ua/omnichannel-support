# Knowledge — design

How the requirements in [spec.md](spec.md) are implemented. Can change without a spec change as long as the requirements hold.

## Sync pipeline

```
IKnowledgeSource.ListAsync ──► compare with sync_state + chunk versions
   │ changed / new                         │ not listed any more
   ▼                                       ▼
LoadSectionsAsync ─► TextChunker ─► IEmbeddingClient (Voyage 64 / Ollama 32 per batch) ─► upsert chunks ─► delete leftover indexes
                                                                   delete chunks of the document
```

- One `KnowledgeSyncService` run handles all registered sources; each source has its own `sync_state` document.
- `IEmbeddingClient` is resolved from `Embeddings:Provider`: `VoyageClient` (`POST /embeddings`) or `OllamaClient`
  (`POST /api/embed`, `truncate: true`, no query/document distinction). Both check the vector length (KNW-019).
- `knowledge_sync` jobs are queued at startup (one instance, via the `knowledge-sync-startup` lock), by uploads and deletes, by `POST /api/knowledge/sync`, and daily by the `knowledge-sync-cron` container calling that endpoint; the job worker runs them.

## Search pipeline

```
query ─► QueryEmbeddingCache (embedding_cache, TTL 30 d) ─► $vectorSearch (knowledge_vector)  ─┐
      └──────────────────────────────────────────────────► $search (knowledge_text)          ─┴► RankFusion (k=60) ─► Voyage rerank (if key) ─► top K
```

## Indexes

| Collection | Index | Definition |
| --- | --- | --- |
| `knowledge_chunks` | `knowledge_vector` (vectorSearch) | `embedding` cosine, provider dimensions (`Voyage:Dimensions` / `Ollama:Dimensions`), scalar quantization; filter fields `source`, `spaceKey`; updated at startup when the size differs |
| `knowledge_chunks` | `knowledge_text` (search) | static mapping: `title`, `text` as `string` |
| `knowledge_chunks` | `source_sourceId` (regular) | `{ source: 1, sourceId: 1 }` |

## Chunk document

`_id = "<source>:<sourceId>:<chunkIndex>"`, `source`, `sourceId`, `sourceVersion`, `chunkIndex`, `spaceKey`
(Confluence space or Markdown scope), `title`, `headingPath[]`, `url`, `text`, `embedding[]`, `embeddingModel`, `updatedAt`.

## Confluence webhook

Implements [confluence-webhook.md](confluence-webhook.md) (KNW-040..047, draft).

```
Confluence Automation rule ──POST /webhooks/confluence (X-Webhook-Secret)──► WebhookEndpoints
   enabled? (secret ≥ 32 chars + ConfluenceOptions.IsEnabled) ── no ──► 404
   WebhookSignature.SecretMatches (FixedTimeEquals) ─────────────── no ──► 401
   body > 64 KB ─────────────────────────────────────────────────── yes ─► 413
   IEmbeddingClient.IsEnabled ───────────────────────────────────── no ──► 409
   KnowledgeSyncTrigger.TriggerAsync(full: false) ─► 202 (true = queued, false = already queued)
```

- Lives in `WebhookEndpoints` under `/webhooks/*`, next to the channel webhooks: same 404-when-disabled / 401-on-bad-secret
  pattern, outside `/api/*`, so a future sign-in for the admin API (ADR 0013 consequence) doesn't lock Confluence out,
  and API-005 (typed `/api/*` schemas) doesn't apply. Like the channel webhooks it appears in `openapi.json` (API-004);
  declare 202/401/404/409/413 so the generated document is accurate.
- The secret check reuses `WebhookSignature.SecretMatches` (ordinal, constant time, false for an empty expected secret).
  Checks run before the body is read; the body is then discarded unread, but limited with
  `RequestSizeLimit(64 * 1024)` (or `IHttpMaxRequestBodySizeFeature`) and drained so a declared or streamed oversize
  body returns 413.
- `Confluence:WebhookSecret` is a new `ConfluenceOptions.WebhookSecret`; add `IsWebhookEnabled => IsEnabled &&
  WebhookSecret.Length >= 32`. `AddConfluence` logs the KNW-047 warning when a secret is set but too short.
- No new job type, collection or index: `KnowledgeSyncTrigger` already enforces "at most one waiting sync" (KNW-015),
  which makes the webhook idempotent and absorbs bursts of edits (one running + one waiting sync, never more).
- Why incremental only: the incremental sync lists every page of `Confluence:SpaceKeys` and re-embeds pages whose
  version number changed, deletes chunks of pages no longer listed (trashed, moved out of the spaces) and re-adds
  restored pages (no chunks → not current). That covers every Automation trigger without trusting the payload.
- Log line (KNW-046): `Confluence webhook: {Outcome}` - no body, no headers, no client-supplied values.
- Future (out of scope): per-page re-index from `{{page.id}}` in the payload, which would need a source method to
  load one page and must still verify the page is in `Confluence:SpaceKeys`.

### Setting up the Confluence Cloud Automation rule

1. Generate a secret (≥ 32 chars, e.g. `openssl rand -hex 32`) and set `Confluence__WebhookSecret` in `.env`
   (container; then `docker compose up -d api`) or `Confluence:WebhookSecret` in user secrets (`dotnet run`).
2. Confluence → *Space settings* → *Automation* (or global *Automation* for several spaces) → *Create rule*.
3. Triggers: *Page published*, *Page updated*, *Page trashed*, *Page restored*, *Page moved* (one rule per trigger
   if the plan doesn't allow several triggers). Scope the rule to the spaces in `Confluence:SpaceKeys`.
4. Action *Send web request*: URL `https://<public host>/webhooks/confluence`, method `POST`, body *Empty* (or
   custom `{}`; never include page content), header `X-Webhook-Secret` = the secret, marked *Hidden*.
5. Validate with the rule's *Validate* button: expect 202. 401 = wrong secret; 404 = secret or Confluence not
   configured on that instance; 409 = no embeddings provider.
6. The URL must be stable. The local quick-tunnel URL changes on every `start-local.ps1` run and the rule is **not**
   updated automatically: for local testing edit the URL by hand after each start, or use *Sync now*; production
   needs the real public host. Missed calls are caught by the nightly `knowledge-sync-cron` run.
