# Phase 9: Loot and Datapads Implementation Plan

> **Written 2026-12-13.** Task 1, the spike, is done; its findings are below and in the
> notes (*Loot*). Tasks 2 to 7 were written out after it and after Hendrik's answers, and
> rewritten after Astra's review of the plan (19 findings). All tasks are done and the phase is closed.
> See the [current handoff](2026-12-15-phase-11-handoff.md#loot-and-processing).
> Task 6 was cut in two after Astra's review of its text (tasks 6 and 7;
> the run by hand and the documents are task 11). After Astra's review of the whole phase
> Hendrik decided (2026-12-13) that loot no longer clears an inventory: clearing becomes
> a processing rule, applied to the prefab before it is spawned (task 8), and loot only
> adds (task 9). Both are built: what tasks 3 to 7 say of emptied blocks, of `Empty`
> and of the clear before a fill is how the code stood before task 9, not how it stands.

**Goal:** The containers of a spawned cluster hold what the loot rule sets say, not what the
prefab file had in them, and datapads with story texts lie in some of them. Nothing of loot is saved: a cluster that was saved before its
loot was filled is not filled later (Hendrik, 2026-12-13).

**Architecture:** What is rolled is plain engine logic in a new `Engine/Loot`, unit-tested
with made-up blocks: which rule set applies to a piece, which of its blocks each rule
fills, which of them get a datapad and with which entry, from a generator made of the
plan's `LootSeed`. The game's side in `Game/Loot` lists a piece's blocks that have an
inventory, clears and fills them with the game's own `MyInventory.GenerateContent`, and
adds the datapad items. A queue in the engine fills a few containers per tick and looks
before every block whether it is still the cluster's and nobody's. The cluster's record
and the table's text do not change.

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
  gets (`StructureDef.Loot`, `ThemeDef.Loot`, `ValueResolver.LootFor`). A rule whose
  container type the game does not have is an error at load and left out
  (`CheckContainerTypes`). The example mod has `BasicLoot`, `SettlerStories` and a
  `ContainerTypes.sbc`.
- **The loot seed is drawn and carried**: `ClusterRoll` draws `LootSeed`, `ClusterPlan`
  has it. The record does not keep it.
- **The record lists its grids by piece** (`TrackedGrid.Piece`, `Grid`, `Structure`), parts
  of an own split among them (`Grid` -1), and is opened when the anchor arrives.
- Nothing of the game's side: no code touches an inventory.

## Scope calls made in this plan (for review)

- **A cluster's loot is rolled after its spawn job has ended and the tracker's window for
  own splits is over.** The parts of an own split come later in the frame a grid arrived
  in and are sorted into the record within `TrackingSettings.OwnSplitFrames` ticks; a
  job can end in the very update its last piece arrived. So a cluster handed to the queue
  at tick T is not touched before `Table.Now - T > OwnSplitFrames` (three ticks). The
  pieces of a cluster are rolled in the order of their index in the plan.
- **One generator per cluster,** a `System.Random` made from the plan's `LootSeed`
  (stirred with `Seeds.Mix`), used for all its pieces in turn. It decides which blocks are
  filled and which datapads go where.
- **Nothing of loot is promised to repeat** (Hendrik, 2026-12-13: loot does not need to
  be repeatable; what is easiest). What goes into a block is the game's own roll
  (`GenerateContent` as it is, without a seed). Which blocks are picked follows from the
  seed only as far as the listed blocks are the same, and they are not always: the parts
  of an own split get random entity ids from the game, a piece may be missing, a grid
  claimed. The fixed order below is there so that the roll can be tested, not as a
  promise to players or authors.
- **The blocks of a piece are listed in a fixed order:** grid by grid, by the grid's
  prefab index, parts of an own split after them by entity id; inside a grid by the
  block's `Min` (X, then Y, then Z). The game hands a grid's blocks out of a hash set, so
  the sort is needed.
- **Nothing of loot is saved** (Hendrik, 2026-12-13). The record gets no field for it and
  `TableText` stays version 1. A cluster or a block whose turn had not come when the
  session ended is skipped for good: it was neither emptied nor filled and keeps what the
  prefab has. A piece half done at the save stays half done. Design §8 says loot is
  finished at load; it is brought to this in task 11.
- **Every block a rule matches is emptied, also those the rule does not pick** (design §7):
  a structure's containers hold the rule set's loot or nothing. A block no rule matches
  keeps what the prefab has. A rule with `Count="0"` therefore still empties what it
  matches.
- **Which blocks count:** every block with a fat block that has an inventory, whether it
  is finished, functional or a terminal block (the game makes the inventory either way).
- **Only a block's first inventory is emptied and filled** (Hendrik, 2026-12-13: for
  now), as MES does, and a datapad goes there. For a refinery or an assembler that is the
  input, whose constraint refuses most loot, so a rule that names one fills next to
  nothing; the output is not touched and keeps what the prefab has.
- **A player's inventory is never touched.** Before every single emptying or filling,
  not only when the piece is listed: the cluster's record is still live, the grid is still
  in it under that piece, the record does not say it is claimed, and the game's side reads
  the grid's owners afresh (`ClusterTracker.Claimed`, which reads `SmallOwners` and so
  forces a recalculation the tracker has not heard of yet). A block that fails any of
  these is left as it is. The other grids of the piece go on.
- **A block is found again each time it is touched:** by its grid's entity id, its `Min`
  and the entity id of its fat block. A block that is gone, replaced at the same place,
  moved to another grid by a split, or closing, is left.
- **A container type the game does not have** costs the rule at content load already
  (`CheckContainerTypes`, an error, as built in phase 3). Should the lookup still fail
  when a block is filled, or give a type without items, the block is **not emptied**, gets
  no datapad, and nothing is rolled again; one error line per cluster and type.
- **A datapad lies only where loot lies** (design §4.2): it is added to a block only when
  the block holds an item after the filling. The game may generate nothing (a constraint
  refuses everything, nothing fits); such a block is empty and gets no datapad. A datapad
  the inventory does not take is left out; the entry is not given to another block.
- **A datapad entry the game would cut is an error** (Hendrik, 2026-12-13): a body over
  1000 characters or a title over 250 leaves the entry out at content load, with a line
  that says how long it is and what the game keeps, like an entry with an empty title.
  The limits are the game's (`MyObjectBuilder_Datapad.DATA_CHAR_LIMIT`,
  `NAME_CHAR_LIMIT`); the validation is plain engine code and has them as its own
  numbers, with an in-game case that holds them to the game's. A character outside the
  Basic Multilingual Plane in a title or body is a warning.
- **A story is used when it is rolled,** by its set's key and the entry's place in the
  set. A datapad that then finds no room does not give its story back. What is used is
  kept per cluster and only while its loot is filled: nothing is remembered across
  clusters, players or sessions, so another site can hold the same story (Hendrik,
  2026-12-13).
- **A set with no unused entry left gives no more datapads in that cluster** (Hendrik,
  2026-12-13): the rest of the rule's count is left out, so a cluster never holds one
  story twice (design §7). Design §4.2's "as long as the set has unused entries left" is
  brought to this in task 11.
- **An admin sees that a cluster's loot is still due** in `/sy clusters` (task 6): the
  line gets `[loot due]` before the cluster's name. Nothing else of loot is shown or
  switched by a command.
- **A structure spawned alone** (`/sy structure`) has no theme to take `Loot` from. The
  defaults of **the anchor's mod** stand where the theme would (Hendrik, 2026-12-13): a
  piece with no `Loot` of its own or its profile's takes the loot of the defaults of the
  mod of the structure that was spawned, also a piece a slot brought from another mod.
- **`LootSettings`** with built-in defaults, as `DirectorSettings`: `ContainersPerTick`
  25. Phase 11 fills it from the settings file.
- **Not in this phase:** datapad leads and the `{GPS}` placeholder (design §14); loot for
  clusters that were spawned before this phase or before the load; any change to what a
  container type holds, which stays the content mod's `ContainerTypes.sbc`; a client
  watching an inventory change (read only: `Clear()` syncs, see the notes; seen with a
  client in task 11 at the earliest).

## Open questions for Hendrik

Answered on 2026-12-13 and written into *Scope calls*: the contents of a block need not
repeat; the first inventory only; an entry the game would cut is an error; a character
outside the Basic Multilingual Plane is a warning; Astra reviews this plan before task 2
is briefed (done, 19 findings, worked into this version).

Answered after Astra's review: a datapad set that runs out in a cluster gives no more
datapads there, no repeats, and nothing of datapad use is remembered beyond the cluster;
a structure spawned alone gives the loot of its own mod's defaults to every piece that has
none of its own. Nothing is open.

## Review Focus

What the design implies and no listed happy path exercises.

1. **A session that ends while a cluster's loot is due or half done:** nothing is left
   emptied and not filled in the save, and after the load nothing of the engine touches
   the inventories of a cluster from the save.
2. **A player takes a grid between the roll and a block's turn,** also when the
   tracker has not heard of it yet, and while another grid keeps the cluster alive.
3. **A one-piece structure whose inventory ends up on a part of an own split.**
4. **A block that is gone, replaced or moved when its turn comes;** a cluster that ends
   while it is due.
5. **A filling that throws** leaves the container type usable for the next block.
6. **Datapads** when the rule filled fewer blocks than its count, when the game generated
   nothing, when the set runs out, and when the inventory does not take the item.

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
  guard against a block saved empty. (A filling that throws after the emptying leaves
  the block empty or partly filled: the game adds item by item. There is no way back,
  it is logged.)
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
- Filling works in the update a piece's grids arrive. The plan still fills after the job
  has ended and the own-split window is over (*Scope calls*).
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

### Task 2: The content side: loot without a theme, datapad limits

**Done (2026-12-13),** reviewed by Astra, 2437 unit tests. As built:
`StructureDef.DefaultLoot`, `ValueResolver.LootFor(piece, anchor, theme)`,
`DatapadText.MaxBodyLength`, `MaxTitleLength` and `HasSurrogate`. Beyond what is written
below, from the review: the fills-nothing warning counts a structure as spawned alone
only when its mod's defaults name an `Owner`, and its walk passes over a slot that never
places anything (`Chance` 0 or `Count` 0), for themes too. The length errors name the
unit (UTF-16 units). `LootFor` has no caller in production code yet; task 4's queue is
the first.

**Files:**
- Modify: `Engine/Content/ValueResolver.cs` and `Engine/Content/Definitions/StructureDef.cs`
  (loot without a theme), `Engine/Content/DefinitionBuilder.Sets.cs` (`AddDatapadSet`: the
  two limits and the warning), `Engine/Content/ContentValidator.Prefabs.cs`
  (`WarnLootThatFillsNothing`)
- Test: the content's unit tests (`projects/ScrapyardUnitTests/Content`)

**What is built**

- **Loot without a theme.** Today `ValueResolver.LootFor(structure, theme)` reads
  `theme.Loot` and throws for a null theme, and the structure's resolved `Loot` leaves the
  mod's defaults out on purpose (after the profile comes the theme). The defaults' value
  is `mod.Defaults.Structure.Loot`, an unqualified name of the mod it is written in.
  Resolve it once at load into the structure's definition (a second field next to `Loot`:
  the loot of its mod's defaults, qualified with `ContentIds.Qualify`, null for none), so
  that nothing at run time needs the registry. `LootFor` gets the anchor's structure as
  well: the piece's own `Loot`, else the theme's, else, with no theme, the anchor's new
  field. The piece's own new field is never read for a piece that is not the anchor.
  - An explicit `Loot=""` on the structure or its profile still means none, with or
    without a theme.
  - A default that names a set that does not exist is reported today
    (`CheckLootAndProcessing`); keep that as it is and let the alone value be none then.
  - `WarnLootThatFillsNothing` counts only structures with a set of their own and those a
    theme can give. A structure can also be spawned alone: it, and every structure its
    slots can give that has no `Loot` of its own, are users of its defaults' set (as
    `StructuresOf` goes through a theme), so the warning is not said where the rule does
    fill something.
- **Datapad limits.** In `AddDatapadSet`, on the title and on the body as they are after
  `DatapadText.Clean` (indentation, line ends and doubled braces are done by then): a
  body over 1000 or a title over 250 UTF-16 units is an error for that entry, which is
  left out, with a line that says its length and what the game keeps. A title or body
  with a surrogate is a warning that says a world loaded from its XML sector file loses
  the character; the entry stays. The two limits are constants in the engine with the
  game's names (`MyObjectBuilder_Datapad.DATA_CHAR_LIMIT`, `NAME_CHAR_LIMIT`) in their
  comment; task 5 holds them to the game's.

**Tests that must exist:** alone: own value, profile's, defaults', a default written as
`Mod/Id`, explicit `""` at each level, a default that names no set, a profile of another
mod; an anchor of mod A with a piece of mod B: the piece without `Loot` gets A's
default, the piece with its own keeps it, the piece with `""` gets none, and B's default
plays no part; with a theme everything as before (the existing tests unchanged). The fills-nothing warning with a structure that only gets the
set alone. Limits at 1000 and 1001, 250 and 251, measured after cleaning (a body that is
over the limit only before cleaning passes); a surrogate pair in the title, in the body,
and one that straddles nothing (a lone BMP text gives no warning); an entry left out
does not take the set with it.

### Task 3: The roll (engine)

**Done (2026-12-13),** reviewed by Astra, 2495 unit tests. As built, for task 4:
`LootBlock(type, subtype, grid, min, block)` with readonly fields; `PieceLoot.Blocks`, a
`List<BlockLoot>` in listed order, each with `Block`, `Action` (`LootAction.Untouched`,
`Emptied`, `Filled`), `Container` and `Datapad` (the loaded `DatapadEntry`, not a copy:
read only); `LootRoll.Of(ruleSet, blocks, datapadSets, used, random)` with `datapadSets`
an `IDictionary<string, DatapadSet>` and `used` a `Dictionary<string, HashSet<int>>`. A
null rule set is the caller's to pass over. A set's key enters `used` only when one of
its stories is used. The shared draw is `Scrapyard.Engine.Weights.Draw(IList<double>,
Random)`. The scripted generator for tests is `RandomScript` in the unit tests' `Loot`
folder (`Double(answer)`, `Below(max, answer)`, `AssertUsedUp()`).

Rewritten after Astra's review of this task's text (2026-12-13, nine findings): the order
of draws is now fixed to the single call, so that two developers would write the same.

**Files:**
- Create: `Engine/Loot/LootBlock.cs`, `Engine/Loot/LootRoll.cs`, `Engine/Loot/PieceLoot.cs`,
  and one shared draw by weight (below; its place and name are the developer's, in
  `Engine`)
- Modify: `Engine/Directing/ThemePick.cs` (uses the shared draw; its draws do not change)
- Test: `projects/ScrapyardUnitTests/Loot/LootRollTests.cs`

**What the roll is given** (loaded and validated content; nothing of it is checked again
and nothing of it is changed):

- `LootRuleSet.Rules`, in written order. `LootRule`: `Number`, `Container`, `Blocks`
  (`BlockMatch` with `Type` and `Subtype`), exactly one of `Count` (`IntRange?`) and
  `Fraction` (`float?`, 0 to 1), `Datapads` (null, or `From`, `Chance` 0 to 1, `Count`).
- A rule's `Subtype` is null when it was not written or written empty, and then matches
  every subtype, also the game's empty one.
- `Datapads.From` is qualified already and is the key in `ContentRegistry.DatapadSets`.
  A set may be missing, empty, or have only entries of weight 0. `DatapadEntry`: `Title`,
  `Body`, `Weight` (not negative).

**What is built**

- `LootBlock`: `string Type` (without `MyObjectBuilder_`), `string Subtype` ("" for
  none), and what finds the block again: `long Grid`, `Vector3I Min`, `long Block` (the
  fat block's entity id). Nothing of the game.
- `PieceLoot`: one result per listed block, in listed order, each with its `LootBlock`
  and one of *untouched* (no rule matches it), *emptied*, or *filled*. Only *filled* has a
  container type's name and at most one datapad (title and body as loaded). No rule
  number is kept: no line of task 4 needs it.
- `used`: a `Dictionary<string, HashSet<int>>`, the set's key to the entries' indices in
  the set's loaded `Entries` list (never an index into a filtered list). The caller keeps
  one per cluster.
- **One draw by weight, shared.** `ThemePick.Draw` has the calculation already (sum,
  one `NextDouble() * total`, the first cumulative weight strictly above the draw, the
  last one as the fallback). Take it out into one method in `Engine` that both use, with
  the weights handed in; `ThemePick` and its tests keep their behaviour and their draws.
  `PoolPick`, `ClusterRoll` and `PlanJob` are not touched.
- `LootRoll.Of(ruleSet, blocks, datapadSets, used, random)`. All blocks of a piece are
  rolled in one call, whatever grid they are on. Rule by rule, in written order; a rule
  is finished, its datapads included, before the next begins:
  1. **Candidates:** the listed blocks the rule matches and no earlier rule has
     *filled*, each once, in listed order. A block matches when its type equals
     `BlockRemoval.TypeName(match.Type)` and the match's subtype is null or equal;
     ordinal. A block that matches is at least *emptied*, candidate or not. With no
     candidate the rule is over and has drawn nothing.
  2. **How many:** with `Count`, one `IntRange.Roll(random)`, always, also for a fixed
     number or 0. With `Fraction`, no draw: the fraction times the number of candidates,
     multiplied in single precision and kept as a `float`, then
     `Math.Round(product, MidpointRounding.AwayFromZero)`; at least 1 when the fraction is
     above 0. Either way then cut to 0 at least and the number of candidates at most,
     before anything is allocated or looped over.
  3. **Which:** none or all: no draw (all in listed order). Else one
     `random.Next(left)` per pick, an index into the candidates still left; taking one
     out keeps the order of the rest. The picked blocks are *filled* with the rule's
     container.
  4. **Datapads.** Over without a draw when the rule has no drop, filled no block, its
     set is missing, or the set has no entry with a weight above 0 that is not in
     `used`. Else one `NextDouble()`, always, also for a chance of 0 or 1; it passes
     when the number is below `Chance`. When it passes, one `IntRange.Roll` for the
     count, always; cut to the blocks this rule just filled and to the unused entries
     of weight above 0.
  5. **Where:** among the blocks this rule filled, in listed order, picked as in 3 (same
     routine). All of them are picked before any entry is drawn.
  6. **Which story:** for each picked block, in the order picked (listed order when all
     were taken), one shared draw by weight among the set's entries of weight above 0
     not in `used`, in loaded order; one draw also when only one is left. The entry goes
     into `used` at once.
  - The class comment states this order of draws.

**Tests that must exist**

- A **scripted** `Random`: one ordered list of expected calls, each either `NextDouble()`
  with its answer or `Next(max)` with the expected `max` and its answer. Both methods
  overridden; `Next()`, `Next(min, max)` and `NextBytes` fail; a wrong method, a wrong
  `max` or one call too many fails at once, and each test asserts the script was used up.
  (On .NET Framework `Next(int)` does not go through `NextDouble()`, so overriding one
  of them is not enough.) Tests that hold the order of draws use it, with the expected
  `PieceLoot` and `used` written out by hand.
- With it, at least: two overlapping rules over two pieces that share `used`; a proper
  subset of at least four candidates with every `max` checked; a rule whose matches were
  all filled earlier draws nothing; a fixed `Count` still costs its draw and a
  `Fraction` none; chance 0 and 1 still cost theirs; a draw equal to the chance fails
  and one just below passes; no count is drawn after a failed chance; a missing, an
  empty, an all-zero and a used-up set cost no draw and the rule's loot is still filled;
  more datapads asked for than stories left, with spare filled blocks: the one story
  goes to the block the script picks, not the first, and no draw is wasted on targets
  that get none.
- Matching: both spellings of a type; another case does not match; the game's empty
  subtype against a rule with none and with one; a rule whose two `Block`s both match a
  block has it once; a block on each of two grids with the same `Min` are two blocks.
- Outcomes together in one piece: a block no rule matches (*untouched*), one matched and
  not picked (*emptied*), one *filled*; a later rule fills a block an earlier one matched
  and did not pick; `Count="0"` and `Fraction="0"` fill nothing and still empty.
- How many: five candidates at 0.5 give three; at 0.7 give four (3.5 in single
  precision; in double it would be three); a fraction just above 0 gives one; 0.3 of
  five gives two and 0.2 of four gives one; an earlier rule filled two of five and a
  later half takes two of three; a `Count` range reaches both its ends; a count above
  the candidates, and `int.MaxValue`, take all without allocating that much.
- Datapads: the range of the datapad count reaches both ends, 0 among them; a count above
  the blocks filled; distinct blocks, never two datapads in one; unequal weights with a
  weight of 0 among them, a draw exactly on a cumulative boundary; title and a body of
  several lines come out as loaded; several datapads of one set through two rules and two
  pieces with the exact loaded indices in `used`; two sets with the same local id from
  two mods, the same index drawn from both; a set of one entry and a count of two gives
  one datapad, and the second piece's rule draws nothing for datapads; the definitions
  are unchanged after a roll.
- Nothing throws for a rule set with no rule, for no blocks, for a rule that matches
  nothing.
- The existing theme tests pass unchanged, and one test holds the shared draw by itself.

### Task 4: The queue (engine)

**Done (2026-12-13),** reviewed by Astra twice, 2609 unit tests (114 of them the
queue's). Built as written below. Beyond it: an `Update` called from inside the queue's
own update does nothing; after an `Unload` nothing is called, counted or logged, also
when the unload came from inside a world or log call; the suffix "ended before its loot
was done" is written whenever the record goes with anything still due, pieces not yet
begun among them; an exception while a piece is begun (validated content gives none)
costs that piece and that update, with the line `Scrapyard: error: loot: the update
failed: …`; an error line has the exception's whole text in one line. The error lines'
middle parts: "finding its loot rule set: …", "listing its blocks: …", "emptying it:
…", "filling it from '<type>': …", "adding the datapad '<title>': …". Left: a table
clock saturated at `long.MaxValue` stalls the wait, and a cluster id reused before the
queue saw the old record go gets the old cluster's loot (roadmap, *Found in phase 9*).

Rewritten after Astra's review of this task's text (2026-12-13, twelve findings): the
world's answers, the budget at every step, how the table is read, and what the line
counts are now fixed.

**Files:**
- Create: `Engine/Loot/LootQueue.cs`, `Engine/Loot/ILootWorld.cs` (with `LootOutcome` and
  `LootResult`), `Engine/Loot/LootSettings.cs`
- Test: `projects/ScrapyardUnitTests/Loot/LootQueueTests.cs` with a fake `ILootWorld`
  that records its calls; the tests assert on the record afterwards (an assertion thrown
  inside a fake's call would be caught by the very guard under test)

**The world**

```csharp
public enum LootOutcome { Done, NothingGenerated, Gone, Claimed, NoContainerType, Failed }

public struct LootResult
{
    public readonly LootOutcome Outcome;
    public readonly string Error;   // for Failed
    public LootResult(LootOutcome outcome, string error = null) { ... }
}

public interface ILootWorld
{
    void Blocks(long grid, List<LootBlock> into);
    LootResult Empty(LootBlock block);
    LootResult Fill(LootBlock block, string containerType);
    bool AddDatapad(LootBlock block, string title, string body);
}
```

- `Blocks`: the `LootBlock`s of one grid, sorted by `Min`; nothing for a grid that is
  gone, closing or claimed.
- `Fill` empties and fills in one call. `AddDatapad` is true only when the item was seen
  to be there afterwards.
- What each answer means and where the queue counts it:

| Answer | `Empty` | `Fill` | The inventory |
|---|---|---|---|
| `Done` | emptied | filled | empty; holds loot |
| `NothingGenerated` | not given | emptied | empty |
| `Gone` | left | left | not touched by this call |
| `Claimed` | left | left | not touched by this call |
| `NoContainerType` | not given | left | not touched |
| `Failed`, or the call throws | left | left | **may have been changed** |

  *Left* means the block did not get what the roll meant for it. After a failed `Fill`
  the block may be empty or partly filled (the game adds item by item and can throw in
  between); nothing is tried again, nothing is cleared again, no datapad is added. A
  block the roll left *untouched* gets no call and is in no count.

**What is built**

- `LootSettings`: a sealed class with `public int ContainersPerTick = 25` and a doc
  comment (task 1: 50 take 0.4 to 0.7 ms). 0 or below is loot off.
- `LootQueue(ContentRegistry content, ClusterTable table, ILootWorld world, LootSettings
  settings, Action<string> log)`.
- `Add(long cluster, ClusterPlan plan, IList<PieceOutcome> outcomes)`:
  - Takes the cluster when the plan has pieces and `outcomes[0]` is `Added` (a cancelled
    job with its anchor in the world too). Else nothing, also when the id is already in
    the queue (its tick and its progress stay), when loot is off, and after `Unload`.
  - Kept: every piece whose outcome is `Added`, as its **index in the plan** and its
    `StructureDef`, in rising order; `plan.Pieces[0].Structure` as the anchor for the
    whole cluster, also when the anchor's grids are gone later; `plan.Theme` (null for a
    structure alone); the tick `table.Now`; one `new Random(Seeds.Mix(plan.LootSeed))`
    and one `Dictionary<string, HashSet<int>>` of used stories, both handed to every
    `LootRoll.Of` of the cluster. The queue itself draws nothing.
- `Update()`, once per tick, after the tracker's and the runner's. One budget of
  `ContainersPerTick` units for the call, shared by all clusters, first in, first out.
  Nothing that costs a unit is begun without one. Loot off: nothing happens, what is
  pending waits.
  - **The head cluster.** Its record is gone exactly when `table.Cluster(id)` is null
    (not `Ended`, not `Counts`, not the number of grids; a held end is no end yet). A
    head whose record is gone is taken out, for **one unit**, also during its wait. A
    head that waits (`table.Now - added <= TrackingSettings.OwnSplitFrames`, so it is
    begun at T + 3 at the earliest) or whose record is still `Placing` ends the call:
    nothing behind it is begun.
  - **Beginning a piece: one unit,** whatever comes of it. The rule set first:
    `ValueResolver.LootFor(structure, anchor, theme)`; null: the piece is done. A key
    that `content.LootRuleSets` does not have (validated content cannot give this): one
    error line, the piece is done. Then the piece's grids, **copied** out of the record
    before any world call (`Piece` equal to the plan index, not `Claimed`), sorted by
    `TrackedGrid.Grid` rising with the parts of an own split (`Grid` -1) after them by
    entity id; the record's own list is never sorted and no enumerator of it is held
    across a world or log call. `Blocks` for each grid into a list of its own, appended
    to the piece's only when the call returned; a call that throws loses that grid's
    blocks, with one error line, and before each grid's call the table is asked again
    whether it is still this cluster's, this piece's and unclaimed. Then one
    `LootRoll.Of` with `content.DatapadSets`. Kept of the roll: the blocks that are to
    be emptied or filled, in listed order, and where the piece is in them. A grid that
    turns up later does not make the piece be rolled again.
  - **A block: one unit,** whatever comes of it. First `table.Find(block.Grid, …)`: it
    must be this cluster's record, this plan index, not `Claimed`; if not, the block is
    *left* and no world call is made. Else `Empty` or `Fill`.
  - **A datapad** costs nothing of its own and belongs to its block's unit: right after
    a `Fill` that answered `Done`, the table is asked the same again, then `AddDatapad`
    with the entry's title and body. *Added* when it answered true; *left out* when it
    answered false or threw, when the table said no, and when the `Fill` did not answer
    `Done`. The block stays *filled*. The story stays used.
  - A piece whose last block is done and a cluster whose last piece is done leave in the
    same call, also when the last unit is spent; the next is begun only with a unit left.
  - **A cluster whose record is gone while it is in the queue** is taken out: of the
    piece that was rolled and not finished, every block still to do counts as *left* and
    every datapad still to add as *left out*, from numbers kept at the roll, without
    going over the blocks again. Pieces not yet begun count nothing.
- **The lines.** Numbers in the invariant culture. A null log, or one that throws, loses
  the line and nothing else.
  - When a cluster leaves the queue, once, after `Pending` no longer has it:
    `Scrapyard: loot: cluster <id>: <n> filled, <n> emptied, <n> left, <n> datapads`,
    then `, <n> datapads left out` when that is above 0, then
    `, ended before its loot was done` when its record went with work outstanding. No
    line when no block was ever to be emptied or filled (no rule set, nothing matched,
    gone before its first roll). `Unload` writes none.
  - `Scrapyard: error: loot: cluster <id>: no usable container type '<name>'`, once per
    cluster and name; the name is noted before the log is called. Later fills with it
    are still tried and counted.
  - `Scrapyard: error: loot: cluster <id>, piece <index>, grid <id>, block <id>: <what
    was tried>: <reason>` for `Failed` and for a world call that throws, in one line
    (line ends in a reason are replaced); without the block for a listing, without grid
    and block for the missing rule set.
- `int Pending` (clusters in the queue, waiting or begun) and `bool IsPending(long
  cluster)`. No memory of clusters that are done.
- `Unload()` drops everything without a line and switches the queue off for good;
  again, or `Add` and `Update` afterwards, do nothing. Neither `Add`, `Update` nor
  `Unload` throws.
- Stated in the class comment: the budget bounds the number of blocks and pieces per
  tick, not the time; one piece's listing and roll are done in one go.

**Tests that must exist** (each asserts the world's whole ordered call list per tick
where it is about order or budget)

- `Add`: a plan without pieces, an anchor that failed, an anchor skipped: nothing
  pending, no call, no line. Outcomes `Added, Failed, Skipped, Added`: pieces 0 and 3
  are done, under their plan indices. The same id added during the wait and in the
  middle of a piece: the first tick and the progress stay; one listing, one line.
- The wait: added at T, nothing listed through T + 2, begun at T + 3; a part of an own
  split added to the record at T + 2 is in the roll; a second cluster behind a waiting
  head is not begun; a record still `Placing` waits.
- Budget 1, a piece of two blocks to do, the first with a datapad: tick one lists and
  rolls; tick two fills and adds the datapad; tick three does the second block and the
  cluster is gone from `Pending` and has its line in that same tick.
- A budget that spans two pieces and two clusters: where exactly the second cluster
  begins. A piece of more blocks than the budget.
- One unit each, and which of them says something: no rule set (`LootFor` null, also
  `Loot=""`), a key the content lacks (error), no grid of the piece left, nothing
  listed, nothing matched. No summary line for a cluster of only such pieces.
- Grids in the record in the order 2, 0, with two own-split parts in falling id order:
  listed 0, 2, then the parts by rising id; the record's list is as it was.
- The generator goes on from piece to piece: two pieces of five matching blocks each,
  one rule with `Fraction` 0.2, no datapads, `LootSeed` 1: the filled block is index 2
  in the first piece and index 1 in the second (a generator made anew for the second
  gives 2 and 2, the seed not stirred gives 1 and 0; work the numbers out once and
  write them into the test). The same with other budgets.
- Which rule set: a theme, the anchor's default and another mod's piece's default with
  three container names that differ; a piece in the theme, a piece of the other mod
  alone, a piece with its own `Loot`, a piece with `Loot=""`; the anchor's grid gone
  before the piece's turn. Asserted on the container names handed to `Fill`.
- The table between calls: a grid claimed in the record after the roll while another
  grid keeps the cluster alive (its blocks still to do get no call and count as left);
  a grid untracked; a claim made **inside** a world call, also between a `Fill` and its
  datapad (filled stays, the datapad is left out).
- Every answer of the table above for `Empty` and for `Fill`, each with the whole
  line, the unit it cost, no second try, and the next block still done.
- `Blocks` that appends two and throws, then a good grid: only the good grid's blocks
  are rolled; one error line.
- A world that throws in `Empty`, `Fill` and `AddDatapad`.
- The same missing container type over two pieces, another type, and the first again in
  a second cluster: three error lines; every such block tried and counted.
- Datapads: true, false, a throw, a `Fill` that did not answer `Done`, a block passed
  over by the table; *filled* stays; only datapads the roll gave count as left out; a
  story that did not arrive is not given again in the cluster.
- A record that goes after one of three rolled blocks, with one datapad still to add
  and a piece not yet begun: two more *left*, one datapad left out, the suffix once,
  the later piece never listed. A record gone during the wait: out, no line. Held ends:
  a record under `HoldEnds` is still there; after the release and its end it is gone.
- Bounded: three hundred clusters whose records are gone, and a piece of three hundred
  blocks on a grid claimed after the roll, each take `ContainersPerTick` per tick and
  come to an end.
- A null log; a log that throws on an error line and on a summary line: nothing
  escapes, nothing is tried twice, the next cluster is done.
- Loot off at 0 and below: `Add` takes nothing; a queue switched off with work pending
  does nothing and goes on when switched on again.
- `Unload` in the middle of a piece: no line, `Pending` 0, no further world call from
  `Update`, `Add` takes nothing, a second `Unload` does nothing.
- `used` across the pieces of one cluster and not across two clusters.

### Task 5: The game's side of an inventory

**Done (2026-12-13),** reviewed by Astra (by reading; it cannot run the game), 31
in-game cases. Built as written below, and every fixture of the cases ran as written.
Beyond it: `Empty` and `Fill` read the inventory back after `Clear()` and answer
`Failed` ("clearing it left N items in it") when anything is left, `Fill` then
generating nothing (a handler on `ContentsChanged` can put an item back during the
clear; a part of `loot-world` does it); a throw while the block is found answers
`Failed` ("looking it up failed, nothing was changed: …") in `Empty` and `Fill`. For
task 6: the shared helper `LootCase` in the testing mod (the hangar as a structure of
the case's own with `Loot` null, the site search, a grid of the case's own for placed
blocks, `Contents` as an inventory's text with whole datapad bodies, the sweep). The
two sites are fixed directions found on this test world, whose ground is rough
(roadmap, *Found in phase 9*).

Rewritten after Astra's review of this task's text (2026-12-13, thirteen findings). Astra
compiled every call named here against the mod's whitelist analyzer (read and compiled,
not run); the fixtures of the cases are proposals until they have run on the dev server.

**Files:**
- Create: `Game/Loot/GameLootWorld.cs`
- Test: two in-game cases, `loot-world` and `loot-datapads`, in `GameTestList.First()`
  before the cases that prepare the save, and under `[first]` in `tools/InGameCases.txt`

**What is built**

`GameLootWorld(Func<long, bool> isPlayer, Action<string> log)`, the game's `ILootWorld`,
game thread only. `isPlayer` is the one the tracker gets (`ScrapyardSession`: `id =>
MyAPIGateway.Players.TryGetSteamId(id) != 0`). It keeps nothing between calls: no grid,
block or inventory reference, no answer about owners, nothing of the tracker's table.
Every call new to the mod goes into the notes, marked as read or as run.

- **A grid** is found by `MyAPIGateway.Entities.GetEntityById` as an `IMyCubeGrid`; one
  that is missing, `Closed` or `MarkedForClose` is gone (the lookup can still give a
  marked one). Then its owners, afresh: `ClusterTracker.Claimed(grid, isPlayer)`.
- **`Blocks`** appends to `into` and leaves what is in it. `grid.GetBlocks(list)`
  without a predicate; each block read in a guard of its own; a block counts with a fat
  block that is not closed or closing and `HasInventory`. `LootBlock`: type and subtype
  from `BlockDefinition.Id` as `GameData` writes them, the grid's and the fat block's
  entity ids, `Min`. Only the new entries are sorted, by `Min.X`, then `Y`, then `Z`. A
  block whose reading throws costs that block:
  `Scrapyard: error: loot: grid <id>, block at (<x>,<y>,<z>): reading it: <whole text,
  one line>` through the world's log, with what could be read of it (the listing index
  when not even the position); the log is guarded, null allowed. Failing to get the
  grid's list or its owners is thrown on: the queue's guard takes the grid.
- **A block is found again** in `Empty`, `Fill` and `AddDatapad`: the listed grid as
  above; `GetCubeBlock(block.Min)`, and the slim block's own `Min` must equal it
  (`GetCubeBlock` answers for any cell of a larger block); its fat block not closed or
  closing, with the listed entity id (never 0), on this grid; `InventoryCount` above 0
  and `GetInventory(0)`. A block is never followed to another grid by its id.
- **The order in a call:** the grid, the block and its first inventory, the owners, for
  `Fill` the container type, and only then a change.

| What is found | `Blocks` | `Empty` | `Fill` | `AddDatapad` |
|---|---|---|---|---|
| Grid missing, no grid, closed or closing | nothing | `Gone` | `Gone` | false |
| Grid claimed by a player | nothing | `Claimed` | `Claimed` | false |
| Nothing at `Min`, or the block's `Min` is another | what is there now | `Gone` | `Gone` | false |
| Another fat block id at `Min` | the new block | `Gone` | `Gone` | false |
| Fat block missing, closed or closing | left out | `Gone` | `Gone` | false |
| The block is on another grid now | not on the old grid | `Gone` | `Gone` | false |
| No inventory | left out | `Gone` | `Gone` | false |
| Inventory is no `MyInventory` | listed | as usual | `Failed`, nothing cleared | as usual |
| Container type null, `Items` null or empty | | | `NoContainerType`, nothing cleared | |
| `Clear()` throws | | `Failed` | `Failed`, nothing generated | |
| `GenerateContent` throws | | | `DeselectAll()`, `Failed` | |
| Clean run, inventory empty | | `Done` | `NothingGenerated` | |
| Clean run, inventory holds an item | | | `Done` | |
| Datapad refused, or its amount did not rise | | | | false |
| Its amount rose by one | | | | true |
| Anything else the game throws | block's or queue's guard | `Failed` | `Failed` | thrown on |

- **`Fill`:** `MyDefinitionManager.Static.GetContainerTypeDefinition(name)` before
  anything is cleared; `IMyInventory.Clear()`; `((MyInventory)inventory)
  .GenerateContent(definition)`. The texts of `Failed` say what happened: "clearing it
  failed, some items may be gone: …"; "the inventory was cleared and filling it failed,
  it may be empty or partly filled: …" (after `DeselectAll()`, which resets the
  definition's shared selection state; if that throws too, both are in the text);
  "it was filled, and reading it back failed: …". Nothing is cleared or tried twice.
  The world writes no line for these; the queue does.
- **`AddDatapad`:** `MyObjectBuilderSerializer.CreateNewObject<MyObjectBuilder_Datapad>
  ("Datapad")` with `Name` and `Data`; its id from `GetId()`; `CanItemsBeAdded(1, id)`
  must say yes; `GetItemAmount(id)` before and after `AddItems(1, builder)`; true only
  when it rose by one. (`GetItemAmount` counts every datapad whatever its text, which
  is right for a rise by one in one call. `CanItemsBeAdded` knows nothing of item
  slots, `AddItems` answers nothing: hence the amounts.) What the game throws here is
  thrown on; the queue logs it.
- `Clear()` is the syncing call (read: it removes the items one by one on the server and
  marks the inventory's state for clients). Not seen with a client; the notes say so.

**The cases.** Both build their content in the case, as `SplitTest` does, spawn with a
runner and tracker of their own and **no queue**, call the world directly, write through
a log of their own and assert on its lines, and on success and on failure cancel their
jobs, take off every handler they hung on the game, unload tracker and runner and close
every grid they made, split parts and placed blocks' grids included. No count on the
session's table. A fixture that cannot be built as written here is reported, not bent.

What the example mod gives: the hangar `(NPC-SY) Hangar #01` has `CubeBlock/Freight2` at
`(-8,1,11)` (three rifle magazines and a medkit), `CubeBlock/Freight3` at `(-7,1,11)`
(three magazines) and `InteriorTurret/LargeInteriorTurret` at `(-3,1,9)` (ten
magazines); the case first finds out which live grid holds each. `ContainerTypes.sbc`:
`(NPC-SY)O2H2-LootContainer` gives only ice; `(NPC-SY)CargoContainer-LootContainer` has
27 kinds.

`loot-world`:
- **Listing:** the expected blocks with type, subtype, grid id, `Min`, and fat block ids
  that are live, not 0 and distinct; an entry already in `into` stays first; two blocks
  placed for the case with the same X and other Y and Z come in the right order.
- **Filling and emptying:** `Fill` with the ice type: `Done`, ice above 0 and nothing
  else. `Empty`: `Done`, no item; again: `Done`. An unknown type: `NoContainerType` and
  the inventory exactly as it was. A block not touched holds exactly what the prefab
  gave. (Contents are compared against copies taken before, not the live list.)
- **Two inventories:** an `Assembler/LargeAssembler` placed for the case
  (`IMyCubeGrid.AddBlock`), iron ingots put into its input and steel plates into its
  output, both checked, before any production can move them. `Empty` empties the input
  only. Input filled again by hand, then `Fill` with the ice type, which its constraint
  refuses (checked first): `NothingGenerated`, input empty, output as it was.
- **Not functional:** a `CargoContainer/LargeBlockSmallContainer` placed with build and
  integrity at 0.1: not functional, listed, `Fill` answers `Done` and it holds ice.
- **A filling that throws:** a handler of the case on the inventory's
  `BeforeContentsChanged` that throws (a) before the first removal: `Failed` with the
  clearing text, items still there; (b) only once the inventory is empty, so at the
  first item `GenerateContent` adds, on the 27-kind type: `Failed` with the filling
  text, no second try. For (b) the reset is shown: under `MyRandom.Instance.PushSeed`
  with a seed found in the case to select a kind that is not the last, the same seeded
  selection after the failed fill gives the same kind as before it (without
  `DeselectAll()` it would not). The handler comes off in a `finally`, and the case
  calls `DeselectAll()` itself when it cleans up.
- **A claim:** as `ClaimTest` does, a founder-owned functional block on the grid of a
  listed Freight block is given to the saved player identity
  (`ChangeOwner(player, MyOwnershipShareModeEnum.None)`); in the same update, before
  the tracker's next and without the case reading the owners first: `Blocks` appends
  nothing, `Empty` and `Fill` answer `Claimed`, `AddDatapad` false, contents as they
  were.
- **Gone:** on a grid nobody claimed: a Freight block's builder taken
  (`GetObjectBuilder(true)`, its `EntityId` set to 0), the block removed
  (`RemoveBlock(slim, true)`): the old listing answers `Gone`. The copy added at the
  same `Min`: another fat block id, given known contents; the old listing still answers
  `Gone` and the new block's contents stay; a fresh listing works on it.
- **Moved by a split after listing:** a listed block split off
  (`IMyCubeGrid.Split(new List<IMySlimBlock> { slim }, true)`): the new grid is there,
  the old one lives, the block kept its fat block id; with the old listing `Empty` and
  `Fill` answer `Gone` and `AddDatapad` false, the moved inventory untouched; a listing
  of the new grid finds it.
- **Closing:** a grid `Close()`d: at once (marked for close) and after it is gone,
  listing appends nothing, `Empty` and `Fill` answer `Gone`, `AddDatapad` false.
- **A block that cannot be read while listing** cannot be provoked in the game; that
  guard is read, and the notes say so.

`loot-datapads`:
- Title and body read back character for character (blank lines, a line of 200
  characters, non-ASCII). Two equal datapads: one stack of two, both answers true. Two
  with different text: two stacks, each with its own text.
- `MyObjectBuilder_Datapad.DATA_CHAR_LIMIT == DatapadText.MaxBodyLength` and
  `NAME_CHAR_LIMIT == DatapadText.MaxTitleLength`; a body of 1001 reads back as its
  first 1000 characters and a title of 251 as its first 250.
- Three refusals, each with its precondition shown before the world is called, each
  answering false with the contents unchanged: a Freight inventory filled with stone
  to what fits (`CanItemsBeAdded(1, datapad)` is false); an inventory with room whose
  constraint refuses a datapad (the assembler's input); an inventory with room and
  every item slot taken, where `CanItemsBeAdded` says yes and `AddItems` adds nothing
  (an inventory set up for the case with a small `MaxItemCount`; check the effective
  value the game gives it).
- Items are read with `MyInventory.GetItems()` (the interface's parameterless
  `GetItems()` is obsolete and a warning).

### Task 6: The runner, the session, what an admin sees

Rewritten after Astra's review of this task's text (2026-12-13, seventeen findings) and
cut in two: this task is the wiring, the word in `/sy clusters` and a case through the
session; task 7 is the interrupted cases and the reload.

**Done (2026-12-13),** reviewed by Astra (by reading), 2617 unit tests, 32 in-game
cases. Built as written below; the `GrainPlant` type gave one grain, as read. Beyond
it: the session's unload is one private `UnloadEngine`, used at the session's end and
by the failed start. For task 7: `LootCase.FirstSite` and `SecondSite` (the two sites,
shared by the loot cases, each case clearing its site before it ends) and the hangar's
contents from the prefab as `LootCase.Freight2Prefab`, `Freight3Prefab` and
`TurretPrefab`, written as `Contents` prints them. Seen in the run: the session's queue
now fills the containers of every cluster another case spawns through the session's
runner (a summary line each in the log, no error line).

**Files:**
- Modify: `Game/Spawning/SpawnRunner.cs`, `Game/ScrapyardSession.cs`,
  `Engine/Commands/ClusterList.cs`, `Game/Commands/CommandServer.cs`
- Test: unit tests for the line (`projects/ScrapyardUnitTests/Commands`); the in-game
  case `loot-filled`, in `GameTestList.First()` after `loot-datapads` and under `[first]`
  in `tools/InGameCases.txt`

**What is built**

- **`SpawnRunner`** has three constructors today: `(factory, tracker)` (production),
  `(factory, starts, tracker)`, `(factory, starts, tracker, log)`. The two-argument one
  gets an optional last `LootQueue loot = null`, the four-argument one the same as its
  fifth; the three-argument one stays as it is. The queue is kept in a readonly field.
  In `Update`, right after `_ended.Add(run); Left(run.Job);` and before the lines of the
  job's failures (so before every `Done` callback):
  `if (_loot != null) _loot.Add(run.Job.Cluster, run.Plan, run.Job.Outcomes);`, for
  every job that leaves there, whatever its state: `Add` itself passes over a plan
  without pieces and an anchor that is not `Added`, and takes a cancelled job whose
  anchor was. A record that ended at `Left` is taken by the queue and costs it one unit.
  **Not in `Left`, not in `Unload`.**
- **`ScrapyardSession`**, server only, in `BeforeStart` inside the existing outer `try`,
  after `Tracking` is made: one `Action<string> log` to `MyLog.Default
  .WriteLineAndConsole`, a `GameLootWorld(isPlayer, log)` with the `isPlayer` the
  tracker got, `Loot = new LootQueue(Content, Tracking.Table, world, new LootSettings(),
  log)`; `Loot` is handed to `Spawns`; then the director and the commands as today.
  `public static LootQueue Loot { get; private set; }`, with the life of `Spawns`.
  - `UpdateEngine`: the six-argument form stays and forwards to an eight-argument one
    with `LootQueue loot, Action<Exception> lootCaught` appended (null, null). After the
    runner's own try and catch, a queue that is not null is updated in a try and catch
    of its own. The session passes `Loot` and a delegate made once, with a new
    `Guard("the loot's update")` as the others have theirs. The director's budget and
    the runner's share do not change.
  - Unload, at the session's end and when the outer start fails half way: the director
    and its world, the tracker, the runner, the queue, in that order (as today, the
    queue last), **each in a guard of its own** and its static cleared whatever the one
    before did; the start's failure path has no guards today. A failure of the director's
    start alone leaves tracker, runner, queue and commands running, as today.
  - Nothing in `SaveData`, the table or its text changes.
- **`/sy clusters`.** `ClusterList.Lines` and `ClusterList.Unplaced` get an optional
  last `Func<long, bool> lootDue = null` and hand it to the private `Line`. For a record
  whose id it answers true, the line gets `[loot due] ` right after `cluster <id>: `,
  before the name (a reply is cut from its end when it is too long, and the name has no
  limit): `cluster 3: [loot due] Farm (ScrapyardExample), seed 110, …`. Else the line is
  as today. `CommandServer` gets the same optional predicate as its last constructor
  argument and passes it in all three places `Clusters` builds lines; the session gives
  `Loot.IsPending`. What an admin sees over a cluster's life: while its job runs,
  "being placed" and no word; from the job's end until its last block is done, the
  word; then the plain line. A cluster none of whose pieces has a rule set shows the
  word for the few ticks until the queue has looked: the word says the queue has not
  finished with it, not that anything will be put in.

**Unit tests:** the existing expected lines unchanged. A pending and a not pending id
together, each in the list with a position, the server's list and `Unplaced`; a theme
and a structure alone; a null predicate and one that says no; a record being placed;
order, the limit of ten, bearings, totals and the explaining lines unchanged; a pending
line with a very long name of multi-byte characters, fitted, still has the word.

**The case `loot-filled`,** through the session's own runner, tracker, queue and
commands (`ScrapyardSession.Spawns`, `.Tracking`, `.Loot`, `.Commands`); the session
updates them, the case updates nothing. The session's director is on and idle (no
player); the case does not touch it.

- **Content.** The session's queue reads the session's registry. The case builds its
  `LootRuleSet`s and `DatapadSet` in code (`Mod = "ScrapyardTests"`, ids of its own;
  `Key` and `At` follow; `LootRule.Number` from 1; `DatapadDrop.From` the set's `Key`),
  looks for a clash before it adds anything, adds them to `Content.LootRuleSets` and
  `Content.DatapadSets` with `Add`, remembers what it added and removes exactly that
  when it ends, by success, failure or exception, and only after its clusters have left
  the queue. Its structures are `LootCase`'s case-local hangar with `Loot` set to the
  rule set's key; nothing that is in the registry already is changed. Every wait has a
  deadline of the case's own that ends before the runner's time limit for a case (a
  case that the runner times out is not cleaned up by anyone).
- The hangar has three inventories: `CubeBlock/Freight2`, `CubeBlock/Freight3`, and the
  turret, which takes neither ice nor a datapad and is the block no rule names. Two
  spawns, one after the other, at the two sites `LootCase` has:
  - **First:** two rules that both name `Freight2` and `Freight3`. Rule 1: `Count` 1,
    the example's ice type. Rule 2: `Fraction` 1, the game's own `GrainPlant` type
    (read: exactly one kind, grain, fixed amount; **not run yet**: if it does not give
    what was read, report it and propose the nearest type that can be told from ice
    with certainty). Each with a datapad drop, chance 1, count 1, from one set of two
    entries with different titles and bodies. Expected: one Freight block holds ice
    above 0 and one datapad and nothing else; the other holds the grain and one datapad
    and nothing else; either way round; the two datapads are the set's two entries,
    each once, title and body whole; the turret is as it was.
  - **Second:** one ice rule for both Freight blocks with `Fraction` 0.5, no datapads.
    Expected: exactly one holds ice alone, the other is empty; the turret as it was.
- **Timing and the word.** In the job's `Done` callback the case notes whether
  `Loot.IsPending(id)` is true and the record is there and placed, and checks the notes
  outside the callback (a hand-over moved behind the callbacks would show). While the
  cluster is pending it takes the three inventories' `LootCase.Contents` and runs
  `ScrapyardSession.Commands.Run("/sy clusters", 0, replies.Add)` (as `CommandsTest`
  does): exactly one line begins with `cluster <id>:`, and it has `[loot due]`. It waits
  for `IsPending(id)` to be false, checks the inventories, runs the command again: the
  record's line is there without the word. The session's log is not read (a case cannot
  see it); the cluster's summary line is asserted in task 7's cases, which have a log
  of their own.
- Cleanup: the case's jobs cancelled, its grids swept, its sets out of the registry.
  It never unloads the session's tracker, runner or queue.

### Task 7: Interrupted loot and the reload

Written after Astra's review of task 6's text and corrected after its review of this
text (2026-12-13, six findings; every fixture found buildable by reading). The fixtures
are worked out from the code and have not run: two hangars 39 km apart as one job, the
exact ticks of the interruptions, and this hangar's round trip through a save are first
seen in this task's runs.

**Done (2026-12-13),** reviewed by Astra (by reading), 35 in-game cases (30 and 5). No
production code changed and no case found a fault in it. Every tick, count and line
below came out as written. Beyond the text: the case's `GameLootWorld` has an
`isPlayer` of the case's own that records its questions, and the claim part requires
that the world asked about the player during the queue's update at T+5 and never
before the change of owner (the line alone cannot tell a claimed block from one that
is gone); each case compares its queue's whole log after the queue's unload (three
lines, and none for the first reload case); the second reload case closes its grid in
its leaving phase, on success and failure alike, finding it through the saved record
when its note cannot be read and closing only a grid it can identify. `SplitTest`'s
`Measured` and `Direction` are internal for the split part.

**Files:**
- Test only: in-game cases `loot-interrupted` (`GameTestList.First()`, after
  `loot-filled`), `loot-not-after-load-first` (after it, **before** `table-saved-first`)
  and `loot-not-after-load-second` (`Second()`, after `table-saved-second`, before
  `second-session-spawns`); all three in `tools/InGameCases.txt`. The suite then has 30
  cases in the first session and 5 in the second. `LootCase` grows where needed (finding
  a block on the grid of one piece: two hangars in one cluster have the same `Min`s).
- No production code. If a case shows a fault in production code, stop and report.

**`loot-interrupted`:** everything of its own: a `ContentRegistry` with the case's sets,
table, tracker, runner (given the case's queue), `GameLootWorld`, a `LootQueue` with
`ContainersPerTick` 1 and a log the case reads. Per case tick: tracker, runner, queue,
in that order.

For all three cases:
- Every wait has a deadline of its own, and the deadlines leave time for the cleanup
  before `TimeoutTicks` (a case the runner times out is not called again).
- On success, failure and exception: the case's jobs cancelled, every runner, tracker
  and queue of the case's own unloaded, its grids swept (as `loot-filled` leaves: again
  each tick until none is left or its deadline). Nothing of the session is unloaded.
  The one exception: the first reload case, on success, leaves its one grid and record
  for the second.
- Between the three parts of `loot-interrupted`: every grid of the part before is
  closed, parts of a split and a claimed grid too, and at least one update passes
  before a site is used again (`LootCase.Site` asks the ground, not whether a grid
  stands there).
- A rule that is to take both Freight blocks has `Fraction` 1; a structure of the
  case's own has `Loot` set to its rule set's key.
- The queue's ticks, with T the table's tick at `Add`, budget 1 and nothing else in the
  queue: T to T+2 waiting; T+3 piece 0 listed and rolled; T+4 `Freight2`; T+5
  `Freight3`; T+6 piece 1 begun; T+7 and T+8 its two blocks. `Freight2` is first
  (lower `Min.X`), whatever the prefab file's order.
- The summary lines are compared whole, with the cluster's id, and exactly one per
  cluster: `Scrapyard: loot: cluster <id>: <n> filled, <n> emptied, <n> left, <n>
  datapads`.

- **A container on a part of an own split.** The prefab `Scrapyard Test Split` with the
  site, measure and processing of `SplitTest` (removing `DeleteThisBlock` splits it; the
  cargo container that is left is on the part that comes off). One ice rule, `Count` 1,
  for `CargoContainer/LargeBlockSmallContainer`. The placed record has the original and
  the part (`Grid` -1) under piece 0. The container (`Box`) is seen on the tracked part,
  empty, before its fill, and holds ice alone after the queue is through (T+4). Line: 1 filled, 0 emptied, 0 left, 0
  datapads; no error line. The case splits nothing by hand.
- **A piece closed before its turn.** One plan of two hangars: `LootCase.Site` called
  for `FirstSite` and for `SecondSite`, each piece keeping the matrix it got; the first
  is the anchor, the second is made a `PieceKind.Scatter` with `Parent` 0 (the relation
  as `HalfClusterTest` builds it; the sites are 39 km apart, which neither the job nor
  the piece's spawn asks about). The plan goes to the runner's `Spawn` as it is. Blocks
  are found by piece and grid first, then by `Min`. An
  ice rule for both Freight blocks of each, no datapads. Both outcomes `Added`. After
  the job's end and before T+3, piece 1's grid is closed; it leaves the
  record, piece 0 keeps the cluster. Then: both Freight blocks of piece 0 hold ice
  alone; the line says 2 filled, 0 emptied, 0 left, 0 datapads, without the "ended
  before" suffix and without an error (a piece gone before its listing counts nothing).
- **A grid claimed after the roll.** The same two-hangar plan, new. The case waits
  until piece 0's `Freight2` holds ice, `Freight3` still holds what the prefab gave, and
  the queue is pending (after T+4: the piece is rolled, `Freight3` is next). Then, in
  the next case tick and in this order: the tracker's update, once; a founder-owned
  functional block on piece 0 (the battery at (-3,1,3), chosen as `LootWorldTest`
  chooses) given to the saved player identity (`ChangeOwner`, as `LootWorldTest` does);
  the tracked grid's `Claimed` in the table still false (asserted, from the table
  alone: the case does not read the grid's owners itself); with no yield and no second
  tracker update in between, the runner's and the queue's update. So it is the world's
  fresh look at the owners that stops it, not the table. Right after: `Freight3` is as
  it was, to the item, and is still the same live fat block on the same grid (the line
  alone cannot tell a claimed block from one that is gone); `Freight2` still holds its
  ice. In the next tick the tracker's table has the claim. Then piece 1's two Freight
  blocks are filled; the cluster lives; the line says 3 filled, 0 emptied, 1 left, 0
  datapads; no error line and no line of its own for the claimed block.

**`loot-not-after-load`.** What is there: `table-saved-first` and
`session-handover-save` prepare, `half-cluster-saved-first` takes the last id and makes
the one save; `table-saved-second` asserts the next id and its own Farm, not a count.

- **First part.** A runner of the case's own (`PieceFactory` with
  `ScrapyardSession.Prefabs`, a placeholder pool of its own) on **the session's
  tracker**, given a queue of the case's own over `ScrapyardSession.Tracking.Table`
  with a registry of the case's own, a `GameLootWorld`, budget 1. The case steps its
  runner and its queue only; the session steps its tracker (a second tracker on that
  table, or a second update of it, would run the clock twice). The session's queue
  never hears of this cluster (asserted: `ScrapyardSession.Loot.IsPending(id)` false).
  One hangar; one rule filling both Freight blocks with ice (`Fraction` 1) with
  `Datapads` of chance 1 and **`Count` 2 to 2** (the count is per rule: with 1 the one
  datapad could fall to `Freight3`), from a set of
  two entries of positive weight whose bodies have several lines with LF and only characters of the Basic
  Multilingual Plane (the XML sector file, should the server ever load it, keeps
  those). During the wait: the three inventories are what the prefab gives
  (`LootCase`'s three texts). Then the case stops the moment (T+4)
  it sees `Freight2` with ice above 0 and exactly one datapad, one of the two entries
  whole, and nothing else, `Freight3` and the turret as they were, and its queue still
  pending; any other first
  change, or its deadline, fails it. It steps its queue no further, unloads its runner
  and its queue, and **leaves the hangar and the record**. Into `SessionNotes`, under
  `loot-not-after-load.*`: the cluster's id, the grid's entity id, each block's `Min`,
  type, subtype and fat block id, and each inventory's `LootCase.Contents` (ids and
  the `Min`'s components as invariant whole numbers). It saves
  nothing and takes no further id. On failure it cancels, unloads its own and sweeps
  its grids.
- **Second part.** The grid's id is read from the notes first and kept, so that a
  note that cannot be read does not keep the grid from being closed. From the notes:
  the record by its id, placed and counting, with the
  noted grid under piece 0; the grid by its entity id; each block at its `Min` with its
  type and fat block id. On entry and through 120 more ticks: the same record and grid,
  each inventory's `Contents` equal to its note, `ScrapyardSession.Loot.Pending` 0 and
  not pending for this id. The notes themselves must say `Freight2` filled, `Freight3`
  as the prefab gave it, the turret as it was. Then the noted grid is closed (on
  success and on failure), and after a tracker update the record is gone. No id taken,
  no count on the table.
- What this shows and what it does not: the partly filled inventories come back as
  noted and stay so through the time the case watches, and the session's queue is
  empty through that time. It does not show that nothing tried to go on with the loot
  before the case's turn (more than 300 ticks after the load), and the loaded session
  has neither the case's structure nor its rule set, so such a try might leave no
  trace. That the session makes a new, empty queue at load and saves nothing of it is
  read (`BeforeStart`, `SaveData`, `TableText`) and said in the review of the phase.
- The time limit of 590 s is one clock over both sessions; the last run's two sessions
  took about 200 s together, and these cases add a few seconds.

### Task 8: A processing rule that clears inventories

Hendrik's decision after the review of the whole phase (2026-12-13). As built in tasks
3 to 7, every block a loot rule matches is cleared on the live grid, a few ticks after
its spawn, and a block matched but not picked stays empty. MES and LiteNPCSpawner do it
otherwise (read in the reference add-ons): their loot only adds, and clearing is a
switch of its own that empties the prefab's data before the spawn; the old Scrapyard
content used neither clearing nor names, and eleven of its prefabs carry datapads
placed by hand. So from here: **loot never takes anything out of an inventory** (task
9), and an author who wants containers to start empty says so in a processing rule
(this task). Nothing a player put into a container between the spawn and the fill can
be lost then.

The text was reviewed by Astra (twelve findings) and cut in two on its advice: this
task leaves the loot as it is, and the suite passes after it.

**Done (2026-12-13),** reviewed by Astra (by reading), 2638 unit tests, 36 in-game cases
(31 and 5). Built as written below, with these differences: messages number a rule
within its kind as `rule 2: <ClearInventories Type="X">` (the element is in the text
already); `ProcessingRuleSet.Rules` is now `RemoveBlocks`, beside `ClearInventories`,
and both rule classes are a `BlockSelector`; the case makes its own grid twice, as
written and cleared, and asserts the cleared data itself before the grid is made.
Beyond the text, from the review: the scan for unknown names lets only `xsi:type`,
`xsi:nil`, `xsi:schemaLocation` and `xsi:noNamespaceSchemaLocation` through (a selector
written as `xsi:Subtype` was let through, dropped by the serializer, and would have
made a rule clear everything). Not run: seven of the eleven fields of their own
(the case's grid has a connector and a gas generator), and a gun's loaded ammunition
(the hangar's turret is built to 46% and has none, cleared or not).

**Files:**
- Modify: `Engine/Content/Xml/ProcessingXml.cs`, `Xml/KnownNames.cs` (`Children` and
  `Repeatable`), `UnknownNameScan.cs` (the cost of the new element, beside
  `RemoveBlocks`), `Definitions/ProcessingRuleSet.cs`, `DefinitionBuilder.Sets.cs`,
  `ContentValidator.Prefabs.cs`, `ContentValidator.Measure.cs`,
  `ContentValidator.Sets.cs`; `Engine/Prefabs/BlockRemoval.cs`, `PieceMeasure.cs`,
  `PieceMeasurer.cs`; `Game/Spawning/PieceBuilder.cs`
- Test: unit tests of all of these, the complete-content fixture
  (`projects/ScrapyardUnitTests/Content/Complete`, its XML and `Expected.txt`: every
  element and attribute of the schema must occur there, and the registry's dump has the
  measure); the new in-game case `processing-clears`, in `GameTestList.First()` right
  before `loot-world` and at the same place in `tools/InGameCases.txt` (31 cases in the
  first session then); `LootCase`

**The rule**

```xml
<ProcessingRules Id="StartEmpty">
  <ClearInventories Type="CargoContainer" />
  <ClearInventories Type="CargoContainer" Subtype="LargeBlockSmallContainer" Name="Spare parts" />
  <ClearInventories />
</ProcessingRules>
```

- `<ClearInventories>` has the selectors of `<RemoveBlocks>`: `Name`, `Type`, `Subtype`.
  Every selector that is set must be the block's, letter for letter (no wildcard, no
  "contains": Hendrik); the matching is one routine for both kinds of rule, not a copy.
- **A rule with none of the three attributes matches every block of the piece**
  (Hendrik); not an error, unlike a `<RemoveBlocks>` without one.
- A rule that writes selectors and leaves every one of them empty (`Type=""`) is an
  error: an attribute emptied by mistake must not become "everything". With at least
  one selector not empty, an empty one is "not set", as for `<RemoveBlocks>`.
- A mistyped attribute (`Typ="X"`) is an unknown name and costs the set, as for
  `<RemoveBlocks>` today (confirmed by reading); a test shows it for the new element.
- A mistake in a clearing rule costs the set, as one in a removing rule does. The two
  messages that explain a rejected set speak of blocks a piece "is meant to lose"
  (`DefinitionBuilder.Sets.cs`, `ContentValidator.Sets.cs`); they are worded for both
  kinds, and the tests of the exact texts follow.
- A set may hold rules of both kinds in any order (two repeatable element lists; the
  order between the kinds means nothing). Rules are numbered within their kind in
  messages ("ClearInventories rule 2"); a test with removing and clearing rules
  alternating shows that a warning names the rule meant.
- A clearing rule with a `Type` or `Subtype` the game does not know gets the warning a
  `<RemoveBlocks>` gets; none for a rule with a name only or with no selector. A rule
  matches blocks without an inventory too and does nothing to them, without a word.
- The rules of every set a structure names apply together.

**The measure and the build**

- `GridMeasure` gets a list of the blocks to clear, beside `Removed`: the blocks'
  indexes in the file, ascending, each once. A block that is removed is not in it. It
  has the unknown blocks of a grid that is spawned, and is empty for a grid that is not
  spawned. Clearing changes nothing else of the measure.
- `PieceBuilder.Build` empties those blocks in its copy of the prefab's data, before it
  takes out the removed ones (the indexes are the file's). The copy is a full one (the
  game's `Clone` goes through serialization; read), so the prefab the game holds is not
  changed.
- **What is emptied** in a block's data, read in the decompiled game by Astra and to be
  checked again where the code is written:
  - the `Items` of every `MyObjectBuilder_Inventory` in the block's component container
    and in inventory aggregates, at any depth;
  - the inventory fields the game's blocks still read when they are made: a production
    block's `InputInventory` and `OutputInventory`; the `Inventory` of collectors,
    conveyor sorters, gas tanks, reactors, connectors, ship tools, drills, gas
    generators, missile launchers, gatling guns and turrets. These also when the block
    has no component container. A field left filled can undo the cleared component.
  - The inventory's own data stays (its id, limits, flags, the aggregate's shape); only
    the items go.
  - **Not touched:** a cargo container's `ContainerType` (the game fills from it only
    when a spawn asks for random cargo, which the engine's spawns do not); a block's
    construction stockpile; a gun's loaded ammunition, a tank's gas, a battery's
    charge. A cleared reactor or gas generator starts without fuel or ice: the design's
    text says so (task 11).
  - Whether every builder type needed is open to a mod script is found when it is
    written; what is not, is reported, not worked around.

**Unit tests:** XML and builder (each selector, all three, none, selectors all empty,
both kinds alternating, a mistyped attribute, an unknown block type, the two reworded
messages); the measure's list (a block matched by two rules once, a block both removed
and cleared, several grids, a grid that is not spawned, an unknown block, the order).
What is emptied in a builder cannot run in the unit tests (game types): it is shown in
the game.

**The case `processing-clears`** (a runner of its own, no loot queue):

- `LootCase.HangarStructure` gets a form that takes processing rules of the case's own
  and brings them into the measure through the production routines, before the prefab
  is let go; the form without rules stays as it is.
- The case holds the hangar's prefab (`ScrapyardSession.Prefabs.Acquire`) from before
  its first spawn to its cleanup, also on failure, and notes the three inventories'
  items in the game's own data. After every build and at the end, that data is as
  noted. (A later spawn alone would not show it: a prefab let go is read anew.)
- Three spawns at the loot cases' first site, each closed and gone before the next:
  `<ClearInventories />`: all three inventories empty; `<ClearInventories
  Subtype="Freight2" />`: `Freight2` empty, `Freight3` and the turret as the prefab
  gives them; no clearing: all three as the prefab gives them (`LootCase`'s texts).
- A grid of the case's own, built from data the case writes, cleared through
  `PieceBuilder`'s routine and then made: a block with items in a nested aggregate, an
  assembler with items in input and output, a block that has its items only in the old
  field, and one that has them in both. All empty after. If such data cannot be written
  from a mod script, say which and show the rest.
- What is seen of the turret after its inventory was cleared (it keeps loaded
  ammunition, by reading) is noted, not asserted.
- Cleanup and deadlines as the other loot cases have them.

**Not in this task:** the loot (it still clears what it fills, until task 9) and the
example content.

### Task 9: Loot only adds

After task 8. From here the loot takes nothing out of an inventory.

**Done (2026-12-13),** reviewed by Astra (by reading), 2634 unit tests, 36 in-game
cases. Built as written below; no recorded draw changed (Astra compared the roll with
the one before, line by line). Dropped: the six rows of answers to `Empty`, and in
`loot-world` the handler that put an item back and the one that threw during a clear.
Beyond the text, from the review: `loot-world` fills an assembler from the game's
`BasicIngots` (the input gains, the output stays: the first inventory is the one
filled), and shows the "less than before" answer with a handler that takes 2200 stone
out once the ice arrives (`Failed`, both sums in the text). The example's four cargo
containers were empty in their prefabs already, so its new rule changes nothing that
is seen today.

**Files:**
- Modify: `Engine/Loot/PieceLoot.cs`, `LootRoll.cs`, `ILootWorld.cs`, `LootQueue.cs`;
  `Game/Loot/GameLootWorld.cs`; the example's `Scrapyard/Manifest.xml`
- Test: the unit tests of the roll and the queue; the in-game cases `loot-world`,
  `loot-datapads`, `loot-filled`, `loot-interrupted`, `loot-not-after-load-*`

**The roll**

- `LootAction` is `Untouched` or `Filled`; `Emptied` is gone. A rule's candidates are
  the blocks it matches that no rule has filled yet, as today; those it does not pick
  stay `Untouched` and remain candidates of later rules.
- **The draws do not change.** The same generator gives the same picks and stories.
  A rule with a count of 0 still takes its one draw for the count when it has
  candidates, a fraction of 0 takes none, and neither draws for datapads; such a rule
  picks nothing, makes no work, and leaves its candidates to later rules.
- The warning for a rule that fills nothing already says only that
  (`ContentValidator.Warnings.cs`); it stays.

**The game's side**

- `ILootWorld.Empty` is gone. `Fill` finds the block as today (grid, `Min`, fat block
  id, first inventory, claim), looks up the container type, and calls `GenerateContent`
  on what is there. Nothing is removed, before or after.
- `NoContainerType` stays for a type that is missing or has no items.
- **`Done` or `NothingGenerated`:** the amounts of all the inventory's stacks are
  summed right before and right after `GenerateContent`, exactly (the raw values of
  the fixed-point amounts in a sum wide enough for them, if a mod script may; else
  said). More after: `Done`. The same: `NothingGenerated`. Less: `Failed`, with what
  was seen. A count of the stacks, the volume or an event are not enough: the game
  tops up a stack that is there.
- **What the game's generation does on a filled inventory** (read): for each kind it
  draws an amount; when the inventory already holds at least one of that kind it takes
  what is there off the amount, and may add nothing; it cuts what it adds to the room
  left. So a fill adds **up to** what the type says of each kind, and a container that
  holds enough of everything gets nothing. This goes into the design (task 11).
- `Failed` stays for a block that cannot be looked up, an inventory that is not the
  game's own class, and a throw; its texts no longer speak of clearing ("filling it
  failed, some items may have been added"; "reading it back after the fill failed").
  `DeselectAll()` after a throw stays.

**The queue**

- A piece's work is its filled blocks, one unit each; beginning a piece and a head
  whose record is gone cost what they cost today. A piece none of whose blocks is
  picked is done with its beginning unit, and a cluster with no picked block writes no
  line, as a cluster without work does today.
- The line: `Scrapyard: loot: cluster <id>: <n> filled, <n> left, <n> datapads[, <n>
  datapads left out][, ended before its loot was done]`. **Filled:** picked blocks
  whose fill answered `Done`. **Left:** picked blocks that got nothing, were gone or
  claimed, had no usable type, failed, or were still to do when the record ended (a
  failed fill may have added some items). Blocks not picked count nowhere.
- `NothingGenerated` counts as left and the story meant for that block is left out. A
  story that was rolled is used, whatever becomes of its block; it is not given to
  another.
- The error texts lose their emptying branch. Nothing else of the queue's contract
  changes: the wait, the budget, the table asked before every call, unload, the word in
  `/sy clusters`.

**Unit tests:** every test that used a rule with a count of 0 as work that is done
(the last unit of a tick, the claims, the 300 blocks of the budget, the four-call
fixture of unload and re-entry: `LootQueueTests` around lines 387, 605, 882, 1049) gets
picked fills in its place, so that what it showed of the budget, claims, exceptions and
re-entry is still shown. New: a piece with nothing picked (no call to the world, no
line, done after its beginning unit). The datapad counting test ends with `4 filled, 3
left, 1 datapads, 4 datapads left out`. Tests of emptying as such are dropped, each
with a word why in the report.

**In-game cases**

- `loot-world`: unknown type, unbuilt block, stale identity, split, claim and closing
  stay. The emptying calls and the handler that puts an item back during a clear go.
  The parts that relied on a clear before the fill (the replaced block, `SplitOff`
  expecting nickel alone, `Claim` expecting cobalt alone) set their inventories up
  themselves or compare with what was there. The throwing handler (`ThrowsWhileFilling`
  and the seeded proof that the selection is reset) stays, armed for the first item
  added to an inventory the case set up, not for an empty one. New: a fill into an
  inventory holding something else keeps it and adds; a stack already there grows
  without a second stack; a type whose draw is already there in full answers
  `NothingGenerated`; so does a fill with no room; the assembler's refused ice leaves
  its 50 ingots and 20 plates.
- `loot-datapads`: its first `Empty` call goes; its own set-up of `Freight3`, the slots
  container (the real `MaxItemCount` read back) and the assembler stays.
- `loot-filled`: the first hangar's structure clears `Freight2` and `Freight3` by
  processing (`Subtype`; they are `CubeBlock`s, not cargo containers), so while its
  loot is due both are empty and the turret is as the prefab gives it, and after it
  holds ice and a story in one, grain and the other story in the other, nothing else.
  The second, `Fraction` 0.5 and no clearing: while due all three as the prefab gives
  them; after, one Freight block holds that and ice, the other exactly that.
- `loot-interrupted`: the hangar checks and the wait for `Freight2` become "what the
  prefab gave, and ice"; the split's box starts empty and keeps its check. The ticks
  stay (T+4, T+6, T+8); the lines are `1 filled, 0 left, 0 datapads`, `2 filled, 0
  left, 0 datapads`, `3 filled, 1 left, 0 datapads`.
- `loot-not-after-load-*`: the stop is `Freight2` with its two prefab stacks, ice above
  0 and exactly one whole story; the rest as it is.

**The example content** (Hendrik, 2026-12-13): the `StripLegacyHelpers` set in
`Scrapyard/Manifest.xml` gets `<ClearInventories Type="CargoContainer" />`, with a
comment saying why (loot adds to what a container holds). Its cargo containers start
empty then, also those no loot rule names, and those of `ScrapyardExampleAddOn`, whose
defaults name the same set; turrets, cockpits, the hangar's Freight blocks and the
oxygen generators keep what their prefabs give (a generator's ice is topped up).
Nothing else of the example changes. If a case that spawns example structures asserts
something this changes, say so in the report.

### Task 10: What the review of the phase found in the content rules

From Astra's review of the whole phase (2026-12-13, thirteen findings). Finding 4 (a
player's deposit lost) became tasks 8 and 9. This task takes the small ones Hendrik
agreed to, and his decision on finding 2: **a datapad that may be too large for the
game's network packet is an error at content load.** Findings 6 to 8, the diagnostics
of 9 and the tests of 11 that need a client go to the roadmap (task 11). The text was
reviewed by Astra (five findings, and the packet's sizes worked out from the game).

**Done (2026-12-13),** reviewed by Astra (by reading), 2673 unit tests, 36 in-game
cases. Built as written below, with these differences:
- The warning for an entry of weight 0 is given in the validator's last pass
  (`WarnWhatNeverDoesAnything`), for the sets left in the registry, so that a set
  thrown out whole (a duplicate id) says nothing. `DatapadEntry.Number` carries the
  entry's place in the set as written.
- From the review: the title's length, the bytes and the characters outside the plane
  are measured on the title as written, also a blank one (no title counts as 0
  bytes), and the body is checked for such characters before cleaning, so that a
  missing title or a refused placeholder hides no other error.
- A lone surrogate cannot come from a file: the XML reader refuses the file. A test
  shows that; `HasSurrogate` is tested directly.
- The testing mod has a container type of its own without items
  (`mods/ScrapyardTests/Data/ContainerTypes.sbc`, `ScrapyardTests-WithoutItems`), so
  that `prefab-data` sees the game data's three answers. The game itself has no such
  type.
- The reply is `Engine/Commands/SpawnReply.Lines(plan, job, rejection)`; a spawn that
  added no piece names no cluster.

**Files:**
- Modify: `Engine/Content/DatapadText.cs`, `DefinitionBuilder.Sets.cs`,
  `ContentValidator.Warnings.cs`, `ContentValidator.Prefabs.cs`,
  `Engine/Prefabs/IGameData.cs`, `Game/Prefabs/GameData.cs`,
  `Game/Commands/CommandServer.cs` (and a formatter of the reply in
  `Engine/Commands`, so that it can be unit tested)
- Test: unit tests of the content rules (`LootAndDatapadTests`, `ContentValidatorTests`
  and the fixtures that name loot rule sets without rules), `FakeGameData` and what
  uses it, the reply's formatter; in the game `loot-datapads`, `commands-spawn`
  (`CommandsTest`), `PrefabDataTest` if the game data's interface changes for it

**Datapad limits**

- Two limits are told apart from here: what the game's data keeps (a body of 1000 and
  a title of 250 UTF-16 units, `MyObjectBuilder_Datapad`'s constants), and what a
  datapad of ours may be.
- **A body is at most 999 UTF-16 units** (`DatapadText.MaxBodyLength`). Read by Astra,
  to be read again where the code is written: the datapad's edit screen
  (`MyGuiDatapadEditScreen.RecreateControls` calls `MultilineTextChanged` as it opens)
  writes at most `DATA_CHAR_LIMIT - 1` units and shows what came back, and OK saves
  that. A line break is one unit. **The title stays at 250**: its text box has the
  limit without the subtraction.
- **Title and body together are at most 900 bytes in UTF-8**
  (`Encoding.UTF8.GetByteCount` of the title plus that of the cleaned body; a constant
  of its own in `DatapadText`). Longer is an error and the entry is left out. Why (read
  by Astra, not seen in a run): a new inventory item goes to the clients that have the
  grid in one state packet (1200 bytes with Steam, 1170 with EOS), is never divided,
  and one that does not fit is held back and tried again before anything newer of that
  inventory. Worked out from the game's writers twice, the second time with the game's own
  serializer run on made-up items (Astra): a packet with nothing else in it has room
  for 1039 bytes of the two texts with Steam and 1009 with EOS at the largest header,
  1001 with EOS when everything that can be added is (best case 1070 and 1040). 900
  leaves about 100. An item that does not fit is tried again for ever, with no line in
  any log, and holds back every later change of that inventory for that client. The
  game itself has the fault: a player can type a datapad of 3747 bytes. A body of 900
  bytes beside a title of 250 units, each with its own allowance, would be up to 1650
  bytes and too much. What reading cannot settle is delivery under lasting traffic: a
  packet is shared, and nothing in the game keeps a whole one free for an item that
  needs it. To be measured with a real client (roadmap).
- **All three limits stay as checks of their own** (Hendrik): today the bytes are
  reached before a body's 999 units, so that check cannot be the only one to fail; it
  stays for the day the byte limit is raised, and a comment at the constant says so,
  so that nobody takes it out as dead.
- The error says the bytes found and the limit, that this is about what the game sends
  to a client at once, and that an ASCII letter is one byte, `ä` two and `界` three. An
  entry that breaks several limits gets an error for each.
- **A character outside the Basic Multilingual Plane** (an emoji; any surrogate code
  unit, paired or alone: `DatapadText.HasSurrogate`) in a title or a body is an **error**
  and the entry is left out (Hendrik, 2026-12-13; it was a warning since task 2). Why
  (read by Astra, not seen in a run): the game's network writer
  (`BitStream.WritePrefixLengthString`) announces the string's UTF-8 length and then
  encodes it in chunks of 42 UTF-16 units; a pair that falls on a chunk's edge is
  written as two replacement characters, two bytes more than announced, and the client
  misreads what follows in that inventory update. A short datapad can do it. The error
  says that the game cannot send such a character to a client safely and that the XML
  sector file loses it too; one error for the title and one for the body. Where the
  pair sits is not asked: the chunk size is the game's own business.
- Every story of the example mods and of the tests' content was measured by Astra (the
  largest is 402 bytes, in `loot-datapads`): none has to change.

**Warnings and errors at load**

- A datapad entry that is accepted and has a weight of 0: a warning, "its Weight is 0,
  so it is never picked", as a pool's entry gets, with the entry's number and title as
  written. An entry left out for an error gets none. 0 stays a weight that may be
  written.
- A `<Datapads>` drop whose set has entries but none of a weight above 0: a warning
  that the rule drops no datapads, in the place of the one for a set without entries
  (never both); the warnings for a count or a chance of 0 stay beside it.
- A loot rule set that something names and that has no rule at the end of the
  validation, written so or emptied by errors: one warning that it fills nothing.
  "Names" is what `WarnUnreferenced` collects (structures, themes, structure profiles
  also when unused, a mod's defaults; references across mods qualified). The warning is
  given in `WarnWhatNeverDoesAnything`, also when the set's mod had errors, and not for
  a set nothing names. The set and what names it stay.
- A loot rule whose container type the game has but which holds no items: an error,
  and the rule is left out, in `CheckContainerTypes` beside the missing type, with a
  text of its own. The game data answers one question with three answers (missing,
  without items, with items) in the place of `HasContainerType`; a definition whose
  items are null counts as without items. The rule that is left out gets none of the
  later warnings. The queue's own guard for such a type at fill time stays.
- Not done: telling at load whether a block a rule names has an inventory at all.

**The spawn commands' reply.** The last line of a spawn that added at least one piece
names the cluster, before the first failure: `spawned 17 pieces as cluster 12`,
`spawned 3 of 17 pieces as cluster 12: <first failure>`. A spawn that added none keeps
its line as it is today, without an id (no record stands then). One piece stays "1
piece". The id is the job's, written invariantly. It is the id in the cluster's loot
line and, while the cluster lives, in `/sy clusters`.

**Unit tests**

- Limits: a body of 999 units of ASCII gets the byte error alone, one of 1000 both
  errors (with the byte limit at 900 no body of 999 units can pass, so the unit limit
  is shown by which errors are given); a title of 250 and
  of 251 units with a short body; 900 and 901 bytes together after cleaning, with
  ASCII, with two-byte and with three-byte characters, with line breaks and with
  doubled braces; title and body sharing the bytes. The existing tests that expect a
  body of 1000 or of 999 units to pass are brought to this.
- Outside the plane: an emoji in the title, in the body, in both; a lone surrogate; a
  text of only BMP characters with umlauts and CJK (accepted, no line). The tests that
  expect the old warnings are brought to the errors.
- Weights: a set of mixed weights, one all 0, one without entries, one emptied by
  entries left out, an entry without a written weight; each with the exact warnings
  and their count.
- Rule sets: a named set without rules, one emptied by its last rule's missing type,
  one emptied by a type without items, an unnamed empty set (silent), a set where one
  rule stays (silent); `ContentValidatorTests` around line 377, whose two empty sets
  would now warn, gets rules so that it still shows what it showed. `FakeGameData`
  gets a type without items and keeps what it allows today.
- The reply: all pieces, some, one, none, a plan without pieces, a cancelled job
  without a failure text, a long id, a failure with multi-byte text fitted to the wire.

**In-game cases**

- `loot-datapads`: its check of the limits compares the game's constants with the
  game's limits (1000 and 250) and keeps the cut of an over-long item at those; the
  mod's limits (999, 250, 900) are named beside them. A new story of exactly 900 bytes
  goes in and comes back whole. The multilingual story stays; if it or any other
  story of a case holds a character outside the plane, that character goes and the
  report says so.
- `commands-spawn`: the exact replies get the id, taken from the record the command
  made, in each round on its own.

### Task 11: The run by hand and the documents

**Done (2026-12-13).** Before the run Hendrik asked for a second review of the whole
phase by Astra (at `d37db4d`, by reading): nothing to fix before the run. Of its three
points for the phase he left two as they are (a clearing rule written with `xsi:nil`; a
game localization token in a datapad's text) and sent the third, stronger assertions in
`processing-clears`, to the roadmap with the points that can wait. He confirmed that a
gas tank is a block like another and that a full container gets no special handling.
His run in single player, by the list in the handoff (section 6, point 2): all looks
good. No second client was involved: that an inventory's change reaches other clients
is the game's own and needs no confirming (Hendrik). The documents were brought to what was
built, and the handoff after phase 9 replaces the one after phase 8.

Hendrik's run in single player: the containers of a director's cluster, a datapad read
in the game, a structure spawned alone; if a second client is at hand, an inventory
watched while it is filled. Then the documents as built:

- Design: `<ClearInventories>` as processing before the spawn (its selectors, the rule
  without one, what it empties and what it leaves, a reactor without fuel), and that
  processing runs whether or not there is loot. Loot adds to a block's first inventory
  and takes nothing out; a fill tops up what is there; a rule that picks nothing;
  `NothingGenerated`; the line. No sentence on emptied blocks survives.
- Design §4.1: the entry limits and the warning in the validation list. §4.2: loot without a theme in both descriptions
  of which loot applies, the rounding of `Fraction`, a later rule's share counted from
  what is left, what happens when a set runs out, a datapad that finds no room. §5.2 and
  §9: the plan repeats, the loot does not; the word in `/sy clusters`; a structure alone.
  §7 point 2: the first inventory, when a cluster is filled, the claimed
  grid, blocks found again. §8: nothing of loot is saved, a piece may stay half filled;
  "Later the record also says…" loses its loot sentence and **keeps** the signal field.
  §9 logging and §10: the cluster's line, the outcomes, loot off, containers per tick and
  the measured cost of a whole update.
- The notes: *Loot* as built; *Persistence* no longer expects loot due at a load.
- The roadmap: the phase 9 points struck with what became of them; `CountMax` excluded
  into phase 13's list. From the review of the phase: the datapad's byte limit measured
  with a real client, and a client reading a generated datapad; the cost of a large
  piece's listing and roll; an exception in a game lookup during validation that empties
  the registry; content generations under a live reload; diagnostics that say why one
  container got nothing; a theme's and a director's cluster through the session's loot
  in a case.
- The handoff. Then the review of the whole phase.
