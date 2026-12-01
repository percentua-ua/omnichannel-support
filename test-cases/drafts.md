# AI drafts

Integration cases here use fake Claude and Voyage HTTP handlers so they are deterministic and free.

### TC-DRF-001 — A burst of messages produces one draft
- **Refs:** DRF-001
- **Level:** integration · **Type:** functional · **Priority:** high
- **Automation:** planned

**Steps:** Three customer messages within 5 s; advance time past the debounce; run the draft worker.
**Expected:** Exactly one draft, `triggerMessageIds` has 3 ids.

### TC-DRF-002 — No draft when support had the last word
- **Refs:** DRF-002
- **Level:** integration · **Type:** functional · **Priority:** medium
- **Automation:** planned

**Steps:** Conversation whose last message is outbound; make it due.
**Expected:** No draft created.

### TC-DRF-003 — Draft request is built from masked context
- **Refs:** DRF-003, DRF-004, DRF-005, DRF-024
- **Level:** integration · **Type:** functional · **Priority:** high
- **Automation:** planned

**Steps:** 25 messages, one with a card number; generate a draft with fake Claude/Voyage.
**Expected:** Query rewrite uses the fast model; prompt has the last 20 messages, `[card]` instead of the number, 5 sources, a JSON-schema `output_config.format`; the draft stores model, tokens and query.

### TC-DRF-004 — Unknown citation ids are dropped
- **Refs:** DRF-006
- **Level:** integration · **Type:** functional · **Priority:** medium
- **Automation:** planned

**Steps:** Fake Claude returns `source_ids: [1, 9]` with 5 sources.
**Expected:** One citation (source 1).

### TC-DRF-005 — No sources means a human must answer
- **Refs:** DRF-007
- **Level:** integration · **Type:** functional · **Priority:** high
- **Automation:** planned

**Steps:** Empty knowledge base; fake Claude returns `needs_human: false`.
**Expected:** Draft has `needsHuman: true`.

### TC-DRF-006 — Draft is superseded when an operator replied meanwhile
- **Refs:** DRF-008
- **Level:** integration · **Type:** functional · **Priority:** medium
- **Automation:** planned

**Steps:** Operator sends a reply while the fake Claude call is in progress.
**Expected:** The new draft is stored as `Superseded`; no pending draft remains.

### TC-DRF-007 — Generation failure is recorded
- **Refs:** DRF-009
- **Level:** integration · **Type:** functional · **Priority:** medium
- **Automation:** planned

**Steps:** Fake Claude returns 500 for every attempt.
**Expected:** `lastDraftError` set; lease released; no draft.

### TC-DRF-008 — Drafts are disabled without an API key
- **Refs:** DRF-010
- **Level:** manual · **Type:** functional · **Priority:** low
- **Automation:** manual

**Steps:** Start without `Anthropic:ApiKey`; send a simulated message.
**Expected:** Startup log says drafts are disabled; no draft; `/api/system/status` shows AI disabled.

### TC-DRF-009 — Approve as-is or edited
- **Refs:** DRF-020
- **Level:** integration · **Type:** functional · **Priority:** high
- **Automation:** planned

**Steps:** Approve draft "A" unchanged; approve another with `finalText` "B".
**Expected:** First `Approved`, sent as author `Ai`; second `Edited`, `finalText` "B", sent as author `Operator`.

### TC-DRF-010 — Reject with a reason
- **Refs:** DRF-021
- **Level:** integration · **Type:** functional · **Priority:** medium
- **Automation:** planned

**Steps:** Reject a pending draft with reason "wrong policy".
**Expected:** Draft `Rejected` with the reason; nothing sent.

### TC-DRF-011 — Reviewing twice is a conflict
- **Refs:** DRF-022
- **Level:** integration · **Type:** functional · **Priority:** medium
- **Automation:** planned

**Steps:** Approve a draft, then approve and reject it again; approve an unknown id.
**Expected:** 409, 409, 404.

### TC-DRF-012 — Regenerate a draft
- **Refs:** DRF-023
- **Level:** integration · **Type:** functional · **Priority:** low
- **Automation:** planned

**Steps:** Conversation with `lastDraftError`; POST regenerate.
**Expected:** 202; error cleared; a new draft is generated.
