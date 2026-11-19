# 0004 — Claude for generation, Voyage for embeddings

- Status: accepted
- Date: 2026-11

## Context

Anthropic doesn't offer an embeddings API. We need multilingual retrieval (Ukrainian, Russian, English).

## Decision

- Drafts: Claude via the Messages API, structured output through a forced tool call (`submit_draft`), prompt caching on the system prompt.
- Query rewrite: a smaller Claude model.
- Embeddings and reranking: Voyage AI (`voyage-3.5`, `rerank-2.5`), called over plain HTTP.

## Consequences

- Two AI providers and two API keys.
- Changing the embedding model triggers a full re-index (tracked per sync source); changing dimensions needs a new vector index.
