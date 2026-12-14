# OmniChannelSupport docs

Start with the architecture doc, then pick the topic you need. Diagrams are Mermaid and render on GitHub and in VS Code.
The project overview and quick start are in the [README](../README.md).

| Doc | Read it to learn |
| --- | --- |
| [getting-started.md](getting-started.md) | Running locally (one command, Docker Compose, host dev step by step), Ollama, live Instagram/Telegram, configuration reference |
| [architecture.md](architecture.md) | Components, repository layout, life of a customer message, draft and job states, business rules, channels, API, data model, infrastructure, known gaps |
| [auth.md](auth.md) | Google sign-in, roles per tenant, tokens and sessions, revoking access, service token, troubleshooting |
| [development.md](development.md) | Testing, LLM evaluations and the LLM judge, development workflow, code quality, CI (GitHub Actions) |
| [deployment.md](deployment.md) | Production deployment checklist, security and privacy |
| [multi-tenancy.md](multi-tenancy.md) | Serving several shops from one app (ADR 0014): tenant in the URL, database per tenant, per-tenant settings, prompts and workers |
| [rag-and-reranking.md](rag-and-reranking.md) | Knowledge sources and uploads, indexing, hybrid search, rank fusion, reranking, tuning knobs, quality checks |
| [llm-usage.md](llm-usage.md) | Which Claude model does what, prompts and safety rules, tokens and cost per draft, caching, changing models |
| [observability-guide.md](observability-guide.md) | What to check in Grafana: logs, traces, dashboards, alerts, queries and p50/p95; setup and reference (packages, metrics, health checks, retention) |
| [backups.md](backups.md) | Daily MongoDB backups of the Compose stack: where archives live, retention, backing up now, restoring |
| [prometheus-plan.md](prometheus-plan.md) | Future: when and how to add a metrics store |
| [future-improvements.md](future-improvements.md) | Ideas and follow-ups with their status: in progress, spec written, idea |

Decisions behind these choices are in [../specs/decisions](../specs/decisions/README.md).
