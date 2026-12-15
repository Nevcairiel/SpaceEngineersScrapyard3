# Scrapyard handoff — Phase 10 signals

## Resume with Phase 11

**Phase 10 closed on 2026-12-14.** Its final code commit is `984da0a`.
The corresponding design, evidence and closeout are in `8bedc7c`.
Both independent reviews found no blockers. The work is local on
`master`. Check `git status -sb` and `git log -5 --oneline` before
resuming. Push only on request.

**Phase 11 Task 5a is complete.** The code, tests and generated schemas
are in `5d8a1d0`. Next, plan [Task 5b](2026-12-14-phase-11-authoring-and-settings.md#task-5b--valid-content-regression-coverage)
before Task 6. Extend the complete registry checks to the valid schema
examples and verify value origins. The current reader correctly loads
`Workshop/Station.MaxHeightVariation` as a direct `3`. The tests missed
a simulated fallback to the profile's `2`.
Task 1 [probe results](../Scrapyard-Implementation-Notes.md#phase-11-task-1-probe)
are in `ff57255` and `6cb0225`. Both probes live under `tests/probes/`.
The [Task 2 plan](2026-12-14-phase-11-task-2-settings.md) is in `215ca4f`.
The reader, template, validation and content origins are in `89637bc`,
with [verification notes](../Scrapyard-Implementation-Notes.md#phase-11-task-2-settings-and-value-sources)
in `915924f`.

Hendrik approved the [Task 3 plan](2026-12-14-phase-11-task-3-world-storage.md)
in `83db208` and the implementation and tests in `24dba31`.
The [storage and service results](../Scrapyard-Implementation-Notes.md#phase-11-task-3-world-storage)
are in `9eda42b`. The server now creates and reads the admin file on
load.

The [Task 3a plan](2026-12-14-phase-11-task-3a-compact-chat.md)
is in `c1c14f3`. The code and tests are in `bdb52a4`.
The [compact chat results](../Scrapyard-Implementation-Notes.md#phase-11-task-3a-compact-chat)
are in `efd148c`. Task 5 superseded the Workshop build `Chat-01`.

The [Task 3b plan](2026-12-14-phase-11-task-3b-command-metadata.md)
is in `81d4e8e`. The code and tests are in `ce0a7c3`.
The [command catalogue results](../Scrapyard-Implementation-Notes.md#phase-11-task-3b-command-metadata)
are in `9ef16ab`.

The [Task 4 plan](2026-12-14-phase-11-task-4-chat-settings.md) is in
`3ce1274`. The code and tests are in `237d444`.
The [verified chat settings results](../Scrapyard-Implementation-Notes.md#phase-11-task-4-chat-settings)
are in `620596d`.

The [Task 5 plan](2026-12-14-phase-11-task-5-live-signals.md) is in
`3cdeafd`. The code and tests are in `11075d8`.
The [live signal results](../Scrapyard-Implementation-Notes.md#phase-11-task-5-live-signals)
are in `e4955ce`.
Fable approved the result. The final suite passed 3266 unit tests
and 41 Torch cases (35 + 6). Unlisted item `3856055120` retains
the 159-file `Signals-01` build used in both player runs. The local
code also keeps routine renewals out of the limited control log.
The example and probe were unchanged. Both test worlds ended with
signals off. The player server is stopped and its configuration restored.
Keep the command form and example tests in sync with each syntax change.

The [Task 5a plan](2026-12-15-phase-11-task-5a-content-schema.md) is in
`e06957e`, with shared validation in `1d205d9` and the field-driven
reader amendment in `f91d93c` (both plan commits).
Read the [schema results](../Scrapyard-Implementation-Notes.md#phase-11-task-5a-content-schema)
and [editor guide](../Content-XML.md). For Task 6, use `ContentSchema.Find`
for declared field meanings and `ValueOrigins` for actual sources.
Keep the schema, examples and generated XSDs current with XML changes.
The live name scan now derives its index from the catalogue.
Use the same typed `Fields` for routine reads and descriptions.
`SchemaValue.Binding` gives the expected input where a field is bound.
Keep context-specific constraints and actual origins separate.
Astra and Fable found no loader regression. Astra approved the combined
fixes after 3347 unit tests and 41 Torch cases passed. The final loader matched
the pre-migration build on 2283 exact registry comparisons and 3843
German-locale comparisons. All 232 clean inputs in the schema probe
passed. Editor checks now cover required fields, exclusive profile
placements and the direct anchor line restriction on FaceParent.
The core and example each gained a local XSD. Neither Workshop item
was updated for Task 5a.

Hendrik requested a [Task 7 follow-up](2026-12-14-phase-11-authoring-and-settings.md#task-7--measure-relative-placement-and-export-xml)
to allow `Yaw` on fixed `Pinned` slots when convenient. Keep existing
placements stable. Task 5a preserves the current ground-only rule for
pinned yaw.

For the Phase 11 non-admin check, try a command twice, reconnect to
the same running server and try again. Only the first attempt should
show the refusal. After promotion the next command should work.
Task 3a covered these rules in code. The player runs used admin access.

Task 2 covers world settings metadata and Task 3b covers existing
commands. Task 5a covers content XML. The wiki generator belongs to Phase 13.

Hendrik approved the Phase 11 plan (`ec9c2a6`) with a checkpoint after Task 10.
Hendrik reserved all world settings for admins. Content mods control
their own definitions only. Reset returns to the built-in world
default regardless of load order. Keep the XML portable across
saves with just `Version` on the root and one documented element per
setting inside its group. Commented settings use built-in defaults.
A key alone reads the value,
a supplied value writes it directly to the world file and `reset`
removes the override. Task 5 applies signal switches immediately for
connected players. Theme and structure inspection stays read-only. On join,
admins receive a notice only if errors exist. The admin requests
validation and content reports with `/sy errors` and `/sy content`.
In [Task 6](2026-12-14-phase-11-authoring-and-settings.md#task-6--diagnostics-and-logging),
add `/sy diagnostics` for the full runtime report and limit
`/sy director` to the state, active job count and the requester's
own status. Keep the temporary switches unchanged. Task 3b documents
the current behaviour until Task 6 updates the commands and help together.
The plan adds
one admin-granted, non-craftable SY Authoring Tool. Reload cycles
Measure, Loot, Ground and Processing. Right-click cycles modes.
Restore the last tool and each tool's last mode on re-equip.
Task 12 still needs to check live binding hints, permissions and
the final hand pose. Read the
[roadmap](2026-12-09-roadmap.md#phase-11-planning-inputs) and
[design §9](../Scrapyard-Reimplementation-Design.md#9-configuration-and-admin).
The acceptance example is a car placed in a hangar in creative mode.
An author should be able to select the hangar, measure the car, paste
the returned XML into a pinned slot and reproduce that placement.
For `/sy measure`, a child with any static grid requires `ground`,
even when selected through a moving subgrid. Apply automatic support
detection and the `ground` or `fixed` overrides to fully dynamic
children. See the [Task 1 results](../Scrapyard-Implementation-Notes.md#phase-11-task-1-probe).

### Where to start reading

Paths in this section are relative to the
[core scripts](../../mods/ScrapyardCore/Data/Scripts/Scrapyard).
The [Phase 9 code guide](2026-12-13-phase-9-handoff.md#3-the-code-to-build-on)
still describes the director, loot, tracking and placement internals.
Use the Phase 10 rules below for signals, saves and test coverage.

| Area | Current code and decisions for the plan |
| --- | --- |
| Measurement | Read [piece frames](../Scrapyard-Implementation-Notes.md#piece-frame-footprint-and-ground-height-design-42) and [measurement notes](../Scrapyard-Implementation-Notes.md#measure-command-design-9). Start with `Engine/Prefabs/PieceMeasurer.cs` and `Engine/Tracking/ClusterTable.cs`. A tracked grid has a piece and prefab index. Index −1 denotes a detached part. Account for pasted grids, missing reference grids and frame overrides. |
| Admin commands | `Engine/Commands/AdminCommand.cs` defines the current syntax. `Game/Commands/CommandServer.cs` checks admin rights before decoding requests. The [command channel](../Scrapyard-Implementation-Notes.md#admin-commands-design-9) carries a ticket and UTF-8 text. Measurement needs the requesting client's camera and a client-side clipboard result. Neither is in the current protocol. |
| Drawing | `Game/Signals/SignalHud.cs` shows how to obtain the active view and draw on a client. The design calls for differently coloured parent and child axes and footprint boxes. Verify the drawing and selection APIs in the installed game before choosing the implementation. |
| World settings | `Game/ScrapyardSession.cs` loads content on the server in `LoadData` and sets up tracking and services in `BeforeStart`. Read the loaded values from the session and use the phase plan’s application table for chat edits. See [settings and budgets](../Scrapyard-Reimplementation-Design.md#10-performance-budgets). |
| Storage and logging | Read [persistence](../Scrapyard-Implementation-Notes.md#persistence-design-54-8) and [logging](../Scrapyard-Implementation-Notes.md#logging-design-9). The storage path uses the session name and script assembly. Test and core assemblies have separate folders. Opening a writer truncates the file. World backups and Save As do not carry these files along. |
| Reload | `Engine/Content/ContentLoader.cs` builds the registry. Check outstanding spawns, queued loot and signal selection before deciding whether live reload is feasible. [Design §12](../Scrapyard-Reimplementation-Design.md#12-left-to-the-builder) leaves that decision open. |

**World settings.** `ScrapyardSession.Settings` exposes the last verified
file. `SettingsService.Active` owns the separate runtime values.
Use the same service for writes, no-ops and resets. Apply a switch
only after persistence succeeds. The four signal ranges and timers
already update together for the next scan. Keep `Logging.Debug`
read-only in chat through Task 5. The catalogue's `ChatWritable` flag
controls both generated XML instructions and command availability.
Enable each flag alongside its runtime behaviour. File size is limited to 64 KiB including BOM.
Preserve the per-piece sample cap of 100000.

**Live switches supersede Phase 10 registration.** The server keeps
confirmed clients even while off and sends no markers until enabled.
For Task 6, distinguish a new confirmed connection from ordinary
renewals and switch confirmations. A renewal must never repeat an
admin notice. See the [v2 plan](2026-12-14-phase-11-task-5-live-signals.md).

### What Phase 10 delivered

| Task | Code | Documents | Result |
| --- | --- | --- | --- |
| 1 | `bbe964c` | `73d43c8` | Standalone `probe-02` demonstrated HUD drawing and reliable delivery with the stock client. |
| 2 | `8ed4733` | `a2a0e4a` | Theme fields, validation, inheritance and world defaults. |
| 3 | `5d43b5b` | `be6e493` | Shared `Discovered` flag on live clusters, persisted in table v2. |
| 4 | `ff7df49` | `3bf0789` | Server proximity scan and on-demand selection of eligible markers. |
| 5 | `27b5913` | `f934e90` | Registration, per-player sets, multipart delivery and recovery in memory. |
| 6 | `cefae42` | `d8672d2` | Live registration, targeted sets, HUD pulses and edge arrows. |
| 7 | `984da0a` | `8bedc7c` | Camera distance and visibility, solo player checks and cluster-end regressions. |

See [design §8a](../Scrapyard-Reimplementation-Design.md#8a-signals-hud-markers),
the [approved plan](2026-12-13-phase-10-signals.md) and the
[solo results](../Scrapyard-Implementation-Notes.md#phase-10-task-7--solo-acceptance).

- World signals default **off**. The protocol acknowledges registration
  with the switch state even when off. While off the server builds
  and sends no marker sets, including empty sets and refreshes.
  The game's checkpoint still includes the saved table.
  Phase 11 Task 3 added startup configuration.
- Themes default **on**. Authors get `Enabled`, `Label` and `Colour` only.
  Invalid fields inherit independently from the defining mod's defaults,
  then the built-ins (`true`, `Salvage`, `#FFC341`). Labels allow up to 64 UTF-8
  bytes. Standalone structures and missing or disabled themes stay silent.
- Check every 120 simulation ticks from update 1. A connected human's
  live character within 2 km of the nearest edge, inclusive in 3D,
  discovers the cluster for everyone. This runs even during placement,
  with the director off and with signals disabled. A brief pass between
  samples can be missed. Markers wait for placement to finish.
- Enabling signals later can reveal surviving unvisited clusters. A
  partial claim follows normal tracker rules. Discovery or cluster end
  removes eligibility for everyone. There is no expiry. The server
  includes markers within 16 km of the character by default. Within
  that set the active camera determines distance and visibility, even
  when the player controls a drone. A signal within 8 km of the camera
  appears for 3 seconds every 15 seconds. Refreshes keep
  the cycle. Off-screen points show an edge arrow and distance. Names
  appear above the dot near the crosshair. Distances use metres or
  kilometres with at most one decimal.
- **No v1 save migration.** `TableText` accepts only `scrapyard-table|2`.
  A v1 development world keeps its grids but loses tracking. The director
  stays off for that session. A successful save preserves the old text in
  `Scrapyard.Table.Unread` and writes a new table. Content XML remains v1.

### Protocol and session code

1. **Size and overflow agreed.** Use one reliable message up to 4096
   bytes when possible. Split larger sets into numbered parts and
   replace the client's set only when complete. Allow 64 parts per set
   (256 KiB of packet data). On overflow send an unavailable reply,
   log on both sides, hide stale markers and resume automatically when
   the complete set fits. Only loopback was tested.
2. **Registration in v2.** Reply with State in both switch states.
   A matching Confirm establishes the connection. Renew every 1800 ticks.
   Each real switch changes revision and invalidates older batches.
   A connected player receives a new set on the first successful
   enabled scan with a live body. Clear markers on death and refresh
   on respawn. A missing roster entry alone no longer drops the client.
3. **Sender and session agreed.** Leave admin `CommandWire` on 21337.
   Use 21338 for signals. Generate one GUID per connection and
   check it alongside `fromServer` on every remote reply and part.
   See the [runtime and analyzer checks](../Scrapyard-Implementation-Notes.md#phase-10-task-5--registration-and-delivery-checks).
   The server alone determines positions and discovery.

**Code to start from.** Core paths below are relative to
`mods/ScrapyardCore/Data/Scripts/Scrapyard/`.

- `Game/ScrapyardSession.cs` owns the scan and updates it after `UpdateEngine`.
  `Game/GamePlayers.cs` returns connected humans with `SteamUserId` and
  optional live position. On EOS this field holds the numeric service id.
  EOS delivery was not tested. The core shares one scan with delivery.
- `Engine/Signals/SignalScan.cs` finishes discovery for everyone before
  selection. `Select` fills a caller-owned list of `SignalMarker` values
  in live order. Only enabled delivery with an established registration
  can force a roster query on an empty table.
- `Engine/Signals/SignalServer.cs`, `SignalClient.cs` and `SignalWire.cs`
  implement the exchange. See `projects/ScrapyardUnitTests/Signals/` and
  `SignalExchangeTest.cs` for the supplied send operations. Task 6 adds
  `SignalLink` and `SignalView`, with real transport and drawing under
  `Game/Signals`. The `signal-session` case uses the real handlers.
- The [signal probe](../../tests/probes/ScrapyardSignalProbe) and
  [authoring probe](../../tests/probes/ScrapyardAuthoringProbe) live
  under `tests/probes/`. Keep their staging separate from `mods/`. Read the
  [marker sync notes](../Scrapyard-Implementation-Notes.md#marker-sync-design-8a)
  and Task 1 results before borrowing any behaviour.

### Evidence and player testing

The final Task 7 build had zero warnings or errors, 2915 passing unit tests
and 38 passing Torch cases (33 + 5), `RUN 2026-12-14T11:00:51.4707843Z`.
Raw evidence is in
`D:\Modding\SpaceEngineers\SY-Phase10-Work\Task7\Suite-20261214-115711`.
The parent folder holds filtered player logs, table extracts and
package manifests. `Camera-01` contains both corrected core variants.
The player server uses the original example from Task 6. The test
save `SY7 Pause` uses the enabled local camera build and glyph example.

The current Unlisted core matches the [Task 5 player build](../Scrapyard-Implementation-Notes.md#phase-11-task-5-live-signals).
The server and stock client both matched the staged packages.
Hendrik confirmed that the development items can retain tested packages.
Keep recording each update and verify the downloads. Hendrik
plays on the stock client. Keep the environments separate and never
run both servers together.

- **Automated suite.** From the repo run
  `powershell -File tools/Run-Tests.ps1 -TimeoutSeconds 590` against
  `SY-Torch-DevServer` only. It replaces `SYTest`. Keep files unchanged
  during the run. Retain the output including `RESULT: passed`, the actual
  `ScrapyardTestResults.txt` with its run id and timestamped Keen excerpts
  for both starts, including the first-scan lines.
- **Hands-on.** `SY-Torch-Player` uses `SYSignals` at `127.0.0.1:27017`,
  without `-testplugin`. The [Unlisted probe](https://steamcommunity.com/sharedfiles/filedetails/?id=3855806580)
  worked in single player and on the dedicated server with a reconnect.
  Check matching game versions and loaded builds again. Follow the
  [Workshop procedure](2026-12-13-phase-10-signals.md#workshop-access).
  Use the [persistent test ids](../../tools/WorkshopTestItems.json).
  Reuse the two Unlisted test items for the core and example on the
  disposable `SYSignals Earth` save. Confirm changed staging and targets
  for subsequent updates. Keep the probe item intact.
- **Live coverage.** The dedicated run covered a visit with the director
  and signals off, enabling signals on reload, range, discovery between
  pulses, reconnect, restart, a visit inside a safe zone, drone camera
  range and distance, cluster end and seated discovery. Local play
  confirmed a frozen pulse on pause and stable marker placement at
  1920 × 1080 as well as 3440 × 1440.

### What remains unverified

- During a two-player test, verify that a visit clears the marker for
  the other player. Check that the host and a remote player receive
  updates together in a player-hosted world. Also verify a new marker
  after respawn. Roster gaps have been simulated. Live EOS and
  multi-user load tests also remain open.
- See the [review findings](../Scrapyard-Implementation-Notes.md#phase-10-review)
  for the spectator-camera and rounding caveats. Light HUD and third
  person were not reported separately for the integrated display.
  The Phase 11 plan brings the dedicated non-admin command test forward
  from Phase 11a because commands will write settings and send reports.

### Working agreement

Read [CLAUDE.md](../../CLAUDE.md) before planning. Phase 10 used Codex
for implementation and Fable 5.2 for independent plan, result and
phase reviews. From Phase 11 Task 5a onward, Hendrik assigned all
independent reviews to Astra until further notice.
Keep prior reviews, player runs and Workshop approvals scoped to the
work they covered.

- Ask Hendrik about one decision at a time with a recommendation.
  Commit reviewed and approved plans before implementation. Obtain
  approval after result review and commit code and documents separately
  on `master`, without attribution lines.
- Keep pure logic in `Engine` and game calls in `Game`. Use C# 6 and LF.
  Verify game calls against the installed assemblies. Distinguish code
  readings, automated tests and player observations in the notes.
- Register in-game cases in both `GameTestList` and
  [InGameCases.txt](../../tools/InGameCases.txt). Reviewers work in
  scratch copies. Preserve the two-start evidence described above.
  Leave `Reference Addons` unchanged.
