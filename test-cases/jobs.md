# Jobs and coordination

### TC-JOB-001 — Exponential backoff with a cap
- **Refs:** JOB-003
- **Level:** unit · **Type:** functional · **Priority:** medium
- **Automation:** automated — `JobQueueTests.Backoff_doubles_and_is_capped`

**Steps:** Compute backoff for attempts 1, 2, 3, 20.
**Expected:** 5 s, 10 s, 20 s, 600 s.

### TC-JOB-002 — Enqueue and atomic claim
- **Refs:** JOB-001, JOB-002
- **Level:** integration · **Type:** functional · **Priority:** high
- **Automation:** planned

**Steps:** Enqueue in a transaction; claim from two workers concurrently; let one lock expire.
**Expected:** Each job claimed by one worker; the expired one is claimable again.

### TC-JOB-003 — Dead-lettering
- **Refs:** JOB-003
- **Level:** integration · **Type:** functional · **Priority:** high
- **Automation:** planned

**Steps:** Handler that always fails, max attempts 5.
**Expected:** After the 5th failure status `Dead`; `OnDeadAsync` called once.

### TC-JOB-004 — Timeout counts as a failure
- **Refs:** JOB-004
- **Level:** integration · **Type:** functional · **Priority:** medium
- **Automation:** planned

**Steps:** Handler with a 1 s timeout that takes 5 s.
**Expected:** Attempt recorded as failed with a timeout error.

### TC-JOB-005 — Completed jobs expire
- **Refs:** JOB-005
- **Level:** integration · **Type:** functional · **Priority:** low
- **Automation:** planned

**Steps:** Inspect indexes on `jobs`.
**Expected:** TTL index on `completedAt` with 7 days.

### TC-JOB-006 — Retry a dead job
- **Refs:** JOB-006
- **Level:** manual · **Type:** functional · **Priority:** medium
- **Automation:** manual

**Steps:** Produce a dead `send_reply` job (no channel configured); POST `/api/jobs/{id}/retry`.
**Expected:** 202; job `Pending` with attempts 0; retrying a non-dead job → 409.

### TC-JOB-007 — Locks are exclusive until they expire
- **Refs:** JOB-010
- **Level:** integration · **Type:** functional · **Priority:** high
- **Automation:** automated — `LockRepositoryTests.Lock_is_exclusive_until_it_expires`

**Steps:** A acquires; B tries; A renews; time passes the TTL; B tries.
**Expected:** B fails, A renews, B succeeds after expiry.

### TC-JOB-008 — Jobs API shows only the tenant's jobs
- **Refs:** JOB-007
- **Level:** integration · **Type:** security · **Priority:** high
- **Automation:** automated — `TenancyTests.Another_tenant_neither_lists_nor_retries_a_dead_job`

**Steps:** Create a dead job in `bags`; inside `perfume` list dead jobs and retry it (what `GET /api/t/perfume/jobs?status=Dead`
and `POST /api/t/perfume/jobs/{id}/retry` call; the controller answers 409 when the retry returns false).
**Expected:** Not listed; not retried; the job is still `Dead` in `bags`.
