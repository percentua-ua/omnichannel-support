# Assistant evals suite

Run when the draft prompt, the Claude model, the embedding model or the knowledge base changes.
All `TC-AST-001` … `TC-AST-016` cases from `../assistant-rules.md`, in order:

```powershell
./samples/perfume-shop/simulate.ps1
```

Record per case: pass / fail, and for failures the draft text and what was wrong. A failure is fixed by
changing the prompt, the knowledge base or the spec — never by editing the expected result to match.

**Automated eval runner (EVL phase 1):** `tests/evals/SupportHub.Evals` sends the fixed cases in `../eval-cases/draft/`
and `../eval-cases/golden/` through the production prompt code to the real API, several times each, grades them with
code checks and compares pass rates with `tests/evals/baseline.json` (see [the EVL spec](../../specs/capabilities/evals/spec.md),
TC-EVL-090 and TC-EVL-091). It calls the paid API, so it runs only on request:

```powershell
dotnet run --project tests/evals/SupportHub.Evals -- --dry-run           # validate cases, count calls, estimate cost (free)
dotnet run --project tests/evals/SupportHub.Evals -- --runs 3            # real run; results in tests/evals/results/
dotnet run --project tests/evals/SupportHub.Evals -- --tag golden        # the golden cases only
```

Exit code 0 = no critical case below 1.0 and no regression, 1 = quality failure, 2 = could not complete. Until the
first real run has produced `tests/evals/baseline.json`, every case is reported `new` and this manual suite stays the
check; the LLM judge (phase 2) is not part of the runner yet.
