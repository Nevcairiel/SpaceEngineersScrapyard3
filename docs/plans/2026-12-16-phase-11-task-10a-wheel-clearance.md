# Phase 11 Task 10a — Wheel clearance and fixed pins

**Approved by Hendrik · 2026-12-16.** Astra passed the revisions
following Fable's feasibility review. Baseline `30535df` on `master`.
[Phase scope](2026-12-14-phase-11-authoring-and-settings.md#task-10a--investigate-wheel-clearance-on-fixed-pins)
· [Working agreement](2026-12-15-phase-11-handoff.md#working-agreement)

## 1. Decisions this investigation must support

An author builds a deck in creative, parks a rover, measures it and
saves it as a separate prefab. Will that pin put the tyres on the deck
when the pair spawns elsewhere? Does it matter if the author saved the
rover earlier, drove it into position or measured a tracked copy?
Separately, can we warn when a planned child intersects its parent
without flagging a truck that fits inside a hangar?

Deliver a reproducible experiment, results and an author recommendation
before Task 11. Keep the current pivot, planner, validation, spawn,
support rules, previews, commands, XML and example content unchanged.
Use disposable test content and instrumented copies outside the checkout.
Any production change needs a separate plan and decision. A negative
result is useful if it identifies where the evidence runs out.

## 2. Establish what moves

### Evidence to reproduce

- [Task 8a](../Scrapyard-Implementation-Notes.md#phase-11-task-8a-static-measurement-references)
  held the axle fixed in a synthetic small 3×3 example. For a square
  with half-side `a`, its downward reach in the wheel plane is
  `a (|cos θ| + |sin θ|)`. From 0° to 45° the increase is
  `a (√2 − 1)`. With `a = 0.75 m` this is 311 mm. The station cart
  probe measured about 670 mm to the collision surface at both angles.
  At that radius the square extends about 80 and 391 mm past the tyre.
  Those absolute distances do not by themselves imply spawn errors.
- [Task 9a](../Scrapyard-Implementation-Notes.md#phase-11-task-9a-irregular-support)
  used a cylinder for stock wheel terrain exclusion. On a rigid small
  5×5 fixture the cylinder reached about 1.266 m while the turned
  model box reached 1.790 m. The 64 mm clearance refusal was a voxel
  bound. None of these numbers is a measurement of a respawned tyre.
- [Hangar B](../Scrapyard-Implementation-Notes.md#hangar-b-clearance-on-tilted-builds)
  reproduced a tilted truck's fixed offset within 0.66 mm. Its
  suspension blocks have no attached wheels. Use it for body fit and
  for comparison with the old clearance calculation. Use actual wheel
  subgrids for the rover trials.

### Geometry and prediction

Use a marked point on the static deck and a fixed chassis block as
independent datums. Work in double precision near the deck. Measure
height along the actual outward deck normal, including on tilted decks.
Record gravity separately. Also compare both horizontal coordinates,
heading and full orientation. A wheel can set a side of the box and
shift the pivot sideways. Record which block sets each extreme.

Use positive signed gap for air, zero for tangency and negative for
geometric overlap. In the level, single limiting wheel control, with
unchanged tyre, axle and frames, the predicted change in gap is
**saved square reach minus measured square reach**.

| Roll at measure | Roll in loaded prefab | Predicted gap change, small 3×3 control |
| --- | --- | ---: |
| 0° | 0° | 0 mm |
| 45° | 45° | 0 mm |
| 45° | 0° | −311 mm |
| 0° | 45° | +311 mm |
| 20° | 50° | +95 mm |
| 20° | −10° | −92 mm |

The last two rows catch a reversed 30° edit that the symmetric
0°/45° cases miss. Test each side independently with that wheel
setting the bottom. Define spin against the suspension's zero-roll
basis, with positive rotation about a consistently directed axle
in chassis space. Use an oriented wheel-local spoke as the marker.
Log mirrored axes, steering and camber. Check the signed change by
transforming the marker independently before folding angles for the
square. Reversing the edit must fail the expected shift.

**Prediction for a fresh build.** `MyMotorSuspension.GetTopGridMatrix`
starts the top aligned with the suspension. Verify the actual saved
angle. If all wheels start square at minimum reach, the same tyre
sets the bottom, and nothing but roll changes on a level deck, saving
first and measuring after driving predicts overlap or no change.
A gap from roll alone needs a larger saved reach. For suspension
travel alone, with the same limiting wheel and reach, the pivot
follows the hub. Expect a shift in chassis height and unchanged
planned tyre clearance. Score both, and check every other wheel.

For each actual wheel transform the saved hub and
axle through the planned child pose. On a plane compare hub height
minus the independently calibrated reach along that normal with the
original gap. Use the actual face or edge for partial surfaces. Track
the minimum across the body and every wheel, as well as each value.
Keep the following quantities separate.

1. The occupied block box used to form the pin and the effective
   footprint and pivot after overrides.
2. Model bounds, outer tread reach and the survey cylinder. Measure
   tread across the width, including shoulders and corners. Record
   whether a number comes from model geometry or a ray.
3. Collision reach and resting gaps from isolated calibration, then
   actual motion, contact and damage during replay. A soft contact,
   ray miss or spring compression cannot establish penetration alone.

### Paths to trace

- [LivePiece](../../mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/Authoring/LivePiece.cs)
  remeasures the current group, including helpers. A live `as` applies
  the named frame settings to live geometry. A tracked whole structure
  recovers the authored frame from its measurement reference. Keep
  membership, reference, orientation source and frame source explicit.
- [PieceMeasurer](../../mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/Prefabs/PieceMeasurer.cs)
  projects each surviving block's cell corners into the selected
  orientation. Compare raw, processed and live geometry. Start with
  identical simple frames, no helper removal or overrides.
- [SelectionService](../../mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/Authoring/SelectionService.cs)
  exports a relative transform for fixed. Replay the exact emitted
  `<Pinned>` through the content loader and `PlanJob.PinPlain`. Compare
  the full transform before XML, after parsing and after planning.
  The parent exemption in `PinnedCrowded` permits intentional overlap.
- Compare each grid's `ToPiece * planned.World` with the independently
  reconstructed game input. `PieceBuilder` and `MyPrefabManager` use
  the first largest surviving builder by block count. Check
  `savedGrid * inverse(savedReference) * requestedWorld` with
  `requestedWorld = ReferenceToPiece * planned.World`. Map back by
  `PrefabIndex`. Never infer the axle from the grid origin alone.

### Predict the shift before spawning

Log each grid's live transform and `ToPiece` inside the measurement
call. Keep an independent chassis-to-deck observation from the marked
blocks. Cross-check it with the parked stock files only if captured
in the same world with negligible drift. An earlier rover file supplies
shape and articulation, never the intended parking location.

For the same marked chassis coordinates and unchanged parent frame,
compare the loaded chassis transform `F` into the saved piece with
its live counterpart `L`. In the game's row-vector convention a local
point `p` will map to `p * F * inverse(L)` in the original chassis
coordinates before XML rounding. Transform the difference from `p`
into deck axes. Compare multiple marked points and basis directions,
then verify against the exact parsed pin and the actual planner.
For changed parent geometry compare both sides explicitly. With
chassis and deck grid transforms into their respective pieces, expect
`F_child * parsedPin * inverse(F_deck)` in deck-grid coordinates.
Express both results in the same marked deck frame. Where a grid
origin or orientation changed, register the marked blocks first.

Test this as a separate author warning for a live `as` measurement.
The loader has the named measure, but the ID alone cannot establish
which grid corresponds to the chassis. Require a unique mapping.
Give no prediction for unmatched, ambiguous or unidentified builds.
Check both signs, unchanged poses, a shifted parent, orientation
overrides and a wrong `as` key. For tracked pieces use the recovered
authored frame. Compare predictions with planner and arrival separately.
This can identify a shifted chassis without rays. A different wheel
extension can still change tyre clearance, and an unchanged frame
cannot establish fit.

## 3. Capture the ordinary author workflow first

Use a new offline creative world with local test mods. Provide parts,
space and instructions for a hand-built static platform and a simple
suspended rover. Have the author build and park them without Scrapyard
spawning either. Both start untracked and separate. Use a prebuilt
scene to rehearse the steps. Keep scripted results separate.

1. Verify the wheel links, brake state, steering, power, load and
   suspension settings. Use the game's ordinary blueprint command
   with no active paste. Confirm where the new test files are saved
   before starting. Save the deck and fresh rover separately before
   driving. Record transforms around each capture.
2. Park and settle. Use `/sy measure from` on the deck and
   `/sy measure fixed` on the rover. Keep the paste and the frame data
   at that tick. Save the parked rover. Also try saving just before
   measuring at rest. Make two independent parking passes, reversing
   the order of the stationary save and measurement. Keep both
   unselected passes, even if they barely differ. Mark movement
   during capture. Compare auto separately.
3. Use only newly named test blueprints. Compare actual saved
   `CubeGrids` with the live group by chassis markings, wheel location
   and mechanical links. Record grid order, relative transforms,
   block orientations, wheel roll about each axle, suspension extension,
   top links and missing or extra grids. Distinguish whole-file origin
   changes from shifts relative to the chassis.
4. In scratch, wrap each captured grid array as its own prefab, preserving
   grid order, transforms and link IDs. Record any required conversion
   edits and verify geometry and links after serialization. Use fresh
   names and directories to avoid stale binary caches. Leave personal
   blueprints, installed game content and the shipped example intact.
   A scripted builder round trip is a separate control. If no stock
   capture is available, leave the ordinary workflow question open.
5. Before spawning, compute the shift in section 2. Compare the
   parked file with its own pin, then the earlier file with that pin.
   Use the separate paired test below for the reverse direction.
6. Give the deck one required child slot using the exact pin. Load a
   fresh world, verify definition counts, then spawn the pair elsewhere
   at another heading using the normal planner and spawner. Use the
   stationary and earlier rover files with the same pin. Check the
   loaded and arrived poses before measuring again. Repeat from a
   tracked pair with the same prefab, then after rolling its wheels.
   Compare a live copy and live `as` of that vehicle at matching poses.

**Deliberate contrast.** Several wheels can have nearly the same
maximum reach even when each has rolled substantially. Include a
targeted pass on the small 3×3 rig on the same broad, level deck.

1. Start with aligned wheels on the deck itself. Let the rover
   settle and confirm the achieved angles. Capture a fixed pin A
   and a stock rover blueprint A together while stationary.
2. Roll straight by `πr/4` plus whole multiples of `πr/2`. For a
   670 mm rolling radius this is about 0.53 m plus multiples of
   1.05 m. Settle again, then capture fixed pin B and blueprint B
   together against the same From. Measure actual angles and drift
   at both stops. Travel is only a guide. Slip and steering matter.
3. Replay A with A and B with B, then pin A with file B and pin B
   with file A. For each pin compare the crossed replay with its own
   matching replay over the same patch of floor. Keep the deck and
   chassis datums fixed. The two directions are paired observations
   from one attempt. A file saved off the deck cannot replace pin A.

Require at least 150 mm of predicted vertical shift from roll alone,
after uncertainty, across the **whole** small rover for a convincing
stock mismatch. Use the paired copies below to isolate it. Seek both
directions by exchanging saved poses and pins. Allow up to three
targeted attempts beyond the ordinary passes. Record every attempt
and report selected contrasts separately. If the threshold is missed,
mark that direction unresolved in stock play. Small observed changes
alone cannot support a general claim of safe placement.

For each before-drive and parked pair, express all hubs and axle axes
relative to the same chassis. From the parked file make two separate
diagnostic copies. Transfer only the earlier spin angles into one,
only the earlier hub offsets into the other. Keep steering, camber,
chassis, mass, settings and links fixed. Repeat with both changes if
the effects interact. Recompute the loaded frames and replay the
same parked pin. Record unexplained residuals and any cases where
the parts cannot be matched. Never attribute a difference between two
ordinary files to spin alone. Count independent captures separately
from repeated spawns of each file.

**Source check.** The installed game's `MyClipboardComponent.CreateBlueprint`
requests the logical group by default. `MyGridClipboard.CopyGridInternal`
uses a copy builder. `MyGuiBlueprintScreen_Reworked.CreateBlueprintFromClipboard`
writes the copied grids under `ShipBlueprints`. Check what actually survives
each step. A connector, lock or detached copy can change the set. Do not
silently repair or count a mismatched group as a wheel-roll result.

## 4. Controlled trials

Start with the analytic controls, calibration and one small 3×3
suspended rover on a raised deck. Prove a matching
round trip, both mismatch directions and the ability to observe the
first free tick. Start the stock workflow early so its files can
guide the comparisons. If a control fails, trace the first divergence
before scaling up. Keep unresolved cases in the report.

Run the full angle grid through geometry first. A deck material change
alone cannot change fixed-pin math at identical relative frames.
Reserve physical repeats for suspension, contact and survey questions.
Use three clean runs with the same sites per repetition. Isolate the
rigs from one another. Time a pilot batch before choosing its size.

### Calibrate and freeze the comparison

Reproduce the six synthetic rows through the real loader and planner
first. Check the 0° to 45° reach increases of 311, 518 and 1,553 mm
for small 3×3, small 5×5 and large 3×3 respectively. Include a
yawed parent and a case where
the chassis sets the bottom. Fail the fixture if the sign is reversed,
matching poses drift beyond measured numeric precision or an omitted
wheel goes unnoticed. Cross-check transformed corners independently.

In game, measure the deck surface alone and each stock tyre clear of
the deck at several rolls. Sweep the axial width and radial directions
from outside the shape, log first-hit identity and refine around
extremes. Check both directions where possible. Measure resting controls
on the same floor with the same load. Keep the visual tread, collision
samples and settled contact bias separate. Record the bias and spread
per subtype and surface. The earlier 28.4 mm tread overshoot on large
`Wheel3x3` needs its own check. That subtype differs from the suspension
top `RealWheel`. Include both and a measured small offroad tyre.

Before scoring, freeze the inputs, scoring script and error bands
from separate calibration runs. Propagate measured roll drift per
wheel through the extrema of the complete vehicle over the capture
interval. Near 0°, a single degree changes reach by about 13, 22
or 65 mm respectively. Include drift between capture and measurement
at rest, separate from intentional driving. Account for hub motion,
steering, surface and ray repeatability, XML rounding and orientation
error at the actual lever arm. The 1 mm offset check applies per
component. It cannot bound the full error at the tyre. Report
the components and units. If uncertainty spans zero, report an unresolved
sign or contact within tolerance. Do not tune the bands to replay results.
If the spread hides an intended shift, improve the fixture and retain
the failed calibration.

### Replay matrix

| Question | Required comparisons |
| --- | --- |
| Can roll alone change a pin? | On a raised deck replay all four 0°/45° pairs on the small 3×3. On the small 5×5 and large 3×3 replay a 0° match and both mismatches. Use suspended subgrids with fixed chassis and hub offsets in the input data. |
| Can suspension alone change it? | At the same roll compare loaded and extended suspension poses, then repeat one roll mismatch with travel. Measure actual hub motion relative to the chassis. Record terminal settings separately. |
| Does ordinary saving cause it? | Replay the unchanged stock captures from section 3, including the earlier file. Compare the same structure tracked, live and live with the matching `as`. Preserve the actual angles, even if none is 45°. |
| Does the rest of the vehicle matter? | Include uneven wheel angles, one steered or tilted axle, a low belly and a laterally protruding wheel. Repeat a matched and mismatched case on a tilted deck. |
| Does nearby terrain change the answer? | For each size, physically replay both matched angles on low full-cube and half-block decks. Compare the survey before and after each round trip. Include a marginal Task 9a site. Add mismatches where the clearance band crosses the terrain threshold or the mode or supporting grid changes. |

This gives 12 raised-deck pilot spawns, 18 raised-deck extensions
and 36 low-floor spawns. Keep calibration, author captures and extra
cases separate. Complete both mismatch directions on the pilot before
expanding. If the second matched angle behaves differently in geometry
or survey checks, add its physical control on the raised deck too.

For a controlled roll edit rotate the wheel subgrid about its actual
hub and axle in the chassis frame, preserving hub position, suspension
link and all unrelated transforms. Verify that only roll changed.
Set angles in detached data or before creation. Check achieved angles
and hub offsets at measurement, builder submission, first observation,
attachment and release. For exact inputs, return fresh copies of the
captured deck and adjusted rover from a scratch `ISelectionWorld`
through `Pick` and `Refresh`. Use the real `SelectionService` fixed
path and load its exact XML for physical replay. Pair that result
with a live measurement and its own replay if physics changed the
angles. Never use live survey hits for a different frozen pose.
A rigid two-wheel rig isolates bounds only.

Use the same deck geometry at measurement and replay. Scale it for
the large vehicle. Start with one change at a time, no adjacent
builds, consistent gravity and a single pinned child. Record the
terrain site, heading and actual deck clearance. Include a matched
same-site control if the second site changes the support result.
Run each scored replay at least three times from fresh identical inputs,
including one after restarting the world. Report all attempts and
variation. Repeated samples in one spawn count as one trial. If a
case breaks the rig, record it and isolate the next run. Do not silently
replace missing, unstable or refused cases with easier ones.

### Observe creation and release

Use the dev server and isolated scratch instrumentation. Capture raw
poses and velocities at the following boundaries. Defer expensive
analysis and file writes until after each trial.

- Save inputs, decoded prefab, processed builders, planned pose and
  submitted world matrix. Record the expected pose before any physics.
- First observable grid creation, `PieceHandle.Arrived`, first observed
  wheel attachment, each hold or release transition and first free tick.
  In the installed `MyPrefabManager.OnGridsCreated`, entities are added
  before callbacks. The normal `MySession.Update` path runs parallel
  callbacks ahead of component updates and physics. Expect
  arrival before physics, attachment during the next pre-simulation
  update and a leaf child's first free step in the arrival tick.
  Log the actual order once per spawn path with tick and phase markers
  on both sides of physics. If it differs, use observed order and
  report unobserved intervals. Do not infer the order from tick alone.
- Track poses, velocities, membership and damage every simulation
  tick from first observation through 600 free ticks. Keep the first
  120 free ticks, ticks 240 and 600, windows around events and all
  peaks with their times. Require 60 consecutive ticks with chassis
  and hub speed below 0.02 m/s, chassis angular speed below
  0.01 rad/s and hub travel within 2 mm
  in the parent frame before calling it settled. Check the last 60
  ticks again for late motion. Track tyre spin separately. If still moving
  at 600, report that outcome. Record loss, separation or closure even
  if no settled sample exists.
- Record chassis and hub displacements in the parent frame, normal
  and lateral speeds, pitch and roll, wheel extension, links, block
  loss, integrity changes and visible deformation. Compare initial
  drop, rebound, peak lift, loss of contact and leaving the deck with
  the matched control. Name which body moved. Count ejection separately
  from an ordinary bounce. Keep geometric intersection, observed motion
  and damage as separate outcomes.

Use ten additional matching pilot runs on the suspended small 3×3,
five per angle. Verify the proposed settling limits work there before
scoring. If normal suspension motion prevents settling, record it,
revise the criterion on calibration data and repeat the pilot before
freezing it. For each other rig and floor establish a matching
baseline. If it is unstable, expand calibration or leave the event
unclassified. Flag lift when chassis rise from a post-contact low
exceeds both 50 mm and the largest matched rebound plus the measured
error band. Record the initial rise from arrival as well, including
an immediate launch with no later low. Call it a
jump only with confirmed loss of support. Require all candidate
supports, including the body, to clear the surface beyond their
resting bands for three consecutive ticks after contact. Record
briefer excursions separately. Flag ejection if the whole child
leaves the deck footprint or rises by more than one chassis height
beyond the matched rebound and remains unsupported for 60 ticks.
These are experiment labels. Keep raw travel, speed and duration,
and report ambiguous contact or lost observations as unknown.

Check the actual hold state. A static deck is never held. A fixed
child skips the terrain wait. `SpawnJob.TellHeld` can still hold it
for its own pending descendants. Compare the simple case with the
hangar truck carrying the wheelbarrow. Verify links before attributing
a jump to roll. Record any difference between requested and actual
wheel positions when suspension constraints engage.

At measurement and after replay, run the unchanged automatic survey and
explicit fixed path on the same captured pose where possible. Record
mode, reason, supporting grid identity mapped to the fixture, ambiguity,
samples, casts, cell and model extents, cylinder reach, whole-build and
layer clearance bounds and which test decided the result. If no terrain
check ran, mark it skipped. Keep the existing 24 positions, 72 casts
and 100 mm clearance margin. Extra diagnostic probes are counted
separately. A correct fixed classification says nothing about saved fit.

## 5. Separate experiment — Can a pinned child fit inside its parent?

Run this after the wheel pilot. In Hangar A the original slot at
`(-4, 3, 5)` puts the truck box bottom about 0.5 m above the nominal
2.5 m floor. Use it as a drop control. Let it settle, remeasure and
replay that pin for the upright parked control. Use the actual second
pin at Hangar B for the tilted control. Preserve the original hierarchy
including the wheelbarrow in the bed at seed 110, then isolate the
pair to explain any motion.
Verify actual floor and wall clearances before assigning the expected
outcome. The old 0.66 mm replay delta measures pose agreement only.

At tick 90 in `Hangar-B-Support.txt`, the lowest cell box
(`SmallSymbolK`) reached 489 mm below the contact plane, while the
model bound reached about 30 mm below. Neither establishes collision
depth. Treat box overlap only as a reason to check a candidate.
Separation rules out a collision only if both bounds enclose the
relevant physical shapes, including protrusions. Return uncertainty
where that cannot be established.

Make simple physical controls with known surfaces. Use a tyre above,
tangent to and lowered into an intact deck, and a wing beside, touching
and moved into a pillar. Start at 200 mm in both directions from
calibrated contact. Treat 50 mm as an exploratory resolution test.
The tread discrepancy and allowed resting overlap can be comparable
to that step. Require separate calibration and nonoverlapping
uncertainty bands before claiming sensitivity there. Include a gap
through an open cell and the empty and
occupied sides of a half block and slope. Rotate the pair and include
a tilted child. Hold back a second heading and different positions along
the edge until predictions are frozen. Reuse section 4's repeat rule.

Define reference distances independently of the method being tested.
Use analytic planes and measured dimensions for simple solids. For
complex shapes scan isolated parent and child surfaces in their own
frames and transform those observations to the intended relative pose.
Verify hit identity, normals, coverage and resolution. A cast starting
inside a solid, a missed thin feature or unknown collision shape cannot
supply a clean negative. Leave unverified pairs unscored and count them.
Keep the reference scan independent of the bounded candidate rays.

| Available data | Compare in scratch |
| --- | --- |
| Before spawn | Whole effective and measured boxes, then surviving occupied block boxes. Reuse `BoxProjection` in a common frame. Test face normals and nondegenerate edge cross products for oriented boxes. A separating axis excludes overlap of those boxes only. |
| Before spawn, known shapes | Compare verified half volumes, slope wedges and finite wheel cylinders with those boxes. Use only inputs available from definitions at planning time. Flag missing, protruding, damaged or custom geometry. Test measured tread radii separately as an offline comparison if unavailable at runtime. |
| Live parent | Use bounded casts from exterior points across predicted contacts with the deck, walls, pillars and ceiling. Filter by actual parent grid, record obstruction and distinguish holes from misses. Use the same planned child pose for all candidates. |
| After spawn | Compare transformed model bounds, actual collision observations, motion, attachment and damage. List findings that could only be obtained after creation. |

Budget the candidate work before testing. As initial experimental
limits per placement, allow 8,192 blocks per side, 65,536 parent cell
insertions, 65,536 cell visits including empty lookups, 4,096 pair
visits including duplicates and 72 diagnostic casts. Use the existing
256-hit limit per cast. Stop before expanding an oversized range. Count index
construction on a cold query. Report index build time and memory,
visited cells, pairs before and after pruning, casts, allocations and
elapsed time, including worst cases. Count exhausted searches as
uncertain. Include a dense case that reaches the cap. No unbounded
all-pairs fallback in a proposed warning. Keep complete offline
reference scans outside the timing comparison.

Freeze tolerances, work caps and the warning rule on calibration cases.
Score the held-back poses separately. For each method and stage,
report confirmed test cases by reference class (clear, touching,
penetrating) against predicted clearance,
possible intersection or uncertainty. Report false alarms on clear
or resting controls, missed penetrations, unresolved predictions and
unverified references separately, with denominators. A warning on
every parked vehicle and a method that always abstains both fail the
usefulness test. A clear ray cannot certify that the whole child fits.
Recommend an advisory warning only for a stated scope with zero
false alarms on verified normal parking and detection of each verified
deliberate intrusion on held-back poses. Abstaining on those intrusions
does not pass. Require both positive and negative controls for each
claimed shape and depth. Otherwise document the limits. Never reject
a pin in this task.

Give the number of distinct poses as well as replay counts. For zero
false alarms in `n` independent representative trials, the one-sided
95% binomial upper bound is `1 − 0.05^(1/n)` (about 26% for ten).
Use that only where the sampling assumptions hold. For deliberately
selected fixtures and repeated loads give observed counts and limit
the claim to those controls.

## 6. Evidence and decision

Keep runs under `..\SY-Phase11-Work\Task10a`. The initial local source
readings use `Sandbox.Game.dll` SHA-256 prefix `FD7D520416CB`. Recheck
the game version, mod whitelist and accessible observation points before
using a probe. Use the [test procedure](2026-12-15-phase-11-handoff.md#evidence-and-player-testing).
Use a disposable test add-on, fresh prefab IDs and clean caches. Keep
the player server stopped and Workshop unchanged. Preserve source
hashes, stock captures, exact XML, per-trial inputs, raw logs, scoring
code, server run IDs and reproducible commands. Keep account data
outside the repository.

Start from the Task 8a `ManualWorkflow` wheel tests and
`Smoke-WheelRoll8aA`, Task 9a `HoldoutSpin.txt` and `Smoke-Spin9aE`,
and Task 10 `Checkpoint/Second-Pinned.xml`, `Hangar-B-Support.txt`
and `Smoke-Pin10I`. Reproduce the controls on the current baseline.
Deliberately reverse the sign, mix up grid indices, replace cylinder
reach with square reach and omit a known pillar collision in scratch.
Require the relevant check to fail. Rerun the clean build, schemas
and two-start suite independently of the experiments.

Close the ordinary workflow question only with the manual build,
independent stock captures and their physical replays. If any are
missing, report controlled findings and the outstanding test separately.
Report which ordinary steps actually changed the pin, with direction,
magnitude, repeat counts and uncertainty. Compare tracked recovery and
manual geometry. Attribute changes to capture, processing, pivot,
XML, planning, creation, suspension or terrain only as far as the
record supports. Show prediction versus observation for matched and
mismatched cases. Do not turn three repeats into a population estimate.

Compare leaving behaviour alone with author guidance, a warning
about frame differences, a separate fit warning
and a future shared wheel model. Evaluate both placement and terrain
exclusion using the same evidence, including measured tread, arbitrary
axle directions and unavailable custom shapes. Flag any effects on
existing pins, footprint overrides, ground placement, previews and
round trips. Recommend what Task 11 should preserve or flag in batches
and what Task 13 should distinguish between predicted ground and live
contact. Record missing player evidence explicitly. Obtain a fresh
Astra result review and Hendrik's decision before changing behaviour.
