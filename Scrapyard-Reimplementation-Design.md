# Scrapyard rebuild without MES: design

Status: draft for review, 2026-12-08.

## 1. Intent

Scrapyard fills planets with abandoned, derelict civilisation: farms, industrial yards, offices,
hangars, rail lines, roads, service stations and wrecked vehicles. Players explore them,
salvage them and loot them. Today this runs on MES, using RivalAI behaviours, self-deleting seed
grids and spawn groups written as text tags.

The rebuild replaces MES with a purpose-built spawning engine. The reasons:

- **Performance.** No AI on every grid, no seed grids, no spawns trickling through a queue
  over several seconds. A cluster is planned once and placed directly.
- **Control.** Odds, spacing and layout mean exactly what the content files say.
- **Future features.** A small engine with clear extension points, instead of patterns
  inherited from MES. The first planned one is datapad leads to deferred sites (§14).
- **Independence from MES.** It doesn't break when MES changes and doesn't need MES installed.

## 2. Goals, non-goals, anti-goals

**Goals**
- Clusters of themed derelict structures appear on planets around players as they explore.
- The rebuild works the same in single-player, on a local host and on dedicated servers.
- New prefabs, themes and loot are added with data files only, with no code changes.
- Content authors can pin pieces exactly, such as a car inside a garage or a dumpster beside a
  service station, and also scatter pieces by rules.
- Grids keep a minimum distance from all grids outside their own cluster.
- The number of clusters around any player stays bounded (a per-area limit, §5.1), with
  predictable cost per server tick.

**Deliverables (first version)**
- The engine mod (a new, standalone Workshop item).
- A small **sample content mod** that uses a handful of existing Scrapyard prefabs to exercise
  every feature:
  - a theme with scatter slots and a pool with `NothingWeight`
  - a structure with pinned child slots (the service station with its car and dumpster, or the
    hangar with its car)
  - **grids with mechanical connections** (rotors and wheels), static and dynamic, to prove that
    multi-grid pieces spawn intact. Picks from the current prefabs (none of them use pistons):
    - *Tower Crane #04:* a static construction crane, 4 grids joined by 3 rotors, with small-grid
      subgrids on a large static base. Covers the static case and the small-grid ground rule.
    - *Excavator #01:* dynamic, 5 grids on 4 rotors.
    - *Combine Harvester 01:* dynamic, 6 grids, 8 rotors and 4 wheels.
    - *Rail Bridge 1A:* static, 18 grids with 6 rotors and 14 wheels, the largest multi-grid prefab
      in the set.
  - both ways of finding "up" (§4.2): a prefab oriented by its cockpit or Remote Control, and
    one with neither that uses the vanilla convention
  - a loot rule set
  - the prefab processing rule

**Non-goals (first version)**
- **Removing grids.** An external cleanup plugin does that (§8). Where it isn't running (for
  example in single-player), areas a player has explored fill up to the per-area limit (§5.1) and
  stay that way. That is accepted for now. In-engine cleanup may come later.
- **Converting the full current Scrapyard content.** It might be done later, possibly with a
  conversion script. §11 is a reference for that.
- **Old saves and MES-era grids.** This is a new mod. Existing worlds and grids MES spawned
  earlier need no migration or special handling. They are just "other grids" to keep away from.
- Space content, AI behaviours, moving NPCs and combat.
- A stable world layout. Places are not meant to be found again, and a spot can come back
  different next time.

**Anti-goals (a failure even if it technically works)**
- Players can farm by standing still, walking back and forth, or relogging to reroll spawns.
- Buildings pop into existence where a player can see them.
- A spawn lands on, in, or right next to a player's base or vehicle.
- Content authors need tricks to get the odds they want: dummy grids, repeated list entries, or
  text tags in description fields.
- The engine noticeably affects server simulation speed.

## 3. Constraints

- **Script mod.** The engine is a Space Engineers script mod, limited to what the ModAPI allows.
- **Server-authoritative.** All spawn logic runs only on the server. In single-player and on a local host that is the local game. Clients run only the
  signal display (§8a) and send admin commands. They also need the content mods, for the prefab
  models and definitions.
- **The engine and the content are separate Workshop items.**
  - *Engine mod:* code, plus the engine's own small `.sbc` files (the mod storage registration).
    It contains no Scrapyard content.
  - *Content mods* (Scrapyard is the first): vanilla prefab definitions, vanilla container type
    definitions, the faction definition and the engine's content files (§4).
- **How content is discovered.** A script mod can't add its own definition types or list a
  folder's files, but it can read files from any loaded mod. So each content mod has one manifest
  at a fixed path (§4.1), and content files sit outside `Data/`.
- **Vanilla spawn groups are not used.** The engine has its own content format. Existing spawn
  group files can be deleted without side effects.

## 4. Content model

### 4.1 Discovery and loading

1. At session load (server only), go through the loaded mods in load order.
2. For each mod, look for `Scrapyard/Manifest.xml`. The folder name is the engine's fixed
   convention. A mod without that file is ignored.
3. The manifest can hold content directly, so a small mod is a single file. It can also list
   further content files, with paths relative to the mod root, for authors who prefer to split
   their content. Each listed file is read and deserialized.
4. All definitions go into one registry. Ids follow one rule:
   - **Same kind, same id, different mods:** the mod loaded later replaces the earlier
     definition, matching how vanilla definitions behave. The loader logs a warning naming both
     mods. The replacing mod's own defaults and profiles apply to it.
   - **A mod can add to another mod's pool or theme** instead of replacing it (`Mode="Extend"`):
     its entries or slots are appended. An add-on that contributes three sheds doesn't copy the
     pool.
   - **A structure and a pool with the same id** is an error, in one mod or across mods, because
     references are plain ids.
   - **Two structures in one mod wrapping the same prefab** must each have their own `Id`;
     otherwise both default to the prefab name, which is an error.
5. **Validation** runs after loading everything:
   - every referenced prefab, container type, faction, pool and structure exists
   - numbers are in range (min ≤ max, chances between 0 and 1)
   - static grids are large grid; small-grid structures don't have a `GroundOffset` that sinks
     them (§4.2)
   - an anchor can't resolve to "nothing" (no `NothingWeight` on an anchor's pool)
   - no reference cycles
   - on flat ground, static grids touch the ground and no joined small grid is below it. This is a
     sanity check with a warning only. The real check needs the terrain at the site and runs when
     a cluster is planned (§5.3).

   Invalid definitions are disabled with a clear log line naming the mod, file and id. The rest
   keeps working. A summary line reports what loaded and what was rejected.
6. Content is read only at session start. An admin reload command (§9) is a builder option.

### 4.2 Definition types

Names here are illustrative; the exact schema is up to the builder. The structure is what's
decided.

**Authoring principles.** Content is written by people who build grids, not programmers.
- Every value has a sensible default, so a typical line states only what makes that item
  different. Values shared by many items are set once (see *Shared values* below).
- References are plain ids: `Ref="Sheds"`, not `Ref="Pool:Sheds"`. Structure and pool ids share
  one namespace, and a clash is a validation error.
- Mistakes are reported, not silently ignored. Validation names the mod, file, id and the
  offending value. An admin sees a short error summary in chat when they join, on dedicated
  servers too.

**Structure.** One placeable piece. It wraps a vanilla prefab and says how to put it on the
ground.
- `Prefab`: the vanilla prefab subtype.
- `Id`: optional. Defaults to the prefab subtype, so most structures need no separate id.
- `Profile`: optional structure profile (see *Shared values*).
- `GroundOffset`: an adjustment to the structure's height, in metres. By default (0) the bottom
  of the structure sits on the terrain; a negative value sinks it, a positive one lifts it (see
  *Ground height* below).
- `Footprint`: optional override for the box that terrain and clearance checks use. By default
  it is the box around all of the prefab's grids, measured in the piece frame (below). The game's
  own planetary spawner works the same way: one box per prefab, used for the slope check and the
  free-space check.
- `Up` and `Forward`: optional override of the piece's orientation (below), for odd cases.
- `Pivot`: optional override of the piece's pivot point (below), for lopsided prefabs.
- **Static grids come from the prefab.** Which grid is static is set in the prefab itself, as
  today: a building's base grid is static, and everything joined to it (rotor tops, wheels, small
  parts) stays dynamic, even when it's large grid, such as a tower crane's rotating top. Vehicles
  have no static grid. There is no structure setting for this in normal use.
- `ForceStatic`: optional, for the rare prefab saved without a static base. Makes the prefab's
  base grid static: the one the other grids hang from through rotors, hinges, pistons and wheels.
  All other grids keep their own flag. It's a validation error if the base can't be identified
  unambiguously (more than one candidate) or if it's a small grid.
- **Small grids are never in the ground.** Small grids can't be static, so they always spawn
  dynamic, and a dynamic grid inside terrain gets pushed out violently.
  - A structure that is entirely small grid is placed with its lowest point at or just above the
    highest terrain point under it, never below. A `GroundOffset` that would sink it is ignored.
  - Small grids joined to a larger structure (for example by rotors, like the small parts of a
    tower crane) move with that structure and can't be lifted on their own. If one of them would
    end up below ground at a site, that site is rejected when the cluster is planned (§5.3). A
    prefab where that already happens on flat ground gets a warning at load.
  - A static small grid, from the prefab or from `ForceStatic`, is a validation error.
- `MaxSlope` and `MaxHeightVariation`: terrain tolerance over the footprint.
- `Processing`: zero or more prefab processing rules (§6.2).
- `Loot`: optional loot rule set, replacing the theme default.
- `Slots`: optional child slots that always go with this structure, wherever it's used. For
  example, a hangar has a pinned slot for one car from the "garage cars" pool. The car inside the
  hangar is part of the hangar's definition, not each theme's.

**Piece frame: orientation and pivot.** Every structure has one frame: an up direction, a
forward direction and a pivot point. Ground height, the footprint, pinned offsets and the
**measure** command (§9) all use it. The tilt a prefab happens to be saved with never matters.

*Orientation* comes from the prefab:
- **If the prefab has a cockpit or a Remote Control,** that block defines up and forward. The
  engine picks the same block the game does today: a cockpit that can control the grid, or else a
  Remote Control, or else any other seat. Existing prefabs then stand as they do now. A prefab
  with several equal candidates gets a warning at load. The engine reads the block before
  processing (§6.2) removes it.
- **Otherwise the vanilla convention applies,** the one the game uses for its own planetary
  encounters and trading stations: the largest grid's own block axes give up and forward. The
  author builds the structure upright. No extra block is needed.
- **`Up` / `Forward` on the structure** override both. A building with a decorative seat in it
  would otherwise be oriented by that seat.

*The pivot is the same for every prefab:* the centre of the bottom face of the footprint box.
- It is computed from the blocks, not taken from any one block. It doesn't depend on where a
  seat or Remote Control sits, or on which block the author placed first.
- It is the point that lands on the chosen spot. Scatter distances, the terrain height and pinned
  offsets are all measured to it, so a piece sits centred on its spot.
- Example: a highway bridge on two pillars has its pivot midway between the pillars, at the
  level of their feet.
- **`Pivot` on the structure** overrides it, as an offset from the computed point. It is meant
  for lopsided prefabs, such as a tower crane whose long jib pulls the box centre away from the
  tower.

**Ground height.** The engine puts the pivot, and so the bottom of the prefab, on the terrain.
`GroundOffset` is only an adjustment: usually a small negative value to sink the structure into
the ground (which static grids need, §6.1). It can normally be set once in a profile.
- The bottom is measured in whole blocks, not block shapes. A prefab whose lowest blocks are
  slopes, half blocks or some wheels sits up to one block high, and sets a small `GroundOffset`.
- A prefab with an uneven bottom, such as a bridge with one longer pillar, stands on its lowest
  point. The planning check (§5.3) rejects sites where a static grid doesn't reach the ground.
- Today's `Position.Y` values don't carry over; the one-time conversion (§11) recomputes them.

**Pool.** A weighted list of entries, each with a `Weight` (default 1). An entry is one of:
- **A reference** (`Ref`) to a structure or another pool.
- **An inline structure** (`Prefab` plus any structure setting, including its own slots). It
  defines the structure on the spot, so a prefab used in one pool is written once, not as a
  `Structure` line and again as an entry. It gets an id like any other structure (the prefab
  name unless `Id` is set) and can be referred to from elsewhere. Defining the same structure id
  twice, inline or standalone, is an error.

A pool can name a structure `Profile`, which applies to its inline entries unless they name
their own. A pool of twenty sheds then states "Building" once.

An optional `NothingWeight` gives an explicit chance of placing nothing.
That replaces dummy grids. The odds are exactly the weights, and repeating an entry is a
validation warning. An entry can carry its own `Conditions` (§4.3), so one pool can offer
different pieces on different planets.

**Slot.** Something to place relative to a parent: the cluster anchor, or the structure that
owns the slot.
- What to place, one of:
  - `Ref`: a pool or a single structure.
  - Inline `Entry` elements, exactly like a pool's (references or inline structures), for a
    one-off choice that isn't worth a named pool.
- `Profile`: optional slot profile (see *Shared values*).
- `Count`: a number or a range such as `3-4`. Default 1.
- `Chance`: chance the slot is used at all, from 0 to 1. Default 1 (always).
- `Placement`, one of the modes below. Every slot can use any of them, whether it belongs to a
  theme or to a structure.
  - **Scatter:** a random position in a ring around the parent (`MinDistance`, `MaxDistance`),
    snapped to terrain, with a random yaw unless `Yaw` is set or `FaceParent` is on.
  - **Pinned:** an exact `Offset` (x, y, z) and `Rotation` in the parent's piece frame, placing
    the child's own pivot there. It follows the parent's orientation, ignores terrain
    checks for its own footprint and the child's `GroundOffset`, and is allowed to overlap its
    parent. Use it for pieces inside or on a structure, such as a car in a
    garage or a car on a highway deck.
  - **Pinned to ground:** a fixed horizontal offset (x, z) and yaw in the parent's frame. The
    height comes from the terrain at that point, plus the piece's `GroundOffset`, with an optional
    slope check of its own. Use it for outdoor pieces next to a structure, such as a dumpster
    beside a service station, so they're neither buried nor floating when the parent stands on a
    slope.
  - **Line:** a row of pieces running in one direction, such as a fence, a road or a pipeline.
    - *The first piece* is the start of the line. It is placed either in a ring around the
      parent (`MinDistance`, `MaxDistance`, as Scatter) or at a fixed horizontal `Offset` (x, z)
      in the parent's frame (as Pinned to ground). Its yaw is random unless `Yaw` is set or
      `FaceParent` is on.
    - *`Direction`* is a horizontal angle in degrees in the first piece's frame, clockwise
      from its forward when seen from above. The default 0 is forward, 90 is to its right. A
      fence panel built lengthwise along its side axis uses 90.
    - *`Gap`* is the distance between one piece's footprint and the next along the line, as a
      number or a range. The default 0 makes the pieces touch. Because it is measured between
      footprints, pieces of different lengths from one pool still line up.
    - *How many:* the slot's `Count`, which is the number of pieces in the line.
    - Every piece is rolled from the slot's pool on its own, keeps the first piece's yaw, and
      takes its height from the terrain under it, plus its `GroundOffset`. The line is straight
      on the map and follows the ground up and down.
    - A piece that fails its terrain or spacing check is left out and the line continues, which
      leaves a gap. `NothingWeight` in the pool leaves gaps on purpose.
    - The line's pieces can have slots of their own, like any structure.
- `Spacing`: minimum distance from other pieces of the same cluster. The default keeps footprints
  from overlapping. Pinned pieces skip it. The pieces of one line don't apply it to each other.
- `Required`: if true and the slot can't be placed, the whole cluster is abandoned. Default
  false: the slot is quietly dropped.
- `Conditions`: optional (§4.3). The slot is skipped where they don't hold.

**Theme.** One kind of cluster, such as "Farm", "Industrial yard" or "Rail line".
- `Weight`: relative chance among eligible themes. Default 1.
- `Anchor`: a slot (usually a pool) for the central piece. It is always required and can't
  resolve to "nothing". It has no parent, so it takes no placement, with one exception: a
  **Line**. The anchor is then the line's first piece, at the chosen site, and the rest of the
  line runs from it. A "Rail line" theme is an anchor with a line of track pieces.
- `Slots`: the cluster's other slots, relative to the anchor.
- `Conditions`: where the theme may appear (§4.3). Usually set once in the mod defaults.
- `Owner`: faction tag for every grid in the cluster, `SCRAP` for Scrapyard. Usually set once in
  the mod defaults.
- `Loot`: the loot rule set for this cluster. Usually set once in the mod defaults.

**Loot rule set.** Maps block types to vanilla container type definitions.
- Each rule lists block definition ids (type and subtype), a container type id, and how many
  matching blocks get filled: a `Count` (a number or a range) or a `Fraction`.
- The amount applies **per structure**: the matching blocks are counted across all grids of one
  spawned structure, and that many of them are picked at random. If the structure has fewer
  matching blocks than the roll, all of them are filled.
- How much ends up in each filled block is decided by the container type, not by the rule.
- A rule can also drop **datapads** with a story text into the blocks it fills (see *Datapad
  set* below):
  - `From`: the datapad set to draw from.
  - `Chance`: chance, per structure, that the rule adds datapads at all. Default 1.
  - `Count`: how many datapads, a number or a range. Default 1. Each goes into a different
    block among those the rule just filled, so a datapad always lies alongside loot. If the
    rule filled fewer blocks than that, the rest are left out.

**Datapad set.** A named list of texts for datapads, written in a content file.
- Each entry has a `Title` (the datapad's name in the inventory) and a body text. An optional
  `Weight` (default 1) makes an entry more or less common.
- The body is written as plain text in the XML. The engine removes the indentation of each line
  and the empty lines at the start and end, and keeps the blank lines between paragraphs.
- Entries are picked at random by weight. Within one cluster no entry is used twice, as long as
  the set has unused entries left.
- The datapad is the game's own datapad item, so players read, carry and trade it as usual.
- Later, an entry can also carry a **lead** to another site (§14): a few extra attributes and a
  `{GPS}` placeholder in the text. The first version doesn't build this, but it reserves
  `{…}` placeholders: a text containing one it doesn't know is a validation error, so stories
  written now stay valid when leads arrive. A literal brace is written doubled (`{{`).
- Validation: a rule naming a set that doesn't exist is an error; an entry with an empty title
  or body is a warning and is skipped.
- Applied after spawning, the same way the game fills its own containers (§7). The container tables themselves stay
  vanilla `ContainerTypeDefinition` files in the content mod.

**Shared values: mod defaults and profiles.** Today's content repeats the same values many
times. All 208 prefabs need the same processing rule, every theme has the same owner and loot,
all buildings share one set of terrain limits, and the "vehicle next to the anchor" ring (5–10 m)
appears in 7 spawners. Those values are written once:
- **Mod defaults:** a `Defaults` element in the manifest. It holds values for the whole mod:
  `Owner`, `Loot`, `Conditions`, `Processing`, and fallback values for structures and slots.
- **Profiles:** named sets of values. A *structure profile* (for example "Building": terrain
  limits) or a *slot profile* (for example "NearAnchor": scatter 5–10 m). An item names
  at most one profile with `Profile="…"`. A slot profile holds its placement the same way a slot
  does (a `Scatter`, `Pinned` or `Line` element), so new placement modes need no profile changes.
- **Which value wins:** the item's own value, then its profile (for an inline pool entry
  without one, the pool's), then the mod defaults, then the engine's built-in default. Profiles don't inherit from other profiles, so there's never more
  than one place to look.
- **List values replace, they don't add.** `Processing`, `Conditions` and `Loot` set on an item
  replace what the profile or the defaults say. An explicit empty value (for example
  `Processing=""`) means "none for this item".
- Profiles and defaults apply only within the mod that defines them. A profile from another mod
  can be named explicitly as `OtherModPrefix/ProfileId`; the exact syntax is the builder's call.
- An admin command shows an item's final values and where each came from (§9).

**Engine settings defaults** (`Settings` element in a manifest). The content mod suggests values,
and the world's own settings file (§9) overrides them.

**Ranges are inclusive.** Wherever a value takes a range, both ends can come up: `Count="3-4"`
gives 3 or 4, and a loot `Count="0-8"` fills anything from no block to 8 blocks. This holds for
every range in the schema (counts, distances, gaps).

**Schema rule.** The schema is fixed before any content is written. The loader also reports
attribute and element names it doesn't know, so a typo such as `Wieght="5"` is an error instead of
a silently ignored value. This check is kept light: if it can't be done sensibly, it's dropped.

**Editor grammar.** If possible, an XML grammar (an XSD file) is generated from the schema and
shipped with the engine and the sample content mod. Editors then validate content files and offer
completion while the author types, before the game ever loads them.

### 4.3 Conditions

Conditions say where something may appear. They can sit on a theme, a pool entry or a slot.

The first version needs these, matching what Scrapyard uses today:
- **On a planet**, within gravity. A cluster is placed only on terrain with valid gravity.
- **Planet filter:** allowed or blocked planet generator ids (e.g. `EarthLike`, `Mars`). Empty
  means any planet.
- **Atmosphere:** `Required`, `Forbidden` or `Any`. Uses the planet's `HasAtmosphere`.

**Two stages.** Every condition is evaluated with a context: the planet, the triggering player
and, once there is one, the candidate site.
- *Before a site exists:* conditions that only need the planet or the player filter the themes.
- *At the candidate site:* conditions that need a position are checked there.

The first version's conditions all belong to the first stage. The second stage exists from day
one so that later conditions need no rework: altitude band, distance from a world point, biome
or surface material, time since world start, player count, and similar. Each is a new typed
condition class.

### 4.4 Example (illustrative)

```xml
<!-- Scrapyard/Manifest.xml -->
<ScrapyardManifest SchemaVersion="1">
  <File>Scrapyard/Structures.xml</File>
  <File>Scrapyard/Themes.xml</File>
  <File>Scrapyard/Loot.xml</File>
  <File>Scrapyard/Stories.xml</File>

  <!-- Set once for the whole mod -->
  <Defaults Owner="SCRAP" Loot="BasicLoot" Processing="StripLegacyHelpers">
    <Conditions><Atmosphere>Required</Atmosphere></Conditions>
  </Defaults>

  <StructureProfile Id="Building" MaxSlope="8" MaxHeightVariation="2" GroundOffset="-0.5" />
  <StructureProfile Id="Vehicle"  MaxSlope="15" />
  <SlotProfile Id="NearAnchor"><Scatter MinDistance="5" MaxDistance="10" /></SlotProfile>
</ScrapyardManifest>

<!-- Scrapyard/Structures.xml -->
<ScrapyardContent>
  <Structure Prefab="(NPC-SY) Hangar #01" Profile="Building">
    <Slot Ref="GarageCars"><Pinned Offset="0,3,5" /></Slot>
  </Structure>

  <!-- A farm house with a fence: a line of 15-20 panels, starting 12 m to its side -->
  <Structure Prefab="(NPC-SY) Farm House #01" Profile="Building">
    <Slot Ref="FencePanels" Count="15-20" Chance="0.5">
      <Line Offset="12,0" Yaw="0" Direction="90" />
    </Slot>
  </Structure>

  <!-- Inline structures: each prefab is written once, in its pool -->
  <Pool Id="FarmAnchors" Profile="Building">
    <Entry Prefab="(NPC-SY) Silo #01" GroundOffset="-1.5" />
    <Entry Prefab="(NPC-SY) Water Tower #01" />
    <Entry Ref="(NPC-SY) Hangar #01" />
    <Entry Ref="(NPC-SY) Farm House #01" />
  </Pool>
  <Pool Id="FencePanels" NothingWeight="1">
    <Entry Prefab="(NPC-SY) Fence #01" Weight="4" />
    <Entry Prefab="(NPC-SY) Fence Broken #01" />
  </Pool>
  <Pool Id="Sheds" Profile="Building" NothingWeight="10">
    <Entry Prefab="(NPC-SY) Shed Long #01" Weight="2" />
    <!-- … -->
  </Pool>
  <Pool Id="GarageCars" Profile="Vehicle">
    <Entry Prefab="(NPC-SY) Car #04" />
    <!-- … -->
  </Pool>
</ScrapyardContent>

<!-- Scrapyard/Themes.xml -->
<ScrapyardContent>
  <Theme Id="Farm">
    <Anchor Ref="FarmAnchors" />
    <Slot Ref="Sheds"><Scatter MinDistance="35" MaxDistance="40" /></Slot>
    <Slot Ref="Fences" Count="3-4"><Scatter MinDistance="25" MaxDistance="100" /></Slot>
    <Slot Ref="CivilianCarsRare" Profile="NearAnchor" Chance="0.3" />
  </Theme>
</ScrapyardContent>

<!-- Scrapyard/Loot.xml -->
<ScrapyardContent>
  <LootRules Id="BasicLoot">
    <!-- Per structure: fill 0 to 6 of its cargo containers -->
    <Rule Container="(NPC-SY)CargoContainer-LootContainer" Count="0-6">
      <Block Type="CargoContainer" Subtype="LargeBlockSmallContainer" />
      <Block Type="CargoContainer" Subtype="LargeBlockLargeContainer" />
      <Block Type="CargoContainer" Subtype="SmallBlockMediumContainer" />
    </Rule>
    <!-- Fill half of its lockers. One structure in five also gets a datapad in one of them -->
    <Rule Container="(NPC-SY)Locker-LootContainer" Fraction="0.5">
      <Block Type="CargoContainer" Subtype="LargeBlockLockers" />
      <Datapads From="SettlerStories" Chance="0.2" />
    </Rule>
    <!-- Always at least one oxygen generator, if it has any -->
    <Rule Container="(NPC-SY)O2H2-LootContainer" Count="1-8">
      <Block Type="OxygenGenerator" />
    </Rule>
  </LootRules>
</ScrapyardContent>

<!-- Scrapyard/Stories.xml -->
<ScrapyardContent>
  <DatapadSet Id="SettlerStories">
    <Datapad Title="Day 41">
      The pump failed again last night. Marta says the well is fine and it's the wiring.

      We have water for six days. After that we walk to the depot.
    </Datapad>
    <Datapad Title="Notice to all tenants" Weight="2">
      Rent is due on the first. No exceptions this season.
    </Datapad>
  </DatapadSet>
</ScrapyardContent>
```

A structure can name its own rule set, for example `Loot="WorkshopLoot"` on the hangar, which
replaces `BasicLoot` for that structure.

What the defaults and profiles save here: no theme repeats owner, loot or conditions; no
structure repeats processing or terrain limits; structures need no separate id; a prefab used in
one pool is written once; and `Count`, `Chance` and `Weight` appear only where they differ
from 1.

## 5. Spawning

### 5.1 Director loop (server)

The director runs on a timer, for example once per second, and handles at most a small number of
players per run. Each player is evaluated about every `EvaluationInterval` (default 10–20 s).

For each evaluated player:

1. **Eligibility.**
   - The player is alive and in a character or a grid.
   - The player is within a planet's gravity.
   - The player is not in a safe zone.
   - **The player has travelled far enough.** The player must be at least
     `TravelDistanceTrigger` away, measured along the surface, from the point where they last
     passed this check. Passing it moves the point to their current position. This is MES's rule
     (its default is 6 km). A player who stays in one place, or potters around a base, generates
     no spawns. *For investigation:* the right distance, and whether one roll per distance
     travelled should replace the chance roll in step 4.
2. **Per-area limit** (modelled on MES `MaxShipsPerArea` / `AreaSize`). Count Scrapyard
   clusters whose centre is within `AreaRadius` of the player:
   - **Live clusters**, from the marker index (§8). A cluster counts once, however many grids it
     has. It counts if at least one of its grids still counts.
   - A grid stops counting once **any** of its blocks is owned by a player, whether that's most
     of the grid or a single block. This is re-checked whenever the grid's block ownership
     changes. The check is live: if the player-owned blocks are ground off again, the grid counts
     again.
   - **Grids with no ownable blocks** (fences, ballast, road pieces) are ignored. They can never
     be claimed, so they would otherwise keep a fully claimed cluster counting. A cluster made
     only of such grids doesn't count at all; that's accepted.
   - Grids that are deleted or merged into another grid drop out on their own, and grids that
     split stop being tracked for good (§8). A grid towed away while still NPC-owned keeps its
     cluster counting, at the cluster's original centre.
   - **Ended-cluster records** (§5.4), so an area that was just cleaned up or claimed doesn't
     refill at once.

   If the count is at or above `MaxClustersPerArea`, stop here.
   - `AreaRadius` must be at least `MaxSpawnDistance` plus the largest cluster radius. Otherwise
     clusters spawned at the edge of the ring aren't counted for the player who triggered them.
     The engine checks this at load and logs a warning.
   - The defaults are to be tuned in game. As a reference, MES uses 10 per 15 km for planetary
     installations.
3. **In flight.** If `MaxSpawnsInFlight` clusters are already being placed server-wide, stop here.
4. **Chance roll.** Roll `SpawnChancePerEvaluation`, so clusters don't appear like clockwork.
5. **Queue a placement job** for this player's position and direction of travel (§5.2).

Several players close together share the same area count, so they share clusters rather than
each getting their own. There is no global grid cap; the per-area limit is the only bound.

**Signal discovery runs separately** (§8a): for every player, on its own short interval, whether
or not the player is eligible for spawns.

**Alternative for later: rolling per terrain cell.** The planet surface would be divided into
cells of a few km. When a cell first comes within a player's spawn ring, it's rolled once (a theme
or nothing) and the time is recorded. It isn't rolled again until that record expires.
- **Gains:** a player moving around one small area can't refill it each time the ended-cluster
  memory expires, odds mean exactly what the content says, and relogging can't reroll.
- **Not chosen for the first version:** the chance roll plus the per-area limit matches the
  proven MES behaviour.
- **What it would replace:** the director loop's steps 2 and 4.

### 5.2 Choosing a site

The placement job runs over several ticks with a fixed budget of terrain samples per tick.

1. **Pick a theme.** Do a weighted random pick among themes whose conditions pass for the
   player's planet (§4.3, first stage).
2. **Roll the content once.** Resolve every pool pick, count and chance for the theme and its
   structures. That fixes what the cluster contains, and gives an upper bound for its radius from
   the slot distances and footprints. The rolled content is kept for every candidate of this job;
   a failed candidate doesn't re-roll it.
3. **Generate candidate centres** in a ring around the player, from `MinSpawnDistance` to
   `MaxSpawnDistance`. The defaults are **2.5 km to 10 km**. Bias the candidates toward the
   player's direction of travel, so clusters show up ahead of them rather than behind.
4. **Check each candidate, cheapest checks first**, using the radius bound:
   - **Away from every player.** The cluster must be at least `MinPlayerDistance` from all
     players, not just the triggering one.
   - **Clear of other grids.** No grid of any kind (player, NPC, other mods, other Scrapyard
     clusters) within `MinGridClearance` of the cluster. Grids of the cluster being placed are
     the only exception.
   - **Clear of safe zones**, and of the footprint of any ended-cluster record or pending site.
   - **Site conditions** (§4.3, second stage).
   - **Anchor terrain.** Sample the surface under the corners and centre of the anchor's
     footprint box, as the game's own planetary spawner does. Reject if the slope or height
     variation exceeds the anchor's limits. The check sees the planet's natural surface
     only, not player-dug pits and tunnels. That's accepted: dug areas are usually near player
     grids, which the clearance check already avoids.
   - **Not under water**, if a water mod is present. That's a builder option; see §12.
   - **Full plan** (§5.3). Only a candidate that passed everything above is planned in detail.
5. The first candidate that passes becomes the site. If none pass within
   `MaxCandidatesPerJob`, the job ends with no spawn. That's normal; the player is evaluated again
   later.
6. **Re-check just before spawning.** Planning and background work take several ticks. Right
   before the first piece is added to the world, the engine checks player distance and grid
   clearance again, and drops the job if either fails.

**The three distances near 2.5 km.** `MinSpawnDistance` (how close to the triggering player a
site may be), `MinPlayerDistance` (how close to any player) and the signal discovery range (§8a)
default to the same value. `MinPlayerDistance` and the discovery range follow `MinSpawnDistance`
unless set separately.

**Odds in rough terrain.** A theme that needs a large flat area fails placement more often than a
small one, so small themes appear more often in rough terrain than their weights say. The debug
log records placement attempts and successes per theme, so authors can see this and adjust
weights or terrain limits.

### 5.3 Planning a cluster

The whole cluster is planned at the candidate site before anything spawns, using the content
rolled in §5.2:

1. Place the anchor at the site, aligned to gravity "up", with a random yaw unless set.
2. Resolve slots depth-first: theme slots, then each placed structure's own slots.
   - **Scatter:** pick positions in the ring around the parent and snap each to terrain. Each
     piece must pass its own terrain tolerance and spacing from the cluster's other pieces. Try a
     few positions per piece. A failed optional piece is dropped. Small grids and other dynamic
     pieces are placed on the highest terrain point under their footprint, so no part starts
     inside the ground (§4.2).
   - **Pinned:** compute the position from the parent's world matrix. There are no terrain or
     spacing checks.
   - **Pinned to ground:** take the horizontal position and yaw from the parent's frame, and the
     height from the terrain. Apply its own slope check if it has one.
   - **Line:** place the first piece like a Scatter or a Pinned-to-ground piece (for an anchor
     line it is the anchor itself). Then step along the direction: move on by the last piece's
     footprint, the gap and the next piece's footprint, snap that point to terrain and align it
     to gravity "up" there, and check it like a Scatter piece. A piece that fails is left out
     and the line continues from where it would have ended. Stop at the count.
3. **Ground checks per piece**, using the highest and lowest terrain samples under its footprint:
   - A static grid must reach the ground: its lowest point is at or below the lowest terrain
     sample under it.
   - No small grid joined to a larger structure may be below the terrain (§4.2).

   A required piece that fails rejects the candidate; an optional one is dropped.
4. The result is a list of `(structure, world matrix)` entries, plus the cluster's exact
   footprint, which is what the cluster record (§8) stores.

If planning fails, the plan is thrown away and the next candidate is tried. Nothing has spawned
yet, so nothing needs to be undone.

### 5.4 Ended-cluster memory

When a cluster ends, its record (§8) isn't simply deleted. It stays as a small entry of
`(position, radius, time it ended)`, kept in the world's save. A cluster ends when its grids are
removed, or when none of them counts any more (claimed or split, §5.1).
- It stops a new cluster being placed on the footprint of one that was just removed.
- It counts toward the per-area limit (§5.1), so a cleaned-up or claimed area doesn't refill
  instantly.
- Entries expire `RecentSpawnMemory` after the cluster **ended** (default about 1 hour; the
  builder tunes it). Timing it from the spawn would let a long-lived cluster vanish with nothing
  left behind.
- Time is counted as the world's accumulated play time, not the wall clock, so a server that was
  switched off overnight doesn't expire everything.

This is the anti-farming rule: leaving and coming back doesn't reroll an area until the memory
has expired, and staying put doesn't produce spawns at all.

## 6. Spawn pipeline

### 6.1 Creating grids

**The unit of work is one prefab (one piece), not one grid.** 109 of the 248 current prefab files
hold more than one grid; the rail bridges hold up to 18. All of a piece's grids are added to the
world together, so rotor, piston and wheel subgrids don't fall or jolt before they attach.

For each planned piece, in order (the anchor first):

1. **Copy** the prefab's grids. Multi-grid prefabs keep their relative positions.
2. **Process** them (§6.2).
3. **Set ownership.** Set `Owner` and `BuiltBy` on every block to the cluster faction's founder
   or NPC identity, and give `ShareMode` a sensible value. If the faction is missing, see §6.3.
4. **Write the marker into each grid** (§8) before it's created, so it carries the marker from the
   moment it exists.
5. **Static grids** keep the prefab's own flags (or `ForceStatic`, §4.2), set in a way that lets a
   part a player cuts off fall down while the rest stays put. Static grids must touch the ground
   (their `GroundOffset` sinks them slightly into the terrain).
6. **Spawn protection:** every grid is created with block damage switched off (§7).
7. **Transform** each grid from the piece frame (§4.2) to the planned world matrix, adding
   `GroundOffset`.
8. **Give the grids new ids**, all of the piece's grids together.
9. **Create** the grids in the background, then add the whole piece to the world in one tick.
   Then run the post-spawn steps (§7).

Steps 1–8 are pure data work and may run in the background. Only adding to the world and the
post-spawn steps run on the game thread. The engine spawns from its own modified copies, so it
needs no placeholder prefabs as MES does.

**Budget:** spawning is budgeted by block count per tick, not by pieces, so a huge piece such as
an 18-grid rail bridge gets a tick to itself while small pieces share one. A piece's grids are
always added together. Spreading the independent grids of one piece over several ticks is an
optional experiment, probably not worth the effort. A cluster appears over a few ticks.

**Prefab loading.** The game reads a prefab's file the first time it's used.
- At session load, behind the loading screen, the engine reads every referenced prefab once:
  it validates that the prefab exists and records what it needs (default `Footprint`, the
  pivot, block counts for the budget). Then it frees the prefab again, so the
  prefabs don't sit in memory for the whole session.
- When a cluster spawns, each distinct prefab it uses is read again in the background, off the
  game thread, once per job.
- **One loader owns prefabs.** Reading and freeing go through a single loader that counts who is
  using each prefab. A prefab is freed only when no job is using it, so two fences from the same
  prefab, or two jobs at once, can't free it under each other.
- **Builder test:** check whether freeing a prefab actually releases its memory. If it doesn't,
  the freeing is wasted effort and is dropped.

**Dynamic pieces far from players.** Out at spawn distance the planet may not have built
collision for the terrain yet, so a dynamic piece added at ground level could sink into it. The
builder tests this on a dedicated server at 5–10 km. If it happens, dynamic pieces are added a
few ticks after the cluster's static pieces, or the terrain collision is requested first.

### 6.2 Prefab processing

Processing rules are defined in content and applied to the cloned builders before creation:
- **Remove blocks** by custom name, by block type or subtype, or both.

  Scrapyard needs one rule set, `StripLegacyHelpers`. It removes blocks named `DeleteThisBlock`
  and all Remote Controls. The `DeleteThisBlock` blocks exist only for MES. The Remote Controls
  also define which way is up for many prefabs (§4.2), so the engine reads the piece frame before
  it removes them. All 208 current prefabs then work unchanged.
- **Room for later:** damage or partial build states, colour or skin variation, removing a random
  fraction of blocks, and turning functional blocks off.

### 6.3 Faction

- The content mod ships the faction as a vanilla faction definition, as today.
- At session start, the engine checks that every theme's `Owner` faction exists.
- If it's missing, as can happen when the mod is added to an existing save, the engine
  creates it as an NPC faction, using the name from the theme or the faction definition,
  then sets it hostile to players to match today. If that fails, the theme is disabled with an
  error, so nothing spawns as unowned grids. The builder should confirm in game how a newly
  created faction's relations behave.

## 7. After spawning

Once a grid is in the scene:
1. **Marker** (§8).
2. **Loot.**
   - Clear the inventories of the blocks the loot rules target.
   - Loot is rolled per structure, once all its grids are in the scene. For each rule, pick N
     of the structure's matching blocks at random and fill them from the container
     type, the same way the game fills its own containers. MES does exactly this.
   - Filling runs on the game thread under its own per-tick budget (containers per tick), so a
     large cluster's loot is spread over a few ticks.
   - A rule with datapads then adds them to blocks it just filled (§4.2). The entries already
     used are tracked per cluster, so one cluster doesn't hold the same story twice.
3. **Static grids** are already static from the builder. Dynamic grids may settle, slide or roll
   on uneven ground, as they do today. That's accepted: on a bad slope it adds to immersion.
4. **Spawn protection ends.** Grids spawn with block damage off (§6.1), so a vehicle settling on
   a slope can't break apart and lose its tracking (§8) with no player near. After
   `SpawnProtectionSeconds` (default a few seconds, tuned in game) the engine switches damage back
   on. At session load it also switches damage back on for any tracked grid that still has it
   off, in case the server stopped inside that window. *Builder test:* confirm this prevents
   settling damage, including wheels and rotor parts tearing off. If it doesn't hold, such splits
   are accepted as happenstance.

## 8. Grid marker

Removal is external (§2). The external cleanup is adapted to this design, not the other way
round, so it places no constraints here. Spawned grids are NPC-owned (§6.3).

**The marker exists for the engine's own bookkeeping.** It lets the engine count clusters per
area (§5.1). Every spawned grid carries mod storage:
- The engine mod registers its storage in its own `.sbc`, so it's saved with the world.
- It is written into the grid builder before creation (§6.1, step 4).
- Value: a compact string, for example
  `scrapyard|v1|cluster=<id>|theme=<themeId>|structure=<structureId>|spawned=<play time>`.
  Times use the world's accumulated play time, like the ended-cluster memory (§5.4).
- All grids of one cluster share a cluster id, so the engine counts clusters, not grids. A future
  in-engine cleanup can also treat a cluster as a unit.

**Cluster table.** Things that must survive a restart but don't belong to any one grid go in a
small per-cluster record in world storage: centre, footprint radius, theme, spawn time and
whether its signal is still active. The marker on the grids is the liveness check. A cluster
record whose grids are all gone (or no longer counted, §5.1) has ended: it turns into an
ended-cluster entry (§5.4). After a restart, signals and footprint clearance are restored
exactly.

**Saved with the world.** The cluster table, the ended-cluster memory and (later) deferred sites
are written only when the world itself saves, never in between. After a crash or a reload, the
engine's data then always matches the world it was saved with.

**Live index.** To count cheaply, the engine keeps an in-memory index of its marked grids. It is
built by scanning entities at session load, then kept up to date as grids appear, disappear or
change ownership. There's no scan per evaluation.

**Splits end tracking.** A grid that splits has clearly been hit hard by a player. When a
tracked grid splits, the original grid is removed from the index and its marker is cleared, so it
isn't picked up again after a restart. The new piece is never marked.
Neither piece counts toward the per-area limit (§5.1) any more. If that leaves a cluster with no
tracked grids, it has ended like any other (§5.4), and its signal is removed for everyone (§8a).
Spawn protection (§7) keeps a piece from splitting while it settles right after spawning.

## 8a. Signals (HUD markers)

These replace today's pulsing beacon on the temporary Cluster Core grid. There are no marker
grids and no beacon or timer blocks.

**Model**
- A *signal* is data: position, label, colour, a visible range, a discovery range and a maximum
  lifetime.
- The server creates one per cluster when it spawns, if the theme enables signals. Lead sites get
  none: the datapad's GPS does that job.
- **Discovery removes it for everyone, as today.** When any player comes within the discovery
  range of the cluster (default 2.5 km), the server deletes the signal and tells every client to
  remove it. It is gone from the server, from all players' screens, and from the cluster table, and
  it never comes back. This matches today's beacon, which is deleted for everyone once a player is
  near. The check runs for **every** player on its own short interval (a few seconds), against
  the cluster table. It doesn't depend on the player being eligible for spawns, so a player
  standing still or sitting in a safe zone discovers clusters too.
- **Exact position.** The signal sits at the cluster centre. It is only shown from far away, so
  it doesn't need to be vague.

**Sync to clients**
- **Handshake.** When the client's mod is ready (its message handler is registered), it asks the
  server for the full signal set. On a dedicated server, the server can't tell on its own when
  that has happened, so a push alone would miss late joiners and reconnects.
- **What is sent.** Each client gets the signals within a radius of its player, about twice the
  visible range, refreshed with each batch. The client checks the visible range itself. The
  server needs no knowledge of which planet a client is on.
- **Batching.** Changes are collected and sent as one message per client at most once per
  second, never one message per event.
- **Chunking.** A large set is split into chunks of a fixed maximum size, so a
  long-running world with many undiscovered clusters never sends one oversized message.

**Display: deferred choice.** Both options use the same server model and sync above. Which one
is used will be decided during implementation.

*Option A: local GPS*
- The client adds each signal as a GPS entry that exists only on that client and is never saved.
- The entries **appear in the player's GPS list**, where players can see, edit and delete them,
  so they get clear names (for example a "[Signal]" prefix).
- Pulsing is done by changing the marker's colour, or by removing and re-adding it.
- **Least work.** It uses the game's own marker drawing and the HUD distance readout.

*Option B: custom HUD markers*
- The client draws its own markers each frame with the screen-space drawing API added to the
  ModAPI in WF3: an icon, a label and the distance.
- **Not in the GPS list at all.** Full control over look, pulse, fading and text.
- Markers follow the player's HUD mode like the game's own GPS markers: shown with the full and
  the light HUD, hidden with the minimal HUD.
- **More work** than option A, but small: the drawing itself is a few calls, and the per-frame
  cost is negligible.

**Either way:**
- **Removed on the client** only when the server says so: the cluster was discovered, the cluster
  is gone (§8), or its maximum lifetime ran out (also tracked by the server).
- In single-player and on a local host, the same code runs with the server and client in one
  process.

**Range defaults:** visible from up to 10 km, and discovered (removed for everyone) when any
player is within 2.5 km. A cluster spawned near the 2.5 km minimum may show its signal only
briefly, or not at all. That is intended.

**Configuration:** whether signals are on, visible and discovery ranges, maximum lifetime,
colour, pulse rate and label text. These are per theme in content, overridable in world settings.

## 9. Configuration and admin

**Game setup.** Two world settings matter, and the engine logs a warning at load if either is
wrong:
- **Vanilla trash removal must be off.** It may delete the NPC-owned grids the engine spawns.
- **"Unsupported stations" must be off.** With it on, a part cut off a static building stays
  hanging in the air instead of falling (§6.1).

**World settings**
- An XML file in world storage (`ReadFileInWorldStorage`), created with defaults on first run and
  read on load.
- Contains `Enabled`, all distances and radii, the per-area limit, per-tick budgets, chances
  and timing, and an optional per-theme weight override or disable list.
- Content mods can suggest defaults (§4.2). The world file always wins.

**Admin chat commands** (server-side, admin-only; clients send them to the server with a
secure message handler):
- spawn a given theme at or near the admin's position
- spawn a single structure (to test offsets). An option draws its piece frame, footprint box and
  bottom, so an author sees what the engine measured.
- **measure:** print the position and rotation of the grid the admin is looking at, relative to
  another grid (usually the structure it belongs to), ready to paste as a pinned `Offset`. It
  uses both pieces' frames (§4.2) and says which grids it used. Authors then place a car in a
  garage in creative mode and copy the numbers, instead of working them out.
- **show:** print an item's final values and where each came from (item, profile, mod defaults
  or engine default)
- list loaded content and validation errors
- show the live Scrapyard grid and cluster count near the admin
- toggle debug logging

**Logging.**
- **The engine's own log file** in world storage: content load summary, validation errors, and
  (optionally) placement decisions and rejections with reasons, and placement attempts and
  successes per theme (§5.2). Off by default except errors.
- **The game's log** (the server log on a dedicated server, the game log in single-player) also
  gets every error and validation problem, plus the one-line load summary. Server admins find
  them where they look first, without knowing about the engine's own file. Debug output stays
  out of the game's log.

## 10. Performance budgets

| Item | Budget (default, configurable) |
|---|---|
| Director run | about 1 per second, a few players per run |
| Terrain samples | a fixed number per tick per placement job (e.g. 16–32) |
| Placement jobs in flight | 1–2 server-wide |
| Grid creation | a block count per tick; a piece's grids always together |
| Grid queries | one box query for nearby grids per candidate |
| Clusters | per area only (`MaxClustersPerArea` within `AreaRadius`, §5.1); no global cap |
| Prefab parsing | once at session load, then again in the background per spawn (§6.1) |
| Loot filling | a number of containers per tick (§7) |
| Signal discovery | every player, every few seconds, against the cluster table (§8a) |

The engine runs nothing per grid per tick after spawning; there's no AI and there are no
triggers. The grids themselves still cost the game what any grid costs. In particular, every
dynamic grid keeps the planet's physics active around it for as long as it exists, so the number
of dynamic pieces left in the world matters more than the number of static ones. Everything heavy is spread over ticks. Background work is
allowed only for pure data work, such as copying and processing prefabs, never for anything that
touches the live game.

**Sync distance.** A high world sync distance is wanted, so players can spot clusters from far
away. A cluster spawning inside sync range appears over a few ticks, but at 2.5 km or more that
can't be seen. The engine does not check or warn about it.

## 11. Reference: mapping today's content (for a later conversion)

Not part of the first version (§2). Kept here so a later conversion, by hand or by script, has
the mapping.

**Conversion is a one-time process, and the engine stays clean.** The engine implements its own
rules (piece frame, ground height, pinned offsets) in the simplest consistent way. It does not
reproduce how MES or the game placed old content. Where old values depend on that (heights,
relative offsets, orientation quirks), the conversion works out new values once and writes them
into the new content. No translation logic for old content lives in the engine.

| Today (MES) | Rebuild |
|---|---|
| 19 theme actions on the Cluster Core | 19 themes (merge the three "VehicleCiv" variants if desired) |
| Spawner profiles (distance, altitude, pool) | Scatter slots plus pools |
| Relative-offset spawners (hangar, highway, service station) | Pinned slots on the structure, offsets recomputed by the conversion |
| Train bridge/ballast extra-track spawns | Structure-level scatter slots on those structures (today they are plain 50–100 m scatters, not aligned end to end) |
| `Position.Y` in spawn groups | `GroundOffset` on the structure, recomputed by the conversion, see §4.2 |
| Dummy Grid and Dummy Grid x100 | `NothingWeight` on pools, set to today's **actual** odds or chosen anew |
| Spawn group `Frequency` | Pool entry `Weight` |
| Variant sets (Rail Ballast 1A–D) | A pool of four structures |
| Loot group and loot profiles | One loot rule set, using the same container types |
| Cluster Core, Remote Controls, `DeleteThisBlock` blocks | Gone. `StripLegacyHelpers` removes them at spawn, after the Remote Control has been read for the piece frame. |
| `SCRAP` faction definition | Unchanged |

Known issues in today's content to decide on during that conversion:
- the two missing spawners (VehiclePlaneSecondary, WarehouseSecondary): decide what they should
  have placed
- excavators using the service-station behaviour (car and dumpster attached)
- odds that differ from what the lists suggest

## 12. Left to the builder

- The exact XML schema and element names, keeping the model in §4.2.
- Default values for all distances, densities, timings and budgets, tuned in game.
- Which game call creates the grids, if one proves more reliable in testing (§6.1).
- How to sample terrain (grid of points or random samples) and the exact slope maths.
- Water-mod support (avoid placing under water). Optional for the first version.
- Clearing trees and bushes under a spawned piece, as the game's own planetary spawner does, if
  mods can do it. Otherwise a structure may spawn with a tree through it.
- Admin command syntax.
- Whether content can be reloaded without restarting the session.

## 13. Extension points (for future features)

- **Conditions:** typed condition classes in a registry, evaluated with a context in two stages,
  and usable on themes, pool entries and slots (§4.3).
- **Placement modes:** Scatter, Pinned and Line now; later, for example, a line that curves or
  follows a contour, or "on top of a parent surface". Each mode is its own element in a slot,
  so a new one changes neither slots nor profiles.
- **Prefab processors:** strip now; damage, colour and decay later (§6.2).
- **Post-spawn steps:** marker and loot now; events, beacons, signals or encounters later.
- **Cleanup:** the marker (§8) is designed so an in-engine cleanup can replace the plugin later,
  without changing content.
- **Content schema versioning:** a `SchemaVersion` attribute on the manifest from day one, so
  content can be migrated later.
- **Spawn sources:** the ambient director (§5.1) is one source of spawn requests. Deferred sites
  (§14) are another. Site choice (§5.2), planning (§5.3) and the pipeline (§6) take requests from
  any source.

## 14. Planned feature: datapad leads and deferred sites

Not in the first version, but the first version must not block it. In particular, spawn requests
must not be tied to the ambient director (§13).

**Idea.** A player finds a datapad in a container with coordinates to
another, more profitable scrap site. The site is not spawned at that point. It is recorded as
data and turned into grids only when a player approaches, so nothing sits in the world unvisited
and the cleanup plugin never has to deal with it.

**Deferred site record** (server-side, saved with the world, small):
- id, planet, position and footprint radius
- theme (usually a "lead" theme, richer than ambient ones)
- created time and expiry time
- the cluster id that produced it
- state: `Pending`, `Spawned`, `Expired`

**Lifecycle**
1. **Created at loot time.**
   - The lead is part of a **datapad entry** (§4.2), not of the loot rule. The text has to match
     what the player finds, and only the entry knows both. Leads and plain stories sit in the
     same datapad set, and the entry's `Weight` says how rare the lead is.
   - The entry sets:
     - `Lead`: the theme, or pool of themes, to place.
     - `LeadDistance`: distance range from the source cluster (e.g. 5–20 km). Falls back to
       the engine settings.
     - `LeadExpiry`: how long the site waits. Falls back to the engine settings.
     - `GpsName`: name of the GPS entry. Default: the entry's title.
     - a `{GPS}` placeholder in its text.
   - When loot filling (§7) draws such an entry, the engine picks the site immediately,
     checking terrain and clearance as in §5.2 but without the player-distance rule, so the
     datapad's coordinates are valid. It replaces `{GPS}` with the site's GPS string and puts
     the datapad into the container like any other.
   - If no site can be found, the entry is skipped and another one is drawn. A datapad never
     points at nothing.
   - At most `MaxLeadsPerCluster` leads come from one cluster (default 1). Once reached, lead
     entries are skipped for the rest of that cluster.
   - Validation: a `Lead` entry without `{GPS}` in its text is an error, and so is `{GPS}`
     without `Lead`.

   ```xml
   <Datapad Title="Dad's note" Weight="0.2" Lead="HiddenBunkers" LeadDistance="5000-20000">
     If anything happens, go to the shelter. Everything we saved is there.

     {GPS}
   </Datapad>
   ```
2. **Reserved.**
   - Ambient spawning treats a pending site's footprint like an ended-cluster entry (§5.4): no other
     cluster is placed on or near it.
   - Its position counts as an existing grid for clearance checks.
3. **Spawned on approach.**
   - When a player gets within `LeadActivationRadius`, the site is planned and spawned through
     the normal pipeline. The default is 4 km. As with ambient spawns (§10), a site appearing
     at that distance is an accepted artefact, even inside sync range.
   - If the spot is now blocked (a player built there), the engine places the cluster within a
     small tolerance radius around it. If that fails too, the site expires.
   - Grids get the normal marker, plus the deferred site id.
4. **Expired.** Never-visited sites expire silently after their time limit. There's nothing to
   clean up, because no grids exist.

**Open for later design:**
- Whether any player can trigger the site, or only the finder or their faction.
- Whether a lead site can itself contain a lead (chains).

**The GPS comes from the datapad itself.** The datapad's text contains the site as a GPS
string, and the game's datapad screen lets the player create the GPS from it. The engine never
writes to players' GPS lists.
