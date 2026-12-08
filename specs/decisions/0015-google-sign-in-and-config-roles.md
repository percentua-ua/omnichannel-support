# 0015 - Google sign-in, server-stored bearer sessions, users and roles in configuration

- Status: accepted
- Date: 2026-12

## Context

The admin UI and API were open to anyone who could reach them. ADR 0014 planned Google sign-in with three roles
(superadmin, tenant-admin, tenant-operator) and suggested user records in `supporthub_system`. The team is a handful of
people, users change rarely, and nobody wants a users screen to maintain, but a SuperAdmin must be able to cut off a
session at once (a lost laptop, someone leaving). The UI is served by the API on the same origin; the public tunnel
exists only for channel webhooks. The `knowledge-sync-cron` container calls the API without a browser.

## Decision

- **Google OAuth for identity only.** `/auth/login` challenges Google (`Microsoft.AspNetCore.Authentication.Google`,
  callback `/signin-google`); the Google ticket is dropped after the callback. Sign-in happens on `localhost` only,
  never through the tunnel. Without a Google client the app still starts and login explains it (NFR-005).
- **Our own sessions in MongoDB, opaque tokens, not JWTs.** The callback starts a session in a shared database
  (`Auth:Database`, default `supporthub_auth`) and issues a refresh token (7 days, sliding) as an HttpOnly,
  `SameSite=Strict`, `Path=/auth` cookie. `/auth/refresh` rotates it and returns a 15-minute access token in the body,
  which the SPA keeps in memory and sends as `Authorization: Bearer`. Only SHA-256 hashes are stored; every request
  checks its access token against the store (no cache), so revocation and config removals act immediately. A rotated
  refresh token presented again after a 30 s grace revokes the whole session (reuse detection); within the grace it
  yields an access token only, so tabs refreshing together do not log each other out. Cost: one or two indexed point
  reads per API request - fine for a handful of operators.
- **Users and roles in configuration** (`Auth:SuperAdmins`, `Auth:Users`), validated at startup like the tenants; a
  change needs a restart. This supersedes the "user records in `supporthub_system`" note of ADR 0014. Roles are looked
  up on every request, never put in a token.
- **Policies, not role claims.** A `SignedIn` fallback policy covers every endpoint not marked `[AllowAnonymous]`;
  `TenantOperator` / `TenantAdmin` read the route's `{tenantId}`; `SuperAdmin` guards session management. Authorization
  runs after tenant resolution, as ADR 0014 laid out, so an unknown tenant stays a 404.
- **CSRF**: API calls carry a bearer header the browser never adds by itself, so they need no CSRF token. The two cookie
  endpoints (`/auth/refresh`, `/auth/logout`) rely on `SameSite=Strict` plus a required `X-Requested-With: SupportHub`
  header. No data-protection key persistence is needed: data protection only guards the short-lived Google state and
  correlation cookie, so a restart can at worst fail a sign-in in progress.
- **SignalR** takes the access token as `?access_token=` (WebSockets cannot send headers), accepted on `/hubs/**` only;
  that path is neither traced nor request-logged.
- **Service token** for the cron container: `Authorization: Bearer <Auth:ServiceToken>` may call only what the cron
  needs: `GET /api/tenants` and `POST /api/t/{tenantId}/knowledge/sync` in every tenant (endpoints marked
  `[AllowServiceToken]`); everything else answers 403. It is a secret in `.env` only.

## Consequences

- Easier: immediate revocation; no user storage or screens; access is reviewed in one YAML block; tests use the real
  handler with an in-memory store and a fake clock.
- Harder: MongoDB is on the path of every authenticated request; adding a person needs a config change and restart;
  staff emails live in `appsettings.yaml` (not secrets, but personal data of staff - keep the list short).
- Watch: every new endpoint must carry a policy (the fallback makes forgetting it fail closed as `SignedIn`); `<img>`
  and download links cannot send a bearer header, so protected files are fetched by the UI with the token.
