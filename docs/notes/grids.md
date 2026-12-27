# Grids

What was learned about bringing the grids of a piece into the world: loading and changing a prefab, spawning it, and
what then happens to the grids on the ground. What the engine does and why is in the
[design](../Design.md#6-spawn-pipeline).

*Read* means read in the game's code, *measured* and *tested* mean that it was run on the Torch dev server, where no
player was near unless it says so. The version of the game was not noted for most of it. What is marked *(1.211.019)*
was read in that version.

- [Spawning a piece](#spawning-a-piece)
  - [The route](#the-route)
  - [What `SpawnPrefab` does](#what-spawnprefab-does)
  - [Owner, builder and block limits](#owner-builder-and-block-limits)
  - [What a mod sees of a new grid, and when](#what-a-mod-sees-of-a-new-grid-and-when)
  - [When a spawn goes wrong](#when-a-spawn-goes-wrong)
  - [Placeholder prefabs](#placeholder-prefabs)
  - [The two routes not taken](#the-two-routes-not-taken)
  - [What spawning costs](#what-spawning-costs)
- [Loading prefabs](#loading-prefabs)
  - [How the game loads a prefab](#how-the-game-loads-a-prefab)
  - [What loading costs](#what-loading-costs)
  - [When another spawner uses the same prefab](#when-another-spawner-uses-the-same-prefab)
- [Changing the builders](#changing-the-builders)
  - [What a prefab brings along](#what-a-prefab-brings-along)
  - [Removing blocks](#removing-blocks)
  - [Static grids](#static-grids)
- [Splits](#splits)
- [Ground under a dynamic piece](#ground-under-a-dynamic-piece)
  - [When the planet has a collision](#when-the-planet-has-a-collision)
  - [How the planet makes it](#how-the-planet-makes-it)
  - [The hold](#the-hold)
  - [Holding a parent for what is pinned on it](#holding-a-parent-for-what-is-pinned-on-it)
  - [What was tried instead](#what-was-tried-instead)
  - [How grids dig into the ground](#how-grids-dig-into-the-ground)
- [How spawned pieces stand](#how-spawned-pieces-stand)
- [Trees and boulders](#trees-and-boulders)
  - [Where the server has trees](#where-the-server-has-trees)
  - [What a tree does to a dynamic piece](#what-a-tree-does-to-a-dynamic-piece)
  - [How trees are cleared](#how-trees-are-cleared)
  - [The margin](#the-margin)
  - [What a client sees](#what-a-client-sees)
  - [Trees that stay](#trees-that-stay)
  - [Boulders](#boulders)
  - [What clearing costs](#what-clearing-costs)
  - [The case `trees-cleared`](#the-case-trees-cleared)
- [Damage and spawn protection](#damage-and-spawn-protection)
- [Rays, terrain and tyres](#rays-terrain-and-tyres)
- [Reading grids and groups](#reading-grids-and-groups)
- [Faction](#faction)
- [Left on purpose](#left-on-purpose)

## Spawning a piece

### The route

`MyAPIGateway.PrefabManager.SpawnPrefab`, from a placeholder prefab of the engine's own:

- **Copy.** `PrefabLoader.Acquire` gives the content prefab's own `CubeGrids`. `PieceBuilder` clones each (`Clone()`),
  removes blocks and resets fields on the clone. This runs on a worker (`MyAPIGateway.Parallel.Start`). The builders of
  the content prefab are never changed.
- **Placeholder.** On the game thread,
  `MyPrefabDefinition.InitLazy(new MyObjectBuilder_PrefabDefinition { CubeGrids = clones })` puts the clones into one of
  the 30 empty prefabs that the core mod ships (`PlaceholderPool`). `Unload()` empties it again once the game has called
  back.
- **Spawn.**
  `SpawnPrefab(list, placeholderName, position, forward, up, ..., SpawningOptions.UseOnlyWorldMatrix, ownerId, callback)`.

All jobs together share a budget of blocks for each tick (`Spawn.BlocksPerTick`, case `runner-block-budget`). A piece is
started while the blocks started before it in the tick are under the number. So one piece goes over it. The blocks
counted are those of a piece's grids as they spawn, recorded at load.

`SpawnPrefab` replaced `CreateFromObjectBuilderParallel` with `RemapObjectBuilderCollection` and `AddEntity`, as the
first holds the game thread. The numbers are under [What spawning costs](#what-spawning-costs).

All calls that were looked at pass the game's whitelist: `MyEntities.CreateAsync`,
`MyCubeGrid.DetectDisconnectsAfterFrame`, `MyCubeGrid.DestructibleBlocks`, `MyGamePruningStructure.GetClosestPlanet`,
`MyPlanet.PrefetchShapeOnRay`, `Parallel.Start(Action, Action)`, `IMyFactionCollection.TryGetFactionByTag`.

### What `SpawnPrefab` does

Read, most of it in `MyPrefabManager`:

- **Placing.** With `UseOnlyWorldMatrix` each grid's matrix becomes `grid * inverse(reference) * world`. The reference
  is the first grid with the most blocks in the array as it is then. The bounding sphere is not used. So `world` is the
  matrix that this grid shall have: its `ToPiece` times the piece's planned matrix (`BuiltPiece.ReferenceToPiece`).
- **Ids** are remapped over all grids together: grid and block entity ids, `TopBlockId`, `RotorEntityId`, connector ids
  and toolbars. Not remapped are a landing gear's `AttachedEntityId` and a cockpit's `Pilot`. `PieceBuilder.Reset`
  clears both.
- **The entity `Name`** of a builder is kept when no live entity has it. So `Reset` sets it to null. Seen with a fence
  whose file has a `<Name>`: every spawn of it had that same entity name.
- **Threads.** The game clones the builders and creates the grids on a pool thread. It adds all of them in one
  completion on the game thread, which then calls back. It reads `definition.CubeGrids` several times on the pool
  thread. So the placeholder must stay filled from the call to the callback.
- **No checks.** It does not look for parts that don't hang together, and it tests no static grid for support.
- **The list it fills** is in the order of the builders (`CreateGridsFromPrefab`). A grid that came out with no block is
  left out. So with as many grids in the list as builders, the list's index is the builder's. `BuiltPiece.PrefabIndex`
  turns that into the prefab's index.
- **The overload without an owner id** passes the angular velocity as the linear one too *(1.211.019)*.
- **Clearing nothing.** `SpawnPrefab` clears no trees. MES and LiteNPCSpawner don't either. The game clears trees only
  for its own planetary installations and planet trade stations.

### Owner, builder and block limits

- With an owner id other than 0 every block gets `Owner` and `ShareMode = Faction`. A block keeps `Owner` only if it has
  a Computer component and the identity exists.
- **Never pass owner 0.** The game then sets no owner, and every block keeps the one that the prefab's file has.
  `SpawnRunner` passes on what it is given. Its callers (`PlacementJob`, `CommandServer`) refuse a faction without a
  founder.
- **`SetAuthorship` stays off.** It sets `BuiltBy`, which counts the block against that identity's limits. All NPC
  identities of a world share one budget (`NPCBlockLimits.Pirate`, world setting `PiratePCU`, 25,000 by default). An
  average example cluster takes about 2,700 of it (calculated). So nine or ten clusters would use it up, and the game's
  cargo ships, encounters and drones would stop (read, not seen in a world).
- `Reset` clears `BuiltBy` too. A prefab saved in a world can carry the id of a player, who would pay for the wreck. The
  game itself drops an id it does not know.
- A block with builder 0 is charged to nobody (read, `MySlimBlock.AddAuthorship`). Taking its ownership does not change
  its builder. So a claimed wreck counts against no player's limits.
- **Two effects of builder 0** (read):
  - The game corrects a grid's own PCU figure for a block that stops or starts working only when its builder exists
    (`MySlimBlock.m_componentStack_IsFunctionalChanged`). It subtracts the current value when the block goes. So the
    figure of a damaged or repaired wreck can be off until the world is loaded again. The game charges nobody by it. It
    shows the figure, and it can use it to limit what it sends to a client, which is off (`DYNAMIC_REPLICATION_RADIUS`).
  - A projector on a wreck projects without the check and the charge for its builder, even once a player owns it
    (`MyProjectorBase.InitializeClipboard`). No example prefab has a projector.
- Only the console version, with global block limits, checks a loaded world for more than 50,000 PCU without a builder
  (read, `TestUncountedPCUs`, `IsIgnorePcuAllowed`).
- "Remove owner" on the admin screen deletes every grid in its list whose owner is that of the selected one, and then
  the identity, if it has built no block (`MyGuiScreenAdminMenu.RemoveOwner_Implementation`). The founder of the owner
  faction can be such an identity. The faction keeps it as a member and as its `FounderId`, also over a load. So
  `OwnerCheck` sees a founder, and the blocks of later clusters get no owner (read, not seen in a world).

### What a mod sees of a new grid, and when

- The grid is constructed and initialised on the game's pool thread. `OnEntityCreate`, and the `Init` of a mod's game
  logic for the grid and its blocks, run there and not on the game thread.
- `MyEntities.Add`, and with it the event for an added entity, runs on the game thread for all grids of the prefab in
  one step, before the engine's callback. So a handler of that event sees a grid before `PieceHandle` knows that it has
  come. The tracker listens to no such event. `PieceHandle` tells it of the grids in the callback, see
  [tracking](tracking.md).
- **Mechanical links** (rotors, pistons, hinges, wheels) attach in the first update after the base grid is in the scene.
  The top block must be known by its id then. Otherwise the server clears `TopBlockId` and the link is lost for good.
  `SpawnPrefab` adds all grids of a prefab in one step, so they attach.
- **Mechanical groups don't exist yet in the callback.** MES waits one tick for that reason. Whoever walks connected
  grids there waits a tick too. Finding the base grid from the builders (`TopBlockId`) avoids this.
- **A piece can move in the very tick it arrives** (read, and measured with a rover of five grids). Callbacks run before
  the updates of the components, and those before physics. Wheels and rotor tops are attached before the first physics
  step of the same tick, and their poses don't change by it. So a dynamic piece that is not held, and that nothing hangs
  on, makes its first free step in the tick it arrives. To see its pose as planned, read it in the callback and not one
  tick later.
- **Landing gears take hold again by themselves.** The rail bridge has four magnetic plates, saved unlocked with
  auto-lock on, as the game's export leaves every gear (`MyGridClipboard.RemovePilots` unlocks them when a grid is
  copied). One is removed by its name. Of the other three, two were locked to another grid of the bridge 60 ticks after
  the spawn, and one held nothing.

### When a spawn goes wrong

- **Fewer grids than the piece has.** A harvester built with one grid emptied but left in the builders gave
  `the game created 5 of its 6 grids`. The five were closed and the piece failed.
- **A callback that never comes ends the game.** The completion of `SpawnPrefab` adds the grids and then works through a
  stack of callbacks: it sets each grid's position, fills the result list, raises
  `MyVisualScriptLogicProvider.PrefabSpawnedDetailed`, sets the properties and calls the caller last.
  `Parallel.RunCallbacks` has no handler for exceptions around it. Tried once: a handler of that event that throws took
  the dedicated server down (`FATAL Initializer` in the Torch log, the exception out of `MySession.Update`). So a faulty
  handler in any mod ends the server at the next prefab that anyone spawns. There is no state in which the grids are in
  the world, the game runs on and the engine was not told.
- For the same reason nothing may throw out of `PieceHandle.Arrived` and `Built`.
- When the game's worker throws instead, the game logs `Could not spawn prefab` and still calls back, with the grids it
  has.
- **That stack is not guarded** (read, `IMyPrefabManager.SpawnPrefab` with an owner id *(1.211.019)*, never seen to go
  wrong). Each spawn has a `Stack<Action>` of its own. The game thread pushes the step that fills the result list only
  after it has started the worker, and the worker pushes a step for each grid it creates. If both pushed at the same
  moment, a step could be lost. The worker has to clone all builders first, so this is unlikely. The engine can't change
  it. It is noted in case the callback or the list of a spawn is ever wrong.
- **A spawn whose worker never ends** is the one case left. The job fails the piece after `PieceTimeoutTicks`, and the
  handle logs that it gave up. Its placeholder stays taken, as the worker may still read it. The timeout also counts the
  ticks that a piece waits for a free placeholder.
- **A runner unloaded in a running session** left no grid in the world and every placeholder free. This was tried while
  the piece was built on the worker, while the game was spawning it, and in the tick its grids had come but the job had
  not seen them.
- **A session that ends** (`MySession.Unload`, read) is another matter. The game first waits for every background task
  and runs its callbacks, so a spawn it has begun arrives. The mods are unloaded after that. In between, only a
  dedicated server that is set to save at a restart saves. That save has what a job had brought into the world by then,
  as does any autosave made while a job runs. The record of a cluster is opened in the callback that brings its anchor,
  so the saved table fits, see [tracking](tracking.md).
- A job's failed pieces go to the game's log when the job ends, one line each.
- **Two jobs at once.** A grid that is being created is not in the world yet, so no query for obstacles sees it.
  LiteNPCSpawner keeps `pendingSpawnPositions` (oriented boxes) for that. Here a cluster's pieces are planned against
  each other, and the director reserves the site of each job, see [director](director.md).

### Placeholder prefabs

The game spawns a prefab by its name. So the engine fills a prefab of its own and spawns that, as MES does. Measured or
tested unless it says otherwise:

- A prefab without grids in a mod's file is a definition the game accepts. Its `CubeGrids` is null and it never becomes
  `Initialized`. All 30 are in one file.
- The game's definition loader follows a directory junction inside a mod's `Data` folder, as the script loader does. The
  testing mod gets the core's file that way.
- `InitLazy` needs nothing in the builder but `CubeGrids`. It keeps the given array, the same object. It also sets
  `CreatePhysics` and clears the mirror planes.
- `InitLazy` on the game thread took 0.04 ms for the truck or the hangar (512 and 537 blocks) and 0.17 ms for the rail
  bridge (18 grids, 2062 blocks). It also worked on a worker. There is no need to.
- `Unload()` on the placeholder takes no measurable time and leaves it not `Initialized`. Filled with another prefab
  after that, it spawned only the new one.
- Spawned from a placeholder and by its own name, a prefab gives the same grids: block count, static flag, entity name,
  custom name, display name, owner and builder of the blocks, and position (0.0000 m and 0.00000 on the axes against the
  expected matrix). This was compared for the fence, the truck and the harvester, whose 6 grids were one mechanical
  group afterwards. Nothing of the placeholder shows on a grid.
- Two placeholders filled from the hangar, with one and with three blocks removed, and spawned in the same tick gave 536
  and 534 blocks. The hangar's own definition kept its 537.
- **A grid with no blocks is left out of the array.** Left in, the game hands back one grid less. What becomes of the
  entity that the game creates for it was not found out. Left out, the other grids stand exactly at `ToPiece * world`,
  with the reference computed over the grids that are there.
- 35 fences started in one tick with 5 placeholders free all stood, the last one 8 ticks after `Spawn`. Never more than
  5 placeholders were taken.

### The two routes not taken

- **`CreateFromObjectBuilderParallel`**
  - It holds the game thread for the whole init. The game waits for all outstanding init work inside the same tick
    (`MyEntities.DrainOutstandingEntityInitWork`). So "parallel" only means that several grids are built side by side.
  - It never calls back when the grid's `Init` throws (the game logs `ERROR Entity init`). An entity whose id is in use
    is dropped.
  - Its parameter `addToScene` is false by default (read). The grid is then fully initialised and found by its id, but
    it is in no world. `AddEntity(entity, true)` puts it into the scene and starts physics and replication. This would
    be the way to make all grids of a piece first and to add them in one tick.
- **`MyEntities.CreateAsync`**
  - It passes the whitelist and its handlers arrive on a dedicated server. But the game hands the results out only
    `if (MyMultiplayer.Static != null)` (`MyEntities.UpdateAfterSimulation`), and an offline world never starts a lobby
    (`MySession.StartServerRequest` runs only when online). So by the code the handler never comes there. This was not
    tried in a game client.
  - It constructs the entity on the game's creation thread, so `OnEntityCreate` is raised off the game thread here as
    well.
- A mod can't run the synchronous create on a worker of its own, because `VRage.MyEntityIdentifier` is not whitelisted.

### What spawning costs

Measured on the dev server, three runs with the three routes in every order, three creations for each prefab and route.
A tick is 16.67 ms. The server sleeps up to that length, so only an overrun shows, and an overlong tick is followed by a
short one. The table has the longest tick of each creation, without the first use of a prefab:

| Route | Truck (512 blocks, 1 grid) | Hangar (537 blocks, 1 grid) | Rail bridge (2062 blocks, 18 grids) | Ready after |
|---|---|---|---|---|
| `CreateFromObjectBuilderParallel` | 27 to 32 ms | 23 to 28 ms | 45 to 56 ms | 1 tick |
| `SpawnPrefab` | 17 to 21 ms | 18 to 23 ms | 22 to 29 ms | 2 ticks, 7 for the bridge |
| `MyEntities.CreateAsync` | 17 to 20 ms | no overrun | 17 to 34 ms | 3 ticks, 7 to 16 for the bridge |

- With `CreateFromObjectBuilderParallel` the tick that starts it is 7 to 15 ms too long for a grid of 500 blocks and 30
  to 40 ms for the bridge, every time.
- **The first creation of a prefab's block types costs far more,** once: 200 to 540 ms. With
  `CreateFromObjectBuilderParallel` that lands in one game tick (541 ms for the truck, 313 for the hangar). With the
  other two it stays on their worker, and no tick is long.
- `SpawnPrefab` and `CreateAsync` leave only the adding to the game thread. For 18 grids that is 5 to 11 ms (`AddEntity`
  calls timed directly), for one grid 1 to 2 ms. `SpawnPrefab` adds all grids in the tick of its callback. With
  `CreateAsync` the handlers arrive over several ticks, and the mod adds when the last one is in.
- Cloning the builders takes 0.7 to 1.6 ms for 500 blocks and 2.4 to 9.4 ms for the bridge. The id remap takes at most
  0.2 ms. `SpawnPrefab` does both on its worker.
- The first use in a session is slower: the callback came 3 ticks after the call for the fence, 20 for the hangar, 31
  for the truck, 35 for the harvester and 38 for the bridge. The second time it came after 0 to 2 ticks.
- **From `SpawnRunner.Spawn` to the job's end,** for a cluster of one piece: fence 2 to 6 ticks, truck 6 to 10,
  harvester 8 to 15, rail bridge 10 to 21, hangar 5 to 10. Two trucks at once took 3 to 5 each, when the prefab had been
  used. That is one tick to start, the build on the worker, one tick to take a placeholder, the game's spawn, and the
  step that sees the grids.
- **A whole cluster** (a Farm of 17 pieces, a Works with two harvesters, a Paddock of 10): the longest tick while it was
  planned and spawned was 18 to 30 ms, against 16.7 ms with nothing going on. The first grid came 4 to 8 ticks after
  `PlanAndSpawn`, and the job ended after 9 to 18. So the defaults of `Spawn.BlocksPerTick` (1000) and
  `Spawn.SamplesPerTick` (500) stayed as they were.
- **Many small pieces in one job** come far from the timeout of 600 ticks for a piece, see [planning](planning.md).

## Loading prefabs

### How the game loads a prefab

- `MyPrefabDefinition.CubeGrids` loads lazily. The first access parses the prefab's file on the calling thread
  (`MyDefinitionManager.Static.ReloadPrefabsFromFile`), without a lock.
- The getter is "if not initialised, reload; return the field". So an `Unload()` on another thread in between returns
  null. Take the array into a local variable before cloning.
- `ReloadPrefabsFromFile` works by **file**: it runs `InitLazy` on every prefab that the file holds, loaded or not.
  `Unload()` drops the array of one definition. It clears `m_cubeGrids` and the bounds and sets `Initialized` to false.
  After that, `CubeGrids` reads the file again.
- So everything goes through one loader with a lock, which counts the uses of each file (`PrefabLoader`). It unloads
  only what it made the game load. It does not load a file while another prefab of that file is in use, as this one
  would get new builders.
- A file that fails to load throws a `NullReferenceException`. A prefab without grids returns null from `CubeGrids`.
- **The game keeps a binary copy of each file** next to it (`<file>.sbcB5`) and reads that from then on. It does not
  compare dates. So an edited `.sbc` is ignored while its copy exists. The mod folders are links into the repository, so
  the copies appear there. `tools/Run-Tests.ps1` and `tools/Check-Content.ps1` delete them before a run.
- **An update from the Workshop doesn't remove these copies** (from the maintainer, not tested here). Whoever had the
  mod before keeps the old prefab, unless the mod includes the copies, as Steam then replaces them. The game's own
  publishing leaves them in the upload (read: `MyWorkshop` filters by extension, and `.sbcB5` isn't in its list). What
  an author does about it is in [the wiki](../../wiki/Start-a-content-mod.md#include-the-sbcb5-files).
- **The copies can be written outside the game,** and `tools/Publish-Mod.ps1` does so for each package. The game numbers
  its types by a hash of their names, so the bytes don't depend on the run or the program. Those of all 223 prefab files
  of the example mods and the converted mod were the same as the game had written.
- Reading a prefab on a background thread is fine: the game's own `SpawnPrefab` does it, and the engine does it in every
  spawn.

### What loading costs

- **From XML:** reading the 17 prefabs of the example mods as they were then (2.4 MB, 4869 blocks) took 1.5 s on the
  game thread. Their whole content load took 1.6 to 2.4 s with reading, measuring and validating. The measuring itself
  is not noticeable in it.
- **With the converted content,** 206 prefabs with 50 MB of XML, the whole content load took 17.5 s after the binary
  copies had been deleted. No prefab was still loaded after it.
- **From the binary copy** one of those took 0.26 ms at the median, 1.7 ms at the 95th percentile and 13.5 ms at most.
  `PrefabLoader.Acquire` on a worker took 0.5 to 0.7 ms for the example's truck, 0.5 to 1.2 ms for the hangar and 1.6 to
  1.8 ms for the rail bridge (959 KB of XML).
- **`Unload()` gives the memory back.** With all 206 loaded the managed heap grew from 181.2 to 207.5 MB. After
  `Unload()` it was back at 181.2 MB, four times in a row. Reading and dropping each of them ten more times left it
  there. So the prefabs take 26 MB, about half of their XML. The process itself moved between 728 and 775 MB. This was
  asked from the test host, as a mod has no `System.GC`.

### When another spawner uses the same prefab

Read in the code of MES and LiteNPCSpawner, not run. It matters only where the engine and another spawner use the same
prefab.

- **MES** reads `CubeGrids` when it spawns (`PrefabContainer.InitializePrefabForSpawn`, on the game thread), clones them
  into one of its 30 placeholders and never unloads the original. So every prefab it has spawned stays in memory for the
  session. It changes nothing that the engine reads.
  - When the engine frees a prefab, MES has to read it again at its next spawn.
  - MES asks `CubeGrids` three times in a row. An unload by the engine's worker between two of them would give it null.
- **LiteNPCSpawner** edits the `CubeGrids` of the definition in place, calls `SpawnPrefab` by the prefab's own name, and
  calls `MyPrefabDefinition.Unload()` in the callback so that the next use reads the file again. That races when the
  same prefab is spawned twice at once.
  - If the engine reads the prefab between the edit and the callback, it clones the edited builders. With another block
    count `PieceBuilder` refuses the piece ("is not as it was measured at load"). With the same count it spawns
    LiteNPCSpawner's changes to the blocks. The grid's own flags are reset.
  - A clone made on the worker while LiteNPCSpawner edits on the game thread can throw. The piece then fails.
  - Its `Unload()` while the engine holds the prefab takes the array from the definition, not from the engine, which
    keeps its own reference. But a second piece of the engine that asks for the prefab while the first still holds it
    finds it not loaded and fails (`PrefabUnreadable`). Once nobody holds it, the file is read again.
- **The other way round,** the engine edits only its own copies. But on its worker it unloads the prefabs of a file that
  it made the game load, when its last use of the file ends. If someone took up such a prefab meanwhile and is spawning
  it, the game reads the file again. LiteNPCSpawner's edits would be gone from that spawn, or the reader gets null in
  the race above. The window is the 1 to 4 ms of a clone. Reading a prefab whose file holds others reloads those too, so
  a prefab that someone else had loaded and edited gets new builders.

## Changing the builders

### What a prefab brings along

- **`PieceBuilder.Reset` leaves these as the file has them:** `Handbrake`, `DampenersEnabled`, `IsPowered` (the grid's
  power switch), `Editable` (false stops players from building on it), `playedTime`, `DisplayName`, `OxygenRooms`,
  `Skeleton`, `TargetingTargets`, and every block's own state.
- **Live devices stay as they are:** scripts in programmable blocks, running timers, enabled sensors, armed or counting
  warheads, guns, thrust overrides. See [Left on purpose](#left-on-purpose).
- **Inventories** are emptied where the rules say so (`PieceBuilder.EmptyInventories`). What is known about them is in
  [loot](loot.md).
- **Landing gears are unlocked.** A gear left `IsLocked` with no attached id would lock to whatever it finds. One with a
  stale id never relocks and asks every 100 frames.
- **`Clone()` is a round trip through ProtoBuf.** Only fields with `[ProtoMember]` come through.
- Nothing is written into a builder to mark a grid as the engine's. By reading, a `ComponentContainer` with a
  `MyObjectBuilder_ModStorageComponent` on each grid builder would do it, with the component `TypeId`
  `"MyModStorageComponentBase"`. LiteNPCSpawner does this (`Utilities.SetModStorageValue`). The engine knows its grids
  by the cluster table alone.
- A pose of a structure is made by copying its definition with `MemberwiseClone`. The game's script compiler takes that.
  The in-game case `poses-stand` spawns the example's harvester with `<Pose Roll="90" />`. Its 6 grids stood within 0.01
  m of the plan in the tick the job ended.

### Removing blocks

- **By index, on a fresh clone, the highest first,** and only when the grid still has `GridMeasure.BlocksInFile` blocks.
  Other mods edit prefab builders in place (LiteNPCSpawner does), and MES changes the order of the blocks.
- **`ConveyorLines` is set to null** when a grid spawns with fewer blocks than its file has. The game trusts saved lines
  (`MyGridConveyorSystem.BeforeBlockDeserialization`) and makes them anew when there are none. Of the old mod's 208
  planetary prefabs 94 carry lines.
- `BlockGroups` tolerate a missing block. A holder whose top is gone ends with no top, as long as entity ids are
  remapped. A top whose holder is gone stays as a dynamic grid.
- **Not checked:** what toolbars, timers and sensors do with a reference to a removed block, and what `Skeleton` and
  `OxygenRooms` do at the cells of removed blocks.
- Neither MES nor LiteNPCSpawner takes out DLC blocks. The game does so only when pasting.
- **A grid made from a builder is never checked for parts that don't hang together** (`MyCubeGrid.Init`). The game
  checks only after a block is removed, after a split block and after a paste. A builder with separate islands spawns as
  one rigid body and falls apart the first time that any block is removed.
- At least 32 grids of the 208 prefabs fall into two or three islands once `DeleteThisBlock` and the Remote Controls are
  gone. This was counted by neighbouring cells, so it is a lower bound. 11 grids are in separate parts in the file
  already.
- **So the engine asks for the check itself,** in the spawn's callback, for each grid that spawned with fewer blocks
  than its prefab has (`MyCubeGrid.DetectDisconnectsAfterFrame`). The maintainer decided that the parts come loose right
  at the spawn. The measures taken at load (grids, parents, static flags, lowest points) describe the grids before that.
- **The old mod removed the blocks from the live grid,** when a player came within 2800 m and no sooner than 7.5 to 10 s
  after the spawn. The game then split the grid. It matched the name of the live block, which is a [generated
  one](#reading-grids-and-groups) when none is saved. `Name` in a rule matches only the custom name in the file.

### Static grids

- Each grid keeps the `IsStatic` of its prefab, or is set by `ForceStatic`. `IsUnsupportedStation` is set to false.
- Of the old mod's 208 planetary prefabs none has more than one static grid, and none of those is a small grid.
  Vehicles, aircraft, dumpsters and excavators have none.
- **`ForceStatic` and the base grid.** The base is the grid that is not the top part of any mechanical connection.
  Rotors, hinges, pistons and wheel suspensions all derive from `MyObjectBuilder_MechanicalConnectionBlock`, whose
  `TopBlockId` (`long?`) is the entity id of the attached top block. The grid that holds that top block is a child. More
  than one grid that is nobody's child is an error at load. So is a small base grid, as a small grid can't be static.
- MES forces `CubeGrids[0].IsStatic = true` for planetary installations unless `DoNotForceStaticGrid` is set. It assumes
  that the base is listed first. `ForceStaticGrid` of LiteNPCSpawner sets every grid static, rotor tops included. The
  old Scrapyard spawned only its core as an installation. Every building came through spawners, with the prefab's own
  flags.
- **When the game asks whether a grid should stay static.** `MyCubeGrid.ShouldBeStatic` runs only after a split, a copy
  or a request to convert, not at the spawn. `MyCubeGrid.CreateSplit` (behind `IMyCubeGrid.Split` and `SplitByPlane`)
  asks it for every static grid. The path for disconnected parts asks it only when the world's `StationVoxelSupport` is
  off.
- **Its test** is any voxel content at all in the boxes of the blocks, grown by 0.12 m
  (`GetVoxelContentInBoundingBox_Fast(...).Item2 > 0`). By the formula for the density this reaches some way above the
  surface. It asks the voxel storage, not the height map. Before that it returns false when the grid's box is in no
  voxel at all, and true for `IsUnsupportedStation`.
- `IsUnsupportedStation = true` skips that test and keeps every part static. So it is left false.
- Pieces of more than 1024 blocks that still overlap terrain keep their state without a check of each block.
- **Measured:** a static piece that is buried by 0.02 m or more stays static after a split. So the engine needs no rule
  for it. The numbers are in [planning](planning.md).

## Splits

What the game's events say about a split, and how the tracker follows it, is in [tracking](tracking.md). Here is what
happens to the grids, after the check for disconnected parts:

- The largest part stays the grid. Each other part becomes a new grid if it can have physics. Otherwise its blocks are
  deleted.
- A new grid gets `IsStatic`, `IsUnsupportedStation` and `IsNpcSpawnedGrid` from the old one and keeps the owners of the
  blocks. It does not get `DestructibleBlocks`, `Immune`, the display name or the component container, so no mod storage
  either.
- With `StationVoxelSupport` off, the original static grid and each new one are then tested as [above](#static-grids).
- The check runs whatever `DestructibleBlocks` says.
- On a dynamic grid a part with over 40 % of its blocks inside voxels is deleted.
- **When.** With the check asked for in the spawn's callback, the part comes in the after-simulation of the same frame.
  A look in the next update finds it.
- No example prefab falls apart when its helper blocks are removed. The hangar loses nothing: it is one static grid of
  535 blocks, also 120 ticks later. The testing mod has two prefabs that do fall apart, for the cases `split-parts` and
  `split-three-parts`.
- **A part split off a held piece is not held.** How far such parts move is in [planning](planning.md), why it was left
  under [Left on purpose](#left-on-purpose).
- **Closing a piece closes only the grids that the game created for it,** not the parts that came loose of them. Why
  this is enough is in [tracking](tracking.md).

## Ground under a dynamic piece

### When the planet has a collision

- The planet makes the collision of its terrain around dynamic entities only, and looks for them every 10 frames
  (`MyPlanet.UpdateAfterSimulation10` → `UpdateFloraAndPhysics` → `UpdatePlanetPhysics`), in sectors of 1024 m. Static
  grids don't make it build one.
- The game reacts badly to dynamic grids inside terrain. So a dynamic piece is laid with its bottom on the highest
  ground under it, with no clearance. And a place where a small grid of a static piece would reach into the ground is
  refused (`PieceStand`).
- A dynamic grid that is added at ground level, where no dynamic grid has been, has no ground under it at first.
  Measured, rays met ground after 2 to 13 ticks: first the sector must come, then the mesh of the cells under the piece.
  The three ticks over ten are not explained.
- Sectors are made around groups of dynamic entities, each box grown by 32 m, and around what the local player controls.
  The second is why the sinking does not show in single player when the player is near.
- A physics sector is kept while any physics entity that is not static is in it, or a powered static grid
  (`MyPlanet.UpdateAfterSimulation100`). So each spawned vehicle or dumpster keeps a sector of about 1 km alive on the
  server. By the code a sleeping grid holds its sector too: both tests ask whether the body is fixed, not whether it is
  active.

**What happens without a hold.** One piece at a time, each on ground two kilometres from the last, set by `PieceStand`
so that its bottom is on the highest ground under it, each at another point of the planet's ten ticks, watched for 180
ticks. Two runs at the same places:

| Piece | Attempts | Over 0.05 m down after 10 ticks | Moved over 1 m | Worst |
|---|---|---|---|---|
| dumpster, as the game adds it | 50 | 17 | 6 (1.1 to 7.0 m, 4 of them turned over) | 7.0 m, 158° |
| dumpster, held | 50 | 0 | 0 | 0.38 m, 2.2° |
| wheelbarrow, as added | 16 | 9 | 0 | 0.08 m, 11.0° |
| wheelbarrow, held | 24 | 0 | 0 | 0.08 m, 11.1° |
| harvester, as added | 12 | 12 | 4 | 1.05 m, 9.3° |
| harvester, held | 20 | 12 | 1 | 1.40 m, 10.0° |

A piece that was not held fell up to 0.16 m into the terrain and was pushed out when the collision came. A dumpster is
thrown by that, a wheelbarrow is not. No piece lost a block. The wheelbarrow lies at 11° held or not, as it comes to
rest on its legs. The harvester goes 0.7 to 1.4 m down and leans 6 to 10° held or not, as it settles into its wheels.

### How the planet makes it

Read:

- `UpdatePlanetPhysics` asks `MyGamePruningStructure.GetAproximateDynamicClustersForSize` for groups of dynamic
  entities, grows each by 32 m and makes a `MyVoxelPhysics` for every sector of 1024 m that it touches
  (`CreateVoxelMap`, `IsStaticForCluster = false`, `MyEntities.Add`).
- `UpdateAfterSimulation100` removes a sector with no physics entity that is not static, and no powered static grid, in
  its box grown by half its size.
- The body (`MyVoxelPhysicsBody`) is one `HkUniformGridShape` with cells of 8 m at LOD 0 only (`UseLod1VoxelPhysics` is
  false). So no coarse shape is replaced by a finer one later.
- A missing cell is made when Havok asks for it (`RequestShapeBlocking`, on workers, while the simulation waits). Or it
  is made ahead by `MyPrecalcJobPhysicsPrefetch` for the predicted boxes of nearby grids. Both mesh the storage in the
  same way (`CreateMesh`, `CreateShape` with `MyPerGameSettings.PhysicsConvexRadius`, 0.05 m).
- A cell is made again only when the storage changes under it (`InvalidateRange`). An unchanged place gives the same
  shape every time. Measured: the shape did not change while the storage did not.

**`MyPlanet.PrefetchShapeOnRay(ref LineD, bool prefetchOnlyNew = false)`** asks for the collision ahead of time:

- It returns false and does nothing while the planet has made no sector in this session (`m_physicsShapes == null`). So
  it can't make the first one. It also refuses a ray longer than `PrefetchShapeRayLengthLimit` (15000 m).
- Otherwise it makes every missing sector along the ray and starts the prefetch for each cell that the ray meets. A
  sector is an entity, so call it on the game thread. The shape is the one that the planet makes for a grid.
- It compiles in a mod and runs. 18 lines through a footprint gave true, and rays met ground in the same tick.
- A sector without a dynamic entity in it is removed by the next check, within 100 frames.
- The engine does not use it, as the hold does the work.

### The hold

`PieceHandle.Hold` is called by the factory each tick.

- **Which piece:** one with no static grid that is not a plain pinned one. It is held from the tick its grids come.
  Every tick each grid is set back to the matrix it came with, and its velocities are set to zero.
- **Until** rays from 10 m over to 10 m under the bottom of its box, at the pivot and at the four corners, all meet a
  voxel entity (`MyAPIGateway.Physics.CastRay`). Held pieces were let go after 2 to 13 ticks.
- **After 60 ticks** a piece is let go all the same, with a warning in the log. The in-game case `hold-lets-go` tests
  this with a dumpster 300 m over the ground: it is kept in place for 60 ticks and then falls.
- **A plain pinned piece is not held for ground.** It lies on its parent's grid, which has collision. A piece pinned
  with `OnGround="true"` is held for its ground as a scattered one is.
- **A plain pinned piece beside its parent,** at the height of the terrain, is not held either. Some sink in or tip
  over, measured in [planning](planning.md). `OnGround="true"` is meant for this use, see the wiki under [Pinned to the
  ground](../../wiki/Pools-and-slots.md#pinned-to-the-ground-beside-its-parent).
- **By reading, one place is open to a needless wait.** The rays run along the piece's up. A level piece exactly at one
  of the six places where a world axis through the planet's centre meets the ground could get no hit (see [Rays, terrain
  and tyres](#rays-terrain-and-tyres)). It would be held for the full 60 ticks and let go with the warning. Not seen,
  and too rare to matter: 0.0002 rad are 12 m on a planet of 60 km radius.
- The case `loose-pieces-rest` tests it with ten dumpsters, each on ground of its own. With the hold taken out it failed
  in the one run tried: a dumpster sank 0.11 m, another lay 1.9 m away on its side.

### Holding a parent for what is pinned on it

- Every piece without a static grid, a plain pinned one too, keeps the matrices that its grids came with. `Hold()` puts
  them back while its ground is still looked for, **or** while its job says `KeepHeld`.
- `SpawnJob.Step` sets `KeepHeld` on every piece that is `Started` or `Added`. It is true while a piece pinned on it,
  directly or through other pinned pieces, is still `Waiting` or `Started`. A scattered or ground-pinned child holds
  nothing. `Cancel` sets it false on every piece that it does not discard.
- **It is set from the step that starts the piece,** not from the step that sees it in the world. The factory's update
  comes first in a tick. A piece that found its ground in the tick it came would otherwise be let go for a tick before
  the job could keep it.
- A piece that is told to stay after it was let go goes back to where it came, not to where it has moved since. The
  factory takes it up again (`PieceFactory.Reopen`).
- **Measured** (case `held-parent`, three runs with the same result): the example's truck with a wheelbarrow that came
  93 ticks after it. Until then the truck was 0.004 m off its place at most before each put back. 300 ticks after the
  job ended the truck was 0.067 m off, and the wheelbarrow 0.372 m from its place on the truck and turned 10.79°, as it
  settles onto its legs. No block was lost.
- **Holding makes nothing worse.** The example's truck (509 blocks) was held for 120 ticks and measured 240 ticks after
  it came. It stood 0.012 to 0.040 m from its place at 5 of 6 sites and had turned 0.03 to 0.99°. The sixth site had a
  tree. Let go at once, it was 0.035 to 0.043 m off and had turned 0.07° at most. While it was held it sank 0.004 to
  0.025 m in a tick before it was put back.
- With a wheelbarrow that came 92 ticks after its truck (four runs of three sites) the truck moved 0.028 to 0.036 m in
  the tick it was let go, at 0.14 m/s at most, and 0.034 to 0.056 m in all. No block was lost.
- **Holding the parent does not decide how the child lands.** In those twelve tries the wheelbarrow had turned 10.79°
  and lay 0.364 m from its place in ten. In two, both at the same site, it was 43.3° and 0.15 m. Without the delay and
  the hold it was 10.79° in 8 of 12, then 26.9°, twice 43.3°, and once it had fallen over (177°, 4.15 m off) at the site
  of the 43.3°. In the case `held-parent`, at a second site and without the delay, it lay at 43.3° and 25.4°, and once
  fell off the truck (88.7°, 5.5 m off). See [How spawned pieces stand](#how-spawned-pieces-stand).

### What was tried instead

A truck (KCLang Truck #03) set at one site of the test world, on a slope of 14.3°, always broke when it was the first
one there. The cause was a tree in its box, see [What a tree does to a dynamic
piece](#what-a-tree-does-to-a-dynamic-piece). It was found after a long search on an earlier state of the engine, which
cleared no trees. What the search showed still holds:

- **None of these kept the truck whole at that site:** the collision made before it came (`PrefetchShapeOnRay`, 4 of 4
  sessions, 21 to 68 blocks lost), a dumpster set down there first (4 of 4, 13 to 90), holding it 30 ticks longer (4 of
  4, 23), spawning it 0.05 or 0.1 m higher (6 of 6, 2 to 64), lowering it by 2 mm a tick (4 of 4, 3 to 40). As the
  engine did it, it lost 19 to 65 blocks in 8 of 8 sessions. In all of these ways the truck still stands in the tree. A
  held truck was struck in the very tick the collision came (1.88 m/s and 1.51 rad/s while held).
- **Every later truck there lost nothing** in nearly all sessions (18 of 18 and 23 of 24), most likely as the first had
  felled the tree. So "first in a session" meant "first on the undamaged ground".
- **Setting a dynamic piece down from a little height helps nothing.** At two sites without a tree (one on a slope of
  12.0°) the truck and a dumpster were lifted by 0, 0.05 and 0.1 m, held until the ground was there and let go, 90
  spawns in all. None lost a block. The lift only makes the landing faster (the truck 0.33 m/s let go at 0 m, 0.49 at
  0.05 m, 0.69 at 0.1 m). The truck rested 0.007 to 0.029 m off its place, the dumpster 0.032 to 0.043 m, at every lift.
- The planet's collision under the box lay 0.001 to 0.104 m under its bottom in every tick (189 rays on a grid of 0.5
  m). So `PieceStand` puts nothing of the ground into the box.
- The reference mods have nothing for this. MES and LiteNPCSpawner make planetary installations static. The old
  Scrapyard spawned its dynamic pieces 1 to 3 m over the ground and let them drop. A fall of 2 m takes about 38 ticks,
  more than the planet needs. This was not tried, as the piece would not lie where it was planned.

### How grids dig into the ground

- **A grid that breaks on the ground digs a crater** (read). `MyGridPhysics.BreakAtPoint`, for a break-off point of
  Havok whose separating velocity times the smaller mass is over 21000, calls `PerformDeformation`. On a grid of more
  than 10 blocks this queues `GRID_DESTRUCTION` explosions (`EnqueueExplosion`). `UpdateExplosions` calls
  `MyCubeGrid.PerformCutouts`, which cuts spheres out of the voxels (`MyVoxelGenerator.CutOutSphereFast`) when the
  world's `EnableVoxelDestruction` is on. That is the default.
- **With `EnableVoxelDestruction` off no grid breaks on the ground at all.** `MyGridPhysics.BreakLogicHandler` then
  returns `DoNotBreakOff` against any voxel entity. The setting is the player's.
- **The crater is in the planet's storage and so in the next save.** Under the truck at the 14.3° site the surface went
  down to as deep as 0.92 m. At other places, under trucks thrown by a tree, it went as deep as 2.2 m.
- To measure it, sum the stored content of a box (`IMyStorage.ReadRange` at LOD 0 into a `MyStorageData`), or ask for
  the stored surface with `MyVoxelBase.GetIntersectionWithLine`. Both work with no collision there.

## How spawned pieces stand

Measured on an earlier state, with a Farm of 17 pieces, a Works with two harvesters and a Paddock of 10, left alone for
900 ticks. The case `example-clusters-stand` still does this and writes a line for every piece to
`ClusterStands.Actual.txt` in the storage of the testing mod. The numbers of dynamic pieces differ a little from run to
run, so the case holds them against limits and not against a recorded text.

- Every grid stood at `ToPiece * world` within 0.01 m in the tick the job ended, with the block count and the static
  flag of its measure. The 18 grids of a rail bridge came in one tick and stay one group.
- **Static pieces** (hangar, outpost, fences, trough, crush) had not moved: 0.00 m, 0.0°, still static.
- **Dynamic pieces on the terrain:** dumpsters within 0.04 m and 0.1°, the scattered wheelbarrow 0.07 m and 10.9°. The
  harvesters went 0.75 to 0.81 m down and leaned 8 to 9°, still six grids in one mechanical group with 1030 blocks.
  Wheels and rotor parts stay on. A piece of several grids moves in itself as it settles. So the case does not check its
  box against the ground.
- **Pinned in the hangar,** 0.5 m over the floor (`y=3`): the truck drops the 0.50 m and rests level, the wheelbarrow
  drops 0.61 m and lies at 10.8°.
- **The wheelbarrow on the truck** ended 0.12 m from its place on the Farm's truck and 0.36 m on the Paddock's, the same
  in every run. On the Paddock's it lies at 10.8°. On the Farm's it lies at 43°, as it has fallen over on the roof of
  the truck. Holding the truck until the wheelbarrow is in does not change that.
- **A dynamic piece on ground it is not made for is broken by it.** On a spot that the planner would have refused the
  harvester had lost 30 blocks within 60 ticks, one of its six grids was gone and another had split off. On a spot that
  the planner takes it stays whole. But its grids move 1.5 to 2.2 m in the first two seconds, while it settles on its
  wheels.
- **A piece inside its parent's blocks is broken by them.** A dumpster was pinned to the ground 14 m to the right of the
  hangar's pivot. The hangar's box reaches 20 m to each side, and over that spot it has blocks 2.5 m above its base. It
  stands 0.5 to 0.9 m deep in the ground, so the dumpster of 2 m had 2.0 m of room in one cluster and 1.5 m in another.
  There, in three runs of eight, held or not, it ended with 29 to 43 of its 87 blocks, with five or six parts split off,
  up to 3.9 m away. The ground there was up to 1.8 m lower afterwards. In the others it stood. The planner lets a piece
  pinned to the ground overlap the footprint of its parent, as its author asks. It does not know the parent's blocks.
  The slot is now 22 m to the left, clear of the hangar's box. Since then no piece of these clusters has lost a block.

## Trees and boulders

What is cleared and when is in the [design](../Design.md#61-creating-grids). The numbers here were measured with the
example content unless it says otherwise, on the EarthLike planet of the test world. Some of them come from throw-away
cases, and a plugin that makes the environment sectors under a site exist.

### Where the server has trees

- Trees, bushes and boulders are in **environment sectors** (`MyEnvironmentSector`). These are other sectors than the
  1024 m ones of the terrain's collision.
- **On a dedicated server they exist only near dynamic entities** (read: `MyPlanetEnvironmentComponent`,
  `My2DClipmap.Init`). The server makes those that touch the box around dynamic entities, grown by half of the
  `SectorSize` of the environment. The default is 64 m. But the game's own planets have no such definition. The game
  makes one from their old form (`MyProceduralEnvironmentDefinition.FromLegacyPlanet`) and sets 200 m. So the boxes grow
  by 100 m.
- The sectors are larger still. The game halves the face of the planet (radius × √2) as long as the parts stay 200 m or
  more. That gives about 330 m on a planet of 60 km radius. The sizes are calculated, not measured.
- The view of vegetation that a client loads around its camera does not exist on a dedicated server (`UpdateClipmaps`
  returns at once). So the view or the sync distance of a player plays no part.
- **A dynamic piece brings its own sector,** 1 to 13 updates after it arrives. An all-static site has none until
  something dynamic comes near. Before that there is nothing to clear or to look at, so the planner can't avoid trees.
- **A grid does not keep trees out** (read). In worlds saved with 1.133 or later a sector that is made next to an
  existing grid places every tree, also inside the grid. Only an impact breaks a tree. So a static piece that has a tree
  in it keeps it, and the tree just stands there. Boulders are not made over an entity with static physics, but they are
  over a dynamic one.

**How often a tree is in the way.** Of 3000 random places, tried with three example themes in turn, 372 took a cluster,
with 2125 pieces, 960 of them dynamic:

| | Clusters |
|---|---|
| A tree in the cluster's circle | 144, at most 19 trees |
| A tree in a piece's box, seen from above | 13, with one piece each: 11 static, 2 dynamic |
| A tree beside a box, within 5 m of it | 26, 3 of them among the 13 |
| A boulder in a box, or within 5 m of one | 0 and 1 |

So about 1 dynamic piece in 500 is set on a tree. On ten wooded sites, the densest of 2000 places, 14 clusters could be
planned within about 200 m. Three had one tree in a box, each in a static piece, five had one within 5 m, and none had a
boulder.

### What a tree does to a dynamic piece

**The tree throws the piece, and the ground breaks it.** Pieces were set with their origin on a tree and watched for 600
updates. The boxes were cleared with 5 m around them. The numbers are tries, and some places were used in more than one
run:

| Piece | On a tree: lost blocks | Moved at most | Cleared, on fresh ground: lost blocks | Moved at most |
|---|---|---|---|---|
| KCLang Truck #03 | 13 of 14 | 7.8 m | 0 of 16 | 0.07 m |
| Combine Harvester 01 | 12 of 14 | 62 m | 0 of 16 | 2.6 m |
| Wheelbarrow | 1 of 14 | 615 m | 0 of 16 | 0.09 m |
| Dumpster #01 | 9 of 14 | 40 m | 0 of 16 | 1.9 m, on a slope of 25° |

- The first block went 13 updates or more after the piece arrived, and as few as 4 after its sector did.
- Of the 16 cleared, 10 were cleared in the update their sector came, after the piece, and 6 before the piece was set.
  Those 6 stood on the very places where 6 of the 14 met a tree.
- Pieces set on cleared ground *after* another had hit the tree there lost no block either (80 tries). But some moved
  more, up to 7.4 m. Where no tree had been hit, they moved no more than on fresh ground. So the crash probably changed
  the ground. That was not looked into.

**What helps against it** was tried with trucks at nine places, five of them with a tree in the box. The sessions and
their numbers are in [planning](planning.md). What it means for the code:

- **The slope is not the cause.** Trucks stand on 14.8° and break on 0.6°.
- **Protection from damage only hides it.** The truck keeps its blocks and is thrown all the same, up to 131 m.
- **A tree must not be cleared before its sector has the collision.** A sector often has its data (`DataView`) one
  update earlier. Cleared then, the tree is gone from the data, but it still throws the piece. Cleared once the sector
  had its collision, all five trucks stood in both sessions.

### How trees are cleared

`ClearedGround` in `Engine` says whether a tree is in a piece's way. `SiteClearing` in `Game` watches the clusters and
calls the game. `SpawnRunner` owns it and updates it after the jobs and before their callbacks. So it runs before the
physics step of the update.

- **The planet's sectors** come from `planet.Hierarchy.QueryAABB`. A sector is ready when it has `DataView` and
  `HasPhysics`.
- **A tree** is an item whose `GetEnvironmentalItemDefinitionId` is `Tree`, with a `ModelIndex` of 0 or more.
  `EnableItem(index, false)` on the sector takes it away with its collision. Both calls are made on the sector, with its
  own index `SectorOffsets[k] + i`. The logical sector has an `EnableItem` too, which takes `i`.
- **"Once for each sector" goes by `SectorId`.** The game never sets the `EntityId` of a sector. It is 0 for all, so by
  it only the first sector of a cluster would be cleared.
- **A tree that is cleared stays gone,** also when the sector was removed and made again, and after a save and reload
  (tested with `DisableItemsInBox` and with `EnableItem`). A ray through the trunk hit the sector before the clearing
  and nothing right after it.
- **An error** ends the watch of that cluster with one `Scrapyard: error:` line. The job, its callback and the other
  clusters go on. `Watch` must not throw: the job is running by then, and an exception out of `SpawnRunner.Spawn` would
  report it as failed.
- **Everything that names a type of the game is in the nested class `Site`,** fields too. The unit tests of the runner
  run without the game, and `Watch` looks for a box before it touches that class.
- **Sectors are watched for 600 updates after the job.** That is far more than the 13 that one took at most. It is room
  for a busy server, and waiting costs one question to the planet in each update.
- **Don't wait for the sector's flags for pending work** (`HasSerialWorkPending`, `HasParallelWorkPending`). By reading
  they can stay set on a host, and then nothing would ever be cleared there. The price: a tree that is cleared while the
  game rebuilds the sector's collision for another reason could get its collision back.
- A piece that fails or never starts has lost its trees all the same. Keeping count of each piece isn't worth it.
- When the planet is closed the watch ends without a line in the log.
- The log gets one line for each sector in which something was cleared, but only with debug on.

**Other ways to clear a tree:**

- **`DisableItemsInBox`** of the sector works from a mod, but it takes only boxes along the world's axes. That is far
  too much around a long building that stands turned. It also takes the bushes. By reading it ends in the same call for
  each item as `EnableItem`.
- **Changing the voxels** under a tree clears it too, but only where the ground is loaded, and it touches the terrain.
  By reading, clients aren't told of the cleared trees that way either.
- **Closed to mods** (tried with test builds): `ClearEnvironmentItemsBlocking`, with which the game's own spawner does
  this, `MyPlanetEnvironmentComponent`, `BreakAt` on the module for breakable trees, and `MyPlanetSurfacePlacement`.
  `DataView.Items.Count` and the name of an item's type through its definition are refused as well.

**By reading,** not tried:

- All 24 tree models of the game have a collision, and no bush model has. Clearing an item without one makes the game
  build the collision of the whole sector again. So bushes stay.
- Trees that a planet mod gives another type than `Tree` are not cleared.
- On a host or in single player a cleared tree may show from afar until the player comes near.

### The margin

Trees up to 2.5 m beside the box of a grid are cleared (`ClearedGround.Margin`). 40 trucks (KCLang Truck #03) were set
on slopes up to 12°, each with a tree 2.51 to 3.96 m beside its box, and watched for 900 updates. All kept their 509
blocks and moved 0.22 m at most. All 40 trees still stood. The sector had its collision 2 to 11 updates after the truck
came. No other dynamic piece and no other planet was tried.

### What a client sees

**A client that already has the sector is not told of the clearing.** Tried in a player session with one account over
loopback, on an earlier state, where a plugin did the clearing. World and server had a sync distance of 5000 m. At each
site a truck with its wheelbarrow was spawned over a tree:

| Player at the clearing | Client had the sector | Seen by a player |
|---|---|---|
| 3.52 km away | no | no tree, nothing blocks, truck whole |
| 6.07 km away | no | no tree, nothing blocks, truck whole |
| about 50 m away | yes | tree still there, nothing blocks, truck whole. After a rejoin the tree is gone |

- All three trucks kept their 509 blocks and moved 0.04 m in 1800 updates.
- So a site inside the sync distance was as good as one beyond it. That was one site each. The client has a dynamic grid
  within the sync distance, and by reading may load the ground under it. But it did not have the sector when the tree
  was cleared, 5 updates after the truck came.
- Near the player only the look was wrong, until the rejoin. Whether going away and coming back is enough was not tried.
- This is mostly a matter of `/sy … here`, as the director spawns 2.5 km from every player.

### Trees that stay

A tree under a building goes only when something dynamic brings its sector. The clusters with a tree in a box or within
the margin, 29 of those counted [above](#where-the-server-has-trees), were spawned, and the trees counted before and
after:

| Trees | Before | After |
|---|---|---|
| In the box of a building | 15 | 1 |
| In the box of a dynamic piece | 2 | 0 |
| In the box or margin of a building | 26 | 1 |
| In the box or margin of a dynamic piece | 6 | 0 |

The one left is in an Outpost that spawned alone. The other 28 clusters had dynamic pieces. Every sector that these
brought had its collision, and no tree was left. The good result goes with the example content: 384 of its 386 planned
clusters have a dynamic piece.

**With the converted content** far more clusters have no dynamic piece: 24 % by the weights of the themes. Up to 200
clusters for each of its 14 themes with buildings, 2800 in all, were planned, and the trees counted. Nothing was
spawned.

| Clusters without a dynamic piece | Share of all clusters |
|---|---|
| All | 24 % |
| With a tree in the box of a piece | 0.7 % |
| With a tree in the box or the margin of a piece | 1.5 % |

- They are of `Pipeline`, `Silo`, `WaterTower`, `WindTower` and `Watchtower`, and one of `PowerLine`. It was one tree in
  one piece each time, most often a fence.
- A building far from the dynamic pieces of its cluster can keep its tree too. 11 of the 498 pieces that stood 100 m or
  more from the nearest dynamic one had a tree in their box. Whether their ground gets loaded was not looked at.
- Why this was left is under [Left on purpose](#left-on-purpose).

### Boulders

None was met in the box of a piece. No way that was tried removes one for good:

- Disabling one in its sector leaves it standing.
- Closing its voxel map removes it. But it is back when the sector is made again, also when it was disabled too, and
  after a reload.
- A static grid that is there first keeps the boulder from being made (one try, a fence).
- By reading, a boulder whose voxels were changed is saved and its item disabled. So carving one out might last. That
  was not tried.

### What clearing costs

`SiteClearing.Update` on the dev server:

| | Mean for each update | Highest |
|---|---|---|
| One cluster (6 tried) | 0.004 to 0.007 ms | 0.06 ms |
| Three clusters at once (12 tries) | 0.006 to 0.013 ms | 0.14 ms |
| First search and first clearing after a server start | | 0.5 ms and 1.9 ms |

The last row came once in each of two runs, with other clusters first in the second. So it goes with the first use,
probably the compiling of the code, and not with a cluster.

### The case `trees-cleared`

It sets four trucks and three buildings over trees at one wooded place.

- It takes the trees and spots by a search, so another test world needs another place. It then says which piece found
  none. 10,000 km from the origin it found the same seven spots.
- A tree that a truck fells is switched off like a cleared one. So the case looks at the trees before a truck can have
  felled them.
- Of the four trucks two have their tree at a corner. Such a tree often does nothing: without clearing, both stood in it
  unhurt.
- The job of a single piece ends in the update in which the piece comes. So clearing loaded ground only after the job
  fails the step with the cluster of two buildings, but not the one with the truck on loaded ground.
- **It does not show that clearing must wait for the collision.** That needs a sector whose trees have their data a tick
  before their collision. With `HasPhysics` left out, both came in the same tick in 11 runs, four of them with a busy
  CPU, and the case passed. An earlier state of the case met it once, and the trunk of the cleared tree still blocked.
  It does happen: 12 of the 40 trucks set for the margin, ten at a time, had the data first. **So keep `HasPhysics` in
  `SiteClearing`. No test will miss it.**

## Damage and spawn protection

There is no spawn protection: every grid is created with block damage on (`PieceBuilder.Reset` sets `DestructibleBlocks
= true` and `Immune = false`, whatever the prefab's file says). The maintainer decided this, see [Left on
purpose](#left-on-purpose). If one is ever built, this is what is known:

- The builder has the field `MyObjectBuilder_CubeGrid.DestructibleBlocks`. On a live grid it is
  `((MyCubeGrid)grid).DestructibleBlocks`. The property is synced (`Sync<bool, BothWays>`), so clients follow. MES casts
  to `MyCubeGrid` the same way (`GridSystem.SetGridDestructible`). LiteNPCSpawner sets the builder field.
- `MyCubeGrid.BlocksDestructionEnabled` is `Settings.DestructibleBlocks && DestructibleBlocks && !Immune`.
- Neither reference mod has a version that ends after a time.

**Measured:** dumpsters (90 blocks) dropped from 300 m, hitting the ground at about 77 m/s. The first three rows were
the same in nine runs, the others in two to five:

| Created | Then | Blocks left of 90 |
|---|---|---|
| destructible | nothing | 16 |
| `DestructibleBlocks = false` in the builder | nothing | 90 |
| false in the builder | set to true while falling | 90 |
| destructible | set to false right after the add | 90 |
| destructible | false after the add, true while falling | 7 |
| destructible | false after the add, landed unharmed, true, lifted 3 m and thrown up at 77 m/s | 19 to 46 |
| destructible | false after the add, true while falling, moved up 300 m by `SetPosition` in the fall | 6 |
| destructible | false after the add, landed unharmed, true, velocities zeroed and moved up 300 m by `SetPosition` | 90 (fell at 76.7 m/s) |
| the same grid | moved up 300 m a second time | 90 |
| the same grid | thrown up at 77 m/s instead | 9 |
| destructible, never switched off | set down from 3 m, velocities zeroed and moved up 300 m by `SetPosition` | 5 |

- **A grid created with the flag off in its builder never takes collision damage again,** whatever the flag says later.
  `MyGridPhysics` installs its break handlers only in its constructor, and only when `BlocksDestructionEnabled` is true
  at that moment. `MarkBreakable` on activation has the same condition. The grid gets a new `MyGridPhysics` only from
  `RebuildGrid`, which is private and runs at init and on splits. By the code the immunity ends at the next world load,
  when the grid is built again from its saved flag. MES and LiteNPCSpawner both set the builder field
  (`GeneralManipulations`, `Manipulations`), so their "indestructible" grids are in this state.
- **Protection that can end:** create the grid destructible and set `((MyCubeGrid)grid).DestructibleBlocks = false` in
  the tick it is added. The handlers are in place, and the code for deformation and damage reads the flag each time
  (`PerformDeformation`, `ApplyDeformation`, `MySlimBlock.DoDamage`). So the grid is protected while the flag is off and
  breaks again once it is on. The flag has to be switched on again at load for tracked grids that still have it off.
- **Not explained:** a grid that landed hard while protected, was switched on and then moved up 300 m by `SetPosition`
  took no damage in its next fall, twice in a row. Thrown up by velocity it broke. A grid with the same history that was
  thrown first broke, and a never protected grid moved the same way broke. A reading of the code that fits, not shown:
  `MarkBreakable` on `Activate` is skipped while the flag is off. So a protected grid that the game moves to another
  physics cluster comes out unmarked, and stays so until its next activation with the flag on.
- Damage by weapons and grinders was not tested in either state.
- **Protection does not keep wheels and rotors on.** `CheckSafetyDetach` does not ask the flag, so a rotor, piston or
  wheel still comes off when its constraint is pulled too far. The break force of a landing gear is fixed.
- Grids split off a protected grid start with the flag on (`CreateGridForSplit` does not copy it).

## Rays, terrain and tyres

- **A ray along a world axis can miss the terrain's collision** (measured). Of 1728 casts of `IMyPhysics.CastRay` within
  0.0002 rad of the X axis, down onto the ground near the planet's pole on that axis, 278 returned no voxel. Of 1200
  casts at other places, at least 0.005 rad off the axis, none missed. Longer, shifted and reversed casts missed as well
  (112, 54 and 112 of 576 each). The counts include repeats. Place, direction and fixture changed together, so a second
  cause is not excluded.
  - At the pole a tilt of one degree, diagonal to both other axes and through the same point of the surface, gave 128
    returns in 128 casts. Some other directions still missed.
  - So the survey under a build tilts its rays by about one degree, in two opposite directions, and never casts straight
    down for terrain (`_tilt` in `Support.cs`). Don't straighten them. A tilted ray must be aimed through the same point
    of the surface. One that is shifted aside samples another point.
- **A body rests 50 mm over the terrain that a ray sees** (measured, the reason read). The game makes the voxel
  collision (`HkBvCompressedMeshShape` in `MyVoxelPhysicsBody`) with `MyPerGameSettings.PhysicsConvexRadius`, 0.05 m,
  around the mesh. A list of ray hits gives the mesh. The shapes of armour blocks are first made smaller by that radius
  (`MyCubeBlockCollector`), so nothing is added around them.
  - With settled builds on terrain, plates and wheels gave gaps of 50 to 55 mm. On a deck a resting plate gave −9 to −1
    mm and wheels 0 to 4 mm.
  - The overload of `CastRay` for a single hit, with `ignoreConvexShape`, moved the surface of the terrain by 49 to 50
    mm on the same hits. It can't replace the list, as it gives only the first obstruction.
  - The 50 mm lie along the surface's normal. On a slope of 60° a vertical ray reads 100 mm. So the survey measures
    along the normal (`TerrainOffset`).
- **How big the stock tyres really are** (measured with rays from outside at 21 positions across the axle and 72
  directions, at two rolls, and by an offline scan of the model's vertices):

  | Tyre | Half of its cells | Collision radius | Outermost vertex of the model |
  |---|---|---|---|
  | Small 3×3, standard and off-road | 750 mm | 670 mm | about 758 mm |
  | Small 5×5 | 1,250 mm | 1,087 mm in the middle, 1,120 mm at the shoulder | 1,269 mm |
  | Large 3×3 on a suspension (`RealWheel`) | 3,750 mm | 3,400 mm | 3,861 mm |
  | Large `Wheel3x3`, which stands alone | 3,750 mm | 3,727 to 3,773 mm | 28.4 mm outside the cylinder of its model box |

  - The cells, the model, the collision shape and the cylinder of the support survey are four different things. The
    tread sticks out up to 28.4 mm beyond the cylinder made from the model's box. So the survey's margin of 100 mm has
    to stay.
  - `RealWheel` and `Wheel3x3` are different subtypes. Don't use the figures of one for the other.
  - The square cells reach further down when a wheel is turned. From 0° to 45° that is 311 mm for the small 3×3, 518 mm
    for the small 5×5 and 1,553 mm for the large 3×3 (half of the cells × (√2 − 1)). Near 0° one degree already makes
    about 13, 22 and 65 mm.
  - A wheel that the game adds to a suspension starts with the suspension's own forward and up, so with roll 0
    (`MyMotorSuspension.GetTopGridMatrix`).
  - A closer model of a wheel would need the subtype, the hub, the axle, the width and a checked collision shape, and a
    safe answer for custom wheels.

## Reading grids and groups

Read in the game's code unless it says otherwise:

- **The game reuses its group objects** (`VRage.Groups.MyGroups.AcquireGroup` and `ReturnGroup`, `MyGridGroupData`). An
  `IMyGridGroupData` belongs to a group object that goes back into a pool when the group ends, and is then given to
  other grids. `OnReleased` is raised just before. Whoever keeps such an object has to unsubscribe from all of its
  events and drop it in that event. Otherwise they watch a group of somebody else later. The same object after a while
  is no proof of the same group.
- **`GetBlocks` and `GetGrids` can't be stopped early.** The function passed to `IMyCubeGrid.GetBlocks` is asked for
  every block of the grid. It limits what is kept, not the time. `IMyGridGroupData.GetGrids` adds every member too. To
  keep a limit, let the list take one entry more than allowed and refuse the whole read if it is there. Without that one
  entry a grid that is too large looks like one that just fits. `GridSnapshot` also adds up the cells of the grids'
  boxes first and refuses over 1,000,000.
- **`MyCubeGrid.BlocksCount` is the cheap number of blocks** (it returns `m_cubeBlocks.Count`). `GetBlocks` visits every
  block, also when its function takes none. So ask `BlocksCount` first to refuse a grid that is too large. It is on the
  class and not on the interface, and mod scripts may use it. `LootRead` compares it with the length of the list again
  afterwards, to notice a grid that changed.
- **`MyCubeGrid.GetLineIntersectionExactAll` returns a cell, not a point.** The `Vector3D?` that it returns holds the
  coordinates of the cell in the grid, although it looks like a position in the world. The distance is in metres. The
  call makes a physics cast of its own (`MyPhysics.CastRay`) and looks the block up through the cell. So it is no
  second, independent proof of what a ray has hit. The mod does not call it.
- **Reading a live block's builder can have effects and be expensive:** that of a programmable block runs its script's
  `Save()`, and a copy of a projector's clones its projection. And `IMyTerminalBlock.CustomName` gives a generated name
  when none is saved. More on it is in the notes on [authoring](authoring.md).
- **`Teleport` moves every physically attached grid,** also a deck that a magnetic plate has locked to (measured). A
  wagon with locked plates took the whole rail bridge 25 m along. To move the wagon alone, switch AutoLock of its plates
  off, unlock them, and check first that the physical group holds only its own grids. The case `clusters-tracked` does
  this.
- **What a blueprint saves** (`MyClipboardComponent.CreateBlueprint`, `MyGridClipboard.CopyGroup`, `MyShipConnector`,
  `MyLandingGear`, `MyGuiBlueprintScreen_Reworked.CreateBlueprintFromClipboard`, not tried in the game):
  - Ctrl+B saves the logical group. A ship on a connector comes along, unless one of the two connectors is in trading
    mode. A grid held only by a landing gear or magnetic plate comes along only with the variant for magnetic locks. The
    detached variant saves only the grid aimed at.
  - The measuring tool takes only the mechanical group: rotors, pistons, hinges and wheels. So a docked ship can be in
    the blueprint and not in the measurement.
  - The first grid of the blueprint gets the blueprint's name. The game puts a large static grid first, then a large
    one, then a small static one, else the grid aimed at. Scrapyard's main grid is the static grid with the most blocks,
    or without a static one the grid with the most blocks (`OrientationPick.MainGrid`). These can be two different
    grids. Then the main grid keeps its old name, and the tool suggests no definition for it by the new one.
  - The file holds the account name and the Steam ID of who saved it. Remove both before a blueprint is committed.
- **The game exports a prefab itself** (`MyGuiScreenDebugOfficial.SavePrefab`, `MyPrefabManager.SavePrefabToPath`, read,
  not tried): F11 and "Export clipboard to file" after Ctrl + C, as the wiki [tells
  authors](../../wiki/Start-a-content-mod.md#from-a-build-to-a-prefab).
  - The prefab gets the name of the first copied grid, without the characters a file name can't have. The order of the
    grids is that of a blueprint. A second export counts up the file name, but not the name of the prefab.
  - It sets the owner and the builder of each block to 0. Unlike a blueprint, it has neither the account name nor the
    Steam ID.
  - What is copied goes by the same groups as for a blueprint: Ctrl + C the logical one, Ctrl + Alt + C the physical one
    with landing gear and magnetic plates, Ctrl + Shift + C only the grid aimed at (`MySandboxGame`, the default keys).
  - F11 does nothing in multiplayer (`MyDX9Gui.SwitchModDebugScreen`).

## Faction

Why a content mod ships its own faction is in the [design](../Design.md#63-faction). Read in the game's code unless it
says otherwise:

- **The grids belong to the faction's `FounderId`,** as with LiteNPCSpawner. A faction with no founder silently gives
  grids that belong to nobody. MES resolves the faction to an identity at the spawn and logs an error when it gets
  identity 0. So check the identity, not only the faction. `OwnerCheck` takes out a theme whose faction is missing, has
  no founder, or has a player as its founder. `PlacementJob` and `CommandServer` check the same again when they spawn.
- **A player can be the founder.** A players' faction may have the tag. And a player who joined a mod's faction can
  become its founder when the founder is removed. `MyAPIGateway.Players.TryGetSteamId(identity)` is not 0 for a player.
- `MyAPIGateway.Session.Factions.TryGetFactionByTag` finds the faction. The table of tags ignores case.
- **The engine creates no faction.** `CreateNPCFaction` cuts the tag to 4 characters.
- A faction definition with `IsDefault` is created by the game on every load of a world
  (`MyFactionCollection.CreateDefaultFactions`, on the server only, skipped when the tag exists). Its founder is a new
  NPC identity named after the definition's `Founder`.
- `CreateFactionInternal` refuses when `MaxFactionsCount` is above 0 and that many factions with `AcceptHumans` exist.
  The new identity is removed again and nothing is logged.
- **Order at session start:** the mods' `LoadData`, then the default factions, then `BeforeStart`. So the check of the
  themes' owners runs in `BeforeStart`.
- **Relations to players.** With `StaticReputation` the faction's type is not asked (`ForceRelationToPlayers` returns at
  once). A `StartingReputation` of -1500 is below the neutral limit, so every player is an enemy.
- Without `<Type>` the type is `Custom`, and new identities get the default reputation 0. On the next load
  `CompatDefaultFactions` takes the type from the definition again, which gives `None`. So a definition with neither
  `<Type>` nor `StaticReputation` is neutral to new players until the world is saved and loaded again.
- **`DefaultRelation`** is read only between factions, and only when a faction is created while the world runs
  (`SetDefaultFactionStates`, from `FactionCreationFinished`). The new faction gets that relation to every faction with
  a definition. The default factions made at load don't go through it. It says nothing about players.
- Tested (case `owner-faction-found`): the example's `SCRAP` exists with a founder at the first tick.

## Left on purpose

- **A founder whose identity is gone isn't noticed.** After "Remove owner" on the admin screen a faction can keep the id
  of its deleted founder, see [the admin screen](#owner-builder-and-block-limits). `OwnerCheck` then sees a founder, and
  later clusters belong to nobody without an error. The maintainer decided to leave it. The wiki says never to use the
  button on a cluster's grid.
- **Two pins of the example's hangar stand 0.5 m over its floor,** and the wheelbarrow on the Farm's truck falls over.
  The maintainer left them, as no block is lost. Where they come to rest was [measured](#how-spawned-pieces-stand).
- **No spawn protection.** Decided by the maintainer on 25 December 2026. In four whole checks of the converted content
  7735 pieces were spawned and watched for 15 s, and 253 lost blocks. 221 lost one panel that only a marker block held.
  24 (Warehouse #03a to #03c) lost one block, as their dynamic shelves are built into the floor. Both happen every time,
  and protection would not help. The other 8 lost blocks as they tipped over, fell or were pushed, and all of them are
  wrecks: Rusty Beeriev Plane 01 (3 of 12, at most 8 of 1863 blocks) and 03 (1 of 12), Excavator #02 (2 of 16), Tower
  Crane #01 (1 of 8) and Rail Ballast 2C (1 of 11, 26 of 1746 blocks). Protection does not help against a tree either:
  the piece is thrown all the same.
- **Live devices of a prefab are not switched off.** Decided by the maintainer on 26 December 2026: it is left to the
  author, who can remove blocks with `<RemoveBlocks>`. The converted content has armed warheads, sensors and turrets
  that are meant as traps. Clearing them would take those away in silence. Its old spawn profiles cleared nothing
  either. 60 of its pieces were spawned and asked for what has power and works. No player was near, so no trap was seen
  to go off.
- **A part that splits off a held piece is not held.** Decided by the maintainer on 26 December 2026. Holding the parts
  too was tried on the nine dynamic pieces of the converted content that come apart, and changed nothing: the parts roll
  and fall, they are not thrown. The numbers are in [planning](planning.md).
- **Trees in a building with no dynamic piece near stay.** Decided by the maintainer on 26 December 2026. Clearing them
  once a player comes and the ground loads would, by reading, leave the tree in sight of that player until a rejoin,
  with nothing to walk into. Loading the ground at the spawn needs something dynamic set down there for it.
- **Boulders stay,** as nothing that was tried lasts and none was met in a box.
- **Wild crops stay,** although they have a collision. They are rare: 17 of the 372 clusters had one in their circle,
  against 144 with a tree. Whether one harms a dynamic piece, and whether one can be cleared, was not tried.
- **A save and reload in the few updates between a dynamic piece and its sector** leaves it to its tree. The watch is
  not saved.
- **No test** makes `SpawnPrefab` throw at once or leaves out its callback, as nothing that can be passed to it makes
  the game do so. By reading, the first gives the placeholder back, and the second costs one of 30 until the session
  ends. An owner of 0 has no test either, as its callers refuse it. Two pieces that use one prefab at the same time are
  left to chance. The case `prefab-loader-counts` covers the counting.
