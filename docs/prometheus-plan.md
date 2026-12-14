# Prometheus for SupportHub: a plan for metrics

Nov 30, 2026

> **Status (Dec 2026):** steps 1, 2 (MongoDB metrics only; ASP.NET Core, HttpClient and runtime metrics not yet)
> and 4 (data source and a *MongoDB load* dashboard, no alert rules yet) are done. See
> [ADR 0017](../specs/decisions/0017-prometheus-metrics-over-otlp.md) and the README's Observability section.

## What Prometheus would add

SupportHub does not need Prometheus today; this is the plan for when it does. Prometheus stores **metrics**: numbers sampled every few seconds (requests per second, queue depth, memory, tokens used), kept cheaply for weeks and queried with PromQL.

| Signal | Store today | Answers | Kept |
| --- | --- | --- | --- |
| Logs | Elasticsearch | What happened, to which conversation, with which error | 15 days |
| Traces | Tempo | Where one request or job spent its time | 5 days |
| Metrics | none (counted from logs and traces) | How much, how fast, how full, over time | would be 15 to 90 days |

Today the dashboards count log lines (Elasticsearch) or compute numbers from spans (Tempo TraceQL metrics). That works at this size, but each chart scans raw events, numbers vanish with the traces after 5 days, and things that never log (memory, thread pool, queue depth, Mongo connections) are invisible.

## Target setup

Prometheus would be one more container beside Elasticsearch and Tempo, fed by the same OpenTelemetry SDK the app already uses, and read by the same Grafana.

```mermaid
flowchart LR
  API[SupportHub API<br/>Serilog, OpenTelemetry] -- logs --> ES[(Elasticsearch<br/>15 days)]
  API -- traces --> T[(Tempo<br/>5 days)]
  API -- metrics, OTLP --> P[(Prometheus, NEW<br/>30 days)]
  X[DB exporters<br/>Mongo, Elasticsearch] -- scraped --> P
  T -. span metrics, optional .-> P
  ES --> G[Grafana<br/>dashboards, alerts]
  T --> G
  P --> G
```

Nothing existing is removed: logs stay in Elasticsearch, traces in Tempo, and today's dashboards and alerts keep working.

## Metrics to collect

Most metrics come free from OpenTelemetry instrumentation the app already uses for traces; the business counters are a small `Meter` added next to the existing `ActivitySource`.

| Group | Metric (proposed name) | Labels | Source |
| --- | --- | --- | --- |
| HTTP | `http.server.request.duration` | route, method, status | ASP.NET Core instrumentation (built in) |
| Outgoing calls | `http.client.request.duration` | host, status | HttpClient instrumentation: Claude, Meta, Telegram, Viber, Ollama |
| .NET runtime | GC heap size, GC count, thread pool queue, exceptions |  | Runtime instrumentation package |
| Inbox | `supporthub.messages.received` | channel | New counter in `InboxIngestService` |
| Delivery | `supporthub.replies.sent`, `supporthub.replies.failed` | channel | New counters in `SendReplyJobHandler` |
| Jobs | `supporthub.jobs.queued` (gauge), `supporthub.job.attempts` | job type | New, read from the `jobs` collection |
| Drafts | `supporthub.drafts.generated`, `supporthub.draft.duration` | outcome (pending, needs human, failed) | New, in `DraftWorker` |
| LLM | `gen_ai.client.token.usage`, `supporthub.ai.cost_usd` | model, operation, token type | New, in `AnthropicClient` (same values as today's log line) |
| MongoDB | connections, operations, replication lag |  | mongodb\_exporter container |
| Elasticsearch | heap, disk, indexing rate |  | elasticsearch\_exporter container |

Keep labels low-cardinality: channel, model and status are fine; conversation id or customer id must never be a label (that is what logs and traces are for).

## Dashboards, alerts and service-level goals

The main gain is alerts on things that are slow or full before they fail, and goals tracked over a month rather than 5 days.

| Kind | Example | Why it needs metrics |
| --- | --- | --- |
| Alert | Job queue older than 10 minutes, or growing for 15 minutes | Queue depth never appears in logs |
| Alert | Reply delivery failure rate above 5% for 10 minutes, per channel | Rate over time is cheap in PromQL |
| Alert | API memory above 80% of its limit; Elasticsearch disk above 85% | Resource numbers only exist as metrics |
| Alert | Claude spend today above a set budget | Running total without scanning logs |
| Goal | 99% of customer messages ingested within 5 seconds, over 30 days | Needs 30 days of history; traces keep 5 |
| Goal | 95% of drafts ready within 15 seconds of the last customer message | Same |
| Goal | 99.5% of replies delivered on the first or second attempt | Same |
| Dashboard | Service health: request rate, errors, p95 latency per endpoint | Faster than counting log lines |
| Dashboard | Runtime: memory, GC, thread pool, Mongo connections | New data |

Existing log- and trace-based panels stay; metrics panels sit beside them in the same Grafana. The goals and thresholds above are starting points to tune with real traffic.

## Footprint and cost

One small container, no licence cost: Prometheus is Apache-2.0 open source. The numbers below are rough estimates for SupportHub's size, to check after a week of running.

| Item | Estimate |
| --- | --- |
| Containers added | `prometheus`; optionally `mongodb-exporter` and `elasticsearch-exporter` |
| Active series | About 2,000 (app, runtime, two exporters) |
| Sample interval | 15 seconds |
| Disk | About 20 MB a day, so about 300 MB at 15 days or 1.8 GB at 90 days |
| Memory | About 150 to 300 MB |
| App overhead | Counters in memory; one metrics export every 15 to 60 seconds |

Retention is one start flag (`--storage.tsdb.retention.time=30d`), the same file-based approach as Elasticsearch and Tempo, with no setup container.

## When to adopt it, and the rollout

Adopt Prometheus when any one of these becomes true; until then, logs and TraceQL metrics are enough.

- More than one API instance runs, so per-instance health matters.
- Someone needs service-level goals or trends over more than 5 days.
- An outage happened that a queue, memory or disk alert would have caught.
- Dashboards that count log lines become slow (millions of lines a day).

Rollout, about one to two days of work:

1. Add a `prometheus` service to `docker-compose.yml` with the OTLP receiver on (`--web.enable-otlp-receiver`) and a retention flag; data in a named volume.
2. In `ObservabilityExtensions.cs`, add `.WithMetrics(...)` beside `.WithTracing(...)`: ASP.NET Core, HttpClient and runtime instrumentation, the `SupportHub` meter, and the OTLP exporter pointed at Prometheus. The app pushes, as it does to Tempo; no Collector, no scrape endpoint.
3. Add the business counters from the table above, starting with delivery and drafts.
4. Add a Prometheus data source to `docker/grafana/provisioning/datasources/`, a *Service health* dashboard JSON, and the new rules in `provisioning/alerting/supporthub.yaml`.
5. Optionally let Tempo's metrics generator write span metrics and the service graph to Prometheus (`remote_write` in `tempo.yaml`), which turns on Grafana's service map.
6. Write ADR 0012 and update `docs/observability-guide.md` and the README.

Check the current versions of the OpenTelemetry runtime instrumentation package and of Prometheus's OTLP receiver before starting.
