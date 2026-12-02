# API and realtime

### TC-API-001 — Malformed ids and unknown API routes return 404
- **Refs:** API-001
- **Level:** api · **Type:** functional · **Priority:** medium
- **Automation:** automated — `RoutingTests.Malformed_ids_and_unknown_api_routes_return_404`

**Steps:** GET `/api/t/perfume/conversations/not-an-id`, `/api/t/perfume/conversations/123`, `/api/unknown`, `/api/t/perfume/unknown`.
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

**Steps:** Connect a SignalR client to `/hubs/t/perfume/inbox`; ingest a message.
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

### TC-API-009 — API routes live under the tenant prefix
- **Refs:** API-006
- **Level:** api · **Type:** functional · **Priority:** high
- **Automation:** automated — `RoutingTests.Api_routes_are_served_only_under_the_tenant_prefix`

**Steps:** `GET /api/t/perfume/system/status`, `GET /api/system/status`, `GET /health`.
**Expected:** 200, 404, 200.
