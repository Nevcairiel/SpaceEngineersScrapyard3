# Scrapyard handoff — Phase 11

**Checkpoint on 2026-12-15.** Task 9 connects chat to selection and
clipboard delivery. See the [results](../Scrapyard-Implementation-Notes.md#phase-11-task-9-measurement-delivery).

[Baseline](#tested-baseline) · [Commit history](#completed-work) ·
[Decisions](#decisions-to-carry-forward) · [Testing](#evidence-and-player-testing) ·
[Code guide](#code-and-game-constraints)

## Resume with Task 9a

Task 9 is committed on `master` through `ced281a`. The approved
[Task 9a plan](2026-12-15-phase-11-task-9a-irregular-support.md)
requires paired grid and terrain cases for a single small contact,
wing edges, landing gear, connectors, wheels and plain hulls on their
side, roof or at an angle. The plan incorporates Astra's and Fable's
findings. Task 9a also retains the unique supporting grid ID in the
server survey for [optional From in Task 12](2026-12-14-phase-11-authoring-and-settings.md#optional-from-for-a-single-handheld-measurement).
Only the equipped tool can propose a temporary parent for confirmation.
Explicit From always wins. Chat and batches still require it.
Astra passed the amended Task 9a investigation plan on recheck.
Calibrate actual resting gaps and account for competing
surfaces across the child. The acceptance test requires all
base cases, 9 of 10 unseen poses per family and surface and no wrong
automatic choices. Record the evidence and decision before production edits.

See `..\SY-Phase11-Work\Task9a\PlanChecks` for the synthetic baseline.
Changing only the block order can hide a narrow strip of mixed support.
Dropping a nearer return while keeping a plausible farther hit can
also produce a wrong automatic choice even with no empty rays. These
are supplied inputs to the existing survey, separate from game evidence.

Start by varying ray direction around a fixed terrain point. In the
Task 8 logs, 278 of 1,728 near-axis casts and zero of 1,200 farther
off axis missed terrain. The sites and fixtures also differed.
See `PlanChecks/angles.py` for the count. Then reproduce automatic
mode on the three parked ships. Grid picking
and explicit `/sy measure fixed` worked. Automatic mode still refused
the ships when samples missed the hull or deck. Reproduce the
[support findings](../Scrapyard-Implementation-Notes.md#phase-11-task-9-measurement-delivery)
using `..\SY-Phase11-Work\Task9\Smoke-Author9C` through `Smoke-Author9F`.
Keep explicit modes available and preserve the refusal when grid and
terrain both support the child. Saved wheel clearance stays in Task 10a.

**Dedicated check complete for fixed placement.** Hendrik connected
to `SY11 Measure` on the stock client, measured a separate ship and
confirmed the fixed pin pasted correctly. All 193 core and 21 example
files matched on the client and server. After disconnect the player
server stopped, the original configuration matched its backup and
port 27017 was free. Workshop remains on `Measure-04`.

**Local chat layout verified.** Hendrik confirmed that the revised
`Measure-05` output fit without wrapping in `SY11 Measure Local`.
Confirm the package separately before any later Workshop update.

Start with `git status -sb` and `git log -5 --oneline`. Check the
[working agreement](#working-agreement). Only `SelectionOutcome.Exportable`
has a pin. `MeasuredOnly` returns numbers, processing warnings and
both roles without XML. Keep `OwnerKey` separate from the optional
slot key. Use owner, request and generation to discard stale feedback.
A hit on the unindexed section of Rail Bridge requires another aim.
Review the [wheel clearance findings](../Scrapyard-Implementation-Notes.md#phase-11-task-8a-static-measurement-references)
before testing fixed pins for hand-built vehicles. A change in wheel
roll between measuring and saving can shift the live pivot. Keep the
vehicle in the same pose for the baseline. Investigate mismatches in
[Task 10a](2026-12-14-phase-11-authoring-and-settings.md#task-10a--investigate-wheel-clearance-on-fixed-pins)
after the Task 10 chat and drawing checkpoint.

For remaining [Task 9](2026-12-15-phase-11-task-9-measurement-delivery.md)
player checks, keep the report and measurement clipboard tests
separate. For each host and guest check, record the camera view,
hit grid, optional block cell, reference, reason and actual paste.
A definite grid hit now suffices for measurement. An unknown block
remains absent, including on the wire. Exact block tools must not
treat a grid-only hit as a block.
`/sy debug on` enables the hit trace. Restore the original setting
afterwards. Only an explicit exportable measurement copies XML.

For [Task 10](2026-12-14-phase-11-authoring-and-settings.md#task-10--draw-selections-and-preview-structures),
use `MeasureClient.From` and `Last` for the two confirmed roles.
Keep the hit grid separate from the reference. Add drawing geometry,
follow the measurement reference, and hide stale frames. Leave the
equipped panel to Task 12.

## Tested baseline

After chat cleanup Task 9 passed 3,668 unit tests and 44 Torch cases
(38 + 6) in `..\SY-Phase11-Work\Task9\Suite-20261215-180506`.
The original `Measure-04` passed 3,665 unit tests and 44 Torch cases in
`..\SY-Phase11-Work\Task9\Suite-20261215-162041`. See `Regression-162127`
for the twelve mutations. `Measure-04` contains 193 core files. The
disposable offline world is `SY11 Measure Local`.

Task 8a passed 3,613 unit tests and 44 Torch cases (38 + 6) with
`..\SY-Phase11-Work\Task8a\Suite-20261215-151947`. The sibling
`Regression-151329` holds the six deliberate failures. The bridge
uses measurement index 0 and spawn index 8. Its processing split
leaves 133 blocks on the original and 67 on a fragment. The bridge
and wagon passed the automated delivery checks in Task 9.

Task 8 passed 3,583 unit tests and 44 Torch cases (38 + 6). Evidence
is under `..\SY-Phase11-Work\Task8\Suite-20261215-135631`. The sibling
`Smoke-GroundT8A` and `Smoke-GroundT8B` directories contain calibration
logs. `Regression-135651` holds the seven deliberate failures. The headless
cases supply rays and callers. See [open player checks](#open-player-checks)
for the remaining camera and multiplayer coverage.

Task 7 passed 3,514 unit tests and 43 Torch cases (37 + 6). Evidence
is under `..\SY-Phase11-Work\Task7\Suite-20261215-122211`. No player
test or Workshop change was made for Task 7.

The [Task 6 results](../Scrapyard-Implementation-Notes.md#phase-11-task-6-diagnostics-and-logging)
record 3,473 unit tests and 42 Torch cases (36 + 6). That evidence
is under `..\SY-Phase11-Work\Task6\Suite-20261215-113645`. All three
disposable offline worlds now use the verified `Reports-05` core and
the existing 21-file example. Hendrik confirmed the Farm, slot and
settings pastes in `SY11 Reports Local` and the notice and error in
`SY11 Reports Errors` before the wording changes. The Warnings world
only has an empty pool extension. Hendrik approved uploading
`Reports-05` to Unlisted core test item `3856055120`. The server
and client downloads matched all 175 files. Hendrik confirmed the
full settings, diagnostics and Farm pastes on the dedicated server.
The debug toggle and reset were verified against the files.

The [Task 5b results](../Scrapyard-Implementation-Notes.md#phase-11-task-5b-valid-content)
record a clean build, **3,350 unit tests and 41 Torch cases** (35 + 6),
run `2026-12-15T09:18:11.8119194Z`. All 167 core files matched Task 5a.
Evidence is under `..\SY-Phase11-Work\Task5b\Suite-20261215-101409`.
The parent folder holds the two scratch runs. Dropping Station's
height changed the value and source. Dropping Hut's equal override
changed only its source. Both were caught.

Use [the valid examples](../../projects/ScrapyardUnitTests/Content/SchemaExamples/Scrapyard/Manifest.xml)
and [their origins](../../projects/ScrapyardUnitTests/Content/SchemaExamples/Origins.txt)
to check explanations of direct and inherited values. Station states
`Processing="Clean"` directly. Bay inherits the same rule from Low.

The [Task 5a results](../Scrapyard-Implementation-Notes.md#phase-11-task-5a-content-schema)
retain the loader comparisons, XSD validation and review evidence.
Neither task included a stock-client, editor UI or Workshop run.
See the [editor guide](../Content-XML.md).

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
| [6 Diagnostics and logging](../Scrapyard-Implementation-Notes.md#phase-11-task-6-diagnostics-and-logging) | [`98b9135`](2026-12-15-phase-11-task-6-diagnostics-and-logging.md) | `5f7e0b8` | [`e9abcd0`](../Scrapyard-Implementation-Notes.md#phase-11-task-6-diagnostics-and-logging) |
| [7 Relative placement](../Scrapyard-Implementation-Notes.md#phase-11-task-7-relative-placement) | [`37d4521`](2026-12-15-phase-11-task-7-relative-placement.md) | `0d37619` | [`6eb0279`](../Scrapyard-Implementation-Notes.md#phase-11-task-7-relative-placement) |
| [8 Live selection](../Scrapyard-Implementation-Notes.md#phase-11-task-8-live-selection) | [`2d3f604`](2026-12-15-phase-11-task-8-live-selection.md) | `e332392` | [`d039b07`](../Scrapyard-Implementation-Notes.md#phase-11-task-8-live-selection) |
| [8a Static references](../Scrapyard-Implementation-Notes.md#phase-11-task-8a-static-measurement-references) | [`91a6a5c`](2026-12-15-phase-11-task-8a-static-reference.md) | `e10a2b9` | [`e215520`](../Scrapyard-Implementation-Notes.md#phase-11-task-8a-static-measurement-references) |
| [9 Measurement delivery](../Scrapyard-Implementation-Notes.md#phase-11-task-9-measurement-delivery) | [`24d1d4d`](2026-12-15-phase-11-task-9-measurement-delivery.md) | `2b63533` | `ced281a` |

The [Task 5a plan](2026-12-15-phase-11-task-5a-content-schema.md)
includes amendments `1d205d9` and `f91d93c` for shared validation and
field-driven reads.

## Decisions to carry forward

- **Content.** Use `ContentSchema.Find` for meanings, `SchemaValue.Binding`
  and typed `Fields` for routine reads, and `ValueOrigins` for the actual
  source. Keep contextual checks in their readers. Update examples and
  regenerate both XSDs when XML changes. The wiki generator is Phase 13.
- **Settings.** All 32 world settings are admin-only. Mods control their
  own content. Manual XML and content edits take effect on world load.
  The portable file has no world ID. Storage depends on session name and
  script assembly. Save As and world backups omit it. The limit is 64 KiB
  including the BOM. Opening a writer truncates the file.
- **Chat edits.** A key reads, a value writes and `reset` restores the
  built-in default. Errors and invalid pairs block writes. For automatic recovery,
  require two valid sidecars and an incomplete main file matching a strict
  byte prefix of one of them. A complete main wins. Keep the last
  verified file in `ScrapyardSession.Settings` separate from
  `SettingsService.Active`. Persist before activation. Keep generated help,
  examples and parser tests together. Use short private `SY` replies.
- **Signals.** [Protocol v2](2026-12-14-phase-11-task-5-live-signals.md)
  supersedes Phase 10 registration. The switch applies immediately to
  connected players. While off, discovery continues and registration
  renews every 30 simulation seconds without sending markers. Range and
  timer edits apply together at the next scan. The active camera controls
  HUD distance and visibility. The body controls delivery and discovery.
- **[Task 6](2026-12-15-phase-11-task-6-diagnostics-and-logging.md).**
  `/sy debug on` and `off` control the saved debug preference. Notify
  admins of startup errors once per connection. Renewals and signal
  switches stay silent. Copy full reports and grouped settings,
  including all `/sy show` forms. Keep key operations and the short
  `/sy director` status in chat. Preserve temporary director switches.
- **[Measurement](2026-12-14-phase-11-authoring-and-settings.md#task-7--measure-relative-placement-and-export-xml).**
  Reproduce a car's pose inside a hangar from exported XML. A child group
  containing any static grid requires `ground`. Detect support and allow
  overrides on fully dynamic children. Fixed pins accept `Yaw` or both
  axes. Preserve the current-pivot qualification for ground measurements.
  See the [piece frames](../Scrapyard-Implementation-Notes.md#piece-frame-footprint-and-ground-height-design-42)
  and [measurement notes](../Scrapyard-Implementation-Notes.md#measure-command-design-9).
- **Authoring tool.** Keep both development probes in `tests/probes/`.
  The planned admin-granted tool remembers the selected tool and each
  mode across equips. Reload cycles Measure, Loot, Ground and Processing.
  Right-click cycles modes. Keep the item non-craftable and hidden from
  non-admin menus. Check permissions again for every action.
  From Task 12 require Text HUD API for the persistent equipped display,
  with no fallback. The probe datapad and hand pose are temporary.
  Review the model, grip and equip animation in first and third person
  during Task 12. Revisit binding hints and permissions.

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
  Task 6 testing ended with both Torch servers stopped. The original
  player configuration matched its backup. The disposable dedicated
  world had no debug or signal override.
- **Workshop.** Follow the [upload procedure](2026-12-13-phase-10-signals.md#workshop-access)
  and [test item registry](../../tools/WorkshopTestItems.json). Confirm
  staged files and targets before each upload. Verify downloads and record
  hashes. Test items may retain tested builds. Unlisted core `3856055120`
  holds Task 9's 193-file `Measure-04` build. Example `3856055153` and
  probe `3855806580` were unchanged.

### Open player checks

- For measurement, verify a dedicated-client ground paste, positive
  hits from a cockpit and a camera block, and separate selections
  for an online host and guest. Check the bridge and its included
  wagon in both roles with a seeded clipboard on a stock client.
- A visitor refusal was observed before the test admin was added on
  restart. Check silence on repeat and reconnect to the same server,
  then immediate access after promotion without a restart.
- For Task 6, see the remaining observations in the verification notes,
  including the revised issue wording and live placement trace.
- Two-player discovery, remote play on a player-hosted world, live EOS
  and multi-user load remain open. Repeat respawn with two players.
- Light HUD and third person were never recorded separately for the
  integrated HUD. See the [Task 5 player results](../Scrapyard-Implementation-Notes.md#phase-11-task-5-live-signals).

## Code and game constraints

Paths here are relative to the [core scripts](../../mods/ScrapyardCore/Data/Scripts/Scrapyard).
For earlier phase decisions use the [design](../Scrapyard-Reimplementation-Design.md).
The [roadmap](2026-12-09-roadmap.md#open-points-that-belong-to-a-phase)
tracks unresolved investigations and missing tests by phase. Git commit
`bd37670` retains both earlier handoffs for historical detail.

### Session and placement

- `Game/ScrapyardSession.cs` owns startup, updates and teardown. Server
  `LoadData` reads settings and content. `BeforeStart` checks ownership
  and restores the table before starting services. The engine updates
  tracking, director, spawn runner and loot in that order. Signal discovery
  runs afterwards. Preserve the separate failure guards.
- [Director](../Scrapyard-Implementation-Notes.md#director-design-51-52)
  state uses identity IDs and lasts one session. Turning it off cancels
  planning and lets started spawns finish. For diagnostics read the
  director's player, job and theme records without changing them.
  The director and command plans share the sample budget. Preserve
  the 100,000 per-piece sample cap. Keep `MaxSpawnsInFlight` at one
  until simultaneous reservations enforce clearance as well as overlap.
- [Placement](../Scrapyard-Implementation-Notes.md#creating-grids-design-61)
  starts with the anchor and places parents before children. `PrefabLoader`
  owns acquisition and release. `PieceBuilder` processes cloned builders
  before `SpawnPrefab` uses the placeholder pool. For measurement, start
  with `Engine/Prefabs/PieceMeasurer.cs` and `Engine/Tracking/ClusterTable.cs`.
  A tracked grid has a piece and prefab index. Index −1 means detached.
  Handle pasted grids, missing references and frame overrides separately.
  Recheck the steep-site truck failure before deciding spawn protection.
- [Tracking](../Scrapyard-Implementation-Notes.md#grid-ownership-and-tracking-design-51-8)
  identifies grids by entity ID. The last counting grid being removed
  or claimed ends the cluster. [Persistence](../Scrapyard-Implementation-Notes.md#persistence-design-54-8)
  uses `Scrapyard.Table` in world variables, visible in the checkpoint
  sent to clients. Only table v2 loads. A damaged or v1 table leaves grids
  in place and the director off. A successful save preserves the unread
  text in `Scrapyard.Table.Unread`. Content XML remains version 1.
- Saved grids exist by `BeforeStart`. A save can capture a partly built
  cluster. Game variables are shared across mods and can survive a world
  change in one process. Clean up the engine's own keys and unregister
  message handlers on unload. Avoid changes while a worker serializes
  the live dictionary. Keep exceptions from escaping `SaveData`.

### Loot and processing

[Phase 9](2026-12-13-phase-9-loot-and-datapads.md) separated processing
from live [loot](../Scrapyard-Implementation-Notes.md#loot-design-7).

- `ClearInventories` acts on prefab data before spawn. All supplied
  selectors match exactly. Omitting selectors clears the entire piece.
  Watch for unknown selector attributes and `xsi:nil`. Live loot only
  adds to a block's first inventory. It must never erase player deposits.
- Pending loot and partially completed rolls do not resume after a load.
  A repeated seed reproduces the layout. The game rolls inventory contents.
  Earlier rules can consume a block even when nothing fits. Only an
  actual addition qualifies the block for a datapad.
- `GenerateContent` tops up on the game thread. Inventory events may
  re-enter the call. Check total amounts before and after. Re-find a
  block by grid, minimum cell and entity ID after splits. Keep the
  datapad limits of 250 title and 999 body UTF-16 units, 900 combined
  UTF-8 bytes and BMP characters only. Live replication at the limit
  still needs a player check.

### Commands and signals

- [Admin commands](../Scrapyard-Implementation-Notes.md#admin-commands-design-9)
  use 21337. `CommandServer` checks permissions before decoding. A
  2,000-byte message leaves 1,983 bytes for a ticketed UTF-8 body.
  Keep one heading for multiline answers and no echo. The game owns
  timestamps. The offline dedicated server's local sender zero is
  refused. A real client's camera and clipboard need separate handling.
- [Phase 10](2026-12-13-phase-10-signals.md) closed with `984da0a` and
  `8bedc7c`. See the [solo results](../Scrapyard-Implementation-Notes.md#phase-10-task-7--solo-acceptance)
  and [review](../Scrapyard-Implementation-Notes.md#phase-10-review).
  `Game/GamePlayers.cs` supplies human service IDs and live positions.
  `SteamUserId` also carries the numeric service ID on EOS. The ID path
  was checked in code. Live EOS remains open.
- `Engine/Signals/SignalScan.cs` discovers for everyone before selecting
  per player every 120 ticks. Default reach is 2 km from a cluster's
  edge, inclusive. Placement can still be in progress. Markers wait for
  completion. Default body delivery is 16 km and camera visibility 8 km,
  with a 3-second pulse every 15 seconds. The first drawable marker
  starts the cycle. World signals default off and theme signals default on.
- `SignalLink`, `SignalServer`, `SignalClient` and `SignalWire` use 21338.
  Check sender direction, connection GUID and revision. State and Confirm
  establish registration. A roster gap alone no longer drops it. Apply
  whole sets only, up to 64 parts of 4,096 bytes. Overflow hides stale
  markers until a set fits again. `Game/Signals/SignalHud.cs` draws
  locally. The `signal-session` case exercises the real handlers.
