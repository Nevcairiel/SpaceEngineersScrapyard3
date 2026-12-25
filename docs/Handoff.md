# Scrapyard handoff

The current state, the next step and the open player checks. The rules are in
[CLAUDE.md](../CLAUDE.md), the test procedures in [Testing.md](Testing.md) and the
open points of each phase in the [roadmap](plans/2026-12-09-roadmap.md#open-points-that-belong-to-a-phase).
Phases 11 and 11a are closed, see their [handoff](plans/2026-12-15-phase-11-handoff.md).

## Start here

**State on 25 December 2026.** Phase 12 is under way. Its part 1 is done and
[part 2](#phase-12-part-2) comes next. Run `git status -sb` and `git log -6 --oneline` on
`master`, here and in SY-Content.

- **Done.** Part 1 of Phase 12, the conversion: all 206 prefabs of the old mod stand as
  structures, and Hendrik has flown past them. After it, a `Yaw` on a structure was changed to
  turn the piece from the facing it has without it
  ([plan](plans/2026-12-24-structure-yaw.md), [result](Scrapyard-Implementation-Notes.md#a-structures-yaw-24-december-2026)).
- **Done since:** a pool entry that names a pool and has no `Weight` weighs what that pool's
  entries weigh together, no longer 1
  ([plan](plans/2026-12-24-pool-weight.md), [result](Scrapyard-Implementation-Notes.md#the-weight-of-a-pool-in-a-pool-24-december-2026)).
  No odds changed.
- **No server is running,** and nothing of this work is left half done.
- **Builds.** The Unlisted test item has core `979c636`, the
  [closing build](Scrapyard-Implementation-Notes.md#phase-11-closing) of
  Phase 11. Later code is not uploaded. Since `979c636` a player
  can notice two changes: the new default of 96 candidates, and that trees are
  cleared. For an author, `Yaw` on a structure and the weight of a pool in a pool have changed.

**What comes next, in this order:**

1. **Part 2, the themes,** by its approved
   [plan](https://github.com/Nevcairiel/SpaceEngineersScrapyard3Conversion/blob/master/docs/plans/2026-12-25-part-2-themes.md).
   Its task 1 comes first: measure lines in the content check and try how track joins.
2. Part 3, the engine questions, after part 2. The conversion's design lists them.

**Still open besides:** the [open player checks](#open-player-checks), most of which
need a second player, and the [welder subtype](#before-public-release)
before a public release.

## Phase 12, part 2

The plan has the tasks and everything decided for them. What follows holds for all of them.

- **Read first,** in the conversion's repository: the
  [design](https://github.com/Nevcairiel/SpaceEngineersScrapyard3Conversion/blob/master/docs/2026-12-23-conversion-design.md)
  (*Part 2: the themes*, *How it is checked*), then
  [what the check found](https://github.com/Nevcairiel/SpaceEngineersScrapyard3Conversion/blob/master/docs/pieces.md)
  (*For part 2*).
- **What Hendrik wants of the themes.** A balance between a faithful conversion and the new ways to
  compose a site, with little for them to adjust by hand. The chances follow what the old mod
  meant, not what it did. No prefab is edited. The XML explains its choices in comments, as
  a complete example for later work.
- **It touches both repositories.** The themes go into SY-Content. The content check here gets
  the two steps for themes that the design lists under *How it is checked*, as numbers 3 and 4.
  `tools/Check-Content.ps1` has only those for structures so far.
- **The first task** tries in the game how pieces of track join on steps. The engine stays as it is
  there: Hendrik chose steps and gaps over an extension of lines.
- **The XML is the source now.** Edit `Content` by hand. `tools/convert.py` is kept for
  reference and would overwrite that.
- **A pool in a pool** weighs what is in it, unless it has a `Weight`. Pools that are to be equally
  common need `Weight="1"` each.
- **Set a `Yaw` before the slots.** Slots, `Pivot` and `Footprint` are read in the piece's frame after
  its `Yaw`. Changing the `Yaw` later moves them against the blocks.
- **Rail Bridge 1A and 1B** need a `Pivot`, and the 24 lines "no themes yet" come out of
  `tools/accepted.txt`.
- **At its end** Hendrik makes a tour of every theme.
- **For part 3,** collect figures on the way: steps between pieces of track, jobs without a site and
  power lines that lose their pylons. Hendrik decides with them whether the engine changes. Bring
  a clearly bad result to them at once.

**Checks.** `tools/Check-Content.ps1` takes about 9 minutes for the whole mod. With `-Only` and
ids without the mod's prefix it takes one for a few pieces. The content is loose
wrecks, so a run can show a new one that rolls or tips. Find the cause before accepting it. If
only `accepted.txt` has changed, judge the results of the last run again instead of repeating it.

- The last results are in `check/2026-12-24-pool-weight` of SY-Content, which git ignores: the
  content check and the suite, both passed. Compare the first run of part 2 with them.
- `tools/compare_measures.py` compares the script's measures with those of the engine.

**In Hendrik's game folder** is the junction `Mods\Scrapyard` to `Content` in SY-Content. Of the
test saves only **SY11 Project Review Local** is left.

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
