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
