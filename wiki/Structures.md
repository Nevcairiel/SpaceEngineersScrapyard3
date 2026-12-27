# Structures

A [structure](Content-elements.md#structure) is a prefab with rules for how it stands on the ground:

```xml
<Structure Prefab="My Hangar" MaxSlope="8" MaxHeightVariation="2" GroundOffset="-1.5" />
```

## Which way it faces

Scrapyard takes the front of a prefab from the first of these blocks that it finds:

1. a cockpit that can control a ship,
2. a Remote Control,
3. a seat or a bed,
4. an AI flight block.

It looks at the largest static grid first, or at the largest grid if none is static. The main cockpit or main Remote
Control is used before others. If there is no such block, it uses the grid's own front.

If the front is wrong, say with `Yaw` where the right one is, in degrees and clockwise from the front that Scrapyard has
found:

```xml
<Structure Prefab="Old Truck" Yaw="180" />    <!-- its cockpit faces backwards -->
<Structure Prefab="My House" Yaw="90" />      <!-- its door is on the right side: this is the front now -->
<Structure Prefab="My Kiosk" Yaw="270" />     <!-- the same with the left side -->
```

To see where the front is, place the structure with `/sy structure` and
[measure](Measure-a-build.md#use-the-sy-authoring-tool) a small grid beside it. If the `z` of its `Offset` is negative,
the small grid is in front. If the `x` is positive, it is on the right.

If the prefab lies on its side, set the top and the front yourself with `Up` and `Forward`. Look at a block that should
stand upright and face forward, and read its `<BlockOrientation>` in the prefab file. If it has none, this means
`Forward="Forward" Up="Up"`. Write the two words as numbers:

| In `<BlockOrientation>` | x | y | z |
| --- | --- | --- | --- |
| `Right`, `Left` | `1`, `-1` | `0` | `0` |
| `Up`, `Down` | `0` | `1`, `-1` | `0` |
| `Backward`, `Forward` | `0` | `0` | `1`, `-1` |

In this example, the tower lies on its back and the block has `Forward="Up" Up="Backward"`:

```xml
<Structure Prefab="My Tower">
  <Up x="0" y="0" z="1" />
  <Forward x="0" y="1" z="0" />
</Structure>
```

| Warning | What to do |
| --- | --- |
| `the prefab has several blocks that are equally good to take its orientation from, and they face different ways` | Scrapyard uses the first one. Make the right one the main cockpit or main Remote Control, or write `Up` and `Forward` |

## The pivot and the box

The box goes around all blocks of the prefab. The pivot is the middle of its bottom, and the grid is placed by this
point. In all offsets, `x` is to the right, `y` is up and `-z` is forward.

A long overhang makes the box too large. Set your own box with `Footprint`, measured from the middle of the bottom of
the whole box. This crane is 40 m long and 40 m high, but only the 5 m of its tower on the left count:

```xml
<Structure Prefab="My Crane">
  <Footprint><Min x="-20" y="0" z="-2.5" /><Max x="-15" y="40" z="2.5" /></Footprint>
</Structure>
```

Other grids can then stand below its arm. To find the numbers, count blocks, 2.5 m for each large one.

The pivot moves with the box, here to the bottom of the tower. So write the `Footprint` first and measure the slots
after it.

`Pivot` moves the pivot. It is measured from the middle of the bottom of the box, here 1.25 m further to the front:

```xml
<Structure Prefab="My Silo"><Pivot x="0" y="0" z="-1.25" /></Structure>
```

## How high it stands

A static grid stands upright and always sinks at least 0.5 m below the lowest ground under its box. An admin can raise
this value. `GroundOffset` sinks it deeper, measured from the highest ground:

```xml
<Structure Prefab="My Hangar" GroundOffset="-1.5" />
```

- Build a foundation below the floor. It should be as high as `MaxHeightVariation` plus 0.5 m, or as your `GroundOffset`
  if that is deeper. Otherwise the ground comes up through the floor.
- On uneven ground, a small `GroundOffset` can change nothing, because the 0.5 m below the lowest ground already sink
  the grid deeper.
- Put full blocks at the lowest points. Below slopes and half blocks, there can be a gap.

A dynamic grid lies on the slope. A positive `GroundOffset` lifts it, but you can't sink it.

The [Ground tool](Measure-a-build.md#preview-a-groundoffset) shows the effect of an offset in the game.

## How even the ground must be

```xml
<Structure Prefab="My Shed" MaxHeightVariation="2" />   <!-- at most 2 m between low and high ground -->
<Structure Prefab="My Truck" MaxSlope="15" />           <!-- at most 15 degrees -->
```

If you leave them out, the limits are 3 m and 25°. For a dynamic grid, the slope itself doesn't count as height
variation, only the bumps.

- For a building, set `MaxHeightVariation` no higher than its floor is above its bottom, minus 0.5 m. With a floor at
  2.5 m, that is 2 m.
- The limits of the anchor decide how often Scrapyard finds a place for your theme. Wide buildings on tight limits are
  rare. A deeper foundation allows a higher limit.
- Keep `MaxSlope` below 30°. On steeper ground, planets add rocks and bumps that Scrapyard can't see. The Moon and
  Triton have them on less steep ground too.

## Static and dynamic grids

A static grid is a station, all others are dynamic. Scrapyard keeps what you saved in the prefab.

- Buildings, fences and roads should be static. They stand upright and sink into uneven ground.
- Vehicles, wrecks and barrels should be dynamic. They lie on the slope, and only they can be
  [pinned](Pools-and-slots.md#pinned-at-a-fixed-spot) on a floor.
- Small grids can't be static. A prefab with a small station isn't used.

If you saved a building as a ship, make it static:

```xml
<Structure Prefab="My Shed" ForceStatic="true" />
```

This makes the main grid static, not what hangs on it by rotors, hinges, pistons or wheels.

Dynamic parts of a building must be above the ground, or the game pushes them out and they can break. So put them this
high above its bottom:

- Small grids at least 0.5 m. Where the ground is higher than that, Scrapyard looks for another place.
- Large ones at least 0.5 m plus its `MaxHeightVariation`, because Scrapyard doesn't look for another place for them.

If your `GroundOffset` is deeper than that, put them at least that high.

| Error or warning | What it means and what to do |
| --- | --- |
| **Error:** `ForceStatic: the prefab has … grids that no other grid holds` | Something in the prefab is only held by landing gear, a connector or a merge block, such as a parked vehicle. So Scrapyard can't tell which grid is the main one. Make it a station in the prefab and leave out `ForceStatic` |
| **Warning:** `a small grid of this static structure reaches … m below the ground on flat terrain` | Raise this part in the prefab, or use a less deep `GroundOffset` |
| **Warning:** `a large dynamic grid of this static structure reaches … m below the ground on flat terrain` | The same. Raise it to 0.5 m plus `MaxHeightVariation` above the bottom |

## Let a grid lie in several ways

With several [`Pose`](Content-elements.md#pose) elements, a wreck can lie on its wheels one time and on its side another
time. Write them in a profile, a structure or an entry:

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

- `Roll="180"` lays it on its roof, `Pitch="90"` on its tail. `Yaw="90"` turns it to the right.
- Each pose has its own box, so a tipped car lies on the ground, not in it.
- `/sy structure` tells you which pose has spawned, such as `Truck, pose 2`.
- A structure with turned poses can't have a `Footprint`, a `Pivot`, or slots of its own with
  [`Pinned`](Pools-and-slots.md#pinned-at-a-fixed-spot) or a [`Line`](Pools-and-slots.md#line-a-row-of-grids) with an
  `Offset`. But it can stand in such a slot of another structure.
- If an anchor has poses, what the theme pins to it doesn't turn with it. If it only fits the anchor as built, write
  `Poses="false"` on the `Anchor`.

Where a tipped grid has no room, such as in a garage, turn the poses off:

```xml
<Slot Ref="Wrecks" Poses="false">
  <Pinned><Offset x="0" y="2.5" z="5" /></Pinned>
</Slot>
```

## What happens when a grid appears

Dynamic grids settle: vehicles sink into their suspension, and grids that are pinned above a floor drop onto it. Leave
some room around them, and pin them as low as they fit. A small grid on the roof of a truck can roll off.

Trees are removed up to 2.5 m beside a grid, but under a building only if the server has loaded the ground there. A
small dynamic grid close to it, such as a scattered barrel, makes sure of that. On some planets from mods, the trees
can't be removed.
