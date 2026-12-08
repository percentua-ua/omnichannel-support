# Admin UI

Web tests live next to the code in `src/frontend/src` (Vitest + Testing Library) and start with the criterion id.
Run them with `npm test` in `src/frontend/`.

### TC-UI-001 — Navigation between the three pages
- **Refs:** UI-001, UI-002
- **Level:** unit · **Type:** smoke · **Priority:** high
- **Automation:** automated — `tests/frontend/App.test.tsx`

**Steps:** Open `/`; click Knowledge, then Jobs.
**Expected:** Inbox is the default page; each link opens its page; the configuration banner shows missing settings.

### TC-UI-002 — New customer message appears live
- **Refs:** UI-003
- **Level:** e2e · **Type:** functional · **Priority:** high
- **Automation:** manual

**Steps:** Run the API with `Simulator:Enabled=true` and the UI; send a message with "Simulate customer".
**Expected:** The conversation appears at the top within 2 s without reloading; the indicator says "Live".
Stop and start the API: the indicator shows "Reconnecting…", then "Live", and the data is refreshed.

### TC-UI-003 — Change events refetch the affected data
- **Refs:** UI-003
- **Level:** unit · **Type:** functional · **Priority:** medium
- **Automation:** automated — `tests/frontend/realtime/useInboxEvents.test.ts`

**Steps:** Apply `inboxChanged` events for a message and a draft.
**Expected:** The conversation list and the conversation's messages / draft are refetched.

### TC-UI-004 — Inbox list, filters and conversation view
- **Refs:** UI-010, UI-011, UI-050
- **Level:** unit · **Type:** functional · **Priority:** high
- **Automation:** automated — `tests/frontend/features/inbox/InboxPage.test.tsx`

**Steps:** Open the inbox; filter by Closed; open a conversation with an inbound and a failed outbound message.
**Expected:** Unread badge and status per item; filter changes the list; messages oldest first with the
delivery error; the conversation is marked read; the simulator form only shows when the simulator is enabled.

### TC-UI-005 — Manual reply and status changes
- **Refs:** UI-012, UI-013
- **Level:** unit · **Type:** functional · **Priority:** high
- **Automation:** automated — `tests/frontend/features/inbox/ConversationView.test.tsx`

**Steps:** Type a reply and send it; change the status; click Close.
**Expected:** The input is disabled while sending and cleared on success; the status calls are made.

### TC-UI-006 — Draft review
- **Refs:** UI-020, UI-021, UI-022, UI-023
- **Level:** unit · **Type:** functional · **Priority:** high
- **Automation:** automated — `tests/frontend/features/inbox/DraftPanel.test.tsx`

**Steps:** Show a flagged draft with citations; edit and approve; approve a draft another operator already handled.
**Expected:** Badge, reason and links shown; `finalText` is the edited text (null when unchanged);
"This draft was already handled" after a 409; "Drafting…" and draft errors with Regenerate.

### TC-UI-013 — Knowledge-base gaps on the draft card
- **Refs:** UI-024
- **Level:** unit · **Type:** functional · **Priority:** medium
- **Automation:** automated — `tests/frontend/features/inbox/DraftPanel.test.tsx`

**Steps:** Show a draft with `needsHuman: false` and `uncovered` "Where the leather comes from"; then a draft with empty `uncovered`.
**Expected:** The first card shows "Not in knowledge base: Where the leather comes from"; the second shows no such line.

### TC-UI-007 — Knowledge page
- **Refs:** UI-030, UI-031
- **Level:** unit · **Type:** functional · **Priority:** medium
- **Automation:** automated — `tests/frontend/features/knowledge/KnowledgePage.test.tsx`

**Steps:** Open Knowledge; click Sync now and Full re-index; run a test search.
**Expected:** Sync state per source; sync requests with `full` false / true; results with title, heading path, score, text and link.

### TC-UI-008 — Jobs page
- **Refs:** UI-040
- **Level:** unit · **Type:** functional · **Priority:** medium
- **Automation:** automated — `tests/frontend/features/jobs/JobsPage.test.tsx`

**Steps:** Filter by Dead; click Retry on a dead job.
**Expected:** The job leaves the Dead list.

### TC-UI-009 — Reply window states
- **Refs:** UI-014
- **Level:** unit · **Type:** functional · **Priority:** high
- **Automation:** automated — `tests/frontend/features/inbox/ReplyWindow.test.tsx`

**Steps:** Open a conversation in `Closed`, in `HumanAgent`, and in `TemplateOnly` with a pending draft.
**Expected:** Closed notice with the reply box disabled; human agent note with the reply box enabled; Approve & send disabled.

### TC-UI-010 — Send a WhatsApp template
- **Refs:** UI-015
- **Level:** unit · **Type:** functional · **Priority:** high
- **Automation:** automated — `tests/frontend/features/inbox/ReplyWindow.test.tsx`

**Steps:** `TemplateOnly` conversation; pick `order_update`, fill `Olena` and `#1042`, click Send template.
**Expected:** Send is disabled until both parameters are filled; the template endpoint gets the name, language and parameters in order.

### TC-UI-011 — Template outside the 24-hour window on a real number
- **Refs:** UI-014, UI-015, CHN-065
- **Level:** manual · **Type:** smoke · **Priority:** medium
- **Automation:** manual

**Steps:** WhatsApp conversation whose last customer message is older than 24 hours; send an approved template from the inbox.
**Expected:** The template-only notice is shown; the customer receives the template; message status `Sent`.

### TC-UI-012 — Upload, view and delete knowledge files
- **Refs:** UI-032
- **Level:** unit · **Type:** functional · **Priority:** medium
- **Automation:** automated — `tests/frontend/features/knowledge/KnowledgePage.test.tsx`

**Steps:** Open Knowledge; upload a `.md` file; view an uploaded file; delete it and confirm.
**Expected:** The upload is sent as `files`; the file's Markdown is shown; the delete request is sent and the list refreshes.

### TC-UI-014 — Delete chat
- **Refs:** UI-016
- **Level:** unit · **Type:** functional · **Priority:** high
- **Automation:** automated — `tests/frontend/features/inbox/ConversationView.test.tsx`

**Steps:** As TenantAdmin open a conversation, click Delete chat and confirm; repeat and cancel; open it as an Operator.
**Expected:** The confirmation says it is permanent; after confirming `DELETE /api/t/perfume/conversations/c1` is sent and the list is shown; cancelling sends nothing; the Operator has no Delete chat button.
