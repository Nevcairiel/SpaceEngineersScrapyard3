# Handoff after phase 7 (tracking and persistence)

Written 2026-12-11, when phase 7 was done. For whoever plans and builds phase 8 and the
phases after it, without having been there. It says what stands, what to build on, what was
decided, where the game bites, and what is open. Facts and numbers are not repeated here:
they are in the design, the notes and the roadmap, and this document says where. It replaces
`2026-12-11-phase-6-handoff.md`, which is history now.

## 1. Where things stand

- Phases 1 to 7 of the roadmap are done. A planned cluster can be brought into the world
  with `/sy theme` and `/sy structure`, and the engine knows it from then on: every cluster
  has a record that lists its grids by entity id, follows what happens to them (removed,
  claimed, split), ends when nothing of it counts, and leaves an ended entry where it stood.
  The table is saved with the world and comes back after a reload, also when the world was
  saved in the middle of a spawn. `/sy clusters` lists the clusters near an admin, and
  `/sy repeat` spawns one again from its record.
- Not there yet: nothing spawns by itself (no director), containers keep what the prefab has
  in them, there are no signals, no settings file and no log file of the engine's own.
- Tests: 1797 unit tests; 24 in-game cases on the Torch dev server, over two sessions of the
  server (20 in the first, 4 in the second). The server's part of a run took 171 s and 162 s
  after the phase 7 review, of which 143 s and 134 s for the first session (notes, *Running the tests*).
- Tried by hand: the commands in single-player in phase 6, the hand-run of phase 7, and
  `here` and a pasted GPS entry after it (below, *Open*). Never tried: a dedicated server with an admin and a player who is none.

## 2. What to read, in this order

1. `docs/plans/2026-12-09-roadmap.md`: the phases, and under *Open points that belong to a
   phase* every open point with its phase. *Found in phase 7* is the list this phase left.
2. `docs/Scrapyard-Reimplementation-Design.md`: the design, kept as built. For phase 8:
   §5.1, §5.2, §5.4, §8 (cluster records), §10. §12 lists what the design leaves to the
   builder.
3. `docs/Scrapyard-Implementation-Notes.md`: what the game does, read in its code or
   measured. For phase 8: *Grid ownership and tracking* (the travel rule is there too),
   *Persistence*, *Background work* (threads, order in a frame, clocks), *Terrain
   sampling*, *Planner*, *Safe zones*, *Planet physics and dynamic grids*, *Admin
   commands*, *Testing and tooling*.
4. `docs/plans/2026-12-11-phase-7-tracking-and-persistence.md` only for history: how each
   task went, its decisions and scope calls. Nothing in it is needed that is not in the
   three above.

## 3. The code to build on

All under `mods/ScrapyardCore/Data/Scripts/Scrapyard`. `Engine` is plain logic with unit
tests (it may import only `System…`, `VRageMath…` and `Scrapyard.Engine…`); `Game` holds
every call into the game.

**The cluster table** (`Engine/Tracking`)

| What | Contract |
|---|---|
| `ClusterTable` | The records and the rules. `Now` is the engine's clock, a count of `Tick()` calls, saved; `NextId` and `TakeId()` give ids never given twice in a world. `Live` is the table's own list of `ClusterRecord`s in the order they were opened: go over a copy where a cluster may end meanwhile. `Ended` is the `EndedCluster` entries, oldest first; `Tick()` forgets those older than `TrackingSettings.EndedClusterMemoryTicks`. `Open(id, plan)` makes a record that is `Placing`; `Add`, `Placed`, `Discard`, `Remove`, `Untrack`, `SetClaimed`, `SetOwnable` do nothing for an id nothing knows, and `Add` nothing for a grid already tracked. `Find(entityId, out grid)` and `Cluster(id)` look up. `Counts(record)` and `Counts(record, grid)`: a grid counts when it is ownable and not claimed, or in an `OnlyUnownable` cluster. A cluster that is not `Placing` and has no grid that counts ends at once: its ended entry is made, its grids are dropped, `ClusterEnded` is called. `CountNear(point, radius)` counts by centres every live cluster and the ended entries: a live cluster that is not being placed and has no grid that counts is ended at once, so between the table's calls every live one counts. Three can meet one that does not: a `GridDropped` handler, called before that look; a table read before `Loaded`; and any handler called during `Loaded` (with three saved records whose grids are gone, `ClusterEnded` for the first sees 3), which the session never meets, as `ClusterTracker.Load` runs `Loaded` before a handler is set. `Loaded(inWorld, claimed)` brings a read table to the world. `GridDropped` and `ClusterEnded` are called with the table in its final state. A handler that throws does not leave a change half done: the table finishes it and calls every other handler due, then the first exception leaves the method (`Calls.Each` in `Engine`). Not guarded: `Open` with the id of a cluster that ended or was discarded makes a new live record under it (only the tracker keeps that from happening), and once `NextId` is `long.MaxValue`, which only a hand-edited save gives, `TakeId` gives that id every time. |
| `ClusterRecord`, `TrackedGrid`, `EndedCluster` | The saved fields (design §8). Not saved: `ClusterRecord.Placing` and `TrackedGrid.Claimed`. `TrackedGrid.Grid` is the prefab index, -1 for a part of the engine's own split. `ClusterRecord.Theme` is null for a structure spawned alone; `Structure` is the anchor's. |
| `TableText` | `Write(table)` and `Read(text, out error)`, version 1. `Read` never throws; null with an error that names the line. It reads its own version only. A text cut exactly at a line end is read as a shorter table. |
| `TrackingSettings` | Constants: `EndedClusterMemoryTicks` 216000, `OwnSplitFrames` 2. |

**The tracker and the session** (`Game`)

| What | Contract |
|---|---|
| `ClusterTracker` (`Game/Tracking`) | Feeds the table from the game. The constructor sets the table's `GridDropped`, listens to every grid the table has, and drops from the table a grid that is not in the world. `Expect(cluster, plan)` when a job is made; `Arrived(tag, piece, grids, ownSplits)` from `PieceHandle` in the spawn's callback, by prefab index, which opens the record when the tag's piece is 0; `Ended(cluster, anchorSeen)` when the job leaves the runner (`Placed`, or `Discard` when no step saw the anchor). `Update()` once per tick before the runner: ticks the table and asks the noted grids for their owners. `Unload()`: no event changes the table afterwards. `Text()` and `static Load(text, inWorld, claimed, log, out unread)` for saving and loading; `Load` never throws. `static Claimed(grid, isPlayer)`. Every handler catches and logs `Scrapyard: error: …`. `Variable` is `Scrapyard.Table`, `UnreadVariable` `Scrapyard.Table.Unread`. |
| `ScrapyardSession` (`Game`) | Owns everything for a session. Statics, all null on a client and outside a session: `Content` and `Prefabs` from `LoadData`; `Tracking`, `Spawns` and `Commands` from `BeforeStart`. Message handler on id 21337, registered in the first update. When the engine did not start, an admin's command is answered with `NotRunning`, anyone else's with nothing. |

**When the engine starts, and the order of things.**
- `LoadData()`: the prefab loader, the content, the placeholders, the warnings about world
  settings.
- `BeforeStart()`: `OwnerCheck`, then the engine starts: it reads `Scrapyard.Table` (a value
  that is not a string is logged as an error), makes the table with `ClusterTracker.Load`,
  then the tracker over it, then the runner, then the command server. If any of it throws,
  the error is logged and the engine spawns and tracks nothing in that session; with no
  tracker nothing is saved over the world's table. Nothing uses `Spawns` or `Commands` before
  the first update.
- Each update, in a frame (notes, *Background work*): the game's callbacks first, where
  grids from `SpawnPrefab` arrive and `PieceHandle` tells the tracker; then the session's
  before-simulation update: the tracker's `Update`, then the runner's, each in its own
  `try`, logged when the error changes or once in 3600 updates; then the testing mod's
  component (same priority, later by type name); then the simulation; then the
  after-simulation, where ownership events and the disconnect check's splits come.
- `SaveData()`, at every save: sets `Scrapyard.Table` to the tracker's text, and
  `Scrapyard.Table.Unread` to a text this session could not read, if there was one. Nothing
  else, at no other time. It catches and logs: that save then has the table of the save
  before it.
- `UnloadData()`: on every machine, `Scrapyard.Table` and `Scrapyard.Table.Unread` are taken
  out of the game's variables first (the game would hand them to the next world of the
  process; a client has them from the world the server sent);
  then the client, the command server, the tracker (before the runner, so that the grids the
  runner's cancelled jobs close change no table), the runner, the statics, and last the
  message handler.

**From a plan to grids**

| What | Where | Contract |
|---|---|---|
| `SpawnRunner` | `Game/Spawning` | The one entry. `Spawn(plan, owner, done)` takes an id from the tracker's table, calls `Expect` and returns the `SpawnJob`. `PlanAndSpawn(rolled, planet or ITerrain, site, owner, done)` plans first; its log line names theme or structure, seed and site in full. `done` is called once, on the game thread, in the update the job ends, never after `Unload`; a `done` that throws is logged and the others are still called. A plan's `done` is called exactly once, also when making its job throws (logged as `ending the plan of …`). Every line goes through the runner's log guarded: a log that throws loses its line and changes nothing else; what is logged is logged after the state it reports has changed. A plan step that throws ends the plan as not planned (`planning failed unexpectedly: …`); a spawn step that throws cancels the job with its reason, and it leaves like any ended job. Constructors: `(factory, tracker)`, `(factory, starts, tracker)`, `(factory, starts, tracker, log)`; the tracker is never null. `log` gets every line of the runner, whole, with the `Scrapyard: ` prefix; the others write into the game log. `Spawn`'s `done` is an `Action<SpawnJob>` and may be null. `PlanAndSpawn`'s `done` is an `Action<ClusterPlan, SpawnJob, string>`: plan and job with a null reason when the job has ended, or neither plan nor job and the reason when the cluster can't be there. The session calls `Update()` every tick and `Unload()` at the end; `Unload` cancels every job, and grids that still come for one are closed; a job whose cancel or end throws there is logged and the others are still cancelled. `Spawn` makes the job before it calls `Expect`, so a job that can't be made leaves no expectation. |
| `SpawnJob` | `Engine/Spawning` | `SpawnJob(plan, owner, factory, cluster)`; `Cluster` is the id it starts its pieces with. Order and failure rules: the anchor first and alone, each other piece once the anchor and its parent are `Added`, no more blocks started in a step than the budget (the first piece of a step whatever its size). `State` (Running, Done, Failed), `Outcomes` (one `PieceOutcome` per planned piece: Waiting, Started, Added, Failed, Skipped), `Failures` (one line per failed piece, `<structure key>: <why>`, then a cancel's reason), `StartedBlocks`. A piece not in the world `SpawnSettings.PieceTimeoutTicks` steps after its start has failed. A piece that fails takes what hangs on it along (Skipped). A job is Failed only when its anchor failed or it was cancelled. `Cancel()` and `Cancel(why)` discard every piece a step has not seen in the world; what a step has seen stays. A piece whose discard throws fails all the same, its failure saying that its discard threw; the pieces after it are still discarded, the job is Failed, and then the first exception leaves `Cancel`. A step that saw the anchor as `Added` means the cluster stays. |
| `IPieceFactory`, `IPieceHandle`, `PieceTag` | `Engine/Spawning` | What the job sees of the game. `Start(PlannedPiece, owner, PieceTag)` never fails at once and gives a handle with `Progress` (Working, InWorld, Failed), `Failure` (why, when Failed) and `Discard()` (closes the piece's grids now or when they come; safe in any state). The tag is the cluster and the piece's index in the plan. The unit tests use `FakePieceFactory`. |
| `PieceFactory`, `PieceHandle` | `Game/Spawning` | The real ones. A handle goes: builders made on a worker (`MyAPIGateway.Parallel.Start`), a wait for a placeholder, the game's `SpawnPrefab`, grids in the world, held in place while a loose piece waits for ground. Its live grids are private to it. `PieceFactory(loader, placeholders, tracker)`; `Update(log)` once per tick, from the runner, lets waiting pieces take a placeholder, earliest first, and holds the held ones; a piece whose update throws fails alone and is let go. The log given to `Update` is the factory's log from then on, also for its handles; a log that throws loses its line. `PieceHandle(…, log)`: what throws in the game's callbacks (its arrival, the completion of the building) fails the piece through `Broke`, its grids closed, and is then logged through that log; nothing of it reaches the game. The arrival gives the placeholder back first, before anything that can throw; `PlaceholderPool.Return` frees it before it empties it. `PieceHandle` tells the tracker of its grids in the callback, by prefab index, then asks for the disconnect check of the grids that lost blocks. A piece that breaks once in the world has its grids closed but stays `Added` in its job. |
| `PieceBuilder` | `Game/Spawning` | `Build(StructureDef, grids)` makes a piece's builders from the prefab's own, on a worker: clone, remove blocks, reset what the file carries over. Nothing else is written into a builder. `BuiltPiece.Grids` leaves out grids that processing emptied; `PrefabIndex` gives each of them its index in the prefab, `LostBlocks` whether it lost blocks. |
| `PlaceholderPool` | `Game/Spawning` | The 30 empty prefabs of `mods/ScrapyardCore/Data/Prefabs/ScrapyardPlaceholders.sbc`. `Take(grids)` puts the builders into a free placeholder and gives its name, or null when none is free; `Return(name)` empties it. `Missing` counts placeholders the game does not have. |
| `PrefabLoader` | `Game/Prefabs` | `Acquire(name)` gives a prefab's grid builders, loaded if need be, and `Release(name)` ends that use; counted per prefab file, safe on any thread. A file is unloaded with its last use, and only when the loader made the game load it. The only place that makes the game load or drop a prefab. |
| `SpawnSettings` | `Engine/Spawning` | Constants for now: `BlocksPerTick` 1000, `SamplesPerTick` 500, `PieceTimeoutTicks` 600. |

**Owner and world settings**

- `OwnerCheck.Apply(registry, IFactions)` takes out every theme whose `Owner` faction does
  not exist or has no founder. The session calls it in `BeforeStart`, since the game makes
  the factions after `LoadData`. `GameFactions` is the game's side of `IFactions`
  (`FounderOf(tag)`).
- `GameSetup.Warnings(...)` gives the lines for the four world settings; the session logs
  them at load.

**Commands**

- `Engine/Commands`: `AdminCommands.TryParse` (syntax; `here`, `at <x> <y> <z>`, `at <GPS
  entry>`), `ClusterList` (the lines of `/sy clusters`, over a copy of `Live`; the bearing; the distance asked for echoed in the round-trip form, an exponent only below 0.0001 or from 1e15),
  `ContentLookup.Key` (an id as typed to a key, with the error to show); north is the
  pole at world -Y, by choice, where the mod HUD Compass puts it (notes, *Admin commands*).
  A record whose centre is not a finite number is not in the totals within the distance
  and is named in a line of its own, and `/sy repeat` refuses a record whose site or
  centre is not one, also with `here` or `at`; `CommandWire` (a
  message is a ticket, a line break and the text), `SpawnPlace.Ahead`.
- `Game/Commands`: `CommandClient` exists wherever a player can type: it hooks
  `MessageEntered`, takes `/sy` lines out of the chat and sends them to the server with its
  ticket; what its handling of a line throws is logged, not given to the game. `CommandServer(content, factions, spawns, tracker, isAdmin)`;
  `Receive(data, sender, reply)` asks whether the sender is an admin and unpacks the
  message; `Run(text, sender, reply)` runs a line without asking, sender 0 being the server
  itself or a test, and is what tests call.
  `/sy repeat` turns the record into a theme or structure command with its seed and site. A
  new command is a new `CommandKind`, its parsing in `AdminCommands`, and a branch in
  `CommandServer.Run`.

**Tests**

- Unit tests: `projects/ScrapyardUnitTests`, one folder per engine folder; `Tracking` has
  `ClusterTableTests` and `TableTextTests`.
- In-game cases: `mods/ScrapyardTests/Data/Scripts/ScrapyardTests/Tests/Cases`, listed in
  `GameTestList.First()` and `Second()`. A case is an `IGameTest`: `Name`, `TimeoutTicks`,
  `Update(GameTestContext)`, called once per tick until it returns `Passed` or `Failed`
  (with `context.Message` saying why). Its place in the list is its place in the run. A
  case removes what it made, except what the first session hands to the second. The test
  world loads the testing mod in place of the core; the core's scripts and its
  `Data/Prefabs` reach it through links (`tools/Link-Mods.ps1`). The world is offline, so
  every player is an admin, and it has no player at all in a run.
- Every case that spawns through `ScrapyardSession.Spawns` leaves an ended entry in the
  session's table for an hour of ticks. So a case never asserts a count on the session's
  table: it asserts by cluster id, or works on a table, tracker and runner of its own over
  `ScrapyardSession.Prefabs` and a `new PlaceholderPool()`.
- Patterns worth copying: `TrackingTest` (its own table, tracker and runner, a runner log of
  its own to assert the errors it provokes, a wrapped factory; every part fails on an
  error line in that log it did not provoke, and the case on one logged where no part
  looked). Its part for a start that throws throws for
  the job's third piece, where step 1 of the plan's task 6 says the second: the second
  piece is the one being built when the job is cancelled, which is what the part checks; `ClaimTest` (the world's one
  player identity, `ChangeOwner`; a part through the session's own tracker); `SaveReloadTest` and `HalfClusterTest` (a first-session
  case that notes with `SessionNotes`, a second-session case that checks the session's own
  table by id); `CommandsTest` (a `CommandServer` of its own with a fake admin check);
  `PiecesStandTest` (parts that each spawn, wait and check); `ClustersStandTest` (writes
  what it measured to a file in the mod's storage; limits instead of exact numbers where
  physics decides).
- To run: `tools/Run-Tests.ps1 -TimeoutSeconds 590`; the last line is `RESULT: passed` or
  why not (notes, *Running the tests*).

## 4. Decisions, and who took them

Taken with Hendrik in phase 7 unless marked. The reasons are in the design at the places
named.

- **No grid marker.** A cluster's record lists its grids by entity id, as the game's own
  spawners do; a pasted copy is not tracked (design §8). The spike showed that a world
  variable set in `SaveData()` is in that save.
- **Only useful information is kept.** A grid's entry, under its cluster's record, holds its
  entity id, piece, index in the prefab, structure and whether it is ownable; theme, seed,
  site and spawn tick are the record's (design §8).
- **The record is opened when the anchor's grids arrive,** from the plan; the id is given
  when the job is made. A job whose anchor fails, or that is cancelled before a step saw its
  anchor, leaves nothing. "Being placed" is not saved (design §8).
- **A cluster without a theme** (`/sy structure`) is tracked like any other; its record names
  the structure. Its loot and signal are for phases 9 and 10.
- **The engine counts its own time,** one tick per session update, saved and continued; not
  `GameDateTime`, which the time-of-day slider sets back (design §5.4).
- **Exceptions are guarded:** a plan step, a spawn step, a callback, a piece's update, one
  grid's owners, and the session's two updates (notes, *Logging*).
- **A table that can't be read** is logged, the engine starts with no clusters, and the text
  is kept as `Scrapyard.Table.Unread`. Scope call of the plan, accepted in review.
- **The ended entry keeps no seed:** an ended cluster can't be repeated by its id; its seed
  and site are in the game log. Scope call, accepted.
- **An external cleanup goes by the owner faction,** or reads the table as of the last save;
  a live answer is for the public API (design §13). Accepted by Hendrik.
- **Two commands,** `/sy clusters` and `/sy repeat` (design §9). Scope call, accepted.
  **`here` and GPS entries** as places in all three spawning commands: added after the
  hand-run, where typing coordinates for a repeat was found a nuisance.
- **A table text cut exactly at a line end is not detected.** Hendrik agreed to leave it.
- **The table stays a world variable, though every joining client receives it** (section 5).
  Hendrik decided on 2026-12-11 to leave it: a file in world storage would be on the server
  alone, but is not written with the save, is in no backup and is not taken along by a
  Save As; whether the variable could be there only while a save is written was not looked
  into. What a client is meant to see, it gets on demand, as a command's reply.
- **An owner faction founded by a player is not the engine's concern.** Its grids count as
  claimed, so such a cluster ends as it is placed. Found in the phase's review; Hendrik: of
  no relevance, nothing is done about it.
- **North is the HUD Compass mod's,** world -Y, since the game names neither pole and that
  mod is the one in use (notes, *Admin commands*).
- **In-game cases over two server sessions,** handing over through a file outside the world.
  Scope call, accepted.
- From phase 6 and still binding: the game's `SpawnPrefab` creates the grids from 30
  placeholders; no spawn protection (open for the old content, phase 12); the engine never
  creates a faction; a loose piece on the terrain is held until it has ground; a command's
  cluster comes ahead of the admin; parents before children, nothing before the anchor;
  replies carry a ticket. Earlier still: the engine places by its own rules and does not
  copy MES or vanilla placement; a clean engine and a one-time conversion of the old
  content.

## 5. Where the game bites

Each is in the notes at the place named, with what was read or measured.

- `MyAPIUtilities.Variables` is one dictionary for all mods and for the whole process: a new
  world in single-player starts with the variables of the world before. The engine takes its
  own out at unload (*Persistence*).
- A saved variable loses its carriage returns (`\r\n` comes back as `\n`) (*Persistence*).
- Every joining client receives the world's variables with the world, so the whole table
  as of the last save (sites, seeds, themes, grid ids) is on every client, readable by any
  mod there. The session takes them out at unload on the client as well (*Persistence*).
- The checkpoint of a save, and the world a joining client is sent, hold the live variable
  dictionary and are serialised on a worker. A `SaveData()` that sets the variable while
  one of them is still being written changes the dictionary under it: the save then fails
  with `There was an error while saving snapshot.`, or the client gets no world. Read, not
  run; no clean way around it was found (*Persistence*).
- `SaveData()` runs after the game has taken the checkpoint and the entities' builders: a
  variable set there is in that save, a change to a grid is not. An exception out of it
  fails the save (*Persistence*).
- In `LoadData()` the saved grids do not exist yet; in `BeforeStart()` they do, under their
  old entity ids (*Persistence*).
- A file in world storage is written at once, not with the save, in a folder named after the
  session, not the world's folder, and is in no backup and not in a Save As
  (*Persistence*).
- `ElapsedPlayTime` starts at 0 every session; `GameDateTime` is saved but set back by the
  time-of-day slider. The engine uses neither (*Background work*, *Persistence*).
- `OnBlockOwnershipChanged` says nothing of what changed and comes also when nothing did.
  It may come on a worker. It is raised from inside the `SmallOwners` getter when a
  recalculation is pending, and again by the scheduled one, so a grid can raise it twice in
  one frame (run: twice for the first change of an owner). A grid closed before its
  after-simulation update gets no event (*Grid ownership and tracking*).
- A split of the engine's own making comes in the frame the piece arrived, raised on the
  original after the part's `OnEntityAdd`, with the owners of both current. A part has no
  mod storage. A merge closes the merged grid and raises the ownership event on the
  survivor (*Grid ownership and tracking*). Phase 6's notes said the parts come frames later;
  they were corrected.
- A grid noted for the next update and closed by then is common; asking it ended the server
  once (*Grid ownership and tracking*).
- An exception out of the session's update, or out of anything the game calls in
  `SpawnPrefab`'s completion, any mod's handler included, ends the server (*Grid ownership
  and tracking*, *Pieces through the spawn runner*).
- `MyAPIGateway.Session.Save()` from a mod has saved when it returns, `SaveData()` inside
  the call (*Persistence*).
- `TryGetSteamId` knows players who are not connected; an identity a player left counts as
  nobody's (*Grid ownership and tracking*).
- From phase 6, still so: a grid created with `DestructibleBlocks = false` never takes
  collision damage again (*Spawn protection*); the planet has collision only where a
  dynamic entity has been (*Planet physics and dynamic grids*); `SpawnPrefab` builds grids
  on a pool thread (*Creating grids*); a completion of `Parallel.Start` runs on the thread
  that started the task (*Background work*); the game's binary copy of a prefab file hides
  an edited `.sbc` (*Creating grids*); message handlers are registered only on the update
  thread and outlive a session, and `fromServer` proves nothing (*Marker sync*); with
  `PauseGameWhenEmpty` nothing of a mod runs, and with `EnableSelectivePhysicsUpdates`
  grids far from players stand still (*Background work*, *Game setup*).

## 6. Open, most pressing first

The full list with phases is the roadmap's. These are the ones a plan for phase 8 must
answer early.

1. **The director's counts and clearances on the table.** `CountNear` goes by centres; the
   clearance from ended clusters by footprint (design §5.2) is phase 8's, on the same
   entries. A placement in flight has no record before its anchor arrives, so the director
   counts its queued jobs and reserved sites itself.
2. ~~**Each player's travel record saved with the world** (design §5.1, §8): in the table's
   text, which then raises `TableText.Version` and reads version 1, or beside it.~~
   Decided in phase 8 (Hendrik, 2026-12-12): not saved; the records are of the session.
3. **A piece pinned on a loose parent that comes late** lands where the parent no longer
   is. Three ways are in the roadmap (*Found in phase 6*); Hendrik decides.
4. **The terrain re-check before spawn** for a plan that waited, and the checks of a site the
   planner does not make (roadmap, *Found in phase 5*).
5. **Nothing hears of clusters that end at load:** `ClusterEnded` has no listener when the
   table is read. Phase 10 must see to it.
6. **By hand, with a client:** on 2026-12-11 Hendrik tried `/sy repeat` with `here` and
   with a GPS entry pasted into the game's chat box, and both work. The bearing of `/sy
   clusters` was the opposite of what the mod HUD Compass showed (a cluster the list put
   to the SE, the compass put to the NW); north is now the pole at world -Y, where that
   mod puts its N, and a unit test replays the mod's arithmetic. The corrected bearing is
   not yet seen by Hendrik in the game.
7. **Known limits as built** (roadmap, *Found in phase 7*): a piece that breaks after its job
   counted it as added stays "spawned" in the job; a grid saved in the frame it arrived is
   watched after the load as past its own-split window; the parts of an own split decide
   "ownable" by the grid's owners, not by a Computer component; a cancel must come in the
   arrival's update or split parts stay; a table text cut exactly at a line end is not
   detected (Hendrik agreed to leave it); `ClusterTable.Open` with the id of an ended or
   discarded cluster makes a new live record, and `TakeId` repeats at `long.MaxValue`
   (above, *The cluster table*). Of the cases: `table-saved-second` compares the Farm's
   text as saved before two more cases and a reload, so physics that moves a grid in that
   time could fail it; a `half-cluster-saved-first` that fails before it notes its site
   leaves its grids in the world and the save.
8. **Exercised by no test:** the session's `UnloadData` (the run ends the server with
   `Stop-Process -Force`, so no unload runs under test, and the dev server's asynchronous
   NLog targets may lose the last lines before the kill; roadmap, *Found in phase 7*),
   and with it the removal of the variables at unload (the hand-run's new world covered
   its effect) and the runner's unload in the session; the session's update guards and
   their throttle; the tracker's guard for one grid; a `Scrapyard.Table` that is not a
   string; `SaveData`'s catch and the writing of `Scrapyard.Table.Unread`; the
   `BeforeStart` catch, and with it the `NotRunning` reply; a session that reads a
   damaged table end to end (the parts are unit-tested); a grid claimed at load; saves
   other than the cases' own `MyAPIGateway.Session.Save()`, the save at shutdown among
   them; a save in the second session (it never saves); every client path; a theme's
   repeat in the game; `/sy clusters` for a player with a place or without one on the game's
   side; `here` with a real player and a GPS entry pasted into the real chat box (by hand
   only); a pasted copy of a cluster's grid (by hand only); a prefab grid emptied by
   processing; a merge; a split in the own-split window of a grid that lost no blocks.
9. A dedicated server with an admin and a player who is none has never been tried.
10. For Hendrik, in the example content: the truck and wheelbarrow in the hangar are pinned
    0.5 m over its floor, and the wheelbarrow on the Farm's truck falls over.

**The hand-run of 2026-12-11** (phase 7, task 8, step 5; notes, *Admin commands*): Hendrik
ran the plan's list in single-player with a client and reported it a success in every step:
a claim and its end, a cut, a paste, a repeat, save and load, Save As, a new world after
another in the same process, and the first world again. He reported no further detail.

## 7. How the work was done

- **The work is divided** (`CLAUDE.md`). The session's main model thinks and directs: it
  writes the plans, defines the architecture, briefs each development task and reviews what
  comes back. An Opus agent develops each task from a written brief, and gets the review's
  findings back to fix; the main model does not take its work over. An independent reader
  reviews each task from the code. Hendrik approves each step; a task is committed on
  `master` only after that, without attribution lines. Pushes only when he asks.
- **A commit message has the usual git form:** a short summary line (about 50 characters,
  at most 72, no full stop), a blank line, then the explanation in the body, wrapped at 72
  characters. It is in Hendrik's global instructions since the phase 7 review; the commits
  before it have one long line.
- **A phase ends with a review of the whole phase,** after its last task: in phase 7 three
  independent readers (the engine code, the game-side code, the tests against the plan),
  their findings fixed by the Opus agent, the fixes read by a fourth, one commit
  (`Phase 7 review`).
- A phase gets a plan in `docs/plans/`, written when the phase before it is done. A phase
  that depends on game behaviour nobody has seen starts with a spike task, and the plan is
  rewritten after it; phase 7's spike confirmed the route without a grid marker. Where the
  work changes a plan, the plan is amended; what was built is measured by the code.
- Small tasks.
- Every game API is checked in the decompiled game before it is used, and what was found
  goes into the notes in the same task, marked as read or as run.
- Open questions go to Hendrik one at a time, with a recommendation. Nothing is assumed.
- Each phase ends with the documents brought to what was built: the design as built, the
  notes with findings and corrections, the roadmap with what is done and what was found, and
  a handoff.
- **The test run is two sessions of the server.** The first session's last case saves the
  world and its result ends with `NEXT`; `Run-Tests.ps1` ends the server, checks the save
  was written and starts it again on the same world; the second session's cases check what
  came back. What the first hands to the second goes through `SessionNotes`, a file outside
  the world.
- **A run fails on any `Scrapyard: error:` line in the game log,** also when every case
  passed. So code under test that may log an error writes through a sink it is given: a case
  that provokes errors gives its `SpawnRunner` a log of its own and asserts on that, and the
  game log stays free of error lines in a passing run.
- Files are written with LF line endings. The mod's scripts are C# 6, compiled by the game
  against a whitelist, with no reflection; the build's analyzer says what the game will
  refuse.
