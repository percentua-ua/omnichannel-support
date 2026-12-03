---
title: AI reply drafts
prefix: DRF
status: implemented
version: 3
---

# AI reply drafts

## Purpose

Prepare a reply for every customer question, grounded in the knowledge base, for an operator to approve.

## Requirements

### Generation

- **DRF-001** When a conversation's `draftDueAt` has passed, one worker shall claim it, clear `draftDueAt` and generate a draft. The claim locks the conversation to that worker (`draftLockedBy`) for 1 minute and the worker renews the lock every 20 s while drafting; a worker that finds the lock taken over stops its draft, and only the owner may release the lock. Saving a draft shall renew the lock inside the save transaction and save nothing when another worker owns it (fencing), so a worker that stalled past its lock can never store a draft. Messages arriving meanwhile set a new `draftDueAt`, so the conversation is processed again afterwards.
- **DRF-002** A draft shall be generated only if the latest message is from the customer.
- **DRF-003** The system shall use the last 20 messages as context, with personal data masked (AST-006).
- **DRF-004** The system shall rewrite the conversation into one standalone search query with `Anthropic:FastModel`, then retrieve the top 5 knowledge chunks (KNW-030).
- **DRF-005** The system shall generate the draft with `Anthropic:Model` using structured outputs (`output_config.format`, JSON schema) so the result is structured: `answer`, `source_ids`, `confidence` (0–1, scale in DRF-011), `needs_human`, `reason`, `language`, `uncovered`. A response stopped by `max_tokens` or declined (`refusal`) shall fail the generation (DRF-009). See [ADR 0007](../../decisions/0007-structured-output-for-drafts.md).
- **DRF-006** Citations shall include only source ids that were actually provided; invalid ids are dropped.
- **DRF-007** `needsHuman` shall be true when the model says so **or** when no knowledge chunks were found.
- **DRF-008** Saving a new draft shall mark older pending drafts of the conversation `Obsolete`. If any message (an operator reply or a new customer message) was created after the last message the draft saw, the new draft itself is saved as `Obsolete`, so operators never see an outdated draft. To save cost, the generation shall also check for such a message right before the draft call (`Anthropic:Model`) and stop without a draft when one exists; only the query rewrite has then been paid for.
- **DRF-009** When generation fails, the error shall be stored in `conversations.lastDraftError` and the lock released by its owner; no automatic retry (HTTP-level retries still apply, NFR-006).
- **DRF-010** When `Anthropic:ApiKey` is not set, draft generation shall be disabled.
- **DRF-011** The draft shall store the model's `uncovered` note (what the customer asked that the sources don't answer, for the operator only; trimmed, empty when missing) as `uncovered` and return it with the draft. The draft prompt shall define `confidence` with fixed anchors: 0.9–1 every claim is backed by a source and the whole request is covered; 0.7–0.9 covered, with a minor wording or judgement risk; 0.4–0.7 part of the request isn't covered (listed in `uncovered`); below 0.4 the reply depends on something not in the sources, or `needs_human` is set for policy reasons.
- **DRF-012** The draft prompt shall include the official National Bank of Ukraine exchange rates (UAH per unit) of the currencies in `ExchangeRates:Currencies` (default USD, EUR) for the current Kyiv date, with each rate's date. Rates shall be fetched from the NBU API at most once per Kyiv day; when a fetch fails, the last fetched rates (or none) are used, the next attempt waits `ExchangeRates:RetryAfterFailure` (default 10 min), and the draft is still generated. `ExchangeRates:Enabled` = false leaves the rates out.

### Review

- **DRF-020** An operator shall be able to approve a pending draft as-is (status `Approved`, sent as author `Ai`) or with edited text (status `Edited`, sent as author `Operator`); either queues the reply as in INB-010.
- **DRF-021** An operator shall be able to reject a pending draft with an optional reason (status `Rejected`).
- **DRF-022** Approving or rejecting a draft that is not pending shall return 409; an unknown draft 404.
- **DRF-023** An operator shall be able to request a new draft (`draftDueAt` = now, `lastDraftError` cleared).
- **DRF-024** Each draft shall store model name, token usage (input, output, cache read, cache write), search query and creation time.

## Acceptance criteria

- **DRF-001.a** Given three customer messages within 5 s, then exactly one draft is generated, covering all three (`triggerMessageIds` has 3 ids).
- **DRF-002.a** Given the last message is an operator reply, when the conversation is due, then no draft is created.
- **DRF-007.a** Given the knowledge base returns no chunks, then the draft has `needsHuman: true`.
- **DRF-008.a** Given an operator replied while the draft was generating, then the new draft is stored as `Obsolete`.
- **DRF-008.b** Given the customer wrote again while the draft was generating, then that draft is stored as `Obsolete` and the next draft covers both messages.
- **DRF-011.a** Given the model returns `uncovered: "Where the leather comes from"`, then the stored draft and its DTO have that `uncovered` text; given the field is missing, then `uncovered` is empty.
- **DRF-011.b** The default `draft_system` prompt contains the four confidence anchors.
- **DRF-012.a** Given NBU rates for USD 41.5123 and EUR 48.2 on 04.12.2026, then the draft prompt contains `1 USD = 41.5123 UAH (04.12.2026)` and `1 EUR = 48.2 UAH (04.12.2026)`; a second draft the same Kyiv day makes no new NBU request.
- **DRF-012.b** Given the NBU API fails, then the draft is generated with the earlier rates or without an `<exchange_rates>` block.
- **DRF-020.a** Given a pending draft with text "A", when approved with `finalText` "B", then the draft is `Edited`, `finalText` is "B" and an outbound message "B" is queued.
- **DRF-022.a** Given an approved draft, when approved again, then 409.

## Interfaces

- Config: `ExchangeRates:Enabled` (default true), `ExchangeRates:BaseUrl` (default `https://bank.gov.ua/`), `ExchangeRates:Currencies` (default `USD`, `EUR`), `ExchangeRates:RetryAfterFailure` (default `00:10:00`); shared by all tenants. API: `GET NBUStatService/v1/statdirectory/exchange?date=yyyyMMdd&json`.
- Config: `Anthropic:ApiKey`, `Anthropic:Model` (default `claude-sonnet-5-5`), `Anthropic:FastModel` (default `claude-haiku-5-5`), `Anthropic:FastModelEffort` (default `low`; empty for models without effort support), `Anthropic:MaxTokens`, `Inbox:DraftDebounce`.
- Collection: `drafts`.

## Traceability

| Req | Code | Tests |
| --- | --- | --- |
| DRF-001, DRF-009, DRF-010 | `Ai/DraftWorker.cs`, `Ai/DraftService.cs` (fencing), `DataLayer/Repositories/ConversationRepository.cs` | `DraftLockTests` |
| DRF-002..008, DRF-024 | `Ai/DraftService.cs`, `Ai/DraftPrompts.cs`, `Ai/AnthropicClient.cs` | `DraftQualityTests.Draft_schema_requires_the_uncovered_note_as_a_string` (DRF-005) |
| DRF-011 | `Ai/DraftService.cs` (`BuildDraft`), `Ai/DraftPrompts.cs` (`DraftSchema`), `Ai/prompts.yaml` (`draft_system`), `DataLayer/Entities/Draft.cs`, `Common/Dtos/DraftDto.cs` | `DraftQualityTests`, `DtoMappingTests.Draft_keeps_what_the_sources_do_not_cover` |
| DRF-012 | `Ai/NbuExchangeRates.cs`, `Ai/ExchangeRateOptions.cs`, `Ai/DraftPrompts.cs` (`DraftUser`), `Ai/DraftService.cs`, `Core/DependencyInjection.cs` | `NbuExchangeRatesTests` |
| DRF-020..023 | `Inbox/ReplyService.cs` | — |

## Open questions

- Auto-send for high-confidence, low-risk topics (later phase; needs eval results first).
