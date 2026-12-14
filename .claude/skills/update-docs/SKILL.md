---
name: update-docs
description: Update the README and docs/ pages alongside a major code change in OmniChannelSupport (SupportHub in code) - a new feature or capability, API endpoint, config key, channel, job, collection or index, dashboard or alert, CI step, script, or a changed way to run or deploy the app - and check that links and Mermaid diagrams still work. Use after implementing such a change, before saying it is done, or when asked to "update the docs", "document this", or to fix broken doc links or diagrams.
---

# Update docs with a code change

Specs (`specs/`) say *what* the app must do and are updated by the developer flow (CLAUDE.md, definition of done).
This skill covers the human-facing docs: `README.md` and `docs/*.md`. Skip it for small fixes, refactors and
test-only changes that change nothing a reader of the docs would do or see.

## 1. Find what the change touches

Look at the diff (`git diff --stat`, then the files), and for each item below that applies, update the page:

| The change adds or changes… | Update |
|---|---|
| A user-visible feature (inbox, drafts, saved replies, knowledge…) | `README.md` feature bullets (one line); details in the matching `docs/` page |
| A project, layer, worker, job type, collection, index, lock | `docs/architecture.md` (project table, layout, background work, data model; its diagrams) |
| The path of a message (ingest → draft → approve → send) | README "How a message flows" diagram and `docs/architecture.md` "in detail" |
| An HTTP endpoint or SignalR event | `docs/architecture.md` HTTP API section (the full list is `specs/capabilities/api/spec.md`) |
| A config key, secret, env var, port, prerequisite, script | `docs/getting-started.md` (steps and the Configuration table); `.env.example` |
| Sign-in, roles, tokens, permissions | `docs/auth.md` |
| Tenants / per-tenant settings | `docs/multi-tenancy.md` |
| Knowledge sources, chunking, search, rerank | `docs/rag-and-reranking.md` |
| Prompts, models, token use, cost | `docs/llm-usage.md` |
| Logs, traces, metrics, dashboards, alerts | `docs/observability-guide.md` |
| Tests, evals, judge, CI workflows, code-quality tools | `docs/development.md` |
| Docker image, production settings, security, privacy | `docs/deployment.md` |
| Backups or restore | `docs/backups.md` |
| A new docs page | `docs/README.md` index and the README "Documentation" table |
| A known limitation fixed or found | README "Known gaps" (short) and the full list in `docs/architecture.md` |

Read the target section before editing; change only what the code change made untrue or missing.

## 2. Writing rules

- **README stays short (about 150-170 lines):** intro, demo, feature bullets, the architecture diagram, the message-flow
  diagram, Quick start, the Documentation table, Known gaps. Detail goes to `docs/`; the README links to it.
- **Diagrams are Mermaid, never ASCII art** (`─ ► │ ├ └`). Use `flowchart LR/TD`, `sequenceDiagram` or
  `stateDiagram-v2`; quote labels with special characters (`A["$search {id} (x)"]`), `<br/>` for line breaks.
  Keep a diagram small; split it rather than crowd it. Command, code and YAML blocks stay code blocks.
- **Names:** the product is *OmniChannelSupport*; *SupportHub* only for code identifiers (`SupportHub.Api`, the
  solution, Grafana folder, service name).
- Plain, short sentences; tables for reference data. Write each fact once and link to it, don't copy it.
- Links from `docs/` to repo files use `../` (`../specs/...`). Link to headings by their GitHub anchor.
- Never put secret values, real customer data, or real account/app ids in docs; use placeholders like `<token>`.

## 3. Check

```powershell
python .claude/skills/update-docs/check_docs.py
```

It checks every `.md` link and `#anchor` in the repo (excluding build folders), and renders every Mermaid block with
Mermaid 11 in headless Edge (needs network for the CDN). It prints each problem as `file: message` and exits 1 on any.
`--no-mermaid` skips the render. Fix and re-run until it prints `OK`.

Then report which pages changed, and that the check passed (or what it could not check).
