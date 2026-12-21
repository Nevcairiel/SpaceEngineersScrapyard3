# Phase 11, Task 14 · Loot controls and feedback

**21 December 2026 · Approved by Hendrik in `16a1a17`.** This amends
[Step 4](2026-12-20-phase-11-task-14-loot-authoring.md#4-integrate-the-meter-chat-and-hud).
The final code landed in `e5a156a`. Hendrik confirmed the
[offline retest](2026-12-21-phase-11-handoff-archive.md#task-14-offline-retest)
passed. See the [author guide](../Content-XML.md#check-loot-rules)
for the resulting workflow.

## What the author sees

Keep the same three rows as Measure and Ground. Leave the tool name and
remappable Reload hint in the header. Put the mode and a short explanation
on the second row, then the mouse bindings together on the third.

| Mode | Explanation | Controls |
| --- | --- | --- |
| Inspect | Copy block selector XML | [LMB] Copy   [RMB] Preview |
| Preview | Show inventory matches | [LMB] Scan   [RMB] Overlaps   [Wheel] Rules |
| Overlaps | Show multiple matches | [LMB] Scan   [RMB] Inspect   [Wheel] Rules |

Inspect copies one validated `<Block ... />` element for a loot rule.
Show the aimed definition and clipboard status in the HUD. Preserve
the sentinel, focus, access, identity and clipboard ownership checks.

**Wildcard decision, 21 December.** This supersedes the 20 December
chat requirement for handheld Inspect. An empty subtype still produces
a type-only selector. Show **Matches every subtype of this type** on
the HUD, outside the XML, even on clipboard failure. Keep the warning
until the next Loot action, mode change or leaving Loot. A temporary
loss of focus while pasting must let the author return to the warning.
Typed Inspect still reports the outcome and any warning in private chat.

### Choose rules without chat

- Tracked spawns use their effective rules automatically. A wheel
  choice cannot override them. An explicitly conflicting typed key
  still fails. Inspect never requires a set and ignores the wheel.
- In Preview and Overlaps, scroll to choose a set for a paste, then
  left-click to scan. Show **Loot rules**, the qualified key and its
  position and count below the strip. Only after the server reports
  that an untracked build needs a choice, show **Scroll to choose
  rules, then scan**. If the wheel is blocked or a gamepad was last
  used, hide the wheel binding and give the appropriate typed command
  instead, such as `/sy loot preview <rules>`.
- **First notch after a valid paste scan.** Reopen the picker on the
  scan’s actual key in either direction, including after a typed scan.
  This is an explicit choice for the next build. For example, scan A
  with BasicLoot, aim at B, scroll once and click to use BasicLoot on
  B. A click alone never carries A’s key to B. Further notches step
  through the list. **Amended after review, 21 December.** The wheel
  still starts at the last paste scan’s key once that scan is gone, for
  example after an edit. Tracked scans do not change it. Explicit Clear,
  reset, disconnect, demotion, identity change or unload forgets it.
  Without one, start at the first key for wheel up or the last for
  wheel down. Wrap both ways. A single
  set is selectable. Explain an empty list.
- While visible, the picker hides the previous result and markers.
  Browsing never scans, writes the clipboard or resets hidden time.
  In spectator mode the picker can be suspended while the old scan
  is visible. Keep that result alive and check marker replication
  normally. Restore the pending choice on return. Preview → Overlaps
  keeps the choice. Passing through Inspect cancels it. Returning
  to a results mode restores only a still-valid scan. Without a
  pending choice, switching filters remains local.

### Choice and scan lifetimes

- A successful handheld scan consumes the choice, even when a tracked
  hit used its own rules. Show the actual server key. Further clicks
  reuse a paste key only through the existing live group and connection
  checks. On a missed aim, refusal, send failure or scan timeout, keep
  the visible choice for retry while the author remains authorized.
- Cancel browsing and discard its replies on Inspect, a tool switch,
  unequip or a typed Loot action. Typing, pausing, a failed frame or
  a binding change only disarms input and resets partial notches.
  Do not treat every `LeaveTool()` call as unequip. Explicit Clear,
  reset, disconnect, demotion, identity change or unload retires both
  browsing and scan state, including pending replies and feedback.
- Drawing the actual result keeps it alive. Clear after 3,600 consecutive
  simulation updates hidden. A picker, hint or confirmation alone
  cannot renew it. The original 1,200 updates now guard lost contact.
  A block edit, server invalidation, contact timeout or hidden expiry
  retires only that scan. Preserve a new choice and any browse request
  in flight. Separate internal watch cleanup from explicit Clear, also
  when cleaning up a timed-out scan. Keep hidden expiry silent.

## Implementation

Start each change with failing tests. Keep the direct and guest paths
under the same rules.

### Input and drawing

Use existing wheel samples and conflict guards. Accumulate fractional
notches. The first whole notch opens the picker. With a remembered
paste key this requests zero steps from it. Apply the remaining signed
steps in order, even within that first batch. Discard conflicting
batches in either order. Reset partial input on focus, mode, binding,
unit or wheel discontinuity. Ignore scrolling during Inspect, typing,
pause, native paste, held buttons, Reload, modifiers, blocked input
and pending scans. Never replay it later. Preserve Ground wheel handling.

A successfully drawn strip permits wheel, right-click and Reload under
normal input guards. Browsing alone never sets `Busy` or `Waiting`.
Keep the last drawn key as a label while waiting. After 15 updates
show **Loading...** without flashing a bar. Require a fresh left-click
after the final key and position have been drawn successfully. Recheck
the same selection when consuming the click. Discard early clicks,
including when a reply arrives between frames, more steps are queued
or the picker cannot fit. Never fall through to a default scan.

### Private browsing

1. Index the server’s loaded qualified keys once in ordinal order.
   Authenticate the owner and connection and check access before
   sending. Require the same selection service as an aimed action.
   On failed startup or an unreadable tracking table, refuse browsing
   with **Selection unavailable** on the HUD before returning any key.
   Keep Clear available.
2. Use independent private Loot browse messages and serials. Keep
   browsing separate from picks, watches, clipboard work and scan
   budgets. Use a starting key and signed steps with safe
   wraparound. Return one key, position and total. Keep the 4,096-byte
   packet bound. Skip keys too large to browse or submit, report
   omissions and handle zero usable keys. Reject malformed, oversized,
   wrong-direction, replayed and stale traffic.
3. Allow one outstanding request per client. Combine further steps
   while waiting or pacing. Use a four-update server window
   per peer and at least six updates between client sends, including
   synchronous host replies. Keep pacing across cancellation. Reject
   excess requests without queuing work. Send at most one **Scrolling
   too fast** notice per peer per 30 server updates. Time out each unanswered
   request after 180 simulation updates from dispatch, including a
   throttled request. Further scrolling never extends that deadline.
4. On failed send, browse refusal or timeout, retire the request,
   discard queued steps and explain the failure in the HUD. Restore
   the last successfully displayed choice from this browsing session
   and require a redraw before a fresh click. With no such choice,
   exit browsing and restore only a still-valid result. Never restore
   a choice after cancellation or access loss.
5. Send the exact chosen key as a distinct paste-only preference on
   a fresh handheld pick. Resolve tracking on the server before using
   it. Validate the loaded key and all preview limits. Preserve typed
   lookup, including unique short names. Distinguish a missing paste
   choice from other errors so only handheld requests get wheel guidance.

### Feedback

Use the shared panel placement for Measure, Loot and Ground. Putting
the meter away hides the strip and keeps the result panel anchored.
Show **Inspecting...** or **Scanning...** for handheld requests and
**Waiting for command...** for typed requests. A fast reply can
finish before the status is visible.

Record the source before dispatch, including synchronous delivery.
Keep each pending request’s source separate from the retained scan’s
source. Route handheld errors, confirmations, refusals, timeouts and
watch loss to the Loot HUD. Keep typed feedback in private chat.
Never redirect a late reply based on the active mode. Reject stale
replies. Show a successful scan directly. Show extra match counts on
handheld previews. Reserve the full private reading and its chat hint
for typed previews.

Use Measure’s 180-update confirmation and 300-update error durations.
The wildcard warning has its own lifetime above. Keep feedback below
the picker or details. Include feedback and picker state in layout
caching. Wrap important warnings, shorten only display names and keep
an unambiguous index for long keys. Reserve drawn bounds against
markers and alerts. Clear obsolete feedback on replacement, leaving
Loot or access loss. A retired scan cannot overwrite newer feedback.

## Acceptance

These are the planned checks. The [evidence](2026-12-21-phase-11-handoff-archive.md#task-14-evidence)
records automated results separately from the overall offline pass.
The [independent guest and slow server checks](2026-12-15-phase-11-handoff.md#open-player-checks)
remain open. The final code was approved before the offline pass
was reported. Documentation has its own approval step.

- **Picking.** Cover zero, one and several sets, identical short
  names, multibyte and oversized keys, both wheel directions, wrap
  and multiple notches in the opening batch. Reuse a set on another
  paste with one notch, change sets with the next, then cancel via
  Inspect. Test automatic tracked rules, conflicting typed keys,
  consumption on both successes and retry after failures.
- **Timing and access.** Test immediate host replies, delayed guests,
  fast scrolling, pacing boundaries, throttling, send failure, timeout,
  redraw after rollback, reordered replies and reconnection. Check
  panel fit failures and clicks between reply and draw. Verify no
  keys on unavailable selection or lost access. Exercise server
  invalidation, lost contact and hidden expiry with a confirmed
  choice and again with a browse reply in flight. Test return just
  before expiry and explicit Clear.
- **Input.** Test both orders of conflicting input, partial notches,
  pause, typing, Inspect, pending scans and native paste. Check that
  no discarded input runs on resume. Verify choice persistence on
  temporary interruption and cancellation on a real switch or unequip.
  Check wheel guidance after a refused paste click on host and guest,
  including blocked wheel and gamepad hints.
- **HUD.** At 1920 × 1080 and 3440 × 1440 check all three rows, stable
  height across Reload, aligned totals, eight rule rows, long names,
  four or more aimed matches, warnings and feedback. Confirm the
  wildcard survives more than 300 updates and switching applications
  to paste, then clears on the next action. Check typed and handheld
  operations alongside each other’s retained results. Verify zero
  handheld chat for success, misses, wildcard, failed clipboard,
  delivery failure and invalidation.
- **Regression checks.** In scratch, deliberately accept a stale
  choice, override a tracked set, misroute feedback, cancel a newer
  browse on internal release and send handheld scan text to chat.
  Each must fail a test. Preserve inventories, loot rolls, queues,
  Measure selections, Ground drafts and clipboard ownership.
- Run schema, unit and isolated two-start game checks. Use both sets
  from the existing example and overlap fixture in a fresh disposable
  offline copy. Check wheel-only selection, cancellation, Inspect,
  clipboard retry, alignment, invalidation and timing. Leave independent
  guest checks for phase closeout. No Workshop or example changes.
