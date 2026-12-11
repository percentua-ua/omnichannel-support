# Specs — spec-driven development

Behaviour is defined here first; code and tests are generated from (and checked against) these specs.
If code and spec disagree, the spec wins — or the spec is changed first, in the same change.

## Layout

```
specs/
  product/          project-wide context: vision, glossary, non-functional requirements, tech stack
  capabilities/     one folder per capability
    <name>/
      spec.md       requirements + acceptance criteria (the contract; always present)
      design.md     how it's built (optional, only when not obvious)
      tasks.md      checklist while implementing (temporary, delete when implemented)
      *.md          sub-specs, e.g. channels/telegram.md
  decisions/        architecture decision records (why things are the way they are)
  _templates/       spec, design, tasks, adr
```

## Workflow

1. **Write or change the spec** (the `architect` agent, or copy `_templates/spec.md`). Status `draft`.
2. **Review** the requirements and acceptance criteria. When agreed, set status `approved`.
3. **Generate the code** (the `developer` agent). The agent implements only what the spec
   says, writes a test per acceptance criterion, and fills in the traceability table.
4. **Verify** (the `code-reviewer` agent and `SpecCoverageTests`): every requirement maps to code and a passing test. Status `implemented`.
5. Behaviour changes later? Back to step 1 — edit the spec, bump `version`, then regenerate.

## Conventions

- Requirement ids: `<PREFIX>-<NNN>`, e.g. `DRF-004`. Never reuse or renumber; mark removed ones as *Removed*.
- Requirements use EARS-style wording: *When &lt;trigger&gt;, the system shall &lt;response&gt;.*
- Every requirement has at least one acceptance criterion (`DRF-004.a`, Given / When / Then).
- Tests reference requirement ids with `[Trait("Req", "DRF-004")]`; run one with
  `dotnet test --solution SupportHub.slnx -- --filter-trait "Req=DRF-004"`.
- Statuses: `draft` → `approved` → `implemented` (→ `deprecated`).
- The API contract `capabilities/api/openapi.json` is generated on build; a diff in it is an API change (API-004).

## Index

| Capability | Prefix | Status |
| --- | --- | --- |
| [Non-functional](product/non-functional.md) | NFR | implemented |
| [Channels](capabilities/channels/spec.md) · [Telegram](capabilities/channels/telegram.md) | CHN | implemented |
| [WhatsApp](capabilities/channels/whatsapp.md) · [Instagram](capabilities/channels/instagram.md) · [Viber](capabilities/channels/viber.md) · [Meta webhooks](capabilities/channels/meta.md) · [Reply window](capabilities/channels/reply-window.md) | CHN | implemented |
| [Inbox and replies](capabilities/inbox/spec.md) | INB | implemented |
| [AI drafts](capabilities/drafts/spec.md) | DRF | implemented |
| [Assistant rules](capabilities/assistant-rules/spec.md) · [eval cases](../test-cases/assistant-rules.md) | AST | implemented |
| [Knowledge](capabilities/knowledge/spec.md) · [design](capabilities/knowledge/design.md) | KNW | implemented |
| [Confluence webhook](capabilities/knowledge/confluence-webhook.md) · [tasks](capabilities/knowledge/tasks.md) | KNW | draft |
| [Jobs and coordination](capabilities/jobs/spec.md) | JOB | implemented |
| [API and realtime](capabilities/api/spec.md) · [openapi.json](capabilities/api/openapi.json) | API | implemented |
| [Admin UI](capabilities/admin-ui/spec.md) | UI | implemented |
| [Image descriptions](capabilities/images/spec.md) · [design](capabilities/images/design.md) | IMG | implemented |
| [Tenants](capabilities/tenancy/spec.md) · [catalog](capabilities/tenancy/catalog.md) · [design](capabilities/tenancy/design.md) | TEN | implemented |
| [Sign-in, sessions and roles](capabilities/auth/spec.md) | AUTH | implemented |
| [LLM evaluations](capabilities/evals/spec.md) · [design](capabilities/evals/design.md) · [tasks](capabilities/evals/tasks.md) · [cases](../test-cases/eval-cases/) | EVL | approved |

Decisions: [decisions/README.md](decisions/README.md). `../omnichannel-support-plan.md` is the original planning
document; these specs supersede it.
