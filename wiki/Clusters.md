# Clusters

## Where and when clusters appear

Clusters spawn by themselves around players who travel on a planet. All numbers here are the defaults. You can change
them under [`Director`](All-settings.md#director) in [the settings](Settings.md#the-settings-file).

- **The first one is free.** After each start of the server, every player gets one cluster without having to travel, as
  soon as they are on a planet. If there is no place for it, Scrapyard tries again until one has spawned. A player who
  leaves and joins again doesn't get a second free one.
- **After that, players have to travel.** They must get 6 km away from where they were when their last cluster spawned
  (`Director.TravelDistanceTrigger`). This is measured along the ground and in a straight line, so flying in a circle
  doesn't help. Going to another planet counts as far enough.
- **Then it is up to chance.** A cluster spawns with a chance of 60 % (`Director.SpawnChancePerTrigger`). If the chance
  says no, the player has to travel another 6 km from there.
- **Where it spawns:** mostly ahead of a player who travels, between 2.5 km and 10 km away from them
  (`Director.MinSpawnDistance` and `Director.MaxSpawnDistance`). It also stays 2.5 km away from every other player
  (`Director.MinPlayerDistance`), 300 m away from all grids (`Director.MinGridClearance`) and out of safe zones.
- **To bring clusters closer,** lower both `Director.MinSpawnDistance` and `Director.MinPlayerDistance`. If you use
  [signals](Signals.md), keep both above `Signals.DiscoveryRange`, or lower that too. Otherwise a cluster counts as
  visited as soon as it spawns, and never shows its marker.
- **How many:** a player with 10 clusters within 15 km gets no new one (`Director.MaxClustersPerArea` and
  `Director.AreaRadius`). Players who travel together share this number. Each of them gets clusters until the area is
  full.
- **There is no limit for the whole world.** On a server that runs for a long time, the number of clusters grows as the
  players explore. To slow that down, lower the chance or raise the distance. You can also [remove
  clusters](Commands.md#remove-a-cluster) that nobody needs.
- **Who gets none:** a player who is dead, off the planet or in a safe zone. A player in a seat gets clusters as usual.
- **There is a pause of two minutes** after each cluster before the same player gets another one
  (`Director.SpawnCooldownTicks`). It is meant for servers with a raised speed limit, where players travel far in a
  short time. Raise it if clusters spawn too often.
- **An admin can place one at once** with [`/sy spawn`](Commands.md#place-a-cluster-around-a-random-player), without
  travel, chance and pause. The limit of the area still counts.
- **Only the player's own body counts,** not a ship that they steer from far away.
- **A player with a new identity counts as a new player** and gets a free cluster again. In a world with permanent
  death, the game gives a new identity at each respawn. It also gives one to a player who was away for a long time and
  has no block in the world, if the game removes old identities (`RemoveOldIdentitiesH`, off by default).

**When no cluster spawns.** For each attempt, Scrapyard looks at up to 96 places around the player. On rough ground, it
can happen that none of them is even enough. The next attempt follows a little more than a minute later. The player
doesn't have to travel for it, and a new theme is picked. Small themes find a place more easily, so you see them more
often on rough ground.

`/sy director` shows [your own status](Commands.md#read-the-directors-status). `/sy diagnostics` shows the status of
each player and why the last attempt failed, for example because the area is full.

**How it appears.** The main grid of a cluster spawns first. The others follow, mostly within a second. A building or
vehicle takes longest when it spawns for the first time after a start of the server. The first cluster can cause one
short hitch. That is normal. The containers are filled a few ticks after the last grid.

**If the server stops while a cluster is spawning,** the missing grids don't spawn later. If it stops just before the
containers are filled, the rest of them keep what the author saved in them. The same happens if you load a save that was
made in such a moment. Saving while the world keeps running does no harm.

To stop the server without this problem:

1. Switch the director off with `/sy director off`.
2. Wait until `/sy director` shows `0 active jobs`.
3. If somebody placed clusters with `/sy theme`, `/sy structure` or `/sy repeat`, wait until each one has given its
   [second answer](Commands.md#place-a-cluster).
4. Wait until no line of `/sy clusters` has `[loot due]`.

**To have no loot,** set `Loot.ContainersPerTick` to 0. From the next load of the world, Scrapyard puts nothing into the
containers of new clusters. What the author saved in them stays there.

### Trees at a cluster

A dynamic grid that spawns on a tree is thrown around and loses blocks. So Scrapyard removes the trees where the grids
of a cluster stand, and up to 2.5 m beside them. You can turn this off with `Spawn.ClearTrees`.

- The trees stay gone, also after a save. Turning the setting off doesn't bring them back.
- Only trees are removed. Bushes, wild crops and boulders stay.
- Trees are removed only where the server has loaded the ground. So a building without a dynamic grid near it can keep a
  tree inside. The only way to remove it is to cut it down.
- **A player who is close by when a cluster spawns may still see a removed tree** and can walk through it. It is gone
  after they join again. This happens mostly with clusters that are placed by a command.

### Before you delete a planet

1. Switch the director off with `/sy director off`. If you delete the planet while a cluster is spawning, the cluster
   can end up in the middle of the world.
2. Wait until `/sy director` shows `0 active jobs`. If somebody placed clusters with `/sy theme`, `/sy structure` or
   `/sy repeat`, also wait until each one has given its [second answer](Commands.md#place-a-cluster).
3. Remove the clusters on this planet if you don't want to keep them. Without the planet they stay in the world and in
   the list.
4. Delete the planet. Then turn the director on again with `/sy director on`.

## How long clusters stay

A cluster stays until players have taken it apart or taken it over. Scrapyard never removes one. It only keeps a list of
the grids that belong to it. When no grid counts any more, the cluster has *ended*. It then leaves the list and its
[signal](Signals.md) disappears. The grids that are left stay in the world.

Each subgrid is on that list by itself, so everything below is true for each one alone.

**A grid doesn't count while a player owns a block of it,** even if that player is offline. It counts again in these
cases:

- That block is ground off while the cluster still exists, and another block of the grid has an owner.
- The game has given that player a new identity, so the block belongs to nobody who plays. This can take until the next
  load of the world.

**A grid never counts again:**

- when its last block with an owner is gone. A block with a terminal loses its owner when it is badly damaged or ground
  down below its hacking line. If somebody welds it up again, it belongs to them, and the cluster doesn't return;
- when it breaks in two, even if only a small part comes off. Neither part counts then.

**Special cases:**

- A pasted copy of a grid belongs to no cluster.
- Some grids can't have an owner, such as fences and pieces of road. They only count in a cluster that has no other
  grids. Nobody can claim such a cluster. It ends when its grids are removed or cut apart.
- To get rid of a cluster yourself, see [Remove a cluster](Commands.md#remove-a-cluster).

**The place of an ended cluster is remembered for ten minutes** (`Tracking.EndedClusterMemoryTicks`). During that time,
no new cluster spawns in the same place, and the old one still counts for the limit of the area. The time passes only
while the world runs. At half simulation speed it takes twice as long.

## Factions and block limits

**The faction that owns the clusters** is part of the content mod. The game creates it when the world loads. There are
three problems with it that disable the themes of this faction: it is missing, it has no founder, or its founder is a
player. Nothing from these themes spawns then, and the log has an error with the tag of the faction. To look at the
faction, turn on the creative tools on the admin screen. You then find it by its tag in the list of factions in the
terminal, with its members.

- **It is missing:** the world may have a limit on factions (`MaxFactionsCount`). If there are already that many
  factions that players can join, the game adds no further one and doesn't tell you. Raise the limit or remove a
  faction, and load the world again.
- **It has no founder:** never use "Remove owner" in the list of the admin screen on a grid of a cluster. The game then
  also deletes the other grids of this faction in the list, and the founder of the faction. Clusters that spawn later
  belong to nobody, and there may be no error about it. Load a backup of the world from before.
- **Its founder is a player:** this can have two reasons.
  - A faction of players has the same tag. Give the faction of the players another tag.
  - A player joined the faction and became its founder when the old one was removed. Kick all its members in the
    terminal, which an admin can do. When the last one is gone, the game removes the faction.

  Then load the world again. The game creates the faction of the mod anew.

**Block limits.** The blocks of a cluster have an owner, but nobody counts as the player who built them.

- They don't count for anybody's limits, and not for the budget that all NPCs of the world share (`PiratePCU`). So
  clusters don't stop the game's own cargo ships and encounters. For a player who takes over a wreck, nothing is added
  either.
- The game can show a wrong PCU number for a damaged or repaired wreck until the world is loaded again. It doesn't count
  for anybody.
- A projector on a wreck ignores the block limits, also after a player has taken it over. If you don't want that, grind
  the projector down or remove it before a player gets it. You can also ask the author of the content to leave
  projectors out.
