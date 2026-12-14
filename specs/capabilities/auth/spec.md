---
title: Sign-in, sessions and roles
prefix: AUTH
status: implemented
version: 4
---

# Sign-in, sessions and roles

## Purpose

The admin UI and API show customers' conversations and let people answer them, so only known staff may use them, and
each only for the shops (tenants) they work for. Staff sign in with their Google account; who may do what is decided by
configuration, per tenant; a SuperAdmin can see and end anyone's session at once. See
[ADR 0015](../../decisions/0015-google-sign-in-and-config-roles.md), which refines the authorization plan of
[ADR 0014](../../decisions/0014-multi-tenancy.md).

## Scope

- In: Google sign-in; server-stored sessions with opaque access and refresh tokens (rotation, reuse detection,
  revocation); users and roles from configuration; per-tenant authorization of every API endpoint and the SignalR hub;
  `GET /api/me`; SuperAdmin session management; a service token for the knowledge-sync cron container; the sign-in,
  no-access, tenant list and Sessions pages and role-aware actions in the admin UI.
- Out (non-goals): users or roles stored in MongoDB or edited in the UI; sign-in through the public tunnel (the tunnel
  serves webhooks only; sign-in is at `http://localhost:5080` or the Vite dev server `http://localhost:5173`); JWTs;
  other identity providers; channel webhook signatures (the channels' own authentication, see the channel specs).

## Requirements

### Sign-in

- **AUTH-001** When `GET /auth/login?returnUrl=…&selectAccount=…` is called, the system shall start a Google OAuth sign-in whose callback is `/signin-google` and, after a successful sign-in, redirect to `returnUrl` if it is a local path (starts with a single `/`, no control characters), otherwise to `/`. With `selectAccount=true`, Google shall show its account chooser.
- **AUTH-002** If `Auth:Google:ClientId` or `Auth:Google:ClientSecret` is not set, the system shall start anyway, log a warning that sign-in is disabled, and `GET /auth/login` shall redirect to `/login?error=google-not-configured`.
- **AUTH-003** When Google sign-in completes, the system shall start a session only if Google reports the email address as verified and the email is a configured user (AUTH-010, case-insensitive): it sets the refresh cookie (AUTH-005) and redirects to the return URL. Otherwise it shall start no session and redirect to `/no-access`, with no email or other personal data in the URL (it would land in browser history and access logs). A failed or cancelled Google sign-in shall redirect to `/login?error=sign-in-failed`.

### Sessions and tokens

- **AUTH-004** The system shall keep each session (one sign-in: email, name, user agent, created, last used, expiry, revocation) and the SHA-256 hashes of its tokens in MongoDB, in the database `Auth:Database` (default `supporthub_auth`, shared by all tenants; collections `auth_sessions` and `auth_tokens`, each with a TTL index on its expiry). Tokens are opaque random values (256 bits) and are never stored in clear. `POST /auth/logout` (with the header of AUTH-025) shall revoke the session of the refresh cookie, clear the cookie and answer 204.
- **AUTH-005** When `POST /auth/refresh` is called with a valid refresh cookie, the system shall answer `AccessTokenDto { accessToken, expiresAt }` (an access token valid `Auth:AccessTokenLifetime`, default 15 minutes) and set a new refresh token (valid `Auth:RefreshTokenLifetime`, default 7 days, which also extends the session) as the cookie `SupportHub.Refresh` (HttpOnly, `Path=/auth`, `SameSite=Strict`, `Secure` when the request is HTTPS); the presented refresh token is used up (rotation). The refresh token is never sent in a body or URL. An unknown, expired or revoked refresh token is 401 and clears the cookie.
- **AUTH-006** When a refresh token is presented again more than 30 seconds after it was rotated, the system shall treat it as stolen: revoke the whole session (every token of it), log a warning and answer 401.
- **AUTH-007** When a refresh token is presented again within 30 seconds of its rotation (several tabs refreshing together), the system shall answer a new access token without rotating again and without setting a cookie.
- **AUTH-008** The system shall authenticate API requests only by `Authorization: Bearer <access token>` (on `/hubs/**` also `?access_token=`, which SignalR's WebSocket transport needs), checked against the store on every request: an unknown, expired or revoked token, or a token of a user no longer in the configuration (whose session is then revoked), is 401.
- **AUTH-009** The system shall log every sign-in, allowed or denied (with the reason), every refresh-token reuse and every revocation with the email masked (`PiiMasker.MaskEmail`, e.g. `jo***@example.com`), and shall never log or trace tokens: the `access_token` query parameter is only accepted on `/hubs/**`, which is not traced, and its value is replaced by `***` in every log property (e.g. ASP.NET Core's request lines) and in the `url.query` of any trace.

### Users and roles

- **AUTH-010** The system shall read users and roles only from the `Auth` section at startup: `SuperAdmins` (a list of emails) and `Users` (a list of `{ Email, Tenants: { <tenantId>: Operator | TenantAdmin } }`). A change takes effect on restart; roles are resolved from it on every request, never stored in a token.
- **AUTH-011** The system shall bind the `Auth` section with the standard configuration binder and refuse to start when a value cannot be converted (a role other than `Operator` / `TenantAdmin`, a duration that is not a `TimeSpan`) or a key is unknown (a typo). It shall also refuse to start, reporting every problem in one error, when an email is blank or has no `@`, an email appears twice (case-insensitive, across both lists), a user names an unknown tenant or has no tenants, or the refresh lifetime is not longer than a positive access lifetime.
- **AUTH-012** Roles shall grant: **SuperAdmin** - everything in every tenant, and session management (AUTH-027); **TenantAdmin** - in its tenants, everything an Operator may do plus knowledge sync, upload and delete, job retry, the simulator and deleting conversations (INB-030); **Operator** - in its tenants, reading the inbox, conversations, messages and drafts, sending messages and templates, marking read, setting status, regenerating, approving and rejecting drafts, attachment images, the knowledge read endpoints (status, search, document list and content), the job list, the system status and the realtime hub.

### Authorization

- **AUTH-020** Every endpoint shall require a signed-in, configured user except the channel webhooks (`/webhooks/**`), `/health`, `/health/ready`, the static UI files with the SPA fallback, and `/auth/login`, `/auth/refresh`, `/auth/logout`, `/signin-google`.
- **AUTH-021** When a request to the API or the hub has no valid access token, the system shall answer 401 problem details with `WWW-Authenticate: Bearer` (never a redirect); when the user is signed in but lacks the role, 403 problem details.
- **AUTH-022** Every tenant endpoint (`/api/t/{tenantId}/…`) and the hub `/hubs/t/{tenantId}/inbox` shall require at least the role listed in AUTH-012 in the tenant of the route; access to another tenant is 403. An unknown tenant stays 404 (TEN-021).
- **AUTH-023** `GET /api/tenants` shall list only the tenants the user may access (every tenant for a SuperAdmin); `GET /api/tenants/{id}/icon` of a tenant the user may not access shall be 404.
- **AUTH-024** `GET /api/me` shall return `MeDto { email, name, isSuperAdmin, tenants: [{ id, role }] }`, the tenants ordered by id with the user's effective role (`TenantAdmin` for a SuperAdmin).
- **AUTH-025** `POST /auth/refresh` and `POST /auth/logout` shall require the header `X-Requested-With: SupportHub` (403 problem details otherwise), on top of the `SameSite=Strict` cookie; API calls need no CSRF protection because browsers never attach a bearer token by themselves.
- **AUTH-026** When `Auth:ServiceToken` is set (a secret, from `.env` / user secrets only), a request with `Authorization: Bearer <that token>` shall be allowed exactly two endpoints, the ones the `knowledge-sync-cron` container calls (KNW-015): `GET /api/tenants` (every tenant) and `POST /api/t/{tenantId}/knowledge/sync` (in every tenant, as TenantAdmin); every other endpoint, the inbox hub included, shall answer it 403.
- **AUTH-027** SuperAdmins shall be able to list the active sessions (`GET /api/auth/sessions` → `SessionDto[] { id, email, name, createdAt, lastUsedAt, expiresAt, userAgent }`, most recently used first), revoke one (`DELETE /api/auth/sessions/{id}` → 204 / 404) and revoke every session of a user (`POST /api/auth/sessions/revoke-user` with the body `RevokeUserSessionsRequest { email }` → `RevokedSessionsDto { revoked }`; a blank email is 400; the email is never put in the URL); revocation takes effect on the next request. Everyone else gets 403.
- **AUTH-028** When a session ends - revoked by a SuperAdmin (one session or all of a user), signed out, revoked for refresh-token reuse (AUTH-006), or revoked because its user left the configuration (AUTH-008) - the system shall close the realtime hub connections opened with it: at once when this instance revoked it, otherwise (another instance, expiry) within 30 seconds. Connections of other sessions stay open (the service token cannot open one, AUTH-026).

### Admin UI

- **AUTH-040** On load, the admin UI shall call `POST /auth/refresh` and then `GET /api/me`; when there is no session, it shall show the sign-in page with a "Sign in with Google" button that opens `/auth/login?returnUrl=<current path>`. `/login?error=…` shall explain the error.
- **AUTH-041** The page `/no-access` shall say, without naming any account, that the Google account used has no access, and offer "Try another account" (`/auth/login?selectAccount=true`).
- **AUTH-042** The UI header shall show the signed-in email and a "Sign out" button that calls `POST /auth/logout` and shows the sign-in page.
- **AUTH-043** The UI shall hide the TenantAdmin-only actions (knowledge Sync now / Full re-index, upload and delete; job Retry; the simulator) from Operators of the tenant; the tenant switcher lists only the tenants from `GET /api/tenants`.
- **AUTH-044** The UI shall keep the access token in memory only and send it as `Authorization: Bearer` on every API call and as SignalR's `accessTokenFactory`; it shall refresh it shortly before it expires, and on a 401 refresh once (one refresh at a time per tab) and retry the call once; when the refresh fails it shall show the sign-in page. Protected images and downloads (tenant icons, attachment images, knowledge files) are fetched with the token. A 403 shall be shown as an error message, without leaving the page.
- **AUTH-045** After sign-in, a return URL that is not a tenant page (e.g. `/`) shall show the tenant list: every tenant from `GET /api/tenants` with its icon, name and the user's role, each opening its inbox; the list is shown even when the user has a single tenant. A return URL of a tenant page the user may access opens that page directly.
- **AUTH-046** A SuperAdmin shall have a Sessions page (`/sessions`, linked from the header) listing the active sessions with buttons to revoke one session or every session of its user.

## Acceptance criteria

- **AUTH-001.a** Given Google is configured, when `GET /auth/login?returnUrl=/t/bags/jobs&selectAccount=true`, then the answer redirects to `accounts.google.com` with `prompt=select_account` and the callback `/signin-google`, and the protected state returns to `/t/bags/jobs`.
- **AUTH-001.b** Given `returnUrl` is `https://evil.example/`, `//evil.example/`, `/\evil.example` or `javascript:…`, then the state returns to `/`.
- **AUTH-002.a** Given no Google client id, when `GET /auth/login` is called, then it redirects to `/login?error=google-not-configured`.
- **AUTH-003.a** Given a verified Google email that is not configured, or a configured email that Google does not report as verified, when the callback completes, then no session is stored, no cookie is set and the browser goes to `/no-access` (no query string).
- **AUTH-003.b** Given a verified configured email (in any case), then a refresh cookie (HttpOnly, `Path=/auth`, `SameSite=Strict`) is set and the browser returns to the return URL.
- **AUTH-004.a** When `POST /auth/logout` is called with the refresh cookie, then it answers 204, clears the cookie, and the session's access and refresh tokens are 401 afterwards.
- **AUTH-005.a** Given a fresh session, when it refreshes, then it gets a new access token expiring in 15 minutes, a different refresh token in the cookie, and the new refresh token works in turn; an unknown, missing or expired refresh token is 401 and clears the cookie.
- **AUTH-006.a** Given a rotated refresh token, when it is presented again 31 seconds later, then the answer is 401 and the session's newest refresh and access tokens are 401 too.
- **AUTH-007.a** Given a refresh token rotated a moment ago, when it is presented again, then the answer is a new access token and no cookie, and the newest refresh token still works.
- **AUTH-008.a** Given an access token, it works for 15 minutes and is 401 after that; an unknown token is 401; a token of an email that is not configured is 401 and its session is revoked.
- **AUTH-009.a** `PiiMasker.MaskEmail("jane.doe@example.com")` is `ja***@example.com`; a value without `@` is `[email]`.
- **AUTH-009.b** Given a log event whose query string property is `?id=1&access_token=secret`, then it is written as `?id=1&access_token=***` and its other properties are unchanged.
- **AUTH-010.a** Given `Users: [{ Email: Op@Example.test, Tenants: { perfume: Operator } }]` and `SuperAdmins: [Boss@Example.test]`, then `op@example.test` is an Operator of `perfume` and of no other tenant, and `boss@example.test` is TenantAdmin of every tenant.
- **AUTH-011.a** Given an email without `@`, a duplicate in another case, an unknown tenant, a user without tenants and a refresh lifetime shorter than the access lifetime, then startup fails with one error naming each problem; a role `Owner`, a duration `soon` or a misspelt key also stop startup.
- **AUTH-012.a** Given TenantAdmin of `bags` and Operator of `perfume`, then the user has every role in `bags`, only Operator in `perfume` and none elsewhere.
- **AUTH-020.a** Given no token, then `/health`, `/health/ready`, `/`, `/login`, `/no-access` and the webhooks are served (not 401/403).
- **AUTH-021.a** Given no token, `GET /api/tenants`, `/api/me`, `/api/t/perfume/conversations` and `/api/auth/sessions` are 401 `application/problem+json` with `WWW-Authenticate: Bearer` and no `Location`; an Operator of `perfume` calling `/api/t/bags/jobs` gets a 403 problem.
- **AUTH-022.a** Given an Operator of `perfume`, then every Operator endpoint and the hub of `perfume` pass authorization, the TenantAdmin endpoints of `perfume` are 403 and every endpoint of `bags` is 403.
- **AUTH-022.b** Given a TenantAdmin of `bags`, then knowledge sync, upload, delete, job retry and the simulator of `bags` pass authorization and are 403 in `perfume`; given a SuperAdmin, every endpoint of both tenants passes.
- **AUTH-023.a** Given an Operator of `perfume` only, then the tenant list holds only `perfume` and the `bags` icon is 404; a SuperAdmin gets both.
- **AUTH-024.a** Given a TenantAdmin of `bags` and Operator of `perfume`, then `/api/me` is `{ email, name, isSuperAdmin: false, tenants: [{bags, TenantAdmin}, {perfume, Operator}] }`; a SuperAdmin gets every tenant as TenantAdmin.
- **AUTH-025.a** `POST /auth/refresh` or `/auth/logout` with a valid cookie but without `X-Requested-With: SupportHub` is 403.
- **AUTH-026.a** Given `Auth:ServiceToken`, a bearer request with it may list the tenants and queue a knowledge sync in every tenant, but is 403 on every other endpoint (e.g. the conversation list, approving a draft, deleting a conversation, `/api/auth/sessions`, `/api/me`, the hub); a wrong token is 401.
- **AUTH-027.a** Given sessions of an Operator and two of a TenantAdmin, a SuperAdmin lists them, revokes the Operator's (204, then 404) and the TenantAdmin's by email in any case (`revoked: 2`); their access tokens are 401 afterwards. A TenantAdmin gets 403 on all three endpoints.
- **AUTH-027.b** A `POST /api/auth/sessions/revoke-user` with a blank email is 400 and revokes nothing; `DELETE /api/auth/sessions?email=…` no longer exists.
- **AUTH-028.a** Given an open hub WebSocket of an Operator, when the Operator signs out, then the server closes the WebSocket and forgets the connection.
- **AUTH-028.b** Given hub connections of two sessions, when one session is revoked, then only that session's connections are closed, without waiting for the periodic check.
- **AUTH-040.a** Given no session (refresh 401), the UI shows "Sign in with Google" linking to `/auth/login?returnUrl=<path>`; `/login?error=google-not-configured` explains it.
- **AUTH-041.a** `/no-access` says the account has no access, shows no email and has a "Try another account" link to `/auth/login?selectAccount=true`.
- **AUTH-042.a** The header shows the email; Sign out posts `/auth/logout` and shows the sign-in page.
- **AUTH-043.a** Given an Operator of `perfume`, the Knowledge page has no Sync now / Upload / Delete and the Jobs page has no Retry; a TenantAdmin sees them.
- **AUTH-044.a** API calls carry `Authorization: Bearer <token>`; a 401 triggers one refresh and one retry with the new token; when the refresh fails, the sign-in page is shown.
- **AUTH-045.a** Given an Operator of `perfume` and TenantAdmin of `bags`, after sign-in to `/`, the page lists both tenants with icon, name and role, and clicking one opens its inbox; with a single tenant the list is still shown.
- **AUTH-046.a** Given a SuperAdmin, the Sessions page lists the sessions and Revoke calls `DELETE /api/auth/sessions/{id}`, "Revoke all of this user" posts `{ email }` to `/api/auth/sessions/revoke-user`; the header link is hidden for others.

## Interfaces

| Method | Route | Access | Result |
| --- | --- | --- | --- |
| GET | `/auth/login?returnUrl&selectAccount` | anonymous | 302 to Google / `/login?error=google-not-configured` |
| GET | `/signin-google` | anonymous (Google callback) | refresh cookie + 302 to `returnUrl` / `/no-access` / `/login?error=sign-in-failed` |
| POST | `/auth/refresh` | refresh cookie + `X-Requested-With: SupportHub` | `AccessTokenDto` + new cookie / 401 / 403 |
| POST | `/auth/logout` | `X-Requested-With: SupportHub` | 204 |
| GET | `/api/me` | `SignedIn` | `MeDto` |
| GET | `/api/auth/sessions` | `SuperAdmin` | `SessionDto[]` |
| DELETE | `/api/auth/sessions/{id}` | `SuperAdmin` | 204 / 404 |
| POST | `/api/auth/sessions/revoke-user` `{ email }` | `SuperAdmin` | `RevokedSessionsDto` / 400 |

Policies (`SupportHub.Auth.AuthPolicies`): `SignedIn` (the fallback policy), `TenantOperator`, `TenantAdmin`, `SuperAdmin`.
New tenant endpoints use `[Authorize(Policy = AuthPolicies.TenantOperator)]` on the controller and
`[Authorize(Policy = AuthPolicies.TenantAdmin)]` on admin actions (e.g. `DELETE conversations/{id}`).

| Endpoint | Policy |
| --- | --- |
| `/health`, `/health/ready`, `/webhooks/**`, `/auth/*`, `/signin-google`, static files, SPA fallback, unknown `/api`, `/hubs`, `/webhooks`, `/auth` routes (404) | anonymous |
| `GET /api/me`, `GET /api/tenants`, `GET /api/tenants/{id}/icon`, `/openapi/v1.json` | `SignedIn` |
| `/api/t/{tenantId}/conversations/**`, `drafts/**`, `messages/**`, `channels/**`, `system/status`, `knowledge/status`, `knowledge/search`, `GET knowledge/documents`, `knowledge/documents/{id}/content`, `GET jobs`, `/hubs/t/{tenantId}/inbox` | `TenantOperator` |
| `POST knowledge/sync`, `POST knowledge/documents`, `DELETE knowledge/documents/{id}`, `POST jobs/{id}/retry`, `POST simulator/messages`, `DELETE conversations/{id}` | `TenantAdmin` |
| `/api/auth/sessions/**` | `SuperAdmin` |

Store (`Auth:Database`, default `supporthub_auth`):

- `auth_sessions` `{ _id: 128-bit hex, email (lower case), name, userAgent, createdAt, lastUsedAt (updated at most once a minute), expiresAt, revokedAt?, revokedReason? }`; indexes: TTL on `expiresAt`, `email`.
- `auth_tokens` `{ _id: SHA-256 hex of the token, sessionId, kind: Access | Refresh, createdAt, expiresAt, rotatedAt? }`; indexes: TTL on `expiresAt`, `sessionId`. Revoking a session deletes its tokens.

Configuration:

```yaml
Auth:
  Google: { ClientId: "", ClientSecret: "" }   # .env: Auth__Google__ClientId / Auth__Google__ClientSecret
  ServiceToken: ""                             # .env: Auth__ServiceToken (knowledge-sync-cron)
  Database: supporthub_auth
  AccessTokenLifetime: "00:15:00"
  RefreshTokenLifetime: "7.00:00:00"
  SuperAdmins: [ admin@example.com ]
  Users:
    - Email: manager@example.com
      Tenants: { bags: TenantAdmin, perfume: TenantAdmin }
```

Several tabs: the refresh cookie is shared by the browser, each tab keeps its own access token in memory and refreshes
on its own (one refresh at a time per tab). Two tabs refreshing within 30 s of each other both succeed (AUTH-007); a
tab that refreshes later uses the newest cookie the browser holds, so only a token kept outside the browser can trip
reuse detection (AUTH-006).

## Traceability

| Req | Code | Tests |
| --- | --- | --- |
| AUTH-001 | `Auth/Controllers/AuthController.cs`, `Auth/Authentication/ReturnUrls.cs` | `AuthEndpointTests.Login_challenges_google_and_returns_to_the_local_path`, `AuthEndpointTests.Login_never_redirects_to_another_site`, `ReturnUrlTests` |
| AUTH-002 | `Auth/Authentication/AuthenticationSetup.cs`, `Auth/Controllers/AuthController.cs` | `AuthEndpointTests.Login_without_google_configuration_explains_it` |
| AUTH-003 | `Auth/Authentication/GoogleSignIn.cs` | `GoogleSignInTests` |
| AUTH-004 | `Auth/Sessions/SessionService.cs`, `DataLayer/Repositories/AuthSessionRepository.cs`, `DataLayer/Entities/AuthSession.cs`, `AuthToken.cs`, `Auth/Authentication/AuthStoreStartup.cs` | `AuthEndpointTests.Logout_revokes_the_session`, `AuthSessionRepositoryTests` |
| AUTH-005..007 | `Auth/Sessions/SessionService.cs`, `Auth/Controllers/AuthController.cs`, `Auth/Authentication/RefreshCookie.cs` | `AuthEndpointTests` |
| AUTH-008 | `Auth/Authentication/BearerTokenHandler.cs`, `Auth/Sessions/SessionService.cs` | `AuthorizationTests.Expired_and_unknown_access_tokens_are_401`, `AuthorizationTests.A_token_of_a_user_removed_from_the_configuration_is_401` |
| AUTH-009 | `Common/Helpers/PiiMasker.cs`, `Auth/Authentication/GoogleSignIn.cs`, `Auth/Sessions/SessionService.cs`, `Api/Observability/AccessTokenLogMasker.cs`, `Api/Observability/ObservabilityExtensions.cs` | `PiiMaskerTests.Emails_are_masked_for_logs`, `AccessTokenLogMaskerTests` |
| AUTH-010, AUTH-011 | `Auth/Configuration/AuthSettings.cs`, `AuthOptions.cs`, `AuthUserOptions.cs`, `AuthOptionsValidator.cs`, `Api/Program.cs` | `AuthSettingsTests`, `AuthorizationTests.Invalid_auth_configuration_stops_startup` |
| AUTH-012, AUTH-022 | `Auth/Authorization/*`, `Auth/Configuration/UserAccess.cs`, `Api/Controllers/*` (`[Authorize]`), `Api/Realtime/InboxHub.cs` | `AuthorizationTests`, `UserAccessTests` |
| AUTH-020, AUTH-021 | `Auth/Authentication/AuthenticationSetup.cs`, `Api/Program.cs`, `Api/Controllers/*` (`[AllowAnonymous]`) | `AuthorizationTests` |
| AUTH-023 | `Api/Controllers/TenantsController.cs` | `AuthorizationTests.Tenant_list_and_icons_show_only_accessible_tenants` |
| AUTH-024 | `Auth/Controllers/MeController.cs`, `Common/Dtos/MeDto.cs`, `TenantAccessDto.cs` | `AuthorizationTests.Me_returns_the_effective_roles` |
| AUTH-025 | `Auth/Controllers/AuthController.cs` | `AuthEndpointTests.Refresh_and_logout_need_the_requested_with_header` |
| AUTH-026 | `Auth/Authentication/BearerTokenHandler.cs`, `Auth/Authorization/AccessHandler.cs`, `Auth/Authorization/AllowServiceTokenAttribute.cs`, `Api/Controllers/TenantsController.cs`, `Api/Controllers/KnowledgeController.cs`, `docker/knowledge-sync-cron/*`, `docker-compose.yml` | `AuthorizationTests.The_service_token_may_only_list_tenants_and_queue_a_knowledge_sync` |
| AUTH-027 | `Api/Controllers/SessionsController.cs`, `Common/Dtos/SessionDto.cs`, `RevokedSessionsDto.cs`, `RevokeUserSessionsRequest.cs` | `AuthEndpointTests.A_super_admin_lists_and_revokes_sessions`, `AuthEndpointTests.Only_super_admins_manage_sessions`, `AuthEndpointTests.Revoking_a_user_takes_the_email_from_the_body_only` |
| AUTH-028 | `Auth/Sessions/SessionRevocationSignal.cs`, `Auth/Sessions/SessionService.cs` (`IsActiveAsync`), `Api/Realtime/InboxHub.cs`, `HubSessionRegistry.cs`, `HubSessionMonitor.cs` | `HubSessionTests` |
| AUTH-040..046 | `src/frontend/src/auth/*`, `api/client.ts`, `components/Layout.tsx`, `features/tenants/*`, `features/sessions/*`, `features/knowledge/KnowledgePage.tsx`, `features/jobs/JobsPage.tsx`, `features/inbox/*`, `realtime/useInboxEvents.ts` | `tests/frontend/auth/*.test.tsx` |

## Open questions

- None. Sign-in through the tunnel and users stored in MongoDB were ruled out by the product owner.
