# All settings

<!-- Made from the catalogue of the settings by projects/ContentSchema. Don't edit it here. -->

Every setting of a world, in the order of the settings file. In chat, `/sy settings <key>` shows a setting with the same description. [Settings](Settings.md) explains how to change them.

A tick is one step of the game. At full simulation speed, 60 ticks are a second and 3600 ticks are a minute.

## Director

| Setting | What it does | Default | Accepts | A change in chat counts |
| --- | --- | --- | --- | --- |
| `Director.Enabled` | Switches the director on or off. The director places clusters around players who travel. If you change this in chat, it also takes effect at once. | `true` | true or false | at once |
| `Director.RunIntervalTicks` | How often the director runs. Each time, it checks a few players. | `60` ticks (1 second) | a whole number, 1 or more | from the next load of the world |
| `Director.PlayersPerRun` | How many players the director checks each time it runs, at most. | `4` players | a whole number, 1 or more | from the next load of the world |
| `Director.EvaluationIntervalTicks` | How long the director waits, at least, before it checks the same player again. With 0, it can check them each time it runs. | `900` ticks (15 seconds) | a whole number, 0 or more | from the next load of the world |
| `Director.TravelDistanceTrigger` | How far a player has to travel before a new cluster can spawn for them. Measured in a straight line, from where they were when the last cluster spawned or the chance said no. | `6000` metres | a number above 0 | from the next load of the world |
| `Director.SpawnChancePerTrigger` | How likely it is that a cluster spawns once a player has travelled that far. 0.6 is 60 %. If the chance says no, the player has to travel the same distance again. | `0.6` | a number from 0 to 1 | from the next load of the world |
| `Director.RetryDelayTicks` | How long the director waits after a failed attempt before it tries again for the same player. An attempt fails if there is no good place or the area is full, for example. With 0, it tries again the next time it checks the player. | `3600` ticks (1 minute) | a whole number, 0 or more | from the next load of the world |
| `Director.SpawnCooldownTicks` | How long a player has to wait after a cluster has spawned for them before they can get another one. 0 means no pause. | `7200` ticks (2 minutes) | a whole number, 0 or more | from the next load of the world |
| `Director.AreaRadius` | The size of the area around a player in which clusters are counted for MaxClustersPerArea. Keep it at least as large as MaxSpawnDistance. | `15000` metres | a number, 0 or more | from the next load of the world |
| `Director.MaxClustersPerArea` | How many clusters there can be around a player. A player who already has this many gets no new ones. With 0, the director places none at all. | `10` clusters | a whole number, 0 or more | from the next load of the world |
| `Director.MaxSpawnsInFlight` | How many clusters the director places at the same time. Only 1 is possible. | `1` cluster | 1 only | from the next load of the world |
| `Director.MinSpawnDistance` | How far away a new cluster is, at least, from the player it spawns for. Measured along the ground to the edge of the cluster. To bring clusters closer, lower MinPlayerDistance too. Goes together with `Director.MaxSpawnDistance`. | `2500` metres | a number, 0 or more | from the next load of the world |
| `Director.MaxSpawnDistance` | How far away a new cluster is, at most, from the player it spawns for. Measured along the ground to the centre of the cluster. Goes together with `Director.MinSpawnDistance`. | `10000` metres | a number above 0 | from the next load of the world |
| `Director.MinPlayerDistance` | How far the edge of a new cluster stays away from every player, not only from the one it spawns for. | `2500` metres | a number, 0 or more | from the next load of the world |
| `Director.MinGridClearance` | How far the edge of a new cluster stays away from every grid in the world. | `300` metres | a number, 0 or more | from the next load of the world |
| `Director.MaxCandidatesPerJob` | How many places Scrapyard looks at for one cluster, at most. Raise it if clusters often find no place. | `96` places | a whole number, 1 or more | from the next load of the world |
| `Director.CandidatesPerTick` | How many bad places Scrapyard skips in one tick while it looks for a good one. Lower it if the server lags during the search. | `4` places | a whole number, 1 or more | from the next load of the world |
| `Director.PlansPerJob` | How many good places Scrapyard compares, at most, if some grids of the cluster find no room. With 1, it uses the first good place. | `4` places | a whole number, 1 or more | from the next load of the world |
| `Director.TravelSeen` | How far a player has to move before the director knows in which direction they travel. Most clusters spawn ahead of the player. | `50` metres | a number, 0 or more | from the next load of the world |
| `Director.HeadingLifeTicks` | How long the director remembers in which direction a player travels. After that, a cluster can spawn on any side. Keep it above EvaluationIntervalTicks. With 0, the direction isn't remembered. | `7200` ticks (2 minutes) | a whole number, 0 or more | from the next load of the world |

## Spawn

| Setting | What it does | Default | Accepts | A change in chat counts |
| --- | --- | --- | --- | --- |
| `Spawn.BlocksPerTick` | How many blocks Scrapyard starts to spawn in one tick, for all clusters together. Lower it if the server lags while a cluster spawns. The grids then spawn more slowly. | `1000` blocks | a whole number, 1 or more | from the next load of the world |
| `Spawn.SamplesPerTick` | How many points of the ground Scrapyard reads in one tick to plan clusters. Lower it if the server lags while Scrapyard looks for a place. The search then takes longer. | `500` samples | a whole number, 1 or more | from the next load of the world |
| `Spawn.PieceTimeoutTicks` | How long a grid may take to spawn before Scrapyard gives up on it. Raise it on a slow server. | `600` ticks (10 seconds) | a whole number, 1 or more | from the next load of the world |
| `Spawn.StaticBurial` | How deep a building sinks into the ground, at least, measured from the lowest ground below it. With a higher value, the ground can come up through its floor. Keep it well below 2.5 m, the height of a large block. | `0.5` metres | a number above 0 | from the next load of the world |
| `Spawn.ClearTrees` | Removes the trees where the grids of a cluster stand, if the server has loaded the ground there. The trees don't grow back. | `true` | true or false | from the next load of the world |

## Tracking

| Setting | What it does | Default | Accepts | A change in chat counts |
| --- | --- | --- | --- | --- |
| `Tracking.EndedClusterMemoryTicks` | How long Scrapyard remembers the place of an ended cluster. During this time, no new cluster spawns there, and the old one still counts for MaxClustersPerArea. | `36000` ticks (10 minutes) | a whole number, 0 or more | from the next load of the world |
| `Tracking.OwnSplitFrames` | For how many frames after a grid has spawned the parts that break off it still belong to the cluster. The loot also waits this long. There is no reason to change it. | `2` frames | a whole number from 1 to 60 | from the next load of the world |

## Loot

| Setting | What it does | Default | Accepts | A change in chat counts |
| --- | --- | --- | --- | --- |
| `Loot.ContainersPerTick` | How many containers Scrapyard works on in one tick when it fills them with loot. Lower it if the server lags just after a cluster has spawned. With 0, no loot is added. | `25` containers | a whole number, 0 or more | from the next load of the world |

## Signals

| Setting | What it does | Default | Accepts | A change in chat counts |
| --- | --- | --- | --- | --- |
| `Signals.Enabled` | Shows markers on the HUD that lead players to clusters nobody has visited yet. | `false` | true or false | at once |
| `Signals.VisibleRange` | How far away a player can see a marker. Measured from the camera. | `8000` metres | a number above 0 | within about 2 seconds |
| `Signals.DiscoveryRange` | How close a player has to get to the edge of a cluster until it counts as visited. Its marker is then gone for good, so a larger range can remove many markers at once. This also counts while signals are off. | `2000` metres | a number, 0 or more | within about 2 seconds |
| `Signals.IntervalSeconds` | How often a marker shows: once in this time. Can't be shorter than VisibleSeconds. Goes together with `Signals.VisibleSeconds`. | `15` seconds | a whole number, 1 or more | within about 2 seconds |
| `Signals.VisibleSeconds` | How long a marker shows each time. Can't be longer than IntervalSeconds. Goes together with `Signals.IntervalSeconds`. | `3` seconds | a whole number, 1 or more | within about 2 seconds |

## Logging

| Setting | What it does | Default | Accepts | A change in chat counts |
| --- | --- | --- | --- | --- |
| `Logging.Debug` | Writes more detail into the log. This helps to find out why something doesn't work. | `false` | true or false | at once |
