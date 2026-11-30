# 0010 — Logs and traces in the Elastic Stack with Elastic's packages, dashboards and alerts in Grafana

- Status: accepted; tracing part superseded by [0011](0011-tempo-for-traces.md)
- Date: 2026-11
- Supersedes: [0008](0008-opentelemetry-logs.md), [0009](0009-tracing-and-provisioned-dashboards.md) (Seq, OTLP and
  the OpenTelemetry Collector). The trace context stored in MongoDB from 0009 stays.

## Context

The team standardises on Elasticsearch for storing operational data and on Grafana for dashboards, search and
alerting. Running an OpenTelemetry Collector and writing our own export code adds a component and code to
maintain; Elastic ships supported .NET packages for both logs and traces.

## Decision

- **Logs:** Serilog with `Elastic.Serilog.Sinks` writes every `ILogger` record as an ECS document straight to the
  Elasticsearch data stream `logs-supporthub-default`; `Elastic.Apm.SerilogEnricher` adds `trace.id`,
  `transaction.id` and `span.id`. Configured entirely in the `Serilog` section of appsettings.
- **Traces:** the Elastic APM .NET agent (`Elastic.Apm.NetCoreAll`, section `ElasticApm`) traces incoming requests and
  outgoing HTTP calls and, through its OpenTelemetry bridge, SupportHub's own `ActivitySource` spans; it sends them to
  APM Server, which stores them in `traces-apm*`. Only webhooks and non-GET API calls are kept.
- **No OTLP, no Collector, no custom exporter.**
- **Grafana** (data source: Elasticsearch) holds the dashboards, the daily/monthly AI cost tables and the alert rules
  with the email contact point and a Trace dashboard; all of it is provisioned from files in `docker/grafana`.
- **No Kibana** (saves ~750 MB locally): Grafana's Explore covers log search; a trace is shown as a table of its spans.
- **Retention:** logs 30 days through the ILM policy `supporthub-logs` (created by `docker/elasticsearch/setup.sh`),
  traces 10 days and APM aggregates 90 days (APM Server defaults).
- **AI spend** is logged per Claude call with an estimated USD cost computed from `Anthropic:Prices`, so dashboards only
  sum one field and price changes are configuration.

## Consequences

- One search in Grafana for `labels.ConversationId` shows every log line of a conversation; each line links to its
  trace on the Trace dashboard. There is no trace waterfall view; adding Kibana back brings Elastic's APM screens.
- Field names follow ECS: text arguments under `labels.*`, numbers under `metadata.*`, `message`, `log.level`,
  `log.logger`, `trace.id`. Enums must be logged as text, otherwise they are written as numbers.
- Local memory use is about 2 GB for the whole stack.
- APM Server is one more container; without it the app still runs (traces are dropped, logs still arrive).
- Changing a dashboard or alert means editing its file; UI edits are not saved back.
- Metrics are not configured yet.
