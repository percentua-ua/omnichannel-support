# Database migrations (development)

One-off [mongosh](https://www.mongodb.com/docs/mongodb-shell/) scripts for development databases. They are not run by the API: run them yourself, once per database, before starting a version that needs them. Each script is safe to run again.

These are a temporary solution for dev data. Delete a script once nobody has a database from before its change.

| Script | Needed after | What it does |
| --- | --- | --- |
| `001-rename-agent-to-operator.js` | the human reviewer was renamed from *agent* to *operator* | `messages.authorType` `Agent` → `Operator`; `conversations.status` `WaitingAgent` → `WaitingOperator`. Without it the API fails to read older messages and conversations. |
| `002-rename-superseded-to-obsolete.js` | the draft status `Superseded` was renamed to `Obsolete` | `drafts.status` `Superseded` → `Obsolete`. Without it the API fails to read older drafts. |

## Running a script

Use your own connection string: the same value as `Mongo:ConnectionString` in your user secrets or `appsettings.Development.json`. The database defaults to `supporthub` (`Mongo:Database`); set `SUPPORTHUB_DB` if yours differs.

With mongosh installed locally:

```powershell
mongosh "<your connection string>" --file scripts/db-migrations/001-rename-agent-to-operator.js
```

With the docker-compose MongoDB (mongosh ships in the container), from the repository root:

```powershell
Get-Content scripts/db-migrations/001-rename-agent-to-operator.js -Raw | docker compose exec -T mongodb mongosh "<your connection string>" --quiet
```

For the compose defaults the connection string is `mongodb://admin:supporthub-dev@localhost:27017/?directConnection=true&authSource=admin`. To use another database, add `-e SUPPORTHUB_DB=<name>` after `exec`, or set `$env:SUPPORTHUB_DB` before running mongosh locally.

The script prints how many documents it updated in each collection.
