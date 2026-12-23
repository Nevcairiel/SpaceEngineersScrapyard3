# Clear trees at a site

**23 December 2026 · Closed by Hendrik.** They approved the plan after two reviews by Opus
and two by Fable. Based on `f4adccf`. The results are in the
[notes](../Scrapyard-Implementation-Notes.md#trees-cleared-at-a-site), what came out
differently at the [end](#built-differently).

**Goal.** No loose piece is thrown or damaged by a tree at its place.

**Done when**

- a truck set over a tree keeps every block and stays where it was put, whether
  the ground is loaded before it or by it,
- trees beside the pieces still stand,
- the unit tests, the full suite and a run with `-FarPlanet` pass,
- the notes say how many buildings keep a tree.

**Not in this plan.** Boulders, bushes, wild crops, trees under buildings whose ground is not
loaded, clearing on the client, a Workshop upload.

## What Hendrik decided

On 23 December 2026:

- **Clear only where the ground is loaded.** Buildings are cleared too, but the
  mod does nothing to load their ground.
- **Leave the nearby player.** Someone who already has the ground on their client
  keeps seeing the cleared tree until a rejoin. Nothing blocks there. It mostly
  concerns `/sy … here`, as the director spawns 2.5 km from every player.
- **A simple setting turns clearing off.** On by default.

## Approaches

| | For | Against |
| --- | --- | --- |
| **Clear all pieces where the ground is loaded** (chosen) | Small, uses only what was tried | Some buildings keep a tree |
| Also load the ground under every building | No tree in a building | Needs a short-lived dynamic object at each one. Not tried |
| Also clear on the client | A nearby player sees it at once | Its own message, an upload and a player session, for few cases |

**The game's own way is closed to mods.** Its spawner calls
`ClearEnvironmentItemsBlocking` on `MyPlanetEnvironmentSessionComponent`. By
reading, that loads the ground, clears it and tells the clients. The script
whitelist refuses the type, checked with a test build. It refuses `BreakAt` on
the module for breakable trees and `MyPlanetSurfacePlacement` too, and no
other caller was found. Changing voxels, by reading, clears trees only in loaded
ground, does not tell the clients of the trees, and touches the terrain.

## Design

**Facts it rests on**, from the
[spike](../Scrapyard-Implementation-Notes.md#trees-and-boulders-in-a-site-phase-11a):
the server has the trees of a place only in a *sector*. By reading that is a patch
of some 330 to 470 m on an EarthLike of the usual size, loaded within about 100 m
of something dynamic. So a loose piece usually loads the ground of its whole
cluster, and few buildings should keep a tree. A loose piece brings its own sector
1 to 13 updates after it arrives. A tree must be cleared once the sector has its
collision (`HasPhysics`), not when it only has data. Cleared trees stay gone
after a save.

**What is cleared.** Trees that still stand (item type `Tree`, `ModelIndex >= 0`)
whose foot is inside the box of one of a piece's grids, seen from above in the
piece's own frame:

- with 2.5 m around the box, one large block, for the branches,
- from 10 m below the box to 10 m above it. On a slope, or beside a low piece or
  one that stands on another, the foot is lower or higher than the box.

**Bushes and wild crops stay.** No bush model in the game has a collision, so they
throw nothing. By reading, clearing an item without a collision shape makes the game
build the shape of the whole sector again on a worker. A tree cleared meanwhile could
get its collision back, unseen and unbreakable. Wild crops do have a collision, but
are rare: one in the circle of 17 of the spike's 372 clusters, against 144 with a tree.
Whether one harms a loose piece was not tried, nor was clearing one.

The boxes are turned with the piece. `DisableItemsInBox` takes only boxes along
the world's axes, which would clear too much around a long building, and it takes
the bushes. By reading it ends in the same call for each item as the sector's
`EnableItem`, so the mod uses that.

**When.** From the start of a cluster's job until 600 updates after its end, in
every update:

1. Ask the planet for the sectors in the box around the cluster.
2. Skip those without data or collision.
3. In the others, clear the place of every piece in the plan, once for each sector.

So ground that is already loaded is clear before the pieces arrive. A piece that
then fails or never starts has lost its trees all the same. That is rare and
saves keeping count of each piece.

The 600 updates are far more than the 13 a sector took at most, to leave room for
a busy server. Waiting costs one question to the planet in each update.

The timing fits the game's update, by reading: a sector gets its collision before
the mods are updated, and the physics step comes after them.

**Where.**

- `Engine/Spawning/ClearedGround.cs`: the rule for one piece and one place in the
  world, the turn into the piece's frame included. Pure, with unit tests.
- `Game/Spawning/SiteClearing.cs`: the watched clusters and the calls to the
  game, no geometry.
- `SpawnRunner` owns one. It tells it of a job in `Spawn`, updates it after the
  jobs were stepped, before the early return and the callbacks, and empties it in
  `Unload`.

**Not watched** are a cluster without a planet, without pieces or without any grid
box, as some test cases have. When the planet is closed the watch ends without a
line in the log.

**When something throws,** that cluster is no longer watched and one
`Scrapyard: error:` line says so. The other clusters and the jobs go on. `Watch`
catches its own errors too: the job is running by then, and an exception out of
`Spawn` would report it as failed.

**Setting.** `Spawn.ClearTrees`, true or false, true by default. Like the other
`Spawn` settings it is read when the world loads. When it is false the runner
watches no cluster, and nothing else changes. Trees cleared before stay gone.

**Not covered.** A save and reload in the few updates between a piece and its
sector. The piece then meets its tree as today. On a host or in single player a
cleared tree may still show from afar until the player comes near, by reading.
Also by reading, a tree cleared while the game happens to rebuild the sector's shape
for another reason could get its collision back. The sector's flags for that work can
stay set on a host, so waiting for them could mean never clearing there.

## Task 1: The rule

**Files:** `Engine/Spawning/ClearedGround.cs`, `ClearedGroundTests.cs` in the
unit tests.

```csharp
public static class ClearedGround
{
    public const double Margin = 2.5, Height = 10;

    /// <summary>Whether a tree with its foot here in the world is in the piece's way.</summary>
    public static bool Takes(PlannedPiece piece, Vector3D foot);

    /// <summary>The box along the world's axes around all that the piece clears; null when no grid has a box.</summary>
    public static BoundingBoxD? Around(PlannedPiece piece);
}
```

Write the tests first:

- inside, and just inside and outside the margin on each side,
- just inside and outside the 10 m above and below,
- a piece turned by 45° and tilted: a foot near the end of a long box, and one that
  is only in the box along the world's axes,
- a piece of two grids with a gap: in one box, in the other, in the gap,
- a grid without blocks (no box) clears nothing, and a piece with only such grids
  or none has no `Around`,
- `Around` holds every corner for a piece turned by 45° and tilted,
- `Takes` and `Around` 10,000 km from the origin, under the `FarRun` rule: the test
  must fail when a position goes through a `float`.

**Commit:** `feat(spawning): tell which trees are in a piece's way`

## Task 2: Clear while a cluster arrives

**Files:** `Game/Spawning/SiteClearing.cs`, `SpawnRunner.cs`,
then `Engine/Settings/WorldSettings.cs`, `SettingsCatalogue.cs` and their unit
tests.

- `SiteClearing` has `Watch(ClusterPlan plan, SpawnJob job)`, `Update()`, `Clear()`.
- The planet is `MyGamePruningStructure.GetClosestPlanet(plan.Centre)`. A cluster
  without one is not watched.
- Sectors come from `planet.Hierarchy.QueryAABB`, as in the game's own code. It
  asks only the planet's children, not every block of the cluster.
- Go over the trees with `IterateItems` of each logical sector `k` in
  `DataView.LogicalSectors`. The foot is at the logical sector's
  `WorldPos + Position`. The sector's own index of item `i` is
  `SectorOffsets[k] + i`. With that index ask
  `sector.GetEnvironmentalItemDefinitionId` for the type and call
  `sector.EnableItem(index, false)`. The logical sector has a method of the same
  name that takes `i`. No upper bound is needed: by reading, a sector with
  collision has exactly one logical sector, with all its items, and the type of an
  index past the end is null.
- The whitelist refuses the shorter ways: `DataView.Items.Count`, and the type
  through the item's definition.
- Done is kept per sector id, for as long as the cluster is watched.
- `SpawnRunnerTests` runs without the game. So everything that names a game type,
  fields included, is in a nested class. `Watch` looks for a box before it touches
  that class, and `Update` returns when nothing is watched.
- One `Scrapyard: ` line to the runner's log for each sector in which something was
  cleared: the cluster, how many and for which structures. The session's log
  drops it by itself unless debug is on.

These calls were built against the whitelist while planning, without a warning.

**Commit:** `feat(spawning): clear trees where pieces arrive`

Then the setting:

- The setting is a `ClearTrees` field in `WorldSettings` and a Boolean entry in
  the catalogue's `Spawn` group, with the timing `WorldLoad`. Its text, shown in
  chat and in the file: "Clear trees where pieces spawn, if the ground is
  loaded." The runner takes it from the settings it is given and clears without
  them, as with its other limits. So the cases that build a runner without settings
  clear trees too. Run the full suite once after this task.
- Three assertions must change with it. `WorldSettingsTests.cs:66` counts 32
  settings, now 33. Lines 76 to 78 there want every Boolean to be `Immediate`,
  and `ClearTrees` is the exception. `ChatSettingsTests.cs:85` counts 25 for the
  next world load, now 26.
- The existing tests over the whole catalogue cover the new entry. Add only that the
  default is true, and `yes` to the invalid values.

**Commit:** `feat(settings): let admins turn off tree clearing`

## Task 3: Measure the margin

Before the case, as its distances follow from the margin. Throw-away code in
`..\SY-ClearTrees-Work`, on the core of Task 2.

Ten trucks, each with a tree 2.5 to 4 m beside its box. All must keep every block
and move less than 0.5 m. If not, raise the margin to 5 m, which the spike used
without a loss, change the distances in Task 4 to fit, and tell Hendrik.

## Task 4: The in-game case

**Files:** new case `trees-cleared`, `GameTestList.cs`, `tools/InGameCases.txt`.

It uses a wooded place of its own, found once by hand and kept as a direction. A
dumpster set there loads the ground and the case notes the trees. Each step has
trees of its own, three for step 1, whose surroundings do not overlap. The case
fails if there are too few.

Steps 1 to 4 use the session's own runner, `ScrapyardSession.Spawns`, as
`loose-pieces-rest` does. The case removes the grids of a step after it and waits
until their clusters have ended. The dumpster that noted the trees goes before step 1.
Before step 2 another is set away from every noted tree. It stays to the end and
keeps the ground loaded.

| Step | Setup | Expected |
| --- | --- | --- |
| 1 | Three times, one after another: the case's own grids removed, sector seen gone, a truck over a tree. One is turned 45°, with its tree near an end of the box and outside the box as it would lie unturned or turned the other way | The sector comes after the truck, else the case fails. No block lost, moved less than 0.5 m in 300 updates, tree gone |
| 2 | Another truck over another tree | The sector has its collision at the call of `Spawn` and at the arrival, else the case fails. The truck and the tree as in step 1 |
| 3 | A building over a tree | The sector as in step 2. Tree gone from the building |
| 4 | After each step | Every other noted tree still stands, at least one of them 5 to 20 m from a piece's box. For the turned truck one stands outside its box and margin but inside the box along the world's axes around it |
| 5 | A building over a tree, on the case's own runner with `ClearTrees` false | The tree still stands after 700 updates in which the sector had data and collision |

- **Gone** means the item is off, and a ray through the place of the trunk hits
  no sector. The ray must have hit one before, where the sector was loaded.
- **Distances are written out in the case,** not taken from `ClearedGround`.
  Otherwise a wrong margin would move both sides.
- The case logs, for each truck, the updates at which its job ended and the sector
  got its data and its collision. Its result line says how many had data first and
  how many jobs ended before the collision.
- It stands after `held-parent` in the list. It takes some 3,000 updates, about a minute.
  The first session took 216 s in the last full run, with 590 s allowed.
- The case updates its own runner in step 5 and unloads it.

Then break it once each, in a clone, and see the named step fail:

| Break | Fails |
| --- | --- |
| No clearing at all | 1, 2, 3 |
| Clearing as soon as the sector has data. Counts only if a truck's sector had data first, as four of five did in the spike | 1, by the ray |
| 0 instead of 600 updates after the job. Counts only if a sector came after its job's end | 1 |
| The piece's turn left out, then applied the wrong way | 1, the turned truck |
| The box along the world's axes instead of the turned one | 4 |
| A margin of 30 m | 4 |
| Only buildings cleared | 1, 2 |
| Only loose pieces cleared | 3 |
| The setting ignored | 5 |

**Commit:** `test(spawning): spawn pieces over trees`

## Task 5: Measure

Throw-away code again, with the ground-loading plugin of the spike. Findings
go to the notes.

- **Buildings that keep a tree.** Spawn the 13 clusters of the spike that had a
  tree in a box, and the 3 on wooded sites. Their places come from running
  `Task5\run3\TreesSpike.cs` again, as its log has only the seeds.
  1. Load the ground with the plugin and count. Release it and wait until the
     sectors are gone (170 to 178 updates in the spike).
  2. Spawn the cluster without the plugin.
  3. Load the ground again only when the cluster is no longer watched, more than
     600 updates after its job. Earlier, the mod would clear what is counted.

  Count the trees left for buildings and for loose pieces, in two ways: inside a
  grid's box without a margin, which is a tree visibly through a building, and by
  the rule of `ClearedGround`. No loose piece may keep one by either. The count for
  buildings goes to Hendrik either way.
- **Cost.** The time of `Update()` for one cluster, waiting and clearing, and with
  three clusters at once. Over 0.2 ms in any update is looked into.

## Task 6: Documents and close

- Design: the entry on clearing trees leaves *Left to the builder* (section 12).
  It names bushes too, so say that they stay on purpose. Sections 6 and 7 say what
  is cleared and when.
- Notes: how it works, the measurements, and that the game's own clearing is
  closed to mods. All 24 tree models of the game have a collision. Trees that a
  planet mod gives another type than `Tree` are not cleared.
- Design section 9: `Spawn.ClearTrees`, and 33 world settings instead of 32.
  Section 5.2 names trees among the checks not built and gets a pointer.
- The notes on settings count 32 keys, 25 for the next world load. Now 33 and 26.
  They say "All 32 world settings" in another place too.
- Content guide: trees up to 2.5 m beside a piece are cleared, in buildings only
  where the ground is loaded.
- Roadmap and handoff.

**Runs.** Unit tests, the full suite, and `-FarPlanet`, as the code handles world
positions. `-DamagedTable` is not needed, the tracking does not change.

**Review.** A fresh Opus reviewer reads the code after Task 4 and the results
after Task 5.

**No player session.** Hendrik saw cleared sites on 22 December 2026, with the
same clearing done by a plugin. The core with this goes out with the next upload.

## Calls made in this plan

Hendrik can change any of them:

- 2.5 m around the pieces,
- only trees are cleared. Bushes and wild crops stay, also inside buildings,
- the setting is called `Spawn.ClearTrees` and takes effect after a restart,
- clearing for buildings whose ground is not loaded is not built here, whatever Task 5
  counts.

## Built differently

- **Task 3** set 40 trucks instead of ten. The margin stayed at 2.5 m.
- **Task 4, step 1** has two turned trucks. One would lose its tree with the turn left
  out, the other with the turn applied the wrong way. No spot was found that shows both.
- **Task 4, step 3** is a cluster of two buildings on two sectors. With a wrong key for
  "once for each sector" only the first sector was cleared, and one building did not
  show that.
- **Task 4, all steps** look at a tree before a truck can have felled it, as a felled
  tree is switched off like a cleared one. A truck must also still be one grid.
- **Task 5** spawned 29 clusters instead of 16: all that had a tree in a box or within
  the margin.
- **Four more breaks**: only the first sector cleared, loaded ground cleared only after
  the job (step 2 does not fail then) or 5 ticks after that, and an error in one
  cluster's clearing.
- **The break "clearing as soon as the sector has data"** counted only once, on an
  earlier state of the case. On the final one no truck's sector had its data first in
  11 runs of it.
