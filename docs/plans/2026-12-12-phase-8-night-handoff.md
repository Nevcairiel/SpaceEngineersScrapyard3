# Handoff in the middle of phase 8 (the director)

Written in the night to 2026-12-12, after task 3 of ten. For whoever goes on with phase 8
tomorrow, in a new session, without this one's memory. It does not replace
`2026-12-11-phase-7-handoff.md`: that one stays the handoff for the code to build on and
for how the work is done (its section 7). This one says where the phase stands, what was
decided on the way, and what is next.

**History since 2026-12-13:** `2026-12-13-phase-8-handoff.md` replaces this document and
the phase 7 handoff, and has what of both still holds. This one is kept for how the phase
went.

## 1. Where things stand

The plan is `2026-12-11-phase-8-director.md`. It was changed several times on the way; the
file is the truth, not anyone's memory of it.

| Task | State |
|---|---|
| 1 Spike: the game's side of the director | done, committed (`3b7c7c7`) |
| 2 A loose parent is held until its pinned pieces are in | done, committed (`f530c32`) |
| 3 Settings, the world's interfaces, travel records | done, committed in the night; see section 2 for what its review did not cover |
| 4 A site: the theme, the ring, the checks | done, committed on 2026-12-12; its review changed task 5 in the plan (a candidate is taken to the ground before it is checked) |
| 5 The placement job | done, committed on 2026-12-12; reviewed by Astra in three passes |
| 6 The director | done, committed on 2026-12-12; four independent review rounds; what it has beyond the first plan is in section 2a |
| 7 The director in the game | done, committed on 2026-12-12; its plan reviewed by Astra before it was built, the result by a Fable reader twice; section 2c |
| 8 Saved with the world | done, committed on 2026-12-12, as its opposite: nothing of the director is saved (Hendrik); section 2d |
| 9 The command, and the run by hand | done, committed on 2026-12-13 (`708e280`); its plan and its result reviewed by Astra; run by hand by Hendrik; section 2e |
| 10 The documents, the handoff, the phase review | **next**, not started |

Beside the tasks, on `master`: `f92d9ec` (the example content's `Loose` profile from 15° to
12°, with the recorded plans re-recorded) and `f74517e` (notes on the truck that breaks).
Nothing is pushed.

Checks as last run, with `4fabfab`: `dotnet test Scrapyard.sln`, 2361 passed, 0
failed, none skipped, and `dotnet build Scrapyard.sln --no-incremental` with 0 warnings.
The suite in the game (`powershell -File tools\Run-Tests.ps1 -TimeoutSeconds 590`): 29 of
29, `RESULT: passed`, in 389 s of the 590. The script now also wants exactly one
`Scrapyard: director: started, on, <n> planets` line in each session and fails on any
other line of the session's director, a warning among them.

## 2. What task 3 left

As it stood after task 3 (since then the director runs in the game, the settings are 18,
`Warnings()` has a second check, and `TravelText` is gone with task 8, section 2d). All
under `Engine/Directing`, pure, with unit tests under
`projects/ScrapyardUnitTests/Directing`.

- `DirectorSettings`: the 16 values of the plan's table as defaults in code. No file is
  read; the settings file is phase 11. `Warnings()` checks `AreaRadius < MaxSpawnDistance`
  only.
- `IDirectorWorld`, `PlayerState`, `PlanetGround`: how the director asks for players and
  planets. Players are known by **identity id** (Hendrik's decision), with the name for
  the status. The game's side is task 7; tasks 4 to 6 use fakes.
- `PlayerTravel`, `Travel`: the record of a player; `AlongSurface`, `FarEnough`, `Note`.
- `TravelText`: the records as text and back. Removed in task 8: nothing of the director
  is saved.

Changed after the independent review, with Hendrik's agreement:

- **The heading adds up slow travel.** `Note` measured the way since the last evaluation,
  so a player under 50 m per evaluation (3.3 m/s, a player on foot) never had a direction.
  Now the record has `From`, where the way of the next heading starts; it moves only when
  the level way from it reaches `TravelSeen`. A kept heading is made level again at every
  note.
- `FarEnough` takes a travel point at the planet's centre, or a radius not above 0, as far
  enough, instead of holding the player for ever.

**Not covered:** these two changes were read by the main model and their tests run; the
independent reader saw the task before them, not after. And Hendrik's word for the commit
was "write a hand-off for the night before committing and sleeping", given before the
changes were built; he has not seen them.

## 2a. What task 6 left

`Engine/Directing/Director.cs`, with `DirectorTests`. The plan's task 6 says the rules as
built; these came on the way and were not in the first plan:

- **Waiting for the slot** (Hendrik: spawns are distributed fairly among all players). A
  player refused for a busy slot waits; while a slot is free the longest wait goes first,
  of equal waits the one whose last job is the earlier (`PlayerTravel.WaitingSince`,
  `LastJob`). Measured by the reviewers: 16 players and one slot went from one player
  with every job to counts within 1 of each other.
- **The cooldown** (Hendrik): `SpawnCooldownTicks`, 7200, from the tick a cluster lands
  for the player (`CooldownUntil`).
- **A busy slot sets no retry delay** (Hendrik).
- **The heading** is cleared by a change of planet and ends `HeadingLifeTicks` (7200)
  after it was last set (Hendrik); a note that comes that long after the last one starts
  the way anew (the main model, told to Hendrik: a respawn far away gave a heading from
  the old place). `Warnings()` warns of a life not over the gap between two evaluations.
- **A landing** is the spawn job's word (`State` Spawned or the anchor `Added`), applied
  once; the table's record alone is none.
- **The area** is counted around the ground under the player.
- **Error lines** are held back per kind for 3600 ticks.
- Every field of `PlayerTravel` is of the session (task 8); a restart makes every record
  anew.
- **A cleanup after the task** (a review of the whole director, 2026-12-12): `InFlight`
  and `Last` are gone from `PlayerTravel`. Whether a player has a job is asked of the
  director's job list by their id; the travel point of a landing comes from the place the
  job keeps. Section 3's older points that name the two fields are from before.

Known and left, told to Hendrik: a spawn whose callback never comes holds its slot for
ever; the jobs' own error lines are not held back; a respawn within the heading's life gives a heading from the place of death, and a
respawn far away counts as travelled (Hendrik: both stay); `MinPlayerDistance` and `MinGridClearance` are
read when the director is made, the other settings live; players due in one tick are
evaluated in the order first seen, so the later seen wait a little longer under light load
(not in the counts of jobs); only four of the kinds of error line (ten since task 8) can be provoked
with the real collaborators, the others have no test.

## 2b. Astra's review of the director and the spawning side

Hendrik asked for it after task 6 (2026-12-12). Fixed, each in a commit of its own, read
by a Fable reader and run in the game:

- **The tracker ended a cluster in the middle of a batch of events** (`79bf4d8`): a grid
  the game split into three at once, and two changes of owner before one update, each
  ended the cluster by the order of the events, and the grids stayed untracked for good.
  `ClusterTable.HoldEnds`/`ReleaseEnds`; the tracker holds over a split of its own making
  until its next update and over its asking pass. A cluster that has really ended ends
  one tick later than before. Held in the game by `split-three-parts` and by the swap in
  `cluster-claimed`; each fails with its hold taken out. No test can see the release in
  `Unload`.
- **A scatter distance from about 1e14 m hung the planner** (`f9486a7`).
- **Work without a terrain sample was not charged between candidates and jobs**
  (`4dc53f0`): the work is now one number from `PlanJob.Cost` to the runner's tick.
- **A pass over the director's jobs could skip one** (`abda76a`), from the cleanup.

Found and left, **to mind later**:

- **Two placement jobs at once can stand closer than the clearance.** A reservation
  refuses overlap only; a live record refuses overlap and `MinGridClearance`. With two
  slots both jobs can pass their checks before either cluster exists (reproduced: 130 m
  apart against 300 m). One slot cannot. **Fix it before `MaxSpawnsInFlight` goes above
  1** (task 7 measures for that decision).
- No longer open, nothing of the director is saved (section 2d). **The window of a save
  in section 3, task 8, is real:** at a dedicated server's restart
  the game delivers the prefab callbacks and saves without another update of the
  components (`MySession.Unload`, read in the decompiled game); Astra's save and reload
  gave a player who had not moved the cluster and a second job.
- **The runner's block budget has no unit test:** a spawn needs the real tracker, which
  cannot be built outside the game. **Task 7 builds a case in the game for it** (Hendrik,
  2026-12-12), with a fake `IPieceFactory` as `TrackingTest` has one: pieces of known
  block counts, and how many are started in a tick. No interface between the runner and
  the tracker for a unit test's sake.
- **For phase 11 (Hendrik, 2026-12-12):** a scatter distance that large gets a warning
  when content is loaded, with the other checks of the settings.
- Small: a piece times out at its 601st look, the design says 600 ticks; the admin's list
  shows a cluster about to end as live for one tick.
- Reached only by a collaborator that calls back in or is broken, left: `Unload` or a
  switch-off from within the master generator's draw (Astra again at task 8: such a
  draw can still open an attempt, move the travel point, or leave a job after an unload;
  `System.Random` calls nothing back); a handle whose `Progress` throws while its job is cancelled is not discarded; a
  table clock at `long.MaxValue`; an end handler that holds the ends during a release.
- Read in the game, not seen to happen: `MyPrefabManager` pushes callbacks onto one
  `Stack<Action>` from the game thread and from its worker.

## 2c. What task 7 left

The director runs in the game: `Game/Directing` (`GameDirectorWorld`, `GridsCheck`,
`SafeZonesCheck`), the session (`ScrapyardSession.Director`, `UpdateEngine`), the runner's
`Update(workDone)`. The plan's task 7 has two blocks of amendments that say it as built;
the notes' *Director* and *Safe zones* have what was read and run, and the measurements.

- **It is on** (Hendrik: `master` is not used on a real world yet), with no switch before
  task 9. Nothing of it is saved (section 2d).
- **Decided by Hendrik on the way:** no second check before the anchor (the first grid
  comes 2 to 5 ticks after the hand-over); a job whose planet goes while it runs is not
  stopped (the check was built and taken out; the world still follows planets that are
  added and removed); `MaxSpawnsInFlight` stays 1 (a job held the slot 3 to 28 ticks of a
  run interval of 60).
- **Open for Hendrik, asked and not answered:** whether a failed attempt waits less than
  a minute. Measured: 29 of 100 jobs with 24 candidates found no site, all for the ground.
- **Not explained:** single updates of the runner of 9 to 12 ms, also with nothing to do.
  Offered to Hendrik as a follow-up: time the same stretch around an empty body as a
  control, to see whether the pauses are the game's.
- **No test holds:** `Players` with a real player (the run by hand, task 9); the session
  not made on a client and not made after a table that could not be read; the
  constructor's guard for one planet that throws; the tie of two planets by entity id.
- `PlayersCheck` asks the world's `Players` once per candidate, and the game's world works
  out planet and safe zone for every player each time. Cheap in the measurements (made-up
  players); if it shows with many real players, one reading per update is the change.

## 2d. What task 8 left

**Nothing of the director is saved** (Hendrik, 2026-12-12). The per-player records are in
memory for the session; after a restart every player is new: no travel point, no cooldown
or retry delay, no open attempt, and a first attempt without the chance roll. One cluster
per player and restart is wanted. Within a session a record stays over a relog and a
respawn.

- **How it came.** The task was first built as planned and amended after Astra's review
  of its plan: the records in `Scrapyard.Travel` with a last-seen tick, the session's save
  with a read-back, the window of a save written as landed in the text only. It passed
  two rounds of an independent reader (2297 unit tests, 31 in-game cases). Then Hendrik
  asked whether the records could hang on the identity or the character (read: no
  storage on an identity or a player; a character's storage goes with a respawn), asked
  what the records are used for, and decided that nothing needs to outlive the session.
  The build was taken out of the tree uncommitted. What it found is in the notes,
  *Persistence*, should records ever be saved again.
- **What the task became:** a removal. `TravelText`, `Director.Text()` and `Load`, and
  what only they needed (`LandAll`, `StartAnew`, the load counter, two error kinds, the
  branches for a job whose player has no record) are gone. The director in an update is
  as before: 400 seeded runs of the old and the new engine were identical.
- **Gone with it:** the window of a save (section 2b, section 3), the question of
  dropping old records, the text that clients would have received.
- **For task 9:** "first attempt used" and every other field of the status are of this
  session. The run by hand shows a reload: the player is new and gets a first attempt,
  unless the area around them is full or the slot busy (the plan's task 9, step 5, is
  brought to it).
- **Reviewed** by a Fable reader in three rounds and, at Hendrik's word, by Astra, whose
  mutations showed that no test held a record over a player's absence, an open attempt
  over a change of planet, or the area limit over a restored table; three tests hold
  them now. A state only a load could make (first attempt used, no point) is no longer
  served.
- **Gaps in the unit tests that were there before and stay** (the reader's mutations): no
  test fails when `TakeOut` does not apply a due landing, nor when it leaves the flight
  in the list.

## 2e. What task 9 left

`/sy director` says what the director is doing, `/sy director on` and `off` switch it
(`Engine/Directing/DirectorStatus.cs`, which only reads; `AdminCommand`; `CommandServer`,
which gets the director and its world from the session). The plan's task 9 has the
amendment after Astra's review of its plan and an "As built" block; the notes' *Admin
commands* has the lines.

- **Independent reviews are Astra's again** (Hendrik, 2026-12-13, "until told
  otherwise"). A Fable reader had begun on task 9 and was stopped.
- **Run by hand** by Hendrik on 2026-12-13, single player: fine. His one finding was the
  memory of ended clusters: ten ended clusters from earlier sessions kept an area full
  for an hour. He set it to ten minutes (`TrackingSettings.EndedClusterMemoryTicks`
  36000, a commit of its own).
- **Still shown by nothing:** a real player's chat, identity and name on a server
  (`TryGetIdentityId` with a real Steam id), a relog, a client's command reaching a
  server and its answer coming back. A run on a server waits until the mod is uploaded
  (Hendrik, 2026-12-12).
- **Done beside the task** (`4fabfab`, four reviews by Astra): no command answer is
  dropped by the wire any more. Every line the command server answers with is fitted to
  the room a message has (`CommandWire.Fit`, 1983 bytes), a wrong word is repeated cut
  to 40 characters, an id of content whole. The notes' *Admin commands* say what was
  tried and taken out again. Also `b1c240f`: test names that said "hour" for the
  director's error repeat of 3600 ticks, a minute, which is the intended value.
- **Not decided:** the retry delay stays 60 s; the run by hand gave no reason to change
  it.
- **For the settings phase:** a trigger with fractions can read `6000 of 6000 m` just
  before it is reached.

## 3. What the later tasks have to mind

From the review of task 3; none of it is built, and none of it is in the plan's text of
those tasks yet. **Whoever briefs a task reads its point here first.**

- Task 4, `CandidateRing.Centre`: takes the heading as given. `Note` keeps it level at the
  player's place, so the ring need not level it again; a zero heading means none.
- Task 6, the director:
  - `Note` wants a unit `up`. A longer or zero vector gives a wrong heading without a sign.
  - A player who is not alive has a position that means nothing (zero in the respawn
    screen). Their travel point is taken from the place the job keeps (`Last` then),
    never from `PlayerState.Position`.
  - `RunIntervalTicks` of 0 would divide by zero where the run is "every so many ticks".
    Guard it there; the warnings for an edited settings file are phase 11.
  - From the review of task 5, on the placement job as built:
    - A job that spawns ends in the spawn's callback, not in a step, and `Step` returns 0
      for it. The director's loop looks at every job in every update, whatever is left of
      the budget, and takes out the ended ones; only the stepping stops when nothing is
      left.
    - `Step` can return more than it was given: one spot of a plan goes over, and a step
      that took no sample returns 1. What is left of the budget can go below 0, and what
      the director hands the runner can be more than `SamplesPerTick`.
    - `Unload`: `Cancel` does nothing to a job that spawns, and a late callback would
      still end it, release its reservation and write its line. So that "no callback of a
      spawn changes anything afterwards" holds, the director gives `Spawn` a callback of
      its own that it can switch off, or the job gets a way to be dropped.
    - The planet of a job is `PlacementJob.Planet`.
- Task 7:
  - The case in the game for the runner's block budget (section 2b).
  - **To measure and bring to Hendrik:** how long a spawn lasts in the game, and with it
    `MaxSpawnsInFlight` 1 or 2 (he asked; one slot serves about 600 clusters an hour at
    300 ticks a spawn, which was an assumption; the budgets per tick are shared, so a
    second slot costs little while a job waits on the game). And how often a job ends with
    no site on real ground: if often, a shorter delay than `RetryDelayTicks` for that
    case, or more candidates (he asked why a failed attempt waits a minute).
  - The session calls `Update` once a tick and nothing of the director from within a
    callback of it; the guards against calls from within are for what is not the session.
  - `CandidatesPerTick` limits the candidates refused by a check or by the ground point.
    A candidate that passes the checks and is rejected by the planner costs about 50
    samples, so with 500 samples a tick about ten can go through every check, the grid
    and safe-zone queries among them, in one tick. The case's timing note measures it.
  - The repeat of a director's cluster by `/sy theme … at <site>` takes
    `GetClosestPlanet(site)`; the director's world takes the planet whose ground is
    nearest. For a moon inside a planet's gravity the two could differ. Not checked.
- Records are of the session (section 2d): a restart ends every cooldown and wait and
  makes every player new. Within a session records are never dropped; one identity is a
  few hundred bytes.
- Task 8, no longer open (nothing is saved, section 2d): **a window to settle** (the whole-director review, 2026-12-12): the tracker
  opens the table's record when the anchor arrives, inside the game's completion; the
  spawn job's outcome becomes `Added` only at the runner's next update, and `Text()` lands
  by the spawn job's word alone. A save between the two has the cluster in the table text
  and the attempt still open in the travel text, so a reload gives the player the cluster
  and the attempt again. Check in the decompiled game whether a save can fall into that
  frame; if it can, the save path lands also by the table's record (the record is dropped
  afterwards only when the spawn job is cancelled before its next step).
- Task 8, no longer open, from Astra's review of task 6's specification:
  - The plan's case calls `Load` on the session's director after many updates. The
    contract now allows that while no job is in flight; the case must see to it.
  - `Text()` never throws, but a text that is wrong (null, or empty after a failure) must
    not be written over a good save: the session checks what it got before it sets the
    variable, and keeps the save's text otherwise (design §8).
- Task 9, the status: "travelled 4210 of 6000 m" has to handle a record without a point or
  on another planet itself; `AlongSurface` gives a number for anything. From the same
  review: a job before its first step has no theme and no candidate (show it as queued);
  `DirectorStatus.Lines` gets no id of who typed, so "the one who typed first" needs a
  rule (first in `places`, say) and so does who is left out of the eight; a connected
  player without a record is shown without one being made; `Outcome` is of this session
  ("last" says so); a retry shown as "in 42 s" comes at the first evaluation after it, up
  to 15 s later; the themes' line can pass the 2000 bytes of a message (`CommandWire`) and
  has to be split. New since: the status can say that a player waits for the slot or is
  in their cooldown, and until when.
- **Decided (Hendrik, 2026-12-12):** jobs of admin commands do not count in
  `MaxSpawnsInFlight`; they are rare, and so it is the least code.
- **For phase 11 (Hendrik, 2026-12-12: it stays until then):** how much the director writes
  into the game log (a theme line and a failed line for every attempt, 96 an hour for one
  player whose attempts all fail; design §9 wants it quieter, the settings and the
  engine's own log are phase 11).
- Task 10, the roadmap's *Found in phase 8*: it is begun (the truck, below). To add: for
  phase 11, `DirectorSettings` into the settings file (now 18 values, with
  `HeadingLifeTicks` and `SpawnCooldownTicks`), how much the director logs, and the checks `Warnings()` lacks
  (an interval of 0, a chance outside 0 to 1, a nearest distance over the farthest, a
  trigger not above 0, negative counts; the text of a warning should name the values).
  And two limits of the placement job as built, which only a collaborator written against
  it reaches (task 5's last review): a check's `Name` that cancels the job while the "no
  site" text is built does not keep the later names from being read; an exception whose
  `ToString()` gives null leaves the error line without its text.

## 4. Decisions on the way, and who took them

Hendrik:

- A pinned piece on a loose parent: the parent is held (task 2).
- Site checks beyond players, grids, safe zones and clusters: none now, `ISiteCheck` is the
  place for more.
- The command: `/sy director` and `/sy director on|off`.
- Players by identity id, not Steam id.
- The `Loose` profile of the example content at 12°, in a commit of its own.
- The heading adds up slow travel (section 2).
- The steep-site case is run again and its cause looked for once more, whatever the
  profile says. It is in the roadmap under phase 12, with the open point on spawn
  protection. Whether to do it earlier as a spike of its own was offered and not answered.

## 5. The truck on the steep site

The first truck set down on the 14.3° site of the test world is struck in the tick the
planet's collision appears, breaks, and digs the ground; later trucks there lie in the hole
and stay whole. No variant avoided it. **Why it is struck is not established.** All of it is
in the notes, *Why only the first truck there breaks*, and the roadmap entry says what to
run next time. The throw-away cases of the investigation are not in the repository.

Also open from there, for Hendrik, in the example content: the Farm's wheelbarrow still
lies at 43.3°.

## 6. How the work went, beyond the phase 7 handoff's section 7

- `CLAUDE.md` of the project holds: the main model plans, briefs and reviews; an Opus agent
  builds each task; findings go back to that agent; Hendrik approves, then the commit.
- **A review by the main model is not an independent one.** Task 3 went to Hendrik as
  "nothing to send back" after the main model's own read. He asked for an independent
  review; a reader who had not written the plan, given the files and not the conclusion,
  found the heading and the `FarEnough` cases. From task 4 on: the main model's read, then
  an independent reader, then Hendrik.
- **The independent reader is a Fable subagent; Astra (`gpt-6.3-astra` on Codex, started
  as a delegated review task) only when Hendrik asks for it.** His word of 2026-12-12,
  during task 6; for task 5 and the plan of task 6 he had asked for Astra. On task 5 a
  Claude reader had found no blocking defect; Astra then reproduced six against the built
  engine, and found more in each round of fixes until its third pass. What that showed
  holds for any reader: it reproduces by running and breaks the code on purpose to see
  whether a test notices; the fixes of a round are read again, not only the first build;
  it gets the files, the plan and the decisions, never the earlier conclusions; and it
  keeps what the real callers can reach apart from what only a hostile collaborator can.
- A question of Hendrik's is not an approval. "Can we commit now?" was one, and was taken
  for the other once.
- Changes that are not the task's go in commits of their own (the slope, the notes on the
  truck, the roadmap entry).
- The research claim that C# 6 code cannot call a method with an `in` parameter was wrong:
  the language version limits what the mod writes, not which members of the game it calls
  (notes, *What the language version limits*).

## 7. Next

1. Task 10: the documents, the phase 9 handoff, the review of the whole phase. Ask
   Hendrik first whether Astra is to review its plan.
