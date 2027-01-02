# All settings

<!-- Made from the catalogue of the settings by projects/ContentSchema. Don't edit it here. -->

Every setting of a world, in the order of the settings file. In chat, `/sy settings <key>` shows a setting with the same description. [Settings](Settings.md) explains how to change them.

A tick is one step of the game. At full simulation speed, 60 ticks are a second and 3600 ticks are a minute.

## Director

| Setting | What it does | Default | Accepts | A change in chat counts |
| --- | --- | --- | --- | --- |
| `Director.Enabled` | Switches the director on or off. The director is the part of Scrapyard that places clusters around players who travel. Clusters that are already there stay. | `true` | true or false | at once |
| `Director.TravelDistanceTrigger` | How far a player has to travel before a new cluster can spawn for them. Lower it for more clusters. Measured in a straight line, from where they were when the last cluster spawned or the chance said no. Their first cluster after each load of the world needs no travel. | `1500` metres | a number above 0 | from the next load of the world |
| `Director.SpawnChancePerTrigger` | How likely it is that a cluster spawns once a player has travelled that far. 0.6 is 60 %. If the chance says no, the player has to travel the same distance again. | `0.6` | a number from 0 to 1 | from the next load of the world |
| `Director.SpawnCooldownTicks` | How long a player has to wait after a cluster has spawned for them before they can get another one. Travel during this time counts. Players in fast vehicles are mostly held back by this and not by the distance. 0 means no pause. | `7200` ticks (2 minutes) | a whole number, 0 or more | from the next load of the world |
| `Director.MaxPlayerAltitude` | How high above the ground a player can be and still get new clusters. Without this limit, long flights leave clusters behind that nobody has seen. Travel higher up still counts, so a cluster can spawn once the player comes down. 0 means no limit. | `4000` metres | a number, 0 or more | from the next load of the world |
| `Director.MinSpawnDistance` | The shortest distance between a new cluster and the player it spawns for. Measured along the ground to the edge of the cluster. Can't be above MaxSpawnDistance. To bring clusters closer, lower MinPlayerDistance too. Keep both above Signals.DiscoveryRange, or a cluster counts as visited as soon as it spawns. | `2500` metres | a number, 0 or more | from the next load of the world |
| `Director.MaxSpawnDistance` | The longest distance between a new cluster and the player it spawns for. Measured along the ground to the centre of the cluster. Can't be below MinSpawnDistance. Keep it at least a few hundred metres above that, or large clusters find no room. | `9000` metres | a number above 0 | from the next load of the world |
| `Director.MinPlayerDistance` | The shortest distance between a new cluster and any player, not only the one it spawns for. Measured in a straight line to the edge of the cluster. For the player it spawns for, MinSpawnDistance counts as well. | `2500` metres | a number, 0 or more | from the next load of the world |
| `Director.MinGridClearance` | How far the edge of a new cluster stays away from all grids, such as bases and parked vehicles, and from other clusters. | `2000` metres | a number, 0 or more | from the next load of the world |
| `Director.MaxClustersPerArea` | How many clusters there can be around a player. A player who already has this many gets no new ones. Visited clusters count too. A cluster only stops counting some time after it has ended, see Tracking.EndedClusterMemoryTicks. With 0, the director places none at all. | `15` clusters | a whole number, 0 or more | from the next load of the world |
| `Director.AreaRadius` | How far around a player clusters are counted for MaxClustersPerArea. A larger radius means fewer clusters. Keep it at least as large as MaxSpawnDistance, or some clusters aren't counted. | `15000` metres | a number, 0 or more | from the next load of the world |
| `Director.RetryDelayTicks` | How long the director waits after a failed attempt before it tries again for the same player. They don't have to travel again. An attempt fails if there is no good spot or the area is full, for example. With 0, it tries again the next time it checks the player. | `3600` ticks (1 minute) | a whole number, 0 or more | from the next load of the world |
| `Director.MaxCandidatesPerJob` | How many spots on the ground Scrapyard tries for one cluster, at most. This isn't the number of clusters. Raise it if clusters often find no room. | `96` spots | a whole number, 1 or more | from the next load of the world |
| `Director.PlansPerJob` | How many good spots Scrapyard compares, at most, if parts of a cluster find no room. It takes the one where most of them fit, and leaves the others out. Raise it if clusters often look incomplete. With 1, it uses the first good spot. | `4` spots | a whole number, 1 or more | from the next load of the world |
| `Director.CandidatesPerTick` | How many bad spots Scrapyard skips in one tick while it looks for a good one. If the server lags during the search, lower Spawn.SamplesPerTick first and then this. | `4` spots | a whole number, 1 or more | from the next load of the world |
| `Director.TravelSeen` | How far a player has to move before the director knows in which direction they travel. Most clusters spawn ahead of the player. | `50` metres | a number, 0 or more | from the next load of the world |
| `Director.HeadingLifeTicks` | How long the director remembers in which direction a player travels. After that, a cluster can spawn on any side. Keep it above EvaluationIntervalTicks, or the direction is mostly unknown. With 0, the direction isn't remembered. | `7200` ticks (2 minutes) | a whole number, 0 or more | from the next load of the world |
| `Director.RunIntervalTicks` | How often the director runs. Each time, it checks a few players. There is mostly no reason to change it. | `60` ticks (1 second) | a whole number, 1 or more | from the next load of the world |
| `Director.PlayersPerRun` | How many players the director checks each time it runs, at most. This only matters on servers with many players. | `4` players | a whole number, 1 or more | from the next load of the world |
| `Director.EvaluationIntervalTicks` | How long the director waits, at least, before it checks the same player again. There is mostly no reason to change it. With 0, it can check them each time it runs. | `900` ticks (15 seconds) | a whole number, 0 or more | from the next load of the world |
| `Director.MaxSpawnsInFlight` | How many clusters the director places at the same time. Only 1 is possible, so there is nothing to change. | `1` cluster | 1 only | from the next load of the world |

## Signals

| Setting | What it does | Default | Accepts | A change in chat counts |
| --- | --- | --- | --- | --- |
| `Signals.Enabled` | Shows markers on the HUD that lead players to clusters nobody has visited yet. | `false` | true or false | at once |
| `Signals.VisibleRange` | How far away a player can see a marker. Measured from the camera. To show every new cluster at once, set it at least 1 km higher than Director.MaxSpawnDistance. | `8000` metres | a number above 0 | within about 2 seconds |
| `Signals.DiscoveryRange` | How close a player has to get to the edge of a cluster until it counts as visited. Its marker then disappears for everybody and for good. Lower it to lead players closer. Be careful when you raise it, as every cluster with a player within the new range loses its marker. This also counts while signals are off. | `1000` metres | a number, 0 or more | within about 2 seconds |
| `Signals.IntervalSeconds` | How often a marker shows: once in this time. Can't be shorter than VisibleSeconds. If both are the same, markers always show. | `15` seconds | a whole number, 1 or more | within about 2 seconds |
| `Signals.VisibleSeconds` | How long a marker shows each time. Can't be longer than IntervalSeconds. | `5` seconds | a whole number, 1 or more | within about 2 seconds |

## Spawn

| Setting | What it does | Default | Accepts | A change in chat counts |
| --- | --- | --- | --- | --- |
| `Spawn.BlocksPerTick` | How many blocks Scrapyard starts to spawn in one tick, for all clusters together. Lower it if the server lags while a cluster spawns. The grids then spawn more slowly. A building or vehicle is always started whole, so a large one can still cause lag. | `1000` blocks | a whole number, 1 or more | from the next load of the world |
| `Spawn.SamplesPerTick` | How many points of the ground Scrapyard reads in one tick to plan clusters. Lower it if the server lags while Scrapyard looks for a spot, before the cluster is there. The search then takes longer. | `500` samples | a whole number, 1 or more | from the next load of the world |
| `Spawn.PieceTimeoutTicks` | How long a grid may take to spawn before Scrapyard gives up on it. The cluster then stays without it, or doesn't spawn at all if it is the main grid. Raise it on a slow server. | `600` ticks (10 seconds) | a whole number, 1 or more | from the next load of the world |
| `Spawn.StaticBurial` | How deep a building sinks into the ground, at least, measured from the lowest ground below it. With a higher value, the ground can come up through its floor. Keep it well below 2.5 m, the height of a large block. | `0.5` metres | a number above 0 | from the next load of the world |
| `Spawn.ClearTrees` | Removes the trees where the grids of a cluster stand, if the server has loaded the ground there. The trees don't grow back. | `true` | true or false | from the next load of the world |

## Loot

| Setting | What it does | Default | Accepts | A change in chat counts |
| --- | --- | --- | --- | --- |
| `Loot.ContainersPerTick` | How many containers Scrapyard works on in one tick when it fills them with loot. Lower it if the server lags just after a cluster has spawned. With 0, no loot is added. | `25` containers | a whole number, 0 or more | from the next load of the world |

## Tracking

| Setting | What it does | Default | Accepts | A change in chat counts |
| --- | --- | --- | --- | --- |
| `Tracking.EndedClusterMemoryTicks` | How long Scrapyard remembers where a cluster was after it has ended. A cluster ends when players have taken over or taken apart all its grids. During this time, no new cluster spawns there, and the old one still counts for Director.MaxClustersPerArea. | `36000` ticks (10 minutes) | a whole number, 0 or more | from the next load of the world |
| `Tracking.OwnSplitFrames` | For how many frames after a grid has spawned the parts that break off it still belong to the cluster. The loot also waits this long. There is no reason to change it. | `2` frames | a whole number from 1 to 60 | from the next load of the world |

## Logging

| Setting | What it does | Default | Accepts | A change in chat counts |
| --- | --- | --- | --- | --- |
| `Logging.Debug` | Writes more detail into the log. This helps to find out why something doesn't work. | `false` | true or false | at once |
