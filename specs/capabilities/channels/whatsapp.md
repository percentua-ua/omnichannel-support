---
title: WhatsApp channel
prefix: CHN
status: implemented
version: 1
---

# WhatsApp channel

WhatsApp Business Platform via Meta's Cloud API (no third-party provider). Webhooks follow [Meta webhooks](meta.md);
the 24-hour rule and templates follow [Reply window](reply-window.md). Ids continue the `CHN` range (030–039).

## Requirements

- **CHN-030** When a webhook change with `field: messages` contains `messages[]` for the configured `WhatsApp:PhoneNumberId`, the system shall ingest each message; `statuses[]`, `reaction` messages and changes for other phone numbers shall be ignored.
- **CHN-031** The external message id shall be the `wamid`; the chat id and sender id shall be the customer's `wa_id`; the display name and chat title shall be `contacts[].profile.name`, falling back to `+<wa_id>`. Sent time is `timestamp` (Unix seconds) in UTC.
- **CHN-032** Message types shall map as: `text` → text; `image`, `video`, `audio`, `document`, `sticker` → one attachment with type, media id, mime type and file name (documents), with `caption` as the text; `button` and `interactive` replies → their title as the text; any other type → an attachment of that type with no file. Media files are not downloaded.
- **CHN-033** Replies shall be sent with `POST /{PhoneNumberId}/messages` as `type: text` with `preview_url: false`; texts longer than 4096 characters shall be split as in CHN-017. The external id of a sent message is the returned `messages[0].id`.
- **CHN-034** The system shall list the WhatsApp Business Account's approved message templates (`GET /{WhatsApp:BusinessAccountId}/message_templates?status=APPROVED`) with name, language, body text and number of body parameters, cached for 10 minutes.
- **CHN-035** Template replies (CHN-065) shall be sent as `type: template` with the template name, language code and the body parameters as `text` parameters, in order.
- **CHN-036** A send error from the Graph API with code `131047` (re-engagement required, i.e. outside the 24-hour window) or `131026` (recipient can't receive messages) shall be a permanent failure (CHN-064).

## Acceptance criteria

- **CHN-030.a** Given a webhook with only `statuses[]`, then nothing is stored.
- **CHN-031.a** Given a text message `wamid.X` from `wa_id 380501112233` with profile name `Olena`, then the external id is `wamid.X`, the chat id is `380501112233` and the title is `Olena`.
- **CHN-032.a** Given an `image` message with caption `broken bottle`, then one `image` attachment with the media id is recorded and the text is `broken bottle`.
- **CHN-032.b** Given a `location` message, then one `location` attachment without a file id is recorded and the preview is `[location]`.
- **CHN-033.a** Given a reply of 5000 characters, then 2 text messages are sent.
- **CHN-035.a** Given template `order_update` (language `uk`) with parameters `["Olena", "#1042"]`, then the request body has `type: template`, `template.name: order_update`, `template.language.code: uk` and two body `text` parameters in that order.
- **CHN-036.a** Given the Graph API answers error code `131047`, then the message is `Failed` after one attempt.

## Interfaces

- Config: `WhatsApp:AccessToken` (system user token), `WhatsApp:PhoneNumberId`, `WhatsApp:BusinessAccountId`. The channel is enabled when all three are set.
- Webhook fields to subscribe in the Meta app: `messages`.
- `GET /api/channels/whatsapp/templates` → `WhatsAppTemplateDto[]` `{ name, language, body, parameterCount }`.

## Traceability

| Req | Code | Tests |
| --- | --- | --- |
| CHN-030..032 | `Integrations/WhatsApp/WhatsAppWebhookMapper.cs` | `WhatsAppTests`, `ChannelReplyTests.Location_message_is_previewed_by_its_type` |
| CHN-033, CHN-035 | `Integrations/WhatsApp/WhatsAppChannelAdapter.cs`, `Common/Helpers/MessageSplitter.cs` | `WhatsAppTests` |
| CHN-034 | `Integrations/WhatsApp/WhatsAppTemplateCatalog.cs`, `WhatsAppClient.ListApprovedTemplatesAsync`, `Api/Controllers/InboxController.cs` | `ChannelReplyTests.Template_is_queued_with_the_rendered_body_in_any_window`, TC-CHN-025 (manual) |
| CHN-036 | `Integrations/WhatsApp/WhatsAppClient.cs` | `WhatsAppTests`, `ChannelReplyTests.Re_engagement_error_from_whatsapp_fails_after_one_attempt` |

## Open questions

- Show delivery and read receipts from `statuses[]` in the UI (needs a new message field).
- Download media to show images inline (needs file storage, currently out of scope).
