# Phase 11 · Task 12 · SY Authoring Tool

**Approved by Hendrik, 2026-12-17.** Baseline `66ce655` and `8d15676`.
Astra verified the corrections from Fable’s final review.

This plan covers the [handheld workflow](2026-12-14-phase-11-authoring-and-settings.md#task-12--equip-the-sy-authoring-tool)
and its [temporary parent rule](2026-12-14-phase-11-authoring-and-settings.md#optional-from-for-a-single-handheld-measurement).
The [single-pin author guide](../Content-XML.md#measure-an-original-build)
still applies. Tasks 13–15 add Ground, Loot and Processing separately.

## 1. What an author does

Run `/sy tool` once and equip **SY Authoring Tool** from the toolbar.
The proposal for its appearance is a compact, one-handed survey meter
with a worn yellow shell, dark rubber grip and a cyan sight mark.
Give the author a clear sightline to the aimed grid.

| Situation | Action | Result |
| --- | --- | --- |
| First equip | Aim at the hangar, left-click in From | Show the confirmed cyan parent and switch to Measure on success. |
| A parent is selected | Aim at the truck, left-click | Measure with the current placement choice, initially Auto. Copy one eligible `<Pinned>`. Keep the parent and choice. |
| Override placement | In Measure with From selected, press Shift + RMB | Cycle Auto → Fixed → Ground → Auto. Left-click to measure with that choice. |
| A second child | Aim at a crate on the truck, left-click | Still measure from the hangar. The truck does not replace the chosen origin. |
| Change parent | Right-click to From, then left-click the truck | On success return to Measure with placement reset to Auto. |
| No parent selected | Right-click to Measure, then left-click the crate | If the truck is its unique grid support, show a temporary pair for review. Nothing copied. |
| Proposed pair visible | Release and left-click the same child again | Recheck both grids and measure the current fixed pose. Copy if eligible. Neither grid becomes a selection. |
| Use a definition | Use the existing chat commands | `/sy measure from as "…"` selects a keyed parent for subsequent clicks. Child `as` and `clear` remain in chat. Typed placement overrides still work. |

The first equip rule applies when there is no selection. If chat already
selected From before the first equip, open in Measure to use it immediately.
Afterward recall the last mode. A successful From through either input
chooses Measure. A failed replacement leaves the old selection only if the
server confirms it remains current. A failed attempt never cycles modes.
Clear removes the selection, leaving the chosen mode. Losing a parent
requires an explicit new From or acknowledged clear before a proposal.

Use the same rules for hand-built, pasted and tracked pieces. Show helper
and frame warnings from Task 11. Never infer an override from a name.
For an embedded group on either side give the owner, the reason and the
split-and-remeasure advice. Show values with **Measure only** and leave
the clipboard alone. An automatic pair must respect the same restriction.

## 2. Integrate the item and controls

### Item and acquisition

- Port the inert behaviour proven by the [Task 1 probe](../Scrapyard-Implementation-Notes.md#phase-11-task-1-probe).
  Use a unique core subtype, its own icon, physical item and hand definition.
  Keep both probes independent. No recipe, automatic distribution, loot,
  placement, repair, damage, resource use or interaction on either button.
- Replace the temporary datapad. Build an original meter mesh and textures
  with a reproducible source asset outside the runtime mod. Package the
  compiled model, material textures and icon in the core. Blender 5.3 and
  the game's ModelBuilder MwmBuilder are installed. First prove a small
  model loads with the intended scale, origin, material and local paths.
  Tune first- and third-person grip, fingers, walking, idle, equip and
  lowering poses around the handle. Check shadows and other players' view.
  Use compatible existing holding animations if they fit. An unusable
  pose or unintended action stays open for Hendrik's review.
- Extend the existing command catalogue, examples, parser, generated help
  and command handler with exactly `/sy tool`. Use the ordinary authenticated
  command route, including its private refusal and ticket handling. Recheck
  the caller's admin access and resolve their current character on the
  server immediately before granting. Accept no target or quantity.
  Reject a missing, dead or closing body, missing inventory, duplicate
  or insufficient capacity. Check the exact subtype count, call
  `CanItemsBeAdded`, insert one and verify the resulting count before
  reporting success. Point to Character Tools in G. No retry on an uncertain insert. No clipboard access.
- Extend both Character Tools and Character Items by the existing category
  names. **Revised with Hendrik's approval on 17 December 2026.** Leave
  the physical item public during world load and on the dedicated server
  so the game can restore and replicate saved toolbar slots. Hide just
  this definition on non-admin clients during play, refresh on access
  changes and restore the public default on unload. Check the shortcut
  after saving and reloading, and after reconnecting to a dedicated
  server. Verify search and categories after reopening G. Creative
  toolbar access, transfers and old shortcuts can bypass an inventory
  grant. Gate actions independently of menu visibility or ownership.
- Check the live character and exact equipped subtype locally at
  input and before applying any handheld result that could copy.
  Bind those actions to the current character and equip interval.
  The server authenticates the player, session and admin access at
  execution and delivery. It does not consult replicated equipment
  or require a client assertion of possession. The grant still checks
  the caller's live inventory. Keep the input origin local to the
  requesting client. Chat works without the item.

### Placement controls

Keep two independent choices. **RMB** toggles From and Measure in
one press, regardless of placement. **Shift + RMB** changes only
placement while in Measure with a confirmed From. Keep this modifier
available for secondary options on later tools. Ground placement here
is distinct from Task 13's Ground inspection tool.

| Placement | Next child action | Existing behaviour |
| --- | --- | --- |
| Auto | `MeasureAction.Auto` | Apply the normal static rule or run the support survey. If uncertain, suggest Shift + RMB and wait for the author. |
| Fixed | `MeasureAction.Fixed` | Preserve relative position and rotation. Skip the survey. Refuse a static child and suggest Ground. |
| Ground | `MeasureAction.Ground` | Use horizontal offset and yaw. Skip the survey, retain the terrain and gravity checks and explain when ground placement is unavailable. |

- Keep the choice locally per author and confirmed From generation.
  A successful From through chat or the tool starts a fresh generation
  at Auto, even on the same grid. Entering From mode alone changes
  nothing about the retained choice. A failed replacement that keeps
  the confirmed parent also keeps the choice. Clear, loss or uncertain
  selection discards it. Keep the existing recovery rules in §4.
- Keep placement through successive children, failures, preview expiry,
  tool switches and re-equips while the same parent remains valid.
  A typed child command uses its own arguments for that request only.
  Both inputs use the same validated actions, pin math and clipboard
  permission. Never retry a failed choice with another placement.
- Without a confirmed parent, hide the placement control. Leave the
  two-press workflow in §4 unchanged. It can only confirm a temporary
  fixed pair with unique support. It never inherits a manual choice.
  Shift + RMB in From, with no parent or during a proposal does
  nothing. Plain RMB during a proposal cancels and returns to From.
- Sample either Shift key at the new RMB edge. Consume the chord as
  one input. Releasing Shift while RMB is held cannot trigger From.
  Shift + LMB acts like plain LMB, including while sprinting or
  holding Shift after changing placement. Ignore Ctrl, Alt and
  simultaneous actions. Require a fresh mouse press for each step.
  Keep RMB available for cancellation.
  Never modify a pending measurement. Changing placement locally
  never picks, copies, sends a request, or alters the last result.
  Capture the placement choice and From generation on the accepted
  left-click. Discard a sampled click if its selection or mode changes
  before dispatch. A late reply cannot change the current choice.

### Controls and lifetime

- Use the existing session component. Add client input and presentation
  only where a local player exists. Read the actual character's equipped
  entity and cache recognition by character and entity identity. Recheck
  on change and before accepting input. No camera rays while idle.
- Left mouse acts once. Apply the [placement controls](#placement-controls)
  above. The player's Reload binding cycles Measure, Loot, Ground,
  Processing order. Only Measure ships here, so Reload keeps its mode.
  Use supplied test tools to exercise cycling and per-tool recall.
  Keep the choice per local admin and world session across unequip,
  item changes and respawn. Never store it in the item or world save.
- Task 1 found the ordinary Reload action blocked while holding the item.
  Reuse its primary key, secondary key, modifiers and mouse binding checks.
  Read changes on return from Controls without requiring unequip.
  Show a live binding or assignment hint only when there is a second
  tool to switch to. With Measure alone ignore Reload and keep its
  binding out of the HUD. When switching is available, ignore a
  conflicting press, including a Reload binding on a tool button.
  Re-arm only after all buttons are up. No repeat from a hold or opening
  and closing a menu. Mode changes stay local and silent.
- Ignore a new left-click request if a measurement is pending or
  fewer than 15 simulation ticks have passed since the last accepted
  handheld left-click on host or guest. Record the tick before dispatch. Do not
  cancel the first request or queue a second press. Keep cancellation
  and chat available. While a request is pending, ignore placement
  changes. Keep placement cycling responsive between requests.
  Give pending work a short status in the strip.
- Ignore input in chat, menus, pause, cursor screens, another controlled
  device, spectator view, death or a different item. Require control of
  the living character. Support first and third person. In
  `HandleInput` only sample a fresh press for the current equip
  interval. Recheck all gates and dispatch once in `BeforeSimulation`.
  Add `AfterSimulation` to the existing session component's update
  flags so `UpdatingStopped` discards the sample and disarms input
  when pausing. Ignore input while stopped. Resume with an empty
  sample and require release before rearming. Hide and disarm on
  leaving gameplay, hiding the HUD or losing the item. Chat still
  works independently.
  Cancel pending handheld child picks, proposals and confirmations
  on unequip. Ignore late replies and revoke their copy permission.
  A sent From is the selection-only exception below. Leave unrelated
  chat requests alone. On revoked access, disconnect, replacement of
  the player or unload, invalidate all pending work and clear choices,
  selection and previews.

### Pending and uncertain selections

- While a handheld From is pending, ignore both mouse buttons and
  placement changes. A sent From may finish silently after unequip
  for the same authorized player, session and living character.
  Reconcile the matching selection and placement state once. Never
  copy, emit chat or replay a notification. Show the actual current
  selection on re-equip. A newer From or Clear supersedes that ticket.
  On timeout or ambiguity use §4. Discard unsent input on unequip.
- Plain RMB cancels a pending handheld child, proposal or confirmation
  and returns to From. Cancel locally before accepting another action.
  Keep a valid retained parent and its placement. No pending click,
  copy or late response survives cancellation. Never use RMB to cancel
  a typed command. Ignore tool actions during a typed selection change.
- An uncertain selection permits explicit recovery only. In Measure,
  plain RMB returns to From. In From, LMB selects a parent. An
  acknowledged `/sy measure clear` also restores known empty state.
  Never offer Find support while a selection is unresolved.

## 3. Connect existing services

| Existing owner | Change |
| --- | --- |
| `CommandChat` and `MeasureClient.Request` | Parse chat once. Expose one typed operation entry for chat and handheld. Keep the input origin with the local ticket. Pass the action and optional ID. No synthetic chat string. |
| `ScrapyardSession.Selection` and `.Reports` | Keep one client, server, selection service, peer and clipboard path. Direct synchronous measurement for offline and online local hosts. Guests use the existing secure channel and connection. |
| `MeasureServer` and `SelectionService` | Reuse owner authentication, queue, rate limits, ray and group checks, frame resolution, survey and pin creation. Factor the shared child read and pair calculation out of `Measure` once. |
| `MeasureResult`, `MeasureRole`, `FrameCheck` | Use the existing typed names, reference, reason, warnings, group counts, restrictions and values. Keep both fixed and ground formats unchanged. |
| `MeasureView` and `PreviewBinding` | Keep one binding per role. Split box drawing from label drawing. Let the details panel replace the detail labels while equipped. Keep both outlines and their normal lifetime. |

### Feedback follows the input

Share the accepted result, selection and copy path. Capture the input
origin locally **before** dispatch, including synchronous host calls.
Keep it with the pending ticket and the accepted From generation.
Choose the output by that origin, never by what the player holds when
a reply arrives. Changing display, equipping or aiming never requests
a measurement, restarts a deadline or repeats a copy. Clear the last
Measured details as soon as the next attempt starts.

- **Typed commands** keep their usual private responses, including
  `/sy tool`, exact measurement values, the existing copy notification
  and command alerts. Typing while equipped still counts as chat.
- **Handheld actions** write zero chat lines, including failures.
  Present the result in the two panels and world outlines. Skip
  `MeasureText.Show`, `CommandClient.Display`, chat-based error
  helpers and the separate paste reminder for tool actions. After
  the authorized clipboard call returns normally, briefly show
  `Sent to clipboard` beside the result. Only a paste can confirm
  delivery. Clear this note on a new attempt, replacement, expiry or
  unequip. Omit it for proposals, restricted pairs, stale replies
  and observable failures. Never inspect clipboard contents. Keep
  exact rotation in the pin and typed command output. No automatic
  chat fallback when a panel is unavailable.
- **Errors** reuse the existing private red `CommandAlert` and
  `CommandClient.DrawAlert` at 50% across and 75% down the viewport
  for 180 ticks. Add a direct tool error entry point independent of
  `Observe` and chat delivery. Use a short, fixed, actionable caption
  selected by the [failure table](#actionable-failures) below.
  Never say `See chat` for tool errors. Fit the caption to at most
  two lines and reserve its actual bounds. Keep one alert at a time,
  latest valid alert wins. Preserve normal command captions. Never
  retain raw server text, grid names, IDs or XML in the alert.
- **Guidance** belongs beside the affected role. Keep measure-only,
  frame warnings and next steps visible there. A failed operation
  gets its reason once in the error alert. Keep any necessary
  recovery action available after the alert expires. No duplicated
  message, debug counts or copy hint on a blocked action.
- Audit local validation, busy and timeout paths, server failures,
  clipboard exceptions and `MeasureClient.Lost`. A tool-selected From
  lost later stays silent in chat. Clear stale state and show the
  recovery prompt when next eligible. If loss invalidates a pending
  handheld action, report that failure once through the tool path
  even for a chat-selected From. A later loss packet for the same
  generation cannot echo that failure to chat.
  Preserve unrelated typed replies and ordinary selection-loss
  behaviour for chat selections. Ignore stale or cancelled replies,
  including after unequip or revoked access. Never replay feedback
  on re-equip. Hiding or clearing a tool alert must not erase a newer
  command alert.

### Actionable failures

Choose a named `MeasureError` at the branch that knows why the
operation stopped. Define the `MeasureFailure` code and detailed
chat explanation together in `MeasureFailure.cs`. Keep both in the
selection result and the version 6 reply, even for fixed messages.
Do not classify English strings. Keep failure codes separate from
`MeasureReason`, which explains a successful placement. Resolve the
caption locally using the pending action and confirmed selection.

| Failure | Assigned by | Handheld caption |
| --- | --- | --- |
| Access | Client access check or authenticated denial | Admin access required. |
| Unavailable | Client connection or server tracking unavailable | Measurement unavailable. Check the session. |
| Busy | Server queue or pick cooldown | Measurement busy. Wait a moment. |
| Timeout | Client request deadline | No reply. Check your connection. |
| Aim | Camera, `SelectionRay.First` or world pick without a clear grid | No clear target. Aim at a grid. |
| SizeLimit | Snapshot or live group exceeds the grid, block or cell budget | Build too large. Select a smaller group. |
| PartialTracking | `LivePiece` finds mixed tracked and untracked grids | Partly tracked build. Select an intact copy. |
| Detached | Tracking row marks a detached fragment | Detached grid. Aim at the original section. |
| ConvertedBase | Tracked static base has become a ship | Restore the base to a station first. |
| ParentLost | Selection refresh, watch loss or generation mismatch | From lost. Select the parent again. |
| SameGroup | Parent and child share a mechanical group | Pick a child outside the From group. |
| StaticChild | Fixed requested for a child requiring ground | Static build. Choose Ground. |
| Support | Auto survey lacks a reliable answer for a selected parent | Support unclear. Use Shift + RMB to choose placement. |
| NoParent | Proposal lacks unique grid support, both outlines or a valid pair | No clear supporting grid. Select From. |
| PairChanged | Confirmation finds expired or changed support or identities | Pair changed or expired. Check support again. |
| Ground | Ground map or ground calculation fails | Ground unavailable. Try Fixed. |
| Clipboard | Client observes a clipboard exception | Copy failed. Measure again. |
| Other | Unclassified failure at a shared boundary | Use the action-specific fallback below. |

Use the most specific applicable code. For a known nearby competitor
use `Another grid is touching or very close. Select From.` For missing
outlines use `Preview unavailable. Select From.` Distinguish those
cases with typed support evidence or local drawing state. For a
static child without a parent say `Static build. Select From first.`
For a ground-required child never suggest Fixed. Say `Ground unavailable.
Check the planet and gravity.` For a selected mobile child with no
gravity suggest Fixed directly. A failed or uncertain selection takes
precedence over advice that requires an existing parent.

For `Other`, offer the matching typed command for more detail when
available. Use `/sy measure from` for a parent pick or `/sy measure`,
`/sy measure fixed` or `/sy measure ground` for a child with a retained
parent. For example, `Can't measure this grid. Try /sy measure fixed for details.`
For a temporary pair use `Can't confirm support. Select From.`
Never run a command on the author's behalf. Keep the existing once-only
access refusal and ignore stale replies. A failure code alone never
changes selection certainty, grants clipboard permission or bypasses
reply validation.

## 4. A temporary parent for one fixed pin

### Establish whether From is available

Distinguish a known empty selection, a confirmed From, and pending or
uncertain selection state. At a fresh session start the client can ask
for a proposal with no From. The server independently verifies absence.
A selected parent always wins, even if the child rests on another grid.
Keep generation, receipt, loss and refresh checks. Never reinterpret
an unsuccessful selected measurement as a proposal.

A first From miss leaves a known empty selection empty only when the
server explicitly confirms it. Return a distinct typed miss for a
failed pick before installation with no prior or current parent,
scoped to the matching From request. Never infer absence from a zero
generation alone. A failure during reply packing or after installing
a parent can also carry zero. Treat those failures as uncertain. A
miss cannot resolve earlier uncertainty. Keep the independent server
check on both automatic presses.

Mark selection changes pending before dispatch, including synchronous
host calls. A timeout, malformed reply, cancellation after sending From
or Clear, unexpected generation or lost selection puts the client in
the uncertain state. Show `Select From or use /sy measure clear`.
Block proposals until a fresh From or Clear succeeds. A stale reply,
failed replacement without an acknowledged parent or invalidation
overtaking From cannot restore certainty. Keep explicit From and Clear
available for recovery. A delayed older request cannot replace a newer
one. Test losing the request as well as losing the acknowledgement.

### First press

1. Only a deliberate handheld Measure with known empty selection,
   no pending selection change and a visible state strip can propose.
   Use a new request ID, the active camera ray and no override. Record
   the local input interval. This action cannot authorize a copy.
2. On the server require a current authorized owner and no parent.
   Check again after any access or watch cleanup. A request that
   encounters a stale selection must fail even if cleanup drops it.
   Pick and resolve the child normally. Refuse static children.
   Run the automatic survey once using the live group and original
   gravity point. Require floor support, `GridSupport.Unique` and
   `SupportingGrid`. No guessing from proximity or the nearest hit.
3. Add a bounded lookup to `ISelectionWorld` for the grid identified
   by the server survey. Reuse `SelectionWorld.Snapshot` without a hit
   block, as on refresh. Reject a closed, missing, oversized or
   overlapping group. Resolve the physical support as From, including
   its reference grid, tracking, live warnings and part restrictions.
   Never take a candidate entity ID from the client. A connected
   subgrid can supply contact while the static base supplies the frame.
4. Return a distinct proposal outcome with both role descriptions,
   physical support identity, fixed mode and copy eligibility. No pin,
   confirmed values, persistent watch or selection generation. Show
   both roles as proposed in the details panel. Reuse `MeasureView` for their
   two outlines and mark the tags as proposed. Keep these out of the
   confirmed selection and result. If either outline is unavailable,
   explain why and require explicit From. Explain terrain, ambiguous
   support and multiple decks. For a nearby competing grid say
   `Another grid is touching or very close. Select From.`
5. Keep at most one proposal per current owner. Use the first request
   ID as a single-use token scoped to that connection and owner.
   Keep compact identities, support ID, eligibility and expiry.
   Only the server can recheck tracked prefab indices in `SameMapping`.
   A full confirmation can also omit drawings and their member IDs.
   Preserve this record even when the preview fits on the client.
   No block lists or persistent world references. Proposed lifetime
   is 600 simulation ticks from server creation, with a client
   deadline no later than 600 ticks from sending. The server deadline
   is authoritative. Drop expired records even when no one presses.
   In `MeasureServer.Update` check active proposals for expiry, owner,
   session and admin access on each simulation tick. Iterate only
   live proposals, bounded by connected players, without reading grids.
   Clear on any observed loss, including `Revoke`. Stay independent
   of the selection sweep, which runs only with a retained parent.
   Re-promotion never reinstates a cancelled token.

### Second press

- Require a released button, a proposal actually presented in the
  current panels, the same input interval, no pending request and both
  ends still without a selection. Allow confirmation only after the
  existing guest pick cooldown. Never queue a held press for later.
- Send a fresh ticket, fresh ray and the proposal token. Consume the
  matching record once before doing world work. Recheck access,
  owner, session, expiry and empty selection. Repeat the child pick,
  survey and support resolution. Require the same child hit grid,
  physical supporting grid, full membership and reference mappings
  for both roles. Use `LivePiece.Identity` and `SameMapping` plus
  explicit hit checks. A different block on the same grid is fine.
  Check tracking, owner group, restrictions and displayed identity.
  Reject a changed pair or changed copy eligibility. No silent retry.
- Use current transforms and the same fixed pair calculation as an
  explicit From. Movement alone need not invalidate the same pair.
  Deliver the existing exportable or measurement-only result. Consume
  the ticket before callbacks. Recheck access and current input before
  writing the clipboard. Neither side installs a retained From.
- Keep the two confirmed roles together for 1,200 simulation ticks.
  Label the parent `automatic`. Treat this as one temporary result,
  separate from `MeasureClient.From` and generation. Adapt the early
  exits in `Update`, `CanDraw`, `Retire` and `MeasureView.Active` so
  an empty From neither strands nor hides this result. Use its parent
  for display only. Expiry, invalid topology or a new attempt clears
  both temporary roles. The next child requires a new proposal.
- Cancel on expiry, clear, selection change, invalidation, mode or
  tool change, hidden panel, unload, lost access or item change. Drop
  local authority immediately. Invalidate the server record on newer
  actions, revoke, disconnect and expiry. Send a ticketed cancellation
  for a pending or visible proposal on local-only exit, ordered with
  requests. Never depend on its arrival for clipboard safety. A late
  cancel cannot clear a newer proposal or a selected parent.

### Protocol and clipboard checks

Extend the existing measurement protocol once. Increment version 5
to 6. Carry proposal, confirmation and cancellation actions, the
token where applicable and the distinct proposal result. Include a
bounded failure code on failed replies for both inputs. Use the same
typed failures on the host. A valid but unmapped failure uses `Other`.
Reject invalid encodings. Do not send an input origin or equip flag.
Keep ordinary From, Clear and selected-child validation strict. In particular
`Child` currently implies a positive generation and authorizes
report cancellation. Separate these decisions. Only the two automatic
actions may obtain a pair with generation zero. Only confirmation may
produce a temporary fixed result. Reject impossible combinations,
unknown actions, malformed lengths, stale tickets and replays.
Require the same checks before accepting a direct host result.

Use the existing 4,096-byte packet ceiling, eight queued guest picks,
15-tick pick interval, one guest execution per update, 60-tick queue
deadline and 600-tick reply timeout. Keep the 64-grid, 8,192-block,
one-million-cell and 24-position / 72-cast limits. No extra survey
on the same press. Preserve the current oversized drawing fallback for ordinary pins.
A proposal needs both drawings to be confirmable.
If mandatory roles or restrictions cannot fit, refuse the proposal
or result privately. Never drop a warning to fit. No new per-frame
network traffic. Treat a cancellation as cleanup, without a pick.

One copy permission per author covers chat reports, chat measurement
and handheld measurement. A selected child action or eligible
confirmation supersedes an older copy request immediately. A newer
report cancels a pending copy, including a confirmation. A proposal,
mode change or equip can never authorize a write. A report during a
proposal cancels the proposal, so a late preview cannot replace the
current prompt. A proposal alone does not cancel an already requested
report. Test both orders with delayed, duplicate and synchronous
callbacks, including a callback starting a new operation. Neither
side trusts a client assertion of exportability.

## 5. Equipped HUD

### Reusable native drawing

Hendrik chose the game's native renderer on 2026-12-17. Add one
dedicated `HudPanel` class under `Game/Hud/HudPanel.cs` in the core.
No external HUD library, registration, font pack or Workshop dependency.
Reuse the existing alert renderer. Leave signals and world outlines intact.

- **Caller.** Prepare two independent sets of styled text and accents
  from one read of the active tool. The controller chooses content,
  priority, actions and visibility. Use the same drawing class for
  both the state strip and the tool-specific details.
- **Panel.** Keep two reusable `HudPanel` instances per local session,
  each with its own cached layout. Accept plain text, colours, required
  or optional status, protected suffixes and a placement rectangle.
  Own measurement, fitting, alignment, padding, backing and drawing.
  Return occupied bounds and whether all required content was submitted.
  Return empty bounds and failure for an unusable layout. The renderer
  knows nothing about grids, players, commands, proposals or copying.
- **Test boundary.** Keep the layout calculation testable with supplied
  text extents, viewport and reserved areas. Follow the existing
  Engine and Game split. Factor out only the pure sizing and fitting
  needed by the panel. Avoid a widget framework or another HUD loop.
- **Native calls.** In the session's client Draw pass, use
  `MyScreenSpaceText.MeasurePixels` and `DrawPixels` with the same White
  font and scale. Use `MyScreenSpaceSprite.DrawPixels` with SquareSimple
  for the translucent charcoal backing and slim colour accents.
  Draw backing first and text last on the same layer. Treat all user
  text literally. Replace line breaks and control characters in names.
  Never interpret a name as formatting.
- **Geometry.** Anchor both panels to the camera viewport's upper
  right, using the same coordinate system as `PreviewLayout`. Keep
  a 16-pixel top and right inset. Lay out in viewport-relative
  pixels. Add `ViewportOffset` exactly once at draw time. Avoid the
  reticle, toolbar, chat and alert bounds. Pass both occupied rectangles
  back to preview tag placement. Test coexistence with Build Info.
- **Cost.** Allow two lines for controls and eight for details at most.
  Fit required content before optional detail. Use the measured line
  height for spacing. Reuse buffers and cached row positions. Refit on
  content, binding, viewport, reserved bounds or measured sample text
  changes, including equal-length edits. Invalidate on return from
  Controls or Options even at constant resolution. Redraw every
  visible frame.
  Steady frames should rebuild no strings and allocate no panel data.
  Release both instances at teardown. Create none on a dedicated
  server.

### Two panels, two questions

**What will my next click do?** The small state strip stays in the
upper right during authorized use. Show a simple ruler mark, the active
tool name, current placement when applicable and available actions.
For example, after selecting a parent and choosing Fixed

```text
Measure Child Grid                     FIXED
[LMB] Pick child    [RMB] From    [Shift + RMB] Placement
```

Set the placement label flush right. Use neutral white for Auto, cyan
for Fixed and green for Ground. Always spell out the choice. This is
the **next** measurement. Keep the **last** result in the details panel
with its actual placement, even after cycling. For example, Auto can
produce a Fixed result. Omit a repeated mode title, mod prefix, build
number, connection state and any binding that currently does nothing.

**What am I working with?** A separate details panel sits just below
the strip. The current tool supplies its contents. Hide the entire
panel when there is nothing useful to show. Never draw placeholder
rows, a blank box or a second set of controls. Leave the strip anchored
when names, results or warnings change.

### Visual treatment

- Use two aligned dark blue-charcoal surfaces with a narrow gap.
  Start near 500 pixels wide at 1080p with an 8-pixel gap.
  The normal controls row measured about 475 pixels in an offline
  font estimate. Measure the actual labels, keycaps and padding
  before fitting. **Updated after Hendrik's client check on 17 December.**
  Keep two lines in both modes. The first says `From · Select Parent Grid`
  or `Measure Child Grid`, with the next placement at the right when
  available. Keep the controls on the second line, with the same LMB
  and RMB positions across mode changes. Widen within the
  viewport or shorten verbs before sacrificing a binding. Grow the
  details downward. Keep the centre and aiming sight clear.
- Give the strip a short bright cyan top edge, a small ruler glyph
  drawn from simple bars, a strong tool title and compact keycaps.
  Give the primary action higher contrast than the secondary action.
  Keep a control and its verb together. No hint for Reload until
  another tool is available. If a collision prevents using an action,
  show how to resolve it instead of advertising a blocked click.
- Give grid names the largest type in the details panel. Align the
  names in a common column. Use a short cyan rail and **From** label,
  then an amber rail and **Measured** label. Match the world outlines.
  Use near-white names, quieter axis labels, aligned signed numbers
  and a fine divider above the result. Pair colour with words.
  Keep the backing opaque enough for sunlit snow and bright sky.
- Use one clearly separated warning band when the author must decide
  or correct something. Lead with the consequence and a short remedy.
  Keep essential restrictions ahead of numbers. No constant warning
  about helpers, success ticker, decorative gauges, flashing or idle
  animation. A small temporary copy acknowledgement is sufficient.

### Measure content

For a selected parent in Measure, the controls below also include
the placement label and `[Shift + RMB] Placement` as shown above.
Hide that hint while the action is unavailable.

| State | Main mouse actions | Details panel |
| --- | --- | --- |
| First equip, nothing selected | `[LMB] Set From   [RMB] Measure` | Hidden. |
| From retained | `[LMB] Pick child   [RMB] From` | Cyan From name only. |
| Choosing a replacement | `[LMB] Set From   [RMB] Measure` | Keep the current From until the replacement succeeds. |
| Fixed result | `[LMB] Pick child   [RMB] From` | From, Measured, then Fixed with X, Y and Z in metres. |
| Ground result | Same controls | From, Measured, then Ground with X and Z in metres. Warn about pitch and roll for mobile children. |
| Child mode with known empty From | `[LMB] Find support   [RMB] From` | Hidden until a proposal or actionable refusal. |
| Proposed support | `[LMB] Confirm & copy   [RMB] Cancel` | Label the pair Proposed. Identify the automatic From and child, with no offsets. Cancel returns to From. |
| Restricted proposal | `[LMB] Confirm only   [RMB] Cancel` | Both names, Measure only, the owning structure and remedy. Never promise a copy. |
| Temporary result | `[LMB] Find support   [RMB] From` | Mark From as automatic so it cannot be mistaken for a retained selection. Both roles expire together. |
| From pending | `Selecting...` | Ignore RMB. No placement or child action until resolved. |
| Handheld child, proposal or confirmation pending | `Measuring...   [RMB] Cancel` | Keep valid context. Cancel returns to From. No stale values or copy claim. |
| Typed measurement pending | `Waiting...` | Neither mouse button interferes with chat. |
| From uncertain or lost, in Measure | `[RMB] From` | Select a parent or use `/sy measure clear`. Hide Find support and placement. |
| From uncertain or lost, in From | `[LMB] Set From   [RMB] Measure` | Same recovery hint. RMB can return to Measure without resolving the loss. |

- A regular result needs the placement mode and short offsets.
  Show metres once per group. Use two decimals for the example scale,
  suppress negative zero and preserve the exact pin in the clipboard.
  Numeric rotation stays in typed replies and the pin. No pivot or axis drawing.
  Aiming does not change the result. The next attempt or 1,200-tick
  expiry removes Measured and its numbers together. Keep a selected
  From and any warning still relevant to it.
- Show a hit subgrid followed by the reference only when they differ.
  Show a named override when needed to explain which frame was used.
  Omit routine `live`, `snapshot`, grid counts, raw IDs, sample counts,
  generation numbers and successful support diagnostics. Keep detailed
  evidence in the existing result output.
- For every confirmed Ground result with a mobile child, including
  Auto, show `Pitch and roll reset. Use Fixed to keep them.` Base
  this on the actual result and `!Measured.RequiresGround`. Omit
  the Fixed suggestion for static children. Preserve the warning
  until that result expires, even if the next placement changes.
- Give each role with a live frame problem a concise reason and
  remedy. Carry a typed issue alongside that role's comparison, for
  example conflicting controls or pivot outside bounds. Use the same
  short explanation in the panel and in `PreviewLabels` when switching
  back to ordinary labels. For example, `Controls disagree. Set Up and
  Forward.` Remove `Check live frame warning in chat` for tool results.
  Do not parse the general helper notice. Keep the full typed-command
  explanation. Put restrictions and orientation warnings together
  ahead of optional numbers when space is tight.
- Include actionable Task 11 warnings. For an embedded group identify
  the restricted role, owner and split-and-remeasure remedy. Explain
  other groups returning if it could duplicate a slot. For a meaningful
  frame difference show the size and correction. For uncertain support
  suggest Shift + RMB with a parent or explicit From without one. Never mask a
  restriction with a lower-priority notice. Show the owner on a separate
  line under the affected role. Fit its name independently of the shared
  split-and-remeasure advice. Drop offsets first, then extra reference
  lines, before sacrificing owner names, named frames or warnings.
  A restriction on the last result must not imply the next child is
  already known.
- Fit actual names by measured width, retaining distinguishing ends.
  Start with `MeasureText.Names`. If labels still collide after fitting
  or glyph loss, reserve short, stable suffixes based on hit and
  reference IDs only where needed. Keep this decision in the caller.
  Never expose a full entity ID. If the essential proposal cannot fit
  or its identities cannot be distinguished, disable confirmation
  and guide the author to explicit From.
- Ground, Loot and Processing will supply their own useful rows to
  the lower panel. For example, Ground needs the trial offset and
  clearance, Loot needs the chosen container and matching rules.
  No tool inherits empty From or Measured fields.

### Measured expiry line

Use one thin amber line along the bottom edge of the details panel.
It starts full width when a confirmed Measured result arrives and
shrinks towards the left over 1,200 simulation ticks (about 20 seconds
at normal speed). No countdown text. The line tracks Measured only.
A retained From has no expiry.

- Expose the remaining fraction from the existing `MeasureClient`
  deadline. Clamp `(_preview - _tick) / 1200.0` to 0–1 while `Last`
  is current. Use the same duration constant as expiry. The presenter
  passes the normalized fraction and colour to the generic renderer.
  Change only the length of the sprite, with no text or layout rebuild.
- Include current confirmed results from either input, including
  measure-only and temporary pairs. No line for an empty selection,
  From alone, pending attempts, proposals, failed or retired results.
  A new attempt or invalidation clears it with the result. At expiry
  discard Measured, offsets and line together. Leave a selected From
  intact. For a temporary pair drop both roles.
- Use simulation time. Pause freezes the line. Hiding the HUD,
  changing mode or placement, switching tools or unequipping never
  restarts the deadline. On return draw only the remaining fraction
  if the result is still current. No extra clock or network traffic.

### Visibility and confirmation

- Run the state strip outside the active-box guard, including with
  no selection. Use actual `HudState` 1 or 2, gameplay, access and
  equipment checks. Hide both panels immediately on loss of eligibility.
  Keep the projected tags and outlines in `MeasureView`. Suppress
  ordinary detail labels only when the details panel replaces them.
- Use two independent layouts from the same `HudPanel` class. Measure
  both from one snapshot of the current tool and content revision.
  Validate both layouts before drawing. The strip takes its own space
  first. Return both occupied rectangles for tag avoidance. A collapsed
  panel reserves nothing. Clear old bounds on every hidden frame.
- If the required rows or controls do not fit, omit optional rows
  first. If still blocked, offer a short recovery action in the strip
  when possible. Never leave a copy promise visible without the pair.
  Missing camera, font or material, invalid metrics or a failed draw
  disarm handheld input and cancel any proposal. Retry on later frames
  without repeating diagnostics. Preserve chat and normal previews.
- Only the tool controller can arm a proposal. Require a completed
  Draw for the same proposal and layout revision with the action in
  the strip, both identities and restrictions in the details panel,
  and both proposed outlines available. Recheck all gates before
  confirmation. A changed layout needs another draw. Hiding either
  required panel cancels the proposal. Returning requires a fresh
  first press. Verify actual visibility on a stock client.

## 6. Build and verify in order

1. **Item and native HUD.** Prove the meter, icon, pose and both panels
   on a disposable client early. Implement the grant and permission
   checks. Put the item definitions in their own subfolder of Data.
   Extend `tools/Link-Mods.ps1` to link that folder, models and textures
   into ScrapyardTests alongside the existing scripts and prefabs.
   Keep the icon at its runtime path. Avoid a duplicate core session.
   Verify the staged core and usual content on local and dedicated
   worlds without any HUD mod installed.
2. **Selected parent first.** Wire From and Measure to the same
   operations as chat. Exercise both panels, view switching
   and input cancellation. Verify correct pins before adding temporary
   parents. Use an injected clock, input, display and clipboard for
   deterministic tests. Keep all game calls in Game.
3. **Temporary pair.** Add proposal, confirm and cleanup to that path.
   Keep the confirmation rule independent of how the panel is laid
   out. Test the pair without any lasting selection or selection watch.
4. **Evidence and acceptance.** Update author instructions, generated
   help, installation notes and handoff. No new settings, schema,
   cluster format, batch mode, drawing command or example content.
   Keep both probes independent. Workshop publication still requires
   explicit approval of the exact target and package.

### Automated checks

| Area | Required cases |
| --- | --- |
| Access and grant | Exact grammar and help. Admin and visitor, duplicate, no room, grant fails, dead or missing body, changed access, transfer, creative shortcut without inventory. Confirm only the caller's count changes. |
| Input | Both keyboard bindings, modifiers, mouse Reload, unassigned, collisions, menu and chat, focus loss and held buttons, role switch, character change and re-equip. Double-click From and Measure eight ticks apart on host and guest. Pause and click on the same frame. Check no action on pause or resume until release and a fresh press. Two admins and two distinct tool instances must not share choices. |
| Placement | Both Shift keys, modifier release order, held RMB, rapid cycling and binding conflicts. One plain click reaches From from any placement. No change during a request or proposal. Verify recall, failed replacement, fresh generation, clear and loss. |
| Pin parity | Compare all three choices with typed commands on host and guest. Check survey counts, uncertain Auto then explicit retry, static Fixed refusal, invalid Ground, and unchanged XML for equal poses. Chat child overrides do not change the next tool choice. |
| Expiry line | Verify full, half and absent at ticks 0, 600 and 1,200. Test pause, re-equip, temporary and restricted pairs, placement change, changed result and early invalidation. Check that the line alone causes no layout work. |
| Interoperability | Both host and simulated guest. Chat From then handheld child, reverse, clear, invalidate, tracking ends, stale loss, named parent, helper blocks, moving parent and two successive children. Same unchanged poses give identical XML. No host measurement packets. |
| Output routing | Count zero chat lines and zero paste notifications for every tool action, including denial, lost From, timeout, busy and failed copy. Verify a single red error with the reason, its position and expiry, no “See chat”, no stale handoff claim and no duplicate warning. Type commands while equipped. Interleave both origins, delayed replies, reentrant copy and display switches. |
| Automatic pair | Real support survey and identity, cart on floor, crate on truck, explicit hangar wins, subgrid support, tracked base, parts in both roles, extra groups, static child, terrain, uncertainty, mixed, multiple grids and no gravity. Miss the first From and then propose. Check both proposed outlines and the missing-outline refusal. No proposal may grant copy permission. |
| Confirmation | Expiry at both boundaries, held click, duplicate, different hit grid, new support, same reference with changed membership, split or merge, changed tracking, same pair moved, parent selected during flight, cancellation and reordering. No stale XML. |
| Delivery | Failure after installing From, oversized From reply, explicit empty miss, lost From and Clear acknowledgements, demotion and re-promotion, player replacement, queue saturation, malformed or oversized packets, missing drawings, reply after unequip, report races in both orders, reentrancy, clipboard exception, reconnect and unload. Demote for a tick and re-promote with zero retained selections and no intervening commands. |
| Panels | Long identical names, markup, equal-length edits, frame and part warnings, missing local grids, HUD modes, missing font or material, resize, missing glyphs, rapid switches and two presses before any Draw. Hide and restore the HUD between presses. Check 1,199 and 1,200 ticks for temporary and selected results. Ensure no permanent automatic From. |

- **Failure coverage.** Inventory every measurement failure branch,
  including adapter and local errors. Require an explicit code or
  documented `Other` mapping for each. Check the source-to-code mapping
  and captions independently of wording. Exercise every code, context
  variant and fallback on applicable direct and guest paths. Verify
  site coverage against the inventory, including limits, detached
  parts, mixed tracking and converted stations.
- **Clipboard.** Simulate a normal return with no observable change
  and a thrown write. Only the former gets `Sent to clipboard`. Never
  claim verified delivery. The latter gets the red error. Verify that
  stale, restricted and cancelled requests never call the sink.
- **Pending states.** Unequip after sending From. Check silent success,
  a retained old parent on acknowledged failure, timeout, superseding
  Clear and loss before acknowledgement. Check RMB in every pending
  state, both uncertain modes, and cancellation before a delayed copy.
  A valid admin measurement must work despite absent or delayed
  equipment replication. Reject an invalid owner regardless of item.
- **Warnings.** Check automatic and explicit Ground, static children
  and Fixed. Combine a conflict on either grid with a restricted
  result. Verify both displays across unequip without any chat hint.
- **Viewport.** At 1920 × 1080 and 3440 × 1440 (21:9 class) expect
  right edges at x = 1904 and 3424 relative to the camera. Verify
  the 16-pixel inset with a nonzero viewport offset, increased UI
  scale and long bindings. Check no clipping or tag overlap.

Check strip-only, From-only, confirmed, proposed, restricted and
expired states. Verify the strip stays anchored when the details
appear or collapse. No idle Reload hint or diagnostic filler.
A mismatched revision or a missing required panel cannot arm a copy.
Exercise `HudPanel` with measurement rows and a second unrelated set
of sample rows. Verify layout with nonzero viewport offsets, a return
from Options at constant resolution, empty and crowded states, long
literal names, collisions after fitting, reserved rectangles and
insufficient space. Assert that an
unusable layout cannot arm confirmation or leave stale bounds.
Count bounded draw calls, stable layout reuse and idle allocations.

Exercise deliberate regressions in scratch. Include skipping the grant
recheck, accepting held input, allowing an unconfirmed copy, ignoring
the support ID or a pending selection change, reusing a token, leaking
a temporary parent, copying after unequip, leaking tool output to chat
and keeping stale panel text.

Clean build, both schema checks, all units and the two-start Torch
suite on the dev server. Register new game cases in both lists. Retain
hashes, run IDs and matching log excerpts. Exercise real grids and
compare with explicit fixed pins at rest. Measure request sizes,
maximum queue work and selection time. Count idle picks, surveys,
messages, text rebuilds and clipboard writes. Expect zero for each
while idle after initial binding. Check allocations with stable input
and panel state. Distinguish client rendering cost from a fake canvas.
Astra reviews the frozen implementation and evidence independently.

### Stock-client checkpoint

Use disposable worlds when player checks resume. Do not count
Task 1's probe, the retired batch build or a simulated guest as a
production pass. Record which build, mods, access, bindings,
HUD scale and display were used. Seed the clipboard before refusals.

- **Offline creative and hosted local.** Grant and equip. Check model
  and grip in both views, motion, empty hands after unequip, no edits
  or other effects. Select a hangar and measure two children without
  chat. Check `Sent to clipboard` and paste each pin into an editor.
  Verify no tool lines in chat. Unequip immediately after From and
  confirm the selection on return. Check a ground warning and a
  conflicting frame before and after unequip. Miss a grid and
  check the red bottom-centred reason clears after about three seconds.
  Repeat through chat while equipped and compare. Try all three
  placements against one parent. Return to From with one right-click.
  Select a new From through each interface and verify the Auto reset.
  Test clear and named overrides. Check the amber line halfway through
  the preview and at expiry. Verify binding changes while equipped,
  held input, HUD toggles and hidden input. The strip outlasts notifications. At a
  glance the author should be able to name the next action, both
  targets, placement mode and any reason a pin cannot be copied.
- **Temporary parent.** On host and guest confirm the car on a deck
  and crate on a truck, compare with explicit From on the support,
  then select the hangar explicitly. Change support between clicks,
  wait past expiry and cancel via HUD, mode and item changes. Confirm
  each refusal leaves the marker untouched. Inspect Rail Bridge and
  an embedded wagon in both roles. Confirm no duplicate slot advice
  is lost and no XML is copied for a restricted pair.
- **Dedicated stock client.** Check the actual core download, local
  equip recognition, prompt use immediately after equip, server admin
  enforcement and commands. Check all three placement choices,
  copy parity, expiry, silent tool feedback,
  red error placement and reconnect. Run the [non-admin checks](#non-admin-checks)
  below. In Survival record creative tools disabled.
  Check grant, inventory delta, duplicate and full inventory, equip,
  death and respawn. Stop and restore the player server after use.
- **Presentation and privacy.** Check 16:9 and 21:9 ultrawide, daylight,
  fonts, UI scale changes at fixed resolution, overlays including Build Info,
  long names and edge clipping. Check both panels and the unchanged
  timer across display changes. With a second player check observer
  privacy, item transfer, independent choices and visible grip.
  Record unavailable hardware or people as outstanding evidence.

The build is ready for approval when the automated checks, fresh
review and [tool acceptance](2026-12-14-phase-11-authoring-and-settings.md#tool-acceptance)
are accounted for. Report pending player checks separately. A working
chat command alone cannot close the handheld checkpoint.

#### Non-admin checks

Use a stock guest on a dedicated test server. When a second player is
available, keep an admin connected to check privacy and independent
access. Record the build, role, game mode, inventory count and input
device for each pass. Mark unavailable hardware or players as untested.

1. Start a fresh server session. Join as a non-admin with no item.
   Run `/sy tool` as the first command. Expect a private refusal, no
   inventory change and no message on the admin's client. Further
   refusals for this sender are silent in the same server session.
   Reopen G and check search, Character Tools and Character Items.
   The meter must be absent and vanilla tools must remain available.
2. Repeat after transferring a meter to the guest. In Survival disable
   creative tools and verify the inventory count stays at one. With a
   controller, cycle all weapons with D-pad Down. The meter must be
   skipped even when owned. Check the circular block menu separately
   for stray entries. The meter uses the weapon cycle on a controller.
3. Promote without reconnecting. Reopen G, verify the meter appears,
   equip it and assign a shortcut. Verify the controller can select it
   when eligible. Aim at a grid and use `/sy measure from` so both
   panels are visible. Demote while equipped. Both panels must disappear.
   Reopen G and repeat the controller cycle. A connected admin must
   retain access.
4. Try the old shortcut and reconnect while still a non-admin. An
   existing item or shortcut may remain. Neither may restore the HUD
   or allow a grant. After handheld input is connected, try both clicks,
   including a pending copy across demotion. Expect no selection,
   proposal, XML or change to the seeded clipboard.
5. Promote again and reconnect as admin. Check shortcut persistence,
   normal access and a fresh selection. Confirm the guest's earlier
   selection and pending actions have not returned.

## 7. Evidence behind the plan

- Task 1 demonstrated grant, menu visibility, equip recognition,
  held-input handling and Reload binding reads. The temporary model
  and hand pose were unsatisfactory. The equipped hint did not follow
  changes live. Survival creative tools status was unrecorded.
- On 2026-12-17 checked the installed `Sandbox.Game.dll` and the
  current core. `MeasureHud` measures and draws White text.
  `SignalHud` already draws SquareSimple rectangles. `CommandClient`
  reserves viewport-relative alert bounds. Native text measurement
  uses the height-based safe screen scale. The game applies the
  player's UI scale separately when compositing sprites. Verify
  actual presentation in game. The centred 4:3 safe GUI area ends
  well inside a widescreen viewport. Use the camera viewport for
  both the anchor and fitting.
- The installed Windows clipboard helper retries up to ten times
  and swallows `ExternalException`. A normal return cannot establish
  that the pin arrived. Only the stock client's paste verifies it.
- The isolated `..\SY-Phase11-Work\Task12\NativePanelCheck` compile
  covered native font and material checks, text measurement, pixel
  drawing, viewport and pause hook. It passed C# 6 and
  MDK with zero warnings or errors. No panel was rendered.
- The current session registers for BeforeSimulation only. The game
  handles input before detecting a pause and calls `UpdatingStopped`
  on AfterSimulation components. Verify the
  pause guard in a real paused world and while returning to gameplay.
