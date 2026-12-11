# Eval run history

Each `<yyyy-MM-dd>-<label>.md` file here is a copy of an eval run's `summary.md`: date, commit, label, model, runs per
case, exit code, pass rates and cost (EVL-036). It is written only by the runner's `--archive` option (for example
`dotnet run --project tests/evals/SupportHub.Evals -- --runs 3 --judge --update-baseline --label prompt-v8 --archive`),
never by hand, and committed so that important runs can be compared in a PR diff. Unlike `tests/evals/results/`, this
folder is not gitignored.

A golden run's signed-off log can sit next to its summary as `<yyyy-MM-dd>-<label>-golden-run-log.md`: a copy of the
run's `golden-run-log.md` after `--sign-off`, with the reviewer's Verdict per golden case. The runner does not copy
it (the sign-off happens after the run), so add it once the reviewer is done.

When analysing trends or flaky cases, compare the latest 10 runs here (sort by name; a golden log belongs to its run); older runs used older prompts
and rubrics.
