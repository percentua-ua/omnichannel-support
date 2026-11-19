# API and realtime

### TC-API-001 — Malformed ids and unknown API routes return 404
- **Refs:** API-001
- **Level:** api · **Type:** functional · **Priority:** medium
- **Automation:** automated — `RoutingTests.Malformed_ids_and_unknown_api_routes_return_404`

**Steps:** GET `/api/conversations/not-an-id`, `/api/conversations/123`, `/api/unknown`.
**Expected:** 404 each time (never the UI's `index.html`).

### TC-API-002 — Errors are problem details
- **Refs:** API-002
- **Level:** api · **Type:** functional · **Priority:** medium
- **Automation:** automated — `ReplyTests.Empty_reply_is_rejected_with_problem_details`

**Steps:** Trigger a validation error.
**Expected:** `application/problem+json`.

### TC-API-003 — Health endpoint
- **Refs:** API-003
- **Level:** api · **Type:** smoke · **Priority:** high
- **Automation:** automated — `RoutingTests.Health_returns_ok`

**Steps:** GET `/health`.
**Expected:** 200.

### TC-API-004 — The OpenAPI contract is current
- **Refs:** API-003, API-004
- **Level:** manual · **Type:** regression · **Priority:** high
- **Automation:** planned

**Steps:** Build; check `git diff specs/capabilities/api/openapi.json` (CI step).
**Expected:** No diff, or a diff that matches a change in `specs/capabilities/api/spec.md`.

### TC-API-008 — Every response has a typed schema
- **Refs:** API-005
- **Level:** api · **Type:** functional · **Priority:** medium
- **Automation:** automated — `OpenApiTests.Every_get_endpoint_documents_its_json_response`

**Steps:** GET `/openapi/v1.json`.
**Expected:** Every GET has a named JSON response schema; no anonymous types; numbers aren't typed as strings.

### TC-API-005 — Realtime events on ingest
- **Refs:** API-010
- **Level:** integration · **Type:** functional · **Priority:** high
- **Automation:** planned

**Steps:** Connect a SignalR client to `/hubs/inbox`; ingest a message.
**Expected:** `inboxChanged` for the message and for the conversation.

### TC-API-006 — Change stream recovers
- **Refs:** API-011
- **Level:** integration · **Type:** functional · **Priority:** medium
- **Automation:** planned

**Steps:** Restart MongoDB while a client is connected; ingest a message afterwards.
**Expected:** Events resume without restarting the API.

### TC-API-007 — Admin UI is served with client-side routing
- **Refs:** API-012
- **Level:** api · **Type:** functional · **Priority:** medium
- **Automation:** planned

**Steps:** Put a built UI in `wwwroot`; GET `/`, `/inbox/abc`, `/api/unknown`.
**Expected:** `index.html`, `index.html`, 404.
