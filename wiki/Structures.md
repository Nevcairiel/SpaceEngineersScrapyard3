# Structures

A [structure](Content-elements.md#structure) is a prefab with rules for how it stands on the ground:

```xml
<Structure Prefab="My Hangar" MaxSlope="8" MaxHeightVariation="2" GroundOffset="-1.5" />
```

## Which way it faces

Every structure has a front and a top. Scrapyard takes them from the prefab in this way:

1. **It chooses a grid.** This is the static grid with the most blocks. If there is no static grid, it is the grid with
   the most blocks.
2. **It looks for a block on this grid that shows the front.** It takes the first of these that it finds:
   1. A cockpit that works and can control a ship, the main cockpit before others.
   2. A Remote Control, the main one before others.
   3. A seat or a bed.
   4. An AI flight block.

   If this grid has none of them, Scrapyard looks at all grids of the prefab. A block that is removed by processing
   still counts here.
3. **If there is no such block, it uses the grid's own front and top,** as the game does with its own stations. In the
   prefab file, this is the front of a block without a `<BlockOrientation>`. So if you build upright and towards the
   grid's own front, you don't have to do anything.

This means that a passenger seat or a toilet doesn't matter as long as there is a Remote Control. A cockpit that is too
damaged to work doesn't count either.

**To see where the front is,** use the [SY Authoring Tool](Measure-a-build.md#use-the-sy-authoring-tool). Select the
grid as the parent, put a small dynamic grid beside it, and measure that one. Then look at the `Offset`:

- A negative `z` means that the small grid is in front of the parent, a positive `z` that it is behind it.
- A positive `x` means that it is on the right, a negative `x` that it is on the left.

If the front is wrong, correct it on the structure in one of two ways:

- **`Yaw`** turns the front, in degrees, clockwise seen from above. `Yaw="180"` is right for a vehicle that faces
  backwards.

  Another example is a fence panel whose long side runs from its back to its front. With `Yaw="90"`, the long side runs
  from left to right. In a [line](Pools-and-slots.md#line-a-row-of-grids), such panels need `Direction="90"` to stand
  side by side.
- **[`Up`](Content-elements.md#up) and [`Forward`](Content-elements.md#forward)** set the top and the front directly.
  Use them if the prefab lies on its side, or if its controls face different ways. Always write both, and don't use
  `Yaw` with them. The directions are along the axes of the grid's blocks. To find them:

  1. Choose a block in the prefab whose top and front you know, and find it in the prefab file.
  2. Read its `<BlockOrientation>`. If it has none, it is `Forward="Forward" Up="Up"`.
  3. Write the two directions as numbers:

  | In `<BlockOrientation>` | x | y | z |
  | --- | --- | --- | --- |
  | `Right`, `Left` | `1`, `-1` | `0` | `0` |
  | `Up`, `Down` | `0` | `1`, `-1` | `0` |
  | `Backward`, `Forward` | `0` | `0` | `1`, `-1` |

  For example, a tower lies on its back in the prefab. It has a lamp that should stand upright, with
  `<BlockOrientation Forward="Up" Up="Backward" />`:

  ```xml
  <Structure Prefab="My Tower">
    <Up x="0" y="0" z="1" />
    <Forward x="0" y="1" z="0" />
  </Structure>
  ```

`/sy errors` can list this:

| Error or warning | What it means and what to do |
| --- | --- |
| **Warning:** `the prefab has several blocks that are equally good to take its orientation from, and they face different ways` | Scrapyard uses the first one in the file, and the message names it. To choose yourself, set `Up` and `Forward` on the structure. Or make the right one the main cockpit or main Remote Control in the game, and save the prefab again. A `Yaw` doesn't remove the warning, because it turns from the first one |

**The axes** are the same as in the game. Seen from the grid, `x` is to the right, `y` is up, and `-z` is forward. So
`z="-3"` is 3 m in front.

## The pivot and the box

**The box** goes around all blocks of the prefab. For a tower crane, that includes its long arm. **The pivot** is the
point by which the grid is placed. It is the middle of the bottom of the box. For a bridge with two pillars, it is
midway between the pillars, at the level of their feet.

**[`Footprint`](Content-elements.md#footprint) sets your own box.** You give it two corners,
[`Min`](Content-elements.md#min) and [`Max`](Content-elements.md#max). They are measured from the middle of the bottom
of the box around all blocks. The pivot is then the middle of the bottom of your new box.

Use it for a grid with a long overhang. For example, a tower crane is easier to place with a box around its tower only.
Other grids may then stand below its arm. Say the box of a crane is 40 m long, from `x="-20"` to `x="20"`, and its tower
is in the 5 m at the left end:

```xml
<Structure Prefab="My Crane">
  <Footprint><Min x="-20" y="0" z="-2.5" /><Max x="-15" y="40" z="2.5" /></Footprint>
</Structure>
```

There are two ways to find the numbers:

- Count blocks from the middle of the whole box. A block of a large grid is 2.5 m, a block of a small grid is 0.5 m.
- Put a small dynamic grid at the foot of the tower. Measure it with the [SY Authoring
  Tool](Measure-a-build.md#use-the-sy-authoring-tool), with the crane as the parent. The `x` and `z` of its `Offset` are
  the middle of the tower.

**[`Pivot`](Content-elements.md#pivot) moves the pivot.** `<Pivot x="0" y="0" z="-1.25" />` moves it 1.25 m further to
the front.

`/sy measure parent` shows the pivot and the box of a build in the world.

## How high it stands

**A static grid** stands upright. It always sinks at least 0.5 m below the lowest ground under its box, so that no edge
hangs in the air. An admin can change the 0.5 m for the whole world (`Spawn.StaticBurial`).

- **`GroundOffset`** can sink it deeper. It is measured from the highest ground under the box. With `-1.5`, the bottom
  is 1.5 m below that. You can't lift a static grid.
- **A small `GroundOffset` may change nothing,** because the grid always sinks as deep as described above. Values from
  `0` to `-0.5` never change anything. On uneven ground, you need more.
- **On uneven ground, the high side is deeper in the ground,** by as much as the height of the ground differs.
  `MaxHeightVariation` limits this.
- **So build a foundation:** solid blocks below the floor. The floor stays clear of the ground if the foundation is as
  high as `MaxHeightVariation` plus 0.5 m, or as high as your `GroundOffset` is deep if that is more. If the floor of a
  building is its lowest layer, the floor is in the ground.
- **Whole blocks are used for the bottom.** If the lowest blocks are slopes or half blocks, there can be a gap of up to
  one block below the grid. For a building, use a deeper `GroundOffset`. For a dynamic grid, put full blocks at the
  lowest points, or accept the gap.
- **If the bottom is uneven, the lowest point counts.** For example, a bridge has one pillar that is longer than the
  others. The shorter pillars can then end in the air. Build all of them down to the same level, or sink the grid with a
  `GroundOffset`.

Here is an example of a `GroundOffset` that does nothing. A building stands on an even slope that falls by 2 m over its
20 m. Its high side is then at least 2.5 m deep. A higher offset doesn't lift it. If you don't want it so deep, set a
lower `MaxHeightVariation` or `MaxSlope`. The building then only stands on flatter ground.

**A dynamic grid** lies on the slope, with its bottom on the highest ground below it. A positive `GroundOffset` lifts
it. You can't sink it.

## How even the ground must be

- **`MaxSlope`** is the steepest ground the grid may stand on, in degrees. The default is 25. With `90`, the slope isn't
  checked.
- **`MaxHeightVariation`** is the largest difference in height of the ground below the box, in metres. The default is 3.
  For a dynamic grid, the slope itself doesn't count, only the bumps on it.

For a building, set `MaxHeightVariation`, because on a slope the height of the ground under it soon differs too much.
For a vehicle, set `MaxSlope`. The limits of the anchor matter most. They decide how often Scrapyard finds a place for
your theme.

- **The wider a building is, the fewer places fit.** `/sy diagnostics` shows [how often Scrapyard found one for your
  theme](Try-your-content.md#see-it-spawn-by-itself).
- **Raise `MaxHeightVariation` only as far as the building allows.** This is the height of its floor above its bottom,
  minus 0.5 m. For example, a floor 2.5 m above the bottom allows 2 m. With more, the ground can come up through the
  floor.
- **If a building is too rare,** give its theme more `Weight`. Or give the prefab a deeper foundation, and then raise
  the limit.
- **Keep `MaxSlope` below 30°.** On steeper ground, most planets add rocks and bumps that Scrapyard can't see. A grid
  can then be a few decimetres in the ground or above it. On the Moon and Triton, this can also happen on moderate
  slopes. If that is a problem for your grid, write `MaxSlope="10"`, or [keep it off these
  planets](Themes.md#where-a-theme-may-appear).
- A slope alone is no problem for a dynamic grid. A truck stands safely on 15°.

## Static and dynamic grids

A static grid is a station. All other grids, such as vehicles, are dynamic grids.

**The prefab decides which grid is static.** The base of a building is a station. Everything that is joined to it by
rotors, hinges, pistons or wheels stays dynamic. A vehicle has no static grid.

- **`ForceStatic="true"`** makes the base static if you saved the prefab without a static grid. The base is the grid
  that all others hang on by rotors, hinges, pistons or wheels.
- A small grid can't be static.
- **Dynamic parts of a building must be above the ground.** Otherwise the game pushes them out of the ground, and they
  can break. A building sinks by at least 0.5 m. So a small grid of the building must start 0.5 m or more above the
  bottom of the building. If uneven ground would touch the small grid, the building isn't placed there.

`/sy errors` can list this:

| Error or warning | What it means and what to do |
| --- | --- |
| **Error:** `ForceStatic: the prefab has … grids that no other grid holds` | Scrapyard can't tell which grid is the base. A grid that stands on locked landing gear, or hangs on a connector or merge block, counts as a separate grid. An example is a train car parked on a bridge. A processing rule that removes a rotor or hinge can also cause this. Make the base a station in the prefab itself, and leave out `ForceStatic` |
| **Warning:** `a small grid of this static structure reaches … m below the ground on flat terrain` | Raise this part in the prefab. If a `GroundOffset` below `-0.5` sinks the structure, you can also make it less deep. A small grid is checked again at every place |
| **Warning:** `a large dynamic grid of this static structure reaches … m below the ground on flat terrain` | The same, but a large grid isn't checked again at every place. So put it higher. At 0.5 m plus `MaxHeightVariation` above the bottom, it is never in the ground |

## Let a grid lie in several ways

A wrecked car can stand on its wheels one time, and lie on its side another time. To do this, write several
[`Pose`](Content-elements.md#pose) elements. One of them is picked at random each time. You can write them in a
`Structure`, in an `Entry` with a `Prefab`, or in a `StructureProfile`. With a profile, a whole pool can use them.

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

**The angles** are in degrees. They start from how the grid stands without a pose, including the `Yaw`, or the `Up` and
`Forward`, of the structure.

- `Roll="90"` lays it on its right side, `Roll="180"` on its roof.
- `Pitch="90"` stands it on its tail, with its nose up.
- `Yaw="90"` turns it a quarter to the right, seen from above.
- They are applied in this order, so `Yaw` always turns the grid on the map.

**The `Yaw` of a pose works the other way round than the `Yaw` of a structure.** A pose turns the grid. The `Yaw` of a
structure says where the front of the grid is, and the grid is then turned until this front looks ahead. So `Yaw="90"`
on a pose has the same effect as `Yaw="-90"` on the structure.

More about poses:

- `Weight` is how often a pose is picked, compared with the other poses. It doesn't change how often the grid itself
  spawns. A pose with a `Weight` of 0 isn't used, and you get a warning.
- If a structure has poses of its own, the poses of its profile aren't used for it. A single `<Pose />` means that the
  grid stands as built.
- `/sy structure` tells you which pose has spawned, such as `Truck, pose 2`. The poses are counted in the order you
  wrote them.
- Scrapyard measures each pose separately when the world loads. So a tipped car lies on its side on the ground, not half
  in the ground.
- **Some things don't work with poses that turn the grid:** a `Footprint`, a `Pivot`, a pinned slot, or a `Line` with an
  `Offset` on the same structure. Each of these names a point on the grid, and this point only fits one pose. The
  structure isn't used then. Scattered slots and a `Line` with a `Distance` are fine.

**To turn poses off for a slot,** write `Poses="false"` on the `Slot`, `SlotProfile` or `Anchor`. Its grids then always
stand as built. Use this where a tipped grid has no room, such as in a tight garage. Slots that these grids have
themselves aren't affected.

**A theme can have a pinned slot even if its anchor has poses.** The pin then stays at the same point, no matter how the
anchor lies. For example, a lamp is pinned to the roof of a bus. When the bus lies on its side, the lamp hangs in the
air. If the pin only works with the anchor as built, write `Poses="false"` on the `Anchor`.

## What happens when a grid appears

**Trees** up to 2.5 m beside a grid are removed.

- Under a building, this only happens where the server has loaded the ground. A dynamic grid in the cluster usually
  makes it load. Without one near it, a building can keep a tree inside. To avoid this, scatter a small dynamic grid,
  such as a barrel, close to it.
- Bushes, wild crops and boulders stay.
- An admin can turn this off (`Spawn.ClearTrees`).
- On a planet from a mod, trees are only removed if their type is `Tree`. If the planet uses another name, you can only
  [keep your theme off it](Themes.md#where-a-theme-may-appear).

**A dynamic grid moves a little** after it spawns:

- A plain container moves by a few centimetres.
- A grid on legs, such as a wheelbarrow, tips onto them.
- A vehicle on wheels sinks into its suspension and can lean a little. A very large one can sink by more than a metre.
  So leave room beside it, and don't build anything close below it.
- A grid that is pinned above a floor drops onto it. Pin it as low as it fits.
- A small grid that is pinned on a dynamic one can fall over or fall off, such as a wheelbarrow on the roof of a truck.
  You can't prevent this, so pin it where it can't roll.
