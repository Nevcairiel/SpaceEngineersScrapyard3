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
- **Hendrik approves each step.** A task is committed on `master` only after he has approved
  it, without attribution lines. Pushes only when he asks.

Commit the reviewed and approved plan before implementation. After review
and approval, commit the code and then the documents separately. Opus
owns the documents under `docs/`. See the [current handoff](docs/plans/2026-12-15-phase-11-handoff.md#working-agreement)
for the remaining working and testing rules.
