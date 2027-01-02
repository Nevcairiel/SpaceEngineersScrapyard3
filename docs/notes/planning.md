# Planning: the ground, the planner and the site

How the engine reads a planet's ground, how it finds a place for every piece of a cluster, and how it looks for a site.
It also covers what happens to pieces that meet the ground, and the safe zones a site must keep clear of. What the
planner does, step by step, is in the [design](../Design.md#52-choosing-a-site).

The game's version was not noted when these things were read and measured in December 2026.

- [Asking a planet for its surface](#asking-a-planet-for-its-surface)
  - [What the query does not see](#what-the-query-does-not-see)
  - [A height map that did not load](#a-height-map-that-did-not-load)
  - [Precision](#precision)
  - [Up and gravity](#up-and-gravity)
  - [What a mod may use](#what-a-mod-may-use)
- [The ground a grid meets](#the-ground-a-grid-meets)
- [Samples under a piece](#samples-under-a-piece)
- [The flat map of a cluster](#the-flat-map-of-a-cluster)
- [The planner](#the-planner)
  - [The order of draws](#the-order-of-draws)
  - [Seeds](#seeds)
  - [Poses and yaws](#poses-and-yaws)
  - [Room between pieces](#room-between-pieces)
  - [Taking pieces back](#taking-pieces-back)
  - [Reasons and the budget](#reasons-and-the-budget)
  - [Numbers that lose precision](#numbers-that-lose-precision)
- [A structure's Yaw](#a-structures-yaw)
- [Finding a site](#finding-a-site)
  - [Why candidates fail](#why-candidates-fail)
  - [Why a job tries 96 candidates](#why-a-job-tries-96-candidates)
  - [The best of several sites](#the-best-of-several-sites)
  - [Sites with the converted content](#sites-with-the-converted-content)
  - [What planning costs](#what-planning-costs)
- [Pieces that meet the ground](#pieces-that-meet-the-ground)
  - [A dynamic piece on a tree](#a-dynamic-piece-on-a-tree)
  - [A static piece that splits](#a-static-piece-that-splits)
  - [Pinned beside a parent](#pinned-beside-a-parent)
  - [Parts that split off](#parts-that-split-off)
  - [Many small pieces in one job](#many-small-pieces-in-one-job)
- [Safe zones](#safe-zones)
  - [Making and removing a zone](#making-and-removing-a-zone)
  - [Finding zones](#finding-zones)
  - [Testing a zone](#testing-a-zone)
- [Obstruction queries](#obstruction-queries)
- [How others place things on planets](#how-others-place-things-on-planets)
- [Left on purpose](#left-on-purpose)

## Asking a planet for its surface

`MyPlanet.GetClosestSurfacePointGlobal(ref Vector3D)` calls `MyPlanetShapeProvider.ProjectToSurface`. It projects the
point onto the height map, along the line to the planet's centre (bicubic sample). So "closest" is not the nearest point
of the surface, but the one straight below or above.

- **It depends on the files of the height map alone.** Nothing is cached, loaded or generated. By its code it would be
  safe on any thread. The engine still asks it on the game thread only, within the sample budget ([background
  work](scripting.md)).
- **It works on an empty dedicated server** (tested, `planet-surface-query`). With no player in the world, on the first
  ticks after load, it returns real terrain heights. `MyAPIGateway.Physics.CalculateNaturalGravityAt` returns gravity
  that points at the planet's centre. Neither needs loaded voxel physics or a nearby player.
- **Cost:** 100,000 samples took 11.0 ms, 0.11 µs each (measured).
- **On a planet that failed to load** it returns the planet's centre. `PlanetTerrain` refuses a planet without a
  generator or with a `MinimumRadius` of 0. The planner fails a spot whose heights are no number.

### What the query does not see

- **Voxel edits.** Dug holes, craters and voxel hands live in the storage above the height map.
- **Ore** does not change the surface, so there is nothing to miss.
- **`SurfaceDetail`.** This is extra height that is part of the voxel signed-distance function only. It is added where
  the height map's own slope at a point is over a start angle: nothing at that angle, and in full a *transition*
  further. There the real ground is higher than the query says. From `PlanetGeneratorDefinitions.sbc`:

  | Planets | Start angle | Transition | Scale |
  |---|---|---|---|
  | EarthLike, Alien, Mars, Moon, Europa, Titan | 30° | 5° to 10° | 1 to 15 m |
  | Pertam | 40° | 10° | 8 m |
  | Triton | 8° | 100° | 7 m |

  On Triton that is at most 0.03 m at 10°, 0.13 m at 15°, 0.27 m at 20° and 0.45 m at 25°, times the value of the detail
  texture, which was not read.
- **The slope of a point is not the slope of a piece.** The detail goes by the map's slope at one point. The planner's
  slope is a fit over a footprint. A 15 m footprint fitted at 20° to 25° holds a point over 30° in 7 % of cases on
  EarthLike, 19 % on Europa and 92 % on the Moon. On the Moon it is still 57 % at 10° to 20°. So on steep ground, and on
  the Moon and Triton from moderate slopes on, a piece can stand a few decimetres in the real ground
  ([accepted](#left-on-purpose)).

### A height map that did not load

Read in the game's code (`MyPlanetTextureMapProvider.GetHeightMap`, `MyHeightmapFace.Default`). A height map has six
faces. When one of them can't be loaded, has the wrong format or another size than the rest, the game replaces **all
six** by faces full of zeroes. It writes `Error loading heightmap …, using fallback instead` to the game log and goes
on.

- The planet is then a smooth sphere at the inner radius. Every surface point is finite and valid, so a check for finite
  numbers passes.
- `CheckedTerrain`, which the authoring tool's Ground uses, only refuses a point within 1 m of the planet's centre. That
  is what a missing map gives.
- Comparing a few points with the server shows such a map only if they have different heights. It never proves that two
  maps are equal everywhere.

### Precision

- **Good to about 1 cm** (measured). Asked from two heights above the same spot, the surface points were 0.002 m apart
  and 0.0007 m off the radial line. The largest height step over 1 cm of ground was 0.0108 m.
- **The answers lie on a lattice.** Input and output are float `Vector3` relative to the planet's centre. On a 60 km
  planet the lattice has steps of 3.9 mm, and 7.8 mm above 65,536 m from the centre. So a height carries up to about 7
  mm of noise, and two points 1e-10 m apart can give heights that differ by millimetres.
- **So the plan checker allows 0.02 m** on a real planet (`HeightTolerance` in `ClusterPlansTest`).
- **A plan repeats only from the exact same site vector.** Planning again from the surface point under it moves every
  sample by about a millimetre.

### Up and gravity

- The planet's centre is `WorldMatrix.Translation`, which equals `PositionComp.GetPosition()` and `WorldAABB.Center`. A
  planet's gravity points exactly at its centre.
- Natural gravity is the sum over all planets in range. So "away from the centre" is against gravity only where no
  second planet's gravity reaches. That is true in the default star system. `PlanetTerrain` takes up as away from the
  centre.
- `HasAtmosphere` is the planet's saved flag. It says that the planet has an atmosphere, not that it can be breathed.

### What a mod may use

- The whitelist allows `MyPlanet` with `AverageRadius`, `MinimumRadius`, `MaximumRadius`,
  `GetClosestSurfacePointGlobal(ref Vector3D)`, `GetIntersectionWithLine`, `Generator.Id.SubtypeName`, `HasAtmosphere`,
  `WorldMatrix` and `PositionComp.WorldAABB`.
- Planets are found with `MyAPIGateway.Entities.GetEntities(set, e => e is MyPlanet)`.
- `System.Diagnostics.Stopwatch` compiles in a mod too.
- The planet of the test world has the generator `EarthLike` and a radius of 60,000 m on average, 59,400 m at least and
  67,200 m at most.

## The ground a grid meets

A grid collides with a mesh that the game makes from the height map. The mesher uses dual contouring over 8-bit density
on a 1 m lattice at the finest level (`UseLod1VoxelPhysics` is off). The mesh is then decimated for physics (EarthLike:
plane threshold 0.02, edge threshold 0.04). The zero level of the density is the queried surface, without a shift of
half a voxel.

**Up to 30° the meshed ground is the queried ground,** to within what can be measured. From 30° on the surface detail
comes in. Measured on EarthLike as the meshed ground above the queried ground:

| Ground | Points | Difference |
|---|---|---|
| around the sites of plans, slopes up to 25° (9 places) | 440 (1 more not met) | -0.023 to 0.015 m, mean -0.004 to -0.006 m |
| under static and dynamic pieces | 220 | -0.017 to 0.010 m |
| spots of 13.9°, 14.9°, 16.3°, 17.7° and 19.9° | 245 | -0.020 to 0.010 m |
| a spot of 29.9° | 49 | -0.014 to 0.004 m |
| 32.9° | 49 | -0.016 to 0.119 m |
| 35.9° | 49 | 0.357 to 4.470 m, mean 3.1 m |
| 39.9° to 59.9° (4 spots) | 196 | -0.008 to 4.901 m |

- **How it is measured:** `MyPlanet.GetIntersectionWithLine(ref LineD, out Vector3D?)`, with a line from 20 m above to
  20 m below the queried point. It works on a server with no player near. The line is a single-precision one from the
  planet's corner, so a single value is good to about 1.5 cm. The in-game case `example-clusters-planned` measures it
  again in every run and writes it to the game log.
- **It is the mesh of the finest level,** not the decimated one that physics uses. Some centimetres more are possible
  there. At one site with a slope of 14.3° the physics shape lay -0.007 to 0.037 m from the mesh that
  `GetIntersectionWithLine` meets, by rays (`MyAPIGateway.Physics.CastRay`) cast once the shape was there. How dynamic
  pieces came to rest on it is in [grids](grids.md).

## Samples under a piece

- **The step depends on the planet's radius** (`GroundSamples.StepFor`). The height maps have 2048 pixels a side on
  every planet, so a small planet's relief is finer. The step is `5 m · sqrt(radius / 60 km)`, within 1 to 5 m: 5 m on
  EarthLike, Mars and Alien, 4.1 m on Triton, 3.5 m on Pertam and 2.0 m on the moons of 9.5 km.
- **Why it is that fine.** Between samples 5 m apart, ground under 10° leaves the straight line between them by 0.07 m
  in the worst 1 % of spots on EarthLike, and by 0.32 m on the Moon. The miss grows with the square of the step and
  shrinks with the radius. With its step of 2 m the Moon has 0.05 m.
- A bridge of 300 × 30 m takes 61 × 7 samples on EarthLike and 153 × 17 on the Moon.
- **There is a limit.** A side gets 10,001 samples at most (`MostPerSide`), and a piece 100,000 (`MostForOnePiece`). A
  piece over that fails with a reason before anything is sampled. Otherwise a footprint of kilometres from a mistyped
  override would hold the game thread, as the planner never splits a single piece over ticks.
- **EarthLike is rough** (measured on the test world, 60 km). Of 4000 random squares of 30 m, 48 % were over 27°. Of 200
  random places the example's `Works` could be planned at 34, its `Farm` at 26 and its `Paddock` at 8. So the director
  must expect most candidates to fail.

## The flat map of a cluster

Gaps, overlaps and the steps of a line are worked out on a flat map at the site (`MapFrame`). The planet's curve is
ignored there. What that costs with the distance from the site, and what the up at a piece's pivot does to a long piece,
is in the [design](../Design.md#42-definition-types). Ground that is higher or lower than the site adds its height
difference over the planet's radius: for 50 m that is 0.8 mm per metre on a 60 km planet and 5 mm per metre on a moon of
9.5 km.

## The planner

### The order of draws

**The order of draws is fixed,** as a recorded seed must keep its meaning. Recorded texts in the unit tests and in the
in-game case `example-clusters-planned` pin it. The comments of `ClusterRoll`, `PoolPick` and `PlanJob.Scatter` have the
order. What is easy to break or to get wrong:

- **Draws that look useless are made all the same.** The chance is drawn also at 1 and also for the anchor. The count
  and the gap are drawn also if they have only one value. A pool pick draws one number for each pool it passes through,
  also when only one entry is left.
- **Other draws are left out.** A slot whose conditions fail draws nothing, and one whose chance fails nothing more. A
  pool with nothing to draw from draws nothing. A pose is drawn only for a structure with two or more poses in a slot
  whose `Poses` isn't false, and a yaw only in a slot whose `Yaw` has two or more numbers.
- **A structure rolled alone** (`ClusterRoll.RollStructure`) draws the two seeds, its pose, and then its own slots. So
  the same seed gives its slots other rolls than they get under a theme's anchor.
- **The entries of a pool count in list order with "nothing" last.** The weights are summed as doubles. A draw that
  falls past the end through rounding gives the last entry. An entry without a `Weight` that names a pool counts with
  the sum over that pool, its `NothingWeight` last. Working that out draws nothing (`PoolPick.WeightOf`).
- **The plan has a generator of its own** (`PlanJob`), started from the plan seed. It draws the anchor's heading for
  each try. For a Scatter piece it draws, for each try, the start on the parent's middle line, the direction, the gap,
  and then the heading if it is random. For the first piece of a line at an `Offset` it draws the heading if that is
  random. For each further position of a line it draws the gap, also when the first piece at an `Offset` found no room.
- **What a failed spot drew stays drawn.** The generator is not wound back.

**"Nothing" from a pool** means one piece less. In a line it is a gap instead, as long as the last real piece rolled
before it, whether that one could be placed or not. The anchor and the first piece of a line are picked among real
entries only, at every pool level.

### Seeds

**A seed is stirred before use** (`Seeds.Mix`, the last step of MurmurHash3). What `System.Random` gives depends on its
seed in a straight line. Without the stirring, the second draw of the plan's generator moved by only 0.035 from one seed
to the next, and its third did not move at all in three digits. So seeds 1, 2 and 3 put the first scattered piece on
nearly the same spot.

### Poses and yaws

- **A turned pose is a `StructureDef` of its own** under the same key, a copy made and measured at load
  (`PoseDef.Structure`). The roll puts it into `RolledPiece.Structure`. So the plan, the spawn and the loot need to know
  nothing about poses. The registry holds the structure as built only, and so does every record of a cluster.
- **A yaw drawn from several** is in `RolledPiece.Yaw` and `PlannedPiece.Yaw`. Both are null where the slot has only one
  number. The placement's `Yaw` is then the first of its `Yaws`, and the axes of a fixed pin were worked out from that
  one. So `PlanJob.Local` takes the drawn yaw and works them out again. Whoever reads the yaw of a placed piece takes
  `piece.Yaw ?? placement.Yaw`.

### Room between pieces

- **Room is asked for twice** (`StandClear`). First with the level rectangle, before any ground is sampled, which costs
  no sample. A piece without a static grid is asked again as it lies on the slope.
- **Two pieces that both lie on the terrain** are skipped in the first check and compared as boxes in 3D in the second.
  Seen from above their leaning outlines overlap on any slope, even when the pieces only touch. That once dropped every
  second car of a row.
- **`MyOrientedBoundingBoxD.Intersects` counts touching boxes as intersecting.** So two boxes that are compared in 3D
  are each shrunk by 0.5 mm a side (`BoxShrink`).
- **Tolerances of 1 mm meet.** A lying piece may reach `MapRect.Tolerance` further from its pivot than its limits say,
  so `PieceStand.ReachOf` includes it. Without that a plan's `Radius` could come out 1 mm over its `RadiusBound`.

### Taking pieces back

When a required slot of a placed piece fails, the piece goes, with everything placed or dropped under it since. These
are the end of both lists, so no index changes (`TakeBack`).

**A line is the exception.** All its pieces are placed before their own slots. So a piece whose required slot fails is
taken out of the middle, alone with what stood under it (`TakeOut`).

- The indexes after it are renumbered. If it is the first piece of a line at an `Offset`, the next piece of the line
  then has its index, which every `Line` names already.
- **It does not bring back what it had crowded out.** A piece that was left out earlier because it stood too close to
  this one stays left out, although there is room now. So a plan can have a hole whose reason names a piece that is not
  in the plan. This is no fault.
- The first piece of a line in a ring (`Distance`) is different: with it the whole line goes.

### Reasons and the budget

- **Reasons name a structure by its key,** such as `Scrapyard/Hangar`, with its pose if it has one. Distances are given
  to the millimetre, which is the tolerance of every gap.
- **The budget is no part of the result.** The work of a job is an iterator that yields after every spot tried. `Step`
  runs it until the spots of this call have cost the budget: a spot costs its samples, and 1 if it took none. A unit
  test holds that a job stepped with 1, 7 or 64 samples gives the same plan. The same held once for 5,554 random plans
  and 250 placement jobs with poses, yaws and lines mixed, and each job took the site that a search by brute force found
  (measured, no test does it).

### Numbers that lose precision

- **`MathHelper.Pi` and `MathHelper.TwoPi` are float** and would put float error into every recorded draw. The game's
  double helpers (`MathHelper.ToRadians(double)`, `MathHelperD`) multiply in another order than `Headings.FromDegrees`
  and would move every recorded plan in its last digits. So the planner keeps its own, in radians from `Math.PI`.
- **A `Vector3D` narrows to `Vector3` silently** where a `Vector3` is expected, and loses its precision far from the
  origin.
- **`BoundingBoxD.GetCorners()` is marked obsolete** and gives a warning in the build. A piece's float box gives its
  corners with `BoundingBox.Corners`.

## A structure's Yaw

What `Yaw` on a structure means is in the wiki under [Which way it faces](../../wiki/Structures.md#which-way-it-faces).
In the code:

- **The definition keeps the angle.** `PieceMeasurer` turns the facing it has found, about that facing's up. `Up` and
  `Forward` of the definition stay null then. `OrientationSource.Override` means those two only.
- **A live copy that has lost its control** takes the facing saved with the definition. That has the turn in it already,
  so it isn't turned again. A copy that has changed in other ways too takes its grid's axes, turned by the `Yaw`, and
  the difference is reported.
- **Controls that disagree** still give their warning with a `Yaw`, as the angle counts from the first of them.

## Finding a site

A placement job draws candidate sites around a player and plans at each until it has what it needs
([design](../Design.md#52-choosing-a-site)).

### Why candidates fail

Measured with the example's and its add-on's content, three themes in all, on the test world's EarthLike, with a player
who stands still. A job had 24 candidates then and took the first site with a plan. There were two sets of places, 100
and 1000 others. Of 12,623 candidates 6 % were planned. All others failed for the ground:

| Reason | Share of the failed ones |
|---|---|
| The anchor's height variation | 96.2 % |
| The anchor's slope | 3.8 % |
| A required slot | 1 candidate |

- **Nearly every site is lost before a second piece is looked at.**
- The variation is tested first, so ground that breaks both limits counts there. By an estimate from eight points around
  the anchor, 93 % of those were too steep as well. Nearly all the rest were the Hangar's.
- **A wide anchor is the hard one.** The Hangar reaches 27 m from its pivot and allows 2 m of variation. It was the
  anchor in 458 of the 1100 jobs and found no site in 47 % of them. The other anchors reach 3 to 9 m and found none in
  12 %. By theme that was 47 % of the Paddock's jobs, which all have the Hangar, 22 % of the Farm's and 10 % of the
  Works'.
- A failed candidate costs 49 samples, mostly for eight headings on ground that no heading makes level. A planned one
  cost about 330.

### Why a job tries 96 candidates

With 24 candidates the search only stopped too early. The maintainer decided on 96 (`Director.MaxCandidatesPerJob`).
These ways were compared, with one plan a job:

| Search | Found, of 100 | Found, of 1000 | Samples a job (1000) | Most | Game thread a job |
|---|---|---|---|---|---|
| 24 candidates | 71 | 737 | 782 | 2936 | 0.42, 0.46 ms |
| 48 candidates | 81 | 845 | 1051 | 3353 | 0.58 ms |
| **96 candidates** | 90 | 903 | 1352 | 5466 | 0.68, 0.70 ms |
| 240 candidates | 95 | 953 | 1839 | 12,738 | 0.90 ms |
| Cheap look first, 24 | 71 | 737 | 353 | 1999 | 0.21, 0.22 ms |
| Cheap look first, 96 | 90 | 903 | 462 | 2148 | 0.27, 0.26 ms |
| Cheap look at all 24, then plan from the most level on | 71 | 737 | 339 | 1955 | 0.19 ms |
| Cheap look, half of them near the best, 96 | 92 to 94 | 916 to 918 | 489 to 523 | 3898 | 0.28 to 0.30 ms |
| Another theme when one finds nothing, 24 each | 93 | 955 | 1123 | 4982 | 0.60, 0.59 ms |
| Cheap look, 96, then another theme | 100 | 999 | 529 | 3506 | 0.30, 0.47 ms |

The times vary, so small differences between them mean nothing. What came of the last six ways is under [Left on
purpose](#left-on-purpose).

- **Every site found with 24 stays the same with 96,** as the candidates come in the same order.
- **What 96 costs.** Where a site was found, it took 9 candidates in the median and 90 at most, at the 100 places. A job
  took 3.2 ticks on average and 11 at most, against 2.1 and 6. Where the site checks refuse every candidate it is about
  24 ticks, at 4 a tick (`CandidatesPerTick`). Both end before the next run of the director after 60 ticks. While a job
  plans, the plans of admin commands get little or nothing of the budget. Refused candidates cost almost none of it.
- **Why not 240.** With every candidate refused it would take 60 ticks, a whole run.
- **Required slots inside each other can take far longer.** One made-up plan took 94,681 samples, 190 ticks. If such
  plans fail late, a job can repeat that 96 times, and holds the only slot meanwhile.
- **The mix of themes comes closer to the weights** with more candidates. The Paddock, whose anchor is always the
  Hangar, was drawn in 34 % of the jobs. It had 25 % of the sites with 24 candidates and 29 % with 96.
- **A job that fails costs the player 75 s** with the shipped settings. `RetryDelayTicks` is a minute, and the next
  evaluation after it comes 15 s later.

Not covered by these figures: other planets, a player who moves, content whose required slots fail often, and players,
grids or clusters in the way. What the director's updates cost is in the [design](../Design.md#11-performance-budgets).

### The best of several sites

The anchor alone decides whether a site has a plan. So much of a cluster can find no room at the first one. A placement
job therefore compares up to four sites that have a plan (`Director.PlansPerJob`). With the converted content this
lowers the share of the pieces of lines that find no room from 28 % to about 7 %. **Turning the cluster at the same
site** eight times gains less (12 %) for as many samples, so it isn't done. The figures by theme, and what the
comparison leaves as it is, are in the notes on the [director](director.md).

### Sites with the converted content

Measured with one plan a job: 1000 jobs for each of the 17 themes, five at each of 200 places, with 96 candidates and
500 samples a tick, on the test world's EarthLike with a player who stands still and nothing else built.

Of the 17,000 jobs 626 found no site, always for the ground. With the weights of the themes that is 3.3 % of the
director's jobs. The next attempt comes after about 75 s and draws a new theme.

This is how many jobs found a site when every structure with a `MaxHeightVariation` of 2 m, 100 of them, was given
another:

| Theme | 2 m, as shipped | 2.5 m | 3 m | 4 m |
| --- | --- | --- | --- | --- |
| `Warehouse`, of 1000 | 814 | 847 | 882 | 922 |
| `Hangar`, of 1000 | 815 | 848 | 888 | 930 |
| `ServiceStation`, of 1000 | 916 | 945 | 966 | 990 |
| All 17 themes, of 17,000 | 16,374 | 16,524 | 16,642 | 16,763 |

**2 m is what these buildings can take.** Their floor is 2.5 m over their bottom, and the bottom is set at least 0.5 m
under the lowest ground (`Spawn.StaticBurial`). With more variation the ground can come through the floor. 2.5 m would
need them not to be sunk at all, for 3 to 4 more sites in 100. So the maintainer decided to keep 2 m. For rougher ground
the prefabs need a deeper foundation. If they are too rare in play, their themes can get more weight.

**A line goes on after a first piece that found no ground,** if it has an `Offset`. Before that was built, 41 pieces of
track were missing in the clusters of a check, 23 of them never tried. With it 421 of 966 pieces of track stood instead
of 384, and 1950 of 2996 pipes instead of 1872 (1000 jobs of each theme, still at the first site). It isn't more, as
ground that is too uneven for one piece mostly is so for the next.

### What planning costs

Measured in the same run as the sites above, on the game thread, with one plan a job:

| | Average | Median | 99 % at most | Most |
| --- | --- | --- | --- | --- |
| The longest step of a job | | 0.18 ms | 0.65 ms | 4.2 ms |
| A whole job | 0.38 ms | | 2.0 ms | 4.3 ms |
| Ticks of a job | 2.2 | | | 13 |

- The heaviest themes average 0.87 ms (`Industrial`) and 0.83 ms (`Warehouse`) a job.
- **Since a job compares up to four sites it was not timed again.** It takes 1031 samples instead of 667 on average, and
  7237 instead of 4120 at the 99th percentile. So its total time grows and it runs over more ticks. A tick is still held
  to its 500 samples.
- **First use.** The first job after the start took 39 ms, the second 13 ms and the fourth 4 ms. The others stayed at
  1.8 ms or less. It is probably the game compiling the code at its first use. That is once for each start of the
  server, whatever the content.

## Pieces that meet the ground

Measured with throw-away cases on the test world's EarthLike. How the engine holds a dynamic piece until its ground is
there, and how it clears trees, is in [grids](grids.md).

### A dynamic piece on a tree

**A dynamic piece that is set down on a tree is thrown and loses blocks.** The slope is not the cause: trucks stood on
14.8° and broke on 0.6°. Clearing the tree ends it, and switching off damage does not.

Nine trucks (KCLang Truck #03) were set down in one world, at the same nine places in every session. Four places had no
tree in the box or within 6 m of it, on slopes of 2.2° to 14.8°. Those trucks lost nothing in any session, and moved
0.04 m at most, at 0.34 m/s at most. Five places had a tree in the box, on slopes of 0.6° to 14.4°. This is what each of
those five trucks lost in the first 300 updates, and how far it lay from its place some 100 updates later:

| What was changed | Blocks lost | Moved |
|---|---|---|
| nothing | 18 to 59 | 2.0 to 185 m |
| the world's `EnableVoxelDestruction` off | 0 | 3.7 to 113 m |
| the world's `DestructibleBlocks` off | 0 | 1.7 to 131 m |
| the grid's own `DestructibleBlocks` off for 60 updates | 0 to 11 | 0.05 to 26.3 m |
| the same for 300 updates | 0 while it was off | 8.6 to 110 m |
| tree cleared from the first update of its sector on | 28 to 104 | 2.6 to 116 m |
| the same, with 5 m around the boxes | 0 to 64 | 0.01 to 57.2 m |
| **tree cleared once its sector had its collision,** without and with 5 m around the boxes | 0 | 0.01 to 0.05 m |

- **Protection from damage only hides it.** The truck keeps its blocks and is thrown all the same. So [spawn
  protection](grids.md) is no answer to this.
- **The tree throws the truck, and the ground breaks it.** That is likely, as a grid can't break on the ground with
  `EnableVoxelDestruction` off, and there all five were thrown whole. By reading, the game never breaks blocks off
  against the sector that holds the trees (`MyGridPhysics.BreakLogicHandler`).
- **Clear once the environment sector has its collision, not as soon as it has its data.** The likely reason is that the
  collision is made one update after the data, with the tree still in it. With 5 m around the boxes a trace shows that
  order for the four trucks that broke, and the fifth got both at once and stood. Without the margin, where no trace was
  taken, the fifth broke too. So this is not shown.
- Trucks on a tree tilted by up to 175°.
- Holding a truck longer, or 0.1 m higher, does not help. It is still in the tree.
- A truck can fell the tree. A later truck at that place then finds none and stands.
- The ground under the planned place was dug 0.7 to 2.2 m deep at four of the five places when nothing was changed. So a
  piece that breaks also spoils its place for the next one.
- Each session ran once.

### A static piece that splits

**A buried static piece stays static after a split.** A test prefab was set 0.5, 0.3, 0.1 and 0.02 m into the ground, on
ground uneven by up to 0.11 m. All its parts stayed static and in place, after the engine's own split and for 400
updates after a block was removed. They did so even 0.05 to 1 m *above* the ground. From 1.5 m up they became dynamic
and fell.

### Pinned beside a parent

**A dynamic piece with a plain pin is not held for its ground** when it stands beside its parent instead of on it.
Dumpsters were pinned at the height of the terrain beside a static silo and beside a dynamic truck, ten at each. After
120 updates they had moved 0.04 to 0.41 m, and one 2.7 m, as it sank 2.2 m. Three of the 20 had tipped over. Ones that
were scattered at the same places had moved 0.04 to 0.05 m, and none had tipped over. No dumpster lost a block. The
trees were cleared first.

The planner takes the height of a plain pinned piece from its parent, not from the terrain. So on uneven ground such a
piece also floats or is buried, which no hold cures. A piece pinned with `OnGround="true"` is held for its ground like a
scattered one, and is meant for this ([wiki](../../wiki/Pools-and-slots.md#pinned-to-the-ground-beside-its-parent)). So
the engine was not changed.

### Parts that split off

**A part that splits off a held piece is not held.** The part came 1 update after its piece, in ten tries. It moved 0.06
to 2.6 m in 120 updates and turned by up to 26°. The held rest moved 0.15 m at most, and whole pieces 0.13 m.

**Holding the parts too changes nothing for the converted content.** A throw-away change put the parts back like the
grids of the piece while that waited for its ground. It was tried on the eight dynamic pieces that come apart when their
helper blocks go, and on Rusty Beeriev Plane 01, which can break as it tips over: at two places each, four times with
the change and four times without. The pieces moved and turned alike. The parts of the plane came 9.8 to 11.2 m without
the change and 10.5 to 10.7 m with it, the wheel of KCLang Truck #02 5.2 and 5.3 m at most. How long each part was held
was not looked at. So the parts roll and fall, they are not thrown.

### Many small pieces in one job

121 copies of one prefab, with block types the session had not used, came far from the timeout of 600 updates for a
piece (`Spawn.PieceTimeoutTicks`). Of wheelbarrows (30 blocks) the last was in the world at update 14, and none waited
more than 5 updates. Of Dumpster #01 (87 blocks) it was update 23 and 6 updates. A second job with the same pieces was
as fast. No piece failed. A job of many different prefabs was not tried.

## Safe zones

Safe zones are `MySafeZone` entities. A mod can find, make and remove them. `SafeZonesCheck` keeps a new cluster off
every enabled zone.

### Making and removing a zone

Both ways passed the build's analyzer and the game's compiler, and made a `MySafeZone` (run on a dedicated server):

- **`MySessionComponentSafeZones.CrateSafeZone(matrix, MySafeZoneShape, MySafeZoneAccess, players, factions, radius, enable)`,**
  public and static. The name is the game's spelling. It sets no `Size`, so a box made with it has the builder's default
  of 100 m a side.
- **A `MyObjectBuilder_SafeZone`** (`Sandbox.Common.ObjectBuilders`) with `Enabled`, `Shape`, `Radius`, `Size`,
  `PersistentFlags = InScene` and `PositionAndOrientation`, through `MyAPIGateway.Entities.RemapObjectBuilder` and
  `CreateFromObjectBuilderAndAdd`. MES does it this way. Its comment that the enums `MySafeZoneShape` and
  `MySafeZoneAccess` are not whitelisted is out of date.
- `InitInternal` clamps `Size` to 10 to 1000 m and `Radius` to 10 to 500 m (read).

**Removing** goes by `Close()`, or by `MySessionComponentSafeZones.DeleteSafeZone_Implementation(entityId)`, which only
closes the entity by its id. The zone left `SafeZones` within the call, as its `Closing()` calls `RemoveSafeZone`. It
was closed in the next tick.

**Not for a mod to call** (read, not tried): `RequestCreateSafeZone` and `RequestDeleteSafeZone` ask
`MySession.Static.IsUserAdmin` and raise a network event. `AddSafeZone` and `RemoveSafeZone` only change the component's
lookup, not the entity. `CreateSafeZone_ImplementationPlayer` needs a safe zone block.

### Finding zones

- `MySessionComponentSafeZones.SafeZones` holds every zone, enabled or not (run).
- **`GetSafeZonesInAABB(box, buffer)` gives too much and too little.** It appends what is stored in the cells that the
  box touches. The cells are 5 km wide, and each zone is stored with a box of its position ± 501 m
  (`MySafeZone.MAX_RADIUS` 500 + 1).
  - *Too much:* a box of 2 m at a zone's centre also gave other zones of the same cell, 600 to 2400 m apart. So each
    zone it gives has to be tested.
  - *Too little:* the stored box is ± 501 m whatever the zone's shape. A box zone may be 1000 m a side. Turned, it
    reaches 866 m along a world axis. A cube of 1000 m at (4400, 2000, 2000), turned 45° about Z, holds the point (5050,
    2000, 2000), and a box at that point gave no zone. The case `director-spawns` has such a zone across the edge of a
    cell.
- **So the engine asks with a box that is 400 m larger on every side** (`LookupPadding`). Tried against the game's index
  with about 400,000 candidates at the largest box, a padding of 0 missed 5253, of 300 m missed 22, and of 366 and of
  400 m none.

### Testing a zone

Run with zones of radius 100 m and boxes of 200 × 100 × 300 m, both turned, enabled and disabled:

- **`Contains(Vector3D)` is right for spheres and boxes,** 1 m inside and 1 m outside. It ignores `Enabled`. A disabled
  zone protects nothing (read, `IsActionAllowed` asks `Enabled`), so the engine asks for both.
- **`PositionComp.LocalAABB`** is `±Radius` for a sphere, whatever `Size` holds, and `±Size / 2` for a box.
- **The game's `Intersects` misses a sphere that just touches.** For a sphere zone that is
  `new BoundingSphereD(centre, Radius).Intersects`, for a box zone
  `new MyOrientedBoundingBoxD(zone.PositionComp.LocalAABB, zone.WorldMatrix).Intersects(ref sphere)`. Both were right 1
  m into a zone and 1 m off it, but compare strictly. The box's is also false for a sphere of radius 0 inside it.
- **So `SafeZonesCheck` measures the distance itself** and refuses at or under the candidate's radius. Against an
  independent calculation for 200,000 random zones and points the worst difference was 4.5e-11 m.

Not to be used:

- `PositionComp.WorldVolume` is the bounding sphere. It said true also 3 m off a box's corner.
- `Contains(BoundingSphereD, ContainmentType.Intersects)` is by the code false for a sphere wholly inside the zone. So
  it is no test of "touches".
- `Contains(BoundingBoxD)` is inverted. It returns `!Intersects` (read).

## Obstruction queries

- **`MyGamePruningStructure.GetAllEntitiesInOBB` returns the planet and its internal voxel physics too.** Filter out
  `MyPlanet`, and every `MyVoxelBase` that is not an `IMyVoxelMap`. `MyVoxelPhysics` is internal and can't be named.
- It also returns characters, floating objects and so on. Decide what blocks a spawn.
- **`MyOrientedBoundingBoxD.Transform` turns in the wrong order.** It multiplies `Orientation * rotation`, where
  `rotation * Orientation` is needed (read, and noted by LiteNPCSpawner). Set the centre and multiply the orientation by
  hand, as LiteNPCSpawner does, and look at the box with a debug draw.
- **Skip closed entities, and grids without physics** (projections), in every query for grids.

The engine asks for no box at a site. `GridsCheck` asks once for all grids in a sphere, with
`GetAllTopMostEntitiesInSphere` ([director](director.md)).

## How others place things on planets

None of the three looks at voxel edits, or sets a dynamic grid directly on the ground. The game drops ships from a
deploy altitude.

**The game's planetary encounters and economy outposts** (`MyPlanetSurfacePlacement`, read):

- `TryGetPlacementMatrix` starts from `MyPlanet.GetSurfacePlacementMatrix` and can turn the prefab by a random yaw,
  pitch and roll within the limits of its `PlanetaryInstallationSettings`.
- It takes 3 samples on a fixed circle of 15 m and one under each corner of the prefab's box. These are 7 places for a
  box that stands upright. Nothing inside the box is sampled, and there is no limit in metres.
- It refuses a corner whose ground lies more than 14.2° above or below the centre, as seen from the centre
  (`Dot > 0.245`).
- **With `AlignToSurface` on, this test refuses nothing.** The piece takes the normal of the plane through the three
  samples as its up, and the result of the slope test is not asked. Such an encounter can stand on any slope.
- Outposts are sunk by a fixed 0.25 m. It tries 8 candidates around the player and takes the first that passes.

**MES and LiteNPCSpawner** (read, with the settings each comes with):

| | MES | LiteNPCSpawner |
|---|---|---|
| Directions | 8 (4 with `AggressiveTerrainCheck` off) | 6 (3 with `AggressivePathCheck` off) |
| Distances | every 150 m from 3 to 6 km, the first that fits. Up to 168 places in one attempt | one random distance for each direction |
| Ground check | every 10 m along 8 rays, out to 30, 60 or 90 m by size class | every 10 m along 6 rays, out to 40, 70 or 100 m by size class |
| Refused | a height more than 2.5 m off the middle's | the same |

- As MES takes the first valid point from the inside out, its spawns gather at the smallest distance.
- Both check against a size class (small, medium, large), not against the prefab's footprint.
- Neither learns from a place that failed. MES finds sites because it tries more places.
- LiteNPCSpawner keeps planet-local positions in single-precision `Vector3`. At planet radii that costs millimetres to
  centimetres. Use doubles.

**What they have and the planner lacks:** voxel material, and water. MES asks the water mod for the depth at each place,
and for a place under water at every sample. The game refuses a place with a grid or a boulder in the prefab's box. It
clears the vegetation in a box around it that reaches twice the half-diagonal of the prefab's box to every side. A mod
can't call the method it uses for that (`MyPlanetEnvironmentSessionComponent.ClearEnvironmentItemsBlocking`). How the
engine clears trees is in [grids](grids.md).

## Left on purpose

- **Pieces that stand a few decimetres in the ground on steep slopes,** and on the Moon and Triton from moderate slopes
  on. The query can't see the surface detail. Accepted, as authors keep it small with `MaxSlope`.
- **Ground that players dug isn't looked at.** The [design](../Design.md#52-choosing-a-site) says why. Neither are the
  material of the ground and boulders. The director keeps clusters [off the water](../Design.md#52-choosing-a-site).
  Clusters in the water are [not built](../Design.md#12-not-built).
- **No thread of its own for planning.** The maintainer decided this with the figures under [What planning
  costs](#what-planning-costs). It would save well under a millisecond in most ticks. It would need rules for
  cancelling, for exceptions and for checking the site again.
- **No cheap look at the ground before a plan** (also decided by the maintainer). It takes five samples, the middle and
  four points at the anchor's reach, and skips a candidate when they differ by over 1.5 times the anchor's
  `MaxHeightVariation`. That skipped 86 % of the bad candidates and 0.1 % of the good ones, and cost no job its site.
  Nine samples were no better. A look over the whole cluster's circle is no use: at the same limit it skips 77 % of the
  good ones. It saves samples and finds nothing more. It becomes worth it only when samples are scarce, with larger
  content or more jobs at once. It then needs a rule of its own for an anchor without a static grid, which lies on the
  slope. None was tried.
- **No search near the best candidate so far.** Every second candidate was drawn within 100 to 1000 m of the most level
  one. With 96 candidates it finds 13 to 15 more sites of 1000, and with 24 the difference is within chance. It isn't
  worth the code.
- **No other theme when one finds no site.** With 96 candidates it would fill 96 of the 97 places of 1000 that stay
  empty. It is mostly the example's Works that steps in, which would then have 37 % of the sites, against 35 % with 96
  alone and 39 % with 24. The maintainer decided to leave it, as the next attempt draws a new theme anyway.
- **Wide buildings keep a `MaxHeightVariation` of 2 m** ([why](#sites-with-the-converted-content)).
- **The `Loose` profile of the example keeps a `MaxSlope` of 12°.** It was lowered from 15° because a truck broke on a
  slope of 14.3°. That reason was wrong, as a tree stood there. The maintainer decided to keep 12°, as it is example
  content and more slope would find hardly more sites.
- **Parts that split off a held piece are not held.** The maintainer decided to leave it, as holding them [made no
  difference](#parts-that-split-off).
- **The 100,000 samples of a piece are a constant,** no setting. It is a guard against a mistyped footprint.
- **The steps in a line of pieces stay as they are.** Pieces that sink to meet their neighbours in height were tried,
  and the maintainer dropped it.
