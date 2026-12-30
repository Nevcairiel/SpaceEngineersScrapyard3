# Scrapyard: how we work

These rules also apply to the content repository, called SY-Content here.
Where it and the other folders outside this repository are is in
`CLAUDE.local.md`, which git ignores. Give their names in committed files,
not their paths.

"The maintainer" is the person who runs this project and gives you your
tasks in the chat.

- **Opus leads and implements.** It writes the plan, defines the
  architecture, develops each task, runs the checks, fixes findings and
  keeps the documents up to date.
- **Opus is also the first-line reviewer.** Use a fresh Opus reviewer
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
- **Astra reviews only when the maintainer asks for it.** Do not start
  Astra on your own.
- **The maintainer approves plans.** Commit the reviewed and approved plan
  before implementation, in one commit with the handoff's change of what
  is next. A small plan, such as one for a single command, is reviewed and
  approved too but not committed: keep it outside the repository and leave
  the handoff alone.
- **Opus commits as it sees fit.** Prefer small, frequent commits on
  `master`, each one complete and with its unit tests passing. They need
  no separate approval. Use no attribution lines. Push only when the
  maintainer asks.

Report each finished task to the maintainer with its commits and test
results. Opus owns the documents under `docs/`. While work is under way,
the [handoff](docs/Handoff.md) has its state and the next step.

## Working rules

- Ask the maintainer one decision at a time, with a recommendation.
- **The maintainer's approval is needed** for each upload to the Workshop
  (the exact package and target), for changes to example content and
  before deleting anything in the work folders.
- **Work folders go into `Work`,** which is next to this repository. Make
  a new one there for evidence, logs, patches and copies that no commit
  holds, named after its phase or task.
- Leave personal saves alone.
- **Read [Testing.md](docs/Testing.md) before** running the in-game suite
  or a player server, or uploading. The suite replaces the test world, so
  run it only on `SY-Torch-DevServer`, and never run both servers at once.
- Keep pure C# 6 logic in `Engine` and game calls in `Game`. `Engine`
  imports only `System`, `VRageMath` and `Scrapyard.Engine` namespaces.
  Mod scripts use no reflection.
- `Vendor`, next to them, has the API files of other mods. Never edit
  them, only replace one with a newer copy from its author. Each one is
  named in the README under License, and its topic in the notes says
  where it is from.
- Verify APIs against the installed assemblies. In documents, tell apart
  what was read in the source, tested automatically or seen by a player.
- Line endings are LF.

## Reviews

- Report only faults in correctness, gaps against the plan and tests
  that cannot fail. Skip style. No findings is a valid result.
- **Critical:** breaks saves, content or the game, or loses data.
  **Major:** wrong behaviour in real use, or a plan requirement that is
  missing or untested. **Minor:** everything else.
- Fix critical and major findings, then have them re-checked. Fix minor
  ones only if cheap, without a re-check. List the rest in the report.
- Fixes get commits of their own while the review runs. Once it is done,
  fold them into the commit they fix, if that is not pushed yet and it
  goes without conflicts. A fix of something older, or one worth its own
  explanation, stays separate. The files must be the same before and
  after.
- A re-check covers only the fixes and what they touch. If critical or
  major findings remain after two re-checks, bring them to the maintainer.
- Documents and pure moves are reviewed with the next task.
- Give the reviewer the plan, diff and evidence, not the developer's
  opinion of them.
- Start Opus and Fable reviewers as the `reviewer` agent in
  `.claude/agents`. It uses Opus. For Fable pass `fable` as the model and
  `high` as the effort.

## Documents

- **Each thing stands in one place,** and the others link to its file and
  heading:
  - What an author of content writes and sees, and what an admin or a
    player does and sees: the pages of the [wiki](wiki/Home.md). They are
    only for their readers: nothing about this project, its code or its
    history. Errors and warnings that they explain stand in a table, as
    nobody finds them in a list.
  - Why the engine works as it does and how it works inside:
    [Design.md](docs/Design.md).
  - What the game does, what was measured, traps, and what was left on
    purpose: [docs/notes](docs/notes), by topic.
  - What a single element, setting or command takes: the code, from which
    `Scrapyard.xsd`, the settings file, `/sy help` and the reference of
    the wiki are made.
  - How to run tests and uploads: [Testing.md](docs/Testing.md). What is
    open: the [handoff](docs/Handoff.md).
- **What describes a change goes into the commit of that change:** the
  design, the wiki and the notes. So does what was learned on the way.
- **The notes are by topic and hold no history.** They say what holds now,
  without run ids, commits, tasks or the outcome of reviews.
- **`docs/plans` has only plans of work under way.** One closing `docs`
  commit per plan, after its last review, deletes the plan and brings the
  handoff up to date. Its message has the results with their run ids and
  the outcome of the reviews. Don't commit them one by one before that,
  unless the work stops halfway and the next session needs them.
- **The handoff holds what is current:** the state, the next step and all
  open work, later features too. A known limit that stays goes to the
  notes of its topic, under *Left on purpose*. The handoff has no rules,
  no results of finished work and nothing git shows, such as what is
  pushed. Change it when the next step changes. It also names the git tag
  where the older documents can be read.
- **When a phase closes,** after its last review, refresh the design and
  the notes, and take the phase out of the handoff.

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
