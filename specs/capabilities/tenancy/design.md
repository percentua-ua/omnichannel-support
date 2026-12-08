# Tenants - design

How the requirements in [spec.md](spec.md) and [catalog.md](catalog.md) are implemented. Project-wide reasoning:
[ADR 0014](../../decisions/0014-multi-tenancy.md).

## Overview: one app, one container, an ambient current tenant

There is one `WebApplication` and one DI container. Services stay singletons. What changes per tenant is read **at
call time** from `ITenantContext.Current`, an AsyncLocal accessor (same idea as `IHttpContextAccessor`):

```
HTTP  /api/t/{tenantId}/… ─► tenant middleware ─ unknown ─► 404 problem
                                   │ known: using var _ = tenantContext.Enter(tenant)
                                   ▼
                              controller ─► services ─► MongoContext.Database = client.GetDatabase(Current.Database)
                                                     └─► IOptions<TelegramOptions>.Value = monitor.Get(Current.Id)
Background  each worker: Task.WhenAll(tenants.Select(t => loop { using (Enter(t)) { next unit of work } }))
Meta        /webhooks/meta/{channel} ─► signed for some tenant? ─► MetaWebhookRouter splits by recipient ─► signature per tenant ─► Enter(owner) ─► processor
```

`ITenantContext.Current` throws `InvalidOperationException("No current tenant")` when nothing was entered. There is no
default tenant and no fallback (TEN-022): forgetting to enter a tenant fails loudly instead of using the wrong data.
`TryGetCurrent(out TenantInfo)` exists for telemetry only (log enricher, span processor), never for data access.

### Configuration (TEN-001..011)

Every tenant sets all of its own data under `Tenants:<id>`: `Name`, `Description`, `IconFile`, `Mongo:Database`,
`Anthropic`, `Voyage`, `Embeddings`, `Ollama`, `Meta`, the channels, the knowledge source, `Inbox`, `Images` and
`Assistant:PromptsFile`. Nothing is merged with top-level keys; non-secret common values (models, prices) are repeated
per tenant in `appsettings.yaml`. Only the app's infrastructure is global: `Serilog`, `Tracing`,
`Mongo:ConnectionString`, `Simulator`, `AllowedHosts`.

- `TenantSettings.Load(IConfiguration, contentRoot)` (Core, created in `Program.cs` before the container is built,
  because the tenant list shapes the registrations) validates the tenant identity: id pattern and the reserved `meta`,
  `Name`, `Description` length, `Mongo:Database` rules, duplicate names and databases, duplicate Meta recipient ids
  (TEN-006: the shared Meta webhooks are routed by them) and the icon file. It throws one error listing every problem
  without values (TEN-008). Skipped for build-time OpenAPI generation (`TenantSettings.None`).
- Each section is bound as **named options** per tenant: `services.AddTenantOptions<T>(configuration, tenants,
  section, isValid, rule)` binds `Tenants:<id>:<section>` under the name `<id>` and adds an ordinary options validator
  with `ValidateOnStart` (for example "AccessToken, PhoneNumberId and BusinessAccountId are all required once one of them is set"; the message names the key,
  never a value). `IOptions<T>` is replaced by `TenantOptions<T>`, whose `Value` is
  `IOptionsMonitor<T>.Get(Current.Id)`. Consumers keep injecting `IOptions<T>` and must read `.Value` per call.
- `TenantInfo` (record): `Id`, `Name`, `Description`, `Database`, `IconSvg?` (read once at startup), `PromptsFile?`
  (full path, read by `PromptCatalog`).

### Prompts (AST-040, TEN-010)

The LLM prompts are in `Core/Ai/prompts.yaml` (copied next to the app): `query_rewrite_system`, `draft_system`,
`image_system` and `shop_rules`, YAML block scalars with `|-` so the text is kept exactly, without a trailing line
break (the cached prompt prefix stays byte-identical to the former C# constants). `PromptCatalog` (singleton) reads the
defaults and each tenant's optional `Assistant:PromptsFile` once when it is created, which is when the host builds the
job handlers and draft service at startup; `Get(key)` returns the current tenant's value or the default. A missing,
oversized (> 32 KB) or invalid file, an unknown key or an empty value stops startup with every problem listed.
`DraftService` sends two system blocks: `draft_system`, then `Shop rules:\n<shop_rules>`; prompt caching keeps one
cached prefix per tenant.

### Mongo (TEN-030..033)

`MongoContext` stays a singleton with one `IMongoClient`. `Database` is
`client.GetDatabase(tenantContext.Current.Database)` evaluated on each access; the collection properties are unchanged,
so repositories don't change. `System` = `client.GetDatabase("supporthub_system")` (hard-coded) is used only by
`TenantCatalog`.

### Channels (TEN-040..043)

Adapters, processors, downloaders and knowledge sources are registered unconditionally. `IChannelAdapter`,
`IMediaDownloader` and `IKnowledgeSource` have a default interface member `bool IsEnabled => true`; implementations that
can be off for a tenant override it from the current tenant's options, and the consumers (`SystemController`,
`KnowledgeController`, `SendReplyJobHandler`, `DescribeImageJobHandler`, `KnowledgeSyncService`) filter on it.
Credentials are sent per request instead of as client default headers:

- WhatsApp, Instagram, Viber, Confluence, Anthropic, Voyage, Ollama: `HttpRequestMessage` with the tenant's header and an
  absolute URL from the tenant's options.
- Telegram: `TelegramBotClient` takes the token in its constructor; it is cheap, so `Func<ITelegramBotClient>` builds one
  per use from the current tenant's token and the factory's `HttpClient`; adapter, downloader and registrar call it.
- Retry and circuit-breaker state of the Anthropic, Voyage, Ollama and Confluence clients is per tenant
  (`PerTenant()`, `SelectPipelineBy` the current tenant id): one tenant's bad key doesn't open the circuit for the others.
- WhatsApp templates: `WhatsAppTemplateCatalog` caches per tenant in a `ConcurrentDictionary`, without a lock.
- Embeddings: `SelectedEmbeddingClient` picks Voyage or Ollama per call from the tenant's `Embeddings:Provider`.
- Registrars (TEN-043) loop over the tenants: skip tenants without the channel, check with `TenantWebhookUrl.IsFor` that
  the `WebhookUrl` path ends with `/webhooks/{id}/telegram|viber`, then register.

### Shared Meta webhooks (CHN-024..029)

`MetaWebhooksController` at `/webhooks/meta/{instagram|whatsapp}`: 404 when no tenant has the channel. The handshake
accepts the verify token of any tenant with the channel. A delivery is read raw; unless its `X-Hub-Signature-256` is
valid for the `Meta:AppSecret` of at least one tenant with the channel, it gets 401 before it is parsed, so unsigned
calls can't tell our recipient ids from others and can't fill the log. It is then split by `MetaWebhookRouter`
(Instagram `entry[].id`; WhatsApp `value.metadata.phone_number_id`, re-wrapped in its entry) and each part matched to
the tenant whose `Instagram:AccountId` / `WhatsApp:PhoneNumberId` it is. The signature must be valid for the
`Meta:AppSecret` of **every** routed tenant, otherwise the request gets 401 and nothing is stored; then each part is
processed inside its tenant. Unmatched parts are skipped with one warning per delivery: their count and the first id
masked to its last 4 characters. `meta` is a reserved tenant id and the literal segment wins over `{tenantId}`.
A tenant with Instagram or WhatsApp must set `Meta:AppSecret` and `Meta:VerifyToken`, or startup fails (TEN-009).

### HTTP requests (TEN-020..022)

- MVC controllers with attribute routing: `[Route("api/t/{tenantId}/…")]` for inbox, knowledge, jobs, system and
  simulator; `[Route("webhooks/{tenantId}")]` for Telegram and Viber; `TenantsController` at `api/tenants`. Actions
  return typed `IResult`s (`TypedResults`), so status codes, problem details and bodies are those of the API spec, and
  the OpenAPI document keeps its responses.
- `TenantResolution.UseTenantResolution()` - one middleware after `UseRouting`, for controllers and the hub
  `/hubs/t/{tenantId}/inbox` alike: if the matched route has a `tenantId` value, look it up; unknown → 404 problem
  details before the action runs or the body is read; known → `using var _ = tenantContext.Enter(tenant)` around
  `next()`, and the request span is tagged. The AsyncLocal flows into the action and the SignalR connection.
- `InboxHub.OnConnectedAsync` adds the connection to group `tenant:<id>`.

### Background work (TEN-032, TEN-050..054)

`TenantStartup`, the first hosted service, seeds the catalog and then, inside each tenant, creates its indexes, so both
are ready before any worker starts. Every worker stays a plain `BackgroundService` / `IHostedService` and loops over
the tenants itself:

- `JobWorker`, `DraftWorker`: `Task.WhenAll` over one loop per tenant, each entered once, like `InboxChangeNotifier`;
  idle delay 1 s, error delay 5 s. A long job (a 30-minute knowledge sync, a slow Claude draft) or a failing loop of one
  tenant never holds up another tenant (TEN-050). Errors are logged with the tenant.
- `KnowledgeStartupSync`: queues each tenant's startup sync inside its tenant.
- `InboxChangeNotifier`: `Task.WhenAll` over one change-stream watch per tenant, each entered, sending to group
  `tenant:<id>` (TEN-053).
- Telegram and Viber registrars: per tenant, as above.

Telemetry (TEN-054): `TenantLogEnricher` (Serilog, `TenantId`) and `TenantSpanProcessor` (OpenTelemetry,
`supporthub.tenant`) read `TryGetCurrent`.

Knowledge cron: `docker/knowledge-sync-cron` takes `KNOWLEDGE_SYNC_API` (default `http://api:8080`); `sync.sh` reads
`GET /api/tenants` (`jq`) and posts `/api/t/<id>/knowledge/sync` for each, continues after a failure and exits 1 if any
tenant failed (KNW-015).

### Tenant catalog (TEN-023..028)

`TenantCatalog` (DataLayer, singleton) on `supporthub_system.tenants`: `SeedAsync()` inserts missing configured tenants
and ignores duplicate-key errors (two instances starting together), never updates (TEN-025); `ListAsync()` /
`GetIconAsync(id)` read on each call. `Monogram(id, name)` (static): initials + fill
`hsl(<FNV-1a hash of id> mod 360, 45%, 40%)`, text escaped as XML. `TenantsController` serves `GET /api/tenants`
(configured ids only, ordered by id) and `GET /api/tenants/{id}/icon` (`image/svg+xml` plus the CSP and `nosniff`
headers). The UI shows icons only through `<img src=iconUrl>` (TEN-065).

## Data

- Tenant databases `supporthub_perfume`, `supporthub_bags`: the existing collections and indexes, no shape change.
- `supporthub_system.tenants`: `{ _id, name, description, icon, createdAt, updatedAt }`, only the `_id` index.

## Classes

New:

| Class | Layer | Lines |
| --- | --- | --- |
| `TenantContext` (+ `ITenantContext`, `TenantInfo`) | Common/Tenancy | 57 |
| `TenantSettings` (load and validate the tenant identity) | Core/Tenancy | 175 |
| `TenantOptions` (`AddTenantOptions<T>`, `TenantOptions<T>`) | Core/Tenancy | 42 |
| `TenantStartup` | Core/Tenancy | 31 |
| `PromptCatalog` (+ `Ai/prompts.yaml`) | Core/Ai | 87 |
| `TenantCatalog` (+ `TenantDocument`, monogram) | DataLayer/Tenancy | 84 |
| `MetaWebhookRouter` | Integrations/Meta | 36 |
| `TenantWebhookUrl` | Integrations | 14 |
| `TenantResolution` (middleware) | Api | 35 |

Plus `Common/Dtos/TenantDto.cs`, `TenantsController`, `MetaWebhooksController` and the other controllers that replace
the minimal-API endpoint files.

## Key decisions

- **Ambient tenant over a provider per tenant.** One container is smaller and easier to follow; the risk of the ambient
  approach (a forgotten lookup using the wrong tenant) is removed by making `Current` throw when unset and by having no
  default tenant. The cost is that tenant-scoped options must be read per call, not cached.
- **Each worker runs one loop per tenant itself** (`Task.WhenAll`), rather than a round-robin over the tenants or a
  separate host per tenant: still one plain `BackgroundService` per worker, and a long job of one tenant can't delay
  another tenant's work. The cost is one concurrent loop per tenant and worker, which is fine for a handful of tenants.
- **Every tenant has all of its settings**, no shared section and no merging: one place to look per tenant, at the cost
  of repeating common values in `appsettings.yaml`.
- **Catalog in Mongo, membership in configuration**: names and icons can be edited without a deploy, while the set of
  tenants (and their secrets and databases) stays reviewed configuration.
- **Tenant from the path only**, resolved before authorization, so a future `TenantAccess` policy attaches to the
  tenant controllers and the hub without moving endpoints (ADR 0014).
