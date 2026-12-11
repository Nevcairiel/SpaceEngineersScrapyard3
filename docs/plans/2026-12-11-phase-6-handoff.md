# Handoff after phase 6 (spawn pipeline)

Written 2026-12-11, when phase 6 was done and reviewed. For whoever plans and builds phase 7
and the phases after it, without having been there. It says what stands, what to build on,
what was decided, where the game bites, and what is open. Facts and numbers are not repeated
here: they are in the design, the notes and the roadmap, and this document says where.

## 1. Where things stand

- Phases 1 to 6 of the roadmap are done. A planned cluster can be brought into the world:
  `/sy theme <id>` and `/sy structure <id>` plan and spawn one, owned by the content mod's
  faction, with its loose pieces held until the planet has ground under them.
- Not there yet: no grid carries a marker, nothing is tracked or saved, nothing spawns by
  itself, containers keep what the prefab has in them, there are no signals, no settings
  file and no log file of the engine's own.
- Tests: 1542 unit tests; 14 in-game cases on the Torch dev server. A full run takes 2 to 3
  minutes.
- Tried by hand: the commands in single-player. Never tried: a dedicated server with an
  admin and a player who is none.

## 2. What to read, in this order

1. `docs/plans/2026-12-09-roadmap.md`: the phases, and under *Open points that belong to a
   phase* every open point with its phase. *Found in phase 6* is the list this phase left.
2. `docs/Scrapyard-Reimplementation-Design.md`: the design, kept as built. For phase 7:
   §5.4, §6, §7, §8. §12 lists what the design leaves to the builder.
3. `docs/Scrapyard-Implementation-Notes.md`: what the game does, read in its code or
   measured. For phase 7: *Grid ownership and tracking*, *Creating grids*, *Mod storage*,
   *Persistence*, *Background work* (threads, order in a frame, clocks), *Planet physics
   and dynamic grids*, *Admin commands*, *Testing and tooling*.
4. `docs/plans/2026-12-11-phase-6-spawn-pipeline.md` only for history: how each task went
   and what its review changed. Nothing in it is needed that is not in the three above.

## 3. The code to build on

All under `mods/ScrapyardCore/Data/Scripts/Scrapyard`. `Engine` is plain logic with unit
tests (it may import only `System…`, `VRageMath…` and `Scrapyard.Engine…`); `Game` holds
every call into the game.

**From a plan to grids**

| What | Where | Contract |
|---|---|---|
| `SpawnRunner` | `Game/Spawning` | The one entry. `Spawn(plan, owner, done)` spawns a finished `ClusterPlan` and returns its `SpawnJob`. `PlanAndSpawn(rolled, planet, site, owner, done)` plans first, over several ticks. `done` is called once, on the game thread, in the update in which the job ends: with plan and job, or with neither and the reason when the cluster can't be there. Never after `Unload`. It may be null. **An exception out of `done` is not caught.** The session calls `Update()` every tick and `Unload()` at the end. |
| `SpawnJob` | `Engine/Spawning` | Order and failure rules: the anchor first and alone, each other piece once its parent is in the world, no more blocks started in a tick than the budget. `State` (Running, Done, Failed), `Outcomes` (one `PieceOutcome` per planned piece: Waiting, Started, Added, Failed, Skipped), `Failures` (one line per failed piece), `Cancel()`. A job is Failed only when its anchor failed or it was cancelled. Cancelling leaves in the world what a step has already seen there. |
| `IPieceFactory`, `IPieceHandle` | `Engine/Spawning` | What the job sees of the game: `Start(PlannedPiece, long owner)` gives a handle with `Progress` (Working, InWorld, Failed), `Failure` and `Discard()`. The unit tests use `FakePieceFactory`. |
| `PieceFactory`, `PieceHandle` | `Game/Spawning` | The real ones. A handle goes: builders made on a worker, wait for a placeholder, the game's `SpawnPrefab`, grids in the world, held if loose. **Its live grids are private** (`_grids`); nothing outside can ask for them yet. |
| `PieceBuilder` | `Game/Spawning` | `Build(StructureDef, grids)` makes a piece's builders from the prefab's own, on a worker: clone, remove blocks, `Reset`. **`Finish(MyObjectBuilder_CubeGrid)` is the empty last step, meant for the marker.** It is private, gets only the grid builder and runs on the worker; it knows no cluster, no piece number and no grid index. `BuiltPiece.Grids` leaves out grids without blocks. |
| `PlaceholderPool` | `Game/Spawning` | The 30 empty prefabs of `mods/ScrapyardCore/Data/Prefabs/ScrapyardPlaceholders.sbc`. `Take(grids)` gives a name or null, `Return(name)` empties it. |
| `PrefabLoader` | `Game/Prefabs` | `Acquire(name)` and `Release(name)`, counted per prefab file, safe from a worker. The only place that makes the game load or drop a prefab. |
| `SpawnSettings` | `Engine/Spawning` | Constants for now: 1000 blocks and 500 terrain samples a tick, 600 ticks for a piece. |

**Owner and world settings**

- `OwnerCheck.Apply(registry, IFactions)` takes out every theme whose `Owner` faction does
  not exist or has no founder. The session calls it in `BeforeStart`, since the game makes
  the factions after `LoadData`. `GameFactions` is the game's side of `IFactions`.
- `GameSetup.Warnings(...)` gives the lines for the four world settings; the session logs
  them at load.

**Commands**

- `Engine/Commands`: `AdminCommands.TryParse` (syntax), `ContentLookup.Key` (an id as typed
  to a key, with the error to show), `CommandWire` (a message is a ticket, a line break and
  the text), `SpawnPlace.Ahead`.
- `Game/Commands`: `CommandClient` hooks the chat where a player types. `CommandServer.
  Receive(data, sender, reply)` asks who may; `Run(text, sender, reply)` runs a line without
  asking and is what tests call. A new command is a new `CommandKind`, its parsing in
  `AdminCommands`, and a branch in `CommandServer.Run`.
- `ScrapyardSession` (`Game`) owns everything for a session: the statics `Content`,
  `Prefabs`, `Spawns`, `Commands` (null on a client), the message handler on id 21337, and
  the order at load and unload.

**Tests**

- Unit tests: `projects/ScrapyardUnitTests`, one folder per engine folder.
- In-game cases: `mods/ScrapyardTests/Data/Scripts/ScrapyardTests/Tests/Cases`. A case is an
  `IGameTest`: `Name`, `TimeoutTicks`, and `Update(GameTestContext)`, called once per tick
  until it returns `Passed` or `Failed` (with `context.Message` saying why). Its place in
  `GameTestList` is its place in the run. A case removes every grid it made and leaves the
  world as it found it. The test world loads the testing mod in place of the core; the core's
  scripts and its `Data/Prefabs` reach it through links (`tools/Link-Mods.ps1`). The world is
  offline, so every player is an admin, and it has no player at all in a run.
- Patterns worth copying: `PiecesStandTest` (parts that each spawn, wait and check),
  `CommandsTest` (a `CommandServer` of its own with a fake admin check), `ClustersStandTest`
  (writes what it measured to a file in the mod's storage; limits instead of exact numbers
  where physics decides).
- To run: `tools/Run-Tests.ps1 -TimeoutSeconds 590`; the last line is `RESULT: passed` or
  why not (notes, *Running the tests*).

## 4. Decisions, and who took them

Taken with Hendrik in phase 6 unless marked. The reasons are in the design at the places
named.

- **The game's `SpawnPrefab` creates the grids,** from 30 placeholder prefabs as MES has
  them. A content prefab's own builders are never edited (design §6.1).
- **No spawn protection.** Open again for the old content, phase 12 (design §7).
- **The engine never creates a faction.** A content mod ships it as a faction definition
  with `IsDefault`; a theme whose faction is missing is disabled (design §6.3).
- **The grid marker is phase 7's;** phase 6 writes none.
- **A loose piece on the terrain is held** until rays under it meet ground, instead of
  being dropped from a height as the old content did (design §6.1).
- **A command's cluster comes ahead of the admin,** the anchor 10 m clear of them, not
  where they stand (Hendrik, after trying it).
- **Parents before children; nothing before the anchor** (design §6.1). Scope call of the
  plan, accepted in review.
- **`/sy theme` and `/sy structure` with `seed` and `at`;** a structure alone is a cluster
  without a theme, owned by the faction its mod's defaults name (design §9). Scope call of
  the plan, accepted in review.
- **Replies carry a ticket,** because `fromServer` does not prove the server wrote a
  message (notes, *Admin commands*). From the task's review.
- Earlier and still binding: the engine places by its own rules and does not copy MES or
  vanilla placement; a clean engine and a one-time conversion of the old content.

## 5. Where the game bites

Each is in the notes at the place named, with what was read or measured.

- A grid created with `DestructibleBlocks = false` never takes collision damage again in
  that session (*Spawn protection*).
- The planet has collision only where a dynamic entity has been, and looks every 10 ticks.
  Static grids don't bring it; near the local player it is always there, so single-player
  hides the problem (*Planet physics and dynamic grids*).
- `SpawnPrefab` builds grids on a pool thread: a mod's game logic `Init` and
  `OnEntityCreate` run there. The entity-added event comes on the game thread, before the
  engine's callback (*Creating grids*).
- An exception in anything the game calls in `SpawnPrefab`'s completion, any mod's handler
  included, ends the server (*Pieces through the spawn runner*).
- Grids the game splits off have no mod storage and come some frames later; `OnGridSplit`
  is raised for them (*Grid ownership and tracking*, *Creating grids*).
- `ElapsedPlayTime` starts at 0 every session. The saved clock is `GameDateTime`
  (*Background work*).
- `WriteFileInWorldStorage` empties the file when it opens it, and reading a missing file
  throws. The testing mod and the core have different storage folders (*Persistence*).
- A save can hold half a cluster: the game saves at shutdown after spawns in flight have
  arrived and before the mods unload (*Pieces through the spawn runner*).
- Message handlers are registered only on the update thread, and the game's handler list
  outlives a session. `fromServer` is true for what another client broadcast. On a server
  `SendMessageToServer` calls the handler inside the call (*Marker sync*).
- A completion of `Parallel.Start` runs on the thread that started the task, and also when
  the work threw (*Background work*).
- The game keeps a binary copy of every prefab file (`.sbcB5`) and ignores an edited `.sbc`
  while it exists; the test run deletes them (*Creating grids*).
- With `PauseGameWhenEmpty` nothing of a mod runs on an empty dedicated server; with
  `EnableSelectivePhysicsUpdates` grids far from players stand still (*Background work*,
  *Game setup*).

## 6. Open, most pressing first

The full list with phases is the roadmap's. These are the ones a plan for phase 7 or 8 must
answer early.

1. **How the marker gets its cluster id and piece number.** Nothing from the plan to the
   builder carries them, and the builder's result is made on a worker before the job knows
   more than the piece. Either `IPieceFactory.Start` takes what the marker needs, or the
   marker is written on the live grids in the tick they come. The second also covers parts
   the game splits off; the first puts the marker on a grid from the moment it exists, which
   the design asks for (§8).
2. **When the cluster record is made.** The design says when the anchor is in the world;
   `PlanAndSpawn` tells its caller only at the end. A save in between is possible.
3. **Clusters without a theme** (`/sy structure`): what their marker, record, loot and
   signal say.
4. **A piece pinned on a loose parent that comes late** lands where the parent no longer
   is. Three ways are in the roadmap; Hendrik decides.
5. **The disconnect path has never run.** It needs a test prefab that falls apart before
   anything is built on it.
6. **An exception out of a plan step or a `done` callback** takes the session's update
   down. Cheap to guard once it is decided what a failed job is to its caller.
7. For Hendrik, in the example content: the truck and wheelbarrow in the hangar are pinned
   0.5 m over its floor, and the wheelbarrow on the Farm's truck falls over.

## 7. How the work was done

- A phase gets a plan in `docs/plans/`, written when the phase before it is done. A phase
  that depends on game behaviour nobody has seen starts with a spike task, and the plan is
  rewritten after it; phase 6's spike changed the route for creating grids.
- Small tasks. Each is reviewed by an independent reader before Hendrik sees it, and
  committed on `master` only after he has approved it. Pushes only when he asks.
- Every game API is checked in the decompiled game before it is used, and what was found
  goes into the notes in the same task, marked as read or as run.
- Open questions go to Hendrik one at a time, with a recommendation. Nothing is assumed.
- Each phase ends with the documents brought to what was built: the design as built, the
  notes with findings and corrections, the roadmap with what is done and what was found.
- Files are written with LF line endings. The mod's scripts are C# 6, compiled by the game
  against a whitelist, with no reflection; the build's analyzer says what the game will
  refuse.
