# Scrapyard handoff — Phase 11

**Checkpoint on 2026-12-15.** Task 5a is complete on `master`. Hendrik
approved both result commits, `5d8a1d0` and `bd37670`. No Task 5a review
or implementation work remains. Next, plan Task 5b.

[Baseline](#tested-baseline) · [Commit history](#completed-work) ·
[Decisions](#decisions-to-carry-forward) · [Testing](#evidence-and-player-testing) ·
[Code guide](#code-and-game-constraints)

## Resume with Task 5b

Start with `git status -sb` and `git log -5 --oneline`. Read the
[working agreement](#working-agreement) and the approved
[Task 5b scope](2026-12-14-phase-11-authoring-and-settings.md#task-5b--valid-content-regression-coverage).
**Write the Task 5b plan before starting Task 6.** The priority is to
catch any valid XML field that the loader silently stops reading.

The loader currently gets `Workshop/Station.MaxHeightVariation` right.
The [inline entry](../../projects/ScrapyardUnitTests/Content/SchemaExamples/Scrapyard/Manifest.xml)
sets `3` directly. The [Low profile](../../projects/ScrapyardUnitTests/Content/SchemaExamples/Scrapyard/More.xml)
would supply `2`. In a scratch build, ignoring just that override changed
the result to `2` from the profile and all six existing complete-content
tests still passed. That experiment exposed a gap in the tests.

1. Start in [CompleteContentTests.cs](../../projects/ScrapyardUnitTests/Content/CompleteContentTests.cs).
   Keep [Complete/Expected.txt](../../projects/ScrapyardUnitTests/Content/Complete/Expected.txt)
   unchanged and retain the XML name and field coverage checks.
2. Load the two valid `SchemaExamples/Scrapyard` files together through
   `ContentLoader.Load`. Review a separate full registry snapshot. Keep
   `SchemaExamples/Restricted.xml` out of the positive fixture.
3. Check origins explicitly for both fixture sets. The existing field
   dump misses origin properties. For example, Station sets `Processing`
   to `Clean` directly and Bay inherits the same value from Low.
4. Demonstrate two independent failures in scratch copies. Drop the
   Station override in one. In the other, change only an origin while
   preserving the value. Run the clean suite against the intended tree.

## Tested baseline

The [Task 5a results](../Scrapyard-Implementation-Notes.md#phase-11-task-5a-content-schema)
record a clean build, **3,347 unit tests and 41 Torch cases** (35 + 6),
run `2026-12-15T02:33:24.1941669Z`. All 167 core files matched the
manifest. Evidence is under `..\SY-Phase11-Work\Task5a\Suite-20261215-032945`.
The `Comparisons` folder contains the scratch comparison code.

Astra and Fable found no loader regression. The final build matched
2,283 exact comparisons and 3,843 German-locale comparisons against
the pre-migration loader. The sets can overlap. All six deliberate
regressions in the final review checks were caught. Astra cleared the
combined fixes. Both generated XSDs matched, and .NET and Java accepted
all 232 clean cases in the schema comparison. Task 5a had no stock-client,
editor UI or Workshop run. See the [editor guide](../Content-XML.md).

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
- **[Task 6](2026-12-14-phase-11-authoring-and-settings.md#task-6--diagnostics-and-logging).**
  Enable `Logging.Debug` chat writes with their implementation. Notify
  admins of errors once per new confirmed connection. Renewals and switch
  confirmations must stay silent. Send long reports to the clipboard.
  Keep `/sy errors`, `/sy content` and `/sy diagnostics` separate. Shorten
  `/sy director` to state, active jobs and the requester's status. Preserve
  its temporary switches and read-only content inspection.
- **[Measurement](2026-12-14-phase-11-authoring-and-settings.md#task-7--measure-relative-placement-and-export-xml).**
  Reproduce a car's pose inside a hangar from exported XML. A child group
  containing any static grid requires `ground`. Detect support and allow
  overrides on fully dynamic children. Consider fixed-pin `Yaw` in Task 7
  only if existing placements stay stable. Pinned yaw currently requires
  `OnGround=true`. See the [piece frames](../Scrapyard-Implementation-Notes.md#piece-frame-footprint-and-ground-height-design-42)
  and [measurement notes](../Scrapyard-Implementation-Notes.md#measure-command-design-9).
- **Authoring tool.** Keep both development probes in `tests/probes/`.
  The planned admin-granted tool remembers the selected tool and each
  mode across equips. Reload cycles Measure, Loot, Ground and Processing.
  Right-click cycles modes. Keep the item non-craftable and hidden from
  non-admin menus. Check permissions again for every action.
  From Task 12 require Text HUD API for the persistent equipped display,
  with no fallback. Revisit binding hints, hand pose and permissions.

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
  without `-testplugin`. Never run both servers together. Restore the
  configuration and stop both after testing. Use disposable worlds.
  Task 5 ended with signals off in both test worlds and the player
  server stopped with its original configuration restored.
- **Workshop.** Follow the [upload procedure](2026-12-13-phase-10-signals.md#workshop-access)
  and [test item registry](../../tools/WorkshopTestItems.json). Confirm
  staged files and targets before each upload. Verify downloads and record
  hashes. Test items may retain tested builds. Unlisted core `3856055120`
  last held Task 5's 159-file `Signals-01` build, predating the renewal log
  fix and Task 5a. Example `3856055153` and probe `3855806580` were unchanged.

### Open player checks

- Test non-admin refusal once, silence on repeat and reconnect to the
  same server, then immediate access after promotion.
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
