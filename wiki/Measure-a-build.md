# Measure a build

## Measure an original build

Build a scene by hand, such as a car in a garage. The SY Authoring Tool then copies where one grid stands beside
another, as a `Pinned` element. You don't need prefabs for it yet.

The parent is the grid that has the slot. To pin a crate on a truck, the truck is the parent.

### Use the SY Authoring Tool

1. Get the tool with `/sy tool`, and equip it from **G → Character Tools**. You must be an admin.
2. Press the key for Reload until the title is **Measure**. The other two tools are
   [Loot](Loot-and-datapads.md#check-loot-rules) and [Ground](#preview-a-groundoffset).
3. Left-click the parent, then the other grid, the child.
4. Paste the `<Pinned>` XML into your slot.

The parent stays selected, so you can click more children. Right-click to choose another parent.

Shift + right-click changes the placement:

- **Auto** decides by what the child stands on.
- **Fixed** gives a [plain pin](Pools-and-slots.md#pinned-at-a-fixed-spot), for a dynamic grid in or on its parent.
- **Ground** gives a [pin to the ground](Pools-and-slots.md#pinned-to-the-ground-beside-its-parent), for a grid beside
  its parent. Static grids always need it.

If Auto shows **Support unclear**, choose one of the others yourself. This happens for example when a build touches both
a grid and the ground.

You can do all of this in chat too: `/sy measure parent`, then `/sy measure`, `/sy measure fixed` or
`/sy measure ground`.

### What one click takes

A click takes the grid with all its subgrids. Something on a connector or landing gear counts as a separate grid.

| Message | What it means and what to do |
| --- | --- |
| **SY error · See chat**, **SY warning · See chat** | The chat has the reason and what to do |
| **Pick a child outside the parent's group** | The two are joined by a rotor, piston, hinge or wheel. Make one prefab of both, or separate them |
| **Two surfaces meet under the crosshair** | Aim further away from the edge |
| **Measurement busy** | Wait a moment and click again |
| **No parent** | The parent is gone or has changed. Select it again |

If the tool doesn't react after a copy or paste in the game that didn't work, press Esc.

### Use the values of a definition

A structure can have another pivot, front or box than the build in front of you. The pin is only right if the tool knows
this.

- For a grid that Scrapyard has placed, it knows by itself. The tool calls such a grid *tracked*.
- For another build, it looks for a structure whose `Id` or prefab has the name of the grid. If the values differ, it
  offers this with **[Shift + LMB] Use** and the name. Shift + left-click the build to accept. This measures again and
  copies the corrected pin. The pin that was copied before is without these values.
- In chat you can name the structure: `/sy measure parent as "MyMod/My Hangar"`.

| Message | What it means and what to do |
| --- | --- |
| **[RMB] Correct the parent** | The offer is about the parent. Right-click, then Shift + left-click the parent. Measure its children again |
| **Different grid** | You aimed at another build. Let go of Shift to measure that one |
| **Static grids require ground placement** | The structure is static, though your copy is a ship. Use the placement Ground |
| **Check a tracked copy** | Processing changes this build. Place it with `/sy structure` and measure that copy |

### Read the outline

The outline is the box of the grid when you clicked. Measure again after you move a rotor or a piston.

| Message | What it means |
| --- | --- |
| **Moving snapshot** | The grid was moving when you clicked. Measure it again when it stands still |
| **Outline hidden · out of range or gone** | You are too far away |
| **Outline unavailable** | The outline can't be shown, but the copied pin is right |

### When there is no ground pin

A ground pin needs one planet under both grids. In space, where the gravity of two planets overlaps, or for a grid that
points straight up or down, use Fixed. You can't measure a static child in space.

### A vehicle inside a building's prefab

If a prefab has both a building and parked vehicles, you can measure the building. For its vehicles you only see
**Measure only**, because they already spawn with the building.

If you want them in slots, make a prefab of each. Place both and measure again, because the pivot of the building may
have changed.

### Builds the tool refuses

| Message | What to do |
| --- | --- |
| **Build too large** | The limit is 64 grids and 8,192 blocks, and a box of about 100 × 100 × 100 blocks. Count the offset by hand from the [pivot](Structures.md#the-pivot-and-the-box), 2.5 m for each large block |
| **Partly tracked build** | A part of a spawned grid is missing, or something was added. Spawn it again |
| **Detached grid** | Aim at the original part, not at one that came off |
| **Restore the base to a station first** | The static grid was converted to a ship. Convert it back |
| **Can't measure this grid** | Type the command that the tool names. The chat then has the reason |

### Measure a grid that can lie in several poses

**Several poses. Use one as built.** warns you that the grid may be tipped. Only measure one that stands as you built
it. Its pin is then right for all [poses](Structures.md#let-a-grid-lie-in-several-ways). If there is no room for the
others, write `Poses="false"` on the slot.

### A Yaw or both axes

A grid that stands level gets a pin with a `Yaw`:

```xml
<Pinned Yaw="270">
  <Offset x="-1.692" y="2.5" z="9.201" />
</Pinned>
```

A tilt of up to 1° is left out, because hardly any vehicle stands quite level. With more tilt you get both axes:

```xml
<Pinned>
  <Offset x="0.015" y="2.386" z="4.991" />
  <Forward x="1" y="0" z="0.0061" />
  <Up x="0.0011" y="0.9823" z="-0.1872" />
</Pinned>
```

Paste the numbers with all their digits. If you want to keep a smaller tilt, `/sy measure fixed` shows the axes in chat.

A pin is right as long as the prefabs match what you measured. If you change the front, the box or the pivot later,
measure again.

## Measure a wheeled vehicle

Wait until its suspension has settled. Then [export its prefab](Start-a-content-mod.md#from-a-build-to-a-prefab) and
measure the vehicle, without moving it in between.

Leave room above it, because it can bounce when it spawns, with large wheels by up to half a metre. A positive `y` in
the `Min` of its `Footprint` puts its wheels into the ground.

## Preview a GroundOffset

The Ground tool shows how a grid would stand with another [`GroundOffset`](Structures.md#how-high-it-stands). Nothing in
the world changes.

1. Press the key for Reload until the title is **Ground**, and left-click the grid.
2. Turn the mouse wheel to change the offset, with Shift in small steps.
3. Left-click again to check and copy it. A right-click ends the preview.

In chat, use `/sy ground -1.75` and `/sy ground copy`.

The amber rectangle shows where the bottom would be. For a building it may not move at first, because it always sinks a
little. **Gap at probes** is how far the wheels of a vehicle are above the ground. Lower the offset if it is more than a
few centimetres.

A pasted build uses the built-in limits for the ground. To check with those of your structure, place it with
`/sy structure` and select that copy.

| Message | What it means and what to do |
| --- | --- |
| **Other groups respawn** | The prefab has more grids, such as parked vehicles. The offset is used for all of them |
| **Moved or stale** | The build moved. Let it settle and left-click again. If a rover never stands still, type the value yourself |
| **Out of range** | Go closer and left-click |
| **Support survey unavailable** | Left-click again |
| **Wheel limited to eight steps**, **Wheel reset. Retry or Shift-click.** | Turn the mouse wheel more slowly |
