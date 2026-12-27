# Pools and slots

## Pools

A [pool](Content-elements.md#pool) is a list of [entries](Content-elements.md#entry). One of them is picked at random
each time:

```xml
<Pool Id="Yard clutter" Profile="Loose" NothingWeight="2">
  <Entry Prefab="Barrel" Weight="3" />
  <Entry Prefab="Dumpster" />
  <Entry Ref="Cars" />
  <Entry Ref="My Truck"><Conditions><Planets Blocked="Pertam" /></Conditions></Entry>
</Pool>
```

- **`Weight`** is how often an entry is picked, compared with the others. The default is 1. In this example, the barrel
  spawns three times as often as the dumpster.
- **`NothingWeight`** is how often the pool gives nothing, compared with the entries.
- **`Entry Prefab`** defines a new structure directly in the pool. It can have everything that a `Structure` can have.
  You can use it in other places by its id.
  - **Write each prefab like this only once in your mod.** To use it in a second pool, write `Entry Ref="Barrel"` there.
    If you write `Entry Prefab` twice for the same prefab, neither of them is used.
- **`Entry Ref`** uses a structure or a pool that is defined somewhere else. It can't have settings of a structure. If
  it has one, even `Loot=""`, the entry isn't used.
- **[`Conditions`](Themes.md#where-a-theme-may-appear)** on an entry limit it to some planets. On all other planets, it
  can't be picked.
- **`Profile`** on a pool is used for all entries that you write in it with `Prefab`, unless they name their own.

**A pool in a pool.** You may leave out the `Weight` of an entry that names another pool. Its weight is then the sum of
all weights in that pool, including its `NothingWeight`. (For an anchor, `NothingWeight` isn't counted, because an
anchor must always spawn.) So each thing in the inner pool spawns as often as if you had written it directly in the
outer pool.

For example, a pool has a shed with a weight of 1 and an entry for a pool of three cars. The cars then have a weight of
3 together. If you want sheds and cars equally often, write `Weight="1"` on the entry for the cars.

## Slots

A [slot](Content-elements.md#slot) is a place for something else. You can write it in two places:

- **In a theme,** its place is measured from the anchor.
- **In a structure,** it belongs to the structure and is used wherever the structure is. For example, a hangar has a
  slot with a car. Every theme that uses the hangar then also gets the car.

The grid that has the slot is the parent. For a slot in a theme, the parent is the anchor.

```xml
<Slot Ref="Cars" Count="1-2" Chance="0.7" Spacing="4" Required="true">
  <Scatter Distance="5-10" />
</Slot>
```

- **`Ref`** names a structure or a pool. Instead, you can write `Entry` elements into the slot, as in a pool.
- **`Count`** is how many grids spawn. The default is 1.
- **`Chance`** is how likely it is that the slot is used at all, from 0 to 1.
- **`Spacing`** is how far its grids stay away from the other grids of the cluster, in metres. See
  [below](#keep-grids-apart).
- **`Conditions`** limit the slot to some planets.
- **A placement** says where the grids stand: [`Scatter`](Content-elements.md#scatter),
  [`Pinned`](Content-elements.md#pinned) or [`Line`](Content-elements.md#line). A slot has only one. It can also be
  taken from a `SlotProfile`.

**The order matters.** Slots are placed in the order you write them, each together with everything that belongs to it.
So the first slot has the most free ground to choose from.

**`Required="true"`** means that the parent can't stand without this slot. If the slot finds no room, the parent tries
another place, or isn't placed. For a slot of the theme or of the anchor, Scrapyard gives up the whole place and tries
the next one.

- One grid is enough, even if the `Count` is higher.
- If the `Chance` said no, or the pool gave nothing, that is fine too.
- Write required slots before optional ones. Otherwise the optional ones can take their room.
- **Don't put required slots inside other required slots many times.** Each required `Scatter` has 8 tries, and each
  level multiplies them: two levels already have 64. With three levels, the search can take seconds on rough ground, and
  no other cluster can spawn during that time. If something must be there, pin it, because a pin has only one place.

### Scatter: somewhere around

`<Scatter Distance="5-10" />` puts each grid at a random spot, 5 to 10 m from the parent. It stands on the ground there
and faces a random direction.

- The distance is the free ground between the two boxes, seen from above. So it means the same beside a small silo and
  beside a large hangar.
- Each grid has 8 tries. If none of these spots fits, the grid isn't placed.
- `Yaw="90"` sets the direction it faces: a quarter turn to the right from the direction of the parent. All angles like
  this can be from −360 to 360.
- `FaceParent="true"` turns its front to the parent. A `Yaw` is then added to that, so `Yaw="180"` turns its back to the
  parent.
- A `Distance` above 10,000 m gives a warning, because it is mostly a mistake. The value is still used.

### Pinned: at a fixed spot

`<Pinned><Offset x="0" y="3" z="5" /></Pinned>` puts a grid at a fixed spot in or on its parent. Use it for things that
stand inside or on top of something, such as a car in a garage. The [`Offset`](Content-elements.md#offset) goes from the
pivot of the parent to the pivot of the grid. If the parent is tilted, the grid is tilted with it. [The authoring
tool](Measure-a-build.md#use-the-sy-authoring-tool) measures these numbers for you.

- **To turn it,** use `Yaw`, or `Forward` and `Up` for any direction. Without them, it faces the same way as its parent.
  For example, these two mean the same, a quarter turn to the right:

  ```xml
  <Pinned Yaw="90"><Offset x="0" y="3" z="5" /></Pinned>

  <Pinned>
    <Offset x="0" y="3" z="5" />
    <Forward x="1" y="0" z="0" />
    <Up x="0" y="1" z="0" />
  </Pinned>
  ```
- **You can only pin dynamic grids like this.** A static building wouldn't stay static. Pin it to the ground instead,
  see below.
- It may overlap its parent. If the parent is pinned to something, it may overlap that too. It can't overlap any other
  grid. Two grids that are pinned to the same building can stand on different floors.
- A `Count` above 1 is an error, because all grids would be at the same spot.
- The slope of the ground and the `GroundOffset` don't matter for it.

`/sy errors` can list this:

| Error or warning | What it means and what to do |
| --- | --- |
| **Warning:** `its Offset puts the grid far outside …` | Mostly this is a wrong sign, or two axes are mixed up: `y` is up and `-z` is forward. The slot is still used as you wrote it. If it is right, you can ignore the warning |

### Pinned to the ground: beside its parent

With `OnGround="true"`, the grid stands at a fixed spot beside its parent, on the ground there:

```xml
<Pinned OnGround="true" Yaw="90">
  <Offset x="-22" z="-3" />
</Pinned>
```

This is 22 m to the left and 3 m ahead of the parent. The ground sets the height and the tilt. So you can leave out `y`,
and you can't use `Forward` and `Up`. `Yaw` turns the grid from the direction its parent faces.

- **Use this for every dynamic grid on the ground beside a building.** A plain pin takes its height from the building.
  On uneven ground, the grid would then be in the air or in the ground. It can also fall over, because it spawns before
  the server has loaded the ground under it.
- The ground there must be flat and even enough for the grid. There is only this one spot, and no second try.
- **Keep it away from the blocks of its parent yourself.** Scrapyard also places it inside the box of its parent, and
  doesn't check whether there is a wall or a roof. If a roof is too low, the grid breaks. A building sinks into the
  ground, so there is less room below its roof than in the prefab.

### Line: a row of grids

Use a line for a fence, a road or a train. The first grid starts the line, and each of the others stands behind the one
before it:

```xml
<Slot Ref="FencePanels" Count="4-6"><Line Distance="25-60" Direction="90" FaceParent="true" /></Slot>

<Slot Ref="FencePanels" Count="3-4"><Line Yaw="90" Direction="90"><Offset x="24" z="-12" /></Line></Slot>
```

- **Where it starts:** `Distance` puts the first grid at a random spot around the parent. `Offset` puts it at a fixed
  spot on the ground.
- **`Direction`** is where the line goes, in degrees, clockwise from the front of the first grid. 0 is ahead, 90 is to
  its right.
- **`Gap`** is the free ground between two grids. The default is 0. You can also write a range, such as `2-4`. The gap
  is measured from edge to edge, so grids of different length still join.
- **All grids face the same way as the first one.** `Yaw` and `FaceParent` turn the first one. Without them, it faces a
  random direction, and so the line also goes in a random direction. This is also true with an `Offset`. With `Yaw="0"`,
  it faces the same way as its parent.
- **`NothingWeight`** in the pool leaves holes in the line. Each hole is as wide as the grid before it. The first grid
  is never such a hole.
- The line is straight, and follows the ground up and down. Every grid stands on the ground at its own spot. On uneven
  ground, a dynamic grid can lean into the one before it. It isn't placed then.

**To copy a fence that you have built in the game:**

1. Measure its first panel with the [authoring tool](Measure-a-build.md#measure-an-original-build), with the placement
   Ground. This gives you `Offset` and `Yaw`.
2. Stand at this panel and look the way it faces. If the next panel is on your right, `Direction` is 90. If it is on
   your left, it is 270. If it is ahead of you, it is 0.
3. `Gap` is the free space between the two panels, or 0 if they touch.

**When a line finds no room.** Each grid has only one place and one try. If it doesn't fit there, mostly because the
ground is too uneven, it leaves a hole. The line goes on behind the hole. Scrapyard doesn't move other grids or add new
ones to fill it. If grids are missing often, you can do this:

- raise their `MaxHeightVariation`, as far as the grids allow,
- build them a deeper foundation,
- use shorter grids.

The first grid is special:

- With a `Distance`, it tries 8 spots. If none fits, there is no line, because the places of the others depend on it.
- With an `Offset`, it has only one try, like the others. The line still goes on without it. So a bridge can have a hole
  beside it, and its track starts further away.

With `Required="true"`, one grid of the line is enough. It can be any of them.

### Keep grids apart

Two grids may touch, but never overlap. With **`Spacing`** they keep more distance. The `Spacing` of a slot is used for
all its grids. Between two grids, the larger of their two values is used. This is also true between a grid and its
parent.

- **The `Spacing` can't be larger than the largest `Distance`.** Otherwise the grid never finds room, and you get no
  warning. This is also true for the `Spacing` of the parent, of the `Anchor` and in `Defaults`. Make the distance
  larger then.
- **Pinned grids, and the first grid of a line with an `Offset`,** always stand where you put them. They ignore
  `Spacing`, but they still can't overlap other grids.
- Grids that are placed after a pinned grid keep their distance from it. If they may stand close to it, write
  `Spacing="0"` on the pinned slot. Then only their own `Spacing` is used.
- In a line with an `Offset`, the other grids keep no `Spacing` to the parent. They do keep it to all other grids.
- The grids of one line keep no `Spacing` to each other.
- **A scattered slot on a grid that is pinned inside a building** also finds no room, unless its `Distance` reaches
  outside the building. Pin it instead, or write the slot on the building.

### Let a slot face one of several ways

On a `Scatter` or a `Pinned`, also with `OnGround`, `Yaw` can have several numbers with spaces between them. Each grid
picks one of them at random, all equally often. So a car can stand in a hangar with its nose in or out:

```xml
<Slot Ref="Cars">
  <Pinned Yaw="0 180">
    <Offset x="0" y="1" z="5" />
  </Pinned>
</Slot>
```

- You can write a number twice to make it more likely. With `Yaw="0 0 180"`, about one of three grids is turned round.
- If a grid has slots of its own, everything in them turns with it.
- A `Line` can only have one number, because all its grids face the same way.
- Use a `Yaw` for a grid that stands as built and only faces another way. Use [a
  pose](Structures.md#let-a-grid-lie-in-several-ways) for a grid that lies in another way. You can use both together.
