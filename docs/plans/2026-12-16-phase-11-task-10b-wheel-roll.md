# Phase 11 Task 10b — Keep wheel roll out of the placement pivot

**Approved by Hendrik · 2026-12-16.** Astra passed the final revision
after Fable's recheck. Baseline `18e4dc7` on `master`.
[Phase scope](2026-12-14-phase-11-authoring-and-settings.md#task-10b--wheel-roll-and-placement)
· [Task 10a results](2026-12-16-phase-11-task-10a-results.md)
· [Working agreement](2026-12-15-phase-11-handoff.md#working-agreement)

## 1. Author outcome and decision

An author saves a rover, drives onto a platform and measures it.
If only the wheels' roll angles differ, a fresh fixed pin must place
the saved chassis exactly where the author measured it. The same
applies when the rover is From and a load is measured in its bed.
A manual build needs neither a structure ID nor a previous Scrapyard
spawn.

For ground pins, save and measure at the same parked pose. A different
wheel angle in the file can still move a vehicle along a slope. This
task also corrects the drift from an authored vertical pivot offset
when measuring a new ground pin, including on builds without wheels.

**Proposed change.** Use a cylinder based on the wheel's occupied
cells to find the default pivot, in both live and prefab measurement.
It gives Hendrik's zero-roll dimensions for a stock wheel aligned
with the piece axes and works continuously as the axle turns or tilts.
Compare both approaches in scratch first. Keep the existing boxes for
reserving space, checking terrain and drawing the build. They can still
show a turned wheel's corners.

Wheel spin, steering, axle tilt and suspension travel are separate.
Only spin about an unchanged axle at an unchanged hub disappears from
the calculation. The game still receives the saved transforms. A pin
cannot promise tyre contact, correct suspension compression or prevent
a bounce. Task 10a's tracked replay reproduced the chassis but still
showed a 41 mm tyre overlap and a 58 mm rise.

### What the saved rover predicts

I recomputed the default pivot on both sides using the four stationary
captures from Task 10a. These rows use the earlier parked blueprint A
with each later measurement. Positive means the chassis is higher.

| Stop | Current height error | Zero-roll box | Cell cylinder | Cylinder horizontal error |
| --- | ---: | ---: | ---: | ---: |
| First drive | −227.2 mm | +7.1 mm | +7.1 mm | 0.05 mm |
| Second drive | −263.4 mm | −3.5 mm | −3.5 mm | 0.04 mm |
| Last stop B | −280.1 mm | +6.5 mm | +6.5 mm | 0.10 mm |

Both alternatives also predict under 0.001 mm displacement on the
three spin-only edits. These are offline estimates in the original
deck axes. They use the unchanged body, four actual hub offsets and
axles, and the original pin rotation. They predict the effect of
**regenerating** each pin. The production loader and physics have yet
to verify them. See `..\SY-Phase11-Work\Task10b\Planning\Estimate.py`
and `Estimate.txt`. Run with Python, NumPy and the adjacent Task 10a
evidence. The decision must also hold on less convenient axle angles.

## 2. Compare the geometry before changing the core

Use the established piece axes after orientation selection. Work
relative to the piece, independent of gravity, the deck normal and
the selected command mode. For each eligible wheel transform its
occupied-cell centre and its block Up direction through the grid into
those axes. Call the centre `h` and the unit axle `a`. Take radius `r`
as `0.5 × min(Size.X, Size.Z) × cell metres` and half-width `w` as
`0.5 × Size.Y × cell metres`. The cylinder stays inside a rectangular
wheel's cell box. Use the same radius for the scratch square comparison.
The hub can be several cells from the grid origin. The wheel's
local Forward can rotate freely.

Compare these half-extents along each unit piece axis `d`.

| Candidate | Extent |
| --- | --- |
| Existing cell box | Project the actual eight corners. Keep this as the control. |
| Zero-roll box | Project piece Up into the wheel plane and normalize to get `v`. Use projected piece Forward near a vertical axle. Let `u = a × v`. Use `w abs(a·d) + r (abs(u·d) + abs(v·d))`. |
| Cell cylinder | Use `w abs(a·d) + r length(a × d)`. No choice of a zero direction is necessary. |

For the box comparison fix the fallback before testing, at projected
Up length below 0.000001. Sweep through that boundary from different
directions. Include a vertical axle with a diagonal approach. Check
continuity as well as roll invariance. Compare the cylinder against
independently sampled rim points on both end faces. The wheel's
centre contributes `h·d` to both ends of each interval. Union all the
intervals with the actual bounds of the remaining blocks before
taking the bottom centre. Account for all three axes and changes in
which wheel or body block sets each extreme.

The small 3×3 has a 750 mm cell radius and approximately 670 mm
collision radius. The 80 mm difference cancels in a matched wheel-led
fixed placement. Neither the measured collision radius nor a live-only
model bound is a common input to both paths. Keep the nominal 750 mm.
Prototype a zero-roll box only for comparison. If the cylinder fails
the checks below, bring back the counterexample before changing policy.

## 3. Shared implementation

1. **Identify wheels in Engine.** Use the existing `BlockData` after
   processing. Require `Known && Type == "Wheel"`, positive dimensions
   and valid orientation. [GameData.Block](../../mods/ScrapyardCore/Data/Scripts/Scrapyard/Game/Prefabs/GameData.cs)
   reads the builder type and resolves the definition for size.
   [GridSnapshot.ReadBlock](../../mods/ScrapyardCore/Data/Scripts/Scrapyard/Game/Authoring/GridSnapshot.cs)
   reads the resolved definition type and size. Verify parity. No new
   adapter flag, subtype list, mod provenance or equal-diameter test.
   A friction-only override can change `IsBaseGame` in just one world.
   Gating on it could move even a matched 45° small 3×3 by 311 mm.

   Include modded, overridden, mirrored, off-road, standalone and
   airborne wheels, even if they never touch the ground. Keep ordinary
   corners for suspensions, rotor tops, other block types and unusable
   axes. Retain existing handling of missing, invalid and removed blocks.
   No wheel count cap on the pivot.
2. **Reuse the projection.** Extract the axis/extent calculation from
   [SupportEnvelope.Tyre](../../mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/Authoring/SupportEnvelope.cs)
   into pure C# 6 Engine geometry. Keep support's existing eligibility,
   model expansion, non-unit projection directions, margin and ray
   budgets. The placement caller supplies cell dimensions only. No
   model loading, extra world reads, per-wheel sampling or allocations
   in production.
3. **Choose the pivot once.** Both paths meet in
   [PieceMeasurer.SetBoxesAndFrame](../../mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/Prefabs/PieceMeasurer.cs).
   While visiting surviving blocks, retain the current corner union
   and accumulate a second union for the pivot. Share the corner work
   for ordinary blocks. A lower belly, gear, connector or wingtip
   still sets the bottom. Use doubles through the pivot calculation.
   Follow the existing path exactly when no wheel qualifies. Never
   edit a builder, grid matrix, block orientation or suspension.
4. **Rebase consistently.** Let `B` and `P` be the bottom centres of
   the full union and pivot union. Keep just the vector `D = P − B`
   in piece axes as internal data on `PieceMeasure` for gravity sampling,
   even with a footprint. Default it to zero and keep it out of saved
   and wire data. Ground measurement reads the existing effective box.
   Without a footprint override, keep the full corner union as the
   effective box. With an override, place its authored limits relative
   to `P` and use its bottom centre. Apply the authored `Pivot` offset
   last in either case. Subtract the final pivot once from every
   `ToPiece` translation and every piece-space box, including each
   surviving grid's box. Keep grid-local `LocalBox` unchanged. The
   pivot can now sit above the lowest occupied-cell corner by design.
   Fixed pins, XML export, planning and spawning need no second shift.
5. **Keep the reference rules.** Live and live `as` use the shared
   calculation with the existing overrides. Tracked structures recover
   their loaded frame. Embedded parts retain their existing handling.
   Keep the static measurement reference, orientation selection,
   processed membership and Keen's spawn reference independent. Test
   an unloaded wheel on a separate group of a static structure.
   Spin invariance assumes an unchanged piece orientation and unchanged
   non-wheel geometry. If the reference itself is a loose wheel or
   other blocks rotate with the wheel, their real transforms still count.

   The axle estimate assumes a centred wheel dummy. With eccentricity
   `e` perpendicular to the axle, the cell centre can move up to `2e`
   between rolls. State this limit for modded wheels. A rotor-built
   wheel or blocks attached to a spinning top can still move the pivot.

### Preserve live contact detection

[SelectionService](../../mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/Authoring/SelectionService.cs)
passes the actual group to `Support.Read`. Preserve the old gravity
sample point too. Subtract the world-rotated vector `D` from the
recovered child pivot for that one query. Both default pivots receive
the same authored offsets. This recovers the previous point even with
overrides or a tracked frame. Keep the zero path exact.

Keep live `IMyWheel` detection and `RoundWheels` separate. Only the
existing stock, equal-X/Z wheels qualify for round terrain clearance.
Custom wheels retain their cell and model bounds. The pivot cylinder
proves nothing about collision. Preserve the 24 positions, 72 casts,
eight-wheel survey limit and thinning above 128 blocks. Gaps such as
a twin tyre with an open centre can still require an explicit mode.

### Account for the effective box when measuring a ground pin

[PieceStand](../../mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/Planning/PieceStand.cs)
adds `standing.Bottom − Box.Min.Y` along the piece's Up. On a slope
that lift has a sideways component. Projecting the lifted pivot and
applying the same lift again on replay moves the chassis.

For current layouts in [GroundMap](../../mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/Authoring/GroundMap.cs),
use the same rule for From and Measured independently. Read the signed
lift from each pose's effective box, including when there are no wheels.

```text
lift  = −pose.Measure.Box.Min.Y
point = world.Translation − world.Up × lift
```

With full bounds this removes `D.Y + Pivot.Y`. With a `Footprint` it
removes just `Pivot.Y`, zero by default. These identities explain the
result. The calculation needs no override lookup, separately stored
lift or clamping. For a zero standing bottom it inverts the entire
lift. Correcting authored pivots is intentional. In Fable's scratch
test a 0.5 m vertical offset on one side of a 10° slope caused 88.2 mm
of drift before this change and 0.0 mm afterwards.

Share the point calculation between the planet and surface lookup in
[SelectionWorld.Map](../../mods/ScrapyardCore/Data/Scripts/Scrapyard/Game/Authoring/SelectionWorld.cs)
and current projection, including the radial vertical. Start each
calculation from the original pose so the adjustment applies once.
Cover both `SelectionService` and `MeasuredPin.Ground`. Preserve
heading calculation, `CurrentNote` and the wire contract. Leave
`GroundMap.Standing` with its supplied lifts and ancestor handling,
and leave fixed pins on the actual pivot.

Current measurement cannot recover a prior stand's terrain fit, ground
offset, burial or fixed ancestry. A shifted XZ centre can change terrain
samples and descendants. Record these effects separately.

**Different saved and live rolls.** A plain live measurement cannot
know the saved wheel angle. The full box used at spawn can still lift
the vehicle by a different amount. In the 0° versus 45° fixture with
one wheel-led vehicle and no overrides, the displacement along a plane
is `radius × (√2 − 1) × tan(slope)`. A small 3×3 moves 54.8 mm at 10°
and 144.9 mm at 25°, the same as before Task 10b. This limit applies
to ground pins. Ground contact improvements remain in Task 13.

### Explain the footprint exception to authors

A `Footprint` is written relative to the default pivot. Its bottom moves
with `P`. After rebasing, `Box.Min.Y = −Pivot.Y` (zero by default).
On a level site with the same samples the chassis therefore drops by
`D.Y` compared with the old placement. A small 3×3 at 45° with
`Footprint.Min.Y = 0` goes from a hub height of 1,061 mm to 750 mm.
A +100 mm minimum used to reduce hover would now put the hub at 650 mm,
below the roughly 670 mm needed for that tyre.

Check rectangular modded wheels even at zero roll. With its five-cell
side vertical, a small 5×1×3 has a 1,250 mm half-height. Its pivot
radius uses the shorter side, 750 mm. A zero-minimum footprint lowers
the hub by 500 mm in this case. Without the override the full box keeps
the original height on the same flat site. Check for buried tyres or
body blocks. These are geometry predictions before physics.

Keep `MeasuredBox` as the real cell bounds and `Box` as the effective
footprint. At a given chassis pose the full boxes must recover every
original world corner. Retain the parent overlap exemption, spacing
and burial rules. A turned square can still affect reserved space.
Recheck old pins and overrides on either side of a wheel-bearing frame,
especially positive footprint minima. Also recheck ground pins with
vertical pivot offsets on slopes, even without wheels. Remeasure
affected pins and review overrides manually. No silent migration or
edits to shipped content. Update the design, author guidance, notes and
handoff. Reuse this measurement in Tasks 11 and 12. No new HUD field,
collision warning, command, network message, XML option or dependency.

## 4. Evidence required before approval of the result

1. **Fail first.** Use the actual loader, `SelectionService`, pin XML
   and planner in permanent tests. Reproduce the old signed 311, 518
   and 1,553 mm errors. Keep the old values in a reference calculation.
   Repeat matching poses and both crossing directions, 20° to 50°
   and 20° to −10°, on both sides, with yawed and tilted parents.
   Test a wheel as a lateral extreme, unequal angles, steering,
   camber, a lower belly, wheel removal, custom wheels and a moving
   parent and child. Include a wheel that sets the default bottom
   with an asymmetric `Footprint` and a nonzero `Pivot` together,
   using that vehicle as From and as the measured child. Keep spin-only
   and suspension-only cases separate.
2. **Acceptance.** For a pure spin change with a fixed chassis and
   fixed hub axes and positions, the unrounded pivot and chassis
   transform must agree within 0.01 mm at the fixture scale.
   For regenerated fixed pins require at most 1 mm displacement of
   each marked chassis point at arrival relative to the parent. When
   the rover is From, score the load relative to the marked chassis.
   Record any shared lift of the ground-standing rover and load
   separately. Report unchanged old XML as an upgrade comparison
   outside that 1 mm limit. Check orientation and
   physical wheel roll separately. A matched pair must still recover
   its pose. For a changed hub or axle compare with an independent
   prediction and report the remaining displacement. Require under
   10 mm chassis displacement for the three saved rover comparisons
   above and their reverses. This limit applies to these chassis
   comparisons only. Preserve support results. For builds without
   wheels the only intended change is current ground measurement
   with a vertical pivot offset.
3. **Definition parity.** Exercise both adapters with stock and new
   modded wheels, a stock override present on just one side with the
   same size and type, and a 5×1×3 top. Require the same spin and
   matched-pair tolerances as above. Include a rigid Wheel, an
   ordinary suspension, a rotor top and a wheel-named decoration.
   Verify the exact type distinction, removed and missing definitions
   and the separate custom-wheel clearance path. Demonstrate the
   eccentricity limit with a 10 mm offset and a half turn.
4. **Other contacts.** Repeat the 4,000 seeded geometry cases with
   tilted and inverted builds, rotated subgrids and arbitrary axles.
   Compare the pivot, all eight real corners per block against the
   rebased bounds, and the lowest point on a flat stand without
   overrides. Fable's scratch geometry check did not run the survey.
   See `..\SY-Phase11-Work\Task10b\FablePlanReview\ReviewProbe.cs`
   and the slope output in `probe.txt`. The follow-up probe and
   `out2.txt` are in `..\SY-Phase11-Work\Task10b\FablePlanRecheck`.
   Its `-MinY` rows cover the revised rule. The `plan` rows cover
   the earlier wheel-only correction.

   Compare the production survey against `18e4dc7` on identical
   recorded inputs, then replay representative scenes in game.
   Include a lower belly, gear, connector, wingtip, airborne wheel,
   side and roof poses, mixed grid and terrain, and a custom tyre.
   For frozen inputs require the original gravity query point exactly
   without wheels. With wheels allow at most 0.001 mm of 3D error at
   the fixture scale, including overrides and tracked frames. Fable's
   largest rounding difference was 0.000000143 mm. Require identical
   contacts, cast counts, mode, supporting-grid evidence, ambiguity
   and refusal reason. Reject lost contacts and false unique IDs.
   Include explicit fixed without gravity.
5. **Standing and overrides.** On matched 0° and 45° rolls, test
   small and large 3×3 wheels on 0°, 5°, 10° and 25° planes as
   parent, child and both. Use different lifts so errors cannot cancel.
   With zero standing bottom require at most 1 mm displacement of
   the marked chassis points after current ground export, reload and
   replan. Include a vertical `Pivot` of +0.5 m and −0.5 m on one
   side at a time, with and without wheels and with and without a
   `Footprint`. Reproduce the old 88.2 mm error at 10° first.
   Exercise both entry points, the planet origin, note and wire round
   trip. Compare known standing lifts, nonzero ground offsets, fixed
   ancestry and nested pins to baseline. Isolate the intentional
   change in current ground measurements from the unchanged standing
   and fixed paths.

   Separately mismatch 0° saved and 45° live, then reverse them.
   Vary just one side at a time on 10° and 25° planes with full
   bounds, zero offsets and 3×3 wheels on both grid sizes. Follow
   the probe's `Trip` setup. Stand both saved pieces, measure the
   live rolls at those same chassis poses, then replay the new pin
   with the saved pair at the original parent site. Compare the
   child's direction and distance along the slope with `18e4dc7`.
   Require agreement with the baseline and geometric prediction to
   1 mm, including the reversal of direction. For a large 3×3 expect
   273.9 mm at 10° and 724.3 mm at 25°. Keep these cases separate
   from the matched and fixed-pin displacement limits.

   Test zero and +100 mm footprint minima with rolled wheels, alone
   and with nonzero `Pivot`, on either side. Require the predicted
   height change and unchanged override dimensions. Repeat with the
   5×1×3 top at 0° and its long side vertical. Check hub heights of
   1,250 mm without a footprint and 750 or 650 mm with the respective
   minima on level ground. Also test asymmetric limits, preview
   corners, reports, `PlanExtent`, sibling spacing, static burial and
   small-grid burial refusals.
6. **Content check.** Compare all example measures, generated pins,
   spacing and deterministic plans against `18e4dc7`. Include Rail
   Bridge 1A, Combine Harvester, Excavator and the hangar truck with
   suspensions but no wheel tops. Check resolved types and sizes on
   both live and stored grids. Fable's prototype exposed new public
   fields in three [CompleteContentTests](../../projects/ScrapyardUnitTests/Content/CompleteContentTests.cs)
   comparisons. Keep `D` internal and test it through gravity sampling.
   Preserve the public-field checks. Explain each changed expected
   value before updating tests. Do not edit shipped content without
   approval.
7. **Physical replay.** Under `..\SY-Phase11-Work\Task10b` use private
   copies of Task 10a's captures and disposable test add-ons. Rebuild
   the original live groups from the marked grids, transforms and
   hub mapping. Generate fresh pins through the changed service for
   all 23 stock pairs and the tracked/live repeat series. Preserve
   unmatched inputs, including the fresh file. Retain the old XML
   separately for an upgrade comparison. Repeat the three wheel
   sizes, the tilted deck and the low-floor checks. Use three fresh
   runs per scored case, one pair at a time per site. Record planned,
   arrival, attachment, first free step and 600-tick traces. Compare
   the same support modes, body motion, loss of contact, damage and
   settling criteria as 10a. Include the tracked second-drive jump
   control. Stop and explain new failures, damage or ejections.
   A new manual build is only needed if the saved evidence proves
   insufficient to reproduce an author case.
8. **Regression and review.** In scratch undo normalization on each
   path independently, omit an airborne wheel, rotate a real builder
   and substitute the smaller pivot bounds for the reserved box.
   Also restore a base-game pivot gate, drop a lower non-wheel cell,
   admit a custom tyre to round clearance, omit each ground lift in
   turn, substitute the wheel-only lift, clamp a negative lift and
   double-count a known standing lift. Each must fail a targeted
   check. Run the clean build, both schema
   checks and two-start suite per the working agreement. Preserve
   hashes, raw traces, exact pins, run IDs and matching logs outside
   the checkout. Obtain a fresh Astra result review and Hendrik's
   approval before committing implementation and documentation.
   Leave Workshop and the player server untouched.
