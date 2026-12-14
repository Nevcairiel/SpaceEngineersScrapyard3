# Scrapyard: how the work is divided

- **Codex leads and implements.** It writes the plan, defines the
  architecture, develops each task, runs the checks, fixes findings and keeps the
  documents up to date.
- **Astra reviews independently from Phase 11 Task 5a onward**, until Hendrik changes
  the assignment. Fable reviewed earlier tasks. Use a fresh reviewer for each plan
  before implementation, each result after Codex's checks, each re-check and the phase
  as a whole. Codex supplies the run output, result file with its run id and matching
  log excerpts. The reviewer checks them without running the in-game suite.
- **Hendrik approves each step.** A task is committed on `master` only after he has approved
  it, without attribution lines. Pushes only when he asks.

These roles and checks replace the phase 9 handoff §7 assignments for planning,
implementation, independent review and documentation, including the duplicate runs.
Its other rules still apply. Commit the reviewed and approved plan before
implementation. After review and approval, commit the code and then the documents
separately. Codex owns the documents under `docs/`. See the latest handoff under
`docs/plans/` for the remaining rules.
