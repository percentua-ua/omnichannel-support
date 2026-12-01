---
title: Instagram channel
prefix: CHN
status: implemented
version: 2
---

# Instagram channel

Instagram Direct messages of a professional (business or creator) account via the Instagram API (Unified login or Facebook login; Instagram login also works with `Instagram:GraphHost = graph.instagram.com`, CHN-028).
Webhooks follow [Meta webhooks](meta.md); the 24-hour rule and the human agent tag follow [Reply window](reply-window.md).
Ids continue the `CHN` range (040–049).

## Requirements

- **CHN-040** When a webhook with `object: instagram` contains `entry[].messaging[]` events with a `message` for the configured `Instagram:AccountId`, the system shall ingest them; echoes of our own messages (`is_echo`), deleted messages (`is_deleted`), reads, reactions and events for other accounts shall be ignored.
- **CHN-041** The external message id shall be the `mid`; the chat id and sender id shall be the sender's Instagram-scoped id (IGSID). Sent time is `timestamp` (Unix milliseconds) in UTC.
- **CHN-042** The sender's display name and username shall be looked up with `GET /{IGSID}?fields=name,username` and cached for 24 hours; if the lookup fails, the IGSID is used as the name and the message is still ingested. The chat title is the name, else `@username`, else the IGSID.
- **CHN-043** Message content shall map as: `text` → text; each `attachments[]` item → an attachment with its type (`image`, `video`, `audio`, `file`, `share`, `story_mention`, `reel`, …) and its payload URL as the file reference; `postback` events (ice breakers) → their title as the text. Files are not downloaded.
- **CHN-044** Replies shall be sent with `POST /{Instagram:AccountId}/messages` `{ recipient: { id }, message: { text } }`; texts longer than 1000 characters shall be split as in CHN-017. When the reply window is `HumanAgent` (CHN-060), the request shall add `messaging_type: MESSAGE_TAG` and `tag: HUMAN_AGENT`. The external id of a sent message is the returned `message_id`.
- **CHN-045** A send error saying the message is outside the allowed window, or that the user can't be messaged, shall be a permanent failure (CHN-064).

## Acceptance criteria

- **CHN-040.a** Given a `message` event with `is_echo: true`, then nothing is stored.
- **CHN-041.a** Given `mid` `aWdfZ...` and `timestamp` `1795600000000`, then the external id is `aWdfZ...` and the sent time is `2026-11-25T09:46:40Z`.
- **CHN-042.a** Given the profile lookup fails with 400, then the message is stored with the IGSID as the sender name.
- **CHN-043.a** Given a message with one `image` attachment and no text, then one `image` attachment with the URL is recorded.
- **CHN-044.a** Given the last customer message was 3 days ago, when a reply is sent, then the request has `tag: HUMAN_AGENT`.
- **CHN-044.b** Given the last customer message was 2 hours ago, then the request has no tag.

## Interfaces

- Config: `Instagram:AccessToken`, `Instagram:AccountId`, `Instagram:GraphHost` (default `graph.facebook.com`). The channel is enabled when token and account id are set.
  - Unified login (newer apps): a system-user token from the app's *API setup with Unified login* with `instagram_basic` and `instagram_manage_messages`; the account must allow *Connected tools → Allow access to messages*.
  - Instagram login (older apps): a long-lived Instagram user token with `instagram_business_basic` and `instagram_business_manage_messages`, with `GraphHost = graph.instagram.com`.
- Webhook fields to subscribe in the Meta app: `messages`, `messaging_postbacks`.

## Traceability

| Req | Code | Tests |
| --- | --- | --- |
| CHN-040, CHN-041, CHN-043 | `Integrations/Instagram/InstagramWebhookMapper.cs` | `InstagramTests` |
| CHN-042 | `Integrations/Instagram/InstagramProfiles.cs`, `InstagramWebhookMapper.WithProfile`, `InstagramWebhookProcessor.cs` | `InstagramTests` |
| CHN-044 | `Integrations/Instagram/InstagramChannelAdapter.cs` | `InstagramTests` |
| CHN-045 | `Integrations/Instagram/InstagramClient.cs` (`IsPermanent`) | `InstagramTests` |

## Open questions

- The `HUMAN_AGENT` tag needs Meta's *Human Agent* permission (app review). Until granted, replies after 24 hours fail.
- Long-lived Instagram-login tokens expire after 60 days; refreshing them (`GET /refresh_access_token`) is manual for now. System-user tokens don't expire.
- Attachment URLs from Instagram's CDN expire, so old attachments can't be opened.
