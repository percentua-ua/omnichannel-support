# 0008 — OpenTelemetry logs via OTLP gRPC

- Status: superseded by [0010](0010-elastic-stack-and-grafana.md)
- Date: 2026-11

## Context

We need searchable operational logs in local Docker and later in production, without coupling the API to a specific log vendor. The team chose OpenTelemetry so backends can change behind one export protocol.

## Decision

- The API emits logs through the OpenTelemetry .NET SDK and exports them with **OTLP/gRPC** (`OTEL_EXPORTER_OTLP_ENDPOINT`, default port `4317`).
- A separate **OpenTelemetry Collector** receives OTLP and forwards logs to **Seq** (OTLP/HTTP ingest on Seq; Seq requires HTTPS for gRPC ingest, which we avoid on the local Docker network).
- Export is enabled only when `OTEL_EXPORTER_OTLP_ENDPOINT` is set. Console logging remains unchanged.
- Traces and metrics are out of scope for this decision; the same Collector can gain those pipelines later.

## Consequences

- `docker compose` runs `otel-collector` and `seq`; the API points at `http://otel-collector:4317`.
- Host-run API uses `http://localhost:4317` when the Collector is up.
- Prod can swap Seq for another backend by changing Collector config only.
