# Phase 11 Task 10 — Draw measurement selections

**Approved plan, 2026-12-16.** Task 10 covers From and Measured only.
Astra passed the final recheck. Baseline `bdbeb3b` includes the
[Task 9a results](../Scrapyard-Implementation-Notes.md#phase-11-task-9a-irregular-support).
Follow the [working agreement](2026-12-15-phase-11-handoff.md#working-agreement)
and the [phase checkpoint](2026-12-14-phase-11-authoring-and-settings.md#task-10--draw-measurement-selections).

## What the author sees

1. Aim at a hangar and enter `/sy measure from`. A cyan **From** box
   and label stay on the hangar while the selection is valid. There
   is no timer on From.
2. Aim at a vehicle and enter `/sy measure`. An amber **Measured** box
   and its label appear alongside From. The mode says why the survey
   chose fixed or ground. Keep the existing private chat and XML.
3. Move around to inspect the two boxes. Measured expires **1,200
   simulation ticks after confirmation**, about 20 seconds at normal
   speed. From remains. Moving the camera or the vehicle never renews
   the timer or changes the pin. After moving a vehicle, measure again
   for new values.
4. A new measurement attempt immediately removes the old Measured
   preview, even on a miss. An uncertain survey leaves a valid From
   and the clipboard alone. Retry with `/sy measure fixed` or
   `/sy measure ground`. Use `/sy measure clear` to finish.

Both drawings are private to the requesting admin. They work on
a local host offline or online and for a connected guest. No Text HUD
API dependency, tool grant, new setting or persisted selection.
Task 12 owns the equipped panel and optional From. Task 13 owns the
predicted terrain pose. Leave pin generation, placement, support
classification, loot, tracking format and wheel clearance unchanged.

## 1. Capture the frame that was actually measured

Use the resolved `LivePiece` in `MeasureResult.Capture`. Both sides of
a successful measurement come from that operation, including the
refreshed parent. A successful From supplies only the parent. Carry a
small immutable drawing record separately from role identity and XML.

- Store the reference entity ID, the reference grid’s rigid `ToPiece`
  transform from `Pose.Measure.Grids[Pose.Reference]`, the effective
  `PieceMeasure.Box` and the processed block bounds `MeasuredBox`
  (current block bounds for a live group, without collision or tyre
  approximations).
  Preserve the minimum and maximum on each axis relative to the pivot.
  Copy the selected mechanical member IDs in their existing sorted
  order, up to 64 per role. Validate hit and reference membership.
  No block arrays, engine objects or whole definitions cross the wire.
- Reuse the checked math from `PiecePose.Recover`. Given the current
  reference world matrix, recover the piece from
  `inverse(ToPiece) × referenceWorld` in the game's row-vector order.
  Keep double precision for transforms and world coordinates. Share
  the rigid-basis validation and small-offset subtraction. Transform
  all eight local corners. The pivot is local zero, the bottom is
  `Box.Min.Y`, and forward is −Z. A pivot override can put zero outside
  the box. Never recenter the bounds or substitute a world AABB.
- Live builds use the snapshot of the entire selected group, including
  any explicit `as` frame. Tracked structures use their processed,
  authored footprint. Rail Bridge follows static grid 0, even when
  Keen’s spawn grid 8 drives away. Its box still includes all carts at
  their prefab positions. A separately hit wagon uses only its live
  group, its own reference and its owner warning. Either part in a
  pair means `MeasuredOnly`, no slot key for the part and no XML.
- Draw the observed pose for both modes. Label ground as **Ground · XZ
  and yaw** with a short pitch/roll warning for dynamic builds. The box
  follows the current tilt. The pin stores XZ and yaw. A moving or
  articulated build keeps the last measured shape relative to its
  reference. Label it as a snapshot. Re-measure to include edits or
  changes to suspension, joints or loose groups.

## 2. Deliver a private, bounded result

Keep the direct host route through `MeasureServer.Local`. It must work
with no signal link, guest registration or network loopback. Keep the
guest route through the authenticated peer on channel 21341. Preserve
Task 9’s permission, generation, request, loss and once-only copy checks.

- Version the `SYME` measurement format together on client and server.
  Keep one reliable reply up to 4,096 bytes. Use a distinct success
  kind for a complete drawing payload so a normal answer without
  geometry costs no extra bytes. Encode the reference grid’s
  `ToPiece` translation, forward and up as doubles, never its
  `GridWorld`. Carry the original float box endpoints
  losslessly. Derive right from forward and up. Use the role's existing
  reference ID and member count. Each drawing then adds 120 bytes
  plus eight per member, at most 632 bytes. Test a two-role reply
  with 1,264 extra bytes. Base lengths of 2,831, 2,832 and 2,833 bytes
  exercise the boundary. Also test a full 4,096-byte base reply.
- Try both drawings together. If the combined reply is too long,
  send the unchanged valid measurement without drawings and give one
  short private preview-unavailable hint. Keep the textual result and
  normal export path. Discard replaced geometry. Never shorten a key,
  omit a warning or split a result into independently accepted parts.
  Keep the existing correlated failure if the base reply itself cannot
  fit. A drawing failure on the host also leaves a valid pin usable.
- Accept either the complete expected set or the explicit no-geometry
  form. Require strictly sorted, nonzero unique IDs and disjoint
  parent and child sets. Require an exact match to the known From
  member list on a same-generation refresh. Keep that identity even
  when the new drawing does not fit. The existing `Same` and
  `SeparateFrom` checks alone do not compare all members. Bind a first
  set only after local verification. Reject malformed sizes, impossible
  role combinations, nonfinite or inverted bounds, unusable bases,
  stale versions, mismatched tickets and trailing bytes before applying
  the result. A malformed packet cannot change the clipboard. Validate
  renderer ranges separately so an extreme but valid definition can
  still be measured. No geometry on failed, cleared, denial or loss
  messages. No client-supplied geometry in requests.
- In `MeasureClient`, keep `From` and `Last` as the only confirmed
  measurement state. Change only the preview lifetime from 600 to
  1,200 ticks. Request timeout and the access-refusal window each stay
  at 600. Preserve the existing failure rules, including a failed
  replacement retaining the prior generation only when confirmed by
  the server. A clipboard failure clears the failed child. No drawing
  callback can copy, send another command or replay a receipt.

### Keeping a persistent From current

The server stores `LivePiece.Identity()` for a selected parent. It has
no pose. Capture geometry from the full result before discarding it.
Keep the existing re-read and `SameMapping` checks on every child
request. A name change or a new pose does not create a new identity.
On the existing 60-tick server sweep, use `ClusterTable.Find` to check
the saved member IDs and tracked rows against the retained mapping.
Invalidate a lost cluster or changed mapping even if those grids
still exist. Limit this to the selected group. Losing a loose cart
alone does not invalidate an otherwise tracked bridge. No block
reads or world scans in the sweep.

Today `MeasureServer.Lost` suppresses a loss during execution because
the reply normally reports it. A report can cancel a child request
before its reply arrives. A timeout or superseding request can also
discard the reply. Do not rely on that reply to retire the drawing.
Route a genuine loss separately by original From GUID, generation
and owner, even during a request. Queue the loss until the operation
has unwound, deliver the normal result first when possible and flush
the loss even when the child answer is no longer deliverable.
Keep intentional replacement and clear on their acknowledged paths.
Reject stale losses, cancel only the affected child and give one
explanation, preserving the tracking-ended guidance. Exercise both
delivery orders, a cancelled copy, a timeout and a newer From on
host and guest. An old loss must never clear the newer generation.

## 3. Draw on the requesting client

In `Game/ScrapyardSession.cs`, the existing `Draw` returns early
when signals are disabled. Keep the unload guard. Give authoring its
own guarded branch independent of the signal branch and its fault
handler. Start it only with a local player client. Never create UI
resources on a dedicated server. Clear cached data and detach listeners
on unload, even after partial startup. A renderer failure cannot stop
signals, chat, tracking or clipboard delivery.

**Binding and loss.** Check current local player, admin status and
session before showing anything, including while simulation is paused.
Bind only to the exact reference and hit IDs in the confirmed group.
Verify the selected group’s member set on binding, excluding unrelated
sibling groups of a tracked structure. Allow a result to arrive before
its grids. While incomplete, hide that role’s geometry and identify
the missing view briefly. Never draw at a cached world position.

- Resolve entities on the update thread. Reuse the bounded group read
  and event pattern in `Game/Authoring/ParentWatch.cs`. Keep drawing
  bindings separate from the server selection. Drop group references
  on release. Suppress stale visuals immediately on close, replacement,
  split, merge or membership change. Detach handlers on every exit.
- A temporary replication gap cannot clear the server’s From. Retry
  missing bindings at most once per 30 simulation ticks per role.
  Show them again only on exact identity and membership match while
  still current. A missing subset or late mechanical link is retryable.
  `ParentWatch` groups several causes as Membership. Distinguish loss
  of replication from a proven extra member, split or merge. Permanent
  local incompatibility retires the affected drawing until a fresh
  confirmation and clears `Last` and relative labels for an affected
  pair. Keep the server’s selection and existing clipboard intact.
  A server loss for the current From drops its paired preview as
  well. If the parent is temporarily unavailable, suppress the pair’s
  relative feedback.
  Never let a local drawing watch choose a different reference.
- During drawing use only verified bindings, the current reference
  matrices and camera. Check that the bound instances are still live.
  No idle scans, physics casts, voxel reads, content lookup, network
  polls or block walks. No background support updates. Maintain
  deadlines in simulation updates, including while HUD is hidden.
  On missing camera, invalid viewport or HUD off, draw nothing.
  Resume a still-current view without restarting its clock.

**Geometry and labels.** Use the [authoring probe](../../tests/probes/ScrapyardAuthoringProbe/Data/Scripts/ScrapyardAuthoringProbe/Scan.cs)
for immediate `WhiteDot` line billboards and the
[signal HUD](../../mods/ScrapyardCore/Data/Scripts/Scrapyard/Game/Signals/SignalHud.cs)
for screen coordinates, measured text, viewport offset and font
readiness. Task 1 demonstrated a block outline. Whole-piece readability
still needs a player check. The installed assemblies expose
`MyTransparentGeometry.AddLineBillboard`, `IMyCamera.WorldToScreen`,
`MyScreenSpaceText.MeasurePixels` and `DrawPixels`. Recheck new calls
against the installed assemblies and the game compiler.

- Draw twelve footprint edges. Emphasize the bottom perimeter and
  diagonals. When `MeasuredBox` differs, add a subdued second outline
  and identify the override. Keep the box at its true size. Use the
  pivot and orientation for the transform only. No pivot marker,
  rotation axes or direction labels.
- Pair a short on-screen role name with the visible geometry. Use
  consistent role text and symbols as well as colour. Reserve a
  compact, viewport-clamped stack for the details when the projected
  box centres coincide or are off screen. Do not mirror points behind
  the camera.
  Protect the reticle, skip invalid projections and use measured widths,
  contrast and safe truncation. Preserve duplicate suffixes and warnings
  before optional detail. Do not print raw numeric IDs.
- Reuse the typed source, group counts, `FrameNotice`, measurement
  reason and identity-aware names from chat. Distinguish grid hit from
  frame reference. Keep an owner label and **Measure only** visible for
  a part in either role. Explain that parts spawn with their owner
  at their prefab positions. They have no slot of their own.
  Keep exact numbers and longer warnings in chat. No repeated messages
  from Draw. Illustrative text for a wagon wheel hit follows.

```text
From       Rail Bridge 1A · tracked · 1 of 18 grids · 4 groups
           Other groups respawn in their saved positions
Measured   Wagon wheel → Hopper Wagon · prefab group · 5 grids
           Measure only · part of Rail Bridge 1A
```

- Cap the view at two roles, 26 world segments and five text labels
  per role. Count any shadows separately in performance
  evidence. Cache labels and local vertices on confirmation. Refit text
  when the viewport changes. Reuse buffers. Return immediately with no
  active roles. Culling and unavailable rendering resources must never
  change selection, timeout, XML or the next placement.

## 4. Implementation order and verification

1. **Pure geometry and lifetime.** Add deterministic engine fixtures
   for translated and rotated references far from origin, shifted
   pivots, custom footprints, upside-down pieces, live overrides, a
   wheel hit, two same-name wagons and both bridge roles. Compare
   recovered corners with the known server frame. Moving the reference
   must move the drawing, moving an unrelated cart must not. A ground
   preview retains the current tilt. Test expiry at ticks 1,199 and
   1,200 and keep From beyond both. Verify the 600-tick request and
   access deadlines independently.
2. **Delivery and rendering.** Test guest byte limits including the
   geometry-free success path, invalid numbers, wrong owners, reordered
   replies, prior generations, access loss, disconnect, late losses,
   report cancellation, clipboard failure and re-entrant callbacks.
   In particular, demote and re-promote an admin between client
   updates after the server observes the denial. Check the receipt
   removal order in `MeasureServer.Revoke`. The old From and drawings
   must disappear without another command. Any access-loss notice
   may only retire state on the original connection and must carry
   no geometry, measurement values or clipboard action.
   Assert identical pin bytes for host and guest and no extra copies.
   Exercise delayed replication, release and replacement, HUD off,
   camera loss, missing fonts, viewport offset, overlapping labels,
   independent signal and drawing faults, partial startup and unload.
3. **Regression and cost.** Deliberately break reference choice,
   bottom/pivot separation, expiry, stale-reply rejection, access
   gating and the signal-off path in scratch copies. Require focused
   failures. Measure median and peak update/draw cost and allocations
   with no selection, From alone and both roles on a large build.
   Separate pure layout timings from game rendering. Check caps and no
   per-frame work proportional to block count.
4. **Full suite.** Follow the [two-start procedure](2026-12-15-phase-11-handoff.md#evidence-and-player-testing).
   Register any new game cases in both lists. Exercise real grids and
   the private host and guest paths with captured draw calls. Check
   the analyzer, both schemas, suite IDs, hashes, logs and absence of
   dedicated drawing. Keep these results separate from actual player
   observations.
5. **Stock client.** Use disposable worlds and a clean copy of example
   content. Inspect the hangar, the six `SY11 Support Local` targets,
   a custom footprint, moving bridge cart, wheel/chassis and duplicate
   wagons. Check first and third person, cockpit and camera, light and
   hidden HUD, two resolutions, signals off and on, clear, reselect,
   rejoin and a second observer. Confirm an actual paste for fixed
   and ground and an unchanged marker for either part role. Record
   unreadable labels, clipping and any unverified paths explicitly.

## 5. Chat and drawing checkpoint

Before Task 10a, run the [Task 16 steps 1–3](2026-12-14-phase-11-authoring-and-settings.md#task-16--stock-client-acceptance-and-closeout)
through chat. Keep a known wheel pose. Select the hangar, measure,
move and rotate the vehicle, then measure again without reselecting.
Replace the pin only in disposable content, reload, spawn elsewhere
and compare the planned pose with the second measurement. Check the
hangar floor, truck bed, bare terrain, static child, mixed support
and manual retries. Verify bridge/wagon restrictions in both orders.

On the dedicated client verify settings, persistence, invalid edits,
signal registration and changes, reports, join notice, clipboard
preservation, non-admin behaviour and private feedback. Follow the
[Workshop procedure](2026-12-13-phase-10-signals.md#workshop-access)
for any new package. No upload is authorized by this plan. If a
second player is unavailable, record simultaneous observer privacy
and host/guest checks as open. A solo reconnect is separate evidence.

Record the result and obtain an independent review of the milestone.
Keep the remaining phase work in order, starting with the
[wheel investigation](2026-12-14-phase-11-authoring-and-settings.md#task-10a--investigate-wheel-clearance-on-fixed-pins).
Repeat affected checks at closeout with the equipped item.
