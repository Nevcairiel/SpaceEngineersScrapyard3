# Scrapyard rebuild without MES: design

This design includes intended features for later phases. Phases 1 to 11 are
done. The [handoff](Handoff.md) records the
tested baseline and the [roadmap](plans/2026-12-09-roadmap.md#phases) lists
the phases to come.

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
  inherited from MES. The first planned ones are datapad leads to deferred sites (§14) and
  starter help for new players (§15).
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
- A **testing mod** and a unit test project (§13a). They are not published.
- A small **sample content mod** that uses a handful of existing Scrapyard prefabs to exercise
  every feature:
  - a theme with scatter slots and a pool with `NothingWeight`
  - a structure with pinned child slots (the service station with its car and dumpster, or the
    hangar with its car), and a piece pinned to a pinned piece. As built: a truck in the hangar
    with a wheelbarrow on its roof; the same truck is also scattered, so the wheelbarrow lies
    on a piece that lies on a slope
  - **grids with mechanical connections** (rotors and wheels), static and dynamic, to prove that
    multi-grid pieces spawn intact. Picks from the current prefabs (none of them use pistons):
    - *Tower Crane #04:* a static construction crane, 4 grids joined by 3 rotors, with small-grid
      subgrids on a large static base. Covers the static case and the small-grid ground rule.
    - *Excavator #01:* dynamic, 5 grids on 4 rotors.
    - *Combine Harvester 01:* dynamic, 6 grids, 8 rotors and 4 wheels.
    - *Rail Bridge 1A:* static, 18 grids with 6 rotors and 14 wheels, the largest multi-grid prefab
      in the set.
  - both ways of finding "up" (§4.2): a prefab oriented by its cockpit or Remote Control, and
    one with neither that uses the vanilla convention (the base game's `P24_Alien1`, which the
    example names directly without copying it)
  - a line slot in a ring (a run of fence in a theme), a line slot at an offset (a fence along
    the hangar's wall) and a piece pinned to the ground
  - structures defined inline in a pool, and one defined on its own with slots
  - a loot rule set with a datapad set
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
- **Server-authoritative.** All spawn logic runs only on the server. In single-player and on a local host that is the local game. Clients run only the signal display (§8a), draw debug shapes for admins (§9) and send admin
  commands. They also need the content mods, for the prefab
  models and definitions.
- **The engine and the content are separate Workshop items.**
  - *Engine mod:* code, plus the engine's own small `.sbc` file (its placeholder prefabs, §6.1).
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
4. All definitions go into one registry. Every manifest names its mod with a short `Id` (for
   example `Scrapyard`). That id is the mod's namespace: every id a mod defines is local to
   it. Once a mod is published its `Id` must not change, because other mods refer to
   its content by it. Ids follow these rules:
   - **A plain id means the mod's own.** `Ref="Sheds"` is this mod's `Sheds` and nothing
     else, for every kind of reference: `Ref`, `Loot`, `Processing`, a datapad set, a
     profile. If the mod has no such definition, or the definition has an error, the
     reference leads nowhere; it never falls through to another mod's definition of that id.
   - **Another mod's definition is named with its mod id:** `Ref="Scrapyard/Sheds"`,
     `Loot="Scrapyard/BasicLoot"`, `Profile="Scrapyard/Building"`. A mod may write its own
     id in front as well.
   - **Two mods can use the same id.** Each has its own definition, and neither knows of the
     other. Two add-ons that both wrap the same prefab don't get in each other's way.
   - **A name in a profile or in `<Defaults>` means the definition of the mod that wrote
     it,** whoever takes the value. A structure of another mod that uses
     `Profile="Scrapyard/Building"` gets the processing and loot that profile names in
     `Scrapyard`.
   - To use another mod's structure with different settings, define a structure of your own
     for the same prefab.
   - **A mod can add to another mod's pool or theme:**
     `<Pool Id="Scrapyard/Sheds" Mode="Extend">`. Its entries or slots are appended. An
     add-on that contributes three sheds doesn't copy the pool. Without a mod id the
     extension adds to the mod's own pool or theme, and what it adds counts as written in
     that pool or theme itself: a mistake in it costs what a mistake written in the pool or
     theme would cost, and it is never skipped or counted on its own. Loot rule sets and datapad sets can't be extended in the first version: they are
     tailored to the mod they belong to. The same mechanism can cover them later.
     - An extension only adds entries or slots. It can't change the target's own settings,
       such as `NothingWeight`, `Weight` or the anchor; writing one is an error, and the
       extension is not used. That holds for an extension of the mod's own pool or theme
       too: the settings belong in the definition. A slot it adds may be `Required`.
     - What it adds belongs to the extending mod: that mod's defaults and profiles apply, the
       target pool's `Profile` doesn't, and a plain id in it means the extending mod's
       definition.
     - If the target doesn't exist, the extension is skipped with a warning, and counted
       as disabled in the summary. This is a warning so that an add-on for an optional mod
       loads without an error when the mod is not there. That holds as long as the
       extension names nothing else of that mod: a profile, a structure or a set of the
       missing mod named inside it is an error like anywhere else (see *A mod that is
       needed but not there*).
     - Definitions are applied first, extensions after, so an extension finds its target
       whichever of the two mods is loaded first.
     - An extension can only cost itself. If what it adds can't be used, or would break the
       target (a reference cycle, an anchor that could come up empty), the addition is left
       out with an error at the extending mod, and the target stays as it was. When a cycle
       is closed only by the extensions of two mods together, both additions go, and each
       mod's error names the other.
     - Any theme may use a pool for its anchor, also a theme of a third mod. An entry added
       to another mod's pool that can lead to a pool with a `NothingWeight` is therefore left
       out, with an error at the mod that added it, when a loaded theme anchors on that
       pool. Without such a theme the entry is used. Whether it is used can so depend on
       the other mods loaded; the target and its own entries never do.
     - A pool has to work on its own. One with no usable entry of its own is not used,
       whatever other mods add to it.
     - An inline structure is a structure in its own right. It stays defined when the pool it
       was written in is not used.
   - **A mod that is needed but not there** gives one error at the mod that needs it,
     however many places name it: the error counts the places, shows one of them, and says
     that what needs the mod is not used, while a structure or loot rule that only takes its
     loot or datapads from it stays and gets none. The same
     holds for a mod whose content is not used at all (a manifest with an error, for
     example). What follows from it, such as a theme that loses its anchor, is still
     reported where it happens.
   - **What an add-on can't do:** change or replace another mod's definition, change its
     `<Defaults>`, remove an entry or slot, or extend a loot rule set, datapad set or
     processing rule set. `mods/ScrapyardExampleAddOn` shows what it can do.
   - **A structure and a pool with the same id in one mod** is an error, because a `Ref` names
     either.
   - **Two structures in one mod wrapping the same prefab** must each have their own `Id`;
     otherwise both default to the prefab name, which is an error.
5. **Validation** runs after loading everything. The loader checks whatever it can check
   without the world, so that a mistake shows up as a message at load and not as a wrong or
   missing spawn. It never silently falls back to a default when a value is wrong. The list
   below is the minimum; the builder adds a check wherever a setting can be written wrongly.

   *References and numbers*
   - every referenced prefab, container type, pool, structure, profile, loot rule set,
     processing rule set, datapad set and block definition exists (a missing faction is checked later, §6.3)
   - numbers are in range (min ≤ max, chances between 0 and 1, counts, weights and distances
     not negative, at least one entry with a weight above 0 in every pool)
   - unknown element and attribute names (see *Schema rule*, §4.2)

   *Directions and placement*
   - a `Forward` and `Up` pair, on a pinned slot or a structure, isn't zero-length and is
     perpendicular. Vectors that are slightly off length are normalised without a message.
   - a structure or fixed pin accepts either `Yaw` or the `Forward` and `Up` pair.
     Writing either axis together with `Yaw` is an error, even at zero degrees.
   - a slot ends up with exactly one placement. Its own placement replaces its profile's; a
     slot with none from either is an error, and so is one that writes two itself.
   - settings that don't belong to the chosen placement are errors, not ignored: `Forward` and
     `Up` with `OnGround="true"`, `Yaw` or `FaceParent` on an anchor, `Direction`
     or `Gap` outside a line,
     a line with neither a ring nor an `Offset` (except on an anchor) or with both, any placement other than a line on an anchor, a `Chance` below 1 on an anchor
   - a plain pinned slot (without `OnGround`) that can place a structure with a static grid,
     directly or through its pool. The message names the slot and the structure, and the slot
     is not used; a `Required` one takes its owner with it, or, when another mod added the
     slot to a theme, that mod's extension, and the theme stays. When the structure only got there
     through an entry another mod added to a pool, that entry is left out with an error at that
     mod, and the slot stays. Neither the order the mods load in nor the order of the files
     changes the outcome.
   - a `Count` above 1 on a pinned slot or on an anchor that isn't a line (every piece would
     land on the same spot)
   - a ring or an `Offset` on an anchor line (its first piece is at the site)
   - a plain pinned offset (without `OnGround`) that puts the child's pivot far outside its
     parent's footprint (warning: probably a wrong sign or a swapped axis). Far outside means
     further out than the parent's box, measured and overridden together, grown on every side
     by its longest side. It is reported only if that holds for every pose the parent can
     lie in, and on a theme's slot for every structure the anchor can be.

   *Structures*
   - the prefab exists, its file can be read, it has at least one grid and at least one block
     the game knows that processing leaves, and the piece frame can be worked out (§4.2). A
     structure with any error found when its prefab is measured, these and those under *Grids
     and ground*, is not used, and neither is a pool entry for it.
   - blocks the game doesn't know, which are left out of every measure as the game leaves them
     out of the grid (warning; a block mod may be missing)
   - several equally good cockpits or Remote Controls to take the orientation from, facing
     different ways (warning)
   - `Footprint` and `Pivot` overrides leave the pivot inside the footprint box (warning)

   *Loot and datapads*
   - a loot rule matches at least one block type, and has either `Count` or `Fraction`
   - a loot rule's container type exists in the game and holds items; one that doesn't
     costs the rule, and the set stays
   - a block type in a loot rule or a processing rule that the game doesn't have (warning: it
     matches nothing, and may belong to a block mod that isn't loaded; the rule stays)
   - a loot rule whose block types occur in no structure that can get its rule set (warning).
     A structure can get a set as its own or its profile's, through a theme that can hold
     it, or spawned alone (§9) from its mod's defaults, with what its slots can give, when
     those defaults name an `Owner`. A slot that never places anything (`Chance` 0 or a
     `Count` of 0) gives nothing here.
   - a datapad whose text is over 999 or whose title is over 250 UTF-16 units, whose title
     and text together are over 900 bytes of UTF-8, or that holds a character outside the
     Basic Multilingual Plane in either (§4.2, *Datapad set*). Each is an error of its own
     for that entry, which is left out; the rest of the set loads
   - datapad entries have a title and a body; placeholders are known (§4.2, §14)

   *Content that can never appear*
   - a pool, structure, profile, loot rule set or datapad set that nothing refers to (warning)
   - a theme or pool entry whose conditions can never hold together, such as a planet that is
     both required and blocked (warning)
   - what is written so that it never does anything (warning): a theme or pool entry with a
     `Weight` of 0, a slot with a `Count` or `Chance` of 0, a loot rule with a `Count` or
     `Fraction` of 0, datapads with a `Count` or `Chance` of 0 or from a set without entries
     or with weights of 0 only, a datapad entry with a `Weight` of 0, a loot rule set that
     something names and that has no rule left, a slot of a theme whose conditions can't
     hold together with the theme's

   *Grids and ground*
   - static grids are large grid (§4.2)
   - a fully dynamic structure with a sinking `GroundOffset` of its own, or a static one with a
     lifting `GroundOffset` of its own (warning: it has no effect, §4.2). One inherited from a profile or the defaults is not reported.
   - an anchor can't resolve to "nothing": no `NothingWeight` on an anchor's pool, except for
     an anchor line, where it applies to every piece but the first
   - no reference cycles
   - on flat ground, no small grid of a structure with a static grid is below the ground,
     whether it is joined to that grid or only stands on it. This is a sanity check with a
     warning only. The real check needs the terrain at the site and runs when a cluster is
     planned (§5.3).
   - on flat ground, no large grid of such a structure that isn't static itself is below the
     ground. Also only a warning, and the only check there is: the planner doesn't look at
     these grids.

   Invalid definitions are disabled with a clear log line naming the mod, file and id, the
   setting that is wrong and what was expected. A reference to a disabled definition is
   dropped with a message of its own. An item that can't work without it (a theme whose anchor
   or `Required` slot is gone, a pool left empty) is disabled too, and the message says why.
   The rest keeps working. Warnings never disable anything. A summary line reports what loaded and what was rejected.
6. Content is read only at session start. An admin reload command (§9) is a builder option.

### 4.2 Definition types

The schema is built as described here (phase 3); the wiki (roadmap, phase 13) will list every
element and attribute.

**Authoring principles.** Content is written by people who build grids, not programmers.
- Every value has a sensible default, so a typical line states only what makes that item
  different. Values shared by many items are set once (see *Shared values* below).
- References are plain ids: `Ref="Sheds"`, not `Ref="Pool:Sheds"`. Within a mod, structure and
  pool ids share one namespace, and a clash is a validation error. Another mod's definition
  is named with that mod's id in front: `Ref="Scrapyard/Sheds"` (§4.1).
- Mistakes are reported, not silently ignored. Validation names the mod, file, id and the
  offending value. A private notice appears when an admin
  joins a world with errors, including on a dedicated server (§9).

**Structure.** One placeable piece. It wraps a vanilla prefab and says how to put it on the
ground.
- `Prefab`: the vanilla prefab subtype.
- `Id`: optional. Defaults to the prefab subtype, so most structures need no separate id.
- `Profile`: optional structure profile (see *Shared values*).
- `GroundOffset`: an adjustment to the structure's height, in metres, counted from the highest
  ground under it (see *Ground height* below). A negative value sinks a piece with a static
  grid: that much of the highest ground lies over its bottom. A positive value lifts a fully
  dynamic piece that much over the highest ground. A static piece is sunk 0.5 m under the
  lowest ground under it in any case, so only an offset that sinks it deeper than that shows:
  `-0.5` and smaller values change nothing. A static piece can't be lifted and a dynamic one
  can't be sunk.
- `Footprint`: optional override for the box that terrain checks, ground height and
  distances to other pieces use. By default it is the box around all blocks of the prefab's grids,
  measured in the piece frame (below), so a tower crane's covers its jib as well as its tower.
  An override is a box in the piece's orientation, with its corners given relative to the
  default pivot (including the wheel rule below). The pivot then becomes the bottom
  centre of the override. The game's
  own planetary spawner works the same way: one box per prefab, used for the slope check and the
  free-space check.
- `Up` and `Forward`: optional override of the piece's orientation (below), for odd cases. They
  are written in the block axes of the prefab's main grid (below).
- `Yaw`: turns a prefab that faces the wrong way, such as a fence panel built with its wall
  along its forward, or a vehicle whose Remote Control looks backwards. It is an angle in
  degrees, clockwise seen from above, from the orientation the piece has without it (below):
  that of its cockpit or Remote Control, else that of its main grid. The turn is about that
  orientation's up. `Yaw="0"` changes nothing, and `Yaw="180"` turns the piece round however
  its grid was built. `Up` and `Forward` instead replace that orientation, so `Yaw` together
  with either is an error. It is not a slot's `Yaw` (below), which turns the finished piece on
  the map. (Until 24 December 2026 it counted from the main grid's forward and dropped the
  facing of a cockpit or Remote Control. The angle an author needed then depended on how the
  grid had been built.)
- `Pivot`: optional override of the piece's pivot point (below), for lopsided prefabs.
- `Pose`: any number of ways the piece can lie, such as on its side, each with `Roll`, `Pitch`,
  `Yaw` and a `Weight` among the poses (1 when left out). Poses of the structure's own replace
  all of its profile's, and a single `<Pose />` is the piece as built.
  - The angles turn the blocks from how they stand without a pose, in the order `Roll`, `Pitch`,
    `Yaw`, each about the level axes of the piece frame (below). `Roll` 90 lays the piece on its
    right side, `Pitch` 90 stands it on its tail, `Yaw` 90 turns it to the right on the map. That
    is the opposite sense to the structure's `Yaw`, which turns the front and not the blocks.
  - Every pose that turns the piece is measured at load, as a piece of its own: box, pivot,
    wheels and height fit the pose. Everything else is the structure's and the same for all.
  - `Footprint`, `Pivot`, a pinned slot and a line with an `Offset` name points on the piece that
    fit one pose only. Together with a pose that turns the piece they are a validation error.
  - Each piece draws its pose when the cluster is rolled, straight after its pool has given it
    and before its own slots. With fewer than two poses nothing is drawn. A slot can take its
    pieces as built (`Poses`, below).
  - A pose with a `Weight` of 0 is left out with a warning; none left is an error.
- **Static grids come from the prefab.** Which grid is static is set in the prefab itself, as
  today: a building's base grid is static, and everything joined to it (rotor tops, wheels, small
  parts) stays dynamic, even when it's large grid, such as a tower crane's rotating top. Vehicles
  have no static grid. There is no structure setting for this in normal use.
- `ForceStatic`: optional, for the rare prefab saved without a static base. Makes the prefab's
  base grid static: the one the other grids hang from through rotors, hinges, pistons and wheels.
  All other grids keep their own flag. It's a validation error if the base can't be identified
  unambiguously (more than one candidate) or if it's a small grid. Links and the base are
  judged after processing (§6.2). Locked landing gear is not such a link: a prefab with a grid
  that only stands on its landing gear has more than one candidate, and its base grid has to
  be made a station in the prefab itself.
- **Small grids are never in the ground.** Small grids can't be static, so they always spawn
  dynamic, and a dynamic grid inside terrain gets pushed out violently.
  - A structure without a static grid, entirely small grid or not, lies on the slope with its
    bottom clear of the highest ground under it, never below (*Ground height* below). A
    `GroundOffset` that would sink it has no effect, and is a validation warning when written
    on the structure itself.
  - Small grids that belong to a larger structure, joined to it (for example by rotors, like
    the small parts of a tower crane) or only standing on it (a train car on a bridge), move
    with that structure and can't be lifted on their own. If one of them would
    end up more than 0.05 m below the ground at a spot, the piece can't stand there (§5.3):
    an optional piece is dropped, and a required one blocks its parent (see `Required`). A
    prefab where that already happens on flat ground gets a warning at load. Since a static
    piece is always sunk by 0.5 m at least (*Ground height*), a small grid of one has to
    start 0.45 m above the piece's bottom at least, or the piece fits nowhere.
  - A static small grid, from the prefab or from `ForceStatic`, is a validation error.
- `MaxSlope` and `MaxHeightVariation`: terrain tolerance over the footprint.
  - `MaxSlope` is the overall tilt of the ground, in degrees: the angle of the plane that fits
    all terrain samples under the footprint best. One bump or hole hardly changes it. It
    applies to every piece, also to a vehicle. Without a value it is 25°, a generous last
    check so that nothing is spawned where it is hard to reach, and under the 30° from which
    most planets add surface detail the engine does not see (§5.2). It is no cap: content may
    set more, and `MaxSlope="90"` switches the check off, since no fitted slope is more.
  - `MaxHeightVariation` is the difference between the highest and the lowest sample, in
    metres. For a static piece it also bounds how deep its high side is buried (see *Ground
    height* below). For a fully dynamic piece it is measured from the slope the piece lies
    on, so it says how rough the ground is, not how steep.
  - Without a value `MaxHeightVariation` is 3 m. In practice the height variation is what
    limits a building and the slope a vehicle: on a plain slope those 3 m bind before 25°
    for any static piece longer than 6.4 m.
- `Processing`: zero or more prefab processing rules (§6.2).
- `Loot`: optional loot rule set for this structure, used in whatever theme it appears (see
  *Which loot applies* under *Loot rule set*).
- `Slots`: optional child slots that always go with this structure, wherever it's used. For
  example, a hangar has a pinned slot for one car from the "garage cars" pool. The car inside the
  hangar is part of the hangar's definition, not each theme's.

**Piece frame: orientation and pivot.** Every structure has one frame: an up direction, a
forward direction and a pivot point. Ground height, the footprint, pinned offsets and the
**measure** command (§9) all use it. The tilt a prefab happens to be saved with never matters.

*Orientation* comes from the prefab:
- **The main grid** is the grid with the most blocks among those that are static in the prefab
  file; a prefab without a static grid uses the grid with the most blocks. Blocks are counted
  as the prefab file has them, before
  processing; on a tie the first grid in the file is taken.
- **If the prefab has a cockpit or a Remote Control,** that block defines up and forward. The
  engine asks the main grid first and uses the game's own rule on its blocks. Of the working
  cockpits the best is looked at: the main one first, then one that can control the grid, then
  the first in the file. It is used if it can control the grid. Else a Remote Control is used
  (the main one, else the first in the file); else that cockpit, though it is only a seat or a
  bed; else a flight movement (AI) block. A cockpit that is not built far enough to work is
  not asked. Only if the main grid
  gives no block is the same rule used over all grids together, as the game does. A building
  then faces the way the building was built, not the way a rotor was left or a vehicle was
  parked on it. Of the 208 existing prefabs 197 stand as they do now; the 11 others have a
  working cockpit on a subgrid and are listed for the conversion (§11). A prefab gets a warning
  at load when a second candidate is equally good and would face a different way; the first in
  the file is used, and `Up` / `Forward` on the structure settle it. A `Yaw` doesn't, as it
  turns from the first. The engine reads the block
  before processing (§6.2) removes it.
- **Otherwise the vanilla convention applies,** the one the game uses for its own planetary
  encounters and trading stations: the main grid's own block axes give up and forward. The
  author builds the structure upright. No extra block is needed.
- **`Up` / `Forward` on the structure** override both. A building with a
  decorative seat in it would otherwise be oriented by that seat.
- **A `Yaw` on the structure** turns the piece from what the first two rules give.
- **A `Pose`** turns the blocks in the frame that the rules above give. The frame itself stays
  level: its up is still away from the ground and its forward is still where the slot points it.

*The default pivot* is the bottom centre of the bounds computed from
all surviving blocks in piece axes. Live and saved builds use the same rule.
- Use the eight cell corners of each ordinary block. For a known
  `Wheel`, including a modded or airborne wheel, use a cylinder centred
  on its cells, along its local Up. Its diameter is the shorter of the
  unturned X and Z sizes and its width is the Y size. This keeps wheel
  spin out of all three pivot coordinates at a fixed hub and axle.
  Suspension blocks and any other blocks on a wheel grid keep their corners.
- Keep all corners, including the wheels', for the measured box, the
  default footprint and the grid bounds. The pivot can sit above the
  box bottom. A fixed pin relates the two pivots. A ground placement
  uses the effective box to set height, including any `Footprint`
  override. See [wheel placement guidance](Content-XML.md#measure-a-wheeled-vehicle).
- Example: a highway bridge on two pillars has its pivot midway between the pillars, at the
  level of their feet.
- **`Pivot` on the structure** overrides it, as an offset from the computed point. It is meant
  for lopsided prefabs, such as a tower crane whose long jib pulls the box centre away from the
  tower.

**Ground height.** The pivot decides where a piece stands on the map. Its height comes from the
terrain under the whole footprint:
- **The samples.** The terrain is sampled on a grid under the footprint rectangle: in each
  direction the smallest odd number of points, 3 at least, that are one step apart at most,
  so the corners, the centre and points in between. The step is 5 m on a planet of 60 km
  radius or more and shrinks with the square root of the radius below that, down to 1 m at
  least (2 m on a 9.5 km moon): the game's height maps have the same number of pixels on every planet, so a
  small planet's relief is finer. The ground at the pivot is one more sample where the pivot
  lies inside the footprint box; a pivot moved outside it is allowed, and its ground is not
  counted. One piece takes 100000 samples at most; a footprint that would need more (a
  mistyped `Footprint` override of kilometres) can't stand anywhere, and the reason says so.
- **A piece with a static grid stands upright by gravity and is sunk.** Its bottom lies
  `GroundOffset` under the highest ground (an offset above 0 counts as 0), and goes down
  further, as far as it takes, to be 0.5 m under the lowest ground: the lower of the two. So
  no edge hangs in the air, and on flat ground a static piece is 0.5 m in at least. The examples
  here use the default `Spawn.StaticBurial` of 0.5 m to allow for terrain between samples.
  The server applies the configured value in both validation and placement.
  - Where the ground differs by less than the offset allows, all of it lies within the band
    the offset stands for, a foundation: never above its top, never less than 0.5 m above
    its bottom.
  - Where it differs by more, the low edge is 0.5 m in and the high side is buried by the
    difference more, which `MaxHeightVariation` limits. The high side is never buried by
    more than the larger of the offset and the height difference plus 0.5 m.
- **A fully dynamic piece lies on the slope and never starts in the ground.** Its up is that
  of the plane fitted through its samples, and it is raised along that up until its bottom
  clears the highest sample, by its `GroundOffset` more if that is above 0. Level above the
  highest ground, a 17 m vehicle on a 10° slope would hang 3 m up at one end and drop. A
  `GroundOffset` that would sink it has no effect (see *Small grids* above). Seen from above
  it still looks along its heading.
- **A dynamic piece's footprint is its real outline.** Lying on a slope it leans out of the
  rectangle it covers when level, downhill by the sine of its tilt for every metre a corner
  is above the ground at its pivot. Overlap and distances are judged with the rectangle
  around its box as it lies, seen from above; against another piece that lies on the slope,
  overlap is judged in 3D (*Distances between pieces* below). Its spot is searched with the level
  rectangle and checked again as it lies. With the pivot under the piece its limits bound
  the lean; one whose pivot was moved outside its box can't lie where it would reach
  further from its pivot than `MaxSlope`, `MaxHeightVariation` and its height allow.
- **The ground under the whole footprint counts,** including under parts that overhang, such
  as a tower crane's jib. A dip under the jib would sink the tower. A prefab with a long
  overhang should narrow its `Footprint` to the part that stands on the ground; terrain
  checks, ground height, distances and the pivot then all follow that part, and the engine no
  longer keeps other pieces away from the overhang.
- **Heights are measured along the up at the pivot,** so under a long piece level ground reads
  as dropping towards its ends: 150 m from the pivot by 0.19 m on a 60 km planet and by
  1.2 m on a 9.5 km moon. That counts against `MaxHeightVariation`.

*Foundations are the author's job.* How deep a building may be buried on its high side is set by
`MaxHeightVariation`: the difference between the highest and the lowest terrain sample under the
footprint. A piece can't stand where there is more than that.
- A building whose floor is the bottom of the prefab has its floor 0.5 m under ground at its
  lowest edge and its uphill doorway deeper by up to the variation. It needs solid blocks
  under its floor, or it will only look right with those 0.5 m in mind.
- A building with a foundation (solid blocks below the floor) keeps its floor clear on every
  side when the foundation is as high as the larger of the two: what `GroundOffset` sinks
  it, or `MaxHeightVariation` plus 0.5 m. The foundation shows on the low side and
  disappears into the ground on the high side. The deeper the foundation, the rougher the
  ground the building can stand on.
- Select the building with `/sy measure parent` (§9) to see its footprint
  box and bottom and check the depth of its foundation.

*Limits.*
- The bottom is measured in whole blocks, not block shapes. A static prefab whose lowest blocks
  are slopes or half blocks sits up to one block high, and sets a slightly larger sink.
- A prefab with an uneven bottom, such as a bridge with one longer pillar, is placed by its
  lowest point. Its shorter parts can still end above the ground; the engine doesn't check
  individual pillars.
- The planet's curve is ignored within a cluster, for the question where pieces lie in
  relation to each other only: gaps, overlaps and line steps are worked out on a flat map
  laid on the ground at the site. At 500 m from the site that is off by 0.07 mm per metre
  on a 60 km planet and by 2.8 mm per metre on a 9.5 km moon. Every piece still stands on
  the terrain under its own footprint, by the ground height rule there.
- Today's `Position.Y` values don't carry over; the one-time conversion (§11) recomputes them.

**Pool.** A weighted list of entries, each with a `Weight` (default 1 for a structure, for a
pool see below). An entry is one of:
- **A reference** (`Ref`) to a structure or another pool.
- **An inline structure** (`Prefab` plus any structure setting, including its own slots). It
  defines the structure on the spot, so a prefab used in one pool is written once, not as a
  `Structure` line and again as an entry. It gets an id like any other structure (the prefab
  name unless `Id` is set) and can be referred to from elsewhere. Defining the same structure id
  twice in one mod, inline or standalone, is an error. Another mod's structure of the same id
  is a different structure (§4.1).

A pool can name a structure `Profile`, which applies to its inline entries unless they name
their own. A pool of twenty sheds then states "Building" once.

An optional `NothingWeight` gives an explicit chance of placing nothing.
That replaces dummy grids. The odds are exactly the weights, and repeating an entry is a
validation warning. An entry can carry its own `Conditions` (§4.3), so one pool can offer
different pieces on different planets. Entries whose conditions don't hold are taken out before
the pick. If that leaves an anchor's pool with no entry, the theme isn't eligible there.

An entry that names a pool and has no `Weight` weighs what that pool's entries weigh together,
at every level, plus its `NothingWeight`. Its pieces then come as often as if they stood in
the outer pool: beside a shed of weight 1, a pool of three cars of weight 1 weighs 3, so each
of the four comes one time in four. With `Weight="1"` the cars together come as often as the
shed. Only entries that can be drawn on the planet count, and no `NothingWeight` where a piece
must be given. What another mod adds to the inner pool raises its weight.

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
  - **Scatter:** a random position in a ring around the parent (`Distance`, a range such as `5-10`),
    snapped to terrain, with a random yaw unless `Yaw` is set or `FaceParent` is on. The
    distances are the open ground between the two pieces (see *Distances between pieces*
    below), so "5 to 10 m" means the same next to a small silo and a large hangar. A piece
    with a static grid stands upright by gravity at its own spot; a fully dynamic one lies on
    the slope there (*Ground height* above). A piece gets 8 tries, each with a new direction,
    distance and heading, and is left out when none of them fits.
  - **Pinned.** Place the child's pivot at the full `Offset` in its parent's
    piece frame. Write `Forward` and `Up` for any rotation, or use `Yaw` as
    shorthand for a clockwise turn around the parent's local Up. The
    angle ranges from −360 to 360 degrees. At 90° the child faces the
    parent's right. Omit rotation to follow both parent axes. A fixed
    pin follows the parent's orientation on slopes. It ignores terrain
    checks for its own footprint and the child's `GroundOffset`.
    Use it for pieces inside or on a structure, such as a car in a
    garage or a car on a highway deck. It places fully dynamic pieces only: a piece with a
    static grid would touch no terrain there, and the game doesn't keep such a grid static. A
    static piece next to a structure uses `OnGround`.
    - *Overlap:* it may overlap its parent and everything that parent may overlap, up the
      chain of pinned pieces: a box on a car in a hangar may overlap the car and the hangar.
      It may not overlap any other piece.
    - *Above each other:* two pinned pieces under the same piece that stands on the ground
      are compared as boxes in 3D, in that piece's frame, so pieces can be pinned on
      different floors of a building. Every other pair of pieces is compared on the map,
      by footprint.
  - **Pinned to ground:** a `Pinned` element with `OnGround="true"`. The piece stands at a fixed
    spot beside its parent, at the height of the terrain there. Use it for outdoor pieces next
    to a structure, such as a dumpster beside a service station, so they're neither buried nor
    floating when the parent stands on a slope.
    - *Where.* Measure `Offset` from the parent's pivot on the level map.
      Positive x is right and negative z is forward along its heading.
      The reader ignores height and allows `y` to be omitted.
    - *Height:* from the terrain under its footprint at that spot and the piece's
      `GroundOffset`, by the same rule as any other piece (*Ground height* above).
    - *Orientation:* by the ground at its own spot, not tilted with the parent: upright by
      gravity with a static grid, lying on the slope without. Its
      heading is the parent's heading turned by `Yaw` (degrees, default 0). `Forward` and `Up`
      aren't allowed here.
    - *Checks:* its own terrain limits (`MaxSlope`, `MaxHeightVariation`) and the ground checks
      of §5.3, exactly as for a scattered piece. There is one spot and no second try: a piece
      that fails is dropped, or blocks its parent if the slot is `Required` (below).
    - *Spacing:* not checked against its parent, which it may touch or overlap; the author
      chose the spot. Against every other piece of the cluster its footprint must not
      overlap, or it can't be placed. It keeps no `Spacing` from them (see `Spacing`).
  - **Line:** a row of pieces running in one direction, such as a fence, a road or a pipeline.
    - *The first piece* is the start of the line. It is placed either in a ring around the
      parent (`Distance`, as Scatter) or at a fixed `Offset` (x, y, z) in the parent's frame, of
      which the horizontal part is used and `y` may be left out (as Pinned to ground). Its yaw
      is random unless `Yaw` is set or `FaceParent` is on.
    - *`Direction`* is a horizontal angle in degrees in the first piece's frame, clockwise
      from its forward when seen from above. The default 0 is forward, 90 is to its right. A
      fence panel built lengthwise along its side axis uses 90.
    - *`Gap`* is the distance between one piece's footprint and the next along the line, as a
      number or a range. The default 0 makes the pieces touch. Because it is measured between
      footprints, pieces of different lengths from one pool still line up.
    - *How many:* the slot's `Count`, which is the number of pieces in the line. A piece that
      is left out, by a failed check or by the pool rolling "nothing", still counts, so a
      line over bad ground doesn't stretch further to make up for it.
    - *If the first piece can't be placed,* it depends on where the line starts. In a ring it
      gets 8 tries, as a scattered piece does, and without a spot for it there is no line. At
      an `Offset` there is one spot, and the line goes on without it: the later pieces are
      tried at the places, and with the heading, that they would have with the first one there.
      None is moved closer, searched for or added. A hole where a later piece meets
      something placed earlier is accepted.
    - *`Required`* on a line slot is met by one piece of the line that stands, whichever it is.
      For a line in a ring that is always the first. Gaps never block anything.
    - Every piece is rolled from the slot's pool on its own, keeps the first piece's yaw, and
      gets its height from the terrain under it by the ground height rule (above). The line is
      straight on the map and follows the ground up and down.
    - A piece that fails its terrain or spacing check is left out and the line continues from
      where that piece would have ended, which leaves a gap of its length. Each further
      piece has one spot and no second try.
    - Two pieces of one line keep no `Spacing` from each other but must not overlap.
      Standing level they can't; a piece without a static grid lies on its own ground and
      can lean into its neighbour, and is then left out.
    - `NothingWeight` in the pool leaves gaps on purpose. A "nothing" roll leaves a gap as
      long as the last real piece before it, plus the `Gap` as usual. Several in a row each
      leave that length. The first piece of a line is never "nothing": it is
      rolled among the pool's real entries only, on an anchor and on any other slot, because
      the rest of the line takes its heading from it.
    - The line's pieces can have slots of their own, like any structure. They are placed
      once the whole line stands, piece by piece in the line's order, so that a panel's
      own pieces don't take the next panel's place. A later piece whose required slot
      fails is taken out of the line again and leaves a hole, and so is the first piece of
      a line at an `Offset`. If it is the first piece of one in a ring, the whole line goes.
- *`Yaw` means the same in every placement:* an angle in degrees from the parent's heading
  (with `FaceParent` from the direction towards the parent, below),
  clockwise seen from above (the same sense as a line's `Direction`). `Yaw="0"` faces the way
  the parent does, so sheds can stand parallel to a farm house and a fence can run along its
  wall. Where a placement says "random unless `Yaw` is set", leaving it out gives a random
  heading.
- *Several yaws:* `Yaw` on Scatter and both forms of Pinned takes one or more numbers with
  spaces between them, such as `Yaw="0 180"`. Each piece draws one when the cluster is rolled,
  after its pose and before its own slots, all as likely; a number written twice counts twice.
  It keeps the one it drew for all of its tries. With one number nothing is drawn. A line takes
  one number, as its pieces share the first one's heading.
- *`FaceParent`* (Scatter, and a line's first piece) turns the piece so that its forward points
  at the parent: in a ring at the point on the parent's middle line its spot was found
  from, at an `Offset` at the parent's pivot. *With a `Yaw` as well,* the piece is turned by
  that angle from there, clockwise seen from above: `Yaw="180"` puts its back to the parent,
  `Yaw="90"` has the parent on its left, so a wall built along its piece's forward lies
  across the view from the parent. `Yaw` then counts from the direction towards the parent
  instead of from the parent's heading. A line's first piece at an `Offset` of 0 stands on
  its parent's pivot and has no way to face: it looks as its parent does, turned by its
  `Yaw` if it has one.
- *The anchor has no parent,* so it has no `Yaw`: its heading is always random.
- *Axes* are the game's own: in a piece frame, right is +X, up is +Y and forward is -Z. An
  `Offset` of `x="14"` is 14 m to the parent's right, and `z="-3"` is 3 m in front of its
  pivot.
- *Offsets and rotations use the game's own format,* the one prefab and blueprint files use for
  a grid's position and orientation: `<Offset x="0" y="3" z="5" />`, and for a rotation the two
  direction vectors `<Forward x="…" y="…" z="…" />` and `<Up x="…" y="…" z="…" />`. They load
  straight into the game's vector types, and the **measure** command (§9) prints them in this
  form. The same goes for `Pivot`, `Up` and `Forward` on a structure. Plain angles (`Yaw`,
  `Direction`) stay attributes in degrees.
- *Distances between pieces* are measured between their footprints, not between their
  pivots. Each footprint is a rectangle on the ground, turned by the piece's heading, and the
  distance is the gap between the two rectangles: the shortest way from an edge of one to an
  edge of the other. Height is ignored, so a 5 m gap is about 5.2 m along the ground of a
  15° slope. This holds for a Scatter ring, for the ring that
  places a line's first piece, and for `Spacing`. A long piece such as a bridge then has
  "5 m away" mean 5 m from its side, all along it. To pick a spot the engine takes a random
  point on the parent's middle line (the line through the footprint's centre along its
  longer side, as long as the longer side minus the shorter; a single point for a square),
  a direction from there and a gap within the range, and moves the child outward along that
  direction until the gap is reached. Pieces then spread evenly along a long parent instead
  of crowding around its middle.
- *Touching is not overlapping.* Two footprints overlap when they share more than 1 mm of
  depth, and a gap may be 1 mm under what is asked.
- *Two pieces that lie on the slope are compared as they lie.* A piece without a static grid
  leans with the ground, and seen from above its outline is wider than when level: two cars
  parked side by side, touching, would overlap on the map on any slope. So between two such
  pieces that both stand on the terrain, overlap is judged in 3D, between their boxes as
  they lie, shrunk by half a millimetre. As soon as one of the two has a static grid, the
  footprints seen from above count, as everywhere else. `Spacing` is always measured on
  the map.
- `Spacing`: minimum distance from other pieces of the same cluster. The default (0) keeps
  footprints from overlapping and lets them touch.
  - *Between two pieces the larger of their two slots' values counts,* whichever was placed
    first, also between a piece and its parent. In a Scatter ring the gap is therefore
    rolled from the part of `Distance` the spacing leaves: a `Distance` of `5-10` under a
    spacing of 8 gives 8 to 10 m. Where the spacing is over the largest `Distance` the
    piece can never be placed, and is left out without a try.
  - *A piece put at a fixed spot stands where the author said:* a pinned piece, on the ground
    or not, and a line's first piece placed by `Offset`. It is not checked against its own
    parent at all, and against other pieces it only must not overlap them, whatever their
    `Spacing` or its own. Pieces placed after it do keep the larger `Spacing` from it; an
    author who wants no room kept around a pinned piece writes `Spacing="0"` on its slot.
  - *A line started by `Offset`* may run as close to its parent as the author put it: its
    later pieces keep no `Spacing` from the line's parent, but may not overlap it. Against
    everything else they keep the normal `Spacing`.
  - *The pieces of one line* don't apply it to each other.
  - *Slots are placed in the order written,* so what is written first has the first choice
    of ground. An author who wants the other pieces to stay away from a fence writes the
    fence's slot first, with a `Spacing`.
- `Poses`: whether each piece draws one of its structure's poses. Default true. With `false`
  the slot takes every piece as built, such as a garage with no room for a car on its side.
  It holds for the pieces of the slot, not for slots these pieces have themselves. On an
  anchor it keeps the points on it where the theme's pinned slots expect them.
- `Required`: if true and the slot can't be placed, the piece that owns the slot can't stand
  where it was put. Default false: the slot is quietly dropped.
  - *What happens then is the parent's matter.* The parent is taken back with everything
    already placed under it, and its spot counts as a failed spot: a scattered parent tries
    its next one (a line's first piece does not: see *Line*). If it finds none, an optional parent is dropped and the cluster goes on; a
    parent that is itself required blocks its own parent in turn. Only a required slot of
    the theme or of the anchor rejects the candidate site.
  - "Can't be placed" means no spot was found for it. With a `Count` above 1 the slot is
    satisfied once one piece is placed.
  - A slot that isn't used at all, because its `Chance` failed, its conditions don't hold or
    its pool rolled "nothing", is not a failure. That is the content's own choice.
  - Once a required slot has failed, the owner's later slots are not tried.
  - Required Scatter slots inside each other multiply their tries (8 × 8 spots for two
    levels), so content that deep costs planning time (§10).
- `Conditions`: optional (§4.3). The slot is skipped where they don't hold.

**Theme.** One kind of cluster, such as "Farm", "Industrial yard" or "Rail line".
- `Weight`: relative chance among eligible themes. Default 1.
- `Anchor`: a slot (usually a pool) for the central piece. It is always required and can't
  resolve to "nothing". It has no parent, so it takes no placement, with one exception: a
  **Line**. The anchor is then the line's first piece, at the chosen site, and the rest of the
  line runs from it. A "Rail line" theme is an anchor with a line of track pieces.
  - A line always runs one way from its first piece, on an anchor as on any slot. The cluster
    centre, the signal and the theme's other slots are therefore at the start of the line, and
    the cluster radius covers the whole line length from there. That's accepted.
  - Only the first piece must exist. The other pieces are rolled with the
    pool's `NothingWeight`, so an anchor line can have gaps like any other.
- `Slots`: the cluster's other slots, relative to the anchor.
- `Conditions`: where the theme may appear (§4.3). Usually set once in the mod defaults.
- `Owner`: faction tag for every grid in the cluster, `SCRAP` for Scrapyard. Usually set once in
  the mod defaults. A theme needs one, its own or the default; without it the theme is an
  error and is not used.
- `Loot`: the loot rule set for this cluster's structures, unless a structure names its own.
  Usually set once in the mod defaults.
- `Signal` (§8a) controls whether the theme allows a signal and how it looks.
  The same three optional attributes are available under the mod's `Defaults`.
  A theme can override just one and inherit the others.

```xml
<Signal Enabled="true" Label="Salvage" Colour="#FFC341" />
```

These are the built-in values. Each field takes the first valid value from the
theme, then its defining mod's defaults, then the built-in value. An absent
element or `<Signal />` inherits all three. The anchor's mod has no say in this.
The world's signal switch must also be on. It defaults to off.

| Attribute | Accepted value |
| --- | --- |
| `Enabled` | Exactly `true` or `false`. A disabled signal leaves the theme available for spawning. |
| `Label` | One nonblank line, at most 64 UTF-8 bytes after trimming. Internal spaces and case are preserved. |
| `Colour` | `#` followed by six hexadecimal digits for red, green and blue, in either case. |

A bad field gives a warning and inherits individually. For example, an invalid
colour leaves the label in place. Two `Signal` elements under one parent are
ambiguous, so all three fields inherit with a warning. A theme extension can
only add slots. Writing `Signal` there rejects the extension (§4.1).

**Processing rule set.** A named list of prefab processing rules (§6.2), such as
`StripLegacyHelpers`. Structures, profiles and the mod defaults refer to it by id with
`Processing`.
- `<RemoveBlocks>` removes blocks and `<ClearInventories>` empties inventories. Both pick
  their blocks with `Name` (the block's custom name), `Type` and `Subtype`. Each is
  compared exactly, case included; there is no wildcard and no "contains". A rule with
  several of them picks only blocks that match all it names.
- `<RemoveBlocks>` needs at least one of the three. `<ClearInventories />` without any
  empties every inventory of the piece; one whose attributes are all written empty is an
  error.

**Loot rule set.** Maps block types to vanilla container type definitions.
- Each rule lists block definition ids (type and subtype), a container type id, and how many
  matching blocks get filled: a `Count` (a number or a range) or a `Fraction`.
- The amount applies **per structure**: the matching blocks are counted across all grids of one
  spawned structure, and that many of them are picked at random. If the structure has fewer
  matching blocks than the roll, all of them are filled.
- How much ends up in each filled block is decided by the container type, not by the rule.
- **Which loot applies** to a spawned structure, first match wins: the structure's own `Loot`,
  its profile's, then the `Loot` of the theme it was spawned in (the theme's own value, or the
  defaults of the theme's mod). A structure that
  says what it holds keeps that in every theme (a car has car loot anywhere); everything else
  takes the theme's. The first match is used alone; rule sets are never combined. "The theme's" means
  the theme's final value, from the theme or its own mod's defaults. The structure's mod
  defaults play no part, so a structure from an add-on mod gets the loot of the theme it
  stands in. A structure spawned alone (§9) has no theme: there the last step is the
  `Loot` of the defaults of the anchor's mod, also for a piece its slots bring from
  another mod.
- With `Fraction`, the number of blocks is rounded to the nearest whole number (a half
  goes up: 0.7 of five blocks is four), and a fraction above 0 fills at least one block
  where the structure has any.
- A `Block` without `Subtype` matches every subtype of that type.
- A block is filled at most once. Rules are applied in the order written, and a later rule
  picks only among blocks no earlier rule has filled: its `Fraction` is a share of those
  that are left.
- A rule whose roll picks no block fills nothing and drops no datapads.
- Loot is applied after spawning, the same way the game fills its own containers (§7). The
  container tables themselves stay vanilla `ContainerTypeDefinition` files in the content mod.
- **Loot adds; it takes nothing out.** A block keeps what the prefab has in it, and the
  fill comes on top: of each kind the container type draws, the game adds what is missing
  to the drawn amount, so a block that already holds that much of it gets none. A
  container that should hold loot only is emptied by a `<ClearInventories>` rule in the
  structure's processing (§6.2).
- Only a block's first inventory is filled. For a refinery or an assembler that is the
  input, which takes little of most loot.
- A rule can also drop **datapads** with a story text into the blocks it fills (see *Datapad
  set* below):
  - `From`: the datapad set to draw from.
  - `Chance`: chance, per structure, that the rule adds datapads at all. Default 1.
  - `Count`: how many datapads, a number or a range. Default 1. Each goes into a different
    block among those the rule just filled, so a datapad always lies alongside loot. If the
    rule filled fewer blocks than that, the rest are left out.
  - A datapad goes only into a block the fill added something to. One that finds no room
    there is left out; it is not given to another block, and its entry counts as used.

**Datapad set.** A named list of texts for datapads, written in a content file.
- Each entry has a `Title` (the datapad's name in the inventory) and a body text. An optional
  `Weight` (default 1) makes an entry more or less common.
- The body is written as plain text in the XML. The engine removes the indentation of each line
  and the empty lines at the start and end, and keeps the blank lines between paragraphs.
  The text has to be in one piece: a comment or a CDATA section in the middle of it is an
  error for that entry, because the game's reader would keep only the part after it.
- Entries are picked at random by weight. Within one cluster no entry is used twice. When
  every entry of a set that can be picked is used, that set gives no more datapads in that
  cluster.
- The datapad is the game's own datapad item, so players read, carry and trade it as usual.
- Later, an entry can also carry a **lead** to another site (§14): a few extra attributes and a
  `{GPS}` placeholder in the text. The first version doesn't build this, but it reserves
  `{…}` placeholders: it knows none yet, so any placeholder in a text, `{GPS}` included, is a
  validation error, so stories
  written now stay valid when leads arrive. A literal brace is written doubled (`{{`). Both
  rules hold for the title too.
- Validation: a rule naming a set that doesn't exist is an error. An entry is left out, each
  with an error of its own, when:
  - its title or body is empty;
  - its title is over 250 UTF-16 units, which is all the game keeps;
  - its body, as the player reads it, is over 999 UTF-16 units: the game keeps 1000, but
    its datapad screen cuts the last one off when a player opens the datapad and saves it;
  - title and body together are over 900 bytes of UTF-8 (an ASCII letter is one byte, `ä`
    two, `界` three): the game sends a new datapad to a client in one network packet, and
    a larger one may never arrive and would hold back that inventory's later changes for
    that client. Today this limit is reached before the body's; the body's stays for the
    day this one is raised;
  - title or body holds a character outside the Basic Multilingual Plane, such as an
    emoji: the game can't send it to a client safely, and a world loaded from its XML
    sector file loses it.

**Shared values: mod defaults and profiles.** Today's content repeats the same values many
times. All 208 prefabs need the same processing rule, every theme has the same owner and loot,
all buildings share one set of terrain limits, and the "vehicle next to the anchor" ring (5–10 m)
appears in 7 spawners. Those values are written once:
- **Mod defaults:** a `Defaults` element in the manifest. It holds values for the whole mod:
  `Owner`, `Loot`, `Conditions`, `Processing`, `Signal`, the structure values `GroundOffset`,
  `MaxSlope` and `MaxHeightVariation`, and `Spacing` for slots. Other slot values (`Count`,
  `Chance`, `Required`, a placement) have no mod default; a slot profile sets those.
  The three `Signal` attributes apply only to themes. A standalone structure
  stays silent, including when repeated.
- **Profiles:** named sets of values. A *structure profile* (for example "Building": terrain
  limits) or a *slot profile* (for example "NearAnchor": scatter 5–10 m). An item names
  at most one profile with `Profile="…"`. A slot profile holds its placement the same way a slot
  does (a `Scatter`, `Pinned` or `Line` element), so new placement modes need no profile changes.
- **Which value wins:** the item's own value, then its profile (for an inline pool entry
  without one, the pool's), then the mod defaults, then the engine's built-in default. `Loot`
  is the exception: after the structure's profile comes the theme, not the structure's mod
  defaults (see *Which loot applies*). Profiles don't inherit from other profiles, so there's never more
  than one place to look.
- **List values replace, they don't add.** `Processing`, `Conditions` and `Loot` set on an item
  replace what the profile or the defaults say. An explicit empty value (for example
  `Processing=""`) means "none for this item".
- Defaults apply only within the mod that defines them. A profile can be used by another mod,
  named with its mod's `Id` in front like any other reference (§4.1), for example
  `Scrapyard/Building`. It gives the values written in the profile, with the set names in it
  meaning its own mod's sets, and nothing of that mod's defaults: what the profile leaves open
  comes from the defaults of the mod that uses it.
- A wrong set name in a profile or in `<Defaults>` is reported where it is written, whether or
  not anything takes the value from there.
- An admin command shows an item's final values and where each came from (§9).

**Scope of content defaults.** Profiles, `Defaults` and individual
definitions configure content. All engine-wide settings belong to
the world admin (§9). A manifest `Settings` block is unsupported
and cannot change a world value or its default.

**Ranges are inclusive.** Wherever a value takes a range, both ends can come up: `Count="3-4"`
gives 3 or 4, and a loot `Count="0-8"` fills anything from no block to 8 blocks. This holds for
every range in the schema (counts, distances, gaps).

**Schema rule.** The schema is fixed before any content is written. The loader also reports
attribute and element names it doesn't know, so a typo such as `Wieght="5"` is an error instead of
a silently ignored value. Inside a recognised `Signal`, unknown attributes,
child elements and unexpected text give warnings and leave valid fields intact.
Malformed XML still fails at file read.

The loader builds its name index from the content schema on first use.
Each routine scalar has a [typed field](../mods/ScrapyardCore/Data/Scripts/Scrapyard/Engine/Content/Schema/Fields.cs)
shared by its reader and the editor catalogue. It defines the name,
conversion, expected input, omission and response to invalid input.
A profile candidate stays unset on omission so explicit zero, false
and empty overrides survive resolution. The enclosing definition
decides whether it can survive an error. For example, an invalid boolean on a signal
warns and inherits, while the same input on ForceStatic rejects the
structure. Resolve profiles before checking placement rules.

**Editor grammar.** The core and sample mod each include an identical
[`Scrapyard.xsd`](../mods/ScrapyardExample/Scrapyard/Scrapyard.xsd).
The [editor guide](Content-XML.md) covers both roots, schema association,
examples and regeneration. Generate XSD 1.0 offline from the same
context descriptions and tested examples used for reference documentation.
Keep arbitrary child order and allow inherited fields to remain absent.
The loader checks resolved combinations, references, limits and game data.
It never reads the XSD. World settings use a separate catalogue.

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

Conditions on pool entries and slots are checked when the content is rolled, before a site
exists (§5.2), so they can only be first-stage conditions. A site-stage condition there is a
validation error; on a theme it is allowed.

The first version's conditions all belong to the first stage. The second stage is meant for
later conditions: altitude band, distance from a world point, biome or surface material, time
since world start, player count, and similar, each a new typed condition class. As built, a
set of conditions is asked of a planet alone: by the director when it picks a theme (§5.2
step 1), and by the roll of the content for the theme, its slots and its pool entries. The
triggering player is not part of the question. The second stage is not built: a site-stage
condition would be asked per candidate site as a site check (§5.2 step 4), which is given
the theme and the candidate.

### 4.4 Example (illustrative)

```xml
<!-- Scrapyard/Manifest.xml -->
<ScrapyardManifest SchemaVersion="1" Id="Scrapyard">
  <File>Scrapyard/Structures.xml</File>
  <File>Scrapyard/Themes.xml</File>
  <File>Scrapyard/Loot.xml</File>
  <File>Scrapyard/Stories.xml</File>

  <!-- Set once for the whole mod -->
  <Defaults Owner="SCRAP" Loot="BasicLoot" Processing="StripLegacyHelpers">
    <Conditions><Atmosphere>Required</Atmosphere></Conditions>
  </Defaults>

  <!-- Blocks that only exist for the old spawner -->
  <ProcessingRules Id="StripLegacyHelpers">
    <RemoveBlocks Name="DeleteThisBlock" />
    <RemoveBlocks Type="RemoteControl" />
  </ProcessingRules>

  <StructureProfile Id="Building" MaxSlope="8" MaxHeightVariation="2" />
  <StructureProfile Id="Vehicle"  MaxSlope="15" />
  <SlotProfile Id="NearAnchor"><Scatter Distance="5-10" /></SlotProfile>
</ScrapyardManifest>

<!-- Scrapyard/Structures.xml -->
<ScrapyardContent>
  <Structure Prefab="(NPC-SY) Hangar #01" Profile="Building">
    <!-- A car inside, turned a quarter to the right. Numbers pasted from the measure command -->
    <Slot Ref="GarageCars">
      <Pinned>
        <Offset x="0" y="3" z="5" />
        <Forward x="1" y="0" z="0" />
        <Up x="0" y="1" z="0" />
      </Pinned>
    </Slot>
    <!-- A dumpster outside the side wall, standing on the terrain there -->
    <Slot Ref="Dumpsters" Chance="0.5">
      <Pinned OnGround="true" Yaw="90"><Offset x="14" z="-3" /></Pinned>
    </Slot>
  </Structure>

  <!-- A farm house with a fence: a line of 15-20 panels, starting 12 m to its side -->
  <Structure Prefab="(NPC-SY) Farm House #01" Profile="Building">
    <Slot Ref="FencePanels" Count="15-20" Chance="0.5">
      <Line Yaw="0" Direction="90"><Offset x="12" z="0" /></Line>
    </Slot>
  </Structure>

  <!-- Inline structures: each prefab is written once, in its pool -->
  <Pool Id="FarmAnchors" Profile="Building">
    <Entry Prefab="(NPC-SY) Silo #01" GroundOffset="-1.5" />
    <Entry Prefab="(NPC-SY) Water Tower #01" />
    <Entry Ref="(NPC-SY) Hangar #01" />
    <Entry Ref="(NPC-SY) Farm House #01" />
  </Pool>
  <Pool Id="FencePanels" Profile="Building" NothingWeight="1">
    <!-- The panels are built along their forward: turned a quarter, they run along the line -->
    <Entry Prefab="(NPC-SY) Fence #01" Weight="4" Yaw="90" />
    <Entry Prefab="(NPC-SY) Fence Broken #01" Yaw="90" />
  </Pool>
  <Pool Id="Sheds" Profile="Building" NothingWeight="10">
    <Entry Prefab="(NPC-SY) Shed Long #01" Weight="2" />
    <!-- … -->
  </Pool>
  <Pool Id="GarageCars" Profile="Vehicle">
    <Entry Prefab="(NPC-SY) Car #04" />
    <!-- … -->
  </Pool>
  <Pool Id="Dumpsters">
    <Entry Prefab="(NPC-SY) Dumpster #01" />
    <!-- … -->
  </Pool>
</ScrapyardContent>

<!-- Scrapyard/Themes.xml -->
<ScrapyardContent>
  <Theme Id="Farm">
    <Anchor Ref="FarmAnchors" />
    <Slot Ref="Sheds"><Scatter Distance="35-40" /></Slot>
    <Slot Ref="GarageCars" Profile="NearAnchor" Chance="0.3" />
    <!-- Two short runs of fence somewhere around the farm, each across the view from it -->
    <Slot Ref="FencePanels" Count="4-6"><Line Distance="25-60" Direction="90" FaceParent="true" /></Slot>
    <Slot Ref="FencePanels" Count="4-6"><Line Distance="25-60" Direction="90" FaceParent="true" /></Slot>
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

The director runs on the server, once every `RunIntervalTicks` of the engine's clock (§5.4),
and evaluates at most `PlayersPerRun` players in a run. A player is evaluated every
`EvaluationIntervalTicks`. Startup follows `Director.Enabled` (default on). An admin can switch it
off and on during play (§9). It is not started in a session whose saved cluster table could not be read (§8):
what it placed would be checked against clusters it does not know.

**Director settings.** The server takes these defaults from `DirectorSettings` and applies
world overrides on load (§9). A tick is 1/60 s at full simulation speed.

| Setting | Default | What it is |
|---|---|---|
| `RunIntervalTicks` | 60 (1 s) | From one run of the director to the next. |
| `PlayersPerRun` | 4 | Players evaluated in one run at most. |
| `EvaluationIntervalTicks` | 900 (15 s) | From one evaluation of a player to their next. |
| `TravelDistanceTrigger` | 6000 m | How far along the surface a player travels from their travel point before an attempt is made. MES's default. |
| `SpawnChancePerTrigger` | 0.6 | The chance that a player who has travelled far enough gets an attempt. |
| `RetryDelayTicks` | 3600 (1 min) | How long a player waits after an attempt that failed. |
| `SpawnCooldownTicks` | 7200 (2 min) | How long a player gets no new attempt after a cluster of theirs landed. 0 or below: none. |
| `AreaRadius` | 15000 m | The radius around a player within which clusters count for the area's limit. |
| `MaxClustersPerArea` | 10 | The count at which no new cluster is placed for the player. |
| `MaxSpawnsInFlight` | 1 | Placement jobs of the director at once, over all players. |
| `MinSpawnDistance` | 2500 m | From the player to the nearest point of a cluster's circle, at least (§5.2). |
| `MaxSpawnDistance` | 10000 m | From the player to a cluster's centre, at most (§5.2). |
| `MinPlayerDistance` | 2500 m | From any player to a cluster's circle, at least. |
| `MinGridClearance` | 300 m | From any grid to a cluster's circle, at least. |
| `MaxCandidatesPerJob` | 96 | Candidate sites one job tries before it fails. |
| `CandidatesPerTick` | 4 | Candidates a job may see refused in one tick without planning them. |
| `PlansPerJob` | 4 | Sites with a plan that one job compares while pieces of the cluster find no room (§5.2). 1: the first site with a plan. |
| `TravelSeen` | 50 m | How far a player moves level for the way they went to become their direction of travel. |
| `HeadingLifeTicks` | 7200 (2 min) | How long a direction of travel is kept after it was last set. 0 or below: only in the evaluation that set it. |

The area limit and the two distances near 2.5 km are MES's values for planetary
installations (10 per 15 km). All are first values, to be tuned in game. Two things are
checked when the director starts, and each logs a warning: `AreaRadius` must be at least
`MaxSpawnDistance`, or a cluster placed at the far side of the ring isn't counted for the
player it was placed for; and `HeadingLifeTicks`, when above 0, must be more than the ticks
between two evaluations of a player, or no direction of travel is ever set.
`MinPlayerDistance` and `MinGridClearance` are read when the director is made; the other
values are read where they are used.

**The record of a player.** The director keeps one record for every player it has seen, by
the **identity id** the game gives the player in this world. It holds:
- the travel point and the planet it is on;
- whether the first attempt has been used, and whether an attempt is open;
- when the next evaluation is due, and the ticks before which no attempt is made: after a
  failed attempt (the retry delay) and after a landing (the cooldown);
- the direction of travel, with where and when it was last set;
- since when the player waits for a placement slot, and the number of their last job;
- how the last attempt ended, in words for the status (§9).

**The records are of the session.** They are in memory only, apart from the cluster table,
and nothing of them is saved (§8). Within a session a record is never dropped: relogging and
respawning change nothing while the identity stays the same (a world with permanent death
gives a new one at a respawn), so a relog is no free attempt. After a restart of the server,
or a reload of the world, every player is new again: no travel point, no cooldown, no retry
delay, no open attempt, and a first attempt without the chance roll. A cluster for each
player at a restart is wanted, it makes the world feel more alive.

**An evaluation** goes through these steps and ends at the first that doesn't hold.

1. **Eligibility.** The player is alive (in a character, also in a seat), within the
   gravity of a planet the director knows, and not in a safe zone. Of several planets whose
   gravity reaches the player, theirs is the one whose average radius they are nearest to.
2. **The way is noted:** where the player is, and from it the direction of travel (below).
   This is done for every eligible player, also one who gets no attempt for the reasons of
   step 3.
3. **Nothing to wait for.** The player has no placement job in flight, the retry delay after
   a failed attempt has passed, and so has the cooldown after a landing.
4. **Travelled far enough, or an attempt is open.** The player is at least
   `TravelDistanceTrigger` away from their *travel point*, measured along the surface: the
   angle between the two places as seen from the planet's centre, times its average radius,
   so height doesn't count. This is MES's rule. A player who stays in one place, or potters
   around a base, generates no spawns. A player with no travel point yet, or with one on
   another planet, has travelled far enough. An open attempt (below) needs no travel.
5. **Per-area limit** (modelled on MES `MaxShipsPerArea` / `AreaSize`). Count the clusters
   whose centre is within `AreaRadius`, straight through space, of **the ground below the
   player**, so one who flies high is counted where they would be on foot. If the count is
   at or above `MaxClustersPerArea`, the attempt has failed for now (below). What counts,
   whoever placed it, a cluster spawned by an admin's command (§9) like any other:
   - **Live clusters**, from the cluster table (§8). A cluster counts once, however many grids it
     has. It counts if at least one of its grids still counts.
   - A grid stops counting once **any** of its blocks is owned by a player, whether that's most
     of the grid or a single block. This is re-checked whenever the grid's block ownership
     changes, in the engine's next tick. The check is live while the cluster is alive: if the
     player-owned blocks are ground off again, the grid counts again, as long as another
     block with an owner is left. Once the cluster has ended (§5.4) that is final; it
     doesn't come back.
   - A grid also stops counting, for good, once it **had an owner and has none left**: its
     ownable blocks were ground off or destroyed, or grinding or damage brought them below the
     point where a block loses its owner. Such a hulk would otherwise hold its cluster's place
     until somebody repairs and claims it. A block welded back later does not make the grid
     count again. A grid not yet seen with an owner in this session is left alone, as in a
     world loaded with its ownership reset.
   - **Grids with no ownable blocks** (fences, ballast, road pieces) are ignored in a cluster
     that also has grids with ownable blocks. They can never be claimed, so they would
     otherwise keep a fully claimed cluster counting.
   - **A cluster made only of such grids** (a rail line, a run of fence) counts as one cluster
     for as long as any of its grids is still tracked, however many pieces it has. It can't be
     claimed away: it ends only when its grids are removed or have split (§8). It keeps its
     signal like any other cluster (§8a). Which kind a cluster is, is decided once, as it
     spawns, by the grids that came: a farm whose buildings are later removed doesn't start
     counting again because its fences are left.
   - Grids that are deleted or merged into another grid drop out on their own, and grids that
     split stop being tracked for good (§8). A grid towed away while still NPC-owned keeps its
     cluster counting, at the cluster's original centre.
   - **Ended-cluster records** (§5.4), so an area that was just cleaned up or claimed doesn't
     refill at once.
   - **The director's placements in flight** that the table doesn't have yet. A job counts
     as one cluster around the ground below its player, as it was at the evaluation that
     started it, until it has picked a site, and at the reserved site from then on (§5.2).
     Two players close together can't both slip in under the limit.
6. **A free slot.** If `MaxSpawnsInFlight` jobs of the director are in flight already, the
   player **waits for a slot** (below). A job is in flight from the evaluation that makes it
   until its spawn has ended, with all its pieces in the world or failed; loot filling
   afterwards doesn't count. Jobs of admin commands (§9) don't count here: they are rare.
7. **Chance roll.** Roll `SpawnChancePerTrigger`, so clusters don't appear like clockwork. It is
   rolled once per trigger distance travelled, not once per evaluation: a roll that says
   "nothing this time" moves the travel point. A player's first attempt in a session skips
   the roll, and so does an attempt that is open already.
8. **A placement job** is made for this player's position and direction of travel (§5.2),
   with a seed of its own. It is stepped from the next tick on.

**When the travel point moves.** Only when the attempt had a real outcome:
- **A cluster landed** for this player: its anchor is in the world. The point moves to where
  the player is then, when they are alive on the job's planet, or else to the last place on
  that planet the director knows of them: a player who has died, left or gone elsewhere
  meanwhile is not asked for a position that means nothing.
- **The chance roll said "nothing this time".** That is a decision, not a failure. The
  point moves to where the player is.

**Where the travel point starts.**
- **A player's first check in a session passes at once.** A player with no travel point yet is
  treated as having travelled far enough the first time they are otherwise eligible, which in
  practice is when they first stand on a planet. That attempt also skips the chance roll, so a
  new player gets a first cluster to head for as soon as the area has room, a theme is
  eligible and a site can be found.
- **Arriving on another planet counts as passed.** Distance along the surface means nothing
  between two planets, so a travel point on a different planet than the player is treated as
  far enough away. The chance roll applies as usual.

**An attempt stays open until it has an outcome.** Once a player has passed the travel check
and the chance roll, that attempt is theirs until a cluster lands: it is carried along
wherever they go, also back inside the trigger distance or on to another planet, and
retries don't roll the chance again. The free first attempt works the same way and is used
up only when a cluster actually lands.

**A failed attempt.** The point stays where it is, the attempt stays as it was (open, if
the chance was rolled for it; an area that is full is found before the roll, so the roll
is still to come then), and no further
attempt is made for the player until `RetryDelayTicks` have passed. These are failed
attempts: the per-area limit was reached; no theme's conditions hold on this planet; the
theme's owner faction doesn't exist; no site was found (§5.2 step 5); the site was no longer
free at the last check (§5.2 step 6); the cluster's anchor did not come into the world. By
the next attempt the player has usually moved on, so the candidates are different ground. A
player in terrain where nothing can be placed therefore costs one placement job per
`RetryDelayTicks`, not one per evaluation, and doesn't lose the distance they travelled.
The player is still evaluated meanwhile and their way noted; only the attempt is kept back.

**Waiting for a slot.** A busy slot is no failed attempt and sets no retry delay: the player
waits, and the slots go to the players in turn. At a run that finds a slot free, the
connected players who wait come before all others, whatever their evaluation tick: the one
who has waited longest first, of equal waits the one whose last job is the earlier (one who
has had none yet first), then the one the director saw first. A wait ends at an evaluation
of theirs that ends anywhere but at a busy slot, when the player is no longer connected,
and when the director is switched off. So sixteen players on one slot each get a job in
turn, and not one of them every job.

**The cooldown.** When a cluster of theirs lands, a player gets no new attempt for
`SpawnCooldownTicks`. Their way is noted and their travel counted meanwhile, and they don't
wait for a slot.

**The direction of travel.** At every evaluation that reaches step 2 the player's place is
noted. The level part of the way from where the direction was last set becomes the new
direction once it is at least `TravelSeen` metres, so slow travel adds up over several
evaluations: a player on foot gets a direction too. A direction is kept, made level again
at the player's place at each note, until `HeadingLifeTicks` after it was last set; a
player who has not gone `TravelSeen` metres in that time has none, and their candidates are
spread evenly (§5.2). A change of planet clears it, and so does a gap of
`HeadingLifeTicks` or more between two notes, which starts the way anew: whatever the
player did in between, such as dying and coming back far away, is no way travelled.

**Switched off** (§9), the director evaluates no player and starts no job; only a landing
still reads the players, for the place of the one it lands for. In the moment it
is switched off, the landings that are due are applied; every job that has not begun to
spawn is cancelled, with its attempt left open and without a retry delay; a job that
spawns finishes and lands as usual; every wait for a slot ends. Travel points, retry delays
and cooldowns stay as they are. Switched on again, it evaluates nobody at once: each player
comes at their next run. Nothing of this is saved, so after a restart the director is on.

**Errors.** Whatever throws in the game's answers, in one player's evaluation or in one
job is logged and the rest goes on. The director's own error lines are held back by the
kind of place they come from (reading the players, evaluating a player, stepping a job, and
so on): a line of a kind is written again only 3600 ticks (a minute) after the last of that
kind, and says how many were held back meanwhile.

Several players close together share the same area count. Each has their own travel point, so
a group travelling together gets one attempt each, until the area is full. There is no global grid cap; the per-area limit is the only bound.

**Signal discovery** (§8a) runs independently of spawn eligibility and
the director. The server checks every connected human with a live
character every 120 simulation ticks while the table has live clusters.

**Alternative for later: rolling per terrain cell.** The planet surface would be divided into
cells of a few km. When a cell first comes within a player's spawn ring, it's rolled once (a theme
or nothing) and the time is recorded. It isn't rolled again until that record expires.
- **Gains:** a player moving around one small area can't refill it each time the ended-cluster
  memory expires, odds mean exactly what the content says, and relogging can't reroll.
- **Not chosen for the first version:** the chance roll plus the per-area limit matches the
  proven MES behaviour.
- **What it would replace:** the director loop's steps 5 and 7.

### 5.2 Choosing a site

**One seed per job.** Every placement job has a seed. The server keeps one master generator
for the session and takes each job's seed from it; the chance rolls (§5.1) are drawn from it
too, and nothing else. It starts anew in every session. A live cluster
record (§8) keeps the theme or structure, seed and full-precision site
for `/sy repeat` (§9). When the cluster ends, its record of the
occupied area keeps no seed (§5.4). Save the original inputs to
reproduce the plan later. The rotating world log can also contain
them if debug logging was enabled at spawn. A job's
generators are never shared with another job or thread. The engine uses .NET's own generator
and has no random number code of its own.

- *The content* is rolled from a generator started with the seed, stirred first: .NET's
  generator depends on its seed in a straight line, and clusters rolled from seeds 1, 2 and
  3 would look alike in places.
- *Its first two draws are two further seeds.* Every plan of that content starts a new
  generator from the first, the plan seed, so each candidate site is planned from the same
  draws and a plan does not depend on how many candidates failed before it. The second, the
  loot seed, is for what is rolled once the cluster is planned: which blocks are filled
  and which datapads go where. **The plan repeats with its seed; the loot is not promised
  to.** What goes into a block is the game's own roll, without a seed, and the blocks to
  pick from are not always the same (a piece may be missing, a grid claimed, a part come
  loose).
- *The theme pick and the candidate centres* are drawn apart from the content's generator,
  from a second one of the job's own that is started from the same seed in another way, in
  a fixed order: one draw for each pick of a theme, three for each candidate. So the spawn-theme
  command, which is given theme and site, repeats the cluster from the seed alone.
- *What a seed stands for:* the same plan for the same content (the same mods in the same
  load order), the same planet and the exact same site position. That is the site as it
  was given to the planner, not the ground point under it that becomes the cluster's
  centre: the map is laid out from the given point, and a plan from the centre differs in
  its last digits, which is enough for a piece near a limit to be placed or dropped. The
  plan, the log and the cluster record therefore keep the site as given, to the last bit. A slot an add-on appends to a theme leaves the pieces before it where
  they were; any other change of content may change the whole cluster.

The placement job runs over several ticks, within the tick's budget of work (§10). Nothing
is decided from the budget: the same seed, planet, player's place, direction of travel,
content and answers of the checks give the same theme, candidates and site however the
work is spread over ticks.

1. **Pick a theme.** A weighted random pick among the themes whose conditions hold on the
   player's planet (§4.3) and whose weight is above 0, gone over in the order of their keys
   so that the same content gives the same pick. No such theme is a failed attempt (§5.1).
2. **Roll the content once.** Resolve every pool pick, count and chance for the theme and its
   structures. That fixes what the cluster contains, and gives an upper bound for its radius from the slot distances, the footprints and the
   full length of any line. The rolled content is kept for every candidate of this job;
   a failed candidate doesn't re-roll it. A theme whose content can't be rolled on this
   planet is passed over and another is picked. The job then finds the founder of the
   theme's owner faction (§6.3); without one it fails. It fails too when `MinSpawnDistance`
   and the radius bound together are more than `MaxSpawnDistance`: the cluster has no ring.
3. **Draw a candidate centre** in a ring around the player, from `MinSpawnDistance` plus
   the radius bound to `MaxSpawnDistance`, measured along the surface from the point below
   the player. The defaults are **2.5 km to 10 km**.
   - *The direction* is the player's direction of travel (§5.1) turned by an angle that is
     the sum of two even draws: any direction can come, straight ahead is the most likely
     and straight behind the least, so clusters show up ahead of the player rather than
     behind. A player with no direction of travel gets every direction with the same
     chance.
   - *The distance* is even by area, so the ring is filled evenly and not crowded near the
     player.
   - **The candidate is taken to the ground** before anything is checked: the ring is
     drawn at the planet's average radius, which on a real planet is often a kilometre or
     two under the ground, and the checks measure straight distances.
4. **Check the candidate,** as a circle of the radius bound around the ground point. The
   checks are asked in this order, and the first that refuses ends the candidate:
   - **`players`: away from every player.** No living player, the triggering one among
     them, is nearer than `MinPlayerDistance` to the circle, measured straight through
     space.
   - **`clusters`: clear of the engine's own.** The circle doesn't overlap the circle of an
     ended-cluster record (§5.4) or the site another placement job has reserved, and it
     keeps `MinGridClearance` from the circle of every live cluster, also one still being
     placed.
   - **`grids`: clear of other grids.** No grid of any kind (player, NPC, other mods) has
     its box within `MinGridClearance` of the circle. A grid being removed and one without
     physics (a projection) don't count. The box is the whole grid's and turned with it, so
     a long grid keeps more ground free than it covers.
   - **`safezones`: clear of safe zones.** No enabled safe zone touches the circle.

   A candidate that passed **reserves its site**, and is then **planned in full** (§5.3).
   The plan's own first step is the cheap look at the anchor's terrain: the anchor gets a
   random heading, the surface is sampled under the corners and centre of its footprint
   box, as the game's own planetary spawner does, and then at the full set of points
   (§4.2 *Ground height*); up to 8 headings are tried before the site is rejected, since a
   long anchor may fit one way and not the other.
   - **A reservation** lasts from the moment a candidate passed the checks until its plan
     is rejected or kept for comparison (step 5), or the job has ended, and counts toward the per-area limit (§5.1), so two
     jobs in flight can't pick overlapping ground. It refuses overlap only, not the clearance: **two jobs at
     once could come to stand closer than `MinGridClearance`**, since each passes its
     checks before the other's cluster exists. With one slot that can't happen; it has to
     be settled before `MaxSpawnsInFlight` goes above 1.
   - **A check is one class** (`ISiteCheck`): a name of one word for the log and the
     status, and one question, whether it refuses a candidate, answered with the reason. A
     candidate carries the job, the player, the planet, the theme, the centre and the
     radius, and the plan once there is one. The director asks its own two checks first
     and then those the game's side gives it, in the order given; a further check is a new
     class added to that list (§13).
   - **Not built:** site conditions (§4.3, second stage), of which the first version has
     none; water (§12); ground that players dug; trees and boulders. Each would be a check
     of its own. Trees are cleared at the spawn instead (§6.1), as none exist on the
     server before something is there.
   - **What the terrain checks see** is the planet's height map only. Player-dug pits and
     tunnels are not seen. That's accepted: dug areas are usually near player grids, which
     the clearance check already avoids. Nor is the surface detail most planets add on
     steep ground (from 30° on EarthLike, Mars, Alien, the Moon, Europa and Titan, 40° on
     Pertam, 8° on Triton), where the real ground lies higher than the checks say: on
     EarthLike by up to 0.12 m at 33° and by up to 4.9 m from 36° on, measured. Up to 30°
     the ground a grid meets there was within 2.3 cm of what the checks saw. The built-in
     `MaxSlope` of 25° keeps pieces off such ground on most planets.
5. **Take the best of several sites.** A candidate whose plan leaves no piece out becomes the
   site at once. A plan with holes is kept, and the job goes on to further candidates until
   `PlansPerJob` (4) of them had a plan. Then the plan with the most pieces is taken, of equals
   the first. A piece left out can have pieces of its own that were never tried, so the
   pieces that stand are counted, not those that were dropped. The kept site is not reserved
   meanwhile, which no other job can use while `MaxSpawnsInFlight` is 1.
   `MaxCandidatesPerJob` (96) holds for the whole job. When it is reached, the best plan so far
   is taken. If there is none, the job ends with no spawn, and its line says how many
   candidates each check refused and how many the ground did. That's normal: on EarthLike
   10 of 100 jobs found no site, each time for the ground (§10). The player's travel
   point doesn't move, and they are tried again after the retry delay (§5.1). In one tick
   a job goes on to a further candidate only while fewer than `CandidatesPerTick` (4) were
   refused in it and the tick's budget is not spent.
6. **The last check, at the hand-over.** With the plan taken, the reservation is moved to
   the plan's own centre and reach (the farthest corner of any piece, at least the plan's
   radius), and every check is asked once more with them. A refusal fails the attempt
   (§5.1), also when a less complete plan was made before. Otherwise the plan is handed to the spawn runner (§6). The first grid comes
   some ticks later, usually 2 to 7 as measured, and nothing is checked again in between.

**How distances to a cluster are measured.** A cluster is a circle: its centre and radius.
`MinSpawnDistance`, `MinPlayerDistance`, `MinGridClearance` and the signal discovery range are
all measured to the nearest point of that circle, not to its centre, so a large cluster is no
closer to a player than a small one. `MaxSpawnDistance` and the per-area count use the centre.
The ring is measured along the surface from the point below the player, so a player flying high
gets the same ring; the checks measure straight through space. A player who isn't moving has
no direction of travel, and the candidates are spread evenly.

**Spawn and discovery distances.** `MinSpawnDistance` (distance from the
triggering player) and `MinPlayerDistance` (clearance from any player)
default to 2.5 km. Signal discovery (§8a) defaults to 2 km. Each distance
is independent. Admin commands can place a cluster inside discovery range.

**Odds in rough terrain.** A theme that needs a large flat area fails placement more often than a
small one, so small themes appear more often in rough terrain than their weights say. The
director counts, for the session, how often each theme was picked and how often it landed;
the status command shows it (§9), so authors can see this and adjust weights or terrain
limits.

### 5.3 Planning a cluster

The whole cluster is planned at the candidate site before anything spawns, using the content
rolled in §5.2. Where pieces lie in relation to each other is worked out on a flat map laid on
the ground at the site (§4.2 *Limits*); each piece then stands on the terrain of its own spot.

1. Place the anchor at the site with a random heading. Its height and its up follow the
   ground height rule (§4.2), like every other piece: upright by gravity with a static grid,
   on the slope without. Up to 8 headings are tried, each with the quick look of §5.2 first.
   If the anchor stands at none, the site is rejected.
2. Resolve slots depth-first, in the order they are written. As soon as a structure is placed,
   its own slots are resolved, before anything else: first the anchor's own slots (the car in
   the hangar, the dumpster beside it), then the theme's slots one by one, each placed
   structure's own slots straight after it. Pieces fixed to a structure are therefore in place
   before anything is scattered around it. A line is the one exception: all its pieces are
   placed first, then their own slots, piece by piece.
   - **Scatter:** up to 8 tries. Each draws a point on the parent's middle line, a
     direction, a gap from the part of `Distance` the spacing towards the parent leaves, and
     a heading unless `Yaw` or `FaceParent` gives it. The piece is moved out along that
     direction until the gap between the two footprints is the one drawn (§4.2), to within
     2 cm. There it must keep its spacing from the cluster's other pieces, pass the ground
     checks below, and find places for its own required slots. A piece without a static
     grid is held against the others once more as it lies on the slope there (§4.2). The
     first try that passes all of it is its place. A piece that fails all tries is dropped.
   - **Pinned:** compute the position from the parent's frame. There are no terrain
     checks. Its footprint may overlap its parent's and what that parent may overlap, but no
     other piece's; against another plain pinned piece under the same standing piece the
     boxes are compared in 3D (§4.2).
   - **Pinned to ground:** take the position on the map and the heading from the parent's.
     Stand the piece on the terrain there. Check it like a Scatter piece (the ground checks
     below), with no spacing check against its parent, no overlap with any other piece, and
     no second try.
   - **Line:** place the first piece like a Scatter or a Pinned-to-ground piece (for an anchor
     line it is the anchor itself). Then step along the direction: move on from the last
     piece's pivot by its footprint's extent in that direction, the gap
     and the next piece's extent back to its own pivot, stand the piece on the terrain there,
     and check it like a Scatter piece with one try. A piece that fails is left out
     and the line continues from where it would have ended, which for a line at an `Offset`
     holds for the first piece too; a "nothing" roll skips the length of
     the last real piece rolled before it. Stop at the count.
3. **Ground checks per piece**, using the terrain samples under its footprint (§4.2 *Ground
   height*). Plain pinned pieces are exempt; they don't stand on the terrain:
   - The difference between the highest and the lowest sample is within the piece's
     `MaxHeightVariation`: measured along gravity's up for a piece with a static grid, and
     from the slope it lies on for a fully dynamic one.
   - The tilt of the plane fitted through the samples is within its `MaxSlope`.
   - No small grid of a piece with a static grid may start more than 0.05 m below the
     highest terrain under that small grid (§4.2), the same room as the check on flat
     ground at load. This is checked with terrain samples under those small grids
     themselves, wherever they are, also outside a narrowed `Footprint`. Because a static
     piece is sunk under the lowest ground under it, this is what limits such structures
     on slopes. A fully dynamic piece is raised above every sample under its footprint and
     is not checked; its small grids outside a narrowed `Footprint` therefore are not
     either.
   - A place where the terrain can't be read (a planet that did not load) fails.

   A static piece needs no "reaches the ground" check: by the ground height rule it always
   does.

   An optional piece that fails is dropped. A required one blocks its parent, which is taken
   back with everything under it and tries its next spot; a required slot of the theme or of
   the anchor rejects the candidate (§4.2 `Required`).
4. The result is the list of placed pieces in the order they were placed, the anchor first.
   Each has its structure, its slot, how it was placed, its parent, its world matrix, and
   its pivot's spot, heading and footprint on the map. With it come the seed and the two
   seeds drawn from it, the site as given, the up there, the cluster's centre (the ground
   point at the site) and radius, and the upper bound the content was rolled with. The
   cluster record (§8) stores the seed, the site, the centre and the radius. The radius is
   the distance from the site to the farthest footprint corner of any piece, not the upper
   bound used while searching.
5. **What was left out is reported.** The plan lists every rolled piece that found no place,
   with the reason at the last spot tried ("slope 14.2° over MaxSlope 8°", "it overlaps
   Scrapyard/(NPC-SY) Hangar #01"), and a rejected job says why the site failed. That is for the debug log (§5.2
   *Odds in rough terrain*) and for tests. A gap in a line is not a dropped piece.

If planning fails, the plan is thrown away and the next candidate is tried. Nothing has spawned
yet, so nothing needs to be undone.

The job never decides anything from its budget: the same job gives the same plan however its
work is spread over ticks.

### 5.4 Ended-cluster memory

When a cluster ends, its record (§8) isn't simply deleted. It stays as a small entry of
`(position, radius, time it ended)`, kept in the world's save. A cluster ends when its grids are
removed, or when none of them counts any more (claimed, split or stripped, §5.1). A cluster made only of
grids without ownable blocks ends only when its grids are removed or have split.

**A cluster can't end while it is still being placed.** Whether it has ended is first looked at
once its placement is no longer in flight (§5.1), so an anchor without ownable blocks doesn't
end a cluster whose other pieces are still to come. After a reload it is looked at once the
load steps (§8) are done.

**Ending is final.** An ended cluster never becomes live again, whatever happens to the grids
it leaves behind. Those grids stop being tracked: the cluster's record goes, and with it the
entries of its grids (§8), so nothing finds them again, after a restart either. The entry keeps no seed
and no theme, so an ended cluster can't be repeated by its id (§9).
- It stops a new cluster being placed on the footprint of one that was just removed.
- It counts toward the per-area limit (§5.1), so a cleaned-up or claimed area doesn't refill
  instantly. The count goes by the entry's centre.
- Entries expire `EndedClusterMemory` after the cluster **ended** (36000 ticks for now, ten
  minutes at full simulation speed; the builder tunes it). Timing it from the spawn would let a
  long-lived cluster vanish with nothing left behind.
- Time is the engine's own clock: a count of its updates, one per tick, saved with the table
  (§8) and continued after a load. A server that was switched off overnight, or that pauses
  while empty, doesn't expire anything meanwhile. The clock follows simulation speed: at half
  speed the memory lasts twice as long. Neither the wall clock nor the game's clocks are
  used: the game's play time starts again at 0 in every session, and its world time is set
  back by the admin's time-of-day slider. The game's own spawners count updates too.

This is the anti-farming rule: leaving and coming back doesn't reroll an area until the memory
has expired, and staying put doesn't produce spawns at all.

## 6. Spawn pipeline

### 6.1 Creating grids

**The unit of work is one prefab (one piece), not one grid.** 106 of the 208 current planetary prefab files
hold more than one grid; the rail bridges hold up to 18. All of a piece's grids are added to the
world together, so rotor, piston and wheel subgrids don't fall or jolt before they attach.

**The game's own prefab spawner creates the grids** (`SpawnPrefab`). It copies the builders,
gives them new ids, sets the owner, places and creates the grids on a background thread of
its own and adds all of them to the world in one tick, which leaves the game thread nothing
but the adding. Of the two other ways a mod has, one holds the game thread for the whole
creation and the other, by the game's code, never answers in an offline world (notes,
*Creating grids*). The game's spawner takes a prefab by name, so the engine ships **30 empty
placeholder prefabs** of its own, as MES does: a piece's edited copies are put into a free
placeholder, the game spawns that, and the placeholder is emptied again. The builders of a
content prefab's own definition are never edited, so two structures can share a prefab with
different processing, and whoever else spawns that prefab gets it as its file has it. At most 30 pieces are
being created at once; a piece that finds no placeholder free waits for one.

For each planned piece:

1. **Copy** the prefab's grids. Multi-grid prefabs keep their relative positions. A grid
   that processing leaves without a block is left out.
2. **Process** the copies (§6.2).
3. **Reset** what a prefab's file carries over from the world it was saved in: velocities,
   a jump countdown, the entity name (it must be the only one in a world), the flags for
   respawn ships and for grids the game spawned for an NPC (that one starts the game's timer
   that removes the NPC's blocks), immunity and switched-off block damage, pilots in seats,
   and landing gear locked to something that isn't there. Gear with auto-lock takes hold
   again by itself.
4. **Static grids** keep the prefab's own flags (or `ForceStatic`, §4.2), set in a way that lets a
   part a player cuts off fall down while the rest stays put. Static grids must touch the ground,
   which the ground height rule ensures (§4.2).
5. **Spawn** the copies through a placeholder, at the planned world matrix and for the
   cluster faction's founder (§6.3). The plan (§5.3) already contains the height, including
   `GroundOffset` where it applies. The game gives all of the piece's grids new ids
   together, sets `Owner` on every block and shares it with the faction, and adds the whole
   piece to the world in one tick. The blocks have no builder: a builder would charge them
   to the block budget that all NPCs of the world share, and leave none for the game's own
   cargo ships and encounters.
6. **Check** what came. Fewer grids than the piece has means the game failed on one: the
   others are removed again and the piece has failed. Otherwise the cluster's record learns
   of the piece's grids by their entity ids, in the tick they come (§7, §8). Grids that lost
   blocks are checked for parts that no longer hang together (§6.2). A loose piece on the
   terrain is held until it has ground (below). Then the post-spawn steps run (§7).

Nothing is written into a grid: the engine knows its grids by the cluster table alone (§8).
Steps 1 to 4 are pure data work and run in the background. Step 5 is the game's own
background work. Only taking a placeholder, the adding and step 6 run on the game thread.
There is no spawn protection (§7): grids are created with block damage on.

**Order.** The anchor comes first and alone: nothing else is started before it is in the
world, so a failed anchor leaves nothing behind. Every other piece is started once the piece
it hangs on is in the world, so a pinned piece is never dropped onto nothing. It appears a
few ticks after its parent, at its planned place.

**A loose parent is held until its pinned pieces are in.** A parent that is not static (a
truck with a wheelbarrow pinned on it) would settle, slide or roll in the ticks before its
pinned piece comes, and the piece would then arrive where the parent no longer is. So the
spawn job tells every piece that is started or in the world to stay while a piece pinned
on it, directly or through other pinned pieces, is still waiting or on its way: each of its
grids is put back where it came, at rest, every tick. It is let go when the last such piece
is in the world or has failed, and when the job is cancelled. A static piece is never
held. Measured with the example's truck, holding made nothing worse: the truck moved 3 to
6 cm when let go, lost no block and did not throw its wheelbarrow off.

**Failures.** A piece that fails is left out, and with it every piece that hangs on it. The
cluster keeps the rest. A piece that is not in the world 600 ticks after it was started has
failed too; the wait for a placeholder counts. Each failed piece is logged with its reason.

**Budget:** spawning is budgeted by block count per tick, not by pieces: pieces are started
while the blocks started in the tick are under the budget (1000 for now). Small pieces
share a tick, and nothing is started in a tick after a huge piece such as an 18-grid rail
bridge. The budget counts what is started; the game adds a piece's grids some ticks later,
always together. A cluster appears over a few ticks.

**Prefab loading.** The game reads a prefab's file the first time it's used.
- At session load, behind the loading screen, the engine reads every referenced prefab once:
  it validates that the prefab exists and records what it needs (the piece frame, default
  `Footprint`, the pivot, block counts for the budget, which grids have ownable blocks). A
  block counts as ownable when it is built with a Computer component; the few blocks that can
  only be owned through their model are not counted. A block the game doesn't know is left out
  of all of it. All of
  these describe the prefab as it will spawn, after processing and before any parts come
  loose (§6.2); only the block that gives the orientation is read before processing removes
  it. Then it frees the prefab again, so the
  prefabs don't sit in memory for the whole session.
- When a piece spawns, its prefab is read again in the background, off the game thread, for
  as long as its copy takes, and freed after it. Reading it again is cheap (about a
  millisecond; the game keeps a binary copy of each file).
- **One loader owns prefabs.** Reading and freeing go through a single loader that counts
  who is using each prefab file. A file is freed only when nobody is using it, so two fences
  from the same prefab, or two jobs at once, can't free it under each other. The loader
  frees only what it made the game load.
- **Freeing gives the memory back,** all 26 MB of the 206 prefabs of the converted content (notes,
  *Creating grids*).

**Dynamic pieces far from players.** Out at spawn distance the planet may not have built
collision for the terrain yet, so a dynamic piece added at ground level could sink into it. The
builder tests this on a dedicated server at 5–10 km. If it happens, dynamic pieces are added a
few ticks after the cluster's static pieces, or the terrain collision is requested first.

*Outcome (phase 6):* it happens. The planet builds collision only around dynamic grids, so
adding the static pieces first does not bring it. Requesting it (`PrefetchShapeOnRay`) does
nothing before the planet has made its first collision of the session and was not tried
beyond reading the code. Instead a loose piece on the terrain is held in its place, at rest,
from the tick it comes until the ground under it is there (2 to 13 ticks; see the notes,
*Planet physics and dynamic grids*), which needs no such request.

**Trees.** A loose piece set on a tree is thrown and loses blocks, so the engine clears the
trees where the pieces of a cluster stand, also under buildings:

- **Which.** Trees with their foot in the box of one of a piece's grids, seen from above in the
  piece's own frame, or within 2.5 m of it. The foot may be up to 10 m below or above the box.
- **When.** From the start of the cluster's job until 600 updates after its end, in each sector
  of the planet's surface that is loaded with its collision, once. A loose piece loads its own
  ground some updates after it comes. That mostly covers the buildings of its cluster too.
- **Only where the ground is loaded.** The engine loads none for it. A building that spawns
  without a loose piece near can keep a tree.
- **What stays.** Bushes have no collision and stay, also inside a building. So do wild crops,
  which are rare, and boulders, for which no way tried lasts.
- **For good.** Cleared trees stay gone after a save. A player who already had the ground on
  their client keeps seeing the tree until they rejoin, but nothing blocks there.
- `Spawn.ClearTrees` turns it off (§9). Trees cleared before stay gone.

### 6.2 Prefab processing

Processing rules are defined in content and applied to the cloned builders before creation:
- **Remove blocks** by custom name, by block type or subtype, or both.

  Scrapyard needs one rule set, `StripLegacyHelpers`. It removes blocks named `DeleteThisBlock`
  and all Remote Controls. The `DeleteThisBlock` blocks hold parts of a grid together that the
  old mod let come loose when a player came near. The engine lets them come loose at spawn: a
  grid created from builders is not checked for parts that don't hang together, so after
  creating a grid that lost blocks the engine makes the game do that check
  (`DetectDisconnectsAfterFrame`), which the game does after its next simulation step. The largest part stays the
  grid. Every other part becomes a grid of its own, or is deleted when it can have no
  physics. A new grid keeps the blocks' owners and the static flag; a part of a static grid
  that touches no ground then turns dynamic and falls (§9, "unsupported stations"), and so
  does the rest of the grid if it touches none. The parts settle with block damage on (§7).
  A part is a grid the engine did not ask for: it is not held for ground (§6.1). It comes
  in the tick the piece arrived, and the game says which grid it came off; the engine adds
  it to the piece in the cluster's record (§8). None of the example prefabs falls apart; a
  test prefab of the testing mod does, and the in-game test spawns it. The Remote Controls
  also define which way is up for many prefabs (§4.2), so the engine reads the piece frame before
  it removes them. The current prefabs then keep their orientation, except the eleven in §11.
- **Clear inventories** of the blocks a rule picks, the same way, or of the whole piece
  when the rule names nothing (§4.2). The items are taken out of the cloned builders, so
  the block comes into the world empty and no player ever sees them.
  - Every inventory of a picked block is emptied: those of its components, a production
    block's input and output, and the older inventory fields some block types still read.
  - Left alone: a block's settings and its inventory's limits, the gas in a tank, a
    cargo container's `ContainerType` (the engine's spawns don't ask the game for random
    cargo, so it fills nothing), what is built into a block, and the rounds loaded in a
    gun.
  - A reactor that is cleared has no fuel, like any block that is: an author who wants a
    structure to run names the blocks to clear and leaves the reactor out.
  - Processing is applied to every spawn of the structure, whether it gets loot or not.
  - The example clears its cargo containers with
    `<ClearInventories Type="CargoContainer" />` in `StripLegacyHelpers`.
- **Room for later:** damage or partial build states, colour or skin variation, removing a random
  fraction of blocks, and turning functional blocks off.

### 6.3 Faction

- The content mod ships the faction as a vanilla faction definition (`Data/Factions.sbc`)
  with `IsDefault` true. The game creates every such faction on each load of a world, on the
  server, if no faction has its tag yet. That also covers a mod added to an existing save.
  One case is left: a world with `MaxFactionsCount` set that already has that many factions
  players can join. The game then creates no further faction, and the theme is disabled.
- The engine never creates a faction. The game's call for it cuts a tag to 4 characters
  (`SCRAP` would become `SCRA`), and with the definition there is nothing left for it to do.
- Before the first tick (the game creates the factions after the mods' data is loaded), the
  engine checks every theme's `Owner`. A theme whose faction does not exist, or has no
  founder, is disabled with an error, so nothing spawns as unowned grids. It is taken out as
  a theme with any other error is (§4): a mod that extended it gets a warning, and the
  structures and named pools stay. Tags are compared without regard to case, as the game does.
- The grids belong to the faction's founder, the NPC identity the game creates from the
  definition's `Founder` name.
- For an always hostile faction the definition has
  `<StaticReputation>true</StaticReputation>` and `<StartingReputation>-1500</StartingReputation>`,
  and `<Type>None</Type>` as the game's own such factions have. A definition with neither
  `<Type>` nor `StaticReputation`, as the old Scrapyard one, leaves new players neutral to
  the faction until the world is saved and loaded again.

## 7. After spawning

Once a piece's grids are in the scene:
1. **Tracking.** In the tick a piece's grids come, they are added to their cluster's record
   by their entity ids (§8). The anchor's grids open the record.
2. **Loot.**
   - A cluster's loot begins when its spawn job has ended and three more ticks have passed,
     in which the parts that came loose at spawn (§6.2) are sorted into the record. Its
     pieces are taken in the order of the plan.
   - Loot is rolled per structure. For each rule, pick N of the structure's matching
     blocks at random and fill them from the container type, the same way the game fills
     its own containers. Every block with an inventory counts, finished or not. Only its
     first inventory is filled.
   - Loot only adds. Nothing is taken out of an inventory here: what the prefab has in a
     block stays unless processing cleared it before the spawn (§6.2), and the fill tops
     up what is there (§4.2).
   - Filling runs on the game thread under its own per-tick budget (containers per tick,
     §10), so a large cluster's loot is spread over a few ticks.
   - **A player's inventory is never filled.** Before every block the engine looks again:
     the cluster's record is still live, the grid is still in it under that piece, and no
     player owns a block of the grid, asked of the game afresh. A block is found again by
     its grid, its place in the grid and its own id; one that is gone, replaced, moved to
     another grid by a split, or on a claimed grid, is left as it is. The rest goes on.
   - A fill the game added nothing to (nothing fits, or the block already holds what the
     type would give) is no error: the block counts as left and gets no datapad.
   - A rule with datapads then adds them to blocks it just filled (§4.2). The entries already
     used are tracked per cluster, so one cluster doesn't hold the same story twice.
   - When a cluster is through, one line goes to the log: how many blocks were filled and
     how many left, how many datapads were added and how many left out, and whether the
     cluster ended before its loot was done (§9).
   - Nothing of loot is saved, and nothing is continued after a load (§8).
3. **Static grids** are already static from the builder. Dynamic grids may settle, slide or roll
   on uneven ground, as they do today. That's accepted: on a bad slope it adds to immersion.
4. **No spawn protection.** The design first had grids spawn with block damage off for a few
   seconds, so that a vehicle settling on a slope can't break apart and lose its tracking
   (§8) with no player near. It is not built, for two reasons found in phase 6 (notes, *Spawn
   protection*):
   - The game offers no clean way. A grid created with block damage off never takes
     collision damage again in that session, whatever is set later. Created with damage on
     and switched off right after the add, it is protected and breaks again once switched
     back, but in one tested case not at once.
   - It was not needed. Three clusters of the example content, 13 loose pieces among them
     (7 on the terrain, 6 pinned in a building or on a truck), were left to settle where the
     planner put them, and no piece lost a block, wheel or
     rotor part. What does break a piece is content: a piece on ground its footprint and
     slope limits would have refused, or one pinned to the ground inside its parent's
     blocks. Protection would hide that from an author and leave the piece standing in
     something it breaks on later.

   A truck that broke in phase 8 stood on a tree (phase 11a). Trees are cleared now (§6.1).
   With the converted content 8 of 7735 pieces lost blocks that protection might have saved, all of
   them wrecks, so Hendrik decided on 25 December 2026 to leave it out. A split while settling ends that grid's tracking like any other split (§8).

## 8. Cluster records

Removal is external (§2). The external cleanup is adapted to this design, not the other way
round, so it places no constraints here. Spawned grids are NPC-owned (§6.3).

**The engine keeps a table of its clusters** for its own bookkeeping. It lets the engine count
clusters per area (§5.1), keep new clusters off the ground of ended ones (§5.4) and repeat a
cluster (§9). A cluster's record lists its grids by their entity ids, as the game's own
spawners keep theirs. Nothing is written into a grid.

**A record** holds:
- the cluster's id, which is never given twice in a world. All grids of one cluster share
  it, so the engine counts clusters, not grids, and a future in-engine cleanup can treat a
  cluster as a unit;
- its theme, or none for a structure spawned alone (§9), and the anchor's structure;
- the seed it was rolled from and the site as it was given to the planner, which together
  repeat it (§5.2);
- its centre and footprint radius;
- the tick its anchor arrived, on the engine's clock (§5.4);
- whether it is made only of grids without ownable blocks (§5.1);
- whether any player has discovered it (§8a);
- an entry for each of its grids in the world: the grid's entity id; its piece, the piece's
  number in the plan, so the grids of one spawned structure can be told from those of
  another copy of the same structure; the grid's index in its prefab; the piece's structure;
  and whether the grid has a block that can have an owner. Whether a player owns one of its
  blocks is not saved: the world says it again at load.

`Discovered` starts false on each new record, including a repeat spawn.
Once true it stays true for the life of the record. The table stores no
signal settings, per-player discovery history or loot.

An ended cluster leaves an entry of its centre, its radius and the tick it ended (§5.4).

**How a record follows its grids.**
- The cluster's id is given when its spawn job is made. The record is opened in the tick the
  anchor's grids arrive, from the plan. From that moment the cluster is live. "A cluster
  spawned" (§5.1) is true when a step of the job has seen the anchor in the world; the
  record alone does not say so. A job whose anchor fails leaves no record. A job that is cancelled
  before a step of it has seen the anchor in the world closes the anchor's grids, and its
  record goes without an ended entry: the cluster was never there.
- While its job runs, the cluster is being placed and is not looked at for its end (§5.4).
  Once the job has ended, however it ended, the cluster ends as soon as no grid of it counts
  (§5.1). That is decided once per tick, in the tracker's update, never inside an event of
  the game: a close, a split and a change of owners that fall between two updates are taken
  together, and before the decision the cluster's other grids are asked for their owners
  anew, whether the game has told of a change or not. A grid a player gave back just
  before another grid closed therefore counts.
- The grids of every piece are added in the tick they come (§7).
- A grid that is removed drops out of its record. A grid merged into another is removed by
  the game and drops out the same way; the grid it merged into keeps its entry and is asked
  for its owners again.
- When a grid's owners change, the grid is asked in the engine's next tick whether a player
  owns a block of it. A new grid is asked once in the tick it came: the game brings a
  piece's grids before the engine's update of that tick. A part of the engine's own split,
  which comes later in that frame, is asked in the next tick.
- A copy of a spawned grid that a player or an admin pastes is a new entity with a new id. It
  is not in any record.
- A record whose grids are all gone, or no longer count (§5.1), has ended: it turns into an
  ended-cluster entry (§5.4).

**Splits end tracking.** A grid that splits has clearly been hit hard by a player. When a
tracked grid splits, the original grid is taken out of its record, and the new grid is never
added. Neither counts toward the per-area limit (§5.1) any more. If that leaves a cluster
with no grid that counts, it has ended like any other (§5.4), and its signal is removed for
everyone (§8a). There is no spawn protection (§7), so a piece that breaks while it settles
right after spawning ends its tracking the same way.

Parts that come loose because processing removed the blocks that held them (§6.2) are the
exception: that split is the engine's own doing. A split of a grid that spawned with fewer
blocks than its prefab has, within two ticks of its arrival, adds the new part to the same
piece, with no index in the prefab. The part and what is left of the original are then each
asked anew whether they have a block that can have an owner, by whether any block of theirs
has an owner: the spawn gives every such block one, and the measure of the prefab describes
the grid before its parts came loose. Any later split of it, and any split of another grid,
ends its tracking as above.

**Saved with the world.** The table (its records, the ended-cluster entries, the engine's clock
and the next id) is one text in a world variable, `Scrapyard.Table`. It is set only when the
world itself saves, never in between. Later, deferred sites are to be saved with the world
in the same way. The director's per-player records (§5.1) are not saved. After
a crash or a reload, a readable table restores discovery and footprint
clearance from the same save as the grids.
- The game saves the variables in the world's own save file, so the table is in every save
  of the world and in its backups, and goes with it when the world is saved under another
  name.
- Not a file in world storage: such a file is written when the engine writes it, not when the
  world saves, and it lies in a folder named after the session, outside the world's folder,
  in no backup and not taken along by Save As.
- The text is lines of fields, one for the clock, one for each record, grid and ended entry,
  with numbers in the invariant culture. The engine reads and writes
  `scrapyard-table|2` only. Each cluster line ends with `OnlyUnownable`
  and `Discovered`, each written as `0` or `1`. There is no migration
  from the unreleased version 1 table. The content XML stays at version 1.
- If writing the table fails in a save, the error is logged and the save goes on. That save
  holds the table of the save before it.
- The game keeps the world variables for the whole process and hands them to the next world
  that has none of its own, such as a new world in single-player. The engine takes its
  variables out when the session ends, after the last save.

**At load.** Before the first tick, once the saved grids are in the world, the table is read
and brought to the world: the grids of each record that are not in the world are dropped
(a cleanup removed them while the engine was not loaded, or the mod was out of the world for
a while), the others are asked whether a player owns a block of them, and then every cluster
is looked at for its end. One with nothing left that counts has ended at the load's tick. No
cluster is being placed after a load: a job doesn't outlive its session. Then the engine
listens to every grid that is left.

**A table that can't be read**, including a version 1 development table,
causes the engine to log an error with the text's length and first 200
characters. The grids stay in the world but lose tracking. The table
starts empty with clock 0 and next id 1. The director stays off for that
session and can start again after a successful save and reload. The save
writes the current table and keeps the original text in
`Scrapyard.Table.Unread`. Later loads leave that saved copy in place
without automatically restoring it. A `Scrapyard.Table` that is not text at all is
logged as an error with its type, and the engine starts with no clusters; it is not kept,
and the next save writes the table over it. A world the engine was never saved in starts
with an empty table and no message.

**A save in the middle of a spawn.** A cluster appears over a few ticks and its loot fills over a
few more, so the world can be saved in between. The rule is to keep what exists and finish what
can be finished:
- The record exists from the tick the anchor arrived (above), so a save holds every cluster
  that has a grid in the world.
- Pieces that weren't in the world yet when it was saved are not spawned after a reload. The
  cluster stays as it was saved, even if a `Required` piece is missing. The window is a few
  ticks, and a half-built ruin is acceptable here. After the load the cluster is no longer
  being placed, and is looked at for its end like any other.
- Loot is not continued. Nothing of loot is saved: a cluster whose loot was not begun
  when the world was saved keeps what its prefabs have (after processing), and a piece
  that was half filled stays half filled. The window is a few ticks after the spawn.

**Why there is no marker on the grids.** A marker in a grid's mod storage would be copied
with the grid, so a pasted copy would count as the engine's. A part that splits off gets no
mod storage, and storage is saved only for keys a definition file registers. A record that
lists entity ids needs none of this, and the game's own spawners work the same way. What a
marker would give, that something outside the engine can tell a Scrapyard grid by the grid
itself, is left to the owner faction (§13).

**Finding a grid's cluster** takes one lookup by its entity id. The engine never scans the
world's entities, at load or at any evaluation: at load it asks the world for each saved
grid by its id.

## 8a. Signals (HUD markers)

The core session connects the server scan and HUD through a dedicated
message handler on 21338. Admin commands remain on 21337. The signal
switch defaults to off. A dedicated server never creates a signal
client or draws a marker.

**Model**
- A signal has a position, label and colour. It needs no marker grid, beacon
  or timer block. It has no time limit. A prefab may carry its own
  working beacon, such as the example Works site's `Strange Signal`.
  Discovery removes the Scrapyard marker and leaves that beacon alone.
- After placement ends, an undiscovered live cluster can signal when
  the current world and theme settings allow it. Enabling signals later
  can reveal existing unvisited clusters. Standalone structures and
  missing themes stay silent. Future lead sites will already have the
  datapad's GPS.
- **Discovery removes the signal for everyone.** When any player comes
  within discovery range (by default 2 km or less from the nearest edge),
  the server sets `Discovered` permanently on the record. The signal stays
  gone across reconnects and reloads, even for an unclaimed cluster.
- Visits count from the arrival of the anchor, even during placement,
  even for a silent cluster and even with the director or signals off.
  A nearby spawn can be discovered before its first marker. Discarding
  an anchor drops its record and its discovery state.
- The first server update and every 120 simulation ticks thereafter
  (2 seconds at normal speed) sample connected humans with live bodies.
  A visit entirely between samples can be missed. The interval is fixed
  in code and independent of the display cycle. Stationary, seated and
  safe-zone players count. The check uses the character's position even
  during remote control. Bots, logged-off bodies, dead characters and
  spectator cameras cannot discover clusters.
- **Exact position.** The signal sits at the cluster centre. A remote
  camera can approach it without the character discovering the cluster.

**Sync to clients**

- **Registration.** Channel 21338 carries version 2. A client sends a
  fresh GUID to the server and reuses it on retries. The server replies
  immediately with the switch state and a revision, even when off or
  before the player has a character. The client confirms that revision.
  An incompatible version gets no signal display. The client tries at
  0, 2, 6, 14 and 30 simulation seconds, then every 30 seconds. After
  the first valid state it renews every 30 seconds. A normal exchange
  is 83 bytes of payload in three messages.
- **Connection.** Keep up to 256 sender IDs. A new GUID can replace
  an existing connection only after confirming its own revision.
  Refuse additional senders until a slot is available. The server
  retries unconfirmed state, checks silent established connections
  after 3600 ticks and expires them after 5400 ticks without contact.
  A client that stops hearing state for 5400 ticks clears its display
  and starts over with a new GUID. A roster omission by itself no
  longer disconnects a player. Every remote reply must come with
  `fromServer` set and the current GUID. Forwarded messages can carry
  the flag. Only the server determines positions and discovery.
- **Switching.** A verified change sends the new state to connected
  players on the same update. Only a newer state changes the switch.
  It discards all older markers, partial sets and sequence numbers.
  Turning off clears the display on receipt, even mid-pulse. While
  off, registration and discovery continue without selecting or
  sending markers, empty sets or marker refreshes. The checkpoint
  still includes the saved table.
- **Enabling.** A connected player with a live body gets a first set
  on the next successful sample. A new connection waits for its
  registration confirmation. If the first set overtakes the switch
  message, the server refreshes it after confirmation. Every set
  and overflow report must match the enabled revision.
- **What is sent.** The first live sample sends a set, even if empty.
  Each set contains the eligible centres within twice the visible range
  of the character (16 km by default, inclusive in 3D). A sampled death sends one empty
  set. Respawning brings a fresh one. The client checks visible range.
- **Batching.** Collect changes into at most one set per player per
  120-tick sample (two seconds at normal speed).
  Send it in one reliable message if it fits in 4096 bytes. Otherwise send
  numbered parts of at most 4096 bytes each. The client replaces its set
  only when the new one is complete. A newer sequence supersedes older
  parts. An incomplete transfer expires after 600 client ticks and late
  parts cannot revive it. The server refreshes an unchanged live set
  after 1800 ticks. A send that throws or reports failure gets a fresh
  attempt with current data at the next sample.
- **Overflow.** A player's set can span up to 64 parts (256 KiB of packet
  data). If it would need more, the server sends an unavailable reply
  without sending any part of the set. Both sides log the overflow.
  The client hides stale markers until it receives a complete newer set.
  The server resumes delivery as soon as the set fits.

**Display: custom HUD markers.** The client draws its own markers each frame with the
screen-space drawing API added to the ModAPI in WF3: an icon, a label and the distance.
- They are not GPS entries. Nothing appears in the player's GPS list, and the engine never
  writes to it.
- By default the whole marker appears for 3 seconds every 15 seconds. The
  icon, label, distance and shadow are invisible for the other 12 seconds.
  On join or re-enable, the first drawable dot or edge arrow starts
  a fresh pulse. Hidden HUD, missing body or camera and out-of-range
  markers do not start the clock. Renewals, refreshes, respawn and
  changes to ranges or timers preserve the running clock.
  Pausing the simulation freezes the cycle. Draw on the `BelowHud`
  layer so the terminal and pause menu can appear over the markers.
- Markers follow the player's HUD mode like the game's own GPS markers: shown with the full and
  the light HUD, hidden with the minimal HUD.
- For each delivered marker the client measures from the active camera
  to the centre, both for the displayed distance and for the inclusive
  8 km default visibility limit. Changing cameras can hide or reveal
  markers within the same pulse. This also applies to an admin's
  spectator camera while the player has a live character. Without a
  live character the HUD draws no signals.
  Delivery and discovery follow that character, so a drone can scout
  a site without discovering it. It cannot reveal sites outside the
  set delivered to the player. Discovery and cluster end (§8) remove
  the marker for everyone, even during the hidden part of the cycle.
- During the same pulse, an in-range point outside the camera view has
  an arrow at the screen edge showing which way to turn. A point behind
  the camera stays on the correct side. Only the distance accompanies
  the arrow. The dot returns when the point is in view. The name above
  the dot fades out away from the crosshair. The distance below it
  uses compact units such as `850 m` and `5 km`, with at most one decimal.
  The name is fully visible within 3% of screen width from the centre,
  fading to zero by 15%. Off-screen and rear indicators use the same
  pulse, range and theme colour.
- In single-player and on a local host, the same code runs with the server and client in one
  process.

**Verified in Phase 10.** The stock client drew custom markers in
single player and on a dedicated server. See the [player results](Scrapyard-Implementation-Notes.md#phase-10-task-7--solo-acceptance)
for range, discovery, persistence and remote camera checks.

**World settings.** The same settings apply to all themes. Only the admin
can change them through the world file (§9).

| Setting | Default |
| --- | --- |
| World signal switch | Off |
| Visible range | 8,000 m |
| Discovery range | 2,000 m |
| Interval between appearances | 15 seconds |
| Visible duration | 3 seconds |

## 9. Configuration and admin

**Phase 11 Task 6.** The server checks game setup, reads world settings,
validates content and writes both the game and world logs. Admins can
inspect resolved definitions, request reports and change settings.
The world signal switch defaults to off. Manual edits to settings
and content take effect on world load. The authoring tools measure
placed builds and preview ground placement and loot rules
([author guide](Content-XML.md#use-the-sy-authoring-tool)). See the
discussion of live reload in [§12](#12-left-to-the-builder).

**Game setup.** Four world settings matter, and the engine logs a warning at load, on the
server, for each that is wrong:
- **Vanilla trash removal must be off.** It may delete the NPC-owned grids the engine spawns.
- **"Unsupported stations" must be off.** With it on, a part cut off a static building stays
  hanging in the air instead of falling (§6.1).
- **"Reset ownership"** takes the owner from every grid in the save while the world loads,
  also from what the engine spawned earlier. The game switches it off again after that one
  load, so the warning only says what has happened.
- **Selective physics updates** should be off. With it on, a dedicated server does not
  simulate grids far from every player, so loose pieces spawned out there don't settle until
  someone comes near.

**World settings.** On the first server or host load, Scrapyard creates
`ScrapyardSettings.xml` in the game's world storage. Stop the world
before editing by hand. Look under the saves root in
`<session name>\Storage\<script assembly>`. With the local mod the
assembly folder is `ScrapyardCore_Scrapyard`.

- Save as UTF-8, with or without a BOM, up to 64 KiB including the BOM.
  Keep `Version="1"` on the root. Each group contains one documented
  example per setting. Uncomment an example to override its default.
  For example, `<Enabled>true</Enabled>` inside `Signals` enables
  markers on the next load.
- Startup keeps independent valid overrides. A bad spawn-distance
  bound or signal duration resets both members of its pair to built-in
  defaults for this load. An unreadable document uses all defaults.
  Check the game log for diagnostics. Only a confirmed interrupted chat write permits automatic recovery.
- The file is portable across saves. Copy it unchanged into the
  destination's core storage folder. Missing or commented settings
  use built-in defaults. Saves sharing a storage root, session-name folder
  and script assembly use the same file. Use distinct session names
  for independent settings and back up the XML separately.
- The examples and "Default" texts are written once, when the file is
  created. After an update that changes a default, an old file still
  shows the old one, but a commented setting uses the new. A chat edit
  of that setting then adds a second block with the new default.
- Chat writes preserve unrelated XML, comments and the BOM. Errors
  anywhere in the file, including an invalid pair, block all edits.
  Correct the file while stopped and reload. Tuning warnings allow edits.
  If a manual edit conflicts, reload to adopt it or restore the exact
  previously loaded file and retry.
- A write keeps the previous XML in `.bak` and the proposal in
  `.pending` until the main file is verified. A failed backup write can
  leave `.bak` incomplete while the original stays intact. On restart
  a complete main document wins. Automatic restore requires both side files to
  validate and the incomplete main to be an exact prefix of one of
  them. For ambiguous damage stop the world, keep copies of all three
  files, repair or restore the main XML, remove `.pending` and restart.
  To regenerate the template instead, remove both main and pending
  while stopped. See [recovery details](Scrapyard-Implementation-Notes.md#phase-11-task-4-chat-settings).
- An explicit admin value in the world file takes precedence over
  the engine's built-in default. Removing the value restores that
  default independently of the content mod list and load order.
- Contains world settings such as the director switch, distances,
  radii, per-area limit, per-tick budgets, chances, timing and the
  switch for clearing trees (`Spawn.ClearTrees`, on by default, read at
  world load). Theme
  and structure values remain in content XML. Admins can inspect them.
- Only the admin controls global settings, including the world signal
  switch, both ranges and both timers (§8a). Content authors control
  the signal fields of their themes.

**Admin chat commands.** The server checks admin rights before decoding
each request. Only the complete first word `/sy` (case insensitive)
takes a line out of ordinary chat. The command stays in input history
without a local echo. Only its sender sees the answer. A non-admin gets
one refusal per sender per server session, including across reconnects.
Promotion takes effect on the next request. Bare `/sy` and `/sy help`
give the same short reference. The [command catalogue](Scrapyard-Implementation-Notes.md#phase-11-task-3b-command-metadata)
supplies command and option names to the parser and generates the
synopses for chat. Add descriptions, defaults, effects and tested
examples alongside any new form. Errors quote at most 40 UTF-16 units of
a bad word. Content IDs are subject only to the message limit.

A failed command starts with `ERROR` in private chat. A successful
command with a caution starts with `WARNING`. A red or amber notice
centered in the lower half of the screen points back to chat for
about three seconds. The latest alert replaces the previous
one. Hiding the HUD leaves the chat explanation available and the timer
running. A normal success leaves the timer alone. A successful copy
still gets the white paste reminder, even if the report lists errors.

- **`/sy settings [group]`** copies all 34 world settings or just the
  named group. For example, `/sy settings Director` includes the trigger,
  its units and when a change takes effect. Page numbers are invalid.
  Group names and full keys ignore case in chat. XML spelling remains exact.
  Single-key queries and reports give the running value first. For
  example, `Signals.Enabled = true (world)` means the saved switch
  is on and running. `Director.RunIntervalTicks = 60 ticks (default,
  pending 120 from world)` means 60 until reload. A source change
  alone is marked `pending source`. Temporary director switches are
  identified even when they match the saved value. If a service is
  unavailable, only its saved choice is given.
- **`/sy settings <key> [value]`** shows the value, source and limits.
  Supplying a value writes an explicit override, even for the default.
  **`/sy settings reset <key>`** removes it. For example,
  `/sy settings Spawn.SamplesPerTick 497` changes the budget for the
  next world load. The reply shows the budget that remains active.
  - Saving or resetting `Director.Enabled` also applies the startup
    choice immediately, clearing any temporary switch. If the director
    failed to start, the choice is saved for the next load.
  - Signal ranges and durations apply together on the next 120-tick
    scan. Increasing discovery range can mark sites permanently visited.
  - `/sy settings Signals.Enabled true` turns on signals for connected
    players. Use `false` to disable them or `/sy settings reset Signals.Enabled`
    to remove the override and return to off. A server confirmation
    reports its own state. A client may still be waiting for a retry.
  - `/sy debug on` and `/sy debug off` save `Logging.Debug`. They take
    effect immediately after verification, as does `/sy settings reset Logging.Debug`.
    The reply flags a failed or full world log. Other fields take effect on world load.
- **`/sy theme <id> [seed <n>] [here | at <place>]`** spawns a given theme a few metres ahead
  of the admin, clear of its anchor, or at a place given with the command. An
  optional seed and the exact site let an admin reproduce an earlier
  plan (§5.2) with the same theme, content and terrain.
- **`/sy structure <id> [seed <n>] [here | at <place>]`** spawns a single structure (to test
  offsets), with the pieces its own slots bring. With no theme around it, it takes `Owner`
  and `Loot` (phase 9) from the defaults of its own mod; without an `Owner` there the
  command is refused. Its cluster is recorded like any other (§8), with the structure in
  place of a theme.
- For both:
  - `<id>` is `Mod/Id`, or the id alone when only one mod has it. Case counts, and an id
    with spaces is written in double quotes. An id nothing has is answered with the list of
    what there is, or, for a theme or structure that was taken out at load, with the error
    that took it out.
  - Without `seed` one is drawn. Without a place, or with `here`, the place is ahead of what
    the admin controls (their character or the seat they sit in), the way it faces, 10 m
    beyond the anchor's reach; other pieces of a theme may still come to lie around the
    admin. One who has no place in the world (the server itself, a dead player, one who
    controls nothing) is told to give one.
  - The first reply names what was asked in full: `Farm (ScrapyardExample), seed 110, at
    <x> <y> <z>`, the position with all its digits. A structure in a turned pose is
    `Truck, pose 2 (ScrapyardExample), …`. The same id with that seed and that
    position after `at` gives the same cluster again. A rejection gives
    `not placed: <why>`. A successful job gives one result such as
    `Cluster #7 spawned (16 pieces)`. Partial success reports the actual
    and planned counts, for example `Cluster #7 spawned (15 of 16 pieces)`.
    Follow with the count left out of the plan and the first failure if
    applicable. Zero additions have no cluster ID. Loot follows a few
    ticks later (§7) and is logged separately.
- **`/sy clusters [within <m>]`** lists the live clusters whose centre is within the distance
  of the admin (10000 m when none is given), nearest first, at most 10, one line each: its
  id, its theme or structure, its seed, how many grids its record has and how many of them
  count (§5.1), the distance in whole metres and the bearing as one of eight points of the
  compass, and `placing` while its job runs. `[loot due]` stands right after the id
  from the end of the cluster's job until its loot is through (§7), usually a few ticks.
  The first row gives the live and ended totals (§5.4) and range. Each
  detail starts with `#<id>`. Give the omitted count on its own row.
  A live cluster whose centre is
  not a finite number (only a hand-edited save can give one) lies in no distance: it is
  not in that total, and is named by its id in a line of its own that says so. North is towards the planet's pole at world -Y, east to the
  right of one who faces north: that is where the mod HUD Compass puts its N and its E.
  The game names neither pole north; the choice follows the compass players use (notes,
  *Admin commands*). The server itself, which
  has no place, gets every live cluster without distance and bearing; a player with no place
  in the world gets the first 10 in the order they were opened, and is told why. This is
  how an admin learns a cluster's id, and sees a claim, a split or an end take effect.
- **`/sy repeat <cluster id> [here | at <place>]`** plans and spawns a live cluster's theme,
  or its structure when it has none, again with its seed: at the site its record holds, as
  it was given to the planner, ahead of the admin with `here`, or at the place given. The
  replies are those of `/sy theme`. At its own site with the cluster still standing, the new
  cluster comes into the old: that is what was asked for. The plan is the same again; the
  loot is rolled anew and may differ (§5.2). For an unknown or ended
  ID, the reply points to `/sy clusters` for live IDs. To
  [recreate an ended cluster](Scrapyard-Implementation-Notes.md#recreating-an-ended-cluster),
  use `/sy theme` or `/sy structure` with the original theme or structure
  key, `seed <n>` and `at <x> <y> <z>`. If debug logging was
  on at spawn, check the retained world logs for those inputs.
  `/sy debug on` enables tracing for future spawns. A record whose
  site or centre is not a finite number is refused with a line that says so, wherever it
  is to be placed. A theme or structure the content no longer has gets the lookup's own
  error.
- **`/sy director`** gives the current switch and job count in private
  chat. A second line gives your own status when available, including
  travel and wait times. Distance rounds down until the trigger is met.
  **`/sy director off`** and **`/sy director on`** switch it
  (§5.1) and answer with just `Director off` or `Director on`. Restarting
  restores the saved world setting. In a session whose director did not start, all three answer
  that it is not running.
- **A place** is three numbers, `<x> <y> <z>`, or a GPS entry as the game copies it, pasted
  as it is: `GPS:<name>:<x>:<y>:<z>:` and the colour the game writes after it. The engine reads
  such an entry as the game does: a name of up to 32 characters without a colon, which may
  hold spaces, and three coordinates of digits, points and minus signs. What follows the
  last coordinate is not read. The coordinates are used as written, not rounded. `here` and
  `at` together are refused. The place must be on a planet: within 1000 m over its highest
  ground.

**Compact chat.** Each private message has one `SY` sender and uses
the player's timestamp setting. Single-line answers stand alone. For
multiline replies use a brief heading or useful summary beside the
sender and start each detail on a fresh line. Send progress immediately
and completion separately. Fit whole rows into 1983 UTF-8 bytes including
labels, headings and line breaks. The 16-byte ticket and separator bring the
packet limit to 2000 bytes. Only an individually oversized row loses
its end, on a character boundary with `…`. A detected send failure
before a reply gives one local `Could not send command.` with no retry.
The game's `/timestamp off` and `/timestamp on` control the global
preference. Scrapyard leaves it alone.

**Clipboard reports.** Reports are private. Joining, reading or editing a
single setting, checking director status and failed lookups leave the
clipboard alone. One short HUD message follows the clipboard call.
Paste to verify the result. A new copy command supersedes any pending
copy. An accepted Measure Child or Ground Copy click cancels a
pending report immediately. Parent selection, Ground Refresh and
clicks rejected during the pick cooldown leave it alone.
Repeat the command to retry after an error or timeout. A report
over 240 KiB is refused in full.

- `/sy diagnostics` (alias `/sy diag`) includes active jobs, connected and remembered
  players, theme totals, clusters, pending work, signal delivery,
  per-tick budgets, log health and recent runtime warnings. Theme totals
  count director anchor landings against all selected attempts, including
  jobs in progress. Manual spawns are excluded.
- `/sy content` inventories the final registry, skipped mods, rejected
  definitions and extensions. Counts beside active definitions reflect
  the [resolved content](Content-XML.md#inspect-a-loaded-world).
  `/sy errors` groups load errors before
  warnings and stays in chat when both lists are empty. An admin joining
  a world with startup errors gets a single private hint after validation
  and registration. Warnings alone stay silent. Signals may be off.
- `/sy show theme Farm` includes the anchor and all surviving slots.
  `/sy show structure <id>` includes its placement, processing, loot and
  slots. `/sy show pool <id>` lists entries and weights. Use
  `/sy show slot theme Farm anchor` or `/sy show slot structure <id> 1`
  to isolate a slot. Numbers start at one in resolved order. Qualify
  ambiguous IDs with the mod ID and quote IDs containing spaces.
  See [inspecting XML](Content-XML.md#inspect-a-loaded-world).

**Authoring commands.** The meter and chat support single measurements,
loot rule authoring and Ground inspection.

- **[SY Authoring Tool](Content-XML.md#use-the-sy-authoring-tool).**
  An admin can request one non-craftable meter with `/sy tool`.
  Creative admins can equip it directly. Hide the menu entry from
  non-admins and check permissions independently of possession.
  Reload cycles Measure → Loot → Ground → Measure. In Measure, left-click
  the parent in Parent mode, then each child in Measure. Right-click
  switches modes. Shift + RMB cycles Auto, Fixed and Ground for that
  parent. Chat and the tool share the selected parent. Support determines
  placement only. The strip shows the next action and the details
  panel shows the result. Re-equipping restores the mode without
  repeating an action. All three tools pause during native grid paste.
- **Measure** one piece relative to another. Exportable pairs return
  a paste-ready `Pinned` element. Fixed placement uses `Offset`, `Forward` and `Up`.
  Ground placement uses `OnGround="true"`, horizontal `Offset` and `Yaw`.
  The [geometry and XML export](Scrapyard-Implementation-Notes.md#phase-11-task-7-relative-placement)
  and [live selection](Scrapyard-Implementation-Notes.md#phase-11-task-8-live-selection)
  are implemented. The local host can call the same world service
  directly in offline and online worlds. Guests need a current session
  on the server. [Task 9](Scrapyard-Implementation-Notes.md#phase-11-task-9-measurement-delivery)
  uses the active camera for each chat pick. Use `/sy measure parent`,
  `/sy measure [ground | fixed]` and `/sy measure clear`. Both picked
  roles support `as <structure>`. Hand-built groups can supply one pin
  before either structure exists in content. Each client validates
  the returned roles and placement, then formats eligible XML locally.
  Only the latest copy request across reports and measurements can
  write to that client's clipboard.
  A current ground measurement describes a new layout. For each pose,
  add its signed effective box minimum Y along the piece's Up before
  selecting the surface and projecting onto the map. This reverses
  the box contribution to standing height, including an authored
  vertical pivot offset. A known standing layout already supplies the
  full lift. A previous terrain fit, burial, ground offset or fixed
  ancestor's frame can still change the original map offset.
  - *Handheld selection.* Cycle between Parent and Measure.
    Select the hangar as the parent, then measure the car. The parent
    stays selected for subsequent children.
  - *From a grid to a piece.* The nearest unambiguous grid hit is
    enough for measurement. Name the block at the hit, also for
    block-specific tools. Blocks without collision do not stop the ray.
    Never look past a closer obstruction. A grid selection is extended to
    every grid mechanically joined to it (rotors, pistons, hinges, wheels). Connectors and
    locked landing gear don't join pieces, so a car parked with its gear locked to the floor
    is its own piece.
  - *Placement mode.* If the child contains any static grid or its
    resolved structure requires static placement, `/sy measure` chooses
    ground placement immediately and explains why. Reject explicit
    `fixed` for that child. A station qualifies even when the selected
    block is on a moving subgrid. For a fully dynamic child the server
    checks up to 24 separate columns. Each samples the underside from
    below and looks down for external support, ignoring the whole child.
    Require two independent contacts and no unresolved columns. The
    contact limit is 100 mm with 3 mm of uncertainty on either side.
    A detected grid or terrain overlap deeper than that band makes
    the column uncertain even when a lower surface is in range.
    Terrain support selects ground-relative placement. A grid floor or
    vehicle bed selects fixed placement relative to the chosen
    parent. Chat explains the choice. Mixed or uncertain support keeps
    the parent and clipboard intact and prompts the author to use
    `/sy measure ground` or `/sy measure fixed`.
  - *Each piece's frame* (§4.2). A piece the engine spawned and still tracks is found in the
    cluster table by its grids' entity ids (§8): the entry names its structure and each
    grid's index in the prefab, so the measurement reference can be verified and the definition's
    frame is used, overrides included. A piece that was pasted or built by hand, or one the
    engine no longer tracks (§8), supplies live geometry. With a
    named structure, use its overrides and determine orientation
    before excluding helpers from the bounds and pivot. Keep physical
    support and grid membership intact. Warn about differences from
    the processed prefab. A parent name match is advisory only.
  - *Independent prefab groups.* [Task 8a](Scrapyard-Implementation-Notes.md#phase-11-task-8a-static-measurement-references)
    recovers a tracked building's authored frame from the surviving
    static grid with the most known blocks after processing. Ties
    keep prefab order. The planner still uses the original pivot
    and box. A detached fragment with no original grid index cannot
    supply the frame. Aim at the original section of the bridge. Warn that its other groups return to their prefab positions
    on spawn, even if the author has driven them away. A wagon included
    in the prefab can be measured separately. It has no slot of its own.
    If either side is such a group, show values only and leave the
    clipboard untouched. To export, split the prefab into structures,
    reload, spawn and measure again. A separately spawned vehicle parked
    inside the building remains exportable.
  - *Poses.* A tracked piece is read as the piece as built, since its record
    doesn't say which pose it drew. Where its structure has a turned pose,
    warn in the chat, the panels and the labels to check that this one
    stands as built, and still export the pin or the offset.
  - *Feedback.* Draw both boxes in distinct colours and mark their
    bottom faces. Label the grids **Parent** and **Measured** on
    screen. Show the grid hit and, when
    different, the grid supplying the frame. Keep the parent visible
    while selected. The measured target and values expire together.
    Keep the details in place when the meter is put away, including
    the owning structure and reason for a measurement-only result.
  - *Output.* Copy one valid placement for an exportable pair to the requesting admin's clipboard.
    Measure the child at rest. Fixed mode preserves its full relative
    pose. Ground mode preserves horizontal offset and yaw while the
    terrain determines height and tilt.
  - *[Clipboard precision](Content-XML.md#precision-of-copied-pins).*
    Validate the full pin first. Only the client tries a shorter copy
    for chat and handheld Measure. Use up to three decimal places for
    offsets and four for direction components and yaw. Reconstruct the
    placement with the content reader and planner. Allow 1 mm per
    offset component. For Fixed pins, limit total rotation and local
    heading changes to 0.005° each and preserve the choice of heading
    axis near vertical. Keep the existing Ground yaw check. Fall back
    to the full XML if any check fails or the text is no shorter.
    Measurements, network values and `GroundOffset` remain unchanged.
- **show:** print an item's final values and where each came from (item, profile, mod defaults
  or engine default)
- **[Single measurements](Content-XML.md#measure-an-original-build).**
  Paste one pin into the intended slot before measuring another child.
  For a line, measure the first panel and specify `Direction` and the
  edge gap using the existing line rules (§4.2).
- **Ground contact.** [Ground](plans/2026-12-18-phase-11-task-13-ground-contact.md#using-the-authoring-tool)
  predicts standing height for a trial `GroundOffset` without moving
  the piece. The HUD shows the draft and Copy rechecks it on the server.
  After `/sy ground copy` sends the attribute to the clipboard, private
  chat shows the exact XML and asks the admin to paste to verify it.
  The client draws the selected group’s live cell bounds, the
  predicted planner bottom, terrain samples and signed extrema. Each
  wheel leader ends at a verified support hit. A lost deck hides its
  own markers. Movement of the
  selected piece hides the prediction until a fresh check. See
  [Preview a GroundOffset](Content-XML.md#preview-a-groundoffset).
- **[Loot authoring](Content-XML.md#check-loot-rules).** Right-click
  cycles Inspect, Preview and Overlaps. Left-click acts on the aim.
  The meter and `/sy loot` commands share the following operations.
  - `inspect` copies one validated `<Block>` selector for the aimed
    inventory block. An empty subtype gives a type-only selector.
    Warn that it matches every subtype. Keep the warning outside XML.
  - `preview [rules]` evaluates each rule against the same initial
    candidates using the comparisons in §7. Count each inventory
    block once per matching rule. Show unmatched blocks, single
    matches and overlaps. An earlier rule may skip a block that a
    later rule can pick. No preview reads items or rolls loot.
  - Tracked pieces use their effective rules and include tracked
    split parts. Report claimed grids separately. For an untracked
    build choose rules with the wheel or name them in the command.
    Check just the aimed mechanical group as unprocessed and unclaimed.
  - Switching to Overlaps filters the retained scan to blocks matching
    several rules. Keep the totals. A click or `overlaps [rules]`
    requests a fresh scan. `clear` cancels Loot work independently
    of the Measure parent, Ground draft and clipboard.
  - Keep results private. Show handheld messages on the HUD and typed
    messages in private chat. A visible result remains available while
    valid. Release it after 3,600 consecutive hidden updates. See
    [work limits and private delivery](Scrapyard-Implementation-Notes.md#work-limits-and-private-delivery).
- Reload content without restarting the session if supported (§12).

The [prefab processing preview](plans/2026-12-09-roadmap.md#optional-prefab-processing-preview)
is optional after release. Processing at spawn remains as described in §6.2.

**Logging.** The game log retains startup information, validation
problems, operational warnings and errors. The server keeps this load
and the preceding load in world storage, alternating `Scrapyard-A.log`
and `Scrapyard-B.log`. Each file has a 4 MiB limit with 512 KiB reserved
for errors. A failure disables the sink and warns in the game log.
The saved debug preference survives a logging failure.

Enable debug before a placement to trace the player, job, theme, seed,
rejection counts, chosen site and outcome in the world log. Debug is
off by default. Check `/sy diagnostics` for the active file, bytes used
and omitted lines. Headers and errors flush immediately. Routine
messages flush every 300 simulation ticks and on graceful unload.

## 10. Performance budgets

| Item | Budget (default, configurable) |
|---|---|
| Director run | every 60 ticks, at most 4 players per run (§5.1) |
| Work on sites and plans | 500 samples per tick (see below), one budget for the director's jobs and the plans of admin commands: the director is given all of it, the spawn runner's plans what it left |
| Placement jobs in flight | 1 server-wide (`MaxSpawnsInFlight`); admin commands' jobs are not counted |
| Grid creation | 1000 blocks started per tick, over all spawn jobs; a piece's grids always together |
| Grid queries | one sphere query for nearby grids per candidate, and one more with the plan |
| Clusters | per area only (`MaxClustersPerArea` within `AreaRadius`, §5.1); no global cap |
| Prefab parsing | once at session load, then again in the background per spawn (§6.1) |
| Loot filling | 25 units per tick over all clusters (`ContainersPerTick`; 0 turns loot off): a unit is a piece begun (its blocks listed and rolled) or a block the roll picked (§7) |
| Signal discovery | every 120 simulation ticks, at most one distance check per live player and undiscovered cluster pair (§8a) |
| Signal delivery when connected | share the discovery sample, select once and filter by range per registered live player. Up to 64 × 4096 bytes per set, refresh after 1800 ticks (§8a) |

The engine runs nothing per grid per tick after spawning, but for the first ticks of a loose
piece that waits for its ground (§6.1); there's no AI and there are no
triggers. The grids themselves still cost the game what any grid costs. In particular, every
dynamic grid keeps the planet's physics active around it for as long as it exists, so the number
of dynamic pieces left in the world matters more than the number of static ones. Everything heavy is spread over ticks. Background work is
allowed only for pure data work, such as copying and processing prefabs, never for anything that
touches the live game.

**What planning costs,** measured on the test server with the example content on EarthLike
(one run per job, the planner alone, without the director's checks):

| Job | Terrain samples | Time |
|---|---|---|
| Farm, planned (3 jobs) | 87 to 179 | 0.14 to 0.34 ms |
| Works, planned (3 jobs) | 426 to 1569 | 0.15 to 0.65 ms |
| Paddock, planned (3 jobs) | 119 to 145 | 0.08 to 0.12 ms |
| any theme, anchor refused at all 8 headings | 49 | 0.02 to 0.03 ms |
| rolling the content | | 0.003 to 0.010 ms |

- A terrain sample alone costs 0.11 µs. Most of a spot's time is the map work: the search
  for the spot and the gaps to the pieces already placed. All in, a sample stood for 0.35
  to 2.3 µs in these jobs.
- The budget is counted in samples because they are simple to count and no job is decided
  by it. It is a soft limit: a step tries one spot at least and stops after the first that
  reaches the budget, and a spot that took no sample counts as one.
- **Proposed default: 500 samples per tick,** by the figures above 0.2 to 1.2 ms. Every
  example job but the largest then ends within one tick, and that one within four.
- A rejected candidate is cheap (one tick). The expensive job is the one that plans: on
  EarthLike most candidates fail at the anchor.
- Content can make a job far more expensive. Required Scatter slots inside each other
  multiply their tries, 8 × 8 spots for two levels (§4.2 `Required`). A job made up for a
  review, with three levels of required slots on ridged test ground, took 94,681 samples,
  against 2,665 at most without nested required slots. At 500 a tick that is 190 ticks, a
  little over three seconds at 60 ticks a second. Its time in the game was not measured.

**What the director costs,** measured on the test server with the settings as shipped and
the example content on EarthLike, an empty server with made-up players (the notes,
*Director*, have all of it):

- **How the work is counted.** A candidate costs 1, its ground point; a plan costs its
  spots, a spot its samples and 1 at least; an evaluation costs the one ground sample of
  its area count, which is taken whatever is left. A job's step does one thing at least,
  so a tick can go over the budget by one spot and by those samples; what the director did is taken from what the
  spawn runner's plans get in that tick. A job in flight is looked at in every tick,
  whatever is left of the budget.
- **A job** lasted 6 to 29 ticks from its start to the slot being free when it spawned, and
  10 when it found no site. At the first use of a theme it took up to 51. A spawn alone, from
  the hand-over to its end: 4 to 23 ticks, up to 48 at a first use. With a run every 60 ticks a
  job held the one slot for 19 to 38% of the time, which is why `MaxSpawnsInFlight` stays 1.
  These are eight passes in four runs with 96 candidates.
- **Finding a site.** Of 100 places spread over the planet 90 found one, after 1 to 90
  candidates (9 in the median); 10 found none, each time for the ground at all 96. With the
  24 candidates of the first version it was 71 (the notes, *Finding a site*).
- **Game thread,** measured on 22 and 23 December 2026. An update of the director that stepped a
  job typically took 0.28 to 1.45 ms in 30 runs with 24 candidates, 0.33 in the median, and 0.32
  to 0.61 ms in four runs with 96. So there is no sign that 96 costs more for each update. A job
  takes more of them (the notes, *Finding a site*). Single updates
  took 5 to 22 ms with either limit, not explained. An update that only evaluated players took
  0.01 to 0.05 ms. The first job step of a session took 50 to 121 ms, the first use of the code. Of
  the job steps' time about a third was the terrain. What reading real players costs is not in
  these figures.
- **The first grid** came usually 2 to 7 ticks after the plan was handed to the spawn runner,
  up to 19 at the first use of a theme.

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
| Train bridge/ballast extra-track spawns | Line slots on those structures, so the track continues end to end (today they are plain 50–100 m scatters, not aligned) |
| `Position.Y` in spawn groups | `GroundOffset` on the structure, recomputed by the conversion, see §4.2 |
| Dummy Grid and Dummy Grid x100 | `NothingWeight` on pools, set to today's **actual** odds or chosen anew |
| Spawn group `Frequency` | Pool entry `Weight` |
| Variant sets (Rail Ballast 1A–D) | A pool of four structures |
| Loot group and loot profiles | One loot rule set, using the same container types |
| Cluster Core, Remote Controls, `DeleteThisBlock` blocks | Gone. `StripLegacyHelpers` removes them at spawn, after the Remote Control has been read for the piece frame. |
| `SCRAP` faction definition | Gets `<Type>None</Type>`, `StaticReputation` and `StartingReputation` (§6.3) |

Known issues in today's content to decide on during that conversion:
- eleven prefabs take their orientation from a different block than today, because the engine
  asks the main grid first (§4.2) and the game took a working cockpit on a subgrid: Tower
  Crane #02 to #08 (facing off by 48° to 163°), Excavator #03 (35°), Rail Ballast 3B (90°),
  Rail Bridge 3B (180°) and Warehouse #01 (same facing). Up is the same within 1°. Offsets and
  slots that depend on their facing are worked out anew. The eleven were found by a script
  over the files that estimates whether a cockpit works from its build values; the conversion
  confirms them with the game's own test
- the two missing spawners (VehiclePlaneSecondary, WarehouseSecondary): decide what they should
  have placed
- excavators using the service-station behaviour (car and dumpster attached)
- odds that differ from what the lists suggest

## 12. Left to the builder

- Default values for all distances, densities, timings and budgets, tuned in game. The
  director's are first values (§5.1). Asked and not changed: whether a failed attempt
  should wait less than the minute of `RetryDelayTicks`.
- Water-mod support. Optional for the first version. It offers what MES offers for its
  planetary installations. When the water mod is loaded, a theme says where it may stand,
  any combination of three; with more than one, a site that fits any of them passes:
  - **On land**, the default and the only one a theme has unless it asks for more: the
    site is not under water.
  - **On the water surface**: the pieces are placed at the water's height instead of the
    ground's. The ground's material and slope don't matter there.
  - **Under water**: the site is on the sea floor. The usual ground checks apply there.
  - **Water depth**, a smallest and a largest (default: from 0, no largest), for the surface
    and the sea floor alike. The depth is checked at every point the ground checks sample
    over the footprint, not at the centre alone.
  - **Water coverage**, a smallest and a largest share of water in the area around (0 to
    1, default: no limit). MES samples it at 12 distances 1 km apart in several directions
    around the player. A theme that can only stand on or in water also needs some water
    near: MES asks for a share of at least 0.1.
  - **Static or not:** MES makes every land and sea-floor installation static and leaves a
    surface one dynamic, so that it floats; in this engine a piece is static or dynamic by
    its prefab or `ForceStatic` (§4.2, §6.1), so what a floating piece needs is decided
    when it is built.
  - The names in the content files are decided when it is built. In MES they are
    `InstallationSpawnsOnDryLand` (default on), `InstallationSpawnsOnWaterSurface`,
    `InstallationSpawnsUnderwater`, `MinWaterDepth`, `MaxWaterDepth`, `MinWaterCoverage`
    and `MaxWaterCoverage` (`Spawning/Profiles/SpawnConditionsProfile.cs`, used in
    `Spawning/PathPlacements.cs` and `Spawning/SpawnConditions.cs` of the MES reference;
    `CanSpawnUnderwater` and `MustSpawnUnderwater` there are for ships and creatures). The
    water mod's API is reached by mod message 50271; MES has a copy of its client
    (`API/WaterApi.cs`), with `HasWater`, `IsUnderwater`, `GetDepth`,
    `GetClosestSurfacePoint` and `SphereIntersectsWater`.
- ~~Clearing trees under a spawned piece.~~ Built (§6.1). Bushes stay on purpose. Not built:
  loading the ground under a building that spawns alone, and clearing on a client that
  already has the ground.
- Site checks for ground that players dug (§5.2). The game can be asked for the material
  and the filled share of a box of ground; no check uses it.
- Admin command syntax, for the commands not built yet. The commands built so far set the
  pattern (§9).
- Whether content can be reloaded without restarting the session. A
  reload would have to account for running placement jobs, queued
  loot, existing tracked clusters and signal selection.

## 13. Extension points (for future features)

- **Conditions:** typed condition classes in a registry, evaluated with a context in two stages,
  and usable on themes, pool entries and slots (§4.3). As built only the first stage
  exists, asked of the planet.
- **Site checks:** one class per reason a cluster can't be at a place (`ISiteCheck`, §5.2):
  players, clusters, grids and safe zones now; water, dug ground or a site-stage condition
  later. A new check is added to the director's list and changes nothing else; its name
  appears in the job's line when no site was found.
- **Placement modes:** Scatter, Pinned and Line now; later, for example, a line that curves or
  follows a contour, or "on top of a parent surface". Each mode is its own element in a slot,
  so a new one changes neither slots nor profiles.
- **Prefab processors:** strip now; damage, colour and decay later (§6.2).
- **Post-spawn steps:** tracking, loot and signals now; events, beacons or encounters later.
- **Cleanup:** an external cleanup can't tell a Scrapyard grid by anything on the grid
  (§8). It goes by the owner faction the content gives its themes (§6.3). The engine's
  variable `Scrapyard.Table` (§8) names the grids of every live cluster by entity id, in the
  engine's own text format, but it is only as new as the last save of the world. A live
  answer needs the public API below. The table treats a cluster as a unit, so an in-engine
  cleanup can replace the plugin later, without changing content.
- **Content schema versioning:** a `SchemaVersion` attribute on the manifest from day one, so
  content can be migrated later.
- **Spawn sources:** the ambient director (§5.1) is one source of spawn requests. Deferred sites
  (§14) are another, and starter help (§15) a third. A request can name a specific theme and
  its own distance range. Site choice (§5.2), planning (§5.3) and the pipeline (§6) take requests from
  any source.
- **A public API for other mods:** later, over mod messages, designed for real users: spawn a
  theme at a position, list clusters, be told when a cluster spawns or ends. It is not built
  for the tests (§13a); when it exists, a few tests use it the way an outside mod would.

## 13a. Project structure and testing

**Four main mods.** Each lives in its own folder under `mods/`.
Keep standalone development probes under [tests/probes](../tests/probes).
`ScrapyardSignalProbe` and `ScrapyardAuthoringProbe` each have their
own project for whitelist checks and run in disposable worlds.

- **The core:** the engine. It contains no content and no test code.
- **The example content mod** (§2): a few real prefabs from today's Scrapyard with their
  container types, one base-game prefab named directly for the vanilla convention, and content
  files that use every feature of the first version.
- **The example add-on:** a second, small content mod that extends and replaces content of
  the first, so that what one mod may do to another's content is tested with real files.
- **The testing mod:** the core's script source plus in-game tests, compiled as one mod.

Project files, the unit test project and tools sit outside the mod folders, so only what the
game should see is linked in. The core provides `/sy structure` and the
[authoring tool](Scrapyard-Implementation-Notes.md#install-the-sy-authoring-tool).
The test mod links its definitions, model and textures as well as scripts.

**The testing mod is the core plus tests.** The game compiles every script file of a mod into
one assembly, and mods can't call each other's code. So the testing mod's script folder holds
a link to the core's script folder (the same files, not a copy) and a folder of test scripts.
A test world loads it in place of the core. The tests then call the engine directly, and the
core needs no test interface. Two rules follow:
- The core never depends on its own mod name or folder, for storage paths or anything else, so
  it behaves the same when compiled as the testing mod.
- The game follows the directory junction to the core scripts. The
  [testing notes](Scrapyard-Implementation-Notes.md#testing-and-tooling-design-13a)
  record the assembly names and the server setup.

**Built to be tested.** The core is split so that most of it runs without the game:
- *Pure logic:* reading and validating content, resolving profiles and defaults, rolling
  content, planning geometry (footprints, distances, lines, ground height), the travel rule,
  counting and cluster lifecycle, loot and datapad selection. It reaches the game only through
  small interfaces: terrain height and gravity at a point, time, prefab data. Random numbers
  are .NET's own generator, started from a seed (§5.2).
- *Game adapters:* thin code behind those interfaces, plus what can only be done in the game:
  measuring real prefabs, spawning, tracking grids, inventories, saving, messages to clients.

**Three layers of tests.**
1. *Outside the game.* A normal test project compiles the pure logic from the same source
   files and runs it against fake terrain and fixed seeds. This is the bulk of the
   tests and runs on every change. A few plans are recorded as text, in the unit tests and
   for the in-game case, and compared on every run: a change in the order of random draws
   or in a rule shows there first. A small tool beside the tests (`projects/PlanPicture`)
   draws the plans of a theme from above, one cell per seed, to look at what the planner
   does without starting the game.
2. *In the game, by the testing mod.* Scripted scenarios for what needs the real game:
   measuring real prefabs, terrain sampling, spawning a structure and a theme, heights on a
   slope, tracking, loot, save and reload. Results are written to a file in the mod's storage,
   so a run can be checked without watching the game. Save and reload are tested over two
   sessions of the server: the first session's last test saves the world, and the second
   session is started on that save and checks what came back.
3. *Driving the game.* The automated runner starts the Torch dev server
   twice, collects results and fails on engine errors in the game log.
   Player checks use the stock client in single player or on a separate
   loopback server with Unlisted test items. Phase 10 verified signal
   drawing without a client plugin. The game's own editor link on local
   port 13000 carries messages for Keen's editors and is unused.

**A planet far from the origin.** Near the origin a `float` holds a world position to a few
millimetres. At 1,000 km it has steps of 6 cm, at 10,000 km of 1 m. A place where the engine or a
game call it uses turns a world position into a `float` works near the origin and goes wrong only
far out. Two sets of tests look for that since phase 11a:
- *Unit tests:* the planner, the director, the tracking, the signals, the commands and the
  authoring tools run near the origin and moved by about 10,000 km on each axis. Results must agree
  within a millimetre and decisions exactly. Each test also rounds one input to `float` and must
  then see a difference.
- *In-game tests:* `Run-Tests.ps1 -FarPlanet` moves the test world by the same offset and runs
  every case. Two cases compare terrain, pieces and sites with figures recorded at the origin,
  also after a save and reload.

See the [notes](Scrapyard-Implementation-Notes.md#far-from-the-origin-phase-11a) for the results
and for the places no test would see.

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
   - The cluster is recorded like any other (§8), and its record holds the deferred site id.
4. **Expired.** Never-visited sites expire silently after their time limit. There's nothing to
   clean up, because no grids exist.

**Open for later design:**
- Whether any player can trigger the site, or only the finder or their faction.
- Whether a lead site can itself contain a lead (chains).

**The GPS comes from the datapad itself.** The datapad's text contains the site as a GPS
string, and the game's datapad screen lets the player create the GPS from it. The engine never
writes to players' GPS lists.

## 15. Planned feature: starter help

Not in the first version, but the first version must not block it.

**Idea.** The first time a player has landed on a planet, some scrap appears around them, and
they are given a datapad with the location of another site. A new player then has something to
salvage at once and a place to go next.

**How it would work**
1. **Trigger.** The engine notices a player who is on a planet's surface for the first time in
   this world: within gravity, close to the ground and no longer falling. It keeps a small
   record per player, saved with the world, so the help is given once.
2. **Starter scrap.** It sends a spawn request for a starter theme near the player. This is a
   third source of spawn requests, beside the ambient director and deferred sites (§13). The
   request names the theme and its own distance range, and skips the director's eligibility
   rules (travel distance, per-area limit). Site choice, planning and the pipeline are the
   normal ones.
3. **Datapad.** The player receives a datapad whose entry carries a lead (§14), so a deferred
   site is reserved and its GPS string is in the text. The datapad goes into the player's own
   inventory. If it doesn't fit, it goes into a container of the starter scrap.
4. **Content.** The content mod names the starter theme (or pool of themes) and the datapad set
   in one place. A mod that names none gives no starter help.

**What the first version must not block**
- Spawn requests can come from any source, name a specific theme and carry their own distance
  range (§13).
- A datapad entry can be turned into an item outside loot filling, so it can be handed to a
  player as well as put into a container (§14).
- The world's save can take per-player records next to the cluster records (§8), as a text
  of their own in a variable of their own. The first version saves none: the director's
  records (§5.1) are of the session.

**Open for later design**
- What counts as "landed": a respawn pod touching down, the player leaving the seat, or the
  player standing on the ground.
- How close the starter scrap may appear. Ambient spawns keep out of the player's sight; here
  the scrap is meant to be found at once.
- Once per world, or once per planet.
- Whether it applies on servers, and whether an admin setting turns it off.
- What happens when several new players land close together.
