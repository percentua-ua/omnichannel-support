---
title: Channels
prefix: CHN
status: implemented
version: 3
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

### Simulator

- **CHN-020** When `Simulator:Enabled` is true, the system shall accept customer messages via `POST /api/simulator/messages` and treat them exactly like channel messages.
- **CHN-021** Simulator replies shall be logged instead of delivered and reported as sent.

## Acceptance criteria

- **CHN-001.a** Given a Telegram text message, then the `InboundMessage` has channel `Telegram`, the chat id, text and a UTC sent time.
- **CHN-020.a** Given the simulator is disabled, then `POST /api/simulator/messages` returns 404.

## Interfaces

- Config: `Simulator:Enabled`.
- `POST /api/simulator/messages` — `{ customerName, text, chatId? }` → 202 `{ chatId, messageId }`. Development only, so not part of `../api/openapi.json`.

## Traceability

| Req | Code | Tests |
| --- | --- | --- |
| CHN-001, CHN-002 | `Core/Integrations/ChannelContracts.cs` | `TelegramTests.Maps_private_text_message` |
| CHN-020, CHN-021 | `Integrations/Simulator/SimulatorChannel.cs`, `Api/Endpoints/SimulatorEndpoints.cs` | — |
