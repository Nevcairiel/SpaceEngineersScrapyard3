# Phase 11, Task 13 — Ground contact

Proposed amendment for steps 2–4, 18 December 2026, from master
`5220292`. The original plan landed in `bddfd3b`. Step 1 is complete
in `59bf14b`. Keep its planner and wheel guarantees below.
This expands [Task 13](2026-12-14-phase-11-authoring-and-settings.md#task-13--ground-contact)
and preserves the [build 20 HUD](2026-12-15-phase-11-handoff.md#build-20-muted-steel-checks).

## Decision after the multiplayer probe

Hendrik chose **C — server terrain fit, local Raise and Lower** for
this amendment. Inspect sends enough data for the author to try offsets
immediately. When the fit exceeds the reply limit, **B** keeps it on
the server and answers one adjustment at a time. Both paths use a fresh
server calculation for Copy. No client terrain queries, probe commands,
test channel or dependency on the diagnostic mod enter production.

The [experiment](2026-12-18-phase-11-task-13-ground-probe.md) and its
[scoring rules](2026-12-18-phase-11-task-13-ground-probe-revision.md)
stand as written. They retained A, a fresh server calculation per action.
B missed six of 24 limits on 95th-percentile latency, which excluded both
local options. C itself missed five limits against A and three against B,
all on Inspect or Copy. For example, on idle deck Inspect, one of 30
observations took three updates for A and two did for B. That moved the
95th percentile by a whole update. The run did not establish the cause.

Choosing C accepts that risk for the repeated action. It saved a full
update on adjustments on all four fixtures at idle and under load.
The median local calculation took about 0.017 ms. The queued gain
includes bypassing 21 simulated updates by design. C used 75% fewer
timed server terrain queries than A. Sampling on the guest (D) saved
no full update on Inspect against C or B. Keep D out of scope.

Evidence beside the checkout is in
`../SY-Phase11-Work/Task13/GuestProbe/Revision185344/StockResults.md`.
All 7,936 live checks agreed on one PC. These were valid placements
with simulated Copy and no rendered HUD. Rejection transitions used
separate cases. The player watched part of timing. Eight actions on A
had update gaps over 33 ms, cause unknown. Movement during Copy used
two endpoints in one offline process. Verify production independently.

## What the author gets

Aim at one piece and answer “Where would Scrapyard put its bottom if
it stood on the planet here?” Try offsets, see the result and copy
one XML attribute. Nothing moves. No spawning, content changes,
setting changes or writes to grids, terrain, inventories or saves.

The existing **Measure** tool still records a child relative to its
Parent. Its Ground placement still copies an `OnGround` pin. The new
**Ground** tool works on one piece, needs no Parent and never changes
that selection. It predicts the initial placement on the planet height
map. It cannot predict suspension travel, bounce, collision clearance
after settling, excavations, voxel fill or the top of a deck.

On vehicles, show **both** the planner's terrain samples and distinct
**live wheel support** markers. A rover on a deck can have wheel hits
on the deck while its predicted bottom lies on the planet below.
Live hits explain what supports the rover now. They never enter the
terrain fit, offset, placement decision or copied attribute.

### Using the authoring tool

After the existing item grant, do the whole job with the SY Authoring
Tool and its HUD. Use the bound **Reload** action to switch between
Measure and Ground. Skip unavailable tools. Ground has two states,
**Select** and **Adjust**. A successful inspection opens Adjust.
No cycling through Raise, Lower and Copy to make a change.

| State | Input | Result |
| --- | --- | --- |
| Select | Aim and left-click | Inspect one piece at its effective offset. |
| Adjust | Wheel up / down | Raise / lower the draft by 0.25 m per notch. |
| Adjust | Shift + wheel up / down | Fine adjustment by 0.01 m per notch. |
| Adjust | Shift + left / right click | Raise / lower by 0.25 m without a wheel. |
| Adjust | Left-click | Recheck and copy the displayed draft. Stay in Adjust. |
| Adjust, idle | Right-click | Clear the Ground trial and return to Select. |
| Handheld request pending | Plain right-click | Cancel that request. Leave the prior trial subject to revalidation. |

Only Select uses the crosshair. Walk around, look away or switch tools
without changing the Ground target. Right-click then select the same
piece to reset to its effective offset. A fresh press after the new
controls have been drawn is required to Copy. No action on release.
With no target, ignore scrolling and offer **Select**. In Measure,
Shift + RMB still changes placement. Keep existing Measure inputs intact.

Show the current action and step size on the strip. For example, with
Reload on R and a current trial, use the following as a starting point.

```text
Ground · Adjust                  [R] Measure
[Wheel] ±0.25 m      [Shift + Wheel] ±0.01 m
[LMB] Copy                       [RMB] Clear
```

With Shift held in idle Adjust, show the two alternative click actions.
Show **Cancel** for a pending handheld request and **Refresh** when
the next left-click can only refresh. In B show **Server adjustments**.
While a wheel adjustment is in flight, show the requested offset
separately from the last verified preview. Keep Copy unavailable until
they agree. A local step has no progress state. Show when the predicted
bottom stays put despite an adjustment.

### Optional chat shortcuts

Keep private commands for entering an exact value or operating
without the item. `/sy ground` and `/sy ground -1.75` both inspect the
aimed grid, starting at its effective value or the absolute metres given.
`/sy ground copy` and `/sy ground clear` use the selected trial without
aiming. Clear works without a camera. Keep `/sy measure clear` separate.
Use the same draft for both inputs. After two upward notches from
−1.50 m, typed Copy requests −1.00 m even if the server last saw
−1.50 m. Tool hints and recovery must be usable without opening chat.

### Reading the preview

For a tracked copy of the [example silo](../../mods/ScrapyardExample/Scrapyard/Structures.xml)
on flat ground with default burial, Inspect starts at −1.5 m and
one upward notch previews −1.25 m. Left-clicking to Copy yields
exactly `GroundOffset="-1.25"`.
For a separate example, take a building on a uniform 2 m fall across
20 m, within its slope and variation limits. The default 0.5 m minimum
cover forces at least 2.5 m burial on the high side. Show why further
raising the offset no longer raises the building.
For a fully dynamic rover, +0.25 m adds clearance along its fitted up
before physics starts.

### Display and state decisions

- Keep the fixed upper-right strip and muted steel details. Give the
  tool, current controls, next tool and actual Reload binding. Reserve
  the same space in both tools. Fit at 1080p and ultrawide before
  choosing final line breaks. Reserve the strip space when unequipped
  to keep details anchored. Show conflicts and unassigned Reload with
  guidance to bind it. Never clip a required action.
- Example details for a valid inspection follow. Include the frame
  source, effective and trial values, slope, sample count, signed low
  and high sample heights relative to pivot terrain, the range of
  clearance or burial, and any limiting rule. Give the actual reason
  for failure, such as slope over the configured limit. The count here
  is illustrative. A pasted, untracked silo starts at zero.

  ```text
  Ground       Silo #01 · tracked
  Terrain      Hypothetical terrain placement · ignores decks
  Draft        −1.50 m → −1.25 m
  Slope        0.0° · 25 footprint samples
  Low / High   0.00 m / 0.00 m
  Burial       1.25 m across footprint
  ```

- Draw a restrained live reference, the predicted bottom rectangle
  and small dots at the actual terrain samples. Mark the controlling
  extrema with signed heights, including extrema inside the footprint.
  Keep **Hypothetical terrain placement · ignores decks** visible
  even on a grid. Wrap the notice if needed. If the terrain is far
  below a deck, keep the difference clear in the panel.
- For each confirmed wheel hit, draw a high-contrast outlined tick
  beside the tyre with a short leader ending precisely at the observed
  supporting surface. Use shape and labels as well as color to separate
  live hits from terrain dots. Identify grid versus terrain support
  and report partial or unresolved coverage. Never substitute a
  footprint sample, wheel center or estimated tread position for a
  hit. Keep wheel markers and extrema ahead of optional terrain dots.
- Keep Ground's mode and last trial per authorized player and session.
  A successful aimed chat operation selects the corresponding tool
  for display, including before first equip. A failed operation cannot
  redirect an existing tool press. Show only the active tool's details
  and world drawing. On unequip keep the last valid preview read-only,
  hide controls and cancel handheld delivery. Switching back restores
  the other mode and still-valid selection. Measure's 1,200-tick clock
  continues while hidden. Never restart it or replay a pick.
- Keep the trial until a new inspection, clear, loss or session end.
  Never drag a world-space terrain drawing with a moving grid. When its
  binding moves, becomes unavailable or returns from being hidden, check
  it before displaying the old geometry. Hide stale geometry, retain
  the value as a draft for the same piece and require a fresh result
  before copying. Show **Moved · refresh**. The next adjustment
  refreshes at the proposed value. Copy refreshes at the current
  draft and requires review before another press can write. Neither
  action picks again. No automatic request on equip, aim or motion.
- Handheld actions use the panel only. Show progress while sampling,
  durable restrictions beside the trial, errors for 300 ticks and green
  `Sent to clipboard` for 180 ticks after a normal clipboard call.
  Typed commands give private replies. Confirm delivery by pasting.

## Work in four steps

### 1. Share the planner's full standing calculation

Start with characterization tests in `ScrapyardUnitTests/Planning`.
Use [PieceStand](../../mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/Planning/PieceStand.cs)
and [GroundSamples](../../mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/Planning/GroundSamples.cs)
as the only source of standing math. Keep the synchronous entry points
and the planner's five-point quick look. A Ground inspection always
uses the full path, equivalent to `PieceStand.At(..., quickLook: false)`.

1. Extract resumable traversal and fit accumulation within
   `Engine/Planning`. Use an explicit cursor for both passes. Avoid
   per-sample iterators because the game's profiler mishandles early
   disposal. Let existing calls run the same work synchronously.
   Preserve the exact `SurfaceAt` sequence, double arithmetic, edge
   handling, limits, failure order, `Standing.Samples`, plan costs and
   recorded plan outputs. Avoid adding per-sample allocations or
   drawing storage to normal spawning. Benchmark the hot path before
   and after. Keep the existing quick and full paths covered.
2. Resolve one planet through the existing world adapter. Use
   `PlanetTerrain`, the current effective bottom pivot convention in
   `GroundMap.CurrentPose`, a local `MapFrame` at that site and map
   spot zero. Project the piece's recovered forward onto the tangent
   plane and derive the clockwise heading with `Headings.Of`. Reject
   nonfinite or near-vertical headings, ambiguous gravity, missing
   planet data and unusable surface points. A new local trial does
   not reconstruct a previous cluster's exact site or standing lift.
3. Use a private trial definition referencing the resolved piece.
   Never write into loaded definitions. For tracked pieces look up
   the loaded definition by key and use its processed frame, effective
   offset, slope and variation limits and minimum burial. For a live
   paste use the current mechanical group's live frame and static
   flags and `ContentDefaults` (0 m, 25°, 3 m). Assign the world's
   load-time `Spawn.StaticBurial` explicitly to the trial definition.
   Label live assumptions.
   Never infer a definition by name. Explicit named overrides are
   outside the proposed first version. Flag multi-group owners and
   refuse to export a standalone attribute for an embedded group.
4. Preserve footprint overrides, static burial, dynamic tilt and
   reach, the in-box pivot rule, and static pieces' extra small-grid
   checks. Distinguish the level sampling footprint from the tilted
   bottom drawn with `Standing.World` and the effective box minimum Y.
   Report height along the same up axis as `Standing`. At sample
   height h, signed clearance is `Bottom − h`. Negative means buried.
   Use the full fit's Low and High, including the pivot when eligible.
   Keep small-grid checks separate from the primary fit. Give their
   failure and controlling location when available.
5. Capture a bounded drawing during the actual calculation. Keep
   corners, the eligible pivot and the final extrema along the correct
   axis, including tilted extrema discovered on the second pass.
   Fill the remaining slots evenly and deterministically. Keep full
   counts and indicate thinning. Do not query terrain again to draw.
   Valid geometry that fails a placement rule can be shown as rejected.
   Never draw a default transform or enable Copy on failed terrain.

#### Live wheel evidence

Use the original live grids for the wheel check, including tyres
excluded from a processed footprint. Reuse the validated ray and
tread checks in `Support` and `SupportColumns`. Make observation
optional so ordinary Measure keeps its current ordering, budgets,
support classification and pins. Carry wheel identity through tread
retries separately from permission to retry. Keep retries nonrecursive.
Require the underside hit to belong to the intended wheel
and preserve the confirmed external hit point and surface kind.
The current ray result identifies a grid. Carry the wheel's grid ID
and block cell from the candidate and check the underside hit against
that wheel before associating the two. If the evidence cannot identify
the tyre, leave that marker out.
Never infer individual hits from aggregate support counts.

Bound the diagnostic to eight wheels, one confirmed marker per wheel
and the existing 24-column and 72-cast limits. Prioritize wheel
probes. If wheel count or ray cost exceeds coverage, show the count
checked and flag incomplete results. Leave Measure's existing
over-eight-wheel refusal in place. Distinguish a verified gap from
an unresolved hit. Never call a ray miss proof of an airborne wheel.
Keep confirmed observations separate even on mixed surfaces. A partial
or unavailable wheel survey cannot fail an otherwise valid terrain
trial. With no valid planet, still report the terrain failure.

Collect the evidence on the simulation thread from the verified live
pose at completion. Limit the service to one such survey per tick and
include its cost in the deadline. The marks are a snapshot. Drop them
if the wheel, vehicle or supporting grid moves or loses its binding.
Refresh on the next verified live snapshot, including Copy. A local
step never casts rays. Show **Gap at probes** for the smallest
confirmed clearance across all required probes, excluding the terrain
resting offset. A tyre can still rest outside the sampled bands.
Never recompute physics in Draw.

### 2. Select, adjust and validate one trial

#### 2a. Make a full fit reusable

First extend `StandingPreview` and `GroundTrial` with a bounded,
immutable fit for Ground. Share the actual decision helpers from
`PieceStand.Finish` and the small-grid loop. Preserve the synchronous
planner, step 1 entry points, error text and work accounting. Use
typed failure and limiting-rule codes internally. Avoid parsing
planner messages or duplicating the diagnostic implementation.

- On Inspect and refresh sample at zero, then evaluate the effective
  or requested offset. Preserve the original placement inputs by
  value, including box and minimum Y, static flag, rules, site, heading,
  basis, pivot surface, full `GroundFit`, extrema, and bounded trace.
  Capture ordered eligible small-grid checks with their identity,
  geometry, lowest Y, terrain high, peak and sample count. Do not retain
  full block data or the traversal array. Bound retained storage per
  author and preflight even tracked definitions with extra rectangles.
  Budget one record per eligible rectangle against the total job cap
  (at least nine samples per rectangle). Measure worst-case memory.
- A static bottom is `min(high + offset, low − burial)`. With finite
  nonnegative burial it is already highest at zero. A zero-offset
  obstruction therefore closes the sequence for every offset. Lowering
  can hit an earlier grid. Validate the ordered prefix at zero before
  reuse. Require all checks or a proven first failure. A primary
  slope or variation rejection needs no extra checks. Dynamic pieces
  skip small grids. Recompute tilted footprint, reach, bottom, pose,
  masking, first failure and logical sample count for each draft.
  Separate logical counts from terrain calls actually made.
- Never grant reuse on an unfinished, unreadable, oversized or corrupt
  fit. If a later rectangle is unreadable or oversized during zero fill,
  preserve a proven earlier rejection at the requested offset, including
  its first obstruction and logical count. Otherwise report the error.
  Neither case authorizes Copy or reuse. A completed fit with a placement
  rejection can still be adjusted. Keep doubles for decisions and derive
  the drawing from the trace. Never derive placement from drawing dots.
- A fresh Copy must traverse the actual requested offset. Capture
  enough to evaluate future trials when possible. If a static rejection
  stopped earlier than the zero-offset check would, return that
  rejection and require a new fit on the next adjustment. Never reuse
  that shortened sequence as a zero-offset fit. A passing static Copy
  has visited every qualifying rectangle. Preserve Step 1's full
  calculation and deadline without a second terrain pass for caching.

#### 2b. Schedule server work

Add a Ground service and job in `Engine/Authoring` with thin world
access in `Game/Authoring`. Share the camera ray, owner checks, pick,
`LivePiece` resolution, mapping checks and watch plumbing with
`SelectionService`. Give Ground its own watch and revision. Never call
Measure's parent setter to inspect. Use the existing 150 m ray and
64-grid, 8,192-block and 1,000,000 bounding-cell limits. Keep the
original hit and reference grid identities and verify the whole
mechanical membership. The queue handles Inspect, refresh, B adjustments
and Copy. A C adjustment never enters this queue.

- Use the simulation thread. Start with one active sampling job and
  up to eight outstanding authors including the active one, one job
  per author. Serve accepted jobs in arrival order. Return Busy on
  overload or a second ordinary request from an already busy author.
  A Busy response must not supersede the admitted job or advance its
  trial. Clear and Cancel bypass the sampling queue after access
  and ticket checks. Cancel matches only its own request. Clear fences
  older requests and retires the owner's trial even if busy.
- Initially cap Ground surface calls per tick at the smaller of 500
  and the active `Spawn.SamplesPerTick`. Allow up to 500 fit reductions
  per tick. Include setup and small grids. Keep spawning independent.
  With the default settings both budgets together target 1,000 surface
  calls per tick before any planner overrun for a single spot. Measure
  concurrent load. Charge the map origin separately from planner
  counts. Preserve the 100,000-sample planner limit per rectangle.
  Reuse one working array at a time. Bound setup, grid refresh,
  finalization and total job lifetime as well. Profile the worst live
  group and worst terrain case separately. No partial fit becomes valid.
- Use a 600-tick request deadline including queue time, with an earlier
  server cutoff that leaves time for delivery. Preflight the minimum
  required ticks, including both fit passes, all eligible small-grid
  rectangles, queue wait and final verification. Use checked wide
  arithmetic. Fail explicitly when work cannot finish in budget.
  Do not allocate a sample array for each waiting player or consume
  the director's planning budget. Verify responsiveness under load
  and tune these proposed limits from timings.
- Capture the ray at the press. After cheap access, throttle and queue
  checks, use `SelectionWorld.Pick` on the simulation thread and install
  the full `ParentWatch` at admission. Count admission, activation and
  final refreshes against one full group snapshot per tick across Ground.
  Give active work priority. Return Busy for excess picks before casting.
  Queue the ticket, `LivePiece.Identity()` and watch, leaving full block
  data and sample buffers out of the queue. Adjustments and Copy refer
  to the existing trial watch. Never recast to choose a replacement.
  Watch group release and member additions and removals, including
  rotor, hinge and piston changes, plus split, merge and close on all
  members. At activation use `Refresh`, resolve again and check
  `SameMapping` and watch validity before sampling.
  Recheck access, watch, mapping, effective geometry, reference pose,
  planet and settings before publishing. Release job-owned watches
  on rejection, cancellation, timeout or failure. Transfer ownership
  to a retained trial only on acceptance. Release its watch on clear,
  replacement, invalidation, access loss, disconnect or unload. Never hold
  game objects in a result. Close, split, merge, group or tracking
  change invalidates that target. Keep a separate invalidation path
  from Measure even for the same grid.

#### 2c. Own the trial and the draft

- The server retains one immutable baseline per author with a trial ID
  bound to the peer, player and session. A new accepted inspection
  creates a new ID. Publish a strictly newer revision with each accepted
  server result, even a rejected placement. Bind it to the verified
  snapshot, exact returned offset and result. Keep the original geometry
  and fit together until replacement. In B, a reused fit keeps its
  original pose anchor. Busy and failed requests never apply a step.
  A failed replacement disables Copy until an explicit recheck or
  selection. Never silently copy the old piece.
- The client owns the displayed draft and a local generation separate
  from the server revision. Bind each to the trial and current snapshot.
  For C evaluate every accepted adjustment locally, immediately replace
  the displayed value and prediction, and advance only the local
  generation. No terrain queries, live surveys, network or server
  acknowledgment for that change. A new draft invalidates previous
  clipboard permission, including after a round trip back to the same
  value. Use the same evaluator on a local host.
- For B send one absolute proposed offset against the current revision.
  Recheck the retained target and use the server fit if still current.
  If the fit needs refreshing, obtain it at the same target and evaluate
  the proposed value. Allow a fresh snapshot to restore C when it fits.
- Only during a handheld B wheel adjustment, keep at most **one**
  subsequent absolute target. Apply new notches to the latest requested
  value, replacing that target. Keep the in-flight ticket, generation
  and confirmed draft separate from this intent. Never queue individual
  steps. A successful matching B reply on the same reusable fit can
  advance the preview. Never send a follow-up from the reply handler.
  Network processing can precede this update's input refresh. Keep
  Cancel available through the handoff. In simulation require a fresh
  eligible input sample after the reply, process resets and Cancel
  first, then send the latest target once against the new revision
  only if it differs. Treat an uninterrupted handoff as one pending
  operation for wheel rearming. Drop the unsent target on a missed
  input sample, cancellation, input reset, focus or binding loss,
  changed baseline, mode change, Busy, timeout, rejection or any failed
  guard. Show the accepted value on recovery. Never retry a lost request.
- For both paths use the invariant finite single-precision content
  domain. Reject malformed, ambiguous or unsupported numbers and
  overflow. Share `PinXml.Number` and its reader check without changing
  pin output. Start from the draft's round-trip decimal spelling, or
  the latest requested value during the B wheel gesture above.
  Add or subtract exactly 0.25 or 0.01 in decimal per step. Reparse
  through the content reader and require the signed stored change to
  match within 0.0001 m. Reject unrepresentable input, silent decimal
  rounding, no change or an oversized jump. Keep the prior draft on
  failure. Normalize negative zero. Copy the plain decimal spelling
  of the verified server value.
- **Hendrik's decision — warn and allow Copy.** Inspect shows the
  effective offset, including inherited values. Allow adjustments through
  zero and explicit Copy on an otherwise valid current trial. Warn when
  a static piece ignores a positive offset or a fully dynamic piece
  ignores a negative one. Show the trial value and predicted placement.
  Copy the confirmed value without clamping it to zero. Keep a separate
  warning for a valid negative static offset masked here by minimum burial. Zero is
  valid. Keep the loader's validation and inheritance rules unchanged.

#### 2d. Refresh and Copy

1. Watch membership, identity, mapping and access independently on
   the server. Send correlated loss notices even while hidden. On the
   client check replicated reference, full membership, rigid member
   poses, wheel hubs and support bindings each simulation update while
   a trial exists, including hidden and pending states, and before use.
   Latch motion beyond tolerance or a gap in observation until a verified
   refresh, even if the piece returns to its old pose. A missing member
   disables display and Copy. Do not retain hooks on lost local entities.
   A lost identity or mapping retires the trial. A missing or moving
   external support hides its affected markers only. Ground needs its
   own stationary check. `LivePiece.Moving` counts all angular motion.
   Exempt only verified rotation about a wheel axle with a stationary
   hub and unchanged planner geometry. Keep Measure unchanged.
2. Compare to the captured pose, never the previous frame. Start with
   inclusive limits of 0.02 m on position, hub and box-corner displacement
   and 0.00175 on each unit forward/up vector difference. Check site,
   heading, reference and relative member frames. Require a stationary
   piece. Reject movement beyond tolerance during work or delivery.
   Hide stale results. Retain the draft only for the same identity.
   After settling, an adjustment requests a new fit at the proposed
   value. Copy on a stale trial requests **refresh only** and cannot
   write, even if the piece has returned.
3. At Copy capture trial ID, expected server revision, draft generation,
   absolute offset and displayed outcome. A placement rejection can
   request a recheck. An unavailable fit or uncertain delivery permits
   refresh or reselection only. Never accept guest evidence as authority.
4. Evaluate the requested offset on the server against the retained fit
   and **its original geometry**. Independently re-resolve and run a
   fresh full standing check at that offset on the current piece. Never
   substitute the refreshed box or lowest Y into the old fit. Compare
   before replacing the baseline. A missing baseline permits refresh
   only. A changed identity or mapping always stops.
5. Require exact agreement on planet, static status, rules, limits,
   effective and requested offsets, grid identities, stopping grid,
   sample counts, failure and masking flags. Check geometry including
   ordered small-grid boxes and lowest Y within the positional limits.
   Compare predicted frames as above, bottom within 0.02 m and slope
   within 0.1°. A changed rule wins even inside tolerance. Do not compare
   sampled heights or live hit coordinates bit for bit. Keep a fixed
   motion anchor across accepted jitter until a new inspection or review.
6. Publish the fresh result with a successor revision. Only an unchanged,
   valid Copy can authorize one write. First validate correlation,
   access, binding and delivery guards. Discard a superseded or unsafe
   reply entirely. It cannot change the draft, restore a preview or
   write. For a current reply, independently compare the displayed
   draft with the server result using the same outcome and placement
   checks. If either side reports a placement change, withhold the
   write and replace the old draft with the fresh result. Show
   **Changed · review and copy again** for a valid
   replacement or the actual reason for rejection. If local evaluation
   disagrees with a server result for the same fit, drop local reuse
   and use the authoritative B view for that revision.
7. Require presentation of the replacement and another explicit Copy
   before writing. A stable valid replacement succeeds on that press.
   A rejected placement stays blocked until a valid result is reviewed.
   A change found by typed Copy brings Ground forward and also returns
   private details. A successful Copy leaves the selection adjustable.

### 3. Deliver the same result to the tool and chat

- Add command metadata, parsing, help and examples together in
  `Engine/Commands`. Route `ground` separately through `CommandChat`
  and `CommandClient`, including malformed commands. Distinguish it
  from `measure ground`. Keep private replies within 1,983 UTF-8 bytes.
  Share typed requests and result validation across both inputs.
- Add `GroundClient`, `GroundServer` and a distinct versioned Ground
  packet family on the existing secure report channel. Wire the
  session in `ScrapyardSession.Selection` and `.Reports`. Leave
  Measure wire version 6 and existing report formats unchanged.
  A local host submits directly to the same budgeted service. Send a
  ticket and action. Only Inspect sends a ray with optional absolute
  offset. Adjust in B, refresh and Copy send a trial ID, expected server
  revision and absolute offset. Require an exact revision match even for
  refresh. Echo the request identity and expected revision separately
  from the returned revision. Mark whether a B reply used the same
  baseline or had to refresh it. Keep draft generation local. Never
  trust a client-supplied hit, transform, definition,
  sample, outcome or permission.
- Validate the authenticated sender, direction, current `ReportPeer`
  key, session, admin and player identity at admission, while queued,
  at execution and delivery. Keep monotonic request numbers per family,
  unique request IDs and revision checks. Share pick throttling and
  once-per-session refusals. Bound pending work and responses to a
  single `ReportWire.MaxPacket` (4,096 bytes) per message. Reject
  malformed, trailing, stale, oversized and mismatched packets before
  acting. Apply the same result limits on host and guest.
- Send a typed status with bounded names, reference and member IDs,
  revision, exact offset, limits, sample counts, extrema, live and
  predicted geometry and compact reason codes. Start with at most
  64 displayed terrain points relative to a double-precision origin.
  Budget separately for up to eight live wheel hits with wheel identity,
  surface kind, supporting grid binding when applicable and hit position.
  Verify wheel membership, unique identities, surface and coverage counts.
  Validate numeric ranges, finite rigid frames, counts, flags and
  coordinates. Prove the worst packet size. Drop optional samples
  first, never extrema, confirmed wheel hits or required warnings.
  Keep corners, eligible pivot and obstruction too. Never send XML.
  Build the single attribute locally after validation.
- Send the reference anchor, member IDs and wheel bindings. Keep all
  member poses on the server for authoritative checks. As in the probe,
  capture other rigid poses locally on the first verified bind instead
  of sending 64 matrices. Compare to those anchors during the trial.
  This cannot detect a change that finished before first replication.
  Recheck the full server geometry on Copy and test delayed replication.
- Keep original small-grid identities, boxes and mapping checks on the
  server. C needs the ordered checks, total eligible count and stopping
  index. For each check send only lowest Y, terrain high, sample count
  and a compact relative peak for drawing. Compare by ordinal against
  the same revision. The server verifies which grid that ordinal names.
- Measure encoded sizes including headers and multibyte names.
  C adds the reusable decision inputs to the authoritative result.
  Check completeness, ordering, numeric domains, nonnegative burial
  and consistency with the server result before local use. Only display
  positions may lose precision. After thinning optional points, if C
  still exceeds the limit, return B directly in one packet with all
  mandatory information and an explicit mode flag. A separate reuse flag
  tells whether a valid fit survives on the server. With reuse off, omit
  the cache, disable local steps and require a fresh fit before the next
  adjustment or Copy. Never infer reuse from C or B. Use the same rule for
  replacements, stale revisions and host calls. B retains the data
  server-side. If even B cannot fit, return a short refusal with no
  usable permission. Never downgrade a malformed packet into a trusted
  reply. Pin the actual production byte counts in tests.
- Extend the existing cancellation between reports and measurement
  copies to Ground. Only the newest explicit copy producer can write.
  A newer trial, clear, invalid command, cancellation, timeout, lost
  access, disconnect or unload cannot let an old answer copy or revive
  the preview. Gate handheld delivery on the same body, equipped item,
  visible controls and current tool. Preserve private typed operation
  without equipment. Test reentrant callbacks and late successes.
  Bind each pending action to its immutable input and draft generation.
  Consume write permission before invoking the clipboard, even on a
  reentrant callback or exception. Clear pending intent on all exits.
  After cancellation, timeout or lost acknowledgment, require a
  correlated refresh if the server could have advanced. For a stale
  revision on the same trial return the current snapshot, revision
  and server value without executing the requested change. Only a
  still-current, correlated stale-revision response may replace the
  draft, including in C. Show **Changed · review**, discard unsent
  intent and require a fresh explicit action. Never overwrite a newer
  draft with a late reply. If the trial changed identity or no longer
  exists, offer Select or Clear. Never replay a relative adjustment.

### 4. Integrate controls and drawing

- Extend `ToolControls`, `AuthoringTool`, `ToolHud` and session input.
  Replace the placeholder toggle with the Select and Adjust states.
  Use the current primary, secondary, modifier and mouse Reload bindings
  for both hint and switch. Reject ambiguous combinations. Preserve
  release-to-arm for buttons, including after Inspect, Copy, Clear,
  Cancel, a modifier change or a failed draw. Require a neutral input
  and a successfully presented action before accepting a new press.
  Bind clicks to the displayed action, trial and draft. A Shift-click
  must never become Copy or Clear on release. Suppress conflicting
  button and wheel input in the same update. Do not copy a newer
  draft than the author has seen.
- Read `MyAPIGateway.Input.DeltaMouseScrollWheelValue()` in the
  existing input path only. The installed `VRage.ModAPI.IMyInput`
  exposes it. `MyVRageInput` subtracts previous from current using
  the raw wheel movement from `MyDirectInput`. Verify the sign and
  units with the equipped item on the stock client before finalizing
  the mapping. Start with 120 units per notch as a test assumption.
  Accumulate partial notches with sign. Discard any remainder when
  step size, focus, tool, selection, pending state or binding changes.
  Count each input update once even with several simulation ticks.
  Require a neutral, eligible wheel update before arming on entry,
  focus return, a target change or the end of a pending operation.
  Consecutive wheel events within one armed gesture need no click
  or button release.
- **Reject counter resets before interpreting or clamping a delta.**
  `MyVRageInput.ClearStates` saves the previous accumulated wheel
  total, then clears the current state on focus loss or input disable.
  The resulting delta can equal the negative of the entire total.
  Read `PreviousMouseScrollWheelValue()` and `MouseScrollWheelValue()`
  together. Treat nonzero → zero in either direction as a reset by
  default. Also reject a discontinuity between the last observed total
  and the next previous value when an input update was missed. Discard
  the delta, partial notch, unsent target and sampled action. Disarm
  until a later neutral update with valid focus. Never rely on whether
  the game calls `HandleInput` on the unfocused update.
  A genuine reversal can also land exactly on zero. Allow that case
  only if a verified independent signal distinguishes it from a reset.
  Otherwise skip the ambiguous input and keep Shift-click available.
- Apply whole notches in order on the simulation thread. Bound a burst
  to eight steps per update, drop excess with visible feedback and
  never replay a backlog of notches. Validate every step before
  publishing a batch. On failure keep the old draft. For B or a
  refresh, submit at most one absolute target per batch. Recheck the
  input context on consumption.
- Leave native controls untouched. `MyThirdPersonSpectator.UpdateZoom`
  can read the same wheel during Look Around or gamepad use. Suppress
  Ground scrolling when Ctrl or Alt is down, the bound `LOOKAROUND`
  action is pressed, `IsJoystickLastUsed` is true or Reload competes.
  Ctrl + Alt can change rotation speed and Ctrl + wheel can move a
  paste preview. Check both camera views and show the click alternative
  when the wheel is unavailable. The native clipboard can also consume
  the same left-click before session input. Verify paste and dismissal
  in Select and Adjust. Suppress tool input through the closing click
  and require a neutral update before rearming. Verify the available
  ModAPI signals on the stock client before choosing the guard.
  Ignore clicks and deltas through chat, menus, pause, hidden HUD,
  another tool, spectator, lost focus or an unarmed item. Test focus
  return with the wheel still turning.
- During a pending handheld request the only accepted button press
  is fresh, unmodified RMB for Cancel. Discard Shift-clicks and Clear.
  Ignore scrolling except to update the single B wheel target in 2c.
  No such exception during Inspect, refresh, Copy or a typed request.
  Clear by tool only while idle. Typed Clear still fences pending work.
  For pending typed requests show waiting and ignore tool input.
  On Cancel invalidate the request locally at once, release server
  work on cancellation or deadline, and ignore late delivery.
  No mode or tool switch through a pending handheld action.
  A valid typed Measure command
  cancels a pending handheld Ground action before taking over. Late
  delivery cannot switch tools, change the panel or write the clipboard.
  Keep Measure's existing pending rules. Keep independent
  client and server guards so a drawing or local input fault cannot stall
  server cleanup. Reset both states on loss of access, disconnect or unload.
- Add a Ground layout and view using `PanelLayout`, `HudPanel`,
  `MeterColours` and existing camera projection and binding facilities.
  Keep world data in doubles until projection. Use the actual drawn
  rectangles, viewport offset and alert reservation for label placement.
  Clip behind-camera points. Keep a fixed marker and label budget and
  cache stable text. Never allocate per terrain sample in Draw. No
  game calls in Engine and no drawing on a dedicated server. Verify
  new API use against installed assemblies and the script whitelist.

## Acceptance and evidence

| Check | Expected evidence |
| --- | --- |
| Planner parity | Require bit-identical doubles and identical `SurfaceAt` call order, counts, failures, costs and recorded plans for baseline and revised quick and full paths. Compare multiple job slice sizes with the synchronous result. Include flat, slope, curved moon, interior low point, outlying pivot, override, tilted extrema, small-grid failure and near-limit footprints. |
| Offset replay | Compare zero-fill C, B and decoded fits to fresh full results at each offset. Include an earlier failing grid followed by an unreadable or oversized one, a zero obstruction, truncated and corrupt prefixes, primary rejection, dynamic reach flip, masking and minimum-Y drift. Check logical counts, extrema, failure order, pose and limits. |
| Offsets | Raise −0.3 and lower 0.2. Both must copy exactly `GroundOffset="-0.05"`. Add and reverse fine steps across zero. Reject a 0.25 step stored as 0.5 and a lost 0.01 step. Exercise both ignored signs, inherited offsets and minimum burial. Round-trip each exported attribute through content validation. |
| Tool first | Starting with the item, select, adjust, verify, copy, clear, reselect, cancel and recover without chat. Test partial and multiple notches, rapid reversal, Shift transitions, wheel plus click, remapped Look Around, gamepad-last state and wheel-free controls. Paste and cancel a grid preview in both Ground states. No unintended Ground action, toolbar change, zoom, chat or clipboard write. |
| Input reset | Simulate positive and negative counters returning to zero, including one notch, a large spin, partial input and a real reversal. Disable and restore input. Alt-Tab to an editor after Copy and during B. Exercise both observed and missed reset updates. Require unchanged draft, no trailing send and a neutral update before fresh input. |
| Pending wheel | Delay a B reply by 21 updates. Spin in both directions. Require one in-flight request and at most one latest absolute follow-up, none if the target returns to the sent value. Deliver the reply just before Alt-Tab, Cancel or a missed input sample in the same update. Require no follow-up. Lose a reply or change the fit. No replay. Ignore all wheel input during Copy. |
| Shared draft | Count zero messages, casts or terrain queries for an ordinary C adjustment. Use chat Copy after tool changes and the tool after a typed trial. Change drafts back to the same value while an older reply is in transit. Confirm no stale write. |
| Fit delivery | Measure a compact C reply for 63 small grids and test larger tracked definitions. Combine maximum UTF-8 labels, 64 members, eight marks and 64 dots. Check C, thinned C, B and mandatory overflow. Reject inconsistent counts, truncated frames and trailing bytes. Test a non-reusable early Copy rejection, stale refresh and stale C Copy beside a superseded reply. |
| Selection | Tracked silo at −1.5 m, untracked paste with nondefault world burial, live rover, wheel roll, narrow footprint, moving and embedded groups. A parked rover with small pose and fit jitter copies on the first press. Test both sides of the motion threshold and a rule change within tolerance. |
| Wheels | Check the six-wheel cart, bare terrain, slope, deck above terrain, mixed surfaces, a lifted wheel, ambiguous underside, tread retry and more than eight wheels. Verify marker ownership and endpoints, partial coverage and removal on movement. Compare standing results with markers enabled and disabled. |
| Recovery | Reject queued splits, merges and mechanical attach or detach even if the hit grid ID survives. Lose a B reply after the server advances. Deliver late results after Cancel and Clear. No double step, restored trial or stale copy. Move away and back while Measure is active, or lose replication while pending. Require refresh and review before Copy. |
| Scheduling | Run alongside a director job with default and low budgets. Check same-author Busy, typed Measure during a pending Ground step, and unload with active and queued work. Require zero remaining watches, callbacks and jobs. |
| Delivery | Host and guest match for the same request. Exercise competing authors, queue saturation, malformed and reordered packets, changing access, reconnect, timeout, reinspection, stale Copy, unavailable clipboard and races with reports and pins. Verify private output. |
| HUD | Inspect, adjust, copy, clear, switch away and back. The previous Measure parent and placement survive. Test an unassigned, remapped and conflicting Reload, a held button, typing, lost focus, hidden HUD, missing grid, no planet, bright terrain and deck markers. Exercise 1920 × 1080 and 3440 × 1440 at 100%. |
| Negative checks | In scratch, deliberately lose an extremum, bypass stale Copy rejection, accept a wrong peer, change a tilt sign, evaluate the old fit against the new box, replay one wheel delta and ignore a draft generation. Catch each fault and record a clean rerun. |

Add unit cases under `projects/ScrapyardUnitTests` and real-world cases
under `mods/ScrapyardTests`. Register game cases in `GameTestList` and
`tools/InGameCases.txt`. Use existing example content without edits.
In Torch compare the preview with an independent planner invocation at
the same site and heading. Log sample counts, maximum work per tick and
wall time, including cancellation. Separate initial placement from any
observed physics drift. Check identical grids and inventories before
and after inspection. Include guest delivery and server-only execution.

Measure Inspect, adjustment and Copy to usable display separately
on host and guest. Report median, 95th percentile and worst in ticks
and milliseconds for idle and queued trials, including B. Record calls,
bytes and frame intervals. Require same-update evaluation for C on
unchanged targets. Investigate repeatable Inspect or Copy stalls before
sign-off. Keep the original diagnostic score intact.

Run the [full suite and evidence checks](2026-12-15-phase-11-handoff.md#evidence-and-player-testing)
on the isolated dev server. Archive both run IDs, reports, matching logs,
source hashes and schemas. Obtain fresh independent review of results
before code approval. Start client acceptance with the tool alone.
Confirm one notch, a quick spin, Shift fine control and wheel-free
adjustment on the silo, then test a rover and a deck from standing
height. Paste the attribute and verify the displayed value. Check
switching and daylight visibility of distinct planner dots and wheel
ticks beside tyres. Then test optional chat and mixed input. Test
guest behavior on a separately approved player package when available.
Record simulations and gaps including physical slope replay. No
Workshop update is part of this plan.

Update the author guide, design, implementation notes and handoff with
the final controls, limits and evidence. Follow the [working agreement](2026-12-15-phase-11-handoff.md#working-agreement)
for approval, commits and publication. Keep the Task 12 deferred checks
visible for phase closeout. Loot and processing tools remain separate.
