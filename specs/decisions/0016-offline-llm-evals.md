# 0016 — LLM evaluations run on demand, outside the default test run

- Status: accepted
- Date: 2026-12

## Context

The assistant's behaviour (AST, DRF) is only checked by tests that parse fixed model output and pin sentences of the
prompt. Checking what the model actually does needs calls to the real Anthropic API: they cost money, need a key and
network, and give different answers on each call. The default `dotnet test --solution SupportHub.slnx` must stay free,
offline and deterministic, and the golden suite stays the human sign-off for draft quality.

## Decision

- LLM evaluations live in a console project `tests/evals/SupportHub.Evals`, listed in `SupportHub.slnx` so every build
  compiles it, but not a test project, so `dotnet test` never runs it; it is started on demand (later nightly) with
  `dotnet run`. The unit tests reference it to test its graders with a fake HTTP handler instead of the API.
- Evals call the production prompt code (`DraftPrompts`, `DraftService.BuildDraft`, `AnthropicClient`, `PromptCatalog`)
  with fixed inputs from YAML cases in `test-cases/eval-cases/`, and grade expected properties, not exact text: code
  checks first, then an LLM judge that counts only once calibrated against human labels, then human review.
- Each case runs several times; results are pass rates, compared with a committed `tests/evals/baseline.json`.
- No new infrastructure: the draft, query-rewrite and image stages need only the Anthropic API; the retrieval stage uses
  the existing MongoDB (NFR-001).

## Consequences

- Prompt and model changes can be compared on the same cases with numbers (pass rate, cost, latency).
- `SupportHub.Core` grants `InternalsVisibleTo` to `SupportHub.Evals`; renaming those internals breaks the eval build,
  which is intended.
- Someone must run the evals and keep the baseline honest; nothing forces it until a scheduled run exists.
- The model and price defaults exist twice (API and evals settings); a unit test keeps them equal (EVL-006).
