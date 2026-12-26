# Scrapyard implementation notes

These notes distinguish findings from the installed game code, automated
test results and player observations. For the tested baseline
and next step, see the [handoff](Handoff.md).
The [design](Scrapyard-Reimplementation-Design.md)
also includes proposals for later phases.

## HUD markers: screen-space ModAPI (WF3)

Design reference: §8a. Local GPS entries were considered as an alternative and dropped: the
display is custom markers or none.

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
- Layers decide draw order only, so the engine must hide markers itself to follow the HUD mode.
  - `MyAPIGateway.Session.Config.HudState` (`IMyConfig`) is the HUD mode. The Tab key cycles it
    1 → 2 → 0 → 1 (`MyStatHudMode.Update`, stat `hud_mode`).
    - 1: full HUD, with hints, control help and status icons (HUD elements with `hud_mode`
      Equal 1 in `Content/Data/Hud/Default.sbc`).
    - 2: light HUD, the same without hints and status icons (`hud_mode` Above 0).
    - 0: minimal (`MyHud.IsHudMinimal`). The game then skips its GPS, location and ore markers
      (`MyGuiScreenHudSpace`, the `!MyHud.IsHudMinimal` checks around `DrawGpsMarkers`).
  - Rule: draw markers when `HudState` is 1 or 2, skip when 0. That matches the game's own GPS
    markers.
  - `MyHud.IsVisible` (no live character, medical screen) and `CutsceneHud` aren't in the ModAPI.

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

**UI scale: a known limit (read 2026-12-18, not seen in the client).**
- The game draws a mod's sprites and text inside the window shrunk around its centre by the
  player's "UI scale" option (70 to 100 %): `MyScreenSpaceDrawQueue` passes
  `ignoreBounds: false` for every draw ("Never true for mod content"), and
  `MySpritesManager.Render` sets the scaled viewport for such batches. A pixel `p` the mod
  asks for appears at `c + (p - c) * s`, with `c` the window's centre and `s` the scale.
- The camera's `ViewportSize` and `ViewportOffset` are those of the unscaled 3D view. What is
  drawn at a projected point (the signal markers with label and distance, the measurement
  tag) is therefore off by `(1 - s)` of its distance from the centre. Panels, the alert and
  the tool strip are laid out in the scaled space throughout and are not affected.
- A mod cannot correct it by itself. The scale is in `MyConfig.SpriteMainViewportScale`,
  `MyGuiManager.UIScale` and the renderer, none of them whitelisted; `IMyConfig` and
  `MyScreenSpace` have no member for it. `IMyInput.GetMousePosition` returns the position
  already divided by the scale, and the raw position is not in the ModAPI, so the scale
  cannot be solved from the mouse either.
- The scaled viewport clips: nothing a mod draws can appear in the band outside it, so even
  with the scale known a marker there could only become an edge indicator early. The game's
  own markers draw with `ignoreBounds: true`, which is closed to mods.
- What would fix it: a value the player enters per client, and `p' = c + (p - c) / s` where
  a projection becomes pixels. Hendrik decided on 2026-12-18 to leave it as a known limit
  (roadmap, known limits as built).

**Cost.** Per visible marker and frame: one projection, one sprite draw and one or two text
draws.

## Script mod constraints (design §3)

- The game compiles mod scripts against the script whitelist (`MySpaceGameDefaultIlChecker`).
  No reflection, no file system access outside the ModAPI, no threads except
  `MyAPIGateway.Parallel`.
- **Iterators.** The game's profiling rewriter wraps a mod's iterator methods to count
  their calls. Its counts go wrong when an enumerator is disposed while it waits at a
  `yield`. So an own enumerator is never disposed before it has ended, which also means no
  `foreach` over an own iterator that is left early (`foreach` disposes). A `yield` is only
  written in a method, not in a property.
  An exception thrown inside an own iterator and caught by its caller is fine: the
  planner's work, made to throw from its terrain (phase 7 task 6), left nothing in the game
  log, and the plans after it ran (run). The thrown enumerator is dropped, not disposed.
- Server check: `MyAPIGateway.Multiplayer.IsServer` (true in single-player and on a local host).

## Content discovery and loading (design §3, §4.1)

- A script mod can't add its own definition types to `.sbc` files and can't list a folder.
- `MyAPIGateway.Session.Mods` lists loaded mods in load order.
- `MyAPIGateway.Utilities.FileExistsInModLocation(path, modItem)` and
  `ReadFileInModLocation(path, modItem)` read any file in a loaded mod's folder, except under
  `Data/Scripts`.
- `MyAPIGateway.Utilities.SerializeFromXML<T>` deserializes into the engine's own classes.
- **Checked in the game** (in-game case `content-files-readable`, phase 3), on the dedicated
  server, from the testing mod's assembly:
  - `MyAPIGateway.Session.Mods` holds the world's mods in the order of the world's mod list,
    local mods included, with `Name` as written there (`ScrapyardTests`, `ScrapyardExample`).
  - A mod without a `Data` folder is listed and readable, but the game logs
    `MOD_CRITICAL_ERROR: <mod>` three times while loading definitions ("MOD PARTIALLY SKIPPED",
    a null reference in `MyDefinitionManager.LoadDefinitions`). An empty `Data` folder is
    enough to avoid it; `ScrapyardExample` holds a placeholder file there until it has
    prefabs. `Run-Tests.ps1` missed this until phase 3 task 11, because it only watched for
    errors of `ScrapyardTests`; it now fails the run on such an error of any Scrapyard mod.
  - Paths work with `/` and with `\`. A missing file gives `false` from
    `FileExistsInModLocation` and an exception from `ReadFileInModLocation`.
  - `SerializeFromXML<T>` works with classes defined in a mod's script assembly. Unknown
    attributes and elements are ignored; broken XML throws `InvalidOperationException`.
- Content files must not sit under `Data/`: the game parses every `.sbc` there as definitions and
  rejects unknown elements.
- Vanilla only spawns spawn groups flagged `IsCargoShip`, `IsEncounter` or
  `IsPlanetaryEncounter` (all default false), which is why existing spawn group files can be
  deleted safely.

- **The loader as built (phase 3):** `ContentLoader.Load(IContentFiles)` reads each mod
  (`ContentFileReader`), builds its definitions (`DefinitionBuilder`), fills in values from
  profiles and defaults (`ValueResolver`), merges all mods (`RegistryMerger`) and checks the
  result (`ContentValidator`). It never throws. `ScrapyardSession.LoadData` runs it on the
  server and keeps the result in `ScrapyardSession.Content`; every message and the summary
  line go to the game log, prefixed `Scrapyard`.
- **Checked in the game** (in-game case `example-content-loads`): `MyAPIGateway.Session`, its
  `Mods` and `IsServer`, and `MyAPIGateway.Utilities` are usable in a session component's
  `LoadData` on the dedicated server. Loading the example content there takes about 0.1 s.

## XML schema (design §4.2, schema rule)

- **The schema as built (phase 3)** is the "Schema decisions" section of
  `docs/plans/2026-12-09-phase-3-content-model.md`; `mods/ScrapyardExample/Scrapyard` shows
  the main parts of it, and `mods/ScrapyardExampleAddOn` what a mod does with another mod's
  content (`Mode="Extend"`, references with a mod id, entries written in a slot). Both are
  loaded by the unit tests and by the in-game case `example-content-loads`. The element and attribute names live in the XML classes
  (`Engine/Content/Xml`). Since [Phase 11 Task 5a](#phase-11-task-5a-content-schema),
  the scan uses a `KnownNames` index built from `ContentSchema`.
  Unit tests compare these declarations in both directions.
- Attributes arrive as text. Named fields and the remaining contextual readers use
  the same syntax as `ValueParser`. A wrong value gives the
  loader's own message (attribute, text, what was expected) instead of failing the whole file.
- A pool made from entries written in a slot gets the id `<mod id>/<owner id>#slot<n>` (for a
  theme: `#theme-anchor`, `#theme-slot<n>`; for the n-th extension a mod writes for a theme:
  `#theme-extension<n>-slot<k>`). Written ids can't contain `/`. The pool belongs to its slot
  (`SlotDef.OwnPool`) and is in the registry exactly as long as that slot is.
- A name the schema doesn't have is found by `UnknownNameScan`, which also returns where it
  is (`Pool[2]/Entry[0]`: the place among same-named siblings, from 0). `DefinitionBuilder`
  walks the XML classes in the same order and normally leaves out whatever holds
  such a name. For the exception inside `Signal`, see *Phase 10 task 2*.
- An element with an `xmlns` of its own below the root is left out by `XmlSerializer` without
  a message (it is in another namespace), so the scan reports it and doesn't count it.
- The loader holds back what reading a mod has to say until its manifest id is known to be
  free. Every mod that is left out is treated alike, whatever the reason (manifest error,
  wrong `SchemaVersion`, `<Defaults>`, an exception while building): its id stays known
  (`ContentRegistry.Known`, with null for a mod left out), so a reference to it says "the
  content of mod 'X' is not used" and not "no loaded mod has the id", and the summary counts
  it. A mod whose id can't be read or is taken is only counted (`LeftOutWithoutId`).
- Ids are local to their mod (design §4.1). `ContentIds` holds the rules: the registry is
  keyed by `ModId/Id`, `DefinitionBuilder` turns every written reference into a key as it
  reads it, and messages show a key without the mod id when it is the reading mod's own.
  Nothing can clash across mods, so the merger only adds.
- `Missing` holds the one wording for "why is this not there", used for references,
  profiles and extension targets alike, and tells whether the reason is a mod that isn't
  there. In that case nothing is logged per place: `ModContent.Needs` keeps one error per
  needed mod and rewrites its text as places are added (the count, and one place: the first by name, so it does not depend on load order). The resolver
  and the validator both feed it; a pool that ends up empty for that reason alone is covered
  by it too (`_goneFor` in the validator).
- A mod is only told that it "uses content of mod X" for places that name X or follow from
  its own definitions that do. For another mod's definition that lacked X it gets the usual
  message at the entry or slot ("'B/Q' is not used: it needs content of mod 'X', …").
- What a mod adds to its own pool or theme is part of that pool or theme from the resolver
  on: an own theme extension that can't be used rejects the theme, and the merger carries an
  own pool extension's `LostEntries` over. Such an extension is never skipped or counted on its own. Extensions of other mods are noted on
  their target (`Definition.ExtendedFrom`), one per element, so each is told and counted
  when the target goes.
- **Complete-content test** (`CompleteContentTests`, files in
  `projects/ScrapyardUnitTests/Content/Complete`): two mods that write every element and
  attribute of the schema. The test writes out every field of everything in the registry and
  compares it with `Expected.txt`; it also fails when a name in `KnownNames` is not used by
  those files, or when a field of a definition never gets a value from them. A new attribute
  or field therefore has to be added to the files and the expected text.
- The key of a pool made from the entries of a slot that an extension adds holds the number
  of that extension among the mod's extensions of the theme, in the order written
  (`#theme-extension<n>-slot<k>`). Reordering the extension elements changes these keys, so
  nothing that is saved with the world may hold them.
- The unknown-name scan also reports text that the game's reader would drop: text in an
  element that takes none (a CDATA section counts), and text in an element that takes it
  when a comment, a CDATA section or a processing instruction splits it, because only the
  last piece is read. A part of a definition that holds an unknown name is not parsed at
  all (a placement, a vector, `<Datapads>`), so a mistyped attribute is reported once, as
  the unknown name, and not again as a missing value.
- A loot rule keeps its place as written (`LootRule.Number`) so that every step names it alike.
- `Kinds` holds the kind names used in messages; `Where` is the place of a message.
- The validator's order matters: warnings about unused content and conditions, the set
  checks, cycles, dead references, the anchor check, then what other mods' extensions added
  (`DropDeadExtensionEntries`, `DropDeadExtensionSlots`), then unused slot pools. The
  extension steps come after everything about the targets is settled, which keeps the
  result independent of the mods' load order; a pool is judged on its own entries only.
- The cycle check is an iterative Tarjan over pools and structures. It runs once without
  what other mods' extensions add and once with it, so a cycle that exists only through an
  extension costs the extension and not the target.
- `DefinitionBuilder` parses optional attributes through `Stated<T>` and `Number`, which
  give null for "not written" and clear the caller's `ok` on a wrong value.
- The six kinds of definition share `Definition` (`Id`, `Mod`, `File`, `Key`, `Kind`, `At`);
  a message about one is `log.Error(def.At, text)`. Two mods with one manifest id are the
  loader's business alone; the merger and the resolver take every mod as having its own.
- `ContentRegistry.Disabled` is computed: what the mods rejected while building and
  resolving (a skipped extension included), plus what the validator took out (`TakenOut`).
  Since phase 6 `TakenOut` also counts the themes `OwnerCheck` takes out in `BeforeStart`
  (`ContentRegistry.RemoveTheme`): the registry changes once more after `LoadData`, and the
  summary line is logged a second time when it does.
- `UnknownNameScan.LeftOutOnTheirOwn` lists the parts which can be left
  out without losing the parent. The builder checks their paths separately.
  Duplicated signals have their own warning and bypass `Cost`.

- `SerializeFromXML<T>` uses the standard .NET `XmlSerializer`.
- Ranges such as `Count="3-4"` need either a custom-parsed string property or separate
  `Min`/`Max` attributes.
- Typed lists, such as the condition list, need `XmlInclude` or one element name per type.
- `XmlSerializer` silently ignores unknown attributes and elements. `SerializeFromXML` doesn't
  expose the serializer's unknown-node events, so the loader has to find unknown names itself.
  - `XmlAnyAttribute` / `XmlAnyElement` are whitelisted, but the field types they need
    (`System.Xml.XmlAttribute`, `XmlNode`) are not, so they can't be used.
  - `Regex` is whitelisted: scan the file text for element and attribute names and compare them
    with the known names per element.
- Whitelisted serialization attributes include `XmlInclude`, `XmlElement`, `XmlAttribute`,
  `XmlArray`, `XmlArrayItem`, `XmlEnum`, `XmlIgnore`, `XmlRoot`, `XmlText`, `XmlType`.

## Piece frame, footprint and ground height (design §4.2)

**Prefabs are saved tilted.** 205 of the 208 planetary prefabs have a first grid whose saved
`PositionAndOrientation` is not upright (for example Hangar #01, Up = (-0.249, -0.040, 0.968)).
So nothing may be measured in the saved frame.
- `MyPrefabDefinition.BoundingBox` and `BoundingSphere` are built in the saved frame
  (`InitLazy`: each grid's `CalculateBoundingBox()` transformed by its saved matrix). Do **not**
  use them for the bottom or the footprint.

**How orientation works today (old Scrapyard on MES).**
- MES defaults `RotateFirstCockpitToForward = true` (`SpawnConditionsProfile`), and the old
  content never overrides it. That becomes `SpawningOptions.RotateFirstCockpitTowardsDirection`.
- Vanilla `MyPrefabManager.CreateGridsFromPrefab` then places the prefab's bounding-sphere centre
  (saved frame) at the spawn point, and `SpawnPrefabInternalSetProperties` rotates all grids so
  the block picked by the rule under *Gotchas* matches the requested forward and up, pivoting
  about that block.
- Today's `Position.Y` offsets are relative to that placement. The one-time conversion uses this
  maths to recompute them; the engine does not reproduce it.
- Across the 208 prefabs the game's rule (under *Gotchas*) picks a cockpit in 21 and a Remote
  Control in 187 (a script over the files in phase 4, with "functional" estimated from the
  build values). All 208 hold a Remote Control. An earlier tally of 91 and 117 used "first
  cockpit, else first Remote Control" and was wrong. In about 158 the block's "up" equals its
  grid's "up"; about 50 differ (Flatliner cars, highways, dumpsters, some industrial towers and
  rail ballast); that count is still the approximate one.

**How vanilla does planetary structures** (`SpaceEngineers.Game.SessionComponents.
MyPlanetaryEncountersGenerator`, `Sandbox.Game.Entities.Planet.MyPlanetSurfacePlacement`; the
trading stations in `MyStationCellGenerator` use the same option).
- `SpawningOptions.UseOnlyWorldMatrix`: each grid's new matrix is
  `savedMatrix * Invert(mainGridSavedMatrix) * worldMatrix`, where the main grid is the one with
  the most blocks. So the main grid's own axes become the world frame and its origin (cell
  0,0,0) sits on the surface point. No marker block; the saved tilt cancels out.
- Footprint box: the union of each grid's `CalculateBoundingBox()` (`MyCubeGridExtensions`:
  block cells from `Min`, definition `Size` and orientation, in grid-local metres). Vanilla
  unions them without transforming subgrids into the main grid's frame, which is only right for
  single-grid prefabs.
- `TryGetPlacementMatrix`: starts from `MyPlanet.GetSurfacePlacementMatrix(surfPoint)`, applies
  an optional random yaw/pitch/roll within limits (`PlanetaryInstallationSettings`), builds an
  oriented box (`MyOrientedBoundingBoxD`) from the prefab box, then:
  - `CheckFreeVolume(ref obb)`: the box must be free of other entities.
  - `CheckEdgeSlopes`: three terrain samples 15 m around the point give a plane normal; then each
    of the 8 box corners is projected to the surface and rejected if its direction from the centre
    deviates from horizontal by more than 0.245 (about 14°).
  - `AlignToSurface`: optionally aligns up to that plane normal instead of gravity.
  - `ClearVegetation`: `MyPlanetEnvironmentSessionComponent.ClearEnvironmentItemsBlocking(box)`
    removes trees and bushes in the area. **Investigate** whether a mod can call this (or an
    equivalent); without it a structure can spawn with a tree through it.

**Engine: one frame, one box, one pivot, whichever way the orientation is found.**
- The main grid is the static grid with the most blocks, else the grid with the most blocks;
  counted as in the file, the first on a tie. (The game's own "main grid" for
  `UseOnlyWorldMatrix` is simply the one with the most blocks.)
- Orientation source: the structure's `Up`/`Forward` if set (written in the main grid's
  block axes; where the two are not quite square, up stays and forward gives way); else the
  marker block (selection rule under *Gotchas*, asked of the main grid first and of all grids
  only if that gives none; its orientation in the saved frame, from the grid's saved matrix and
  the block's `BlockOrientation`); else the main grid's saved matrix (vanilla convention). Only
  the rotation is taken from the source; its position is not used. A saved matrix that is no
  rotation counts as upright, and so does a block whose forward and up lie on one axis.
- Asking the main grid first changes 11 of the 208 prefabs, where a working cockpit on a
  dynamic subgrid would beat the Remote Control on the static base: Tower Crane #02 to #08,
  Excavator #03, Rail Ballast 3B, Rail Bridge 3B, Warehouse #01 (design §11).
- A `Footprint` is read from the default pivot and moves the pivot to its own bottom centre;
  `Pivot` is added last.
- Pivot (user decision): the centre of the bottom face of the box below, plus the structure's
  optional `Pivot` offset. The frame is that orientation with the pivot as origin. Compute the
  box in the oriented frame first, then move the origin.
- For every block left after processing: take its box in its grid's coordinates, transform its
  8 corners by the grid's saved matrix and then by `Invert(frame)`, and include them in one
  box. That box is in the piece frame: its minimum along up is the bottom (the pivot's height),
  and it is the footprint for the slope and free-space checks. Pure maths, done once at load.
  The corners of each grid's own box (`CalculateBoundingBox()`) are not used: turned into the
  frame they reach further than the blocks do wherever a subgrid is tilted. On the example
  prefabs that was up to 3.3 m on one side of the tower crane, and it put the pivot up to 1.9 m
  off the middle of the blocks. A grid's lowest point is taken from its blocks in the same way.
- The planner does not use vanilla's slope check from four corners: it fits a plane through
  all samples under the footprint (*Terrain sampling*). Vanilla's oriented free-volume check
  only needs that box and a world matrix. It is not used: as built in phase 8 the
  clearance from other grids is a distance, from the nearest point of a grid's `WorldAABB`
  to the cluster's circle (`GridsCheck`, *Director*). The box is tighter than the one the
  game works out for a prefab with tilted subgrids.
- `Sandbox.MyCubeGridExtensions.CalculateBoundingBox` is **not** whitelisted. The engine has
  the same maths (`GridBoxes`): per block with a definition, in
  grid-local metres, `min = Min * cell - cell / 2` and `max = min + size as turned * cell`,
  with a cell of 2.5 m (large) or 0.5 m (small). A block without a definition, or of the wrong
  cube size for its grid, is not in the live grid at all and is left out.
- Mechanical links: a base block (`MyObjectBuilder_MechanicalConnectionBlock`: rotor, advanced
  rotor and hinge stators, piston bases, wheel suspensions) holds `TopBlockId`, the `EntityId`
  of its top block on the other grid; older files have `MotorBase.RotorEntityId`, which wins
  when both are set. 0 means no link. Connectors, merge blocks and landing gear are separate
  fields and are not links here. Grids that only stand on locked landing gear are common (the
  three train cars on Rail Bridge 1A) and have no parent; a prefab like that has several
  candidates for `ForceStatic`'s base, which is an error by decision: the base grid is made a
  station in the prefab file.
- Ownable: a block gets an owner if its definition has a `Computer` component, or if its model
  has an "ownership" detector. The second can't be read from definitions and is not counted.
- A grid builder's `IsStatic` is taken as written, also for a small grid (an error at load).
  Its `PositionAndOrientation` may be null, which is the identity. `GetPrefabDefinition` and
  `GetContainerTypeDefinition` return null for an unknown name. `MyObjectBuilderType.TryParse`
  accepts `CargoContainer` and `MyObjectBuilder_CargoContainer`. A block's custom name is
  `MyObjectBuilder_TerminalBlock.CustomName`, null when unset. Reading one prefab loads its
  whole file, so a file holding several prefabs loads all of them.
- The warnings' tolerances: two orientation candidates differ when forward or up are more than
  0.5° apart; a small or a large loose grid is below the ground when it reaches more than
  0.05 m under it.
- "Functional", as the game judges a builder:
  `new MyComponentStack(definition, IntegrityPercent, BuildPercent).IsFunctional`.
- The recorded measures of the example prefabs are in
  `mods/ScrapyardTests/Expected/PrefabMeasures.txt` (in-game case `example-prefabs-measured`);
  `tools/Check-PrefabBoxes.py` works out a single-grid prefab's box from the files alone.
- Spawn transform per grid: `savedMatrix * Invert(frame) * plannedWorldMatrix`.

## Grid ownership and tracking (design §5.1, §8)

- **How the game tracks what it spawned** (read, 2026-12-11). None of its spawners marks a
  grid. Each keeps records in its session component's saved data, with the grids' entity
  ids, and counts its time in updates:
  - `MyPlanetaryEncountersGenerator` (planetary installations): per installation the spawn
    group, position, `AssociatedGrids` (entity ids, filled in the `SpawnPrefab` callback) and
    `AbsenceTickCounter`, raised every update and saved. It drops an id in `OnEntityRemove`
    and ends the installation when the list is empty; a grid a player starts the claim timer
    on is taken out of the list.
  - `MyNeutralShipSpawner` (cargo ships): `EntityIds` and frames until removal.
  - `MyGlobalEncountersGenerator`: minutes left per encounter; its grids also carry a
    component naming the encounter.
  - `MyNPCGridClaimSessionComponent`: entity id to frames elapsed; it subscribes to
    `OnBlockOwnershipChanged`, `OnClose` and `OnGridSplit` of each grid.
  A mod has no saved session component of its own; a world variable is in the same
  checkpoint (*Persistence*).
- **As built (phase 7).** `ClusterTracker` hears of a piece's grids from `PieceHandle` in
  the spawn's callback, before `DetectDisconnectsAfterFrame` is asked for, and listens to
  each tracked grid's `OnMarkForClose` (the grid leaves its record), `OnGridSplit` and
  `OnBlockOwnershipChanged`, until the table lets the grid go. It listens to no
  `OnGridMerge` and no `OnEntityAdd`. The ownership handler only notes the entity id under
  a lock; the tracker's update, before the runner's in the session's update, asks each noted
  grid that is still tracked and not marked for close for its `SmallOwners`, and an owner
  is a player when `MyAPIGateway.Players.TryGetSteamId(owner) != 0`. Each handler catches
  and logs `Scrapyard: error: …`.
- Ownership changes: `IMyCubeGrid.OnBlockOwnershipChanged`. Read: a grid's owners are in
  `BigOwners` and `SmallOwners`; an identity is a player if it belongs to a player (MES:
  `FactionHelper.IsIdentityPlayer`). Owner 0 is nobody. Built: the tracker asks
  `SmallOwners` only (any block a player owns is a claim, design §5.1).
  - Read (`MyCubeGridOwnershipManager`): the event is raised at the end of a recalculation
    of the owners, without saying what changed and also when nothing did. The scheduled
    recalculation runs at most once per grid and update, but reading the owners while one
    is pending recalculates at once and raises the event as well (below), so a grid can
    raise it twice in one frame, as the run saw. `SmallOwners` is every distinct non-zero owner of any block with an
    owner, working or not; `BigOwners` those with the most working blocks. Both are null
    before the grid has its ownership manager.
  - Run: a spawned truck raised it once in the frame it arrived, and each change of one
    block's owner raised it in the same frame (twice for the first change), always on the
    update thread, with `SmallOwners` current in the handler. By the code it can also be
    raised from the game's parallel update; that was not seen, and a handler should still
    only note the grid.
  - Run: `MyCubeBlock.ChangeOwner(identity, share)` from a mod works, also for an identity
    id nothing has; `SmallOwners` had the new owner at once.
  - **Is an identity a player:** `MyAPIGateway.Players.TryGetSteamId(id) != 0`. Run: 0 for
    every NPC identity of the test world (faction founders, the pirates, the engine's
    faction founder) and for a made-up id; the Steam id for the one player identity of the
    world, who was not connected. Read: the game fills that table at load for players who
    are not connected; an entry is lost when a player gets a new identity, so blocks of a
    former identity count as nobody's.
- **Owners are worked out late, and the getter does it at once** (read,
  `MyCubeGridOwnershipManager`). A block's change of owner only marks the grid's owners for
  a recalculation, scheduled for the grid's next after-simulation update; the event is
  raised there, in the frame of the change but after the mods' before-simulation update.
  Reading `SmallOwners` or `BigOwners` while a recalculation is pending recalculates on the
  spot and raises `OnBlockOwnershipChanged` from inside the getter. A handler that only
  notes the grid takes no harm from that.
  - Read: the getter's recalculation does not take back the one that was scheduled. That
    one runs all the same and raises the event a second time: the "twice for the first
    change" the spike saw.
  - Read: inside the game's parallel update (`MyEntities.IsAsyncUpdateInProgress`) the
    recalculation raises the event but leaves the refresh of `SmallOwners` for later
    (`MyEntities.InvokeLater(UpdatePlayerGrids)`). A handler called there on a worker reads
    the old list; the tracker reads it in its own update instead.
  - Read: a grid closed before its after-simulation update never gets the scheduled
    recalculation, so an owner changed and the grid closed in one update raise no event
    unless something reads the owners in between.
  - Run (phase 7 task 5): a block's owner changed in a case's update to the world's player
    identity was seen as a claim in the tracker's next update, one frame later; given back
    to the founder, the claim was gone one update later again. An owner changed, the owners
    read (which raised the event, so the tracker noted the grid) and the grid closed in the
    same update gave no error in the tracker's next update: the close took the grid out of
    the record, and the noted grid was no longer asked.
  - Run, with probes in the tracker (phase 7 task 5): a grid noted for its next update
    and no longer watched by then is common, not only in that case. The session's tracker
    met one or two in each `/sy` spawn of `commands-spawn` (a grid noted when it arrived and
    closed by the case before the next update, as far as the order shows), the case's own
    in `clusters-tracked` when a job was cancelled in the update its anchor arrived. Without
    the tracker's check for it, the first ended the server with a `NullReferenceException`
    in the session's update.
- **Taking a handler off again.** The game wraps a mod's handler of an `IMyEntity` or
  `IMyCubeGrid` event in a new delegate of its own type with `Delegate.CreateDelegate(type,
  target, method)` (read, `MyEntity.GetDelegate`, `MyCubeGrid`), and does the same on
  removal. Delegates with the same target and method are equal, so `-=` with the same
  method group of the same object takes the handler off; a lambda made anew would not.
  This is read only: a mod can't see whether a handler is still on. What the run showed
  (phase 7 task 5) is that a tracker unloaded with a live record keeps the record
  unchanged when its grid is closed afterwards; its handlers return once it is unloaded,
  so that holds whether or not they were taken off.
- MES reference: `NpcManager.GetAreaNpcCount` skips grids flagged `PlayerMajority` or
  `PlayerMinority`, counts grids sharing a `UniqueSpawnIdentifier` once, and keeps grids in its
  list rather than removing them (its `OwnershipMajorityChange` handler is never invoked).
- Splits: `IMyCubeGrid.OnGridSplit`. `MyCubeGrid.CreateSplit` builds the new grid without the
  original's component container, so the new piece has no mod storage. The disconnect
  path (`CreateSplits`, also behind `DetectDisconnectsAfterFrame`) raises
  `OnGridSplit(original, new)` for each new grid as well: that is where the engine learns
  of the parts it made come loose itself (design §6.2).
  - Run (the test prefab `Scrapyard Test Split`, a static grid whose part `B` hangs on a
    block named `DeleteThisBlock`): the piece arrived with 19 blocks in one grid, and **in
    the same frame**, after the engine's `DetectDisconnectsAfterFrame`, the game added a
    new grid of 3 blocks (`OnEntityAdd`, blocks in place) and then raised `OnGridSplit` on
    the original, on the update thread. Inside the handler `SmallOwners` of both was
    current: the part had the owner, the original, left with armour only, had none. The
    part was static like the original and stayed where it was (both lie in the ground).
  - Run: razing a block that held two parts (`IMyCubeGrid.RazeBlock`) split the grid in
    the same frame, one `OnGridSplit` per part, each after its `OnEntityAdd`.
  - Read: the largest part with a physics block keeps the entity. There is no sign that a
    disconnect check ran and found nothing.
  - Run (phase 7 task 5, `split-parts`, through the tracker): the piece's record had the
    original and the part `B` within `OwnSplitFrames` updates of the arrival, the original
    without an owner and `B` with one. Razing the joint between `A1` and `A2` afterwards
    split off `A2`, and `A1` kept the entity (the case checks that the entity has a block
    of `A1` and none of `A2`); razing two blocks across `A1` of the grid no longer tracked
    split it once more, and the table did not change. No `Scrapyard: error:` line was
    logged: since this task `Run-Tests.ps1` fails a run with such a line.
  - Run (2026-12-12, `split-three-parts`; read in `MyCubeGrid.CreateSplits` and
    `MyDisconnectHelper`): a grid that comes apart into several parts has every part made
    before `OnGridSplit` is raised for the first, once per part. The parts are told of in
    the order their first block has in the grid's blocks, which for a grid fresh from a
    prefab is the order of the blocks in the prefab file; it was the same in four runs. So
    between two of these events the table has a state the world never had: the tracker
    holds the ends of clusters back until its next update (`ClusterTable.HoldEnds`). Since
    the review of phase 8 a close and an ordinary split hold them too, and put the
    cluster's other watched grids among those asked in that update: a change of owners is
    only noted when the game tells of it, and the game tells of it after the simulation,
    so a close before that ended a cluster on a claim already given up (reproduced with
    proxy grids by the review; `cluster-claimed`, parts "given back and closed" and
    "given back, closed and asked at once", where the tracker's own read of `SmallOwners`
    made the game recalculate: told of 0 times before the update and once in it). Read:
    under `SimplifiedSimulation` a part of fewer than 10 blocks without a fat block is not
    made at all; the test world has it off.
  - Run (the same day, `cluster-claimed`): with the owners of two grids changed in one
    step, `OnBlockOwnershipChanged` came in a fixed order of the grids, not in the order of
    the `ChangeOwner` calls, the same in three runs.
- **A part that came loose of a piece is not closed with the piece** (read,
  `PieceHandle`). A discarded piece closes the grids the game created for it, not the parts
  that split off them later. The game looks for such parts in the after-simulation of the
  frame the piece arrived in, after the runner's step of that frame, and a job never
  discards a piece a step has seen in the world. So a cancel has to come in the update in
  which the piece arrived, as `SpawnJob.Cancel` does in the session's order (callbacks,
  tracker, runner in one frame); one after that frame's after-simulation and before the
  next step would leave the parts in the world, untracked.
- Merges: `IMyCubeGrid.OnGridMerge(survivor, merged)`, raised on both.
  - Run (`MergeGrid_MergeBlock`): the merged grid raised `OnMarkForClose`, both raised
    `OnGridMerge`, the survivor raised `OnBlockOwnershipChanged` with the merged grid's
    owner in `SmallOwners`, and the merged grid was closed, all in one frame. So a tracker
    that listens to the ownership event and to the close needs no merge event.
  - Read: two static grids of one size merge without merge blocks when a block is built
    that touches both (`DetectMerge`); the one with more blocks survives.
- Removal. Run: `Close()` raised `OnMarkForClose` inside the call, with the entity still
  found by `GetEntityById`; `OnClose` came in the same frame, after the entities' update,
  and the entity was no longer found then. Read: at session unload every entity raises
  both, after the mods' `UnloadData`, so a tracker stops listening there.
- Grids with no ownable blocks: a grid can only get an owner through blocks that have an
  ownership component (functional blocks). Armour-only grids always have empty `BigOwners`.
  "Ownable" is decided from the block definitions at load, per grid of each prefab (*Piece
  frame*: a Computer component).
  - The part of an own split, and what is left of its original, get "ownable" by another
    rule: whether `SmallOwners` is not empty (phase 7 task 5). That stands on the spawn
    giving every block that can have an owner one. Read (`MyCubeBlock.InitOwnership`): a
    block also has an owner without a Computer component when its definition has an
    ownership detector or the block an ownership component, so such a block makes a part
    ownable whose grid, unsplit, was measured as not. Read (`CreateGridsFromPrefab`): with
    owner 0 the spawn sets no owner, and the blocks keep the prefab file's owners only
    where the world has that identity, which it usually has not; with `ResetOwnership` on
    every owner is 0. In both cases the halves of an own split count as unownable.
  - A stripped grid (since 21 December 2026): `ClusterTracker.Update` tells the table
    beside every claim check whether `SmallOwners` is empty (`ClusterTable.SetOwned`). A
    grid seen with an owner in this session that has none any more is no longer ownable, for
    good. The flag `TrackedGrid.Owned` is not saved, so a hulk that was stripped before the
    change, or in a world loaded with `ResetOwnership`, keeps counting. A block with a
    Computer that is ground below its hacking line, or damaged below its damage effect
    line, loses its owner (read, `MySlimBlock.ApplyAccumulatedDamage`,
    `MyCubeBlock.OnIntegrityChanged`). So the cluster can end before its last ownable block
    is off, by grinding or by shooting. Welding the block back gives it to the welder.
    The tracker asks once per update. If the world is saved between the loss of the last
    owner and the next update, and then loaded, the hulk keeps counting too. That window
    is one tick, so the flag stays unsaved.
- Travel rule (design §5.1): MES `SpawnRequest` keeps `player.InstallationDistanceCoordCheck`
  and requires `Distance(planet.GetPositionAtAverageRadius(now),
  planet.GetPositionAtAverageRadius(last)) >= PlayerDistanceSpawnTrigger` (default 6000), then
  sets the point to the current position. Its other planetary defaults: `SpawnTimerTrigger` 60 s,
  spawn distance 3000–6000 m.
  - "Along the surface": both reference mods project both positions to the planet's
    average radius and take the straight-line distance. The engine takes the arc instead
    (`Travel.AlongSurface`: the angle between the two as seen from the centre, times the
    radius), which is the same for any distance that matters here and needs no height.
  - Where the engine differs from the reference mods, on purpose:
    - MES starts the point at the player's position (no free first pass), moves it before the
      spawn is attempted (a failed spawn costs the distance), and resets it to the current
      position on a new planet. It isn't saved.
    - LiteNPC leaves the point unset, which skips the test, so the first attempt passes at
      once. It moves the point only on a successful spawn. The record is in memory and is
      deleted when the player leaves, so every relog or restart gives another free pass. A
      stored point on another planet makes its check fail with `WrongEnvironment` and, since
      the point only moves on success, appears to block that player until they relog.
    - The engine: free first pass once per player per session, the record in memory and
      kept while the session lasts (a relog gives no free pass, a restart does; decided in
      phase 8, *Persistence*), the point moved on a spawn or a "nothing" roll, and another
      planet counts as passed (design §5.1).
  - Key the per-player record by identity id, as LiteNPC does (`IMyPlayer.IdentityId`).

- **The memory of ended clusters is ten minutes** (`TrackingSettings.EndedClusterMemoryTicks`
  36000; an hour, 216000, until 2026-12-13). Hendrik changed it after the run by hand of
  phase 8 task 9: a world with ten ended clusters around one spot kept the director out of
  that area (`the area is full (12 of 10)`) for the hour, which was far too long. An ended
  entry still keeps a new cluster off the old footprint and counts toward the area's limit
  for those ten minutes of the engine's clock. No test reaches the memory in a story: the
  table's tests use the constant by name.

## Spawn protection (design §6.1, §7)

**Not built.** Phase 6 spawns every grid with block damage on (`PieceBuilder.Reset` sets
`DestructibleBlocks = true` and `Immune = false`, whatever the prefab's file says). The
reasons are the measurements below and those of *Clusters through the spawn runner*: no
piece of the example content lost a block while settling.

**The converted content does not need it either** (decided by Hendrik on 25 December 2026). In the
last four whole content checks, `Whole1` to `Whole3` and `Line1` in the work folder
`SY-Phase12-Part3-Work`, 7735 pieces were spawned and watched for 15 s, and 253 lost blocks:

- 221 one panel that only a marker block held, and 24 (Warehouse #03a to #03c) one block, as their
  loose shelves are built into the floor. Both every time, and protection would not help.
- 8 lost blocks as they tipped over, fell or were pushed: Rusty Beeriev Plane 01 (3 of 12, 8 of 1863
  blocks at most) and 03 (1 of 12), Excavator #02 (2 of 16), Tower Crane #01 (1 of 8) and Rail
  Ballast 2C (1 of 11, 26 of 1746 blocks).

How it could be built:

- Builder field `MyObjectBuilder_CubeGrid.DestructibleBlocks = false` at creation; later set
  `((MyCubeGrid)grid).DestructibleBlocks = true`. The property is a synced value
  (`Sync<bool, BothWays>`), so clients follow. MES casts to `MyCubeGrid` the same way
  (`GridSystem.SetGridDestructible`); LiteNPCSpawner sets the builder field.
- `MyCubeGrid.BlocksDestructionEnabled` is `Settings.DestructibleBlocks && DestructibleBlocks &&
  !Immune`.
- Neither reference mod has a timed version. If one is built after all: by the table below
  it has to be the second way (created destructible, switched off after the add), and the
  flag has to be restored at load for tracked grids that still have it off.

- **Measured (phase 6 spike):** dumpsters (90 blocks) dropped from 300 m, hitting the ground
  at about 77 m/s. The first three the same in nine runs, the others in two to five.

  | Created | Then | Blocks left of 90 |
  |---|---|---|
  | destructible | nothing | 16 |
  | `DestructibleBlocks = false` in the builder | nothing | 90 |
  | false in the builder | set to true while falling | 90 |
  | destructible | set to false right after the add | 90 |
  | destructible | false after the add, true while falling | 7 |
  | destructible | false after the add, landed unharmed, true, lifted 3 m and thrown up at 77 m/s | 19 to 46 |
  | destructible | false after the add, true while falling, moved up 300 m by `SetPosition` in the fall | 6 |
  | destructible | false after the add, landed unharmed, true, velocities zeroed and moved up 300 m by `SetPosition` | 90 (fell at 76.7 m/s) |
  | the same grid | moved up 300 m a second time | 90 |
  | the same grid | thrown up at 77 m/s instead | 9 |
  | destructible, never switched off | set down from 3 m, velocities zeroed and moved up 300 m by `SetPosition` | 5 |

  - **A grid created with the flag off in its builder never takes collision damage again,**
    whatever the flag says later. `MyGridPhysics` installs its break handlers only in its
    constructor, and only when `BlocksDestructionEnabled` is true at that moment;
    `MarkBreakable` on activation has the same condition. The grid gets a new
    `MyGridPhysics` only from `RebuildGrid`, which is private and runs at init and on splits.
    By the code the immunity ends at the next world load, when the grid is built again from
    its saved flag. MES and LiteNPCSpawner both set the builder field
    (`GeneralManipulations`, `Manipulations`), so their "indestructible" grids are in this
    state.
  - **Protection that can end:** create the grid destructible and set
    `((MyCubeGrid)grid).DestructibleBlocks = false` in the same tick it is added. The
    handlers are in place, and the deformation and damage code reads the flag each time
    (`PerformDeformation`, `ApplyDeformation`, `MySlimBlock.DoDamage`), so the grid is
    protected while the flag is off and breaks again once it is on.
  - Not explained: a grid that landed hard while protected, was switched on and then moved
    up 300 m by `SetPosition` took no damage in its next fall, twice in a row. Thrown up by
    velocity it broke, a grid with the same history that was thrown first broke, and a
    never protected grid moved the same way broke. So damage does come back, but not in
    every case at once. A reading of the code that fits, not shown: `MarkBreakable` on
    `Activate` is skipped while the flag is off, so a protected grid that the game moves to
    another physics cluster comes out unmarked and stays so until its next activation with
    the flag on.
  - Weapon and grinder damage were not tested in either state.
  - Protection does not keep wheels and rotors on: `CheckSafetyDetach` does not ask the
    flag, so a rotor, piston or wheel still comes off when its constraint is pulled too
    far. A landing gear's break force is fixed.
  - Grids split off a protected grid start with the flag on (`CreateGridForSplit` does not
    copy it).

## Terrain sampling (design §5.2)

- `MyPlanet.GetClosestSurfacePointGlobal(ref Vector3D)` calls
  `MyPlanetShapeProvider.ProjectToSurface`: the point is projected along the line to the
  planet's centre onto the height map (bicubic sample). So "closest" is not the nearest
  point of the surface but the one straight below or above.
  - It is a function of the height map files alone: no cache, nothing loaded or generated.
    By its code it would be safe on any thread; the engine still asks it on the game thread
    only (*Background work*), within the sample budget. It ignores voxel edits (dug holes, craters, voxel hands), which
    live in the storage above the height map. Ore does not change the surface.
  - On a planet that failed to load it returns the planet's centre. `PlanetTerrain` refuses
    a planet without a generator or with a `MinimumRadius` of 0; the planner fails a spot
    whose heights are no number.
  - **Cost:** 100,000 samples in 11.0 ms, 0.11 µs each.
  - **Precision:** asked from two heights above the same spot, the surface points were
    0.002 m apart and 0.0007 m off the radial line. The largest height step over 1 cm of
    ground was 0.0108 m, so heights are good to about 1 cm.
  - **The float lattice.** Input and output are float `Vector3` relative to the planet's
    centre. On a 60 km planet a returned point lies on a lattice of 3.9 mm steps (7.8 mm
    above 65,536 m from the centre), so a height carries up to about 7 mm of noise, and two
    points 1e-10 m apart can give heights millimetres apart. The plan checker therefore
    allows 0.02 m on a real planet, and a plan repeats only from the exact same site
    vector: planning again from the surface point under it moves every sample by about a
    millimetre.
- **It does not see `SurfaceDetail`.** That is part of the voxel signed-distance function
  only: extra height, added where the height map's own slope at a point is over a start
  angle, nothing at that angle and in full a transition further. From
  `PlanetGeneratorDefinitions.sbc`: start 30° on EarthLike, Alien, Mars, Moon, Europa and
  Titan (transition 5° to 10°, scale 1 to 15 m), 40° on Pertam, and 8° on Triton
  (transition 100°, scale 7 m: at most 0.03 m at 10°, 0.13 m at 15°, 0.27 m at 20° and
  0.45 m at 25°, times the detail texture's value, which was not read). There the real
  ground is higher than the query says.
  - That slope is the map's at one point; the planner's is a fit over a footprint. A
    footprint fitted at 20° to 25° holds a point over 30° in 7 % of cases on EarthLike
    (15 m footprint), 19 % on Europa and 92 % on the Moon (57 % even at 10° to 20°). So on
    steep ground, and on the Moon and Triton from moderate slopes on, a piece can stand a
    few decimetres into the real ground. Accepted; authors keep it small with `MaxSlope`.
- **What a grid collides with** is a mesh made from the height map: a dual-contouring
  mesher over 8-bit density on a 1 m lattice at the finest level (`UseLod1VoxelPhysics` is
  off), then decimated for physics (EarthLike: plane threshold 0.02, edge threshold 0.04).
  The density's zero level is the queried surface, without a half-voxel shift.
  - **Measured** (in-game case `example-clusters-planned`, EarthLike) with
    `MyPlanet.GetIntersectionWithLine(ref LineD, out Vector3D?)`, a line from 20 m above to
    20 m below the queried point. It works on a server with no player near. Its line is a
    single-precision one from the planet's corner, so a single value is good to about
    1.5 cm. Meshed ground above the queried ground:

    | Ground | Points | Difference |
    |---|---|---|
    | around the sites, slope under 5° (5 places) | 245 | -0.020 to 0.015 m, mean -0.004 m |
    | 5° to 10° (3 places) | 147 | -0.023 to 0.014 m, mean -0.005 m |
    | 10° to 25° (1 place) | 48 (1 not met) | -0.016 to 0.009 m, mean -0.006 m |
    | under static pieces | 100 | -0.017 to 0.007 m |
    | under dynamic pieces | 120 | -0.017 to 0.010 m |
    | spots of 13.9°, 14.9°, 16.3°, 17.7° and 19.9° | 245 | -0.020 to 0.010 m |
    | a spot of 29.9° | 49 | -0.014 to 0.004 m |
    | 32.9° | 49 | -0.016 to 0.119 m |
    | 35.9° | 49 | 0.357 to 4.470 m, mean 3.1 m |
    | 39.9° to 59.9° (4 spots) | 196 | -0.008 to 4.901 m |

  - So up to 30° the meshed ground is the queried ground, to within what can be measured,
    and from 30° on the surface detail comes in. This is the mesh of the finest level, not
    the decimated one physics uses; some centimetres more are possible there. Not measured.
- **The sample grid's step** (`GroundSamples.StepFor`): the height maps have 2048 pixels a
  side on every planet, so a small planet's relief is finer. Between samples 5 m apart,
  ground under 10° leaves the straight line between them by 0.07 m in the worst 1 % of
  spots on EarthLike, and by 0.32 m on the Moon. The miss grows with the square of the step
  and shrinks with the radius, so the step is `5 m · sqrt(radius / 60 km)` within 1 to 5 m:
  5 m on EarthLike, Mars and Alien, 4.1 m on Triton, 3.5 m on Pertam, 2.0 m on the 9.5 km
  moons (the Moon then 0.05 m). A 300 × 30 m bridge takes 61 × 7 samples on EarthLike and
  153 × 17 on the Moon.
- **The planet's curve is ignored within a cluster** for where pieces lie in relation to
  each other: gaps, overlaps and line steps are worked out on a flat map at the site
  (`MapFrame`). That is off by up to 0.07 mm per metre at 500 m from the site on a 60 km
  planet, and 2.8 mm per metre on a 9.5 km moon; ground higher or lower than the site adds
  its height difference over the planet's radius (50 m: 0.8 mm per metre on the planet,
  5 mm on the moon). Heights are measured along the up at a piece's pivot, so level ground
  reads as dropping towards the ends of a long piece: 150 m from the pivot 0.19 m on a
  60 km planet, 1.2 m on a 9.5 km moon.
- **Up and gravity.** The planet's centre is `WorldMatrix.Translation` =
  `PositionComp.GetPosition()` = `WorldAABB.Center`. A planet's gravity points exactly at
  its centre. Natural gravity is the sum over all planets in range, so "up" away from the
  centre is gravity's up only where no second planet's gravity reaches, which is true in
  the default star system. `PlanetTerrain` takes up as away from the centre.
- **How rough EarthLike is** (test world, 60 km): of 4000 random 30 m squares 48 % were
  over 27°, and of 200 random places the example's `Works` could be planned at 34, its
  `Farm` at 26 and its `Paddock` at 8. The director must expect most candidates to fail.
- **Test world's planet:** generator `EarthLike` (`planet.Generator.Id.SubtypeName`),
  radius average/min/max 60000/59400/67200 m. `HasAtmosphere` is the planet's saved flag:
  it has one, not that it can be breathed.
- **It works on an empty dedicated server** (checked by the in-game case
  `planet-surface-query`, phase 2): with no player in the world, on the first ticks after
  load, `GetClosestSurfacePointGlobal` returns real terrain heights (eight points around the
  planet, all between `MinimumRadius` and `MaximumRadius` and not all equal), and
  `MyAPIGateway.Physics.CalculateNaturalGravityAt` returns gravity pointing at the planet's
  centre. Neither needs loaded voxel physics or a nearby player.
- The mod whitelist allows `MyPlanet` with `AverageRadius`, `MinimumRadius`, `MaximumRadius`,
  `GetClosestSurfacePointGlobal(ref Vector3D)`, `GetIntersectionWithLine`, `Generator.Id.SubtypeName`,
  `HasAtmosphere`, `WorldMatrix` and `PositionComp.WorldAABB`; planets are found
  with `MyAPIGateway.Entities.GetEntities(set, e => e is MyPlanet)`.
  `System.Diagnostics.Stopwatch` compiles in a mod too.
- **How others probe the ground.** The game's planetary encounters and economy outposts
  (`MyPlanetSurfacePlacement`) take 3 samples on a fixed 15 m circle and the prefab box's
  corners, 7 in all, and refuse a corner whose ground lies more than 14.2° above or below
  the centre as seen from it (`Dot > 0.245`); nothing inside the box is sampled and there
  is no height limit. Outposts are sunk by a fixed 0.25 m. 8 candidates around the player,
  the first that passes. MES and LiteNPCSpawner sample along 8 or 6 rays every 10 m out to
  40, 70 or 100 m by size class and refuse a height more than 2.5 m off the centre's; only
  the group's first prefab is tested. None of them looks at voxel edits or sets a dynamic
  grid directly on the ground (the game drops ships from a deploy altitude). What they
  have and the planner lacks: voxel material, water (MES), boulders and trees (the game
  clears vegetation over twice the box's half-diagonal).

## Planner (design §5.2, §5.3)

- **The order of draws is fixed,** since a recorded seed must keep its meaning; recorded
  texts in the unit tests and in the in-game case pin it.
  - *Roll* (`ClusterRoll`, a generator from `Seeds.Mix(seed)`): the plan seed, the loot
    seed; then per slot: one whose conditions fail draws nothing; else one `NextDouble` for
    `Chance` (always, also at chance 1, also the anchor); if that fails nothing more; else
    the count, then per piece its pool pick, its pose, its yaw and straight after it that
    piece's own slots. A pose is one `NextDouble` by weight, and only for a structure with two
    or more poses in a slot whose `Poses` isn't false. A yaw is one `Next(count)`, and only in
    a slot whose `Yaw` has two or more numbers.
  - A structure rolled alone (`ClusterRoll.RollStructure`, phase 6) draws the two seeds,
    its pose by the same rule and then its own slots. The same
    seed therefore gives its slots other rolls than they get under a theme's anchor.
  - A pool pick draws one `NextDouble` per pool it passes through, also when only one entry
    is left, and none for a pool with nothing to draw from. The entries count in list order
    with "nothing" last, weights summed as doubles; a draw that falls past the end through
    rounding gives the last entry. An entry without a `Weight` that names a pool counts with
    the sum over that pool (`PoolPick.WeightOf`), its `NothingWeight` last. Working it out
    draws nothing.
  - *Plan* (`PlanJob`, a generator from the plan seed): the anchor's heading per try;
    Scatter per try the start on the parent's middle line, the direction, the gap, then
    the heading if it is random; a line's first piece by `Offset` its heading if it is
    random; a line per further piece the gap, also when its first piece at an `Offset` found no
    room. Before 25 December 2026 such a line drew nothing more, so a seed noted down for a cluster
    with one gives another plan since.
- **A turned pose is a `StructureDef` of its own** under the same key, a copy made and measured
  at load (`PoseDef.Structure`). The roll puts it into `RolledPiece.Structure`, so the plan, the
  spawn and the loot need to know nothing about poses. The registry holds the structure as
  built only, and so does every record of a cluster.
- **A yaw drawn from several** is in `RolledPiece.Yaw` and `PlannedPiece.Yaw`, null where the
  slot has only one. `Yaw` of the placement is then the first of `Yaws`, and the axes of a
  fixed pin are worked out from that, so `PlanJob.Local` takes the drawn yaw and works them out
  again. Whoever reads the yaw of a placed piece takes `piece.Yaw ?? placement.Yaw`.
- **The seed is stirred first** (`Seeds.Mix`, the last step of MurmurHash3). What
  `System.Random` gives depends on its seed in a straight line: through the plan seed the
  plan generator's second draw moved by 0.035 from one seed to the next and its third not
  at all in three digits, so seeds 1, 2 and 3 put the first scattered piece on nearly the
  same spot.
- **Taking back.** When a required slot of a placed piece fails, the piece and everything
  placed or dropped under it since are removed. They are the end of both lists, so no
  index changes (`TakeBack`). A line is the exception: its pieces are all placed before
  their own slots, so a later piece whose required slot fails is taken out of the middle,
  and the indexes after it are renumbered (`TakeOut`). So is the first piece of a line at an
  `Offset`; the next of the line then has its index, which every `Line` names already. The generator is not
  wound back: what a failed spot drew stays drawn.
- **"Nothing"** outside a line means one piece less. In a line it is a gap as long as the
  last real piece rolled before it, whether that one could be placed or not. The anchor and
  a line's first piece are picked among real entries only, at every pool level.
- **Angles** are doubles in radians from `Math.PI` (`Headings`). `MathHelper.Pi` and
  `MathHelper.TwoPi` are float and would put float error into every recorded draw. The
  game has double helpers too (`MathHelper.ToRadians(double)`, `MathHelperD`), but they
  multiply in another order than `Headings.FromDegrees` and would move every recorded plan
  in its last digits, so the planner keeps its own.
- **Other float traps:** a `Vector3D` narrows to `Vector3` silently where a `Vector3` is
  expected, and loses its precision far from the origin; `BoundingBoxD.GetCorners()` is
  marked obsolete (a warning in the build), a piece's float box gives its corners with
  `BoundingBox.Corners`; `MyOrientedBoundingBoxD.Intersects` counts touching boxes as
  intersecting, so two boxes compared in 3D are each shrunk by 0.5 mm a side.
- **Room is asked for twice** (`StandClear`): with the level rectangle before any ground is
  sampled, which costs nothing, and for a piece without a static grid again as it lies.
  Two pieces that both lie on the terrain are skipped in the first check and compared in
  3D in the second (design §4.2): seen from above their leaning outlines overlap on any
  slope even when the pieces only touch, which dropped every second car of a row.
- **1 mm tolerances meet.** A lying piece may reach `MapRect.Tolerance` further from its
  pivot than `PieceStand.ReachOf` works out, and `ReachOf` includes it; without that a
  plan's `Radius` could come out 1 mm over the `RadiusBound` it was rolled with.
- **A limit on samples.** A side gets 10001 samples at most and a piece 100000
  (`GroundSamples.MostPerSide`, `MostForOnePiece`); a piece over it fails with a reason
  before anything is sampled. A footprint of kilometres from a mistyped override would
  otherwise hold the game thread for one step, since a single piece is never split over
  ticks.
- **Reasons** name a structure by its key (`Scrapyard/Hangar`), as slots are named, and
  give distances to the millimetre, the tolerance of every gap.
- **The budget is no part of the result.** The job's work is an iterator that yields after
  every spot tried; `Step` runs it until the samples of this call reach the budget. A test
  holds that a job stepped with 1, 7 or 64 samples gives the same plan.

## Creating grids (design §6.1)

**The route as built (phase 6):** `MyAPIGateway.PrefabManager.SpawnPrefab` from a
placeholder prefab of the engine's own. These notes named
`CreateFromObjectBuilderParallel` with `RemapObjectBuilderCollection` and `AddEntity` as
the route before; the spike's numbers below decided against it, and the engine calls none
of the three.

- Copy: `PrefabLoader.Acquire` gives the content prefab's own `CubeGrids`; `PieceBuilder`
  clones each (`Clone()`), removes blocks and resets fields on the clone, on a worker
  (`MyAPIGateway.Parallel.Start`). The definition's own builders are never changed.
- Placeholder: `MyPrefabDefinition.InitLazy(new MyObjectBuilder_PrefabDefinition { CubeGrids =
  clones })` on one of 30 empty prefabs the core mod ships (`PlaceholderPool`), on the game
  thread; `Unload()` on it once the game has called back.
- Spawn: `SpawnPrefab(list, placeholderName, position, forward, up, ...,
  SpawningOptions.UseOnlyWorldMatrix, ownerId, callback)`.
  - With `UseOnlyWorldMatrix` each grid's matrix becomes `grid * inverse(reference) *
    world`, where the reference is the first grid with the most blocks in the array as it is
    then. The bounding sphere is not used. So `world` is the matrix that grid shall have:
    its `ToPiece` times the piece's planned matrix.
  - With an owner id every block gets `Owner` and `ShareMode = Faction`. A block keeps
    `Owner` only if it has a Computer component and the identity exists.
  - **`SetAuthorship` stays off** (since 21 December 2026). It sets `BuiltBy`, which counts
    the block against that identity's limits, and all NPC identities of a world share one
    budget (`NPCBlockLimits.Pirate`, world setting `PiratePCU`, 25,000 by default). An
    average example cluster takes about 2,700 of it (calculated), so nine or ten used it up
    and the game's cargo ships, encounters and drones stopped (read, not seen in a world).
    `PieceBuilder.Reset` clears `BuiltBy` too: a prefab saved in a world can carry the id of
    a player, who would pay for the wreck. The game itself drops an id it does not know.
  - A block with builder 0 is charged to nobody (read, `MySlimBlock.AddAuthorship`), and
    taking its ownership does not change its builder. So a claimed wreck counts against no
    player's limits, as before. Clusters that stood before the change keep their builder
    and keep counting until they are removed.
  - Two effects of builder 0 (read). The game corrects a grid's own PCU figure for a block
    that stops or starts working only when its builder exists
    (`MySlimBlock.m_componentStack_IsFunctionalChanged`), but subtracts the current value
    when the block goes. So the figure of a damaged or repaired wreck can be off until the
    world is loaded again. The game charges nobody by it. It shows it, and can use it to
    limit what it sends to a client, which is off (`DYNAMIC_REPLICATION_RADIUS`). A projector
    on a wreck also projects without the check and charge for its builder, even once a player
    owns it (`MyProjectorBase.InitializeClipboard`). No example prefab has one. Where
    projection limits matter, take projectors out with processing rules.
  - Only the console version, with global block limits, checks a loaded world for more than
    50,000 PCU without a builder (read, `TestUncountedPCUs`, `IsIgnorePcuAllowed`).
  - "Remove owner" on the admin screen deletes an identity that has built no block. The
    founder of the owner faction can be one now.
  - Ids are remapped by the game over all grids together (grid and block entity ids,
    `TopBlockId`, `RotorEntityId`, connector ids, toolbars). Not remapped: a landing gear's
    `AttachedEntityId` and a cockpit's `Pilot`, which `PieceBuilder.Reset` clears; and the
    entity `Name` is kept when no live entity has it, so it is set null.
  - It clones the builders and creates the grids on a pool thread and adds all of them in
    one game-thread completion, which then calls back. It reads `definition.CubeGrids`
    several times on that thread, so the placeholder must stay filled from the call to the
    callback.
  - It does not look for disconnected parts and tests no static grid for support.
  - The list it fills is in the order of the builders (read, `CreateGridsFromPrefab`): each
    grid is added as it is created, and one that came out with no block is left out. So
    with as many grids in the list as builders, the list's index is the builder's, and
    `BuiltPiece.PrefabIndex` turns it into the prefab's (phase 7).
- Mechanical links attach in the first update after the base grid is in the scene, and the
  top block must be known by id then; otherwise the server clears `TopBlockId` and the link
  is lost for good. `SpawnPrefab` adds all grids of a prefab in one step, so they attach.
- A marker before creation (read for phase 7, not built: the engine marks no grid, *Mod
  storage*): a `ComponentContainer` holding a `MyObjectBuilder_ModStorageComponent` on each
  grid builder, with component `TypeId` `"MyModStorageComponentBase"`. LiteNPCSpawner does
  exactly this (`Utilities.SetModStorageValue`). `PieceBuilder.Finish`, the empty step left
  for it in phase 6, was removed in phase 7: nothing is written into a builder. `PieceHandle`
  tells the tracker of the grids in the spawn's callback instead (*Grid ownership and
  tracking*).
- Budget by block count per tick (the blocks of a piece's grids as they spawn), recorded at
  load.
- **What the reference mods do with a prefab, and what sharing one can do** (read, not
  run). It matters only where the engine and another spawner use the same prefab.
  - MES reads `CubeGrids` when it spawns (`PrefabContainer.InitializePrefabForSpawn`, on
    the game thread, which loads the file if it is not loaded), clones into one of its 30
    placeholders and never unloads the original: every prefab it has spawned stays in
    memory for the session. It changes nothing the engine reads. The engine freeing a
    prefab costs MES another read at its next spawn. MES asks `CubeGrids` three times in a
    row; an unload by the engine's worker between two of them would give it null (below).
  - LiteNPCSpawner edits the definition's `CubeGrids` in place, calls `SpawnPrefab` by the
    prefab's own name, and calls `MyPrefabDefinition.Unload()` in the callback so that the
    next use reads the file again. That races when the same prefab is spawned twice at
    once, and reads the prefab on every spawn. The engine, reading such a prefab between
    the edit and the callback, would clone the edited builders: with another block count
    `PieceBuilder` refuses the piece ("not as it was measured at load"); with the same count
    it spawns LiteNPCSpawner's changes to the blocks (the grid's own flags are reset). A
    clone made on the worker while LiteNPCSpawner edits on the game thread can throw, and
    the piece fails. Its `Unload()` while the engine holds the prefab takes the array from
    the definition, not from the engine, which keeps its own reference. But a second piece
    of the engine that asks for the prefab while the first still holds it finds it not
    loaded and fails (`PrefabUnreadable`); once nobody holds it the file is read again.
  - The other way round: the engine edits no builders but its own copies. It does unload,
    on its worker, the prefabs of a file it made the game load, when its last use of the
    file ends. Someone who took such a prefab up meanwhile and is spawning it (the game's
    spawner reads `CubeGrids` several times on its thread) then gets the file read again:
    LiteNPCSpawner's edits would be gone from that spawn, and in the getter's race below
    the reader gets null. The window is the 1 to 4 ms of a clone. And reading a prefab
    whose file holds others reloads those too (below): a prefab someone else had loaded
    and edited gets new builders.
- Prefab loader races: the `CubeGrids` getter is "if not initialised, reload; return the field",
  so an `Unload()` on another thread in between returns null. `ReloadPrefabsFromFile` works
  per **file**: it runs `InitLazy` on every prefab the file holds, loaded or not.
  `Unload()` drops the array of the one definition. Go through
  one serialized loader with a use count; take the array reference into a local
  before cloning.
- Prefab loading: `MyPrefabDefinition.CubeGrids` loads lazily; the first access parses the prefab
  file on the calling thread (`MyDefinitionManager.Static.ReloadPrefabsFromFile`).
  - Design: read every prefab at session load, record bounds and block counts, then call
    `MyPrefabDefinition.Unload()` (clears `m_cubeGrids` and the bounds, sets `Initialized`
    false). At spawn time, read it again on the background worker.
  - Size: the 208 planetary prefab files are 49 MB of XML (largest 1.6 MB). Parsed builders take
    several times that in memory.
  - **Measured (phase 4, in-game case `prefabs-readable` and a one-off run):** reading the 17
    prefabs of the example mods from XML (2.4 MB, 4869 blocks) took 1.5 s on the game thread
    at session time. The whole content load of the two example mods, reading, measuring and
    validating included, takes 1.6 to 2.4 s (the game log's "content loaded in" line over
    several runs); the measuring itself is not noticeable in it. By size the reading is about
    30 s for the old mod's 49 MB, the first time; the game then keeps a binary copy of each
    file next to it (`<file>.sbcB5`) and reads that
    from then on, without comparing dates. The mod folders are links into the repository, so
    these files appear there, and an edited `.sbc` is ignored while its cache exists;
    `tools/Run-Tests.ps1` deletes them before a run.
  - `CubeGrids` parses on the calling thread without a lock. A file that fails to load throws
    (`NullReferenceException`); a prefab without grids returns null from `CubeGrids`.
  - After `Unload()`, `Initialized` is false and `CubeGrids` reads the file again.
  - **`Unload()` gives the memory back** (25 December 2026, the 206 prefabs of the converted content
    on the dev server, run `2026-12-25T22:42:30.2706010Z`, asked from the
    test host, as a mod has no `System.GC`). With all of them
    loaded the managed heap grew from 181.2 to 207.5 MB, and after `Unload()` it was back at
    181.2 MB, four times in a row. Reading and dropping each ten more times left it there. So the
    prefabs take 26 MB, about half their 50 MB of XML. The process itself moved between 728 and 775 MB.
    Reading one from its binary copy took 0.26 ms at the median, 1.7 ms at the 95th percentile and
    13.5 ms at most. The whole content load took 17.5 s, with the binary copies deleted before it.
    No prefab was still loaded after it. The patch and the figures are `Memory1` in the work folder
    `SY-Phase12-Part3-Work`.
  - Reading a prefab on a background thread: the game's own `SpawnPrefab` does it
    (`CreateGridsFromPrefab` runs inside `Parallel.Start`), and the engine has done it in
    every spawn since phase 6 without trouble (*Placeholder prefabs*, below).
- Static grids: keep each grid's `IsStatic` from the prefab, and leave `IsUnsupportedStation`
  false.
  - All 208 current planetary prefabs: at most one static grid each, never a small grid;
    vehicles, aircraft, dumpsters and excavators have none.
  - Reference mods: MES forces `CubeGrids[0].IsStatic = true` for planetary installations unless
    `DoNotForceStaticGrid` (it assumes the base is listed first). LiteNPCSpawner's
    `ForceStaticGrid` sets every grid static, rotor tops included. Old Scrapyard only spawned its
    core as an installation; every building came through spawners with the prefab's own flags.
  - `ForceStatic` base grid: the grid that is not the top part of any mechanical connection.
    Rotors, hinges, pistons and wheel suspensions all derive from
    `MyObjectBuilder_MechanicalConnectionBlock`, whose `TopBlockId` (`long?`) is the entity id of
    the attached top block. The grid holding that top block is a child; the base is the single
    grid that is nobody's child. More than one
    such grid is a validation error.
  - `MyCubeGrid.ShouldBeStatic` runs only after a split, a copy or a convert request, not
    at spawn. `MyCubeGrid.CreateSplit` (behind `IMyCubeGrid.Split` and `SplitByPlane`) asks
    it for every static grid; the disconnect path asks it only when `StationVoxelSupport`
    is off. A piece touching terrain stays static, one that doesn't becomes dynamic.
  - Its test is any voxel content at all in the block boxes grown by 0.12 m
    (`GetVoxelContentInBoundingBox_Fast(...).Item2 > 0`; these notes said "over 10 %"
    before), which by the density formula reaches some way above the surface. It asks the
    voxel storage, not the height map. Before that it returns false when the grid's box
    is in no voxel at all, and true for `IsUnsupportedStation`.
  - After the disconnect check (`DetectDisconnectsAfterFrame`, which `PieceHandle` calls
    for a grid that spawned with fewer blocks than its prefab has) the largest part stays
    the grid; each other part becomes a new grid if it can have physics, else its blocks
    are deleted. A new grid gets `IsStatic`, `IsUnsupportedStation` and `IsNpcSpawnedGrid`
    from the old one and keeps the blocks' owners; it does not get `DestructibleBlocks`,
    `Immune`, the display name or the component container, so no mod storage either. With
    `StationVoxelSupport` off, the original static grid and each new one are then tested
    as above. The check runs whatever `DestructibleBlocks` says. On a dynamic grid a part
    with over 40 % of its blocks inside voxels is deleted. (These notes said the
    parts come some frames after the grid. Run in phase 7: with the check asked for in the
    spawn's callback, the part came in the same frame, *Grid ownership and tracking*.)
  - `IsUnsupportedStation = true` skips that check and keeps every piece static.
  - Pieces of more than 1024 blocks that still overlap terrain keep their current state without
    a per-block check.

- **Measured (phase 6 spike, Torch dev server, dedicated, three runs with the three routes in
  every order, three creations per prefab and route).** A tick is 16.67 ms; the server sleeps
  up to that length, so only an overrun shows, and an overlong tick is followed by a short
  one. Prefabs: truck (512 blocks, 1 grid), hangar (537 blocks, 1 grid), rail bridge (2062
  blocks, 18 grids).

  | Route | Truck | Hangar | Rail bridge | Ready after |
  |---|---|---|---|---|
  | `CreateFromObjectBuilderParallel` | 27 to 32 ms | 23 to 28 ms | 45 to 56 ms | 1 tick |
  | `SpawnPrefab` | 17 to 21 ms | 18 to 23 ms | 22 to 29 ms | 2 ticks; 7 for the bridge |
  | `MyEntities.CreateAsync` | 17 to 20 ms | no overrun | 17 to 34 ms | 3 ticks; 7 to 16 for the bridge |

  (longest tick of each creation, the first use of a prefab left out)
  - `CreateFromObjectBuilderParallel` blocks the game thread for the whole init: the tick
    that starts it is 7 to 15 ms too long for a 500-block grid and 30 to 40 ms for the
    bridge, every time. The game waits for all outstanding init work inside the same tick
    (`MyEntities.DrainOutstandingEntityInitWork`), so "parallel" only means that several
    grids are built side by side.
  - The first creation of a prefab's block types costs far more, once: 200 to 540 ms. With
    `CreateFromObjectBuilderParallel` that lands in one game tick (541 ms for the truck, 313
    for the hangar). With the other two it stays on their worker: the grids are ready three
    ticks later than usual and no tick is long.
  - `SpawnPrefab` and `CreateAsync` leave the game thread only the adding. For 18 grids that
    is 5 to 11 ms (`AddEntity` calls timed directly), for one grid 1 to 2 ms. `SpawnPrefab`
    adds all grids in the tick of its callback (22 to 29 ms for the bridge); with
    `CreateAsync` the handlers arrive over several ticks and the mod adds when the last one
    is in.
  - Cloning the builders takes 0.7 to 1.6 ms for 500 blocks and 2.4 to 9.4 ms for the bridge;
    the id remap at most 0.2 ms. `SpawnPrefab` does both on its worker; for the other two
    routes they belong on ours.
  - `MyEntities.CreateAsync` passes the whitelist and its handlers arrive on a dedicated
    server. The game hands the results out only `if (MyMultiplayer.Static != null)`
    (`MyEntities.UpdateAfterSimulation`), and an offline world never starts a lobby
    (`MySession.StartServerRequest` runs only when online), so by the code the handler never
    comes there. Not tried in a game client.
  - `SpawnPrefab` read each prefab's file on its worker in these runs (the first use), without
    trouble.
  - All calls the phase needs pass the whitelist analyzer: `MyEntities.CreateAsync`,
    `MyCubeGrid.DetectDisconnectsAfterFrame`, `MyCubeGrid.DestructibleBlocks`,
    `MyGamePruningStructure.GetClosestPlanet`, `MyPlanet.PrefetchShapeOnRay`,
    `Parallel.Start(Action, Action)`, `IMyFactionCollection.TryGetFactionByTag`.
  - About the two routes not taken: `CreateFromObjectBuilderParallel` never calls back when
    the grid's `Init` throws (the game logs `ERROR Entity init`), and an entity whose id is
    in use is dropped. `CreateAsync` constructs the entity on the game's creation thread,
    so `OnEntityCreate` is raised off the game thread; a mod can't run the synchronous
    create on a worker of its own, because `VRage.MyEntityIdentifier` is not whitelisted.
    The `SpawnPrefab` overload without an owner id passes the angular velocity as the
    linear one too.
- **What a mod sees of a grid that `SpawnPrefab` makes.** The grid is constructed and
  initialised on the game's pool thread: `OnEntityCreate` and the `Init` of a mod's game
  logic for the grid and its blocks run there, off the game thread. `MyEntities.Add`, and
  with it the entity-added event, runs on the game thread, for all grids of the prefab in
  one step and before the engine's callback. A handler of entity-added therefore sees a
  grid before the handle knows it has come. The tracker listens to no such event:
  `PieceHandle` tells it of the grids in the callback (*Grid ownership and tracking*).
- **What `PieceBuilder.Reset` leaves as the file has it:** `Handbrake`, `DampenersEnabled`,
  `IsPowered` (the grid's power switch), `Editable` (false stops players building on it),
  `playedTime`, `DisplayName`, `OxygenRooms`, `Skeleton`, `TargetingTargets`, and every
  block's own state: scripts, timers, warheads, overrides (*Gotchas*, "Things the old
  pipeline neutralised"; not decided, phase 12). `InitLazy` itself sets `CreatePhysics` and
  clears the mirror planes. `Clone()` is a ProtoBuf round trip: only `[ProtoMember]` fields
  come through. A gear left `IsLocked` with no attached id would lock to whatever it finds,
  and one with a stale id never relocks and asks every 100 frames; `Reset` unlocks both.
- **Owner 0.** The game sets owners only when the owner id is not 0. `SpawnRunner` passes
  on whatever it is given: with 0 every block keeps the owner the prefab's file has. The
  callers of phase 6 never pass 0 (`OwnerCheck`, `CommandServer`); a later caller must not.
- **Placeholder prefabs (phase 6, task 4 spike, dedicated server, one run).** The engine
  puts a piece's edited clones into a prefab of its own with
  `MyPrefabDefinition.InitLazy(new MyObjectBuilder_PrefabDefinition { CubeGrids = clones })`
  and spawns under that name, as MES does. A content prefab's definition is only read.
  - A prefab without grids in a mod's file is a definition the game accepts; its
    `CubeGrids` is null and it never becomes `Initialized`. 30 of them in one file.
  - The game's definition loader follows a directory junction inside a mod's `Data`
    folder, as the script loader does: the testing mod gets the core's file that way.
  - `InitLazy` needs nothing in the builder but `CubeGrids`. It keeps the given array
    (the same object). On the game thread: 0.04 ms for the truck or the hangar (512 and
    537 blocks), 0.17 ms for the rail bridge (18 grids, 2062 blocks). Called on a worker it
    worked as well, and the spawn from it was right; there is no need to.
  - `Unload()` on the placeholder takes no measurable time and leaves it not `Initialized`.
  - Spawned from a placeholder and by its own name, a prefab gives the same grids: block
    count, static flag, entity name, custom name, display name, owner and builder of the
    blocks, and position (0.0000 m and 0.00000 on the axes against the expected matrix,
    for the fence, the truck and each of the harvester's 6 grids, which were one
    mechanical group afterwards). Nothing of the placeholder shows on a grid.
  - Two placeholders filled from the hangar with one and three blocks removed and spawned
    in the same tick gave 536 and 534 blocks. The hangar's own definition kept its 537.
  - A placeholder unloaded and filled with another prefab spawned only the new one.
  - A grid with no blocks: left in the array, the game hands back one grid less (5 of the
    harvester's 6) and no further grid was found in the world. Left out of the array, the
    other five stand exactly at `ToPiece * world`, with the reference grid computed over
    the grids that are there. So an emptied grid is left out. What becomes of the entity
    the game creates for an empty grid in the array was not found out.
  - **An entity name from the prefab is kept:** the fence's grid has `<Name>` in its file,
    and every spawn of it had that same entity name. The builder's `Name` is set null.
  - **Reading a prefab again is cheap.** `PrefabLoader.Acquire` on a worker for a file
    that is not loaded, with the game's binary copy present: 0.5 to 0.7 ms for the truck,
    0.5 to 1.2 ms for the hangar, 1.6 to 1.8 ms for the rail bridge (959 KB of XML).
    Cloning took 0.6 to 0.9 ms for the truck and 2.4 to 3.7 ms for the bridge. The first
    read of a file in a fresh install, from XML, is the slow one (*Prefab loading*).
  - First use in a session is slower for either route: the callback came 3 ticks after the
    call for the fence, 20 for the hangar, 31 for the truck, 35 for the harvester and 38
    for the bridge; in the second wave it came after 0 to 2 ticks.
- **A turned pose in the world (phase 12, in-game case `poses-stand`).** The example's content is
  loaded again with `<Pose Roll="90" />` on the harvester, whose own definition is then rolled,
  planned and spawned. Its 6 grids stood within 0.01 m of the plan in the tick the job ended, with
  the right side of the harvester as built pointing down. The table has it under the structure's own
  key. So the game's compiler takes `MemberwiseClone`, which makes the definition of a pose.
- **Pieces through the spawn runner (phase 6, task 6, in-game case `pieces-stand`,
  dedicated server, several runs).** One structure as the anchor of a plan of its own, from
  `SpawnRunner.Spawn` to the job's end:
  - Ticks until the job ended, over the runs: fence 2 to 6, truck 6 to 10, harvester 8
    to 15, rail bridge 10 to 21, hangar 5 to 10; two trucks at once 3 to 5 each (the
    prefab had been used).
    That is one tick to start, the build on the worker, one tick to take a placeholder,
    the game's spawn, and the step that sees the grids.
  - Every grid stood at `ToPiece * world` within 0.01 m in the tick the job ended, with
    the block count and the static flag of its measure. The bridge's 18 grids came in
    one tick. The truck's blocks were all built by the faction's founder, who is among
    the grid's big owners; the fence has no owner.
  - 35 fences started in one tick with 5 placeholders free all stood, the last 8 ticks
    after `Spawn`; never more than 5 placeholders were taken.
  - **Landing gears take hold again.** The bridge has four magnetic plates, saved
    unlocked with auto-lock on, as the game's export leaves every gear
    (`MyGridClipboard.RemovePilots` unlocks them when a grid is copied). One is named
    `DeleteThisBlock` and removed. Of the other three, two were locked to another grid
    of the bridge 60 ticks after the spawn and one held nothing.
  - **The hangar loses nothing:** with its `DeleteThisBlock` blocks and Remote Control
    removed it is one static grid of 535 blocks, also 120 ticks later. No example prefab
    falls apart when its blocks are removed, so what `DetectDisconnectsAfterFrame` does
    after a spawn was not seen in phase 6. (Seen in phase 7 with the test prefab
    `Scrapyard Test Split`: *Grid ownership and tracking*, splits.)
  - **A dynamic piece on ground it is not made for is broken by it.** The case first
    put the harvester on a spot the planner would have refused. Within 60 ticks it had
    lost 30 blocks, one of its six grids was gone and another had split off. On a spot
    the planner takes it stays whole, but its grids moved 1.5 to 2.2 m in the first two
    seconds while it settled on its wheels. There is no spawn protection in this phase.
  - **Unload:** a runner unloaded in a running session while the piece was built on the
    worker, while the game was spawning it, or in the tick its grids had come but the job
    had not seen them left no grid in the world and every placeholder free.
  - **A session that ends is another matter** (`MySession.Unload`, read, not run): the
    game first waits for every background task and runs its callbacks, so a spawn it has
    begun arrives; then a dedicated server saves; only then are the mods unloaded. What a
    job had brought into the world by then is in the save, as it is in any autosave made
    while a job runs. A cluster of which only a part is in a save has to be dealt with
    at load. Since phase 7 its record is opened in the callback that brings the anchor,
    so what a job had brought into the world by the save is in the saved record
    (*Persistence*, the cases `half-cluster-saved-first` and `-second`).
  - **Fewer grids than the piece has:** a harvester built with one grid emptied but left
    in the builders gave `the game created 5 of its 6 grids`; the five were closed.
  - **A callback that never comes ends the game.** `SpawnPrefab`'s completion adds the
    grids and then calls a chain: it fills the result list, sets each grid's position,
    raises `MyVisualScriptLogicProvider.PrefabSpawnedDetailed`, sets the properties, and
    calls the caller last. `Parallel.RunCallbacks` has no handler around it. Tried once: a
    handler of that event that throws took the dedicated server down (`FATAL Initializer`
    in the Torch log, the exception out of `MySession.Update`). So a faulty handler in
    any mod ends the server at the next prefab anyone spawns, and there is no state in
    which the grids are in the world, the game runs on and the engine was not told.
    When the game's worker throws instead, the game logs `Could not spawn prefab` and
    still calls back, with the grids it has.
  - **What is left:** a spawn whose worker never ends. The job fails the piece after
    `PieceTimeoutTicks` and the handle logs that it gave up, but its placeholder stays
    taken: the worker may still read it. (These notes said an unload would take every
    other piece's builders away. By `InitLazy` it does not: reading the placeholders' file
    again changes no definition, since the file has no grids. The worker would find its
    own placeholder empty.) The timeout also counts the ticks
    a piece waits for a free placeholder.
  - A job's failed pieces go to the game log when the job ends, one line each.
  - **A loose parent is held until its pinned pieces are in** (phase 8 task 2, in-game case
    `held-parent`, run, three runs). The job keeps a piece held while a piece pinned on it
    is still to come (`IPieceHandle.KeepHeld`, *Planet physics and dynamic grids*). The
    example's truck with the wheelbarrow pinned on it, seed 5, through a factory that
    starts the wheelbarrow 90 ticks late, at angle 2.305 of the spike's curve: the
    wheelbarrow came 93 ticks after the truck; until then the truck was 0.004 m off its
    place at most before each put back; 300 ticks after the job ended the truck was 0.067
    m off it and the wheelbarrow 0.372 m from its authored place on the truck, turned
    10.79° (it settles onto its legs), no block lost: the same in all three runs. The case
    asserts 0.05 m, and 0.45 m and 15°. The same plan without the delay at angle 2.655,
    only logged: the wheelbarrow came 3 ticks after the truck and lay at 43.3°, 25.4°, and
    once fell off the truck (88.7°, 5.5 m off).
  - **The wheelbarrow on the Farm's truck** (`example-clusters-stand`, the handoff's
    point) is held for now too, for the 2 ticks it takes the wheelbarrow to come: the truck
    had moved 0.00 m when it came (0.01 m before). The wheelbarrow still lies at 43.3° on
    the Farm's truck, 0.12 m from its place, in every run: holding the parent does not
    change it. On the truck alone, held, it stood in every run here and in task 1 (where
    one site of three gave 43° held or not).
- **Clusters through the spawn runner (phase 6, task 7, in-game case
  `example-clusters-stand`, dedicated server with no player, several runs).** Jobs 1, 5 and
  9 of the recorded plans (a Farm of 17 pieces, a Works with two harvesters, a Paddock of
  10), each planned and spawned by `SpawnRunner.PlanAndSpawn` and left alone for 900
  ticks. The case writes a line for every piece to `ClusterStands.Actual.txt` in the
  testing mod's storage. The numbers of the loose pieces differ a little from run to run,
  so there is no recorded text to compare with; the case holds them against limits.
  - **Ticks:** 16.7 ms each with nothing going on. The longest tick while a cluster was
    planned and spawned was 18 to 30 ms. The first grid came 4 to 8 ticks after
    `PlanAndSpawn`, the job ended after 9 to 18. `BlocksPerTick` 1000 and `SamplesPerTick`
    500 stay as they are.
  - **Static pieces** (hangar, outpost, fences, trough, crush) had not moved: 0.00 m,
    0.0°, still static.
  - **Loose pieces on the terrain,** with the hold (see *Planet physics and dynamic
    grids*): dumpsters within 0.04 m and 0.1°; the scattered wheelbarrow 0.07 m and 10.9°;
    the harvesters 0.75 to 0.81 m down and 8 to 9°, six grids in one mechanical group,
    1030 blocks. Wheels and rotor parts stay on.
  - **Pinned in the hangar** 0.5 m over the floor (`y=3`): the truck drops the 0.50 m and
    rests level, the wheelbarrow drops 0.61 m and lies at 10.8°. Whether the example
    should place them lower is open.
  - **The wheelbarrow on the truck** came 2 ticks after the truck, which had moved 0.01 m
    by then. It ended 0.12 m from its place on the Farm's truck and 0.36 m on the Paddock's,
    the same in every run. On the Paddock's it lies at 10.8°, on the Farm's at 43°: there
    it has fallen over on the truck's roof.
  - **A piece inside its parent's blocks is broken by them.** The example pinned a
    dumpster to the ground 14 m to the right of the hangar's pivot. The hangar's box
    reaches 20 m to each side, and over that spot it has blocks 2.5 m above its base. The
    hangar stands 0.5 to 0.9 m deep in the ground, so the 2 m dumpster had 2.0 m of room
    in one cluster and 1.5 m in another. There, in three runs of eight, held or not, it
    ended with 29 to 43 of its 87 blocks, five or six parts split off, up to 3.9 m away;
    in the others it stood. Followed tick by tick, it was at 0.7 m/s in the first tick
    after the hold let go and lost its first blocks five ticks later. The planner lets a
    piece pinned to the ground overlap its parent's footprint, as its author asks; it does
    not know the parent's blocks. The example's slot is now 22 m to the left, clear of the
    hangar's box. Its parts thrown about also dug into the terrain: where it had broken,
    the ground was up to 1.8 m lower afterwards.
  - **Blocks:** with that slot moved, no piece lost a block in any run. There is no spawn
    protection.
  - **The limits the case asserts:** a piece with a static grid 0.01 m and 0.1°; a loose
    piece 1 m and 15°, one of several grids 2 m; a piece on a loose parent 1 m from its place on it; a piece of one
    grid on the terrain no box corner more than 0.5 m under the ground (a piece of
    several grids is left out: its box is around all of them as saved, and it moves in
    itself as it settles); no blocks lost, no grid gone or split off.
  - The case `loose-pieces-rest` spawns ten dumpsters, each on ground of its own, and
    fails when one is more than 0.05 m under its place at any time in 180 ticks, has
    moved over 1 m, turned over 15° or lost a block, or when fewer than five came with no
    collision under them. With the hold taken out both cases
    failed in the one run tried: a dumpster sank 0.11 m, another lay 1.9 m away on its
    side.

- **The game's list of prefab callbacks is not guarded** (read by Astra's review of the
  spawning side in phase 8, 2026-12-12, not read again by us and not seen to go wrong):
  `MyPrefabManager` pushes the callbacks of finished spawns onto one `Stack<Action>` from
  the game thread and from its worker. Nothing in the engine can change that; it is noted
  in case a spawn's callback is ever lost or run twice.

## Faction (design §6.3)

- Grid owner: LiteNPCSpawner uses the faction's `FounderId`.

- Check: `MyAPIGateway.Session.Factions.TryGetFactionByTag`. The tag table ignores case.
- The engine creates no faction. `CreateNPCFaction` cuts the tag to 4 characters. A faction
  definition with `IsDefault` is created by the game on every load of a world
  (`MyFactionCollection.CreateDefaultFactions`, server only, skipped when the tag exists),
  with a new NPC identity named after the definition's `Founder` as its founder.
  `CreateFactionInternal` refuses when `MaxFactionsCount` is above 0 and that many factions
  with `AcceptHumans` exist; the new identity is removed again and nothing is logged.
- Relations: with `StaticReputation` the faction's type is not asked for players
  (`ForceRelationToPlayers` returns at once); `StartingReputation` -1500 is below the
  neutral limit, so every player is an enemy. Without `<Type>` the type is `Custom`, new
  identities get the default reputation 0, and `CompatDefaultFactions` takes the type from
  the definition again on the next load, which gives `None`: that is the old definition's "neutral until saved and loaded".
- `DefaultRelation` of a definition is read for faction to faction only, and only when a
  faction is created while the world runs (`SetDefaultFactionStates`, from
  `FactionCreationFinished`): the new faction gets that relation to every faction with a
  definition. The default factions made at load don't go through it. It says nothing about
  players, whose standing comes from the reputation values above.
- Order at session start: the mods' `LoadData`, then the default factions, then
  `BeforeStart`. The check of the themes' owners therefore runs in `BeforeStart`.
- Shown in game (case `owner-faction-found`): `SCRAP` from the example mod's `Factions.sbc`
  exists with a founder at the first tick.

## Loot (design §7)

- `MyInventory.GenerateContent(MyContainerTypeDefinition)`. Game thread only: it changes shared
  definition state.
- **Which rule set a piece gets** (phase 9 task 2): `ValueResolver.LootFor(piece, anchor,
  theme)`. The piece's own or its profile's; else the theme's; with no theme (a structure
  spawned alone) the anchor's `StructureDef.DefaultLoot`, the loot of the defaults of the
  anchor's mod, also for a piece a slot brought from another mod. `DefaultLoot` is resolved
  at load for every structure and is null when the defaults name a set that is not there
  (the error is said at the defaults, as before). `""` means none at every level.
- **The fills-nothing warning** counts a structure as spawned alone only when its mod's
  defaults name an `Owner` (`/sy structure` refuses it otherwise), and its walk through
  slots, for themes too, passes over a slot with `Chance` 0 or a `Count` of 0.
- **The roll** (phase 9 task 3): `Engine/Loot/LootRoll.Of`, for all blocks of one piece
  at once. Its order of draws is in its class comment and held by tests with a scripted
  generator (`RandomScript`, which checks method and bound of every call: on .NET
  Framework `Random.Next(int)` does not go through `NextDouble()`, both go through the
  protected `Sample()`). A `Count` always costs one draw, a `Fraction` none; a fraction
  is multiplied in single precision (0.7 of five is 3.5 and gives four; in double it is
  just below and would give three; the explicit cast to `float` is what forces it, read
  in the IL and run on x86 and x64). A later rule's share is of the blocks no earlier
  rule filled. A block gets at most one datapad.
- **The queue** (phase 9 task 4): `Engine/Loot/LootQueue`, with `ILootWorld` as the
  game's side. A cluster is begun three ticks after its job ended (`OwnSplitFrames`
  plus one). A tick's units are spent on beginning a piece (rule set, listing, roll, in
  one go), on every block looked at, and on taking out a cluster whose record is gone;
  so the units bound blocks and pieces, not time. A record is gone exactly when
  `ClusterTable.Cluster(id)` is null; a held end is no end yet. The table is asked
  before every call to the world, because a close or a split inside a world call
  changes the table at once; for the same reason a piece's grids are copied out of the
  record first. A fill that fails may leave a block partly filled (read:
  `GenerateContent` adds item by item); it is counted as left and not tried again.
- **A draw by weight** that is not a pool's is `Engine/Weights.Draw`: the theme pick and
  the datapad stories use it. `PoolPick` keeps its own, for its share of "nothing".
- **Datapad limits** are checked in `DefinitionBuilder.AddDatapadSet`, title and body
  cleaned (the title's doubled braces since 21 December 2026): the body against `DatapadText.MaxBodyLength` (999 since task 10, one below the game's
  `MyObjectBuilder_Datapad.DATA_CHAR_LIMIT`), the title against `MaxTitleLength` (250,
  the game's `NAME_CHAR_LIMIT`), both in UTF-16 units as the game counts, and the two
  together against `MaxBytes` (900, UTF-8). Why each: "What the phase's review found in
  the content rules" below. `loot-datapads` holds the game's two numbers to the game's.

**The game's side as built** (phase 9 task 5, `Game/Loot/GameLootWorld`; run in the
cases `loot-world` and `loot-datapads` unless marked read).
- `IMyCubeGrid.GetCubeBlock(pos)` answers for every cell of a block (it looks up the
  grid's cell table), so a block is found again only when the slim block's own `Min` is
  the listed one. `MyAPIGateway.Entities.GetEntityById` can still give a grid that is
  marked for close.
- A block's fat block keeps its entity id through `IMyCubeGrid.Split` (the block objects
  are moved), and keeps its `Min`. A copy of a block's builder
  (`GetObjectBuilder(true)`) carries the old entity id; set to 0, the game gives a new
  one. So a block is never looked up by its id alone.
- `IMyInventory.Clear()` walks the items from the last down; for each,
  `BeforeContentsChanged` is raised before it is taken out and `ContentsChanged` after
  the list, volume and mass are right again. A handler on `ContentsChanged` can add an
  item during the last removal, and the clear then ends with that item in the inventory.
  Hence the read-back after every clear.
- `GenerateContent` raises `BeforeContentsChanged` before its first item is added, after
  the container type has selected it; a handler that throws there leaves the type's
  selection set. Shown with `MyRandom.Instance.PushSeed`: seed 6 selects
  `SemiAutoPistolMagazine` first of the example's 27 kinds, `PowerCell` when a selection
  was left, and `SemiAutoPistolMagazine` again after the world's `DeselectAll()`.
- `CanItemsBeAdded` asks volume, mass and constraint, not item slots; `AddItems` does
  nothing when no slot is free. An inventory made with `MaxItemCount` 1 has 1 in this
  world. `GetItemAmount` of the datapad's id counts every datapad whatever its text.
- The datapad's setters throw for a null title or body (read; the content never gives
  one).
- `MyCargoContainer` has its inventory at any build level; one at 10% is not functional
  and is filled all the same. An assembler's input is inventory 0, its output 1; the
  input's constraint refuses ice.
- The parameterless `IMyInventory.GetItems()` is obsolete (a build warning); the cases
  read with `MyInventory.GetItems()`.
- Read only, not run: the guard for a block that throws while it is listed; `Clear()`
  as seen by a connected client.
- The example's Building profile (slope 8, height variation 2 m) refuses the hangar on
  most of the test world's ground; the cases' own structure allows 20 and 6 m.

**What the phase's review found in the content rules** (phase 9 task 10; "read" is
the decompiled game, "run" the cases named).
- **The edit screen cuts a body to 999 units** (read, `MyGuiDatapadEditScreen`).
  `MultilineTextChanged` writes the box's text with `WritePrefixLengthString(text, 0,
  Math.Min(text.Length, DATA_CHAR_LIMIT - 1), UTF8)`, reads it back and puts the cut
  text into the box when the length changed; `RecreateControls` calls it as the screen
  opens, and OK sends the box's text (`ModifyDatapad`). So a body of 1000 units, which
  the item keeps, loses its last unit when a player opens the datapad and presses OK.
  The cut takes no care of a surrogate pair. The title's box is made with
  `NAME_CHAR_LIMIT`, nothing subtracted. The screen's counter shows UTF-8 bytes
  (`BytePosition - 1`) against the limit in units.
- **A datapad has to fit one network packet** (read, and worked out by Astra twice,
  the second time with the game's serializer run in memory; not seen with a client).
  An inventory's change goes to the clients that have the grid in a state packet. An
  item is never divided, and one that does not fit is tried again for ever, which
  holds back every later change of that inventory for that client. The packet is 1200
  bytes with Steam and 1170 with EOS; with nothing else in it, title and body together
  have room for 1039 and 1009 bytes of UTF-8, 1001 with EOS at the worst.
  `DatapadText.MaxBytes` is 900, which leaves about 100. The game itself allows up to
  3747 bytes (1000 and 250 units of three bytes each), so a datapad typed by a player
  can be over the packet; that is the game's, not ours. What is open: delivery of a
  900-byte datapad to a real client under traffic (roadmap).
- **A character outside the Basic Multilingual Plane can break the update** (read,
  `BitStream.WritePrefixLengthString`): the writer encodes a string in chunks of 42
  UTF-16 units (256 / `GetMaxByteCount(1)`), and a surrogate pair that falls on a
  chunk's edge writes 2 bytes more than the length it announced. Not seen in a live
  session. With the XML sector file losing such a character (above, the save), it is
  an error at content load, in a title and in a body. A lone surrogate does not reach
  the check: the XML reader refuses the file as not valid XML.
- **The three size errors are independent** and each leaves out that one entry: body
  over 999 units (cleaned), title over 250 units, title and cleaned body over 900
  bytes. Today the byte limit is reached before the body's (999 ASCII letters and a
  title of one are 1000 bytes); the body's check is kept on purpose, for the day the
  byte limit is raised (Hendrik, 2026-12-13). Title length, bytes and the plane are
  measured on the title as written, also a blank one, and the body's plane before
  cleaning, so that one error does not hide another.
- **A container type without items** (read, `MyContainerTypeDefinition.Init`, and run
  in `prefab-data`): `Items = new ContainerTypeItem[builder.Items.Length]`, so a type
  written without `<Items>` throws while the game loads it and a loaded definition
  never has null items; an empty `<Items />` loads with a length of 0.
  `GetContainerTypeDefinition` gives null for a name the game does not have. The game
  has no type without items; the testing mod brings one
  (`ScrapyardTests-WithoutItems`). `IGameData.ContainerType` answers `Missing`,
  `WithoutItems` or `WithItems`, and a rule on either of the first two is an error and
  left out. `GameLootWorld`'s own guard at the fill stays.
- **What never does anything, as warnings:** a kept datapad of weight 0; a `<Datapads>`
  whose set has entries but none of a weight above 0; a loot rule set that something
  names and that has no rule left, as written or once errors took its rules (said also
  in a mod with errors; a set nothing names has its own warning). All in the
  validator's last pass, on what is left in the registry, so that nothing is said of
  what an error took out, a set thrown out as a duplicate included.
- **The spawn commands' reply** names the cluster: `spawned 2 pieces as cluster 7`, or
  `spawned 1 of 2 pieces as cluster 7: <first failure>`; a spawn that added no piece
  names none, since no record stands then (`Engine/Commands/SpawnReply`; run in
  `commands-spawn` with the ids taken from the records).

**Filling an inventory that holds something** (phase 9 task 9, `GameLootWorld.Fill`;
run in `loot-world` unless marked read). From here the loot takes nothing out; what
the notes below say of `Clear()` is the game's behaviour and no longer used by the
loot.
- `GenerateContent` on an inventory with items (read, and run): for each kind it draws
  an amount; when the inventory holds at least one whole unit of that kind it takes
  what is there off the amount and adds nothing when nothing is left; it skips what
  the constraint refuses and cuts what it adds to the room there is; it tops up a
  stack that can take the item before it makes a new one. Run: 1 ice became one stack
  of 1101; 1200 ice (the type's highest amount) got nothing; a container full of stone
  got nothing; other items stayed and ice came beside them. An amount below one unit
  does not count as there (read): 0.5 ice gets the whole draw.
- So a fill adds **up to** what the type says of each kind, and a second fill of the
  same type adds little or nothing.
- Told by the exact sum of all stacks' amounts before and after:
  `MyFixedPoint.RawValue` (millionths, a public `long`, open to a mod script) of every
  item of `MyInventory.GetItems()`, summed in a `decimal`. `GetItems()` gives the live
  list; each sum is done before the next call. The number of stacks does not show a
  top-up; the volume does, but not exactly.
- A handler on `ContentsChanged` may take items out during the generation: 2200 stone
  removed when the ice arrived left 197 ice, less than before, which the fill answers
  as `Failed`. A handler that takes out as much as came in, or adds on its own, shifts
  the sum the other way; the answer is about the sum, not about whose items they are.
- An assembler's input takes the game's `BasicIngots` type (1 to 4 kinds of ingot, 100
  to 5500 each) and refuses ice; so does its output.
- A throw from `BeforeContentsChanged` at the first item added leaves the type's
  selection set, as before; `DeselectAll()` after it is still what resets it.

**Clearing inventories in a prefab's data** (phase 9 task 8, `PieceBuilder
.EmptyInventories`; "run" is the case `processing-clears`, "read" the decompiled game).
- Where a block's data carries items: `MyObjectBuilder_Inventory.Items` in the block's
  component container, directly or inside `MyObjectBuilder_InventoryAggregate`, which
  may nest (run: a cargo container with a nested aggregate, an assembler's aggregate);
  a production block's `InputInventory` and `OutputInventory` (read; its `Inventory` is
  the input under another name); and an `Inventory` field of their own on eleven
  builder types: collector, conveyor sorter, gas tank, reactor, connector, ship tool
  base, gatling gun, turret base, drill, missile launcher, oxygen generator (run:
  connector and oxygen generator; the others read). Over 122 block builder types no
  other field holds usable items (read, Astra). `ConstructionInventory` is the old form
  of the construction stockpile and is left alone.
- A field of its own is read when the component container gave the block no inventory;
  a drill, a missile launcher and an oxygen generator read theirs whatever the
  container gave. Run: an oxygen generator with 100 ice in its component and 200 in the
  field comes up with 200. So clearing the components alone, as MES and LiteNPCSpawner
  do, can leave a block filled.
- Only the items go: the inventory's data (id, limits, flags) and the aggregate's shape
  stay, and the block comes up with an empty inventory (run).
- `MyObjectBuilder_Base.Clone` goes through the game's serializer, so the copy shares
  nothing with the prefab the game holds (read); run: the hangar's own data held its
  items after every build, the case holding the prefab meanwhile (a prefab let go is
  read anew, which would hide a change).
- A cargo container's `ContainerType` fills nothing by itself: the game generates from
  it only in a spawn that asks for random cargo (`SpawningOptions.SpawnRandomCargo`),
  which the engine's spawns do not (read). It is left in the data.
- A gun's loaded ammunition is in its `GunBase`, not in an inventory (read). The
  hangar's turret is built to 46%, is not functional and has no rounds loaded, cleared
  or not, so no case shows this.
- All these builder types are open to a mod script (the build and the game's compile).
- The XML serializer drops an attribute it does not know, also one with the `xsi`
  prefix; the scan for unknown names is what reports it, and it lets only the four
  schema instance attributes through.

**Loot through the session as built** (phase 9 task 6; run in the case `loot-filled`
unless marked read).
- The runner hands a job to the queue in its `Update`, right after the tracker heard of
  the job's end and before the lines of its failures and every `Done` callback: whoever
  is called back finds the cluster pending. Every job that leaves there is handed over,
  whatever its state; the queue passes over what it does not take. A job cancelled at
  the runner's `Unload` is not handed over.
- One tick of the session: tracker, director, runner, queue, each caught for itself with
  a guard of its own. The six-argument `ScrapyardSession.UpdateEngine` is the same
  without a queue.
- Unload: director and its world, tracker, runner, queue, each in a guard of its own and
  its static cleared whatever the one before did; the same when the start fails half
  way. Nothing of the queue is in `SaveData`: loot that is pending at a save is not
  continued after the load.
- `/sy clusters` has `[loot due] ` right after `cluster <id>: ` while
  `LootQueue.IsPending(id)`: from the job's end until the queue is through with the
  cluster, also for the few ticks of a cluster that has no rule set at all. Before the
  name, because a reply too long for the wire is cut at its end.
- The session's queue reads the session's registry, so a case that wants loot through
  the session adds its sets to `Content.LootRuleSets` and `Content.DatapadSets` and
  takes them out when its clusters have left the queue.
- The game's container type `GrainPlant` gives exactly one `PhysicalObject/Grain`, amount
  1 (`CountMin` and `CountMax` 1, so `GetRandomInt(1, 1)` gives 1 kind): a content that
  can be told from ice with certainty.
- The hangar's inventories from the prefab are fixed: Freight2 three rifle magazines and
  a medkit, Freight3 three magazines, the turret ten.
- Every cluster the session's runner spawns gets its loot now, those of the other cases
  too; the Farm that is saved for the second session has three blocks a rule names.

**Interrupted loot and the reload as run** (phase 9 task 7, the cases `loot-interrupted`
and `loot-not-after-load-first`/`-second`; queues of the cases' own with one unit per
tick, T the table's tick at the hand-over).
- The ticks are fixed: T to T+2 nothing, T+3 piece 0 listed and rolled, T+4 its first
  block, T+5 its second, T+6 the next piece begun, and so on; the summary line comes in
  the tick of the last unit. The hangar's `Freight2` is before `Freight3` (lower
  `Min.X`), whatever the prefab file's order.
- A part of an own split is in the record under its piece by T+1; its container is
  listed and filled with the piece (1 filled).
- A piece whose grid was closed before its turn costs its one unit and counts nothing:
  2 filled, 0 left, no "ended before" and no error line, while another piece keeps the
  cluster.
- A block given to a player between two blocks of a piece: the tracker's table does not
  have the claim until its next update, and the world's own look at the owners stops
  the queue in the same tick (asked once, in that update). The block counts as left
  and gets no line of its own; the cluster's other piece is still filled (3 filled, 1
  left).
- Two pieces of one plan 39 km apart spawn as one job; nothing asks about the distance.
- A second runner on the session's tracker, with a `PieceFactory` and a placeholder pool
  of its own, spawns a cluster the session's queue never hears of.
- Through a save and load: the hangar's fat block ids, the inventories' items in their
  order, the amounts as printed and a datapad's title and body (several lines with LF,
  an umlaut) come back equal. The loaded session's queue is empty and the half-filled
  hangar stays as saved. Not shown by a case: that nothing tried to go on in the first
  300 ticks after the load; the session makes a new queue at load and saves nothing of
  it (read).

**What the game does with inventories from a mod** (phase 9 task 1, a throw-away case on
the dev server, 2026-12-13, two runs; "read" is the decompiled game).
- **`GenerateContent`** (read; run with 200 fills):
  - It draws how many kinds of item with `MyUtils.GetRandomInt(CountMin, CountMax)`, the
    upper end excluded: a container type with `CountMin` 1 and `CountMax` 4 gave 1, 2 or 3
    stacks (68/69/63 and 66/61/73 of 200), never 4. **An author who wants up to 4 writes
    5.** For each kind it calls the definition's `SelectNextRandomItem()`, at the end
    `DeselectAll()`: the shared state is the definition's selection fields, reset at the end
    of the call, and left half-selected for every later fill if something throws between.
  - The amount is drawn with `MyRandom.Instance.NextFloat(AmountMin, AmountMax)`, rounded up
    for items that come whole, **less what the inventory already holds of that item**, cut
    to what fits, and an item the inventory's constraint refuses is passed over. Run:
    filling twice without emptying added only kinds that were not there. So an inventory is
    emptied before it is filled.
  - **Repeatable in part.** `MyRandom.Instance` is per thread and has `PushSeed(int)`, whose
    token restores the state when disposed; the count comes from a private generator of
    `MyUtils` a mod cannot reach. Run: 20 fills inside `PushSeed(1234)` gave three
    contents, each the start of the next (the same kinds and amounts, one, two or three
    of them). A fill written by the mod over the definition's public `Items`, `CountMin`,
    `CountMax`, `Frequency` and amounts, with `AddItems`, came out the same twice.
  - Two equal blocks filled from one type differ, as expected.
- **Who fills** (read). The game fills at a spawn only with `SpawningOptions.SpawnRandomCargo`
  (`MyPrefabManager.SpawnPrefabInternalSetProperties`), which the engine does not set: a
  cargo container whose builder has a `ContainerType`, and blocks with a random-cargo
  component. MES and LiteNPCSpawner set `ContainerType` on the builders of cargo
  containers and spawn with that option; for other blocks they call `GenerateContent` on
  `GetInventory()` (index 0) after the spawn. Neither empties as part of loot (MES has a
  separate option that clears every inventory in the builders). The old Scrapyard core
  has no loot code.
- **The calls, all run from the mod** (the analyzer and the game's compiler took them):
  - `MyDefinitionManager.Static.GetContainerTypeDefinition(name)` gives null for a name the
    game does not have, for null and for "".
  - A block with an inventory: `slim.FatBlock != null && slim.FatBlock.HasInventory`
    (armour has no `FatBlock`); `InventoryCount`, `GetInventory(i)`. **`GetInventory(i)`
    with `i` at `InventoryCount` throws on a block with two inventories** and gives null on
    one with one.
  - Its type as the content's `BlockMatch` has it: `slim.BlockDefinition.Id.TypeId.ToString()`
    without `MyObjectBuilder_`, and `Id.SubtypeName`. Seen: `CargoContainer/SmallBlockSmallContainer`,
    `CubeBlock/Freight2`, `CubeBlock/DeadBody01`, `OxygenGenerator/` (an empty subtype).
  - Emptying: `IMyInventory.Clear()` left no item, no volume and no mass, as did
    `Clear(false)` and `RemoveItemsAt` from the last item; `MyInventory.ClearItems()` left
    no item but the old volume and mass (43.4 L, 25.8 kg) until the next change.
  - Filling: `((MyInventory)inventory).GenerateContent(definition)`.
- **When.** In the update a piece's grids arrived, with its job still running, emptying,
  filling and a datapad worked, and the blocks held exactly that after the job's end.
- **Blocks that are not containers** (run):
  - The example hangar's `CubeBlock/Freight2` (2000 L) and `Freight3` (3000 L) and the
    `DeadBody01`, `DeadBody02` blocks (400 L) are plain cube blocks, not terminal blocks,
    with one inventory without a constraint: they empty, fill and take datapads like a
    container. The Freight blocks come with items from the prefab (rifle magazines, a
    medkit), as does the hangar's interior turret.
  - A refinery and an assembler have two inventories, each with a constraint. From a
    cargo container's type nothing went into the refinery's two or the assembler's input;
    the assembler's output (index 1) took components. A large oxygen generator (one
    inventory, ice and bottles) took an ice type.
- **Datapads** (run, and read where it says):
  - The item: `MyObjectBuilderSerializer.CreateNewObject<MyObjectBuilder_Datapad>("Datapad")`
    with `Name` and `Data`, added with `IMyInventory.AddItems(1, builder)`. A title of 21
    and a body of 378 characters (blank lines, a line of 200 characters, umlauts, typographic
    quotes, the euro sign, U+1D11E, one `\r\n`, a tab) read back character for character.
    The item holds a copy of the builder.
  - **`Data` is cut at 1000 characters and `Name` at 250,** silently, by the builder's
    setters (read: `DATA_CHAR_LIMIT`, `NAME_CHAR_LIMIT`; run: a body of 1200 came back as
    its first 1000).
  - **Two datapads with the same name and text become one item of amount 2** (read:
    `CanStack` compares both).
  - **`AddItems` returns nothing, adds nothing when the item does not fit, and does not ask
    the inventory's constraint** (read). Run: into an inventory the fill had left full, or
    made full with stone, nothing was added and `CanItemsBeAdded(1, id)` had said false;
    into a refinery's and an oxygen generator's inventories a datapad *was* added though
    `CanItemsBeAdded` said false. So: ask `CanItemsBeAdded` first. A datapad is 0.4 L.
- **Cost** (run, game thread, medians of 7 rounds, warm): emptying and filling 1 container
  0.04 ms, 10 containers 0.11 to 0.13 ms, 50 containers 0.4 to 0.7 ms (1.2 ms at the most);
  a datapad 5 to 17 µs. At first use in a session: one container 0.4 ms, a first round of
  10 up to 2.5 ms, the first datapad 0.7 to 0.8 ms.
- **The save** (run over two sessions; read):
  - A filled block with two datapads and a block left as the prefab had it came back with
    the items and amounts noted. The datapad's text came back whole, the `\r\n` and
    U+1D11E too.
  - That holds for the binary sector file only: the game loads `SANDBOX_0_0_0_.sbsB5`
    when it is there and the XML `.sbs` otherwise (`MyLocalCache.LoadSector`). The XML
    file of that save had the carriage return raw, which an XML reader makes a line feed,
    and **did not have U+1D11E at all**. A world loaded from the XML loses both. A body
    with `\n` only, as the engine writes it, is safe; a character outside the Basic
    Multilingual Plane is not.
  - **No save can fall between the emptying and the filling of a block done in one
    update:** `MySession.Save` takes the checkpoint and the entities' builders in the
    call, on the update thread; the autosave starts in the session's update after the
    components'; a joining client's world is taken without the entities and serialised on
    a worker afterwards.

**Story datapads (design §4.2, §7).**
- Item: `MyObjectBuilder_Datapad` with `Name` (title), `Data` (text) and
  `SubtypeName = "Datapad"`. MES compiles against it, so the whitelist allows it.
- How MES does it, for reference:
  - Texts live in an XML file under `Data\TextTemplates\<name>` in any mod, read with
    `ReadFileInModLocation` and deserialised into `TextTemplate`, which holds an array of
    `DataPadEntry` (`DataPadTitle`, `DataPadBody`). Loaded on first use and cached.
  - A loot profile opts in with `AddDatapads`, `DatapadFileSource` (the file name),
    `DatapadIndex` (-1 picks a random entry) and `DatapadCount` (default 1).
  - While it walks the blocks it picked for loot, the first `DatapadCount` of them each get one
    datapad (`PrefabInventory.ApplyLootProfiles`). The same entry can come up twice.
  - `TextTemplate.CleanString` trims every line and drops all empty lines, so MES texts can't
    have blank lines between paragraphs. The engine keeps them.
  - MES adds the item to the block's inventory builder before spawning. The engine fills loot
    after spawning (design §7), so it adds the item to the live inventory, after
    `GenerateContent`. Run in phase 9 task 1 (above): `AddItems` keeps `Name` and `Data`;
    into a full inventory it adds nothing and says nothing.
- Old Scrapyard content doesn't use MES datapads. A few prefabs carry datapad items saved in
  their inventories, and clearing the targeted inventories (design §7) removes those.

## Mod storage (design §8)

- **The engine uses no mod storage** (decided in phase 7): a cluster's record lists its
  grids by entity id, as the game's own spawners do (*Grid ownership and tracking*). What
  follows is what was read for the case that it had been needed. None of it has run.
- Register the storage GUID with a `ModStorageComponent` entity component definition
  (`RegisteredStorageGuids`) in the engine's own `.sbc`, as MES does. Without it, storage isn't
  saved with the world.
  - Read (`MyModStorageComponent.Serialize`): loading takes every key of a builder's
    storage; saving writes only the registered ones and logs a warning for each other key,
    per entity and save. The definition is found in any folder under a mod's `Data`
    (`MyDefinitionManager.GetDefinitionBuilders` searches all of them); its `SubtypeId` must
    be one no other mod uses.
- Read: in a builder it is `MyObjectBuilder_EntityBase.ComponentContainer`, a
  `ComponentData` whose `Component` is a `MyObjectBuilder_ModStorageComponent` with
  `Storage`, a `SerializableDictionary<Guid, string>`. The `TypeId` string only has to be
  there; the game writes `MyModStorageComponent`. `SpawnPrefab` keeps the container through
  its clone, the id remap and the init, and no spawning option strips it. All these types
  are on the whitelist (`SpaceEngineers.Game.MySpaceGameDefaultIlChecker`).
- Read: on a live grid `Storage` is null until there is one. **Assigning a new
  `MyModStorageComponent` to a grid that got its storage from a builder adds a second,
  empty component that hides the first** (the setter and the builder use different keys);
  create one only when `Storage` is null. Writes have no event and no dirty flag; all of it
  is in the next save.
- Read: a copy of a grid carries its storage. `MyGridClipboard.CopyGridInternal` takes
  `GetObjectBuilder(copy: true)`, components included, and a paste strips nothing. A split
  part gets none (`CreateGridForSplit` builds a fresh builder), and a merged grid's is lost
  with the grid.
- The test world does not load the core mod. The testing mod gets the core's scripts by one
  link and the core's `Data\Prefabs` by another (`tools\Link-Mods.ps1`;
  `ScrapyardPlaceholders.sbc` with "Scrapyard Placeholder 01" to "30" lies there). Any other
  definition file of the core is not in the test world unless it lies in that folder or
  gets a link of its own. A file for a storage GUID would have been the first such file;
  there is none, since the engine uses no mod storage.

## Background work (design §10)

- `MyAPIGateway.Parallel` only for pure data work (copying and processing builders). Never game
  state, voxel queries or `GenerateContent`.
- `Parallel.Start(action, completion)`: the completion runs on the thread that **started**
  the task, when that thread next runs its callbacks. So tasks are started from the update
  thread. The update thread runs them at the start of `MySession.Update`, before the
  session components.
- An exception in the action is logged by the game and nothing else: the completion still
  runs and is not told. The action catches for itself and leaves a flag (`PieceHandle`).
- At session unload the game waits for `Start` tasks and runs their completions before the
  mods' `UnloadData`. `StartBackground` work is not waited for and can outlive the session.
- **Order in a frame:** `Parallel.RunCallbacks`, every BeforeSimulation component, the
  simulation, every AfterSimulation component. Within a phase components run by priority;
  `MySector`, which updates the entities, has 800 and a mod's component 1000 by default, so
  the engine's update comes after the entities' of the same phase. Grids from `SpawnPrefab`
  arrive in the callbacks, before the engine's update of that frame.
- **When nothing runs.** A dedicated server with `PauseGameWhenEmpty` (default off;
  `MyAPIGateway.Utilities.ConfigDedicated.PauseGameWhenEmpty`) and no client skips the
  whole session update: no component, no callback, no clock. In paused single-player the
  components are not updated but callbacks still run. A multiplayer server can't be paused.
- **Clocks.** `IMySession.GameplayFrameCounter` and `ElapsedPlayTime` start at 0 in every
  session and are not saved. The clock that is saved with the world is
  `MySession.ElapsedGameTime`, which a mod reads as `IMySession.GameDateTime` (2081-01-01
  plus that time); it advances on simulated frames only.
  - Read: all of them advance a fixed 16 ms per update, not 16.67, whatever the real time
    was. `GameDateTime` has a setter open to every mod, and the admin menu's time-of-day
    slider sets the clock to "its value when the slider was first used in this session,
    plus the slider's minutes" (`MyTimeOfDayHelper.UpdateTimeOfDayServer`): moved again
    later, it sets the clock back. The sun reads this clock. MES times everything it saves
    by it and takes the jumps.
  - The game's own spawners use none of these for what they save: each counts updates
    (*Grid ownership and tracking*). The engine does the same (*Persistence*).
  - Run: a session component updated before simulation was updated once per frame of
    `GameplayFrameCounter` (150 in 150).
- Nearby grid query per candidate: `MyGamePruningStructure.GetAllTopMostEntitiesInSphere`,
  run in phase 8, task 1 (*Director*). (Until then this line named
  `MyAPIGateway.Entities.GetTopMostEntitiesInBox`, which was never tried.)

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
- The spawn runner writes its lines through the `log` it was given (phase 7 task 6): the
  session's runner into the game log (also when the log given is null), a case's runner
  into a list of the case. The piece factory's update writes through the same log. A job
  is named `cluster <id>, the theme '<key>' with seed <n>` (`the structure '<key>'` for one
  without a theme, `without pieces,` for a plan without pieces); a plan as `the theme
  '<key>' with seed <n> at <x> <y> <z>`. The errors, each `Scrapyard: error: <what> failed:
  <exception>`:
  - `planning <plan>`: the plan job threw. Its plan ends as not planned, its callback gets
    `planning failed unexpectedly: <type>: <message>`, the plans after it go on.
  - `a step of <job>`: the spawn job's step threw (a piece's start). The job is cancelled
    with `a step failed unexpectedly: <type>: <message>`, which the pieces it discards fail
    with and which is added once to its `Failures`; it leaves like any ended job, with a
    `not spawned` line for each failure. What a step had seen in the world stays tracked.
  - `cancelling <job>`: that cancel threw too; the job leaves the runner all the same. A
    piece whose discard throws within a cancel fails all the same, with `; discarding it
    failed unexpectedly: <type>: <message>` after its reason, and the pieces after it are
    still discarded or skipped (phase 7 review, `Calls.Each`).
  - `ending the plan of <plan>`: making the job of a planned plan threw. Its callback is
    called once, with neither plan nor job and `starting the job of the plan failed
    unexpectedly: <type>: <message>` (phase 7 review).
  - `cancelling <job> at the unload` and `ending <job> at the unload`: the runner's unload
    goes on with the next job.
  - `the callback of <job>` or `the callback of <plan>`: a callback threw; the others are
    still called.
  - `updating a piece of <structure key>` (the factory): a piece's update threw (its
    placeholder, its hold). The piece fails with `failed unexpectedly: <type>: <message>`,
    gives back a placeholder it took, has its grids closed and is let go; the other pieces
    are updated in the same tick. `letting go of a piece of <structure key>`: that threw
    too.
  - `the completion of the building of a piece of <structure key>` and `the arrival of a
    piece of <structure key>` (phase 7 review): the game's callback for a piece's grids
    threw in the piece. The piece fails the same way, `failed unexpectedly: <type>:
    <message>`, and its grids are closed (`closing a grid of a piece of <structure key>`
    for one that throws; the others are still closed). The arrival gives the placeholder
    back first thing, before anything that can throw, so it is given back once; and
    `PlaceholderPool.Return` frees a placeholder before it empties it, so one whose
    emptying threw would not stay taken for the session (the emptying,
    `MyPrefabDefinition.Unload`, only clears fields: read). These go through the factory's
    log, which is the runner's log from its first update on and the game log before.
  The tracker writes into the game log: `asking a grid for its owners failed` for one grid
  of its update, which goes on with the next and forgets the set either way. The session
  catches the tracker's and the runner's update each for itself (`the tracker's update
  failed`, `the spawns' update failed`) and logs the same exception again only when it
  changes or after 3600 updates, then as `failed <n> times since: <exception>`.
  The client's chat handler catches what its handling of a line throws and logs `taking a
  line of the chat` into the game log of that machine (phase 7 review).
  `ClusterTable` raises its events (`GridDropped`, `ClusterEnded`) from inside a change; a
  handler that throws no longer leaves the change half done: the table finishes it, calls
  every other handler due, and then the first exception leaves the table's method (phase
  7 review, `Calls.Each` in the engine). The runner, the factory and a piece write every
  line after the state it reports has changed, and through a guard: a log that throws
  loses its line and changes nothing else (phase 7 review; `clusters-tracked` runs two
  plans to their end with a log that throws for every line).
- Engine log file: `MyAPIGateway.Utilities.WriteFileInWorldStorage(name, typeof(...))`. It
  opens the file with `FileMode.Create`: **what was in it is gone**, every time. A log can't
  be appended to across sessions; either a file per session or reading the old text first
  and writing it back. The writer can stay open for the session; it buffers, so it is
  flushed after a line or a batch and disposed in `UnloadData`. While it is open the file
  can't be opened a second time for writing (phase 11).

## Safe zones (design §5.2)

- Safe zones are `MySafeZone` entities, usable from mods. MES finds them by type on entity add
  (`EntityWatcher`) and keeps its own list.
- **A mod can make and remove a safe zone** (run, phase 8 task 1, dedicated server). Both
  ways passed the build's analyzer and the game's compiler and made a `MySafeZone`:
  - `MySessionComponentSafeZones.CrateSafeZone(matrix, MySafeZoneShape, MySafeZoneAccess,
    players, factions, radius, enable)` (the game's spelling), public and static. It sets
    no `Size`, so a box made with it has the builder's default, 100 m a side (read, phase
    8 review: `MyObjectBuilder_SafeZone.Size` starts as `new Vector3(100f)`, and
    `InitInternal` clamps `Size` to 10 to 1000 m and `Radius` to 10 to 500 m, which leaves
    it; an earlier text here said 10 m); its sphere read back `Size` 100.
  - A `MyObjectBuilder_SafeZone` (`Sandbox.Common.ObjectBuilders`) with `Enabled`,
    `Shape`, `Radius`, `Size`, `PersistentFlags = InScene` and `PositionAndOrientation`,
    through `MyAPIGateway.Entities.RemapObjectBuilder` and
    `CreateFromObjectBuilderAndAdd`, as MES does. `MySafeZoneShape` and `MySafeZoneAccess`
    passed the analyzer and the game; MES's comment that the enums are not whitelisted is
    out of date.
  - Removed by `Close()`, or by `MySessionComponentSafeZones.DeleteSafeZone_Implementation(entityId)`,
    which only closes the entity by id. The zone left `SafeZones` in the call (its
    `Closing()` calls `RemoveSafeZone`), and was closed in the next tick.
  - Not tried, read: `RequestCreateSafeZone` and `RequestDeleteSafeZone` ask
    `MySession.Static.IsUserAdmin` and raise a network event; `AddSafeZone` and
    `RemoveSafeZone` only change the component's lookup, not the entity, and are not for a
    mod to call. `CreateSafeZone_ImplementationPlayer` needs a safe zone block.
- **Lookups** (run): `MySessionComponentSafeZones.SafeZones` held every zone, enabled or not
  (0 before, 5 after making five). `GetSafeZonesInAABB(box, buffer)` appends what is
  stored in the cells the box touches: each zone is stored with a box of its position ± 501
  m (`MySafeZone.MAX_RADIUS` 500 + 1) in cells of 5 km. A box of 2 m at a zone's centre
  gave that zone and the others of the same cell (3 or 5 of five zones 600 to 2400 m
  apart); boxes 4, 8 and 20 km away along the zone's up gave none. Each zone it gives is to
  be tested.
  - **Correction (phase 8 task 7): it is no superset.** Read (`AddSafeZone`,
    `InitInternal`, `MyStaticObjectsCluster`): the stored box is the centre ± 501 m
    whatever the zone's shape, and a box zone may be 1000 m a side, so turned it reaches
    866 m along a world axis. A cube of 1000 m at (4400, 2000, 2000), turned 45° about Z,
    holds (5050, 2000, 2000), and a box at that point gave no zone (tried against the
    game's maths library, and the like of it run in `director-spawns`: a turned box across
    a cell's edge). The engine asks with a box made 400 m larger on every side; tried
    against the game's index with about 400,000 candidates at the largest box, a padding
    of 0 missed 5253, of 300 missed 22, of 366 and of 400 none.
- **Tests on a zone** (run, with zones of radius 100 m and boxes of 200 × 100 × 300 m, both
  turned, enabled and disabled; the same answers for each):
  - `Contains(Vector3D)` was right for spheres and boxes, 1 m inside and 1 m outside along
    the zone's right, and ignores `Enabled`: a disabled zone contains the point too. A
    disabled zone protects nothing (read, `IsActionAllowed` asks `Enabled`), so the engine
    asks `Enabled && Contains`.
  - `PositionComp.LocalAABB` is `±Radius` for a sphere, whatever `Size` holds (`Size` reads
    back as given), and `±Size / 2` for a box.
  - A sphere of 2 m against a zone, by `new BoundingSphereD(centre, Radius).Intersects` for
    a sphere zone and `new MyOrientedBoundingBoxD(zone.PositionComp.LocalAABB,
    zone.WorldMatrix).Intersects(ref sphere)` for a box: true 1 m into it, false 1 m off,
    and false 3 m off a box's corner where it lies inside the box's bounding sphere. The
    zone's `PositionComp.WorldVolume` (that bounding sphere) said true in all of them: too
    coarse.
  - Read and tried (phase 8 task 7): both `Intersects` above compare strictly, so a sphere
    that just touches is not met, and the box's is false for a sphere of radius 0 inside
    it. `SafeZonesCheck` measures the distance itself and refuses at or under the
    candidate's radius: to a sphere zone its centre's distance less its radius, to a box
    zone the distance to the nearest point of the turned box, 0 inside (against an
    independent calculation for 200,000 random zones and points the worst difference was
    4.5e-11 m).
  - `Contains(BoundingSphereD, ContainmentType.Intersects)` gave the same answers here, but
    by the code it is false for a sphere wholly inside the zone (that is `Contains`), so it
    is not a test of "touches". `Contains(BoundingBoxD)` is inverted (read: it returns
    `!Intersects`) and is not to be used.

## Director (design §5.1, §5.2)

What the director needs of the game. Read in the decompiled game on 2026-12-11 for the phase 8
plan; run in phase 8, task 1, by a throw-away in-game case on the dedicated test server
(EarthLike, no player), over four runs of the suite. Each fact says whether it was run or
read.

- **Whitelist and compiler** (run). These passed the build's analyzer and the game's
  compiler and were called in the game: `MySafeZone`, `MySessionComponentSafeZones`
  (`SafeZones`, `GetSafeZonesInAABB`, `CrateSafeZone`, `DeleteSafeZone_Implementation`),
  `MySafeZoneShape`, `MySafeZoneAccess`, `MyObjectBuilder_SafeZone`,
  `MyGamePruningStructure` (`GetClosestPlanet`, `GetAllTopMostEntitiesInSphere`),
  `MyEntityQueryType`, `MyGravityProviderComponent` (`GravityLimit`, `IsPositionInRange`),
  `MyOrientedBoundingBoxD`, `System.Diagnostics.Stopwatch`. The analyzer refused (`MDK01`)
  `MyGravityProviderSystem`, `MySession` and `MyPlanetEnvironmentComponent`;
  `MyPlanetSurfacePlacement` is not allowed by the whitelist's code (read, not built).
  - **Correction:** the plan read that C# 6 can't call a method with an `in` parameter
    (`GetWorldGravityNormalized`) or read a `ref` property (`WorldMatrixRef`). Both compiled
    with `LangVersion` 6 in the build and in the game, and ran:
    `GetWorldGravityNormalized(point)` gave the unit vector towards the planet's centre,
    `PositionComp.WorldMatrixRef` the planet's matrix.
  - **What the language version limits.** The game's compiler is still fixed to C# 6
    (read again, `MyScriptCompiler`: `new CSharpParseOptions(LanguageVersion.CSharp6, …)`),
    and it is a newer compiler held to that version (`Microsoft.CodeAnalysis.CSharp.dll`
    2.9, which knows the language up to 7.3). The version decides what a mod may **write**:
    no `in` or `ref readonly` of its own, no `out var`, tuples, pattern matching, local
    functions. It does not decide what a mod may **call**: a member of the game written
    with a newer feature is used as it is, as long as the call needs no newer syntax. An
    argument for an `in` parameter is passed without a word, and a `ref` property is read
    like any other. This is taken from the two members that ran and from how the compiler
    is set up; no other such member was tried.
- **Planets** (run). `MyAPIGateway.Entities.GetEntities` found the one planet among 16
  entities. EarthLike: `AverageRadius` 60000 m, `MinimumRadius` 59400, `MaximumRadius`
  67200; gravity component `MySphericalNaturalGravityComponent`, `GravityLimit` 103093 m;
  `PositionComp.WorldAABB` a cube of half side 131072 m (2^17) around the centre.
  - `IsPositionInRange` along +X, -Y and the diagonal: true at the surface (61095 to
    61997 m from the centre), at 2 km over it and at `GravityLimit` − 100 m; false at
    `GravityLimit` + 100 m. It is a distance compare with `GravityLimit` (read).
  - `GetClosestPlanet` gave the planet at all twelve points, also at `GravityLimit` + 100
    m: the planet's box reaches beyond its gravity here. It says nothing of gravity in
    either direction (on Pertam the box is smaller than the gravity sphere, read), so the
    director asks each planet's gravity component.
  - To follow planets that come and go (read, not run: no planet can be added in a case):
    a planet enters the world through `MyEntities.Add`, which raises `OnEntityAdd` after
    `OnAddedToScene` (so its gravity component is there), both for a world's planets and
    for `MyWorldGenerator.AddPlanet`; `Close()` marks it, and at the end of the update
    `MyEntities.Remove` raises `OnEntityRemove`. A mod hooks both through
    `MyAPIGateway.Entities.OnEntityAdd` and `OnEntityRemove`.
- **A planet's entity id over a save** (run, and read). The test planet had the id
  3868533696819502467 in the first session and the same after the save and reload in the
  second, in each of four runs. Read: a planet made when a world is made gets a new id
  (`MyWorldGenerator.CreatePlanet` sets `EntityId` 0, and `MyEntity.Init` then calls
  `MyEntityIdentifier.AllocateId`; a planet from a prefab takes the prefab's id). At load
  `MyEntities.Load` creates every entity from its saved builder with id allocation
  suspended and keeps the saved `EntityId`; nothing remaps ids on load. Save As
  (`MySession.Save(customSaveName)`) only changes the folder written to. So the id is
  stable over save, load and Save As. Not read: a new world started from the same
  scenario.
- **Players** (run). On the test server `GetPlayers` gave 0 entries and did not throw, so
  no `IdentityId`, `SteamUserId`, `IsBot` or `Character` could be seen. The world has 26
  identities: NPC ones (the economy's CEOs, the pirates and others, Steam id 0) and one
  player's, whose `TryGetSteamId` gave its Steam id though the player is not connected.
  - Read: `GetPlayers(list, filter)` appends the connected players, bots among them, and
    does not clear the list. `IsBot` is `!IsRealPlayer`. `GetPosition()` is the
    controlled entity's place: the character, the seat's block, a remote-controlled block
    wherever it is, and zero when nothing is controlled, which is so from 5 s after a death
    until the respawn. `Character` is the same object on foot and seated, the body for a
    while after a death, then null.
  - Read: `IMyPlayerCollection.TryGetIdentityId(ulong steamId)` (the mod's interface has
    this one parameter; the game's own `MyPlayerCollection` adds `int serialId = 0`) looks
    the Steam id up in the players' table and gives 0 for a Steam id nobody has. That
    table is saved with the world and keeps players who are not connected; an entry goes
    when its identity is removed, and when the player gets a new identity (read, phase 8
    review: `MyPlayerCollection.player_IdentityChanged` takes the old identity's entry out
    and puts the new one in; permanent death does that through
    `MyRespawnComponentBase.ResetPlayerIdentity`, with the old identity still there and no
    block's owner changed). So it gives the identity of a player who is not
    connected too (as `TryGetSteamId` does the other way, run above).
  - Read: `IMyPlayer.DisplayName` is set from the player's builder when the player is made
    (`MyPlayer.Init`), with the platform's icon trimmed off; a joining player's builder
    takes the identity's `DisplayPlatformName`, the name of the platform account (Steam).
    It is not the character's name and not unique.
- **Grids near a point** (run). Around a spawned truck (2 grids, the truck and its
  wheelbarrow) `MyGamePruningStructure.GetAllTopMostEntitiesInSphere(ref sphere, list,
  MyEntityQueryType.Both)` with 300 m and with 2000 m gave the same 8 entities: 2
  `MyCubeGrid` (both of the truck's), 1 `MyPlanet`, 2 `MyVoxelPhysics`, 3
  `MyForageableEntity`. The start's five grids were further. The grids' `WorldAABB` lay 0
  and 3.6 m from the truck's pivot. 100 queries took 0.07 ms for either size, in each run.
  A second query into the same list doubled it (8 then 16): it appends. Closed in a tick
  and asked in the same tick, both grids were returned with `MarkedForClose` true; in the
  next tick neither was. So a check skips `MarkedForClose` grids itself.
  - Read: it tests the sphere against each entity's stored box, allocates nothing, returns
    voxel maps, characters, floating objects, safe zones and grids, also a grid without
    physics, and none of it depends on a player being near.
- **Safe zones:** see *Safe zones*. A mod can make and remove them, so the director's case
  can test its check on real zones.
- **A long hold** (run). The hold of task 2 keeps a loose parent where it came while its
  pinned pieces are on the way. Tried with the example's truck (one grid of 509 blocks,
  loose), planned by `PlanJob` at sites 2 km apart, the same sites in every run, spawned
  through a runner of the case's own; the case set each grid back to the matrix it came
  with and the velocities to zero each tick, as `PieceHandle.Hold` does.
  - The truck alone, held 120 ticks then let go, measured 240 ticks after it came: at 5 of
    6 sites it stood 0.012 to 0.040 m from its place and turned 0.03 to 0.99°. Let go at
    once at fresh sites (three per run, four runs): 0.035 to 0.043 m and at most 0.07°.
    While held it sank 0.004 to 0.025 m in a tick before it was put back.
  - **At one of the six sites the truck broke whether held or not.** Let go at once there
    (only the engine's own hold until it has ground), it was thrown 0.05 to 0.46 m a tick
    from tick 7 to 71 after it came and lost 62 of 509 blocks (447 left, 0.80 m from its
    place). Held 120 ticks from its arrival, it lost 28 and 39 blocks in ticks 7 to 13 (two
    runs), the ticks the planet's collision came, then stood still; let go, it moved 0.30
    to 1.8 m. Spawned again at the same site while the collision was already there, it
    lost nothing, held or not (moved 0.40 and 0.51 m). Not the long hold.
  - **Why, looked into with a second throw-away case** (two runs; the spike's sites planned
    again in the same order, the bad one and a good one each given the truck twice, let
    go at once). The bad site is the third the spike planned, at place index 11 (angle
    2.585 rad of the spike's sweep; truck pivot -50877 -12313 31657); the good one 8.5 km
    from it.
    - **Nothing stood there** (wrong: a tree did, which was not looked for; phase 11a).
      Within 50 m before the spawn: the planet alone. The spike
      and this case ran first in the session, so no other case had made anything. Of the
      other cases' fixed places the nearest is 29 km away (the world's start grids 105
      km); `loose-pieces-rest` walks the same curve from angle 0 in steps of 0.035 rad and
      could come near, but runs later and sweeps. The spike's own earlier parts were 17
      and 29 km away and swept.
      In the tick the first block went: the truck, the planet and two `MyVoxelPhysics`
      entities, the planet's collision sectors (1024 m), one of which had just come.
    - **It was not planned into the ground.** The planner saw a slope of 14.3° (the
      truck's profile `Loose` allowed 15° then, and 12° since), ground from -0.001 to 0.094 m around its pivot
      (no `MaxHeightVariation` limit is set for `Loose`; the default is 3 m), and set the
      box's bottom on the highest point. Under the box on a 1 m grid (55 points) the meshed
      ground (`GetIntersectionWithLine`) lay at most 0.011 m over the height map, the
      map's slope reached 16.6°, no point was 30° or steeper (no surface detail), and the
      box's bottom was nowhere inside the mesh. Each block's lowest face was 0.045 m or
      more over the mesh. The physics shape itself, by rays once it was there
      (`MyAPIGateway.Physics.CastRay`), lay -0.007 to 0.037 m from the mesh, and the box's
      bottom at least 0.005 m over it, touching only at two diagonal corners: (±2 m, +5 m)
      and (+1 to +2 m, -5 m) of the box were under 2 cm.
    - **What broke:** only the truck's lowest layer of armour, the blocks of its flat
      underside (the truck has suspensions but no wheels, so it lies on armour): first at
      its rear end, then its front end, then two suspensions. In the first run the truck
      sank 0.012 m in 6 ticks, then in tick 7, when the collision came, was struck to 4.4
      m/s and 1.5 rad/s and lost 3, 20, 1, 1 and 23 blocks in ticks 7 to 15 (459 left). In
      the second run it lost blocks in ticks 8 to 49 while it slid 2.4 m down the slope,
      at up to 10 m/s and 3.7 rad/s for single ticks (496 left).
    - Spawned again at once at the same place (the same pose to the millimetre, the
      collision there, 16 pieces of debris of the first truck within 50 m, some touching
      its box) it lost nothing, though it fell 0.04 to 0.15 m and rocked up to 0.9 m. At
      the good site (slope 12.0°, the same height variation, 0.009 m clear of the mesh) the
      truck sank 0.011 m and stood still both times.
    - **Wrong, see *Pieces that meet the ground (phase 11a)*: a tree stands in the truck's
      box there, and it throws the truck, which breaks.** What was concluded then: the
      ground, not something in the way, and not a piece planned into the ground. A flat
      armour underside resting on two diagonal corners of a slope at the truck's limit
      rocks and slides when the collision comes, and the contact impulses break its lowest
      blocks. The same pose broke the first time and not the second, in every run, because
      the first truck cuts the ground and the second lies in the cut, not because of the
      collision being there (*Planet physics and dynamic grids*, why only the first truck
      there breaks; phase 8 task 2). The planner's checks (slope 14.3° under 15°,
      variation 0.095 m under 3 m) let it pass because they hold. Found here, not followed
      up: a `MaxSlope` for the wheelless truck lower than the profile's 15° is a matter
      for the content (Hendrik), and phase 8 does not change it. It went to 12° later in
      phase 8, for this wrong reason, and stays there by choice (phase 11a).
- **The held parent with its child** (run, four runs of three sites each). The truck with
  the wheelbarrow pinned on it, through a factory that started the wheelbarrow 90 ticks
  late while the case held the truck, until the tick the wheelbarrow was in the world
  (92 ticks), then let go; against the same plan with no delay and no hold (the
  wheelbarrow came 2 ticks after the truck). Measured 300 ticks after the wheelbarrow came,
  in the truck's frame against its authored place:
  - Held: the truck moved 0.028 to 0.036 m in the tick it was let go (at most 0.14 m/s),
    0.034 to 0.056 m in all; no block lost. The wheelbarrow lay 0.364 m from its authored
    place and turned 10.79° in 10 of 12, and 0.15 m and 43.3° in 2 (the same site, two
    runs). None fell over.
  - Not held: the wheelbarrow at 10.79° and 0.364 m in 8 of 12; 26.9°, 43.3° twice, and once
    fallen over (177°, 4.15 m off) at the site where the held one lay at 43°.
  - So holding the truck made nothing worse: the child was not thrown off and the truck did
    not jump when let go. The 10.79° is the wheelbarrow settling onto its legs from its
    authored place, as on the ground (*Planet physics and dynamic grids*).
- **The director in the game** (phase 8 task 7; run in `director-spawns` on the dedicated
  test server unless it says read).
  - **A frame:** the game's completions (a prefab that arrived opens its cluster's record
    there), then the session's update: the tracker, the director, the runner. The runner
    sees an anchor that arrived in the same update, the director in the next. A job made
    in an evaluation is stepped first in the next update. The tick has one budget of work
    (`SpawnSettings.SamplesPerTick`): the director is given all of it, the runner what is
    left, which can be 0 or below; the runner looks at its jobs all the same. When the
    director's update throws, the runner's plans get nothing in that tick.
  - **Between the last check and the grids:** the first grid usually came 2 to 7 ticks
    after the plan was handed to the runner, up to 19 at first use. The checks hold at the
    hand-over (Hendrik, 2026-12-12: accepted, no second check).
  - **Players** (read: `MyPlayerCollection.GetPlayers`, `MyPlayer`, `MyCockpit.AttachPilot`,
    `MyRemoteControl`): `GetPlayers` walks a dictionary and allocates one enumerator a
    call; `Character` is the identity's character, the same seated and on foot; a seated
    character has its physics off, so nothing is asked of its physics. The world takes
    the character's `PositionComp` position, never `GetPosition()`. **Not shown by any
    case:** the test server has no player. The run by hand of task 9 (Hendrik,
    2026-12-13, single player, so as host; *Admin commands*) had on its list on foot, in
    a seat, dead and respawned, into orbit and back and a safe zone; he reported it fine
    and gave no detail for each. Remote-controlling far away, the gravity's edge and a
    client who joins were not on it and are not seen.
  - **Which planet:** in range of the gravity component (read: `IsPositionInRange` is
    `<=`, the edge counts); of several the smallest distance to the centre less the
    average radius, of equal ones the smaller entity id. An approximation: the ground of
    EarthLike is 1095 to 1997 m over its average radius (*Terrain sampling*).
    `/sy theme … at` takes `GetClosestPlanet`, the nearest centre among the voxel boxes
    that hold the point: for a moon in its planet's gravity the two can differ.
  - **Planets kept:** the world listens to entity add and remove and then reads the
    planets there are (read: both events are raised on the update thread, from
    `MyEntities.Add` and the removal; the mod's wrapper removes a handler by target and
    method). A planet added later was kept; one that was closed was gone in the call and
    in the next tick; an unloaded world keeps what it had. A job that is
    running when its planet goes is not stopped (Hendrik, 2026-12-12; a job lasts 3 to
    21 ticks, and planets go at an admin's setup, not in play); run in
    phase 11a: in the tick of the close the ground is as before, a tick later every
    query gives the world's origin, without an exception, as the reading of
    `MyPlanet.BeforeDelete` and `MyEntity.Delete` had it. `PlanetTerrain` still has the
    centre it kept, so a truck planned on it was accepted, at the origin. Hendrik decided
    again to leave it, 2026-12-23).
  - **Grids near a candidate:** in the tick a grid is closed the query still gives it,
    marked for close; the check leaves it out from that tick on. The check takes the
    nearest point of a grid's `WorldAABB` (read: `BoundingBoxD.Distance` is 0 inside), not
    its pivot, and no grid without physics.
  - **A moon for a case** (`director-spawns`): `SpawnPlanet` puts the planet's centre
    28.4 km from the position it is given, so the case spawns one far off first to
    measure that. With a moon inside the test planet's gravity (which reaches 103,093 m),
    a point 1500 m over the moon and 30 km over the planet's ground is in both gravities,
    and the world gives the moon.
  - **Changes of owner, told twice** (`cluster-claimed`; read `MyCubeGrid.SmallOwners`,
    `RecalculateOwnersThreadSafe`, `ChangeBlockOwnership`): reading `SmallOwners` after a
    `ChangeOwner` recalculates and raises `OnBlockOwnershipChanged` on the spot; the
    recalculation the game had scheduled still runs in its after-simulation and raises it
    again, grid by grid in the order of a `HashSet<MyEntity>`, which is not the order of
    the calls and was not the same in every run (14 of 15 runs one way).
  - **Measured, with the settings as shipped, on EarthLike, warm unless it says so**
    (`director-measured`, 2026-12-12, example content, an empty server):
    - A spawn, from the hand-over to its end: Farm 8 ticks at first use and 5 after,
      Paddock 12 and 8, Works 15 (34 in one run). A whole job, from its start to the slot
      free: 7 to 21 ticks when it spawned, 3 when it found no site.
    - 100 places spread over the planet, placing only: 71 found a site, 29 none, every
      one of the 29 for the ground at all 24 candidates. A job that found a site needed 1
      to 24 candidates, the median 6, the mean 7.7. The limit is 96 since phase 11a, with
      other figures here and for the queue (*Finding a site*).
    - A queue of 8 made-up players on one slot, run twice in the session: a job starts
      only at a run, every 60 ticks, and held the slot 3 to 28 ticks, 17 to 20% of the run
      interval in the mean.
    - **The director's update, game thread.** The first of a session that evaluated took
      15 ms and the first that stepped a job 46 to 81 ms; in the second pass of the same
      session the same two took 0.02 and 0.6 ms, so it is the first use of the code (roll,
      planner, checks), once per session. Warm, an update that stepped a job took 0.5 ms
      typically and 0.9 ms at the slowest of 18; one that only evaluated 0.015 ms; one
      that did neither nothing to speak of. Of 8 ms for 19 job steps (7399 samples, 115
      candidates checked) the terrain took 2.6 ms, the grid queries 0.18 ms for 115, the
      safe zones 0.12 ms, the hand-over to the runner 0.007 ms for 5, and the rest (the
      planner between its samples, the engine's own checks, the roll) 5.1 ms. The case's
      players are made up: what the real `Players` costs is not in it.
    - **The runner's update, game thread:** 0.02 to 0.05 ms typically with a spawn in
      flight, nothing to speak of with none. **Not explained:** single updates of 9 to 12
      ms, in both passes, also with no spawn in flight and nothing started or arrived. The
      case times from outside and can't tell the runner's own work from a pause of the
      thread; `System.GC` is refused by the analyzer (`MDK01`), so a collection can't be
      counted.
  - **The runner's blocks** (`runner-block-budget`): a piece is started while the blocks
    started before it in the tick are under 1000, so one piece goes over, also across two
    jobs; with the deduction taken out the case fails.
  - **Since the phase 8 review `director-measured`** counts an evaluation by a change of
    the record's evaluation tick (it counted every record made, so eight for the first
    run of eight players, of whom four are evaluated), times its own second grid query
    apart from the director's time, and marks a measurement that did not complete as
    `INCOMPLETE`. The numbers above are from before.
  - **The grid query is a frame behind for a box that changed** (read, phase 8 review;
    the tree's part run with the game's `MyDynamicAABBTreeD`): a block built on a grid
    changes its box at once, but `MyGamePruningStructure.MoveEntity` only notes the
    entity, and the proxies move in `MyGamePruningStructure.Simulate`, after the
    components' before-simulation update, where the director runs. A grid whose box grew
    into the clearance in the same frame is found by its old box, so the check can pass
    by the width of what was built (2.5 m for a large block). Left as it is.

- **The site checks left out** (design §5.2; Hendrik, 2026-12-11).
  - Run, called once at the test site: `MyVoxelBase.GetMaterialAt(ref Vector3D)` gave
    `Ice_03` 1 m under the surface. `GetVoxelContentInBoundingBox_Fast(localBox,
    worldMatrix)` (box in the matrix's frame) gave (447.6, 0.448) for a cube of 8 m around
    that point: content summed and its share of full. `GetIntersectionWithLine(ref LineD,
    out Vector3D?)` met the planet 0.009 m from the surface `PlanetTerrain` samples.
  - Read: dug ground shows by those two, coarsely by the second; the storage's own record
    of a modified range is not reachable. Trees and boulders exist only in environment
    sectors, which are not there 2.5 km from every player, and the game's call that makes
    and clears them is not on the whitelist (`MyPlanetEnvironmentComponent`, refused
    above). Another call clears trees in a sector that exists, see "Trees and boulders
    in a site (phase 11a)". The water mod answers on mod message 50271 (`WaterAPI` in the
    MES reference).

- **How many candidates a tick can take** (by arithmetic, from the review of phase 8 task
  5, not measured as such): `CandidatesPerTick` limits only the candidates refused by a
  check or by the ground point. One that passes the checks and is rejected by the planner
  costs about 50 terrain samples, so with 500 samples a tick about ten candidates can go
  through every check, the grid and safe-zone queries among them, in one tick.

## Marker sync (design §8a)

- `MyAPIGateway.Multiplayer.RegisterSecureMessageHandler` on both sides, called on the
  update thread (the first update, not `LoadData`). On the server the sender's Steam id
  tells who sent. On a client **`fromServer` does not tell that the server wrote the
  message:** what another client sends with `SendMessageToOthers` is passed on by the
  server and arrives with `fromServer` true. A message a client must be able to trust
  needs something only the server and that client know (the commands use a ticket, see
  *Admin commands*), or content that does no harm when forged.
- More about messages, by the game's code:
  - On a machine that is the server, `SendMessageToServer` calls the handler inside the
    call, with `fromServer` true and the local player's Steam id (0 on a dedicated server).
    A server's handler tells by the sender id, never by `fromServer`.
  - `SendMessageTo` on the server to its own id reaches the local handler, also at once.
    The engine never does that: its handler would take the line for a command
    (`ScrapyardSession.Reply`).
  - Unreliable messages over 1024 bytes are refused. For reliable ones no limit was found;
    the writer splits at 1,000,000 bytes.
  - The game's list of handlers is static and outlives a session. A handler that could not
    be taken out is called in the next session of the same process; the session object
    therefore ignores messages once it is unloaded.
- The core uses two independent secure message handlers. Admin commands
  and their replies use 21337 (`CommandServer.Channel`). `CommandWire`
  fits a ticket, newline and text into 2000 bytes. Signals use 21338
  (`SignalWire.Channel`) with a connection GUID and a 4096-byte limit
  per reliable message. Only the standalone probe uses 21339.
- The server batches signal changes once per 120-tick sample at most
  (two seconds at normal speed). Content is loaded on the server only
  (design §4.1), so each marker includes its label. See the
  [packet layout](plans/2026-12-13-phase-10-signals.md#binary-messages)
  for the byte counts and limits.

### Phase 10 task 1 — Standalone signal probe

**Read in game build 01_211_019.** These are the checks for the probe, before
the player runs.

- `MySession.RegisterComponentsFromAssemblies` separates components by mod context. The
  mod's `Draw` is in the list called by `DrawSync`. `MyScreenSpaceSprite`
  and `MyScreenSpaceText` accept pixel positions on the default `BelowHud`
  layer and can decline a draw. The stock material `WhiteDot` and font
  `White` exist in the definitions. Check availability again at draw time.
- `IMySession.Camera` is the main camera. Both implementations of
  `MyCamera.WorldToScreen` transform by the view-projection matrix, including
  the divide by w in `Vector3D.Transform`. The probe rejects points behind
  the camera first and maps the projected centre to half the viewport plus
  its offset. The probe uses character distance. The integrated HUD
  has used camera distance since [Task 7](#phase-10-task-7--solo-acceptance).
  `IMySession.Config.HudState`
  reads the game setting. A missing or dead character suppresses the draw.
- `MyModAPIHelper.MyMultiplayer` registers handlers on the update thread and
  calls a targeted handler only on a matching recipient. The reliable send
  returns true after raising the event, before there is proof of delivery.
  The local sender is the local human player's Steam id, except on a
  dedicated server. `MyPlayerCollection.GetPlayers` enumerates players,
  `IMyPlayer.SteamUserId` is the Steam part of the player id. The probe
  filters bots and checks the character for close and death before using
  its world matrix. A local host needs the local human player to exist
  before sending to itself. For the answer the probe decodes the bytes
  directly on a host. It does not measure a second network round trip.
- The server sends a point, test kind, join number and request sequence.
  Both displays derive a short label from those fields. This exercises
  placement and delivery. It leaves arbitrary label text for the real wire.
  `MyAPIUtilities` raises the local chat event with the by-reference send
  flag. The standalone component takes only `/syprobe` and its arguments.
- The stock client checks the checkpoint mod list in
  `MySessionLoader.LoadMultiplayerSession` before downloading. The filtered
  server announcement in `ScrapyardTestHost` does not change this list.
  `MyDedicatedServerBase` signs in anonymously. The game Mods screen calls
  `PublishModAsync` with Public visibility. Use a separate publisher that
  sets Unlisted on the first submission. The game's Workshop mod tag is
  `mod`.

**Run without a player.** A separate offline Torch instance loaded the probe
alone via the test host on 2026-12-13. The log shows the script assembly loaded
and `probe-01` registered on tick 1 with server true and display false. The
run reached game ready. This checks compilation by the game and registration.
No client joined. The server was stopped by the harness. No unload, Workshop
download, HUD output or network delivery is established by this run.

**After independent review.** Repeated the offline run on a copy of the
prepared dedicated save with an offline mode and local mod entry. The game
loaded `SYProbe02`, registered `probe-02` at tick 1 and reached game ready.
That run did not exercise the player instance. A submitted draw records
a call to the API. Seeing the result requires a player. A send
return is similarly distinct from receipt. The probe now logs stale requests
and rejected directions or positions.

Read in `MySpaceRespawnComponent`, `MyRespawnComponent` and
`MyTerminalBlock`. A creative join with no specific respawn entity can pick
from working respawn points without filtering by identity. The public spawn
path checks access, treats no ownership as friendly and can still fail a
spawn position check. The platform has a medical room and a reactor. The
player spawned successfully. Whether the game offered the medical room or
used it for the spawn is unknown.

The packet tests exercise valid message sizes and round trips, magic and
kind, nonpositive sequence, negative join, invalid part, nonfinite vector,
truncation and damaged payload. They do not execute the live handshake,
nonce comparison, sequence tracking or split assembly.

**Run in single player, 2026-12-13.** Hendrik reported that the probe worked.
The three screenshots show the amber icon and the labels `Join #1`, `Large #2`
and `Split #3`, each at 5000 m. They match the second load in the same game
process (`SpaceEngineers_20261213_211103414.log`, game 01_211_019).

- The first load retried from XML before the probe started. Both successful
  loads of `SYSignals Local` registered the local `probe-02` once on tick 1.
  The server found a live character on the first request. The game called
  the request handler and the local reply was applied before the request
  returned. Each session logged one unload. No duplicate application or
  probe error was logged.
- At 3440 × 1440, offset zero, `WhiteDot` and `White` were available.
  The first session's `show` projected to (1720, 720). The camera turned
  past the screen edge and behind the initial point. Three cycles through
  HUD modes 2, 0 and 1 kept the draw in 2, hid it in 0 and resumed in 1.
  The automatic point follows the character's initial forward direction,
  so it can start away from the crosshair. Only `show` uses camera forward.
- The 4096-byte local reply and both 2048-byte parts passed their pattern
  checks in each session. The first part was held and the set applied once
  on the second part, at ticks 4067 and 4127 in the first session, 3947 and
  4007 in the second. Both splits were in view. The screenshot shows the
  second session's completed label. The first session applied the empty
  set on tick 4906. Neither run has visual confirmation of clearing.
  The log only shows one viewport size. It does not distinguish the cockpit,
  camera block or menu states.

**Pixel check.** The screenshots are crops. Each amber dot spans 18 × 18
pixels. I measured from the midpoint of the crosshair's horizontal bars to
the centre of the dot, with positive offsets right and down. For comparison,
subtract the viewport centre (1720, 720) from the first draw logged for
each label in the second session.

| Label | Screenshot offset (px) | First logged offset (px) |
| --- | ---: | ---: |
| Join #1 | (43, 82) | (0, 125) |
| Large #2 | (134, 103) | (134, 104) |
| Split #3 | (78, 119) | (123, 94) |

The probe logs entry into the drawing state, so the camera can move between
the logged draw and the screenshot without another log line. The captures
have no matching frame numbers. Only `Large #2` agrees within a pixel.
For a projection check, hold the camera still and compare a marker with a
visible world reference away from the screen centre.

**Run on the dedicated player server, 2026-12-13.** Steam returned Unlisted
for [item 3855806580](https://steamcommunity.com/sharedfiles/filedetails/?id=3855806580).
The fresh player instance, without the test host plugin, downloaded the item
successfully. All three scripts matched the local test and staged files by
SHA-256. Torch loaded `SYSignals` under game 01_211_019, registered `probe-02`
from the Workshop folder on tick 1 with the display off and reached game
ready. The log and Windows UDP endpoint both showed `127.0.0.1:27017`.

**Run with a player on the same PC, 2026-12-13.** The stock client connected
to `SYSignals` by Direct Connect. It downloaded the probe and Torch's own
`TorchServerMod` (3270275515). The probe registered from the client's Steam
Workshop directory with `server=False display=True` even with the local
mod still installed. All three scripts matched the staged hashes there too.
Across the two connections the client logged all 11 reply packets in the
order the server sent them, including both parts of the split reply.

- The first request arrived **before a live character existed**. The client
  asked on ticks 1, 121 and 241. The server received all three. It could
  match the third request to a live character and sent the point. The client
  applied the answer on tick 241 and submitted a draw on tick 242. The
  request returned before the reply arrived, unlike the host's local call.
  Keep the readiness retry independent of the director's player evaluation.
- Hendrik reported `/syprobe show` at the crosshair and the same marker
  position after `large` and `split`. In the client log, all three
  `show` commands across both connections submitted the draw at (1720, 720)
  on the 3440 × 1440 viewport. The world coordinates recorded for `Show #4`,
  `Large #5` and `Split #6` match exactly, as do `Show #8` and `Large #9`.
- The client received `Large #5` as one reliable 4096-byte reply and
  verified its pattern. The server sent the two 2048-byte parts of
  `Split #6` on ticks 7794 and 7854. The client held the first on tick
  2174 and applied the set once on receipt of the second on tick 2233.
  Both patterns matched. The tick gap can differ at the receiver. The
  marker was off screen throughout the transfer. The first draw of
  `Split #6` was on tick 2284. Only the log establishes when the update
  took effect. `Large #9` also arrived behind the camera. The distances
  logged at draw time spanned only 4994–5000 m.
- The client applied `Clear #7` on tick 2826 with the marker already off screen.
  `Clear #10` applied an empty set on tick 3997 after a visible draw. The
  player did not separately report the visual result of clearing. These
  sizes worked on this connection. The run did not find an upper limit or
  measure delivery under load.
- Reconnect in the same game process, with the same server still running.
  The first client session unloaded on tick 4246. On the second join the
  server matched a live character immediately and assigned join 2. The
  client sent its fresh request on tick 1 and applied `SY 2 / Join #1` on
  tick 2. It had no camera or live character on tick 3 and submitted the
  first draw on tick 10. Keep a complete set received before the view is
  ready. A missing camera should only suppress drawing. The second session
  unloaded on tick 1798. Neither log showed a probe error or duplicate
  application. The player server was stopped after disconnect. Its log
  does not establish that the server's unload handler ran.

**Reading the logs.** Use the numbered recipe in the
[phase 10 plan](plans/2026-12-13-phase-10-signals.md#hands-on-recipe). Match
`SYProbe` lines by build and loaded mod path. Tick counts are local to each
session. Compare the order and sequence numbers across logs. Each machine has its own
clock. In each log, `pattern OK` checks the fixed
header rules and every byte of the long payload's test pattern. A matching
nonce, sequence and kind are checked before application. A split must show
a held part and exactly one application after both parts. An empty set
must say `label=empty`. Capture the visible result separately.

### Phase 10 task 2 — Signal configuration

**What is built.** `SignalXml` reads three optional strings under a theme
or the manifest's `Defaults`. The loader still reads content schema 1.
`DefinitionBuilder.ReadSignal` parses one declaration at a time and stores
the valid fields in `SignalValues`. A missing or invalid field stays null
until `ValueResolver` fills the theme from its own mod's defaults and then
the built-ins. An explicit false or black (#000000) survives inheritance.
A bad shared value warns once where it was written.

- A new `ThemeDef` has its own `SignalDef` with enabled true, label
  `Salvage` and packed RGB `0xFFC341`. Disabling the signal preserves the
  other fields. A mod extending a theme only contributes slots. Putting
  `Signal` on the extension makes `AddTheme` reject it before resolution.
  The base theme stays in the registry, even for an extension in its own mod.
- The scanner warns about an unknown attribute, text or a child inside
  `Signal`. Only repeated recognised siblings mark the `Signal[0]` path,
  which makes the builder inherit all three fields. The scanner warns once
  per parent about duplicates, even for three or more copies. A foreign default
  namespace puts the element outside the reader's count. The ordinary
  checks on the surrounding definition and file still apply.
- Labels are checked before trimming for C0, DEL, C1, U+2028, U+2029,
  U+200B, U+202D and U+202E. After trimming they must contain text and
  take at most 64 UTF-8 bytes. The loader never truncates the text.
- `SignalSettings.Allows` checks the world switch and a non-null theme's
  resolved enable flag. The switch starts off. The defaults are 8000 m
  visible, 2000 m discovery and 3 seconds visible every 15 seconds.
  Task 4 uses the discovery range in the server session. Sync and drawing
  are later tasks. The admin file belongs to phase 11.

**Read and checked.** The installed game's `MyAPIUtilities.SerializeFromXML`
uses `XmlSerializer` and `XmlReader.Create` on a string reader. The unit
tests use the same path. A reference such as `&#10;` reaches validation
as a control. The XML reader itself rejects `&#0;` and `&#x1F;` before
the builder has a field to fall back from.

**Run on 2026-12-13.** The complete registry fixture loaded all three
themes with one warning for the future `Settings` element. Farm overrode
only the label. Line disabled its signal and inherited the label. Row
inherited all three fields. The Torch case `content-files-readable` checked the
game's reader against inline signal XML. It preserved `Épave`, an invalid
boolean as text and an omitted attribute as null. It converted a literal
newline to a space and preserved an escaped newline. This covers the
reader. The full fallback tests ran in the unit suite. In Task 6, load a
non-ASCII label from a real mod file and check both the decoded text and
the glyphs drawn by the game. The inline XML check bypassed file reading.

After review, the build had zero warnings and errors. All 2744 unit tests
and 36 Torch cases passed (31 before restart and 5 after). The second
report began with `RUN 2026-12-13T21:04:56.4755889Z`.

### Phase 10 task 3 — Discovery persistence

`ClusterRecord.Discovered` starts false. Reopening the same live id,
adding grids and losing part of the cluster preserve the flag. A repeat
spawn has its own id and starts undiscovered. The record carries no
decision about whether a signal is enabled. That depends on the current
world and theme settings.

`TableText` reads and writes `scrapyard-table|2` only. A `cluster` line
has 15 fields. The last two are `OnlyUnownable` and `Discovered`, each
exactly `0` or `1`. Unit tests check both orders of the values against
literal text separately for the reader and writer. They also cover
malformed flags, the version check with no live records and a discovered
record that survives load while its placement job ends.

**Development saves.** Version 1 has no migration. In the existing failure
path, `ClusterTracker.Load` returns the original text as `unread` and an
empty table with clock 0 and next id 1. The grids stay in the world.
`ScrapyardSession` skips the director for that session. A successful save
writes the new table and keeps the original under `Scrapyard.Table.Unread`.
There is no automatic recovery from that copy.

**Run on 2026-12-13.** The Torch test set the completed Farm's flag to
true to simulate a visit and left the half-built cluster's flag false.
After a world save and restart, both live records still had those values.
The loader also rejected a synthetic v1 table with one version error
and returned the exact input as `unread`. The run did not test a player
approach or the write of `Scrapyard.Table.Unread` in a damaged world.

The build had zero warnings and errors. All 2756 unit tests and 36 Torch
cases passed (31 before restart and 5 after). The second report began
with `RUN 2026-12-13T21:36:49.2414582Z`.

### Phase 10 task 4 — Server discovery and signal eligibility

**What runs.** Each server session owns a `SignalScan`. Its first update
and every 120th update thereafter check the live table after `UpdateEngine`.
An empty table skips the player query. Otherwise `GamePlayers.Positions`
reads the players once before any flag changes. Both scratch lists clear
in `finally`. A failed read leaves the records untouched and the next
attempt waits the normal interval. The session guards this work separately
and releases the scan before unloading tracking.

The scan records visits to all live clusters, even during placement and
with world or theme signals off. `SignalScan.Select` separately copies
the id, centre, label and RGB colour of eligible placed clusters in table
order. It clears the caller's list even with the world switch off.
The session has no consumer for that list yet. Task 4 sends no signal
messages. When delivery is added, an empty table must still allow removal
of previously sent markers.

**Read in the game.** `MyPlayerCollection.GetPlayers` appends online
players. `MyPlayer.IsBot` is the inverse of `IsRealPlayer`, and
`MyPlayer.Character` returns the identity's character. `GamePlayers.TryPosition`
contains the director's existing live-body check and position read.
The director still handles its own planet and safe-zone checks. Discovery
needs neither. See *Director* for seated and remote control behaviour.

**Run on 2026-12-13.** Unit tests used supplied positions. They checked
the cadence, failed reads, inclusive 3D edge distance, invalid geometry,
player order, placement and claims. After a save and reload, enabling
the world or theme or restoring the missing theme revealed only the
unvisited cluster.

Keen recorded one `signals: first discovery scan complete` per start
(22:50:32.7457 and 22:53:09.7163 local), with no scan errors. This line
comes from the session after querying the players. In `table-saved-first`
the game adapter returned no live positions. The case supplied the
Farm's centre to `SignalScan.Discover` for that record alone. After
restart the Farm remained discovered and the half cluster remained
undiscovered. No human joined. The director's shared live-character
path and discovery by a real player, including in a seat or during
remote control, still need the Task 7 player test.

The build had zero warnings and errors. All 2789 unit tests and 36 Torch
cases passed (31 before restart and 5 after). The second report began
with `RUN 2026-12-13T21:53:09.7193581Z`.

### Phase 10 task 5 — Registration and delivery checks

**Read on 2026-12-14.** The installed game's
`MySpaceGameDefaultIlChecker.AllowDefaultNamespaces` allows `System.Guid`
for ModAPI scripts. The installed 64-bit .NET Framework's
`Guid.NewGuid()` calls Windows `CoCreateGuid`. Microsoft documents
[122 bits of strong entropy on Windows](https://learn.microsoft.com/en-us/dotnet/api/system.guid.newguid?view=netframework-4.8#remarks).
The proposed use is a fresh random value echoed to the requesting
client. It provides no protection if another party can read that value.

In `MyModAPIHelper.MyMultiplayer`, reliable `SendMessageToServer` uses a
server event. Targeted `SendMessageTo` supplies the recipient's endpoint
and `HandleMessageClient` checks the recipient against `Sync.MyId`.
The secure handler receives the network client's Steam id on a remote
request. On a remote reply the direction flag comes from comparing the
event sender with `Sync.ServerId`. See *Marker sync* above for the
forwarded broadcast and synchronous local cases. The targeted
`ModMessageClientReliable` event carries both `[Server]` and `[Client]`.
Whether a client can relay a targeted message via the server was not
tested. Apply the same GUID check to all remote replies.

Both reliable send methods return true after raising the event. The
return value cannot detect a lost update. A thrown call can be retried
on the next sample. For an undetected loss the proposed recovery is the
next changed set or the periodic refresh after 1800 ticks for a live
player. Registration has its own retry schedule.

`IMyPlayerCollection.GetPlayers` enumerates `MyPlayerCollection.m_players`
without a character check. `MyPlayer` exposes its player id's Steam id
as `IMyPlayer.SteamUserId`. On the server, `Multiplayer_ClientRemoved`
removes the players for the departing Steam id with
`removeCharacter: false`. A character can outlast the player entry.
These reads do not establish when the first player entry appears relative
to a registration request.

**Built outside the repository.** A C# 6 net48 check with the core's MDK2
packages compiled `Guid.NewGuid()`, `ToByteArray()`, the byte-array
constructor and comparisons with zero warnings and errors. This was a
compiler and analyzer check only.

**Built and run outside the game.** A separate net48 check with the same
analyzer confirmed that `Encoding.UTF8.GetString` substitutes U+FFFD for
the broken sequence `C3 28` and keeps the following parenthesis.
`new UTF8Encoding(false, true)` threw `DecoderFallbackException` for it
and accepted the correctly encoded U+FFFD (`EF BF BD`). The check built
without warnings or errors. No change to the admin command decoder.

### Phase 10 task 5 — Exchange in the test harness

**What runs in the core.** `GamePlayers.Roster` supplies a service id and
an optional live position for each connected human. `SignalScan` reads
once per due sample and finishes discovery before any selection. With
no delivery component in `ScrapyardSession`, the empty-table shortcut
still applies, and no handler for 21338 is registered. Discovery runs
independently of the switch. No live signal traffic or HUD drawing yet.

**What runs in the harness.** `SignalClient` generates a connection GUID.
`SignalServer` answers registration in either switch state and, when
enabled, shares the scan's roster. On an empty table any registration,
including a pending one, still requires a sample. Unregistered players
can discover a site before a registered player receives it. An observed
death clears even an empty set. A respawn sends a fresh set. Both sides
count rejected messages without logging the payload or GUID.

The [binary format](plans/2026-12-13-phase-10-signals.md#binary-messages)
uses strict UTF-8. Invalid local data leaves the previous result intact
and triggers a warning and a retry. Overflow sends a 30-byte status
instead and hides the old set. The server limits repeated warnings of
each kind to one per 3600 ticks. The client logs overflow once per
incident. Its highest accepted sequence survives incomplete transfers
and their expiry. It holds at most 64 packet copies plus decoded data
for one transfer, in addition to the last complete result.

**Measured in memory.** In `SignalDeliveryTests`, 2560 maximum-size
markers used 258576 bytes in 64 messages. The client applied the whole
set on the first scan tick, synchronously. Marker 2561 caused overflow.
Removing it restored the same 2560 markers. The unchanged and overflow
cases stayed silent for 14 samples and refreshed on the 15th. This
measures packet bytes and test ticks only. The probe's loopback result
remains the only network evidence. Check real latency, load, host
readiness and roster timing during live integration.

**Read in the installed dedicated server, 2026-12-14.** On EOS,
`MyEOSServerDiscovery` writes the numeric service user id to
`MEMBER_SERVICE_ID`. `MyEOSPeer2Peer` maps that id to the EOS
`ProductUserId` for sending and back when reading. The player request
checks the id against the sender. The roster's `IMyPlayer.SteamUserId`
and the secure handler's sender both expose the numeric service id.
Use it directly when targeting a reply. This checks the id path only.
No live EOS client joined.

**After independent review.** Reject a zero sender on the host path
as well as on remote requests. `MyPlayer.PlayerId.IsValid` requires a
nonzero id. Added checks for a well-formed 4097-byte part, replacing
a pending registration before eviction and reconnecting mid-batch.
Task 6 must hide markers without a live body even if the death clear
is lost, and check roster continuity during respawn. Use 64-bit ticks
for the HUD cycle. A valid connection GUID does not protect against a
corrupted sequence number that still passes validation.

**Final run on 2026-12-14.** The solution built with zero warnings and errors.
All 2862 unit tests and 37 Torch cases passed (32 before restart and
5 after). The final report began with `RUN 2026-12-14T08:25:42.4593225Z`.
Keen recorded one first discovery scan per start, at 09:23:03.3409
and 09:25:42.4558 local. The playerless `signal-exchange` case created
a GUID in the game and used synthetic players and a local byte transport.
It checked both registration states, strict UTF-8 rejection, a two-part
set received out of order and the clear when the last marker disappeared.
The real roster was empty in `table-saved-first`. The Farm and half-cluster
restart checks still passed.

### Phase 10 task 6 — Player setup and HUD checks

**Test items, 2026-12-14.** The [registry](../tools/WorkshopTestItems.json)
holds the persistent test-only ids. Look up the id there and verify
the app, owner, title, mod tag and Unlisted visibility for each update.
The [probe](https://steamcommunity.com/sharedfiles/filedetails/?id=3855806580)
stays on `probe-02`. All three script hashes matched across the checkout,
staging, local mod, client Workshop copy and player server download.
The [core](https://steamcommunity.com/sharedfiles/filedetails/?id=3856055120)
and [example](https://steamcommunity.com/sharedfiles/filedetails/?id=3856055153)
started with the runtime files from `f934e90`. Steam confirmed both
Unlisted. The publisher records each allocated id outside the package
before submission and verifies it against the registry. Never replace
an existing id on a failed upload.

**Baseline server run.** `SY-Torch-Player` loaded `SYSignals Earth` from
the stock PC Earth Planet template on 01_211_019. The probe's space
platform has no planet for the Farm command. The new creative save keeps
EarthEasyStation's shared medical room and grants Admin in that save only.
The server bound to 127.0.0.1:27017. The logs show both Workshop downloads
succeeded, both prefab paths, core start, 14 prefabs read and one content
mod with 14 structures, five pools and two themes. No content errors,
warnings, disabled entries or missing placeholder report. Ownership
reset, selective physics and trash removal were off. The director started
with six planets. The server reached game ready at 09:45:33.4050 local.
The 140 core and 21 example files on the server matched the approved
SHA-256 manifests. This checks server setup only.

**Baseline player run.** The stock 01_211_019 client joined the Earth
server at 09:49:09, downloaded both Workshop items, logged their
prefab paths and loaded the core. All 161 downloaded files matched
the manifests on the client too. The game logged a missing checkpoint
camera entity before respawn. The template character had been removed.
The player did spawn, and the director placed a Farm as cluster 1
at 09:50:32. The first discovery scan completed at 09:50:33.
The server accepted `/sy director off` at 09:50:41 and
`/sy theme Farm seed 1` at 09:50:48. It logged the Farm plan, then
several `/sy clusters` requests. Hendrik confirmed a second cluster
spawned. The command's final reply goes to chat. There was no separate
completion line for that spawn in the server log. The baseline had no
live signal exchange or HUD.

**Read in the game.** `MyGuiScreenHudSpace.Draw` checks transition and
`MyHud.IsVisible`. Its marker pass also checks minimal and cutscene
flags. `MyHud.UpdateBeforeSimulation` checks for a live local character
outside the medical screen, with a separate turret-controller exception.
Scrapyard always requires a live body. `IMyGui.GetCurrentScreen` returns
the selected terminal page when open and `MyTerminalPageEnum.None` when
closed. `MyGuiScreenGamePlay` can open the main menu without assigning
`ActiveGameplayScreen`, so that property alone cannot identify pause.

**Local probe run, 2026-12-14.** On build 01_211_019 Hendrik reported
the display looked fine and the signal stayed behind the open terminal.
Keep the probe's `BelowHud` layering. The client log
`SpaceEngineers_20261214_094444812.log` showed `Show #2` at (1720, 720)
on a 3440 × 1440 viewport at 5000 m and later at 4972 m. The point
passed off screen and behind the camera. The HUD cycled through 2, 0
and 1, with drawing suppressed in mode 0.

Hendrik noticed the position change after saving and reloading.
The probe unloaded at tick 6307. On reload it created `Join #1` at
5000 m in the character's forward direction. It never saves the
camera-directed `Show` point. The core instead reads the saved centre
and discovery flag from `TableText`. Verify marker persistence separately
with a live cluster. This log segment does not establish a second
viewport or a visible clear.

**Dedicated probe run.** With the Earth server stopped, the player
instance loaded `SYSignals` and the existing Workshop probe. The client
log `SpaceEngineers_20261214_095606567.log` shows `probe-02` from item
3855806580. The first request had no live body. The second returned
the initial point at client tick 122. The player used `show`, cycled
HUD modes, cleared a visible point at tick 1021 and disconnected.
Hendrik confirmed the dot in full and light HUD, hidden in minimal
and gone on clear. The client unloaded the probe at tick 2320. The
second resolution was skipped.

### Phase 10 task 6 — Integrated signals

**Read in the game.** `MyHudMarkerRender.PointOfInterest.Draw` places
a direction indicator for an off-screen GPS. The normal GPS name
opacity is full up to 0.03 HUD units from centre and falls quadratically
to zero at 0.15. `MyGuiManager.CalculateHudSize` uses width 1 and
height equal to the screen aspect ratio's reciprocal. Distance text
stays visible below the icon and changes from scale 0.7 to 0.5. The
game's `AppendDistance` uses more digits for kilometres. Hendrik chose
at most one decimal and no trailing zeroes in both units.

**Implementation.** `SignalView` uses the real camera projection in
front. To the side and behind it takes components along the camera's
right and up axes without perspective division. It pins a chevron
24 pixels inside the viewport, with a right turn for directly behind.
Two rotated bars using the stock `SquareSimple` sprite form the arrow.
Only a dot near the crosshair carries a name. Task 6 used distance from
the live body. Task 7 moved distance and visibility to the active
camera. No GPS entries are created. A single simulation clock starts
at the first complete nonempty set with a usable body and view, and
does not restart on refresh or clear. Menus stay above the artwork.

**Automated run on 2026-12-14.** Zero build warnings or errors, 2911
unit tests passed. `RUN 2026-12-14T09:25:53.2414743Z` reports 38 Torch
passes (33 + 5). Both sessions registered 21338 on tick 1 with server
true and client false. The first discovery scans completed at 10:23:15.6124
and 10:25:53.2314 local. `signal-session` sent a registration through
the real handler and observed one rejection for sender zero. The same
sender's two commands on 21337 produced one unticketed admin refusal.
No signal replies, client or display were present. The separate
`signal-exchange` case still uses local bytes and synthetic players.
After the initial review the unit tests added a throwing request and
reply followed by a successful retry, corner angles and exact distance
placement near the bottom edge. The game scripts stayed unchanged.

**Local timings.** The debug harness supplied one or 16 players and a
stationary set of `Salvage` markers. With 16 players the median of
56 unchanged samples was 0.014 ms at 10 markers, 1.21 ms at 1000 and
7.30 ms at 6000. Continuing overflow at 7000 cost 13.59 ms per sample.
The first batch per recipient used 1, 11 and 64 parts respectively
(486, 43456 and 260576 bytes). Overflow sent one 30-byte report.
The view harness placed
points around the camera and used a synthetic perspective projection
and a counting draw callback. Across 120 visible frames, median CPU
time was 0.008 ms at 100 points, 0.077 ms at 1000 and 0.465 ms at 6000.
These measurements exclude the game's drawing, network and roster APIs.

**Integrated stages, 2026-12-14.** Package manifests are in
`SY-Phase10-Work/Task6/Integrated-20261214-100855`. The two variants
differ only in the stage's signal enable flag and the example Farm's
`Bergung ÄÖÜ – Épave` label. Reversing each edit restored the source bytes.
Manifest SHA-256 values below are for the ASCII path and hash lists.

| Test id | Default | Enabled player test |
| --- | --- | --- |
| 3856055120 | `40F87D2C55F1E274D1CEE45F13F3738DA59806F0779EE6D8F220765570A776B4` | `811DC85A515D5FB44B89F4FE6E4866A8422005EC63C47F1FDCAAD2DE92F101D0` |
| 3856055153 | `C8F11973EEA2130A063E96A5D3DE954304E37D29F6400D8F3C54C92C335C6831` | `31901C6C2872AAFF945D9AC18717A00247322BDE5BBEB92F5883B05D30CA9E61` |

**Enabled local host.** Both local mod copies matched the enabled
manifests. In `SpaceEngineers_20261214_101001954.log` the local host
registered both roles on tick 1 and applied the local acknowledgement
and first empty set on the same tick. The director placed Farm cluster
1 with seed 1107080205. Hendrik reported the display looked good.
On reload the host registered once again and applied one marker in
117 bytes on tick 1, before the next Farm appeared. The save comparison
at the time showed the same undiscovered cluster 1 centre. The retained
log shows the marker count only.

**Default-off dedicated server.** The server and client loaded both
test items. The initial hash checks were made during the run, but their
output was not archived. On the stock client, the first join and
reconnect in the same process each logged a registration request
on tick 1. The acknowledgements with `enabled=False`
arrived on tick 1 at 10:13:53.772 and 10:15:01.597, 72 ms and 45 ms
after the respective request logs. The server logged its first targeted
reply at 10:13:53.7148. The director placed a Works cluster and the
discovery scan ran. Neither side logged a first set. Hendrik confirmed
that neither join showed a marker.

**Enabled dedicated server.** The server and stock client both matched
all 165 enabled files. In `SpaceEngineers_20261214_101853562.log` the
client requested registration at 10:19:25.191 and applied the enabled
acknowledgement 78 ms later, both on tick 1. The server logged its
targeted reply at 10:19:25.1981, tick 4620, and a completed scan at
10:19:26.2024. The first 56-byte empty set went out at 10:19:34.2035
on server tick 5161. The client applied it at 10:19:34.221 on tick 511.
These are elapsed times between log entries on one loopback machine.
They include scheduling and game processing. The director placed Farm
cluster 1 at 10:19:40.3220.

The server logged character death at 10:20:06.2980. The client's
medical screen opened at 10:20:11.320 and closed at 10:20:30.386.
Hendrik stopped the director at 10:20:37.1038 and requested a second
Farm at 10:20:58.8987 with seed 1107080205 at
`51671.0078125 -30014.6640625 11487.83203125`. The point is about
3.8 km from EarthEasyStation. At 10:20:59.1987 the server reported
three containers filled for cluster 2.
Asked about the new marker, accented label above the dot near the
crosshair, compact distance and edge arrow when facing away, Hendrik
reported “All shows fine”. Both Farms had the same label and colour.
Asked separately, Hendrik confirmed seeing a second marker or the
one about 3.8 km away. The connection lasted until 10:21:40.2673
without a reconnect. The client stops retrying after acknowledgement,
so this observation supports continued delivery through this death
and medical-room respawn. The logs show the first request and first
set only. They do not record each roster sample.

**Coverage limits.** The client logged 3440 × 1440. A second viewport
was covered by projection tests only. Exact 3-second visible and
12-second hidden durations were tested with simulation ticks. Live
render cost and multi-user load were not measured. The terminal layer,
light and minimal HUD modes, changing distance while moving and a
visible clear were checked with the probe. Repeat these with the
integrated HUD in Task 7, along with the pause menu, camera changes
and discovery. A second player, a remote client on a player host
and live EOS remain unverified.

**Restoration.** Steam verified both test items as Unlisted. A fresh
server start downloaded both items and reached game ready at 10:22:20.
All 144 core files and 21 example files matched the default manifests.
The integrated core defaults to off and the example has its original
labels. The probe item was untouched. The player server was stopped
and its original configuration matched the backup byte for byte.
At 10:30 the stock client's Workshop cache still matched the enabled
manifests. See `Integrated-PostReview-Hashes.txt` in the Task 6 evidence
folder. Recheck both client downloads after joining in Task 7 before
counting a default-off result. The disposable local Earth save uses
separate local mods that retain the enabled variant for testing.

### Phase 10 task 7 — Solo acceptance

**Automation, 2026-12-14.** The build produced zero warnings and errors.
All 2913 unit tests passed. `RUN 2026-12-14T09:44:05.2695095Z` reports
38 Torch passes (33 + 5), with a server-only listener on tick 1 and
first completed scans at 10:41:28.9884 and 10:44:05.2675 local. The
output, report and Keen excerpts are in
`SY-Phase10-Work/Task7/Suite-20261214-104036`.

The two new `SignalDeliveryTests` cases supply two client positions
and a cluster with two counting grids. After one claim both clients
keep the marker. Claiming or removing the other grid ends the cluster
without discovery. Both clients lose the marker on the next sample
and keep the control marker through refresh and a fresh registration.
The tests use the real table, scan and protocol with an in-memory
transport. In Torch, `cluster-claimed` exercises grid ownership.
`table-saved` and `half-cluster-saved` check a discovered Farm and an
undiscovered partial cluster across the save and second start. These
are playerless checks.

**Player setup.** The disposable `SY7 Earth` copy started with no
Scrapyard table. The server config set `PauseGameWhenEmpty=false`.
The 01_211_019 server loaded the two default Workshop items, one-minute
autosaves and no trash removal. The original Earth and probe worlds
were left alone. All test times below are local.

**Signals off.** The player server and client matched all 144 core
and 21 example files in the default manifests. The first client request
at 11:00:55.659 received `enabled=False` at 11:00:55.736 on tick 1.
Hendrik stopped the director at 11:01:19.7736 and reported no markers.
Terrain prevented the first nearby Farm at `53365 -26725 12803` with
seed 1. The two distant Farms did spawn. The completed 11:02:27.5334 save
held both undiscovered. The station distances below use the station grid
origin. The inclusive discovery threshold uses the actual cluster radius
plus 2000 m and the character's position.

| Farm | Id | Seed | Distance from station | Discovery threshold | Grids |
| --- | --- | --- | --- | --- | --- |
| B, hangar | 1 | 1107080205 | 3818.7 m | 2071.0 m | 14 |
| C, water tower | 2 | 1563990494 | 3509.0 m | 2027.0 m | 5 |
| A, replacement water tower | 3 | 1563990494 | 599.3 m | 2027.0 m | 5 |

The replacement at `53263 -27242 11856` succeeded. The first snapshot
at 11:03:27.4043 caught it 60 updates after the anchor arrived, still
undiscovered. The connected save at 11:04:27.4351 recorded A discovered
and B and C undiscovered, with all three clusters still live. The
player stayed at the station with the director and signals both off.
The recorded flags come from the v2 table. No marker was needed to
record the visit.

**Enabled reload.** The player disconnected at 11:04:39.7504. The
stopped save and private snapshot matched the hashes taken during play.
Only the Unlisted test core (3856055120) was updated, using the Task 6
enabled core manifest. The example kept its original labels. The
server downloaded all 144 enabled core files and retained all 21 default
example files. It loaded the same world and completed its first scan at
11:05:10.4532. The next autosave finished at 11:06:00.0806 before the
player rejoined. Comparing the sorted cluster and grid rows in
`OffFinal` and `OnReload` gave 27 identical rows, including all three
discovery flags. This establishes persistence on the server.

**Enabled player.** The stock client matched the server's 144 enabled
core and 21 original example files. At 11:25:52.724 the client received
`enabled=True` on tick 1. The director placed Farm 4 before the
first live set. The server sent 185 bytes at 11:25:54.4016 and the
client applied three markers at 11:25:54.410 on tick 68. The save at
11:25:59.6088 held clusters 1, 2 and 4 undiscovered. Cluster 3 was
still live and discovered. The fourth centre was 8489.7 m from the
station, inside the 16 km delivery limit but outside the 8 km drawing
range. Hendrik saw two pulsing Salvage markers at the station. The
server received `/sy director off` at 11:26:51.5781.

**Range check.** Each sector snapshot below had one free character.
The distances are from its saved position to the saved cluster centres.
They differ slightly from the station grid measurements. At 11:28:59
the only cluster inside drawing range was the previously discovered
Farm 3. Neither distant test Farm had been discovered.

| Save time | Cluster 1 | Cluster 2 | Cluster 3 | Cluster 4 |
| --- | --- | --- | --- | --- |
| 11:26:59 | 3833.0 m | 3492.9 m | 613.5 m | 8478.6 m |
| 11:27:59 | 5562.9 m | 5184.4 m | 3763.3 m | 9403.4 m |
| 11:28:59 | 8651.4 m | 8285.0 m | 7442.7 m | 11490.9 m |
| 11:29:59 | 4477.6 m | 3868.4 m | 1941.0 m | 8632.3 m |

Hendrik observed changing distances in flight, both markers disappearing
at the top of the climb and both returning on descent. These snapshots
bracket the change. They do not measure the exact frame at 8000 m or
the pulse duration.

**Approach between pulses.** At 11:30:59.5878 the body was 2209.5 m
from the centre of Farm 1, outside its 2071 m discovery threshold.
At 11:31:59.6076 it was 1488.3 m away. The bit changed from 0 to 1.
All 14 grids were still tracked. Farm 2, then 5185.2 m away, remained
undiscovered with all five grids. Asked to cross immediately after a
pulse and watch the next one, Hendrik reported that 1 was gone and 2
still showed. The saves establish the state change, while the timing
relative to the pulse comes from the player test. The snapshots are
one minute apart.

**Reconnect without restart.** The server logged disconnection at
11:32:37.6257 and a connection at 11:32:41.2893. In the same game
process the client registered again, received the enabled reply on
tick 2 and applied two markers on tick 46. The 11:32:59.5704 save
retained the same cluster and grid rows. Farm 1 was now 2510.2 m away,
outside discovery reach. Only Farm 2 of the two undiscovered clusters
was inside drawing range (4210.9 m versus 9832.9 m for Farm 4).
Hendrik confirmed Farm 1 stayed gone and Farm 2 still showed across
the reconnect. The completed 11:35:59.6213 save had the same cluster
and grid rows. The player disconnected at 11:36:44.6925 and the
stopped world matched the private restart snapshot.

**Server restart.** The server loaded the same world at 11:37:09.1602.
The stock client registered again and received the enabled reply at
11:38:00.135 on tick 2. At 11:38:01.2053 the director completed a
new Works cluster, id 5, before the client applied three markers at
11:38:01.602 on tick 87. The 11:38:06.3527 save retained every cluster
and grid row from the restart snapshot and added only the Works row and
its 11 grids. Farms 1 and 3 were still discovered. Farm 2 (4211 m)
and Works 5 (3108.8 m) were eligible and within display range. Farm 4
was 9833 m away. The director was switched off at 11:38:13.8456.
Hendrik reported the expected signals and confirmed that Tab hid
them in the hidden HUD mode.

**A second type of signal.** At 11:40:05.7024 the player was 34.2 m
from Works 5, which was now discovered. Hendrik saw a beacon on the
site. The example's `Works` theme uses `Outpost`, the game's
`P24_Alien1` prefab. The installed prefab and the saved grid named
`Ancient Structure` both contained a monolith and a large beacon with
HUD text `Strange Signal` and an 8000 m broadcast radius. The beacon
was enabled in the save. It operates independently of Scrapyard's
`Salvage` marker. Discovery does not switch off a grid's beacon.

**Menus and timing.** Near the monolith, Farm 2 still had an eligible
marker about 5.7 km away. Hendrik confirmed that the pulses remained
behind the terminal and Esc menu and kept cycling on the dedicated
server. The timing looked consistent with 3 seconds on and 12 off.
This was a visual estimate. Single-player pause stops simulation time
and needs a separate observation.

**Safe zone.** The 11:44:05 and 11:45:05 saves showed one enabled
100 m axis-aligned box and the free character inside it. The first
site failed the terrain check. The second command placed Farm 6 at
11:44:50 with the director off. Hendrik confirmed spawning from inside
the zone. The next save showed character offsets from the box centre
of −20.2, −19.4 and 17.5 m, each inside the 50 m half extent. The
Farm was 811.5 m from the zone centre and had a 27 m radius, so the
whole site lay outside. At 790.7 m from the character it was recorded
as discovered. Farm 2 stayed undiscovered.

**Remote control.** The 11:53:05.7535 save put the unoccupied
`Drill Ship Atmosphere mk.1` grid origin 541.8 m from Farm 2. The
free character stayed 3561.6 m away, beyond the 2027 m threshold.
Farm 2 remained undiscovered. Hendrik confirmed that the marker kept
pulsing after flying the ship in remotely. The test established that
the ship alone did not discover the Farm. Hendrik noticed that the
display still showed the distance from his character while using the
ship's camera.

**Camera change requested during play.** `SignalView` now uses one
camera-to-centre distance for the visible range and the caption on a
dot or edge arrow. The server still selects markers within 16 km of
the character and checks discovery from that character. Switching
cameras requires no new message. A live body is still required. In
the retained test save, Farm 2 was 3561.6 m from the body and 541.8 m
from the drill ship grid origin. Farm 4 was 8512.8 m and 7576.2 m away
respectively. The saved grid origin approximates the camera position.

**Camera build.** Four view tests failed against the old calculation,
including the range boundary, camera switch and cached caption. After
the change, a separate delivery test moves the camera over an unchanged
set while keeping the character stationary. The new view can reveal
a delivered marker but cannot fetch another one or discover a cluster.
The clean build passed 2915 unit tests and 38 Torch cases (33 + 5),
`RUN 2026-12-14T11:00:51.4707843Z`. The two first scans completed at
11:58:09.7136 and 12:00:51.4672. See `Task7/Suite-20261214-115711`.
The corrected core manifests for test item 3856055120 are under
`Task7/Camera-01`. Only `SignalView.cs` changed compared with each
Task 6 variant. The variants still differ only in `SignalSettings.cs`.

| Core variant | Manifest SHA-256 |
| --- | --- |
| Default | `7B6F1C461599883A16C3EA003EC6FC88603368007080B930FCA22296F487DABE` |
| Enabled | `D0AFCD338994153E1D7E7425686E762F99F0C42CA24951BD1DCFEDADE3672416` |

**Camera build on the player server.** Another autosave completed
after disconnection. Its cluster and grid rows matched those verified
during play. The stopped files and private backup matched, and the
first save after reloading the corrected build held the same rows.
The Workshop client and server both matched the 144 corrected enabled
files and the 21 original example files. The client received the
enabled reply at 12:03:41.251, tick 1, and applied three markers at
12:03:42.826, tick 77. The director placed Works 7 at 12:03:41.9778.
The 12:04:12 save put it 2998.8 m from the player, with Farms 2 and
4 at 3556.4 m and 8503.8 m respectively. All three were undiscovered.
Hendrik confirmed that switching to the bow camera changed Farm 2's
caption from about 3.6 km to about 540 m and revealed Farm 4 at about
7.6 km. On return to the character, Farm 4 disappeared again. At
12:05:12 the recorded ship distances were 540.4 m and 7576.1 m and
the body distances were 3558.9 m and 8505.9 m. Both Farms stayed
undiscovered. The screen observations and saved geometry agree.

**Partial removal at a distance.** The new Works 7 provided an
undiscovered test site. Its centre was about 3 km from the player,
beyond the 2112.7 m discovery threshold. The saved grid ids and
positions identified the admin list entries. The game groups connected
grids for removal (`MyEntityList.ProceedEntityAction`). Removing
`Engine - Diesel class 08` took seven tracked grids out of the cluster,
one ownable. That is the grid name in the admin list. The table
comparison lists those grids under their prefab, `(NPC-SY) Rail Bridge 1A`.
Hendrik saw the count change from 22/5 to 15/4 and the
marker continue pulsing. The 12:08:12 save matched those counts and
showed no changes in any other cluster.

The 12:14:12 save showed 5 grids and 2 ownable grids remaining in
Works 7, with discovery still false. The 12:15:12 table had no live
row for id 7 and one new `ended` entry at tick 292990 with the exact
centre and radius of Works 7. Every removed grid row belonged to
that cluster. No other cluster changed. Hendrik confirmed that its
pulse vanished while Farm 2 still showed. The intermediate counts
between saves were not independently recorded.

**Seated discovery.** At 12:16:12.7626 the Constructor mk.1 had an
occupied cockpit. Its grid origin was 3470.5 m from Farm 2, which was
still undiscovered. At 12:17:12.7404 the cockpit was occupied 1509.4 m
from the centre, well inside the 2027 m threshold. The discovery bit
was now set and all five Farm grids remained. Hendrik confirmed the
marker disappeared while flying the Constructor. These distances use
the ship's grid origin as an approximation for the seated character.

**Local pause and second viewport.** In the separate offline copy
`SY7 Pause`, `SY7CameraCore` matched all 144 enabled camera files and
`SYSignalsExampleTest` matched the 21 Task 6 glyph example files.
The host applied two markers on tick 1. The game log shows the Esc
menu open from 12:18:01.650 to 12:18:31.100. Hendrik confirmed that
the pulse froze, resumed and finished. The client started at
3440 × 1440. Hendrik also tried 1920 × 1080 and reported the marker
stayed in place. The second viewport and the visible behaviour come
from his observations.

**HUD coverage.** Hendrik confirmed that Tab hid the markers in minimal
HUD. There was no separate Task 7 report for light HUD, first versus
third person, name placement near the crosshair or transitions through
the screen edges. The earlier [probe checks](#phase-10-task-6--player-setup-and-hud-checks)
covered light HUD. The [Task 6 player report](#phase-10-task-6--integrated-signals)
covered the centred name and edge arrow. The Task 7 drone check
covered the remote camera.

**Restoration and limits.** After disconnect the stopped world
matched the connected save and the private copy. The publisher verified
the corrected default-off core on Unlisted item 3856055120. A fresh
`SY7 Restore` server reached game ready at 12:18:09.1785. All 144 core
and 21 example files on the server matched the original example and
corrected default core. The client Workshop cache still had the enabled
camera build at 12:18:10. Check its next download. Both servers were
stopped and the original player config matched its backup. The example
and probe Workshop items were unchanged during Task 7.

Hendrik chose solo testing. Live shared discovery with two people on a
dedicated server and a remote join alongside a player host remain open.
No live EOS session, multi-user load test or frame-level rendering
measurement was made. The early player checks through the first remote
flight used the Task 6 enabled core. The camera comparison, cluster end,
seated approach and single-player pause used the corrected core.

### Phase 10 review

The independent Task 7 and whole-phase reviews on 2026-12-14 found no
blocking defects. The phase reviewer also built a scratch copy and ran
all 2915 unit tests. Both reviewers checked the retained Torch evidence.

- A successful roster sample that omits an already listed player drops
  the registration. The client stops retrying after acknowledgement,
  so it can retain stale markers until reconnect if the player is still
  connected. The reviewer reproduced this with a supplied roster. The
  stock medical-room respawn continued to receive updates. Check for
  omissions and a fresh marker after respawn in the two-player runs.
- The HUD chooses units before rounding. A distance just below 1 km,
  such as 999.99 m, can display as `1000 m`. At 1 km it shows `1 km`.
  This follows the agreed threshold and remains a cosmetic edge case.
- An admin spectator camera with a live character uses the same range
  and distance rules as the drone. This follows from the camera code
  and was not checked separately in play. See [HUD coverage](#phase-10-task-7--solo-acceptance)
  for the other observations and gaps.

## Game setup

- Turn off vanilla trash removal in worlds that use the engine. It can delete the NPC-owned grids
  the engine spawns.
  - What it removes, by the settings' defaults (`TrashFlags` 7706, `BlockCountThreshold` 20,
    `PlayerDistanceThreshold` 500; a flag that is set allows removal): not static grids,
    not powered ones, not grids of 20 blocks or more, not grids within 500 m of a player.
    So with the defaults it is the small loose pieces far from players: wheelbarrows,
    barrels. The rest of the trash logic was not read.
  - It skips a grid with `IsNpcSpawnedGrid` whose claim timer is not running. The engine
    sets that flag false (with it the game removes the NPC's blocks after
    `NPCGridClaimTimeLimit`, 120 minutes by default), so its grids are not skipped.
  - The test world has trash removal on (`tests\worlds\SYTest\Sandbox_config.sbc`): every
    run logs the engine's warning, and the cases pass with it.
- Keep "Unsupported stations" off (`MyObjectBuilder_SessionSettings.StationVoxelSupport`,
  default false). When blocks are destroyed, the disconnect path asks `ShouldBeStatic` only
  when it is false; with it on, cut-off pieces of a static grid stay static. A split asked
  for by code (`CreateSplit`) asks it either way (*Creating grids*).
- Log a warning at load for either setting (`MyAPIGateway.Session.SessionSettings`). Built
  in phase 6 with two more, `ResetOwnership` and `EnableSelectivePhysicsUpdates` (*Admin
  commands*, under "World settings").
- `EnableSelectivePhysicsUpdates` (default false): by the code a dedicated server then
  skips, in each physics step, every physics cluster that has no character in it and no
  entity replicated to a client (`MyWorldObserver.IsClusterActive`). Grids there stand
  still until a client comes into range. Read, not tried.
- Reference: `ViewDistance` defaults to 15000; `SyncDistance` to 3000.

## Admin commands (design §9)

### Phase 11 Task 6 diagnostics and logging

The [Task 6 plan](plans/2026-12-15-phase-11-task-6-diagnostics-and-logging.md)
was committed as `98b9135`. See [the command reference](Scrapyard-Reimplementation-Design.md#9-configuration-and-admin)
and [editor guide](Content-XML.md#inspect-a-loaded-world). Task 6 replaces
the Task 4 list pages and the long director chat display.

**Chat and reports.** The matched command form determines the destination.
Single-key reads, edits and resets stay in private chat. A numeric value
following a key still edits that key. The server rechecks group names,
IDs and indices. The report channel has no write operation.

- `/sy director` shares its progress calculation with `/sy diagnostics`.
  Progress rounds down below the configured trigger. A fractional
  trigger remains visible. Reads skip closing planets without removing
  them. The diagnostics count includes a successfully placed anchor
  even during the tick before the director records it.
- `/sy content` uses the registry after faction checks. `/sy errors`
  includes field inputs where retained and separates startup issues
  from runtime warnings. Exception details stay on the server.
  `/sy show` uses resolved objects, selected profiles and typed origin
  metadata. Presence flags distinguish explicit defaults from omitted
  attributes. See the [Station snapshot](../projects/ScrapyardUnitTests/Reports/Expected/Station.txt)
  and its [five companion reports](../projects/ScrapyardUnitTests/Reports/Expected).
- The report protocol uses secure channel 21341. The first signal
  confirmation establishes the report peer even with markers off.
  A matching early readiness message can wait on a candidate. The
  admin notice decision is cached independently of signal revisions.
  A reconnect starts a new exchange. The server shares the once-per-sender
  refusal with chat and checks access again before rendering and sending.
- Each copy has a connection key, fresh request ID, increasing number
  and operation. An incoming transfer must match the pending request.
  The server queues up to eight, renders one per update and sends up
  to eight parts per update. The client joins at most 64 parts of
  3,840 bytes before strict UTF-8 decoding. Pending state expires after
  600 simulation ticks. The local clipboard call returns no confirmation
  of the OS contents. A HUD notification asks the admin to paste to verify.

**Storage.** The two 4 MiB logs rotate on load using bounded generation
headers in binary world storage. Normal entries leave 512 KiB for
errors. Lines are limited to 8 KiB. Header and error writes flush at
once, other dirty writes within 300 updates. Graceful shutdown closes
the writer. Worker build failures reach the logger on the game thread.
`Logging.Debug` applies only after a verified save. A failed sink leaves
the preference intact. A scatter maximum above 10,000 m warns once per
declaration. Both generated schemas describe the warning.

**Automated evidence.** The evidence root is `..\SY-Phase11-Work\Task6`.
The development server used the disposable `SYTest` world.

- `Suite-20261215-113645` built without warnings or errors. All
  **3,473 unit tests and 42 Torch cases** passed. First run
  `2026-12-15T10:37:17.2623633Z` ended with `NEXT passed=36 failed=0`.
  Final run `2026-12-15T10:40:18.1120784Z` ended with
  `DONE passed=42 failed=0` and `RESULT: passed`. Both starts logged
  one director start and zero actual session jobs. The test world
  warned about trash removal on each start. The first run also logged
  the two expected abandoned placeholder spawns. No Scrapyard errors
  were logged. All 175 core file hashes held across both starts.
- The second start wrote generation 2 to B. Generation 1 in A still
  contained the debug toggle and reset. The main and backup settings
  hashes survived the restart. The dedicated report case exercised
  sender zero refusal and real session data with a private test sink.
  The synthetic maximum of 240 KiB took 4.91 ms to build and deliver
  in eight updates executed consecutively in a single test call. This
  includes the test loop and local reassembly and excludes networking
  and the system clipboard.
- Compared the Task 5b loader at `3eb34c5` with this build under `de-DE`.
  The three input sets contained 3,843, 191 and 2,283 cases, including
  invalid inputs. The first set was byte-identical. Four and six cases
  respectively gained the intended scatter warning and summary count.
  All other output, including message order, matched. See `Comparison`
  and `compare-verification.txt`. The XSD check passed for both copies.
- `Regression-113743` contains four separate scratch changes. Removing
  Station's height override failed four tests. Allowing a visitor past
  the first admin check and raising the limit to 65 parts each failed
  the targeted protocol test. Weakening the runner to accept a nonzero
  job count failed [the runner checks](../tools/Test-RunChecks.ps1).
  The intact checker accepted a clean pair and rejected twelve bad pairs.

**Independent review.** Astra checked the earlier `Suite-20261215-110511`
build. The revised build separates exception details from spawn replies,
aborts oversized matching transfers, normalizes validated file paths
and covers hidden separators. It records blocked settings recovery at
startup, distinguishes skipped extensions from accepted empty ones,
shows inherited signal fallbacks and preserves tiny probabilities.
The same synthetic handoff previously took 36.46 ms. A single pass
over the report text replaces repeated regular expression matching.

A fresh recheck found a path in manual spawn lookup errors and
additional invisible separators. The next changes share lookup
redaction, normalize relative paths and retain Unicode folder names.
They affect only `ContentLookup.cs` and `ReportText.cs` in the core.

**Offline player checks.** Hendrik loaded `SY11 Reports Local` with the
`Reports-02` core and the 21-file example. The client logged 14 structures,
five pools, two themes and no issues at 11:19:36. He confirmed the Farm
paste, then its third slot, Director settings and the complete list.
The game log records `/sy director` at 11:21:03. The world log retained
the command after exit. No clipboard payload appears in either log.

`SY11 Reports Warnings` and `SY11 Reports Errors` used the separate
`Reports-03` core during the initial player checks. Each world
adds a disposable fixture alongside the same example. The first
warning fixture lacked a `Data` directory. Keen's definition manager
reported six critical errors while the Scrapyard loader still read
the XML. Both fixtures now include a minimal definitions file.
The 11:23:54 reload had no engine load errors and one Scrapyard
warning about an empty extension. After another reload, both generation
2 and 3 logs remained. The error world loaded at 11:25:54. Scrapyard
logged one error, one warning and one disabled structure. Hendrik
confirmed the join notice and retrieval of the error.

**Readability follow-up.** The empty pool warning did not explain
which mod was trying to change what. `Reports-04` gives errors and
warnings the same numbered layout. An empty extension now identifies
the target, explains why it has no effect and suggests a fix. For the
rejected `Café` structure the report shows `MaxSlope = "fünf"` once
and gives the valid range in degrees. The original loader log remains
unchanged. See `Errors-report.txt` and `Warnings-report.txt` under the
evidence root for output from the formatter with test fixtures.
The next review verified the formatting and runner changes. It found
that some invisible Unicode characters could disguise a rooted path
and that scanning a complete row again could hide legitimate filenames.
`Reports-05` handles validated file fields separately from free text.
Tests cover punctuation, combining characters, emoji and invisible
separators. The sample report stayed byte-identical across this change.
Both local core copies use all 175 files from the latest suite. The
earlier player confirmations predate the wording changes.

Astra passed the final scoped recheck using the built assemblies.
It verified the hidden-separator cases and the valid XML paths, the
three changed core files, both manifests and the suite evidence.
An authored relative folder name can still contain a blank-looking
character such as U+2800. It is a legal mod-relative path. In free
text the same character before a rooted path triggers redaction.

An intermediate run (`Suite-20261215-112626`) failed. The new warning
fixture also triggered an unused pool warning. A theme now uses that
pool. The first server had written its result before Torch flushed its
job count. The runner now waits up to five seconds for each final log
summary within the existing timeout. The checker still requires one
zero job count per session.

The Torch suite uses a presentation sink. Its forced stops exercise
log retention. Unit tests cover disposal and storage failures.

**Dedicated player check.** Hendrik approved the exact `Reports-05`
package. On 2026-12-15 at 11:44 local time the publisher updated only
the existing Unlisted [core test item](https://steamcommunity.com/sharedfiles/filedetails/?id=3856055120).
It verified the owner, app, ID, visibility and mod tag before and
after submission. The example and probe were unchanged. The SHA-256
of the 175-file core manifest is
`874DB9DC4734CAEEDB0F92BFDF7EFF68AA5556AEEBA3CD14F8F74141D14AD6FA`.
The disposable `SY11 Reports` world used the player server on
`127.0.0.1:27017`. Its download finished at 11:44:40 and matched
175/175 core and 21/21 example files. The server reported no content
errors or warnings at 11:44:48. See `update-Reports-114413.txt`,
`verify-Reports-114414.txt` and `Reports-05-01-Server-hashes.txt`.

The first connection stopped at a password prompt. The temporary
server configuration now uses no password on loopback. After restart,
the active UDP endpoint was `127.0.0.1:27017`. The server recorded the
connection at 11:51:24. Steam completed the client download at 11:51:30.
The client loaded `3856055120.sbm_Scrapyard` at 11:51:34. Both sides
matched all 175 core and 21 example files. See the `Reports-05-02`
hashes and client events under the evidence root.

Hendrik received the visitor refusal at 11:51:57. The autosaved
test world no longer contained the template's promotion after the
password restart. The temporary server configuration had an empty
admin list. After disconnect, the connecting Steam ID was matched
to the template's sole admin and added to that temporary list.
The original configuration stayed backed up outside the repository.
The installed `MyConfigDedicatedData` serializes each administrator as
`unsignedLong`. After restart the stock client connected at 11:53:56
and the server accepted `/sy director` at 11:54:20. This checks a
visitor refusal and admin access after restart. Promotion within
the same running session was not observed here. It [passed](#phase-11-closing)
in Task 16.

Hendrik confirmed successful stock-client pastes of all 32 settings,
the diagnostics and the complete Farm theme on the dedicated server.
The server accepted `/sy debug on` at 11:55:30 and
`/sy settings reset Logging.Debug` at 11:55:37. The backup retained
`true`. The active file had no debug or signal override and no pending
file remained. See `Reports-05-03-events.txt` and
`Reports-05-03-settings.txt`. After the disconnect at 11:56:48 the
player server was stopped. Both Torch servers were down and the
original dedicated configuration matched the backup byte for byte.
The retained world logs were generations 2 and 3. Generation 3
contained both debug commands. The Unlisted core retains the tested
build. Neither the example nor the probe was uploaded.

Astra checked the player evidence against the recorded runs,
package hashes, server events and Hendrik's paste confirmations.

**Remaining observations.** The updated issue wording was checked
with the formatter and fixtures. The following stock-client cases
remain unconfirmed in the [player checklist](plans/2026-12-15-phase-11-task-6-diagnostics-and-logging.md#6-verification-and-delivery).

- Paste the revised issue text, `/sy content`, a structure and a pool.
  Verify known clipboard contents after joining, invalid pages, lookup
  failures, key operations and status checks. Exercise clipboard
  failure and explicit retry, plus normal and minimal HUD.
- Check notice behaviour with signals on and off, through renewals and
  switches and on a fresh connection. Compare a live placement to its trace.
- Check simultaneous admins. Repeat refusal across reconnect and
  promotion during play [passed](#phase-11-closing) in Task 16.

Task 16 also covered the pastes of the issue text, `/sy content`, a
structure and a pool, and the notice on fresh connections with signals on
and off. Clipboard failure and the comparison of a placement with its
trace are still open.

### Phase 11 Task 5b valid content

The [Task 5b plan](plans/2026-12-15-phase-11-task-5b-valid-content.md)
is in `db8fd09`. [CompleteContentTests](../projects/ScrapyardUnitTests/Content/CompleteContentTests.cs)
loads each fixture set through the real loader with fake game data.
The [schema example snapshot](../projects/ScrapyardUnitTests/Content/SchemaExamples/Expected.txt)
covers the manifest and its included file together. `Restricted.xml`
stays outside that load. The original Complete snapshot, XML inputs,
name coverage and field coverage remain unchanged.

The public field dump skips `Origins` properties. Separate comparisons
cover declarations and resolved fields for every structure, theme,
anchor and slot, including extensions. Each record identifies the
object, field, source kind and nullable location. The
[Complete set](../projects/ScrapyardUnitTests/Content/Complete/Origins.txt)
has 143 rows and the [schema examples](../projects/ScrapyardUnitTests/Content/SchemaExamples/Origins.txt)
have 85. When adding an inherited field, update the keys in `OriginsOf`
alongside `ValueResolver`. Review the affected rows against the XML.
These fixtures cannot detect a change that leaves both the dumped
fields and recorded sources unchanged.

**Deliberate regressions.** Under `..\SY-Phase11-Work\Task5b`,
`Check.py` checked all 228 rows against independently transcribed
sources and recalculated the five schema example boxes. `Mutate.py`
rebuilt two scratch copies. Each dropped one parsed height override
in `DefinitionBuilder.AddStructure`. Both loads remained clean.

| Scratch change | Observed result among nine focused tests |
| --- | --- |
| Drop Station's `MaxHeightVariation` | Three failures. The registry and focused assertion saw 2 instead of 3. The source changed from Station to profile Low. |
| Drop Hut's `MaxHeightVariation` | One failure. Only the Hut origin row changed to profile Low. Both registry snapshots still matched, including Hut's 2. |

**Clean run.** All nine focused tests passed on the intended sources.
The build had zero warnings and errors. All 3,350 unit tests and
41 Torch cases passed on game 01_211_019. Both starts loaded `SYTest`.
The Keen log recorded 35 passes at 10:17:53 and six at 10:18:19 local,
with no Scrapyard errors. The final report has run ID
`2026-12-15T09:18:11.8119194Z`. See `Suite-20261215-101409` in the
Task 5b evidence folder for output, report, excerpts and hashes.
All 167 core hashes matched Task 5a before and after the run. The
content tests and their inputs stayed unchanged throughout. Astra
approved the results after independently reconstructing all 228 rows
from the XML and reviewing the snapshots, scratch changes and suite
evidence. No player test or Workshop update.

### Phase 11 Task 5a content schema

The [Task 5a plan](plans/2026-12-15-phase-11-task-5a-content-schema.md)
is in `e06957e`. Amendments `1d205d9` and `f91d93c` share validation
and field diagnostics with the live mod. See [Editing Scrapyard content XML](Content-XML.md)
for the generated files, editor hints, scope and commands.

**Runtime and reference data.** The first name scan builds the
`KnownNames` index from `ContentSchema`. It includes restricted
placements so existing semantic diagnostics still run. The catalogue
owns the parent links, fields, text and repetition. It never consults
the index during construction. The XML classes remain the serializer
bindings. Readers use typed `Fields` directly without searching the
catalogue on each value. A scalar's `Binding` points back to its
reader where one exists. Selectors, vectors and cleaned body text
still need their surrounding context.
Use `Find(null, root)` or `Find(parent, name)` with exact XML case.
Follow `Children` as links and check `ChildUse` for context-sensitive
restrictions such as an offset under an anchor line. Traversals need
a visited set because an inline entry can hold another slot.
Use `Attribute(name)` or `Text` for scalar facts. `Omission` describes
the fallback. Task 2 origins identify the source actually selected.

The input rule supplies raw bounds, choices and presence. A field
can have stricter effective limits. Anchor Count and Chance still
accept zero at parse time. Their effective minima are one and
`SlotRules` checks them after profile resolution. Vector components
are converted before the overflow check. Ordinary scalar bounds
are checked on the double before conversion. Shared defaults feed
the definitions, fallback values and descriptions. Bindings report routine failures.
Builders decide which entries, slots, sets or mods can still be used.

The reflection walk starts at both root declarations. It checks 35
names, 63 parent-child pairs (28 repeatable), 115 attributes counted
by owning element, and text on File, Atmosphere and Datapad. The
catalogue represents 65 contexts and 225 attribute uses across them,
including restricted forms. `ExampleKey` links to the offline
`SchemaExamples` index. Clean examples come from the complete fixtures
and their companions. The restricted examples keep the anchor's
ineffective Required and invalid placements out of the clean set.

**Verification.** The original complete registry snapshot is unchanged.
The companion documents carry relative schema hints on both roots.
They exercise a nonbreaking space after atmosphere text, an explicit
false FaceParent on an anchor line and a nested slot. The loader
distinguishes direct and inherited Processing with the same value.
The restricted manifest produced one warning and five errors. Only
the theme with the ineffective Required survived.

The offline tool compiled the XSD before writing. In a separate
temporary directory, check mode returned 1 for missing and stale
output without repairing either and 0 after regeneration. Both
checked-in copies match the generated bytes in en-US and de-DE.
The .NET validator and Java 21's Xerces accepted all 11 positive
documents including the example and add-on. The two guide snippets
also passed Xerces and loaded together with a supplied prefab in
the unit harness. No editor UI or Workshop packaging was tested.

**Review.** Astra checked the original suite and requested more
precise guidance on failed slot profiles, required local and foreign
extension slots, static targets reached through pools, malformed
versus unresolved pool profiles and the shared structure and pool
namespace. The updated catalogue spells out these consequences.
A regression test checks the relevant editor text. Two loader cases
distinguish pool survival for a malformed and a missing profile.
Long root examples show the opening tag. All 116 element declarations
and 218 attribute declarations in the XSD now include examples.
These totals reflect reused child types and the exclusion of forbidden
placements and fields from completion.
A fresh Astra review approved those corrections on the earlier
reference-only build. Its 3296 unit tests and 41 game cases passed
in `Suite-20261215-011315` before the validation amendment.

**Loader comparison.** `SY-Phase11-Work\Task5a\Validation` holds
the input corpus, harness and the Before, After and Final results. The
same harness ran in separate processes with the two sets of net48
assemblies. It hashed the complete fixture's registry dump on every
input, including the summary, ordered diagnostics and surviving
definitions with their resolved public fields. The original complete
fixture also matched its unchanged snapshot. The comparison covers
603 clean loads, 41 with warnings alone and 1185 with errors.
A separate comparison found identical sets of attributes, children,
repeatable children and text flags for all 35 recognized names.
All 1829 results matched, including missing and mistyped names,
empty overrides, invalid modes, duplicate signals, profiles,
extensions and vector versus scalar overflow. Dedicated tests check
the origins, which are properties outside the field dump.

**Amendment review.** Astra approved the shared loader and the evidence
in `Suite-20261215-015313`. The remaining suggestion was to mention the
warning for an ordinary slot with zero Chance or a Count whose maximum
is zero. Added this to the catalogue and tested the generated help.
Compared with the reviewed XSD, only ten documentation entries changed.
All schema rules and all 1829 loader results remained identical.

**Held two-start result before the second amendment.** `SY-Phase11-Work\Task5a\Suite-20261215-015909`
holds the build and unit output, report, Keen excerpts, settings,
hashes and the CLI and Java checks. Game 01_211_019. Build clean,
3306 unit tests and 41 Torch cases (35 + 6) passed. Run
`2026-12-15T01:03:00.7720459Z` matches the second start. First scans
were at 02:00:06 and 02:03:00 local. All 165 core files matched their
pre-run hashes. Torch stopped. Each XSD is 192341 bytes with SHA-256
`2222C1ADB1C721A045A084EFA4FDED57E07517714B12F6F6E679ED2EFEEBD04A`.

The game case `example-content-loads` looked up the signal label limit
and the forbidden anchor placement before checking both the fresh
and session registries. No game code invokes the XSD renderer.
No stock client, player server or Workshop upload was needed.

**Second amendment.** Hendrik asked which repeated checks had actually
gone. The [field amendment](plans/2026-12-15-phase-11-task-5a-content-schema.md#5-second-amendment--field-definitions-drive-routine-reads-and-diagnostics)
in `f91d93c` compares the held result above with the revised loader.
For example, the builder now passes the raw Chance to a typed binding.
`SlotChance` leaves a missing candidate unset for profile resolution.
The datapad drop uses `Chance` directly and gets one on omission. They
share the same probability parser and expectation. Invalid ForceStatic
and Enabled share a Boolean grammar. The former reports an error, the
latter warns and leaves only that signal field unset.

The following counts include every C# file under `Engine/Content`,
including new files. Each pair is physical lines and direct calls
to `Error` or `Warning`. Tests, generated XML and the offline tool are
outside these totals. Counts describe the source, not messages per load.

| Reader | Held | Revised | What moved into the binding | What stays with the reader |
| --- | ---: | ---: | --- | --- |
| DefinitionBuilder | 576 / 16 | 550 / 13 | Prefab presence, ID and reference syntax, Mode, pool Profile remedy, ForceStatic, Yaw and weights | Prefab as ID, typo suppression and advice on qualified IDs, duplicate definitions, extension ownership, inline structures, Profile sentinel, geometry conflicts and Ref versus Prefab |
| Profiles | 151 / 1 | 90 / 0 | Removed the separate Number, Stated and Owner paths. Fields read surface and slot candidates, empty loot and every Processing token in order | Placement dispatch, defaults failure and registration of usable profiles |
| Slots | 350 / 11 | 287 / 9 | Profile and Ref syntax, required Distance, nullable heading, OnGround, Direction, Gap and theme values | Raw Required and profile uncertainty, mutually exclusive placements, early return on bad OnGround, extension restrictions and missing anchors |
| Sets | 349 / 18 | 299 / 12 | Atmosphere trims for comparison and quotes the original. Container, Block Type, Count, Fraction, From, Chance, Title and Weight share presence, conversion and reporting | Absent Atmosphere, planet overlap, selector combinations, rule versus drop loss, title then body checks, combined limits, a shared surrogate check and rejection of incomplete processing sets |
| Signals | 60 / 3 | 38 / 0 | Three independent warning and inheritance paths now use the same formatter and typed reads | Unreadable or duplicate element guard and the label check shared with signal packets |
| ContentFileReader | 221 / 13 | 213 / 10 | Manifest Id, SchemaVersion and trimmed File text | The scanner reports typos first. Paths, file access, identity, duplicates and XML failures keep their own diagnostics |
| ValueParser | 255 / 6 | 180 / 5 | Removed the logging wrappers and Fail. Pure converters return values and specific range failures | Number syntax shared with vector components, whole-vector diagnostics, paired axes, lengths and right angles |
| Schema | 691 / 0 | 994 / 2 | Includes both new files. Field handles omission, conversion, missing, quoted and text messages. Fields declares each policy and derives expectations from the grammar | Context descriptions and effective limits still depend on the enclosing element |

The five builders fell from 1486 lines and 49 calls to 1264 and 34.
They and the other two readers shed 305 lines. The shared schema code
grew by 303, including 120 in `Field.cs` and 135 in `Fields.cs`.
Moving the shared terrain defaults also removed three lines from
ValueResolver. The whole tree went from 7518 lines and 127 calls to 7513 and 110.
Against the original pre-Task 5a loader (6861 lines), the new authoring
catalogue and validation work together add 652 lines. Nothing filters
the log. Repeated bad tokens still have separate messages. Graph checks,
prefab measurements, cross-field conditions, resolved slot restrictions
and downstream gameplay diagnostics still need the assembled content.

**Field checks.** Under `SY-Phase11-Work\Task5a\Fields`, `Held.sha256`
covers the 108 saved sources, tests, renderer and generated files.
`Audit.py` and `Inventory.py` produced the Held, Bindings and FieldResult counts
and source inventories. The latter are search results for manual
inspection. The table above includes the later review fixes. See
`Review-check.txt`, `counts.txt` and `inventory.txt` in the final suite
for its per-file counts, checked DLLs and remaining guards.

The 1829 original cases in `Validation` match both the reference-only
and held builds. The extra 454 cases in `Fields\Extra` match the held
build (11 clean, 112 warning-only, 331 with errors). These exercise
non-ASCII signal labels, conflicting settings, profiles, bad counts,
missing and blank Atmosphere, multi-error datapads and repeated invalid
Processing tokens. Both comparisons use `Bindings` for the reviewed
binaries and `FieldResult` for the first round of editor corrections.
The scanner still agrees on all 35 names. Thirteen new unit
cases cover independent changes to the rules, fallback, severity and
choice order, explicit overrides and exact messages. The complete
registry snapshot and the separate source assertions still pass.

**Pinned rotation check.** The original slot reader and regression
test in `72a2d95` already rejected Yaw on a plain pin. Commit
`a2f9037` added the shorthand to structures and inline prefabs.
Six additional comparisons in `Fields\PinnedYaw` gave identical
results before shared validation and after the field refactor. With
OnGround omitted or false, a pinned Yaw of 90 gives the same error.
A ground pin keeps Yaw 90. A plain pin accepts explicit axes.
A structure and an inline prefab both convert Yaw 90 to Up (0, 1, 0)
and Forward (1, 0, 0). These are loader checks with supplied prefabs.

**Field review.** Astra approved the field refactor and checked the
evidence in `Suite-20261215-023831`. Corrected both editor findings.
The reference syntax on Processing now explicitly applies to each
item. Boolean defaults use lowercase XML spellings. Tests pin both
corrections. Compared with the reviewed XSD, exactly 15 annotation
lines changed. The field readers and XML validation rules stayed the same.

**Field-driven result.** `SY-Phase11-Work\Task5a\Suite-20261215-024504`
holds the build, report, Keen excerpts, comparisons and schema checks.
Game 01_211_019. Clean build, 3319 unit tests and 41 Torch cases
(35 + 6) passed. Run `2026-12-15T01:48:45.0106945Z` matches the second start.
First scans were at 02:46:02 and 02:48:44 local. All 167 core files
matched their pre-run hashes and Torch stopped. Both XSDs are 196387
bytes, SHA-256
`D4236FE89BEA9A9527DFA158A8DD961424CDD06C782D2F0819A04491D8D6C2DB`.
Compared with the held build, only documentation changed in the XSD,
across 175 entries. Check mode
again rejected missing and stale files without writing. Java 21
accepted all 11 example documents and both guide snippets. The guide
pair also loaded together without errors or warnings.

**Full review and corrections.** Astra and Fable independently rebuilt
`f91d93c` and found no regression. Their deliberate changes exposed
six gaps in the permanent tests. The new tests exercise ground pin
Yaw and line Direction at both limits and outside them, including
the effect on an optional slot and a required slot. They also check
missing Pivot height, an empty versus whitespace-only container name,
manifest IDs containing dots, and missing Datapads.From. A scratch
copy reproduced all six failures with the new tests, independent
of the generated file comparison.

The editor checks now remove every required attribute from a valid
example, inspect occurrence limits and enumerations, and exercise
192 combinations of legal spellings. Direct anchor lines allow only
false for FaceParent. A slot profile allows at most one placement.
Text rules that reject empty input supply a minimum length. Empty
Loot and Processing still clear inheritance. The Atmosphere pattern
uses a character reference for U+0085. The guide covers schema hints,
comments in scalar text and the limitations of xsi:nil.

Entry fields now describe when they require Prefab. The catalogue
explains NothingWeight on ordinary and line anchors, unknown block
warnings, unavailable container types and the ForceStatic base-grid
requirements. The live loader uses a single vector reader, asks the
optional structure ID binding about omission and shares terrain
defaults with the editor. The existing diagnosis order for datapad
text limits remains intact.

**Final verification after both reviews.**
`SY-Phase11-Work\Task5a\Suite-20261215-032945` holds the clean build,
3347 unit passes and 41 Torch passes (35 + 6) on game 01_211_019.
Run `2026-12-15T02:33:24.1941669Z` matched the second start. First scans were
at 03:30:37 and 03:33:24 local. All 167 core hashes matched after both
starts. Torch stopped. Both generated files are 203260 bytes, SHA-256
`32517C987E677F840038E0DF3A30C4D31ACD1BD459AE29CE694EE2C69246110A`.
The CLI checks and Java 21 validation of the 11 positive documents
and two guide snippets passed again.

The final assemblies matched the pre-migration registry and diagnostic
results in both independent comparisons. Astra's 2283 cases include
private fields, origins, dictionary order and exact floating-point
bits. Fable's 3843 cases ran under de-DE. These sets can overlap.
Both .NET and Java 21 accepted all 232 clean cases in the separate
4034-input schema comparison. The scanner still agrees on all 35 names.
See `Comparisons`, `Independent-comparisons.txt`, `Java-corpus.txt` and
`Shape-check.txt`. Astra approved the combined fixes after reviewing
the tested files, the suite results and the six separate mutation runs.
These runs use supplied game data. No stock client, editor UI or
Workshop package was tested. [Task 5b](#phase-11-task-5b-valid-content)
added registry and source expectations for the additional valid fixture set.

### Phase 11 Task 5 live signals

The [Task 5 plan](plans/2026-12-14-phase-11-task-5-live-signals.md)
is in `3cdeafd`. The chat switch uses the same verified file operation
as the other keys. Thirty-one settings now accept chat edits.
`Logging.Debug` still requires XML until Task 6. A verified no-op
reconciles an activation mismatch. A matching live value leaves
registrations, delivery and pulse timing alone. A failed write does
not switch. A verified change still applies if cleanup failed.
The reply reports the server state. Receipt by players is asynchronous.

**Control.** Version 2 uses reliable channel 21338. Register, State
and Confirm use 22, 31 and 30 bytes. State carries the server's current
switch revision and enabled bit. Only a matching Confirm promotes a
candidate. A later Register with a different GUID cannot evict the
current connection by itself. Each sender has at most one candidate
beside its current connection. The server accepts one Register per
sender per tick and at most 256 sender IDs. The server retries
unconfirmed State at intervals of 120, 240, 480, 960 and then 1800 ticks.
After 3600 ticks without contact it checks a confirmed peer with a
repeat State. Expiry is 5400 ticks. A missed roster sample forces
fresh delivery on return without dropping the registration.

**Delivery.** A verified transition discards per-player delivery state
before sending the first notification. A client accepts data only for
its current enabled revision. Part headers use 48 bytes and part zero
carries 16 more. A set still fits 2560 maximum-length labels or 6015
default labels across 64 parts. The smallest labels now fit 6975.
An established live player gets a set on the next successful enabled
scan. If data preceded confirmation, the first confirmation forces
a fresh sequence on the next live sample. Switch, reconnect and
unload can interrupt an in-flight batch. The HUD uses the revision to
start a new pulse even when no draw happened between off and on.

**Automated checks.** The offline run under
`SY-Phase11-Work\Task5\Suite-20261214-230246` used 01_211_019.
Build clean, 3263 unit tests and 41 Torch cases (35 + 6) passed.
Run `2026-12-14T22:06:47.2554635Z` matches the second start. The
first scans were at 23:04:00 and 23:06:47 local. All 159 core files
matched the pre-run manifest after the run. Both settings files and
their backups were retained. Torch stopped.

`settings-first` used the real session to switch on, off, on and
reset, checking the switch and original template bytes. The two-start
settings checks still passed. `commands-spawn` covered refusal with
a supplied non-admin. `signal-session` checked sender zero through
the game. `signal-exchange` ran the new wire and retry logic inside
Torch with supplied send operations. Loss, reordering, different clock
speeds, nested sends and multiple clients are simulated checks.

**Idle check.** `Task5\Idle\Idle.cs` and `Idle.csv` cover 36000
simulation ticks after 3600 warm-up ticks with the switch off. The
net48 harness times server control, all simulated client updates,
in-memory delivery and the scan together. With an empty table the
0, 1, 16 and 256 client runs took 0.630, 1.108, 7.822 and 117.152 ms
respectively for the full loop. No player query ran. Each connection
used 20 renewals totalling 1660 payload bytes. A nonempty control made
300 roster queries and recorded discovery whenever a player was present.
Every run had zero selections and zero marker packets. These times
exclude real networking and game roster costs.

**Player checks.** The staged `Signals-01` core matches the December 14 suite.
Its manifest SHA-256 is
`8379969931791AAA6F94EEDDD3D63E583CF6ECFBEC6DE84C77189945D0795E72`.
The fresh offline `SY11 Signals Local` copy matched all 159 core and
21 unchanged example files.

With Hendrik's approval the Unlisted test core `3856055120` was updated
to `Signals-01` on 2026-12-14. The publisher verified ownership and
Unlisted visibility. The loopback server downloaded it at 23:08:52
local and matched 159/159 core and 21/21 unchanged example files.
Game 01_211_019 loaded the fresh `SY11 Signals` world and created the
settings file with no overrides. The probe was unchanged.

The stock client matched both downloads and registered with signals
off at client tick 1. The server recorded confirmation of revision 1
at tick 7062, then renewals at ticks 8907, 10707 and 12507. Hendrik
confirmed the default-off reply and no pulsing markers. The director
placed Farm 1 before the temporary stop. The 23:11:46 save in
`Remote-OffStart` shows it live and undiscovered, 2997.6 m from
EarthEasyStation with a discovery reach of 2056.7 m.

Farm 1 served as the first site. Hendrik placed Farm 2 with seed
`1563990494` and reported no pulsing markers. The 23:13:46 save
in `Remote-OffBoth` shows both live and undiscovered. Farm 2 was
3509 m from the station with a discovery reach of 2027 m. The
settings file still had no active switch override.

At 23:14:33.862 the server logged the enable command. The client
received revision 2 at 23:14:33.877 and the server recorded confirmation
at tick 19783. It sent the first 150-byte set at tick 19801. The client
logged two markers at 23:14:34.196. Hendrik saw both pulse without
reconnecting. `Remote-FirstOn.xml` contains the explicit true override.

The server logged disable at 23:15:50.395, the client received revision
3 at 23:15:50.411 and the server recorded confirmation at 23:15:50.429.
Hendrik reported that both markers disappeared mid-pulse and stayed
hidden. The next renewal confirmed the same disabled revision.
`Remote-MidPulseOff.xml` contains the explicit false override.

**Discovery while off and client interruption.** The 23:16:46
backup had both Farms undiscovered. The 23:17:46 backup shows Farm 1
discovered and Farm 2 still undiscovered. Both remained live. The
saved character was 2336.6 m from Farm 1, outside its 2056.7 m reach,
and 3640.4 m from Farm 2. See `Remote-OffDisconnect/save-distances.csv`
and the 23:19:46 table extract. The XML still contained false.

The stock client logged `DXGI_ERROR_DEVICE_REMOVED` at 23:17:07.204
and a render exception. The server recorded a connection failure at
23:17:27 and continued saving. The underlying graphics failure is
unexplained. The first live enable and disable were uninterrupted.

On reconnect the client registered with signals off at revision 4.
Hendrik enabled them again at 23:22:13.812. Revision 5 arrived at
23:22:13.827 and the client logged a complete set of one at
23:22:14.198. Hendrik saw only Farm 2. The 23:22:46 save in
`Remote-BeforeRestart` shows both live and only Farm 1 discovered.
The XML matched the first enabled file byte for byte. The rejoined
client still matched both package manifests.

The client disconnected at 23:23:10. The stopped world's checkpoint
and sector hashes matched the 23:22:46 connected save. The restarted
server read one override at 23:23:49, with `Signals.Enabled` still
true. The core and example matched the same manifests. The temporary
director switch reverted to on.

On the next join the client received enabled revision 1 at tick 2
and one marker at tick 88 without a settings command. Hendrik saw
Farm 2 pulse automatically while Farm 1 stayed hidden. The 23:28:41
save in `Remote-RestartOn` confirms the same two Farms and discovery
flags. The client matched both manifests again.

At 23:30:39.180 the server logged reset. The client received disabled
revision 2 at 23:30:39.213 and the server recorded confirmation at
23:30:39.229. Hendrik confirmed the default-off reply and no further
pulse for 20 seconds. In `Remote-Reset` the main XML matches the
original template byte for byte and the backup matches the enabled
file. No pending file remained. Both discovery flags were unchanged.
After disconnect the player server stopped and the original server
configuration matched its backup. The Unlisted test core remains on
the approved build.

**Local host, 2026-12-15.** In `SY11 Signals Local` the host loaded
the default template and confirmed disabled revision 1 on tick 1.
The same revision was confirmed at ticks 1801, 3601 and 5401.
Hendrik confirmed signals were off. The director placed Works 1
(seed 1833342837) before the temporary director stop.

The 00:14:24 save in `Local-OffBoth` shows Works 1 and Farm 2
live and undiscovered. The settings file had no active switch
override. Works was 3593.5 m from the station with a discovery
reach of 2138.6 m. Farm was 3509 m away with a reach of 2027 m.

The host applied and confirmed enabled revision 2 at tick 17057.
At the next scan, tick 17161, it sent and received one 150-byte
packet containing both markers. Hendrik saw both pulse together.
`Local-FirstOn.xml` matched the dedicated server's enabled XML.

Hendrik saw the markers disappear immediately on disable. The host
applied and confirmed disabled revision 3 at tick 26225. The next
renewal confirmed the same state at tick 27001.
`Local-MidPulseOff.xml` matched the dedicated server's disabled XML.

The 00:22:41 save in `Local-OffVisit` retained the same disabled XML.
Works 1 was discovered and still live. The saved character was
3620.8 m from its centre, outside discovery reach again. Farm 2
remained live and undiscovered at 3489.5 m.

The host logged re-enable at 00:23:20.797. The 00:23:46 save in
`Local-BeforeReload` retained both cluster rows unchanged. The main XML
matched the first enabled file and its backup matched the disabled file.
The host had reached the 24-entry control log limit before this change,
so no packet count was logged for the second enable.

A second save finished at 00:24:23 before the reload. Between the two
saves the only table change was the tick, from 46023 to 48124. The
host read one override at 00:24:32 and received enabled revision 1
and one marker on tick 1. Hendrik confirmed that of the original
two sites, only Farm 2 pulsed both before and after reload. The
director placed a separate Farm 3 after the first packet.

Reset applied and was confirmed on tick 3747. Hendrik confirmed
the default-off reply and no markers for 20 seconds of unpaused
play. The `Local-Reset` XML matches the original template exactly,
the backup matches the enabled file and no pending file remained.
The checkpoint, sector and table matched `Local-ReloadOn` after
returning to the menu without saving. Farm 3 was not saved.

**Review and final checks.** Fable 5.2 approved the result and
reproduced the missing log entry on the local host. Routine renewals
used up the 24 control messages available for the session. The server
now counts every valid confirmation but reports only the first one
for each peer and revision. The cap still applies to real changes.
A host test runs 30 renewals before enabling and checks the switch
and first set in the log. Two more tests cover a client running at
one quarter of server speed that misses the silence check, and a
full table of 256 confirmed peers. The client recovers after expiry.
The full table refuses a newcomer until one peer expires and limits
capacity warnings to one per 3600 ticks.

The final offline suite in `Task5\Suite-20261215-003644` built with
zero warnings and errors. All 3266 unit tests and 41 Torch cases
(35 + 6) passed. Run `2026-12-14T23:40:31.5637651Z` matches the
second start. First scans were at 00:37:46 and 00:40:31 local on
December 15. All 159 core hashes matched before and after the run.
Both settings files and backups were retained. Torch stopped.
Only `SignalServer.cs` and `SignalLink.cs` differ from the 159-file
player build. The logging change was tested offline. The Workshop
item remains on `Signals-01`.

**Coverage limits.** For both visits, saves show the discovery flag
changing while signals were off. Neither run captured the character
inside the discovery radius or established how many scans saw it
there. The pre-reload local marker count rests on Hendrik's report.
These stock runs used one player. Two simultaneous
players, a remote client on a player-hosted world, live EOS and
multi-user load remain open. The dedicated client reconnected after
the graphics error described above. Single player covered the full
off/on/off/visit/on sequence without reconnecting. The real non-admin
denial [passed](#phase-11-closing) in run 8 of Task 16.

### Phase 11 Task 4 chat settings

The [approved plan](plans/2026-12-14-phase-11-task-4-chat-settings.md)
is in `3ce1274`. Chat uses the same admin check and ticket as the other
commands. The seventh command definition has three forms. The parser
matrix now checks 40 inputs and the catalogue has 26 examples.
Private help uses 12 rows and 452 UTF-8 bytes before the ticket.

- `/sy settings [group] [page]` lists six keys per page. A full key
  takes priority over interpreting a number as a page.
- `/sy settings <key> [value]` reads the value or saves an explicit
  override. Use lowercase `true` and `false`. Names ignore case in chat.
- `/sy settings reset <key>` removes the override. A typed no-op checks
  the current file, leaving its exact number spelling and bytes alone.

**Saved and running values.** `SettingsService` serializes edits on the
game thread. Only the server or host opens storage. The service keeps
the startup resolution, a separate active copy and the last verified
file. Reads need no I/O. Candidate XML goes through the same reader as
startup. Any error or invalid pair blocks even unrelated writes and
resets. A warning alone allows edits.

Of 34 keys, 27 apply at the next world load. The four signal ranges
and durations update together after verification and are read on the
next scheduled scan. Increasing discovery range can mark sites
permanently visited even with both switches off. A saved write or reset
of `Director.Enabled` supersedes a temporary switch, including on a
no-op. A missing director stays unavailable. An activation mismatch
leaves the saved choice intact and a retry checks the switch again.
`Signals.Enabled` and `Logging.Debug` are read-only in chat until
Tasks 5 and 6. The catalogue's `ChatWritable` flag controls the XML
instructions and the chat restriction. New templates say to edit
these two keys while stopped. Existing comments stay as written.

**XML and recovery.** `SettingsEditor` uses source spans from
`WorldSettingsReader` and checks unrelated inputs and sources after
the change. An active scalar keeps surrounding whitespace. A single
generated slot can be reused. Reset keeps a slot already beside an
active element and removes only that element. Appended fields use
the same documentation renderer. The byte limit includes the BOM.

`SettingsStore` compares the accepted bytes before preparation and
again before opening the main writer. It first writes and verifies
the old XML in `.bak` and the proposed XML in `.pending`. Exact main
readback commits even after a reported writer error. A verified
commit survives a cleanup failure, which blocks further edits until
restart. The API truncates on open and offers no atomic replace.
A concurrent external writer can still race the final check.
If writing the backup fails, the main file is untouched but `.bak`
can be incomplete. Never assume a backup is usable without checking it.
A read failure or missing file now gets a different reply from a
successful read whose bytes have changed.

At startup a complete main document wins, including a manual
replacement. Recovery requires two valid side files and a present,
incomplete main that is an exact byte prefix of either. A missing
file never qualifies. For unresolved damage, stop the world, keep
copies of all three files, restore or repair the main XML, remove
`.pending` and restart. Remove both main and pending while stopped
to request a fresh template. See the [startup table](plans/2026-12-14-phase-11-task-4-chat-settings.md#restart-after-interruption).

**Verification.** Unit tests inject storage faults, stale reads and
interrupted snapshots, including a split UTF-8 character, trailing
markup, cleanup failure and interrupted rollback. A supplied roster
and two simulated clients exercise the real scan, delivery and pulse
clock with rapid edits. A client registering between edits receives
the final values at the next scan. Those faults and clients are
simulated. The Torch run did not interrupt a physical write.

The offline Torch suite used the game's binary world storage.
`settings-first` checked the pristine template, changed and reset the
real director, then cleared a temporary switch with a no-op reset.
It saved clearance 321 and sample budget 497 while the running checks
kept 300 and 500. Setting minimum player distance to 2400 then resetting
it left that override only in the backup. `commands-spawn` checked
guarded requests using supplied admin predicates and the same service.
Its existing `DirectorForms` check also exercised the temporary
switches on a test server with no director. The dedicated sender-zero
refusal remained in `signal-session`.

`settings-second` checked the retained XML and backup, both world
sources, the live 321 and 497 and built-in minimum distance 2500.
A separate BOM fixture with an Épave comment went from 497 to 498,
back to a commented 500 and then to 497. Each step compared exact
bytes. The runner verified unchanged main and backup hashes across
starts, the original fixture hash and absence of pending files.

Fable 5.2 found no blockers in the first run (`Suite-20261214-220810`).
After review, the director row states when edits apply, the template
and storage messages above were corrected and four regression cases
were added. Reset beside a retained example deliberately leaves all
surrounding whitespace intact.

Final evidence in `SY-Phase11-Work\Task4\Suite-20261214-222339` includes
`output.txt`, `ScrapyardTestResults.txt`, `Keen-excerpts.txt`, `Help.txt`,
`Command-counts.txt`, the four XML files and their hashes.
Run `2026-12-14T21:27:23.6014205Z`
on 01_211_019 passed 3224 unit tests and 41 Torch cases (35 + 6).
The build had zero warnings and errors. The log shows creation with
zero overrides at 22:24:15 local and two overrides on restart.
The first-scan entries were at 22:24:40 and 22:27:23. All 159 core
runtime files matched the pre-run manifest after the run. Torch stopped.

No Workshop update or stock-client run. Task 5 covers connected
signal switching. The real non-admin connection [passed](#phase-11-closing)
in Task 16.

### Phase 11 Task 3b command metadata

The [Task 3b plan](plans/2026-12-14-phase-11-task-3b-command-metadata.md)
is in `81d4e8e`. The core's `Engine/Commands/CommandCatalogue.cs` and
`CommandDefinition.cs` bring the runtime package to 156 files.
`CommandCatalogue.Default.All` exposes the six definitions in the
order used for unknown-command suggestions. Help ranks place repeat
before clusters. Both the client and the server use the same lookup
for commands and unquoted options. The server still checks permissions
before decoding. The existing readers handle quoting, numbers and GPS.
An unquoted `at` can start a GPS token before command lookup.

Each definition records its admin requirement, purpose, effects,
argument groups, types, defaults and examples. A group with a default
is optional. Choices within a group are exclusive. Both spawn commands
accept seed and placement in either order. The shared placement
argument accepts coordinates or one GPS entry. Metadata is available
for the Phase 13 wiki generator. No command examples run on startup.

**Generated private help.** The heading includes both help forms.
The five other synopses and three shared hints use eight more rows.
The body stays at 372 UTF-8 bytes before the ticket and separator.

```text
Commands (/sy [help])
/sy theme <id> [seed <n>] [here | at <place>]
/sy structure <id> [seed <n>] [here | at <place>]
/sy repeat <cluster id> [here | at <place>]
/sy clusters [within <metres>] (default 10000 m)
/sy director [on | off] (until restart)
Spawn ahead. Repeat defaults to original site.
Quote IDs with spaces. Mod/Id for duplicates.
Place = x y z or pasted GPS.
```

**Compatibility.** The unit tests expand optional groups, alternatives
and orderings into 33 distinct forms. They check every parsed field
for those forms and all 19 documented examples, reject foreign
options, and verify that changing names in a separate catalogue
changes both lookup and help. The reference tests build a fresh
catalogue under each culture, en-US and de-DE. The in-game
`commands-spawn` case checks all nine rows for both help requests
through the session's server and keeps the ticket and promotion checks.

The scratch harness `SY-Phase11-Work\Task3b\ParserCheck.cs` compared
the parser at `efd148c` with the new build on the same 63876 inputs.
The two binary results match byte for byte, including 2248 successes,
61625 syntax errors and three unrelated inputs. Each result includes
the input, acceptance flag and error text. Successful parses also
include the kind and every parsed argument. This is a fixed corpus,
including repeated inputs, plus deterministic randomized combinations.

**Independent review.** Fable 5.2 found no blockers in the first
run (`Suite-20261214-205610`) and reported identical parsed fields
and errors on a separate corpus of 603411 inputs. The follow-up
changes strengthened the field, culture and hint assertions and
made the case-insensitive prefix explicit in the metadata.

**Final suite, 2026-12-14.** Evidence under
`SY-Phase11-Work\Task3b\Suite-20261214-210456`.
Build clean, 3106 unit tests and 41 Torch cases (35 + 6) passed on
01_211_019. Run `2026-12-14T20:08:49.4617665Z`. The two first scans
were at 21:05:58.3788 and 21:08:49.4567 local. The help logged at
21:07:46.5542 matched the approved body exactly after joining the log
rows with LF. The dev server loads the checkout through a junction.
All 156 runtime files matched the pre-run `Core.sha256` after the run.
The final parser comparison matched the original baseline again.
Torch stopped after the run.

No Workshop update or stock-client session. The new heading and
hint wording were verified on the server. Their screen rendering
remains unobserved. Task 6 still owns the shorter director status
and the separate `/sy diagnostics` report.

### Phase 11 Task 3a compact chat

[Plan](plans/2026-12-14-phase-11-task-3a-compact-chat.md) in `c1c14f3`.
`CommandWire.SendLines` groups one answer at a time. The body budget
is 1983 UTF-8 bytes including separators. Whole rows fill the buffer
first. Continuations gain a short topic only if several rows fit and
the heading displaces none. A single oversized row keeps its own
ellipsis. Host and remote use the same bodies. Help now takes 372
bytes with its heading, down from 993 bytes before sender labels.

`CommandChat` suppresses a command before sending. A failed send
restores the previous pending flag and shows one local error unless
an answer already arrived synchronously. A matching session ticket
still accepts delayed replies. The pending flag only admits the exact
unticketed refusal. The server refuses once per sender for the whole
session. Rejoining that server after a refusal can therefore be silent.
A newly promoted admin gets the next answer immediately.

**Automated checks, 2026-12-14.** Evidence under
`SY-Phase11-Work\Task3a\Suite-20261214-200911`. Build clean, 3078 unit
tests and 41 Torch cases (35 + 6) passed on 01_211_019. Run
`2026-12-14T19:12:48.2128798Z`. First scans at 20:10:07.8725 and
20:12:48.2028 local. The 20 new unit cases cover grouping, byte
boundaries, surrogate pairs, reentrant callbacks, sender, input and
ticket checks and failure handling. `commands-spawn` checks message
counts, a 1983-byte answer, a second ticket during a pending spawn,
late failure and refusal followed by promotion. `loot-filled` finds
the requested cluster inside grouped messages. The real dedicated
sender-zero check remains in `signal-session`.

**Stock packages.** The offline world `SY11 Chat Local` and loopback
server `SY11 Chat` use the same 154 core and 21 example runtime files.
`Chat-01\ScrapyardCore.sha256` hashes to
`06B77EC9482C179CE1D667D39EF4475B5ACC663829472761E82DC12A21EE8160`.
Before updating Unlisted test core `3856055120`, the prior server
download matched the 144-file Phase 10 default package. Hendrik
approved the update and specified that the test items keep the
tested versions. Example `3856055153` and probe `3855806580` were
unchanged. The loopback server downloaded the new package and its
files matched. Signals remain off by default.

**Local play.** The stock client loaded `SY11ChatCore_Scrapyard`,
started both roles and registered with signals off. The host audited
help, director status, director off, the seeded Farm and the cluster
list. The parser returns syntax errors before writing an audit entry.
Hendrik reported that the chat layout looked right and confirmed the
seed and coordinates came first, one completion followed and the
cluster totals preceded the rows. He exited without saving. He flagged
the theme count label `themes, landed of picked` as unclear. It counts
director placements that added their anchor against selections this
session, including selections still in flight. Manual spawns are excluded.

**Remote play.** The stock client and dedicated server matched
`Chat-01` (154/154) and the example (21/21). The client registered
with signals off. Hendrik confirmed the layout, progress before one
completion, cluster totals first and both timestamp modes on both
paths. Each command audit contains one help and one status request.
Timestamp appearance, chat layout and absence of an echo are player
observations. The checks did not separately capture wrapping or
scrolling, or repeat every command under each timestamp setting.

The two ordinary global messages appeared at 20:21:18.0213 and
20:21:41.8161. Both the chat log and the Torch chat logger show zero
intervening chat lines. The separate Keen audit records help at
20:21:22.8544 and status at 20:21:33.2323. This checks suppression
without a second player. Recipient isolation and later promotion
were tested in code. After disconnect at 20:23:17 the player server
stopped and its configuration matched the original byte for byte.
The core was verified Unlisted again.

**Malformed input.** Hendrik confirmed that `/sy director maybe`
gave a private error without echo locally and between the remote
chat controls. The unit test covers suppression. The command audit
skips invalid syntax, so the timing comes from Hendrik's report.

**Remaining play checks.** Hendrik joined as an admin. A real
non-admin receiving the first refusal, trying again after rejoining
the same server and gaining admin rights during play were left to Task 16,
where they [passed](#phase-11-closing).
The dedicated sender-zero case and simulated permission changes cover
the server rules. Unit tests cover the pending request flag and
`Could not send command.` after a failed send. No send failure was
observed in play.

**Label correction.** After the stock check, the theme count label
became `Themes (spawns/attempts)`. The 26-byte prefix preserves the
existing packing boundaries. Only `DirectorStatus.cs` differs between
the two runtime manifests. The Workshop item and client downloads
remain on `Chat-01`. Hendrik reviewed the revised wording as a text
example and found it clearer. Only automated tests exercised the new
label in the build.
`Chat-02\ScrapyardCore.sha256` hashes to
`4ED89A0E617816EF7418BDB94BFC4A5AB993F6257CC60BFF6DF7EA76F821939C`.

**Final suite.** `Suite-20261214-202328` passed with no warnings or
errors, 3078 unit tests and 41 Torch cases (35 + 6). Run
`2026-12-14T19:27:16.4433438Z`. First scans at 20:24:24.8017 and
20:27:16.4393 local. All 154 runtime files matched `Chat-02`.
Both servers were stopped at the final check.

**Independent review.** Fable 5.2 found no blockers. Its scratch run
passed all 3078 unit tests. Across 3000 randomized grouping checks,
rows stayed in order and each body fit the 1983-byte budget.
For full multiline examples see `Command-excerpts.txt` alongside
the timestamped `Keen-excerpts.txt` in each suite folder.

### Phase 11 Task 3 world storage

Hendrik approved the [Task 3 plan](plans/2026-12-14-phase-11-task-3-world-storage.md)
in `83db208`. The code and tests are in `24dba31`.
The server and local host load `ScrapyardSettings.xml`
in `ScrapyardSession.LoadData` before content validation. A remote
client skips the file entirely. The existing owner checks still wait
for factions in `BeforeStart`. No world id or change to the saved table.

**Operating the file.** Start once to generate the commented template,
stop the world, edit and restart. Search the game log for
`Scrapyard: settings:`. The count includes explicit values equal to
defaults. Invalid values can fall back individually or as a pair.
A malformed document selects built-in defaults. At Task 3 no existing file was repaired automatically. Task 4 adds
recovery for confirmed partial writes. If first-use creation leaves an empty file,
restore a backup or remove the empty file while stopped to regenerate.
Manual edits during play have no effect until the next load.

The path under the saves root is
`<session name>\Storage\<script assembly>\ScrapyardSettings.xml`.
The game changes a colon to a hyphen in the session name. A local
core uses `ScrapyardCore_Scrapyard`. The suite uses
`ScrapyardTests_ScrapyardTests`. The [Task 1 probe](#phase-11-task-1-probe)
records the observed Workshop assembly name. Keep the XML backup
separately. Save As and world backups omit it and restoring a backup
can leave a newer file in place. Check the destination after changing
the session name or switching core packages. Copy the file there if
needed. Use distinct session names for independently configured saves.

**Implementation and limitations.**

- [GameSettingsFile](../mods/ScrapyardCore/Data/Scripts/Scrapyard/Game/Settings/GameSettingsFile.cs)
  uses the binary world-storage API for raw bytes. The file is ordinary
  UTF-8 XML. [SettingsFile](../mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/Settings/SettingsFile.cs)
  reads at most 65537 bytes and accepts up to 65536 including an optional
  UTF-8 BOM. Decoding is strict. Keep the retained bytes, text and BOM
  flag for detecting changes before a future chat write. An encoding
  declaration must agree with UTF-8. Generated files use LF without BOM.
- Read in the installed game, version 01_211_019. Both the existence
  check and `MyClassicFileProvider.Open` can hide access errors.
  `MyAPIUtilities` turns a null stream into `FileNotFoundException`.
  Creation requires a negative existence check, that exception at open
  and a second negative check. An accessible file wins even if the
  first check returned false. An observed file followed by any read
  failure blocks writing. The API cannot distinguish persistent false
  negatives from absence or create atomically. Avoid concurrent edits.
  Creation closes the writer before exact readback verification.
- Fable's plan review identified repeated searches on unterminated XML
  after the root. The settings reader now scans from the next opening
  delimiter and anchors each match there, including the root check.
  In a local unit run, four 64 KiB cases with repeated comment or
  processing-instruction openers took 1–12 ms each including test setup.
- One load supplies the director, clearance checks, runner, jobs, tracker,
  loot, signal scan and delivery. Static measurement and standing use
  the same per-structure minimum burial. Split attribution and loot
  wait use the same inclusive window. The runner shares one sample
  limit with the director and counts completed spots even when a plan
  throws. A final spot or piece can still go over the tick budget.
  Per-step work uses a wide counter and the block charge saturates at
  the largest int. `Logging.Debug` is resolved for Task 6.
- The existing `/sy director` command still changes only the running
  switch. The saved startup value remains separate. Live settings edits,
  signal switching and error reports remain in Tasks 4, 5 and 6.

**Verification, 2026-12-14.** Fable 5.2 approved the initial result
with no blockers. The reviewed runs under `SY-Phase11-Work\Task3` were
`Suite-20261214-183614` (3053 unit tests, 34 + 6 cases, run
`2026-12-14T17:39:42.4582945Z`) and `Standalone-20261214-184001`
(six launches). The review identified coverage gaps and non-XML
whitespace accepted outside the root. The follow-up rejects that input,
clarifies the storage failure log and adds regression tests.

Final evidence under `SY-Phase11-Work\Task3\Suite-20261214-184937`.
Build with zero warnings or errors. All 3058 unit tests passed (3017
before this task). Torch on 01_211_019 passed 35 + 6 cases across two
starts, run `2026-12-14T17:53:27.5427235Z`. The new cases are `settings-first`,
`settings-second` and `split-custom-window`. The runner now sets the
disposable session name to `SYTest` so its world storage is replaced
with the disposable save each run. It leaves the old `SY Test` folder
alone. Both processes used the linked test assembly.

- First start created the 8171-byte LF template without BOM.
  All values used built-in defaults. The real director was on and
  signals were off. The game cases also exercised a seven-block budget
  across jobs and 503 samples shared by the director and runner,
  including an injected director failure.
- With a three-tick timeout the runner kept a working piece through
  tick three and failed it on the fourth. The tracker forgot an ended
  record just after a one-tick memory. The same cut that untracked a
  grid under the default split window kept all three grids in the
  record under a 60-frame window. The separate grid clearance check
  distinguished candidates 1 cm on either side of a 123 m clearance.
- The unit tests also cover the temporary director switch across two
  resolutions of the same XML, a second BOM, non-XML trailing spaces
  and a file that appears on recheck but cannot be opened.
- After the first process exited the runner installed the
  [second-start fixture](../tests/settings/SecondStart.xml). It has a
  UTF-8 BOM, a non-ASCII comment and two overrides. On restart the
  director and its grid check both used 321 m clearance. The runner
  used 497 samples. The minimum player distance stayed at 2500 m and
  the block budget at 1000. The file stayed byte-identical.

**Separate local core checks.** `Standalone-20261214-185339` holds
eight offline launches with the core assembly, the XML files, hashes,
log excerpts and configuration restore check. The first attempt at
the harness stopped before launching Torch because the configuration
setter required a string. The corrected harness passed all six initial checks. The final run added a locked file and a director warning.

| Launch | Observed result |
| --- | --- |
| A with example and add-on | Created the same template as the suite. Director on. |
| Second folder sharing A's session name | Read A's one explicit override after editing the template while stopped. Director off. No file in the other folder. |
| Distinct name B with example alone | Fresh template and director on. |
| B after copying A's complete XML | Read one override. Director off. Identical SHA-256 before and after load. |
| B with truncated XML | Malformed XML diagnostic, zero overrides, writes blocked and director on. |
| B with bad sample count and valid director switch | Reported the bad value and selected 500 samples. Kept the director off. |
| B with an exclusive file lock | The open failed. The server used defaults, blocked writes and left the director-off file unchanged. |
| B after releasing the lock, with AreaRadius 111 m | Director off. One warning for the radius below the maximum spawn distance. |

Neither damaged file changed on disk. The harness restored the dev
configuration byte for byte and left no Torch process running. No
Workshop changes, player sessions or personal saves were involved.

### Phase 11 Task 2 settings and value sources

The [Task 2 plan](plans/2026-12-14-phase-11-task-2-settings.md) is in
`215ca4f`. All world settings, 34 today, belong to admins. The pure
[settings code](../mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/Settings)
works on supplied text. Task 3 will read and create the world file and
pass the resolved settings to consumers. Task 4 adds verified chat edits.
Through Task 2, the session still constructs the original defaults.

- `SettingsCatalogue` describes each setting and binds it to a typed
  field. `SettingsTemplate.Render()` produces six groups and a description
  plus commented example for each key. `Active` and `Example` render
  individual elements. Keep later help and documentation on the same
  metadata. The XML examples describe the planned chat application times.
- `WorldSettingsReader.Read` takes the original text and a deserializer
  for the root-only `SettingsRoot`. Pass null text only if the file is
  absent. An empty file may be an interrupted write. Only `Missing`
  permits first-use generation. Check `CanWrite` before editing, preserve
  the original text and report `Log`. The reader rejects DTDs before the
  serializer and checks the whole document independently for structure.
  The serializer validates XML. The scan supplies the actual values.
- `SettingsResolution` separates supplied scalar text, selected values
  and their origins. An explicit default still comes from the admin.
  Spawn bounds and signal durations each fall back as a pair on load.
  Unrelated valid overrides survive. For chat, reject a proposed edit
  or reset that would force fallback instead of silently changing its partner.
- A manifest `Settings` block now gets an admin-only error. The loader
  skips that subtree and retains valid sibling definitions. The
  complete fixture lost the placeholder, its warning and the warning
  count. Its resolved definitions did not change.
- `ValueResolver` captures the selected origin of inheritable fields
  on structures, themes and slots, including profile and extension
  locations. Use `LootOriginFor` with the same piece, anchor and theme
  as `LootFor`. Explicit empty loot still suppresses fallback.

**Verification, 2026-12-14.** Fable 5.2 approved the initial result
(`Suite-20261214-175803`, 3013 unit tests and 38 Torch cases) with no
blockers. After review, the float check uses the catalogue bounds
before and after conversion. Pair warnings give a remedy, input
diagnostics escape embedded line breaks and the template uses
the singular unit for one job. Four more tests cover the rendering,
timeout limit, multiline input and preserving a manifest's Defaults.

Final evidence under `SY-Phase11-Work\Task2\Suite-20261214-180909`.
The build had zero warnings and errors. All 3017 unit tests passed
(2916 before Task 2).
The two offline Torch starts on game 01_211_019 passed 33 and 5 cases,
run `2026-12-14T17:13:10.3959154Z`. The in-game runs exercised loading
the core and existing cases. World-file behaviour was tested with
supplied XML in the unit suite. The evidence folder also holds the
rendered `ScrapyardSettings.xml` with zero active overrides and
`Check-Format.ps1`, which round-tripped 20000 generated double values
for TravelSeen on .NET Framework with no mismatches.

### Phase 11 Task 1 probe

The [standalone probe](../tests/probes/ScrapyardAuthoringProbe) is for a
disposable world. It is separate from the core, the [signal probe](../tests/probes/ScrapyardSignalProbe) and
the normal Torch test world. The [project](../projects/ScrapyardAuthoringProbe/ScrapyardAuthoringProbe.csproj)
builds the same C# 6 code with the mod whitelist analyzer.

**Offline Torch, 2026-12-14.** Two starts of an offline copy of the
suite world with just the probe and the existing test host plugin,
game 01_211_019. Evidence under
`SY-Phase11-Work\Task1\Smoke-E` includes the two Keen logs and a
manifest. The server config was restored byte for byte. The local
copy and server copy matched all five files.

- At 14:26:50.0254, `LoadData` wrote a template, activated one
  commented element, verified the backup including a non-ASCII
  comment and left a deliberately incomplete main file. At
  14:27:02.8338 the next `LoadData` recovered the backup, reset the
  element and checked exact text equality. This used a fixed test
  string, with no production file parser or general text editor.
- Both starts resolved the physical item and hand item in both
  directions, with empty primary and secondary action lists and no
  blueprint found by result id. An earlier build referenced the
  vanilla datapad icon. The client had it but the dedicated install
  lacked the texture and reported a mod error. The probe now ships
  its own icon and references the game's datapad model.
- The dedicated run had no human player.
  `SY11 Authoring Local` is a fresh offline creative Earth Planet
  copy with autosave disabled. Use `/sy11 tool` to request the item.
  Reload cycles tools, right-click cycles modes and left-click runs
  a diagnostic scan. These are input tests. The named modes do not
  yet implement their final actions. `/sy11 scan` runs the same
  local scan without the item. `/sy11 copy` replaces the clipboard
  with a short, fixed three-line test only when explicitly requested.

**First local check.** Hendrik confirmed the grant, equipping from
toolbar search, both mouse buttons and the diagnostic block outline.
The client logged the same Measure / Export choice after putting the
item away and re-equipping. Reload did not switch tools. The item was
missing from Character Tools. The datapad and hand pose looked wrong.
Replace the placeholder pose before accepting the real tool. The block
outline tests selection for Loot and Processing. Measure needs the
whole piece drawing described in Task 10.

**Second build, Smoke-F.** The character disables the Reload game
action for this inert item. The probe now reads its assigned keys
and mouse button without changing the controls. The game merges
categories by name with `ItemIds.UnionWith`. Extend both Character
Tools and Character Items. Four offline starts found both the probe
and the stock welder in both categories, with no recipe for the probe.

The first two starts repeated the storage test. The third loaded a
different folder (`SY11ProbeFCopy`) with session name `SY11ProbeF` and
found the reset template in the original folder. Changing only the
session name to `SY11ProbeFRenamed` gave a fresh file under that name.
This tests the storage path after a rename. See GroundH below for
Save As and Final-J for a backup restore. Earlier Phase 10 logs show script
assemblies `3856055120.sbm_Scrapyard` on Workshop and
`SY7CameraCore_Scrapyard` for the local test copy. The different
storage folders follow from the assembly names. No settings have
been written by those builds.

**Local check of Smoke-F.** Hendrik found the tool under Character
Tools, confirmed both controls and reported that creative mode let
him equip without an inventory grant. This matches the toolbar's
creative-mode check. The client logged the R binding, all four tools
and re-equips in Loot / Preview and Loot / Overlaps. Hendrik confirmed
that the three lines from `/sy11 copy` pasted exactly, including the
accented characters. The hand pose is still a placeholder.

**Visibility experiment, Smoke-G.** Both category browsing and
name search go through `MyGuiScreenToolbarConfigBase.AddToolsAndAnimations`.
Its physical item filter rejects a non-public definition, then checks
inventory and creative mode for whether the entry is enabled. It
has no admin check. The probe now defaults to hidden and changes
only its own physical item's `Public` flag on the local client
according to the current player's admin status. Reopen G to rebuild
the list. This does not revoke a toolbar shortcut or remove items
already in an inventory. Check permissions independently on every
server action.

Two starts on the offline server saw the same definition object in
the lookup and toolbar list, initially non-public. The local host
can use `/sy11 hide` and `/sy11 restore` to test the menu without
changing permissions. Hendrik confirmed that both the category and
search hid the item and that restoring admin visibility brought it
back. That check left the actual permission level unchanged.

**Non-admin dedicated check, 2026-12-14.** The disposable creative
`SY11 Visitor` server ran on loopback with no configured admins or
promoted users. The original three signal probe files and the five
authoring probe files on Unlisted test item `3855806580` matched both
downloads. At 14:47:34.853 the stock client logged
`local admin=False visitor preview=False toolbar public=False`.
Hendrik confirmed that Character Tools and a search for `SY Authoring`
both omitted the tool while the welder remained visible. He disconnected
and the client unloaded at 14:48:07.779. This verifies listing visibility.
Server-side denial of grants and commands, existing shortcuts, permission
changes during play and a remote admin's tool use are separate checks.
See GroundH below for the remote admin run.

The original Unlisted signal probe was restored. A fresh server
download in `SY11 Restore` loaded only the original probe. A Steam
cache refresh on the stock client also restored the three original
files. Both matched all three hashes with no extra files. The
player server configuration matched the original byte for byte and
Torch was stopped. Evidence is under `SY-Phase11-Work\Task1\Visitor`
and the manifests are in `Visibility-G`. The core and example were
unchanged.

The full run `Suite-20261214-143621` on Smoke-F passed 2915 unit tests
and 38 Torch cases (33 + 5), run `2026-12-14T13:39:47.5931626Z`.
The later visibility edit was tested separately in Smoke-G, the
local menu check and the dedicated check above.

**Ground and subgrid checks, 2026-12-14.** The
[offline fixture](../tests/authoring/README.md) runs only in the
disposable ground test copy. Both `Smoke-GroundG` and
`Smoke-GroundH` ran to completion on the dev server. The latter also
installed the test handler on 21340. The following observations are
from `SY-Phase11-Work\Task1\Smoke-GroundH\Keen-1.txt`. Counts agreed
at 120 and 300 ticks after grid creation.

| Target | Terrain contacts | Grid contacts | Result |
| --- | ---: | ---: | --- |
| Airborne plate | 0 | 0 | uncertain |
| Resting plate | 7 | 0 | ground |
| Plate on a 0.5 m floor | 0 | 16 | fixed |
| Plate on a slope rising 0.395 m over 4 m | 16 | 0 | ground |
| Cart on a 0.5 m floor | 0 | 6 | fixed |
| Cart on bare terrain | 6 | 0 | ground |
| Plate across a half floor | 8 | 8 | uncertain |

Both wheel rays hit an actual wheel block and returned the same
seven-grid mechanical group and support as the corresponding chassis.
The floor cases also saw terrain behind the floor on every grid
contact. Selecting the nearest external surface kept that terrain
out of the result. A wheel has multiple occupied cells. The grid
origin missed the wheel in the first test, and the collision surface
can lie outside those cells. Aim the test ray at the centre of its
occupied cells. When the hit cell is empty, the probe accepts a
single block spanning the grid's entire bounds.

The probe tries up to eight wheel centres and one low block per
cell of a 4 by 4 horizontal grid, skipping duplicate columns. An
upward ray locates the actual underside, then a downward ray skips
the whole mechanical group. It allows a 0.10 m gap and needs at
least two consistent contacts. Terrain often measured about 0.05 m
from the collision surface. These are starting values for Task 8.
Sparse sampling can miss narrow or uneven supports. The live box
uses the longest grid diagonal for its reference axes and does not
apply content overrides. The production piece frame is still Task 7.

**Limits for Task 8.** In GroundH, GroundI and GroupCheck the resting
plate had seven terrain contacts and nine `clear` samples out of
sixteen. Those nine rays found no external surface before ending
0.6 m below the underside. The site rose 0.148 m over 4 m near
the planet's positive X axis. The cause remains unknown. Missing
terrain on a mixed site could leave only grid contacts. The half-floor
test reached 85 mm on terrain. Five samples on the local deck were
just outside tolerance at −102 to −114 mm.

The probe takes the nearest external hit from above the block before
checking its gap. The early station scans included terrain more than
2 m above the underside. Such a hit can obscure the actual support
on a dynamic piece. Recheck hit order, tolerance and the contact
minimum together. The single-block wheel fallback also leaves exact
block selection on multi-block subgrids unproven.

**Local host, GroundH.** In `SY11 Ground Local` Hendrik confirmed
that selecting the wheel and chassis gave the same seven-grid box
and fixed support on the platform. Selecting a wheel on the bare
cart gave ground support. The client log identifies real wheel and
suspension blocks and records six floor contacts for the first cart,
six terrain contacts for the second. The diagnostic drawing expires
after 600 simulation ticks. The production parent selection in
Task 10 will persist.

Channel 21340 in this probe tests the registration, switch, targeting
and report paths. It has no production effect. In single player the
handler replied synchronously, including the initial admin test notice
with the switch off. The log shows on at 15:10:54.094, off at
15:10:57.610 and two verified report parts at 15:11:00.484.
The first 2048 payload bytes end with the first byte of `É`. The
client verifies all 4133 bytes before passing the decoded text to
the clipboard. This tests a known payload, not the general report
format. Hendrik confirmed the switch sequence and the pasted text,
including the split character, accented line and end marker. See
`Smoke-GroundH/client-excerpts.txt`.

**Save As.** Hendrik saved `SY11 Ground Local` as `SY11 Ground Copy`
from the game. The original retained both probe files under
`Storage\SY11GroundProbe_ScrapyardAuthoringProbe`. The copy and
its two backups had the checkpoint files but no Storage folder
(`Smoke-GroundH/SaveAs.csv`). The backups were of the copy, which
already lacked the files. In the installed game,
`MyGuiScreenLoadSandbox.CopyBackupUpALevel` copies top-level files
back. A checkpoint restore can therefore leave newer settings in
place. Back up and restore world settings separately.

**Dedicated admin, GroundH.** On 2026-12-14 the loopback server
`SY11 Admin` loaded a disposable copy of the saved carts. The ten
files on Unlisted probe `3855806580` matched both downloads. The
world, fixture and Rail prefab stayed out of the upload. The probe
wrote to `Storage\3855806580.sbm_ScrapyardAuthoringProbe` on the
server. Evidence is under `SY-Phase11-Work\Task1\AdminRun` with
the two manifests in `Ground-H`. Times below are local.

- The stock client initially saw no admin access at 15:15:21.313.
  At .375 it recognised the admin and made the tool public. At
  .399 it received the switch-off notice. Wait for the local player
  and recheck permissions after joining. The probe sends a fresh
  hello every 120 ticks until a reply, then every 1800 ticks. This
  run did not simulate a missing roster entry.
- The client logged the grant at 15:15:36 and Measure / From at
  15:15:45. The server recognised the equipped tool on both wheel
  hits. At 15:16:19 the deck cart had six grid contacts above
  terrain. At 15:16:29 the bare cart had six terrain contacts.
  Both had seven grids. Hendrik confirmed fixed and ground. Creative
  equip alone cannot establish inventory replication.
- The client received on at 15:17:02.455 and off at 15:17:05.622,
  then verified two parts totalling 4133 bytes at 15:17:08.563.
  Hendrik confirmed the byte count and intact paste, including
  `É`, `Bergung ÄÖÜ – Épave` and `SY11 end`.
- Hendrik ran the spectator and third-person checks. The server
  hit EarthEasyStation armour at 15:17:51 and on subsequent scans.
  All 16 samples together found only one terrain contact on one
  grid. Hendrik saw `uncertain`, as expected with fewer than two
  contacts. At 15:24:17 the server hit a wheel on the deck cart
  and returned fixed again. The request sends camera position and
  forward direction. It does not identify the view mode. No separate
  cockpit or ship-camera result was recorded. The station was close
  enough that this did not prove targeting outside replication range.

After the client unloaded at 15:24:48 the original three files were
restored to the same Unlisted item. The fresh `SY11 Revert` download
loaded the original signal probe at 15:26:25 and reached game ready.
Both downloads matched all three original hashes with no extra files.
The server config matched the original byte for byte and Torch was
stopped. The core and example were unchanged.

**Static pieces, GroundI.** The one-contact station result above led
Hendrik to point out that fixed placement is already invalid for any
child with a static grid. See design §4 and Task 8. The revised probe
checks `IMyCubeGrid.IsStatic` across the mechanical group. It retains
the selection box, checks gravity and returns ground with a static-grid
explanation without sampling the underside. For dynamic children the
contact test is unchanged. This choice says how to place a piece. It
does not prove terrain contact at its current position.

In `Smoke-GroundI` the eight targets and both wheel rays passed at
120 and 300 ticks. Selecting the static deck gave ground with zero
samples. Its separate cart gave fixed with six floor contacts. In
`StationCheck/Smoke-StationI` a disposable offline world loaded the
saved sector from `SY11 Admin`. At 15:29:32 the server surveyed
`EarthEasyStation` directly and returned ground for one static grid
with zero samples. A separate fixture in `GroupCheck/Smoke-GroundGroupI`
anchored a static chassis with six dynamic wheel grids. Selecting a
wheel resolved all seven grids and gave ground with zero samples at
both 120 and 300 ticks. These were offline server checks. The new
rule was not uploaded to the Workshop or exercised by a stock client.

The regression runs for GroundH (`Suite-20261214-150645`, run
`2026-12-14T14:10:10.5717317Z`) and GroundI (`Suite-20261214-152951`,
run `2026-12-14T14:33:25.5678393Z`) each passed the build with zero
warnings and errors, all 2915 unit tests and 38 Torch cases (33 + 5).
The fixtures run in separate worlds outside those counts.

**Backup restore, Final-J.** On 2026-12-14 I invoked the installed
game's `MyGuiScreenLoadSandbox.CopyBackupUpALevel` on a disposable
copy outside the saves directory. The two game backups were from
`SY11 Ground Copy`. I put the later checkpoint (15:11:52) at the
top level, added the two probe storage files under it and restored
the 15:11:48 backup. The checkpoint hash changed. All eleven files
matched the older backup. Both files in Storage kept their previous
hashes. This exercised the actual local restore method without the
menu, cloud sync or a subsequent world load. See
`SY-Phase11-Work\Task1\Final-J\BackupEvidence.txt`.

**Retry check, Final-J.** The test probe now schedules a retry
120 ticks after a hello attempt and replaces that deadline with
1800 ticks from receipt of a valid reply. Set the first deadline
before sending so an inline reply wins. The unit test
`ProbeHelloRestoresDeliveryAfterRosterGapAndLostRefresh` uses that
schedule with the Phase 10 server. One missing roster sample
removed the registration. The first renewal was dropped. A retry
120 ticks later with a fresh key got an acknowledgement and both
markers, including the one added during the gap. This tested the
server and a simulated caller. The Phase 10 client still stops
registering on acknowledgement. Task 5 must address sequence reuse
when a peer is recreated. A receiver keeping its previous high-water
mark could ignore new sets restarting at sequence one.

**Distant target, Final-J.** The diagnostic `/sy11 far` sends a
fixed ray 30 m above the Earth Planet template's distant
`Platform 9870`, directed down the world Y axis. In an offline copy
of the same sector the server resolved the Stereolith block at
15:53:43. This separates server hit detection from the client
having a replicated copy. Normal scans still use the active camera.
See `Final-J\Smoke-StationJ\Keen-1.txt`.

The Final-J build in `Suite-20261214-155405` passed with zero warnings
and errors, 2916 unit tests and 38 Torch cases over two sessions,
run `2026-12-14T14:57:53.1368008Z`.

**Stock Survival client, Final-J.** The disposable loopback world
`SY11 Survival` used the saved station and both carts. The server
logged Survival. Both downloads of Unlisted test item `3855806580`
matched all eleven staged files. Evidence under `Final-J` uses local
times on 2026-12-14.

- The client recognised admin access at 15:59:29.076 and got the
  switch-off notice at .117. Hendrik confirmed receipt of the item
  and successful equip. The grant checks the server inventory count
  after insertion. The client logged the grant at 15:59:52 and
  Measure / From with Reload bound to R at 16:00:01. The administrator's
  creative-tools setting was not recorded separately.
- At 16:00:12 the server resolved the fixed ray to the Stereolith
  and recognised the equipped tool. The stock client could not
  resolve that grid id locally. It displayed the server result
  (ground, one static grid) with the outside-local-list message,
  which Hendrik confirmed. Keep the text result available when the
  local grid is missing. A live box needs a local entity or geometry
  sent by the server.
- At 16:01:18 the station floor gave ground and the static explanation.
  Hendrik confirmed one action per hold for left-click, right-click
  and Reload, with no unwanted actions during the chat and terminal
  checks. The two Processing hits on station armour requested eight
  and eleven neighbouring boxes. Hendrik confirmed the cyan selection,
  orange neighbours and three coloured axes. This probe considers
  only a 3 × 3 × 3 neighbourhood and draws at most twelve extra
  boxes. It does not apply the processing rules.
- Hendrik reported that switching followed the Reload binding.
  The probe only prints the hint on equip. Both logged equips showed
  R. No changed or unassigned hint was displayed in this run.
  Task 12 checks hint updates while the item stays equipped.
- The client logged a cockpit ray at 16:04:33 and a camera-block
  ray at 16:04:48. Both returned no clear grid within 150 m. Hendrik
  confirmed both views faced the horizon. This checks the two paths
  on a miss. Task 9 still needs a positive hit from each view.
- Re-equipping at 16:05:13 restored Ground / Inspect and showed R
  again. The bare cart gave seven grids and six wheel contacts on
  both ends at 16:05:25. Hendrik could barely see the green marks.
  Task 13 should draw an indicator beside each tyre while retaining
  the exact sample point. Treat the drawing as a feasibility check.

The client unloaded at 16:06:51. The original three files were
restored to Unlisted item `3855806580`. The new `SY11 Restored J`
server registered the original signal probe at 16:07:27. Both the
server and refreshed stock client matched the three original hashes
with no extras. The player server config was restored byte for byte
and no Torch process remained. See `Final-J/restored.txt`,
`Final-J/SY11 Restored J-Keen.txt` and the two manifests. No changes
were published to the core or example.

**Repository layout.** At Hendrik's request, `ff57255` puts both
standalone probes under [tests/probes](../tests/probes). All eleven
files still matched the Final-J manifest. The solution compiled all
nine probe scripts from their new paths. `Suite-20261214-161733`
passed with zero build warnings or errors, 2916 unit tests and
38 Torch cases (33 + 5), run `2026-12-14T15:21:18.0480348Z`.

**SY Authoring Tool, Phase 11 planning.** Checked in the
installed binaries on 2026-12-14. `IMyCharacter.EquippedTool` returns
an entity. `MySessionComponentBase.HandleInput` and `VRage.ModAPI.IMyInput`
expose input handling and new button presses. `IMyGui` exposes chat
entry and cursor visibility. Inventory insertion needs a capacity
check before `IMyInventory.AddItems` and verification afterwards.
See the [Task 1 results](#phase-11-task-1-probe) above for the
stock client's inventory, equipping, input and server identity checks.

The game's `MyControlsSpace.RELOAD` uses `MyStringId.GetOrCompute("RELOAD")`.
The mod input interface exposes `IsNewGameControlPressed` with that
id. `MyVRageInput` checks for blocked controls and looks up the
current binding. `GetGameControl` and `IMyControl.IsControlAssigned`
can help with hints. The game blocked the normal Reload action
with the test item equipped. Reading the assigned keys and mouse
button directly worked in the probe.

**Chat sender and timestamps.** Checked in the installed game code on
2026-12-14. The core uses `SY` for replies and suppresses input
echo. `MyAPIUtilities.ShowMessage` passes the sender and text to
`MyHud.Chat.ShowMessage`. In `MyHudControlChat`, the game reads
`ShowChatTimestamp` once for the whole message list, draws the time
when enabled and appends the sender separator itself. The standard
chat path has no per-message timestamp switch. The built-in
`/timestamp off` and `/timestamp on` commands in `MyChatCommands`
save that player's preference for all chat.

The scripted and coloured paths (`MyVisualScriptLogicProvider.SendChatMessage`
and `SendChatMessageColored`) also reach `MyHudChat.ShowMessage` through
`multiplayer_ScriptedChatMessageReceived`. `IMyUtilities.SendMessage` sends
to global chat in multiplayer and would expose private replies. None
of these paths skips the timestamp. A short multiline reply can use
one local `ShowMessage` call with embedded `\n`. The chat control draws
the timestamp and sender once per item, then `MyRichLabel.Append`
splits the body into lines. `CommandWire.TryUnpack` separates
the ticket at the first newline and preserves later newlines in the
body, so grouping reply lines needs no change to the packet format.

Built in phase 6, task 8: `/sy help`, `/sy theme <id> [seed <n>] [at <x> <y> <z>]` and
`/sy structure <id> [seed <n>] [at <x> <y> <z>]`. Built in phase 7, task 8: `/sy clusters
[within <metres>]` and `/sy repeat <cluster id> [here | at <place>]`, and for the three
commands that take a place, `at <GPS entry>` and `here` (below). Phase 8
added `/sy director [on | off]`. These are the six commands currently
accepted by `AdminCommands.TryParse`. The [measurement tool](#measure-command-design-9)
is still at the design stage.

- **Path of a command.** `CommandClient` exists wherever a player can type (not on a dedicated
  server). It hears every typed line through `MyAPIGateway.Utilities.MessageEntered`, takes
  those that start with `/sy` as a word of their own out of the chat (`sendToOthers = false`),
  and passes the original text to `SendMessageToServer` on 21337.
  `CommandServer.Receive` receives the sender ID. The session returns
  each body with targeted `SendMessageTo` or calls `Show` directly
  for a local player on a host.
- **A message is a ticket, a line break and the text, as UTF-8** (`CommandWire`). The
  ticket is a random number the client makes up for its session; the server sends it back
  with each answer except the fixed refusal. `fromServer` is not
  enough: by the game's code a client's `SendMessageToOthers` is passed on by the server,
  and the other clients' handlers get it with `fromServer` true. So without the ticket a
  changed client could make every other client show any text as the engine's.
- **Who may:** `IMySession.IsUserAdmin(sender)`, asked on the server before anything of the
  message is read. An offline human player with a nonzero id is the
  owner. The dedicated server's local sender zero is refused, as the
  `signal-session` case verified. Whoever is no admin
  gets one line and one line in the server's log, once in a session; after that their
  requests remain silent even across reconnects. A promotion takes
  effect on the next request.
- **When the engine is not running** (its start failed, which the server's log says), the
  server still has its message handler: an admin's command gets the one line `the Scrapyard
  engine is not running in this session; the server's log says why`
  (`ScrapyardSession.NotRunning`), sent back with the message's ticket. Anyone else gets
  nothing. Before the phase 7 review such a command was not answered at all. Run by no
  test: the cases run on a server whose engine started.
- **The handler is registered in the first update,** not in `LoadData`: the game takes
  message handlers only on its update thread.
- **Ids.** `Mod/Id`, or the bare id when one mod has it; case counts. An id nothing has
  gets the content log's error for it when one was written and is not used (a theme whose
  faction is missing), else the list of what there is.
- **A structure alone** (`ClusterRoll.RollStructure`) is the anchor of a cluster without a
  theme, with what its own slots bring. Its grids belong to the faction its mod's
  `Defaults` name as `Owner`; without one the command is refused.
- **Where.** `at`, or ahead of the sender (`SpawnPlace.Ahead`): from
  `IMyPlayer.GetPosition()`, the way the controlled entity faces along the ground, as far
  as the anchor's box reaches from its pivot plus 10 m, so that the anchor stays 10 m away
  whichever way the planner turns it. A theme's other pieces may still come to lie around
  the sender. The sender is what they control (their character, or the cockpit they sit
  in), not their spectator camera, and nothing for a dead player. Decided by Hendrik in
  the try-out: at first the anchor came exactly where he stood, which is no use for
  looking at it. The place must be within
  1000 m over the highest ground of the planet `MyGamePruningStructure.GetClosestPlanet`
  gives. The site is used as given.
- **Replies.** `Farm (ScrapyardExample), seed 110, at <x> <y> <z>` at once, with 17
  digits (`"G17"`; `"R"` does not always give a number back as it was on .NET Framework,
  about one coordinate in 180,000). The callback gives a rejection or
  one summary such as `Cluster #7 spawned (15 of 16 pieces)`. Omission
  counts and the first failure follow on separate rows as applicable.
  Zero additions give no cluster ID.
- **World settings** (`GameSetup.Warnings`, logged as `Scrapyard: warning: …` at load on the
  server): trash removal on, unsupported stations on, `ResetOwnership` on,
  `EnableSelectivePhysicsUpdates` on. `ResetOwnership` works for one load only: by the
  game's code blocks lose their owner while the save is read, and `MySession.LoadWorld`
  then switches the setting off, so nothing spawned afterwards is touched. What the
  engine spawned before that load is.
- **Smaller things.** A line of chat for one player: `MyVisualScriptLogicProvider.
  SendChatMessage(..., playerId)` goes to every client and is filtered there, and its
  `playerId` is an identity id; `ShowNotification` goes to one. The engine sends its own
  message and shows it with `MyAPIGateway.Utilities.ShowMessage` on the client. Built-in
  chat commands are handled before `MessageEntered` is raised. A player for a Steam id:
  `IMyPlayerCollection.TryGetIdentityId`, or `GetPlayers` with a filter.
- **Limits as built.** "Ahead" is measured from the block the admin controls, not from the
  grid it is part of: from the cockpit of a large ship the anchor can come inside that
  ship. An id that contains a double quote can't be typed. The refusal for a non-admin
  comes without a ticket; a client shows it only as the first answer to a command it sent.
  The ticket is two draws of one `Random`, so 32 bits at most, not the 64 its length
  suggests. A message the server can't unpack (over 2000 bytes, no line break) is logged
  and gets no reply; a reply over 2000 bytes is dropped by the client.
- **In-game case `commands-spawn`** runs as sender 0 with `at` and
  supplies its own admin check. The separate player tests exercise
  the chat hook. In an offline world `MySession.GetUserPromoteLevel`
  grants owner to nonzero player ids. The local dedicated sender is zero
  and has no promotion in the test world. Its first real request gets
  `AdminsOnly` without a ticket and repeats are ignored.
- **`/sy clusters [within <metres>]`** (phase 7). The live records of the session's table
  whose centre (`ClusterRecord.Centre`, the ground at the site) lies within the distance of
  the admin (default 10000 m, `ClusterList.DefaultWithin`), nearest first, at most 10, one
  line each. Totals come first, for example `4 live, 1 ended within 10000 m`.
  A row reads `#3: Farm (ScrapyardExample), seed 110, 16 grids, 12 counting, 523 m NE`
  with `, placing` at the end while its job runs. A
  structure spawned alone is named by its structure. `grids` is how many grids the record
  has; `counting` how many of them count by the table's rule (`ClusterTable.Counts(record,
  grid)`: ownable and not claimed, or any grid in a cluster of unownable grids only), so a
  claim shows as one fewer. The distance is the straight line, in whole metres; `n live`
  counts every live record within the distance, also those past the tenth; `m ended` the
  ended entries within it. Extra records get a separate count such
  as `2 more omitted (nearest first)`. The summary gives the requested
  distance in the shortest form that reads back as the
  same number (format `R`): as typed, `10000` or `2.25`, and with an exponent only below
  0.0001 or from 1e15 on (`within 1e-30` gives `within 1E-30 m`, `within 1e308` `within
  1E+308 m`; run in Windows PowerShell, .NET Framework). `within` takes any finite number
  above 0. Records at the same distance are listed in the order of their ids. A live
  record whose centre is not a finite number, which only a hand-edited save gives, is in
  no distance, so it is not in `n live` within it, and is not listed; it is named in a
  warning such as `2 omitted (invalid centre): #4, #7`. The server
  or a test (sender 0) sees totals and every live record in opening
  order. A player without a position sees totals, the first 10 records,
  any omitted count and `No position. Oldest first, no distances.`
  A supplied range adds `Range ignored.` The argument to `within`
  must be a number above 0 in metres; anything else after `clusters` is refused. The lines are made
  in the engine (`ClusterList`, unit-tested) over a copy of `ClusterTable.Live`.
- **The bearing** is one of N, NE, E, SE, S, SW, W, NW: the direction from the admin to the
  cluster's centre along the ground at the admin's place (the offset with its part along
  the admin's up taken out), clockwise from north. Up is away from the centre of the planet
  `MyGamePruningStructure.GetClosestPlanet` gives for the admin's place. The game does not
  turn planets (from the world to a planet's own frame is the shift `MyVoxelCoordSystems.
  WorldPositionToLocalPosition(PositionLeftBottomCorner, …)` alone), so every planet's axis
  is the world's Y. The game shows no compass and names neither pole north.
  - **North is the pole at world -Y, by choice** (phase 7 review): that is where the mod
    HUD Compass (Steam workshop 1469072169), which players read their bearings off, puts
    its N. Read in its `Data/Scripts/Zkillerproxy/Compass/Client.cs`, `Client.Draw`: a
    comment calls `PlanetCenter + (0, AverageRadius, 0)`, the +Y pole, north, but the
    direction it shows as N is `PlayerRelativeNorth = (a × d) × d` with `a` the player to
    that pole and `d` the player to the centre, which is `d (a·d) - a |d|²`: along the
    ground, away from the +Y pole. It turns the player's forward and that direction by
    `CreateRotationFromTwoVectors(up, (0, 1, 0))`, takes `Vector3.GetAzimuthAndElevation`
    of both (azimuth from -Z, growing towards -X), and draws the letters at `Compass =
    (forward - north)/π - 1` plus each letter's offset, N at -1 and E at -0.5: N in the
    middle when the player faces that direction, E in the middle a quarter turn to the
    right of it. So the mod's E is the right of one who faces its N (`Forward × Up`), as
    the list's east is. Read, and replayed in a unit test
    (`TheBearingIsThePointHudCompassShowsAheadOfOneWhoLooksThatWay`, which does the mod's
    arithmetic for four places on two planets and 45 directions along the ground from each,
    and finds the list's point is the letter nearest the middle wherever that letter is
    not near the edge to the next one; over 100 directions are compared). Seen by Hendrik on 2026-12-11 with the list as first built, when
    north was +Y: the list said SE for a cluster the compass showed to the NW; a unit test
    holds that case (`WhatTheListCalledSouthEastHudCompassPutToTheNorthWest`). The bearing
    with north at -Y is not yet seen in the game.
  - What the game itself has: its latitude for material rules is the Y of the direction
    from the centre (`MyPlanetMaterialProvider`: `ps.Latitude = ps.Gravity.Y`, with
    `Gravity` the local position over its length), so it counts towards +Y, the list's
    south. Its longitude (the same `ComputeSurfaceProperties` takes `(-Gravity.X,
    -Gravity.Z)` normalised and gives its second part, or 2 minus it where `Gravity.X` is
    below 0) is 0 at +X, 1 at -Z, 2 at -X and 3 at +Z, where it jumps back to -1. At +X the
    list's east is +Z, so the longitude falls towards the list's east. Read, not run; the
    game shows neither to a player.
  - The engine's own map frame (`MapFrame`) has no north: its forward is
    `CalculatePerpendicularVector(up)`, which is of no use to a player. No bearing is given
    at a pole (where the sine of the angle between up and the axis is below 1e-6, a number
    without a unit: about 6 cm from the pole of a planet of 60 km), with no planet, for a
    centre less than 1 m away along the ground, or for a place or an up that is not a number
    (NaN or infinite); the line then has the distance alone.
- **`/sy repeat <cluster id> [here | at <place>]`** (phase 7) plans the record's theme, or its
  structure when it has no theme, with the record's seed, at the record's `Site` (as it was
  given to the planner) or at the place given, and goes on as `/sy theme` and `/sy
  structure` do: the same owner, the same planet check, the same replies
  (`(NPC-SY) KCLang Truck #03 (ScrapyardExample), seed 5, at <x> <y> <z>`, then `planned …`
  and `spawned …`). The record's keys are full keys (`Mod/Id`), which the lookup takes as
  they are: a theme or structure the content no longer has gets the lookup's own error
  (`there is no structure 'ScrapyardExample/(NPC-SY) KCLang Truck #03'. There are …`).
  For a missing or ended ID, the reply points to `/sy clusters` and
  explains when to [check the world log](#recreating-an-ended-cluster). The id
  must be a whole number from 1 up; a seed can't be given (`'seed' is not understood: at
  <x> <y> <z>, at <GPS entry> or here`). A record that names neither theme nor structure, which only a damaged or
  edited save gives (`TableText` reads a cluster line with both key fields empty), gets
  `the record of cluster <n> names no theme and no structure, so it can't be repeated`. A
  record whose site or centre is not a finite number (only a hand-edited save gives one)
  gets `the record of cluster <n> has a site or a centre that is not a finite number, so it
  can't be repeated`, with `here` or `at` too: the planner is never given such a site, and
  the list could not say where the cluster was (phase 7 review; a step of
  `commands-spawn`). At
  the record's own site with the cluster still standing, the new cluster comes into the
  old: that is what was asked for. Run in `commands-spawn`: the truck
  spawned alone with seed 5 is listed as cluster 1 with `1 live, 0 ended`, and its repeat
  about 180 m away has a new record with the same structure and seed and the new site. Both
  trucks are measured in the update after their job ended, at the same age: a loose piece
  settles afterwards (measured against the settled first truck, the wheelbarrow on its
  roof was 0.42 m and 62.6 degrees off on the map). The truck stands on the map of its own
  site where the first stands on its own, 0.0649 to 0.0653 m and under 0.001 degrees off
  over four runs (allowed 0.2 m and 0.1 degrees); the 6.5 cm is the grid's origin, which is
  above the ground, over ground that slopes another way at the other site. Every other
  grid is held against its truck, as on a map a grid high on the truck moves with that
  slope: the wheelbarrow was 0.0001 to 0.0056 m and under 0.001 degrees off (allowed
  0.05 m and 0.1 degrees). A repeat without `at` is planned at the first's site exactly and
  spawned into it. A record without keys gets its line. The case works on a table, a
  tracker and a runner of its own, made again before the truck, since the Farms before it
  leave ended entries; `/sy help` and `/sy clusters` also go through the session's own
  server, which spawns nothing.
- **Run by hand, 2026-12-11** (phase 7, task 8, step 5): Hendrik ran the plan's list in
  single-player with a client and reported it a success in every step: a claim and its
  end, a cut, a paste, a repeat, save and load, Save As, a new world after another in the
  same process, and the first world again. He reported no further detail. Typing
  coordinates for a repeat was found a nuisance, which is where `here` and the GPS entry
  below come from.
- **Run by hand, 2026-12-11, later** (after task 8): Hendrik tried `/sy repeat` with `here`
  and with a GPS entry pasted into the game's chat box, and reported that both work. He
  found the bearing of `/sy clusters` the opposite of what HUD Compass showed; that is
  what moved north to -Y (above). The corrected bearing he has not yet seen.
- **Places that need no typing** (phase 7, task 8, step 7). `/sy theme`, `/sy structure` and
  `/sy repeat` take `here` or `at <place>`, where a place is `<x> <y> <z>` or a GPS entry as
  the game copies it, pasted as it is: `/sy repeat 3 at GPS:My old base:-45123.5:14700.25:
  -2160.125:#FF75C9F1:`. The help says `[here | at <place>]` on each of the three lines and
  `A place is <x> <y> <z>, or a GPS entry as the game copies it, pasted as it is` on its
  last.
  - **The GPS entry as the game writes and reads it** (read, Sandbox.Game.dll). The GPS
    screen's copy button calls `MyGps.ToClipboard`, which writes `MyGps.ConvertToString`:
    `GPS:<name>:<x>:<y>:<z>:<colour>:`, each coordinate `double.ToString(CultureInfo.
    InvariantCulture)` and the colour `ColorDefinitionRGBA.Hex`, `#AARRGGBB` (the default
    `#FF75C9F1`). Its paste button (`MyTerminalGpsController.OnButtonPressedNewFromClipboard`)
    and every chat line from another player (`MyGpsCollection.ParseChat`) go to
    `MyGpsCollection.ScanText`, which takes the matches of `GPS:([^:]{0,32}):([\d\.-]*):
    ([\d\.-]*):([\d\.-]*):(#[A-Fa-f0-9]{6}(?:[A-Fa-f0-9]{2})?):` in the text and, when
    there is none, those of the same without the colour; it parses each coordinate with
    `double.Parse(…, CultureInfo.InvariantCulture)`, rounds it to two decimals and skips a
    match whose numbers don't parse. `ParseOneGPSExtended`, which the GPS screen does not
    use, takes the same with `(.*)` after it and keeps what follows the colour as more
    data. So the game reads an entry as `GPS:` in capitals, a name of
    up to 32 characters without a colon, and three coordinates of digits, points and minus
    signs, each ended by a colon; what follows the z's colon it does not need.
    `MyGps.PositionToPasteAbleGpsFormat` writes `GPS:<name>:<x>:<y>:<z>:` with one decimal,
    for logs. On .NET Framework `ToString` writes 15 significant digits, and a coordinate
    whose size is below 1e-4 (but not 0) or from 1e15 with an exponent (`9.9E-05`, run in
    Windows PowerShell), which the game's pattern does not read back.
  - **As built.** The engine reads that and nothing looser: after `at`, a word that starts
    with `GPS:` is an entry. In one way it is stricter: the entry must begin the word after
    `at`, where the game's pattern is not anchored and finds an entry anywhere in a text
    (`GPS:a:1:2:3:` inside `GPS:GPS:a:1:2:3:`, which the engine refuses). The chat line is
    split into words at white space, so an entry's name with spaces would fall apart: after
    an unquoted `at`, a word that starts with `GPS:` and has a colon within 32 characters
    of it runs to that colon, spaces, tabs and all, and from there to the next white space
    as any word does. An entry in quotes is read too. The coordinates must be digits, points
    and minus signs and parse as the game parses them (`NumberStyles.Float |
    AllowThousands`, invariant); a number too large for a double is refused, as `TryParse`
    on .NET Framework gives false for it (run in Windows PowerShell). They are not rounded:
    the site is the entry's point as written. What follows the z's colon up to the next
    white space (the colour, or more) is part of the entry's word and not read, as the game
    does not read it: text glued to an entry without a space goes with it, so
    `…:#FF75C9F1:seed 5` takes no seed and `…:3:here` is no `here`. Errors, each followed
    by `. /sy help`: `at needs a GPS entry as the game copies it,
    GPS:<name>:<x>:<y>:<z>:, or three numbers.` and then `Its name, after GPS:, runs past
    32 characters or has no colon after it` (the word is not quoted: past 32 characters it
    ends at the name's first space), `'GPS:My Base:1:2:3' ends before the colon after its
    z`, or `Its y, 'two', is no number`. Three numbers that are none: `at needs three
    numbers after it, x, y and z, or a GPS entry as the game copies it:
    GPS:<name>:<x>:<y>:<z>:`; so does `gps:` in small letters, which the game does not read
    either. Elsewhere than after `at`, `GPS:` starts a word like any other.
  - **`here`** is a few metres ahead of the one who typed, placed as `/sy theme` and `/sy
    structure` place a cluster with no place given (`SpawnPlace.Ahead`, above). For those two
    it is what they do anyway; for `/sy repeat <id> here` it is the reason for the word,
    since a repeat without a place is at the record's own site, as before. Without a place
    of the sender's, after the record, the content and the faction were found: a theme or
    a structure, with `here` or without a place, gets `you have no place in the world, so
    the command needs one: at <x> <y> <z> or at <GPS entry>` (the server itself, sender 0,
    or a player not in the world) or `you control nothing in the world, so the command
    needs a place: at <x> <y> <z> or at <GPS entry>`; one text serves both, as the command
    needs a place in either. A repeat with `here` needs no place, so it gets the same first
    half and then `so here has no place for you: give at <x> <y> <z> or at <GPS entry>, or
    no place for the cluster's own site`. `here` and `at` together: `here and
    at are both given: the place is one or the other`; `here` twice: `here is given twice`;
    an id `here` must be quoted, as `seed` and `at` must. Anything else in the place of an
    option: `'<word>' is not understood: seed <number>, at <x> <y> <z>, at <GPS entry> or
    here` (without the seed for a repeat).
  - **Run in `commands-spawn`:** a repeat of the truck at `GPS:Repeat site <n>:<x>:<y>:<z>:
    #FF75C9F1:`, the coordinates written as `MyGps.ConvertToString` writes them, spawns the
    truck again with a new record whose site is the entry's point; `/sy theme Farm here`,
    `/sy structure "(NPC-SY) KCLang Truck #03" seed 5 here` and `/sy repeat <id> here` from
    sender 0 each get their no-place line and bring no grid. `here` with a place, the line
    for one who controls nothing, and a GPS
    entry pasted into the game's chat, are run by no test: the case has no player. Hendrik
    tried `here` and a pasted GPS entry by hand on 2026-12-11; both work (above).

- **`/sy director`, `/sy director on`, `/sy director off`** (phase 8 task 9). The status
  only reads (`DirectorStatus.Lines`): asking makes no record, draws no number and logs
  nothing but the command's own audit line. The switch answers with just `Director on` or `Director off`.
  Without a director (it failed to start) all three answer `the director is not running
  in this session`. A restart restores the world setting.
  - **The lines.** `Director on, 1 in flight` or `Director off`. A
    job: `job 1 for P7, seed 534011718, queued`; with a theme `job 1 for P7,
    Camp (T), seed 534011718, 4 of 24 candidates tried`, `…, spawning`, `…, spawned,
    finishing`, `…, failed, finishing` (the last two for a job its callback has ended and
    the director has not taken out yet). A player: the name, then facts side by side,
    `P7: in a safe zone, 300 of 6000 m from the travel point, first attempt free, attempt
    open, waiting for a placement slot, retry not before 1 s, cooldown 2 s, last: another
    placement is in flight`. Metres are rounded down, seconds up; the retry is a lower
    bound, as the attempt comes at the player's next evaluation after it. A connected
    player without a record: `P7: new to the director, first attempt free`. One who is
    not connected: `50, offline: no travel point, first attempt free`. At most eight
    players: the one who typed, the other connected ones by identity id, then records of
    players who are not connected; then `and <n> more`. `No players`. Themes:
    `Themes (spawns/attempts): Camp (T) 1 of 1, …` in ordinal order, at most 20 lines,
    then `and <n> more themes`, or `No themes tried`. When both are
    empty, combine them as `No players or theme attempts`.
  - **The wire.** A message is 2000 bytes with the 16-character ticket and its separator,
    and a client drops a longer one without a word. So every status line is at most 1900
    bytes of UTF-8, cut at a character (never inside a surrogate pair) with `…`, theme
    lines broken between two themes; control characters, U+2028 and U+2029 become a
    space. The 1900 is the status's own choice of where to break its lines.
  - **Every answer of every command is fitted to the wire** (`4fabfab`, 2026-12-13).
    Before it, an error that repeated a pasted word (`/sy <word>` with 1900 characters:
    2011 bytes with the ticket, `/sy repeat <word>` 2040, nine shapes reproduced) or a
    lookup beside long content names passed the 2000 bytes, and a remote admin got no
    answer. `CommandServer.Run` wraps the reply, so every body, a late one from a
    spawn or a plan too, goes through `CommandWire.Fit(line, CommandWire.MostLineBytes)`:
    the room is `MostBytes` less the ticket (`TicketLength` 16, which `NewTicket` uses)
    less the line break, 1983 bytes; a longer line is cut at a character and ends in
    `…`, so it loses its end, for a lookup the tail of the listed keys. The host is
    shown the same fitted text. The only lines that do not pass there are two short
    fixed ones (admins only; not running). The parser's errors repeat a wrong word cut
    to 40 UTF-16 units (`AdminCommands.Echo`), which changes their text only for a word
    longer than that. **An id of content is repeated whole**, typed or from a record:
    a cut at 200 units was built and taken out again, as two records of `/sy repeat`
    whose keys differ only past it got the same error, and the `…`, two bytes more than
    the character it replaced, could cost a complete answer the end of a listed key.
    The first try, a fit at 1900, cut answers of 1901 to 1983 bytes that had arrived
    whole before. Everything else is byte for byte as before: 3330 answers compared
    with the build before it. Measured in the game with the ticket: `/sy theme` with a
    1900-character id 2000 bytes (2009 unfitted), `/sy structure` with an id of 200 `€`
    and ten keys listed 1073. A ticket that is not the engine's own 16 ASCII characters
    can still pass the limit; the engine's client makes no such ticket. **Shown by no
    test:** an over-long `spawned … : <failure>` line and an over-long line from a
    caught error (both go through the same wrapper; making them long means breaking
    something on purpose).
  - **The game's compiler and a disposed iterator.** A test case that disposed its own
    suspended iterator at clean-up unbalanced the profiler and watchdog counters the
    game injects into script code: every `yield` counts as leaving and entering the
    method, and the disposal counts one more leaving. A case clears the reference and
    does not dispose it.
  - **Read in the game:** `MyAPIGateway.Players.TryGetIdentityId(steamId)` looks the id up
    with serial 0 in a table that also holds players who are not connected, and gives 0
    when it finds none (the server itself). The chat field takes 4096 characters with
    Steam's networking (read, phase 8 review: the field asks the networking service;
    EOS gives 128 and the null service 512). The
    game's rich label breaks a line at LF and CRLF, not at U+2028 or U+2029. Network
    messages and chat are processed before the session's update, so a command does not
    meet the director in the middle of a run; the status reads players and planets
    through the same `GameDirectorWorld` and its lists.
  - **The session** makes the director before the command server, each in its own guard:
    a director that fails leaves the commands, a command server that fails unloads the
    director again.
  - **Run:** `DirectorStatusTests` and `AdminCommandTests` (the lines written out; 88
    mutations over two review rounds, the surviving ones given tests or shown equivalent);
    `commands-spawn` checks the idle status as one multiline answer.
    A counting world shows that status reads the players once, that
    the switch skips that read and that a player with a travel point
    needs one planet lookup.
  - **Run by hand** by Hendrik in single player on 2026-12-13: status, off and on and
    three director spawns (each a Farm, spawned within about a second of the pick) were
    fine. The director then refused with `the area is full (12 of 10)`: two live clusters
    and ten ended ones from earlier sessions of that world, still within the memory of
    ended clusters. That count is of clusters, live and ended, whoever placed them, the
    commands' among them. He set the memory from an hour to ten minutes (*Grid ownership
    and tracking*). The world had trash removal on, which the mod warns about at load.

## Planet physics and dynamic grids (design §6.1, §10)

- The planet builds terrain collision around dynamic entities only every 10 frames
  (`MyPlanet.UpdateAfterSimulation10` → `UpdateFloraAndPhysics` → `UpdatePlanetPhysics`), in
  sectors of 1024 m. Static grids don't make it build one. A dynamic grid added at ground
  level where no dynamic grid has been has no ground under it for up to 10 frames. (The
  hold below measured 2 to 13 ticks until rays met ground: the sector, and then the mesh of
  the cells under the piece. The three ticks over ten are not explained.)
- Sectors are made around clusters of dynamic entities, each box grown by 32 m, and
  around what the local player controls. The second is why the sinking does not show in a
  single-player try-out near the player.
- A physics sector is kept while any non-static physics entity is in it, or a powered static grid
  (`MyPlanet.UpdateAfterSimulation100`). Each spawned vehicle or dumpster therefore keeps a
  roughly 1 km sector of planet physics alive on the server. By the code a sleeping grid
  holds its sector too: both tests ask whether the body is fixed, not whether it is active.
- `MyPlanet.PrefetchShapeOnRay` is public but returns false at once while the planet has made
  no sector in this session (`m_physicsShapes == null`), so it can't be what makes the first
  one. After the first it creates the sector for the ray the way the 10-tick update does.
  It refuses a ray longer than `PrefetchShapeRayLengthLimit` (15000 m), creates the sector
  on the game thread, and a sector with no dynamic entity in it is removed again within 100
  frames. A call to it compiles in the mod (*Creating grids*, phase 6 spike); it was not
  tried in a game. A prefetch when a piece is started could make the hold below end at
  once, and is not needed with it.
- **Measured (phase 6, task 7, dedicated server with no player, two runs, the same places in
  both).** One piece at a time, each on ground two kilometres from the last, planned by
  `PieceStand` so that its bottom is on the highest ground under it, each at another point
  of the planet's ten ticks, watched for 180 ticks:

  | Piece | Attempts | Over 0.05 m down after 10 ticks | Moved over 1 m | Worst |
  |---|---|---|---|---|
  | dumpster, as the game adds it | 50 | 17 | 6 (1.1 to 7.0 m, 4 of them turned over) | 7.0 m, 158° |
  | dumpster, held (below) | 50 | 0 | 0 | 0.38 m, 2.2° |
  | wheelbarrow, as added | 16 | 9 | 0 | 0.08 m, 11.0° |
  | wheelbarrow, held | 24 | 0 | 0 | 0.08 m, 11.1° |
  | harvester, as added | 12 | 12 | 4 | 1.05 m, 9.3° |
  | harvester, held | 20 | 12 | 1 | 1.40 m, 10.0° |

  A piece that was not held fell up to 0.16 m into the terrain and was pushed out when the
  collision came; a dumpster is thrown by that, a wheelbarrow is not. No piece lost a
  block in these series. The wheelbarrow lies at 11° held
  or not: it comes to rest on its legs. The harvester goes 0.7 to 1.4 m down and leans 6 to
  10° held or not: it settles into its wheels, which the hold does not change.
- **The hold (`PieceHandle.Hold`, called by the factory each tick).** A piece with no static
  grid that is not pinned to a parent is held from the tick its grids come: every tick each
  grid is set back to the matrix it came with and its velocities are set to zero, until
  rays from 10 m over to 10 m under the bottom of its box, at the pivot and at the four
  corners, all meet a voxel entity (`MyAPIGateway.Physics.CastRay`). Held pieces were let go after 2 to
  13 ticks. After 60 ticks a piece is let go all the same, with a line in the game log;
  that was never reached with a grid in the world, and what the piece does then is not
  tested. A pinned piece does not wait for ground: it lies on its parent's grid, which has
  collision.
  Not covered: a loose piece pinned beside its parent instead of on it, and parts that the
  game splits off a held piece a frame after it came (measured in *Pieces that meet the
  ground (phase 11a)*).
- **Held for a child (phase 8 task 2, as built).** Every piece without a static grid, a
  plain pinned one too, keeps the matrices its grids came with. `Hold()` puts them back
  while its ground is still looked for (as above, only pieces that are not pinned, at most
  60 ticks, the line in the log once when that wait ends) **or** while its job says
  `KeepHeld`. `SpawnJob.Step` sets `KeepHeld` on every Started or Added piece, from the
  step that starts it: true while a piece pinned on it, directly or through other pinned
  pieces, is still Waiting or Started; a scattered or ground-pinned child holds nothing.
  `Cancel` sets it false on every piece it does not discard. It is set from the start, not
  from the step that sees the piece in the world: the factory's update comes first in a
  tick, and a piece that found its ground in the tick it came would be let go for a tick
  before the job could keep it. A piece told to stay after it was let go goes back to
  where it came, not to where it has moved since; the factory takes it up again
  (`PieceFactory.Reopen`). A job with no pinned piece never sets it true, so the hold for
  the ground is as before (`loose-pieces-rest` measured as before: 0.01 m lowest, 0.04 to
  0.05 m moved, 10 of 10 without collision).
- A truck held this way for 120 ticks, and one held while its wheelbarrow came 90 ticks
  late, stood as well as one let go at once; at one site, on a slope of 14.3°, the truck broke
  as the planet's collision came, held or not (phase 8 task 1, *Director*). It stood on a
  tree there (phase 11a).
- **A loose piece held clear of the ground** (phase 8 task 2 step 5, a throw-away case,
  run, nine server runs, measured only; nothing was built). The truck alone (the anchor of
  the seed-5 plan) at the 14.3° site of task 1 (angle 2.585 of the spike's curve, pivot
  -50877 -12313 31657) and at two sites where it stands (2.655, 12.0°; 2.305), spawned
  lifted along its up by 0, 0.05 and 0.1 m, held there by `PieceHandle.Hold` until its
  rays met the ground (1 to 11 ticks), then let go; the dumpster at the two good sites,
  60 m or more off the truck's spot. Each spawn waited until 150 ticks after the last
  sweep and until a ray at its pivot met no collision. The lift that came first at each
  site was rotated over the runs, and in three of the nine runs the bad site came after
  the good ones. Speed and turn rate are the most in the 80 ticks after it was let go;
  the rest is 300 ticks later, against the unlifted planned place.

  | Piece, site | Lift | Spawns | Blocks lost | Most speed, turn rate | At rest |
  |---|---|---|---|---|---|
  | truck, 14.3°, first at the site in its session | 0 m | 3 | 65, 28, 49 | 4.4 to 6.9 m/s, 1.1 to 2.6 rad/s | 0.28 to 0.97 m off, 2.5 to 5.2° |
  | | 0.05 m | 3 | 24, 8, 56 | 1.3 to 4.4 m/s, 0.8 to 3.0 rad/s | 0.13 to 2.54 m, 2.8 to 15.6° |
  | | 0.1 m | 3 | 64, 2, 18 | 1.2 to 4.3 m/s, 1.0 to 1.5 rad/s | 0.14 to 0.33 m, 1.3 to 4.6° |
  | truck, 14.3°, later in the session | 0 m | 6 | none | 0.47 to 2.1 m/s, 0.22 to 0.67 rad/s | 0.10 to 0.54 m, 2.1 to 7.9° |
  | | 0.05 m | 6 | none | 0.54 to 2.3 m/s, 0.21 to 0.49 rad/s | 0.10 to 0.39 m, 2.3 to 9.7° |
  | | 0.1 m | 6 | none | 1.1 to 2.6 m/s, 0.32 to 0.75 rad/s | 0.12 to 0.55 m, 2.1 to 9.1° |
  | truck, the two good sites | 0 m | 18 | none | 0.33 m/s, up to 0.15 rad/s | 0.007 to 0.026 m, up to 1.07° |
  | | 0.05 m | 18 | none | 0.49 to 0.74 m/s, up to 0.21 rad/s | 0.012 to 0.027 m, up to 1.04° |
  | | 0.1 m | 18 | none | 0.49 to 0.75 m/s, up to 0.18 rad/s | 0.010 to 0.029 m, up to 1.04° |
  | dumpster, the two good sites | 0 m | 12 | none | 0.33 m/s, up to 0.07 rad/s | 0.032 to 0.038 m, up to 0.68° |
  | | 0.05 m | 12 | none | 0.33 m/s, up to 0.19 rad/s | 0.035 to 0.043 m, up to 0.72° |
  | | 0.1 m | 12 | none | 0.33 to 0.66 m/s, up to 0.41 rad/s | 0.037 to 0.043 m, up to 0.74° |

  - **The lift does not keep the truck whole.** At the 14.3° site the first truck of a
    session broke in 9 of 9 runs, whatever its lift, and whether it was the session's
    first truck or came after six at the good sites; every later one there, with the
    collision gone again by the ray at its pivot, lost nothing (18 of 18), at any lift.
    What the later ones have that the first had not is the first one's crater (below;
    by phase 11a more likely that the tree was gone).
  - At the good sites the lift only makes the landing faster (the truck 0.33 m/s let go
    at 0 m, 0.49 at 0.05 m, 0.69 at 0.1 m) and changes nothing of where it rests. The
    dumpster rests 0.03 to 0.04 m off at every lift.
- **Why only the first truck there breaks.** The cause was found in phase 11a: a tree in the
  truck's box (*Pieces that meet the ground*). What follows is the older investigation, which
  did not look at trees (phase 8 task 2, after step
  5: read in the decompiled game, then run with a throw-away case, 25 server sessions, the
  suite cut to that case; the truck at the 14.3° site as the first spawn there in each
  session, then a second one there once the planet had removed its sectors).
  - **Run: the first truck digs the ground, and the later ones lie in the hole.** The
    planet's stored content in a box of 14 m around the pivot (`IMyStorage.ReadRange` at
    LOD 0 into a `MyStorageData`, summed) fell from 433504 to 433170 in the tick after the
    collision came and to 430605 in the tick the first blocks went (tick 16 after the
    truck came), and stayed so for the session; the stored surface under the box
    (`MyVoxelBase.GetIntersectionWithLine`, 0.5 m grid) went from 0.007 to 0.104 m under
    the box's bottom to as deep as 0.92 m. The second truck, spawned after the sectors had
    gone and come back (same entity ids), met the dug shape from its first tick and lost
    nothing in every session. Nothing else is kept: no cache of shapes and no sector
    outlives its last dynamic entity. **So "first in a session" is "first on the
    undamaged ground"**; the test world is copied fresh for every run. In a real world the
    crater is in the planet's storage and so in the next save.
  - Read, where the crater comes from: `MyGridPhysics.BreakAtPoint` (a Havok break-off
    point whose separating velocity times the smaller mass is over 21000) calls
    `PerformDeformation`, which on a grid of more than 10 blocks queues `GRID_DESTRUCTION`
    explosions (`EnqueueExplosion`); `UpdateExplosions` calls `MyCubeGrid.PerformCutouts`,
    which cuts spheres out of the voxels (`MyVoxelGenerator.CutOutSphereFast`) when the
    world's `EnableVoxelDestruction` is on (the default, and on in the test world).
    `MyGridPhysics.BreakLogicHandler` returns `DoNotBreakOff` against any voxel entity when
    it is off: with it off no grid breaks on the ground at all.
  - Run, the variants (each as the first truck at that site in its session; the same build
    with the trace; the runs of a and of d gave the same numbers to the millimetre, those
    of b, c and e did not):

    | Variant | Sessions | Blocks lost | First block lost, tick after arrival | Most speed, turn rate | At rest after 300 ticks |
    |---|---|---|---|---|---|
    | a: as the engine does (held until the rays find ground, let go) | 5 | 19 to 20 | 16 | 1.88 m/s, 1.51 rad/s | 0.29 m off, 5.2 to 5.3° |
    | b: `PrefetchShapeOnRay` on 18 lines through the footprint, every tick from 60 ticks before the start until it came | 4 | 21 to 68 | 4 to 8 | 1.8 to 12.8 m/s, 1.5 to 4.9 rad/s | 0.11 to 6.9 m off, 0.3 to 18.8° |
    | c: a dumpster set down on the truck's place first (it stood, lost nothing, dug nothing), swept, then the truck | 4 | 13 to 90 | 2 | 2.1 to 5.9 m/s, 1.4 to 3.6 rad/s | 0.44 to 1.12 m off, 1.5 to 26° |
    | d: as a, then held 30 ticks longer where it came after the rays found ground | 4 | 23 | 14, while held | 3.87 m/s, 1.51 rad/s | 0.30 m off, 9.8° |
    | e: spawned 0.1 m over its place and held there (the lowering of the case did not start, a fault in it) | 4 | 3 to 18 | 14 to 18, while held in the air | 4.7 to 18.9 m/s, 2.5 to 6.4 rad/s | held 0.1 m up to the end |
    | e: spawned 0.1 m over its place, lowered 2 mm a tick once the rays found ground, let go when it no longer came down as set | 4 | 3 to 40 | 18 to 19 | 1.6 to 5.7 m/s, 0.9 to 2.5 rad/s | 0.32 to 0.62 m off, 1.4 to 11.2° |
    | the second truck of each session, as a | 24 | none, except once 15 (b2, after its first had broken up there) | | 0.33 to 2.45 m/s, 0.10 to 0.87 rad/s (b2: 3.5 m/s, 3.1 rad/s) | 0.05 to 0.60 m off (b2: 0.93) |

  - **Run, what the trace shows (variant a).** For 11 ticks after it came there was no
    voxel entity within 50 m and none of the five rays of `PieceHandle.GroundIsThere` met
    anything; in tick 12 two `MyVoxelPhysics` sectors were there at once, every ray met
    ground 0.004 to 0.094 m under the box's bottom, and the held truck had 1.88 m/s and
    1.51 rad/s. The planet's physics under the whole box (189 rays on a 0.5 m grid) lay
    0.001 to 0.104 m under its bottom in every tick: nothing of the shape is inside the
    box, and nothing of the truck is under it (rays from below meet its armour at the
    bottom, not lower). The shape did not change while the storage did not: what the rays
    met changed only when the content was cut. Held 0.1 m higher, the
    truck was struck in the same tick (3.2 m/s, 2.5 rad/s) and broke while held in the
    air. With the collision made before it came (b), it broke while settling, at 0.2 to 0.8
    m/s.
  - Read, how the planet makes its collision: `MyPlanet.UpdateAfterSimulation10` →
    `UpdatePlanetPhysics` asks `MyGamePruningStructure.GetAproximateDynamicClustersForSize`
    for clusters of dynamic entities, grows each by 32 m and makes a `MyVoxelPhysics` for
    every 1024 m sector it touches (`CreateVoxelMap`, `IsStaticForCluster = false`,
    `MyEntities.Add`). `UpdateAfterSimulation100` removes a sector with no non-static
    physics entity (or powered static grid) in its box grown by half its size. The body
    (`MyVoxelPhysicsBody`) is one `HkUniformGridShape` of 8 m cells at LOD 0 only
    (`UseLod1VoxelPhysics` false): no coarse shape is later replaced by a finer one. A
    missing cell is made when Havok asks for it (`RequestShapeBlocking`, on workers, the
    simulation waiting), or ahead by `MyPrecalcJobPhysicsPrefetch` for the predicted
    boxes of nearby grids (`UpdateAfterSimulation10`); both mesh the storage the same way
    (`CreateMesh`, `CreateShape` with `MyPerGameSettings.PhysicsConvexRadius`, 0.05 m).
    A cell is made again only when the storage changes under it (`InvalidateRange`).
    The planet's shape provider computes an unchanged place the same way every time; its
    coefficient cache only saves work.
  - Read and run, `MyPlanet.PrefetchShapeOnRay(ref LineD, bool prefetchOnlyNew = false)`:
    does nothing and returns false while the planet has made no sector in the session
    (`m_physicsShapes` null) or for a ray longer than `PrefetchShapeRayLengthLimit`;
    otherwise makes every missing sector along the ray (`CreateVoxelMap`, an entity, so
    game thread) and starts the prefetch job for each cell the ray meets. It makes the
    same shape the planet makes for a grid. It compiles in a mod and runs: 18 lines gave
    true, the sector was there and the rays met ground in the same tick. A sector made so
    and left without a dynamic entity is removed by the next 100-frame check.
  - **Not established then: why the truck is struck as the collision comes** (it is the
    tree, whose sector comes within some updates of it). No part of the
    shape is inside its box; the mesh is within the 0.05 m convex radius of the bottom at
    35 of 189 points on the undamaged ground and at 13 on the dug one, but a truck held
    0.1 m higher was struck all the same, and one set down onto collision that was
    already there broke at 0.2 to 0.8 m/s. The good sites (12.0° and 2.305) never broke
    at any lift. What differs is the ground under a flat armour underside on a slope at
    the profile's limit, before it is dug.
  - **Nothing a mod can call before or during the spawn avoided it:** not making the
    collision first, not a piece set down there first, not a longer hold, not a lift, not
    lowering it slowly. Clearing the tree does (phase 11a). The other ways named then are no
    longer needed for this: the content's (a `MaxSlope` for the wheelless
    truck under 14.3°; the good sites were 12.0°) or a planner's rule for loose pieces with
    a flat underside on steep ground; and the world's `EnableVoxelDestruction`, which is
    the player's.
- The reference mods have nothing for this. MES and LiteNPCSpawner make planetary
  installations static (`ForceStaticGrid`). The old Scrapyard content spawned its loose
  pieces 1 to 3 m over the ground (the `<Y>` of the spawn group's prefab, `MinAltitude` 0
  to `MaxAltitude` 1 on the spawner) and let them drop; a fall of 2 m takes about 38 ticks,
  more than the planet needs. Not tried here: the piece would not lie where it was planned.

## Persistence (design §5.4, §8)

- **What the engine saves goes into a world variable**
  (`MyAPIGateway.Utilities.SetVariable`), set in the session component's `SaveData()`: the
  cluster table with the ended-cluster memory and the engine's clock, later deferred sites.
  Not into a file in world storage (below). The director's per-player records are not
  saved (decided in phase 8, below).
  - Read: `MyAPIUtilities.Variables` is one `Dictionary<string, object>` for all mods, so a
    key needs the engine's prefix. It is saved as
    `MyObjectBuilder_Checkpoint.ScriptManagerData` in the world's `Sandbox.sbc` and loaded
    before a mod's `LoadData`. The checkpoint holds the live dictionary, not a copy.
  - Run (phase 7 spike, Torch dev server): a string of 100000 characters set in `SaveData()`
    was in that save's `Sandbox.sbc` and came back from `GetVariable` in the next start of
    the server. `<`, `&`, `|`, quotes, `%`, `]]>`, a tab, `é` and `\n` came back as they
    were. **A carriage return did not:** every `\r\n` came back as `\n` (the XML reader's
    doing). So saved text has no `\r` in it, and a key that could hold one is escaped.
  - Run: the game's backup of a save (`<world>\Backup\<date time>\`) holds `Sandbox.sbc`,
    `Sandbox_config.sbc`, the sector file and the voxel files, so the variable is backed up
    with the world it belongs to.
- **`SaveData()`.** Read: `MySession.Save(out snapshot, …)` takes the checkpoint and the
  entities' builders first and calls the components' `SaveData()` after that, once, on the
  update thread. Every save goes through it: `MySession.Save(string)`, the async autosave
  and Save As (`MyAsyncSaving.Start`), the save at unload, and Torch's
  (`TorchAsyncSaving.SaveInternal`). An exception out of a component's `SaveData()` fails
  the save and skips the components after it. A joining client's world copy and the cloud
  checkpoint are made without it.
  - So a change to a **grid** made in `SaveData()` (its mod storage, say) misses that save,
    and a **variable** set there is in it.
  - Run: `MyAPIGateway.Session.Save()` from a mod on the dedicated server returned true
    after 406 ms and had saved by then: `SaveData()` was called once, inside the call, on
    the update thread, and the files on disk were the new ones.
- **The engine's clock is its own count of updates,** saved with the table (decided in
  phase 7). Not `IMySession.ElapsedPlayTime`, which starts at 0 in every session (run:
  10.5 s at the save, 10.1 s at the same point of the next session), and not
  `IMySession.GameDateTime`, the world's saved clock (run: it went on from the saved value
  in the next session), because that one can be set (*Background work*, "Clocks").
- World storage files (`ReadFileInWorldStorage` and its kin; `FileExistsInWorldStorage`,
  `DeleteFileInWorldStorage` and binary variants exist):
  - `WriteFileInWorldStorage` writes at once, not with the world save, and empties the file
    when it opens it (*Logging*).
  - **The folder is named after the session, not after the world's folder.** Read: the path
    is `MySession.WorldSavePath\Storage\<name of the mod's script assembly>\<file>`, and
    after a load `WorldSavePath` is `<SavesPath>\<SessionName with ':' as '-'>`. Run: the
    dev server's world lies in `Saves\SYTest` and is named "SY Test"; the file landed in
    `Saves\SY Test\Storage\ScrapyardTests_ScrapyardTests\`, a folder that is no world, and
    was found there again by the next session. The game backs up the world folder's
    top-level files. In-game Save As also omitted the storage files in the
    [Phase 11 probe](#phase-11-task-1-probe). (An earlier version of these notes gave the path as
    `<save>\Storage\…`.)
  - The testing mod and the core are different assemblies (`ScrapyardTests_ScrapyardTests`,
    `ScrapyardCore_Scrapyard`), so they read different folders.
  - The name is a plain file name; one with a path separator gives `FileNotFoundException`.
    Reading a file that is not there throws: ask `FileExistsInWorldStorage` first.
  - While a writer is open, reading the same file fails as well as a second writer.
  - The whitelist has `TextWriter`, not `StreamWriter`: there is no `AutoFlush`.
- **When a loaded world's grids are there.** Run: in a mod's `LoadData()` no saved grid
  exists yet (`GetEntityById` gave null for both grids the session before had left); in
  `BeforeStart()` both were there, under the entity ids they had when they were saved, with
  their owners. So the saved table is read in `LoadData()` at the earliest and matched
  against the world in `BeforeStart()`.
  - Read: a handler added to `MyAPIGateway.Entities.OnEntityAdd` in `LoadData()` is called
    for every saved entity as it is loaded.
- Load order (design §8, as phase 7 builds it): drop the grids of each record that are not
  in the world, ask the others for their owners, then look at every cluster for its end.
  Loot is not part of it: nothing of loot is saved, and a load continues none (phase 9,
  *Loot*). (There is no spawn protection to restore.)
- **As built (phase 7 task 7).** `LoadData()` loads the prefabs, the content and the
  placeholders. `BeforeStart()` reads the variable `Scrapyard.Table`, makes the table with
  `ClusterTracker.Load` (in-world: `GetEntityById` gives a cube grid not marked for close;
  claimed: an entry of its `SmallOwners` is a player), then the tracker, which listens to
  every grid the table still has, then the runner and the commands. `SaveData()` sets the
  variable to the table's text, and `Scrapyard.Table.Unread` to a text that could not be
  read at load, if there was one; nothing else and at no other time.
  - Run (the cases `table-saved` and `half-cluster-saved`, two sessions of the dev server):
    the table set in `SaveData()` inside `MyAPIGateway.Session.Save()` was in that save's
    `Sandbox.sbc` and came back in the next session: the Farm's record line for line, its
    grids under their saved ids, each listened to from `BeforeStart()` on (the case closes
    them one at a time, and each left the record inside its `Close()`, the last ending the
    cluster); the clock went on from the save; a record whose grid was in no world had
    ended at the load, with the save's tick.
  - `ClusterTracker.Load`: a text that can't be read, and a world whose `inWorld` throws
    (the text was read, the grids could not be asked for), each give an empty table, an
    error worded for its case, and the text kept as `Scrapyard.Table.Unread`. A `claimed`
    that throws for a grid counts it as not claimed, with an error, and the table is kept:
    the tracker asks every grid for its owners again in its first update. A
    `Scrapyard.Table` that is not a string is logged as an error with its type, and the
    engine starts with no clusters (nothing is kept: there is no text).
- **The director's per-player records are not saved** (Hendrik, 2026-12-12, phase 8 task 8).
  They are in memory for the session; after a restart every player is new and gets a
  first attempt, which is wanted. Saving them had been built and reviewed first, and was
  taken out before it was committed. What was found on the way, should records ever be
  saved again:
  - Read: nothing of the game carries a mod's data for an identity or a player.
    `IMyIdentity` has the id, name, model, colour, whether dead and an event for a changed
    character; `IMyPlayer` and `MyObjectBuilder_Identity` have no storage either. A
    character can have mod storage, but a respawn makes a new character.
  - Read: the game delivers the prefab callbacks and can save with no update of the
    components between, at a dedicated server's restart and paused in single player. Run
    (a case of the removed build): the anchor arrived at tick 9, and a step at tick 10
    still found the spawn job `Started` while the table had the cluster's record. A text
    saved from the spawn job's word then disagrees with the table saved beside it.
  - A text cut off after a whole line reads without an error; a read-back has to compare
    what was read with what was written.
  - A variable goes to every joining client with the world (below).
- **The variables outlive their world in the process** (read, phase 7 task 7 review).
  `MyAPIUtilities.Static` is one object per process (static constructor), and
  `MyScriptManager.Init(builder)` replaces its `Variables` only when the builder is not
  null. A new world (`MySession.PrepareBaseSession(mods, scenario)`) calls `Init(null)`,
  and so does a checkpoint without `ScriptManagerData`: such a world starts with the
  dictionary of the world before it in the same process (single-player, or a game that
  hosts). Nothing else in `Sandbox.Game` or `SpaceEngineers.Game` writes the dictionary
  (searched in a full decompile of both: only `MyScriptManager.Init` and `GetObjectBuilder`
  touch `MyAPIUtilities.Static.Variables`). `MyScriptManager.UnloadData` leaves it as it is.
  - So the session takes `Scrapyard.Table` and `Scrapyard.Table.Unread` out of the
    dictionary first thing in its `UnloadData()`, on every machine (phase 7 review; it was
    the server only before), with
    `IMyUtilities.RemoveVariable(name)` (in `VRage.Game.ModAPI`, a namespace the
    whitelist allows for mods through `typeof(VRage.Game.ModAPI.IMyCubeBlock)` in
    `MySpaceGameDefaultIlChecker`; the build's analyzer takes it).
  - Why no save loses it (read). The checkpoint of a save holds the live dictionary, and
    an async save writes it on a worker, so the entry must not go before every save has
    been written. Every end of a session goes through `MySession.Unload()`: the
    dedicated server's stop and Torch's (`TorchBase.Stop` → `VRageGame.DoStop`, which
    waits up to 10 s for the tasks and calls `MySandboxGame.Exit`, whose
    `UnloadData_UpdateThread` calls `MySession.Static.Unload()`; Torch's restart waits for
    its own save first), single-player's exit with and without a save
    (`MySessionLoader.Unload`/`UnloadAndExitToMenu`). `MySession.Unload()` first loops
    until `Parallel.Scheduler.WaitForTasksToFinish` reports no task left and the invoke
    queue is empty, which takes in an async save or autosave still writing
    (`MyAsyncSaving.Start` and `TorchAsyncSaving.SaveInternal` both write through
    `MySessionSnapshot.SaveParallel`, a `Parallel.Start` task, and a Torch save that is
    still queued as an invoke runs in that loop); then `MySessionSnapshot.WaitForSaving()`;
    then, on a dedicated server with `RestartSave`, its own `Save()`, which writes before it
    returns (`MySession.Save(string)` calls `snapshot.Save` in the call); only then
    `UnloadDataComponents()`. "Save and exit" starts the async save and unloads from its
    callback, which comes when the write has started, not when it ended: the unload's wait
    covers it.
  - Not run by a test: the dedicated server runs one world per process, so the case can't
    be built there. Run by hand in single-player on 2026-12-11 (*Admin commands*, "Run by
    hand"): a new world after another in the same process, and the first world again, were
    both reported a success.
  - **A client has the table too** (read, phase 7 review). A joining client gets the world
    from the server's `MyMultiplayerServerBase.OnWorldRequest`, which makes it with
    `GetWorld(isClientRequest)`; its checkpoint comes from `GetCheckpoint`, whose
    `ScriptManagerData` is `MyScriptManager.GetObjectBuilder()`, the live dictionary. The
    client's `LoadMultiplayer` → `PrepareBaseSession(checkpoint)` →
    `MyScriptManager.Init(builder)` makes the server's dictionary its own. So every
    joining client holds the whole table as of the server's last save, with every
    cluster's site, seed, theme or structure and grid ids, and any mod on the client can
    read it with `GetVariable`. Nothing of it is secret by design, but it is there to read.
    And a client that leaves for a world of its own in the same process (a new
    single-player world, say) would start it with the server's table, as the server's
    next world would: the client's session therefore takes both variables out at its
    unload as well. `IMyUtilities.RemoveVariable` is `Variables.Remove(name)`, on the local
    dictionary alone, nothing sent (read), so a client's removal touches no other machine.
    Not run: no test has a client.
  - **A save and a world request write the dictionary on a worker** (read, phase 7 review,
    not run). `SaveData()` sets the variable on the update thread (`SetVariable` is
    `Variables.Remove` then `Add`). The async save's snapshot holds the live dictionary
    and writes it in `MySessionSnapshot.SaveParallel`, a `Parallel.Start` task; the
    world for a joining client is serialised in a `Parallel.Start` task of
    `OnWorldRequest` before `SendWorld`. If the engine's `SaveData()` of a later save runs
    while one of those still serialises the dictionary, the serialiser walks a dictionary
    that changes under it, and may throw (an enumeration of a changed `Dictionary` throws
    `InvalidOperationException`) or write a mix. What the game does then: the save's
    `MySessionSnapshot.Save` catches every exception around `SaveSector` and
    `SaveCheckpoint`, logs `There was an error while saving snapshot.` with it, and fails
    the save (the `.new` files are deleted, the old save stays). An exception in the world
    request's task is caught by the task scheduler (`WorkItem.DoWork`), written to the
    game's log and kept, not thrown (`Parallel.THROW_WORKER_EXCEPTIONS` is false): the
    client is sent no world. Two saves overlap only if a save is started while one still
    writes; a world request can overlap any save. The window is the time it takes to
    serialise the checkpoint. No change was made: no clean one was found. The game
    serialises the dictionary itself, not a copy the engine could make, and a mod has no
    way to ask whether a save or a world request is still being written; the only way to
    write the variable is to change that dictionary.
- **A known limit, read and not run:** a grid saved in the frame it arrived, before that
  frame's disconnect check, is saved unsplit. That needs a save called from a
  before-simulation update (a mod's, as the cases do); the game's autosave is started in
  `MySession.Update` after `UpdateComponents()`, which runs the components' before- and
  after-simulation updates (read), outside that window. After the load the tracker watches it as a
  grid past its own-split window, so a part that comes loose then ends the tracking of
  the original. Not checked: whether the game looks for disconnects on a loaded grid at
  all, and where in the frame Torch's save runs.
  - Run: a cluster saved in the update its anchor arrived, while the truck hanging on it
    was `Started` (3 ticks after the spawn, in both runs), came back with the anchor alone,
    and the site held only the anchor: the save did not have the truck. Nothing came to the
    record in the 300 ticks after the load.
  - Read (`MyAPIUtilities`): `GetVariable<T>` gives false when the name is not there and
    also when its value is not a `T`; `SetVariable` replaces the value.
  - Read (`MySession.Unload`): a dedicated server with `RestartSave` saves before the
    components' `UnloadData`, so the session's `SaveData()` has its tracker then.
    `SaveDataComponents` calls `SaveData()` of every session component, mods' included.

## Gotchas from the reference mods' spawning code

**Principle (user decision): clean engine, one-time conversion.** The engine does not reproduce
MES or vanilla `SpawnPrefab` placement. The details below about old placement (bounding-sphere
centre, rotation about the marker block, `Position` offsets, Remote Control frame for relative
offsets) are input for a one-time conversion of old content, not engine behaviour.

Read from MES (`Spawning/PrefabSpawner.cs`, `PrefabContainer.cs`, `PathPlacements.cs`,
`BehaviorSpawnHelper.cs`, `Manipulation/*`) and LiteNPCSpawner (`SpawnManager.cs`,
`Profiles/SpawnGroup.cs`, `Manipulations.cs`, `BehaviorManager.cs`), plus vanilla
`MyPrefabManager.SpawnPrefabInternalSetProperties`.

**Which block defines "up" is not simply "first cockpit, else first Remote Control".** Vanilla
picks, across all grids of the prefab:
1. functional cockpits (any `MyCockpit`, so seats, beds and cryo chambers too), sorted main
   cockpit first, then those that enable ship control;
2. the top cockpit is used only if it enables ship control, or if there is no Remote Control;
3. otherwise a Remote Control, functional or not. The game means to prefer the main one, but
   its comparer is wrong (it compares one block's main flag with the other's cockpit flag), so
   with several the pick depends on the sort's internals: simulated with .NET's `List.Sort`,
   with two or three the main one is taken, but of two main ones the second, and with four or
   more always the first. 4 of the 208 old prefabs hold more than one Remote Control and none
   has a main one, so the first is taken there. The engine takes the main one, else the first
   in the file;
4. otherwise the first flight movement (AI) block.

So a passenger seat, bed or toilet (a cockpit without ship control) loses to a Remote Control, and
a non-functional cockpit is ignored. Ties are broken by the order of the blocks on the live
grid. That set is filled in file order, so in practice it is the file order, but nothing
guarantees it. LiteNPCSpawner re-implements the rule on the builders
(`GetMatrixForMainControllerInPrefab`). The engine applies the rule to the main grid first
(*Piece frame*) and warns at load when a second candidate ties with the winner and would face
more than 0.5° differently.

**Old relative offsets are in the parent's Remote Control frame.** MES relative spawns
(`UseRelativeSpawnPosition`, 4 uses in the old content: hangar, highway, service station) use
`Vector3D.Transform(RelativeSpawnOffset, RemoteControl.WorldMatrix)` and take forward/up from the
same block. A converted pinned `Offset` is therefore relative to the parent's Remote Control
position, not to the prefab centre or grid origin. The engine's pivot is the computed bottom
centre for every prefab, so the conversion recomputes these offsets.

**Where SpawnPrefab puts the prefab.** Vanilla moves the prefab so its bounding-sphere centre
(saved frame) lands on the spawn point, then rotates about the marker block. LiteNPCSpawner
compensates explicitly ("Counter the built-in spawning adjustment"). MES adds the spawn group's
`Position` offset in the spawn matrix frame. The conversion accounts for all three.

**Grid groups are not ready in the spawn callback.** MES delays its post-spawn step by one tick
because mechanical groups don't exist yet when `SpawnPrefab`'s callback runs. Anything that walks
connected grids (main grid, `ForceStatic` checks on live grids, loot across subgrids) waits a
tick. Finding the base grid from the builders (`TopBlockId`) avoids this.

**Reserve the footprint of spawns in flight.** LiteNPCSpawner keeps `pendingSpawnPositions`
(oriented boxes) and tests new candidates against them, because a grid being created in the
background isn't in the world yet and the obstruction query can't see it. Needed for every piece
of a cluster and for two jobs at once.

**Obstruction queries.**
- `MyGamePruningStructure.GetAllEntitiesInOBB` returns the planet and its internal voxel physics
  entities; filter `MyPlanet` and `MyVoxelBase` that is not `IMyVoxelMap` (`MyVoxelPhysics` is
  internal and can't be named).
- It also returns characters, floating objects and so on; decide what blocks a spawn.
- LiteNPCSpawner notes that `MyOrientedBoundingBoxD.Transform` applies rotation in the wrong
  order. It sets the centre and multiplies the orientation by hand. Do the same, and test the
  box with a debug draw.
- Skip closed entities and grids without physics (projections) in grid queries.

**Tracking data on a component is lost on split and has to be re-read at load.** Both mods keep
their data on the main grid only and rebuild their list by scanning all entities at session
start. MES picks the main grid as the largest by volume in the mechanical group; LiteNPCSpawner
by controller. The engine marks no grid: every grid of a cluster has its own entry in the
cluster table, by entity id, so no "main grid" can be deleted from under the record
(*Grid ownership and tracking*, design §8).

**Loot.**
- A cargo container's `ContainerType` from the prefab is only used when something calls
  `SpawnRandomCargo()` on it. `SpawnPrefab` does that when given
  `SpawningOptions.SpawnRandomCargo`; creating grids from builders does not. The engine
  spawns through `SpawnPrefab` but does not pass that option (`PieceHandle`), so nothing is
  filled unless the engine does it, and prefab-authored container types are ignored unless
  it honours them.
- Both mods fill non-cargo inventories by tagging the block in mod storage before spawn and
  calling `MyInventory.GenerateContent(containerTypeDef)` after. `GenerateContent` needs the
  cast to `MyInventory`.
- Both skip or special-case things: LiteNPCSpawner excludes the DLC locker blocks from "all
  cargo" assignment; MES skips containers whose definition is missing. Check `Items.Length != 0`.
- Old content relies on inventories being cleared first (`ClearGridInventories`); prefabs carry
  whatever was in them when saved.

**Live devices a prefab can carry.** Programmable block scripts, running timers, enabled sensors,
armed or counting warheads, guns, thrust overrides. The engine clears none of them, as Hendrik
decided on 26 December 2026: it is left to the author, who can remove blocks with
`<RemoveBlocks>`. The converted content has armed warheads, sensors and turrets that are meant as
traps, and clearing them would take those away in silence. Its old spawn profiles cleared nothing
either. On the dev server 60 of its pieces were spawned and asked for what has power and works (run
`2026-12-25T22:58:06.3413215Z`, `Devices2` and `Devices.patch` in the work folder
`SY-Phase12-Part3-Work`). No player was near, so no trap was seen to go off. The list is in the
conversion's `pieces.md`.

**Ownership.** MES resolves the faction to an identity at spawn time and logs an error when it
gets identity 0. A faction with no founder identity silently produces unowned grids. LiteNPCSpawner
uses `faction.FounderId`. Check the identity, not only the faction.

**Randomness and ranges.** Both mods use `Random.Next(min, max)` with an exclusive maximum for
"min–max blocks" and `Next(101) > chance` for percentages, so their real odds are slightly off
from what the content says. Use inclusive ranges and document them.

**Editing the shared prefab definition.** LiteNPCSpawner edits `prefabDef.CubeGrids` in place and
relies on `Unload()` afterwards to discard the edits; MES clones into 30 placeholder prefabs and
re-initialises them. Never edit the definition's own builders: clone first, always.

**Threading.** LiteNPCSpawner locks its request list and loads prefab files on a background task
one at a time; MES runs its placement search with `MyAPIGateway.Parallel.Start`. Both call planet
surface queries off the game thread. Session unload must stop the worker (`sessionRunning` flag)
and clear the queue.

**Placement search differences worth knowing.**
- MES walks outward along 3 (or 6) directions in fixed steps and takes the first valid point, so
  spawns cluster at the minimum distance. LiteNPCSpawner picks one random distance per direction.
- Both check terrain by height variance along rays from the centre against a size class (small,
  medium, large), not against the prefab's footprint.
- LiteNPCSpawner keeps planet-local positions in single-precision `Vector3`; at planet radii
  that costs millimetres to centimetres. Use doubles.
- MES resets the player's travel reference point when it is outside gravity, and checks water
  depth through the water mod at every sample.

**Removing blocks from a builder is not what the old mod did.** Found when reviewing phase 4's
block removal against MES (`Behavior/Subsystems/GridSystem.cs`), LiteNPCSpawner (`Actions.cs`)
and the old content (`SYCoreOld/Data/Behaviours/Triggers.sbc`).
- The old content razed `DeleteThisBlock` blocks and the RivalAI Remote Controls on the live
  grid, when a player came within 2800 m and no sooner than 7.5 to 10 s after the spawn. The game
  then split the grid where those blocks had joined it.
- A grid created from a builder is never checked for parts that don't hang together
  (`MyCubeGrid.Init`); the check runs only after a block is removed, after a split block, and
  after a paste. A builder with separate islands spawns as one rigid body and falls apart the
  first time any block is removed.
- Of the 208 planetary prefabs, at least 32 grids fall into two or three islands once
  `DeleteThisBlock` and the Remote Controls are gone (counted by cell adjacency, so a lower
  bound); 11 grids are in separate parts in the file already.
- Decided with Hendrik (2026-12-09): the parts come loose right at spawn. The blocks are removed
  from the builders, and after creation the engine makes the game split the grid:
  `MyCubeGrid.DetectDisconnectsAfterFrame` (it compiles in the mod and `PieceHandle` calls
  it since phase 6; no test has a prefab that falls apart). Until then the measures
  taken at load (grids, parents, static flags, lowest points) describe the grids before the split.
- The old rules matched the live block's name, which falls back to the block type's display
  name when the file has no custom name. The new `Name` matches the file's custom name only;
  an old rule such as `RazeBlocksNames:Hydrogen Tank` converts to `Type`/`Subtype`.
- Only the primary Remote Control per grid was retyped and razed, and only on grids physically
  joined to it. "All Remote Controls" removes more: two grids have more than one.
- "Cluster Core" and "Dummy Grid" lose every block; they are MES helpers and are dropped.
- For the code that removes blocks from the builders at spawn:
  - Remove by index first, on a fresh clone, highest index first, and only when the grid still
    has `GridMeasure.BlocksInFile` blocks. Other mods edit prefab builders in place
    (LiteNPCSpawner does) and MES reorders the block list.
  - Set the grid builder's `ConveyorLines` to null when a block was removed: the game trusts
    saved lines (`MyGridConveyorSystem.BeforeBlockDeserialization`) and rebuilds them when
    there are none. 94 planetary prefabs carry lines.
  - `BlockGroups` tolerate a missing block. A holder whose top is gone ends with no top, as
    long as entity ids are remapped. A top whose holder is gone stays a loose grid.
  - Not checked: toolbar, timer and sensor references to a removed block; `Skeleton` and
    `OxygenRooms` data at removed cells.
  - Neither reference strips DLC blocks, and the game does so only when pasting.

## Future test harness

The [Torch suite](#running-the-tests) now covers many of the original
questions. The list below records earlier decisions and candidates for
additional checks.
- Joined small grids (attached by rotor and so on to a larger structure) never end up below
  ground at the structure's planned height. The game reacts badly to dynamic grids inside
  terrain.
- Answered in phase 6 (*Planet physics and dynamic grids*): small grids are laid with their
  bottom on the highest ground under them and held until the ground has collision; the rule
  stays automatic. The question as it was asked: Small grids spawn cleanly above ground. Test whether the engine can place small-grid pieces
  (standalone, and joined to a larger structure) at or just above the terrain reliably, without
  elaborate measures (extra terrain sampling, settling tricks). If it can't, the fallback is an
  authored offset that spawns them a little higher, accepting that they drop and land with a
  small crash. Outcome decides whether the design's rule for a fully dynamic piece (§4.2
  *Ground height*: its bottom clears the highest ground under it, with no clearance) stays
  automatic or becomes an authoring value.
- ~~Freeing prefabs after load actually releases memory.~~ It does (*Creating grids*).
- Converted content: a converted prefab stands at the same height and orientation as the old MES
  spawn did (checks the conversion, not the engine).
- ~~Spawn protection prevents settling damage and splits on slopes.~~ Not built; the case
  `example-clusters-stand` fails when a piece loses a block while it settles.
- Dynamic pieces spawned 5–10 km from any player don't sink into the terrain (see *Planet
  physics*). Done in phase 6: they do, and are held until the ground is there.
- Every multi-grid piece in the sample content spawns intact: all rotor and wheel connections
  attached, nothing falling off. Done in phase 6 for the example content (`pieces-stand`,
  `example-clusters-stand`: the harvester's six grids and the bridge's 18 stay one group).

## Measure command (design §9)

### Phase 11 Task 7 relative placement

The [Task 7 plan](plans/2026-12-15-phase-11-task-7-relative-placement.md)
was committed as `37d4521`. The [editor examples](Content-XML.md#choose-the-pin-for-a-slot)
show both frames. `Engine/Authoring` has no session, selection, terrain
query, storage or clipboard access. Task 8 supplies live snapshots.
Task 9 will expose the chat workflow.

**Caller contract.** Construct a `PiecePose` with the resolved measure,
original prefab index and current world matrix of a verified reference.
For a built prefab, map `BuiltPiece.Reference` through `PrefabIndex` on
the result of `PieceBuilder.Build`. The first largest surviving builder wins, including
unknown blocks still present. A removed grid changes the builder indices.
The orientation source may differ. Task 8 must verify identity and
freshness, reject an ambiguous reference and include static requirements
from the full group or definition. `RequiresGround` also covers
`PieceMeasure.HasStatic`. A static parent can carry a dynamic fixed child.

**Frames.** The installed VRage.Math uses row vectors. `PiecePose`
recovers `inverse(ToPiece) * gridWorld` by inverting the rigid rotation
and subtracting the rotated pivot offset. `MeasuredPin.Fixed` takes the
difference between nearby world pivots before rotating to parent axes.
The basis checks reject non-finite, non-affine, reflected, scaled and
skewed transforms outside 1e−5 tolerance. Small drift is corrected with
Up taking precedence as in `PlanJob.Local`. A vertical Forward is legal.
With a known nearest standing ancestor, supply it as the third argument.
After conversion to floats a Forward XZ length just below 0.05 can reach
the threshold where the planner switches axes. The exporter checks the
accumulated turn before and after reload and refuses a material change.
Without that context the guarantee covers the immediate fixed pose.

**Ground.** `MeasuredPin.Ground` needs one map shared by both pieces.
The caller must verify the same body, usable gravity and either radial
projection (supply the planet centre) or parallel verticals (null centre).
`GroundMap.Standing` uses a known level plane and lifts, each
`Bottom − Box.Min.Y`. Undo the lift along each piece's Up before
projecting its ground point and direction along the local vertical
onto the common plane. For a fixed parent, supply the nearest standing
ancestor and that ancestor's lift. Use the accumulated fixed transform
for the parent's map position and `PlanJob.PinnedTurn` for its heading.

`GroundMap.Current` defines a new map on the surface beneath the parent.
It uses the two current pivots. A slope can move a dynamic pivot sideways
when the planner lifts it. The cluster table lacks each piece's lift and
ancestry. Carry the returned `Note` to the author. A missing map, unusable
vertical, projection too close to parallel with the map or ambiguous
ground heading fails. The exporter never chooses support or retries
another mode. Terrain will set height and tilt again and may refuse a site.

**Reader and writer.** Either method returns a placement with complete
XML or a reason with neither. `PinXml` expands exponent notation and
checks the reader's decimal conversion before building XML from the
same tokens. It rejects offset loss above 1 mm per component and checks
direction or turn differences to 1e−5. Fixed output includes both axes.
`DefinitionBuilder.Pinned` also accepts fixed `Yaw` with full XYZ and
neither axis. The loader reuses the prefab's rounded sine and cosine.
Inspection preserves explicitly written yaw, including zero. Ground pins
keep their existing heading and optional height rules.

**Automated checks, 2026-12-15.** The build and both generated schema
checks passed. The two-start suite ran 3,514 unit tests and 43 Torch
cases (37 + 6), with first run `2026-12-15T11:23:05.6757976Z` and final run
`2026-12-15T11:26:18.0478704Z`. Evidence is under
`..\SY-Phase11-Work\Task7\Suite-20261215-122211`. The `pin-export` case
uses Farm seed 110 and the real hangar, truck, both wheelbarrow placements
and dumpster. It builds their reference grids, exports placements and
loads an in-memory copy of the slot XML through the game reader. It
plans again on a plane and the test planet. The measured dumpster
offset differed by 0.635 mm on the planet. The comparison there uses
map spot and heading for the dumpster because terrain is sampled again.
The flat run also compares full standing poses and fixed yaw shorthand.
Both starts reported zero content errors and zero session jobs. The
trash-removal warning and the truck spawn warnings from the unload
exercise remain visible. The 179 core and 227 additional file hashes
matched before and after the run. The server stopped.
This case uses pre-physics transforms. No live picks, player tests or
Workshop update were part of Task 7.

Against `e9abcd0`, 6,307 of 6,317 loader records matched. Every changed
record previously reported that fixed yaw was forbidden. Valid fixed
pins are accepted, anchors still reject pins, out-of-range angles get
the bounds error and incomplete fixed offsets still fail. In separate
scratch copies the targeted tests caught reversed rotation order,
using the orientation source as reference, reversed yaw, dropping height
from a fixed inverse for ground and accepting yaw with explicit axes.

**Independent review.** Astra passed the result on 2026-12-15. An
independent .NET Framework probe also passed 2,000 nested placements
on a tilted radial map at world coordinates of 10⁸ m. Task 8 must
establish that both pieces share the supplied map.

### Phase 11 Task 8 live selection

**World operations, 2026-12-15.** The [approved plan](plans/2026-12-15-phase-11-task-8-live-selection.md)
is commit `2d3f604`. `SelectionService` keeps one parent per admin.
The local player hosting an offline or online world can call it directly
without a signal peer. A guest needs a verified player instance, sender
and peer. Changing worlds, disconnects, a replaced peer or lost permissions
end the selection when observed. A failed pick leaves a valid parent
alone. Only selected parents have event handlers. A split, merge,
mechanical membership change or close invalidates the watch immediately.
The 60-tick sweep checks ownership and event flags. Measurements verify
the actual member instances and rebuild both poses. There is no idle
world scan. Startup requires successfully loaded tracking.

**Picking and frames.** A supplied unit ray reaches 150 m from the
camera. The nearest obstruction wins, apart from the requesting
character. The block follows from the hit as for the game's welder, see
[which block a hit belongs to](#which-block-a-hit-belongs-to). From inside
the bed the game returned an obstruction. The service never looks through it.

Mechanical links define the piece. A locked gear on a separate bed
remained independent. A tracked piece must account for every surviving
original grid exactly once. The first surviving builder with the
most blocks supplies the reference. Unknown blocks left in the file
count. The selection matched the actual builder index and transform
on the Farm pieces and on Rail Bridge 1A (index 8 of 18 grids). The stored
key cannot prove historical geometry after a content change. A live
piece uses the current blocks in stable order and the loader's frame
calculation, including any requested overrides. Helpers still affect
its box. Motion above 0.1 m/s or 0.01 rad/s on any member sets a warning.
Ground requires one shared natural gravity provider and a valid radial
surface map for the current pivots. A static child always needs ground
and skips the survey. A fully dynamic child can use explicit fixed in
space. See [Task 7](#phase-11-task-7-relative-placement) for XML limits.

**Calibration.** Scratch copies of the [Task 1 probe](#phase-11-task-1-probe)
on EarthLike repeated the 0.148 m rise over 4 m. The 5 × 5 resting plate
had all undersides, seven terrain contacts at 50–53 mm and nine missing
external hits at both 120 and 300 ticks. Longer, reversed and shorter
window casts gave the same seven. A 6 cm offset gave eleven. Eight
nearby positions gave 15, 14, 14, 14, 12, 12, 16 and 12 of 16. The
cause remains unresolved. A displaced ray samples another point.
A missing ray therefore prevents an automatic choice.

The controlled deck readings were about 2 mm above the requested gaps.
For −101, −100 and −99 mm we read −98.98, −97.99 and −96.99 mm.
For +99, +100 and +101 mm we read +101.01, +102.02 and +103.01 mm.
Use a 100 mm limit with 3 mm of uncertainty on either side, including
the boundaries. Require at least two contacts. Prioritize up to eight
wheels and the lowest blocks in a 4 × 4 partition. Select the lowest
candidate first and discard every other candidate closer than 10 cm
horizontally. Break depth ties in favour of wheels. Each column gets
one upward underside cast and at most one downward cast. The latter
starts 150 mm above the underside and ends one metre below it. Ignore
the entire child group. If an external grid or terrain overlaps the
underside by more than 103 mm within that cast, the column is unresolved.
Other objects above the window still cannot mask a floor. Otherwise
take the first eligible support. An observed gap below the window is
distinct from a missing return. Conflicts, missing
evidence or excess wheels require an explicit choice. Thin supports
between samples can still escape detection.

**In game.** At both readings the station's moving wheel and deck
selected the same seven grids and gave ground without probes. The
separate seven-grid cart on that deck gave fixed through its wheel
and chassis, with six grid contacts in thirteen columns. The terrain
cart gave six terrain contacts and the slope gave sixteen. The
airborne plate and half floor both required a choice. The latter had
ten grid contacts and six terrain contacts. The independent parent
remained selected. The cases also exercised a falling parent, two owners, split, merge, close, the
real tracked Farm hangar pivot and two children. An extra expected
member in a private copy of the Farm record caused refusal. The cases
use injected callers and supplied rays. Task 9 still needs actual
camera, host, guest and paste checks.

**Cost.** Limits per piece are 64 grids, 8,192 slim blocks and one
million bounding cells summed over members. Refuse more than 256 hits
per cast. The game can visit more entries internally. A .NET Framework
probe averaged 50 shuffled reads of prepared snapshots with synthetic
hits after five warmups. Resolving and surveying 8,192 blocks took
9.3 ms and about 334 kB for one grid, 8.3 ms and 374 kB for 64 grids.
The 8,193-block and 65-grid inputs failed before sampling. The numbers
exclude game enumeration, physics, the second piece and delivery.
Retain request limits in Task 9 and check real large builds before
raising these ceilings.

**Verification.** The build produced zero warnings and errors. Both
generated schemas matched. All 3,583 unit tests passed. The two
Torch starts passed 38 and 6 cases. The reports are `2026-12-15T12:57:05.6676187Z`
and `2026-12-15T13:00:13.7146100Z`. The before and after manifests matched for 188 core
files and 231 additional files.
See `..\SY-Phase11-Work\Task8\Suite-20261215-135631` for the reports,
Keen logs and hashes. The sibling folders contain calibration logs,
`Bench` and `Regression-135651`. Seven scratch changes each failed their
targeted tests. They used the wrong reference, followed connector
links in the adapter, reused a stale parent, probed a static child,
masked a floor, ignored an overlapping deck and accepted missing rays.
The connector check reads the adapter source. The gear check uses a real locked pair.
Both starts loaded content without errors or warnings and recorded
zero session jobs. The logs show the expected trash-removal and
cancelled truck warnings and Keen's missing DemoComponent definition.
Torch stopped after the run. There were no player or Workshop changes.

**Review fixes.** Astra found that replacing one sample could leave
two columns just 6 cm apart. The new regression failed in both input
orders before the fix. The original reproduction now reports one
contact and uncertain support. Astra also found that failed startup
could release tracking while leaving selection accessible. The shared
engine teardown now stops selection first. A scratch Torch run threw
immediately after selection started and verified that selection, access
and tracking all cleared. See `Bench\vote.txt`, `overlap-before.txt`
and `Smoke-Live8Start\Keen-1.txt`. The results above include both fixes.
A fresh independent Astra review passed both fixes and verified the
earlier run (`Suite-20261215-132101`) and all 419 file hashes.

**Further review.** Fable passed Task 8 with no blockers. The builder
comparison on Rail Bridge 1A verifies how Keen places the grids.
Selection has a separate limitation. The
tracked bridge and three carts form four mechanical groups. Task 8
requires all surviving prefab grids in one group, so every pick of
this tracked structure fails. [Task 8a](plans/2026-12-14-phase-11-authoring-and-settings.md#task-8a--prefer-a-static-grid-for-measurement)
addresses this separately.

**Overlapping deck.** Fable reproduced a synthetic deck 114 mm above
the underside with terrain 85 mm below. The old filter discarded the
deck and exported a ground pin. Seven new test cases failed before
the fix. Either hit order now gives uncertainty and no pin. With the
same terrain, a 95 mm overlap gives fixed and a 100 mm overlap stays
uncertain. One unresolved column among fifteen clear contacts prevents
automatic placement. The author can retry with either explicit mode
on the same parent. The cast length and contact tolerance are unchanged.
Clearance beyond one metre can still give an unresolved ray. See
`Support-BEFORE.txt` and the final suite above. Astra independently
verified the fix and all 419 hashes from that run. The exact overlap
uses synthetic rays. The Torch fixtures cover the usual deck, terrain,
mixed and airborne cases.

### Phase 11 Task 8a static measurement references

**Author workflow.** [Task 8a](plans/2026-12-15-phase-11-task-8a-static-reference.md)
was planned in `91a6a5c`. A building and a truck spawned from separate
slots still give a pin. A vehicle included in the building's
prefab is available for inspection.
A measurement involving that group on either side returns offsets and
orientation with `SelectionOutcome.MeasuredOnly`. It has no pin, XML
or standalone key. An explicit mode cannot make it exportable and
`as` cannot turn it into a slot. Split the source into two structures,
reload, spawn and measure again. Processing can change the vehicle's
axes and removing it can shift the building's pivot.

The host returns the hit and reference grid names and IDs, frame
source, owner key, group index, warning and motion state. Fixed values
carry metres and axes. Ground values carry horizontal metres, yaw in
radians and the current-pivot qualification. Both use the same poses
as export. Only exportable pairs reach `PinXml` and its precision
checks. A successful inspection keeps the parent. A failed pick cannot
replace a valid parent or revive a prior pin. An invalidation carries
the owner, old generation and cause. Losing tracking requires a fresh
pick, which can use a different live frame. Client delivery, drawing,
helper-aware measurements and the equipped panel follow in Tasks 9–12.

**Before creating definitions.** Two hand-built or pasted groups can
produce a single pin with no registered structure on either side.
Keep them mechanically separate. The plain live box includes any helper
blocks. Task 11 extends `as` to apply the definition’s frame overrides,
static requirements and virtual removal rules. Recheck the measurement
if the final prefabs change their orientation, footprint or pivot.
A slot still needs its own reference when the author assembles the XML.

A separate scratch test used an empty registry, two untracked grid
snapshots and supplied support hits. After measuring the rotated shed
and rover it registered matching prefabs, loaded the resulting fixed
pin into the rover slot and planned at a second site. The relative
offset (3, 2.5, 5) m matched within 1 mm and the rover faced right.
See `ManualWorkflow` and `manual-workflow.log` in the evidence folder.
This is additional to the suite and uses no player or clipboard.

**Open wheel clearance issue.** A separate scratch check in
`ManualWorkflow` varied the roll of a 3 × 3 small-grid wheel while
holding its axle fixed. The default live pivot uses the bottom of
the rotated block bounds. The contact rays choose a mode and never
correct a fixed offset. The planner permits overlap with the parent.
With an ideal 0.75 m tyre radius, measuring at 45 degrees and loading
a prefab saved at 0 degrees placed the tyre 0.311 m into the deck.
Reversing the angles left a gap of the same size. Matching angles
gave zero gap within rounding. See `wheel-positions.log` for the
synthetic loader and planner test.

A separate Torch probe measured the attached offroad wheel on the
cart parked on the station deck. At ticks 120 and 300, 24 radial
casts at 15-degree intervals in the wheel plane gave 0.670 m from
the occupied-cell centre to the collision surface. The centre was
0.669 m above the nominal deck face. The 1.5 m square around the
block extends 0.750 m along a face normal and 1.061 m towards a
corner. Its vertical reach varies with wheel roll even when the
circular contact radius stays constant. The 0.311 m spread agrees
with the synthetic example. This is one wheel subtype. The probe
did not spawn a deliberately intersecting vehicle or test ejection.
See `Smoke-WheelRoll8aA/Keen-1.txt`. Preserve the same vehicle pose
when saving and measuring. Check wheel and suspension clearance
before relying on live measurements for other prefab poses.

**Three distinct choices.** The loader still determines orientation.
Keen places the prefab by its first largest surviving builder. For
measurement use the static grid with the largest known block count
after processing, with ties in original file order. Apply its own
`ToPiece` to recover the authored frame. Never elect another grid after
damage. Without a static grid, retain the original builder choice and
require a complete mechanical group. Disconnected all-dynamic pieces
remain unsupported. Pasted and hand-built groups retain live rules.

For static prefabs `GridLinks.Components` joins all surviving mechanical
links independently of the parent tree, which can omit a second holder.
The lowest original index identifies each component. Cycles are safe.
Ambiguous endpoints leave separation unproven and require the complete
piece. Only the picked group needs live reads and watches. Missing
attached members, joined groups and mixed tracking are refused.
For a whole structure the box and pivot always include the original
layout. Other groups return to their prefab positions on spawn. The
warning follows from the loaded definition without scanning siblings.

**Rail Bridge 1A.** The loader finds four components across 18 prefab
grids. Original index 0 is static and index 8 supplies Keen's spawn
transform. In the first Torch trial the tracker actually had 19 rows.
After processing removed ten helper blocks from the bridge, the game
split its remaining 200 blocks into two static grids of 133 and 67.
Both had the original transform. See the diagnostic run in
`Smoke-Bridge8aB` for their cells and matrices.

The tracker records an early split as index −1 only for a builder
that lost blocks. Here the static reference is the sole possible
source. Allow those extra rows only for a proven multi-group prefab,
with the original row present, valid identities and room for the
fragments in its block count. Never select a −1 row. A hit on the
67-block section asks the author to aim at the original section.
If multiple surviving builders lost blocks, the origin is ambiguous
and the selection fails. Neither tracking nor its save format changed.

The `clusters-tracked` case now spawns the bridge, checks the authored
pose against the plan, and measures against a separate static target.
Magnetic plates can lock the carts to the deck. A diagnostic teleport
moved the whole bridge by 25 m. The final fixture releases its plates
and checks exactly the five wagon grids are in the physical group
before moving it. The bridge selection, generation and exported pin
survived the move and removal of that wagon. The test confirmed the
other wagon still counted towards keeping the cluster active. The bridge as a ground
child also kept its pin. The wheel and chassis resolved to one wagon
and neither role produced XML. Closing one wheel on the other wagon
caused refusal. These are supplied rays with test owners. The camera
and real clipboard have not been tested for measurement.

**Verification.** A rotated, shifted nine-grid fixture round-tripped
ground and fixed pins through the content loader and planner at a
second site. Two registry snapshots gained only component metadata.
The forced-static hangar has one entry and the linked silo has two
entries in the same group. All other example entries are dynamic.
The recorded placement plans and shipped content stayed unchanged.

Six scratch mutations failed their targeted tests. They used Keen's
reference for measurement, allowed a damaged subset, exported a group
as parent or child, and suppressed each of the two new warnings.
See `..\SY-Phase11-Work\Task8a\Regression-151329` and
`mutations-final.log`. The final build, schema checks and both server starts
are recorded below.

Both generated schemas matched and the build reported zero warnings
and errors. All 3,613 unit tests passed. The two Torch starts passed
38 and 6 cases. The reports start with `2026-12-15T14:20:21.1192056Z`
and `2026-12-15T14:23:30.6999943Z`. Before and after hashes matched
for 188 core files and 234 additional files. The logs show zero
content errors, content warnings and session jobs. Torch stopped.
See `..\SY-Phase11-Work\Task8a\Suite-20261215-151947` for the
output, both reports, manifests and matching Keen excerpts.
Astra passed the implementation review and the final recheck of
the remaining cart assertion and test evidence. The additional wheel
radius probe followed that review.

### Phase 11 Task 9 measurement delivery

[Task 9 plan](plans/2026-12-15-phase-11-task-9-measurement-delivery.md)
approved in `24d1d4d`. The active view now drives a private measurement.
Aim at a solid face of a parent and enter `/sy measure parent`. Aim at
a separate child and enter `/sy measure`. Re-aim and repeat without
selecting the parent again. Automatic mode explains the support it
found. An uncertain result leaves the clipboard alone. For a dynamic
child, `/sy measure fixed` preserves the full relative pose and
`/sy measure ground` keeps horizontal offset and heading on a shared
ground map. With no natural gravity the hint offers fixed only.
Use `/sy measure clear` even without a camera.

A hand-built pair needs no content IDs for a single pin. The optional
`as "Mod/Structure ID"` applies loaded overrides to a live frame. It
does not run prefab processing on the live build. A tracked piece
can only confirm its own ID. An included wagon in either role gives
values, the owning structure and a remedy, without XML. Its original
bridge can still export against a separate structure. The session
debug log can record the hit grid, block cell, definition and
reference grid. Clipboard contents stay private.

**Grid selection after the player check.** Hendrik could measure
the drill ship in `SY11 Measure Local`. The Constructor and the
other parked ship returned “Ambiguous or missing block”. The picker
had already identified the grid. For most refused test rays it
could not exclude the enlarged world bounds of a neighbouring block.
The message did not indicate actual damage or missing blocks.

Hendrik approved grid selection without requiring an exact block for
measurement. Keep both identity fields absent when the lookup finds no
block. Cell zero remains a valid known location. The parent receipt
remembers the original pick.
Refresh the full mechanical group and frame without requiring the
original block to remain. Do not infer a block from that receipt for
loot or processing tools. A tie between distinct surfaces still
requires a new aim.

In `Smoke-Author9A` and `Smoke-Author9B`, replayed the same 100
aims per grid in disposable copies of the creative template. Used
20 block centres from each of five directions. Of 188 original block
refusals, 154 came from competing model bounds and 34 from the
intersection cross-check. The constructor went from 37 intended
grid hits to 93. The drill ship went from 30 to 95 and the third ship
from 33 to 98. Eight rays hit another grid first and six were refused
in the revised run. The game still resolved 100 exact blocks. No new
block identity was attributed to the other 186 successful picks.
These samples are scripted rays, separate from the player's aims.

**Execution.** In the installed game (01_211_019),
`MySandboxGame` processes network traffic and GUI input in the update
path. `MyAPIUtilities` invokes the chat delegate directly.
`MyModAPIHelper.MyMultiplayer.HandleMessage` derives the secure sender
and server direction from the event context. The authoring probe
and the game HUD both read the active camera. Capture its world
translation and forward once per pick, with the same 150 m reach.
A server cannot independently confirm a guest's view. It verifies
the caller and resolves all obstructions, hits and frames itself.

Local hosts call the selection service directly, including online
with guests. They need no signal registration or packet loopback.
Guests use `SYME` v2 on reliable channel 21341. The `SYRP` report
format is unchanged. Check the current peer, player, access and
sequence on the server. A visibility change alone leaves the peer
current. One queued operation per peer, eight in total and one
guest operation per update. Allow one guest pick per 15 updates.
Clear can supersede a queued pick. Server work expires after 60
updates and client requests after 600. Deadlines use simulation
updates, including when a world runs slowly.

A request number, GUID, operation and connection or local session
identify an answer. The parent receipt adds its own request GUID,
generation and stable parent identity. Losing a parent selection or
clear reply requires reselection. A failed replacement with the same
generation keeps the parent. A stale selection, expired reply, changed
mapping or wrong message family cannot grant a copy. Both paths use the
same typed values and validate the role combination. Guest packets are
limited to 4,096 bytes and carry numbers instead of markup. Format
one pin locally with Task 7 precision checks. A newer report or
child command cancels the previous copy. Repeat the command to retry
an observable clipboard failure. A normal return from the game's
void clipboard helper still requires a paste to verify.

**Automated evidence.** Under `..\SY-Phase11-Work\Task9` see
`Suite-20261215-162041`. Both schemas matched and the build had no
warnings or errors. 3,665 x64 unit tests passed. The two Torch starts
passed 38 and 6 cases at `2026-12-15T15:21:39.5577483Z` and
`2026-12-15T15:24:53.0052650Z`. Both had zero content errors,
warnings and session jobs. All 193 core and 237 additional file
hashes matched after the run. The server stopped. The injected
clients exercised the actual selection adapter on parked and
terrain-supported carts, mixed support and the bridge. Both wagon
roles kept the clipboard marker through a late export. See
`Regression-162127` and `mutations-access.log` for twelve deliberate
regressions covering sender, generation, eligibility, ticket, parent,
copy ownership, overlapping grids, duplicate primary groups, access
loss, failed previews, absent hit cells and a queued replacement during a sweep.

The first review found missing consistency checks across grid roles,
an observed demotion that could leave work alive until the next sweep
and a stale preview after a clipboard exception. Those paths now
reject overlapping hit/reference IDs or two primary groups of one
piece, retire the denied owner's queue and selection immediately,
and clear only the failed preview. The next review found that a
queued From could survive a demotion first observed in a sweep.
A lost owner now also loses pending work, including when a report
check observes loss of access. The replay counter stays with the
peer. The tests cover promotion before the next update.

In the separate `ManualFinal` fixture the hand-built shed and rover had no
registered definitions at measurement. Direct and guest paths returned
byte-identical fixed pins. Loading them into matching structures at a
second site reproduced the offset (3, 2.5, 5) m within 1 mm and the
right-facing rotation. The fixture supplied camera, support and
clipboard. Fifty guest commands using prepared snapshots of a
7,921-block parent and 16-block child averaged 348,154 allocated bytes
and 4.36 ms including the test harness. This excludes game enumeration.

In `Smoke-Delivery9A/Keen-1.txt` eight supplied guests queued picks on
a real 7,921-block plate. A simulated queue drained in eight server
updates. This scratch probe invoked the updates consecutively within
one test tick. Initial selection peaked at 14.35 ms. The two passes
refreshing that parent and automatically measuring a wheeled cart
peaked at 6.58 and 5.89 ms per operation. These timings do not include
network latency or measure a full simulation tick.

**Automatic support on irregular builds.** In `SY11 Measure Local`
Hendrik found the revised picker more reliable with explicit fixed
placement. Automatic mode still refused parked ships. In a separate
copy of the template, `Smoke-Author9C` found five grid contacts of 12
samples on the drill ship, one of 16 on the Constructor and three of
14 on the other ship. No terrain contacts. The upward ray sometimes
missed the sampled block's collision surface. On the third ship seven
downward rays missed the one-metre range, then found the deck at
1.04–1.98 m in a longer diagnostic cast. These samples were under
high sections of the hull.

All seven landing gears were unlocked. Prioritizing their centres
and looking three metres down in `Smoke-Author9D` still missed some
undersides. Two off-centre samples on each gear and connector in
`Smoke-Author9E` found nine clear contacts each on two ships, still
only one on the Constructor. A diagnostic 9 × 9 sweep around each
of its two landing gear centres in `Smoke-Author9F` found minimum
gaps of 125 and 129 mm respectively. This exceeds the current
100 mm window. The diagnostic probes did not change production
contact tolerance or bypass uncertainty. Task 9 now explains the
miss, counts grid and terrain contacts and gives the manual modes.
Use `/sy measure fixed` for a parked dynamic ship on a platform.

**Player checks.** The disposable creative world `SY11 Measure Local`
uses local copies of all 193 core and 21 example files. The stock
client loaded 14 structures, five pools and two themes with zero
content errors or warnings. Hendrik tested `Measure-01` and
`Measure-03` offline. The revised picker worked better with explicit
fixed mode. The automatic support issue is assigned to the separate
[Task 9a investigation](plans/2026-12-14-phase-11-authoring-and-settings.md#task-9a--recognize-support-under-irregular-builds).
The offline package was subsequently refreshed to `Measure-04`.
The final review passed after the sweep and report access changes.

**Workshop and pause.** With Hendrik's approval, after the suite
and independent recheck, updated only the existing Unlisted core
item `3856055120` to `Measure-04`. Its manifest SHA-256 begins
`933ECD93ADBC`. See `update-Measure-162612.txt` and
`verify-Measure-162613.txt`. The dedicated test instance downloaded
all 193 core and 21 unchanged example files with matching hashes.
Hendrik requested a pause during startup. Stopped the player server
before a client joined. The original configuration hash matched,
both servers were stopped and UDP port 27017 was free.

**Dedicated client, Measure-04.** At Hendrik's request the player
server resumed on loopback with an admin entry and no password.
The server and stock client both matched all 193 core and 21 example
files, with no extras. See `Measure-04-02-Server-hashes.txt`,
`Measure-04-02-Client-hashes.txt` and `Measure-04-02-server.txt`.
Hendrik selected EarthEasyStation, measured Deterrent mk.1 with
`/sy measure fixed` and confirmed the pin pasted correctly. After
disconnect and autosave the player server stopped and its configuration
matched the original. The dedicated client ground paste, positive
cockpit and camera block hits, and online host and guest checks
remain separate observations.

**Chat cleanup, Measure-05.** The screenshot of that session showed
long numeric entity IDs crowding out the grid count and the two
rotation vectors running together. Keep those IDs in identity checks
and debug logging. Chat now uses names, numbering duplicates only
within the reply. A distinct reference gets its own row. Parent and
Measured precede the values. Forward, Up and ground yaw start on
separate lines. The helper warning appears once for identical warnings.
The XML formatter and numeric precision are unchanged.

The compiled formatter with the screenshot values yielded seven
rows. Using the installed font metrics normalized to the original
XYZ row, the longest line was about 445 pixels. See `ChatPreview`.
Hendrik confirmed in `SY11 Measure Local` that the revised
`Measure-05` output was readable and fit without wrapping at his
current UI scale. The Workshop item remains on `Measure-04`.

Both schemas matched. The analyzer build was clean and all 3,668
unit tests passed. The two Torch starts at `2026-12-15T17:06:05.6510016Z`
and `2026-12-15T17:09:24.7012122Z` passed 38 and 6 cases.
See `Suite-20261215-180506` for both reports, logs and before/after
hashes. The three deliberate regressions in `Regression-180637`
restored raw IDs, put both axes on one line or removed the first
duplicate label. Each failed its targeted test. Astra passed the
chat recheck against the tested files and the sample output.

### Phase 11 Task 9a irregular support

The [plan](plans/2026-12-15-phase-11-task-9a-irregular-support.md)
covers a dynamic child in its current pose. Chat requires a selected parent.
Automatic fixed keeps all three axes relative to that selection, even
if the child is on a third grid. Automatic ground requires a shared
map and usable headings. The reply explains that the planner sets
pitch and roll again. A missing heading after a terrain hit is an
export failure. No automatic fallback copies a different pin. Static
pieces and explicit modes still skip the survey.

**Calibration.** Evidence below is under
`..\SY-Phase11-Work\Task9a`. In `Smoke-Ground9aB`, the original pole
plate again had only seven terrain returns from 16 columns. A diagonal
one-degree tilt through an independently estimated surface point gave
128 returns in 128 casts including repeats. Some directions still
missed. On matching hits, the single-hit convex option moved the
reported surface about 49–50 mm. The production list cast retains
possible obstructions. It uses two opposite tilts of about one degree.

The powered starter ships had thrust and unlocked feet. A 125 mm
reading at a Constructor gear did not establish support. After
disabling thrust and connectors in a disposable copy, lifting 250 mm
and letting the ships settle, all three reported the correct station.
At tick 390 in `Smoke-Ships9aF`, the drill ship, Constructor and
Deterrent gave 2, 5 and 6 deck patches respectively. The original
powered poses all required an explicit choice. For a hovering ship
use `/sy measure fixed` or let it settle first.

**Survey.** Use every mechanical member's current transform. The
largest member by block count, with grid ID breaking ties, defines
the horizontal sampling axes. Switch to its Up when Forward points
along gravity. Generate positions from occupied cells, including low
edges, corners, thin panels, wheels, gear shoulders and connector rims.
For builds over 128 blocks retain two low ordinary blocks per bin in
an 8 × 8 footprint plus up to eight wheels and 32 fittings. Too many
wheels or fittings require a choice. Select up to 24 positions by
depth, priority and spread. A candidate point can be in empty space.
In a large hull, give a physical full cube a 50 mm preference when
choosing between low blocks in the same bin. This keeps small feet
among hollow slopes. Prefer full-cube centres only when the drop from
the lowest face centre to the lowest vertex is at most 6 mm.
Keep some centre coverage on partial models even when tilted.
On a tilted full cube or a tilted region retained by binning,
sample 3 mm inside the corners and favour the lowest ones.
These preferences affect only where to look.

On an incline the tread can touch away from the hub. Use the
observed radius and the supporting normal projected into the wheel's
rolling plane to aim another column. A reading up to 500 mm away
can guide that search. It cannot establish contact. If a wide tyre
has a recessed centre, also try a tread strip 19% of the occupied
width from the centre. Each additional position consumes the same
budget and requires a fresh child hit and two external readings.
The offset is a sampling heuristic, calibrated on the small-grid
5×5 tyre. It does not change the pivot or the gap tolerance.

Cast upward from 2 m below each position to 4 m above. Ignore members
of the child on the two external casts. Check from 150 mm above the
actual underside to 1 m below. Check the nearest surface and overlap
before considering the next one. Confirm a contact from another
direction through that external point, allowing 5 mm of disagreement.
Measure separation along the surface normal. The resting estimate
is 0 mm for armour and 50 mm for terrain, with a residual of
−30 to +8 mm on grids and −26 to +8 mm on terrain.
The initial overlap check also rejects more than 30 mm along the
tilted ray. On a slope this can be stricter than the normal limit.
Astra calculated that 26.42 mm of normal penetration on a 30° deck
can measure 30.30 mm along the ray. Such a pose can require manual
fixed placement. This example is geometric, without a game replay.
Group readings closer than 100 mm horizontally for
the count while retaining conflicting identities. These are geometric
estimates. Neither weight nor a small gap inside the tolerance can
be established from these casts. The physics API builds the full
hit list before the adapter can reject more than 256 hits.

**Competing surfaces.** Check the neighbourhood once per request with
a confirmed patch. Limit the search to a 64 m radius, 128 entities,
four voxel roots, 16 grid queries and 8,192 block and member pairs.
Allow one cell per side plus 100 mm in the initial grid search.
The detailed search of a neighbouring grid has a separate 16 m
radius limit including that padding. For two large grids this
leaves 10.9 m for the child's world box half-diagonal. Exceeding
it beside a building can prevent an automatic ground decision.
Then compare each candidate block with each child member in their
own orientations. Include the occupied cells and the local model
bounds of blocks with entities. Retain a 100 mm margin. A large
building within the initial search can be clear of the actual build.
Record the actual external grid ID only if exactly one grid remains
and there was no tie. Another possible grid or incomplete grid-only
search can withhold the candidate while allowing fixed. Mixed
support, missing coverage across surface kinds and a second possible
terrain body require a choice. Keep this evidence on the server.
The meter and chat both use the selected parent regardless of which
grid provides support.

A planet near a deck needs a separate check. Use the lowest extent
of all child members as a separating plane, regardless of the floor
material. For stock wheels with equal radial dimensions, project
a cylinder around the live axle. Use the larger of the occupied
cells and the model reach on each axis, including off-centre
models. A custom wheel keeps its box. The search for other grids,
the measured pivot and the spawn calculation retain their boxes.

If that first plane fails, a continuous layer of intact full cubes
covering the projected group (up to 1,024 cells) can provide a
second plane. Require physics, cube topology, a box shape, full
integrity and no deformation. A half block, grate or slope can
support a contact but cannot prove that the entire cell is closed.
Both planes share one read of up to 16,384
full-resolution voxel samples across the actual build bounds, including
the unprojected corners on tilted decks and possible iso-surface
crossings within each voxel cube. Require 100 mm of clearance below
the chosen plane. Insufficient clearance or excessive work can
require manual placement. The voxel estimate assumes an ordinary planet and
the model margins assume conventional block geometry. Unusual modded
collision shapes, terrain edits in progress and very dense scenes
remain limitations.

Hendrik accepted uncertainty for unresolved overhangs. In
`Smoke-Ground9aM` one sampled clearance was 45 mm and a dense
scan found less than 1 mm elsewhere. In `Smoke-World9a4` all
12 overhangs required a choice, including the three with measured
minimum clearances around 25, 60 and 100 mm. The continuous deck,
pole plate and 24 isolated calibration examples resolved at ticks
180 and 360. Terrain-supported vehicles beside a building can still
need manual mode if its cells lie within the search margin.

**Held-out trials.** Ten separately settled examples per family and
surface, with speed, member count, independent scans and deck removal
checks. Each trial used new poses of familiar small-grid models. The
first trial gave 119 of 120. The second gave 117 and failed the
landing gear minimum on terrain (8/10). After adding shoulder and
mount samples on tipped gears, the next trial gave the following
results on the same poses for both methods. `Smoke-Blind9a3` used
seed 813045. See `HoldoutRules3.txt`, `ScoreBlind.py` and `Dataset.py`.

| Correct out of ten | Old deck | New deck | Old terrain | New terrain |
| --- | ---: | ---: | ---: | ---: |
| Thin panels | 0 | 10 | 0 | 10 |
| Landing gears | 0 | 10 | 3 | 10 |
| Connectors | 0 | 10 | 0 | 9 |
| Suspended wheels | 10 | 10 | 10 | 10 |
| Side, roof and end poses | 7 | 10 | 8 | 10 |
| Slopes and uneven ground | 10 | 10 | 10 | 10 |

The old method refused 62 and the new one refused one connector on
terrain. Neither chose a wrong mode. All 60 decks gave the correct
grid identity. These results concern surface selection only. Poses
can change while settling. Exact rotations of 20°, 90° and 180°,
vertical forward and a combined tilt use synthetic solid geometry
at both cell sizes. A separate game run checked large armour grids
on both surfaces. A 120-pose sample cannot establish reliability
for arbitrary vehicle designs.

The full game fixture then exposed a false ambiguity. The station's
other wheels lay inside the search sphere. Filtering nearby blocks
against the padded child bounds recovered the correct deck from
both wheel and chassis picks (`Smoke-Live9a1`). The first suite,
`Suite-20261215-203421`, recorded the original failure.

The fresh fourth set (`Smoke-Blind9a4`, seed 429513) used the
revised coverage check. The baseline resolved 57, with two landing
gears on terrain and the other counts as above. The new survey
resolved 119 with all 60 deck IDs correct. One tipped landing
gear on terrain required a choice. No wrong mode or identity was
observed. These are separate trials. The one unresolved case
counted against its family in each.

**Review fixes.** Astra reproduced a false positive with a malformed
underside normal and another with contradictory normals at the same
point on one grid. The survey now checks the child normals and the
normal gap on both approaches. Tied hits must agree on contact even
on one grid. An isolated 70 mm pad with 15 mm clearance can give
6 mm along one face normal. If the second face indicates clearance,
the survey cannot count the patch.

In `Smoke-Hard9a1` the inverted plate settled 24.8–26.4 mm into
the deck after a 1.35 m drop. It fell when the deck was removed.
The old 26 mm penetration limit refused this pose. In
`Smoke-Hard9a2` a shorter drop left about 3 mm of penetration.
Allow the observed grid penetration plus 3 mm of scatter, rounded
to 30 mm. Keep the 8 mm clearance limit and terrain calibration.
The same hard drop passed in `Smoke-Hard9a3`. The two-grid deck
gave fixed with no candidate. The child beside the building gave
terrain. The three controlled air gaps measured 22, 62 and 102 mm
and all required a choice. The terrain roof case settled inverted
(Up dot local vertical −0.994). The other terrain plates in this
extra run toppled, so use the held-out poses and synthetic cases
for the side and nose checks.

After the review fixes `Smoke-Blind9a5` (seed 260837) resolved all
120 new examples with all 60 deck IDs correct. The old survey
resolved 57 and refused 63. Neither chose a wrong mode. This trial
used the same fixture families in new locations and poses. It
does not supersede the earlier refusals as evidence of limitations.

**Cost.** On the third trial the median survey took 0.33 ms and the
peak 0.79 ms at tick 360, compared with 0.04 and 0.18 ms before.
On the fifth trial, during other build work, the median and peak
were 0.51 and 2.57 ms. In
`Smoke-Big9a1` both the parent and child had 7,921 blocks. The
direct measurement took 15–27 ms. Two batches of eight guest
measurements averaged about 16 ms each with a peak of 17.7 ms.
The old run (`Smoke-Old9a1`) overlapped other build work and is
unsuitable for a speed comparison. The out-of-game `Alloc` probe
with shuffled blocks and supplied hits measured about 744 KB per
resolve and survey at 7,921 blocks, up from 323 KB. It excludes
game lists, snapshots and voxel reads. These costs apply to a
command only. No idle survey or extra guest queue work was added.

**Before Fable's review.** The first reviewed core repeated all 24 calibration examples,
the cart, the pole and the 12 overhangs in `Smoke-World9a6`.
`Smoke-Ships9aH` confirmed the three powered refusals and all three
fixed results after settling. The same 192 scripts ran in these
probes, `Smoke-Hard9a3` and `Smoke-Blind9a5`. See `FinalIntegrity.log`,
`FinalCheck.py`, `FinalScore.log` and `FinalDataset.log`. Trial worlds
and test mods were archived in `RetiredTrials`.

Both schemas matched. The analyzer build had zero warnings and errors.
All 3,690 unit tests and 44 Torch cases passed in
`Suite-20261215-205019`. Run `2026-12-15T19:51:15.7468067Z` passed
38 and `2026-12-15T19:54:32.2347150Z` passed six on reload.
The cart reported the same station grid from the wheel and chassis.
The mixed plate reported four deck and two terrain patches.
Host and guest delivery ran with supplied cameras and clipboard sinks.
All 195 runtime and 238 other source and tool hashes matched.
All twelve deliberate changes in `Regression-204814` failed the
targeted tests, including malformed underside data, conflicting
faces, missing confirmation and the earlier inverted-plate refusal.
Astra passed the recheck of all four findings, the source hashes,
the final replays and the 120 held-out results.

**Fable's review.** The earlier 120-pose trials used small grids and
decks 12 m above the ground. They did not exercise the example floor
near terrain, large wheels or close large-grid neighbours. Fable
identified these gaps. In `Smoke-Farm9aA` the real processed truck
returned no contacts and the dumpster beside the hangar found
terrain but could not exclude the building. A dense pass in
`Smoke-Farm9aC` found 190 truck contact readings on narrow strips.
The truck has suspension blocks and no attached wheels. None of the
537 source blocks in the hangar is one of the four full armour
subtypes. Better sampling and the clearance test are both needed.

The permanent `farm-support` case uses the planet plan from
`pin-export`. It places the three processed single-grid builders
and checks automatic measurement and explicit XML against each other
at ticks 150 and 360 after creation. It exercises live frames and
supplied tracking rows. The live dumpster lost the remote control
that defines its heading. Its raw grid faces up. The survey must
identify terrain and export must explain the missing heading. The
tracked frame recovers the authored heading and exports ground.
Both frames must export fixed on the truck and identify the hangar.

In `Smoke-Wheels9aB`, sampling only along the middle of the tyre
missed all four small-grid 5×5 cases. `Smoke-Wheels9aC` measured
about 33 mm clearance at the centre and less than 1 mm at a strip
281 mm across the tyre. `Smoke-Wheels9aD` resolved all sixteen
settled four-wheel rigs on 5°, 10°, 12° and 15° decks using 3×3
and 5×5 models at both grid sizes. These rigs use rigidly mounted
wheel blocks. The original matrix also includes suspension subgrids.

**Validation after Fable's findings.** The rules and fixture hashes
are in `HoldoutRules6.txt` and `blind6.txt`. The sixth set
(`Smoke-Blind9a6`, seed 812639) gave 120 correct, zero wrong and
zero uncertain, including all 60 deck identities. The old survey
gave 58 correct and 62 uncertain. This isolates the original six
families. The new checks below are separate and do not inflate those
counts. See `Score6.py` and the matching `Smoke-*` logs.

- `Farm9a6` used a second planet site with the real processed
  builders. Both readings identified the hangar under the truck
  and terrain under the dumpster.
- `Walls9a6` used ten small plates beside large-grid walls at
  different headings with nominal edge gaps from 0.5 to 2.3 m.
  All ten reported terrain. The initial 3.1 m search margin alone
  previously kept the wall in contention.
- `Wheels9a6` used 6°, 9°, 13° and 14° decks. All sixteen rigs
  reported the correct supporting ID and moved on removing the
  decks. In `Rovers9a6` all sixteen terrain rigs reported terrain
  at actual tilts of 2.9–8.0°. An extra run, `Steep9aA`, selected
  slopes before dropping the rigs. All sixteen settled at tilts of
  4.8–15.3° and reported terrain. In the terrain runs the numeric
  label identifies the intended test, and the logged tilt gives
  the angle after physics.

These are checks of familiar models. A different tread profile can
still need an explicit mode. The search uses enclosing boxes, so it
can also refuse when an open frame surrounds empty space. Builds
with more than eight wheels still require a mode. The approved
overhang exception remains in place. The survey never changes the parent.

**Verification after the three fixes.** `Smoke-World9a8` repeated
the 24 calibration examples, pole, cart and 12 overhangs.
`Smoke-Ships9aI` confirmed the powered refusals and identified the
station under each settled ship. `Smoke-Hard9a4` checked the inverted
plates, multiple decks, one supporting ID and the raised controls.
See `Replay6.log` and `Integrity6.log` for the replay and source checks.

Both schemas matched and the build had no warnings or errors.
All 3,699 unit tests and 45 game cases passed in
`Suite-20261215-212913`. Run `2026-12-15T20:30:02.4970590Z` passed
39 including `farm-support`. Run `2026-12-15T20:33:26.5194318Z` passed
six on reload. All 195 core and 240 additional hashes matched.
Each of the sixteen mutations in `Regression-212423` failed its test.
They include removing the wheel correction, skipping the tread strip,
dropping the solid foot and ignoring protruding model bounds.

Astra passed the recheck of all three findings and identified five
thin panels where the separate 40 mm diagnostic scan missed the
contact band. A 7 mm diagnostic replay in `Smoke-Fine9aA` found
all five contacts. The three deck gaps were within 0.002 mm of zero
and both terrain gaps were within 0.11 mm of 50 mm. The logged
positions and vertical components of Up and Forward matched the
originals. See `Fine.log`. This repeat adds no new scored poses
and the dense scan runs only in the disposable test harness.

**After Fable's recheck.** The 260 mm centre preference crowded
out the low edge on a tilted 240-block hull. Removing centre
coverage on all tilted models then lost the drill ship in
`Smoke-Ships9aJ`. In `Smoke-Ships9aK` five variants ran against the
same settled ships. Keeping the 105 mm centre preference on
partial models recovered two contacts on the drill ship. Limiting
that preference to gears and connectors missed both. In
`Smoke-Ships9aL` the final version identified the station under
the drill ship, Constructor and Deterrent with 2, 4 and 6 patches.

`Hull-Replay4.log` records Fable's synthetic box tests with
full cubes marked as in the live snapshot. All 288 combinations
resolved across four hull dimensions, two grid sizes, nine angles,
edge and compound tilts and both surfaces. These are geometric
checks. They do not establish contact rates on rough terrain.
The permanent tests cover the 240-block hull, partial models,
tilted axles, protruding models and unknown wheels. The game
fixture checks full and half cubes and six real suspension wheels.

The first loose tyre kept moving. Pairs of rigidly mounted stock
small 5×5 wheels settled at zero speed. In `Smoke-Spin9aB` the
model extended past its cells, so relying on cell size alone
would have left the square box in use. In `Smoke-Spin9aD` the
round bounds reached about 1.266 m below the axle at both spin
angles. The box reached 1.790 m at 45°. All eight half-block
decks gave the right ID. Repeating the survey with square bounds
on the same builds refused all six turned cases. No half-block
floor qualified as a complete layer.

On the four lower full-cube decks the whole-build plane failed.
The second plane resolved three. At the fourth site the voxel
clearance bound was 64 mm. Both surveys refused that site and
withheld the ID. This is a conservative bound over the read volume,
not a measured terrain contact. All twelve rigs moved when the
decks were removed. The round bounds apply only when excluding
terrain. Task 10a will compare these bounds to the saved pivot
and check the automatic result on respawn.

**Final replay after the hull and wheel changes.** `Smoke-Blind9a7`
(seed 470239) gave 120 correct, including all 60 deck IDs, on
new poses in the original six families. The old survey gave 54
correct and 66 uncertain. The new median and peak were 0.34 and
0.85 ms at tick 360. The 40 mm independent scan missed the contact
strips on G0-3 and G0-6. A 7 mm replay in `Smoke-Fine9aB` found
both within 0.002 mm of the deck at the same recorded positions
and vertical components of Up and Forward. See `Validation7.log`.

`Replay8.log`, `Score8.log` and `ScoreSpin.log` cover the replays
of the ships, 24 calibration examples, pole, cart, 12 unresolved
overhangs, inverted and raised controls, Farm children, ten walls,
48 inclined or terrain rigs and twelve pairs of wheels near terrain.
`Smoke-Spin9aE` repeated the earlier clearance results.
`Integrity8.log` records the source comparison for all eleven runs.

The first suite used a nonexistent small-grid half block in the new
test. The missing-cell check caught it. The fixture now verifies
the actual `HalfArmorBlock` before checking its classification.
Both schemas matched. The clean build and 3,714 unit tests passed
in `Suite-20261215-222637`. Run `2026-12-15T21:27:09.7893839Z`
passed 39 cases. Run `2026-12-15T21:30:31.0343444Z` added six on
reload. All 196 runtime and 240 other hashes matched. Each of the
20 deliberate regressions in `Regression-221412` failed its test.
Astra independently matched all 436 hashes and passed the recheck
of the three changes, hull and wheel evidence and held-out poses.
The disposable trial worlds and mods are archived in `RetiredTrials`.

**Fable's final review passed.** In Fable's synthetic contact tests,
unresolved readings fell from 136 to 78 of 2,880 on mixed shapes
and from 148 to 78 of 4,800 on solid hulls. One previously resolved
566-block winged hull at 12° now required a choice. On a cross-slope,
a raised downhill wing can lie lower along gravity than the belly
that carries the weight. The survey can spend all 24 positions on
the wing. At 12°, 20 of 152 readings on large-grid winged hulls over
128 blocks were unresolved. No wrong mode appeared in these tests.
The simulation supplied the true nearby surface, so it only tested
sampling. This is a known reason to select a mode manually.

Fable measured tread corners up to 28.4 mm beyond the estimated
cylinder on the large `Wheel3x3` and 3.1 mm on the small 5×5.
Allowing for the observed 50 mm terrain offset leaves about 22 mm
of the 100 mm margin in the worst measured case. This is an estimate.
Account for tread reach before reducing that margin. Nearby grids
still use boxes and can cause a refusal or withhold the supporting ID.

The permanent test distinguishes full and half cubes. When the
layer proof next changes, exercise the entire fallback in game.
Start with a floor where only the intact layer can exclude terrain.
Verify that a hole, a damaged cube or a half block under the
footprint each invalidates that proof.

**Offline stock-client test, 2026-12-16.** Hendrik reported that
the measurement and paste test worked in `SY11 Support Local` with
the verified 196-file `Support-04` package (manifest SHA-256 starts
`1D875A5322BC`). The checklist covered automatic fixed on the three
starter ships and ground on the rover, thin feet and inverted build.
`SpaceEngineers_20261216_004718585.log` confirms the world and core
loaded. The clipboard result comes from Hendrik's report. Separately,
the automated replay in `Smoke-LocalPlay9aA` produced all six expected
pins at ticks 150 and 390. The Workshop item remains on `Measure-04`.

### Phase 11 Task 10 measurement previews

[Plan](plans/2026-12-16-phase-11-task-10-drawing-previews.md) at
`2bf1265`. The client draws a cyan **Parent** while the selection remains
current and an amber **Measured** for 1,200 simulation ticks from
confirmation. Another attempt drops Measured immediately. Both request
timeout and the window for access refusals remain 600 ticks. The
drawing branch runs independently of signals. A dedicated session
creates neither a measurement view nor drawing resources.

**What follows the grid.** Each role retains the reference grid's
transform into the measured frame, its sorted mechanical member IDs
and two pairs of box endpoints relative to the pivot. The first box
is the effective footprint. The second shows processed block bounds
when different. The heavier bottom edges and diagonals lie at the
footprint's minimum Y, even if a pivot override moves zero outside it.
The reference moves the whole snapshot. Re-measure after editing,
moving an articulated part or changing suspension. Ground still stores
XZ and yaw. A tipped preview shows the observed pose.

**Private delivery.** A host gets the result directly. A guest receives
one authenticated `SYME` v3 answer. The optional drawing payload costs
120 bytes plus eight per member per role. At 64 members each the two
roles add 1,264 bytes. If that would exceed 4,096 bytes, both drawings
are omitted and the complete base answer still reaches chat and the
clipboard. An oversized base answer fails. Neither drawing code nor
grid events can export XML. A prefab group remains measure-only in
either role.

**Lifetime.** The server checks selected rows on the 60-tick sweep
without walking blocks. A lost parent has its own receipt tied to the
original connection, parent request and generation, even if a report
cancelled the child copy. The client verifies actual mechanical members
and follows the reference only. A replication gap hides the affected
drawing and retries at most once in 30 ticks. A confirmed split, merge
or extra member retires that view. Server selection remains authoritative.

**Player observation.** Hendrik saw EarthEasyStation and Constructor
in `SY11 Support Local` using `Preview-01` (201 files, manifest SHA-256
starts `39714D3636B3`). Measured expired while From stayed. He confirmed
real fixed and ground pastes. The screenshot showed a cyan box edge
behind the first label and question marks where separators belonged.
The revised build uses explicit middle dots, leaves the helper warning
in chat and keeps numeric rotation in chat and the pin. Task 12 can
reuse the role data in its equipped panel with a contrasting background.

**Review and regression checks.** Evidence is under
`..\SY-Phase11-Work\Task10`. The first run `Suite-20261216-012907`
passed 3,745 unit tests and 39 + 6 game cases. Astra reproduced two
invalid replies, a height-only resize issue, a tag over the reticle
and a missing explanation when both roles were parts. The client now
rejects impossible group sizes and child identities belonging to the
known parent even on the short reply. The layout refits at either
dimension change and rechecks the reticle after separating tags.
The part message explains prefab positions. Switching between two
admin identities also retires the old view before drawing.

`Suite-20261216-013738` passed 3,752 unit tests and 39 + 6 game cases
with those fixes. Astra's recheck found one further malformed result.
Only a static base supports grouping in the tracked frame. A grouped
base therefore requires ground. A fixed reply claiming otherwise now
fails before a copy. `bench4.log` records all six original probes
passing with the shorter HUD, plus an interrupted binding and the
session's Draw body with throwing signal and preview adapters. Astra
replayed the malformed fixed reply on both builds and passed the
guard after confirming that the new build left the clipboard and
preview untouched.

**Final automated run.** `Suite-20261216-014655` built cleanly. The
two editor schemas matched and 3,753 unit tests passed. The first
start at `2026-12-16T00:47:25.6021520Z` passed 39 cases. The restart
at `2026-12-16T00:50:43.2571274Z` reached 45 cumulative. Both sessions
were free of mod errors and exceptions. The existing live selection
and bridge fixtures captured line and label calls for real grids
through simulated host and guest requests. The dedicated session had
no preview renderer. `Check4.log` verified 201 core and 242 other file
hashes. All nine changes in `Regression-014657` failed their targeted
tests. The 201-file `Preview-02` package (manifest SHA-256 starts
`A878C883CFE3`) was installed and verified in the disposable offline
core. After Hendrik approved the package, only Unlisted core item
`3856055120` was updated. `verify-Preview-021042.txt` records 201 files
and Unlisted visibility. Compare both downloaded manifests when the
dedicated player session runs.

**Fable review.** Passed on `d4ffb48`. With single-grid selections the
probe measured 128 extra bytes per role and no traffic over 1,100
drawing ticks. The host used direct calls. The bridge game capture
checks segment counts and finite nonzero edges. Exact corners are
covered by unit tests. The offline checks below cover real topology
changes. Guest replication remains open. The parent can blink for one
frame on a new attempt. When the drawing payload exceeds the packet
limit, the parent stays selected but its box stays hidden until a fresh
result supplies geometry.

**Cost.** `Cost4.txt` records 20,000 warmed calls per state on the pure
view, with a stub binding and a counting canvas. Each build used 8,100
blocks. The view and layout allocated zero bytes during the timed loops.
Figures are microseconds per call. A zero median was below timer
resolution. Peaks include scheduling delays. These figures exclude
actual grid lookups, fonts, game rendering and GPU cost.

| State | Update median / peak | Draw median / peak | Lines | Labels | Shadows |
| --- | --- | --- | --- | --- | --- |
| Idle | 0 / 6.9 | 0 / 0.1 | 0 | 0 | 0 |
| From | 0 / 0.9 | 0.4 / 12.6 | 14 | 3 | 3 |
| Both | 0 / 0.1 | 0.8 / 66.7 | 28 | 7 | 7 |

A distinct footprint override adds 12 lines per role. See the
[dedicated checkpoint results](#task-10-dedicated-checkpoint) for the real guest checks.

### Hangar B clearance on tilted builds

Hendrik moved and rolled KCLang Truck #03 in Hangar A. The second
fixed pin placed it about 104° from upright. Reloading that pin and
spawning Hangar B changed the player's measured offset by 0.66 mm.
Forward and up differed by less than 0.007° each. Fixed placement worked.
Automatic measurement refused because terrain might also support it.

The isolated replay recorded two grid contacts and zero terrain contacts.
The lowest corner of the truck's combined box projected 121 mm below
the occupied geometry. This left 42 mm of conservative terrain clearance
against a 100 mm requirement. Projecting each block's occupied cells
separately gave about 102 mm. Keeping protruding model bounds separate
as well gave 163 mm. These estimates use the same voxel data and
margin. They bound clearance conservatively. They do not measure the collision mesh.

**Geometry.** `BoxProjection` converts one world axis to grid coordinates
once. Projecting the extreme corners gives the interval of any local
box along that axis. Use the same axis and origin when comparing grids.
`SupportEnvelope.Lowest` takes the lowest projection across all members,
blocks, protruding model bounds and the existing stock tyre cylinders.
A model completely inside its block's cell box adds nothing. Unknown
wheels retain conservative box bounds. The neighbourhood search, voxel
read, intact deck check, ray budget, pivot, XML and preview stay unchanged.

**Reuse in Task 10a.** Compare intervals for individual truck and hangar
blocks in the planned poses. A gap on one axis rules out contact between
those boxes. An overlap is a candidate for a closer check. Ramps and
half blocks still occupy full cell boxes for this calculation. A live
model box can cover a protrusion. It cannot describe an opening, and
its data may be unavailable before spawning. Test simple shapes and
actual collision surfaces separately before recommending a fit warning.

**Evidence.** See `..\SY-Phase11-Work\Task10\Checkpoint` for both player
pins and `Hangar-B-Support.txt` for the diagnostic runs. `Smoke-Pin10G`
used the production scripts and a disposable copy of the second pin.
At ticks 30, 90, 240 and 600 after the command, automatic fixed matched
explicit fixed XML with 24 positions and 49 casts. Filling the empty
corner with a synthetic model in the detached snapshot restored the
terrain refusal at all four checks. The permanent Farm test also
projects a detached snapshot of the real truck at the recorded tilt.

`Smoke-Pin10H` repeated the check. The hangar supplied the contact.
A nearby wheelbarrow remained a second candidate, so automatic fixed
worked with the selected From while the survey withheld a unique ID.
`Smoke-Pin10F` had incorrectly required a unique ID as well. The repeat
checks permit withholding it and reject an incorrect ID.

**Verification.** Under `..\SY-Phase11-Work\Task10\Clearance`,
`Suite-20261216-023125` built without warnings or errors. Both editor
schemas matched and 3,758 unit tests passed. The first run
`2026-12-16T01:31:55.8707738Z` passed 39 game cases. The restart
`2026-12-16T01:35:13.1177522Z` reached 45 cumulative. The mixed
fixture still refused with two grid and three terrain contacts.
`CheckSuite1.txt` matched 202 core and 243 other hashes. All five
deliberate changes in `Regression-023234` failed their focused tests.
`CheckReplay1.txt` and `CheckReplay2.txt` match all 199 runtime
scripts to the isolated replays.

**Inclined deck check.** Astra reproduced a case with a 4 mm gap on
a continuous sloping deck. The occupied boxes were above the hit while
the broad box extended below it. Uphill terrain prevented horizontal
clearance. Preserve the original broad-box condition for trying the
deck plane. When the tighter height is nonnegative, recheck the broad
minimum only after horizontal clearance has failed. The permanent
test exercises the fallback on a real grid with a synthetic rolled
child and tilted gravity. An intact deck qualifies. A half block,
a damaged cube or a missing cell prevents this proof.

**Final recheck.** Astra passed the corrected fallback. In
`Suite-20261216-023837` the clean build, both schema checks, 3,758 unit
tests and 39 + 6 game cases passed. The run IDs were
`2026-12-16T01:39:10.3934563Z` and `2026-12-16T01:42:23.6343849Z`.
`CheckSuite2.txt` verifies all 445 hashes and the floor and truck
fixtures. `Smoke-Pin10I` repeated the four Hangar B checks with the
final 199 scripts. `CheckReplay3.txt` confirms identical fixed XML,
continued refusal with the artificial protrusion and no inferred
parent. Hendrik reported that the stock-client retest looked good in
`SY11 Preview Local` with `Clearance-02`. The client log
`SpaceEngineers_20261216_024428562.log` confirms the two hangar spawn
commands and the Rail Bridge command. The XML comparison above comes
from the automated replay. The Workshop item retains `Preview-02`.

**Cost.** The Release microbenchmark in `Task10\Clearance` used 250 timed
calls after warmup on the initial fix. With 509 synthetic blocks and 149 protruding models,
median height calculation took 18.4 µs, versus 21.4 µs previously. The broad
projection rose from 21.3 to 27.5 µs. Both projections ran without
allocating. Retaining individual model boxes increased median snapshot
construction from 6.2 to 12.1 µs and allocated about 24 KiB more in this
fixture. With a protrusion on every one of 8,192 blocks the additional
allocation reached 768 KiB. These timings exclude game lookups, physics
casts and voxel reads. All work remains on demand.

### Task 10 offline checkpoint

Hendrik completed the 22-step walkthrough in `SY11 Preview Local` on
2026-12-16. The hangar round trip and its clearance retest are above.
The installed `Clearance-02` core matched all 202 manifest entries.
These observations come from the player, with the mixed support
readings taken from the chat screenshot.

| Steps | Observed result |
| --- | --- |
| 1–2 | A truck spawned on terrain served as From. The wheelbarrow in its bed gave a fixed pin. The static hangar refused fixed without replacing the clipboard. Automatic measurement gave a ground pin with yaw. |
| 3 | Automatic measurement preserved the clipboard and requested a choice. Both manual modes worked with the same From. The survey found three terrain contacts, zero grid contacts and a possible nearby grid in 24 samples. Only the automated fixture demonstrated contacts on both surfaces. |
| 4–7 | Bridge and wagon in either order gave Measure only and preserved the clipboard. A wheel hit showed `Small Grid > Hopper Wagon`. The bridge box stayed put as the wagon moved. See the separate damage case below. |
| 8–10 | Duplicate wagon names were distinguishable. Replacing From removed Measured immediately. Clear removed both boxes and all measurement labels. |
| 11–15 | Full and light HUD retained the previews. Hidden HUD suppressed them. Third person, cockpit, camera and the second resolution were readable. These were view changes with an existing selection. |
| 16 | At about 200 m the label remained readable and the outline nearly vanished. The ordinary and lower edges use fixed 25 mm and 45 mm widths. No distance scaling was added. |
| 17–19 | Splitting From, adding a rotor with a head and merging two grids each invalidated From and removed the cyan outline. |
| 20 | Enabling signals, measuring and resetting signals preserved the previews. The disposable world returned to the default off setting. |
| 21–22 | The wheelbarrow showed both boxes and the Footprint override label. Reload cleared the previews and required a new From. |

The temporary footprint doubled the measured 2.5 × 1.5 × 2 m box on
each axis about the same bottom centre. Only the isolated example was
changed. The restored structures file matched the pre-test bytes
(`D17819C47AEC…`), passed the core XSD and retained the second truck pin.
See `..\SY-Phase11-Work\Task10\Checkpoint\Playtest.md` for the fixtures.

**Damaged wagon.** After parts fell off, the player saw “Mixed tracking”.
A split can remove the original grid from tracking while other connected
grids remain tracked. The exact split was not logged. Keep the refusal
so a prefab part cannot silently become an exportable live selection.
Commit `384fd85` explains partial tracking, suggests an intact copy and
gives separate advice for grids connected across different spawns. It
omits the entity ID. The Release build was clean and the freshly built
`bin\x64\Release\net48` test assembly passed 3,760 tests, including
both orders of partial tracking and the separate-spawn case. The
clearance suite and the offline session predate this wording. Only
`LivePiece.cs` differs among the 202 files in the local core manifest.

### Task 10 dedicated checkpoint

Hendrik completed all 16 steps with one stock client in `SY11 Checkpoint`
on 2026-12-16. Across `Remote-01` through `Remote-05`, server and client
matched all 201 core and 21 example files with no extras. The Workshop
build was `Preview-02`, which predates the local tilted clearance and
tracking message changes. Clipboard and HUD results are player observations.
See `..\SY-Phase11-Work\Task10\Checkpoint\Dedicated-results.md` and the
per-run hash reports one directory above it.

| Steps | Result |
| --- | --- |
| 1–2 | Joined with signals off. The director query preserved the clipboard. Setting the interval to zero produced one admin notice and a logged fallback to 60 ticks. |
| 3–6 | Signals switched live and reset to the original XML. Invalid input left both files untouched. After restart the interval was 120 and signals were on. A chat edit refused to overwrite the manual change to 180. Both files retained their hashes and timestamps. |
| 7–11 | Settings, diagnostics, content, errors and Farm pasted successfully. The settings report included all 32 fields. The error report used the controlled error run. |
| 12–13 | Fixed and ground pins pasted. Measured expired while From stayed. Switching signals off and on preserved previews and the clipboard. |
| 14–15 | From reported preview unavailable outside replication range and returned automatically. Reconnecting cleared the selection. A fixed request then required a new parent and preserved the clipboard. |
| 16 | The same account rejoined without admin access. The known error produced no admin notice. The server logged the refusal at 11:58:42. Hendrik saw no activation, report, preview or clipboard replacement. Both settings files retained their hashes and write times. |

After disconnect and save completion, Torch stopped and the active
configuration matched the original backup. The disposable world’s
settings matched the first clean file. The test backup was archived
outside world storage. Simultaneous observer privacy, independent host
and guest selections and client rendering cost remain unverified. Live
permission changes [passed](#phase-11-closing) with one player in Task 16.

### Task 10 milestone review

Astra passed the one-player milestone with no blockers. The hangar
truck occupies its own structure slot, so the round trip verifies the
[separate-slot export case](plans/2026-12-15-phase-11-task-8a-static-reference.md).
The bridge wagons belong to the bridge prefab and remained measurement
only. The earlier preview covered automatic ground on bare terrain.
The six support fixtures were not all confirmed again on the latest
stock-client build. Wheel clearance remains a Task 10a investigation.

Evidence is under `..\SY-Phase11-Work\Task10\Milestone`. The current
source, including the tracking messages, built without warnings or
errors. Both schemas matched and 3,760 unit tests passed.
`Suite-20261216-120508` passed 39 cases on the first start
(`2026-12-16T11:05:53.8513727Z`) and six more after reload
(`2026-12-16T11:09:11.4888666Z`). Astra checked the reports and
timestamped logs against the 202 core and 243 other file hashes.
In a separate copy, 267 focused tests passed. Restoring the previous
`LivePiece.cs` reproduced three expected failures. The tests passed
again with the reviewed version.

`Stock-client.txt` confirms registration with signals disabled, live
switches and reconnect. `Player-excerpts.txt` records the five server
runs. `Verified.txt` compares the two player packages with the tested
source and checks the ten download reports and Hangar B replay.

### Task 10 private alerts and clearer reports

The [feedback plan](plans/2026-12-16-phase-11-task-10-feedback.md)
covers the four changes requested during the dedicated walkthrough.

- A failed command starts with `ERROR` and a successful result with a
  caution starts with `WARNING`. The client draws a brief red or amber
  notice centered in the lower half of the viewport. Chat keeps the
  reason and remedy. If a setting saves but the live switch fails,
  the error reports both outcomes.
- Single-key queries and the clipboard lists share `SettingsService.Row`.
  It shows the running value first and compares both the startup source
  and value for changes due on reload. For example, setting a world
  override equal to the default can give `60 ticks (default, pending
  source world)`. Resetting it before reload clears that pending change.
- `/sy diag` and `/sy diagnostics` select the same private report. Help
  lists both on one line. The catalogue checks alias collisions along
  with canonical names.
- `/sy content` counts surviving members on the owning definition after
  extensions and validation. The game fixture checks five FarmAnchors
  entries and four Farm slots plus the anchor with the add-on loaded.
  The example alone has four entries and three slots plus the anchor.

**Delivery.** The server chooses severity from the command outcome.
Only the first packet of an ordinary reply carries the label. The
1,983-byte body budget includes the label. Neutral first rows that
look like a label receive an `Info` prefix. Host replies go directly
through the same acceptance check as received replies. The exact
unticketed refusal is labelled only after the pending-request check.

Measurements and reports use their own validated results. A failed
parent replacement reserves room for the previous-parent hint when
applicable. A missing preview in a successful reply gives one warning.
A later replication gap changes the preview label without renewing the
alert. An empty `/sy errors` uses the new ticketed `ReportPacket.Empty`
and leaves the clipboard unchanged. A successful report copy keeps
its ordinary paste reminder regardless of the report contents.

**Review fixes.** Astra identified two gaps in the first version.
An unticketed report denial now consumes the pending request and marks
the connection before presenting the message. A duplicate cannot
cancel a new request started during that callback. The alert also
reserves its measured rectangle for the current frame. The preview
details skip those rows and overlapping projected tags wait until
the space clears. Tests cover a non-admin callback, a new connection,
viewport offsets and alert expiry at 800 x 360, 1280 x 720 and 1920 x
1080. The drawing tests use simulated text sizes. A fresh Astra
review passed both fixes in `Feedback-02`.

**Offline checkpoint.** Hendrik passed seven checks in `SY11 Feedback Local`.
The first two used `Feedback-02`. The default signal query was neutral
and the external edit produced a red conflict refusal. Both left the
clipboard alone. The fixture added one XML comment. The original bytes
were restored before the next test.

Hendrik requested a lower position after seeing the conflict alert.
`Feedback-03` changes only `CommandClient.cs` in the package. Both
captions are now centered at 50% of viewport width and 75% of height.

- Setting `Director.MaxClustersPerArea` to zero gave the amber notice.
  It expired in about three seconds and preserved the clipboard.
- With EarthEasyStation selected, a red syntax error remained clear of
  From and the white reminder. The `/sy diag` report still pasted once.
- With signals on, the alert appeared on light HUD and expired while
  hidden. Returning to full HUD did not bring it back.
- The Signals group paste and single-key query agreed on
  `Signals.Enabled = true (world)`. After each setting reset the main
  file matched the original byte for byte.
- `/sy diagnostics` pasted once. The inventory showed four FarmAnchors
  entries and three Farm slots plus the anchor.

**Verification.** Evidence is under `..\SY-Phase11-Work\Task10\Feedback`.
The build and mod analyzer reported no warnings or errors. Both XSDs
matched. All 3,794 unit tests passed. `Suite-20261216-125712` passed
39 game cases on the first start (`2026-12-16T11:58:00.3741874Z`) and six
more on reload (`2026-12-16T12:01:21.8622531Z`). Both run IDs matched the
reports and the timestamped Keen log. All 203 core and 244 other
hashes matched `Review3`. All 203 core and 21 example files in the
offline installation matched the staged manifests. Astra passed the
position recheck, including the viewport offset, preview collision
tests and the comparison against the earlier position.

All ten deliberate regressions in `Regression3` failed the intended
tests. The placement check also failed against the earlier position.
`Cost3.txt` recorded zero managed allocation in 20,000 warmed draws
each for idle, error, warning and hidden HUD. It checked the caption
and reserved area with a viewport offset at four sizes up to 3440 x
1440. The harness used the actual draw methods with a simulated game
API. Actual client rendering cost remains unmeasured.
`Offline-checks.txt` records player observations separately from the
session and settings evidence in `Offline-final-log.txt`.

**Workshop.** Hendrik approved updating only the existing Unlisted
core test item `3856055120` with `Feedback-03`. The publisher checked
all 203 files against the suite manifest (`7463937AA420…`). Steam
reported the update at 2026-12-16 12:03:37 UTC and confirmed the
item ID, owner, app, title, mod tag and Unlisted visibility. See
`update-Feedback-130338.txt`, `verify-Feedback-130338.txt` and
`Feedback-03-published.txt`. The example and probe were unchanged.

**Dedicated checkpoint.** Hendrik passed all eight checks in
`SY11 Checkpoint`. The server and stock client downloaded the new
core during `Remote-06`. Both sides matched all 203 core files and
21 example files with no extras on both runs.

1. The default signal query gave a neutral answer and preserved the
   clipboard marker.
2. The external edit blocked a signal change. The red alert appeared,
   signals stayed off and the marker survived. The settings file was
   restored byte for byte before testing the warning.
3. Setting the area limit to zero raised the amber warning. Reset
   returned the main file to its original hash.
4. The red validation error left From visible and the white reminder
   readable. The `/sy diag` result pasted correctly.
5. With signals enabled the alert appeared on light HUD and expired
   while the HUD was hidden.
6. The query and pasted group both showed `Signals.Enabled = true
   (world)`. Reset restored the original settings.
7. `/sy diagnostics` and `/sy content` pasted correctly, including
   four FarmAnchors entries and one Farm anchor plus three slots.
8. For `Remote-07`, the same account rejoined without admin rights.
   The test instructions called for `/sy diag` first, then
   `/sy settings Signals.Enabled true`. The server logged one refusal
   at 13:15:08 without recording the command. Hendrik saw one refusal,
   no timeout, no signal change and no clipboard change. The main and
   backup files retained their hashes and timestamps.

The `Remote-06` and `Remote-07` results record player observations.
The corresponding server logs, hash reports and before/after records
are in the feedback evidence folder. The final save completed before
disconnect. The original dedicated configuration matched its backup
after shutdown. No Torch process or UDP listener on 27017 remained.
Astra passed the checkpoint recheck. The client startup log records
3440 x 1440. The earlier preview checkpoint covered a second resolution,
but a second in-game resolution for the new alerts remains unconfirmed.
Live rank changes [passed](#phase-11-closing) in Task 16. Privacy between
two players remains untested.

**Fable review.** Fable passed the checkpoint and reproduced one
ambiguity in the related setting shown below a single-key query.
While a new maximum distance was pending, the minimum distance query
showed the saved maximum without saying when it applied. The local
fix labels that value `Director.MaxSpawnDistance saved 9000 (world)`.
The maximum's own query still shows 10000 metres running until reload.
The same label applies to the related signal timer. Clipboard lists
continue to name only the related key.

`Related-before.txt` records the failing regression test.
`Related-after.txt` records all 42 chat settings tests passing, and
`Related-output.txt` shows both distance and timer pairs. The local
build passed 3,795 unit tests, both schema checks and all 45 game cases
in `Suite-20261216-132426` (39 on `2026-12-16T12:25:01.0324462Z`
and six on `2026-12-16T12:28:18.1016899Z`). Only `SettingsService.cs`
differs in the core from the player-tested `Feedback-03` package.
The label change has automated coverage only.

### Task 10a wheel clearance and fixed pins

[Results, limitations and reproduction](plans/2026-12-16-phase-11-task-10a-results.md)
for the [approved investigation](plans/2026-12-16-phase-11-task-10a-wheel-clearance.md)
at `f993be3`. Task 10b implements the follow-up pivot decision.
The first recommendation for authors is to save and measure
without moving the parked vehicle between those steps.

Hendrik's two ordinary parking passes gave matching chassis poses when
used with their own blueprints. Pairing those pins with the earlier
parked blueprint placed the chassis 227 and 263 mm lower. A deliberate
contrast gave 280 mm lower and the opposite pairing 280 mm higher.
All 69 stock matrix replays settled without loss or damage. On settled
copies the tracked frame reproduced the chassis, while the live frame
could shift a later spawn by up to 318 mm. A matching `as` key kept
the live geometry. Suspension can still change tyre height independently.
On a separate tracked replay the chassis position was accurate but one
tyre started about 41 mm into the deck. All three repeats showed a
marginal jump of 58 mm with 13 airborne steps and no reported damage.
Astra identified this case in the repeat-pin traces. The report
separates it from the original 69 runs. A fresh Astra recheck confirmed
the correction and passed the results.

Keep automatic support, frame comparison and physical fit separate.
Cell and model bounds overlapped the hangar floor on a parked truck.
Do not warn or reject a pin on that evidence alone. Any new frame
advisory needs a reliable chassis match and a plan of its own.

**Unmodified baseline.** Clean solution build, zero warnings and errors,
both schema checks and 3,795 unit tests passed. `Suite-20261216-150035`
recorded 39 game cases on `2026-12-16T14:01:31.7996351Z` and six more
on `2026-12-16T14:05:00.9867998Z`. The two reports, matching Keen
excerpts and output agree. `Verify.py Suite-20261216-150035 Base`
checked 203 runtime and 244 other files against the snapshot.

### Task 10b wheel roll and placement

[Plan](plans/2026-12-16-phase-11-task-10b-wheel-roll.md) at `e4c2b64`.
Compare with `18e4dc7`. Local evidence is under
`..\SY-Phase11-Work\Task10b`. Keep the stock files and private logs
outside the repository.

**Geometry.** In the scratch sweep the zero-roll square changed its
projected half-width by 0.414 radii at the vertical-axle fallback.
The cylinder was continuous there. In 1,000 random directions the
analytic extent agreed with a 4,096-point unit rim within 0.0000003.
See `Run/geometry.py`. The cylinder only changes the default pivot.
The eight corners of every surviving block still contribute to the
measured and per-grid boxes. See the [author guidance](Content-XML.md#measure-a-wheeled-vehicle).

An independent scratch check used Fable's 4,000 seeded assemblies
with randomly oriented gear, connectors and four wheel grids. It
projected the two radial basis vectors in chassis coordinates and
compared the resulting pivot with the production transform. The
largest discrepancy was under 0.000001 mm. After `PieceStand.At` on
flat terrain, the lowest transformed cell corner was within 0.00003 mm
of the surface in every case. See `Base/projects/ScrapyardUnitTests/Authoring/Oracle.cs`
and `Run/OracleResult.txt`.

**Gravity and ground.** The survey still reads live geometry. Its
gravity query undoes the entire pivot shift in world axes. Current
ground pins instead undo the signed box lift for each pose, before
the planet lookup and projection. Known standing maps retain their own
lifts. On 10° and 25° test planes a 0° versus 45° mismatch on one
small 3×3 rover still moved the replay 55 and 145 mm along the slope.
The large 3×3 moved 274 and 724 mm. Reversing the angles or switching
roles reversed the direction. The unit tests check both directions,
the XML round trip and the matched case.

**Survey comparison.** `Run/Survey.cs` used the same synthetic solids
and rays on both builds. `Run/Compare.py` checked 270 cases including
belly, gear, connector, wingtip, airborne and custom wheels, side and
roof poses, and mixed surfaces. Both builds returned 82 floor, 82
terrain and 106 uncertain results. Contact and cast counts, supporting
grid evidence, modes and refusals matched. A second comparison
used 270 tracked groups, including vertical pivots and footprint
overrides. The outcomes again matched and both comparisons kept the
gravity query within 0.001 mm. See `Run/CompareTracked.py` and
`Run/TrackedDiff.txt`. Both probes used constant gravity, fixed nearby
surfaces and no `RoundWheels` entries. Gear, connector, wingtip, side
and roof scenes were synthetic in Task 10b. Fable separately compared
1,500 support envelopes, including cases with round wheels. The outputs
were identical across builds. These checks do not establish a general
success rate.

**Scope of the game trials.** All 249 counted spawns used fixed pins.
They comprised 69 saved rover, 24 repeat, 54 raised, 72 low-floor and
30 tilted placements. The separate `ModsB` trial exported 20 ground
pins without spawning them. Evidence for the ground correction comes
from the planner and geometry tests. Physical replay on slopes remains
open.

**Saved rover.** `Service.py` rebuilt the groups from the private block
lists, recorded world transforms and hubs. Running the previous service
reproduced all five recorded pins exactly, including the automatic
repeat. The changed service regenerated the fixed pins. The original
23 combinations ran three times each on the isolated dev server in
`AuthorB` through `AuthorD`. All 69 settled with five linked grids,
49 blocks, no reported damage or deformation and the correct unique
support grid. Planning and arrival agreed with the independent
prediction within 0.002 mm. See `Run/stockCheck.txt`, `Expected.csv`
and `Replays.csv`.

| Earlier parked file paired with | Previous chassis height error | Fresh pin |
| --- | ---: | ---: |
| First drive | −227.2 mm | +7.1 mm |
| Second drive | −263.4 mm | −3.5 mm |
| Last stop | −280.1 mm | +6.5 mm |

The three roll-only edits displaced the chassis by less than 0.001 mm.
Changing hub positions still mattered. The opposite file pairings
were also within 8 mm. Reusing the old XML with the changed pivot
would move the four matched chassis by 15–312 mm in 3D
(`Upgrade.csv`, calculated before physics). Remeasure existing pins.

**Repeat pins and suspension.** `ComboB` through `ComboD` replayed
the four settled poses with a tracked child and again with a live
child. All 12 tracked replays kept chassis error below 0.001 mm.
The 12 live replays gave errors of 6.4, 7.0, 16.5 and 6.5 mm across
the four poses, each repeated three times. A matching
`as` key kept the live result. No wheels were lost and no damage or
deformation was reported.

The second drive still matters. With tracking, the initial cylinder
overlap was 41.6 mm and the chassis rose 58.34 mm. With live geometry
the overlap was 25.1 mm and the rise was 57.60 mm. Clearance exceeded
10 mm for 13 and 15 steps respectively. Both repeated three times.
Only the tracked result cleared the old jump threshold of 57.70 mm
(47.70 mm matched rise plus 10 mm). The live case is very close.
Allow for suspension movement even with a good pin. These are geometric
clearance estimates from the poses. See `Again.csv` and
`Run/AirComboB.txt`.

**Other decks.** `AxC–E` and `AxH–J` covered 54 raised spawns on
small 3×3, small 5×5 and large 3×3 suspension wheels. The absolute
initial hub gap against the nominal radius was at most 0.004 mm.
The roll mismatch no longer caused the 311, 518 or 1,553 mm initial
errors. Rebound still depended on the saved roll. With large 3×3
wheels at 45° on raised decks, the chassis rose about 455 mm from
its low point, as in the previous matched control.

`LowD–F`, `HalfD–F` and `CrossA–C` covered 72 low-floor placements
on full and half armour. At 45° the largest chassis rises in `low.csv`
were 363 mm with small 5×5 wheels and 507 mm with large 3×3 wheels.
Both matched the Task 10a maxima to 0.01 mm. The 30 tilted placements in
`ComboB–D` included steering, belly and off-road controls. All 156
settled with their wheels and no reported damage. At tick 600 the
small rigs correctly identified their decks in all 90 raised and low
cases. The 36 large rigs still required an explicit mode, consistent
with Task 10a's terrain search limit.

**Definition check.** `ModsB` compared both adapters on a stock top,
a stock ID redefined by the test mod, a new 3×1×3 top and a new 5×1×3
top. All 40 live wheels had the expected types and sizes. Only the
four untouched stock wheels qualified for round terrain exclusion.
Ten 0°/45° fixed pairs agreed within 0.001 mm. The planned chassis
positions matched stock and all 20 current ground calls returned XML
using the planet lookup. The largest chassis rise in this separate
trial was 205 mm. Restoring a base-game restriction in `Gate`
reintroduced a 311 mm chassis shift for the overridden 45° case.
See `Run/Adapters.txt`. These custom definitions test identification
and geometry. They do not establish collision shapes for other mods.

**Expected content.** The Combine Harvester's off-road wheel on
grid 2 raises the default pivot 1.040 mm. Projecting its two radial
axes onto piece Up gives absolute components 0.99999884 and 0.00138711.
Multiplying their sum minus their Euclidean length by 750 mm gives
1.0396 mm. Only its Y values changed in the expected measures, by
1 or 2 mm after rounding. `Smoke-Dump` recorded the new values.
No shipped prefab or author XML changed. The previous and new suites
passed the same cluster plan and pin export checks. Both logged the
same planet offset error of 0.000635228 m.

**Verification.** Exclude the early `AxB` calibration with a stale
expected rig count and `ModsA` with a missing fixture icon and stubbed
ground lookup. `AxB2` and `ModsB` replaced them. `RunCases.ps1`
reuses the corresponding Task 10a observer sources. The trial mods
use private tracing hooks. `Checks.py stock raised low combo hashes`
scores the 21 replay logs and lists source differences. The matching
input files, XML, scripts and logs stay in the local evidence folder.
All 15 deliberate regressions failed targeted tests in a scratch copy.
The restored authoring set passed 316 tests. See `Run/BreakFinal.txt`.
Fable's independent probe and before-and-after results are preserved
in `FableResultReview`. Across 3,000 synthetic fixed-pin round trips
the worst position error fell from 4,784 mm to 0.003 mm.

Clean build with zero warnings and errors, both schema checks and
3,836 unit tests passed. `Suite-20261216-182755` recorded 39 cases
on `2026-12-16T17:28:28.4488002Z` and 45 cumulative on
`2026-12-16T17:31:44.9785679Z`. The output, run reports, Keen excerpts
and manifests cover 204 runtime files and 246 other files. Torch
stopped. No player session or Workshop update was needed.

### Task 11 single measurements with helper blocks

[Phase scope](plans/2026-12-14-phase-11-authoring-and-settings.md#task-11--single-measurements-with-helper-blocks)
and [author workflow](Content-XML.md#measure-an-original-build).
Hendrik retired the batch prototype after the original plan commit
`0012311`. The client retains one parent and copies one eligible pin per
measurement. The author supplies the slot reference. The command set,
help and clipboard permissions are unchanged from Task 10b.

For a live `as` in either role, determine orientation on the original
group. Pass the structure's removal rules through `BlockRemoval.For`
before calculating the pivot and bounds. Read the stored name of a block
that a rule asks for from its builder with `copy = false`, see [which
blocks](#which-terminal-blocks-a-pick-copies). In the installed game,
`MyTerminalBlock` provides the saved custom name on either path.
`MyProjectorBase` clones and remaps loaded projections during a copy.
The ordinary read avoids that work. Keep the physical support survey
on the original blocks. Only an automatic child survey after virtual
removal needs a second measurement for the original gravity point.
Tracked pieces continue to use the stored prefab frame.

Parent selection can suggest an explicit definition after an exact unique
match on the main grid name, including qualified IDs and prefab names.
Chat offers a command only if the parser reads back the exact ID.
For unrepresentable quoting it recommends a tracked copy.
The suggestion compares two views of the same grid directly, even
when filtering changes the block count. The comparison with a separate
saved prefab checks grid size, block count and local bounds first.
These checks flag differences but cannot prove identity. The two
roles carry warnings and comparison data over measurement protocol 5.
The host still uses direct calls. A recoverable oversized child reply
keeps the verified parent available for retry.

The comparison allows 20 mm for pivot and lift differences. Task 10b
saw up to 16.5 mm of movement in matched live rover trials. This is
a warning threshold. The measurement retains full precision.
[Task 16](#phase-11-task-16--measure-clipboard-precision) can shorten
the XML copied to the clipboard.
A fixed result ignores lift on both sides, including automatic fixed.
A later ground measurement refreshes both frames. A static flag by
itself does not trigger a suggestion. Skip suggestions over 1,024 UTF-8 bytes.
A control conflict now tells the author to set Up and Forward.

**Evidence.** Under `..\SY-Phase11-Work\Task11`, `Single3` matches
`Suite-20261216-234517` across 205 runtime files and 248 other files.
Clean build, both schema checks and 3,863 unit tests passed.
The game reports give 39 cases on `2026-12-16T22:46:20.6603691Z`
and 45 cumulative on `2026-12-16T22:50:15.8474566Z`. The Keen excerpts
show 39 and 6 passes. The dev server stopped.

- The original Water Tower #01, Feed Trough and Hangar #01 each
  showed 1.25 m horizontal displacement with a plain live frame.
  Naming the definition with `as` reproduced the processed main grid
  pose within rounding error. Already stripped Tower and Trough inputs
  also went through the comparison. A named landing gear stayed locked
  while its block was excluded from placement.
- Four single measurements were inserted into test slots and reloaded
  on a flat Farm. The plain Fence #01 pin reproduced the quarter-turn
  error. The keyed fence, tower and trough were within 0.001 mm of
  their intended horizontal grid positions and matched the planned
  heading. This checks planning, not the physics after spawning.
  Rail Bridge without the loose groups still differed by 0.298 m
  and reported four groups.
- Ten picks of a small grid with 144 named magnetic plates and 169
  armour blocks recovered all 144 names. Median time was 0.351 ms,
  maximum 0.565 ms on the dev server. The timer covered the ray and
  group snapshot. No loaded projector or full command was timed.
- The six-wheel cart measured with `fixed as` against the Wheelbarrow
  definition returned a pin and a mismatch warning. Matched rover
  spin and suspension comparisons used synthetic unit fixtures.
- Fourteen deliberate changes in `MutateSingle3.py` failed targeted tests.
  They covered removals, gravity, From advice, ambiguity, orientation,
  cockpit warnings, preserving From on an oversized result and quoting
  IDs in chat. The additional checks cover lift on fixed pins, automatic
  From advice, suspension travel, the orientation instruction, static
  flags and long IDs. All 184 selection tests passed after restoring
  the code.

Stock-client checks remain deferred. The old batch prototype is
archived outside the checkout. Its player checklist no longer applies.

## Phase 11 Task 12 — SY Authoring Tool

### Install the SY Authoring Tool

The meter ships in [ScrapyardCore](../mods/ScrapyardCore). For local
play, copy that whole folder under `%AppData%\SpaceEngineers\Mods`
or run [Link-Mods.ps1](../tools/Link-Mods.ps1) from a checkout.
Enable one copy of the core in the world with the desired content
mods. The meter needs no extra HUD mod, probe or world setting. Keep
the core version consistent on server and clients. As of 18 December
2026 the Unlisted Workshop test core contains build 16. The following
HUD changes are local and require a new package for dedicated testing.

Keep `Data/Authoring/SYAuthoringTool.sbc`, `Models/SYMeter.mwm` and
all four `Textures/SYMeter*.dds` files at their original paths.
A missing icon or pale model warrants checking the copied textures
and restarting the client after an asset change. Sources and the
[asset builder](../tools/AuthoringTool/Build.ps1) stay outside the mod.
The automated world loads `ScrapyardTests` in place of the core.
The link script supplies those same asset directories, scripts and
placeholder prefabs to that test mod.

Use [the meter guide](Content-XML.md#use-the-sy-authoring-tool)
to equip and measure. In Creative the toolbar can supply the tool
without a physical item. Keep the physical and hand subtypes identical
and lower-case for the grip and saved shortcut. The public definition
lets the game restore slots during load. During play each non-admin
client hides it from G. Reopen G after a role change. Neither a saved
shortcut nor a transferred meter grants permission.

### Task 12 meter checks

On 17 December 2026 the final build 16 run passed 4,004 units and
45 Torch cases on 01_211_019. The game test used real grids with injected input,
camera and clipboard callbacks. Before selecting From, aiming at a
child on a grid deck and clicking produced no measurement. After
selecting From, Auto, Fixed and Ground agreed with the expected XML
through both the direct host and simulated guest paths.

A separate scratch run used small synthetic grids. From and Auto
requests took 97 and 105 bytes. The fixture replies took 298 and
614 bytes. Nine simultaneous guests filled eight queue slots and
received one immediate reply. Eight ticks drained the queue one
pick at a time. Across 250 warmed host selections the median was
0.015 ms and the 95th percentile 0.017 ms in that fixture.

In the build 16 trial over 100,000 simulated idle client ticks with a retained parent,
two cached layouts performed one font sample each per tick. The
test recorded zero managed bytes allocated on that thread and no
picks, support casts, packets or copies. It excluded game adapters,
the server sweep and rendering. From the two- and eight-row limits,
`HudPanel.Draw` submits at most 20 text calls and 20 rectangles across
both panels per frame, including the ruler, accents and expiry line.
This bound excludes world previews and alerts. See the [Phase 11 handoff](plans/2026-12-15-phase-11-handoff.md#task-16-results)
for the subsequent offline and dedicated player results. Actual rendering
cost remains open.

### Task 12 follow-up — Stable measurement details

The [HUD plan](plans/2026-12-18-phase-11-task-12-stable-hud.md) keeps
selection details in the upper right even when the author puts the
meter away. `MeasureLayout` measures the strip to position the details.
Only the equipped meter displays controls. The eight detail rows keep
their own bounds and the timer bar follows the original 1,200-tick
deadline. A separate two-row footer shows red errors for 300 ticks
and green copy confirmations for 180 ticks. It can disappear without changing
the position of the bar or the rows above it.

`ToolControls` holds the failure code and action. The caption comes
from local text. A new measurement, loss of eligibility or unequip
clears the feedback. Chat alerts have an independent lifetime.
If an error needs the strip's space, the controls yield to it and
input disarms. An unavailable display cancels pending handheld copies.
After a temporary layout failure the original deadline still applies.
When the panel cannot draw, ordinary preview labels can still appear
on an eligible HUD. Missing-grid notices and projected tags use the
rectangles actually drawn.

Build 17 passed 4,185 unit tests and 45 Torch cases on 18 December 2026.
All 22 captions fit the installed White font metrics at 1080p and
1440p. A scratch copy used simulated game interfaces for display,
input and recovery checks. After trying build 17, Hendrik asked for
five seconds to read errors. Build 18 changed only that timer at
runtime and passed the same suite. Hendrik confirmed the new timing.
See the [handoff](plans/2026-12-21-phase-11-handoff-archive.md#build-18-hud-check)
for the run IDs and outstanding visual checks.

### Task 12 follow-up — Parent wording

Build 19 uses **Parent** in the details panel, **[P] Parent** on
the grid and `/sy measure parent [as <structure>]` in chat. The
[plan](plans/2026-12-18-phase-11-task-12-parent.md) changes the
catalogue keyword. The parser and wire action are unchanged. The
former selector has no alias. Quote a structure named `"parent"`.

The White font renders `[LMB] Set parent` slightly wider than
`[LMB] Pick child`. Reserving the wider label keeps the right-click
shortcut aligned across modes. The full placement shortcut fits at
1920 × 1080 and 3440 × 1440 at 100% scale. See the
[build 19 checks](plans/2026-12-21-phase-11-handoff-archive.md#build-19-parent-checks).

### Task 12 follow-up — Muted steel HUD

Build 20 applies the [muted steel palette](plans/2026-12-18-phase-11-task-12-muted-steel.md)
to the meter's upper-right controls, details and feedback. `MeterColours`
defines panel colors. `OverlayColours` keeps the bright text drawn
directly over the world for projected labels and typed command alerts.
The 3D outlines retain their original colors.

Each `PanelLayout` row defaults its left bar to the label color.
The heading and placement rows override it with gray so the text
stays off-white. The timer follows Measured. Both lines of a wrapped
error use the same red, including in the compact fallback.
See the [build 20 checks](plans/2026-12-21-phase-11-handoff-archive.md#build-20-muted-steel-checks)
for the comparison with build 19.

## Phase 11 Task 13 — Ground contact

The [4c checkpoint](plans/2026-12-21-phase-11-handoff-archive.md#step-4c-evidence)
records the tested controls, clipboard and native paste behaviour on
the local build. The [4d results](plans/2026-12-21-phase-11-handoff-archive.md#step-4d-evidence)
cover the following physics ticks, drawing and survey recovery.
The [Task 13 plan](plans/2026-12-18-phase-11-task-13-ground-contact.md#decision-after-the-multiplayer-probe)
explains when the client can adjust locally and when the server must
handle adjustments. Copy always requires a fresh server check.

### Step 1. Predict placement and observe wheels

The full planner and the inspection share the same two passes over the
terrain. The first records the surface and fits a plane. The second
finds extrema along the normal. Each pass can resume on the next tick.
The planner still finishes a spot synchronously. Its quick look uses
the four corners and centre. Only an inspection records points for
drawing. The 64 slots include the corners, the pivot if inside the
footprint, and the controlling low and high points. Extra small-grid
checks reuse the buffer and report a buried grid separately.

A tracked inspection keeps the loaded piece, footprint, limits and
burial. A paste uses its mechanical group, the world burial setting and
the default terrain limits. The local map uses the effective bottom
pivot and projected heading. The trial leaves the loaded definition
intact. Its height map ignores deck surfaces and voxel edits.

Wheel readings are independent of placement. Each confirmed point is
the first external ray hit, verified from another direction. The
physics query identifies a grid, so only a tyre alone on its grid can
own a marker. On a slope, the hub can sit above the ground while
the tread rests on it. A confirmed tread contact takes precedence.
Report a gap only when every required probe confirms clearance.
A miss, a skipped retry or a conflicting reading leaves the gap
unknown. Use the smallest confirmed clearance above the resting
position. Subtract the 0.05 m resting offset on terrain. A probe
0.01 m above its resting position therefore reads 0.01 m on either
surface. On a cross slope the opposite edge of the tread can still
touch uphill of the probes. Describe the result as a gap at the
probes. Measure keeps its raw distances for classification and logs.

The survey checks up to eight wheels within 24 columns and 72 casts.
Measure still refuses builds with more than eight wheels.

### Step 4d. World drawing and movement

The client projects the current and predicted bottoms using the
effective box minimum Y and the two piece transforms. It clips lines
to the viewport and around the actual alert, strip and details
rectangles. The signed extrema use the fit’s selected sample indices.
Leaders terminate at observed support points. The draw path reads
neither terrain nor physics. Losing support retires the affected marks
and invalidates the panel’s cached hit count. Recovering a revision
without its survey clears all marks until the next live survey.

Both outlines use screen sprites. Buried edges remain visible through
terrain and edges with one endpoint behind the camera disappear.
[Step 4e](plans/2026-12-18-phase-11-task-13-ground-contact.md#4e-depth-and-alignment)
covers depth and clipping. The optional motion trace keeps the first
failure’s member, reason, value and limit together across updates.

After the controlled turn on tick 456, both observers rejected the
live dirt rover on tick 457. Its reference grid turned at 0.02144 rad/s,
over the 0.01 rad/s limit. The earlier failure log alone cannot prove
its cause. No tolerance changed. A tracked rover keeps its authored
bounds. A live paste can exceed the 2 cm corner limit at intermediate
wheel angles even when the hub remains fixed.

In the separate deck test, the chassis had its horizontal and angular
velocity reset each tick, with vertical travel free. One wheel received
4 rad/s about its axle before each physics step. All 120 observations
showed rotation, deck contact and slip. The chassis moved 57 mm and
the driven hub 30 mm by the final sample. Treat this as loaded motion.
The fixed-hub comparison comes from controlled poses.

### Step 4e. Ground depth and alignment

The client collects local cell bounds during the motion reads that
validate a new binding. Each member contributes all eight corners in
the original piece frame. Missing bounds suppress the outlines.
A retained motion anchor keeps the grey frame through verified Copy.
The shift uses the current reply’s effective box in its live and
predicted poses, projected onto the stored terrain up vector.

Clip to the positive near plane before projection. Cut around the
actual HUD panels with three pixels of clearance. Convert each screen
fraction back to a world fraction using both endpoint depths. The
client submits a tapered WhiteDot quad for each surviving interval
and draws a faint dashed projection over the scene. The grey box
and dashes are two pixels wide. The amber bottom is three pixels
wide and the cyan guides one. Dashes also cross the visible part
of an edge. Hendrik accepted the wider lines in the stock client.
See the [4e evidence](plans/2026-12-21-phase-11-handoff-archive.md#step-4e-evidence)
for the comparison with 4d and the scope of each test run.

At most 20 edges can each leave four intervals after three panel cuts.
That bounds the outline at 80 quads plus up to 32 dash sprites per
interval on the 16 non-guide edges. The markers and captions use
the existing budgets. Guides require all four bottom corners to
agree horizontally within 2 cm. This does not change selection.

### Step 4f. Parked rover observation

The private diagnostic copy retained independent client and server
motion anchors after the real selection failed. Each observer checked
every applicable motion limit on every update. Only a real planner
run could supply a site or slope comparison. No observer could issue
an action or restore a lost selection.

In [seven parked trials](plans/2026-12-21-phase-11-handoff-archive.md#step-4f-player-trials)
the proposed angular and axle allowances kept the same three trials
as the current checks. In [five movement trials](plans/2026-12-21-phase-11-handoff-archive.md#step-4f-movement-trials)
each live selection was already stale before the manoeuvre. Chassis
translation alone cannot explain the losses. The current limits,
latched invalidation and fresh server Copy remain unchanged.

### Host timing to usable Ground display

Hendrik ran the separate offline timing copy on EarthEasyStation on
20 December. After one live pick it injected input and used a simulated
clipboard. C adjusts locally. B omits the fit and adjusts on the server.
The queued case held each server request for 21 updates. The client
used the normal HUD and world drawing. Time ends at successful draw
submission. It excludes scanout and system clipboard latency. See
`../SY-Phase11-Work/Task13/Step4/Step4d/Host.md` for scope and evidence.

Each row covers 30 trials. Entries show median, 95th percentile and
worst, or a single value when all three agree. Updates count from the
update consuming the input. The frame column measures the largest draw
interval seen during each trial. Calls count Ground service work.
Bytes count the encoded direct reply. The guest probe score is unchanged.

| Mode | Queue | Action | Updates | Milliseconds | Calls | Reply bytes | Worst frame interval (ms) | Draws |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| C | idle | Inspect | 4 | 72.337/74.336/74.411 | 893 | 1433 | 22.391/23.061/23.111 | 5 |
| C | idle | Adjust | 0 | 1.324/1.524/4.197 | 0 | 0 | 16.702/17.01/19.636 | 1 |
| C | idle | Copy | 4 | 72.443/74.231/75.666 | 893 | 1449 | 21.796/22.958/24.38 | 5 |
| C | queued | Inspect | 25 | 422.372/424.251/425.701 | 893 | 1433 | 21.422/23.707/24.401 | 26 |
| C | queued | Adjust | 0 | 1.313/1.469/1.494 | 0 | 0 | 16.691/16.956/16.979 | 1 |
| C | queued | Copy | 25 | 422.468/424.036/424.447 | 893 | 1449 | 21.83/23.856/23.968 | 26 |
| B | idle | Inspect | 4 | 72.357/75.782/76.117 | 893 | 1431 | 21.772/24.483/24.796 | 5 |
| B | idle | Adjust | 2 | 39.076/40.863/40.978 | 0 | 1447 | 20.866/22.904/24.001 | 3 |
| B | idle | Copy | 4 | 72.42/74.012/74.128 | 893 | 1447 | 21.677/23.485/23.753 | 5 |
| B | queued | Inspect | 25 | 422.389/424.061/424.143 | 893 | 1431 | 22.359/23.565/24.276 | 26 |
| B | queued | Adjust | 23 | 389.027/390.951/392.184 | 0 | 1447 | 20.98/22.862/22.923 | 24 |
| B | queued | Copy | 25 | 422.453/424.736/424.752 | 893 | 1447 | 21.44/23.31/23.473 | 26 |

## Phase 11 Task 14 — Loot rule authoring

See [Check loot rules](Content-XML.md#check-loot-rules) for the controls
and examples. The [plan](plans/2026-12-20-phase-11-task-14-loot-authoring.md)
and [controls amendment](plans/2026-12-21-phase-11-task-14-loot-controls.md)
landed in `f3b4a59` and `16a1a17`. Steps 1–4 landed in `4ff0d61`,
`25d47bf`, `f926d9a` and `e5a156a`.

### Selector and scope

`LootRead` uses the server ray and exact cell check. It preflights
`BlocksCount` and the grid bounds before enumeration. It avoids the
full measurement snapshot because terminal block builders can include
inventory contents. The picker reuses the aimed grid’s block listing.
An armour hit can identify a piece for a scan. Its slim block must
still be the same object at the minimum cell when the server replies.

Inspect requires a live inventory block. Before copying, the client
checks the grid, minimum cell, block entity and definition again,
including on the host. A newer copy intent, lost access or loss of
handheld focus can revoke permission. `LootSelector` strips the builder
prefix, validates the selector and escapes XML attributes. Only a
known empty subtype becomes a wildcard. A missing read or a fragment
over 3,840 UTF-8 bytes fails. The clipboard helper returns no success
flag. Only a paste verifies delivery.

`LootScope` resolves a piece through the cluster table and
`ValueResolver.LootFor`. It includes tracked split parts in queue
order, watches excluded grids and checks both saved and live claims.
An ownership event can fire during the owner read itself. Recheck
eligibility before publishing. An NPC transfer that leaves eligibility
unchanged can keep the scan. Reject pieces still spawning and groups
that cross a piece boundary. A paste uses only the aimed mechanical
group and a loaded set, without processing or claim exclusions.

`LootEligibility` supplies the same type and subtype comparison to
`LootRoll` and `LootTally`. The tally evaluates each rule independently
on the original candidates. A block counts once per matching rule,
even with several selectors or inventories. Keep original rule numbers
across validation gaps. The roll can still give a later rule a block
skipped by an earlier one. Sampling the cluster’s pending flag at
publication neither advances the queue nor establishes a fill.

### Work limits and private delivery

`LootServer` shares the authoring pick throttle with Measure and Ground.
It rotates through one job per update. Collection can start matching
immediately. A separate turn verifies the hit and candidates before
publication. The following limits apply to authoring.

| Resource | Limit |
| --- | --- |
| Inspect | Aimed grid only, 8,192 blocks and 1,000,000 bounding-box cells |
| Scan | Same aggregate limits over up to 64 grids |
| Preview set | 256 rules and 4,096 selectors |
| Matching | 65,536 comparisons per job, 4,096 per update. Charge all selectors for each distinct candidate definition, even on a short circuit |
| Server | Eight active jobs with a 300-update deadline and eight retained scans |
| Retained checks | 64 grids per update and up to eight candidate identities per scan per update |
| Delivery | 4,096 bytes per packet, up to eight rule rows and 48 markers |

Both direct host and guest use the private report protocol. Correlate
replies with the connection and request ticket. Keep totals, aimed
matches, scope and warnings even when optional rows and markers must
be omitted. Fail if mandatory data cannot fit. Prioritize the aimed
candidate, then overlaps, then other blocks in candidate order.
`LootBinding` checks local identities and updates marker positions
with grid motion. Block events invalidate watches. The rotating
identity check can take 1,024 updates to catch a silent change on a
full target. Inventory deposits and withdrawals do not invalidate it.

### Picker and retained results

Wheel requests use separate tickets. The client combines steps while
one request is outstanding and spaces sends by six updates. The
server accepts one per peer per four updates. A request times out
after 180 client updates. Keep the last drawn key as a label and
show loading after 15 updates. A fresh click requires the final
choice to have been drawn. The wheel supplies a paste-only key.
Reusing a key without scrolling requires the same live server watch,
connection and group. Typed paste scans always require a name.

The client sends a watch pulse every 300 updates. Confirmation renews
the 1,200-update contact timeout without rescanning. Drawing the result
resets a separate 3,600-update hidden timer. Showing only the picker
does not. Spectator mode can suspend the picker while the old result
is visible. Drawing, marker checks and the hidden timer use the same
visibility test. Expiring an old scan leaves a newer choice intact.
Explicit Clear cancels both. Handheld feedback stays on the HUD and
typed messages stay in private chat, even for delayed replies.

### Task 14 evidence

The scratch records under `..\SY-Phase11-Work\Task14` distinguish
simulations from game checks. Step 1 compared 500 generated cases
with the old roll and an independent tally. Step 2 compared queue
calls across 256 seeds with and without preview work. Step 3’s
eight simulated guests finished in 136 updates at the comparison
limit. That test used fake reads and excludes native group discovery,
network transit and drawing.

The [final run](plans/2026-12-21-phase-11-handoff-archive.md#task-14-evidence)
passed both schemas, 4,986 unit tests and 46 isolated game checks.
The game verified wheel reselection, rescanning without chat, watch
renewal and invalidation on edit. Nine deliberate regressions failed
their targeted tests. All 1,617 focused tests passed after restoration.
Hendrik reported an overall pass on **SY11 Loot Feedback Local**.
There is no separate result for each checklist item or resolution.
Independent guest privacy, replication, access changes, reconnect
and rapid scrolling on a slow server remain [open](Handoff.md#open-player-checks).
Access changes of a single player [passed](#phase-11-closing) in Task 16.

## Phase 11 review fixes

The [review plan](plans/2026-12-21-phase-11-review-fixes.md) landed
in `980407b` and the code and tests in `3921e89`.

### Recreating an ended cluster

`/sy repeat <id>` needs a live record. Use `/sy clusters` to find
live IDs. Once a cluster ends, use the original theme or structure
key, seed and full-precision site to recreate the plan. For example,
substitute the recorded values in the appropriate command.

```text
/sy theme ScrapyardExample/Farm seed <n> at <x> <y> <z>
/sy structure "ScrapyardExample/(NPC-SY) Hangar #01" seed <n> at <x> <y> <z>
```

For manual spawns, save the first command reply. If `Logging.Debug`
was enabled at spawn, check `Scrapyard-A.log` and `Scrapyard-B.log`
in server world storage. `/sy diagnostics` identifies the active
file and reports omitted lines. The logs rotate on load and can
fill up. Enabling `/sy debug on` later cannot recover an earlier
spawn. Debug remains off by default.

### Clipboard and access checks

A delayed report could finish between a handheld click and the next
simulation update. `CommandChat.BindAuthoring` now gives Measure and
Ground a callback to retire older report and Loot copies when they
accept a copy click. Measure checks the next update against the pick
cooldown before cancelling. Ground uses the displayed action so
Refresh preserves a report. A later copy request can supersede the
click during access, focus or camera callbacks. `ReportClient`
rechecks the pending request after the admin callback before
handling a ticketed reply.

Typed Ground Copy shows the exact attribute and **Sent to clipboard.
Paste to verify.** The helper does not confirm the OS contents.
The handheld confirmation remains on the HUD.

Command refusal and report access checks share `AuthoringRevocation`.
It attempts cleanup for Loot, Ground and Measure in order for the
affected player, even if a service or its error handler throws.
Tests injected failures and repeated cleanup. Live role changes of a
single player [passed](#phase-11-closing) in Task 16. Those with a second
player remain a [player check](Handoff.md#open-player-checks).

### Review fix evidence

The final run is under `..\SY-Phase11-Work\ReviewFixes-980407b\Spacing`.
See `verified.log` and `Suite-20261221-110822`. Both schemas and
5,015 unit tests passed. The first run `2026-12-21T10:08:59.5129133Z`
ended with `NEXT passed=40 failed=0`. Reload
`2026-12-21T10:12:24.6247293Z` ended with `DONE passed=46 failed=0`
and `RESULT: passed`. Keen logged the corrected replies for missing
ID 999999 and ended ID 4 at 11:11:27.6049 and 11:11:28.1051.
Keen recorded no errors. Torch recorded the two known Workshop
metadata HTTP 400s. The dev configuration and mod links matched
after shutdown. The forced stop leaves graceful unload untested.

All 15 deliberate regressions failed targeted checks. After restoration
408 focused checks passed, including a scratch repeat test. Astra
found that a click during the cooldown could cancel a report. The
fix passed 44 independent host and guest simulations covering 0–21
elapsed updates. A one-tick error failed at 17 on both paths. Astra
approved the recheck. These simulations do not verify a real paste.

## Phase 11 Task 16 — Measure clipboard precision

The [precision amendment](plans/2026-12-21-phase-11-task-16-pin-precision.md)
landed in `ef393a3` and the implementation and tests in `a7580c2`.
After a successful exact export, `MeasureClient` asks `PinXml.Clipboard`
for the [shorter text](Content-XML.md#precision-of-copied-pins).
It rounds the original doubles with midpoint ties to even, prints
invariant decimals and wraps a rounded yaw of 360° to zero. The
exact placement and its XML stay together. The server, protocol,
preview and separate Ground tool keep their previous precision.

The client reads the proposed pin with `DefinitionBuilder.Pinned`.
Each stored offset must be within 1 mm. Ground keeps the `1e-5`
unit heading direction check. Fixed uses `PlanJob.Local` and checks
the combined rotation across all three axes. Both rotation and the
shortest change in `PinnedTurn` must stay within 0.005°. Switching
between Forward and Up near vertical also forces a complete fallback.
The live check covers the local frame. The exact API still checks
ancestor-relative heading when supplied with a standing ancestor.

### Precision replay and verification

Evidence is under `..\SY-Phase11-Work\Task16`. In the first replay
(`Local`), Hendrik confirmed tool switching and remapped Reload.
The moved truck and its settled replay differed by 0.306 mm in 3D
and 0.000039° in heading. These differences include settling.

On the revised core, Hendrik pasted Fixed truck and wheelbarrow pins
and a Ground pin with yaw 359.9979° in `SY11 Pin Precision Local`
on client `01_211_019`. Only the disposable hangar’s direct truck
slot changed. Hangar B looked correct and its Fixed paste matched
the moved truck’s XML byte for byte. This establishes agreement at
the exported precision. The separate seed 110 flat-terrain planner
check found a 0.000216 mm position error and identical axes before
physics. The actual site’s pre-physics pose was not recorded.
See `PrecisionFinal\Local` for the pins, logs and single-slot diff.

Fable’s review led to test-only refinements. The in-game delivery
check reloads the captured clipboard as a slot and checks the pose
independently of the formatter. All 269 core files matched the player
build. See `PrecisionRefinements\verified.log` and
`PrecisionRefinements\Suite-20261221-154702`. Both schemas and
5,038 unit tests passed. Run `2026-12-21T14:47:45.1114646Z` ended
with `NEXT passed=40 failed=0` and reload `2026-12-21T14:51:11.9288005Z`
with `DONE passed=46 failed=0` and `RESULT: passed`. Keen logged
no errors. Torch recorded the two known Workshop metadata HTTP 400s.
Tests caught all 11 deliberate regressions. All 215 focused checks
passed after restoration. Astra approved the final results.

### Suggested definitions from the tool

The [plan](plans/2026-12-22-phase-11-apply-suggested-frame.md) landed in
`5e8db0e` to `99a493d`. In Measure, Shift + LMB repeats the pick of the
current mode with `MeasureRole.Definition`: the suggested definition, or
the one the role on show already uses.

- **The server checks the grid.** Only it knows what a ray hits, and a
  wrong parent pick would already have replaced the selection when the
  client noticed. The request carries the main grid's entity id
  (`MeasureRequest.Expect`), and `SelectionService.Pick` refuses a group
  without it before the build is resolved. A tracked build would
  otherwise answer with an error of its own. This made `SYME` version 7.
- **The child's result stays for another try.** An applied child pick does
  not clear `MeasureClient.Last` and starts its 1,200 ticks again. That is
  longer than a reply (600) and its error (300) take, so a retry never
  turns into a live pick while the error is still shown. Do not set the
  result aside and restore it. The view would drop its binding and miss a
  split of the grid.
- **It repeats a definition in use.** Otherwise the second Shift + LMB
  would copy the uncorrected live pin.
- A press is dropped when its role was withdrawn before the update.

`SuggestedFrameTests` covers the control and the panel. No test reaches
the branch of `MeasureClient.Complete` for a pin that cannot be exported,
which is older than this change. A definition that cannot measure the
build at all is still suggested, and applying it fails.

### Tracked pieces with several poses

A record has the structure's key and not its pose, so `LivePiece.Tracked` reads every
piece in the frame of the piece as built. `HasPoses` says that this may be wrong:
the piece is tracked and its structure `HasTurnedPose`. It is a flag of its own on
both wires, as `FrameNotice` can already say that other groups respawn, which made
`SYME` version 8 and the Ground messages version 2. A role that has it and isn't
tracked is refused as malformed. A part is read from its live grids and has no flag.
The `Frame` row of Ground has no room for the warning beside `other groups respawn`,
so it has a row of its own.

### The facing of a copied piece

The [fix](plans/2026-12-22-phase-11-stripped-build-facing.md) landed in
`cd8a9e5`. Hendrik found that applying the hangar's definition to a pasted
hangar left "Axes 90 deg off". The spawned hangar has lost its Remote
Control, so the copy took the axes of its grid and its pin was wrong.

`PieceMeasurer.Rotation` now takes the facing from the stored measure of
the definition if processing removes the block that sets it
(`FacingRemoved`), the build's own pick is not such a block, and
`GridMeasure.Matches` finds the same count, size and bounds. In all other
cases the build decides as before.

- **The gravity point keeps the first facing.** `LivePiece.SupportPoint`
  measures again with the helpers counted. That second measure could
  match when the first did not, or the other way round. The point was up
  to 8.5 m off in the tests without the passed rotation.
- **What a match cannot tell.** If an armour block was replaced by a
  cockpit that faces another way, the pin fits the saved prefab and there
  is no warning. Two linked grids of equal count, size and bounds can be
  taken for each other. None of the 369 prefabs in `mods` and
  the reference mods has such a pair.
- With the fix disabled, stripped copies of Hangar #01 and Water Tower #01
  were 90 degrees off and the Feed Trough 180 (`facing-old.log`). Fence
  #01 has a `Yaw` and was right. `OriginalFrames` now requires the saved
  pose from all four, `CopiedFacingTests` covers the conditions.
- Hendrik confirmed the turned pins for a pasted Hangar #01, as parent and
  as child, in the stock offline client on 22 December 2026.

### Pick timings on a station of terminal blocks

Hendrik ran the timing copy of `cd8a9e5` on the stock offline client on
22 December 2026. Three manual picks gave the rays. A driver then replayed
them through the tool's normal input, with a simulated clipboard. The
station has 1,440 blocks in 12 x 10 x 12 cells, 1,152 of them terminal: 936 containers with 24
stacks each, 96 programmable blocks with 3 million characters of program,
48 batteries, 48 lights and 24 LCD panels. The twin has the same shape in
armour. After three warm-up rounds each row covers 30 picks, alternating
between the two. No pick was refused and none timed out. Simulation speed
stayed at 1.0. At most one request waited.

Entries are median, 95th percentile and worst in milliseconds. "Slowest
update" is the server work of the slowest update of a pick. "Builders" is
the time in `GetObjectBuilder` for terminal blocks, over all snapshots of
the action and part of the server work. "Draw interval" is the longest one
between two Draw calls during the pick.

| Action | Station | Snapshots | Updates | Server work | Slowest update | Builders | Draw interval |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Measure Parent | terminal | 1 | 0 | 5.87/7.21/8.34 | 5.87/7.21/8.34 | 3.70/4.86/6.28 | 22.67/24.16/25.05 |
| Measure Parent | armour | 1 | 0 | 1.39/2.82/3.03 | 1.39/2.82/3.03 | 0 | 18.14/19.55/19.77 |
| Measure Child | terminal | 2 | 0 | 5.66/6.54/6.61 | 5.66/6.54/6.61 | 3.65/4.44/4.44 | 22.50/23.25/23.36 |
| Measure Child | armour | 2 | 0 | 1.40/2.73/2.95 | 1.40/2.73/2.95 | 0 | 18.25/19.70/19.82 |
| Ground Inspect | terminal | 3 | 2 | 16.22/18.93/32.97 | 6.22/8.62/14.33 | 10.25/12.76/21.33 | 22.81/24.72/24.98 |
| Ground Inspect | armour | 3 | 2 | 3.97/5.49/5.51 | 1.40/2.83/2.85 | 0 | 18.14/18.53/21.64 |
| Ground Copy | terminal | 2 | 2 | 10.54/12.14/12.30 | 6.11/6.33/6.53 | 6.62/8.08/8.29 | 22.68/23.05/23.12 |
| Ground Copy | armour | 2 | 2 | 2.61/4.22/4.28 | 1.33/2.90/3.01 | 0 | 17.94/19.39/19.52 |
| Ground Adjust | terminal | 0 | 0 | 0.01/0.01/0.01 | 0.01/0.01/0.01 | 0 | 16.70/16.86/16.93 |
| Ground Adjust | armour | 0 | 0 | 0.01/0.01/0.01 | 0.01/0.01/0.01 | 0 | 16.73/16.95/17.26 |

Idle draw intervals were 16.68, 16.81 and 18.35 ms with the Measure view
and 16.66, 16.84 and 16.92 ms with the Ground view, each over 300 frames.
Hiding the views changed neither median by more than 0.01 ms. The views
themselves took 0.04 ms (Measure) and 0.21 ms (Ground) per Draw call.

- **Every pick on the terminal station lengthened a frame**, by 4.3 to
  8.4 ms, about 6 ms in the median. On armour the median was about 1.5 ms.
  The medians match the server work of the slowest update. Single Ground
  picks differ by up to 7 ms. In Inspect round 25 on the terminal station
  the slowest update took 14.33 ms and the draw interval 23.79 ms. Inspect
  round 9 on armour reached 21.64 ms with 1.39 ms of work, unexplained.
- **Most of the extra cost is the terminal builders.** They also copy the
  inventories, whose share was not measured. The whole snapshots took
  4.67, 4.60, 13.07 and 8.46 ms in the median for Parent, Child, Inspect
  and Copy on the terminal station, and 0.40, 0.42, 1.10 and 0.68 on
  armour. `GridSnapshot.ReadBlock` read them for the custom name and a
  Remote Control's main flag. [Since `38263c9`](#which-terminal-blocks-a-pick-copies)
  it reads only a few.
- **A builder read runs a script's `Save()`.** Read in the decompiled game:
  `MyProgrammableBlock.GetObjectBuilderCubeBlock` calls `UpdateStorage`,
  which runs `Save()` of a loaded script that has one and replaces the
  block's detailed info. Every snapshot of a pick does that for every such
  block. In-game scripts were off in this world and in the other test
  worlds, so neither the effect nor its cost has been observed.
- **To the usable display** Inspect took 40.47/42.13/49.32 ms on the
  terminal station and 36.13/37.70/37.72 on armour, both 2 updates after
  the click. The [host trials](#host-timing-to-usable-ground-display)
  needed 4 updates and 893 terrain calls, this site needs 51. All 60
  adjustments used the local fit (C) in the same update, B did not occur.
- **Scope.** This is the first of two series, the
  [second](#which-terminal-blocks-a-pick-copies) ran on `38263c9`. These are intervals between Draw
  calls, not GPU frames, and no network latency. Client time and the spread
  of the drawing cost are in `Stats.txt`. The counted copy adds its own stopwatch calls. The Child
  rows use a parent of nine blocks. A large parent is read again on every
  Child pick, so it adds its own snapshot.
- **The normal core** hit the same three grids with the same references in
  a second copy of the world. Hendrik's Ground panels showed the slopes the
  dev server had computed, 0.44° and 0.39°.
- **Cells in a dense wall.** The replayed ray on armour gave cell (0, 2, 0).
  The one on the terminal station gave no cell, Hendrik's pick with the
  normal core did. That was a fault of the
  [lookup at the time](#which-block-a-hit-belongs-to).

Evidence is in `..\SY-Phase11-Work\Task16\Timing`: `Instrumentation.diff`,
`src`, `fixture`, `Run.txt`, `Score.py` and the logs, screenshots and
`Stats.txt` in `Player`.

### Which terminal blocks a pick copies

Until `cd8a9e5` a Measure or Ground pick asked the game for the builder of
every terminal block. Since `38263c9`, `GridSnapshot.ReadSaved` asks only
for:

- **Remote Controls**, for the main flag. No interface for mods has it. The
  terminal property `MainRemoteControl` does, but another mod can remove
  the control or replace its getter. The builder runs no script and holds
  no inventory.
- **Blocks that a named removal rule matches** by shown name, type and
  subtype. `BlockRemoval.Named` collects the `RemoveBlocks` rules with a
  `Name` from all loaded content, as the definition that applies is known
  only after the read.

`IMyTerminalBlock.CustomName` returns the saved name if there is one, else
a generated one: the definition's display name, with the block's number in
the grid from 2 on. Only the builder tells them apart, where an unset name
is null. A rule must not match a generated name, because spawning reads the
prefab and sees none. Setting `CustomName` to the name a block already
shows does nothing, so it stays unset.

`BlockData.Name` of any other live block is null. Nothing else reads it:
`PieceMeasurer` puts it into `SourceBlock`, which only the warnings about
prefabs show. Prefab analysis, spawning and Loot read no builders of live
blocks. A programmable block that a named rule matches still runs its
`Save()`.

On the dev server a pick of 144 terminal blocks took 0.13 ms in the median
without a builder and 0.20 ms with all of them. `SelectionWorld.Builders`
counts the reads for the in-game case `live-selection`.

Hendrik repeated the [timing run](#pick-timings-on-a-station-of-terminal-blocks)
on the client with the timing copy of `38263c9` on 22 December 2026, in the
same world and with the same steps. Again each row covers 30 picks, none
was refused or timed out, and the simulation speed stayed at 1.0. No pick
read a builder, where a snapshot of the terminal station had read 1,152.
Entries are median, 95th percentile and worst in milliseconds.

| Action | Station | Server work before | Server work now | Draw interval before | Draw interval now |
| --- | --- | --- | --- | --- | --- |
| Measure Parent | terminal | 5.87/7.21/8.34 | 2.21/3.67/3.73 | 22.67/24.16/25.05 | 18.93/20.63/20.73 |
| Measure Parent | armour | 1.39/2.82/3.03 | 1.46/1.62/2.76 | 18.14/19.55/19.77 | 18.23/18.47/19.71 |
| Measure Child | terminal | 5.66/6.54/6.61 | 2.20/3.92/4.08 | 22.50/23.25/23.36 | 19.02/20.89/20.99 |
| Measure Child | armour | 1.40/2.73/2.95 | 1.44/3.00/5.32 | 18.25/19.70/19.82 | 18.28/20.29/22.39 |
| Ground Inspect | terminal | 16.22/18.93/32.97 | 6.38/8.04/8.04 | 22.81/24.72/24.98 | 18.92/20.63/20.73 |
| Ground Inspect | armour | 3.97/5.49/5.51 | 4.09/5.74/6.15 | 18.14/18.53/21.64 | 18.14/20.12/20.60 |
| Ground Copy | terminal | 10.54/12.14/12.30 | 4.20/5.91/5.92 | 22.68/23.05/23.12 | 18.75/19.01/19.36 |
| Ground Copy | armour | 2.61/4.22/4.28 | 2.66/4.18/4.26 | 17.94/19.39/19.52 | 17.95/19.81/20.07 |

- **A pick on the terminal station now lengthens a frame** by 1.0 to
  4.3 ms, 2.3 in the median, against 4.3 to 8.4 and 6.1 before. On armour
  the median is 1.5 ms in both series.
- **The remaining 0.8 ms between the stations** is mostly the snapshot,
  1.18 ms for a Parent pick on the terminal station and 0.45 on armour.
  Which part of reading a terminal block takes it was not measured.
- **The longest interval was on armour**, 22.39 ms in Child round 18. Its
  server work took 5.32 ms, its snapshots only 0.53. The cause is unknown.
- **Scope.** The director was on in this run and off in the first. The log
  shows no spawn. Network time and in-game scripts are still untested.

Evidence is in `..\SY-Phase11-Work\Task16\TerminalReads`: `Run.txt` and the
log, screenshots and `Stats.txt` in `Player`.

### Which block a hit belongs to

Until `38263c9` Loot often refused clear hits with "Ambiguous or missing
block", for example on the ports of cargo containers. `BlockAt` rejected a
hit within 2 cm of a neighbour's world-aligned box, which grows on a tilted
grid, and one where the game's exact intersection gave another block or
distance. Since `63e4d7d` it works like this:

- **The rule** is that of the game's welder for blocks with collision. Take
  the cell 5 mm behind the surface. If it is empty, `FixTargetCube` gives
  the nearest occupied one around it. The first is read in
  `MyDrillSensorRayCast`, the second in `MyCasterComponent`. There is no test
  for close neighbours any more, so the nearest block counts.
- **Moving parts** are our addition. A door leaf has a physics body of its
  own, so go up its parents to the block. By its model bounds the leaf of an
  open large door reaches 23 cm into the next cell. The suite hits it 12.5 cm
  in.

Measured on the dev server with random rays at tilted grids, against the
cells of the physics shape that was hit:

| Scene | Hits | Right before | Right now |
| --- | ---: | ---: | ---: |
| Four walls, 192 blocks each | 31,718 | 14,297 | 31,718 |
| Nine example prefabs | 61,672 | 24,182 | 61,484 |

Before, nearly all others were refused. Now none is. The game merges box
shapes of neighbours, and there "right" only means a block within the merged
shape. All 1,335 hits on inventory blocks with a shape of their own gave that
block. The limits:

- **Wrong blocks** on 188 hits of the prefabs, 16 before, mostly on armour slopes, panels and railings.
  On the Wheelbarrow it was 342 of 5,758, as its neon tubes lie on the surface
  of other blocks.
- **Tyres.** Where a tyre reaches into a cell beside its block, the block
  there can be named. That concerns only wheels that share a grid with other
  blocks. A refusal near them cost 201 right picks to avoid one wrong one.
- **Blocks without collision,** such as cameras, sensors, control panels and
  many interior lights, let the ray through. The block behind is named. The
  welder does find these.

`LiveSelectionTest.CheckFaces`, `CheckLeaf` and `CheckNeighbour` hold this.
The probe is in `..\SY-Phase11-Work\Task16\BlockPicking`, its results in
`evidence`: `probe3.txt` before, `rule-final.txt` now and `rule1.txt` with
the refusal near wheels.

### Grids out of range of the player

A dedicated client only has the grids within the sync distance, 3 km in the
test world. The first dedicated run on 22 December 2026 showed two faults on
core `63e4d7d`. Ground called a grid out of range "Moved or stale", and
Measure wrote "preview unavailable" near the middle of the screen. The
[plan](plans/2026-12-22-phase-11-range-notices.md) lists every other place
that shows a status text. None of them had to change.

- **Ground.** `GroundClient.OutOfRange` asks the reader for each member of
  the trial when the panel is drawn, so nothing has to be kept in step. It
  applies to guests only. A host has every grid, so there a missing one is
  gone. Disabled physics or a removed wheel still read "Moved or stale".
- **Measure.** `MeasureView.Outlines` prepares the outlines as `Draw` does,
  and the panel shows the result right before they are drawn. The server
  watches only the parent, so a deleted child looks the same as one out of
  range. The line says "out of range or gone" for that reason.
- **Text column.** `PreviewLayout` still has its own text for the case that
  the panel does not fit the window. With a panel it writes only the tags,
  and these may now use the room beside and below the panel.
- **Panel rows.** The Measure panel holds 13 rows instead of 8. A crowded one
  now also shows references and the offset it had to leave out before.

The changes are in `d2f6b51` and `8611a7f`. 5,204 unit tests and all 47 cases
of the full suite passed on `979c636`. The suite draws nothing, so only unit
tests and players can check the texts.

## Phase 11 closing

Hendrik closed Phase 11 on 22 December 2026. The mods, tools and plugins are
those of `979c636`. The unit tests are those of `d0de1b9`.

- **Versions.** Game `01_211_019`, Torch `v1.3.1.407-master`. Core `979c636`
  is on the Unlisted test item, 269 files. The example is unchanged.
- **Automated.** 5,210 unit tests passed on `d0de1b9`. `RN-suite` on `979c636`
  ended with `NEXT passed=41 failed=0` (run `2026-12-22T10:29:52.2182166Z`)
  and `DONE passed=47 failed=0` (run `2026-12-22T10:33:31.2938367Z`). The
  forced stop leaves a graceful unload untested.
- **Players.** One account passed the offline checks and eight dedicated runs,
  among them a real non-admin join (run 8) and live demotion and promotion
  (run 6). Runs 1 to 5, 7 and 8 used `63e4d7d`. Only the notices for grids out
  of range changed after it.
- **Against Phase 10.** Same defaults, recorded plans and spawned clusters as
  `8bedc7c`. Only the harvester's recorded measures moved, by up to 0.002 m.
  These changes are intended and can be noticed:
  - Routine service lines go to the world log, and only with `Logging.Debug`.
  - `<Settings>` in a manifest and a single brace in a datapad title are errors.
  - Unexpected failures say "Check the server log." in chat.
  - A fixed pin may have a `Yaw`.
  - Spawned blocks have no builder.
- **Reviews.** A fresh Opus reviewer and, at Hendrik's request, Fable read the
  whole phase. Neither found a fault in the mods that must or should be fixed.
  Two gaps in the tests are closed. Three rules are held only by the in-game
  suite, among them the admin check of the commands, and no real Phase 10 save
  was loaded. Both are with the missing tests of
  [phase 11a](plans/2026-12-09-roadmap.md#open-points-that-belong-to-a-phase).
- **Left as it is.** By source reading, not reproduced: after a failed engine
  start a Measure click can say "No reply. Check your connection." and a report
  "Retry once connected". The cause is in the server log.
- **Skipped.** Hendrik dropped the in-game check of a copy against an arriving
  report. Unit tests cover the order.
- **Open.** The [two-player checks](plans/2026-12-21-phase-11-task-16-acceptance.md#two-player-checks),
  the other [player checks](Handoff.md#open-player-checks)
  and the [welder subtype](Handoff.md#before-public-release)
  before a public release. The [backlog](plans/2026-12-09-roadmap.md#post-release-backlog)
  holds the processing preview (Task 15) and parked rovers in Ground.

Each result with its evidence folder is in the
[Phase 11 handoff](plans/2026-12-15-phase-11-handoff.md#task-16-results).

## Authoring tool decisions

- Use one reusable native `HudPanel` for a compact tool strip and a
  separate details panel at the upper right of the camera viewport.
  Keep Text HUD API out of the dependencies. The parent persists while valid.
  The sand-colored line tracks the existing 1,200-tick Measured lifetime.
- Reload cycles Measure → Loot → Ground. In Measure, left-click
  acts and right-click switches Parent and Measure. With a parent set,
  Shift + right-click cycles Auto, Fixed and Ground. A new parent resets
  placement to Auto. Shift + left-click repeats the pick with the
  definition on show, on the same build only. Without one it is a plain
  click. This [replaces](plans/2026-12-22-phase-11-apply-suggested-frame.md#design)
  the Task 12 rule that Shift never changes a left-click. Ground has [its own controls](plans/2026-12-21-phase-11-handoff-archive.md#step-4c--controls-and-hud).
- Both Measure interfaces require an explicit parent. Never infer the parent
  from support. A client checks equip state before handheld picks
  and clipboard writes. The server independently checks session,
  ownership and access. A parent request can finish silently after unequip.
- Share measurement, previews and clipboard permission with chat.
  Handheld results stay on the panels, including frame and Ground warnings.
  Show handheld failures in the upper-right footer for 300 ticks. Typed commands
  still reply privately. Say `Sent to clipboard`. Only a paste proves delivery.
- In Loot, right-click cycles Inspect → Preview → Overlaps and left-click acts
  on the aim. Inspect copies one `<Block ... />` selector. An empty subtype copies
  the type alone and keeps **Matches every subtype of this type** visible until
  the next Loot action, mode change or exit.
- The wheel selects **Loot rules** for an untracked build. The first notch
  reselects the last paste scan's key, even after that scan is gone. `/sy loot clear`
  or a lost connection forgets it. An explicit choice wins on the same paste. A click
  alone reuses a key only on the same live group. Tracked pieces always use their
  effective rules. Typed previews of pastes need a named set. Only a click after the
  final choice is drawn can scan it.
- Preview shows eligibility and never rolls loot or changes inventories. Overlaps
  filters the same scan. A visible result stays live and is cleared after 3,600
  updates hidden. Edits and lost access invalidate it. See the
  [Task 14 decisions](plans/2026-12-21-phase-11-handoff-archive.md#task-14-decisions-and-commits).

## Code and game constraints

- **Selection.** Hosts call directly online and offline. Guests send a
  camera ray. A definite grid hit suffices for measurement. Block tools
  require the cell. Chat requires an explicit parent. [Tracked pieces](#phase-11-task-8a-static-measurement-references)
  prefer a static measurement reference. Embedded groups in either role
  give `MeasuredOnly` and owner advice. Only `Exportable` can yield XML.
- **Live frames.** A name can suggest `as`. Only an explicit key or
  Shift + left-click applies the definition. Read orientation before virtual removal, measure bounds
  after it and survey the original blocks. A copy that lost its facing block
  takes the [saved facing](#the-facing-of-a-copied-piece). See the [author guide](Content-XML.md#measure-an-original-build).
  Preserve the selected parent and clipboard on inconclusive support. Static children
  require Ground. Fixed preserves pose. Ground keeps horizontal offset
  and yaw and recomputes pitch and roll.
- **Task 13.** Separate [observed support](#phase-11-task-9a-irregular-support),
  planned placement and physical clearance after settling. Any physical
  floor can supply a hit. Only a continuous intact full-cube layer can
  serve as a barrier. Keep the 100 mm clearance margin in view because
  tread can extend 28.4 mm past the cylinder. [Wheel pivots](#task-10b-wheel-roll-and-placement)
  ignore spin while the full box retains wheel corners. Different saved
  and live rolls can shift ground pins on slopes. Physical slope replay
  remains open. Fixed trials showed up to 507 mm of rebound.
- **Shared systems.** See [session and placement](#creating-grids-design-61),
  [tracking](#grid-ownership-and-tracking-design-51-8),
  [persistence](#persistence-design-54-8),
  [settings storage](#phase-11-task-3-world-storage),
  [commands](#admin-commands-design-9)
  and [signals](plans/2026-12-14-phase-11-task-5-live-signals.md).
  Update generated help and parser tests together. XML changes require
  examples, origins and both regenerated schemas.

### Loot and processing

Keep [prefab processing](plans/2026-12-13-phase-9-loot-and-datapads.md)
separate from [live loot](#loot-design-7).
Preserve player deposits and account for inventory event re-entry.

## Testing and tooling (design §13a)

- The game's editor link: `VRage.Game.SessionComponents.MySessionComponentExtDebug` listens on
  loopback TCP 13000, client only (`IsRemoteDebuggingSupported`). Fixed message structs for the
  Animation Controller (`AC…Msg`), Behaviour Tree (`SelectedTreeMsg`) and Visual Scripting
  (`VS…Msg`: entities, waypoints, triggers, save world) editors. No message loads a world, runs
  a command or quits. Not in the mod whitelist (`MySpaceGameDefaultIlChecker`), and network
  types aren't allowed for mods. A plugin could add a handler, but gains nothing over its own
  local pipe.
- **Looking at plans without the game:** `projects\PlanPicture` plans a theme of the example
  content on a made-up terrain and draws the clusters from above, one cell per seed
  (`dotnet run --project projects\PlanPicture -- Farm --seeds 1-6 --slope 5`; `--ridges`,
  `--addon`, `--out`, `--cell`). The anchor is dark, pieces with a static grid blue, those
  without orange; an arrow shows the heading, a thin line the parent, the circles the
  plan's radius and its bound. It borrows the unit tests' content loader and terrains.
- **Recorded plans.** `projects\ScrapyardUnitTests\Planning\Recorded` holds plans as text.
  When one differs, the test names the first line that does and writes what was planned
  beside the test assembly (`FarmPlans.Actual.txt`); it is copied over the recorded text
  only when a rule or the order of draws was meant to change. The in-game case does the
  same with `mods\ScrapyardTests\Expected\ClusterPlans.txt`.
- VRageEditor comes with the Mod SDK, `SpaceEngineersModSDK` in the Steam library.
- The unattended suite uses `SY-Torch-DevServer`.
  The separate `SY-Torch-Player` instance is reserved for hands-on tests.
  See [Testing.md](Testing.md) before running either.
- Confirmed in the game (2026-12-09): the script loader follows a directory junction inside a
  mod's `Data\Scripts` folder. The testing mod links the core's source this way, and the game
  compiled both into one assembly, `ScrapyardTests_ScrapyardTests` (`<mod>_<script folder>`).
  The core alone compiles as `ScrapyardCore_Scrapyard`.
- `WriteFileInLocalStorage` put the result file in
  `%AppData%\SpaceEngineers\Storage\ScrapyardTests_ScrapyardTests\`, the folder named after the
  assembly. A session component that is updated before simulation got its first update about
  ten seconds after `LoadData`, when the world had finished loading.
- A mod can write test results with `WriteFileInLocalStorage` (lands under
  `%AppData%\SpaceEngineers\Storage`).
- Script assemblies: `MyScriptManager.LoadScripts` compiles each first-level folder under
  `Data\Scripts` as its own assembly, and warns about `.cs` files placed directly in `Scripts`.
  All scripts of one mod must sit under a single such folder to share internals. The compiler
  is fixed to `LanguageVersion.CSharp6` (`MyScriptCompiler`).
- Project setup follows the user's other mods (`BlockPicker`):
  MDK2 packages `Mal.Mdk2.References` and `Mal.Mdk2.ModAnalyzers`, here without the packager.
- The MDK2 whitelist analyzer covers source files linked into the project from another folder,
  and also generated files: it rejects `InternalsVisibleTo` and the SDK's generated assembly
  attributes (`MDK01`). Keep `GenerateAssemblyInfo` off in projects that use it.
- The whitelist analyzer rejects every type from a referenced project (`MDK01` on our own
  `IntRange`), so a mod project can't reference another mod's project. Compile the shared
  source files into each project instead. `Type.Assembly` is not whitelisted either.
- **Reading an in-game test run.** The testing mod can't report its own failure to compile or
  load: no code runs then, and a result file from an earlier run stays on disk. Whoever reads
  the result must (1) delete `ScrapyardTestResults.txt` before starting the game and treat a
  missing file as a failure, and (2) check the game log for compile errors of the mod. The
  run script of phase 2 does both; until then it is a manual rule. The file is rewritten after
  every test, so a run that dies shows how far it got and has no `DONE` line.

### Test runs on the Torch dev server (phase 2)

- **A dedicated server refuses local mods.** `MyWorkshop.DownloadWorldModsBlockingInternal`
  returns an empty result for any mod with `PublishedFileId == 0` when `Game.IsDedicated`
  ("Local mods are not allowed in multiplayer"); Torch's `ModsDownloadingPatch` then throws on
  the empty result. A second place fails later: the setter of `MyDedicatedServerBase.Mods`
  calls `ModItem.GetModData()` on every mod to add up Workshop sizes, and a local mod has none
  ("Mod data not initialized").
- **The plugin `plugins/ScrapyardTestHost` patches both** (Torch `PatchShim`). For the download
  step it removes the local mods from the list and inserts them again afterwards, at their old
  places. It must be the same list object: `ModItem` is a struct, and the step attaches each
  Workshop mod's download data to the entries of the list it is given. Handing it a filtered
  copy left a Workshop mod in the same world without its data, and it then failed to load.
  Giving a local mod dummy data doesn't work either: `ModItem.GetPath()` uses the data's folder
  when data is set, and `<ModsPath>\<Name>` only when it isn't.
- With the patch, the server loads a local mod from `<instance>\Mods\<Name>` (a junction
  works) and compiles its scripts as the client does. A Workshop mod in the same world still
  downloads and loads (checked with mod 3830005764).
- **Start:** `Torch.Server.exe -autostart -nogui -noupdate -testplugin <folder>`. The folder is
  the plugin's build output, `plugins\ScrapyardTestHost\bin\x64\Debug\net48`. From start to a
  finished test run took about 12 seconds with the first cases (2 to 3 minutes with those of
  phase 6, see *Running the tests*). The run starts it with
  a hidden console window, so that it doesn't take the input focus (`-ShowServer` shows it).
- **Result file on the server:**
  `<instance>\Storage\ScrapyardTests_ScrapyardTests\ScrapyardTestResults.txt`.
- **Stopping:** Torch doesn't exit when the session stops. The run ends the process it
  started (`Stop-Process`); it exited within seconds each time. Since phase 11a the
  second session is stopped first, see [below](#stop-at-the-end-phase-11a). When loading
  the world fails, the process exits by itself after a while with code -1073741510.
- **The server loads the world it ran last, not `LoadWorld`,** unless
  `<IgnoreLastSession>true</IgnoreLastSession>` is set in `SpaceEngineers-Dedicated.cfg` (the
  last world is recorded in `Instance\Saves\LastSession.sbl`). `Run-Tests.ps1` sets it, and
  fails the run when a "Loading session:" line of the game log names another world, or when
  there are fewer such lines than starts of the server. Until phase 3
  task 1 the script missed this, and the runs used a stale world copy with the same content.
- The server's logs are `Logs\Keen-<date>.log` (game) and `Logs\Torch-<date>.log`, both appended
  across runs on the same day; read only the part written by the current run.

### Running the tests

- From the repository root, `powershell -File tools/Run-Tests.ps1 -TimeoutSeconds 590`
  builds the solution, runs the unit tests and starts both Torch sessions
  in sequence. The final Phase 10 server run took 209 seconds including
  both starts. The script defaults to 590 seconds. Check `-ServerPath`
  or `SCRAPYARD_TORCH` before running. The fallback is
  `SY-Torch-DevServer` next to the repository. The script replaces
  `SYTest`. Never point it at the player server. `-SkipUnitTests` and
  `-SkipServer` are available for partial runs.
- Exit code 0: all passed. 1: a unit test or in-game test failed. 2: the run itself failed.
  The last output line is `RESULT: passed`, `RESULT: failed` or `RESULT: run failed: <why>`.
- **An error the engine logged fails the run** (since phase 7 task 5). What the game calls
  into the engine (the tracker's event handlers, a spawn's completion) catches everything
  and logs `Scrapyard: error: ...` instead of throwing: the tracker into the game log, a
  spawn's completion through the piece factory's log, which is its runner's (since the
  phase 7 review; before, it threw into the game). No case can read the game log.
  So the script looks through the run's part of the log, both sessions, for that text: each
  such line is printed (cut after 300 characters) and the run ends with `RESULT: failed`,
  exit code 1, even when every case passed. No case logs such a line on purpose: a case that
  provokes errors gives its `SpawnRunner` a log of its own (the constructor's fourth
  argument, `Action<string> log`, since phase 7 task 6), which gets every line the runner
  writes, whole and with the `Scrapyard: ` prefix, and asserts on that. `clusters-tracked`
  checks each part's errors at the part's end, and at the case's end fails on an error
  line of its log that no part looked at (logged between parts, or after the last). The session's runner
  writes into the game log, as the runners of the other constructors do.
- **The in-game tests run over two sessions of the server** (since phase 7 task 2), so that
  cases can check what a save keeps. `GameTestList.First()` is the first session's list; its
  last case saves the world with `MyAPIGateway.Session.Save()`, and no other case saves.
  Since phase 7 task 7 that case is `half-cluster-saved-first`, which saves in the update
  its cluster is half placed (and saves when it fails too, so that the second session
  runs); what is to be in the save is prepared by the cases before it
  (`table-saved-first`, `session-handover-save`). The
  session's result then ends with `NEXT passed=<n> failed=<n>` in place of `DONE`. The script
  ends the server, checks that the world's `Sandbox.sbc` was written during the run, and
  starts the server again on the same world folder, without a fresh copy. The testing mod
  finds the result file ending with `NEXT`, runs `GameTestList.Second()` and writes one result
  with both sessions' lines and a `DONE` line with the counts of both. A first session with
  failed cases is still followed by the second. The timeout is for both together.
  Run: the second session took 15 s after 123 s for the first. Since phase 7 task 7:
  123 s and 21 s, both counted from the start of the server. Run on 2026-12-11 (phase 7
  task 9, two runs): the first session ended after 135 s and 140 s, the whole server part
  after 159 s and 165 s, as `Run-Tests.ps1` reports them from the first start. After the
  phase 7 review (20 cases in the first session, 4 in the second): 143 s and 171 s, and
  134 s and 162 s after its second round.
- **What the script takes as a failed run** (since the phase 7 review): `Sandbox.sbc` and
  `SANDBOX_0_0_0_.sbs` missing after the first session, or no newer than the start of the
  run, give `RESULT: run failed: …` (exit code 2), the missing one named. A result that
  counts no case (`DONE passed=0 failed=0`), a first session that ran none, or a second
  session that ran none (the `DONE` counts no more than the `NEXT` did) is a run failed
  too, not a pass.
- **The cases that must report are listed by hand** (since the phase 8 review, which
  showed that a case taken out of `GameTestList`, one listed twice or an emptied second
  list still gave `RESULT: passed`). `tools\InGameCases.txt` names the cases of each
  session under `[first]` and `[second]`; a case added to or taken out of `GameTestList`
  is added to or taken out of that file too. The checks are functions in
  `tools\RunChecks.ps1`, which `Run-Tests.ps1` loads, so they can be fed made-up reports
  and logs without a server. Each session's report must have its `RUN` line first, its
  `NEXT` (first session) or `DONE` (second) line last with the counts of its own lines,
  and nothing but `PASS` and `FAIL` lines between (a line ends with LF or CRLF; a blank
  line, a carriage return elsewhere, a `RUN` line without an identifier and a count too
  large to read are problems); each session's lines must name its
  cases, each once and no other; the final report must begin with the first session's
  lines, and the two `RUN` lines must differ. Whether a case failed is taken from the
  counts these checks found, not read a second time. Anything else is
  `RESULT: run failed: …`. A line of a session's director before the log's first
  `Loading session:` line belongs to no session and is a problem of its own.
- **The order of the session components in an update** (read, `MySession.ComponentComparer`):
  by `Priority`, and with the same priority by the full name of the type, ordinal. So the
  core's `Scrapyard.Game.ScrapyardSession` runs before `Scrapyard.Tests.GameTestSession`:
  a case's update sees the tracker's and the runner's update of the same tick done, and the
  game's spawn callbacks of that tick come before both. Run: `half-cluster-saved` saw the
  record in the update its anchor arrived, with the truck `Started` by the runner's step.
- The cases of the second session that look at what was saved use the session's own
  table, tracker and runner, as the session saves those. Because of `commands-spawn` and
  the cases before, that table is not empty: they assert by cluster id, never by a count.
  `half-cluster-saved-second` comes before `table-saved-second`: it checks its record as
  the load left it, and the closes of `table-saved-second` come last.
- A case of the first session leaves something for a case of the second with
  `SessionNotes.Set(name, value)`, read with `SessionNotes.Get(name)`: the file
  `ScrapyardTestNotes.txt` next to the result file. It is outside the world on purpose: what
  the world kept is what the cases check, so it can't carry the expectation. The pair
  `session-handover-save` and `session-handover-load` proves the second session is on the
  saved world: a random number noted, set as a world variable, and found again. Since
  phase 7 task 7 the first of the pair only notes and sets; the last case saves.
- Starting the dev server by hand on a result file that ends with `NEXT` (a run that stopped
  between its sessions) runs the second session's cases only. Delete the result file to get
  the first session's.
- **A third session on demand** (since phase 11a): `-DamagedTable`, see
  [below](#a-damaged-cluster-table-phase-11a).
- What it changes on the dev server, all inside `Instance`: links in `Mods`, the world
  `Saves\SYTest` (replaced by a fresh copy of `tests\worlds\SYTest` on every run, with autosave
  set to 0), the `LoadWorld` entry in `SpaceEngineers-Dedicated.cfg`, and the old result file
  and notes file, which it deletes before starting.
- It refuses to run while a `Torch.Server.exe` from that folder is running, and ends only the
  process it started.
- A mod that fails to compile shows in the game log as `MOD_ERROR: <mod name>`, followed by
  "Compilation of ... failed:" and one `MOD_ERROR` block per compiler message with file, line
  and text. A mod that fails while loading shows as `MOD_CRITICAL_ERROR: <mod name>`. The
  script watches for both while it waits and stops at once.
- The test world `tests\worlds\SYTest` is a survival world with one planet (EarthLike) and
  `ScrapyardTests` as its single local mod. Economy, encounters, cargo ships, container drops,
  wolves and spiders are off. It holds five grids near the start position (the respawn
  vehicle), which count as player grids for clearance checks; tests that need clear ground
  pick a spot away from the start. `.gitattributes` keeps git from touching its line endings.

### Checking a content mod (phase 12)

`tools/Check-Content.ps1 -Mod <folder>` checks any content mod on the dev server, without a
player. It never needs the core mod, as the testing mod has the engine's scripts in it.

    powershell -File tools/Check-Content.ps1 -Mod mods\ScrapyardExample -Output C:\Temp\check

- **Before the server starts** the manifest and its files are held to `Scrapyard.xsd`. The world
  then has only the testing mod and this one, linked as `ContentCheck-<manifest id>`.
- **The steps**, each a case of the testing mod in `Tests\Content`, picked with `-Steps`:

| Step | Writes | What it does |
| --- | --- | --- |
| `load` | `Messages.txt` | The content must load without an error. Always run |
| `measure` | `Measures.txt` | The measures, in the form of `PrefabMeasures.txt`, a turned pose after its structure |
| `places` | `Places.txt` | Asks at 200 places all around the planet whether each structure can stand there |
| `pieces` | `Pieces.txt` | Spawns every structure, watches it for 900 ticks and measures each piece |
| `themes` | `Themes.txt` | Looks for a site for every theme, 1000 times, and counts what found room |
| `clusters` | `Clusters.txt` | Spawns whole clusters of every theme, until each structure stood once |
| `rows` | `Rows.txt` | No check, and only run when asked for. See below |
| `tour` | `Tour.txt` | The same, with clusters of every theme. Not together with `rows` |

- **What is spawned.** A structure with pinned slots is spawned once for every structure each of
  those slots can give, through nested pools too. The other slots get their first structure.
  Chances, counts and conditions are not asked. A structure with poses is spawned like that in each
  of them, and what stands in a slot comes in each of its poses and at each yaw of the slot. One
  without a static grid is spawned once more, at the steepest place that takes it and is free. The
  first place tried comes from the structure's own name, so it stays the same whatever else is
  checked, unless another spawn of the same group has it already. So a piece can stand elsewhere
  with `-Only` than in a whole run and do something else there: Rail Bridge 1A lost a block at place
  193 and none at place 1. Set the bound of an accepted line from a whole run.
- **Poses and yaws in the lines.** `CheckJobs.Forms` gives the definitions a structure can stand as.
  Every step but `load` and `themes` looks at each of them. A pose that turns the structure stands
  after its id, and the yaw of a piece that has one drawn stands before the piece:

      Flatliner #01, pose 2, place 3, slope 1.0°, yaw 180, piece 1 Skuda #01, pose 3: moved 0.03 m, …

  An accepted line names the pose too, as in `Flatliner #01, pose 2: turned up to 9 | why`. One
  without a pose is about the structure as built only. In a slot with `Poses="false"` nothing is
  turned. The place and the headings of what is as built and at the first yaw are worked out from the
  same text as before there were poses, so the bounds of accepted lines keep their meaning.
  One gap: a structure whose poses are all turned is not looked at as built, though a scattered or
  line slot with `Poses="false"` stands it like that. In a pinned slot of a structure it is.
- **How the themes are looked at.** A placement job for each theme, five times at each of the 200
  places, with the director's site checks and settings and a player who stands still there. It ends
  where it would spawn. Each job's seed comes from the theme's id, so a theme does the same whatever
  else is checked. In `Themes.txt`:

      Theme Works: sites at 986 of 1000, 11 candidates on average
      Theme Works, piece slot 1 (NPC-SY) Tower Crane #04: rolled 0.499 a cluster, 496 at the sites, 178 stood OVER: no room 65 %

  - `rolled` is from 100,000 clusters that were only rolled, so it shows the odds of the XML.
  - The slots of the theme's structures are told under the theme. Those with the same number and pool
    are one. An anchor that is a line has an entry too, `anchor`, without its first piece.
  - More than 20 % of the jobs without a site, or of a slot's pieces without room, is over the limit.
    A slot with fewer than 20 pieces is not judged.
  - A theme for other planets has the line `Theme X: not on this planet`.
  - A job whose finished plan is refused has no site either. A tall piece can reach nearer to the
    player than the level circle its site was asked for with.
- **Which clusters are spawned.** Three of each theme, with the seeds 0, 1 and 2. Then, for each
  structure and pose that hasn't stood by then, the next seed that rolls it in the first theme that
  can give it, ten times at most. What still found no room is `never stood`, as is a structure that
  no theme gives. With `-Only` it is about the structures that the themes named can give.
- **Whose line it is.** `Clusters.txt` writes each piece for itself, as piece 0, but one in a pinned
  slot of a structure for that structure, with its number there. So the accepted lines of
  `Pieces.txt` hold for clusters too. A line of `Clusters.txt` names the theme and the seed:

      (NPC-SY) Hangar #01, theme Farm seed 6, place 59, slope 0.0°, piece 3 (NPC-SY) KCLang Truck #03: moved 0.50 m, …

  A line for a row of pieces has their parent's number in the whole cluster.
- **Up to 16 spawns stand at once,** each at a place of its own. A spawn that finds none because the
  others have the places that would take it waits for a later group. So `no place` and `dropped` mean
  that all 200 were asked. Only a piece in a pinned slot of a structure is over a limit when it is
  dropped. For the others the step `themes` says how often they find room.
- **The limits.** A piece may move 1 m, or 2 m with several grids, and lean 15°. One pinned to a
  loose piece is measured from its place on that and may lean any way. Its other grids and parts may
  move 2.5 m. `moved` and `turned` follow the largest grid, which must be slower than 0.1 m/s at the
  end. No block and no grid may be lost, and grids on wheels and rotors must stay linked.
- **Static grids** must stay static and may move 0.01 m and turn 0.1°. Every one is measured, as the
  largest grid can be a loose one: on Rail Bridge 1A it is a train car.
- **How a line joins.** After the pieces of a spawn comes a row for each of its lines, such as
  `Hangar 01, place 17, line Track of piece 0: 3 pieces, steps 0.12 -0.31 m, holes 0.0 20.0 m`. A
  step is the height of a piece over the one before it, a hole the open ground between the two. A
  line that starts at an `Offset` begins with the join to its parent. Both are those of the plan and
  have no limit. A line of entries written into the slot is called `entries`.
- **Accepted findings.** Whatever passes a limit, and every warning of the load, fails the check
  unless `-Accepted <file>` has a line for it with a reason. The forms are in the script's help. An
  accepted line that fits nothing is told, but fails nothing.
- **Exit code** 0, 1 and 2 and the `RESULT:` line are those of `Run-Tests.ps1`.
- **A broken `.sbc` makes Torch start itself again** as a new process, which the script had not
  started. `End-Server` ends that one too, for both scripts.

- **A world to look at.** `-Steps rows` stands every structure once in each of its poses and saves
  the world into the folder `Rows` of the output folder, with `ScrapyardCore` and the mod under its
  manifest id in the list. First come the structures that stand by themselves in any file, then
  those in pools, both in the order they are written. Each file starts a row, so one with both kinds
  has rows in two places. A row is 400 m long at most. All pieces look at who stands before the
  rows, 15 m apart and 30 m from row to row. The slots of the buildings take their pools' structures
  by turns. The layout is tried in the savannah, then at each of the 200 places, until one takes
  them all, else the one that takes most is used. `Rows.txt` has what stands where. To play it, the
  player's character has to be put into the world, as a save of the server has none.
- **A tour of the themes.** `-Steps tour` stands three clusters of every theme and saves the world
  into the folder `Tour` in the same way. Each theme has a row, 500 m from cluster to cluster and
  from row to row. A cluster looks up to 2 km around its place for the nearest spot where all that
  was rolled for it has room and that is 20 m from the others, else it takes the one that drops
  least. So the tour shows the themes at their best: how often something finds no room is what the
  step `themes` tells. The first cluster of a theme has the seed 0. The other two take, of 500
  seeds, the one that shows most slots the theme has not shown yet, then one with another anchor.
  The place is always the savannah. `Tour.txt` has what stands where, and what found no room. A
  world's settings are stored under its session name, so a copy needs a folder of that name for its
  `ScrapyardSettings.xml` to be read.
- **The savannah** is the place for worlds to look at, `CheckPlaces.Savannah`, chosen on 25 December
  2026 after the first tour had stood in a forest. It was searched in the game's height and biome
  maps of the EarthLike, with the rules of `PlanetGeneratorDefinitions.sbc` for trees. Biome 85 of
  the maps has none, and old grass within 20° of the equator has them only at the edges of woods, in
  biome 113. So trees can stand on 12 % of the tour's area instead of 52 %, and there are about 1/40
  of them. The mean slope is 4°, as at the place of the first tour.

Run on 23 December 2026 on the example mod: 14 structures, 21 spawns in 2 groups of 15 s, the whole
check 50 s. Dumpsters moved 0.03 to 0.05 m, trucks 0.03 to 0.50 m and harvesters 0.73 to 0.83 m, as
in `example-clusters-stand`. One finding: a part splits off Rail Bridge 1A and ends some 9 m
from where it came loose.

### Stop at the end (phase 11a)

- **The second session is stopped, not killed.** After `DONE` the script writes a request
  file into the instance folder. `ScrapyardTestHost` sees it in `Update()`, deletes it and
  calls `Torch.Stop()` from another thread, as `Stop()` waits for the game thread. It then
  logs `ScrapyardTestHost: stopped: clean`, or what was left. The script ends the process.
- **What is checked:** the session's statics are null, both world variables are gone, no
  `Scrapyard: error:` line came, and the save at the stop is newer than the request. Its
  `Scrapyard.Table` must have a later clock than the one the session loaded, as the game
  keeps the loaded one until the mod sets another. The save needs `AutoRestartSave`, which
  the script sets.
- **The end of the unload is taken from `MySession.OnUnloaded`.** The game leaves
  `MySession.Static` set when Torch stops it, so that says nothing.
- **The first session is still killed.** A stop would save again, over the save made in the
  middle of a spawn. The script has the plugin write out the logs first and waits for it.
  Otherwise the last lines, an error among them, could be lost.
- Run: the stop took 2 to 3 seconds and was clean in every run of the finished check.

### Far from the origin (phase 11a)

A `float` holds a position at 10,000 km only to the metre. Near the origin a slip to
`float` costs at most 2 mm per axis, which hardly any test sees.

- **In the game.** `tools/Run-Tests.ps1 -FarPlanet` moves the fresh copy of the world by
  (10,000,123.37, −10,000,217.61, 10,000,089.83) m and runs the same cases. The committed
  world is not changed. The offset is uneven because a `float` still holds whole metres
  there, so a round one would hide a slip. The run fails if an entity or a pilot was left
  behind, or if the game had the planet elsewhere.
- **`positions-precise`** compares the up direction and the ground at 24 places, the pieces
  of a cluster and its entry in the table with `Expected\Positions.txt`. Those figures are
  taken from the planet's centre, so they hold at both places. The pieces are measured while
  they stand, not as they arrive. `pieces-stand` covers the arrival.
  **`positions-reloaded`** checks in the second session that the save changed none of them.
- **Recording again.** When a case differs it writes `Positions.Actual.txt` beside the
  result file. Copy it over the recorded one only from a run at the origin, and only when
  the change was meant. Then run with `-FarPlanet`, which must pass on it.
- **In the unit tests.** `FarRun` makes a calculation near the origin and far from it. Both
  must agree within 1 mm, directions within 1e-8, and every decision exactly. It is then
  repeated with one input at a time rounded to `float`, which must change the result.
  Otherwise the test could not have seen a slip, and fails.

Results of 22 December 2026 on `25ae23b`, planet at 0.5 m and at 10,000 km. Both runs
passed all 49 cases:

| | At the origin | Far out |
| --- | --- | --- |
| Up direction, off the recorded | 0 | 1.6e-14 |
| Ground, off the recorded | 0 m | 0 m |
| Static pieces planned and measured, off the recorded | 0 m | 1.9e-9 m |
| Site in the table, off the recorded | 0 m | 1.1e-9 m |
| Centre in the table, off the recorded | 0 m | 0 m |
| Site, centre and 11 static grids after the reload | equal | equal |
| Pieces on arrival, off their places (`pieces-stand`) | 0.0000 m | 0.0000 m |
| Dumpsters after 180 ticks (`loose-pieces-rest`) | moved 0.04 to 0.05 m | the same |
| Truck in `held-parent`, held, then after 300 ticks | 0.004 m, 0.067 m | the same |
| Pin export, off the planet offset | 0.0006 m | the same |

**A slip is seen.** Three casts to `Vector3` were put in one at a time in a copy, and each
failed the far run:

| Cast | Failed |
| --- | --- |
| Planet centre in `PlanetTerrain` | `positions-precise`, by the up direction |
| Position in `PieceHandle` | 7 cases, the pieces up to 0.70 m off |
| Start of the ray in `SelectionWorld` | 4 cases, among them `live-selection` |

In the unit tests 37 such casts failed a test. One more, in the reference point of
`SupportColumns`, changes nothing, as the point cancels out. Known places where no test
would see a cast:

- a reserved site in the director's area count
- the travel point after a chance that said no, and the place kept for the landing
- the overlap of two pieces that lie on a slope
- the delivery range of a signal
- the distance travelled in the director's status, and the order of the cluster list

**How far a `double` goes.** Largest error of a position in the unit tests by distance on
each axis:

| Distance | Error |
| --- | --- |
| 10,000 km | 2.7e-9 m |
| 1 million km | 1.7e-7 m |
| 100 million km | 2.2e-5 m |
| 1 billion km | 2.9e-4 m |
| 4 billion km | 1.0e-3 m |

No decision changed at any of them. Directions pass the tests' limit of 1e-8 somewhere
between 90,000 km and 1 million km. The authoring tools refuse a ray beyond 100,000 km, a
fixed limit and not one of precision, so their tests with a ray count only in the first row.
The game itself was run only at 10,000 km here.

### Missing tests (phase 11a)

What a phase review had named as untested and a test can reach. The cases run in every
in-game run unless noted.

| Point | Case | Seen |
| --- | --- | --- |
| The session checks the owners of its themes | `owner-faction-found` | `ContentRegistry.OwnersChecked`, set by `OwnerCheck.Apply` |
| No placeholder prefab in the world | `placeholders-hold`, with a pool of other names (`internal` constructor) | The piece fails at once, with the reason |
| Repeat of a theme; no `Owner` in the Defaults, faction gone, theme not for the planet | `commands-spawn` | The Farm repeated from a record, three refusals |
| The director throws | `runner-block-budget`, through `ScrapyardSession.UpdateEngine` | The plan gets no sample in that tick and goes on in the next |
| Ground of a deleted planet | `director-spawns` | The world's origin from the tick after the close |
| A prefab that can't be read | `pieces-stand` | The job fails, one error line, no grid left; the next truck stands |
| A loose piece with no ground under it | `hold-lets-go`, a dumpster 300 m up | Held 60 ticks, at most 3 mm off between two updates, one warning, then 5.15 m lower after 60 more |
| A grid emptied by processing | `processing-clears`, the harvester without its wheel | Five of six grids come, each tracked under its own index |
| A pasted copy | `clusters-tracked` | Never tracked. Claiming or closing it leaves the cluster as it is |
| A grid merged into the cluster's | `clusters-tracked` | Without an owner nothing changes. With a player's block the cluster ends |
| The cluster's grid merged into a static one | `clusters-tracked` | The cluster ends, the surviving grid is not tracked |
| A split in the own-split window of a grid that lost no block | `split-custom-window` | Its tracking ends, as for any other split |

Two rules moved to `Engine` for unit tests, without a change: `Guard`, which writes an
error of the session's updates once and then holds it back, and `SavedTable.TextOf`, for a
`Scrapyard.Table` that is no text.

- **The throwing director is a function, not a world that throws,** other than the plan
  says: `Director.Update` catches what its world throws itself, so the session's catch is
  reached only by the call.
- **An unreadable prefab** is made by holding a use of its file and unloading the
  definition, as another mod could. `PrefabLoader` then refuses to load it.
- **Counter-test.** The core was broken in nine places at once, and eight of the breaks
  failed the new check meant for them. The ninth, the check for missing placeholders, was
  hidden by another break in the same case and failed its check in a second run. A third run
  did the same for the speed of a held piece and for a tracker that misses the close of a
  grid merged away. Not broken: the repeat of a theme, the three refusals, the ground of a
  deleted planet, which is the game's own answer, and the pasted copy. The tracker takes
  grids only from a piece's arrival, a split of its own or the loaded table, so for a copy
  there is no line to take out.

### A damaged cluster table (phase 11a)

`tools/Run-Tests.ps1 -DamagedTable` adds a third session. After the second one's graceful
stop the script cuts the saved `Scrapyard.Table` in half of the line in the middle of its
rows, writes `ScrapyardTestDamaged.txt` next to the result file and starts the server on that
world. The testing mod then runs `GameTestList.Damaged()`, listed under `[damaged]` in
`tools\InGameCases.txt`. Use it at the end of a phase and after a change to the tracking.

- `damaged-table` checks that the session has no live or ended cluster and no director, that
  `/sy clusters`, `/sy director` and `/sy help` answer, that the error report names the
  table, and that a save keeps the damaged text under `Scrapyard.Table.Unread` beside a new,
  empty table.
- The script expects exactly one error line about the table in that session and none
  elsewhere, `director: not started, …` in place of the start line, a clean stop, and both
  variables in the world saved by it.
- The saved table had only ended clusters by then, 65 of them in the first run. So the case
  shows that none is taken over, not what becomes of a live cluster's grids: they would stay
  in the world untracked, by reading.
- The third session's result takes the usual file. That of the first two is then in
  `ScrapyardTestResults.Sessions.txt` beside it.
- A stop of the second session that saved no table to damage fails the run, with the whole
  report. A third session that does not finish ends the run as `run failed`, and the output
  says that the first two did finish. The latter was tried with a case that never ends.
- The five passing runs with it took 272 to 293 s on the server.

### A world saved by Phase 10 (phase 11a)

The first session's cases of `8bedc7c`, the last commit of Phase 10, saved a world with four
live clusters and 59 ended ones. The build of `bc58b26` loaded copies of it twice on 22 December
2026. What had to come out was written down before. For the table and the cases all of it did,
and nothing else.

- **The shipped mods, no case** (`ScrapyardCore` in the world's mod list in place of the
  testing mod). After a graceful stop the saved table is the Phase 10 one, line for line,
  apart from the clock and one cluster. That cluster is the one `table-saved-first` makes
  for a grid that is in no world. It ended at the load, as it should. All 24 grids are
  still there, the static ones exactly where they were. The Farm's loose ones moved by
  up to 0.34 m, probably still settling: the save came 19 ticks after the Farm was placed.
- **The testing mod with the second session's cases** and the first session's notes. Five
  of the seven passed: the variable handed over, the Farm with all its grids, the
  half-placed cluster, the loot left alone after a load, and a new spawn, which took the
  next id of the Phase 10 table. Two failed because Phase 10 has no first half for them:
  `positions-reloaded` found no notes, and `settings-second` a settings file made just then.
- **In both** the settings file was created, equal to the template with nothing set, and
  signals were scanned. The game log has no error of the mods, the saved world no
  `Scrapyard.Table.Unread`, and the stop was clean. Torch logs one error of its own before
  the world loads, as in other runs here: `Fetching File Details failed`, from its Workshop
  query.
- The settings file lies under `Saves\SY Test`, the name of the session, and not in the
  world's folder `SYTest`. The run script gives both the same name since Phase 11.

This was a single check and is in no script. The table's text is still version 2, so a change
of that version needs it again.

### Trees and boulders in a site (phase 11a)

A spike on the dev server on 22 December 2026, with throw-away cases and a plugin that makes
the environment sectors under a site exist. Nothing of it is in the repository. **Result:** a
mod can clear trees on the server, cheaply and for good. A loose piece set on a tree is
damaged. In a static one the tree just stands, by reading. Few clusters have a tree in a box
at all. Neither way tried on boulders lasts, but none was met in a box.

**How often.** Of 3000 random places on the test world's planet, tried with the example's
three themes in turn, 372 took a cluster, with 2125 pieces, 960 of them loose. The planet is
an EarthLike; others were not counted.

| | Clusters |
|---|---|
| A tree in the cluster's circle | 144, at most 19 trees |
| A tree in a piece's box, seen from above | 13, with one piece each: 11 static, 2 loose |
| A tree beside a box, within 5 m of it | 26, 3 of them among the 13 |
| A boulder in a box, within 5 m of one | 0, 1 |

On ten wooded sites, the densest of 2000 places looked at, 14 clusters could be planned
within 200 m or so. Three had one tree in a box, each in a static piece, five one within 5 m,
and none a boulder.

**Clearing trees.** `DisableItemsInBox` on a `MyEnvironmentSector` works from a mod. It takes
the bushes in the box too.

- The tree and its collision are gone at once: a ray through the trunk hit the sector before
  and nothing right after.
- It stays gone when the sector was removed and made again, and after a save and reload.
- It took 0.03 to 0.14 ms for the boxes of a whole cluster, without a margin around them.
- `EnableItem` on the sector, for a single item, lasts as well. That was tried on two trees,
  and the ray missed both, so their collision was not looked at.
- It needs the sector, and the server has one only near something dynamic. A loose piece
  brings its own, 1 to 13 updates after it arrives. Before that there is nothing to clear or
  to look at, so the planner can't avoid trees.
- **Clear in the update the sector gets its collision** (`DataView` set and `HasPhysics`
  true), not before. A sector often has its data one update earlier. Cleared then, the tree
  is gone from the data but still throws the piece (see *Pieces that meet the ground*).

**Boulders.** Disabling one leaves it standing. Closing its voxel map removes it, but it is
back when the sector is made again, also when it was disabled too, and after a reload. A
static grid that is there first keeps the boulder from being made (one try, a fence). By
reading, a boulder whose voxels were changed is saved and its item disabled, so carving one
out might last. That was not tried.

**Loose pieces set on a tree,** which stood at the piece's origin, watched for 600 updates.
The boxes were cleared with 5 m around them. The numbers are tries; some places on a tree
were used in more than one run:

| Piece | On a tree: lost blocks | Moved at most | Cleared, on fresh ground: lost blocks | Moved at most |
|---|---|---|---|---|
| KCLang Truck #03 | 13 of 14 | 7.8 m | 0 of 16 | 0.07 m |
| Combine Harvester 01 | 12 of 14 | 62 m | 0 of 16 | 2.6 m |
| Wheelbarrow | 1 of 14 | 615 m | 0 of 16 | 0.09 m |
| Dumpster #01 | 9 of 14 | 40 m | 0 of 16 | 1.9 m, on a slope of 25° |

- The first block went 13 updates or more after the piece arrived, and as few as 4 after its
  sector did.
- Of the 16 cleared, 10 were cleared in the update their sector came, after the piece, and 6
  before the piece was set. The 6 stood on the very places where 6 of the 14 met a tree.
- Pieces set on cleared ground *after* another had hit the tree there lost no block either
  (80 tries), but some moved more, up to 7.4 m. In the run that set them there twice they
  moved about as far again, up to 3.2 m. Where no tree had been hit, three pieces in turn
  moved alike and no more than on fresh ground. So the crash probably changed the ground.
  That was not looked into.

**Choices:**

| | For | Against |
|---|---|---|
| Clear the boxes of a cluster's pieces in the sectors its loose pieces bring | Ends the damage, and takes some trees out of static pieces too. A director's site is 2.5 km from every player then | A look for new sectors in every update while a loose piece is arriving. With `/sy … here` an admin stands close by, see below |
| Clear under all static pieces too | No tree through a building | Without a loose piece near, their sector comes only with a player or something else dynamic, so nearly always too late for the client |
| Avoid such ground | Nothing to clear | Not possible before the sector exists |
| Leave it | No code | About 1 loose piece in 500 is set on a tree, by the count above (2 of 960) |

A client that already has the sector is not told of the clearing. It kept the tree until a
rejoin (see *With a client* below). To avoid that the mod must clear on the client as well.

Recommended is the first, and to leave boulders alone. Built on 23 December 2026, for all pieces
where the ground is loaded: see [Trees cleared at a site](#trees-cleared-at-a-site). Of the
clusters with a tree in a static piece, all 11 at random places had a loose piece as well, and two
of the three on wooded sites. Of the clusters measured there, all 28 with a loose piece lost their
trees.

**With a client** (player session, 22 December 2026, one account over loopback). The uploaded
core `979c636` has no clearing, so a throw-away plugin did it on the player server, in the
update the sector got its collision. World and server had a sync distance of 5000 m. At each
site `/sy structure` set a KCLang Truck #03 with its wheelbarrow over a tree. "Knew" is the
server's list of the sectors the client has, read at the clearing:

| Site | Player at the clearing | Client knew the sector | Seen by Hendrik |
|---|---|---|---|
| near1 | 3.52 km away | no | no tree, nothing blocks, truck whole |
| beyond1 | 6.07 km away | no | no tree, nothing blocks, truck whole |
| near2 | about 50 m away | yes | tree still there, nothing blocks, truck whole. After a rejoin the tree is gone |

- All three trucks kept their 509 blocks and moved 0.04 m in 1800 updates. The wheelbarrows
  moved 0.25 and 0.24 m at near1 and beyond1. The one at near2 Hendrik knocked off the truck.
- So a site inside the sync distance was as good as one beyond it. That was one site each.
  The client has a dynamic grid within the sync distance and by reading may load the ground
  under it, but it did not have the sector when the tree was cleared, 5 updates after the
  truck came.
- Near the player only the look was wrong, until the rejoin. Whether going away and coming back
  is enough was not tried. After the rejoin only near2 was reported.

**The runs.** Six, of which the last three are complete. The first two ended `failed` for want
of a wooded Farm for the saved world. The third hung and timed out, after the plugin was given
a box at the planet's centre; only its count of places is used. Without that box it did not
happen again. The last three passed every case of the spike. The script still calls them
failed because of the cut-down case list: it wants a line of `positions-precise`, and that
case wants a Farm of `table-saved-first`.

### Pieces that meet the ground (phase 11a)

A spike on the dev server on 22 December 2026 with throw-away cases, not in the repository.
**Result:** the struck truck of phase 8 stood on a tree. Clearing the tree ends it, and
switching off damage does not. The other questions need no change to the engine now.

**The struck truck.** At the 14.3° site a tree stands inside the truck's box, 1.5 m left of
its pivot. The two sites where the truck always stood have none. The truck lost its first
blocks 2 updates after the tree's sector had its collision (24 in all). With the tree cleared
it lost none and moved 0.01 m.

Then nine places in one world, one truck each, the same nine in every session. Four have no
tree in the box or within 6 m of it: two flat (2.2° and 2.6°) and two steep (14.8°). Five have
one: the 14.3° site and four where the truck was set over a tree on purpose, two flat (0.6°
and 1.8°) and two steep (13.0° and 14.4°). Each cell has the blocks lost in the 300 updates
after the truck came, and how far it lay from its place some 100 updates later:

| Session | 14.3° site | Flat 1 | Flat 2 | Steep 1 | Steep 2 |
|---|---|---|---|---|---|
| 1: as shipped | 59, 10.5 m | 24, 5.2 m | 18, 2.0 m | 41, 185 m | 34, 4.6 m |
| 2: world's `EnableVoxelDestruction` off | 0, 4.6 m | 0, 15.7 m | 0, 3.7 m | 0, 12.0 m | 0, 113 m |
| 3: world's `DestructibleBlocks` off | 0, 2.2 m | 0, 31.4 m | 0, 64.4 m | 0, 131 m | 0, 1.7 m |
| 4: the grid's own off for 60 updates | 11, 1.8 m | 0, 26.3 m | 0, 0.05 m | 7, 0.9 m | 2, 6.1 m |
| 5: the same for 300 updates | 0, 14.2 m | 0, 30.8 m | 0, 60.9 m | 0, 8.6 m | 0, 110 m |
| 6: tree cleared from the sector's first update on | 33, 3.7 m | 33, 28.1 m | 28, 2.6 m | 32, 116 m | 104, 32.2 m |
| 7: tree cleared once the sector had its collision | 0, 0.01 m | 0, 0.05 m | 0, 0.05 m | 0, 0.02 m | 0, 0.01 m |
| 8: as 6, with 5 m around the boxes | 47, 3.5 m | 24, 1.2 m | 64, 3.4 m | 7, 57.2 m | 0, 0.01 m |
| 9: as 7, with 5 m, by the plugin of the player session | 0, 0.01 m | 0, 0.05 m | 0, 0.05 m | 0, 0.02 m | 0, 0.01 m |

The trucks without a tree lost nothing in any session. They moved 0.04 m at most, at 0.34 m/s
at most.

- **The slope is not the cause.** Trucks stand on 14.8° and break on 0.6°.
- **Protection from damage only hides it.** The truck keeps its blocks and is thrown all the
  same, up to 131 m. In session 4 it also broke once damage was on again. The one that was not
  thrown there was not looked into. In session 5 the count ends when damage comes on again, so
  what broke after that is not known.
- **The tree throws the truck, and the ground breaks it.** That is likely from session 2: a
  grid can't break on the ground there, and all five were thrown whole. By reading, the game
  never breaks blocks off against the sector that holds the trees
  (`MyGridPhysics.BreakLogicHandler`).
- **Clearing works once the sector has its collision:** five of five trucks, twice (7 and 9).
- **Clearing as soon as the sector has data does not** (6 and 8). The likely reason is that the
  collision is made one update later, with the tree in it. The trace of session 8 shows that
  order for the four trucks that broke. The fifth got both at once and stood. In session 6,
  which has no such trace, it broke too, so this is not shown.
- It fits what phase 8 saw. A truck held 0.1 m higher or held longer is still in the tree. In
  session 1 the tree at the 14.3° site was gone afterwards, so a later truck there finds none.
  At three of the other four sites it still stood.
- The plan's limit from speed and turn rate was not used, as a lost block or a throw told the
  sessions apart. Trucks on a tree tilted by up to 175°. The distance was read some 100 updates
  later than planned. Each session ran once.
- The ground was measured only under the planned place. There it was dug 0.7 to 2.2 m deep at
  four of the five sites in session 1, and not at all in sessions 2, 3, 5, 7 and 9. Where the
  thrown trucks came down was not measured.

So spawn protection is not needed for this. Clearing the trees is the answer, as proposed
under *Trees and boulders in a site*. The example's `Loose` profile went from 15° to 12°
because of this truck (phase 8), and that reason was wrong: without a tree a truck stands on
14.8°. Hendrik decided on 23 December 2026 to keep 12°. It is example content, more slope would
find hardly more sites, and Phase 12 sets the limits of the real content.

**A buried static piece stays static after a split.** `Scrapyard Test Split` was set 0.5, 0.3,
0.1 and 0.02 m into the ground, on ground uneven by up to 0.11 m. All parts stayed static and
in place, after the engine's own split and 400 updates after a block was removed. They did so
even 0.05 to 1 m *above* the ground. From 1.5 m up they became dynamic and fell. Fine as it is.

**A loose piece pinned beside its parent is not held for its ground.** Dumpsters, 120 updates
after they came, against ones scattered at the same places:

| Parent | Way | Tries | Moved at most | Tipped over |
|---|---|---|---|---|
| Silo (static) | pinned beside it | 10 | 0.04 to 0.41 m, one 2.7 m (it sank 2.2 m) | 2 |
| | scattered | 10 | 0.04 to 0.05 m | 0 |
| Truck (loose) | pinned beside it | 10 | 0.04 to 0.41 m | 1 |
| | scattered | 10 | 0.04 to 0.05 m | 0 |

None lost a block. The trees were cleared first, and the pinned ones came first.

This is a plain `Pinned` piece, set here at the height of the terrain. The planner doesn't do
that: it takes the height from the parent, so on uneven ground such a piece also floats or is
buried, which no hold cures. A piece pinned with `OnGround="true"` is held for its ground
already, as the scattered ones are, and is meant for this use (design, *Pinned to ground*).
**Proposed:** no change to the engine. The [content guide](Content-XML.md) now says why such a
piece needs `OnGround="true"`.

**A part split off a held piece is not held.** The part came 1 update after its piece, in ten
tries. It moved 0.06 to 2.6 m in 120 updates and turned by up to 26°. The held rest moved
0.15 m at most, and whole controls 0.13 m.

**Holding the parts too changes nothing for the converted content** (26 December 2026). Eight of its
loose pieces come apart when their helper blocks go, and Rusty Beeriev Plane 01 can break as it
tips over. A throw-away change put the parts back like the grids of the piece while that waited for
its ground. Each of the nine stood at two places, four times with the change and four times without.
The pieces moved and turned alike. Of the parts that went furthest, those of the plane came 9.8 to
11.2 m without and 10.5 to 10.7 m with it, the wheel of KCLang Truck #02 5.2 and 5.3 m at most.
How long each part was held was not looked at. So the parts roll and fall, they are not thrown, and
Hendrik decided to leave it. The runs are `Free1` to `Free4` and `Held1` to `Held4` in the work
folder `SY-Phase12-Part3-Work`, with `HoldParts.patch`.

**Many small pieces in one job.** 121 pieces with block types the session had not used:

| Piece | Last piece in the world | Longest wait of one piece | Second job, the same pieces |
|---|---|---|---|
| Wheelbarrow, 30 blocks | update 14 | 5 updates | update 11, wait 5 |
| Dumpster #01, 87 blocks | update 23 | 6 updates | update 22, wait 9 |

No piece failed. The timeout of 600 is far off. Phase 6 had estimated that such a job comes
near it. Each job was 121 copies of one prefab; one of many different prefabs was not tried.
Fine as it is.

**The runs.** 14 runs, two of them to find the tree. The script calls every one failed, for
the cut-down case list: in the first two and session 1 no case saved the world, in the others
the line of `positions-precise` is missing. Every case of the spike ran to its end.

### Finding a site (phase 11a)

A spike on the dev server on 22 December 2026 with throw-away cases. **Result:** the search is
fine, it only stops too early. **Recommended:** raise `Director.MaxCandidatesPerJob` from 24 to
96. That finds a site at 90 % of the places instead of 71 to 74 %. Only a default changes.

**Decided** by Hendrik on 22 December 2026: 96. Built in `522c681`. The suite's
`director-measured` on that commit (run `2026-12-22T19:06:33.2161427Z`):

- 90 of its 100 places found a site, after 1 to 90 candidates, the median 9. The other 10
  failed for the ground at all 96. No job took more than 11 ticks to place.
- In the queue of 8 made-up players a job held the slot for 6 to 24 ticks. The one that found
  no site took 10.
- Compared with the 30 runs with 24 candidates of the same day, two passes each:

  | | 24 candidates, 60 passes | 96, 2 passes |
  |---|---|---|
  | Slot held, share of the time | 12 to 28 %, median 15 | 23 and 24 % |
  | Updates that stepped a job, a pass | 18 after the first | 31 after the first |
  | Such an update, typically | 0.28 to 1.45 ms, median 0.33 | 0.45 and 0.59 ms |

  Some runs with 24 were as slow, so this run left open whether an update itself takes longer
  with 96.
- **The three closing runs of 23 December 2026,** six more passes with 96. The director was the
  same, only documents had changed:

  | Run | Slot held, share of the time | Longest job | An update that stepped a job, typically |
  |---|---|---|---|
  | Full suite | 38 and 19 % | 51 ticks | 0.32 and 0.32 ms |
  | Far planet | 22 and 22 % | 26 ticks | 0.34 and 0.32 ms |
  | Damaged table | 28 and 25 % | 30 ticks | 0.61 and 0.46 ms |

  So an update shows no sign of taking longer with 96. The slot can be held longer than the
  first run showed. The jobs of 30 ticks and more were all the first of their theme, and all
  stayed under the 60 ticks between two runs of the director.
- Single slow updates came with both. The first of the session took 59 ms, the first use of the
  code. The one at tick 122, where the first Paddock is planned, took 6.0 ms, and 4.9 to 10.1 ms
  in each run with 24. One in the second pass took 14.7 ms. With 24 there were six of 8.8 to
  22.2 ms in 30 second passes. The terrain and the checks had under 0.2 ms of the 6.0 and of
  the 14.7. What took the rest is not known.

What follows was written before the decision, with 24 as shipped.

Two sets of places on the test world's EarthLike, each with its own seeds: the 100 of
`director-measured`, and 1000 others so that small differences show. The player stands still.
The content is the example's and the add-on's, three themes in all. The job as shipped found a
site at the same 71 of the 100 places as ten days earlier, in the same number of candidates,
and at 737 of the 1000.

**Why candidates fail.** Of 12623 candidates the jobs looked at in both sets, 6 % were planned.
All the others failed for the ground:

| Reason | Share of the failed ones |
|---|---|
| The anchor's height variation | 96.2 % |
| The anchor's slope | 3.8 % |
| A required slot | 1 candidate |

- So nearly every site is lost before a second piece is looked at.
- The variation is tested first, so ground that breaks both limits counts there. By an estimate
  from eight points around the anchor, 93 % of those were too steep as well. Nearly all the rest
  are the Hangar's.
- One anchor stands out. The Hangar reaches 27 m from its pivot and allows 2 m of variation, as
  every `Building` does. It is the anchor in 458 of the 1100 jobs and found no site in 47 % of
  them. The other anchors reach 3 to 9 m and found none in 12 %.
- By theme, none was found in 47 % of the Paddock's jobs, which all have the Hangar, 22 % of
  the Farm's and 10 % of the Works'.
- A failed candidate costs 49 samples, mostly for eight headings on ground that no heading
  makes level. A planned one costs about 330.

**The variants.** Work is in terrain samples, and a tick has a budget of 500. The times are game
thread, for the 1000 places, one for each run. They vary, so small differences mean nothing. Only
48 and 240 were run with the tick budget:

| Search | Found, of 100 | Found, of 1000 | Samples a job (1000) | Most | ms a job |
|---|---|---|---|---|---|
| As shipped, 24 candidates | 71 | 737 | 782 | 2936 | 0.42, 0.46 |
| 48 candidates | 81 | 845 | 1051 | 3353 | 0.58 |
| **96 candidates** | 90 | 903 | 1352 | 5466 | 0.68, 0.70 |
| 240 candidates | 95 | 953 | 1839 | 12738 | 0.90 |
| Cheap look first, 24 | 71 | 737 | 353 | 1999 | 0.21, 0.22 |
| Cheap look first, 96 | 90 | 903 | 462 | 2148 | 0.27, 0.26 |
| Cheap look first, 240 | 95 | 953 | 525 | 2930 | 0.33, 0.29 |
| Cheap look at all 24, then plan from the most level on | 71 | 737 | 339 | 1955 | 0.19, 0.19 |
| Cheap look, half of them near the best, 24 | 71 to 77 | 724 to 755 | 368 to 388 | 1967 | 0.22 to 0.23 |
| Cheap look, half of them near the best, 96 | 92 to 94 | 916 to 918 | 489 to 523 | 3898 | 0.28 to 0.30 |
| Another theme when one finds nothing, 24 each | 93 | 955 | 1123 | 4982 | 0.60, 0.59 |
| Cheap look, 96, then another theme | 100 | 999 | 529 | 3506 | 0.30, 0.47 |

- **More candidates.** This is the engine's own job with another setting, 500 samples a tick.
  With 96 a job takes 3.2 ticks on average and 11 at most, against 2.1 and 6, and 0.7 ms of
  game thread against 0.4. Every site found with 24 stays the same, since the candidates come in
  the same order.
- **A cheap look first.** Five samples, the middle and four points at the anchor's reach. A
  candidate is skipped when they differ by over 1.5 times the anchor's `MaxHeightVariation`.
  That skips 86 % of the bad candidates and 0.1 % of the good ones. It cost no job its site.
  Nine samples were no better. A look over the whole cluster's circle is no use: at the same
  limit it skips 77 % of the good ones. It saves work and finds nothing more by itself.
- **Near the best.** Every second candidate was drawn within 100, 250, 500 or 1000 m of the most
  level one so far (up to 500 m with 96). A point outside the ring was replaced by an ordinary
  one. With 96 it finds 13 to 15 more of the 1000 and 2 to 4 more of the 100. With 24 the
  difference is within chance. It isn't worth the code.
- **Theme by ground.** At 218 of the 263 places without a site in the 1000, and 22 of the 29 in
  the 100, another theme finds one with 24 new candidates. At nearly the same points that had
  failed, another theme fits at 172 and 17. It is mostly Works that steps in. With 96 candidates
  it fills 96 of the 97 places that would stay empty.
- **A higher limit for the Hangar.** The engine's own job with another `MaxHeightVariation` for
  that one structure, sites found of the 1000 (of the 100):

  | Limit | 24 candidates | 96 candidates |
  |---|---|---|
  | 2 m, as shipped | 737 (71) | 903 (90) |
  | 3 m | 790 (75) | 943 (94) |
  | 4 m | 818 (80) | 965 (97) |

  A static piece is set below its lowest ground, so with 4 m the ground can stand up to 4 m over
  the Hangar's bottom. How that looks was not checked.
- Every variant but 48 and 240 without a look was run twice on each place, and gave the same
  site, theme and samples. The Hangar's limits ran once.

**What the reference mods do** (read). MES walks 8 directions from 3 to 6 km in steps of 150 m,
up to 168 places in one attempt, and takes the first where the ground stays within 2.5 m of the
middle, checked every 10 m in 8 directions out to 30 m for a small installation. LiteNPCSpawner
tries one random distance in each of 6 directions, with the same 2.5 m. Neither learns from a
place that failed. MES simply tries more places than we do.

**Recommended:**

1. `MaxCandidatesPerJob` 96.
   - **Cost:** at most 11 ticks as measured, and about 24 where the site checks refuse every
     candidate, 4 a tick. Both end before the next run of the director at 60. Content with
     required slots inside each other can take far longer. One made-up plan took 94,681 samples,
     190 ticks. If such plans fail late, a job can now repeat that 96 times instead of 24 and
     holds the only slot meanwhile. While the job
     plans candidates, the plans of admin commands get little or nothing of the budget. Refused
     candidates cost almost none of it.
   - **Why not 240:** with every candidate refused it would take 60 ticks, a whole run.
   - **Theme mix:** it comes closer to the weights. The Paddock has 25 % of the sites today and
     29 % then, and was drawn in 34 % of the jobs.
   - **What changes:** the default, the unit tests that expect it and the figures in the design.
2. The cheap look only when samples become scarce, with larger content or more jobs at once. It
   needs its own rule for an anchor without a static grid, which lies on the slope. None was
   tried here.
3. Another theme after the last candidate, if a place without a site bothers players. Works then
   has 37 % of the sites, against 35 % with 96 alone and 39 % today. Hendrik decided on 23 December
   2026 to leave it: the next attempt draws a new theme anyway.
4. A higher `MaxHeightVariation` for wide buildings is a choice of their content, to look at in
   Phase 12 with the converted buildings. It stays at 2 m
   ([measured](#planning-time-and-sites-with-the-converted-content-25-december-2026)).

A job that fails costs the player 75 s with the shipped settings: `RetryDelayTicks` is a minute,
and the next evaluation after it comes 15 s later. So all of this is a matter of polish. Not
covered: other planets, a player who moves, content whose required slots fail often, and players,
grids or clusters in the way. Phase 12 measures the rate again with the converted content. The
patch with the cases is kept outside the repository, in
`SY-Phase11a-Work\Task7\site-search.patch`, and applies to `00d4f63`.

**The runs.** Four. For the variants they share, the second and third gave the same figures in all
but time. The script calls them failed for the cut-down case list, as in the other spikes. Every
case ran to its end.

### Player runs at the origin and far out (phase 11a)

Three runs on 23 December 2026, one account over loopback on `SY-Torch-Player`, with the
uploaded core `979c636`. What was seen on the client is Hendrik's report or a screenshot. The
commands are from the server log. Hendrik was asked to report only what differs from the
sheet. Server and client logged no Scrapyard error, and the client started no director and
loaded no content.

**Commands and the travel record** (run 1, director on):

| Check | Result |
| --- | --- |
| Distance in `/sy director` before leaving and after the rejoin | 3147 m both times. Nothing reported of "first attempt free" or "new to the director", which would mean an attempt given away |
| Remote control of a ship 1 to 2 km away, the body stays | Nothing reported. The sheet expects that the body counts |
| Just inside and just outside the planet's gravity | Nothing reported. The sheet expects a distance inside and "not on a planet" outside |
| `/sy theme` with an unknown id of 80, 320 and 720 characters | The server took the commands, nothing reported about the answers |
| `/sy theme` with an unknown id of 2800 characters | **No answer.** The message had 2827 bytes, over the limit of 2000, and the server dropped it |
| `/sy clusters` next to a silo just spawned | The server took the command, nothing reported about the answer |

- **A line over 1983 bytes gets no answer.** The server only writes it to its log. This was
  known from reading and has now happened with a real client. Hendrik decided to leave it, as
  such a line is an error in any case.
- **Not seen by a player:** an answer that was cut to fit. None of the three ids that got
  through is long enough for one. `CommandWire.Fit` has its unit tests, and the case in the
  game reached the full 2000 bytes.

**The same farm at the origin and 10,000 km out** (runs 2 and 3, seed 438662874, director
off). The far world is the near one, moved by the offset of `-FarPlanet`:

| | At the origin | Far out |
| --- | --- | --- |
| Signal marker and a GPS on the same place, from close by | both 12.7 m, on one point | both 20.2 m, on one point |
| Measure, dumpster from the water tower | X -6.73, Z -15.00 m | X -6.74, Z -15.00 m |
| Ground, water tower | slope 4.24°, low -0.47, high 0.53, bottom -0.97 m | the same |
| Loot, symbol off the centre of the container | 1.4 cm | 0.7 cm |

- **No far-out error was found.** Hendrik did not report any jumping or shaking of the marker or
  the boxes, which the sheet asked for.
- **The dumpster is loose** and settles by itself, so 1 cm in X is no sign of one.
- **The Measure box stands about 25 cm off the dumpster's sides, in both runs.** They are half
  blocks, and the box goes around whole block cells. The sheet had asked for 5 cm. Hendrik
  accepted it.
- **The Ground preview was not measured against the blocks.** It goes around whole block cells
  too, so it stands clear of the visible tower, in both runs. Nothing was reported about it.
- **Loot.** Hendrik confirmed that the symbol matches the container. The figures come from
  the two screenshots, which are from different angles. The camera was worked out from 14 and
  13 corners of the dumpster in them, which it meets within 3.4 pixels. One pixel is about 1
  cm there, so both figures mean "no difference found".
- **Not compared far out:** the marker's distance with `/sy clusters`. The command was sent
  only at the origin, where nothing was reported that differs.

The sheet, logs and screenshots are in `SY-Phase11a-Work\Task8\Rest`.

### Phase 11a closing

On 23 December 2026 all runs passed on `04349f4`, with a clean working tree. Its mods, tools and
tests are those of `522c681`. Only documents changed since.

| Run | Unit tests | In-game cases | Run ids |
| --- | --- | --- | --- |
| Full suite | 5273 passed | 50 passed | `2026-12-23T11:20:33.5206422Z`, `2026-12-23T11:24:09.0913241Z` |
| `-FarPlanet` | not repeated | 50 passed | `2026-12-23T11:24:38.9307181Z`, `2026-12-23T11:28:27.2706641Z` |
| `-DamagedTable` | not repeated | 50 passed, then `damaged-table` | `2026-12-23T11:29:08.1902393Z`, `2026-12-23T11:32:56.6562793Z`, `2026-12-23T11:33:30.6697616Z` |

Every graceful stop was clean. The only `Scrapyard: error:` line is the one the damaged table is
meant to cause. The logs and reports are in `SY-Phase11a-Work\Task9\evidence`.

A fresh Opus reviewer read the whole phase, built it and tried 25 breaks. 20 failed a test, and
none of the other five matters. Nothing had to be fixed in the code. Hendrik closed the phase on
23 December 2026.

### Trees cleared at a site

Built on 23 December 2026 after the [plan](plans/2026-12-23-clear-trees.md), in `5721033`,
`c6f371c` and `c955572`. What is cleared, and when, is in the
[design](Scrapyard-Reimplementation-Design.md#61-creating-grids).

**In the code.** `ClearedGround` in `Engine` says whether a tree is in a piece's way.
`SiteClearing` in `Game` watches the clusters and calls the game. `SpawnRunner` owns it and
updates it after the jobs and before their callbacks.

- **The planet's sectors** come from `planet.Hierarchy.QueryAABB`. A sector is ready when it has
  `DataView` and `HasPhysics`.
- **A tree** is an item whose `GetEnvironmentalItemDefinitionId` is `Tree`, with a `ModelIndex` of
  0 or more. `EnableItem(index, false)` on the sector takes it away with its collision. The
  index is `SectorOffsets[k] + i`.
- **"Once per sector" goes by `SectorId`.** The game never sets the `EntityId` of a sector. It is
  0 for all, so with it only the first sector of a cluster would be cleared.
- **An error** ends the watch of that cluster with one `Scrapyard: error:` line. The job, its
  callback and the other clusters go on.
- **The log** gets one line per sector in which something was cleared, in the session's log only
  with debug on.

**Closed to mods** (tried with test builds): `ClearEnvironmentItemsBlocking`, with which the game's
own spawner does this, `MyPlanetEnvironmentComponent`, `BreakAt` on the module for breakable trees
and `MyPlanetSurfacePlacement`. `DataView.Items.Count` and the name of an item's type through its
definition are refused as well.

**By reading**, not tried:

- All 24 tree models of the game have a collision, and no bush model has. Clearing an item without
  one makes the game build the collision of the whole sector again.
- Trees that a planet mod gives another type than `Tree` are not cleared.
- A tree cleared while the game rebuilds a sector's collision for another reason could get its
  collision back.
- On a host or in single player a cleared tree may show from afar until the player comes near.

**The margin of 2.5 m.** 40 trucks (KCLang Truck #03) on slopes up to 12°, each with a tree 2.51 to
3.96 m beside its box, watched for 900 updates. All kept their 509 blocks and moved 0.22 m at most.
All 40 trees still stood. The sector had its collision 2 to 11 updates after the truck came. No
other loose piece and no other planet was tried.

**Trees left in buildings.** The spike's 372 clusters at random places and those at its ten wooded
sites were planned again. The 29 with a tree in a box or within the margin were spawned, and the
trees counted before and after:

| Trees | Before | After |
| --- | --- | --- |
| In the box of a building | 15 | 1 |
| In the box of a loose piece | 2 | 0 |
| In the box or margin of a building | 26 | 1 |
| In the box or margin of a loose piece | 6 | 0 |

The one left is in an Outpost that spawned alone, so nothing loaded its ground. The other 28
clusters had loose pieces. Every sector they brought had its collision, and no tree was left.
The good result goes with the example content: 384 of its 386 planned clusters have a loose piece.

**With the converted content** (26 December 2026) far more clusters have no loose piece: 24 % by the
weights of the themes. Up to 200 clusters for each of the 14 themes with buildings, 2800 in all,
were planned, their ground was loaded by a plugin, and the trees counted. Nothing was spawned.

| Clusters without a loose piece | Share of all clusters |
| --- | --- |
| All | 24 % |
| With a tree in the box of a piece | 0.7 % |
| With a tree in the box or the margin of a piece | 1.5 % |

- They are of `Pipeline`, `Silo`, `WaterTower`, `WindTower` and `Watchtower`, and one of
  `PowerLine`. It was one tree in one piece each time, most often a fence.
- A building far from the loose pieces of its cluster can keep its tree too. 11 of the 498 pieces
  that stood 100 m or more from the nearest loose one had a tree in their box. Whether their ground
  gets loaded was not looked at.
- **Hendrik decided to leave it.** Clearing once a player comes and the ground loads would by reading
  leave the tree in sight of that player until a rejoin, with nothing to walk into. Loading the
  ground at the spawn needs something loose set down there for it.
- The run is `2026-12-25T23:11:27.6515454Z`, `Trees1` with its patch in the work folder
  `SY-Phase12-Part3-Work`. `Loose1` has the share for all sites found.


**Cost** of `Update()` on the dev server:

| | Mean per update | Highest |
| --- | --- | --- |
| One cluster (6 tried) | 0.004 to 0.007 ms | 0.06 ms |
| Three clusters at once (12 tries) | 0.006 to 0.013 ms | 0.14 ms |
| First search and first clearing after a server start | | 0.5 ms and 1.9 ms |

The last row came once in each of two runs, with other clusters first in the second. So it goes
with the first use, probably the compiling of the code, and not with a cluster.

**The case `trees-cleared`** sets four trucks and three buildings over trees at one wooded place.

- It takes the trees and spots by a search, so another test world needs another place. It says
  then which piece found none.
- A tree that a truck fells is switched off like a cleared one. So the case looks at the trees
  before a truck can have felled them.
- Of the four trucks two have their tree at a corner. Such a tree often does nothing: without
  clearing, both stood in it unhurt.
- It was broken in 14 ways. Twelve failed every step they should: nothing cleared, no wait after
  the job, the turn left out or the wrong way, the box along the world's axes, a margin of 30 m,
  only buildings or only loose pieces cleared, the setting ignored, only the first sector cleared,
  an error in one cluster, and loaded ground cleared only 5 ticks after the job.
- Loaded ground cleared only after the job failed step 3, but not step 2. The job of a single piece
  ends in the update in which the piece comes, so nothing is late there.
- **Not shown by the case as it is:** that clearing must wait for the collision. It needs a sector
  whose trees have their data a tick before their collision. In 11 runs of that break, four of
  them with a busy CPU, both came in the same tick, and the case passed. An earlier state of the
  case met it once, and the trunk of the cleared tree still blocked. It does happen: 12 of the 40
  trucks of the margin run, set ten at a time, had the data first. So keep `HasPhysics` in
  `SiteClearing`, no test will miss it.

**The closing runs** passed on `838bdbd`, with a clean working tree:

| Run | Unit tests | In-game cases | Run ids |
| --- | --- | --- | --- |
| Full suite | 5315 passed | 51 passed | `2026-12-23T15:06:19.6435163Z`, `2026-12-23T15:11:11.4605031Z` |
| `-FarPlanet` | 5315 passed | 51 passed | `2026-12-23T15:11:53.9029639Z`, `2026-12-23T15:16:46.3406201Z` |

The logs have no `Scrapyard: error:` line. The case found the same seven spots 10,000 km out. The
first session takes 295 s of the 590 s allowed, some 80 s of it for the case.

The evidence is in `SY-ClearTrees-Work`.

### A structure's Yaw (24 December 2026)

A `Yaw` on a structure turns the piece from the facing it has without it (`0de50c9`,
[plan](plans/2026-12-24-structure-yaw.md)). Until then it counted from the main grid's forward and
dropped the facing of a cockpit or Remote Control.

- **The definition keeps the angle,** and `PieceMeasurer` turns the facing it has found, about that
  facing's up. `Up` and `Forward` stay null then. `Override` as a source means the two only.
- **A copy that has lost its control** takes the saved facing, which has the turn in it, so it isn't
  turned again. One that has changed otherwise too takes its grid's axes, turned by the `Yaw`,
  and the difference is reported.
- **Controls that disagree** still give their warning with a `Yaw`, as it counts from the first.
- **No piece stands differently.** The engine's measures of all 206 converted pieces before and after
  differ in the line `oriented by:` of the 42 with a `Yaw`, and in nothing else.

| Run on `cce433f` | Result | Run ids |
| --- | --- | --- |
| Unit tests | 5410 passed | |
| Full suite | 51 passed | `2026-12-24T00:01:01.3552817Z`, `2026-12-24T00:05:58.1842010Z` |
| Content check of the conversion (`756b783`) | One finding not accepted | `2026-12-24T00:06:57.2218783Z` |

The finding was the workbench of Shed Small #03, which tipped over. Only marker blocks held it. The
shed has no `Yaw` and its measure is the same as before. Alone, it tipped in one of four runs. It was
then accepted in the conversion (`023ed1e`), and the results of the check were judged again with that
list: nothing is left. The check was not run again, as neither engine nor content had changed.

### The weight of a pool in a pool (24 December 2026)

An entry that names a pool and has no `Weight` weighs what that pool's entries weigh together, plus its
`NothingWeight` unless a piece must be given (`a84835f`, [plan](plans/2026-12-24-pool-weight.md)).
Until then it weighed 1, and the conversion had three sums worked out by hand.

- **Worked out at the draw,** by `PoolPick.WeightOf`, as it depends on the planet and on whether a piece
  must be given. `PoolEntry.Weight` stays 1 where none is written, so the content checks that ask for
  a weight above 0 are as before.
- **`/sy show pool`** has no planet, so its sum counts every entry and the `NothingWeight`.
- **No odds change.** The example add-on's `Clutter` and the conversion's `Trains` write the 1 they
  relied on. The conversion's vehicle pools share one scale (`3d60f8f`). The engine gives its three
  pools in pools 16.5, 18.5 and 23.
- **No recorded plan and no in-game expected file changed.** Messages, measures and places of the
  content check are the same as on `cce433f`, byte for byte.

| Run on `1425e52` | Result | Run ids |
| --- | --- | --- |
| Unit tests | 5423 passed, and 70 of the conversion | |
| Full suite | 51 passed | `2026-12-24T08:41:01.7639424Z`, `2026-12-24T08:46:08.7538263Z` |
| Content check of the conversion (`d9f5052`) | Passed | `2026-12-24T08:47:14.8720330Z` |

Opus and then Fable reviewed the whole plan. Neither had a finding.

### The best of several sites

The site was chosen by the anchor alone, so much of a cluster could find no room there. A placement job now
compares up to four sites that have a plan (design §5.2, step 5). With the converted content, 1000 jobs of each
theme, this is the share of the pieces of lines that found no room, by the number of sites compared:

| Sites compared | 1 | 2 | 4 | 8 | 8 tries at the same site |
| --- | --- | --- | --- | --- | --- |
| No room | 28 % | 13 % | 7 % | 4 % | 12 % |
| Terrain samples of a job, average | 667 | 859 | 1031 | 1132 | 1068 |

- **Measured with a probe** (run `2026-12-25T23:45:12`) that gave the further sites 96 candidates of their own. The
  engine shares the 96, which costs about half a point.
- **Turning the cluster at the same site** gains less for the same samples, so it isn't done.
- **The log** counts the sites that had a plan and were not taken: `earlier rejections: players 0, …, the ground 5,
  less complete 2`.

### Planning time and sites with the converted content (25 December 2026)

Measured to decide whether planning needs a thread of its own or a cheap look at the ground first,
and whether wide buildings may stand on rougher ground. Hendrik decided to change none of it.

The step `themes` of the content check ran on the dev server with its jobs changed: 1000 for each of
the 17 themes, five at each of 200 places, with the shipped 96 candidates and 500 samples a tick, and
a clock around each step. The test world's EarthLike, a player who stands still, nothing else built.

**Planning time,** on the game thread:

| | Median | 99 % at most | Most |
| --- | --- | --- | --- |
| A job's longest step | 0.18 ms | 0.65 ms | 4.2 ms |

- **A whole job** takes 0.38 ms on average, 2.0 ms at the 99th percentile and 4.3 ms at most, in
  2.2 ticks on average and 13 at most. The heaviest themes average 0.87 ms (`Industrial`) and
  0.83 ms (`Warehouse`).
- **That was with one plan a job.** Since a job compares up to four sites it takes 1031 samples instead of
  667 on average, and 7237 instead of 4120 at the 99th percentile, so its total time grows and it runs over
  more ticks. A tick is still held to its 500 samples. It wasn't timed again.
- **First use.** The first job after the start took 39 ms, the second 13 ms and the fourth 4 ms. The
  others stayed at 1.8 ms or less. It is probably the game compiling the code at its first use. That
  is once for each start of the server, whatever the content.
- **So neither is built.** A thread would save well under a millisecond in most ticks. It would need
  rules for cancelling, for exceptions and for checking the site again. The cheap look saves samples and
  finds nothing more (*Finding a site*).

**Sites.** Of the 17,000 jobs 626 found none, always for the ground. With the weights of the themes that
is 3.3 % of the director's jobs. The next attempt comes after about 75 s and draws a new theme. This
is how many of 1000 jobs found a site when every structure with a `MaxHeightVariation` of 2 m, 100 of
them, was given another:

| Theme | 2 m, as shipped | 2.5 m | 3 m | 4 m |
| --- | --- | --- | --- | --- |
| `Warehouse` | 814 | 847 | 882 | 922 |
| `Hangar` | 815 | 848 | 888 | 930 |
| `ServiceStation` | 916 | 945 | 966 | 990 |
| All 17 themes, of 17,000 | 16,374 | 16,524 | 16,642 | 16,763 |

- **2 m is what these buildings can take.** Their floor is 2.5 m over their bottom, and the bottom is
  set at least 0.5 m under the lowest ground (`StaticBurial`). With more the ground can come through
  the floor. 2.5 m would need them not to be sunk at all, for 3 to 4 more sites in 100.
- **If they are too rare in play,** give their themes more weight. For rougher ground the prefabs need a
  deeper foundation.

The run is `2026-12-25T22:37:52.3429396Z` on `3a3407d` with SY-Content at `f107bfd`. The patch and
the figures of every job are `Planning1` in the work folder `SY-Phase12-Part3-Work`.

### Phase 12 closing

On 26 December 2026 all runs passed on `2028a8f`, with a clean working tree. Its mods, tools and
tests are those of `cf08ffd`. Only documents changed since.

| Run | Unit tests | Result | Run ids |
| --- | --- | --- | --- |
| Full suite | 5694 passed, 105 of the conversion | 52 passed | `2026-12-26T08:01:57.3153201Z`, `2026-12-26T08:07:06.1272421Z` |
| `-FarPlanet` | not repeated | 52 passed | `2026-12-26T08:08:24.5743109Z`, `2026-12-26T08:13:33.6727611Z` |
| `-DamagedTable` | not repeated | 52 passed, then `damaged-table` | `2026-12-26T08:14:45.1364509Z`, `2026-12-26T08:19:51.6309837Z`, `2026-12-26T08:20:25.6063361Z` |
| Content check of the conversion, on `cf08ffd` | | Passed | `2026-12-26T00:40:46.1329321Z` |

The logs and reports are in `SY-Phase12-Part3-Work`: `Closing1`, `Closing1-FarPlanet`,
`Closing1-DamagedTable` and `Best1`.

A fresh Opus reviewer and then Fable read the whole of part 3. Neither found a fault in the code. Opus
also ran 5,554 random plans and 250 placement jobs with poses, yaws and lines mixed. They came out the
same at every budget, and each job took the site that a search by brute force found. The minor points were in documents and are corrected.

**Tried and dropped by Hendrik:** the pieces of a line that sink to meet their neighbours in height.
The steps stay as they are.
