# Phase 7: Tracking and Persistence Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The engine knows its clusters: every spawned cluster has a record that names its
grids, the record follows what happens to them (removed, claimed, split), a cluster that has
ended leaves a memory of where it stood, and all of it is saved with the world and comes
back after a reload, also when the world was saved in the middle of a spawn. It is proven by
in-game cases over two server sessions.

**Architecture:** One pure engine class, `ClusterTable`, holds the records, the rules for
counting and ending, the ended-cluster memory and the engine's clock (a count of its own
updates). `TableText` turns it into a string and back. On the game side `ClusterTracker`
feeds the table: `PieceHandle` tells it which grids arrived for which cluster and piece, and
it listens to each tracked grid for close, split and ownership. The table is saved as one
string in a world variable (`MyAPIGateway.Utilities.SetVariable`), which is part of
`Sandbox.sbc`, written in the session's `SaveData()` and read in `BeforeStart()`. There is
no marker on the grids, unless the spike of task 1 says the variable can't be trusted.

**Tech Stack:** C# 6; `MyAPIGateway.Utilities.SetVariable`/`GetVariable`;
`MySessionComponentBase.SaveData`; `IMyCubeGrid.OnGridSplit`, `OnBlockOwnershipChanged`,
`SmallOwners`; `IMyEntity.OnMarkForClose`; `MyAPIGateway.Players.TryGetSteamId`;
`MyAPIGateway.Entities.GetEntityById`; xUnit on net48.

**Spec:** `docs/Scrapyard-Reimplementation-Design.md` §5.1 (step 2, what counts), §5.4, §7
(step 1), §8, §9 (repeat cluster N). Notes: `docs/Scrapyard-Implementation-Notes.md`, *Grid
ownership and tracking*, *Mod storage*, *Persistence*, *Background work*, *Creating grids*.
Roadmap: `docs/plans/2026-12-09-roadmap.md`, row 7 and the open points marked "Phase 7".
Handoff: `docs/plans/2026-12-11-phase-6-handoff.md` (deleted since; in the git history).

## Global Constraints

- Mod script code is C# 6 and must pass the MDK whitelist analyzer (no warnings in the build).
- Everything under `Scrapyard/Engine` imports only `System…`, `VRageMath…` and
  `Scrapyard.Engine…` (checked by `EngineIsPureTests`). Game calls live in `Scrapyard/Game`.
- No own wrappers for what .NET or the game provides.
- Files are written with LF line endings and follow `.editorconfig`.
- The game's state is touched on the game thread only. A handler the game may call from
  another thread (`OnBlockOwnershipChanged`) only notes an entity id under a lock.
- Nothing the game calls into the engine may throw: an exception in a handler during a
  spawn's completion ends the server. Every handler and callback catches and logs.
- The engine's saved data is set only in `SaveData()`, never in between (design §8).
- The engine never depends on its own mod name or folder (the testing mod compiles the same
  source).
- Each task stops for Hendrik's review. Commit only after approval, on `master`, without
  attribution lines.
- Verification for every task: `powershell -File tools\Run-Tests.ps1 -TimeoutSeconds 590`
  ends with `RESULT: passed`. Unit tests only: `dotnet test Scrapyard.sln`.
- An in-game case removes every grid it spawned before it ends, except where a case of the
  first session hands something to the second. Every case that spawns through
  `ScrapyardSession.Spawns` leaves an ended entry in the session's table for an hour of
  ticks, the cases of phase 6 included. So a case never asserts a count on the session's
  table: it asserts by cluster id, or works on a table, tracker and runner of its own.

## Decisions taken with Hendrik (2026-12-11)

- **The table without a marker is the preferred route.** A cluster's record lists its grids
  by entity id, as the game's own spawners do (`MyPlanetaryEncountersGenerator` keeps
  `AssociatedGrids`, `MyNeutralShipSpawner` its `EntityIds`, both in their saved session
  component). Task 1 tries whether a world variable set in `SaveData()` is in that save. If
  it is not, the marker comes back (below, *If the variable fails*).
- **Only useful information is kept.** A grid's entry holds its cluster, piece, index in the
  prefab and structure. The theme and the spawn time are the record's, not the grid's.
- **The runner makes the record,** in the tick the anchor's grids arrive, from the plan it
  holds. The cluster id is given when the job is made. A job whose anchor fails leaves no
  record. "Being placed" is not saved. `done` stays as it is.
- **A cluster without a theme** (`/sy structure`) is tracked like any other. Its record
  names the structure in place of the theme. What its loot and signal are is for phases 9
  and 10.
- **Exceptions are guarded** (task 6): a plan step that throws ends its plan as not planned;
  a spawn job's step that throws cancels the job, and what is in the world stays tracked; a
  `done` callback that throws is logged and the other jobs go on.
- **The engine counts its own time:** one tick per update of the session, saved with the
  table and continued after a load, as the game's own spawners count theirs. Not
  `GameDateTime` (the admin's time-of-day slider sets it back) and not a base plus
  `ElapsedPlayTime` (it saves little). The count follows simulation speed.

## Scope calls made in this plan (for review)

- **Not in this phase:** the director's use of the counts, placements in flight before an
  anchor, each player's travel point (phase 8); a grid's loot state (phase 9: the record
  gets a field then); whether a cluster's signal is active (phase 10); the settings file
  (phase 11; `TrackingSettings` holds constants until then).
- **`EndedClusterMemory` is 216000 ticks** (one hour at full simulation speed), a constant.
- **"A player owns a block" is asked of `SmallOwners`,** every distinct owner of any block
  of the grid, with `MyAPIGateway.Players.TryGetSteamId(id) != 0` for "is a player". By the
  game's code that also holds for a player who is offline. It is asked again on every
  ownership change of the grid and once at load; the answer is not saved.
- **A grid that merges into another is gone** (the game closes it); a grid that another
  merges into keeps its entry and is asked for its owners again.
- **A pasted copy of a spawned grid is not tracked.** It has a new entity id. That is the
  gain of the table over a marker, which a copy would carry.
- **Parts that come loose by the engine's own processing are tracked:** a split of a grid
  that spawned with fewer blocks than its prefab has, in the frame it arrived or the two
  after it, adds the part to the piece (grid index -1). Whether the original and the part
  are ownable is then asked of each anew: the measure describes the grid before parts came
  loose. Any later split, or a split of any other grid, ends the tracking of the original,
  and the part is never tracked (design §8).
- **A cluster that was thrown away leaves nothing.** A job that is cancelled, or fails,
  before a step of it has seen the anchor in the world closes the anchor's grids; its
  record is dropped without an ended entry.
- **An ended cluster can't be repeated by its id:** the ended entry keeps no seed. The seed
  and site are in the game log.
- **An external cleanup can't tell a Scrapyard grid from the grid itself any more,** and
  the saved table is as old as the last save. It goes by the owner faction, or the engine
  gives it the live table later (design §13). Accepted by Hendrik.
- **Two commands:** `/sy clusters` lists the records near the admin with their ids, and
  `/sy repeat <cluster id> [at <x> <y> <z>]` plans a record's theme or structure again
  with its seed, at its site or at the place given. Without `/sy clusters` an admin has no
  way to learn an id. The list is what design §9 calls "the live cluster count near the
  admin".
- **In-game cases run over two server sessions** (task 2). The first session saves the
  world exactly once, in its last case; the run starts the server again on the same world,
  and the cases of the second session check what came back. What the cases hand over
  (result lines, noted ids and texts) goes through files in the testing mod's local
  storage, not through the world, so the hand-over does not stand on what is being tested.
- **A table that can't be read** (damaged text, a version from a newer engine) is logged as
  an error with the text's length and first 200 characters, and the engine starts with an
  empty table. The session that could not read it writes the old text under a second
  variable name in each of its saves, so the save that follows the error does not lose it.
  Nothing removes that second variable; a later session leaves it alone.
- **A `SaveData()` of the engine that throws is caught and logged as an error.** That save
  then holds the table of the save before it with a newer world. The alternative, letting
  the exception fail the whole save, is worse for a server.
- **`TableText` reads its own version only.** A phase that adds a field raises `Version`
  and reads the older ones.
- **`CountNear` goes by centres.** The clearance of a new cluster from an ended one by
  footprint overlap (design §5.2) is phase 8's, on the same entries.

## What is already known

Read in the decompiled game and the reference mods on 2026-12-11 (the decompiled types are
in this session's scratchpad, `phase7-api`). **None of it has run.** Task 1 tries what the
plan stands on and writes all of it into the notes, marked as read or as run.

- **Variables.** `MyAPIUtilities.Variables` is one `Dictionary<string, object>` for all
  mods, saved as `MyObjectBuilder_Checkpoint.ScriptManagerData` in `Sandbox.sbc`, and loaded
  before a mod's `LoadData`. The checkpoint holds the live dictionary, so a value set in
  `SaveData()` is in that save. Keys need a prefix of the engine's own. MES keeps its tables
  there as strings.
- **`SaveData()`** is called once per save, on the update thread, on every save path
  (`MySession.Save`, the async autosave, the save at unload, Torch's), **after** the
  checkpoint and the entities' builders are taken. An exception out of it fails the save.
- **World storage files** are written at once, to `<SavesPath>\<SessionName>\Storage\…`
  (the session's name, not the world folder's: on the dev server `SY Test`, not `SYTest`),
  are not in the game's backups and are not copied by Save As. The engine saves nothing
  there. The notes' path for them is to be corrected.
- **Splits.** `OnGridSplit(original, new)` is raised on the original only, on the update
  thread, after the new grid's `OnEntityAdd`. The largest part keeps the entity. The new
  grid has the blocks' owners and the static flag and nothing else of the original.
  `DetectDisconnectsAfterFrame` schedules the check for the grid's next after-simulation
  update: called from the engine's update before simulation, the split comes in the same
  frame; there is no sign that the check ran and found nothing.
- **Merges.** `OnGridMerge(survivor, merged)`; the merged grid is closed. Two static grids
  of the same size merge without merge blocks when a block is built that touches both; the
  one with more blocks survives.
- **Ownership.** `OnBlockOwnershipChanged(grid)` is raised at most once per grid and frame,
  without saying what changed, also when no list changed, once after a grid's creation, and
  by the code possibly on a worker during the game's parallel update. `SmallOwners` is every
  distinct non-zero owner of any block. The game's own claim system
  (`MyNPCGridClaimSessionComponent`) subscribes to the same three events per grid.
- **Removal.** `Close()` raises `OnMarkForClose` at once; `OnClosing`, `OnEntityRemove` and
  `OnClose` follow after the entities' update. At session unload every entity raises them,
  after the mods' `UnloadData`.
- **Loading.** The saved entities exist in `BeforeStart()` and not yet in `LoadData()`.
- **Mod storage,** for the fallback: a string under a GUID in a grid builder's
  `ComponentContainer` survives `SpawnPrefab` by the code; only GUIDs registered in a
  `ModStorageComponent` definition are saved; the definition file may lie in any folder
  under `Data`; a copy or paste of a grid carries the storage along.

## If the variable had failed

It did not (task 1), so none of this is built. It stays here as the record of the other
route: had a value set in `SaveData()` not been in that save's `Sandbox.sbc`,

- Each grid carries `scrapyard|v1|cluster=<id>|piece=<n>|grid=<index in prefab>|structure=<key>`
  in mod storage, written in `PieceBuilder.Finish` for the grids the engine asks for and in
  `OnGridSplit` for parts of its own making; the grid's entity id is added to it in the tick
  it arrives, so a pasted copy can be told apart.
- The core ships the storage GUID's definition under `Data\Prefabs`.
- The table keeps what belongs to no grid, in a world storage file written in `SaveData()`;
  the marked grids are the liveness check, found by a scan at load.
- `ClusterTable` (task 3) and the events (task 5) stay as planned; tasks 4 and 7 change.
  Task 2 stands either way: its hand-over uses no variable.

## File Structure

```
mods/ScrapyardCore/Data/Scripts/Scrapyard/
  Engine/Tracking/
    TrackingSettings.cs   constants: EndedClusterMemoryTicks, OwnSplitFrames
    ClusterRecord.cs      ClusterRecord, TrackedGrid, EndedCluster
    ClusterTable.cs       records, counting, ending, ended memory, clock
    TableText.cs          the table as a string and back
  Engine/Spawning/
    IPieceFactory.cs      + PieceTag
    SpawnJob.cs           + the cluster id it gives its pieces
  Engine/Commands/AdminCommand.cs   + Clusters, Repeat
  Game/Tracking/
    ClusterTracker.cs     feeds the table from the game; save and load
  Game/Spawning/
    PieceHandle.cs        reports its grids when they arrive
    PieceFactory.cs       passes the tag and the tracker on
    PieceBuilder.cs       loses its empty Finish; BuiltPiece gets PrefabIndex
    SpawnRunner.cs        gives ids, tells the tracker of plans and ended jobs; guards
  Game/Commands/CommandServer.cs    + the two commands
  Game/ScrapyardSession.cs          owns the tracker; SaveData
mods/ScrapyardTests/.../Tests/
  GameTestRunner.cs, GameTestList.cs, GameTestSession.cs, SessionNotes.cs   two sessions
  Cases/   TrackingTest, ClaimTest, SplitTest, SaveReloadTest, HalfClusterTest
mods/ScrapyardTests/Data/Prefabs/    a prefab that falls apart without its DeleteThisBlock
                                     (no content file: the cases build its structure and
                                     their plans by hand, as LoosePiecesRestTest does)
tools/Run-Tests.ps1                  starts the server a second time
projects/ScrapyardUnitTests/Tracking/   ClusterTableTests, TableTextTests
projects/ScrapyardUnitTests/Spawning/   SpawnJobTests, FakePieceFactory (extended)
```

## Review Focus

What the design implies and no listed happy path exercises. Each has its test in the task
named.

1. **A save between the anchor and the last piece.** The reloaded cluster has the pieces
   that were in the world, no more come, and it is looked at for its end only now: an
   anchor without ownable blocks alone does not end it while it is placed, and does not
   keep it from ending afterwards. (Tasks 3, 7)
2. **A record whose grids are not in the loaded world** (deleted by a cleanup plugin while
   the engine was not loaded, or the mod was out of the world for a while): the grids drop
   out at load and the cluster ends then, with the load's tick as its end. (Tasks 3, 7)
3. **A text the engine can't read:** damaged, cut off, from a newer version, or with a
   number in another culture's format. Nothing throws out of load; the table starts empty
   and the old text is kept. (Tasks 4, 7)
4. **Events for a grid at the wrong time:** ownership changed on a grid that closes in the
   same frame, a split reported for a grid that is no longer tracked, a close during session
   unload, an arrival for a cluster whose job was cancelled. None changes a record it should
   not, and none throws. (Tasks 3, 5)
5. **The last counting grid is claimed, then its blocks are ground off again.** The cluster
   has ended and stays ended; a grid of a cluster that still has another counting grid
   counts again. (Task 3)

---

### Task 1: Spike: the variable, the events, the disconnect

**Done (2026-12-11).** A throw-away case ran on the dev server in two starts of the server;
its code is removed, the test prefab `Scrapyard Test Split` stays
(`mods/ScrapyardTests/Data/Prefabs/ScrapyardTestSplit.sbc`). Every finding is in the notes,
marked as run (*Persistence*, *Grid ownership and tracking*, *Mod storage*, *Background
work*). What it means for the tasks below, which were brought to it:

- **The variable holds: the table without a marker is the route.** A string of 100000
  characters set in `SaveData()` was in that save's `Sandbox.sbc` and its backup, and came
  back in the next start. Only carriage returns were lost (`\r\n` came back as `\n`), so
  `TableText` writes none and escapes one in a key (task 4).
- `MyAPIGateway.Session.Save()` from a mod saves at once, `SaveData()` inside the call
  (task 2 needs no wait).
- The saved grids are not there in `LoadData()` and are there in `BeforeStart()`, under
  their old entity ids (task 7).
- A split of the engine's own making comes in the frame the piece arrives, after the
  part's `OnEntityAdd`, and `SmallOwners` of both grids is current inside `OnGridSplit`
  (task 5 sets `Ownable` in the handler).
- A merge raises `OnBlockOwnershipChanged` on the survivor and closes the other grid:
  the tracker needs no `OnGridMerge` (task 5).
- `MyCubeBlock.ChangeOwner` works from a mod, also for an identity nothing has. The test
  world has one player identity, not connected, and `TryGetSteamId` knows it (task 5's
  claim case uses it).
- A file in world storage lands in `Saves\<session name>\`, not in the world's folder.
- **Not tried, moved to the end of task 8:** what needs a client (a player takes a block
  and grinds it off, a player cuts a grid, an admin pastes a copy, Save As in
  single-player). With `/sy clusters` these are quick to check by hand, and nothing before
  task 8 stands on them. Torch's own save and the empty-server pause were read, not run.

### Task 2: In-game cases over two sessions

**Files:**
- Modify: `Tests/GameTestRunner.cs`, `Tests/GameTestList.cs`, `Tests/GameTestSession.cs`,
  `tools/Run-Tests.ps1`, `projects/ScrapyardUnitTests/GameTestRunnerTests.cs`,
  `docs/Scrapyard-Implementation-Notes.md` (*Running the tests*)
- Create: `Tests/SessionNotes.cs`

**Interfaces:**
- Produces:
  ```csharp
  public static class GameTestList
  {
      public static IList<IGameTest> First();    // today's cases, then those that prepare the second session; the last one saves
      public static IList<IGameTest> Second();   // run after the server was started again on the saved world
  }
  // GameTestRunner(IList<IGameTest> tests, string earlier, bool last)
  //   earlier: the result lines of the first session (its PASS and FAIL lines), kept at the top of the report
  //   last false: the report ends with "NEXT passed=<n> failed=<n>" in place of DONE

  // What a case of the first session notes for the second: a file in the mod's local storage.
  public static class SessionNotes
  {
      public static void Set(string name, string value);   // name without line break or '='; the value may have any character
      public static string Get(string name);               // null: not noted
  }
  ```
- Which session it is, is read from the result file in local storage, before it is
  rewritten: a file that ends with a `NEXT` line means this is the second session, and its
  `PASS` and `FAIL` lines are `earlier`. No file, or any other file: the first.
- The first session saves the world once, in the last case of `First()`, and nowhere else.
  That case is `half-cluster-saved` from task 7 on; until then `session-handover` below.
  A case that needs something in the save prepares it before that case runs.
- The world is saved by `MyAPIGateway.Session.Save()`, which has saved when it returns
  (task 1). The saving case fails if it returns false.

- [ ] **Step 1: Unit tests** in `GameTestRunnerTests`: with `last` false a finished run
  reports `NEXT passed=2 failed=1` and no `DONE`; with `earlier` given its lines come first
  and its counts are added to `DONE`; an empty list with `last` true reports `DONE` at once.
- [ ] **Step 2: Run them.** Expected: FAIL, no such constructor.
- [ ] **Step 3: Implement** the runner's two arguments, `SessionNotes` (one file,
  `ScrapyardTestNotes.txt`, a line `name=value` each with `%0A`, `%0D` and `%25` for line
  breaks and `%`) and the session's choice of list.
- [ ] **Step 4: `Run-Tests.ps1`:** it deletes the notes file with the result file before
  the first start. On a `NEXT` line it ends the server, checks that the world's
  `Sandbox.sbc` is newer than the run's start, and starts the server again without copying
  the world; from then on only a `DONE` line ends the wait. A `NEXT` line with failures
  still runs the second session. The timeout is for both sessions together; the game log's
  "Loading session:" check applies to each start.
- [ ] **Step 5: A first pair of cases,** `session-handover`: the first notes a random
  number with `SessionNotes`, sets it as a world variable of the testing mod's own and
  saves; the second finds the variable equal to the note.
- [ ] **Step 6: Run the suite.** Expected: both sessions' lines in one result,
  `RESULT: passed`. Stop for review; commit.

### Task 3: The cluster table

**Files:**
- Create: `Engine/Tracking/TrackingSettings.cs`, `Engine/Tracking/ClusterRecord.cs`,
  `Engine/Tracking/ClusterTable.cs`, `projects/ScrapyardUnitTests/Tracking/ClusterTableTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public static class TrackingSettings
  {
      public const long EndedClusterMemoryTicks = 216000;
      public const int OwnSplitFrames = 2;
  }

  public sealed class TrackedGrid
  {
      public long EntityId;
      public int Piece;          // the piece's index in its plan
      public int Grid;           // the grid's index in its prefab; -1: a part that came loose
      public string Structure;   // the structure's key
      public bool Ownable;       // it has a block that can have an owner
      public bool Claimed;       // a player owns a block of it; not saved
  }

  public sealed class ClusterRecord
  {
      public long Id;
      public string Theme;       // the theme's key; null for a structure spawned alone
      public string Structure;   // the anchor's structure key
      public int Seed;
      public Vector3D Site;      // as it was given to the planner
      public Vector3D Centre;
      public double Radius;
      public long Spawned;       // the table's tick when the anchor arrived
      public bool Placing;       // its job still runs; not saved
      public bool OnlyUnownable; // no ownable grid was ever added to it
      public List<TrackedGrid> Grids;
  }

  public struct EndedCluster { public Vector3D Centre; public double Radius; public long Ended; }

  public sealed class ClusterTable
  {
      public long Now { get; }
      public long NextId { get; }                    // saved; ids are never given twice in a world
      public IList<ClusterRecord> Live { get; }      // in the order they were opened
      public IList<EndedCluster> Ended { get; }

      public long TakeId();
      public void Tick();                            // Now + 1; drops ended entries older than the memory
      public ClusterRecord Open(long id, ClusterPlan plan);   // Placing; Spawned = Now; OnlyUnownable
      public void Add(long cluster, TrackedGrid grid);        // no such live cluster: nothing
      public void Placed(long cluster);              // Placing off; looked at for its end
      public void Discard(long cluster);             // thrown away while Placing: gone, with no ended entry
      public void Remove(long entityId);             // the grid is gone
      public void Untrack(long entityId);            // the grid split
      public void SetClaimed(long entityId, bool claimed);
      public void SetOwnable(long entityId, bool ownable);    // after a split of the engine's own making
      public ClusterRecord Find(long entityId, out TrackedGrid grid);   // null: not tracked
      public ClusterRecord Cluster(long id);         // null: none live
      public bool Counts(ClusterRecord record);
      public int CountNear(Vector3D point, double radius);   // live clusters that count, and ended entries, by their centres
      // After a load, in one call: drops the grids that are not in the world, sets Claimed
      // on the others, then looks at every cluster for its end.
      public void Loaded(Func<long, bool> inWorld, Func<long, bool> claimed);
      public Action<long> GridDropped;               // an entity id that is no longer tracked, for any reason
      public Action<ClusterRecord> ClusterEnded;     // after its ended entry was made
  }
  ```
- The rules (design §5.1, §5.4, §8):
  - A grid counts when it is ownable and not claimed. In a cluster that is `OnlyUnownable`
    every tracked grid counts.
  - A cluster counts while one of its grids counts.
  - A cluster ends when it is not `Placing` and no grid of it counts. It becomes an ended
    entry with its centre, its radius and `Now`; its grids are dropped; it never comes back.
  - `Remove` and `Untrack` both take the grid out of its record; they differ only in what
    the log says. Either can end the cluster.
  - `OnlyUnownable` is true from `Open` and turns false, for good, when a grid with
    `Ownable` is added or `SetOwnable` gives a grid one. It is never decided from what is
    left: a farm whose truck came and was removed while the farm was placed has ended at
    `Placed`, although fences stand (design §5.1).
  - `Placed` on a cluster with no grid at all ends it.
  - `Discard` is for a cluster whose job never saw its anchor: the record and its grids'
    entries are dropped, `GridDropped` is called for each, `ClusterEnded` is not, and there
    is no ended entry. On a cluster that is not `Placing` it does nothing.

- [ ] **Step 1: Unit tests** in `ClusterTableTests`, each named for its rule:
  - opening sets `Spawned` to `Now` and takes theme key, anchor structure key, seed, site,
    centre and radius from the plan; a plan without a theme gives `Theme` null;
  - a cluster with one ownable and one unownable grid counts; claimed, it has ended, there
    is one ended entry at its centre with `Ended == Now`, and `Find` no longer knows either
    grid; `GridDropped` was called for both and `ClusterEnded` once;
  - two ownable grids: one claimed and unclaimed again counts again; both claimed ends it,
    and unclaiming afterwards changes nothing (Review Focus 5);
  - only unownable grids: `OnlyUnownable` is true after `Placed`, claiming is ignored, it
    ends when the last grid is removed or untracked;
  - a mixed cluster whose ownable grids are all removed ends although unownable ones are
    left;
  - while `Placing`, an anchor that is unownable and alone does not end the cluster; after
    `Placed` with an ownable grid added since, it counts; after `Placed` with none added, it
    is `OnlyUnownable` and counts (Review Focus 1);
  - an ownable grid added and removed while `Placing`, unownable ones left: `OnlyUnownable`
    is false and `Placed` ends the cluster;
  - `SetOwnable(false)` on the only ownable grid of a placed cluster ends it;
    `SetOwnable(true)` on a grid of an `OnlyUnownable` cluster makes it a mixed one;
  - `Placed` with every grid removed meanwhile ends it;
  - `Discard` while `Placing` leaves no record, no ended entry and no tracked grid, and
    `CountNear` at its centre is 0; after `Placed` it changes nothing;
  - `Add`, `Remove`, `Untrack`, `SetClaimed`, `SetOwnable`, `Placed` and `Discard` for an id
    nothing knows do nothing and don't throw (Review Focus 4);
  - an ended entry is gone after `EndedClusterMemoryTicks` + 1 ticks and still there one
    tick earlier;
  - `CountNear` counts a live counting cluster and an ended entry inside the radius, by the
    centre, and neither outside it; a live cluster that does not count yet because it is
    being placed is counted;
  - `Loaded` with a test that knows one of two grids drops the other; with none it ends the
    cluster with `Ended == Now` (Review Focus 2); with both in the world and both claimed
    it ends the cluster too, and with one claimed it does not;
  - `TakeId` never gives a number twice, also after clusters have ended.
- [ ] **Step 2: Run them.** Expected: FAIL, `ClusterTable` not defined.
- [ ] **Step 3: Implement** the three files. A dictionary from entity id to record and grid
  is the index; `Live` is a list. `CountNear` counts a cluster that is `Placing` whether or
  not a grid of it counts.
- [ ] **Step 4: Run the unit tests.** Expected: PASS. Stop for review; commit.

### Task 4: The table as text

**Files:**
- Create: `Engine/Tracking/TableText.cs`, `projects/ScrapyardUnitTests/Tracking/TableTextTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public static class TableText
  {
      public const int Version = 1;
      public static string Write(ClusterTable table);
      // Null with an error: the text is not a table this engine reads. Never throws.
      public static ClusterTable Read(string text, out string error);
  }
  ```
- The format: lines ended by `\n`, fields set apart by `|`, numbers in the invariant
  culture, doubles with `G17`. A key (theme, structure) is written with `%7C` for `|`,
  `%0A` and `%0D` for a line feed and a carriage return, and `%25` for `%`; an absent
  theme is an empty field. The text never holds a carriage return: the game's save turns
  `\r\n` into `\n` (task 1).
  ```
  scrapyard-table|1
  now|<Now>|<NextId>
  cluster|<Id>|<Theme>|<Structure>|<Seed>|<Site x>|<y>|<z>|<Centre x>|<y>|<z>|<Radius>|<Spawned>|<OnlyUnownable 0 or 1>
  grid|<EntityId>|<Piece>|<Grid>|<Structure>|<Ownable 0 or 1>
  ended|<Centre x>|<y>|<z>|<Radius>|<Ended>
  ```
  A `grid` line belongs to the `cluster` line before it. `Placing` and `Claimed` are not
  written; a table that is read has neither set.
- A cluster that is `Placing` when it is written is written like any other, with
  `OnlyUnownable` as it stands then. A reload has no job for it (design §8).
- A line with more fields than this version knows, or a line of an unknown kind, is an
  error: the engine reads its own version only.
- From task 3's review. The table has no way in for saved state yet; this task adds
  `ClusterTable(long now, long nextId, IList<ClusterRecord> records, IList<EndedCluster> ended)`.
  It fills the indexes as `Open` and `Add` do, without their stamps (`Spawned`, `Placing`),
  takes a `nextId` no lower than one above the highest record id, and keeps the ended
  entries in the order of `Ended`, since `Tick` stops at the first young one. A cluster id
  on two `cluster` lines or an entity id on two `grid` lines is an error of the text, found
  by `Read` before the table is made.

- [ ] **Step 1: Unit tests** in `TableTextTests`:
  - a table with two clusters (one without a theme, one with `|`, `%` and a line break in a
    key), five grids and two ended entries reads back equal in every saved field, with
    `Now` and `NextId`;
  - a site of `(1234567.0123456789, -0.1, 1e-9)` reads back bit for bit;
  - the text of a table written under the culture `de-DE` is the same as under the
    invariant one;
  - a cluster written while `Placing` with only an unownable anchor reads back with
    `OnlyUnownable` true and `Placing` false;
  - each of these gives null and an error that names the line number, and does not throw
    (Review Focus 3): an empty string, null, a first line `scrapyard-table|2` (the error
    says the text is from a newer engine), a `grid` line before any `cluster` line, a
    `cluster` line with a field missing, a number written `1,5`, a text cut off in the
    middle of a line, an unknown first field, the same entity id in two `grid` lines.
- [ ] **Step 2: Run them.** Expected: FAIL, `TableText` not defined.
- [ ] **Step 3: Implement.** `Read` builds the table through a constructor of
  `ClusterTable` that takes `Now`, `NextId`, the records and the ended entries, internal to
  the engine's assembly by convention (public, with a comment that only `TableText` calls
  it: the mod has no `InternalsVisibleTo`).
- [ ] **Step 4: Run the unit tests.** Expected: PASS. Stop for review; commit.

### Task 5: The pipeline says which grids came

**Files:**
- Modify: `Engine/Spawning/IPieceFactory.cs`, `Engine/Spawning/SpawnJob.cs`,
  `Game/Spawning/PieceHandle.cs`, `Game/Spawning/PieceFactory.cs`,
  `Game/Spawning/PieceBuilder.cs`, `Game/Spawning/SpawnRunner.cs`,
  `Game/ScrapyardSession.cs`, `projects/ScrapyardUnitTests/Spawning/FakePieceFactory.cs`,
  `SpawnJobTests.cs`, `Tests/GameTestList.cs`, and every case that makes a runner or a
  factory of its own (`Tests/Cases/PiecesStandTest.cs`, and what the build names)
- Create: `Game/Tracking/ClusterTracker.cs`, `Tests/Cases/TrackingTest.cs`,
  `Tests/Cases/ClaimTest.cs`, `Tests/Cases/SplitTest.cs`

**Interfaces:**
- Consumes: `ClusterTable` (task 3).
- Produces:
  ```csharp
  // Engine/Spawning
  public struct PieceTag { public long Cluster; public int Piece; }
  public interface IPieceFactory { IPieceHandle Start(PlannedPiece piece, long owner, PieceTag tag); }
  // SpawnJob(ClusterPlan plan, long owner, IPieceFactory factory, long cluster); public long Cluster { get; }

  // Game/Tracking
  public sealed class ClusterTracker
  {
      // isPlayer: whether an identity belongs to a player. The session gives
      // id => MyAPIGateway.Players.TryGetSteamId(id) != 0.
      public ClusterTracker(ClusterTable table, Func<long, bool> isPlayer);
      public ClusterTable Table { get; }
      public void Expect(long cluster, ClusterPlan plan);   // a job was made
      // The piece's grids are in the world. grids[i] is null where a grid of the prefab was left out.
      // ownSplits[i]: the grid spawned with fewer blocks than its prefab has.
      public void Arrived(PieceTag tag, PlannedPiece piece, IMyCubeGrid[] grids, bool[] ownSplits);
      // Its job has ended, however. anchorSeen: a step of the job saw the anchor in the world.
      public void Ended(long cluster, bool anchorSeen);
      public void Update();                                 // once per tick, before the runner
      public void Unload();                                 // no event changes the table afterwards
  }
  // PieceFactory(PrefabLoader loader, PlaceholderPool placeholders, ClusterTracker tracker)
  // SpawnRunner(PieceFactory factory, ClusterTracker tracker)
  // SpawnRunner(PieceFactory factory, IPieceFactory starts, ClusterTracker tracker)
  //   factory is updated each tick; starts is what the jobs start their pieces through
  //   (a case wraps the real one). The tracker is never null: a case gives one of its own.
  ```
- `PieceBuilder.Finish` goes: nothing is written into a builder on this route.
- `PieceHandle` gets the tag and the tracker from the factory and calls `Arrived` in its
  own `Arrived`, for a piece that goes on to `InWorld` only, before
  `DetectDisconnectsAfterFrame`. Its array is by the prefab's grid index (`BuiltPiece` gets
  `int[] PrefabIndex`, one for each of `Grids`).
- `ClusterTracker.Arrived` opens the record when the tag's piece is 0 and none is open,
  from the plan `Expect` gave it; an arrival for a cluster it expects nothing of (cancelled,
  unloaded) is ignored. `Ended` forgets the plan and calls the table's `Placed`, or its
  `Discard` when the anchor was not seen: `SpawnJob.Cancel` closes an anchor that arrived
  since the job's last step, and its record must not become an ended entry.
- `Arrived` runs inside the game's completion of `SpawnPrefab`, and the three handlers are
  called by the game: each catches everything and logs `Scrapyard: error: <what> failed:
  <exception>`. (The runner's own guards are task 6.)
- Per tracked grid the tracker subscribes to `OnMarkForClose` (table `Remove`),
  `OnGridSplit` and `OnBlockOwnershipChanged`, and unsubscribes when the table calls
  `GridDropped`. The ownership handler adds the entity id to a set under a lock; `Update`
  takes the set and asks each grid still tracked for its `SmallOwners`. A new grid is asked
  once in the `Update` after it arrived.
- A split: when the original is tracked, has `ownSplits` set and arrived no more than
  `OwnSplitFrames` updates ago, the part is added to its record with `Grid` -1, and both
  the part and the original get their `Ownable` anew, by whether the grid has a block with
  an owner (`SmallOwners` not empty: the spawn gave every ownable block one). Both lists
  are current inside the handler (task 1). Otherwise the original is untracked.
  The part is added first, with its `Ownable` set, and the original's `SetOwnable` comes
  after: the table looks for the cluster's end in each call, and a placed cluster whose
  ownable blocks all went to the part would end between the two the other way round
  (task 3's review).
- A merge needs no handler: the survivor raises the ownership event and the merged grid
  closes (task 1).
- `Update` also calls the table's `Tick`.
- The cases of this task work on a table, a tracker and a runner of their own, over the
  session's loader and placeholders, so their counts are theirs alone.

- [ ] **Step 1: Unit tests** in `SpawnJobTests`: every `Start` of a job made with cluster 7
  gets the tag `(7, i)` with `i` the piece's index in the plan; `Cluster` is 7. Extend
  `FakePieceFactory` to record the tags.
- [ ] **Step 2: Run them.** Expected: FAIL to compile.
- [ ] **Step 3: Implement** the engine's part, then the tracker, the handle's report and
  the runner: `Spawn` takes an id from the table, calls `Expect`, makes the job; when a job
  leaves the runner, for whatever reason, it calls `Ended` with whether the anchor's
  outcome is `Added`. The session makes the table and the tracker before the runner,
  updates the tracker before the runner, and unloads it **before** the runner, so the grids
  the runner's cancelled jobs close change no table. `ScrapyardSession.Tracking` is the
  tracker, null on a client.
- [ ] **Step 4: In-game case `clusters-tracked`** (`TrackingTest`): spawn the example Farm
  with a seed of `ClustersStandTest`. When the job has ended: the table has one live
  record with the theme's key, the seed and the site as given; it has one grid for each grid
  of each added piece, with the right piece, prefab index and structure (compare with the
  plan and the pieces' measures); the anchor's record existed in the tick the anchor's
  outcome turned `Added` and was `Placing` then; `Find` of each live grid's entity id gives
  the record. Then close every grid but one ownable: the record is still live. Close that
  one: the record has ended in the tick after, the table has one ended entry at the
  cluster's centre, and `CountNear` at the centre is 1.
- [ ] **Step 5: In-game case `cluster-claimed`** (`ClaimTest`): the case's tracker has an
  `isPlayer` of the session's kind (`TryGetSteamId`), and the case takes the test world's
  one player identity: the first of `GetAllIdentites` whose Steam id is not 0. Spawn the example's truck alone. Change one block's owner to that
  identity with `MyCubeBlock.ChangeOwner`. After the next update the grid is `Claimed`
  and the cluster has ended. Then a hand-built plan of two trucks, anchor and one more
  piece: one truck claimed, the cluster lives and counts; the block set back to the
  founder, the truck counts again; both claimed, the cluster has ended, and setting a block
  back changes nothing.
- [ ] **Step 6: In-game case `split-parts`** (`SplitTest`): spawn the split structure of
  task 1 through the runner. Within `OwnSplitFrames` updates of the arrival the record has
  two grids of piece 0: the original with `Ownable` false, and `B` with `Grid` -1 and
  `Ownable` true; both entity ids are in the world, the cluster is not `OnlyUnownable` and
  counts. Then raze the joint between `A1` and `A2` (`IMyCubeGrid.RazeBlock`): the original
  is no longer tracked, `A2` never was, `B` still is, and the cluster lives. Raze a block
  of the untracked original that cuts it once more: nothing changes and nothing is logged
  as an error.
- [ ] **Step 7: Review Focus 4** in `clusters-tracked`:
  - cancel a job in the tick after its anchor's `Start` and let the grids arrive; they are
    closed, and the table has no record and no ended entry;
  - cancel a job in the update in which its anchor arrived, before the runner's step has
    seen it (the case cancels from a session component's update that runs between the
    game's callbacks and the runner, or calls `SpawnJob.Cancel` right after its own call of
    the tracker's `Update`): the grids are closed, and the table has no record and no ended
    entry;
  - change a block's owner on a tracked grid and close the grid in the same tick: the next
    update throws nothing, and the grid is gone from the record;
  - unload a tracker with a live record and close its grids afterwards: the table is
    unchanged and the game log has no error.
- [ ] **Step 8: Run the suite.** Expected: `RESULT: passed`. Stop for review; commit.

### Task 6: Nothing throws into the game's update

**Files:**
- Modify: `Game/Spawning/SpawnRunner.cs`, `Game/ScrapyardSession.cs`,
  `Tests/Cases/TrackingTest.cs`

**Interfaces:**
- Produces, for the cases and for phase 8:
  ```csharp
  // SpawnRunner: the planet's overload calls this one with a PlanetTerrain.
  public void PlanAndSpawn(RolledCluster rolled, ITerrain terrain, Vector3D site, long owner, Action<ClusterPlan, SpawnJob, string> done);
  // SpawnRunner(PieceFactory factory, IPieceFactory starts, ClusterTracker tracker, Action<string> log)
  //   log: where the runner writes its lines, each whole, with the "Scrapyard: " prefix.
  //   The two constructors of task 5 give the game log.
  ```
- Since task 5 the run fails on any `Scrapyard: error:` line in the game log, and a case
  can't read that log. So the runner writes every line of its own through the `log` it was
  given: the session's runner into the game log, a case's runner into a list of the case,
  where the case asserts the error line it provoked. The game log stays free of error
  lines in a passing run.

- [ ] **Step 1: In-game steps in `clusters-tracked`,** with the case's own runner:
  - a `done` that throws: the runner's log has one `Scrapyard: error:` line with the
    exception, a second job that ended in the same update had its `done` called, and the
    throwing job's cluster is live in the table;
  - a `PlanAndSpawn` over an `ITerrain` of the case that throws from its third call: `done`
    is called once with neither plan nor job and a reason that starts with `planning failed
    unexpectedly: InvalidOperationException:`, and the plans given after it still run;
  - a spawn job whose `starts` factory (the three-argument constructor of task 5) throws
    for the second piece: the job is `Failed`, its `done` was called with it, the anchor is
    in the world and tracked, and the record is no longer `Placing`.
  Each of the three steps asserts its one error line in the runner's log, of the form of
  step 3, and that the runner logged no other error.
- [ ] **Step 2: Run the suite.** Expected: `clusters-tracked` fails at the first of the
  three steps with the exception the step provoked.
- [ ] **Step 3: Implement** the three guards in `SpawnRunner`, each with a log line of the
  form `Scrapyard: error: <what> failed: <exception>`. A spawn job whose step threw is
  cancelled, and leaves the runner like any ended job: the tracker's `Ended`, its failures
  in the log, its `done`. The session's calls of the tracker's and the runner's `Update`
  catch and log the same way, each for itself, so one that throws does not stop the other.
- [ ] **Step 4: Run the suite.** Expected: `RESULT: passed`. Stop for review; commit.

### Task 7: Saved with the world

**Files:**
- Modify: `Game/Tracking/ClusterTracker.cs`, `Game/ScrapyardSession.cs`,
  `Tests/GameTestList.cs`
- Create: `Tests/Cases/SaveReloadTest.cs`, `Tests/Cases/HalfClusterTest.cs`

**Interfaces:**
- Consumes: `TableText` (task 4), the two sessions and `SessionNotes` (task 2).
- Produces:
  ```csharp
  // ClusterTracker
  public const string Variable = "Scrapyard.Table";
  public const string UnreadVariable = "Scrapyard.Table.Unread";
  public string Text();                       // what SaveData stores under Variable
  // The table of a saved text, with what is not in the world dropped and the claims set.
  // text null: a world the engine was never saved in; an empty table and no message.
  // unread: the text when it could not be read, else null. Never throws.
  public static ClusterTable Load(string text, Func<long, bool> inWorld, Func<long, bool> claimed, Action<string> log, out string unread);
  ```
- The session:
  - `BeforeStart()` no longer returns early after the owner check. It reads `Variable`,
    makes the table with `Load`, then the tracker over it (which subscribes to every grid
    the table knows), then the runner and the commands. `LoadData()` keeps the loader, the
    content, the placeholders and the warnings. Nothing uses `Spawns` or `Commands` before
    the first update.
  - `inWorld`: `MyAPIGateway.Entities.GetEntityById` gives a cube grid that is not marked
    for close. `claimed`: a `SmallOwners` entry of that grid is a player.
  - `SaveData()` sets `Variable` to `Tracking.Text()`, and `UnreadVariable` to the unread
    text if this session's `Load` gave one. It sets nothing else and nothing at any other
    time. It catches and logs (scope call above).
- `Load` on a text `TableText` can't read logs `Scrapyard: error: the saved cluster table
  can't be read (<error>); <length> characters, starting '<first 200>'. The engine starts
  with no clusters; the old text is kept in the world as Scrapyard.Table.Unread`.
- From task 3's review:
  - `Load` runs the table's `Loaded` with no handler set, as the tracker does not exist
    yet. Nothing hears of the clusters that end at load; whatever phase 10 hangs on a
    cluster's end has to know that.
  - `inWorld` and `claimed` are game calls. If one throws inside `Loaded`, `Load` catches
    it and gives what an unreadable text gives: an empty table, the error logged, the text
    kept as unread.
  - `Live` is the table's own list. The tracker goes over a copy where a cluster may end
    meanwhile (subscribing at load, `/sy clusters`).
- The cases here need the session's own table, since that is what the session saves. They
  assert by cluster id and never by a count.

- [ ] **Step 1: In-game case `table-saved`, first session** (`SaveReloadTest`), through
  `ScrapyardSession.Spawns`:
  - spawn the Farm at a fixed seed and site and let it finish; note its cluster id, its
    record as `TableText` writes it, and its grids' entity ids;
  - spawn a truck alone, wait for it and close its grids; note its id and centre;
  - Review Focus 2: put a record of the case's own making into the session's table
    (`Open`, `Add` with an entity id no entity has, `Placed`); note its id and centre;
  - note the table's `Now`.
  The case passes without saving; the last case of the session saves.
- [ ] **Step 2: Second session:**
  - the table has a live record with the Farm's id, equal in every saved field to the
    note; all its grids are in the world and tracked: closing one of them now takes it out
    of the record;
  - no live record has the truck's id, and an ended entry lies at its centre;
  - Review Focus 2: no live record has the made-up record's id, and an ended entry lies at
    its centre whose `Ended` is the noted `Now` or at most the save's ticks later, not the
    second session's later ticks;
  - `Now` is at least the note and counts on; `TakeId` gives a number above every noted id;
  - closing the Farm's remaining grids ends it.
- [ ] **Step 3: In-game case `half-cluster-saved`** (`HalfClusterTest`), Review Focus 1.
  It is the **last** case of `First()` and makes the session's one save. A hand-built plan:
  the anchor a piece of one unownable grid (the example's fence panel, or what the example
  has of that kind), one truck pinned or scattered by it. The case spawns it through
  `ScrapyardSession.Spawns` and calls `MyAPIGateway.Session.Save()` in the first of its
  updates in which the table has the record, before the truck is in the world (it checks
  that the truck's outcome is not `Added`, and fails if it is). It notes the cluster id and
  the anchor's entity id, and passes when the save is done; the job may run on, the server
  is ended.
  Second session: the record with that id is live, not `Placing`, `OnlyUnownable`, counts,
  and has the anchor's grid alone; the truck's grids, if the save caught them on their way,
  are not in the record; nothing is added to it in 300 ticks. The case then closes the
  anchor and whatever else stands at the site.
- [ ] **Step 4: Review Focus 3,** in `table-saved`'s second session: `ClusterTracker.Load`
  with the noted Farm text cut in half gives an empty table, one error line through `log`,
  and the cut text in `unread`; with null it gives an empty table, no line and no `unread`.
  The case sets no variable.
- [ ] **Step 5: Run the suite.** Expected: FAIL in the second session, nothing is saved.
- [ ] **Step 6: Implement** `Text`, `Load`, the session's `SaveData` and the move to
  `BeforeStart`.
- [ ] **Step 7: Run the suite.** Expected: `RESULT: passed`. Stop for review; commit.

### Task 8: The two commands

**Files:**
- Modify: `Engine/Commands/AdminCommand.cs`, `Game/Commands/CommandServer.cs`,
  `Game/ScrapyardSession.cs`, `projects/ScrapyardUnitTests/Commands/AdminCommandTests.cs`,
  `Tests/Cases/CommandsTest.cs`

**Interfaces:**
- Produces: `CommandKind.Clusters` and `CommandKind.Repeat`; `AdminCommand.Cluster`
  (`long?`, the id for repeat) and `AdminCommand.Within` (`double?`, metres, for clusters).
  `CommandServer` takes the tracker as a further constructor argument.
- Syntax and replies:
  - `/sy clusters [within <metres>]`: the live records whose centre is within the distance
    of the admin (default 10000), nearest first, at most 10, one line each:
    `cluster <id>: <theme or structure id> (<mod>), seed <n>, <grids> grids, <c> counting,
    <distance> m <bearing as N, NE, …>`, with `, being placed` where it applies (`<c>` is
    how many of its grids count: the hand-run reads a claim and its end from it); then one line
    `<n> live, <m> ended within <distance> m`. From the server itself or a test, which has
    no place: every live record, without distance and bearing, and the totals.
  - `/sy repeat <cluster id> [at <x> <y> <z>]`: plans the record's theme (or structure)
    with its seed, at its site or at the place given, and replies as `/sy theme` does. An
    id no live record has: `no live cluster has the id <n>. /sy clusters lists them; a
    cluster that has ended can only be repeated from the seed and place in the server's
    log`. A record whose theme or structure the content no longer has: the lookup's own
    error. At the record's own site with the cluster still standing the admin gets what
    they ask for: the new cluster comes into the old.
  - `/sy help` gets a line for each.

- [ ] **Step 1: Unit tests** in `AdminCommandTests`: `clusters`, `clusters within 500`,
  `repeat 12`, `repeat 12 at 1 2 3` parse to their fields; `repeat` without a number,
  `repeat x`, `repeat -1`, `clusters within -5`, `clusters within x` and `repeat 12 seed 4`
  each give an error that says what is expected; the help text names both.
- [ ] **Step 2: Run them.** Expected: FAIL.
- [ ] **Step 3: Implement** the parsing and the two branches of `CommandServer.Run`.
- [ ] **Step 4: In-game steps in `commands-spawn`,** whose `CommandServer` gets a table, a
  tracker and a runner of the case's own: after `/sy structure` of the truck at a place,
  `/sy clusters` names one cluster with the truck's id and its seed, and `1 live, 0 ended`;
  `/sy repeat <that id> at <another place>` spawns a second truck whose record has the same
  seed and structure and the other site, and whose grids stand as the first's do relative
  to their sites (the heading is the seed's); `/sy repeat 999999` gives the "no live
  cluster" line.
- [ ] **Step 5: By hand, with Hendrik** (a client is needed; moved here from task 1). On
  the dev server or in single-player, with `/sy clusters` to see each outcome: a player
  takes over one block of a spawned grid (it no longer counts) and grinds the block off
  again (it counts again); a player cuts a spawned grid in two (the original is no longer
  tracked); an admin copies and pastes a spawned grid (the copy is not in the record);
  the world is saved and loaded again (the list is the same); in single-player, Save As to
  a new name and load that (the list is the same); in single-player, with clusters in the
  world, exit to the menu and start a new world with the mod (the list is empty and its
  first cluster has the id 1: the game keeps the mods' variables from one world to the
  next within a process, and the engine takes its own out when it unloads, task 7); then
  load the first world again (its list is as it was saved). What is found goes into the
  notes.
- [ ] **Step 6: Run the suite.** Expected: `RESULT: passed`. Stop for review; commit.
- [ ] **Step 7: Places that need no typing** (from the hand-run, 2026-12-11: it passed in
  every step, and typing coordinates for a repeat was a nuisance).
  - `at` takes a GPS entry as the game copies it to the clipboard
    (`GPS:<name>:<x>:<y>:<z>:` and what the game puts after it), in place of the three
    numbers, in all three commands that take a place. The name may hold spaces. What the
    game itself reads as such an entry is the measure (read it in the decompiled game).
  - `here` in place of `at …`: a few metres ahead of the one who typed, as `/sy theme`
    and `/sy structure` place a cluster when no place is given. `/sy repeat <id> here` is
    what it is for; the other two take the word as well, where it says what they do anyway.
    `here` and `at` together is an error. From the server itself, which has no place,
    `here` gets the reply the other two commands give without a place.
  - Unit tests for the parsing first; an in-game step in `commands-spawn` for a repeat
    given a GPS entry; the help lines and the notes follow.

### Task 9: Documents

**Files:**
- Modify: `docs/Scrapyard-Reimplementation-Design.md` (§5.1 step 2, §5.4, §6.1 step 5, §6.2,
  §7 step 1, §8, §9 with the measure command's "names its structure in its marker", §12,
  §13 "Cleanup", §13a where it names markers, §14 "grids get the normal marker"),
  `docs/Scrapyard-Implementation-Notes.md`, `docs/plans/2026-12-09-roadmap.md`
- Create: `docs/plans/<date>-phase-7-handoff.md`

- [ ] **Step 1: The design as built.** §8 becomes "Cluster records": the table, what a grid's
  entry holds, where it is saved and why not in a file, the engine's clock, what happens to
  a table that can't be read, and why there is no marker. The other sections lose the
  marker where they name it: the measure command finds a spawned piece's structure and its
  reference grid through `ClusterTable.Find`; a deferred site's id goes into the record.
  §13 "Cleanup" says what an external cleanup has to go by: the owner faction on the grid;
  the engine's variable and its format, which is as old as the last save; and that a live
  answer needs the public API of §13. §9 gets the two commands.
- [ ] **Step 2: The notes:** what the tasks found beyond the spike, each marked as read or
  as run; the corrections (the world storage path, `GameDateTime`).
- [ ] **Step 3: The roadmap:** phase 7 done; the points of *Found in phase 6* that this
  phase closed are struck with what was built; a list *Found in phase 7* with its phases,
  among them the footprint clearance from ended entries (phase 8) and the record's fields
  for loot and signal (phases 9, 10).
- [ ] **Step 4: The handoff** for phase 8, as phase 6's was written: what stands, the code
  to build on with its contracts, the decisions, where the game bites, what is open.
- [ ] **Step 5: Run the suite.** Expected: `RESULT: passed`. Stop for review; commit.
