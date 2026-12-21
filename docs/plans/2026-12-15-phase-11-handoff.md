# Scrapyard handoff — Phase 11

**21 December 2026 · Task 16 paused before the cockpit and camera picks.**

## Start here — Task 16

Run `git status -sb` and `git log -6 --oneline` on `master`. Follow
the [acceptance plan](2026-12-21-phase-11-task-16-acceptance.md)
in `4947574` and the [precision amendment](2026-12-21-phase-11-task-16-pin-precision.md)
in `ef393a3`. Use `a7580c2` for remaining checks. The [precision
results](../Scrapyard-Implementation-Notes.md#precision-replay-and-verification)
cover the offline Fixed and Ground pin pastes, the rounded truck replay,
5,038 unit tests and 46 isolated game cases. No new Workshop upload.

Resume [support, reference and display checks](2026-12-21-phase-11-task-16-acceptance.md#support-reference-and-display-checks)
in **SY11 Pin Precision Local**. The 18:50 offline Creative save has
both hangars and both trucks. The disposable example retains the moved
truck pin. All 305 installed mod files matched `Hangar-B.sha256` at
the pause. Keep this save for the view checks. The replay and precision
documentation landed in `e346230`.

1. On reload, check that the previous selection is gone before picking
   a new Parent. Run `/sy director off`. Both trucks have passenger
   benches only. Use a separate powered cockpit and camera block with
   clear sightlines to the hangars within 150 m.
2. Follow `Camera-checks.md` in `..\SY-Phase11-Work\Task16\PrecisionFinal\Local`.
   Debug was still inherited off at the pause. The settings file matched
   `Camera-before-ScrapyardSettings.xml`. For the cockpit trace run
   `/sy debug on`, select a truck body on foot with `/sy measure parent`
   and use `/sy measure` on the spawned Hangar B wall. Repeat from the
   cockpit in first person. Compare the Ground pastes and logged hits.
3. Use the pasted hangar for a distinct on-foot and camera-block pair.
   Include an obstructed pick. Record the first hit, grid, cell when
   available, reference, reason and actual paste. Keep the clipboard
   marker on refusal and require a positive hit from each view.
   **After each trace**, even on refusal, run
   `/sy settings reset Logging.Debug` and compare the restored XML
   with the baseline. See `Camera-save-check.txt` for the saved grid IDs.
4. Continue with the display and input checks, then [Ground and Loot](2026-12-21-phase-11-task-16-acceptance.md#ground-and-loot).
   Keep [two-player checks](2026-12-21-phase-11-task-16-acceptance.md#two-player-checks)
   separate from the one-account run.

Hendrik moved Task 15, the [optional prefab processing preview](2026-12-09-roadmap.md#optional-prefab-processing-preview),
to the post-release backlog. Continue with
[Task 16 — stock-client acceptance and closeout](2026-12-14-phase-11-authoring-and-settings.md#task-16--stock-client-acceptance-and-closeout).
Use the [open player checks](#open-player-checks) and follow the
[working agreement](#working-agreement).

Hendrik accepted the [parked rover limitation](2026-12-09-roadmap.md#parked-rover-selection-in-ground)
for release and deferred further investigation. Step 4f results landed
in `0c73a5d`. Keep the independent Ground guest checks and the other
[open player checks](#open-player-checks) for phase closeout.

## Task 16 offline Measure checkpoint

Both hangar replays passed. The following stock-client observations
on `a7580c2` follow the replays. The XML, screenshots and result notes
are in `..\SY-Phase11-Work\Task16\PrecisionFinal\Local`.

| Check | Result |
| --- | --- |
| Support and overrides | Auto gave Fixed for the wheelbarrow on the truck and Ground on bare terrain. The static hangar gave Ground and refused Fixed. Both manual overrides exported after an unclear pick, with identical X and Z. |
| Rail Bridge and Hopper Wagon | Both directions showed Measure only, the owner and duplicate-slot guidance. The wheel hit identified Small Grid 3660 with Hopper Wagon as reference and matched the body offsets. Hendrik confirmed clipboard preservation. |
| Separate truck in Hangar B | Auto found four grid contacts and zero terrain contacts in 24 samples. It could not rule out terrain beneath the half blocks. Forced Fixed exported. The chat paste and repeat tool paste matched exactly. The first tool paste differed by 1 mm on X. Actual movement is unknown. |
| Tool and selection | Duplicate grant refusal, chat parent selection, one-shot Fixed with Auto retained, preview expiry with Parent retained, clear and replacement of Parent during a preview passed. |
| Pasted hangar | The name suggested the explicit definition and warned about the saved frame. Applying `/sy measure parent as "ScrapyardExample/(NPC-SY) Hangar #01"` changed only Z from 4.251 to 5.501 m. |
| Virtual helper removal | Applying Water Tower #01 to the two-block test grid preserved both axes and changed only Z from 39.962 to 38.712 m. The saved-frame warning was expected for this different build. Hendrik confirmed the Remote Control stayed intact. |

**Mixed support remains inconclusive on the stock client.** At the
entrance Auto reported zero grid contacts, one terrain contact and a
possible nearby grid in 24 samples. A long narrow grid also failed to
produce both counts. Keep this separate from the automated
`live-selection` result of two grid and three terrain contacts with
Auto refusal in `Suite-20261221-151223`. See `Mixed-support-followup.txt`.
Clipboard retention on the static and unclear refusals and parent
retention on the unclear refusal still need explicit confirmation.
Try cancelling a pending Measure pick on a dedicated client where
the reply can be observed in flight. Offline picks complete synchronously.

## Task 14 decisions and commits

The [Task 14 plan](2026-12-20-phase-11-task-14-loot-authoring.md)
landed in `f3b4a59`. Steps 1–3 landed in `4ff0d61` (shared eligibility
and selector XML), `25d47bf` (exact hits and candidates) and `f926d9a`
(bounded previews and private delivery). The [controls amendment](2026-12-21-phase-11-task-14-loot-controls.md)
landed in `16a1a17`. See the [author guide](../Content-XML.md#check-loot-rules)
and [implementation notes](../Scrapyard-Implementation-Notes.md#phase-11-task-14--loot-rule-authoring)
for the final Step 4 behaviour.

- Reload cycles Measure → Loot → Ground. Right-click cycles Inspect →
  Preview → Overlaps. Left-click acts on the aim. Inspect copies one
  validated `<Block ... />` selector. An empty subtype copies the type
  alone. Keep **Matches every subtype of this type** and the definition
  visible until the next Loot action, mode change or exit. Handheld
  feedback goes to the HUD. Typed commands use private chat.
- The wheel selects **Loot rules** for an untracked build. The first
  notch reselects the last paste scan's key, even after that scan is
  gone. `/sy loot clear` or a lost connection forgets it. Further notches
  cycle sets. An explicit choice wins on the same paste. A click
  alone can reuse a key only on the same live group. Tracked pieces
  always use their effective rules. Typed previews of pastes still
  require a named set. Preview shows eligibility and never rolls loot
  or changes inventories. Overlaps filters the same scan and totals.
- Keep the last painted key while browsing. Show loading text after
  15 updates without a flashing bar. Only a fresh click after the
  final choice is drawn can scan it. All three tools share panel
  placement and drawing. Holstering hides the strip and leaves the
  data panel anchored.
- A visible result remains live. Clear it silently after 3,600
  consecutive simulation updates hidden (about one minute). The old
  1,200-update limit now guards lost server contact. Watch confirmations
  do not rescan. Edits and lost access still invalidate results.
  The picker hides the previous scan. In spectator mode the picker
  can be suspended while the previous result is visible. That result
  keeps its watch and checks actual marker replication.

### Task 14 offline retest

Hendrik confirmed the earlier HUD alignment and timing, then reported
the wheel flash and the data panel moving on unequip. The fixes and
the final spectator and status changes passed automated checks.
Hendrik confirmed on 21 December that the final build passed in
**SY11 Loot Feedback Local**. He gave an overall result. The steps
below preserve the retest procedure. There is no separate observation
for each case, resolution or the earlier injected failure.

Use **Load Game → SY11 Loot Feedback Local** (offline Creative, autosave
off, `SY11LootFeedbackCore`). Exit without saving. Earlier Loot worlds
use older builds. Use `/sy tool` if needed.

1. Inspect armour and check that the clipboard survives. Paste the
   selector for a large-grid small cargo container, then the type-only
   selector for the large-grid O₂/H₂ generator. Check the persistent
   wildcard warning after returning from the editor. Handheld status
   is **Inspecting...** or **Scanning...** and can pass in a few frames.
2. On EarthEasyStation compare `ScrapyardExample/BasicLoot` (small cargo
   rule 1) with the separate `LootTrial/Overlap` fixture (rules 1 and 4).
   Check scrolling, totals, markers and holstering in both views.
   The separate **SY11 Loot Wheel Retry Local** injects a first-write
   failure on an earlier build. Keep any result from it labelled as such.
3. With a result visible, scroll to a different set without clicking.
   Enter spectator nearby with the tool still held. Check that the old
   scan and replicated markers remain visible for over a minute without
   a false warning. Return to the character and check the pending
   choice. Cycle through Inspect to cancel it and recover the scan.

### Task 14 evidence

Scratch root is `..\SY-Phase11-Work\Task14`. Each step has a
`StepN\StepN.md` record. Earlier Step 4 checklists predate the final
controls. Use **`Step4\Controls\FeedbackFixes`** for the committed
build, including `Player-checks.md`, `Results.md`, `verified.log` and
`Final\changes.sha256`. All 48 committed files matched the reviewed
snapshot. The installed offline core matched all 268 runtime files.

Fable approved the preceding build. The final change added its six
regression cases, distinguished handheld from typed waiting messages
and corrected spectator handling. Astra cleared the final build.
Both schemas, 4,986 unit tests and 46 isolated game checks passed.
All nine deliberate regressions failed their targeted tests and all
1,617 focused tests passed after restoration.

`Suite-20261221-032646` holds both reports and logs. Run
`2026-12-21T02:27:25.3372515Z` ended with `NEXT passed=40 failed=0`.
Reload `2026-12-21T02:30:50.4241257Z` ended with
`DONE passed=46 failed=0` and `RESULT: passed`. Keen verified live
wheel reselection and rescanning without chat at 03:30:28.4713.
Keen was clean. Torch logged only the two known Workshop HTTP 400
metadata errors. The dev configuration was restored and both Torch
servers are stopped. Forced shutdown leaves graceful unload untested.
The Unlisted core remains at build 16.

## Task 13 closeout

The approved [Step 4 plan](2026-12-18-phase-11-task-13-ground-contact.md#4-integrate-controls-and-drawing)
is `f78bc22`. Step 4c landed in `d67aeaf` and `c6924b5`. The 4d code and
tests landed in `abf68f2`. Check `git status -sb` and `git log -3 --oneline`
and follow the [working agreement](#working-agreement). Both Torch
servers are stopped. The Unlisted core remains at build 16.

### Step 4f decision

Step 4d documentation landed in `f27c8b3`. Hendrik approved the
[4e plan](2026-12-20-phase-11-task-13-depth-and-alignment.md) in
`01a6976` and requested a separate commit for the
[4f observation plan](2026-12-20-phase-11-task-13-parked-rovers.md)
in `70a8597`. No motion limit or mouse input changed in 4f.

Hendrik accepted the 4e player tests. The code and tests landed in
`a9e3239`, followed by the documents in `6f3776b`. Step 4f was
observation only. The approved two-pixel build is unchanged.
The [idle](#step-4f-player-trials) and [movement](#step-4f-movement-trials)
results rule out the proposed increase. Parked losses remain possible.
Any production change needs a separate amendment. The observation
pass changed no production code.

### Step 4f player trials

The idle minimum is complete. Hendrik confirmed the first rover was
on dirt and the second on the deck. Runs 1–4 measured dirt and runs
5–6 the deck. Run 7 was a fresh deck Inspect in a second session.
All seven local host pairs recorded 7,501 consecutive updates each
(about 125 seconds) with the handbrake on. They used matching
43-block chassis, four single-block wheels of 0.75 m radius,
5,752.65 kg total mass and matching suspension settings. No cockpit
control readings were available. Client and server agreed on each
first rejection tick and reason. All 14 captures ended normally.

Run 4 refreshed the dirt rover within 2.8 mm of its run 3 position.
Run 5 inspected a different chassis 61.17 m away. Run 7 was logged as
attempt 1 after the reload, with a new chassis ID 12.26 m from run 6.
The saved station geometry places the wheel hubs outside the station
footprint in runs 1–4 and about 0.669 m over deck armour in runs 5–7.
Surface labels use Hendrik’s confirmation and the recorded positions.

| Run | Action | First loss | Current | Comparison replay |
| --- | --- | --- | --- | --- |
| 1 | Inspect | Chassis angular speed | 14.06 s | 14.06 s |
| 2 | Refresh | Held | Full trial | Full trial |
| 3 | Inspect | Wheel linear speed | 2.05 s | 2.05 s |
| 4 | Refresh | Held | Full trial | Full trial |
| 5 | Inspect | Chassis angular speed | 3.87 s | 3.87 s |
| 6 | Refresh | Wheel axle direction | 2.08 s | 5.68 s, chassis up direction |
| 7 | Inspect | Held | Full trial | Full trial |

Both sets of limits retained two of four dirt trials and one of three
deck trials. The replay delayed run 6 by 216 updates. Times are from
the first server sample. Chassis translation peaked at 4.32 mm or less,
and all recorded position and corner changes stayed under 2 cm.
Wheel speeds reached 0.862 m/s. Only runs 2, 4 and 7 had zero reported
linear speed throughout. Short speed spikes and persistent changes
in orientation can each end a trial. Keep the strict rules. These
observations do not justify the proposed changes.

### Step 4f movement trials

Hendrik confirmed five manoeuvres in order, all on dirt in **SY11
Observe Local**. In the second session, Inspect 1 was the final deck
trial. Inspects 5–7 failed on both sides before binding. The logs do
not identify why. The other five inspections used the same chassis
and wheels as each other, with the idle configuration. Both observers
recorded every update until Clear, including after the first loss.

| Manoeuvre | Inspect | Seat | Action | Current | Comparison replay |
| --- | --- | --- | --- | --- | --- |
| Drive | 2 | 46587 | 46700 | 46417 (−283) | 46417 (−283) |
| Steer with brake on | 3 | 47955 | 47996 | 47874 (−122) | 47878 (−118) |
| Roll without throttle | 4 | 50128 | 50159 | 50060 (−99) | 50160 (+1) |
| Short forward taps | 8 | 52956 | 53017 | 52964 (−53) | 53018 (+1) |
| Drive out and reverse | 9 | 53576 | 53634 | 53583 (−51) | 53666 (+32) |

Seat, Action and crossing times are simulation ticks. Seat is the first
controlled cockpit sample. Action is the first steering or propulsion
command, or handbrake release for the free roll. Parentheses give
updates from action to first crossing. Negative values mean the
selection was already lost. In Inspect 8 the brake came off 31 updates
before the first tap. In Inspect 9 forward input preceded release by
31 updates, so the comparison failed one update after release.

All five real selections latched on the first strict crossing. The
client hid the preview and required Refresh. The first three losses
preceded cockpit control. The other two preceded brake release and
propulsion. The drive began recording with the brake off and failed
on chassis up direction. The other four failed on wheel angular speed
across the axle. At first loss the chassis had moved at most 1.53 mm.
The replay also failed early on drive and steering. No surviving live
selection measured detection delay after deliberate input.

The first short tap reached 0.361 m/s on the following update, over
the 0.1 m/s limit. The last run went 14.32 m from the anchor and ended
1.41 m away. These trials do not establish sustained slow drift below
the speed limit or return to the exact anchor. One offline host cannot
establish guest behaviour. Neither limit set retained all parked runs.
Keep the current limits and the original anchor. No further player
trial is needed to reject these comparison values.

Under `../SY-Phase11-Work/Task13/Step4/Step4f/`, see `Readme.md`.
The first six idle trials are preserved in `Idle-20261220`. The complete
idle archive in `Idle-7` contains 105,014 samples. `Idle7.py` groups by
session and request and maps hubs to station armour. `Motion.py` checks
the 7,112 movement samples in `Motion-20261220`. Each archive includes
raw captures, filtered logs, checksums and per-observer reports.
Astra independently reproduced the crossings including those after
loss, verified both sites and agreed to keep the current limits.

### Step 4f control evidence

The private copy in `Build` and the installed offline copy share
all 254 core files. See `Instrumentation.diff`, `Base.sha256`,
`Instrumented.sha256`, `Install.log` and `verified.log`. No diagnostic
hooks are in the normal build. The isolated dev run in
`Suite-20261220-133303` passed 4,774 units including seven probe
checks. Run `2026-12-20T12:33:40.8626040Z` ended at NEXT 40 and
`2026-12-20T12:37:17.6180928Z` at DONE 46. Keen logged no errors.
Torch logged two known Steam metadata HTTP 400s. The dev config
and mod links were restored and Torch stopped.

Astra independently reproduced the crossings in all 400 samples.
Both dirt observers first rejected on tick 457 after the controlled
turn. All six wheels and the reference exceeded both sets of angular
limits. On loaded tick 2, two wheels exceeded the strict transverse
rate. Four footprint corners shifted about 5 cm against the retained
anchor while the chassis moved less than 1 mm. The comparison rules
would still reject on tick 2. See `Control/Reports` and
`report-checks.log`. The archived tick 3162
disturbance also exceeds both rules at 0.07857 rad/s on the chassis
and 1.04975 m/s on one wheel. Neither fixture establishes parked
retention.

## Step 4e evidence

Evidence is under
`../SY-Phase11-Work/Task13/Step4/Step4e/`. See `Run` and
`Suite-20261220-125134` for the frozen files and test results.
The build, both schema checks, 4,767 units and 46 game cases passed.
Run `2026-12-20T11:52:15.7524000Z` ended at NEXT 40 and
`2026-12-20T11:55:40.7782290Z` ended at DONE 46. Source hashes
matched. Keen logged no errors. Torch had two known Steam metadata
HTTP 400s. The dev configuration was restored. See `verified.log`.
The independent replay used the saved EarthEasyStation pose, all
3,628 blocks, installed block definitions and a synthetic level
surface. The box measured 157.5 × 35 × 122.5 m. Both 4d bottom
outlines matched the calculated corners. The 4e replay checked
20 segments. See `station-Baseline.txt` and `station-Depth.txt`.
Both mock canvases recorded zero managed allocation in 5,000 warm
draws. These timings exclude the game renderer. All 13 deliberate
regressions failed targeted checks. The restored Authoring suite
passed 1,060 cases. See `mutation.log` and `Restored.txt`.

Astra cleared the build for stock testing. Its independent check of
2,000 camera poses found less than 0.001 pixel reprojection error
across 32,533 clipped intervals. The 19-row simulated panel fits both
target resolutions. The maximum stock layout was not measured.

**Stock comparison complete.** Hendrik reported better depth overall
at 3440 × 1440 and asked for thicker dashes and solid grey edges.
The first comparison flagged a camera or trial change. The two
remaining runs each recorded 360 intervals per renderer in the same
4e HUD. Median frame intervals were 16.66–16.67 ms for 4d and
16.67 ms for 4e. Median submission times were 0.050–0.053 ms for 4d
and 0.164–0.168 ms for 4e across the stationary runs. The diagnostic
does not check zoom. See `Compare-player.txt` and `Compare-all.log`.

**Line width confirmed.** Hendrik preferred the thicker lines in
**SY11 Lines Local**. The grey box and faint dashes are two pixels
wide. The amber bottom remains three pixels and the cyan guides one.
The build and all 4,767 unit tests passed. A scratch check verified
dash centring at five angles. See `Widths`, `Widths-unit.log` and
`Widths-dashes.log`. The two-start game run above and the player
comparison predate this change. **SY11 Depth Local** keeps the
original widths. No further timing comparison is needed.

**Player checks accepted.** Hendrik confirmed that 4e looked good
after testing the wider lines. The client log records the load of
`SY11LinesCore` at 13:20:26. All 251 installed core files matched
the checkout. Astra cleared the width change and verified that
reverting either width failed the perspective tests. The player
reported an overall result without a separate record for every
scene and resolution. The independent guest check remains open
for phase closeout.

## Step 4d player checks

Use **SY11 Leader Local** for stock controls and visibility with the
corrected wheel leaders. The offline Creative test copies have the meter
in slot 1 and autosave off. Exit without saving. Keep the 4c baseline
**SY11 Controls Local** intact.

Hendrik confirmed on **SY11 Drawing Local** that moving the amber
bottom revealed the grey live outline and that dots and low/high
labels were visible. On **SY11 Rover Local** the pasted four-wheel
rover lost its trial repeatedly. The diagnostic trace shows small
spikes in off-axis wheel speed, chassis rotation and axle tilt,
including a loss after 4,984 updates on one revision. One larger
disturbance exceeded several limits. The built-in Gold Rover has
four wheels on the chassis grid. Use Hendrik’s pasted rover for
individual hits.

The failure logs cannot establish the range of normal motion. Any
threshold change needs separate review and approval as a 2d amendment.
All limits remain as in 2d. Keep the 4b zero-reset rule until there
is evidence for an independently verified one-notch reversal. Hendrik saw the
reset warning while scrolling. The rover build has no raw input log.

**Host timing complete.** Hendrik ran **SY11 Timing Local** on
EarthEasyStation and confirmed completion. See `Host.md` for the
360 recorded actions. Timing simulated clipboard delivery.

**Leader player checks.** Hendrik confirmed Terrain ticks and Grid
ticks on a deck, matching pastes after quick scrolling, Shift-wheel
and Shift-click, and a matching paste after a tool adjustment followed
by `/sy ground copy`. These are player observations. The stock log
confirms the build loaded. No clipboard contents were logged.
No further Drawing, Rover or Timing run is needed on this build.
Keep the [Step 4 acceptance record](2026-12-18-phase-11-task-13-ground-contact.md#acceptance-and-evidence)
separate from any later two-minute trial under amended limits.

Retain the [Task 12 player checks](#next-steps) and the
[independently replicated guest check](#open-player-checks) for phase
closeout.

## Step 4d evidence

Under `../SY-Phase11-Work/Task13/Step4/Step4d/FableFollowup/` see
`Run`, `Suite-20261220-120349`, `run-verified.log` and `physics.log`.
The build, both schema checks, 4,746 unit tests and 46 Torch cases
passed. Run `2026-12-20T11:04:37.2267746Z` ended with NEXT at 40 and
`2026-12-20T11:08:04.6453983Z` ended with DONE after six more. All
249 runtime and 341 additional files matched the run manifests.
Keen logged no errors. Torch logged the two known Steam metadata
HTTP 400s. The dev configuration was restored and Torch stopped.

Fable found that a reused trace could pair a wheel failure with a
later chassis ID. The regression failed before the fix. The trace
now keeps the original member, reason, value and limit together.
New drawing tests check projected bottom corners, viewport and panel
cuts, visibility, labels, dot priority, partial surveys and minimum
gap. The perspective tests use independent expected pixels. The
tested mix of warnings fits at both resolutions on the simulated
canvas. The largest reachable layout and stock font metrics still
need checking in 4e. See `FinalReplay/replay.log` for the 15 previously undetected
regressions and one trace regression. Each failed a targeted test.
All 1,039 Authoring tests passed on restoration.

Fable independently rebuilt the reviewed files and passed all 4,746
unit tests. Of 43 additional changes tried in scratch, 22 failed tests
and 21 went undetected. These reveal gaps in test coverage. Carry
camera crossings, marker priorities, panel limits, invalid axles and
failure attribution into the 4e checks.

### Earlier 4d builds and player evidence

The installed Leader local copy matches all 249 runtime files from
`Near`, before the diagnostic fix. Drawing matches the earlier `Final`.
The installed Timing copy changes three files and adds the driver.
Both installed manifests end in `-Near.sha256`. The original Rover
diagnostic is based on `Leader` before the Near fix. See `Diagnostic`,
`Combined`, `Final`, `Leader`, `Near` and `Suite-20261220-110438` in
the parent Step4d directory.

- **Motion.** On tick 456 the controlled quarter turn retained all six
  markers. On 457 both observers measured 0.02144 rad/s on the chassis
  against 0.01 rad/s. The selection stayed invalid through 464. The
  separate loaded tyre turned and slipped in contact for 120 ticks.
  See [the results](../Scrapyard-Implementation-Notes.md#step-4d-world-drawing-and-movement)
  and `Near-physics.log`. No motion limit changed.
- **Automated.** The clean build, both schema checks, 4,729 unit tests
  and 46 Torch cases passed. Run `2026-12-20T10:05:19.9236529Z` ended
  with NEXT at 40 and `2026-12-20T10:08:44.6734813Z` ended with DONE
  after six more. Keen logged no errors. Torch logged the two known
  Steam metadata HTTP 400s. The dev configuration was restored.
  Eight deliberate regressions failed targeted checks on `Final`.
- **Review.** Astra found that a wheel leader could cross an extremum
  label and that both rectangles could use the live pose without a
  test failing. `Leader` checks the path of labeled and fallback ticks
  against existing labels and reserved points. Tests now measure the
  projected displacement of the predicted bottom against the fixed
  live reference. All three deliberate regressions failed and all
  1,017 authoring tests passed after restoration. Astra cleared both
  findings and reproduced a missing tick 2, 5 or 8 pixels from an
  extremum. `Near` lets the endpoint share a point marker’s space
  while protecting captions and panels. Four deliberate regressions
  failed and 1,022 authoring tests passed after restoration. A mutation
  affecting only the opposite side survived the one-sided test. Three
  mirrored cases in scratch caught it. All 1,025 scratch cases passed
  after restoration. Astra cleared the three drawing findings. The
  mirrored cases were then added to the checkout. The build and all
  4,732 units passed with unchanged runtime and in-game test sources.
  See `Mirror-output.txt`.
- **Timings.** `Host-evidence.txt` records 30 trials per action and
  condition, with forced B and a simulated 21-update inbox delay.
  All C adjustments reached the first usable draw in the same update
  with no server calls or reply. B took two updates idle and 23 queued.
  Both modes took four updates for Inspect and Copy idle and 25 queued.
  Astra independently reproduced the timing statistics and cleared
  the mirrored tests. The original guest score and separate guest
  checks stand.

## Step 4c — Controls and HUD

The local session now offers **Measure and Ground**. Reload switches
tools. In Ground, left-click a grid to go from Select to Adjust.
Wheel steps are 0.25 m or 0.01 m with Shift. Shift + left/right click
raises/lowers by 0.25 m. Looking away keeps the target. Left-click
rechecks and copies the displayed draft. Right-click clears an idle
trial or cancels pending handheld work. Typed commands still work
without the item. A pending typed Ground request pauses both tools
for up to 600 ticks. See [the controls](2026-12-18-phase-11-task-13-ground-contact.md#using-the-authoring-tool).

- **Native paste.** Both tools pause on entry and through preview
  removal. Hendrik approved Esc or slot 0 for an attempt with no
  observed preview. A live grid still blocks input. Require release,
  a neutral sample, a successful actionable draw and a fresh press.
  A tracking fault blocks handheld actions for the session and directs
  the player to chat. A blocked wheel alone cannot swallow the first
  fresh mouse click. Preserve the [4b wheel reset rule](#step-4b--stock-client-input-probe).
- **HUD.** A cyan bar marks the tool title and Ground section. Parent
  and Measured keep their role colours. Each wrapped warning, error or
  clipboard confirmation has one continuous bar. Controls and ordinary
  readings have none. Copy keeps Adjust and the step sizes in place,
  dims unavailable controls and changes Clear to Cancel. `Copying…`
  uses the confirmation row. Showing the draft again as Requested
  briefly shifted every reading below it. Keep Requested for genuine
  server adjustments.

### Step 4c evidence

Use `../SY-Phase11-Work/Task13/Step4/Step4c/` beside the checkout.
The installed `SY11ControlsCore` in **SY11 Controls Local** matches the
final `Progress` snapshot. It is a copy, so later checkout edits need
a fresh local deployment before player tests. This is an offline
Creative world with autosave off. Use slot 1 and exit without saving. Keep the 4b
probe world and the original build 20 world separate.

- **Stock client.** See `Bars-player-trials.md` for the sequence across
  Controls, Bars and Progress. Hendrik confirmed both R switches, strip
  fit, title bars and Ground error feedback. Measure stayed in parent
  selection during paste with no parent. With a parent it retained
  that grid, Child mode and Fixed placement. Ground preserved Select
  through a held placement click and accepted the next fresh Inspect.
  Adjust survived right-click, blocked and valid placement, Esc and
  slot 0. Ctrl+wheel moved the preview. Shift-click worked both ways.
- **Clipboard.** One regular and one Shift notch while looking away
  ended at 0.26 m. The real paste matched `GroundOffset="0.26"`.
  Hendrik noticed flicker on Bars and confirmed two stable copies
  after the Progress fix. Failed Ctrl+C aimed at empty sky paused the
  tool and blocked R. Slot 0 restored the draft and a fresh Clear
  worked. Empty native Paste, physical gamepad and live remaps were
  not tested. Hendrik prefers to skip remaps.
- **Automated.** All 22 committed files match
  `Suite-20261220-012548/changes.sha256`. The clean build, both schema
  checks, 4,702 unit tests and 46 Torch checks passed. Run
  `2026-12-20T00:26:29.3343513Z` ended with NEXT at 40 and
  `2026-12-20T00:29:58.9374747Z` ended with DONE after six more.
  Keen logged no errors. Torch logged the two known Steam metadata
  HTTP 400s. The dev configuration was restored. The direct host and
  loopback guest used simulated input and clipboard delivery.
- **Review.** Astra's final review passed 250 focused tests. Reinstating
  the duplicate row caused five failures. The 37 checks in
  `ReplayProgress/Replay.log` include offline layout comparisons at
  1920 × 1080 and 3440 × 1440. See `Progress-verified.log` for the
  hash checks and matching report and log excerpts. The live retest
  covered Copy and failed native Copy recovery on the final revision.
  The earlier paste trials ran on Bars.

## Step 4b — Stock-client input probe

**Decision on 19 December.** Hendrik approved the
[shared native paste guard](2026-12-18-phase-11-task-13-ground-contact.md#shared-native-paste-protection)
for Measure as well as Ground in 4c. In build 20,
right-clicking during paste switched Measure to Child.
After returning to From, placing the grid also triggered a pick or
pick error. The [4c retest](#step-4c-evidence) passed. Commit `f6c7b74`
combined the 4b probe, tests, plan amendment and handoff because
production code was unchanged.

The [probe](../../tests/probes/ScrapyardInputProbe/README.md) recorded
input, simulation and drawing in **SY11 Input Local**. It has no
tool actions and logs no clipboard contents. Hendrik checked the real
Measure tool separately in **SY11 Motion Local**. The four trial reports
under `../SY-Phase11-Work/Task13/Step4/Step4b/Stock/` are
`Wheel-trials.md`, `Spin-shift-focus.md`, `Camera-controls.md` and
`Pause-and-paste.md`. Keep the raw recordings outside the checkout.

- **Wheel.** Both reversal orders confirmed +120 away and −120 toward
  per notch on the tested client. Fast turns included −240 in one
  sample. Alt-Tab with the wheel still returned totals of either sign
  to zero. Position (−1, −1) accompanied observed resets, but scaling
  and missed updates remain unproven. Keep the 4a discontinuity and
  zero-reset rules, hint, Shift-click fallback and neutral rearming.
  One quick-spin replay lost two genuine steps (0.50 m) under this
  rule. Review a change to this assumption as a 4a follow-up first.
- **Controls.** Third-person zoom responded to Alt with Look Around.
  Ctrl alone did not zoom. Ctrl+Alt affected turning speed. Physical
  R edges and holds remained visible while the Reload action was
  inactive. Use the actual assignments and suppress competing inputs.
  Hendrik skipped remaps. Gamepad-last, missed samples, partial turns
  and delayed B replies have simulation or fixture coverage only.
- **Pause.** Registering for AfterSimulation enabled UpdatingStopped.
  The production session already registers for both phases. The
  corrected probe saw one pause and 290 intervals without a tick.
  Two menu scrolls reached input while the simulation was stopped.
- **Paste.** Nine grid previews first appeared in sampled counts two
  inputs after Copy or Paste. Closing preceded the last preview input.
  Removal followed it, sometimes with a button still down. The block
  builder flag stayed off. The shortest preview spanned 18 inputs.
  A whole preview between samples and a missed closing sample were
  simulated. Missing all events and counts let a competing Inspect
  through in a scratch test. Keep affected gestures disabled when
  protection cannot be established. Retain typed commands and bring
  uncertain recovery paths to Hendrik.

The corrected probe passed 13 diagnostic tests. The isolated suite
`Suite-20261219-174948` passed 4,647 unit tests and 46 Torch checks.
The probe ran only in the stock client. Astra reviewed the results.

## Step 4a — Engine input rules and tests

Commit `b856d3c` implements the [Engine input rules](2026-12-18-phase-11-task-13-ground-contact.md#4a-engine-input-rules-and-regression-tests).
Ground clicks bind to the displayed prediction. Cancel takes effect
before delivery. Only the newest eligible Copy may write. Handheld
Refresh leaves other clipboard requests alone. A valid typed Measure
command cancels pending handheld Ground work. Opening chat cancels
handheld Ground but preserves Measure's existing delivery. A syntax
error alone withdraws clipboard permission.

Astra approved the final files after Fable's review. The fixes discard
conflicting presses in one batch, preserve Measure's first eligible
click after a typed reply and retire sampled input on access loss.
Wheel reversals still validate each step. A batch that returns to the
displayed offset before dispatch keeps the prediction and sends
nothing. Wheel and Shift-click now give the same advice when movement
prevents refresh. A successful adjustment clears the previous error.

### Step 4a evidence

Use `../SY-Phase11-Work/Task13/Step4/Step4a/AfterFable/` beside the
checkout. All ten committed files match `Suite-20261219-145823/changes.sha256`.
The clean build, both schema checks, 4,647 unit tests and 46 Torch
tests passed. Run `2026-12-19T13:59:40.0339666Z` ended with NEXT at
40 and `2026-12-19T14:03:25.9640652Z` ended with DONE after six more.
Keen had no errors. Torch logged the two known Steam metadata HTTP
400s. The dev configuration was restored.

The direct host and loopback guest each received six wheel hits,
adjusted locally and verified `GroundOffset="0.5"` in the test sink.
The fixture supplied input, presentation, connection and clipboard.
Independent replication, physical input and graceful unload remain
untested by this run.

The final revision added 37 cases after Fable's review. Thirteen failed
before the fixes (`red.log`). All 956 focused tests passed (`green.log`).
All 254 original Fable checks passed on replay (`FixesReplay.log`),
including 720,000 simulated input frames. The tests caught all 23
deliberate faults in `Mutate.log`. All 193 delivery cases passed again
after restoration.

## Step 3 — Ground delivery and tests

Commit `f3e211c` delivered Ground results under the
[local adjustment plan](2026-12-18-phase-11-task-13-ground-contact.md)
in `b1d56a0`. Earlier commits added reusable terrain fits (`b77d12e`),
server scheduling (`b313017`), trials and drafts (`58271de`), refresh and
Copy verification (`bf33b89`) and [regressions](#step-2d-regression-tests)
(`13193c9`).

- `/sy ground` and `/sy measure ground` remain distinct. Ground v1 uses
  the secure report channel. Measure stays at v6. Both share pick
  throttling. The server drains new requests after `GroundService.Update()`.
- The original timing rules retained A. [Hendrik chose C](2026-12-18-phase-11-task-13-ground-contact.md#decision-after-the-multiplayer-probe)
  for immediate local adjustments against the server fit. Guests never
  sample terrain. To fit 4,096 bytes the encoder removes optional points
  while preserving seven. If necessary it retries with server adjustments
  (B) and refuses if required data still does not fit. Copy requires
  a fresh server check. Only the latest eligible action may write
  `GroundOffset`.
- Fable’s findings 1–4 are fixed. Malformed fits end the request
  immediately. Ground and Measure share one Busy reply per guest per
  15 ticks. Further Busy replies are suppressed, so those requests
  can time out. If movement interrupts a typed Copy, the author
  receives one private message. A packet
  refusal releases the matching trial and watch.
- The six regression cases cover the original motion anchor after
  verified Copy, the seven-point minimum, host pick throttling across
  tools, invalid unrelated commands cancelling Copy, one denial per
  session and `Closed` after `Moved`.

### Step 3 evidence

Use `../SY-Phase11-Work/Task13/Step3/AfterFable/` beside the checkout.
All 33 files in `f3e211c` match `Suite-20261219-113035/changes.sha256`.
The build was clean. Both schemas, 4,518 unit tests and 46 Torch tests
passed. Run `2026-12-19T10:31:13.4932723Z` ended with NEXT at 40 and
`2026-12-19T10:34:47.2403099Z` ended with DONE after six more. Keen
had no errors. Torch logged the two known Steam metadata HTTP 400s.
The dev configuration was restored.

The direct host and loopback guest each received six wheel hits,
adjusted locally and verified `GroundOffset="0.5"` in the test sink.
The fixture supplied the connection and clipboard. The 5 cm cart move
again hid the preview before the server notice. Refresh was requested
19 ticks after the move and returned a placement for review without
a second write. Graceful unload remains untested.

All 27 of Fable’s probes passed on replay (`OriginalProbes.log`).
The tests caught all 11 deliberate faults in `Mutations.log` and all
95 focused cases passed after restoration. Astra independently ran
those 95 cases and caught five additional deliberate faults.

## Step 2d regression tests

Use `../SY-Phase11-Work/Task13/Step2d/RegressionFollowup/` beside the
checkout. All three files in `13193c9` match `changes.sha256`.
`Suite-20261219-092825` passed 4,423 unit tests and 46 Torch tests.
Run `2026-12-19T08:29:26.7830919Z` ended with NEXT at 40 and
`2026-12-19T08:33:05.8529113Z` ended with DONE after six more.
Both schemas passed. Keen had no errors. Torch logged the two known
Steam metadata HTTP 400s. The dev configuration was restored.

The 87 Ground Copy cases include all eight scratch probes, a faulty
`Verified` reply and independent changes to slope and height variation
limits and static status. A rejected placement that becomes valid
requires review and another explicit Copy. A reply for the wrong
offset leaves the draft and clipboard intact and requires refresh.
The motion tests cover roll, absolute hub drift, relative axle tilt
and a direct Refresh while moving.

The suite caught all 11 deliberate faults in `Mutations.log` and 23 of
25 in Fable's overlapping set (`Fable-mutations-new.log`). Removing
either the displayed failure-code check or the displayed offset check
alone left another guard in place. The tests caught each paired removal.

The selected dirt rover kept six markers during the controlled turn.
After the cart moved 5 cm, the client hid the preview and markers
before the server reported `Moved`.
The next request refreshed the placement for review without another
write. Both observers shared the host's grid reader and motion data.
The [step 3 run](#step-3-evidence) repeated the cart check.

## Step 2d evidence

Use `../SY-Phase11-Work/Task13/Step2d/FinalCoverage/Verified/` beside
the checkout. All 16 blobs in `bf33b89` match `changes.sha256`.
`Suite-20261219-004216` recorded 4,411 unit passes and 46 Torch passes.
Run `2026-12-18T23:43:32.2495831Z` ended with NEXT at 40 and
`2026-12-18T23:47:11.4391570Z` ended with DONE after six more.
Both schemas passed. Keen had no errors. Torch logged the two known
Steam metadata HTTP 400s. The dev configuration was restored.

On dirt and on the station deck, each rover stayed selected for 120
ticks with six wheel markers and verified `GroundOffset="0.25"` on
the first Copy into the test sink. This run did not exercise guest
delivery, HUD rendering, the system clipboard or graceful unload.

All 15 original deliberate faults were caught. The clean rerun passed
75 Copy cases. The Authoring suite caught 37 of Fable's 46 mutations.
Fable reproduced that result. These counts apply only to those lists.
The final review supersedes the explanations in `Evidence.md` for
`copy-code-displayed` and `presented-visible`. Both can be tested.

After commit, the real `tests/probes/ScrapyardGroundProbe/stage.py`
produced `PostCommit/`. All 17 inputs, 210 package files and 667
shared source files matched the reviewed staging. Only the scratch
snapshot included `status.txt` and `changes.diff`. The probe build was
clean and 107 focused tests passed. Nothing was uploaded.

## Ground contact calculation

The original plan landed in `bddfd3b` and step 1 in `59bf14b`. All 18
committed files matched the reviewed snapshot. The terrain fit is shared
with the planner. Wheel support is read independently.

Under `..\SY-Phase11-Work\Task13\Step1`, `AfterFable\Suite-20261218-162646`
records 4,227 unit passes and 46 Torch passes. The first run
`2026-12-18T15:27:34.2162451Z` ended with NEXT and 40 passes.
Run `2026-12-18T15:30:53.2387584Z` ended with DONE after six more.
Both schemas verified. Only the two known Steam metadata HTTP 400s
appeared in the error logs.

- The truck and bridge matched independent planner calls at 10 and
  66 samples. With test budgets of seven surface calls and five
  reductions per tick, their previews took 45 and 366 ms of wall
  time over multiple ticks. These times include waiting for ticks.
- The six-wheel cart returned all six contact points on the deck
  and all six on bare terrain, using 18 casts each. The in-game test
  now requires all six and checks depth and lateral distance. Hits
  were about 0.67 m below the hub on deck and 0.72 m on terrain.
  The largest lateral offset was under 1.25 mm. No client markers were
  drawn. Slopes, mixed supports, lifted tyres and nine wheels have
  simulated coverage only for the wheel survey. Retrying eight tyres
  used all 24 columns and 72 casts.
- The baseline and revised planner gave byte-identical results and
  terrain queries in 320 quick and full cases. Alternating batches
  of 200,000 standing calculations on synthetic terrain measured
  0.09 microseconds more per quick look and 0.12 more per full fit
  (9.5% and 4.2%). See `final-parity.txt`. Scratch tests caught losing a
  tilted extremum, reversing a tilt term and accepting another grid's
  underside. All 184 targeted tests passed again after restoration.

Astra cleared the first implementation with two follow-ups. The
preview now releases both references to the surface array on completion
and stops if the planet disappears after map setup. Both new
regression checks failed on the earlier code and passed on the final
code, including a scratch inspection of the 99,855-point array.
A fresh Astra recheck cleared the fixes and final run. See
`recheck.diff`, `invalid-before.log` and the retention logs.

Fable found that an unresolved tread retry could leave a false gap
under the hub on a slope. A gap now requires confirmation at every
required probe and excludes the terrain resting offset. Seven of the
ten slope tests failed on the previous code. All ten passed after
the fix. A scratch check with a one-column limit also left a skipped
retry unresolved. See `AfterFable` for the comparison and final suite.
The mixed-surface, budget and array-release tests now run in the
regular unit suite. All 12 Measure readings for the cart, dirt,
slope, air and mixed fixtures matched the earlier run after removing
timestamps and entity IDs. Astra cleared the wheel fix and final
suite. Fable confirmed the blocker was resolved and found no new
blockers. Forced stops leave graceful unload untested.

Survey wheels on verified completion only. Treat ray
failures as missing evidence and discard stale markers on movement.
Use “Gap at probes” for a confirmed clearance. On a cross slope the
uphill edge of a tyre can still rest outside the sampled bands.
This is a limitation identified by review and awaits a live check.
Keep the Task 12 player checks below open for phase closeout.

## Build 20 muted steel checks

The [muted steel plan](2026-12-18-phase-11-task-12-muted-steel.md)
landed in `c3ddc19` and the code and tests in `a8d64d5`. All ten
committed files matched the final test snapshot.

The local `SY11MotionCore` matches all 223 files of
`..\SY-Phase11-Work\Task12\Meter-20` (manifest SHA-256 begins
`50F10CFB7F95`). The upper-right meter uses muted steel. Parent is
pale blue, Measured and its timer are sand, warnings are amber and
copy confirmations are green. Read the next placement by its name.
Projected labels, 3D outlines and typed alerts keep their colors.

In **SY11 Motion Local**, Hendrik reported the Gold Rover check looked
fine and confirmed the red same-group error was readable against
bright terrain for five seconds. The client was configured for
3440 × 1440 at 100%. Hendrik also confirmed the bridge and wagon
color check, including the distinction between Measured and the
ownership warnings after unequip. The smallest combined warning and
1080p have automated coverage only on this build.

Under `..\SY-Phase11-Work\Task12`, `Suite-20261218-140356` records
4,194 passing unit tests and 45 Torch cases. The first run
`2026-12-18T13:04:46.2326343Z` ended with NEXT and 39 passes.
The reload `2026-12-18T13:08:06.8262288Z` ended with DONE and six
additional passes. Both schemas verified. The only logged errors
were the two known Steam metadata HTTP 400s.

See `Steel20` for the scratch comparison with build 19. At both
1920 × 1080 and 3440 × 1440, all 150 simulated draw calls per
resolution matched in order, geometry, font, scale and text. The
142 panel calls changed color. The eight projected label and chat
calls matched exactly. All 27 simulated adapter cases passed on each
build. Two additional checks covered the combined warning at scale
0.52. Tests caught swapped Measured and warning colors and a change
to the shared bright amber in separate scratch runs. Astra cleared the
implementation and evidence on independent review.

Fable found no blockers. After review, the unit suite gained checks
for the background, ruler, Measured color and combined warning at
both resolutions. `HudPanel.Draw` now requires an explicit accent
for a ruler or timer. The local package above predates this change.
All simulated draw calls still match the playtested build exactly.
See `Steel20\PostReview` for the final snapshot, comparison and
deliberate regressions, including a timer drawn in the warning color.

`Suite-20261218-141443` records 4,197 passing unit tests and 45 Torch
cases after review. Run `2026-12-18T13:15:53.9995283Z` ended with
NEXT and 39 passes. Run `2026-12-18T13:19:26.5383491Z` ended with
DONE and six more passes. Both schemas verified. The only logged
errors were the two known Steam metadata HTTP 400s.

## Build 19 Parent checks

The [Parent plan](2026-12-18-phase-11-task-12-parent.md) landed in
`c701332`. The build 19 code and tests, including the debug trace
correction, landed in `fcfd397`. All 28 committed files matched the
final test snapshot.
The local `SY11MotionCore` matched all 222 files of
`..\SY-Phase11-Work\Task12\Meter-19` (manifest SHA-256 begins
`FAFFD1D6877A`). Use `/sy measure parent` or `/sy measure parent as`
with a structure ID. The former keyword has no alias. Older test
observations below use the terminology of the build tested.

In **SY11 Motion Local**, Hendrik confirmed that selecting the Earth
station in chat showed **Parent** and **[P] Parent**. With the named
Hangar #01 frame, picking the station as its own child gave the red
parent group warning and kept the definition visible. The old
selector gave an ordinary syntax error and kept that selection.

Under `..\SY-Phase11-Work\Task12`, `Suite-20261218-131355` records
4,188 passing unit tests and 45 Torch cases. The first run
`2026-12-18T12:14:41.1734786Z` ended with NEXT and 39 passes.
The reload `2026-12-18T12:18:01.2781105Z` ended with DONE and six
additional passes. Both schemas verified. The only logged errors
were the two Steam metadata HTTP 400s. See `Parent19` for the
snapshot, 25 simulated adapter cases, font checks at both resolutions
and three detected regressions in scratch. The 1080p check for this
build used font metrics. The last 1080p player check was on build 18.
Astra cleared the implementation and test evidence on independent review.

Fable found no remaining player-facing From labels. After that review,
the debug trace changed to print Parent. The remaining source edits
were comments and one test diagnostic. The local playtest package
above still contains the original debug trace. The revised code
passed 4,188 unit tests, 45 Torch cases and both schemas in
`Suite-20261218-132504`. Run `2026-12-18T12:25:44.8677427Z` ended
with NEXT and 39 passes. Run `2026-12-18T12:28:58.2522505Z` ended
with DONE and six more passes. The only logged errors were the two
known Steam metadata HTTP 400s. See `Parent19\PostReview` for the
snapshot and 16 comparisons of the old and new trace callbacks.

## Build 18 HUD check

The [approved HUD plan](2026-12-18-phase-11-task-12-stable-hud.md)
landed in `db84993` and the code and tests in `56ab570`.
The local `SY11MotionCore` matched all 222 files of
`..\SY-Phase11-Work\Task12\Meter-18` (manifest SHA-256 begins
`215796D87DF1`). Only `ToolControls.cs` changed in the runtime package.
Hendrik requested five seconds for handheld errors after trying build
17. This supersedes the plan's 180 ticks for errors. Copy confirmations
still use 180 ticks and the Measured preview still uses 1,200 ticks.
Hendrik saved **SY11 Motion Local**. The meter, slot 1 and four test
grids were still present. Keep that save for Task 12. Use
[SY11 Controls Local](#step-4c-evidence) for the 4c baseline.

Hendrik confirmed the five-second red error. When he put the meter
away, From and Measured stayed visible. Measured cleared at expiry.
With the bridge as From and the wagon as Measured, the owner, split
and duplicate-slot warnings kept their position and style on unequip.
Hendrik then used chat with the meter away to measure the bridge
from the wagon. The details and warnings kept their position and
style when he equipped the meter again.
On the Earth station, the Hangar #01 definition and warning stayed
visible in the same position and style through unequip and re-equip.
With the ordinary station frame restored, Hendrik measured the Gold
Rover and kept the meter equipped. The amber line and detail rows
stayed in place when the cyan confirmation cleared. His clipboard
paste contained a Ground pin with yaw 90.0062°, X 74.99414 m and
Z −34.9900436 m. The client configuration showed 3440 × 1440 at 100%.
Hendrik confirmed both panels were readable at 1920 × 1080 at 100%
without clipping, overlap or unexpected movement as the confirmation
expired and he put the meter away. The client configuration confirmed
he restored 3440 × 1440 at 100%.

Hendrik picked the Earth station as its own child. The red guidance
appeared in the HUD and From stayed selected. Switching to Fixed and
measuring the Gold Rover replaced the error with a cyan confirmation.

The specific Support unclear caption and Fixed retry have automated
coverage. Check them in the client if another target gives uncertain
support. Leave the docked ships alone. Movement of extra notices about
motion, footprints or missing grids remains unverified.

Under `..\SY-Phase11-Work\Task12`, `Suite-20261218-125719` records
4,185 passing unit tests and 45 Torch cases. The first run
`2026-12-18T11:58:04.7227464Z` ended with NEXT and 39 passes.
The reload `2026-12-18T12:01:24.6229809Z` ended with DONE and six
additional passes. Both schemas verified. The only logged errors were
the two Steam metadata HTTP 400s. See `Stable18` for the snapshot,
25 passing simulated adapter cases and the deliberate copy timer
regression caught in scratch. Astra cleared build 18 on independent
review. No Workshop update is approved.

## Build 17 HUD check

The local `SY11MotionCore` matched all 222 files of
`..\SY-Phase11-Work\Task12\Meter-17` (manifest SHA-256 begins
`E52FB455FC30`). This build includes the 18 December review fixes.
Hendrik confirmed one red error in the upper right after clicking
empty sky in From. It cleared after about three seconds without a
bottom alert or chat message.

Under `..\SY-Phase11-Work\Task12`, `Suite-20261218-115818` records
4,185 passing unit tests and 45 Torch cases. First run
`2026-12-18T10:59:00.4921725Z` ended with NEXT and 39 passes.
Second run `2026-12-18T11:02:19.3403728Z` ended with DONE and six
additional passes. The two Steam metadata HTTP 400s were the only
logged errors. Both schemas verified. See `Stable17` for the reviewed
snapshot, 25 simulated adapter cases, four additional tests, White
font metrics and five deliberate regressions detected. Astra cleared
the result for stock-client testing. Keep code and document approvals
separate. No Workshop update is approved for build 17.

## Build 16 results

Hendrik passed nine offline workflow checks on **build 16** and
completed the display checks with one concern at reduced UI scale.
Step 4 help and tests landed in `6f85606` on `master`. The client used
the staged build, which predates the 18 December review fixes on
`master`. Dedicated Creative and Survival tests covered admin access,
guest restrictions and access restored after restart. See the
[remaining checks](#next-steps) before closing Task 12.

## Offline client results

Hendrik tested **SY11 Motion Local** as the offline Creative host.
Autosave was off. The client was configured for 3440 × 1440 at 100%
UI scale with LMB and RMB. The save used `SY11MotionCore` and
`SY11MotionExample`. All 219 core files matched
`..\SY-Phase11-Work\Task12\Meter-16\ScrapyardCore.sha256`.
Keep this save for local tests. Leave the example, older saves and
standalone probes alone.

The [automated evidence](#step-4-evidence) is separate. The twelve
player pastes and observations are in
`..\SY-Phase11-Work\Task12\Offline16\Player-checks.txt`.
The client log `SpaceEngineers_20261218_101717489.log` records the core
load and the Rail Bridge 1A spawn with seed 110.

| Passed check | What Hendrik observed |
| --- | --- |
| 1. Help | With the meter in slot 1, the help row listed LMB, RMB and Shift + RMB. Both strip lines stayed visible in chat. |
| 2. Empty From | LMB and Shift + RMB left the pasted marker unchanged. The tool showed the missing-parent guidance and chat suggested `/sy measure from`. |
| 3. Two children | The station stayed selected and the tool stayed out of chat. The two Ground pins had Z offsets of -25.0010777 and -34.9883232 m. The requested targets were SY Blue Thin Feet and SY Gold Rover. Exact displayed names were not confirmed. |
| 4. Placement | Each handheld paste matched its chat counterpart exactly. Auto and Ground matched the second child pin. Fixed preserved the full pose. Holding Shift worked and the Ground warning appeared. |
| 5. Shared selection | Chat From reset placement to Auto and worked with the tool. A typed Fixed measurement used the tool-selected parent and left Auto selected. |
| 6. HUD and input | Grip, model, rear display, button positions, hidden HUD, temporary keyboard binding, held input, chat and pause passed. The preview expired without restarting across unequip. From remained. The red miss alert cleared after about three seconds. |
| 7. Restrictions | The wagon showed owner and split advice. Selecting the bridge added the duplicate-slot warning. Both directions preserved the clipboard. Using the Hangar #01 frame on the station showed the named definition and a warning that persisted after unequip. |
| 8. Duplicate grant | `/sy tool` refused a duplicate and exactly one meter remained in inventory. |
| 9. Explicit parent | Clicking the wheelbarrow on the truck with From empty gave `No parent`. Selecting the truck, then the hangar, yielded two distinct Fixed pins in Auto. Each handheld paste matched its chat counterpart exactly. |

For check 9, `/sy structure "(NPC-SY) Hangar #01" seed 110 here`
provided the truck and wheelbarrow. With the wheelbarrow still on the
truck, switching From to the hangar changed the reported X, Y and Z
offsets by approximately −4.001, +2.500 and +5.000 m respectively.

**Build 16 usability concern.** Hendrik found it odd that warnings moved
and changed style on unequip. The tool panel currently gives way to
the ordinary preview labels in build 16. Build 17 addresses this.

**10a.** At 70% UI scale and 3440 × 1440 (verified in the client configuration),
Hendrik reported that the panels were readable and the labels floated
“a bit oddly”. The observation is consistent with the known UI scale
limitation. The direction and size of any offset were not measured.

**10b passed.** For the 1920 × 1080 test at 100%, Hendrik confirmed
that both panels were readable without clipping or overlap and the
floating labels aligned again. The client configuration showed
3440 × 1440 at 100% after the test.

## Next steps

These are deferred Task 12 checks. See [Start here](#start-here--task-16)
for current work.

- Retry cancellation when a pick stays pending long enough to observe.
- Check hosted play, live promotion and demotion, a direct transfer
  between players and privacy with a second client. The dedicated
  session used one client, server restarts and a cargo container.
- Controller tests require hardware that Hendrik does not have.
  Rendering cost and the [other player checks](#open-player-checks)
  are still open. Keep hosted and dedicated results separate.
- Obtain approval for each step and commit. Publish only on request.

See the [meter guide](../Content-XML.md#use-the-sy-authoring-tool),
[installation notes](../Scrapyard-Implementation-Notes.md#install-the-sy-authoring-tool)
and [full stock-client checklist](2026-12-16-phase-11-task-12-authoring-tool.md#stock-client-checkpoint)
for the remaining cases, including hosted play and rendering cost.
When using the older checklist with build 19 or later, read **From**
as **Parent** and select the parent with `/sy measure parent`.
Use `/sy measure parent as <structure>` for a named frame.

### Dedicated client after the offline pass

On 18 December Hendrik approved the exact offline build 16 for Unlisted
core `3856055120`. Steam confirmed the update and Unlisted visibility.
The SHA-256 of `Meter-16\ScrapyardCore.sha256` is
`D5F9FB69E5A2010FB4361C91FF7373A06D99BD82C67369325D90497D6A94CF55`.
The player server downloaded the core. After a Steam refresh the client
and server matched all 219 core and 21 example files. Neither the example
nor the probe was published. See `..\SY-Phase11-Work\Task12\Dedicated16`.

**Admin16 stopped.** The player server ran the new
Creative test copy `SY11 Meter 16`, autosave off. A password-protected
start verified the loopback bind. After restart the game port was
`127.0.0.1:27017`, no password. Keen recorded Game ready at 10:53:04.
The client registered the Workshop script at 10:54:24. The server
accepted `/sy tool` at 10:54:53 and Hendrik confirmed the grant.
He confirmed the HUD appeared and RMB switched modes immediately after
equip. The server refused a duplicate at 10:55:47.
With Hangar #01 selected, Hendrik pasted distinct Fixed pins from Auto
for the truck and the wheelbarrow on the floor. The hangar stayed
selected and neither handheld measurement produced chat output.
For the wheelbarrow, each handheld paste matched its chat counterpart
exactly in Auto, Fixed and Ground. Shift-click worked in Fixed. Ground
gave yaw 89.43362 and the pitch and roll warning appeared.
Cancellation remains inconclusive. Hendrik pasted XML after immediate
unequip on loopback. A pending request at unequip was not established.
After reconnect, Hendrik confirmed that the existing shortcut worked,
From was empty and a duplicate grant was refused. The server logged
the refusal at 11:04:30.
After disconnect at 11:05:21, Admin16 stopped and the original server
configuration was restored and verified.

**Survival16 admin checks passed.** The player server loaded a separate
`SY11 Meter 16 Survival` world. The log confirmed Survival and Game ready
at 11:06:14. The game port is `127.0.0.1:27017`, no password. Both sides
matched all 219 core and 21 example files. Hendrik confirmed that
`/sy tool` added exactly one meter with Creative Mode Tools disabled.
The server logged the successful grant at 11:08:44.
Hendrik confirmed equip and RMB worked and one meter remained after
the duplicate refusal logged at 11:12:06.
With the character inventory full, Hendrik confirmed the space warning
and unchanged inventory. The server logged the refusal at 11:14:46.
Hendrik confirmed the HUD disappeared on death and the meter worked
again after respawn. The server logged a new grant at 11:16:54.
From remained selected and usable across respawn, consistent with the
[player and connection lifetime](2026-12-15-phase-11-task-8-live-selection.md#1-local-and-remote-callers-selection-lifetime).
Hendrik saw `Support unclear` for all three starter ships at EarthEasyStation.
The Survival save starts with thrust enabled and the landing gears unlocked.
The prior [Task 9a tests](../Scrapyard-Implementation-Notes.md#phase-11-task-9a-irregular-support)
found no resting contact in the powered poses and verified deck contact
after settling. In Survival16 the Constructor chat refusal at 11:22:17
reported zero grid and terrain contacts in 24 samples. Hendrik confirmed
that powering down the Constructor resolved it. Thrust and connector
effects were not isolated. See `Dedicated16\Survival16-112217-support.png`.
Hendrik left the ship investigation there. After disconnect at 11:24:06
the Survival server stopped and the original configuration was restored
and verified.

**Guest16 access restriction passed.** The new Creative world `SY11 Meter 16 Guest`
has no saved promotions or configured administrators. The server reported
Game ready at 11:25:17 on `127.0.0.1:27017`, no password. Both downloads
matched the core and example manifests. Hendrik confirmed that the first
`/sy tool` showed the admins-only refusal, no meter was granted and the
second command was silent. The server logged one refusal at 11:27:04.
Hendrik confirmed that G search, Character Tools and Character Items
hid the meter while the standard welder, grinder and drill remained available.
Guest16 stopped after disconnect at 11:28:56. The original configuration
was restored and verified.

**TransferAdmin16 stopped.** A separate Survival copy, `SY11 Meter 16 Transfer`,
started with admin access, one-minute autosaves and no password on
`127.0.0.1:27017`. The server reported Game ready at 11:29:41. Both
downloads matched. The 11:32:29 autosave after disconnect had one meter
in EarthEasyStation's Small Cargo Container 3 and a toolbar shortcut at
index 0. Creative Mode Tools was off. The original configuration was
restored and the saved world backed up under `BeforeTransferGuest16`.

**TransferGuest16 possession check passed.** The same world restarted on `127.0.0.1:27017`
without a password. Game ready at 11:33:37. No configured admins or
promotions. The saved role is now None. Both downloads matched. After
retrieval from cargo, Hendrik confirmed that `/sy tool` refused access,
one meter remained in inventory and G hid it. The server logged the
refusal at 11:34:55. The old shortcut equipped the meter but the controls
had no effect, no authoring HUD appeared and the clipboard stayed unchanged.
The 11:36:25 autosave retained the shortcut and meter with role None.
After reconnect at 11:37:43, Hendrik confirmed no authoring HUD,
measurement or additional meter. The repeated command stayed silent
as expected. Build 16 sends one refusal per sender per server session.
Controller cycling and the circular block menu are untested because
Hendrik has no controller. Live demotion remains open.
After disconnect at 11:40:13 the 11:40:25 autosave retained a single
meter and slot 1. The server stopped and its configuration was restored.

**RestoreAdmin16 passed.** The same Survival world restarted with the
player's original Owner role and admin entry. Creative Mode Tools were
off. Game ready at 11:40:47 on `127.0.0.1:27017`, no password. Both
downloads matched. Hendrik confirmed that slot 1 equipped the meter,
the HUD returned, From started empty and a new Fixed measurement worked.
After disconnect at 11:46:03 the final autosave completed at 11:46:37.
Both Torch servers are stopped, UDP port 27017 is free and the restored
configuration matched both original backups. See
`..\SY-Phase11-Work\Task12\Dedicated16\Player-checks.txt` for the
dedicated results and `RestoreAdmin16-stop.txt` for shutdown verification.

## Task 12 background

The [SY Authoring Tool plan](2026-12-16-phase-11-task-12-authoring-tool.md)
landed in `74d4a38`. Step 1 landed in `88ff30f` and step 2 in `ee3ef85`.
Hendrik dropped step 3 on 17 December. Both inputs require an explicit
parent. Auto chooses placement only.

### Step 4 evidence

- Build 16 updates the generated `/sy help` entry. The 219 staged core
  files match `Meter-16` and the suite. Only `CommandCatalogue.cs`
  differs in the runtime package from build 15. No wire change.
- **Final automated run.** After Fable's review, added four host and
  guest cases for typed measurements before From and after Clear.
  Each checks Auto, Fixed and Ground, private recovery advice and zero
  camera reads, world picks, sends or copies. Strengthened the pending
  input and cleared panel tests. Runtime and in-game cases are unchanged.
- Under `..\SY-Phase11-Work\Task12`, `Auto16\Final` matches
  `Suite-20261217-164357`. Clean build, both schemas, 4,004 units
  and all 45 Torch cases passed. The reports on 17 December record
  `15:44:28.3755410Z` (39) and `15:47:50.9568734Z` (six more after
  reload). The only Torch errors were the two known Steam metadata
  HTTP 400s. Both servers are stopped.
- See `Auto16\Coverage.md` for the supplemental runs. All 78
  catalogue mutations and nine additional deliberate regressions
  failed their targeted checks. All 480 authoring
  cases passed after restoration. The 26 additional scratch simulations
  covered bindings, no-parent guidance, panels, alerts, copy feedback
  and grant visibility. They caught five deliberate changes. The
  game interfaces in those simulations were test doubles.
- Astra accepted the final automated results and verified all four
  follow-ups from Fable. See `Auto16\Review` for the reviewed files
  and `Auto16\AstraFinal16.md` for the verdict.
- **Initial build 16 run.** See `Review16`,
  `Suite-20261217-162735`, `Mutate-Review16` and `Bench16.log`.
  Clean build, both schema checks, 4,000 units and 45 Torch cases
  passed on game version 01_211_019. Reports on 17 December record
  `15:28:08.7537335Z` for 39 cases and `15:31:26.5384877Z` for
  six more after reload. Help fit in one private message (966 bytes).
  Host and simulated guest required an explicit From even over a
  real deck. All three placements matched the expected pins.
- Four deliberate regressions changed the help, allowed an empty
  child pick, enabled placement without From or removed the guidance.
  Each failed its targeted tests. All six focused tests passed after
  restoration. The original Astra acceptance covered `Review16` and
  its run evidence. See `Auto16\Astra16.md` for the review record.
  Fable checked the subsequent wording, including the clarification
  that a child timeout keeps From. Fable found no blockers. The plan
  now limits support advice to selected parents and the installation
  notes flag the unpublished meter.
  See the [limits of the automated checks](../Scrapyard-Implementation-Notes.md#task-12-meter-checks).
- Both the [offline results](#offline-client-results) and the
  [dedicated results](#dedicated-client-after-the-offline-pass) include
  verified pastes. The [next steps](#next-steps) list remaining checks.

### Step 2 decisions and checks

- With the meter equipped, use LMB to select a parent and again to
  measure each child. RMB switches between Parent and Measure. With a
  confirmed parent in Measure, Shift + RMB cycles Auto, Fixed and
  Ground. Selecting a new parent through either input resets placement
  to Auto. Without a parent, Measure asks the author to select one.
- Hendrik tried build 09 and asked for stable button positions and
  explicit headings. He confirmed build 10 worked. Build 19 uses
  `Select Parent Grid` and `Measure Child Grid` on line one and the
  mouse actions on line two. The placement at the right describes
  the next click. The details panel shows the last actual placement.
  Keep chat visible. Typing blocks new clicks and lets a valid guest
  reply finish. A clipboard handoff is not a verified paste.
- Build 11 addresses the four Astra findings on build 10. A delayed
  child reply can finish in chat. Frame corrections and group warnings
  remain visible, including with a long embedded owner after unequip.
  Record installed parents before reply validation so a one-tick
  demotion also revokes a parent whose reply exceeded the limit.
- Build 12 keeps the distinguishing (1) and (2) markers at the end of
  same-named grids with combined warnings and a named override. Astra
  cleared the fixes.
- Build 13 addresses Fable's four findings. Shift can stay down
  for the pick after changing placement. Ctrl, Alt and simultaneous
  button presses still block picks. An invalid child reply now asks
  for a fresh From. When the meter is away, both roles draw their
  detail text before the projected tags use the remaining space.
  The host runs client and server measurement updates under separate
  guards. The Torch case injects a host focus failure and checks that
  a queued guest From completes in the same tick. Astra cleared all
  four fixes and verified the two-start evidence.
- Build 14 collects the measurement failures in `MeasureFailure.cs`.
  Use a named `MeasureError` for its code and private explanation.
  The HUD uses only the code, selection state and local action. The
  `MeasureDetail` strings cover lower-level diagnostics where context
  determines the code. Keep successful placement reasons and ordinary
  guidance separate. Missing and oversized groups, empty grids and
  block limits get distinct explanations.
- Build 15 addresses the three findings from Fable's recheck. If a
  child measurement loses From, chat keeps the reason and includes
  `/sy measure from` once, even on a clipped line. Access and availability
  errors keep their own advice. A focus exception cannot stall the
  600-tick timeout, the 1,200-tick preview expiry or a typed loss notice.
  The client invalidates the parent before checking tool visibility.
- Keep measurement wire version 6. Hendrik chose to send the same
  failure byte and bounded UTF-8 detail for fixed and dynamic errors.
  The high bit of the failure byte marks a missed pick with no parent selected.
  Do not treat zero generation, timeout, lost selection or a malformed
  reply as proof of absence. A new parent or acknowledged clear can
  recover an uncertain selection.
- Build 15 evidence under `..\SY-Phase11-Work\Task12` includes
  `Review15`, `Meter-15`, `Suite-20261217-144741`, `Mutate-Review15`
  and `FailureInventory15.md`. The build, schemas, 3,996 units and
  45 Torch cases passed. The reports record `13:48:13.7918065Z` and
  `13:51:32.4558388Z` on 17 December. Nine new cases reproduced the
  chat and focus defects on build 14. Tests now check all 53 named
  errors through the wire, all captions and conditional remedies.
  Tests caught all 78 catalogue regressions from Fable's review and
  six more client regressions. All 472 authoring cases passed after
  restoration. Astra cleared the three fixes and verified the logs.
  Six additional reviewer cases passed in scratch, covering interrupted
  picks, hidden or changed tools, repeated losses and late replies.
- Build 14 evidence is in `Review14`, `Meter-14`, `Suite-20261217-140755`
  and `Mutate-Review14` under `..\SY-Phase11-Work\Task12`. The build,
  both schemas, 3,973 units and 45 Torch cases passed. The reports
  record `13:08:53.8324848Z` and `13:12:13.5581906Z` on 17 December.
  Both wire fixtures match the exact version 6 bytes, including a
  non-ASCII owner. Each of the 11 deliberate regressions failed its
  targeted test. All 449 authoring cases passed after restoration.
  Astra cleared the catalogue and wire checks. Two additional tests
  keep access and availability alerts when a child reply loses From.
  Both caught their deliberate regressions. All 3,975 units passed
  with the same runtime and game tests. See `Extra14` and
  `Mutate-ExtraReview14`. See `FailureInventory14.md` for code assignments.
- Build 13 evidence under `..\SY-Phase11-Work\Task12` includes
  `Review13`, `Meter-13`, `Suite-20261217-133757` and `Mutate-Review13`.
  The build, schemas, 3,969 units and 45 Torch cases passed. The two
  reports record `12:38:53.8797173Z` and `12:42:25.3132053Z` on 17 December.
  The usual Steam metadata HTTP 400 on both local-mod starts did not
  prevent loading or running the tests.
  Both direct host and simulated guest matched the expected XML on
  real grids for Auto, Fixed and Ground without tool chat or paste
  notifications. The live selection case used an injected camera,
  controls and clipboard. The 144-terminal case took 0.893 ms median
  and 1.176 ms maximum over ten picks. All 17 new deliberate regressions
  failed their targeted checks. The restored code passed 265 focused
  tests. Build 12's earlier 16 mutations remain in `Mutate-Review12`.
- `FailureInventory13.md`, `Widths11.txt` and `Perf13/Result.txt` record
  failure mapping, font estimates and a simulated idle check. Over
  10,000 ticks after warmup the latter allocated zero bytes on the
  calling thread with fake focus and text metrics. It did no new picks,
  surveys, sends, copies, preview text measurements or refits. Measure
  real rendering separately.

### Step 1 decisions

- Creative admins can equip through G without `/sy tool`. The command
  adds a physical item. Keep access independent of inventory. Hendrik
  wants the panels visible while typing in chat. Chat still owns input.
- The inert `HandToolBase` uses `myobjectbuilder_welder` as its subtype to
  select the astronaut's one-handed movement clips. The toolbar strips the
  mixed-case builder prefix even inside a subtype. Keep this one lower-case.
  The original data pose alone left moving fingers loose and the original
  animation-only variant lost the tool in first person.
- Rebuild the meter, maps and inventory icon with
  [Build.ps1](../../tools/AuthoringTool/Build.ps1). The rear scale is fixed
  artwork. Keep the colour mask transparent on the visible surfaces.
  Hendrik confirmed the position on build 03, colours on 05 and revised
  appearance on 06. He confirmed that chat keeps the panels on 07.
  `..\SY-Phase11-Work\Task12` holds the staged builds,
  checks and server logs.
- On build 08 Hendrik confirmed that a second `/sy tool` refuses the
  duplicate and both the item and shortcut survive a save and reload in
  `SY11 Motion Local`. The client log and saved inventory and toolbar
  records agree. See `Client08.txt`. This world now has the tool already.
- Keep the physical definition public on the dedicated server and during
  world load. Each client hides it for non-admins while playing. The
  game calls `LoadData()` before restoring toolbars, but the first update
  is too late to make a hidden definition visible for that step. Keep
  server access checks independent of menu visibility. The controller
  block radial menu uses cube block variants. The D-pad tool switcher
  filters physical items on refresh. Check the meter in its weapon cycle
  (D-pad Down) when testing role changes with a controller.
- Each restricted role gets an owner line. A shared measure-only warning
  gives the remedy. Preserve warnings before offsets and extra reference
  lines. The long Rail Bridge and Outpost examples fit with the installed
  White font metrics at 1080p and 1440p. See `Widths08.txt`.
- `Meter-08` matches `Suite-20261217-121335` across 217 runtime files.
  The clean build, both schema checks, 3,895 units and 45 Torch cases
  passed. The two reports record `11:14:29.0457182Z` and `11:17:49.4421180Z`
  on 17 December. Seven deliberate regressions failed targeted tests
  and all 28 focused tests passed after restoration. Three additional
  non-admin grant cases brought the final unit count to 3,898. See
  `NonAdmin08`. Runtime files and the in-game tests were unchanged.
- The [non-admin checklist](2026-12-16-phase-11-task-12-authoring-tool.md#non-admin-checks)
  covers visitors with and without the item, G search and categories,
  controller cycling, live role changes, old shortcuts, reconnect and
  privacy. See the build 16 results above for the checks completed.

### Tool decisions to preserve

- Use one reusable native `HudPanel` for a compact tool strip and a
  separate details panel at the upper right of the camera viewport.
  Keep Text HUD API out of the dependencies. The parent persists while valid.
  The sand-colored line tracks the existing 1,200-tick Measured lifetime.
- Reload cycles Measure → Loot → Ground. In Measure, left-click
  acts and right-click switches Parent and Measure. With a parent set,
  Shift + right-click cycles Auto, Fixed and Ground. A new parent resets
  placement to Auto. Ground has [its own controls](#step-4c--controls-and-hud).
- Both Measure interfaces require an explicit parent. Never infer the parent
  from support. A client checks equip state before handheld picks
  and clipboard writes. The server independently checks session,
  ownership and access. A parent request can finish silently after unequip.
- Share measurement, previews and clipboard permission with chat.
  Handheld results stay on the panels, including frame and Ground warnings.
  Show handheld failures in the upper-right footer for 300 ticks. Typed commands
  still reply privately. Say `Sent to clipboard`. Only a paste proves delivery.

## Tested baseline

For the final Task 13 build see [Step 4e evidence](#step-4e-evidence).
The following records the earlier measurement and Workshop baselines.

[Task 11 single measurements](../Scrapyard-Implementation-Notes.md#task-11-single-measurements-with-helper-blocks)
landed in `66ce655` (code and tests) and `8d15676` (documentation).
Batch mode was retired. Skip the prototype in `SY11 Batch Local` and
the traced build in `SY11 Wheel Local`. Use `SY11 Motion Local` for Task 12.

Evidence lives outside the checkout under `..\SY-Phase11-Work`.
`Task11\Single3` matches `Task11\Suite-20261216-234517` across 205 runtime
and 248 other files. The clean build, both schema checks, 3,863 unit
tests and 45 Torch cases (39 + 6) passed. All 14 deliberate regressions
failed their targeted tests and all 184 selection tests passed after
restoration. The [implementation notes](../Scrapyard-Implementation-Notes.md)
hold earlier results, including the completed [Task 10 checkpoint](../Scrapyard-Implementation-Notes.md#task-10-milestone-review).

The Unlisted core `3856055120` now carries `Meter-16` (219 files),
which replaced `Feedback-03`. The example `3856055153` and probe
`3855806580` were unchanged.

## Open player checks

- **Task 16 pick timings.** Time Measure and Ground picks on a station
  with at least 1,000 terminal blocks, including filled cargo containers
  and programmable blocks. Compare with a similar armour build. Record
  server cost separately from rendering and network time. Loot uses
  `LootRead` and skips the terminal builder reads in `GridSnapshot.ReadBlock`.
- **Review fixes.** Measure pastes passed offline. Check the separate
  Ground tool’s attribute paste and private `/sy ground copy` message.
  With a delayed report,
  verify an accepted copy takes priority and Ground Refresh leaves
  the report alone. Check all three tools on live demotion.
- **Task 14 multiplayer at phase closeout.** Check independent guest
  delivery, clipboard and HUD privacy, marker replication, access loss
  and reconnect. Try rapid wheel input on a slow server. Fable’s
  simulation found that a second throttled request can wait 180
  client updates for timeout. Test below about 0.67 server sim speed
  before deciding on a change. Throttling stayed unchanged in Step 4.
- **Measure.** See the [offline checkpoint](#task-16-offline-measure-checkpoint)
  for the finished Task 11 checks and remaining refusal and cancellation
  cases. Leave the retired batch checklist closed.
- **Next client session.** Check alert visibility after loading, during
  spawn and measurement, and on an observable clipboard failure. Measure
  real rendering cost. At 200 m the old outline nearly vanished.
- **Picking and access.** Pick from a cockpit and a camera block. Record
  view, grid, optional cell, reference, reason and paste. Restore the prior
  debug setting after tracing. Test live demotion and promotion. Only a
  non-admin rejoin after restart has been verified for loss of access.
- **When two players are available.** Check privacy, independent online
  host and guest selections, discovery and respawn. Live EOS and
  multi-user load remain open. See [signals](../Scrapyard-Implementation-Notes.md#phase-11-task-5-live-signals)
  for light HUD and third-person gaps and [diagnostics](../Scrapyard-Implementation-Notes.md#phase-11-task-6-diagnostics-and-logging)
  for issue wording and placement traces. Review remaining checks at
  [closeout](2026-12-14-phase-11-authoring-and-settings.md#task-16--stock-client-acceptance-and-closeout).
- **Task 13 multiplayer at phase closeout.** Use a separately approved
  player package with a guest whose grids replicate independently.
  Verify C and B, hidden motion, reconnect, private results, timings
  to usable display and a real clipboard paste. Loopback and the
  diagnostic probe cannot establish these results.

## Before public release

Investigate the authoring tool's shared `myobjectbuilder_welder`
subtype on `PhysicalGunObject` and `HandToolBase`. Check for definition
collisions and accidental recognition or hiding of another mod's tool.
Evaluate a unique SY subtype that preserves the one-handed grip,
movement and first-person visibility without a conflicting vanilla
animation controller override. Cover saved inventory and toolbar
migration, admin visibility and both mod load orders. This is separate
from Step 4. No rename is planned yet.

## Working agreement

Follow [CLAUDE.md](../../CLAUDE.md). Since 21 December 2026 Opus 5.6
implements and is the first-line reviewer. Use a fresh Opus reviewer for
each plan, result, recheck and phase review. Fable or Astra review only
when Hendrik asks for it.
Reviewers work in scratch copies without running the game
or publishing. Ask Hendrik one decision at a time with a recommendation.
Obtain approval for the reviewed plan and commit it before implementation.
Since 21 December 2026 commits need no separate approval. Commit small,
complete steps on `master` as they pass their tests, code apart from
documents, without attribution lines. Fix review findings in commits of
their own. Report each finished task to Hendrik.
Keep unrelated changes separate. Aim for a 50-character subject, at
most 72, without a trailing full stop. Leave a blank line and wrap
the body at 72 characters. Push only on request.

Keep pure C# 6 logic in `Engine`, game calls in `Game` and line endings LF.
Verify APIs against installed assemblies. Distinguish source readings,
automated results and player observations. Keep reflection out of mod
scripts. Engine imports are limited to `System`, `VRageMath` and
`Scrapyard.Engine` namespaces. Leave `Reference Addons` and personal
saves alone. Get approval for changes to example content.
Reviews should compare behaviour to the previous build where relevant
and try deliberate regressions outside the checkout. At phase closeout
review the whole phase and refresh the design, notes, roadmap and handoff.

## Evidence and player testing

- **Automated suite.** Use `powershell -File tools/Run-Tests.ps1 -TimeoutSeconds 590`
  only on `SY-Torch-DevServer`. It replaces `SYTest`. Isolate storage
  and logs. Register cases in `GameTestList` and [InGameCases.txt](../../tools/InGameCases.txt).
  Freeze sources during the run. Use the freshly built x64 test DLL.
  Project-level `--no-build` can select a stale assembly.
- **Evidence.** Keep `RESULT: passed`, both `ScrapyardTestResults.txt`
  reports with run IDs and matching timestamped Keen excerpts. Check
  both logs. Expect `NEXT` after the first save and `DONE` after reload.
  The forced stop leaves graceful unload untested. Use a private log
  sink for expected failures and assert by cluster ID. See the [runner notes](../Scrapyard-Implementation-Notes.md#running-the-tests).
- **Player server.** Run `SY-Torch-Player` separately, without `-testplugin`.
  Never run both servers together. Verify the loopback bind before
  removing the temporary password. Confirm `127.0.0.1:27017`, mod load
  and effective admin after each start. Autosaves can lose promotion.
  Give Hendrik the address and password requirement together. Prefer
  no password on loopback. Keep Steam IDs private. After disconnect and
  save completion, stop the server and verify the restored configuration.
- **Workshop.** Follow the [upload procedure](2026-12-13-phase-10-signals.md#workshop-access)
  and [test item registry](../../tools/WorkshopTestItems.json). Verify
  staged files and obtain approval for each exact package and target.
  Check downloaded hashes on both sides. Test items may retain tested builds.

## Code and game constraints

- **Selection.** Hosts call directly online and offline. Guests send a
  camera ray. A definite grid hit suffices for measurement. Block tools
  require the cell. Chat requires an explicit parent. [Tracked pieces](../Scrapyard-Implementation-Notes.md#phase-11-task-8a-static-measurement-references)
  prefer a static measurement reference. Embedded groups in either role
  give `MeasuredOnly` and owner advice. Only `Exportable` can yield XML.
- **Live frames.** A name can suggest `as`. Only an explicit key applies
  the definition. Read orientation before virtual removal, measure bounds
  after it and survey the original blocks. See the [author guide](../Content-XML.md#measure-an-original-build).
  Preserve the selected parent and clipboard on inconclusive support. Static children
  require Ground. Fixed preserves pose. Ground keeps horizontal offset
  and yaw and recomputes pitch and roll.
- **Task 13.** Separate [observed support](../Scrapyard-Implementation-Notes.md#phase-11-task-9a-irregular-support),
  planned placement and physical clearance after settling. Any physical
  floor can supply a hit. Only a continuous intact full-cube layer can
  serve as a barrier. Keep the 100 mm clearance margin in view because
  tread can extend 28.4 mm past the cylinder. [Wheel pivots](../Scrapyard-Implementation-Notes.md#task-10b-wheel-roll-and-placement)
  ignore spin while the full box retains wheel corners. Different saved
  and live rolls can shift ground pins on slopes. Physical slope replay
  remains open. Fixed trials showed up to 507 mm of rebound.
- **Shared systems.** See [session and placement](../Scrapyard-Implementation-Notes.md#creating-grids-design-61),
  [tracking](../Scrapyard-Implementation-Notes.md#grid-ownership-and-tracking-design-51-8),
  [persistence](../Scrapyard-Implementation-Notes.md#persistence-design-54-8),
  [settings storage](../Scrapyard-Implementation-Notes.md#phase-11-task-3-world-storage),
  [commands](../Scrapyard-Implementation-Notes.md#admin-commands-design-9)
  and [signals](2026-12-14-phase-11-task-5-live-signals.md).
  Update generated help and parser tests together. XML changes require
  examples, origins and both regenerated schemas.

### Loot and processing

Keep [prefab processing](2026-12-13-phase-9-loot-and-datapads.md)
separate from [live loot](../Scrapyard-Implementation-Notes.md#loot-design-7).
Preserve player deposits and account for inventory event re-entry.
Datapad replication at the size limit still needs a player check.
