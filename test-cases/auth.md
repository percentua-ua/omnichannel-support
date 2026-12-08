# Sign-in, sessions and roles

Spec: [auth/spec.md](../specs/capabilities/auth/spec.md). API tests run the real bearer handler against an in-memory
session store with a fake clock; the MongoDB store has its own integration test. Users are invented
(`admin@example.test` SuperAdmin, `operator@example.test` Operator of `perfume`, `manager@example.test` TenantAdmin of
`bags` and Operator of `perfume`).

### TC-AUTH-001 — Login goes to Google and comes back only to local pages
- **Refs:** AUTH-001, AUTH-002
- **Level:** api · **Type:** security · **Priority:** high
- **Automation:** automated — `AuthEndpointTests.Login_never_redirects_to_another_site`

**Steps:** With a (fake) Google client, `GET /auth/login?returnUrl=/t/bags/jobs&selectAccount=true`, then with `https://evil.example/`, `//evil.example/`, `/\evil.example`, `javascript:alert(1)`; without a Google client, `GET /auth/login`.
**Expected:** 302 to `accounts.google.com` with `prompt=select_account` and callback `/signin-google`; the protected state returns to `/t/bags/jobs`, and to `/` for every foreign URL; without a client, 302 to `/login?error=google-not-configured`.

### TC-AUTH-002 — Only verified, configured Google accounts get a session
- **Refs:** AUTH-003
- **Level:** api · **Type:** security · **Priority:** high
- **Automation:** automated — `GoogleSignInTests.Unknown_or_unverified_emails_get_no_session`

**Steps:** Complete the Google callback for a verified unknown email, an unverified configured email, a configured email without `email_verified`, and a verified configured email in another case.
**Expected:** The first three: no session, no cookie, 302 to `/no-access` (no email in the URL). The last: a `SupportHub.Refresh` cookie (HttpOnly, `Path=/auth`, `SameSite=Strict`) and 302 to the return URL.

### TC-AUTH-003 — Refresh rotates; reuse after the grace revokes the session
- **Refs:** AUTH-005, AUTH-006, AUTH-007
- **Level:** api · **Type:** security · **Priority:** high
- **Automation:** automated — `AuthEndpointTests.Reusing_a_rotated_refresh_token_revokes_the_session`

**Steps:** Refresh a new session; refresh again with the old token at once; then 31 s later with the old token.
**Expected:** A new access token (15 min) and a new cookie; at once: an access token without a cookie; 31 s later: 401, and the session's newest tokens are 401 too.

### TC-AUTH-004 — Access tokens expire, and logout and config removal end them
- **Refs:** AUTH-004, AUTH-008
- **Level:** api · **Type:** security · **Priority:** high
- **Automation:** automated — `AuthorizationTests.Expired_and_unknown_access_tokens_are_401`

**Steps:** Call `/api/me` with an unknown token, a fresh token, the token after 15 minutes, a token of an email that is not configured, and a token after `POST /auth/logout`.
**Expected:** 200 only for the fresh token; 401 otherwise; the unconfigured user's session is revoked.

### TC-AUTH-005 — Configuration is validated at startup
- **Refs:** AUTH-010, AUTH-011
- **Level:** unit · **Type:** functional · **Priority:** high
- **Automation:** automated — `AuthSettingsTests.Every_configuration_problem_is_reported_in_one_error`

**Steps:** Load emails without `@`, a duplicate in another case, an unknown tenant, a user without tenants, lifetimes in the wrong order; separately a role `Owner`, a duration `soon` and a misspelt key.
**Expected:** One error naming each problem; the binder errors stop startup too; a valid section maps emails case-insensitively and SuperAdmins to TenantAdmin of every tenant.

### TC-AUTH-006 — Role matrix per tenant
- **Refs:** AUTH-012, AUTH-020, AUTH-021, AUTH-022
- **Level:** api · **Type:** security · **Priority:** high
- **Automation:** automated — `AuthorizationTests.An_operator_may_use_the_operator_endpoints_of_their_tenant_only`

**Steps:** Call every Operator and TenantAdmin endpoint and the hub negotiate of `perfume` and `bags` as Operator of `perfume`, TenantAdmin of `bags`, SuperAdmin and anonymous.
**Expected:** Operator: Operator endpoints of `perfume` pass, its admin endpoints and all of `bags` are 403. TenantAdmin of `bags`: admin endpoints of `bags` pass, of `perfume` 403. SuperAdmin: all pass. Anonymous: 401 problem with `WWW-Authenticate: Bearer`, no redirect. `/health`, webhooks and the UI shell need no token.

### TC-AUTH-007 — Tenant list, icons and /api/me follow the roles
- **Refs:** AUTH-023, AUTH-024
- **Level:** api · **Type:** functional · **Priority:** high
- **Automation:** automated — `AuthorizationTests.Me_returns_the_effective_roles`

**Steps:** `GET /api/me` as TenantAdmin of `bags` / Operator of `perfume` and as SuperAdmin; check the tenant filter and `GET /api/tenants/bags/icon` as Operator of `perfume`.
**Expected:** `tenants` ordered by id with the effective roles (SuperAdmin: TenantAdmin everywhere); the Operator sees only `perfume`, the `bags` icon is 404.

### TC-AUTH-008 — Cookie endpoints need X-Requested-With
- **Refs:** AUTH-025
- **Level:** api · **Type:** security · **Priority:** high
- **Automation:** automated — `AuthEndpointTests.Refresh_and_logout_need_the_requested_with_header`

**Steps:** `POST /auth/refresh` and `/auth/logout` with a valid refresh cookie, without and with `X-Requested-With: SupportHub`.
**Expected:** 403 without the header; 200 / 204 with it.

### TC-AUTH-009 — Service token for the knowledge-sync cron
- **Refs:** AUTH-026
- **Level:** api · **Type:** security · **Priority:** medium
- **Automation:** automated — `AuthorizationTests.The_service_token_may_only_list_tenants_and_queue_a_knowledge_sync`

**Steps:** With `Auth:ServiceToken` set, list the tenants and queue a knowledge sync in both tenants with it; call every operator and admin endpoint of a tenant (conversations, drafts, knowledge, jobs, simulator, delete conversation, hub negotiate), `/api/auth/sessions`, `/api/me` and a tenant icon; then use a wrong token.
**Expected:** The tenant list and the sync pass authorization; every other call is 403; the wrong token is 401.

### TC-AUTH-010 — SuperAdmins list and revoke sessions
- **Refs:** AUTH-027
- **Level:** api · **Type:** functional · **Priority:** high
- **Automation:** automated — `AuthEndpointTests.A_super_admin_lists_and_revokes_sessions`

**Steps:** Start an Operator session and two TenantAdmin sessions; as SuperAdmin list, revoke the Operator's by id (twice) and the TenantAdmin's by email in another case; as TenantAdmin call the three endpoints.
**Expected:** Listed with user agent; 204 then 404; `revoked: 2`; the revoked access tokens are 401; the TenantAdmin gets 403.

### TC-AUTH-011 — MongoDB session store
- **Refs:** AUTH-004, AUTH-027
- **Level:** integration · **Type:** functional · **Priority:** medium
- **Automation:** automated — `AuthSessionRepositoryTests.Sessions_rotate_and_revoke_with_their_tokens_in_a_shared_database`

**Steps:** In a fresh `Auth:Database`, create indexes, two sessions and tokens; rotate a refresh token twice; revoke one session by id and the other by email.
**Expected:** The second rotation is refused; revocation deletes the tokens; no active sessions remain; `auth_tokens` has a TTL index on `expiresAt`.

### TC-AUTH-012 — Real Google sign-in on localhost
- **Refs:** AUTH-001, AUTH-003, AUTH-004, AUTH-005, AUTH-009
- **Level:** manual · **Type:** smoke · **Priority:** high
- **Automation:** manual

**Steps:** Set `Auth__Google__ClientId` / `Auth__Google__ClientSecret` in `.env`, `docker compose up -d api`, open `http://localhost:5080`, sign in with a configured account, open a tenant, restart the API container, reload; sign out; sign in with an unconfigured account.
**Expected:** Sign-in lands on the tenant list; after the restart the page still works (the session is in MongoDB); sign out shows the sign-in page; the unconfigured account sees the no-access page. The API log has `Sign-in of xx***@…` and `Sign-in denied for …` without full emails or tokens.

### TC-AUTH-013 — Sign-in, no-access and sign-out pages
- **Refs:** AUTH-040, AUTH-041, AUTH-042
- **Level:** e2e · **Type:** functional · **Priority:** high
- **Automation:** automated — `tests/frontend/auth/signIn.test.tsx`

**Steps:** Open `/t/bags/jobs` without a session; open `/login?error=google-not-configured` and `/no-access?email=…` (an old link with an email); sign out from a tenant page.
**Expected:** "Sign in with Google" returns to `/t/bags/jobs`; the error is explained; the no-access page names no account and offers "Try another account"; sign out posts `/auth/logout` with `X-Requested-With` and shows the sign-in page.

### TC-AUTH-014 — Operators do not see TenantAdmin actions
- **Refs:** AUTH-043
- **Level:** e2e · **Type:** functional · **Priority:** medium
- **Automation:** automated — `tests/frontend/auth/roles.test.tsx`

**Steps:** Open Knowledge and Jobs as Operator and as TenantAdmin of `perfume`.
**Expected:** The Operator has Download but no Sync now, Full re-index, Upload, Delete or Retry; the TenantAdmin has them.

### TC-AUTH-015 — Tokens in memory, refresh and retry
- **Refs:** AUTH-044
- **Level:** e2e · **Type:** security · **Priority:** high
- **Automation:** automated — `tests/frontend/auth/tokens.test.tsx`

**Steps:** Load a tenant page whose first call answers 401; make the refresh fail; fire three calls that all get 401; let a 15-minute token approach expiry.
**Expected:** Calls carry `Bearer token-1`, then one refresh and a retry with `token-2`; a failed refresh shows the sign-in page; concurrent 401s share one refresh; the token is refreshed a minute before it expires.

### TC-AUTH-016 — Tenant list after sign-in
- **Refs:** AUTH-045
- **Level:** e2e · **Type:** functional · **Priority:** high
- **Automation:** automated — `tests/frontend/auth/tenantList.test.tsx`

**Steps:** Sign in to `/` as TenantAdmin of `bags` and Operator of `perfume`; click Mira Bags; repeat with a single tenant; sign in to `/t/bags/inbox`.
**Expected:** Both tenants with icon, name and role; the click opens the `bags` inbox; a single tenant is still listed; a tenant return URL opens directly.

### TC-AUTH-017 — Sessions page
- **Refs:** AUTH-046
- **Level:** e2e · **Type:** functional · **Priority:** medium
- **Automation:** automated — `tests/frontend/auth/sessions.test.tsx`

**Steps:** As SuperAdmin open Sessions from the header, revoke one session and all sessions of another user; as TenantAdmin open `/sessions`.
**Expected:** `DELETE /api/auth/sessions/s1` and `POST /api/auth/sessions/revoke-user` with `{ email }` in the body; the TenantAdmin has no link and is sent to the tenant list.

### TC-AUTH-018 — Revoking a user's sessions takes the email from the body
- **Refs:** AUTH-027
- **Level:** api · **Type:** security · **Priority:** medium
- **Automation:** automated — `AuthEndpointTests.Revoking_a_user_takes_the_email_from_the_body_only`

**Steps:** As SuperAdmin, `POST /api/auth/sessions/revoke-user` with `{ "email": " " }`; then `DELETE /api/auth/sessions?email=<operator>`.
**Expected:** 400 for the blank email; the old DELETE route does not revoke anything; the Operator's session still works.

### TC-AUTH-019 — Hub connections close when their session ends
- **Refs:** AUTH-028
- **Level:** api · **Type:** security · **Priority:** high
- **Automation:** automated — `HubSessionTests.An_open_hub_websocket_is_closed_once_its_session_is_revoked`

**Steps:** Open the `perfume` hub WebSocket with an Operator's access token (`?access_token=`) and finish the SignalR handshake; sign the Operator out.
**Expected:** The server closes the WebSocket; the connection is no longer tracked.

### TC-AUTH-020 — Only the revoked session's hub connections close, at once
- **Refs:** AUTH-028
- **Level:** api · **Type:** security · **Priority:** medium
- **Automation:** automated — `HubSessionTests.A_revocation_on_this_instance_closes_the_connection_without_waiting_for_the_periodic_check`

**Steps:** Track hub connections of two sessions; revoke one session (and, separately, all sessions of a user) while the monitor runs.
**Expected:** Only that session's connections are aborted, well before the 30-second periodic check; the other session's stays open (`HubSessionTests.Only_the_connections_of_sessions_that_ended_are_closed`).

### TC-AUTH-021 — Access tokens never reach the logs
- **Refs:** AUTH-009
- **Level:** api · **Type:** security · **Priority:** high
- **Automation:** automated — `AccessTokenLogMaskerTests.The_request_line_of_a_hub_call_loses_its_access_token`

**Steps:** Enrich a `Request starting` log event whose query string is `?id=1&access_token=secret-token-value`; check the app registers the masker.
**Expected:** The rendered line has `access_token=***`; other properties are unchanged; the masker is a registered Serilog enricher.
