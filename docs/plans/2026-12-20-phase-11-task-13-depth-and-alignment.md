# Phase 11, Task 13 — Ground depth and alignment

**Step 4e proposal.** Start after the [4d result](2026-12-21-phase-11-handoff-archive.md#step-4d-evidence)
and this plan have their own approvals and commits. At standing height
Hendrik saw the EarthEasyStation rectangles in front of the building.
The 4d screen sprites show buried edges through the grass. The image
does not establish a bad transform. At close range 4d also drops a
whole edge if either endpoint is behind the camera. Address both
problems here. Keep the planner, selection, motion limits, mouse
input, transport, clipboard checks and dedicated server behaviour intact.

## Verify the station geometry first

Before changing the renderer, compare the 4d EarthEasyStation corners
with independently derived cell edges and planner output as described
in acceptance check 1. Record the frame, effective bounds, camera,
draft and any mismatch. Distinguish a transform error from a correct
buried outline that shows through terrain.

## Establish two distinct boxes

- On both host and guest capture the grey envelope once on the
  simulation thread at successful binding to a new motion anchor.
  Use the validated current mechanical members, including unsurveyed
  wheels. Transform all eight local cell corners per member
  (`LocalBox` or wheel `Cells`) through its observed world transform
  into the piece frame of `Anchor.World`. Take the componentwise
  minimum and maximum there in double precision. Store the envelope
  with that same frame. The reference grid origin may differ from
  the piece origin.
- Hold the snapshot over local steps, reuse and verified Copy while
  the original motion anchor survives. Do not let square cells make
  the grey box pulse as a tyre rotates. A new accepted motion anchor
  recaptures it. Keep the original motion and stale-display gates.
  Hide on invalidation, discard on loss and never substitute missing
  members with authored bounds. A stale revision cannot restore a
  hidden box. No grid, terrain or physics reads from Draw.
- The amber rectangle is the effective `Anchor.Box` bottom face in
  `Standing.World` for the displayed result. Preserve the existing
  rejection and small-grid obstruction rules. A tracked definition
  can include other groups or exclude live cells after processing or
  an override. Identify the grey selected group and amber planner
  footprint in the HUD when their bounds differ.

## Render and clip the edges

Verify the installed game API, whitelist and stock rendering order
with a visible edge, one behind a wall and one below terrain. Submit
world-space lines or billboards only from the client Draw callback.
Draw the grey outline with all twelve edges. Use a stronger amber
bottom. Start with one and three screen pixels respectively, derive
world width from camera depth, field of view and viewport height,
and check legibility near and far. Split long edges where necessary
to keep apparent width stable. Test grazing angles for flicker.
Prefer a renderer depth bias if supported, otherwise test a small
bounded visual bias toward the camera. Never change stored corners,
move the contact endpoint or expose a solid edge through a blocker.

Prioritize depth-tested solids. For hidden spans test a distinct faint
dashed style. If there is no hidden-edge pass, test a thin dashed
projection combined with the solid pass and verify compositing on the
stock client. Require a clear difference between hidden and visible
edges. If the available calls cannot achieve it, bring the tested
alternatives to review before choosing a fallback.

Clip each segment in camera space against the verified positive near
plane before perspective division. Keep the visible portion when one
end is behind the eye. Reject fully hidden or non-finite segments.
Clip projected segments to the viewport and subtract the actual strip,
details and alert rectangles including a line-width margin, for solid
and dashed passes. Work in viewport pixels and add the window offset
once. To reconstruct a world cut from screen fraction `s` between
clipped endpoints A and B, use their positive homogeneous depths
`wA`, `wB` and world fraction
`t = s * wA / ((1 - s) * wB + s * wA)`. Preserve perspective even
when one endpoint is much nearer. Confirm that translucent panels
remain clear. Keep text in screen space, preserve the priority of
signed extrema and wheel contacts over optional dots, and keep the
observed endpoints exact.

## Show what moves

Use the stored unit up vector `StandingTrace.Up` at the terrain site.
Pair the four grey bottom corners with the four amber corners.
Draw guides parallel to that axis only if corresponding corners
agree horizontally within 0.02 m in world space.
Check the four pairs in piece-local X/Z order. If any pair fails,
omit the connecting guides and identify the two outlines separately.
For matching pairs use the amber corner’s horizontal position, draw
to the height of its grey counterpart and skip zero-length guides.
This drawing tolerance grants no motion or Copy permission.

In the Ground details beside Bottom, show **Bottom shift** in signed
metres, positive upward, rounded to 0.01 m. Use **Effective bottom
shift** when grey bounds differ. Transform the centre of the bottom
of the same effective box by `Anchor.World` and `Standing.World`.
Project predicted minus live onto the stored up axis. Identify the
centre explicitly on a tilted fit. Suppress the value on stale or
invalid geometry. Do not infer it from Draft.

For a synthetic static station with Low −1.27 m, High +0.08 m and
minimum burial 0.50 m, Bottom stays at −1.77 m down to Draft −1.85 m
and reaches −1.92 m at −2.00 m. Check the calculation with unrounded
inputs. The screenshot readings are rounded and cannot establish the
station’s exact crossover.

Check the 24-row details capacity and vertical fit before adding a
reading. Overflow or failure to fit a required row currently hides
the details and the actionable strip. Test wrapped warnings, long
names, partial coverage, confirmed gaps, pending server work and
feedback beside an alert. Prefer an inline or optional shift reading
over losing controls, warnings or review state. Never arm an unseen
action.

## Regression checks carried over from 4d

- Start with a wheel whose axle is invalid and a segment with one
  corner behind the camera. Reject the wheel. Never draw from a
  default pixel at the viewport origin. After clipping, check the
  actual endpoints of the visible segment.
- Verify the amber bottom on small-grid obstruction, the shared
  Low/high caption, the Terrain leader colour, separate Grid and
  Terrain counts and the number of confirmed gaps. Keep captions in
  the viewport and off reserved obstruction and extremum points.
  Protect labelled dots from panels. Allow leader endpoints to share
  point markers only, never captions.
- Check the member attributed to a reference, footprint or watch
  failure. Verify that a reused trace keeps that first attribution.
- Find the largest reachable combination of Requested, server
  adjustments, review state, wrapped failure and error messages,
  notice and wheel details. Record which combinations can coexist.
  Measure rows and pixel height with alerts at both resolutions.
  Check the stock client as well as simulated text metrics.

## Acceptance

1. Independently calculate cell corners and edge pairs for a simple
   grid, a rotated multi-grid piece and EarthEasyStation. Compare the
   amber bottom to a fresh planner result at the same site, heading and
   offset. Assert all eight grey and four amber corners and every
   segment endpoint before and after projection. Include a tracked
   override excluding live cells, a processed piece, extra authored
   groups, tilt, a stationary wheel spin and a replacement anchor.
   For a verified Copy that updates the reply pose while keeping the
   motion anchor, assert that grey keeps its captured frame and the
   effective shift uses the current reply.
2. Use a perspective canvas with independent expected pixels. Check
   unequal depths, a camera inside and beside the footprint, an edge
   crossing the eye plane, near-plane tangency, complete rejection,
   multiple panel cuts, nonzero viewport origin and varied field of
   view. Assert that camera movement leaves world corners fixed.
   Perturb a transform, drop a crossing edge and substitute linear
   screen fractions for world fractions in scratch. Each must fail.
3. Compare 4d and 4e from the same standing view in daylight. Orbit
   and change elevation. Require the player to trace the outline to
   the station and distinguish near, far and buried edges. Remove
   the depth cue in a scratch comparison. Check a silo, rover and deck,
   including an interior extremum beside a wheel label, moving support,
   hidden and stale trials, 1920 × 1080 and 3440 × 1440 at 100%.
4. Bound submissions and measure frame intervals against 4d. Verify
   no per-sample allocations and no dedicated drawing. Run the
   [isolated suite](2026-12-15-phase-11-handoff.md#evidence-and-player-testing),
   archive reports, hashes and logs, and seek independent review and
   separate approvals for code and documents. Keep stock observations
   separate from geometry tests and the later guest check.
