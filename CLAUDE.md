# Scrapyard: how the work is divided

- **Opus 5.6 leads and implements.** It writes the plan, defines the
  architecture, develops each task, runs the checks, fixes findings and
  keeps the documents up to date.
- **Opus 5.6 is also the first-line reviewer.** Use a fresh Opus reviewer
  for each plan before implementation, each result after the developer's
  checks, each re-check and the phase as a whole. The developer supplies
  the run output, result file with its run id and matching log excerpts.
  The reviewer checks them without running the in-game suite.
- **Fable or Astra review only when Hendrik asks for it.** Do not start
  either on your own.
- **Hendrik approves plans.** Commit the reviewed and approved plan before
  implementation.
- **Opus commits as it sees fit.** Prefer small, frequent commits on
  `master`, each one complete and with its unit tests passing. They need
  no separate approval. Use no attribution lines. Push only when Hendrik
  asks.

Keep code and documents in separate commits. Report each finished task
to Hendrik with its commits and test results. Opus owns the documents
under `docs/`. See the [current handoff](docs/plans/2026-12-15-phase-11-handoff.md#working-agreement)
for the remaining working and testing rules.
