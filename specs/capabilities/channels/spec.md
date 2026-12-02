---
title: Channels
prefix: CHN
status: implemented
version: 6
---

# Channels

## Purpose

Receive customer messages from messengers, normalize them into one shape, and send operator replies back.
Channel-specific requirements live in one file per channel next to this one.

## Scope

- In: common channel contract, [Telegram](telegram.md), [WhatsApp](whatsapp.md), [Instagram](instagram.md),
  [Viber](viber.md), the shared [Meta webhooks](meta.md), the [reply window and templates](reply-window.md),
  Simulator channel for development.
- Out: downloading attachments.

## Requirements

### Common

- **CHN-001** Every channel shall convert an incoming message into an `InboundMessage` (channel, chat id, channel-unique message id, chat title, sender, text, attachments, sent time in UTC) and hand it to inbox ingestion (INB-001).
- **CHN-002** Every channel shall send replies through an `IChannelAdapter` that returns the channel message id and sent time.
- **CHN-003** Every channel shall be configured per tenant: the config keys in the channel specs (`Telegram:BotToken`, `Meta:AppSecret`, `Viber:WebhookUrl`, …) are read from `Tenants:<tenantId>:<key>`, with no shared fallback (the Meta app keys too, TEN-009); the Telegram and Viber webhooks are served as `/webhooks/{tenantId}/telegram` and `/webhooks/{tenantId}/viber`, and the WhatsApp and Instagram webhooks as the shared `/webhooks/meta/whatsapp` and `/webhooks/meta/instagram` ([meta.md](meta.md), [TEN-040..043](../tenancy/spec.md)).

### Simulator

- **CHN-020** When `Simulator:Enabled` (global, for all tenants) is true, the system shall accept customer messages via `POST /api/t/{tenantId}/simulator/messages` and treat them exactly like that tenant's channel messages; otherwise that route returns 404.
- **CHN-021** Simulator replies shall be logged instead of delivered and reported as sent.

## Acceptance criteria

- **CHN-001.a** Given a Telegram text message, then the `InboundMessage` has channel `Telegram`, the chat id, text and a UTC sent time.
- **CHN-003.a** Given `Tenants:bags:Telegram:BotToken` set and no `Tenants:perfume:Telegram:BotToken`, then `POST /webhooks/perfume/telegram` returns 404 and `POST /webhooks/bags/telegram` with `bags`'s secret returns 200.
- **CHN-020.a** Given the simulator is disabled, then `POST /api/t/perfume/simulator/messages` returns 404.

## Interfaces

- Config: `Simulator:Enabled` (global).
- `POST /api/t/{tenantId}/simulator/messages` — `{ customerName, text, chatId? }` → 202 `{ chatId, messageId }`. Development only, so not part of `../api/openapi.json`.

## Traceability

| Req | Code | Tests |
| --- | --- | --- |
| CHN-001, CHN-002 | `Core/Integrations/ChannelContracts.cs` | `TelegramTests.Maps_private_text_message` |
| CHN-003 | `Core/Tenancy/TenantOptions.cs`, `Integrations/DependencyInjection.cs`, `Api/Controllers/WebhooksController.cs`, `Api/Controllers/MetaWebhooksController.cs` | `TenantChannelTests.A_tenant_without_telegram_has_no_telegram_webhook` |
| CHN-020, CHN-021 | `Integrations/Simulator/SimulatorChannel.cs`, `Api/Controllers/SimulatorController.cs` | `RoutingTests.Simulator_endpoint_is_absent_when_disabled`, TC-CHN-012 (manual) |
