# Phase 11, Task 13 — Ground contact

Plan for approval, 18 December 2026. Start from master `3f85086`.
This expands [Task 13](2026-12-14-phase-11-authoring-and-settings.md#task-13--ground-contact)
and preserves the [build 20 HUD](2026-12-15-phase-11-handoff.md#build-20-muted-steel-checks).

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

### Controls and chat

Use the existing SY Authoring Tool. The bound **Reload** action switches
between Measure and Ground. Right-click cycles the four Ground modes in
table order. Left-click performs the displayed action once per press.
Keep Shift + RMB for Measure placement only. Skip unavailable tools.

| Ground mode | Action | Chat equivalent |
| --- | --- | --- |
| Inspect | Pick the aimed grid and start at its effective offset. | `/sy ground` |
| Lower | Subtract 0.25 m from the selected trial. | Aim and enter the desired absolute value, e.g. `/sy ground -1.75`. |
| Raise | Add 0.25 m to the selected trial. | Aim and enter the desired absolute value, e.g. `/sy ground 0.25`. |
| Copy | Recheck the selected trial and copy its attribute. | `/sy ground copy` |

Only Inspect and the two aimed chat forms pick a grid. The numeric
form starts a new trial at the typed value. Lower, Raise and Copy keep
the inspected target even if the crosshair moves. Show its name and
the proposed change before each click. For an exact typed replacement
aim at the intended grid again. Offer **Inspect** when no trial
exists. Propose `/sy ground clear` to discard just this trial, even
without a camera. Keep `/sy measure clear` independent.

For a tracked copy of the [example silo](../../mods/ScrapyardExample/Scrapyard/Structures.xml)
on flat ground with default burial, Inspect starts at −1.5 m and
Raise previews −1.25 m. Copy yields exactly `GroundOffset="-1.25"`.
For a separate example, take a building on a uniform 2 m fall across
20 m, within its slope and variation limits. The default 0.5 m minimum
cover forces at least 2.5 m burial on the high side. Show why further
raising the offset no longer raises the building.
For a fully dynamic rover, +0.25 m adds clearance along its fitted up
before physics starts.

### Display and state decisions

- Keep the fixed upper-right strip and muted steel details. Give the
  tool name, mode, action, next mode and actual Reload binding. Reserve
  the same space in both tools. Fit at 1080p and ultrawide before
  choosing the final line breaks. Prefer two lines. If needed, use a
  shared third line for switching and reserve it when unequipped so
  the details stay anchored. Never hide a binding conflict or clip a
  required action. Show unassigned Reload and preserve chat access.
- Example details for a valid inspection follow. Include the frame
  source, effective and trial values, slope, sample count, signed low
  and high sample heights relative to pivot terrain, the range of
  clearance or burial, and any limiting rule. Give the actual reason
  for failure, such as slope over the configured limit. The count here
  is illustrative. A pasted, untracked silo starts at zero.

  ```text
  Ground       Silo #01 · tracked
  Terrain      Hypothetical terrain placement · ignores decks
  Offset       −1.50 m → −1.25 m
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
  before copying. A moved piece can be rechecked by adjusting it or
  requesting Copy. No automatic repeat request on equip or aim.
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
Refresh on the next explicit action. Never recompute physics in Draw.

### 2. Select, adjust and validate one trial

Add a Ground service and job in `Engine/Authoring` with thin world
access in `Game/Authoring`. Share the camera ray, owner checks, pick,
`LivePiece` resolution, mapping checks and watch plumbing with
`SelectionService`. Give Ground its own watch and revision. Never call
Measure's parent setter to inspect. Use the existing 150 m ray and
64-grid, 8,192-block and 1,000,000 bounding-cell limits. Keep the
original hit and reference grid identities and verify the whole
mechanical membership.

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
  finalization and total
  job lifetime as well. Profile the worst live group and the worst
  terrain case separately. No partial fit becomes a valid result.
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
- Treat a displayed preview as an immutable snapshot. Use a server
  revision bound to owner, session and trial. Apply one step to the
  confirmed value. No optimistic accumulation or retargeting. Mark
  an unsuccessful replacement clearly and revoke old copy permission.
  Retain a selected target and draft on a recoverable placement failure
  so the author can adjust it. A failed replacement pick must never
  leave Copy pointing at the old target without an explicit recheck.
- Every Copy re-resolves the selected group and runs the full standing
  check at the current site. A lost identity or mapping invalidates the
  trial. For the same piece, compare the effective geometry, site and
  heading within tested tolerances for stationary jitter. Check the
  planet, trial value, limits and discrete outcome exactly, including
  the failure code, limiting rule and whether burial masks the offset.
  Never require bitwise equality of sampled heights, slope or wheel
  hits between inspections. A parked rover must survive small variations
  in the fit. Require review for material changes to predicted height
  or tilt beyond tested tolerances even when the outcome stays valid.
  A changed rule or failed check always takes precedence over numeric
  tolerance. If changed, show **Changed ·
  review and copy again**. Do not write until a later explicit Copy
  confirms that result. If chat Copy discovers a change while Measure
  is active, bring Ground forward and show the revised details in
  the private reply too. Never accept a second Copy against a revision
  the author has not received. Reject motion beyond those tolerances
  during a job. Ignore wheel spin only where the planner geometry is
  unchanged. Compare to the confirmed pose to avoid drift. Record the chosen
  tolerances and boundary tests before enabling Copy.
- Offset input and XML use the same invariant, finite single-precision
  domain as the content reader. Reject ambiguous decimals, exponents
  unsupported by the reader, malformed input, overflow and steps too
  small to change the value. Share the verified plain-decimal formatter
  from `PinXml.Number` without changing pin output. Step from the
  confirmed value's round-trip decimal spelling. Add or subtract exactly
  0.25 in decimal, then parse through the actual content reader and
  verify the stored change is 0.25 m within 0.0001 m. Avoid silently
  rounding an input outside decimal precision. Reject a half-metre jump,
  no change or an unrepresentable result. Explain how to re-aim and use
  an exact typed trial. Normalize negative zero. Copy the plain decimal
  spelling verified to reload as the confirmed value.
- **Hendrik's decision — warn and allow Copy.** Inspect shows the
  effective offset, including inherited values. Allow adjustments through
  zero and explicit Copy on an otherwise valid current trial. Warn when
  a static piece ignores a positive offset or a fully dynamic piece
  ignores a negative one. Show the trial value and predicted placement.
  Copy the confirmed value without clamping it to zero. Keep a separate
  warning for a valid negative static offset masked here by minimum burial. Zero is
  valid. Keep the loader's validation and inheritance rules unchanged.

### 3. Deliver the same result to chat and the meter

- Add command metadata, parsing, help and examples together in
  `Engine/Commands`. Route `ground` separately through `CommandChat`
  and `CommandClient`, including malformed commands. Distinguish it
  from `measure ground`. Keep private replies within 1,983 UTF-8 bytes.
  Share typed requests and result validation across both inputs.
- Add `GroundClient`, `GroundServer` and a distinct versioned Ground
  packet family on the existing secure report channel. Wire the
  session in `ScrapyardSession.Selection` and `.Reports`. Leave
  Measure wire version 6 and existing report formats unchanged.
  A local host submits directly to the same budgeted service. A guest
  supplies only an action, ticket, ray for an aimed request, optional
  numeric trial or expected revision as appropriate. Never trust a
  client-supplied hit, transform, definition, sample or permission.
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
  If required information cannot fit, refuse the result safely.
  Never send XML for the client
  to trust. Build the single attribute locally after validation.
- Extend the existing cancellation between reports and measurement
  copies to Ground. Only the newest explicit copy producer can write.
  A newer trial, clear, invalid command, cancellation, timeout, lost
  access, disconnect or unload cannot let an old answer copy or revive
  the preview. Gate handheld delivery on the same body, equipped item,
  visible controls and current tool. Preserve private typed operation
  without equipment. Test reentrant callbacks and late successes.
  After cancellation, timeout or lost acknowledgment, treat the trial
  as unconfirmed if the server could have advanced it. Reject a stale
  revision without applying a step or copying. For the same trial and
  current owner, return the latest revision and offset with a review
  notice in the correlated reply. Require another explicit action.
  If the trial changed identity or no longer exists, offer Inspect or
  Clear. Never retry a relative adjustment automatically.

### 4. Integrate controls and drawing

- Extend `ToolControls`, `AuthoringTool`, `ToolHud` and session input.
  Replace the second tool's placeholder toggle with its own four-mode
  state. Use the existing primary and secondary Reload key, modifier
  and mouse reads for both the actionable hint and the switch. Handle
  clear, remap and conflicts while equipped. Keep release-to-arm,
  one action per press and checks at input and simulation time.
  No clicks through chat, menus, pause, hidden HUD or another item.
- During a pending Ground action show progress and RMB Cancel. Invalidate
  the request locally at once, release server work on cancellation or
  deadline, and ignore late delivery. No mode or tool switch through a
  pending action via handheld controls. A valid typed Measure command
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
| Offsets | Raise −0.3 and lower 0.2. Both must copy exactly `GroundOffset="-0.05"`. Reject a 0.25 step stored as 0.5. Exercise zero, both ignored signs, an inherited ineffective offset and minimum burial masking. Round-trip each exported attribute through content validation. |
| Selection | Tracked silo at −1.5 m, untracked paste with nondefault world burial, live rover, wheel roll, narrow footprint, moving and embedded groups. A parked rover with small pose and fit jitter copies on the first press. Test both sides of the motion threshold and a rule change within tolerance. |
| Wheels | Check the six-wheel cart, bare terrain, slope, deck above terrain, mixed surfaces, a lifted wheel, ambiguous underside, tread retry and more than eight wheels. Verify marker ownership and endpoints, partial coverage and removal on movement. Compare standing results with markers enabled and disabled. |
| Recovery | Reject queued splits, merges and mechanical attach or detach even if the hit grid ID survives. Lose an adjustment reply after the server advances. Race Cancel and Clear against completion. No double step or stale copy. Move the trial while Measure is active, then type Copy. Show the changed result before another Copy can succeed. |
| Scheduling | Run alongside a director job with default and low budgets. Check same-author Busy, typed Measure during a pending Ground step, and unload with active and queued work. Require zero remaining watches, callbacks and jobs. |
| Delivery | Host and guest match for the same request. Exercise competing authors, queue saturation, malformed and reordered packets, changing access, reconnect, timeout, reinspection, stale Copy, unavailable clipboard and races with reports and pins. Verify private output. |
| HUD | Inspect, adjust, copy, clear, switch away and back. The previous Measure parent and placement survive. Test an unassigned, remapped and conflicting Reload, a held button, typing, lost focus, hidden HUD, missing grid, no planet, bright terrain and deck markers. Exercise 1920 × 1080 and 3440 × 1440 at 100%. |
| Negative checks | In scratch, deliberately lose an extremum, bypass stale Copy rejection, accept a wrong peer and change the sign of a tilt projection. Each targeted test must catch its fault. Record the clean rerun. |

Add unit cases under `projects/ScrapyardUnitTests` and real-world cases
under `mods/ScrapyardTests`. Register game cases in `GameTestList` and
`tools/InGameCases.txt`. Use existing example content without edits.
In Torch compare the preview with an independent planner invocation at
the same site and heading. Log sample counts, maximum work per tick and
wall time, including cancellation. Separate initial placement from any
observed physics drift. Check identical grids and inventories before
and after inspection. Include guest delivery and server-only execution.

Run the [full suite and evidence checks](2026-12-15-phase-11-handoff.md#evidence-and-player-testing)
on the isolated dev server. Archive both run IDs, reports, matching logs,
source hashes and schemas. Obtain fresh independent review of results
before code approval. In the local stock client check the silo, rover
and a deck from standing height, verify the copied attribute by pasting,
and verify switching and daylight visibility of distinct planner dots
and wheel ticks beside tyres, including with a deck under the rover. Test guest
behavior on a separate approved player package when available. Record
simulated and untested cases explicitly, including any gaps in physical
slope replay. No Workshop update is part of this plan.

Update the author guide, design, implementation notes and handoff with
the final controls, limits and evidence. Follow the [working agreement](2026-12-15-phase-11-handoff.md#working-agreement)
for approval, commits and publication. Keep the Task 12 deferred checks
visible for phase closeout. Loot and processing tools remain separate.
