# The authoring tool and measuring

What was learned about the authoring tool as an item in the game, about measuring one piece from another, about finding
what a build stands on, and about the tool's previews, panels and modes, with Ground and Loot. How an author uses all
this is in the wiki under [Measure a build](../../wiki/Measure-a-build.md), what it is for in the
[design](../Design.md#10-configuration-and-admin).

What was read in the game or seen by a player was so in version 01_211_019 for the tool's item, the delivery of results
and everything from [Previews of a measurement](#previews-of-a-measurement) on. For the other facts about the game the
version wasn't noted.

- [The tool's item](#the-tools-item): [definitions](#definitions-of-the-item), [who sees it](#who-sees-the-tool),
  [giving it out](#giving-the-tool-out), [its controls](#reading-the-controls)
- [Measuring one piece from another](#measuring-one-piece-from-another): [frames](#frames-and-the-reference-grid),
  [fixed pins](#fixed-pins), [ground pins](#ground-pins), [the shared map](#when-two-pieces-share-a-map), [writing the
  XML](#writing-and-checking-the-xml), [tests](#what-tests-the-export)
- [Selecting live builds](#selecting-live-builds): [owner](#who-owns-a-selected-parent), [ray](#the-ray), [what a piece
  is](#what-belongs-to-a-piece), [watching](#watching-the-parent), [limits and cost](#limits-and-cost-of-a-pick)
- [Prefabs with a static grid and several groups](#prefabs-with-a-static-grid-and-several-groups): [three choices of a
  grid](#three-choices-of-a-grid), [groups](#finding-the-groups), [fragments](#fragments-of-the-static-grid), [measure
  only](#measure-only)
- [Delivering a result](#delivering-a-result): [host and guests](#host-and-guests), [queue](#queue-and-time-limits),
  [matching a reply](#what-a-reply-has-to-match), [a lost parent](#when-a-parent-is-lost),
  [clipboard](#clipboard-and-chat)
- [What a build stands on](#what-a-build-stands-on): [two parts](#rays-alone-cant-decide),
  [positions](#where-the-survey-looks), [casts](#the-casts), [when a contact counts](#when-a-contact-counts), [other
  surfaces](#other-surfaces-near-the-build), [terrain below a deck](#terrain-below-a-deck),
  [trials](#how-well-it-works), [cost](#budget-and-cost), [changing it](#how-to-test-a-change-of-the-survey)
- [Previews of a measurement](#previews-of-a-measurement)
- [Alerts and private replies](#alerts-and-private-replies)
- [Wheels](#wheels)
- [Clearance below a tilted build](#clearance-below-a-tilted-build)
- [Measuring with a definition](#measuring-with-a-definition)
- [Clipboard precision](#clipboard-precision)
- [Panels](#panels)
- [Controls](#controls)
- [Ground](#ground)
- [Loot rules in the tool](#loot-rules-in-the-tool)
- [Which block a hit belongs to](#which-block-a-hit-belongs-to)
- [Which builders a pick reads](#which-builders-a-pick-reads)
- [What a pick costs](#what-a-pick-costs)
- [Grids out of range](#grids-out-of-range)
- [Left on purpose](#left-on-purpose)

## The tool's item

### Definitions of the item

The definitions are in `Data/Authoring/SYAuthoringTool.sbc`.

- **The subtype is `SYAuthoringTool`** for the physical item (`PhysicalGunObject`) and for the tool in the hand
  (`HandToolBase`). Both must be the same.
- **The grip in first person comes from two animation layers of our own,** in `SYAuthoringToolAnimation.sbc` beside it:
  the right arm with the game's clips for one hand, by look and crouch, and the fingers. In third person the game's own
  movement is left as it is. The game puts them on its controllers `Default_Astronaut` and `Default_Astronaut_Female`.
  A character of a mod with another controller holds the tool without them. The grip of the male body was seen by a
  player. The clips of the female one were compared with the game's controller.
  - *How they are merged* (read, `MyAnimationControllerDefinitionPostprocess`): by the names of the layers and state
    machines. A new name is added at the end, a known one replaces the other. So ours start with `SYAuthoringTool`. The
    paint gun of the Workshop does the same, and its layers and ours don't touch each other.
  - *When they act:* `MyCharacter` sets an animation variable with the subtype of the hand item, in lower case, to 1
    with the tool in the hand and to 0 without. The layers wait for `syauthoringtool` and `firstperson`.
  - *A state without a clip* lets the layers below through.
  - *The head isn't in the masks.* The layer `CrouchCamera` of the game lowers `HeadDummy`, and a layer that comes after
    it would undo that.
  - A mod may not read a controller. So the test host looks at the stop of the suite whether both have the layers.
- **Two simpler ways were tried.** With a pose from the data alone the fingers hung loose while walking. With the
  animation alone the tool was missing in first person.
- **The item and the hand item find each other** in both directions, with empty lists of primary and secondary actions.
  No blueprint makes it, so it can't be crafted. Seen on an offline Torch with a test item.
- **The mod ships its own icon.** With the icon of the game's datapad the client was fine, but the dedicated server's
  installation doesn't have that texture and reported a mod error.
- **Keep the paths** of the two files in `Data/Authoring`, `Models/SYMeter.mwm` and the four `Textures/SYMeter*.dds`.
  The client loads an asset only once. So with a missing icon or a pale model, look at the copied textures and restart
  it.
- The test world loads `ScrapyardTests` instead of the core. `tools/Link-Mods.ps1` links the same definitions, models,
  textures and scripts into it.
- **The toolbar's categories are merged by `Name`,** with `ItemIds.UnionWith`. So a category of ours with the name of
  *Character Tools* or *Character Items* adds our item and keeps the game's. The tool is in both, as is the game's own
  welder. A test item wasn't found under *Character Tools* before both were extended.
- **Model and textures** are made with `tools/AuthoringTool/Build.ps1`, which needs Blender and the game's tools. The
  scale on the back is a fixed picture and shows no reading. The colour mask must stay empty on every visible surface,
  or the player's armour colour paints the tool.

### Who sees the tool

- **The game has no check for admins here.** Browsing a category and searching by name both go through
  `MyGuiScreenToolbarConfigBase.AddToolsAndAnimations`. Its filter for physical items refuses a definition that isn't
  `Public`. Then it looks at the inventory and at creative mode only to say whether the entry can be used. Read in the
  game's code.
- **So the client changes `Public` on its own copy of the definition,** by whether the local player is an admin. The
  definition manager and the toolbar's list hold the same object, so one change is enough. The list is built when G
  opens: open it again after a change.
- **Seen by a player:** on a dedicated creative server a player without admin rights found the tool neither in
  *Character Tools* nor by searching for it, while the welder was there. With the admin's view restored it came back.
- **The definition must be `Public` on the dedicated server and while a world loads.** `MyToolbarItemDefinition.Init`
  refuses a definition that isn't, and the saved slot of the toolbar is lost. The first update of the mod is too late to
  correct that. So the client hides the item only while the world runs, and sets it back at unload.
- **Admin rights reach a client a moment after joining.** In one run the client saw none at first and recognised its
  admin 62 ms later. So the check is made in every update, not once at the start.
- **Hiding is no protection.** An old shortcut or a tool handed over still puts it into the hand. The server checks the
  rights at every action, whatever is in the inventory.

### Giving the tool out

- `/sy tool` asks `CanItemsBeAdded` before `IMyInventory.AddItems` and counts the item afterwards. Only the count shows
  that it arrived. Granting and equipping it were seen by a player in Survival too.
- In creative mode the toolbar equips the tool without an item in the inventory. So an equipped tool says nothing about
  the inventory on the server.
- The tool in the hand is known by the `SubtypeName` in the object builder of `IMyCharacter.EquippedTool`, which is an
  entity.

### Reading the controls

- **The game blocks its own Reload action while this item is in the hand,** as the item can't be reloaded.
  `IMyInput.IsNewGameControlPressed` looks for blocked controls, so it never reports it. The tool therefore reads which
  keys and which mouse button are assigned to `RELOAD` (`GetGameControl` with `MyStringId.GetOrCompute("RELOAD")`) and
  asks for those directly. It doesn't change the player's controls. Read in the game's code and seen by a player.
- **The assignment is read at every sample of the input,** as it can be changed while the tool is in the hand. The hint
  on the strip comes from the same reading.
- `IMyGui` tells whether the chat is open and whether the cursor is visible.
- The maintainer wants the panels to stay on show while the chat is open. The keys belong to the chat then.

## Measuring one piece from another

What a pin is, stands in the [design](../Design.md#42-definition-types). The code is in `Engine/Authoring`: `PiecePose`,
`MeasuredPin`, `GroundMap` and `PinXml`. None of them reads the world.

### Frames and the reference grid

- **A `PiecePose` is a measure, the index of one of its grids and that grid's place in the world.** From these the frame
  of the piece is worked out. The game's maths uses row vectors, so `gridWorld = ToPiece * world`, and the frame is
  `inverse(ToPiece) * gridWorld`.
- **Rotate the small offset of the pivot before subtracting it,** and take the difference between two pivots before
  turning it into the parent's axes. Both keep the precision far from the world's origin.
- **The grid that gives the orientation can be another one** than the reference. Each grid has its own `ToPiece`, so any
  of them leads to the same frame.
- **For a piece that was just built,** `BuiltPiece.Reference` counts the grids that were built. `PrefabIndex` turns it
  into the index in the prefab. The two differ as soon as processing leaves a grid without blocks.
- **A frame is refused** if it isn't finite, isn't affine, is mirrored, scaled or skewed, each beyond a tolerance of
  1e−5. Smaller drift is put right, and Up wins over Forward, as in `PlanJob.Local`. `CreateWorld` alone would hide a
  mirrored or skewed frame.
- **Any static grid in the piece asks for ground placement,** also when only the measure (`PieceMeasure.HasStatic`) or
  the definition says so. That is a rule for the child. A static parent can carry a mobile child with a fixed pin.

### Fixed pins

- A `Forward` that points straight up or down is legal in a fixed pin.
- **Such a pin can turn what stands on the ground further down the chain.** The planner takes the heading of a fixed
  piece from its `Forward`, seen from above. If that is shorter than 0.05 (`PlanJob.NoHeadingLength`), it takes `Up`
  instead. Rounding to floats can carry a value just below the limit over it.
- `MeasuredPin.Fixed` takes the nearest ancestor that stands on the ground as a third argument. With it the export
  compares the whole turn before and after reading the XML, and refuses a change over 1e−5. **A live measurement doesn't
  know that ancestor,** so `SelectionService` never gives it. Only the pose in the parent's own frame is certain then.
  Only tests use the argument.

### Ground pins

**A ground pin isn't a fixed pin without its height.** The parent's tilt would shorten the way over the ground. Both
pieces are brought onto one level plane, the map at the parent's site, along their own verticals. That undoes slope and
curvature just as the planner adds them. For a piece with ground point P (its pivot less the lift along its Up), local
vertical U and `Forward`, on a map with origin O and normal N:

- d = U · N, v = P − O, point Q = v − U (v · N) / d
- F = `Forward` − U (`Forward` · U), heading H = normalize(F − U (F · N) / d)

For parent p and child c:

- R = Hp × N, D = Qc − Qp, x = D · R, z = −D · Hp
- yaw = `Headings.Of`(Hc · R, −Hc · Hp). A turn to the right is 90°, and 360 is written as 0.

It is refused if d is 0.05 or less, and if F is shorter than `PlanJob.NoHeadingLength`, as a piece that faces nearly
straight up or down has no heading. The code never falls back to another mode.

**The lift.** A piece that stands on the ground is lifted along its own Up by `−Box.Min.Y`. On a slope this lift also
goes sideways.

- **`GroundMap.CurrentPose` takes it out** before the planet is looked up and the point is projected. It does so once,
  for the parent and the child each with their own box, also without wheels. Without this, a vertical `Pivot` of 0.5 m
  on one of the two moved the piece by 88.2 mm on a slope of 10°. Tested automatically, not on a slope in the game.
- **Don't limit a negative lift to 0.** The sign is needed.
- **`GroundMap.Standing` is for a layout that is known,** as after a plan. It gets the whole lift of each piece,
  `Bottom − Box.Min.Y`, and doesn't go through `CurrentPose`. Nor does a fixed pin, which stays on the real pivot. Only
  tests use `Standing`.
- **A parent that is pinned to another piece** needs its nearest standing ancestor in `Standing`. The map takes that
  one, and adds the fixed chain in its own plane before it takes x, z and the turn (`PlanJob.PinnedTurn`).
- **What stays open.** If the wheels are turned differently in the saved and the measured build, the piece moves along
  the slope by `half of the wheel's cells × (√2 − 1) × tan(slope)` at worst, 0° against 45°. That is 55 mm at 10° and
  145 mm at 25° for a small 3×3 wheel, 274 and 724 mm for a large one. Swapping the angles or the roles turns the
  direction round. Known from the planner and unit tests, never replayed with physics on a slope.
- **A measurement can't know how the piece came to its height:** a fit to the terrain, a burial, a `GroundOffset` or a
  fixed parent further up. The table of clusters has neither the lift nor the ancestors of a piece. So
  `GroundMap.Current` describes a new layout, on the surface below the parent, from the two pivots as they are. The
  result says that the terrain will set height and tilt again.

### When two pieces share a map

A ground pin is only measured if exactly one planet's gravity reaches each of the two pivots, and it is the same planet
(`SelectionWorld.Map`). With the automatic mode it must also be the body that the survey found under the piece.

- **Neither `PlanetAt` nor the game's `GetClosestPlanet` shows that.** The first picks a winner where two planets reach,
  the second goes by the planets' boxes. So there is a query of its own, `OnlyPlanet`.
- Where the gravity of two planets overlaps, a ground pin is refused. A fixed one still works.
- Natural gravity has to point down to the planet's centre at both pivots (the dot product with the planet's own up over
  0.99999). Artificial gravity doesn't count.
- A surface point within 1 m of the planet's centre is the answer of a planet that failed, and is refused.
- **The map uses the height map, the search for support uses physics.** So digging or added voxels change what holds the
  piece, and not the map.

### Writing and checking the XML

- **A pin is complete or it isn't given.** The result has a placement with its XML, or a reason and neither.
- `PinXml` writes plain decimals, as the content reader takes no exponents. It then reads its own text back through the
  reader (`DefinitionBuilder.Pinned`) and checks what the planner would get.
- It refuses an offset that is off by more than 1 mm in one component, and a direction or a turn that is off by more
  than 1e−5.
- The client can copy a shorter text than this exact one, by rules of its own (`PinXml.Clipboard`). It never saves a pin
  that was refused here.
- The exact text of a fixed pin always has both axes. A pin with a fixed `Yaw` instead is the same thing in short: the
  reader makes both axes of it with the same rounded sine and cosine that the prefabs use. The clipboard gets that form
  for a [level pin](#level-pins).

### What tests the export

- The case `pin-export` plans the example's Farm with seed 110, takes the poses of the hangar, the truck, both
  wheelbarrows and the dumpster from their real builders before physics, and exports them. It puts the pins into a copy
  of the content in memory, loads it and plans again, on a plane and on the test planet.
- On the planet it compares only the spot on the map and the heading of the dumpster, as the terrain is sampled again.
  The offset that was measured there differed by 0.635 mm.
- A check outside the suite passed 2,000 nested placements on a tilted radial map at coordinates of 10⁸ m.
- Another one, outside the suite too, measured a turned shed and a rover without any definition. It made prefabs of
  them, loaded the pin and planned at a second site. The offset (3, 2.5, 5) m came out within 1 mm and the rover faced
  right. Host and guest gave the same pin byte for byte. So a hand-built pair is enough for a pin.

## Selecting live builds

### Who owns a selected parent

- `SelectionService` keeps one parent for each admin. **It belongs to a player object, not to a Steam id.**
  `SelectionOwner` compares the player and the session object by reference. So a player who reconnects with the same
  Steam id has lost their parent, on purpose: the old one may come from a view or rights that no longer hold. Death, a
  respawn, a seat or another camera don't matter, as the player object stays. `MyPlayerCollection.GetPlayers` hands out
  the game's own player objects, read in the game's code.
- A guest who only renews the registration for signals keeps the parent.
- The parent ends when its owner disconnects, gets a new connection or loses the rights, and when the world unloads. The
  rights of everybody with a parent or a waiting request are checked in every update.
- A pick that fails leaves a valid parent alone.
- **The author always picks the parent,** as the maintainer decided. A step was planned in which the tool would propose
  the grid under a child. It was dropped: choosing the parent takes the same two clicks as checking and confirming a
  proposal, and the choice stays for further children. A crate on a truck that is measured from a hangar gets a pin to
  the hangar.
- Selection needs the table of clusters. If that couldn't be read, there is no selection in this session. `UnloadEngine`
  stops the selection before the director and the tracker, also when the start fails half way, as it uses both.

### The ray

- A ray reaches 150 m from the camera. The nearest thing it hits wins, apart from the character who asks. The code never
  looks past something that is in the way. If the ray starts inside a build, the answer is what the game returns there.
- Two different things within 3 mm of each other at the front are refused, and the author has to aim again.
- **For measuring, the grid is enough.** The block is only named in the report. If none is found, both fields for it
  stay empty, as cell zero is a valid cell. The parent remembers the block of its first pick, and stays valid when that
  block goes. Never take that block for Loot, which needs its own pick. The maintainer approved this after clear hits on
  two ships were refused only because no exact block was found.
- **Aim a test ray at a wheel at the centre of its occupied cells.** A wheel has several cells. The origin of its grid
  missed the wheel in a test, and its collision surface can lie outside the cells.
- **The server can hit a grid that the client doesn't have.** A ray at a grid far away resolved on the server, and the
  client couldn't find its id. The text of the result still works then. An outline needs the grid on the client.
- A pick works on foot, from a cockpit, through a camera block, in third person and from the spectator's view. The
  request has only the position and direction of the camera, not which view it was. Seen by a player.

### What belongs to a piece

- **Mechanical links make one piece:** rotors, pistons, hinges and wheels. A locked landing gear doesn't, nor does a
  connector. The first was tested on a locked pair in the game.
- **A tracked piece must be complete.** Every grid of its prefab that is left after processing has to be there exactly
  once, or the pick is refused. [Prefabs with several groups](#prefabs-with-a-static-grid-and-several-groups) need this
  only for the group that was hit. The frame then comes from the definition. That can't prove how the piece looked in
  the past, if the content was changed since it was spawned.
- **Any other build is measured as it is.** Its blocks are read in a fixed order and go through the same calculation as
  a prefab. Helper blocks count in its box, unless `as` names a definition that removes them.
- **Tracking never mixes with live reading.** A build of which only a part is tracked, or that joins two spawns, is
  refused.
- Any grid of the piece faster than 0.1 m/s or 0.01 rad/s marks the result as moving.

### Watching the parent

- Only selected parents have event handlers. A split, a merge, a change of the group or a closed grid ends the selection
  at once. Every 60 ticks a sweep looks at owner, watch and the rows in the table. It walks no blocks, and nothing is
  read while nobody has a parent.
- **Each measurement reads both pieces anew,** and first checks that the grids are the same objects as at the pick. Only
  identities are kept between two requests, no frame and no blocks.
- **Losing the tracking ends the selection,** even though the build could still be read as it is. That frame could be
  another one. So the author has to pick again.
- The [game reuses its group objects](grids.md). `ParentWatch` drops the group in `OnReleased`.

### Limits and cost of a pick

- At most 64 grids, 8,192 blocks and 1,000,000 cells, summed over the boxes of the grids, and 256 hits for a ray. The
  game builds its whole list of hits first, so the last limit saves nothing in the cast itself.
- **Measured in the game,** parent and child with 7,921 blocks each: 15 to 27 ms for one measurement. Two rounds of
  eight guests averaged about 16 ms for each measurement, at most 17.7 ms.
- Selecting a parent of 7,921 blocks took up to 14.35 ms. That was before the present survey, and selecting doesn't use
  it.
- Measured outside the game with prepared data: about 744 KB are allocated for a build of 7,921 blocks and its survey.
  Reading the game's lists and the voxels comes on top.
- Look at large real builds before raising the limits.

## Prefabs with a static grid and several groups

A prefab can hold a building and vehicles that aren't joined to it. The example is **(NPC-SY) Rail Bridge 1A**: 18 grids
in four groups, the bridge with a locomotive and two wagons.

### Three choices of a grid

They answer different questions and can name three different grids:

| Question | Choice |
| --- | --- |
| Which grid gives the orientation? | The loader decides, see [content](content.md) |
| Which grid does the game place the prefab by? | The first with the most blocks left, blocks the game doesn't know included (`LivePiece.SpawnReference`). In the bridge that is index 8, a wagon |
| Which grid is measured? | The static grid with the most known blocks after processing, the first one on a tie (`LivePiece.MeasurementReference`). In the bridge that is index 0 |

- **Why a static grid is measured:** it stays where it is when a larger wagon drives away or a rotor turns. Its own
  `ToPiece` gives the frame as the author made it.
- **The choice is made on the prefab, never on the damaged build.** Another grid must not take its place later.
- Without a static grid the game's own choice is measured, and the whole piece has to be in one group.
- Box and pivot of the structure always include all groups as they are in the prefab. The planner uses them too, and all
  groups come back to these places at a spawn, however far a vehicle has been driven. The result warns of that. It comes
  from the definition, without a look at the other groups.

### Finding the groups

`GridLinks.Components` joins grids by every mechanical link that is left after processing. It doesn't use the tree of
parents, as that drops a second holder of the same grid. The lowest index in the prefab names a group. Rings of links
are safe. If a link leads nowhere or an id stands twice, separation isn't proven, and the piece has to be complete in
one group.

Only the group that was hit is read and watched. The rows of the others must still be sound, but their grids may have
moved or gone. A missing part of the group that was hit, or two groups that were joined, are refused.

### Fragments of the static grid

- **The game can split a grid when processing takes blocks out of it.** The bridge lost ten helper blocks. The game made
  two static grids of the other 200, with 133 and 67 blocks and the same place in the world.
- The tracker keeps such a part in the record with the index −1, and only if the builder had lost blocks. The index
  doesn't say which grid it came from.
- Here the static grid is the only possible source, so these rows are allowed. All of this must hold: the prefab has
  several groups, no other builder lost blocks, the original row is there, and the counted blocks leave room for the
  parts.
- **A row with −1 is never picked as a piece.** A hit on it asks the author to aim at the original section.
- If another builder of the prefab lost blocks too, the source of such a row is unclear. Then one row with −1 makes
  every pick of that piece fail.

### Measure only

- **A group that is only a part of a prefab gives values and no pin,** on either side of the measurement
  (`SelectionOutcome.MeasuredOnly`). It already comes with its owner, so a slot would make it twice. Neither an explicit
  mode nor `as` changes that. The values come from the same poses as an export. They don't go through `PinXml`, so its
  limits of precision don't apply.
- To export, the author has to split the prefab and measure again. The old values can't be used: processing can give the
  vehicle other axes when it stands alone, and without it the pivot of the building can shift.
- A vehicle that was spawned from a slot of its own and only stands inside the building still gives a pin.
- `clusters-tracked` runs this on the bridge: both roles for a wagon, a wagon moved and removed, a missing wheel, and
  the pin of the bridge before and after. It uses given rays.

## Delivering a result

### Host and guests

- **A host calls the service directly,** offline and online, also with guests connected. It needs no registration for
  signals and sends no packet. A message from the network can't choose this way, and can't use the host's id.
- **A guest sends the ray of the camera** over the channel of the reports, and the server does the rest: it resolves
  what is in the way, the hit and both frames. The id of the sender comes from the game's secure handler. **The server
  can't check the view itself.** It only knows who asks.
- The view is taken once for each pick. A command in the chat can do that, as the game runs the chat and the network in
  the update, see [scripting](scripting.md).
- **A result has numbers, no XML.** Each client checks the pin once more and writes the text itself. A packet has at
  most 4,096 bytes.
- Without tracking the server still knows its guests and tells them why it can't measure.

### Queue and time limits

- One request waits for each guest, eight in total, and one runs per update. A newer request of the same guest replaces
  the one that waits. So a waiting one is at most eight updates old and needs no time limit. Eight guests who picked at
  once got their turn in eight updates.
- A guest may pick once in 15 updates of the server. `clear` is free of that and also replaces a waiting pick. The tool
  waits 18 updates, so that a packet that travels a little faster than the one before isn't refused.
- A host can measure without a pause. But a measurement blocks its picks in Loot and Ground for 15 updates, and theirs
  block a measurement.
- The client gives up after 600 updates. All of these count updates, also when the world runs slowly.

### What a reply has to match

- A request has a rising number, an id of its own and the id of the connection. A reply counts only if all of them, and
  the action, match the request that is waiting. The parent has its own id and a generation, which rises with each
  selected parent.
- If the reply to a child is about another parent than the client knows, the client forgets its parent. If a reply for a
  new parent or a `clear` doesn't arrive, it does too, as it can't know what the server has.
- A failed pick with the same generation keeps the parent.
- **What doesn't prove that no parent is selected:** a generation of 0, a timeout, a lost selection and a reply that
  can't be read. Only one thing says it for certain: the highest bit (128) of the byte with the failure, `EmptyMiss`, on
  a parent pick that hit nothing. In doubt the client is "uncertain" and doesn't suggest commands for a child. A new
  parent or a confirmed `clear` ends that. The maintainer chose to keep the packet format.

### When a parent is lost

- If the server finds the parent lost while it works on a request of the same player, it keeps the message back until
  that request is answered (`_deferred`, `FlushLoss`). The answer goes out first.
- Nothing is sent if the parent was replaced or cleared, or if the world unloads: the player did that, or its own answer
  says it.
- The client ignores a loss whose request and generation don't match its parent, or the parent it is waiting for. So a
  late message can't take away a newer one.
- **Lost rights take the waiting requests with them,** wherever they are noticed first: in an update, the sweep, a
  command or a report. Otherwise a parent pick that was waiting could survive a player being demoted and promoted again.
  The counter against repeated requests stays with the connection.

### Clipboard and chat

- Only the newest request may write to the clipboard. A newer report, a child command or a pick in another tool takes
  the right away from an older one.
- If the game's clipboard call throws, the child's result is dropped and the author has to measure again. Only a result
  with a definition applied by the tool stays on show for another try. **A normal return proves nothing,** see
  [scripting](scripting.md). Only a paste does.
- The contents of the clipboard are never logged. With `Logging.Debug` on, the log has the grid that was hit, the cell,
  the block and the reference grid of each successful pick. A pick that is refused leaves no line.
- **The chat shows names instead of entity ids.** The long numbers pushed the count of the grids out of sight. Equal
  names get a number, only within that reply. Forward, Up and Yaw each start a line of their own. The maintainer
  confirmed that it fits without wrapping at their UI scale.

## What a build stands on

`Support` decides for a mobile child between a fixed and a ground pin. A static child always gets a ground pin and is
never surveyed, even if the hit is on one of its wheels. The survey says how to place a piece. It never changes the
parent, the pivot or an offset.

### Rays alone can't decide

The survey has two parts, and both are needed. Up to 24 positions look for a contact. Then `ISupportRays.Nearby` looks
once at the grids and voxels around the build, without rays, and must exclude the other kind of surface. Don't drop the
second part because the rays agree:

- When a return is missing, the hits that are left look exactly like those of a clean scene. A deck whose hit is lost
  over terrain, or a low foot whose hit is lost under a high hull, gave the same readings as the scene without deck or
  foot. With them came a wrong automatic choice.
- A strip of 0.25 m of the other surface, flush in a deck under a 5 × 5 small-grid plate, was hit by 4 of 16 columns or
  by none, depending on the order of the blocks. Sorting the blocks makes the answer repeatable, not right: the strip
  can lie between the columns.
- Denser rays are no way out. A square of 50 m sampled every 25 cm takes 40,000 columns.

A column without a return is only counted (`Misses`). A contact on both kinds, or a kind that can't be excluded, asks
the author to choose. It is never decided by a majority.

### Where the survey looks

`SupportColumns` works on every grid of the build in its present place. Its positions are candidates: one can lie in
empty space.

**The rules:**

- The largest grid by blocks gives the horizontal axes, the lowest entity id on a tie. If its Forward points along
  gravity, its Up is used.
- Positions come from occupied cells: low edges and corners, thin panels, wheels, the feet and shoulders of landing
  gears and the rims of connectors.
- Over 128 blocks only the two lowest blocks count in each field of a grid of 8 × 8 over the footprint. Wheels, gears
  and connectors are all kept.
- More than 8 wheels, or more than 32 gears and connectors together, are refused in a build of any size, not cut off.
- Up to 24 positions are chosen by depth, priority and distance to those already taken.

**The reasons, and what must not be simplified:**

- **Not the centres of the lowest blocks.** A row of four small-grid boxes of 3 × 1 × 1, rolled by 20° and resting on
  its edge, showed 225 mm of clearance at all four centres.
- **Not the lowest slice of the whole build.** On a slope or a step a wheel on the high side is far above it. So the low
  blocks are taken per part of the footprint.
- **Not only wheels, gears and connectors,** and never all positions on the first of them. A plain hull can lie on its
  side or roof with the wheels in the air.
- **Axes not from the camera or the block that was hit,** and ties in a fixed order. So the same build gives the same
  answer whatever part of it is clicked and whatever the order of its blocks.
- **A full cube gets 50 mm of advantage** over other low blocks in its field. Else the empty corners of slopes beside it
  win over a small foot.
- **The centre of a full cube is preferred only while its lowest face is nearly level,** with at most 6 mm from the
  centre of that face to the lowest corner. On a build that is tilted more, the corners matter, 3 mm inside them. With
  the preference always on, the centres pushed the low edge of a tilted hull of 240 blocks out of the 24.
- **Blocks that aren't full cubes keep a preference for their centre, also when tilted.** Without it the drill ship
  among the game's starter ships was lost. With it only for gears and connectors two contacts of that ship were missed.
- A tipped landing gear can rest on the shoulder of its foot or on the plate it is mounted with. Both have positions of
  their own.

**Wheels.** On a slope the tread touches beside the lowest point of the wheel. So the first reading gives the radius of
the tyre, and the normal of the surface, projected into the plane the wheel rolls in, gives a second position. A surface
up to 500 mm away may guide this search. It never counts as a contact. If a wide tyre is recessed in the middle, a third
position lies 19 % of the wheel's width off the centre. On the small 5 × 5 the middle had 33 mm of air while a strip 281
mm beside it was less than 1 mm from the deck. The 19 % were calibrated on that tyre. A tyre with another profile can
still need an explicit mode.

### The casts

- **One ray up** finds the underside, from 2 m below the position to 4 m above it. **Two rays down,** which cross each
  other, look for what is below. They ignore every grid of the build, and go from 150 mm above the underside to 1 m
  below it.
- **The rays down are tilted by about 1°,** in opposite directions. On EarthLike, vertical rays under a resting plate,
  parallel to an axis of the world, lost whole rows on the terrain: 7 of 16 columns had a return, always the same ones,
  whether the cast was longer, shorter or reversed. At eight places nearby it was 12 to 16 of 16. With a tilt of 1° all
  128 of 128 returned at the first place, though some directions still missed. The cause wasn't found.
- **A list of all hits is read,** as something else could be in the way. The game's cast for a single hit that can
  ignore the rounding of convex shapes moves the terrain by 49 to 50 mm, see [grids](grids.md). It can't replace the
  list.

### When a contact counts

- The nearest surface below counts. A farther one is never taken instead.
- Both crossing rays must meet the same surface within 5 mm. **One such patch is enough.** Readings closer than 100 mm
  to each other, seen from above, count as one patch, but each keeps its identity: a grid and terrain in the same place
  are still a conflict.
- The surface must face up: its normal against gravity over 0.2.
- **The gap is measured along the normal of the surface.** On a slope of 60° a vertical ray would read twice the gap.
- On a grid the gap may be −30 to +8 mm. On terrain it may be −26 to +8 mm around 50 mm, as [a body rests 50 mm over the
  terrain](grids.md) that a ray sees.
- The 30 mm come from a plate that fell upside down from 1.35 m and settled 24.8 to 26.4 mm deep in the deck. It really
  stood on it: it fell when the deck was taken away. 3 mm of scatter were added, and the sum rounded.
- **An overlap beyond the limits stops the survey,** at one column among fifteen clear ones too, also when a lower
  surface would fit. A deck 114 mm above the underside with terrain 85 mm below was once discarded, and a ground pin
  came out.
- At the same height, several faces must agree on whether they are touched, also faces of one grid. A bad normal, or two
  that contradict each other, once gave a contact that wasn't there. A pad of 70 mm with 15 mm of air can measure 6 mm
  along one normal.
- **The window must not be made wider for parked ships.** Under two gears of the game's starter ship Constructor the
  gaps were 125 and 129 mm. That was no contact: the ship hovered on its thrusters. With thrust and connectors off, and
  dropped from 250 mm, that ship, the drill ship and the Deterrent all settled and were recognised, with 4, 2 and 6
  patches. Before, all three were refused.

### Other surfaces near the build

`SupportArea.cs` has this search. It runs once, and only if there is a contact.

- **Limits:** a radius of 64 m, 128 entities, 4 bodies of voxels, 16 grids read by blocks, and 8,192 pairs of a block
  and a grid of the build.
- **It first takes everything within one cell on both sides and 0.1 m more,** then compares each block near the build
  with each of the build's grids, as turned boxes with a margin of 100 mm. The boxes include the models that reach out
  of their cells. So a large building close by is no conflict in itself. In a field of ten small plates beside large
  walls, with gaps from 0.5 to 2.3 m, the margin of the first step alone had kept the wall in question.
- **The read of a neighbour's blocks reaches 16 m,** its margin included. Between two large grids that leaves 10.9 m for
  half the diagonal of the build's box. A longer build beside another grid can't exclude that grid.
- **What is left decides differently for the two kinds.** With a contact on terrain, any other grid that is possible, or
  a search that wasn't finished, asks for a choice. With a contact on a grid, more grids only leave open which one
  carries the build. The fixed pin still succeeds.
- **Why it reads blocks itself:** `IMyCubeGrid.GetBlocksInsideSphere` goes by the cubes of a block
  (`GridQueryAccuracy.Cube`), not by its model, and builds a set and a list at each call. A small sphere misses a model
  that reaches out of its cells. So one sphere is taken around the whole build. Read in the game's code.
- **`Support.SupportingGrid`** names the grid that carries the build if exactly one can. Only tests read it, since a
  right mode for a wrong grid would otherwise pass. It must not replace the parent that the author chose.

### Terrain below a deck

A build on a deck close to the ground needs proof that the terrain doesn't touch it.

- **`MyVoxelBase.DoOverlapSphereTest` is too coarse for it.** It compares whole voxel cubes whose content is 127 or
  more, at a level of detail that depends on the size of the sphere, and returns false when the storage is closed. At 60
  mm of clearance it still said "overlap" in 128 of 128 tries. It only serves to ask whether terrain is near at all. The
  bounding box of a planet says nothing about contact.
- **So `TerrainClear` reads the voxels** (`Storage.ReadRange`, level 0) in the bounds of the build, at most 16,384
  samples, and bounds the surface within each cube. A point test could miss something between the samples. It works only
  for a planet. Voxels that can't be read leave the question open and never count as "no terrain".
- **The first plane** lies at the lowest point of all blocks of the build. The terrain must stay 100 mm below it. What
  the deck is made of doesn't matter for it.
- **Round wheels:** for this check alone, a wheel of the base game with two equal diameters counts as a cylinder around
  its axle. Its radius is the larger one of cells and model. The box of a turned 5 × 5 reached 1.790 m below the axle at
  45°, the cylinder 1.266 m at any angle. With boxes all six turned cases of a test were refused. A wheel of a mod keeps
  its box, as its shape can be anything. The search for other grids keeps boxes too.
- **The second plane** is used if that fails: a closed layer of the deck under the whole build, up to 1,024 cells. Each
  cell must hold a full armour cube with physics, all its integrity and no deformation. A half block, a grate or a slope
  can carry a build. But they don't prove that the cell is closed.
- **The 100 mm have little to spare.** Corners of a tread reach up to 28.4 mm beyond the cylinder on the large
  `Wheel3x3`, and 3.1 mm on the small 5 × 5. With the 50 mm at which a body rests over terrain about 22 mm are left in
  the worst case. This is an estimate. Think of the treads before making the margin smaller.
- The estimate is on the safe side. At one of four decks near the ground it left 64 mm, and the survey refused. That was
  no measured contact.

### How well it works

Trials with small-grid builds that had settled, in six families: thin panels, landing gears, connectors, suspended
wheels, side, roof and end poses, and slopes and uneven ground. Each set had ten poses of each family on a deck and ten
on terrain, at new places and in new poses, 120 in all.

- The last five sets gave 119, 119, 120, 120 and 120 right, with no wrong mode and no wrong grid. The two that failed
  were a connector and a tipped landing gear, both on terrain, and both asked for a choice. An earlier set had failed
  the limit for gears on terrain with 8 of 10. That led to the positions on their shoulders.
- The method before it, with vertical rays, resolved 54 to 58 of the same poses. In the set that was looked at by family
  it missed all thin panels and connectors, and all gears on a deck.
- **Large grids were tried apart,** as those sets had none: rigs with four rigid 3 × 3 or 5 × 5 wheels in both grid
  sizes, 32 of them on decks from 5° to 15° and 32 on terrain, where they settled at 2.9° to 15.3°. All were right.
- **The case `farm-support` keeps the example's truck and dumpster** beside and in the hangar in the suite. The truck
  has 190 contact readings on narrow strips, which the first version of the survey missed. The hangar's floor has no
  full armour cubes, so only the first plane can help there. The dumpster read as a live grid faces up, as processing
  took its Remote Control. So the survey finds terrain and the export explains that the heading is missing. With its
  definition it exports.
- The maintainer tried it on the stock client: fixed on the three starter ships, ground on a rover, thin feet and an
  inverted build.

This says nothing about all vehicles, only about these.

### Budget and cost

- A survey may take 24 positions and 72 physics casts, by the maintainer's decision. A position costs up to three. A
  second try on a tyre is a position of its own. The budget is only raised once cost and coverage are measured. Until
  then it is accepted that a build whose overhang lies close to terrain can ask for an explicit mode.
- The survey took 0.33 to 0.51 ms in the median. The peaks were 0.79 and 0.85 ms, and 2.57 ms while the PC was building
  something else. With vertical rays it was 0.04 ms.
- It runs only for a command or a click, never by itself.

### How to test a change of the survey

The limits for a change of the contact rules, tolerances or positions were set before tuning, and approved by the
maintainer. The harness for these trials isn't in the repository.

- **120 poses that were not used for tuning:** six families, each ten times on a grid and ten times on terrain. The
  families are thin wing, fin or skid; landing gear, unlocked; connector, not connected; wheels on suspensions; plain
  hull on its side, roof or nose; sloped and uneven support.
- **What a pose stands on is shown without the survey:** it has settled, a dense scan agrees, and it moves when the deck
  is taken away. Fix the poses and the scoring before the first look. A scan every 40 mm missed the contact of thin
  panels. One every 7 mm found it.
- **At least 9 of 10 right in each family on each surface, and no wrong automatic choice at all.** "Uncertain" counts as
  not solved. Mixed, unsupported and damaged scenes are counted apart and must be refused.
- After any retuning take a new set. The old one is a regression test then. Repeated rays and other aims at the same
  pose are no new poses.
- **Beyond the six families** try a floor near terrain, large wheels, tilted decks and a large grid close by. The sets
  with small grids 12 m above the ground hid all faults of these.
- **After a change of the closed layer** try the whole check in the game, on a floor where only the layer can exclude
  the terrain. A hole, a damaged cube and a half block below the build must each break the proof. The suite checks these
  three on `SelectionWorld.Layer` alone, without the voxels.

If a method doesn't reach the limits, the explicit modes stay and the case stays open.

## Previews of a measurement

### What is drawn

The client draws a cyan **Parent** as long as the selection is current, and an amber **Measured** for 1,200 simulation
ticks from the confirmation. Each role has up to two boxes:

- The first is the effective footprint. Its bottom edges and diagonals are thicker, 45 mm against 25 mm, and lie at the
  footprint's minimum Y, also if a `Pivot` override moves zero outside the box.
- The second shows the bounds of the blocks that processing leaves. It is drawn only where it differs from the
  footprint, and fainter.

Drawing doesn't depend on signals. A dedicated server makes neither a measurement view nor drawing resources.

**A new attempt drops Measured at once,** except when it applies a definition ([below](#applying-a-suggestion)). The
request and the window for a refusal of access both last 600 ticks.

### What the outline follows

- Each role keeps the transform from its reference grid into the measured frame, the sorted ids of its mechanical
  members, and the end points of the boxes relative to the pivot.
- **The reference grid moves the whole snapshot.** Nothing else is followed. Measure again after an edit, after moving
  an articulated part and after a change of the suspension.
- A tipped build is shown in the pose it was seen in, also with a ground pin, which only stores X, Z and yaw.
- A prefab group can be measured in either role but never copied. Neither drawing code nor a grid event can export XML.

### Size and delivery

A host gets the result directly. A guest gets one `SYME` answer (version 8). The drawing costs 120 bytes plus 8 for each
member and role. With 64 members each, both roles add 1,264 bytes. If the packet would go over 4,096 bytes, both
drawings are left out, and the complete base answer still reaches the chat and the clipboard. The parent then stays
selected without a box until a new result brings its geometry. A base answer that is too long fails.

The client refuses answers that can't be true, also the short ones without a drawing: impossible group sizes, a child
that belongs to the known parent, and a grouped base with a fixed pin. Only a static base supports grouping in the
tracked frame, so a grouped base always needs ground.

### When an outline ends

- The server checks the selected parents every 60 ticks without going through blocks. A lost parent has a receipt of its
  own, tied to the connection, the parent's request and its generation. It arrives also if a report cancelled the copy
  of a child.
- The client compares the actual mechanical members. A split, a merge or an extra member retires that view for good. The
  selection on the server decides what is selected, not the view.
- A gap in replication only hides the outline. The client tries to bind it again at most once in 30 ticks.
- A change from one admin identity to another retires the old view before anything is drawn.
- The parent can blink for one frame when a new attempt starts.

Seen by a player: splitting the parent, adding a rotor with its head and merging two grids each removed the outline. The
previews stayed with light HUD, in third person, in a cockpit and through a camera, and through switching signals on and
off. A hidden HUD hides them. Reloading the world or reconnecting clears the selection.

A player saw a damaged wagon refused as only partly tracked (`PartialTracking`): a split had taken the original grid out
of tracking while others joined to it stayed. Keep the refusal, so that a part of a prefab can't silently become a live
selection that can be exported. The message suggests an intact copy. Grids joined across two spawns have a message of
their own.

### Cost of the previews

Measured on the pure view with a stub canvas and builds of 8,100 blocks, without the game's lookups, fonts and
rendering: 0.4 µs in the median for one draw with a parent and 0.8 µs with both roles. That is 14 and 28 lines. A
footprint override adds 12 lines for each role. Nothing was allocated. For the cost in the game see [What a pick
costs](#what-a-pick-costs). The time on the GPU was never measured.

## Alerts and private replies

The labels, the caption on the screen and the size of a reply are in [the notes on commands](commands.md). For
measurements and reports besides that:

- Text of the preview skips the rows of the alert, and projected tags wait until the space is free.
- **A refusal without a ticket** gets its label only after the check for a pending request. It uses up that request and
  marks the connection before the message is shown. So a second copy of it can't cancel a request that was started in
  the callback. `ReportClient` also checks after the admin callback whether the request is still the pending one.
- A failed change of the parent keeps room for the hint that the previous parent stays. A success without a drawing
  gives one warning. A later gap in replication changes the label of the preview and doesn't renew the alert.
- **An empty `/sy errors`** uses the packet `ReportPacket.Empty` and leaves the clipboard alone. A report that was
  copied gives the ordinary reminder to paste, whatever the report says.

## Wheels

### A wheel is a cylinder for the pivot

The default pivot takes each wheel as a cylinder (`WheelCylinder`). The radius is half of the shorter side of its cells
in X and Z, the width is that of its cells in Y. So the pivot stays where it is when a wheel turns about a fixed axle.
The eight corners of every block, wheels too, still count in the measured box and in the box of each grid. Approved by
the maintainer.

- **It isn't the collision radius.** The small 3×3 wheel has 750 mm of cells and 670 mm of tyre. The 80 mm cancel out in
  a fixed pin that was saved and measured in the same pose. Both ways, the prefab file and the live build, must give the
  same pivot, and they don't both know the real radius.
- **Only the type `Wheel` counts, not whether the wheel is from the base game.** A mod that changes nothing but the
  friction of a wheel makes `IsBaseGame` false, perhaps in one of two worlds only. If the rule asked for it, a small 3×3
  at 45° would move by 311 mm between them. Checked in the game with a stock wheel redefined by a mod and with new
  wheels of 3×1×3 and 5×1×3. That says nothing about the collision shapes of other mods.
- **The search for terrain does ask for `IsBaseGame`** before it takes a tyre as round, since there the real shape
  matters.
- **All wheels count,** also modded, mirrored, standing alone or in the air. Their number has no limit.
- **Why not the square of an unturned wheel:** its half width jumps by 0.414 radii where an axle is vertical and a
  replacement direction is needed. The cylinder has no such jump.

What still moves the pivot when a wheel turns: an axle that is off centre by `e`, which moves the middle of the wheel by
up to `2e`, blocks built on the spinning grid, a wheel built from a rotor, and a wheel that itself gives the piece its
orientation. Steering and suspension also change the build.

`PieceMeasure.PivotShift` is the way from the bottom centre of all cells to the bottom centre with round wheels. Only
the survey of the support uses it, to ask for gravity at the same point as without cylinders. It is neither saved nor
sent. It must stay internal: `CompleteContentTests` compares all public fields of a measure with a recorded state. Pins,
export, planning and spawning need no second shift, as the pivot is taken off every grid once.

### The saved and the live frame of a rover

Save the blueprint and measure at the same stop. Measured in the game with one truck that was parked several times:

- Pins used with the blueprint of the same stop gave the measured pose of the chassis.
- With the blueprint of an earlier stop the chassis stood 227 and 263 mm lower, and 280 mm in a case made on purpose.
  Those figures are from before the cylinder. With it these pairs, and the opposite ones, are within 8 mm. What still
  counts is a different position of the hubs.
- On settled spawns the tracked frame gave the chassis exactly (below 0.001 mm). The live frame was off by 6.4 to 16.5
  mm, also with `as` and the matching key. Before the cylinder it could be off by up to 318 mm.
- A pin that was made before the cylinder moves these chassis by 15 to 312 mm. Pins of wheeled pieces from then have to
  be measured again.

So the comparison of a build with its saved prefab allows 20 mm for pivot and lift (`FrameCheck`). That only decides
when to warn. The measurement keeps its full precision.

### Suspension after spawning

A good pin still lets a rover jump. Measured in the game, with fixed pins, no lost wheels and no reported damage:

- The tyres of one stop started 41.6 mm in the deck with the tracked frame, and the chassis rose by 58.34 mm. With the
  live frame it was 25.1 mm and 57.60 mm. The wheels were more than 10 mm clear for 13 and 15 physics steps.
- With large 3×3 wheels at 45° on a raised deck the chassis rose by about 455 mm from its lowest point. On low floors
  the highest was 363 mm with small 5×5 and 507 mm with large 3×3 wheels.
- Tilted spawns with steering, contact of the belly and off-road wheels all settled.

Allow for this movement above the vehicle as well as below it. The clearances were worked out from the poses, not read
from the collision shapes.

### Nothing warns when a piece doesn't fit

A pinned piece may overlap its parent on purpose, as its author put it there, and `PlanJob.Spacing` leaves out the
parent for that reason. A general warning was tried and dropped, as it flags good places. The same truck without its
wheels in the same hangar:

| Truck | Lowest cell against the floor | Lowest model box | Cells that overlap |
| --- | ---: | ---: | ---: |
| Slot as first written, drops to the floor | +500 mm | +274 mm | 0 |
| Parked upright | 0 mm | −226 mm | 0 |
| The maintainer's tilted pin, which is good | −489 mm | −31 mm | 80 |

- The lowest cell of the tilted truck is that of a `SmallSymbolK`, which is nearly empty. Half blocks and slopes count
  as full cells too.
- Tyres taken as squares flagged 3 of 6 places that were clear or just touching, one of them with the tyre 200 mm above
  the deck.
- A ray that hits nothing proves nothing for a whole build.
- In an offline trial 535 against 509 blocks needed up to 110 pairs and 118 ms. With 1,600 crowded cells on each side
  the search reached its limit of 4,096 pairs and had no answer.

A gap between two boxes along one axis does rule out contact between them. An overlap is only a reason to look closer. A
model box can cover a part that sticks out, but it can't show an opening, and it may be missing before the spawn. A
later try needs the real collision shapes, or it has to say "unknown". Whether the frame matches, what a build stands on
and whether it fits are three separate questions.

## Clearance below a tilted build

[Terrain below a deck](#terrain-below-a-deck) has the two planes that rule out terrain. The first lies at the lowest
point of the build (`SupportEnvelope.Lowest`): the lowest of all cells, protruding model boxes and round tyres, each
block for itself. A model that lies within the cells of its block adds nothing.

The box of the whole build is not good enough when it is tilted. A truck rolled to about 104° from upright in a hangar
had 42 mm of clearance by its combined box, about 102 mm by the cells of each block, and 163 mm with the model boxes
kept apart. The margin is 100 mm, so by its box Auto refused it. All three are estimates on the safe side and say
nothing about the collision mesh.

**When the second plane is tried.** On a continuous sloping deck terrain uphill can stand in the way of the first test,
though the deck lies between it and the build. `Layer` is tried only after that test failed, and only if the lowest
block or the box of the whole build reaches below the hit. The box is asked on purpose: with a gap of 4 mm the blocks
were all above the hit, and terrain uphill was still in the way. An intact deck then passes (tested on a real grid with
a tilted gravity).

`BoxProjection` turns one axis of the world into grid coordinates once. The two extreme corners then give the extent of
any box along it. To compare grids, use the same axis and origin. In a benchmark outside the game the height took 18.4
µs in the median for 509 blocks and 149 protruding models. The model boxes cost up to 768 KiB for a grid of 8,192 blocks
that all have one.

## Measuring with a definition

### Helper blocks

With `as`, in either role, the engine

1. finds the orientation on the build as it stands,
2. takes out the blocks that the structure's removal rules name (`BlockRemoval.For`),
3. works out pivot and bounds from what is left,
4. looks for the support with all blocks, as a helper can hold up the live grid.

Only an automatic child whose helpers were taken out needs a second measurement, for the point where gravity is asked
(`LivePiece.SupportPoint`). A tracked piece uses the frame of the stored prefab.

Without `as` a pasted original can be far off. The originals of Water Tower #01, Feed Trough and Hangar #01 each stood
1.25 m to the side with a plain live frame, and right with their definition (tested in the game). Naming Rail Bridge
without its loose groups still left 0.298 m, and the result said that there are four groups. A mismatched definition,
such as that of the Wheelbarrow for a cart with six wheels, gives a pin and a warning.

### Suggested definitions

The name of the main grid can suggest a definition for the parent and for a child: on an exact match of one key, id or
prefab name. The pick compares two views of the same grid, the live frame and that of the definition, also if the block
count differs after filtering. A comparison with a separately saved prefab first checks grid size, block count and local
bounds. Neither proves that it is the same build.

- It suggests something only if the frames differ by more than the 20 mm or a direction, or if the prefab has more than
  one group. A static flag alone is no reason. A fixed pin ignores the lift on both sides, a later ground pin compares
  both again.
- There is none for a tracked child, a prefab group, a name that fits several structures, or a name of more than 1,024
  bytes of UTF-8. If the advice makes the reply too long, the server drops the advice and keeps the pin.
- The chat shows a command only if the parser reads the exact id back from it. There is no way to write some quotes in
  an id, and then it suggests a tracked copy.
- The command for a child is `/sy measure as "<id>"`, and `fixed as` or `ground as` only if the author chose the
  placement. A dynamic paste of a `ForceStatic` definition is measured as Fixed, and `fixed as` would be refused for it.
  If the author did choose Fixed there, the suggested command is refused with **Static pieces require ground
  placement.**, which names the solution. That was accepted.
- Without this advice a plain measurement of a pasted Fence #01 gave a pin that looked right and stood turned by 90°.

### Applying a suggestion

In Measure, Shift + LMB repeats the pick of the current mode with `MeasureRole.Definition`: the suggested definition, or
the one the role on show already uses. Otherwise a second Shift + LMB would copy the uncorrected live pin.

- **It isn't applied by itself,** as decided by the maintainer. It rests on the grid's name alone, and a renamed or
  rebuilt grid would get a wrong pin without a word. Choosing with the mouse wheel was dropped, as there is only one
  suggestion.
- **The server checks the grid.** Only it knows what a ray hits, and a wrong parent pick would have replaced the
  selection before the client noticed. The request carries the entity id of the main grid (`MeasureRequest.Expect`).
  `SelectionService.Pick` refuses a group without it before it resolves the build, as a tracked build would answer with
  an error of its own. The build is read before that, so one that is too large says so and not **Different grid**.
- **The child's result stays for another try.** An applied pick doesn't clear `MeasureClient.Last` and starts its 1,200
  ticks again. That is longer than a reply (600) and its error (300) take, so a second try never becomes a plain pick
  while the error is on show. Don't put the result aside and restore it: the view would lose its binding and miss a
  split.
- A press is dropped when its role was withdrawn before the update.
- A definition that can't measure the build at all is still suggested, and applying it fails.

### The facing of a copied piece

A spawned Hangar #01 has lost the Remote Control that sets its facing, as processing removed it. A copy of it took the
axes of its grid, and its pin was off by 90°. So `PieceMeasurer.Rotation` takes the facing from the stored measure of
the definition if

- the structure sets no `Up` or `Forward`,
- processing removes the block that sets the facing (`FacingRemoved`),
- the build's own choice isn't such a block, and
- `GridMeasure.Matches` finds the same count, size and bounds.

In all other cases the build decides. Taking the saved facing for every build of that name would ignore the controls of
an original that was changed after its prefab was saved. Hiding only the warning would leave the pin wrong.

- **The point for gravity keeps the first facing.** The second measurement counts the helpers, and it could match where
  the first didn't, or the other way round. Without the passed rotation the point was up to 8.5 m off in the tests.
- **What a match can't tell.** If an armour block was replaced by a cockpit that faces another way, the pin fits the
  saved prefab and nothing warns. Two linked grids of equal count, size and bounds can be taken for each other. None of
  the 369 prefabs looked at, ours and those of the reference mods, has such a pair. A rebuilt grid that agrees in all
  three gets the saved facing too, which is how the definition spawns.
- Without the rule stripped copies of Hangar #01 and Water Tower #01 were 90° off and Feed Trough 180°. Fence #01 has a
  `Yaw`, which is already in the measured frame, and was right. `OriginalFrames` and `CopiedFacingTests` hold this. A
  player confirmed it for a pasted Hangar #01 as parent and as child.

### Pieces with several poses

A record has the key of the structure and not its pose, so `LivePiece.Tracked` reads every piece in the frame of the
piece as built. `HasPoses` says that this may be wrong: the piece is tracked and its structure `HasTurnedPose`. It is a
flag of its own in the Measure (`SYME`) and the Ground messages, as `FrameNotice` can already say that other groups
respawn. A role that has it and isn't tracked is refused as malformed. A part is read from its live grids and has no
flag. The **Frame** row of Ground has no room for the warning beside **other groups respawn**, so it has a row of its
own.

## Clipboard precision

After an exact export succeeded, `MeasureClient` asks `PinXml.Clipboard` for a shorter text. The rule for authors is in
the wiki under [A Yaw or both axes](../../wiki/Measure-a-build.md#a-yaw-or-both-axes).

- It rounds the original doubles, ties to even, to three decimals for offsets and four for directions and yaw. A yaw
  that rounds to 360° becomes 0. The text is read back with `DefinitionBuilder.Pinned`.
- Each offset must be within 1 mm. Ground keeps its check of the heading, 1e-5 of a unit direction. Fixed goes through
  `PlanJob.Local` and checks the combined rotation of all three axes and the shortest change in `PinnedTurn`, each at
  most 0.005°. A switch between `Forward` and `Up` near the vertical is refused.
- For a ground pin, and a fixed one that keeps its axes: if one check fails or the text isn't shorter, the exact text is
  copied. The exact placement and its text always belong together.
- The server, the messages, the preview and Ground keep their full precision. `PinXml.Number` is exact, and
  `GroundOffset` uses it too.

**Why so.** The maintainer chose four decimals and 0.005°. That turns a point 10 m from the pivot by up to 0.873 mm, on
top of the 1 mm, and more farther out. Of four real pins the wheelbarrow's changed most, by 0.003935°, so a stricter
limit would soon give the long text again. `Forward` and `Up` each within the limit are not enough, as their errors add
up. Rounding must never save a pin that was refused, so it starts from an accepted text only. The check covers the
parent's own frame. If a parent farther up is tilted, a live measurement doesn't know it, and the heading through that
chain isn't promised.

Both kinds of rounded pins were pasted on the client and looked right. A truck spawned from its copied pin settled 0.306
mm and 0.000039° from the measured one.

### Level pins

A fixed pin whose child is tilted by at most 1° against its parent is copied with a `Yaw` in place of the axes
(`Measurement.Levelled`, `PinXml.Level`). The tilt is the angle between the two Ups, so pitch and roll count together.

- The `Yaw` is the heading of `PlanJob.PinnedTurn` in two decimals, which keeps it within 0.005°. It is always written,
  also as `0`, so that an author can make a list of it. The offset is rounded as above, and given in full if that
  misses it by more than 1 mm.
- A levelled pin never goes back to the axes, so what the panel and the chat say about it always fits the copy.
- **It can be off by up to 1.7 cm for each metre from the pivot.** A stiff grid on a level floor rests on its lowest edge
  with the pivot above that, so it only gets a little higher. A vehicle that sags has all its tyres on the floor and its
  pivot below, so the tyres at the high end get into the floor. With 0.8° and axles 3 m from the middle that is 4 cm.
- The panel names the tilt from 0.05° on, as less would read as 0.0°. The tool says nothing in chat. The command does,
  below `Forward` and `Up`, which stay the measured ones.
- The maintainer set the limit, and that there is no switch for it.

## Panels

- The strip of controls and the details stand at the upper right of the camera's viewport, 16 pixels from its edges. The
  game's safe GUI area can't be used: it is a centred 4:3 rectangle and ends far inside a wide screen. Text is sized by
  the height of the screen (`MyScreenSpaceText.MeasurePixels`). The player's UI scale comes on top when the game draws.
- They use the native `HudPanel`. Text HUD API is no dependency.
- **The details come first.** They are laid out before the feedback, so feedback below them never moves a row or the
  time bar. The Measure panel has up to 13 rows, the Ground panel 28 and the strip three. The strip is measured to place
  the details, also when it isn't shown.
- **The details stay when the tool is put away.** Only the tool in hand shows controls. The time bar follows the 1,200
  ticks of Measured.
- **Feedback** has two rows of its own below: red errors for 300 ticks, green confirmations for 180. The five seconds
  for errors were the maintainer's request. The caption comes from a local text. `ToolControls` only keeps the code and
  the action. A new measurement, a loss of rights or putting the tool away clears it. It doesn't depend on the alerts of
  the chat.
- **If an error needs the room of the strip,** the controls yield and the tool takes no click. A panel that can't be
  drawn cancels pending copies of the tool. A caption already given can come back later, up to its first deadline.
- **Without panel** the ordinary labels of the preview can still appear.
- `[LMB] Set parent` is slightly wider than `[LMB] Pick child`. The wider one is reserved, so the text of the right
  button keeps its place in both modes.
- A row has a bar at its left only if it asks for one. A message, also a wrapped one, has the bar in its own colour.
  `MeterColours` has the colours of the panels. `OverlayColours` has the brighter ones for text over the world, such as
  the tags on grids and the alerts. The outlines have their own.

Traps:

- **A row that isn't `optional` and doesn't fit hides the whole panel** (`PanelLayout` returns false), and without the
  panel the tool takes no click. The fullest panel of Ground has hardly any room at 1920 × 1080. Put a new text into a
  row that is there, as the default limits are in **Frame**, or make it optional. `GroundDepthTests` checks the fullest
  panel at two resolutions, on a made-up canvas.
- **`Requested` in Ground is only for a step that the server has to answer.** It was once shown during a Copy too. All
  rows below jumped down and back, which the maintainer saw as a flicker. A Copy shows **Copying…** in the row of the
  confirmation.
- **`HudPanel.Draw` without a colour is for panels without ruler and time bar.** With one of these, pass the accent, or
  it is drawn in no colour.
- The warmed `Draw` methods allocated nothing in a test with a simulated game.

## Controls

### Modes

Reload goes Measure → Loot → Ground. In Measure the left button acts and the right one switches between Parent and
Measure. With a parent, Shift + RMB goes through Auto, Fixed and Ground. A new parent sets it back to Auto. Chat and
tool share the parent, the preview and the right to write to the clipboard, and both need an explicit parent.

`/sy measure parent` is the only word for it. The older name has no alias. A structure with the id `parent` has to be
quoted.

### What a press needs

- **It counts only for what was drawn last:** the same tool, item, key bindings, Shift and preview. After each change it
  needs a drawn strip and a moment without any button. Otherwise a click on "Clear" could become "Lower".
- **Sampling never sends.** `HandleInput` only takes note, and the update acts. Presses that contradict each other in
  one update are all dropped.
- **Ground handles its input before its messages, Measure after them.** So in Ground a Cancel wins over a reply of the
  same update. Measure's order keeps the first allowed pick of a host in the same tick.
- **A late reply can't turn Cancel into Clear.** Both are the right button.
- **The tool on show goes by when a command was given,** not by when its reply came. A command that failed never takes
  the display. An earlier one that worked still can.
- **Picks of the tool are 18 ticks apart,** three more than the server's window of 15, so that a few ticks of jitter
  don't get a guest refused.
- A click that comes too early for a pick changes nothing. It also doesn't cancel a pending report.
- The *action* Reload is off while the tool is in hand, as it has nothing to reload, but its keys can be read. So
  `AuthoringTool.Input` reads the keys that are assigned to it. Ctrl and Alt block the mouse wheel of the tool: in third
  person the game zooms with Alt and the wheel, and Ctrl with Alt changed how fast the character turns (seen by a
  player).

Who withdraws what:

| What happens | Effect |
| --- | --- |
| A valid typed Measure command, also `parent` and `clear` | Cancels Ground work started with the tool |
| A valid typed `/sy ground` | Withdraws a child pick of the tool. A parent pick may still end quietly |
| A mistyped `/sy` command | Takes only the right to copy. An Inspect or a step goes on |
| The chat opens | Cancels Ground work of the tool. A Measure pick goes on |

### Copies that compete

A delayed report could finish between a click of the tool and the next update. `CommandChat.BindAuthoring` therefore
gives Measure and Ground a callback that retires older copies of reports and Loot when they accept a click that copies.
Measure first checks whether the next update is past the wait between picks. Ground goes by the action on show, so a
Refresh keeps the report. A later request to copy can still replace the click, also from within a callback for access,
focus or camera.

**Sent to clipboard** never means more than that. The game's clipboard call gives no result, so only a paste shows
whether it worked. How that call behaves is in [the notes on scripting](scripting.md).

### Lost rights

A refused command and a refused report both go through `AuthoringRevocation`. It cleans up Loot, Ground and Measure for
that player in this order, also if one of them or the handler of its error throws (tested). Demoting and promoting one
player while the world ran worked in the game.

### The mouse wheel

The game keeps a running total of the wheel. One notch away from the player is +120, one towards the player −120. A fast
turn can give −240 in one input sample (recorded on the client).

When the window loses the focus, `MyVRageInput.ClearStates` keeps the old total as the previous one and clears the
current one. Alt-Tab after two notches then gives a jump from +240 to 0 or from −240 to 0, which looks exactly like two
real notches back. `WheelInput` takes three things for a reset and not for a step: the previous total isn't the one seen
last, the total goes from another value to 0, or the difference the game reports doesn't fit the two totals. The tool
then says **Wheel reset. Retry or Shift-click.** and waits for a sample without movement.

- **The price:** a real turn that ends at exactly 0 is thrown away too. In one recorded quick turn that cost two real
  steps, 0.50 m of `GroundOffset`.
- The mouse was at (−1, −1) at the resets seen. That proves nothing, as the game scales and overwrites the position.
- Keep the rule, the message and Shift + click as the other way, unless a turn by one notch back to 0 can be told from a
  reset for certain.

### The guard against the game's paste

While a grid is being pasted, all tools pause. The game handles the click that ends a paste before a mod sees the input.
Before this guard, a right-click during a paste switched Measure to the child, and placing the grid then also made a
pick (seen by a player).

- **What proves nothing:** `CubeBuilder.IsActivated`, which is about single blocks, a count of no previews, as a preview
  showed up only two input samples after Copy or Paste, a pause, and time gone by.
- **So the guard (`PasteObserver`) starts with the key** for copy, cut or paste, and follows each preview grid from its
  adding to its removal. It does so also while the tool is put away, the chat is open or the HUD is hidden.
- A copy that failed, for example aimed at the sky, leaves no preview and so nothing that ends. Only Esc or slot 0 end
  the pause then. Never end it by time. While a preview is there, Esc and slot 0 don't end the pause by themselves.
- After it the tool needs all buttons released, a drawn strip and a fresh press.
- A projector's grid is a preview too. `MyProjectorBase` sets `MyCubeGrid.Projector` only after `MyEntities.Add`, so at
  the event it can't be told apart. It is sorted out before the next input sample.
- If the tracking itself throws, the tool stays blocked for the session, and chat still works. A missed end could write
  to the clipboard.
- The shortest of nine recorded previews lasted 18 input samples. A preview is marked for closing before its last input
  sample and removed after it, sometimes with the button still down.

## Ground

Ground tries a `GroundOffset` on one piece without moving it. It shows where the planner would put the piece on the
terrain. Why the client works out steps itself and falls back to the server is in the
[design](../Design.md#10-configuration-and-admin). Below, **C** means that the client has the fit and works out steps
itself, **B** that the server answers each step.

### What a trial is

- A tracked piece keeps its loaded measure, footprint, limits and burial. A paste uses its mechanical group, the world's
  setting for burial and the default limits for terrain. The loaded definition is never changed.
- The local map is centred on the effective bottom pivot of the piece as it stands, with its projected heading.
- The height map ignores decks and edits of the voxels.
- The planner and the inspection share the same two passes over the terrain. The first reads the surface and fits a
  plane, the second finds the extremes along its normal. The planner finishes a spot at once, and its quick look takes
  four corners and the centre. An inspection can stop after each tick and records points for drawing.
- It keeps at most 64 points: the corners, the pivot if it is inside the footprint, the lowest and the highest, and an
  even choice of the others. Checks of the small grids use the same buffer and report a buried grid separately.

### The fit is made at offset zero

- The bottom of a static piece is `min(High + offset, Low − burial)`. With a burial of 0 or more it is already at its
  highest at offset 0. So a small grid that is under ground at offset 0 is so at every offset, and raising can't free
  it. Lowering can make an *earlier* grid fail first. A fully dynamic piece has no such checks.
- Inspect and Refresh therefore sample at offset 0 and work out the wanted offset from the fit. That fit covers all
  grids that can ever matter.
- A fresh Copy samples at the real offset. If it is refused earlier than a fit at 0 would stop, its list of grids is too
  short. It is a valid refusal but gives no fit for later steps. Don't reuse the short list.
- If a later grid can't be read or is too large, a refusal already proven for an earlier grid still stands. Else the
  error is reported. Neither gives a fit.
- At Copy the old fit is worked out on the box and rectangles it was *made with*, never on the box just read. The lowest
  Y may move within the 2 cm, and that alone can turn a buried grid into a free one.

A guest and the server got the same surface points bit for bit, on EarthLike and the Moon, both on one PC. Another CPU
or runtime was not tested. Nothing relies on it, as the client never samples.

### Steps

- A step adds exactly 0.25 or 0.01 to the shortest text that reads back as the draft's value, as decimals, and reads the
  result with the content reader. So −0.3 raised by 0.25 gives exactly `-0.05`, where adding floats would leave a tail.
- If the stored change is off by more than 0.0001 m, the step is refused and the draft stays. A very large value can't
  hold a step of 0.01.
- Each step of a turn of the wheel is checked. At most eight count per tick. The rest is dropped with a message and
  never carried over. Turning up and back within one update sends nothing.
- **A step that changes nothing is warned about and can be copied,** decided by the maintainer. That is an offset above
  0 on a piece with a static grid, one below 0 on a fully dynamic piece, and one below 0 where the minimum burial
  already puts a static piece lower. The value is copied as shown and never set to 0, as it can matter on other ground.

### When a Copy writes

- The server never takes a terrain result, a pose or a verdict from the client. A Copy sends the trial, the revision and
  the offset. The server works out the placement again on the piece as it is now and compares it with its old fit.
- The client compares the answer with what it shows. It writes only if both agree, the placement is valid and the
  preview on show is still the same one. Going to another offset and back makes it another preview.
- If something differs, nothing is written. The new result shows **Changed · review before copying**, and it takes
  another press. A refused placement can't be copied.
- On an outdated trial a Copy only refreshes and never writes, also if the piece is back at its old pose.
- If the client gets another result than the server from the same fit, it drops its fit and goes on with B.
- If the server is a revision ahead, as a reply was lost, it sends its state and doesn't carry out the request. A step
  is never repeated. The wheel contacts of such an answer are unknown, not zero, and all marks go until the next survey.
- The right to write is used up *before* the clipboard is called, and a request is closed before its answer is handled.
  So a callback that comes back into the same code, or an exception, can't write twice.

### What counts as movement

These values were chosen, not measured. Only the maintainer decides on a change.

| What | Limit, inclusive |
| --- | --- |
| Speed of each grid | 0.1 m/s |
| Turning of each grid. For a confirmed wheel only the part across its axle | 0.01 rad/s |
| Position, wheel hub, each corner of the box, place on the planet | 0.02 m |
| Each unit vector of a direction, also the axle (about 0.1°) | 0.00175 |
| Copy: bottom, and slope, against the old fit | 0.02 m and 0.1°. All else must be exactly equal |

- Everything is compared with the pose at the *start* of the trial, never with the last update. Otherwise slow drift
  would never show.
- A loss stays, also when the piece comes back. Only a new check on the server ends it.
- A wheel counts as one only when its grid has a single block with a square cross-section and the wheel data names it. A
  spinning reference grid is never a wheel.
- `LivePiece.Moving` can't be used here, as it also counts a wheel that spins in place.
- A guest takes the poses of the other grids from its own copies when it first binds to the trial. A change that ended
  before is not noticed. The server's check at Copy covers it.
- A live paste can go over the 2 cm at some angles of a wheel, as the square cells reach farther at 45°, though the hub
  is fixed. A tracked rover keeps the bounds of its prefab.
- `MotionTrace` keeps the member, reason, value and limit of the first failure. It is for tests and probes.

**Parked rovers lose their trial easily.** In the game a rover on dirt was refused as its reference grid turned at
0.02144 rad/s. In seven trials with parked rovers, wider limits for turning and axles kept only the three that the
current ones keep. In five trials with movement the selection was already lost before the manoeuvre. Moving of the
chassis alone can't explain that. The limits stay, and so does the fresh check at Copy. On a deck a driven wheel at 4
rad/s moved the chassis by 57 mm and the hub by 30 mm, which counts as loaded motion.

**What was tried, and what a new attempt has to do.** The maintainer put this off on 20 December 2026: the release is
fine with the current limits.

- *The trials.* Seven of about 125 s each on a rover of 43 blocks with four wheels of 0.75 m radius, the handbrake on,
  four on dirt and three on a deck. Three held: two of four on dirt, one of three on the deck. The others were lost
  after 2 to 14 s, by the turning of the chassis, the speed of a wheel or the direction of an axle. The chassis moved by
  4.3 mm at most, and nothing by more than 2 cm. Host and server saw the same first loss in the same tick.
- *The wider limits.* 0.02 rad/s in place of 0.01 for the reference grid and across the axle of a wheel, and 0.0025 in
  place of 0.00175 for the direction of an axle. They delayed one loss from 2.1 to 5.7 s and kept no further trial.
- *In the five trials with movement* (drive, steer, roll, short taps, out and back) the selection was lost 51 to 283
  updates before the deliberate movement. So how fast a real movement is noticed was never measured. The first tap of
  the throttle reached 0.36 m/s in the next update, well over the limit of 0.1 m/s.
- *Never tried:* sustained slow drift, a return to exactly the first pose, and a guest.
- **A new attempt** first captures why the losses come, before any limit is changed. It has to tell the movement of the
  suspension from a deliberate or a cumulative one. It measures how long a trial holds through adjustment and Copy, on
  dirt and on a deck, and how soon it is refused on vehicles that are moved. It keeps the pose at the start as the
  reference, the 2 cm for positions, that a loss stays, and the fresh check of the server at Copy. A wider limit counts
  only for a dynamic piece with at least two confirmed wheels. A change of the limits needs a plan of its own and the
  maintainer's approval.

### Wheel marks

- The readings don't depend on the placement. A confirmed point is the first ray hit outside the build, checked from a
  second direction. The physics query names a grid and not a block, so only a tyre that is alone on its grid can own a
  mark.
- On a slope the hub can be above the ground while the tread rests on it. A confirmed contact of the tread comes first.
- A gap is shown only when every required probe confirms it, and then the smallest above the resting position. On
  terrain the 0.05 m of the resting offset are taken off, so a probe 0.01 m above its resting position reads 0.01 m on
  both surfaces. A miss, a skipped retry or readings that contradict each other leave it unknown. On a cross slope the
  far edge of the tread can still touch beside the probes. That is why it is called **Gap at probes**.
- The survey takes at most eight wheels within 24 columns and 72 casts. In Measure, Auto can't decide for a build with
  more than eight wheels and asks for a placement. Measure keeps its raw distances for deciding and for the log.
- Losing a deck only hides its marks. Losing a grid of the piece makes the trial stale.

### Drawing

- The client projects the grey box, the predicted bottom in amber, the guides and the points from the reply. It reads
  neither terrain nor physics for that.
- **The grey box is worked out when the trial binds,** from the cell bounds of every grid, also of wheels that the
  survey left out. It stays over steps and a verified Copy until a new start pose is taken. Read in each frame, it would
  pulse with a turning wheel. If the bounds of one grid are missing, no box is drawn. Never fill the gap from the bounds
  of the definition, as the box would then claim to show live blocks.
- The shift uses the effective box of the current reply in its live and predicted pose, along the stored up of the
  terrain.
- Lines are cut at the near plane before projection and then three pixels around the panels. Each cut goes back to a
  place in the world using the depth at both ends. Each piece left is a tapered `WhiteDot` quad, which respects depth. A
  faint dashed line goes on top, also where the line is visible.
- The grey box, its bottom and the dashes are 2 pixels wide, the amber bottom 3, the cyan guides 1. Guides have no
  dashes and need all four corners to agree within 2 cm horizontally. They change nothing about the selection.
- At most 20 edges can each leave four pieces after the cuts by three panels: 80 quads, and up to 32 dashes for each
  piece of the 16 edges that aren't guides.
- Submitting the outline with depth took 0.164 to 0.168 ms in the median against 0.050 to 0.053 ms for plain lines,
  measured on the client at 3440 × 1440. The time between two frames stayed at 16.67 ms. That was before the maintainer
  asked for thicker lines, and wasn't measured again.

### Budget

- At most eight authors with one job each, in the order they came. One job runs at a time.
- Per tick at most 500 terrain queries, or `Spawn.SamplesPerTick` if lower, and 500 steps of the fit. That is *apart
  from* the director's budget. With the default settings both together are up to 1,000 queries per tick.
- A request may take 600 ticks with its time in the queue. The server stops at 570, so that the answer still arrives. A
  job has at most 300,000 terrain queries. The needed ticks are worked out before, and what can't finish is refused at
  once.
- At most one full read of a group per tick, over all authors.
- "Busy" never replaces the job under way. Clear and Cancel go past the queue.
- After a job, one tick is left to a waiting pick. Without that, quick steps in B could keep every new author out.

### Steps while the server answers

In B, further turns of the wheel while a step is on its way only change one wanted value. It is absolute, never a list
of steps. It goes out once the reply is there, and only after an input sample taken *after* that reply. The game can
handle a message before this update's input, and a send straight from the reply would go out before a Cancel or Alt-Tab
was seen. The wanted value is dropped when an input sample is missed, and at Cancel, a loss, Busy, a timeout, a refusal
or a changed fit. A lost request is never repeated. Tested, but not seen with a slow server.

### Time until the display is usable

Measured on a host in an offline world with one live piece, 30 trials for each row. The time runs from the click to the
first draw and has neither the screen nor the system clipboard in it. Entries are median, 95th percentile and worst.
With **queued** each request waited 21 updates on the server.

| Mode | Queue | Action | Updates | Milliseconds | Longest frame interval (ms) |
| --- | --- | --- | --- | --- | --- |
| C | idle | Inspect | 4 | 72.3 / 74.3 / 74.4 | 22.4 / 23.1 / 23.1 |
| C | idle | Adjust | 0 | 1.3 / 1.5 / 4.2 | 16.7 / 17.0 / 19.6 |
| C | idle | Copy | 4 | 72.4 / 74.2 / 75.7 | 21.8 / 23.0 / 24.4 |
| C | queued | Inspect | 25 | 422.4 / 424.3 / 425.7 | 21.4 / 23.7 / 24.4 |
| C | queued | Adjust | 0 | 1.3 / 1.5 / 1.5 | 16.7 / 17.0 / 17.0 |
| C | queued | Copy | 25 | 422.5 / 424.0 / 424.4 | 21.8 / 23.9 / 24.0 |
| B | idle | Inspect | 4 | 72.4 / 75.8 / 76.1 | 21.8 / 24.5 / 24.8 |
| B | idle | Adjust | 2 | 39.1 / 40.9 / 41.0 | 20.9 / 22.9 / 24.0 |
| B | idle | Copy | 4 | 72.4 / 74.0 / 74.1 | 21.7 / 23.5 / 23.8 |
| B | queued | Inspect | 25 | 422.4 / 424.1 / 424.1 | 22.4 / 23.6 / 24.3 |
| B | queued | Adjust | 23 | 389.0 / 391.0 / 392.2 | 21.0 / 22.9 / 22.9 |
| B | queued | Copy | 25 | 422.5 / 424.7 / 424.8 | 21.4 / 23.3 / 23.5 |

Inspect and Copy took 893 terrain queries, Adjust none. Replies had 1,431 to 1,449 bytes. At another site 51 queries
were enough and Inspect took two updates.

## Loot rules in the tool

What a rule matches, and how loot is rolled, is in [the notes on loot](loot.md). The tool uses the same comparison,
`LootEligibility`.

### Reading the build

- `LootRead` takes the ray of the server and the block at the hit. It checks `BlocksCount` and the bounds of the grid
  before it goes through blocks. It doesn't use the full snapshot of Measure, as the builder of a terminal block can
  bring the contents of its inventory.
- A hit on armour is enough to scan the piece. The block must still be the same object at its minimum cell when the
  server answers.
- `LootScope` finds the piece in the cluster table and its rules with `ValueResolver.LootFor`. It takes the tracked
  parts of a split piece in the order of the loot queue, watches the grids it leaves out, and checks saved and live
  claims.
- Reading the owners can itself raise the event for a changed owner. So eligibility is checked once more before
  publishing. A transfer between NPCs that changes nothing keeps the scan.
- Pieces that are still being placed, and groups that cross the border of a piece, are refused. A paste takes only the
  aimed mechanical group and a loaded set, without processing and claims.
- **Without cluster tracking** every action except `clear` answers **Selection unavailable.** before a ray is cast.
  Never treat a build as a paste because the tracking is missing: a tracked piece would be shown with the wrong rules.

### Counting

`LootTally` looks at each rule by itself over the same candidates. A block counts once per rule, also with several
selectors or inventories. The numbers of the rules are those of the file, also after validation dropped one. When loot
is rolled, a later rule can still get a block that an earlier one skipped. The note that loot is pending is taken when
the result is published. It doesn't move the queue on and doesn't say that a block was filled.

### Copying a selector

Inspect needs a block with an inventory. Before it copies, the client checks the grid, the minimum cell, the block
entity and the definition again, also on a host. A newer wish to copy, lost rights or a lost focus withdraws the
permission. `LootSelector` strips the prefix of the builder, reads the selector back and escapes it for XML. Only a
subtype known to be empty gives a selector for all subtypes. A failed read gives no selector, and neither does a text of
more than 3,840 bytes.

### Limits of a scan

| What | Limit |
| --- | --- |
| Inspect | Aimed grid only, 8,192 blocks and 1,000,000 cells of its bounding box |
| Scan | The same limits together for up to 64 grids |
| Rule set | 256 rules and 4,096 selectors |
| Comparisons | 65,536 per job and 4,096 per update. Every selector counts for each distinct block definition, also if an earlier one matched |
| Server | Eight active jobs for 300 updates each, and eight kept scans |
| Checks of kept scans | 64 grids per update, and up to eight blocks of each scan per update |
| Reply | 4,096 bytes, up to eight rows of rules and 48 marks |

These limits are for authoring only. The game uses larger sets all the same. One job gets a turn per update, and all
authoring tools share the wait between picks. A new job can start comparing in the same turn, and a turn of its own
checks the hit and the candidates before the result goes out. Eight simulated guests at the limit of comparisons were
done after 136 updates.

Totals, the matches of the aimed block, the scope and the warnings always go out. If they don't fit, the request fails.
Rows and marks can be left out. The aimed block comes first, then blocks with several rules, then the others.

### Keeping a scan

- The client sends a sign of life every 300 updates. The answer renews its 1,200 updates without a new scan.
- Drawing the result renews 3,600 updates of being hidden. Showing only the choice of rules doesn't. In spectator mode
  the choice can be out of sight while the old result is drawn, so drawing, marks and the time hidden all ask the same
  question.
- `LootBinding` checks the blocks on the client and moves the marks with the grid. An edit ends the scan by an event. A
  silent change of one block on a full target can take 1,024 updates to be noticed. Putting items in or taking them out
  doesn't end it.
- When a scan ends by itself, only the scan goes. A newer choice of rules stays, also when its answer is still on the
  way. That is why the clean-up after it sends its own `Clear` and doesn't go through the typed `clear`, which cancels
  both.
- A result of the tool that ends says nothing while another tool is in use, in Inspect, or after it was hidden for too
  long.
- Feedback of the tool stays on the HUD and that of typed commands in the private chat, also when a reply comes late.

### Choosing rules with the wheel

- **A choice counts only once it was drawn.** The answer of the server alone doesn't allow a click, nor does the old
  name that stays on show while the next one loads. A click that comes too early is dropped and never becomes a scan
  with other rules.
- Steps made while a request is out are added up and go out in the next one. The client waits 6 updates between two
  requests, and the server answers one in 4 of its updates. It doesn't queue what comes too fast. The gap can close when
  a packet is late, so a refusal is no sign of a fault.
- A request ends after 180 updates from its sending, and more scrolling doesn't extend that. **Loading...** shows after
  15 updates.
- After an error or a timeout the last choice that was drawn comes back and has to be drawn again before a click.
  Without one the choice ends.
- A choice made with the wheel is only for pastes. A click without a new choice uses the last rules again only with the
  same live watch, connection and group. A typed scan of a paste always needs a name.
- The first notch goes to the rules of the last scan of a paste, also after that scan is gone.
- Names that don't fit into the packet of a later pick are left out and counted. Otherwise one could choose a set that
  can't be scanned.

**Two ways out look alike and must not be swapped.** `LootClient.LeaveTool` only takes back what was not yet clicked and
the right to copy. It is for the chat, a pause, a frame that couldn't be drawn and a changed key, and the choice stays.
`ExitLoot` ends the choice and drops its answers. It is for another tool, the tool put away and a typed Loot command.
Switching to Inspect ends the choice as well. `Reset` also forgets the scan and the set that the first notch goes to: at
a lost connection, lost rights, another player object and the end of the world. `/sy loot clear` forgets that set too.

## Which block a hit belongs to

`BlockAt` follows the rule of the game's welder for blocks with collision. It takes the cell 5 mm behind the surface. If
that is empty, `FixTargetCube` gives the nearest occupied one around it. The first is read in `MyDrillSensorRayCast`,
the second in `MyCasterComponent`. There is no test for close neighbours, so the nearest block counts.

**Moving parts are our addition.** A door leaf has a physics body of its own, so the lookup goes up its parents to the
block. By its model bounds the leaf of an open large door reaches 23 cm into the next cell.

Measured on the dev server with random rays at tilted grids, against the cells of the physics shape that was hit:

| Scene | Hits | Right |
| --- | ---: | ---: |
| Four walls, 192 blocks each | 31,718 | 31,718 |
| Nine example prefabs | 61,672 | 61,484 |

The game merges box shapes of neighbours, and there "right" only means a block within the merged shape. All 1,335 hits
on inventory blocks with a shape of their own gave that block. None of 103,523 hits was refused. The lookup finds no
block only if no cell around the point is occupied. The message for that stays, as it can still come.

- **Wrong blocks** came on 188 hits of the prefabs, mostly on armour slopes, panels and railings. On the Wheelbarrow it
  was 342 of 5,758, as its neon tubes lie on the surface of other blocks.
- **Tyres.** Where a tyre reaches into a cell beside its block, the block there can be named. That concerns only wheels
  that share a grid with other blocks.
- **Blocks without collision,** such as cameras, sensors, control panels and many interior lights, let the ray through.
  The block behind is named. The welder does find these.

Ways not taken:

- **The game's exact intersection as a second opinion.** For armour it compares the visible model, which can lie more
  than 2 cm from the collision shape. For blocks such as containers it moves the hit 10 cm along one axis of the grid
  and can land in the next block. So it refuses clear hits.
- **A test for close neighbours.** Neighbours touch, so it would refuse a rim of 2 cm around every face. An older test
  with boxes along the world's axes, which grow on a tilted grid, and the exact intersection refused more than half of
  the hits above.
- **Refusing a hit within 2 cm of another wheel.** It refused 202 hits, and 201 of them were right.
- **Reading the physics shape.** It would be right more often on slopes, but the game doesn't open it to mod scripts.

`LiveSelectionTest.CheckFaces`, `CheckLeaf` and `CheckNeighbour` hold this.

## Which builders a pick reads

`GridSnapshot.ReadSaved` asks the game for the builder of a block only for

- **Remote Controls,** for the flag of the main one. No interface for mods has it. Their builder runs no script and
  holds no inventory.
- **Blocks that a named removal rule matches** by shown name, type and subtype. `BlockRemoval.Named` collects the
  `RemoveBlocks` rules with a `Name` from all loaded content, as the definition that applies is known only after the
  read. A pick only asks for the builder with `copy = false`: a copy of a projector clones and remaps its loaded
  projection.

`IMyTerminalBlock.CustomName` returns the saved name if there is one, else a generated one: the display name of the
definition, with the block's number in the grid from 2 on. Only the builder tells them apart, where a name that was
never set is null. A rule must not match a generated name, because spawning reads the prefab and sees none. Setting
`CustomName` to the name a block already shows does nothing, so it stays unset.

`BlockData.Name` of any other live block is null. `PieceMeasurer` puts it into `SourceBlock`, which only the warnings
about prefabs show. Prefab analysis, spawning and Loot read no builders of live blocks.

**A builder read runs a script's `Save()`,** read in the game: `MyProgrammableBlock.GetObjectBuilderCubeBlock` calls
`UpdateStorage`, which runs `Save()` of a loaded script that has one and replaces the detailed info of the block. That
still happens for a programmable block that a named rule matches. In-game scripts were off in every world this was tried
in, so neither the effect nor the cost was ever seen.

Ways not taken:

- **Skipping the builder when the shown name can't be a generated one** would save a little, but hangs on how the game
  makes those names.
- **The shown name alone** would let Measure take out a block that spawning keeps.
- **The terminal property `MainRemoteControl`** needs a way for the case that another mod removed the control, which the
  suite can't test, and it trusts a getter that another mod can replace.

A trap for tests: making a second Remote Control the main one through that property doesn't clear the flag of the first.
`MainRemoteControlChanged` only tells the grid which one is main now. Take the flag from the first, then set the second.
The suite counts the reads with `SelectionWorld.Builders`.

## What a pick costs

Measured on the unchanged client in an offline world. One station has 1,440 blocks in 12 × 10 × 12 cells, 1,152 of them
terminal blocks: 936 containers with 24 stacks each, 96 programmable blocks with 3 million characters of program, 48
batteries, 48 lights and 24 LCD panels. The other has the same shape in armour. Each row covers 30 picks. Entries are
median, 95th percentile and worst in milliseconds. The draw interval is the longest one between two Draw calls during
the pick. No pick was refused, and the simulation speed stayed at 1.0.

| Action | Station | Server work | Draw interval |
| --- | --- | --- | --- |
| Measure Parent | terminal | 2.21 / 3.67 / 3.73 | 18.93 / 20.63 / 20.73 |
| Measure Parent | armour | 1.46 / 1.62 / 2.76 | 18.23 / 18.47 / 19.71 |
| Measure Child | terminal | 2.20 / 3.92 / 4.08 | 19.02 / 20.89 / 20.99 |
| Measure Child | armour | 1.44 / 3.00 / 5.32 | 18.28 / 20.29 / 22.39 |
| Ground Inspect | terminal | 6.38 / 8.04 / 8.04 | 18.92 / 20.63 / 20.73 |
| Ground Inspect | armour | 4.09 / 5.74 / 6.15 | 18.14 / 20.12 / 20.60 |
| Ground Copy | terminal | 4.20 / 5.91 / 5.92 | 18.75 / 19.01 / 19.36 |
| Ground Copy | armour | 2.66 / 4.18 / 4.26 | 17.95 / 19.81 / 20.07 |

- **A pick on the terminal station lengthens a frame** by 1.0 to 4.3 ms, 2.3 ms in the median. On armour the median is
  1.5 ms.
- **The 0.8 ms between the stations** are mostly the snapshot, 1.18 ms for a parent pick against 0.45 ms. Which part of
  reading a terminal block takes it was not measured.
- On the dev server a pick of 144 terminal blocks took 0.13 ms in the median without a builder and 0.20 ms with all of
  them.
- **Builders were most of the cost** while a pick read all of them: 5.87 ms in the median for a parent pick on the
  terminal station, 3.70 ms of it in `GetObjectBuilder`, and 16.22 and 10.25 ms for Inspect. A frame grew by 6.1 ms in
  the median. They also copy the inventories, whose share was not measured.
- An idle frame took 16.68 ms in the median. The views took 0.04 ms (Measure) and 0.21 ms (Ground) per Draw call, and a
  step of Ground in C 0.01 ms.
- Measure Parent takes one snapshot, Measure Child and Ground Copy two, Inspect three. The parent of the child picks had
  nine blocks. A large parent is read again on every child pick and adds its own snapshot.
- The longest interval was one of 22.39 ms on armour. The cause is unknown.
- These are intervals between Draw calls, not GPU frames, and they have no network time.

Smaller figures, on an earlier version of the messages: requests for a parent and an automatic child had 97 and 105
bytes, the replies 298 and 614 bytes. Nine simultaneous guests filled the queue of eight, and one got an immediate
refusal. The queue was empty after eight ticks. An idle client with a parent selected sent nothing, cast no ray and
allocated nothing.

## Grids out of range

A client of a dedicated server only has the grids within the sync distance, 3 km in the test world. A grid that isn't
there on a client can be gone or out of range.

- **Ground.** `GroundClient.OutOfRange` asks for each grid of the trial when the panel is drawn, so nothing has to be
  kept in step. It is for guests only. A host has every grid, so there a missing one is gone. Disabled physics or a
  removed wheel still read **Moved or stale**.
- **Ground doesn't refresh by itself** when the player comes back. After a refresh the trial has to be looked at before
  it can be copied, so the player chooses the moment. If a request was under way when the grid left, a second click can
  be needed. A click on the grey Refresh in the very frame the grid returns does refresh. That does no harm, as a
  refresh never copies.
- **Measure.** `MeasureView.Outlines` prepares the outlines as `Draw` does, and the panel shows the result right before
  they are drawn. The server watches only the parent, so a deleted child looks the same as one out of range. That is why
  the line says **Outline hidden · out of range or gone**. **Outline unavailable** means that the role has no outline:
  the grids of the parent changed on this client, or the outline was too large to send.
- The outline returns by itself when the player comes back (seen by a player).
- With a panel, `PreviewLayout` draws only the tags on the grids, which may use the room beside and below the panel. It
  has text of its own for the case that the panel doesn't fit the window.
- The lines for this in the Measure panel are optional. When height is short, the status line of a role goes before its
  **Reference**, and the **Reference** of the parent before the line of the child.

The suite draws nothing. Only unit tests and players can check these texts.

## Left on purpose

- **A build without a static grid and in several groups can't be measured if it is tracked.** Nothing in it stays in
  place, so no grid can stand for the whole.
- **Attachments and forces aren't used as evidence of support.**
  `SpaceEngineers.Game.ModAPI.IMyLandingGear.GetAttachedEntity()` gives what a gear is locked to, and
  `Sandbox.ModAPI.IMyShipConnector.OtherConnector` the other connector while the two are connected. Neither says which
  one carries the other: a build can hang from a ceiling or a wall by a lock. A ray can't tell a force either. So the
  survey goes by geometry.
- **A support between two undersides of a build isn't found.** A column takes the lowest underside at its place. If the
  build is carried higher up on the same vertical, as a hook over a wall is, that contact isn't seen. The author is
  asked to choose. A wrong mode doesn't come of it, as far as can be read in our code.
- **The survey asks for a mode where it could know better.** An explicit mode always helps, and a wrong pin would be
  worse:
  - overhangs close to terrain, which the maintainer accepted. In a trial all twelve were refused, also three with
    clearances of about 25, 60 and 100 mm;
  - long winged hulls on a cross slope. The wing downhill can lie lower than the belly that carries the weight, and take
    all 24 positions. In a simulation 20 of 152 readings of such hulls, on large grids with over 128 blocks at 12°,
    stayed open;
  - deep but real contacts on a steep deck. The first check for an overlap goes along the tilted ray, so on a deck of
    30° 26.42 mm along the normal can read as 30.30 mm. Worked out, not seen;
  - more than eight wheels, and an open frame around empty space, as the search compares boxes;
  - unusual collision shapes of modded blocks, terrain that is being changed, and very dense scenes. The survey expects
    ordinary ones.
- **A thin support between the positions can be missed,** see [above](#rays-alone-cant-decide). The search around the
  build is there for that.
- **Two small faults around "busy",** read in our code and never seen by a player:
  1. *A second refusal can stay without an answer.* Measure, Ground and Loot share one "busy" answer per guest in 15
     updates of the server (`AllowBusy`). A request that is refused within that time gets none, and the client waits for
     its own timeout: 300 updates in Loot, 600 in Ground. The client's picks are 18 of its updates apart. So with one
     author it needs a server that is much slower than the client.
  2. *A host can lose the parent on the screen only.* A parent pick that is refused as busy returns the generation 0
     (`MeasureServer.Failure` gives the real one only for a child). The client then clears the parent, though the server
     still has it. It takes a second pick within 15 updates (0.25 s) of one in Ground or Loot. The next pick puts it
     right. If it is ever fixed: return `CurrentGeneration(owner)` for a parent pick too.
- **Outlines don't grow with the distance.** At about 200 m the label is still readable and the outline nearly gone.
- **The parent blinks for one frame** on a new attempt, and has no box when the drawing was too large to send.
- **No warning when a pinned piece doesn't fit** into its parent ([why](#nothing-warns-when-a-piece-doesnt-fit)).
- **Ground pins with differently turned wheels** can move along a slope ([figures](#ground-pins)).
- **One measurement gives one pin.** Measuring many children and exporting them together was tried, with up to 64 slots
  or 65,536 bytes. The maintainer dropped it. The author writes the `Ref`. If XML with placeholders is ever written
  again, put a comma into the placeholder: it makes the `Ref` invalid as an id, so that the loader reports and drops
  that slot alone. A colon isn't enough.
- **A match of a copied build** can't tell a replaced block or two equal linked grids
  ([facing](#the-facing-of-a-copied-piece)).
- **A split during an applied pick.** If the child's grid splits while a guest's Shift + LMB is on its way, the red line
  asks for another try, but the result it would repeat is gone. The next Shift + LMB is a normal click and shows the
  suggestion again.
- **Three modes, each with its own part in the clean-up.** A fourth would touch about 13 files. Before one is built, give
  the clipboard one owner instead of eight lists of what to cancel, and put the cancelling in `ToolControls` in one
  place. For three modes it isn't worth it.
- **Parked rovers in Ground** keep the current limits ([why](#what-counts-as-movement)).
- **A real turn of the wheel back to exactly zero** is thrown away ([why](#the-mouse-wheel)).
- **A gap in the paste guard.** If a whole preview came and went between two input samples and its events were missed
  too, a click would get through. That worked in a scratch test and was never seen in the game.
- **The wheel offers other rules on a spawned piece.** The click then uses the piece's own rules and doesn't say that
  the choice was ignored. The panel names the set that was used. Decided by the maintainer.
- **After a failed start of the engine** Measure can say **No reply. Check your connection.** and a report **Retry once
  connected**. The cause is in the server's log. Read in the source, never tried.
- **Picks name the wrong block** on some slopes, beside some tyres and behind blocks without collision
  ([figures](#which-block-a-hit-belongs-to)).
- **The Measure box can stand off the visible sides,** as it goes around whole block cells. On a dumpster, whose sides
  are half blocks, that is about 25 cm (seen by a player). The maintainer accepted it. The Ground preview goes around
  whole cells too.
