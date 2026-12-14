# Sign-in and roles (Google OAuth)

Back to the [README](../README.md). Design summary: [architecture.md](architecture.md#sign-in-and-roles).

Staff sign in with Google; the API then issues its **own** short-lived bearer tokens and keeps them server-side, so a
SuperAdmin can cut anyone off at once. Code: `src/backend/SupportHub.Auth`; behaviour:
[auth spec](../specs/capabilities/auth/spec.md); one-time Google setup: [step 2](getting-started.md#2-set-secrets-once).

**Roles** (from configuration only, read on every request):

| Role | Scope | Can |
| --- | --- | --- |
| `SuperAdmin` | all tenants | everything, plus the *Sessions* page (list and revoke sessions) |
| `TenantAdmin` | listed tenants | everything an Operator can, plus knowledge sync / upload / delete, job retry, simulator, delete chat |
| `Operator` | listed tenants | inbox, conversations, approve / reject / edit drafts, send replies and templates, read knowledge, jobs list |

```yaml
# src/backend/SupportHub.Api/appsettings.yaml
Auth:
  Google: { ClientId: "", ClientSecret: "" }     # secrets: Auth__Google__* in .env / user-secrets, never here
  ServiceToken: ""                               # secret: Auth__ServiceToken (knowledge-sync-cron)
  Database: supporthub_auth
  AccessTokenLifetime: "00:15:00"
  RefreshTokenLifetime: "7.00:00:00"
  SuperAdmins: [ admin@example.com ]
  Users:
    - Email: lead@example.com
      Tenants: { bags: TenantAdmin, perfume: TenantAdmin }
    - Email: agent@example.com
      Tenants: { perfume: Operator }
```

Emails match case-insensitively; an unknown tenant or role, a duplicate email or a user without tenants stops the API
at startup. Adding, removing or changing a user is a config edit plus restart (`docker compose up -d api`); a removed
user loses access on their next request, even with a valid token. Every account also has to be a *test user* on the
Google consent screen while the app is in *Testing*.

**Sign-in flow**

1. The UI has no access token → `GET /auth/login?returnUrl=/…` (local paths only) → Google sign-in.
2. Google returns to `/signin-google`. The API checks the email is verified and configured: unknown → `/no-access`
   (no session); known → a new session, the refresh token in a cookie, redirect to `returnUrl` (default: the list of
   tenants the user can open).
3. The UI calls `POST /auth/refresh` and gets `{ accessToken, expiresAt }`; it keeps the access token in memory only and
   sends it as `Authorization: Bearer …` (SignalR: `?access_token=…`, masked in logs and traces).
4. A minute before expiry, or after a 401, the UI refreshes again (one refresh at a time per tab). If that fails, it
   shows the sign-in page.

**Tokens and where they live**

| | Lifetime | Browser | Server (MongoDB `supporthub_auth`) |
| --- | --- | --- | --- |
| Access token | 15 min | JavaScript memory only | `auth_tokens`: SHA-256 hash, session id, expiry (TTL index) |
| Refresh token | 7 days, renewed on each refresh | cookie `SupportHub.Refresh`: HttpOnly, `SameSite=Strict`, `Path=/auth` | `auth_tokens`: SHA-256 hash, rotated-at |
| Session | until the refresh token expires | — | `auth_sessions`: email, name, user agent, created / last used / expires, revoked at + reason (TTL index) |

- Tokens are random and stored only as hashes; every API call hashes the bearer token and looks it up, so a revoked
  token stops working at once (no cache).
- Each refresh **rotates** the refresh token. Presenting an old one within 30 s (two tabs refreshing together) only
  returns an access token; later it counts as theft and revokes the whole session.
- `/auth/refresh` and `/auth/logout` require the header `X-Requested-With: SupportHub` (with `SameSite=Strict`, this
  blocks cross-site calls). API calls use the bearer header, so they need no CSRF token.

**Revoking access**

| How | Endpoint |
| --- | --- |
| Sign out (own session) | `POST /auth/logout` |
| SuperAdmin: one session | `DELETE /api/auth/sessions/{id}` (*Sessions* page) |
| SuperAdmin: every session of a user | `POST /api/auth/sessions/revoke-user` `{ "email": "…" }` |
| Automatic | refresh-token reuse; user removed from configuration |

Revoking marks the session `revokedAt` and deletes its tokens; open SignalR connections of that session are closed
within seconds (checked again every 30 s). To keep someone out for good, also remove them from `Auth`.

**Service token.** `Auth:ServiceToken` (a long random value, `Auth__ServiceToken` in `.env`) lets the `knowledge-sync-cron`
container run the daily sync. It may call exactly two endpoints, `GET /api/tenants` and
`POST /api/t/{tenantId}/knowledge/sync` (in every tenant); every other endpoint answers 403 to it. Empty = disabled.

**Troubleshooting**

| Symptom | Cause / fix |
| --- | --- |
| Google: `redirect_uri_mismatch` | You opened the UI through the tunnel or another port. Sign in at `http://localhost:5080` (or `:5173`), or add that exact `…/signin-google` URI to the OAuth client. |
| Google: `access_denied` / "app has not completed verification" | The account isn't a test user on the consent screen. |
| *No access* page after Google | The email isn't in `Auth:SuperAdmins` / `Auth:Users` (or the API wasn't restarted after the change). |
| Sign-in page says Google sign-in is not configured | `Auth__Google__ClientId` / `ClientSecret` missing; after editing `.env` run `docker compose up -d api`. |
| Sign-in fails when the API restarted while you were on Google's page | Expected: the short-lived Google state cookie is tied to the API's data-protection keys; just sign in again. Existing sessions survive restarts. |
| Nightly knowledge sync gets 401 | `Auth__ServiceToken` not set (or different) for the API and `knowledge-sync-cron`. |
