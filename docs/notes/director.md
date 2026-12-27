# The director

What the director needs of the game, how it takes its turn in a tick, and what was measured and tried for it. What it
does and why is in the design, under [Director loop](../Design.md#51-director-loop) and [Choosing a
site](../Design.md#52-choosing-a-site).

*Read* means read in the decompiled game. *Tested* means seen in a case on the dedicated test server, on EarthLike and
with no player. The version of the game wasn't noted.

- [One tick of the engine](#one-tick-of-the-engine)
- [Players](#players)
- [Planets](#planets)
- [Whose turn it is](#whose-turn-it-is)
- [How far a player has travelled](#how-far-a-player-has-travelled)
- [The checks of a site](#the-checks-of-a-site)
- [The search for a site](#the-search-for-a-site)
- [From the last check to the first grid](#from-the-last-check-to-the-first-grid)
- [What it costs](#what-it-costs)
- [Left on purpose](#left-on-purpose)

## One tick of the engine

- **The order.** First come the game's completions. A prefab that arrived opens the record of its cluster there. Then
  comes the session's update with `ScrapyardSession.UpdateEngine`: the tracker, the director, the spawn runner, the loot
  queue.
- **An anchor that arrived** is seen by the runner in the same update and by the director in the next one.
- **A job made in an evaluation** is stepped for the first time in the next update.
- **One budget of work for a tick** (`Spawn.SamplesPerTick`, 500). The director is given all of it and returns what it
  did. The runner's plans get what is left. That can be 0 or below. The runner looks at its spawn jobs all the same.
- **Each part is caught for itself** in `UpdateEngine`, so one that throws doesn't keep the others from their update. An
  exception out of the session's update would end the server.
- **When the director's update throws,** the runner's plans get nothing in that tick, as nobody knows how much was done.
- **At the unload** the order is director, its world, signals, tracker, runner, loot queue. Each has a guard of its own,
  and its static is cleared whatever the one before did. The same is done when the start fails half way. The tracker
  goes before the runner, so that the grids that the runner's cancelled jobs close change no table.
- **How many candidates fit into a tick** (by arithmetic, not measured). `CandidatesPerTick` limits only the candidates
  that a check or the ground point refused. One that passes the checks and is rejected by the planner costs about 50
  terrain samples. So with 500 samples about ten candidates can go through every check in one tick, with the queries for
  grids and safe zones.

## Players

How the world reads them is in `GameDirectorWorld.ReadPlayers` and `GamePlayers.TryPosition`.

- **`GetPlayers(list, filter)`** appends the connected players and doesn't clear the list. Bots are among them, and
  `IsBot` is `!IsRealPlayer` (read). It walks a dictionary and allocates one enumerator for each call (read). With no
  player it gave no entry and didn't throw (tested).
- **Where a player is.** The world takes the `PositionComp` position of the character, never `GetPosition()` of the
  player.
  - `GetPosition()` is the place of what the player controls (read): the character, the block of the seat, or a
    remote-controlled block wherever that is. It is zero when nothing is controlled. That is so from 5 s after a death
    until the respawn.
  - `Character` is the character of the identity. It is the same object on foot and in a seat. After a death it is the
    body for a while, then null (read).
  - A character in a seat has its physics off, so nothing is asked of its physics (read).
- **Steam id to identity.** `IMyPlayerCollection.TryGetIdentityId(ulong steamId)` looks into the table of players and
  gives 0 for a Steam id that nobody has (read). The interface for mods has this one parameter. The game's own
  `MyPlayerCollection` adds `int serialId = 0`. The table is saved with the world and keeps players who are not
  connected, so the call gives their identity too.
- **Identity to Steam id.** `TryGetSteamId` gives the Steam id also for a player who isn't connected (tested). NPCs have
  the Steam id 0. The test world had 26 identities, and one of them was a player's.
- **`IMyPlayer.DisplayName`** is the name of the platform account (Steam), not of the character, and isn't unique. It is
  set from the player's builder when the player is made (`MyPlayer.Init`), without the platform's icon. The builder of a
  joining player takes the identity's `DisplayPlatformName` (read).

**When the identity id changes.** The director keeps a player's record by the identity id, not by the Steam id, as the
maintainer decided. The id stays the same over a relog, a respawn and a restart of the server. In these cases it
changes, and the player is then new to the director, with a free first attempt (read):

- The world has permanent death and the player respawns. `MyRespawnComponentBase.ResetPlayerIdentity` makes the new
  identity. `MyPlayerCollection.player_IdentityChanged` takes the old identity's entry out of the table and puts the new
  one in. The old identity is still there, and no block changes its owner.
- The game's trash removal takes the identity of a player who is away. `MySessionComponentTrash.CheckIdentity` looks at
  one identity for each update, and only while the world setting `TrashRemovalEnabled` is on. The player has to be
  offline, their `LastLogoutTime` at least `RemoveOldIdentitiesH` hours ago (the default 0 turns this off), and
  `BlockLimits.BlocksBuilt` has to be 0, so no block in the world counts as built by them. `TryRemoveAbandonedIdentity`
  then calls `MyPlayerCollection.RemoveIdentity`.
- `MySessionComponentTrash.RemoveGrid`, which removes a grid as trash, also removes the identity of the grid's first big
  owner when that player is offline and has no block built.

After a removal `TryGetSteamId` gives 0 for the old id. The cluster tracker then takes such an owner for no player, as
it asks `TryGetSteamId(owner) != 0`.

**What was seen with a real player.** The test server has none, so no case shows it. The maintainer played it in
single-player, as the host: on foot, in a seat, dead and respawned, into orbit and back, and in a safe zone. All of it
was fine, reported without detail for each. In later sessions, on a server too, remote control far away and the edge of
gravity were on the sheet. The maintainer reported no difference from the sheet, no more. The travel is kept over a
rejoin: `/sy director` showed the same distance before leaving and after coming back, and no first free attempt was
given again.

## Planets

- **Finding them.** `MyAPIGateway.Entities.GetEntities` with a filter gives the planets (tested).
- **EarthLike in the test world** (tested): `AverageRadius` 60000 m, `MinimumRadius` 59400 m, `MaximumRadius` 67200 m.
  Its gravity component is a `MySphericalNaturalGravityComponent` with a `GravityLimit` of 103093 m from the centre. Its
  `PositionComp.WorldAABB` is a cube around the centre with half a side of 131072 m (2^17).
- **Whether gravity reaches a point.** `IsPositionInRange` compares the distance to the centre with `GravityLimit`, and
  the edge counts (`<=`, read). Along +X, -Y and the diagonal it was true at the surface (61095 to 61997 m from the
  centre), 2 km over it, and 100 m inside the limit, and false 100 m outside it (tested).
- **`MyGamePruningStructure.GetClosestPlanet` says nothing about gravity.** It goes by the planet's box, which on
  EarthLike reaches beyond the gravity. It gave the planet also 100 m outside the limit (tested). On Pertam the box is
  smaller than the sphere of gravity (read). So the director asks each planet's gravity component.
- **Which planet a player is on.** Of the planets whose gravity reaches the player, the one with the smallest distance
  to the centre less the average radius, and of equal ones the one with the smaller entity id. That is an approximation:
  the ground of EarthLike is 1095 to 1997 m over its average radius. A case with a moon inside a planet's gravity gets
  the moon.
- **The commands that spawn at a place go by another rule.** They take `GetClosestPlanet`, the nearest centre among the
  boxes that hold the place. For a moon in its planet's gravity the two can differ. How far, and why it stays, is in the
  notes on [commands](commands.md). `/sy spawn` goes by the director's.
- **Planets that come and go.** A planet enters the world through `MyEntities.Add`. That raises `OnEntityAdd` after
  `OnAddedToScene`, so its gravity component is there. It is so for the planets of a world and for
  `MyWorldGenerator.AddPlanet`. `Close()` only marks it, and `MyEntities.Remove` raises `OnEntityRemove` at the end of
  the update. Both events come on the update thread, and the mod's wrapper removes a handler by its target and method
  (read).
  - `GameDirectorWorld` hooks both events first and reads the planets that are there afterwards, so none is missed.
  - A planet that was added later was kept. One that was closed was gone in the same call and in the next tick. A world
    that was unloaded keeps what it had (tested).
- **A deleted planet still answers.** In the tick of the close its ground is as before. One tick later every query gives
  the origin of the world, without an exception (tested; `MyPlanet.BeforeDelete` and `MyEntity.Delete`). `PlanetTerrain`
  still has the centre it kept, so a truck planned on such a planet was accepted, at the origin. See [Left on
  purpose](#left-on-purpose).
- **A planet's entity id is stable** over save, load and *Save As*. After a save and a reload it was the same (tested).
  - A planet that is made with a world gets a new id: `MyWorldGenerator.CreatePlanet` sets `EntityId` to 0, and
    `MyEntity.Init` then calls `MyEntityIdentifier.AllocateId`. A planet from a prefab takes the id of the prefab
    (read).
  - On load `MyEntities.Load` creates every entity from its saved builder, with the giving of new ids suspended, and
    nothing remaps ids. `MySession.Save(customSaveName)` only changes the folder that is written to (read).
  - Not read: a new world that is started from the same scenario.

## Whose turn it is

The rules are in [the design](../Design.md#51-director-loop). The maintainer decided that spawns are distributed fairly
among all players, that a player gets no new attempt for a while after a landing, and that records are kept by identity.

**Simpler rules were tried in simulated runs of the director, not in a game.** Each went wrong:

- **A retry delay for a busy slot.** Players who were evaluated right after one whose jobs always fail never got the
  slot. So a busy slot sets no delay, and the player waits for it.
- **Only the evaluation tick, no turns.** With one slot, spawns of 300 ticks and 16 travelling players, the slot went to
  the same five for ever. Only they were due when it came free.
- **Those who wait go first for the whole run.** With 40 players, two notes of the same player's place came 2800 ticks
  apart. So they go first only while a slot is free, which is asked again before each evaluation. After that the run
  goes on by the evaluation tick.
- **Of equal waits, the player seen first.** With 3 slots and 16 players, the ten seen first got 166 jobs and the last
  six 139. So the one whose last job is the earlier goes first. It is compared by the number of the job (`LastJob`) and
  not by its tick, as the jobs of one run begin in the same tick and the tie would stay.

The unit tests `SixteenPlayersGetTheSlotInTurn` and `SixteenPlayersAndThreeSlotsGetTheSlotsInTurn` hold the result.

**Why there is a cooldown after a landing** (`SpawnCooldownTicks`, 7200). A player who moves quickly must not get
cluster after cluster. The 1500 m of `TravelDistanceTrigger` are soon travelled: from 12.5 m/s on they take less than
the two minutes, so for vehicles the cooldown is the real limit. Only a landing sets the cooldown. A failed attempt, a
chance roll that says no and a busy slot don't. Switching the director off and on keeps it, a restart clears it.

## How far a player has travelled

The engine takes the arc over the ground (`Travel.AlongSurface`): the angle between the two places as seen from the
planet's centre, times the average radius. The other two mods project both places to the average radius and take the
straight line. For any distance that matters here it is the same. What follows was read in their source.

- **MES** keeps the point in `player.InstallationDistanceCoordCheck`. It asks that the distance between
  `planet.GetPositionAtAverageRadius(now)` and `planet.GetPositionAtAverageRadius(last)` is at least
  `PlayerDistanceSpawnTrigger` (6000 by default), then sets the point to the current position. Its other defaults for
  planets are a `SpawnTimerTrigger` of 60 s and a spawn distance of 3000 to 6000 m.
  - The point starts at the player's position, so there is no free first pass.
  - It moves before the spawn is tried, so a failed spawn costs the distance.
  - It is set to the current position on a new planet, and also when it lies outside gravity (`SpawnRequest.cs`). It
    isn't saved.
- **LiteNPCSpawner** leaves the point unset at first, which skips the test, so the first attempt passes at once.
  - It moves the point only when a spawn worked.
  - The record is in memory, by identity id, and goes when the player leaves. So every relog or restart gives another
    free pass.
  - A stored point on another planet makes its check fail with `WrongEnvironment`. As the point moves only on success,
    this seems to block the player until they relog.
- **The engine differs from both on purpose.** Each player has one free first pass in a session. The record stays in
  memory for the whole session, so a relog gives no free pass and a restart does. The point moves with a landing or with
  a chance roll that says no. Another planet counts as travelled far enough. The rules are in [the
  design](../Design.md#51-director-loop).

## The checks of a site

The two checks of the engine and the two of the game's side are in `SiteChecks.cs`, `GridsCheck` and `SafeZonesCheck`.
What the game says about safe zones is in the notes on [planning](planning.md).

**Grids near a place** are found with
`MyGamePruningStructure.GetAllTopMostEntitiesInSphere(ref sphere, list, MyEntityQueryType.Both)`:

- It tests the sphere against the stored box of each entity and allocates nothing. It returns voxel maps, characters,
  floating objects, safe zones and grids, also grids without physics. None of it depends on a player being near (read).
- It appends to the list. A second query into the same list doubled it (tested).
- **A grid closed in this tick is still in the answer,** with `MarkedForClose` true. In the next tick it isn't (tested).
  The check leaves such a grid out at once.
- Around a truck and its wheelbarrow it gave the same 8 entities with 300 m and with 2000 m, two of them grids. 100
  queries took 0.07 ms with either size (tested).
- The check takes the nearest point of a grid's `WorldAABB`, not its pivot. `BoundingBoxD.Distance` is 0 inside the box
  (read). It passes over grids without physics.
- **The query is a frame behind for a box that changed.** A block built on a grid changes its box at once.
  `MyGamePruningStructure.MoveEntity` only notes the entity, and the stored boxes move in
  `MyGamePruningStructure.Simulate`, after the components' update before the simulation, where the director runs (read;
  the part of the tree was run with the game's `MyDynamicAABBTreeD`). So a grid that grew into the clearance in the same
  frame is found by its old box, and the check can pass by the width of what was built, 2.5 m for a large block.

**Why live clusters are checked besides the grids.** `ClustersCheck` keeps `MinGridClearance` off the circle of every
live cluster, though `GridsCheck` keeps off every grid that stands there. It looks like the same work twice. It isn't:
the ground of a cluster stays taken when one of its grids was towed away.

**What further checks could use.** Dug ground, water, trees and boulders are not checked, as the maintainer decided for
the first version.

- *Dug ground* shows in these calls, which gave the following 1 m under the surface or at it (tested once):
  - `MyVoxelBase.GetMaterialAt(ref Vector3D)` gave `Ice_03`.
  - `GetVoxelContentInBoundingBox_Fast(localBox, worldMatrix)`, with the box in the frame of the matrix, gave (447.6,
    0.448) for a cube of 8 m: the summed content and its share of a full box. It shows dug ground only coarsely.
  - `GetIntersectionWithLine(ref LineD, out Vector3D?)` met the planet 0.009 m from the surface that `PlanetTerrain`
    samples.
  - The record the storage itself keeps of a changed range can't be reached (read).
- *Trees and boulders* exist only in environment sectors. There are none 2.5 km from every player, unless something
  dynamic is there, so a check would find nothing (read). Trees are cleared at the spawn instead, see the notes on
  [grids](grids.md).
- *Water:* the water mod answers on mod message 50271 (`WaterAPI` in the MES source).

## The search for a site

How candidates are drawn, compared and taken is in [the design](../Design.md#52-choosing-a-site). Why candidates fail,
and what more of them bring, is in the notes on [planning](planning.md).

**What the best of four sites gains, by theme** (`Director.PlansPerJob`; the four were decided by the maintainer). It
was measured on the dev server with the converted content, 1000 jobs of each theme. The figures are the share of the
pieces of lines that found no room, by the number of sites with a plan that were compared:

| Theme | 1 | 2 | 4 | 8 | 8 tries at the same site | As built, with 4 |
| --- | --- | --- | --- | --- | --- | --- |
| `Trains` | 56 % | 32 % | 17 % | 11 % | 38 % | 21 % |
| `PowerLine` | 47 % | 28 % | 16 % | 10 % | 24 % | 16 % |
| `Industrial` | 37 % | 24 % | 16 % | 11 % | 19 % | 16 % |
| `Pipeline` | 35 % | 16 % | 6 % | 4 % | 15 % | 8 % |
| `Silo`, `WaterTower`, `WindTower` | 19 to 20 % | 6 to 7 % | 1 to 2 % | 1 % | 6 to 7 % | 2 to 3 % |
| All | 28 % | 13 % | 7 % | 4 % | 12 % | 7.4 % |
| Samples of a job, average | 667 | 859 | 1031 | 1132 | 1068 | not counted |
| Samples, 99 of 100 jobs stay under | 4120 | 5036 | 7237 | 9126 | not counted | not counted |

- The probe behind the first columns gave the further sites 96 candidates of their own. The engine shares 96 for the
  whole job, so `Trains` and `Pipeline` come out a little worse.
- With the example content on the test world, looking for sites took 476 ticks for 100 jobs instead of 351, and 16 for
  one at most. The same 90 jobs found a site.

**How the comparison behaves:**

- `Director.PlansPerJob` 1 takes the first site with a plan.
- A gap that the pool rolled in a line is no hole. Only what was dropped counts as one.
- A site that a check or the ground refuses is a candidate, and none of the four.
- When the job is cancelled or fails while a plan is kept, that plan is dropped and nothing spawns.
- `/sy repeat` and `/sy theme … at` have their site given and don't compare.

**Ways that were not taken:**

- **Learning from earlier jobs.** The idea was to prefer ground near clusters that stand and to avoid ground near
  candidates that failed. It was not tried, as the maintainer decided. The site would then depend on more than the seed,
  the player's place and the content, and the design promises that the same ones give the same site.
- **Stopping at the first failure that comes from the map alone.** The same content will fail again on the same kind of
  ground, so the job could give up early. But a rejection doesn't say whether the ground or the content caused it. The
  job is bounded by `MaxCandidatesPerJob` instead. A rejected candidate costs only about 50 terrain samples. A theme
  that never fits shows in the counts of spawns and attempts per theme in `/sy diagnostics`.
- **One try for a scattered piece instead of 8** (`PlanJob.ScatterTries`). It would change every recorded plan and gain
  nothing, as the director's candidates fail at the anchor and not at the scattered pieces.

## From the last check to the first grid

- The checks are asked a last time when the plan is handed to the spawn runner. The first grid usually came 2 to 7 ticks
  after that, and up to 19 at the first use of a theme (measured).
- **There is no second check before the anchor,** as the maintainer decided. For players that is accepted by arithmetic:
  one who flies at 100 m/s moves under 30 m in the time planned for (4 to 8 ticks, with a margin), against a
  `MinPlayerDistance` of 2500 m. A ship that flies in after the check isn't seen.
- **The terrain isn't looked at a second time.** This was decided when a plan was handed over in the tick it was
  finished. Since a job compares up to four sites, a kept plan can wait some ticks while the others are planned. The
  site checks are asked again at the hand-over, the terrain isn't.

## What it costs

Measured by the case `director-measured` on the dedicated test server, on EarthLike, with the example content, an empty
server and made-up players. **It was measured on an earlier state:** with 24 candidates for a job and the first site
with a plan taken. The figures since then are in [the design](../Design.md#11-performance-budgets). These say where the
time goes.

- **The ticks of a spawn,** from the hand-over to its end: Farm 8 at the first use and 5 after it, Paddock 12 and 8,
  Works 15, and 34 in one run. A whole job, from its start until the slot was free, took 7 to 21 ticks when it spawned
  and 3 when it found no site.
- **Finding a site.** Of 100 places spread over the planet 71 found one, after 1 to 24 candidates (6 in the median, 7.7
  in the mean). The other 29 failed for the ground at all 24. That is why the limit is 96 now.
- **A queue of 8 players on one slot.** A job starts only at a run, every 60 ticks. It held the slot for 3 to 28 ticks,
  17 to 20 % of the time between two runs in the mean.
- **The director's update, on the game thread:**

  | Update | Time |
  | --- | --- |
  | The first of a session that evaluated a player | 15 ms |
  | The first of a session that stepped a job | 46 to 81 ms |
  | The same two in the second pass of the session | 0.02 and 0.6 ms |
  | Later ones that stepped a job | typically 0.5 ms, at most 0.9 ms of 18 |
  | Later ones that only evaluated | 0.015 ms |
  | Later ones that did neither | next to nothing |

  So the slow ones are the first use of the code (roll, planner, checks), once in a session.
- **Where 8 ms for 19 job steps went** (7399 samples, 115 candidates checked): the terrain 2.6 ms, the queries for grids
  0.18 ms, the safe zones 0.12 ms, five hand-overs to the runner 0.007 ms, and the rest 5.1 ms. The rest is the planner
  between its samples, the engine's own checks and the roll.
- **The runner's update:** typically 0.02 to 0.05 ms with a spawn in flight, next to nothing with none.
- **Not explained:** single updates of the runner took 9 to 12 ms, in both passes, also with no spawn in flight and
  nothing started or arrived. The case measures from outside and can't tell the runner's own work from a pause of the
  thread. The runs of the garbage collector can't be counted, as mods may not use `System.GC`.
- **Not in these figures:** what it costs to read real players.

## Left on purpose

- **The site that is kept while a job compares isn't reserved.** Nothing can take it only because `MaxSpawnsInFlight` is 1.
  This has to be settled before that number is raised. So has the distance of two jobs at once, see [the
  design](../Design.md#52-choosing-a-site).
- **If the last check refuses the best plan, the next best isn't tried.** All plans would have to be kept for that. The
  check can refuse for a player or a grid that came by. It can also refuse because the plan reaches higher than the
  level circle its candidate was checked with, which can bring a tall piece too near to a player. For a tower of 60 m
  that stands alone that was 9 of 3000 jobs (measured).
- **A job whose planet is deleted goes on,** and its cluster can end up at the origin of the world. The maintainer
  decided twice to leave it: a job lasts some ticks, and an admin deletes planets while setting up a world, not in play.
- **The grid query that is a frame behind** is left as it is. It matters only for a grid that grows into the clearance
  in the very frame of the check, and only by the width of the new block.
- **A failed attempt waits a whole minute** (`RetryDelayTicks`). It was asked whether it should be less, and left.
- **When several players arrive in the same run,** the order in which the world lists them decides who is first.
- **A respawn counts as it comes.** Within `HeadingLifeTicks` it gives a heading from the place of death, and one far
  away counts as travelled. The maintainer decided to leave both.
- **`PlayersCheck` reads the players once for each candidate,** and the world works out the planet and the safe zone of
  each of them every time. That was cheap with made-up players. If it ever shows with many real ones, read them once per
  update.
- **Limits that only a broken collaborator or a save edited by hand reaches.** They came up in reviews, and the
  maintainer left them:
  - *Calls back into the director while it works:* an unload or a switch-off from within the draw of a number, a switch
    off and on again within one evaluation, a switch-off or an unload from within the reading of the players.
  - *Something that throws where nothing should:* a handle whose `Progress` throws while its job is cancelled isn't
    discarded. A logger that throws defeats the guards of the session, and the exception then leaves the update,
    `SaveData` or `UnloadData`.
  - *A clock of the table near `long.MaxValue`:* the deadlines wrap below 0.
  - *Numbers beyond any world:* `Travel.AlongSurface` gives no number for places around 1e160.
