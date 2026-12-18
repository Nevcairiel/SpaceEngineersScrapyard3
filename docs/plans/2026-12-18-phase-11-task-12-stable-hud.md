# Phase 11, Task 12 follow-up — Keep measurement feedback together

Plan for approval, 18 December 2026. Start from master `4212b5e`.
The [build 16 observations](2026-12-15-phase-11-handoff.md)
cover the earlier Workshop build. Keep the uncommitted handoff separate.

## What the player sees

Keep the upper-right details panel in the same position and style when
the meter is put away. Hide the two-line controls strip. A selected
From, current child, names, restrictions, warnings and amber lifetime
line remain where the player was reading them. Re-equipping never
restarts a timer. Apply the same presentation to a selection made by
chat, including when the player has never equipped the meter.

For a failed handheld pick, put the reason and recovery action in red
in a footer directly below the details for 180 simulation updates
(about three seconds). Use the same footer for “Sent to clipboard”
in cyan. Keep it flush with the panel and match its width and background.
For example, show “Support unclear. Use Shift + RMB to choose placement.”
Use a second line for the remedy if necessary. A miss with no From can
show just the error. A failed child pick keeps a valid From. Remove the
failed attempt's message on expiry without disturbing that selection.
Show the message once. Duplicating it at the bottom would still draw
attention away from the result.

Keep the full private replies and existing command alerts for typed
commands, including the contact counts from `/sy measure`. Keep the
persistent empty-parent hint and the existing amber warnings. An
embedded wagon, a mismatched frame or a mobile Ground warning still
needs its explanation after three seconds.

## Implementation

1. **Separate reading from use.** In `ToolHud`, decide whether to draw
   the shared details independently of whether the meter controls can
   be presented. Recheck local authorization before reading the current
   selection. Use the existing full/light HUD and gameplay checks.
   Allow reading with chat open and in cockpit and camera views. Hide
   in menus and hidden HUD. Empty hands or a different item alone must
   not change the result. Keep the strip, no-parent guidance, pending
   prompts, copy confirmation and timed errors exclusive to the active
   meter. When stowed with no confirmed From, draw no panel.
2. **Hold the anchor.** Prepare the same two-line strip layout for
   positioning, even when only details will be drawn. Keep its space
   above the details without painting a blank strip. Use the same
   measured top, width, font, row order and colours on both sides of
   unequip. Keep the amber line tied to `MeasureClient.PreviewFraction`
   and the existing 1,200-tick preview. On expiry drop Measured and
   retain From. No new dependency on the presence of a drawable box.
3. **Keep the input boundary.** Only a successfully drawn, eligible
   strip and any required details can arm `ToolControls.Presented`.
   A read-only panel never arms clicks or permits copying. Preserve
   `Check`, `Hide`, fresh-press rules, pending cancellation, access
   checks and reply validation. Immediately remove tool-only feedback
   on genuine hide or unequip, including a change detected during Draw. Clear
   stale selection data on access loss, disconnect and session change.
4. **Give handheld errors their own lifetime.** Keep the existing
   `MeasureClient` failure routing and bounded `MeasureError.Caption`
   mapping. Move the active handheld caption and its deadline from
   `CommandAlert` to `ToolControls`, using the client tick. Replace it
   on another error. Clear it on the next measurement attempt, Clear,
   loss of eligibility or reset. Expire exactly at tick + 180. Do not retain server
   text, resurrect an expired error, or replace a newer chat alert.
   Keep “Sent to clipboard” mutually exclusive with failure. Remove
   the handheld callback and unused tool-only bottom caption handling.
   Ordinary command alerts keep their own timer and reserved rectangle.
   Update the unit fixtures and in-game `MeasureDelivery` callers to
   check the new status directly, including after each pick so a later
   success cannot erase evidence of a spurious error.
5. **Fit feedback without losing context.** Use `MeasurePanel` and
   `PanelLayout` with eight persistent detail rows. Prepare those first.
   Move the existing copy row out of that layout. Attach a separate
   reusable footer of up to two rows below the details, or at the same
   details origin when there are none. Anchor the amber line to the
   persistent panel edge above the footer. The footer never changes
   which detail rows fit or their coordinates. Reserve the combined
   extent against tags. Split at measured word boundaries and
   verify every caption, including fallback commands. Keep controls
   fixed. Drop optional offsets and references before any required
   name, owner, remedy or warning. Include error visibility, contents,
   expiry and equip state in layout invalidation. Reuse prepared rows
   on unchanged frames. Do not rebuild for timer progress alone.
6. **Avoid duplicate layouts.** Pass only successfully drawn bounds to
   `MeasureView`. Keep outlines, projected tags and missing-grid notices.
   Suppress the old free-standing detail text whenever the panel owns
   those rows, including after unequip. Preserve preview-only diagnostic
   information such as a footprint override when relevant. Retain the
   existing ordinary preview fallback for unavailable panel resources
   or insufficient room, never for a hidden or unauthorized display.
   Clear old bounds before any early return or exception. If required
   content cannot fit, disarm input and preserve typed recovery.
7. **Handle a crowded screen.** If the error footer cannot fit below
   the details, use the two-line strip area for the timed error alone,
   with the same recovery text and no controls. Prepare before drawing
   and check that this fallback fits the reserved height. Keep any
   fitting details below it. Use the same fallback for an error when
   the details cannot fit. A copy confirmation that cannot fit may
   be omitted. Never show it without its pair. Publish the rectangles
   actually drawn, distinguishing strip-only from details. If even
   the fallback cannot draw, keep retrying within the original deadline.
   Separate temporary presentation failure from genuine focus loss in
   `Presented`, `Hide` and the Draw guard. Disarm and cancel pending
   handheld delivery on failure as today. Retain only an already-issued
   unexpired status while still eligible. Keep checking for unequip,
   hidden HUD, body change or demotion even while disarmed. Clear it on
   those events. Never extend the deadline or accept a held click when
   normal controls return.

This supersedes the [original display rules](2026-12-16-phase-11-task-12-authoring-tool.md#visibility-and-input)
for ordinary unequip and handheld errors. Keep selection, support
detection, XML, clipboard permissions, protocol, Workshop content and
the known UI-scale projection limitation outside this change.

## Verification

- Add focused C# 6 tests for local and guest errors, including the
  first missed parent, unclear support, lost parent, busy, timeout and
  copy failure. Check ticks 179 and 180, repeated errors, a successful
  retry, Clear, chat interleaving, hide, demotion and delayed replies.
  Require no failed copy claim, duplicate chat message or bottom alert.
- Exercise the presentation decisions with and without a meter, before
  first equip, while typing, after a failed draw and with missing grids.
  Compare bounds and required rows across unequip and re-equip. Include
  both bridge/wagon directions, long names, a named frame, mobile Ground,
  expiry and From alone. Cover hidden HUD, cockpit, invalid viewports,
  small screens, nonzero offsets and simultaneous command alerts.
  Check tag avoidance, no input through read-only details and no repeated
  layout work. Use actual White font metrics for caption fit.
- Compare actual persistent row coordinates and amber line position
  during copy feedback, on expiry and on unequip. Repeat with an active
  error and a retained From. Force a viewport where the controls and
  details fit but adding the error fails. Verify one visible fallback,
  disarmed clicks, recovery before expiry and expiry while still cramped.
  Force a failed draw then unequip or demote before recovery. No status
  may reappear. Check a fresh press is needed after recovery.
- Run negative checks in scratch for a stale caption, duplicate alert,
  moving panel and accidental arming. Run the [full suite and evidence
  checks](2026-12-15-phase-11-handoff.md#evidence-and-player-testing).
  Obtain a fresh independent result review. Verify visually in a local
  stock client at 1920 × 1080 and 3440 × 1440. Miss the sky, provoke
  uncertain support, retry Fixed, time the red and amber feedback, and
  check the bridge warnings and a typed selection across equip changes.
  Report any untested case separately.
- Update the guide, implementation notes and handoff after verification.
  Follow the [working agreement](2026-12-15-phase-11-handoff.md#working-agreement)
  for review, approval and separate commits. Publishing requires
  separate approval for an exact package and target.
