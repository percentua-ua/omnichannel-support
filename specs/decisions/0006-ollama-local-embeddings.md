# 0006 — Ollama as a local embeddings provider

- Status: accepted
- Date: 2026-11

## Context

[0004](0004-claude-and-voyage.md) puts embeddings on Voyage AI. Developers and small installations want to
index and search the knowledge base without a paid API key, and some knowledge must not leave the machine.
Ollama runs open embedding models locally over plain HTTP. `bge-m3` is multilingual (Ukrainian, Russian,
English) and produces 1024-dimensional vectors, the same size as `voyage-3.5`.

## Decision

- Embeddings get a provider switch, `Embeddings:Provider`: `Voyage` (default, as in 0004) or `Ollama`.
- Ollama is called over `POST /api/embed` with `bge-m3` by default and needs no API key. It runs next to the
  app (natively or as a container); it is not part of the default Docker Compose stack.
- Reranking stays on Voyage. With Ollama and no `Voyage:ApiKey`, search returns results in rank-fusion order.
- Claude stays the only generation model.

## Consequences

- Search works offline and free with Ollama; quality depends on the local model, and there is no reranker
  unless a Voyage key is also set.
- Switching provider or model changes `embeddingModel`, so the next sync re-indexes every document (KNW-010).
  A model with a different vector size also needs the vector index updated (KNW-020).
- The Ollama server's speed depends on the host; the first request after idle loads the model (seconds).
