# Clusters

## Where and when clusters appear

Every player on a planet gets one cluster after each start of the server. After that, they have to travel. Once they are
far enough from where they got the last one, a new cluster spawns with a certain chance, mostly ahead of them. If the
chance says no, they have to travel the same distance again.

| What | Default | Setting |
| --- | --- | --- |
| Travel until the next cluster, in a straight line | 6 km | `Director.TravelDistanceTrigger` |
| Chance that it spawns | 60 % | `Director.SpawnChancePerTrigger` |
| Pause after a cluster | 2 minutes | `Director.SpawnCooldownTicks` |
| Distance to the player | 2.5 to 10 km | `Director.MinSpawnDistance`, `Director.MaxSpawnDistance` |
| Distance to every other player | 2.5 km | `Director.MinPlayerDistance` |
| Distance to all grids | 300 m | `Director.MinGridClearance` |
| Most clusters around a player | 10 within 15 km | `Director.MaxClustersPerArea`, `Director.AreaRadius` |

[Settings](Settings.md) explains how to change them.

- There is no limit for the whole world. On a server that runs for a long time, the clusters add up. To slow this down,
  lower the chance or raise the travel distance.
- To bring clusters closer, lower both `Director.MinSpawnDistance` and `Director.MinPlayerDistance`. With
  [signals](Signals.md) on, keep both above `Signals.DiscoveryRange`. Otherwise a cluster counts as visited as soon as
  it spawns.
- A player who is dead, off the planet or in a safe zone gets no cluster. A ship steered from far away doesn't count as
  the player.
- An admin can place a cluster at any time with [`/sy spawn`](Commands.md#place-a-cluster-around-a-random-player).

If the ground is too rough, Scrapyard may find no place. It then tries again about a minute later with another theme,
without more travel. `/sy diagnostics` shows why the last attempt for each player failed.

If the server stops while a cluster is spawning, the missing grids don't spawn later, and containers can be without
loot. To avoid this, switch the director off with `/sy director off`. Then wait until `/sy director` shows
`0 active jobs` and `/sy clusters` shows neither `spawning` nor `[loot due]`.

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

- a player owns a block of it. If the player loses that block and another one still has an owner, the grid counts again;
- no block of it has an owner any more;
- it breaks in two, even if only a small part comes off. Neither part counts then.

Grids that nobody can own, such as fences and pieces of road, only count if the cluster has nothing else. Such a cluster
ends when they are removed or cut apart.

For ten minutes after a cluster has ended, no new one spawns there, and it still counts for the limit of the area
(`Tracking.EndedClusterMemoryTicks`).

## Factions and block limits

The faction that owns the clusters is part of the content mod. If there is a problem with it, its themes are disabled
and the log has an error with its tag.

- **It is missing:** the world may have reached its limit on factions (`MaxFactionsCount`). Raise it or remove a
  faction, and load the world again. If that doesn't help, tell the author of the content.
- **It has no founder:** somebody used "Remove owner" in the grid list of the admin screen on a grid of a cluster. Never
  do that, because it also removes the founder. New clusters then have no owner, often without an error. Load a backup
  from before.
- **Its founder is a player:** a faction of players has the same tag, so change theirs. Or a player has taken over the
  mod's faction. Kick all its members, and the game removes it. In both cases, load the world again, and the game
  creates the faction anew.

The blocks of a cluster don't count for anybody's block limits, also after a player has taken it over. They don't use up
the PCU of the game's own NPC ships either (`PiratePCU`).

A projector on a wreck ignores the block limits of the player who uses it. If you don't want that, remove it or ask the
author of the content to leave projectors out.
