# Phase 6: Spawn Pipeline Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A planned cluster stands in the world: every piece of a `ClusterPlan` is created
from its prefab, processed, owned by the theme's faction, placed at the planned matrix and
protected while it settles. An admin spawns a theme or a single structure with a chat
command. It is proven by in-game cases on the dedicated server that spawn the example
clusters and measure where the grids are.

**Architecture:** One pure engine class, `SpawnJob`, decides the order and the pace: which
pieces go into the world together, how many blocks are started per tick, and what happens
when a piece fails. It sees the game through `IPieceFactory`. The game side has three parts:
`PrefabLoader` (the one owner of prefab definitions, with use counts), `PieceBuilder` (copies
and edits the grid builders on a worker) and `PieceHandle` (creates the grids and adds a
piece's grids in one tick). `SpawnRunner` in the session steps plan jobs and spawn jobs each
tick. Commands are parsed in the engine and carried from client to server by a secure message.

**Tech Stack:** C# 6; `MyAPIGateway.Parallel.Start`; `MyObjectBuilder_CubeGrid.Clone()`;
`MyAPIGateway.Entities.RemapObjectBuilderCollection`, `CreateFromObjectBuilderParallel`,
`AddEntity`; `MyCubeGrid.DetectDisconnectsAfterFrame`, `MyCubeGrid.DestructibleBlocks`;
`MyAPIGateway.Session.Factions.TryGetFactionByTag`; `MyAPIGateway.Utilities.MessageEntered`,
`MyAPIGateway.Multiplayer.RegisterSecureMessageHandler`; xUnit on net48.

**Spec:** `docs/Scrapyard-Reimplementation-Design.md` §6, §7 (steps 3 and 4), §9 (the two spawn
commands, *Game setup*), §10. Notes: `docs/Scrapyard-Implementation-Notes.md`, *Creating
grids*, *Spawn protection*, *Faction*, *Planet physics*, *Background work*. Roadmap:
`docs/plans/2026-12-09-roadmap.md`, row 6 and the open points marked "Phase 6".

## Global Constraints

- Mod script code is C# 6 and must pass the MDK whitelist analyzer (no warnings in the build).
- Everything under `Scrapyard/Engine` imports only `System…`, `VRageMath…` and
  `Scrapyard.Engine…` (checked by `EngineIsPureTests`). Game calls live in `Scrapyard/Game`.
- No own wrappers for what .NET or the game provides.
- Files are written with LF line endings and follow `.editorconfig`.
- The game's state is touched on the game thread only. A worker does pure data work: cloning
  and editing builders, remapping ids.
- A piece's grids are added to the world in one tick, and never before every grid of the
  piece is created.
- The engine never depends on its own mod name or folder (the testing mod compiles the same
  source).
- Each task stops for Hendrik's review. Commit only after approval, on `master`, without
  attribution lines.
- Verification for every task: `powershell -File tools\Run-Tests.ps1` ends with
  `RESULT: passed`. Unit tests only: `dotnet test Scrapyard.sln`.
- An in-game case removes every grid it spawned before it ends.

## Decisions taken with Hendrik

- **The grid marker is phase 7's.** Phase 6 writes none. `PieceBuilder` has one place where
  a builder is finished before creation; phase 7 adds the marker there. Until then spawn
  protection ends from a list in memory, and a server stopped inside that window leaves the
  grids indestructible. This concerns test worlds only.
- **The engine never creates a faction.** `CreateNPCFaction` cuts a tag to 4 characters
  ("SCRAP" becomes "SCRA"), and the game creates every `IsDefault` faction definition of a
  mod on each load, also in an existing save. A content mod ships its faction as a
  definition. A theme whose `Owner` tag does not exist is disabled with an error. Design
  §6.3 is rewritten in task 2.

## Scope calls made in this plan (for review)

- **Not in this phase:** the marker, the cluster table, "repeat cluster N" and restoring
  protection at load (phase 7); the terrain re-check before a spawn (phase 8, where a plan
  can wait before it is spawned; a command spawns at once); loot (phase 9); the option of
  spawn-structure that draws the frame, the world settings file and the engine's own log
  file (phase 11). Until the log file exists, a job's theme, seed and site go to the game
  log and into the reply to the admin.
- **Settings are constants for now** (`SpawnSettings`): block budget per tick, protection
  time, sample budget per tick (500, design §10). Phase 11 makes them world settings.
- **Command syntax** (design §12 leaves it to the builder), task 8:
  `/sy theme <id> [seed <n>] [at <x> <y> <z>]`, `/sy structure <id> [seed <n>] [at <x> <y> <z>]`,
  `/sy help`. An id with spaces is written in double quotes. An id without its mod
  (`Farm` for `ScrapyardExample/Farm`) is taken when exactly one mod has it.
- **Spawn-structure plans the structure as an anchor** with its own slots and no theme, so
  pinned children appear and offsets can be tested. `Owner` comes from its mod's
  `<Defaults>`.
- **Pieces that go in together.** The design's unit of work is one piece. A piece pinned on
  a piece without a static grid (the wheelbarrow on the truck) must appear in the same tick
  as its parent, or it falls before the parent is there, or the parent has already settled
  away from under it. Such pieces form one batch (task 5).

## What is already known

Read in the decompiled game and the reference mods (session scratchpad, `phase6-api-a` and
`phase6-api-b`). Nothing in this section was tried in the game yet; task 1 tries what can
change the design.

- **Creating.** `CreateFromObjectBuilderParallel(builder, addToScene, callback)` constructs
  the entity on the calling thread, runs `Init` on a worker, and calls the callback on the
  game thread. With `addToScene: false` the grid is then fully initialised, has its rigid
  body, is found by id, and is in no world and not replicated. `AddEntity(entity, true)`
  puts it into the scene and starts physics and replication.
  - **It gives no relief to the tick.** Before and after simulation the game thread waits
    for every running init worker (`MyEntities.DrainOutstandingEntityInitWork`). The cost of
    a grid's init lands in the tick it was started. The block budget is therefore real.
  - **The callback never comes when `Init` throws.** The game logs `ERROR Entity init`. A
    piece needs its own timeout.
  - **An id already in use** makes the game drop the new entity. Ids are remapped first.
- **The three ways to create.**
  - `CreateFromObjectBuilderParallel` takes our builders and waits in the tick (above).
  - `SpawnPrefab` runs clone, remap, owner and grid init in one pool task that the game
    thread does not wait for, and adds all grids in its completion. It takes a prefab
    name. Position, owner and ids are its arguments or its own work, and the marker can
    be written in its callback. What would have to be in the definition is what is the
    same for every spawn of a structure: the removed blocks, `ForceStatic`, and
    `DestructibleBlocks = false`. Blocks can be razed and a grid made static after the
    spawn instead; the protection flag probably can't. A changed definition is in the
    way only when two structures share a prefab with different processing, when someone
    else spawns the prefab meanwhile (the game itself for `P24_Alien1`), or when the
    definition is unloaded. LiteNPCSpawner edits in place and unloads in the callback, so
    the file is read again on the next spawn. Not traced: when the worker reads the
    definition's array, and who waits on `MyPrefabManager.PendingGrids`.
  - `MyEntities.CreateAsync(builder, addToScene, handler)` queues our builder on the
    game's one entity creation thread, which has its own id table; the game thread does
    not wait for it. Its namespace is on the whitelist. Results are taken in
    `MyEntities.UpdateAfterSimulation` only while `MyMultiplayer.Static` is not null; when
    that holds (dedicated server, offline world) is not traced. It constructs the entity
    on that thread too, so `OnEntityCreate` and script game logic are raised off the game
    thread. No reference mod uses it.
  - A mod can't run the synchronous create on its own worker: `VRage.MyEntityIdentifier`
    (the per-thread id table vanilla's worker switches to) is not on the whitelist.
- **Mechanical links** attach in the first update after the base grid is in the scene. The
  top block must be known by id then, which it is once its own grid's callback has run. If
  it is not, the server clears `TopBlockId` and the link is lost for good. Hence: add
  nothing of a piece before all of its grids are created.
- **What `SpawnPrefab` does that an own pipeline must do itself:** clone, remap ids, set
  `Owner`/`BuiltBy`/`ShareMode = Faction` on the block builders, rewrite
  `PositionAndOrientation` (nothing else is world-space), create, add all grids in one call.
  It does not check for disconnected parts and tests no static grid for support.
- **`RemapObjectBuilderCollection`** remaps grid and block entity ids, `TopBlockId`,
  `RotorEntityId`, connector ids and toolbars, consistently over the collection, and is safe
  on a worker. It does not remap a landing gear's `AttachedEntityId` or a cockpit's `Pilot`,
  and it keeps the prefab's entity `Name` when no live entity has it.
- **`PositionAndOrientation.Position`** is the grid's own origin, the centre of cell
  (0,0,0); `new MyPositionAndOrientation(matrix)` writes it. `GridMeasure.ToPiece` times the
  piece's planned world matrix is that matrix.
- **Ownership.** A block keeps `Owner` only if it has a Computer component and the identity
  exists. `BuiltBy` counts the block against that identity's limits and is zeroed when the
  identity does not exist. With the world setting `ResetOwnership` every owner is zeroed.
  An NPC faction's grids are owned by its `FounderId`. `IsNpcSpawnedGrid = true` with an
  NPC `BuiltBy` starts the game's claim timer, which removes the NPC blocks after
  `NPCGridClaimTimeLimit`: it is set false.
- **Disconnected parts.** Grid init checks nothing. `MyCubeGrid.DetectDisconnectsAfterFrame()`
  is public and not on `IMyCubeGrid`; it runs the check after the frame on the server,
  whatever `DestructibleBlocks` says. The largest part stays the grid; other parts become
  new grids or, where they can have no physics, are deleted. A new grid keeps `IsStatic`
  and the blocks' owners and loses `DestructibleBlocks = false`. With `StationVoxelSupport`
  off, the original static grid and each new one are tested (`ShouldBeStatic`) and turn
  dynamic when no block touches voxel content.
- **`ConveyorLines`** of a builder are loaded as given. After removing blocks: null.
- **Static grids** are not tested for support at init or on add.
- **Spawn protection.** `BlocksDestructionEnabled` is honoured by block damage and by
  deformation. It is **not** asked by `CheckSafetyDetach`: a rotor, piston or wheel still
  detaches when its constraint is pulled too far.
  - **A trap:** `MyGridPhysics` reads the flag once, in its constructor, and installs
    Havok's break handlers only when destruction is enabled. A grid created with
    `DestructibleBlocks = false` and switched to true later may never take collision
    damage again. Task 1 tries this.
- **Terrain collision.** The planet creates its physics sectors around dynamic entities
  every 10 frames, with no player needed, and meshes cells when Havok asks. A new dynamic
  grid can be without ground for at most 10 frames (about 0.14 m of fall). A sector is kept
  while a non-static physics entity is in it, asleep or not.
  `MyPlanet.PrefetchShapeOnRay(ref LineD, bool)` is public and creates sectors ahead.
- **Factions.** `IMyFactionCollection.TryGetFactionByTag(tag)` ignores case. An `IsDefault`
  definition is created by `MySession.Load` on every load, on the server. A definition
  without `<Type>` makes new players neutral until the first save and reload; the game's
  own always-hostile faction uses `<Type>None</Type>`, `<StaticReputation>true`,
  `<StartingReputation>-1500`.
- **Chat.** `MessageEntered(string text, ref bool sendToOthers)` fires only where a player
  typed, never on a dedicated server. `SendMessageToServer(id, bytes)` called on the server
  itself (single-player, host) calls the handler at once with `fromServer` true and the
  local Steam id. The handler gets `(id, data, senderSteamId, fromServer)`.
  `MyAPIGateway.Session.IsUserAdmin(steamId)`; in offline single-player every id is the
  owner. `IMyPlayer.GetPosition()` is the controlled entity's position and zero when
  nothing is controlled. A line for one player only: the mod's own `SendMessageTo` and
  `MyAPIGateway.Utilities.ShowMessage` on the client.
- **Background work.** `MyAPIGateway.Parallel.Start(action, completion)` runs the completion
  on the game thread at the start of a frame, also when the action threw. Session unload
  waits for such tasks. `MyPrefabDefinition.CubeGrids` loads the file on first access
  without a lock; the game's own spawner reads and clones it on a worker.
- **Updates.** A session component with `MyUpdateOrder.BeforeSimulation` at the default
  priority runs after the entities' update of that phase, also on an empty dedicated server
  (unless `PauseGameWhenEmpty`, default off).

## File Structure

```
mods/ScrapyardCore/Data/Scripts/Scrapyard/
  Engine/Spawning/
    SpawnSettings.cs      constants: BlocksPerTick, ProtectionTicks, SamplesPerTick, PieceTimeoutTicks
    IPieceFactory.cs      IPieceFactory, IPieceHandle, PieceProgress
    SpawnJob.cs           batches, budget, failure rules
    OwnerCheck.cs         IFactions; disables themes whose Owner faction is missing
  Engine/Commands/
    AdminCommand.cs       the parsed command and AdminCommands.TryParse
    ContentLookup.cs      an id as typed to a theme or a structure
  Engine/Planning/ClusterRoll.cs   + RollStructure
  Game/Prefabs/PrefabLoader.cs     use counts per prefab file; GameData reads through it
  Game/Spawning/
    PieceBuilder.cs       clone, remove blocks, sanitise, own, place, remap
    PieceHandle.cs        background build, create, add, disconnect check
    PieceFactory.cs       IPieceFactory over the two
    SpawnProtection.cs    switches destruction back on
    SpawnRunner.cs        plan jobs and spawn jobs, stepped each tick
    GameFactions.cs       IFactions
  Game/Commands/
    CommandClient.cs      MessageEntered, sends the text, shows the reply
    CommandServer.cs      admin check, parse, run, reply
  Game/ScrapyardSession.cs         becomes an updating component; owns runner and commands
mods/ScrapyardExample/Data/Factions.sbc
mods/ScrapyardTests/.../Tests/Cases/   OwnerFactionTest, PrefabLoaderTest, PieceBuildersTest,
                                       PiecesStandTest, ClustersStandTest, CommandsTest
projects/ScrapyardUnitTests/Spawning/  SpawnJobTests, OwnerCheckTests, FakePieceFactory
projects/ScrapyardUnitTests/Commands/  AdminCommandTests, ContentLookupTests
```

## Review Focus

What the design implies and no listed happy path exercises. Each has its test in the task
named.

1. **A prefab file changed since it was measured** (a mod update between load and spawn):
   a grid's block count is no longer `BlocksInFile`. The piece is left out with a message;
   no block is removed by a stale index. (Task 4)
2. **Grid creation fails or never calls back:** the piece fails after
   `PieceTimeoutTicks`, what was created of it is closed, and the job goes on. (Tasks 5, 6)
3. **The session ends while a job runs:** nothing touches the game after unload, and grids
   created but not yet added are closed. (Task 6)
4. **One prefab used twice at once** (two fence panels of a line, two jobs): the loader
   frees the file only when the last user is done. (Task 3)
5. **A command that can't be done:** a sender who is no admin, an unknown or ambiguous id,
   a player with no body, a spot off any planet, a theme disabled for its faction. Each
   gets a reply that says why, and nothing is spawned. (Task 8)

---

### Task 1: Spike: what compiles, what creating costs, what protection does

Throw-away in-game cases; the code is removed again, the findings go into the notes. The
task ends with a stop: two of the answers can change later tasks.

**Files:**
- Create (and delete at the end): `mods/ScrapyardTests/.../Tests/Cases/SpawnSpikeTest.cs`
- Modify: `docs/Scrapyard-Implementation-Notes.md` (*Creating grids*, *Spawn protection*)

- [ ] **Step 1: Whitelist.** A file in the testing mod that calls each of these compiles
  without an analyzer warning: `MyObjectBuilder_CubeGrid.Clone()`,
  `MyAPIGateway.Entities.RemapObjectBuilderCollection`, `CreateFromObjectBuilderParallel`,
  `AddEntity`, `((MyCubeGrid)grid).DetectDisconnectsAfterFrame()`,
  `((MyCubeGrid)grid).DestructibleBlocks`, `MyPlanet.PrefetchShapeOnRay`,
  `MyAPIGateway.Parallel.Start(Action, Action)`, `MyObjectBuilder_LandingGear.IsLocked`,
  `MyObjectBuilder_Cockpit.Pilot`, `MyAPIGateway.Session.Factions.TryGetFactionByTag`,
  `MyGamePruningStructure.GetClosestPlanet(Vector3D)`,
  `MyAPIGateway.GridGroups.GetGroup(grid, GridLinkTypeEnum.Mechanical)`. Run:
  `dotnet build Scrapyard.sln`. Expected: 0 warnings. A call that does not pass is written
  down with what replaces it.
- [ ] **Step 2: Cost of creating, three ways.** The hangar (535 blocks in one grid), the
  truck (509), the rail bridge (2052 in 18 grids) and a fence (4), each 200 m above the
  ground, static, alone in its tick, three times each. The case writes per run:
  - the milliseconds of `Clone()` and of the remap;
  - **own builders:** `CreateFromObjectBuilderParallel` for every grid of the piece; the
    length of the tick it was started in and of the two ticks after it, against the mean
    of the 60 ticks before; and the ticks until the last callback;
  - **the game's spawner:** the same prefab by `MyAPIGateway.PrefabManager.SpawnPrefab`
    with its callback; the same tick lengths, and the ticks until the callback.
  - **the game's creation thread:** `MyEntities.CreateAsync(builder, false, handler)` for
    every grid of the piece, if it compiles; the same tick lengths, and the ticks until the
    last handler. If no handler comes within 600 ticks, that is the finding.
  For each way the tick in which the grids are added is measured too: that cost is the
  same whoever created them.
  Tick length is taken with `Stopwatch` between two calls of the case's update. Result: a
  table in the notes, the cost per block of each way, and a value for
  `SpawnSettings.BlocksPerTick` that keeps a tick's spawn work near 5 ms.
- [ ] **Step 3: Protection.** Three dumpsters, each dropped from 30 m onto the ground:
  (a) created destructible; (b) created with `DestructibleBlocks = false`; (c) created with
  false, set to true after 60 ticks while still held static in the air, then released
  (`ConvertToDynamic`, or created dynamic at height after the switch if that does not
  compile). After 600 ticks the case writes each one's block count and whether it split.
  Expected by the code: (a) loses blocks, (b) loses none. (c) decides whether collision
  damage comes back after protection.
- [ ] **Step 4: Write the findings into the notes, delete the spike case, run the suite.**
  Expected: `RESULT: passed`.
- [ ] **Step 5: Stop for Hendrik,** with two questions.
  - *Which call creates the grids.* If the hangar costs a few milliseconds with
    `CreateFromObjectBuilderParallel`, the plan stands. If it costs tens, tasks 4 to 6 are
    rewritten for `SpawnPrefab` or `CreateAsync` before they start (see *The three ways to
    create* above). Hendrik leans towards `SpawnPrefab`; the numbers decide.
  - *Protection.* If (c) takes no damage, protection by
  `DestructibleBlocks` leaves every spawned grid immune to collisions for good, and the
  choice is his: spawn destructible and accept settling damage, or keep the flag and accept
  the immunity, or another way found in the spike. Tasks 4 and 6 follow that choice.

### Task 2: The owner faction

**Files:**
- Create: `Engine/Spawning/OwnerCheck.cs`, `Game/Spawning/GameFactions.cs`,
  `mods/ScrapyardExample/Data/Factions.sbc`, `Tests/Cases/OwnerFactionTest.cs`,
  `projects/ScrapyardUnitTests/Spawning/OwnerCheckTests.cs`
- Modify: `Game/ScrapyardSession.cs`, `Tests/GameTestList.cs`,
  `docs/Scrapyard-Reimplementation-Design.md` §6.3

**Interfaces:**
- Produces:
  ```csharp
  public interface IFactions { long? FounderOf(string tag); }   // null: no faction has this tag
  public static class OwnerCheck
  {
      // Takes every theme whose Owner has no faction out of registry.Themes and logs one error each.
      public static void Apply(ContentRegistry registry, IFactions factions);
  }
  ```
- The error's text: `its Owner faction '<tag>' does not exist in this world. A content mod
  ships its faction as a faction definition with IsDefault (Data/Factions.sbc). The theme is
  disabled`.

- [ ] **Step 1: Unit tests** in `OwnerCheckTests`: a theme with a known owner stays and
  nothing is logged; a theme with an unknown owner is gone from `registry.Themes` and one
  error with the text above names it; two themes with the same unknown owner give two
  errors; the structures and pools of a disabled theme stay.
- [ ] **Step 2: Run them.** Expected: FAIL, `OwnerCheck` not defined.
- [ ] **Step 3: Implement `OwnerCheck` and `GameFactions`**
  (`MyAPIGateway.Session.Factions.TryGetFactionByTag(tag)`, its `FounderId`).
- [ ] **Step 4: `Factions.sbc` in the example mod:** tag `SCRAP`, name "Scrapyard
  Wreckers", `IsDefault` true, `<Type>None</Type>`, `DefaultRelation` Enemies,
  `AcceptHumans` false, `AutoAcceptMember` false, `StaticReputation` true,
  `StartingReputation` -1500.
- [ ] **Step 5: The session runs the check in `BeforeStart()`,** not in `LoadData()`: the
  game creates default factions while it loads the session, and whether that is before a
  mod's `LoadData` is not known. The messages go to the game log as the load messages do.
- [ ] **Step 6: In-game case `owner-faction-found`:** `SCRAP` exists and has a founder; the
  three example themes are still in the registry; `OwnerCheck.Apply` on a copy of the
  registry with a theme owned by `NOPE` removes it.
- [ ] **Step 7: Rewrite design §6.3** to the decision above, with the `<Type>` trap for the
  conversion (phase 12 gets a line in the roadmap).
- [ ] **Step 8: Run the suite.** Expected: `RESULT: passed`. Stop for review; commit.

### Task 3: One loader for prefabs

**Files:**
- Create: `Game/Prefabs/PrefabLoader.cs`, `Tests/Cases/PrefabLoaderTest.cs`
- Modify: `Game/Prefabs/GameData.cs` (reads and frees through the loader),
  `Game/ScrapyardSession.cs` (owns the loader), `Tests/GameTestList.cs`

**Interfaces:**
- Produces:
  ```csharp
  public sealed class PrefabLoader
  {
      // The prefab's grid builders, loaded if need be. Null: no such prefab, or it has no grids.
      // Throws PrefabUnreadable. Every successful call is paired with one Release.
      // Safe on any thread; a load and an unload never overlap.
      public MyObjectBuilder_CubeGrid[] Acquire(string name);
      public void Release(string name);
  }
  ```
- Counts are kept per prefab **file**, since the game loads and unloads by file. A file the
  loader did not load itself is never unloaded (as `GameData` does today).

- [ ] **Step 1: In-game case `prefab-loader-counts`:** acquire the fence twice, release
  once: the definition is still `Initialized`; release again: it is not. Acquire on a
  worker (`Parallel.Start`) while the game thread acquires and releases the same prefab
  100 times: no exception, the array is never null, and at the end it is unloaded. A
  prefab that was loaded before the loader touched it stays loaded after acquire and
  release. An unknown name gives null and needs no release.
- [ ] **Step 2: Run it.** Expected: FAIL, `PrefabLoader` not defined.
- [ ] **Step 3: Implement** with one lock around load, count and unload; the array
  reference is taken into a local inside the lock (notes, *Prefab loader races*).
- [ ] **Step 4: `GameData.ReadPrefab` and `FreePrefab` go through it;** its own
  `_filesLoadedHere` goes. `prefabs-readable` and `example-prefabs-measured` still pass.
- [ ] **Step 5: Run the suite.** Expected: `RESULT: passed`. Stop for review; commit.

### Task 4: A piece's builders

**Files:**
- Create: `Game/Spawning/PieceBuilder.cs`, `Tests/Cases/PieceBuildersTest.cs`
- Modify: `Tests/GameTestList.cs`

**Interfaces:**
- Consumes: `PrefabLoader.Acquire/Release`; `StructureDef.Piece` (`PieceMeasure`, its
  `Grids[i].ToPiece`, `Static`, `Blocks`, `BlocksInFile`, `Removed`).
- Produces:
  ```csharp
  public sealed class BuiltPiece
  {
      public List<MyObjectBuilder_CubeGrid> Grids;   // only grids that have a block left
      public List<bool> LostBlocks;                  // per grid: processing removed a block
      public string Failure;                         // null when built
  }
  public static class PieceBuilder
  {
      // Pure data work, safe on a worker. grids is the array from PrefabLoader.Acquire.
      public static BuiltPiece Build(StructureDef structure, MyObjectBuilder_CubeGrid[] grids, MatrixD world, long owner);
  }
  ```
- What `Build` does to each cloned grid, in this order:
  1. Fails the piece when the number of grids or a grid's block count is not the measured
     one: `the prefab '<name>' is not as it was measured at load (grid <i> has <n> blocks,
     <m> were measured). Restart the session`.
  2. Removes the blocks at `Removed`, highest index first; a grid left empty is dropped;
     `ConveyorLines = null` where a block went.
  3. `IsStatic` from `GridMeasure.Static`; `IsUnsupportedStation = false`.
  4. `LinearVelocity` and `AngularVelocity` zero, `Name = null`, `IsNpcSpawnedGrid = false`,
     `IsRespawnGrid = false`, `LocalCoordSys = 0`, `Immune = false`, `CreatePhysics = true`;
     a cockpit's `Pilot` null; a landing gear `IsLocked = false` with no `AttachedEntityId`.
  5. `DestructibleBlocks` as task 1 decided.
  6. Every block: `Owner = owner`, `BuiltBy = owner`, `ShareMode = Faction`.
  7. `PositionAndOrientation = new MyPositionAndOrientation(ToPiece * world)`.
  8. One `RemapObjectBuilderCollection` over all of the piece's grids.
  9. The place where phase 7 writes the marker: a private `Finish(grid)` that is empty.
- `ShareMode = Faction` is the game's own choice for a spawned prefab and the design's
  "sensible value".

- [ ] **Step 1: In-game case `piece-builders-prepared`,** no grid is created. For the
  truck, the hangar, the fence, the rail bridge and the harvester, built at a world matrix
  on the test planet with the founder of `SCRAP`:
  - grids and block counts are `PieceMeasure`'s (`Blocks` per grid; empty grids absent);
  - no block named `DeleteThisBlock` and no Remote Control is left; `ConveyorLines` is null
    exactly on the grids that lost a block;
  - each grid's matrix is `ToPiece * world` to 1e-6 (position) and 1e-6 (axes);
  - every block has the owner as `Owner` and `BuiltBy` and `ShareMode` Faction;
  - every entity id differs from the prefab's, no id occurs twice, and every `TopBlockId`
    of the rail bridge and the harvester names a block that is in the built grids;
  - built twice, the two results share no entity id;
  - the prefab definition's own builders are unchanged (block counts as before);
  - with a `PieceMeasure` whose first grid's `BlocksInFile` is one too many, `Failure` is
    the text above and `Grids` is empty (Review Focus 1).
- [ ] **Step 2: Run it.** Expected: FAIL, `PieceBuilder` not defined.
- [ ] **Step 3: Implement `PieceBuilder.Build`.**
- [ ] **Step 4: Run the suite.** Expected: `RESULT: passed`. Stop for review; commit.

### Task 5: The spawn job

**Files:**
- Create: `Engine/Spawning/SpawnSettings.cs`, `IPieceFactory.cs`, `SpawnJob.cs`,
  `projects/ScrapyardUnitTests/Spawning/SpawnJobTests.cs`, `FakePieceFactory.cs`

**Interfaces:**
- Produces:
  ```csharp
  public enum PieceProgress { Working, Ready, Failed }
  public interface IPieceHandle
  {
      PieceProgress Progress { get; }
      string Failure { get; }     // when Failed
      void AddToWorld();          // when Ready; all grids of the piece, now
      void Discard();             // closes what was created; safe in any state
  }
  public interface IPieceFactory { IPieceHandle Start(PlannedPiece piece, long owner); }

  public enum SpawnState { Running, Done, Failed }
  public enum PieceOutcome { Waiting, Started, Added, Failed, Skipped }
  public sealed class SpawnJob
  {
      public SpawnJob(ClusterPlan plan, long owner, IPieceFactory factory);
      public SpawnState State { get; }
      public IList<PieceOutcome> Outcomes { get; }   // one per plan piece
      public IList<string> Failures { get; }         // "<structure key>: <why>", in plan order
      public SpawnState Step(int blockBudget);       // once per tick
      public void Cancel();                          // discards everything not yet added
  }
  public static class SpawnSettings
  {
      public const int BlocksPerTick = ...;       // from task 1
      public const int ProtectionTicks = 600;
      public const int SamplesPerTick = 500;
      public const int PieceTimeoutTicks = 600;
  }
  ```
- **Batches.** A batch is one piece that stands on the terrain. If that piece has no
  static grid, every plain pinned piece that hangs on it, directly or through other pinned
  pieces, belongs to its batch. A plain pinned piece on a piece with a static grid is a
  batch of its own. Batches keep the plan's order.
- **A step:** first, in order, every leading batch whose pieces are all `Ready` or `Failed`
  is resolved: failed pieces are discarded and, with them, every plain pinned piece that
  hangs on one (`Skipped`); the rest is added, parents before children. Then further
  batches are started while the blocks started in this step are under the budget; the
  first batch of a step is started whatever its size. A batch's blocks are the sum of
  `Structure.Piece.Blocks`.
- **A piece `Working` for more than `PieceTimeoutTicks` steps** fails with `it was not
  created in time`.
- **The anchor fails:** the job is `Failed`, everything is discarded, nothing was added.
  Any other failure leaves the job running; it ends `Done`.

- [ ] **Step 1: Unit tests** with `FakePieceFactory` (handles become ready after a set
  number of steps, or fail, or never answer; it records the order of `AddToWorld` and
  `Discard` and the step each happened in):
  - `PiecesAreAddedInThePlansOrder`
  - `ATruckAndItsWheelbarrowAreAddedInOneStep` (dynamic parent, pinned child)
  - `APieceInAHangarIsABatchOfItsOwn` (static parent, pinned child may come a step later)
  - `ABatchIsNotAddedBeforeAllOfItIsReady`
  - `NoLaterBatchIsAddedBeforeAnEarlierOne`
  - `TheBudgetLimitsWhatAStepStarts` (three pieces of 400 blocks, budget 500: two steps start them)
  - `OneBatchOverTheBudgetIsStartedAlone`
  - `AFailedPieceIsLeftOutAndTheJobGoesOn`
  - `WhatIsPinnedOnAFailedPieceIsSkippedAndDiscarded`
  - `AFailedAnchorFailsTheJobAndNothingIsAdded`
  - `APieceThatNeverAnswersFailsAfterTheTimeout`
  - `CancelDiscardsWhatWasStartedAndAddsNothingMore`
  - `AJobWithOnePieceIsDoneInTheStepItIsAdded`
- [ ] **Step 2: Run them.** Expected: FAIL, `SpawnJob` not defined.
- [ ] **Step 3: Implement `SpawnJob`.** No iterator is needed; state per batch.
- [ ] **Step 4: Run** `dotnet test Scrapyard.sln`. Expected: all pass, `EngineIsPureTests`
  included. Stop for review; commit.

### Task 6: Pieces in the world

**Files:**
- Create: `Game/Spawning/PieceHandle.cs`, `PieceFactory.cs`, `SpawnProtection.cs`,
  `SpawnRunner.cs`, `Tests/Cases/PiecesStandTest.cs`
- Modify: `Game/ScrapyardSession.cs` (`MyUpdateOrder.BeforeSimulation`, owns the runner),
  `Tests/GameTestList.cs`

**Interfaces:**
- Consumes: `SpawnJob`, `IPieceFactory`, `PieceBuilder.Build`, `PrefabLoader`.
- Produces:
  ```csharp
  public sealed class SpawnRunner
  {
      public SpawnRunner(PrefabLoader loader);
      // Spawns a finished plan. done is called once, on the game thread, when the job ends.
      public SpawnJob Spawn(ClusterPlan plan, long owner, Action<SpawnJob> done);
      public void Update();     // once per tick
      public void Unload();     // cancels every job; nothing is called afterwards
  }
  ```
  and on the session `public static SpawnRunner Spawns { get; }`, null on a client and
  outside a session.
- **`PieceHandle`:** `Start` starts `Parallel.Start(build, built)`. The worker acquires the
  prefab from the loader, so a file that is not loaded is read off the game thread (design
  §6.1), and builds. In `built` (game thread) a failed build fails the handle;
  else each grid goes to `CreateFromObjectBuilderParallel(grid, false, callback)`. When
  every callback has come the handle is `Ready`. `AddToWorld` calls `AddEntity(grid, true)`
  for every grid, then `DetectDisconnectsAfterFrame()` on each grid that lost blocks, and
  hands the grids to `SpawnProtection`. The prefab is released when the handle is added,
  failed or discarded. `Discard` closes created grids; a handle discarded while its worker
  runs closes them when they arrive.
- **`SpawnProtection`:** `Add(IMyCubeGrid, int endTick)`, `Update(int tick)` sets
  `DestructibleBlocks = true` on grids that are due and still exist (as task 1 decided).
  A grid that splits off during the disconnect check is destructible from the start; that
  is accepted and noted.
- **`SpawnRunner.Update`** steps every spawn job with `SpawnSettings.BlocksPerTick`, shared
  between the jobs of a tick in the order they were given.

- [ ] **Step 1: In-game case `pieces-stand`.** It plans single structures as anchors at a
  site of the test planet that the recorded plans use, spawns each alone through
  `ScrapyardSession.Spawns`, and removes it again. Checked in the tick the job is done:
  - *Fence:* one static grid at the planned matrix (position within 0.01 m, axes within
    0.001), owned by nobody (no ownable block), `DestructibleBlocks` as decided.
  - *Truck:* one dynamic grid at the planned matrix; `BigOwners` holds the founder of
    `SCRAP`; 509 blocks.
  - *Harvester:* 6 grids, all in one mechanical group after 10 ticks; none lost its
    `TopBlockId`.
  - *Rail bridge:* 18 grids added in the same tick (their count goes from 0 to 18 between
    two ticks); the base static.
  - *Hangar:* static; after 120 ticks the parts its `DeleteThisBlock` blocks held are
    grids of their own or gone, and the hangar's main grid is still static (the roadmap's
    open point on a static piece buried 0.5 m).
  - *Protection:* after `ProtectionTicks` every spawned grid that still exists has
    destruction on.
  - *Failure (Review Focus 2):* a factory whose builder is made to fail (a structure whose
    measure was changed as in task 4) gives a job with that piece `Failed`, a message, and
    no grid of it in the world.
  - *Unload (Review Focus 3):* `SpawnRunner.Unload()` in the tick after `Spawn` leaves no
    grid of the job in the world 60 ticks later, and `done` is never called.
- [ ] **Step 2: Run it.** Expected: FAIL, `SpawnRunner` not defined.
- [ ] **Step 3: Implement** the four classes and the session's update.
- [ ] **Step 4: Run the suite.** Expected: `RESULT: passed`. What the case measured
  (ticks from `Spawn` to done per structure, what the hangar's loose parts did) goes into
  the notes. Stop for review; commit.

### Task 7: Clusters in the world

**Files:**
- Create: `Tests/Cases/ClustersStandTest.cs`, `mods/ScrapyardTests/Expected/ClusterStands.txt`
- Modify: `Game/Spawning/SpawnRunner.cs`, `Tests/GameTestList.cs`, `tools/Run-Tests.ps1`
  (collects `ClusterStands.Actual.txt` as it does the plans), the notes

**Interfaces:**
- Produces:
  ```csharp
  // Plans at the site and spawns what was planned. done gets the plan (null when rejected,
  // with the rejection in reason) and the job (null when nothing was spawned).
  public void PlanAndSpawn(RolledCluster rolled, MyPlanet planet, Vector3D site, long owner,
      Action<ClusterPlan, SpawnJob, string> done);
  ```
  The plan job is stepped with `SpawnSettings.SamplesPerTick` per tick; one line goes to
  the game log when it starts: theme or structure, seed, and the site with every digit
  (`"R"`).

- [ ] **Step 1: In-game case `example-clusters-stand`.** Jobs 1, 5 and 9 of
  `Expected/ClusterPlans.txt` (a Farm with the hangar, its truck, both wheelbarrows and
  the fence along its wall; a Works with scattered trucks; a Paddock), each planned and
  spawned by `PlanAndSpawn`, left alone for 900 ticks, measured, removed. The server has no player, so this is also the
  design's test of dynamic pieces far from anyone (§6.1). For every piece
  it writes a line to `ClusterStands.Actual.txt`: structure, kind, how far its main grid's
  pivot is from the planned one (m), how far its up is from the planned up (degrees),
  whether it is static, and its grid count. Asserted:
  - the plan is the recorded one (same pieces, same order);
  - every piece of the plan is in the world, none failed;
  - a piece with a static grid has not moved (0.01 m, 0.1°) and is static;
  - a piece that lies on the terrain (dumpster, wheelbarrow, truck, machines) has moved
    less than 1 m and turned less than 10°, and no corner of its box is more than 0.5 m
    under the terrain;
  - a pinned piece on a dynamic parent (the wheelbarrow on a scattered truck) is still
    within 1 m of its place **in the parent's frame**;
  - no grid of the cluster has lost a block since it was added, split parts counted
    together.
  The limits are first guesses. The case is run, the measured numbers are looked at with
  Hendrik, and the limits are set from them: a number over its limit is either a fault to
  fix or a fact to accept and write down.
- [ ] **Step 2: Run it.** Expected: FAIL, `PlanAndSpawn` not defined.
- [ ] **Step 3: Implement `PlanAndSpawn`.**
- [ ] **Step 4: Run, read the numbers, decide the open points with them** (each goes into
  the notes with its numbers):
  - what a dynamic piece does that is laid on the ground with no clearance (roadmap), and
    whether it sinks in its first 10 frames. If it does: `PrefetchShapeOnRay` before the
    batch is added, or dynamic batches a few ticks after static ones (design §6.1);
  - whether the truck and wheelbarrow in the hangar come to rest, pinned 0.5 m over the
    floor (`y=3`), and whether the example should say 2.5;
  - whether wheels and rotor parts stay on (`CheckSafetyDetach` ignores protection).
- [ ] **Step 5: Record `Expected/ClusterStands.txt`** only if the numbers repeat between
  two runs to the digits written; else the case asserts the limits alone and the file is
  not kept. Run the suite twice. Expected: `RESULT: passed` both times. Stop for review;
  commit.

### Task 8: The two spawn commands

**Files:**
- Create: `Engine/Commands/AdminCommand.cs`, `ContentLookup.cs`,
  `Game/Commands/CommandClient.cs`, `CommandServer.cs`, `Tests/Cases/CommandsTest.cs`,
  `projects/ScrapyardUnitTests/Commands/AdminCommandTests.cs`, `ContentLookupTests.cs`
- Modify: `Engine/Planning/ClusterRoll.cs`, `Game/ScrapyardSession.cs`,
  `Tests/GameTestList.cs`, `projects/ScrapyardUnitTests/Planning/ClusterRollTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public enum CommandKind { Help, Theme, Structure }
  public sealed class AdminCommand { public CommandKind Kind; public string Id; public int? Seed; public Vector3D? At; }
  public static class AdminCommands
  {
      public const string Prefix = "/sy";
      // False with error null: the text is not for the engine. False with an error: it is, and is wrong.
      public static bool TryParse(string text, out AdminCommand command, out string error);
      public const string Help = "...";   // the three lines of syntax
  }
  public static class ContentLookup
  {
      // The key for an id as typed: "Mod/Id", or "Id" when exactly one mod has it. Null with an error that lists the candidates.
      public static string Key<T>(IDictionary<string, T> items, string typed, string kind, out string error);
  }
  // A cluster of one structure and its own slots, as an anchor. PlanSeed and LootSeed as Roll gives them.
  public static RolledCluster ClusterRoll.RollStructure(ContentRegistry registry, StructureDef structure, PlanetInfo planet, int seed);

  public sealed class CommandServer
  {
      public CommandServer(ContentRegistry content, IFactions factions, SpawnRunner spawns);
      // sender 0: the server's own console or a test. reply is called for every line of answer.
      public void Run(string text, ulong sender, Action<string> reply);
  }
  ```
- **Flow.** `CommandClient` (not on a dedicated server) takes a typed line that starts with
  `/sy`, sets `sendToOthers = false` and sends the text as UTF-8 with `SendMessageToServer`.
  The server's handler checks the sender: allowed when `IsUserAdmin(sender)`, or when the
  message came from the server itself. It calls `CommandServer.Run`; each reply line goes
  back with `SendMessageTo`, or straight to `ShowMessage` when the sender is the local
  machine. One message id for both directions, a constant.
- **Where:** `at`, or the sender's `IMyPlayer.GetPosition()`. The planet is
  `MyGamePruningStructure.GetClosestPlanet`; the spot must lie within the planet's maximum
  radius plus 1000 m. The site is used as given (design §5.3).
- **Seed:** `seed`, or a random one, which the reply names.
- **Replies:** on start `Farm (ScrapyardExample), seed 110, at <x> <y> <z>`, numbers with
  every digit; then `planned 14 pieces, 2 left out` or `not placed: <rejection>`; then
  `spawned 14 pieces` or `spawned 13 pieces, 1 failed: <first failure>`.
- **Game setup warnings** (design §9) are logged by the session at start: trash removal on
  (`TrashRemovalEnabled`), `StationVoxelSupport` on, `ResetOwnership` on,
  `EnableSelectivePhysicsUpdates` on.

- [ ] **Step 1: Unit tests.** `AdminCommandTests`: `/sy theme Farm`;
  `/sy theme "ScrapyardExample/Farm" seed 110 at 1.5 -2 3e3`; `/sy structure "(NPC-SY) Hangar #01"`;
  `/SY Help`; `hello` and `/system x` are not the engine's; errors for a missing id, a
  seed that is no integer, `at` with two numbers, an unknown word, an unclosed quote, a
  number written with a comma. `ContentLookupTests`: full key; bare id in one mod; bare id
  in two mods names both; unknown id says so; case must match. `ClusterRollTests`: a
  structure rolled alone has its own slots and no theme slots, and the same seed gives the
  same roll.
- [ ] **Step 2: Run them.** Expected: FAIL, types not defined.
- [ ] **Step 3: Implement the engine side.**
- [ ] **Step 4: In-game case `commands-spawn`,** through `CommandServer.Run` with sender 0
  and `at` a recorded site: `/sy theme Farm seed 110 at …` replies the three lines and the
  cluster's grids are in the world; the same line again gives the same plan (same piece
  count, same first-piece matrix); `/sy structure "(NPC-SY) KCLang Truck #03" at …` gives
  the truck with its wheelbarrow. Review Focus 5: an unknown theme, an ambiguous id (a
  copy of the registry to which a second mod's theme `Farm` was added), a spot 100 km from the planet, a theme taken out
  by `OwnerCheck`, and a sender without a player and without `at` each give one reply that
  says why, and no grid appears. A sender that is no admin is refused before parsing (the
  handler's check, called directly).
- [ ] **Step 5: Implement the game side** and the warnings.
- [ ] **Step 6: Run the suite.** Expected: `RESULT: passed`.
- [ ] **Step 7: Hendrik tries it in a local creative world** with the example mods:
  `/sy help`; `/sy theme Farm` a few times on flat and on sloping ground;
  `/sy structure "(NPC-SY) Hangar #01"`; one spawn repeated with its seed and `at`. What he
  sees that the cases do not measure (how it looks, how it settles, trees) is written
  down. Stop for review; commit.

### Task 9: Documents

**Files:**
- Modify: `docs/Scrapyard-Reimplementation-Design.md`, `docs/Scrapyard-Implementation-Notes.md`,
  `docs/plans/2026-12-09-roadmap.md`

- [ ] **Step 1: Design as built.** §6.1: creation costs its tick, batches, the piece
  timeout, what is reset in a builder; §6.2: the disconnect check and what happens to the
  parts; §7: spawn protection as task 1 found it; §9: the command syntax and replies, the
  two further world settings that get a warning; §12: the points now settled.
- [ ] **Step 2: Notes.** One section per finding of tasks 1, 6 and 7 with its numbers;
  corrections to what the notes said before (creation gives the tick no relief; volumetric
  test is "content over 0"; a sleeping dynamic grid keeps its sector; `MessageEntered`
  and `fromServer`; `WriteFileInWorldStorage` truncates).
- [ ] **Step 3: Roadmap.** Phase 6 done. Phase 7 gets: the marker in `PieceBuilder.Finish`,
  protection restored at load, split parts and their protection, "repeat cluster N".
  Phase 8: the terrain re-check before a spawn that waited. Phase 11: `SpawnSettings` as
  world settings, the engine's log file (it can't be appended to across sessions), the
  draw option of spawn-structure. Phase 12: a faction definition needs `<Type>None</Type>`; whether freeing a prefab gives
  memory back, with the full prefab set.
- [ ] **Step 4: Run the suite.** Expected: `RESULT: passed`. Stop for review; commit.
