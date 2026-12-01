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
