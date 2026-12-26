# Editing Scrapyard content XML

Use [Scrapyard.xsd](../mods/ScrapyardExample/Scrapyard/Scrapyard.xsd)
for both version 1 document roots. The [core copy](../mods/ScrapyardCore/Scrapyard/Scrapyard.xsd)
is identical. The schema covers mod content. World settings and
Space Engineers prefab files have their own formats.

## Connect an editor

Copy the XSD into your mod's `Scrapyard` directory. In your XML
editor, associate it with the manifest and each listed content file.
If the editor supports schema hints, you can instead add these two
attributes to each root. Keep the literal `xsi` prefix. The loader
recognizes that spelling and flags other prefixes as unknown attributes.
Keep content elements in no namespace.

`Scrapyard/Manifest.xml` can list a definitions file like this.

```xml
<ScrapyardManifest Id="Workshop" SchemaVersion="1"
    xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance"
    xsi:noNamespaceSchemaLocation="Scrapyard.xsd">
  <File>Scrapyard/More.xml</File>
</ScrapyardManifest>
```

In `Scrapyard/More.xml`, use the same schema with the content root.

```xml
<ScrapyardContent xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance"
    xsi:noNamespaceSchemaLocation="Scrapyard.xsd">
  <Structure Prefab="Bench" />
  <Theme Id="Yard" Owner="SCRAP">
    <Anchor Ref="Bench" />
  </Theme>
</ScrapyardContent>
```

Replace `Bench` and `SCRAP` with a prefab and faction in your game.
The schema path is relative to each XML document. A manifest's
`File` path is relative to the mod root. Never list the XSD in a
`File` element. Existing XML works without hints.

Keep comments outside text elements such as `File` and `Atmosphere`.
A comment interrupting the value can cause the game to reject the file.
To inherit a value, omit the field. Avoid `xsi:nil`. The name scan
ignores it and the XSD rejects it.

## What the editor can check

Check names, case, nesting, unconditional required fields, basic
number and range syntax, colours and choices such as `true` and
`false`. Editors that display XSD documentation can also show
examples, units, inheritance and the consequences of invalid values.
For example, the input range for Chance is zero to one. An anchor
must resolve to one after applying its profile.

The editor also rejects empty identifiers, multiple placements inside
a `SlotProfile` and `FaceParent="true"` directly on an anchor line.
A profile can serve ordinary slots too, so the loader checks that
restriction after selecting the profile.

Keep the loader's diagnostics as the final check. In particular,
XSD 1.0 allows some combinations the loader rejects.

- A reference may name a missing structure, pool or definition in
  another mod. The loader also checks prefabs and measures pieces.
- An `Entry` with `Ref` cannot carry prefab settings. Put them on
  the structure itself. Even `Loot=""` drops a reference entry.
  On an inline prefab, empty `Loot` or `Processing` clears inheritance.
- An `Entry` that names a pool and has no `Weight` weighs what that
  pool's entries weigh together, plus its `NothingWeight`. Each piece
  then comes as often as if it stood in the outer pool. A written
  `Weight` counts for the pool as a whole. Write `Weight="1"` on each
  of several sets that should be equally common, whatever their size.
  An extension that adds a large pool to another mod's pool without a
  `Weight` brings all of its weight along and can crowd out the rest.
- A non-line anchor must never reach a pool with positive `NothingWeight`
  through entries with positive weight. The theme is rejected, or the
  offending entry is removed if a foreign pool extension introduced
  that path. A line forces a piece on its first draw only, as an anchor
  and in a slot.
- `ForceStatic="true"` requires an unambiguous large base grid after
  processing. An unknown block type or subtype warns and matches
  nothing. A missing or empty container definition removes its loot rule.
- A slot can inherit a placement. A pinned offset needs a height
  unless placed on the ground. The effective count and placement
  must work together.
- On a prefab structure or inline entry, `Yaw` turns the front of the piece from the
  facing it has without it: that of its cockpit or Remote Control, else
  that of its main grid. `Yaw="180"` turns round a vehicle that faces
  backwards. `Up` and `Forward` instead state the facing in the main
  grid's block axes. Use them where the prefab lies on its side or its
  controls disagree.
- A fixed `Pinned` slot also accepts `Yaw`, in the parent's frame. Omit
  rotation to follow the parent.
- In both places give either the angle or both axes. Use degrees from
  −360 to 360, clockwise from above. A positive quarter turn points right even on a tilted parent.
- With `OnGround="true"`, use `Yaw` for a turn from the parent's level
  heading. You can omit `y` from `Offset` because ground placement
  ignores it. Terrain sets height and tilt. Ground pins reject
  `Forward` and `Up`. Every target of a fixed pin must be fully
  dynamic, including targets reached through pools.
- A range like `5-2` has the right shape but its ends are reversed.
  Check numeric bounds and byte limits in the documentation.
- A container with repeatable and singleton children accepts them
  in any order. The editor may miss a duplicate singleton there.

Conversely, an editor error can identify a value that the game
warns about and ignores, such as a malformed marker colour.

## Let a piece lie in several ways

A wrecked car can come up on its wheels at one time and on its side at
another. List the ways as `Pose` elements in a `Structure`, an `Entry` with
a `Prefab` or a `StructureProfile`. A profile serves a whole pool.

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

- The angles are in degrees and count from how the piece stands without a
  pose, with the `Yaw` or the `Up` and `Forward` of the structure.
  - `Roll="90"` lays it on its right side, `Roll="180"` on its roof.
  - `Pitch="90"` stands it on its tail, nose up.
  - `Yaw="90"` turns it a quarter to the right, seen from above.
  - They apply in this order, so `Yaw` always turns the piece on the map.
- **The `Yaw` of a pose goes the other way than that of a structure.** A
  pose turns the piece. The structure's `Yaw` says where its front is, and
  the piece is then turned so that this front looks ahead. So `Yaw="90"` on
  a pose gives what `Yaw="-90"` on the structure gives.
- `Weight` says how likely a pose is among the poses, not how often the
  piece itself comes. One with 0 is left out with a warning.
- The poses of a structure replace all of its profile's. A single `<Pose />`
  is the piece as built.
- Every pose is measured when the content loads, with a footprint of its
  own. A tipped car stands on its side, not half in the ground.
- Poses that turn the piece can't go together with a `Footprint`, a
  `Pivot`, a pinned slot or a `Line` with an `Offset` on the same structure.
  These name a point on the piece that fits one pose only, so the structure
  is rejected. Scattered slots and a `Line` with a `Distance` are fine.

`Poses="false"` on a `Slot`, a `SlotProfile` or an `Anchor` takes its pieces
as built. Use it where only the piece as built has room, such as a tight
garage. Slots that these pieces have themselves aren't affected.

A theme may pin a slot to an anchor that has poses. The pin then stays at
its point in the level frame, and the blocks lie elsewhere in every pose. Put
`Poses="false"` on the `Anchor` if the pin needs them where they were built.

## Let a slot face one of several ways

`Yaw` on a `Scatter` or a `Pinned`, fixed or on the ground, takes several
numbers with spaces between them. Each piece takes one of them, all as
likely. So a car in a hangar can stand nose in or nose out:

```xml
<Slot Ref="Cars">
  <Pinned Yaw="0 180">
    <Offset x="0" y="1" z="5" />
  </Pinned>
</Slot>
```

- A number written twice counts twice: `Yaw="0 0 180"` turns every third
  piece round.
- With `FaceParent="true"` they all count from the direction to the parent.
- What a piece carries in slots of its own turns with it.
- A `Line` takes one number, since its pieces share the heading of the first.
- Choose a yaw when the piece stands as built and only looks another way,
  and a pose when it lies another way. The two work together.

## When a line finds no room

Each piece of a `Line` has one place and one try there. One that finds
no room, mostly because the ground is too uneven, leaves a hole and the
line goes on behind it. No place is moved or added to make up for it.
The director compares up to four sites when pieces of a cluster find no
room, and builds it where most of them stand. A piece that needs very
even ground will still be missing often.

- With an `Offset` that is so for the first piece too. A bridge can then
  have a hole beside it and its track further on.
- With a `Distance` the first piece tries eight spots. Without it there is
  no line, as nothing else says where the others belong.
- `Required="true"` asks for one piece of the slot, whichever it is. The
  holes of a line never count against it.

## Check what a prefab still does

A piece spawns with its devices as they were saved. Scrapyard stops
and disarms nothing. With power, an armed warhead, a sensor, a timer
or a turret works as soon as the piece stands, and a hostile owner
makes turrets shoot at players. So a prefab can hold a trap.

Before you save a prefab, switch off or disarm what should be dead.
To take such blocks out of a prefab without editing it, use processing
rules:

```xml
<ProcessingRules Id="Harmless">
  <RemoveBlocks Type="Warhead" />
</ProcessingRules>
```

A structure with `Processing` of its own does not get the rules of its
profile or of the mod's `Defaults`. `Processing` can name several sets
with a comma between them, so list those it still needs as well.

## Choose the pin for a slot

Inside a hangar, turn the wheelbarrow to the right while keeping it
3 m above the hangar pivot and 5 m towards the rear.

```xml
<Pinned Yaw="90">
  <Offset x="0" y="3" z="5" />
</Pinned>
```

This is equivalent to `Forward` (1, 0, 0) and `Up` (0, 1, 0).
Use the pair for pitch or roll. For a dumpster on the terrain
22 m to the left and 3 m ahead, use a ground pin instead.

```xml
<Pinned OnGround="true" Yaw="90">
  <Offset x="-22" z="-3" />
</Pinned>
```

A loose piece on the terrain needs the ground pin for another reason
too. The engine holds it until the terrain under it is solid. With a
plain pin it is not held there and can sink in or tip over.

Trees up to 2.5 m beside a piece are cleared when it spawns. Under a
building that happens only where the ground is loaded. A loose piece in
the cluster usually loads it. A building without one near can keep a
tree. Bushes stay. An admin can turn this off with `Spawn.ClearTrees`.

Replace the placement element inside the existing slot. Keep its
reference, chance and other slot attributes. Use plain decimals
with a dot, such as `0.0000001`. The reader rejects exponent notation.

## Measure an original build

You can measure hand-built or pasted grids in Creative before either
prefab exists. Select the grid that should own the slot as the **Parent**.
For example, a crate resting on a truck inside a hangar can be pinned
to either the truck or the hangar. Select the truck to save the crate’s
position relative to the truck bed. Select the hangar for a position
relative to the building. A pin sets the spawn pose. It does not
attach the grids. Auto chooses placement and keeps your chosen parent.

### Use the SY Authoring Tool

1. As an admin, run `/sy tool` with a live character and room in your
   inventory. Open **G → Character Tools**, put **SY Authoring Tool**
   on the toolbar and equip it. Creative admins can use the shortcut
   directly. The command gives you one meter and refuses a duplicate.
2. Press **Reload** until the title is **Measure**. It cycles through
   **Measure → [Loot](#check-loot-rules) → Ground → Measure**.
   In **Select Parent Grid**, aim at the parent and left-click.
   If the strip says **Measure Child Grid**, right-click first.
   Check the pale blue **Parent** label and the **[P] Parent** tag on the grid.
3. Aim at a separate child and left-click. Check the name beside the
   sand-colored **Measured** label, then check the placement and
   offsets. For an exportable pair, paste the `<Pinned>`
   XML into the intended slot and verify it before measuring again.
   `Sent to clipboard` reports the copy attempt. A paste verifies it.
4. Left-click another child to reuse the parent. The sand-colored line counts down
   the result preview over 1,200 simulation ticks (about 20 seconds).
   The parent stays selected. Right-click to change the parent or cancel
   a pending child measurement. Use `/sy measure clear` to clear the selection.

Put the meter away to hide its controls. The upper-right details panel
stays in place with the same names, warnings and remaining preview time.
You can also use chat alone to show the panel.

An amber line below a name tells you about its outline. On a server,
**Outline hidden · out of range or gone** appears when you are too far
away from the grid. The outline returns when you do. **Moving snapshot**
means the grid was moving when you picked it.

With a parent selected in Measure, **Shift + RMB** cycles the next
placement. Read **AUTO**, **FIXED** or **GROUND** at the right of
the heading. The details panel still shows the last result.

| Placement | When to use it |
| --- | --- |
| Auto | Start here. A grid deck normally gives Fixed and terrain gives Ground. If support is unclear, choose a placement and click again. |
| Fixed | Preserve the full relative pose of a mobile child, including pitch and roll. |
| Ground | Recalculate height and tilt on the terrain. Required for a static child. Check the heading and horizontal offsets. |

Selecting a new parent resets placement to Auto. If you see **No parent**,
right-click to return to **Select Parent Grid** and select one.

The separate **Ground** tool previews one piece's `GroundOffset`.
Use **Measure** with **GROUND** placement for a child pin. All three tools
pause during grid paste. After placement or dismissal, release the
controls and wait for the action strip to return before clicking again.

After a handheld pick, look just below the details. Red errors stay
for about five seconds and green copy confirmations for about three.
Amber text flags warnings and ownership restrictions.
On a crowded screen the error can briefly replace the controls. Wait
for them to return before clicking again. For **Support unclear**, use **Shift + RMB**
to choose a placement and retry. Type `/sy measure` for contact counts.
If a line ends with **[Shift + LMB] Use** and a name, the build's name
matches that definition, which has another pivot or facing. Check that it
is the right one, aim at the same build and press **Shift + LMB**. The
measurement repeats with the definition and copies the corrected pin.

- **[RMB] Correct the parent** (or **the child**) means that the advice is
  about the other mode. Right-click first, then use Shift + LMB there.
  Correct the parent before measuring its children.
- Shift + LMB keeps using the definition shown beside **As**, for example
  after you moved the child. A plain click measures the live build again.
- **Different grid** means that you aimed at another build. Nothing was
  copied or changed. Release Shift to measure that build instead.
- A child's advice ends with its result after about 20 seconds. Click the
  child again to get it back. Each Shift + LMB starts the time again.
- With the meter put away, the line names the
  [chat command](#mix-chat-and-tool-measurements) instead.

**Measure only** means the pair cannot produce XML. Check the owner,
split the embedded group into a separate prefab and remeasure before
adding a slot.

### Measure a piece that can lie in several poses

Nothing records which pose a spawned piece stands in, so Measure and Ground
read it as the piece as built. For a structure with a turned
[pose](#let-a-piece-lie-in-several-ways) they warn with **Several poses. Use
one as built.** and the chat names the structure. They still copy the pin or
the offset.

- **Measure a piece that stands as built.** The pin then fits every pose,
  as each stands on its own bottom centre, where there is room for it. Use
  `Poses="false"` on a slot without that room.
- A **Fixed** pin measured on a tipped child has the tilt in it. It is right
  only for a slot with `Poses="false"`.
- A **Ground** pin measured on a tipped child drops the tilt, and it is off
  to the side by about half the height of the piece.
- A tipped parent gives a wrong pin, and the **Ground** tool gives a wrong
  offset for a tipped piece.
- A pasted build isn't tracked and gives no warning.

### Precision of copied pins

The tool and `/sy measure` copy the same `<Pinned>` format. Measure
tries three decimal places for offsets in metres and four for
`Forward`, `Up` and `Yaw`. It drops trailing zeros. For example, a
truck turned a quarter turn to the left produced this pin.

```xml
<Pinned>
  <Offset x="-1.692" y="2.5" z="9.201" />
  <Forward x="-1" y="0" z="0" />
  <Up x="0" y="1" z="0" />
</Pinned>
```

**Keep any extra digits.** Measure checks how the game will read the
shorter pin. If it would lose too much precision or save no space,
Measure silently copies the original XML. The shorter form allows
up to 1 mm of error per offset axis. For Fixed pins, both rotation
and heading must stay within 0.005° of the measurement.

If the parent is itself pinned at a tilt, check the whole assembly
after spawning. Measure checks heading in the chosen parent’s frame.
A small change can turn a ground placement farther down the chain,
especially when the piece points nearly straight up or down.

### Preview a GroundOffset

Equip the meter and press **Reload** until you reach **Ground**. Aim at
the piece and left-click once. You can look away while adjusting it.

- Turn the wheel to change **Draft** by 0.25 m per notch. Hold Shift
  for 0.01 m. Shift + left-click raises it by 0.25 m and Shift +
  right-click lowers it by the same amount.
- Left-click to recheck the draft on the server. If the result changed,
  review the new preview and click again. After **Sent to clipboard**,
  paste the attribute into the structure definition and verify the value.
- Right-click to clear the trial or cancel a pending handheld request.
  Reload returns to Measure with its parent selection intact.

**Check the final value on a spawned copy.** A pasted build has no
definition, so Ground checks it with the default limits of 25° and 3 m,
the build's own static state and its helper blocks. The **Frame** row
says so. If the definition sets a lower `MaxSlope`, the spawner can
refuse a slope that Ground accepts. Spawn the structure and select
that copy to use its own limits. **Other groups respawn** means the
prefab has groups that Ground does not show.

The grey box encloses the live blocks in the selected mechanical
group when the trial starts. The amber rectangle predicts the bottom
of the placement on terrain before physics. A tracked definition
can cover more or less than the selected group. Faint dashes trace
edges through terrain and walls. Look for solid lines on visible
sections. Cyan guides connect matching bottom corners.

**Bottom shift** is the vertical change at the centre, positive
upwards. **Effective bottom shift** uses the planner footprint when
it differs from the grey box. On a static grid, minimum burial can
hold the amber rectangle still through several downward steps.
These extra readings can disappear when the panel is crowded.

Dots show terrain samples. **Low** and **High** give heights relative to terrain
at the pivot. A deck can sit well above the prediction. **Grid** and
**Terrain** ticks point to actual wheel contacts. **Gap at probes**
reports the smallest confirmed clearance at the sampled points. A
missing tick alone cannot tell you whether the tyre is airborne.

**Moved or stale** can appear even on a parked rover. Small suspension
movements can invalidate the preview with the handbrake on. Let the
rover settle, then left-click to refresh. Check the new preview before
copying. If the warning returns, Ground may be unable to keep that
rover selected long enough to copy an offset.

**Out of range** appears on a server when you are too far away from the
grid. The trial and its draft stay. Return and left-click to refresh, or
right-click to clear the trial.

A wheel can turn at a fixed hub, but the square cells of a pasted
wheel can change the measured bounds. A moving deck can hide
individual ticks. **Support survey
unavailable** means you need a fresh survey to see contacts again.

For an exact starting value, aim and type `/sy ground -1.75`. Use
`/sy ground` for the effective value. The tool and chat share the draft.
`/sy ground copy` and `/sy ground clear` work without aiming again.

### Mix chat and tool measurements

The meter and chat share the selected parent. Aim at it and run
`/sy measure parent`, then click children in Measure or use `/sy measure`.
A typed `fixed` or `ground` applies to that command alone. Use chat
for rotation details and for a definition that the tool does not
suggest. While typing you can
still see the panels. Mouse clicks resume after closing chat.

If a loaded definition supplies a pivot, orientation, footprint or
helper removal rules, name it with `as`. Quote IDs with spaces or
names that match command keywords, such as `as "parent"`.
If an ID contains both spaces and a double quote, use the tool's
suggestion or measure a tracked copy instead.

- `/sy measure parent as "ScrapyardExample/(NPC-SY) Hangar #01"`
  includes the hangar's 1.25 m pivot adjustment.
- `/sy measure ground as "ScrapyardExample/(NPC-SY) Fence #01"`
  includes the fence's quarter turn.

When you select a parent without `as`, the main grid's name can suggest
a matching definition. A difference in static status alone needs no
correction. If you change the parent after copying a pin, measure the
child again. A plain child measurement uses the live build unless the
mod tracks it. If its name matches a definition with another pivot or
facing, Measure warns and names the command to repeat, such as
`/sy measure as "…"`. In the tool, **Shift + LMB** does the same. The pin already copied ignores that definition
and can spawn the piece shifted or turned, so repeat the measurement.

With `as`, the original controls can determine orientation. A copy of a
spawned piece may have lost them to the processing rules. It then takes
the facing of the saved prefab, if the grid still matches it. After
changing a cockpit or Remote Control, save the prefab before measuring
with `as`. The box and pivot exclude blocks that processing removes. Nothing is deleted
from your build. A helper can still hold up the live grid. Check a
tracked copy if the saved frame differs or a helper supports the build.
Other groups in the prefab return at their saved positions. Avoid
adding the same vehicle again as a separate slot.

## Measure a wheeled vehicle

Park the vehicle and let the suspension settle. Select the platform
with `/sy measure parent`, then aim at the vehicle and run
`/sy measure fixed`. Save the blueprint at the same stop. Either
order works. A hand-built vehicle needs no prior Scrapyard spawn.

Small differences in suspension height are normal. The saved frame
comparison warns about pivot shifts over 20 mm. It also checks ground
lift for ground placement. These warnings are independent of
[clipboard rounding](#precision-of-copied-pins).

With a fixed pin, spinning a wheel about the same axle and hub leaves
the chassis in place. This also applies when you select a truck as
the parent and measure a load in its bed. The outline can still change as
the wheels turn. It shows the full cell bounds used to reserve space.
Steering, suspension travel, an off-centre axle or blocks attached to
the spinning grid can still change the result. Even a correctly
placed rover can bounce as the suspension settles. Check clearance
above the vehicle as well as below it, especially under a low roof.

For `OnGround`, the terrain sets height and tilt again. Different
wheel angles in the saved and live builds can still shift the vehicle
along a slope. Save and measure at the same pose here too.

**Recheck older pins and overrides.** Remeasure either role if it
contains wheels. Recheck ground pins on slopes with a vertical
`Pivot` offset even without wheels. An explicit `Footprint` follows
the new pivot. A positive minimum Y used to reduce hover can now
place the tyres or body inside the ground. Check rectangular modded
wheels even when unturned, since the pivot uses their shorter
diameter. Scrapyard leaves existing XML unchanged.

## Check loot rules

As an admin, equip the [SY Authoring Tool](#use-the-sy-authoring-tool)
and press **Reload** until you reach **Loot**. Right-click cycles
**Inspect → Preview → Overlaps → Inspect**. Left-click acts on the
block under the crosshair. You can also use chat without the meter.
Handheld feedback appears on the HUD. Commands use private chat for
messages and the same panel for scan results.

### Copy a block selector

In **Inspect**, aim at a block with an inventory and left-click, or
type `/sy loot inspect`. You can do this before you have a rule set.
After **Sent to clipboard**, paste into the intended `<Rule>` and check
the result. A large-grid small cargo container gives this selector.

```xml
<Block Type="CargoContainer" Subtype="LargeBlockSmallContainer" />
```

The stock large-grid O₂/H₂ generator has an empty subtype. Inspect
copies `<Block Type="OxygenGenerator" />`. The warning **Matches every
subtype of this type** means the rule also covers the small-grid
generator. The warning stays outside the XML. With handheld Inspect,
the definition and warning stay on the HUD when you return from your
editor. They clear on the next Loot action, mode change or exit from
Loot. Typed Inspect sends the outcome and warning to private chat.

Armour and other blocks without an inventory leave the clipboard alone.
A block without collision, such as a camera, a sensor or a control
panel, does not stop the aim. Inspect then uses the block behind it.
If the grid changes during Inspect, aim again and retry. Even an edit
elsewhere on the same grid can interrupt the copy.

### Scan a build

Switch to **Preview**. Aim at any block on the build, including armour.

- For a **tracked spawn**, left-click. Scrapyard uses the piece’s
  effective rules and includes its tracked split parts. The HUD shows
  how many claimed grids were excluded. A wheel choice cannot override
  the piece’s rules.
- For an **untracked build**, scroll to choose **Loot rules**. Wait
  for the selected name and position to appear, then left-click.
  Scrolling alone never scans. The result is hypothetical. It covers
  only the aimed mechanical group, assumes it is unclaimed and skips
  prefab processing. Removing blocks or including other groups can
  change the pool for `Count` or `Fraction`.

While a paste scan is valid, click again to reuse its rules on the same
group. To use them on a different paste, scroll **one notch** in either
direction to reselect the last set, then click. Further notches change
the set, even on the original paste. The wheel also starts at the last
set after you edit the paste and the scan disappears. It forgets the set
on `/sy loot clear`, a reconnect or lost admin access. Cycle through
Inspect to cancel browsing and return to the last valid scan.

In chat, use `/sy loot preview` or `/sy loot overlaps` for a tracked
piece. For a paste, name the set every time, for example
`/sy loot preview ScrapyardExample/BasicLoot`. A unique short name
also works. Quote names containing spaces. A conflicting name on a
tracked piece is rejected.

### Read the result

Check **Aim** for the block you picked and **Match** for up to three
matching rules and their containers. If **More** appears, run the
same scan in chat for the full list of matches on that block.
Each inventory block counts once, even with two inventories. Several
matching selectors in one rule count once.

| Marker | Matching rules |
| --- | --- |
| Dash | None |
| Cyan plus | One |
| Amber diamond | Two or more distinct rules |

In the [example](../mods/ScrapyardExample/Scrapyard/Loot.xml), the
large-grid small cargo container matches rule 1 and the small-grid
small cargo container matches rule 2. Both get a plus. Right-click
from Preview to **Overlaps** to show just the diamonds. The totals
stay the same. A new click or typed preview runs a fresh scan.

**Eligible** counts possible targets. An earlier rule may skip a
block and leave it for a later one. Neither view rolls loot, reads
items or changes inventories. **Cluster loot pending at scan** means
the cluster still had work queued at that instant. It tells you
nothing about whether a particular block received loot.

Use the totals for large builds. At most eight rule rows and 48 markers
fit in a result. **Omitted** reports missing rows or markers. Markers
can also be off screen, too close together or behind a panel. If the
client lacks the grids for the markers, move closer and scan again.

Inspect allows up to 8,192 blocks and 1,000,000 cells in the aimed
grid’s bounding box. Scans share those limits across up to 64 grids,
adding their box volumes. Preview limits on rules and selectors apply
only to authoring. An oversized set can still be used by the game.

Putting the meter away hides the controls and leaves the result panel
in place. A visible scan stays available while valid. After about a
minute continuously hidden at normal simulation speed it clears
silently. Browsing hides the previous scan. In spectator view the
picker can disappear while the old scan stays visible. Edits or lost
access can invalidate a result sooner. Use `/sy loot clear` to cancel
Loot work and forget the scan without touching the clipboard, Measure
parent or Ground draft.

## Inspect a loaded world

After the world loads, use `/sy content` to find the accepted mod and
qualified ID. Run `/sy errors` for rejected definitions, warnings and
invalid values. Both commands require admin access. Paste the result
into an editor. If there are no issues, the command says so in chat.

The counts beside each active definition include accepted extensions.
For example, loading the example alone gives `FarmAnchors` four entries
and `Farm` one anchor and three slots. With the example add-on, the
pool has five entries and the theme has four slots plus its anchor.
The report counts a nested pool reference as one entry and a slot with
a quantity range as one slot. Weights do not increase the count.
Loot sets show rules and block selectors. Story sets show datapads.
Processing sets separate block removal from inventory clearing.

Read the mod and file under each numbered issue to find the XML to
edit. For example, a warning about an extension for `ScrapyardExample/Clutter`
can come from a different mod. The mod named under the warning tried
to add choices to that pool. If its `<Pool Mode="Extend">` has no
`<Entry>` children, add the missing choices or remove the empty extension.

Use `/sy show theme Farm` to see the resolved theme with all its slots.
Use `/sy show slot theme Farm anchor` for just its anchor. Numbered
slots start at one and follow the surviving slots in the loaded world.
Discarded slots can therefore change the numbers. A structure report
also includes its child slots. Pool reports list weights and conditions.
A weight marked `[sum of the pool]` belongs to a pool without a `Weight`.
It counts every entry and the `NothingWeight`. Conditions that fail on a
planet lower it there, and so does an anchor, which leaves out the
`NothingWeight`.
Quote IDs containing spaces and qualify ambiguous IDs with `Mod/Id`.

The [Station example](../projects/ScrapyardUnitTests/Reports/Expected/Station.txt)
shows why the source matters. Station explicitly sets the same processing
rules as its profile. It also replaces the profile's height variation of
2 m with 3 m. Editing the profile alone will leave both overrides intact.

`Scatter Distance` is clearance between footprints in metres. A maximum
above 10,000 m warns once per declaration, including a declaration in
a slot profile. The loader keeps the value. Check the units if pieces
appear unexpectedly far apart.

## Regenerate after changing the format

From the repository root, with the normal solution prerequisites,
run the following commands. The first writes both copies. The second
reports missing or stale output with a nonzero exit code.

```powershell
dotnet run --project projects/ContentSchema -- --write
dotnet run --project projects/ContentSchema -- --check
```

The live loader builds its name index from the
[catalogue](../mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/Content/Schema/ContentSchema.cs).
Update the serializer bindings, catalogue and
[loader examples](../projects/ScrapyardUnitTests/Content/SchemaExamples/Scrapyard/Manifest.xml)
together. Define routine values in [Fields](../mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/Content/Schema/Fields.cs)
and use the same binding in the builder and catalogue. This keeps
the editor's input description and the loader's diagnostics in sync.
Keep checks that depend on inherited values in the resolver. The [generator](../projects/ContentSchema/EditorSchema.cs)
reads these examples and the complete fixtures. Tests compare both
generated files byte for byte and validate the examples through the
loader and XSD. Builds and tests leave the checked-in copies alone.
