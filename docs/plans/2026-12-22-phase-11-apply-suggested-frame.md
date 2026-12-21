# Phase 11: apply a suggested definition from the tool

**22 December 2026 · Approved by Hendrik.** Based on `70ce9e6`. Two
fresh Opus reviewers and, on Hendrik's request, Fable read this plan.
Their corrections are included. Follow the
[working agreement](2026-12-15-phase-11-handoff.md#working-agreement).

## Design

When a build's name matches a definition with another pivot or facing,
Measure suggests `as`. Until now only a chat command could apply it.
**Shift + LMB in Measure repeats the pick with the suggested definition.**

| Tool | Suggestion about | Advice line |
| --- | --- | --- |
| Parent mode | the parent | `Axes 90 deg. [Shift + LMB] Use Fence #01` |
| Parent mode | the child | `Axes 90 deg. [RMB] Correct the child` |
| Child mode | the child | `Axes 90 deg. [Shift + LMB] Use Fence #01` |
| Child mode | the parent | `Axes 90 deg. [RMB] Correct the parent` |
| Not in hand | either | `Axes 90 deg. Try /sy measure as`, as today |

- The click applies the suggestion of the mode the tool is in. A child
  uses the placement shown on the strip.
- Aimed at another grid, nothing is copied or changed and the red line
  says `Different grid. Aim at the same one or release Shift.`
- A plain click always measures the live build. Without a definition to
  use in the current mode Shift + LMB stays a normal click. A child's
  suggestion lasts as long as its result, about 20 seconds. Shift + LMB
  starts that time again, so the retry a red line asks for cannot turn
  into a normal click.
- Chat commands and their replies stay as they are.

**Added to the first design, confirmed by Hendrik.** Shift + LMB
also repeats the pick when the result shown already uses a definition
(`As Fence #01`), whether from the tool or from chat. As approved, the
second Shift + LMB would find no suggestion, measure the live build and
copy the uncorrected pin again, for example after nudging the child.

**Replaced rule.** The [Task 12 plan](2026-12-16-phase-11-task-12-authoring-tool.md)
made Shift + LMB the same as a plain click, also while sprinting or with
Shift still down after changing the placement. With a definition on show
such a click now applies it on the same grid and is refused on another.

**Approaches.** Applying the suggestion automatically was rejected: it
comes from the grid's name alone, so a renamed or rebuilt grid could
silently get a wrong pin. Choosing with the wheel, as in Loot, was
rejected because there is only one suggestion.

## 1. Let a pick name the grid it is meant for

Only the server knows which grid a ray hits, so the request carries it.

- `MeasureRequest.Expect` (`long`, 0 for none) is the entity id of the
  suggestion's main grid, `MeasureRole.Reference`. `Valid()` refuses it
  without `Use` and on `Clear`.
- `MeasureWire`: write and read it after `Use`. `Version` becomes 7. Core
  is one mod, so server and guests always run the same version.
- `SelectionService.From`, `Measure` and `Pick` get a last parameter
  `long expect = 0`. `Pick` checks `group.Contains(expect)` after the
  world's pick and before `ResolveForSelection`. `MeasureServer.Execute`
  passes `request.Expect` to both. Otherwise a tracked
  grid would answer with its own, misleading error. Ground's call stays.
  The world reads the build first, so one that is too large or has
  unsupported blocks keeps its own caption. Nothing is copied then either.
- `MeasureFailure.WrongGrid`, placed before `Other`. The error is
  `MeasureError.WrongGrid`, "The definition was chosen for another
  grid.", the caption is the one in the design.

Tests first:

- `MeasureWireTests`: a request with `Use` and `Expect` survives the wire.
  `Expect` without `Use`, or on `Clear`, is invalid. Rename
  `MeasureWireVersionSixCarriesCodeAndExactPrivateDetail` and correct its
  comment and bytes. `MeasureWireRequestHasOneBoundedShape` breaks the
  text by its last byte, which is now part of `Expect`. Move that to
  `Length - 9`.
- `MeasureFailureTests`: the caption. Add `WrongGrid` to
  `NamedMeasurementErrorsKeepTheirCodesAndPrivateDetailsOnTheWire`.
- `LiveFrameTests`, for `From` and `Measure`: the expected grid passes,
  also when the ray hits another grid of its mechanical group. Another
  untracked grid and a tracked one give `WrongGrid`. The parent, its
  generation and its watch stay. One of these goes through
  `MeasureServer`, direct and as a guest.
- In game, `LiveSelectionTest` next to the `named` cart: the cart's own
  `Reference` passes and another grid's id gives `WrongGrid`.

## 2. Send it with Shift + LMB

- `MeasureRole.Definition`: `Check.Hint` for a suggestion, `Key` when the
  source is `LiveOverride`, otherwise null.
- `ToolControls`: a new `Press.Apply`. `Sample` chooses it for a left
  click with Shift when the role of the current mode
  (`Child ? _client.Last?.Measured : _client.From`) has a `Definition`,
  and keeps that role. Every other condition of a pick stays: release
  first, no conflict, `PickSpacing`, `_retireCopies`. `Update` calls
  `MeasureClient.Apply(MeasureAction action, MeasureRole role)` and uses
  the same `_nextPick`. It drops the press when the kept role is no longer
  the role of the current mode, since `Retire` can clear `Last` without a
  new `Revision`. It never falls back to a plain pick.
- `MeasureClient.Apply` calls `Begin` with `Use = role.Definition` and
  `Expect = role.Reference`.
- An applied child pick keeps `Last`, so that a failed attempt can be
  repeated. `Begin` does not clear it and sets `_preview` to
  `_tick + PreviewTicks` before any rejection. That outlasts a reply (600
  ticks) plus an error caption (300), so expiry needs no other rule.
  `Fail` keeps `Last` too, and a failed clipboard write keeps the new
  result. The other two places in `Complete` that clear it, after a
  failed export or when the tool cannot deliver, discard the new result
  as they do now. `Retire` and `Forget` work as before, also while the
  pick is pending. Never set `Last` aside and restore it: the view would
  drop its binding and miss a split of the grid.
- An applied parent pick clears the child's result like any parent pick.

Tests first, in `HandheldTests`, direct and as a guest unless noted:

- Child: a plain click suggests, Shift + LMB copies the same pin as
  the typed `as` command, in Auto, Fixed and Ground. Nothing goes to chat.
- Parent: RMB, then Shift + LMB gives `From.Key` the suggested key and
  returns to child mode.
- The parent's definition is not applied in child mode, nor the child's
  in Parent mode. The click is a normal pick there.
- Another grid, no target, no camera and `StaticChild`: no copy, `From`
  and `Last` as before, the right caption, and a second Shift + LMB on
  the right grid succeeds. Start each with a result about to end. The
  result ends 1,200 ticks after the last attempt.
- A parent's definition on another grid: `From`, its key and its
  generation stay.
- After success a second Shift + LMB copies the corrected pin again, also
  after the child moved. After a typed `as` it repeats the definition with
  the placement on the strip.
- For a child, the next Shift + LMB still applies the definition after a
  timeout, after a clipboard failure, and after a cancel with RMB and a
  second RMB back to child mode, each with a first result about to end.
  After a parent's timeout the parent is
  lost, as today, and the next click is a normal pick.
- While a guest's applied pick is pending: `Retire` of the child and loss
  of the parent each remove the old result for good. `Retire` between the
  press and `Update` drops the press.
- Shift + RMB, then LMB with Shift still down: applies the suggestion with
  the new placement.
- After applying, a plain click measures live again.
- An id that chat cannot quote, `Fence "01"`, works.
- `HandheldShiftCanStayDownThroughPlacementAndPick` passes unchanged.

## 3. Name the control in the panel

- `FrameCheck.Advice(MeasureResult pair = null, bool? child = null)`:
  `child` is the tool's mode, null when it is not in hand. The name is
  `LivePiece.Label(ContentIds.IdOf(Hint))`. The endings in the table follow
  every first part: "Axes", "Pivot", "Lift", "Check the parent" and
  "Check the child". The `[RMB]` ending drops the last two, which would
  say the same twice.
- `MeasurePanel.Populate` takes `bool? child` in place of `needsParent`,
  which is `child == true`. `MeasureLayout` passes
  `equipped ? tool.Child : (bool?)null` and already redraws on both. Two
  tests use the old name, in `HandheldTests` and `MeasurePanelTests`.
- Only the line with a name (a suggestion and `child == (pair != null)`)
  is shortened when it is too long, with `suffix: 5`. The other advice
  lines keep their fit.
- `PreviewLabels` in the world keep today's text. They show it only when
  the panel is hidden.

Tests first, in `LiveFrameTests` and `MeasureLayoutTests`: all rows of
the design's table, the variant "Groups respawn. …" for both roles at
1920 × 1080 and 3440 × 1440, and a 128-character name. The advice changes
with RMB and when the tool is put away. `FitMeasurement` gets a `child`
argument.

## 4. Documents, suite and test package

- Author guide: the paragraph "If the child's lines end with …", the
  mixed chat and tool section and the pasted hangar example. Notes: the
  request field, version 7 and why the server checks the grid. Handoff:
  the Measure controls in *Tool decisions to preserve*, *Live frames*
  ("Only an explicit key applies": Shift + LMB is explicit too) and the
  results. Roadmap: one line.
- Full in-game suite with `fullsuite.sh` on the last code commit.
- Update **SY11 Project Review Local** with `Stage.py`, after checking
  with Hendrik that the world is closed. Leave `SY11 Pin Precision Local` alone.
- Player check: paste Fence #01 and Hangar #01. Correct the parent, then
  the child from the tool alone. Aim at another grid once. Paste a pin.

## Known limit

If the definition cannot measure the build at all, Measure suggests it
anyway and applying it fails with "Can't measure this grid". The chat
command does the same today. This plan leaves it.

If the child's grid splits while a guest's applied pick is on its way and
the server then refuses the pick, the red line can ask for a retry whose
result is already gone. The next Shift + LMB is a normal click and shows
the suggestion again.

## Checks and commits

Write the failing test first. For each rule also break the code on
purpose in a scratch copy with `mutate.py` and see a test fail: the
grid check, its place before the resolve, the mode's role, the repeat
with a definition on show, and each place that keeps or clears `Last`.
Run all unit tests after each task and `quick.py` with the live selection
case after Tasks 1 and 2. Commit each task on its own. A fresh Opus
reviewer reads the result of Tasks 1 to 3 together, because they form one
feature. `mutate.py`, `quick.py` and `fullsuite.sh` are in
`..\SY-Phase11-Work\ProjectReviewFixes`, `Stage.py` in
`..\SY-Phase11-Work\Task16\ProjectReview`.
