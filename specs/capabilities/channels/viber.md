---
title: Viber channel
prefix: CHN
status: implemented
version: 2
---

# Viber channel

A Viber bot via the Viber REST Bot API (`https://chatapi.viber.com/pa`). Viber has no reply window.
Ids continue the `CHN` range (050–059).

## Requirements

- **CHN-050** `POST /webhooks/viber` shall return 404 when Viber is not configured, 401 when `X-Viber-Content-Signature` is missing, empty or not the lowercase hex HMAC-SHA256 of the raw request bytes (before any parsing) keyed with the tenant's `Viber:AuthToken` (constant-time compare), with a warning log naming the tenant and the header but not the payload, 400 for an unparseable body, and a non-2xx status when storing fails so Viber redelivers.
- **CHN-051** When the callback event is `message`, the system shall ingest it. The `webhook` event (sent by Viber while registering) shall be answered with 200; `subscribed`, `unsubscribed`, `conversation_started`, `delivered`, `seen` and `failed` shall be ignored.
- **CHN-052** The external message id shall be the `message_token`; the chat id and sender id shall be `sender.id`; the display name and chat title shall be `sender.name`, falling back to `Viber user`. Sent time is `timestamp` (Unix milliseconds) in UTC.
- **CHN-053** Message types shall map as: `text` → text; `picture`, `video`, `file` → one attachment with type, media URL and file name, with `text` as the caption; `sticker` → a `sticker` attachment with the sticker id; `url` → the URL as the text; `contact` and `location` → an attachment of that type with no file.
- **CHN-054** When the application has started accepting requests, the system shall register `Viber:WebhookUrl` with `POST /set_webhook` for the `message` event type. A failed registration shall be logged and retried with backoff; it shall not stop the application.
- **CHN-055** Replies shall be sent with `POST /send_message` `{ receiver, type: "text", text, sender: { name: Viber:SenderName } }` and header `X-Viber-Auth-Token`; texts longer than 7000 characters shall be split as in CHN-017. A response with `status` 0 is success and its `message_token` is the external id.
- **CHN-056** A send response with `status` 6 (receiver not subscribed) shall be a permanent failure (CHN-064); any other non-zero status shall fail with its `status_message` and be retried.

## Acceptance criteria

- **CHN-050.a** Given a body signed with another token, then the response is 401 and nothing is stored.
- **CHN-050.b** Given no `X-Viber-Content-Signature` header, or an empty one, then the response is 401.
- **CHN-050.c** Given a body with extra spaces signed as its compact form, then the response is 401; signed as sent, it is 200.
- **CHN-051.a** Given a `webhook` event, then the response is 200 and nothing is stored.
- **CHN-052.a** Given a `message` event with `message_token` `5741311803571721087` from `sender.id` `01234567890A=` named `Taras`, then the external id is `5741311803571721087`, the chat id is `01234567890A=` and the title is `Taras`.
- **CHN-053.a** Given a `picture` message with text `label`, then one `picture` attachment with the media URL is recorded and the text is `label`.
- **CHN-055.a** Given a reply, then the request carries the auth token header and `sender.name` from config.
- **CHN-056.a** Given Viber answers `status` 6, then the message is `Failed` after one attempt.

## Interfaces

- Config: `Viber:AuthToken`, `Viber:SenderName` (max 28 characters), `Viber:WebhookUrl` (public HTTPS URL ending in `/webhooks/viber`). The channel is enabled when the token is set.

## Traceability

| Req | Code | Tests |
| --- | --- | --- |
| CHN-050, CHN-051 | `Api/Controllers/WebhooksController.cs`, `Api/Controllers/WebhookBody.cs`, `Common/Helpers/WebhookSignature.cs`, `Integrations/Viber/ViberWebhookProcessor.cs` | `ViberWebhookTests`, `WebhookSignatureTests`, `ViberTests` |
| CHN-052, CHN-053 | `Integrations/Viber/ViberEventMapper.cs` | `ViberTests` |
| CHN-054 | `Integrations/Viber/ViberWebhookRegistrar.cs` | TC-CHN-041 (manual) |
| CHN-055, CHN-056 | `Integrations/Viber/ViberChannelAdapter.cs`, `Integrations/Viber/ViberClient.cs` | `ViberTests`, `ChannelReplyTests.Viber_receiver_not_subscribed_fails_after_one_attempt` |

## Open questions

- Since February 2024 Viber requires a commercial agreement (and charges per message) for bots that message users; the API is the same.
- Welcome message on `conversation_started` (Viber allows one before the user subscribes).
