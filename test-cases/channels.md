# Channels

### TC-CHN-001 — Telegram text message is normalized
- **Refs:** CHN-001, CHN-011
- **Level:** unit · **Type:** functional · **Priority:** high
- **Automation:** automated — `TelegramTests.Maps_private_text_message`

**Steps:** Map a private text message (chat 123456, message 77).
**Expected:** Channel `Telegram`, external id `123456:77`, sender name and username, UTC time.

### TC-CHN-002 — Photo with caption keeps the largest size
- **Refs:** CHN-012
- **Level:** unit · **Type:** functional · **Priority:** medium
- **Automation:** automated — `TelegramTests.Maps_photo_caption_and_largest_photo`

**Steps:** Map a photo message with two sizes and a caption.
**Expected:** One `photo` attachment with the larger file id; the caption is the text.

### TC-CHN-003 — Edits and bot messages are ignored
- **Refs:** CHN-010
- **Level:** unit · **Type:** functional · **Priority:** high
- **Automation:** automated — `TelegramTests.Ignores_updates_without_customer_message`

**Steps:** Map an `edited_message` update and a message from a bot.
**Expected:** Both map to nothing.

### TC-CHN-004 — Long replies are split under 4096 characters
- **Refs:** CHN-017
- **Level:** unit · **Type:** functional · **Priority:** medium
- **Automation:** automated — `TelegramTests.Splits_long_replies_under_telegram_limit`

**Steps:** Split a 9002-character text with line breaks every 3000 characters.
**Expected:** 3 parts, each ≤ 4096 characters, no text lost.

### TC-CHN-005 — Webhook returns 404 when Telegram is not configured
- **Refs:** CHN-016
- **Level:** api · **Type:** security · **Priority:** medium
- **Automation:** automated — `TelegramWebhookTests.Returns_404_when_telegram_is_not_configured`

**Steps:** No `Tenants:perfume:Telegram:BotToken`; POST to `/webhooks/perfume/telegram`.
**Expected:** 404.

### TC-CHN-006 — Webhook rejects a missing or wrong secret
- **Refs:** CHN-016
- **Level:** api · **Type:** security · **Priority:** high
- **Automation:** automated — `TelegramWebhookTests.Returns_401_for_missing_or_wrong_secret`

**Steps:** Bot configured; POST without the secret header, then with a wrong one.
**Expected:** 401 both times.

### TC-CHN-007 — Webhook rejects an unparseable body
- **Refs:** CHN-016
- **Level:** api · **Type:** functional · **Priority:** medium
- **Automation:** automated — `TelegramWebhookTests.Returns_400_for_unparseable_body`

**Steps:** Bot configured, correct secret, body `not json`.
**Expected:** 400.

### TC-CHN-008 — Real bot: message in, reply out
- **Refs:** CHN-002, CHN-015
- **Level:** manual · **Type:** smoke · **Priority:** high
- **Automation:** manual

**Steps:** Start the tunnel; configure `Tenants:bags:Telegram:BotToken` and `…:WebhookUrl` (tunnel address + `/webhooks/bags/telegram`); the webhook secret is derived from the token (CHN-015); start the API. Write to the bot from a phone. Approve or send a reply.
**Expected:** The conversation appears in the inbox; the reply arrives in Telegram; message status `Sent`.

### ~~TC-CHN-009~~ — Only one instance polls Telegram

*Removed: Telegram long polling was dropped (ADR 0012).*

### TC-CHN-010 — Webhook is registered at startup
- **Refs:** CHN-015
- **Level:** manual · **Type:** functional · **Priority:** medium
- **Automation:** manual

**Steps:** Bot token and public URL (or tunnel) configured; start the app; call `getWebhookInfo` for the bot; send the bot a message; then POST to the webhook with a wrong `X-Telegram-Bot-Api-Secret-Token`.
**Expected:** The URL is registered; updates arrive via `/webhooks/bags/telegram` (Telegram sends the derived secret); the forged POST is 401 and logs one warning without the payload.

### TC-CHN-011 — Simulator endpoint is absent when disabled
- **Refs:** CHN-020
- **Level:** api · **Type:** security · **Priority:** medium
- **Automation:** automated — `RoutingTests.Simulator_endpoint_is_absent_when_disabled`

**Steps:** Default configuration; POST to `/api/t/perfume/simulator/messages`.
**Expected:** 404.

### TC-CHN-012 — Simulated customer conversation
- **Refs:** CHN-020, CHN-021
- **Level:** manual · **Type:** smoke · **Priority:** high
- **Automation:** manual

**Steps:** Development environment; `samples/perfume-shop/simulate.ps1 -Only 1`; approve the draft.
**Expected:** The conversation appears; the approved reply is logged by the simulator and marked `Sent`.

## Meta webhooks

### TC-CHN-013 — Meta verification echoes the challenge
- **Refs:** CHN-025
- **Level:** api · **Type:** functional · **Priority:** high
- **Automation:** automated — `MetaWebhookTests.Verification_echoes_the_challenge_for_any_tenants_token`

**Steps:** `perfume` verify token `abc`, `bags` `bags-verify`; `GET /webhooks/meta/instagram?hub.mode=subscribe&hub.verify_token=abc&hub.challenge=42`, then with `bags-verify`.
**Expected:** 200 with body `42` for both.

### TC-CHN-014 — Meta verification with a wrong token is forbidden
- **Refs:** CHN-025
- **Level:** api · **Type:** security · **Priority:** high
- **Automation:** automated — `MetaWebhookTests.Verification_with_a_wrong_token_is_forbidden`

**Steps:** Verify token `abc`; the same request with `hub.verify_token=xyz`.
**Expected:** 403.

### TC-CHN-015 — Meta webhook is absent when the channel isn't configured
- **Refs:** CHN-025, CHN-026
- **Level:** api · **Type:** security · **Priority:** medium
- **Automation:** automated — `MetaWebhookTests.Disabled_channel_has_no_webhook`

**Steps:** Default configuration; call the WhatsApp verification URL.
**Expected:** 404.

### TC-CHN-016 — Meta webhook rejects a wrong signature
- **Refs:** CHN-026
- **Level:** api · **Type:** security · **Priority:** high
- **Automation:** automated — `MetaWebhookTests.Body_signed_with_another_secret_is_rejected`

**Steps:** POST to `/webhooks/meta/instagram` with `X-Hub-Signature-256` computed with another secret.
**Expected:** 401; nothing stored.

### TC-CHN-017 — Meta webhook rejects a signed body that isn't JSON
- **Refs:** CHN-026
- **Level:** api · **Type:** functional · **Priority:** medium
- **Automation:** automated — `MetaWebhookTests.Signed_body_that_is_not_json_is_a_bad_request`

**Steps:** POST `not json` to `/webhooks/meta/whatsapp`, correctly signed.
**Expected:** 400.

### TC-CHN-018 — Every message of a webhook call is stored
- **Refs:** CHN-027
- **Level:** integration · **Type:** functional · **Priority:** high
- **Automation:** automated — `ChannelReplyTests.One_webhook_with_two_messages_stores_both`

**Steps:** Process one WhatsApp webhook with 2 messages from the same customer.
**Expected:** 2 messages in one conversation.

### TC-CHN-019 — Graph API base URLs and access tokens
- **Refs:** CHN-028
- **Level:** unit · **Type:** functional · **Priority:** medium
- **Automation:** automated — `MetaGraphClientTests.WhatsApp_posts_to_the_facebook_graph_with_the_bearer_token`

**Steps:** Send a WhatsApp and an Instagram reply through the registered clients with a stubbed HTTP handler.
**Expected:** `https://graph.facebook.com/v24.0/{PhoneNumberId}/messages` and `https://graph.facebook.com/v24.0/{AccountId}/messages`, each with its channel's Bearer token.

### TC-CHN-052 — Instagram Graph host is configurable
- **Refs:** CHN-028
- **Level:** unit · **Type:** functional · **Priority:** medium
- **Automation:** automated — `MetaGraphClientTests.Instagram_uses_the_configured_graph_host`

**Steps:** Set `Instagram:GraphHost = graph.instagram.com`; send an Instagram reply with a stubbed HTTP handler.
**Expected:** The request goes to `https://graph.instagram.com/v24.0/{AccountId}/messages`.

## WhatsApp

### TC-CHN-020 — Status updates and other phone numbers are ignored
- **Refs:** CHN-030
- **Level:** unit · **Type:** functional · **Priority:** high
- **Automation:** automated — `WhatsAppTests.Status_updates_and_other_phone_numbers_are_ignored`

**Steps:** Map a webhook with only `statuses[]`, and one for another `phone_number_id`.
**Expected:** Nothing to ingest.

### TC-CHN-021 — WhatsApp text message is normalized
- **Refs:** CHN-031
- **Level:** unit · **Type:** functional · **Priority:** high
- **Automation:** automated — `WhatsAppTests.Text_message_uses_wamid_wa_id_and_profile_name`

**Steps:** Map text message `wamid.X` from `wa_id 380501112233` with profile name `Olena`.
**Expected:** External id `wamid.X`, chat id `380501112233`, title `Olena`, UTC time from `timestamp`.

### TC-CHN-022 — Media captions and other message types
- **Refs:** CHN-032
- **Level:** unit · **Type:** functional · **Priority:** medium
- **Automation:** automated — `WhatsAppTests.Image_caption_becomes_text_and_unknown_types_become_attachments`

**Steps:** Map an `image` with caption `broken bottle`, a `location` and a `reaction`.
**Expected:** Image attachment with the media id and the caption as text; a `location` attachment without a file; the reaction is skipped.

### TC-CHN-023 — Location message is previewed by its type
- **Refs:** CHN-032
- **Level:** integration · **Type:** functional · **Priority:** low
- **Automation:** automated — `ChannelReplyTests.Location_message_is_previewed_by_its_type`

**Steps:** Process a webhook with a `location` message and no contact profile.
**Expected:** Conversation preview `[location]`, title `+380501112233`.

### TC-CHN-024 — Long WhatsApp replies are split
- **Refs:** CHN-033
- **Level:** unit · **Type:** functional · **Priority:** medium
- **Automation:** automated — `WhatsAppTests.Long_replies_are_split_into_text_messages`

**Steps:** Build the requests for a 5000-character reply.
**Expected:** 2 `type: text` requests with `preview_url: false`.

### TC-CHN-025 — Approved templates are listed
- **Refs:** CHN-034
- **Level:** manual · **Type:** smoke · **Priority:** medium
- **Automation:** manual

**Steps:** Configure a WhatsApp Business Account with an approved and a pending template; `GET /api/channels/whatsapp/templates`.
**Expected:** Only the approved template, with its body and parameter count.

### TC-CHN-026 — Template request body
- **Refs:** CHN-035
- **Level:** unit · **Type:** functional · **Priority:** high
- **Automation:** automated — `WhatsAppTests.Template_request_has_name_language_and_body_parameters_in_order`

**Steps:** Build the request for template `order_update` (`uk`) with `["Olena", "#1042"]`.
**Expected:** `type: template`, name, `language.code: uk`, two body `text` parameters in order.

### TC-CHN-027 — Re-engagement error fails the message right away
- **Refs:** CHN-036, CHN-064
- **Level:** integration · **Type:** functional · **Priority:** high
- **Automation:** automated — `ChannelReplyTests.Re_engagement_error_from_whatsapp_fails_after_one_attempt`

**Steps:** Queue a WhatsApp reply; the Graph API answers error code `131047`; run the job.
**Expected:** Message `Failed`, job `Dead` after one attempt, no retry.

### TC-CHN-028 — Real WhatsApp number: message in, reply out
- **Refs:** CHN-025, CHN-030, CHN-033
- **Level:** manual · **Type:** smoke · **Priority:** high
- **Automation:** manual

**Steps:** Configure `Meta:*` and `WhatsApp:*`, subscribe the webhook in the Meta app, write from a phone, reply from the inbox.
**Expected:** The conversation appears with the profile name; the reply arrives; message status `Sent`.

## Instagram

### TC-CHN-029 — Echoes and deleted messages are ignored
- **Refs:** CHN-040
- **Level:** unit · **Type:** functional · **Priority:** high
- **Automation:** automated — `InstagramTests.Echoes_and_deleted_messages_are_ignored`

**Steps:** Map a message event with `is_echo: true`, and one with `is_deleted: true`.
**Expected:** Nothing to ingest.

### TC-CHN-030 — Instagram message is normalized
- **Refs:** CHN-041
- **Level:** unit · **Type:** functional · **Priority:** high
- **Automation:** automated — `InstagramTests.Message_uses_mid_igsid_and_millisecond_timestamp`

**Steps:** Map `mid` `aWdfZ` with `timestamp` `1795600000000`.
**Expected:** External id `aWdfZ`, chat id the IGSID, sent `2026-11-25T09:46:40Z`.

### TC-CHN-031 — Failed profile lookup keeps the IGSID
- **Refs:** CHN-042
- **Level:** unit · **Type:** functional · **Priority:** medium
- **Automation:** automated — `InstagramTests.Failed_profile_lookup_keeps_the_igsid_as_name`

**Steps:** The profile lookup answers 400.
**Expected:** The message is kept with the IGSID as sender name and chat title.

### TC-CHN-032 — Attachment without text
- **Refs:** CHN-043
- **Level:** unit · **Type:** functional · **Priority:** medium
- **Automation:** automated — `InstagramTests.Attachment_without_text_is_recorded_with_its_url`

**Steps:** Map a message with one `image` attachment and no text.
**Expected:** One `image` attachment with the payload URL.

### TC-CHN-033 — Human agent tag after 24 hours
- **Refs:** CHN-044
- **Level:** unit · **Type:** functional · **Priority:** high
- **Automation:** automated — `InstagramTests.Human_agent_window_adds_the_tag`

**Steps:** Build the request for a reply in the `HumanAgent` window (last customer message 3 days ago).
**Expected:** `messaging_type: MESSAGE_TAG`, `tag: HUMAN_AGENT`.

### TC-CHN-034 — No tag inside 24 hours; long replies split
- **Refs:** CHN-044
- **Level:** unit · **Type:** functional · **Priority:** medium
- **Automation:** automated — `InstagramTests.Open_window_has_no_tag_and_long_texts_are_split`

**Steps:** Build the requests for a 1201-character reply in the `Open` window.
**Expected:** 2 requests without a tag.

### TC-CHN-035 — Window and unavailable-user errors are permanent
- **Refs:** CHN-045
- **Level:** unit · **Type:** functional · **Priority:** medium
- **Automation:** automated — `InstagramTests.Window_and_unavailable_errors_are_permanent`

**Steps:** Classify code 10 / subcode 2018278, code 551 and code 2.
**Expected:** Permanent, permanent, retried.

### TC-CHN-036 — Real Instagram account: message in, reply out
- **Refs:** CHN-040, CHN-042, CHN-044
- **Level:** manual · **Type:** smoke · **Priority:** high
- **Automation:** manual
- **Last run:** 2026-11-30 — passed (Unified-login system-user token; DM received through the webhook, approved
  reply delivered and marked `Sent` after one transient TLS retry)

**Steps:** Configure `Meta:*` and `Instagram:*`, subscribe the `messages` field, send a DM from another account, reply from the inbox.
**Expected:** The conversation shows the sender's name; the reply arrives; message status `Sent`.

## Viber

### TC-CHN-037 — Viber webhook rejects a wrong signature
- **Refs:** CHN-050
- **Level:** api · **Type:** security · **Priority:** high
- **Automation:** automated — `ViberWebhookTests.Body_signed_with_another_token_is_rejected`

**Steps:** POST a message callback signed with another token.
**Expected:** 401; nothing stored.

### TC-CHN-038 — Viber `webhook` event is acknowledged
- **Refs:** CHN-051
- **Level:** api · **Type:** functional · **Priority:** medium
- **Automation:** automated — `ViberWebhookTests.Webhook_event_is_acknowledged_without_storing`

**Steps:** POST a correctly signed `webhook` event.
**Expected:** 200; nothing stored.

### TC-CHN-039 — Viber message is normalized
- **Refs:** CHN-052
- **Level:** unit · **Type:** functional · **Priority:** high
- **Automation:** automated — `ViberTests.Message_uses_message_token_sender_id_and_name`

**Steps:** Map a `message` event with `message_token` `5741311803571721087` from `01234567890A=` named `Taras`.
**Expected:** External id `5741311803571721087`, chat id `01234567890A=`, title `Taras`.

### TC-CHN-040 — Viber picture caption
- **Refs:** CHN-053
- **Level:** unit · **Type:** functional · **Priority:** medium
- **Automation:** automated — `ViberTests.Picture_text_becomes_the_caption`

**Steps:** Map a `picture` message with text `label`.
**Expected:** One `picture` attachment with the media URL; text `label`.

### TC-CHN-041 — Viber webhook is registered at startup
- **Refs:** CHN-054
- **Level:** manual · **Type:** functional · **Priority:** medium
- **Automation:** manual

**Steps:** Set `Viber:AuthToken` and a public `Viber:WebhookUrl`; start the app; check the log and send a message to the bot.
**Expected:** `set_webhook` succeeds after startup; the message arrives via `/webhooks/viber`.

### TC-CHN-042 — Viber reply carries the token and sender name
- **Refs:** CHN-055
- **Level:** unit · **Type:** functional · **Priority:** high
- **Automation:** automated — `ViberTests.Reply_carries_the_auth_token_and_sender_name`

**Steps:** Send a reply through the registered adapter with a stubbed HTTP handler.
**Expected:** `X-Viber-Auth-Token` header, `sender.name` from config, external id from `message_token`.

### TC-CHN-043 — Receiver not subscribed fails the message right away
- **Refs:** CHN-056, CHN-064
- **Level:** integration · **Type:** functional · **Priority:** high
- **Automation:** automated — `ChannelReplyTests.Viber_receiver_not_subscribed_fails_after_one_attempt`

**Steps:** Queue a Viber reply; Viber answers `status` 6; run the job.
**Expected:** Message `Failed` with `notSubscribed` after one attempt.

## Reply window and templates

### TC-CHN-044 — Reply window per channel
- **Refs:** CHN-060
- **Level:** unit · **Type:** functional · **Priority:** high
- **Automation:** automated — `ReplyWindowTests.WhatsApp_after_24_hours_allows_only_templates`

**Steps:** Compute the window for WhatsApp 25 h, Instagram 2 days, Instagram 8 days and Telegram 30 days after the last customer message.
**Expected:** `TemplateOnly`, `HumanAgent` (ends 7 days after the message), `Closed`, `Open`.

### TC-CHN-045 — Conversation carries its reply window
- **Refs:** CHN-061
- **Level:** unit · **Type:** functional · **Priority:** medium
- **Automation:** automated — `ConversationDtoTests.Conversation_carries_its_reply_window`

**Steps:** Map an Instagram conversation whose last customer message was 2 days ago.
**Expected:** `replyWindow` `{ state: HumanAgent, endsAt: +5 days }`.

### TC-CHN-046 — Manual reply outside the WhatsApp window is rejected
- **Refs:** CHN-062
- **Level:** integration · **Type:** functional · **Priority:** high
- **Automation:** automated — `ChannelReplyTests.Manual_reply_outside_the_whatsapp_window_is_rejected`

**Steps:** WhatsApp conversation, last customer message 25 h ago; send a manual reply.
**Expected:** Window closed (409); no message or job created.

### TC-CHN-047 — Draft approval outside the window keeps the draft
- **Refs:** CHN-062
- **Level:** integration · **Type:** functional · **Priority:** high
- **Automation:** automated — `ChannelReplyTests.Draft_approval_outside_the_whatsapp_window_leaves_the_draft_pending`

**Steps:** Pending draft in a `TemplateOnly` conversation; approve it.
**Expected:** Window closed (409); the draft is still `Pending`.

### TC-CHN-048 — Window that closed before sending fails the message
- **Refs:** CHN-063, CHN-064
- **Level:** integration · **Type:** functional · **Priority:** high
- **Automation:** automated — `ChannelReplyTests.Reply_whose_window_closed_before_sending_fails_after_one_attempt`

**Steps:** Queue a WhatsApp reply 23 h after the customer's message; advance the clock 2 h; run the job.
**Expected:** Message `Failed` with "The messaging window closed before the message was sent."; job `Dead` after 1 attempt.

### TC-CHN-049 — Template is queued with the rendered body
- **Refs:** CHN-034, CHN-065
- **Level:** integration · **Type:** functional · **Priority:** high
- **Automation:** automated — `ChannelReplyTests.Template_is_queued_with_the_rendered_body_in_any_window`

**Steps:** Approved template `order_update` (`Hi {{1}}, order {{2}} is on its way`); conversation 3 days old; send with `["Olena", "#1042"]`; run the job.
**Expected:** `Pending` message `Hi Olena, order #1042 is on its way` with the template stored and a `send_reply` job; then `Sent`.

### TC-CHN-050 — Template for a non-WhatsApp conversation is rejected
- **Refs:** CHN-066
- **Level:** integration · **Type:** functional · **Priority:** medium
- **Automation:** automated — `ChannelReplyTests.Template_for_a_non_whatsapp_conversation_is_rejected`

**Steps:** Send a template to an Instagram conversation.
**Expected:** Invalid template (400).

### TC-CHN-051 — Template with the wrong number of parameters is rejected
- **Refs:** CHN-066
- **Level:** integration · **Type:** functional · **Priority:** medium
- **Automation:** automated — `ChannelReplyTests.Template_with_the_wrong_number_of_parameters_is_rejected`

**Steps:** Send `order_update` (2 parameters) with 1 parameter.
**Expected:** Invalid template (400); no job.

### TC-CHN-053 — Channel keys and webhooks are per tenant
- **Refs:** CHN-003
- **Level:** api · **Type:** functional · **Priority:** high
- **Automation:** automated — `TenantChannelTests.A_tenant_without_telegram_has_no_telegram_webhook`

**Steps:** Set Telegram only under `Tenants:bags` (invented token and secret); post an update without a message to `/webhooks/perfume/telegram` and, with `bags`'s secret, to `/webhooks/bags/telegram`.
**Expected:** 404, then 200.

### TC-CHN-054 — Shared Meta webhook routes entries to their tenants
- **Refs:** CHN-029, CHN-026
- **Level:** api · **Type:** security · **Priority:** high
- **Automation:** automated — `MetaWebhookTests.Each_entry_is_checked_with_the_secret_of_the_tenant_it_is_routed_to`

**Steps:** Instagram account `17841400000000001` and app secret A for `perfume`, `17841400000000002` and secret B for `bags`
(invented); post an entry for each tenant signed with its own secret; `bags`'s entry signed with A; one payload with both entries signed with A.
**Expected:** 200, 200, 401, 401. The split per recipient is `MetaWebhookRouterTests`; storing each part in its tenant's
database is not checked end to end (the API tests have no database).

### TC-CHN-055 — Meta entries for unknown accounts are ignored with one warning
- **Refs:** CHN-024
- **Level:** api · **Type:** functional · **Priority:** medium
- **Automation:** automated — `MetaWebhookTests.An_entry_for_no_tenant_is_ignored_with_200_and_one_masked_warning`

**Steps:** Post an Instagram payload with entries for accounts `17841499999999999`, `17841499999999998` and
`17841499999999997` (invented), signed with `perfume`'s app secret.
**Expected:** 200; nothing stored in any tenant; exactly one warning, with the count 3 and only `9999` of the first id
(masking: `MetaWebhookRouterTests`).

### TC-CHN-056 — Unsigned Meta deliveries can't probe recipient ids
- **Refs:** CHN-024, CHN-026
- **Level:** api · **Type:** security · **Priority:** high
- **Automation:** automated — `MetaWebhookTests.A_delivery_without_a_valid_signature_is_rejected_before_routing`

**Steps:** Post an Instagram entry for an unknown account and one for `perfume`'s account, both signed with a secret of
no tenant; post `not json` to the WhatsApp webhook without a signature.
**Expected:** 401 for all three: the answer doesn't depend on whether the recipient is ours, and nothing is parsed or logged.

### TC-CHN-057 — Telegram webhook secret is derived from the bot token
- **Refs:** CHN-015
- **Level:** unit · **Type:** security · **Priority:** high
- **Automation:** automated — `TelegramWebhookSecretTests.The_webhook_is_registered_with_the_derived_secret_token`

**Steps:** Bot token `123456:INVENTED-TOKEN`; start the webhook registrar against a stub Bot API; also read the secret for another token and without a token (`TelegramWebhookSecretTests.The_secret_is_the_sha256_of_the_bot_token`, `…Without_a_bot_there_is_no_secret`).
**Expected:** `setWebhook` carries `secret_token` = lowercase hex SHA-256 of the bot token (64 characters of `[0-9a-f]`), different per token and not containing it; no token, no secret.

### TC-CHN-058 — Telegram endpoint accepts only the derived secret
- **Refs:** CHN-015, CHN-016
- **Level:** api · **Type:** security · **Priority:** high
- **Automation:** automated — `TelegramWebhookTests.Only_the_sha256_of_the_bot_token_passes_the_secret_check`, `TelegramWebhookTests.Returns_401_for_missing_or_wrong_secret`, `TelegramWebhookTests.A_webhook_secret_left_in_the_configuration_is_ignored`

**Steps:** Bot configured; POST (body `not json`) with no header, an empty header, a wrong secret, the bot token as header, then the derived secret; then with a left-over `Tenants:bags:Telegram:WebhookSecret`, POST with that value and with the derived secret.
**Expected:** 401, 401, 401, 401, then 400 (past the secret check); with the left-over key the app starts, its value is 401 and the derived secret 400.

### TC-CHN-059 — Rejected Telegram update is logged without payload or secret
- **Refs:** CHN-016
- **Level:** api · **Type:** security · **Priority:** medium
- **Automation:** automated — `TelegramWebhookTests.A_rejected_update_logs_a_warning_without_the_payload_or_the_secret`

**Steps:** POST an update with invented customer text and a guessed secret.
**Expected:** 401; exactly one warning naming the tenant and the header, without the text or the guessed secret.

### TC-CHN-060 — Viber webhook rejects a missing or empty signature
- **Refs:** CHN-050
- **Level:** api · **Type:** security · **Priority:** high
- **Automation:** automated — `ViberWebhookTests.A_missing_or_empty_signature_is_rejected`

**Steps:** Viber configured; POST a `webhook` event without `X-Viber-Content-Signature`, then with an empty one.
**Expected:** 401 both times.

### TC-CHN-061 — Viber signature covers the raw bytes
- **Refs:** CHN-050
- **Level:** api · **Type:** security · **Priority:** medium
- **Automation:** automated — `ViberWebhookTests.The_signature_covers_the_raw_bytes_not_the_parsed_json`

**Steps:** POST a `webhook` event with extra spaces, signed once as its compact JSON form and once as sent.
**Expected:** 401 for the compact-form signature; 200 for the signature of the bytes sent.

### TC-CHN-062 — Meta webhook rejects a delivery without signature
- **Refs:** CHN-026
- **Level:** api · **Type:** security · **Priority:** high
- **Automation:** automated — `MetaWebhookTests.A_delivery_without_the_signature_header_is_rejected`

**Steps:** POST a valid Instagram body for `perfume`'s account to `/webhooks/meta/instagram` and `/webhooks/meta/whatsapp` with no `X-Hub-Signature-256` header.
**Expected:** 401 both times; nothing stored.
