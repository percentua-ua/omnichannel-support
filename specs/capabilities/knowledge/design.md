# Knowledge — design

How the requirements in [spec.md](spec.md) are implemented. Can change without a spec change as long as the requirements hold.

## Sync pipeline

```
IKnowledgeSource.ListAsync ──► compare with sync_state + chunk versions
   │ changed / new                         │ not listed any more
   ▼                                       ▼
LoadSectionsAsync ─► TextChunker ─► Voyage embed (Voyage:BatchSize, 64) ─► upsert chunks ─► delete leftover indexes
                                                                   delete chunks of the document
```

- One `KnowledgeSyncService` run handles all registered sources; each source has its own `sync_state` document.
- The scheduler holds the `knowledge-sync-scheduler` lease and enqueues `knowledge_sync` jobs; the job worker runs them.

## Search pipeline

```
query ─► QueryEmbeddingCache (embedding_cache, TTL 30 d) ─► $vectorSearch (knowledge_vector)  ─┐
      └──────────────────────────────────────────────────► $search (knowledge_text)          ─┴► RankFusion (k=60) ─► Voyage rerank ─► top K
```

## Indexes

| Collection | Index | Definition |
| --- | --- | --- |
| `knowledge_chunks` | `knowledge_vector` (vectorSearch) | `embedding` cosine, `Voyage:Dimensions`, scalar quantization; filter fields `source`, `spaceKey` |
| `knowledge_chunks` | `knowledge_text` (search) | static mapping: `title`, `text` as `string` |
| `knowledge_chunks` | `source_sourceId` (regular) | `{ source: 1, sourceId: 1 }` |

## Chunk document

`_id = "<source>:<sourceId>:<chunkIndex>"`, `source`, `sourceId`, `sourceVersion`, `chunkIndex`, `spaceKey`
(Confluence space or Markdown scope), `title`, `headingPath[]`, `url`, `text`, `embedding[]`, `embeddingModel`, `updatedAt`.
