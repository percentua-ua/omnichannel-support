# 0009 — Traces carried through MongoDB, dashboards provisioned from files

- Status: superseded by [0010](0010-elastic-stack-and-grafana.md) (the trace context stored in MongoDB stays)
- Date: 2026-11

## Context

[ADR 0008](0008-opentelemetry-logs.md) ships logs only. A conversation crosses three processes that never share a
call stack: the webhook stores the message, `DraftWorker` claims the conversation seconds later, and `JobWorker`
claims the `send_reply` job after an operator approves. Without a shared id the log lines of one customer message cannot
be put together, and a failed send only names a job id. Seq dashboards and alerts were also only creatable by hand
in the UI, so every environment drifted.

## Decision

- The API also exports **traces** over OTLP/gRPC (same endpoint and Collector as logs; the Collector gains a `traces`
  pipeline to Seq). Instrumented: incoming webhooks and non-GET `/api` calls, outgoing `HttpClient` calls (Meta,
  Telegram, Viber, Anthropic, Voyage, Ollama), and our own `SupportHub` `ActivitySource` (`inbox.ingest`,
  `draft.generate`, `job <type>`). Log records written inside a span carry its trace and span id.
- Work handed over through MongoDB stores the W3C `traceparent` of the operation that created it:
  `conversations.draftTraceParent` (set by ingest) and `jobs.traceParent` (set on enqueue). The worker that claims it
  starts its span with that parent, so *message → draft* is one trace and *approval → send (all attempts)* is another.
- `ConversationId` is the business correlation id that joins those traces: it is a span attribute
  (`supporthub.conversation_id`) and a log scope/property on every draft, reply and job log.
- Seq signals, dashboards and alerts live as `seqcli` templates in `docker/seq/templates` and are imported by the
  one-shot `seq-setup` Compose service. Changes are made in those files, not in the Seq UI.

## Consequences

- One search in Seq (`ConversationId = '…'`) shows every log line and both traces of a conversation.
- Two optional fields on stored documents; old documents without them simply start a new trace.
- Outgoing HTTP calls send a `traceparent` header to third parties; it carries no business data.
- A template edited in the Seq UI is overwritten on the next `seq-setup` run; export it back to the folder
  (`seqcli template export`) to keep it.
- Alert emails go through Seq's SMTP app; `seq-setup` creates that channel from `SEQ_SMTP_*`/`SEQ_ALERT_EMAIL_TO`
  in `.env` (templates reference it as `arg("notificationAppInstanceId")`), so SMTP credentials stay out of the repo.
- Metrics remain out of scope.
