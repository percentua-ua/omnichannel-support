---
title: Tenants
prefix: TEN
status: implemented
version: 8
---

# Tenants

## Purpose

One SupportHub app serves several shops ("tenants"), each with its own database, channels, knowledge source and admin
pages, so a second shop (`bags`) can be supported next to the perfume shop without a second deployment and without any
risk of one shop's customers, drafts or knowledge showing up in the other. See [ADR 0014](../../decisions/0014-multi-tenancy.md).
The tenant catalog (display name, description, icon) and the tenant list API are in [catalog.md](catalog.md).

## Scope

- In: tenant configuration and its validation, tenant resolution from the URL, per-tenant data isolation, per-tenant
  channels, webhooks, jobs, drafts, knowledge sync and realtime events, the tenant catalog and list API, tenant-aware UI routing.
- Initial tenants: `perfume` ("Aroma Lane", database `supporthub_perfume`, Markdown knowledge from
  `samples/perfume-shop/knowledge`, Instagram only) and `bags` ("Mira Bags", database `supporthub_bags`, Confluence
  space `BAGS`, Telegram only). Both databases start empty. Each tenant has all of its own settings and its own
  assistant shop rules ([AST-040](../assistant-rules/spec.md)). WhatsApp and Instagram webhooks are shared URLs routed
  by recipient ([CHN-024, CHN-029](../channels/meta.md)).
- Out: authentication and roles (Google sign-in, per-tenant roles: [auth/spec.md](../auth/spec.md), ADR 0015),
  adding tenants at runtime, an eval set for `bags` (follow-up).

## Requirements

### Configuration

- **TEN-001** The system shall read its tenants at startup from the `Tenants` section, one child section per tenant keyed by tenant id, each with a display `Name` and a database `Mongo:Database`; the tenant list changes only on restart.
- **TEN-002** If a tenant id is not 2-32 characters of lowercase `a-z`, `0-9` and `-` starting with a letter, or is the reserved id `meta`, the system shall refuse to start.
- **TEN-003** If no tenant is configured, the system shall refuse to start.
- **TEN-004** If a tenant's `Name` is missing or blank, or two tenants have the same `Name` (case-insensitive), the system shall refuse to start.
- **TEN-005** If a tenant's `Mongo:Database` is missing, is `admin`, `local`, `config` or `supporthub_system`, is longer than 63 characters or contains any of `/\. "$*<>:|?`, or two tenants use the same database name (case-insensitive), the system shall refuse to start.
- **TEN-006** If two tenants have the same `WhatsApp:PhoneNumberId` or `Instagram:AccountId` (the shared Meta webhooks are routed by them), the system shall refuse to start, naming both tenants and the key but not the value.
- **TEN-007** *Removed* (v5): every tenant sets all of its own settings (TEN-009), so there are no tenant-only keys to look for outside `Tenants`; top-level copies of tenant settings are simply not read.
- **TEN-008** When configuration validation fails, the system shall report every problem found in one startup error, without secret values.
- **TEN-009** Each tenant shall read all of its settings only from `Tenants:<id>:` (`Anthropic`, `Voyage`, `Embeddings`, `Ollama`, `Meta`, the channels, the knowledge sources, `Inbox`, `Images`, `Assistant`), with no fallback to top-level keys; only `Serilog`, `Tracing`, `Mongo:ConnectionString`, `Simulator` and `AllowedHosts` are global. If a configured channel or provider section of a tenant is incomplete (for example WhatsApp with only some of `AccessToken`, `PhoneNumberId` and `BusinessAccountId`, or Instagram or WhatsApp configured without `Meta:AppSecret` and `Meta:VerifyToken`; Telegram needs only `BotToken`, its webhook secret is derived from it, CHN-015), the system shall refuse to start, naming the tenant and the section but not the values.
- **TEN-010** If a tenant's optional `Assistant:PromptsFile` is set and the file (absolute, or relative to the content root) doesn't exist, is larger than 32 KB, isn't a YAML map of strings, has a key that isn't a default prompt key or an empty value, the system shall refuse to start, naming the path and the problem ([AST-040](../assistant-rules/spec.md)).
- **TEN-014** The system shall read its settings files from `appsettings.yaml` and then `appsettings.{Environment}.yaml` in the content root, each optional and each overriding the one before; user secrets, environment variables and command-line arguments shall override both. `appsettings*.json` files shall not be read. If a settings file is not valid YAML, its root is not a map, or it sets the same key twice (keys are case-insensitive), the system shall refuse to start, naming the file.

### Resolution

- **TEN-020** Every endpoint except `/health`, `/health/ready`, `GET /api/tenants`, `GET /api/tenants/{id}/icon`, `/openapi/*` and the UI's static files shall be tenant-scoped, with the tenant id in the path: `/api/t/{tenantId}/…`, `/hubs/t/{tenantId}/inbox`, `/webhooks/{tenantId}/{telegram|viber}`. The shared Meta webhooks `/webhooks/meta/{instagram|whatsapp}` are not tenant-scoped; they route each entry to its tenant (CHN-029).
- **TEN-021** If `{tenantId}` is not a configured tenant id (exact, case-sensitive match), the system shall answer 404 with problem details before running the endpoint or reading the body.
- **TEN-022** The tenant shall be taken only from the path (or, for the shared Meta webhooks, from the routed recipient id); no header, query string, cookie or default tenant shall select it, and work that runs without a resolved tenant shall fail instead of using any tenant's data.

### Isolation

- **TEN-030** The system shall keep each tenant's data (every collection, including jobs, locks, knowledge and caches) in that tenant's own database; work done for one tenant shall read and write only that tenant's database.
- **TEN-031** If the id of another tenant's conversation, draft or knowledge document is used under a tenant's routes, the system shall answer 404 (jobs: JOB-007).
- **TEN-032** At startup the system shall create the collections' indexes, including the search and vector indexes, in every tenant database.
- **TEN-033** The system shall not create, read or drop any database other than the configured tenant databases and the shared catalog database `supporthub_system` ([TEN-024](catalog.md)).

### Channels

- **TEN-040** Each tenant's channels shall be enabled and configured only from that tenant's settings ([CHN-003](../channels/spec.md)).
- **TEN-041** When a Telegram or Viber webhook arrives at `/webhooks/{tenantId}/{channel}`, the system shall verify it with that tenant's secrets and store the message in that tenant's database; a delivery signed with another tenant's secret gets 401 and nothing is stored.
- **TEN-042** The system shall send a reply with the channel credentials of the tenant that owns the conversation.
- **TEN-043** When registering a Telegram or Viber webhook at startup, if the tenant's `WebhookUrl` path does not end with `/webhooks/{tenantId}/telegram` (or `/viber`), the system shall log an error naming the tenant and not register it; other tenants are unaffected.

### Background work and realtime

- **TEN-050** Each tenant's jobs shall be queued in and claimed from that tenant's database and run with that tenant's settings; the job and draft workers shall run one loop per tenant, so one tenant's backlog, long-running or failing jobs never delay another tenant's jobs.
- **TEN-051** Drafts shall be generated per tenant, from that tenant's knowledge only and with that tenant's prompts and assistant shop rules (AST-040).
- **TEN-052** Knowledge sync shall run per tenant (at startup, after uploads and deletes, on demand) and touch only that tenant's sources and chunks; the daily sync shall trigger every configured tenant (KNW-015).
- **TEN-053** The hub `/hubs/t/{tenantId}/inbox` shall emit `inboxChanged` (API-010) only for changes in that tenant's database.
- **TEN-054** Every log entry and span written while handling a tenant's request, job, draft or change event shall carry the tenant id (log property `TenantId`, span attribute `supporthub.tenant`).

### Admin UI

- **TEN-060** The UI pages shall live under `/t/{tenantId}`: `/t/{tenantId}/inbox[/{conversationId}]`, `/t/{tenantId}/knowledge`, `/t/{tenantId}/jobs`; `/t/{tenantId}` opens the inbox, and every API and hub call uses that tenant's prefix.
- **TEN-061** `/` shall show a tenant picker listing every tenant from `GET /api/tenants` with its icon, `name` and `description`, each opening that tenant's inbox; `/inbox`, `/knowledge`, `/jobs` and unknown paths redirect to `/`.
- **TEN-062** The header shall show the current tenant's icon and `name` (with the `description` as its tooltip) instead of "SupportHub", the browser tab title shall be the tenant's `name`, and the header shall offer a tenant switcher that opens the same page (Inbox, Knowledge or Jobs, without a conversation) of the chosen tenant.
- **TEN-063** If the tenant id in the UI path is not in `GET /api/tenants`, the UI shall show "Unknown tenant" with the tenant picker and make no tenant-scoped API or hub calls.
- **TEN-064** After switching tenant, the UI shall show no data of the previous tenant (cached queries are keyed by tenant) and shall reconnect to the new tenant's hub.
- **TEN-065** The UI shall display tenant icons only as images loaded from `iconUrl` (`<img src>`), never by inserting the SVG markup into the page.

## Acceptance criteria

- **TEN-001.a** Given `Tenants:perfume` and `Tenants:bags` with names and databases, when the app starts, then both tenants are served and `GET /api/tenants` lists them.
- **TEN-002.a** Given a tenant `Perfume` or `p`, then startup fails naming the id.
- **TEN-002.b** Given a tenant `meta`, then startup fails naming the reserved id.
- **TEN-003.a** Given no `Tenants` section, then startup fails with "No tenants configured".
- **TEN-004.a** Given `Tenants:bags` without `Name`, then startup fails naming `Tenants:bags:Name`; given two tenants named `Shop` and `shop`, startup fails naming both.
- **TEN-005.a** Given both tenants with `Mongo:Database = supporthub_x`, then startup fails naming both tenants; given `supporthub.bags`, `admin` or `supporthub_system`, startup fails naming the tenant.
- **TEN-006.a** Given the same `Instagram:AccountId` for `perfume` and `bags`, then startup fails naming both tenants and `Instagram:AccountId`, and the error text doesn't contain the id.
- **TEN-008.a** Given a missing `Name` and a duplicate database, then one startup error lists both problems.
- **TEN-009.a** Given `Tenants:bags:Inbox:DraftDebounce = 00:00:10` and no such key for `perfume`, then `bags` waits 10 s and `perfume` the default 5 s; outside any tenant the settings can't be read. Given only `Tenants:bags:WhatsApp:AccessToken`, startup fails naming `Tenants:bags:WhatsApp` but not the token. Given `Tenants:bags:Telegram:BotToken` alone, the section is complete (CHN-015). Given `Tenants:bags:Instagram` or `Tenants:bags:WhatsApp` configured without `Meta:AppSecret`, startup fails naming `Tenants:bags:Meta`.
- **TEN-010.a** Given `Tenants:bags:Assistant:PromptsFile` pointing to a missing file, then startup fails naming the path; given a 33 KB file, a misspelled key `shop_rule` or an empty `shop_rules`, it fails too.
- **TEN-020.a** Given the app runs, then `GET /api/t/perfume/conversations` is 200 and `GET /api/conversations` is 404.
- **TEN-021.a** Given no tenant `shoes`, then `GET /api/t/shoes/conversations`, `POST /webhooks/shoes/telegram` and `POST /hubs/t/shoes/inbox/negotiate` return 404; `GET /api/t/Perfume/conversations` returns 404.
- **TEN-022.a** Given a request to `/api/conversations` with a header or query `tenant=perfume`, then it returns 404.
- **TEN-022.b** Given code that reads the current tenant outside a tenant request or tenant loop, then it throws and no database is accessed.
- **TEN-030.a** Given a Telegram message ingested for `bags`, then it is in `supporthub_bags.messages` and `supporthub_perfume` is unchanged.
- **TEN-031.a** Given conversation `C` of `perfume`, then `GET /api/t/bags/conversations/C` returns 404.
- **TEN-032.a** Given two empty tenant databases, when the app starts, then both have the `knowledge_vector` and `knowledge_text` search indexes.
- **TEN-033.a** Given the app ran with tenants `perfume` and `bags`, then the server's database list contains no new database besides `supporthub_perfume`, `supporthub_bags` and `supporthub_system`.
- **TEN-040.a** Given Telegram configured only for `bags`, then `/api/t/bags/system/status` lists Telegram and `/api/t/perfume/system/status` does not.
- **TEN-041.a** Given a Telegram update with `perfume`'s webhook secret, when posted to `/webhooks/bags/telegram`, then the response is 401 and nothing is stored.
- **TEN-042.a** Given a reply approved in a `bags` Telegram conversation, then it is sent with `bags`'s bot token.
- **TEN-043.a** Given `Tenants:bags:Telegram:WebhookUrl = https://x/webhooks/perfume/telegram`, then an error naming `bags` is logged, `bags`'s webhook is not registered and `perfume`'s is.
- **TEN-050.a** Given a `bags` job that runs for as long as the test lasts and a due `perfume` job, when the job worker runs, then the `perfume` job runs while the `bags` job is still running.
- **TEN-051.a** Given `perfume` and `bags` knowledge both answer "returns", when `bags` drafts a reply, then every citation is a `bags` document.
- **TEN-052.a** Given a sync requested for `bags`, then only `bags`'s `sync_state` changes; the daily cron queues one sync per tenant.
- **TEN-053.a** Given clients on `perfume`'s and `bags`'s hubs, when a `bags` message is ingested, then only the `bags` client receives `inboxChanged`.
- **TEN-054.a** Given a `send_reply` job of `bags`, then its log entries have `TenantId = bags` and its span has `supporthub.tenant = bags`.
- **TEN-060.a** Given `/t/bags/knowledge`, then the knowledge page loads data from `/api/t/bags/knowledge/status`.
- **TEN-061.a** Given `/`, then "Aroma Lane" and "Mira Bags" are listed with their icons and descriptions; given `/inbox`, the UI redirects to `/`.
- **TEN-062.a** Given `/t/bags/jobs`, then the header shows the `bags` icon and "Mira Bags" and the tab title is "Mira Bags"; choosing `perfume` in the switcher opens `/t/perfume/jobs`.
- **TEN-063.a** Given `/t/shoes/inbox`, then "Unknown tenant" and the picker are shown and no `/api/t/shoes/*` request is made.
- **TEN-064.a** Given `perfume`'s inbox is open, when switching to `bags`, then no `perfume` conversation is rendered and the hub connects to `/hubs/t/bags/inbox`.
- **TEN-065.a** Given the picker and header are rendered, then each icon is an `<img>` whose `src` is the tenant's `iconUrl` and the DOM contains no `<svg>` from the catalog.

## Interfaces

- Config per tenant (TEN-009): `Tenants:<id>:Name`, `Description`, `IconFile` ([catalog.md](catalog.md)), `Mongo:Database`,
  `Assistant:PromptsFile`, `Anthropic`, `Voyage`, `Embeddings`, `Ollama`, `Meta` (`AppId`, `AppSecret`, `VerifyToken`,
  `GraphApiVersion`), channels (`Telegram`, `WhatsApp`, `Instagram`, `Viber`), knowledge (`MarkdownKnowledge`,
  `Confluence`), `Inbox`, `Images`. Global: `Mongo:ConnectionString`, `Simulator`, `Serilog`, `Tracing`, `AllowedHosts`.
  Environment: `Tenants__bags__Telegram__BotToken`; user secrets: `Tenants:bags:Telegram:BotToken`.
- Initial values: `perfume` - `Name = Aroma Lane`, Instagram, `MarkdownKnowledge:Path` = the perfume sample knowledge,
  `Assistant:PromptsFile = samples/perfume-shop/prompts.yaml`; `bags` - `Name = Mira Bags`, Telegram,
  `Confluence:BaseUrl = https://api.atlassian.com/ex/confluence/6adc5a2a-4c5a-4904-8e56-2c5c5d0908e9/` (the API gateway URL a scoped API token needs), `Confluence:SpaceKeys = ["BAGS"]`,
  `Assistant:PromptsFile = samples/bags-shop/prompts.yaml`.
- Routes: `/api/t/{tenantId}/…`, `/hubs/t/{tenantId}/inbox`, `/webhooks/{tenantId}/{telegram|viber}`, shared
  `/webhooks/meta/{instagram|whatsapp}`, `GET /api/tenants`, `GET /api/tenants/{id}/icon`; UI `/`, `/t/{tenantId}/{inbox|knowledge|jobs}`.
- Telemetry: log property `TenantId`, span attribute `supporthub.tenant`.

## Traceability

| Req | Code | Tests |
| --- | --- | --- |
| TEN-001..006, TEN-008 | `Core/Tenancy/TenantSettings.cs` | `TenantSettingsTests` |
| TEN-009 | `Core/Tenancy/TenantOptions.cs`, `Core/DependencyInjection.cs`, `Integrations/DependencyInjection.cs` | `TenantOptionsTests` |
| TEN-010 | `Core/Ai/PromptCatalog.cs` | `PromptCatalogTests` |
| TEN-014 | `Core/Configuration/YamlConfiguration.cs`, `Api/Program.cs` | `YamlConfigurationTests` |
| TEN-020..022 | `Api/TenantResolution.cs`, `Common/Tenancy/TenantContext.cs`, `Api/Controllers/*` | `TenantRoutingTests`, `TenantContextTests`, `TenancyTests.Database_access_without_a_tenant_throws` |
| TEN-030..033 | `DataLayer/Mongo/MongoContext.cs`, `Core/Tenancy/TenantStartup.cs` | `TenancyTests` |
| TEN-040, TEN-041 | `Core/Tenancy/TenantOptions.cs`, `Integrations/DependencyInjection.cs`, `Api/Controllers/WebhooksController.cs` | `TenantOptionsTests`, `TenantChannelTests` |
| TEN-042 | channel clients, `Integrations/DependencyInjection.cs` (Telegram bot client per use) | `TenantOptionsTests.The_telegram_bot_client_uses_the_current_tenants_token`, `MetaGraphClientTests`, `ViberTests` |
| TEN-043 | `Integrations/TenantWebhookUrl.cs`, Telegram and Viber registrars | `TenantWebhookUrlTests` |
| TEN-050 | `Core/Jobs/JobWorker.cs`, `Core/Ai/DraftWorker.cs` (one loop per tenant) | `JobWorkerTenantTests.A_slow_job_of_one_tenant_does_not_block_another_tenant` |
| TEN-051, TEN-052 | `Core/Ai/DraftWorker.cs`, `Core/Ai/DraftService.cs`, `Core/Knowledge/KnowledgeStartupSync.cs`, `docker/knowledge-sync-cron/sync.sh` | TC-TEN-011, TC-TEN-012, TC-TEN-017 (manual) |
| TEN-053 | `Api/Realtime/InboxChangeNotifier.cs`, `Api/Realtime/InboxHub.cs` | TC-TEN-013 (manual) |
| TEN-054 | `Api/Observability/ObservabilityExtensions.cs` | `TenantTelemetryTests` |
| TEN-060..065 | `src/frontend/src/App.tsx`, `components/Layout.tsx`, `features/tenants/*`, `api/*`, `realtime/useInboxEvents.ts` | `App.test.tsx` (vitest) |
| TEN-060..065 | `src/frontend/src/features/tenants/*`, `src/frontend/src/App.tsx` | |

## Open questions

- `WebhookUrl` stays a full URL per tenant (no shared public base URL key). Proposed default: keep it.
- Approved earlier: tenant id format (TEN-002), tab title = tenant name (TEN-062), `/` always shows the picker (TEN-061).
