# Scrapyard handoff — Phase 11

**17 December 2026 · Task 12 step 2 is committed.** The approved
[SY Authoring Tool plan](2026-12-16-phase-11-task-12-authoring-tool.md)
landed in `74d4a38`. Step 1 landed in `88ff30f` with the item, admin
grant and native panels. Step 2 landed in `ee3ef85`. The meter shares
From, measurement and clipboard operations with chat. Temporary pairs
are still open for step 3.

## Next steps

1. **Reuse `SY11 Motion Local` for tool testing.** Hendrik wants one client
   save. Refresh the staged `SY11MotionCore` files between sessions, keeping
   `SY11MotionExample` and the world intact. The test world is offline Creative
   with autosave off. Restart the client for changed textures if needed.
   Leave the earlier test saves alone.
2. Follow the [build order](2026-12-16-phase-11-task-12-authoring-tool.md#6-build-and-verify-in-order).
   Add temporary pairs when Hendrik asks to start step 3. Keep both
   probes separate. Use the
   [stock-client checklist](2026-12-16-phase-11-task-12-authoring-tool.md#stock-client-checkpoint)
   for the complete handheld workflow.

### Step 2 decisions and checks

- With the meter equipped, use LMB to select a parent and again to
  measure each child. RMB switches between From and Measure. With a
  confirmed parent in Measure, Shift + RMB cycles Auto, Fixed and
  Ground. A new From through either input resets placement to Auto.
  Until step 3, Measure without a parent directs the author to From.
- Hendrik tried build 09 and asked for stable button positions and
  explicit headings. He confirmed build 10 worked. Keep
  `From · Select Parent Grid` and `Measure Child Grid` on line one and
  the mouse actions on line two. The placement at the right describes
  the next click. The details panel shows the last actual placement.
  Keep chat visible. Typing blocks new clicks and lets a valid guest
  reply finish. A clipboard handoff is not a verified paste.
- Build 11 addresses the four Astra findings on build 10. A delayed
  child reply can finish in chat. Frame corrections and group warnings
  remain visible, including with a long embedded owner after unequip.
  Record installed parents before reply validation so a one-tick
  demotion also revokes a parent whose reply exceeded the limit.
- Build 12 keeps the distinguishing (1) and (2) markers at the end of
  same-named grids with combined warnings and a named override. Astra
  cleared the fixes.
- Build 13 addresses Fable's four findings. Shift can stay down
  for the pick after changing placement. Ctrl, Alt and simultaneous
  button presses still block picks. An invalid child reply now asks
  for a fresh From. When the meter is away, both roles draw their
  detail text before the projected tags use the remaining space.
  The host runs client and server measurement updates under separate
  guards. The Torch case injects a host focus failure and checks that
  a queued guest From completes in the same tick. Astra cleared all
  four fixes and verified the two-start evidence.
- Build 14 collects the measurement failures in `MeasureFailure.cs`.
  Use a named `MeasureError` for its code and private explanation.
  The HUD uses only the code, selection state and local action. The
  `MeasureDetail` strings cover lower-level diagnostics where context
  determines the code. Keep successful placement reasons and ordinary
  guidance separate. Missing and oversized groups, empty grids and
  block limits get distinct explanations.
- Build 15 addresses the three findings from Fable's recheck. If a
  child measurement loses From, chat keeps the reason and includes
  `/sy measure from` once, even on a clipped line. Access and availability
  errors keep their own advice. A focus exception cannot stall the
  600-tick timeout, the 1,200-tick preview expiry or a typed loss notice.
  The client invalidates the parent before checking tool visibility.
- The test mod is staged at build 15. The stock-client observation
  applies to build 10. Keep dedicated, Survival, controller, non-admin,
  verified paste and two-player checks open.
- Keep measurement wire version 6. Hendrik chose to send the same
  failure byte and bounded UTF-8 detail for fixed and dynamic errors.
  The high bit of the failure byte marks an explicit empty From miss.
  Extend version 6 for the planned proposal, confirmation and
  cancellation actions.
  Do not treat zero generation, timeout, lost selection or a malformed
  reply as proof of absence. A fresh From or acknowledged clear can
  recover an uncertain selection.
- Build 15 evidence under `..\SY-Phase11-Work\Task12` includes
  `Review15`, `Meter-15`, `Suite-20261217-144741`, `Mutate-Review15`
  and `FailureInventory15.md`. The build, schemas, 3,996 units and
  45 Torch cases passed. The reports record `13:48:13.7918065Z` and
  `13:51:32.4558388Z` on 17 December. Nine new cases reproduced the
  chat and focus defects on build 14. Tests now check all 53 named
  errors through the wire, all captions and conditional remedies.
  Tests caught all 78 catalogue regressions from Fable's review and
  six more client regressions. All 472 authoring cases passed after
  restoration. Astra cleared the three fixes and verified the logs.
  Six additional reviewer cases passed in scratch, covering interrupted
  picks, hidden or changed tools, repeated losses and late replies.
- Build 14 evidence is in `Review14`, `Meter-14`, `Suite-20261217-140755`
  and `Mutate-Review14` under `..\SY-Phase11-Work\Task12`. The build,
  both schemas, 3,973 units and 45 Torch cases passed. The reports
  record `13:08:53.8324848Z` and `13:12:13.5581906Z` on 17 December.
  Both wire fixtures match the exact version 6 bytes, including a
  non-ASCII owner. Each of the 11 deliberate regressions failed its
  targeted test. All 449 authoring cases passed after restoration.
  Astra cleared the catalogue and wire checks. Two additional tests
  keep access and availability alerts when a child reply loses From.
  Both caught their deliberate regressions. All 3,975 units passed
  with the same runtime and game tests. See `Extra14` and
  `Mutate-ExtraReview14`. See `FailureInventory14.md` for code assignments.
- Build 13 evidence under `..\SY-Phase11-Work\Task12` includes
  `Review13`, `Meter-13`, `Suite-20261217-133757` and `Mutate-Review13`.
  The build, schemas, 3,969 units and 45 Torch cases passed. The two
  reports record `12:38:53.8797173Z` and `12:42:25.3132053Z` on 17 December.
  The usual Steam metadata HTTP 400 on both local-mod starts did not
  prevent loading or running the tests.
  Both direct host and simulated guest matched the expected XML on
  real grids for Auto, Fixed and Ground without tool chat or paste
  notifications. The live selection case used an injected camera,
  controls and clipboard. The 144-terminal case took 0.893 ms median
  and 1.176 ms maximum over ten picks. All 17 new deliberate regressions
  failed their targeted checks. The restored code passed 265 focused
  tests. Build 12's earlier 16 mutations remain in `Mutate-Review12`.
- `FailureInventory13.md`, `Widths11.txt` and `Perf13/Result.txt` record
  failure mapping, font estimates and a simulated idle check. Over
  10,000 ticks after warmup the latter allocated zero bytes on the
  calling thread with fake focus and text metrics. It did no new picks,
  surveys, sends, copies, preview text measurements or refits. Measure
  real rendering separately.

### Step 1 decisions

- Creative admins can equip through G without `/sy tool`. The command
  adds a physical item. Keep access independent of inventory. Hendrik
  wants the panels visible while typing in chat. Chat still owns input.
- The inert `HandToolBase` uses `myobjectbuilder_welder` as its subtype to
  select the astronaut's one-handed movement clips. The toolbar strips the
  mixed-case builder prefix even inside a subtype. Keep this one lower-case.
  The original data pose alone left moving fingers loose and the original
  animation-only variant lost the tool in first person.
- Rebuild the meter, maps and inventory icon with
  [Build.ps1](../../tools/AuthoringTool/Build.ps1). The rear scale is fixed
  artwork. Keep the colour mask transparent on the visible surfaces.
  Hendrik confirmed the position on build 03, colours on 05 and revised
  appearance on 06. He confirmed that chat keeps the panels on 07.
  `..\SY-Phase11-Work\Task12` holds the staged builds,
  checks and server logs.
- On build 08 Hendrik confirmed that a second `/sy tool` refuses the
  duplicate and both the item and shortcut survive a save and reload in
  `SY11 Motion Local`. The client log and saved inventory and toolbar
  records agree. See `Client08.txt`. This world now has the tool already.
- Keep the physical definition public on the dedicated server and during
  world load. Each client hides it for non-admins while playing. The
  game calls `LoadData()` before restoring toolbars, but the first update
  is too late to make a hidden definition visible for that step. Keep
  server access checks independent of menu visibility. The controller
  block radial menu uses cube block variants. The D-pad tool switcher
  filters physical items on refresh. Check the meter in its weapon cycle
  (D-pad Down) when testing role changes with a controller.
- Each restricted role gets an owner line. A shared measure-only warning
  gives the remedy. Preserve warnings before offsets and extra reference
  lines. The long Rail Bridge and Outpost examples fit with the installed
  White font metrics at 1080p and 1440p. See `Widths08.txt`.
- `Meter-08` matches `Suite-20261217-121335` across 217 runtime files.
  The clean build, both schema checks, 3,895 units and 45 Torch cases
  passed. The two reports record `11:14:29.0457182Z` and `11:17:49.4421180Z`
  on 17 December. Seven deliberate regressions failed targeted tests
  and all 28 focused tests passed after restoration. Three additional
  non-admin grant cases brought the final unit count to 3,898. See
  `NonAdmin08`. Runtime files and the in-game tests were unchanged.
- Run the [non-admin checks](2026-12-16-phase-11-task-12-authoring-tool.md#non-admin-checks)
  on the dedicated player server. These cover visitors with and without
  the item, G search and categories, the controller weapon cycle, live
  role changes, old shortcuts, reconnect and privacy. The Survival grant
  and guest presentation still need a stock client. The Workshop test
  items are unchanged.

### Tool decisions to preserve

- Use one reusable native `HudPanel` for a compact tool strip and a
  separate details panel at the upper right of the camera viewport.
  Keep Text HUD API out of the dependencies. From persists while valid.
  The amber line tracks the existing 1,200-tick Measured lifetime.
- Left-click acts. Right-click switches From and Measure. With From set,
  Shift + right-click in Measure cycles Auto, Fixed and Ground. A new
  From resets placement to Auto. Hide Reload until there is another tool.
- A selected From always wins. Only a confirmed empty selection allows
  the handheld to propose a unique supporting grid. Outline both grids.
  A second press rechecks the pair before sending one eligible fixed pin.
  The server owns proposal identity, session and access checks. The
  client checks equip state. A sent From can finish silently after unequip.
- Share measurement, previews and clipboard permission with chat.
  Handheld results stay on the panels, including frame and Ground warnings.
  Show actionable failures in the bottom-centred red alert. Typed commands
  still reply privately. Say `Sent to clipboard`. Only a paste proves delivery.

## Tested baseline

[Task 11 single measurements](../Scrapyard-Implementation-Notes.md#task-11-single-measurements-with-helper-blocks)
landed in `66ce655` (code and tests) and `8d15676` (documentation).
Batch mode was retired. Skip the prototype in `SY11 Batch Local` and
the traced build in `SY11 Wheel Local`. Use `SY11 Motion Local` for Task 12.

Evidence lives outside the checkout under `..\SY-Phase11-Work`.
`Task11\Single3` matches `Task11\Suite-20261216-234517` across 205 runtime
and 248 other files. The clean build, both schema checks, 3,863 unit
tests and 45 Torch cases (39 + 6) passed. All 14 deliberate regressions
failed their targeted tests and all 184 selection tests passed after
restoration. The [implementation notes](../Scrapyard-Implementation-Notes.md)
hold earlier results, including the completed [Task 10 checkpoint](../Scrapyard-Implementation-Notes.md#task-10-milestone-review).

Both Torch servers are stopped. The player configuration was restored.
The last verified Unlisted core `3856055120` is `Feedback-03` (203 files,
manifest `7463937AA420…`). It predates Tasks 10b and 11. The example
`3856055153` and probe `3855806580` were unchanged.

## Open player checks

- **Deferred by Hendrik.** Check the Task 11 From suggestion, hangar pivot,
  virtual helper removal and a real single-pin paste on a current build.
  Leave the retired batch checklist closed.
- **Next client session.** Try a second resolution and UI scale beyond
  3440 × 1440 at scale 1. Check alert visibility after loading, during
  spawn and measurement, and on an observable clipboard failure. Measure
  real rendering cost. At 200 m the old outline nearly vanished.
- **Picking and access.** Pick from a cockpit and a camera block. Record
  view, grid, optional cell, reference, reason and paste. Restore the prior
  debug setting after tracing. Test live demotion and promotion. Only a
  non-admin rejoin after restart has been verified for loss of access.
- **When two players are available.** Check privacy, independent online
  host and guest selections, discovery and respawn. Live EOS and
  multi-user load remain open. See [signals](../Scrapyard-Implementation-Notes.md#phase-11-task-5-live-signals)
  for light HUD and third-person gaps and [diagnostics](../Scrapyard-Implementation-Notes.md#phase-11-task-6-diagnostics-and-logging)
  for issue wording and placement traces. Review remaining checks at
  [closeout](2026-12-14-phase-11-authoring-and-settings.md#task-16--stock-client-acceptance-and-closeout).

## Working agreement

Follow [CLAUDE.md](../../CLAUDE.md). Codex implements. Hendrik has given
[standing approval](../../AGENTS.md) to start a fresh Astra reviewer for
each plan, result, recheck and phase review without asking again.
Reviewers work in scratch copies without running the game
or publishing. Ask Hendrik one decision at a time with a recommendation.
Obtain approval for the reviewed plan and commit it before implementation.
After testing and independent result review, obtain separate approval for
the code and documentation commits. Use `master`, code first, no attribution
lines. A question about committing does not grant approval.
Keep unrelated changes separate. Aim for a 50-character subject, at
most 72, without a trailing full stop. Leave a blank line and wrap
the body at 72 characters. Push only on request.

Keep pure C# 6 logic in `Engine`, game calls in `Game` and line endings LF.
Verify APIs against installed assemblies. Distinguish source readings,
automated results and player observations. Keep reflection out of mod
scripts. Engine imports are limited to `System`, `VRageMath` and
`Scrapyard.Engine` namespaces. Leave `Reference Addons` and personal
saves alone. Get approval for changes to example content.
Reviews should compare behaviour to the previous build where relevant
and try deliberate regressions outside the checkout. At phase closeout
review the whole phase and refresh the design, notes, roadmap and handoff.

## Evidence and player testing

- **Automated suite.** Use `powershell -File tools/Run-Tests.ps1 -TimeoutSeconds 590`
  only on `SY-Torch-DevServer`. It replaces `SYTest`. Isolate storage
  and logs. Register cases in `GameTestList` and [InGameCases.txt](../../tools/InGameCases.txt).
  Freeze sources during the run. Use the freshly built x64 test DLL.
  Project-level `--no-build` can select a stale assembly.
- **Evidence.** Keep `RESULT: passed`, both `ScrapyardTestResults.txt`
  reports with run IDs and matching timestamped Keen excerpts. Check
  both logs. Expect `NEXT` after the first save and `DONE` after reload.
  The forced stop leaves graceful unload untested. Use a private log
  sink for expected failures and assert by cluster ID. See the [runner notes](../Scrapyard-Implementation-Notes.md#running-the-tests).
- **Player server.** Run `SY-Torch-Player` separately, without `-testplugin`.
  Never run both servers together. Verify the loopback bind before
  removing the temporary password. Confirm `127.0.0.1:27017`, mod load
  and effective admin after each start. Autosaves can lose promotion.
  Give Hendrik the address and password requirement together. Prefer
  no password on loopback. Keep Steam IDs private. After disconnect and
  save completion, stop the server and verify the restored configuration.
- **Workshop.** Follow the [upload procedure](2026-12-13-phase-10-signals.md#workshop-access)
  and [test item registry](../../tools/WorkshopTestItems.json). Verify
  staged files and obtain approval for each exact package and target.
  Check downloaded hashes on both sides. Test items may retain tested builds.

## Code and game constraints

- **Selection.** Hosts call directly online and offline. Guests send a
  camera ray. A definite grid hit suffices for measurement. Block tools
  require the cell. Chat requires explicit From. [Tracked pieces](../Scrapyard-Implementation-Notes.md#phase-11-task-8a-static-measurement-references)
  prefer a static measurement reference. Embedded groups in either role
  give `MeasuredOnly` and owner advice. Only `Exportable` can yield XML.
- **Live frames.** A name can suggest `as`. Only an explicit key applies
  the definition. Read orientation before virtual removal, measure bounds
  after it and survey the original blocks. See the [author guide](../Content-XML.md#measure-an-original-build).
  Preserve From and clipboard on inconclusive support. Static children
  require Ground. Fixed preserves pose. Ground keeps horizontal offset
  and yaw and recomputes pitch and roll.
- **Task 13.** Separate [observed support](../Scrapyard-Implementation-Notes.md#phase-11-task-9a-irregular-support),
  planned placement and physical clearance after settling. Any physical
  floor can supply a hit. Only a continuous intact full-cube layer can
  serve as a barrier. Keep the 100 mm clearance margin in view because
  tread can extend 28.4 mm past the cylinder. [Wheel pivots](../Scrapyard-Implementation-Notes.md#task-10b-wheel-roll-and-placement)
  ignore spin while the full box retains wheel corners. Different saved
  and live rolls can shift ground pins on slopes. Physical slope replay
  remains open. Fixed trials showed up to 507 mm of rebound.
- **Shared systems.** See [session and placement](../Scrapyard-Implementation-Notes.md#creating-grids-design-61),
  [tracking](../Scrapyard-Implementation-Notes.md#grid-ownership-and-tracking-design-51-8),
  [persistence](../Scrapyard-Implementation-Notes.md#persistence-design-54-8),
  [settings storage](../Scrapyard-Implementation-Notes.md#phase-11-task-3-world-storage),
  [commands](../Scrapyard-Implementation-Notes.md#admin-commands-design-9)
  and [signals](2026-12-14-phase-11-task-5-live-signals.md).
  Update generated help and parser tests together. XML changes require
  examples, origins and both regenerated schemas.

### Loot and processing

For [Tasks 14 and 15](2026-12-14-phase-11-authoring-and-settings.md#task-14--loot-rule-authoring)
keep [prefab processing](2026-12-13-phase-9-loot-and-datapads.md)
separate from [live loot](../Scrapyard-Implementation-Notes.md#loot-design-7).
Preserve player deposits and account for inventory event re-entry.
Datapad replication at the size limit still needs a player check.
Investigate possible grid splits after virtual removal in Task 15
without changing the placement pivot.
