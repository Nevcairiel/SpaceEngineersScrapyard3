# Clusters

## Where and when clusters appear

Every player on a planet gets one cluster after each start of the server, unless there are already too many around them.
After that, they have to travel. Once they are far enough from where they were when they got the last one, a new cluster
spawns with a certain chance, mostly ahead of them. If the chance says no, they have to travel the same distance again.

| What | Default | Setting |
| --- | --- | --- |
| Travel until the next cluster, in a straight line | 1.5 km | `Director.TravelDistanceTrigger` |
| Chance that it spawns | 60 % | `Director.SpawnChancePerTrigger` |
| Pause after a cluster | 2 minutes | `Director.SpawnCooldownTicks` |
| Highest altitude of the player, above the ground | 4 km | `Director.MaxPlayerAltitude` |
| Distance to the player who travels | 2.5 to 9 km | `Director.MinSpawnDistance`, `Director.MaxSpawnDistance` |
| At least this far from every player | 2.5 km | `Director.MinPlayerDistance` |
| At least this far from all grids and other clusters | 2 km | `Director.MinGridClearance` |
| Most clusters around a player | 15 within 15 km | `Director.MaxClustersPerArea`, `Director.AreaRadius` |

[Settings](Settings.md) explains how to change them.

- There is no limit for the whole world. On a server that runs for a long time, the clusters add up. To slow this down,
  raise the pause, above all for players in fast vehicles, or the travel distance. To have fewer in one area, lower
  `Director.MaxClustersPerArea`.
- To bring clusters closer, lower both `Director.MinSpawnDistance` and `Director.MinPlayerDistance`. With
  [signals](Signals.md) on, keep both above `Signals.DiscoveryRange`. Otherwise a cluster counts as visited as soon as
  it spawns.
- A player who flies higher than that gets no clusters, but the distance still counts. So a cluster can spawn as soon as
  they come down.
- With the water mod, clusters only come to dry land, a little away from the shore. The tide doesn't reach them, but the
  waves of a storm can for a while.
- A player who is dead, not on a planet or in a safe zone gets no cluster. A ship steered from far away doesn't count as
  the player.
- An admin can place a cluster at any time with [`/sy spawn`](Commands.md#place-a-cluster-around-a-random-player).

If the ground is too rough, Scrapyard may find no place. It then tries again about a minute later with another theme,
without more travel. `/sy diagnostics` shows why the last attempt for each player failed.

If the server stops while a cluster is spawning, this one cluster stays incomplete: grids or loot can be missing. This
is rare. To be sure that nothing is spawning, in the whole world:

1. Switch the director off with `/sy director off`.
2. Wait until `/sy director` shows `0 active jobs`.
3. Wait until `/sy diagnostics` shows `Spawn plans 0, running spawns 0` and a 0 at `Pending loot`.

### Trees at a cluster

Scrapyard removes the trees where the grids of a cluster stand, as a dynamic grid that spawns on a tree gets damaged.
They don't grow back. You can turn this off with `Spawn.ClearTrees`.

A building can still have a tree inside if the server hadn't loaded the ground there. A player who was close by may see
a removed tree until they join again.

### Before you delete a planet

Switch the director off and wait until nothing is spawning, as described above. Remove the clusters on the planet if you
don't want to keep them, because they stay in the world without it. Then delete the planet and use `/sy director on`.

## How long clusters stay

Scrapyard never removes a cluster. It ends when players have taken all its grids over or apart. Its [signal](Signals.md)
then disappears, and the remaining grids stay in the world.

Every grid and subgrid counts by itself. It no longer counts for the cluster when

- a player owns a block of it. If the player loses that block, and another block of the grid still has an owner, the
  grid counts again;
- no block of it has an owner any more;
- it breaks in two, even if only a small part comes off. Neither part counts then. Only parts that come loose at the
  spawn, because the content mod removes a block that held them, still count.

Grids that nobody can own, such as fences and pieces of road, only count if the cluster has nothing else. Such a cluster
ends when they are removed or cut apart.

For ten minutes after a cluster has ended, no new one spawns there, and it still counts for the limit of the area. You
can change this time with `Tracking.EndedClusterMemoryTicks`.

## Factions and block limits

The faction that owns the clusters is part of the content mod. That mod also decides whether its clusters can shoot.

If there is a problem with the faction when the world loads, its themes are disabled, and the log has an error with its
tag:

- **It is missing:** the world may have reached its limit on factions (`MaxFactionsCount`). Raise it or remove a
  faction, and load the world again. If that doesn't help, tell the author of the content.
- **It has no founder:** somebody used "Remove owner" in the grid list of the admin screen on a grid of a cluster. Never
  do that, because it also removes the founder. Often there is no error then, and new clusters spawn without an owner.
  Load a backup from before.
- **Its founder is a player:** a faction of players has the same tag, so change theirs. Or a player has taken over the
  mod's faction. Kick all its members in the faction list of the terminal, with the creative tools of the admin screen
  on. The game then removes it. In both cases, load the world again, and the game creates the faction anew.

The blocks of a cluster don't count for anybody's block limits, even after a player has taken it over. They don't use up
the PCU of the game's own NPC ships either (`PiratePCU`).

A projector on a wreck ignores the block limits of the player who uses it. If you don't want that, remove it or ask the
author of the content to leave projectors out.
