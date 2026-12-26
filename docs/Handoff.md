# Scrapyard handoff

The current state, the next step and the open player checks. The rules are in
[CLAUDE.md](../CLAUDE.md), the test procedures in [Testing.md](Testing.md) and the
open points of each phase in the [roadmap](plans/2026-12-09-roadmap.md#open-points-that-belong-to-a-phase).
Phases 11 and 11a are closed, see their [handoff](plans/2026-12-15-phase-11-handoff.md).

## Start here

**State on 26 December 2026.** Phase 12 is under way. Its parts 1 and 2 are done: all 206 prefabs of
the old mod stand as structures, and 17 themes put them together as places. Hendrik has flown past
both. Run `git status -sb` and `git log -6 --oneline` on `master`, here and in SY-Content.

- **Builds.** The Unlisted test item has core `979c636`, the
  [closing build](Scrapyard-Implementation-Notes.md#phase-11-closing) of
  Phase 11. Later code is not uploaded. Since `979c636` a player
  can notice four changes: the new default of 96 candidates, that trees are
  cleared, that a line by `Offset` goes on without its first piece, and that a
  cluster is built at the best of four sites (`Director.PlansPerJob`). For an author, `Yaw` on a
  structure and the weight of a pool in a pool have changed. `<Pose>`, `Poses`, several numbers in
  `Yaw` and the warning about a large loose grid in the ground are new.

**What comes next, in this order:**

1. **[The questions of part 3](#phase-12-part-3).** Hendrik decides whether touching pieces
   of a line line up in height: each may sink some way deeper to meet its neighbour. The steps between them are measured (`Steps1` and `steps.py` in
   `SY-Phase12-Part3-Work`): 54 % of those in pipelines are over 0.5 m, and 36 % if a piece may sink 1 m deeper.
2. The clean-up of doubled documentation, once Phase 12 closes.

**Still open besides:** the [open player checks](#open-player-checks), most of which
need a second player, and the [welder subtype](#before-public-release)
before a public release.

## Phase 12, part 3

Each question ends in a decision by Hendrik with a recommendation, or in a small fix.

- **The questions** stand in the conversion's
  [design](https://github.com/Nevcairiel/SpaceEngineersScrapyard3Conversion/blob/master/docs/2026-12-23-conversion-design.md)
  (*Part 3: the engine questions*), in what the check found about
  [the themes](https://github.com/Nevcairiel/SpaceEngineersScrapyard3Conversion/blob/master/docs/themes.md) and
  [the pieces](https://github.com/Nevcairiel/SpaceEngineersScrapyard3Conversion/blob/master/docs/pieces.md)
  (*For part 3* in each), and in the [roadmap](plans/2026-12-09-roadmap.md) under *Phase 12*.
- **Hendrik looks later** at a world in the savannah with tipped Flatliners and parked vehicles facing
  both ways. It isn't built yet.

What holds for all work on the content:

- No prefab is edited. The chances follow what the old mod meant, and the XML explains its choices in
  comments, as a complete example for later work.
- **The XML is the source.** Edit `Content` by hand. `tools/convert.py` is kept for
  reference and would overwrite that.
- **Set a `Yaw` before the slots.** Slots, `Pivot` and `Footprint` are read in the piece's frame after
  its `Yaw`. Changing the `Yaw` later moves them against the blocks.

**Checks.** `tools/Check-Content.ps1` takes about 16 minutes for the whole mod. With `-Only` and
ids without the mod's prefix it takes one for a few pieces. The content is loose
wrecks, so a run can show a new one that rolls or tips. Find the cause before accepting it. If
only `accepted.txt` has changed, judge the results of the last run again instead of repeating it.

- The last results are in the work folder `SY-Phase12-Part3-Work`: `Best1` of the content check and
  `Suite4` of the suite, with `Suite4-FarPlanet`. Compare the next run with them.
- `tools/compare_measures.py` and `tools/compare_themes.py` hold a run against the scripts' own figures.

**In Hendrik's game folder** is the junction `Mods\Scrapyard` to `Content` in SY-Content. Of the
test saves **SY11 Project Review Local** and **SY12 Themes** are left. The second is the first tour, with
the vehicles as they were before it.

## Open player checks

What has passed is in the [Phase 11 handoff](plans/2026-12-15-phase-11-handoff.md#task-16-results).

**With one player:**

- **Measure.** Mixed support on a stock client is
  [inconclusive so far](plans/2026-12-15-phase-11-handoff.md#task-16-offline-measure-checkpoint).
  Cancelling a pending pick needs a dedicated client where the reply can be seen in flight.
- **Next client session.** Check the alert on an observable clipboard failure and measure
  the real rendering cost.
- **Signals and diagnostics.** See [signals](Scrapyard-Implementation-Notes.md#phase-11-task-5-live-signals)
  for light HUD and third-person gaps and [diagnostics](Scrapyard-Implementation-Notes.md#phase-11-task-6-diagnostics-and-logging)
  for issue wording and placement traces.
- **Datapads.** Replication at the size limit.

**With a second player:** the [two-player checks](plans/2026-12-21-phase-11-task-16-acceptance.md#two-player-checks)
are the main list. Besides them:

- **Loot (Task 14).** Check independent guest delivery, clipboard and HUD privacy, marker
  replication, access loss and reconnect. Try rapid wheel input on a slow server. Fable's
  simulation found that a second throttled request can wait 180 client updates for timeout.
  Test below about 0.67 server sim speed before deciding on a change.
- **Ground (Task 13).** Use a separately approved player package with a guest whose grids
  replicate independently. Verify C and B, hidden motion, reconnect, private results, timings
  to usable display and a real clipboard paste. Loopback and the diagnostic probe cannot
  establish these results.
- **Picks.** Network time and guests, which the offline timings leave out.
- **Hosting.** Privacy, independent online host and guest selections, discovery and respawn.
  Live EOS and multi-user load.

## Work folders

The folders in `Work` hold evidence, patches and logs that no commit has. **Ask Hendrik before
deleting any.** The copies of the repository in them were removed. What no commit holds of
them is in the `CleanedCopies` archives there, and each `README.txt` explains it.

The evidence can go with the clean-up of the documents after Phase 12. Two things in it are still
needed: `Task7\site-search.patch` in `SY-Phase11a-Work`, and `Publisher` in `SY-Phase10-Work`,
the tool for uploads to the Workshop.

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
