# Phase 11 Task 9a — Recognize support under irregular builds

**Approved plan, 2026-12-15.** Start at `ced281a` after
[Task 9](2026-12-15-phase-11-task-9-measurement-delivery.md), before
[Task 10](2026-12-14-phase-11-authoring-and-settings.md#task-10--draw-selections-and-preview-structures).
Follow the [working agreement](2026-12-15-phase-11-handoff.md#working-agreement).
First establish what the game can reliably tell us, then select and
test a bounded method. This plan sets the acceptance cases. The
contact thresholds and sampling method are still open.

**Approved amendment after calibration.** Hendrik accepts uncertainty
for an overhang where competing terrain cannot be excluded within the
existing budget. Preserve From and the clipboard and explain the
manual choice. Keep the mandatory mixed refusals, continuous deck
test and isolated positive cases. See the [investigation decision](#investigation-decision).

## What an author should see

Select a building with `/sy measure from`. Aim anywhere on a separate
dynamic vehicle and use `/sy measure`. Either build can be hand-built,
pasted or mod-spawned. The vehicle could be balanced on a wingtip,
parked on one connector, lying on its roof or leaning across a slope.
Judge what supports its **current pose** across the whole mechanical
group. Changing the aimed block, camera or selected building must
not change which surface the survey finds.

| Physical evidence | Automatic result |
| --- | --- |
| Supported only by a grid, including a deck above terrain or a truck bed separate from From | `fixed` relative to From, preserving the full pose |
| Supported only by one terrain body | `ground` subject to the existing shared map and heading checks |
| Both kinds support the vehicle, support is unresolved or there is no usable natural gravity | Explain the reason, keep From and leave the clipboard untouched |

**Detect the surface separately from exporting the pose.** A fixed
pin keeps roll and pitch. A ground pin stores horizontal offset and
yaw. The planner sets height and tilt again. For a tipped or inverted
vehicle on terrain, report terrain and explain that ground cannot
preserve that attitude. Offer `/sy measure fixed` for a dynamic
child to preserve it relative to From. If either forward is nearly
vertical, the survey can still identify terrain. Explain the missing
heading and copy nothing. Never silently switch modes.

Use the existing ground reply and current-pivot note. Give all
eligible dynamic ground results a short, general attitude warning
and fixed hint. Successful replies carry no tilt or contact counts.
Keep those details in test diagnostics. Check chat width.
When ground projection fails after a terrain result, name the surface
and the projection failure in the existing error text. Failed replies
carry no measurement or survey fields. Check both host and guest text.

Keep explicit modes available. They bypass the survey. A static
member or a definition requiring ground still forces ground and
rejects fixed. Keep Task 9's grid-only picks, part measurements
without XML, access checks, parent lifetime and clipboard ownership.
Leave pivots, XML, spawning, protocol and scheduling unchanged.
[Task 10a](2026-12-14-phase-11-authoring-and-settings.md#task-10a--investigate-wheel-clearance-on-fixed-pins)
covers saved wheel clearance. Task 13 previews planned terrain placement.

## Preserve the supporting grid for the handheld tool

Task 9a records the evidence needed for [optional From in Task 12](2026-12-14-phase-11-authoring-and-settings.md#task-12--equip-the-sy-authoring-tool).
Chat still requires an explicit From. Keep the existing request,
wire format, selected parent and clipboard behaviour unchanged.

Return a typed answer in the server's survey for this request. Keep
the terrain root separate. Report whether grid support is absent,
unique, multiple or unresolved. Only expose a candidate grid ID for
confirmed grid-only support when exactly one external grid carries
the child and the search has excluded competing supports. Deduplicate
contacts by physical grid ID across all patches. Include coincident
hits on different grids even if they agree on the placement mode.
Never choose the first, nearest or most frequently hit grid. Keep
only value data and do no parent lookup, selection or ongoing watch
for this future feature.

Knowing that a grid supports the vehicle can suffice for fixed mode
against an explicit From even when another grid might also support
it. In that case withhold the candidate. A plausible terrain contact
or an unresolved obstruction still blocks the automatic mode itself.
Cover possible additional **grids** in the competing-surface search
before declaring uniqueness. Stay within the same survey budget.
If only uniqueness remains unresolved, do not fail a valid explicit
parent measurement to obtain it.

In Task 12 the author can measure a single vehicle without first
selecting From. Show the proposed supporting parent on the equipped
HUD and require confirmation. Resolve it through the usual mechanical
group and measurement frame rules. It applies to that measurement
only. An explicit selection always wins, including a building chosen
for a crate that rests on a truck. Terrain, several supporting grids,
uncertainty or an unsuitable parent require the author to select From.
The [handheld workflow](2026-12-14-phase-11-authoring-and-settings.md#optional-from-for-a-single-handheld-measurement)
defines confirmation, invalidation and tests.

## Establish the baseline

Read the [Task 8 calibration](../Scrapyard-Implementation-Notes.md#phase-11-task-8-live-selection)
and [Task 9 player findings](../Scrapyard-Implementation-Notes.md#phase-11-task-9-measurement-delivery).
Reproduce the following on disposable copies of the creative template.
Keep the original gravity, platform, poses and settled observation
times for comparisons. Leave personal saves and example content alone.

| Ship | Deck readings inside the old window / samples | Other readings in Task 9 |
| --- | --- | --- |
| Drill Ship Atmosphere mk.1 | 5 / 12 | Four upward rays missed the child. |
| Constructor mk.1 | 1 / 16 | Two underside misses and a deck gap of 1.08 m. |
| Deterrent mk.1 | 3 / 14 | Three underside misses and seven gaps of 1.04–1.98 m. |

See `..\SY-Phase11-Work\Task9\Smoke-Author9C` through `Smoke-Author9F`.
All seven gears were unlocked. Prioritizing gear centres, extending
casts or adding offsets alone left failures. Of 81 probes around each
Constructor gear, the first gave 81 paired readings and the second
only 30. The second had 50 missing child returns and one missing
external return (`gap=999`). The minimum observed gaps were about
125 and 129 mm respectively. Count both kinds of miss on reproduction.
Find what actually holds each ship up before changing any tolerance.
A gap near a gear does not identify a contact.

The three ships' readings inside the old window ranged from 32 to
88 mm. In `..\SY-Phase11-Work\Task8\Smoke-GroundT8A\Keen-1.txt`
at tick 120 a resting plate on a deck gave −9 to −1 mm and wheels
gave 0–4 mm. Resting plates and wheels on terrain gave 50–55 mm.
The installed voxel mesh builder uses `PhysicsConvexRadius`, whose
default is 0.05 m. Test whether that explains the terrain readings.
Do not assume it applies to every shape or subtract it unconditionally.

**Plan verification with synthetic rays.** These controls exercise
[the current survey](../../mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/Authoring/Support.cs)
outside the game. Repeat with grid and terrain exchanged. Keep them
as deterministic regressions with a position-dependent surface model
for new sample points. See `..\SY-Phase11-Work\Task9a\PlanChecks`.

- Four level blocks gave four contacts. A single level small block
  gave one and was refused on either surface.
- Place four 3 × 1 × 1 small-grid boxes side by side along Z. Roll
  the assembly 20° about Z, tilting across the three-cell X width,
  and set its low edge on the plane. The four vertical rays
  through their centres saw 225 mm of clearance and missed the edge.
- On a level 5 × 5 small-grid plate with cell centres at 0–2 m,
  put a flush strip of the other surface at x = 0.5 m, width 0.25 m,
  running the full length. In ascending x then z order the survey
  saw 12 contacts of one kind and four of the other. Reversing the
  block order gave 16 of one kind and a wrong automatic choice.
  Both orders must refuse, in both directions. Sorting alone cannot
  solve the missed strip. Move the strip between sample points too.

## Investigation

### 1. Separate ray failure from empty space

Start with the nine missing terrain returns under the Task 8 plate.
Across `Smoke-GroundT8A` and `Smoke-GroundT8B`, excluding the airborne
control, 278 of 1,728 long, offset and reversed casts within 0.0002 rad
of the X axis lacked a voxel return. At other sites at least 0.005 rad
off axis, all 1,200 returned one. These counts include repeats.
See `PlanChecks/angles.py` in the Task 9a scratch folder. Location,
direction and fixtures varied together. The eight nearby positions
were all within 13 m of the original site.

On matched plates at the pole and away from it, independently locate
a patch of terrain. Fix the intended intersection in world space and
rotate both endpoints around it by 0°, ±0.25°, ±0.5° and ±1° in two
planes. Hold length and scene fixed. Compare both directions, actual
intersection points, normals, root and miss rates. Repeat through
known gaps and at deck edges. A tilted hit on a different surface or
outside the calibrated location error cannot fill the original hole.
Retain the pole as a regression and run ordinary terrain cases away
from it. Check the missing rows around the Deterrent gear at 1 cm
spacing, comparing short and full child casts with and without tilt.

### 2. Establish support independently

Set up known single-surface, mixed and unsupported scenes. Record
supporting entities and terrain root, child members, transforms,
gravity, motion, active thrust, attachment partners and time since
settling. Disable thrust and artificial restraints for resting cases.
Repeat after settling and after a reload. On a disposable twin remove
or lower the suspected support while leaving other conditions alone.
Check the change in pose or motion. For several supports isolate each
in turn and inspect cross-sections at the contact sites. A redundant
support may be touching even when removal leaves the pose unchanged.

Use known collision geometry in synthetic scenes. In game corroborate
the setup with independent dense scans from several directions and
controlled separation. Keep labelled fixtures separate from cases
where the true support remains unknown. Log every miss and conflict,
signed gaps, hit kinds, points, normals where available and query cost.
Record settled poses that differ from the intended pose. A falling
wing or a hovering Constructor cannot stand in for a resting case.

Record speed and physics activity before and after a small lift and
drop on a disposable twin. Rest individual feet, rims, tyres, skids
and plain blocks on armour and terrain. Compare with independently
spaced, raised copies. Vary contact angle, grid scale and edge shape.
Record the resting range, scatter and overlap with known clearances
by surface and geometry. Hold back different models for verification.
Use these measurements to test whether a common rule works across
shapes. An unknown block type must still get a geometric test.

Compare gaps along gravity and the supporting surface normal for
the same patch. A 50 mm normal gap on a planar 60° slope reads
100 mm vertically. Confirm normals are usable and consistently
oriented before relying on them. Test curved edges and the error
from probing slightly inboard. As a diagnostic compare the single-hit
`CastRay` overload with `ignoreConvexShape` on and off for the same
body and filter. Verify its behaviour before interpreting differences.
It cannot replace the list of possible obstructions.

### 3. Locate possible contacts for any orientation

- Work in a plane perpendicular to natural gravity at the child with
  a stable basis even when forward points straight up or down. Use
  each member's live transform. Project occupied geometry across the
  group, including moving subgrids. Compare against the current 4 × 4
  bins and up to eight wheel centres. Keep local low edges, corners,
  disconnected feet and higher regions over raised ground or a step.
  A global lowest slice would miss a wheel on the high side of a slope.
- Compare centre rays with points just inside projected edges and
  corners, then refine near changes in height, open centres and thin
  contacts. Use block size and orientation for candidate positions.
  A box can enclose air and a model can protrude outside its cells.
  Confirm the actual collision surface. Wheels, gear and connectors
  may direct probes, but plain armour and unknown shapes must work.
  Never spend all available probes on the first recognized blocks.
- Use deterministic tie breaks and spatial coverage across the whole
  group. Deduplicate probes without dropping evidence of a different
  surface nearby. Shuffle members, blocks and hits. Repeat after a
  change of aim, yaw and translation of the entire scene. Reserve work
  for remote edges even after finding a strong local contact.

### 4. Account for competing surfaces

A 50 m square sampled at 25 cm spacing would take 40,000 columns.
Sparse rays alone cannot exclude a second support. Compare the old
survey with the following search, before spending the ray budget.

1. Cover all plausible contact regions of every child member. Query
   external grids intersecting the enlarged bounds, including From
   and third grids. Allow for protrusions on **both** sides, collision
   margins, measurement error and motion during the read. An empty
   result excludes grids only if the query is complete and the bounds
   conservatively enclose the possible contact geometry.
2. Refine overlapping grids to nearby occupied cells, including the
   much larger From grid. Test `IMyCubeGrid.GetBlocksInsideSphere`
   with overlapping search volumes and verified margins. It uses
   cube geometry and builds a list. A small sphere can miss a model
   reaching beyond its cells. Project beam edges, isolated supports
   and deck openings back into the candidate regions.
3. Check voxel content independently in the same regions, including
   under overhangs and through openings. Evaluate storage box queries
   and `MyVoxelBase.DoOverlapSphereTest` against actual collision
   geometry, edited terrain and thin ridges. Test resolution, margins,
   access and cost. A planet's bounds cannot prove contact. A negative
   result on unavailable storage or a coarse test that can miss the
   mesh cannot exclude terrain.
4. For each region and surface kind record **excluded**, **confirmed**
   or **unresolved**, with the evidence. Exclusion needs complete
   conservative separation, or verified clearance over the whole
   relevant region including the error margin. A gap at one point
   clears only that point. Overlap alone only directs confirmation
   probes. Prioritize unresolved competitors and isolated patches.
   Record uncovered regions, overflow and the smallest features
   tested. If the search cannot exclude a competing kind, another
   terrain body or a blocking overlap, refuse and log the location
   and cause. Missing or truncated data cannot prove absence.

### 5. Verify what touches

Use paired observations of the child and external surface at the same
location. Compare short upward casts with casts spanning the local
child geometry. Start clear of the shape. Check stacked members,
overhangs and a high step under a wing beside a lower fuselage.
A support can lie between two child surfaces on the same vertical.
Test from both sides when the lowest intersection would hide it.

For a vertical pair compute the signed gap as
`dot(externalPoint - childPoint, down)` with unit down. Ignore every
child member as external support. Check the nearest eligible surface
from above, ties and overlap before looking farther. Use surface
orientation to investigate slopes, grazing hits, wall and ceiling
attachments. Compare the vertical gap with the local separation on
steep faces. Do not count a nearby wall or a hanging lock as a floor.

| Observation | Treatment |
| --- | --- |
| Confirmed child and a clear gap to the first surface | Clearance at this point, even when the hull is high |
| Demonstrably empty part of an open model | No contact there. Continue on its rim. |
| Missing underside or external return at a plausible contact | Investigate with bounded confirmation. Leave unresolved if a competing contact could be hidden. |
| Localized contact with consistent surface and separation | Record the patch and supporting body. Continue checking other regions. |

Test a longer external cast for high sections. Calibrate empty-space
checks against real misses. A shifted ray describes a different point.
Do not erase a miss just because neighbouring rays hit.

**Test incomplete lists even when every ray hits.** Suppress a
nearer deck return while leaving plausible terrain behind it. In a
second case suppress a low foot on the upward cast so the higher
hull suggests clearance. Put a different kind of support under that
foot. Compare with matched scenes containing only terrain or real
clearance under a high hull. Check other evidence such as the nearby
deck geometry or a crossing ray through the projected foot. Require
independent confirmation of the decisive pair or return uncertainty.
In `PlanChecks/PartialMiss.cs` each damaged scene and its clear
control give identical reported hits. With only those hits require
uncertainty for both. Then supply independent geometry that can
distinguish them and require the clear control to resolve. Record
the evidence and the cost of resolving the ambiguity.

**One small patch must be a positive test.** Compare the existing
two-column minimum and 10 cm spacing with a separate confirmation of
one patch. For example, bracket a narrow contact across its edges,
check the gap profile along it and verify the external surface from
another direction or a verified attachment below. Require independent
corroboration and coverage elsewhere. A single weak return, repeated
casts at the same point or several offsets on one pad cannot become
multiple independent contacts. Test a real patch narrower than 10 cm,
a grazing miss, an isolated bad hit and an otherwise identical raised
pad. If the observations cannot distinguish the cases, refuse and
record exactly what evidence is missing.

**Decide from calibrated contacts.** Require at least one confirmed
patch consistent with the resting range and independent evidence
above. Where apparent contact and clearance cannot be distinguished,
keep the region unresolved. If none qualifies, report that support
could not be established. If both kinds qualify, refuse. Choose one
kind only after excluding conflicts across the group.

Use the 100 mm window, inclusive ±3 mm band, −95 mm floor and
−100 mm uncertainty only to reproduce the baseline. Replace those
expectations with evidence from calibration for the candidate.
Test both signs, controlled air gaps and 125–129 mm clearances.
Do not widen the window to make the Constructor pass. A grid at
−114 mm ahead of terrain at +85 mm must still block ground in
either hit order. Refuse unexplained penetration.
Reject unresolved ties between kinds, different terrain bodies,
invalid hits, unknown obstructions near contact and budget overflow.
Never take a majority over a conflicting contact or silently drop a
ninth wheel. Ignore unrelated objects clearly above the contact region.
Keep the camera's 3 mm tie rule independent of any calibration
change. [SelectionRay](../../mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/Authoring/SelectionRay.cs)
currently shares `Support.Noise`.

### 6. Check feasibility and cost

The installed ModAPI exposes main-thread list casts and hit point,
entity, fraction and normal through `IMyPhysics.CastRay` and `IHitInfo`.
The [adapter](../../mods/ScrapyardCore/Data/Scripts/Scrapyard/Game/Authoring/SelectionWorld.cs)
currently omits normals from support hits. `IMyLandingGear.GetAttachedEntity()`
and `IMyShipConnector.OtherConnector` can identify partners. Verify
availability, group membership and geometry in game. Attachment alone
does not establish load direction. Do not assume access to physics
contact forces. Verify any further API, whitelist and actual cost
before relying on it. Keep game access in Game and decisions in Engine.

Production currently uses up to 24 columns and two casts each (48).
[Task 8](2026-12-15-phase-11-task-8-live-selection.md) allowed one
optional confirmation per column (72 total). Start within those
limits, counting every distinct position, retry and direction. Keep
the 256-hit limit per cast and existing group limits. Set explicit
caps for candidate storage, search distance, entity results and
geometry checks before trialling a production method. Account for
work the game performs before returning a list. No unbounded scan,
per-frame work, physics changes or persistent contact subscriptions.
Test the position and cast ceilings independently. Exercise dense
external geometry and overflow before choosing a candidate. The game
builds the whole hit list before the adapter can reject the 257th hit.

Measure casts, other queries, allocations and typical and peak time
against the current version on a large real parent and child. Include
queued guest requests under Task 9's limits and the direct host path.
Keep dense diagnostic scans outside normal commands. Present measured
cost and coverage for approval before increasing any budget.

## Acceptance and decision

For **every listed variation** build a supported example on a grid
and a matching example on terrain. All base cases must identify the
right surface. Keep the support identity observable even if ground
export subsequently fails. Include small and large grids across the
matrix. Use synthetic geometry for precise boundaries and settled
game examples for each family. Record unsupported setups separately.

| Contact family | Required variations |
| --- | --- |
| Thin wing, fin or skid | Tip or edge off centre, a single narrow patch, no named support block |
| Landing gear | Unlocked foot, hollow centre, raised hull, one pad carrying the load |
| Connector | Resting on the rim while disconnected, other nearby blocks clear |
| Wheels | Rotated wheels on suspension subgrids, some airborne, high chassis |
| Plain asymmetric hull | Side at 90°, roof at 180°, nose or tail down, wheels and gear facing away |
| Sloped or uneven support | Combined pitch and roll, diagonal edge, separated contacts at different heights |

Also require the following checks.

- Reproduce the three ships. Require fixed for each verified resting
  ship. If one is suspended or still moving, keep that observation and
  add a genuinely resting copy. Retain the Task 8 cart and slope cases.
- Test grid detection on a deck with the vehicle overhanging
  terrain by 20, 60 and 100 mm of verified clearance. Include a large
  ship with one remote contact, a vehicle beside From supported only
  by terrain and a vehicle supported by a third grid. For the latter
  check the fixed pin remains relative to From. Test a wingtip on
  a narrow grid with several nearby terrain readings at 90 mm.
- Verify the actual supporting grid ID against the fixture, including
  repeated contacts on one grid, a supporting subgrid distinct from
  its group's reference and a truck bed distinct from the chosen
  building. Two grids, even in one mechanical group, tied grid IDs,
  a hidden second grid or incomplete identity coverage must never
  produce a unique candidate. With terrain and obstructions excluded,
  require fixed against the selected From for two confirmed grids
  and for a confirmed grid when only the search for additional grids
  runs out of budget. Swap hit and member order. Check that
  the survey exposes no candidate on terrain, mixed or failed surveys
  and that static and manual paths still skip it. A correct fixed
  result with a wrong candidate fails. Report candidate coverage
  separately from mode accuracy.
- Require uncertainty for mixed support in either proportion, including
  the flush strip, a small second patch at the far wing and terrain
  through a deck opening. A continuous deck over terrain must give
  fixed. Test a wall or ceiling lock alone, unsupported air, invalid
  data and unusable gravity. Inject both partial misses above. Require
  uncertainty for indistinguishable pairs. With independent evidence
  require the clear control to resolve and mixed support to refuse. Check
  conflicts after the first patch and exhaustion during confirmation.
- Compare auto with explicit fixed XML for the same pose and ground
  with explicit ground where valid. Exercise near-vertical headings,
  rolled and inverted poses through the existing planner. Check clear
  feedback, diagnostic counts, no XML on uncertainty,
  preserved From and a seeded clipboard on direct and guest paths.

**Reliability threshold.** Before tuning,
reserve ten distinct, independently verified, single-surface game
poses per family per surface (six families × two surfaces × ten =
120). Vary models, offsets, scale, attitude and sites. Include the
hard variations in each family. Freeze the cases, labels and scoring
before comparing methods. Do not count repeat rays, multiple aims
or the base cases as new poses. Replace an invalid setup only on
independent physical evidence and record the reason. Keep the final
set unseen during calibration. Use a fresh set after retuning.

Require at least **9 of 10 correct in each family on each surface**
and **zero wrong automatic choices** across all cases. Report correct,
wrong fixed, wrong ground and uncertain counts for baseline and
candidate separately. An uncertain positive counts as unresolved,
never a success. Score mixed, unsupported and damaged evidence
separately under the refusal rules above. Score the survey separately
from map, heading and export validation. This threshold applies to
the test set. Reliability across all vehicles remains unknown.

If no bounded method meets these criteria, report the failures and
trade-offs before changing production. Keep manual modes usable and
leave unmet cases open.

Record the proposed rule, thresholds, limits and evidence before
production edits. Add deterministic regressions and check that
deliberate changes to critical guards fail them. Run the analyzer
build, schema checks, unit tests and both Torch starts. Repeat the
three ships, rover, thin edge and overturned vehicle on a stock
client, including a terrain paste. Record actual pastes separately
from injected tests. Obtain independent plan and result reviews and
Hendrik's approval at each commit boundary.

## Investigation decision

Proceed with a bounded contact survey. Reserve a maximum of 24
positions and 72 casts. Use the actual lower faces, corners, rims
and wheel centres across the group. Confirm a candidate from another
direction through the same patch. Use a separate search for grids and
terrain. Only permit an exception for nearby terrain under a verified
continuous armour layer with a separate voxel content check. Require
an explicit choice if an overhang remains unresolved.

In the disposable calibration worlds the resting separation along
the supporting normal was near zero on armour and near 50 mm on
terrain. Use a provisional residual range of −26 to +8 mm, including
the scatter seen on angled contacts. Keep the camera tie rule separate.
Treat this as a geometric estimate. A ray cannot measure contact force.

Evidence is in `..\SY-Phase11-Work\Task9a`. The prototype refused all
three powered ships, then recognized the deck under each after
disabling thrust and connectors, lifting and settling them
(`Smoke-Ships9aE`). On a partial deck a narrow terrain approach
gave 45 mm clearance at the sampled positions and less than 1 mm
in a dense scan (`Smoke-Ground9aM`). The independent search prevented
a grid-only decision. The pole and cart checks and all 24 isolated
calibration cases passed in `Smoke-World9a3`.

The first held-out trial (`Smoke-Blind9a1`, seed 972421) gave
119 correct, one uncertain and no wrong choices. All 60 decks gave
the actual supporting grid. The unresolved landing gear had tipped
over on terrain. These are small-grid fixtures using familiar models
in new poses. Test additional shapes and scale separately. Keep the
trial separate from the production suite and stock-client checks.

**After the implementation review.** A separate inverted plate
settled 26.4 mm into the deck and fell when the deck was removed.
Use a 30 mm overlap limit on grids, keeping terrain and the 8 mm
positive allowance unchanged. Check both approaches and require
tied faces to agree on contact. The [results](../Scrapyard-Implementation-Notes.md#phase-11-task-9a-irregular-support)
include the failed cases, fixes and fresh trials.

**After Fable's review.** Hendrik requested fixes for the example
hangar, wheels on inclines and terrain beside large buildings.
Allow a voxel clearance check against the whole child's lower
bounds regardless of deck material. Retain the intact layer check
for rotating wheel boxes. Compare nearby blocks and child members
in their actual orientations, including model bounds. A tilted
surface can guide new tyre probes within the existing position and
cast limits. Keep the same confirmation and gap rules. Verify the
real Farm, rotated walls, both wheel sizes on both grid scales,
inclines and a fresh set of the original poses.

**After Fable's recheck.** Hendrik requested all three follow-ups.
Keep low edges and vertices in the survey on tilted hulls above
the 128-block thinning threshold. Test both scales and compound
tilts on both surfaces. For terrain clearance, project round stock
wheels around their current axles, including model protrusions.
Keep conservative boxes for custom wheels. Leave exported frames
and spawn clearance to Task 10a.

Any physical floor can give a ray contact. Use the game's physical
full-cube definition for probe preference and for the separate
continuous-layer proof. The latter still requires a complete,
undamaged floor. Check the whole build first and reuse the voxel
read for the layer fallback. Compare turned and unturned tyres on
half-block and full-cube floors near terrain, then repeat the Farm,
wheel, wall and ordinary support checks.
