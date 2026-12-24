# Scrapyard: how the work is divided

- **Opus 5.6 leads and implements.** It writes the plan, defines the
  architecture, develops each task, runs the checks, fixes findings and
  keeps the documents up to date.
- **Opus 5.6 is also the first-line reviewer.** Use a fresh Opus reviewer
  for each plan before implementation, each result after the developer's
  checks, the re-checks and the phase as a whole. What needs a review or
  a re-check of its own is under [Reviews](#reviews). The developer
  supplies the run output, result file with its run id and matching log
  excerpts. The reviewer checks them without running the in-game suite.
- **Fable reviews twice per plan.** Once before implementation, when the
  Opus review of the plan is worked in, and once at the end of a complete
  phase or plan, over the whole of it. Not after single tasks. Opus alone
  does the re-checks, unless Fable found critical or major issues: then
  it goes back to Fable once they are fixed.
- **Astra reviews only when Hendrik asks for it.** Do not start Astra on
  your own.
- **Hendrik approves plans.** Commit the reviewed and approved plan before
  implementation, in one commit with the handoff's change of what is next.
- **Opus commits as it sees fit.** Prefer small, frequent commits on
  `master`, each one complete and with its unit tests passing. They need
  no separate approval. Use no attribution lines. Push only when Hendrik
  asks.

Report each finished task to Hendrik with its commits and test results.
Opus owns the documents under `docs/`. See the
[current handoff](docs/plans/2026-12-15-phase-11-handoff.md#working-agreement)
for the remaining working and testing rules.

## Reviews

- Report only faults in correctness, gaps against the plan and tests
  that cannot fail. Skip style. No findings is a valid result.
- **Critical:** breaks saves, content or the game, or loses data.
  **Major:** wrong behaviour in real use, or a plan requirement that is
  missing or untested. **Minor:** everything else.
- Fix critical and major findings, then have them re-checked. Fix minor
  ones only if cheap, without a re-check. List the rest in the report.
- A re-check covers only the fixes and what they touch. If critical or
  major findings remain after two re-checks, bring them to Hendrik.
- Documents and pure moves are reviewed with the next task.
- Give the reviewer the plan, diff and evidence, not the developer's
  opinion of them.
- Start Opus and Fable reviewers as the `reviewer` agent in
  `.claude/agents`. It uses Opus; pass `fable` as the model for Fable.

## Documents

- **What describes a change goes into the commit of that change:** the
  design, the author guide and the notes on how it works.
- **One closing `docs` commit per plan,** after its last review. It has
  the results with their run ids, the outcome of the reviews, the plan's
  status and the handoff. Don't commit them one by one before that,
  unless the work stops halfway and the next session needs them.
- **The handoff leaves out what git shows,** such as what is pushed or
  how many commits wait. Change it when the next step changes.

## Git commits

Use Conventional Commits for all new commits. Older commits in the
history do not follow this format; do not copy their style.

    fix(authoring): keep the facing of a copied piece

    Processing removes the Remote Control that sets the facing, so a copy
    took the axes of its grid. Use the facing saved with the definition.

- Types: `feat`, `fix`, `docs`, `style`, `refactor`, `perf`, `test`,
  `build`, `ci`, `chore`, `revert`. Plans and handoffs are `docs`.
- Scope is optional. Name the area the change is for, not the project:
  - `authoring`: authoring tool and HUD
  - `commands`: chat commands and reports
  - `content`: content XML, definitions, schema and example mods
  - `directing`: director and cluster tracking
  - `loot`, `settings`, `signals`: the folders of the same name
  - `spawning`: planning, prefab processing and spawning
  - `tools`: scripts, test runner, test host and probes

  Tests use the scope of what they test. Leave the scope out when no
  single area fits, and do not invent new ones.
- Write the description in the imperative, starting in lower case, with
  no full stop. Keep the whole subject line within 72 characters.
- Explain why in the body, wrapped at 72 characters. Leave the body out
  only when the subject says everything.
- Make one logical change per commit and split unrelated changes. The
  documents that describe a change are part of it and take its type.
  Check `git status` and `git diff` first, and stage only what belongs.
- Mark a breaking change with `!` and explain it in a `BREAKING CHANGE:`
  footer. Breaking means existing saves, configs or content definitions
  stop working.
