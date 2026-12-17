# Scrapyard handoff — Phase 11

**Resume Friday, 18 December 2026 · Phase 11, Task 12, step 4.**
Start with Hendrik's offline stock-client check of **build 16**.
Automated checks and independent review passed. Player observations
cover earlier builds through 10. Step 4 help and tests landed in
`6f85606` on `master`. Live client acceptance remains open.

## Next steps

### Offline client first

**First prompt for Hendrik.** Load **SY11 Motion Local**, equip the
meter from the first toolbar slot and run `/sy help`. Check that the
`/sy tool` row mentions LMB, RMB and Shift + RMB. Confirm the two-line
strip is visible with chat open. Work through the checks below one at
a time and record what Hendrik actually observes.

- Reuse this one save. On 17 December both saved settings files
  showed offline Creative, autosave off, `SY11MotionCore` and
  `SY11MotionExample`. All 219 staged core files matched
  `..\SY-Phase11-Work\Task12\Meter-16\ScrapyardCore.sha256`.
  No refresh is needed unless the files change. Leave the world,
  example, older saves and standalone probes alone.
- The save already contains one meter and a shortcut at index 0.
  A duplicate `/sy tool` refusal is expected. If needed, use
  **G → Character Tools → SY Authoring Tool**. Check grip in both
  views while moving, the coloured model and rear display.
- The saved sector includes `EarthEasyStation` and nearby test grids
  `SY Blue Thin Feet`, `SY Gold Rover` and `SY Red Inverted`.
  Try the station as From and two separate mobile grids as children.
  These are starting targets. Verify the names on screen and let
  them settle before comparing pins.

| Check | Expected result |
| --- | --- |
| [ ] Empty From | Type `/sy measure clear`. If the strip says From, press RMB to enter Measure. Aim at a supported child. LMB and Shift + RMB leave a seeded clipboard unchanged. Expect `No parent` and `Select From first.` Typed `/sy measure` asks for `/sy measure from`. |
| [ ] Select and reuse | RMB returns to **From · Select Parent Grid**. LMB on the parent switches to Measure with Auto. Check cyan From, then left-click each child. Paste each eligible `<Pinned>` into an editor before the next pick. The parent stays selected. Handheld results stay out of chat. |
| [ ] Compare placements | Shift + RMB cycles Auto → Fixed → Ground → Auto. Keep Shift held and left-click after changing placement. Compare each paste with `/sy measure`, `/sy measure fixed` or `/sy measure ground` on the same stationary target. If Auto is unclear, expect no copy and retry explicitly. Check the mobile Ground pitch and roll warning. |
| [ ] Shared selection | Select From through chat and measure with the tool, then reverse the inputs. A new From resets placement to Auto. A typed child override leaves the next tool choice alone. One plain RMB returns to From. |
| [ ] HUD and cancellation | Verify stable button positions, chat blocking clicks, no repeat while held, and no click on resuming from pause. Check the amber line halfway and at expiry (about 10 and 20 seconds). Unequip and re-equip without restarting it. From remains. A missed pick shows a red reason for about three seconds. |
| [ ] Restrictions and warnings | With the relevant fixtures available, try the bridge and embedded wagon in both roles. Check owner, split advice, duplicate-slot warning and unchanged clipboard. Check named frames and warnings before and after unequip. |

Seed a recognisable marker before refusals. Type commands by hand so
copying a command cannot replace the marker. Verify by pasting into an
editor. Record the build, role, mode, bindings, resolution, UI scale,
targets, placement and actual paste or refusal. Mark each result passed,
failed or untested. Keep the two-child workflow and pasted XML separate
from the older [automated evidence](#step-4-evidence).

See the [meter guide](../Content-XML.md#use-the-sy-authoring-tool),
[installation notes](../Scrapyard-Implementation-Notes.md#install-the-sy-authoring-tool)
and [full stock-client checklist](2026-12-16-phase-11-task-12-authoring-tool.md#stock-client-checkpoint)
for the remaining cases, including hosted play, a second display scale,
rendering cost and a different supporting grid from the selected parent.

### Dedicated client after the offline pass

The Unlisted Workshop core predates the meter. Before publishing, verify
the intended package and obtain Hendrik's approval for the exact target
and package. Follow the [player server and Workshop rules](#evidence-and-player-testing).
Both servers were stopped at handoff. Verify matching downloads and
effective role before testing.

- Repeat the two-child paste and placement checks as a dedicated admin.
  Check reconnect, cancelling a pending pick and old shortcuts. In
  Survival disable creative tools and test grant, duplicate, full
  inventory, equip, death and respawn.
- In a fresh non-admin session, run `/sy tool` **first**. Follow the
  [non-admin checklist](2026-12-16-phase-11-task-12-authoring-tool.md#non-admin-checks)
  for G, search, controller cycling, transfers, role changes and privacy.
  Record unavailable hardware or a missing second player as untested.
- Stop the player server and restore its configuration after the pass.
  Update this handoff with results and outstanding checks. Further
  commits, publishing and starting Task 13 need Hendrik's go-ahead.

## Task 12 background

The [SY Authoring Tool plan](2026-12-16-phase-11-task-12-authoring-tool.md)
landed in `74d4a38`. Step 1 landed in `88ff30f` and step 2 in `ee3ef85`.
Hendrik dropped step 3 on 17 December. Both inputs require an explicit
From. Auto chooses placement only.

### Step 4 evidence

- Build 16 updates the generated `/sy help` entry. The 219 staged core
  files match `Meter-16` and the suite. Only `CommandCatalogue.cs`
  differs in the runtime package from build 15. No wire change.
- **Final automated run.** After Fable's review, added four host and
  guest cases for typed measurements before From and after Clear.
  Each checks Auto, Fixed and Ground, private recovery advice and zero
  camera reads, world picks, sends or copies. Strengthened the pending
  input and cleared panel tests. Runtime and in-game cases are unchanged.
- Under `..\SY-Phase11-Work\Task12`, `Auto16\Final` matches
  `Suite-20261217-164357`. Clean build, both schemas, 4,004 units
  and all 45 Torch cases passed. The reports on 17 December record
  `15:44:28.3755410Z` (39) and `15:47:50.9568734Z` (six more after
  reload). The only Torch errors were the two known Steam metadata
  HTTP 400s. Both servers are stopped.
- See `Auto16\Coverage.md` for the supplemental runs. All 78
  catalogue mutations and nine additional deliberate regressions
  failed their targeted checks. All 480 authoring
  cases passed after restoration. The 26 additional scratch simulations
  covered bindings, no-parent guidance, panels, alerts, copy feedback
  and grant visibility. They caught five deliberate changes. The
  game interfaces in those simulations were test doubles.
- Astra accepted the final automated results and verified all four
  follow-ups from Fable. See `Auto16\Review` for the reviewed files
  and `Auto16\AstraFinal16.md` for the verdict. The next step is
  stock-client testing on 18 December.
- **Initial build 16 run.** See `Review16`,
  `Suite-20261217-162735`, `Mutate-Review16` and `Bench16.log`.
  Clean build, both schema checks, 4,000 units and 45 Torch cases
  passed on game version 01_211_019. Reports on 17 December record
  `15:28:08.7537335Z` for 39 cases and `15:31:26.5384877Z` for
  six more after reload. Help fit in one private message (966 bytes).
  Host and simulated guest required an explicit From even over a
  real deck. All three placements matched the expected pins.
- Four deliberate regressions changed the help, allowed an empty
  child pick, enabled placement without From or removed the guidance.
  Each failed its targeted tests. All six focused tests passed after
  restoration. The original Astra acceptance covered `Review16` and
  its run evidence. See `Auto16\Astra16.md` for the review record.
  Fable checked the subsequent wording, including the clarification
  that a child timeout keeps From. Fable found no blockers. The plan
  now limits support advice to selected parents and the installation
  notes flag the unpublished meter.
  See the [limits of the automated checks](../Scrapyard-Implementation-Notes.md#task-12-meter-checks).
- Player observations cover earlier builds through 10. Dedicated,
  Survival, controller, non-admin, verified paste, display cost and
  two-player checks remain open.

### Step 2 decisions and checks

- With the meter equipped, use LMB to select a parent and again to
  measure each child. RMB switches between From and Measure. With a
  confirmed parent in Measure, Shift + RMB cycles Auto, Fixed and
  Ground. A new From through either input resets placement to Auto.
  Without a parent, Measure directs the author to From.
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
- Keep measurement wire version 6. Hendrik chose to send the same
  failure byte and bounded UTF-8 detail for fixed and dynamic errors.
  The high bit of the failure byte marks an explicit empty From miss.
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
- Both interfaces require an explicit From. Never infer the parent
  from support. A client checks equip state before handheld picks
  and clipboard writes. The server independently checks session,
  ownership and access. A sent From can finish silently after unequip.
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
