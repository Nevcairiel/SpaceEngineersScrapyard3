# Phase 9: Loot and Datapads Implementation Plan

> **Draft of 2026-12-13.** Task 1, the spike, is done and its findings are below and in
> the notes (*Loot*). Tasks 2 to 6 are still an outline: they are written out when the
> questions under *Open questions for Hendrik* are answered.

**Goal:** The containers of a spawned cluster hold what the loot rule sets say, not what the
prefab file had in them, and datapads with story texts lie in some of them. Nothing of loot is saved: a cluster that was saved before its
loot was filled is not filled later (Hendrik, 2026-12-13).

**Architecture:** What is rolled is plain engine logic in a new `Engine/Loot`, unit-tested
with made-up blocks: which rule set applies to a piece, which of its blocks each rule
fills, which of them get a datapad and with which entry. It is rolled from the plan's
`LootSeed` and the piece's index, so the same cluster gets the same blocks and the same
texts. The game's side in `Game/Loot` lists a piece's blocks that have an inventory, clears
and fills them with the game's own `MyInventory.GenerateContent`, and adds the datapad
items. A queue fills a few containers per tick. The cluster's record and the table's text do not
change.

**Tech Stack:** C# 6; `MyInventory.GenerateContent(MyContainerTypeDefinition)`;
`MyDefinitionManager.Static.GetContainerTypeDefinition`; `MyObjectBuilder_Datapad`;
`IMyInventory.AddItems`; xUnit on net48.

**Spec:** `docs/Scrapyard-Reimplementation-Design.md` §4.2 (*Loot rule set*, *Datapad set*,
*Which loot applies*), §7 (point 2), §8 ("Later the record also says…", *A save in the
middle of a spawn*), §5.2 (the loot seed), §9 (a structure alone takes `Loot` from its
mod's defaults), §10 (containers per tick). Notes:
`docs/Scrapyard-Implementation-Notes.md`, *Loot*, *Datapad leads*, *Creating grids*,
*Persistence*, *Grid ownership and tracking*, *Background work*. Roadmap:
`docs/plans/2026-12-09-roadmap.md`, row 9 and the open points marked "Phase 9". Handoff:
`docs/plans/2026-12-13-phase-8-handoff.md`.

## Global Constraints

- Mod script code is C# 6 and must pass the MDK whitelist analyzer (no warnings in the build).
- Everything under `Scrapyard/Engine` imports only `System…`, `VRageMath…` and
  `Scrapyard.Engine…` (checked by `EngineIsPureTests`). Game calls live in `Scrapyard/Game`.
- No own wrappers for what .NET or the game provides. The engine uses `System.Random`.
- Files are written with LF line endings and follow `.editorconfig`.
- The game's state is touched on the game thread only. `GenerateContent` changes shared
  definition state (notes, *Loot*): game thread, never a worker.
- Nothing the game calls into the engine may throw. The loot's update is guarded by the
  session like the tracker's, the director's and the runner's; inside it, one block that
  throws is logged and left, and the others are filled.
- The engine's saved data is set only in `SaveData()`, never in between (design §8).
- **The order of draws of `ClusterRoll` and `PlanJob` does not change.** Loot draws from
  generators of its own, made from the plan's `LootSeed`.
- Every game API is checked in the decompiled game before it is used; what was found goes
  into the notes in the same task, marked as read or as run.
- Each task stops for Hendrik's review. Commit only after approval, on `master`, without
  attribution lines, with a summary line of at most 72 characters and a wrapped body.
- Verification for every task: `powershell -File tools\Run-Tests.ps1 -TimeoutSeconds 590`
  ends with `RESULT: passed`. Unit tests only: `dotnet test Scrapyard.sln`.
- An in-game case removes every grid it spawned, never asserts a count on the session's
  table, writes errors it provokes through a log of its own, and is named in
  `tools/InGameCases.txt` when it is added to `GameTestList`.

## What is already there

- **The content side is built** (phase 3): `LootRuleSet` with its `LootRule`s (`Container`,
  `Blocks` as type and optional subtype, `Count` or `Fraction`, `Datapads` with `From`,
  `Chance`, `Count`), `DatapadSet` with `DatapadEntry` (`Title`, `Body` with `\n` line
  ends, `Weight`), their reading, merging and validation, and which rule set a structure
  gets (`StructureDef.Loot`, `ThemeDef.Loot`, `ValueResolver.LootFor`). The example mod has
  `BasicLoot`, `SettlerStories` and a `ContainerTypes.sbc`.
- **The loot seed is drawn and carried**: `ClusterRoll` draws `LootSeed`, `ClusterPlan`
  has it. The record does not keep it.
- **The record lists its grids by piece** (`TrackedGrid.Piece`, `Grid`, `Structure`), parts
  of an own split among them (`Grid` -1), and is opened when the anchor arrives.
- Nothing of the game's side: no code touches an inventory.

## Scope calls made in this plan (for review)

- **A piece is filled when its spawn job has ended,** not in the tick its grids arrive: the
  parts of an own split come a frame later and belong to the piece, and a job lasts 5 to 15
  ticks. The pieces of a cluster are rolled in the order of their index in the plan, so the
  datapad entries already used in the cluster (design §4.2) do not depend on the order the
  game brought the pieces.
- **A piece's generator is made from the plan's `LootSeed` and the piece's index**
  (`Seeds.Mix`), one per piece: a piece that failed or is gone does not move the draws of
  the others.
- **The blocks of a piece are gone over in a fixed order:** by the grid's prefab index
  (parts of an own split after them, by entity id), then by the block's position in its
  grid. So a seed gives the same blocks and the same datapads, which costs nothing and
  makes them testable.
- **What goes into a block is the game's own roll, not repeatable** (Hendrik, 2026-12-13:
  loot does not need to be repeatable; what is easiest). The engine calls
  `GenerateContent` as it is, without a seed: a repeat of a cluster fills the same blocks
  with other items.
- **Nothing of loot is saved** (Hendrik, 2026-12-13). The record gets no field for it and
  `TableText` stays version 1. The loot seed is needed only where the filling happens,
  which is the session that spawned the cluster, where the plan still has it. A piece
  whose turn had not come when the session ended is skipped for good: its blocks were
  neither emptied nor filled and keep what the prefab has. The window is the ticks between
  a piece's arrival and its turn in the queue. Design §8 says loot is finished at load;
  it is brought to this in task 6.
- **Every block a rule matches is emptied, also those the rule does not pick** (design §7):
  a structure's containers hold the rule set's loot or nothing. A block no rule matches
  keeps what the prefab has.
- **Only a block's first inventory is emptied and filled** (Hendrik, 2026-12-13: for
  now), as MES does, and a datapad goes there. For a refinery or an assembler that is the
  input, whose constraint refuses most loot, so a rule that names one fills next to
  nothing; the output is not touched and keeps what the prefab has.
- **A datapad entry the game would cut is an error** (Hendrik, 2026-12-13): a body over
  1000 characters or a title over 250 leaves the entry out at content load, with a line
  that says how long it is and what the game keeps, like an entry with an empty title.
  The limits are the game's (`MyObjectBuilder_Datapad.DATA_CHAR_LIMIT`,
  `NAME_CHAR_LIMIT`); the validation is plain engine code and has them as its own
  numbers, with an in-game case that holds them to the game's.
- **A structure spawned alone** (`/sy structure`) takes `Loot` from the defaults of its own
  mod (design §9), through the same `ValueResolver.LootFor` with no theme.
- **`LootSettings`** with built-in defaults, as `DirectorSettings`: `ContainersPerTick`
  (first value after task 1's timing). Phase 11 fills it from the settings file.
- **Not in this phase:** datapad leads and the `{GPS}` placeholder (design §14); loot for
  clusters that were spawned before this phase (their records are version 1); any change to
  what a container type holds, which stays the content mod's `ContainerTypes.sbc`.

## Open questions for Hendrik

None is open. Answered on 2026-12-13 and written into *Scope calls*: the contents of a
block need not repeat; the first inventory only; an entry the game would cut is an error;
a character outside the Basic Multilingual Plane in a datapad's text is a warning at
content load (a world loaded from its XML sector file loses it); Astra reviews this plan
before task 2 is briefed.

## Review Focus

What the design implies and no listed happy path exercises.

1. **A session that ends between a piece's arrival and its filling:** nothing is left
   half done in the save (a block emptied and not filled), and after the load nothing of
   the engine touches the cluster's inventories.
2. **A piece that is gone, or half gone, when its turn comes:** closed, split by a player,
   a grid claimed. Nothing throws, what is left and unclaimed is filled, the piece leaves
   the list.
3. **A container type the game does not have:** logged once, the rule is passed over,
   the blocks keep what they have.
4. **Datapads when the rule filled fewer blocks than its count,** when the set has fewer
   unused entries than are asked for, and when the inventory is full.
5. **The cluster ends while its loot is being filled.**

---

### Task 1: Spike: inventories from a mod

**Done (2026-12-13).** A throw-away case ran on the dev server in two runs of the suite,
with a part in the second session; its code is removed. Every finding is in the notes
(*Loot*, "What the game does with inventories from a mod"), marked as run or read. What it
means for the tasks below:

- **The calls are settled:** `GetContainerTypeDefinition(name)` (null for a name the game
  does not have), `IMyInventory.Clear()`, `MyInventory.GenerateContent`, a
  `MyObjectBuilder_Datapad` through `AddItems` after `CanItemsBeAdded` said yes. A block's
  type and subtype come from `BlockDefinition.Id`, in the form the content already uses.
- **Empty first, always.** `GenerateContent` adds only what the inventory lacks of each
  item it drew.
- **No save can fall between emptying and filling** done in one update, so nothing has to
  guard against a block saved empty.
- **What goes into a block is repeatable in part.** Inside `MyRandom.Instance.PushSeed`
  the kinds and amounts are the same each time, their number (one to `CountMax` - 1) is
  not. Only a fill written by the engine would be repeatable in full. Decided: not
  needed, the game's call is used as it is (*Scope calls*).
- **`AddItems` neither answers nor asks the inventory's constraint:** a datapad is added
  only where `CanItemsBeAdded` says yes; in a full block it is left out, as the design
  says for a rule that filled too few blocks.
- **A datapad's body is cut at 1000 characters and its title at 250** by the game. The
  content's validation does not know that. Decided: an error for the entry (*Scope calls*).
- **Blocks with two inventories** (refinery, assembler) take almost nothing from a cargo
  type: their constraints refuse it. Decided: the first inventory only (*Scope calls*).
- **The hangar's inventories are `CubeBlock/Freight2` and `Freight3`,** plain cube blocks
  that come with items from the prefab; dead body blocks work like containers. The example
  content's rules name none of them yet, which is the content's matter.
- **Cost:** 50 containers emptied and filled in 0.4 to 0.7 ms warm. `ContainersPerTick`
  starts at 25.
- Filling works in the update a piece's grids arrive. The plan still fills when the job
  has ended, for the parts of an own split and the fixed order of pieces; it is a choice.
- For authors, into the documentation (phase 13): a container type's `CountMax` is
  excluded, 1 to 4 gives 1 to 3 stacks.

- [x] **Step 1: How the game and MES fill a container.** Read
  `MyInventory.GenerateContent`, `MyContainerTypeDefinition` (and its `SelectNextRandomItem`
  or what it has), where the game calls it for its own cargo containers, and which random
  generator it draws from (can a mod seed it?). Read in `Reference Addons` how MES and
  LiteNPCSpawner apply a loot profile (`PrefabInventory.ApplyLootProfiles`): which
  inventory of a block, cleared how, before or after the spawn.
- [x] **Step 2: It compiles in the mod and passes the whitelist:**
  `MyDefinitionManager.Static.GetContainerTypeDefinition(name)` (and what it gives for a
  name the game does not have), `MyInventory.GenerateContent`, clearing an inventory
  (`Clear` and what else there is), `MyObjectBuilder_Datapad`, `IMyInventory.AddItems`,
  listing a grid's blocks that have an inventory (`HasInventory`, `InventoryCount`,
  `GetInventory(i)`).
- [x] **Step 3: Fill.** Spawn the example's hangar through `ScrapyardSession.Spawns`. In
  the update its job has ended: list its inventory blocks with type, subtype, inventory
  count and what the prefab left in them; clear and fill some from
  `(NPC-SY)CargoContainer-LootContainer`; read back items and amounts. Twice, to see
  whether two fills differ. Also: fill in the very tick the grids arrived (in the spawn's
  callback's update), to know whether an inventory is usable then.
- [x] **Step 4: Datapads.** Add a `MyObjectBuilder_Datapad` with a title and a body of
  several paragraphs (blank lines, a line of 200 characters, non-ASCII) to a filled
  inventory; read `Name` and `Data` back. The same into an inventory that the fill left
  full, and into one made full on purpose: what `AddItems` and `CanItemsBeAdded` answer.
- [x] **Step 5: Blocks that are not containers.** A block with two inventories (the
  example's prefabs or a vanilla refinery placed for the case); a dead body block
  (`DeadBody01`; notes, *Datapad leads*: not a terminal block); a block without an
  inventory named in a rule. What each call does there.
- [x] **Step 6: Cost.** Time clearing and filling 1, 10 and 50 containers in one update,
  warm and at first use, for the first value of `ContainersPerTick`.
- [x] **Step 7: The save.** In the first session fill one container and leave one as the
  prefab had it, save; in the second session read both back: the items are those saved,
  and the datapad's text is whole (line ends: the game's variables lose carriage returns;
  what does an item's text do). Whether a save can fall between the emptying and the
  filling of one block when both are done in one update (read: where a save takes the
  entities' builders).
- [x] **Step 8: The notes, and this plan written out.** Remove the case. Stop for review.

### Task 2: The roll of a piece's loot (engine)

`Engine/Loot`: from a rule set, the piece's blocks (type, subtype, an order) and a
generator, which blocks are emptied, which are filled from which container type. `Count`
and `Fraction` with their rounding (a fraction above 0 fills one block at least), a block
filled at most once, rules in the order written, fewer blocks than the roll. Unit tests
for every rule of design §4.2.

### Task 3: Datapads of a piece (engine)

Per rule the chance, the count, the blocks among those the rule just filled, the entry by
weight among the set's entries not yet used in the cluster, and what happens when the set
has none left. The used entries are kept per cluster for as long as it is being filled.
Unit tests.

### Task 4: The queue (engine)

Which pieces are due (their job ended), in which order, how many containers a tick, what
leaves the list without being filled (no grid left, no rule set), that a block is emptied
and filled in one go, and the one log line per cluster. Behind an interface
to the game's side, unit-tested with a fake.

### Task 5: The game's side

`Game/Loot`: a piece's inventory blocks in the fixed order, clear, `GenerateContent`, the
datapad item; the session makes it, updates it after the runner in `UpdateEngine` with a
guard of its own, and unloads it. A structure alone. In-game cases: a cluster filled as
its rule set says (counts per rule, emptied blocks, a block no rule matches untouched), a
datapad with its text, a piece gone before its turn; over the two sessions, a cluster
saved with pieces still waiting is left alone after the load.

### Task 6: The run by hand and the documents

Hendrik's run in single player (containers of a director's cluster, a datapad read in the
game). The design as built (§4.2, §7, §8, §10), the notes, the roadmap, the handoff. Then
the review of the whole phase.
