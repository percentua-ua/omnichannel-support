---
title: Reply window and templates
prefix: CHN
status: implemented
version: 1
---

# Reply window and templates

WhatsApp and Instagram only allow free-form replies for 24 hours after the customer's last message. After that,
WhatsApp needs a pre-approved template, and Instagram allows replies with the human agent tag for up to 7 days.
Ids continue the `CHN` range (060–069).

## Requirements

- **CHN-060** The system shall derive each conversation's reply window from its channel and `lastInboundAt` at the current time:

  | Channel | Since last customer message | State |
  | --- | --- | --- |
  | WhatsApp | ≤ 24 h | `Open` |
  | WhatsApp | > 24 h or none | `TemplateOnly` |
  | Instagram | ≤ 24 h | `Open` |
  | Instagram | > 24 h and ≤ 7 days | `HumanAgent` |
  | Instagram | > 7 days or none | `Closed` |
  | Telegram, Viber, Simulator | any | `Open` |

- **CHN-061** `ConversationDto` shall include `replyWindow: { state, endsAt }`, where `endsAt` is when the current state ends (null when it never does).
- **CHN-062** When a manual reply is sent or a draft is approved while the window is `TemplateOnly` or `Closed`, the system shall reject it with 409 problem details "The messaging window for this conversation is closed." and change nothing (the draft stays `Pending`).
- **CHN-063** When a `send_reply` job runs, the system shall check the window again; if a free-form message can no longer be sent, the message shall fail as in CHN-064 with "The messaging window closed before the message was sent."
- **CHN-064** A permanent send failure (the channel says retrying can't help) shall mark the job `Dead` and the message `Failed` with the error right away, without further attempts.
- **CHN-065** `POST /api/conversations/{id}/messages/template` `{ name, language, parameters[] }` shall send a WhatsApp template in any window state, with the same transaction as INB-010. The outbound message text shall be the template body with `{{1}}`, `{{2}}`, … replaced by the parameters, and the message shall store `template: { name, language, parameters }`.
- **CHN-066** A template request shall be rejected with 400 when the conversation isn't WhatsApp, the template isn't in the approved list (CHN-034), or the number of parameters doesn't match.

## Acceptance criteria

- **CHN-060.a** Given a WhatsApp conversation whose last customer message was 25 hours ago, then its state is `TemplateOnly` with `endsAt` null.
- **CHN-060.b** Given an Instagram conversation whose last customer message was 2 days ago, then its state is `HumanAgent` and `endsAt` is 7 days after that message.
- **CHN-060.c** Given a Telegram conversation with no messages for a month, then its state is `Open`.
- **CHN-062.a** Given a WhatsApp conversation in `TemplateOnly`, when the operator sends a manual reply, then the API returns 409 and no message or job is created.
- **CHN-062.b** Given a pending draft in a `TemplateOnly` conversation, when it's approved, then the API returns 409 and the draft is still `Pending`.
- **CHN-063.a** Given a queued WhatsApp reply whose window closed before the job ran, then the message is `Failed` after one attempt.
- **CHN-065.a** Given approved template `order_update` with body `Hi {{1}}, order {{2}} is on its way`, when sent with `["Olena", "#1042"]`, then a `Pending` message with text `Hi Olena, order #1042 is on its way` and a `send_reply` job exist.
- **CHN-066.a** Given an Instagram conversation, when a template is sent, then the API returns 400.
- **CHN-066.b** Given a template with 2 parameters, when sent with 1, then the API returns 400.

## Interfaces

- `ConversationDto.replyWindow` `{ state: "Open" | "TemplateOnly" | "HumanAgent" | "Closed", endsAt }`.
- `POST /api/conversations/{id}/messages/template` → 202 message / 400 / 404.
- `Message.template` `{ name, language, parameters[] }` (null for normal messages).
- AI drafts are still generated in any window state; approving one in `TemplateOnly` / `Closed` fails per CHN-062.

## Traceability

| Req | Code | Tests |
| --- | --- | --- |
| CHN-060 | `Core/Inbox/ReplyWindow.cs` | `ReplyWindowTests` |
| CHN-061 | `Common/Dtos/ConversationDto.cs` (`ReplyWindow`), `Api/Mapping/DtoMappingRegister.cs` | `ConversationDtoTests` |
| CHN-062 | `Core/Inbox/ReplyService.cs`, `Api/Controllers/ReplyResults.cs` | `ChannelReplyTests`, `ReplyResultsTests` |
| CHN-063 | `Core/Inbox/SendReplyJobHandler.cs` | `ChannelReplyTests.Reply_whose_window_closed_before_sending_fails_after_one_attempt` |
| CHN-064 | `Core/Integrations/ChannelContracts.cs` (`PermanentDeliveryException`), `Core/Jobs/JobWorker.cs`, `JobQueue.FailAsync` | `ChannelReplyTests` |
| CHN-065 | `ReplyService.SendTemplateAsync`, `Core/Integrations/MessageTemplates.cs` (`IMessageTemplateCatalog`), `Integrations/WhatsApp/WhatsAppTemplateCatalog.cs`, `Api/Controllers/InboxController.cs` | `ChannelReplyTests.Template_is_queued_with_the_rendered_body_in_any_window`, `ReplyWindowTests` |
| CHN-066 | `ReplyService.SendTemplateAsync`, `Api/Controllers/ReplyResults.cs` | `ChannelReplyTests`, `ReplyResultsTests` |

## Open questions

- Templates with header media or buttons (only body text parameters for now).
- Suggest a template automatically when an AI draft can't be sent.
