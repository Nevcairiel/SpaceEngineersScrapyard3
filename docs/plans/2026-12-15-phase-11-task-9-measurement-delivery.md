# Phase 11 Task 9 — Deliver measurements to the requesting admin

**Approved plan, 2026-12-15.** Astra passed the revised plan after
checking parent identity, lost replies and the bridge export test.
Hendrik approved the plan. Start at `e215520` on local `master`.
[Task 8a](../Scrapyard-Implementation-Notes.md#phase-11-task-8a-static-measurement-references)
passed 3,613 unit tests and 44 Torch cases. It supplies the selection
and placement decisions. This task connects [the authoring commands](2026-12-14-phase-11-authoring-and-settings.md#task-9--deliver-the-measurement-to-the-requesting-client)
to the actual camera, private feedback and clipboard. Follow the
[working agreement](2026-12-15-phase-11-handoff.md#working-agreement).

**Player-test amendment, 2026-12-15.** Hendrik approved a definite
grid hit for measurement when the game cannot prove the exact block.
Keep the first-obstruction and competing-grid checks. Treat cell
and block as optional evidence of the original pick. Never substitute
a guessed cell. Future block-specific tools still require a confirmed
block. This supersedes Task 8's refusal for ambiguity within one grid.

## Author workflow

Build a shed and park a vehicle inside it in creative mode. They can
both be hand-built, pasted or spawned separately. They need separate
mechanical groups. A single pin requires no registered structure on
either side. Save the vehicle in the pose being measured for this
baseline. [Task 10a](2026-12-14-phase-11-authoring-and-settings.md#task-10a--investigate-wheel-clearance-on-fixed-pins)
investigates wheel roll and suspension separately.

| Type while aiming | Expected result |
| --- | --- |
| `/sy measure from` at the shed | Confirm the parent and its reference. Keep it until replaced, cleared or invalidated. |
| `/sy measure` at the vehicle | Re-read the shed, resolve the vehicle and explain the mode. Copy one complete `<Pinned>` for an exportable pair. |
| `/sy measure fixed` | Measure exact relative pose for a dynamic child. Useful after an uncertain floor reading. |
| `/sy measure ground` | Measure the horizontal offset and heading on a shared ground map. Terrain determines height and tilt again. |
| `/sy measure clear` | Clear the selection even without a camera. Leave the clipboard alone. |

Move the vehicle and measure again without reselecting the shed.
Paste the chosen result [inside the vehicle slot](../Content-XML.md#choose-the-pin-for-a-slot).
A slot will need its own content reference. A vehicle already included
in the shed prefab has no separate slot. For a tracked independent
group on either side give values and explain how to split and remeasure
it. A truck spawned through a separate slot remains exportable.

## 1. Parse once and capture the active view

- Extend `CommandCatalogue`, `CommandDefinition`, `AdminCommands`, examples,
  generated help and command tests together. Use three forms under
  `measure` — `from [as <structure>]`, `[ground | fixed] [as <structure>]`
  and `clear`. Omission means automatic. Preserve quoted and qualified
  IDs. Resolve the optional ID only on the world host using Task 8a.
  An override uses a definition's frame settings on the live build.
  It cannot relabel a tracked piece or make a part exportable.
- Reject conflicting, repeated, incomplete or trailing options, empty
  IDs and future batch verbs. Teach help that only the second form can
  copy, conditional on both roles. Keep Task 6's report routing distinct
  from that metadata. Keep all `/sy` input private, including parse errors.
- Dispatch measurement through `CommandChat` and `CommandClient` before
  report and ordinary text dispatch. Identify malformed measurement
  attempts through the same tokenizer, including an unclosed ID quote.
  Cancel stale measurement output even for those attempts. Follow the
  current admin refusal policy for syntax feedback. For a valid measure
  on the legacy text channel, give an unavailable-client remedy.
  Never infer a ray from a typed command or fall through to a spawn.
- For From and child picks, capture one immutable `SelectionRay` at
  submission from the active session camera's position and world
  forward as in `Game/Signals/SignalHud.cs`. No dependency on visible
  signals, character position or a second camera read at execution.
  Reject a missing or invalid view privately. Clear has no ray.
- Reuse `SelectionRay.End` and the existing server-side world and
  obstruction checks. Reach is 150 m from the camera, including in
  spectator. Validate the finite near-unit ray before any physics.
  A remote admin supplies a view the server cannot independently
  verify. The server chooses all hits, grids, frames and placement.
  Only the verified caller's character can be skipped. Never exempt
  the cockpit grid or advance the origin through an obstruction.

## 2. Run one selection operation on the world host

Keep request validation, scheduling, reply data and presentation
testable in `Engine`. Keep camera, player lookup, transport, chat,
clipboard and lifecycle in `Game`. Run state changes and world reads
on the simulation thread. Verify callback context against the installed
game before wiring it. If dispatch must be deferred, bound the handoff
and revalidate on the simulation thread.

**Local host, offline or online.** Use the local human on a non-dedicated
server. Call `ScrapyardSession.LocalAuthor()` and invoke
`Selection.From`, `Measure` or `Clear` directly. No packet construction,
serialization, loopback, peer key, registration or report listener is
needed. No guest fallback if local access fails. Install pending state
before the call. A completed synchronous answer wins even if a later
callback throws. Verify host operation while registration is unavailable.

**Remote guest.** Reuse the reliable secure handler on
`ReportWire.Channel` (21341) with a separate versioned measurement
prefix and packet kinds. Leave Task 6's `SYRP` v1 bytes unchanged.
Route by family before either decoder or denial path. Ignore foreign
traffic. On a server reject server-direction packets, sender zero
and the host's own ID for this family. On a guest require server
direction and the matching private request credentials. No broadcast.
A dedicated server never creates a local client.

- Require a current confirmed `ReportPeer` even when signals are off.
  Check admin access before decoding the body. Share
  `CommandServer.FirstRefusal` once per sender per server session across
  all commands. With no peer stay silent and preserve the refusal.
  Send only a fixed measurement denial for the known peer key. Show
  once for a pending request on that connection while locally denied.
  It can never satisfy a ticket or authorize a copy. Suppress further
  non-admin timeout chatter. Recheck access after promotion.
- Resolve `GuestAuthor(sender, key)` from transport metadata. Bind queued
  work to that exact player and peer. Recheck identity, permission,
  deadline and request currency at execution and before delivery.
  Neither the packet nor the connection key alone identifies the caller.
- Proposed limits are one waiting request per peer, eight in total,
  one guest world operation per simulation update, one guest pick per
  peer per 15 updates. Supersede queued work on a newer valid ticket
  even if busy. Return a bounded busy reply, rate-limit repeated busy
  replies and let Clear cancel queued picks without the pick cooldown.
  Keep host access direct and separate. Count invalid or failed picks
  against the same budget once admitted. No automatic retries.
- Keep Task 8's work ceilings. Time real parent refresh, child capture
  and support queries with a large grid and concurrent guest traffic.
  Record peak tick time, queue wait and allocation evidence. Adjust
  limits if necessary before accepting the guest path. No idle raycasts.

## 3. Correlate requests and retain the correct parent

Give every attempt a fresh nonempty request GUID, increasing positive
number and operation, scoped to a local session and player or the
guest's confirmed connection GUID. Keep local and remote completions
separate. Use the existing Task 6 ticket conventions with independent
measurement sequence counters. Reject replay before world work.
Keep one pending measurement per client, expiring 600 simulation ticks
from submission. Never extend a deadline. Use a short server queue
deadline of 60 ticks. On client expiry consume the pending request and
give the still-authorized requester one private timeout hint. For a
lost From or Clear discard the uncertain parent and ask for From again.
For a lost child reply allow a retry with a still-confirmed parent.
Stay silent on supersession or lost access. Ignore all later replies.

- From installs the returned positive generation. Store its request
  GUID with that generation and owner for targeted invalidation.
  Child requests carry the confirmed generation. Check it against
  the retained selection before refreshing or picking, then match it
  again on success. Never measure against an unacknowledged replacement.
  Give a private From hint when no confirmed parent exists.
- Bind the From receipt to its stable identity. On the host keep the
  full `LivePiece.SameMapping` check including member IDs and prefab
  indices. On both clients compare the returned parent to the confirmed
  From before displaying values or exporting. Require identical source,
  owner and optional slot keys, cluster, piece, component, selected
  count, hit grid, any confirmed cell and block, and reference grid. Use exact identities,
  never shortened display labels. Motion and display names may change.
  A matching ticket and generation cannot override a mismatch. Discard
  the result without repainting or copying and require reselection.
- A failed pick or replacement preserves From only when the server
  confirms the same living generation. Local failures before dispatch
  leave it intact. Clear is idempotent and can cancel pending work
  without an acknowledged parent. If From or Clear may have executed
  but its reply was lost, discard uncertain local state and ask for
  From again. A new From or Clear can recover from this state.
- Clear Measured, its numbers and copy state on every new measurement
  command, failure, expiry or parent change. Superseding a pending From
  must leave no usable old parent until confirmed. A late reply cannot
  repaint, clear or copy over a newer selection.
- Subscribe to `SelectionService.Invalidated`. Route a loss only to
  the original owner on the original path, matching the From GUID
  and generation. Remember a loss arriving before its pending From
  reply. Ignore stale losses. Retire the matching child request.
  Preserve tracking-ended guidance. Coalesce replacement, explicit
  clear and operation failures with their replies so the user gets
  one explanation. A loss event can only retire state.
- Handle access loss, connection or player replacement, disconnect,
  partial startup, signal switches, world reload and unload. Actual
  access loss erases selection. A visibility switch alone leaves the
  confirmed peer intact. Stop callbacks and release queues, pending
  state, subscriptions and watches even on exceptions. Contain errors
  per operation so one client or subscriber cannot strand another.

## 4. Deliver a typed result and format only eligible pins

Use the same bounded result model and validation on both paths.
Keep the local path in memory. Guest requests and replies each fit
one reliable packet of at most 4,096 bytes including the header.
Use strict UTF-8, explicit little-endian lengths, exact packet sizes,
known tags and enums, and finite doubles. Check lengths before slicing
or allocation. Reject trailing data, invalid text, NUL, missing or
inconsistent fields. Use a 1,024-byte limit for the optional input ID.
Never truncate a lookup value. Bound display labels separately, keep
stable identifiers for duplicate names and omit redundant text.
Fit the worst case in tests or return a small correlated failure.

- Echo the full ticket and requested operation including mode on each
  decoded reply. Picks carry only the ray, optional structure ID and
  applicable generation. Clear carries none of those fields. No
  client-provided player, target, distance, XML or export decision.
- Distinguish Failed, Cleared, Selected, MeasuredOnly and Exportable.
  Validate allowed combinations against the pending operation. Failed
  has a safe reason and any surviving generation. Cleared carries no
  selection. Selected has From only. Both measurement outcomes have
  both roles, confirmed generation, mode, reason and numeric values.
  Failures and uncertainty carry no placement. Reject unknown or
  contradictory outcomes rather than downgrading them.
- Project `LivePiece` to compact role data. Carry hit and reference grid
  IDs and labels, optional hit cell and block, source, owner and component
  identity, optional slot identity, selected and prefab counts where
  known, static requirement, motion, typed notice and relevant warning.
  Preserve the distinction between owner and key. Use these same
  facts for later HUD rows. No live object references or block arrays
  cross the boundary. Task 10 adds the drawing geometry.
- Check fixed XYZ metres and finite orthonormal forward/up, or ground
  XZ metres and clockwise yaw in [0, 2π) radians. Retain the current
  pivot qualification for ground. Reject incompatible requested modes,
  fixed static children, invalid magnitudes and mixed fields.
  Require MeasuredOnly exactly when either role is a prefab group.
  A live group without a key is still eligible. Keep Task 8a's host
  precision checks. Never send XML, report parts or clipboard text.
- On the requesting client reconstruct validated `Measurement` values
  and use Task 7's `Export` and `PinXml` for Exportable only. Compare
  output byte for byte with the host's tested pin in fixtures. Never
  run a part through the formatter, including on retry.

## 5. Private feedback and clipboard ownership

Give compact private `SY` feedback until Task 10 draws the selections.
Show From and Measured with the grid hit and the reference when it
differs. Disambiguate identical wagons. Show source and counts,
fixed XYZ, forward and up or ground XZ and yaw in degrees, with units
and the reason. Keep the essential outcome first. Fit details using
`CommandWire`'s 1,983-byte UTF-8 body limit. Sanitize all display text.
Keep the typed facts independent of chat for Tasks 10 and 12.

Show motion, helper processing, other groups respawning at their
original positions and terrain resetting height and tilt when relevant.
For a part, lead with “Measure only”, name the affected role and owner,
explain that it already spawns with the structure and give the split,
reload, spawn and remeasure remedy. For uncertainty give valid explicit
options and keep From. Avoid suggesting ground when gravity is absent.
No clipboard notification for a selection, inspection or failure.

Use one outstanding permission to copy across reports and measurements.
A new measurement attempt revokes any older measurement copy, even
on a miss. A child request supersedes a pending report before camera
capture. A report request revokes a pending child copy before sending.
Do not disturb a pending From or Clear for a report or cancel an
unrelated report merely by selecting a parent. Keep join notices,
normal chat and unrelated controls independent. A superseded response
cannot consume the newer permission.

Consume the matching permission once before calling the local
clipboard. Recheck the local player, role, session and selection.
On normal return use Task 6's five-second “Sent to clipboard. Paste
to verify.” notification once. On exception give a private retry
hint. Repeating the command takes a fresh measurement. Never retry
automatically or claim the platform preserved the previous contents
after an exception. Never log clipboard contents.

## 6. Verification and handoff

1. **Pure checks.** Cover syntax, examples, help limits, both delivery
   paths, host reentrancy, independent admins, timeouts, lost replies,
   out-of-order invalidation and reselect, late work after reconnect,
   denial and promotion. Lose From and Clear replies separately and
   verify one timeout hint, reselection and silence on late delivery.
   Keep the ticket and generation correct while changing only the
   returned parent's source, owner or reference. Include a wagon
   relabelled as live with an exportable outcome. Require no update
   or copy. Include wrong-family and wrong-direction
   replies with otherwise identical tickets. Exercise malformed lengths,
   UTF-8, non-finite numbers, replay, busy limits, queue fairness,
   permission changes and a throwing clipboard. Mutate the sender,
   generation, copy eligibility and request checks individually in
   scratch and require each targeted test to fail.
2. **Automated game checks.** Use captured rays and supplied clipboard
   sinks through the new dispatch path. Verify real tracked and manual
   groups, matching loader/planner round trips, bridge and wagon in
   both roles, detached section, empty selection, stale export after
   inspection and registration failure on a host. Check the original
   report and notice paths too. Run the build, schema checks, unit and
   full two-start Torch suite and retain manifests, results and logs
   under the [testing agreement](2026-12-15-phase-11-handoff.md#evidence-and-player-testing).
3. **Stock client.** In disposable creative worlds repeat the hangar
   workflow offline and as host of an online world. Include a second
   admin guest with a different parent, then disconnect that guest.
   Verify the host retains From and produces no measurement packets.
   Test a stock dedicated client with signals off and after a switch.
   Use actual local and remote player lookups. Verify non-admin refusal,
   promotion and private delivery. Follow the existing loopback admin,
   password, cleanup and per-package Workshop approval procedure.
4. **Camera evidence.** Require positive hits on distinct known targets
   within range from a cockpit and a camera block. Record server grid
   ID and block cell against the known fixture. Include spectator,
   third person through the caller's own character, another character,
   an inside-grid ray and an obstructed target. Record the first hit
   and compare host and guest behaviour. Never count a miss as a pass.
5. **Paste evidence.** Paste fixed and ground results into an editor.
   Seed the clipboard before From, Clear, a failed pick, mixed support
   and each bridge/wagon role. Confirm the marker survives each one
   and a late older export. Try a hand-built pair without definitions,
   then select the original bridge and measure a separately spawned
   truck. Require a pin replacing the marker and a warning that other
   groups respawn at their authored positions. Compare values, both
   roles and warnings. Verify a report still copies after a measurement and the
   reverse. Distinguish actual pastes and player observations from
   injected tests. Record missing observations as open.

Update the design, notes, phase plan, roadmap and handoff with results.
Obtain independent review and approval before implementation and again
before committing results. Leave batch commands, world drawings, the
equipped panel, physics changes and content edits for their own tasks.
