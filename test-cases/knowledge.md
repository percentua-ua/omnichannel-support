# Knowledge

### TC-KNW-001 — Markdown title and heading paths
- **Refs:** KNW-002
- **Level:** unit · **Type:** functional · **Priority:** high
- **Automation:** automated — `MarkdownSectionParserTests.First_h1_is_title_and_headings_build_the_path`

**Steps:** Parse `# Shipping` / `## Prices` / `### Free shipping`.
**Expected:** Title `Shipping`; last section path `Prices > Free shipping`.

### TC-KNW-002 — Headings inside code fences are text
- **Refs:** KNW-002
- **Level:** unit · **Type:** functional · **Priority:** low
- **Automation:** automated — `MarkdownSectionParserTests.Ignores_hashes_inside_code_fences`

**Steps:** Parse a section with a fenced block containing `# not a heading`.
**Expected:** No extra section.

### TC-KNW-003 — Sample knowledge base parses into titled chunks
- **Refs:** KNW-001, KNW-013
- **Level:** unit · **Type:** regression · **Priority:** medium
- **Automation:** automated — `MarkdownSectionParserTests.Sample_perfume_shop_knowledge_base_parses_into_titled_chunks`

**Steps:** Parse and chunk every file in `samples/perfume-shop/knowledge`.
**Expected:** Every document has a title and at least one chunk within the size limit.

### TC-KNW-004 — Missing Markdown folder fails the sync safely
- **Refs:** KNW-003
- **Level:** integration · **Type:** functional · **Priority:** high
- **Automation:** planned

**Steps:** Index the sample, then point `MarkdownKnowledge:Path` at a missing folder and sync.
**Expected:** Sync fails with an error in `sync_state`; existing chunks remain.

### TC-KNW-005 — Confluence headings become sections
- **Refs:** KNW-004
- **Level:** unit · **Type:** functional · **Priority:** high
- **Automation:** automated — `ConfluenceStorageConverterTests.Splits_by_headings_and_tracks_heading_path`

**Steps:** Convert storage XHTML with nested headings.
**Expected:** One section per heading with the correct path.

### TC-KNW-006 — Confluence lists and tables become lines
- **Refs:** KNW-004
- **Level:** unit · **Type:** functional · **Priority:** medium
- **Automation:** automated — `ConfluenceStorageConverterTests.Renders_lists_and_tables_as_lines`

**Steps:** Convert a list and a table.
**Expected:** `- item` lines and `a | b` rows.

### TC-KNW-007 — Confluence macros
- **Refs:** KNW-004
- **Level:** unit · **Type:** functional · **Priority:** medium
- **Automation:** automated — `ConfluenceStorageConverterTests.Keeps_panel_and_code_macro_bodies_and_drops_navigation_macros`

**Steps:** Convert panel, code, toc and children macros.
**Expected:** Panel and code bodies kept; navigation macros dropped.

### TC-KNW-008 — Chunks respect the size limit and overlap
- **Refs:** KNW-013
- **Level:** unit · **Type:** functional · **Priority:** high
- **Automation:** automated — `TextChunkerTests.Splits_oversized_section_and_respects_max_length`

**Steps:** Chunk a 30-sentence section with max 100 characters.
**Expected:** Every chunk ≤ 100 characters.

### TC-KNW-009 — Incremental sync
- **Refs:** KNW-010, KNW-011, KNW-012, KNW-016
- **Level:** integration · **Type:** functional · **Priority:** high
- **Automation:** planned

**Steps:** With fake Voyage: sync the sample; sync again; change one file; delete one file; sync.
**Expected:** Second sync changes 0 documents; then 1 changed and 1 deleted; chunk ids stable; `sync_state` counts match.

### TC-KNW-010 — Embedding input includes title and heading path
- **Refs:** KNW-014
- **Level:** integration · **Type:** functional · **Priority:** medium
- **Automation:** planned

**Steps:** Sync one document with a fake Voyage that records requests.
**Expected:** Inputs are `Title > Heading\n\ntext`, `input_type: document`, configured dimensions.

### TC-KNW-011 — At most one sync waits in the queue
- **Refs:** KNW-015
- **Level:** manual · **Type:** functional · **Priority:** medium
- **Automation:** manual

**Steps:** Stop the API's job worker from picking up jobs (or POST while a long full sync runs); POST `/api/knowledge/sync` twice quickly.
**Expected:** First 202, second 409 "already queued"; with a sync running and none queued, a POST is accepted and runs after it.

### TC-KNW-012 — Rank fusion order
- **Refs:** KNW-030
- **Level:** unit · **Type:** functional · **Priority:** high
- **Automation:** automated — `RankFusionTests.Documents_found_by_both_retrievers_rank_first`

**Steps:** Fuse `[a, b, c]` and `[c, d]`.
**Expected:** `c, a, b, d`.

### TC-KNW-013 — Search finds the right document
- **Refs:** KNW-030, KNW-031, KNW-032
- **Level:** manual · **Type:** smoke · **Priority:** high
- **Automation:** manual

**Steps:** Sample indexed; `GET /api/knowledge/search?q=how much is delivery` twice.
**Expected:** Shipping first; second call reuses the cached query embedding.

### TC-KNW-014 — Search without Voyage
- **Refs:** KNW-033
- **Level:** api · **Type:** functional · **Priority:** low
- **Automation:** planned

**Steps:** No `Voyage:ApiKey`; call search.
**Expected:** No results (503 from the API); drafts go to a human.

### TC-KNW-015 — Embeddings provider switch
- **Refs:** KNW-017
- **Level:** unit · **Type:** functional · **Priority:** high
- **Automation:** automated — `EmbeddingProviderTests.Provider_setting_selects_the_embeddings_client`

**Steps:** Build the services with `Embeddings:Provider = Ollama`, then with no provider.
**Expected:** Ollama client with model `bge-m3` and 1024 dimensions; otherwise the Voyage client.

### TC-KNW-016 — Ollama embeds in batches over /api/embed
- **Refs:** KNW-018
- **Level:** unit · **Type:** functional · **Priority:** high
- **Automation:** automated — `EmbeddingProviderTests.Ollama_posts_batches_to_api_embed_and_keeps_input_order`

**Steps:** `Ollama:BatchSize = 2`; embed 3 inputs against a fake Ollama.
**Expected:** Two requests to `http://localhost:11434/api/embed`, `model: bge-m3`, no auth header; vectors in input order.

### TC-KNW-017 — Wrong vector size is reported
- **Refs:** KNW-019
- **Level:** unit · **Type:** functional · **Priority:** medium
- **Automation:** automated — `EmbeddingProviderTests.Wrong_vector_size_fails_with_model_and_both_sizes`

**Steps:** `Ollama:Dimensions = 4`; the fake Ollama returns 3 numbers.
**Expected:** The call fails; the error names `bge-m3`, 3 and 4.

### TC-KNW-018 — Vector index follows the provider's size
- **Refs:** KNW-020
- **Level:** unit · **Type:** functional · **Priority:** medium
- **Automation:** automated — `EmbeddingProviderTests.Vector_index_needs_update_only_when_the_size_differs`

**Steps:** Compare a listed 1024-dimension `knowledge_vector` index with 768 and with 1024.
**Expected:** Update needed for 768 only.

### TC-KNW-019 — Local sync and search with Ollama
- **Refs:** KNW-017, KNW-018, KNW-031
- **Level:** manual · **Type:** smoke · **Priority:** medium
- **Automation:** manual

**Steps:** Ollama running with `bge-m3`; `Embeddings:Provider = Ollama`, no `Voyage:ApiKey`; start the API, run a full sync, then `GET /api/knowledge/search?q=скільки коштує доставка`.
**Expected:** Sync succeeds with `embeddingModel: bge-m3` on every chunk; the shipping document is among the results (fusion order, no rerank).

### TC-KNW-020 — Daily sync from the cron container
- **Refs:** KNW-015
- **Level:** manual · **Type:** functional · **Priority:** medium
- **Automation:** manual

**Steps:** In `.env` set `KNOWLEDGE_SYNC_CRON=*/2 * * * *`; `docker compose up -d --build knowledge-sync-cron`; wait two minutes; `docker compose logs knowledge-sync-cron`.
**Expected:** The log shows the schedule and then "knowledge sync queued" (or "already queued"); the Knowledge page shows a new run.

### TC-KNW-021 — Upload validation
- **Refs:** KNW-006
- **Level:** unit · **Type:** functional · **Priority:** high
- **Automation:** automated — `KnowledgeUploadRulesTests.Rejects_other_file_types`

**Steps:** Validate `notes.txt`, a duplicate name, an empty file, a file over 1 MB and non-UTF-8 bytes.
**Expected:** Each is rejected with a message naming the file; `shipping.md` and `Returns.MD` are accepted.

### TC-KNW-022 — Upload of a non-Markdown file is rejected by the API
- **Refs:** KNW-006
- **Level:** api · **Type:** functional · **Priority:** medium
- **Automation:** automated — `KnowledgeDocumentTests.Upload_of_a_non_markdown_file_is_rejected`

**Steps:** POST `/api/knowledge/documents` with `notes.txt` as `files`.
**Expected:** 400 with "only .md files".

### TC-KNW-023 — Upload replaces by name, delete removes
- **Refs:** KNW-005, KNW-006
- **Level:** integration · **Type:** functional · **Priority:** high
- **Automation:** automated — `KnowledgeDocumentTests.Uploading_the_same_file_name_replaces_the_document_and_delete_removes_it`

**Steps:** Upload `shipping.md` twice with different content; list; delete it.
**Expected:** One document with the same id and the new title; the uploads source lists it with a content link; after delete the list is empty.

### TC-KNW-024 — Uploaded file is searchable after upload
- **Refs:** KNW-005, KNW-007
- **Level:** manual · **Type:** smoke · **Priority:** high
- **Automation:** manual

**Steps:** Upload a `.md` file with a unique fact on the Knowledge page; wait for the sync (Sync state `uploads`); test-search the fact; delete the file and search again.
**Expected:** The fact is found with a link to the file; after delete and the queued sync it is gone.

### TC-KNW-025 — Confluence webhook is disabled without a secret or without Confluence
- **Refs:** KNW-040
- **Level:** api · **Type:** security · **Priority:** high
- **Automation:** planned

**Steps:** (1) Confluence configured, `Confluence:WebhookSecret` empty: POST `/webhooks/confluence` with any `X-Webhook-Secret`. (2) Secret set (32+ chars), `Confluence:ApiToken` empty: POST with the correct secret.
**Expected:** 404 in both cases; no job queued.

### TC-KNW-026 — Confluence webhook rejects a missing or wrong secret
- **Refs:** KNW-041
- **Level:** api · **Type:** security · **Priority:** high
- **Automation:** planned

**Steps:** Endpoint enabled. POST without the header; with a wrong secret of the same length; with a shorter one; with the correct secret in upper case.
**Expected:** 401 each time; no `knowledge_sync` job is queued.

### TC-KNW-027 — Confluence webhook queues an incremental sync
- **Refs:** KNW-042
- **Level:** integration · **Type:** functional · **Priority:** high
- **Automation:** planned

**Steps:** No sync queued. POST with the correct secret and an empty body. Clear the queue; repeat with body `not json` and `?full=true`; then with body `{"full": true}`.
**Expected:** 202 each time; each queued `knowledge_sync` job has `full: false`.

### TC-KNW-028 — Repeated Confluence webhook calls queue one sync
- **Refs:** KNW-043
- **Level:** integration · **Type:** functional · **Priority:** high
- **Automation:** planned

**Steps:** A pending `knowledge_sync` job exists. POST with the correct secret twice.
**Expected:** Both 202; exactly one pending `knowledge_sync` job.

### TC-KNW-029 — Confluence webhook without an embeddings provider
- **Refs:** KNW-044
- **Level:** api · **Type:** functional · **Priority:** medium
- **Automation:** planned

**Steps:** Confluence and secret configured, `Embeddings:Provider` Voyage, `Voyage:ApiKey` empty. POST with the correct secret.
**Expected:** 409 problem details with the same message as `POST /api/knowledge/sync`; no job queued.

### TC-KNW-030 — Oversized Confluence webhook body is rejected
- **Refs:** KNW-045
- **Level:** api · **Type:** security · **Priority:** medium
- **Automation:** planned

**Steps:** Endpoint enabled. POST with the correct secret and a 65 KB body; then with a 1 KB body.
**Expected:** 413 for 65 KB with no job queued; the 1 KB request is not rejected for size.

### TC-KNW-031 — Confluence webhook never logs the payload or the secret
- **Refs:** KNW-046
- **Level:** integration · **Type:** security · **Priority:** high
- **Automation:** planned

**Steps:** Capture logs. POST with the correct secret and a body containing `SECRET-PAGE-TITLE-123`; POST once with a wrong secret.
**Expected:** Neither `SECRET-PAGE-TITLE-123` nor either secret value appears in the log; one line with outcome `queued` and one with `unauthorized`.

### TC-KNW-032 — Short webhook secret keeps the endpoint disabled
- **Refs:** KNW-047
- **Level:** api · **Type:** security · **Priority:** medium
- **Automation:** planned

**Steps:** Confluence configured, `Confluence:WebhookSecret = short`. Start the API; POST with `X-Webhook-Secret: short`.
**Expected:** Startup warning names `Confluence:WebhookSecret` without its value; the POST returns 404.

### TC-KNW-033 — Confluence page edit is searchable after the Automation rule fires
- **Refs:** KNW-042, KNW-043, KNW-010, KNW-011
- **Level:** manual · **Type:** smoke · **Priority:** high
- **Automation:** manual

**Steps:** Test Confluence space in `Confluence:SpaceKeys`; Automation rule set up as in `specs/capabilities/knowledge/design.md` (stable public URL). Add an invented fact to a page and publish; note the time; watch the Jobs page and test-search the fact. Then trash the page and search again; restore it and search again.
**Expected:** The rule's audit log shows 202; a `knowledge_sync` job runs and the fact is found with a link to the page within the agreed time (proposed 5 minutes); after trash it is gone, after restore it is back.

### TC-KNW-034 — Failed re-index keeps the old chunks and is retried
- **Refs:** KNW-012, KNW-010
- **Level:** integration · **Type:** negative · **Priority:** high
- **Automation:** automated — `KnowledgeSyncTests.Failed_reindex_keeps_the_old_chunks_and_the_next_sync_retries_the_document`

**Steps:** Upload `shipping.md` and sync (fake embeddings). Change it; make trimming leftover chunks fail after the upsert; sync. Remove the failure; sync again (incremental).
**Expected:** The failed sync throws and chunk 0 still has the old text and version; the next sync re-indexes the document and chunk 0 has the new text and version.

### TC-KNW-035 — Upload that fails on a later file stores none of its files
- **Refs:** KNW-006
- **Level:** integration · **Type:** negative · **Priority:** high
- **Automation:** automated — `KnowledgeDocumentTests.Upload_that_fails_on_a_later_file_stores_none_of_its_files`

**Steps:** Store `a.md`. Make the document write of `c.md` fail; upload `b.md` and `c.md` together.
**Expected:** The upload throws and only `a.md` remains, with its original content.
