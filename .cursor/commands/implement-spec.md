# Implement spec

Generate the code for the capability given after this command (e.g. `specs/capabilities/admin-ui`),
optionally limited to listed requirement ids.

1. Read the capability folder (`spec.md`, `design.md`, sub-specs), the specs it links, `specs/product/*`
   and `specs/decisions/`. If status is `draft`, stop and ask me to approve it.
2. Compare requirements with the current code and the *Traceability* table; list what is missing or differs.
3. Write `tasks.md` in the capability folder from `specs/_templates/tasks.md` (one task per requirement) and show
   it to me before large changes. Add a `design.md` if the approach isn't obvious.
4. Implement task by task, ticking them off, following the project rules. Don't add behaviour the spec doesn't ask for.
5. Write a test per acceptance criterion where practical, tagged `[Trait("Req", "<id>")]` (or the UI test equivalent),
   in the right project (Unit / Integration / Api). Add the matching cases to `test-cases/<capability>.md`.
6. Build and run the tests: `dotnet build SupportHub.slnx` and `dotnet test --solution SupportHub.slnx`
   (plus `npm test` / `npm run build` in `src/frontend/` for UI specs). Fix failures. If `openapi.json` changed, check it matches `api/spec.md`.
7. Fill in the *Traceability* table, set status `implemented`, update the index, delete `tasks.md`. Report anything left open.
