---
name: run-local
description: Start or stop SupportHub locally on Windows - Ollama, the Docker Compose stack, a Cloudflare quick tunnel, and re-pointing the Instagram (Meta) and Telegram webhooks at the new tunnel URL. Use when asked to run/start the app locally, open a tunnel, "update Meta webhook/config", or when DMs stop arriving after a tunnel restart.
---

# Run SupportHub locally

From the repo root, in PowerShell (run in the background; a cold Docker build takes a few minutes):

| Goal | Command |
|---|---|
| Everything: Ollama, compose, tunnel, Meta + Telegram webhooks | `./scripts/dev/start-local.ps1` |
| Local only, no tunnel | `./scripts/dev/start-local.ps1 -NoTunnel` |
| Stop (data kept) | `./scripts/dev/stop-local.ps1` |

Rerunning the start script is also how to renew a dead tunnel: it gets a new URL and re-points the webhooks.

## What it does

1. Starts `ollama serve` if `localhost:11434` is down; pulls `bge-m3` if missing.
2. Starts `cloudflared tunnel --url http://localhost:5080` (log: `.local/cloudflared.log`). The URL is new every start.
3. If `Telegram__BotToken` is set, writes `<tunnel>/webhooks/telegram` to `Telegram__WebhookUrl` in `.env`;
   the API registers it on start.
4. `docker compose up -d --build`, waits for `http://localhost:5080/health`.
5. If `Meta__AppId` is set: waits for `<tunnel>/health`, then `POST graph.facebook.com/v24.0/<AppId>/subscriptions`
   (object `instagram`, callback `<tunnel>/webhooks/instagram`, app token `<AppId>|<AppSecret>`) and prints what Meta saved.

## Config (`.env`, repo root)

`Anthropic__ApiKey`, `Embeddings__Provider=Ollama`, `Instagram__AccessToken`, `Instagram__AccountId`,
`Meta__AppId`, `Meta__AppSecret`, `Meta__VerifyToken`; optional `Telegram__BotToken`, `Telegram__WebhookSecret`.
Never print secret values. Reading `.env` is blocked by the project's deny rules; to check which keys are set, ask
the user to run `(Get-Content .env) -replace '=.*'` and paste the result.

## Troubleshooting

- Meta POST fails with callback verification: `<tunnel>/health` must answer, and `Meta__VerifyToken` must match.
- No tunnel URL: check `.local/cloudflared.log`; if QUIC is blocked set `$env:TUNNEL_TRANSPORT_PROTOCOL='http2'` and rerun.
- DMs still not arriving: Instagram tester / message-control steps in README *Live Instagram*.
- Logs: `docker compose logs -f api`, Grafana `http://localhost:3000`.

The tunnel exposes the API (no login yet) to anyone with the URL - stop it when done.
