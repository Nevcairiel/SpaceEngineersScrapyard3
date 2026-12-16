# Phase 11 Task 10a — Wheel clearance results

[Investigation plan](2026-12-16-phase-11-task-10a-wheel-clearance.md) ·
[Implementation notes](../Scrapyard-Implementation-Notes.md#task-10a-wheel-clearance-and-fixed-pins)

**Save and measure the same parked pose.** After moving a hand-built
rover, brake, let it settle, get out, and save the complete vehicle and
measure it without disturbing it. Either order worked. If using a
previously saved prefab, spawn and measure a tracked copy where possible.
Keep its original wheel settings. Check the first spawn with room to move.

The same-spot tests answer the original question in both directions.
A fixed pin from a driven rover placed an earlier version **inside the
deck**. Reversing the pairing placed the driven version above it. A correct
automatic choice of fixed tells you what supports the vehicle now.
It cannot tell whether the prefab you will use later reproduces it.

No change to the mod, XML, existing pins, example, Workshop or player
server. This is a result for the [approved scope](2026-12-16-phase-11-task-10a-wheel-clearance.md#1-decisions-this-investigation-must-support).
The decision about changing behaviour belongs to Hendrik.

## Hand-built rover

Hendrik built a separate 72-block static deck and a small rover in
`SY11 Wheel Local` on the stock client with a local trace build. Neither
was spawned by Scrapyard. The rover had a 45-block body with a cockpit,
battery, four standard suspensions and four attached small 3×3 wheel
grids. He selected From once. He reported automatic fixed at the first
stop. The automatic and explicit fixed pins there are identical.

Ctrl+B saved one deck and five rover blueprints locally. The cockpit
was empty. The later files recorded the handbrake. We kept the
battery, load, suspension settings and links as saved. The first
rover file preceded the first fixed pin. A second save after that pin
is the stationary baseline A. Two freely chosen drives tested both
orders. The last, deliberate stop was another roughly 1.25 m ahead.
The wheel angles determined the contrast. The first stationary wheels
were within 1.1° of a multiple of 90°. At the last stop one was within
2.4° of a diagonal. The whole build sets the pivot.

Each number below compares the arrived chassis with the intended live
position at that pin, along the deck normal. Negative is lower. The
last column is the lowest hub height above the deck minus the nominal
670 mm tyre radius when replaying file A. All lengths are millimetres.
This simple height is distinct from the tilted cylinder used to check
loss of support. For example, the second drive gave −269.27 mm by hub
height and −270.30 mm by the cylinder.

| Fixed pin | Order at rest | Matching save | Earlier parked file A | Reverse pair using pin A | Lowest tyre with file A |
| --- | --- | ---: | ---: | ---: | ---: |
| A | Measure, save | 0 | 0 | 0 | −1 |
| First drive | Measure, save | 0 | −227 | +227 | −236 |
| Second drive | Save, measure | 0 | −263 | +263 | −269 |
| Final stop B | Measure, save | 0 | −280 | +280 | −289 |

The first file taken before A gave −226, −263 and −279 mm on the
three later pins. It had 3.64 mm of chassis drift and up to 5.50 mm of
hub motion relative to the chassis compared with A. It is separate
from the four stationary controls. Matched tyre gaps were −1.2 to −1.9 mm,
consistent with resting contact. The reversed A/B pair gave +278 mm.
The crossed B pin also displaced the chassis about 78 mm parallel to
the floor. A vertical correction alone would miss this.

**What changed.** The wheels changed order between live and file.
We identified the body by its block layout, checked the four suspension
links and matched hubs by position in chassis coordinates. We retained
the original file order. For each later file we transferred only A's
wheel rotation about each current axle, only A's hub offsets, then both.
We preserved the other transforms and used that stop's exact pin.

| Stop | Rotation only | Hubs only | Both | Complete file A |
| --- | ---: | ---: | ---: | ---: |
| First drive | −234.3 | +7.1 | −227.2 | −227.2 |
| Second drive | −259.9 | +3.5 | −263.4 | −263.4 |
| B | −286.6 | −1.0 | −280.1 | −280.1 |

These are chassis shifts in mm. The lowest wheel can change, so the two
columns need not add. Both changes reproduce the complete height shift
within 0.1 mm. B comfortably clears the plan's 150 mm contrast. The
reverse is the other half of the same experiment and counts as one
paired observation.

**Precision and checks.** All four stationary saves matched five live
grids. Compared with the live capture, the largest measured roll drift
was 0.000015°, the hub difference was under 0.001 mm and the independent
pivot difference was under 0.001 mm. The largest observed basis difference
was below 0.0000004, contributing under 0.003 mm over 6 m. The checker
projects each actual axle and all wheel corners. It recomputes the extrema
after each edit. It uses the deck and chassis origins and basis, then
the exact parsed pin. Errors from the independently predicted grid poses
through planning and arrival were below 0.003 mm on these data. Read
the table to whole millimetres. Use a separate 10 mm ambiguity band for
contact on this calibrated deck. A single millimetre XML check alone
would not justify any of these bounds.

**Physics.** We replayed 23 combinations three times from clean worlds,
with each pin on the same patch at each repetition. All 69 preserved
49 blocks and five mechanically grouped grids, with no reported damage,
deformation or ejection. All met the 60-tick settling test by the end
of 600 ticks. Every settled survey identified the right deck. At
attachment, 24 of 69 already identified the floor and 45 were uncertain.
The 24-position, 72-cast production limits were unchanged.

The deepest crossed cases rose out of overlap and stayed supported.
Their rise was much greater than on a normal spawn, but that alone
does not establish a jump. Two matched stops briefly cleared the deck
for six and eight ticks using the calibrated cylinder and chassis bound.
Their chassis rises were 26 and 48 mm. The corresponding hubs-only
controls also cleared for three and eight ticks with rises of 22 and
47 mm. None of these first 69 runs combined loss of support with lift above
the matched threshold. In this series, peak chassis speed along the
normal was 1.61 m/s or less, lateral speed under 0.79 m/s.
One vehicle, one load and one level platform do not establish safety
on other builds.

## Why the positions change

A wheel's collision surface is round. The authored piece uses occupied
block boxes. With half-side `a`, a square's reach in its plane is
`a × (|cos θ| + |sin θ|)`. Changing the roll changes the bottom of the
box and can move the midpoint between its front and rear extremes.
[PieceMeasurer](../../mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/Prefabs/PieceMeasurer.cs)
uses the bottom centre of the complete oriented box. [SelectionService](../../mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/Authoring/SelectionService.cs)
exports the child frame relative to From. The [planner](../../mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/Planning/PlanJob.cs)
places the saved frame there. Keen's largest grid is the spawn reference.
The engine resolves that conversion before submitting the builders.

In row-vector order, for a uniquely matched chassis the displacement
comes from comparing `fileToPiece × parsedPin × inverse(deckToPiece)`
with the intended chassis pose in deck coordinates. A difference in
any frame can move the result. In these tests the predicted shift was
already visible before physics. Arrival preceded mechanical attachment.
On the leaf path all five grids were linked by the pre-physics observation
of the same tick, with unchanged poses. Movement first appeared after
that step. There was no separate observation inside Keen before the
arrival callback.

**Tracked versus live.** A tracked copy recovers the original frame
from the reference grid. For the same settled vehicle, the live path
measures the current wheel transforms. Supplying the correct key with
`as` produced exactly the live pin. It labels the export. It does not
realign the vehicle. We replayed the four matched stops again after
settling, with tracking and with a detached live snapshot each time.

| Stop | Tracked chassis error | Live chassis error | Live vertical shift |
| --- | ---: | ---: | ---: |
| A | <0.001 mm | 21 mm | +20 mm |
| First drive | <0.001 mm | 258 mm | +255 mm |
| Second drive | <0.001 mm | 290 mm | +290 mm |
| B | <0.001 mm | 318 mm | +308 mm |

Even perfect chassis recovery leaves a separate suspension question.
The tracked second drive put one saved tyre about 41 mm below the plane by the nominal-radius measure.
Wheel offsets relative to the chassis had changed while the vehicle
settled. This is why a frame comparison cannot certify physical fit.

**One marginal jump in the separate repeat-pin series.** On all three
tracked replays of the second drive, the pre-step survey reported an
overlap. The cylinder extended 41.5 mm below the plane. Using that
overlap as the initial contact estimate, all tyres and the chassis
cleared the deck by over 10 mm on the first 13 observed steps. Minimum
clearance peaked at 85.8 mm. The chassis rose 58.16 mm by age seven.
Its same-file control rose 47.70 mm. That puts it just 0.46 mm above
the larger of 50 mm and the control plus 10 mm. This meets the
experiment's jump criterion narrowly. We did not observe a physics
contact event directly. The first drive cleared for nine steps but rose
only 34 mm. None of the 24 repeat-pin cases lost a wheel or registered
damage. No vehicle was ejected.

## Controlled cases

216 loader and planner cases covered both sides, parent yaw 0° and 37°,
six angle pairs including 20° to 50° and 20° to −10°, a lower belly
and a 125 mm hub change. Independent corners agreed with the projection.
The 20° pair distinguishes sign errors hidden by 0° and 45°. With
a wheel setting the bottom, travel alone changed chassis height and
left the limiting tyre gap unchanged. A lower belly can set the
pivot instead.

| Suspended wheel | Nominal collision radius | 0° to 45° increase in box reach | Observed hub shift, crossed both ways |
| --- | ---: | ---: | ---: |
| Small 3×3 | 670 mm | 311 mm | ±311 mm |
| Small 5×5 | 1,120 mm | 518 mm | ±518 mm |
| Large 3×3 | 3,400 mm | 1,553 mm | ±1,553 mm |

The 54 raised runs include the 12 small pilot spawns, both larger sizes
including both matched angles, suspension-only and combined changes and
extra matching controls. Ten earlier small controls established that
normal rebound depends on roll. At 45° the matched bodies on the raised
floor rose roughly 64, 336 and 455 mm from a low point. At 0° they rose
about 1–2 mm. Comparing crossed cases only with a 0° control would
misattribute movement. The observations bracket the first free step.
They do not isolate the internal physics impulse.

On a 5° deck the small crossed pair again shifted by ±311 mm. Additional
controls used unequal rolls, a turned front axle, a low belly and a
small off-road tyre. The input steering angle is a fixture change.
The steering constraint can realign it. We observed the wheel positions
at attachment and after physics. Rolled wheels can also change the
longitudinal extent. A shift in the lowest point is only one part of the
effect.

**Low floors.** Three fresh trials of each size and angle on each of
two floors gave 36 settled spawns without damage. The 24 small cases
identified their supporting deck at tick 600. The 12 large ones asked
for a mode. In these large poses a 17 × 29 × 34 voxel read would need
16,762 samples, above the 16,384 limit. Terrain rays over the large
rigs at rest showed roughly 0.9–1.1 m clearance in the calibration.
This is a conservative refusal. It also occurred on raised decks.
The intact-layer fallback also requires the voxel read to fit.
The current survey accepts contact on half blocks too.

We also replayed the mismatches on both low floors at the same sites.
All 36 retained their wheels and settled without damage. At rest the
large rover that arrived high gave fixed without a unique grid ID. The
one that arrived low still reported uncertainty. The voxel read volume
can change with a small difference in the final pose.

Keep the earlier failed site in view. On a slope, terrain reached the
deck area. The large rigs reported possible terrain before the first
step. One reported mixed support later. The other lost three wheel
links on full armour and two on half armour and took damage even with
matched inputs. The initial terrain casts had no returns. This does
not isolate the cause of the damage. We retained both runs and moved
the scored comparison to a flatter site. Use caution forcing fixed
where another surface might touch the vehicle.

The twelve rigid Task 9a spin fixtures all selected the deck in the
current trials. The previous 64 mm clearance refusal on fixture 9 did
not recur. The old script chooses the first enumerated planet and the
old log does not identify its centre. The Combo runs logged the
centre and the intact-layer result. Treat this as a repeat of the
fixture recipe, with the old marginal result still open.

**Tyre models.** The clearance survey's cylinder, occupied-cell boxes,
visual mesh and collision surface serve different purposes. Exterior
casts sampled 21 positions across each axle and 72 directions at two
rolls, separately from the production survey. Edge misses were retained.
The small standard and off-road 3×3 centre readings were 670 mm. The
small 5×5 centre read 1,087 mm and its shoulder reached about 1,120 mm.
The large suspension top `RealWheel` read 3,400 mm at its centre.
The standalone `Wheel3x3` read about 3,727–3,773 mm. The offline vertex
scan reproduced 26.1 and 28.4 mm of tread beyond the respective visual
box-based cylinder radii. Keep the 100 mm clearance margin. A tighter
wheel model would need subtype, local hub, axle direction, width and a
verified collision profile, plus conservative handling of custom shapes.

## Can the tool warn about fit?

**No general warning is justified.** Fixed placement deliberately permits
a child inside its parent. The hangar demonstrates the false alarm.
These are three placements of the same unwheeled truck. At seed 110 the
truck was held for three observed updates while its wheelbarrow spawned.
The isolated truck had zero holds. Both versions settled in nearly the
same place.

| Truck at creation | Lowest cell vs nominal floor | Lowest available fat-block model bound | Overlapping cell pairs beyond 1 mm |
| --- | ---: | ---: | ---: |
| Original slot | +500 mm | +274 mm | 0 |
| Parked upright, remeasured | 0 mm | −226 mm | 0 |
| Hendrik's tilted pin | −489 mm | −31 mm | 80 |

The original truck dropped to the floor. The tilted truck's lowest box
was the largely empty `SmallSymbolK` cell. Using the cell or model
overlap as a penetration warning would flag ordinary parking. The truck
already had damage at arrival. Its summed damage did not increase.
The 72 vertical rays per pose found the floor, including rays that also
hit the truck. A clear ray cannot certify a whole build, and the casts
do not establish the true gap at every wall and ceiling. All five
hangar arrangements remain unverified for complete collision fit.
Their 15 runs are excluded from collision detection rates.

**Simple controls.** The offline oriented-box test used the core's
`BoxProjection`, the face axes and nondegenerate edge cross products.
It compared three rolls or tilts at each of two headings and edge
positions. Separate in-game scans checked the stock tyre, wall, wing,
open cell, half block and slope. The measured pillar and wing half
widths at their flat faces were about 1,249 and 249 mm. The analytic
wing was a separate, thinner box with half-extents 120 × 50 × 600 mm.
The scan checks the stock face only and cannot validate that thin
fixture. The half
block left its lower region open. The slope gave an inclined face
with an up component of about 0.707. Counting either as a solid cell
would occupy empty space. Misses alone did not determine the reference.

On the second heading, using a 100 mm uncertainty band and the
deliberate ±200 mm and tangent poses, the ideal calibrated tyre and
box-shaped wing each classified 3/3 clear, 3/3 uncertain at contact
and 3/3 intersecting. There were zero alarms on six clear or resting
poses per family. A square tyre proxy flagged 3/6 clear or resting
poses, including a tyre 200 mm above the deck, and all 3 intrusions.
The ideal comparisons are analytic rigid placements with separately
sampled surfaces. We deliberately selected them, so the binomial bound
for independent random trials is inapplicable. The ±50 mm cases are exploratory.
No 50 mm sensitivity or statistical false-alarm rate follows.

**Work.** In an offline Python pilot the hangar index held 535 blocks
and the truck 509. Each query visited at most 1,185 cells and 110 pairs.
The cold index took up to 16.3 ms and 70 kB of peak traced memory. The
index and comparison together reached 118 ms and 109 kB. These numbers
exclude decoding the log and building the input arrays. They include
allocation tracing and do not estimate game-thread cost. The bounded
search stops at the plan's limits. A dense input of 1,600 cells per side
stopped at the 4,096-pair cap and returned no classification. No fallback scans every pair.

## Recommendation

1. Preserve the current behaviour and document same-pose saving. Show an
   advisory in a future authoring tool when a known, uniquely registered
   chassis would move. Compare both frames, including a changed parent
   and orientation overrides. With no reliable match or an ambiguous or
   wrong key, abstain. A key alone cannot identify chassis coordinates.
   Scratch transform checks exercised both signs, unchanged poses, a
   shifted parent and a rotated basis. Automatic matching of arbitrary
   author builds is unproven.
2. Keep the existing support survey separate. For Task 11 retain the
   original frame source, warnings and exact pin per batch entry. A
   name supplied with `as` is insufficient to upgrade a live frame to
   tracked. For Task 13 distinguish predicted terrain placement, live
   support and actual post-spawn motion.
3. Defer a general collision warning. Consider a shared wheel description
   only in a separate plan. Changing the pivot for existing files would
   move old pins, change ground placement and affect footprint overrides,
   preview boxes and round trips. Replacing the whole box with a collision
   cylinder would still leave steering, suspension and multiple contacts
   to solve. Any later change should make those trade-offs explicit.

## Evidence and limits

The local evidence root is `..\SY-Phase11-Work\Task10a`. The original
stock blueprints contain account data and stay there. The repository
contains the findings only. `Base` is the snapshot of `f993be3`.
The game DLL prefix was `FD7D520416CB`. `Index.txt` lists the scratch
runs, log fingerprints and changed script names. `Trials.sha256`
covers inputs, scripts, traces and results. `Test-<tag>` and
`Example-<tag>` keep the precise tested sources even when a generator
was later revised. `Smoke-<tag>/Keen-1.txt` contains the corresponding
observations. The disposable worlds used fresh names, no Workshop mods
and the isolated dev server. The trial runner checked the original
configuration bytes on exit.

| Evidence | Contents |
| --- | --- |
| `Stock`, `Stock.py`, `Predict.py`, `Register.py` | Saved arrays and filtered measurement logs, including local ticks 29119, 32886, 35955, 39038 and 44333. Automatic used the second tick. |
| `StockGen.py`, `Stock/Pairs.json`, `Expected.csv` | Input matrix and pre-spawn predictions. The conversion wrapped the grids as prefabs with new IDs. Block owner and builder fields were removed from the copies. Positions, link IDs, order and block orientations were retained except for labelled edits. |
| `AuthorB`–`AuthorD`, `Audit.txt`, `Replays.csv`, `StockSummary.txt` | Three cold runs of the stock matrix. The harness removed its own previous pair before reusing a site. Raw poses, velocities, counts and damage are in the trial logs. |
| `ComboB`–`ComboD`, `Again.csv`, `Inclined.txt`, `Shape.txt` | Replayed tracked and live pins, tilted and uneven rigs, independent reference casts and spin checks. |
| `AxB`, `AxG`, `Freeze*.txt`, `Angles-clean.csv`, `raised.csv`, `Pose.txt` | Geometry, matched calibration, then raised decks in AxC–E and AxH–J. The first large rig in AxF needed corrected hub spacing. |
| `LowC`, `low.csv` | Flat site calibration, then LowD–F and HalfD–F. CrossA–C and `Cross.csv` cover both mismatches on both floors. Each batch shared a deck across separated slots. Neighbouring rigs can affect whether a unique ID is reported. |
| `GroupA`, `GroupB`–`GroupD`, `Fit.csv`, `FitAngles.csv` | First parked capture, then the five hangar arrangements at seed 110 in each run, and the separate simple-solid comparisons. |
| `ModelScan.txt`, `Geometry`, `FitCheck.cs`, `Mutate.py` | Offline stock model measurements, core projection and planner tests and deliberate regressions. Reversing the sign, mixing grid indices and substituting square reach failed 96, 216 and 4 cases respectively. Omitting the pillar collision failed the fit test. The restored checks passed. |

**Recheck from the evidence directory** with Python and NumPy. These
commands read existing traces and regenerate scratch summaries. Use
copies when preserving the original hashes.

```powershell
python Register.py
python Isolate.py Pass1 Pass2 Target
python Expected.py AuthorB
python StockScore.py AuthorB AuthorC AuthorD
python Audit.py AuthorB AuthorC AuthorD
python Again.py ComboB ComboC ComboD
python Air.py ComboB ComboC ComboD
python CrossScore.py CrossA CrossB CrossC
python ShapeScore.py ComboB ComboC ComboD
python Score.py ComboB ComboC ComboD
python Timeline.py raised.csv AxC AxD AxE AxH AxI AxJ
python Timeline.py low.csv LowD LowE LowF HalfD HalfE HalfF
python Pose.py AxC AxD AxE AxH AxI AxJ LowD LowE LowF HalfD HalfE HalfF
python Fit.py GroupB GroupC GroupD
python Dense.py
```

For a fresh stock run use `StockGen.py` with an unused alphanumeric tag,
then `Trial.ps1` with the same tag. The normal project test harness must
already be built. Run only on an idle dev server. The manual capture files
are required. The disposable observer logs through the first 600 free
ticks, including the first after-simulation update at age zero.

**Do not count commissioning runs as extra successes.** LowA was refused
for overlapping slots. LowB and HalfB are the terrain incidents above.
ExtraA tried an invalid fixed static child. The tilted deck instead
uses orientation overrides. TiltB–D applied the same roll offset twice
to the crossed inputs. The corrected series uses the initial unedited
pin at each of those two calibration placements and a deeper belly
control. ShapeA referenced a retired probe helper. ShapeB's 5×5 scan
had an axial offset, corrected before ComboB–D. AuthorA wrote its
entire log at once and lost part of eight timelines. The three scored
runs flushed between groups and retained all 14,140 timeline records
per run. The later scoring scripts also check raw grids, peak motion
and registration. These retrospective checks support the observed cases only.

**Limits.** The raised and low-floor rigs share decks within batches.
The stock matrix and repeat pins used isolated pairs. The low-floor
matrix covers two roll endpoints at one clear site. The collision experiment
compares simple analytic poses against separately sampled surfaces.
It does not include physical crashes for every deliberate intrusion,
a complete scan of the truck and hangar or a game-thread benchmark.
The bounded live rays establish individual hits only. There is no
reliable full-vehicle clearance certificate or general rate estimate.

**Unmodified baseline.** Clean solution build, zero warnings and errors,
both schema checks and 3,795 unit tests passed. `Suite-20261216-150035`
recorded 39 game cases on `2026-12-16T14:01:31.7996351Z` and six more
on `2026-12-16T14:05:00.9867998Z`. The two reports, matching Keen
excerpts and output agree. `Verify.py Suite-20261216-150035 Base`
checked 203 runtime and 244 other files against the snapshot.
