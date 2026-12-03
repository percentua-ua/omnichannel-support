# Non-functional

### TC-NFR-001 — The whole system runs on MongoDB alone
- **Refs:** NFR-001, NFR-002
- **Level:** manual · **Type:** smoke · **Priority:** high
- **Automation:** manual

**Steps:** `docker compose up -d`, then `dotnet run --project src/backend/SupportHub.Api`.
**Expected:** The API, job worker, draft worker and knowledge sync start; no other infrastructure is needed.

### TC-NFR-002 — No secrets in the repository
- **Refs:** NFR-003
- **Level:** manual · **Type:** security · **Priority:** high
- **Automation:** planned

**Steps:** Scan the repository for keys and tokens (gitleaks in CI).
**Expected:** No findings; keys only in user secrets or environment variables.

### TC-NFR-003 — Personal data is masked before it reaches Claude
- **Refs:** NFR-004
- **Level:** unit · **Type:** security · **Priority:** high
- **Automation:** automated — `PiiMaskerTests.Masks_personal_data`

**Steps:** Mask texts with card numbers, emails, phones and IBANs.
**Expected:** Each is replaced with its placeholder.

### TC-NFR-004 — The app starts with no integrations configured
- **Refs:** NFR-005
- **Level:** api · **Type:** functional · **Priority:** high
- **Automation:** automated — `RoutingTests.Health_returns_ok`

**Steps:** Start the API with only a Mongo connection string.
**Expected:** Startup succeeds and `/health` returns 200.

### TC-NFR-005 — External calls are resilient
- **Refs:** NFR-006
- **Level:** manual · **Type:** functional · **Priority:** medium
- **Automation:** planned

**Steps:** Point `Voyage:BaseUrl` at a server that fails twice then succeeds; run a search.
**Expected:** The search succeeds after retries; repeated failures open the circuit.

### TC-NFR-006 — Warnings fail the build
- **Refs:** NFR-007
- **Level:** manual · **Type:** quality · **Priority:** low
- **Automation:** manual

**Steps:** Introduce an unused variable; build.
**Expected:** The build fails.

### TC-NFR-007 — Daily MongoDB backup and restore
- **Refs:** NFR-008
- **Level:** manual · **Type:** functional · **Priority:** high
- **Automation:** manual

**Steps:** With the Compose stack running: `./scripts/dev/backup-mongo.ps1`; `Get-ChildItem .local/backups/mongodb`;
`./scripts/dev/restore-mongo.ps1 -Database supporthub_bags -ToDatabase scratch_bags`; compare
`countDocuments()` of every collection in `supporthub_bags` and `scratch_bags`. Back up again.
`docker compose logs mongo-backup`.
**Expected:** A new dated archive appears in `.local/backups/mongodb`; every collection count matches; the second backup
adds a file and keeps the first; the log shows the cron schedule.
