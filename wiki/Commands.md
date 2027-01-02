# Commands

All commands start with `/sy`. Only players with the rank Admin or Owner can use them, and nobody else sees the answers.
`/sy help` lists them, and [All commands](All-commands.md) explains every option.

| Command | What it is for |
| --- | --- |
| `/sy content` | Lists the content mods, with the ids of their themes, structures and pools, and marks what isn't used because of a mistake |
| `/sy spawn` | [Places a cluster around a random player](#place-a-cluster-around-a-random-player) |
| `/sy theme`, `/sy structure` | [Place a cluster](#place-a-cluster) of your choice |
| `/sy clusters`, `/sy repeat` | [List the clusters](#list-and-repeat-clusters) near you, or place one of them again |
| `/sy director` | [Shows your status](#read-the-directors-status), or switches the director on and off |
| `/sy settings` | [Shows and changes the settings](Settings.md#change-settings-in-chat) |
| `/sy errors` | Lists what is wrong with the content and the settings |
| `/sy diagnostics` | A report on the running server, with all players and themes |
| `/sy debug` | [More detail in the log](Logs-and-messages.md#logs) |
| `/sy show`, `/sy measure`, `/sy ground`, `/sy loot`, `/sy tool` | Tools for [authors of content](Try-your-content.md) |

## Place a cluster

```text
/sy theme <id> [seed <number>] [here | at <place>]
/sy structure <id> [seed <number>] [here | at <place>]
```

`/sy theme` places a whole cluster, `/sy structure` a single structure with everything that belongs to it. For example:

```text
/sy theme Farm
/sy theme ScrapyardExample/Farm seed 110
/sy structure "My Hangar" at GPS:Old quarry:-45123.5:14700.25:-2160.125:
```

- `/sy content` copies a list of the ids. The part after the `/` is enough, unless two mods have the same id. Upper and
  lower case matter. Put an id with spaces in double quotes.
- You can leave out what is in `[ ]`. Without a place, or with `here`, the main grid spawns about 10 m ahead of your
  character or the seat you sit in. The spectator camera doesn't count. Get out of a large ship first, or the cluster
  can spawn inside it.
- After `at`, write a GPS entry from the game, or three numbers. The place must be on a planet, but it can be in the
  air. The grids always stand on the ground.
- The same seed gives the same cluster again, as long as the place and the mods are the same. Only the loot is always
  random.

**These two commands don't keep away from players, bases, safe zones or water.** Choose a place with a few hundred
metres of free ground.

You get two answers. The first has the id, the seed and the exact place, so you can place the same cluster again. The
second says how it went:

| Answer | Meaning |
| --- | --- |
| `Cluster #7 spawned (16 grids)` | All grids are there. 7 is the id of the cluster |
| `Cluster #7 spawned (15 of 16 grids)`, as a warning | The game didn't create one of the grids. If it happens often, see [the messages about grids](Logs-and-messages.md#messages-about-grids) |
| `3 left out` | Three grids found no room on this ground. Try another place or another seed |
| `Spawned 0 of 16 grids`, as an error | Nothing was placed. The next line has the reason |
| `not placed: …` | This place doesn't suit the cluster. Try another one |

If `/sy structure` answers `states no Owner in its Defaults`, the mod has no faction for structures that are placed
alone. Place a theme that uses it instead.

## Place a cluster around a random player

`/sy spawn` places a cluster in the same way as the director: a random theme, with the distances and limits from the
settings. Nobody has to travel for it, the altitude of the player doesn't matter, and it also works while the director
is off. This is useful for a test or to fill a new world. For the player it counts like any other cluster: their pause
and their travel start again.

If you get no answer, it worked. `/sy clusters` shows what has spawned near you, and `/sy diagnostics` the last cluster
of each player.

| Answer | What it means and what to do |
| --- | --- |
| `a cluster is still being placed. Try again when it stands` | Only one cluster is placed at a time. Wait some seconds |
| `no player is alive on a planet and outside a safe zone` | Only such a player can get a cluster |
| `the area is full: 15 clusters within 15000 m are the limit. Travel on to place more`, or `the area around every player is full: …` | The limit is `Director.MaxClustersPerArea` |
| `not placed: …` | It found no place, for [the reason in the answer](Logs-and-messages.md#messages-about-the-search-for-a-place). Try again |

## List and repeat clusters

`/sy clusters` lists the ten nearest clusters within 10 km. With `/sy clusters within 200000` it looks over the whole
planet.

```text
#3: Farm (ScrapyardExample), seed 110, 19 grids with subgrids, 12 counting, 523 m NE
```

- `#3` is the id of the cluster.
- `19 grids with subgrids` can be more than `/sy theme` said, because every subgrid counts.
- `12 counting` is how many of them [still count for the cluster](Clusters.md#how-long-clusters-stay). When none counts
  any more, it has ended and leaves the list.
- `523 m NE` is the distance and the compass direction. The game has no compass, but there are mods for it, such as HUD
  Compass. Without one, walk on and see whether the distance falls.
- `[loot due]` before the name or `spawning` at the end means that it isn't complete yet.

`/sy repeat 3 here` places the cluster with the id 3 again, ahead of you. Without `here` or `at`, it uses the old place,
even if the old cluster is still there.

To repeat a cluster that has ended, use `/sy theme` with its seed and place. You find them in the first answer when you
placed it, or in the [world log](Logs-and-messages.md#logs) if debug was on.

## Remove a cluster

There is no command for it, and no way to remove many clusters at once. Go there with the help of `/sy clusters`, and
delete its grids with the creative tools (Ctrl + X). Don't delete what players have built or taken over. Look around
before you leave: the cluster can already be off the list while fences and roads are still there.

You can also use the grid list of the admin screen. It shows the names from the prefabs, not the ids. **Don't use
"Remove owner" there,** because it [breaks the faction](Clusters.md#factions-and-block-limits).

## Read the director's status

`/sy director` shows your own status, `/sy diagnostics` that of all players. `/sy director off` and `/sy director on`
switch the director until the next restart. To keep it off, use `/sy settings Director.Enabled false`.

```text
Director on, 0 active jobs
You: 1210/1500 m, cooldown 87 s
```

- `0 active jobs`: the director isn't placing a cluster at the moment.
- `1210/1500 m`: how far you are from where you got your last cluster, in a straight line. If this starts from 0 without
  a new cluster, the chance said no.
- `new to the director`, `no travel point` or `first attempt free`: you haven't got your first cluster yet. It needs no
  travel.
- `travel point on another planet`: this counts as far enough.
- `looking for a place` or `spawning`: your next cluster is on its way.
- `cooldown 87 s`: the pause after your last cluster.
- `retry not before 42 s`: the last attempt failed. With `attempt open`, there was no good place, and the director tries
  again without more travel. Without it, the area around you is usually full.
- `waiting for a placement slot`: the director is placing a cluster for somebody else first.
- `in a safe zone`, `not on a planet`, `dead` or `too high (8.2 km above the ground)`: why you get no cluster at the
  moment. The highest altitude is `Director.MaxPlayerAltitude`.
- `last: …`: how the last attempt ended. Only in `/sy diagnostics`.

The director checks each player every 15 seconds, so nothing happens at once.

If `last: the area is full (17 of 15)` shows where hardly any cluster is left, some have ended in the last ten minutes.
They still count for that time.

## Reports in the clipboard

Long answers go into your clipboard, such as those of `/sy diagnostics`, `/sy errors` and `/sy content`. Paste them into
a text editor when you see `Sent to clipboard. Paste to verify.`

| Message | What it means and what to do |
| --- | --- |
| `Report timed out`, `Reports busy` | Repeat the command a little later |
| `Reports unavailable. Retry once connected.` | Wait a few seconds after joining. If it stays, Scrapyard failed to start |
| `Report exceeds 240 KiB` | Ask for less, such as `/sy settings Director` instead of all settings. The errors are also in the log of the server |

`/sy diagnostics` has the names of the players. Remove them before you post it in public. Values that look like a path
or a web address are shown as `[path withheld]`.

## Errors and warnings

An answer with `ERROR` means that the command failed. With `WARNING` it worked, but you should look at something.

| Message | What it means and what to do |
| --- | --- |
| `the Scrapyard engine is not running in this session; the server's log says why` | Scrapyard failed to start. Look for `Scrapyard: error:` in the log of the server. If a file or script is missing, download the mod again. If it is about the settings, [repair them](Settings.md#repair-the-settings). Report anything else on the Workshop page |
| `the director is not running in this session` | Only the director failed to start. The log says why |
| `Errors found. /sy errors for details, /sy content for mods.` | You see this when you join and the content or the settings have errors |

## Who can use the SY Authoring Tool

Only admins, as with the commands. Authors use it to [measure their
builds](Measure-a-build.md#use-the-sy-authoring-tool), and you don't need it to run a world. It hardly affects the
server.

If you become an admin while the item menu (G) is open, close and open it again to see the tool. If its icon is missing
or its model is pale, download Scrapyard again and restart the game.
