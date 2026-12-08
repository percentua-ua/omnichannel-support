# Tenants

Specs: [tenancy/spec.md](../specs/capabilities/tenancy/spec.md), [tenancy/catalog.md](../specs/capabilities/tenancy/catalog.md).
Configuration checks are unit tests of `TenantSettings`; routing, catalog and isolation run against two tenants
(`perfume`, `bags`) with invented data.

### TC-TEN-001 — Two configured tenants are served and listed
- **Refs:** TEN-001, TEN-023
- **Level:** api · **Type:** smoke · **Priority:** high
- **Automation:** manual

**Steps:** Start the stack with both tenants on an empty `supporthub_system`; `GET /api/tenants`.
**Expected:** 200, `[{id:"bags",name:"Mira Bags",description,iconUrl:"/api/tenants/bags/icon"}, {id:"perfume",name:"Aroma Lane",…}]` in that order, no other properties.

### TC-TEN-002 — Invalid tenant ids, names and databases stop startup
- **Refs:** TEN-002, TEN-003, TEN-004, TEN-005
- **Level:** unit · **Type:** functional · **Priority:** high
- **Automation:** automated — `TenantSettingsTests.An_invalid_or_duplicate_database_stops_startup`

**Steps:** Validate: no tenants; ids `Shop`, `p`, `9shop`, `meta`; a tenant without `Name`; names `Aroma Lane`/`aroma lane`; databases
missing, `admin`, `supporthub_system`, `supporthub.bags`, and the same name twice in another case.
**Expected:** Each case is a validation error naming the tenant(s) and key; `perfume`/`bags` with distinct names and databases pass.

### TC-TEN-003 — A Meta recipient id used by two tenants is rejected
- **Refs:** TEN-006, TEN-008
- **Level:** unit · **Type:** security · **Priority:** high
- **Automation:** automated — `TenantSettingsTests.Two_tenants_with_the_same_meta_recipient_stop_startup_without_showing_it`

**Steps:** Validate the same `Instagram:AccountId` (invented value) for both tenants; then a missing `Name` together with a reserved database.
**Expected:** The error names both tenants and `Instagram:AccountId` without the value; the last case reports both problems in one error.


### TC-TEN-004 — Each tenant reads only its own settings; incomplete sections are rejected
- **Refs:** TEN-009, TEN-007
- **Level:** unit · **Type:** functional · **Priority:** medium
- **Automation:** automated — `TenantOptionsTests.Each_tenant_reads_only_its_own_settings`, `TenantOptionsTests.An_incomplete_channel_section_fails_validation_naming_the_tenant`, `TenantOptionsTests.A_bot_token_alone_is_a_complete_telegram_section_and_a_left_over_webhook_secret_is_ignored`

**Steps:** With `Tenants:bags:Inbox:DraftDebounce=00:00:10` and a top-level `Inbox:DraftDebounce=00:00:20`, read `IOptions<InboxOptions>` inside `Enter(bags)`, inside
`Enter(perfume)` and outside any tenant; then resolve the `bags` WhatsApp options with only an `AccessToken`; then the `bags` Telegram options with a `BotToken` and a left-over `WebhookSecret` with spaces and `!`.
**Expected:** `bags` sees 10 s, `perfume` the default 5 s (the top-level value is not read, TEN-007), outside a tenant it throws; the WhatsApp options fail validation naming
`Tenants:bags:WhatsApp` and not the token; the Telegram options are valid (the left-over secret is ignored, CHN-015).


### TC-TEN-005 — Routes need a known tenant in the path
- **Refs:** TEN-020, TEN-021, TEN-022
- **Level:** api · **Type:** security · **Priority:** high
- **Automation:** automated — `TenantRoutingTests.An_unknown_tenant_is_a_404_problem`

**Steps:** `GET /api/t/shoes/conversations`, `/api/t/Perfume/conversations`, `/api/conversations?tenant=perfume` with an
`X-Tenant: perfume` header; `POST /webhooks/shoes/telegram`; `POST /hubs/t/shoes/inbox/negotiate`.
**Expected:** 404 for all; problem details for the unknown tenants; no handler runs for an unknown tenant.


### TC-TEN-006 — Data stays in the tenant's database
- **Refs:** TEN-030, TEN-031
- **Level:** integration · **Type:** security · **Priority:** high
- **Automation:** automated — `TenancyTests.A_message_ingested_for_one_tenant_is_only_in_its_database`

**Steps:** Ingest a Telegram message for `bags`; look up its conversation id inside `perfume`.
**Expected:** Message and conversation only in the `bags` database; `perfume` has none and doesn't find the conversation.


### TC-TEN-007 — Indexes exist in every tenant database
- **Refs:** TEN-032, TEN-033
- **Level:** integration · **Type:** functional · **Priority:** medium
- **Automation:** automated — `TenancyTests.Every_tenant_database_gets_the_indexes_and_no_other_database_is_created`

**Steps:** Create an app with two empty tenant databases (`mongodb-atlas-local`); list the databases before and after.
**Expected:** Both have the regular indexes and the `knowledge_vector` and `knowledge_text` search indexes; no database besides the
tenant databases and `supporthub_system` was created.


### TC-TEN-008 — Channels and webhooks are per tenant
- **Refs:** TEN-040, TEN-041
- **Level:** api · **Type:** security · **Priority:** high
- **Automation:** automated — `TenantChannelTests.A_telegram_update_with_another_tenants_secret_is_rejected`

**Steps:** Configure Telegram for both tenants with invented secrets; post an update with `perfume`'s secret to
`/webhooks/bags/telegram`; with Telegram only for `bags`, read both system statuses (`TenantChannelTests`).
**Expected:** 401 and nothing stored; only `bags`'s status lists Telegram.


### TC-TEN-009 — Webhook URL for the wrong tenant is not registered
- **Refs:** TEN-043
- **Level:** unit · **Type:** functional · **Priority:** medium
- **Automation:** automated — `TenantWebhookUrlTests.A_webhook_url_must_end_with_the_tenants_own_path`

**Steps:** Check `https://x.example/webhooks/perfume/telegram`, `…/webhooks/bags/viber`, `…/webhooks/telegram`, a relative
value and no value for `bags`/Telegram; then `…/webhooks/bags/telegram` with and without a base path and a trailing slash.
**Expected:** Only the URLs ending with `/webhooks/bags/telegram` are accepted; the registrars log an error naming the tenant and
skip registration otherwise.


### TC-TEN-010 — A slow job of one tenant doesn't block another tenant's jobs
- **Refs:** TEN-050, JOB-007
- **Level:** unit · **Type:** functional · **Priority:** high
- **Automation:** automated — `JobWorkerTenantTests.A_slow_job_of_one_tenant_does_not_block_another_tenant`

**Steps:** In-memory job queue: one `bags` job whose handler never finishes, one due `perfume` job; start the job worker.
**Expected:** The `perfume` job runs while the `bags` job is still running.


### TC-TEN-011 — Drafts and syncs use only the tenant's knowledge and settings
- **Refs:** TEN-051, TEN-052, KNW-015
- **Level:** e2e · **Type:** functional · **Priority:** high
- **Automation:** manual

**Steps:** Give both tenants a document about returns and sync both; write to `bags` about returns; request a `bags` sync.
**Expected:** All citations are `bags` documents; only `supporthub_bags.sync_state` changes.

### TC-TEN-012 — Daily cron syncs every tenant
- **Refs:** KNW-015, TEN-052
- **Level:** manual · **Type:** functional · **Priority:** medium
- **Automation:** manual

**Steps:** Run `docker/knowledge-sync-cron/sync.sh` against an API with two tenants where the first tenant's sync answers 500.
**Expected:** Both `POST /api/t/<id>/knowledge/sync` calls are made; the script exits 1.

### TC-TEN-013 — Realtime events stay within the tenant
- **Refs:** TEN-053
- **Level:** e2e · **Type:** security · **Priority:** high
- **Automation:** manual

**Steps:** Connect one client to `/hubs/t/perfume/inbox` and one to `/hubs/t/bags/inbox`; ingest a `bags` message.
**Expected:** Only the `bags` client receives `inboxChanged`.

### TC-TEN-014 — Logs and spans carry the tenant
- **Refs:** TEN-054
- **Level:** unit · **Type:** functional · **Priority:** medium
- **Automation:** automated — `TenantTelemetryTests.Logs_and_spans_inside_a_tenant_carry_its_id`

**Steps:** Enrich a log event and start a span with the tenant log enricher and span processor, outside a tenant and inside `Enter(bags)`.
**Expected:** Inside: the log event has `TenantId = bags` and the span `supporthub.tenant = bags`; outside: neither.


### TC-TEN-015 — Tenant routes, picker and header in the UI
- **Refs:** TEN-060, TEN-061, TEN-062
- **Level:** unit · **Type:** functional · **Priority:** high
- **Automation:** automated — `tests/frontend/App.test.tsx`

**Steps:** Render `/`, `/inbox`, `/t/bags/knowledge`, `/t/bags/jobs`; pick `perfume` in the switcher.
**Expected:** Picker lists "Aroma Lane" and "Mira Bags" with icons and descriptions; `/inbox` redirects to `/`; knowledge
loads `/api/t/bags/knowledge/status`; header shows the `bags` icon and "Mira Bags", tab title "Mira Bags"; the switcher opens `/t/perfume/jobs`.

### TC-TEN-016 — Unknown tenant and switching in the UI
- **Refs:** TEN-063, TEN-064
- **Level:** unit · **Type:** security · **Priority:** high
- **Automation:** automated — `tests/frontend/App.test.tsx`

**Steps:** Render `/t/shoes/inbox`; then open `perfume`'s inbox and switch to `bags`.
**Expected:** "Unknown tenant" with the picker and no `/api/t/shoes/*` call; after switching, no `perfume`
conversation is rendered and the hub connects to `/hubs/t/bags/inbox`.

### TC-TEN-017 — Two shops end to end
- **Refs:** TEN-041, TEN-042, TEN-051, TEN-053, CHN-029
- **Level:** e2e · **Type:** smoke · **Priority:** high
- **Automation:** manual

**Steps:** `start-local.ps1`; from test accounts, write to the perfume Instagram account and to the bags Telegram bot; approve both drafts.
**Expected:** Each message appears only in its tenant's inbox, each draft cites its own shop's knowledge and follows its
shop rules, each reply goes out through the right account.

### TC-TEN-018 — Missing or invalid prompts file stops startup
- **Refs:** TEN-010
- **Level:** unit · **Type:** functional · **Priority:** high
- **Automation:** automated — `PromptCatalogTests.A_missing_or_oversized_tenant_file_fails`

**Steps:** Load `bags` with `Assistant:PromptsFile` pointing to a missing file; a 33 KB file; a misspelled key; an empty value;
invalid YAML; then the sample `samples/bags-shop/prompts.yaml`.
**Expected:** Each invalid file fails naming the path and the problem; the sample passes.


### TC-TEN-020 — Invalid icon file or long description stops startup
- **Refs:** TEN-014
- **Level:** unit · **Type:** security · **Priority:** high
- **Automation:** automated — `TenantSettingsTests.An_invalid_icon_file_or_a_long_description_stops_startup`

**Steps:** Validate `bags` with `IconFile` missing on disk and an HTML file named `.svg`; the sample icons; then a 301-character `Description`.
**Expected:** The missing and non-SVG files fail naming `IconFile`; the sample icons pass; the description fails naming `Description`.


### TC-TEN-021 — Catalog is seeded once and later edits win
- **Refs:** TEN-024, TEN-025, TEN-027
- **Level:** integration · **Type:** functional · **Priority:** high
- **Automation:** automated — `TenancyTests.The_catalog_is_seeded_once_and_later_edits_win`

**Steps:** Seed a tenant; change its `name` in MongoDB; seed again with another configured name.
**Expected:** The document has the edited name and the first description and icon; seeding never updates it. Listing only
configured tenants (TEN-027) is checked by TC-TEN-001 and `TenantRoutingTests.The_icon_of_an_unconfigured_tenant_is_404`.


### TC-TEN-022 — Monogram icon is deterministic
- **Refs:** TEN-026
- **Level:** unit · **Type:** functional · **Priority:** medium
- **Automation:** automated — `TenantMonogramTests.The_monogram_shows_the_initials_with_a_colour_from_the_id_only`

**Steps:** Generate the monogram for (`shoes`, "Step Up") twice, for (`shoes`, "Shoes") and for (`boots`, "Step Up"); include a name with `<` and `&`.
**Expected:** `SU` with the same fill both times; `S` for "Shoes"; `boots` gets its fill from its own id; the output is well-formed XML with escaped text.

### TC-TEN-023 — Icon endpoint is served safely
- **Refs:** TEN-028
- **Level:** api · **Type:** security · **Priority:** high
- **Automation:** manual

**Steps:** `GET /api/tenants/bags/icon`; set the `bags` document's `icon` to `""` and repeat; `GET /api/tenants/shoes/icon`.
**Expected:** 200, `image/svg+xml`, `Content-Security-Policy: default-src 'none'; style-src 'unsafe-inline'`,
`X-Content-Type-Options: nosniff`; then the `MB` monogram; 404 for `shoes`.

### TC-TEN-024 — No current tenant fails instead of using a default
- **Refs:** TEN-022
- **Level:** unit · **Type:** security · **Priority:** high
- **Automation:** automated — `TenantContextTests.The_current_tenant_exists_only_inside_its_scope_and_flows_into_tasks`

**Steps:** Read `ITenantContext.Current` and call a repository outside any `Enter`; then inside `Enter(bags)` and after its `using` ends.
**Expected:** Outside: `InvalidOperationException` and no database call; inside: `bags`; after the scope: throws again.

### TC-TEN-025 — Tenant icons are images only
- **Refs:** TEN-065
- **Level:** unit · **Type:** security · **Priority:** high
- **Automation:** automated — `tests/frontend/App.test.tsx`

**Steps:** Render the picker and the header with a tenant whose icon would contain a `<script>`.
**Expected:** Each icon is an `<img src="/api/tenants/<id>/icon">`; no catalog `<svg>` or script is in the DOM.

### TC-TEN-026 — A Meta channel without the Meta app keys stops startup
- **Refs:** TEN-009
- **Level:** unit · **Type:** functional · **Priority:** medium
- **Automation:** automated — `TenantOptionsTests.A_meta_channel_without_the_meta_app_settings_fails_validation`

**Steps:** Configure Instagram (then WhatsApp) for `bags` with `Meta:VerifyToken` but no `Meta:AppSecret` (invented values);
resolve `bags`'s and `perfume`'s Meta options.
**Expected:** `bags` fails validation naming `Tenants:bags:Meta`; `perfume` (no Meta channel) is valid.

### TC-TEN-027 — The Telegram bot client uses the current tenant's token
- **Refs:** TEN-042
- **Level:** unit · **Type:** functional · **Priority:** high
- **Automation:** automated — `TenantOptionsTests.The_telegram_bot_client_uses_the_current_tenants_token`

**Steps:** Telegram configured for both tenants with invented tokens `111111:…` and `222222:…`; get a bot client inside each tenant.
**Expected:** Inside `perfume` the bot id is 111111, inside `bags` 222222.

### TC-TEN-028 — Settings come from YAML files in the documented order
- **Refs:** TEN-014
- **Level:** unit · **Type:** functional · **Priority:** high
- **Automation:** automated — `YamlConfigurationTests.Yaml_files_replace_json_and_keep_the_override_order`

**Steps:** In an empty content root, write `appsettings.yaml`, `appsettings.Staging.yaml` and an `appsettings.json`
(invented keys); build the host for `Staging` with a command-line override; separately parse nested maps, sequences,
quoted empty strings and plain nulls, and files with a repeated key (also differing only in case), a sequence root or
broken syntax.
**Expected:** The environment file overrides the base file and the command line overrides both; keys from
`appsettings.json` are absent; values flatten to the same keys as JSON settings; each invalid file fails to load and
the error names the file.
