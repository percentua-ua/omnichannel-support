---
title: Meta webhooks (WhatsApp and Instagram)
prefix: CHN
status: implemented
version: 2
---

# Meta webhooks (WhatsApp and Instagram)

WhatsApp Cloud API and the Instagram API are both delivered through one Meta app, with
the same verification handshake and payload signature. Ids continue the `CHN` range (025–029).

## Requirements

- **CHN-025** When Meta sends `GET /webhooks/{whatsapp|instagram}` with `hub.mode=subscribe` and a `hub.verify_token` equal to `Meta:VerifyToken` (constant-time compare), the system shall return 200 with `hub.challenge` as plain text; otherwise 403. When the channel is not configured, it shall return 404.
- **CHN-026** `POST /webhooks/{whatsapp|instagram}` shall return 404 when the channel is not configured, 401 when `X-Hub-Signature-256` is not `sha256=` + lowercase hex HMAC-SHA256 of the raw body keyed with `Meta:AppSecret` (constant-time compare), 400 for an unparseable body, and a non-2xx status when storing fails so Meta redelivers.
- **CHN-027** One webhook call may carry several entries and messages; the system shall ingest all of them and return 200 only after every message was stored (ingestion is idempotent, INB-002).
- **CHN-028** Graph API calls shall use `https://graph.facebook.com/{Meta:GraphApiVersion}` (WhatsApp) or `https://{Instagram:GraphHost}/{Meta:GraphApiVersion}` (Instagram; default host `graph.facebook.com` for Unified-login / Facebook-login tokens, `graph.instagram.com` for Instagram-login tokens) with the channel's access token as a Bearer header.

## Acceptance criteria

- **CHN-025.a** Given verify token `abc`, when Meta calls `GET /webhooks/whatsapp?hub.mode=subscribe&hub.verify_token=abc&hub.challenge=42`, then the response is 200 with body `42`.
- **CHN-025.b** Given verify token `abc`, when the request has `hub.verify_token=xyz`, then the response is 403.
- **CHN-026.a** Given a body signed with another secret, when posted to `/webhooks/instagram`, then the response is 401 and nothing is stored.
- **CHN-026.b** Given a correctly signed body that isn't JSON, then the response is 400.
- **CHN-027.a** Given one WhatsApp webhook with 2 messages, then 2 messages are stored.
- **CHN-028.a** Given no `Instagram:GraphHost`, then an Instagram reply posts to `https://graph.facebook.com/v24.0/{AccountId}/messages`; given `graph.instagram.com`, it posts to `https://graph.instagram.com/v24.0/{AccountId}/messages`.

## Interfaces

- Config: `Meta:AppSecret`, `Meta:VerifyToken`, `Meta:GraphApiVersion` (default `v24.0`).
- `GET|POST /webhooks/whatsapp`, `GET|POST /webhooks/instagram`.

## Traceability

| Req | Code | Tests |
| --- | --- | --- |
| CHN-025, CHN-026 | `Api/Endpoints/WebhookEndpoints.cs` (`MapMeta`), `Common/Helpers/WebhookSignature.cs` | `MetaWebhookTests`, `WebhookSignatureTests` |
| CHN-027 | `Integrations/WhatsApp/WhatsAppWebhookProcessor.cs`, `Integrations/Instagram/InstagramWebhookProcessor.cs` | `ChannelReplyTests.One_webhook_with_two_messages_stores_both` |
| CHN-028 | `Integrations/DependencyInjection.cs` (`GraphUrl`), `Integrations/Meta/MetaOptions.cs`, `Integrations/Instagram/InstagramOptions.cs` (`GraphHost`) | `MetaGraphClientTests` |

## Open questions

- Graph API version to pin (Meta deprecates versions about two years after release).
