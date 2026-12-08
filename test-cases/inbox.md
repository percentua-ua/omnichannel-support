# Inbox and replies

### TC-INB-001 — First message creates a contact and a waiting conversation
- **Refs:** INB-001, INB-003
- **Level:** integration · **Type:** functional · **Priority:** high
- **Automation:** automated — `InboxIngestTests.First_message_creates_contact_and_waiting_conversation`

**Steps:** Ingest a first message from a new customer.
**Expected:** Contact, conversation (`WaitingOperator`, unread 1, preview, `draftDueAt` = now + 5 s), raw event and message stored.

### TC-INB-002 — Duplicate delivery is ignored
- **Refs:** INB-002
- **Level:** integration · **Type:** functional · **Priority:** high
- **Automation:** automated — `InboxIngestTests.Duplicate_delivery_is_ignored`

**Steps:** Deliver the same Telegram update twice.
**Expected:** One message stored; `unreadCount` stays 1.

### TC-INB-003 — Raw payloads expire after 90 days
- **Refs:** INB-004
- **Level:** integration · **Type:** functional · **Priority:** low
- **Automation:** planned

**Steps:** Start the app; inspect indexes on `raw_events`.
**Expected:** TTL index on `receivedAt` with 90 days.

### TC-INB-004 — Manual reply is queued and makes the draft obsolete
- **Refs:** INB-010
- **Level:** integration · **Type:** functional · **Priority:** high
- **Automation:** planned

**Steps:** Conversation with a pending draft; send a manual reply.
**Expected:** Outbound message `Pending`, a `send_reply` job, draft `Obsolete`, conversation `WaitingCustomer`, unread 0.

### TC-INB-005 — Empty reply is rejected
- **Refs:** INB-011
- **Level:** api · **Type:** functional · **Priority:** medium
- **Automation:** automated — `ReplyTests.Empty_reply_is_rejected_with_problem_details`

**Steps:** POST `{ "text": "   " }` to `/api/conversations/{id}/messages`.
**Expected:** 400 problem details; nothing stored.

### TC-INB-006 — Reply is delivered once
- **Refs:** INB-012
- **Level:** integration · **Type:** functional · **Priority:** high
- **Automation:** planned

**Steps:** Run the `send_reply` job with a fake channel adapter, then run it again.
**Expected:** Adapter called once; message `Sent` with channel id and time.

### TC-INB-007 — Undeliverable reply ends as Failed
- **Refs:** INB-013
- **Level:** integration · **Type:** functional · **Priority:** medium
- **Automation:** planned

**Steps:** Channel adapter that always throws; let the job reach max attempts.
**Expected:** Job `Dead`; message `Failed` with the last error.

### TC-INB-008 — Status change and mark read
- **Refs:** INB-020
- **Level:** integration · **Type:** functional · **Priority:** medium
- **Automation:** planned

**Steps:** Set status `Closed`; mark read.
**Expected:** Status `Closed`; `unreadCount` 0; unknown id → 404.

### TC-INB-009 — Listing and paging
- **Refs:** INB-021, INB-022
- **Level:** integration · **Type:** functional · **Priority:** medium
- **Automation:** planned

**Steps:** Create 120 conversations / messages; page with `limit=50` and `before`.
**Expected:** Newest first, filter by status works, `limit` capped at 100, no duplicates across pages.

### TC-INB-010 — Older message arriving late keeps the newer preview
- **Refs:** INB-003
- **Level:** integration · **Type:** functional · **Priority:** low
- **Automation:** automated — `InboxIngestTests.Older_message_arriving_late_keeps_the_newer_preview`

**Steps:** Ingest a message sent at 09:59:30, then one from the same chat sent at 09:59:00.
**Expected:** The preview shows the 09:59:30 message; `lastMessageAt` is 09:59:30; unread 2.

### TC-INB-011 — Deleting a conversation removes everything of it and nothing else
- **Refs:** INB-030
- **Level:** integration · **Type:** functional · **Priority:** high
- **Automation:** automated — `ConversationDeletionTests.Deleting_a_conversation_removes_everything_of_it_and_nothing_else`

**Steps:** Ingest two messages in chat 1 and one in chat 2; add a draft and a stored image to chat 1, a pending and a running `send_reply` job for chat 1 and a pending one for chat 2; delete conversation 1.
**Expected:** Only conversation 2 with its message, raw payload and contact remain; no draft or image of conversation 1; its pending job is gone, its running job stays; the job of conversation 2 stays.

### TC-INB-012 — Deleting an unknown conversation is not found
- **Refs:** INB-030
- **Level:** integration · **Type:** functional · **Priority:** medium
- **Automation:** automated — `ConversationDeletionTests.An_unknown_conversation_is_not_found`

**Steps:** Delete a random ObjectId.
**Expected:** `DeleteAsync` returns false (the API answers 404).

### TC-INB-013 — A running job does not bring a deleted conversation back
- **Refs:** INB-030
- **Level:** integration · **Type:** functional · **Priority:** high
- **Automation:** automated — `ConversationDeletionTests.A_reply_job_of_a_deleted_conversation_ends_without_sending_or_recreating_it`

**Steps:** Queue a reply, delete the conversation, then run the `send_reply` job; separately let an image job store or describe an image of a deleted message (`DescribeImageJobTests`).
**Expected:** Nothing is sent; no conversation, message or image is recreated.

### TC-INB-014 — The customer writing again starts a new conversation
- **Refs:** INB-030
- **Level:** integration · **Type:** functional · **Priority:** medium
- **Automation:** automated — `ConversationDeletionTests.The_customer_writing_again_starts_a_fresh_conversation`

**Steps:** Delete a conversation; ingest a new message from the same chat.
**Expected:** Stored; a new conversation id with `unreadCount` 1 and only the new message.

### TC-INB-015 — Only TenantAdmins may delete a conversation
- **Refs:** INB-030
- **Level:** api · **Type:** security · **Priority:** high
- **Automation:** automated — `AuthorizationTests.Admin_endpoints_need_a_tenant_admin_of_that_tenant`

**Steps:** As an Operator of `perfume`, `DELETE /api/t/perfume/conversations/{id}`; as TenantAdmin of `bags`, the same in `bags` and `perfume`.
**Expected:** 403 for the Operator and in the other tenant; the TenantAdmin passes authorization in its tenant.

### TC-INB-016 — Deleting a chat on a live stack
- **Refs:** INB-030
- **Level:** manual · **Type:** functional · **Priority:** medium
- **Automation:** manual

**Steps:** With two browsers on the same tenant inbox, delete a chat (with a photo and a pending draft) as TenantAdmin; check the `conversations`, `messages`, `drafts`, `attachment_images`, `raw_events` and `jobs` collections and the API log.
**Expected:** The other browser drops the chat from its list within 2 s; nothing of the conversation remains in MongoDB except a job that was running at that moment; the log line has ids and counts only.

### TC-INB-017 — The lookups of a deletion use an index
- **Refs:** INB-030
- **Level:** integration · **Type:** performance · **Priority:** medium
- **Automation:** automated — `ConversationDeletionTests.The_lookups_of_a_deletion_use_an_index`

**Steps:** Explain a find on each field the deletion filters by: `conversations.contactId`, `jobs.conversationId`, `attachment_images.messageId`, `messages.conversationId`, `drafts.conversationId`.
**Expected:** Each winning plan is an index scan (no collection scan inside the deletion transaction).
