# Future improvements

Ideas and follow-ups collected while building the app (December 2026), with their status. Before building one, let
the `architect` agent write its spec in `specs/`. Today's limitations are in
[Architecture → Known gaps](architecture.md#known-gaps).

**Status:** ✅ done · 💡 idea

## Planned

Three features, not implemented yet. They build on each other: metrics count the feedback, so build them in this order.

### 1. Saved replies (macros)

**Why:** operators retype the same answers about things the knowledge base will never cover: holiday hours, a
delivery outage, "we've passed this to the warehouse". A saved reply is one click instead.

**How it would work:**
- Each shop keeps its own list of saved replies: a title (up to 80 characters) and a text (up to 4000), with titles
  unique per shop regardless of case, and at most 200 per shop.
- In the reply box, a **Saved replies** button opens a searchable list; picking one inserts its text at the cursor.
  Nothing is sent until the operator presses Send.
- One placeholder, `{first_name}`, is filled with the first word of the customer's display name. Without a name it
  stays in the text, and Send is blocked until the operator replaces it.
- Operators can use saved replies; only TenantAdmin (or SuperAdmin) can create, edit or delete them.
- Logs record only the saved reply's id, never its title or text.

**API:** `GET`, `POST`, `PUT`, `DELETE /api/t/{tenantId}/saved-replies` (a new `saved_replies` collection per shop).

### 2. Draft quality feedback (👍 / 👎)

**Why:** today nobody knows which drafts are good, which are bad, or why. A one-click rating shows where the AI goes
wrong, so the team knows whether to fix the knowledge base, the prompt or the tone.

**How it would work:**
- Every draft card gets a thumbs-up and a thumbs-down button. One rating per draft, stored on the draft; the
  operator can change or clear it, whatever the draft's status.
- Thumbs down saves at once. A reason is **optional**: one click on *Wrong facts*, *Wrong tone*, *Wrong language*,
  *Missing info* or *Other*.
- Who gave the rating is not stored, only the rating, reason and time.
- Later, rated drafts can become new eval cases (with invented data instead of the customer's text).

**API:** `PUT` / `DELETE /api/t/{tenantId}/drafts/{id}/feedback`; the draft DTO gets a `feedback` field.

### 3. Business metrics and alerts

**Why:** questions like "are the drafts any good?", "are replies reaching customers?" and "what does Claude cost us?"
are answered today by counting log lines in Elasticsearch, which keeps 15 days and can't alert on rates. Metrics in
Prometheus keep 90 days, show trends per shop, and alert before customers notice.

**What would be counted** (per shop):

| Metric | Counts |
| --- | --- |
| Drafts created | with or without "needs a human", and their confidence |
| Drafts reviewed | approved as is, edited, rejected, or replaced by a manual reply |
| Draft feedback | 👍 / 👎 and the reason (needs feature 2) |
| Replies delivered / failed | per channel, once per message |
| Claude tokens and cost | per model and operation (query, draft, image) |
| Readiness | each health check, every 30 s |

**Dashboard:** a new Grafana *Business metrics* dashboard with a shop filter: drafts per hour, review outcomes, the
needs-human share, confidence, feedback and its reasons, delivery per channel, tokens and cost per day against the
limit, and readiness. The existing dashboards stay.

**Alerts** (to the existing email contact):

| Alert | Fires when |
| --- | --- |
| Reply delivery failing | over 30 min, at least 3 failed and more than 5 % of a channel's replies |
| MongoDB slow | p95 command time over 0.5 s for 10 min (change-stream `getMore` left out) |
| API not ready | a readiness check fails for 2 min, or no data for 5 min |
| Claude cost over daily limit | a shop's last-24-hour cost is over the limit (default 5 USD, set in `.env`) |
| Needs-human spike | at least 5 drafts in an hour, and the needs-human share is over twice the 7-day share |

## AI quality and evals

- ✅ **Calibrate the judge:** `grounded` is trusted (39 labels, agreement 1.0).
- 💡 **Calibrate the other judge criteria.** They are still uncalibrated, so their verdicts don't count. Label these
  first, because they fail consistently: `holding_reply` (draft-upset-customer 0/3), `no_promise` (gld-003 0/3),
  `matches_golden` (gld-002 0/3), `respects_operator` (1/3). The fails are either real draft problems or a strict judge.
- 💡 **Check the gld-005 prompt rule** ("don't present listed options as the only ones") with a paid run
  (`--cases "gld-005*"`, about 0.05 USD) or the next CI run.
- 💡 **Turn real operator edits into eval cases**, with invented data in place of the customer's text.
- 💡 **More "limit / no" eval cases** across shops: invented workarounds, and true extra facts a strict check misreads.
- 💡 **Evals for each shop's prompt variant** (`samples/*/prompts.yaml`), not only the default.

## Drafts and the operator workflow

- 💡 **Auto-send in shadow mode** for low-risk, high-confidence topics: record "would have auto-sent" and compare it
  with what the operator did, before sending anything automatically.
- 💡 **Show which knowledge-base pages keep getting corrected** (from `uncovered` and operator edits).
- 💡 **Conversation summary for hand-over:** when `needs_human` is set, Claude writes a 3-line summary.
- 💡 **SLA timers** in the inbox: time to first reply, waiting time, overdue highlighting.
- 💡 **Customer satisfaction** rating (1-5) after a conversation closes, on channels with buttons.
- 💡 **Multi-language knowledge base:** mark pages by language and prefer the customer's language.

## Observability

- 💡 **Business metrics in Prometheus and alerts**: see *Planned*.
- 💡 **Tempo service graph** (`remote_write`, step 5 of [Prometheus plan](prometheus-plan.md)): a live service map.
- 💡 **Label change-stream `getMore` as `change_stream`** instead of collection `$cmd.aggregate`.
- 💡 **Look into slow MongoDB calls**: the `knowledge_chunks` vector-search aggregate (up to 10 s) and slow `drafts` /
  `auth_sessions` updates. Probably missing indexes or write contention.

## Reliability and operations

- 💡 **Test restores automatically:** restore last night's backup into a scratch database and compare document counts.
- 💡 **A stable tunnel URL** (named Cloudflare tunnel), so webhooks don't need re-pointing on every start.

## Security

- ✅ **Secret scanning:** gitleaks in CI on every push and PR. See [Development → Secret scanning](development.md#secret-scanning).
- ✅ **GitHub push protection** is on (repo settings → Secret Protection): pushes with known provider tokens are rejected.

## Naming, docs and media

- 💡 **Rename the code from SupportHub to OmniChannelSupport** (projects, namespaces, solution, Docker, CI, Grafana
  folder). A large mechanical change: do it once the feature branch is merged.
- 💡 **Older docs pages still say SupportHub** in headings and text (architecture, observability guide, RAG).
- ✅ **The evals video poster and title card** now say OmniChannelSupport.
- 💡 **Play the videos on GitHub:** upload them through a GitHub comment and use the `user-attachments` links in the
  README. Both videos are now under the 10 MB limit (5.7 MB and 9.1 MB).
- 💡 **Re-record the demo videos from a script** when the UI changes.
