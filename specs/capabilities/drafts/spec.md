---
title: AI reply drafts
prefix: DRF
status: implemented
version: 2
---

# AI reply drafts

## Purpose

Prepare a reply for every customer question, grounded in the knowledge base, for an operator to approve.

## Requirements

### Generation

- **DRF-001** When a conversation's `draftDueAt` has passed, one worker shall claim it (lease 3 min), clear `draftDueAt` and generate a draft. Messages arriving meanwhile set a new `draftDueAt`, so the conversation is processed again afterwards.
- **DRF-002** A draft shall be generated only if the latest message is from the customer.
- **DRF-003** The system shall use the last 20 messages as context, with personal data masked (AST-006).
- **DRF-004** The system shall rewrite the conversation into one standalone search query with `Anthropic:FastModel`, then retrieve the top 5 knowledge chunks (KNW-030).
- **DRF-005** The system shall generate the draft with `Anthropic:Model` using structured outputs (`output_config.format`, JSON schema) so the result is structured: `answer`, `source_ids`, `confidence` (0–1), `needs_human`, `reason`, `language`. A response stopped by `max_tokens` or declined (`refusal`) shall fail the generation (DRF-009). See [ADR 0007](../../decisions/0007-structured-output-for-drafts.md).
- **DRF-006** Citations shall include only source ids that were actually provided; invalid ids are dropped.
- **DRF-007** `needsHuman` shall be true when the model says so **or** when no knowledge chunks were found.
- **DRF-008** Saving a new draft shall mark older pending drafts of the conversation `Superseded`. If an outbound message was created after the triggering message, the new draft itself is saved as `Superseded`.
- **DRF-009** When generation fails, the error shall be stored in `conversations.lastDraftError` and the lease released; no automatic retry (HTTP-level retries still apply, NFR-006).
- **DRF-010** When `Anthropic:ApiKey` is not set, draft generation shall be disabled.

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
- **DRF-008.a** Given an operator replied while the draft was generating, then the new draft is stored as `Superseded`.
- **DRF-020.a** Given a pending draft with text "A", when approved with `finalText` "B", then the draft is `Edited`, `finalText` is "B" and an outbound message "B" is queued.
- **DRF-022.a** Given an approved draft, when approved again, then 409.

## Interfaces

- Config: `Anthropic:ApiKey`, `Anthropic:Model` (default `claude-sonnet-5-5`), `Anthropic:FastModel` (default `claude-haiku-4-5`), `Anthropic:MaxTokens`, `Inbox:DraftDebounce`.
- Collection: `drafts`.

## Traceability

| Req | Code | Tests |
| --- | --- | --- |
| DRF-001, DRF-009, DRF-010 | `Ai/DraftWorker.cs` | — |
| DRF-002..008, DRF-024 | `Ai/DraftService.cs`, `Ai/DraftPrompts.cs`, `Ai/AnthropicClient.cs` | — |
| DRF-020..023 | `Inbox/ReplyService.cs` | — |

## Open questions

- Auto-send for high-confidence, low-risk topics (later phase; needs eval results first).
