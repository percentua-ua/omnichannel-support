---
title: Telegram channel
prefix: CHN
status: implemented
version: 3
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
- **CHN-015** When `Telegram:BotToken` is set, the system shall register `Telegram:WebhookUrl` at every startup with `setWebhook` `secret_token` = the webhook secret, and log an error instead when the URL is missing. The webhook secret is not a setting: it is always the lowercase hex SHA-256 of the bot token (64 characters of `0-9 a-f`, within Telegram's 1-256 `A-Z a-z 0-9 _ -`; the same on every instance and restart, changes when the token changes, and does not reveal the token). A `Telegram:WebhookSecret` key left in the configuration is ignored.
- **CHN-016** The webhook endpoint shall return 404 when Telegram is not configured, 401 before reading the body when `X-Telegram-Bot-Api-Secret-Token` is missing or not the webhook secret of CHN-015 (constant-time compare) with a warning log naming the tenant and the header but neither the payload nor the received value, 400 for an unparseable body, and a non-2xx status when storing fails so Telegram redelivers.
- **CHN-017** Outgoing texts longer than 4096 characters shall be split into several messages, preferring line breaks, then spaces.

## Acceptance criteria

- **CHN-010.a** Given an `edited_message` update, when processed, then nothing is stored.
- **CHN-010.b** Given a message from a user with `is_bot: true`, when processed, then nothing is stored.
- **CHN-011.a** Given chat `123456` and message `77`, then the external id is `123456:77`.
- **CHN-012.a** Given a photo with two sizes, then one `photo` attachment with the larger file id is recorded and the caption becomes the text.
- **CHN-016.a** Given a configured bot and a wrong secret header, when Telegram posts an update, then the response is 401.
- **CHN-016.b** Given a wrong secret header and a body with customer text, then one warning names the tenant and the header and contains neither the text nor the received secret.
- **CHN-015.a** Given bot token `123456:INVENTED-TOKEN`, then the secret is the 64-character lowercase hex SHA-256 of the token, `setWebhook` is called with it as `secret_token`, and the endpoint accepts only it (not an empty, missing, wrong or bot-token header: 401).
- **CHN-015.b** Given a left-over `Tenants:bags:Telegram:WebhookSecret` (even `not a valid secret!`), then startup succeeds, the value is ignored, and a request carrying it is 401.
- **CHN-017.a** Given a 9002-character text with line breaks every 3000 characters, then 3 messages ≤ 4096 characters are sent and no text is lost.

## Interfaces

- Config: `Tenants:<id>:Telegram:BotToken`, `Telegram:WebhookUrl` (public HTTPS URL of `/webhooks/{tenantId}/telegram`; locally the tunnel address), no webhook-secret setting (derived from the bot token, CHN-015).
- `POST /webhooks/{tenantId}/telegram` — header `X-Telegram-Bot-Api-Secret-Token`.

## Traceability

| Req | Code | Tests |
| --- | --- | --- |
| CHN-010..012 | `Integrations/Telegram/TelegramUpdateMapper.cs` | `TelegramTests` |
| CHN-015 | `Integrations/Telegram/TelegramWebhookRegistrar.cs`, `Integrations/Telegram/TelegramOptions.cs` (`WebhookSecret`), `Api/Controllers/WebhooksController.cs` | `TelegramWebhookSecretTests`, `TelegramWebhookTests.Only_the_sha256_of_the_bot_token_passes_the_secret_check`, `TelegramWebhookTests.A_webhook_secret_left_in_the_configuration_is_ignored`, `TenantOptionsTests.A_bot_token_alone_is_a_complete_telegram_section_and_a_left_over_webhook_secret_is_ignored` |
| CHN-016 | `Api/Controllers/WebhooksController.cs`, `Common/Helpers/WebhookSignature.cs` | `TelegramWebhookTests` |
| CHN-017 | `Integrations/Telegram/TelegramChannelAdapter.cs` | `TelegramTests.Splits_long_replies_under_telegram_limit` |

## Open questions

- Telegram Business (`business_message` updates) for replying on behalf of a business account.
