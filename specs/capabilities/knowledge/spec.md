---
title: Knowledge sync and search
prefix: KNW
status: implemented
version: 7
---

# Knowledge sync and search

## Purpose

Mirror the company's knowledge base into MongoDB and find the passages relevant to a customer question.

## Requirements

### Sources

Knowledge is per tenant ([TEN-052](../tenancy/spec.md)): each tenant has its own sources, configured under `Tenants:<id>:` (`Tenants:perfume:MarkdownKnowledge:Path`, `Tenants:bags:Confluence:SpaceKeys`, …), its own chunks and sync state, and the routes below are under `/api/t/{tenantId}`.

- **KNW-001** A knowledge source shall list all documents in scope (id, version, title, URL, scope) and load a document as heading-scoped sections. A document not listed is considered deleted.
- **KNW-002** Markdown source: every `*.md` file under `MarkdownKnowledge:Path` (recursive, relative to the content root). The first `# H1` is the title (file name otherwise), the version is a hash of the content, headings inside code fences are ignored.
- **KNW-003** When the Markdown folder doesn't exist, the sync shall fail instead of deleting the index.
- **KNW-005** Uploads source (`uploads`): Markdown files uploaded through `POST /api/t/{tenantId}/knowledge/documents` or the admin UI, stored in `knowledge_documents`. Always enabled. The title is the first `# H1` (file name otherwise), the version is a hash of the content, and citations link to `/api/t/{tenantId}/knowledge/documents/{id}/content`. See [ADR 0013](../../decisions/0013-uploaded-knowledge-and-daily-sync.md).
- **KNW-006** An upload shall accept one or more `.md` files of at most 1 MB each, UTF-8 text, not empty, with distinct names; otherwise nothing is stored and the response is 400 naming the file. Only the file name is kept (no folders); a file with an existing name replaces that document. An upload shall store all its files or none, also when a write fails.
- **KNW-007** Every upload and delete shall queue an incremental sync (when an embeddings provider is configured), so the change is searchable without waiting for the daily sync.
- **KNW-004** Confluence source: current pages of `Confluence:SpaceKeys` via REST API v2; the version is the page version number. Storage format is converted to text: headings define sections, lists become `- ` lines, table rows become `a | b`, panel and code macro bodies are kept, navigation macros (toc, children, jira, …) are dropped.

### Sync

- **KNW-010** A sync shall re-index a document when its version or the embedding model changed, or when a full sync is requested; unchanged documents are skipped.
- **KNW-011** Chunks of deleted documents shall be removed.
- **KNW-012** Re-indexing shall upsert chunks by deterministic id (`source:sourceId:chunkIndex`) and then delete leftover higher indexes, so a document is never missing from search. Both steps run in one transaction, so a failed re-index leaves the old chunks (and the old version on chunk 0, which KNW-010 compares) and the next sync re-indexes the document again.
- **KNW-013** Sections shall be packed into chunks of at most 2,400 characters; small sections are merged, larger ones split by paragraph, sentence, then word, with ~300 characters overlap between pieces of one section. Empty sections are skipped.
- **KNW-014** Each chunk shall be embedded as `"<title> > <heading path>\n\n<text>"` with the selected embeddings provider (KNW-017); Voyage gets `input_type: document` and `Voyage:Dimensions`.
- **KNW-015** The sync shall run per tenant as a `knowledge_sync` job on startup, after uploads and deletes (KNW-007), and on demand (`POST /api/t/{tenantId}/knowledge/sync`). The daily run comes from the `knowledge-sync-cron` container, which on `KNOWLEDGE_SYNC_CRON` (default `0 3 * * *`) in `KNOWLEDGE_SYNC_TZ` (default `UTC`) reads `GET <KNOWLEDGE_SYNC_API>/api/tenants` (default `http://api:8080`) with `Authorization: Bearer <KNOWLEDGE_SYNC_TOKEN>` (the API service token, [AUTH-026](../auth/spec.md)) and calls that endpoint for every tenant, continuing after a failed tenant and exiting non-zero if any failed. At most one sync per tenant may wait in the queue; a sync requested while another runs is queued behind it.
- **KNW-016** Each sync shall record per source: last run, last success, documents seen/changed/deleted, chunks written, last error.

### Embeddings provider

- **KNW-017** `Embeddings:Provider` shall select the provider for chunk and query embeddings: `Voyage` (default) or `Ollama`. The chunk's `embeddingModel`, the query cache key and the vector index size come from the selected provider.
- **KNW-018** The Ollama provider shall call `POST <Ollama:BaseUrl>/api/embed` (default `http://localhost:11434/`) with `Ollama:EmbeddingModel` (default `bge-m3`) in batches of `Ollama:BatchSize` (default 32), without an API key; it is configured whenever `Ollama:BaseUrl` and `Ollama:EmbeddingModel` are set.
- **KNW-019** If a provider returns a vector whose length differs from its configured dimensions (`Voyage:Dimensions`, `Ollama:Dimensions`, default 1024), the embedding call shall fail with an error naming the model and both sizes.
- **KNW-020** When the `knowledge_vector` index exists with a vector size different from the selected provider's dimensions, the system shall update the index definition at startup.

### Search

- **KNW-030** Search shall run vector search (20 results from 200 candidates) and full-text search on title + text (20 results), merge them with reciprocal rank fusion (k = 60), rerank the top 20 with `Voyage:RerankModel` and drop results below `Voyage:MinRelevance` (default 0.3).
- **KNW-031** Without a rerank model or without `Voyage:ApiKey`, results shall be returned in fusion order (this includes Ollama embeddings without a Voyage key).
- **KNW-032** Query embeddings shall be cached for 30 days.
- **KNW-033** When the selected embeddings provider is not configured (Voyage without `Voyage:ApiKey`), search shall return no results and sync shall be disabled (drafts then go to a human, DRF-007).

## Acceptance criteria

- **KNW-002.a** Given `# Shipping` / `## Prices` / `### Free shipping`, then the last section's heading path is `["Prices", "Free shipping"]` and the title is `Shipping`.
- **KNW-003.a** Given a wrong `MarkdownKnowledge:Path`, when syncing, then the sync fails and existing chunks remain.
- **KNW-006.a** Given `notes.txt`, when uploaded, then the response is 400 and nothing is stored.
- **KNW-006.b** Given `shipping.md` is uploaded twice with different content, then one document remains, with the second content and the same id.
- **KNW-006.c** Given a stored `a.md`, when uploading `b.md` and `c.md` fails while writing `c.md`, then only `a.md` remains, with its content unchanged.
- **KNW-010.a** Given an unchanged file, when syncing again, then `documentsChanged` is 0.
- **KNW-011.a** Given a file is deleted, when syncing, then its chunks are gone.
- **KNW-012.a** Given an indexed document that changed, when re-indexing fails after the upsert, then its chunks keep the old text and version, and the next incremental sync re-indexes it.
- **KNW-013.a** Given a 30-sentence section and max 100 characters, then every chunk is ≤ 100 characters.
- **KNW-015.a** Given tenants `perfume` and `bags`, when the cron schedule fires, then `POST /api/t/bags/knowledge/sync` and `POST /api/t/perfume/knowledge/sync` are each called once; given the first answers 500, the second is still called and the run exits non-zero.
- **KNW-017.a** Given `Embeddings:Provider = Ollama`, then embeddings use the Ollama model `bge-m3`; given no provider, they use Voyage.
- **KNW-018.a** Given `Ollama:BatchSize = 2` and 3 inputs, then two requests go to `http://localhost:11434/api/embed` with `model: bge-m3`, and the vectors come back in input order.
- **KNW-019.a** Given `Ollama:Dimensions = 4` and Ollama returns 3 numbers, then the call fails and the error names `bge-m3`, 3 and 4.
- **KNW-020.a** Given an existing `knowledge_vector` index with 1024 dimensions and a provider with 768, then the index needs an update; with 1024, it doesn't.
- **KNW-030.a** Given rankings `[a, b, c]` and `[c, d]`, then fusion order is `c, a, b, d`.

## Interfaces

- Config (per tenant, `Tenants:<id>:…`): `MarkdownKnowledge:Path`, `MarkdownKnowledge:BaseUrl`, `Confluence:BaseUrl|Email|ApiToken|SpaceKeys`, `Embeddings:Provider`, `Voyage:*`, `Ollama:BaseUrl|EmbeddingModel|Dimensions|BatchSize` (no shared values, TEN-009).
- docker-compose: `knowledge-sync-cron` with `KNOWLEDGE_SYNC_CRON`, `KNOWLEDGE_SYNC_TZ`, `KNOWLEDGE_SYNC_API` (replaces `KNOWLEDGE_SYNC_URL`).
- Collections: `knowledge_chunks` (search indexes `knowledge_vector`, `knowledge_text`), `sync_state`, `embedding_cache`, `knowledge_documents` (unique `fileName`).
- `GET|POST /api/t/{tenantId}/knowledge/documents`, `GET /api/t/{tenantId}/knowledge/documents/{id}/content`, `DELETE /api/t/{tenantId}/knowledge/documents/{id}`.

## Traceability

| Req | Code | Tests |
| --- | --- | --- |
| KNW-001 | `Core/Knowledge/KnowledgeContracts.cs` | — |
| KNW-002, KNW-003 | `Integrations/Markdown/*`, `Core/Knowledge/MarkdownSectionParser.cs` | `MarkdownSectionParserTests` |
| KNW-005..007 | `Core/Knowledge/UploadedKnowledgeSource.cs`, `KnowledgeDocumentService.cs`, `DataLayer/Repositories/KnowledgeDocumentRepository.cs`, `Api/Controllers/KnowledgeController.cs` | `KnowledgeUploadRulesTests`, `KnowledgeDocumentTests` |
| KNW-004 | `Integrations/Confluence/*` | `ConfluenceStorageConverterTests`, `ConfluenceKnowledgeSourceTests` |
| KNW-010..016 | `Knowledge/KnowledgeSyncService.cs`, `KnowledgeStartupSync.cs`, `KnowledgeSyncTrigger.cs`, `Core/Knowledge/TextChunker.cs`, `docker/knowledge-sync-cron/*` | `TextChunkerTests`, `KnowledgeSyncTests` |
| KNW-017..019 | `Knowledge/IEmbeddingClient.cs`, `OllamaClient.cs`, `VoyageClient.cs`, `Core/DependencyInjection.cs` | `EmbeddingProviderTests` |
| KNW-020 | `DataLayer/Mongo/MongoIndexInitializer.cs`, `DataLayer/Mongo/SearchIndexes.cs` | `EmbeddingProviderTests` |
| KNW-030..033 | `Knowledge/KnowledgeSearchService.cs`, `QueryEmbeddingCache.cs`, `Core/Knowledge/RankFusion.cs`, `DataLayer/Repositories/KnowledgeChunkRepository.cs` | `RankFusionTests` |

## Open questions

- None. (Changing the vector size is handled by KNW-020.)
