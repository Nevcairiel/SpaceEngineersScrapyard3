# Phase 9: Loot and Datapads Implementation Plan

> **Written 2026-12-13.** Task 1, the spike, is done; its findings are below and in the
> notes (*Loot*). Tasks 2 to 7 were written out after it and after Hendrik's answers, and
> rewritten after Astra's review of the plan (19 findings). Tasks 2 and 3 are done. No
> question is open.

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
  finished at load; it is brought to this in task 7.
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
  brought to this in task 7.
- **An admin sees that a cluster's loot is still due** in `/sy clusters` (task 6); nothing
  else of loot is shown or switched by a command.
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
  client in task 7 at the earliest).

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
  guard against a block saved empty. (A filling that throws after the emptying does leave
  the block empty; there is no way back, it is logged.)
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

**Files:**
- Create: `Engine/Loot/LootQueue.cs`, `Engine/Loot/ILootWorld.cs`,
  `Engine/Loot/LootSettings.cs`
- Test: `projects/ScrapyardUnitTests/Loot/LootQueueTests.cs` with a fake `ILootWorld`

**What is built**

- `ILootWorld`, what the queue asks of the game. No call of it throws for a block that
  is gone; each answers with an outcome.
  - `Blocks(grid, into)`: appends the `LootBlock`s of one grid (entity id), sorted by
    `Min`. A grid that is gone, closing or claimed lists nothing. One call per grid, so a
    call that throws costs that grid only.
  - `Empty(block)` and `Fill(block, containerType)` answer with an outcome: *done*
    (emptied; or filled and it holds an item), *nothing generated* (emptied, the game
    put nothing in), *gone* (grid or block not found as listed, or closing), *claimed*
    (the grid's owners read afresh), *no container type* (not there or without items;
    nothing was emptied), *failed* (with the text). `Fill` empties and fills in one call.
  - `AddDatapad(block, title, body)`: true only when the item was seen to be there
    afterwards.
- `LootSettings`: `ContainersPerTick` 25 (task 1: 50 take 0.4 to 0.7 ms), with a doc
  comment; 0 or below is loot off: `Add` takes nothing and `Update` does nothing.
- `LootQueue(content, table, world, settings, log)`:
  - `Add(cluster, plan, outcomes)`: every piece whose outcome is `Added` becomes due, in
    the order of its index, with the tick it was added at (`table.Now`). Kept of the
    plan: the theme, the loot seed, each due piece's structure. Nothing is added when
    the anchor's outcome is not `Added`, when the cluster is already in the queue, when
    loot is off, or after `Unload`.
  - `Update()`, once per tick, after the tracker's and the runner's. Clusters first in,
    first out; one budget of `ContainersPerTick` for the whole call, shared by pieces
    and clusters (a cluster that ends with budget left lets the next one start in the
    same call). What costs one unit: listing and rolling a piece; each `Empty` or `Fill`
    that was tried, whatever it answered. A datapad costs nothing of its own.
  - The first cluster is not begun before `table.Now - added > OwnSplitFrames`.
  - A piece's turn: its grids from the table's record (`ClusterRecord.Grids` with that
    `Piece` and not `Claimed`: by prefab index, parts of an own split after them by
    entity id), `Blocks` for each, rolled with the cluster's generator and `used`. The
    roll is made once and kept until the piece's last block is done.
  - **Before each `Empty` or `Fill`:** the record is still in the table, the block's
    grid is still in it under this piece and not `Claimed`. If not, the block is passed
    over (no unit spent, nothing logged per block).
  - A filled block's datapads are added right after its `Fill` answered *done*, in the
    same call. After any other answer they are left out.
  - A piece leaves without loot, silently: its structure has no rule set; the record has
    no unclaimed grid of the piece; the world lists no block. With one error line: the
    content no longer has the rule set. A cluster whose record is gone leaves the queue
    with what is still due dropped.
  - *No container type*: one error line per cluster and type; the block counts as left.
    *Failed* and what a world call throws: `Scrapyard: error: loot: …`, that block only.
  - One line per cluster when it leaves the queue, whatever the reason:
    `Scrapyard: loot: cluster <id>: <n> filled, <n> emptied, <n> left, <n> datapads` and,
    when it applies, `, <n> datapads left out` and `, ended before its loot was done`.
    The four block counts do not overlap: *filled* holds an item; *emptied* is empty
    (meant so, or nothing generated); *left* was to be touched and was not (gone,
    claimed, no container type, failed, cluster ended). A cluster with nothing to count
    (no rule set anywhere) writes no line.
    *Datapads left out* counts those the roll gave a block and that did
    not get there; what the roll never gave (the set ran out, too few blocks filled) is
    not counted.
  - `Pending` (clusters still in the queue) and `IsPending(cluster)` for the status
    line and for tests; `Unload()` drops everything; neither `Add`, `Update` nor
    `Unload` throws, and a log that throws loses the line and nothing else.
  - A block is emptied and filled within one `Update` call (inside `Fill`), never across
    two.

**Tests that must exist:** the exact world calls per tick for: two short clusters in one
tick; a piece of more blocks than the budget; a cluster not begun before the wait is
over and begun in the tick after; the order of pieces and clusters. A grid claimed in
the record after the roll, with another grid keeping the cluster alive: its blocks still
due are not touched. A world that answers *claimed*, *gone*, *nothing generated*, *no
container type* and *failed*, each with the counts of the line and with the datapad left
out. A record that is gone between two ticks; a grid untracked between two ticks. The
same cluster added twice. Loot off. A world that throws in each of its four calls; a log
that throws. `used` across the pieces of one cluster and not across two clusters. A
structure spawned alone (no theme). `Add` after `Unload`.

### Task 5: The game's side of an inventory

**Files:**
- Create: `Game/Loot/GameLootWorld.cs`
- Test: an in-game case `loot-world` (first session), named in `tools/InGameCases.txt`

**What is built**

`GameLootWorld`, the game's `ILootWorld`, game thread only, with the calls task 1 ran
(notes, *Loot*). Every call new to the mod is checked in the decompiled game and against
the whitelist first, and goes into the notes.

- `Blocks`: the grid by its entity id; nothing when it is gone, `MarkedForClose` or
  claimed (`ClusterTracker.Claimed`). Its blocks with `FatBlock != null &&
  FatBlock.HasInventory`, sorted by `Min`; type and subtype from `BlockDefinition.Id`;
  a block that throws while it is read is logged and left out, the others are listed.
- Finding a block again, in `Empty`, `Fill` and `AddDatapad`: the grid by id (not
  closing), `GetCubeBlock(Min)`, its fat block's entity id as listed and not closing,
  `GetInventory(0)` fetched afresh. No inventory reference is kept between calls. Then
  the grid's owners, read afresh, before anything is changed.
- `Fill`: the container type is looked up **before** the inventory is cleared; null or
  no `Items` answers *no container type* and changes nothing. Then `Clear()`, then
  `GenerateContent`. When that throws, `DeselectAll()` is called on the definition (its
  selection state is shared and the game resets it only at the end of a clean run; check
  that the call passes the whitelist, and if it does not, stop and say so), and the
  answer is *failed*: the block is empty then, and the line says so. After a clean run:
  *done* when the inventory holds an item, else *nothing generated*.
- `AddDatapad`: `CanItemsBeAdded` first; then add, and answer true only when the amount
  of that item in the inventory rose (two equal datapads stack, so compare amounts, not
  item counts). `CanItemsBeAdded` does not look at item slots; the check afterwards does.
- `Clear()` is the syncing call (read: it removes the items one by one on the server and
  marks the inventory's state for clients). Not seen with a client; say so in the notes.

**The case** builds its content in the case, as `SplitTest` does (the testing mod has no
content files and no prefab with items; the example mod's hangar has `Freight2` and
`Freight3` with items from the prefab, the example's `ContainerTypes.sbc` has a type
that gives only ice). It spawns the hangar with a runner and tracker of its own and no
queue, and calls the world directly:

- Listing: the blocks expected by `Min`, written into the case, in order.
- `Fill` with the ice-only type: the block holds ice and nothing the prefab had. `Empty`:
  empty. A block not touched: what the prefab had.
- A type the game does not have: *no container type*, the prefab's items still there.
- A datapad: title and body read back character for character (blank lines, a long
  line, non-ASCII); two equal ones stack and both answer true; one of 1001 characters
  reads back as 1000 and a title of 251 as 250, **and the game's two fields equal the
  engine's constants**; an inventory made full: false, nothing added.
- A block with two inventories (placed for the case if the hangar has none): the second
  is as before. A block that is not functional is listed and filled.
- A grid given to the saved player identity (as `ClaimTest` does) in the same update,
  before the tracker's next update: `Blocks` lists nothing, `Fill` on a block listed
  before answers *claimed*, its items untouched.
- A block removed, and one put at the same `Min` again: *gone* both times.

### Task 6: The runner, the session, what an admin sees

**Files:**
- Modify: `Game/Spawning/SpawnRunner.cs`, `Game/ScrapyardSession.cs`,
  `Engine/Commands/ClusterList.cs`, `Game/Commands/CommandServer.cs`
- Test: unit tests for the line; in-game cases `loot-filled` (first session) and
  `loot-not-after-load` (both sessions), named in `tools/InGameCases.txt`

**What is built**

- `SpawnRunner` gets the queue as an optional last argument (null: none; the existing
  callers stay as they are). In `Update`, right after `Left(run.Job)` and before any
  callback, it calls `queue.Add(run.Job.Cluster, run.Plan, run.Job.Outcomes)` (the plan
  is the run's; `SpawnJob` has none to give). **Not in `Unload`,** which also calls
  `Left`. A cancelled job that had its anchor in the world is added like any other.
- `ScrapyardSession`: made in the order tracker, queue, runner, director, commands;
  updated in `UpdateEngine` after the runner in a guard of its own (as the others:
  logged when the error changes or once in 3600 updates), with the existing callers of
  `UpdateEngine` (the six-argument call in `DirectorTest`) kept working; unloaded with
  the others, also when the start fails half way, the tracker still first. A static for
  it like `Spawns`. Nothing is added to `SaveData`.
- `/sy clusters`: `ClusterList.Line` gets a predicate (cluster id to "loot still due"),
  `CommandServer` passes the queue's `IsPending`; one word in the cluster's line, fitted
  to the wire as every answer.

**The cases**

- `loot-filled`, through **the session's** runner and queue (the wiring is what it
  checks), with case-local content on the hangar: a rule with a `Count`, one with a
  `Fraction`, two rules for one block type with two container types that can be told
  apart (ice only, and a second one), a block no rule matches, a datapad rule. After the
  cluster's log line: filled blocks hold the expected type's items and nothing the
  prefab had; emptied are empty; untouched hold what the prefab had; the number filled
  per rule is the one the rules give (written into the case, not taken from the roll);
  the datapads read back and none twice; `/sy clusters` said the cluster's loot was due
  before and does not say it after.
- A part with a queue of its own and `ContainersPerTick` 1: a one-piece structure whose
  inventory is on a part of an own split is filled (the testing mod's split prefabs each
  keep one cargo container); a piece closed before its turn, the others filled; a grid
  claimed after the roll, its remaining blocks untouched.
- `loot-not-after-load`: the first session spawns a hangar **into the session's table**
  (so it is in the save) with matching case-local loot, through a runner without the
  session's queue, and a queue of its own with a budget of 1 updated until exactly one
  block is filled; notes each block's items in `SessionNotes` and the record's id. The
  second session finds the record by id and every block as noted after 120 ticks, and
  the session's queue with nothing pending. To fit with what is there: it must be in
  the world at the final save (`HalfClusterSavedFirstTest` makes it) and must not break
  the next-id assertion of `TableSavedSecondTest`; read both first.
- The example content: a rule for `CubeBlock/Freight2` and `Freight3` in the example's
  loot file is Hendrik's to decide; the cases do not need it.

### Task 7: The run by hand and the documents

Hendrik's run in single player: the containers of a director's cluster, a datapad read
in the game, a structure spawned alone; if a second client is at hand, an inventory
watched while it is filled. Then the documents as built:

- Design §4.1: the entry limits and the warning in the validation list; a rule with a
  count of 0 empties what it matches. §4.2: loot without a theme in both descriptions
  of which loot applies, the rounding of `Fraction`, a later rule's share counted from
  what is left, what happens when a set runs out, a datapad that finds no room. §5.2 and
  §9: the plan repeats, the loot does not; the word in `/sy clusters`; a structure alone.
  §7 point 2: the first inventory, emptied blocks, when a cluster is filled, the claimed
  grid, blocks found again. §8: nothing of loot is saved, a piece may stay half filled;
  "Later the record also says…" loses its loot sentence and **keeps** the signal field.
  §9 logging and §10: the cluster's line, the outcomes, loot off, containers per tick and
  the measured cost of a whole update.
- The notes: *Loot* as built; *Persistence* no longer expects loot due at a load.
- The roadmap: the phase 9 points struck with what became of them; `CountMax` excluded
  into phase 13's list.
- The handoff. Then the review of the whole phase.
