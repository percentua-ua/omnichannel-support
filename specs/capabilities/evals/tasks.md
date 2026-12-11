# LLM evaluations — tasks

Temporary checklist while implementing [spec.md](spec.md) (design: [design.md](design.md)). Delete this file when the
spec is `implemented`. Phase 1 first; phases 2-4 get their own task list once phase 1 is merged.

Unit tests below go to `tests/backend/SupportHub.UnitTests/Evals/` with `[Trait("Req", "EVL-0NN")]`; they use a fake
`HttpMessageHandler` for Anthropic and never the real API. *(independent)* = can be done in parallel with the
neighbouring tasks once task 1 is done.

## Phase 1

- [x] 1. EVL-001, EVL-002, EVL-003, EVL-006 — project skeleton and DI without MongoDB
  - `tests/evals/Directory.Build.props` (imports the root props only), `tests/evals/SupportHub.Evals/SupportHub.Evals.csproj`
    (Exe, `IsTestProject=false`, ref `SupportHub.Core`, `UserSecretsId=supporthub-api`, `InternalsVisibleTo SupportHub.UnitTests`),
    `appsettings.yaml`, `Program.cs`, `EvalHost.cs`.
  - `src/backend/SupportHub.Core/SupportHub.Core.csproj`: `<InternalsVisibleTo Include="SupportHub.Evals" />`.
  - `tests/backend/SupportHub.UnitTests/SupportHub.UnitTests.csproj`: `ProjectReference` to the Evals project.
  - `SupportHub.slnx`: add the project under a `/tests/evals/` folder. `.gitignore`: `tests/evals/results/`.
  - [x] EVL-001.a/b: `SolutionTests` (slnx lists the project; it is not a test project and has no test class)
  - [x] EVL-002.a/b: request built by the runner equals the `DraftPrompts` output for the same input (fake handler captures it); host builds without a Mongo connection string
  - [x] EVL-003.a: no key → exit 2, no HTTP request
  - [x] EVL-006.a: models and prices in the Evals `appsettings.yaml` equal every tenant's `Anthropic` section in the API's `appsettings.yaml`
- [x] 2. EVL-010, EVL-011, EVL-012, EVL-014, EVL-015 — case model and loader (`Cases/EvalCase.cs`, `Cases/EvalCaseLoader.cs`)
  - Strict YAML (unknown fields fail), id = file name, conversation → `Message`, sources → `KnowledgeHit`, rates → `ExchangeRate`, tenant → shop prompts.
  - `golden` field (`tc`, `answer`, `uploads`): required in `golden/`, a load error elsewhere; `golden/` cases load with `--stage draft`; `uploads` paths must exist.
  - [x] EVL-010.a/b, EVL-011.a/b, EVL-012.a: unit tests on files under a temp folder plus one real case file
  - [x] EVL-014.a: test that every `+` number in `test-cases/eval-cases/**` is `+380 00 000 00 00` and every email is on `example.com`/`.example`
  - [x] EVL-015.a/b: real `gld-001-delivery-price-en.yaml`; temp files for the three load errors; `--tag golden` selects 11
  - [x] EVL-015.c: every golden source `text` is inside the section of the `samples/perfume-shop/{knowledge,manual-upload}` file with that H1 title and heading path (parse with `MarkdownSectionParser`)
  - [x] Load all 31 cases in `test-cases/eval-cases/draft/` and `golden/` without errors (one test)
- [x] 3. EVL-013, EVL-016 — case refs and golden answers in `SpecCoverageTests` *(independent)*
  - `tests/backend/SupportHub.UnitTests/Specs/SpecCatalog.cs`: read `test-cases/eval-cases/**/*.yaml` (`^id:` and the one-line `^reqs: \[...\]`); `SpecCoverageTests`: unique ids, id = file name, refs exist. Evals refs count as coverage like test-case refs.
  - Golden: `SpecCatalog.GoldenAnswers` from `test-cases/suites/golden.md` (per `### TC-GLD-NNN`, the text between the first and last `"` of `**Golden answer:**`); `golden.tc` / `golden.answer` from the YAML with YamlDotNet (block scalar). Tests: tc exists, tc unique, every TC-GLD with an answer has a file, answers equal.
  - [x] EVL-013.a/b
  - [x] EVL-016.a/b
- [x] 4. EVL-020, EVL-021, EVL-022, EVL-023 — checks (`Grading/DraftChecks.cs`, `StylePatterns.cs`, `AnswerLanguage.cs`) *(independent of 3)*
  - [x] EVL-020.a..e, EVL-021.a, EVL-022.a, EVL-023.a (pure unit tests on `Draft` + raw output; 023 with the fake handler)
- [x] 5. EVL-004, EVL-005, EVL-030, EVL-050, EVL-051, EVL-052 — runner (`Running/EvalRunner.cs`, `Program.cs`)
  - [x] EVL-004.a/b (dry run), EVL-005.a, EVL-030.a/b, EVL-050.a, EVL-051.a (fake handler records start/end times), EVL-052.a
- [x] 6. EVL-031, EVL-032, EVL-033, EVL-034, EVL-035 — report, baseline, exit codes (`Reporting/*`)
  - [x] EVL-031.a (cost = `AnthropicClient.EstimateCostUsd`), EVL-032.a (files; `results/` is gitignored), EVL-033.a/b, EVL-034.a, EVL-035.a/b
- [x] 7. EVL-040, EVL-041 — variants (`EvalHost.cs`: merged prompts file per tenant, model override, label)
  - [x] EVL-040.a/b, EVL-041.a
- [ ] 8. First real run (reuses the API's key from the `supporthub-api` user secrets; 31 cases incl. the 11 golden ones, about 2 USD): `--runs 3`, inspect `summary.md`, fix case
      expectations only where the *case* is wrong (never to match a bad draft), then `--update-baseline` and commit
      `tests/evals/baseline.json`. Report the real pass rates and cost.
- [x] 9. Docs: `CLAUDE.md` command line for the runner, `test-cases/suites/evals.md` (replace "planned" text),
      `docs/architecture.md` one paragraph; turn TC-EVL-0xx `planned` into `automated`; fill the traceability table;
      remove the "evals pending" note in `assistant-rules/spec.md` traceability (that spec change goes back to `draft`
      for approval). *Not done: the "evals pending" note stays until task 8 has produced real results.*

## Phase 2

- [x] 10. EVL-060, EVL-061 — judge (`Grading/LlmJudge.cs`, `JudgeRubric.cs`, `RubricCriterion.cs`, `JudgeVerdict.cs`, `JudgeResult.cs`)
  - `test-cases/eval-cases/judge-rubric.yaml` with the 9 criteria the case files use; loader: judge items need a rubric id
    of the rubric and an `expect`, no duplicates.
  - `Evals:JudgeModel`, `Evals:JudgeMaxTokens`; `--judge`; operation `eval_judge`; judge cost in the budget (`Running/Budget.cs`
    moved out of `EvalRunner`) and in `suite.judgeCostUsd`; dry run counts and estimates judge calls.
  - [x] EVL-060.a (fake judge `pass` + `unsure`: verdicts, evidence, tokens, cost), no judge without `--judge`, budget, dry run, unpriced judge model
  - [x] EVL-061: prompt treats the blocks as data and escapes the judge's own tags in graded text (unit)
  - [ ] EVL-061.a with the real judge (self-test case) — needs a paid run; TC-EVL-061 stays planned
- [x] 11. EVL-066 — `matches_golden` in the rubric; `<golden_answer>` only for that item; load error outside golden cases
  - [x] EVL-066.a/b (fake judge captures the request; temp case in `draft/`)
  - [ ] EVL-066.c with the real judge — needs a paid run and calibration; TC-EVL-067 stays planned
- [x] 12. EVL-062, EVL-065 — trust from `tests/evals/judge-calibration.json` (`Grading/JudgeTrust.cs`); trusted verdicts are `judge.<id>` must checks
  - [x] EVL-062.a, EVL-065.a (no file; other model; other rubric hash; trusted `fail` fails the run)
  - [x] EVL-062.b, EVL-035.c (review fixes: corrupt calibration file → exit 2 before any call; failed judge call → run not completed, no baseline)
- [x] 13. EVL-063 — `review.md` / `review.jsonl` (`Grading/ReviewQueue.cs`, `ReviewItem.cs`), `--sample-for-review`, `--import-labels` → `labels.jsonl` (`LabelRecord.cs`)
  - [x] EVL-063.a, sampling limit, trusted disagreement, invalid imports write nothing, second import adds nothing
  - [x] EVL-063.b, EVL-063.c (review fixes: draft hash over answer + needs_human + reason + uncovered; corrected labels appended, latest wins; corrupt files → exit 2 naming file and line; missing final line break)
- [x] 14. EVL-064 — `--calibrate` (`Running/CalibrationRunner.cs`, `Grading/Calibration.cs`, `CalibrationFile.cs`, …)
  - [x] EVL-064.a (40 labels → agreement 0.925, kappa 0.8065, false pass 0.025, trusted; next `--judge` run trusts it), thresholds, stale labels skipped, no labels → exit 2
  - [x] EVL-064.b (review fix: trust recomputed at load from stored stats and current thresholds)
  - [ ] First 30+ labels per criterion from a reviewer, then `--calibrate` (TC-EVL-065, manual; `matches_golden` labels from golden runs: 11 cases × 3 runs)
- [x] 15. EVL-067, EVL-068 — `Reporting/GoldenRunLog.cs`: `golden-run-log.md`, pre-screen, Reviewer/Verdict always empty
  - [x] EVL-067.a/b, EVL-068.a (unit, fake handler and fake judge; `--update-baseline` included)
- [x] 16. EVL-010 hardening — control characters other than tab and line breaks in any case string are a load error (`Cases/ControlCharacters.cs`), EVL-010.c, TC-EVL-017
- [x] 17. Docs: spec version 4 (EVL-010.c, settings, traceability), design Phase 2 notes, `test-cases/evals.md`, `CLAUDE.md` commands, `docs/architecture.md`
- [ ] First paid `--judge` run (the user): `--tag golden --judge`, read `golden-run-log.md` and `review.md`
- [ ] Docs: `test-cases/suites/golden.md` *Run log* gets one line pointing at `golden-run-log.md` - only after the user decides about golden.md (spec Decisions 12)

## Phase 3 (outline)

- [ ] EVL-070..073 — query rewrite and retrieval stages
- [ ] EVL-074, EVL-075 — `Running/ChainRunner.cs`: fixture per file set (base + `golden.uploads`), query rewrite → search → draft; expected documents by title + heading; `draft-chain` summary
  - [ ] EVL-074.a, EVL-075.a (integration: docker-compose MongoDB, fixed embeddings, fake Anthropic handler), EVL-074.b (unit)

## Phase 4 (outline)

- [ ] EVL-080 — image stage
- [ ] EVL-081, EVL-082, EVL-083 — `scripts/evals/draft-metrics.js` (read-only `mongosh`; `SUPPORTHUB_DB`, `METRICS_FROM`, `METRICS_TO`); `scripts/evals/README.md` with the run command
  - [ ] EVL-081.a/b/c, EVL-082.a, EVL-083.a: integration test that seeds a tenant database, runs the script with `mongosh` inside the MongoDB container and checks the printed JSON, the absence of seeded texts and the unchanged documents
