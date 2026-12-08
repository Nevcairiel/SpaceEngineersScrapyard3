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
  inherited from MES. The first planned one is datapad leads to deferred sites (§15).
- **Independence from MES.** It doesn't break when MES changes and doesn't need MES installed.

## 2. Goals, non-goals, anti-goals

**Goals**
- Clusters of themed derelict structures appear on planets around players as they explore.
- The rebuild works the same in single-player, on a local host and on dedicated servers.
- New prefabs, themes and loot are added with data files only, with no code changes.
- Content authors can pin pieces exactly, such as a car inside a garage or a dumpster beside a
  service station, and also scatter pieces by rules.
- Grids keep a minimum distance from all grids outside their own cluster.
- The number of clusters around any player stays bounded (a per-area limit, §6.1), with
  predictable cost per server tick.

**Deliverables (first version)**
- The engine mod (a new, standalone Workshop item).
- A small **sample content mod** that uses a handful of existing Scrapyard prefabs to exercise
  every feature:
  - a theme with scatter slots and a pool with `NothingWeight`
  - a structure with pinned child slots (the service station with its car and dumpster, or the
    hangar with its car)
  - a multi-grid or dynamic piece
  - a loot rule set
  - the prefab processing rule

**Non-goals (first version)**
- **Removing grids.** An external cleanup plugin does that (§9). Where it isn't running (for
  example in single-player), areas a player has explored fill up to the per-area limit (§6.1) and
  stay that way. That is accepted for now. In-engine cleanup may come later.
- **Converting the full current Scrapyard content.** It might be done later, possibly with a
  conversion script. §12 is a reference for that.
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

- **Script mod.** The engine is a Space Engineers script mod, compiled by the game against the
  script whitelist. No reflection, no file system access outside the ModAPI, no threads except
  `MyAPIGateway.Parallel`.
- **Server-authoritative.** All spawn logic runs only where `MyAPIGateway.Multiplayer.IsServer`
  is true. In single-player and on a local host that is the local game. Clients run only the
  signal display (§9a) and send admin commands. They also need the content mods, for the prefab
  models and definitions.
- **The engine and the content are separate Workshop items.**
  - *Engine mod:* code, plus the engine's own small `.sbc` files (the mod storage registration).
    It contains no Scrapyard content.
  - *Content mods* (Scrapyard is the first): vanilla prefab definitions, vanilla container type
    definitions, the faction definition and the engine's content files (§5).
- **How content is discovered (verified in game code).** A script mod cannot add its own
  definition types to `.sbc` files, and it cannot list a folder's files. It can:
  - enumerate loaded mods through `MyAPIGateway.Session.Mods`
  - read any file inside any loaded mod's folder with
    `MyAPIGateway.Utilities.ReadFileInModLocation(path, modItem)`. Everything except
    `Data/Scripts` is readable.
  - deserialize XML into the engine's own classes with
    `MyAPIGateway.Utilities.SerializeFromXML<T>`

  So discovery uses one fixed file path per mod (§5.1). Content files must not sit under `Data/`,
  because the game parses every `.sbc` there as definitions and rejects unknown elements.
- **Vanilla spawn groups are not used.** They are not needed, because the engine has its own
  format. Vanilla only spawns groups flagged `IsCargoShip`, `IsEncounter` or
  `IsPlanetaryEncounter`, and these all default to false. Existing spawn group files can
  therefore be deleted without side effects.

## 4. Approaches considered

| Decision | Options | Chosen | Why |
|---|---|---|---|
| Where the code runs | Script mod / Torch plugin / plugin plus thin mod | **Script mod** | Scrapyard is a public Workshop mod. It has to work in single-player and on any server without extra installs. |
| How content is described | Text tags in vanilla definition descriptions (MES style) / own XML files found through a manifest | **Own XML files** | Typed, structured, can be validated, with no tag parsing. The cost: the engine validates the files and resolves overrides itself. |
| When and where clusters appear | Persistent streamed world / ephemeral spawns around players / pre-generate at world start | **Ephemeral around players** | A stable world gets used up, and good finds are remembered and farmed after any reset. Ephemeral spawns keep exploration fresh. |
| Layout | Rule-based slots / hand-placed layouts / slots that can be pinned | **Slots, pinnable per slot** | Variety from rules, plus exact placement where it matters (vehicles in garages, dumpsters at stations). |
| Grid removal | In the mod / external | **External (cleanup plugin)** | Already exists and is adapted to this design as needed (§9). Might move into the engine later. |

## 5. Content model

### 5.1 Discovery and loading

1. At session load (server only), iterate `MyAPIGateway.Session.Mods` in load order.
2. For each mod, check `FileExistsInModLocation("Scrapyard/Manifest.xml", mod)`. The folder name
   is the engine's fixed convention. A mod without that file is ignored.
3. The manifest lists the mod's content files, with paths relative to the mod root. Each file is
   read and deserialized.
4. All definitions go into one registry, keyed by **type + id**. If two mods define the same id,
   the one loaded later wins, matching how vanilla definitions behave. The loader logs a warning
   naming both mods.
5. **Validation** runs after loading everything:
   - every referenced prefab, container type, faction, pool and structure exists
   - numbers are in range (min ≤ max, chances between 0 and 1)
   - no reference cycles

   Invalid definitions are disabled with a clear log line naming the mod, file and id. The rest
   keeps working. A summary line reports what loaded and what was rejected.
6. Content is read only at session start. An admin reload command (§11) is a builder option.

### 5.2 Definition types

Names here are illustrative; the exact schema is up to the builder. The structure is what's
decided.

**Structure.** One placeable piece. It wraps a vanilla prefab and says how to put it on the
ground.
- `Prefab`: the vanilla prefab subtype.
- `GroundOffset`: vertical offset from the terrain to the prefab origin, in metres. This replaces
  the per-prefab `Position.Y` in today's spawn groups, for example Hangar 8.5, Billboard −0.5 and
  Rail Ballast 1 −7.
- `Footprint`: optional override for the area that terrain and clearance checks use. By default
  it comes from the prefab's grid bounds.
- `Static`: whether the grid spawns as a static grid. Today, buildings are static and vehicles,
  aircraft, dumpsters and excavators are dynamic.
- `MaxSlope` and `MaxHeightVariation`: terrain tolerance over the footprint.
- `Processing`: zero or more prefab processing rules (§7.2).
- `Loot`: optional loot rule set, replacing the theme default.
- `Slots`: optional child slots that always go with this structure, wherever it's used. For
  example, a hangar has a pinned slot for one car from the "garage cars" pool. The car inside the
  hangar is part of the hangar's definition, not each theme's.

**Pool.** A weighted list of entries. Each entry is a structure or another pool, with a
`Weight`. An optional `NothingWeight` gives an explicit chance of placing nothing. That replaces
dummy grids. The odds are exactly the weights, and repeating an entry is a validation warning.

**Slot.** Something to place relative to a parent: the cluster anchor, or the structure that
owns the slot.
- `Source`: a pool or a single structure.
- `Count`: min–max number of pieces to place.
- `Chance`: chance the slot is used at all.
- `Placement`, one of:
  - **Scatter:** a random position in a ring around the parent (`MinDistance`, `MaxDistance`),
    snapped to terrain, with a random yaw unless `Yaw` is set or `FaceParent` is on.
  - **Pinned:** an exact `Offset` (x, y, z) and `Rotation` in the parent's local frame. It
    follows the parent's orientation, ignores terrain checks for its own footprint, and is
    allowed to overlap its parent. Use it for pieces inside or on a structure, such as a car in a
    garage or a car on a highway deck.
  - **Pinned to ground:** a fixed horizontal offset (x, z) and yaw in the parent's frame. The
    height comes from the terrain at that point, plus the piece's `GroundOffset`, with an optional
    slope check of its own. Use it for outdoor pieces next to a structure, such as a dumpster
    beside a service station, so they're neither buried nor floating when the parent stands on a
    slope.
- `Spacing`: minimum distance from other pieces of the same cluster. The default keeps footprints
  from overlapping. Pinned pieces skip it.
- `Required`: if true and the slot can't be placed, the whole cluster is abandoned. If false, the
  slot is quietly dropped.

**Theme.** One kind of cluster, such as "Farm", "Industrial yard" or "Rail line".
- `Weight`: relative chance among eligible themes.
- `Anchor`: a slot (usually a pool) for the central piece. It is always required.
- `Slots`: the cluster's other slots, relative to the anchor.
- `Conditions`: where the theme may appear (§5.3).
- `Owner`: faction tag for every grid in the cluster, `SCRAP` for Scrapyard.
- `Loot`: the default loot rule set for this cluster.

**Loot rule set.** Maps block types to vanilla container type definitions.
- Each rule lists block definition ids (type and subtype), a container type id, and how many
  matching blocks get filled (min–max, or a fraction).
- Applied after spawning with vanilla `GenerateContent` (§8). The container tables themselves stay
  vanilla `ContainerTypeDefinition` files in the content mod.

**Engine settings defaults** (`Settings` element in a manifest). The content mod suggests values,
and the world's own settings file (§10) overrides them.

**Schema rule.** The files are read with `MyAPIGateway.Utilities.SerializeFromXML<T>`, which uses
the standard .NET `XmlSerializer`. Fix the schema around what it handles before any content is
written:
- Ranges such as `Count="3-4"` are either custom-parsed strings or separate `Min`/`Max`
  attributes.
- Typed lists, such as the condition list, need `XmlInclude` or one element name per type.

### 5.3 Theme conditions

The first version needs these, matching what Scrapyard uses today:
- **On a planet**, within gravity. A cluster is placed only on terrain with valid gravity.
- **Planet filter:** allowed or blocked planet generator ids (e.g. `EarthLike`, `Mars`). Empty
  means any planet.
- **Atmosphere:** `Required`, `Forbidden` or `Any`. Uses the planet's `HasAtmosphere`.

Room for later (the condition model is a list of typed conditions, so new ones are new classes):
altitude band, distance from a world point, biome or surface material, time since world start,
player count, and similar.

### 5.4 Example (illustrative)

```xml
<!-- Scrapyard/Manifest.xml -->
<ScrapyardManifest>
  <File>Scrapyard/Structures/Farm.xml</File>
  <File>Scrapyard/Structures/Vehicles.xml</File>
  <File>Scrapyard/Themes/Farm.xml</File>
  <File>Scrapyard/Loot.xml</File>
</ScrapyardManifest>

<!-- Scrapyard/Structures/Farm.xml -->
<ScrapyardContent>
  <Structure Id="Hangar01" Prefab="(NPC-SY) Hangar #01" GroundOffset="8.5" Static="true" MaxSlope="8">
    <Processing Ref="StripLegacyHelpers" />
    <Slot Source="Pool:GarageCars" Count="1" Chance="1">
      <Pinned Offset="0,3,5" Rotation="0,0,0" />
    </Slot>
  </Structure>

  <Pool Id="FarmAnchors">
    <Entry Ref="Structure:Silo01" Weight="2" />
    <Entry Ref="Structure:WaterTower01" Weight="2" />
  </Pool>
  <Pool Id="Sheds" NothingWeight="10">
    <Entry Ref="Structure:ShedLong01" Weight="2" />
    <!-- … -->
  </Pool>
</ScrapyardContent>

<!-- Scrapyard/Themes/Farm.xml -->
<ScrapyardContent>
  <Theme Id="Farm" Weight="1" Owner="SCRAP" Loot="BasicLoot">
    <Conditions><Atmosphere>Required</Atmosphere></Conditions>
    <Anchor Source="Pool:FarmAnchors" />
    <Slot Source="Pool:Sheds" Count="1" Chance="1"><Scatter MinDistance="35" MaxDistance="40" /></Slot>
    <Slot Source="Pool:Fences" Count="3-4" Chance="1"><Scatter MinDistance="25" MaxDistance="100" /></Slot>
    <Slot Source="Pool:CivilianCarsRare" Count="1" Chance="0.3"><Scatter MinDistance="5" MaxDistance="10" /></Slot>
  </Theme>
</ScrapyardContent>
```

## 6. Spawning

### 6.1 Director loop (server)

The director runs on a timer, for example once per second, and handles at most a small number of
players per run. Each player is evaluated about every `EvaluationInterval` (default 10–20 s).

For each evaluated player:

1. **Eligibility.**
   - The player is alive and in a character or a grid.
   - The player is within a planet's gravity.
   - The player is not in a safe zone.
   - The player is moving or has moved recently; a player who stays put doesn't keep generating
     spawns.
2. **Per-area limit** (modelled on MES `MaxShipsPerArea` / `AreaSize`). Count Scrapyard
   clusters within `AreaRadius` of the player:
   - **Live clusters**, from the marker index (§9). A cluster counts once, however many grids it
     has. It counts if at least one of its grids still counts.
   - A grid stops counting once **any** of its blocks is owned by a player, whether that's most
     of the grid or a single block. This is re-checked whenever the grid's block ownership changes
     (`OnBlockOwnershipChanged`). The check is live: if the player-owned blocks are ground off
     again, the grid counts again. Grids that are deleted or merged into another grid drop out on
     their own, and grids that split stop being tracked for good (§9). A grid towed away while still NPC-owned keeps counting, at its current position.
     All of this is MES's behaviour.
   - **Recent spawn records** (§6.4), so an area that was just cleaned up doesn't refill at once.

   If the count is at or above `MaxClustersPerArea`, stop here.
   - `AreaRadius` must be at least `MaxSpawnDistance` plus the largest cluster radius. Otherwise
     clusters spawned at the edge of the ring aren't counted for the player who triggered them.
     The engine checks this at load and logs a warning.
   - The defaults are to be tuned in game. As a reference, MES uses 10 per 15 km for planetary
     installations.
3. **In flight.** If `MaxSpawnsInFlight` clusters are already being placed server-wide, stop here.
4. **Chance roll.** Roll `SpawnChancePerEvaluation`, so clusters don't appear like clockwork.
5. **Queue a placement job** for this player's position and direction of travel (§6.2).

Several players close together share the same area count, so they share clusters rather than
each getting their own. There is no global grid cap; the per-area limit is the only bound.

**Alternative for later: rolling per terrain cell.** The planet surface would be divided into
cells of a few km. When a cell first comes within a player's spawn ring, it's rolled once (a theme
or nothing) and the time is recorded. It isn't rolled again until that record expires.
- **Gains:** a player moving around one small area can't refill it each time the recent-spawn
  memory expires, odds mean exactly what the content says, and relogging can't reroll.
- **Not chosen for the first version:** the chance roll plus the per-area limit matches the
  proven MES behaviour.
- **What it would replace:** the director loop's steps 2 and 4.

### 6.2 Choosing a site

The placement job runs over several ticks with a fixed budget of terrain samples per tick.

1. **Pick a theme.** Do a weighted random pick among themes whose conditions pass at the player's
   planet.
2. **Plan the cluster** (§6.3) in local coordinates, which gives its footprint radius.
3. **Generate candidate centres** in a ring around the player, from `MinSpawnDistance` to
   `MaxSpawnDistance`. The defaults are **2.5 km to 10 km**. Bias the candidates toward the
   player's direction of travel, so clusters show up ahead of them rather than behind.
4. **Check each candidate:**
   - **Away from every player.** The cluster footprint must be at least `MinPlayerDistance` from
     all players, not just the triggering one.
   - **Clear of other grids.** No grid of any kind (player, NPC, other mods, other Scrapyard
     clusters) within `MinGridClearance` of the footprint. Grids of the cluster being placed are
     the only exception.
   - **Clear of safe zones**, and of the footprint of any recent spawn record.
   - **Terrain.** Sample surface points over the anchor footprint with
     `MyPlanet.GetClosestSurfacePointGlobal`. Reject if the slope or height variation exceeds the
     anchor's limits. This sees only the planet's generated shape, not voxel edits (verified: it
     projects onto the planet's shape provider). Player-dug pits and tunnels are invisible to it.
     That's low risk, because dug areas are usually near player grids, which the clearance check
     already avoids.
   - **Not under water**, if a water mod is present. That's a builder option; see §13.
5. The first candidate that passes becomes the site. If none pass within
   `MaxCandidatesPerJob`, the job ends with no spawn. That's normal; the player is evaluated again
   later.

### 6.3 Planning a cluster

The whole cluster is planned before anything spawns:

1. Place the anchor at the site, aligned to gravity "up", with a random yaw unless set.
2. Resolve slots depth-first: theme slots, then each placed structure's own slots.
   - **Scatter:** pick positions in the ring around the parent and snap each to terrain. Each
     piece must pass its own terrain tolerance and spacing from the cluster's other pieces. Try a
     few positions per piece. A failed optional piece is dropped.
   - **Pinned:** compute the position from the parent's world matrix. There are no terrain or
     spacing checks.
   - **Pinned to ground:** take the horizontal position and yaw from the parent's frame, and the
     height from the terrain. Apply its own slope check if it has one.
3. The result is a list of `(structure, world matrix)` entries, plus the cluster's overall
   footprint, which is used for the clearance check in §6.2.

If the clearance check fails after planning, the plan is thrown away and a new candidate is
tried. Nothing has spawned yet, so nothing needs to be undone.

### 6.4 Recent spawn memory

A small server-side list of `(position, radius, time)` for recent clusters, kept in the world's
save:
- It stops a new cluster being placed on the footprint of one that was just removed by the
  cleanup plugin.
- It counts toward the per-area limit (§6.1), so a cleaned-up area doesn't refill instantly.
- Entries expire after `RecentSpawnMemory` (default about 1 in-game hour; the builder tunes it).

This is the anti-farming rule: leaving and coming back doesn't reroll an area until the memory
has expired, and staying put doesn't produce spawns at all.

## 7. Spawn pipeline

### 7.1 Creating grids

**The unit of work is one prefab (one piece), not one grid.** 109 of the 248 current prefab files
hold more than one grid; the rail bridges hold up to 18. Vanilla adds all of a prefab's grids in
one main-thread step (`MyPrefabManager.CreateGridsData`). Adding them over several ticks risks
rotor, piston and wheel subgrids falling or jolting before they attach.

For each planned piece, in order (the anchor first):

1. **Clone** the prefab's grid object builders: `MyDefinitionManager.Static.GetPrefabDefinition(...)
   .CubeGrids`, then `Clone()` each one. Multi-grid prefabs keep their relative transforms.
2. **Process** them (§7.2).
3. **Set ownership.** Set `Owner` and `BuiltBy` on every block to the cluster faction's founder
   or NPC identity, and give `ShareMode` a sensible value. If the faction is missing, see §7.3.
4. **Write the marker into each grid builder** (§9), as a `ComponentContainer` holding a
   `MyObjectBuilder_ModStorageComponent`. The grid then carries its marker from the moment it
   exists, and the index's entity-added handler sees it straight away.
5. **Static buildings:** set `IsStatic` and leave `IsUnsupportedStation` off, so a part a
   player cuts off can fall down while the rest stays put. Static structures must touch the
   ground (their `GroundOffset` sinks them slightly into the terrain).
6. **Transform** each grid's position to the planned world matrix, adding `GroundOffset`.
7. **Remap ids** across all of the piece's grids together, with
   `MyAPIGateway.Entities.RemapObjectBuilderCollection`.
8. **Create** each grid with `MyAPIGateway.Entities.CreateFromObjectBuilderParallel(builder,
   addToScene: false, callback)`. Wait until every grid of the piece has finished, then add them
   all to the scene in one game-thread tick (`MyAPIGateway.Entities.AddEntity`). Then run the
   post-spawn steps (§8).

Steps 1–7 are pure data work and may run on `MyAPIGateway.Parallel`. Only the scene add and the
post-spawn steps run on the game thread.

This avoids `IMyPrefabManager.SpawnPrefab`, which can't take modified builders. That's why MES
keeps placeholder prefab definitions and overwrites them. Both routes end in the same
`MyEntities.Add`, so client replication is the same (verified).

**Budget:** add at most `MaxPiecesPerTick` pieces per tick (default 1–2). A cluster appears over a
few ticks.

**Prefab preload.** `MyPrefabDefinition.CubeGrids` loads lazily: the first access parses the
prefab file on the game thread (verified). The engine touches every referenced prefab once at
session load, behind the loading screen. That avoids a stutter on first spawn, validates that each
prefab exists, and gives each structure its default `Footprint` (grid bounds).

### 7.2 Prefab processing

Processing rules are defined in content and applied to the cloned builders before creation:
- **Remove blocks** by custom name, by block type or subtype, or both.

  Scrapyard needs one rule set, `StripLegacyHelpers`. It removes blocks named `DeleteThisBlock`
  and all Remote Controls. These exist only to power MES AI and are not needed any more. All 208
  current prefabs then work unchanged.
- **Room for later:** damage or partial build states, colour or skin variation, removing a random
  fraction of blocks, and turning functional blocks off.

### 7.3 Faction

- The content mod ships the faction as a vanilla faction definition, as today.
- At session start, the engine checks every theme's `Owner` tag with
  `Session.Factions.TryGetFactionByTag`.
- If the tag is missing, as can happen when the mod is added to an existing save, the engine
  creates it with `CreateNPCFaction`, using the name from the theme or the faction definition,
  then sets it hostile to players to match today. If that fails, the theme is disabled with an
  error, so nothing spawns as unowned grids. The builder should confirm in game how a newly
  created faction's relations behave.

## 8. After spawning

Once a grid is in the scene:
1. **Marker** (§9).
2. **Loot.**
   - Clear the inventories of the blocks the loot rules target.
   - For each rule, pick N of the matching blocks at random and call `GenerateContent` with the
     container type definition. MES does exactly this.
3. **Static grids** are already static from the builder. Dynamic grids may settle or slide a
   little on uneven ground, as they do today. If that turns out to be a problem, the builder can
   briefly make them static, or check their height after a few seconds.

## 9. Grid marker

Removal is external (§2). The external cleanup is adapted to this design, not the other way
round, so it places no constraints here. Spawned grids are NPC-owned (§7.3).

**The marker exists for the engine's own bookkeeping.** It lets the engine count clusters per
area (§6.1). Every spawned grid carries mod storage:
- The engine mod registers its storage GUID with a `ModStorageComponent` entity component
  definition in its own `.sbc`, as MES does. Without that registration, storage is not saved with
  the world.
- It is written into the grid builder before creation (§7.1, step 4).
- Value: a compact string, for example
  `scrapyard|v1|cluster=<id>|theme=<themeId>|structure=<structureId>|spawned=<utc ticks>`.
- All grids of one cluster share a cluster id, so the engine counts clusters, not grids. A future
  in-engine cleanup can also treat a cluster as a unit.

**Cluster table.** Things that must survive a restart but don't belong to any one grid go in a
small per-cluster record in world storage: centre, footprint radius, theme, spawn time and
whether its signal is still active. The marker on the grids is the liveness check. A cluster
record whose grids are all gone (or no longer counted, §6.1) is dropped. After a restart, signals
and footprint clearance are restored exactly.

**Live index.** To count cheaply, the engine keeps an in-memory index of its marked grids. It is
built by scanning entities at session load, then kept up to date through entity add and remove
events and each grid's `OnBlockOwnershipChanged`. There's no scan per evaluation.

**Splits end tracking.** A grid that splits has clearly been hit hard by a player. The engine
listens for `OnGridSplit` on indexed grids. When one fires, the original grid is removed from the
index and its marker is cleared, so it isn't picked up again after a restart. The new piece is not
marked either; `MyCubeGrid.CreateSplit` doesn't copy the component container anyway (verified).
Neither piece counts toward the per-area limit (§6.1) any more. If that leaves a cluster with no
tracked grids, its record is dropped like any other ended cluster (§9), and its signal is removed
for everyone (§9a).

## 9a. Signals (HUD markers)

These replace today's pulsing beacon on the temporary Cluster Core grid. There are no marker
grids and no beacon or timer blocks.

**Model**
- A *signal* is data: position, label, colour, a visible range and a discovery range.
- The server creates one per cluster when it spawns, if the theme enables signals. Lead sites get
  none: the datapad's GPS does that job.
- **Discovery removes it for everyone, as today.** When any player comes within the discovery
  range of the cluster (default 2.5 km), the server deletes the signal and tells every client to
  remove it. It is gone from the server, from all players' screens, and from the cluster table, and
  it never comes back. This matches today's beacon, which is deleted for everyone once a player is
  near. The check runs in the director's player evaluation (§6.1), against the cluster table, at
  no extra per-tick cost.
- **Exact position.** The signal sits at the cluster centre. It is only shown from far away, so
  it doesn't need to be vague.

**Sync to clients**
- **Handshake.** When the client's mod is ready (its message handler is registered), it asks the
  server for the full signal set. On a dedicated server, the server can't tell on its own when
  that has happened, so a push alone would miss late joiners and reconnects.
- **What is sent.** Each client gets every signal on its current planet, typically a few dozen
  positions. Changes (added or removed) are pushed after that. The client only checks the visible
  range itself, so the server does no per-player visibility tracking.

**Display: deferred choice.** Both options use the same server model and sync above. Which one
is used will be decided during implementation.

*Option A: local GPS* (`Session.GPS.Create(...)` plus `AddLocalGps`). Verified behaviour:
- Local entries are **not saved**: the save skips entries marked `IsLocal`.
- They **do appear in the player's GPS terminal list**. `AddLocalGps` adds them to the same
  per-player collection the terminal lists, with no local filter. Players can see, edit and delete
  them there, so they need clear names (for example a "[Signal]" prefix).
- **Pulsing** can't toggle `ShowOnHud`: the setter only changes a field, and the HUD marker is
  registered once in `AddLocalGps`. `SetShowOnHud` would update the HUD, but it sends a network
  event to the server for every toggle. Pulse instead by changing `GPSColor` on a timer (suspected
  to be read every frame; confirm in game), or by `RemoveLocalGps` and `AddLocalGps`.
- GPS entries are keyed by a hash of name and position, and a duplicate is silently refused. Every
  signal needs a unique name or position.
- **Least work.** It uses the game's own marker drawing and the HUD distance readout.

*Option B: custom HUD markers*
- The client draws its own marker each frame, as a billboard or HUD icon at the signal's
  projected screen position, using `MyTransparentGeometry` and the camera.
- **Not in the GPS list at all.** Full control over look, pulse, fading and text.
- **More work:** drawing, screen projection, off-screen indicators and distance text, all written
  by hand, with a per-frame cost on the client.

**Either way:**
- **Removed on the client** only when the server says so: the cluster was discovered, the cluster
  is gone (§9), or its maximum lifetime ran out (also tracked by the server).
- In single-player and on a local host, the same code runs with the server and client in one
  process.

**Range defaults:** visible from up to 10 km, and discovered (removed for everyone) when any
player is within 2.5 km. A cluster spawned near the 2.5 km minimum may show its signal only
briefly, or not at all. That is intended.

**Configuration:** whether signals are on, visible and discovery ranges, colour, pulse rate
and label text. These are per theme in content, overridable in world settings.

## 10. Configuration and admin

**World settings**
- An XML file in world storage (`ReadFileInWorldStorage`), created with defaults on first run and
  read on load.
- Contains `Enabled`, all distances and radii, the per-area limit, per-tick budgets, chances
  and timing, and an optional per-theme weight override or disable list.
- Content mods can suggest defaults (§5.2). The world file always wins.

**Admin chat commands** (server-side, admin-only; clients send them to the server with a
secure message handler):
- spawn a given theme at or near the admin's position
- spawn a single structure (to test offsets)
- list loaded content and validation errors
- show the live Scrapyard grid and cluster count near the admin
- toggle debug logging

**Logging.** A log file in world storage: content load summary, validation errors, and
(optionally) placement decisions and rejections, with reasons. Off by default except errors.

## 11. Performance budgets

| Item | Budget (default, configurable) |
|---|---|
| Director run | about 1 per second, a few players per run |
| Terrain samples | a fixed number per tick per placement job (e.g. 16–32) |
| Placement jobs in flight | 1–2 server-wide |
| Grid creation | 1–2 pieces (prefabs, with all their grids) per tick |
| Grid queries | top-most entities in a box (`GetTopMostEntitiesInBox`), once per candidate |
| Clusters | per area only (`MaxClustersPerArea` within `AreaRadius`, §6.1); no global cap |
| Prefab parsing | once, at session load (§7.1) |

Nothing runs per grid per tick after spawning. With no AI and no triggers, a spawned cluster
costs nothing beyond its grids. Everything heavy is spread over ticks. Parallel work through
`MyAPIGateway.Parallel` is allowed for pure data work, such as cloning and processing builders.
It is not allowed for game state, voxel queries or `GenerateContent`, which changes shared
definition state.

**Sync distance.** A high world `SyncDistance` is wanted, so players can spot clusters from far
away. A cluster spawning inside sync range appears over a few ticks, but at 2.5 km or more that
can't be seen. The engine does not check or warn about it.

## 12. Reference: mapping today's content (for a later conversion)

Not part of the first version (§2). Kept here so a later conversion, by hand or by script, has
the mapping.

| Today (MES) | Rebuild |
|---|---|
| 19 theme actions on the Cluster Core | 19 themes (merge the three "VehicleCiv" variants if desired) |
| Spawner profiles (distance, altitude, pool) | Scatter slots plus pools |
| Relative-offset spawners (hangar, highway, service station) | Pinned slots on the structure |
| Train bridge/ballast extra-track spawns | Structure-level scatter slots on those structures |
| `Position.Y` in spawn groups | `GroundOffset` on the structure |
| Dummy Grid and Dummy Grid x100 | `NothingWeight` on pools, set to today's **actual** odds or chosen anew |
| Spawn group `Frequency` | Pool entry `Weight` |
| Variant sets (Rail Ballast 1A–D) | A pool of four structures |
| Loot group and loot profiles | One loot rule set, using the same container types |
| Cluster Core, Remote Controls, `DeleteThisBlock` blocks | Gone. `StripLegacyHelpers` removes them at spawn. |
| `SCRAP` faction definition | Unchanged |

Known issues in today's content to decide on during that conversion:
- the two missing spawners (VehiclePlaneSecondary, WarehouseSecondary): decide what they should
  have placed
- excavators using the service-station behaviour (car and dumpster attached)
- odds that differ from what the lists suggest

## 13. Left to the builder

- The exact XML schema and element names, keeping the model in §5.2.
- Default values for all distances, densities, timings and budgets, tuned in game.
- Whether to use `SpawnPrefab` or `CreateFromObjectBuilderParallel`, if one proves more reliable
  in testing (§7.1).
- How to sample terrain (grid of points or random samples) and the exact slope maths.
- Water-mod support (avoid placing under water). Optional for the first version.
- Admin command syntax.
- Whether content can be reloaded without restarting the session.

## 14. Extension points (for future features)

- **Conditions:** typed condition classes in a registry (§5.3).
- **Placement modes:** Scatter and Pinned now; later, for example, "along a line" for fences,
  roads and pipelines, or "on top of a parent surface".
- **Prefab processors:** strip now; damage, colour and decay later (§7.2).
- **Post-spawn steps:** marker and loot now; events, beacons, signals or encounters later.
- **Cleanup:** the marker (§9) is designed so an in-engine cleanup can replace the plugin later,
  without changing content.
- **Content schema versioning:** a `SchemaVersion` attribute on the manifest from day one, so
  content can be migrated later.
- **Spawn sources:** the ambient director (§6.1) is one source of spawn requests. Deferred sites
  (§15) are another. Site choice (§6.2), planning (§6.3) and the pipeline (§7) take requests from
  any source.

## 15. Planned feature: datapad leads and deferred sites

Not in the first version, but the first version must not block it. In particular, spawn requests
must not be tied to the ambient director (§14).

**Idea.** A player finds a datapad in a container, or on a dead engineer, with coordinates to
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
   - A loot rule can include a lead entry: chance, theme pool, distance range from the source
     cluster (e.g. 5–20 km), and expiry.
   - The engine picks the site immediately, checking terrain and clearance as in §6.2 but
     without the player-distance rule, so the datapad's coordinates are valid.
   - It adds a datapad item (`MyObjectBuilder_Datapad`, verified to exist, with `Name` and `Data`
     text) to the chosen container. The text comes from a content template with the position
     filled in as a GPS string.
2. **Reserved.**
   - Ambient spawning treats a pending site's footprint like a recent spawn record: no other
     cluster is placed on or near it.
   - Its position counts as an existing grid for clearance checks.
3. **Spawned on approach.**
   - When a player gets within `LeadActivationRadius`, the site is planned and spawned through
     the normal pipeline. The default is 4 km, larger than view distance, so the site isn't seen
     popping in.
   - If the spot is now blocked (a player built there), the engine places the cluster within a
     small tolerance radius around it. If that fails too, the site expires.
   - Grids get the normal marker, plus the deferred site id.
4. **Expired.** Never-visited sites expire silently after their time limit. There's nothing to
   clean up, because no grids exist.

**Open for later design:**
- Whether any player can trigger the site, or only the finder or their faction.
- **The "dead engineer"** is a vanilla block, placed by the prefab author like any other.
  - The Frostbite DLC blocks `CubeBlock/DeadBody01` to `DeadBody06` each have a small inventory
    (verified: entity containers in `EntityContainers.sbc` force-create one).
  - The lead entry in a loot rule simply targets those block types, the same way other rules
    target lockers or cargo containers. The engine only adds the datapad. No special
    "corpse" handling is needed.
  - The older `DeadAstronaut` and `LargeDeadAstronaut` blocks have no inventory container, so
    they can't hold a datapad.
  - These are plain `CubeBlock`s, not terminal blocks. Confirm in game that inventory access and
    adding items work on them the same way as on containers.
- Whether a lead site can itself contain a lead (chains).

**The GPS comes from the datapad itself (verified).** When a datapad's text contains a GPS
string (`GPS:name:x:y:z:`), the datapad screen shows a "Create GPS coord" button
(`MyGuiDatapadEditScreen`, which uses `MyGpsCollection.ParseOneGPS`). The player adds the GPS
themselves. The engine never writes to players' GPS lists.
