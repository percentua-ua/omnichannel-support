# SupportHub docs

Start with the architecture doc, then pick the topic you need. Diagrams are Mermaid and render on GitHub and in VS Code.

| Doc | Read it to learn |
| --- | --- |
| [architecture.md](architecture.md) | Components, life of a customer message, draft and job states, business rules, channels, data model, infrastructure |
| [multi-tenancy.md](multi-tenancy.md) | Serving several shops from one app (ADR 0014): tenant in the URL, database per tenant, per-tenant settings, prompts and workers |
| [rag-and-reranking.md](rag-and-reranking.md) | How the knowledge base is indexed and searched, rank fusion, reranking, tuning knobs, quality checks |
| [llm-usage.md](llm-usage.md) | Which Claude model does what, prompts and safety rules, tokens and cost per draft, caching, changing models |
| [observability-guide.md](observability-guide.md) | What to check in Grafana: logs, traces, dashboards, alerts, queries and p50/p95 |
| [backups.md](backups.md) | Daily MongoDB backups of the Compose stack: where archives live, retention, backing up now, restoring |
| [prometheus-plan.md](prometheus-plan.md) | Future: when and how to add a metrics store |

Decisions behind these choices are in [../specs/decisions](../specs/decisions/README.md).
