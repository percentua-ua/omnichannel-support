# 0007 — Structured outputs instead of a forced tool call for drafts

- Status: accepted (supersedes the "forced tool call" part of [0004](0004-claude-and-voyage.md))
- Date: 2026-11

## Context

[0004](0004-claude-and-voyage.md) produces the draft JSON by forcing the `submit_draft` tool
(`tool_choice: {type: "tool"}`). The configured draft model, `claude-sonnet-5-5`, rejects forced tool use with
HTTP 400 (`tool_choice: type "tool" and "any" are not supported for this model`), so no draft can be generated.
The forced call only existed to get schema-valid JSON back.

## Decision

- Drafts use Messages API structured outputs: `output_config.format = {type: "json_schema", schema: …}` with the
  same fields as before (`answer`, `source_ids`, `confidence`, `needs_human`, `reason`, `language`). The response's
  text block is the JSON object.
- The schema follows the structured-output limits: `additionalProperties: false`, every field required, no numeric
  constraints (`confidence` is clamped to 0–1 in code).
- The default `Anthropic:MaxTokens` rises to 8000, because current models think before answering and thinking
  counts towards `max_tokens`.
- Everything else in 0004 stays (Claude via the Messages API, prompt caching on the system prompt).

## Consequences

- Works on every model that supports structured outputs, including the ones without forced tool use.
- A response cut off by `max_tokens` or declined (`stop_reason: refusal`) is reported as a draft error (DRF-009)
  instead of being parsed.
