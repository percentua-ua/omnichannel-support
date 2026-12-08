---
title: Admin UI
prefix: UI
status: implemented
version: 8
---

# Admin UI

## Purpose

A web app where operators work the unified inbox: read conversations, review AI drafts, reply, and check knowledge and jobs.

## Scope

- In: tenant picker and switcher with tenant icons ([TEN-060..065](../tenancy/spec.md)), inbox, conversation view with draft review, knowledge page, jobs page, system status banner, simulator panel (development).
- Out: login (no auth yet, NFR open question), mobile layout, dark mode.

## Technical constraints

- React 19 + TypeScript + Vite in `src/frontend/`; TanStack Query for server state; `@microsoft/signalr` for live updates.
- Styling: Tailwind CSS v4 with shadcn/ui components (Radix primitives, copied into `src/frontend/src/components/ui`).
- Tests: Vitest + Testing Library, one test per acceptance criterion, named with the criterion id (e.g. `UI-020.a …`).
- Dev server proxies `/api` and `/hubs` (all tenant-scoped, `/api/t/{tenantId}/…`) to `http://localhost:5080`; production build goes to `src/backend/SupportHub.Api/wwwroot` (API-012).
- API types are generated from [`../api/openapi.json`](../api/openapi.json) (e.g. `openapi-typescript`), never hand-written; no business logic in the UI.

## Requirements

### Layout and status

- **UI-001** The app shall have three pages per tenant: Inbox (default), Knowledge, Jobs, at `/t/{tenantId}/inbox`, `/knowledge`, `/jobs` (TEN-060), reachable from a top navigation bar.
- **UI-002** The app shall show a warning banner when AI drafts or embeddings are disabled, or no channel / knowledge source is configured (`/api/t/{tenantId}/system/status`).
- **UI-003** The app shall connect to the current tenant's hub `/hubs/t/{tenantId}/inbox`, refetch affected data on `inboxChanged`, refetch everything after a reconnect, and show a "live / reconnecting" indicator.

### Inbox

- **UI-010** The inbox shall list conversations newest first with title, channel, preview, relative time, unread badge and status; filterable by status (All, Waiting operator, Waiting customer, Closed).
- **UI-011** Selecting a conversation shall show its messages oldest-to-newest, customer on the left, support on the right, with delivery status (Pending / Sent / Failed + error) for outbound messages, and mark it read.
- **UI-012** The operator shall be able to type and send a manual reply; the input is disabled while sending and cleared on success.
- **UI-013** The operator shall be able to change the status or close the conversation.
- **UI-014** The conversation view shall show the reply window (`replyWindow`, CHN-061) above the reply box: for `Open` with an `endsAt`, when the window closes; for `HumanAgent`, that replies are sent with the human agent tag and until when; for `TemplateOnly`, that only approved templates can be sent; for `Closed`, that replies can't be sent until the customer writes again. In `TemplateOnly` and `Closed`, the reply box and Approve & send are disabled.
- **UI-015** In `TemplateOnly`, the view shall offer a template picker: the approved templates (`/api/channels/whatsapp/templates`) with their body, one input per parameter and a Send button (enabled when every parameter is filled) that calls `POST /api/conversations/{id}/messages/template`. An error shows the problem detail.
- **UI-016** For a TenantAdmin or SuperAdmin of the tenant, the conversation view shall offer "Delete chat"; it asks for confirmation, saying the conversation, its messages, drafts and images are deleted permanently for everyone, then calls `DELETE /api/t/{tenantId}/conversations/{id}` (INB-030) and returns to the conversation list. Operators do not see it.

### Draft review

- **UI-020** When a pending draft exists, the conversation view shall show a draft card above the reply box with the text (editable), confidence, a "Needs human" badge and reason when flagged, and citations as links (title → url).
- **UI-021** The draft card shall offer Approve & send (sends edited text if changed), Reject (optional reason) and Regenerate.
- **UI-022** While a draft is being generated (`isDrafting`), the view shall show "Drafting…"; if `lastDraftError` is set, it shall show the error with a Regenerate button.
- **UI-023** A 409 on approve/reject shall show "This draft was already handled" and refresh.
- **UI-024** When a draft's `uncovered` is not empty, the draft card shall show it to the operator as a muted line "Not in knowledge base: …", whether or not the draft needs a human (DRF-011).

### Knowledge

- **UI-030** The knowledge page shall show chunk count and per-source sync state (last run, last success, counts, last error), with "Sync now" and "Full re-index" buttons.
- **UI-031** It shall have a test search box showing results with title, heading path, score, text and link.
- **UI-032** It shall list uploaded knowledge files (name, title, size, last upload) and let the operator upload one or more `.md` files, view a file's Markdown, download it, and delete it after confirming. Upload errors (KNW-006) are shown as returned by the API.

### Jobs

- **UI-040** The jobs page shall list jobs filterable by status with type, attempts, run time and last error; dead jobs have a Retry button.

### Simulator (development)

- **UI-050** When the Simulator channel is enabled, the inbox shall show a "Simulate customer" form (name, message) that posts to `/api/t/{tenantId}/simulator/messages`.

## Acceptance criteria

- **UI-003.a** Given the inbox is open, when a simulated customer message is sent, then the conversation appears at the top within 2 s without reload.
- **UI-014.a** Given a conversation in `Closed`, then the closed notice is shown and the reply box is disabled.
- **UI-014.b** Given a conversation in `HumanAgent`, then the human agent note is shown and the reply box is enabled.
- **UI-014.c** Given a conversation in `TemplateOnly` with a pending draft, then Approve & send is disabled.
- **UI-015.a** Given `TemplateOnly` and approved template `order_update` with 2 parameters, when the operator picks it, fills `Olena` and `#1042` and clicks Send template, then `POST /api/conversations/{id}/messages/template` is called with `{ name: "order_update", language: "uk", parameters: ["Olena", "#1042"] }`.
- **UI-016.a** Given a TenantAdmin viewing a conversation, when Delete chat is clicked and confirmed, then the confirmation text says the deletion is permanent, `DELETE /api/t/perfume/conversations/c1` is sent and the conversation list is shown; when cancelled, nothing is sent.
- **UI-016.b** Given an Operator, then the conversation view has no Delete chat button.
- **UI-020.a** Given a pending draft with 2 citations and `needsHuman: true`, then the card shows the badge, the reason and 2 links.
- **UI-021.a** Given the operator edits the draft text and clicks Approve & send, then `POST /api/drafts/{id}/approve` is called with `finalText` = edited text.
- **UI-023.a** Given another operator already approved the draft, when this operator clicks Approve, then the message "This draft was already handled" is shown.
- **UI-024.a** Given a pending draft with `needsHuman: false` and `uncovered` "Where the leather comes from", then the card shows "Not in knowledge base: Where the leather comes from".
- **UI-040.a** Given a dead job, when Retry is clicked, then it disappears from the Dead filter.
- **UI-050.a** Given the simulator is disabled, then the form is not shown.

## Traceability

| Req | Code | Tests |
| --- | --- | --- |
| UI-001 | `src/frontend/src/App.tsx`, `src/frontend/src/components/Layout.tsx` (`TenantLayout`) | `App.test.tsx` |
| (tenants, TEN-060..065) | `src/frontend/src/features/tenants/*`, `src/frontend/src/api/ApiProvider.tsx` (`TenantProvider`) | `App.test.tsx` |
| UI-002 | `src/frontend/src/components/StatusBanner.tsx` | `StatusBanner.test.ts`, `App.test.tsx` |
| UI-003 | `src/frontend/src/realtime/useInboxEvents.ts`, `src/frontend/src/components/Layout.tsx` | `useInboxEvents.test.ts`; UI-003.a manual (TC-UI-002) |
| UI-010 | `src/frontend/src/features/inbox/ConversationList.tsx` | `InboxPage.test.tsx` |
| UI-011 | `src/frontend/src/features/inbox/ConversationView.tsx`, `MessageBubble.tsx` | `InboxPage.test.tsx` |
| UI-012 | `src/frontend/src/features/inbox/ReplyBox.tsx` | `ConversationView.test.tsx` |
| UI-013 | `src/frontend/src/features/inbox/ConversationView.tsx` | `ConversationView.test.tsx` |
| UI-014 | `src/frontend/src/features/inbox/ReplyWindowNotice.tsx`, `ReplyBox.tsx`, `DraftCard.tsx` | `ReplyWindow.test.tsx` |
| UI-015 | `src/frontend/src/features/inbox/TemplatePicker.tsx` | `ReplyWindow.test.tsx` |
| UI-016 | `src/frontend/src/features/inbox/ConversationView.tsx`, `src/frontend/src/api/queries.ts` (`useDeleteConversation`) | `ConversationView.test.tsx` |
| UI-020..024 | `src/frontend/src/features/inbox/DraftPanel.tsx`, `DraftCard.tsx` | `DraftPanel.test.tsx` |
| UI-030..032 | `src/frontend/src/features/knowledge/KnowledgePage.tsx` | `KnowledgePage.test.tsx` |
| UI-040 | `src/frontend/src/features/jobs/JobsPage.tsx` | `JobsPage.test.tsx` |
| UI-050 | `src/frontend/src/features/inbox/SimulatorForm.tsx` | `InboxPage.test.tsx` |
| (all) | API types: `src/frontend/src/api/schema.ts` (`npm run gen:api`), client: `src/frontend/src/api/client.ts` | |

## Open questions

- Template header media and buttons are not supported by the picker (same as [reply-window](../channels/reply-window.md)).
