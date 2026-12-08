---
title: Meta webhooks (WhatsApp and Instagram)
prefix: CHN
status: implemented
version: 7
---

# Meta webhooks (WhatsApp and Instagram)

WhatsApp Cloud API and the Instagram API are both delivered through one Meta app, with
the same verification handshake and payload signature. Each [tenant](../tenancy/spec.md) sets its own `Meta:*` keys
(it may use its own Meta app or repeat another tenant's values), but the webhook URLs are shared and not tenant-scoped:
each entry is routed to the tenant whose account it is for.
Ids continue the `CHN` range (024–029).

## Requirements

- **CHN-025** When Meta sends `GET /webhooks/meta/{whatsapp|instagram}` with `hub.mode=subscribe` and a `hub.verify_token` equal to the `Meta:VerifyToken` of any tenant with that channel (constant-time compare), the system shall return 200 with `hub.challenge` as plain text; otherwise 403. When no tenant has the channel configured, it shall return 404.
- **CHN-026** `POST /webhooks/meta/{whatsapp|instagram}` shall return 404 when no tenant has the channel configured; 401, before the body is parsed, when `X-Hub-Signature-256` is missing or is not `sha256=` + lowercase hex HMAC-SHA256 of the raw body keyed with the `Meta:AppSecret` of at least one tenant with that channel; 400 for a validly signed body that can't be parsed; 401 when the signature is not valid for the `Meta:AppSecret` of every tenant the delivery is routed to (CHN-029); and a non-2xx status when storing fails so Meta redelivers. Signatures are compared in constant time, and nothing is stored on a 401.
- **CHN-027** One webhook call may carry several entries and messages, possibly for several tenants; the system shall ingest all of them and return 200 only after every message was stored in its tenant's database (ingestion is idempotent, INB-002).
- **CHN-029** The system shall route each Instagram entry by its `entry[].id` and each WhatsApp change by its `value.metadata.phone_number_id` to the tenant whose `Instagram:AccountId` / `WhatsApp:PhoneNumberId` matches; the signature is then checked per routed tenant (CHN-026), and each tenant processes, and stores as raw event, only the entries or changes routed to it.
- **CHN-024** If entries or changes of a validly signed delivery (CHN-026) match no tenant, the system shall ignore them and log one warning per delivery with the channel, the number of unknown recipients and the first of them masked to its last 4 characters, and still answer 200 (when nothing else failed). A delivery without a valid signature is never answered 200, whatever its recipients.
- **CHN-028** Graph API calls shall use `https://graph.facebook.com/{Meta:GraphApiVersion}` (WhatsApp) or `https://{Instagram:GraphHost}/{Meta:GraphApiVersion}` (Instagram; default host `graph.facebook.com` for Unified-login / Facebook-login tokens, `graph.instagram.com` for Instagram-login tokens) with the channel's access token as a Bearer header.

## Acceptance criteria

- **CHN-025.a** Given verify token `abc`, when Meta calls `GET /webhooks/meta/whatsapp?hub.mode=subscribe&hub.verify_token=abc&hub.challenge=42`, then the response is 200 with body `42`.
- **CHN-025.b** Given verify token `abc`, when the request has `hub.verify_token=xyz`, then the response is 403.
- **CHN-026.a** Given a body for `perfume`'s account signed with another secret (also `bags`'s), when posted to `/webhooks/meta/instagram`, then the response is 401 and nothing is stored.
- **CHN-026.b** Given a body signed with `perfume`'s secret that isn't JSON, then the response is 400; given the same body unsigned, the response is 401.
- **CHN-026.c** Given a valid body for `perfume`'s account without any `X-Hub-Signature-256` header, when posted to `/webhooks/meta/instagram` or `/webhooks/meta/whatsapp`, then the response is 401.
- **CHN-027.a** Given one WhatsApp webhook with 2 messages, then 2 messages are stored.
- **CHN-029.a** Given `perfume` with Instagram account `17841400000000001` and, in a test configuration, `bags` with `17841400000000002` (invented ids), when one signed webhook carries an entry for each, then each message is stored only in its tenant's database and each tenant's `raw_events` holds only its own entry.
- **CHN-024.a** Given a delivery signed with `perfume`'s secret with entries for accounts `17841499999999999`, `17841499999999998` and `17841499999999997`, then the response is 200, nothing is stored and one warning is logged with the count 3 and `***********9999`, not the full id.
- **CHN-024.b** Given an entry for an unknown account or for `perfume`'s account, signed with a secret of no tenant, then the response is 401 in both cases.
- **CHN-028.a** Given no `Instagram:GraphHost`, then an Instagram reply posts to `https://graph.facebook.com/v24.0/{AccountId}/messages`; given `graph.instagram.com`, it posts to `https://graph.instagram.com/v24.0/{AccountId}/messages`.

## Interfaces

- Config, per tenant (TEN-009): `Tenants:<id>:Meta:AppId|AppSecret|VerifyToken|GraphApiVersion` (default `v24.0`), `Tenants:<id>:Instagram:AccessToken|AccountId|GraphHost`, `Tenants:<id>:WhatsApp:AccessToken|PhoneNumberId|BusinessAccountId`.
- `GET|POST /webhooks/meta/whatsapp`, `GET|POST /webhooks/meta/instagram` (callback URLs set once in the Meta app).

## Traceability

| Req | Code | Tests |
| --- | --- | --- |
| CHN-025, CHN-026 | `Api/Controllers/MetaWebhooksController.cs`, `Api/Controllers/WebhookBody.cs`, `Common/Helpers/WebhookSignature.cs` | `MetaWebhookTests`, `WebhookSignatureTests` |
| CHN-024, CHN-029 | `Api/Controllers/MetaWebhooksController.cs`, `Integrations/Meta/MetaWebhookRouter.cs`, `Core/Tenancy/TenantSettings.cs` (unique recipients) | `MetaWebhookTests`, `MetaWebhookRouterTests` |
| CHN-027 | `Integrations/WhatsApp/WhatsAppWebhookProcessor.cs`, `Integrations/Instagram/InstagramWebhookProcessor.cs` | `ChannelReplyTests.One_webhook_with_two_messages_stores_both` |
| CHN-028 | `Integrations/DependencyInjection.cs` (`GraphUrl`), `Integrations/Meta/MetaOptions.cs`, `Integrations/Instagram/InstagramOptions.cs` (`GraphHost`) | `MetaGraphClientTests` |

## Open questions

- Graph API version to pin (Meta deprecates versions about two years after release).
