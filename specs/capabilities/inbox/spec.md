---
title: Inbox and replies
prefix: INB
status: implemented
version: 3
---

# Inbox and replies

## Purpose

Store every customer message once, group messages into conversations, and let operators reply reliably.

## Requirements

### Ingestion

- **INB-001** When an `InboundMessage` arrives, the system shall store, in one transaction: the contact (matched by channel + sender id), the conversation (matched by channel + chat id), the raw payload and the message.
- **INB-002** A message with an already stored channel + external id shall be ignored (duplicate delivery), without side effects.
- **INB-003** On ingestion the conversation shall get status `WaitingOperator`, `unreadCount` + 1, a preview of the first 200 characters (or `[type]` list for attachment-only messages) when the message is the newest in the conversation, `lastMessageAt` = max(existing, sent time), and `draftDueAt` = now + `Inbox:DraftDebounce` (default 5 s).
- **INB-004** Raw payloads shall be kept for 90 days.

### Replies

- **INB-010** When an operator sends a manual reply and the conversation's reply window allows it (CHN-062), the system shall, in one transaction: create an outbound message with status `Pending`, enqueue a `send_reply` job, mark pending drafts `Obsolete`, and set the conversation to `WaitingCustomer` with `unreadCount` 0 and no pending draft generation.
- **INB-011** Empty or whitespace-only reply text shall be rejected.
- **INB-012** When the `send_reply` job runs, the system shall send the text through the conversation's channel adapter and store the channel message id, sent time and status `Sent`. A message already `Sent` shall not be sent again.
- **INB-013** When a `send_reply` job runs out of attempts or fails permanently (CHN-063, CHN-064), the message shall get status `Failed` with the last error.

### Conversation management

- **INB-020** An operator shall be able to set a conversation status (`WaitingOperator`, `WaitingCustomer`, `Closed`) and mark it read (`unreadCount` = 0).
- **INB-021** Conversations shall be listed newest first by `lastMessageAt`, filterable by status, paged with `before` + `limit` (max 100).
- **INB-022** Messages shall be listed newest first by sent time, paged with `before` + `limit` (max 100).

### Deleting a conversation

- **INB-030** When a TenantAdmin (or SuperAdmin) calls `DELETE /api/t/{tenantId}/conversations/{id}`, the system shall permanently delete, in one transaction: the conversation, its messages, their raw payloads, its drafts, the stored attachment images of its messages (IMG-040; attachments are never kept as files), its jobs that are not running (pending, done or dead, found by the job's `conversationId`), and the contact when it has no other conversation; then answer 204, or 404 when the conversation does not exist in the tenant. A job already running shall finish without sending or writing anything back for the deleted conversation (a `send_reply` finds its message gone, a `describe_image` drops the image it stored, a draft is not saved because the draft lock is gone), so nothing of it is recreated; a later message from the customer starts a new conversation. The deletion shall be logged with ids and counts only, and open inboxes of the tenant shall be notified through the hub (`inboxChanged` with the conversation id) so they drop it.

## Acceptance criteria

- **INB-002.a** Given a stored Telegram message `1:5`, when the same update is delivered again, then the message count stays the same and `unreadCount` doesn't change.
- **INB-003.a** Given a new customer, when the first message arrives, then a contact and a conversation are created, status is `WaitingOperator`, `unreadCount` is 1 and `draftDueAt` is ~5 s in the future.
- **INB-003.b** Given a conversation whose last message was sent at 10:00:30, when a message sent at 10:00:00 arrives later, then the preview still shows the 10:00:30 message and `unreadCount` grows by 1.
- **INB-010.a** Given a pending draft, when the operator sends a manual reply, then the draft becomes `Obsolete`, a `Pending` outbound message and a `send_reply` job exist.
- **INB-011.a** Given text `"   "`, when sending, then the API returns 400.
- **INB-013.a** Given the channel is not configured, when the job fails 5 times, then the message status is `Failed`.
- **INB-030.a** Given two conversations, the first with two messages, a draft, a stored image and two `send_reply` jobs of which one is running, when the first is deleted, then only the second conversation, its message, raw payload and contact remain, and the running job is the only job of the first conversation left.
- **INB-030.b** Given an unknown conversation id, when it is deleted, then the answer is 404 (`DeleteAsync` returns false).
- **INB-030.c** Given a queued reply of a deleted conversation, when its `send_reply` job runs, then nothing is sent and no conversation or message is recreated.
- **INB-030.d** Given a deleted conversation, when the same customer writes again, then a new conversation with `unreadCount` 1 is created.
- **INB-030.e** Given an Operator of the tenant, then `DELETE conversations/{id}` is 403; a TenantAdmin passes authorization.

## Interfaces

- Collections: `contacts`, `conversations`, `messages`, `raw_events`; INB-030 also deletes from `drafts`, `attachment_images` and `jobs` (`jobs.conversationId`, set by `send_reply` and `describe_image`). Every filter of the deletion is indexed: `conversations.contactId`, `jobs.conversationId`, `attachment_images.messageId`, besides the existing `messages`/`drafts` `conversationId` indexes.
- Endpoints: see [API](../api/spec.md).

## Traceability

| Req | Code | Tests |
| --- | --- | --- |
| INB-001..004 | `Inbox/InboxIngestService.cs`, `Mongo/MongoIndexInitializer.cs` | — |
| INB-010, INB-011 | `Inbox/ReplyService.cs` | — |
| INB-012, INB-013 | `Inbox/SendReplyJobHandler.cs` | — |
| INB-020..022 | `Inbox/ReplyService.cs`, `Inbox/InboxQueries.cs` | — |
| INB-030 | `Inbox/ConversationDeletionService.cs`, `Api/Controllers/InboxController.cs`, `DataLayer/Repositories/*` (`Delete…`), `Jobs/JobQueue.cs` (`conversationId`), `Inbox/SendReplyJobHandler.cs`, `Images/DescribeImageJobHandler.cs`, `DataLayer/Mongo/InboxChangeFeed.cs`, `DataLayer/Mongo/MongoIndexInitializer.cs` | `ConversationDeletionTests`, `AuthorizationTests`, `DescribeImageJobTests` |

## Open questions

- Operator assignment (`assignedTo`) — needs authentication first.
- If sending succeeds but storing the result fails, a retry sends the message twice (at-least-once). Acceptable for now.
