# 0005 — Markdown folder as a free knowledge source

- Status: accepted
- Date: 2026-11

## Context

Confluence Free (10 users, 2 GB) works but adds an account and API token; the demo and small teams need something simpler.

## Decision

Support a Markdown folder (ideally a git repository) as a knowledge source next to Confluence, behind the same
`IKnowledgeSource` contract. Document versions are content hashes.

## Consequences

- Knowledge changes are reviewed like code (pull requests).
- Other tools (BookStack, Wiki.js, Notion, Google Docs) can be added as further `IKnowledgeSource` implementations.
