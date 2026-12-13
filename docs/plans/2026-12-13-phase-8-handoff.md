# Handoff after phase 8 (the director)

Written 2026-12-13, when the tasks of phase 8 were done, and brought in line with the
review of the whole phase the same day. For whoever plans and builds phase 9 and the phases after it, without having been
there. It says what stands, what to build on, what was decided, where the game bites, and
what is open. Facts and numbers are not repeated here: they are in the design, the notes and
the roadmap, and this document says where. It replaces the handoffs after phase 6 and
phase 7 and the one written in the middle of phase 8; what of them still holds is here or
where this document points, and the files were deleted (they are in the git history, last
at `bc72f0b`).

## 1. Where things stand

- Phases 1 to 8 of the roadmap are built, and the review of the whole phase 8 is done
  (2026-12-13; point 1 of section 6 says what it changed and what it left). Phase 9 is
  next and has no plan yet.
- What the game does by itself now: the director looks at the players on planets, and when
  one has travelled far enough it picks a theme, looks for a site in a ring around them,
  plans and spawns a cluster there (design §5.1, §5.2). `/sy director` says what it is
  doing, `/sy director on` and `off` switch it for the session. It is on by default.
  Clusters are tracked and saved as since phase 7; nothing of the director is saved.
- Not there yet: containers keep what the prefab has in them (phase 9), no signals (phase
  10), no settings file, no log file of the engine's own and no authoring tools (phase 11);
  every setting is a default in code.
- Tests: 2396 unit tests; 29 in-game cases on the Torch dev server over two sessions of the
  server (25 in the first, 4 in the second), about 195 s of the server and a little more
  for the whole run. Build with 0 warnings.
- Tried by hand: Hendrik's run of 2026-12-13 in single player (status, off and on, three
  director spawns; the plan's task 9, "As built"). Never tried: a dedicated server with a
  real admin and a player who is none. That run is postponed until the mod is uploaded
  (Hendrik, 2026-12-12).
- `origin/master` stands at `8730eb1` (before task 8); the commits since are not pushed.
  Pushes only when Hendrik asks.

## 2. What to read, in this order

1. `docs/plans/2026-12-09-roadmap.md`: the phases, and under *Open points that belong to a
   phase* every open point with its phase. *Found in phase 8* is the list this phase left.
2. `docs/Scrapyard-Reimplementation-Design.md`: the design, kept as built. For phase 9:
   §4.2 (loot rule sets, datapads), §7, §8 (the record's loot field), §5.2 (the loot
   seed), §10. §12 lists what the design leaves to the builder.
3. `docs/Scrapyard-Implementation-Notes.md`: what the game does, read in its code or
   measured. For phase 9: *Loot*, *Datapad leads*, *Creating grids*, *Persistence*, *Grid
   ownership and tracking*, *Background work*, *Testing and tooling*. For anything on the
   director: *Director*, *Safe zones*, *Terrain sampling*, *Admin commands*.
4. `docs/plans/2026-12-11-phase-8-director.md` only for history: how each task went, its
   amendments and "As built" blocks. The saved-records text in it is history (its notice at
   the top says so). Nothing in it is needed that is not in the three above.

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

**The cluster table** (`Engine/Tracking`)

| What | Contract |
|---|---|
| `ClusterTable` | The records and the rules. `Now` is the engine's clock, a count of `Tick()` calls, saved; `NextId` and `TakeId()` give ids never given twice in a world. `Live` is the table's own list of `ClusterRecord`s in the order they were opened: go over a copy where a cluster may end meanwhile. `Ended` is the `EndedCluster` entries, oldest first; `Tick()` forgets those older than `TrackingSettings.EndedClusterMemoryTicks`. `Open(id, plan)` makes a record that is `Placing`; `Add`, `Placed`, `Discard`, `Remove`, `Untrack`, `SetClaimed`, `SetOwnable` do nothing for an id nothing knows, and `Add` nothing for a grid already tracked. `Find(entityId, out grid)` and `Cluster(id)` look up. `Counts(record)` and `Counts(record, grid)`: a grid counts when it is ownable and not claimed, or in an `OnlyUnownable` cluster. A cluster that is not `Placing` and has no grid that counts ends at once: its ended entry is made, its grids are dropped, `ClusterEnded` is called. **`HoldEnds()` and `ReleaseEnds()`** (phase 8): between them no change ends a cluster; the release looks at each cluster noted, once, on the state the changes left together. `CountNear(point, radius)` counts by centres every live cluster and the ended entries; its comment says who can meet a live one that no longer counts. `Loaded(inWorld, claimed)` brings a read table to the world. `GridDropped` and `ClusterEnded` are called with the table in its final state; a handler that throws does not leave a change half done (`Calls.Each`). Not guarded: `Open` with the id of a cluster that ended or was discarded, and `TakeId` at `long.MaxValue`. |
| `ClusterRecord`, `TrackedGrid`, `EndedCluster` | The saved fields (design §8). Not saved: `ClusterRecord.Placing` and `TrackedGrid.Claimed`. `TrackedGrid.Grid` is the prefab index, -1 for a part of the engine's own split. `ClusterRecord.Theme` is null for a structure spawned alone; `Structure` is the anchor's. |
| `TableText` | `Write(table)` and `Read(text, out error)`, version 1. `Read` never throws; null with an error that names the line. It reads its own version only: a field added for loot raises `Version` and reads the older one. A text cut exactly at a line end is read as a shorter table. |
| `TrackingSettings` | Constants: `EndedClusterMemoryTicks` 36000 (ten minutes; an hour until 2026-12-13), `OwnSplitFrames` 2. |

**The tracker and the session** (`Game`)

| What | Contract |
|---|---|
| `ClusterTracker` (`Game/Tracking`) | Feeds the table from the game. The constructor sets the table's `GridDropped`, listens to every grid the table has, and drops from the table a grid that is not in the world. `Expect(cluster, plan)` when a job is made; `Arrived(tag, piece, grids, ownSplits)` from `PieceHandle` in the spawn's callback, by prefab index, which opens the record when the tag's piece is 0; `Ended(cluster, anchorSeen)` when the job leaves the runner (`Placed`, or `Discard` when no step saw the anchor). `Update()` once per tick before the director and the runner: ticks the table and asks the noted grids for their owners. **Since phase 8 it holds the table's ends** (`HoldEnds`): over its asking pass, whose answers are one batch, released when the pass is done; and, since the phase's review, from every close and every split (own or not) until the release in its next update, which first asks the cluster's other watched grids for their owners, whether the game has told of a change or not (reading `SmallOwners` makes the game recalculate on the spot). So a cluster ends only in the tracker's update, never inside an event of the game, and by the sum of what happened since the last update, not by its order: two changes of owner, a grid the game splits into three at once, or a grid given back just before another closes. A cluster that has really ended ends one tick later than the event. A part of an own split that is marked for close when the tracker hears of it is not taken, and a watched grid found marked for close in the asking pass leaves the table. An end's handler that throws at the release is logged and loses its own call. `Unload()`: no event changes the table afterwards. `Text()` and `static Load(text, inWorld, claimed, log, out unread)` for saving and loading; `Load` never throws. `static Claimed(grid, isPlayer)`. Every handler catches and logs `Scrapyard: error: …`. `Variable` is `Scrapyard.Table`, `UnreadVariable` `Scrapyard.Table.Unread`. |
| `ScrapyardSession` (`Game`) | Owns everything for a session. Statics, all null on a client and outside a session: `Content` and `Prefabs` from `LoadData`; `Tracking`, `Spawns`, `Director` and `Commands` from `BeforeStart`. `static UpdateEngine(tracker, director, runner, …)` is one tick of the engine and is what the in-game cases run too. Message handler on id 21337, registered in the first update. When the engine did not start, an admin's command is answered with `NotRunning`, anyone else's with nothing. |

**When the engine starts, and the order of things.**
- `LoadData()`: the prefab loader, the content, the placeholders, the warnings about world
  settings.
- `BeforeStart()`: `OwnerCheck`, then the engine starts: it reads `Scrapyard.Table` (a
  value that is not a string is logged as an error), makes the table with
  `ClusterTracker.Load`, then the tracker, the runner, **the director, then the command
  server**, which gets the director and its world. The director has a guard of
  its own: one that cannot start is logged and leaves the commands running without it
  (`/sy director` then answers `the director is not running in this session`). It is not
  started on a table that could not be read. If anything else throws, the error is logged,
  the director is unloaded again, and the engine spawns and tracks nothing in that session;
  with no tracker nothing is saved over the world's table. Nothing uses `Spawns` or
  `Commands` before the first update. A started director writes `Scrapyard: director: started, on, <n> planets`, once.
- Each update, in a frame (notes, *Background work*): the game's callbacks first; then the
  session's before-simulation update, `UpdateEngine`: the tracker's `Update`, the director's
  with the tick's whole budget of work (`SpawnSettings.SamplesPerTick`), the runner's with
  the work the director did, so the plans of commands get what is left; each in its own
  `try`, logged when the error changes or once in 3600 updates. Then the testing mod's
  component, the simulation, the after-simulation.
- `SaveData()`, at every save: sets `Scrapyard.Table` and, if there was one, the text that
  could not be read. Nothing else, and nothing of the director. It catches and logs: that
  save then has the table of the save before it.
- `UnloadData()`: the variables are taken out first, on every machine; then the client, the
  command server, the director and its world (nothing hands the runner a plan afterwards),
  the tracker (before the runner, so that the grids the runner's cancelled jobs close
  change no table), the runner, the statics, and last the message handler.

**From a plan to grids**

The rows of `PieceBuilder`, `PlaceholderPool` and `PrefabLoader` are phase 7's, their files
unchanged since; the others are corrected for phase 8 (the held parent, design §6.1; the
shared work of a tick, design §10).

| What | Where | Contract |
|---|---|---|
| `SpawnRunner` | `Game/Spawning` | The one entry. `Spawn(plan, owner, done)` takes an id from the tracker's table, calls `Expect` and returns the `SpawnJob`. `PlanAndSpawn(rolled, planet or ITerrain, site, owner, done)` plans first; its log line names theme or structure, seed and site in full. `done` is called once, on the game thread, in the update the job ends, never after `Unload`; a `done` that throws is logged and the others are still called. A plan's `done` is called exactly once, also when making its job throws (logged as `ending the plan of …`). Every line goes through the runner's log guarded: a log that throws loses its line and changes nothing else; what is logged is logged after the state it reports has changed. A plan step that throws ends the plan as not planned (`planning failed unexpectedly: …`); a spawn step that throws cancels the job with its reason, and it leaves like any ended job. Constructors: `(factory, tracker)`, `(factory, starts, tracker)`, `(factory, starts, tracker, log)`; the tracker is never null. `log` gets every line of the runner, whole, with the `Scrapyard: ` prefix; the others write into the game log. `Spawn`'s `done` is an `Action<SpawnJob>` and may be null. `PlanAndSpawn`'s `done` is an `Action<ClusterPlan, SpawnJob, string>`: plan and job with a null reason when the job has ended, or neither plan nor job and the reason when the cluster can't be there. `Update(workDone = 0)` once per tick, from the session's `UpdateEngine`, after the director: `workDone` is the work the director did in the tick, and the plans get what is left of `SpawnSettings.SamplesPerTick`, each plan job charged its `PlanJob.Cost` (a spot counts by its terrain samples, and as 1 when it took none), none stepped when nothing is left; the jobs are stepped all the same. `Spawn` is also what the director is given as its spawn; jobs of commands and of the director share the block budget, and only the director's count in `MaxSpawnsInFlight`. `Unload()` at the end; `Unload` cancels every job, and grids that still come for one are closed; a job whose cancel or end throws there is logged and the others are still cancelled. `Spawn` makes the job before it calls `Expect`, so a job that can't be made leaves no expectation. |
| `SpawnJob` | `Engine/Spawning` | `SpawnJob(plan, owner, factory, cluster)`; `Cluster` is the id it starts its pieces with. Order and failure rules: the anchor first and alone, each other piece once the anchor and its parent are `Added`, no more blocks started in a step than the budget (the first piece of a step whatever its size). `State` (Running, Done, Failed), `Outcomes` (one `PieceOutcome` per planned piece: Waiting, Started, Added, Failed, Skipped), `Failures` (one line per failed piece, `<structure key>: <why>`, then a cancel's reason), `StartedBlocks`. A piece not in the world `SpawnSettings.PieceTimeoutTicks` steps after its start has failed. A piece that fails takes what hangs on it along (Skipped). A job is Failed only when its anchor failed or it was cancelled. `Cancel()` and `Cancel(why)` discard every piece a step has not seen in the world; what a step has seen stays. A piece whose discard throws fails all the same, its failure saying that its discard threw; the pieces after it are still discarded, the job is Failed, and then the first exception leaves `Cancel`. A step that saw the anchor as `Added` means the cluster stays. **Since phase 8 a step also sets `IPieceHandle.KeepHeld`** on every piece that is Started or Added: true while a piece pinned on it, directly or through other pinned pieces, is Waiting or Started; from the step that starts the piece, and a cancel lets every piece in the world go (`KeepHeld` false) and discards those only started. A handle that throws there keeps no other from being told. |
| `IPieceFactory`, `IPieceHandle`, `PieceTag` | `Engine/Spawning` | What the job sees of the game. `Start(PlannedPiece, owner, PieceTag)` never fails at once and gives a handle with `Progress` (Working, InWorld, Failed), `Failure` (why, when Failed) `Discard()` (closes the piece's grids now or when they come; safe in any state) and, since phase 8, `KeepHeld` (while true, a piece in the world that is not static is kept where it came, at rest; safe in any state). The tag is the cluster and the piece's index in the plan. The unit tests use `FakePieceFactory`. |
| `PieceFactory`, `PieceHandle` | `Game/Spawning` | The real ones. A handle goes: builders made on a worker (`MyAPIGateway.Parallel.Start`), a wait for a placeholder, the game's `SpawnPrefab`, grids in the world, held in place while a loose piece waits for ground, and, since phase 8, any piece without a static grid, a pinned one too, while `KeepHeld` is true: it is put back where it came into the world, not where it has moved to since, and one told to stay after it was let go goes back there (the factory looks at it again). A piece with a static grid is never held. Its live grids are private to it. `PieceFactory(loader, placeholders, tracker)`; `Update(log)` once per tick, from the runner, lets waiting pieces take a placeholder, earliest first, and holds the held ones; a piece whose update throws fails alone and is let go. The log given to `Update` is the factory's log from then on, also for its handles; a log that throws loses its line. `PieceHandle(…, log, reopen)`: what throws in the game's callbacks (its arrival, the completion of the building) fails the piece through `Broke`, its grids closed, and is then logged through that log; nothing of it reaches the game. The arrival gives the placeholder back first, before anything that can throw; `PlaceholderPool.Return` frees it before it empties it. `PieceHandle` tells the tracker of its grids in the callback, by prefab index, then asks for the disconnect check of the grids that lost blocks. A piece that breaks once in the world has its grids closed but stays `Added` in its job. |
| `PieceBuilder` | `Game/Spawning` | `Build(StructureDef, grids)` makes a piece's builders from the prefab's own, on a worker: clone, remove blocks, reset what the file carries over. Nothing else is written into a builder. `BuiltPiece.Grids` leaves out grids that processing emptied; `PrefabIndex` gives each of them its index in the prefab, `LostBlocks` whether it lost blocks. |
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
  named in a line of its own), `ContentLookup.Key` (an id as typed to a key, with the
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
  null)`; `Receive(data, sender, reply)` asks whether the sender is an admin and unpacks;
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
  `RecordsText`; `DirectorStatusTests`).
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
  unpacks.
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
  another update of the components. No longer the director's concern, as it saves nothing;
  it matters to whatever phase 9 saves per piece (*Persistence*).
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

## 6. Open, most pressing first

The full list with phases is the roadmap's.

1. **The review of the whole phase 8 is done** (2026-12-13; three readers of Astra's, each
   in a worktree of its own: the engine code, the game-side code, the tests against the
   plan; two rounds of fixes by the Opus agent, each read again). Fixed: a cluster that
   ended for good on a claim given up before another grid closed or split (section 3,
   `ClusterTracker`); the theme pick, which gathered and sorted the themes again for
   every theme it passed over (`ThemeDraw`); a split part already marked for close that
   was tracked for ever; `GameDirectorWorld`'s constructor; the heading warning's words;
   tests for 37 changes of the code no unit test had noticed (the chance at 0.6, the
   budget between two jobs, a job that throws seen from the director, the owner handed
   to the spawn, and others); a run that passed with a case missing (`InGameCases.txt`);
   deadlines, checked logs and guarded cleanup in the phase's cases. **Left, and in the
   roadmap under *Found in phase 8*:** the last grid check can miss what was built in the
   same frame; permanent death leaves a grid claimed; what only a collaborator that calls
   back in reaches in the director; a saved clock near `long.MaxValue`; a logger that
   throws; the tracker's `Unload` releasing ends without asking.
2. **What a plan for phase 9 must answer early** (roadmap, the points marked phase 9):
   loot and datapads roll from the plan's `LootSeed`, not the job's seed; the record needs
   a field per piece for whether it is filled, which raises `TableText.Version`, and
   filling at load what a save left pending (and the save that falls right after the
   anchor, section 5); a cluster without a theme (`/sy structure`) has no loot defaults;
   whether filling counts in a tick's budget (design §10). A spike first if the notes'
   *Loot* marks anything as not run.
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
7. **Known limits as built, told to Hendrik:** a spawn whose callback never comes holds
   its slot for ever; the jobs' own error lines are not held back; players due in one tick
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
8. **Exercised by no test.** Of phase 8: seven of the ten kinds of error line (a test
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
9. **For phase 11:** `DirectorSettings` into the settings file, the checks `Warnings()`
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
- **Before a task is briefed, Hendrik is asked whether Astra reviews its plan first.** He
  wanted that for the tasks that carried design decisions, and it changed each of them.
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
  findings fixed by the Opus agent, the fixes read again, one commit.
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
