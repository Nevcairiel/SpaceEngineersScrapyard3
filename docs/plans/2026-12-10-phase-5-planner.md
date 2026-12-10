# Phase 5: Planner Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** From a theme, a planet, a site and a seed the engine makes a full cluster plan: which
structures, and each one's world matrix, standing on the terrain by the ground height rule,
with every slot placement (Scatter, Pinned, Pinned to ground, Line), `Spacing`, `Required` and
the ground checks. The same inputs always give the same plan. It is proven on fake terrain by
unit tests and on a real planet by an in-game test against a recorded, reviewed result.

**Architecture:** Two pure engine steps. `ClusterRoll` rolls the content once (pool picks,
counts, chances, conditions) into a tree and gives the radius bound. `PlanJob` plans that tree
at one site; it is resumable and stops when a budget of terrain samples is used, so a caller
spreads it over ticks. The engine sees the terrain only through the interface `ITerrain` (two
methods); unit tests use flat, sloped, rough and spherical fakes, the game adapter
`PlanetTerrain` wraps `MyPlanet`. Where pieces lie in relation to each other is worked out in
2D, seen from above; every height comes from the terrain under the piece.

**Tech Stack:** C# 6; `VRageMath` (`Vector2D`, `Vector3D`, `MatrixD`, `BoundingBox`);
`System.Random`; xUnit on net48; in the adapter `MyPlanet.GetClosestSurfacePointGlobal`,
`MyPlanet.Generator`, `MyPlanet.HasAtmosphere`.

**Spec:** `docs/Scrapyard-Reimplementation-Design.md` §4.2 (*Ground height*, *Pool*, *Slot*,
*Theme*), §4.3, §5.2 (steps 2 and 4 *Anchor terrain* / *Full plan*), §5.3, §10. Notes:
`docs/Scrapyard-Implementation-Notes.md`, *Terrain sampling*, *Planet physics*, *Background
work*. Roadmap: `docs/plans/2026-12-09-roadmap.md`, row 5.

## Global Constraints

- Mod script code is C# 6 and must pass the MDK whitelist analyzer (no warnings in the build).
- Everything under `Scrapyard/Engine` imports only `System…`, `VRageMath…` and
  `Scrapyard.Engine…` (checked by `EngineIsPureTests`). Game calls live in `Scrapyard/Game`.
- No own wrappers for what .NET or the game provides. Random numbers come from
  `System.Random` directly.
- Files are written with LF line endings and follow `.editorconfig`.
- Terrain is asked on the game thread only (notes, *Background work*).
- The same rolled content, terrain, site and plan seed give the same plan, whatever sample
  budget the steps are given.
- Each task stops for Hendrik's review. Commit only after approval, on `master`, without
  attribution lines.
- Verification for every task: `powershell -File tools\Run-Tests.ps1` ends with
  `RESULT: passed`. Unit tests only: `dotnet test Scrapyard.sln`.

## What is already known

Verified in the decompiled game code (session scratchpad, `phase5-api`) and measured in the
game with a throw-away test case on the test world's planet (removed again).

- **The terrain query.** `MyPlanet.GetClosestSurfacePointGlobal(ref Vector3D)` calls
  `MyPlanetShapeProvider.ProjectToSurface`: the point is projected **along the line to the
  planet's centre** onto the height map (bicubic sample). It is pure and has no cache, a
  function of the height map files alone (safe on any thread, nothing is loaded or
  generated). Input and output are float `Vector3` relative to the planet's centre: on a
  60 km planet a returned point lies on a lattice of 3.9 mm steps (7.8 mm above 65,536 m
  from the centre), so a height read from it carries up to about 7 mm of noise, and two
  points 1e-10 m apart can give heights millimetres apart. On a planet that failed to
  load, the query returns the planet's centre.
- **Cost:** 100,000 samples in 11.0 ms, 0.11 µs each.
- **Precision:** asked from two heights above the same spot, the surface points were 0.002 m
  apart and 0.0007 m off the radial line. The largest height step over 1 cm of ground was
  0.0108 m, so heights are good to about 1 cm.
- **The planet:** generator `EarthLike` (`planet.Generator.Id.SubtypeName`), `HasAtmosphere`
  true, radius average/min/max 60000/59400/67200 m. The centre is `WorldMatrix.Translation` =
  `PositionComp.GetPosition()` = `WorldAABB.Center`. A planet's gravity points exactly at
  its centre; natural gravity is the sum over all planets in range, so "up" away from the
  centre is gravity's up only where no second planet's gravity reaches (true in the
  default star system). `HasAtmosphere` is the planet's saved flag: it has one, not that
  it can be breathed.
- **Whitelist:** `planet.Generator.Id.SubtypeName`, `planet.HasAtmosphere` and
  `System.Diagnostics.Stopwatch` compile in a mod.
- **What the query does not see.** The planet's `SurfaceDetail` is only part of the voxel
  signed-distance function: extra height, added where the height map's own slope at a
  point is over a start angle, nothing at that angle and in full a transition further.
  From `PlanetGeneratorDefinitions.sbc`: start 30° on EarthLike, Alien, Mars, Moon, Europa
  and Titan (transition 5° to 10°, scale 1 to 15 m), 40° on Pertam, and **8° on Triton**
  (transition 100°, scale 7 m: at most 0.03 m at 10°, 0.13 m at 15°, 0.27 m at 20° and
  0.45 m at 25°, times the detail texture's value, which was not read). There the real
  ground is higher than the query says. That slope is the map's at one point; the
  planner's is a fit over a footprint, and a footprint fitted at 20° to 25° holds a point
  over 30° in 7 % of cases on EarthLike (15 m footprint), 19 % on Europa and 92 % on the
  Moon (57 % even at 10° to 20°). So on steep ground, and on the Moon and Triton from
  moderate slopes on, a piece can stand a few decimetres into the real ground. This is
  accepted; task 9 measures it on a slope, and authors keep it small with `MaxSlope`. Dug
  holes, craters and voxel hands are not seen either (design §5.2): voxel edits live in
  the storage above the height map, and the query never asks it. Ore does not change the
  surface.
- **What a grid collides with** is not the height map itself but a mesh made from it: a
  dual-contouring mesher over 8-bit density on a 1 m lattice at the finest level
  (`UseLod1VoxelPhysics` is off), then decimated for physics (EarthLike: plane threshold
  0.02, edge threshold 0.04). The density's zero level is the queried surface, without a
  half-voxel shift. How far the finished mesh lies from it can't be read from the code
  (the mesher is native); task 9 measures it.
- **How others probe the ground** (read in the decompiled game and the reference mods).
  The game's planetary encounters and economy outposts (`MyPlanetSurfacePlacement`) take 3
  samples on a fixed 15 m circle and the prefab box's corners, 7 in all, and refuse a
  corner whose ground lies more than 14.2° above or below the centre as seen from it
  (`Dot > 0.245`); nothing inside the box is sampled and there is no height limit. Up is
  away from the planet's centre, or the 3-point plane's normal with `AlignToSurface`,
  which then skips the slope test. The pivot is put on the centre sample; outposts are
  sunk by a fixed 0.25 m. 8 candidates around the player, the first that passes. MES and
  LiteNPCSpawner sample along 8 or 6 rays every 10 m out to 40, 70 or 100 m by size class,
  not by prefab, and refuse a height more than 2.5 m off the centre's; only the group's
  first prefab is tested, and heights are tuned by hand as a Y per prefab. None of them
  looks at voxel edits, cuts voxels, or sets a dynamic grid directly on the ground (the
  game drops ships from a deploy altitude). This plan's rule is stricter than all of them
  in every respect; what they have and it lacks are site checks for later phases: voxel
  material, water (MES), boulders and trees (the game clears vegetation over twice the
  box's half-diagonal). Two things to watch from it: the game's 0.25 m suggests a base
  resting exactly on the queried surface does not sit well, and nobody rests a dynamic
  grid on the surface; task 9's measurement of the collision mesh speaks to both, and to
  the 0.5 m every static piece is buried (decision 15). And
  since heights are measured along the up at the pivot, level ground reads as dropping
  towards the ends of a long piece: 150 m from the pivot 0.19 m on a 60 km planet, 1.2 m
  on a 9.5 km moon, which counts against `MaxHeightVariation`.
- **Static grids.** `MyCubeGrid.ShouldBeStatic` runs only after a split, copy or convert
  request, not at spawn. The disconnect path asks it only when `StationVoxelSupport` is
  off; `MyCubeGrid.CreateSplit` (behind `IMyCubeGrid.Split` and `SplitByPlane`) asks it for
  every static grid. Its test counts voxel content over 10 % in the block boxes grown by
  0.12 m, which by the density formula reaches some way above the surface. Whether a static piece
  buried by no more than the 0.5 m of decision 15 stays static after a split is a phase 6
  test; it needs no planner rule.
- **From phase 4.** `StructureDef.Piece` (`PieceMeasure`) holds everything in the piece frame:
  pivot at the origin, +y up, -z forward. `Piece.Box` is the footprint box (its bottom is at
  y = 0 unless `Pivot` moves it), `Piece.HasStatic`, and per grid `Large`, `Static`,
  `ToPiece`, `Lowest`, `Blocks`. A grid spawns at `grid.ToPiece * pieceWorld`. A `Pivot`
  outside the footprint box is only a warning.
- **From phase 3.** The validator guarantees: no cycles through pools and structure slots; a
  non-line anchor's pool has no `NothingWeight` anywhere (conditions can still empty it); a
  pinned slot has `Count` 1 at most; a plain pinned slot places fully dynamic pieces only;
  `Yaw` and `FaceParent` are not both set (allowed since task 9). Planet ids are compared ordinally
  (`List<string>.Contains`). `FloatRange.Roll(Random)` and `IntRange.Roll(Random)` exist;
  a `Distance` or `Gap` of 0 is allowed.
- **`Vector3D.CalculatePerpendicularVector(+Y)` is `(-1, 0, 0)`**: on the flat fakes the
  map's forward is world -X and its right is world -Z.

## Decided with Hendrik

1. **The planner stays spread over ticks**, though the query is cheap: `PlanJob` is resumable
   and takes a sample budget per step.
2. **`MaxSlope` is the overall tilt of the ground:** the angle of a plane fitted through all
   terrain samples under the footprint. `MaxHeightVariation` (highest minus lowest sample) is
   checked separately.
3. **A plain pinned piece may overlap its parent and everything that parent may overlap** (up
   the pinned chain: a box on a car in a hangar may overlap the car and the hangar). Against
   all other pieces it may not.
4. **`Spacing` between two pieces is the larger of their two slots' values,** whichever was
   placed first, also between a piece and its parent. The exemptions for pinned pieces
   against the piece that caused them to spawn stay as they are.
5. **A pinned piece is placed where the author said** and against other pieces only must not
   overlap them. Its slot's `Spacing` counts for pieces placed after it, by decision 4; an
   author who wants no room kept around a pinned piece writes `Spacing="0"` on the slot.
6. **A line started by `Offset`** may run as close to its parent as the author put it: none
   of its pieces keeps a `Spacing` from the line's parent, but the pieces after the first may
   not overlap it. The first piece stands where the author put it, like a pinned piece
   (decision 5): against the other pieces it only must not overlap them. For the pieces
   after it the normal `Spacing` holds against everything but the line's parent. An author
   who wants the other pieces to stay away from a fence writes the fence's slot first, with
   a `Spacing`: slots are placed in the order written, and every later piece keeps the
   larger `Spacing` from what stands already (decision 4). (Corrected after the review of
   task 8, which found this decision and gap rule 3 saying different things.)
7. **A required slot that fails blocks its parent, not more.** The piece that owns the slot
   can't stand at that spot, and everything already placed under it there is taken back.
   Whether that goes further up is the parent's own slot's matter: optional, the piece is
   dropped and the cluster goes on; required, its own parent is blocked in turn. Only a
   required slot of the theme or of the anchor rejects the site.
8. **Scatter starts from a random point on the parent's middle line,** not from its pivot:
   the segment through the footprint's centre along its longer side, as long as the longer
   side minus the shorter. Children then spread evenly along a long parent (from the pivot,
   22 % of the pieces around a 60 × 11.6 m bridge landed within 5 m of its middle and 4.5 %
   in the last 5 m before each end); around a square parent nothing changes.
9. **The anchor tries up to 8 headings at a site** (`ScatterTries`), each with the quick
   look first, and takes the first at which it stands. A 40 × 35 m building with
   `MaxHeightVariation` 2 fits a 3° slope only with its short side down the slope. The
   tries are for the anchor's own standing; a required slot of the anchor that fails still
   rejects the site.
10. **A fully dynamic piece lies on the slope:** its up is that of the plane fitted through
    its ground samples, and it is raised along that up until its bottom clears every sample.
    Level above the highest sample, a 17 m vehicle on a 10° slope would hang 3 m up at one
    end and drop. A piece with a static grid stays upright by gravity.
11. **Two plain pinned pieces under the same standing piece are compared as boxes in 3D,**
    in that piece's frame, so pieces may be pinned above each other on different levels.
    Every other pair is compared on the map.
12. **A line's spot is judged by its first piece only.** A hole in a fence where a later
    panel meets something placed earlier is accepted. Which way a line runs in relation to
    its parent is the author's matter (`FaceParent` and `Direction`).
13. **`MaxSlope` applies to every piece, is 25° unless the content says otherwise, and
    `MaxSlope="90"` switches it off.** The built-in value goes from 10 to 25: a generous
    last check, so that nothing is spawned where it is hard to reach, and under the 30°
    from which most planets' surface detail comes in (*What the query does not see* has
    the exceptions). It is no cap: content may set more. 90 means any slope, since a
    fitted slope can't be more; that needs no new value and no special case, only saying
    so in the design. In practice the height difference is what limits a building (on a
    plain slope a `MaxHeightVariation` of 3 binds first for anything longer than 6.4 m),
    and the slope a vehicle. A fully dynamic piece with a high `MaxSlope` is laid on
    whatever slope it finds (decision 10) and may slide; that is the author's risk.

14. **The ground at the pivot counts only when the pivot lies inside the piece's box** (seen
    from above, edges included). A pivot outside it is allowed, with a warning; counting
    its ground would put a vehicle up to that ground's height into the air and count ground
    the piece doesn't stand on against a building's `MaxHeightVariation`.

15. **Ground height, counted from the highest ground.** A piece with a static grid is set
    so that the highest ground under it is buried by its `GroundOffset`, and then goes
    down further, as far as it takes for its bottom to be 0.5 m under the lowest ground,
    so that no edge hangs in the air: bottom = `min(high + GroundOffset, low - 0.5)`. The
    0.5 m (`ContentValidator.StaticBurial`) make up for what the samples don't see of the
    terrain and for the collision mesh not being the queried surface; Hendrik asked for
    them, on now and to become a setting. Task 9's measurement confirms or changes the
    figure. So on flat ground a static piece is 0.5 m in at least; where the ground
    differs by less than the offset allows, all of it lies within the band the offset
    stands for (a foundation: never above its top, never less than 0.5 m above its
    bottom); where it differs by more, the low edge is 0.5 m in and the high side is
    buried by the difference more, which `MaxHeightVariation` limits. The high side is
    never buried by more than the larger of the offset and the difference plus 0.5 m.
    A small grid of a static piece therefore has to start 0.45 m above the piece's bottom
    at least, or the piece fits nowhere; the load-time warning for flat ground says so and
    names how far the structure is sunk.
    Before, the offset was counted from the ground at the pivot, which buried the
    high side by the offset plus the rise from the pivot to it, and made the result depend
    on where the pivot is. A fully dynamic piece is raised over the highest ground along
    its own up, and a `GroundOffset` above 0 lifts it by that much more: bottom =
    `high + max(GroundOffset, 0)`. That is the clearance a vehicle can be given if task 9
    shows it needs one. A static piece still can't be lifted nor a dynamic one sunk.

16. **A fully dynamic piece's footprint is its real outline.** Lying on a slope it leans
    out of the rectangle it covers when level: a 10 × 10 m box by 0.1 m at 15° and 0.3 m
    at 25°, by up to 1.5 m with the pivot far off its middle, and its top by its height ×
    sin(tilt) more (measured in the review of task 3). So once it stands, its `Footprint`
    is the rectangle, with its heading, around the eight corners of its box as it lies,
    seen from above; overlap and spacing are judged with that. On level ground it is the
    level rectangle. `FootprintAt` gives the level rectangle and is exact for a piece with
    a static grid only; for a dynamic one it serves a first look before the ground is
    sampled, and the check is made again with `Standing.Footprint`.

17. **The radius bound counts the lean.** How far a fully dynamic piece can reach from
    its pivot (`PieceStand.ReachOf`) is its level reach plus `sin(MaxSlope)` × (the box's
    height + `MaxHeightVariation` + a `GroundOffset` above 0): with the pivot under the
    piece no corner can be higher above the ground at the pivot than that, and it leans by
    the sine of its tilt per metre of height. With the pivot outside the box the limits
    bound nothing (the ground at the pivot is not held against them, decision 14), so
    there a spot where the footprint reaches further fails: "it lies 2.4 m further from
    its pivot than its limits allow". A piece with a static grid reaches as far as its
    level footprint. At the built-in limits a 4 m high vehicle's reach grows by 3 m.

## Calls made in this plan (to check in review)

Each is my reading or choice where the design leaves room. Say which you want differently.

1. **A blocked spot is a failed spot** (to decision 7). It counts like a spot with bad
   ground, so a scattered parent uses its remaining tries to find a spot where its required
   pieces fit too. Required Scatter slots inside each other multiply their tries (8 × 8);
   content that deep is not expected.
2. **Touching is not overlapping.** Two footprints overlap when they share more than 1 mm of
   depth; a gap may be 1 mm under what is required. With `Spacing` 0 pieces may touch.
3. **The planet's curve is ignored within a cluster,** for the question where pieces lie in
   relation to each other only. Gaps, overlaps and line steps are worked out on a flat map
   laid on the ground at the site, seen from above. That is off by up to 0.07 mm per metre
   at 500 m from the site on a 60 km planet, and 2.8 mm per metre on a 9.5 km moon; ground
   higher or lower than the site adds its height difference over the planet's radius
   (50 m: 0.8 mm per metre on the planet, 5 mm on the moon). Slopes
   are not ignored: every piece stands on the terrain under its own footprint, at its
   height and upright by gravity there. As the design says, gaps ignore height, so a 5 m gap
   is about 5.2 m along the ground of a 15° slope.
4. **Sample grid:** under the footprint rectangle, in each direction the smallest odd number
   of points, 3 at least, that are one step apart at most (corners, centre, points in
   between), plus the pivot. **The step follows the planet's size,** decided with Hendrik
   after the height maps were measured: `5 m · sqrt(radius / 60 km)`, kept within 1 to
   5 m (`GroundSamples.StepFor`, handed on as `ITerrain.SampleStep`; `PlanetTerrain` takes
   the planet's `AverageRadius`). The maps have 2048 pixels a side on every planet, so a
   small planet's relief is finer: between samples 5 m apart, ground within the limits is
   missed by 0.07 m in the worst 1 % of spots on EarthLike, but by 0.32 m on the Moon
   (how far ground under 10° leaves the straight line between two samples; with the rule
   no vanilla body is worse than EarthLike, the Moon at 0.05 m). The miss grows with the square of the step and shrinks with the radius, so
   a step by the radius's square root keeps it the same: 5 m on EarthLike, Mars and Alien,
   4.1 m on Triton, 3.5 m on Pertam, 2.0 m on the 9.5 km moons. A 300 × 30 m bridge takes
   61 × 7 samples on EarthLike and 153 × 17 on the Moon.
5. **The cheap first look at the anchor** (§5.2: corners and centre) is the first step of
   `PlanJob`, with the anchor's heading and the same limits. Phase 8 runs its own cheap
   checks before it starts the job.
6. **Scatter tries:** 8 per piece (`PlanJob.ScatterTries`), each with a new direction, gap
   and heading. A constant for now; it can become a setting in phase 8.
7. **Small grids in the ground** are checked for pieces that have a static grid: such a
   piece fails where a small grid's lowest point is more than 0.05 m (the validator's
   `SmallGridInGround`) below the highest terrain under that grid's own rectangle, also
   outside a narrowed `Footprint`. A fully dynamic piece is raised above every sample under
   its footprint (decision 10) and is not checked; its small grids outside a narrowed `Footprint`
   therefore are not either. The design names the check for small grids "joined to a larger
   structure".
8. **The sample budget is a soft limit.** A step tries at least one spot and stops after
   the first one that reaches the budget, so a step can go over by one piece's samples. A
   spot that took no sample (it failed on a gap, or the piece is plain pinned) counts as
   one against the budget, so that a step's work is bounded. §10's example of 16 to 32 samples per tick was written before the cost was
   measured. **Samples are not what a spot costs:** the review of task 5 measured about
   0.2 ms for a spot in an ordinary yard, nearly all of it the map work (the search along
   the ray and the gaps to the placed pieces, 7.8 µs for one gap then), against about 1 µs
   for its samples at 0.11 µs each. The rectangles have since been made to keep their
   directions, so a gap no longer takes a sine. The documents task measures a spot again
   and proposes the budget from that, in spots or in time; the "about 1000 samples
   (0.1 ms)" first written here was wrong by two to three orders of magnitude. The value
   itself is a phase 8 setting.
9. **Seeds.** `ClusterRoll.Roll` makes `new Random(Seeds.Mix(seed))`, draws `PlanSeed` and `LootSeed`
   (one `Next()` each) before anything else and then rolls the content. Every `PlanJob` of
   that content starts `new Random(PlanSeed)`. So each candidate site plans the same way
   (a failure that comes from the map alone, not from the ground, then repeats at every
   candidate of a job), and the spawn-theme command (theme, position, seed) repeats a
   cluster without knowing what else the job's generator was used for. `LootSeed` is for
   what is rolled after the plan (loot, datapads; §5.2 wants those repeatable too); this
   phase only draws and hands it on. Theme pick and candidate centres (phase 8) must not
   draw from this generator. **What a seed is good for:** the same plan for the same
   content (the same mods in the same load order, which fixes the order of entries in
   extended pools), the same planet (its radius sets the sample grid, so a change to
   `StepFor` means recording the plans again) and the exact same site vector; the plan keeps the site
   as it was given, since planning again from the surface point under it moves every sample
   by about a millimetre. With the seeds drawn first, a slot an add-on appends to a theme
   leaves the pieces before it where they were; any other change of content may change the
   whole cluster.
10. **Order of draws** is fixed and pinned by recorded texts (tasks 4 and 8), since a
    recorded seed must keep its meaning. Roll: `PlanSeed`, `LootSeed`; then per slot: one
    whose conditions fail draws nothing; else one `NextDouble` for `Chance` (always, also at
    chance 1, also the anchor); if that fails nothing more; else `Count.Roll`, then per
    piece its pool pick and straight after it that piece's own slots. A pool pick draws one
    `NextDouble` per pool it passes through, also when only one entry is left, and none for
    a pool with nothing to draw from; the entries count in list order with "nothing" last,
    weights summed as doubles, and a draw that falls past the end through rounding gives the
    last entry. Plan: the anchor's heading per try; Scatter per try start, direction, gap, then
    heading if it is random; a line's first piece by `Offset` its heading if it is random; a line per further
    piece the gap. **The seed is stirred first** (`Seeds.Mix`, the last step of
    MurmurHash3; decided with Hendrik while task 5 was built): what `System.Random` gives
    depends on its seed in a straight line, and through `PlanSeed` the plan generator's
    second draw moved by 0.035 from one seed to the next and its third not at all in
    three digits, so that seeds 1, 2 and 3 put the first scattered piece on nearly the
    same spot. Seeds far apart never showed it; neighbours come from tests and from a
    person typing them into the spawn command.
11. **"Nothing" outside a line** just means one piece less. In a line it is a gap as long as
    the last real piece rolled before it, whether that one could be placed or not.
12. **A line's first piece and the anchor are picked among real entries only,** at every pool
    level; an entry that names a pool with nothing to give is skipped. If nothing is left,
    the slot is not used (a theme: not eligible, `Roll` returns null; the same when the
    anchor slot's own conditions fail). In a normal pick it is the same: an entry naming a
    pool that has no real entry to give is skipped like one whose conditions fail (a pool of
    "nothing" only is no way to add to the share of nothing), and a pool with no entry left
    gives nothing.
13. **The cluster radius** is the distance from the site to the farthest footprint corner of
    any planned piece. The **radius bound** adds up, down the rolled tree, the largest
    distance a child's pivot can have from its parent's pivot plus the child's own reach.
    Both are distances on the map. A piece pinned high on a tilted dynamic parent lies its
    height × sin(tilt) off its map place in the world, which neither counts (call 14);
    phase 8 keeps that in mind where it takes the bound for a distance in the world.
14. **A plain pinned piece's place on the map** is worked out in the frame of the nearest
    piece above it that stands on the terrain, not through world coordinates (which would
    shift it against its parent where the ground is higher than at the site). Its footprint
    is the rectangle around its box's eight corners, turned to its own heading (its forward
    seen from above; its up where forward points straight up or down).
15. **Dropped pieces are reported.** The plan lists what was left out and why (the last
    try's reason), and a rejected job says why, for the debug log (§5.2 *Odds in rough
    terrain*) and the tests. Numbers in reasons are written with the invariant culture.
16. **No new validation rule** in this phase. So that tries are not wasted, a Scatter gap is
    rolled from the part of `Distance` that the `Spacing` towards the parent (decision 4)
    allows: from the larger of `Distance.Min` and that spacing up to `Distance.Max`, still
    with one draw. Where the spacing is over `Distance.Max` the piece can never be placed
    against its parent and is dropped without a try, with that reason; a validator warning
    for it can follow, like one for a scatter slot under a plain pinned piece inside a
    building (never placeable either, by gap rule 5) and one for a required slot written
    after optional ones that can take its room.
17. **No hook for site-stage conditions yet.** §4.3 says the second stage exists from day
    one; no condition of that stage exists, and it is checked per candidate, which is phase
    8. This phase builds `Conditions.Hold(set, planet)` only.
18. **The roadmap's two phase 5 points from phase 4.** (a) "No warning tells an author that a
    static structure may not reach the ground": by the ground height rule a static piece is
    always lowered to 0.5 m under the lowest sample, so there is nothing to warn about; the point is
    closed. (b) "The box describes the prefab as measured, parts may come loose or have
    moved at spawn": the planner can't know that; it plans with the measured box, and the
    point moves to phase 6.
19. **Roadmap row 5 says "site checks".** Here that is the terrain at the site (anchor look
    and full plan). Players, grids, safe zones and ended clusters are checks of the director
    and go to row 8.
20. **`MaxHeightVariation` of a fully dynamic piece** (to decision 10) is measured from its
    own tilted bottom: highest minus lowest sample along the piece's up. The slope itself is
    `MaxSlope`'s matter there; measured along gravity, the height variation would refuse
    the very slopes the tilt is for. Its footprint on the map is its real outline
    (decision 16).
21. **The example's fence gets `FaceParent="true"`** (to decision 12), so that its first
    panel faces the farm and `Direction="90"` runs the fence across the view from the farm
    instead of any way. Whether the panels then stand end to end is looked at in task 9;
    the review suspects that with these prefabs `Direction` 90 puts them side by side. They
    did; task 9 turned the panels with a `Yaw` on their entries (see there).

## Scope

| In this phase | Left to |
|---|---|
| Roll the content once; radius bound | |
| Conditions against a planet (first stage) | Site-stage conditions: none exist yet |
| Anchor look, full plan, all four placements, slot order, `Required`, `Spacing` | |
| Ground height rule, slope, height variation, small grids | |
| Plan result: structures, world matrices, centre, radius | Spawning it: phase 6 |
| `PlanetTerrain` adapter, in-game test | |
| | Theme pick, candidate centres, players, grids, safe zones, ended clusters, re-check before spawn, budget setting: phase 8 |
| | Owner, loot, datapads: phases 6 and 9 |

## File structure

Engine, `mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/Planning/`:

| File | Holds |
|---|---|
| `MapRect.cs` | A turned rectangle on the map; gap, overlap, extent along a direction |
| `Headings.cs` | Heading ↔ direction, turning a point |
| `ITerrain.cs` | The terrain interface |
| `MapFrame.cs` | The site's tangent frame: map point → world |
| `GroundSamples.cs` | Sample grid under a rectangle; lowest, highest, fitted slope |
| `PieceStand.cs` | Stands one piece on the terrain: height rule, checks, world matrix |
| `PlanetInfo.cs`, `Conditions.cs` | What conditions are asked against; whether a set holds |
| `RolledCluster.cs` | The rolled tree |
| `ClusterRoll.cs`, `PoolPick.cs`, `RadiusBound.cs` | Rolling; picking from pools; the bound |
| `ClusterPlan.cs` | The result types |
| `PlanJob.cs`, `PlanJob.Scatter.cs`, `PlanJob.Pinned.cs`, `PlanJob.Line.cs`, `PlanJob.Spacing.cs` | The resumable planner |

Changed: `Engine/Prefabs/PieceMeasure.cs`, `PieceMeasurer.cs` (`GridMeasure.Box`), and with
it `projects/ScrapyardUnitTests/Content/Complete/Expected.txt`.

Game, `Scrapyard/Game/Planning/PlanetTerrain.cs`.

Unit tests, `projects/ScrapyardUnitTests/Planning/`: one test file per engine file, plus
`FakeTerrain.cs`, `PlanBuilder.cs` (a structure for tests, built in code) and
`PlanContent.cs` (pools, slots and themes around such structures).

Shared by unit tests and the in-game case:
`mods/ScrapyardTests/Data/Scripts/ScrapyardTests/Tests/PlanChecker.cs` (the unit test
project already builds against the test mod's scripts, as `GameTestRunnerTests` shows).

In-game: `mods/ScrapyardTests/.../Cases/ClusterPlansTest.cs`,
`mods/ScrapyardTests/Expected/ClusterPlans.txt`, `tools/Run-Tests.ps1`.

## Definitions

**Map.** A `Vector2D` on the flat map at the site: `X` to the right, `Y` backwards, as x and z
of a piece frame. A **heading** is an angle in radians, clockwise seen from above; heading θ
looks along `(sin θ, -cos θ)`. Heading 0 is the map's forward, 90° its right. `Yaw` and
`Direction` from content are degrees and are added to a heading as they are.

**Map frame.** `Origin` = the terrain surface at the site, `Up` = the terrain's up there,
`Forward` = `Vector3D.CalculatePerpendicularVector(Up)`, `Right` = `Cross(Forward, Up)`.
`ToWorld(p) = Origin + p.X * Right - p.Y * Forward`. Nothing is ever turned back from the
world into the map.

**A sample** is one call of `ITerrain.SurfaceAt`. `PlanJob.Samples` counts every one the job
makes, the one for the map frame's origin included.

**Standing a piece** at map spot `p` with heading θ:

1. `G = terrain.SurfaceAt(frame.ToWorld(p))`, `up = terrain.UpAt(G)`.
2. `forward` = the map direction of θ in world, with its part along `up` taken out,
   normalised. `right = Cross(forward, up)`.
3. Grid samples: for each grid point `(x, z)` of `Piece.Box`'s x/z rectangle,
   `S = terrain.SurfaceAt(G + x * right - z * forward)`, height `h = Dot(S - G, up)`.
4. `low`, `high` = lowest and highest `h` of the grid samples and, where the pivot lies
   inside the box's x/z rectangle (decision 14), the pivot's 0. Slope:
   least-squares plane `h = a·x + b·z + c` through the grid samples only, angle
   `atan(sqrt(a² + b²))`; a side of length 0 gives no tilt in its direction.
5. With a static grid: bottom `min(high + GroundOffset, low - StaticBurial)`,
   `ContentValidator.StaticBurial = 0.5` (decision 15); an offset above 0 never wins.
   Fully dynamic (decisions 10 and 15, call 20): the piece's up is the fitted plane's,
   `n = Normalize(up - a·right + b·forward)`; its forward is `forward` tipped onto that
   plane within the upright plane it lies in, `Normalize(forward - up · Dot(forward, n) /
   Dot(up, n))`, so that seen from above it still looks along its heading. `low` and `high` are taken anew as the lowest and highest
   `Dot(S - G, n)` of the grid samples and, as above, the pivot's 0; bottom
   `high + max(GroundOffset, 0)`.
6. `World = MatrixD.CreateWorld(G + up * (bottom - Piece.Box.Min.Y), forward, up)`, for a
   fully dynamic piece with `n` and its forward.
7. It fails with the first of these reasons: a height is not a number (the ground could
   not be read); `high - low > MaxHeightVariation`; the slope is
   over `MaxSlope`; a small grid is in the ground (call 7): for each small grid with blocks
   of a piece with a static grid, grid samples under `GridMeasure.Box`'s x/z rectangle (the
   pivot's 0 is not part of them), and `bottom - Piece.Box.Min.Y + grid.Lowest < highest of
   those - (SmallGridInGround + 0.0001)` fails; a fully dynamic piece whose footprint
   reaches further from the spot than `ReachOf` + 0.001 (decision 17).

The quick look takes the four corners and the centre of the box instead of the grid, and
does not look at small grids: 6 samples with `G`.

**Footprint** of a standing piece (for a fully dynamic one see decision 16: the rectangle
with heading θ around its box's corners as it lies, each taken as `Dot` with step 2's
`right` and `-Dot` with the level forward): the `MapRect` with centre `p + Turn(boxCentreXZ, θ)`, the
box's half sizes in x and z, heading θ.

**What must lie between a piece being placed, N, and a placed piece E.** Every piece carries
its slot's `Spacing`, the anchor too. The first line that fits decides:

1. E is in N's **exempt set**: not checked. The exempt set of a plain pinned piece is its
   parent and the parent's exempt set; of a pinned-to-ground piece and of a line's first
   piece by `Offset` it is the parent; of every other piece it is empty.
2. N and E are pieces of the same line: no overlap. Standing level they can't overlap, by
   the way a line's places are counted; a piece without a static grid lies on its own
   ground and can lean into its neighbour, and is then left out like one that finds no
   ground (decided with Hendrik after the review of task 8, which measured loose
   neighbours up to 1.1 m in each other on furrowed ground).
3. N is a plain pinned piece, a pinned-to-ground piece or a line's first piece by `Offset`:
   no overlap. Where N and E are both plain pinned and have the same nearest ancestor that
   stands on the terrain, that is asked of their boxes in 3D, each turned and moved by its
   `local` in that ancestor's frame (task 7), with the same 1 mm (decision 11); else of
   their footprints.
4. N is a later piece of a line started by `Offset` and E is that line's parent: no overlap.
5. Else: no overlap, and a gap of at least the larger of N's and E's `Spacing`.

## Review Focus

Inputs the design implies but states no test for; each has its test in the task named.

1. **A footprint much longer than wide, turned** (a bridge at 37°): gaps and overlaps must
   follow the turned rectangle, not a box around it. Task 1.
2. **A piece whose `Pivot` moved the pivot off the box centre:** samples, footprint and line
   steps follow the box, the spot follows the pivot. Tasks 3, 5 and 8.
3. **A planet instead of a plane:** up differs per piece, and a long piece sees the ground
   curve away. Plans on the sphere fake must keep every invariant. Tasks 3 and 5.
4. **A pool that can give nothing where a piece is a must** (nested pool with only
   conditions that fail, as a line's first piece or an anchor). Task 4.
5. **A step budget of 1** must give the very same plan as one unlimited step, also where
   pieces fail and are taken back. Tasks 5 to 8.

---

### Task 1: Rectangles on the map

**Files:**
- Create: `Engine/Planning/MapRect.cs`, `Engine/Planning/Headings.cs`
- Test: `projects/ScrapyardUnitTests/Planning/MapRectTests.cs`, `HeadingsTests.cs`

**Interfaces — produces:**

```csharp
public static class Headings
{
    public static Vector2D Direction(double heading);          // (sin, -cos)
    public static double Of(Vector2D direction);               // inverse, 0 ≤ result < 2π
    public static Vector2D Turn(Vector2D pieceXZ, double heading); // piece x/z → map offset
    public static double FromDegrees(float degrees);
}

public struct MapRect
{
    public Vector2D Centre; public Vector2D Half; public double Heading;
    public MapRect(Vector2D centre, Vector2D half, double heading);
    public Vector2D Corner(int index);                         // 0..3
    public static double Gap(MapRect a, MapRect b);            // 0 when they touch or overlap
    public static bool Overlap(MapRect a, MapRect b);          // more than Tolerance deep
    public const double Tolerance = 0.001;
    public static bool KeepsGap(MapRect a, MapRect b, double gap); // no overlap and the gap, each within Tolerance; every caller uses this
    public double Extent(Vector2D from, Vector2D direction);   // farthest corner from 'from' along a unit direction
    public double Reach(Vector2D from);                        // farthest corner's distance from 'from'
}
```

All angles are doubles in radians from `Math.PI`; `MathHelper.ToRadians`, `Pi` and `TwoPi`
are float and would put float error into every recorded draw. The same holds for
`2π · NextDouble` in task 5.

- [ ] **Step 1: Failing tests.** `HeadingsTests`: heading 0 → `(0, -1)`; 90° → `(1, 0)`;
  `Of(Direction(h)) == h` for 0°, 90°, 180°, 270°, 359°; `Turn((1, 0), 90°)` = `(0, 1)` (a
  piece's right, turned a quarter clockwise, points back). `MapRectTests`: two 10 × 4
  rectangles side by side 3 m apart → gap 3; the same pair with one turned 90° → the gap by
  hand; a 300 × 30 rectangle at 37° and a 2 × 2 one 5 m off its long side, far from its
  centre → gap 5 (Review Focus 1), where a box around the long one would say 0; corner to
  corner diagonal gap `sqrt(3² + 4²)` = 5; touching → gap 0, `Overlap` false; 0.5 m into each
  other → `Overlap` true; one inside the other → true; `Extent` of a 10 × 4 at heading 0
  from its centre along `(1, 0)` = 5, along `(0.6, 0.8)` = 4.6; `Reach` = `sqrt(29)`.
- [ ] **Step 2:** Run `dotnet test Scrapyard.sln --filter Planning`; they fail to compile.
- [ ] **Step 3: Implement.** `Overlap` by the separating axis test over the four edge
  directions with the tolerance; `Gap` as the smallest distance between any corner of one
  and any edge of the other, 0 when no axis separates them.
- [ ] **Step 4:** Tests pass; `EngineIsPureTests` passes.
- [ ] **Step 5:** Stop for review; commit after approval.

### Task 2: The terrain and what lies under a rectangle

**Files:**
- Create: `Engine/Planning/ITerrain.cs`, `MapFrame.cs`, `GroundSamples.cs`
- Test: `Planning/FakeTerrain.cs`, `MapFrameTests.cs`, `GroundSamplesTests.cs`

**Interfaces — produces:**

```csharp
public interface ITerrain
{
    double SampleStep { get; }            // metres between samples under a piece (call 4)
    Vector3D UpAt(Vector3D point);        // unit vector against gravity
    Vector3D SurfaceAt(Vector3D point);   // the surface straight below or above the point
}

public sealed class MapFrame
{
    public Vector3D Origin, Up, Right, Forward;
    public MapFrame(ITerrain terrain, Vector3D site);          // one sample
    public Vector3D ToWorld(Vector2D map);
    public Vector3D DirectionToWorld(double heading);
}

public struct GroundFit
{
    public double Low, High, Slope; public int Samples;   // Slope in degrees
    public Vector3D Normal;                // the fitted plane's up (decision 10)
    public double TiltedLow, TiltedHigh;   // lowest and highest sample along Normal (call 20)
}

public static class GroundSamples
{
    public const double LargestStep = 5, SmallestStep = 1, ReferenceRadius = 60000;
    public static double StepFor(double radius);          // call 4
    public static int Count(double length, double step);  // smallest odd n ≥ 3 with length / (n - 1) ≤ step
    /// origin, right, forward, up: the piece's axes in the world; min/max: the rectangle in
    /// piece x/z. The grid's samples only; the caller adds the pivot.
    public static GroundFit Under(ITerrain terrain, Vector3D origin, Vector3D right, Vector3D forward,
        Vector3D up, Vector2D min, Vector2D max, bool cornersAndCentreOnly);
}
```

Test fakes, all given in world coordinates and counting their `SurfaceAt` calls; tests get
world points and directions for them from a `MapFrame`:
`FlatTerrain(height)` and `SlopeTerrain(degrees, Vector3D downhill)` (planes, up = +Y);
`SphereTerrain(centre, radius)` (projects along the line to the centre, as the game does);
`BumpTerrain(inner, Vector3D centre, radius, height)` raises a disc on another terrain;
and, written in task 5 where it is first used, `RidgeTerrain(inner, Vector3D centre, clearRadius, height, period)` leaves the ground as it
is within `clearRadius` and beyond it adds a sawtooth of that height and period, so no
footprint out there passes a small `MaxHeightVariation`.

- [ ] **Step 1: Failing tests.** `StepFor`: 60 km → 5, 120 km → 5, 15 km → 2.5, 9.5 km →
  1.99, 500 m → 1. `Count` at step 5: 0 → 3, 10 → 3, 10.01 → 5, 20 → 5, 300 → 61; at step
  2: 300 → 151. The fakes have step 5 unless a test sets another. Flat:
  `Low == High == 0`, slope 0, `Samples` 9 for a 10 × 10 rectangle, 49 at step 2. `SlopeTerrain(10°)`
  under 20 × 10: slope 10.00 ± 0.01, `High - Low` = the rise over the rectangle by hand,
  the same slope for a rectangle whose axes are turned 30° against the fall. A 1 m bump
  under one sample on flat ground: `High` 1, slope well under 10° (the fit, decision 2).
  Rectangle not centred on the origin (min `(-2, -8)`, max `(10, 4)`): a bump just inside
  it is seen, one just outside is not. `cornersAndCentreOnly`: 5 samples. A rectangle 10 m
  long and 0 m wide on the slope: no exception, the tilt along its length only.
  `SphereTerrain(radius 1000)` under a 200 × 20 rectangle on its top: the corners are
  `d = sqrt(100² + 10²)` from the middle and the projection runs to the centre, so `Low` =
  `1000² / sqrt(1000² + d²) - 1000` = -5.012 ± 0.005, `High` 0. `MapFrame`: on the sphere
  `Up` points away from the centre and `Origin` lies on it, for a site given 500 m above
  the surface; `Right`, `Up`, `-Forward` are a right-handed set; `DirectionToWorld(90°)` =
  `Right`.
- [ ] **Step 2:** Run; fail.
- [ ] **Step 3: Implement.** The fit: with `x̄`, `z̄`, `h̄` the means over the samples,
  `a = Σ(x - x̄)(h - h̄) / Σ(x - x̄)²`, `b` likewise in z (the grid and the 5 points are
  symmetric about their middle, so the two don't mix).
- [ ] **Step 4:** Tests pass.
- [ ] **Step 5:** Stop for review; commit after approval.

### Task 3: Standing one piece on the ground

**Files:**
- Modify: `Engine/Content/ValueResolver.cs` (`BuiltInMaxSlope`), the comment on
  `StructureDef.MaxSlope`, and the tests named below (decision 13), `Engine/Prefabs/PieceMeasure.cs`, `Engine/Prefabs/PieceMeasurer.cs`,
  `Engine/Content/ContentValidator.Measure.cs` (`StaticBurial`, and the small grid warning
  counts and names it), `Content/MeasureStepTests.cs`,
  `projects/ScrapyardUnitTests/Content/Complete/Expected.txt`
- Create: `Engine/Planning/PieceStand.cs`
- Test: `Prefabs/PieceMeasurerTests.cs`, `Planning/PieceStandTests.cs`, `Planning/PlanBuilder.cs`

**Interfaces:**
- Consumes: task 2.
- Produces:

```csharp
// GridMeasure, new: the box around the grid's blocks in the piece frame, by block corners;
// null when no block is left.
public BoundingBox? Box;

public struct Standing
{
    public MatrixD World;        // piece frame → world
    public MapRect Footprint;
    public double Low, High;     // with the pivot's 0 (decision 14); along the piece's own up
    public double Slope;         // degrees
    public double Bottom;        // the box bottom's height over the ground at the pivot, measured likewise
    public string Failure;       // null, or e.g. "slope 14.2° over MaxSlope 8°"
    public int Samples;
}

public static class PieceStand
{
    public static Standing At(ITerrain terrain, MapFrame frame, StructureDef structure,
        Vector2D spot, double heading, bool quickLook);
    public static MapRect FootprintAt(StructureDef structure, Vector2D spot, double heading);
    public static double ReachOf(StructureDef structure);   // decision 17; built with task 4
}
```

`PlanBuilder` (tests) makes a `StructureDef` with a hand-set `PieceMeasure`: `Box(w, h, l)`,
`.Static()`, `.GroundOffset(v)`, `.Limits(maxSlope, maxVariation)`, `.SmallGrid(box, lowest)`,
`.PivotAt(x, z)`.

- [ ] **Step 1: Failing tests for `GridMeasure.Box`** in `PieceMeasurerTests`: for the
  existing tilted-subgrid prefab the grid's `Box` is the hand-computed box of its blocks'
  corners in the piece frame, and `Box.Value.Min.Y == Lowest`; a grid emptied by processing
  has `Box == null`.
- [ ] **Step 2: Failing tests for `PieceStand.At`**, static 10 × 4 × 10 piece unless said:
  flat, `GroundOffset` -2 → `Bottom` -2, `World.Translation` 2 m under the surface,
  `World.Up` = the terrain's up, `World.Forward` = the frame's direction of the heading;
  `GroundOffset` 0, -0.2 or +1 static → `Bottom` -0.5 (the 0.5 m every static
  piece is buried). Slope 5° static: with offset 0 → `Bottom` = `Low` - 0.5
  (about -0.94) and the low edge of the bottom is 0.5 m in the terrain; with offset -1 →
  the same; with offset -2 → `High` - 2 (the two are not added, decision 15); on a 2°
  slope with offset -2 the high edge is buried 2 m and the low edge by what is left. Dynamic piece on the same
  slope, offset 0 (decision 10) → `World.Up` is the slope's normal, 5° off the terrain's
  up, `World.Forward` is perpendicular to it and has the heading seen from above, `Bottom`
  is 0 and all four bottom corners lie on the terrain within 1 mm; a dynamic piece across
  a ridge 1 m high: level, `Bottom` 1, no bottom corner under the terrain; on a 12° slope
  with a wide `MaxSlope` and `MaxHeightVariation` 0.5 it passes (call 20), with a 1 m bump
  on that slope it fails on the height variation; dynamic with offset -0.5 on flat → 0;
  dynamic with +1 on flat → 1. Slope 12° with `MaxSlope` 10 and a
  wide `MaxHeightVariation` → `Failure` names the slope; a 4 m bump with
  `MaxHeightVariation` 3 → names the height variation; the footprint of a dynamic piece
  on a 25° slope holds every corner of its box seen from above and one reaches each side
  (decision 16), on level ground it is `FootprintAt`'s, a static piece's always; both over → the height variation
  (the order of *Standing a piece*); within both → null. Small grid: static piece on a 5°
  slope with a small grid at `Lowest` 0.7 on its uphill side fails, the same grid on the
  downhill side passes, and a bump under a small grid that lies outside a narrowed
  footprint fails (design §5.3). `PivotAt(3, 0)`: the footprint's centre is 3 m to the
  piece's left of the spot; a bump under the far left of the footprint is seen and one the
  same distance to the right of the spot is not (Review Focus 2). `quickLook`: 6 samples,
  no small grid check, same limits. Sphere of radius 1000, piece 400 m from the site:
  `World.Up` = the sphere's normal there, forward perpendicular to it (Review Focus 3).
  `Samples` equals the fake's call count.
  A terrain that answers with NaN (in the game: a planet that failed to load gives its
  centre, and the up there has no direction): `Failure` says the ground could not be
  read. Every limit is written so that NaN fails (`!(high - low <= max)`), since NaN
  passes any `>`.
  Decision 13: `MaxSlope` 90 on a 60° slope with a wide `MaxHeightVariation` → no failure,
  for a static and for a dynamic piece. In the content tests: a structure without any
  `MaxSlope` resolves to 25 (`ValueResolver.BuiltInMaxSlope`); the tests that assert the
  built-in 10 (`ValueResolverTests`, `ContentLoaderTests`) change, and `RegistryMergerTests`
  takes another number than 25 for its `Defaults`, or it would pass with the defaults
  ignored. `PlanBuilder` sets both limits itself (wide ones unless a test says otherwise)
  and never relies on the built-in values.
- [ ] **Step 3:** Run; fail.
- [ ] **Step 4: Implement** `Box` in the measurer's existing single pass over the blocks,
  and `PieceStand` as under *Standing a piece*.
- [ ] **Step 5:** `CompleteContentTests` now fails: its dump lists every field of a grid.
  Check that the only new lines are the `Box:` lines and that their numbers agree with
  `LocalBox` and `Lowest` beside them, then record `Complete/Expected.txt` again.
- [ ] **Step 6:** All unit tests pass; `tools\Run-Tests.ps1` passes, `PrefabMeasures.txt`
  unchanged (the new field is not printed there).
- [ ] **Step 7:** Stop for review; commit after approval.

### Task 4: Rolling the content

**Files:**
- Create: `Engine/Planning/PlanetInfo.cs`, `Conditions.cs`, `RolledCluster.cs`,
  `PoolPick.cs`, `ClusterRoll.cs`, `RadiusBound.cs`
- Test: `Planning/ConditionsTests.cs`, `PoolPickTests.cs`, `ClusterRollTests.cs`,
  `RadiusBoundTests.cs`; `PlanContent.cs` makes pools, slots and themes in a registry by
  hand and prints a rolled cluster
- Modify: `Engine/Planning/PieceStand.cs` (`ReachOf` and the failure of decision 17),
  `Planning/PieceStandTests.cs`

**Interfaces — produces:**

```csharp
public sealed class PlanetInfo { public string Generator; public bool HasAtmosphere; }

public static class Conditions
{
    public static bool Hold(ConditionSet set, PlanetInfo planet);   // null set: true
}

public sealed class RolledPiece
{
    public StructureDef Structure;                     // null: a gap in a line
    public List<RolledSlot> Slots = new List<RolledSlot>();
}

public sealed class RolledSlot
{
    public SlotDef Slot;
    public List<RolledPiece> Pieces = new List<RolledPiece>();   // never empty
}

public sealed class RolledCluster
{
    public ThemeDef Theme; public int Seed; public int PlanSeed; public int LootSeed;
    public RolledSlot Anchor;                          // Pieces[0] is the anchor
    public List<RolledSlot> Slots = new List<RolledSlot>();
    public double RadiusBound;
}

public static class PoolPick
{
    /// The structure drawn for a slot's Ref, or null for "nothing". mustGive: real entries
    /// only; null then only when CanGive is false.
    public static StructureDef From(ContentRegistry registry, string key, PlanetInfo planet,
        Random random, bool mustGive);
    public static bool CanGive(ContentRegistry registry, string key, PlanetInfo planet);
}

public static class ClusterRoll
{
    /// Null when the theme's or its anchor slot's conditions don't hold, or the anchor has
    /// nothing to give.
    public static RolledCluster Roll(ContentRegistry registry, ThemeDef theme, PlanetInfo planet, int seed);
}

public static class RadiusBound { public static double Of(RolledCluster rolled); }
```

Rules: a slot is used when its conditions hold and `random.NextDouble() < Chance`; then
`Count.Roll(random)` pieces. A key in `registry.Structures` is that structure. A pool draws
among entries with a weight above 0 whose conditions hold, by weight, plus `NothingWeight`
(calls 10 and 12). A slot that ends with no piece is left out. In a line slot piece 0 is
drawn with `mustGive` (no piece: the slot is left out) and gaps stay in the list as pieces
without structure, trailing ones too.

The bound. `own(piece)`: how far the piece itself reaches from its pivot:
`PieceStand.ReachOf` when it stands on the terrain (its level footprint's `Reach` from the
pivot, and for a fully dynamic piece the lean of decision 17 more); for a plain pinned piece the distance
of its box's farthest corner in 3D, since it may lie turned any way. `reach(piece)` = the
larger of `own(piece)` and, per child, the child's largest pivot distance plus
`reach(child)`. Largest pivot distance: Scatter `own(parent) + Distance.Max + own(child)`;
pinned the offset's length (horizontal for `OnGround`); a line's first piece as Scatter or
as pinned to ground, and each further position adds `2 · own(longest piece of the line) +
Gap.Max`, the reach of a line piece being counted from the farthest position. Two things from the review of
this task: a Scatter distance counts `RadiusBound.ScatterSlack` = 0.02 more (task 5's
search for the spot accepts a gap that much over), and a plain pinned piece's `own` is its
farthest corner in 3D times √2 (turned about two axes, the rectangle around what is seen of
it from above, task 7, reaches up to that much further than any of its corners; measured
1.36). Task 5 uses `ScatterSlack` for what it accepts. In the tests of tasks 5 to 8 a
fully dynamic piece gets real limits (`Limits(25, 3)`), not `PlanBuilder`'s wide ones:
with those its reach is a kilometre and "`Radius` is not over `RadiusBound`" checks
nothing.
`RadiusBound.Of` = `reach(anchor)` with the theme's slots as its children.

- [ ] **Step 1: Failing tests.** `Conditions`: each of `Atmosphere` Required/Forbidden/Any
  against both kinds of planet; allowed list, blocked list, both, none; `earthlike` does
  not match `EarthLike`. `PoolPick`: a structure key gives it; weights 1:3 over 4000 draws
  with a fixed seed: the first in 25 % ± 3 points; `NothingWeight` gives null in its share
  ± 3 points; an entry whose conditions fail is never drawn; weight 0 never; nested pool;
  a pool whose entries all fail gives null; `mustGive` never null over 1000 draws from a
  pool with `NothingWeight` 5, also through a nested one; `CanGive` false, and `mustGive`
  null, for a pool whose only entry names a pool whose entries all fail their conditions
  (Review Focus 4); an entry naming such a pool is never drawn in a normal pick either and
  the other entries keep their shares among themselves (call 12); a fake `Random` that
  returns just under 1 gives the last entry, never null under `mustGive`; a pick from a
  pool with one entry draws once, from a pool with none not at all (count the draws with a
  `Random` subclass). `ClusterRoll`: same seed → equal trees (compare a printed form),
  seeds 1 and 2 → different (not `s` and `-s`, call 10); **the order of draws:** the printed
  trees of `Farm` for seeds 1 to 5, with `PlanSeed` and `LootSeed`, equal a text recorded in
  the test, written once from a run and read through by hand, so that a changed order of
  draws fails a test; a slot with `Chance` 0 draws once (the draws after it are those of
  the same content without the slot, shifted by one); `Chance` 0 → slot absent, 1 → present; `Count` 2-4 over 200
  seeds gives only 2, 3, 4 and all of them; a slot with conditions that fail is absent and
  the slots after it roll as if it were not written (call 10); a structure's own slots
  appear under each piece of it; a theme whose conditions fail → null; an anchor slot whose
  conditions fail → null; an anchor line of `Count` 5 from a pool with `NothingWeight`:
  piece 0 always real, gaps appear among the others over 50 seeds; an anchor with nothing
  to give → null; a line slot whose pool has no real entry is absent; `PlanSeed` and
  `LootSeed` are equal for equal seeds, differ from each other, and stay the same when a
  slot is appended to the theme, whose earlier slots then roll as before (call 9); the
  example content's `Farm` (loaded as `ExampleContentTests` does) rolls
  for `EarthLike` with a Clutter slot and, over 50 seeds, a fence line with 4 to 6 pieces
  in 30 to 48 of them. `RadiusBound`, each worked out by hand: anchor alone = its footprint
  reach; one Scatter child 15-30 → `own(anchor) + 30 + 2 · own(child)`; one pinned-to-ground
  child; a plain pinned child lying on its side (its 3D corner counts); a line of 3 with a
  gap piece; a child with a child; a piece with `PivotAt` off centre.
- [ ] **Step 2:** Run; fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Tests pass.
- [ ] **Step 5:** Stop for review; commit after approval.

### Task 5: The plan job: anchor, Scatter, spacing

**Files:**
- Create: `Engine/Planning/ClusterPlan.cs`, `PlanJob.cs`, `PlanJob.Scatter.cs`,
  `PlanJob.Spacing.cs`, `Seeds.cs`, `mods/ScrapyardTests/.../Tests/PlanChecker.cs`
- Modify: `Engine/Planning/ClusterRoll.cs` (the seed is stirred),
  `Planning/ClusterRollTests.cs` (recorded anew), `Planning/FakeTerrain.cs`
  (`RidgeTerrain`, and a list of the points asked for), `Planning/PlanContent.cs`
- Test: `Planning/PlanJobTests.cs`, `PlanJobScatterTests.cs`, `Planning/PlanRun.cs` (runs
  a job to its end, prints and compares plans)

**Interfaces:**
- Consumes: tasks 1 to 4.
- Produces:

```csharp
public enum PieceKind { Anchor, Scatter, Pinned, PinnedToGround, LineFirst, LineNext }

public sealed class PlannedPiece
{
    public StructureDef Structure; public SlotDef Slot; public PieceKind Kind;
    public int Parent = -1;            // index into Pieces, always lower than the piece's own
    public int Line = -1;              // for a line's pieces: the index of its first piece
    public bool LineByOffset;
    public MatrixD World;              // piece frame → world
    public Vector2D Spot; public double Heading; public MapRect Footprint;
    public float Spacing;              // its slot's
    public double Bottom;              // NaN for a plain pinned piece
}

public struct DroppedPiece { public StructureDef Structure; public SlotDef Slot; public int Parent; public string Reason; }

public sealed class ClusterPlan
{
    public ThemeDef Theme; public int Seed; public int PlanSeed; public int LootSeed;
    public Vector3D Site;              // as given to the job, unchanged (call 9)
    public Vector3D Centre; public Vector3D Up; public double Radius; public double RadiusBound;
    public List<PlannedPiece> Pieces = new List<PlannedPiece>();   // in placing order; [0] is the anchor
    public List<DroppedPiece> Dropped = new List<DroppedPiece>();
}

public enum PlanState { Running, Planned, Rejected }

public sealed class PlanJob
{
    public const int ScatterTries = 8;
    public PlanJob(RolledCluster rolled, ITerrain terrain, Vector3D site);
    public PlanState State { get; }
    public ClusterPlan Plan { get; }        // when Planned
    public string Rejection { get; }        // when Rejected
    public int Samples { get; }
    public PlanState Step(int sampleBudget);
}
```

An anchor that starts a line has `Kind` `Anchor` and `Line` = 0.

`PlanJob` holds an `IEnumerator` from an iterator method (never disposed, and no `foreach`
that leaves early over an own iterator: the game's profiling rewriter wraps iterator
methods and its counts go wrong otherwise) that yields after every single
spot tried (one try of one piece, not a piece with its children); `Step` moves it on at
least once and then until the cost of this call (samples, or 1 for a spot without any,
call 8) reaches the budget or it ends. Nothing is decided from the budget and no state is
shared between jobs. Order: the anchor, with up to `ScatterTries` headings, each drawn as
`2π · NextDouble` and tried with the quick look (call 5) and, if that passes, in full
(decision 9; the last try's reason is the rejection's); the anchor's own slots, then the theme's slots, each placed piece's own slots straight after it
(§5.3 step 2; a line's pieces come first, task 8).

Scatter, per try, drawn in this order: the start `o` = the parent footprint's centre +
`(NextDouble - 0.5) · (longer side - shorter side)` along its longer side (decision 8;
drawn for a square too), direction `φ = 2π · NextDouble`, gap `g` rolled from `Distance`
narrowed by the spacing towards the parent (call 16), heading = parent's + `Yaw`, or
`φ + π` for `FaceParent` (back along its ray, towards `o`), or `2π · NextDouble`. The child's pivot lies on the ray from
`o` along `φ`, at distance `t`. With `T` = the parent footprint's longer side + shorter
side + `g` + the child footprint's `Reach` from its pivot (at `T` the gap is `g` at
least): `lo = 0`, `hi = T`; while `hi - lo > 0.01`, at the middle `m`:
gap over `g` → `hi = m`, else `lo = m`. The spot is at `hi`. If the gap there is not within
`g` to `g + 0.02` (possible only with a pivot outside its footprint), the try fails. Then
the gaps to all placed pieces (*Definitions*; it costs no samples), then `PieceStand.At`.
For a fully dynamic piece all of this is done with the level rectangle (`FootprintAt`);
once it stands, the gaps to all placed pieces are checked again with its
`Standing.Footprint` (decision 16), and the try fails if one is not kept. Its gap to the
parent may then be off `g` by what it leans and by what its outline is shorter on a slope
(a 60 m piece at 24° by 2.5 m); `PlanChecker` therefore holds `Distance` against the level
rectangle and the spacing against the real outline. A spacing is a single-precision
number: it is over a `Distance.Max` only when it is so by more than the 1 mm of call 2.

A slot fails when none of its pieces could be placed. In this task a failed required slot
rejects the site wherever it is; task 6 changes that. A piece that is dropped takes its own
slots with it.

`PlanChecker.Check(plan, terrain, tolerance)` takes how far a height may be off: 0.001 m
on the fakes, 0.02 m against `PlanetTerrain`, whose heights carry the float lattice's noise
and which the checker reaches through other expressions than `PieceStand` did. It samples
on the grid of `terrain.SampleStep`, as the planner does: a finer one would find ground
above a bottom by the miss the planner accepts. It checks
no small grid against the real planet (0.05 m is within that noise's reach). It returns
what is wrong or null: `Parent` is lower than
the piece's own index, and a dropped piece's is in range; only the first piece is an anchor
and it is at the site; each piece's `World` is a right-handed frame of unit directions;
each standing piece is upright at its spot, a fully dynamic one lies on the fitted plane; a static piece's bottom is `StaticBurial` under the lowest terrain under its footprint
at least, the highest by its `GroundOffset` at least, and it is not under `min(highest + GroundOffset, lowest - StaticBurial)` (offset 0 where it is above 0); a dynamic one's up is within `MaxSlope` of the
terrain's and its bottom touches the highest terrain under it, no more and no less; height variation and
the fitted slope are within the limits, for both kinds; every pair of pieces keeps what *Definitions*
asks; every scattered piece's gap to its parent, counted for the piece standing level as
it was placed, is within its `Distance` (from the spacing to the parent on), 0.02 over at
most; `Radius` covers every footprint corner and is not over `RadiusBound`. It uses engine
types only, so the in-game case can use it against the real planet.

- [ ] **Step 1: Failing tests.** Anchor alone on flat ground: `Planned`, one piece at the
  site, `Centre` = the surface there for a site given 300 m up, `Radius` = the footprint's
  reach. Two plans of the same rolled content and site are equal; the heading changes with
  the seed. Anchor on a 20° slope with `MaxSlope` 10: `Rejected`, the rejection names the
  anchor and the slope, and `Samples` is 49 (the frame, and 8 quick looks of 6). Decision
  9: a static 40 × 10 anchor with `MaxHeightVariation` 2 on a 5° slope is planned in 155
  to 190 of 200 seeds (it fits within 20° of level, one heading in five, so eight tries
  find one in 86 of 100; the "45 of 50" first written here was too high), each time with
  its long side within 30° of level, and with
  `Samples` showing the quick looks that failed before; the anchor's heading still varies
  with the seed on flat ground, where the first try is taken. One Scatter slot
  5-10, 200 seeds on flat ground: `PlanChecker` passes each and the child is there each
  time; with `Yaw="90"` the child's heading is the anchor's + 90°; with `FaceParent` and a
  child with `PivotAt` off centre, around a square anchor with its pivot in the middle,
  its forward points at the anchor's pivot from its own pivot (Review Focus 2). Decision
  8: around a 60 × 10 anchor, 2000 children over as many seeds with `Distance` 5-10: of
  those beside the long sides, each sixth of the length holds 12 to 22 %; with
  `FaceParent` each child's forward meets the anchor's middle line; around a square anchor
  the directions from the pivot fill eight sectors with 9 to 16 % each. `Distance="0"`: the child touches the anchor and is planned.
  `Distance="4"` with `Spacing` 4: planned (call 2). `Spacing`, decision 4: slots A
  (`Spacing` 4) and B (`Spacing` 0) around the anchor in a ring so tight they must meet,
  200 seeds: both kinds are placed in most plans and no B is within 4 m of an A; an anchor
  whose slot has `Spacing` 6 with a Scatter slot 2-10 of `Spacing` 0: children are placed
  in every plan, none is within 6 m of the anchor, and their gaps spread over 6 to 10 (call
  16); with a Scatter slot 2-5 the child is dropped without a try, the reason naming the
  spacing. A child of a scattered piece keeps to the gaps
  against its grandparent. Ridges everywhere beyond the anchor (`RidgeTerrain`): an
  optional slot → `Planned` with one `Dropped` entry whose reason names the height
  variation, after 8 tries (count the fake's calls); `Required` → `Rejected`. `Count` 3
  required where the clear ground has room for a crate here and there → `Planned` in
  every one of 100 seeds, with one to three crates, and with crates dropped in some. Slot order: a structure's own
  slots come right after it in `Pieces`, before the theme's next slot. Sphere of radius
  2000, 100 seeds: `PlanChecker` passes (Review Focus 3). **Budget** (Review Focus 5): for
  20 seeds on flat ground and 20 on ridged ground where pieces fail, `Step(1)` until done
  gives a plan equal to one `Step(int.MaxValue)`, `State` is `Running` in between,
  `Step(0)` moves on too, and no step takes more than the budget plus one piece's samples;
  the same with budgets 7 and 64 and with a different budget in every step. Plans are
  compared by the exact doubles of every `World`, spot and heading, not by a rounded text.
  **Repeating** (call 9): the fake terrain records every point it is asked for, and that
  sequence is the same for every way of stepping (so nothing is asked twice after a
  pause); rolling twice from one seed and planning each gives equal plans; one
  `RolledCluster` planned at site A, where pieces are dropped, and then at site B gives
  the plan of a fresh roll at B, and its printed tree is unchanged; two jobs stepped in
  turn give what each gives alone; a plan made under the culture `de-DE` has the same
  reasons; planning again from the plan's `Site` gives the same plan. **The order of
  draws:** the printed plans (spots and headings to 9 significant digits, since the last
  bit of `Math.Sin` and `Atan2` is not the same on every CPU) of a small scatter theme on
  `FlatTerrain` for seeds 1 to 3 equal a text recorded in the test.
- [ ] **Step 2:** Run; fail.
- [ ] **Step 3: Implement.** Pinned and line slots are skipped with a `Dropped` entry
  "not yet planned" until tasks 7 and 8.
- [ ] **Step 4:** Tests pass.
- [ ] **Step 5:** Stop for review; commit after approval.

### Task 6: A required slot blocks its parent

**Files:**
- Modify: `Engine/Planning/PlanJob.cs`, `PlanJob.Scatter.cs`
- Test: `Planning/PlanJobRequiredTests.cs`

**Interfaces:** consumes task 5; no new public members.

Decision 7 and call 1. When a required slot of a placed piece fails, that piece's placement
attempt fails: the pieces and `Dropped` entries added since the attempt began are removed
(they are the end of both lists, so no index changes), and the attempt's reason is
"the required slot … could not be placed: " + that slot's last reason. A Scatter piece goes on
to its next try; a piece with one spot is dropped. The generator is not wound back: the
draws stay used. A failed required slot of the theme or of the anchor rejects the site.

As built: `PlaceSlots(parent, slots, ofTheSite)` rejects for the theme's and the anchor's
slots and sets `_blocked` otherwise; `Scatter` places the piece's own slots inside each try
and calls `TakeBack` when they block. The cost multiplies with depth: a piece whose required
slot never fits is tried at 8 spots, each with 8 tries of that slot (8 × 8 × 10 samples for
the test's tank), and 8 times that again one level deeper. Task 10 weighs this with the budget.

- [ ] **Step 1: Failing tests.** A required Scatter slot that fits nowhere (its pieces are
  larger than the clear ground allows), inside an optional scattered piece → `Planned`
  without that piece and without anything placed under it; `Dropped` has one entry, for
  the piece, naming the slot. The required slot fits on one side of the ring only
  (ridges on the other): over 50 seeds, wherever the piece is planned its child is planned
  too, and the piece is planned in at least 45. Inside a required piece of an optional
  piece → both are gone, the cluster stays. Inside a required piece of the theme →
  `Rejected`, and the rejection names both slots. As the anchor's own slot → `Rejected`.
  An optional sibling slot placed before the failing required one is taken back with the
  piece. After a take-back the next pieces' `Parent` indexes are right (`PlanChecker`).
  The budget test of task 5 over this content: `Step(1)` equals one step.
- [ ] **Step 2:** Run; fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Tests pass.
- [ ] **Step 5:** Stop for review; commit after approval.

### Task 7: Pinned and Pinned to ground

**Files:**
- Create: `Engine/Planning/PlanJob.Pinned.cs`
- Modify: `PlanJob.cs`, `PlanJob.Spacing.cs`, `PlanChecker.cs`
- Test: `Planning/PlanJobPinnedTests.cs`

**Interfaces:** consumes tasks 5 and 6; no new public members.

Plain pinned (call 14). `local = MatrixD.CreateWorld(Offset, Forward ?? Vector3.Forward,
Up ?? Vector3.Up)`, times the parent's own `local` while the parent is plain pinned too, so
`local` is in the frame of the nearest ancestor A that stands on the terrain. `World =
local * A.World`. No terrain is asked. Two plain pinned pieces with the same A are compared
in 3D (decision 11): `new MyOrientedBoundingBoxD(box shrunk by 0.5 mm on every side,
local)` of each, and `Intersects` (in `VRageMath`: a full separating-axis test that counts
touching as intersecting, hence the shrinking, 1 mm for the pair; it takes the box's
centre through the matrix and uses the matrix's rotation only; `PlanJob` keeps each such
piece's `local`). In `local`, `Forward` is squared against `Up` before `CreateWorld`
(its part along `Up` taken out), since `CreateWorld` keeps forward and bends up, and the
notes' rule is that up stays and forward gives way; the validator lets the two be up to
1.15° off square. The
map place below is still worked out, for all other pairs. On the map: `Spot = A.Spot + Turn(local's origin
x/z, A.Heading)`; `Heading` = A's + the heading of `local.Forward`'s x/z part, or of
`local.Up`'s where that part is shorter than 0.05 (over the 0.02 that a forward written
straight up can keep where it is not quite square to its up); `Footprint` = the rectangle with that
heading around the eight box corners, each taken through `local` to A's x/z and turned
onto the map like the spot. Pinned to ground: `Spot = parent.Spot + Turn((Offset.X,
Offset.Z), parent.Heading)`, heading = parent's + `Yaw`, one `PieceStand.At`. What must lie
between pieces: *Definitions*.

As built: `PlanJob` keeps two lists beside the plan's pieces, `_standing` (the nearest piece
that stands on the terrain, from the piece itself up its parents) and `_local` (its frame in
that piece's); `TakeBack` cuts them with the pieces. `Pin` places a pinned piece at its one
spot, which costs one spot of the budget, and then its own slots as `Scatter` does;
`PinnedCrowded` holds it against the placed pieces (`PlanJob.BoxShrink = 0.0005`,
`PlanJob.NoHeadingLength = 0.05`). The oriented box keeps its turn as a single-precision
quaternion, which is some micrometres on a box of tens of metres. `PlanChecker` works the
frames out again by itself, without `CreateWorld` (the map place from them by the planner's
own formulas), and compares two plain pinned boxes with
its own separating-axis test: it complains from 2 mm into each other, since the 0.5 mm off
every side are up to 1.8 mm for the pair along a slanted direction. It also holds every
piece's `Kind` against its slot's placement.

- [ ] **Step 1: Failing tests.** A car pinned in a hangar at `(2, 1, -3)` on flat ground:
  its world position is the hangar's pivot + 2 right, 1 up, 3 forward for three anchor
  headings; with the hangar on a 5° slope, sunk on its high side, the car's position is
  still that offset in the hangar's frame; with `Forward`/`Up` set it is turned so in the
  parent's frame; it overlaps the hangar and is planned; no sample is taken for it. A
  hangar scattered 300 m from the site on ground 50 m higher (a `BumpTerrain` plateau) on a
  sphere of radius 9500: the car's map footprint lies inside the hangar's, where the offset
  says (call 14). A box pinned on the car, overlapping car and hangar: planned (decision
  3). Two boxes pinned into each other on one car: the second is dropped, "overlaps".
  Decision 11: two cars pinned in one hangar at the same x/z, one 6 m above the other:
  both planned; two crates touching side by side: both planned; a crate turned 45° whose
  corner reaches 0.5 m into another: dropped; a box pinned on a car 6 m above a second
  car (their nearest standing piece is the same hangar): planned; a car pinned on a hangar's
  upper deck and a dumpster pinned to ground under the same place: the later one is
  dropped (not both plain pinned, so the map decides). Two
  cars pinned into each other in one hangar: the second is dropped, and with `Required` on
  its slot and the hangar as anchor the site is rejected. A dumpster pinned to ground 1 m
  beside the hangar, 2 m from a car inside it, with `Spacing` 3 everywhere: planned
  (decision 5); on a slope it stands upright by gravity at the terrain of its own spot,
  heading = the hangar's + `Yaw`; on a bump over its limits it is dropped with one try;
  overlapping a piece scattered before it → dropped. Later pieces, decision 5: a piece
  scattered with `Spacing` 0 keeps 5 m from a dumpster whose pinned slot has `Spacing` 5,
  and comes closer than 5 m in some of 200 seeds when that slot has `Spacing` 0; one with
  `Spacing` 4 keeps 4 m from dumpster and car. Pinned to ground under a plain pinned
  parent takes spot and heading from that parent's map place. The checker learns the
  pinned rules; the 200-seed, sphere and budget tests of task 5 run over a theme with all
  three kinds.
- [ ] **Step 2:** Run; fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Tests pass.
- [ ] **Step 5:** Stop for review; commit after approval.

### Task 8: Lines

**Files:**
- Create: `Engine/Planning/PlanJob.Line.cs`
- Modify: `PlanJob.cs`, `PlanJob.Spacing.cs`, `PlanChecker.cs`
- Test: `Planning/PlanJobLineTests.cs`

**Interfaces:** consumes tasks 5 to 7; no new public members.

First piece: by `Distance` like a Scatter piece (8 tries); by `Offset` at the spot of a
pinned-to-ground piece with one try, its heading the parent's + `Yaw`, or towards the
parent's pivot for `FaceParent`, or random; for an anchor line it is the anchor. The line's
direction is the first piece's heading + `Direction`; every piece has the first one's
heading and its pivot on the straight map line through the first pivot. With `end` = how
far along the line the last position reached (after the first piece: its footprint's
`Extent` from its pivot along the direction), for each further rolled piece:
`g = Gap.Roll(random)`; a gap piece moves `end` by `g` + the length along the line of the
last real rolled piece; a real piece stands with its pivot at `end + g + back`, `back`
being its footprint's `Extent` from its pivot against the direction, is checked like a
Scatter piece with one try, and placed or not moves `end` to `end + g + back + front`.

All pieces of a line are placed before any of their own slots, which then follow in the
line's order. Otherwise something pinned at a panel's end would take the next panel's
place before that panel is there, and the panel, not the small piece, would be lost. A
piece of a line whose required slot then fails is taken out alone (decision 7): what was
placed under it goes with it, the other pieces of the line and what stands under them
stay, and the lists are closed up with the `Parent` and `Line` indexes after it set right.
If it is the first piece, the line goes with it. This is the one place where a piece is
taken from the middle of the list; a piece that was dropped earlier for standing too close
to the one taken out stays dropped. `Required` on the line's slot counts the first piece
only.

As built. `Line` places the first piece (`LineFirstAt` for an `Offset`; `Scatter` with
`startsLine` for a `Distance`, which then leaves the piece's own slots alone), `LineRest` the
pieces after it and `LineSlots` their own slots; `TakeOut` is the removal from the middle. An
anchor's line runs `LineRest`, then the anchor's own slots, which are the site's, then
`LineSlots` for the others. Places along the line are counted with the pieces standing level,
the first one too. A line that has no first piece, or loses it, leaves a `Dropped` entry for
every real piece rolled: the first with the reason, the others with
`PlanJob.LineNotStarted`. A first piece at an `Offset` of zero with `FaceParent` has no way
to face and looks as its parent does. A plain pinned piece on such a first piece may overlap
the line's parent too, as one on a pinned-to-ground piece may (the exempt set, rule 1).
`PlanChecker` holds a line piece's `Line`, `LineByOffset`, parent and heading, its pivot on
the line and the smallest `Gap` to the piece before it; how long a hole may be it can't
know, since the plan doesn't say which places found no ground or were rolled as gaps. The
example content's real boxes come from `ExampleContent.Load` (`Planning/ExampleContent.cs`),
which the picture tool uses too, and the recorded plans are in
`Planning/Recorded/FarmPlans.txt`. The stake test takes the near end of each panel for the
required case: at the far end the first panel's stake fails and the whole line goes, which
is a test of its own.

- [ ] **Step 1: Failing tests.** Five equal 5 m panels, `Direction` 90, `Gap` 0, flat: the
  pivots lie 5 m apart on a straight line to the first panel's right, all headings equal,
  neighbours touch and are planned though `Spacing` is 2. `Gap` 1-2: the distances between
  neighbours along the line lie in 1 to 2. Panels of 5 m and 8 m mixed: still (footprints,
  not pivots). A panel with `PivotAt` off centre: same (Review Focus 2). `Direction` 0 runs
  forward; `Direction` 30: the distances along the line are the rolled gaps. A bump under
  position 3 of 5: four panels planned, a hole one panel and two gaps long, `Dropped` has
  the one. A rolled gap piece at position 2 with `Gap` 1: a hole as long as panel 1 plus
  two gaps. Line over a 6° slope: every panel upright by gravity, each at its own terrain
  height, the line straight on the map. First piece by `Distance` with ridges everywhere:
  no line; required → `Rejected`; a failing later piece of a required line → still
  `Planned`. Decision 6: a line by `Offset` starting 1 m beside its parent and running
  along its wall, `Spacing` 3 on both: every panel is planned; the same line pointed into
  the parent: the first panel is planned, those that would overlap the parent are left
  out, the ones beyond it are planned. A line by `Distance` 1-2 with `Spacing` 3 is not
  placed at all, as a scattered piece would not be (decision 4, call 16); by `Distance`
  3-4, running along its parent 2 m further in than its first panel: the panels within 3 m
  of the parent are left out. A line piece keeps the larger
  `Spacing` from a piece scattered earlier, and a later scattered piece from every line
  piece. Anchor line of 6: the anchor is piece 0 at the site with `Line` 0, `Radius`
  covers the far end and is under the bound. Line pieces with a pinned-to-ground slot of
  their own get one each, all after the line's last panel and in the line's order; a post
  pinned to ground at each panel's far end, where the next panel begins: all five panels
  are planned and the posts that overlap a panel other than their own are dropped; with
  that slot required, the panels whose post is dropped are taken out, the others and their
  posts stay, and `PlanChecker` passes (indexes). The checker learns: pivots on a straight map line, equal
  headings, gaps along the line in range; the 200-seed, sphere and budget tests run over a
  theme with every kind, and over the example content's `Farm` and `Works` and the
  add-on's `Paddock` for 100 seeds each on flat ground and on a 1.5° `SlopeTerrain`, where
  at least 90 of each are planned (on 3° a 40 m building is already over its
  `MaxHeightVariation` of 2, so a run there would check next to nothing). **The order of
  draws:** the printed plans of `Farm` on `FlatTerrain` for seeds 1 to 3 equal a text
  recorded in the test.
- [ ] **Step 2:** Run; fail.
- [ ] **Step 3: Implement,** and remove the "not yet planned" drop of task 5.
- [ ] **Step 4:** Tests pass.
- [ ] **Step 5:** Stop for review; commit after approval.

### Task 9: The real planet

**Files:**
- Create: `Scrapyard/Game/Planning/PlanetTerrain.cs`,
  `mods/ScrapyardTests/.../Cases/ClusterPlansTest.cs`,
  `mods/ScrapyardTests/Expected/ClusterPlans.txt`
- Modify: `mods/ScrapyardTests/.../Tests/GameTestList.cs`, `tools/Run-Tests.ps1`

**Interfaces — produces:**

```csharp
public sealed class PlanetTerrain : ITerrain
{
    public PlanetTerrain(MyPlanet planet);      // throws when Generator is null or MinimumRadius is 0
    public PlanetInfo Info { get; }       // Generator.Id.SubtypeName, HasAtmosphere
    public double SampleStep { get; }     // GroundSamples.StepFor(planet.AverageRadius), worked out once in the constructor
    public Vector3D UpAt(Vector3D point);       // away from the planet's centre
    public Vector3D SurfaceAt(Vector3D point);  // GetClosestSurfacePointGlobal
}
```

The case `example-clusters-planned`: on the test world's planet it plans `ScrapyardExample`'s
`Farm` and `Works` and `ScrapyardExampleAddOn`'s `Paddock`, each at 4 fixed sites (given as
directions from the planet's centre) with fixed seeds, one job after the other with
`Step(64)` per tick. `TimeoutTicks` is 3000; a job still running after 200 ticks fails the
case. It also fails when `PlanChecker.Check` against `PlanetTerrain` finds something, or on
a difference to the recorded text. The text has, per job, theme, seed, site, `Planned` or
`Rejected` with its reason, radius and bound, and per piece: structure, kind, parent,
position relative to the centre on the map and the bottom's height over the ground at its
pivot (0.1 m), heading (0.1°), then the dropped pieces with reasons. It writes
`ClusterPlans.Actual.txt` to the test mod's local storage on a difference, and also when
there is no expected file; `Run-Tests.ps1` handles that file as it does
`PrefabMeasures.Actual.txt`.

- [ ] **Step 1:** Write `PlanetTerrain` and the case without an expected file; add it to
  `GameTestList`. Run `tools\Run-Tests.ps1`: the case fails with "no file
  Expected/ClusterPlans.txt" and the actual text is written.
- [ ] **Step 2: Choose the sites.** From that text pick sites so that each theme has at
  least two planned clusters and one rejected for terrain (a steep site), and that across
  the planned ones every placement kind and at least one dropped piece occur. Change
  directions or seeds until that holds.
- [ ] **Step 3: The fence** (call 21). Set `FaceParent="true"` on the `FencePanels` slot of
  `Farm` in the example's `Themes.xml`. From the printed positions and the panels' measured
  boxes work out whether the panels of a planned fence stand end to end along the line or
  side by side; if side by side, report it with the numbers and what `Direction` would
  join them, and ask before changing the example. Run the unit tests (the example content
  is loaded by `ExampleContentTests`).
- [ ] **Step 3b: Review the text by hand** before it is recorded: for one planned Farm,
  recompute from the printed positions that the scatter gaps lie in their ranges and the
  fence is straight with touching panels; check heights against `GroundOffset`. Save it as
  `Expected/ClusterPlans.txt`.
- [ ] **Step 4:** Run `tools\Run-Tests.ps1` twice: `RESULT: passed` both times (the plans
  repeat exactly from one game start to the next). The case also plans its first job a
  second time with `Step(7)` and fails when the two plans differ in any `World`. The text
  has to be recorded again when a game update changes the planet's heights; the case's
  failure message says so.
- [ ] **Step 5: Measure the ground a grid would meet.** In the case, for every planned
  piece, at its footprint's corners and centre: cast a line from 20 m above to 20 m below
  `SurfaceAt` along the up with `planet.GetIntersectionWithLine(ref LineD, out Vector3D?)`
  (`MyVoxelBase`; it meshes the finest level from the storage, needs no player and sees
  voxel edits, but is too dear for the planner) and log the largest and the mean
  difference to `SurfaceAt`, per theme and by slope under 5°, 5° to 10°, 10° to 25° and over. The
  numbers are not part of the recorded text. Report them: they decide whether a dynamic
  piece (decision 10) needs a clearance over the highest sample, which would be asked
  before it is built, and they go to phase 6.
- [ ] **Step 6:** Report the ticks and samples each job took. Stop for review; commit after
  approval.

As built. `PlanetTerrain` is as above. The case plans 12 jobs, chosen from a search over
200 random places with each theme (run once, not kept): `Farm` planned 3 and refused 1
(slope 24.3°), `Works` 3 and 1 (slope 8.6°), `Paddock` 3 and 1 (height variation 16.4 m).
All six placement kinds occur, and pieces left out for a slope, a height variation and "its
line was not started". The recorded text was checked by hand for the first Farm: the
pinned wheelbarrow and the dumpster pinned to ground lie where the hangar's heading turns
their offsets to, the scatter gaps are 6.1 m (5 to 10) and 21.1, 19.6 and 20.7 m (15 to
30), the fence's first panel is 50.4 m out (25 to 60), its four panels stand on one
straight line at heading + 90° in steps of 15, 15 and 7.5 m (two panels rolled "nothing"),
and every static piece's bottom is its offset or 0.5 m under the lowest ground. Two runs
in a row pass; the first job planned again 7 samples at a time has the same pieces at the
same places to the last bit, the same left-out pieces and reasons, and took the same samples.

**What the search showed about the planet.** EarthLike is rougher than the limits of the
example's buildings allow in most places: of 200 random places 34 took the `Works`, 26
the `Farm` and 8 the `Paddock`, whose hangar is 40 m long with a `MaxHeightVariation` of
2 m. Nearly all refusals are the anchor's height variation. Of 4000 random places 48 %
have a slope over 27° across a 30 m square. Phase 8's search for candidates has to
expect that most of them fail, and the example's limits are tight for this planet.

**The fence** (call 21). With `Direction="90"` the panels stood side by side, 5 m apart:
the prefabs' walls run along their forward (7.5 m and 10 m long, the box 5 m wide).
Hendrik chose to turn the panels in the content, not in the prefab or in code, and asked
for a `Yaw` on structures and entries for that: a turn about the main grid's up,
clockwise seen from above, worked out into `Up` and `Forward` at load (rounded, so a
quarter turn gives whole numbers); with `Up` or `Forward` it is an error. Like them it
replaces the orientation by cockpit or Remote Control. The two fence entries have
`Yaw="90"` and the farm's line `FaceParent="true"`: the panels look at the farm and join
end to end across the view from it. The recorded prefab measures of the two fences and
the unit tests' recorded farm plans changed with it.

**`Yaw` with `FaceParent`** was an error and is now allowed, asked for by Hendrik in the
same talk: the piece faces its parent and is turned by the yaw from there (Scatter, and a
line's first piece in a ring or at an `Offset`; on its parent's own pivot, where there is
no way to face, from its parent's heading). Content that was valid keeps its meaning.
The example does not use it; its fence stays turned by the entries' `Yaw`.

**The ground a grid would meet** (step 5), from `GetIntersectionWithLine`: on 30 m squares
(49 points each) around the 9 places the 12 jobs use and at 12 further spots chosen for
their slope, and at 220 points under the planned pieces' footprints. A place or a piece
that two jobs share is measured once. The query works on a server with no player near. Its
line is a single-precision one from the planet's corner, so a single value is good to
about 1.5 cm.

| Ground | Points | Meshed ground above the queried ground |
|---|---|---|
| around the sites, slope under 5° (5 places) | 245 | -0.020 to 0.015 m, mean -0.004 m |
| 5° to 10° (3 places) | 147 | -0.023 to 0.014 m, mean -0.005 m |
| 10° to 25° (1 place) | 48 (1 not met) | -0.016 to 0.009 m, mean -0.006 m |
| under static pieces | 100 | -0.017 to 0.007 m |
| under dynamic pieces | 120 | -0.017 to 0.010 m |
| spots of 13.9°, 14.9°, 16.3°, 17.7° and 19.9° | 245 | -0.020 to 0.010 m, means -0.007 to -0.001 m |
| a spot of 29.9° | 49 | -0.014 to 0.004 m |
| 32.9° | 49 | -0.016 to 0.119 m |
| 35.9° | 49 | 0.357 to 4.470 m, mean 3.1 m |
| 39.9° to 59.9° (4 spots) | 196 | -0.008 to 4.901 m, means 1.0 to 2.4 m |

So up to 30° the meshed ground is the queried ground, to within what can be measured,
and on average half a centimetre under it. From 30° on the surface detail comes in as
*What is already known* expected, with up to 4.9 m; the built-in `MaxSlope` of 25° keeps
pieces off it on EarthLike. **For the 0.5 m of decision 15** the mesh gives no reason:
they stand for the ground between samples and for edges in the air only, and can become
smaller if wanted. **For a dynamic piece** (decision 10) the mesh asks for no clearance.
What was measured is the mesh of the finest level, not the simplified one physics uses
(thresholds 0.02 and 0.04, so some centimetres more are possible); what a grid does when
it is spawned on it is phase 6's test.

**Cost** (step 6), at 64 samples a tick: the nine planned jobs took 2, 2, 2, 2, 3, 3, 3,
3 and 17 ticks with 87 to 1569 samples; a refused one 1 tick and 49 samples. The 17 ticks
are a `Works` whose crane and bridge each failed all 8 tries.

Left as it is: a heading in the plan can be over 360° or under 0° (with `FaceParent` it is
the ray's direction plus 180°, and a `Yaw` is added as written); nothing reads it as a
range. The plan checker does not check the heading of a piece placed in a ring, since the
point its ray started from is not in the plan; unit tests do.

### Task 10: Documents

**Files:**
- Modify: `docs/Scrapyard-Reimplementation-Design.md`, `docs/Scrapyard-Implementation-Notes.md`,
  `docs/plans/2026-12-09-roadmap.md`,
  `Engine/Content/Definitions/SlotDef.cs` (the comment on `Required`)

- [ ] **Step 1: Design, the decisions.** Every passage that states an old rule is changed:
  - *`Spacing`* (§4.2 *Slot*): decisions 4, 5 and 6 and what "overlap" means (call 2).
  - *`Required`* (decision 7), in each place that says the site is rejected or the cluster
    abandoned: §4.2 *Slot* `Required`; Pinned to ground *Checks*; *Line* (`Required` and a
    piece's own slots); §4.2 *Structure*, small grids ("the anchor or a required piece
    rejects the site"); §5.3 step 3 ("A required piece that fails rejects the candidate").
  - *Pinned overlap* (decision 3): §4.2 *Pinned* and §5.3 *Pinned* ("no other piece's").
  - *`MaxSlope`* as the fitted tilt (decision 2): §4.2 *Structure*; its built-in 25 and
    that 90 switches it off (decision 13).
  - *Scatter* (§4.2 and §5.3): the start on the parent's middle line (decision 8), the gap
    rolled from what the spacing allows (call 16), a line's spot (decision 12).
  - *The anchor's heading tries* (decision 9): §5.2 and §5.3 step 1.
  - *Ground height* (§4.2): the rule counted from the highest ground, for static and for
    dynamic pieces, the 0.5 m every static piece is buried and what that asks of a
    structure's small grids, and the pivot's part in it (decisions 14 and 15); with it the
    sentence on `MaxHeightVariation` and burial under *Structure*, and the validator's
    messages on `GroundOffset` if they still read right;
    a fully dynamic piece lies on the slope (decision 10) and how
    its height variation is measured (call 20).
  - *Pinned* (§4.2, §5.3): plain pinned pieces compared in 3D (decision 11).
  - *Line* (§4.2, §5.3): a line's pieces are placed before their own slots.
- [ ] **Step 2: Design, the calls.** §4.2 *Ground height*: the sample grid. §5.2: how the
  seed is used (call 9), the anchor look as the plan's first step. §5.3: what the result
  holds, dropped pieces and reasons; step 3's small grid check as built (call 7, the
  0.05 m). §4.3: the site stage has no hook yet (call 17). §10: the measured cost and the
  proposed budget. §12: remove what is now built from "left to the builder".
- [ ] **Step 3: Notes.** *Terrain sampling*: the query's facts, cost and precision from
  *What is already known*; that it does not see `SurfaceDetail`; that the planet's curve is
  ignored within a cluster and what that costs (call 3); the float lattice, the collision
  mesh, gravity as a sum, and the corrected `ShouldBeStatic` line in *Game setup*; that
  the game's profiling rewriter wraps iterator methods, so an enumerator is never disposed
  while it waits at a `yield` and a `yield` is only written in a method, not a property;
  the float helpers (`MathHelper.ToRadians`, `Pi`, `TwoPi` are float; `Vector3D` narrows
  to `Vector3` silently; `BoundingBoxD.GetCorners()` is obsolete). A new part *Planner* with the
  order of draws and the take-back.
- [ ] **Step 4: Roadmap.** "Phases 1 to 5 are done."; row 5 "site checks" → "terrain checks
  at the site", row 8 gains the checks against players, grids, safe zones and ended
  clusters; the two phase 5 points from phase 4 are struck, the second moved to phase 6
  (call 18); new for phase 6: the static piece resting exactly on the surface after a
  split, the measured distance between query and collision mesh (task 9), what Havok does
  with a dynamic grid spawned touching the ground, and that the public
  `MyCubeGrid.DetectDisconnectsAfterFrame()` is on the whitelist by its namespace; for
  phases 6 and 8: a terrain re-check before spawn can't use `ITerrain`, which answers the
  same for ever; to notice digging it must ask the storage (`GetIntersectionWithLine`, or
  `GetVoxelContentInBoundingBox_Fast` as the game's own static test does); for phase 12
  also a validator warning for a `MaxSlope` of 30° or more (surface detail; Triton's
  starts at 8°); new for phase 8: the budget setting, the scatter tries, that theme pick and
  candidates must not draw from the content's generator, that a weighted theme pick goes
  over the themes' keys in ordinal order (a dictionary's own order is not fixed), and that
  the clearance from other grids must count a piece's overhang outside a narrowed
  `Footprint`, which `Radius` does not; new for phase 9: loot and datapads roll from
  `LootSeed`; new for phase 12: the validator warnings named in call 16.
- [ ] **Step 5:** Read each changed passage against the code as built; every number stated
  is one a test or a run showed. Search the design for "reject", "abandon" and "Spacing"
  once more for a passage that was missed. Stop for review; commit after approval.
