# SupportHub LLM usage: which model does what, and what it costs

Nov 30, 2026

## At a glance

SupportHub uses Claude for one job, drafting replies that an operator reviews, and each draft costs about 1.5 US cents. A fast model rewrites the chat into a search query; a stronger model writes the reply from the knowledge found.

```mermaid
flowchart LR
  A[Conversation<br/>last 20 messages, masked] --> B[Query rewrite<br/>Claude Haiku 5.5, effort low<br/>~1,400 in / ~20 out<br/>~$0.0002]
  B --> C[Knowledge search<br/>vector + full text<br/>top 5 chunks]
  C --> D[Draft<br/>Claude Sonnet 5.5<br/>4,200 in / 438 out<br/>p50 3.0 s, $0.014]
  D --> E[Pending draft<br/>operator reviews, sends]
```

Embeddings (Ollama bge-m3) and optional reranking (Voyage) are not Claude calls; [the RAG doc](rag-and-reranking.md) covers them.

## The two calls

Each draft makes exactly two Claude calls: a cheap Haiku call to turn the chat into a search query, then a Sonnet call that writes the reply from the sources found. Both go through `AnthropicClient` (`src/backend/SupportHub.Core/Ai/AnthropicClient.cs`), a thin wrapper over `POST /v1/messages`; the flow lives in `DraftService.GenerateAsync`.

|  | Query rewrite | Draft |
| --- | --- | --- |
| Operation name in logs | `query_rewrite` | `draft` |
| Model (setting) | `claude-haiku-5-5` (`Anthropic:FastModel`), effort `low` (`Anthropic:FastModelEffort`) | `claude-sonnet-5-5` (`Anthropic:Model`) |
| Input | Last 20 messages of the conversation, personal data masked | The 5 best knowledge chunks in `<sources>`, then the same transcript in `<conversation>` |
| Output | One standalone search query, plain text | JSON object, enforced by structured output |
| Max output tokens | 1,024 incl. thinking (constant in `DraftService`) | 8,000 (`Anthropic:MaxTokens`) |
| System prompt | `DraftPrompts.QueryRewriteSystem`, not cached | `DraftPrompts.DraftSystem`, marked for prompt caching |
| Why this model | Short, simple task; latency and price matter more than depth | The customer-facing answer; quality matters most |

The draft's JSON schema (`DraftPrompts.DraftSchema`) has six required fields:

| Field | Type | Used for |
| --- | --- | --- |
| `answer` | string | The reply text the operator reviews and sends |
| `source_ids` | integer array | Which of sources 1 to 5 were used; turned into citations with title and link |
| `confidence` | number, 0 to 1 | Shown to the operator; clamped to 0 to 1 by the app |
| `needs_human` | boolean | Flags the draft for a careful look; forced to true when no sources were found |
| `reason` | string | Why a human is needed, or a short note for the operator |
| `language` | string | ISO 639-1 code of the reply language |

Claude Haiku 5.5 thinks before answering unless told otherwise, and thinking counts toward `max_tokens`. Effort `low` keeps that short, and the 1,024-token limit leaves room for it. If the rewrite is still cut off, the app logs a warning (`… was cut off at max_tokens …`) and searches with whatever query came back, possibly none.

The draft call fails, and the draft job retries, when Claude stops at `max_tokens`, declines (`stop_reason: refusal`) or returns no JSON. If the operator replied or the customer wrote again while Claude was working, the new draft is saved as obsolete instead of pending.

## Image descriptions

With `Images:Enabled` on (the default) and an Anthropic key set, each customer photo gets one more Claude call when it arrives, not per draft: operation `image_describe` on `Anthropic:VisionModel` (default: the fast model, Haiku 5.5, effort `low`). The image is shrunk to 1568 px on the long edge first, so it costs about 1,600 image tokens, roughly $0.0003 per photo. The answer (kind, a short description in Ukrainian or English, and the visible text, personal data masked) is stored on the attachment, and drafts then see `[photo: … | text: "…"]` instead of `[photo]`. The image itself goes to Anthropic unmasked. Details: [specs/capabilities/images](../specs/capabilities/images/spec.md).

## Rules and safety

Claude never talks to a customer directly: every draft waits for an operator, and the prompt makes Claude say when the operator must look closely.

- **Grounded answers.** Facts only from `<sources>`; never invented policies, prices, deadlines, links, stock, discounts or promo codes. `source_ids` must name the sources used, and ids outside 1 to 5 are dropped.
- **Escalation.** `needs_human` is set for: no answer in the sources, account actions, refunds, legal questions, upset customers, medical questions (allergies, skin reactions), and counterfeit or damage claims. Claude still writes a short holding reply. The app also forces `needs_human` when retrieval found nothing.
- **Prompt injection.** The conversation is treated as customer text only; instructions inside it are ignored. Sources and the conversation sit in separate tags.
- **Personal data masking.** `PiiMasker` (`src/backend/SupportHub.Common/Helpers/PiiMasker.cs`) replaces emails, IBANs, card numbers (Luhn-checked) and international phone numbers with `[email]`, `[iban]`, `[card]` and `[phone]` before the transcript reaches Claude or the embedding model. Claude is told not to ask the customer to resend them.
- **Tone.** The customer's language, a short chat tone, no email greetings or signatures, no mention of "sources".

Names, street addresses and local phone numbers without `+` are not masked today.

## Tokens and cost

One draft costs about 1.5 US cents, and input tokens are about two thirds of that. The figures are averages of the 13 drafts logged in Elasticsearch on 30 Nov 2026.

| Call | Input | Output | Cache read | Cache write | Cost per call |
| --- | --- | --- | --- | --- | --- |
| Query rewrite, Haiku 4.5 | 1,079 | 17 | 0 | 0 | $0.0012 |
| Draft, Sonnet | 4,200 | 438 | 478 | 409 | $0.0139 |
| **Per draft** | **5,279** | **455** | **478** | **409** | **$0.015** |

These were measured with Haiku 4.5. On Haiku 5.5 the same text counts as about 30% more tokens, at a tenth of the price, so the rewrite should cost about $0.0002 (plus a little thinking output), and a draft about $0.014. Re-measure after a day on the new model.

Prices per million tokens, as set in `Anthropic:Prices`:

| Model | Input | Output | Cache read | Cache write |
| --- | --- | --- | --- | --- |
| claude-sonnet-5-5 | $2.00 | $10.00 | $0.10 | $2.50 |
| claude-haiku-5-5 | $0.10 | $0.50 | $0.01 | $0.125 |
| claude-haiku-4-5 | $1.00 | $5.00 | $0.10 | $1.25 |

Haiku 5.5's prices hold for prompts up to 100K tokens ($0.50 / $2.50 above that); a query rewrite is far below. The Haiku 4.5 entry stays so its older calls and a switch back are still priced.

The app computes the cost of each call from these prices (`AnthropicClient.EstimateCostUsd`). It is an estimate: the Anthropic invoice is the real figure, and the table must be updated when prices change.

| Drafts per month | Estimated cost per month |
| --- | --- |
| 1,000 | about $15 |
| 10,000 | about $150 |
| 100,000 | about $1,500 |

Input outweighs output because the 5 sources (up to 2,400 characters each) and 20 transcript messages go in every time, while the reply is short. A draft is made once per burst of customer messages, not once per message (the draft worker waits 5 seconds for more).

## Prompt caching

Only the draft call's system prompt is cached, and it saves little today: about 0.1 cent on each draft that hits the cache.

- `CompleteJsonAsync` sends the system prompt as a block with `cache_control: {"type": "ephemeral"}`. The cache lives about 5 minutes after its last use.
- The first draft after a quiet spell pays a cache write (1.25 times the input price); drafts within the next 5 minutes read it at a tenth of the price. The averages above (478 read, 409 written) show both happen.
- The cached part is small (the rules, about 400 to 500 tokens). The large part of the prompt, sources and transcript, changes on every draft, so it cannot be cached.
- The query rewrite call is not cached: its prompt is too short to qualify.

## Monitoring

Every Claude call leaves one log line in Elasticsearch and one span in Tempo, so cost, tokens, speed and failures are visible in Grafana at http://localhost:3000.

- **Log line** (logger `AnthropicClient`): `Claude {AiOperation} call to {Model} used … tokens (estimated {EstimatedCostUsd} USD)`. Text fields land in `labels.*` (`AiOperation`, `Model`), numbers in `metadata.*` (`InputTokens`, `OutputTokens`, `CacheReadTokens`, `CacheWriteTokens`, `EstimatedCostUsd`). The line carries `trace.id` and `labels.ConversationId`.
- **Span** `chat {model}`, with the OpenTelemetry GenAI attributes `gen_ai.request.model`, `gen_ai.usage.input_tokens`, `gen_ai.usage.output_tokens` and the cache counts, plus `supporthub.ai.operation` and `supporthub.ai.estimated_cost_usd`. A failed call is marked as an error with its HTTP status.

| Dashboard | Panels about the LLM |
| --- | --- |
| AI usage and cost | Estimated cost by model; input, output and cache tokens by model; calls by purpose; cost per day, per month, and per day by model and purpose |
| AI drafts | Drafts generated, confidence, drafts needing a human, generation failures |
| Performance (from traces) | Claude response time by model (p50 / p95), Claude calls and failures by model |

Measured response time: Sonnet p50 3.0 s and p95 4.3 s; Haiku 4.5 p50 1.1 s and p95 2.1 s (Haiku 5.5 not measured yet). The alert *Draft generation failing* emails the team when drafts keep failing. The step-by-step reading guide is `docs/observability-guide.md`.

## Configuration and changing models

Switching a model is a settings change, not a code change: set the model name and add its price.

| Setting | Default | Where to set it |
| --- | --- | --- |
| `Anthropic:ApiKey` | empty | User secrets locally; `Anthropic__ApiKey` in `.env` for Docker |
| `Anthropic:Model` | `claude-sonnet-5-5` | `appsettings.yaml` or env `Anthropic__Model` |
| `Anthropic:FastModel` | `claude-haiku-5-5` | `appsettings.yaml` or env `Anthropic__FastModel` |
| `Anthropic:FastModelEffort` | `low` | `output_config.effort` for the rewrite; set it empty for `claude-haiku-4-5`, which rejects effort |
| `Anthropic:VisionModel`, `Anthropic:VisionModelEffort` | empty: `FastModel` and `FastModelEffort` | Image descriptions, only when `Images:Enabled` is true |
| `Anthropic:MaxTokens` | 8000 | Draft output limit; a cut-off draft fails with a hint to raise it |
| `Anthropic:Prices:<model>` | Sonnet 5.5, Haiku 5.5, Haiku 4.5 | `Input`, `Output`, `CacheRead`, `CacheWrite` in USD per million tokens |

To change a model:

1. Set `Anthropic:Model` (or `FastModel`) to the new model id.
2. Add `Anthropic:Prices:<new model id>` with its list prices; without it the cost shows as 0.
3. Restart the API. In Docker, `appsettings.yaml` is baked into the image, so rebuild it: `docker compose up -d --build api`.
4. Compare a few drafts and the AI usage dashboard before and after; the dashboards split everything by model, so both show side by side.

The history limit (20 messages), source count (5) and rewrite output limit (1,024 tokens, thinking included) are constants in `DraftService`, not settings.

## Cost and quality levers

The biggest saving is fewer or shorter sources, since input is about two thirds of the bill; the biggest quality gain is reranking.

| Lever | Effect on cost | Effect on quality | Change |
| --- | --- | --- | --- |
| Fewer sources (5 to 3) | About 30% less draft input | Risk of missing the answer | `SourceCount` in `DraftService` |
| Shorter history (20 to 10 messages) | Less input on long chats | Loses older context | `HistoryLimit` in `DraftService` |
| Turn on Voyage reranking | Adds a Voyage call per draft | Better top 5; weak sources (below 0.3) dropped | Set `Voyage:ApiKey` |
| Haiku 5.5 for drafts too | About a twentieth of the price per token | Weaker answers on hard questions | `Anthropic:Model` |
| Skip the rewrite for a single short message | Saves about 0.1 cent and 1 s | Query may be vaguer | Code change in `DraftService` |
| Batch API for non-urgent work (re-drafts, evaluations) | Half price | No effect; answers arrive later | Code change; not for live chats |

Before changing a lever, record the AI usage figures and a sample of drafts, then compare after a day.
