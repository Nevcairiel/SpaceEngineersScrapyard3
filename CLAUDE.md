# Scrapyard: how the work is divided

- **Opus 5.6 leads and implements.** It writes the plan, defines the
  architecture, develops each task, runs the checks, fixes findings and
  keeps the documents up to date.
- **Opus 5.6 is also the first-line reviewer.** Use a fresh Opus reviewer
  for each plan before implementation, each result after the developer's
  checks, each re-check and the phase as a whole. The developer supplies
  the run output, result file with its run id and matching log excerpts.
  The reviewer checks them without running the in-game suite.
- **Fable reviews twice per plan.** Once before implementation, when the
  Opus review of the plan is worked in, and once at the end of a complete
  phase or plan, over the whole of it. Not after single tasks. Opus alone
  does the re-checks, unless Fable found critical or major issues: then
  it goes back to Fable once they are fixed.
- **Astra reviews only when Hendrik asks for it.** Do not start Astra on
  your own.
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
- Make one logical change per commit and split unrelated changes. Check
  `git status` and `git diff` first, and stage only what belongs.
- Mark a breaking change with `!` and explain it in a `BREAKING CHANGE:`
  footer. Breaking means existing saves, configs or content definitions
  stop working.
