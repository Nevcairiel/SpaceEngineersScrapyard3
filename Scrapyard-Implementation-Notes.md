# Scrapyard rebuild: notes for the implementation plan

Technical findings gathered while writing the design (`Scrapyard-Reimplementation-Design.md`).
They describe how the game behaves, checked against the decompiled game code, and belong in the
implementation plan rather than the design.

## HUD markers, option B: screen-space ModAPI (WF3)

Design reference: §8a, option B.

**API.** `MyScreenSpaceSprite`, `MyScreenSpaceText`, `MyScreenSpace` (all in `Sandbox.Game.dll`)
and the `MyScreenSpaceLayer` enum (`Sandbox.Common.dll`), all in namespace `Sandbox.ModAPI`. That
namespace is whitelisted for mods (`MySpaceGameDefaultIlChecker` allows the namespace of
`MyAPIGateway`).

**Drawing.**
- Immediate mode: each call draws for one frame. Call from a session component's `Draw()`, on the
  update thread. Nothing persists, so a marker that isn't drawn is gone.
- Icon: `MyScreenSpaceSprite.DrawPixels(material, destination, source, color, rotation, layer)`,
  or `Draw(...)` with normalized coordinates.
  - The material id is looked up in this order: a transparent material from
    `TransparentMaterials.sbc` (so the engine mod can ship its own icon), then an LCD texture,
    then a GUI texture, then a definition icon (`TypeId/SubtypeId`), then a generated texture.
  - `IsMaterialAvailable` checks an id; `GetTextureSize` gives the texture's size.
- Text: `MyScreenSpaceText.DrawPixels(font, text, pixelPosition, scale, color, align, maxWidth,
  layer)`. Fonts are font definition subtype ids. No markup: one call per colour. Lay out with
  `Measure` / `MeasurePixels` and `GetLineHeight`.
- Layers (`MyScreenSpaceLayer`):
  - `BelowHud`: over the 3D scene, under the game HUD. Cheapest, nothing is buffered. Use this.
  - `AboveHud`: over the HUD, under open screens such as the terminal.
  - `AboveEverything`: over everything.
- Layers decide draw order only, so markers keep drawing while the HUD is hidden. Check
  `MyAPIGateway.Session.Config.HudState` (an `int` on `IMyConfig`) and skip drawing when the HUD
  is off. Which value means "off" still has to be confirmed in game.

**Coordinates.**
- Normalized [0,1] in this API is relative to the game's safe GUI rectangle (centred, roughly
  4:3), not the window. Don't multiply by the viewport size; use `MyScreenSpace.NormalizedToPixels`
  and the related methods, or work in pixels throughout with the `DrawPixels` calls.

**World to screen.**
- `MyAPIGateway.Session.Camera.WorldToScreen(ref Vector3D)` transforms by the camera's
  view-projection matrix and divides by w (`Vector3D.Transform`), giving normalized device
  coordinates: −1 to 1, Y up.
- Convert to window pixels with the camera's `ViewportSize` and `ViewportOffset`.
- A point behind the camera still produces a result (the sign flips), so detect it separately,
  for example with `Vector3D.Dot(signal - camera.Position, camera.WorldMatrix.Forward) <= 0`, and
  skip it or pin it to the screen edge.
- `Camera.IsInFrustum` is also available for a quick visibility test.

**Cost.** Per visible marker and frame: one projection, one sprite draw and one or two text
draws.

## Script mod constraints (design §3)

- The game compiles mod scripts against the script whitelist (`MySpaceGameDefaultIlChecker`).
  No reflection, no file system access outside the ModAPI, no threads except
  `MyAPIGateway.Parallel`.
- Server check: `MyAPIGateway.Multiplayer.IsServer` (true in single-player and on a local host).

## Content discovery and loading (design §3, §4.1)

- A script mod can't add its own definition types to `.sbc` files and can't list a folder.
- `MyAPIGateway.Session.Mods` lists loaded mods in load order.
- `MyAPIGateway.Utilities.FileExistsInModLocation(path, modItem)` and
  `ReadFileInModLocation(path, modItem)` read any file in a loaded mod's folder, except under
  `Data/Scripts`.
- `MyAPIGateway.Utilities.SerializeFromXML<T>` deserializes into the engine's own classes.
- Content files must not sit under `Data/`: the game parses every `.sbc` there as definitions and
  rejects unknown elements.
- Vanilla only spawns spawn groups flagged `IsCargoShip`, `IsEncounter` or
  `IsPlanetaryEncounter` (all default false), which is why existing spawn group files can be
  deleted safely.

## XML schema (design §4.2, schema rule)

- `SerializeFromXML<T>` uses the standard .NET `XmlSerializer`.
- Ranges such as `Count="3-4"` need either a custom-parsed string property or separate
  `Min`/`Max` attributes.
- Typed lists, such as the condition list, need `XmlInclude` or one element name per type.
- `XmlSerializer` silently ignores unknown attributes and elements. `SerializeFromXML` doesn't
  expose the serializer's unknown-node events, so the loader has to find unknown names itself,
  for example with a light scan of the file's attribute and element names against the known
  ones.

## Ground height, option 2 (design §4.2)

- `MyPrefabDefinition.BoundingBox` covers all of the prefab's grids in the prefab's own frame:
  each grid's `CalculateBoundingBox()` (block cells from `Min`, definition `Size` and
  orientation) transformed by the grid's `PositionAndOrientation`.
- Mods can read it: MES reads the same definition's `BoundingSphere`.
- Reading it loads the prefab if it isn't loaded yet, so read it with the prefab preload.
- `BoundingBox.Min.Y` is the bottom in the prefab frame, with prefab +Y aligned to gravity up, as
  today's `Position.Y` offsets assume.

## Grid ownership and tracking (design §5.1, §8)

- Ownership changes: `IMyCubeGrid.OnBlockOwnershipChanged`. Classify from `BigOwners` and
  `SmallOwners`; an identity is a player if it belongs to a player (MES:
  `FactionHelper.IsIdentityPlayer`). Owner 0 is nobody.
- MES reference: `NpcManager.GetAreaNpcCount` skips grids flagged `PlayerMajority` or
  `PlayerMinority`, counts grids sharing a `UniqueSpawnIdentifier` once, and keeps grids in its
  list rather than removing them (its `OwnershipMajorityChange` handler is never invoked).
- Splits: `IMyCubeGrid.OnGridSplit`. `MyCubeGrid.CreateSplit` builds the new grid without the
  original's component container, so the new piece never has the marker.

## Terrain sampling (design §5.2)

- `MyPlanet.GetClosestSurfacePointGlobal` projects onto the planet's shape provider, so it
  ignores voxel edits.

## Creating grids (design §6.1)

- Vanilla adds all of a prefab's grids in one main-thread step (`MyPrefabManager.CreateGridsData`).
- Copy: `MyDefinitionManager.Static.GetPrefabDefinition(...).CubeGrids`, then `Clone()` each.
- Marker before creation: put a `ComponentContainer` holding a
  `MyObjectBuilder_ModStorageComponent` on each grid builder. The live index's entity-added
  handler then sees the marker immediately.
- Ids: `MyAPIGateway.Entities.RemapObjectBuilderCollection`, over all of the piece's grids
  together.
- Create: `MyAPIGateway.Entities.CreateFromObjectBuilderParallel(builder, addToScene: false,
  callback)`. When every grid of the piece is done, add them all with
  `MyAPIGateway.Entities.AddEntity` in one game-thread tick.
- `IMyPrefabManager.SpawnPrefab` can't take modified builders, which is why MES keeps placeholder
  prefab definitions. Both routes end in `MyEntities.Add`, so client replication is the same.
- Prefab preload: `MyPrefabDefinition.CubeGrids` loads lazily; the first access parses the prefab
  file on the game thread.
- Static buildings: set `IsStatic` and leave `IsUnsupportedStation` false.
  - After a static grid splits, the game re-checks each piece (`TestDynamic` →
    `ShouldBeStatic`): a piece touching terrain stays static, one that doesn't becomes dynamic.
  - `IsUnsupportedStation = true` skips that check and keeps every piece static.
  - Pieces of more than 1024 blocks that still overlap terrain keep their current state without
    a per-block check.

## Faction (design §6.3)

- Check: `MyAPIGateway.Session.Factions.TryGetFactionByTag`.
- Create if missing: `CreateNPCFaction`. Confirm in game how a newly created faction's relations
  behave.

## Loot (design §7)

- `MyInventory.GenerateContent(MyContainerTypeDefinition)`. Game thread only: it changes shared
  definition state.

## Mod storage (design §8)

- Register the storage GUID with a `ModStorageComponent` entity component definition
  (`RegisteredStorageGuids`) in the engine's own `.sbc`, as MES does. Without it, storage isn't
  saved with the world.

## HUD markers, option A: local GPS (design §8a)

- `MyAPIGateway.Session.GPS.Create(...)` plus `AddLocalGps`.
- Not saved: the save skips entries marked `IsLocal`.
- They do appear in the GPS terminal list: `AddLocalGps` adds them to the same per-player
  collection `MyTerminalGpsController.PopulateList` shows, with no `IsLocal` filter.
- Pulsing:
  - Toggling `ShowOnHud` does nothing visible: the setter only changes a field, and the HUD
    marker is registered once in `AddLocalGps`.
  - `SetShowOnHud` updates the HUD but sends a network event to the server for every toggle.
  - Use `GPSColor` on a timer (believed to be read every frame; confirm in game), or
    `RemoveLocalGps` and `AddLocalGps`.
- Entries are keyed by a hash of name and position, and a duplicate is silently refused. Every
  signal needs a unique name or position.

## Background work (design §10)

- `MyAPIGateway.Parallel` only for pure data work (copying and processing builders). Never game
  state, voxel queries or `GenerateContent`.
- Nearby grid query per candidate: `MyAPIGateway.Entities.GetTopMostEntitiesInBox`.

## Datapad leads (design §14)

- Item: `MyObjectBuilder_Datapad`, with `Name` and `Data` text.
- When the text contains a GPS string (`GPS:name:x:y:z:`), the datapad screen
  (`MyGuiDatapadEditScreen`) shows a "Create GPS coord" button, using
  `MyGpsCollection.ParseOneGPS`.
- Dead body blocks (`DeadBody01`–`DeadBody06`) get an inventory from `EntityContainers.sbc`
  (force-created). They aren't terminal blocks: confirm in game that adding items works as on
  containers. The older `DeadAstronaut` blocks have no inventory.

## Logging (design §9)

- Game log: `MyLog.Default.WriteLineAndConsole(...)` (namespace `VRage.Utils`). Mods can use it:
  MES calls it. It also reaches the dedicated server console.
- Engine log file: `MyAPIGateway.Utilities.WriteFileInWorldStorage(name, typeof(...))`.
