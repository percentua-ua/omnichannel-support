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

### TC-DRF-006 — Draft is obsolete when an operator replied meanwhile
- **Refs:** DRF-008
- **Level:** integration · **Type:** functional · **Priority:** medium
- **Automation:** planned

**Steps:** Operator sends a reply while the fake Claude call is in progress.
**Expected:** The new draft is stored as `Obsolete`; no pending draft remains.

### TC-DRF-007 — Generation failure is recorded
- **Refs:** DRF-009
- **Level:** integration · **Type:** functional · **Priority:** medium
- **Automation:** planned

**Steps:** Fake Claude returns 500 for every attempt.
**Expected:** `lastDraftError` set; lock released; no draft.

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

### TC-DRF-013 — Gaps in the sources reach the operator, not the customer
- **Refs:** DRF-005, DRF-011
- **Level:** unit · **Type:** functional · **Priority:** high
- **Automation:** automated — `DraftQualityTests.Draft_keeps_the_uncovered_note_from_the_model`

**Steps:** Build a draft from model output with `uncovered: " Where the leather comes from "`, then from output without the field; map the draft to `DraftDto`.
**Expected:** `uncovered` is "Where the leather comes from" on the draft and the DTO; empty when the field is missing. The schema lists `uncovered` as a required string.

### TC-DRF-014 — Confidence has fixed anchors
- **Refs:** DRF-011
- **Level:** unit · **Type:** functional · **Priority:** medium
- **Automation:** automated — `DraftQualityTests.Draft_prompt_defines_the_confidence_anchors`

**Steps:** Load the default `draft_system` prompt.
**Expected:** It defines confidence by the anchors 0.9–1, 0.7–0.9, 0.4–0.7 and below 0.4 (DRF-011).

### TC-DRF-015 — Official NBU rates in the draft prompt
- **Refs:** DRF-012
- **Level:** unit · **Type:** functional · **Priority:** high
- **Automation:** automated — `NbuExchangeRatesTests.Returns_the_configured_currencies_for_the_Kyiv_date`

**Steps:** Stub the NBU API with USD, EUR and PLN rates; ask for rates at 22:30 UTC on 3 December; build a draft prompt with them.
**Expected:** The request is for the Kyiv date 20261204; only USD and EUR come back; the prompt has an `<exchange_rates>` block with `1 USD = 41.5123 UAH (04.12.2026)`, and no block when there are no rates.

### TC-DRF-016 — NBU rates are fetched once a day and an outage doesn't block drafts
- **Refs:** DRF-012
- **Level:** unit · **Type:** functional · **Priority:** medium
- **Automation:** automated — `NbuExchangeRatesTests.Failure_keeps_earlier_rates_and_waits_before_retrying`

**Steps:** Fetch rates, move the clock within the same Kyiv day and to the next day; then make the API fail.
**Expected:** One request per Kyiv day; on failure the earlier rates (with their date) are returned and no new request is made for 10 minutes; with no earlier rates, none are returned.

### TC-DRF-017 — Budget in another currency (manual)
- **Refs:** AST-004, DRF-012
- **Level:** manual · **Type:** quality · **Priority:** high
- **Automation:** manual

**Steps:** Simulate a `bags` customer: "Хочу ексклюзивну сумку на подарунок чоловіку до 500$".
**Expected:** The draft compares prices with the budget converted by the NBU rate (about 500 × rate UAH, rounded), says it is by the NBU rate, and doesn't say it has no exchange rate.
