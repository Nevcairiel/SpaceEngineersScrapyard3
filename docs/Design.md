# Scrapyard: design

This is why the engine works as it does, and how it works inside. What an author of content sees and writes, and what an
admin or a player sees, is in the [wiki](../wiki/Home.md). A rule from them is named here only as far as its reason
needs it. What the game does, and what was measured, is in the [notes](notes), sorted by topic. What is still open is in
the [handoff](Handoff.md).

**A piece** is one placed structure with all its grids. The wiki and the messages call it *a grid* and what hangs on it
*subgrids*, as players do. Here, in the notes and in the code the word stays, as one piece can have many grids and the
difference matters: tracking, claiming and splits go by the single grid.

- [1. Intent](#1-intent)
- [2. Goals, non-goals, anti-goals](#2-goals-non-goals-anti-goals)
- [3. Constraints](#3-constraints)
- [4. Content model](#4-content-model): [discovery and loading](#41-discovery-and-loading), [definition
  types](#42-definition-types), [conditions](#43-conditions)
- [5. Spawning](#5-spawning): [director loop](#51-director-loop), [choosing a site](#52-choosing-a-site), [planning a
  cluster](#53-planning-a-cluster), [ended-cluster memory](#54-ended-cluster-memory)
- [6. Spawn pipeline](#6-spawn-pipeline): [creating grids](#61-creating-grids), [prefab
  processing](#62-prefab-processing), [faction](#63-faction)
- [7. After spawning](#7-after-spawning)
- [8. Cluster records](#8-cluster-records)
- [9. Signals](#9-signals)
- [10. Configuration and admin](#10-configuration-and-admin): [settings](#101-settings), [commands](#102-commands),
  [reports](#103-reports), [authoring tool](#104-authoring-tool), [logs](#105-logs)
- [11. Performance budgets](#11-performance-budgets)
- [12. Not built](#12-not-built)
- [13. Extension points](#13-extension-points)
- [14. Project structure and testing](#14-project-structure-and-testing)
- [15. Planned: datapad leads and deferred sites](#15-planned-datapad-leads-and-deferred-sites)
- [16. Planned: starter help](#16-planned-starter-help)

## 1. Intent

Scrapyard fills planets with abandoned, derelict civilisation: farms, industrial yards, offices, hangars, rail lines,
roads, service stations and wrecked vehicles. Players explore them, salvage them and loot them. The old Scrapyard ran on
MES, with RivalAI behaviours, self-deleting seed grids and spawn groups written as text tags.

A purpose-built spawning engine takes the place of MES. The reasons:

- **Performance.** No AI on every grid, no seed grids, no spawns trickling through a queue over several seconds. A
  cluster is planned once and placed directly.
- **Control.** Odds, spacing and layout mean exactly what the content files say.
- **Future features.** A small engine with clear extension points, instead of patterns inherited from MES. The first
  planned ones are [datapad leads](#15-planned-datapad-leads-and-deferred-sites) and [starter
  help](#16-planned-starter-help).
- **Independence from MES.** It doesn't break when MES changes and doesn't need MES installed.

## 2. Goals, non-goals, anti-goals

**Goals**

- Clusters of themed derelict structures appear on planets around players as they explore.
- It works the same in single player, on a local host and on dedicated servers.
- New prefabs, themes and loot are added with data files only.
- Authors can pin pieces exactly, such as a car inside a garage, and also scatter pieces by rules.
- Grids keep a minimum distance from all grids outside their own cluster.
- The number of clusters around any player stays bounded, with a predictable cost per server tick.

**Non-goals**

- **Removing grids.** An external cleanup plugin does that ([§8](#8-cluster-records)). Where it isn't running, for
  example in single player, areas that a player has explored fill up to the limit per area and stay that way. That is
  accepted for now.
- **Old saves and grids of MES.** This is a new mod. Grids that MES spawned earlier are just other grids to keep away
  from.
- Space content, AI behaviours, moving NPCs and combat.
- A stable layout of the world. Places are not meant to be found again, and a spot can come back different next time.

**Anti-goals,** a failure even if it technically works:

- Players can farm by standing still, walking back and forth, or relogging to reroll spawns.
- Buildings pop into existence where a player can see them.
- A spawn lands on, in, or right next to a player's base or vehicle.
- Authors need tricks to get the odds they want: dummy grids, repeated list entries, or text tags in description fields.
- The engine noticeably affects the simulation speed of the server.

## 3. Constraints

- **Script mod.** The engine is a script mod of Space Engineers, limited to what the ModAPI allows.
- **The server decides.** All spawning runs only on the server. In single player and on a local host that is the local
  game. Clients draw the signals and the alerts, send the commands of an admin, and run the authoring tool with its
  panels, previews and reports. They need the content mods too, for the models and definitions.
- **The engine and the content are separate Workshop items.** The engine has code and one small `.sbc` file with its
  placeholder prefabs ([§6.1](#61-creating-grids)), and no content. A content mod has vanilla prefabs, container types
  and a faction, and the engine's content files. Scrapyard's own content is the first.
- **How content is discovered.** A script mod can't add definition types of its own or list the files of a folder, but
  it can read files of any loaded mod. So each content mod has one manifest at a fixed path, and the content files lie
  outside `Data/`, where the game would read them as its own.
- **Vanilla spawn groups are not used.** The engine has its own content format.

## 4. Content model

### 4.1 Discovery and loading

At session start the server goes through the loaded mods in load order and looks for `Scrapyard/Manifest.xml` in each.
The manifest can hold content itself and list further files. All definitions go into one registry. Content is read only
then: a change counts from the next load.

**Ids are local to a mod.** The `Id` of a manifest is the namespace of everything the mod defines. The rules an author
follows are in the wiki under [Ids and other mods](../wiki/Start-a-content-mod.md#ids-and-other-mods). The reasons:

- A plain id means the mod's own definition and never falls through to another mod's. If it did, what a reference means
  would depend on which other mods are loaded.
- Two mods can use the same id, so two add-ons that wrap the same prefab don't get in each other's way.
- [Whose a name in a profile is](../wiki/Start-a-content-mod.md#ids-and-other-mods) follows from what its writer could
  see: it can't mean anything else.
- An add-on can only add. It can't change or replace what another mod defines. Loot rules, datapad sets and processing
  rules can't be extended, as they are tailored to their mod. The same mechanism could cover them later.
- A second mod with a manifest `Id` that is already taken is not used at all, with an error.

**An addition to another mod's pool or theme** can only cost itself:

- Definitions are applied first and extensions after them, so an extension finds its target whichever mod loads first.
  Neither the order of the mods nor that of the files changes the outcome.
- What it adds belongs to the mod that adds it, with that mod's defaults and profiles.
- A missing target is a warning, so that an add-on for an optional mod loads without an error when that mod isn't there.
  That holds only as long as the extension names nothing else of that mod.
- If what it adds would break the target, the addition is left out with an error at the mod that adds it, and the target
  stays as it was. When only the extensions of two mods together close a circle, both additions go, and each error names
  the other mod.
- Any theme may take a pool as its anchor, also a theme of a third mod. So an added entry that can lead to a
  `NothingWeight` is left out when a loaded theme anchors on that pool, and used otherwise. Whether it is used can
  depend on the other mods loaded. The target and its own entries never do.
- A pool has to work on its own. One without a usable entry of its own is not used, whatever other mods add. A structure
  that was written inline in it stays defined.
- An extension of the mod's *own* pool or theme counts as written there. A mistake in one of its entries or slots costs
  what it would cost in the definition. A mistake on the extension itself costs only the extension.

**A mod that is needed but not there** gives one error at the mod that needs it, with the number of places and one of
them, and not an error for each place. The same holds for a mod whose content isn't used at all. What follows from it,
such as a theme that loses its anchor, is still reported where it happens.

**Validation** runs after everything is loaded. The rules:

- **Whatever can be checked without the world is checked at the load,** so that a mistake shows up as a message and not
  as a wrong or missing spawn. The engine never falls back to a default without a word.
- **An error disables the smallest thing that can't work.** A reference to a disabled definition is dropped with a
  message of its own. What can't work without it, such as a theme without its anchor, is disabled too, and the message
  says why. The rest goes on. Two mistakes cost more on purpose: one in a set of processing rules, as pieces would
  otherwise keep blocks they should lose, and one in `Defaults`, other than in `Signal`, as everything takes its values
  from there.
- **Warnings leave nothing out but what they name,** such as an extension without a target or a pose with a weight of 0.
  They are for what is allowed and most likely a mistake: what never does anything, what nothing refers to, blocks and
  types that the game doesn't have, as the block mod may be missing.
- **Each message names the mod, the file and the id,** the setting that is wrong and what was expected. The error is
  given to the mod that caused it. If a structure with a static grid only reaches a plain pin through an entry that
  another mod added to a pool, that entry is left out at that mod, and the slot stays.
- Settings that don't belong to the chosen placement are errors and aren't ignored, since the author expects something
  of them. One exception: the `y` of an `Offset` on a ground pin or line is ignored without a message.
- **The faction is checked later,** just before the first tick, as the game creates the factions after the mods' data is
  loaded ([§6.3](#63-faction)).
- **Every referenced prefab is read and measured at the load** ([§6.1](#61-creating-grids)). A structure with an error
  found there is not used, and neither is a pool entry for it. Pieces that lie below flat ground are a warning at the
  load, as only the site says what the real ground is.
- **A pin far outside its parent** is a warning, mostly for a wrong sign or a swapped axis. *Far* is further out than
  the box of the parent, measured and overridden together, grown on every side by its longest side. It is reported only
  if that holds for every pose of the parent, and on a slot of a theme for every structure the anchor can be.

The loader reports elements and attributes it doesn't know, so a typo such as `Wieght="5"` is an error and not a value
that is silently missing. Inside `Signal` such mistakes are warnings, as an error there would cost a theme for its
looks.

### 4.2 Definition types

The principles behind the format. Content is written by people who build grids, not by programmers.

- Every value has a sensible default, so a line states only what makes that item different. Values that many items share
  are written once.
- References are plain ids: `Ref="Sheds"`, not `Ref="Pool:Sheds"`. So structures and pools share one namespace within a
  mod.
- Axes, offsets and rotations are in the game's own format, as in prefab and blueprint files: right is +X, up is +Y,
  forward is −Z, and a rotation is a `Forward` and an `Up`. They load straight into the game's vector types, and the
  authoring tool prints them in this form. Plain angles are attributes in degrees, clockwise seen from above.
- Ranges are inclusive everywhere.

What each element and attribute takes is in `Scrapyard.xsd`, which is made from the code ([The schema](#the-schema)).

#### The frame of a piece

Every structure has one frame: an up, a forward and a pivot. Ground height, the footprint, pinned offsets and the
measuring tool all use it. The tilt a prefab happens to be saved with never matters. How an author sees it is in [Which
way it faces](../wiki/Structures.md#which-way-it-faces) and [The pivot and the
box](../wiki/Structures.md#the-pivot-and-the-box).

**Orientation.**

- **The main grid is asked first.** That is the static grid with the most blocks in the prefab file, else the grid with
  the most blocks. On a tie the first in the file counts. Blocks are counted before processing.
- On its blocks the engine uses the game's own rule. Of the working cockpits it looks at the main one first, then at one
  that can control the grid, then at the first in the file. It is used if it can control the grid. Else a Remote Control
  is used, else that cockpit though it is only a seat, else an AI flight block.
- **Only if the main grid gives no block are all grids asked,** as the game does from the start. The game's way turns a
  building by a cab on a rotor or a vehicle parked on it. Asking the main grid first makes it face the way it was built.
- The block is read before processing removes it.
- Without such a block the block axes of the main grid count. That is the game's own convention for its planetary
  encounters and stations, so an upright build needs no extra block.
- `Yaw` turns the result, and `Up` and `Forward` replace it. `Yaw` counts from the facing the piece has without it, and
  not from the axes of the grid. Otherwise the angle an author needs would depend on how the grid was built.

**The pivot** is the bottom centre of the bounds of all blocks that are left after processing, in the axes of the piece.
Live and saved builds use the same rule.

- An ordinary block counts with its eight cell corners. A wheel, also of a mod or in the air, counts as a cylinder
  around its own axis: the shorter of its unturned X and Z sizes is the diameter, and Y is the width. That keeps the
  turn of a wheel out of the pivot. Suspensions and other blocks on a wheel's grid keep their corners.
- The box itself, the default footprint and the bounds of the grids keep all corners, also those of wheels. So the pivot
  can sit above the bottom of the box. A fixed pin relates two pivots, and a ground placement takes its height from the
  box.

**The footprint** is the box around all blocks, and terrain checks, ground height and distances use it. The game's own
planetary spawner also uses one box per prefab. An override replaces it for all of these at once, and the pivot follows.
So a tower crane can stand by its tower: a dip in the ground under its jib would otherwise sink it. The engine then no
longer keeps other pieces away from the jib.

#### Ground height

The pivot says where a piece stands on the map. Its height comes from the terrain under the whole footprint. What an
author sees of it is in [How high it stands](../wiki/Structures.md#how-high-it-stands).

**The samples** lie on a grid under the footprint: in each direction the smallest odd number of points, three at least,
that are at most one step apart. The step is 5 m on a planet with a radius of 60 km or more. Below that it shrinks with
the square root of the radius down to 1 m, so it is 2 m on a moon of 9.5 km. The reason: the height maps of the game
have the same number of pixels on every planet, so the relief of a small one is finer.

- The ground at the pivot is one more sample if the pivot lies inside the footprint. Outside it the ground isn't
  counted: it would lift a vehicle into the air, or hold ground against a building that it doesn't stand on.
- A piece takes 100,000 samples at most. A footprint that needs more is a typing error of kilometres and stands nowhere.

**A piece with a static grid** [is sunk](../wiki/Structures.md#how-high-it-stands), by its offset or by what
`Spawn.StaticBurial` asks for, whichever is deeper.

- The 0.5 m of that setting allow for terrain between the samples.
- The offset counts from the highest ground and not from the ground at the pivot. From the pivot, the high side was
  buried by the offset plus the rise up to it, and the result depended on where the pivot was. The maintainer decided
  this.
- The high side is never buried by more than the larger of the offset and the difference in height plus 0.5 m.
  `MaxHeightVariation` limits that difference, so foundations are the author's job.

**A piece without a static grid** lies on the slope and never starts in the ground. Its up is that of the plane fitted
through its samples, and it is raised along that up until its bottom clears the highest one. Set level above the highest
ground, a vehicle of 17 m on a slope of 10° would hang 3 m up at one end and drop. Seen from above it still looks along
its heading.

- On a slope it leans out of the rectangle it covers when level: downhill, by the sine of its tilt for each metre a
  corner is above the ground at its pivot. So distances use the rectangle around its box as it lies. Its spot is
  searched with the level rectangle and checked again as it lies.
- A piece whose pivot was moved outside its box can't lie where it would reach further from the pivot than `MaxSlope`,
  `MaxHeightVariation` and its height allow.

**Small grids are never set into the ground.** They can't be static, and the ground pushes a dynamic grid out violently.

- A piece that is all dynamic is raised, so nothing of it is in the ground.
- A small grid that belongs to a static piece moves with it and can't be lifted alone. Where one would end up more than
  0.05 m below the ground, the piece doesn't stand there. A large dynamic grid isn't checked at the site.

**The limits.**

- `MaxSlope` is the tilt of the plane that fits all samples best, so one bump or hole hardly changes it. The default of
  25° is a last check, so that nothing is spawned where it is hard to reach, and it stays under the 30° from which most
  planets add surface detail that the engine doesn't see ([§5.2](#52-choosing-a-site)). Content may set more.
- `MaxHeightVariation` is the difference between the highest and the lowest sample. For a dynamic piece the samples are
  first measured from that plane, as [its author is told](../wiki/Structures.md#how-even-the-ground-must-be).
- Heights are measured along the up at the pivot. So level ground reads as dropping towards the ends of a long piece:
  150 m from the pivot by 0.19 m on a planet of 60 km, and by 1.2 m on a moon of 9.5 km.
- The curve of the planet is ignored *between* the pieces of a cluster: gaps, overlaps and the steps of a line are
  worked out on a flat map at the site. At 500 m from the site that is off by 0.07 mm for each metre on a planet of 60
  km, and by 2.8 mm on a moon of 9.5 km.

**Static grids come from the prefab.** An author sets them in the game, and there is no setting for it in normal use.
`ForceStatic` is for the rare prefab that was saved without a static base. It takes the one grid from which all others
hang. Locked landing gear isn't such a link, as a vehicle that stands on its gear isn't a part of the building.

#### Poses

A structure can list ways to lie, see [Let a grid lie in several
ways](../wiki/Structures.md#let-a-grid-lie-in-several-ways).

- **Every pose that turns the piece is measured at the load,** as a piece of its own with its box, pivot, wheels and
  height. Everything else is the structure's and the same for all.
- The frame stays level: up is still away from the ground, and forward is where the slot points it. Only the blocks turn
  in it.
- Each piece draws its pose when the content is rolled, straight after its pool has given it and before its own slots.
  With fewer than two poses nothing is drawn, so content without poses keeps its rolls.
- `Defaults` take no poses. As profiles don't inherit, a profile with poses repeats what the plain one says, such as
  `MaxSlope`.

What was not chosen, and why (the maintainer's decisions):

- *A list on the entry,* `Roll="0 90 -90"`, is the shortest, but has no weights and is unclear with two angles.
- *A free random tilt* needs no list. But the size isn't known beforehand, so the piece would need room for any angle or
  start in the ground.
- *`Pose` in the slot* doesn't work for a slot that takes a whole pool, as a tipped piece has another size that the slot
  can't know.
- Not built: angles in a range, poses that depend on conditions or the theme, several yaws for a line, weights for yaws.

#### Pools

A pool is a weighted list. `NothingWeight` gives an explicit chance of nothing, in place of the dummy grids of old
content.

- If the conditions of its entries leave the pool of an anchor empty on a planet, the theme can't come there.
- **An entry that names a pool and has no `Weight` weighs what that pool weighs together,** at every level, with its
  `NothingWeight`. Its pieces then come as often as if they stood in the outer pool. With a fixed weight of 1 the sum
  had to be worked out by hand, and again after each change of the inner pool. The maintainer decided that. A choice
  such as `Weight="Sum"` would have left the fragile case as the default, and a weight that multiplies the sum would
  need fractions for sets that should be equally common.
- The price: sets that should be equally common each need `Weight="1"`. A written 1 isn't the same as no weight.
- Only entries that can be drawn on the planet count, and no `NothingWeight` where a piece must be given. A pool that
  can give nothing on the planet weighs 0, even if it has a `NothingWeight`.

#### Slots and placements

What an author can write is under [Slots](../wiki/Pools-and-slots.md#slots). This is how the engine reads it.

**Distances** are open ground between footprints and not between pivots, so "5 to 10 m" means the same beside a small
silo and a long bridge. Each footprint is a rectangle on the map, turned by the heading of the piece, and the gap is the
shortest way between the edges of the two. Height is ignored, so a gap of 5 m is about 5.2 m along the ground of a 15°
slope.

- **How a spot is drawn:** a random point on the middle line of the parent, a direction from there and a gap within the
  range. The child is then moved out along the direction until the gap is reached. The middle line runs through the
  centre of the footprint along its longer side, as long as the longer side minus the shorter one. So pieces spread
  evenly along a long parent and don't crowd around its middle.
- **Touching is not overlapping.** Two footprints overlap when they share more than 1 mm of depth. A gap may be 1 mm
  under what is asked.
- **Two pieces that lie on the slope are compared as they lie,** in 3D, with their boxes shrunk by half a millimetre.
  Seen from above they lean, and two cars that touch side by side would overlap on any slope. As soon as one of the two
  has a static grid, the footprints count.
- **Pinned pieces under the same standing piece** are compared as boxes in 3D too, in the frame of that piece. So pieces
  can stand on different floors of a building. A pinned piece may overlap its parent and all that parent may overlap: a
  box on a car in a hangar may overlap the car and the hangar.

**`Spacing`:** between two pieces the larger of the two values counts, whichever was placed first. In a ring the gap is
therefore drawn from the part of `Distance` that the spacing leaves. A piece at a fixed spot stands where the author
said and only must not overlap others.

**A plain pin takes only dynamic pieces.** A piece with a static grid would touch no terrain there, and the game doesn't
keep such a grid static.

**A heading** counts from that of the parent, or with `FaceParent` from the direction towards the parent: in a ring the
point on its middle line from which the spot was found, at an `Offset` its pivot. The first piece of a line at an
`Offset` of 0 stands on the pivot and has no way to face, so it looks as its parent does. Several yaws are drawn when
the content is rolled, after the pose and before the piece's own slots. A piece keeps the one it drew for all of its
tries.

**Lines.** The first piece is placed in a ring or at an `Offset`, and each further one behind the last with its own box,
so pieces of different length join. Each has one place and one try.

- **A line goes on over a hole.** A piece that fails is left out, and the line continues from where it would have ended.
  `Count` includes it, so a line over bad ground doesn't stretch to make up for it.
- **With an `Offset` this holds for the first piece too:** the others keep the places and the heading they would have
  with it. In a ring the first piece has eight tries, and without a spot there is nowhere to count the others from.
- The maintainer set the limits: the engine searches for nothing, turns nothing and adds no piece beyond the `Count`,
  and there is no setting for it.
- The later pieces of a line with an `Offset` keep no `Spacing` from the line's parent, as the author put the line
  there. But they may not overlap it, also when the first piece doesn't stand. Only the piece at the `Offset` may.
- A roll of "nothing" leaves a hole as long as the last real piece before it. The first piece is drawn among real
  entries only, as the rest takes its heading from it.
- If a required slot of a later piece fails, the piece is taken out again and leaves a hole. For the first piece of a
  ring the whole line goes.
- If nothing of the line stands, the reason given is that of the first piece.
- The line always runs one way from its first piece, also on an anchor. So the centre of the cluster, its signal and the
  theme's other slots are at the start of the line, and the radius covers the whole length from there. That is accepted.

**When a [required slot](../wiki/Pools-and-slots.md#slots) fails,** its owner is taken back with everything already
placed under it, and its spot counts as failed. An owner that finds no other spot is dropped if it is optional, and
blocks its own owner if it is required. Once a required slot has failed, the owner's later slots aren't tried. Only a
required slot of the theme or of the anchor rejects the site. A slot that isn't used, because of its `Chance`, its
conditions or a roll of "nothing", is no failure: that is the content's own choice.

#### Themes

A theme is an anchor and slots around it. The anchor always comes and has no parent, so it takes no placement and no
heading. The one exception is a line, for a theme such as a rail line.

`Signal` has three fields. Each takes the first valid value of the theme, its mod's defaults and the built-in ones. The
mod of the anchor has no say, as the theme decides how its place is called.

#### Loot rules

What an author writes is under [Loot and datapads](../wiki/Loot-and-datapads.md). The reasons:

- **The amount is counted per structure,** over all its grids, so a rule means the same in every theme.
- **A structure that says what it holds keeps that in every theme,** and everything else takes the loot of the theme.
  Rule sets are never combined. The defaults of the structure's own mod play no part in a theme, so a structure of an
  add-on gets the loot of the place it stands in. A structure that an admin spawns alone has no theme. There the
  defaults of the anchor's mod count.
- **How much ends up in a container is the business of the container type,** as in the game itself. The tables stay
  vanilla definitions.
- **Loot adds and takes nothing out** (the maintainer's decision). At first each matched block was emptied a few ticks
  after the spawn. What a player puts into a container in that time would be lost. MES and LiteNPCSpawner do it the
  other way too: loot only adds, and clearing is a switch of its own that empties the prefab's data before the spawn.
  And eleven of the old prefabs have datapads placed by hand, which clearing would have thrown away. So an author who
  wants empty containers says so with `ClearInventories`.
- Only the first inventory of a block is filled.

**Datapads** go into a different block each, among those that the rule just filled, so one always lies with loot. The
reasons for their limits:

- *Title and text together: 900 bytes.* The game sends a new datapad to a client in one network packet. A larger one may
  never arrive, and would hold back later changes of that inventory.
- *Text: 999 characters.* The game keeps 1000, but its datapad screen cuts the last one off when a player opens the
  datapad and saves it. The first limit is reached earlier today. This one stays for the day the first is raised.
- *No character outside the Basic Multilingual Plane.* The game can't send it to a client safely, and a world that is
  loaded from its XML file loses it.
- *A text split by a comment is an error.* The game's reader would keep only the part after it. A CDATA section is
  joined with the text beside it and is allowed.
- *Words in braces are reserved* for [leads](#15-planned-datapad-leads-and-deferred-sites), so that stories written now
  stay valid when they come.

#### Shared values

Old content repeated the same values in every file. `Defaults` in the manifest and profiles hold them once.

- Profiles don't inherit from each other, so for [each step of a
  value](../wiki/Start-a-content-mod.md#values-that-hold-for-many) there is only one place to look.
- Lists replace and don't add. If they added, nothing could be taken away.
- `Defaults` count only within their own mod. A profile that another mod uses gives the values written in it, and
  nothing of the defaults of its mod.
- Slot values such as `Count` have no default for the mod. A slot profile sets them.
- Content configures content. Every setting of the engine as a whole belongs to the admin of the world
  ([§10.1](#101-settings)), so a manifest can't have `Settings`.

#### The schema

Each value has one typed field in
[`Fields.cs`](../mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/Content/Schema/Fields.cs), which the reader and the
catalogue for editors share. It holds the name, the conversion, what is expected, what an omission means and what a
wrong value costs. So the loader and the schema can't drift apart.

- A profile keeps a value unset when it is left out, so that an explicit zero, `false` or empty text survives.
- Profiles are resolved before the rules on placements are checked.
- `Scrapyard.xsd` is generated offline from the same descriptions and tested examples. The loader never reads it. It
  checks what the schema can't: resolved combinations, references, limits and the game's data. How it is made is in the
  [notes on content](notes/content.md#changing-the-format).
- **`SchemaVersion` stays 1 until the release.** The weight of a pool in a pool and the `Yaw` of a structure both
  changed what content means without raising it, as the mod isn't public and all content that exists is ours. That
  reason ends with the release. The attribute is there so that later versions can tell older content apart. The address
  of the schema on the web has the number too, as `v1`, so that older files keep theirs.

### 4.3 Conditions

Conditions say where something may appear: on which planets, and with or without an atmosphere. They can stand on a
theme, a slot and an entry of a pool. A cluster is placed only on terrain with gravity in any case.

**They are asked of the planet alone,** before a site exists: when the director picks a theme, and when the content of
the theme is rolled. So conditions on slots and entries can never depend on the place.

Conditions that need a position, such as height, biome or the distance from a point, would be a second stage. It isn't
built. Such a condition would be asked for each candidate as a check of the site ([§5.2](#52-choosing-a-site)), which
already gets the theme and the candidate. It could stand only on a theme.

## 5. Spawning

What players and admins see of this is in the wiki under [Where and when clusters
appear](../wiki/Clusters.md#where-and-when-clusters-appear). Every setting is described in the settings file. A tick is
1/60 s at full simulation speed.

### 5.1 Director loop

The director runs on the server, once every `RunIntervalTicks` of the engine's clock ([§5.4](#54-ended-cluster-memory)),
and evaluates at most `PlayersPerRun` players in a run. Each player is evaluated every `EvaluationIntervalTicks`. It
isn't started in a session whose saved cluster table could not be read ([§8](#8-cluster-records)), as what it placed
would be checked against clusters it doesn't know.

The defaults are the maintainer's, chosen with single player in mind, as admins of servers change theirs anyway.
Clusters come often, up to 15 within 15 km, but keep 2 km from bases and from each other. Two pairs of values are
checked at the start with a warning in the log:

- `AreaRadius` must be at least `MaxSpawnDistance`. Otherwise a cluster at the far side of the ring isn't counted for
  the player it was placed for.
- `HeadingLifeTicks`, when above 0, must be more than the ticks between two evaluations of a player. Otherwise no
  direction of travel is ever set. With 0 a direction counts only in the evaluation that set it.

**The record of a player.** The director keeps one for each identity the game gives a player:

- the travel point and its planet,
- whether the first attempt has been used, and whether an attempt is open,
- when the next evaluation is due, and until when no attempt is made,
- the direction of travel, with where and when it was last set,
- since when the player waits for a slot, and the number of their last job,
- how the last attempt ended, in words for the status.

The records are of the session and are never saved. Within a session none is dropped, so a relog is no free attempt.
After a restart every player is new. A cluster for each player at a restart is wanted, as it makes the world feel more
alive.

**An evaluation** goes through these steps and ends at the first that doesn't hold.

1. **Eligible.** The player is alive, within the gravity of a planet and not in a safe zone. Of several planets whose
   gravity reaches the player, theirs is the one whose average radius they are nearest to.
2. **The way is noted,** also for a player who gets no attempt.
3. **Nothing to wait for:** no job in flight, and the pauses after a failed attempt and after a landing are over.
4. **Travelled far enough, or an attempt is open.** The distance from the travel point is measured along the surface:
   the angle between the two places as seen from the centre of the planet, times its average radius. So height doesn't
   count. This is MES's rule. Whoever stays in one place or potters around a base causes no spawns.
5. **Not too high:** at most `MaxPlayerAltitude` above the ground below the player. Otherwise a long flight would leave
   clusters behind that nobody has seen, and fill the areas of those on the ground. MES has the same limit, at 6 km. It
   is no failed attempt: nothing is rolled and no pause begins. As the distance goes on counting, one attempt is waiting
   when the player comes down, however far they flew. Jobs under way go on.
6. **Room in the area.** Clusters are counted whose centre is within `AreaRadius`, straight through space, of the ground
   below the player. So one who flies high is counted where they would be on foot. If the limit is reached, the attempt
   has failed. This is found before the roll, so the roll is still to come at the next one. What counts is below.
7. **A free slot.** With `MaxSpawnsInFlight` jobs in flight the player waits. A job is in flight from the evaluation
   that makes it until its spawn has ended. Loot doesn't count, and neither do the jobs of `/sy theme`, `/sy structure`
   and `/sy repeat`, as they are rare.
8. **The chance roll,** once for each distance travelled and not once per evaluation. It keeps clusters from appearing
   like clockwork. The first attempt of a session and an attempt that is already open skip it.
9. **A placement job** is made for this place and direction, with a seed of its own.

**What counts in the area,** whoever placed it:

- A live cluster counts once, however many grids it has, as long as one of them counts.
- Whether [a player owns a block of it](../wiki/Clusters.md#how-long-clusters-stay) is asked again whenever the owners
  of a grid change, in the next tick. So a grid can count again while its cluster lives.
- A grid that **had an owner and has none left** stops counting for good. Such a hulk would otherwise hold the place of
  its cluster until somebody repairs and claims it. A grid that was never seen with an owner in this session is left
  alone, as in a world that was loaded with its ownership reset.
- Grids without blocks that can have an owner, such as fences, are ignored in a cluster that also has others. They can't
  be claimed, so they would keep a claimed cluster counting.
- A cluster of only such grids counts as long as one is tracked. Which kind a cluster is gets decided once, by the grids
  that came. So a farm whose buildings are gone doesn't start to count again because of its fences.
- The places of ended clusters count ([§5.4](#54-ended-cluster-memory)), so an area that was just cleaned up doesn't
  refill at once.
- A job in flight counts as one cluster, at first around its player and then at its reserved site. So two players close
  together can't both slip in under the limit.

**The travel point moves only when an attempt had an outcome.**

- *A cluster landed:* its anchor is in the world. The point moves to where the player is then, or to the last place on
  that planet that the director knows of them. A player who has died or left meanwhile isn't asked for a position that
  means nothing.
- *The chance said no.* That is a decision and not a failure.

A travel point on another planet [counts as far enough](../wiki/Clusters.md#where-and-when-clusters-appear), as distance
along the surface means nothing between two planets. So does having none.

**An attempt stays open until it has an outcome.** Once a player has passed the travel check and the roll, the attempt
is theirs until a cluster lands, wherever they go. The free first attempt is used up only when a cluster lands.

**A failed attempt** leaves the travel point where it is, and the player gets no further one until `RetryDelayTicks`
have passed. By then they have mostly moved on, so the candidates are other ground. So a player where nothing can be
placed costs one job for each delay and not one per evaluation, and doesn't lose the distance they travelled.

**Waiting for a slot** is no failed attempt. At a run that finds a slot free, the players who wait come first: the one
who has waited longest, of equal waits the one whose last job is the earlier, then the one the director saw first. So
sixteen players on one slot get a job in turn.

**The direction of travel.** The level part of the way becomes the new direction once it is at least `TravelSeen`
metres, so slow travel adds up over several evaluations and a player on foot gets one too. It lasts `HeadingLifeTicks`.
A change of planet clears it, and so does a gap that long between two notes: what the player did in between, such as
dying and coming back far away, is no way travelled.

**Switched off,** the director applies the landings that are due, cancels each job that hasn't begun to spawn with its
attempt left open, and lets a job that spawns finish. Every wait for a slot ends. Travel points and pauses stay.
Switched on again, it evaluates nobody at once.

**A cluster that was asked for.** `/sy spawn` is for tests and for filling a new world (`Director.Request`). It draws one
of the players who are eligible and whose area has room, and makes a job for them.

- It skips the distance travelled, the altitude, the chance, both pauses and the switch. The rest is the director's own:
  theme, site, checks, the limit of the area, and the one slot. So a request is refused while any job is in flight.
- A landing has an outcome like any other: the attempt is used, the travel point moves and the cooldown begins. A
  failure costs the player nothing, as they didn't ask for it: no `RetryDelayTicks`, and an open attempt stays open.
- The draws come from a random of the commands, so the director's own rolls stay as they would have been.
- It answers only when no cluster came (the maintainer's decision). Grids that are missing from one that stands are in
  the world log while debug is on, as for any cluster of the director.

**Errors.** What throws in the evaluation of one player or in one job is logged, and the rest goes on. A line of the
same kind is written again only after 3600 ticks and says how many were held back.

There is no global limit on grids. The limit per area is the only bound.

**An alternative for later: rolling per cell of terrain.** The surface would be divided into cells of a few kilometres.
A cell is rolled once when it first comes within the ring of a player, and again only when that record expires.

- *Gains:* a player who moves around one small area can't refill it each time the memory expires, odds mean exactly what
  the content says, and relogging can't reroll.
- *Not chosen at first,* as the roll with the limit per area is the behaviour of MES that has proven itself.
- It would replace steps 6 and 8.

### 5.2 Choosing a site

**One seed per job.** The server keeps one master generator for the session. Each job takes its seed from it, and the
chance rolls are drawn from it too. A job's generators are never shared with another job or thread. The engine uses
.NET's own generator and has none of its own.

- *The content* is rolled from a generator that starts with the seed, stirred first. .NET's generator depends on its
  seed in a straight line, so clusters from the seeds 1, 2 and 3 would look alike in places.
- *The first two draws are two more seeds.* Every plan of the content starts anew from the first, so a plan doesn't
  depend on how many candidates failed before it. The second is for the loot. **The plan repeats with its seed, the loot
  isn't promised to.** What goes into a block is the game's own roll without a seed, and the blocks to pick from aren't
  always the same.
- *The theme and the candidates* are drawn from a second generator, started from the same seed in another way. So a
  command that is given theme and site repeats the cluster from the seed alone.
- *What a seed stands for:* the same plan for the same mods in the same order, the same planet and exactly the same
  site. That is the site as it was given to the planner, and not the ground point below it that becomes the centre. The
  map is laid out from the given point, and a plan from the centre differs in the last digits. That is enough for a
  piece near a limit to stand or to drop out. So plan, log and record keep the site as given, to the last bit.
- A slot that an add-on appends to a theme leaves the pieces before it where they were. Any other change of content may
  change the whole cluster.

**A job runs over several ticks,** within the budget of a tick ([§11](#11-performance-budgets)). Nothing is decided by
the budget: the same seed, place, content and answers give the same theme, candidates and site however the work is
spread.

1. **Pick a theme** by weight among those that fit the planet, in the order of their keys, so that the same content
   gives the same pick.
2. **Roll the content once:** every pool, count and chance. That gives an upper bound for the radius from the distances
   of the slots, the footprints and the full length of any line. A candidate that fails doesn't roll again. A theme that
   can't be rolled on this planet is passed over. Then the founder of the faction is looked up. The job fails if
   `MinSpawnDistance` and the radius bound together are more than `MaxSpawnDistance`, as the cluster has no ring then.
3. **Draw a candidate** in a ring around the player, from `MinSpawnDistance` plus the radius bound to
   `MaxSpawnDistance`, along the surface.
   - *The direction* is the player's direction of travel turned by the sum of two even draws. Any direction can come,
     straight ahead is the most likely. Without a direction of travel all are equal.
   - *The distance* is even by area, so the ring isn't crowded near the player.
   - The candidate is taken to the ground before anything is checked. The ring is drawn at the average radius of the
     planet, which can be a kilometre or two under the ground, and the checks measure straight distances.
4. **Check the candidate** as a circle of the radius bound. The first check that refuses ends it:
   - `players`: no living player is nearer than `MinPlayerDistance`.
   - `clusters`: it overlaps no ended cluster and no site that another job has reserved, and keeps `MinGridClearance`
     from every live cluster.
   - `grids`: no grid has its box within `MinGridClearance`. It is the box along the world's axes around the whole grid,
     so a long grid that lies diagonally to them keeps more ground free than it covers. Projections and grids that are
     being removed don't count.
   - `safezones`: no enabled safe zone touches it.
   - `water`: with the water mod, the ground at its centre and at eight points on its edge is above the highest water of
     calm weather, waves and tide included. So a cluster keeps away from a shore by its own radius.

   A candidate that passes **reserves its site** and is planned in full ([§5.3](#53-planning-a-cluster)).
5. **Take the best of several sites.** A plan that leaves no piece out is taken at once. One with holes is kept, and the
   job goes on until `PlansPerJob` candidates had a plan. Then the one with the most pieces is taken. The pieces that
   stand are counted and not those that were dropped, as a dropped piece can have pieces of its own that were never
   tried. After `MaxCandidatesPerJob` the best plan so far counts, or the job ends without a spawn.
6. **The last check.** The reservation moves to the plan's own centre and reach, and every check is asked once more.
   `water` looks under the corners of each piece then, and no longer at the edge. A refusal fails the attempt, also when
   a less complete plan was made before. Then the plan goes to the spawn runner, and nothing is checked again.

**A reservation** refuses overlap only and not the clearance. Two jobs at once could come to stand closer than
`MinGridClearance`, since each passes its checks before the other's cluster exists. A kept plan isn't reserved either.
With one slot neither can happen. It has to be settled before `MaxSpawnsInFlight` can go above 1, so the settings accept
only 1.

**A check is one class** (`ISiteCheck`) with a name of one word for the log and one question, answered with the reason
for a refusal. The director asks its own two and then those of the game's side.

**What the terrain checks see** is the height map of the planet.

- *Not* what players have dug. That is accepted, as dug ground is mostly near grids of players, which the clearance
  avoids.
- *Not* the surface detail that most planets add on steep ground: from 30° on EarthLike, Mars, Alien, the Moon, Europa
  and Titan, from 40° on Pertam and from 8° on Triton. On EarthLike the real ground lies up to 0.12 m higher at 33° and
  up to 4.9 m from 36° on. Up to 30° it was within 2.3 cm. The default `MaxSlope` of 25° keeps pieces off such ground on
  most planets.

**Distances to a cluster** are measured to the nearest point of its circle, so a large cluster is no closer to a player
than a small one. `MaxSpawnDistance` and the count per area use the centre. The ring is measured along the surface, so a
player who flies high gets the same ring. The checks measure straight through space.

`MinSpawnDistance`, `MinPlayerDistance` and the discovery range of the signals ([§9](#9-signals)) are independent of
each other.

**Odds in rough terrain.** A theme that needs much even ground fails more often, so small themes come more often there
than their weights say. The director counts how often each theme was picked and how often it landed, so authors can see
it and adjust weights or limits.

### 5.3 Planning a cluster

The whole cluster is planned before anything spawns, so nothing ever needs to be undone. Where pieces lie in relation to
each other is worked out on a flat map laid on the ground at the site. Each piece then stands on the terrain of its own
spot.

1. **The anchor** stands at the site with a random heading, and up to eight headings are tried. The reason (the
   maintainer's decision): a long building fits a slope only when it is turned the right way, as `MaxHeightVariation`
   counts over its whole footprint. One of 40 × 10 m with 2 m of variation stands on a 5° slope only with its long side
   within 20° of level. That is about one heading in five, so eight tries find 86 of 100 such sites good. The first look
   is cheap: the corners and the centre of the footprint, and only then all samples.
2. **Slots depth-first,** in the order written. As soon as a structure stands, its own slots are placed. First come
   those of the anchor, then those of the theme one by one. So what is fixed to a structure is in place before anything
   is scattered around it. A line is the exception: all its pieces are placed first and then their slots, so that what
   belongs to one panel doesn't take the place of the next.
   - *Scatter:* eight tries, each with a new point, direction, gap and heading. The gap is met to within 2 cm. The first
     try that keeps its spacing, passes the ground checks and finds places for its own required slots is taken.
   - *Pinned:* the position comes from the frame of the parent, without a check of the terrain.
   - *Pinned to the ground:* the position on the map and the heading come from the parent. It gets the ground checks of
     a scattered piece, with one try. It keeps no spacing from any piece: it may overlap its parent and only must not
     overlap the others.
   - *Line:* from the pivot of the last piece by its extent in the direction, the gap, and the extent of the next one
     back to its own pivot.
3. **Ground checks** for each piece that stands on terrain: height variation, slope, and the small grids of a static
   piece. Those are checked with samples of their own, wherever they are, also outside a narrowed footprint. As a static
   piece is sunk, this is what limits such structures on slopes. The small grids of a *dynamic* piece outside a narrowed
   footprint aren't checked. Where the terrain can't be read, the piece fails. A static piece needs no check that it
   reaches the ground, as it always does.
4. **The result** is the list of pieces in the order they were placed, each with its structure, slot, parent and world
   matrix. With it come the seeds, the site as given, the centre and the radius. The radius is the distance to the
   farthest corner of any piece and not the upper bound of the search.
5. **What was left out:** the plan lists each piece that found no place with the reason at its last spot. The pieces
   that would have hung on it were never tried and aren't listed. Only the number is shown to an admin (`3 left out`).
   The reasons are read by the tests. A site that is refused gives its reason in the answer to a command.

### 5.4 Ended-cluster memory

When a cluster ends, a small entry of its centre, radius and time stays in the world's save. What ends a cluster is in
the wiki under [How long clusters stay](../wiki/Clusters.md#how-long-clusters-stay).

- It keeps a new cluster off the place of one that was just removed.
- It counts toward the limit of the area, so a claimed or cleaned-up area doesn't refill at once.

This is the rule against farming: leaving and coming back doesn't reroll an area until the memory has expired, and
staying put causes no spawns at all.

- **Ending is final.** Whatever happens to the grids that are left, the cluster never becomes live again, and nothing
  finds them any more. The entry keeps no seed and no theme.
- **A cluster can't end while it is being placed.** Otherwise an anchor without blocks that can be owned would end a
  cluster whose other pieces are still to come.
- **The time counts from the end** and not from the spawn. Otherwise a cluster that lived long would vanish with nothing
  left behind. It is `Tracking.EndedClusterMemoryTicks`, ten minutes by default. The maintainer took it down from an
  hour.
- **Time is the engine's own clock:** a count of its updates, saved with the table. So a server that was off overnight,
  or that pauses while empty, lets nothing expire. The wall clock and the clocks of the game aren't used: the play time
  starts at 0 in every session, and the world time is set back by the admin's slider for the time of day. The game's own
  spawners count updates too.

## 6. Spawn pipeline

### 6.1 Creating grids

**The unit of work is one piece and not one grid.** Half of the prefabs hold more than one grid, a rail bridge up to 18.
All grids of a piece are added to the world together, so rotors, pistons and wheels don't fall or jolt before they
attach.

**The game's own prefab spawner creates the grids** (`SpawnPrefab`). It works on a background thread of its own and adds
all grids in one tick, which leaves the game thread nothing but the adding. Of the two other ways a mod has, one holds
the game thread for the whole creation, and the other never answers in an offline world ([notes](notes/grids.md)).

That spawner takes a prefab by its name. So the engine ships **30 empty placeholder prefabs,** as MES does: the edited
copies of a piece are put into a free one, the game spawns that, and it is emptied again. The definition of a content
prefab is never edited, so two structures can share one with different processing, and whoever else spawns it gets it as
its file has it. A piece that finds no placeholder free waits.

For each piece:

1. **Copy** the grids of the prefab with their relative positions.
2. **Process** the copies ([§6.2](#62-prefab-processing)).
3. **Reset** what the file carries over from the world it was saved in: velocities, a jump countdown, the entity name,
   flags for respawn ships and for grids the game spawned for an NPC, immunity, switched-off block damage, pilots in
   seats, and landing gear locked to something that isn't there. The flag for an NPC would start the game's timer that
   removes such grids.
4. **Static grids** keep the flags of the prefab, set so that a part a player cuts off falls down while the rest stays
   put.
5. **Spawn** at the planned matrix, owned by the founder of the faction. The blocks have no builder. A builder would
   charge them to the block budget that all NPCs of the world share, and leave none for the game's own cargo ships and
   encounters.
6. **Check** what came. If there are fewer grids than the piece has, the game failed on one: the others are removed and
   the piece has failed. Otherwise the record learns the ids of the grids in the same tick.

Steps 1 to 4 are pure data work and run in the background. Nothing is written into a grid ([§8](#8-cluster-records)).

**Order.** The anchor comes first and alone, so an anchor that fails leaves nothing behind. Every other piece is started
once the piece it hangs on is in the world, so a pinned piece is never dropped onto nothing.

**A dynamic parent is held until its pinned pieces are in.** It would settle, slide or roll before they come, and they
would arrive where it no longer is. Each of its grids is put back where it came, at rest, in every tick, until the last
pinned piece is in the world or has failed.

**A dynamic piece on the terrain is held until it has ground.** The planet builds collision only around dynamic grids,
so out at spawn distance there may be none yet, and the piece would sink in. Adding the static pieces first doesn't
help, and asking the planet for the collision (`PrefetchShapeOnRay`) works only after its first sector of the session.
The hold needs neither. It lasts 2 to 13 ticks ([notes](notes/grids.md#how-the-planet-makes-it)).

**Failures.** A piece that fails is left out with every piece that hangs on it, and the cluster keeps the rest. One that
isn't in the world after `Spawn.PieceTimeoutTicks` has failed too, and the wait for a placeholder counts.

**The budget counts blocks and not pieces,** `Spawn.BlocksPerTick`. Small pieces share a tick, and nothing is started in
a tick after a huge one. It counts what is started. The game adds the grids of a piece some ticks later, always
together.

**Loading prefabs.** The game reads a prefab's file when it is first used, and then keeps it.

- At the load of the session, behind the loading screen, the engine reads every referenced prefab once, measures it and
  frees it again. The measures describe the prefab as it will spawn: after processing, and before any parts come loose.
  Only the block that gives the facing is read before.
- A block counts as one that can have an owner when it is built with a Computer. The few that can only be owned through
  their model aren't counted.
- At a spawn the prefab is read again in the background and freed after its copy. That is cheap, as the game keeps a
  binary copy of each file.
- **One loader owns the prefabs** and counts who uses each file. So two pieces from the same prefab, or two jobs at
  once, can't free it under each other. It frees only what it made the game load.

What this gains is in the [notes](notes/grids.md#what-loading-costs).

**Trees.** A dynamic piece set on a tree is thrown and loses blocks, so the engine clears the trees where the pieces of
a cluster stand. What an author and an admin see of it is in the wiki
([author](../wiki/Structures.md#what-happens-when-a-grid-appears), [admin](../wiki/Clusters.md#trees-at-a-cluster)).

- *Which:* trees with their foot in the box of one of a piece's grids, seen from above in its own frame, or within 2.5 m
  of it, and up to 10 m below or above it.
- *When:* from the start of the job until 600 updates after its end, once in each sector of the surface that is loaded
  with its collision. A dynamic piece loads its own ground some updates after it comes, and that mostly covers the
  buildings of its cluster too.
- **Only where the ground is loaded** (the maintainer's decision). The engine loads none for it. That would need a
  short-lived dynamic object at every building, which wasn't tried.
- **A player who has the ground already keeps seeing the tree** until they join again. Clearing it on their client would
  need a message of its own for few cases: the director spawns 2.5 km from every player, so it is mostly a command with
  `here`.
- Bushes have no collision and stay. So do boulders, as no way that was tried lasts.

### 6.2 Prefab processing

Rules in the content remove blocks or empty inventories ([Processing rules](../wiki/Processing-rules.md)). They are
applied to the copies before creation, so no player ever sees what they take away.

**Parts that nothing holds.** A grid that is made from builders isn't checked for parts that don't hang together. So
after creating a grid that lost blocks, the engine makes the game do that check (`DetectDisconnectsAfterFrame`). The
largest part stays the grid, and every other part becomes one of its own, or is deleted when it can have no physics. The
old content relied on this: blocks named `DeleteThisBlock` held parts together until a player came near.

- A part of a static grid that is not at the ground turns dynamic and falls, unless the game's setting for unsupported
  stations is on. The game asks for any ground in the boxes of the blocks, grown by 0.12 m. In a test a part stayed
  static up to 1 m above the ground and fell from 1.5 m.
- A part is a grid that the engine didn't ask for, so it isn't held for ground. The engine adds it to its piece in the
  record ([§8](#8-cluster-records)).

**Emptying** takes the items out of every inventory of a block, also the older fields that some block types still read.
It leaves the settings of the block, the gas in a tank, what is built into a block, and the rounds loaded in a gun. A
cleared reactor has no fuel, so an author who wants a structure to run leaves it out of the rule.

Room for later: damage or unfinished blocks, colour and skin, removing a random share of blocks, switching blocks off.

### 6.3 Faction

The content mod ships its faction as a vanilla definition, and the game creates it at each load if none has its tag. How
it is written is in [Ship a faction for your clusters](../wiki/Start-a-content-mod.md#ship-a-faction-for-your-clusters).

- **The engine never creates a faction.** The game's call for it cuts a tag to 4 characters, so `SCRAP` would become
  `SCRA`. With the definition there is nothing left to do.
- Before the first tick the engine checks the `Owner` of every theme. A theme whose faction doesn't exist, has no
  founder or has a **player** as its founder is disabled with an error, so nothing spawns as grids without an owner or
  as a player's. The director and the commands check it again at the spawn.
- The grids belong to the founder, the NPC identity that the game creates from the name in the definition.

## 7. After spawning

1. **Tracking.** In the tick the grids of a piece come, they are added to the record of their cluster by their entity
   ids. The anchor's grids open it.
2. **Loot** begins when the spawn job has ended and `Tracking.OwnSplitFrames` plus one tick have passed. In that time
   the parts that came loose are sorted into the record. The pieces are taken in the order of the plan.
   - For each rule the engine picks blocks of the structure at random and fills them as the game fills its own
     containers.
   - Filling has a budget of its own per tick, so a large cluster is spread over some ticks.
   - **The inventory of a player is never filled.** Before every block the engine looks again: the record is live, the
     grid is still in it under that piece, and no player owns a block of it. A block is found by its grid, its place in
     it and its own id. One that is gone, replaced, moved by a split or on a claimed grid is left alone.
   - A fill to which the game added nothing is no error. The block gets no datapad.
   - Which datapads were used is kept per cluster, so none comes twice in one.
   - Nothing of loot is saved, and nothing is continued after a load.
3. **Dynamic grids** may settle, slide or roll on uneven ground. That is accepted: on a bad slope it adds to immersion.
4. **No spawn protection** (the maintainer's decision). Grids are created with block damage on. Protection was meant to
   keep a vehicle from breaking while it settles.
   - *The game offers no clean way.* A grid created with block damage off never takes collision damage again in that
     session. One that is switched off right after the add breaks again once it is switched back, but in one tested case
     not at once.
   - *It isn't needed.* What breaks a piece is content: ground that its limits would have refused, a pin inside the
     blocks of its parent, or a tree, and those are cleared. Protection would hide that from an author and leave the
     piece in something it breaks on later. Of 7735 pieces of the converted content 8 lost blocks that it might have
     saved, all of them wrecks.

## 8. Cluster records

Removal is external ([§2](#2-goals-non-goals-anti-goals)). The cleanup is adapted to this design and not the other way
round.

**The engine keeps a table of its clusters.** With it the engine counts clusters per area, keeps new ones off the ground
of ended ones, and repeats one on command. A record lists its grids by their entity ids, as the game's own spawners keep
theirs.

**Why there is no marker on the grids.** A marker in the mod storage of a grid is copied with the grid, so a pasted copy
would count as the engine's. A part that splits off gets no mod storage, and storage is saved only for keys that a
definition file registers. A list of ids needs none of this. What a marker would give, that something outside the engine
can tell a Scrapyard grid by the grid, is left to the faction that owns it ([§13](#13-extension-points)).

**A record** holds:

- the id of the cluster, which is never given twice in a world,
- its theme, or none for a structure that was spawned alone, and the structure of the anchor,
- the seed and the site as given, which together repeat it,
- its centre and radius, and the tick its anchor arrived,
- whether it is made only of grids that nobody can own,
- whether a player has discovered it ([§9](#9-signals)),
- for each of its grids in the world: the entity id, the number of its piece in the plan, its index in the prefab, the
  structure, and whether it has a block that can have an owner. Whether a player owns one isn't saved, as the world says
  it again at the load.

**How a record follows its grids.**

- The record is opened in the tick the anchor's grids arrive. From then on the cluster is live. A job whose anchor fails
  leaves no record. A job that is cancelled before one of its steps has seen the anchor closes the anchor's grids, and
  the record goes without an ended entry: the cluster was never there.
- Once the job has ended, however it ended, the cluster ends as soon as no grid of it counts. That is decided in the
  update of the engine and never inside an event of the game. So a close, a split and a change of owners between two
  updates are taken together, and the owners of the other grids are asked anew before the decision. A grid that a player
  gave back just before another one closed therefore counts.
- A grid that is removed drops out. One that is merged into another is removed by the game and drops out the same way.
  The grid it merged into is asked for its owners again.
- When a grid's owners change, it is asked in the next tick whether a player owns a block of it. A new grid is asked in
  the tick it came.
- A pasted copy is a new entity and in no record.

**A split ends the tracking** of the grid and of its new part, as a grid that splits was hit hard by a player. A piece
that breaks while it settles ends its tracking the same way. The exception are parts that come loose because processing
removed what held them. A split of a grid that spawned with fewer blocks than its prefab has, within
`Tracking.OwnSplitFrames` of its arrival, adds the part to the same piece. Both are then asked anew whether they have a
block that can have an owner, as the measure of the prefab describes the grid before.

**Saved with the world.** The table is one text in a world variable, `Scrapyard.Table`, with the engine's clock and the
next id. It is set only when the world itself saves.

- The game keeps the variables in the save file of the world. So the table is in every save and in its backups, and goes
  along with Save As. After a crash it fits the grids, as both are from the same save.
- *Not a file in world storage:* the engine writes such a file whenever it likes, and it lies in a folder named after
  the session, outside the world, in no backup and not taken along by Save As.
- The text has one line for the clock and for each record, grid and ended entry. The engine reads and writes only
  version `scrapyard-table|2` and refuses any other.
- If writing it fails, the error is logged and the save goes on with the table of the save before.
- The game keeps world variables for the whole process and hands them to the next world that has none of its own. So the
  engine takes its variables out when the session ends.

**At the load,** once the saved grids are in the world, grids that are gone are dropped from their records, the others
are asked for their owners, and every cluster is looked at for its end. Nothing is being placed after a load, as a job
doesn't outlive its session. Then the engine listens to every grid that is left. It never scans the entities of the
world. It asks for each saved grid by its id.

**A table that can't be read** is logged with its length and its first 200 characters.

- The table starts empty. The grids stay in the world without tracking, and the director and the selections of the
  authoring tool stay off for the session. They start again after a save and a reload.
- The original text is kept in `Scrapyard.Table.Unread`. Later loads leave that copy alone and never restore it by
  themselves.
- A `Scrapyard.Table` that isn't text at all is logged as an error with its type and isn't kept.

**A save in the middle of a spawn** keeps what exists, and nothing is finished later. The record exists from the tick
the anchor arrived, so a save holds every cluster that has a grid. Pieces that weren't in the world yet don't come after
a reload, even a required one, and loot isn't continued. The window is a few ticks, and a half-built ruin is acceptable
here.

## 9. Signals

A signal is a marker on the HUD for a cluster that nobody has visited. What a player sees and what removes a marker is
in the wiki under [Signals](../wiki/Signals.md), and what a theme can say about it under [The marker of a
theme](../wiki/Themes.md#the-marker-of-a-theme).

**The model**

- A signal is a position, a label and a colour. It needs no grid, beacon or timer block, and has no time limit.
- **It is no GPS entry.** The engine never writes to a player's GPS list.
- **Discovery is one flag in the record of the cluster** and removes the signal for everyone and for good. It is kept
  from the arrival of the anchor, also while signals are off. So turning signals on later shows only what nobody has
  visited.
- The record doesn't say whether a signal is on. That depends on the world and the theme as they are now.
- The server decides positions and discovery alone. It checks the connected players every 120 ticks by the position of
  their character. A remote camera can look at a site without discovering it, and shows only markers that were delivered
  to the character. A visit entirely between two checks is missed. That interval is fixed in the code.
- A cluster shows no marker while it is still being placed. A structure that was spawned alone, and a cluster whose
  theme is gone, never show one.

**Delivery** runs over a message channel of its own, 21338. Commands use 21337, and 21341 carries reports, measuring and
the authoring tool. How the messages look is in the notes under [The protocol of the
signals](notes/signals.md#the-protocol-of-the-signals).

- **A client registers** with a new GUID and renews it every 30 seconds, also while signals are off. The registration
  serves more than the signals: the server needs it to answer a remote client on the channel for reports and measuring.
- Every reply to a remote client must come with `fromServer` set and the client's current GUID, as forwarded messages
  can carry the flag too. A player who is missing from the game's list for a moment isn't disconnected by that.
- **A change of the switch takes a new revision.** The client then drops all older markers, partial sets and sequence
  numbers. So turning signals off clears the display at once, and nothing that was on its way can bring a marker back.
- **What is sent:** the whole set of a player, at most once per sample. It has the centres within twice the visible
  range of the character, and the client itself checks the visible range. So a marker appears in time while the player
  travels. The client replaces its set only when the new one is complete.
- A set that would need more than 64 messages isn't sent at all. The client hides its markers until a set fits again, so
  it never shows a part as if it were all.
- A send that fails is tried again at the next sample with the data of then.
- In single player and on a local host the same code runs with server and client in one process.

**Drawing.** The client draws each frame with the ModAPI for the screen, on the layer `BelowHud`, so the terminal and
the pause menu lie above the markers. No plugin is needed on the client. All markers share one clock that starts with
the first marker that is really drawn. A hidden HUD, or a set out of range, doesn't use up the first pulse. The figures
are in the notes under [The markers on the client](notes/signals.md#the-markers-on-the-client).

**Only the admin sets** the switch, the ranges and the timers, for all themes alike.

## 10. Configuration and admin

How an admin uses all this is in the [wiki](../wiki/Home.md). Here are the decisions behind it.

### 10.1 Settings

- **The settings belong to the world and not to the content.** They are in `ScrapyardSettings.xml` in the world storage
  of the game. An admin's value wins over the built-in default whatever the list of mods and their order is. Content
  authors control only the signal fields of their themes.
- **One catalogue in the code** (`SettingsCatalogue`) describes every setting: name, unit, limits, default, effect, and
  when a change takes effect. The file, the chat and the reports all take their text from it.
- The file holds an example of each setting inside a comment. So a new default of a later version reaches a world whose
  admin never touched that setting.
- Independent values that are valid are kept when others are wrong. Two pairs limit each other and fall back together.
- **A change in chat edits the file and keeps everything else in it,** with comments. An error anywhere in the file
  blocks every edit until the admin has corrected it. So does a change that somebody made to the file while the world
  ran.
- **Only a write that was certainly cut off is restored.** A write keeps the old text in `.bak` and the new one in
  `.pending` until the main file is verified. At the start a complete main file always wins. The old text is put back
  only if both side files are valid and the main one is an exact beginning of one of them. Everything else is left to
  the admin, as the engine can't tell damage from an edit.
- **Most settings count from the next load.** Some checks take their value when they are made, and the rules must not
  change in the middle of a job, a split or a loot fill. A setting may count sooner only where every user of it changes
  at the same moment. The three switches for director, signals and debug count at once, and the ranges and timers of the
  signals at the next scan.
- **Nothing is reloaded.** There is no command for it and nothing watches the file (the maintainer's decision). There is
  no command either that writes over a file changed by hand.
- The file has no id of the world in it, so that an admin can copy it to another save as it is.
- **Save As in the game takes the settings along** and replaces those of a world that is overwritten, as the whole of
  that world is replaced. The copy keeps the name of its folder, without a `:`, as a load finds the settings by the name
  (both the maintainer's decision). The settings are not also kept in the saved world, which would cover backups and
  Save As in the Load Game menu: then removing the file would no longer give the defaults.
- **Game setup.** Four settings of the game matter ([Set up the world](../wiki/Install-and-set-up.md#set-up-the-world)).
  The engine warns at the load and changes none of them, as they belong to the admin.

### 10.2 Commands

- **The server checks the rights before it decodes a request.** Only the whole first word `/sy` takes a line out of the
  ordinary chat. Someone without rights gets one refusal per session and then no answer.
- Only the sender sees an answer. Every accepted command that places or changes something is written to the logs with
  the id of its sender. Reports to the clipboard, Measure, Ground and Loot leave no such line.
- **One command catalogue** in the code gives the parser its names and the help its text. A new form is added there with
  its description, its effect and a tested example.
- Errors quote at most 40 characters of a bad word.
- An answer has at most 1983 bytes for each message, so that it fits into one packet of 2000 with its ticket. Whole rows
  are kept together, and only a single row that is too long loses its end. A command that is itself longer gets no
  answer.
- **A failure starts with `ERROR` and a caution with `WARNING`.** A notice on the screen points to the chat for about
  three seconds, and the latest replaces the one before.
- **The first answer to a spawn at a place has everything that repeats it:** the full id, the seed and the site with all
  digits. `/sy repeat` takes the same from the record of a live cluster. The loot is rolled anew
  ([§5.2](#52-choosing-a-site)). An ended cluster has no seed any more and can't be repeated by its id.
- A spawn at a place has no theme's rules around it: no distance to players, no limit of the area, no chance. It counts
  in the area like any other cluster. `/sy spawn` goes through the director instead ([§5.1](#51-director-loop)).
- The distance to a cluster comes with one of eight directions. The game names neither pole north. The engine follows
  the mod HUD Compass, which players use: north is towards the pole at −Y.

### 10.3 Reports

Long texts go into the clipboard, as a chat message holds little. They are private and made by the server.

- A report has at most 240 KiB and is refused as a whole above that.
- Only the latest request to copy can write to the clipboard, across reports and measurements. The game doesn't say
  whether a copy worked, so the message asks to paste and look.
- `/sy show` prints the final values of an item and where each came from. Without that, a chain of item, profile and
  defaults can't be followed from outside.
- An admin who joins a world with errors in its content or settings gets one private hint. Warnings alone stay silent.

### 10.4 Authoring tool

The tool and the commands `/sy measure`, `/sy ground` and `/sy loot` share one service on the server. How it is used is
in the wiki under [Measure a build](../wiki/Measure-a-build.md), and how it works in the [notes on
authoring](notes/authoring.md). The decisions:

- **Holding the tool gives no rights.** It is hidden from the menu of others, and the server checks each use.
- **The author always picks the parent.** The tool never proposes one (the maintainer's decision), as a crate on a truck
  in a hangar can belong to either. The reason is in the notes under [Who owns a selected
  parent](notes/authoring.md#who-owns-a-selected-parent).
- **A suggested definition is never applied by itself** (the maintainer's decision). Shift + left-click repeats the pick
  with it, and only on the same build. The name of a grid is a hint and no proof.
- **The nearest hit counts.** The tool never looks past something closer. All grids that are joined by rotors, pistons,
  hinges or wheels are one piece. Connectors and landing gear don't join, so a car parked in a hangar is a piece of its
  own.
- **The placement is chosen by what carries the child.** A child with a static grid always goes to the ground. For a
  dynamic one the server looks at up to 24 positions with at most 72 casts, a budget that the maintainer set. If grid
  and terrain can't be told apart for sure, the author chooses. When a contact counts is in the
  [notes](notes/authoring.md#when-a-contact-counts).
- **A piece that the engine still tracks is measured with its own definition,** as the record names its structure and
  the index of each grid. Everything else is measured as it stands.
- A ground measurement describes a new layout: the height of the box is taken out before the point is projected to the
  map.
- **Some builds give values and no pin:** a building whose prefab has a static grid and further groups that nothing
  joins to it. The groups go back to their place in the prefab at a spawn, even if the author has driven them away. The
  prefab has to be split into structures first.
- A tracked piece is read as the piece as built, since its record doesn't say which pose it drew. Where a pose turns it,
  the tool warns and still copies.
- **A copied pin is shortened only if it stays the same:** within 1 mm for each component of the offset and 0.005° of
  rotation. The client reads the short text back with the reader and the planner of the engine. If a check fails, the
  full text is copied. Measurements and messages keep all digits.
- **A fixed pin that is tilted by at most 1° is copied level, with a `Yaw`.** A parked vehicle is never quite level, and
  the author wants the heading, which can also be made a list of several. The panel says how much tilt was left out.
- **Ground works out each step on the client,** from a fit of the terrain that the server sends once. If that doesn't
  fit into one message, the server answers each step. A copy is always a fresh calculation on the server, and it is
  written only if it agrees with the preview on show. In the trial every step was at least a full update faster than one
  that asks the server, and the server made 75 % fewer queries of the terrain. But single looks and copies missed the
  limits that were set before the trial, so by its rules the server should have answered each step. The maintainer chose
  the client all the same and took the risk on purpose. The client never samples the terrain itself. That was no faster
  either, and it would have to trust that the height map of the client equals the server's.
- An offset that changes nothing gives a warning and is still copied, as it can matter on other ground (the maintainer's
  decision).
- **The preview of loot** compares every rule with the same blocks and counts each block once per rule. It rolls nothing
  and reads no items. The wheel offers every set of rules also on a spawned piece, and the click uses the piece's own
  without a word about it (the maintainer's decision).

### 10.5 Logs

The game's log has the start, warnings, errors and commands. The engine keeps a world log of its own in the world
storage, for this load and the one before.

- **Everything that is routine goes to the world log only, and only with debug on.** That is what the director, the
  spawns, the loot and the signals write while all is well. Errors and warnings always go to both.
- Of the 4 MiB of a file the last 512 KiB are kept for errors.
- A failure of the log never stops the engine. It is told once in the game's log. The saved choice of debug stays.
- If a file can't be read, or it isn't clear which is the older one, none is overwritten and no world log is written.

## 11. Performance budgets

| Item | Budget by default |
| --- | --- |
| Director run | every 60 ticks, at most 4 players |
| Work on sites and plans | 500 samples per tick, one budget for the director's jobs and the plans of commands. The director comes first |
| Placement jobs in flight | 1 on the whole server, `/sy spawn` included. Those of the other commands aren't counted |
| Creating grids | 1000 blocks started per tick over all jobs, the grids of a piece always together |
| Queries for grids | one sphere per candidate, and one more with the plan |
| Clusters | a limit per area and no global one |
| Reading prefabs | once at the load of the session, then in the background at each spawn |
| Filling loot | 25 units per tick over all clusters. A unit is a piece begun, a block that was picked, or a cluster taken out because its record is gone |
| Discovery of signals | every 120 ticks, one distance for each pair of a living player and an undiscovered cluster |
| Delivery of signals | in the same sample, up to 64 messages of 4096 bytes for a player. An unchanged set is sent again after 1800 ticks |

The engine runs nothing per grid and tick once a cluster stands. Only at the spawn are dynamic pieces held for their
ground and for what is pinned on them, and trees are looked for until 600 updates after it. The grids themselves cost
what any grid costs. Every dynamic grid keeps the physics of the planet active around it for as long as it exists, so
the number of dynamic pieces matters more than that of static ones. Work in the background is allowed only for pure
data, never for anything that touches the live game.

**Why samples.** They are simple to count, and no job is decided by them. The limit is soft: a step tries one spot at
least and stops after the first that reaches the budget. A spot without a sample counts as one. A candidate costs 1, a
plan its spots, and an evaluation the one sample for its count of the area. What the director used is taken from what
the plans of commands get in that tick.

**What planning costs,** measured on the test server with the example content on EarthLike, the planner alone:

| Job | Samples | Time |
| --- | --- | --- |
| Farm, planned (3 jobs) | 87 to 179 | 0.14 to 0.34 ms |
| Works, planned (3 jobs) | 426 to 1569 | 0.15 to 0.65 ms |
| Paddock, planned (3 jobs) | 119 to 145 | 0.08 to 0.12 ms |
| Any theme, anchor refused at all 8 headings | 49 | 0.02 to 0.03 ms |
| Rolling the content | | 0.003 to 0.010 ms |

- A sample alone costs 0.11 µs. Most of the time is the search on the map. All in, a sample stood for 0.35 to 2.3 µs, so
  500 are 0.2 to 1.2 ms.
- A candidate that is refused is cheap. The expensive job is the one that plans.
- The converted content takes 0.38 ms for a job with one plan, and 1031 samples since four sites are compared
  ([notes](notes/planning.md#finding-a-site)).
- Content can make a job far more expensive. Required scatter slots inside each other multiply their tries. A made-up
  job with three levels on ridged ground took 94,681 samples, against 2,665 at most without nesting. That is 190 ticks.
  Its time in the game wasn't measured.

**What the director costs,** measured with the settings as shipped, the example content on EarthLike, an empty server
and made-up players:

- **A job** lasted 6 to 29 ticks when it spawned and 10 when it found no site, and up to 51 at the first use of a theme.
  The spawn alone took 4 to 23 of them, up to 48 at a first use. With a run every 60 ticks a job held the one slot for
  19 to 38 % of the time. So more than one slot isn't needed.
- **Finding a site:** of 100 places over the planet 90 found one, after 1 to 90 candidates, 9 in the median. The other
  10 failed for the ground at all 96. With 24 candidates 71 found one. What the converted content needs is in the
  [notes](notes/planning.md#finding-a-site).
- **Game thread:** an update that stepped a job took 0.28 to 1.45 ms with 24 candidates in 30 runs, 0.33 in the median,
  and 0.32 to 0.61 ms with 96 in four runs. So 96 don't cost more for each update, a job takes more of them. Single
  updates took 5 to 22 ms with either limit, which isn't explained. An update that only evaluated players took 0.01 to
  0.05 ms. The first step of a session took 50 to 121 ms, the first use of the code. About a third of the time was the
  terrain. Reading real players isn't in these figures.
- **The first grid** came 2 to 7 ticks after the plan was handed over, up to 19 at a first use.

**Sync distance.** A high one is wanted, so that players see clusters from far away. A cluster that spawns inside it
appears over a few ticks. At 2.5 km or more nobody sees that. The engine doesn't check it.

## 12. Not built

- **Clusters in the water.** Today the director keeps every cluster on dry land ([§5.2](#52-choosing-a-site)). This
  would offer what MES offers for its planetary installations. When the water mod is loaded, a theme says where it may
  stand, in any combination of three. With more than one, a site that fits any of them passes:
  - *On land,* the default: the site isn't under water.
  - *On the surface:* the pieces are placed at the height of the water. The material and the slope of the ground don't
    matter there.
  - *Under water:* on the sea floor, with the usual checks of the ground.
  - *Depth,* a smallest and a largest, for the surface and the sea floor alike. It is checked at every sample below the
    footprint and not at the centre alone.
  - *Coverage,* a smallest and a largest share of water in the area. MES samples it at 12 distances 1 km apart in
    several directions around the player. A theme that can only stand on or in water also needs some near: MES asks for
    a share of at least 0.1.
  - *Static or not:* MES makes every installation on land or the sea floor static and leaves one on the surface dynamic,
    so that it floats. Here that is up to the prefab. What a floating piece needs is decided when it is built, and so
    are the names in the content.
  - In MES the names are `InstallationSpawnsOnDryLand` (on by default), `InstallationSpawnsOnWaterSurface`,
    `InstallationSpawnsUnderwater`, `MinWaterDepth`, `MaxWaterDepth`, `MinWaterCoverage` and `MaxWaterCoverage`
    (`Spawning/Profiles/SpawnConditionsProfile.cs`, used in `Spawning/PathPlacements.cs` and
    `Spawning/SpawnConditions.cs`). `CanSpawnUnderwater` and `MustSpawnUnderwater` there are for ships and creatures.
    What the API of the water mod does and how the mod keeps its water is in the [notes on water](notes/water.md).
- **Loading the ground under a building that spawns alone,** and clearing a tree on a client that already has the ground
  ([§6.1](#61-creating-grids)).
- **Loading content anew within a session.** It would have to account for running jobs, queued loot, live clusters and
  the choice of signals.
- **Conditions that need a place** ([§4.3](#43-conditions)).
- **Cleaning up inside the engine** ([§13](#13-extension-points)).

## 13. Extension points

- **Conditions** are typed classes in a registry. A second stage would be asked at the site ([§4.3](#43-conditions)).
- **Site checks:** one class for each reason ([§5.2](#52-choosing-a-site)). A new one is added to the list and changes
  nothing else. Its name appears in the line of the job.
- **Placements:** each is its own element in a slot, so a new one changes neither slots nor profiles. Examples are a
  line that curves or follows a contour, or "on top of the parent".
- **Prefab processors:** more kinds of rules ([§6.2](#62-prefab-processing)).
- **Steps after the spawn:** tracking, loot and signals now. Events, beacons or encounters could follow.
- **Cleanup.** An external cleanup can't tell a Scrapyard grid by anything on it. It goes by the faction that owns it.
  `Scrapyard.Table` names the grids of every live cluster, but only as of the last save, and in the engine's own format.
  A live answer needs a public API. The table treats a cluster as a unit, so the engine could clean up itself later
  without a change of the content.
- **Sources of spawns.** The director is one, commands are another. A request can name a theme and its own range, and
  site choice, planning and pipeline take it from anywhere.
- **A public API for other mods,** over mod messages, designed for real users: spawn a theme at a place, list clusters,
  be told when one spawns or ends. It isn't built for the tests. When it exists, a few tests use it the way another mod
  would.

## 14. Project structure and testing

**Four mods,** each in its own folder under `mods/`:

- **The core** is the engine, without content and test code.
- **The example** has a few real prefabs of Scrapyard and content files that use the main features: both ways to find
  "up", pinned pieces on pinned pieces, lines in a ring and at an offset, and pieces with rotors and wheels, static and
  dynamic. It names a prefab of the base game too, as an upright build without a cockpit.
- **The example add-on** extends content of the example, so that what one mod may do to another's is tested with real
  files.
- **The testing mod** is the core's source with tests, compiled as one mod.

`tests/probes` has small mods that answered single questions about the game. Each runs in a world of its own. Project
files, unit tests and tools lie outside the mod folders, so that only what the game should see is in them.

**The testing mod is the core plus tests.** The game compiles all scripts of a mod into one assembly, and mods can't
call each other's code. So its script folder holds a link to the core's scripts and a folder of tests, and a test world
loads it in place of the core. The tests call the engine directly, and the core needs no interface for them. For this
the core never depends on the name of its own mod or folder.

**Built to be tested.** The core is split so that most of it runs without the game:

- `Engine` is pure logic: reading and checking content, rolling, geometry, the rule of travel, counting, the life of
  clusters, choosing loot. It reaches the game only through small interfaces for terrain, time and prefab data.
- `Game` is a thin layer behind those interfaces, with what only the game can do.
- `Vendor` has the API files of other mods, unchanged.

**Layers of tests.**

1. *Outside the game:* unit tests compile the same source files and run them against made-up terrain with fixed seeds.
   They are the bulk and run at every change. A few plans are recorded as text, so a change in the order of the draws
   shows there first. `projects/PlanPicture` draws the plans of a theme from above.
2. *In the game:* the testing mod runs scenarios for what needs the real game and writes the results to a file. Save and
   reload are tested over two sessions of the server. With `-DamagedTable` a third one starts on a save whose table was
   cut.
3. *The content check* runs any content mod on the test server, spawns every structure and clusters of every theme, and
   holds them to limits.
4. *By hand:* drawing, a real visit and delivery over a network need a player.

How they are run is in [Testing](Testing.md), and what they can and can't show in the [notes on
testing](notes/testing.md).

**A planet far from the origin.** A `float` holds a position near the origin to a few millimetres. At 1,000 km it has
steps of 6 cm and at 10,000 km of 1 m. A place that turns a position in the world into a `float` works near the origin
and goes wrong only far out. So the unit tests of everything that calculates with positions run near the origin and
moved by about 10,000 km on each axis, and must agree within a millimetre and in every decision. Each also rounds one
input to `float` and must then see a difference. `Run-Tests.ps1 -FarPlanet` moves the test world by the same way. See
[Far from the origin](notes/testing.md#far-from-the-origin).

## 15. Planned: datapad leads and deferred sites

Not built. The engine must not block it. In particular, requests for a spawn must not be tied to the director
([§13](#13-extension-points)).

**Idea.** A player finds a datapad in a container with coordinates to another, more profitable scrap site. The site is
not spawned at that point. It is recorded as data and turned into grids only when a player approaches, so nothing sits
in the world unvisited and the cleanup plugin never has to deal with it.

**Deferred site record** (server-side, saved with the world, small):
- id, planet, position and footprint radius
- theme (usually a "lead" theme, richer than ambient ones)
- created time and expiry time
- the cluster id that produced it
- state: `Pending`, `Spawned`, `Expired`

**Lifecycle**
1. **Created at loot time.**
   - The lead is part of a **datapad entry** ([Datapads](../wiki/Loot-and-datapads.md#datapads)), not of the loot rule.
     The text has to match what the player finds, and only the entry knows both. Leads and plain stories sit in the same
     datapad set, and the entry's `Weight` says how rare the lead is.
   - The entry sets:
     - `Lead`: the theme, or pool of themes, to place.
     - `LeadDistance`: distance range from the source cluster (e.g. 5–20 km). Falls back to the engine settings.
     - `LeadExpiry`: how long the site waits. Falls back to the engine settings.
     - `GpsName`: name of the GPS entry. Default: the entry's title.
     - a `{GPS}` placeholder in its text.
   - When loot filling ([§7](#7-after-spawning)) draws such an entry, the engine picks the site immediately, checking
     terrain and clearance as in [§5.2](#52-choosing-a-site) but without the player-distance rule, so the datapad's
     coordinates are valid. It replaces `{GPS}` with the site's GPS string and puts the datapad into the container like
     any other.
   - If no site can be found, the entry is skipped and another one is drawn. A datapad never points at nothing.
   - At most `MaxLeadsPerCluster` leads come from one cluster (default 1). Once reached, lead entries are skipped for
     the rest of that cluster.
   - Validation: a `Lead` entry without `{GPS}` in its text is an error, and so is `{GPS}` without `Lead`.

   ```xml
   <Datapad Title="Dad's note" Weight="0.2" Lead="HiddenBunkers" LeadDistance="5000-20000">
     If anything happens, go to the shelter. Everything we saved is there.

     {GPS}
   </Datapad>
   ```
2. **Reserved.**
   - Ambient spawning treats a pending site's footprint like that of an ended cluster
     ([§5.4](#54-ended-cluster-memory)): no other cluster is placed on or near it.
   - Its position counts as an existing grid for clearance checks.
3. **Spawned on approach.**
   - When a player gets within `LeadActivationRadius`, the site is planned and spawned through the normal pipeline. The
     default is 4 km. As with other spawns ([§11](#11-performance-budgets)), a site appearing at that distance is an
     accepted artefact, even inside sync range.
   - If the spot is now blocked (a player built there), the engine places the cluster within a small tolerance radius
     around it. If that fails too, the site expires.
   - The cluster is recorded like any other ([§8](#8-cluster-records)), and its record holds the deferred site id.
4. **Expired.** Never-visited sites expire silently after their time limit. There's nothing to clean up, because no
   grids exist.

**Open for later design:**
- Whether any player can trigger the site, or only the finder or their faction.
- Whether a lead site can itself contain a lead (chains).

**The GPS comes from the datapad itself.** The datapad's text contains the site as a GPS string, and the game's datapad
screen lets the player create the GPS from it. The engine never writes to players' GPS lists.

## 16. Planned: starter help

Not built. The engine must not block it.

**Idea.** The first time a player has landed on a planet, some scrap appears around them, and they are given a datapad
with the location of another site. A new player then has something to salvage at once and a place to go next.

**How it would work**
1. **Trigger.** The engine notices a player who is on a planet's surface for the first time in this world: within
   gravity, close to the ground and no longer falling. It keeps a small record per player, saved with the world, so the
   help is given once.
2. **Starter scrap.** It sends a spawn request for a starter theme near the player. This is a third source of spawn
   requests, beside the ambient director and deferred sites ([§13](#13-extension-points)). The request names the theme
   and its own distance range, and skips the director's eligibility rules (travel distance, per-area limit). Site
   choice, planning and the pipeline are the normal ones.
3. **Datapad.** The player receives a datapad whose entry carries a lead
   ([§15](#15-planned-datapad-leads-and-deferred-sites)), so a deferred site is reserved and its GPS string is in the
   text. The datapad goes into the player's own inventory. If it doesn't fit, it goes into a container of the starter
   scrap.
4. **Content.** The content mod names the starter theme (or pool of themes) and the datapad set in one place. A mod that
   names none gives no starter help.

**What must stay possible**
- Spawn requests can come from any source, name a specific theme and carry their own distance range
  ([§13](#13-extension-points)).
- A datapad entry can be turned into an item outside loot filling, so it can be handed to a player as well as put into a
  container.
- The world's save can take per-player records next to the cluster records ([§8](#8-cluster-records)), as a text of
  their own in a variable of their own. None are saved now: the director's records ([§5.1](#51-director-loop)) are of
  the session.

**Open for later design**
- What counts as "landed": a respawn pod touching down, the player leaving the seat, or the player standing on the
  ground.
- How close the starter scrap may appear. Ambient spawns keep out of the player's sight; here the scrap is meant to be
  found at once.
- Once per world, or once per planet.
- Whether it applies on servers, and whether an admin setting turns it off.
- What happens when several new players land close together.
