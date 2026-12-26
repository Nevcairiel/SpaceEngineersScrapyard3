# Loot

How loot is rolled and put into the blocks of a cluster, and what the game does with inventories, container types and
datapads. What loot does and why is in the design, under [After spawning](../Design.md#7-after-spawning) and [Loot
rules](../Design.md#loot-rules).

*Read* means read in the decompiled game. *Tested* means seen in a case on the dedicated test server, with no client.
The version of the game wasn't noted for either. Where 1.211.019 is named, the point was read in that version.

- [The roll](#the-roll)
- [The queue](#the-queue)
- [Filling an inventory](#filling-an-inventory)
- [Blocks and their inventories](#blocks-and-their-inventories)
- [Datapads](#datapads)
- [Clearing inventories in a prefab's data](#clearing-inventories-in-a-prefabs-data)
- [Checks when content loads](#checks-when-content-loads)
- [Saving](#saving)
- [What it costs](#what-it-costs)
- [How the reference mods fill inventories](#how-the-reference-mods-fill-inventories)
- [Left on purpose](#left-on-purpose)

## The roll

`LootRoll.Of` rolls all blocks of one piece at once. The order of its draws is in the comment of the class.

- **Which rule set a piece gets** is decided in `ValueResolver.LootFor(piece, anchor, theme)`.
  `StructureDef.DefaultLoot` is resolved for every structure when content loads. It is null when the defaults name a set
  that isn't there, and the error is reported at the defaults.
- **A `Count` costs one draw, also a fixed number or 0. A `Fraction` costs none.** A rule without a block to pick from
  draws nothing.
- **A fraction is multiplied in single precision.** 0.7 of five blocks is then 3.5 and gives four. In double precision
  it is just below 3.5 and would give three. The explicit cast to `float` is what forces it (read in the IL, and run on
  x86 and x64).
- **Unit tests hold the order of draws** with a scripted generator, `RandomScript`. It checks the method and the bound
  of every call. It has to override both, because on .NET Framework `Random.Next(int)` doesn't go through
  `NextDouble()`. Both go through the protected `Sample()`.
- **Draws by weight** use `Weights.Draw`, for the stories of datapads and for the director's pick of a theme. `PoolPick`
  has its own, because a pool has a share of "nothing".
- **Why the blocks are sorted first.** The game keeps a grid's blocks in a `HashSet`, so their order means nothing
  (read). The queue lists them grid by grid in the order of the prefab's grids, then the parts that split off by
  themselves by entity id, and within a grid by `Min` (X, then Y, then Z). This makes the roll testable. It is no
  promise that a seed repeats its loot: the split parts get random entity ids, a piece can be missing, a grid can be
  claimed, and the game rolls the items without a seed.

## The queue

`LootQueue` fills the clusters whose spawn has ended. `ILootWorld` is what it needs of the game, and `GameLootWorld` is
that part.

**Tick by tick** (tested). T is the tick of the cluster table when the spawn job is handed over. With one unit of work a
tick (`ContainersPerTick` 1):

| Tick | What happens |
| --- | --- |
| T to T+2 | Nothing. Parts that split off by themselves are recorded in this time (`OwnSplitFrames`, 2) |
| T+3 | The first piece is begun: its blocks are listed and rolled |
| T+4, T+5 | Its first and its second block |
| T+6 | The next piece is begun, and so on |

- **A unit** is a piece begun, a block the roll picked, or a cluster taken out because its record is gone. So the units
  limit blocks and pieces, not time.
- **The hand-over.** The runner hands a job over in its `Update`, right after the tracker heard of the job's end, and
  before the log lines of its failures and before every `Done` callback. So whoever is called back finds the cluster
  pending. Every job that ends there is handed over, whatever its state, and the queue passes over what it doesn't take.
  A job that is cancelled at the runner's `Unload` isn't handed over.
- **A record is gone** exactly when `ClusterTable.Cluster(id)` is null. An end that the tracker still holds back is no
  end yet.
- **The table is asked before every call to the world.** A grid that closes or splits inside such a call changes the
  table at once. For the same reason the grids of a piece are copied out of the record first.
- **A part of an own split** is in the record under its piece by T+1. Its containers are listed and filled with the
  piece (tested).
- **A piece whose grid was closed before its turn** costs its one unit and counts nothing. As long as another piece
  keeps the cluster, there is no error line and no "ended before" (tested).
- **A block given to a player between two blocks of a piece** (tested). The table doesn't have the claim until the
  tracker's next update. The world's own look at the owners stops the queue in the same tick. The block counts as left,
  without a line of its own. The other pieces of the cluster are still filled.
- **`LootQueue.IsPending(id)`** is true from the end of the job until the queue is through with the cluster, also for
  the few ticks of a cluster without any rule set. `/sy clusters` then shows `[loot due]` right after the cluster's id
  and before its theme, because a reply that is too long for the wire is cut at its end.
- **The line with the counts** is written only with `Logging.Debug` on, which is off by default (`SessionLog.Service`).
  Errors and warnings of the queue are always written.

## Filling an inventory

`GameLootWorld.Fill` calls `((MyInventory)inventory).GenerateContent(definition)`. Use it on the game thread only, as it
changes the container type that everybody shares.

**What `GenerateContent` does** (read, and read again in 1.211.019; run with 200 fills):

1. It draws how many kinds of item it adds with `MyUtils.GetRandomInt(CountMin, CountMax)`. **The upper end is
   excluded.** A type with `CountMin` 1 and `CountMax` 4 gave 1, 2 or 3 stacks, never 4. With 1 and 1 it gives one kind.
2. For each kind it calls the definition's `SelectNextRandomItem()`.
3. It draws the amount with `MyRandom.Instance.NextFloat(AmountMin, AmountMax)`. When the inventory holds at least one
   whole unit of that item, what is there is taken off, and nothing is added when nothing is left. Less than one unit
   doesn't count: with 0.5 ice there, the whole draw is added (read).
4. An amount of an item that comes whole is rounded up.
5. An item that the inventory's constraint refuses is passed over. The rest is cut to the room there is. A stack that
   can take the item is topped up before a new one is made.
6. At the end it calls `DeselectAll()`.

- **So a fill adds up to what the type says of each kind,** and a second fill of the same type adds little or nothing.
  Tested: 1 ice became one stack of 1101. 1200 ice, the type's highest amount, got nothing. A container full of stone
  got nothing. Other items stayed, and ice came beside them.
- **Item sets** (read in 1.211.019). An entry of a container type can carry the name of a `Set` beside its item. When
  one of them is drawn, every entry of that set is added. The game's own types use it.
- **Datapads in a container type** (read in 1.211.019). Such an entry is filled by the game as a story datapad
  (`MySessionComponentEconomy.TryFillStoryDatapad`), or not added when the game has no story for it. 17 of the game's 82
  types have one, among them `BasicComponents` and `PersonalItemsMilitary` (counted in 1.211.019). This has nothing to
  do with the engine's datapads, neither their choice nor their counts.
- **The shared state is the selection in the definition.** When something throws between, the selection stays set, for
  every later fill of that type. `GenerateContent` raises `BeforeContentsChanged` before it adds its first item, after
  the type has selected it, so a handler that throws there does this. `GameLootWorld` therefore calls `DeselectAll()`
  after an exception. Tested with a fixed seed: after a throw the type gave another first item, and the first one again
  after `DeselectAll()`.
- **A fill that throws can leave a block partly filled,** as items are added one by one (read). The block counts as left
  and isn't tried again.
- **Two equal blocks filled from one type differ.**
- **It can be repeated only in part.** `MyRandom.Instance` is per thread and has `PushSeed(int)`, whose token restores
  the state when it is disposed. But the number of kinds comes from a private generator of `MyUtils` that a mod can't
  reach. Tested: 20 fills inside `PushSeed(1234)` gave three contents, each the beginning of the next. A fill written by
  the mod itself, over the definition's public `Items`, `CountMin`, `CountMax`, `Frequency` and amounts and with
  `AddItems`, came out the same twice.

**How the engine tells whether something was added.** It compares the exact sum of all amounts before and after:
`MyFixedPoint.RawValue` (millionths, a public `long`) of every item of `MyInventory.GetItems()`, summed in a `decimal`.

- `MyInventory.GetItems()` gives the live list, so each sum is finished before the next call. `IMyInventory.GetItems()`
  without a parameter is obsolete and gives a build warning.
- The number of stacks doesn't show a stack that was topped up. The volume does, but not exactly.
- A handler of another mod on `ContentsChanged` can take items out while the game generates. Tested: 2200 stone that
  were removed when the ice arrived left less than before. The fill then answers `Failed`.
- A handler that takes out as much as came in, or adds items of its own, shifts the sum too. The answer is about the
  sum, not about whose items they are.

**When.** Filling and adding a datapad already work in the update in which a piece's grids arrive, while its job still
runs. The blocks held exactly that after the end of the job (tested). The queue waits for the parts that split off, not
for the game.

**Which types to use in a test.** The game's container type `GrainPlant` gives exactly one `PhysicalObject/Grain`. So
what it put in can be told from ice with certainty.

**`IMyInventory.Clear()`.** The engine doesn't use it: [loot takes nothing out](#left-on-purpose). What was learned
about it:

- `Clear()`, `Clear(false)` and `RemoveItemsAt` from the last item down leave no item, no volume and no mass.
  `MyInventory.ClearItems()` leaves no item, but the old volume and mass until the next change (tested).
- `Clear()` walks the items from the last down. For each one `BeforeContentsChanged` is raised before it is taken out,
  and `ContentsChanged` after the list, the volume and the mass are right again. A handler on `ContentsChanged` can add
  an item during the last removal, and the inventory then isn't empty after the call. So look into it again after a
  clear.
- What a connected client sees of a `Clear()` wasn't tried.

## Blocks and their inventories

- **Whether a block has one:** `slim.FatBlock != null && slim.FatBlock.HasInventory`. Armour has no `FatBlock`. Then
  `InventoryCount` and `GetInventory(i)`.
- **`GetInventory(i)` with `i` equal to `InventoryCount`** throws on a block with two inventories and gives null on one
  with one (tested).
- **The block's type as the content writes it:** `slim.BlockDefinition.Id.TypeId.ToString()` without `MyObjectBuilder_`,
  and `Id.SubtypeName`. Seen are `CargoContainer/SmallBlockSmallContainer`, `CubeBlock/Freight2`, `CubeBlock/DeadBody01`
  and `OxygenGenerator/`, which has an empty subtype.
- **Loot goes into inventory 0 only.** Of a refinery and an assembler that is the input. The output is inventory 1.
- **Two inventories with constraints** (tested). A refinery and an assembler have two, each with a constraint.
  - From a cargo container's type nothing went into either of the refinery's or into the assembler's input. The
    assembler's output took components.
  - The assembler's input takes the game's container type `BasicIngots` (1 to 4 kinds of ingot, 100 to 5500 of each).
    Input and output both refuse ice.
  - A large oxygen generator has one inventory, for ice and bottles. It took an ice type.
- **Plain blocks with an inventory** (tested). `CubeBlock/Freight2` (2000 L), `CubeBlock/Freight3` (3000 L),
  `DeadBody01` and `DeadBody02` (400 L) are no terminal blocks. They have one inventory without a constraint, and they
  fill and take datapads like a container. The `DeadBody01` to `DeadBody06` blocks get theirs from the game's
  `EntityContainers.sbc`. The older `DeadAstronaut` blocks have none.
- **Build level doesn't matter.** A cargo container has its inventory at any build level. One at 10 % isn't functional
  and is filled all the same (tested).

**Finding a block again in a later tick** (tested):

- `IMyCubeGrid.GetCubeBlock(pos)` answers for every cell of a block. So it is the same block only when the slim block's
  own `Min` is the one that was listed.
- A fat block keeps its entity id and its `Min` through `IMyCubeGrid.Split`, as the block objects are moved.
- A copy of a block's builder (`GetObjectBuilder(true)`) carries the old entity id. When it is set to 0, the game gives
  a new one.
- `MyAPIGateway.Entities.GetEntityById` can still give a grid that is marked for close.
- So a block is never looked up by its id alone.

## Datapads

**The item** is made with `MyObjectBuilderSerializer.CreateNewObject<MyObjectBuilder_Datapad>("Datapad")`. `Name` is the
title and `Data` the text. It is added with `IMyInventory.AddItems(1, builder)`, and the inventory keeps a copy of the
builder.

- **The text comes back whole** (tested): blank lines, a line of 200 characters, umlauts, typographic quotes, the euro
  sign, a tab, `\r\n` and U+1D11E, which lies outside the Basic Multilingual Plane. For the save see [Saving](#saving).
- **`AddItems` returns nothing and says nothing.** It adds nothing when the item doesn't fit or no item slot is free,
  and it doesn't ask the inventory's constraint (read). Tested: a datapad was put into a refinery and an oxygen
  generator though `CanItemsBeAdded(1, id)` had said false.
- **So `GameLootWorld.AddDatapad` asks `CanItemsBeAdded` first.** That asks for volume, mass and constraint, but not for
  item slots, so an inventory with a `MaxItemCount` can still refuse. Afterwards the engine looks whether
  `GetItemAmount` rose by one. That counts every datapad, whatever its text.
- **Two datapads with the same title and text become one item of amount 2** (read: `CanStack` compares both).
- **A datapad takes 0.4 L.** One that finds no room is left out. It isn't given to another block, and its text counts as
  used in the cluster.
- **The builder's setters throw for a null title or text** (read). The content never gives one.
- **A GPS in the text.** When the text has a GPS string (`GPS:name:x:y:z:`), the game's datapad screen
  (`MyGuiDatapadEditScreen`) shows a button that creates the GPS. It uses `MyGpsCollection.ParseOneGPS` (read). The
  [planned datapad leads](../Design.md#15-planned-datapad-leads-and-deferred-sites) rest on this.

### The limits of title and text

The game counts UTF-16 units. It cuts the text at 1000 (`MyObjectBuilder_Datapad.DATA_CHAR_LIMIT`) and the title at 250
(`NAME_CHAR_LIMIT`), silently, in the builder's setters (read; tested with a text of 1200). The engine's limits are in
`DatapadText`. The case `loot-datapads` compares them with the game's two numbers.

| Limit | Value | Why |
| --- | --- | --- |
| `MaxBodyLength` | 999 units | The game's edit screen cuts the last one of 1000 |
| `MaxTitleLength` | 250 units | The game's limit |
| `MaxBytes` | 900 bytes of UTF-8, title and text together | One network packet |
| No character outside the Basic Multilingual Plane | | It can break the network update, and the XML save loses it |

- **The edit screen** (read, `MyGuiDatapadEditScreen`). `MultilineTextChanged` writes the text with
  `WritePrefixLengthString(text, 0, Math.Min(text.Length, DATA_CHAR_LIMIT - 1), UTF8)`, reads it back, and puts the cut
  text into the box. This also happens as the screen opens. So a text of 1000 units loses its last one when a player
  opens the datapad and presses OK. The cut doesn't look out for surrogate pairs. The title's box is made with
  `NAME_CHAR_LIMIT`, with nothing taken off. The screen's counter shows bytes of UTF-8 against the limit in units.
- **The network packet** (read, and worked out with the game's serializer; not seen with a client). A change of an
  inventory goes to the clients that have the grid, in a state packet. An item is never divided. One that doesn't fit is
  tried again for ever, and that holds back every later change of that inventory for that client.
  - The packet is 1200 bytes with Steam and 1170 with EOS. With nothing else in it, title and text together have room
    for 1039 bytes with Steam and 1009 with EOS, 1001 with EOS at the worst.
  - `MaxBytes` leaves about 100 of that.
  - The game itself allows up to 3747 bytes (999 and 250 units of three bytes each). So a datapad that a player typed
    can be too large for the packet. That is the game's matter.
- **Characters outside the Basic Multilingual Plane** (read, `BitStream.WritePrefixLengthString`). The writer encodes a
  text in pieces of 42 UTF-16 units (256 / `GetMaxByteCount(1)`). A surrogate pair on the edge of a piece writes 2 bytes
  more than the length it announced. It wasn't seen in a session. A single surrogate never reaches our check, as the XML
  reader refuses the file.
- **The byte limit is reached first.** 999 ASCII letters and a title of one letter are already 1000 bytes. Hendrik
  decided to keep the check of the text's length for the day `MaxBytes` is raised.
- **What is measured.** The errors are independent, and each leaves out that one entry. Text and title are measured
  after cleaning, as they are given to the game. A title that is blank or has a wrong brace is measured as written.
  Characters outside the plane are looked for before the cleaning, so one error doesn't hide another.

## Clearing inventories in a prefab's data

`PieceBuilder.EmptyInventories` carries out the processing rule `ClearInventories`, before the spawn. The case is
`processing-clears`.

**Where a block's data can carry items:**

- **`MyObjectBuilder_Inventory.Items` in the block's component container,** directly or inside a
  `MyObjectBuilder_InventoryAggregate`, which can be nested (tested with a nested one in a cargo container, and with an
  assembler's).
- **`InputInventory` and `OutputInventory` of a production block** (read). Its `Inventory` is the input under another
  name.
- **An `Inventory` field of their own** on eleven builder types: collector, conveyor sorter, gas tank, reactor,
  connector, ship tool base, gatling gun, turret base, drill, missile launcher and oxygen generator (connector and
  oxygen generator tested, the others read).
- A mod script may use all of these builder types (tested in the build and in the game).
- **Only the items are taken out, the inventory's data stays.** It holds the limits and flags, and a block without it
  gets an inventory of the game's own, which can differ. The interior turret of the example's hangar then has 0.08 m³
  instead of 0.384 m³ and other flags (tested). The case compares each cleared block with the uncleared one.
- Over 122 builder types of blocks no other field holds items that can be used (read). `ConstructionInventory` is the
  old form of the construction stockpile and is left alone.

**What was learned:**

- **Clearing the components alone can leave a block filled.** MES and LiteNPCSpawner do that. The field of its own is
  read when the component container gave the block no inventory. A drill, a missile launcher and an oxygen generator
  read theirs in any case. Tested: an oxygen generator with 100 ice in its component and 200 in the field came up with 200.
- **Only the items go.** The inventory's id, limits and flags and the shape of the aggregate stay, and the block comes
  up with an empty inventory (tested).
- **The game's own prefab isn't changed.** `MyObjectBuilder_Base.Clone` goes through the game's serializer, so the copy
  shares nothing with it (read). The prefab's own data held its items after every build (tested, with the prefab held
  meanwhile, as one that is let go is read anew and would hide a change).
- **A cargo container's `ContainerType` stays in the data.** It fills nothing by itself, see [How the reference mods
  fill inventories](#how-the-reference-mods-fill-inventories).
- **A gun's loaded ammunition stays.** It is in the `GunBase`, not in an inventory (read). No case shows it, because the
  turret in the example's prefab isn't functional and has nothing loaded.

## Checks when content loads

- **A container type without items** (read, `MyContainerTypeDefinition.Init`; tested in `prefab-data`). One that is
  written without `<Items>` throws while the game loads it. So a loaded definition never has null items. An empty
  `<Items />` loads with a length of 0. The game has no such type. The testing mod brings one,
  `ScrapyardTests-WithoutItems`.
- `MyDefinitionManager.Static.GetContainerTypeDefinition(name)` gives null for a name the game doesn't have, for null
  and for `""` (tested).
- `IGameData.ContainerType` answers `Missing`, `WithoutItems` or `WithItems`. A rule on one of the first two is an error
  and is left out. `GameLootWorld` checks again at the fill.
- **Warnings for what never does anything** come in the validator's last pass (`WarnWhatNeverDoesAnything`), on what is
  left in the registry. So nothing is said about what an error took out, also not about a set that was thrown out as a
  duplicate.
- **When a loot rule set counts as used.** A structure counts as spawned alone only when the defaults of its mod name an
  `Owner`, as `/sy structure` refuses it otherwise. The walk through slots passes over a slot with a `Chance` or a
  `Count` of 0.

## Saving

- **Nothing of loot is saved.** Loot that is pending at a save isn't continued after the load. The session makes a new
  queue, and a half-filled piece stays as it was saved. Tested, except for one thing: that nothing tries to go on in the
  first 300 ticks after a load is only read.
- **What was filled comes back** (tested over a save and a load): the ids of the fat blocks, the items in their order,
  the amounts, and title and text of a datapad.
- **Text is safe in the binary sector file only.** The game loads `SANDBOX_0_0_0_.sbsB5` when it is there, and the XML
  `.sbs` otherwise (`MyLocalCache.LoadSector`, read). The XML file has a carriage return raw, which an XML reader makes
  a line feed. It lost U+1D11E altogether (tested). The engine writes `\n` only.
- **No save can fall between two steps that are done in one update** (read). `MySession.Save` takes the checkpoint and
  the builders of the entities within the call, on the update thread. The autosave starts in the session's update after
  that of the components. The world for a joining client is taken without the entities and serialised on a worker
  afterwards.

## What it costs

Measured on the game thread of the dedicated test server, medians of 7 rounds after a warm-up. **An earlier state was
measured,** in which each container was emptied before it was filled.

| Work | Time |
| --- | --- |
| 1 container | 0.04 ms |
| 10 containers | 0.11 to 0.13 ms |
| 50 containers | 0.4 to 0.7 ms, 1.2 ms at most |
| 1 datapad | 5 to 17 µs |
| First use in a session: 1 container | 0.4 ms |
| First use in a session: 10 containers | up to 2.5 ms |
| First use in a session: 1 datapad | 0.7 to 0.8 ms |

## How the reference mods fill inventories

- **Who fills a container at a spawn** (read). The game does so only when `SpawnPrefab` is given
  `SpawningOptions.SpawnRandomCargo` (`MyPrefabManager.SpawnPrefabInternalSetProperties`). It then fills cargo
  containers whose builder has a `ContainerType`, and blocks with a component for random cargo. Making grids from
  builders never does it. The engine spawns through `SpawnPrefab` without that option (`PieceHandle`). So a container
  type that a prefab carries has no effect.
- **MES and LiteNPCSpawner** set `ContainerType` on the builders of cargo containers and spawn with that option. For
  other blocks they put a tag into the block's mod storage before the spawn, and afterwards call `GenerateContent` on
  `GetInventory()`, which is index 0.
- **Neither empties a container as part of loot.** MES has a separate option that clears every inventory in the
  builders.
- **Special cases.** LiteNPCSpawner leaves the DLC locker blocks out when a type is given to "all cargo". MES skips
  containers whose definition is missing.
- **The old Scrapyard core has no loot code.**

**Datapads in MES:**

- The texts are in an XML file under `Data\TextTemplates\<name>` in any mod. It is read with `ReadFileInModLocation`
  into a `TextTemplate`, which holds an array of `DataPadEntry` (`DataPadTitle`, `DataPadBody`). It is loaded at the
  first use and kept.
- A loot profile turns them on with `AddDatapads`, `DatapadFileSource` (the name of the file), `DatapadIndex` (-1 picks
  one at random) and `DatapadCount` (default 1).
- Of the blocks picked for loot the first `DatapadCount` get one each (`PrefabInventory.ApplyLootProfiles`). The same
  entry can come up twice.
- `TextTemplate.CleanString` trims every line and drops all empty ones, so there can be no blank line between
  paragraphs. The engine keeps them.
- MES puts the item into the block's inventory builder before the spawn. The engine puts it into the live inventory
  after `GenerateContent`.

## Left on purpose

- **Loot never takes anything out of an inventory.** Hendrik decided this. An earlier version emptied each picked block
  a few ticks after the spawn. What a player had put in by then would have been lost. MES and LiteNPCSpawner only add,
  too. And eleven prefabs of the old Scrapyard have datapads that were placed by hand. An author who wants empty
  containers uses `ClearInventories`.
- **Limits of the queue that were accepted:**
  - When the clock of the cluster table stands at `long.MaxValue`, the wait before the fill never ends. Only a save that
    was edited by hand can bring it there.
  - A cluster id that is used again before the queue saw the old record go would get the old cluster's loot. Ids are
    never given twice, so it can't happen today.
  - The queue takes rules and datapads from the registry when it begins a piece. If content could ever be loaded again
    in a running session, a waiting cluster would need the content it was planned with.
  - Listing, sorting and rolling one piece is one unit, whatever its size. That wasn't measured for a very large piece.
  - The counts in the log don't say why a container got nothing.
- **An exception in a lookup of the game while content is validated,** for example of a container type, leaves the whole
  registry empty: `no content is used, because loading it failed unexpectedly`. It doesn't cost only the one definition.
- **Loading doesn't tell when a loot rule names a block type that has no inventory.** Such a rule never does anything.
- **Small cases Hendrik left as they are:**
  - `<ClearInventories xsi:nil="true"/>` loads as a rule without selectors and so empties every inventory of the piece.
  - The game replaces a token of its localization in a datapad (`{{LOCG:…}}`) on the screen. The text can then be longer
    than the limits the engine checked.
  - A gas tank is a block like any other. A container that is already full gets no special handling.
  - That a changed inventory reaches the clients is the game's work and has no test of ours.
- **Without a case:** the loot of a cluster from a theme or from the director (the cases use structures of their own),
  and the guard for a block that throws while the blocks are listed.
- **Another mod can hand a block to a player in the moment of the fill.** The game raises the ownership event inside our
  look at the owners. A handler on it that gives the block away comes too late for that look, and the fill still goes in
  (read). It only ever adds something. Looking again after the lookup would close it.
- **A container type that has items and draws none** (`CountMin` and `CountMax` 0) passes the check for a type without
  items. A very large count keeps the game thread busy for one whole fill.
- **Two messages say more than needed.** A rule with a missing datapad set and a bad container type gets both errors.
  And the warning for a loot rule set without rules can name a set whose only user is taken out later in the check.
