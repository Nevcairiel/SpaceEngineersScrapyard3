# Logs and messages

If something looks wrong, begin here:

- [No cluster spawns](Install-and-set-up.md#check-that-it-works)
- [A theme never finds a place](#messages-about-the-search-for-a-place)
- [There are no markers](Signals.md)
- [Grids are missing](#messages-about-grids)
- [Containers have no loot](#messages-about-loot)
- [Clusters have no owner](Clusters.md#factions-and-block-limits)
- [Settings can't be changed](Settings.md#change-settings-in-chat)
- [The server lags](Settings.md#settings-worth-knowing)

## Logs

Scrapyard writes into two logs on the server:

- The game's log has all warnings and errors, and the commands that change something. Search for `Scrapyard`. It is the
  newest `SpaceEngineersDedicated_….log` in the data folder of the server. In a world you host yourself, it is the
  newest `SpaceEngineers_….log` in `%AppData%\SpaceEngineers`. Players find the log of their own game there too.
- The world log has the same, and more detail with debug on. It is in the folder of [the settings
  file](Settings.md#the-settings-file). After "Save As" it stays in the folder of the world before, until you load the
  new one. Each line starts with the ticks since the world was loaded.

`/sy debug on` writes details about each cluster into the world log: its theme, seed and place, and why other places
weren't used. It stays on after a restart until `/sy debug off`.

The world log has two files, `Scrapyard-A.log` and `Scrapyard-B.log`. Each load of the world overwrites the older one.
So a log is gone after two more loads. Copy it before if you need it. `/sy diagnostics` names the file in use.

| Message | Meaning | What to do |
| --- | --- | --- |
| `World log limited to errors` | The file has almost reached 4 MiB, and only gets errors now | Load the world again. Turn debug off if you don't need it |
| `World log full` | It gets nothing more | The same |
| `World log unavailable` | The two files are damaged or can't be written | Stop the world and move both files away. If it happens again, check the permissions of the folder |
| `settings: the world keeps the name of its folder, …` | You used "Save As" with a colon in the name | Nothing. The new world has that name, so that [its settings are found](Settings.md#the-settings-file) |
| `settings: ERROR Could not write the settings of the new world. …` | "Save As" could not write the settings file | Stop the world. Copy the file from the folder of the world before, and remove the `.pending` and `.bak` files beside it. If the name of the new world ends in a dot, save it under another name instead |
| `settings: ERROR The file could not be read at the load, so the new world did not get it.` | The settings file already had a problem when you loaded the world | The same, and check the permissions of the folder |

### Messages about content

The log has every error and warning in the content, and a line such as
`Scrapyard content: 2 mods, 12 structures, … 0 errors, 1 warning, 0 disabled`. *Disabled* counts what isn't used because
of an error. `/sy errors` shows the same list in the game.

Most errors are for the author of the content. This one is for you:

| Error | What it means and what to do |
| --- | --- |
| `this mod has the same manifest Id as the mod '…', which is loaded before it` | Mostly the same mod is in the mod list twice, as a local copy and from the Workshop. Remove one. If they are different mods, only the first is used, and one of the authors has to change the id |

### Messages about grids

| Message | What it means | What to do |
| --- | --- | --- |
| `… not spawned: …`, only with debug on | A grid of a cluster is missing, with everything on it | If the reason is `it was not created in time`, see the next row. Otherwise tell the author of the content |
| `it was not created in time` or `gave up on the spawn of …` | The server took too long to create the grid | Nothing, if it is rare. Otherwise raise `Spawn.PieceTimeoutTicks`. If grids are still missing, restart the server |
| `… placeholder prefabs are missing (…)`, at the start | Files of Scrapyard are missing | Download the mod again |
| `let go of … though no ground was found under all of it` | A dynamic grid may have sunk in or fallen | Nothing. Only that grid is affected |
| `clearing trees for cluster … failed and is given up` | The trees at this cluster stay | Nothing. Only that cluster is affected |

### Messages about the search for a place

If there was no good place, `/sy diagnostics` shows how many places failed for which reason. With debug on, it is also
in the log:

```text
no site in 96 candidates: players 2, clusters 0, grids 5, safezones 0, water 0, the ground 89
```

This is normal now and then. If a theme never finds a place, look at the highest number:

| Highest number | What it means and what to do |
| --- | --- |
| `the ground` | The ground is too rough for this theme. Raise `Director.MaxCandidatesPerJob`. If that doesn't help, only its author can change it |
| `players` or `grids` | There are many players or grids around. Travel on, or lower `Director.MinPlayerDistance` or `Director.MinGridClearance` |
| `clusters` | There are clusters everywhere around. Travel on, or [remove some](Commands.md#remove-a-cluster) |
| `safezones` | There are large safe zones around. Travel on |
| `water` | The water mod has put much of the land around under water. Travel to a larger piece of dry land |

If the line starts with `earlier rejections:`, a place was found after these.

### Messages about loot

With debug on, each cluster gets a line when its containers are done:

```text
Scrapyard: loot: cluster 12: 5 filled, 1 left, 2 datapads
```

*Filled* containers got loot. *Left* containers were chosen, but got nothing. Mostly they were already full, or a player
had claimed them.

| Error | What it means and what to do |
| --- | --- |
| `no usable container type '<name>'` | A mod with this container type is missing. Check the required items on the Workshop page of the content mod. If nothing is missing, tell its author |
| An error that names one block | Only that block is affected |

### The list of clusters can't be read

If the log has `the saved cluster table can't be read`, the list of clusters in the save is damaged. The director
doesn't run, and Scrapyard doesn't know the old clusters any more.

Load a backup of the world to get the list back. Or save and load the world again to go on without it. The old grids
then stay in the world, but show no signal and don't count for any limit.
