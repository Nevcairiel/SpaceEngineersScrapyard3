# Scrapyard handoff — Phase 10 signals

## Resume with Phase 11

**Phase 10 closed on 2026-12-14.** Hendrik approved the Task 7 result,
including the change to camera range and distance requested during the
solo run after the reviewed plan (`f2280ff`). Check `git status -sb` and
`git log -5 --oneline` on `master` when resuming. No push was requested.

**Reviews.** The Task 7 result review and the independent review of
Phase 10 found no blockers. See the [review findings](../Scrapyard-Implementation-Notes.md#phase-10-review)
for the remaining roster and display checks.

**Next, plan Phase 11.** Start from the authoring tools and settings
in the [roadmap](2026-12-09-roadmap.md) and
[design](../Scrapyard-Reimplementation-Design.md). Phase 11 has no
approved implementation plan yet. For the signal behaviour, read the
[player acceptance plan](2026-12-13-phase-10-signals.md#task-7--player-acceptance-and-closeout)
and [solo acceptance results](../Scrapyard-Implementation-Notes.md#phase-10-task-7--solo-acceptance).
Hendrik chose solo testing on loopback. Keep the two live multiplayer
checks open. Confirm Workshop updates and restoration before publishing.

### What is already working

| Task | Code | Documents | Result |
| --- | --- | --- | --- |
| 1 | `bbe964c` | `73d43c8` | Standalone `probe-02` demonstrated HUD drawing and reliable delivery with the stock client. |
| 2 | `8ed4733` | `a2a0e4a` | Theme fields, validation, inheritance and world defaults. |
| 3 | `5d43b5b` | `be6e493` | Shared `Discovered` flag on live clusters, persisted in table v2. |
| 4 | `ff7df49` | `3bf0789` | Server proximity scan and on-demand selection of eligible markers. |
| 5 | `27b5913` | `f934e90` | Registration, per-player sets, multipart delivery and recovery in memory. |
| 6 | `cefae42` | `d8672d2` | Live registration, targeted sets, HUD pulses and edge arrows. |
| 7 | `984da0a` | [Task 7 notes](../Scrapyard-Implementation-Notes.md#phase-10-task-7--solo-acceptance) | Camera distance and visibility, solo player checks and cluster-end regressions. |

**The core records visits and the world switch defaults to off.**
The following decisions carry forward from the [Phase 10 plan](2026-12-13-phase-10-signals.md)
and [design §8a](../Scrapyard-Reimplementation-Design.md#8a-signals-hud-markers).

- World signals default **off**. The protocol acknowledges registration
  with the switch state even when off. When off, keep no registration
  and build or send no marker sets, including empty sets and refreshes.
  The game's checkpoint still includes the saved table.
  Admin file settings belong to phase 11.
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

### Task 5 decisions

1. **Size and overflow agreed.** Use one reliable message up to 4096
   bytes when possible. Split larger sets into numbered parts and
   replace the client's set only when complete. Allow 64 parts per set
   (256 KiB of packet data). On overflow send an unavailable reply,
   log on both sides, hide stale markers and resume automatically when
   the complete set fits. Only loopback was tested.
2. **Registration agreed.** Acknowledge immediately in both switch
   states. Try at 0, 2, 6, 14 and 30 simulation seconds until a valid
   acknowledgement, complete set or overflow report arrives. When enabled,
   wait for a live character to send the first set. Clear markers on
   death, refresh on respawn and register anew on reconnect.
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
  in live order. With delivery connected, pending and listed registrations
  keep the player query running even on an empty table.
- `Engine/Signals/SignalServer.cs`, `SignalClient.cs` and `SignalWire.cs`
  implement the exchange. See `projects/ScrapyardUnitTests/Signals/` and
  `SignalExchangeTest.cs` for the supplied send operations. Task 6 adds
  `SignalLink` and `SignalView`, with real transport and drawing under
  `Game/Signals`. The `signal-session` case uses the real handlers.
- `mods/ScrapyardSignalProbe/` is an isolated experiment. Read the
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

The Workshop core and player server are back on the corrected
default-off core. The stock client still cached the enabled core at
the restoration check. Verify its next download. Both servers are
stopped and the original player configuration is restored. Hendrik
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
  1920 × 1080 as well as 3440 × 1440. A second
  player is still needed for live shared discovery and a remote join
  on a player-hosted world. Live EOS and load testing remain open.

### Working agreement

[CLAUDE.md](../../CLAUDE.md) and [How we work](2026-12-13-phase-10-signals.md#how-we-work)
govern Phase 10. **Codex leads, implements, tests, fixes and writes the
documents. Fable 5.2 reviews independently.** Use a fresh review for
each plan, result and re-check, and a whole-phase review at closeout.
Share raw evidence for the result review. Fable does not run Torch.
Ask Hendrik one decision at a time with a recommendation. Get his
approval after plan review, commit the plan before implementation, then
get his approval after result review and commit code and documents
separately. Push only on request.

---

## Phase 9 reference — loot and datapads

The numbered sections below describe the end of Phase 9. Use the
checkpoint above for current progress, table compatibility, player
testing and review roles. In particular, the v1 reader requirement in
§3 and §6 and the former agent assignments and duplicate runs in §7
were superseded.

Written 2026-12-13, when phase 9 was done: its ten tasks, two reviews of the whole phase
and Hendrik's run by hand. For whoever plans and builds phase 10 and the phases after it,
without having been there. It says what stands, what to build on, what was decided, where
the game bites, and what is open. Facts and numbers are not repeated here: they are in the
design, the notes and the roadmap, and this document says where. It replaces the handoff
after phase 8; what of it still holds is here, mostly word for word, and the file was
deleted (it is in the git history, last at `d37db4d`).

## 1. Where things stand

- Phases 1 to 9 of the roadmap are built. Phase 10 (signals) is next and has no plan yet.
- What the game does by itself now: the director looks at the players on planets, and when
  one has travelled far enough it picks a theme, looks for a site in a ring around them,
  plans and spawns a cluster there (design §5.1, §5.2). **A few ticks after a cluster's
  spawn has ended, its containers are filled by its loot rule sets, and story datapads
  are added to some of them** (design §4.2, §7). `/sy director` says what the director is
  doing, `/sy director on` and `off` switch it for the session. It is on by default.
  Clusters are tracked and saved as since phase 7; nothing of the director and nothing of
  loot is saved.
- Loot in three sentences: it only adds, to a block's first inventory, and tops up what
  is there; what a container should not keep from its prefab is taken out before the
  spawn by a processing rule, `<ClearInventories>`; a block on a grid a player has
  claimed is never filled.
- Not there yet: no signals (phase 10), no settings file, no log file of the engine's own
  and no authoring tools (phase 11); every setting is a default in code.
- Tests: 2673 unit tests; 36 in-game cases on the Torch dev server over two sessions of the
  server (31 in the first, 5 in the second), about 200 s of the server and a little more
  for the whole run. Build with 0 warnings.
- Tried by hand: Hendrik's run of 2026-12-13 in single player after the last task, by the
  list of section 6, point 2 ("all looks good"), without a second client: that an
  inventory's change reaches other clients is the game's own and needs no confirming
  (Hendrik). Never tried: a dedicated server with a real admin and a player who is none. That
  run is postponed until the mod is uploaded (Hendrik, 2026-12-12).
- `origin/master` stands at `2011ddf` (after task 8); the commits since are not pushed.
  Pushes only when Hendrik asks.

## 2. What to read, in this order

1. `docs/plans/2026-12-09-roadmap.md`: the phases, and under *Open points that belong to a
   phase* every open point with its phase. *Found in phase 9* is the list this phase left.
2. `docs/Scrapyard-Reimplementation-Design.md`: the design, kept as built. For phase 10:
   §8a (signals), §8 (the record's signal field), §4.2 (`Signal` on themes and defaults),
   §9, §10. For loot as built: §4.1 (the validation list), §4.2 (*Processing rule set*,
   *Loot rule set*, *Datapad set*), §6.2, §7 point 2, §8. §12 lists what the design
   leaves to the builder.
3. `docs/Scrapyard-Implementation-Notes.md`: what the game does, read in its code or
   measured. For phase 10: *Marker sync*, *Persistence*, *Admin commands*, *Testing and
   tooling*. For loot: *Loot*, whose blocks are headed by task and say which statements
   are superseded (the game's `Clear()` is described there and no longer used). For
   anything on the director: *Director*, *Safe zones*, *Terrain sampling*.
4. `docs/plans/2026-12-13-phase-9-loot-and-datapads.md` only for history: how each task
   went and its "Done" notes. Its header says which of its texts were overtaken (tasks 3
   to 7 describe a loot that emptied blocks; tasks 8 and 9 took that out). Nothing in it
   is needed that is not in the three above.

## 3. The code to build on

All under `mods/ScrapyardCore/Data/Scripts/Scrapyard`. `Engine` is plain logic with unit
tests (it may import only `System…`, `VRageMath…` and `Scrapyard.Engine…`); `Game` holds
every call into the game.

**The director** (`Engine/Directing`, the game's side in `Game/Directing`)

| What | Contract |
|---|---|
| `Director` | `Director(content, table, world, factions, gameChecks, spawn, settings, master, log)`: `spawn` is the runner's `Spawn`, `master` draws each job's seed and each chance roll and nothing else, `log` gets whole lines with the prefix. `Update(sampleBudget)` once per tick after the table's tick: steps the jobs in every update, on or off, applies landings and outcomes, and, when on and the table's tick is a multiple of `RunIntervalTicks`, runs: reads the players, makes a record for each new identity, evaluates up to `PlayersPerRun`. It returns the work it did, which can pass the budget. `Enabled` (on at the start): off cancels every job that has not begun to spawn, without a retry delay and with the attempt left open, lets a begun spawn finish and land, ends every wait for a slot, keeps points, retries and cooldowns; while off nobody is evaluated (a landing still reads the players, for the place of the one it lands for). `Unload()` drops every job without a line; no spawn callback reaches a job afterwards. `Update`, `Enabled` and `Unload` never throw: what throws is logged as a `Scrapyard: error:` line held back per kind of place (ten kinds) for `ErrorRepeatTicks` (3600), at most one line a call. `Players`, `Jobs`, `Themes` (attempts and spawns per theme key) are its own lists: read, don't change. Its clock is `ClusterTable.Now`, which it never ticks. Nothing of it is saved. `MinPlayerDistance` and `MinGridClearance` are read when it is made, the other settings live. The class comment has the rules in full (landing, waiting, cooldown, calls from within). |
| `DirectorSettings` | 18 values with their defaults in code and a doc comment each; no file is read. `Warnings()` checks two things only (`AreaRadius` below `MaxSpawnDistance`; a heading life not above the gap between two evaluations, with which ordinary evaluations set no direction; a player who waits for a slot is looked at sooner and can get one if the slot comes free in time). The table is in design §5.1. |
| `IDirectorWorld`, `PlayerState`, `PlanetGround` | What the director asks of the world. `Players(into)` appends every connected human player: identity id, name, alive, position, in a safe zone, planet (entity id, 0 for none). `Planet(id)` gives centre, average radius, `PlanetInfo` and `ITerrain`, or null. |
| `PlayerTravel`, `Travel` | A player's record, by identity id, for the session: travel point and its planet, first attempt used, attempt open, evaluation and retry ticks, the way of the heading (`From`, `Heading`, `HeadingSetAt`, `NotedAt`), the wait for a slot, the cooldown, the last job and the last outcome in words. `FirstUsed` and `HasPoint` are set only when a landing or a "nothing this time" is applied. `Travel.AlongSurface` is the arc at the planet's radius; `FarEnough` takes a missing point, another planet, a point at the centre or a radius not above 0 as far enough; `Note` wants a unit `up` and adds slow travel up until `TravelSeen`. |
| `ThemePick` | `From(content, planet, random, without)`: by weight among the themes whose conditions hold on the planet, gone over in ordinal key order; one number drawn; null when none is left. `ThemeDraw(content, planet)` is the same pick for a placement job, which may have to pass over themes whose content can't be rolled: it gathers and orders the themes once, `Next(random)` draws as `From` would without the themes taken out, `Drop(theme)` takes one out. The draws are those of `From` called again and again (compared over 198,020 draws in the review), so a recorded seed gives the theme it gave. |
| `CandidateRing` | `Centre(player, planetCentre, planetRadius, heading, nearest, farthest, random)`: three numbers drawn per call; the point lies at the average radius, so it is taken to the ground before a straight distance is measured; ahead is the most likely direction, even without a heading. Never throws; its comment lists the inputs that give a point that means nothing. |
| `ISiteCheck`, `SiteCandidate`, `SiteChecks` | A check has a `Name` (one word for log and status) and `Refuse(candidate)`: null or why. Asked for each candidate with its radius bound, and again with the plan at the hand-over to the runner. The engine's own two are `PlayersCheck` and `ClustersCheck` (live records with the clearance, ended entries and `Reservations` by overlap); the game's are `GridsCheck` (one query of the pruning structure, every cube grid with physics by its world box) and `SafeZonesCheck` (its own distance test; `InEnabledZone(point, buffer)` is also what the world uses for a player). A further check is a class and an entry in the list the session gives the director. |
| `PlacementJob`, `PlacementParts` | One attempt: `PlacementJob(id, player, seed, from, heading, planet, parts)`. The theme and candidates come from a generator of the job's own, the content from the seed itself, so the same seed and answers give the same site however the work is stepped. `Step(sampleBudget)` returns the work it counted (it does one thing at least; 0 for a job that spawns or has ended); `Cancel(why)` does nothing to one that spawns. `State` (Running, Spawned, Failed), `Failure`, `Theme` (null before the first step), `Candidates`, `Spawning`, `Job` (the spawn job). A job that spawns ends in the spawn's callback, not in a step. Neither `Step`, `Cancel` nor the callback throws. |
| `PlanExtent` | `Of(plan)`: from the plan's centre to the farthest corner of any piece's measured box, at least the plan's `Radius`; what the checks at the hand-over use, so an overhang counts. |
| `DirectorStatus` | `Header(director)` and `Lines(director, table, places, planet, requester = 0)`: the lines of `/sy director`. Only reads: no record made, nothing drawn or logged. Its lines are at most its own 1900 bytes. The lines are in the notes, *Admin commands*. |
| `GameDirectorWorld` | The game's `IDirectorWorld`, game thread only. Follows the planets that come and go; `PlanetCount`; `PlanetAt(position)`; `Unload()`. A player's planet is the kept planet whose gravity reaches them and whose average-radius surface is nearest. `Players` and `Planet` share scratch lists with the director's run and drop a closing planet when asked. |

**Loot** (`Engine/Loot`, the game's side in `Game/Loot`; new in phase 9)

| What | Contract |
|---|---|
| `LootQueue` | `LootQueue(content, table, world, settings, log)`. `Add(cluster, plan, outcomes)` takes a cluster whose job has ended (the runner calls it; pieces that were not added are passed over, and nothing is taken while loot is off). `Update()` once per tick, after the runner: a cluster is begun when the table's clock is more than `OwnSplitFrames` past its hand-over, its pieces in plan order; a tick spends `LootSettings.ContainersPerTick` units, one for a piece begun (rule set found, blocks listed and sorted, rolled, in one go), one for every block the roll picked, one for taking out a cluster whose record is gone. Before every call to the world it asks the table: the record is live, the grid is in it under that piece and not claimed. `IsPending(cluster)` from the hand-over until the cluster is through. `Unload()`. It writes one summary line per cluster and an error line for what failed (notes, *Loot*; design §9). `Update` and `Add` never throw. Nothing of it is saved. The class comment has the rules in full. |
| `LootRoll` | `Of(ruleSet, blocks, datapadSets, used, random)`: for the blocks of one piece, which blocks each rule fills and which get which datapad. Rules in the order written, a later rule among the blocks no earlier one picked; `used` is the cluster's stories so far. The order of draws is in its class comment and held by tests with a scripted generator. |
| `ILootWorld`, `LootBlock`, `LootResult` | What the queue asks of the game: `Blocks(grid, into)` lists a grid's blocks that have an inventory; `Fill(block, containerType)` answers `Done`, `NothingGenerated`, `Gone`, `Claimed`, `NoContainerType` or `Failed`; `AddDatapad(block, title, body)` says whether it went in. There is no call that empties anything. |
| `GameLootWorld` | The game's side, game thread only: `GameLootWorld(isPlayer, log)`. A block is found again at every call by its grid's entity id, its `Min` and its fat block's id, and the grid's owners are read afresh; a fill is told by the sum of all item amounts before and after the game's `GenerateContent` (more: `Done`; the same: `NothingGenerated`; less: `Failed`). |
| `LootSettings` | `ContainersPerTick` 25; 0 or below turns loot off. |
| `ValueResolver.LootFor(piece, anchor, theme)` (`Engine/Content`) | Which rule set a piece gets: its own or its profile's, else the theme's, and with no theme the loot of the defaults of the anchor's mod. |

**Processing** (`Engine/Content`, `Engine/Prefabs`, `Game/Spawning`; changed in phase 9)

| What | Contract |
|---|---|
| `ProcessingRuleSet` | `RemoveBlocks` and `ClearInventories`, lists of rules that both derive from `BlockSelector` (`Name`, `Type`, `Subtype`; exact, every one that is set must match). A clearing rule with none set picks every block. |
| `BlockRemoval` | `For(...)` and `Matches(...)` take a `BlockSelector`: the one matching function for both kinds of rule, for measuring and for building. |
| `PieceMeasurer.Measure(prefab, structure, removed, cleared, problems)` | Measures without the removed blocks and says in `GridMeasure.Cleared` what the clearing rules pick. |
| `PieceBuilder.EmptyInventories(block)` | Takes the items out of every inventory a block's builder carries (components and nested aggregates, a production block's input and output, the old `Inventory` field of eleven builder types). Applied to the cloned builders on the worker, before blocks are removed. |
| `UnknownNameScan` | Reports every attribute and element the content's XML does not know; of the `xsi` prefix only the four schema instance attributes pass. |
| `DatapadText` | `MaxBodyLength` 999, `MaxTitleLength` 250, `MaxBytes` 900, `Clean`, `HasSurrogate`: the datapad rules of the content (design §4.2). |
| `IGameData.ContainerType(name)` | `Missing`, `WithoutItems` or `WithItems`; the validator leaves out a rule on either of the first two. |

**The cluster table** (`Engine/Tracking`)

| What | Contract |
|---|---|
| `ClusterTable` | The records and the rules. `Now` is the engine's clock, a count of `Tick()` calls, saved; `NextId` and `TakeId()` give ids never given twice in a world. `Live` is the table's own list of `ClusterRecord`s in the order they were opened: go over a copy where a cluster may end meanwhile. `Ended` is the `EndedCluster` entries, oldest first; `Tick()` forgets those older than `TrackingSettings.EndedClusterMemoryTicks`. `Open(id, plan)` makes a record that is `Placing`; `Add`, `Placed`, `Discard`, `Remove`, `Untrack`, `SetClaimed`, `SetOwnable` do nothing for an id nothing knows, and `Add` nothing for a grid already tracked. `Find(entityId, out grid)` and `Cluster(id)` look up. `Counts(record)` and `Counts(record, grid)`: a grid counts when it is ownable and not claimed, or in an `OnlyUnownable` cluster. A cluster that is not `Placing` and has no grid that counts ends at once: its ended entry is made, its grids are dropped, `ClusterEnded` is called. **`HoldEnds()` and `ReleaseEnds()`** (phase 8): between them no change ends a cluster; the release looks at each cluster noted, once, on the state the changes left together. `CountNear(point, radius)` counts by centres every live cluster and the ended entries; its comment says who can meet a live one that no longer counts. `Loaded(inWorld, claimed)` brings a read table to the world. `GridDropped` and `ClusterEnded` are called with the table in its final state; a handler that throws does not leave a change half done (`Calls.Each`). Not guarded: `Open` with the id of a cluster that ended or was discarded, and `TakeId` at `long.MaxValue`. |
| `ClusterRecord`, `TrackedGrid`, `EndedCluster` | The saved fields (design §8). Not saved: `ClusterRecord.Placing` and `TrackedGrid.Claimed`. `TrackedGrid.Grid` is the prefab index, -1 for a part of the engine's own split. `ClusterRecord.Theme` is null for a structure spawned alone; `Structure` is the anchor's. |
| `TableText` | `Write(table)` and `Read(text, out error)`, version 1. `Read` never throws; null with an error that names the line. It reads its own version only: a field added to the table (the signal's, phase 10) raises `Version` and reads the older one. Phase 9 added none. A text cut exactly at a line end is read as a shorter table. |
| `TrackingSettings` | Constants: `EndedClusterMemoryTicks` 36000 (ten minutes; an hour until 2026-12-13), `OwnSplitFrames` 2. |

**The tracker and the session** (`Game`)

| What | Contract |
|---|---|
| `ClusterTracker` (`Game/Tracking`) | Feeds the table from the game. The constructor sets the table's `GridDropped`, listens to every grid the table has, and drops from the table a grid that is not in the world. `Expect(cluster, plan)` when a job is made; `Arrived(tag, piece, grids, ownSplits)` from `PieceHandle` in the spawn's callback, by prefab index, which opens the record when the tag's piece is 0; `Ended(cluster, anchorSeen)` when the job leaves the runner (`Placed`, or `Discard` when no step saw the anchor). `Update()` once per tick before the director and the runner: ticks the table and asks the noted grids for their owners. **Since phase 8 it holds the table's ends** (`HoldEnds`): over its asking pass, whose answers are one batch, released when the pass is done; and, since the phase's review, from every close and every split (own or not) until the release in its next update, which first asks the cluster's other watched grids for their owners, whether the game has told of a change or not (reading `SmallOwners` makes the game recalculate on the spot). So a cluster ends only in the tracker's update, never inside an event of the game, and by the sum of what happened since the last update, not by its order: two changes of owner, a grid the game splits into three at once, or a grid given back just before another closes. A cluster that has really ended ends one tick later than the event. A part of an own split that is marked for close when the tracker hears of it is not taken, and a watched grid found marked for close in the asking pass leaves the table. An end's handler that throws at the release is logged and loses its own call. `Unload()`: no event changes the table afterwards. `Text()` and `static Load(text, inWorld, claimed, log, out unread)` for saving and loading; `Load` never throws. `static Claimed(grid, isPlayer)`. Every handler catches and logs `Scrapyard: error: …`. `Variable` is `Scrapyard.Table`, `UnreadVariable` `Scrapyard.Table.Unread`. |
| `ScrapyardSession` (`Game`) | Owns everything for a session. Statics, all null on a client and outside a session: `Content` and `Prefabs` from `LoadData`; `Tracking`, `Spawns`, `Loot`, `Director` and `Commands` from `BeforeStart`. `static UpdateEngine(tracker, director, runner, …)` is one tick of the engine and is what the in-game cases run too; its longer form takes a `LootQueue` and what to do with what its update throws. Message handler on id 21337, registered in the first update. When the engine did not start, an admin's command is answered with `NotRunning`, anyone else's with nothing. |

**When the engine starts, and the order of things.**
- `LoadData()`: the prefab loader, the content, the placeholders, the warnings about world
  settings.
- `BeforeStart()`: `OwnerCheck`, then the engine starts: it reads `Scrapyard.Table` (a
  value that is not a string is logged as an error), makes the table with
  `ClusterTracker.Load`, then the tracker, the loot queue with its `GameLootWorld`, the
  runner (which is given the queue), **the director, then the command server**, which
  gets the director, its world and the queue's `IsPending`. The director has a guard of
  its own: one that cannot start is logged and leaves the commands running without it
  (`/sy director` then answers `the director is not running in this session`). It is not
  started on a table that could not be read. If anything else throws, the error is logged,
  the director is unloaded again, and the engine spawns and tracks nothing in that session;
  with no tracker nothing is saved over the world's table. Nothing uses `Spawns` or
  `Commands` before the first update. A started director writes `Scrapyard: director: started, on, <n> planets`, once.
- Each update, in a frame (notes, *Background work*): the game's callbacks first; then the
  session's before-simulation update, `UpdateEngine`: the tracker's `Update`, the director's
  with the tick's whole budget of work (`SpawnSettings.SamplesPerTick`), the runner's with
  the work the director did, so the plans of commands get what is left, then the loot
  queue's; each in its own `try`, logged when the error changes or once in 3600 updates. Then the testing mod's
  component, the simulation, the after-simulation.
- `SaveData()`, at every save: sets `Scrapyard.Table` and, if there was one, the text that
  could not be read. Nothing else: nothing of the director, nothing of loot. It catches and logs: that
  save then has the table of the save before it.
- `UnloadData()`: the variables are taken out first, on every machine; then the client, the
  command server, the director and its world (nothing hands the runner a plan afterwards),
  the tracker (before the runner, so that the grids the runner's cancelled jobs close
  change no table), the runner, the loot queue, each in a guard of its own and its static
  cleared whatever the one before did, and last the message handler.

**From a plan to grids**

The rows of `PlaceholderPool` and `PrefabLoader` are phase 7's, their files unchanged
since; the others were corrected for phase 8 (the held parent, design §6.1; the shared
work of a tick, design §10) and, `SpawnRunner` and `PieceBuilder`, for phase 9.

| What | Where | Contract |
|---|---|---|
| `SpawnRunner` | `Game/Spawning` | The one entry. `Spawn(plan, owner, done)` takes an id from the tracker's table, calls `Expect` and returns the `SpawnJob`. `PlanAndSpawn(rolled, planet or ITerrain, site, owner, done)` plans first; its log line names theme or structure, seed and site in full. `done` is called once, on the game thread, in the update the job ends, never after `Unload`; a `done` that throws is logged and the others are still called. A plan's `done` is called exactly once, also when making its job throws (logged as `ending the plan of …`). Every line goes through the runner's log guarded: a log that throws loses its line and changes nothing else; what is logged is logged after the state it reports has changed. A plan step that throws ends the plan as not planned (`planning failed unexpectedly: …`); a spawn step that throws cancels the job with its reason, and it leaves like any ended job. Constructors: `(factory, tracker, loot = null)`, `(factory, starts, tracker)`, `(factory, starts, tracker, log, loot = null)`; the tracker is never null. **With a queue, every job that leaves the runner is handed to it** in `Update`, right after the tracker heard of the job's end and before the failure lines and every `done`, so whoever is called back finds the cluster pending; a job cancelled at `Unload` is not handed over. A runner without a queue spawns clusters that get no loot (what a case's own runner does). `log` gets every line of the runner, whole, with the `Scrapyard: ` prefix; the others write into the game log. `Spawn`'s `done` is an `Action<SpawnJob>` and may be null. `PlanAndSpawn`'s `done` is an `Action<ClusterPlan, SpawnJob, string>`: plan and job with a null reason when the job has ended, or neither plan nor job and the reason when the cluster can't be there. `Update(workDone = 0)` once per tick, from the session's `UpdateEngine`, after the director: `workDone` is the work the director did in the tick, and the plans get what is left of `SpawnSettings.SamplesPerTick`, each plan job charged its `PlanJob.Cost` (a spot counts by its terrain samples, and as 1 when it took none), none stepped when nothing is left; the jobs are stepped all the same. `Spawn` is also what the director is given as its spawn; jobs of commands and of the director share the block budget, and only the director's count in `MaxSpawnsInFlight`. `Unload()` at the end; `Unload` cancels every job, and grids that still come for one are closed; a job whose cancel or end throws there is logged and the others are still cancelled. `Spawn` makes the job before it calls `Expect`, so a job that can't be made leaves no expectation. |
| `SpawnJob` | `Engine/Spawning` | `SpawnJob(plan, owner, factory, cluster)`; `Cluster` is the id it starts its pieces with. Order and failure rules: the anchor first and alone, each other piece once the anchor and its parent are `Added`, no more blocks started in a step than the budget (the first piece of a step whatever its size). `State` (Running, Done, Failed), `Outcomes` (one `PieceOutcome` per planned piece: Waiting, Started, Added, Failed, Skipped), `Failures` (one line per failed piece, `<structure key>: <why>`, then a cancel's reason), `StartedBlocks`. A piece not in the world `SpawnSettings.PieceTimeoutTicks` steps after its start has failed. A piece that fails takes what hangs on it along (Skipped). A job is Failed only when its anchor failed or it was cancelled. `Cancel()` and `Cancel(why)` discard every piece a step has not seen in the world; what a step has seen stays. A piece whose discard throws fails all the same, its failure saying that its discard threw; the pieces after it are still discarded, the job is Failed, and then the first exception leaves `Cancel`. A step that saw the anchor as `Added` means the cluster stays. **Since phase 8 a step also sets `IPieceHandle.KeepHeld`** on every piece that is Started or Added: true while a piece pinned on it, directly or through other pinned pieces, is Waiting or Started; from the step that starts the piece, and a cancel lets every piece in the world go (`KeepHeld` false) and discards those only started. A handle that throws there keeps no other from being told. |
| `IPieceFactory`, `IPieceHandle`, `PieceTag` | `Engine/Spawning` | What the job sees of the game. `Start(PlannedPiece, owner, PieceTag)` never fails at once and gives a handle with `Progress` (Working, InWorld, Failed), `Failure` (why, when Failed) `Discard()` (closes the piece's grids now or when they come; safe in any state) and, since phase 8, `KeepHeld` (while true, a piece in the world that is not static is kept where it came, at rest; safe in any state). The tag is the cluster and the piece's index in the plan. The unit tests use `FakePieceFactory`. |
| `PieceFactory`, `PieceHandle` | `Game/Spawning` | The real ones. A handle goes: builders made on a worker (`MyAPIGateway.Parallel.Start`), a wait for a placeholder, the game's `SpawnPrefab`, grids in the world, held in place while a loose piece waits for ground, and, since phase 8, any piece without a static grid, a pinned one too, while `KeepHeld` is true: it is put back where it came into the world, not where it has moved to since, and one told to stay after it was let go goes back there (the factory looks at it again). A piece with a static grid is never held. Its live grids are private to it. `PieceFactory(loader, placeholders, tracker)`; `Update(log)` once per tick, from the runner, lets waiting pieces take a placeholder, earliest first, and holds the held ones; a piece whose update throws fails alone and is let go. The log given to `Update` is the factory's log from then on, also for its handles; a log that throws loses its line. `PieceHandle(…, log, reopen)`: what throws in the game's callbacks (its arrival, the completion of the building) fails the piece through `Broke`, its grids closed, and is then logged through that log; nothing of it reaches the game. The arrival gives the placeholder back first, before anything that can throw; `PlaceholderPool.Return` frees it before it empties it. `PieceHandle` tells the tracker of its grids in the callback, by prefab index, then asks for the disconnect check of the grids that lost blocks. A piece that breaks once in the world has its grids closed but stays `Added` in its job. |
| `PieceBuilder` | `Game/Spawning` | `Build(StructureDef, grids)` makes a piece's builders from the prefab's own, on a worker: clone, empty the inventories the clearing rules pick, remove blocks, reset what the file carries over. Nothing else is written into a builder. `BuiltPiece.Grids` leaves out grids that processing emptied; `PrefabIndex` gives each of them its index in the prefab, `LostBlocks` whether it lost blocks. |
| `PlaceholderPool` | `Game/Spawning` | The 30 empty prefabs of `mods/ScrapyardCore/Data/Prefabs/ScrapyardPlaceholders.sbc`. `Take(grids)` puts the builders into a free placeholder and gives its name, or null when none is free; `Return(name)` empties it. `Missing` counts placeholders the game does not have. |
| `PrefabLoader` | `Game/Prefabs` | `Acquire(name)` gives a prefab's grid builders, loaded if need be, and `Release(name)` ends that use; counted per prefab file, safe on any thread. A file is unloaded with its last use, and only when the loader made the game load it. The only place that makes the game load or drop a prefab. |
| `SpawnSettings` | `Engine/Spawning` | Constants for now: `BlocksPerTick` 1000, `SamplesPerTick` 500 (the tick's work for the director's jobs and the runner's plans together), `PieceTimeoutTicks` 600. |
| `PlanJob` | `Engine/Planning` | As in phase 5, with `Cost` since phase 8: the work its steps did, a spot counted by its terrain samples and as 1 when it took none, counted only when the spot is done. It is the one number the runner and a `PlacementJob` charge against the tick. A scatter distance from about 1e14 m no longer hangs it. |

**Owner and world settings.** `OwnerCheck.Apply(registry, IFactions)` takes out every
theme whose `Owner` faction does not exist or has no founder; the session calls it in
`BeforeStart`, since the game makes the factions after `LoadData`. `GameFactions` is the
game's side of `IFactions` (`FounderOf(tag)`). `GameSetup.Warnings(...)` gives the lines for
the four world settings; the session logs them at load.

**Commands**

- `Engine/Commands`: `AdminCommands.TryParse` (syntax; `here`, `at <x> <y> <z>`, `at <GPS
  entry>`; `CommandKind.Director` with `AdminCommand.Switch`, a `bool?`), `ClusterList`
  (the lines of `/sy clusters`, over a copy of `Live`; the bearing, north being the pole
  at world -Y; a record whose centre is not a finite number is left out of the totals and
  named in a line of its own; `[loot due] ` after the id while the `lootDue` it is given
  says so), `SpawnReply.Lines(plan, job, rejection)` (what a spawn command answers at
  the end, with the cluster's id), `ContentLookup.Key` (an id as typed to a key, with the
  error to show), `SpawnPlace.Ahead`, `CommandWire`. A parser error repeats a wrong word
  cut to 40 UTF-16 units (`Echo`); an id of content is repeated whole.
- `CommandWire`: a message is a ticket, a line break and the text, at most `MostBytes`
  2000, and a client drops a longer one without a word. `TicketLength` 16 is what
  `NewTicket` makes; `MostLineBytes` is the room a line has beside it, 1983. `Fit(line,
  most)` cuts at a character and ends in `…`; it is the only fitting function.
- `Game/Commands`: `CommandClient` exists wherever a player can type: it hooks
  `MessageEntered`, takes `/sy` lines out of the chat and sends them to the server with
  its ticket; what its handling of a line throws is logged, not given to the game.
  `CommandServer(content, factions, spawns, tracker, isAdmin, director = null, world =
  null, lootDue = null)`; `Receive(data, sender, reply)` asks whether the sender is an admin and unpacks;
  `Run(text, sender, reply)` runs a line without asking (sender 0 is the server itself or
  a test; it is what tests call) and **fits every line it answers with** to `CommandWire.MostLineBytes`,
  late lines of a spawn or a plan too; the host is shown the same text. `/sy repeat` turns
  a record into a theme or structure command with its seed and site, and refuses a record
  whose site or centre is not a finite number. A new command is a new `CommandKind`, its parsing in `AdminCommands`, and a branch in `CommandServer`.
- The lines of every command, and what was tried and taken out, are in the notes, *Admin
  commands*; the commands in design §9.

**Tests**

- Unit tests: `projects/ScrapyardUnitTests`, one folder per engine folder; `Directing` has
  the director's (`DirectorTests` with `FakeWorld`, `CountingRandom`, `Meet`, `Known`,
  `RecordsText`; `DirectorStatusTests`); `Loot` has the roll's (with `RandomScript`, a
  generator that checks method and bound of every draw) and the queue's (a fake
  `ILootWorld`); `Content` has the loot, datapad and processing rules
  (`LootAndDatapadTests`, `PrefabRuleTests`), and `Content/Complete/Expected.txt` is a
  dump of a whole registry that changes with every field a definition gains.
- In-game cases: `mods/ScrapyardTests/Data/Scripts/ScrapyardTests/Tests/Cases`, listed in
  `GameTestList.First()` and `Second()`. A case is an `IGameTest`: `Name`, `TimeoutTicks`,
  `Update(GameTestContext)`, called once per tick until it returns `Passed` or `Failed`
  (with `context.Message` saying why). Its place in the list is its place in the run; it
  removes what it made, except what the first session hands to the second. The test world
  loads the testing mod in place of the core; the core's scripts and its `Data/Prefabs`
  reach it through links (`tools/Link-Mods.ps1`). The world is offline, so every player is
  an admin, and it has no player at all in a run, so a player line of the director is
  seen in the game only for a made-up player (`commands-spawn`, through its own server).
- The session's own director runs in the test world, with nobody to place for. **The run
  wants exactly one `Scrapyard: director: started, on, <n> planets` line in each session
  and fails on any other line of the session's director**, a warning among them, and on
  any `Scrapyard: error:` line. A case that needs a director makes its own (its own table,
  tracker, runner, world and log, written after the case's own prefix) and unloads it
  before its runner and tracker in every path.
- Every case that spawns through `ScrapyardSession.Spawns` leaves an ended entry in the
  session's table for the ended memory. So a case never asserts a count on the session's
  table: it asserts by cluster id, or works on a table of its own.
- Patterns worth copying. From phase 7: `TrackingTest` (its own table, tracker and
  runner, a runner log of its own to assert the errors it provokes, a wrapped factory;
  every part fails on an error line in that log it did not provoke); `ClaimTest` (the
  world's one player identity, `ChangeOwner`; a part through the session's own tracker);
  `SaveReloadTest` and `HalfClusterTest` (a first-session case that notes with
  `SessionNotes`, a second-session case that checks the session's own table by id);
  `PiecesStandTest` (parts that each spawn, wait and check); `ClustersStandTest` (writes
  what it measured to a file in the mod's storage; limits instead of exact numbers where
  physics decides). From phase 8: `DirectorTest` (a
  director of the case's own on real ground with made-up players) and
  `DirectorMeasuredTest` (its times and counts); `RunnerBlockBudgetTest` (a fake
  `IPieceFactory` with pieces of known block counts, since the runner needs the real
  tracker and has no unit test); `HeldParentTest`; `SplitThreeTest`; in `CommandsTest` a
  `CommandServer` of its own with a fake admin check, a world that counts its reads, and
  steps that send a line through `Receive` with a ticket and check that it packs and
  unpacks. From phase 9: `LootCase` (shared helpers: sites found by trying directions,
  the hangar's containers by name, a grid made from the case's own builders, an
  inventory's contents as text); `LootWorldTest` (the game's side alone, with handlers on
  an inventory's events that add, remove or throw); `LootFilledTest` (through the
  session's own runner and queue: the case adds its sets to the session's registry and
  takes them out when its clusters have left the queue); `LootInterruptedTest` (a queue of
  the case's own with one unit per tick, so that what happens between two blocks is
  fixed to the tick); `LootNotAfterLoadTest` (first and second session);
  `ProcessingClearsTest` (data cleared by kept references, then made into grids). The
  testing mod has a container type of its own without items (`Data/ContainerTypes.sbc`).
- **A case does not dispose its suspended iterator**; it clears the reference (section 5).
- To run: `tools/Run-Tests.ps1 -TimeoutSeconds 590`; the last line is `RESULT: passed` or
  why not (notes, *Running the tests*). **A case added to or taken out of `GameTestList`
  is added to or taken out of `tools/InGameCases.txt` too:** the run fails when a
  session's result does not name exactly the cases listed there, each once (the checks
  are in `tools/RunChecks.ps1` and can be fed made-up reports). The server reads the mod's files as they lie:
  **nothing that changes files (a reviewer's mutations, a developer) may run while the
  in-game suite runs.**

## 4. Decisions, and who took them

From phase 7 and before, still binding; the reasons are in the design at the places named:
no grid marker, the record lists its grids by entity id (§8); the record is opened when the
anchor's grids arrive (§8); a cluster without a theme is tracked like any other; the engine
counts its own time (§5.4); exceptions are guarded (notes, *Logging*); a table that cannot
be read is kept as `Scrapyard.Table.Unread`; an ended entry keeps no seed; the table stays
a world variable though every client receives it; an owner faction founded by a player is
not the engine's concern; north is the HUD Compass mod's, world -Y; the game's
`SpawnPrefab` creates the grids from 30 placeholders; no spawn protection (open, phase 12);
the engine never creates a faction, and a theme whose faction is missing is disabled
(§6.3); a loose piece on the terrain is held until it has ground, and parents come before
children, nothing before the anchor (§6.1); a command's cluster comes ahead of the admin;
`/sy theme` and `/sy structure` take `seed`, `at` and `here`, `/sy clusters` lists and `/sy
repeat` repeats (§9); a structure alone is a cluster without a theme, owned by the faction
its mod's defaults name; replies carry a ticket; an external cleanup goes by the owner
faction or reads the table as of the last save (§13); the engine places by its own rules
and does not copy MES or vanilla placement; a clean engine and a one-time conversion of
the old content.

Taken in phase 8, by Hendrik unless marked:

- **Nothing of the director is saved.** The records are of the session; after a restart
  every player is new and gets a first attempt without the chance roll. One cluster per
  player and restart is wanted. The task was first built with saved records and taken out
  uncommitted; what it found is in the notes, *Persistence* (design §5.1, §8).
- **Players are known by identity id,** not Steam id.
- **Spawns are distributed fairly:** a player refused for a busy slot waits, and the
  longest wait goes first (design §5.1). A busy slot sets no retry delay.
- **A cooldown** after a cluster landed for a player (`SpawnCooldownTicks`).
- **The heading** adds up slow travel, is cleared by a change of planet and ends
  `HeadingLifeTicks` after it was last set; a note that long after the last one starts the
  way anew (the last by the main model, told to him). A respawn within the heading's life
  gives a heading from the place of death, and a respawn far away counts as travelled: both
  stay.
- **No second check before the anchor:** the last check is at the hand-over to the runner,
  2 to 5 ticks before the first grid.
- **A job whose planet goes while it runs is not stopped.**
- **`MaxSpawnsInFlight` stays 1** (a job held the slot 3 to 28 ticks of a run interval of
  60), and **jobs of admin commands do not count in it.**
- **Site checks beyond players, grids, safe zones and clusters: none now.** `ISiteCheck`
  is the place for more (water, dug ground, vegetation were looked into in task 1; notes).
- **A pinned piece on a loose parent: the parent is held.**
- **The `Loose` profile of the example content at 12°,** in a commit of its own.
- **The memory of ended clusters is ten minutes,** after his run by hand.
- **The run on a real server is postponed** until the mod is uploaded.
- **The retry delay stays 60 s;** he asked why a failed attempt waits a minute, the run by
  hand gave no reason to change it, and it is not finally decided (section 6).
- **A repeated error line of the director comes once a minute** (3600 ticks); asked what
  it covers, he let it stand.
- **How much the director writes into the game log stays until phase 11.**
- **No command answer is dropped by the wire:** every line is fitted; an id of content is
  repeated whole (a cut at 200 units was built and taken out). Approved after four reviews.
- The main model's, accepted in review: the area is counted around the ground under the
  player; a landing for a player who is gone, dead or elsewhere takes the last place known
  on the job's planet; error lines are held back per kind; the status shows eight players
  (the one who typed, the connected, then offline records) and no heading.

Taken in phase 9, by Hendrik unless marked:

- **Nothing of loot is saved, and nothing is continued after a load.** A cluster whose
  loot had not begun at a save keeps what its prefabs have; a piece half filled stays so.
  The record has no loot field and `TableText` stays version 1 (design §8).
- **Loot never takes anything out of an inventory.** It was first built to empty what it
  fills; the review of the phase showed that a player's deposit could be lost, and he
  asked whether loot has to clear at all. MES and LiteNPCSpawner clear, when asked to, in
  the prefab's data before the spawn; so does the engine now.
- **Clearing is a processing rule, `<ClearInventories>`,** with `Name`, `Type` and
  `Subtype` compared exactly; all that are set must match; no wildcard and no "contains";
  with none it clears the whole piece. A gas tank is a block like another: its inventory
  is cleared when picked, and nothing is done about its gas. The example clears its cargo
  containers.
- **A container that is full is full:** a fill the game adds nothing to counts as "left"
  and gets no datapad. No special handling.
- **Only a block's first inventory is filled** (for now), as MES does.
- **Loot is not promised to repeat.** The plan repeats with its seed; what goes into a
  block is the game's own roll.
- **A structure spawned alone** takes the loot of the defaults of the anchor's mod.
- **Datapads:** a set that runs out gives no more datapads in that cluster; the used
  entries are kept per cluster only. A datapad over 999 units of body, 250 of title or 900
  bytes of both, or with a character outside the Basic Multilingual Plane, is an error
  that leaves out that one entry. All three size checks stay, the body's too although the
  byte limit is reached first today: a safeguard for when a limit changes.
- **`[loot due]` in `/sy clusters`;** the spawn commands' reply names the cluster.
- **Left as they are, from the second review:** a clearing rule written with `xsi:nil`
  (it loads as the rule without selectors) and a game localization token in a datapad's
  text (the game's datapad screen expands it). Stronger assertions for
  `processing-clears` went to the roadmap instead of into a task.
- The main model's, accepted in review: a cluster's loot begins three ticks after its job
  ended; the blocks of a piece are listed in a fixed order; a fill is told by the sum of
  amounts before and after; the weight-0 warnings are given in the validator's last pass.

## 5. Where the game bites

Each is in the notes at the place named, with what was read or measured. From the phases
before, in short, all still so:

- *Persistence:* the game's variables are one dictionary for all mods and the whole
  process (a new world in single-player starts with those of the world before; the engine
  takes its own out at unload) and go to every joining client with the world; a saved
  variable loses its carriage returns; a save, and the world sent to a joining client,
  serialise the live dictionary on a worker, so a `SaveData()` that sets a variable
  meanwhile can fail that save; `SaveData()` runs after the checkpoint and the entities'
  builders are taken (a variable set there is in that save, a change to a grid is not) and
  an exception out of it fails the save; `MyAPIGateway.Session.Save()` from a mod has saved
  when it returns; in `LoadData()` the saved grids do not exist yet, in `BeforeStart()`
  they do, under their old entity ids; a file in world storage is written at once, into a
  folder named after the session, is in no backup and no Save As, is emptied when opened
  for writing, and reading a missing one throws; a save can hold half a cluster.
- *Background work:* `ElapsedPlayTime` starts at 0 every session and `GameDateTime` is set
  back by the time-of-day slider, so the engine counts its own ticks; a completion of
  `Parallel.Start` runs on the thread that started the task, also when the work threw;
  with `PauseGameWhenEmpty` nothing of a mod runs on an empty server, and with
  `EnableSelectivePhysicsUpdates` grids far from players stand still (also *Game setup*).
- *Grid ownership and tracking:* `OnBlockOwnershipChanged` says nothing of what changed,
  comes also when nothing did, may come on a worker and twice in a frame, and not at all
  for a grid closed before its after-simulation update; a split of the engine's own making
  comes in the frame the piece arrived, and a part has no mod storage; a merge closes the
  merged grid and raises the ownership event on the survivor; a grid noted for the next
  update and closed by then is common, and asking it ended the server once;
  `TryGetSteamId` knows players who are not connected, and an identity a player left
  counts as nobody's.
- *Creating grids*, *Pieces through the spawn runner:* `SpawnPrefab` builds grids on a
  pool thread, where a mod's game logic `Init` runs, and the entity-added event comes on
  the game thread before the engine's callback; an exception out of the session's update
  or out of anything the game calls in `SpawnPrefab`'s completion, any mod's handler
  included, ends the server; the game's binary copy of a prefab file (`.sbcB5`) hides an
  edited `.sbc`, and the test run deletes them.
- *Spawn protection*, *Planet physics and dynamic grids:* a grid created with
  `DestructibleBlocks = false` never takes collision damage again in that session; the
  planet has collision only where a dynamic entity has been, and near the local player
  always, so single-player hides the problem.
- *Marker sync:* message handlers are registered only on the update thread and outlive a
  session; `fromServer` is true for what another client broadcast; on a server
  `SendMessageToServer` calls the handler inside the call.

Found in phase 8:

- **Nothing of a player can carry mod data.** `IMyIdentity`, `IMyPlayer` and the identity's
  builder have no mod storage; a character has, and loses it at a respawn (*Persistence*).
- **A save can fall between the anchor's arrival and the runner's next update:** at a
  dedicated server's restart the game delivers the prefab callbacks and saves without
  another update of the components. Neither the director's concern nor loot's, as both
  save nothing; it matters to whatever a later phase saves per piece (*Persistence*).
- `MyAPIGateway.Players.TryGetIdentityId(steamId)` knows players who are not connected and
  gives 0 for none (*Admin commands*). `Players` with a real player was seen by hand only.
- **A message over 2000 bytes is dropped by the client without a word;** the chat field
  takes 4096 characters; the game's label breaks a line at LF and CRLF only (*Admin
  commands*).
- **The game's compiler counts every `yield` as leaving and entering a method.** Disposing
  a suspended iterator unbalances the profiler and watchdog it injects (*Admin commands*).
- `MyPrefabManager` pushes its callbacks onto one `Stack<Action>` from the game thread and
  from its worker. Read in the game by Astra's review of the spawning side, not seen to go
  wrong (*Creating grids*).
- The first grid of a director's spawn comes 2 to 5 ticks after the hand-over; a job held
  the slot 3 to 28 ticks; single updates of the runner of 9 to 12 ms came also with
  nothing to do and are not explained (*Director*).
- The grid query gives a grid closed in the tick, marked for close; the game's safe-zone
  lookup is no superset of the zones a box touches, and its intersection tests miss an
  exact contact (*Director*, *Safe zones*).
- A planet's ground differs from its average radius by more than a kilometre on some
  planets: a candidate centre is taken to the ground before anything is measured to it,
  and a player's planet is an approximation near a moon (*Director*, *Terrain sampling*).
- On the test planet 29 of 100 jobs with 24 candidates found no site, all for the ground;
  a job that found one needed 6 candidates at the median (*Director*; roadmap, *Found in
  phase 8*).
- The first truck set down on the 14.3° site of the test world is struck in the tick the
  planet's collision appears, breaks and digs the ground. Why is not established (*Why
  only the first truck there breaks*; roadmap, *Found in phase 8*).

Found in phase 9, all in the notes under *Loot*:

- **`GenerateContent` tops up.** Of each kind it draws, it adds what is missing to the
  drawn amount, counts what is there only from one whole unit, cuts to the room there is
  and adds to an existing stack. A second fill of the same type adds little or nothing.
  It is game thread only and changes shared definition state; a handler that throws at
  its first item leaves the type's selection set until `DeselectAll()`.
- **A container type's `CountMax` is excluded** (`CountMin` 1, `CountMax` 4: one to three
  kinds). A cargo container's `ContainerType` in a prefab fills nothing in the engine's
  spawns.
- **Handlers on an inventory's events run inside the engine's calls** and can add, remove
  or throw there: hence the sum before and after, and no trust in a count of stacks.
- **`CanItemsBeAdded` asks volume, mass and constraint, not item slots,** and was wrong
  for a refinery and an oxygen generator in the spike; `AddItems` into a full inventory
  adds nothing and says nothing.
- **`GetCubeBlock(pos)` answers for every cell of a block,** and a block keeps its entity
  id through a split: a block is found again by grid, `Min` and id together.
- **Where a prefab's data carries items:** component inventories, nested aggregates, a
  production block's two inventories, and an old `Inventory` field on eleven builder
  types; a drill, a missile launcher and an oxygen generator read that field whatever
  their components hold. Clearing the components alone leaves blocks filled.
- **The XML serializer drops attributes it does not know,** also with the `xsi` prefix:
  a selector lost that way would turn a narrow clearing rule into one for the whole
  piece, so the scan for unknown names reports it.
- **The datapad screen cuts a body to 999 units** when it opens and saves that on OK; it
  also expands the game's localization tokens.
- **An inventory's change goes to a client in one packet per item,** never divided: an
  item that does not fit is tried for ever and holds back that inventory's later changes
  for that client. About 1000 bytes of title and body fit; read and worked out, not seen
  with a client.
- **The game's network writer can break a string around a character outside the Basic
  Multilingual Plane,** and the XML sector file loses such a character; a world is loaded
  from the XML only when the binary sector file is missing.

## 6. Open, most pressing first

The full list with phases is the roadmap's.

1. **Phase 9 was reviewed as a whole twice by Astra** (2026-12-13; by reading the code
   and the game, without running). The first, at `d589ba5`, had thirteen findings: the
   lost deposit became tasks 8 and 9, the content rules task 10, the rest went to the
   roadmap. The second, at `d37db4d`, found nothing to fix before the run by hand; of its
   three points for the phase Hendrik left two as they are (section 4) and sent one to
   the roadmap. **Left, and in the roadmap under *Found in phase 9*:** the 900-byte limit
   and a generated datapad seen with a real client; the cost of listing and rolling a
   very large piece in one unit; an exception in a game lookup during validation that
   empties the registry; a live reload of content while clusters wait for loot; no
   diagnostics that say why one container got nothing; no case with a theme's or a
   director's cluster through the session's loot; another mod's ownership handler
   running inside the loot's own look at the owners; container types that draw nothing
   or far too much; `processing-clears` not noticing a lost inventory; the game's own
   story datapads from some vanilla container types. **The review of phase 8** and what
   it left is in the roadmap under *Found in phase 8*.
2. **What a plan for phase 10 must answer early** (roadmap, the points marked phase 10):
   the record's field for whether the signal is active, which raises `TableText.Version`
   and must read version 1; nothing hears of clusters that end at load; a cluster without
   a theme has no signal defaults; how a client is driven in a test (a small client
   plugin may be needed), which would also give the client checks phase 9 left open. A
   spike first: the notes' *Marker sync* is from reading and one early run. **The list
   Hendrik ran by hand in phase 9,** for whoever repeats it after a change to loot:
   `/sy structure "(NPC-SY) Dumpster #01" seed 1` gives the datapad *Day 41*, `seed 4`
   *Notice to all tenants*, `seed 2` none; `/sy theme Farm seed 4` gives *Notice to all
   tenants* in its first dumpster; `/sy structure "(NPC-SY) KCLang Truck #03" seed 5`
   gives ice in the truck's generator; `/sy structure "(NPC-SY) Hangar #01" seed 1` and
   `/sy theme Farm seed 1` show prefab contents with loot beside them; `/sy repeat <id>
   here` repeats a dumpster's story; then a director's cluster, a datapad opened and
   saved with OK, and a save and reload with an item taken out in between. The seeds
   hold for the example content and the roll as built.
3. **Two placement jobs at once can stand closer than the clearance** (a reservation
   refuses overlap only; reproduced at 130 m against 300 m). One slot cannot. Fix it
   before `MaxSpawnsInFlight` goes above 1.
4. **The retry delay** (60 s) is not finally decided; with it, the roadmap's investigation
   of a smarter site selection (phase 11a).
5. **On a real server, shown by nothing:** a real player's chat, identity and name
   (`TryGetIdentityId` with a real Steam id), a relog, a client's command reaching a
   server and its answer coming back, an admin and a player who is none. Waits for the
   upload.
6. **Not explained:** the runner's single updates of 9 to 12 ms. Offered to Hendrik and
   not answered: time the same stretch around an empty body as a control.
7. **Known limits as built, told to Hendrik:** of loot: a block the fill added nothing to
   is "left" in the cluster's line without a reason; a later rule cannot pick a block an
   earlier rule picked, also when that fill added nothing, and its rolled story is spent;
   a datapad needs a block the fill added to; a saved table clock at `long.MaxValue`
   never begins a cluster's loot. Of the phases before: a spawn whose callback never
   comes holds its slot for ever; the jobs' own error lines are not held back; players due in one tick
   are evaluated in the order first seen; a piece times out at its 601st look; the list
   shows a cluster about to end as live for one tick; a trigger with fractions can read
   `6000 of 6000 m` just before it is reached; a ticket that is not the engine's own 16
   ASCII characters can pass the wire's limit. Reached only by a collaborator that calls
   back in or is broken: the plan's task 6 and the director's class comment. **From phase
   7, still so** (roadmap, *Found in phase 7*, item by item): a piece that breaks after
   its job counted it as added stays "spawned" in the job; a grid saved in the frame it
   arrived is watched after the load as past its own-split window; the parts of an own
   split decide "ownable" by the grid's owners, not by a Computer component; a cancel must
   come in the arrival's update or split parts stay; a table text cut exactly at a line
   end is not detected (Hendrik agreed to leave it); `ClusterTable.Open` with the id of an
   ended or discarded cluster makes a new live record, and `TakeId` repeats at
   `long.MaxValue`. **Of the cases, in no other document:** `table-saved-second` compares
   the Farm's text as saved before two more cases and a reload, so physics that moves a
   grid in that time could fail it; a `half-cluster-saved-first` that fails before it
   notes its site leaves its grids in the world and the save; `TrackingTest`'s part for a
   start that throws throws for the job's third piece, where the phase 7 plan says the
   second (the second is the one being built when the job is cancelled, which is what the
   part checks).
8. **Exercised by no test.** Of phase 9: a 900-byte datapad reaching a client under
   traffic (the rest of loot on a client is the game's replication and is not to be
   confirmed, section 1); that nothing tries to go on in the first 300 ticks after a load (the queue
   is new and empty, read); seven of the eleven old inventory fields in a clearing (read);
   a gun's loaded rounds after a clearing; the guard for a block that throws while it is
   listed; the network writer's fault with a surrogate pair (read only). Of phase 8: seven of the ten kinds of error line (a test
   reaches `Players`, `Evaluating` and `Finding`); that a placement job uses `ThemeDraw`
   (the result is the same without); the tracker's asking of the other grids after a
   split; `TakeOut` not
   applying a due landing or leaving the flight in the list; an over-long `spawned … :
   <failure>` line and an over-long line from a caught error; the session's new catch path
   (a command server that cannot be made unloads the director); the session not made on a
   client and the director not started after a table that could not be read; the world's
   guard for one planet that throws and the tie of two planets by entity id; the repeat of
   a director's cluster near a moon (`GetClosestPlanet` against the world's pick); the
   release of held ends in the tracker's `Unload`. Of phase 7, still so (the roadmap has
   them under phase 11a, but for the runner's unload): the session's `UnloadData` (the run
   ends the server with `Stop-Process -Force`, so no unload runs under test, and the dev
   server's asynchronous NLog targets may lose the last lines before the kill), and with
   it the removal of the variables at unload and the runner's unload in the session; the
   session's update guards and their throttle; the tracker's guard for one grid; a
   `Scrapyard.Table` that is not a string; `SaveData`'s catch and the writing of
   `Scrapyard.Table.Unread`; the `BeforeStart` catch, and with it the `NotRunning` reply;
   a session that reads a damaged table end to end (the parts are unit-tested); a grid
   claimed at load; saves other than the cases' own `MyAPIGateway.Session.Save()`, the
   save at shutdown among them; a save in the second session (it never saves); every
   client path; a theme's repeat in the game; `/sy clusters` for a player with a place or
   without one on the game's side; `here` with a real player and a GPS entry pasted into
   the real chat box (by hand only); a pasted copy of a cluster's grid (by hand only); a
   prefab grid emptied by processing; a merge; a split in the own-split window of a grid
   that lost no blocks.
9. **For phase 11:** `LootSettings` and `DirectorSettings` into the settings file, the checks `Warnings()`
   lacks, a warning for an absurd scatter distance, how much the director logs (roadmap).
10. **The truck on the steep site** (section 5): run again before spawn protection is
    decided (roadmap, phase 11a).
11. For Hendrik, in the example content: the truck and wheelbarrow in the hangar are
    pinned 0.5 m over its floor, and the wheelbarrow on the Farm's truck falls over
    (43.3°).

## 7. How the work was done

- **The work is divided** (`CLAUDE.md`). The session's main model thinks and directs: it
  writes the plans, defines the architecture, briefs each development task and reviews what
  comes back. An Opus agent develops each task from a written brief, and gets the review's
  findings back to fix; the main model does not take its work over. Hendrik approves each
  step; a task is committed on `master` only after that, without attribution lines. Pushes
  only when he asks. The documents under `docs/` are the main model's, not the developer's.
- **A question of Hendrik's is not an approval.** "Can we commit now?" was one, and was
  taken for the other once. Open questions go to him one at a time, with a recommendation.
  Nothing is assumed.
- **A review by the main model is not an independent one.** After its own read and its own
  runs comes an independent review, then Hendrik. **The independent reviewer is Astra**
  (`gpt-6.3-astra` on Codex, started as a delegated review task on the shared checkout)
  until Hendrik says otherwise (2026-12-13; a Fable subagent did it for a part of the
  phase). Every re-check of a round's fixes is a new review task. Readers that work at
  the same time each get a worktree of their own, since they break the code on purpose;
  a re-check of changes that are not committed works on the shared checkout, is told
  never to restore or reset a file, and tries its own changes in a copy.
- **Astra reviews each development task's plan text before it is briefed,** by default
  (since phase 9; it changed every task). The main model then brings Hendrik the findings
  and the changed text and asks to commit the plan and brief the task. A task taken out
  before its brief has its review cancelled.
- **The order of a task:** plan text, Astra's review of it, Hendrik's word, the plan's
  commit, the brief, the Opus agent's build and run, the main model's own read and its
  own full run, Astra's review of the result, the findings back to the same agent, the
  main model's run again, Hendrik's approval, two commits. A run the agent reports is
  not relied on: in phase 9 one report carried the times of an earlier run.
- **In phase 9 Astra reviewed by reading** the code and the decompiled game, and by small
  experiments outside the repository; it did not build or run the suite, and it must not
  change a file while the in-game suite runs.
- **What a review does:** it gets the files, the plan and the decisions, never the earlier
  conclusions; it reproduces by running; it breaks the code on purpose to see whether a
  test notices, and names the test; it reads the fixes of a round again; it keeps what a
  real caller can reach apart from what only a hostile collaborator can; where behaviour
  must be preserved it compares against the build before; it leaves the tree as it found
  it and does not run the in-game suite.
- **The developer stops and asks** when a brief is unclear, contradicts the code, or an
  existing test's expectation would have to change; it runs the build, the unit tests and
  the in-game suite itself and reports what its tests do not show. **The main model runs
  all three again** before it reports to Hendrik.
- **Changes that are not the task's go in commits of their own**; a task is two commits,
  the code and then the documents.
- **A commit message has the usual git form:** a short summary line (about 50 characters,
  at most 72, no full stop), a blank line, then the explanation in the body, wrapped at 72.
- **A phase ends with a review of the whole phase,** after its last task: independent
  readers of the engine code, the game-side code and the tests against the plan, their
  findings fixed by the Opus agent, the fixes read again, one commit. In phase 9 Hendrik
  asked for it before his run by hand, and again after the rework it caused; what it
  finds becomes tasks of the phase, roadmap points, or is left by his decision.
- **A brief forbids the developer** every git command that changes anything, every change
  under `docs/` and in `Reference Addons`, and any change to the example mods' content
  that Hendrik has not approved. The reference add-ons (MES, LiteNPCSpawner, the old
  Scrapyard core) are read to see how others do a thing, never changed.
- A phase gets a plan in `docs/plans/`, written when the phase before it is done. A phase
  that depends on game behaviour nobody has seen starts with a spike task, and the plan is
  rewritten after it. Where the work changes a plan, the plan is amended; what was built
  is measured by the code. Small tasks.
- Every game API is checked in the decompiled game before it is used, and what was found
  goes into the notes in the same task, marked as read or as run. The language version
  limits what the mod writes, not which members of the game it calls (notes, *What the
  language version limits*).
- Each phase ends with the documents brought to what was built: the design as built, the
  notes with findings and corrections, the roadmap with what is done and what was found,
  and a handoff.
- **The test run is two sessions of the server.** The first session's last case saves the
  world and its result ends with `NEXT`; `Run-Tests.ps1` ends the server, checks the save
  was written and starts it again on the same world. What the first hands to the second
  goes through `SessionNotes`, a file outside the world.
- **A run fails on any `Scrapyard: error:` line in the game log,** also when every case
  passed, and on a session's director that wrote anything but its start line. So code
  under test that may log an error writes through a sink it is given, and a case asserts
  on that.
- Files are written with LF line endings. The mod's scripts are C# 6, compiled by the game
  against a whitelist, with no reflection; the build's analyzer says what the game will
  refuse. What .NET or the game provides is used, not wrapped.
