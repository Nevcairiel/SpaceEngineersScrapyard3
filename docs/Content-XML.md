# Writing content for Scrapyard

Scrapyard places abandoned farms, yards, hangars and wrecks on planets. What it places comes from content mods. This
guide is for the author of such a mod: you have your prefabs and write XML files that say how they stand together.
Scrapyard needs no script from you.

Some words come up again and again:

- **A prefab** is the game's own file with one or more grids. You make it in the game.
- **A structure** is a prefab with the rules for how it stands on the ground. A placed structure is called **a piece**.
- **A pool** is a list of structures from which one is drawn by chance.
- **A slot** is a place where something else goes, inside or beside a structure. The piece that has the slot is the
  **parent** of what comes there.
- **A theme** is a whole place, such as a farm. It has an **anchor**, the piece in the middle, and slots around it. A
  theme that was placed in the world is **a cluster**.
- **Static** is a grid that is a station. A piece whose grids are all ships, such as a vehicle, is called **loose**
  here. The game and some messages call it *dynamic*.
- **The director** is the part of Scrapyard that places clusters by itself while players travel.
- **An admin** is a player whose rank in the game is Admin or Owner. If you play alone or host the world, you are one.
  What starts with `/sy` in this guide is a command that an admin types into the game's chat.

- [Start a content mod](#start-a-content-mod)
- [Ids and other mods](#ids-and-other-mods)
- [Values that hold for many](#values-that-hold-for-many)
- [Structures](#structures)
- [Pools](#pools)
- [Slots](#slots)
- [Let a piece lie in several ways](#let-a-piece-lie-in-several-ways)
- [Themes](#themes)
- [Loot and datapads](#loot-and-datapads)
- [Processing rules](#processing-rules)
- [What happens when a piece appears](#what-happens-when-a-piece-appears)
- [Connect an editor](#connect-an-editor)
- [Try your content](#try-your-content)
- [Measure an original build](#measure-an-original-build)
- [Measure a wheeled vehicle](#measure-a-wheeled-vehicle)
- [Preview a GroundOffset](#preview-a-groundoffset)
- [Check loot rules](#check-loot-rules)

## Start a content mod

Your mod is an ordinary mod of the game with one more folder:

```text
MyMod
├─ Data
│  ├─ Prefabs\…          your prefabs
│  ├─ Factions.sbc       the faction that owns the clusters
│  └─ ContainerTypes.sbc what can be in the containers
└─ Scrapyard
   ├─ Manifest.xml       Scrapyard starts here
   └─ Farm.xml           further files, named in the manifest
```

`Scrapyard/Manifest.xml` must have this name and place. It lists your other files and holds what counts for the whole
mod:

```xml
<?xml version="1.0" encoding="utf-8"?>
<ScrapyardManifest SchemaVersion="1" Id="MyMod">
  <File>Scrapyard/Farm.xml</File>

  <Defaults Owner="SCRAP">
    <Conditions><Atmosphere>Required</Atmosphere></Conditions>
  </Defaults>
</ScrapyardManifest>
```

`Scrapyard/Farm.xml` has another first element and holds the content. A small mod can write its structures, pools and
themes into the manifest instead, below `Defaults`:

```xml
<?xml version="1.0" encoding="utf-8"?>
<ScrapyardContent>
  <Structure Prefab="My Silo" MaxSlope="8" MaxHeightVariation="2" />

  <Pool Id="Sheds">
    <Entry Prefab="Shed Long" Weight="2" />
    <Entry Prefab="Shed Short" />
  </Pool>

  <Theme Id="Farm">
    <Anchor Ref="My Silo" />
    <Slot Ref="Sheds" Count="1-3"><Scatter Distance="15-30" /></Slot>
  </Theme>
</ScrapyardContent>
```

This is a farm on every planet with an atmosphere: a silo with one to three sheds around it, 15 to 30 m away. Replace
the prefab names by yours. The name is the `SubtypeId` in the prefab file, not the name of the file.

To see it:

1. Ship the faction `SCRAP`. Copy the file under [Ship a faction](#ship-a-faction-for-your-clusters) to
   `Data/Factions.sbc`. Without it the theme is disabled.
2. Load a world with Scrapyard and your mod, and look for mistakes with `/sy errors`.
3. Place it with `/sy theme Farm`. See [Try your content](#try-your-content).

- **Keep the `Data` folder,** even if it is empty. Without one the game logs `MOD_CRITICAL_ERROR` with the name of your
  mod and "MOD PARTIALLY SKIPPED".
- **Keep your Scrapyard files out of `Data`.** The game reads every `.sbc` file there as its own definitions and rejects
  elements it doesn't know. Files under `Data/Scripts` can't be read at all.
- A path in `File` starts at the folder of your mod.
- **The `Id` in the first element** has only letters without accents, digits, `_` and `-`, so no spaces. Write
  `SchemaVersion="1"` as shown. A mistake in one of these two costs all content of your mod.
- **Changes count from the next load of the world.**
- **`<Settings>` in a manifest is an error.** The settings of a world belong to its admin. Set what you can on your
  themes and structures.

### Ship a faction for your clusters

The grids of a cluster belong to the faction whose tag stands in `Owner`. Scrapyard creates no faction. Ship your own in
`Data/Factions.sbc`:

```xml
<?xml version="1.0"?>
<Definitions xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xmlns:xsd="http://www.w3.org/2001/XMLSchema">
  <Factions>
    <Faction Tag="SCRAP" Founder="Haircut">
      <Id>
        <TypeId>MyObjectBuilder_FactionDefinition</TypeId>
        <SubtypeId>ScrapyardWreckers</SubtypeId>
      </Id>
      <DisplayName>Scrapyard Wreckers</DisplayName>
      <IsDefault>true</IsDefault>
      <Type>None</Type>
      <DefaultRelation>Enemies</DefaultRelation>
      <AcceptHumans>false</AcceptHumans>
      <AutoAcceptMember>false</AutoAcceptMember>
      <StaticReputation>true</StaticReputation>
      <StartingReputation>-1500</StartingReputation>
    </Faction>
  </Factions>
</Definitions>
```

- `IsDefault` makes the game create the faction in every world that loads the mod, also in a world that exists already.
- `Founder` is the name of the character that the game creates as its founder. The grids belong to this one.
- `StaticReputation` with a `StartingReputation` of -1500 makes the faction hostile to every player, and it stays so.
  Write `0` for one that is neutral, or `1500` for one that is friendly.
- Write `Type` as `None`. With neither `Type` nor `StaticReputation` new players are neutral to the faction until the
  world is saved and loaded again.
- `DefaultRelation` is only about other factions. It doesn't set how the faction stands to players.
- Upper and lower case make no difference in the tag.
- **A theme whose faction is missing, has no founder or has a player as its founder is disabled** with an error when the
  world starts. Check the tag and `IsDefault`. If players of that world have a faction with your tag, either they or you
  have to take another one.

## Ids and other mods

**Everything you define has an id** by which the rest of your content names it. A structure takes the name of its
prefab, the `SubtypeId` in the prefab file, if you write none. So most structures need no `Id`. It can have spaces in
it, but no `/` or `,`, and no spaces around it.

- A structure and a pool can't have the same id in one mod, as `Ref` can name either. Neither can two structures: both
  are lost then. So if you need the same prefab with other settings, give one of them an `Id` of its own.
- **Choose the `Id` in your manifest for good.** Other mods name your content by it, and an admin sees it. If two mods
  in a world have the same one, only the first is used, so take a name that nobody else will take.

**A plain id means your own mod's.** To use something of another mod, put that mod's id and a `/` in front:
`Ref="OtherMod/Sheds"`, `Loot="OtherMod/BasicLoot"`, `Profile="OtherMod/Building"`. Two mods can each have a pool called
`Sheds`. Neither gets in the way of the other.

- A name written in a profile or in `Defaults` belongs to the mod that wrote it, whoever takes the value.
- To use another mod's structure with other settings, define a structure of your own for the same prefab.
- **`this mod uses content of mod 'X', which is not loaded`** comes once for each missing mod, however many places need
  it. What needs the mod is not used. A structure or loot rule that only takes its loot or datapads from it stays and
  gets none. Load that mod, or take the references out. If you meant no other mod, look for a `/` in the name.
  `whose content is not used (see its error)` means that the mod is there but has an error that costs it all its
  content.

**Add to another mod's pool or theme** with `Mode="Extend"`. An add-on with one more shed doesn't copy the pool:

```xml
<Pool Id="OtherMod/Sheds" Mode="Extend">
  <Entry Prefab="My Shed" />
</Pool>
```

- It can only add entries to a pool or slots to a theme. It can't change what is there: writing a setting of the pool or
  theme, such as `NothingWeight`, `Weight`, `Owner`, `Loot`, `Conditions`, `Signal` or an anchor, is an error, and the
  addition is left out.
- Your own defaults and profiles hold for what you add, and a plain id in it is yours. The `Profile` of the other mod's
  pool doesn't count for it.
- If the other mod isn't there, you get a warning and nothing else happens. An addition without entries or slots gives a
  warning too.
- A mistake in it costs only what you add. The other mod's pool or theme stays as it was.
- An entry is also left out if it would break a theme that uses the pool: one that can lead to a `NothingWeight` where
  the pool gives an anchor, and one with a static grid where a plain [pin](#pinned-at-a-fixed-spot) draws from the pool.
- An entry that brings many structures gets [a lot of weight](#pools) in the other pool. Write a `Weight` if you don't
  want that.
- Loot rules, datapad sets and processing rules can't be extended.

## Values that hold for many

Write a value once if many structures or slots share it.

- **`Defaults` in the manifest** hold for your whole mod: `Owner`, `Loot`, `Processing`, `Conditions`, `Signal`,
  `GroundOffset`, `MaxSlope`, `MaxHeightVariation`, and `Spacing` for slots.
- **A profile** is a named set of values. An item names one with `Profile`.
  - A `StructureProfile` is for structures and takes `GroundOffset`, `MaxSlope`, `MaxHeightVariation`, `Processing`,
    `Loot` and `Pose` elements. A pool can name one for all entries that are written in it with `Prefab`.
  - A `SlotProfile` is for slots and takes a placement and `Count`, `Chance`, `Spacing`, `Required` and `Poses`.

```xml
<StructureProfile Id="Building" MaxSlope="8" MaxHeightVariation="2" />
<SlotProfile Id="NearAnchor"><Scatter Distance="5-10" /></SlotProfile>
```

**Which value counts:** the item's own, then that of its profile, then `Defaults`, then the built-in one. A profile
can't take values from another profile.

- **A list replaces, it doesn't add.** `Processing` on a structure takes the place of all of `Defaults`. Name every set
  you still need, with a comma between them. `Loot=""` and `Processing=""` mean none. Don't leave any other value empty.
- For `Loot` the theme comes before `Defaults`: see [which loot a piece gets](#which-loot-a-piece-gets).
- **Both ends of a range can come up.** `Count="3-4"` gives 3 or 4. The smaller number stands first.
- Write numbers with a point and in full: `0.0000001` and not `1E-7`, `2.5` and not `2,5`.

## Structures

```xml
<Structure Prefab="My Hangar" MaxSlope="8" MaxHeightVariation="2" GroundOffset="-1.5" />
```

### Which way it faces

Every piece has a front and an up. They come from the prefab:

1. **From a cockpit or a Remote Control.** Scrapyard looks at the static grid with the most blocks first, or at the grid
   with the most blocks if none is static. Only if that grid has no such block does it look at all of them. It takes a
   cockpit that works and can control a ship, the main cockpit before others. Else it takes a Remote Control, the main
   one before others. Else a seat or a bed, and else an AI flight block. So a passenger seat or a toilet doesn't count
   as long as there is a Remote Control, and neither does a cockpit that is too damaged to work. Processing may remove
   the block. It still counts.
2. **Else from the axes of that grid,** as the game does with its own stations. Build upright and with the front to the
   grid's own front, then you need nothing more. In the prefab file that is the side that a block without a
   `<BlockOrientation>` faces.

**To see where the front is,** use the [SY Authoring Tool](#use-the-sy-authoring-tool). Select the piece as the parent,
put something small and loose beside it, and measure that. In the `Offset` a negative `z` means that it stands in front
of the piece, a positive one behind it. A positive `x` is to the right, a negative one to the left.

If the front is wrong, correct it on the structure:

- **`Yaw`** turns the front, in degrees, clockwise seen from above. `Yaw="180"` turns round a vehicle that faces
  backwards. A fence panel whose long side runs from its back to its front gets `Yaw="90"`. Its long side then runs from
  left to right, and it looks across the fence. In a [line](#line-a-row-of-pieces) such panels stand with
  `Direction="90"`, side by side.
- **`Up` and `Forward`** state both directions anew. Use them where the prefab lies on its side or its controls
  disagree. Always write both, and not together with `Yaw`. They count along the axes of the grid's blocks, which you
  find like this: take a block in the prefab file whose upper side and front you know, and read its
  `<BlockOrientation>`. If it has none, it is `Forward="Forward" Up="Up"`. Then write the two directions as numbers:

  | In `<BlockOrientation>` | x | y | z |
  | --- | --- | --- | --- |
  | `Right`, `Left` | `1`, `-1` | `0` | `0` |
  | `Up`, `Down` | `0` | `1`, `-1` | `0` |
  | `Backward`, `Forward` | `0` | `0` | `1`, `-1` |

  For example, a tower lies on its back in the prefab, and a lamp that should stand upright has
  `<BlockOrientation Forward="Up" Up="Backward" />`:

  ```xml
  <Structure Prefab="My Tower">
    <Up x="0" y="0" z="1" />
    <Forward x="0" y="1" z="0" />
  </Structure>
  ```

**`the prefab has several blocks that are equally good to take its orientation from, and they face different ways`:**
the first in the file is used, and the message names it. Set `Up` and `Forward` on the structure to choose. In the game
you can also mark the one you mean as the main cockpit or main Remote Control and save the prefab again. A `Yaw` doesn't
settle it, as it turns from the first.

**The axes** are the game's own. Seen from the piece, `x` is to the right, `y` is up, and `-z` is forward. So `z="-3"`
is 3 m in front.

### The pivot and the box

**The box** goes around all blocks of the prefab, so that of a tower crane covers its jib as well. **The pivot** is the
point by which the piece is placed: the middle of the bottom of the box. On a bridge with two pillars it is midway
between them, at the level of their feet.

- **`Footprint`** replaces the box, with two corners counted from the pivot. The pivot is then the middle of the bottom
  of the new box. Use it for a long overhang: a tower crane stands better with a box around its tower only. Other pieces
  may then stand below the overhang. Say the box of a crane is 40 m long, from `x="-20"` to `x="20"`, and its tower
  takes the 5 m at the left end:

  ```xml
  <Structure Prefab="My Crane">
    <Footprint><Min x="-20" y="0" z="-2.5" /><Max x="-15" y="40" z="2.5" /></Footprint>
  </Structure>
  ```
  To find the numbers, count blocks from the middle of the whole box, 2.5 m for each block of a large grid and 0.5 m for
  one of a small grid. Or put something small and loose at the foot of the tower and measure it with the [SY Authoring
  Tool](#use-the-sy-authoring-tool), with the crane as the parent. The `x` and `z` of its `Offset` are the middle of the
  tower.
- **`Pivot`** moves the point: `<Pivot x="0" y="0" z="-1.25" />` puts it 1.25 m further to the front.
- `/sy measure parent` shows both on a build in the world.

### How high it stands

**A piece with a static grid** stands upright and is always sunk at least 0.5 m under the lowest ground below its box,
so that no edge hangs in the air. The admin can change the 0.5 m for the whole world (`Spawn.StaticBurial`).

- **`GroundOffset`** can sink it deeper. It counts from the highest ground below the box: `-1.5` puts the bottom 1.5 m
  under that. Values from `0` to `-0.5` change nothing. On uneven ground an offset only shows once it sinks the piece
  deeper than the 0.5 m under the lowest ground already do. A static piece can't be lifted.
- **On uneven ground the high side is buried deeper,** by as much as the ground varies. `MaxHeightVariation` limits
  that.
- **So build a foundation:** solid blocks below the floor. To keep the floor clear on every side it has to be as high as
  `MaxHeightVariation` plus 0.5 m, or as `GroundOffset` if that is more. A building whose floor is its lowest layer has
  that floor in the ground.
- The bottom is counted in whole blocks. If the lowest blocks are slopes or half blocks, the piece can stand up to one
  block high. A deeper `GroundOffset` corrects that for a building. Under a loose piece put full blocks at the lowest
  points, or accept it.
- A build with an uneven bottom, such as a bridge with one longer pillar, stands by its lowest point. Its shorter parts
  can end in the air. Build all of them down to the same level, or sink the piece with a `GroundOffset`.

**A loose piece** lies on the slope with its bottom on the highest ground below it. A positive `GroundOffset` lifts it.
It can't be sunk.

An example of a `GroundOffset` that does nothing: a building on ground that falls evenly by 2 m over its 20 m is at
least 2.5 m deep on the high side. A higher offset doesn't lift it. For less burial set a lower `MaxHeightVariation` or
`MaxSlope`, so that the building only stands on flatter ground.

### How even the ground must be

- **`MaxSlope`** is the steepest ground the piece may stand on, in degrees. It is 25 if you leave it out. `90` switches
  the check off.
- **`MaxHeightVariation`** is how far the ground below the box may go up and down, in metres. It is 3 if you leave it
  out. For a loose piece it counts from the slope it lies on, so it says how rough the ground is and not how steep.

For a building set `MaxHeightVariation`, as on a slope the ground under it soon varies too much. For a vehicle set
`MaxSlope`. The anchor decides whether a place is good at all, so its limits decide how often your theme finds one.

- **The wider a building, the rarer a place for it.** `/sy diagnostics` shows [how often your theme found
  one](#see-it-come-by-itself).
- **Raise `MaxHeightVariation` only as far as the building can take it:** the height of its floor over its bottom, less
  0.5 m. A floor 2.5 m over the bottom gives 2 m. With more, ground can come up through the floor.
- **If a building is too rare,** give its theme more `Weight`, or give the prefab a deeper foundation and then a higher
  limit.
- **Keep `MaxSlope` below 30°.** On steeper ground most planets add rocks and bumps that Scrapyard can't see, so a piece
  can end up a few decimetres in the ground or over it. On the Moon and Triton it can happen on moderate slopes too. For
  a piece that must not do that, write `MaxSlope="10"`, or [keep it off these planets](#where-a-theme-may-appear).
- A slope alone does a loose piece no harm. A truck stands safely on 15°.

### Static and loose grids

**Which grid is static is set in the prefab.** The base of a building is a station. What is joined to it by rotors,
hinges, pistons or wheels stays loose. A vehicle has no static grid.

- **`ForceStatic="true"`** makes the base static if the prefab was saved without one. The base is the grid from which
  all others hang by rotors, hinges, pistons or wheels.
- **`ForceStatic: the prefab has … grids that no other grid holds`:** a grid that stands on locked landing gear, or
  hangs on a connector or merge block, counts as a grid of its own. A train car parked on a bridge is one. Then
  Scrapyard can't tell which grid is the base. A processing rule that removes a rotor or hinge can cause it too. Make
  the base grid a station in the prefab itself and leave `ForceStatic` out.
- A small grid can't be static.
- **Loose parts of a building must be above the ground.** The game pushes a loose grid out of the ground, which can
  break it. As a building is sunk by 0.5 m at least, a small grid of it has to start 0.5 m or more above the bottom of
  the piece. Where uneven ground would reach it, the building isn't placed.
- **`a small grid` or `a large loose grid of this static structure reaches … m below the ground on flat terrain`:**
  raise the part in the prefab. If a `GroundOffset` below `-0.5` sinks the structure, a smaller depth can help too. A
  small grid is checked again at every place. A large loose one isn't, so put it higher: 0.5 m plus `MaxHeightVariation`
  above the bottom keeps it out of the ground everywhere.

## Pools

A pool gives one of its entries, by chance:

```xml
<Pool Id="Yard clutter" Profile="Loose" NothingWeight="2">
  <Entry Prefab="Barrel" Weight="3" />
  <Entry Prefab="Dumpster" />
  <Entry Ref="Cars" />
  <Entry Ref="My Truck"><Conditions><Planets Blocked="Pertam" /></Conditions></Entry>
</Pool>
```

- **`Weight`** says how often an entry comes, compared with the others. It is 1 if you leave it out. Here the barrel
  comes three times as often as the dumpster.
- **`NothingWeight`** is the weight of nothing at all: how often the pool gives no piece.
- **`Entry Prefab`** defines a structure on the spot, with everything a `Structure` can have. You can name it elsewhere
  by its id, like any other. **Write a prefab this way only once in your mod.** In a second pool name it with
  `Entry Ref="Barrel"`, or both are lost. **`Entry Ref`** names a structure or a pool that is defined elsewhere, and
  can't have settings of a structure. Even `Loot=""` on it drops the entry.
- **An entry that names a pool and has no `Weight`** weighs as much as all entries of that pool together, with its
  `NothingWeight`. (In an anchor, where something must come, `NothingWeight` is left out of that sum.) Each piece then
  comes as often as if it stood in the outer pool: beside a shed of weight 1, a pool of three cars weighs 3. Write
  `Weight="1"` on each of several sets that should be equally common, whatever their size.
- Entries whose [conditions](#where-a-theme-may-appear) don't hold on a planet are taken out there before the draw.
- `Profile` on a pool holds for its inline entries that name none.

## Slots

A slot stands in a theme, where it counts from the anchor, or in a structure, where it goes with the structure wherever
that is used. A hangar with a car inside is a structure with a slot, and every theme that uses the hangar gets the car.
The piece that has the slot is the parent, for a slot of a theme the anchor.

```xml
<Slot Ref="Cars" Count="1-2" Chance="0.7" Spacing="4" Required="true">
  <Scatter Distance="5-10" />
</Slot>
```

- **`Ref`** names a structure or a pool. Or write `Entry` elements into the slot, as in a pool.
- **`Count`** is how many, 1 if left out. **`Chance`** from 0 to 1 is whether the slot is used at all.
- **`Spacing`** is how far its pieces stay away from the other pieces of the cluster, in metres. See
  [below](#keep-pieces-apart).
- **`Conditions`** say on which planets it is used.
- **One placement** says where: `Scatter`, `Pinned` or `Line`. It can come from a `SlotProfile`.

**The order counts.** Slots are placed in the order you write them, each with everything that belongs to it, so what is
written first has the first choice of ground.

**`Required="true"`** means that the parent can't stand here without this slot. The parent then tries another place, or
is left out. For a slot of the theme or the anchor, the whole place is given up and the next one is tried.

- One piece that stands is enough, whatever the `Count`. If the `Chance` said no or the pool gave nothing, that is no
  failure.
- Write required slots before optional ones, which can take their room.
- **Don't nest them deep.** Each required `Scatter` has 8 tries, and each level multiplies them: two levels make 64.
  With three levels the search can take seconds on rough ground, and no other cluster comes in that time. Pin what must
  be there, as a pin has one place.

### Scatter: somewhere around

`<Scatter Distance="5-10" />` puts each piece at a random spot 5 to 10 m from the parent, on the ground there, facing
anywhere. The distance is the open ground between the two boxes, seen from above, so it means the same beside a small
silo and a large hangar. Each piece has 8 tries and is left out if none of them fits.

- `Yaw="90"` gives it a fixed heading: a quarter turn to the right from the way the parent faces. All such angles go
  from −360 to 360.
- `FaceParent="true"` turns its front to the parent. A `Yaw` then counts from there: `Yaw="180"` turns its back to the
  parent.
- A `Distance` above 10,000 m gives a warning, as it is mostly a mistake. The value is used.

### Pinned: at a fixed spot

`<Pinned><Offset x="0" y="3" z="5" /></Pinned>` puts the pivot of the piece at this point, counted from the pivot of its
parent. The piece follows the parent when that is tilted. Use it for what stands inside or on top of something, such as
a car in a garage. [The authoring tool](#use-the-sy-authoring-tool) measures these numbers for you.

- **Turn it** with `Yaw`, or with `Forward` and `Up` for any direction. Without either it looks the way its parent does.
  For example, a quarter turn to the right is either of these:

  ```xml
  <Pinned Yaw="90"><Offset x="0" y="3" z="5" /></Pinned>

  <Pinned>
    <Offset x="0" y="3" z="5" />
    <Forward x="1" y="0" z="0" />
    <Up x="0" y="1" z="0" />
  </Pinned>
  ```
- **Only loose pieces.** A static building pinned like this would not stay static. Pin it to the ground instead.
- It may overlap its parent, and whatever that is pinned to. It may not overlap any other piece. Two pieces that are
  pinned to the same building can stand on different floors.
- A `Count` above 1 is an error, as all would stand on the same spot.
- The slope and the `GroundOffset` don't count for it.
- **`its Offset puts the piece far outside this structure`:** most often a sign is wrong or two axes are swapped: `y` is
  up and `-z` is forward. The slot is used as written, so if you mean it, leave it.

### Pinned to the ground: beside its parent

With `OnGround="true"` the piece stands at a fixed spot beside its parent, on the ground there:

```xml
<Pinned OnGround="true" Yaw="90">
  <Offset x="-22" z="-3" />
</Pinned>
```

This is 22 m to the left and 3 m ahead. The ground sets height and tilt, so `y` can be left out, and `Forward` and `Up`
aren't allowed. `Yaw` turns it from the way its parent faces.

- **Use it for everything loose on the ground beside a building.** A plain pin takes its height from the building. On
  uneven ground the piece then floats or is buried. It can also fall over, as it appears before the server has loaded
  the ground under it.
- The slope and the variation of the ground there have to suit the piece. There is one spot and no second try.
- **Keep it clear of its parent's blocks yourself.** Scrapyard places the piece also inside the box of its parent, and
  doesn't check whether a wall or a roof is there. Under a low roof the two get into each other and the piece breaks. A
  building is also sunk into the ground, so there is less room below its roof than in the prefab.

### Line: a row of pieces

A fence, a road or a train. The first piece starts the line, and each further one stands behind the last:

```xml
<Slot Ref="FencePanels" Count="4-6"><Line Distance="25-60" Direction="90" FaceParent="true" /></Slot>

<Slot Ref="FencePanels" Count="3-4"><Line Yaw="90" Direction="90"><Offset x="24" z="-12" /></Line></Slot>
```

- **Where it starts:** `Distance` puts the first piece somewhere around the parent, `Offset` at a fixed spot on the
  ground.
- **`Direction`** is where it runs, in degrees clockwise from the front of the first piece: 0 is ahead, 90 to its right.
  To copy a fence that stands in the game, measure its first panel with the [authoring
  tool](#measure-an-original-build), with the placement Ground. That gives `Offset` and `Yaw`. Then stand at this panel
  and look the way it faces: if the next one is on your right, `Direction` is 90, on your left 270, ahead of you 0.
  `Gap` is the open space between the two, 0 if they touch.
- **`Gap`** is the open ground between two pieces, 0 if left out, or a range such as `2-4`. As it counts from edge to
  edge, pieces of different length still join.
- **All pieces look the way the first one does.** `Yaw` and `FaceParent` turn the first. Without either it faces
  anywhere, and the line runs in any direction, also with an `Offset`. `Yaw="0"` makes it face as its parent does.
- **`NothingWeight`** in the pool leaves holes on purpose. Each hole is as wide as the piece before it. The first piece
  is never nothing.
- The line is straight and follows the ground up and down. Every piece stands on the ground of its own spot. On uneven
  ground a loose piece can lean into the one before it and is then left out.

**When a line finds no room.** Each piece has one place and one try there. One that finds no room, mostly because the
ground is too uneven, leaves a hole, and the line goes on behind it. No place is moved or added to make up for it. If
pieces are missing often, raise their `MaxHeightVariation` as far as they can take it, build them a deeper foundation,
or use shorter pieces.

- With an `Offset` that is so for the first piece too. A bridge can then have a hole beside it and its track further on.
- With a `Distance` the first piece tries eight spots. Without it there is no line, as nothing else says where the
  others belong.
- `Required="true"` asks for one piece of the slot, whichever it is. Holes never count against it.

### Keep pieces apart

Two pieces may touch but never overlap. **`Spacing`** keeps more room. A piece has the `Spacing` of the slot it came
from. Between two pieces the larger of their two values counts, also between a piece and its parent.

- **If one of these two values is larger than the largest `Distance`, the piece never finds room,** and nothing warns
  you at the load. This can also be the `Spacing` of the parent, of the `Anchor` or in `Defaults`. Make the distance
  larger.
- **Pinned pieces, and the first piece of a line with an `Offset`,** stand where you put them. They only must not
  overlap others.
- Pieces that are placed after a pinned one keep their distance from it. If they may come close to it, write
  `Spacing="0"` on the pinned slot, and they only keep their own `Spacing`.
- The further pieces of a line with an `Offset` keep no `Spacing` from the parent. From all others they do.
- The pieces of one line keep no `Spacing` from each other.
- **A scattered slot on a piece that is itself pinned inside a building** finds no room either, unless its `Distance`
  reaches outside the building. Pin it, or give the slot to the building.

### Let a slot face one of several ways

`Yaw` on a `Scatter` or a `Pinned`, fixed or on the ground, takes several numbers with spaces between them. Each piece
takes one of them, all as likely. So a car in a hangar can stand nose in or nose out:

```xml
<Slot Ref="Cars">
  <Pinned Yaw="0 180">
    <Offset x="0" y="1" z="5" />
  </Pinned>
</Slot>
```

- A number written twice counts twice: `Yaw="0 0 180"` turns about one of three pieces round.
- What a piece carries in slots of its own turns with it.
- A `Line` takes one number, since its pieces share the heading of the first.
- Choose a yaw when the piece stands as built and only looks another way, and [a pose](#let-a-piece-lie-in-several-ways)
  when it lies another way. The two work together.

## Let a piece lie in several ways

A wrecked car can come up on its wheels at one time and on its side at another. List the ways as `Pose` elements in a
`Structure`, an `Entry` with a `Prefab` or a `StructureProfile`. A profile serves a whole pool.

```xml
<StructureProfile Id="MayTip" MaxSlope="12">
  <Pose Weight="3" />    <!-- as built -->
  <Pose Roll="90" />     <!-- on its right side -->
  <Pose Roll="-90" />    <!-- on its left side -->
</StructureProfile>
<Pool Id="Wrecks" Profile="MayTip">
  <Entry Prefab="Car" />
  <Entry Prefab="Bus"><Pose /></Entry>  <!-- always as built -->
</Pool>
```

- The angles are in degrees and count from how the piece stands without a pose, with the `Yaw` or the `Up` and `Forward`
  of the structure.
  - `Roll="90"` lays it on its right side, `Roll="180"` on its roof.
  - `Pitch="90"` stands it on its tail, nose up.
  - `Yaw="90"` turns it a quarter to the right, seen from above.
  - They apply in this order, so `Yaw` always turns the piece on the map.
- **The `Yaw` of a pose goes the other way than that of a structure.** A pose turns the piece. The structure's `Yaw`
  says where its front is, and the piece is then turned so that this front looks ahead. So `Yaw="90"` on a pose gives
  what `Yaw="-90"` on the structure gives.
- `Weight` says how likely a pose is among the poses, not how often the piece itself comes. One with 0 is left out with
  a warning.
- The poses of a structure replace all of its profile's. A single `<Pose />` is the piece as built.
- `/sy structure` names the pose that came, such as `Truck, pose 2`, counted in the order you wrote them.
- Every pose is measured when the content loads, with a box of its own. A tipped car stands on its side, not half in the
  ground.
- Poses that turn the piece can't go together with a `Footprint`, a `Pivot`, a pinned slot or a `Line` with an `Offset`
  on the same structure. These name a point on the piece that fits one pose only, so the structure is rejected.
  Scattered slots and a `Line` with a `Distance` are fine.

`Poses="false"` on a `Slot`, a `SlotProfile` or an `Anchor` takes its pieces as built. Use it where only the piece as
built has room, such as a tight garage. Slots that these pieces have themselves aren't affected.

A theme is less strict: it may pin a slot to an anchor that has poses. The pin then stays at the same point whichever
way the anchor lies. For example, a lamp pinned to the roof of a bus hangs in the air when the bus lies on its side. Put
`Poses="false"` on the `Anchor` if the pin needs the anchor as built.

## Themes

```xml
<Theme Id="Farm" Weight="2">
  <Anchor Ref="FarmAnchors" />
  <Slot Ref="Clutter" Required="true"><Scatter Distance="5-10" /></Slot>
  <Slot Ref="Clutter" Count="0-3" Spacing="4"><Scatter Distance="15-30" /></Slot>
</Theme>
```

- **`Weight`** is how often the theme comes, compared with all themes of all mods that fit the planet.
- **`Owner`** is the tag of [the faction](#ship-a-faction-for-your-clusters). Mostly it stands in `Defaults`.
- **`Loot`** is the loot for its pieces, and also mostly in `Defaults`.
- **`Anchor`** is like a slot, but it has no placement and no `Yaw`: it stands at the chosen place, facing anywhere. It
  always comes, so its pool must have no `NothingWeight`, and neither may a pool below that. A `Chance` below 1 or a
  `Count` that starts at 0 is refused too, also when it comes from a profile.
- **An anchor can be a line,** `<Anchor Ref="Tracks" Count="10-20"><Line /></Anchor>`, without a `Distance`, `Offset`,
  `Yaw` or `FaceParent`. The first piece then is the middle of the cluster, and the other slots stand around that end of
  the line. Here `NothingWeight` is allowed and leaves holes.

### Where a theme may appear

`Conditions` can stand in `Defaults`, a theme, a slot or an entry of a pool:

```xml
<Conditions>
  <Atmosphere>Required</Atmosphere>
  <Planets Allowed="EarthLike, Mars" />
</Conditions>
```

- `Atmosphere` is `Required`, `Forbidden` or `Any`.
- `Planets` takes `Allowed`, `Blocked` or both, with commas between the names. Blocked wins. The name is that of the
  kind of planet and not the one a player gave it: `EarthLike`, `Mars`, `Alien`, `Pertam`, `Triton`, `Moon`, `Europa`
  and `Titan` for those of the game. For a planet from a mod it is the `SubtypeId` of its `PlanetGeneratorDefinition`,
  in an `.sbc` file in the `Data` folder of that mod. **Nothing warns you about a mistyped name.** It just matches no
  planet.
- Without conditions it may appear on every planet. Clusters only come on planets.
- **`Conditions` in a theme take the place of all of `Defaults`.** If `Defaults` ask for an atmosphere and the theme
  only names planets, the atmosphere no longer counts, so write it again. `<Conditions />` allows every planet.
- Conditions of a slot or an entry come on top of those of the theme.

### The marker of a theme

A cluster that nobody has visited yet can show a marker on the HUD, if the admin has turned signals on. `Signal` says
whether the clusters of a theme may have one, and how it looks:

```xml
<Signal Enabled="true" Label="Old yard" Colour="#C98B4A" />
```

- `Enabled` is `true` or `false`. With `false` the theme still comes, only without a marker.
- `Label` is the name that a player reads near the crosshair. It is one line of at most 64 bytes, and letters such as
  `é` or `ü` take two of them. Line breaks, tabs and invisible characters are refused.
- `Colour` is `#` and six hexadecimal digits for red, green and blue.
- All three are optional. What is missing comes from `Signal` in `Defaults`, then from the built-in values: `true`,
  `Salvage` and `#FFC341`.
- How far away a marker shows and how often is the same for all themes. Only the admin can set it.
- A structure that an admin places alone has no marker.
- **To look at yours,** turn signals on with `/sy settings Signals.Enabled true`, which counts at once. Make a GPS entry
  in the game where you stand, copy it, and go at least 3 km away from it. Type `/sy theme Farm at` with a space behind
  it, paste the entry and send the command. The marker shows for 3 seconds in every 15, as long as you are within 8 km.
  When somebody comes within 2 km the cluster counts as visited, and the marker is gone for good.
- **A beacon in the prefab** goes on sending after the visit. If it isn't meant to be found, remove the block with a
  processing rule or save the prefab with it switched off.

**A mistake in `Signal` never costs the theme.** A bad value is replaced by the inherited one, and the warning names it.
An unknown attribute, an element or a text inside it is ignored. If there are two `Signal` elements in one theme,
neither counts.

## Loot and datapads

Loot fills containers after a cluster was placed. What can be in a container is a *container type*, a definition of the
game in your `Data/ContainerTypes.sbc`:

```xml
<?xml version="1.0"?>
<Definitions xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xmlns:xsd="http://www.w3.org/2001/XMLSchema">
  <ContainerTypes>
    <ContainerType CountMin="1" CountMax="4">
      <Id>
        <TypeId>ContainerTypeDefinition</TypeId>
        <SubtypeId>MyCargoLoot</SubtypeId>
      </Id>
      <Items>
        <Item AmountMin="2" AmountMax="15">
          <Frequency>1.0</Frequency>
          <Id>
            <TypeId>Component</TypeId>
            <SubtypeId>Motor</SubtypeId>
          </Id>
        </Item>
        <Item AmountMin="100" AmountMax="400">
          <Frequency>0.5</Frequency>
          <Id>
            <TypeId>Ore</TypeId>
            <SubtypeId>Ice</SubtypeId>
          </Id>
        </Item>
      </Items>
    </ContainerType>
  </ContainerTypes>
</Definitions>
```

`Frequency` is how often an item is drawn, compared with the others. The game's own types are in its
`Content/Data/ContainerTypes.sbc`, and you can use them too. Many of them can also give a datapad with one of the game's
own stories, for example `PersonalItemsMilitary` and `BasicComponents`. No rule of yours has a say in that. If you don't
want them, write a type of your own.

A loot rule says which blocks get which type. `Container` is the `SubtypeId` of the type. `MyLockerLoot` is a second
type, written like the first:

```xml
<LootRules Id="BasicLoot">
  <Rule Container="MyCargoLoot" Count="0-6">
    <Block Type="CargoContainer" Subtype="LargeBlockSmallContainer" />
    <Block Type="CargoContainer" Subtype="LargeBlockLargeContainer" />
  </Rule>
  <Rule Container="MyLockerLoot" Fraction="0.5">
    <Block Type="CargoContainer" Subtype="LargeBlockLockers" />
    <Datapads From="SettlerStories" Chance="0.2" />
  </Rule>
</LootRules>
```

A set does something only where it is named. For your whole mod that is `Defaults` in the manifest,
`<Defaults Owner="SCRAP" Loot="BasicLoot">`. A theme or a structure can [name another](#which-loot-a-piece-gets).

- **`Count` or `Fraction`** is how many of the matching blocks get filled in each piece. `Count="0-6"` fills any number
  from none to six, `Fraction="0.5"` half of them. A fraction is rounded to the nearest whole number, and one above 0
  fills at least one block.
- **`Block`** names a type of block. Without `Subtype` it means all of that type. [The authoring
  tool](#copy-a-block-selector) copies this line for you.
- **Rules apply in the order written,** and each block is filled once. A later rule only chooses among what is left.

### Which loot a piece gets

The first of these that is written counts, and only that one:

1. the `Loot` of the structure itself, or else of its profile;
2. in a cluster of a theme, the `Loot` of the theme, or else of `Defaults` of the theme's mod;
3. for a structure that an admin placed alone, the `Loot` in `Defaults` of the mod that defines this structure. That
   also holds for the pieces that its slots bring, even from another mod.

`Loot=""` means none.

### What ends up in a container

**Loot is added to what the prefab has in it.** For each kind of item the container type draws an amount. What is
already in the container is taken off that amount. So a container that already has 1200 ice gets no more ice from a type
that gives 1200 at most.

- Prefabs carry whatever was in them when they were saved. If a container should hold loot only, empty it with a
  `<ClearInventories>` rule in the [processing rules](#processing-rules), for example
  `<ClearInventories Type="CargoContainer" />`.
- **The game never reaches `CountMax` of a container type.** With `CountMin` 1 and `CountMax` 4 a container gets one,
  two or three kinds of item. Write 5 if you want up to 4.
- The type needs an `<Items>` list with something in it. Without the element the game itself fails while it loads your
  mod. With an empty one Scrapyard reports an error and leaves out the rules that use the type.

**Which blocks can be filled.** Everything that has an inventory, also blocks that a player can't open in the terminal,
such as the freight blocks and the dead bodies: `<Block Type="CubeBlock" Subtype="Freight2" />`, with `Freight3` and
`DeadBody01` to `DeadBody06` in the same way.

- The old `DeadAstronaut` blocks have no inventory. A rule that names a block without one never does anything, and there
  is no warning. If a block stays empty, look in the game whether it has an inventory at all.
- Damaged and unfinished blocks are filled too.
- **Only the first inventory is filled.** In a refinery and an assembler that is the input. It takes only what the block
  can use, so most loot doesn't fit. Give an assembler ingots, or put the loot into a cargo container.
- A generator for oxygen takes ice and bottles only.
- A container that is full, or already has as much as the type would give, gets nothing, and no datapad either.

### Datapads

A datapad set has texts for the game's datapads. A rule puts them into the containers it fills:

```xml
<DatapadSet Id="SettlerStories">
  <Datapad Title="Day 41">
    The pump failed again last night. Marta says the well is fine and it's the wiring.

    We have water for six days. After that we walk to the depot.
  </Datapad>
  <Datapad Title="Notice to all tenants" Weight="2">
    Rent is due on the first. No exceptions this season.
  </Datapad>
</DatapadSet>
```

- In `<Datapads From="SettlerStories" Chance="0.2" Count="1" />`, `Chance` is whether a piece gets any and `Count` is
  how many it gets. Each goes into another container that got loot. If too few got some, the rest are left out.
- Within one cluster no text comes twice. When all of a set are used, it gives no more there.
- The indentation of the lines doesn't count. Blank lines between paragraphs stay.
- **Write the text in one piece.** A comment in the middle makes the game drop all that stands before it. Scrapyard
  reports it as `split by a comment or a CDATA section` and leaves the datapad out. Put comments outside the element.
- **Double every brace.** `{{` gives `{` and `}}` gives `}`. A single one is an error. For example, `Door code {{4711}}`
  shows as `Door code {4711}`.
- **Words that the game translates:** the game has a name for each of its texts, such as `DisplayName_Item_Ice`. Write
  it as `{{LOCG:DisplayName_Item_Ice}}`, and each player reads the word in their own language, here `Ice`. The names are
  in the game's `Content/Data/Localization/MyTexts.resx`. The text gets longer or shorter by it, so stay well below the
  limits.
- If the prefab has a datapad with the same title and text in that container, the two show as one item with the amount 2.

**How long a datapad may be.** One that breaks a limit is left out with an error, and the others of the set stay:

| Limit | What to do |
| --- | --- |
| Title and text together: 900 bytes. A plain letter is one byte, `ä` two, `界` three. This is the limit you meet first | Shorten the text, or tell the story in two datapads |
| Title: 250 characters | Shorten the title |
| Text: 999 characters, a line break counts as one | Shorten the text |
| No emoji and no other rare character, such as old scripts | Leave them out |

### Warnings about loot

- `none of the structures that can get this loot has a block the rule names`: check `Type` and `Subtype` of the rule. If
  they are right, the set may be named by the wrong structure or theme.
- `its Weight is 0, so it is never picked`: the datapad can never come. Give it a weight, or take it out.
- `the datapad set has no entries` and `every entry of the datapad set has a Weight of 0`: the rule gives no datapads.
  Look for errors in the set, or give its datapads a weight.
- `the set has no rule that can be used, so it fills nothing`: something names this loot set, but it has no rules left.
  If there are errors about its rules, correct those first.
- A block type that the game doesn't have gives a warning and matches nothing. It may belong to a block mod that isn't
  loaded. A container type that is missing or has no items costs the rule.

## Processing rules

A processing rule changes a prefab as it is placed, without a change to its file:

```xml
<ProcessingRules Id="Harmless">
  <RemoveBlocks Type="Warhead" />
  <RemoveBlocks Name="DeleteThisBlock" />
  <ClearInventories Type="CargoContainer" />
</ProcessingRules>
```

- Structures, profiles and `Defaults` name the set with `Processing`. It can name several, with commas between them. A
  structure with `Processing` of its own doesn't get the rules of its profile or of `Defaults`, so list those it still
  needs as well.
- **A mistake in a set costs the whole set and every structure that uses it,** as the pieces would otherwise keep blocks
  they should lose. This is so for an unknown element or attribute, a `RemoveBlocks` without `Name`, `Type` and
  `Subtype`, and a `ClearInventories` where those you write are all empty.
- **A mistyped block type or name costs nothing but the rule,** and the piece appears with the block. A type or subtype
  that the game doesn't have gives a warning, so look at the warnings in `/sy errors` too. A wrong `Name` gives none.
- A rule picks blocks by `Name`, `Type` and `Subtype`. All that you write must match exactly, with the same capitals.
- **Type and subtype** stand in the prefab file, in the element of the block. `xsi:type="MyObjectBuilder_Warhead"` is
  `Type="Warhead"`, without `MyObjectBuilder_`. The subtype is its `<SubtypeName>`, which can be empty. For a block with
  an inventory the [authoring tool](#copy-a-block-selector) copies both.
- **`Name` is the custom name that is saved in the prefab.** A block that was never renamed has none there. Use `Type`
  or `Subtype` for it.
- `<ClearInventories />` without any of the three empties every container of the piece, also turrets, reactors and gas
  generators. What is loaded in a gun stays in it.

**Parts that nothing holds.** If a removed block was all that held a part of the grid, the part comes loose as soon as
the piece appears:

- The largest part stays the piece. Every other part becomes a grid of its own and keeps its owner.
- A part of a building stays static as long as it touches the ground or ends within about 10 cm above it. One that hangs
  in the air falls, and takes damage as it falls.
- The box and the height are those of the whole piece, before anything comes loose.
- To keep the piece whole, don't remove that block, or connect the part in the prefab with another one.

### Check what a prefab still does

A piece appears with its devices as they were saved. Scrapyard stops and disarms nothing. With power, an armed warhead,
a sensor, a timer or a turret works as soon as the piece stands, and a hostile owner makes turrets shoot at players. So
a prefab can hold a trap. Before you save a prefab, switch off or disarm what should be dead, or remove such blocks with
a rule.

**Projectors:** the blocks of a cluster have no builder, so they count against nobody's block limits. A projector on a
wreck therefore projects without the check of block limits, even after a player has taken it over. Where limits matter,
remove them with `<RemoveBlocks Type="Projector" />`.

## What happens when a piece appears

**Trees** up to 2.5 m beside a piece are cleared. Under a building that happens only where the ground is loaded. A loose
piece in the cluster usually loads it. A building without one near can keep a tree inside. If yours should stand clear,
scatter a small loose piece such as a barrel close to it. Bushes, wild crops and boulders stay. An admin can turn this
off (`Spawn.ClearTrees`). Trees of a modded planet are cleared only if their type is `Tree`. If the planet names them
otherwise, nothing helps but to [keep your theme off it](#where-a-theme-may-appear).

**A loose piece moves a little** after it appears:

- A plain container moves by a few centimetres.
- A piece on legs tips onto them, as a wheelbarrow does.
- A vehicle on wheels sinks into its suspension, a very large one by more than a metre, and can lean a little. So leave
  room beside it and don't build anything close below it.
- A piece pinned above a floor drops onto it. Pin it as low as it fits.
- A small piece pinned on a loose one, such as a wheelbarrow on the roof of a truck, can fall over or fall off. Nothing
  prevents that. Pin it where it can't roll.

## Connect an editor

`Scrapyard.xsd` in the `Scrapyard` folder of the Scrapyard mod describes every element and attribute with its limits,
its default and what a mistake costs. An XML editor that knows the file suggests names, shows these texts and marks
mistakes. Visual Studio Code does so with the extension "XML" by Red Hat, for example. Both are free.

After you subscribed to Scrapyard and loaded a world with it, the file is in
`<Steam>\steamapps\workshop\content\244850\<number>\Scrapyard`. `<Steam>` is the Steam library that has the game, and
`<number>` stands at the end of the address of Scrapyard's Workshop page.

Copy the file into the `Scrapyard` folder of your mod and name it in the first element of each of your files. In the
manifest `SchemaVersion` and `Id` stay as they are:

```xml
<ScrapyardManifest SchemaVersion="1" Id="MyMod"
    xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xsi:noNamespaceSchemaLocation="Scrapyard.xsd">
```

```xml
<ScrapyardContent xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance"
    xsi:noNamespaceSchemaLocation="Scrapyard.xsd">
```

- Write `xsi` exactly so. With another prefix `/sy errors` lists the attribute as unknown. For a file in a subfolder
  write the way to the schema, such as `../Scrapyard.xsd`.
- Never list the schema in a `File` element. Your content works without all this.
- If your editor adds anything else that begins with `xmlns` or `xsi:`, such as `xsi:nil="true"` on an empty element,
  take it out.
- Keep comments outside elements that hold text, such as `File`, `Atmosphere` and `Datapad`. A comment inside can cost
  the datapad, and in the other two the whole file.

**The editor doesn't find everything.** Whether a prefab, another mod or a referenced id exists, and what a profile
brings in, shows only when the world loads. Neither does it know every limit: `Count="5-2"`, `MaxSlope="200"` and
`Chance="5"` pass the editor, and `/sy errors` names them. The other way round, the editor can mark something that the
game only warns about.

## Try your content

### Inspect a loaded world

After the world loads, `/sy errors` lists what was wrong, and `/sy content` everything that is in use. Both are for
admins, and put their text into the clipboard, so paste it into an editor. If there is nothing to list, `/sy errors`
says `No errors or warnings.` in the chat.

- **Each error names the mod, the file and what to do.** An error in an addition to another mod's pool names the mod
  that adds.
- **An unknown name costs the smallest part it is in,** such as the entry, the slot or the rule. Correct the name first
  and load again. What seemed to be missing in that part is not reported as well, because it may be there under the
  wrong name.
- **Some mistakes cost much more.** A slot whose `Profile` can't be found counts as `Required` if it doesn't write that
  itself, as the profile may say so. So it costs its parent too, up to the whole theme. A mistake in a set of
  [processing rules](#processing-rules) costs the whole set and every structure that uses it. One in `Defaults`, other
  than in `Signal`, costs all content of your mod, and so does one in the first element of the manifest.
- **Something that needs what was left out is left out too,** each with its own message. So begin with the first error.
  Only missing loot or datapads cost nothing else: the structure stays and gets none.
- Warnings leave nothing out but what they name. Read them too: most of them mean that something of yours never comes or
  does nothing.

`/sy content` counts what is in use, with what other mods added. A pool that is an entry counts as one, and so does a
slot with a range.

**`/sy show theme Farm`** shows a theme as it is used, with all its values and where each comes from. The same works
with `structure` and `pool`, and for a single slot as below. Profiles, loot rules, processing rules and datapads have no
such view: `/sy content` lists them with the number of their rules or texts, and the lines of a structure name those it
uses. A line looks like this:

```text
MaxHeightVariation  3 m  [Direct MyMod/Station]  replaces 2 m
```

Here the structure itself says 3 m, and that takes the place of the 2 m from its profile. If you change the profile,
this structure keeps its 3 m. The brackets say where a value comes from:

| In the brackets | The value stands in |
| --- | --- |
| `Direct` | the item itself |
| `Profile` | the profile that the item names |
| `PoolProfile` | the profile that its pool names |
| `ModDefaults` | `Defaults` of the manifest |
| `Extension` | an addition of another mod, or of yours |
| `built-in` | none of your files. It is the built-in value |

- `/sy show slot theme Farm anchor` shows just the anchor, `/sy show slot structure "My Hangar" 1` its first slot. Slots
  are counted as they are in use, so one that was left out changes the numbers.
- A weight marked `[sum of the pool]` belongs to [a pool without a `Weight`](#pools). On a planet where some entries
  don't hold it is lower.
- **`[path withheld]`** stands for a text of yours that looks like a path on a disk or a web address, for example a
  label like `Fuel / Water`. The report hides it, as reports get posted in public. The game uses your value as you wrote
  it.

### Place it

`/sy theme Farm` places a whole cluster ahead of you, and `/sy structure "My Hangar"` a single structure with what
belongs to it. Both take more words:

```text
/sy theme <id> [seed <number>] [at <place>]
/sy theme Farm seed 110 at GPS:Field:-45123.5:14700.25:-2160.125:
```

The place is on a planet, either three numbers `<x> <y> <z>` or a GPS entry that you copied in the game and paste there.
More about both commands is in the [guide for admins](Admin-Guide.md#place-a-cluster).

- **For `/sy structure` your mod needs an `Owner` in `Defaults`,** as a structure without a theme has no other source
  for its faction.
- The answer has the seed, a number from which all choices by chance come. With `seed <number>` you get the same choices
  again, for example to look at a mistake once more.
- **To try again,** remove what you placed: turn on the creative tools on the admin screen (Alt + F10), aim at each grid
  and press Ctrl + X. Or go a few hundred metres further. A save from before is quicker when you test a lot.
- **`not placed: …`** says why this place doesn't suit it:

| The answer has | What to do |
| --- | --- |
| `the theme '…' is not for this planet (…), or its anchor has nothing to give here` | The [conditions](#where-a-theme-may-appear) of the theme or of all its anchors don't hold on this planet. A command keeps to them too. Go to another planet, or change them |
| `height variation … m over MaxHeightVariation … m` | The ground is too uneven there. Try a flatter place, or raise the limit if the piece can take it |
| `slope …° over MaxSlope …°` | Too steep. Try a flatter place, or raise `MaxSlope` |
| `the ground under it would take … terrain samples, more than the 100000 …` | The piece is far too large. Mostly a number in its `Footprint` is mistyped |
| `the spacing of … m to its parent is over its largest Distance of … m` | The piece can never stand there. Lower the `Spacing` or raise the upper end of `Distance` |

Such an answer can also come from a `Required` slot of the anchor that found no room. The numbers in it name the limit
that failed at the last try.

### See it come by itself

A command places the theme you name, whatever its `Weight`. To see that it also comes by itself:

1. Go to a planet that suits your [conditions](#where-a-theme-may-appear), in a new world that has only your content
   mod. `/sy director` must answer `Director on`. If not, `/sy director on` switches it on.
2. The first cluster comes within about a minute. `/sy clusters` lists it, with its theme, distance and direction.
3. For the next one travel 6 km. It comes with a chance of 60 %, and not within two minutes of the last. To speed that
   up in your test world, type `/sy settings Director.SpawnChancePerTrigger 1` and
   `/sy settings Director.TravelDistanceTrigger 1000`, and load the world again.
4. `/sy diagnostics` shows how often each theme came and how often it was tried. If yours is tried and rarely comes, or
   none comes at all, its anchor [finds no even ground](#how-even-the-ground-must-be).

### When a changed prefab is ignored

The game keeps a binary copy of each prefab file next to it, with the ending `.sbcB5`. It reads that copy from then on
and does not notice that the `.sbc` was changed. After you edit a prefab file, delete the `.sbcB5` beside it and load
the world again.

**`is not as it was measured at load`:** a prefab has other grids or another number of blocks than when the world was
loaded, and the piece is left out. The file was changed while the world was running, or another mod changed the prefab.
Load the world again. If it comes back, use a copy of the prefab under another name.

### What loads without a warning and still doesn't work

- a `MaxSlope` of [30° or more](#how-even-the-ground-must-be),
- a scattered slot whose [`Spacing` is larger than its largest `Distance`](#keep-pieces-apart),
- a scattered slot on a piece that is itself pinned inside a building, unless its `Distance` reaches outside,
- a `Required` slot written after optional ones, which can take its room,
- a mistyped name of a planet in [`Conditions`](#where-a-theme-may-appear),
- a [loot rule](#what-ends-up-in-a-container) for a block that has no inventory,
- a wrong `Name` in a [processing rule](#processing-rules).

## Measure an original build

With the SY Authoring Tool you measure where one build stands beside another, and copy the result as a `Pinned` element.
The builds can be made by hand or pasted in Creative, before either prefab exists.

Select the grid that should own the slot as the **Parent**. For example, a crate resting on a truck inside a hangar can
be pinned to either the truck or the hangar. Select the truck to save the crate's position relative to the truck bed.
Select the hangar for a position relative to the building. A pin sets where the piece appears. It doesn't attach the
grids.

### Use the SY Authoring Tool

1. As an admin, run `/sy tool` with a living character and room in your inventory. Open **G → Character Tools**, put
   **SY Authoring Tool** on the toolbar and equip it. In Creative you can put it on the toolbar without the command. If
   G doesn't show the tool after you became an admin, close and open G again.
2. Press the key for **Reload** in the game's controls until the title is **Measure**. It cycles through **Measure →
   [Loot](#check-loot-rules) → [Ground](#preview-a-groundoffset) → Measure**. In **Select Parent Grid**, aim at the
   parent and left-click. If the line of controls at the upper right of the screen says **Measure Child Grid**,
   right-click first. Check the pale blue **Parent** label and the **[P] Parent** tag on the grid.
3. Aim at a separate child and left-click. Check the name beside the sand-coloured **Measured** label, then the
   placement and the offsets. Paste the `<Pinned>` XML into the slot and look at it before you measure again.
   `Sent to clipboard` only says that the copy was tried. The paste shows whether it worked.
4. Left-click another child to use the same parent again. The sand-coloured line counts down how long the result shows,
   about 20 seconds. The parent stays selected. Right-click to change the parent or to cancel a measurement.
   `/sy measure clear` clears the selection.

Put the tool away to hide its controls. The panel at the upper right stays with the same names, warnings and remaining
time. With chat commands alone it shows too.

**The placement.** With a parent selected, **Shift + right-click** switches it. **AUTO**, **FIXED** or **GROUND** stands
at the right of the heading. The panel still shows the last result.

| Placement | When to use it |
| --- | --- |
| Auto | Start here. On the deck of a grid it normally gives Fixed, on terrain Ground. If the support is unclear, choose a placement and click again |
| Fixed | Keeps the full position and tilt of a loose child. It gives a [plain pin](#pinned-at-a-fixed-spot) |
| Ground | Works out height and tilt anew from the terrain. It gives a [pin to the ground](#pinned-to-the-ground-beside-its-parent). A static child always needs it. Check the heading and the horizontal offsets |

A new parent sets the placement back to Auto. If you see **No parent**, right-click to get to **Select Parent Grid** and
select one.

**Messages.** After a click, look just below the panel. Red errors stay for about five seconds and green confirmations
for about three. Amber text is a warning. **SY error · See chat** or **SY warning · See chat** means that the reason and
the remedy stand in the chat.

**While you paste a grid** all three tools pause. After placing or cancelling, let go of the controls and wait for the
line of controls to return. They stay paused after a paste that failed, for example after Ctrl + C aimed at the sky, as
there is nothing that you could place. Press Esc or choose slot 0 on the toolbar.

### What one click takes

- **The first thing in view counts,** up to 150 m from the camera. Blocks without collision let the click through. If
  something is in the way, move or look from another side.
- **Two surfaces meet under the crosshair** means that two builds are equally close there. Aim farther from the edge.
- **Everything joined by a rotor, piston, hinge or wheel is one piece,** whichever part of it you click. A connector or
  a locked landing gear doesn't join, so a ship locked to a deck is a piece of its own.
- **Pick a child outside the parent's group:** parent and child are joined by a rotor, piston, hinge or wheel. Separate
  them, or make both one prefab.
- It works on foot, from a cockpit, through a camera block, in third person and as a spectator.
- **Measurement busy** means that you clicked faster than the server answers. Wait a moment and click again.

### Use the values of a definition

A build in the world is measured as it stands. If a structure is defined for it already, that can have another pivot,
facing or box, and processing may remove some of its blocks. A pin measured without them then puts the piece beside its
place or turned.

- **A piece that Scrapyard has placed** is measured with its definition. You need nothing more. The tool calls such a
  piece *tracked*: Scrapyard still knows which structure it is, until a player takes it over or it breaks apart.
- **For another build** the tool looks at the name of its grid, the one that the terminal shows under Info. If that is
  exactly the id of a structure or the name of its prefab, and the structure has another pivot or facing, a line ends
  with **[Shift + LMB] Use** and a name. LMB is the left mouse button and RMB the right one. Check that it is the right
  one, aim at the same build and press **Shift + left-click**. The measurement is repeated with the definition, and the
  corrected pin is copied. The pin copied before ignores the definition.
- Shift + left-click keeps using the definition shown beside **As**, for example after you moved the child. A plain
  click measures the build as it stands again.
- **[RMB] Correct the parent** (or **the child**) means that the advice is about the other one. Right-click first, then
  use Shift + left-click there. Correct the parent before you measure its children, and measure those again that you had
  measured already.
- **Different grid** means that you aimed at another build. Nothing was copied or changed. Let go of Shift to measure
  that build instead.
- The advice for a child ends with its result after about 20 seconds. Click the child again to get it back.
- **In chat** name the definition with `as`: `/sy measure parent as "MyMod/My Hangar"`, or
  `/sy measure ground as "MyMod/My Fence"`. Put names with spaces in double quotes, and also a name that is a word of
  the command, such as `parent`.
- **After you changed a cockpit or Remote Control, save the prefab first** and measure with the definition then.
- **Static pieces require ground placement.** The definition makes the piece static, though your copy is a ship. Use
  `/sy measure ground as "…"`.

A copy of a piece that Scrapyard placed can lack the cockpit or Remote Control that gave it its facing, since processing
took it out. With a definition it then takes the facing of the saved prefab, if the grid still matches that.

A block that processing removes can still hold up the build you measure. **Check a tracked copy** means: place the
structure with `/sy structure` and measure that one.

### Read the outline

- **The outline is a snapshot.** It moves with the build but doesn't notice a turned rotor or a changed suspension.
  Measure again after such a change. **Moving snapshot** means that the grid was moving when you picked it.
- From far away it is hard to see, as it doesn't grow with the distance. Go closer to check the box.
- It goes around whole blocks, so it can stand a little off a build whose sides are half blocks.
- **Outline hidden · out of range or gone** appears on a server when you are too far from the grid. The outline returns
  when you do.
- **Outline unavailable** means that there is no outline for this measurement: the parent's grids have changed, or there
  are too many of them. The values and the copied pin are still right. Select the parent again if you changed it.

### When the parent is lost

The parent stays selected until you clear it or something of this happens. Then select it again.

- You left the server or lost your admin rights, or the world was loaded again.
- The parent was split or merged, had a rotor, piston or hinge with its other part added, lost a part that was joined to
  it, or is gone.
- Scrapyard stopped tracking it, for example since a player took it over. **It is measured as it stands then,** and its
  pivot or facing can differ from its definition. Name the definition with `as`, or select a fresh copy.

Dying, a respawn, a seat or another camera don't matter.

### Why Auto can't tell what a build stands on

**Support unclear** isn't an error in your build. Auto only decides if one kind of support is certain. Look at the build
yourself. Then choose Fixed if a grid alone carries it, or Ground if the terrain does.

| What can cause it | What to do |
| --- | --- |
| The build touches both a grid and the terrain | Move it so that only one of them carries it |
| The build hangs over the edge of a deck, close to the terrain | Choose the placement |
| More than eight wheels, or more than 32 landing gears and connectors together | Choose Fixed on a platform and Ground on terrain |
| A long build on terrain beside another grid. With large grids this can start at about 20 m, measured across the corners of its box | Choose Ground, or measure away from the other grid |
| A long hull with wings across a slope | Choose the placement, or measure on level ground |
| A build that lies deep in a steep deck | Choose Fixed |
| A hook over a wall, or another support between two undersides of the build | Choose Fixed |
| Modded blocks with an unusual shape, or terrain that is being dug | Choose the placement |

Auto can overlook a very thin support. So look at the placement it shows before you use the pin.

### When there is no ground pin

A ground pin needs one planet under both pieces. Choose Fixed if the child is loose and

- you are in space or in artificial gravity only,
- the gravity of two planets overlaps there,
- the piece faces almost straight up or down, as it has no heading then. Or give its structure another facing.

A child with a static grid always needs Ground, even if you click a rotor or a wheel on it. So it can't be measured in
space. Measure it on a planet.

### A vehicle inside a building's prefab

A prefab can hold a building and vehicles that aren't joined to it, such as a bridge with a locomotive and wagons.

- **The building can be measured,** as parent or child. The tool measures from its static grid, so the pin stays right
  after a vehicle in it has been driven away. The vehicles return to their places in the prefab at the next spawn.
- **A vehicle of such a prefab gives values and no pin,** also as the parent. The tool shows **Measure only**. It
  already comes with the building, and a slot would spawn it twice. Another placement or `as` doesn't change that.
- To get a pin, make two prefabs with a structure each, reload the world, spawn both and measure again. **Don't use the
  values you saw before.** The vehicle can get another facing when it stands alone, and the building another pivot when
  the vehicle is gone.
- A vehicle that you spawned from a structure of its own and parked in the building gives a pin.
- A prefab without a static grid whose grids aren't all joined can't be measured once Scrapyard has spawned it. Split it
  into one prefab for each joined group.

### Builds the tool refuses

| Message | What to do |
| --- | --- |
| **Build too large** | At most 64 grids and 8,192 blocks. The boxes around the grids may have room for one million blocks together, for example 100 × 100 × 100. If grids are only joined by connectors or landing gear, take them apart and pick one. A single build of this size can't be measured. Count its offset by hand from the [pivot](#the-pivot-and-the-box), 2.5 m for each large block, or make several prefabs of it |
| **Partly tracked build** | A part of a spawned piece is missing or something was added to it. Spawn it again and measure that one |
| **Detached grid** | Aim at the original section, not at a part that came off |
| **Restore the base to a station first** | The static grid of the prefab was converted to a ship. Convert it back, or spawn it again |
| **Can't measure this grid** | Type the command that the tool names. The chat has the reason |

In the chat the reason can be that grids of two spawns are joined, so take them apart, or that the cluster is still
spawning, so wait until it has finished.

### Measure a piece that can lie in several poses

Nothing records which pose a spawned piece stands in, so Measure and Ground read it as the piece as built. For a
structure with a turned [pose](#let-a-piece-lie-in-several-ways) they warn with **Several poses. Use one as built.** and
the chat names the structure. They still copy the pin or the offset.

- **Measure a piece that stands as built.** The pin then fits every pose, as each stands on its own bottom centre, where
  there is room for it. Use `Poses="false"` on a slot without that room.
- A **Fixed** pin measured on a tipped child has the tilt in it. It is right only for a slot with `Poses="false"`.
- A **Ground** pin measured on a tipped child drops the tilt, and it is off to the side by about half the height of the
  piece.
- A tipped parent gives a wrong pin, and the **Ground** tool gives a wrong offset for a tipped piece.
- A pasted build gives no warning, as Scrapyard doesn't know which structure it is.

### Precision of copied pins

A copied pin looks like this:

```xml
<Pinned>
  <Offset x="-1.692" y="2.5" z="9.201" />
  <Forward x="-1" y="0" z="0" />
  <Up x="0" y="1" z="0" />
</Pinned>
```

**Paste the numbers as they are,** with all their digits, so that the piece keeps its place.

If the parent is itself pinned at a tilt, check the whole assembly after spawning. A small change can turn a piece on
the ground farther down the chain, especially when the piece points nearly straight up or down.

### After you made the prefabs

A pin that you measured on two hand-built grids is right as long as the prefabs match them. Measure again if a saved
prefab has another facing, footprint or pivot than the build you measured, for example because processing removes blocks
that stood out of it.

### Use chat instead of the tool

The tool and the chat share the selected parent. Aim at it and run `/sy measure parent`, then click children or use
`/sy measure`. A typed `fixed` or `ground` holds for that command alone. Use chat for the details of a rotation and for
a definition that the tool doesn't suggest. Mouse clicks count again after you close the chat. `/sy measure clear` works
without aiming.

## Measure a wheeled vehicle

Park the vehicle and let the suspension settle. Select the platform with `/sy measure parent`, then aim at the vehicle
and run `/sy measure fixed`. Save the vehicle for its prefab without moving it in between. It doesn't matter which of
the two you do first.

- **Small differences in the height of the suspension are normal.** If you measure [with a
  definition](#use-the-values-of-a-definition), the tool compares the vehicle with the saved prefab and warns when they
  differ by more than 20 mm. Then let it stand still for some seconds, save it again and measure again.
- With a fixed pin, a wheel that has turned about its axle makes no difference, neither on the parent nor on the child.
  Steering, suspension travel, an off-centre axle or blocks attached to the spinning part do.
- The outline can change as the wheels turn, as it shows the room of whole blocks.
- **Leave room above it.** Even a correctly placed rover can bounce as the suspension settles, with large wheels by up
  to half a metre.
- **On the ground,** wheels that stand differently in the saved and the measured vehicle can shift it along a slope.
  Save and measure without moving it here too.
- **Modded wheels that aren't round:** the pivot goes by their shorter diameter. Check how such a vehicle stands.
- If the structure has a `Footprint`, the pivot follows it. A `Min` with a positive `y` can put the tyres or the body
  inside the ground.

## Preview a GroundOffset

Equip the tool and press **Reload** until you reach **Ground**. Aim at the piece and left-click once. You can look away
while adjusting [its `GroundOffset`](#how-high-it-stands).

- Turn the mouse wheel to change **Draft** by 0.25 m per notch. Hold Shift for 0.01 m. Shift + left-click raises it by
  0.25 m and Shift + right-click lowers it by the same amount.
- Left-click to check the draft on the server. If the result changed, look at the new preview and click again. After
  **Sent to clipboard**, paste the attribute into the structure and compare the value.
- Right-click to clear the trial. **Reload** goes on to Measure with its parent still selected.
- **In chat:** aim and type `/sy ground -1.75` for an exact value, or `/sy ground` for the one in use. `/sy ground copy`
  and `/sy ground clear` work without aiming again.

**Check the final value on a spawned copy.** A pasted build has no definition, so Ground takes the built-in limits of
25° and 3 m and the build as it stands. The **Frame** row says so. If the definition sets a lower `MaxSlope`, Scrapyard
can refuse a slope that Ground accepts. Place the structure with `/sy structure` and select that copy to use its own
limits.

**What you see.** The grey box goes around the blocks as they stand when the trial starts. The amber rectangle is where
the bottom would be, before the piece settles. Faint dashes run through terrain and walls, solid lines are visible. Cyan
lines connect matching corners.

- **Draft** is the offset you try, **Effective** the one in use now.
- **Bottom shift** is how far the bottom moves at the centre, positive upwards. A full panel leaves it out. **Effective
  bottom shift** appears when the box of the definition differs from the grey one.
- On a static grid the amber rectangle can stand still through several steps down, as the piece is sunk that deep
  anyway.
- Dots show where the terrain was sampled. **Low** and **High** are heights relative to the terrain at the pivot. A deck
  can lie well above the rectangle.
- For a vehicle, **Grid** and **Terrain** ticks point to what its wheels touch. **Gap at probes** is shown when its
  wheels hang in the air: the least distance from a wheel to what is below it, looked at in a few places under each
  wheel. The vehicle drops by about that much, so lower the draft if it is more than a few centimetres. A tick can also
  be missing when the wheel does touch, for example on a moving deck.
- **Other groups respawn** means that the prefab also has vehicles or other grids that aren't joined to this build. They
  come with it, and Ground doesn't show them. Your offset holds for all of them. Look at a spawned copy, and give them
  no [slot of their own](#a-vehicle-inside-a-buildings-prefab).

| Message | What to do |
| --- | --- |
| **Moved or stale** | The build moved. This can happen on a parked rover too, by small movements of its suspension. Let it settle, left-click to refresh, and check the new preview before you copy. If it keeps coming back, Ground can't hold that rover long enough to copy an offset. Type the value by hand and check it on a spawned copy |
| **Out of range** | You are too far from the grid. The draft stays. Go back and left-click, or right-click to clear the trial |
| **Support survey unavailable** | Left-click to see the contacts again |
| **Wheel limited to eight steps** | A very fast turn counts as eight steps at most. Turn on until the draft is right, or type the value |
| **Wheel reset. Retry or Shift-click.** | The tool couldn't tell a turn of the mouse wheel from leaving the game's window. Wait a moment and turn it again |

A warning that an offset changes nothing doesn't stop the copy, as it can matter on other ground.

## Check loot rules

As an admin, equip the [SY Authoring Tool](#use-the-sy-authoring-tool) and press **Reload** until you reach **Loot**.
Right-click cycles **Inspect → Preview → Overlaps → Inspect**. Left-click acts on the block under the crosshair.

### Copy a block selector

In **Inspect**, aim at a block with an inventory and left-click, or type `/sy loot inspect`. After **Sent to
clipboard**, paste into the `<Rule>`. A small cargo container of a large grid gives this:

```xml
<Block Type="CargoContainer" Subtype="LargeBlockSmallContainer" />
```

- Some blocks of the game have no subtype. The large O₂/H₂ generator gives `<Block Type="OxygenGenerator" />`. The
  warning **Matches every subtype of this type** means that the rule also takes the small one.
- Armour and other blocks without an inventory leave the clipboard alone.
- A block without collision, such as a camera, a sensor or a control panel, doesn't stop the aim. Inspect then takes the
  block behind it.
- If the grid changes meanwhile, aim again and retry.

### Scan a build

Switch to **Preview**. Aim at any block on the build, including armour.

- **A piece that Scrapyard has placed:** left-click. It is checked with its own rules, and parts that split off belong
  to it. The panel says how many grids were left out since a player has claimed them. The mouse wheel can't choose other
  rules here, and in chat another set is refused.
- **Any other build:** scroll to choose the **Loot rules**. Wait for the name to appear, then left-click. Scrolling
  alone never scans. The result is what would happen: it covers only the group you aim at, as if no player owned it, and
  takes no block out by processing. So a rule with `Count` or `Fraction` can choose from more blocks than it has on a
  spawned copy.

While a scan shows, click again to use its rules once more on the same build. To use them on another build, scroll by
**one notch** in either direction, then click. The first notch only brings back the set you had, and further ones change
it. Going once through Inspect cancels the choice and brings the last scan back.

In chat, use `/sy loot preview` or `/sy loot overlaps` for a piece that Scrapyard has placed. For another build name the
set each time, for example `/sy loot preview MyMod/BasicLoot`. The short name is enough if only one mod has it.

- **Selection unavailable.** means that a part of Scrapyard failed to start in this world. Load the world again. If it
  comes back, it is no fault of your content: report it on Scrapyard's Workshop page, with the lines that have
  `Scrapyard: error:` in the game's log, which is the server's if you play on one. The newest `SpaceEngineers_….log` in
  `%AppData%\SpaceEngineers` is that of your own game.
- **Scrolling too fast. Try again.** Turn the wheel by one notch again.

### Read the result

**Aim** has the block you picked and **Match** up to three matching rules with their containers. If **More** appears,
run the same scan in chat for the full list. Each block counts once, even with two inventories, and so do several
matching lines in one rule.

| Marker | Matching rules |
| --- | --- |
| Dash | None |
| Cyan plus | One |
| Amber diamond | Two or more |

Right-click from Preview to **Overlaps** to show just the diamonds. The totals stay the same.

- **Eligible** counts blocks that could be filled. An earlier rule may skip a block and leave it for a later one. No
  view rolls loot, reads items or changes an inventory.
- **Cluster loot pending at scan** means that the containers of the cluster weren't all filled yet. You can ignore it.
- At most eight rows of rules and 48 markers fit in a result. **Omitted** says how many are missing. Use the totals for
  large builds. If markers are missing on a server, move closer and scan again. A marker also stays away when it would
  lie behind a panel, at the edge of the screen or too close to another.
- A build can be [too large](#builds-the-tool-refuses) for Inspect and for a scan. A set of rules can be too large for a
  scan as well: it may have 256 rules, 4096 `Block` lines, and 65,536 when you multiply its `Block` lines by the types
  of block in the build. `Preview limit exceeded` names the limit that was hit. Scan a smaller build with some of the
  blocks then. The set itself still works, as only the scan has these limits.

Adding or removing a block on the build ends the scan. Putting the tool away hides the controls and leaves the result.
After about a minute hidden it clears by itself. `/sy loot clear` forgets the scan and leaves the other tools and the
clipboard alone.
