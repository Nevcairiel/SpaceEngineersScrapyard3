# Mod scripts

What a mod's script may use, how the game runs it, and which clocks it can read. Unless a point says otherwise, the
version of the game wasn't noted. Where 1.211.019 is named, the point was read again in that version.

- [What a script may use](#what-a-script-may-use)
- [The language version](#the-language-version)
- [Script assemblies](#script-assemblies)
- [File and XML calls](#file-and-xml-calls)
- [Iterators](#iterators)
- [Work on other threads](#work-on-other-threads)
- [The order of a frame](#the-order-of-a-frame)
- [When nothing runs](#when-nothing-runs)
- [Clocks](#clocks)
- [The clipboard](#the-clipboard)
- [How the reference mods use threads](#how-the-reference-mods-use-threads)

## What a script may use

- The game compiles a mod's scripts itself and checks them against its whitelist (`MySpaceGameDefaultIlChecker`). There
  is no reflection, no file access outside the ModAPI, and no thread except through `MyAPIGateway.Parallel`.
- The build checks the same with an analyzer. It reports what is not on the whitelist as `MDK01`.
- `MyAPIGateway.Multiplayer.IsServer` tells whether this is the server. It is true in single-player and on a local host.

These passed both the build's analyzer and the game's compiler, and were called in a game:

- `MySafeZone`, `MySafeZoneShape`, `MySafeZoneAccess`, `MyObjectBuilder_SafeZone`
- `MySessionComponentSafeZones` with `SafeZones`, `GetSafeZonesInAABB`, `CrateSafeZone` (the game's spelling) and
  `DeleteSafeZone_Implementation`
- `MyGamePruningStructure` with `GetClosestPlanet` and `GetAllTopMostEntitiesInSphere`, and `MyEntityQueryType`
- `MyGravityProviderComponent` with `GravityLimit` and `IsPositionInRange`
- `MyOrientedBoundingBoxD`, `System.Diagnostics.Stopwatch` and `MemberwiseClone` (`StructureDef` makes the definition of
  a pose with it)

These are not allowed:

- `MyGravityProviderSystem`, `MySession`, `MyPlanetEnvironmentComponent` and `System.GC` (refused by the analyzer). So a
  mod can't count the runs of the garbage collector.
- `MyPlanetSurfacePlacement` (read in the whitelist's code, not built).
- `VRage.MyEntityIdentifier`. So a mod can't make an entity synchronously on a worker of its own. What may be used for
  making grids is in the notes on [grids](../Scrapyard-Implementation-Notes.md).
- `XmlSerializer`, `XmlReader` and `XDocument`, see [File and XML calls](#file-and-xml-calls).

## The language version

- **The game's compiler is held to C# 6** (read in 1.211.019: `MyScriptCompiler` makes its options with
  `LanguageVersion.CSharp6`). It is itself a newer compiler: `Microsoft.CodeAnalysis.CSharp.dll` 2.9 knows the language
  up to 7.3.
- **The version decides what a mod may write.** It may not write `in` or `ref readonly` members of its own, `out var`,
  tuples, pattern matching or local functions.
- **It doesn't decide what a mod may call.** A member of the game that was written with a newer feature can be used, as
  long as the call needs no newer syntax. An argument for an `in` parameter is passed without a word, and a `ref`
  property is read like any other.
- That was tried with two members. Both compiled in the build and in the game with version 6, and ran:
  `GetWorldGravityNormalized(point)`, which has an `in` parameter, gave the unit vector towards the planet's centre.
  `PositionComp.WorldMatrixRef`, a `ref` property, gave the planet's matrix. No other such member was tried.

## Script assemblies

- **One assembly for each folder.** `MyScriptManager.LoadScripts` compiles each first-level folder under `Data\Scripts`
  as an assembly of its own, and warns about `.cs` files directly in `Scripts` (read). All scripts of a mod that share
  internals must be under one such folder.
- The assembly is called `<mod>_<script folder>`: `ScrapyardCore_Scrapyard` for the core and
  `ScrapyardTests_ScrapyardTests` for the testing mod (seen in a game). For a mod from the Workshop the first part is
  its number, as in `3856055120.sbm_Scrapyard`.
- The folder for files that a mod writes has the same name. `WriteFileInLocalStorage` puts it under
  `%AppData%\SpaceEngineers\Storage`, on a server under `<instance>\Storage` (seen). Files of a world are in the notes
  on [tracking](../Scrapyard-Implementation-Notes.md).
- The script loader follows a directory junction inside `Data\Scripts` (seen in a game). The testing mod links the
  core's source this way, and the game compiles both into one assembly.

## File and XML calls

Read in the source (`Sandbox.ModAPI.MyAPIUtilities`).

- `ReadFileInModLocation` and `FileExistsInModLocation` refuse any path that leaves the mod's folder (`..\`), not only
  `Data\Scripts`. The first throws `FileNotFoundException`, the second gives `false`. A path with an invalid character
  is treated the same.
- `SerializeFromXML<T>` returns `default(T)` for an empty text and doesn't throw. So check for an empty file first.
- `XmlSerializer`, `XmlReader` and `XDocument` are not on the whitelist. That is why the content is read with the game's
  `SerializeFromXML`, and unknown names are found by our own scan of the text (`UnknownNameScan`). Hendrik decided this
  against writing an XML reader of our own.

## Iterators

An iterator is a method or property getter with `yield`. The game rewrites a mod's scripts to measure them, and an
iterator can upset its counters.

- **How it counts** (read in 1.211.019: `PerfCountingRewriter`, `ModPerfCounter`). Every body gets a call that counts it
  as entered, and one in a `finally` that counts it as left. In a method, each `yield return` counts as leaving, and
  going on after it as entering again.
- **Never dispose an own enumerator that waits at a `yield` in a method.** Disposing runs the `finally`, which counts
  one leaving too many. The counters of the game's profiler and of its watchdog for mods are then wrong. So:
  - Drop such an enumerator, don't dispose it. `PlanJob` and the in-game cases do that when they are ended early.
  - Never leave a `foreach` over an own iterator method early, by `break`, `return` or an exception of the loop's body.
    `foreach` disposes.
- **An iterator that waits from one tick to the next has to be a method.** In a property the game doesn't count the
  `yield`, so the property counts as entered for as long as its enumerator waits.
- **Small iterators in properties do no harm** when they are read within one call, also when the loop is left early: the
  `finally` then makes up for the one entering. The command catalogue, the settings catalogue and the content schema
  have such properties (`CommandCatalogue.All`, `SettingsCatalogue.All`, `ContentSchema.All`). Don't keep an enumerator
  of one.
- **An exception thrown inside an own iterator and caught by its caller is fine.** The planner's work was made to throw
  from its terrain. It left nothing in the game's log, and the plans after it ran (tested). The enumerator is dropped,
  not disposed.

## Work on other threads

- **`MyAPIGateway.Parallel` is only for pure work on data,** such as copying and processing the builders of a prefab.
  Never use it for the state of the game, voxel queries or `GenerateContent`.
- **Start tasks from the update thread.** With `Parallel.Start(action, completion)` the completion runs on the thread
  that started the task, when that thread next runs its callbacks. The update thread runs them at the start of
  `MySession.Update`, before the session components.
- **The action has to catch for itself.** The game only logs an exception in it. The completion still runs and isn't
  told. `PieceHandle` catches in its action and leaves the reason for its completion.
- **A completion has to catch for itself too.** An exception out of a completion of `Parallel.Start`, or out of the
  callback of `SpawnPrefab`, ends the server, as `Parallel.RunCallbacks` has no handler around it. See the notes on
  [grids](../Scrapyard-Implementation-Notes.md).
- **At the end of a session** the game waits for tasks of `Start` and runs their completions before the mods'
  `UnloadData`. It doesn't wait for work of `StartBackground`, which can outlive the session.

## The order of a frame

1. `Parallel.RunCallbacks`. Grids from `SpawnPrefab` arrive here, so before the engine's update of the same frame.
2. `UpdateBeforeSimulation` of every session component.
3. The simulation.
4. `UpdateAfterSimulation` of every session component.

- Within a phase the components run by priority. `MySector`, which updates the entities, has 800. A mod's component has
  1000 by default, so the engine's update comes after that of the entities in the same phase.
- Components of the same priority run in the order of the full name of their type, ordinal (read,
  `MySession.ComponentComparer`). So `Scrapyard.Game.ScrapyardSession` runs before `Scrapyard.Tests.GameTestSession`.
- The first update before simulation came about ten seconds after `LoadData`, when the world had finished loading (seen
  on a client).
- **The chat, the network and the input of the GUI are handled in the game's update too.** `MySandboxGame` processes
  network traffic and GUI input there, and `MyAPIUtilities` calls the handler of a chat message directly. So a chat
  command may read the world and the camera at once (read in 1.211.019).
- What the engine does within its own update, and in which order, is in
  [the notes on the director](../Scrapyard-Implementation-Notes.md).

## When nothing runs

- **An empty dedicated server can stand still.** With `PauseGameWhenEmpty` on and no client, the whole update of the
  session is skipped: no component, no callback, no clock. It is off by default. A mod reads it from
  `MyAPIGateway.Utilities.ConfigDedicated.PauseGameWhenEmpty`.
- **In a paused single-player game** the components are not updated, but callbacks still run. A multiplayer server can't
  be paused.
- **`HandleInput` goes on during a pause.** It runs before the game notices the pause (read in `MySession.CheckUpdate`,
  recorded with a probe). So input taken there can be acted on much later.
- **`UpdatingStopped` tells of the pause,** but only a session component that is registered for
  `MyUpdateOrder.AfterSimulation` gets the call. That is why `ScrapyardSession` names that order, though it does no work
  there. `UpdatingStopped` drops the input taken so far, and the authoring tool then needs a fresh press.

## Clocks

- **Of the session only.** `IMySession.GameplayFrameCounter` and `ElapsedPlayTime` start at 0 in every session and are
  not saved.
- **Saved with the world.** `MySession.ElapsedGameTime`, which a mod reads as `IMySession.GameDateTime` (2081-01-01 plus
  that time). It advances on simulated frames only.
- **All of them advance by a fixed 16 ms for each update,** not 16.67, whatever the real time was (read).
- **`GameDateTime` can jump back** (read). Every mod can set it. The admin menu's slider for the time of day sets the
  clock to its value when the slider was first used in this session, plus the slider's minutes
  (`MyTimeOfDayHelper.UpdateTimeOfDayServer`). When it is moved again later, that sets the clock back. The sun follows
  this clock. MES times everything it saves by it and accepts the jumps.
- **So the engine counts its own updates,** and saves the count with its table of clusters. The game's own spawners do
  the same for what they save. See [the notes on tracking](../Scrapyard-Implementation-Notes.md) and
  [the design](../Scrapyard-Reimplementation-Design.md#54-ended-cluster-memory).
- A session component that is updated before the simulation was updated once for each frame of `GameplayFrameCounter`,
  150 times in 150 frames (tested).

## The clipboard

- **A normal return proves nothing** (read in `VRage.Platform.Windows.Forms.MyClipboardHelper.SetClipboard`). The game
  clears the clipboard and sets the text on a thread of its own. It tries up to ten times, swallows each
  `ExternalException`, and waits for that thread. When another program holds the clipboard, the call returns as if it
  had worked. The old content can be gone by then. Only a paste shows the result.

## How the reference mods use threads

- LiteNPCSpawner locks its list of requests and loads prefab files on a background task, one at a time.
- MES searches for a place with `MyAPIGateway.Parallel.Start`.
- Both ask for the planet's surface off the game thread. We don't.
- A worker of this kind has to stop when the session unloads, and its queue has to be cleared. LiteNPCSpawner has the
  flag `sessionRunning` for it.
