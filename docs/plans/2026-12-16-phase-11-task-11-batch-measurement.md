# Phase 11 Task 11 — Batch measurement

**Retired after the prototype.** Hendrik dropped batch mode and kept
the single-measurement fixes. The [current Task 11 scope](2026-12-14-phase-11-authoring-and-settings.md#task-11--single-measurements-with-helper-blocks)
supersedes the original plan below. Its batch commands, draft and
handheld controls are no longer part of Phase 11.

**Original plan approved 2026-12-16 · archived for context.** Baseline `fd117a4`.
[Phase scope](2026-12-14-phase-11-authoring-and-settings.md#task-11--single-measurements-with-helper-blocks) ·
[Working agreement](2026-12-15-phase-11-handoff.md#working-agreement) ·
[Handheld tool](2026-12-14-phase-11-authoring-and-settings.md#task-12--equip-the-sy-authoring-tool)

## 1. Author workflow

An author can lay out an entire scene in creative, without spawning
anything through Scrapyard or typing a structure ID for each build.

1. Aim at the building and run `/sy measure from` once. A manual From
   needs no content ID. Use `from as <structure>` once if it needs
   authored overrides or helper removal. A matching name can prompt
   this suggestion. For the hangar with its shifted pivot use
   `/sy measure from as "ScrapyardExample/(NPC-SY) Hangar #01"`.
2. Aim at each separate build and run `/sy measure add`. Read the
   slot number, chosen reference or placeholder, and mode immediately.
   Use `add fixed` or `add ground` to choose the mode explicitly.
   `add [ground|fixed] as <structure>` remains an optional correction.
3. For a mistake use `/sy measure undo` and add the last build again.
   Run `/sy measure export` to copy all slots in order. Export again
   to recover the same text. Only export writes the batch to the clipboard.
4. Paste inside the parent structure. Search for `Ref="TODO:` and replace
   each marked `Ref` value with the intended structure ID. Review name
   matches too. Run `/sy measure clear` when finished.

For example, after a matched truck and a manually named trailer,
chat might read `Added 1 | Example/Truck | matched | fixed`, then
`Added 2 | Farm Trailer | needs ID | ground`. Export reports
`2 slots. Edit 1 reference. Remeasure if the definition changes placement.`
The usual reminder says
`Sent to clipboard. Paste to verify.` Illustrative XML
with abbreviated numbers and an example mod ID follows.

```xml
<Slot Ref="Example/Truck">
  <Pinned>
    <Offset x="2" y="1" z="-3" />
    <Forward x="0" y="0" z="-1" />
    <Up x="0" y="1" z="0" />
  </Pinned>
</Slot>
<!-- Measured without overrides. If Yaw, Up, Forward, Pivot, Footprint, static rules or helper removal change placement, remeasure with "as". -->
<Slot Ref="TODO: Farm Trailer, slot 2">
  <Pinned OnGround="true" Yaw="15">
    <Offset x="6" z="2" />
  </Pinned>
</Slot>
```

The comma is deliberate. [ValueParser](../../mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/Content/ValueParser.cs)
allows a colon in a real ID. The comma makes the whole placeholder
invalid as a structure or pool reference, even in a different mod.
Its number distinguishes repeated display names. The XML is well formed.
The current XSD accepts both versions of this example. The runtime
reference check rejects the placeholder and drops that slot while
keeping valid siblings. Edit every placeholder before loading.
This needs no new XML syntax, reserved ID prefix or loader exception.

Changing `Ref` in an editor leaves the numbers untouched. To correct
slot 3 of 20, export and paste first. With the original From and layout
still in place, aim at that child and use `/sy measure as <structure>`
(or specify `fixed` or `ground` before `as`). Replace that slot's `Ref`
and `<Pinned>` in the editor and remove its reminder. Quote IDs with
spaces, for example `/sy measure as "ScrapyardExample/(NPC-SY) Fence #01"`.
The single command leaves the batch unchanged. If From itself needs correcting, remeasure
the whole layout. Check saved geometry,
helper removal, suspension pose and [wheel limits](../Content-XML.md#measure-a-wheeled-vehicle).
A name match alone cannot establish that the saved prefab fits.

## 2. Resolve a child before calculating its pin

Limit automatic matching to `add`, the operation that needs a child
reference. Keep From explicit even on a known supporting grid. Keep the
same From frame for a batch and a single measurement. Preserve single
command syntax, unkeyed geometry, preview timing and single-pin copy.
Keyed live `as` measurements in either role now account for helper
removal, so a single command can also repair a batch entry.

Use the authenticated world snapshot on the server or local host.
Extend [LivePiece](../../mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/Authoring/LivePiece.cs)
at the existing tracking and live-frame decision, before computing
live geometry, support, static restrictions or the pin.

| Selection | Reference and measurement |
| --- | --- |
| Tracked whole piece | Use its tracked key and authored frame. Only the same `as` key can confirm it. Never match a nickname here. |
| Independent group within a tracked prefab on either side | Refuse batch use. Name the owner, explain that the group spawns with it and how to split and remeasure. Never use the owner's key as a substitute. Keep single values-only behaviour. |
| Untracked with explicit `as` | Use today's structure lookup and the virtual removal rules below. An invalid or ambiguous explicit request fails. |
| Untracked child on `add` with one exact match | Use the same geometry as explicit `as`. Report which key the name selected and flag any remaining discrepancy. |
| Untracked with no match or several | Measure the live build without overrides. Store a placeholder and distinguish missing from ambiguous in feedback. |

- A tracking error, mixed membership, unusable matched frame or failed
  measurement stays an error. Never retry as an unidentified build.
- For manual groups take the **raw main grid display name** chosen by
  `OrientationPick.MainGrid`, independent of which wheel or subgrid was
  hit. Compare before UI sanitising or clipping. Empty names never match.
  Use exact case-sensitive ordinal equality. No trimming, fuzzy matching,
  file paths, suffix stripping or guessed mod preference.
- Look up registered structures by qualified `ModId/Id`, bare ID or
  declared prefab name. Take the union and count distinct qualified keys.
  ID and prefab matching the same structure count once. A competing ID,
  another mod or several structures sharing a prefab make it ambiguous.
  Ignore pools, raw game prefabs with no structure and rejected definitions.
  A unique candidate must have a usable measure and writable reference.
- Keep a typed reason (tracked, explicit, matched, missing, ambiguous)
  alongside the existing frame source, key, name, mode, notices and
  warnings. Record the full qualified key even for same-mod matches.
  Matching never turns a live build into a tracked piece. If the automatic
  choice is wrong, undo and supply the correct `as` or rename the main
  grid and add it again. Renaming after capture cannot retarget a slot.

### Measuring an original build with helpers still attached

Use the structure's effective processing rules for a **measurement
only** on a live `from as`, single `as`, explicit add or automatic
child match. Leave the author's grids intact. Keep tracked measurements
on their stored prefab frame. A manual selection with no definition
still uses all live blocks.

1. Select the main grid and orientation on the complete group. Use
   the original controllers and any authored direction or yaw override.
   A remote control can supply orientation even if it will be removed.
2. Share the effective `RemoveBlocks` selectors from
   [content validation](../../mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/Content/ContentValidator.Measure.cs)
   and `BlockRemoval.For`. Match the current snapshot by type, subtype
   and custom name, never by saved block index. Extend `GridSnapshot`
   to capture the same stored terminal name as `GameData`, including
   null versus a generated display name. Verify the game adapter.
   Inventory clearing has no effect on geometry.
3. Give [PieceMeasurer](../../mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/Prefabs/PieceMeasurer.cs)
   the resulting exclusion sets for live bounds and pivot. Reuse its
   wheel rule, footprint and pivot order. Derive the preview, relative
   transform and current ground lift from that same result. Preserve
   the existing live static checks and structure restrictions.
4. Keep every live member for identity, watches and duplicate checks.
   Keep the physical support survey on the original live geometry,
   including its pre-removal gravity sample and all possible contacts.
   Warn when a helper holding up the build will disappear. If the
   evidence cannot identify the supporting block, report that support
   was checked on the original build whenever blocks were excluded.
   Never simulate deletion in the world or predict how it will settle.
5. Report unusable input, an empty result or loss of the reference grid
   explicitly. Never silently measure a different grid or fall back to
   all blocks. For a surviving reference with an emptied subgrid,
   exclude that subgrid's bounds while preserving its live identity.

### Check the result against the saved definition

For matched and explicit live selections, compare the corrected local
frame with the processed prefab. Use corresponding main grids, including
grid size, surviving block count, local `ToPiece` translation, Forward
and Up, and signed ground lift where applicable. Retain the file's
original main index when reading it if needed. Avoid pairing by list
order. Use the tolerances in §3. Matching counts alone cannot prove
identity. If the grid correspondence or coordinate origin is unclear,
say the saved frame could not be verified.

- Carry the match source, exclusion count, comparison status, measured
  displacement and turn when comparable, and any separate prefab groups
  as typed data for chat, previews and Task 12. Show an unresolved
  difference on the HUD and give its magnitude in chat. For example,
  `Saved pivot differs by 1.25 m`. This is a frame difference. Ground
  placement may cancel a vertical shift. Keep the calculated live pin,
  flag the affected slots again on export and recommend checking a
  tracked copy. Never snap to a saved pose on name evidence alone.
- For a definition with separate mechanical groups warn that they
  respawn at their saved positions. Adding the same wagons separately
  would duplicate them. This applies to a matched or explicit live
  structure as well as a tracked one. For this advice count surviving
  `GridLinks.Components` after processing for dynamic definitions too.
  Report unresolved links as unknown. Leave static-only tracked
  group selection and its validation unchanged.
- On a plain untracked From, check a unique name match for advice
  only. Compare the selected raw frame with the candidate's corrected
  and saved frames. If different or unverifiable, warn on selection
  and suggest `/sy measure from as <qualified key>` before the first
  add. If no unique match exists, identify From as live without
  overrides. Never apply a guessed definition to From, change it
  during refresh or fail a valid raw selection over an advisory check.

## 3. One private batch per author

Keep the ordered draft in the existing local `MeasureClient` session,
backed by pure Engine code. The authority owns selection, measurement,
identity and export permission. Only the initiating client needs the list.
This avoids shipping a large XML reply or having to reconcile two lists
after a dropped acknowledgement. Use the same path for a local player
hosting online and offline. Guests keep the existing private transport.

- Tie the batch to the connection and current From generation. Each add
  refreshes From as today. Capture the relative values at that instant.
  Store immutable data sufficient for the exact exported slot, feedback
  and duplicate checks. No grid objects, additional watches or per-tick
  scans. Moving, renaming or deleting a child later leaves its entry intact.
  Keep the original frame for comparison as described below.
- Reject From itself and reuse of any captured child grid, even via a
  different hit subgrid. Compare tracked piece identity as well. Allow
  distinct instances of the same structure and repeated placeholder names.
  Undo releases the last entry's identities. Cleared or invalidated
  sessions release everything.
- Only a fully validated, current success appends. A failed pick, uncertain
  support, duplicate, unavailable identity, overflow or refusal leaves
  the draft and clipboard alone while From remains valid. Never retarget
  a nonempty batch. Refuse a new From locally before sending it, including
  a re-pick of the same grid. Undo to empty permits a new From.
- Undo is local, works after the amber preview expires and gives the
  remaining count. Retire a preview belonging to an undone entry. An
  empty undo or export gives guidance. Export never consumes the list.
  A single measurement can still copy one pin without touching the list.
- Clear cancels pending work and drops From, the draft and drawings.
  Confirmed parent loss, watch invalidation, access loss, disconnect,
  session replacement and unload discard the draft. Old replies and old
  loss notices cannot affect a new From. Tell the author when loss
  discards entries. No persistence across world loads.

### Keeping one parent frame

The same grid IDs can survive a rotor turn or suspension adjustment
that moves a live pivot. Alongside `SameMapping`, include the parent's
reference-grid `ToPiece` transform and signed lift (`-Box.Min.Y`) in
successful add and export replies, independently of optional drawings.
Compare finite local values on the client. Never compare world position
or heading. Rigid movement of the whole build is fine.

Keep the first retained entry's local transform as the baseline.
For current ground pins also keep the first retained ground entry's
parent lift. Compare on subsequent adds and export, without accumulating
drift. A fixed-only batch ignores lift. Undoing the last ground entry
releases that lift check. Allow up to 1 mm total translation distance
and separately 1 mm absolute change in signed lift. Allow 0.00001
in unit vector distance for each of Forward and Up. Verify these
against resting builds. Keep existing XML readback tolerances unchanged.
These limits detect changes between captures. They say nothing about
the accuracy of an author's parking.

| Same valid From, changed local frame | Action |
| --- | --- |
| Add | Refuse to mix frames. Keep the entries and clipboard intact. Offer export before clearing or restoring the original pose. |
| Export | Send the original XML unchanged. Warn in private feedback that the parent changed and the pins use the earlier pose. Never rebase or insert a changing warning into the XML. |
| Undo | Remove the last entry as usual, including while the frame differs. |

This distinction requires a fresh, successful identity and permission
check for export. A failed check cannot authorize copying. A confirmed
loss of From still invalidates the batch.

## 4. Requests, feedback and copy

1. Extend the command catalogue, help, parser and typed requests.
   Distinguish picking a child, changing selection and intending to copy.
   `add` takes the usual aim and optional mode and key. `export` takes
   no aim, mode or key. `undo` and `clear` take no arguments. Reject
   extra tokens. Keep access checks on local actions too.
2. Extend `MeasureServer`, `SelectionService` and `MeasureWire` together.
   Reuse the normal addressee, ticket, generation, access, queue and
   rate checks. Version the measurement protocol. Validate legal request,
   result and source combinations including a matched live override with
   no supplied `as`. Preserve the 4 KiB packet limit. Carry complete
   child member identities for duplicate checks independently of optional
   drawing availability, reusing data where possible. If required data
   cannot fit, refuse the add explicitly. Never infer identity from labels.
3. For each export, request a fresh check of the selected parent. Share
   the existing refresh path including watch, membership, mapping,
   tracking and independent-group rules. Return a small typed confirmation
   bound to that From and request. No new pick, support survey, child
   refresh or server-side clipboard. Distinguish a valid parent whose
   local frame moved from a lost or invalid parent that denies copy.
4. Make failure and selection loss distinct. For recoverable errors on
   add, single measurement or export, including validation failure,
   exceptions and oversized replies, return a compact error with the
   verified current generation if the same parent is still held. Fix
   both the local result and the wire fallback. A bad packet or timeout
   cannot establish parent loss. Cancel the action and keep the draft
   for a fresh authorized retry. Confirmed loss still wins.
5. Apply the existing copy cancellation rules before dispatch. A new
   measurement attempt, even malformed, revokes an outstanding pin or
   export copy. A second export or single can then proceed. Each copy
   request supersedes a pending report and vice versa. A report leaves
   a pending add, From or clear alone. Add and undo never cancel a
   report or request a copy. While an add or selection change is
   pending, reject competing measurement operations as busy. Clear
   and loss can always cancel immediately. Never queue a second add.
   Bind export to the current draft revision. At delivery check request,
   generation, revision and access again. Ignore stale or repeated
   replies. Consume the permission before calling the sink once. The
   clipboard API returns no success flag. Report detectable failure,
   retain the draft and permit retry. Test reentrant callbacks.
6. Reuse the existing cyan From and 20-second amber Measured previews
   and private alerts. On add show one short indexed chat confirmation
   with mode and reference status. Show the matched structure or the need
   to edit on the Measured HUD, retaining the aimed grid identity and
   relevant warnings. Use the existing warning row for live comparison
   status, prioritising a discrepancy over a normal match. Keep exact
   pin values in chat and XML. Prefer a short unambiguous ID in chat.
   Surface the full key in private feedback when needed and offer
   bounded qualified candidates for an ambiguous name. Keep the
   eight-line layout and test simultaneous From and child warnings.
   Preserve Task 10's safety and text limits. Export reports total and
   editable counts, with correct plurals. On uncertain support suggest
   `/sy measure add fixed` and, with gravity, `/sy measure add ground`.
   No clipboard reminder on add.
7. Give Task 12 the same actions, typed feedback and read-only batch
   state including counts and last entry. Chat and tool must share one
   owner, one set of previews and one copy. Leave the panel, extra
   drawing and Text HUD API integration to Task 12.

## 5. Slot output and bounds

- Reuse the existing pin formatter and readback checks. Wrap each pin
  in one direct sibling `Slot` with `Ref`. Preserve order, numeric precision
  and fixed versus ground fields. No enclosing collection, inferred
  nesting, chance, pool, line or automatic edit of content files.
- Put the fixed reminder from §1 immediately above each placeholder
  slot. Never put a grid name or any user input in an XML comment.
  Include the reminder in the byte budget. On export repeat the brief
  remeasurement advice if any references need editing.
- Encode XML attribute text once. Preserve valid IDs exactly through
  parsing, including quotes, ampersands and XML whitespace. Reject
  unrepresentable keys. For placeholders only, convert control characters
  and invalid Unicode to safe visible text, use `Unnamed grid` when blank
  and bound the label without splitting a Unicode character. Keep the
  marker, comma and slot number. Clean malformed Unicode in both hit
  and reference display labels before strict UTF-8 role validation.
  Never use a display name as raw markup.
- Propose **64 slots and 65,536 UTF-8 bytes** per batch. Count actual
  escaped output, indentation and LF separators. Check both limits on
  add before appending, and again before copy. Never truncate a real
  reference, omit an entry or copy a partial result. Repeated exports of
  an unchanged batch must be byte-identical.
- Slot resolution and loadability still depend on the receiving content
  pack. Review references and nesting for cycles before loading. Do not
  promise that the batch validates the receiving structure or its fit.

## 6. Implementation and acceptance

1. Start with lookup, frame and XML tests. Compare each automatic match
   to an explicit `as` through the same measurer, including a changed
   pivot, orientation and forced static mode. Cover qualified and bare
   names, differing IDs and prefab names, ambiguity across both fields
   and mods, duplicate hits on one key, case, blank and long names,
   repeated names, subgrid hits, wrong explicit IDs and tracked conflicts.
   Then perform the independent placement checks below. A match and
   `as` can agree while both are wrong.
2. Exercise state and delivery on host and guest. Include missing From,
   two admins, duplicates, independent groups on both sides, undo to
   empty, replacement, expiry, movement, deletion, loss during export,
   denied access, reconnect, late replies, failed and repeated copy,
   concurrent reports, omitted drawings and packet overflow. Move From
   rigidly, then shift its pivot or ground lift under identical grid IDs.
   Roll a wheel under a ground batch, turn a rotor and add an edge
   block. Verify refusal to append, warned byte-identical repeat export,
   undo, restore, fixed-only lift immunity, tolerance boundaries and
   cumulative drift. A diagonal shift of 0.8 mm on each of two axes
   exceeds 1 mm. Clear while adding, select a new From and deliver
   the old success. The new batch must stay empty.
   After oversized single and add failures export the intact draft.
   Race export against another export, single, mistyped command and
   report in both orders. Deliver a report during add. Assert zero
   transport for host, no unsolicited copies and no cross-player state.
3. Test parser and help, label safety, exact count and byte boundaries,
   escaped and multibyte names, invalid Unicode and every failure's
   clipboard and draft effects. Load resolved fragments inside a real
   structure through the content loader and planner. Verify an unedited
   placeholder fails reference validation even with a similarly named
   pool. Include names containing `--` and markup. Replace only the
   draft references and repeat the round trip with comments intact.
4. In the game suite reproduce the example hangar's truck and inside
   wheelbarrow together. Compare both planned poses with their individual
   pins. Keep the rooftop wheelbarrow a separate child of the truck.
   Exercise live named and unnamed grids, mixed ground and fixed pins,
   stale From and real guest message handling via the existing harness.
   Compare against the single-measure baseline and record packet sizes
   and cost at capacity. No new idle work.
5. Run the clean build, schema checks, unit tests and both game-suite
   stages per the working agreement. Keep evidence and deliberate
   regressions outside the checkout. Break matching order, ambiguity,
   placeholder rejection, duplicate identity, generation checks, byte
   accounting, helper exclusions, orientation order, frame comparisons,
   export after drift and copy cancellation in scratch and verify
   targeted failures.
   Request a fresh Astra result review and recheck fixes.
6. At the player checkpoint verify real editor paste, HUD readability,
   undo, repeated export and unchanged markers on non-copy actions in
   creative and as a connected admin. Check main grid and custom helper
   names after a blueprint save and paste. Record anything still pending.
   Follow the existing approval procedure for Workshop updates. Update
   command help, author guidance, implementation notes and handoff with
   observed results before requesting separate code and documentation commits.

### Independent placement checks

Load exported slots and plan them against the real **processed**
definitions. Compare resulting main grid poses with the original
world layout using the same parent and a controlled flat support plane.
For fixed pins check translation and orientation. For ground pins
check horizontal position and heading, recording terrain fit and
height separately. Use the §3 tolerances in controlled fixtures.
Where a mismatch remains, require the specific warning and verify
the corrected path separately. Keep planner evidence distinct from
physical replay.

- Use Water Tower #01 and Feed Trough with helpers attached and
  stripped. Reproduce the original 1.25 m horizontal error with the
  old path and verify virtual removal corrects it for the original
  builds. Include a remote setting orientation, a named helper,
  reordered blocks, an emptied grid and an already clean build.
  Check no mutation, no lost support contacts and the real game
  adapter's custom-name handling.
- Try Rail Bridge 1A without its loose groups, a disconnected dynamic
  prefab, an unresolved link, a conflicting two-cockpit orientation
  and a different build renamed to match. Verify separate
  group and remaining mismatch warnings. Do not claim name matching
  recovers an absent group or resolves an ambiguous orientation.
- Select the manual hangar as From. Verify the 1.25 m difference is
  flagged before adding, then reselect with `from as` and check the
  corrected layout. For Fence #01 use a placeholder, edit only `Ref`
  and demonstrate the missed 90° yaw. Use a single keyed measurement
  to repair the pasted slot and verify the planned heading without
  changing the collected entries.
