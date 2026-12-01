# 0003 — Draft-first: a human approves every AI reply

- Status: accepted
- Date: 2026-11

## Context

Wrong answers about refunds, prices or health are costly. We have no data yet on how accurate drafts are.

## Decision

The AI only produces drafts; an operator approves, edits or rejects each one. Drafts carry citations, confidence and a
`needs_human` flag so operators can prioritise.

## Consequences

- Response time depends on operator availability.
- Approve/edit/reject decisions become labelled data for evaluating quality.
- Auto-send for selected low-risk topics may follow once evals show it is safe (new decision record).
