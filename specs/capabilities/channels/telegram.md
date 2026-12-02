---
title: Telegram channel
prefix: CHN
status: implemented
version: 2
---

# Telegram channel

Bot account via the Bot API — see [ADR 0002](../../decisions/0002-telegram-bot-account.md); updates arrive by
webhook only — see [ADR 0012](../../decisions/0012-telegram-webhook-only.md). Ids continue the `CHN` range (010–019).

## Requirements

- **CHN-010** When an update contains a new message from a non-bot user with text, caption or attachments, the system shall ingest it; edits, service messages and messages from bots shall be ignored.
- **CHN-011** The external message id shall be `<chatId>:<messageId>`, because Telegram message ids are unique only within a chat.
- **CHN-012** Attachments shall be recorded by type and file id (photo — largest size, document, voice, audio, video, sticker); files are not downloaded.
- ~~CHN-013~~ *Removed: long polling dropped, updates arrive by webhook only (ADR 0012).*
- ~~CHN-014~~ *Removed: no poller, so no `telegram-poller` lease (ADR 0012).*
- **CHN-015** When `Telegram:BotToken` is set, the system shall register `Telegram:WebhookUrl` with `Telegram:WebhookSecret` at every startup, and log an error instead when either is missing.
- **CHN-016** The webhook endpoint shall return 404 when Telegram is not configured, 401 when the secret header doesn't match (constant-time compare), 400 for an unparseable body, and a non-2xx status when storing fails so Telegram redelivers.
- **CHN-017** Outgoing texts longer than 4096 characters shall be split into several messages, preferring line breaks, then spaces.

## Acceptance criteria

- **CHN-010.a** Given an `edited_message` update, when processed, then nothing is stored.
- **CHN-010.b** Given a message from a user with `is_bot: true`, when processed, then nothing is stored.
- **CHN-011.a** Given chat `123456` and message `77`, then the external id is `123456:77`.
- **CHN-012.a** Given a photo with two sizes, then one `photo` attachment with the larger file id is recorded and the caption becomes the text.
- **CHN-016.a** Given a configured bot and a wrong secret header, when Telegram posts an update, then the response is 401.
- **CHN-017.a** Given a 9002-character text with line breaks every 3000 characters, then 3 messages ≤ 4096 characters are sent and no text is lost.

## Interfaces

- Config: `Tenants:<id>:Telegram:BotToken`, `Telegram:WebhookUrl` (public HTTPS URL of `/webhooks/{tenantId}/telegram`; locally the tunnel address), `Telegram:WebhookSecret`.
- `POST /webhooks/{tenantId}/telegram` — header `X-Telegram-Bot-Api-Secret-Token`.

## Traceability

| Req | Code | Tests |
| --- | --- | --- |
| CHN-010..012 | `Integrations/Telegram/TelegramUpdateMapper.cs` | `TelegramTests` |
| CHN-015 | `Integrations/Telegram/TelegramWebhookRegistrar.cs` | — |
| CHN-016 | `Api/Controllers/WebhooksController.cs` | `TelegramWebhookTests` |
| CHN-017 | `Integrations/Telegram/TelegramChannelAdapter.cs` | `TelegramTests.Splits_long_replies_under_telegram_limit` |

## Open questions

- Telegram Business (`business_message` updates) for replying on behalf of a business account.
