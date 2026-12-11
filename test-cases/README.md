# Test cases

TestRail-style test cases, versioned with the code. Specs say **what** must hold (`specs/`); test cases say
**how we check it** — automated or by hand. Automated tests live in `tests/` and are linked from here.

```
test-cases/
  README.md            this file: format and conventions
  suites/              runs that group cases (smoke, regression, evals)
  eval-cases/<stage>/  YAML inputs and expected properties for the LLM eval runner (EVL, tests/evals)
  eval-cases/golden/   the golden cases (suites/golden.md, TC-GLD-*) in the same format, with their golden answer
  <capability>.md      one section per capability, same names as specs/capabilities/
```

## Case format

Every case is a `###` heading with an id, followed by fields. The spec coverage test
(`tests/backend/SupportHub.UnitTests/Specs/SpecCoverageTests.cs`) parses this format, so keep it exact.

```markdown
### TC-INB-002 — Duplicate delivery is ignored
- **Refs:** INB-002
- **Level:** integration · **Type:** functional · **Priority:** high
- **Automation:** automated — `InboxIngestTests.Duplicate_delivery_is_ignored`

**Steps:** Deliver the same Telegram update twice.
**Expected:** One message stored; `unreadCount` stays 1.
```

| Field | Values |
| --- | --- |
| Id | `TC-<PREFIX>-<NNN>`; never reused or renumbered |
| Refs | requirement ids from `specs/`, comma-separated |
| Level | `unit`, `integration`, `api`, `e2e`, `eval`, `manual` |
| Type | `functional`, `security`, `smoke`, `regression`, `quality` |
| Priority | `high`, `medium`, `low` |
| Automation | `automated — \`Class.Method\``, `manual`, `planned` |

## Rules (enforced by `SpecCoverageTests`)

- Every requirement of a spec with status `implemented` is covered by a tagged test (`[Trait("Req", …)]`) or by at least one test case here.
- Refs and test traits point at existing requirement ids.
- `automated` cases name a test method that exists in `tests/`.
- Case ids are unique.

`planned` marks a known gap: the requirement is implemented but not yet checked. Turning `planned` into
`automated` is the backlog for test work.

## Running

- Automated: `dotnet test --solution SupportHub.slnx` (filter one requirement: `-- --filter-trait "Req=INB-002"`).
  Integration tests need Docker, or `SUPPORTHUB_TEST_MONGO` pointing at the docker-compose MongoDB.
- Manual and eval cases: follow the steps; record results in the run you are doing (see `suites/`).
- Golden cases (`suites/golden.md`, `TC-GLD-*`): drafts are compared with a human-approved `**Golden answer:**`
  and signed off by a real reviewer; automation and agents may only pre-screen them.
- Exporting to TestRail later: `trcli` can import the JUnit results of `dotnet test --report-junit` and match cases by id.
