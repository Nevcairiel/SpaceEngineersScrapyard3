# Phase 11: say when a selected grid is out of range

**22 December 2026 · Approved by Hendrik after reviews by Opus and Fable.
Requested after the first [dedicated run](2026-12-21-phase-11-task-16-acceptance.md#dedicated-walkthrough-with-one-account).**
Based on the code of `ebac8d9`. Follow the
[working agreement](2026-12-15-phase-11-handoff.md#working-agreement).

## Problem

On a dedicated server a client only has the grids within the sync distance,
3 km in the test world. Hendrik flew past that with a parent, a Ground trial
and a Loot result, and saw two faults:

- **Ground takes a grid out of range for a moved one.** `GroundDraft` has one
  state for a view that is no longer valid. The panel says "Moved or stale ·
  refresh", and the wheel answers "Wait for the grid to stop or select it
  again." Nothing can be copied in this state, so no wrong offset gets out.
- **Measure draws "preview unavailable" near the middle of the screen.** With
  the panel open, `PreviewLayout.DrawDetails` still uses the text column from
  before the panel existed. It starts at 55% of the screen width.

Hendrik asked for both fixes and for a check of all other status texts.

## Where status texts are drawn

Read in the code, for every call that draws text or shows a message:

| Text | Place | Change |
| --- | --- | --- |
| Measure: "preview unavailable" | Old text column | Into the panel |
| Measure: "Footprint override", "Moving snapshot" | Old text column | Into the panel |
| Measure: all details, if the panel does not fit the window | Old text column | It says "outline hidden" too. There is no panel then |
| Measure: a role without outline data | Nowhere for the tool, chat for a typed command | New line in the panel |
| Tool actions: errors, "Sent to clipboard", progress, "Waiting for command..." | Strip and panel | None |
| Loot: "Markers unavailable · check replication" | Panel | None |
| Loot: lost results | Panel for a tool scan, chat for a typed one | None |
| Replies to typed commands | Chat | None |
| "Sent to clipboard. Paste to verify." | Game notification, only after a typed command | None |
| "SY error · See chat", "SY warning · See chat" | Lower middle, only for a chat line | None |
| `[P] Parent`, `[M] Measured`, Low, High, Grid, Terrain, Small grid, signal names | At the object | None. They are labels |

A lost Loot result stays silent if another tool is active, in Inspect, or
after the HUD was hidden for a minute. That is intended and stays.

## Design

**Measure.** Each role gets at most one more line in the panel, right below
its name:

- "Outline hidden · out of range or gone" while this client cannot place the
  outline. The server watches only the parent, so a measured child that was
  deleted looks the same to the client as one out of range. A host reads the
  same line, where only "gone" applies.
- "Outline unavailable" if the role has no outline data. This happens after
  the parent's grids changed on this client, or if an outline was too large
  to send.
- Otherwise "Footprint override", "Moving snapshot" or both, joined by " · ".

The line is amber and optional, so it never makes the panel fail. The panel
holds 13 rows instead of 8: 8 required, the two new lines, two "Reference"
rows and the offset. Within a role the new line comes before "Reference"
and so wins when height is short. A parent's "Reference" still comes before
the child's line. More rows also bring back a "Reference" or offset that a
crowded panel leaves out today.

`MeasureView` returns the state of each role: shown, hidden or no data. No
data comes from the role itself, as the view is not active then. For the rest
it prepares the outline as `Draw` does. A role with data whose view is not
active yet, between a reply and the next update, gives no line. `ToolHud`
passes the states to `MeasureLayout`, which adds them to the values that
rebuild the panel. `ToolHud.Draw` runs right before the outlines are drawn,
so both agree in one frame.

With the panel open, `DrawDetails` draws nothing. The projected tags no longer
keep room for these lines, neither in the old column nor below the panel, so a
tag can show left of the panel. They still avoid the strip, the panel, the
alert and each other.

**Ground.** `GroundClient.OutOfRange` is true if all of this holds:

- The player is a guest. A host has every grid, so there a missing one is gone.
- The trial needs a refresh.
- One of the selected grids is not present on this client. `IGroundReader`
  gets a presence check for it, as `Read` also fails for disabled physics or
  a changed wheel. Those two keep the old wording.

It is worked out when asked for, so no state can go stale. `GroundLayout`
adds it to the values that rebuild the strip and the panel. If the grid was
deleted, the server's notice ends the trial shortly after, as today.

| Place | Moved, as before | Out of range |
| --- | --- | --- |
| Panel | Moved or stale · refresh | Out of range · return to refresh |
| Wheel, Shift-click, Refresh, `/sy ground copy` | Wait for the grid to stop or select it again. | Grid out of range. Return to it or clear the trial. |
| Typed request interrupted, in chat | Grid moved. Wait for it to stop, then use /sy ground copy to refresh. | Grid out of range or gone. If it is still there, return and use /sy ground copy. |
| Strip: Refresh, wheel, and the Raise and Lower row with Shift held. Clear stays active | Active colour | Disabled colour |

The trial and its draft stay. Back in range the old wording returns, and a
click refreshes on the server as it does today. It does not refresh by itself:
a refresh needs a review before the next copy, so it should be a choice. If a
request was under way when the grid left, a second click can be needed. That
is so today and stays.

**Not changed.** The protocol, the server, clipboard rules, Loot, and what a
click may do. Loot keeps "Markers unavailable · check replication". A click on
the grey Refresh in the very frame the grid returns still refreshes. That is
harmless, as a refresh never writes.

## Files

- `Engine/Authoring/MeasureView.cs`, `PreviewLayout.cs`, `MeasurePanel.cs`,
  `MeasureLayout.cs`
- `Engine/Authoring/GroundMotion.cs` (`IGroundReader`), `GroundDraft.cs`,
  `GroundClient.cs`, `GroundLayout.cs`
- `Game/Authoring/GroundReader.cs`, `ToolHud.cs`, `Game/ScrapyardSession.cs`
- Tests in `projects/ScrapyardUnitTests/Authoring`: `MeasureViewTests`,
  `MeasureLayoutTests`, `MeasurePanelTests`, `GroundLayoutTests`,
  `GroundDraftTests`, `GroundDeliveryTests`. The test helpers with 8 rows
  take the panel's own constant

## Tests

Write them first and see them fail on the present code.

1. **Measure panel.** Parent hidden, child hidden, both and none, and a role
   without outline data: the line is under the right role and goes when the
   grid returns, on one layout object. A deleted child reads "out of range or
   gone". Footprint override and moving, each alone and together. Hidden
   replaces both. A new parent drawn before the next update gives no line.
2. **Nothing outside.** With a panel, `MeasureView.Draw` writes no text except
   the two tags, for each of these states, at 1280 × 720, 1920 × 1080 and
   3440 × 1440. For each cause of a missing outline (no binding, no world
   matrix, no valid position) the state is "hidden" exactly when no line of
   that role is drawn. Asking for the state does not change what `Draw` does.
3. **Fullest panel.** Both roles with all warnings, the new lines, "Reference"
   and the offset: all 13 rows show at the sizes the present tests use. With
   less height, a role's "Reference" goes before its new line.
4. **Tags.** The reserved room below the panel is gone. A tag still never
   covers the strip, the panel or the alert. At 3440 × 1440 one shows just
   left of the panel.
5. **Ground as guest.** A lost grid gives the new panel line, strip colour and
   error, for the wheel, Shift-click, a Refresh click and typed copy. No
   request is sent and the clipboard stays. One layout object is used from
   before the grid leaves until after it returned. Then the old wording is
   back and one click refreshes. One missing member of a group is enough,
   also while the others are back.
6. **Ground, old wording kept.** A grid that moved, disabled physics, a
   removed wheel, and a missing grid on a host. A grid deleted during a typed
   copy reads "out of range or gone" for a guest, and the trial ends with the
   server's notice.
7. **Deliberate breaks.** Let the column draw again, let `OutOfRange` always
   be false, take it out of the Ground rebuild, and take the role states out
   of the Measure rebuild. Each must fail a test.

Then all unit tests, and the full in-game suite once the player server is
stopped. The suite draws nothing, so it only shows that nothing else broke.

## Player check

- **Offline:** select a slowly moving build as parent. "Moving snapshot" is in
  the panel, with nothing in the middle of the screen. The example content has
  no footprint override, so only the tests cover that line.
- **Offline:** measure a child and cut it within 20 seconds, before the result
  runs out. Its line says "Outline hidden · out of range or gone".
- **Dedicated, new core:** set up the hangar, the silo and the crane as in run
  1, steps 5 to 8, and fly more than 3 km away.
  - Measure: the parent's line is in the panel, nothing is in the middle of
    the screen.
  - Ground: "Out of range · return to refresh", grey Refresh. Wheel,
    Shift-click and `/sy ground copy` give the new message and the marker stays
    in the clipboard.
  - Back at the silo, one click refreshes the trial.
- **Run 6, demote and promote, on the new core.** It checks that strip, panel
  and outlines go, and this plan changes how they are drawn.

This needs Hendrik's approval for one more upload to the Unlisted test item.
Runs 2 to 5, 7 and 8 do not depend on the change and continue on the present
core.

## Documents

`Content-XML.md` gets a sentence on both messages, the Implementation Notes
the evidence, and the handoff the new candidate.
