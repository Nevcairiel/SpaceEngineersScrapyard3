# Measure a build

## Measure an original build

With the SY Authoring Tool, you measure where one build stands beside another. The tool then copies the result as a
`Pinned` element for your XML file. You can build the two by hand or paste them in Creative. You don't need any prefabs
yet.

First choose the **parent**. This is the grid that has the slot. For example, a crate stands on a truck, and the truck
stands in a hangar. You can pin the crate to either of them:

- Select the truck to save the position of the crate on the truck.
- Select the hangar to save its position in the building.

A pin only says where the grid spawns. It doesn't attach the grids to each other.

### Use the SY Authoring Tool

1. **Get the tool.** As an admin, type `/sy tool`. Your character must be alive and have room in the inventory. Then
   open **G → Character Tools**, put **SY Authoring Tool** on the toolbar and equip it. In Creative, you can put it on
   the toolbar without the command. If you have just become an admin and G doesn't show the tool, close G and open it
   again.
2. **Switch to Measure.** Press the key for **Reload** in the game's controls until the title is **Measure**. The key
   changes between the three tools: **Measure → [Loot](Loot-and-datapads.md#check-loot-rules) →
   [Ground](#preview-a-groundoffset) → Measure**.
3. **Select the parent.** When you see **Select Parent Grid**, aim at the parent and left-click. If the line of controls
   at the upper right of the screen says **Measure Child Grid**, right-click first. Then check that the pale blue
   **Parent** label and the **[P] Parent** tag are on the right grid.
4. **Measure the child.** Aim at the other build and left-click. Check the name beside the sand-coloured **Measured**
   label, then the placement and the offsets.
5. **Paste the `<Pinned>` XML into your slot,** and look at it before you measure again. `Sent to clipboard` only means
   that the tool has tried to copy it. When you paste it, you see whether it worked.
6. **Measure more children** with a left-click. The parent stays selected. The sand-coloured line shows how long you can
   still see the result, about 20 seconds.

A right-click changes the parent or cancels a measurement. `/sy measure clear` clears the selection.

If you put the tool away, its controls are hidden. The panel at the upper right stays, with the same names, warnings and
remaining time. You also see it if you only use chat commands.

**The placement.** When a parent is selected, **Shift + right-click** changes the placement. You see it at the right of
the heading: **AUTO**, **FIXED** or **GROUND**. The panel still shows the last result.

| Placement | When to use it |
| --- | --- |
| Auto | Start with this. On the deck of a grid it normally chooses Fixed, on the ground it chooses Ground. If it can't tell what the build stands on, choose a placement yourself and click again |
| Fixed | Saves the full position of a dynamic child. Its tilt is included if it is more than 1° ([more about this](#a-yaw-or-both-axes)). You get a [plain pin](Pools-and-slots.md#pinned-at-a-fixed-spot) |
| Ground | The height and the tilt are set by the ground when the grid spawns. You get a [pin to the ground](Pools-and-slots.md#pinned-to-the-ground-beside-its-parent). A static child always needs this. Check the heading and the horizontal offsets |

When you select a new parent, the placement goes back to Auto. If you see **No parent**, right-click until you see
**Select Parent Grid**, and select one.

**Messages.** After a click, look just below the panel. A red error shows for about five seconds, a green confirmation
for about three. Amber text is a warning. With **SY error · See chat** or **SY warning · See chat**, the chat explains
the reason and what to do.

**While you paste a grid,** all three tools are paused. After you place it or cancel, let go of the controls and wait
until the line of controls is back. A paste can also fail, for example if you aimed at the sky when you pressed Ctrl +
C. The tools then stay paused, because there is nothing to place. Press Esc or choose slot 0 on the toolbar.

### What one click takes

- **The tool takes the first thing in view,** up to 150 m from the camera. It ignores blocks without collision. If
  something is in the way, move or look from another side.
- **Everything that is joined by a rotor, piston, hinge or wheel counts as one grid.** It doesn't matter which part you
  click. A connector or a locked landing gear doesn't join grids, so a ship that is locked to a deck is a separate grid.
- **Pick a child outside the parent's group** means that parent and child are joined by a rotor, piston, hinge or wheel.
  Separate them, or make one prefab of both.
- The tool works on foot, from a cockpit, through a camera block, in third person and as a spectator.

| Message | What to do |
| --- | --- |
| **Two surfaces meet under the crosshair** | Two builds are equally close there. Aim further away from the edge |
| **Measurement busy** | You clicked faster than the server answers. Wait a moment and click again |

### Use the values of a definition

The tool measures a build as it stands in the world. But you may already have defined a structure for it, with another
pivot, facing or box. Processing may also remove some of its blocks. If the tool doesn't know this, the pin puts the
grid beside its place or turns it.

- **For a grid that Scrapyard has placed,** the tool uses its definition by itself. You don't have to do anything. The
  tool calls such a grid *tracked*. This means that Scrapyard still knows which structure it is. It stays tracked until
  a player takes it over or it breaks apart.
- **For another build,** the tool looks at the name of its grid. This is the name that the terminal shows under Info.
  The tool offers you a definition if two things are true: the name is exactly the id of a structure or the name of its
  prefab, and this structure has another pivot or facing. You then see a line that ends with **[Shift + LMB] Use** and a
  name. LMB is the left mouse button, RMB is the right one.
  1. Check that the name is the right one.
  2. Aim at the same build and press **Shift + left-click**. The tool measures it again with the definition and copies
     the corrected pin. The pin from before doesn't use the definition.
- **The definition in use** shows beside **As**. With Shift + left-click you keep using it, for example after you moved
  the child. With a plain left-click, the build is measured as it stands again.
- **[RMB] Correct the parent** (or **the child**) means that the advice is about the other build. Right-click first,
  then use Shift + left-click on that one. Correct the parent before you measure its children. If you have already
  measured some, measure them again.
- **Different grid** means that you aimed at another build. The tool copied and changed nothing. To measure that build
  instead, let go of Shift.
- The advice for a child disappears with its result after about 20 seconds. To see it again, click the child again.
- **In chat,** write `as` and the definition: `/sy measure parent as "MyMod/My Hangar"` or
  `/sy measure ground as "MyMod/My Fence"`. Put a name in double quotes if it has spaces, or if it is a word of the
  command, such as `parent`.
- **If you change a cockpit or Remote Control, save the prefab first.** Then measure with the definition.
- **Static grids require ground placement** means that the definition makes the grid static, though your copy is a ship.
  Use `/sy measure ground as "…"`.

If you copy a grid that Scrapyard has placed, the copy may not have the cockpit or Remote Control that set its facing,
because processing removed it. If you measure this copy with a definition, the tool uses the facing of the saved prefab.
This only works if the grid still matches the prefab.

Processing can also remove a block that holds up the build you measure. If you see **Check a tracked copy**, place the
structure with `/sy structure` and measure that one.

### Read the outline

- **The outline shows the build as it was when you clicked.** It moves with the build, but doesn't show a turned rotor
  or a changed suspension. Measure again after such a change. **Moving snapshot** means that the grid was moving when
  you picked it.
- From far away the outline is hard to see. Go closer to check the box.
- It goes around whole blocks. If the sides of a build are half blocks, there is a small gap.
- **Outline hidden · out of range or gone** shows on a server when you are too far from the grid. The outline is back
  when you return.
- **Outline unavailable** means that the tool can't show an outline for this measurement. Either the grids of the parent
  have changed, or there are too many of them. The values and the copied pin are still right. If you changed the parent,
  select it again.

### When the parent is lost

The parent stays selected until you clear it. It is also lost in these cases, and you have to select it again:

- You left the server, lost your admin rights, or the world was loaded again.
- The parent is gone, was split or was merged.
- Somebody added a rotor, piston or hinge with its other part to the parent, or it lost a part that was joined to it.
- Scrapyard no longer tracks it, for example because a player took it over. **It is then measured as it stands,** so its
  pivot or facing can be different from its definition. Name the definition with `as`, or select a new copy.

If you die, respawn, take a seat or change the camera, the parent stays selected.

### Why Auto can't tell what a build stands on

**Support unclear** isn't an error in your build. Auto only decides if it is sure what holds the build up. Look at the
build yourself. If only a grid holds it up, choose Fixed. If the ground does, choose Ground.

| What can cause it | What to do |
| --- | --- |
| The build touches both a grid and the ground | Move it so that only one of them holds it up |
| The build hangs over the edge of a deck, close to the ground | Choose the placement yourself |
| More than eight wheels, or more than 32 landing gears and connectors together | Choose Fixed on a platform and Ground on the ground |
| A long build on the ground beside another grid. For large grids this can start at a length of about 20 m, measured across the corners of the box | Choose Ground, or measure away from the other grid |
| A long build with wings across a slope | Choose the placement yourself, or measure on level ground |
| A build that lies deep in a steep deck | Choose Fixed |
| A hook over a wall, or another support between two undersides of the build | Choose Fixed |
| Blocks from a mod with an unusual shape, or ground that somebody is digging | Choose the placement yourself |

Auto can miss a very thin support. So check the placement it shows before you use the pin.

### When there is no ground pin

A ground pin needs one planet under both grids. In these cases you get none. Choose Fixed if the child is dynamic:

- You are in space, or only have artificial gravity.
- The gravity of two planets overlaps there.
- The grid faces almost straight up or down, so it has no heading. Here you can also give its structure another facing.

A child with a static grid always needs Ground, even if you click a rotor or a wheel on it. So you can't measure it in
space. Measure it on a planet.

### A vehicle inside a building's prefab

A prefab can have a building together with vehicles that aren't joined to it, such as a bridge with a locomotive and
wagons.

- **You can measure the building,** as the parent or as the child. The tool measures from its static grid, so the pin is
  still right after somebody has driven a vehicle away. The next time it spawns, the vehicles are back at their places
  in the prefab.
- **For a vehicle of such a prefab, you only get values and no pin,** also if you use it as the parent. The tool shows
  **Measure only**. The vehicle already spawns with the building, so a slot would spawn it twice. Another placement or
  `as` doesn't change that.
- To get a pin, make two prefabs, each with its own structure. Load the world again, spawn both and measure again.
  **Don't use the values from before.** The facing of the vehicle can be different when it is alone, and so can the
  pivot of the building without the vehicle.
- If you spawn a vehicle from its own structure and park it in the building, you get a pin.
- Scrapyard can also spawn a prefab that has no static grid and whose grids aren't all joined. You can't measure such a
  prefab after it has spawned. Make one prefab for each joined group.

### Builds the tool refuses

| Message | What to do |
| --- | --- |
| **Build too large** | The limit is 64 grids and 8,192 blocks. The boxes around the grids can also have room for at most one million blocks together, for example 100 × 100 × 100. If the grids are only joined by connectors or landing gear, separate them and pick one. If a single build is too large, you can't measure it. Count its offset by hand from the [pivot](Structures.md#the-pivot-and-the-box), 2.5 m for each large block. Or make several prefabs of it |
| **Partly tracked build** | A part of a spawned grid is missing, or something was added to it. Spawn it again and measure that one |
| **Detached grid** | Aim at the original part, not at a part that came off |
| **Restore the base to a station first** | Somebody converted the static grid of the prefab to a ship. Convert it back, or spawn it again |
| **Can't measure this grid** | Type the command that the tool names. The chat then has the reason |

These are two possible reasons in the chat:

- Grids from two spawns are joined. Separate them.
- The cluster is still spawning. Wait until it is complete.

### Measure a grid that can lie in several poses

Scrapyard doesn't save which [pose](Structures.md#let-a-grid-lie-in-several-ways) a spawned grid has. So Measure and
Ground treat it as if it stood as built. If its structure has a turned pose, they show the warning **Several poses. Use
one as built.** The chat names the structure. They still copy the pin or the offset.

- **Measure a grid that stands as built.** The pin then fits every pose that has room there, because each pose stands on
  the middle of its own bottom. If a slot doesn't have this room, write `Poses="false"` on it.
- Don't measure a tipped grid:
  - A **Fixed** pin of a tipped child has the tilt in it. It is only right for a slot with `Poses="false"`.
  - A **Ground** pin of a tipped child loses the tilt. It is also off to the side, by about half the height of the grid.
  - A tipped parent gives a wrong pin.
  - The **Ground** tool gives a wrong offset for a tipped grid.
- For a pasted build you get no warning, because Scrapyard doesn't know which structure it is.

### A Yaw or both axes

If a grid stands level on its parent, you get a fixed pin with a `Yaw`:

```xml
<Pinned Yaw="270">
  <Offset x="-1.692" y="2.5" z="9.201" />
</Pinned>
```

You also get this if the grid is tilted by up to 1° compared with its parent, because a build on wheels or landing gear
is hardly ever quite level. The pin then ignores the tilt, and the panel tells you: **Levelled. 0.4° of tilt left out.**
The offset stays as measured. So the ends of the grid can be a little higher or lower, by up to 1.7 cm for each metre
from its [pivot](Structures.md#the-pivot-and-the-box).

You can add more headings to a `Yaw` by hand. With `Yaw="0 180"`, the grid can face either way.

If the grid is tilted by more than 1°, you get a pin with both axes instead. The grid keeps its tilt:

```xml
<Pinned>
  <Offset x="0.015" y="2.386" z="4.991" />
  <Forward x="1" y="0" z="0.0061" />
  <Up x="0.0011" y="0.9823" z="-0.1872" />
</Pinned>
```

To keep a tilt of less than 1°, type `/sy measure fixed`. The chat shows the measured `Forward` and `Up`. Write them
into the pin instead of the `Yaw`.

### Precision of copied pins

**Paste the numbers as they are,** with all their digits, so that the grid keeps its place.

If the parent is itself pinned with a tilt, check everything after it has spawned. A small change can turn a grid that
is pinned to the ground further down the chain. This happens above all if the grid points nearly straight up or down.

### After you made the prefabs

If you measured a pin on two hand-built grids, it is right as long as the prefabs match these grids. Measure again if a
saved prefab has another facing, footprint or pivot than the build you measured. For example, processing may remove
blocks that stick out of it.

### Use chat instead of the tool

The tool and the chat use the same selected parent. Aim at it and type `/sy measure parent`. Then click the children, or
type `/sy measure`. If you add `fixed` or `ground`, it only counts for that command. Use chat to see the details of a
rotation, or to use a definition that the tool doesn't suggest. After you close the chat, mouse clicks work again. For
`/sy measure clear` you don't have to aim.

## Measure a wheeled vehicle

1. Park the vehicle and wait until its suspension has settled.
2. Select the platform with `/sy measure parent`. Then aim at the vehicle and type `/sy measure fixed`.
3. Save the vehicle for its prefab. Don't move it in between. You can also do this before step 2.

More about vehicles:

- **Small differences in the height of the suspension are normal.** If you measure [with a
  definition](#use-the-values-of-a-definition), the tool compares the vehicle with the saved prefab. You get a warning
  if they differ by more than 20 mm. Let the vehicle stand still for some seconds, save it again and measure again.
- With a fixed pin, it doesn't matter if a wheel has turned on its axle, neither on the parent nor on the child. But
  these things do matter: steering, suspension travel, an axle that isn't in the middle, and blocks on the part that
  turns.
- The outline can change when the wheels turn, because it goes around whole blocks.
- **Leave room above the vehicle.** Even in the right place, a rover can bounce while its suspension settles. With large
  wheels, it can bounce by up to half a metre.
- **On the ground,** the vehicle can end up further along a slope if its wheels stand differently in the prefab than
  when you measured it. So also save and measure without moving it here.
- **Wheels from a mod that aren't round:** the tool uses their shorter diameter for the pivot. Check how such a vehicle
  stands.
- If the structure has a `Footprint`, the pivot follows it. With a `Min` that has a `y` above 0, the tyres or the body
  can be in the ground.

## Preview a GroundOffset

The Ground tool shows how a grid would stand with another [`GroundOffset`](Structures.md#how-high-it-stands). Nothing in
the world changes.

1. Equip the tool and press **Reload** until the title is **Ground**. Aim at the grid and left-click once. You can then
   look away.
2. Turn the mouse wheel to change the **Draft**, by 0.25 m for each notch. If you hold Shift, it is 0.01 m. You can also
   use Shift + left-click to raise it by 0.25 m, and Shift + right-click to lower it by 0.25 m.
3. Left-click to check the draft on the server. If the result has changed, look at the new preview and click again.
4. When you see **Sent to clipboard**, paste the attribute into your structure and compare the value.

A right-click ends the preview. **Reload** goes on to Measure, and its parent is still selected.

**In chat,** aim at the grid and type `/sy ground -1.75` for an exact value, or `/sy ground` for the value in use. For
`/sy ground copy` and `/sy ground clear`, you don't have to aim again.

**Check the final value on a spawned copy.** A pasted build has no definition. So Ground uses the build as it stands,
and the built-in limits of 25° and 3 m. The **Frame** row tells you this. If your definition has a lower `MaxSlope`,
Scrapyard may not use a slope that Ground accepts. To check with your own limits, place the structure with
`/sy structure` and select that copy.

**What you see.** The grey box goes around the blocks as they stand when you start the preview. The amber rectangle
shows where the bottom would be, before the grid settles. Solid lines are visible, and faint dashed lines are behind
ground or walls. Cyan lines join the matching corners of the two.

- **Draft** is the offset you try. **Effective** is the one in use now.
- **Bottom shift** is how far the bottom moves at the centre. Above 0 is upwards. If the panel is full, this row is
  missing. If the box of the definition is different from the grey one, you see **Effective bottom shift**.
- For a static grid, the amber rectangle may not move for several steps down, because the grid always sinks that deep
  anyway.
- Dots show where the height of the ground was read. **Low** and **High** are heights compared with the ground at the
  pivot. A deck can be well above the rectangle.
- For a vehicle, **Grid** and **Terrain** ticks point to what its wheels touch. A tick can also be missing though the
  wheel touches something, for example on a moving deck.
- **Gap at probes** shows if the wheels hang in the air. It is the smallest distance from a wheel to what is below it,
  read at a few points under each wheel. The vehicle drops by about this distance. If it is more than a few centimetres,
  lower the draft.
- **Other groups respawn** means that the prefab also has vehicles or other grids that aren't joined to this build. They
  spawn with it, but Ground doesn't show them. Your offset is used for all of them. Look at a spawned copy, and don't
  give them [slots of their own](#a-vehicle-inside-a-buildings-prefab).

| Message | What to do |
| --- | --- |
| **Moved or stale** | The build moved. A parked rover can also do this, because its suspension moves a little. Let it settle, left-click to refresh, and check the new preview before you copy. If this happens again and again, the rover isn't still for long enough. Type the value by hand and check it on a spawned copy |
| **Out of range** | You are too far from the grid. The draft is kept. Go back and left-click, or right-click to end the preview |
| **Support survey unavailable** | Left-click to see again what the wheels touch |
| **Wheel limited to eight steps** | If you turn the wheel very fast, it counts as eight steps at most. Go on until the draft is right, or type the value |
| **Wheel reset. Retry or Shift-click.** | The tool couldn't tell whether you turned the mouse wheel or left the game's window. Wait a moment and turn it again |

If you get a warning that an offset changes nothing, you can still copy it, because it can matter on other ground.
