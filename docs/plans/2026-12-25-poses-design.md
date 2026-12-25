# Poses and slots with several yaws: Design

**25 December 2026 · Direction chosen by Hendrik, for part 3 of the
[conversion](https://github.com/Nevcairiel/SpaceEngineersScrapyard3Conversion/blob/master/docs/2026-12-23-conversion-design.md).
Nothing of it is built.** Its implementation plan is written when part 3
starts, and gets the reviews and the approval of any plan.

## Why

Hendrik wants a wrecked car to come up upright at one time and on its side
at another, and a vehicle in a hangar to face either end. Today an author
has to write the prefab once for each way, each with an `Id` of its own and
all its settings again, or ship rotated copies of the prefab. Both also
spoil the odds: a prefab written twice comes twice as often, unless every
weight is worked out again.

**It has succeeded if** both cases take one or two lines of XML, and
neither the odds of a pool nor the settings of a piece have to be touched.

**It would have failed if** a tipped piece starts in the ground or in a
wall, or if content without the new settings comes out differently.

## What an author writes

### Poses: how a piece can lie, wherever it is used

```xml
<StructureProfile Id="MayTip" MaxSlope="12">
  <Pose Weight="3" />    <!-- as built -->
  <Pose Roll="90" />     <!-- on its right side -->
  <Pose Roll="-90" />    <!-- on its left side -->
</StructureProfile>

<Pool Id="Flatliners" Profile="MayTip">
  <Entry Prefab="(NPC-SY) Flatliner #01" />
</Pool>
```

- **Where:** in a `Structure`, an `Entry` with a `Prefab`, or a
  `StructureProfile`. Poses of a structure's own replace those of its
  profile, all of them. A single `<Pose />` is the piece as built.
- **`Roll`, `Pitch`, `Yaw`:** degrees, 0 when left out, counted from the way
  the piece stands without a pose. That includes the structure's own `Yaw`,
  or its `Up` and `Forward`.
  - `Roll` 90 lays it on its right side, 180 on its roof.
  - `Pitch` 90 stands it on its tail, nose up.
  - `Yaw` turns it clockwise seen from above, as everywhere else.
  - Together they are applied in this order, each about the level axes of
    the piece's frame. So `Yaw` always turns it on the map.
- **`Weight`:** how likely the pose is among the poses, 1 when left out. It
  changes nothing about how often the piece itself comes.
- **One piece stays one piece.** Id, loot, processing, `GroundOffset` and
  limits hold for all its poses.
- **The frame stays level.** The blocks turn in it. So distances,
  `FaceParent` and the headings of slots mean what they did.

**Not together with** a `Footprint`, a `Pivot` or a pinned slot on the same
structure. These name points on the piece that only fit one pose, so it is an
error. Scattered slots and lines around a posed piece are fine.

### Several yaws: which way things face at one spot

```xml
<Slot Ref="ParkedVehicles">
  <Pinned Yaw="0 180"><Offset x="-1.25" y="2.5" z="1.25" /></Pinned>
</Slot>
```

- `Yaw` of `Pinned` and `Scatter` takes one or more numbers with spaces
  between them. Each piece draws one, all as likely. A number written twice
  counts twice.
- One number means what it does today.
- Not on `Line`: there it sets the direction of the whole line. Not on a
  structure: that is what poses are for.

### Keeping tipped pieces out of a slot

`Poses="false"` on a slot or a `SlotProfile` takes every piece as built. A
garage would have it, as a car on its side is higher and wider than the room
that was measured for it. The default is `true`. It holds for the pieces of
the slot, not for slots these pieces have themselves.

**The two work together.** The pose is drawn first, then the yaw turns the
finished piece on its spot.

## How it works inside

- **Every pose is measured when the content loads,** in the same way as the
  piece is today. Box, pivot, wheels and height then fit the pose, so a
  tipped car stands on its side and not half in the ground. The prefab is
  still read once.
- **Draws.** A piece with more than one pose draws one number straight after
  the pool has given it, before its own slots. A slot with more than one yaw
  draws one for each piece, after the pose. With one or none nothing is
  drawn, so every seed of today keeps its result. The yaw is part of the
  roll, so all tries to place a piece use the same one.
- **A structure asked for by itself,** as `/sy` does, draws its pose too.
  `/sy repeat` gives the same pose again, as it repeats the seed.
- **Saves** keep the id of a piece, which stays the same for all poses. So
  they need no change, and neither do mods. `SchemaVersion` stays 1.
- **A pose that can't be measured** is an error and takes the structure
  out, as today for a wrong `Up` and `Forward`.

**What it touches:** the XML types, `Fields` and the generated schema,
profile inheritance, `PieceMeasurer`, `ClusterRoll`, the planner's use of a
slot's yaw, the reports on a structure, and the content check.

- **The content check** tries and spawns each pose, and names it in its
  lines, such as `Flatliner #01, pose 2`. An accepted finding can then be
  for one pose.
- **The Python tools of SY-Content** read poses and lists of yaws too.

## Approaches

Hendrik chose the first of each on 25 December 2026.

**For how a piece lies**

| | For | Against |
|---|---|---|
| **`Pose` elements** | Weights, all three angles, one definition for a whole pool through its profile | A new element |
| A list on the entry, `Roll="0 90 -90"` | Shortest | No weights, and unclear with two angles |
| A free random tilt when it spawns | Nothing to list | The size isn't known beforehand: needs room for any angle, or starts in the ground |

**For how things face at a spot**

| | For | Against |
|---|---|---|
| **A list in the slot's `Yaw`** | One setting that is already there, nothing to measure | No weights but by repeating a number |
| `Pose` in the slot | One idea for both | A tipped piece has another size, which a slot that takes a whole pool can't know |

## For the converted mod

Hendrik decides about the rest of these when it is built.

- **Flatliners.** A profile as above. #02 lies on its side as built, so a
  `Roll` counts from there. It keeps its author's look with a single
  `<Pose />` of its own.
- **Hangars, highways and service stations.** `Yaw="0 180"` on their pinned
  vehicles, which Hendrik wants. `Poses="false"` in the hangars and service
  stations.

## Not in it

- Random angles within a range, such as `Roll="80-100"`.
- Poses that depend on conditions or on the theme.
- Several yaws for a line.

## Left to the plan

- **How a pose is carried from the roll to the plan.** The planner and the
  spawner take the measured shape from the structure in some 24 places. Either
  each pose is a structure definition of its own with the same id, which
  leaves those places alone but breaks tests that compare definitions, or
  the piece carries its pose.
- **The authoring tool.** It reads a spawned piece in the frame of its
  definition, as built. What it says about a tipped piece has to be right or
  be refused with a reason.
- Names in messages and reports, and the limits of the angles.
