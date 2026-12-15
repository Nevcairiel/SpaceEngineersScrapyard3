# Phase 11 Task 8a — Prefer a static grid for measurement

**Approved plan, 2026-12-15.** Following Fable's authoring review,
Hendrik chose measurement without XML for independent prefab groups
and feedback for both selections in the planned HUD. Astra passed
the revision. Hendrik approved it. This subtask falls between
[Task 8](2026-12-15-phase-11-task-8-live-selection.md) and
[Task 9](2026-12-14-phase-11-authoring-and-settings.md#task-9--deliver-the-measurement-to-the-requesting-client).

Start from local `master` at `d039b07`. The [Task 8 baseline](../Scrapyard-Implementation-Notes.md#phase-11-task-8-live-selection)
includes code and tests in `e332392` and documentation in `d039b07`.
It passed 3,583 unit tests and 44 Torch cases, including the support
overlap regressions. Follow the [working agreement](2026-12-15-phase-11-handoff.md#working-agreement).

## Author experience

Select the static part of [Rail Bridge 1A](../../mods/ScrapyardExample/Data/Prefabs/NPC-SY_Rail_Bridge_1A.sbc)
as the parent. Measure a separate object against its authored frame.
Move one of the prefab's carts and repeat. The parent stays selected
and the same object at rest gives the same pin. Selecting a cart
directly measures just that cart and its attached wheels in their
current pose. The author sees the measurement and why the wagon
cannot be exported as a separate slot.

A [pin goes inside a slot](../Content-XML.md#choose-the-pin-for-a-slot).
A wagon already included in the bridge has no independent structure
reference. Adding a wagon slot could spawn a duplicate where the
original returns. Removing the wagon from the prefab can change the
bridge pivot. Making the wagon a separate prefab can also change its
orientation. To export that layout, split the source prefab, define
the separate structures, reload, spawn both and measure again.

| Original prefab indices | Selection in the intact example |
| --- | --- |
| 0 | Static bridge. Recover the authored structure frame from grid 0. |
| 1–7 | First cart with six wheels. Use its live frame. |
| 8–12 | Second cart with four wheels. Use its live frame even though Keen places the prefab by grid 8. |
| 13–17 | Third cart with four wheels. Use its live frame. |

The shipped file has 14 mechanical links. Grid 0 is the only static
grid and has 210 blocks. Grids 8 and 13 tie at 650 blocks each.
The Task 8 builder comparison confirmed index 8. Task 8a must also
verify the four groups in a live tracked spawn.

Use the same rules for parents and children, for local hosts and
authenticated guests.

| From | Measured | Successful result |
| --- | --- | --- |
| Bridge | Separately spawned crate | Exportable pin. Warn that the wagons return on spawn. |
| Outpost | Bridge | Exportable ground pin with the same warning. |
| Bridge | Its wagon | Measurement only. The wagon is part of the bridge prefab. |
| Wagon | Crate or bridge | Measurement only. The wagon cannot own a slot. |
| Wagon | Another independent wagon | Measurement only. Identify both groups. |
| Hangar | Truck spawned from a separate slot | Normal export, even when parked inside the hangar. |

The distinction depends on the tracked origin of each group. A vehicle
parked nearby or attached only by a connector or gear does not become
part of the prefab. Ordinary live and pasted selections keep their
existing single-pin behaviour.

## 1. Keep spawning and measurement independent

- Leave [PieceBuilder](../../mods/ScrapyardCore/Data/Scripts/Scrapyard/Game/Spawning/PieceBuilder.cs),
  `PieceHandle.TrySpawn` and `LivePiece.SpawnReference` unchanged.
  The installed `Sandbox.Game.World.MyPrefabManager` with
  `UseOnlyWorldMatrix` places the first largest builder. It counts
  blocks left in the builder, including unknown blocks. The Rail
  Bridge check must still give original index 8. Preserve grid order,
  processing, authored orientation, box, pivot and every `ToPiece`.
- Add a pure measurement reference choice over the loaded `PieceMeasure`.
  Among grids with `Blocks > 0` and `Static` after processing and
  `ForceStatic`, take the most surviving known blocks (`Blocks`).
  Break ties by first original prefab index. Never rank by current
  damage, hit order or entity ID. If there is no authored static grid,
  retain Task 8's spawn reference and full-piece checks, including
  refusal of disconnected all-dynamic prefabs. Leave ordinary live
  and pasted groups on `OrientationPick.MainGrid`.
- Require the chosen static grid to be present in its group and still
  static before returning an authored frame. Never elect another grid
  when that reference is lost or converted. Use the existing `PiecePose`
  recovery with the static grid's current world matrix and its own
  original `ToPiece`. A rotated or shifted pivot must round-trip.
  The orientation source, spawn reference and measurement reference
  may all differ.

The planner and XML continue to use the authored piece frame. For a
fixed pin, recover both piece poses before computing the child pose
relative to the parent. Ground pins keep the existing map projection.
Only the spawn adapter translates the planned piece pose into Keen's
reference grid pose. No cart displacement enters the exported offset.

## 2. Establish which grids belonged together

At content load, use the same known, surviving blocks and mechanical
top IDs as [GridLinks](../../mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/Prefabs/GridLinks.cs).
Keep an original component index per surviving grid for measurement.
A component here means all grids connected through mechanical links
in either direction. A wheel and its suspension belong together. A
connector or locked gear does not create an edge.

`GridLinks.Parents` deliberately discards second holders and cycles.
Do not infer independent vehicles from its roots alone. Collect all
valid edges before those exclusions and join connected grids, including
multiple holders of one top grid. Use the lowest original index as
a deterministic component ID. Exclude processed-away grids and links.
Preserve existing parent, statics and placement calculations. Mark
ambiguous topology unavailable for the new independent-group rule,
including duplicate nonzero endpoint IDs and unresolved nonzero top
IDs whose removal cannot be established. A holder with no authored
top is ordinary. Verify the actual prefab data before relying on these
distinctions. If separation cannot be proven, retain the strict
full-piece check. A complete group can still use its static reference.

Store only the derived membership with the loaded measure. Do no
builder reads on pick or refresh, introduce no save data and leave
the tracking table and historical saves alone. Existing-save migration
is outside scope.

## 3. Resolve one selection

Keep Task 8's [hit and group checks](2026-12-15-phase-11-task-8-live-selection.md#2-resolve-a-camera-hit-and-its-mechanical-group).
Use the selected live group as the boundary for reads, watches and
overlap. Never collect every grid in a tracked record into one live
group just because the piece index matches.

1. For a tracked hit require the current completed cluster, piece,
   structure key and loaded definition. Validate unique entity IDs,
   original indices and grid sizes. Check the piece's tracking rows
   for duplicate indices, contradictory keys and unassignable
   fragments (`Grid == -1`). Refuse ambiguous records. Keep the existing
   refusal of mixed tracked and untracked groups. A fresh wholly
   untracked pick follows the current live path.
2. With proven membership and a static reference, require an exact
   one-to-one match between the hit's original component and the
   current mechanical group. Reject missing attached grids, detached
   wheels, foreign members and newly joined components. Validate all
   expected indices from the loaded measure, even if a tracking row
   disappeared. A separate component may have moved or been removed
   from tracking without affecting the selected component. Do not
   silently turn damage into an independently selectable piece.
3. When the hit group contains the chosen reference, return the whole
   structure's authored frame and key. Hits on a moving subgrid of
   that group give the same answer. Show the selected group count
   separately from the full prefab count. The authored box describes
   the original layout. It does not update to enclose a departing cart.
   Retain the existing same-key confirmation and conflicting `as` refusal.
   When the definition has other groups, flag that they spawn at
   their original positions even after being moved or removed in the
   current world. Use the definition's count. Do not query siblings
   or imply that particular groups have moved.
4. For a different, proven complete component, reuse the live geometry
   path and label it as an independent part of the tracked structure.
   Keep the owning key, cluster, piece and original indices for
   validation separately from any export key. The component has no
   standalone structure key. Do not export the enclosing prefab as
   a cart or apply its static requirement, box or overrides to it.
   A second independent static group follows this same rule and
   requires ground when measured as a child. Reject `as` on a part.
   A name cannot split a prefab or make a separate slot for it.
   Give the split, reload, spawn and remeasure instructions above.
   Keep the motion warning. Replace the generic live helper warning
   with a note that the group has already been processed and its
   orientation and bounds may differ from the source file.
5. Apply static-child rules to the result. The bridge always needs
   ground and skips support. A dynamic cart uses only its own group
   for support exclusion. On the deck it can give a fixed measurement
   relative to the selected parent. Keep explicit modes, gravity,
   support uncertainty and map checks unchanged. A manual mode never
   grants permission to export.

## 4. Selection lifetime

Keep one selection per authorized owner. Watch only the picked
component, including when a moving member was hit. Retain the source,
owning identity, original component, selected members, index mapping
and reference in `Identity` and compare them during `SameMapping`.
Revalidate on every measurement. A tracked component must never
silently become an untracked live parent, another component or the
whole structure when tracking ends. Preserve Task 8's generation,
cleanup and failure rules.

A cart and its bridge may be measured against one another despite
their shared piece index. Reject overlapping member IDs, including
picking another wheel of the same cart. Closing a separate cart must
leave the bridge selection usable while its tracking remains valid.
A split, merge or loss of the selected reference requires reselection.
Keep the existing work limits and avoid extra world reads for sibling
components.

When tracking ends, invalidate a retained tracked choice on the next
validation and explain that selecting again may give a different live
frame. Preserve that reason if the original entity still exists. Do
not guess an origin for a fresh untracked pick. If the selected grid
or group itself was lost, report the actual loss instead.

Keep the cause when a watch stops. Invalidation must identify the
owner and the generation that ended, even when `Sweep` observes the
change first. A failed child pick or replacement by the same authorized
owner must identify the still-valid From generation. Never reveal
another session's selection or clear a newer generation.

## 5. Separate measurement from export

Extend [LivePiece](../../mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/Authoring/LivePiece.cs)
with a distinct frame source for an independent prefab group. Supply
the owning structure and group identity separately from the optional
export key. Two identical wagons must be distinguishable. Carry a
bounded display name and stable identifier for both the actual hit
grid and the grid supplying the frame. Include the group and prefab
counts where known, frame source, static requirement and typed
warnings. Keep the existing sanitized text limits.

[SelectionService](../../mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/Authoring/SelectionService.cs)
must distinguish parent selection, exportable measurement, measurement
only, and failure. Determine export eligibility on the world host from
**both** resolved sources. An absent key alone cannot decide it because
an ordinary hand-built group can still supply a single pin.

- Share the geometry behind `MeasuredPin.Fixed` and `GroundMap.Measure`.
  Recover and validate the poses once. For fixed mode return the
  relative offset and axes. For ground mode return the horizontal
  offset, yaw and current-pivot qualification. Include units, placement
  reason and motion warnings. Preserve Task 7 precision checks for XML.
- If either side is an independent prefab group, return the numeric
  measurement with both selections and the affected role or roles.
  Stop before `PinXml`. Return no `MeasuredPin`, XML, slot or clipboard
  payload. This is a successful inspection. Keep the parent selected.
  Refuse batch additions with a part on either side. An unsuccessful
  measurement still returns no numerical result or pin.
- For an exportable pair, retain the existing formatter and validation.
  A multi-group structure measured through its static reference stays
  exportable. Its respawn warning does not prevent export.

### Feedback for both selections

Task 8a supplies data only. Task 9 delivers the result privately.
[Task 10](2026-12-14-phase-11-authoring-and-settings.md#task-10--draw-selections-and-preview-structures)
shows both roles with the world preview. [Task 12](2026-12-14-phase-11-authoring-and-settings.md#task-12--equip-the-sy-authoring-tool)
uses the same facts in the persistent equipped panel. No consumer
should parse chat text or infer export eligibility from a name.

- **From** identifies the retained parent. **Measured** identifies the
  last confirmed target for this selection. Show the grid hit and,
  when different, the frame grid. Distinguish the two by labels as
  well as colour. Use readable names with a short disambiguator for
  identical carts. An aimed grid never replaces a confirmed result.
- Show the mode, values and why the mode was selected. Keep
  `Measure only` and the affected role visible even with long names.
  Explain which prefab includes the group, that its parts respawn
  at authored positions and how to obtain an exportable measurement.
  Prefer the HUD for routine feedback. Keep detailed guidance available
  through private command responses. Never echo every HUD update.
- Bind feedback to the request and parent generation. Clear the
  measured row, numbers and copy state on the next attempt, failed
  measurement, expiry or parent change. A failed replacement retains
  the valid From row. Invalidation clears both rows and gives the
  reason. A stale response must never repaint or copy an old result.
  Drawing can follow a moving frame. The numbers describe the instant
  of measurement. Do not resample or copy on HUD updates.

## 6. Acceptance

**Pure tests**

- Cover a small static base with a larger moving grid, two static
  candidates, ties, unknown and removed blocks, `ForceStatic`, reversed
  enumeration, a nonidentity `ToPiece` and an all-dynamic control.
  Verify known-block ranking for statics and builder ranking for the
  spawn reference independently. Pick a moving member of a tracked
  group before and after it turns. Require the same static base
  reference, authored key and recovered pose on both picks.
- Exercise multiple holders, cycles, removed links, missing and
  duplicate endpoint IDs, loose carts, attached wheels and a moving
  subgrid. Damage, stale rows and mixed membership must fail without
  XML. Check that removing an entire independent cart leaves the
  bridge measurable. Preserve Task 8's missing-grid regression.
- Check both roles, retained selection, two owners, lost tracking,
  converted static reference, cart-to-bridge support and self-picks.
  Include a static building with one larger loose vehicle. Verify
  the vehicle can move without changing the building frame. Check
  the same model spawned as a separate slot remains exportable.
- Exercise every row of the author table, including an independent
  group on each side, both explicit modes where valid, wheel versus
  chassis hits and a refused `as`. Check typed source, owning key,
  distinct grid identities, processing and respawn warnings, values,
  absent part export key and no XML. Verify a successful pin followed
  by measurement only cannot reuse the old pin. Verify no parent
  replacement on a refused child. End tracking and test reselection.
  Assert that a watch invalidated during `Sweep` reports the old
  generation and cause once. Replay a late invalidation after selecting
  again. Check that failed picks and replacements keep the new valid
  From generation.
- Round-trip fixed and ground pins
  with the Task 7 loader and planner tests. Include a rotated bridge
  with a shifted pivot and a known fixed target. Recover the bridge
  pose from grid 0, reload the pin and plan it at a different site.
  Verify the target's world pose from the authored offset, and the
  spawn matrix from grid 8's original `ToPiece`. Moving the live cart
  must change neither prediction. Also move cart 8 and use the bridge
  as a ground child of a separate parent. Reload and plan the ground
  pin, checking the horizontal offset and heading against the authored
  pivot and letting the terrain set the height and tilt.

**Torch**

Use a test-owned tracked spawn of the real Rail Bridge through the
normal builder and tracker. Compare the processed prefab links with
the table above. Record each group's fate after settling. The loose
locomotive may fall or split. Its survival is not required. Require
an intact bridge, cart 8 and a second counting cart. Use another
isolated spawn if needed within the case limits. Require the game spawn
reference at 8 and measurement reference at 0. Verify the recovered
frame against the planned pose independently. Select the bridge,
measure an independent settled target, move the cart containing grid
8, then measure again without reselecting. Compare the parent
generation, pivot, axes and exported pin. Before removing the cart,
select it through its chassis and a wheel using a second owner.
Measure it against its bridge in both roles. Verify the same group,
different hit grids, correct frame, numeric results and no pin.
Remove the cart as a group, wait for tracking to settle and repeat
the bridge measurement. Keep another unclaimed, ownable cart tracked
and assert that the cluster still counts. Otherwise losing the last
counting cart could end the cluster and invalidate the test.

On a remaining cart verify that losing an attached member causes
refusal. Exercise a static child through a moving member on the
existing untracked station fixture. Keep tests bounded, close
only test-owned grids and leave shipped content untouched.

**Delivery**

- In scratch copies show that using the spawn grid for measurement,
  accepting a damaged subset and allowing XML with a part on either
  side each fail a targeted test. Check that removing the respawn
  or processing warning also fails its assertion.
- Run the analyzer build, both schema checks, all unit tests and both
  Torch starts using the [existing evidence procedure](2026-12-15-phase-11-handoff.md#evidence-and-player-testing).
  Keep the recorded placement plans and builder comparisons green.
- Update the design, notes, roadmap and handoff. Get fresh independent
  plan and result reviews and approval at each commit boundary.
  Keep Task 8 support detection, Task 9 camera and clipboard,
  drawing, batch export and tool assets outside this change.
