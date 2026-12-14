# Decision records

Why things are the way they are. One file per decision: `NNNN-short-title.md` from `../_templates/adr.md`.
Decisions are never edited after acceptance — a new record supersedes an old one.

| # | Decision | Status |
| --- | --- | --- |
| [0001](0001-mongodb-only.md) | MongoDB as the only infrastructure | accepted |
| [0002](0002-telegram-bot-account.md) | Telegram bot instead of a user account | accepted; polling superseded by 0012 |
| [0003](0003-draft-first.md) | Draft-first: a human approves every AI reply | accepted |
| [0004](0004-claude-and-voyage.md) | Claude for generation, Voyage for embeddings | accepted |
| [0005](0005-markdown-knowledge-source.md) | Markdown folder as a free knowledge source | accepted |
| [0006](0006-ollama-local-embeddings.md) | Ollama as a local embeddings provider | accepted |
| [0007](0007-structured-output-for-drafts.md) | Structured outputs instead of a forced tool call for drafts | accepted |
| [0008](0008-opentelemetry-logs.md) | OpenTelemetry logs via OTLP gRPC → Collector → Seq | superseded by 0010 |
| [0009](0009-tracing-and-provisioned-dashboards.md) | Traces carried through MongoDB, Seq dashboards provisioned from files | superseded by 0010 |
| [0010](0010-elastic-stack-and-grafana.md) | Logs and traces in the Elastic Stack (Elastic packages), dashboards and alerts in Grafana | accepted; tracing superseded by 0011 |
| [0011](0011-tempo-for-traces.md) | Traces in Grafana Tempo with OpenTelemetry; logs stay in Elasticsearch | accepted |
| [0012](0012-telegram-webhook-only.md) | Telegram updates by webhook only, locally through a tunnel | accepted |
| [0013](0013-uploaded-knowledge-and-daily-sync.md) | Uploaded knowledge files in MongoDB; knowledge sync once a day | accepted |
| [0014](0014-multi-tenancy.md) | Tenants: one app with an ambient tenant context, a database per tenant, tenant in the URL path | accepted |
| [0015](0015-google-sign-in-and-config-roles.md) | Google sign-in, server-stored bearer sessions, users and roles in configuration | accepted |
| [0016](0016-offline-llm-evals.md) | LLM evaluations run on demand, outside the default test run | accepted |
| [0017](0017-prometheus-metrics-over-otlp.md) | Metrics in Prometheus over OTLP (HTTP/protobuf); MongoDB traced and health-checked | accepted |
