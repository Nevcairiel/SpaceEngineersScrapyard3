# Phase 6: Spawn Pipeline Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A planned cluster stands in the world: every piece of a `ClusterPlan` is created
from its prefab, processed, owned by the theme's faction and placed at the planned matrix.
An admin spawns a theme or a single structure with a chat
command. It is proven by in-game cases on the dedicated server that spawn the example
clusters and measure where the grids are.

**Architecture:** One pure engine class, `SpawnJob`, decides the order and the pace: which
pieces are started, how many blocks per tick, and what happens when a piece fails. It sees
the game through `IPieceFactory`. The game's own spawner creates the grids
(`IMyPrefabManager.SpawnPrefab`): it clones, remaps, owns, places and initialises them on a
pool thread and adds a prefab's grids in one tick. It takes a prefab name, so the edited
clones of a piece are put into one of the core mod's placeholder prefabs
(`MyPrefabDefinition.InitLazy`, as MES does) and spawned under its name. A content
prefab's own definition is only read. The game side has four parts: `PrefabLoader` (the
one owner of loading and unloading, with use counts), `PieceBuilder` (copies and edits the
grid builders on a worker), `PlaceholderPool` (which placeholder is free) and `PieceHandle`
(one piece from its prefab to its grids in the world).
`SpawnRunner` in the session steps plan jobs and spawn jobs each tick. Commands are parsed in
the engine and carried from client to server by a secure message.

**Tech Stack:** C# 6; `MyAPIGateway.Parallel.Start`; `MyObjectBuilder_CubeGrid.Clone()`;
`MyPrefabDefinition.InitLazy`;
`MyAPIGateway.PrefabManager.SpawnPrefab` with `SpawningOptions.UseOnlyWorldMatrix |
SetAuthorship`; `MyCubeGrid.DetectDisconnectsAfterFrame`;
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
- The game's state is touched on the game thread only. Our worker does pure data work:
  loading a prefab file, cloning and editing builders.
- A content prefab's definition is never changed: its builders are read and cloned. Only
  the core's own placeholder prefabs are written to.
- The engine never depends on its own mod name or folder (the testing mod compiles the same
  source).
- Each task stops for Hendrik's review. Commit only after approval, on `master`, without
  attribution lines.
- Verification for every task: `powershell -File tools\Run-Tests.ps1` ends with
  `RESULT: passed`. Unit tests only: `dotnet test Scrapyard.sln`.
- An in-game case removes every grid it spawned before it ends.

## Decisions taken with Hendrik

- **The grid marker is phase 7's.** Phase 6 writes none. `PieceBuilder` has one place where
  a builder is finished before creation; phase 7 adds the marker there.
- **The engine never creates a faction.** `CreateNPCFaction` cuts a tag to 4 characters
  ("SCRAP" becomes "SCRA"), and the game creates every `IsDefault` faction definition of a
  mod on each load, also in an existing save. A content mod ships its faction as a
  definition. A theme whose `Owner` tag does not exist is disabled with an error. Design
  §6.3 is rewritten in task 2.

- **`SpawnPrefab` creates the grids** (after task 1's numbers).
  `CreateFromObjectBuilderParallel` holds the game thread for the whole init, 7 to 40 ms
  over a tick per piece and 200 to 540 ms at the first use of a prefab. `SpawnPrefab` and
  `MyEntities.CreateAsync` leave the game thread only the adding. `CreateAsync` by the code
  never calls back in an offline world and no reference mod uses it.
- **Placeholder prefabs, as MES has them** (2026-12-11, after comparing the loader with
  MES and LiteNPCSpawner). The plan first put a structure's edited builders into the
  content prefab's own definition and the originals back afterwards, which is
  LiteNPCSpawner's way. Then anyone else who spawns that prefab meanwhile gets the edited
  one, a mistake in the bookkeeping leaves a prefab changed for the session, and two
  structures on one prefab have to wait for each other. With placeholders the original is
  only read. Task 4's first step tries it; if `InitLazy` is too slow on the game thread
  and can't run on a worker, or the game spawns something else from a placeholder than
  from the original, the question comes back to Hendrik.
- **No spawn protection in this phase.** A grid created with `DestructibleBlocks = false`
  never takes collision damage again. Created destructible and switched off after the add,
  it is protected and can break again later, but not in every case at once (notes, *Spawn
  protection*). Pieces spawn destructible. Task 7 counts blocks before and after settling;
  if pieces break, protection comes back to Hendrik as its own task with those numbers.

## Scope calls made in this plan (for review)

- **Not in this phase:** the marker, the cluster table and "repeat cluster N" (phase 7); the terrain re-check before a spawn (phase 8, where a plan
  can wait before it is spawned; a command spawns at once); loot (phase 9); the option of
  spawn-structure that draws the frame, the world settings file and the engine's own log
  file (phase 11). Until the log file exists, a job's theme, seed and site go to the game
  log and into the reply to the admin.
- **Settings are constants for now** (`SpawnSettings`): block budget per tick, sample
  budget per tick (500, design §10), piece timeout. Phase 11 makes them world settings.
- **Command syntax** (design §12 leaves it to the builder), task 8:
  `/sy theme <id> [seed <n>] [at <x> <y> <z>]`, `/sy structure <id> [seed <n>] [at <x> <y> <z>]`,
  `/sy help`. An id with spaces is written in double quotes. An id without its mod
  (`Farm` for `ScrapyardExample/Farm`) is taken when exactly one mod has it.
- **Spawn-structure plans the structure as an anchor** with its own slots and no theme, so
  pinned children appear and offsets can be tested. `Owner` comes from its mod's
  `<Defaults>`.
- **A pinned piece is started when its parent is in the world.** The game adds a piece's
  grids in the tick its pool task completes, so the engine can't make two pieces appear in
  the same tick. Parent first is the order that never drops a child onto nothing. The
  child is placed at its planned matrix a few ticks after the parent (2 for a single grid,
  3 more at the first use of a prefab). What a parent without a static grid moves in those
  ticks is measured in task 7 (the wheelbarrow on the truck).
- **Nothing starts before the anchor is in the world,** so a failed anchor leaves nothing
  behind.
- **At most 30 pieces are being created at once,** one per placeholder (MES has 30 too).
  A piece that finds none free waits for one; the wait counts towards its timeout.
- **The testing mod gets the core's placeholder file by a link,** as it gets the core's
  scripts: the core mod is not loaded in the test world.

## What is already known

Read in the decompiled game and the reference mods (session scratchpad, `phase6-api-a` and
`phase6-api-b`). Task 1 tried what could change the design; its numbers are in the notes
(*Creating grids*, *Spawn protection*) and its two decisions above.

- **`SpawnPrefab` in detail** (`MyPrefabManager.CreateGridsFromPrefab`, on a pool thread):
  - It reads `definition.CubeGrids` there, several times, and clones each element. The
    edited builders must be in the definition from the call until the callback.
  - `MyPrefabDefinition.InitLazy(MyObjectBuilder_PrefabDefinition)` is public and MES
    ships with it. It takes the builder's `CubeGrids` as the definition's array, computes
    the bounding box from every grid's blocks, sets `CreatePhysics = true` and the mirror
    planes null on each grid, and sets `Initialized`. It also takes `Icons`, `DisplayName`,
    `Description`, `EnvironmentType` and `TooltipImage` from the builder. With neither
    `CubeGrid` nor `CubeGrids` in the builder it changes none of the grids.
  - `MyPrefabDefinition.Unload()` drops the array of that one definition. A placeholder
    that is read while unloaded loads its own file again.
  - With `UseOnlyWorldMatrix`, each grid's matrix becomes `grid * inverse(reference) *
    world`, where the reference is the first grid with the most blocks **in the array as it
    is then**. The bounding sphere is not used. So `world` is the matrix the reference grid
    shall have: its `ToPiece` times the piece's planned matrix.
  - With an owner id and `SetAuthorship`, every block gets `Owner`, `BuiltBy` and
    `ShareMode = Faction`. Ids are remapped over all grids together.
  - A grid whose entity has no block is created and not added; what becomes of it is not
    traced (task 4 tries it).
  - The completion runs on the game thread also when the worker threw: it adds what was
    created and calls the callback. A failure shows as fewer grids than expected.
  - The callback runs after every grid was added and placed, in the same tick.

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
    the file is read again on the next spawn. Not traced: who waits on
    `MyPrefabManager.PendingGrids`.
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
    `DestructibleBlocks = false` and switched to true later never takes collision damage
    again (task 1).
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
    SpawnSettings.cs      constants: BlocksPerTick, SamplesPerTick, PieceTimeoutTicks
    IPieceFactory.cs      IPieceFactory, IPieceHandle, PieceProgress
    SpawnJob.cs           order, budget, failure rules
    OwnerCheck.cs         IFactions; disables themes whose Owner faction is missing
  Engine/Commands/
    AdminCommand.cs       the parsed command and AdminCommands.TryParse
    ContentLookup.cs      an id as typed to a theme or a structure
  Engine/Planning/ClusterRoll.cs   + RollStructure
  Game/Prefabs/PrefabLoader.cs     use counts per prefab file; GameData reads through it
  Game/Spawning/
    PieceBuilder.cs       clone, remove blocks, sanitise
    PlaceholderPool.cs    the core's placeholder prefabs: which is free, builders in and out
    PieceHandle.cs        one piece: its builders, a placeholder, SpawnPrefab, the result
    PieceFactory.cs       IPieceFactory over them
    SpawnRunner.cs        plan jobs and spawn jobs, stepped each tick
    GameFactions.cs       IFactions
  Game/Commands/
    CommandClient.cs      MessageEntered, sends the text, shows the reply
    CommandServer.cs      admin check, parse, run, reply
  Game/ScrapyardSession.cs         becomes an updating component; owns runner and commands
mods/ScrapyardCore/Data/Prefabs/ScrapyardPlaceholders.sbc   30 prefabs without grids
mods/ScrapyardExample/Data/Factions.sbc
mods/ScrapyardTests/.../Tests/Cases/   OwnerFactionTest, PrefabLoaderTest, PlaceholdersTest,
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
2. **Grid creation fails or never calls back:** the game created fewer grids than the
   piece has, or no callback came within `PieceTimeoutTicks`. The piece fails, what was
   created of it is closed, and the job goes on. (Tasks 5, 6)
3. **The session ends while a job runs:** grids that arrive afterwards are closed, and no
   callback is given to the engine any more. (Task 6)
4. **One prefab used twice at once:** two fence panels of a line, two jobs, or two
   structures with different processing each get their own clones in their own
   placeholder, and the prefab's file stays loaded until the last of them has cloned.
   With every placeholder busy a piece waits. (Tasks 3, 4, 6)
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

**Done.** All calls pass the whitelist. The numbers and the drop tests are in the notes.
The two decisions are under *Decisions taken with Hendrik*: `SpawnPrefab` creates the
grids, and there is no spawn protection in this phase. Tasks 4 to 6 below were rewritten
for them.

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

- [x] **Step 1: Unit tests** in `OwnerCheckTests`: a theme with a known owner stays and
  nothing is logged; a theme with an unknown owner is gone from `registry.Themes` and one
  error with the text above names it; two themes with the same unknown owner give two
  errors; the structures and pools of a disabled theme stay.
- [x] **Step 2: Run them.** Expected: FAIL, `OwnerCheck` not defined.
- [x] **Step 3: Implement `OwnerCheck` and `GameFactions`**
  (`MyAPIGateway.Session.Factions.TryGetFactionByTag(tag)`, its `FounderId`).
- [x] **Step 4: `Factions.sbc` in the example mod:** tag `SCRAP`, name "Scrapyard
  Wreckers", `IsDefault` true, `<Type>None</Type>`, `DefaultRelation` Enemies,
  `AcceptHumans` false, `AutoAcceptMember` false, `StaticReputation` true,
  `StartingReputation` -1500.
- [x] **Step 5: The session runs the check in `BeforeStart()`,** not in `LoadData()`: the
  game creates default factions while it loads the session, and whether that is before a
  mod's `LoadData` is not known. The messages go to the game log as the load messages do.
- [x] **Step 6: In-game case `owner-faction-found`:** `SCRAP` exists and has a founder; the
  three example themes are still in the registry; `OwnerCheck.Apply` on a copy of the
  registry with a theme owned by `NOPE` removes it.
- [x] **Step 7: Rewrite design §6.3** to the decision above, with the `<Type>` trap for the
  conversion (phase 12 gets a line in the roadmap).
- [x] **Step 8: Run the suite.** Expected: `RESULT: passed`. Stop for review; commit.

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

- [x] **Step 1: In-game case `prefab-loader-counts`:** acquire the fence twice, release
  once: the definition is still `Initialized`; release again: it is not. Acquire on a
  worker (`Parallel.Start`) while the game thread acquires and releases the same prefab
  100 times: no exception, the array is never null, and at the end it is unloaded. A
  prefab that was loaded before the loader touched it stays loaded after acquire and
  release. An unknown name gives null and needs no release.
- [x] **Step 2: Run it.** Expected: FAIL, `PrefabLoader` not defined.
- [x] **Step 3: Implement** with one lock around load, count and unload; the array
  reference is taken into a local inside the lock (notes, *Prefab loader races*).
- [x] **Step 4: `GameData.ReadPrefab` and `FreePrefab` go through it;** its own
  `_filesLoadedHere` goes. `prefabs-readable` and `example-prefabs-measured` still pass.
- [x] **Step 5: Run the suite.** Expected: `RESULT: passed`. Stop for review; commit.

### Task 4: A piece's builders and the placeholders

**Files:**
- Create: `Game/Spawning/PieceBuilder.cs`, `Game/Spawning/PlaceholderPool.cs`,
  `mods/ScrapyardCore/Data/Prefabs/ScrapyardPlaceholders.sbc`,
  `Tests/Cases/PlaceholdersTest.cs`
- Modify: `tools/Link-Mods.ps1` (links `mods\ScrapyardCore\Data\Prefabs` into the testing
  mod as `Data\Prefabs\Core`), `.gitignore` if the link needs it, `Tests/GameTestList.cs`

**Interfaces:**
- Consumes: `PrefabLoader.Acquire/Release`; `StructureDef.Piece` (`PieceMeasure`, its
  `Grids[i].ToPiece`, `Static`, `Blocks`, `BlocksInFile`, `Removed`).
- Produces:
  ```csharp
  public sealed class BuiltPiece
  {
      public MyObjectBuilder_CubeGrid[] Grids;   // clones, one per grid of the prefab that has a block left, in its order
      public bool[] LostBlocks;                  // per grid of Grids: fewer blocks spawn than the prefab has (removed, or not known to the game)
      public int Reference;                      // index in Grids of the first grid with the most blocks
      public MatrixD ReferenceToPiece;           // that grid's ToPiece
      public string Failure;                     // null when built
  }
  public static class PieceBuilder
  {
      // Pure data work, safe on a worker. grids is the array from PrefabLoader.Acquire and
      // is not changed. The same for every spawn of the structure: no position, no owner,
      // no ids.
      public static BuiltPiece Build(StructureDef structure, MyObjectBuilder_CubeGrid[] grids);
  }
  public sealed class PlaceholderPool
  {
      public const int Count = 30;
      public static string NameOf(int index);    // "Scrapyard Placeholder 01" to "… 30"
      // Finds the placeholder prefabs. Missing is how many the game doesn't have.
      public PlaceholderPool();
      public int Missing { get; }
      public int Free { get; }
      // Game thread. Puts the builders into a free placeholder and returns its name, or
      // null when none is free. Every name returned is given back with Return.
      public string Take(MyObjectBuilder_CubeGrid[] grids);
      public void Return(string name);           // game thread; the placeholder drops the builders
  }
  ```
- What `Build` does, in this order:
  1. Fails when the number of grids or a grid's block count is not the measured one: `the
     prefab '<name>' is not as it was measured at load (grid <i> has <n> blocks, <m> were
     measured). Restart the session`. Grids are counted from 1, as in the load messages.
  2. Clones each grid. Removes the blocks at `Removed`, highest index first;
     `ConveyorLines = null` where a block went. A grid left without a block is left out
     of `Grids` (the planner already treats it as not spawned; step 1 showed the game
     places the others right without it).
  3. `IsStatic` from `GridMeasure.Static`; `IsUnsupportedStation = false`.
  4. `LinearVelocity` and `AngularVelocity` zero, `Name = null`, `IsNpcSpawnedGrid = false`,
     `IsRespawnGrid = false`, `LocalCoordSys = 0`, `Immune = false`, `CreatePhysics = true`,
     `DestructibleBlocks = true`, `JumpDriveDirection` and `JumpRemainingTime` null; a
     cockpit's `Pilot` null; a landing gear `IsLocked =
     false` with no `AttachedEntityId`.
  5. The place where phase 7 writes the marker: a private `Finish(grid)` that is empty.
- `PlaceholderPool.Take` builds a `MyObjectBuilder_PrefabDefinition` with the grids and
  calls `InitLazy` on the placeholder's definition; `Return` calls its `Unload()`. The
  session logs one error when `Missing` is above 0 (`<n> of the 30 placeholder prefabs are
  missing; the core mod's Data/Prefabs folder is incomplete`) and then spawns nothing.

- [x] **Step 1: Try the placeholder route first.** Done; the numbers are in the notes
  (*Placeholder prefabs*). The route holds: the link works, `InitLazy` costs under 0.2 ms
  on the game thread and needs only `CubeGrids`, a placeholder spawn is the same as a
  spawn by the prefab's own name, two placeholders from one prefab don't mix, a
  placeholder can be used again, and a grid without blocks is left out of the array (the
  others are then placed exactly). Nothing in this task or task 6 changes. Reading a
  prefab's file again on a worker took 0.5 to 1.8 ms, so the loader as built (unload with
  the last release) costs nothing noticeable per piece.
- [x] **Step 2: In-game case `placeholders-hold`,** no grid is created. With the truck, the
  hangar, the fence, the rail bridge and the harvester:
  - `Build`: block counts per grid are `PieceMeasure`'s; no block named `DeleteThisBlock`
    and no Remote Control is left; `ConveyorLines` is null exactly on the grids that lost
    a block; `IsStatic` as measured; `Reference` and `ReferenceToPiece` as counted by the
    case; the input array still has every block and its grids are other objects than the
    built ones;
  - with a `PieceMeasure` whose first grid's `BlocksInFile` is one too many, `Failure` is
    the text above (Review Focus 1);
  - `Take` returns a name whose definition is `Initialized` and holds exactly the given
    builders; 30 takes give 30 different names and the next gives null; after `Return` the
    definition is not `Initialized`, `Free` is one more, and the next `Take` returns a
    name again;
  - after all of it the five content prefabs' definitions hold what they held before (the
    same array object where they were loaded).
- [x] **Step 3: Run it.** Expected: FAIL, `PieceBuilder` not defined.
- [x] **Step 4: Implement `PieceBuilder.Build` and `PlaceholderPool`,** the placeholder
  file and the link.
- [x] **Step 5: Run the suite.** Expected: `RESULT: passed`. Stop for review; commit.

### Task 5: The spawn job

**Files:**
- Create: `Engine/Spawning/SpawnSettings.cs`, `IPieceFactory.cs`, `SpawnJob.cs`,
  `projects/ScrapyardUnitTests/Spawning/SpawnJobTests.cs`, `FakePieceFactory.cs`

**Interfaces:**
- Produces:
  ```csharp
  public enum PieceProgress { Working, InWorld, Failed }
  public interface IPieceHandle
  {
      PieceProgress Progress { get; }
      string Failure { get; }     // when Failed
      void Discard();             // closes the piece's grids, now or when they arrive; safe in any state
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
      public int StartedBlocks { get; }              // what the last step took from the budget
      public void Cancel();                          // discards every piece that is still Working
  }
  public static class SpawnSettings
  {
      public const int BlocksPerTick = 1000;
      public const int SamplesPerTick = 500;
      public const int PieceTimeoutTicks = 600;
  }
  ```
- **A step:** first every started piece is looked at: `InWorld` becomes `Added`; `Failed`
  is recorded with its message, and every piece that hangs on it (`PlannedPiece.Parent`),
  directly or through others, is `Skipped`. Then waiting pieces are started in the plan's
  order while the blocks started in this step are under the budget; the first piece of a
  step is started whatever its size. A piece can be started when the anchor is `Added`
  and, if it has a parent, the parent is `Added`. A piece that can't be started yet is
  passed over, not waited for. A piece's blocks are `Structure.Piece.Blocks`.
- **The anchor** is the plan's first piece and is started alone.
- **A budget of 0 or less** starts nothing; the step still looks at its started pieces.
  `SpawnRunner` takes `StartedBlocks` off the tick's budget after each job. A later job
  can still start one large piece with a single block of budget left, so a tick can go
  over `BlocksPerTick` by the largest piece.
- **`Cancel`** on a running job: a started piece is discarded and `Failed` with `the job
  was cancelled` (or its own words if it has failed meanwhile), a waiting piece is
  `Skipped`, the job is `Failed`. On a finished job it does nothing.
- **A piece `Working` for more than `PieceTimeoutTicks` steps** is discarded and fails with
  `it was not created in time`.
- **The anchor fails:** the job is `Failed`; nothing else was started. Any other failure
  leaves the job running. The job is `Done` when no piece is `Waiting` or `Started`.
- `BlocksPerTick` is a first value from task 1 (adding 500 blocks in one grid cost 1 to 2
  ms, 2000 blocks in 18 grids 5 to 11 ms); task 7 looks at the tick lengths of a whole
  cluster and corrects it.

- [x] **Step 1: Unit tests** with `FakePieceFactory` (handles come into the world after a
  set number of steps, or fail, or never answer; it records the step of each `Start` and
  `Discard`):
  - `TheAnchorIsStartedAloneAndFirst`
  - `PiecesAreStartedInThePlansOrderOnceTheAnchorIsIn`
  - `APinnedPieceIsStartedOnlyWhenItsParentIsIn` (the wheelbarrow on the truck)
  - `APieceBehindAWaitingChildIsNotHeldUp`
  - `TheBudgetLimitsWhatAStepStarts` (three pieces of 400 blocks, budget 500: two steps start them)
  - `OnePieceOverTheBudgetIsStartedAlone`
  - `AFailedPieceIsLeftOutAndTheJobGoesOn`
  - `WhatIsPinnedOnAFailedPieceIsSkippedAndNeverStarted` (also through a second pinned piece)
  - `AFailedAnchorFailsTheJobAndNothingElseWasStarted`
  - `APieceThatNeverAnswersIsDiscardedAndFailsAfterTheTimeout`
  - `CancelDiscardsWhatIsWorkingAndStartsNothingMore`
  - `AJobWithOnePieceIsDoneInTheStepItIsIn`
- [x] **Step 2: Run them.** Expected: FAIL, `SpawnJob` not defined.
- [x] **Step 3: Implement `SpawnJob`.** No iterator is needed; one state per piece.
- [x] **Step 4: Run** `dotnet test Scrapyard.sln`. Expected: all pass, `EngineIsPureTests`
  included. Stop for review; commit.

### Task 6: Pieces in the world

**Files:**
- Create: `Game/Spawning/PieceHandle.cs`, `PieceFactory.cs`, `SpawnRunner.cs`,
  `Tests/Cases/PiecesStandTest.cs`
- Modify: `Game/ScrapyardSession.cs` (`MyUpdateOrder.BeforeSimulation`, owns the runner),
  `Tests/GameTestList.cs`

**Interfaces:**
- Consumes: `SpawnJob`, `IPieceFactory`, `PrefabLoader`, `PieceBuilder`, `BuiltPiece`,
  `PlaceholderPool`.
- Produces:
  ```csharp
  public sealed class SpawnRunner
  {
      public SpawnRunner(PrefabLoader loader, PlaceholderPool placeholders);
      // Spawns a finished plan. done is called once, on the game thread, when the job ends.
      public SpawnJob Spawn(ClusterPlan plan, long owner, Action<SpawnJob> done);
      public void Update();     // once per tick
      public void Unload();     // cancels every job; nothing is called afterwards
  }
  ```
  and on the session `public static SpawnRunner Spawns { get; }`, null on a client and
  outside a session.
- **`PieceHandle`,** in three stages:
  1. *Building,* on a worker (`Parallel.Start`): `PrefabLoader.Acquire(prefab)`,
     `PieceBuilder.Build`, `PrefabLoader.Release`. A prefab that is gone or unreadable and
     a failed build fail the handle with their message, in the completion on the game
     thread.
  2. *Waiting for a placeholder,* on the game thread: `PlaceholderPool.Take(built.Grids)`.
     With none free the handle is asked again in each `SpawnRunner.Update`, in the order
     the handles came (`PieceFactory.Update` keeps that list). With no placeholder prefab
     at all a piece fails at once.
  3. *Spawning:* `MyAPIGateway.PrefabManager.SpawnPrefab(list, placeholder, position,
     forward, up, zero, zero, null, SpawningOptions.UseOnlyWorldMatrix |
     SpawningOptions.SetAuthorship, owner, false, callback)`, where position, forward and
     up are those of `built.ReferenceToPiece * piece.World`. The callback returns the
     placeholder. Then: discarded meanwhile, it closes every grid of the list; with fewer
     grids than `built.Grids.Length` it closes them and fails with `the game created <n>
     of its <m> grids`; else it is `InWorld` and calls `DetectDisconnectsAfterFrame()` on
     each grid that lost blocks.
  `Discard` in stage 1 or 2 ends the handle without a spawn; on a handle that is
  `InWorld` it closes its grids.
- **`SpawnRunner.Update`** first lets waiting handles take a placeholder, then steps every
  spawn job with `SpawnSettings.BlocksPerTick`, shared between the jobs of a tick in the
  order they were given. `Unload` cancels the jobs; a spawn callback that comes afterwards
  closes its grids and returns its placeholder.

- [x] **Step 1: In-game case `pieces-stand`.** It plans single structures as anchors near a
  site of the test planet that the recorded plans use, each on the next spot where
  `PieceStand.At` reports no failure, spawns each alone through
  `ScrapyardSession.Spawns`, and removes it again. Checked in the tick the job is done:
  - *Fence:* one static grid at the planned matrix (position within 0.01 m, axes within
    0.001), owned by nobody (no ownable block), destructible.
  - *Truck:* one dynamic grid at the planned matrix; `BigOwners` holds the founder of
    `SCRAP`; every block's `BuiltBy` is the founder; 509 blocks; no block named
    `DeleteThisBlock` and no Remote Control.
  - *Harvester:* 6 grids, each at `ToPiece * world`, all in one mechanical group after 10
    ticks.
  - *Rail bridge:* 18 grids added in the same tick (their count goes from 0 to 18 between
    two ticks); the base static. 60 ticks on, at least one of its three landing gears
    holds another grid of the bridge.
  - *Hangar:* static; after 120 ticks the parts its `DeleteThisBlock` blocks held are
    grids of their own or gone, and the hangar's main grid is still static (the roadmap's
    open point on a static piece buried 0.5 m).
  - *Twice:* the truck spawned two times at once, by two jobs: no entity id occurs twice
    in the world, both have 509 blocks, and afterwards the truck's own definition has the
    block count of the file and every placeholder is free.
  - *More than there are placeholders:* 35 fences started in one tick (one job each)
    while the case holds 25 of the 30 placeholders: all stand, and at no time were more
    than 5 taken.
  - *Failure (Review Focus 2):* a structure whose measure was changed as in task 4 gives a
    job with that piece `Failed`, a message, and no grid of it in the world.
  - *Unload (Review Focus 3):* a runner of the case's own, unloaded one to six updates
    after `Spawn`: no grid of a running job is in the world 60 ticks later, `done` is not
    called after the unload, and every placeholder is free. At least one of the six
    unloads must come while the game is spawning the piece.
- [x] **Step 2: Run it.** Expected: FAIL, `SpawnRunner` not defined.
- [x] **Step 3: Implement** the three classes and the session's update.
- [x] **Step 4: Run the suite.** Expected: `RESULT: passed`. What the case measured
  (ticks from `Spawn` to done per structure, what the hangar's loose parts did) goes into
  the notes. Stop for review; commit.

### Task 7: Clusters in the world

**Files:**
- Create: `Tests/Cases/ClustersStandTest.cs`, `Tests/Cases/LoosePiecesRestTest.cs`
- Modify: `mods/ScrapyardExample/Scrapyard/Structures.xml` (the hangar's dumpster slot),
  `mods/ScrapyardTests/Expected/ClusterPlans.txt`
- Modify: `Game/Spawning/SpawnRunner.cs`, `Game/Spawning/PieceHandle.cs` and
  `PieceFactory.cs` (the hold), `Tests/GameTestList.cs`, `tools/Run-Tests.ps1`
  (says where `ClusterStands.Actual.txt` is), the notes, the design's §6.1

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

- [x] **Step 1: In-game case `example-clusters-stand`.** Jobs 1, 5 and 9 of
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
    within 1 m of its place **in the parent's frame**; the case also writes how far the
    parent had moved when the child was added;
  - no grid of the cluster has lost a block since it was added, split parts counted
    together. This is the measurement the protection decision waits for: the case writes
    the blocks of every piece when added and after the 900 ticks;
  - the longest tick while a cluster was spawned, against the mean of the 60 ticks before
    (for `BlocksPerTick`).
  The limits are first guesses. The case is run, the measured numbers are looked at with
  Hendrik, and the limits are set from them: a number over its limit is either a fault to
  fix or a fact to accept and write down.
- [x] **Step 2: Run it.** Expected: FAIL, `PlanAndSpawn` not defined.
- [x] **Step 3: Implement `PlanAndSpawn`.**
- [x] **Step 4: Run, read the numbers, decide the open points with them** (each goes into
  the notes with its numbers):
  - what a dynamic piece does that is laid on the ground with no clearance (roadmap), and
    whether it sinks in its first 10 frames. If it does: `PrefetchShapeOnRay` before the
    piece is started, or dynamic pieces a few ticks after static ones (design §6.1);
  - whether the truck and wheelbarrow in the hangar come to rest, pinned 0.5 m over the
    floor (`y=3`), and whether the example should say 2.5;
  - whether wheels and rotor parts stay on;
  - whether any piece lost blocks while settling. If one did, the numbers go to Hendrik
    with the question of spawn protection (notes, *Spawn protection*);
  - whether `BlocksPerTick` holds.
- [x] **Step 5: Record `Expected/ClusterStands.txt`** only if the numbers repeat between
  two runs to the digits written; else the case asserts the limits alone and the file is
  not kept. Run the suite twice. Expected: `RESULT: passed` both times. Stop for review;
  commit.

**What came of it** (numbers in the notes, *Planet physics and dynamic grids* and *Clusters
through the spawn runner*):
- Loose pieces do sink in their first ticks, and a dumpster is thrown out by the ground when
  the collision comes. Static pieces first don't help: they don't make the planet build
  collision. `PrefetchShapeOnRay` does nothing before the planet's first collision of the
  session; after that it should work by the code, and was not tried.
  Decided with Hendrik: a loose piece on the terrain is held in its place until rays under
  it meet the planet (`PieceHandle.Hold`). The case `loose-pieces-rest` (ten dumpsters on
  ground of their own) is its test.
- Limits as set from the numbers: 15° for a loose piece instead of 10° (the wheelbarrow
  rests at 11°); 2 m for a loose piece of several grids (a harvester settles 0.8 m here and
  went 1.4 m down elsewhere); the box corner under the ground only for pieces of one grid.
  The tick lengths are written, not asserted.
- `Expected/ClusterStands.txt` is not kept: the loose pieces' numbers differ between runs.
- The one piece that lost blocks did so because the example had put it into its parent's
  blocks: the dumpster pinned to the ground 14 m beside the hangar's pivot stood under a
  part of the hangar. The slot is now at -22 m, outside the hangar's box, and
  `Expected/ClusterPlans.txt` is recorded again (that dumpster's spot in four jobs, nothing
  else). No other piece lost a block, so the question of spawn protection was not raised
  by this task. `BlocksPerTick` holds.
- Open, for Hendrik: whether the example's hangar should pin its truck and wheelbarrow lower
  than 0.5 m over the floor; the wheelbarrow on the Farm's truck falls over (43°).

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

- [x] **Step 1: Unit tests.** `AdminCommandTests`: `/sy theme Farm`;
  `/sy theme "ScrapyardExample/Farm" seed 110 at 1.5 -2 3e3`; `/sy structure "(NPC-SY) Hangar #01"`;
  `/SY Help`; `hello` and `/system x` are not the engine's; errors for a missing id, a
  seed that is no integer, `at` with two numbers, an unknown word, an unclosed quote, a
  number written with a comma. `ContentLookupTests`: full key; bare id in one mod; bare id
  in two mods names both; unknown id says so; case must match. `ClusterRollTests`: a
  structure rolled alone has its own slots and no theme slots, and the same seed gives the
  same roll.
- [x] **Step 2: Run them.** Expected: FAIL, types not defined.
- [x] **Step 3: Implement the engine side.**
- [x] **Step 4: In-game case `commands-spawn`,** through `CommandServer.Run` with sender 0
  and `at` a recorded site: `/sy theme Farm seed 110 at …` replies the three lines and the
  cluster's grids are in the world; the same line again gives the same plan (same piece
  count, same first-piece matrix); `/sy structure "(NPC-SY) KCLang Truck #03" at …` gives
  the truck with its wheelbarrow. Review Focus 5: an unknown theme, an ambiguous id (a
  copy of the registry to which a second mod's theme `Farm` was added), a spot 100 km from the planet, a theme taken out
  by `OwnerCheck`, and a sender without a player and without `at` each give one reply that
  says why, and no grid appears. A sender that is no admin is refused before parsing (the
  handler's check, called directly).
- [x] **Step 5: Implement the game side** and the warnings.
- [x] **Step 6: Run the suite.** Expected: `RESULT: passed`.
- [x] **Step 7: Hendrik tries it in a local creative world** with the example mods:
  `/sy help`; `/sy theme Farm` a few times on flat and on sloping ground;
  `/sy structure "(NPC-SY) Hangar #01"`; one spawn repeated with its seed and `at`. What he
  sees that the cases do not measure (how it looks, how it settles, trees) is written
  down. Stop for review; commit.

**As built, where it differs from the above:**
- `CommandServer` takes a fourth argument, `Func<ulong, bool> isAdmin`, and has
  `Receive(byte[] data, ulong sender, Action<string> reply)` for a message from a client:
  the admin check is there, before anything is read. The test world is offline, where the
  game calls everyone an admin, so the case could not test a refusal otherwise.
- `ContentLookup.Key` takes the content log as well and says why a definition that was
  written is not used (`WhyUnused`); that is how a theme taken out by `OwnerCheck` is
  explained.
- The world-setting warnings are `GameSetup.Warnings` in the engine layer, with unit tests.
- The last reply is `spawned 15 of 16 pieces: <first failure>` when not all came. The
  `planned` and `spawned` lines come together at the job's end.
- The client shows the typed line itself (`> /sy …`), since the game drops it.
- A message carries a ticket (`CommandWire`): the client shows only replies with its own.
  `fromServer` is also true for what another client broadcast and the server passed on.
- Only an admin may: there is no exception for "the server itself". A message the server
  sends itself comes with the local player's id (single-player, host), who is the owner.
- A sender who is no admin is told once; `Receive`'s reply takes the ticket and the line.
- Numbers in replies and in the log are written with `"G17"`, not `"R"`.
- Hendrik's try-out in single-player: the commands work from the chat. His one finding was
  the anchor spawned around him (next point); after the change he found it good. Nothing
  else was reported, so how clusters look and settle is not written down here.
- Without `at` the site is ahead of the sender, clear of the anchor by 10 m
  (`SpawnPlace.Ahead`), not the sender's own position: Hendrik's try-out showed that an
  anchor spawned around the admin is no use.
- With `ResetOwnership` the game strips owners during the load only and then turns the
  setting off (the finding in *Game API findings* above says less); the warning says so.

### Task 9: Documents

**Files:**
- Modify: `docs/Scrapyard-Reimplementation-Design.md`, `docs/Scrapyard-Implementation-Notes.md`,
  `docs/plans/2026-12-09-roadmap.md`

- [x] **Step 1: Design as built.** §6.1: the game's spawner and the placeholder prefabs
  (the sentence that the engine needs none goes), parents before children, the piece timeout, what is reset in a builder;
  §6.2: the disconnect check and what happens to the parts; §7: no spawn protection, and
  why; §9: the command syntax and replies, the
  two further world settings that get a warning; §12: the points now settled.
- [x] **Step 2: Notes.** One section per finding of tasks 1, 4, 6 and 7 with its numbers;
  what the reference mods do with prefabs and what sharing a prefab with another spawner
  can do (MES loads at spawn and never unloads; LiteNPCSpawner edits in place and unloads
  after every spawn); what `DefaultRelation` is read for (faction to faction, when a
  faction is created later);
  corrections to what the notes said before (*Creating grids* still names
  `CreateFromObjectBuilderParallel` as the route; volumetric
  test is "content over 0"; a sleeping dynamic grid keeps its sector; `MessageEntered`
  and `fromServer`; `WriteFileInWorldStorage` truncates).
- [x] **Step 3: Roadmap.** Phase 6 done. Phase 7 gets: the marker in `PieceBuilder.Finish`
  (or in the spawn callback), "repeat cluster N". Spawn protection: open, with task 7's
  numbers.
  Phase 8: the terrain re-check before a spawn that waited. Phase 11: `SpawnSettings` as
  world settings, the engine's log file (it can't be appended to across sessions), the
  draw option of spawn-structure. Phase 12: a faction definition needs `<Type>None</Type>`; whether freeing a prefab gives
  memory back, with the full prefab set.
- [x] **Step 4: Run the suite.** Expected: `RESULT: passed`. Stop for review; commit.

**As done, where it differs:** tasks 1, 4, 6, 7 and 8 had written their findings into the
notes as they went, so step 2 added only what was missing and the corrections. The design's
§8 lost its two mentions of spawn protection with §7. The roadmap's phase 6 points from
phases 4 and 5 are closed or moved, and it has a list *Found in phase 6*. Spawn protection
and the freeing of prefabs are put to phase 12, where the old content is.
