# 0014 - Tenants: one app with an ambient tenant context, a database per tenant, tenant in the URL path

- Status: accepted
- Date: 2026-12

## Context

SupportHub served one shop. A second shop (bags) needs its own customers, channels (a new Telegram bot),
knowledge (Confluence) and admin pages, on the same deployment and the same MongoDB server. Mixing two shops' data is
the worst failure this change can cause: a draft citing the other shop's policy, or a reply sent from the other shop's
bot. A design with one DI service provider per tenant was rejected as too big and hard to maintain: "it should be a
single app which serves multiple tenants". There is no login yet; Google sign-in with roles is planned:
**superadmin** (all tenants), **tenant-admin** (the tenants allowed to them, admin functions) and **tenant-operator**
(answers messages, runs syncs). NFR-001 (MongoDB only) still holds.

## Decision

1. **One app, one DI container.** Services stay singletons. The current tenant is ambient: `ITenantContext`, a
   singleton accessor backed by `AsyncLocal` (like `IHttpContextAccessor`), set with
   `using var _ = tenantContext.Enter(tenant);`. Reading `Current` with no tenant set **throws**; there is no default
   tenant and no fallback (TEN-022).
2. **Where the tenant is entered:** HTTP - a middleware for routes with a `{tenantId}` value (404 for unknown ids);
   shared Meta webhooks - per routed entry (CHN-029); background - each worker (job, draft, startup sync, change
   stream, webhook registrars) loops over the configured tenants itself and does each tenant's work inside `Enter`
   (jobs and drafts: one loop per tenant, so a long job of one tenant never holds up another).
3. **Tenants are defined in configuration** (`Tenants:<id>` with `Name`, `Description`, `IconFile`, `Mongo:Database`,
   `Assistant:PromptsFile`, channel and knowledge sections), bound and validated at startup. Secrets come from the
   environment (`Tenants__bags__Telegram__BotToken`) or user secrets. Adding a tenant is a config change plus a
   restart. Every tenant sets all of its own settings (Anthropic, embeddings, Meta, channels, knowledge, inbox, images,
   prompts); nothing is merged with top-level keys. Only the infrastructure is global: Mongo connection, `Simulator`,
   tracing, logging, `AllowedHosts` (TEN-007, TEN-009).
4. **Per-tenant settings are read at call time** from the current tenant (named options per tenant id behind
   `IOptions<T>`); HTTP clients send credentials per request instead of default headers; Telegram, whose client takes
   the token at construction, keeps one client per tenant.
5. **One MongoDB database per tenant** (`supporthub_perfume`, `supporthub_bags`) instead of a `tenantId` field on
   every document: no query can forget the filter, Atlas search/vector indexes and TTLs stay per database, a tenant is
   backed up or dropped as a whole. `MongoContext` resolves collections from
   `client.GetDatabase(tenantContext.Current.Database)` on each access. One shared database, `supporthub_system`,
   holds only the tenant catalog (name, description, SVG icon), seeded from configuration once and then edited in
   MongoDB; configuration alone decides which tenants are served.
6. **The tenant is part of the URL path**: UI `/t/{tenantId}/…`, API `/api/t/{tenantId}/…`, hub
   `/hubs/t/{tenantId}/inbox`, webhooks `/webhooks/{tenantId}/{telegram|viber}`; `GET /api/tenants` lists tenants. No
   header, subdomain, cookie or default tenant. Exception: Meta delivers WhatsApp and Instagram to one callback URL per
   app, so they arrive at shared `/webhooks/meta/{whatsapp|instagram}` and each entry is routed to the tenant owning the
   recipient `Instagram:AccountId` / `WhatsApp:PhoneNumberId`; the signature must be valid for each routed tenant's
   `Meta:AppSecret` (a delivery signed for no tenant is rejected before it is parsed); unknown recipients are logged and ignored.
7. **Authorization will be added without moving endpoints.** The pipeline is: routing → tenant resolution →
   authentication → authorization → endpoint. When Google sign-in arrives:
   - a `TenantAccess` policy on the tenant controllers and the hub checks that the user is superadmin or has the
     tenant in their allowed tenants (user records can live in `supporthub_system`);
   - endpoints declare the role they need (tenant-operator by default, tenant-admin for admin functions) as metadata;
   - `GET /api/tenants` returns only the tenants the user may see; editing the catalog becomes a superadmin function;
   - webhooks and `/health` stay anonymous; webhooks remain authenticated by channel signatures.

Details: [tenancy design](../capabilities/tenancy/design.md).

## Consequences

- Easier: one container and small diffs to existing classes; isolation is enforced in one place (`MongoContext` plus
  the throwing accessor); adding a tenant needs no code; display names and icons change without a deploy.
- Harder: tenant-scoped options must be read per call, never cached at construction; in-memory caches must be keyed
  by tenant; work started outside a tenant (`Task.Run`, timers) must enter one - the throwing accessor turns such
  mistakes into errors, not leaks. Cross-tenant reporting needs to query several databases.
- Each tenant costs a job loop, a draft loop and a change stream; fine for a handful, revisit beyond ~20.
- Breaking: all API, hub, webhook and UI routes move under the tenant prefix; channel webhooks (Telegram, Viber, Meta)
  must be re-pointed; config keys move under `Tenants:<id>`. The knowledge-sync cron container (ADR 0013) syncs every
  tenant listed by `GET /api/tenants`.
- Watch: a Telegram or Viber token, Instagram account or WhatsApp number can belong to only one tenant (TEN-006).
  The shared Meta endpoints are the one place where a payload holds several tenants' data; the router must split it
  before anything is stored. Catalog icons are user-editable SVG: they are served with a restrictive CSP and shown only
  through `<img>` (TEN-028, TEN-065).
