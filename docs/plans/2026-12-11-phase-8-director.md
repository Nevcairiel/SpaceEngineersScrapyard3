# Phase 8: Director Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

> **Changed on 2026-12-12 (Hendrik), after tasks 1 to 7 were built: nothing of the director
> is saved.** The per-player travel records live in memory for the session; after a restart
> every player is new. Every place below that speaks of `Scrapyard.Travel`, `TravelText`,
> `Director.Load`, `Director.Text()`, saved fields of a record, the window of a save or a
> round trip of the records is history: the goal and the architecture, the *Spec* line's
> "travel point saved", the decisions under *Global Constraints* ("The travel records are a
> text of their own", "Saved per player"), the file lists, and in tasks 3 and 6 the text's
> format, the saved and the session fields, `Load` and `Text`. Task 8 says what was done
> instead; tasks 9 and 10 below are brought to it. The cluster table is saved as before.

**Goal:** Clusters appear around a travelling player without a command. The engine looks at
each player every few seconds, decides whether they have travelled far enough on a planet,
picks a theme and a site 2.5 to 10 km around them, checks the site against players, grids,
safe zones and other clusters, plans it and spawns it. Each player's travel record is saved
with the world. An admin sees what the director does and can switch it off.

**Architecture:** The director is plain engine logic in `Engine/Directing`, unit-tested
with fake players and fake terrain: `Director` runs the loop and keeps each player's
`PlayerTravel`; a `PlacementJob` is one attempt, from the theme pick over the candidate
sites to the spawn. What it needs of the game comes through two small interfaces:
`IDirectorWorld` (the players and the planets) and `ISiteCheck` (one reason to refuse a
candidate; players, clusters, grids and safe zones are four of them, and later checks are
added as further ones). The game's side is in `Game/Directing`. Plans are made by the
existing `PlanJob` and spawned by the existing `SpawnRunner.Spawn`. The travel records are
one text in a world variable of their own, `Scrapyard.Travel`.

**Tech Stack:** C# 6; `MyAPIGateway.Players.GetPlayers`; `MyGravityProviderComponent`;
`MySessionComponentSafeZones`, `MySafeZone`;
`MyGamePruningStructure.GetAllTopMostEntitiesInSphere`; `MyAPIGateway.Utilities`
variables; xUnit on net48.

**Spec:** `docs/Scrapyard-Reimplementation-Design.md` §5.1, §5.2, §4.3 (two stages), §8
(travel point saved), §9 (commands), §10. Notes: `docs/Scrapyard-Implementation-Notes.md`,
*Terrain sampling*, *Background work*, *Safe zones*, *Persistence*, *Pieces through the
spawn runner*, *Planet physics and dynamic grids*. Roadmap:
`docs/plans/2026-12-09-roadmap.md`, row 8 and the open points marked "Phase 8". Handoff:
`docs/plans/2026-12-11-phase-7-handoff.md` (deleted since; in the git history).

## Global Constraints

- Mod script code is C# 6 and must pass the MDK whitelist analyzer (no warnings in the build).
- Everything under `Scrapyard/Engine` imports only `System…`, `VRageMath…` and
  `Scrapyard.Engine…` (checked by `EngineIsPureTests`). Game calls live in `Scrapyard/Game`.
- No own wrappers for what .NET or the game provides. The engine uses `System.Random`.
- Files are written with LF line endings and follow `.editorconfig`.
- The game's state is touched on the game thread only.
- Nothing the game calls into the engine may throw. The director's update is guarded by the
  session like the tracker's and the runner's; inside it, one job that throws fails alone.
- The engine's saved data is set only in `SaveData()`, never in between (design §8), and
  taken out of the game's variables at unload.
- The order of draws of `ClusterRoll` and `PlanJob` does not change: recorded seeds keep
  their meaning. The director draws from generators of its own.
- Every game API is checked in the decompiled game before it is used; what was found goes
  into the notes in the same task, marked as read or as run.
- Each task stops for Hendrik's review. Commit only after approval, on `master`, without
  attribution lines, with a summary line of at most 72 characters and a wrapped body.
- Verification for every task: `powershell -File tools\Run-Tests.ps1 -TimeoutSeconds 590`
  ends with `RESULT: passed`. Unit tests only: `dotnet test Scrapyard.sln`.
- An in-game case removes every grid it spawned, never asserts a count on the session's
  table, and writes errors it provokes through a log of its own (handoff, section 3).

## Decisions taken with Hendrik (2026-12-11)

- **A loose parent is held until the pieces pinned on it are in.** A piece that is not
  static stays held in the place it came to, at rest, while a piece that hangs on it through
  plain pinned slots, directly or through others, is still waiting or being created. Then
  all are let go. The child comes exactly where it was authored (task 2).
- **No further site check is built now:** not dug ground, not water, not the voxel
  material, not trees and boulders. The design is prepared for them: every reason to refuse
  a candidate is an `ISiteCheck`, asked at the candidate and again with the finished plan
  before the spawn, and a later check is one more class in the list (task 4).
- **`/sy director` and `/sy director on|off`** (task 9). The status says whether it runs,
  what is in flight and, for each player, how far they have travelled of the trigger,
  whether an attempt is open, how long a retry waits and how the last attempt ended. `off`
  holds for the session; the director is on at every start. Nothing of it is saved.

## Scope calls made in this plan (for review)

- **The director's values are fields of a `DirectorSettings` object** with built-in
  defaults, not constants: the unit tests and the in-game case set their own, and phase 11
  fills the same object from the settings file. The defaults are first values to tune in
  the game:

  | Setting | Default | |
  |---|---|---|
  | `RunIntervalTicks` | 60 | a run of the director |
  | `PlayersPerRun` | 4 | |
  | `EvaluationIntervalTicks` | 900 | 15 s per player |
  | `TravelDistanceTrigger` | 6000 m | MES's default |
  | `SpawnChancePerTrigger` | 0.6 | |
  | `RetryDelayTicks` | 3600 | a minute |
  | `SpawnCooldownTicks` | 7200 | two minutes after a cluster of theirs landed, a player gets no new attempt (Hendrik, 2026-12-12); 0 or below: none |
  | `AreaRadius` | 15000 m | MES: 10 per 15 km |
  | `MaxClustersPerArea` | 10 | |
  | `MaxSpawnsInFlight` | 1 | |
  | `MinSpawnDistance` | 2500 m | to the cluster's circle |
  | `MaxSpawnDistance` | 10000 m | to its centre |
  | `MinPlayerDistance` | 2500 m | to the circle, any player |
  | `MinGridClearance` | 300 m | to the circle, any grid's box |
  | `MaxCandidatesPerJob` | 24 | |
  | `CandidatesPerTick` | 4 | checked without being planned |
  | `TravelSeen` | 50 m | moved level, over any number of evaluations, to have a direction |
  | `HeadingLifeTicks` | 7200 | two minutes; a direction that was not set anew in that time is none. A note that comes this long after the last one starts the way anew, so `Warnings()` warns of a life above 0 that is not over the gap between two evaluations (`EvaluationIntervalTicks` rounded up to a run) |

- **A direction of travel does not outlive the travel** (Hendrik, 2026-12-12, built with
  task 6). A heading that was not set anew for `HeadingLifeTicks` is dropped, while the
  place the next one is measured from stays, so that slow travel still adds up; a player
  who stopped then gets candidates spread evenly (design §5.2). A change of planet clears
  the heading and starts the way anew: measured from the old planet it meant nothing.
  Neither is saved.

- **A player's record is kept by identity id** (Hendrik, 2026-12-11), the id the game
  gives the player in this world, not by Steam id. Read in the game: it stays the same over
  a relog, a respawn and a restart of the server. It changes when a world has permanent
  death and the player respawns, and when the game has removed the identity of a player
  who was away long and built nothing; the new identity then starts anew, with a free
  first attempt. Bots are left out before.
- **The travel records are a text of their own in `Scrapyard.Travel`,** not lines in the
  cluster table. `TableText` stays at version 1, and a damaged text of one costs nothing of
  the other. A travel text that can't be read is logged as an error with its length and
  first 200 characters, and every player starts anew; the text is not kept (a lost record
  costs one free attempt, a lost table every cluster).
- **Saved per player:** the travel point with its planet (the planet's entity id), whether
  the first attempt is used, whether an attempt is open. Not saved: when a retry is due,
  when the player is looked at next, the direction of travel. After a load a player with an
  open attempt is tried at their first evaluation.
- **"Alive and in a character or grid"** is `Character != null && !Character.IsDead`, and
  the player's place is the character's, also in a seat: `IMyPlayer.GetPosition()` jumps to
  a remote-controlled block and is zero in the respawn screen.
- **A disabled safe zone is no safe zone,** as for the game.
- **Distance along the surface** is the angle between the two points as seen from the
  planet's centre times the planet's average radius.
- **The ring.** A candidate's direction is the direction of travel turned by `π·(u + v −
  1)` for two draws: any direction can come, ahead is the most likely, straight behind the
  least. With no direction of travel the two draws are made all the same and the turn starts
  from a fixed level direction. Its distance is drawn evenly by area between
  `MinSpawnDistance` plus the radius bound and `MaxSpawnDistance`. As built (task 4): with
  no direction of travel the turn is `π·(2u − 1)`, so the candidates are spread evenly
  (design §5.2), and the area is the ball's, not a flat disc's.
- **A candidate is taken to the ground before it is checked** (found in the review of task
  4). The ring gives a point at the planet's average radius, and the ground is often far
  from it: on EarthLike the average is 60000 m and the ground was measured at 61095 to
  61997 m. The checks measure straight through space to centres that lie on the ground, so
  a candidate left at the average radius would pass a cluster or a player right above it,
  be planned, and fail the whole job at the re-check. The placement job therefore asks the
  terrain once for each candidate, and the checks, the reservation and the planner get the
  point on the ground (task 5).
- **Clearances at a candidate use the rolled radius bound; before the spawn they are asked
  again with the plan.** There the radius is the plan's extent: the farthest corner of any
  piece's box from the centre, in the world, so a piece that overhangs its narrowed
  footprint or hangs high on a tilted parent is counted (roadmap, *Found in phase 5*).
- **Live clusters are kept off by their circles** in the engine's own check, besides the
  grid query: a cluster's ground stays taken when a grid of it was towed away.
- **A site is reserved from the moment its planning starts** until the plan is rejected or
  the job has ended. Between the anchor's arrival and the job's end the cluster has both a
  record and a reservation; the area count takes it once.
- **A theme whose roll gives nothing on the planet is passed over** and another is picked;
  when none is left the attempt has failed with "no theme for this planet".
- **The seed's two generators.** A job's seed is drawn from the director's master
  generator. The theme pick and the candidates come from `new Random(Seeds.Mix(~seed))`,
  the content from `ClusterRoll` as ever, so `/sy theme <theme> seed <n> at <site>` repeats
  what the director logged.
- **A director that is switched off** starts no attempt, and ends every job that has not
  begun to spawn, without a retry delay; a job that spawns is finished. Open attempts stay
  open.
- **Shared sample budget.** The director's jobs take from the tick's
  `SpawnSettings.SamplesPerTick` first; the runner's own plans (commands) get what is left.
- **Not built, and why:**
  - *The terrain re-check for a plan that waited.* A plan is spawned in the tick it is
    finished; nothing waits. Dug ground at a site is the site check Hendrik left out.
  - *A stop at the first failure that comes from the map alone.* A rejection does not say
    whether the ground or the content caused it. A job is bounded by
    `MaxCandidatesPerJob`, a rejected candidate costs about 50 samples, and the status
    counts attempts and spawns per theme, which shows a theme that never fits.
  - *One try for a scattered piece instead of 8.* It would move every recorded plan and buys
    nothing: the director's candidates fail at the anchor, not at the scatter.
  - *A typed second stage of conditions* (design §4.3). No such condition exists. When one
    does, it is an `ISiteCheck` that reads the candidate's theme.
  - *`MyPlanet.PrefetchShapeOnRay`* to spare a hold its ticks: untried, and the hold works.
  - *Nothing hears of clusters that end at load:* phase 10.

## What is already known

Read in the decompiled game on 2026-12-11 (the decompiled types are in this session's
scratchpad, `phase8-api`). **None of it had run when the plan was written.** Task 1 ran
what the plan stands on and wrote all of it into the notes, marked as read or as run; what
it found is under Task 1, and the one point it found wrong is struck below.

- **Whitelist.** `MySafeZone`, `MySessionComponentSafeZones`, `MyGamePruningStructure`,
  `MyEntityQueryType`, `MyGravityProviderComponent` (all `Sandbox.Game.Entities`) are
  allowed. `MyGravityProviderSystem`, `MySession`, `MyPlanetEnvironmentComponent` and
  `MyPlanetSurfacePlacement` are not. ~~C# 6 can't call a method with an `in` parameter
  (`GetWorldGravityNormalized`) or read a `ref` property (`WorldMatrixRef`).~~ Wrong: both
  compiled and ran in task 1. The mod's own code is C# 6 all the same (*Global
  Constraints*): the version limits what a mod writes, not which of the game's members it
  calls.
- **Players.** `GetPlayers(list, filter)` appends the connected players, bots among them
  (`IsBot`), and does not clear the list. `GetPosition()` is the controlled entity's
  place: the character, the seat's block, a remote-controlled block wherever it is, and
  zero when nothing is controlled, which is so from 5 s after a death until the respawn.
  `Character` is the same object on foot and seated, the body for a while after a death,
  then null.
- **Gravity.** `MyGamePruningStructure.GetClosestPlanet(position)` gives the planet whose
  box holds the point, null outside. The box can be smaller than the gravity sphere (by
  the numbers, on Pertam a point 2 km over the ground on an axis is outside), so the
  director keeps the planets itself and asks each one's
  `Components.Get<MyGravityProviderComponent>().IsPositionInRange(position)`, one distance
  compare.
- **Safe zones.** `MySessionComponentSafeZones.SafeZones` is every zone, enabled or not, a
  new list per call; `GetSafeZonesInAABB(box, buffer)` appends a coarse superset by 5 km
  cells. `MySafeZone`: `Shape` (sphere or box), `Radius`, `Size`, `Enabled`,
  `Contains(Vector3D)`, which is right for both shapes and ignores `Enabled`.
  `Contains(BoundingBoxD)` is inverted and not to be used. A sphere against a box zone:
  `new MyOrientedBoundingBoxD(zone.PositionComp.LocalAABB, zone.WorldMatrix).Intersects(ref sphere)`.
- **Grids near a point.** `MyGamePruningStructure.GetAllTopMostEntitiesInSphere(ref
  sphere, list, MyEntityQueryType.Both)` appends to the caller's list, allocates nothing,
  and tests the sphere against each entity's stored box. It returns the planet, voxel
  maps, characters, floating objects, safe zones and grids, also a grid marked for close
  and one without physics; none of it depends on a player being near. The planet is one
  leaf, so a query of 1 to 2 km on a surface is not expensive by the code.
- **Site checks that were left out** (for the notes): the voxel material is
  `MyVoxelBase.GetMaterialAt(ref Vector3D)`; dug ground is seen by
  `MyPlanet.GetIntersectionWithLine` or coarsely by `GetVoxelContentInBoundingBox_Fast`,
  the storage's own "was this range modified" is not reachable; trees and boulders exist
  only in environment sectors, which are not there 2.5 km from every player, and the
  game's call that makes and clears them is not on the whitelist; the water mod answers on
  mod message 50271 (`WaterAPI` in the MES reference).

## File Structure

```
mods/ScrapyardCore/Data/Scripts/Scrapyard/
  Engine/Directing/
    DirectorSettings.cs    the director's values with their defaults
    IDirectorWorld.cs      IDirectorWorld, PlayerState, PlanetGround
    PlayerTravel.cs        one player's record; Travel: distance along the surface, far enough
    TravelText.cs          the records as a string and back
    ISiteCheck.cs          ISiteCheck, SiteCandidate
    SiteChecks.cs          PlayersCheck, ClustersCheck, Reservations
    ThemePick.cs           the weighted pick among the themes of a planet
    CandidateRing.cs       a candidate centre in the ring
    PlanExtent.cs          how far a plan reaches from its centre in the world
    PlacementJob.cs        one attempt: theme, candidates, plan, re-check, spawn
    Director.cs            the loop: who is looked at, limits, chance, attempts, outcomes
    DirectorStatus.cs      the lines of /sy director
  Engine/Spawning/
    IPieceFactory.cs       IPieceHandle gets KeepHeld
    SpawnJob.cs            keeps a parent held while what is pinned on it is on its way
  Engine/Commands/AdminCommand.cs   + Director
  Game/Directing/
    GameDirectorWorld.cs   the players and planets of the game
    GridsCheck.cs          no grid near a candidate
    SafeZonesCheck.cs      no safe zone at a candidate
  Game/Spawning/
    PieceHandle.cs         holds for KeepHeld as it holds for the ground
    SpawnRunner.cs         Update takes the samples already spent in the tick
  Game/Commands/CommandServer.cs    + the command
  Game/ScrapyardSession.cs          owns the director; its update, save, load, unload
mods/ScrapyardTests/.../Tests/Cases/
  HeldParentTest.cs, DirectorTest.cs, TravelSavedTest.cs
projects/ScrapyardUnitTests/Directing/   one test class per engine class
projects/ScrapyardUnitTests/Spawning/    SpawnJobTests, FakePieceFactory (extended)
```

## Review Focus

What the design implies and no listed happy path exercises. Each has its test in the task
named.

1. **The player of a running job is gone:** disconnected, dead, off the planet. The job
   goes on; its outcome is written to the record by identity id; when a cluster spawned the
   travel point moves to where the player was seen last on the job's planet. Nothing
   throws. (Task 6)
2. **A record whose planet is no longer in the world,** or that was saved on another planet
   than the player stands on: far enough, the chance applies, and nothing asks the missing
   planet for anything. (Tasks 3, 6)
3. **Two players side by side pass their travel check in the same run.** The second finds
   the first one's job in flight: with one job allowed the second waits for their next
   evaluation, without a retry delay and without having rolled (Hendrik, 2026-12-12; an
   attempt is opened by the roll, which comes after the slot); with two allowed both count
   in the area and their sites can't overlap. (Task 6)
4. **Something of the game throws inside a job:** a site check, the terrain, the spawn. The
   job fails as an attempt with the error logged once, its reservation is released, the
   player waits the retry delay, the other jobs and players go on. (Tasks 5, 6)
5. **Nothing can be placed for a long time:** no theme for the planet, an owner faction
   that is gone, ground where no candidate fits, an area that is full. Each costs one
   attempt per retry delay, never one per evaluation or per tick, and the travel point and
   the open attempt stay. A placement slot that is busy is not among them: it costs the
   waiting player one evaluation, which starts no job and writes no line. (Tasks 5, 6)

---

### Task 1: Spike: the game's side of the director

**Done (2026-12-11).** A throw-away case ran on the dev server in four runs of the suite, with
a small part in the second session; its code is removed. Every finding is in the notes,
marked as run or read (*Director*, the new section; *Safe zones*; *Background work*;
*Planet physics and dynamic grids*). What it means for the tasks below, which were brought
to it:

- **The held parent (task 2) stands.** The example's truck held 120 ticks stood as well as
  one let go at once (0.012 to 0.040 m against 0.035 to 0.043 m). Held while its
  wheelbarrow came 92 ticks late, the truck moved 0.03 m when let go and the wheelbarrow
  lay where it lies without a delay: 0.364 m and 10.79° off its authored place in 10 of
  12, 43° in 2, never fallen over. Without delay and hold it fell over once in 12 and lay
  at 27° or 43° in 3. The 0.364 m and 10.79° are the wheelbarrow settling onto its legs,
  so task 2's case was given limits that hold this, and the job without the delay is
  logged beside it, not asserted against.
- **One site breaks the truck, held or not: the ground.** At one of six sites the truck
  lost 28 to 62 of its 509 blocks as the planet's collision came, with only the engine's
  own ground hold as well as with the long one. Nothing else was within 50 m, and the
  truck was not planned into the ground (its lowest faces 0.045 m over the meshed ground,
  the box 0.005 m over the physics shape). The slope there is 14.3° against the `Loose`
  profile's 15°, and the wheelless truck's flat armour underside rests on two diagonal
  corners; it rocks and slides, and its underside blocks break, the first time at that
  pose but not the second. Not caused by the hold; a lower `MaxSlope` for the truck is
  the content's (Hendrik's) matter. Task 2's case keeps to ground where the truck stands.
- **A mod can make and remove safe zones** (`MyObjectBuilder_SafeZone` through
  `CreateFromObjectBuilderAndAdd`, or `MySessionComponentSafeZones.CrateSafeZone`;
  `Close()`), so task 7's case tests `SafeZonesCheck` on real zones. `Contains(point)` and
  the plan's sphere test were right for spheres and turned boxes; `GetSafeZonesInAABB` is a
  coarse superset by 5 km cells; a disabled zone still answers `Contains`.
- **Gravity, not the box (task 7).** On EarthLike the planet's box (half side 131072 m)
  reaches past its gravity (`GravityLimit` 103093 m): `GetClosestPlanet` gave the planet
  100 m outside its gravity. `IsPositionInRange` was right on both sides of the limit.
- **The grid query (task 7).** `GetAllTopMostEntitiesInSphere` with 300 m and 2000 m took
  0.0007 ms a query on the test planet, appends to the list, and still returns grids closed
  in the same tick, marked for close; they are gone in the next.
- **The planet's entity id is kept over a save** (run) and over Save As (read): the travel
  record's planet id (task 3) holds.
- **Players (tasks 7, 9).** `GetPlayers` gave no entry on the test server and did not
  throw. Read: `IMyPlayerCollection.TryGetIdentityId(ulong steamId)` gives 0 for a Steam id
  nobody has and the identity of a player who is not connected; `DisplayName` is the
  platform account's name.
- **Correction to *What is already known*:** a mod can call a method of the game with an
  `in` parameter (`GetWorldGravityNormalized`) and read a `ref` property
  (`WorldMatrixRef`); both compiled and ran. The game's compiler is still fixed to C# 6
  (read again): that limits the syntax a mod writes, not the members it calls (notes,
  *Director*). Nothing in the plan used either member.
- The left-out site checks were called once: `GetMaterialAt`, `GetVoxelContentInBoundingBox_Fast`
  and `GetIntersectionWithLine` compile and answer (notes, *Director*).

- [x] **Step 1: It compiles in the mod.**
- [x] **Step 2: Planets and gravity.**
- [x] **Step 3: Players on an empty server.**
- [x] **Step 4: Grids near a point.**
- [x] **Step 5: Safe zones.**
- [x] **Step 6: A long hold,** and the held parent with its child.
- [x] **Step 7: The notes, and this plan brought to the findings.**

### Task 2: A loose parent is held until its pinned pieces are in

**Files:**
- Modify: `Engine/Spawning/IPieceFactory.cs`, `Engine/Spawning/SpawnJob.cs`,
  `Game/Spawning/PieceHandle.cs`, `Game/Spawning/PieceFactory.cs` (takes a piece up again
  that it had let go and that is told to stay),
  `projects/ScrapyardUnitTests/Spawning/SpawnJobTests.cs` and `FakePieceFactory.cs`,
  `Tests/GameTestList.cs`, the notes (*Pieces through the spawn runner*)
- Create: `Tests/Cases/HeldParentTest.cs`

**Interfaces:**
- Produces:
  ```csharp
  public interface IPieceHandle
  {
      // …
      /// <summary>While true, a piece in the world that is not static is kept where it came, at rest. Safe in any state.</summary>
      bool KeepHeld { get; set; }
  }
  ```
- `SpawnJob.Step`, after it has looked at the started pieces and started new ones, sets
  `KeepHeld` on the handle of every piece that is `Started` or `Added`: true while any
  piece that hangs on it through `PieceKind.Pinned` links, directly or through other pinned
  pieces, is `Waiting` or `Started`; false otherwise. It is set from the step that starts
  the piece, not from the one that sees it in the world: the factory's update comes before
  the job's step, and a piece that found its ground in the tick it arrived would be let go
  for a tick before the job could say that it is to stay. `Cancel` sets it false on every handle it does
  not discard. A handle that throws in the setter fails nothing: the step goes on and the
  exception leaves it afterwards (`Calls.Each`).
- `PieceHandle`: a piece without a static grid records its grids' matrices when it
  arrives, also a plain pinned one. `Hold()` puts them back while the ground is still
  looked for (as now, terrain pieces only, at most `MostHoldTicks`) **or** `KeepHeld` is
  true. `IsOpen` stays true while it holds. The "let go after 60 ticks" line is logged
  when the ground's wait ends, once, whether or not `KeepHeld` goes on.

- [ ] **Step 1: Unit tests** in `SpawnJobTests` with `FakePieceFactory` (whose handles
  record every value `KeepHeld` was set to): a parent with a pinned child is kept held from
  the step that starts it until the step that sees the child added; a child that fails,
  and one that times out, lets the parent go in that step; a grandchild pinned on the child
  keeps both held; a scattered or ground-pinned child holds nothing; a cancel lets every
  added piece go; a job without pinned pieces never sets it true.
- [ ] **Step 2: Run them.** Expected: FAIL, `KeepHeld` does not exist.
- [ ] **Step 3: Implement** in `SpawnJob` and `FakePieceFactory`, then `PieceHandle`.
- [ ] **Step 4: The in-game case `held-parent`,** with a table, tracker and runner of its
  own and a wrapped factory that keeps the wheelbarrow's start back for 90 ticks (the
  pattern of `TrackingTest.Starts`): the example's truck with the wheelbarrow pinned on it
  (`CommandsTest` has the structure's key). It asserts that the truck's grids stand within
  0.05 m of where they came in every tick until the wheelbarrow is in the world; and that
  300 ticks after the job ended the wheelbarrow stands within 0.45 m and 15° of its
  authored place on the truck, measured in the truck's frame (task 1: it settles onto its
  legs, 0.364 m and 10.79° off, at most sites; at one site it lay at 43°, held or not, so
  the case's site is one where it stands). The same job without the delay is run and its
  numbers logged beside, not asserted against: in task 1 it fell over once in 12 and lay at
  27° or 43° in 3. Limits are corrected to what three runs measure, and the measured
  numbers go into the notes.
- [x] **Step 5: Measured: a loose piece held clear of the ground does not help.** Task 1
  found a site of 14.3° where the truck loses blocks of its underside in the ticks the
  planet's collision arrives. A throw-away case, removed again, spawned the truck lifted
  along its up by 0 m, 0.05 m and 0.1 m, held until the ground was found, then let go, in
  9 runs of the server (notes, *Planet physics and dynamic grids*, with the table). The
  first truck at that site in a session broke in 9 of 9 runs, at every lift (2 to 65
  blocks); every later truck there, 18 of 18, lost none, at every lift. At the sites where
  it stands, the lift only made it land faster (0.33 m/s without, about 0.7 m/s from 0.1
  m). So the gap under the piece is not the cause: something happens once per session at
  that place, when the planet first makes its collision there. **No lift is built.** An
  investigation after it (notes, the same section) found what that is: the first truck's
  break cuts the planet's voxels under it (the game's grid-destruction cutouts, world
  setting `EnableVoxelDestruction`), the cut stays in the planet's storage, and later
  trucks lie in it. Why the first is struck as the collision comes is not established.
  Nothing a mod can call avoided it, `MyPlanet.PrefetchShapeOnRay` before the spawn
  included (4 of 4 broke), nor a piece set down there first, a longer hold or lowering it
  slowly; so nothing is built for it in phase 8.
- [ ] **Step 6: Run the suite.** `RESULT: passed`. The handoff's point about the
  wheelbarrow that falls over on the Farm's truck is looked at again in this case and the
  notes say what was seen (task 1: on the truck alone it fell over once in 12 without the
  hold, never with it). Stop for review; commit.

### Task 3: Settings, the world's interfaces, travel records

**Files:**
- Create: `Engine/Directing/DirectorSettings.cs`, `IDirectorWorld.cs`, `PlayerTravel.cs`,
  `TravelText.cs`; `projects/ScrapyardUnitTests/Directing/DirectorSettingsTests.cs`,
  `TravelTests.cs`, `TravelTextTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public sealed class DirectorSettings
  {
      // One public field per row of the table under "Scope calls", with its default.
      /// <summary>What is wrong with the values, one line each, or none: AreaRadius below MaxSpawnDistance (design §5.1).</summary>
      public List<string> Warnings();
  }

  /// <summary>A connected human player as the director sees them.</summary>
  public struct PlayerState
  {
      public long Id;             // identity id
      public string Name;         // as the game shows it, for the status
      public bool Alive;          // has a body that is not dead
      public Vector3D Position;   // the body's; meaningless when not Alive
      public bool InSafeZone;
      public long Planet;         // the planet whose gravity they are in; 0: none
  }

  public sealed class PlanetGround
  {
      public long Id;             // the planet's entity id
      public Vector3D Centre;
      public double Radius;       // average
      public PlanetInfo Info;
      public ITerrain Terrain;
  }

  public interface IDirectorWorld
  {
      /// <summary>Appends every connected human player.</summary>
      void Players(List<PlayerState> into);
      /// <summary>Null: the world has no such planet.</summary>
      PlanetGround Planet(long id);
  }

  public sealed class PlayerTravel
  {
      public long Id;             // identity id
      // Saved.
      public bool HasPoint; public Vector3D Point; public long Planet;
      public bool FirstUsed; public bool Open;
      // Of this session.
      public long EvaluateAt; public long RetryAt;
      public bool Seen; public Vector3D Last;      // where they were at the last evaluation
      public Vector3D From;                        // where the way of the next heading starts
      public Vector3D Heading;                     // unit vector, level where they are now, or zero
      public bool InFlight;                        // a job of theirs runs
      public string Outcome;                       // how the last attempt ended, for the status
  }

  public static class Travel
  {
      public static double AlongSurface(Vector3D a, Vector3D b, Vector3D centre, double radius);
      /// <summary>No point yet, a point on another planet, or the trigger distance along the surface. A point within a metre of the planet's centre, or a radius not above 0, is far enough too: neither can be measured from.</summary>
      public static bool FarEnough(PlayerTravel record, PlayerState state, PlanetGround planet, double trigger);
      /// <summary>Notes where the player is. The heading becomes the level part of the way from <c>From</c> once that is at least <paramref name="seen"/> metres, and <c>From</c> moves there; until then the kept heading is made level at the new place (zero when nothing level is left) and <c>From</c> stays, so that slow travel adds up.</summary>
      public static void Note(PlayerTravel record, Vector3D position, Vector3D up, double seen);
  }

  public static class TravelText
  {
      public const int Version = 1;
      public static string Write(IEnumerable<PlayerTravel> records);
      /// <summary>Null with an error that names the line. Never throws.</summary>
      public static List<PlayerTravel> Read(string text, out string error);
  }
  ```
- The text, in `TableText`'s manner (line feeds only, `|`, invariant culture, numbers
  written by the same rules as the table's):
  ```
  scrapyard-travel|1
  player|IdentityId|HasPoint|x|y|z|Planet|FirstUsed|Open
  ```

- [ ] **Step 1: Unit tests.** `AlongSurface`: a quarter of a ball's circumference; the same
  point from two heights gives 0; two points 1 m apart on a 60 km ball give 1 m within
  1e-6. `FarEnough`: no point; another planet; 5999 m and 6001 m at a trigger of 6000; a
  point on a planet id the state does not have. `Note`: the first note gives no heading;
  40 m keeps the old one; 60 m sets it level and of length 1; a climb straight up sets
  none; a later way replaces the heading; two notes of 30 m the same way set one (slow
  travel adds up), 30 m out and 30 m back set none; a kept heading is made level at the
  note's `up` (a note under 50 m with another `up`), and is zero when it pointed along it. `TravelText`: what is written is read back bit for bit, for extreme values (`NaN`,
  `long.MinValue`, a point without `HasPoint`); an empty list; every damaged form
  `TableTextTests` has for the table (cut off, a field too many, a number in another
  culture, a newer version, an identity id twice) gives null and names the line.
  `DirectorSettings`: the defaults give no warning; an `AreaRadius` of 5000 gives one.
- [ ] **Step 2: Run them.** Expected: FAIL, the types do not exist.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: `dotnet test Scrapyard.sln`** passes, `EngineIsPureTests` among them. Stop
  for review; commit.

### Task 4: A site: the theme, the ring, the checks

**Files:**
- Create: `Engine/Directing/ISiteCheck.cs`, `SiteChecks.cs`, `ThemePick.cs`,
  `CandidateRing.cs`, `PlanExtent.cs`; a test class for each in
  `projects/ScrapyardUnitTests/Directing/`

**Interfaces:**
- Produces:
  ```csharp
  /// <summary>A place a cluster may come to, as a circle on the ground.</summary>
  public sealed class SiteCandidate
  {
      public long Job;             // the placement job that asks; its own reservation does not refuse it
      public long Player;          // who triggered it, by identity id
      public PlanetGround Planet;
      public ThemeDef Theme;
      public Vector3D Centre;
      public double Radius;        // the rolled bound, or the plan's extent
      public ClusterPlan Plan;     // null until the site is planned
  }

  /// <summary>One reason a cluster can't be at a place. Asked for each candidate, and again with the plan before the spawn.</summary>
  public interface ISiteCheck
  {
      string Name { get; }         // one word for the log and the status: players, clusters, grids, safezones
      /// <summary>Null: nothing against it. Else why, in words for the log.</summary>
      string Refuse(SiteCandidate candidate);
  }

  public struct Reservation { public long Job; public Vector3D Centre; public double Radius; }

  public sealed class Reservations
  {
      public IList<Reservation> All { get; }
      public void Reserve(long job, Vector3D centre, double radius);   // replaces the job's own
      public void Release(long job);
  }

  /// <summary>No player nearer to the circle than the distance.</summary>
  public sealed class PlayersCheck : ISiteCheck
  {
      public PlayersCheck(IDirectorWorld world, double minPlayerDistance);
  }

  /// <summary>Off the circle of every ended cluster and of every other job's site, and the clearance off every live cluster's.</summary>
  public sealed class ClustersCheck : ISiteCheck
  {
      public ClustersCheck(ClusterTable table, Reservations reservations, double minGridClearance);
  }

  public static class ThemePick
  {
      /// <summary>By weight among the themes whose conditions hold on the planet and whose key is not in <paramref name="without"/>, gone over in ordinal key order. One draw, none when nothing is left. Null: nothing is left.</summary>
      public static ThemeDef From(ContentRegistry content, PlanetInfo planet, Random random, ICollection<string> without);
  }

  public static class CandidateRing
  {
      /// <summary>Two draws for the direction, one for the distance (above, "The ring"). The point lies at the planet's average radius from its centre, whatever the player's height; the placement job takes it to the ground before anything measures to it. The distances are along the surface at that radius, from the point under the player.</summary>
      public static Vector3D Centre(Vector3D player, Vector3D planetCentre, double planetRadius, Vector3D heading, double nearest, double farthest, Random random);
  }

  public static class PlanExtent
  {
      /// <summary>From the plan's centre to the farthest corner of any piece's box in the world, and at least the plan's Radius.</summary>
      public static double Of(ClusterPlan plan);
  }
  ```
- A player is measured to the circle straight through space: distance to the centre minus
  the radius. Dead players are not asked; players on another planet are far away anyway.
- `ClustersCheck` reads `ClusterTable.Ended` and `Live` as they are in the tick it is
  asked; a record with a centre that is no finite number refuses nothing.

- [ ] **Step 1: Unit tests.** `ThemePick`: a theme for another planet is never picked; over
  10000 draws weights 1 and 3 come out near 1 to 3; the order of the registry's dictionary
  does not matter (two registries filled in opposite order give the same sequence);
  `without` leaves a theme out; nothing left gives null and draws nothing; a weight of 0 is
  never picked. `CandidateRing`: every centre lies between the two distances along the
  surface from the point under the player, also for a player 3 km up; over 10000 draws with
  a heading more than half lie within 60° of it and some lie behind; with no heading the
  four quarters are near even; the same generator gives the same centres. `PlayersCheck`: a
  player 2400 m from the circle refuses, 2600 m does not, a dead one never; the reason
  names the distance. `ClustersCheck`: overlap with an ended entry, with another job's
  reservation, not with the job's own; a live cluster within the clearance; a touch at
  exactly the sum of the radii does not refuse. `PlanExtent`: a plan of one piece is the
  farthest box corner; a tall piece on a tilted parent reaches further than `Radius`;
  never under `Radius`.
- [ ] **Step 2: Run them.** Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: `dotnet test Scrapyard.sln`** passes. Stop for review; commit.

### Task 5: The placement job

**Files:**
- Create: `Engine/Directing/PlacementJob.cs`,
  `projects/ScrapyardUnitTests/Directing/PlacementJobTests.cs`

**Interfaces:**
- Consumes: tasks 3 and 4; `ClusterRoll.Roll`, `PlanJob`, `IFactions.FounderOf`,
  `SpawnJob`.
- Produces:
  ```csharp
  public enum PlacementState { Running, Spawned, Failed }

  /// <summary>What a job needs that is the same for every job of a director.</summary>
  public sealed class PlacementParts
  {
      public ContentRegistry Content;
      public DirectorSettings Settings;
      public IList<ISiteCheck> Checks;      // asked in this order
      public Reservations Reservations;
      public IFactions Factions;
      /// <summary>SpawnRunner.Spawn: starts the plan's job; the callback comes once when it has ended.</summary>
      public Func<ClusterPlan, long, Action<SpawnJob>, SpawnJob> Spawn;
      public Action<string> Log;            // whole lines, with the "Scrapyard: " prefix
  }

  public sealed class PlacementJob
  {
      public PlacementJob(long id, long player, int seed, Vector3D from, Vector3D heading, PlanetGround planet, PlacementParts parts);
      public long Id { get; }
      public long Player { get; }
      public int Seed { get; }
      public PlanetGround Planet { get; }     // as given; the director moves the travel point on it
      public PlacementState State { get; }
      /// <summary>When Failed: why, in one line.</summary>
      public string Failure { get; }
      public ThemeDef Theme { get; }          // null until picked
      public int Candidates { get; }          // tried so far
      public bool Spawning { get; }           // its spawn job runs
      public SpawnJob Job { get; }            // null until then
      /// <summary>One tick's work. Returns the terrain samples it took, at least 1 while it plans.</summary>
      public int Step(int sampleBudget);
      /// <summary>Ends a job that is not yet spawning as Failed with this reason, its reservation released. Nothing happens to one that spawns or has ended.</summary>
      public void Cancel(string why);
  }
  ```
- **What a job does,** in this order, over as many steps as it takes:
  1. *The theme and the content,* in its first step, from `new
     Random(Seeds.Mix(~seed))`: `ThemePick.From`, then `ClusterRoll.Roll(content, theme,
     planet.Info, seed)`; a roll of null puts the theme's key into `without` and picks
     again. No theme: Failed, `no theme for this planet (<generator>)`. Then the owner:
     `Factions.FounderOf(theme.Owner)` null or 0: Failed, with `CommandServer`'s words for
     both cases. A bound too large for the ring (`MinSpawnDistance + RadiusBound >
     MaxSpawnDistance`): Failed, naming both numbers. Before any of it: a planet whose
     radius is not above 0 or no finite number, or a `from` that is no finite number:
     Failed, saying which (`CandidateRing` gives a meaningless point for them, and the
     checks pass a point that is no number).
  2. *Candidates.* `CandidateRing.Centre` from the same generator, with `nearest` =
     `MinSpawnDistance + RadiusBound`. The point is taken to the ground with one
     `planet.Terrain.SurfaceAt`, which is one sample of the step's budget and of what `Step`
     returns; a ground point that is no finite number ends the candidate as refused by the
     ground. The checks in order, with the point on the ground as `Centre`; the first that
     refuses ends the candidate. At most `CandidatesPerTick` candidates are refused in one
     step. A candidate that passes is reserved (the point on the ground, `RadiusBound`) and
     planned: a `PlanJob(rolled, planet.Terrain, centre)` with that point as its site,
     stepped with what is left of the step's budget, over steps.
  3. *A plan that is rejected* releases the reservation and goes on with the next
     candidate. After `MaxCandidatesPerJob` candidates: Failed, `no site in 24 candidates:
     players 2, grids 5, safezones 0, clusters 1, the ground 16`, the names being the
     checks' own.
  4. *A finished plan* is asked again: every check with `Plan` set, `Centre` the plan's
     and `Radius` `PlanExtent.Of(plan)`, the reservation set to those first. A refusal:
     Failed, `the site was no longer free before the spawn: <check>: <why>` (design §5.2
     step 6). Else `Spawn(plan, founder, done)`, and the job is `Spawning`.
  5. *The spawn job has ended:* its anchor `Added` gives Spawned, anything else Failed
     with the job's first failure. The reservation is released either way.
- **The log:** one line when the theme is picked (`Scrapyard: director: job <id> for
  player <identity id>: the theme '<key>' with seed <n>`), one when it spawns, in the runner's
  form so the three values can be pasted (`… spawning the theme '<key>' with seed <n> at
  <x> <y> <z>`, G17, the site as given to the planner), one when it ends.
- **Whatever throws** in a check, the terrain, the planner or `Spawn` ends the job as
  Failed with `failed unexpectedly: <type>: <message>`, the reservation released, and one
  `Scrapyard: error:` line with the exception. `Step` and `Cancel` never throw; a log that
  throws loses its line.

- [ ] **Step 1: Unit tests,** on the test terrains of the planner's tests and a registry
  built as `ClusterRollTests` builds one, with a fake `Spawn` that hands back a `SpawnJob`
  over `FakePieceFactory` and keeps the callback: a job on flat ground spawns at its first
  candidate, in the ring, and the plan given to `Spawn` is the one `PlanJob` makes for
  that theme, seed and site (the repeat); the same seed gives the same theme and site
  twice; on a ball whose ground lies 1500 m over its average radius the checks are asked
  with the point on the ground, a check that refuses within 400 m of a point on that ground
  refuses the candidate over it, and the site given to the planner is on the ground; a
  planet with a radius of 0, and a `from` that is no number, fail the job at once; a check that refuses the first three candidates gives the fourth; a terrain that
  is too steep everywhere fails after 24 candidates with the counts in its reason; a
  budget of 1 sample a step gives the same site as 10000; a check that refuses only when
  `Plan` is set fails the job before the spawn; the reservation is there while it plans and
  while it spawns and gone at every end; `Cancel` while it plans, and while it spawns
  (nothing happens); a spawn job whose anchor fails gives Failed; no theme; a theme whose
  roll is null is passed over for the next; a faction without founder; a bound larger than
  the ring; a check, a terrain and a `Spawn` that throw (Review Focus 4): Failed, released,
  one error line; a log that throws.
- [ ] **Step 2: Run them.** Expected: FAIL.
- [ ] **Step 3: Implement.** The work is a state field and a `switch` in `Step`, not an
  iterator: the job is cancelled and dropped at any point, which the game's profiler does
  not take from an iterator (notes, *Script mod constraints*).
- [ ] **Step 4: `dotnet test Scrapyard.sln`** passes. Stop for review; commit.

### Task 6: The director

**Files:**
- Create: `Engine/Directing/Director.cs`,
  `projects/ScrapyardUnitTests/Directing/DirectorTests.cs` (with a `FakeWorld`)

**Interfaces:**
- Consumes: tasks 3 to 5; `ClusterTable.Now`, `CountNear`, `Cluster(id)`.
- Produces:
  ```csharp
  public sealed class ThemeCount { public int Attempts; public int Spawned; }

  public sealed class Director
  {
      /// <param name="gameChecks">Asked after the engine's own two (players, clusters), in this order.</param>
      /// <param name="master">Draws each job's seed and each chance roll.</param>
      public Director(ContentRegistry content, ClusterTable table, IDirectorWorld world, IFactions factions, IList<ISiteCheck> gameChecks,
          Func<ClusterPlan, long, Action<SpawnJob>, SpawnJob> spawn, DirectorSettings settings, Random master, Action<string> log);

      /// <summary>On at the start. Switching it off ends every job that does not spawn yet.</summary>
      public bool Enabled { get; set; }
      public DirectorSettings Settings { get; }
      public IList<PlayerTravel> Players { get; }      // in the order they were first seen
      public IList<PlacementJob> Jobs { get; }         // in flight
      public IDictionary<string, ThemeCount> Themes { get; }   // by theme key, of this session

      /// <summary>Once per tick, after the table's tick. Returns the terrain samples its jobs took.</summary>
      public int Update(int sampleBudget);

      /// <summary>The saved records become the director's. Before the first update, or later while no job is in flight.</summary>
      public void Load(IList<PlayerTravel> saved);
      /// <summary>The records as TravelText writes them, with every cluster whose anchor has arrived already counted for its player.</summary>
      public string Text();
      /// <summary>Drops every job and ends the waits; no callback of a spawn changes anything afterwards, and the jobs write nothing more.</summary>
      public void Unload();
  }
  ```
- **An update:** the jobs first, the earliest first, each stepped with what is left of the
  budget (none is stepped with nothing left); a job that has ended is taken out and its
  outcome applied. Then, when `Enabled` and `table.Now` is a multiple of
  `RunIntervalTicks`: the players are read from the world, each noted (a record is made for
  a new identity id), and up to `PlayersPerRun` are evaluated: first those who wait for the
  slot while one is free (below), then those whose `EvaluateAt` has come, the one that
  waited longest first; each gets `EvaluateAt = Now + EvaluationIntervalTicks`. An `Update`
  called from within one of the director's own calls does nothing.
- **An evaluation** (design §5.1), stopping at the first that does not hold:
  1. alive, in a planet's gravity, not in a safe zone, the planet known to the world;
  2. `Travel.Note` with the planet's up at the player;
  3. no job of theirs in flight, `Now >= RetryAt` and `Now >= CooldownUntil`;
  4. the attempt is open, or `Travel.FarEnough`;
  5. the area, counted around the ground under the player (one terrain sample; a player
     20 km up has no cluster within 15 km of where they fly): `table.CountNear(ground,
     AreaRadius)`, plus every job in flight whose cluster has no live record yet: one that
     has a reservation counts when its centre is within `AreaRadius`, one that has none
     when the ground point of the evaluation that started it is (design §5.1). At or over
     `MaxClustersPerArea`: a failed attempt, `the area is full (<n> of <max>)`;
  6. in flight: `Jobs.Count >= MaxSpawnsInFlight`: the evaluation ends with the outcome
     `another placement is in flight` and **no retry delay**; the player is looked at again
     at their next evaluation (Hendrik, 2026-12-12: with a delay, players evaluated right
     after one whose jobs always fail never got the slot). The player now **waits for the
     slot** (below);
  7. unless the attempt is open: with `FirstUsed` false it opens without a roll; else
     `master.NextDouble() < SpawnChancePerTrigger` opens it, and a roll that fails moves the
     travel point to the player and ends the evaluation with `the chance said no`;
  8. a job: its id from a count of the director's own, its seed `master.Next()`, the
     player's position and heading.
- **Waiting for the slot** (Hendrik, 2026-12-12: spawns are distributed fairly among all
  players; with spawns of 300 ticks and 16 players travelling, the slot went to the same
  five for ever, as only they were due when it came free). A player whose evaluation ends
  at step 6 waits from that tick (session only, `PlayerTravel.WaitingSince`, 0: not
  waiting; one who waits already keeps their tick; a wait that begins at tick 0 is kept as
  1). While a slot is free, asked anew before each evaluation of a run, the connected
  player who waits longest is due whatever their `EvaluateAt` and is evaluated before all
  others; of equal waits the one whose last job is the earlier (`LastJob`, its number,
  session only; none yet before all, and of those the one seen first; by the job's tick
  the tie stayed, as the jobs of one run begin in one tick). They count in `PlayersPerRun`. Once
  no slot is free the run goes on with those due by `EvaluateAt`, waiters among them as
  anybody else (measured in the review: with waiters taken first for a whole run, 40
  players' notes came 2800 ticks apart; with ties by first seen alone and 3 slots, the ten
  first seen of 16 got 166 jobs and the last six 139). The wait ends when an evaluation of
  theirs ends anywhere but at step 6 (a job, a step that does not hold, one that throws or
  is cut short), when they are not in the world's list in a run, when the director is
  switched off, and with `Load`.
- **The cooldown** (Hendrik, 2026-12-12: a player who moves quickly, on a server with a
  raised speed limit above all, must not get cluster after cluster). When a cluster lands
  for a player, `CooldownUntil = Now + SpawnCooldownTicks` with a setting above 0 (session only, as `RetryAt`; a
  restart clears it). Only a landing sets it: no failed attempt, no roll that says no, no
  busy slot. Travel is noted and counted meanwhile, so a player who is far enough when it
  ends qualifies at their next evaluation. A player in their cooldown does not wait for the
  slot. `Load` replaces the records and with them
  the cooldowns; switching the director off and on keeps them.
- **A failed attempt** (step 5, and a job that ends Failed) sets `RetryAt = Now +
  RetryDelayTicks` and `Outcome`; the travel point and `Open` stay. Steps 1 to 4 and step 6
  failing is no attempt and sets no delay. A job cancelled by switching the director off
  sets none.
- **A cluster whose anchor has arrived** has spawned for its player (design §8), though
  its job runs on until the last piece: from then the travel point is moved, `FirstUsed`
  set, `Open` cleared and the theme counted, once. The director sees it in the jobs' part
  of an update and before it writes its text, so a world saved in the middle of a spawn
  does not give the player the cluster and the attempt again. The travel point moves to
  where the player is now if they are alive on the job's planet, else to where they were
  last noted on that planet, at first where the job was started; never to coordinates of
  another planet. Every job that picked a theme counts an attempt when it ends.
- Whatever throws in the world's `Players`, in a job's outcome, or in one player's
  evaluation is logged as `Scrapyard: error:` once per update at most, and the rest of the
  update goes on. The same error is written again only after 3600 ticks, as the session
  holds its own back. `Update` never throws.
- **Found in the review of this task's specification (Astra, 2026-12-12) and left:** the
  checks with the plan come a few ticks before the first grid (a player at 100 m/s moves
  under 30 m against 2500 m in that time); the order in which the world lists players who
  arrive in the same run decides who is first; jobs of admin commands do not count in
  `MaxSpawnsInFlight`, which is the director's own.

- [ ] **Step 1: Unit tests** with a `FakeWorld` (players moved by the test, one or two ball
  planets), a real `ClusterTable` ticked by the test, and a fake `Spawn` as in task 5,
  whose spawn jobs the test ends: a new player on a planet gets a job at their first
  evaluation without a roll, and a second one only after 6 km; a player who stays gets
  none; with a chance of 0 the point moves and the next 6 km are needed again; with a
  chance of 1 a job comes; a failed job waits 3600 ticks and then tries again without a new
  roll and without the player having moved, also back at the travel point; a first attempt
  that fails is free again; the point moves when the cluster spawned, to where the player
  is then; another planet counts as far enough and rolls; dead, in a safe zone, in no
  gravity: no evaluation, no delay; the area limit with live clusters, ended entries, a job
  without a site, a job with a site near and far, and a job whose record is already live
  counted once; the in-flight limit with two players (Review Focus 3), with 1 and with 2
  allowed; eight players are looked at four a run, each every 900 ticks; `Enabled` false:
  no job starts, a planning job ends without a delay, a spawning one finishes, the attempt
  stays open; a player who disconnects while their job runs (Review Focus 1); a record on
  a planet the world no longer has (Review Focus 2); `Text` and `Load` bring `Open` and
  `FirstUsed` back and leave `RetryAt` at 0; a world whose `Players` throws, a spawn
  callback after `Unload` (nothing changes); a long run of 100000 ticks in which nothing
  can be placed starts at most one job per retry delay and player (Review Focus 5).
- [ ] **Step 2: Run them.** Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: `dotnet test Scrapyard.sln`** passes. Stop for review; commit.

### Task 7: The director in the game

**Files:**
- Create: `Game/Directing/GameDirectorWorld.cs`, `GridsCheck.cs`, `SafeZonesCheck.cs`;
  `Tests/Cases/DirectorTest.cs`
- Modify: `Game/Spawning/SpawnRunner.cs`, `Game/ScrapyardSession.cs`,
  `Tests/GameTestList.cs`, the notes (*Director*)

**Interfaces:**
- Consumes: task 6; what task 1 ran.
- Produces:
  ```csharp
  /// <summary>The game's players and planets. Game thread only.</summary>
  public sealed class GameDirectorWorld : IDirectorWorld
  {
      public GameDirectorWorld();      // finds the world's planets once, then follows entity add and remove
      public void Unload();            // stops listening
  }

  /// <summary>No cube grid's box within the clearance of the circle. Grids marked for close and grids without physics are not counted.</summary>
  public sealed class GridsCheck : ISiteCheck { public GridsCheck(double minGridClearance); }

  /// <summary>No enabled safe zone touches the circle.</summary>
  public sealed class SafeZonesCheck : ISiteCheck { }

  // SpawnRunner
  public void Update(int workDone = 0);   // the tick's work that is already done (what Director.Update returned)

  // ScrapyardSession
  public static Director Director { get; private set; }   // null as Spawns is
  ```
- `GameDirectorWorld.Players`: `GetPlayers`, without bots; `Id` is `IdentityId` and `Name`
  `DisplayName`; `Alive` is `Character != null
  && !Character.IsDead`; the position is the character's; the planet is, of the
  kept planets whose gravity component has the position in range, the one whose ground is
  nearest (distance to its centre less its average radius: a moon inside its planet's
  gravity is the moon); `InSafeZone` by
  `GetSafeZonesInAABB` and `Enabled && Contains`. `Planet(id)` keeps one `PlanetGround`
  with one `PlanetTerrain` per planet; a planet `PlanetTerrain` refuses is not kept, and is
  logged once.
- The session, in `BeforeStart` after the runner: the world, the two checks, and
  `new Director(Content, Tracking.Table, world, new GameFactions(), checks, Spawns.Spawn,
  new DirectorSettings(), new Random(), log)`; the settings' warnings are logged. Each
  update: the tracker, then the director with `SpawnSettings.SamplesPerTick`, then the
  runner with what the director took, each in its own guard. At unload the director and
  its world go before the runner.

- **Amended 2026-12-12, after task 6 and the review of the whole:**
  - The tick has one budget of work, `SpawnSettings.SamplesPerTick`: samples, and one for
    a spot of a plan that took none. The director is given all of it and returns what it
    did, its own ground samples for the area among it; the runner gets what is left, which
    can be 0 or below, and still looks at its jobs.
  - The session's director is made with `new DirectorSettings()` as they are, `Enabled`
    as its default says. The case's directors set `SpawnCooldownTicks = 0` where a part
    wants a second cluster for the same player.
  - **A case for the runner's block budget,** `runner-block-budget` (Hendrik: a case in the
    game, no interface between the runner and the tracker for a unit test): a runner of
    the case's own with a fake `IPieceFactory` as `TrackingTest` has one and pieces of
    known block counts. The blocks started in a tick stay within `BlocksPerTick` by the
    runner's rule, one piece over as the code allows, also across two jobs in one tick.
    It fails when the runner's deduction is replaced by a reset to the full budget.
  - **Measured for Hendrik and logged by the case:** how long a spawn lasts, from the
    job's spawning line to its end, per theme of the example content, warm and at first
    use, and a whole job from its start; how many candidates a job needs on the test
    planet and how often it ends with no site; the time of an update with a job. He
    decides from them whether `MaxSpawnsInFlight` stays 1 and whether a failed attempt
    waits less than a minute; the task changes neither.
  - With two slots two jobs can stand closer than `MinGridClearance` (handoff 2b). Not
    fixed here; the case uses one slot.

- **Amended 2026-12-12, after Astra's review of this task's plan.** Where it and the text
  above differ, this holds.
  - **Safe zones, the lookup.** `GetSafeZonesInAABB` is no superset: the game indexes a
    zone at its centre ± 501 m, and a box zone of 1000 m a side, turned, reaches 866 m
    (reproduced: such a zone holding a point was not returned). The box asked with is the
    point's or the candidate sphere's, **made larger by 400 m** on every side; the zones
    it gives are then tested themselves. The notes' sentence on the superset is corrected.
  - **Safe zones, "touches".** The game's `Intersects` of two spheres and of an oriented
    box with a sphere are strict, miss exact contact, and the box's misses a sphere of
    radius 0 inside it. The check is its own: an enabled zone refuses a candidate when the
    distance from the candidate's centre to the zone (a sphere: to its centre less its
    radius; a box: to the nearest point of the oriented box, 0 inside) is **at most** the
    candidate's radius. A player is in a zone by the game's `Contains(point)`.
  - **Grids.** One `GetAllTopMostEntitiesInSphere` with `Both` and the radius
    `candidate.Radius + clearance`, into a list of the check's own that is cleared before
    every call. Of what it gives only cube grids count, whoever owns them; not those
    marked for close and not those without physics (projections and previews; a real grid
    made without physics is exempt too, accepted). A grid refuses when the nearest point
    of its `WorldAABB` to the candidate's centre is **at most** radius plus clearance
    away; never its pivot. The box is the whole grid's, so a long grid keeps more ground
    free than it covers: accepted, it is cheap and the same every time.
  - **Players.** An entry for every connected player that is no bot (`IsBot`; the
    server's own identity is not filtered). Without a character, or with one that is dead
    or closing: `Alive` false, `Planet` 0, and nothing asked that needs a position. Else
    the **character's** position, also seated and while remote-controlling a grid
    elsewhere (never `GetPosition()`, never the body's physics, which a seat switches
    off). The world's own list is cleared for each call.
  - **Which planet.** In range of a planet's gravity component (the range's edge counts).
    Of several, the smallest distance to the centre less the average radius, and of equal
    ones the smaller entity id. It is an approximation, the ground differs from the
    average radius by more than a kilometre: accepted, and said so in the class comment.
    A planet the terrain refuses is not kept and does not count; another in range does.
    A planet that is closing is taken out at once.
  - **A planet that goes while a job runs:** nothing is done about it (Hendrik,
    2026-12-12: planets come and go at an admin's setup of a world, not in play). The
    review reproduced that such a job goes on with the planet object it has; a job lasts
    3 to 21 ticks. A check in the director before each step was built and taken out
    again. The world still drops a planet that is closing, so no new job begins on it.
  - **The planets, kept.** The world listens first and then reads the planets there are,
    adds a planet once, removes by the same object, and logs one line per planet it
    refuses (no generator, no gravity component, the terrain's refusal). Each handler has
    its own guard. If the constructor fails, it stops listening before it throws.
  - **The session.** The director is made in a guard of its own, after the tracker, the
    runner and the commands: when it or its world fails, they stay, `Director` is null and
    one error line says so. It is made and updated only where the session already makes
    the tracker (the server, a local host and single player among it; never a client of a
    multiplayer game). It is not made when the saved table could not be read. A line at
    its start: `Scrapyard: director: started, <on|off>, <n> planets`. When the director's
    update throws out of its guard, the runner is given no budget for plans in that tick
    and still looks at its jobs. Unload: the director, its world, then the tracker and the
    runner as now, each in its guard, also after a start that failed halfway.
  - **The frame,** for the notes and the class comments: the game's completions, then the
    tracker, the director, the runner. An anchor that arrived opens its record in the
    completion; the runner sees it in the same update, the director in the next. A job
    made in an evaluation is stepped first in the next update. The director counts ticks
    by the table's clock only, so a pause and a low simulation speed stretch every
    interval.
  - **On from this task** (Hendrik, 2026-12-12: `master` is not used on a real world
    yet): the session's director is enabled as `DirectorSettings` has it, though nothing
    is saved before task 8 and there is no switch before task 9. Until then a restart
    forgets all travel, and every player's first evaluation gives a cluster without a
    roll.
  - **Between the last check and the grids,** some ticks pass (measured in phase 6: the
    first grid 4 to 8 ticks after the plan; more when the tick's blocks are used up).
    The checks hold at the hand-over to the runner; a ship that flies in after it is not
    seen. **Accepted** (Hendrik, 2026-12-12): no second check before the anchor. The task
    measures the window; design §5.2 step 6 is brought to it in task 10.
  - **Step 2 as it will be:** `Run-Tests.ps1` stops at a build that fails, so the first
    run fails at the build, not with `MOD_ERROR`.
  - **The case, made stricter.** A fixed seed for each director, every job and outcome
    recorded, and the part passes only on the job it means (a first attempt that failed
    and a retry that passed is a failure of the part). *A first cluster:* the distance
    from the player to the circle at least `MinSpawnDistance` less nothing, to the centre
    at most `MaxSpawnDistance`; the plan handed over and the spawn's outcomes, each
    piece that was added with its grids in the world and in the record; the replay from
    the logged theme, seed and site compares pieces, parents, transforms and dropped
    pieces. *Travel:* job starts watched through the whole wait, not the list at its end;
    just under 6000 m no job, beyond it one; a candidate known to conflict refused through
    the director's own checks. *The real checks:* empty ground first, then the fixtures;
    just inside and just outside the clearance; a long grid whose pivot is far and whose
    box is near; a grid without physics; characters or floating objects in the same
    query; the closing tick and the next; the zones with exact contact, a candidate
    wholly inside, and the turned box across a 5 km cell's edge that the unpadded lookup
    misses. *The real world:* the list given is appended to and a sentinel in it stays;
    the same `PlanetGround` twice; `Unload`, after which adding a planet changes nothing;
    the session's own director is there and wrote its line. *The budget:* a terrain that
    counts on its own and a plan long enough to need several ticks; its progress equals a
    reference `PlanJob` stepped with exactly what was left, for a rest above 0, of 0 and
    below 0; a spawn already running goes on in all three; the session's hand-over is
    what is exercised, or the case says that it is not. *The block budget:* an anchor of
    1000 blocks or more and a second anchor that is ready and must wait a tick; two jobs
    with ready pieces of 700, 400 and 100 blocks where the last waits; starts per tick
    recorded in the fake factory. Both cases come before the cases that prepare a save,
    and each cleans up its grids, zones and jobs at a deadline of its own before the
    runner's timeout, which cleans up nothing.
  - **What no case on an empty server can show,** said in the notes and left for the run
    by hand of task 9: `Players` with a real player (on foot, seated, remote-controlling
    far away, dead, respawned, at the gravity's edge, in a safe zone, as host, as a client
    who joins).
  - **The measurements, apart from the cases' pass or fail** and bounded in time: with the
    settings as shipped (24 candidates), a stated number of jobs at stated places of the
    test planet, each with theme, seed, outcome and reason; per job the ticks from its
    start to its first step, the hand-over, the anchor's start, the first grid, the job's
    end and the slot free; a queue of made-up players on one slot, to see how many jobs a
    minute the run interval lets through; the director's and the runner's time per update
    apart, typical and slowest. What is measured after other cases spawned is called warm.

- [ ] **Step 1: The in-game case `director-spawns`,** on a table, tracker, runner and
  director of its own, with a world that wraps the real `GameDirectorWorld`: its planets
  are the real ones and its players are the case's (`PlayerState`s it moves). Its settings:
  a chance of 1, `RetryDelayTicks` 60, `RunIntervalTicks` 10, `EvaluationIntervalTicks` 10,
  `MaxCandidatesPerJob` 200; the distances as built. Parts, each with its own director so
  that none waits on another:
  - *A first cluster.* One player on the test planet. Within the timeout a job spawns; its
    record is in the case's table; its centre is 2.5 to 10 km along the surface from the
    player; every grid of it is in the world; the player's point has moved, `FirstUsed` is
    set; the log of the case's director has the spawning line, and a `PlanJob` of that
    theme, seed and site gives the plan's pieces again.
  - *Travel.* The same director: 600 ticks with the player where they are start no job;
    the player 6.5 km further along the surface gets a second one, and its site is off the
    first cluster's circle by the clearance.
  - *The real checks.* `GridsCheck.Refuse` for a candidate at the first cluster's centre
    names a grid; 5 km away it is null; after the cluster's grids are closed it is null at
    the centre from that tick on (task 1: the query still returns them in that tick, marked
    for close). `SafeZonesCheck` on zones the case makes as task 1 did
    (`MyObjectBuilder_SafeZone` through `CreateFromObjectBuilderAndAdd`, removed with
    `Close()`): a sphere and a turned box zone, enabled and disabled, touched, missed, and
    missed at the box's corner inside its bounding sphere.
  - *The real world.* `new GameDirectorWorld().Players` gives no player on the test server
    and does not throw; `Planet` gives the test planet with its generator, and null for an
    id that is no planet.
  - *The budget.* A tick in which the case's director planned gave the runner the work
    it did: the runner's own plan, started in that tick, did none over the rest. It fails
    when the runner is given 0.
- [ ] **Step 2: Run it.** Expected: FAIL, the game's classes do not exist (the mod does
  not compile: `MOD_ERROR` in the log).
- [ ] **Step 3: Implement** the three classes, the runner's argument and the session.
- [ ] **Step 4: Run the suite.** `RESULT: passed`; the case's times (how many candidates
  and ticks a job took on EarthLike, the time of an update with a job) go into the notes.
  The session's own director runs in the test world with no player and must leave no line
  in the log but its start. Stop for review; commit.

### Task 8: Saved with the world

**Files:**
- Create: `Tests/Cases/TravelSavedTest.cs` (a first and a second case)
- Modify: `Game/ScrapyardSession.cs`, `Tests/GameTestList.cs`, the notes (*Persistence*)

**Interfaces:**
- `ScrapyardSession.TravelVariable = "Scrapyard.Travel"`.
- `BeforeStart`, once the director is made: the variable read as an object, as the table
  is. A value that is no string, and a text `TravelText.Read` refuses, are each logged as
  `Scrapyard: error:` with what `ClusterTracker.Load` says of a table (type, or length and
  first 200 characters with line breaks escaped), and the director starts with no records.
  No variable: no records, no message.
- `SaveData`: the variable is set to `Director.Text()`, in the `try` of its own, after the
  table's. `UnloadData`: taken out with the other two.

- **Changed 2026-12-12 (Hendrik): nothing of the director is saved.** This holds over
  everything above in this task and over every place in this plan that speaks of
  `Scrapyard.Travel`, of saved travel records or of a record's saved fields.
  - **The decision.** The records live in memory for the session. After a restart every
    player is new to the director: no travel point, so the first evaluation on a planet
    opens an attempt, and the first attempt skips the chance. One cluster per player and
    restart is wanted ("it makes the world feel more alive"). Within a session a record
    stays over a relog and a respawn, as before.
  - **What had been built and is not committed.** The task as amended after Astra's
    review of its plan (the travel text in a world variable with a last-seen tick, the
    session's save with a read-back, the window of a save written as landed in the text
    only, two in-game cases) was built, reviewed twice by an independent reader and
    passed (2297 unit tests, 31 in-game cases). It was taken out of the working tree
    with this decision. What it settled goes with it: the window of a save (after a
    reload the player is new anyway), the dropping of old records (a session's records
    end with it), the text that joining clients would have received.
  - **What the task is now: take out what only saving needed.**
    - `TravelText` and its unit tests.
    - `Director.Text()` and `Director.Load`, with their unit tests. A unit test that used
      `Load` to set records up gets its records another honest way (the developer says
      how many there are and how before changing them, if it is more than a handful).
    - The word "saved" in `PlayerTravel`'s and the director's comments; the fields stay
      (`HasPoint`, `Point`, `Planet`, `FirstUsed`, `Open`), they are used in the session.
    - Nothing is added: no variable, no last-seen tick, nothing in the session's
      `SaveData`, `StartDirector` or `UnloadData`, no in-game case.
  - **Tests.** A unit test that says the decision in its name, if none does yet: a
    director made anew over a table that has clusters gives a player on a planet an
    attempt at their first evaluation, without the chance being drawn. The suites as
    they are: `dotnet test`, the build with 0 warnings, the in-game suite (29 cases).
  - **For task 9:** the status has no `Text()` to keep away from; "first attempt used"
    is of this session.
  - **The documents** (the main model): design §5.1 and §8 where they have the travel
    records saved, the notes' *Persistence* ("later the per-player travel records"), the
    handoff.

- [x] **Step 1: The unit test of the decision,** if it is not there. Run it.
- [x] **Step 2: Remove** what the block names. Build, 0 warnings.
- [x] **Step 3: Run** the unit suite and the suite in the game. Stop for review; commit.

- **As built.** Also gone, because only `Load` or `Text()` needed them: `LandAll`,
  `StartAnew`, the load counter (`Still(loads)`; its four call sites ask `Going`), the
  error kinds for loading and for the text's landings, and the branches for a job whose
  player has no record (no record is ever removed). 37 places in the director's unit
  tests used `Load`, `Text()` or `TravelText`: 15 went, 6 lost that part, 16 that used
  `Load` only to set records up get them through the test helpers `Meet` and `Known`.
  After Astra's review of the result: `Record` no longer answers null, the chance's
  rejection no longer sets `HasPoint` (a roll never meets a record without a point), and
  three tests hold a record over a player's absence, an open attempt over another planet,
  and the area limit over a table that was written, read and made live again.
  2213 unit tests (2271 before), 29 cases in the game. The independent reader ran 400
  seeded runs of the engine before and after: identical; two tests that had been deleted
  with `Load` and `Text()` held behaviours of the update and came back in another form.

### Task 9: The command, and the run by hand

**Files:**
- Create: `Engine/Directing/DirectorStatus.cs`,
  `projects/ScrapyardUnitTests/Directing/DirectorStatusTests.cs`
- Modify: `Engine/Commands/AdminCommand.cs`, `Game/Commands/CommandServer.cs`,
  `Game/ScrapyardSession.cs`, `projects/ScrapyardUnitTests/Commands/` (the parsing tests),
  `Tests/Cases/CommandsTest.cs`, the notes (*Admin commands*)

**Interfaces:**
- Produces:
  ```csharp
  // CommandKind.Director; AdminCommand.Switch: null for the status, true for on, false for off.
  public static class DirectorStatus
  {
      public const int MostPlayers = 8;
      /// <summary>The lines of /sy director. Places is the world's players as of now.</summary>
      public static List<string> Lines(Director director, ClusterTable table, IList<PlayerState> places, Func<long, PlanetGround> planet);
  }
  // CommandServer(content, factions, spawns, tracker, isAdmin, director = null, world = null):
  // without a director the command is answered "the director is not running in this session".
  ```
- The lines: `the director is on` or `off`, with `<n> in flight`; one line per job
  (`job 3 for <name>: <theme>, seed <n>, candidate 7 of 24` or `spawning`); one per
  player, the one who typed first, at most `MostPlayers` (`<name>: travelled 4210 of
  6000 m`, `first attempt free`, `attempt open`, `retry in 42 s`, `not on a planet`,
  `dead`, `in a safe zone`, `offline`, and `last: <outcome>`); one for the themes tried in
  this session (`Farm 3 of 7, Works 0 of 2`: spawned of attempts). Seconds are ticks over
  60. A player is named as the game shows them, and by identity id when they are not
  connected. The one who typed is found by `MyAPIGateway.Players.TryGetIdentityId(ulong
  steamId)` of their Steam id (read in task 1: 0 for a Steam id nobody has; it knows a
  player who is not connected).
- `/sy director on` and `off` set `Enabled` and answer with the first status line. Anything
  else after `director` is an error that names the three forms. `/sy help` gets a line.

- **Amended 2026-12-12, after Astra's review of this task's plan.** Where it and the text
  above differ, this holds.
  - **The session makes the director before the command server.** Now `Commands` is made
    first and `StartDirector` after it, so the server would hold no director for the
    whole session, and a case with a command server of its own would not see it. New
    order: tracker, runner, the director in its own guard as now (a director that fails
    to start leaves the other commands), then the command server with the director and
    its world, or with none. The unload order stays.
  - **The signature** gets the one who asked:
    `Lines(Director director, ClusterTable table, IList<PlayerState> places,
    Func<long, PlanetGround> planet, long requester = 0)`. The game's side finds the
    requester (`TryGetIdentityId` of the sender's Steam id; 0 for none or unknown) and
    reads the world's players once into a list of its own. The switch's answer is the
    header line alone, made without asking for players or planets.
  - **Reading the status changes nothing:** no record made, no draw, no log line of the
    director, no call of `Update`, `Travel.Note` or a job's step. (The command's own audit
    line in the log is the command server's, as for every command.)
  - **The header:** `the director is on, <n> in flight` or `off`; n is `Jobs.Count`, the
    slots that are held. A session without a director answers all three forms with
    `the director is not running in this session`.
  - **A job's line,** in the director's order, by the placement's state first, since the
    runner's callback can end a spawn a tick before the director takes the job out:
    `job 3 for <who>, seed 123, queued` (no theme picked yet);
    `job 3 for <who>, <theme>, seed 123, 7 of 24 candidates tried`; `…, spawning`;
    `…, spawned, finishing`; `…, failed, finishing`. The theme as the other commands
    name one (`Farm (ScrapyardExample)`). `<who>` is the player's name, or the identity
    id when they are not connected, also when the player's own line is left out.
  - **A player's line** is put together from facts that hold side by side, not one of a
    chain. Who: the name, or `<identity id>, offline` for a record whose identity the
    world does not list. Then, where they hold:
    - no record yet: `new to the director, first attempt free` (no record is made);
    - where they are: `dead`, `not on a planet`, `in a safe zone`;
    - the way: `4210 of 6000 m from the travel point` (the trigger from the live
      settings; rounded down, so 5999.6 m is not shown as 6000); `no travel point`;
      `travel point on another planet`; `distance not known` when the planet is not
      there or the point cannot be measured from. It is how far the player is from the
      point now, along the surface, not the way they went: it falls when they turn back.
      Never a number from a dead player's position;
    - `first attempt free`; `attempt open`; `job 3 in flight`;
      `waiting for a placement slot`;
    - `retry not before 42 s`, `cooldown 87 s`: ticks left over 60, rounded up, left out
      once over. They are the earliest time, not when a job comes: the next evaluation
      after it decides (measured: a 60 s retry gave 75 s between two jobs);
    - `last: <Outcome>`, left out when there is none. It is of this session and may be
      older than what the line says before it.
    The heading and the last job's number are not shown.
  - **Which players, at most eight:** the one who asked first, then the other connected
    players by identity id, then records of identities not connected by identity id;
    each identity once (the first the world lists, as the director's run takes it); one
    line `and <n> more` for those left out. With none: `no players`.
  - **The themes:** `<theme> <landed> of <picked>` per theme, by key in ordinal order.
    Picked is the theme's finished attempts plus the jobs in the list that have picked
    it, landed its `Spawned`: the director counts a landing when the anchor is in and the
    attempt when the job is taken out, so the two counters alone can read `1 of 0`. A
    theme a running job has picked is listed although the director has no entry for it
    yet. With none: `no themes tried in this session`.
  - **The size of a message.** The wire carries 2000 bytes with the ticket; a longer
    message is dropped by the client without a word, and a local host never notices.
    Every line is at most 1900 bytes of UTF-8: the themes go over as many lines as they
    need, broken between two themes; any other line that is longer is cut at a character
    (no half of a pair) and ends in `…`. Line breaks and other control characters in a
    name are replaced by a space. At most 20 theme lines, then `and <n> more themes`.
  - **The switch,** as the director is built: off cancels a job that is queued or
    planning (its attempt stays open, no retry delay), lets a spawn that has begun go on
    and land, ends every wait for the slot, and keeps the travel points, the retry and
    cooldown ticks, which run on with the clock. On evaluates nobody at once: each player
    comes at their next evaluation, with the area, the slot, the cooldown, the retry and
    the distance as they then are. Setting the value it has does nothing. `/sy help`
    says that off holds until the server restarts.
  - **Tests, beyond those of the steps.** Unit tests compare with lines written out in
    the test, not with what the formatter gives elsewhere: every fact of a player's line
    alone and the ones that can stand together (free and open; open below the trigger;
    a wait before an attempt is open; an old outcome beside a running job; one tick left
    of a retry and of a cooldown, and none); each state of a job, the one the runner
    ended among them; the owner of a job who is not among the eight; the requester ninth
    in the world, unknown, and not connected; two identities of one name; an identity
    listed twice; the themes before the landing, after it, after the job is out, and for
    a job that found no theme; lines at the byte limit with a character of two units at
    the cut; a name with a line break; and that a status changes nothing (the records,
    the jobs, the themes, the draws and the log before and after, and a director that
    was asked goes on as one that was not). The help tests that count five lines, and
    the list of commands in the "unknown command" text, are brought along (one unit
    test, three places in `commands-spawn`). In the game: `/sy director` through the
    session's own command server says the director is on; the case's own server with a
    director of its own answers the three forms, the director's `Enabled` checked after
    each, twice in a row too; one without a director; a sender who is no admin sending
    `off` changes nothing; an answer goes through `CommandWire` with a ticket and back.
  - **Not shown by any of it:** a real player's chat, identity and name; a relog; a
    client's command reaching a server. Single player has no relog (leaving the world
    ends the session). A run on a server is postponed (Hendrik, 2026-12-12: it needs
    the mod uploaded first); the three stay open in the handoff.

- [x] **Step 1: Unit tests:** the parsing (the three forms in any case, a fourth word,
  wrong words); the status lines as the amendment lists them.
- [x] **Step 2: Run them.** Expected: FAIL.
- [x] **Step 3: Implement.** The session's order; `DirectorStatus`; the command; the steps
  in `commands-spawn`.
- [x] **Step 4: Run the suite.** `RESULT: passed`.
- [x] **Step 5: By hand, with Hendrik,** in single-player on a planet with the example
  content, `/sy director` after each step. A cluster is never required: an attempt can
  fail for the ground (29 of 100 did in the measurement) and then shows as open with a
  retry.
  1. A new world, standing on the planet: within half a minute the status shows the
     first attempt's result, a landed cluster with the moved travel point and a
     cooldown, or an open attempt with a retry. The job itself is in the list for a
     third of a second and need not be seen. `/sy clusters` names a landed cluster, and
     its bearing agrees with the HUD compass (the handoff's open point 6).
  2. Travel beyond 6 km and stay there: the distance in the status grows; once the
     cooldown is over, at the next evaluation, a cluster, "nothing this time" (the point
     moves) or a failed attempt. Whether clusters come ahead is looked at, not counted.
  3. With no job, no open attempt and no cooldown or retry running: `/sy director off`,
     travel beyond 6 km: the travel point stays, nothing comes. `on`: at the next
     evaluation one of the three results of step 2.
  4. Save, leave, load: the director is on again (also when it was off); `/sy clusters
     within 50000` names the clusters from before; the status shows the player as new or
     already their new first attempt's result. (With ten clusters within 15 km there
     would be no attempt; not to be expected here.)
  5. Into a safe zone and out; in a seat; dead and respawned; into orbit and back, to
     another planet if creative travel allows.
  6. Sync distance allowing: a cluster seen arriving, as an observation of what it looks
     like from afar.
  What Hendrik reports goes into the notes as run by hand; defaults he wants changed are
  changed in `DirectorSettings`, with `DirectorSettingsTests`, the documents and the
  suites. The retry delay is decided here at the latest.
- [x] **Step 6:** Stop for review; commit.

**As built** (committed 2026-12-13 as `708e280`; reviewed by Astra twice, the second
verdict "commit as is"):

- As the amendment says, with these choices where it left room: a player without a record
  gets where they are first and then `new to the director, first attempt free`; every
  theme line starts with `themes, landed of picked: `; a player with a travel point who is
  dead, off a planet or offline gets no fact about the way; a requester who is not
  connected and has no record gets no line; an empty name is shown as the identity id.
- Beyond the amendment, from the review: a wrong word after `director` is echoed cut to
  40 characters (`AdminCommand.Echo`), since the whole word took the answer past the
  wire's 2000 bytes and a remote client drops such a message without a word; within a
  metre of a planet's centre the distance is `distance not known`; U+2028 and U+2029 are
  replaced like control characters.
- **Known and left:** the other commands' errors echoed the typed word whole and had the
  same defect (reproduced for nine shapes; fixed on 2026-12-13 in a commit of its own,
  `4fabfab`, which fits every answer of every command to the wire); a
  trigger with fractions (6000.004) can read `6000 of 6000 m` just before it is reached
  (for the settings phase); an unclosed quote keeps the tokenizer's own error.
- **Run by hand** by Hendrik on 2026-12-13 in single player: the status, off and on, and
  the director's spawns were fine. One finding, not the command's: an area with ten
  ended clusters from earlier sessions refused for the hour of the ended memory (`the
  area is full (12 of 10)`). He set the memory to ten minutes (a commit of its own).
  The world had trash removal on. The retry delay was not changed.
- Checks: 2322 unit tests, 29 in-game cases, 0 warnings.

### Task 10: The documents

**Files:**
- Modify: `docs/Scrapyard-Reimplementation-Design.md` (§5.1, §5.2, §4.3, §6.1 for the
  held parent, §9 for the command, §10, §12, §13; §8 and §5.1's records were brought to
  "not saved" with task 8),
  `docs/Scrapyard-Implementation-Notes.md`, `docs/plans/2026-12-09-roadmap.md`
- Create: `docs/plans/2026-12-13-phase-8-handoff.md` (dated the day it was written)

- [x] **Step 1: The design as built:** the settings with their defaults, the record's key,
  the ring's rule, the checks as a list and how a later one is added, the two generators
  of a seed, what a switched-off director does, that the records last for the session and
  are apart from the cluster table. From the review of task 8, in §5.1 and §5.2: the retry
  delay and the cooldown keep an attempt back, the player is still looked at and their way
  noted; the area is counted around the ground below the player; a landing for a player
  who is gone, dead or elsewhere takes the last place known on the job's planet; a busy
  slot is no cause of a retry delay but of the wait; the last check is at the hand-over to
  the runner, some ticks before the first grid; a heading lasts `HeadingLifeTicks` from
  the note that last set it, and a gap that long between two notes starts the way anew.
- [x] **Step 2: The notes:** stale sentences out (anything that still has the travel
  record saved). The site checks that were left out (water, dug ground, vegetation) were
  looked into in task 1 and not built; the notes say which. The grid query and the site checks that were left out were done in task 1.
- [x] **Step 3: The roadmap:** phase 8 done; each open point marked "Phase 8" struck with
  what became of it, or moved with its reason; *Found in phase 8*, with the truck that
  breaks on the 14.3° site and digs the ground there (task 2, step 5) under spawn
  protection.
- [x] **Step 4: The handoff** for phase 9, in the form of phase 7's, replacing it.
- [x] **Step 5:** Stop for review; commit. Then the review of the whole phase (handoff,
  section 7): independent readers of the engine code, the game-side code and the tests
  against this plan, the findings fixed, one commit.

**As done** (2026-12-13): steps 1 to 4, without a review of this task's plan (Hendrik). The
handoff is `2026-12-13-phase-8-handoff.md`; the earlier handoffs (phase 6, phase 7, the
middle of this phase) were folded into it and deleted.

**The review of the whole phase** (2026-12-13, by Astra): three readers, of the engine
code, the game-side code and the tests against this plan; the findings Hendrik chose were
fixed by the Opus agent in two rounds, each read again by Astra. What it changed and what
it left is in the handoff, section 6, point 1, and in the roadmap under *Found in phase
8*. Of this plan's *Review Focus*, the fourth situation (something of the game throws
inside a job) had its test in the placement job only; the director's is
`AJobThatThrowsFailsWithTheRetryDelayAndOneErrorLineAndTheOtherJobAndTheRunGoOn`.
