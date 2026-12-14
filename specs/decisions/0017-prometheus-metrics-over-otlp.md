# 0017 — Metrics in Prometheus, pushed over OTLP (HTTP/protobuf); MongoDB traced and health-checked

- Status: accepted
- Date: 2026-12
- Extends: [0011](0011-tempo-for-traces.md) (traces in Tempo, logs in Elasticsearch). Implements step 1, 2 (MongoDB
  part) and 4 of [docs/prometheus-plan.md](../../docs/prometheus-plan.md).

## Context

Trace-based numbers (TraceQL metrics) cover only Tempo's 5 days, MongoDB calls were invisible in traces, and nothing
told Docker or an orchestrator whether the API could reach MongoDB. MongoDB is the only infrastructure dependency
(0001), so its load is the first thing worth keeping for weeks.

## Decision

- **Store:** Prometheus (single binary in Compose, 90-day retention, `docker/prometheus/prometheus.yml`).
- **Transport:** the app **pushes** with the OpenTelemetry OTLP exporter over **HTTP/protobuf** to Prometheus's native
  OTLP receiver (`--web.enable-otlp-receiver`), the same model as traces to Tempo: no scrape endpoint, no Collector.
  Settings: section `Metrics` (`OtlpEndpoint` = full `/api/v1/otlp/v1/metrics` URL; empty = off).
- **MongoDB load metrics:** OpenTelemetry database client metrics (`db.client.operation.duration`,
  `db.client.connection.count`, `db.client.connection.wait_time`) recorded from the driver's command and pool events
  (`MongoMetrics`). Labels are names only (command, collection, database, error type), never command text.
- **MongoDB tracing:** the driver's built-in OpenTelemetry source, with `QueryTextMaxLength = 0`, and MongoDB spans kept
  only under an app span (`MongoRootSpanFilter`), so polling does not flood Tempo.
- **Health:** `GET /health` (liveness, unchanged) and `GET /health/ready` (readiness, ASP.NET Core health checks; MongoDB
  ping). Served by `SystemController` like every other route; the Compose API healthcheck uses readiness.

## Consequences

- MongoDB load has 90 days of history, queryable with PromQL and charted on the *MongoDB load* dashboard.
- One more container (~100 MB) and one more Grafana data source.
- The *Performance* dashboard still uses TraceQL metrics (5 days); moving it needs Claude/Ollama metrics or Tempo span
  metrics written to Prometheus (plan step 5).
- Pull-based tooling (a `/metrics` endpoint, `mongodb_exporter` for server-side stats) can be added beside the push
  path later without changing it.
