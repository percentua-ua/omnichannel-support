---
title: Knowledge sync and search
prefix: KNW
status: implemented
version: 1
---

# Knowledge sync and search

## Purpose

Mirror the company's knowledge base into MongoDB and find the passages relevant to a customer question.

## Requirements

### Sources

- **KNW-001** A knowledge source shall list all documents in scope (id, version, title, URL, scope) and load a document as heading-scoped sections. A document not listed is considered deleted.
- **KNW-002** Markdown source: every `*.md` file under `MarkdownKnowledge:Path` (recursive, relative to the content root). The first `# H1` is the title (file name otherwise), the version is a hash of the content, headings inside code fences are ignored.
- **KNW-003** When the Markdown folder doesn't exist, the sync shall fail instead of deleting the index.
- **KNW-004** Confluence source: current pages of `Confluence:SpaceKeys` via REST API v2; the version is the page version number. Storage format is converted to text: headings define sections, lists become `- ` lines, table rows become `a | b`, panel and code macro bodies are kept, navigation macros (toc, children, jira, …) are dropped.

### Sync

- **KNW-010** A sync shall re-index a document when its version or the embedding model changed, or when a full sync is requested; unchanged documents are skipped.
- **KNW-011** Chunks of deleted documents shall be removed.
- **KNW-012** Re-indexing shall upsert chunks by deterministic id (`source:sourceId:chunkIndex`) and then delete leftover higher indexes, so a document is never missing from search.
- **KNW-013** Sections shall be packed into chunks of at most 2,400 characters; small sections are merged, larger ones split by paragraph, sentence, then word, with ~300 characters overlap between pieces of one section. Empty sections are skipped.
- **KNW-014** Each chunk shall be embedded as `"<title> > <heading path>\n\n<text>"` with Voyage (`input_type: document`, `Voyage:Dimensions`).
- **KNW-015** The sync shall run on startup and every `Knowledge:SyncInterval` (default 15 min) as a `knowledge_sync` job; only one sync may be queued or running at a time.
- **KNW-016** Each sync shall record per source: last run, last success, documents seen/changed/deleted, chunks written, last error.

### Search

- **KNW-030** Search shall run vector search (20 results from 200 candidates) and full-text search on title + text (20 results), merge them with reciprocal rank fusion (k = 60), rerank the top 20 with `Voyage:RerankModel` and drop results below `Voyage:MinRelevance` (default 0.3).
- **KNW-031** Without a rerank model, results shall be returned in fusion order.
- **KNW-032** Query embeddings shall be cached for 30 days.
- **KNW-033** Without `Voyage:ApiKey`, search shall return no results (drafts then go to a human, DRF-007).

## Acceptance criteria

- **KNW-002.a** Given `# Shipping` / `## Prices` / `### Free shipping`, then the last section's heading path is `["Prices", "Free shipping"]` and the title is `Shipping`.
- **KNW-003.a** Given a wrong `MarkdownKnowledge:Path`, when syncing, then the sync fails and existing chunks remain.
- **KNW-010.a** Given an unchanged file, when syncing again, then `documentsChanged` is 0.
- **KNW-011.a** Given a file is deleted, when syncing, then its chunks are gone.
- **KNW-013.a** Given a 30-sentence section and max 100 characters, then every chunk is ≤ 100 characters.
- **KNW-030.a** Given rankings `[a, b, c]` and `[c, d]`, then fusion order is `c, a, b, d`.

## Interfaces

- Config: `MarkdownKnowledge:Path`, `MarkdownKnowledge:BaseUrl`, `Confluence:BaseUrl|Email|ApiToken|SpaceKeys`, `Knowledge:SyncInterval`, `Voyage:*`.
- Collections: `knowledge_chunks` (search indexes `knowledge_vector`, `knowledge_text`), `sync_state`, `embedding_cache`.

## Traceability

| Req | Code | Tests |
| --- | --- | --- |
| KNW-001 | `Core/Knowledge/KnowledgeContracts.cs` | — |
| KNW-002, KNW-003 | `Knowledge/Markdown/*` | `MarkdownSectionParserTests` |
| KNW-004 | `Knowledge/Confluence/*` | `ConfluenceStorageConverterTests` |
| KNW-010..016 | `Knowledge/KnowledgeSyncService.cs`, `KnowledgeSyncScheduler.cs`, `Core/Knowledge/TextChunker.cs` | `TextChunkerTests` |
| KNW-030..033 | `Knowledge/KnowledgeSearchService.cs`, `QueryEmbeddingCache.cs`, `Core/Knowledge/RankFusion.cs` | `RankFusionTests` |

## Open questions

- Changing `Voyage:Dimensions` needs a new vector index; today the index is created only if missing.
