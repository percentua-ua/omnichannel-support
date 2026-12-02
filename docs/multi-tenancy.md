# SupportHub: multi-tenant architecture

Dec 2, 2026 · **Status: implemented** (ADR 0014). See [architecture.md](architecture.md) for the rest of the system.

This note explains how one SupportHub deployment serves several shops ("tenants"). The binding sources are [ADR 0014](../specs/decisions/0014-multi-tenancy.md), the [tenancy spec](../specs/capabilities/tenancy/spec.md) (TEN-*), the [tenant catalog spec](../specs/capabilities/tenancy/catalog.md) and the [design](../specs/capabilities/tenancy/design.md). If this note and the specs disagree, the specs win.

## Why and what

A second shop (bags) needs its own customers, channels, knowledge and admin pages on the same deployment and the same MongoDB server. The worst failure this change can cause is mixing two shops' data: a draft citing the other shop's policy, or a reply sent from the other shop's bot. Every choice below is made to make that impossible rather than unlikely.

| Tenant | Name | Database | Channels | Knowledge |
| --- | --- | --- | --- | --- |
| `perfume` | Aroma Lane | `supporthub_perfume` | Instagram | Markdown folder `samples/perfume-shop/knowledge` |
| `bags` | Mira Bags | `supporthub_bags` | Telegram | Confluence space `BAGS` |

Each tenant also has its own assistant shop rules: the `shop_rules` key of its prompts file (`samples/<shop>/prompts.yaml`).

## The design in one picture

One app, one DI container, singleton services. The **current tenant is ambient**: an `AsyncLocal` accessor, `ITenantContext`, like `IHttpContextAccessor`. Everything that differs per tenant (database, settings, channel credentials, knowledge source, prompts) is read from it **at call time**.

```mermaid
flowchart LR
  subgraph In["Where the tenant is entered"]
    H["HTTP /api/t/{tenantId}/…<br/>/hubs/t/{tenantId}/inbox<br/>/webhooks/{tenantId}/telegram|viber"]
    M["Shared Meta webhooks<br/>/webhooks/meta/instagram|whatsapp"]
    B["Background workers<br/>loop over the tenants"]
  end
  H -->|tenant middleware<br/>unknown id → 404| C
  M -->|MetaWebhookRouter<br/>split by recipient id| C
  B -->|Enter tenant| C
  C["ITenantContext.Current<br/>(throws if unset)"]
  C --> DB["MongoContext<br/>GetDatabase(Current.Database)"]
  C --> OPT["TenantOptions&lt;T&gt;<br/>named options per tenant"]
  C --> TG["Telegram client<br/>one per tenant"]
  C --> PR["PromptCatalog<br/>tenant prompt overrides"]
  DB --> P[(supporthub_perfume)]
  DB --> G[(supporthub_bags)]
  CAT[(supporthub_system<br/>tenant catalog only)]
```

**No default tenant.** Reading `ITenantContext.Current` when no tenant was entered throws. Forgetting to enter a tenant (in a new endpoint, a `Task.Run`, a timer) fails loudly instead of silently using some tenant's data. A non-throwing `TryGetCurrent` exists only for logs and traces.

## How the tenant is chosen

The tenant comes **only from the URL path**: no header, cookie, query string, subdomain or default (TEN-022).

| Surface | Before | With tenants |
| --- | --- | --- |
| UI | `/inbox`, `/knowledge`, `/jobs` | `/t/{tenantId}/inbox`, …; `/` becomes a tenant picker |
| API | `/api/…` | `/api/t/{tenantId}/…`; plus `GET /api/tenants` and `GET /api/tenants/{id}/icon` |
| Real-time hub | `/hubs/inbox` | `/hubs/t/{tenantId}/inbox` |
| Telegram, Viber webhooks | `/webhooks/telegram`, `/webhooks/viber` | `/webhooks/{tenantId}/telegram`, `/webhooks/{tenantId}/viber` |
| WhatsApp, Instagram webhooks | `/webhooks/whatsapp`, `/webhooks/instagram` | Shared `/webhooks/meta/whatsapp`, `/webhooks/meta/instagram` |
| Not tenant-scoped | | `/health`, `/openapi/*`, static UI files |

One middleware after routing (`Api/TenantResolution.cs`) looks up `{tenantId}` for controllers and the SignalR hub alike: an unknown id gets a 404 problem before the action runs or the body is read; a known id is entered for the rest of the request, including the SignalR connection.

**WhatsApp and Instagram deliveries arrive at shared endpoints**, because a Meta app has one callback URL. Every tenant still has its own Meta settings. The handshake accepts the verify token of any tenant with the channel. A delivery whose `X-Hub-Signature-256` is valid for no tenant with the channel gets 401 before it is even parsed. It is then split by recipient (`MetaWebhookRouter`: Instagram account id, WhatsApp phone number id) and accepted only if its signature is valid for the app secret of **every** tenant it is routed to, otherwise the whole request gets 401 and nothing is stored. Then each part is processed inside its tenant. Unknown recipients are skipped, with one warning per delivery (their count and the first id, masked). `meta` is a reserved tenant id.

## Data isolation

**One MongoDB database per tenant**, not a `tenantId` field on every document:

- No query can forget a filter; repositories don't change.
- Search and vector indexes, TTLs, locks, jobs and caches stay per tenant.
- A tenant can be backed up, restored or dropped as a whole.

`MongoContext` stays a singleton with one client; its `Database` property is `client.GetDatabase(Current.Database)` on each access. At startup, indexes (including search indexes) are created in every tenant database before any worker runs. A shared `supporthub_system` database holds only the **tenant catalog**: display name, description and SVG icon. It is seeded from configuration once and then edited in MongoDB, so names and icons change without a deploy. Which tenants exist is decided by configuration alone. Using another tenant's conversation, draft or document id under a tenant's routes gets 404 (TEN-031).

## Configuration

Tenants are defined in configuration and validated at startup; adding a tenant is a config change plus a restart.

```jsonc
{
  "Tenants": {
    "perfume": {
      "Name": "Aroma Lane",
      "Description": "Online perfume shop",
      "IconFile": "samples/perfume-shop/icon.svg",
      "Mongo": { "Database": "supporthub_perfume" },
      "Assistant": { "PromptsFile": "samples/perfume-shop/prompts.yaml" },
      "Anthropic": { "Model": "claude-sonnet-5-5", "…": "…" },
      "MarkdownKnowledge": { "Path": "samples/perfume-shop/knowledge" },
      "Instagram": { "AccountId": "…" }
    },
    "bags": {
      "Name": "Mira Bags",
      "Mongo": { "Database": "supporthub_bags" },
      "Assistant": { "PromptsFile": "samples/bags-shop/prompts.yaml" },
      "Confluence": { "BaseUrl": "https://api.atlassian.com/ex/confluence/<cloudId>/", "SpaceKeys": [ "BAGS" ] },
      "Telegram": { "WebhookUrl": "https://…/webhooks/bags/telegram" }
    }
  }
}
```

Abridged; secrets come from the environment (`Tenants__bags__Telegram__BotToken`) or user secrets.

- **Every tenant sets its own data.** Name, description, icon, database, `Anthropic`, `Voyage`, `Embeddings`, `Ollama`, `Meta`, the channels, the knowledge source, `Inbox`, `Images` and `Assistant:PromptsFile` all live under `Tenants:<id>`. Common non-secret values (models, prices) are simply repeated per tenant. There is no merging with top-level keys (TEN-009).
- **Global** are only the app's infrastructure: `Serilog`, `Tracing`, `Mongo:ConnectionString`, `Simulator`, `AllowedHosts`.
- **Fail fast.** Startup refuses invalid ids, duplicate names or databases, an Instagram account or WhatsApp number used by two tenants (the shared Meta webhooks are routed by them), an invalid icon, an invalid prompts file, or an incomplete channel section, and names the tenant and key without secret values.

Inside the code, each section is bound as named options per tenant (`TenantOptions.AddTenantOptions<T>`, with ordinary options validators); `IOptions<T>.Value` returns the current tenant's values. Consumers must read `.Value` per call, never cache it in a constructor. HTTP clients send credentials per request instead of in default headers; Telegram, whose client takes the token at construction, keeps one client per tenant.

## Background work and real-time

`TenantStartup`, the first hosted service, seeds the catalog and creates every tenant's indexes. Each background worker stays a plain `BackgroundService` / `IHostedService` and loops over the tenants itself, entering each one: `JobWorker` and `DraftWorker` run one loop per tenant, `InboxChangeNotifier` watches one change stream per tenant, and `KnowledgeStartupSync` and the Telegram/Viber webhook registrars do their work per tenant.

- The job and draft loops run side by side, one per tenant, so a long job of one tenant (a 30-minute knowledge sync, a slow draft) never delays another tenant's jobs (TEN-050). A failure is logged with its tenant and doesn't stop the others.
- Knowledge sync touches only the tenant's own sources and chunks. The daily cron container lists tenants via `GET /api/tenants` and calls `/api/t/<id>/knowledge/sync` for each, carrying on after a failure.
- The hub sends `inboxChanged` only to clients of the tenant whose database changed.
- Every log entry carries `TenantId` and every span `supporthub.tenant`.
- Drafts use the tenant's knowledge and prompts: `PromptCatalog` reads the defaults (`Core/Ai/prompts.yaml`) and each tenant's optional `Assistant:PromptsFile` once at startup; a tenant file overrides keys one by one, and its `shop_rules` becomes the `Shop rules:` block after the shared system prompt. Prompt caching keeps one cached prefix per tenant.

Cost: about one idle poll per second per tenant for jobs and for drafts, plus one change stream per tenant. That's fine for a handful of tenants; revisit beyond about 20.

## Sign-in later, without moving endpoints

There is no login yet. The pipeline is routing → tenant resolution → authentication → authorization → controller action, so Google sign-in can be added later without changing routes:

- **superadmin:** all tenants, edits the catalog.
- **tenant-admin:** admin functions in the tenants allowed to them.
- **tenant-operator:** answers messages and runs syncs (the default for endpoints).

A `TenantAccess` policy on the tenant controllers and the hub will check the user may see the tenant; `GET /api/tenants` will list only those. Webhooks and `/health` stay anonymous; webhooks remain authenticated by channel signatures.

## Rollout and breaking changes

- **Routes.** All API, hub, webhook and UI routes move under the tenant prefix; bookmarks and scripts calling `/api/…` must change.
- **Webhooks.** Telegram, Viber and Meta webhooks must be re-pointed, and `start-local.ps1` updated.
- **Configuration.** Every tenant setting moves under `Tenants:<id>` (secrets too: `.env` keys become `Tenants__<id>__…`); old global keys are no longer read.
- **Data.** Both tenant databases start empty; there is no migration of the current single-shop data.
- **Cron.** `knowledge-sync-cron` changes from one URL (`KNOWLEDGE_SYNC_URL`) to an API base (`KNOWLEDGE_SYNC_API`) and loops over tenants.
- **Prompts.** The LLM prompts move from C# constants to `Core/Ai/prompts.yaml`; the perfume shop's medical and counterfeit rules move into `samples/perfume-shop/prompts.yaml` (`shop_rules`).

## Risks and rules for new code

- **Never cache tenant-scoped values** (options, clients, collections) in constructors or static fields; key every in-memory cache by tenant.
- **Enter a tenant for any work started outside a request** (`Task.Run`, timers). The throwing accessor turns a miss into an error, not a leak.
- **An Instagram account or WhatsApp number belongs to one tenant only** (TEN-006); the shared Meta webhooks are routed by them.
- **Catalog icons are editable SVG.** They are served with a restrictive CSP and `nosniff` and shown only through `<img>`, so script inside them can't run.
- **Cross-tenant reporting** has to query several databases.

## Not in scope yet

Authentication and roles, adding tenants at runtime, and an evaluation set for `bags`.
