# SupportHub observability guide: what to check in Grafana and how it's built

A practical guide to SupportHub's logs, traces, dashboards and alerts. Background and the reasons for the setup:
[Setup and reference](#setup-and-reference) (below),
[ADR 0010](../specs/decisions/0010-elastic-stack-and-grafana.md) and
[ADR 0011](../specs/decisions/0011-tempo-for-traces.md).

## How it's built

The app sends two kinds of evidence to two stores, and Grafana is the one screen that reads both: **logs** (what
happened) go to Elasticsearch, **traces** (how long each step took, in what order) go to Tempo.

```mermaid
flowchart LR
    customers["Customers<br/>Instagram, simulator"] -- messages --> api
    you["You<br/>browser"] -- admin UI --> api
    api["api<br/>inbox, AI drafts, replies, admin UI<br/>logs: Serilog · traces: OpenTelemetry"]
    api -- data --> mongodb["mongodb<br/>business data"]
    api -- logs --> elasticsearch["elasticsearch<br/>logs, 15 days"]
    api -- traces --> tempo["tempo<br/>traces, 5 days"]
    elasticsearch --> grafana["grafana<br/>dashboards, cost tables,<br/>logs, traces, alerts"]
    tempo --> grafana
    grafana -- email --> gmail["Gmail<br/>alert emails"]
    you -- "dashboards, search, traces (localhost:3000)" --> grafana
```

The app writes business data to MongoDB, logs to Elasticsearch and traces to Tempo; you read all of it in Grafana,
which also sends the alert emails.

| Service | What it does | What it stores, and for how long | Address |
| --- | --- | --- | --- |
| api | The app: inbox, AI drafts, sending replies, webhooks, admin UI. Writes logs and traces. | Nothing about itself; business data goes to MongoDB | http://localhost:5080 |
| mongodb | The app's database | Conversations, messages, drafts, jobs, knowledge base | localhost:27017 |
| elasticsearch | Log store | App logs, data stream `logs-supporthub-default`, kept 15 days (set in Elasticsearch's own settings file, `docker/elasticsearch/operator/settings.json`; Elasticsearch deletes old logs itself) | http://localhost:9200 |
| tempo | Trace store | Traces, kept 5 days | http://localhost:3200 (Grafana reads here) |
| grafana | Dashboards, cost tables, log search, trace view, alerts and alert emails | Only its own settings | http://localhost:3000 |

Two things tie the stores together. Every log line carries the **trace id** of the request or background step that
wrote it, and every log line about a conversation carries its **conversation id** (`labels.ConversationId`). With
those, you can jump from a log line to its trace and back, and pull up everything about one customer conversation.

How each piece is fed:

- **Logs:** the app's `ILogger` lines go through Serilog and Elastic's sink straight into Elasticsearch, one document
  per line. Text values land under `labels.*` (conversation id, model, channel), numbers under `metadata.*` (tokens,
  cost, confidence, attempt), the readable text in `message`, the level in `log.level`.
- **Traces:** OpenTelemetry inside the app times each step (the incoming webhook or API call, storing the message,
  generating the draft, each Claude call, the calls to Ollama and Meta, sending the reply) and sends them to Tempo.
- **Grafana:** everything it shows, including dashboards, alert rules and the email settings, is loaded from files
  under `docker/grafana` in the repository.

### Why there is no Logstash

Logstash is a separate pipeline service (input → filter → output) that sits between log sources and Elasticsearch.
Here it would add a hop and about 1 GB of memory without doing anything: Serilog already writes finished, structured
documents (ECS fields, typed numbers, trace id) straight to Elasticsearch, and traces go to Tempo, which Logstash
doesn't handle.

Logstash earns its place when logs need work before they are stored, typically:

| Situation | What Logstash does there |
| --- | --- |
| Logs from systems you don't control (nginx, firewalls, syslog, legacy apps) that write plain text | Parses lines into fields (grok, dissect) |
| Many sources with different formats | Normalises them to one schema (e.g. ECS) |
| Data that must be enriched | Adds GeoIP, user-agent details, lookups from a database or CSV |
| Sensitive data in logs you can't change at the source | Masks or drops fields centrally (PII, tokens) |
| The same events must go to several places | Routes to Elasticsearch, an S3 archive, Kafka, a SIEM |
| The store can be down or slow | Buffers in its persistent queue so nothing is lost |
| Data that isn't logs | Pulls from databases (JDBC), Kafka or files on a schedule |

If SupportHub later ingests logs from such systems, Logstash (or the lighter Elastic Agent / Filebeat with ingest
pipelines) would go in front of Elasticsearch for those sources; the app's own logs would still go direct.

## Opening Grafana

Open http://localhost:3000. Locally there is no login, and the stack must be running (`docker compose up -d` in the
repository root).

1. Go to **Dashboards → SupportHub**. That folder holds six dashboards: *Overview*, *Delivery*, *AI drafts*,
   *AI usage and cost* and *Knowledge sync* (from logs), and *Performance* (from traces).
2. Every dashboard opens on the **last 24 hours**. Change it with the time picker at the top right, e.g. *Last 7 days*,
   or *Last 90 days* for the monthly cost table.
3. For your own searches use **Explore** (compass icon in the left menu) and pick a data source at the top:
    - **SupportHub logs**: Elasticsearch, every log line of the app.
    - **SupportHub traces (Tempo)**: every trace.
4. Alerts live under **Alerting → Alert rules**, folder *SupportHub*.
5. For a TV or wall screen, open the **team screen playlist**: http://localhost:3000/playlists/play/supporthub-wall?kiosk.
   It shows *Overview*, *Delivery* and *AI drafts* full screen, switching every 30 s (press Esc to leave kiosk mode).

Dashboards refresh every minute on their own. Anything you change in the Grafana UI is not saved; changes go into the
files (see [Changing things](#changing-things)).

## Daily check in 5 minutes

Five questions, in this order, answer whether customers are being served. If all five look normal, you're done.

| # | Question | Where | Normal | Act when |
| --- | --- | --- | --- | --- |
| 1 | Is anything on fire? | Alerting → Alert rules | All 4 rules *Normal*, no alert email | Any rule *Firing* → see [Alerts and emails](#alerts-and-emails) |
| 2 | Are customer messages arriving? | Overview → *Inbound messages by channel* | Bars on the channels you use, during the hours customers write | A channel that usually has traffic is flat (often the Instagram tunnel or webhook) → [Troubleshooting](#troubleshooting-playbook) |
| 3 | Are replies leaving? | Overview → *Replies sent by channel*; Delivery → *Dead jobs and undelivered replies* | Replies roughly follow approvals; dead jobs at 0 | Any dead job: a customer didn't get an approved answer |
| 4 | Are drafts being written, and are they any good? | AI drafts | Drafts appear after inbound messages; average confidence steady; few *needs human* | Failures above 0, or confidence or *needs human* moving sharply |
| 5 | Is spend as expected? | AI usage and cost → *Cost per day* | About 1–2 cents per draft on the sample shop | A day far above the usual, or many more calls than drafts |

Also glance at Overview → *Warnings and errors by component*: a component that suddenly has many warnings is often
the first sign of a problem the alerts don't cover. If customers wait long for drafts, *Performance* shows whether
Claude or Ollama got slower.

## The dashboards one by one

Five dashboards read the app's logs in Elasticsearch; *Performance* reads the traces in Tempo. Each panel is one
query, grouped by time.

| Dashboard | Panel | What it shows | Watch for |
| --- | --- | --- | --- |
| Overview | Inbound messages by channel | Customer messages stored, per channel | A usual channel going silent |
| Overview | Replies sent by channel | Replies that reached the channel | Approvals without matching sends |
| Overview | Warnings and errors by component | Warning/error log lines per class (`log.logger`) | One component suddenly spiking |
| Overview | Conversation timeline | Every log line of the conversation id you type in the box at the top | Where the conversation stopped |
| Overview | Recent warnings and errors | The latest warning/error lines, newest first | The actual error text |
| Delivery | Failed attempts by job type | Job attempts that failed and will be retried | A steady stream: a channel API or the network is unhappy |
| Delivery | Dead jobs and undelivered replies | Jobs that gave up | Any bar at all |
| Delivery | Send attempts needed | Average and maximum attempts per sent reply | Max above 1 = retries happened |
| Delivery | Replies queued by author | Replies approved as written by the AI (*Ai*) vs. edited or typed by an operator (*Operator*) | The share operators rewrite: a quality signal |
| AI drafts | Drafts generated | Drafts written | None while messages arrive |
| AI drafts | Draft confidence | Average and lowest model confidence (0–1) | The average sliding down |
| AI drafts | Drafts needing a human | Drafts flagged *needs human* (true/false) | A rising true share: the knowledge base may lack answers |
| AI drafts | Draft generation failures | Drafts that failed (Claude, embeddings or search errors) | Any bar |
| AI usage and cost | (see [AI usage and cost](#ai-usage-and-cost)) | Tokens and estimated USD | Unusual spend |
| Knowledge sync | Documents changed per sync | Changed and deleted knowledge documents per sync, by source | Unexpected mass changes |
| Knowledge sync | Chunks re-indexed | Knowledge chunks embedded again | Large re-index = more embedding work |
| Performance | Claude response time by model (p50 / p95) | How long each Claude call takes, per model; p95 = 95% of calls are faster | p95 climbing: Anthropic slow, or prompts growing |
| Performance | Claude calls and failures by model | Calls per interval per model, and failed calls | Any *failed calls* |
| Performance | Ollama embedding time (p50 / p95) | Time of each embedding call to Ollama | Spikes after idle periods = model cold starts; a high p50 = Ollama overloaded |
| Performance | Ollama embedding calls | Embedding calls per interval, and failed ones | Failed calls: Ollama down, drafts will fail |

An empty *Failed attempts* or *Dead jobs* panel is the good case: nothing failed in the chosen time range.
*Performance* is computed by Tempo from spans it received since trace metrics were enabled (see
[Changing things](#changing-things)), and only for the 5 days traces are kept.

## How the charts are built

Every panel is a **query** plus a **chart type**. Open any panel's menu → *Edit* to see its query; the same query is
in the dashboard's JSON file under `targets`.

**Panels over logs (Elasticsearch).** A query has three parts:

| Part | What it does | Example: *Estimated cost (USD) by model* |
| --- | --- | --- |
| Lucene query | Picks the log lines | `labels.AiOperation:*` (lines written by a Claude call) |
| Metric | What to calculate from them: *Count*, *Sum*, *Average*, *Max*… of a field | *Sum* of `metadata.EstimatedCostUsd` |
| Group by | How to split the result: by a field's values (*Terms*) and/or by time (*Date histogram*) | *Terms* on `labels.Model`, then *Date histogram* on `@timestamp` |

So that panel means: "take every Claude-call log line, add up its estimated cost, one line per model, per time
interval". The interval is automatic (a wider time range gives wider buckets). The cost tables use the same query
with a fixed interval (`1d` or `1M`) and show it as a table. In the JSON it looks like this:

```json
"query": "labels.AiOperation:*",
"metrics": [ { "type": "sum", "field": "metadata.EstimatedCostUsd" } ],
"bucketAggs": [ { "type": "terms", "field": "labels.Model" },
                { "type": "date_histogram", "field": "@timestamp" } ]
```

**Panels over traces (Tempo, the *Performance* dashboard).** A TraceQL metrics query is a span filter, a pipe, and a
function:

```
{ span.gen_ai.request.model != nil } | quantile_over_time(duration, .5, .95) by (span.gen_ai.request.model)
```

| Part | Meaning |
| --- | --- |
| `{ span.gen_ai.request.model != nil }` | which spans |
| `quantile_over_time(duration, .5, .95)` | what to compute |
| `by (span.gen_ai.request.model)` | split by |

| Function | Gives |
| --- | --- |
| `count_over_time()` | how many spans per interval (calls per minute) |
| `rate()` | the same per second |
| `quantile_over_time(duration, .5, .95)` | p50 and p95 duration per interval |
| `avg_over_time(duration)` / `max_over_time(duration)` | average / slowest |

**What p50 and p95 mean.** They are percentiles of the duration. **p50** (the median) is the time half the calls are
faster than: the typical call. **p95** is the time 95% of calls are faster than: the slow end that customers still
notice. Example: of 100 Claude Sonnet calls, p50 = 3.0 s means 50 took under 3.0 s; p95 = 4.3 s means 95 took under
4.3 s and the 5 slowest took longer. An average hides those slow 5, which is why latency charts use p95: if p95 climbs
while p50 stays flat, a minority of calls is getting slow (cold starts, rate limits, long prompts).

**Alerts** are built the same way as log panels: a Lucene query counted per minute over a window, then a threshold
(see [Alerts and emails](#alerts-and-emails)).

## Following one conversation

When a customer says "I never got an answer", the conversation id gets you from their message to the exact failing
step in about a minute.

1. **Find the conversation id.** In the admin UI (http://localhost:5080) open the conversation; the id is in the
   address bar after `/inbox/`. Or search the logs in Explore for the customer's words.
2. **See everything that happened.** Open *SupportHub · Overview*. In the controls row at the top, right under the
   time picker, there is a field labelled **Conversation id** (*Enter value*): paste the id and press **Enter**. Then
   scroll to the *Conversation timeline* panel (the 4th panel). It lists every log line in order: message stored →
   query rewrite → draft call → draft created → reply queued → reply sent. The last line shows where it stopped.
   Tip: the id also goes into the address bar (`var-conversation=…`), so the filtered view can be bookmarked or shared.
3. **See the timings.** Expand a log line and click its **trace.id**. Grafana opens the trace view: a timeline of every
   step with its duration. Click a span (e.g. `chat claude-sonnet-5-5`) to see its details: model, input/output
   tokens, estimated cost, called URL, status.
4. **Back to the logs.** On a span, click **Logs for this span** to see the log lines written during that trace.

Each conversation produces two traces, joined by the conversation id:

| Trace | Steps in order |
| --- | --- |
| Customer message → draft | webhook or simulator call → `inbox.ingest` (store) → `draft.generate` (about 5 s later, after the wait for more messages) → `chat claude-haiku-5-5` (search query) → embeddings call to Ollama → `chat claude-sonnet-5-5` (the draft) |
| Operator approval → delivery | `POST /api/t/{tenantId}/drafts/{id}/approve` → `job send_reply` (one per attempt) → call to the channel's API |

On the sample shop `draft.generate` takes about 4–5 s: Claude Sonnet ~3 s, Claude Haiku ~1 s, the Ollama embedding
~0.1 s. The first draft after Ollama has been idle can take ~8 s longer while Ollama loads the model (a cold start);
*Performance → Ollama embedding time* shows those as spikes.

## AI usage and cost

Each draft costs about 1.2 cents on the sample shop, and the *AI usage and cost* dashboard shows where that goes, per
day and per month.

- **Two Claude calls per draft.** Claude Haiku 5.5 turns the conversation into a search query (about 1% of the cost).
  Claude Sonnet 5.5 writes the draft (the rest). The embeddings for search run locally in Ollama and cost nothing.
- **Input is most of the bill.** An output token costs 5× an input token, but each draft sends about 3,300 input
  tokens (chat history plus five knowledge excerpts) and gets about 300 back.

| Panel | Shows |
| --- | --- |
| Estimated cost (USD) by model | Spend over time, one bar per model |
| Input tokens / Output tokens by model | Token volume per model |
| Prompt cache tokens | Cached input read (cheap) and written (costs 1.25× input) |
| Claude calls by purpose | `query_rewrite` vs. `draft` calls |
| Cost per day | One row per day: calls, tokens, estimated USD |
| Cost per month | One row per calendar month; set the time range to e.g. *Last 90 days* first |
| Cost per day by model and purpose | Daily rows split by model and call purpose |

**How the estimate is made.** After each Claude call the app multiplies the token counts by the prices in
`Anthropic:Prices` in `src/backend/SupportHub.Api/appsettings.yaml` and logs the result as `EstimatedCostUsd`. The dashboards
only add those numbers up. When prices or models change, edit that file and restart the API; days already logged keep
their old estimate. These are list prices, so the real invoice from Anthropic can differ (discounts, plan).

## Searching yourself

Anything the dashboards don't show, you can find in **Explore** with one line of query.

**Logs:** Explore → *SupportHub logs*, query type *Logs*, then type a Lucene query.

| You want | Query |
| --- | --- |
| Everything about one conversation | `labels.ConversationId:"6b0dab8ad46ce41245b7cd55"` |
| All warnings and errors | `log.level:(Warning OR Error OR Fatal)` |
| Jobs that gave up | `message:"is dead" OR message:"could not be delivered"` |
| Failed draft generation | `message:"Draft generation failed"` |
| Expensive Claude calls | `labels.AiOperation:draft AND metadata.InputTokens:>4000` |
| Instagram traffic only | `labels.Channel:Instagram` |
| One class's logs | `log.logger:"SupportHub.Core.Jobs.JobWorker"` |

Text values are under `labels.*`, numbers under `metadata.*`, the readable line in `message`. Expand any log line to
see all its fields.

**Traces:** Explore → *SupportHub traces (Tempo)* → *TraceQL*. Type a query and press **Shift+Enter**; an empty box
shows "No data".

| You want | TraceQL |
| --- | --- |
| Every trace in the time range | `{}` |
| One trace by id | paste the 32-character trace id |
| Slow drafts | `{ name = "draft.generate" && duration > 10s }` |
| Sonnet calls with big prompts | `{ span.gen_ai.request.model = "claude-sonnet-5-5" && span.gen_ai.usage.input_tokens > 4000 }` |
| Anything that failed | `{ status = error }` |
| Slow calls to Meta's API | `{ span.server.address = "graph.facebook.com" && duration > 2s }` |

The *Search* tab next to *TraceQL* builds the same queries from drop-downs, if you'd rather click than type.

## Tenants

Every log line and span written while handling a shop's request, job or draft carries the shop's tenant id (TEN-054,
[multi-tenancy](multi-tenancy.md)).

| Where | Field | Example filter |
| --- | --- | --- |
| Logs (Elasticsearch) | `labels.TenantId` (keyword) | `labels.TenantId:bags`, or `NOT _exists_:labels.TenantId` for lines outside any shop |
| Traces (Tempo) | span attribute `supporthub.tenant` | `{ span.supporthub.tenant = "bags" }` |

- **Dashboards:** every dashboard has a **Tenant** drop-down at the top (multi-select, values from the logs).
  *All* also includes log lines written outside a shop (startup, health checks); on *Performance (from traces)* it
  means every span that carries a tenant. The log panels on *Overview* show the tenant before each line, and the
  *Cost per day / month* tables have one row per tenant (`none` = outside a shop).
- **Alerts** count per tenant: a rule fires for each shop over the threshold, the email summary names it
  (`[bags] …`), and emails are grouped by rule and tenant.
- **Mapping:** the logs template pins `labels.TenantId` to `keyword`. Existing backing indices are not remapped; the
  setting applies from the next daily rollover, and older indices age out with the normal 15-day retention. Until then
  the field is still keyword through the dynamic mapping of `labels.*`, so filters already work.

## Alerts and emails

Four rules check the logs every minute and email the address in `ALERT_EMAIL_TO` (`.env`) when one fires, at most
once per rule and tenant every 15 minutes while it keeps firing. Thresholds count per tenant ([Tenants](#tenants)).

| Alert | Fires when (log lines matching) | Means | First thing to do |
| --- | --- | --- | --- |
| Dead job | 1 or more "job is dead" / "reply could not be delivered" in 5 min | An approved reply never reached the customer | Overview → *Recent warnings and errors* for the reason; the Jobs page in the admin UI can retry it |
| Draft generation failing | 3 or more failed drafts in 10 min | Operators get no AI suggestions | Read the error: Anthropic key or limit, Ollama not running, search index |
| Inbox realtime broken (warning) | 3 or more "Inbox change stream failed" in 5 min | The admin UI stops updating live | Check MongoDB is up; refresh the UI; restart the API if it persists |
| Error spike | More than 20 errors in 5 min | Something broad is failing | *Warnings and errors by component* shows which part |

An email names the rule, its value and a link to the *Overview* dashboard. Each rule is three steps: count the
matching log lines in the window (A), add them up (B), compare with the threshold (C). Rules, thresholds, the recipient
and the 15-minute repeat are in `docker/grafana/provisioning/alerting/supporthub.yaml`; the Gmail sender and app
password are in `.env` (`ALERT_*`).

With SMTP switched off (`ALERT_SMTP_ENABLED=false`) the rules still fire and show under **Alerting → Alert rules**;
only the email is skipped.

## Troubleshooting playbook

Most problems show up in one of five ways; each row says where to look first and the usual cause.

| Symptom | Look at | Usual cause and fix |
| --- | --- | --- |
| No Instagram DMs arriving (inbound flat) | Overview → *Inbound messages by channel*; logs `labels.Channel:Instagram` | The Cloudflare tunnel stopped or its address changed. Restart `cloudflared` and update Meta's webhook ([Getting started → Live Instagram](getting-started.md#5-live-instagram-or-telegram-optional), or rerun `start-local.ps1`). |
| Replies approved but not received | Delivery → *Dead jobs*; logs `message:"is dead"` | The channel rejected it (window closed, token expired) or the network dropped it. Read the error, fix, then *Retry* on the admin UI's Jobs page. One-off SSL errors retry on their own after 5 s. |
| No drafts, or draft failures | AI drafts → *Draft generation failures*; logs `message:"Draft generation failed"` | Anthropic key, credit or rate limit; Ollama not running (`ollama serve`); search index missing. |
| Drafts are slow | *Performance* dashboard; the trace of the conversation (click its `trace.id`) | Ollama cold start (a spike in *Ollama embedding time* after idle), or Claude slower (p95 up in *Claude response time*). TraceQL `{ name = "draft.generate" && duration > 10s }` lists the slow drafts. |
| A dashboard is empty | The time range at the top right; Explore → *SupportHub logs* | Range too short, or no logs reaching Elasticsearch: check `docker compose ps` (api, elasticsearch running) and that the API was started with `Serilog:WriteTo:Elasticsearch`. |

If Grafana itself doesn't open: `docker compose ps` shows whether `grafana` is up, and `docker compose logs grafana`
shows why not (usually a typo in a provisioning file).

## Changing things

Everything is a file in the repository, so a change is an edit plus one command; changes made in the Grafana UI are
lost.

| To change | Edit | Then run |
| --- | --- | --- |
| A dashboard or panel | `docker/grafana/dashboards/<name>.json` | Nothing: Grafana reloads within 30 s |
| Default time range of a dashboard | `"time": {"from": "now-24h"}` in its JSON | Nothing |
| The team screen playlist (dashboards, interval) | `docker/grafana/playlist.json` | the command below; Grafana keeps playlists in its database, not in files, so it is also needed after `docker compose down -v` |
| An alert rule, threshold or the recipient | `docker/grafana/provisioning/alerting/supporthub.yaml` (recipient: `ALERT_EMAIL_TO` in `.env`) | `docker compose up -d --force-recreate grafana` |
| Alert sender (Gmail) or app password | `.env` → `ALERT_*` | `docker compose up -d grafana` |
| How long logs are kept (15 days) | `docker/elasticsearch/operator/settings.json` → `min_age` of the delete phase, and raise `metadata.version` by 1 | `docker compose restart elasticsearch` |
| How long traces are kept (5 days) | `docker/tempo/tempo.yaml` → `block_retention` | `docker compose restart tempo` |
| Trace metrics (what *Performance* runs on) | `docker/tempo/tempo.yaml` → `metrics_generator` (local-blocks) | `docker compose restart tempo` |
| Claude prices for the cost estimate | `src/backend/SupportHub.Api/appsettings.yaml` → `Anthropic:Prices` | `docker compose up -d --build api` |
| What gets logged or traced | the app code; tracing settings in `Tracing`, logging in `Serilog` (`appsettings*.yaml`) | `docker compose up -d --build api` |

Create or update the team screen playlist from its file (PowerShell, repository root):

```powershell
$body = [Text.Encoding]::UTF8.GetBytes((Get-Content docker/grafana/playlist.json -Raw -Encoding UTF8))
$ct = 'application/json; charset=utf-8'
try   { Invoke-RestMethod -Method Put http://localhost:3000/api/playlists/supporthub-wall -ContentType $ct -Body $body }
catch { Invoke-RestMethod -Method Post http://localhost:3000/api/playlists -ContentType $ct -Body $body }
```

To build a new dashboard, the quickest way is to design it in the Grafana UI, then use *Share → Export → Save to file*
and put the JSON into `docker/grafana/dashboards`. Keep this guide in step with the dashboards and alerts when you
change them.

## Setup and reference

How the logs, traces and metrics are wired, what each store keeps, and where the settings live (moved here from the
README).

Why: failures in this system are quiet. A webhook that stops receiving, a reply that never leaves or drafts that keep
failing look like "no customers wrote" until someone complains. The alerts catch those, the dashboards show trends
(retries, draft confidence, needs-human rate, AI spend) before they turn into outages, and traces turn "what happened
to this message?" into one search ([ADR 0011](../specs/decisions/0011-tempo-for-traces.md)).

In production, turn on Elasticsearch security and point `Serilog:WriteTo:Elasticsearch:Args:nodes` (with an API key)
at the cluster (see [Deployment](deployment.md#deployment)).

```mermaid
flowchart LR
    API["SupportHub.Api"]
    ES[("Elasticsearch<br/>logs · dashboards · cost tables · alerts")]
    TEMPO[("Tempo<br/>traces: timeline view, TraceQL")]
    PROM[("Prometheus<br/>MongoDB load metrics, 90 days, PromQL")]
    GRAF["Grafana<br/>log line ⇄ trace links both ways"]
    MAIL["Alert emails"]

    API -- "Serilog + Elastic.Serilog.Sinks (ECS)" --> ES
    API -- "OpenTelemetry · OTLP" --> TEMPO
    API -- "OpenTelemetry · OTLP http/protobuf" --> PROM
    ES --> GRAF
    TEMPO --> GRAF
    PROM --> GRAF
    GRAF -- "SMTP" --> MAIL
```

Only standard packages, configured in `appsettings*.yaml`; there is no custom export code:

| What | Package | Settings section | Stored in |
| --- | --- | --- | --- |
| Logs (every `ILogger` line, ECS format) | `Serilog.AspNetCore`, `Elastic.Serilog.Sinks` | `Serilog` | Elasticsearch, data stream `logs-supporthub-default` |
| Trace id on every log line | Serilog (reads the current trace) | — | fields `trace.id`, `span.id` |
| Traces (requests, outgoing HTTP, MongoDB commands, the app's own spans) | `OpenTelemetry.*` (hosting, ASP.NET Core, HTTP, OTLP exporter); MongoDB.Driver's built-in tracing | `Tracing` | Grafana Tempo |
| Metrics (MongoDB load) | `OpenTelemetry.*` (OTLP exporter, HTTP/protobuf); `MongoMetrics` from the driver's command and pool events | `Metrics` | Prometheus (OTLP receiver) |
| Liveness / readiness | ASP.NET Core health checks (`MongoHealthCheck`) | — | `GET /health`, `GET /health/ready` |

**Where a log field ends up.** Serilog's ECS formatter puts the message template's arguments and the log scope's values
next to the standard fields: text under `labels.*` (`labels.ConversationId`, `labels.Model`, `labels.Channel`),
numbers under `metadata.*` (`metadata.InputTokens`, `metadata.EstimatedCostUsd`, `metadata.Confidence`), the rendered
text in `message`, the level in `log.level` and the logger (class) in `log.logger`. Log enums as text
(`channel.ToString()`): Serilog writes enum values as numbers.

**What is traced.** Webhooks (including Meta's GET verification) and every non-GET API call, the outgoing HTTP calls they
make (Meta, Telegram, Viber, Anthropic, Voyage, Ollama), the MongoDB commands they run (`find`, `insert`, `update`, …
with `db.collection.name` and `db.namespace`), and the app's own spans (`inbox.ingest`, `draft.generate`,
`job <type>`, `chat <model>`). GET polling from the admin UI, health checks and Serilog's calls to Elasticsearch
(`Tracing:IgnoredHosts`) are not traced. MongoDB spans exist only under one of those spans: job polling, the inbox
change stream and health pings start no traces of their own (`MongoRootSpanFilter`). The command text (filters,
documents) is never recorded (`QueryTextMaxLength = 0` in `MongoClientFactory`), so customer data stays out of Tempo
(NFR-009).

**Health checks** (NFR-010). `GET /health` is liveness: 200 as long as the process answers, nothing else is touched.
`GET /health/ready` is readiness: it pings MongoDB (one cluster-level `ping`, 5 s timeout) and answers 200
`{"status":"Healthy","checks":[{"name":"mongodb","status":"Healthy"}]}` or 503 with `Unhealthy`, never error details
(those go to the log). Both need no sign-in. Compose's API healthcheck uses `/health/ready`, so `docker compose ps`
shows the API `healthy` only once MongoDB answers, and `knowledge-sync-cron` waits for it. Elasticsearch and Tempo are
not checked: the API works without them. Anthropic is not checked because a check would be a paid call.

**Metrics: MongoDB load** (NFR-011). `MongoMetrics` listens to the driver's command and connection-pool events and
records OpenTelemetry database metrics. Every 15 s the OTLP exporter pushes them over HTTP/protobuf to Prometheus's OTLP
receiver (`--web.enable-otlp-receiver`; nothing is scraped). Prometheus keeps them for 90 days. Only names are taken
from a command (command, collection, database), never its contents.

| Metric (Prometheus name) | Labels | Meaning |
| --- | --- | --- |
| `db_client_operation_duration_seconds` (histogram; `_count` = commands) | `db_operation_name`, `db_collection_name`, `db_namespace` (tenant database), `error_type` (failures only) | duration and rate of every command |
| `db_client_connection_count{db_client_connection_state="used"}` | — | pooled connections checked out now |
| `db_client_connection_wait_time_seconds` (histogram) | — | wait for a pooled connection |

The *MongoDB load* dashboard (Prometheus data source, *Database* filter) shows commands/s overall, by command and by
collection, p50/p95 command time, failed commands, connections in use and the p95 wait for a connection. Ad hoc, in
*Explore* → *SupportHub metrics (Prometheus)*:

```
sum by (db_collection_name) (rate(db_client_operation_duration_seconds_count[5m]))          load by collection
histogram_quantile(0.95, sum by (le, db_operation_name) (rate(db_client_operation_duration_seconds_bucket[5m])))   p95 by command
```

For a `dotnet run` API set `Metrics:OtlpEndpoint` to `http://localhost:9090/api/v1/otlp/v1/metrics` (the Development
default) and start `docker compose up -d prometheus grafana`.

**Trace context.** Each conversation produces two traces (see [Following one conversation](#following-one-conversation)).
The background steps join the right trace because the trace context is stored with the work in MongoDB
(`conversations.draftTraceParent`, `jobs.traceParent`; `/api/t/{tenantId}/jobs` shows it).

**Charts from traces.** Tempo computes numbers from spans (TraceQL metrics, `metrics_generator` with the local-blocks
processor in `docker/tempo/tempo.yaml`, no Prometheus). The *Performance* dashboard uses it for Claude response time
(p50/p95) and failures by model, and Ollama embedding time; e.g.
`{ span.gen_ai.request.model != nil } | quantile_over_time(duration, .5, .95) by (span.gen_ai.request.model)`.

**Claude token usage and cost.** Every Claude call logs `Claude {AiOperation} call to {Model} used … tokens (estimated
{EstimatedCostUsd} USD)` (`AiOperation` = `query_rewrite` or `draft`) and its span carries the same numbers
(`gen_ai.usage.*`, `supporthub.ai.estimated_cost_usd`). The cost comes from `Anthropic:Prices` in `appsettings.yaml`
(USD per 1M tokens per model), so a price change is a config change (measured cost per draft: [AI usage and
cost](#ai-usage-and-cost)). `drafts.usage` in MongoDB holds the draft call's usage only.

**Dashboards, cost tables and alerts are files** under `docker/grafana`, loaded by Grafana at startup:

| File | What it defines |
| --- | --- |
| `provisioning/datasources/elasticsearch.yaml` | the logs data source (Elasticsearch) and the traces data source (Tempo), with the links between them |
| `provisioning/datasources/prometheus.yaml` | the metrics data source (Prometheus) |
| `provisioning/dashboards/supporthub.yaml` | "load every JSON in `dashboards/` into the folder *SupportHub*" |
| `dashboards/*.json` | *Overview*, *Delivery*, *AI drafts*, *AI usage and cost* (incl. cost per day / per month tables), *Knowledge sync* (from logs); *Performance* (from traces: Claude response time and failures by model, Ollama embedding time); *MongoDB load* (from Prometheus metrics) |
| `provisioning/alerting/supporthub.yaml` | the email contact point, the notification policy (one email per alert per 15 min) and the 4 alert rules |

Edit the files, not the dashboards in the UI (see [Changing things](#changing-things)). Prometheus's settings are in
`docker/prometheus/prometheus.yml` (retention: the `--storage.tsdb.retention.time` flag in `docker-compose.yml`).

**Alerts** (*Dead job*, *Draft generation failing*, *Inbox realtime broken*, *Error spike*) are evaluated every minute
over the logs. With `ALERT_EMAIL_TO` and `ALERT_SMTP_*` set in `.env` (see `.env.example`) Grafana emails them; for
Gmail use `smtp.gmail.com:587` and an [app password](https://myaccount.google.com/apppasswords), not the account
password. Without SMTP the alerts still fire and show under *Alerting* in Grafana.

**Storage and retention.**

| Data | Where | Kept | Set by |
| --- | --- | --- | --- |
| App logs | Elasticsearch data stream `logs-supporthub-default` (volume `omnichannel-support_elasticsearch`) | new index daily, deleted after **15 days** | Elasticsearch file-based settings, `docker/elasticsearch/operator/settings.json`: ILM policy `supporthub-logs` and the `logs-supporthub` index template that attaches it to every new index; both reserved, so nothing can overwrite them through the API. To change: edit `min_age`, raise `metadata.version`, `docker compose restart elasticsearch` |
| Traces | Grafana Tempo (volume `omnichannel-support_tempo`) | **5 days** | `block_retention` in `docker/tempo/tempo.yaml` |
| Metrics | Prometheus (volume `omnichannel-support_prometheus`) | **90 days** | `--storage.tsdb.retention.time` of the `prometheus` service in `docker-compose.yml` |

Size, measured on the sample shop (upper bounds, small indices carry fixed overhead): about 2 KB per log line in
Elasticsearch; Tempo stores spans as compressed blocks, much smaller than an index. One conversation is ~7 log lines and
~8 spans. At 1,000 conversations a day that is ≈ 14 MB of logs a day, so at most ~210 MB of logs (15 days), and well
under that for traces (5 days); the knowledge sync adds ~1.5 MB of logs a day. Check with
`curl "localhost:9200/_cat/indices?v&s=store.size:desc"` and `docker system df -v`.
`docker compose down -v` wipes everything.
