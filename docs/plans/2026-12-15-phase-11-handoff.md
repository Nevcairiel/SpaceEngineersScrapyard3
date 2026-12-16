# Scrapyard handoff — Phase 11

**2026-12-16 · Resume with the dedicated Task 10 checkpoint.** Hendrik
finished the [22 offline steps](../Scrapyard-Implementation-Notes.md#task-10-offline-checkpoint)
and deferred the dedicated tests until the next session. Wait for him
to be ready before starting the server. Walk through one test at a time.
The chat and drawing checkpoint remains open before Task 10a.

**Server stopped.** No Torch process was running at handoff. The active
player configuration matched its original backup. The disposable world
`SY11 Checkpoint` is already staged with one temporary admin, a one-minute
autosave and only the Unlisted test core and example. Its temporary
configuration uses `127.0.0.1:27017` with **no password**.

**Builds at handoff.** Astra and Fable passed the preview implementation
in `d4ffb48`. The follow-up in `384fd85` is on local `master`.
The dedicated test target still uses the earlier preview build.

| Where | What is present |
| --- | --- |
| Workshop and dedicated test target | `Preview-02`, 201 core files, manifest `A878C883CFE3…`. The tilted Hangar B truck can still refuse automatic measurement here. No new upload is approved. |
| `SY11 Preview Local` | `Clearance-02`, 202/202 hashes verified. Astra passed the [clearance fix](../Scrapyard-Implementation-Notes.md#hangar-b-clearance-on-tilted-builds) and Hendrik confirmed the retest. The temporary wheelbarrow override was removed. The second truck pin remains. |
| Local `master` | `384fd85` includes the clearance fix, clearer tracking messages and regression tests. The Task 10a clipping experiment is documented in the phase plan. |

The clearance run passed 3,758 unit tests and 39 + 6 game cases.
The later wording change passed all 3,760 unit tests. Only
`LivePiece.cs` changed in the runtime package after that game run.
Include it in the next verification and independent review. Use the
freshly built x64 test DLL when building the solution. A project-level
`--no-build` run can select an older assembly outside the x64 folder.

[Baseline](#tested-baseline) · [Open checks](#open-player-checks) ·
[Working agreement](#working-agreement) · [Testing](#evidence-and-player-testing) ·
[Commit history](#completed-work) · [Code guide](#code-and-game-constraints)

## Task 10 drawing previews

### Dedicated walkthrough

Use the [approved checkpoint](2026-12-16-phase-11-task-10-drawing-previews.md#5-chat-and-drawing-checkpoint)
and [Task 16 step 3](2026-12-14-phase-11-authoring-and-settings.md#task-16--stock-client-acceptance-and-closeout).
The five groups below form a suggested 16-step walkthrough. All are pending.
The working checklist and evidence are in `..\SY-Phase11-Work\Task10\Checkpoint\Playtest.md`.

| Steps | Check with Hendrik |
| --- | --- |
| 1–2 | Seed a clipboard marker, join with signals off and run `/sy director`. Verify registration, marker preservation and the admin notice for a controlled error in a separate disposable configuration. |
| 3–6 | Query, enable, disable and reset `Signals.Enabled`. Verify invalid input, persistence and a next-load change across restart, then a conflicting manual edit. Keep the marker through key queries and changes. |
| 7–11 | Paste each report once from `/sy settings`, `/sy diagnostics`, `/sy content`, `/sy errors` and `/sy show theme Farm`. |
| 12–15 | Verify real guest fixed and ground pastes, private previews while switching signals, streaming out and back, and selection cleanup on reconnect or access loss. |
| 16 | Rejoin without temporary admin access. Check that admin commands are denied and no admin notice, file change, signal switch, report or clipboard write occurs. Restore permissions and configuration. |

From the repository root, dot-source `..\SY-Phase11-Work\Task10\CheckpointServer.ps1`
in PowerShell. Use `Start-SoloTest 'SY11 Checkpoint' 'Remote-01'` for
the first run and a fresh tag for each restart. Use `Read-SoloLog` for
this run. Confirm the listening endpoint, mod load and effective admin
before inviting Hendrik. From the repository root, run
`..\SY-Phase11-Work\Task10\Check-Preview.ps1` with `-Side Server` after
download and `-Side Client` after joining. Use `-Label` for the run tag.
Check both manifests and extras. After disconnect and the end of any
save, use `Stop-SoloTest 'Remote-01'` with the run's tag. Verify the
original config again. See [player testing](#evidence-and-player-testing).

Record second-player privacy and independent host/guest selections
separately if only one account is available. Actual client rendering
cost remains unmeasured. Review the milestone before Task 10a.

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

[Task 10a](2026-12-14-phase-11-authoring-and-settings.md#task-10a--investigate-wheel-clearance-on-fixed-pins)
then investigates wheel clearance before Task 11 batch export. Keep
wheel roll fixed for the baseline. Compare 0° and 45° across measurement,
saving, planning and respawn. Separate suspension travel from roll.
Include both grid sizes and measure actual tread reach. Reuse
`BoxProjection` to compare individual boxes along common axes in
the clipping experiment. Overlap alone cannot prove penetration
through a slope or a partial block. The clearance change leaves the
exported pivots and spawning unchanged.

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
  Only terrain clearance uses round bounds for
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

Follow [CLAUDE.md](../../CLAUDE.md). Codex implements. Use a fresh Astra
reviewer for each plan, result, re-check and phase review until Hendrik
changes this. Reviewers work in scratch copies without running the game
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
  holds Task 10's 201-file `Preview-02` build. The clearance and
  wording changes are local only. Example `3856055153` and
  probe `3855806580` were unchanged.

### Open player checks

- For [measurement](2026-12-15-phase-11-task-9-measurement-delivery.md),
  verify a dedicated-client ground paste, positive
  hits from a cockpit and a camera block, and separate selections
  for an online host and guest. The offline bridge and wagon checks
  passed in both roles. Changing views with From already selected
  did not test a new pick from a cockpit or camera.
  Record the view, hit grid, optional block cell, reference, reason and
  actual paste separately from report tests. Use `/sy debug on` for
  the hit trace and restore the previous setting afterwards.
- A visitor refusal was observed before the test admin was added on
  restart. Check silence on repeat and reconnect to the same server,
  then immediate access after promotion without a restart.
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
