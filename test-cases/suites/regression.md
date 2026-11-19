# Regression suite

Run before every release.

1. All automated cases: `dotnet test --solution SupportHub.slnx` with Docker running (no skipped integration tests).
2. All manual cases in `non-functional.md`, `channels.md`, `knowledge.md`, `jobs.md`.
3. The [assistant evals suite](evals.md) when prompts, models or the knowledge base changed.
