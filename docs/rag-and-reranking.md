# SupportHub RAG: how knowledge search and reranking work

Nov 30, 2026

## At a glance

SupportHub's drafts are grounded with retrieval-augmented generation (RAG): instead of letting Claude answer from memory, the app finds the few passages of the shop's own knowledge base that match the customer's question and gives only those to Claude, which must answer from them and cite them.

```mermaid
flowchart LR
  subgraph Indexing["At every sync (indexing)"]
    F[Knowledge files<br/>Markdown, Confluence] --> C[Sections, chunks<br/>up to 2,400 chars] --> E[Embeddings<br/>bge-m3, 1,024 dims] --> M[(MongoDB knowledge_chunks<br/>vector + full-text index)]
  end
  subgraph Retrieval["For every draft (retrieval)"]
    CV[Conversation<br/>20 messages, masked] --> RW[Query rewrite<br/>Claude Haiku]
    RW --> VS[Vector search<br/>top 20]
    RW --> TS[Full-text search<br/>top 20]
    VS --> RF[Rank fusion<br/>best 20]
    TS --> RF
    RF --> RR[Rerank, off now<br/>Voyage, drop below 0.3]
    RR --> T5[Top 5 sources] --> SN[Claude Sonnet] --> D[Draft for review<br/>citations, needs human]
  end
  M -. searched by .-> VS
  M -. searched by .-> TS
```

The top line runs at every knowledge sync; the bottom path runs for every draft. Reranking is built in but off until a Voyage API key is set.

## Indexing: turning documents into searchable chunks

Before any customer writes, the knowledge base is cut into chunks, each chunk gets an embedding (a list of 1,024 numbers that captures its meaning), and both are stored in MongoDB. On the sample shop that is 9 documents in 10 chunks.

| Step | What happens | Where it's defined |
| --- | --- | --- |
| Sources | **Markdown folder**: every `*.md` under `MarkdownKnowledge:Path` (the sample shop: `samples/perfume-shop/knowledge`); the first `# H1` is the title; the file's content hash is its version. **Confluence Cloud** pages (optional, `Confluence:*`), converted to the same sections. | `Integrations/Markdown`, `Integrations/Confluence` |
| Sections | Each document is split at its headings; the heading path is kept with the text (shown to Claude as part of the source title). | `MarkdownSectionParser` |
| Chunks | Sections are packed into chunks of at most 2,400 characters with \~300 characters of overlap; small neighbouring sections are merged, long ones split at paragraph, then sentence, then word boundaries. | `TextChunker` |
| Embeddings | Each chunk is embedded by the configured provider: **Ollama `bge-m3`** locally (what runs now, free) or **Voyage `voyage-3.5`** (paid API). Both give 1,024 numbers per chunk. | `Embeddings:Provider`, `Ollama:*`, `Voyage:*` |
| Storage | MongoDB collection `knowledge_chunks`: text, title, heading path, link, embedding, source version, embedding model. Two search indexes: `knowledge_vector` (cosine similarity over the embedding) and `knowledge_text` (full-text over title and text). | `MongoIndexInitializer`, `SearchIndexes` |

**Sources** implement `IKnowledgeSource` (list documents with versions, load heading-scoped sections):

- **Markdown folder** — every `*.md` under `MarkdownKnowledge:Path`; first `# H1` is the title; version is a content
  hash. Best kept in git so changes are reviewed ([ADR 0005](../specs/decisions/0005-markdown-knowledge-source.md)).
- **Confluence Cloud** — pages of `Confluence:SpaceKeys` via REST API v2; storage XHTML converted to sections.
- **Uploads** — `.md` files uploaded on the Knowledge page or with `POST /api/t/{tenantId}/knowledge/documents`, stored in
  `knowledge_documents`; always enabled. A file with an existing name replaces it; delete removes it from search
  ([ADR 0013](../specs/decisions/0013-uploaded-knowledge-and-daily-sync.md)). From a terminal:

  ```powershell
  curl.exe -H "Authorization: Bearer <token>" -F "files=@shipping.md" -F "files=@returns.md" http://localhost:5080/api/t/perfume/knowledge/documents
  ```

  Up to 1 MB per file, UTF-8. Needs TenantAdmin: `<token>` is a signed-in admin's access token (the service token
  may only list tenants and queue a sync; see [Sign-in and roles](auth.md)).

**Sync.** The sources (Markdown folder, Confluence, uploaded files) are re-read at startup, after every upload or delete of a file, on demand, and daily by the `knowledge-sync-cron` container (03:00 in `KNOWLEDGE_SYNC_TZ`, UTC by default), by one API instance at a time, with at most one sync queued. Only documents whose version changed, or that were embedded with a different model, are re-chunked and re-embedded and upserted with deterministic ids; documents that disappeared are deleted. State per source is in `sync_state`. Each run logs `Knowledge sync markdown: 9 documents, 0 re-indexed (0 chunks), 0 deleted`, which feeds the *Knowledge sync* dashboard. The *Knowledge* page in the admin UI has *Sync now* and *Full re-index*.

Changing the embedding model or its dimensions needs a full re-index and a rebuilt vector index, because old and new embeddings can't be compared.

## Retrieval: finding the right chunks for a question

For every draft the app turns the conversation into one search query, runs two different searches in parallel, and merges them into the 5 chunks Claude will read.

```mermaid
flowchart LR
  Q["Question"] --> EMB["Embedding<br/>(cached 30 days)"]
  EMB --> VS["$vectorSearch knowledge_vector<br/>cosine, 200 candidates → 20"]
  EMB --> TS["$search knowledge_text<br/>title + text → 20"]
  VS --> RRF["Reciprocal rank fusion<br/>(k = 60)"]
  TS --> RRF
  RRF --> RR["Voyage rerank*"]
  RR --> CUT["Drop below 0.3"]
  CUT --> TOP["Top 5 to Claude"]
```

\* only with `Voyage:ApiKey`; otherwise the fusion order is used.

Vector search needs MongoDB 8.3+ Community with `mongot` (free) or Atlas; the dev image bundles both. Details:
[`specs/capabilities/knowledge/design.md`](../specs/capabilities/knowledge/design.md).

1. **Query rewrite.** The last 20 messages (personal data masked) go to Claude Haiku, which returns a short search query in the customer's language, e.g. *"delivery time Kharkiv Nova Poshta"*. A chat is full of greetings and follow-ups ("and to Lviv?"); the rewrite turns it into something searchable.
2. **Query embedding.** The query is embedded with the same model as the chunks (Ollama `bge-m3`). The result is cached in `embedding_cache` for 30 days, so a repeated question skips this call.
3. **Two searches, in parallel:**
   - **Vector search** (`$vectorSearch` on `knowledge_vector`): finds chunks whose *meaning* is closest to the query, even with different words ("shipping" vs. "delivery"). It scans 200 candidates and keeps the best 20.
   - **Full-text search** (`$search` on `knowledge_text`, title and text): finds chunks with the *same words*, which matters for names, product codes and prices that embeddings blur. Best 20.
4. **Rank fusion.** The two lists are merged with reciprocal rank fusion: each chunk scores 1 / (60 + its rank) in each list, and the scores are added. A chunk near the top of both lists wins; one found by only one search can still make it if it ranks high there. The top 20 go on.
5. **Rerank or cut.** With a Voyage key, the 20 are reranked (next section). Without one, as now, the first 5 of the fused list go to Claude.

If the embeddings provider is off or the query is empty, no sources are found, and the draft is automatically marked *needs human*.

## Reranking: a second, sharper judge (wired in, currently off)

Reranking re-orders the 20 fused candidates with a model that reads the question and each chunk *together*, and drops the ones that don't really answer it. It is built in and switches on with a Voyage API key; today it is off, because no `Voyage:ApiKey` is set.

**Why it helps.** Embeddings and full-text search judge each chunk alone against the query, which is fast but rough: a chunk about "returns of opened bottles" and one about "returns of damaged parcels" look alike. A reranker (a cross-encoder) reads the pair "question + chunk" in one pass and scores how well that chunk answers that question, from 0 to 1. It is too slow to run over the whole knowledge base, so it runs only on the shortlist.

**How it is wired here.**

|  | Without a Voyage key (now) | With `Voyage:ApiKey` |
| --- | --- | --- |
| Order of the 20 candidates | rank fusion order | Voyage `rerank-2.5` score |
| What reaches Claude | top 5 by fusion | top 5 by rerank score, **minus any scoring below 0.3** |
| A question the knowledge base can't answer | still 5 loosely related chunks | can be 0 chunks, so the draft is marked *needs human* instead of guessing |
| Extra cost and time | none | one Voyage call per draft (its time shows in the draft's trace) |

Each candidate is sent to Voyage as its title plus text. The threshold is `Voyage:MinRelevance` (0.3); `Voyage:RerankModel` empty turns reranking off even with a key.

**Turning it on.** Set `Voyage:ApiKey` (user secrets or `.env` as `Voyage__ApiKey`). Embeddings can stay on Ollama: with `Embeddings:Provider=Ollama` and a Voyage key, Voyage is used only for reranking. On a 9-document shop the gain is small, since the right chunk usually already ranks first; it matters as the knowledge base grows to hundreds of documents with overlapping topics.

## From chunks to the draft

Claude Sonnet gets the conversation and the 5 chunks as numbered sources, and must answer only from them and say which ones it used.

- **Input.** First the sources, then the masked transcript (emails, phone numbers, card numbers and IBANs are replaced before anything leaves the app). The sources look like `<sources>` with `<source id="1" title="Shipping > Delivery times">…</source>` up to id 5.
- **Rules** (system prompt, `Ai/DraftPrompts.cs`, specified in `specs/capabilities/assistant-rules`): answer only with facts from the sources, never invent prices, deadlines or links; if the sources don't answer, or the request needs a refund, an account action or a legal answer, or the customer is upset, set *needs human* and still write a short holding reply; no medical advice; take counterfeit or damage claims seriously; reply in the customer's language, in a chat tone.
- **Output** is forced into a fixed JSON shape (structured output): `answer`, `source_ids`, `confidence` (0–1), `needs_human`, `reason`, `language`.
- **Citations.** The `source_ids` are mapped back to their chunks, and the draft stores each one's title and link, so the operator sees where every fact came from.
- **Safety net.** If retrieval returned no sources at all, the draft is marked *needs human* regardless of what the model said.

The draft is never sent on its own: an operator approves it as is, edits it, or rejects it (draft-first, ADR 0003). The share of edited drafts and the confidence trend are on the *AI drafts* and *Delivery* dashboards.

## Settings and tuning knobs

The providers and models are configuration; the search sizes are constants in code, chosen for small knowledge bases.

| Knob | Value now | Where | Effect of changing it |
| --- | --- | --- | --- |
| `Embeddings:Provider` | `Ollama` | appsettings / user secrets / `.env` | `Voyage` = paid, hosted embeddings; needs a full re-index |
| `Ollama:EmbeddingModel`, `Ollama:Dimensions` | `bge-m3`, 1024 | appsettings | another model (e.g. `nomic-embed-text`, 768) needs matching dimensions and a full re-index |
| `Voyage:ApiKey` | not set | user secrets / `.env` | turns reranking on (and Voyage embeddings, if chosen) |
| `Voyage:RerankModel` | `rerank-2.5` | appsettings | empty = no reranking even with a key |
| `Voyage:MinRelevance` | 0.3 | appsettings | higher = fewer but surer sources, more *needs human*; lower = the opposite |
| `KNOWLEDGE_SYNC_CRON`, `KNOWLEDGE_SYNC_TZ` | `0 3 * * *`, `UTC` | `.env` (docker-compose) | when Markdown folder and Confluence edits reach drafts without a manual sync |
| `MarkdownKnowledge:Path` | `samples/perfume-shop/knowledge` | appsettings / `.env` mount | which folder is the knowledge base |
| Chunk size / overlap | 2,400 / 300 characters | `TextChunker` | smaller = more precise hits, less context per hit |
| Candidates per search, vector scan | 20, 200 | `KnowledgeSearchService` | more = better recall, slower |
| Rank fusion constant | k = 60 | `RankFusion` | the usual default; rarely changed |
| Sources sent to Claude | 5 | `DraftService` | more = more context and more input tokens (cost) |
| Messages of history used | 20 | `DraftService` | more = better context for long chats, more tokens |
| Query embedding cache | 30 days | `embedding_cache` TTL | repeated questions skip the embeddings call |

## Checking quality

Retrieval quality is checked at three levels: unit tests for the mechanics, an eval suite of real questions for the answers, and the dashboards for live behaviour.

| Level | What | How to run or see it |
| --- | --- | --- |
| Mechanics | Unit tests for chunking, Markdown and Confluence parsing, rank fusion and the embedding providers (`TextChunkerTests`, `MarkdownSectionParserTests`, `ConfluenceStorageConverterTests`, `RankFusionTests`, `EmbeddingProviderTests`) | `dotnet test --project tests/backend/SupportHub.UnitTests` |
| Answers | The assistant eval suite: 16 test conversations (`TC-AST-001` … `TC-AST-016`) with expected answers, sent through the simulator | `./samples/perfume-shop/simulate.ps1`, then compare with `samples/perfume-shop/test-conversations.md`; record pass/fail per case (`test-cases/suites/evals.md`) |
| Live | Draft confidence, *needs human* share and failures; the time of the embedding call | Grafana *AI drafts* and *Performance* dashboards |
| One draft | The search query Claude Haiku produced, the cited sources, and the trace with each step's timing | admin UI (draft and its citations), MongoDB `drafts.searchQuery`, the draft's trace in Grafana |

Run the eval suite whenever the prompt, a model, the embedding model or the knowledge base changes. A failing case is fixed by changing the prompt, the knowledge base or the spec, never by editing the expected answer. Signs that retrieval (not the model) is the problem: the cited sources don't contain the answer, a rising *needs human* share for questions the knowledge base does cover, or a search query that misses the point of the question.

## Limits and possible next steps

The pipeline fits a small, well-written knowledge base; these are the first things to revisit as it grows.

| Limit today | Effect | Possible next step |
| --- | --- | --- |
| Reranking off (no Voyage key) | 5 sources always reach Claude, even loosely related ones; no relevance cut-off | Add `Voyage:ApiKey` |
| One search query per draft | A message with two questions may retrieve chunks for only one | Ask Haiku for up to 2–3 queries and search each |
| No filters at query time | All sources and languages are searched together | Filter by source, space or language once there are several knowledge bases |
| Markdown and Confluence only | PDFs, web pages and help-desk articles can't be indexed | Add an `IKnowledgeSource` for them |
| Fixed chunk size | Long tables or step lists may be cut mid-way | Tune chunk size per source, or chunk by section only |
| Evals run by hand | Regressions are noticed only when someone runs the suite | Script the 16 cases with an automatic grader and run them in CI |
| Ollama cold start | The first draft after idle waits \~8 s for the model to load | Keep the model loaded (`OLLAMA_KEEP_ALIVE`) or use Voyage embeddings |
