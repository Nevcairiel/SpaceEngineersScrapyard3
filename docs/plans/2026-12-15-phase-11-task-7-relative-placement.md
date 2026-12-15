# Phase 11 Task 7 — Measure relative placement and export XML

**Astra reviewed and re-checked the plan on 2026-12-15.**

Start from local `master` at `e9abcd0`.
The [phase contract](2026-12-14-phase-11-authoring-and-settings.md#task-7--measure-relative-placement-and-export-xml)
and [working agreement](2026-12-15-phase-11-handoff.md#working-agreement)
apply. The [Task 6 baseline](../Scrapyard-Implementation-Notes.md#phase-11-task-6-diagnostics-and-logging)
has 3,473 unit tests and 42 Torch cases across two starts.

## What an author gets

Replace just the placement in an existing slot. For the quarter-turned
wheelbarrow inside the [example hangar](../../mods/ScrapyardExample/Scrapyard/Structures.xml)
the fixed result should read like this.

```xml
<Pinned>
  <Offset x="0" y="3" z="5" />
  <Forward x="1" y="0" z="0" />
  <Up x="0" y="1" z="0" />
</Pinned>
```

The dumpster beside the hangar uses the planner's level map. The
terrain supplies its height and tilt again at the destination.

```xml
<Pinned OnGround="true" Yaw="90">
  <Offset x="-22" z="-3" />
</Pinned>
```

These are exact examples for clean inputs. Preserve the author's
slot reference, count, chance, requirements and children. A separate
change below lets authors **write** a fixed quarter turn as
`<Pinned Yaw="90"><Offset x="0" y="3" z="5" /></Pinned>`.
Always **export** both fixed axes so a roll or pitch survives.

## 1. Recover both piece frames

Keep the reusable operations in `Engine/Authoring` under the
[core scripts](../../mods/ScrapyardCore/Data/Scripts/Scrapyard).
Use pure C# 6 with System, VRageMath and Scrapyard.Engine imports.
Do the work only on request. No session state, game objects, XML
serialization dependency, logging, random draws or terrain calls.

1. Accept each resolved `PieceMeasure`, a reliable reference index in
   its original `Grids` list, that grid's current world matrix and a
   flag covering any additional static requirement in the group.
   Refuse a missing measure, bad index (including −1), null or removed
   grid (`Blocks <= 0`) or invalid transform. Identify parent or child
   and the failed check. A valid index alone cannot establish identity.
   Task 8 owns matching, freshness and the full mechanical group.
2. Follow `Game/Spawning/PieceBuilder`. For a built prefab use
   `PrefabIndex[Reference]`. The first largest `CubeBlocks.Count` after
   processing wins. This includes unknown blocks still in the builder.
   `GridMeasure.Blocks` counts known survivors. Empty grids can disappear
   from the built list.
   `SourceGrid` supplies orientation and can differ. Use the resulting
   `GridMeasure.ToPiece` once. It already includes the piece orientation,
   footprint and pivot chosen by `PieceMeasurer`.
3. Validate all 16 components before inversion. Require finite values,
   affine last column (0, 0, 0, 1), unit axes, perpendicular pairs and
   `Right = Forward × Up`. Allow up to 1e−5 absolute error in unit lengths,
   dot products and the cross product's vector error. Reject reflection,
   shear or scale beyond tolerance. Remove only accepted basis drift by
   normalizing Up, subtracting its component from Forward and normalizing
   the remainder. Rebuild the right-handed basis. Check results for
   non-finite values and degeneracy after arithmetic too.
4. Use double precision. The installed VRage.Math `MatrixD` stores
   translation in row four and Forward as minus row three. The spawn
   equation is `gridWorld = ToPiece * pieceWorld`. Recover
   `pieceWorld = inverse(ToPiece) * gridWorld`. Test with non-commuting
   rotations and off-centre origins. Use rigid rotation inverses and
   subtract nearby translations before rotating to limit cancellation.

Return a small typed placement (mode, offset and either axes or yaw)
plus any ground limitation, or a specific failure without placement.
The formatter returns one complete element or an error without text.
Keep the result independent of commands so Tasks 9 and 11 can reuse
it. A failure never produces a substitute mode or a partial element.

## 2. Fixed placement

Reject a child if its measure has static grids or if the caller reports
any static grid or required static placement. Explain that this child
needs ground placement. A static parent is fine. Gravity is optional.

Compute `local = childWorld * inverse(parentWorld)`. Express the pivot
difference, child Forward and child Up along the parent's Right, Up
and Backward (−Forward). Apply no translation to directions. Keep all
three offset components. A vertical Forward is valid here. Measure
each child relative to its immediate parent, including a truck's own
roof load. Leave composition up to `PlanJob.PinPlain`.

Check the exported rotation using the same Up-first convention as
`PlanJob.Local`. `MatrixD.CreateWorld` alone would preserve Forward
when the two directions are slightly out of square. Keep the existing
planner, overlap checks and order of operations unchanged.

## 3. Ground placement

`PinToGround` adds `Headings.Turn((x,z), parent.Heading)` to the
parent's spot and adds the clockwise yaw to its heading. Invert this
relationship in one level plane. Dropping Y from a fixed measurement
would let the parent's pitch change the distance across the ground.

**Inputs.** Supply the plane origin O, its unit up N and, for each
standing piece, a point P on its projection line and the local unit
vertical U pointing away from the planet. Require a common, identified
map and compatible verticals. Task 8 supplies this context from the
world. A slope normal is a piece axis and cannot replace gravity.
Keep these two uses explicit in the result.

- **Known map.** With a reliable site plane and standing displacement,
  undo `PieceStand.At` by taking `P = pivot − piece.Up * lift` where
  `lift = Bottom − Box.Min.Y`. Use the vertical at that ground point.
  An independently known point on the same line works too. A static
  piece moves along that line. A tilted dynamic piece can move sideways.
  For a known fixed parent under a standing ancestor, recover the
  ancestor's map pose first. Express the parent relative to that
  ancestor with the fixed calculation. Use that accumulated local XZ
  and local Forward XZ, falling back to local Up XZ strictly below
  `PlanJob.NoHeadingLength`, exactly as in `PinPlain`. Rotate the offset
  by the ancestor heading and add the relative turn. Never use a
  fixed parent's world tilt to guess its standing ancestor.
- **Current pivots.** For live authoring with no original standing
  data, define a new level map at the surface under the current parent.
  Use both current pivots and their local verticals on that same body.
  Return a visible qualification for the caller, for example
  “Measured current pivots. Terrain will set height and tilt again.”
  This measures a new layout. A moved piece, a lifted dynamic pivot
  or a fixed parent can differ from an old plan. `ClusterRecord` retains
  site and centre but lacks individual spots, headings, ancestry and
  lift. Never silently substitute this path for invalid known inputs.

**Calculation.** For standing pieces or current pivots, express each
point and direction in the common plane. With `d = dot(U,N)` and
`v = P − O`, compute the following in world axes relative to O.

```text
Q = v − U * dot(v,N) / d
F = piece.Forward − U * dot(piece.Forward,U)
H = normalize(F − U * dot(F,N) / d)
```

`Q` intersects the vertical with the plane. Projecting Forward back
along U removes both the slope adjustment and the change of vertical
on a curved planet. This inverts the parallel or radial projection used
by the planner to the precision of the supplied samples. The installed
`MyPlanet.GetClosestSurfacePointGlobal` passes a float local position
into the surface query. Keep the error of those samples separate from
the XML round trip.

Take `R = Hparent × N` and `D = Qchild − Qparent`. Export
`x = dot(D,R)` and `z = −dot(D,Hparent)`. Convert the child direction
`(dot(Hchild,R), −dot(Hchild,Hparent))` with `Headings.Of` to degrees
in [0, 360). A right turn is 90°, a left turn 270°. Canonicalize
a float rounded to 360 as zero. Never export height or either axis.

Fail with a reason for missing gravity, mixed maps, unsupported
projection, non-finite data, invalid unit vectors, `d <= 0.05` or
projected Forward shorter than `PlanJob.NoHeadingLength`. The local
Up fallback above belongs only to a known fixed chain. No arbitrary
north or last heading. Cover both sides of each threshold.

## 4. Write XML the loader can read

- Convert to the existing float fields only at the boundary. Reject
  overflow, non-finite results and offsets that lose more than 1 mm
  per component when stored. Compare normalized axes after the reader
  and planner's corrections to within 1e−5 in vector length difference,
  and heading by the shortest arc within 1e−5 radians. Exercise both
  success and refusal near the precision boundary. Use the actual
  `ValueParser` vector and direction checks and `Fields.Yaw` rules.
- A fixed piece can itself be the parent of a ground pin. Where the
  standing ancestor is known, compare its accumulated map heading
  before and after the reader's float conversion and `PlanJob.Local`.
  Reject a change of heading beyond the same angular tolerance even
  if both vectors individually pass. Explain that the nearly vertical
  orientation would turn dependent placements. Without that ancestry
  the fixed result guarantees only the immediate local pose.
- Format invariant decimal numbers with a dot. Start from a float
  round-trip representation, expand any exponent by moving the decimal
  point, remove redundant fractional zeros and print signed zero as 0.
  `ValueParser.Number` accepts a sign and decimal point but no exponent,
  whitespace or grouping. Verify that parsing each token as the reader
  does recovers the float. Test the .NET Framework runtime too. Never
  round arbitrary rotations to six places for export.
- Write the two exact shapes above, LF between lines, two spaces inside,
  no trailing newline, declaration, wrapper, id, label or comment.
  All variable XML values here are checked numbers. Keep the typed
  result for batch export. Leave escaping of future slot ids to Task 11.
  Exercise repeated calls, changing cultures, tiny numbers, negative
  zero, angle wrap, invalid axes, extreme values and failure after success.

## 5. Allow fixed Yaw as requested

Include this in Task 7 because the loader can expand the shorthand
before the planner sees the placement. Keep the two changes separately
testable.

1. In `DefinitionBuilder.Slots.Pinned` keep reading `OnGround` first.
   With false or omitted, require the full XYZ offset. If `Yaw` is
   present, reject either or both explicit axes even with `Yaw="0"`.
   Use `Fields.Yaw` (−360 through 360 inclusive). Keep `HasYaw` and
   the authored value for inspection. Derive local Up and Forward once.
   With no yaw retain `ValueParser.Directions` and omitted rotation.
   Preserve ground yaw, optional/ignored height and its axis rejection.
2. Extract the existing prefab conversion from `DefinitionBuilder.AddStructure`
   without changing the arithmetic. Use local Up (0,1,0) and normalized
   (sin θ,0,−cos θ) with the existing six-place rounding and zero handling.
   Keep the prefab's authored flags and diagnostics. Fixed placement
   uses the resulting axes directly in the parent frame. Apply no second
   turn. Retain all slot, pool, profile and static-target validation.
3. Make `Inspection.PlacementText` report explicit fixed yaw, including
   zero, with the proper source. Distinguish derived axes from authored
   axes. Retain existing text for old valid placements. Update the
   `PinnedPlacement.Yaw` comment, pinned fields and direction help
   in `ContentSchema.Placements`.
   Explain the two frames and exclusions in the design and
   [editor guide](../Content-XML.md). Regenerate both XSDs with
   `dotnet run --project projects/ContentSchema -- --write`, inspect
   the diff and run `--check`. Conditional conflicts still belong to
   the loader. Leave the shipped example XML and recorded plans alone.
4. Replace `YawOnAPlainPinnedSlotIsAnError`. Cover omitted/false,
   ±90, ±360, fractional and explicit zero, malformed and out-of-range
   numbers, each conflict, missing Y, malformed OnGround, and unchanged
   ground behaviour. Exercise structure and inline prefab yaw, shared
   field rules, source reports and static descendants through pools.
   Compare a fixed shorthand with equivalent explicit vectors on a
   tilted parent, including a nested child. Check that the generated
   help no longer limits yaw to ground placement.

## 6. Prove the round trip

**Unit tests.** Start with independent expected axes and centimetre-
scale offsets, then use measured synthetic prefabs and the real content
loader and planner. Include omitted rotation, quarter turns both ways,
roll, pitch, vertical forward, a rotated parent, three levels, shifted
pivot, footprint and orientation overrides, differing orientation and
spawn grids, ties and removed grids. Repeat near the origin and translated
by 1e8 m. Check representative points as well as origins and axes.
Reject NaN, infinity, non-affine, reflected, collapsed, nearly parallel,
scaled and sheared frames and an additional static requirement on an
otherwise dynamic child. Test a valid static parent in both modes.

Use `FakeTerrain` on flat ground, a slope and a sphere. Vary parent
heading and height, local gravity, lift, nested fixed parents and the
vertical-forward threshold. Include local Up along −Z and a unit
Forward with X = 0.0499999999, Y positive and Z = 0. Reading the
axes can push X across 0.05 and turn a ground descendant by 90°.
Test refusal with a known standing frame, stable cases to either
side, and valid straight-up fixed export. Exercise both map inputs.
In known cases
supply the site plane, world poses, verticals and standing lift only.
Keep the original slot, `Spot` and `Heading` on the assertion side.
In current-pivot cases compare against independently constructed map
intersections and assert the qualification, including a case where
the old offset is measurably different. Confirm that terrain can
change the height or refuse a placement. A measured element promises
no clearance, support or spawn success.

**Read and replan.** Replace only the placement in a private in-memory
copy of a valid slot. Run the normal XML reader, resolution, prefab
validation and planning again with the same terrain, site and seed.
Require the intended slot and descendants to survive. Compare fixed
local translation and basis, then the world poses before physics.
Compare ground XZ and wrapped heading, then the standing outcome on
unchanged terrain. Use the precision limits in §4 for example-scale
cases and account separately for accumulated errors in nested chains.
Check identical bytes for identical inputs. Keep the existing valid
content snapshots, old report fixtures and seeded plan expectations.

**Dedicated integration.** `Planning/ExampleContent` in the unit
project supplies substitute grids. Add a first-session Torch case in
`ScrapyardTests`, registered in `GameTestList` and
[InGameCases.txt](../../tools/InGameCases.txt). Follow `ClusterPlansTest`
and `PrefabMeasuresTest` for real definitions and bounded work. Use
a private content load with an in-memory file overlay. Keep the session
registry and world intact. Use `PieceBuilder` to verify the reference
mapping, form the reference grid world as `ReferenceToPiece * planned.World`
and recover through the measured grid at the original index. This checks
planned transforms before simulation. It does not exercise a live pick.

- Cover the hangar pivot (0,0,−1.25), truck (−4,3,5), quarter-turned
  wheelbarrow (0,3,5) and truck's roof load (0,3.5,−3.25). Compare the
  fixed yaw alternative too. Use [Farm job 1](../../mods/ScrapyardTests/Expected/ClusterPlans.txt),
  seed 110 in direction (−0.752,0.245,−0.036) as in `ClusterPlansTest`.
  Require the optional dumpster, then check (−22,−3) and 90° through ground
  export. Use controlled terrain for tight checks with real prefabs.
  On the actual planet record the surface error separately and bound
  map position differences to 2 cm at the chosen site. Investigate
  larger differences before changing the bound.
- In scratch copies show that reversed multiplication, substituting
  `SourceGrid`, reversing yaw, dropping Y after a fixed inverse and
  allowing a yaw/axis conflict each break a targeted test. Compare old
  valid content and diagnostics against `e9abcd0`. Account for intentional
  changes to formerly invalid fixed yaw and its help text.

**Delivery.** After plan approval and commit, run focused tests, the
schema checks, builds with analyzers, all units and the full two-start
`tools/Run-Tests.ps1 -TimeoutSeconds 590` on `SY-Torch-DevServer` only.
Keep the tree frozen during the suite. Save hashes, output, run id,
results, NEXT and final pass markers and both matching logs under
`..\SY-Phase11-Work\Task7`. Inspect both logs for unexpected errors.
Document findings, limits, design and handoff. Get a fresh independent
result review and approval before separate code and documentation
commits. No Workshop update or player test is needed for this step.

Task 8 owns live identification, selection, terrain context and support
detection. Task 9 owns chat, permissions at delivery and clipboard.
Drawing starts in Task 10, batch slots in Task 11 and the handheld item
in Task 12. No changes here to those systems, saves or the probes.
