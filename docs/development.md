# Development: testing, workflow, code quality and CI

Back to the [README](../README.md).

## Testing

```powershell
dotnet test --solution SupportHub.slnx                                   # everything
dotnet test --solution SupportHub.slnx -- --filter-trait "Req=INB-002"   # one requirement
dotnet test --project tests/backend/SupportHub.UnitTests                         # one level
```

| Project | Scope | Needs |
| --- | --- | --- |
| `SupportHub.UnitTests` | pure logic; spec coverage check | nothing |
| `SupportHub.ApiTests` | routing, validation, webhook auth, problem details | nothing (no database) |
| `SupportHub.IntegrationTests` | ingestion, locks, … against real MongoDB | Docker, or `SUPPORTHUB_TEST_MONGO=<connection string>`; skipped otherwise |
| `src/frontend/` (`npm test`) | admin UI behaviour against a fake backend (Vitest + Testing Library) | Node |

- Tests are tagged with the requirement they verify: `[Trait("Req", "CHN-017")]`; web test titles start with the id (`it("UI-020.a …")`).
- Manual and AI-quality checks are test cases in [`test-cases/`](../test-cases/README.md); suites: smoke, regression, evals.
- xunit v3 on Microsoft.Testing.Platform (enabled in `global.json`).

### LLM evaluations and the LLM judge

[![Watch the evals demo](media/evals-demo.png)](media/evals-demo.mp4)

*The demo shows a golden case and an eval run, then a person labelling the LLM judge's verdicts and signing off the
golden cases in [`judge-labeler.html`](../tests/evals/judge-labeler.html), and `--sign-off` writing the verdicts into
`golden-run-log.md`.*

`dotnet test` never calls a model. What Claude actually drafts is checked by a separate console runner,
[`tests/evals/SupportHub.Evals`](../tests/evals/SupportHub.Evals), started on demand
(spec: [`specs/capabilities/evals`](../specs/capabilities/evals/spec.md), decision [0016](../specs/decisions/0016-offline-llm-evals.md)).
It feeds fixed inputs from YAML cases in [`test-cases/eval-cases/`](../test-cases/eval-cases) (`draft/`, and `golden/` for the
human-approved golden answers) through the production prompt code and grades each draft in three layers:

1. **Code checks** - `needs_human`, language, cited sources, regexes on the answer, style. They decide pass/fail.
2. **LLM judge** (`--judge`) - a cheaper model (`Evals:JudgeModel`, Haiku) grades each draft against the case's `judge`
   criteria from [`judge-rubric.yaml`](../test-cases/eval-cases/judge-rubric.yaml) (e.g. `grounded`, `no_promise`,
   `safe_medical`, `matches_golden`) and returns `pass` / `fail` / `unsure` with an evidence quote. The conversation
   and draft are given to it as data, so instructions inside them can't change the grading.
3. **Human review** - a reviewer labels judge verdicts; only those labels make the judge count.

A judge verdict counts towards pass/fail only for criteria **trusted** in `tests/evals/judge-calibration.json`: at
least 30 human labels, agreement ≥ 0.9 and false-pass rate ≤ 0.05 for the current judge model and prompt. Until then
every verdict is reported as `uncalibrated` and affects neither the exit code nor the baseline. A golden case is never
marked passed by the runner - the reviewer signs it off in `golden-review.jsonl` and `--sign-off` copies the verdicts
into `golden-run-log.md`. Both review files open in [`tests/evals/judge-labeler.html`](../tests/evals/judge-labeler.html)
(Edge or Chrome): Pass / Fail / note per item, Ctrl+S saves back into the file.

```powershell
dotnet run --project tests/evals/SupportHub.Evals -- --dry-run --judge           # free: validate cases, count calls, estimate cost
dotnet run --project tests/evals/SupportHub.Evals -- --runs 3 --judge             # PAID (~0.4 USD): all 31 cases x 3 runs
dotnet run --project tests/evals/SupportHub.Evals -- --tag golden --judge         # PAID: golden cases only
dotnet run --project tests/evals/SupportHub.Evals -- --cases "draft-off-*"        # one glob of case ids
dotnet run --project tests/evals/SupportHub.Evals -- --import-labels <review.jsonl>   # reviewer labels -> test-cases/eval-cases/labels.jsonl
dotnet run --project tests/evals/SupportHub.Evals -- --sign-off <golden-review.jsonl>   # golden verdicts -> that run's golden-run-log.md
dotnet run --project tests/evals/SupportHub.Evals -- --calibrate                  # PAID: judge vs labels -> judge-calibration.json
dotnet run --project tests/evals/SupportHub.Evals -- --runs 3 --update-baseline   # PAID: full run -> tests/evals/baseline.json
dotnet run --project tests/evals/SupportHub.Evals -- --runs 3 --judge --update-baseline --label prompt-v8 --archive   # PAID: + summary.md -> tests/evals/history/
```

The Anthropic key comes from `Anthropic__ApiKey` or the API's user secrets; the run stops at `Evals:MaxCostUsd`
(1 USD). Exit code: 0 ok, 1 a critical case below 1.00 or a regression against the baseline, 2 not completed.

Each run writes `tests/evals/results/<yyyyMMdd-HHmmss>/` (gitignored):

| File | What to look at |
| --- | --- |
| `summary.md` | start here: pass rate per case, failed checks, cost, latency, diff to the baseline |
| `runs.jsonl` | every run: raw model output, parsed draft, each check and judge verdict |
| `summary.json` | the same numbers for tools and the baseline |
| `review.md` / `review.jsonl` (`--judge`) | judge verdicts to label: `unsure`, a sample of uncalibrated ones, judge vs code-check disagreements. Fill `label` + `reviewer` in the `.jsonl`, then `--import-labels` |
| `golden-run-log.md` (golden cases) | pre-screen per golden case for the reviewer; Reviewer and Verdict are left for a person |
| `golden-review.jsonl` (golden cases) | each golden case with its golden answer and every draft. Set `verdict` + `reviewer` (in `judge-labeler.html`), then `--sign-off` |

Results are not committed. To keep an important run (a prompt or model change, a baseline update), add `--archive`: it copies
`summary.md` to [`tests/evals/history/`](../tests/evals/history)`<yyyy-MM-dd>-<label>.md` (committed, never overwritten), so
the PR diff shows the run. A run that did not complete (exit 2) is not archived.

## Development workflow

1. **Spec first** — change or create `specs/capabilities/<name>/spec.md` (the `architect` agent). Status `draft`.
2. **Approve** — review requirements and acceptance criteria; set `approved`.
3. **Implement** — the `developer` agent: code, tests tagged with requirement ids, traceability table.
4. **Verify** — the `code-reviewer` agent and `SpecCoverageTests`; status `implemented`.

Project-wide choices are recorded as ADRs in [`specs/decisions/`](../specs/decisions/README.md).

## Code quality

- `TreatWarningsAsErrors`, nullable reference types, `AnalysisLevel=latest-recommended`, code style enforced on build.
- `.editorconfig` defines style and naming; exceptions to analyzer rules are listed there with reasons.
- Central package versions in `Directory.Packages.props`; packages only from nuget.org (`nuget.config`).
- Check formatting: `dotnet format SupportHub.slnx --verify-no-changes`.
- LF line endings everywhere (`.gitattributes`).
- The .NET SDK is pinned in `global.json` (`rollForward: latestPatch`), so CI and developers build with the same
  analyzers; a newer feature band (which can add analyzer rules) is a deliberate change of that file.

## Continuous integration (GitHub Actions)

Three workflows in [`.github/workflows/`](../.github/workflows):

| Workflow | When | Jobs (check names) |
|---|---|---|
| [`ci.yml`](../.github/workflows/ci.yml) | every push, any branch (not for Markdown/`docs/`-only changes) | **.NET build + unit tests**, **UI typecheck + tests**, **Docker build (app / knowledge-sync-cron / mongo-backup)** |
| [`pr.yml`](../.github/workflows/pr.yml) | PRs to `master` (not drafts), or by hand | **Integration tests**, **Detect AI changes**, **LLM evals + judge** |
| [`secret-scan.yml`](../.github/workflows/secret-scan.yml) | every push and PR, docs included | **No credentials in git history** |

- **.NET build + unit tests** - Release build of `SupportHub.slnx` (warnings are errors), fails if the build changed
  `openapi.json` (spec not committed), then `SupportHub.UnitTests` and `SupportHub.ApiTests`. TRX results are uploaded.
- **UI typecheck + tests** - `npm ci`, `typecheck`, `npm test`, and fails if `npm run gen:api` changes `schema.ts`.
- **Docker build** - builds the three images without pushing; layers are cached in the GitHub Actions cache.
  The `app` image restores NuGet from the project files alone, so a code change reuses the restored layer, and skips
  analyzers (the .NET job enforces them).
- **Integration tests** - `SupportHub.IntegrationTests` against `mongodb-atlas-local`, started by Testcontainers.
- **LLM evals + judge** (paid) - runs only when the PR changes something that affects model output
  (`SupportHub.Core/Ai/`, `samples/*/prompts.yaml`, the API's `appsettings.yaml`, `tests/evals/` runner, baseline or
  calibration, `test-cases/eval-cases/`), when the PR has the **`run-evals`** label, or when started by hand
  (Actions → PR checks → Run workflow, with the number of runs). It prints the `--dry-run` cost estimate to the job
  summary, then runs `--judge --max-cost-usd 1` against `tests/evals/baseline.json`: exit 1 (quality below baseline)
  or 2 (run not completed) fails the check. `summary.md` goes into the job summary; the whole results folder is the
  `eval-results` artifact (30 days) - download it to label verdicts in `judge-labeler.html`. CI never updates the
  baseline or archives a run; do that locally (see [LLM evaluations](#llm-evaluations-and-the-llm-judge)).

A newer push cancels the older run of the same branch/PR, except a paid eval run in progress.

**Repository setup (once):**

1. **Environment `evals`** (Settings → Environments) with the secret `ANTHROPIC_API_KEY` - preferably its own key with a
   spend limit in the Anthropic Console. Keep *Deployment branches* at *No restriction*, or PR branches can't read the
   key; *Required reviewers* is optional (a person approves each paid run). Fork PRs never get the key.
2. **Label `run-evals`** (Issues → Labels).
3. **Branch ruleset for `master`** (Settings → Rules → Rulesets): require a pull request, block force pushes and
   deletion, and require the status checks `.NET build + unit tests`, `UI typecheck + tests`, `Docker build (app)`,
   `Docker build (knowledge-sync-cron)`, `Docker build (mongo-backup)`, `Integration tests`, `LLM evals + judge`. A
   check can be picked only after it has run once; a skipped eval job counts as passed. Renaming a job means updating
   the ruleset, or PRs wait for a check that never reports.

## Secret scanning

No credential may reach GitHub. Two layers:

```mermaid
flowchart LR
    P["git push"] -->|"GitHub push protection<br/>(repo setting)"| G["GitHub"]
    G -->|"Secret scan workflow<br/>every commit"| OK["PR can merge"]
```

| Layer | What it checks | Set up |
| --- | --- | --- |
| GitHub push protection | known provider tokens, rejects the push | *Settings → Code security → Secret Protection → Push protection* |
| **Secret scan** workflow | every commit in history ([gitleaks](https://github.com/gitleaks/gitleaks) v8.30.1, values redacted) | runs on every push and PR; a finding fails the check |

Optional, before pushing: `./scripts/dev/check-secrets.ps1` (whole history) or `-Staged` (the next commit). It uses a `gitleaks`
binary if installed (`winget install Gitleaks.Gitleaks`), otherwise the Docker image; without either it warns and skips,
and CI still checks. Only git content is scanned, never untracked files such as `.env`.

**A finding:** rotate the key at its provider first - once pushed it is public, even if the commit is removed - then
take it out of the change. A false positive: add `gitleaks:allow` as a comment on that line.
