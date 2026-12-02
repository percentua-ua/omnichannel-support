# Knowledge — tasks (Confluence webhook)

Temporary checklist while implementing [confluence-webhook.md](confluence-webhook.md) (status `draft` - implement only
after approval). Design: [design.md](design.md#confluence-webhook). Delete this file when the sub-spec is `implemented`.

Order: 1 → 2 → 3..6 (3..6 are independent of each other once 2 exists) → 7.

- [ ] 1. KNW-047 / config — `ConfluenceOptions.WebhookSecret` + `IsWebhookEnabled` (`IsEnabled && WebhookSecret.Length >= 32`);
      warning in `AddConfluence` when set but too short, naming the key only (`Integrations/Confluence/ConfluenceOptions.cs`,
      `Integrations/DependencyInjection.cs`); add `Confluence__WebhookSecret=` to `.env.example` (empty value)
  - [ ] api test for KNW-047.a (TC-KNW-032), `ConfluenceWebhookTests` in `tests/backend/SupportHub.ApiTests`
- [ ] 2. KNW-040, KNW-041 — `POST /webhooks/confluence` in `Api/Endpoints/WebhookEndpoints.cs`: 404 when not
      `IsWebhookEnabled`, then `WebhookSignature.SecretMatches(request.Headers["X-Webhook-Secret"], secret)` → 401; both before the body is read
  - [ ] api tests for KNW-040.a, KNW-040.b (TC-KNW-025), KNW-041.a, KNW-041.b (TC-KNW-026)
- [ ] 3. KNW-045 — 64 KB body limit (`RequestSizeLimit`), drain without parsing → 413 (independent)
  - [ ] api test for KNW-045.a (TC-KNW-030)
- [ ] 4. KNW-044 — `IEmbeddingClient.IsEnabled` false → 409 problem with the `/api/knowledge/sync` message; extract the
      message to a shared constant (independent)
  - [ ] api test for KNW-044.a (TC-KNW-029)
- [ ] 5. KNW-042, KNW-043 — call `KnowledgeSyncTrigger.TriggerAsync(full: false)`; 202 for both `true` and `false`;
      never bind `full` from body or query (independent)
  - [ ] integration tests (Mongo) for KNW-042.a, KNW-042.b (TC-KNW-027), KNW-043.a (TC-KNW-028) in
        `tests/backend/SupportHub.IntegrationTests/ConfluenceWebhookTests.cs` (host the endpoint against `MongoFixture`,
        or test an extracted handler with the real `JobQueue`)
- [ ] 6. KNW-046 — one `Confluence webhook: {Outcome}` log line per request; no body/headers logged (independent)
  - [ ] integration test for KNW-046.a with a captured logger (TC-KNW-031)
- [ ] 7. Wrap-up — `dotnet build` regenerates `openapi.json` (declare 202/401/404/409/413); `npm run gen:api` (no UI change
      expected); flip TC-KNW-025..032 from `planned` to `automated` with test names; tag tests `[Trait("Req", "KNW-04x")]`;
      fill the Traceability table; run TC-KNW-033 manually against a test Confluence space and report it;
      set `confluence-webhook.md` and `api/spec.md` to `implemented`, update `specs/README.md`, delete this file
