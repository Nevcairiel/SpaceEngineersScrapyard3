# Scrapyard handoff

The current state, the next step and the open player checks. The rules are in
[CLAUDE.md](../CLAUDE.md), the test procedures in [Testing.md](Testing.md) and the
open points of each phase in the [roadmap](plans/2026-12-09-roadmap.md#open-points-that-belong-to-a-phase).
Of Phases 11 and 11a there is a closed [handoff](plans/2026-12-15-phase-11-handoff.md).

## Start here

**State on 26 December 2026.** Phase 12 is closed: the old mod is converted, and the engine questions it
raised are [answered](notes/testing.md#how-long-it-takes). Run `git status -sb` and
`git log -6 --oneline` on `master`, here and in SY-Content.

- **Builds.** The Unlisted test item has core `979c636`, the
  [closing build](notes/authoring.md#left-on-purpose) of
  Phase 11. Later code is not uploaded. Since `979c636` a player
  can notice four changes: the new default of 96 candidates, that trees are
  cleared, that a line by `Offset` goes on without its first piece, and that a
  cluster is built at the best of four sites (`Director.PlansPerJob`). For an author, `Yaw` on a
  structure and the weight of a pool in a pool have changed. `<Pose>`, `Poses`, several numbers in
  `Yaw` and the warning about a large loose grid in the ground are new.

**What comes next, in this order:**

1. **[The clean-up of the documentation](plans/2026-12-26-docs-clean-up.md).** The plan is approved. Its
   scripts and lists are in the work folder `SY-Docs-Work`.
2. Phase 13, the [wiki](plans/2026-12-09-roadmap.md#phases).

**Still open besides:** the [open player checks](#open-player-checks), most of which
need a second player, and the [welder subtype](#before-public-release)
before a public release.

## Converted content

- **Hendrik looks later** at a world in the savannah with tipped Flatliners and parked vehicles facing
  both ways. It isn't built yet.
- **Compare the next run** with the last results in the work folder `SY-Phase12-Part3-Work`: `Best1` of
  the content check, and `Closing1` of the suite with `Closing1-FarPlanet` and `Closing1-DamagedTable`.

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
- **Signals and diagnostics.** See [signals](notes/signals.md#changing-the-settings-while-the-world-runs)
  for light HUD and third-person gaps and [diagnostics](notes/commands.md#reports)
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

## Open points from the notes

- **The schema in an editor.** `Scrapyard.xsd` was checked with two validators, never in the window of an XML editor. Look
  whether suggestions, descriptions and examples show, with the file beside the content and with the hint in the first
  element.
- **A message that is wrong.** The loader says that only the last piece of a text split by a CDATA section would be
  read. The serializer joins both and loses nothing. Only a comment drops what is before it. Harmless today: it
  refuses a datapad that would have worked.
- **A datapad at the size limit,** 900 bytes, in a container that a client sees on a dedicated server while other things
  change in it too. It has to arrive, and the later changes as well. Only the arithmetic says that it fits.
- **Pins of the example mod.** The truck and the wheelbarrow in the hangar stand 0.5 m over its floor and drop when they
  come. The wheelbarrow on the Farm's truck falls over. Hendrik decides whether they should stand lower.
- **Planning time** was not measured again since a job compares up to four sites. It takes 1031 terrain samples instead
  of 667 on average. A tick is still held to 500, so nothing points at a problem. Look at it in the next run that
  times planning.
- **Signals on the HUD, with one player:** the light HUD, first against third person, the name near the crosshair and the
  change from dot to arrow at the edges, each with the real markers.
- **Signals with a second player,** on a dedicated server and in a world hosted by a player. One visits a cluster with a
  marker, the other stays away. The marker must be gone for the other one by the next pulse. After a respawn without a
  reconnect new markers must come.
- **Signals under load:** a client over EOS, many players, real latency, and the largest message (4096 bytes) between two
  machines. None was tried.
- **A placement against its trace.** Turn debug on, let the director place a cluster, and compare what stands there with the
  lines of the world log.
- **A clipboard that fails.** The alert and the repeat were never seen by a player. It needs a changed build.
- **Several admins at once.** That a command, its answer, a report and the notice on joining reach nobody else was
  checked in unit tests and with one player.
- **Ground pins on a slope,** with wheels turned differently in the saved and the measured build, were never replayed with
  physics. The shift is known from the planner and the unit tests.
- **In-game scripts and picks.** Measure a build with a programmable block that a removal rule names, with in-game scripts
  switched on. See whether the `Save()` of its script does harm and what it costs.
- **The tool on a client:** the alert at a second resolution than 3440 × 1440, a grid paste with an empty clipboard and
  with a gamepad, and the fullest panel of Ground, which was only measured on a made-up canvas.
- **The real cost of drawing** the panels, outlines, marks and signals on a client (GPU time).
- **Two looks in the next session with a player:** an answer to `/sy` that was cut to fit, and the distance at a signal's marker
  against `/sy clusters` far from the origin.
- **The test world has trash removal on,** against the engine's own advice, and the suite ignores the warning. Hendrik
  decides whether to switch it off.

## Work folders

The folders in `Work` hold evidence, patches and logs that no commit has. **Ask Hendrik before
deleting any.** The copies of the repository in them were removed. What no commit holds of
them is in the `CleanedCopies` archives there, and each `README.txt` explains it.

The evidence can go with the clean-up of the documents. Two things in it are still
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
