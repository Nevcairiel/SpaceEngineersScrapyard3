# Scrapyard handoff — Phase 11

**2026-12-16 · Task 10b complete.** The
[approved plan](2026-12-16-phase-11-task-10b-wheel-roll.md) is committed
as `e4c2b64`, the code and tests as `5c17a15`. The
[implementation and test results](../Scrapyard-Implementation-Notes.md#task-10b-wheel-roll-and-placement)
compare that build with `18e4dc7`. The clean build, both schema
checks, 3,836 unit tests and 45 game cases passed. Astra passed the
code and the follow-up checks on 270 tracked groups and 4,000 flat
stands. Fable also passed the implementation and verified all 249
fixed-pin spawns.

**Next up is [Task 11 batch measurement](2026-12-16-phase-11-task-11-batch-measurement.md).**
The draft keeps `as` optional. For manual children, `add` uses a unique
exact structure or prefab name match, otherwise it exports an editable
grid-name placeholder with a remeasurement reminder. Keep From
explicit. Warn about a matching definition that would change it.
Following Fable's review, account for helper removal virtually for
matched children and live `as` in either role, including single pins.
Compare with the saved frame and check the resulting planned poses.
On frame drift with a valid From, block additions and permit undo
and unchanged export with a warning. Confirmed loss still clears
the draft. Use 1 mm total displacement and a separate 1 mm lift
change for ground pins. Astra passed the revised plan in
`Task11\Review4`. Implementation is next.

The existing loader kept the example's truck and dropped the invalid
trailer slot with an error. Replacing just the trailer reference let
both slots load. The XSD accepted both fragments inside a structure.
Include Astra's late-reply case in the tests. Clear during an add,
select a new From, then deliver the old success. The new From should
remain selected with an empty batch.

- Live and saved pivots use the same cell cylinder for known wheels,
  including modded and airborne wheels. Other blocks keep their corners.
  The measured box, grid boxes and default footprint still include the
  turned wheel corners. Keep the support survey independent.
- For current ground pins use the signed box lift on both sides,
  including authored vertical pivots without wheels. Known standing
  maps already supply their lift. Different saved and live rolls can
  still shift ground placement along a slope. See the
  [author guidance](../Content-XML.md#measure-a-wheeled-vehicle) before
  reusing pins or footprint overrides.
- Private evidence is in `..\SY-Phase11-Work\Task10b`. The 23 stock
  cases ran three times. All 69 settled with no reported damage.
  The three earlier-file comparisons now placed the chassis within
  8 mm. The tracked second drive still rose 58 mm as the suspension
  settled. Keep the old XML for comparisons only. No new manual
  captures were needed. Workshop and the dedicated player server
  are unchanged. The dev server is stopped.

**Task 10a investigation.** Read the [wheel and fixed-pin results](2026-12-16-phase-11-task-10a-results.md)
and [evidence summary](../Scrapyard-Implementation-Notes.md#task-10a-wheel-clearance-and-fixed-pins).
Hendrik completed the manual build, blueprint and measurement steps in
`SY11 Wheel Local`. The two ordinary drives gave a 227 and 263 mm lower
chassis when paired with the earlier parked file. Matching saves worked
in both orders. A tracked copy preserved chassis position. Changed
suspension still put a tyre about 41 mm into the deck on one replay.
It briefly jumped 58 mm in all three repeats. A live `as` key kept
the live frame. Keep the same-pose author advice.
Astra passed the corrected results on independent recheck.
No production or Workshop changes. Keep the raw blueprints outside
the checkout. `SY11 Wheel Local` has the trace build with `SY11WheelCore`
and `SY11WheelExample`. Use the normal core for unrelated playtests.

For Task 11, preserve each frame source, warnings and exact pin.
The physical support survey does not predict whether a different saved pose fits.
For Task 13 distinguish planned ground placement from observed support
and actual clearance after the vehicle settles. The corrected ground
pins were exported and checked in the planner. Physical replay on a
slope remains open. Allow for suspension rebound even with a correct
fixed pin. The largest measured rise on a low floor was 507 mm.

**Task 10 feedback follow-up.** The
[approved plan](2026-12-16-phase-11-task-10-feedback.md) is committed
as `e1fea46`. The [implementation and checks](../Scrapyard-Implementation-Notes.md#task-10-private-alerts-and-clearer-reports)
cover red and amber notices, simpler settings values, `/sy diag` and
content counts. Hendrik passed seven offline and eight dedicated checks.
Astra passed the implementation and checkpoint rechecks. Fable passed
the checkpoint and identified a related setting that needed a clearer
label. The local fix explicitly marks the saved value.
The notices are centered in the lower half of the viewport. Code and
tests are committed as `2777d4c` and the notes as `30535df`.

**The dedicated player server is stopped and its original configuration
is restored.** Hendrik completed the previous
[22 offline steps](../Scrapyard-Implementation-Notes.md#task-10-offline-checkpoint)
and [16 dedicated steps](../Scrapyard-Implementation-Notes.md#task-10-dedicated-checkpoint).
[Astra passed that milestone](../Scrapyard-Implementation-Notes.md#task-10-milestone-review).
The test world's settings match the original file. No second player
was available.

| Where | What is present |
| --- | --- |
| `SY11 Feedback Local` | `Feedback-03`, 203 core and 21 example hashes verified. Separate offline creative copy of `SY11 Support Local` with fresh storage and autosave off. |
| Workshop test item | `Feedback-03`, 203 core files, manifest `7463937AA420…`. Steam confirmed the update and Unlisted visibility for `3856055120`. |
| Dedicated server and client caches | `Feedback-03` and the unchanged example matched all 203 and 21 files respectively on both sides in `Remote-06` and `Remote-07`. |
| `SY11 Preview Local` | `Clearance-02`, 202/202 hashes verified. Hendrik confirmed the [clearance fix](../Scrapyard-Implementation-Notes.md#hangar-b-clearance-on-tilted-builds). The temporary wheelbarrow override was removed. The second truck pin remains. |

The pre-10b build passed 3,795 unit tests, 39 + 6 game cases and
both schema checks. Its core differed from `Feedback-03` only in
`SettingsService.cs`. Use the freshly built x64 test DLL when building
the solution. A project-level `--no-build` run can select an older assembly.

[Baseline](#tested-baseline) · [Open checks](#open-player-checks) ·
[Working agreement](#working-agreement) · [Testing](#evidence-and-player-testing) ·
[Commit history](#completed-work) · [Code guide](#code-and-game-constraints)

## Task 10 drawing previews

### Dedicated walkthrough

See the [approved checkpoint](2026-12-16-phase-11-task-10-drawing-previews.md#5-chat-and-drawing-checkpoint)
and [Task 16 step 3](2026-12-14-phase-11-authoring-and-settings.md#task-16--stock-client-acceptance-and-closeout).
`..\SY-Phase11-Work\Task10\Checkpoint\Dedicated-results.md` records each
result. `Playtest.md` in the same folder holds the reproduction steps.

From the repository root, dot-source `..\SY-Phase11-Work\Task10\CheckpointServer.ps1`
in PowerShell. Use a fresh tag for each restart, starting with
`Start-SoloTest 'SY11 Checkpoint' 'Remote-08'` next. Use `Read-SoloLog` for
this run. Confirm the listening endpoint, mod load and effective admin
before inviting Hendrik. From the repository root, run
`..\SY-Phase11-Work\Task10\Feedback\Check-Feedback03.ps1` with `-Side Server` after
download and `-Side Client` after joining. Use `-Label` for the run tag.
Check both manifests and extras. After disconnect and the end of any
save, use `Stop-SoloTest` with the active run's tag. Verify the
original config again. See [player testing](#evidence-and-player-testing).

One account could not establish second-player privacy or independent
host and guest selections. Actual client rendering cost remains unmeasured.

### Offline results and design decisions

- **Offline.** The sideways truck round trip reproduced the measured
  offset within 0.66 mm. Both wagon roles preserved the clipboard.
  At 200 m the label stayed readable but the outline nearly vanished.
  The mixed scene safely asked for a choice. Only the automated case
  established contacts on both surfaces. See the [walkthrough results](../Scrapyard-Implementation-Notes.md#task-10-offline-checkpoint).
  `SY11 Support Local` retains `Preview-02`.
- **Scope.** Keep Task 10 simple. From lasts while valid. Measured
  expires after 1,200 simulation ticks and clears on the next attempt.
  The outline follows the reference using the last measured shape.
  Keep rotation values in chat and the pin. Leave any pivot and
  rotation-axis highlights to a possible later equipped-tool feature.
- **Task 12.** Connect the tool to the same operations, selection,
  batch, previews and clipboard authorization as chat. Run the
  [cross-interface checks](2026-12-14-phase-11-authoring-and-settings.md#tool-acceptance)
  on host and guest. Feed the equipped tool's Text HUD API panel from
  the confirmed roles and measurement reason. Use a translucent dark backing,
  cyan and amber headings and aligned details to keep text readable
  against the world and box edges. Keep part warnings visible.

## Tested baseline

Astra and Fable reviewed [Task 9a](../Scrapyard-Implementation-Notes.md#phase-11-task-9a-irregular-support)
and found no blockers. Evidence is under `..\SY-Phase11-Work\Task9a`.

| Check | Result | Evidence |
| --- | --- | --- |
| Build, schemas and suite | Clean build, both schemas matched, 3,714 unit tests and 45 Torch cases (39 + 6) passed | `Suite-20261215-222637` |
| Verification | 196 runtime and 240 other hashes matched. All 20 deliberate regressions failed their tests | `CheckSuite4.log`, `Regression-221412` |
| Fresh poses | 120 correct across six familiar small-grid families, including all 60 deck IDs | `Smoke-Blind9a7`, `Validation7.log` |
| Additional coverage | 288 synthetic hull checks, Farm, starter ships, walls, inclines, wheel rotation and overhangs | `Hull-Replay4.log`, `Replay8.log`, `Score8.log`, `ScoreSpin.log` |

**Offline client.** Hendrik reported the measurement and paste test
passed on 2026-12-16 in `SY11 Support Local` with `Support-04`.
Select EarthEasyStation once. Expect automatic fixed on the three
settled ships and ground on the gold rover, blue thin feet and red
inverted build. See `Support-04-Playtest.txt` for GPS points and steps.
Separately, `Smoke-LocalPlay9aA` produced all six pins twice.
`SY11 Measure Local` retains powered ships for hover and manual fixed.

**Dedicated client.** Hendrik confirmed a fixed paste on `SY11 Measure`
using Task 9’s `Measure-04`. He checked the shorter `Measure-05` chat
layout locally. The player server was stopped and its original
configuration restored.

## Decisions to carry forward

### Measurement

- Use `/sy measure from` once, then `/sy measure` on each child.
  Manually built and pasted grids work. The local host runs the
  operation directly offline or online. Guests send the active camera
  ray to the server. A definite grid hit suffices. Keep an unknown
  block absent on the wire and require exact hits for block tools.
- Keep the selected parent, physical support and reference distinct.
  Chat and batches require an explicit From. Only the planned
  [single handheld measurement](2026-12-14-phase-11-authoring-and-settings.md#optional-from-for-a-single-handheld-measurement)
  can propose a unique supporting grid for confirmation when no From
  is selected. Never replace a chosen or invalidated parent automatically.
- [Tracked frames](../Scrapyard-Implementation-Notes.md#phase-11-task-8a-static-measurement-references)
  follow the static reference when available. Rail Bridge uses grid 0
  for measurement and grid 8 for spawning. An unindexed fragment needs
  another aim. Distinguish the authored box from a live part’s bounds.
  A separate prefab group in either role gives `MeasuredOnly`, values
  and warnings without XML. Keep `OwnerKey` separate from the slot key.
  Only an explicit measurement with `SelectionOutcome.Exportable` copies XML.
- A child containing a static grid requires ground. Dynamic children
  use the survey unless a mode is supplied. Ground exports horizontal
  position and yaw and recomputes pitch and roll. Fixed preserves the
  pose relative to From. Fixed XML accepts yaw or both orientation axes.
- The survey has 24 positions and 72 casts. Unresolved overhangs,
  mixed support, more than eight wheels, deep slope contacts and wide
  builds with a low downhill wing can need manual mode. Keep From and
  the clipboard on uncertainty. Use `/sy measure fixed` on a deck or
  `/sy measure ground` on terrain.
- Any physical surface can supply a hit. Only a continuous layer of
  intact physical full cubes can prove the floor is closed. The tilted
  deck game test covers a hole, a damaged cube and a half block.
  Within the survey, only terrain clearance uses round bounds for
  stock wheels. Nearby grids still use boxes. Fable measured tread
  corners up to 28.4 mm outside the cylinder. Account for that reach
  before reducing the 100 mm clearance margin.

### Settings, reports and the handheld tool

- **Content.** Use `ContentSchema.Find`, `SchemaValue.Binding`, typed
  `Fields` and `ValueOrigins`. Keep contextual checks in the readers.
  Update [examples](../../projects/ScrapyardUnitTests/Content/SchemaExamples/Scrapyard/Manifest.xml)
  and [origins](../../projects/ScrapyardUnitTests/Content/SchemaExamples/Origins.txt)
  and regenerate both XSDs when XML changes. See the [editor guide](../Content-XML.md).
- **Settings.** All 32 world settings require admin access. A key reads,
  a value writes and `reset` restores the built-in default. Persist before
  activation. Keep `ScrapyardSession.Settings` separate from `SettingsService.Active`.
  File edits apply on world load. Storage depends on session name and
  script assembly. Save As and backups omit it. Respect the 64 KiB limit
  including BOM and the [sidecar recovery rules](../Scrapyard-Implementation-Notes.md#phase-11-task-3-world-storage).
- **Chat.** Keep generated help, examples and parser tests together.
  Use short private `SY` answers for key operations and `/sy director`.
  Copy full reports, grouped settings and all `/sy show` forms. Debug is
  saved. Director switches are temporary. Notify admins of startup
  errors once per connection.
- **[Task 12](2026-12-14-phase-11-authoring-and-settings.md#task-12--equip-the-sy-authoring-tool).**
  Keep both probes in `tests/probes/`. The admin-granted item stays
  non-craftable and hidden from non-admin menus. Recheck permissions
  for every action. Remember tool and mode across equips. Reload cycles
  Measure, Loot, Ground and Processing. Right-click cycles modes.
  Require Text HUD API for the persistent display. Replace the temporary
  datapad and review grip, animation and hints in first and third person.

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

- **Suite.** Run `powershell -File tools/Run-Tests.ps1 -TimeoutSeconds 590`
  on `SY-Torch-DevServer` only. It replaces `SYTest`. Isolate storage and
  logs. Register game cases in both `GameTestList` and
  [InGameCases.txt](../../tools/InGameCases.txt). Freeze the tree during the
  run. Keep output including `RESULT: passed`, `ScrapyardTestResults.txt`
  with run ID and matching timestamped Keen excerpts from both starts.
  The first session saves and ends with `NEXT`. Check both sessions'
  logs even when every case passed. Inject a private log sink for expected
  failures. Assert by cluster ID because earlier cases leave ended rows.
  The forced stop does not test graceful unload. See the
  [runner notes](../Scrapyard-Implementation-Notes.md#running-the-tests).
- **Player tests.** Use `SY-Torch-Player` separately on `127.0.0.1:27017`
  without `-testplugin`. Hendrik prefers no password on loopback.
  Check the bind address before clearing the password in the temporary
  test configuration. Verify the listening endpoint and include the
  password requirement with the address when inviting him to join.
  Never run both servers together. Restore the configuration and stop
  both after testing. Use disposable worlds. For admin checks, verify the
  test admin in the temporary dedicated configuration. An autosaved
  world can lose the template promotion on restart. Keep Steam IDs
  out of the repository.
- **Workshop.** Follow the [upload procedure](2026-12-13-phase-10-signals.md#workshop-access)
  and [test item registry](../../tools/WorkshopTestItems.json). Confirm
  staged files and targets before each upload. Verify downloads and record
  hashes. Test items may retain tested builds. Unlisted core `3856055120`
  holds the approved `Feedback-03` build. Example `3856055153` and
  probe `3855806580` were unchanged.

### Open player checks

- At the next offline playtest, check the lower alert position at a
  second resolution and a different UI scale. The client started at
  3440 x 1440 with scale 1. The other sizes used a simulated renderer.
  Check whether the startup error alert is visible after loading.
  Check spawn, measurement and clipboard failure alerts when those
  cases arise. The chat explanation remains available after expiry.
- For [measurement](2026-12-15-phase-11-task-9-measurement-delivery.md),
  verify positive hits from a cockpit and a camera block, and separate selections
  for an online host and guest. The offline bridge and wagon checks
  passed in both roles. Changing views with From already selected
  did not test a new pick from a cockpit or camera.
  Record the view, hit grid, optional block cell, reference, reason and
  actual paste separately from report tests. Use `/sy debug on` for
  the hit trace and restore the previous setting afterwards.
- The non-admin rejoin passed after restart. Live demotion while
  selected and promotion without a restart remain unverified.
- For [Task 6](../Scrapyard-Implementation-Notes.md#phase-11-task-6-diagnostics-and-logging),
  see the remaining observations in the verification notes,
  including the revised issue wording and live placement trace.
- Two-player discovery, remote play on a player-hosted world, live EOS
  and multi-user load remain open. Repeat respawn with two players.
- Light HUD and third person were never recorded separately for the
  integrated HUD. See the [Task 5 player results](../Scrapyard-Implementation-Notes.md#phase-11-task-5-live-signals).

## Completed work

The task links lead to verification notes. The [phase plan](2026-12-14-phase-11-authoring-and-settings.md)
sets the order and includes the checkpoint after Task 10.

| Task and results | Plan | Code and tests | Documents |
| --- | --- | --- | --- |
| [1 Probe](../Scrapyard-Implementation-Notes.md#phase-11-task-1-probe) | `ec9c2a6` | `ff57255` | `6cb0225` |
| [2 Settings and sources](../Scrapyard-Implementation-Notes.md#phase-11-task-2-settings-and-value-sources) | `215ca4f` | `89637bc` | `915924f` |
| [3 World storage](../Scrapyard-Implementation-Notes.md#phase-11-task-3-world-storage) | `83db208` | `24dba31` | `9eda42b` |
| [3a Compact chat](../Scrapyard-Implementation-Notes.md#phase-11-task-3a-compact-chat) | `c1c14f3` | `bdb52a4` | `efd148c` |
| [3b Command metadata](../Scrapyard-Implementation-Notes.md#phase-11-task-3b-command-metadata) | `81d4e8e` | `ce0a7c3` | `9ef16ab` |
| [4 Chat settings](../Scrapyard-Implementation-Notes.md#phase-11-task-4-chat-settings) | `3ce1274` | `237d444` | `620596d` |
| [5 Live signals](../Scrapyard-Implementation-Notes.md#phase-11-task-5-live-signals) | `3cdeafd` | `11075d8` | `e4955ce` |
| [5a Content schema](../Scrapyard-Implementation-Notes.md#phase-11-task-5a-content-schema) | `e06957e` | `5d8a1d0` | `bd37670` |
| [5b Valid content](../Scrapyard-Implementation-Notes.md#phase-11-task-5b-valid-content) | [`db8fd09`](2026-12-15-phase-11-task-5b-valid-content.md) | `1a07937` | `3eb34c5` |
| [6 Diagnostics and logging](../Scrapyard-Implementation-Notes.md#phase-11-task-6-diagnostics-and-logging) | [`98b9135`](2026-12-15-phase-11-task-6-diagnostics-and-logging.md) | `5f7e0b8` | `e9abcd0` |
| [7 Relative placement](../Scrapyard-Implementation-Notes.md#phase-11-task-7-relative-placement) | [`37d4521`](2026-12-15-phase-11-task-7-relative-placement.md) | `0d37619` | `6eb0279` |
| [8 Live selection](../Scrapyard-Implementation-Notes.md#phase-11-task-8-live-selection) | [`2d3f604`](2026-12-15-phase-11-task-8-live-selection.md) | `e332392` | `d039b07` |
| [8a Static references](../Scrapyard-Implementation-Notes.md#phase-11-task-8a-static-measurement-references) | [`91a6a5c`](2026-12-15-phase-11-task-8a-static-reference.md) | `e10a2b9` | `e215520` |
| [9 Measurement delivery](../Scrapyard-Implementation-Notes.md#phase-11-task-9-measurement-delivery) | [`24d1d4d`](2026-12-15-phase-11-task-9-measurement-delivery.md) | `2b63533` | `ced281a` |
| [9a Irregular support](../Scrapyard-Implementation-Notes.md#phase-11-task-9a-irregular-support) | [`ddb0bb3`](2026-12-15-phase-11-task-9a-irregular-support.md) | `d0a3f5d` | [`bdbeb3b`](#tested-baseline) |
| [10 Drawing previews](../Scrapyard-Implementation-Notes.md#phase-11-task-10-measurement-previews) | [`2bf1265`](2026-12-16-phase-11-task-10-drawing-previews.md) | `d4ffb48` | `5803ebc` |
| [10 Feedback](../Scrapyard-Implementation-Notes.md#task-10-private-alerts-and-clearer-reports) | [`e1fea46`](2026-12-16-phase-11-task-10-feedback.md) | `2777d4c` | `30535df` |
| [10a Wheel investigation](2026-12-16-phase-11-task-10a-results.md) | [`f993be3`](2026-12-16-phase-11-task-10a-wheel-clearance.md) | Scratch only | `18e4dc7` |

The [Task 5a plan](2026-12-15-phase-11-task-5a-content-schema.md)
includes amendments `1d205d9` and `f91d93c` for shared validation and
field-driven reads.

## Code and game constraints

Paths are relative to the [core scripts](../../mods/ScrapyardCore/Data/Scripts/Scrapyard).
See the [design](../Scrapyard-Reimplementation-Design.md) for intent and
the [roadmap](2026-12-09-roadmap.md#open-points-that-belong-to-a-phase)
for later investigations. Commit `bd37670` retains earlier handoffs.

### Session and placement

- `Game/ScrapyardSession.cs` owns startup, updates and teardown.
  Server `LoadData` reads settings and content. `BeforeStart` checks
  ownership and restores tracking before services start. Update tracking,
  director, spawn runner, loot and then signal discovery. Preserve
  separate failure guards and unregister handlers on unload.
- The [director](../Scrapyard-Implementation-Notes.md#director-design-51-52)
  uses session identity IDs. Switching it off cancels planning and lets
  started spawns finish. Director and command plans share the budget.
  Keep 100,000 samples per piece and `MaxSpawnsInFlight` at one until
  simultaneous reservations enforce clearance and overlap.
- [Placement](../Scrapyard-Implementation-Notes.md#creating-grids-design-61)
  starts with the anchor and places parents first. `PrefabLoader` owns
  acquisition and release. `PieceBuilder` processes clones before
  `SpawnPrefab` uses the placeholder pool. Recheck the steep-site truck
  before deciding spawn protection.
- [Tracking](../Scrapyard-Implementation-Notes.md#grid-ownership-and-tracking-design-51-8)
  maps entity ID to piece and prefab index. Index −1 means detached.
  Removing or claiming the last counting grid ends a cluster.
  [Persistence](../Scrapyard-Implementation-Notes.md#persistence-design-54-8)
  loads only table v2. Damaged or v1 data leaves grids in place and the
  director off. Preserve unread text in `Scrapyard.Table.Unread`.
  Content XML stays at v1. World variables are shared, visible in the
  client checkpoint and can outlive a session. Clean up owned keys.
  Avoid mutation during serialization and exceptions escaping `SaveData`.

### Loot and processing

[Phase 9](2026-12-13-phase-9-loot-and-datapads.md) separates prefab
processing from [live loot](../Scrapyard-Implementation-Notes.md#loot-design-7).
`ClearInventories` matches all supplied selectors and clears the whole
piece if none are supplied. Check unknown attributes and `xsi:nil`.
Live loot adds only to the first inventory. Preserve player deposits.
Pending rolls do not resume after load. The seed reproduces layout,
while the game rolls inventory contents. Only actual additions qualify
for datapads. Inventory events may re-enter `GenerateContent`. Compare
amounts before and after and re-find split blocks by grid, minimum cell
and entity ID. Datapads allow 250 title and 999 body UTF-16 units,
900 combined UTF-8 bytes and BMP characters only. Live replication at
the limit still needs a player check.

### Commands and signals

- [Admin commands](../Scrapyard-Implementation-Notes.md#admin-commands-design-9)
  use 21337. Check permissions before decoding. A 2,000-byte message
  leaves 1,983 bytes for the ticketed UTF-8 body. Keep one heading,
  no echo and game-owned timestamps. Refuse dedicated sender zero.
- [Signal protocol v2](2026-12-14-phase-11-task-5-live-signals.md)
  uses 21338. Validate direction, connection GUID and revision. State
  and Confirm establish registration. A roster gap alone keeps it.
  Apply complete sets of up to 64 parts of 4,096 bytes. Hide stale
  markers on overflow. The `signal-session` case uses real handlers.
- `Engine/Signals/SignalScan.cs` discovers every 120 ticks within 2 km
  of the cluster edge. Discovery continues while off. Markers wait for
  completed placement. World signals default off and theme signals on.
  Switching applies immediately. Range and timer edits apply together
  on the next scan. Registration renews every 30 simulation seconds.
- Body position controls discovery and delivery (default 16 km).
  The active camera controls visibility (8 km) and HUD distance.
  `Game/Signals/SignalHud.cs` draws locally. The first drawable marker
  starts the default three-second pulse every 15 seconds. Live EOS
  remains open. See [Phase 10 acceptance](../Scrapyard-Implementation-Notes.md#phase-10-task-7--solo-acceptance).
