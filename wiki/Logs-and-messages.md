# Logs and messages

## Logs

Scrapyard writes into two logs on the server. Only a few lines about signals can also be in the log of a player's own
game.

- **The game's log** has the start, all warnings and errors, and the commands that place a cluster or change something.
  To find these lines, search for `Scrapyard`.
- **The world log** has the same, and more detail when debug is on. It is in the same folder as the settings file. Each
  line there starts with a number, the ticks since the world was loaded. To find the time of day, look for the same line
  in the game's log, which has the time. From there, 60 ticks are one second.

**The world log has two files,** `Scrapyard-A.log` and `Scrapyard-B.log`. Each load of the world overwrites the older
one. So a log is gone after two more loads. If you need it, copy it before. The game's backups of the world don't
include these files. `/sy diagnostics` names the file in use, how full it is and how many lines were left out.

**`/sy debug on` writes more detail about each placement:** the player, the theme, the seed, the place, why other places
weren't used, and how it ended. It works at once and is saved, so it stays on after a restart until you type
`/sy debug off`. It is off by default. It can't show what has already happened, so turn it on before you test something.

**When the world log has a problem,** the clusters aren't affected. The game's log still gets the warnings and errors.
You find one of these lines in the game's log and in `/sy diagnostics`:

| Message | Meaning | What to do |
| --- | --- | --- |
| `World log limited to errors` | The file has almost reached its limit of 4 MiB. It only gets errors from now on. Commands and warnings are only in the game's log | Load the world again to start the next file. Turn debug off if you don't need it |
| `World log full` | The file gets nothing more | The same |
| `World log unavailable` | The two files can't be read or written, or both are damaged. Scrapyard doesn't overwrite them then | Stop the world, move both files to another place and start again. If it happens again, check the permissions of the folder |

### Messages about content

When a world starts, the log gets one line for each error and warning in the content of the mods. One more line has the
totals, such as `Scrapyard content: 2 mods, 12 structures, … 0 errors, 1 warning, 0 disabled`.

- *Disabled* counts definitions that aren't used because of an error.
- `… left out` at the end counts mods whose content isn't used at all.
- If a theme names a faction that is missing or can't own grids, you see the line twice. Only the second one, a little
  later, is correct.

`/sy errors` shows the same errors and warnings in the game. Most of them are for the author of the content, but this
one is for you:

| Error | What it means and what to do |
| --- | --- |
| `this mod has the same manifest Id as the mod '…', which is loaded before it` | Two mods use the same id for their content. Only the first of them in the world's mod list is used. Often it is the same mod twice, as a local copy and from the Workshop. Remove one of them. If they are different mods, one of the authors has to change the id |

### Messages about grids

`… not spawned: …` and its reasons are only written with debug on, and only in the world log. For a cluster placed with
`/sy theme`, `/sy structure` or `/sy repeat`, the first reason is also in the answer. The other messages are always
written.

| Message | What it means | What to do |
| --- | --- | --- |
| `… not spawned: …` | A grid of a cluster is missing, together with everything that would have been on it. The rest of the cluster is there | Read the reason behind it. If it is `it was not created in time`, see the next row. Any other reason is about the grid itself, so tell the author of the content |
| `it was not created in time` | The grid didn't spawn within `Spawn.PieceTimeoutTicks` | Nothing, if it is rare. If it happens often, the server is overloaded. Raise the setting |
| `gave up on the spawn of …` | The same as in the row above, but the game was still creating the grid. If it spawns after all, Scrapyard removes it | As above. If grids are still missing after that, restart the server |
| `… placeholder prefabs are missing (…)`, at the start | Files of the Scrapyard mod are missing | Download the mod again |
| `let go of … though no ground was found under all of it` | The ground under a dynamic grid wasn't loaded after a second. The grid may sink in or fall | Nothing. Only that grid is affected |
| `clearing trees for cluster … failed and is given up` | The trees at this cluster stay | Nothing. Only that cluster is affected |

### Messages about the search for a place

These are only in the log with debug on.

**If there was no good place,** the log has this line. `/sy diagnostics` also shows it after `last:`:

```text
no site in 96 candidates: players 2, clusters 0, grids 5, safezones 0, the ground 89
```

Each number is how many places weren't used for that reason. A single line like this is normal. If a theme never finds a
place, look at the highest number:

| Highest number | What it means and what to do |
| --- | --- |
| `the ground` | The ground is too rough for that theme. Raise `Director.MaxCandidatesPerJob`. If that doesn't help, there isn't enough flat ground for this theme, and only its author can change that |
| `players` or `grids` | There are many players or many grids around the player. It gets better when they travel on. Or lower `Director.MinPlayerDistance` or `Director.MinGridClearance` |
| `clusters` | There are clusters everywhere around the player. [Remove some](Commands.md#remove-a-cluster), and their places are free after ten minutes. Or let the player travel on |
| `safezones` | There are large safe zones around the player. The player has to travel on |

**If a place was found,** you don't have to do anything. The log can have this line about the places before it:

```text
earlier rejections: …, the ground 5, less complete 2
```

Here, 5 places weren't used because of the ground. At 2 other places, no more grids had room than at the place that was
used.

### Messages about loot

With debug on, each cluster gets a line when its containers are done:

```text
Scrapyard: loot: cluster 12: 5 filled, 1 left, 2 datapads
```

- **filled:** containers that were chosen and got something.
- **left:** containers that were chosen and got nothing. There are many possible reasons: they were already full or had
  enough of these items, they are gone, a player has claimed them, or their container type can't be used. It can also be
  that something went wrong, or that the cluster ended first. If something went wrong, the container can still have some
  items.
- Containers that weren't chosen aren't counted. If none was chosen, there is no line.
- **`, 1 datapads left out`:** a datapad was picked, but it isn't in any container. Mostly this is because its container
  got nothing. It isn't put into another one.
- **`, ended before its loot was done`:** somebody removed or claimed the cluster first.

Errors about loot are always in the log:

| Error | What it means and what to do |
| --- | --- |
| `no usable container type '<name>'` | A mod with this container type is missing, or the type has no items. Check the required items on the Workshop page of the content mod and add what is missing. If nothing is missing, tell its author. You see this once for each cluster and name |
| An error that names one block | Only that block is affected. The others are still filled |

### The list of clusters can't be read

`Scrapyard: error:` with `the saved cluster table can't be read` means that the list of clusters in the save is damaged.
The world loads, but Scrapyard starts with an empty list. The director places no clusters until you load the world
again. The grids of the old clusters stay in the world, but Scrapyard doesn't know them any more. They show no signal
and don't count for any limit.

- **To get the list back,** load a backup of the world. It has its own list.
- **To go on without the list,** save and load the world again. New clusters then spawn as before. You can keep or
  remove the old grids.
