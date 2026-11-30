# 0011 — Traces in Grafana Tempo with OpenTelemetry; logs stay in Elasticsearch

- Status: accepted
- Date: 2026-11
- Supersedes: the tracing part of [0010](0010-elastic-stack-and-grafana.md) (Elastic APM agent and APM Server).
  Logs in Elasticsearch via Serilog, Grafana dashboards, cost tables and alerts from 0010 stay.

## Context

With Kibana removed (0010), Elastic APM traces could only be shown in Grafana as a table of spans: no timeline, no
search by duration or attribute, and APM Server was needed only to feed that table. Grafana has a native trace store,
Tempo, with a trace timeline view, TraceQL search and links between traces and logs.

## Decision

- **Traces:** the app records them with the OpenTelemetry SDK (incoming webhooks and non-GET API calls, outgoing HTTP
  calls, SupportHub's own `ActivitySource` spans) and sends them over OTLP directly to **Grafana Tempo** (single binary,
  local storage, `docker/tempo/tempo.yaml`). No Collector, no custom exporter. Settings: section `Tracing`.
- **Logs:** unchanged — Serilog's Elastic sink writes ECS documents to Elasticsearch. Serilog takes `trace.id` and
  `span.id` from the current trace, so every log line still points at its trace.
- **Grafana** has two data sources: Elasticsearch (logs) and Tempo (traces). A log line's `trace.id` opens the trace
  view; a span's *Logs for this span* queries Elasticsearch for `trace.id`. The span-table Trace dashboard is gone.
- **Retention:** logs 15 days, declared in Elasticsearch's file-based settings
  (`docker/elasticsearch/operator/settings.json`: ILM policy `supporthub-logs` + the `logs-supporthub` index template
  that attaches it to every new backing index, both reserved); traces 5 days (`block_retention`). No setup container
  and no retention code in the app.

## Consequences

- One click from a log line to a timeline of the whole request or background step, and back.
- TraceQL finds traces by duration, attributes (model, tokens, cost) or errors.
- OTLP is used again, but only from the app to Tempo (no Collector container).
- Logs and traces live in two stores; Grafana joins them by trace id.
- Trace-based numbers (Claude response time and failures by model, Ollama embedding time) come from TraceQL metrics
  (Tempo's metrics generator, local-blocks processor), so they cover the trace retention (5 days); no Prometheus.
- Tempo's AGPL-3.0 licence is fine for running it internally.
