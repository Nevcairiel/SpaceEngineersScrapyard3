# Phase 11a: open tests and spikes

**22 December 2026 · Approved by Hendrik, amended after a review by Fable and
approved again the same day.** Based on `01ff8a7`. Follow the
[working agreement](2026-12-15-phase-11-handoff.md#working-agreement).

**Goal.** Answer every point the
[roadmap](2026-12-09-roadmap.md#open-points-that-belong-to-a-phase) gives to
Phase 11a before today's content is converted in Phase 12. A point is
answered by a test, by a run with its result in the notes, or by a stated
reason to leave it.

**Done when**

- the unit tests with everything moved far from the origin pass,
- the in-game suite passes on a planet that far out,
- both are shown to fail when a position goes through a `float`,
- each point has its answer in the notes and is struck through in the roadmap.

**Not in this phase.** New features, changes to example content, Workshop
uploads and the two-player checks. A spike ends with findings and a
recommendation. What Hendrik wants built from it gets its own plan.

## Decisions for Hendrik

Approving this plan approves these four.

1. **Planning on a thread of its own moves to Phase 12.** In the closing suite
   of Phase 11 the first step of a job after a start took 91 ms. In the second
   pass of `director-measured` the slowest took 2.8 ms. What larger content
   costs is not known yet, so Phase 12 measures it, first use included, and
   decides.
2. **Some missing tests are not written.** They are in [Left without a
   test](#left-without-a-test), each with its reason.
3. **The far planet is not part of every test run.** It adds about four
   minutes. It runs at the end of a phase, before a release and after a
   change to code that handles world positions.
4. **`/sy theme … at` keeps its rule for the planet.** It takes the nearest
   centre among the planets whose voxel box holds the place. The director takes
   the one whose average radius is nearest. They differ only where a small body
   hangs so low that its box reaches the ground of a larger one. For a 19 km
   moon that means a centre less than 16 to 28 km over the ground. On the moon
   itself both agree.
   Under such a body the command normally says the place is on no planet, so
   nothing is placed on the wrong one.

## Found while planning

- **The far planet already works.** The unchanged suite ran at `01ff8a7` with
  the planet, grids and character of the test world moved. Every run ended
  with `NEXT passed=41 failed=0` and `DONE passed=47 failed=0`, its second
  session after a save and reload.

  | Moved by, on each axis | A repeated truck and the wheelbarrow on it, off the first |
  | --- | --- |
  | Nothing, final suite of Phase 11 | 0.0649 m, 0.0000 m |
  | 10,000 km, round | 0.0649 m, 0.0000 m |
  | about 10,000 km, uneven | 0.0649 m, 0.0000 m |
  | about 50,000 km, uneven | 0.0648 m, 0.0044 m |

  The 4.4 mm are no sign of a far-out error. Earlier runs at the origin gave
  0.0001 to 0.0056 m for the wheelbarrow.
- **These runs prove less than they seem to.** The suite mostly compares
  a plan with what came of it, so a slip in both could pass. Tasks 1 and 2
  compare with the figures at the origin.
- **The runner's block budget across two jobs is covered** by
  `SpawnRunnerTests.TheJobsShareOneTicksBlocks` and `runner-block-budget`.
  The roadmap still lists it as missing.
- **Stopping the server saves the world**, by source reading.
  `MySession.Unload` saves on a dedicated server when `RestartSave` is on. So
  a graceful stop may only follow the second session. After the first it
  would overwrite the save that `half-cluster-saved-first` makes in the
  middle of a spawn.

The output is in `..\SY-Phase11-Work\FarProbe`.

## How we work

- Tests and fixes go to `master` in small commits. Code and documents stay
  apart.
- Spike code is thrown away. It lives in a clone under
  `..\SY-Phase11a-Work`. Its patch and logs stay there, its method and
  figures go to the notes.
- For each new test, break the rule it holds once and see it fail.
- After each task that changes code, run the unit tests and the full suite.
  A fresh Opus reviewer then reads the result with the run output.
- Notes say for each finding whether it was read, run or seen by a player.

## Task 1: Runner for the far planet and a graceful stop

**Files:** `tools/Run-Tests.ps1`, `tools/RunChecks.ps1`,
`tools/Test-RunChecks.ps1`, `plugins/ScrapyardTestHost/Plugin.cs`,
`GameTestSession.cs`.

**Far planet**

- New switch `-FarPlanet`. It adds the [offset](#the-offset) to every entity
  position in the fresh copy of the test world. The committed world stays as
  it is.
- It moves the character in its cockpit too, whose position is stored twice.
  The run fails if one in `SANDBOX_0_0_0_.sbs` was left behind. The output
  names the offset, so a far result can't pass for a normal one.
- Test the shifting in `Test-RunChecks.ps1` on a small sample file, with a
  negative coordinate and the planet's corner position in it.

**Precision.** The recorded plans are written to 0.1 m and cover little of
the rest. A new case `positions-precise` compares with figures recorded at the
origin, taken from the planet's centre in `double`:

| Figure | Tolerance |
| --- | --- |
| Up at 24 directions | 1e-9 |
| Ground at the same directions | 0.02 m |
| Planned and measured position of each static piece of one cluster, in the tick it arrives | 0.02 m |
| Site in the cluster table | 1 mm |
| Centre in the cluster table | 0.02 m |
| Site and centre after the reload, against those before the save | None, must be equal |

The game returns the ground on a lattice of 4 to 8 mm, so 1 mm is not possible
there. At 10,000 km a `float` is off by up to 500 mm on each axis, so 20 mm
still shows it. The case runs at the origin too. A second case,
`positions-reloaded`, makes the last comparison in the second session.

**Graceful stop**

- The runner writes a request file into the instance folder after `DONE`. The
  plugin sees it in `Update()`, deletes it and calls `Torch.Stop()` from
  another thread, as `Stop()` waits for the game thread.
- After `Stop()` returns, the plugin checks by reflection that the session's
  statics are null and both world variables are gone, and logs the result.
- The runner waits up to 60 s for that line in Torch's own log, then ends the
  process, as Torch does not exit by itself. It fails the run if the line is
  missing or bad, or if Torch wrote "Failed to wait for the game to be
  stopped".
- It also fails on a `Scrapyard: error:` line during the unload, or if the
  world file is not newer than the request or lacks `Scrapyard.Table`. This
  covers the save at shutdown and a save in the second session. The runner
  sets `AutoRestartSave`, on which that save depends.
- The first session still ends with a forced stop. Before it the runner asks
  the plugin to flush the logs and waits for its answer, as the last lines of
  the session, an error line among them, can be lost otherwise.

**Whole numbers in cases.** The zones of `director-spawns` stand at whole
metres, which a `float` still holds far out. Move them to quarter metres,
which only a `double` holds there. `signal-exchange` uses places near the
origin. It tests the exchange, not positions, and stays as it is.

**Result:** a normal run and a run with `-FarPlanet` both pass. Then, in a
clone, cast the centre in `PlanetTerrain`, the position in `PieceHandle` and
one position on the server side of the authoring tools to `Vector3`, one at a
time. Each must fail the far run. The first shows only in the up directions,
as it tilts them by about 1e-5. Record the far figures for
terrain, pieces, tracking and reload next to those at the origin.

Record `Positions.txt` again only from a run at the origin, and follow it with
a far run. Loose pieces are not in it, as they move after they arrive.

## Task 2: Unit tests far from the origin

**Files:** `Planning/FakeTerrain.cs` and a new `FarFromOriginTests.cs` in each
of `Planning`, `Directing`, `Tracking` and `Signals` under
`projects/ScrapyardUnitTests`, and in `Commands` and `Authoring`.

Add `MovedTerrain(FakeTerrain inner, Vector3D by)` to `FakeTerrain.cs`. It
passes `SampleStep` on. Each test then runs three times:

1. at the origin,
2. moved by the offset. Positions, moved back, and distances must agree within
   1 mm, directions within 1e-8, and decisions, counts and random draws
   exactly,
3. moved, with one input position cast to `Vector3`, repeated for each input.
   This run **must differ** from the first by more than those limits. If it
   doesn't, the test could not have seen a slip and fails. Only one at a time,
   as equal errors cancel in a distance. What is packed and unpacked is
   compared with the original before the cast.

For a yes-or-no answer the data lies 0.1 m inside and 0.1 m outside the limit.
`ClusterList` prints whole metres and is tested at its limit.
A marker is drawn about 20 m from the camera, so that a slip moves it by
whole pixels. Choose places where the cast moves an input by at least 0.2 m.

### The offset

(10,000,123.37, −10,000,217.61, 10,000,089.83) m, in the unit tests and in
the game.

At this distance a `float` has steps of 1 m but still holds every whole metre
exactly. Tests like whole numbers, so with a round offset a slip on the
planet's centre would go unseen. Hence the uneven figures.

Further out the errors grow, but no other kind of slip appears. At 10,000 km
they are already 25 to 500 times the tolerances.

| Area | What runs three times |
| --- | --- |
| Planning | `PlanJob` for the three example themes on level, sloped and round ground |
| Directing | `CandidateRing.Centre`, travel along the surface, `PlanExtent.Of`, `SiteChecks`, a director from first evaluation to landing |
| Tracking | `ClusterTable.CountNear`, `TableText` written and read back |
| Signals | `SignalScan`, `SignalView`, `SignalWire` packed and unpacked |
| Commands | `SpawnPlace.Ahead`, a place typed or pasted as GPS, `ClusterList` |
| Authoring | `Support`, the rays of a Measure and a Loot request and Ground results packed and unpacked, `MeasureView`, `GroundView` and `LootView` with a near camera |

A Measure reply holds no world position and is left out. The server side of
the authoring tools runs far out in `live-selection`, `ground-preview` and
`pin-export`. Drawing on a client is seen in [Task 8](#task-8-player-session).

As a last proof cast one position to `Vector3` in the planner, in the ring and
in the wire, one at a time. Each must fail a test.

**If a test fails,** fix the cause in the same task with its own commit.

## Task 3: Missing tests

Small seams are allowed where named here. They must not change behaviour.

**Unit tests**

| Test | Seam |
| --- | --- |
| An error in the session's update is written once and then held back | Move the session's private `Guard` to `Engine` |
| A `Scrapyard.Table` that is no text gives no clusters and is reported | Pure function in `SavedTable` that takes the variable as an object |

**In-game cases**

| Test | Where |
| --- | --- |
| The session itself ran `OwnerCheck` | A flag on the registry, set by `OwnerCheck.Apply`, read in `owner-faction-found` |
| Refusals: no `Owner` in the defaults, faction gone at command time, theme not for this planet | Three rows in `commands-spawn` |
| Repeat of a theme | `commands-spawn` |
| No placeholder prefab at all | `placeholders-hold`, with an internal constructor of `PlaceholderPool` that takes other names |
| A piece whose prefab can't be read | `pieces-stand`, with the file unloaded while another of its prefabs is in use. Own runner and log, as an error line fails the run |
| A loose piece with no ground under it is let go after 60 ticks | New case `hold-lets-go` |
| A prefab with one grid emptied by processing | `processing-clears` |
| A pasted copy of a cluster's grid is not tracked and does not change the cluster | `clusters-tracked` |
| A merge of a cluster's grid with a foreign one | `clusters-tracked`, with `MergeGrid_MergeBlock`, once with the cluster's grid surviving and once with it merged into a larger or static one |
| A split within the own-split window that lost no blocks | `split-custom-window` |
| What the game answers for the ground of a deleted planet | `director-spawns`, after its moon was closed |
| A tick in which the director throws gives the plans no work, the next one does | `runner-block-budget`, through `ScrapyardSession.UpdateEngine`, with a director whose world throws once |

**Damaged table.** New switch `-DamagedTable`. After a normal run it cuts the
saved `Scrapyard.Table` in the middle of a line and starts a third session with
its own case list. The session must start without clusters and without the
director, answer commands, report the fault, and keep the damaged text in
`Scrapyard.Table.Unread` through a save. The runner expects exactly the one
error line of the table there, and no start line of the director. It ends the
session with the graceful stop. Run it at
the end of a phase and after changes to tracking. `Read-ExpectedCases` and
`Get-DirectorProblems` in `RunChecks.ps1` learn the third session.

### Left without a test

| Point | Why |
| --- | --- |
| `SpawnPrefab` throws at once, or its callback never comes | Nothing we can pass makes the game do it. By reading, the first gives the placeholder back, the second costs one of 30 until the session ends |
| Catches in `SaveData`, `BeforeStart` and around the command server, and the "not started" reply | They need a fault built into the core for the test. The code is short and was read in three phase reviews |
| `GameDirectorWorld`: a planet or subscription that throws. Tracker: its guard for a single grid | The same |
| `GameDirectorWorld`: tie of two planets by entity id | Takes two grounds at exactly the same height. Either is right |
| Autosave, Save As and Torch's save | All call `SaveData`, by reading. The mod's own save and the save at shutdown are run |
| A grid claimed at load | `SavedTableTests` covers the rule and `cluster-claimed` the game's side |
| `PlanChecker`: heading of a ring piece that faces its parent, length of a hole in a line | A finished plan does not show either. `PlanJobLineTests` covers both rules |
| Headings over 360° or under 0° | Only their direction is used |
| `example-clusters-planned` takes the first planet | The test world has one |
| Over-long `spawned … : <failure>` and error lines | Same fitting as the tested lines |
| Unit tests for the admin check and for the builders `GridSnapshot` keeps | `commands-spawn` and `live-selection` check both in the game |
| The director's other seven kinds of error line | Only a fault in the engine itself reaches them. What its collaborators can provoke is tested |
| Two pieces that count one prefab's uses | Each holds the prefab only while it is built, so an overlap is chance. `prefab-loader-counts` covers the counting |
| `SpawnRunner` passes on an owner of 0 | A rule for callers. The commands and the director refuse such a faction |
| Every path through a client | The dev server has none. Task 8 covers those one account can show, the rest waits for the check with two players |
| `EnableSelectivePhysicsUpdates` on | An empty server then simulates nothing, so the suite can't answer it. By reading, a loose piece far from every player stays where it was set until one comes near. The setting is off by default and the engine warns about it |
| Held ends released when the tracker unloads | The session is over by then, so nothing depends on it |
| `TakeOut`, `ThemeDraw`, other grids after a split, closed armour part | No difference can be seen from outside, or the case can't choose which part closes |

## Task 4: Load a real Phase 10 save

- In a clone at `8bedc7c`, run the first session and keep the world it saved.
- Start the current build on a copy of it with the second session's cases.
- Take the first session's notes and results along, as the second session's
  cases read them.
- **Expect** no table error and a settings file created with the defaults.
  After a save, `Scrapyard.Table` must equal the Phase 10 one apart from the
  clock and what the cases themselves changed.
- `settings-second`, `positions-reloaded` and other cases that need notes of a
  newer first session will differ. Write the list before the run. Any other
  failure is a finding.
- The plugin on the dev server is the current one in both halves.

This runs once. Keep the world as evidence outside the repository.

## Task 5: Spike, trees and boulders in a site

By reading, a mod can disable the trees in a box through
`MyEnvironmentSector.DisableItemsInBox`. The server saves that and sends it
with the sector to a client that gets the sector later. A client that already
has the sector hears nothing.

The server has trees only within about half a 64 m sector of a dynamic
entity. So a throw-away plugin makes the sectors under a site exist first and
then reads their items. It counts those inside a piece's box, and those within
5 m of one.

Answer by runs on the dev server, on wooded ground:

1. How many trees and boulders stand inside the example clusters on ten
   wooded sites? This says whether the problem is worth solving.
2. Does `DisableItemsInBox` work from a mod, and does it hold through a save
   and reload and after the sector was removed and made again?
3. What happens to a boulder that already exists in the box?
4. What does a dynamic piece do when trees appear inside it? Record movement
   and lost blocks over 600 ticks. As a control, set the same piece on the same
   site with the box cleared before.

The part with a client is in [Task 8](#task-8-player-session).

**Result:** clear, leave or avoid such ground, with the cost of each. For a
client that already has the sector, clearing needs mod code on the client. Its
test needs an upload and belongs to the plan for that feature, if you want it.

## Task 6: Spike, pieces that meet the ground

**The struck truck.** Repeat the trace of the [first
investigation](../Scrapyard-Implementation-Notes.md), "Why only the first
truck there breaks". Each site takes one truck per session, as the first
truck damages the ground. The sites are the 14.3° one, two others of 13 to 15°
and two under 3°.

| Session | Setting |
| --- | --- |
| 1 | As shipped |
| 2 | The world's `EnableVoxelDestruction` off |
| 3 | The world's `DestructibleBlocks` off |
| 4 | The grid's own `DestructibleBlocks` off, on again after 60 ticks |
| 5 | The same, on again after 300 ticks |

A truck counts as struck when it loses a block, or when its speed or turn rate
in the tick the collision appears is over twice the highest on the flat sites
in session 1. Record both, the lost blocks, and after 300 ticks how far it lies
from its planned place, its tilt and whether the ground was dug.

Repeat a session, up to twice, only where its result decides something and is
close to the limit. Stop then, even without a cause. In that case Phase 12
decides on the protection from sessions 4 and 5 alone: they show whether it
helps, whatever the cause is.

**The other questions**, one throw-away case each:

- Does a static piece buried by 0.1, 0.3 and 0.5 m stay static after a split?
- How far do a loose piece pinned beside its parent and a part split off a
  held piece move within 120 ticks?
- How many ticks does one job of 120 small pieces need with its block types
  unused before? The timeout is 600.

**Result:** for each, fine as it is or a proposed fix. A small and clear fix
may follow in this phase with its own review. Anything larger goes to Hendrik.

## Task 7: Spike, finding a site

Of 100 places 29 found no site, all because of the ground. Use the same 100
places and seeds for every variant.

1. **Why candidates fail.** Count by reason: slope, height variation, which
   piece, which theme.
2. **A cheap look first.** Take 5 or 9 samples over the circle and skip
   candidates that can't hold. Count the good sites it would wrongly skip.
3. **Search near the best.** Draw half of the candidates near the one that
   came closest.
4. **Theme by ground.** Count the failed places where another theme fits.

Learning from earlier jobs is not tried. The site would then depend on more
than the seed, against design §5.2.

Also read how MES and LiteNPCSpawner find ground.

Compare sites found, samples used and time per job. Every variant must give
its own site again for the same place and seed. The site may differ from that
of another variant.

**Result:** a recommendation with figures, or to keep the present search. It
settles the method only. The rate depends on the content, so Phase 12 measures
it again with the converted one. Keep the patch for that.

**Decided** by Hendrik on 22 December 2026: `MaxCandidatesPerJob` is 96. Built in
`522c681`, before the close, as it changes only a default.

## Task 8: Player session

One account on `SY-Torch-Player` over loopback, with the core `979c636` that is
already on the Workshop. No upload. The results hold for that core. If a step
leads to a fix in client code, that needs a new upload with your approval.
You get one sheet with the steps and what to expect at each.

1. **Trees.** Changed by Hendrik on 22 December 2026: at a sync distance of
   5000 m, with one site 3 to 4 km away and one beyond 5 km. A throw-away
   plugin on the player server clears the trees while you are connected, since
   the uploaded core can't. It replaces the saved world of Task 5. Are the trees
   gone for the client, and can you walk through the place where one stood?
   Then the same next to you, and look again after a rejoin.
2. **Travel record.** Note the distance in `/sy director`, leave, rejoin. The
   distance must be kept and no attempt may be given away.
3. **Answers.** Send the longest line the chat takes with an unknown id, and
   `/sy clusters` next to a cluster. Both answers must arrive whole or
   visibly shortened.
4. **Client log.** It must show no director and no content load.
5. **Far planet.** Two fresh copies of one world with the core and the example
   mod, one of them moved by the [offset](#the-offset). A played world can't be
   moved, as its cluster table holds the old places. The script refuses one.
   Join each, go to the same place with the spectator camera, spawn the same
   cluster with the same seed and take the same screenshots. In both:
   - the Measure box and the Ground preview lie on the block edges, within
     about 5 cm at 5 m distance,
   - the Loot outlines sit on their containers,
   - a signal's marker stands still while you walk around it at 20 m,
   - its distance agrees with `/sy clusters`.

   What looks the same at the origin is no far-out error.

Remote control from afar and the edge of gravity are quick extra steps in the
same session: `/sy director` must show a sensible place for you in both.

## Task 9: Close

- Write into the working agreement when the far planet and the damaged table
  are run.
- Run the unit tests, the full suite, the far planet and the damaged table on
  the final commit.
- Write each answer into the notes and strike the roadmap's points. Move
  off-thread planning to Phase 12.
- A fresh Opus reviewer reads the whole phase.
- Hand off with the proposals from the spikes, for Hendrik to decide one by
  one.

## Order

Tasks 1 to 4 come first, in this order. The spikes 5 to 7 don't depend on
each other. Task 8 no longer needs the world from Task 5.
