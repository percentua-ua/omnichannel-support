# 0012 — Telegram updates by webhook only, locally through a tunnel

- Status: accepted
- Date: 2026-12
- Supersedes: the "long polling for development" part of [0002](0002-telegram-bot-account.md)

## Context

Telegram had two modes: long polling (`getUpdates`) for local development and webhooks for servers. Polling needed
its own worker, a `telegram-poller` lease so only one instance polls, and a `Telegram:Mode` switch. Starting it
deletes the bot's webhook, so running locally with a deployed bot's token silently stopped the deployed bot.
Instagram, WhatsApp and Viber are webhook-only anyway, and local development already reaches them through a
Cloudflare tunnel.

## Decision

Telegram receives updates only by webhook, like the other channels. It is enabled by `Telegram:BotToken`; at every
start the app registers `Telegram:WebhookUrl` with `Telegram:WebhookSecret`. Locally `WebhookUrl` is the tunnel
address plus `/webhooks/telegram`, set through `.env` or user secrets. The polling worker, its lease and
`Telegram:Mode` are removed.

> **Amended 2026-12-08:** `Telegram:WebhookSecret` is no longer a setting. The secret registered as `secret_token`
> and checked in `X-Telegram-Bot-Api-Secret-Token` is the lowercase hex SHA-256 of the bot token (CHN-015), so a
> bot token is all that is needed; a leftover `WebhookSecret` value is ignored.

## Consequences

- One way in for every channel; less code and no Telegram-specific lease.
- Local Telegram testing needs `cloudflared` running; after a tunnel restart, update `Telegram:WebhookUrl` and restart
  the API, which re-registers the webhook.
- Each developer still needs their own test bot: registering a webhook moves the bot's updates to that URL.
- `GET /api/system/status` no longer reports a Telegram mode.
