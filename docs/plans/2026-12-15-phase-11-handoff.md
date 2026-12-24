# Scrapyard handoff — Phases 11 to 12

**24 December 2026 · Phase 12 is under way.** Its part 1 is done, and
[part 2](#phase-12-part-2) comes next. Hendrik closed Phase 11a and
[clearing trees](#clear-trees-at-a-site) on 23 December 2026.

**Hendrik closed Phase 11** on 22 December 2026. The one-account checks,
the final suite and the phase reviews are done. The two-player checks stay
open on a [list of their own](2026-12-21-phase-11-task-16-acceptance.md#two-player-checks).

Finished tasks and their evidence are in the
[archive](2026-12-21-phase-11-handoff-archive.md).

## Start here

**State at the end of 24 December 2026.** Run `git status -sb` and
`git log -6 --oneline` on `master`, here and in `..\SY-Content`.

- **Done.** Part 1 of Phase 12, the conversion: all 206 prefabs of the old mod stand as
  structures, and Hendrik has flown past them. After it, a `Yaw` on a structure was changed to
  turn the piece from the facing it has without it
  ([plan](2026-12-24-structure-yaw.md), [result](../Scrapyard-Implementation-Notes.md#a-structures-yaw-24-december-2026)).
  Fable reviewed both and found nothing major.
- **Done since:** a pool entry that names a pool and has no `Weight` weighs what that pool's
  entries weigh together, no longer 1
  ([plan](2026-12-24-pool-weight.md), [result](../Scrapyard-Implementation-Notes.md#the-weight-of-a-pool-in-a-pool-24-december-2026)).
  Opus and Fable reviewed it without a finding. No odds changed. The evidence is in
  `..\SY-Content\check\2026-12-24-pool-weight`.
- **Pushed** on 24 December 2026, both repositories, with everything up to this state. Push
  only when Hendrik asks. The content and the engine need each other, so push them together.
- **No server is running,** and nothing of this work is left half done.
- **Builds.** The Unlisted test item has core `979c636`, the
  [closing build](../Scrapyard-Implementation-Notes.md#phase-11-closing) of
  Phase 11. Later code is not uploaded. Since `979c636` a player
  can notice two changes: the new default of 96 candidates, and that trees are
  cleared. For an author, `Yaw` on a structure and the weight of a pool in a pool have changed.

**What comes next, in this order:**

1. **The plan of part 2, the themes.** Nothing of it is written yet. [Below](#phase-12-part-2) is
   what it starts from.
2. Part 3, the engine questions, after part 2. The conversion's design lists them.

**Still open besides:** the [open player checks](#open-player-checks), most of which
need a second player, and the [welder subtype](#before-public-release)
before a public release. Follow the [working agreement](#working-agreement).

## Phase 12, part 2

Write the plan in `..\SY-Content\docs\plans`. Opus reviews it, then Fable once, then
Hendrik approves it.

- **Read first,** in the conversion's repository: the
  [design](https://github.com/Nevcairiel/SpaceEngineersScrapyard3Conversion/blob/master/docs/2026-12-23-conversion-design.md)
  (*Part 2: the themes*, *How it is checked*), then
  [what the check found](https://github.com/Nevcairiel/SpaceEngineersScrapyard3Conversion/blob/master/docs/pieces.md)
  (*For part 2*). The
  [plan of part 1](https://github.com/Nevcairiel/SpaceEngineersScrapyard3Conversion/blob/master/docs/plans/2026-12-23-part-1-pieces.md)
  shows the form.
- **What Hendrik wants of the themes.** A balance between a faithful conversion and the new ways to
  compose a site, with little for them to adjust by hand. The chances follow what the old mod
  meant, not what it did. No prefab is edited. The XML explains its choices in comments, as
  a complete example for later work.
- **It touches both repositories.** The themes go into `..\SY-Content`. The content check here gets
  the two steps for themes that the design lists under *How it is checked*, as numbers 3 and 4.
  `tools/Check-Content.ps1` has only those for structures so far.
- **The first task** tries in the game how pieces of track join on steps. The engine stays as it is
  there: Hendrik chose steps and gaps over an extension of lines.
- **The XML is the source now.** Edit `Content` by hand. `tools/convert.py` is kept for
  reference and would overwrite that. One of its tests holds the files to what it writes, so
  the plan must say what becomes of it.
- **A pool in a pool** weighs what is in it, unless it has a `Weight`. Pools that are to be equally
  common need `Weight="1"` each.
- **Set a `Yaw` before the slots.** Slots, `Pivot` and `Footprint` are read in the piece's frame after
  its `Yaw`. Changing the `Yaw` later moves them against the blocks.
- **Rail Bridge 1A and 1B** need a `Pivot`, and the 24 lines "no themes yet" come out of
  `tools/accepted.txt`.
- **At its end** Hendrik makes a tour of every theme.

**Checks.** `tools/Check-Content.ps1` takes about 9 minutes for the whole mod. With `-Only` and
ids without the mod's prefix it takes one for a few pieces. The content is loose
wrecks, so a run can show a new one that rolls or tips. Find the cause before accepting it. If
only `accepted.txt` has changed, judge the results of the last run again instead of repeating it.

- The last results are in `..\SY-Content\check\2026-12-24-pool-weight`, which git ignores: the
  content check and the suite, both passed. Compare the first run of part 2 with them.
- `tools/compare_measures.py` compares the script's measures with those of the engine.

**In Hendrik's game folder** are the saves `SY12 Pieces` and `SY12 Pieces turned`, which can
go, and the junction `Mods\Scrapyard` to `..\SY-Content\Content`.

## Clear trees at a site

Hendrik approved the [plan](2026-12-23-clear-trees.md) on 23 December 2026. It was
built and closed the same day. The [notes](../Scrapyard-Implementation-Notes.md#trees-cleared-at-a-site)
have the measurements and runs.

- **Goal, reached by every truck tried.** No loose piece is thrown or damaged by a
  tree at its place.
- **Decided.** Trees are cleared where the ground is loaded, under buildings too.
  A client near the site keeps seeing the tree until a rejoin. `Spawn.ClearTrees`
  turns it off.
- **What stays.** A building that spawns without a loose piece near can keep a
  tree. Of 15 trees that stood in the box of a building, one was left. That goes
  with the example content, where 384 of 386 clusters have a loose piece. Phase 12
  counts again with the converted content.
- **Not covered by a test.** Clearing must wait for the collision of the ground
  (`HasPhysics` in `SiteClearing`). The suite passes without that wait.
- **Not in it.** Boulders, bushes and wild crops, clearing on the client, an upload.
- **Reviews.** Opus read the code and the results, then Fable the whole phase at
  `80a771c`, at Hendrik's request. Neither found anything that must be fixed in the
  core code.

## Phase 11a

Closed by Hendrik on 23 December 2026. The
[plan](2026-12-22-phase-11a-open-tests-and-spikes.md) has the tasks.

| Task | State | Result |
| --- | --- | --- |
| 1, 2 Far planet, graceful stop | Done | [Far from the origin](../Scrapyard-Implementation-Notes.md#far-from-the-origin-phase-11a), [stop](../Scrapyard-Implementation-Notes.md#stop-at-the-end-phase-11a) |
| 3 Missing tests, damaged table | Done | [Tests](../Scrapyard-Implementation-Notes.md#missing-tests-phase-11a), [table](../Scrapyard-Implementation-Notes.md#a-damaged-cluster-table-phase-11a) |
| 4 World saved by Phase 10 | Done | [Loads as it was](../Scrapyard-Implementation-Notes.md#a-world-saved-by-phase-10-phase-11a) |
| 5 Trees and boulders | Done | [Trees can be cleared for good](../Scrapyard-Implementation-Notes.md#trees-and-boulders-in-a-site-phase-11a) |
| 6 Pieces that meet the ground | Done | [A tree broke the truck](../Scrapyard-Implementation-Notes.md#pieces-that-meet-the-ground-phase-11a) |
| 7 Finding a site | Done | [96 candidates](../Scrapyard-Implementation-Notes.md#finding-a-site-phase-11a), built in `522c681` |
| 8 Player session | Done | [Trees](../Scrapyard-Implementation-Notes.md#trees-and-boulders-in-a-site-phase-11a), [player runs](../Scrapyard-Implementation-Notes.md#player-runs-at-the-origin-and-far-out-phase-11a) |
| 9 Close | Done | [Results](../Scrapyard-Implementation-Notes.md#phase-11a-closing), [decisions](#decisions-at-the-close) |

`522c681` passed 414 + 1069 + 3790 unit tests and all 50 in-game cases
(runs `2026-12-22T19:06:33.2161427Z` and `2026-12-22T19:10:14.3642299Z`). The
log is `limit96-suite.log` in `..\SY-Phase11a-Work`. A fresh Opus reviewer
found the code sound. Its corrections to the documents are in `35e18fc` and
`0e71290`, which the phase review checked.

### The three player runs

Hendrik played them on 23 December 2026 with `979c636`. See the
[notes](../Scrapyard-Implementation-Notes.md#player-runs-at-the-origin-and-far-out-phase-11a).

- **Run 1, SY11a Rest.** The travel record survived a rejoin, 3147 m both times.
  A chat line over 1983 bytes gets no answer. Hendrik decided to leave that.
- **An answer cut to fit** was seen by no player. Hendrik counts it as covered
  by the automated tests.
- **Runs 2 and 3, SY11a Near and Far.** The marker, Measure, Ground and Loot
  showed no difference between the origin and 10,000 km out. The marker's
  distance was compared with `/sy clusters` at the origin only.
- **State.** The server is stopped, its original configuration is restored and
  its plugins folder is empty. The evidence is in
  `..\SY-Phase11a-Work\Task8\Rest`.

### Task 9: close

- **Done.** The unit tests, the full suite, `-FarPlanet` and `-DamagedTable`
  passed on 23 December 2026, see the
  [results](../Scrapyard-Implementation-Notes.md#phase-11a-closing). The
  [working agreement](#working-agreement) says when the last two are run. The
  answered points are struck in the
  [roadmap](2026-12-09-roadmap.md#open-points-that-belong-to-a-phase), and
  planning on a thread of its own moved to Phase 12.
- **Reviewed.** A fresh Opus reviewer read the whole phase, built it and tried 25
  breaks of their own. It is ready to close and nothing must be fixed. The
  corrections to the documents are made.
- **Closed** by Hendrik the same day, after the decisions below.

### Decisions at the close

- **Clear trees in the mod: yes.** Hendrik decided on 23 December 2026. It gets a
  plan of its own, for Hendrik's approval. Boulders are left alone. A client near
  the site keeps seeing the tree until a rejoin unless the mod clears it there
  too, so the plan must settle that, also for `/sy … here`.
- **The example's `Loose` slope limit: stays at 12°.** Hendrik decided on
  23 December 2026. The struck truck was the wrong reason for it, and the notes
  now say so.
- **Another theme when a place finds no site: no.** Hendrik decided on
  23 December 2026. The next attempt draws a new theme anyway, about 75 seconds
  later. Phase 12 measures the rate again.
- **A higher `MaxHeightVariation` for the Hangar: left for Phase 12.** Hendrik
  decided on 23 December 2026. The content needs an update then, and buildings
  may get bigger foundations. `Task7\site-search.patch` in the work folder is
  kept for measuring again.
- **Refuse plans on a deleted planet's ground: no.** Hendrik decided on
  23 December 2026 to leave it. A cluster being placed when an admin deletes its
  planet can end up at the world's origin.

## Task 16 results

The checks followed the [acceptance plan](2026-12-21-phase-11-task-16-acceptance.md)
in `4947574` and the [precision amendment](2026-12-21-phase-11-task-16-pin-precision.md)
in `ef393a3`.

| | Check | World | Result |
| --- | --- | --- | --- |
| 1 | [Copied hangar](#1-copied-hangar) | **SY11 Project Review Local** | Passed on 22 December 2026 |
| 2 | [Cockpit and camera picks](#2-cockpit-and-camera-picks) | **SY11 Pin Precision Local** | Passed on 22 December 2026 |
| 3 | [Display, input, Ground and Loot](#3-display-input-ground-and-loot) | **SY11 Project Review Local** | Passed on 22 December 2026 |
| 4 | [Pick timings and terminal reads](#4-pick-timings-and-terminal-reads) | **SY11 Pick Timing Local**, **SY11 Pick Check Local**, **SY11 Project Review Local** | Passed on 22 December 2026 |
| 5 | [Dedicated run, final suite](#5-dedicated-run-and-final-suite) | Separate | All 8 runs passed on 22 December 2026, final suite and phase review done |

### 1. Copied hangar

Passed. On 22 December 2026 the core `cd8a9e5` replaced `99a493d` in
**SY11 Project Review Local**, and Hendrik confirmed that the results
match `Player-checks.md` in `..\SY-Phase11-Work\Task16\CopiedFacing`.
`Player-session.log` there shows the core, the spawned hangar and no
Scrapyard error. The pasted pins were not kept. The core before is in the
same folder. This also settles the "Pasted hangar" check of 21 December,
see the [checkpoint](#task-16-offline-measure-checkpoint).

### 2. Cockpit and camera picks

Passed. On 22 December 2026 Hendrik picked from a cockpit and through a
camera block in **SY11 Pin Precision Local** with core `a7580c2` and
confirmed that selection works as expected.

- **Traced.** With debug on, a parent pick hit the truck in the spawned
  hangar (`141257735737233514`). Two Auto picks then hit that hangar
  (`103185666143633448`), 374 ticks apart, with the hit grid as reference.
  All three named the grid without a cell, which Measure allows.
- **Not in the trace.** The log does not say which view a pick came from,
  and refused picks leave no line. One more chat command after the two
  picks left none, which fits the refused pick on terrain. The pastes were
  not kept and the pasted hangar was not traced.
- **State.** The save is unchanged. The settings file now holds
  `<Debug>false</Debug>`, the default, because the last trace ended with
  `/sy debug off`. `Camera-session.log` is in
  `..\SY-Phase11-Work\Task16\PrecisionFinal\Local`.

### 3. Display, input, Ground and Loot

Passed. Parts 1 to 4 ran on core `38263c9`, part 5 on `63e4d7d`. The sheet
`Player-checks.md` and the evidence are in
`..\SY-Phase11-Work\Task16\DisplayGroundLoot`.

- **Display and input passed** on 22 December 2026. Hendrik confirmed all of
  part 2 of the sheet: HUD modes, both resolutions, third person, distance,
  holstering, alerts, chat, held button, Alt-Tab and grid paste in all three
  tools.
- **Refusals passed** on 22 December 2026. Hendrik confirmed part 1 of the
  sheet: clipboard and parent survive a refused Fixed on a static build and
  an unclear support, and Shift + LMB on another grid changes nothing. With
  the same parent, Fixed and Ground then exported the dumpster with equal X
  and Z, and the headings agree within rounding. Both pins fit the schema.
  They are in `Player` next to the sheet.
- **Ground passed** on 22 December 2026. Hendrik confirmed part 3 of the
  sheet. The copied `GroundOffset="-3.45"` equals the draft on show. A rover
  on terrain has four Terrain ticks. On a deck it has four Grid ticks, with
  the amber rectangle on the terrain below. The screenshots are in `Player`.
- **Loot passed** on 22 December 2026. Hendrik confirmed part 4 of the
  sheet: Inspect, Preview, Overlaps, the rules of a spawned piece and when a
  result ends. On the pasted crane `LootTrial/Overlap` gave one overlap from
  rules 1 and 4. The spawned crane kept `ScrapyardExample/BasicLoot`. The
  screenshots are in `Player`.
- **Rules of a spawned piece.** The wheel offers other sets there, and the
  click then uses the piece's own without a word. Hendrik decided against a
  line that says so.
- **Part 5 found a fault, fixed in `63e4d7d`.** Loot often refused clear
  hits with "Ambiguous or missing block", on the ports of cargo containers
  and on the half-built stand of the crane too. The tool now finds the
  [block at the hit](../Scrapyard-Implementation-Notes.md#which-block-a-hit-belongs-to)
  by the cell rule of the game's welder. The
  [plan](2026-12-22-phase-11-block-picking.md) was carried out, all 47 cases
  of the full suite passed and Opus reviewed the result.
- **Part 5 passed** on 22 December 2026 on core `63e4d7d`. Hendrik could not
  reproduce a wrong or refused click and approved the lookup. The core is
  installed in **SY11 Project Review Local** and **SY11 Pick Check Local**.

### 4. Pick timings and terminal reads

Passed. The first run on 22 December 2026 was complete, with 30 picks per
scene and action and no refusal. See the [results](../Scrapyard-Implementation-Notes.md#pick-timings-on-a-station-of-terminal-blocks).
Every pick on a station with 1,152 terminal blocks lengthened a frame, by
4.3 to 8.4 ms, median about 6. On an armour twin the median was about 1.5.

- **Decided.** Each pick reads the full builder of every terminal block,
  which costs most of that time and runs `Save()` of every loaded in-game
  script on the build. Hendrik approved the
  [plan](2026-12-22-phase-11-terminal-reads.md) to read builders only for
  Remote Controls and for blocks that a named removal rule matches. It
  starts a new candidate. The timing run on it stands in for the second
  series the [plan](2026-12-21-phase-11-task-16-acceptance.md#pick-and-display-timings)
  asks for.
- **Done in `38263c9`.** See the [notes](../Scrapyard-Implementation-Notes.md#which-terminal-blocks-a-pick-copies).
  5,174 unit tests passed. `TR-suite` on that commit ended with
  `NEXT passed=41 failed=0` (run `2026-12-22T07:09:15.0512833Z`) and
  `DONE passed=47 failed=0` (run `2026-12-22T07:12:53.6984788Z`), without a
  Scrapyard error in the Keen log. Evidence is in
  `..\SY-Phase11-Work\ProjectReviewFixes\evidence`. Opus and Fable reviewed
  the plan. A fresh Opus reviewer read the code and found it ready.
- **Installed on 22 December 2026.** `SY11ReviewCore` and
  `SY11PickPlainCore` are `38263c9`, `SY11PickCore` is its timing copy. The
  cores before are in `Before`, in `..\SY-Phase11-Work\Task16\TerminalReads`.
- **Timing run passed.** All 30 picks per scene and action are there, none
  refused and none with a builder read. A pick on the terminal station now
  lengthens a frame by 1.0 to 4.3 ms, 2.3 in the median. On armour the
  median is still 1.5. See the [comparison](../Scrapyard-Implementation-Notes.md#which-terminal-blocks-a-pick-copies).
- **Same picks passed.** Both Ground panels equal the first run in every
  row. The log of **SY11 Pick Check Local** holds no Measure pick this time.
  The three manual picks of the timing run, on the instrumented copy, hit
  the same grids with the same references as before.
- **Removal rules passed.** In **SY11 Project Review Local** Hendrik's small
  build gave the expected line with a block named `DeleteThisBlock` and the
  other one after the renaming.
- **Files.** The steps are in `Player-checks.md`, the evidence in `Player`,
  both in `TerminalReads`.

### 5. Dedicated run and final suite

- **Uploaded on 22 December 2026.** Hendrik approved core `63e4d7d` for the
  Unlisted item `3856055120`, 269 files. It replaced `Meter-16`. Steam
  confirmed the update and the visibility. The manifest's SHA-256 is
  `DD918C11936192974880F19ADBCD35FF9DA11A33EF367FA5C767A5CE894174B3`. The
  package is in `..\SY-Phase11-Work\Task16\Dedicated`. The example and the
  probe are unchanged. The example equals the repository, apart from the
  editor schema and an empty placeholder.
- **Server prepared on 22 December 2026.** `SY-Torch-Player` downloaded
  269 of 269 core and 21 of 21 example files, none extra. A protected start
  verified `127.0.0.1:27017` before the password was removed. The original
  configuration is restored after every run.
- **Run 1 passed** on 22 December 2026, with two display faults for grids
  out of range. Its evidence is in `walk1-evidence` in the same folder.
- **Both faults are fixed** by the [range notices](2026-12-22-phase-11-range-notices.md),
  see the [notes](../Scrapyard-Implementation-Notes.md#grids-out-of-range-of-the-player).
  5,204 unit tests passed. `RN-suite` on `979c636` ended with
  `NEXT passed=41 failed=0` (run `2026-12-22T10:29:52.2182166Z`) and
  `DONE passed=47 failed=0` (run `2026-12-22T10:33:31.2938367Z`), without a
  Scrapyard error in the Keen log. Opus and Fable reviewed the plan. A fresh
  Opus reviewer read the code and approved it.
- **Run 2 passed** on 22 December 2026. After the restart both settings
  were as saved. The change after an edit by hand was refused, and both
  settings files stayed byte for byte the same, without a pending file.
  See `walk2-results.md` there.
- **Run 3 passed** on 22 December 2026. The notice for the invalid setting
  came once after each join. `/sy errors` names the setting, the file, the
  value and the default used instead. See `walk3-results.md` there.
- **Run 4 passed** on 22 December 2026. Without admin rights the notice does
  not appear for the same setting. See `walk4-results.md` there.
- **Run 5 passed** on 22 December 2026. With signals on, the notice also
  came once after each join. See `walk5-results.md` there.
- **Run 7 passed** on 22 December 2026. The save holds the tool in a cargo
  container and its shortcut on the toolbar, as run 8 needs them. See
  `walk7-results.md` there.
- **Run 8 passed** on 22 December 2026. Without admin rights the first
  command is refused once and everything after it stays unanswered, also
  after a second join. See `walk8-results.md` there.
- **Offline check of `979c636` passed** on 22 December 2026 in **SY11 Project
  Review Local**. The panel showed "Moving snapshot" for a moving parent and
  the outline notice for a build that was cut. See `Offline-check.md`.
- **Core `979c636` uploaded** on 22 December 2026 with Hendrik's approval, to
  the same Unlisted item, 269 files. The manifest's SHA-256 is
  `D505A91ABCDCF817FF7ED533875EC9648FAF8EC8D0059BFCFBB47DD0936FFCA8`. Steam
  confirmed the update and the visibility. The server downloaded 269 of 269
  files. The example is unchanged.
- **Run 6 passed** on 22 December 2026 on core `979c636`. Demotion takes the
  strip, panels and outlines away with each of the three tools in hand, and
  promotion brings the tool back without the old selections. The notices out
  of range show as described. See `walk6-results.md` there. This completes the
  [dedicated walkthrough](2026-12-21-phase-11-task-16-acceptance.md#dedicated-walkthrough-with-one-account)
  apart from the clipboard order, which was skipped.
- **Live demotion has a control.** Torch's window has Promote and Demote
  buttons. They refuse an Owner, and the game makes an Owner of every admin
  in the server configuration. **SY11 Walk Role** therefore keeps the admin
  role in the save only.
- **Clipboard order skipped.** On 22 December 2026 Hendrik decided to skip the
  in-game check of a copy against an arriving `/sy content` and to treat it as
  irrelevant. It was not played and is no longer open. The order is covered by
  unit tests in `LootClipboardTests`, `MeasureDeliveryTests` and
  `ReportTransferTests`.
- **Compared with Phase 10 on 22 December 2026.** Both suites ran on the same
  dev server with the same world, seeds, sites and content. `8bedc7c` ended
  with `DONE passed=38 failed=0` (run `2026-12-22T12:28:44.1803144Z`), the
  candidate is `RN-suite` above. The defaults, the recorded plans and the
  spawned clusters are the same. Only the harvester's recorded measures moved,
  by up to 0.002 m, from the wheel placement. All 38 cases remain. See
  `RESULT.md` in `..\SY-Phase11-Work\Task16\Phase10Compare`.
- **Phase reviewed on 22 December 2026.** A fresh Opus reviewer and, at
  Hendrik's request, Fable read the whole phase apart from each other. Both
  call it ready for the phase decision and found no fault that must or should
  be fixed in the mods. The reports are `REPORT.md` in `PhaseReview` and
  `PhaseReview-Fable` under `..\SY-Phase11-Work\Task16`.
  - They found two gaps in the tests, closed by new unit tests: a settings
    file that is seen and then lost, and the settings the session passes on
    to its services. The eight breaks tried on these two now fail a test.
    5,210 unit tests passed.
  - Three rules are held only by the in-game suite, and no real Phase 10 save
    was loaded. Both are on the [roadmap](2026-12-09-roadmap.md#open-points-that-belong-to-a-phase)
    for phase 11a.
  - Left as it is, by source reading: when the engine failed to start, a
    Measure click can say "No reply. Check your connection." and a report
    "Retry once connected". The cause is in the server log.
- **What ran on which core.** Dedicated runs 1 to 5, 7 and 8 used `63e4d7d`,
  run 6 and the offline check `979c636`. Between them only the notices for
  grids out of range changed. The mods, tools and plugins are unchanged since
  `979c636`, so `RN-suite` is the final suite.
- **Phase closed** by Hendrik on 22 December 2026, with the
  [two-player checks](2026-12-21-phase-11-task-16-acceptance.md#two-player-checks)
  kept as a separate open list.

Hendrik moved Task 15, the [optional prefab processing preview](2026-12-09-roadmap.md#optional-prefab-processing-preview),
to the post-release backlog.

Hendrik accepted the [parked rover limitation](2026-12-09-roadmap.md#parked-rover-selection-in-ground)
for release and deferred further investigation. Step 4f results landed
in `0c73a5d`.

## Project review fixes

The [plan](2026-12-21-phase-11-project-review-fixes.md) landed in
`8b79a05` to `7ac72e6`. Wrecks no longer use up the NPC block budget. A
cluster ends when its wrecks have no owned block left, by grinding or by
damage. Measure warns when a child's definition has a frame of its own.
Ground names the limits it uses. Datapad titles follow the brace rule.

- **Checked.** 5,093 unit tests passed. `T5-suite` on
  `55bb2cd` ended with `NEXT passed=41 failed=0` (run
  `2026-12-21T21:13:33.4038597Z`) and `DONE passed=47 failed=0` (run
  `2026-12-21T21:17:12.6103287Z`), without a Scrapyard error in the Keen
  log. The mods did not change after it. Evidence is in
  `..\SY-Phase11-Work\ProjectReviewFixes\evidence`. `T2-suite` there ran
  the Task 1 commit by mistake and says nothing about Task 2.
- **Reviewed.** Fresh Opus reviewers read Tasks 1 to 5 and found no
  defect in the code. Fable and Astra then read all of it on Hendrik's
  request and found it ready for the player checks. Their points led to one
  test, better player checks and notes on
  [wrecks without a builder](../Scrapyard-Implementation-Notes.md#creating-grids-design-61).
- **Player checks.** On 22 December 2026 Hendrik confirmed the NPC
  budget, the child's frame advice, the Ground limits and the Loot wheel
  in **SY11 Project Review Local**. For the stripped wreck Hendrik saw
  7 live and 1 ended after loading, one more live than before saving.
  Hendrik saw the director spawn a new grid. `/sy director off` lasts
  until a restart, and `Scrapyard-B.log` shows the director on for the
  first 1,026 ticks after loading, longer than its interval of 900. The
  log does not record the spawn itself. The checks are `Player-checks.md`
  in `..\SY-Phase11-Work\Task16\ProjectReview`. `Local.sha256` lists the
  installed files. The world also has the loot rule set `LootTrial/Overlap`
  for the Loot checks. The Unlisted core stays at build 16.
- **Earlier Measure results.** Those from `a7580c2` stand, except for the
  [pasted hangar](#task-16-offline-measure-checkpoint). These fixes left
  pins and offsets as they were. Only the advice about a child is new, and
  the player checks covered it.

## Suggested definitions from the tool

The [plan](2026-12-22-phase-11-apply-suggested-frame.md) landed in
`5e8db0e` to `99a493d`, on Hendrik's request from the player checks.
Shift + left-click in Measure applies a suggested definition without
chat. See the [notes](../Scrapyard-Implementation-Notes.md#suggested-definitions-from-the-tool).

- **Checked.** 5,153 unit tests passed. `AF2-suite` on `99a493d` ended with
  `NEXT passed=41 failed=0` (run `2026-12-22T00:07:09.0814369Z`) and
  `DONE passed=47 failed=0` (run `2026-12-22T00:10:35.8782196Z`), without a
  Scrapyard error in the Keen log. Evidence is in
  `..\SY-Phase11-Work\ProjectReviewFixes\evidence`.
- **Reviewed.** Two Opus reviewers and Fable read the plan. A fresh Opus
  reviewer read the code and found it ready.
- **Player check.** On 22 December 2026 Hendrik marked the tool as good
  in **SY11 Project Review Local** with the core of `99a493d`. The check
  showed an older fault: a definition could not correct the facing of a
  copy of a spawned hangar, because processing removed its Remote Control.
  The typed `as` had it too. The fence was not affected, its definition
  has a `Yaw`.
- **[Fix](2026-12-22-phase-11-stripped-build-facing.md) in `cd8a9e5`.** See the
  [notes](../Scrapyard-Implementation-Notes.md#the-facing-of-a-copied-piece).
  5,171 unit tests passed. `CF-suite` ran on the same code as `76e9847`,
  before its message was reworded. It ended with `NEXT passed=41 failed=0`
  (run `2026-12-22T00:32:18.1422765Z`) and `DONE passed=47 failed=0` (run
  `2026-12-22T00:35:44.4965235Z`), without a Scrapyard error. Fresh Opus
  reviewers read the plan and the code and found the code ready.
- **Player check.** [Passed](#1-copied-hangar) on 22 December 2026.

## Task 16 offline Measure checkpoint

Both hangar replays passed. The following stock-client observations
on `a7580c2` follow the replays. The XML, screenshots and result notes
are in `..\SY-Phase11-Work\Task16\PrecisionFinal\Local`.

| Check | Result |
| --- | --- |
| Support and overrides | Auto gave Fixed for the wheelbarrow on the truck and Ground on bare terrain. The static hangar gave Ground and refused Fixed. Both manual overrides exported after an unclear pick, with identical X and Z. |
| Rail Bridge and Hopper Wagon | Both directions showed Measure only, the owner and duplicate-slot guidance. The wheel hit identified Small Grid 3660 with Hopper Wagon as reference and matched the body offsets. Hendrik confirmed clipboard preservation. |
| Separate truck in Hangar B | Auto found four grid contacts and zero terrain contacts in 24 samples. It could not rule out terrain beneath the half blocks. Forced Fixed exported. The chat paste and repeat tool paste matched exactly. The first tool paste differed by 1 mm on X. Actual movement is unknown. |
| Tool and selection | Duplicate grant refusal, chat parent selection, one-shot Fixed with Auto retained, preview expiry with Parent retained, clear and replacement of Parent during a preview passed. |
| Pasted hangar | The name suggested the explicit definition and warned about the saved frame. Applying `/sy measure parent as "ScrapyardExample/(NPC-SY) Hangar #01"` changed only Z from 4.251 to 5.501 m. The facing should have turned by 90 degrees too. The saved-frame warning pointed at the fault that `cd8a9e5` fixes. The [repeat](#1-copied-hangar) with that core passed. |
| Virtual helper removal | Applying Water Tower #01 to the two-block test grid preserved both axes and changed only Z from 39.962 to 38.712 m. The saved-frame warning was expected for this different build. Hendrik confirmed the Remote Control stayed intact. |

**Mixed support remains inconclusive on the stock client.** At the
entrance Auto reported zero grid contacts, one terrain contact and a
possible nearby grid in 24 samples. A long narrow grid also failed to
produce both counts. Keep this separate from the automated
`live-selection` result of two grid and three terrain contacts with
Auto refusal in `Suite-20261221-151223`. See `Mixed-support-followup.txt`.
Clipboard retention on the static and unclear refusals and parent
retention on the unclear refusal [passed](#3-display-input-ground-and-loot)
on 22 December 2026.
Try cancelling a pending Measure pick on a dedicated client where
the reply can be observed in flight. Offline picks complete synchronously.

## Tool decisions to preserve

- Use one reusable native `HudPanel` for a compact tool strip and a
  separate details panel at the upper right of the camera viewport.
  Keep Text HUD API out of the dependencies. The parent persists while valid.
  The sand-colored line tracks the existing 1,200-tick Measured lifetime.
- Reload cycles Measure → Loot → Ground. In Measure, left-click
  acts and right-click switches Parent and Measure. With a parent set,
  Shift + right-click cycles Auto, Fixed and Ground. A new parent resets
  placement to Auto. Shift + left-click repeats the pick with the
  definition on show, on the same build only. Without one it is a plain
  click. This [replaces](2026-12-22-phase-11-apply-suggested-frame.md#design)
  the Task 12 rule that Shift never changes a left-click. Ground has [its own controls](2026-12-21-phase-11-handoff-archive.md#step-4c--controls-and-hud).
- Both Measure interfaces require an explicit parent. Never infer the parent
  from support. A client checks equip state before handheld picks
  and clipboard writes. The server independently checks session,
  ownership and access. A parent request can finish silently after unequip.
- Share measurement, previews and clipboard permission with chat.
  Handheld results stay on the panels, including frame and Ground warnings.
  Show handheld failures in the upper-right footer for 300 ticks. Typed commands
  still reply privately. Say `Sent to clipboard`. Only a paste proves delivery.
- In Loot, right-click cycles Inspect → Preview → Overlaps and left-click acts
  on the aim. Inspect copies one `<Block ... />` selector. An empty subtype copies
  the type alone and keeps **Matches every subtype of this type** visible until
  the next Loot action, mode change or exit.
- The wheel selects **Loot rules** for an untracked build. The first notch
  reselects the last paste scan's key, even after that scan is gone. `/sy loot clear`
  or a lost connection forgets it. An explicit choice wins on the same paste. A click
  alone reuses a key only on the same live group. Tracked pieces always use their
  effective rules. Typed previews of pastes need a named set. Only a click after the
  final choice is drawn can scan it.
- Preview shows eligibility and never rolls loot or changes inventories. Overlaps
  filters the same scan. A visible result stays live and is cleared after 3,600
  updates hidden. Edits and lost access invalidate it. See the
  [Task 14 decisions](2026-12-21-phase-11-handoff-archive.md#task-14-decisions-and-commits).

## Open player checks

The closing of Phase 11 leaves these open. The
[two-player checks](2026-12-21-phase-11-task-16-acceptance.md#two-player-checks)
list what a second player is needed for.

- **Task 16 pick timings.** [Passed](#4-pick-timings-and-terminal-reads) on
  the offline host, both series.
  Network time and guests remain with the multiplayer checks.
- **Review fixes.** Measure pastes, the Ground tool’s attribute paste and
  `/sy ground copy` [passed](#3-display-input-ground-and-loot) offline.
  All three tools passed the live demotion in run 6. The check with a
  delayed report is skipped.
- **Task 14 with a second player.** Check independent guest
  delivery, clipboard and HUD privacy, marker replication, access loss
  and reconnect. Try rapid wheel input on a slow server. Fable’s
  simulation found that a second throttled request can wait 180
  client updates for timeout. Test below about 0.67 server sim speed
  before deciding on a change. Throttling stayed unchanged in Step 4.
- **Measure.** See the [offline checkpoint](#task-16-offline-measure-checkpoint)
  for the finished Task 11 checks. Mixed support on a stock client and
  cancelling a pending pick on a dedicated client are open. Leave the
  retired batch checklist closed.
- **Next client session.** Alerts and the view from 200 m
  [passed](#3-display-input-ground-and-loot). Check the alert on an
  observable clipboard failure and measure real rendering cost.
- **Picking and access.** [Cockpit and camera picks](#2-cockpit-and-camera-picks)
  passed offline. Live demotion and promotion passed in run 6, a restart
  without admin rights in run 8.
- **When two players are available.** Check privacy, independent online
  host and guest selections, discovery and respawn. Live EOS and
  multi-user load remain open. See [signals](../Scrapyard-Implementation-Notes.md#phase-11-task-5-live-signals)
  for light HUD and third-person gaps and [diagnostics](../Scrapyard-Implementation-Notes.md#phase-11-task-6-diagnostics-and-logging)
  for issue wording and placement traces.
- **Task 13 with a second player.** Use a separately approved
  player package with a guest whose grids replicate independently.
  Verify C and B, hidden motion, reconnect, private results, timings
  to usable display and a real clipboard paste. Loopback and the
  diagnostic probe cannot establish these results.

## Work folder

On 22 December 2026 the copies of the repository and the build output of
finished tasks were deleted from `..\SY-Phase11-Work`, 17 GB in 455,000
files. Whatever no commit holds is in `CleanedCopies.zip` there, under its old
path. `README.txt` next to it explains the archive. `Task16`,
`ProjectReviewFixes` and all evidence outside the copies were to stay until
the phase is closed. They are still there. Ask Hendrik before deleting any.

`..\SY-Phase11a-Work` holds the clones, patches and logs of Phase 11a. The same
rule applies.

## Before public release

Investigate the authoring tool's shared `myobjectbuilder_welder`
subtype on `PhysicalGunObject` and `HandToolBase`. Check for definition
collisions and accidental recognition or hiding of another mod's tool.
Evaluate a unique SY subtype that preserves the one-handed grip,
movement and first-person visibility without a conflicting vanilla
animation controller override. Cover saved inventory and toolbar
migration, admin visibility and both mod load orders. This is separate
from Step 4. No rename is planned yet.

Whether `Scrapyard.xsd` is hosted on the web, so that content mods need no copy, is decided in
the later pass on publishing and documentation. Hendrik wants nothing done about it
until then.

## Working agreement

Follow [CLAUDE.md](../../CLAUDE.md). It says who implements and who
reviews, and [how reviews work](../../CLAUDE.md#reviews).
Ask Hendrik one decision at a time with a recommendation.
Obtain approval for the reviewed plan and commit it before implementation.
Since 21 December 2026 commits need no separate approval. Commit small,
complete steps on `master` as they pass their tests, code apart from
documents, without attribution lines. Fix review findings in commits of
their own. Report each finished task to Hendrik.
Run the suite with `-FarPlanet` and with `-DamagedTable` at the end of each
phase. Also run `-FarPlanet` before a release and after a change to code that
handles world positions, and `-DamagedTable` after a change to the tracking.
Keep unrelated changes separate. Write commit messages as
[CLAUDE.md](../../CLAUDE.md#git-commits) describes. Push only on request.

Keep pure C# 6 logic in `Engine`, game calls in `Game` and line endings LF.
Verify APIs against installed assemblies. Distinguish source readings,
automated results and player observations. Keep reflection out of mod
scripts. Engine imports are limited to `System`, `VRageMath` and
`Scrapyard.Engine` namespaces. Leave `Reference Addons` and personal
saves alone. Get approval for changes to example content.
At phase closeout, after the review of the whole phase, refresh the
design, notes, roadmap and handoff.

## Evidence and player testing

- **Automated suite.** Use `powershell -File tools/Run-Tests.ps1 -TimeoutSeconds 590`
  only on `SY-Torch-DevServer`. It replaces `SYTest`. Isolate storage
  and logs. Register cases in `GameTestList` and [InGameCases.txt](../../tools/InGameCases.txt).
  Freeze sources during the run. Use the freshly built x64 test DLL.
  Project-level `--no-build` can select a stale assembly.
- **Evidence.** Keep `RESULT: passed`, both `ScrapyardTestResults.txt`
  reports with run IDs and matching timestamped Keen excerpts. Check
  both logs. Expect `NEXT` after the first save and `DONE` after reload.
  The first session is killed. Only later ones are stopped gracefully and
  have their unload checked. Use a private log sink for expected failures and assert by cluster ID. See the [runner notes](../Scrapyard-Implementation-Notes.md#running-the-tests).
- **Player server.** Run `SY-Torch-Player` separately, without `-testplugin`.
  Never run both servers together. Verify the loopback bind before
  removing the temporary password. Confirm `127.0.0.1:27017`, mod load
  and effective admin after each start. Autosaves can lose promotion.
  Give Hendrik the address and password requirement together. Prefer
  no password on loopback. Keep Steam IDs private. After disconnect and
  save completion, stop the server and verify the restored configuration.
- **Workshop.** Follow the [upload procedure](2026-12-13-phase-10-signals.md#workshop-access)
  and [test item registry](../../tools/WorkshopTestItems.json). Verify
  staged files and obtain approval for each exact package and target.
  Check downloaded hashes on both sides. Test items may retain tested builds.

## Code and game constraints

- **Selection.** Hosts call directly online and offline. Guests send a
  camera ray. A definite grid hit suffices for measurement. Block tools
  require the cell. Chat requires an explicit parent. [Tracked pieces](../Scrapyard-Implementation-Notes.md#phase-11-task-8a-static-measurement-references)
  prefer a static measurement reference. Embedded groups in either role
  give `MeasuredOnly` and owner advice. Only `Exportable` can yield XML.
- **Live frames.** A name can suggest `as`. Only an explicit key or
  Shift + left-click applies the definition. Read orientation before virtual removal, measure bounds
  after it and survey the original blocks. A copy that lost its facing block
  takes the [saved facing](../Scrapyard-Implementation-Notes.md#the-facing-of-a-copied-piece). See the [author guide](../Content-XML.md#measure-an-original-build).
  Preserve the selected parent and clipboard on inconclusive support. Static children
  require Ground. Fixed preserves pose. Ground keeps horizontal offset
  and yaw and recomputes pitch and roll.
- **Task 13.** Separate [observed support](../Scrapyard-Implementation-Notes.md#phase-11-task-9a-irregular-support),
  planned placement and physical clearance after settling. Any physical
  floor can supply a hit. Only a continuous intact full-cube layer can
  serve as a barrier. Keep the 100 mm clearance margin in view because
  tread can extend 28.4 mm past the cylinder. [Wheel pivots](../Scrapyard-Implementation-Notes.md#task-10b-wheel-roll-and-placement)
  ignore spin while the full box retains wheel corners. Different saved
  and live rolls can shift ground pins on slopes. Physical slope replay
  remains open. Fixed trials showed up to 507 mm of rebound.
- **Shared systems.** See [session and placement](../Scrapyard-Implementation-Notes.md#creating-grids-design-61),
  [tracking](../Scrapyard-Implementation-Notes.md#grid-ownership-and-tracking-design-51-8),
  [persistence](../Scrapyard-Implementation-Notes.md#persistence-design-54-8),
  [settings storage](../Scrapyard-Implementation-Notes.md#phase-11-task-3-world-storage),
  [commands](../Scrapyard-Implementation-Notes.md#admin-commands-design-9)
  and [signals](2026-12-14-phase-11-task-5-live-signals.md).
  Update generated help and parser tests together. XML changes require
  examples, origins and both regenerated schemas.

### Loot and processing

Keep [prefab processing](2026-12-13-phase-9-loot-and-datapads.md)
separate from [live loot](../Scrapyard-Implementation-Notes.md#loot-design-7).
Preserve player deposits and account for inventory event re-entry.
Datapad replication at the size limit still needs a player check.
