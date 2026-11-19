# New spec

Create or extend a spec for the capability described after this command.

1. Read `specs/README.md`, `specs/product/*`, `specs/decisions/README.md` and the related capability specs.
   If an existing spec covers the capability, add requirements there (next free id, bump `version`).
2. Otherwise create `specs/capabilities/<kebab-name>/spec.md` from `specs/_templates/spec.md` with a new
   2–4 letter prefix, and add it to the index in `specs/README.md`.
3. Write requirements and Given/When/Then acceptance criteria following the spec-authoring rule.
4. If the capability needs a project-wide technical choice, draft a decision record (`proposed`) in `specs/decisions/`.
5. List everything you had to assume under *Open questions* and ask me about them.
6. Leave status `draft`. Do not write code.
