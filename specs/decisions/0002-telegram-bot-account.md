# 0002 — Telegram bot instead of a user account

- Status: accepted (supersedes the initial "user account via MTProto" choice); long polling superseded by
  [0012](0012-telegram-webhook-only.md)
- Date: 2026-11

## Context

Reading a person's Telegram account (MTProto, e.g. WTelegramClient) sees every chat but violates the spirit of
the Telegram ToS for automation, risks account bans and needs session secrets.

## Decision

Use an official bot via the Bot API (Telegram.Bot), with long polling for development and webhooks for production.

## Consequences

- Customers must start the chat with the bot; it can't see the company's personal chats.
- Stable, documented API; secret token on webhooks.
- Telegram Business (`business_message`) remains an option to reply on behalf of a business account.
