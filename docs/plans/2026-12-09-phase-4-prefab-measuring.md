# Phase 4: Prefab Measuring Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Every structure in the registry knows the shape of its prefab as it will spawn: piece
frame, footprint box, pivot, static and small grids, block counts, grids with ownable blocks.
Every validation rule that needs prefab or game data is checked, and each has a unit test. The
example mods ship their prefabs, and each one is measured in the game against a recorded,
reviewed result.

**Architecture:** The engine never sees a game type. A thin game adapter copies what the
measuring needs out of a prefab's object builders into plain data (`PrefabData`), behind the
interface `IGameData`. Pure engine code measures that data and runs the checks; unit tests feed
it hand-built fake prefabs. The measuring is a step of the validator, after the check of loot
and processing sets, so that a structure is measured with its final processing rules and one
whose prefab is unusable goes through the same cascade as any other mistake.

**Tech Stack:** C# 6; `VRageMath` (`MatrixD`, `BoundingBox`, `Vector3I`, `Base6Directions`);
xUnit on net48; in the adapter `MyDefinitionManager`, `MyPrefabDefinition`,
`MyObjectBuilder_CubeGrid` and block builders, `MyCubeBlockDefinition`, `MyComponentStack`.

**Spec:** `docs/Scrapyard-Reimplementation-Design.md` §4.1 (validation lists), §4.2
(*Structure*, *Piece frame*, *Ground height*), §6.1 (*Prefab loading*), §6.2. Notes:
`docs/Scrapyard-Implementation-Notes.md`, *Piece frame, footprint and ground height*,
*Creating grids*, *Gotchas*. Roadmap: `docs/plans/2026-12-09-roadmap.md`.

## Global Constraints

- Mod script code is C# 6 and must pass the MDK whitelist analyzer (no warnings in the build).
- Everything under `Scrapyard/Engine` imports only `System…`, `VRageMath…` and
  `Scrapyard.Engine…` (checked by `EngineIsPureTests`). Game calls live in `Scrapyard/Game`.
- No own wrappers for what .NET or the game provides.
- Files are written with LF line endings and follow `.editorconfig`. The two
  `tests/worlds/SYTest/*.sbc` files and the copied prefab files keep the line endings they have.
- Nothing is measured in the frame a prefab was saved in; `MyPrefabDefinition.BoundingBox` and
  `BoundingSphere` are not used (notes, *Prefabs are saved tilted*).
- Messages follow phase 3: mod, file, kind and id, the setting that is wrong, what was expected.
  Warnings never disable anything.
- Each task stops for Hendrik's review. Commit only after approval, on `master`, without
  attribution lines.
- Verification for every task: `powershell -File tools\Run-Tests.ps1` ends with
  `RESULT: passed`. Unit tests only: `dotnet test Scrapyard.sln`.

## What is already known

Verified in the decompiled game code (files in the session scratchpad, `phase4-api`).

- **Prefabs.** `MyDefinitionManager.Static.GetPrefabDefinition(name)` returns null for an
  unknown name. `CubeGrids` parses the prefab's file on the calling thread at first access,
  without a lock; `Unload()` is public and clears it. A file that fails to load throws
  (`NullReferenceException`); a prefab without grids returns null from `CubeGrids`.
- **Whitelist.** Allowed for mods: namespace `Sandbox.Definitions` (definition manager, prefab,
  cube block, ship controller and container type definitions), `VRage.Game` and
  `Sandbox.Common.ObjectBuilders` (grid and block builders), `VRage.ObjectBuilders`
  (`MyObjectBuilderType`), `Sandbox.Game.Entities` (`MyComponentStack`), `VRageMath`.
  **Not allowed:** `Sandbox.MyCubeGridExtensions.CalculateBoundingBox`. Its maths is redone in
  the engine (task 3).
- **A grid's box** (that method): per block with a definition, in grid-local metres,
  `min = Min * cell - cell / 2`, `max = min + Abs(TransformNormal(Size * cell, orientation))`;
  cell is 2.5 m (large) or 0.5 m (small).
- **The block that orients a spawned prefab** (`MyPrefabManager.SpawnPrefabInternalSetProperties`),
  over all grids in prefab order:
  1. cockpits (any `MyCockpit`, so seats, beds and cryo chambers too) that are functional;
     sorted main cockpit first, then those that enable ship control;
  2. the first of them is used if it enables ship control, or if there is no Remote Control;
  3. otherwise a Remote Control (functional or not). The game's comparer for "main one first"
     is wrong (it compares one block's main flag with the other's cockpit flag), so with
     several the pick depends on the sort's internals (simulated with .NET's `List.Sort`: with
     two or three the main one is taken, but of two main ones the second; with four or more
     always the first). 4 of the 208 old prefabs hold more than
     one Remote Control and none has a main one, so the first is taken there;
  4. otherwise the first flight movement (AI) block.
  A block without a definition, or of the wrong cube size for its grid, is not in the live
  grid at all.
- **Functional** is `new MyComponentStack(definition, IntegrityPercent, BuildPercent).IsFunctional`,
  which is how the game itself judges a builder.
- **Mechanical links.** A base block (`MyObjectBuilder_MechanicalConnectionBlock`: rotor,
  advanced rotor and hinge stators, piston bases, wheel suspensions) holds `TopBlockId`, the
  `EntityId` of its top block on the other grid (older files: `MotorBase.RotorEntityId`).
  Connectors, landing gear and merge blocks are separate fields and are not links here.
- **Ownable.** A block gets an owner if its definition contains a `Computer` component, or if
  its model has an "ownership" detector. The second can't be read from definitions.
- **Static.** `IsStatic` is taken from the builder as written, also for a small grid.
  A grid builder's `PositionAndOrientation` may be null (then the identity).
- **The game caches a prefab file** as `<file>.sbcB5` next to it at the first read, and reads
  that from then on without comparing dates. The mod folders are links into the repository, so
  these files appear there, and an edited `.sbc` is ignored while its cache exists.
- **`System.GC` is not whitelisted.**
- **Names.** `MyObjectBuilderType.TryParse` accepts `CargoContainer` and
  `MyObjectBuilder_CargoContainer`. A block's custom name is
  `MyObjectBuilder_TerminalBlock.CustomName`, null when unset.
  `MyDefinitionManager.Static.GetContainerTypeDefinition(name)` returns null when missing.
- **The sample prefabs** (`Reference Addons/SYCoreOld/Data/Prefabs`): all 208 planetary
  prefabs hold a Remote Control, so none uses the vanilla convention. The 16 picked ones use
  vanilla blocks only. They sit in subfolders under file names of their own
  (`Farm/NPC-SY_Wheelbarrow.sbc`, `Trains/NPC-SY_Rail_Bridge_1A.sbc`); some have CRLF line
  endings.
- **Where the game's rule picks a block on a subgrid** (a script over all 208 files, with
  "functional" estimated from the build values): 11 prefabs, where a working cockpit on a
  dynamic subgrid beats the Remote Control on the static base. Tower Crane #02 to #08 (the
  cockpit on the rotating top; facing off by 48° to 163°), Excavator #03 (35°), Rail Ballast
  3B (90°) and Rail Bridge 3B (180°; a train car's cockpit), Warehouse #01 (0°). Up is the
  same in all of them within 1°. The other 197 give the same block under both rules.
- **Expected orientation blocks of the samples,** with the main grid first: every one its
  Remote Control. Tower Crane #04's is on the static grid 0 (the cockpit on grid 1 is not
  asked). Excavator #01 and Combine Harvester 01 have no static grid; their cockpits are not
  built far enough to be functional. Rail Bridge 1A's is on the static grid. The base game's `P24_Alien1`
  (`Content/Data/Prefabs/PlanetaryEncounters`) is one static large grid of 100 blocks with no
  cockpit, seat or Remote Control, saved tilted.

## Decided with Hendrik

- An unknown block type in a loot rule or a processing rule is a **warning**; the rule stays.
- The expected values of the in-game measuring are **recorded once and reviewed**, then checked
  in; later runs must match. The maths is proven by unit tests with hand-built prefabs.
- The example mods get their prefabs copied from the old content mod. The prefab for the
  vanilla convention is the base game's `P24_Alien1`, **named directly and not copied**.
- **The main grid** (vanilla convention, and the axes `Up`/`Forward` are written in) is the
  static grid with the most blocks; a prefab without a static grid uses the grid with the most
  blocks. Blocks are counted as in the file, before processing; on a tie the first grid.
- **The orientation block comes from the main grid first.** The game's rule (above) is
  applied to the blocks of the main grid alone; only if that gives no block is it applied to
  all grids together, as the game does. A building then faces the way the building was built,
  not the way a rotor was left or a vehicle was parked on it. The 11 prefabs listed above face
  differently from today; the one-time conversion (phase 12) accounts for it.
- **A plain pinned slot that can place a static structure:** when the structure got into the
  slot's pool through another mod's extension, the **extension's entry is left out** with an
  error at that mod, and the slot stays. Otherwise it is an error at the slot and the slot is
  not used (a `Required` one takes its owner with it, as in phase 3).
- **The add-on example gets a prefab with a cargo container** (Dumpster #02), so that its own
  loot set fills something.
- **A cross-check for the recorded measures:** a short script computes the footprint box of
  three single-grid prefabs from the files, independently of the engine.

## Calls made in this plan (to check in review)

1. **Within the grids asked, orientation follows the game's rule as listed above,** including
   that a seat without ship control loses to a Remote Control, and that a flight movement
   block comes last. The design text ("or else any other seat") is corrected to match
   (task 10).
2. **"Several equally good candidates" warns only when it matters:** another candidate ties
   with the winner on the game's sort keys *and* would give a different orientation (more
   than 0.5° apart). The winner of a tie is the first in file order. Only the kind that is
   finally used counts (cockpits, or Remote Controls). Among Remote Controls the engine takes
   the main one, else the first in file order.
3. **The small-grid warning covers every small grid of a piece with a static grid,** linked to
   it or not (the train cars standing on Rail Bridge 1A are not linked). Ground level on flat
   terrain is the bottom of the footprint box raised by the amount the final `GroundOffset`
   sinks the piece; a grid reaching more than 0.05 m below it is reported.
4. **Ownable** means "contains a Computer component". Blocks owned only through a model
   detector are not counted.
5. **A block the game doesn't know** (no definition, or wrong size for its grid) is left out of
   every measurement, as the game leaves it out of the grid. One warning per structure counts
   them and names the first.
6. **Processing is applied to the plain data before measuring** (design §6.1): removed blocks
   don't count for the box, the block count or ownership. Only the orientation block is read
   first. A structure whose rules remove every block is an error. Processing rules match
   exactly (ordinal): `Name` against the custom name, `Type` with or without
   `MyObjectBuilder_`, `Subtype` as written.
7. **`ForceStatic`'s base grid** is the one grid that is not the top end of any link. More than
   one such grid, or a small one, is an error (design §4.2). Links and the base are judged after
   processing (decided with Hendrik during task 6): a link whose holder or top block is removed
   is no link, and a grid with no block left is no candidate.
8. **A static structure with a lifting `GroundOffset` of its own** gets the "can't be lifted"
   warning. (The "rests on the terrain" warning this call set it apart from is gone, see task 7.)
9. **"Far outside the parent's footprint"** (warning) means: the child's pivot lies outside the
   parent's box (the measured box and the `Footprint` together) grown on every side by its
   longest side. For a theme slot it is reported only if that holds for every structure the
   anchor can be. The threshold is a guess; the review of the example content is its test.
10. **A missing container type** is an error and the rule is left out; the set stays.
11. **Freeing:** phase 4 reads each prefab once, measures, and calls `Unload()` on those that
    were not loaded before it read them. The loader that counts users (design §6.1) comes with
    spawning in phase 6.
12. **Tests that don't care about prefabs** get a fake that answers every prefab name with one
    dynamic large grid holding an armour block and a block of every type the test's loot rules
    name (task 2).
13. **Each example mod ships the prefabs and container types its own content names,** so the
    add-on has files of its own.
14. **Warnings about a structure are said only if it is still used at the end,** as phase 3
    does for its warnings. Errors are said where they are found.
15. **The loot warning "block types occur in no structure"** looks at the structures that can
    get the rule set, whatever mod they are in: those that name it themselves or through their
    profile or their mod's defaults, and those without loot of their own in a theme that names
    it. (Changed in the review of task 8, with Hendrik: looking at all structures of the set's
    own mod missed a set that only a structure without the block names, and warned a mod whose
    set only another mod's structures use.) It is not given when the set's mod or the mod of
    one of those structures has an error, nor for a set nothing can get.

## Scope

In this phase: design §4.1 rules that phase 3 left for prefab data (its plan, *Scope*, row 4),
and the piece frame of §4.2.

| Left out | Phase |
|---|---|
| Terrain under the footprint, ground height at a site, slope and free-space checks | 5 |
| Applying processing to real builders, creating grids, `ForceStatic` on the builders, the prefab loader with a use count, reading on a background thread | 6 |
| Filling containers; which block gets which container type | 9 |
| The measure command and drawing the footprint | 11 |
| Confirming the 11 prefabs whose facing changes with the game's own functional test, and recomputing their offsets | 12 |

## File structure

```
mods/ScrapyardCore/Data/Scripts/Scrapyard/
  Engine/Prefabs/
    PrefabData.cs          plain data: PrefabData, GridData, BlockData, BlockRole
    IGameData.cs           what the engine asks the game
    GridBoxes.cs           a grid's box from its blocks
    GridLinks.cs           which grid hangs from which; the base grid
    OrientationPick.cs     which block or grid gives up and forward
    BlockRemoval.cs        which blocks the processing rules remove
    PieceMeasure.cs        the result kept on a structure
    PieceMeasurer.cs       PrefabData + StructureDef -> PieceMeasure
  Engine/Content/
    ContentValidator.Measure.cs   measures every structure still in use; logs what is wrong
    ContentValidator.Prefabs.cs   rules across definitions that need the measures
  Game/Prefabs/
    GameData.cs            IGameData over the definition manager
mods/ScrapyardExample/Data/Prefabs/*.sbc, Data/ContainerTypes.sbc
tools/Check-PrefabBoxes.py
mods/ScrapyardTests/Data/Scripts/ScrapyardTests/Tests/Cases/
    PrefabDataTest.cs, PrefabMeasuresTest.cs
mods/ScrapyardTests/Expected/PrefabMeasures.txt
projects/ScrapyardUnitTests/Prefabs/
    FakeGameData.cs, PrefabBuilder.cs, one test file per engine file
```

## Definitions

```csharp
public enum BlockRole { None, Cockpit, RemoteControl, FlightMovement }

public sealed class BlockData
{
    public string Type;        // without "MyObjectBuilder_"
    public string Subtype;     // "" when the builder has none
    public string Name;        // custom name, or null
    public bool Known;         // has a definition of the grid's cube size
    public Vector3I Min, Size; // cells; Size from the definition
    public Base6Directions.Direction Forward, Up;
    public BlockRole Role;
    public bool Functional, Main, ShipControl;  // Main: IsMainCockpit / IsMainRemoteControl
    public bool HasComputer;
    public long EntityId;
    public long? TopBlockId;   // a base block's link; null when it has none
}

public sealed class GridData
{
    public bool Large, Static;
    public MatrixD Saved;      // CreateWorld(Position, Forward, Up) of the builder, or identity
    public List<BlockData> Blocks;
}

public sealed class PrefabData
{
    public string Name;
    public List<GridData> Grids;
}

public interface IGameData
{
    /// Null when no prefab has the name. Throws PrefabUnreadable when its file can't be read.
    /// A prefab without grids has an empty Grids list.
    PrefabData ReadPrefab(string name);
    void FreePrefab(string name);
    bool HasContainerType(string name);
    /// type with or without "MyObjectBuilder_". subtype null: any block of the type.
    /// type null: any block with the subtype.
    bool HasBlockType(string type, string subtype);
}

public enum OrientationSource { Override, Block, MainGrid }   // created in task 4

public sealed class GridMeasure
{
    public bool Large, Static;         // Static after ForceStatic
    public int Parent;                 // the grid this one hangs from, or -1
    public MatrixD ToPiece;            // grid-local -> piece frame
    public BoundingBox? LocalBox;      // grid-local, after processing; null when no block is left
    public int Blocks;                 // after processing
    public bool Ownable;
    public float Lowest;               // lowest corner of its blocks along the frame's up, from the pivot
    public List<int> Removed;          // indexes into GridData.Blocks; empty grid: all of them
}

public sealed class PieceMeasure
{
    public OrientationSource Source;
    public int SourceGrid;             // the grid whose axes or whose block the orientation is taken from
    public string SourceBlock;         // "RemoteControl/LargeBlockRemoteControl 'name'", or null
    public BoundingBox Box;            // piece frame, from the pivot; the Footprint if overridden
    public BoundingBox MeasuredBox;    // the box around every block left, from the pivot
    public List<GridMeasure> Grids;
    public int Blocks;
    public bool HasStatic;
    public List<string> BlockTypes;    // "Type/Subtype" of the blocks left after processing, sorted, each once
}
```

The piece frame is a `MatrixD` in the prefab file's coordinates: `Up` and `Forward` are the
piece's, the translation is the pivot. `GridMeasure.ToPiece` is `grid.Saved * Invert(frame)`;
the spawn transform of a grid is later `ToPiece * plannedWorldMatrix` (notes). `StructureDef`
gets `public PieceMeasure Piece;`. It is null for a structure that was already out when the
measuring ran, or whose prefab could not be measured; every structure left in the registry has
one.

## Review Focus

Inputs the spec implies and that are likely to bite, each pinned by a test in the task named.

1. A subgrid saved at an odd angle to its base (a crane's jib turned 30°): the footprint box
   holds all of its blocks' corners, and the box is the same whichever tilt the prefab was saved with.
   (Task 5)
2. A prefab whose only orientation block is removed by processing (every Scrapyard prefab):
   the frame is still taken from it, and the block is not in the count or the box. (Tasks 4, 6)
3. A base block whose `TopBlockId` names no block of the prefab, and a prefab made of two
   unconnected grids: no exception; `ForceStatic` reports that the base can't be told.
   (Tasks 3, 5)
4. A prefab holding blocks of a block mod that is not loaded: measured without them, with one
   warning, never an exception or a silently smaller box. (Tasks 2, 5)
5. A prefab file that can't be read, and a prefab without grids: one error at each structure
   that wraps it, the cascade as usual, and the other structures still load. (Task 7)

---

### Task 1: The sample prefabs and a check that the game sees them

Proves the game calls the phase rests on before anything is built on them. The case stays.

**Files:**
- Create under `mods/ScrapyardExample/Data/Prefabs/` and `mods/ScrapyardExampleAddOn/Data/Prefabs/`:
  copies of 16 files from `Reference Addons/SYCoreOld/Data/Prefabs/Planetary`, byte for byte,
  found by their `Subtype`, each in the mod whose content names it (call 13). The 11 named
  today (Hangar #01, Wheelbarrow, Silo #01 and #02, Water Tower #01 and #02, Fence #01 and #02,
  Dumpster #01, Feed Trough, Farm Crush); for the example Tower Crane #04, Excavator #01,
  Combine Harvester 01 and Rail Bridge 1A; for the add-on Dumpster #02. `.gitattributes` marks
  both folders `-text` so the files keep their line endings.
- Modify `mods/ScrapyardExample/Scrapyard/*.xml`: structures for the four new prefabs and for
  the game's `P24_Alien1` (id `Outpost`), used so that nothing is unreferenced: a second theme
  `Works` anchored on the outpost, the crane and the bridge as scatter slots, the two machines
  in a pool. The outpost, the crane and the bridge get `Profile="Building"` (a sinking
  `GroundOffset`). The manifest's comment about where the prefabs come from is brought up to
  date. Modify the add-on: Dumpster #02 in its `Clutter` pool. Update `ExampleContentTests.cs`
  for the new definitions.
- Modify `.gitignore` (`*.sbcB5`) and `tools/Run-Tests.ps1` (delete `*.sbcB5` under both
  example mods before a run, so an edited prefab is never hidden by its cache).
- Create `Data/ContainerTypes.sbc` in each example mod: the container types its loot names,
  copied from the old mod's `ContainerTypes.sbc` (check that they name vanilla items only).
- Create `mods/ScrapyardTests/.../Cases/PrefabDataTest.cs`; modify `GameTestList.cs`.

- [ ] **Step 1:** In-game case `prefabs-readable`. For each of the 17 names (16 files and
  `P24_Alien1`):
  `GetPrefabDefinition` is not null and `CubeGrids` has the grid count known from the file
  (Hangar 1, Tower Crane 4, Excavator 5, Combine Harvester 6, Rail Bridge 18, the others 1).
  `GetPrefabDefinition("no such prefab")` is null. After `Unload()`, `Initialized` is false and
  `CubeGrids` reads again. `new MyComponentStack(definition, 1, 1).IsFunctional` is true for the
  hangar's Remote Control. Every container type the two mods name exists; `no-such-container`
  doesn't.
- [ ] **Step 2:** Run; expect the case to fail for the missing prefabs. **Step 3:** copy the
  files. **Step 4:** `tools\Run-Tests.ps1` ends with `RESULT: passed`.
- [ ] **Step 5:** Measure once and write into the notes (*Creating grids*): the time to read all
  17 prefabs at load, and whether memory comes back after `Unload()` (the server process's
  working set, read from outside before and after; `System.GC` is not available to a mod). If
  it doesn't come back, say so; call 11 stands either way. Review, commit.

### Task 2: Plain prefab data and its game adapter

**Files:** create `Engine/Prefabs/PrefabData.cs`, `Engine/Prefabs/IGameData.cs`,
`Game/Prefabs/GameData.cs`; tests `Prefabs/PrefabBuilder.cs`, `Prefabs/FakeGameData.cs`,
`Prefabs/PrefabBuilderTests.cs`; extend `PrefabDataTest.cs`.

**Interfaces — produces:** the types under *Definitions* up to `IGameData`;
`public sealed class PrefabUnreadable : Exception`;
`public sealed class GameData : IGameData`. For tests:

```csharp
// Grids upright at the origin unless said otherwise; every block known, 1x1x1, functional.
var prefab = new PrefabBuilder("Shed")
    .Grid(large: true, isStatic: true).Block("CubeBlock", "LargeBlockArmorBlock", 0, 0, 0)
    .Block("RemoteControl", "LargeBlockRemoteControl", 1, 0, 0, forward: Forward, up: Up)
    .Grid(large: false, saved: MatrixD.CreateRotationY(0.5)).Block(...)
    .Link(fromGrid: 0, toGrid: 1)      // adds a stator and a rotor with matching ids
    .Build();
var game = new FakeGameData().With(prefab).WithContainer("Loot").WithBlock("CargoContainer", "X");
```

`FakeGameData.AnyPrefab = true` answers every name with one dynamic large grid and every
container and block type with yes. The grid holds one armour block and one block of every
type in `FakeGameData.AnyPrefabBlocks`. `FakeGameData.For(params string[] contentXml)` makes
such a fake with that list filled from the `<Block>` lines of the content; `PipelineTestBase`
and every test that loads content directly use it, so that tests written before this phase get
no new message (call 12).

- [ ] **Step 1:** Unit tests: the builder makes what it says (roles, links, sizes); a fake
  without the prefab returns null; `AnyPrefab`.
- [ ] **Step 2:** In-game, added to `prefabs-readable`: `new GameData().ReadPrefab` gives, for
  Tower Crane #04, 4 grids of which 1 is static and 2 are small, 3 links whose `TopBlockId`
  each matches the `EntityId` of a block on another grid, exactly one block with role
  `RemoteControl` and one `Cockpit`; for the outpost no block with a role; every block `Known`.
  `ReadPrefab("no such prefab")` is null. `HasBlockType("CargoContainer", null)`,
  `("CargoContainer", "LargeBlockSmallContainer")` and `("MyObjectBuilder_RemoteControl", null)`
  are true; `("CargoContaner", null)` and `("CargoContainer", "Nope")` are false.
- [ ] **Step 3:** fail. **Step 4:** implement `GameData`: role from the builder's class
  (`MyObjectBuilder_Cockpit` and subclasses, `MyObjectBuilder_RemoteControl`,
  `MyObjectBuilder_FlightMovementBlock`); `ShipControl` from `MyShipControllerDefinition
  .EnableShipControl`; `Functional` from `MyComponentStack`; `Known` false when
  `TryGetCubeBlockDefinition` fails or `CubeSize` differs from the grid's; `HasComputer` from
  `ContainsComputer()`; `TopBlockId` from `TopBlockId ?? RotorEntityId`; `Saved` from
  `PositionAndOrientation.GetMatrix()` or the identity. Any exception while reading becomes
  `PrefabUnreadable` (declared in `IGameData.cs`). A null `CubeGrids` gives an empty `Grids`
  list; a `TopBlockId` of 0 is no link. `FreePrefab` unloads only prefabs whose file
  (`PrefabPath`) was not loaded before `ReadPrefab` first touched it; reading one prefab of a
  file loads all of that file's prefabs.
- [ ] **Step 5:** pass, review, commit.

### Task 3: Grid boxes, links and the base grid

**Files:** create `Engine/Prefabs/GridBoxes.cs`, `Engine/Prefabs/GridLinks.cs`; tests
`Prefabs/GridBoxesTests.cs`, `Prefabs/GridLinksTests.cs`.

**Interfaces — produces:**
```csharp
public static class GridBoxes
{
    /// Grid-local metres, over the blocks that are Known and not in `removed`. Null when none.
    public static BoundingBox? Of(GridData grid, ICollection<int> removed);
}
public static class GridLinks
{
    /// parent[i]: the grid that grid i hangs from, or -1. The first link in file order wins
    /// when two grids hold one; a link that would close a ring is ignored.
    public static int[] Parents(PrefabData prefab);
    /// The one grid no other grid holds; -1 when there are several.
    public static int Base(PrefabData prefab);
}
```

- [ ] **Step 1:** Tests. Boxes: one large block at (0,0,0) gives (-1.25..1.25)³; a small one
  (-0.25..0.25)³; a 1x2x3 block turned so that its long side lies along X; blocks at negative
  cells; an unknown block and a removed block don't count; no block left gives null. Links: a
  chain of three; two tops on one base; a `TopBlockId` that names no block; a block linked to
  its own grid is ignored; two unconnected grids give `Base == -1`; one grid gives 0; a grid
  held by two others; three grids linked in a ring (no exception, one of them is the base).
- [ ] **Steps 2–5:** fail, implement, pass, review and commit.

### Task 4: Which block or grid gives the orientation

**Files:** create `Engine/Prefabs/OrientationPick.cs` (with the enum `OrientationSource`); test
`Prefabs/OrientationPickTests.cs`.

**Interfaces — produces:**
```csharp
public sealed class OrientationPick
{
    public OrientationSource Source;
    public int Grid, Block;            // Block -1 for MainGrid
    public MatrixD Rotation;           // in the prefab file's coordinates, no translation
    public bool Ambiguous;             // call 2
    public static OrientationPick From(PrefabData prefab);   // never Override
    public static int MainGrid(PrefabData prefab);           // as decided
}
```

- [ ] **Step 1:** Tests, one per line of the game's rule: a controlling cockpit beats a Remote
  Control; a seat without ship control loses to a Remote Control and wins without one; a
  cockpit that is not functional is ignored; a main cockpit without ship control comes before a
  controlling one and then loses to a Remote Control; a Remote Control that is not functional
  still counts; a flight movement block only when there is neither; none gives the main grid;
  unknown blocks and grids without a known block are skipped. Main grid first: a Remote
  Control on the static grid beats a working, controlling cockpit on a subgrid; a main grid
  with only a seat without ship control uses that seat, whatever the subgrids hold; a main
  grid that gives no block (none with a role, or only a cockpit that is not functional) falls
  back to all grids, where the game's rule decides; a prefab without a static grid asks the
  grid with the most blocks first; of two cockpits that tie, the first in the file. Rotation: a block turned on a
  grid saved tilted gives block orientation times the grid's saved rotation. `Ambiguous`: two
  Remote Controls facing different ways, yes; facing the same way, no; a main one among them,
  no, and the main one is taken; two differing Remote Controls behind a controlling cockpit,
  no; candidates on grids that were not asked never count; two that differ by less than 0.5°
  are the same. Main grid: the static grid with the most blocks; without a static grid the one with the
  most; unknown and later-removed blocks count; first on a tie; several static grids, the one
  with the most blocks.
- [ ] **Steps 2–5:** fail, implement, pass, review and commit.

### Task 5: The piece frame, the footprint and the pivot

**Files:** create `Engine/Prefabs/PieceMeasure.cs`, `Engine/Prefabs/PieceMeasurer.cs`; test
`Prefabs/PieceMeasurerTests.cs`.

**Interfaces — consumes:** tasks 3 and 4. **Produces:**
```csharp
public static class PieceMeasurer
{
    /// `removed[i]`: indexes of the blocks processing removes from grid i.
    /// Problems are added to `problems` (text only); null is returned when there is an error.
    public static PieceMeasure Measure(PrefabData prefab, StructureDef structure,
        IList<ICollection<int>> removed, List<PieceProblem> problems);
}
public struct PieceProblem { public bool IsError; public string Text; }
```

Method (notes, *Engine: one frame, one box, one pivot*): rotation from the structure's
`Up`/`Forward` (in the main grid's block axes), else `OrientationPick`; every block's
corners through its grid's `Saved` and the inverse rotation into one box (changed in task 9,
with Hendrik: the corners of each grid's own box reach further than the blocks do for a
tilted subgrid, which widened the footprint and moved the pivot); pivot at the centre of its
bottom face; a `Footprint` is read from that pivot and moves the pivot to its own bottom
centre; `Pivot` is added last. `ForceStatic` sets `Static` on the base grid.

- [ ] **Step 1:** Tests. A 2x1x3-cell upright slab: box and pivot by hand. The same prefab
  saved under three different tilts gives the same box and `ToPiece` up to 1e-4. A second grid
  turned 30° about up widens the box to its blocks' corners (Review Focus 1). `Up`/`Forward` on the
  structure override a Remote Control. `Footprint` and `Pivot`, each alone and together.
  Errors: no grid; no known block left; a static small grid; `ForceStatic` with two base
  candidates, with a small base. Warnings: `Ambiguous`; unknown blocks (count and first);
  the pivot outside the box after `Footprint` and `Pivot`. `GridMeasure.Lowest`, `LocalBox`
  and `Parent` of a small subgrid hanging below the base.
- [ ] **Steps 2–5:** fail, implement, pass, review and commit.

### Task 6: What processing removes, and what is left

**Files:** create `Engine/Prefabs/BlockRemoval.cs`; modify `PieceMeasurer.cs`, `PieceMeasure.cs`, `GridLinks.cs`; test
`Prefabs/BlockRemovalTests.cs`.

**Interfaces — produces:**
```csharp
public static class BlockRemoval
{
    public static List<ICollection<int>> For(PrefabData prefab, IEnumerable<RemoveBlocksRule> rules);
}
```

- [ ] **Step 1:** Tests. By `Name`, by `Type`, by `Type` and `Subtype`, by `Name` and `Type`
  together (both must match); `Type` written with `MyObjectBuilder_`; a different case doesn't
  match; rules of several sets add up. In `PieceMeasurer`: the orientation still comes from a
  removed Remote Control (Review Focus 2); `Blocks`, `Ownable`, `BlockTypes` and the box leave
  removed blocks out; a grid that loses every block has `Blocks == 0`, all its indexes in `Removed`, and no
  part in the box; all grids emptied is an error.
- [ ] **Steps 2–5:** fail, implement, pass, review and commit.

### Task 7: The validator measures every structure

**Files:** create `Engine/Content/ContentValidator.Measure.cs`; modify `ContentValidator.cs`
(`Run(ContentRegistry registry, IGameData game)`), `ContentLoader.cs`
(`Load(IContentFiles files, IGameData game)`), `StructureDef.cs`, `Game/ScrapyardSession.cs`,
`mods/ScrapyardTests/.../Cases/ExampleContentTest.cs`; every unit test that calls `Load` or
`ContentValidator.Run` directly (`ContentLoaderTests`, `ModInteractionTests`,
`ExtensionAndCascadeTests`) and `PipelineTestBase` pass `FakeGameData.For(…)`;
`CompleteContentTests` and `ExampleContentTests` get hand-built prefabs (below); tests
`Content/MeasureStepTests.cs`.

**The step** runs right after `CheckLootAndProcessing`. For every structure still in use it
reads the prefab (once per prefab, however many structures wrap it), works out what the
structure's processing sets remove, measures, sets `StructureDef.Piece` and logs each
error at the structure. A structure with an error is taken out with the validator's own
`RemoveStructure`, so what names it gets the usual "see its error". Warnings (those of the
measuring and the four below) are held back and said at the end, with
`WarnWhatNeverDoesAnything`, for the structures that are still in the registry (call 14).
Every prefab read is freed at the end, also when measuring failed. `ContentRegistry` gets
`PrefabsRead`, and the session logs it with the time the load took.

**The complete-content test** gets hand-built fake prefabs instead of `AnyPrefab`, so that
every field of `PieceMeasure` and `GridMeasure` has a value somewhere: one with a Remote
Control that processing removes, a block with a computer, and a linked small subgrid; one
static with `ForceStatic`. Its dump writes a `MatrixD` as one value (forward, up and
translation, three decimals) and a `BoundingBox` as min and max, and a field of those types
counts as filled. The Silo's `Footprint` and `Pivot` there put the pivot below the box, which
now warns; the content is changed so that it doesn't. `Complete/Expected.txt` gains the `Piece`
lines, checked by hand against those prefabs.

**The example-content unit tests** get one hand-built prefab per name, in a helper
`ExamplePrefabs`, with what the checks look at and no more: grid sizes and static flags as in
the files (static large: Hangar, both silos, both water towers, both fences, Feed Trough, Farm
Crush, the crane's and the bridge's first grid, `P24_Alien1`; dynamic small: Wheelbarrow, both
dumpsters, Excavator, Combine Harvester), a Remote Control, and the cargo and oxygen generator
blocks the files hold (`SmallBlockSmallContainer` in the dumpsters, `LargeBlockSmallContainer`
in the crane, `SmallBlockMediumContainer` in the harvester, `OxygenGeneratorSmall` in the
bridge).

Messages (at the structure):
- `Prefab="X": the game has no prefab with this name. The structure is not used` (error)
- `Prefab="X": the prefab's file could not be read: <reason>. The structure is not used` (error)
- the errors and warnings of tasks 5 and 6, each ending in what it costs
- every error of this step ends in `The structure is not used, and neither is a pool entry for it`,
  and a pool entry for the structure then goes without a line of its own (decided in the review
  of task 7: a mistyped prefab in an inline entry is one error, as for a missing processing set)
- `Prefab="X": measuring the prefab failed unexpectedly: <exception>` (error): one prefab the
  code can't cope with costs its structures, not all content
- `GroundOffset="-1": the structure has no static grid, so it can't be sunk into the ground; this has no effect` (warning; own value only)
- `GroundOffset="1": the structure has a static grid, so it can't be lifted off the ground; this has no effect` (warning; own value only)
- No warning for a static structure that is not sunk ("only rests on the terrain"): taken out
  on Hendrik's word in the review of task 7. It looked at the `GroundOffset` number alone, so
  it came up for every static structure at 0 or above whatever its shape.
- `a small grid of this static structure reaches 0.8 m below the ground on flat terrain` (warning; call 3)

- [ ] **Step 1:** Tests, one per message; `TwoStructuresOfOnePrefabReadItOnce`;
  `EveryPrefabReadIsFreed` (also when measuring fails); `AnUnreadablePrefabCostsOnlyItsStructures`
  and `AStructureWithoutAUsablePrefabGoesThroughTheCascade` (Review Focus 5: a theme anchored on
  it goes, a pool with another entry stays); `AnInheritedGroundOffsetIsNotReported`;
  `AStructureAlreadyOutIsNotMeasured` (one naming a missing processing set gets that error
  only, and its prefab is not read); `TheSmallGridWarningUsesTheFootprintsBottom` (with a
  `Footprint` and a `Pivot` offset).
- [ ] **Step 2:** fail. **Step 3:** implement. **Step 4:** `ScrapyardSession` and the in-game
  `ExampleContentTest` pass `new GameData()`.
- [ ] **Step 5:** The example content: a sinking `GroundOffset` written on a dynamic piece is removed. Unit tests pass; `tools\Run-Tests.ps1` passes, and the game log shows no message for the
  example mods. Review, commit.

### Task 8: Slots and loot against the measures

**Files:** create `Engine/Content/ContentValidator.Prefabs.cs`; modify `ContentValidator.cs`,
`ContentValidator.Sets.cs`, the example mods' loot files; tests `Content/PrefabRuleTests.cs`.

**Where the pinned-slot rule runs:** after `CheckAnchorsAlwaysGiveAPiece`, before
`DropDeadExtensionEntries`, in three steps, so that neither load order nor file order changes
the result.
1. For every plain pinned slot, walk what it can place without the entries other mods added
   (weight above 0, references still in the registry). A static structure there is an error at
   the slot, and the slot is not used. A `Required` slot takes its owner with it; one that
   another mod added to a theme takes that mod's extension, as in phase 3.
2. Then every entry another mod added that leads to a static structure, in a pool a plain
   pinned slot draws from, is left out with an error at the mod that added it. The message
   names the slot with the first key in ordinal order.
3. If anything was removed, `DropDeadReferences` runs again.

The far-outside and the loot warnings run at the end, with the other warnings.

Rules, each with the test named after it:
- `APlainPinnedSlotThatCanPlaceAStaticStructureIsAnError`: directly, through a pool, through a
  pool in a pool; the message names the slot and the first such structure; with `OnGround` it
  is fine; an entry with `Weight="0"` doesn't count; a static structure that another error
  takes out is not blamed; a `Required` slot of another mod's theme extension costs that
  extension, not the theme
- `AStaticStructureAddedToAPinnedSlotsPoolByAnotherModCostsThatEntry`: the error is at the
  extending mod, the entry is left out, the slot and its owner stay; in both load orders; the
  same entry is used when no plain pinned slot draws from the pool
- `APinnedOffsetFarOutsideTheParentIsAWarning`: on a structure's slot; on a theme's slot only
  when it holds for every structure the anchor can be; `OnGround` is not checked (call 9)
- `AMissingContainerTypeCostsTheRule` (call 10)
- `AnUnknownBlockTypeIsAWarning`: in a loot rule and in a processing rule; a type with any
  subtype; a processing rule with a `Subtype` alone; the rule keeps working
- `ALootRuleWhoseBlocksAreInNoStructureOfTheModIsAWarning`: counted after processing; `Type` with or without `MyObjectBuilder_`; not reported when one of
  its block types is also unknown (that warning says it), nor for a mod with an error or
  without a measured structure (call 15)

- [ ] **Steps 1–4:** tests, fail, implement, pass.
- [ ] **Step 5:** The example loot: every rule names a block type that a prefab of its mod
  holds after processing. No sample holds `LargeBlockLockers`; the block subtypes they do hold
  are listed in task 7. The add-on's `TroughLoot` names the dumpster's
  `SmallBlockSmallContainer`. `tools\Run-Tests.ps1` passes and the game log shows no message for the
  example mods. Review, commit.

### Task 9: The recorded measures

**Files:** create `Cases/PrefabMeasuresTest.cs`, `mods/ScrapyardTests/Expected/PrefabMeasures.txt`,
`tools/Check-PrefabBoxes.py`; modify `GameTestList.cs`, `tools/Run-Tests.ps1`.

In-game case `example-prefabs-measured`: for every structure of the two example mods, in key
order, one block of text: source and source block, box min and max, measured box, block count,
static yes or no, and per grid its size, static, parent, blocks, ownable, lowest and the
forward, up and translation of `ToPiece`. Numbers have three decimals, invariant culture, and `-0.000` is
written `0.000`. The text must equal `Expected/PrefabMeasures.txt` (read with
`ReadFileInModLocation`; line endings are made alike before comparing). On a difference the
case fails with the first differing line and writes the whole text with
`WriteFileInLocalStorage` as `PrefabMeasures.Actual.txt`. `Run-Tests.ps1` deletes that file
before a run and prints its path after one that left it
(`<instance>\Storage\ScrapyardTests_ScrapyardTests\`).

`tools/Check-PrefabBoxes.py <prefab.sbc>…`: reads a single-grid prefab file and the game's
`CubeBlocks*.sbc` (block sizes), finds the Remote Control or, without one, takes the grid's own
axes, and prints the footprint box from the bottom centre in the same number format. It shares
no code with the engine and knows nothing of overrides or subgrids. `--without-type T` and
`--without-name N` leave blocks out, which stands in for processing.

- [ ] **Step 1:** Write the case; the expected file is empty. Run: the case fails and writes
  the actual text.
- [ ] **Step 2:** The cross-check: the script's box for Fence #01, Silo #01 and `P24_Alien1`
  equals the recorded measured box, run with `--without-type RemoteControl --without-name
  DeleteThisBlock`.
- [ ] **Step 3:** **Review of the recorded values, together with Hendrik,** against the prefab
  files: the source block of each structure is the one listed under *What is already known*
  (the crane's Remote Control on its static grid; the outpost `MainGrid`; the Combine
  Harvester's Remote Control, which rests on its cockpit not being functional); static and small grids and
  parents match the files; single-grid boxes are whole cells; the crane's small grids and all
  18 grids of the bridge lie inside the box; block counts are the file's less the removed.
- [ ] **Step 4:** Copy the reviewed text to the expected file. `tools\Run-Tests.ps1` ends with
  `RESULT: passed` twice in a row.
- [ ] **Step 5:** Review, commit.

### Task 10: Documents

**Files:** `docs/Scrapyard-Reimplementation-Design.md`, `docs/Scrapyard-Implementation-Notes.md`,
`docs/plans/2026-12-09-roadmap.md`.

- [ ] **Step 1:** Design §4.2 *Orientation*: the main grid is asked first, as decided; within
  it the rule as the game has it (call 1); "existing prefabs then stand as they do now" is
  true for 197 of 208, and the 11 others are named for the conversion (§11); when
  several candidates give a warning (call 2), the main grid as decided. §2 *Deliverables* and §13a: the
  example names a base-game prefab for the vanilla convention. Every "largest grid" (§4.2
  `Up` and `Forward`, *Orientation*) becomes the main grid as decided; also the comment at
  `StructureDef.Up`. §4.1: the messages' severities as built (the pinned slot rule as
  decided, calls 3 and 8 to 10, the block type warning). §6.1: ownable means a Computer component (call 4); unknown blocks (call 5).
- [ ] **Step 2:** Notes: *Piece frame* as built, with the facts under *What is already known*
  that are not there yet (the whitelist gap for `CalculateBoundingBox`, the exact orientation
  rule and its wrong comparer, links, `Unload`, the `.sbcB5` cache); the measurements from
  task 1; the old tally of 91 cockpits and 117 Remote
  Controls is replaced by the script's 21 and 187; "largest grid" becomes the main grid; the
  line that says ties follow "block iteration order on the live grid, which is not
  the file order" is corrected (the live set is filled in file order; not guaranteed).
- [ ] **Step 3:** Roadmap: phase 4 done; open points found for phases 5 and 6. Review, commit.
