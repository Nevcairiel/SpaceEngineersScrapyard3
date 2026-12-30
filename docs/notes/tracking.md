# Tracking clusters and saving them

How the engine knows which grids belong to a cluster, when a cluster has ended, and how both get through a save. It also
has what the game does with owners, splits, merges, world variables, world storage and mod storage. Why records look the
way they do is in the [design](../Design.md#8-cluster-records).

- [Who owns a grid](#who-owns-a-grid)
- [How the tracker follows a grid](#how-the-tracker-follows-a-grid)
- [Splits](#splits)
- [Merges and copies](#merges-and-copies)
- [The end of a cluster](#the-end-of-a-cluster)
- [World saves](#world-saves)
- [The cluster table and its versions](#the-cluster-table-and-its-versions)
- [Files in world storage](#files-in-world-storage)
- [Mod storage](#mod-storage)
- [Game settings that matter](#game-settings-that-matter)
- [Left on purpose](#left-on-purpose)

*Read* means read in the game's code, *measured* means seen in a run, on the Torch test server where nothing else is
said, *tested* means that a unit test or an in-game case checks it. The game's version was noted only for the settings
file (01_211_019). For all else here it wasn't.

## Who owns a grid

### The owners and their event

- An owner is an identity id. Owner 0 is nobody.
- `IMyCubeGrid.SmallOwners` has every distinct owner other than 0 of any block of the grid, whether the block works or
  not. `BigOwners` has those with the most working blocks (read, `MyCubeGridOwnershipManager`).
- Both are null before the grid has its ownership manager (read).
- The tracker asks `SmallOwners` only. A single block that a player owns is a claim
  ([design](../Design.md#51-director-loop)).
- `IMyCubeGrid.OnBlockOwnershipChanged` is raised at the end of a recalculation of the owners. It doesn't say what
  changed, and it also comes when nothing did (read).
- `MyCubeBlock.ChangeOwner(identity, share)` works from a mod, also for an identity id that nothing has. `SmallOwners`
  had the new owner at once (measured).
- When several grids change their owner in one update, the events come in the order of a `HashSet<MyEntity>`. That is
  not the order of the `ChangeOwner` calls, and it isn't fixed: 14 of 15 runs had it one way (measured,
  `cluster-claimed`).

### When the game works out the owners

- A block's change of owner only marks the grid's owners for a recalculation. That runs in the grid's next
  after-simulation update, at most once per grid and update. The event comes there: in the frame of the change, but
  after the mods' before-simulation update (read).
- Reading `SmallOwners` or `BigOwners` while a recalculation is pending recalculates on the spot, and raises the event
  from inside the getter (read).
- The getter doesn't take back the scheduled recalculation. That runs all the same and raises the event a second time in
  the frame (read). It was seen when the owner of a truck's block was changed: twice for the first change, once for
  later ones.
- A spawned truck raised the event once in the frame it arrived (measured).
- In every run the event came on the update thread, with `SmallOwners` current in the handler. By the code it can also
  come from the game's parallel update (`MyEntities.IsAsyncUpdateInProgress`). Then the refresh of `SmallOwners` is left
  for later (`MyEntities.InvokeLater(UpdatePlayerGrids)`), and a handler on the worker reads the old list.
- **So a handler of the event should only note the grid.** `ClusterTracker` notes the entity id under a lock and asks
  for the owners in its own update. A change is seen there one frame later (measured).
- A grid that is closed before its after-simulation update never gets the scheduled recalculation. An owner changed and
  the grid closed in one update raise no event, unless something reads the owners in between (read).

### Whether an identity is a player

- `MyAPIGateway.Players.TryGetSteamId(id) != 0` says so.
- It gave 0 for every NPC identity of the test world (faction founders, the pirates, the engine's faction founder) and
  for a made-up id. It gave the Steam id for the world's one player identity, who was not connected (measured).
- The game fills that table at load for players who are not connected. An entry is lost when a player gets a new
  identity. Blocks of a former identity then count as nobody's (read). When that happens is in [the notes on the
  director](director.md).

### Which grids can have an owner

- A grid gets an owner only through blocks that can have one. A grid of armour alone always has empty `BigOwners`.
- Whether a grid is ownable is decided at load from the block definitions, for each grid of a prefab: it has a block
  with a Computer component. See [the notes on content](content.md).
- **A block can have an owner without a Computer component:** when its definition has an ownership detector, or the
  block an ownership component (read, `MyCubeBlock.InitOwnership`). A split-off part goes by its owners
  ([below](#parts-that-come-loose-of-our-own-making)). So such a part can be ownable though its grid, unsplit, was
  measured as not.
- A block with a Computer loses its owner when it is ground below its hacking line, or damaged below its damage effect
  line (read, `MySlimBlock.ApplyAccumulatedDamage`, `MyCubeBlock.OnIntegrityChanged`). Welding it back gives it to the
  welder.

## How the tracker follows a grid

### Records list entity ids

- None of the game's own spawners marks a grid. Each keeps records in the saved data of its session component, with the
  grids' entity ids, and counts its time in updates (read):
  - `MyPlanetaryEncountersGenerator` (planetary installations) keeps for each installation the spawn group, the
    position, `AssociatedGrids` (entity ids, filled in the `SpawnPrefab` callback) and `AbsenceTickCounter`, which rises
    with every update and is saved. It drops an id in `OnEntityRemove` and ends the installation when the list is empty.
    A grid on which a player starts the claim timer is taken out of the list.
  - `MyNeutralShipSpawner` (cargo ships) keeps `EntityIds` and the frames until removal.
  - `MyGlobalEncountersGenerator` keeps the minutes left for each encounter. Its grids also carry a component that names
    the encounter.
  - `MyNPCGridClaimSessionComponent` keeps entity ids with the frames elapsed. It listens to `OnBlockOwnershipChanged`,
    `OnClose` and `OnGridSplit` of each grid.
- The engine does the same. A mod has no saved session component of its own, but a [world
  variable](#a-world-variable-holds-the-table) lies in the same checkpoint.
- MES and LiteNPCSpawner keep their data on the main grid only, and scan all entities at the session's start to find it
  again. MES takes the largest grid by volume of the mechanical group as the main grid, LiteNPCSpawner goes by the
  controller. Data on a component is lost with a split. Here every grid of a cluster has its own entry, so there is no
  main grid that can be deleted from under the record.
- MES counts an area with `NpcManager.GetAreaNpcCount`. It skips grids flagged `PlayerMajority` or `PlayerMinority` and
  counts grids with the same `UniqueSpawnIdentifier` once. It never removes a grid from its list, as its
  `OwnershipMajorityChange` handler is never called.

### What the tracker listens to

- `PieceHandle` tells `ClusterTracker` of a piece's grids in the spawn's callback, **before** it asks for
  `DetectDisconnectsAfterFrame`. Otherwise the tracker wouldn't know the grid that a part comes loose of.
- Of each tracked grid it listens to `OnMarkForClose`, `OnGridSplit` and `OnBlockOwnershipChanged`, until the table lets
  the grid go. It needs no `OnGridMerge` ([why](#merges-and-copies)) and no `OnEntityAdd`.
- Its update comes before those of the director and the runner in the session's update, so both see the table of this
  tick.
- The handlers and the callback of an arrival catch what they throw and log `Scrapyard: error: …`. In the update each
  grid is asked in a guard of its own.
- **A grid that was noted and is no longer watched at the next update is common.** The session's tracker met one or two
  in each `/sy` spawn that a test closed again. Before there was a check for it, this gave a `NullReferenceException`
  out of the update. An owner changed, the owners read and the grid closed in one update gave no error in the next one
  (measured).

### Removal and unloading

- `Close()` raises `OnMarkForClose` inside the call, while `GetEntityById` still finds the entity. `OnClose` comes in
  the same frame, after the entities' update, and the entity is no longer found then (measured).
- At session unload every entity raises both, after the mods' `UnloadData` (read). So the tracker stops listening there.
- The game wraps a mod's handler of an `IMyEntity` or `IMyCubeGrid` event in a new delegate of its own type, with
  `Delegate.CreateDelegate(type, target, method)`, and does the same on removal (read, `MyEntity.GetDelegate`,
  `MyCubeGrid`). Delegates with the same target and method are equal. So `-=` with the same method group of the same
  object takes the handler off. A lambda that is made anew does not.
- A mod can't see whether a handler is still on. What was measured is that an unloaded tracker keeps a live record
  unchanged when its grid is closed afterwards. Its handlers return once it is unloaded, so that holds whether or not
  they were taken off.

## Splits

### What the game does

- `IMyCubeGrid.OnGridSplit(original, new)` is raised once for each new grid. The disconnect path (`CreateSplits`, also
  behind `DetectDisconnectsAfterFrame`) raises it too (read).
- `MyCubeGrid.CreateSplit` builds the new grid without the component container of the original, so the part has no mod
  storage (read). What else a part takes over is in [the notes on grids](grids.md).
- The largest part with a physics block keeps the entity. Nothing shows that a disconnect check ran and found nothing
  (read).
- Razing a block that held two parts (`IMyCubeGrid.RazeBlock`) split the grid in the same frame. There was one
  `OnGridSplit` for each part, each after its `OnEntityAdd` (measured).
- **Several parts are all made before the first event** (read in `MyCubeGrid.CreateSplits` and `MyDisconnectHelper`, and
  tested). They are told of in the order their first block has in the grid's blocks. For a grid fresh from a prefab that
  is the order of the blocks in the prefab file. It was the same in four runs. Between two of these events the table has
  a state the world never had, so [the ends are held](#ends-are-held-until-the-next-update).
- With the world setting `SimplifiedSimulation` a part of fewer than 10 blocks without a fat block is not made at all
  (read). The test world has it off.

### Parts that come loose of our own making

- Processing can remove blocks that held a grid together. The part then came in the frame the piece arrived: first
  `OnEntityAdd` with the blocks in place, then `OnGridSplit` on the original, on the update thread. Inside the handler
  `SmallOwners` of both was current (measured with the test prefab `Scrapyard Test Split`, whose part hangs on a block
  named `DeleteThisBlock`).
- That part was static like the original and stayed where it was. Both lie in the ground.
- A part belongs to its piece when the original spawned with fewer blocks than its prefab has, and it comes within
  `Tracking.OwnSplitFrames` ticks of the arrival (2 by default). The limit counts as inside. By the table's clock such a
  part comes one tick after the piece, though in the same frame: the piece arrives before the tracker's update of the
  frame, the part after it. The loot waits for the same window.
- The part, and what is left of the original, are ownable when their `SmallOwners` is not empty. **This stands on the
  spawn giving every block that can have an owner one.** With owner 0 the spawn sets no owner. The blocks then keep the
  prefab file's owners only where the world has that identity, which it usually has not (read, `CreateGridsFromPrefab`),
  and both halves count as unownable. The world setting `ResetOwnership` would do the same, but no spawn meets it: the
  game [switches it off](#game-settings-that-matter) before the first update.
- A part that another handler closed already is not taken. The game raises `OnEntityAdd` for it before the split event,
  and the tracker would never hear of its close (tested).

### Later splits

- Any other split ends the tracking of the original, and the part is never tracked. After that further splits change
  nothing (tested).
- **A part that came loose is not closed with its piece** (read, `PieceHandle`). A discarded piece closes the grids the
  game created for it, not parts that split off later. The game looks for such parts in the after-simulation of the
  frame the piece arrived in, after the runner's step. A step that has seen a piece in the world never discards it. So a
  cancel has to come in the update in which the piece arrived, as `SpawnJob.Cancel` does in the session's order
  (callbacks, tracker, runner in one frame). A cancel after that frame's after-simulation and before the next step would
  leave the parts in the world, untracked.

## Merges and copies

- `IMyCubeGrid.OnGridMerge(survivor, merged)` is raised on both grids.
- With `MergeGrid_MergeBlock` this came in one frame: the merged grid raised `OnMarkForClose`, both raised
  `OnGridMerge`, the survivor raised `OnBlockOwnershipChanged` with the owner of the merged grid in `SmallOwners`, and
  the merged grid was closed (measured). So the events for owners and for the close are enough.
- Two static grids of one size also merge without merge blocks, when a block is built that touches both (`DetectMerge`).
  The one with more blocks survives (read).
- When a grid without an owner merges into a cluster's grid, nothing changes. With a player's block the grid is claimed.
  When the cluster's grid is merged into another, it leaves the record and the survivor is not tracked (tested).
- A pasted copy is a new entity with a new id. It is never tracked, and claiming or closing it changes nothing (tested).

## The end of a cluster

### Ends are held until the next update

- The game tells of a change of owners only after the simulation. A close and a split change the table at once. Taken as
  they come, a cluster could end on a claim that was already given up: B given back by a player, then A closed.
- So a close and a split hold the table's ends (`ClusterTable.HoldEnds`) and note the cluster's other watched grids. The
  tracker's next update asks all of them for their owners, then releases the ends. The read of `SmallOwners` makes the
  game recalculate, so the answer is the new owners even when the game has told of nothing yet (tested).
- `ClusterTable` raises `GridDropped` and `ClusterEnded` from inside a change. What a handler may count on is in the
  comment of the class.

### A stripped grid

- With each claim check the tracker tells the table whether `SmallOwners` is empty (`ClusterTable.SetOwned`). A grid
  that was seen with an owner in this session and has none any more is no longer ownable, for good.
- So a cluster can end before the last ownable block is off, by grinding or by shooting, as [a block loses its owner
  earlier](#which-grids-can-have-an-owner).

### The memory of ended clusters

- It is ten minutes: 36000 ticks, the default of `Tracking.EndedClusterMemoryTicks`. It was an hour. The maintainer
  changed it when a world with ten ended clusters around one spot kept the director out of the area for the whole hour
  (`the area is full (12 of 10)`). That was far too long.
- For that time an ended entry keeps a new cluster off the old footprint and counts toward the area's limit. Why is in
  the [design](../Design.md#54-ended-cluster-memory).

## World saves

### `SaveData()`

- `MySession.Save(out snapshot, …)` takes the checkpoint and the entities' builders first. Then it calls `SaveData()` of
  every session component once, on the update thread (read).
- So **a change to a grid made in `SaveData()` misses that save, and a world variable set there is in it.**
- Every save goes through it: `MySession.Save(string)`, the async autosave and Save As (`MyAsyncSaving.Start`), the save
  at unload and Torch's (`TorchAsyncSaving.SaveInternal`). A joining client's copy of the world and the cloud checkpoint
  are made without it (read).
- An exception out of a component's `SaveData()` fails the save and skips the components after it (read). The session
  catches its own. That save then holds the table of the one before.
- `MyAPIGateway.Session.Save()` from a mod on the dedicated server returned true after 406 ms and had saved by then:
  `SaveData()` was called once inside the call, and the files on disk were the new ones (measured).
- A dedicated server with `RestartSave` saves before the components' `UnloadData` (read, `MySession.Unload`). So the
  session's `SaveData()` still has its tracker then.
- When the engine can't start, there is no tracker and `SaveData()` does nothing. The variable then stays as it was
  loaded, and the world keeps its table.

### A world variable holds the table

- `MyAPIGateway.Utilities.SetVariable` puts it into `MyAPIUtilities.Variables`, one `Dictionary<string, object>` for all
  mods. So a key needs the engine's prefix. The game saves it as `MyObjectBuilder_Checkpoint.ScriptManagerData` in the
  world's `Sandbox.sbc` and loads it before a mod's `LoadData` (read).
- A string of 100,000 characters came back in the next session. So did `<`, `&`, `|`, quotes, `%`, `]]>`, a tab, `é` and
  `\n`. **A carriage return did not:** every `\r\n` came back as `\n`, as the XML reader does it (measured). So saved
  text has no `\r`, and a key that could hold one is escaped.
- The game's backup of a save (`<world>\Backup\<date time>\`) holds `Sandbox.sbc`, `Sandbox_config.sbc`, the sector file
  and the voxel files (measured). So the variable is backed up with its world. After Save As the new world had the same
  clusters (seen by a player).
- `GetVariable<T>` gives false when the name isn't there, and also when the value is not a `T`. `SetVariable` replaces
  the value (read). So the session asks for an `object`, to tell a missing table from one that is no text.

### The clock

- The engine counts its own updates and saves the count with the table.
- `IMySession.ElapsedPlayTime` starts at 0 in every session: it was 10.5 s at the save and 10.1 s at the same point of
  the next session (measured).
- `IMySession.GameDateTime` is saved and goes on (measured), but can be set. See [the notes on scripting](scripting.md).

### At load

- In a mod's `LoadData()` no saved grid exists yet: `GetEntityById` gave null for both grids of the session before. In
  `BeforeStart()` both were there, under their saved entity ids and with their owners (measured). So the table is read
  and matched to the world in `BeforeStart()`.
- A handler added to `MyAPIGateway.Entities.OnEntityAdd` in `LoadData()` is called for every saved entity as it is
  loaded (read).
- What comes back is tested over two sessions: a record line for line, its grids under their saved ids and each listened
  to, the clock and the next id, and a record whose grid is in no world, which ends at the load.
- **Nothing hears of a cluster that ends at the load.** `SavedTable.Load` runs before the table has a handler. Whoever
  hangs something on the end of a cluster has to handle this case.

### The variables outlive their world

- `MyAPIUtilities.Static` is one object for the whole process. `MyScriptManager.Init(builder)` replaces its `Variables`
  only when the builder is not null. A new world (`MySession.PrepareBaseSession(mods, scenario)`) calls `Init(null)`,
  and so does a checkpoint without `ScriptManagerData`. Such a world starts with the dictionary of the world before it
  in the same process, in single player or in a game that hosts. Nothing else in `Sandbox.Game` or `SpaceEngineers.Game`
  writes the dictionary, and `MyScriptManager.UnloadData` leaves it as it is (read, searched in a full decompile of
  both).
- **So the session takes `Scrapyard.Table` and `Scrapyard.Table.Unread` out in its `UnloadData()`,** with
  `IMyUtilities.RemoveVariable(name)`. That interface is in `VRage.Game.ModAPI`, a namespace the whitelist allows for
  mods.
- No save loses the table by that (read). The checkpoint holds the live dictionary, and an async save writes it on a
  worker, so the entry must not go before every save is written. All ends of a session go through `MySession.Unload()`.
  In this order:
  1. It loops until `Parallel.Scheduler.WaitForTasksToFinish` reports no task left and the invoke queue is empty. That
     takes in an async save or autosave that still writes: `MyAsyncSaving.Start` and `TorchAsyncSaving.SaveInternal`
     both write in `MySessionSnapshot.SaveParallel`, a `Parallel.Start` task. A Torch save still queued as an invoke
     runs in that loop.
  2. It calls `MySessionSnapshot.WaitForSaving()`.
  3. A dedicated server with `RestartSave` makes its own `Save()`, which writes before it returns.
  4. Only then comes `UnloadDataComponents()`.
- The ends of a session that were read are these: the dedicated server's stop and Torch's (`TorchBase.Stop`, then
  `VRageGame.DoStop`, which waits up to 10 s for the tasks and calls `MySandboxGame.Exit`, whose
  `UnloadData_UpdateThread` calls `MySession.Static.Unload()`), Torch's restart, which waits for its own save first, and
  single player's exit with and without a save (`MySessionLoader.Unload`, `UnloadAndExitToMenu`). "Save and exit"
  unloads from the callback of the async save. That comes when the write has started, not when it ended, and the wait of
  the unload covers it.
- That both variables are gone after a stop is tested. A second world can't be tested, as the dedicated server runs one
  world per process. In single player a new world after another in the same process started without clusters, and the
  first world loaded again with its own (seen by a player).

### Clients have the table too

- A joining client gets the world from `MyMultiplayerServerBase.OnWorldRequest`, with the server's live dictionary in
  its checkpoint (`GetCheckpoint`, `MyScriptManager.GetObjectBuilder()`). The client's `LoadMultiplayer` makes it its
  own (read).
- So every client that joins holds the whole table as of the server's last save, with every cluster's site, seed, theme
  or structure and grid ids. Any mod on the client can read it with `GetVariable`. Nothing in it is secret.
- A client that leaves for a world of its own in the same process would start it with the server's table. So the session
  takes the variables out on every machine. `RemoveVariable` changes the local dictionary alone and sends nothing
  (read). No test has a client.

### A save in the middle of a spawn

- The record opens in the callback that brings the anchor, so a save holds every cluster that has a grid in the world.
- A cluster saved in the update its anchor arrived came back with the anchor alone, and nothing came to its record in
  the 300 ticks after the load (tested). The piece that was on its way, 3 ticks after the spawn, was not in the save
  (measured). What the rule is and why is in the [design](../Design.md#8-cluster-records).

## The cluster table and its versions

- The table is one text, `Scrapyard.Table`. `TableText` writes and reads it, and its class comment has the format.
- **It reads its own version only, `scrapyard-table|2`.** A text of any other version is refused, also when it has no
  live cluster, and there is no migration. A change of the lines needs a new version, and with it a decision about the
  worlds that are out there. How a world of an older build is checked is in [the notes on testing](testing.md). One with
  the same version came out line for line, apart from the clock, and all its grids were there (seen once).
- `SavedTable.Load` never throws. What it gives (tested):

| Saved | Result |
| --- | --- |
| No variable | An empty table, no message |
| A value that is no text | An empty table and an error with its type. Nothing is kept |
| A text that can't be read | An empty table with clock 0 and next id 1, one error, the text kept as `Scrapyard.Table.Unread` |
| A good text, but asking the world for the grids throws | The same, with an error worded for this case |
| A good text, but asking one grid for its owners throws | The table. The grid counts as not claimed, with an error, and the tracker asks every grid again in its first update |

- In the second to fourth case the director isn't started. The grids stay in the world untracked. The engine never reads
  `Scrapyard.Table.Unread` back.
- `Discovered`, which hides the signal of a visited cluster, is part of the record and of the text: the last field of a
  `cluster` line, exactly `0` or `1`. It says that somebody was there. Whether signals are on is not saved here.

## Files in world storage

### What the API does

- `WriteFileInWorldStorage` writes at once, not with the world save. It empties the file when it opens it. There are
  binary variants, and `ReadFileInWorldStorage`, `FileExistsInWorldStorage` and `DeleteFileInWorldStorage`.
- The name is a plain file name. One with a path separator gives `FileNotFoundException`.
- Reading a file that isn't there throws. Ask `FileExistsInWorldStorage` first.
- While a writer is open, reading the same file fails, and so does a second writer.
- The whitelist has `TextWriter` but not `StreamWriter`, so there is no `AutoFlush`.

### The folder goes by the session's name

- The path is `MySession.WorldSavePath\Storage\<name of the mod's script assembly>\<file>`. After a load `WorldSavePath`
  is `<SavesPath>\<SessionName with ':' as '-'>` (read). **So it is not the world's folder.** A world in the folder
  `SYTest` with the name `SY Test` had its files in `Saves\SY Test\Storage\`, a folder that is no world. The next
  session found them there again (measured).
- A world whose name alone was changed got a fresh file under the new name. Two world folders with the same name read
  one file (both measured).
- Two builds of one mod can have different assembly names, and then don't see each other's files:
  `ScrapyardCore_Scrapyard` is the local core, `ScrapyardTests_ScrapyardTests` the testing mod,
  `3856055120.sbm_Scrapyard` an item from the Workshop.
- **In a Save As world storage is the new world's by the time of `SaveData()`.** `MySession.Save` sets `CurrentPath`
  first, whose setter sets `WorldSavePath` too. A file written there from then on is in the new folder, and the save
  itself touches only the top-level files (read; from a mod with `Session.Save(name)`, tested). The folder may not exist
  yet, writing makes it. A file that was open, such as the world log, stays in the old folder.
- **A copy with a `:` in its name would lose its storage at a later load** (read). `MyGuiScreenSaveAs` takes the `:` out
  of the folder and of the first save's `SessionName`, then sets `MySession.Name` to the text as typed. The next save
  writes that, and a load looks in the folder with `-`. Every default world name has a `:`. So the session sets the name
  to that of the folder (`SaveAsWatch`). It does so in `HandleInput`, which the game calls right after the menus in the
  same frame, also while paused and never on a dedicated server.
- **Backups and Save As themselves leave the storage out.** The game backs up the top-level files of the world's folder.
  The copy that Save As made had no `Storage` folder (measured). `MyGuiScreenLoadSandbox.CopyBackupUpALevel` copies a
  backup's top-level files back, so the files in storage stay as they are, which can be newer than the restored world
  (read, and measured by calling the method on a copy, without the menu, the cloud and loading the world afterwards).
- That is why the table is not such a file.

### The settings file

What the settings mean, and how chat edits, saves and recovers the file, is in [the notes on commands](commands.md).
This is about reading and creating `ScrapyardSettings.xml` (`SettingsStore`, `SettingsFile`). The game's side was read
in 01_211_019.

- The server or the host reads it in `LoadData`, before the content is loaded, as the check of the content already uses
  `Spawn.StaticBurial`. A remote client doesn't touch it.
- It goes through the binary API, for the raw bytes. The bytes, the text and whether there was a BOM are kept, so that a
  chat edit notices a change on disk before it writes.
- At most 65537 bytes are read and at most 65536 accepted, a UTF-8 BOM included. The decoding is strict, and an encoding
  declaration has to agree with UTF-8. A generated file has LF line endings and no BOM.
- **The API can hide that a file is there.** Both the existence check and `MyClassicFileProvider.Open` can hide an
  access error, and `MyAPIUtilities` turns a null stream into `FileNotFoundException`. So a file is created only after a
  negative check, that exception at the open, and a second negative check. A file that can be opened wins, even if the
  first check said no. A file that was seen and then can't be read blocks all writing.
- The API can't create a file atomically. After creating it the writer is closed, then the file is read back and
  compared.
- With the local core on the test server, before chat edits had a recovery: a file cut in the middle and one with an
  exclusive lock each gave the defaults with writing blocked, and neither changed on disk. A file copied to a world with
  another name was read there and stayed the same byte for byte (measured).

## Mod storage

**The engine uses none.** What follows was read in case it should ever be needed. None of it has run.

- A storage GUID has to be registered with a `ModStorageComponent` entity component definition
  (`RegisteredStorageGuids`) in an `.sbc` of the mod, as MES does. Without it the storage isn't saved with the world.
- `MyModStorageComponent.Serialize`: loading takes every key of a builder's storage. Saving writes only the registered
  ones and logs a warning for each other key, for each entity and save.
- The definition is found in any folder under a mod's `Data` (`MyDefinitionManager.GetDefinitionBuilders` searches them
  all). Its `SubtypeId` must be one that no other mod uses. The test world doesn't load the core mod, so the file would
  need a link there ([testing](testing.md)).
- In a builder it is `MyObjectBuilder_EntityBase.ComponentContainer`, a `ComponentData` whose `Component` is a
  `MyObjectBuilder_ModStorageComponent` with `Storage`, a `SerializableDictionary<Guid, string>`. The `TypeId` string
  only has to be there. The game writes `MyModStorageComponent`.
- `SpawnPrefab` keeps the container through its clone, the remapping of ids and the init, and no spawning option strips
  it. All these types are on the whitelist (`SpaceEngineers.Game.MySpaceGameDefaultIlChecker`).
- On a live grid `Storage` is null until there is one. **Assigning a new `MyModStorageComponent` to a grid that got its
  storage from a builder adds a second, empty component that hides the first,** as the setter and the builder use
  different keys. Create one only when `Storage` is null.
- Writes have no event and no dirty flag. All of it is in the next save.
- A copy of a grid carries its storage: `MyGridClipboard.CopyGridInternal` takes `GetObjectBuilder(copy: true)` with the
  components, and a paste strips nothing. A split part gets none (`CreateGridForSplit` builds a fresh builder), and a
  merged grid's is lost with the grid.

## Game settings that matter

`GameSetup.Warnings` writes a warning at load, on the server, for each of the first four. What an admin should do is in
the wiki under [Set up the world](../../wiki/Install-and-set-up.md#set-up-the-world).

- **Trash removal (`TrashRemovalEnabled`).** The rest of the trash logic was not read.
  - By the settings' defaults (`TrashFlags` 7706, `BlockCountThreshold` 20, `PlayerDistanceThreshold` 500, where a flag
    that is set allows removal) it doesn't remove static grids, powered ones, grids of 20 blocks or more, or grids
    within 500 m of a player. What is left are the small dynamic pieces far from players, such as wheelbarrows and
    barrels (read).
  - It skips a grid with `IsNpcSpawnedGrid` whose claim timer isn't running (read). **The engine sets that flag to
    false,** so its grids are not skipped. With the flag the game would remove the NPC's blocks after
    `NPCGridClaimTimeLimit`, 120 minutes by default.
  - The test world has trash removal on. Every run logs the warning, and the cases pass with it.
- **"Unsupported stations" (`MyObjectBuilder_SessionSettings.StationVoxelSupport`, default false).** When blocks are
  destroyed, the disconnect path asks `ShouldBeStatic` only when it is false. With it on, cut-off pieces of a static
  grid stay static. A split asked for by code (`CreateSplit`) asks it either way. See [the notes on grids](grids.md).
- **`ResetOwnership`** works for one load only. Blocks lose their owner while the save is read, and
  `MySession.LoadWorld` then switches the setting off (read). What is spawned afterwards is not touched, what was
  spawned before that load is.
- **`EnableSelectivePhysicsUpdates` (default false).** A dedicated server then skips, in each physics step, every
  physics cluster that has no character in it and no entity replicated to a client (`MyWorldObserver.IsClusterActive`).
  Grids there stand still until a client comes into range (read, not tried).
- For reference: `ViewDistance` is 15000 by default, `SyncDistance` 3000.

## Left on purpose

- **The settings are not taken along** in these cases (read):
  - Save As in the Load Game menu. The game copies the top-level files, and no mod runs.
  - A world whose name differs from its folder, saved under the name of its own folder. `CurrentPath` stays the same, so
    nothing shows that the storage moved. The game does that by itself with a world started from the Workshop. Until the
    next load, changes in chat are refused as the file is missing.
  - A world in a subfolder of `Saves`. The copy gets the settings, but lies beside the world, and a load reads the
    storage right below `Saves`.
  - A name that ends in a dot. The API refuses every file in the storage of such a world, as it compares the path with one
    that has lost the dot. So a load can't use the storage either.
- **A Save As over a world that then fails has already replaced its settings** (read). The game writes the world's files
  after `SaveData()`, and a mod can't look at the result.
- **A save may fail when it overlaps another write of the variables** (read, not run). The async save and the world for
  a joining client are both serialised in a `Parallel.Start` task, from the live dictionary. `SetVariable` is a `Remove`
  and an `Add`. If `SaveData()` of a later save runs meanwhile, the serialiser may throw or write a mix. A failed save
  logs `There was an error while saving snapshot.`, deletes its `.new` files and leaves the old save. A failed world
  request is logged, and the client is sent no world. Two saves overlap only if one starts while another still writes. A
  world request can overlap any save, for as long as the checkpoint is serialised. There is no clean way out: the game
  serialises the dictionary itself and not a copy, a mod can't ask whether a save is being written, and the variable can
  only be written by changing that dictionary.
- **A grid saved in the frame it arrived, before that frame's disconnect check, is saved unsplit** (read, not run). That
  needs a save called from a before-simulation update, by a mod as in the test cases. The game's autosave starts after
  the components' updates (`MySession.Update`), outside that window. After the load the tracker takes the grid as past
  its own-split window, so a part that comes loose then ends its tracking. Not checked: whether the game looks for
  disconnects on a loaded grid at all, and where in the frame Torch's save runs.
- **Whether a grid was seen with an owner is not saved** (`TrackedGrid.Owned`). A stripped hulk keeps counting if the
  world was saved between the loss of its last owner and the tracker's next update. That window is one tick. A hulk in a
  world loaded with `ResetOwnership` keeps counting too.
- **A table cut exactly between two lines reads as a valid, shorter one.** The text has no count of its lines, so the
  clusters after the cut are lost without a message. A cut in the middle of a line is refused.
- **The director's records of players are not saved.** The maintainer wants a first attempt for everyone after a restart
  ([design](../Design.md#51-director-loop)). Saving them had been built and was taken out. Should it ever come back:
  - Nothing of the game carries a mod's data for an identity or a player. `IMyIdentity`, `IMyPlayer` and
    `MyObjectBuilder_Identity` have no storage. A character can have mod storage, but a respawn makes a new character
    (read).
  - The game delivers the prefab callbacks and can save with no update of the components between: at a dedicated
    server's restart, and paused in single player (read). In a run the anchor arrived at tick 9, and a step at tick 10
    still found the spawn job `Started` while the table had the cluster's record. So a text made from the job's word can
    disagree with the table saved beside it.
  - A text cut off after a whole line reads without an error. A read-back has to compare what was read with what was
    written.
  - A variable goes to every joining client.
- **Permanent death leaves a grid claimed for a while.** The player gets a new identity and the old one is nobody's from
  then on. But no block changes its owner, so no ownership event comes, and the tracker keeps the claim until the next
  event of that grid or the next load. The grid doesn't count meanwhile, and its cluster can end though nobody owns it.
  It concerns only worlds with permanent death.
- **A cluster can still end on a claim that was given up, in two rare orders** (reproduced with made-up grids):
  1. Another mod acts inside the ownership event that the tracker's own read of the owners raises. It gives grid B back
     and closes grid A of the same cluster. The close puts B among the grids of the *next* update, but the running one
     releases the ends first. To close this the tracker would have to ask again before the release, with a bound.
  2. The read of the grid that decides throws. Its old claim stays, and the release goes by it. This would need a rule
     for a grid that can never be read.
- **`ClusterTracker.Unload` releases the held ends without asking for the owners again.** The session hangs no handler
  on the end of a cluster, so nothing comes of it.
- **A piece that breaks after its job counted it as added** (its update throws once it is in the world) has its grids
  closed, but stays "spawned" in the outcome and the answer of the job.
- **A cluster that is about to end can show as live for one tick** in `/sy clusters`.
