# Vision

SupportHub collects customer messages from all messengers into one inbox, drafts answers from the company's
own knowledge base with Claude, and lets a human operator approve, edit or reject each draft before it is sent.

## Actors

- **Customer** — writes in Telegram (later WhatsApp, Instagram, Viber).
- **Operator** — support employee working in the admin UI.
- **Knowledge editor** — maintains the knowledge base (Markdown folder or Confluence).

## Scope

- In: inbound/outbound messaging, inbox, AI drafts with citations, knowledge sync and search, admin API and UI.
- Out (for now): automatic sending without approval, authentication, WhatsApp/Instagram/Viber adapters,
  downloading attachments.

## Phases

1. Telegram + inbox + drafts + Markdown/Confluence knowledge (backend done).
2. Admin UI (`capabilities/admin-ui`).
3. Authentication, more channels, automated evals.
4. Auto-send for high-confidence, low-risk topics.

## Open questions

- Authentication for the admin UI and API (OIDC provider?) — required before any public deployment.
