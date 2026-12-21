# Phase 11, Task 13 — Parked rover motion

**Step 4f observation approved in `70a8597` and reviewed on 20 December 2026.**
The [idle trials](2026-12-21-phase-11-handoff-archive.md#step-4f-player-trials)
and [movement trials](2026-12-21-phase-11-handoff-archive.md#step-4f-movement-trials)
do not support the comparison limits. Keep the current checks. The
requirements below for a later amendment remain conditional.

The observation pass followed [4e depth and alignment](2026-12-18-phase-11-task-13-ground-contact.md#4e-depth-and-alignment).
It examined the rules in [2d](2026-12-18-phase-11-task-13-ground-contact.md#2d-refresh-and-copy)
and [4d](2026-12-18-phase-11-task-13-ground-contact.md#4d-world-drawing-and-wheel-motion).
A change to any limit requires a later 2d amendment with its own
review, approval and commit.
Keep the normal player build, mouse wheel reset rule, Measure, planner,
transport and Workshop packages unchanged.

## Why revisit the limits

Hendrik reported repeated **Moved or stale** notices on a small rover
that looked parked. The offline diagnostic in **SY11 Rover Local**
reported a live chassis with four wheel subgrids. See
`../SY-Phase11-Work/Task13/Step4/Step4d/rover-trace.txt`, ticks 635–4285.
The log captures the first failed condition for each observer while
bound. Count a tick only once when both observers reported it.

| First failure | Ticks | Observed value |
| --- | --- | --- |
| Wheel angular speed perpendicular to its axle | 646, 3884, 4148, 4215, 4249 | 0.01020–0.01181 rad/s |
| Reference angular speed | 3775 | 0.01591 rad/s |
| Absolute axle direction change | 3315, 4067 | 0.00176–0.00191 in unit vector distance |
| Larger disturbance | 3162 | 0.07857 rad/s on the reference, wheel speed over 1 m/s |

At the eight smaller events, the reported hub displacement stayed
below 1 mm and the reference moved at most 2.61 mm. One wheel reached
0.01774 rad/s across its axle when the chassis failed first. The log
does not include every tick, relative axle drift or every box corner.
It cannot prove that all eight trials would survive new limits.
Keep tick 3162 as a rejection control. The separate Torch dirt rover
also exceeded 0.02 rad/s on its first physics step after a quarter turn.
Two later losses in `rover-followup.txt` at ticks 9269 and 12473 had
off-axis speeds of 0.01465 and 0.01201 rad/s. One came after 4,984
updates on the same revision. A short quiet interval can be misleading.

The smaller first failures include reference speeds around 0.049–0.054
m/s against 0.1 m/s. Even the larger disturbance was below that linear
limit on the chassis. The interval between the parked 0.01774 rad/s
wheel reading and the 0.02144 rad/s dirt chassis event is narrow. They
are different quantities. Neither sample gives the distribution of
either quantity during a full trial.

## 4f observation pass

1. Make a separate disposable offline diagnostic copy of the approved
   4e build for the offline host only. Its client and server observers
   do not establish remote guest behaviour. Record the base hashes
   and the exact instrumentation diff.
   Keep the real client and server checks, invalidation and Copy gates
   unchanged. Record every bind attempt on each side, including
   failures before a trial becomes visible. Count them separately
   from completed trials. On each successful bind start a read-only
   observer with that side’s own original poses, boxes, wheel data,
   member set and independent watch. Hold that anchor even after
   the real trial latches a movement failure. Never rebind, redisplay,
   adjust, deliver a reply or authorize Copy from the observer. Stop
   on cancellation, a new selection, watch or access loss, changed
   membership, invalid data or a failed read. Record the cause and
   release the watch on every exit, including unload.
2. On every simulation update, record the tick, observer, member,
   live static state, reference and member linear and angular speeds,
   wheel spin and perpendicular speed, world and relative axle and
   hub changes, reference translation and orientation, and all
   applicable local, world and footprint corner deviations. Evaluate
   every applicable motion guard against the fixed anchor without
   short-circuiting on a threshold failure. Capture site and slope
   comparisons when the real planner runs. Mark unavailable checks
   explicitly. Do not query terrain or trigger extra planner work.
   Record the real first failure separately. Bound storage and flush
   in batches. Flag dropped samples and log the cost of observation.
3. After settling, collect at least three independent idle trials per
   surface on the same pasted small rover, on dirt and on a deck.
   Record the blueprint or block counts per grid and wheel layout
   so the vehicle can be matched across trials.
   Require at least 7,200 consecutive updates and two minutes per
   trial, including samples after any movement loss. Repeat incomplete
   captures and retain the interruptions. Record gravity, load,
   suspension, brake state and simulation speed. Separate deliberate
   driving, steering, rolling, slow drift and move-and-return trials.
   Use a separate instrumented test build on the isolated Torch dev
   server for the dirt quarter turn and 120-update loaded fixture.
   Record its hashes and instrumentation separately. Keep the tick
   3162 disturbance as a separate recorded rejection case.
4. For each observer, trial, member and quantity report sample counts,
   gaps, median, 95th and 99th percentiles, maximum, peak-to-limit
   ratios, first crossing tick and every simultaneous cause under the
   current and comparison rules. Report time from deliberate input
   to first crossing. Check that the real trial latches on the first
   observed failing update before any further drawing or write. Do
   not infer the next guard from a first-failure log. For example,
   loaded tick 2 reports 0.01021 rad/s off-axis and a separately
   resolved box change of 0.05059 m. Replay all guards to determine
   what would fail against the original anchor.
5. Check the observer with synthetic below-limit, simultaneous failure,
   post-loss, missing-sample, access loss and teardown cases. Compare
   production decisions with and without observation on identical
   inputs. Archive raw traces, summaries and scripts. Obtain fresh
   independent review of the evidence. Keep the strict rules if the
   observations cannot distinguish parked jitter from motion. Report
   the limits of the sample even if all idle trials pass.

## Comparison rules only

The following values are hypotheses for replay. They are not selected
limits. Compare the existing rules against this alternative.

Apply the comparison values only to a fully dynamic Ground piece with
at least two distinct, non-reference wheel subgrids already eligible
for the axle-spin exception. Use the same rule for live and tracked
pieces. Require both a dynamic planner flag and every live member
dynamic. A tracked vehicle converted into a station is ineligible
even when the authored vehicle was dynamic.
Count the confirmed member cells independently of whether
a support ray hit. A wheel must occupy its grid alone and have the
existing square radial cell bounds. An ordinary block, a wheel attached
to other blocks or a spinning reference never qualifies as a wheel.

| Check | Current inclusive limit | Comparison limit (inclusive) |
| --- | --- | --- |
| Angular speed of the reference grid | 0.01 rad/s | 0.02 rad/s |
| Angular speed across a confirmed wheel axle | 0.01 rad/s | 0.02 rad/s |
| Wheel axle unit vector distance, world and relative to reference | 0.00175 | 0.0025 |

A separate articulated member does not disqualify an otherwise
eligible rover. That member retains the strict 0.01 rad/s check and
all geometry checks. Compute each eligible tyre’s radius in metres as
half the largest dimension of its local `GroundBody.Cells` box, as in
`SupportColumns.WheelProbes`. Use all eligible members, even beyond
the survey cap. For both world and relative axle comparisons use
`max(0.00175, min(0.0025, 0.02 / radius))`. Test radii 8, 10 and 12 m
for limits 0.0025, 0.002 and 0.00175. This caps only the extra
allowance. Missing or invalid geometry cannot earn it.

The cost is that slow rotation inside the new band may remain selected
until a displacement, direction or planner limit trips. Never average
successive readings, skip a tick or reset the anchor to hide drift.
Keep the existing 0.1 m/s linear limit, 0.01 rad/s limit on other
members and supports, reference and non-wheel orientation limits,
0.02 m hub, position, site and corner limits, and 0.1° slope comparison.
A failed read, unavailable member, invalid pose or membership change
still fails immediately. Keep the original marker retirement rules.

## Requirements for any later amendment

Only after the observation review, document the selected limits, their
margins and the measured detection delay on each moving control. Require
retention throughout the recorded idle runs, rejection of the larger
disturbance and dirt event, and rejection on the first update that
exceeds any applicable guard, before another draw or write. Identify
the first failing tick and cause on the loaded fixture. Require
Hendrik’s approval and a separate plan commit before changing code.

1. Derive eligibility once per Ground motion snapshot from the original
   planner flag, each member’s current live static status and the wheel
   metadata. Read `IMyCubeGrid.IsStatic` in the Game adapter and carry
   it in the lightweight body as well as the existing full read. Treat
   a change in live static status since binding as a movement loss on
   either observer, even with identical membership. A fresh binding
   must independently validate current eligibility. No guest can grant
   the server this exception. Validate the matching cells
   and wheel shape on both the full and lightweight paths. The server
   uses its own snapshot. The client uses server membership and local
   verification. Carry the same limits through pending refresh, initial
   binding, observation, queued work, adjustment, Copy and delivery.
   Keep the default body check strict for deck support. Report the
   actual limit and first failed condition in diagnostics.
2. Keep the same planner geometry checks, including full authored bounds
   on tracked pieces and measured cells on a paste. Copy must still
   compare the original fit with a fresh server calculation and recheck
   the displayed revision, generation and binding. A changed placement
   requires review. A failed movement check still latches even if a
   later reading returns to the anchor.
3. Exercise both sides and exact boundaries of all three limits.
   Include single-wheel, static, multi-block, extra articulated member,
   tracked station conversion in both directions with unchanged
   membership, disagreement between the planner and live static flags,
   large tyre, missing wheel, moving deck, mixed support and hidden
   trials. Test absolute and relative axle motion independently. Replay
   the measured magnitudes in synthetic cases, including the larger
   disturbance. Check gradual drift, move-and-return, wheel roll that
   changes the box, and lost Copy recovery. Require identical outcomes
   on direct host and loopback guest in local and server adjustment modes.
4. In scratch, relax a support check, omit the relative axle test,
   allow a one-wheel exception and move the geometry anchor. Require
   each mutation to fail a targeted test. Run the clean build, schemas
   and isolated two-start suite with archived results and logs. Keep
   the 120-tick loaded test and both dirt observers. Record the first
   rejection in each run, even if its cause differs.
5. Use the same player rover on dirt and deck after settling. Repeat
   the full idle protocol per surface, adjustments, Copy and a real
   paste. Then drive or steer it and check the first failing update.
   If parked losses recur, capture the reason before proposing any
   further change. Report
   observed retention separately from simulations. Require a fresh
   independent result review and Hendrik’s separate code and document
   approvals under the [working agreement](2026-12-15-phase-11-handoff.md#working-agreement).
