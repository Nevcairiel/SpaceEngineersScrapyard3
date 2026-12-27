# Pools and slots

## Pools

A [pool](Content-elements.md#pool) is a list. One of its entries is picked at random:

```xml
<Pool Id="Yard clutter" Profile="Loose" NothingWeight="2">  <!-- 2 parts nothing -->
  <Entry Prefab="Barrel" Weight="3" />                      <!-- 3 parts barrel -->
  <Entry Prefab="Dumpster" />                               <!-- 1 part dumpster -->
  <Entry Ref="My Truck"><Conditions><Planets Blocked="Pertam" /></Conditions></Entry>
</Pool>
```

`Entry Prefab` defines a new structure, with all the settings of a `Structure`. `Profile` on the pool is used for these
entries. `Entry Ref` uses a structure or pool that you have defined somewhere else.

Use `Entry Prefab` only once for each prefab. In other pools, use `Ref`:

```xml
<Pool Id="Vehicles">
  <Entry Prefab="Bus" />
  <Entry Prefab="Van" />
</Pool>
<Pool Id="Parking">
  <Entry Ref="Vehicles" />      <!-- 2 parts: as much as all its entries together -->
  <Entry Ref="Van" />           <!-- 1 part -->
  <Entry Prefab="Dumpster" />   <!-- 1 part -->
</Pool>
```

A pool in a pool weighs as much as all its entries and its `NothingWeight` together. Give it a `Weight` if you want
something else.

If you need the same prefab with other settings, define it again [with an `Id` of its
own](Start-a-content-mod.md#ids-and-other-mods).

## Slots

A [slot](Content-elements.md#slot) in a theme places something around the anchor:

```xml
<Slot Ref="Cars" Count="1-2" Chance="0.7" Spacing="4" Required="true">
  <Scatter Distance="5-10" />
</Slot>
```

- `Count` is how many, and `Chance` is whether the slot is used at all.
- `Spacing` is how far they stay away from other grids, in metres.
- `Required` means that the anchor can't stand here without at least one of them. Scrapyard then tries the next place.
  If the `Chance` says no, the pool gives nothing or the `Conditions` don't fit, nothing is missing.

A slot can also be in a structure. Wherever this hangar spawns, a car stands in it seven times out of ten:

```xml
<Structure Prefab="My Hangar">
  <Slot Ref="Cars" Chance="0.7">
    <Pinned><Offset x="0" y="2.5" z="5" /></Pinned>  <!-- its floor is 2.5 m above its bottom -->
  </Slot>
</Structure>
```

The grid that has the slot is the parent, here the hangar. In a theme, it is the anchor.

Slots are placed in the order you write them. Write required ones first, because others can take their room. Don't put a
required slot into a structure that is in a required slot itself, and so on. Each level multiplies the tries, and the
search can take seconds.

Instead of a `Ref`, a slot can have its own entries, like a pool. Where its grids stand is one of `Scatter`, `Pinned` or
`Line`.

### Scatter: somewhere around

```xml
<Slot Ref="Cars"><Scatter Distance="5-10" /></Slot>                      <!-- faces a random direction -->

<Slot Ref="Cars"><Scatter Distance="5-10" Yaw="90" /></Slot>             <!-- a quarter turn to the right of the way its parent faces -->

<Slot Ref="Cars"><Scatter Distance="5-10" FaceParent="true" /></Slot>    <!-- front to its parent -->
```

The distance is the free ground between the boxes of the two grids. Each grid has 8 tries to find a spot. If none fits,
it isn't placed.

### Pinned: at a fixed spot

For things inside or on top of the parent, such as a car in a garage. The [authoring
tool](Measure-a-build.md#use-the-sy-authoring-tool) measures the numbers for you:

```xml
<Pinned Yaw="90"><Offset x="0" y="3" z="5" /></Pinned>
```

- `Offset` goes from the [pivot](Structures.md#the-pivot-and-the-box) of the parent to that of the grid. `x` is to the
  right, `y` is up and `-z` is forward.
- The grid moves and tilts with the parent when it is placed. For a tilt of its own, use `Forward` and `Up` instead of
  `Yaw`.
- It can overlap its parent, but no other grid. If the parent is pinned too, the grid can also overlap what the parent
  stands in, such as a crate on a truck in a garage.
- Only dynamic grids can be pinned like this, and only one for each slot.

| Warning | What it means and what to do |
| --- | --- |
| `its Offset puts the grid far outside …` | Mostly this is a wrong sign, or two axes are mixed up. If it is right, you can ignore it |

### Pinned to the ground: beside its parent

For a fixed spot on the ground, such as a car in front of a garage. This is 22 m to the left and 3 m ahead:

```xml
<Pinned OnGround="true" Yaw="90">
  <Offset x="-22" z="-3" />
</Pinned>
```

The ground sets the height, so you don't need `y`. Use this for everything that stands beside a building. A plain pin
would leave it in the air or in the ground on a slope.

There is only one try. Scrapyard doesn't check whether a wall or a low roof of the parent is in the way.

### Line: a row of grids

For a fence, a road or a train. Each grid follows the one before it, in the `Direction` of the line:

```xml
<Slot Ref="Fences" Count="4-6">                             <!-- somewhere around, facing the parent -->
  <Line Distance="25-60" Direction="90" FaceParent="true" />
</Slot>

<Slot Ref="Fences" Count="3-4">                             <!-- starts at a fixed spot -->
  <Line Yaw="90" Direction="90"><Offset x="24" z="-12" /></Line>
</Slot>

<Slot Ref="Pylons" Count="3"><Line Distance="20-40" Gap="30-40" /></Slot>
```

- `Direction` is where the line goes, seen from the front of the first grid: 0 is ahead, 90 to its right, 270 to its
  left. Without it, the line goes ahead. A fence whose panels are wide from left to right needs 90.
- `Gap` is the space between two grids. Without it, they touch.
- All grids face the same way as the first one. Without `Yaw` or `FaceParent`, this is a random direction.

Each further grid has only one try. If it doesn't fit, the line has a hole there and goes on after it. If this happens
often, use shorter grids or raise their `MaxHeightVariation`. A `NothingWeight` in the pool leaves holes on purpose.

To copy a fence that you have built, measure its first panel with the [authoring
tool](Measure-a-build.md#measure-an-original-build) and the placement Ground. This gives you `Offset` and `Yaw`.

### Keep grids apart

The boxes of two grids never overlap, except that of a pinned grid with its parent, and with what a pinned parent stands
in. With `Spacing` they keep more distance. Between two grids, the larger value of the two is used.

- **If `Spacing` is larger than the largest `Distance`, the grid never finds room.** `/sy errors` doesn't warn you. This
  also counts for the `Spacing` of the parent and in `Defaults`.
- Pinned grids ignore `Spacing`, but later grids keep their distance to them. If these may stand close, write
  `Spacing="0"` on the pinned slot.
- The grids of a line ignore it among each other.
- A scattered slot on a grid that is inside a building finds no room. Pin it, or write the slot on the building.

### Let a slot face one of several ways

`Yaw` can have several numbers on a `Scatter` or a `Pinned`. One is picked at random, so this car stands in the hangar
with its nose in or out:

```xml
<Slot Ref="Cars">
  <Pinned Yaw="0 180">
    <Offset x="0" y="2.5" z="5" />
  </Pinned>
</Slot>
```

You can write a number twice to make it more likely, such as `Yaw="0 0 180"`. If a grid should lie another way instead,
use [poses](Structures.md#let-a-grid-lie-in-several-ways).
