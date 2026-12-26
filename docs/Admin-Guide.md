# Running a world with Scrapyard

This guide is for whoever runs a world with Scrapyard: how to set up the world, change the settings, use the commands
and read the logs.

Some words come up again and again:

- **The server** is the machine that runs the world: a dedicated server, or the game of the player who hosts it. In a
  world that you play alone it is your own game.
- **An admin** is a player whose rank in the game is Admin or Owner. If you play alone or host the world, you are the
  Owner.
- **A cluster** is one place that Scrapyard has put on a planet, with all its buildings and vehicles.
- **A grid** is one building or vehicle of a cluster, with everything on it. What hangs on it by rotors, hinges, pistons
  or wheels are its **subgrids**.
- **The director** is the part of Scrapyard that places clusters by itself while players travel.
- **A theme** and **a structure** are what a content mod describes: a theme is a whole cluster, a structure one building
  or vehicle with whatever stands around it.
- **`Farm`** in the examples stands for the id of a theme you have, and `ScrapyardExample` for the id of its content
  mod.
- **A seed** is a number that decides everything a cluster draws by chance, except its loot.
- **A tick** is one step of the game. There are 60 in a second at full simulation speed. If the server is slower, a time
  in ticks takes longer.

- [Install it](#install-it)
- [Set up the world](#set-up-the-world)
- [Where and when clusters appear](#where-and-when-clusters-appear)
- [How long clusters stay](#how-long-clusters-stay)
- [Signals](#signals)
- [Factions and block limits](#factions-and-block-limits)
- [The settings file](#the-settings-file)
- [Change settings in chat](#change-settings-in-chat)
- [Repair the settings](#repair-the-settings)
- [Settings worth knowing](#settings-worth-knowing)
- [Commands](#commands)
- [Place a cluster](#place-a-cluster)
- [List and repeat clusters](#list-and-repeat-clusters)
- [Remove a cluster](#remove-a-cluster)
- [Read the director's status](#read-the-directors-status)
- [Reports in the clipboard](#reports-in-the-clipboard)
- [Who can use the SY Authoring Tool](#who-can-use-the-sy-authoring-tool)
- [Logs](#logs)

## Install it

Scrapyard needs two kinds of mods in the world's list: Scrapyard itself, once, and at least one content mod made for it.
Scrapyard alone places nothing, as the buildings and vehicles come with the content mods.

- **Use the same version on the server and the players' games.** Players download it from the Workshop when they join. A
  dedicated server gets a new version when it is restarted. If a player's game keeps the old one, they leave, restart
  the game and join again. The game shows no version of a mod, so restart both if you are in doubt.
- **You can add it to a world that exists already.** The first cluster then comes as in a new world. The order of the
  mods in the list only matters if the same content mod is [there twice](#messages-about-content).
- **A dedicated server takes no local mods** (mods that lie only on your own disk). The game refuses every mod that has
  no Workshop id ("Local mods are not allowed in multiplayer"). So Scrapyard and each content mod must be in the world's
  list as items of the Workshop. In a world you play alone, a mod in the folder `%AppData%\SpaceEngineers\Mods` works
  too.
- **If changes to a world seem to have no effect,** look at `IgnoreLastSession` in `SpaceEngineers-Dedicated.cfg`.
  Unless it is `true`, a dedicated server loads the world it ran last and not the one in `LoadWorld`.
- **If a mod's scripts don't compile or load,** the game's log has `MOD_ERROR: <mod name>` or
  `MOD_CRITICAL_ERROR: <mod name>`, with the reason after it. Scrapyard can't report this itself, as none of it runs
  then. Download the mod again. If that doesn't help, report it with these lines on the Workshop page of that mod.

**Check that it works:**

1. Load the world and look into the game's log for a line such as
   `Scrapyard content: 2 mods, 12 structures, … 0 errors`. It counts the content mods that were found, without Scrapyard
   itself. If it counts none, look at the mod list of the world. If the line is missing, look for `MOD_ERROR` as
   described above.
2. As an admin, type `/sy errors` into the chat. It should answer `No errors or warnings.` If there are some, most are
   for the author of the content.
3. Go to a planet. A cluster should come [within a minute or two](#read-the-directors-status). You don't see it from
   where you stand, as it comes at least 2.5 km away. `/sy clusters` gives its distance and direction. Or type
   `/sy content` to get the ids of the themes and [place one yourself](#place-a-cluster).

## Set up the world

Four settings of the game matter. Scrapyard looks at them when the world loads and writes a warning into the log for
each one that is wrong.

| Setting of the game | Set it to | Otherwise |
| --- | --- | --- |
| Trash removal (`TrashRemovalEnabled`) | off | The game may delete grids of the clusters. With its default values it takes the small dynamic ones, such as wheelbarrows and barrels: not static, without power, under 20 blocks and more than 500 m from every player. If you need it for what the players leave behind, you can leave it on and accept that loss |
| Unsupported stations (`StationVoxelSupport`) | off | A part that is cut off a building stays hanging in the air |
| Selective physics updates (`EnableSelectivePhysicsUpdates`) | off | A dedicated server doesn't move grids far from every player. Dynamic grids settle only when somebody comes near |
| Reset ownership (`ResetOwnership`) | off | The world loses the owner of every grid while it loads, also of the clusters |

"Reset ownership" works for one load. The game then turns it off by itself, so the warning only tells you what has
happened. Clusters that are placed afterwards are not touched. Only a backup of the world brings the owners back. A
cluster that lost its owners this way stays in the list until its grids are claimed, broken apart or removed.

**While nobody is on a dedicated server** with `PauseGameWhenEmpty` on, the game stops the world, and Scrapyard stands
still with it: no cluster appears, no container is filled, and no time runs. All of it goes on when somebody joins.

## Where and when clusters appear

Clusters come by themselves around players who travel on a planet. All numbers here are the defaults, and you can change
them under `Director` in [the settings](#the-settings-file).

- **The first one is free.** After each start of the server every player gets one cluster without having to travel, as
  soon as they are on a planet. If no place was found for it, Scrapyard tries again until one has come. Leaving and
  joining again gives no second free one.
- **After that they have to travel** until they are 6 km from where they were when the last cluster came for them
  (`Director.TravelDistanceTrigger`). It counts along the ground and in a straight line, so flying in a circle brings
  nothing. Then a cluster comes with a chance of 60 % (`Director.SpawnChancePerTrigger`). If the chance says no, they
  have to go 6 km again from there. Going to another planet counts as far enough.
- **Where it comes:** mostly ahead of a player who travels, between 2.5 km and 10 km away from them
  (`Director.MinSpawnDistance` and `Director.MaxSpawnDistance`). It also keeps 2.5 km from every other player
  (`Director.MinPlayerDistance`) and 300 m from all grids (`Director.MinGridClearance`), and stays out of safe zones. To
  bring clusters closer, lower both `Director.MinSpawnDistance` and `Director.MinPlayerDistance`. If you use
  [signals](#signals), keep both above `Signals.DiscoveryRange` or lower that too. Else a cluster counts as visited as
  soon as it is there and never shows its marker.
- **How many:** no new one comes for a player with 10 clusters within 15 km (`Director.MaxClustersPerArea` and
  `Director.AreaRadius`). Players who travel together share this number, and each gets clusters until the area is full.
  **There is no limit for the whole world,** so on a server that runs for long the number of clusters grows with the
  ground the players cover. Lower the chance or raise the distance to slow that down, and [remove
  clusters](#remove-a-cluster) nobody needs.
- **Who doesn't get one:** a player who is dead, off the planet or in a safe zone. Sitting in a seat makes no
  difference.
- **After a cluster came for a player they get no new one for two minutes** (`Director.SpawnCooldownTicks`). This is for
  servers with a raised speed limit, where players soon travel far. Raise it if clusters come too fast.
- **Only the player's own body counts,** not a ship they steer from afar.
- **A player whom the game gives a new identity counts as new** and gets a free cluster again. That happens at each
  respawn in a world with permanent death. It also happens when the game removes the identity of a player who was away
  for long (`RemoveOldIdentitiesH`, off by default) and who has no block in the world.

**When no cluster comes.** For each attempt Scrapyard looks at up to 96 places around the player. On rough ground it can
happen that none of them is even enough. The next attempt comes a little over a minute later without more travel, and
with a theme drawn anew. Small themes find a place more easily, so they are more frequent on rough ground.
`/sy director` shows [how you stand](#read-the-directors-status), and `/sy diagnostics` how each player stands and why
the last attempt failed, for example because the area is full.

**How it appears.** The main grid of a cluster comes first and the others follow, mostly within a second. A building or
vehicle takes longest when it comes for the first time after a start of the server, and the first cluster can cause one
short hitch. That is normal. The containers are filled a few ticks after the last grid.

**If the server stops while a cluster is being placed,** the missing grids don't come later. If it stops in the short
time before the containers are filled, those that are left stay as the author saved them. The same holds if you load a
save that was made in such a moment. A save while the world goes on does no harm. To stop without this, switch the
director off with `/sy director off` and wait until `/sy director` shows `0 active jobs`, until each cluster placed by
command has given its [second answer](#place-a-cluster), and until no line of `/sy clusters` has `[loot due]`.

**To have no loot,** set `Loot.ContainersPerTick` to 0. From the next load of the world Scrapyard then puts nothing into
the containers of new clusters. What the author saved in them stays there.

### Trees at a cluster

A dynamic grid that comes down on a tree is thrown and loses blocks. So Scrapyard clears the trees where the grids of a
cluster stand, up to 2.5 m beside them. `Spawn.ClearTrees` turns that off.

- They stay gone, also after a save. Turning the setting off doesn't bring them back.
- Only trees go. Bushes, wild crops and boulders stay.
- A building without a dynamic grid near it can keep a tree inside, as trees are cleared only where the server has
  loaded the ground. You can only cut it down.
- **A player who is close by when a cluster appears may still see a cleared tree** and walk through it. It is gone after
  they join again. This happens mostly with clusters placed by command.

### Before you delete a planet

1. Switch the director off with `/sy director off`. A cluster that is being placed while the planet goes can end up in
   the middle of the world.
2. Wait until `/sy director` shows `0 active jobs`, and until each cluster that somebody placed by command has given its
   [second answer](#place-a-cluster).
3. Remove the clusters on this planet if you don't want to keep them. They stay in the world and in the list without the
   planet.
4. Delete the planet and turn the director on again with `/sy director on`.

## How long clusters stay

A cluster stays until players have taken it apart or taken it over. Scrapyard never removes one. It only keeps a list of
which grids belong to it. When none of them counts any more, the cluster has *ended*: it leaves the list, its
[signal](#signals) goes, and the grids that are left stay in the world.

Each subgrid is on that list by itself, so all that follows holds for each one alone.

**A grid counts no more as long as a player owns one block of it,** also while that player is offline. If that block is
ground off while the cluster still lives, the grid counts again, as long as another block of it has an owner. It also
counts again when the game has given that player a new identity, as the block then belongs to nobody who plays. That can
take until the next load of the world.

**A grid counts no more for good:**

- when its last block with an owner is gone. A block with a terminal loses its owner already when it is ground down
  below its hacking line, or badly damaged. Welding it back gives it to the welder and doesn't bring the cluster back;
- when it breaks in two, even if only a small part comes off. Neither part counts then.

**Special cases:**

- A pasted copy of a grid belongs to no cluster.
- Grids that nobody can own, such as fences and stretches of road, count only in a cluster that has nothing else. Such a
  cluster can't be claimed. It ends when its grids are removed or cut apart.
- To get rid of a cluster yourself see [Remove a cluster](#remove-a-cluster).

**The place of an ended cluster is remembered for ten minutes** (`Tracking.EndedClusterMemoryTicks`). For that time no
new cluster comes to the same place, and the old one still counts toward the limit of the area. The time runs only while
the world runs, and at half simulation speed it takes twice as long.

## Signals

A signal is a marker on the HUD that leads players to a cluster nobody has visited yet. Signals are off by default.
`/sy settings Signals.Enabled true` turns them on, `false` turns them off. Both count at once, are saved and hold after
a restart. Nobody has to join again. As a marker shows for only a few seconds at a time, it can take a quarter of a
minute until you see the first one.

**What a player sees.** Every such cluster within 8 km (`Signals.VisibleRange`) shows a marker for 3 seconds in every
15: a coloured dot, the distance below it, and the name above it when the player looks near it. A cluster outside the
picture shows as an arrow at the edge of the screen, with the distance only. The markers are no GPS entries.

- They show with the full and the light HUD, and not with the hidden one (Tab). They stay behind the terminal and the
  Esc menu.
- The distance counts from the camera in use. With the camera of a ship steered from afar a marker can show that is more
  than 8 km from the character.
- A dead player sees none. They come back after the respawn.
- A cluster has none if its author turned the signal off, and neither has a structure that was placed alone.

**What removes a marker.** When a player comes within 2 km of the edge of the cluster (`Signals.DiscoveryRange`), it
counts as visited. The marker is then gone for everybody and for good, also after a restart. So be careful with [a
larger range](#change-settings-in-chat).

- It counts for a player who stands still, sits in a cockpit or is in a safe zone. **It also counts while signals are
  off,** so such a cluster shows no marker when they are turned on later.
- A ship steered from afar doesn't count, and neither does an admin's spectator camera.
- The players are checked every 2 seconds. Whoever flies through the range in between isn't noticed.
- The marker also goes when the cluster ends.
- **A cluster that you place near yourself shows no marker,** as it counts as visited at once. To see one, make a GPS
  entry where you stand, go at least 3 km away from it, and place a theme there [with `at`](#place-a-cluster). No other
  player may be near it. Then look at it from within 8 km.
- A marker that is missing can also mean that the cluster is too far away or gone. `/sy clusters` lists those that are
  there.

**A signal that stays after the visit** can be a beacon that belongs to the cluster. The game shows it, with a text of
its own, as long as the beacon works. Switch the beacon off or grind it down.

**Markers beside their place.** If a player set the game's option "UI scale" below 100 %, the markers stand closer to
the middle of the screen than they should: at 70 % by 30 % of their distance from the middle. Straight ahead they are
right. A mod can't correct this. Setting the option to 100 % does.

**No markers at all,** though signals are on:

- The player's game may have another version of Scrapyard than the server. The log of the player's own game then has
  `incompatible signal protocol from server`, or that of the server `incompatible signal protocol from client`. [Update
  the mod](#install-it) on both and join again.
- The log of the server says `signal set exceeds 64 messages`: there are thousands of clusters around the player that
  nobody has visited. Lower `Signals.VisibleRange`, or remove some of them.

## Factions and block limits

**The faction that owns the clusters** comes with the content mod, and the game creates it when the world loads. If it
is missing, has no founder, or has a player as its founder, the themes of this faction are disabled with an error in the
log, and nothing of them is placed. The error names the tag of the faction. With the creative tools of the admin screen
on, you find it by this tag in the list of factions in the terminal, with its members.

- **Missing:** a world with a limit on factions (`MaxFactionsCount`) that already has that many factions which players
  can join gets no further one, and the game says nothing about it. Raise the limit or remove a faction, and load the
  world again.
- **No founder:** never use "Remove owner" in the admin screen's list on a grid of a cluster. The game then deletes the
  other grids of this faction in the list too, and the faction's founder with them. Clusters that come afterwards belong
  to nobody, and there may be no error that says so. Load a backup of the world from before.
- **A player as its founder:** a faction of players has the same tag, or a player joined the faction and became its
  founder when the old one was removed. Give the faction of the players another tag. If it is the faction of the mod
  that a player took over, kick all its members in the terminal, which an admin can do. With the last one the game
  removes the faction. Then load the world again, and the game creates the faction of the mod anew.

**Block limits.** The blocks of a cluster have an owner but no builder.

- They count against nobody's limits, and not against the budget that all NPCs of the world share (`PiratePCU`). So
  clusters don't stop the game's own cargo ships and encounters. A player who takes over a wreck gets nothing added
  either.
- The PCU figure that the game shows for a damaged or repaired wreck can be wrong until the world is loaded again.
  Nobody is charged by it.
- A projector on a wreck projects without the check of block limits, also for a player who has taken it over. If that
  matters to you, grind the projector down or remove it before a player gets it, and ask the author of the content to
  leave projectors out.

## The settings file

Scrapyard keeps its settings for a world in the file `ScrapyardSettings.xml`. It writes the file when the world is
loaded for the first time. Every setting stands in it as an example inside a comment, with a description, its default
and the values it accepts. While it is a comment, the default counts.

**Where it is.** For a world called `My World`:

```text
Dedicated server   <folder of the server's data>\Saves\My World\Storage\<number>.sbm_Scrapyard\ScrapyardSettings.xml
On your own PC     %AppData%\SpaceEngineers\Saves\<your Steam id>\My World\Storage\<number>.sbm_Scrapyard\ScrapyardSettings.xml
```

- The folder of the server's data is the one that has `SpaceEngineers-Dedicated.cfg` in it.
- `<number>` is the number of Scrapyard's Workshop item, the one at the end of the address of its Workshop page. For a
  local copy of the mod the folder is `ScrapyardCore_Scrapyard`.
- **`My World` is the name of the world as the game shows it,** with `-` in place of `:`. If the world itself is saved
  in a folder with another name, the settings are not in that one.

**To change it by hand:**

1. Stop the world. A change that is made while the world runs counts only at the next load, and until then it blocks
   changes in chat.
2. Take the example out of its comment and change the value. For example, `<Enabled>true</Enabled>` inside `<Signals>`
   turns the markers of the clusters on.
3. Save the file as UTF-8, with at most 64 KiB, and start the world.
4. Look for `Scrapyard: settings:` in the game's log. It says whether the file was read, and after `world overrides=`
   how many settings come from it. A setting that is written with its default counts too.

**What it accepts:**

- A switch is `true` or `false`, in lower case only.
- A whole number has digits only, without a sign.
- A decimal number may have a point, with digits on both sides, and an exponent such as `1e3`. It has no sign in front
  and no separators. A number so small that it would become 0 is refused.
- Spaces and line breaks around a value don't matter.
- A value is plain text. An attribute, a comment, another element or anything with `&…;` inside a setting makes that
  setting invalid.
- The names of groups and settings must be written exactly as in the file, with the same capitals. In chat the capitals
  don't matter.
- Keep `Version="1"` in the first element, and give it no other attribute.
- Don't write `<!DOCTYPE` anywhere, not even in a comment. The whole file would count as unreadable.

**What happens with a mistake.** A setting that can't be used falls back to its default, and the others stay valid. If a
setting or a group is there twice, neither copy counts. Two pairs fall back together: `Director.MinSpawnDistance` with
`Director.MaxSpawnDistance`, and `Signals.IntervalSeconds` with `Signals.VisibleSeconds`. The minimum can't be larger
than the maximum, and the markers can't show longer than the interval. If the file can't be read as a whole, all
settings have their defaults. Each of these mistakes also blocks all changes in chat. The log and `/sy errors` name
them. Stop the world, correct the file and load the world again. A warning about an unusual value blocks nothing. If
another program holds the file, it can't be read either, though nothing is wrong with it. Close that program and load
the world again.

**Back it up yourself.** "Save As" and the game's own backups leave the file out. After you restore a backup of a world,
the settings are still the ones from now.

**Take it to another world.** Copy the file unchanged into the folder of the other world while that world is stopped.
After a world has got another name, or after a change between a local copy of the mod and the Workshop, Scrapyard starts
with a new file. Copy the old one over in the same way. Two worlds with the same name share one file. Give them
different names if each should have its own settings.

**After an update of the mod** an old file still shows the old descriptions and the old defaults, and lacks new
settings. A setting that is a comment uses the new default all the same. If you change a setting in chat whose default
has changed since, a second block with the new text is added. The old one stays as a comment and does no harm. To see a
fresh file, copy yours, stop the world, remove the file and load the world. Then put your values back in chat, or stop
the world again and do it in the file.

## Change settings in chat

A setting has a full name of group and name, such as `Director.Enabled`. `/sy settings <key>` shows its value, what it
does and what it accepts. With a value behind the key it is saved, and `/sy settings reset <key>` takes it out of the
file again, so that the default counts. The file keeps all your other values and comments.

**When a change counts.** The reply says it. Most settings are saved at once and count from the next load of the world.
The reply then ends with the value that is still running, such as `saved for next world load (active 500)`. These are
different:

- `Director.Enabled`, `Signals.Enabled` and `Logging.Debug` count at once.
- The two ranges and the two durations under `Signals` count within about 2 seconds.

**A larger `Signals.DiscoveryRange` can't be undone.** Every cluster that has a player within the new range counts as
visited from then on, also while signals are off, and never shows its marker again. Raise it only if you want that. The
only way back is a backup of the world from before: stop the world, set the range back in the settings file, as a backup
doesn't have it, restore the backup and start.

**How to read a setting.** The value that is running stands first. The brackets say where it comes from:

| Shown | Meaning |
| --- | --- |
| `true (world)` | It is set in the file of this world. Also shown when it is the same as the default |
| `false (default)` | It is not set in the file |
| `60 ticks (default, invalid override)` | The file has a value that can't be used, so the default runs. Correct the file while the world is stopped |
| `60 ticks (default, pending 120 from world)` | 60 is running. 120 is saved and comes with the next load of the world |
| `60 ticks (default, pending source world)` | The value stays the same. Only the place it comes from changes with the next load |
| `false (temporary, saved true from world)` | The director was switched by a command until the next restart. Then the saved value counts again |
| `true (temporary, matches world)` | Switched by a command, and the same as what is saved |
| `true (saved false from world)`, as a warning | The switch was saved, but Scrapyard could not follow. Repeat the command |
| `unavailable this session (saved true …)` | This part of Scrapyard did not start. The saved value counts from the next load. The log says why it did not start |

**When a change is refused,** nothing is saved. The most frequent replies:

| Reply | What to do |
| --- | --- |
| `<key> conflicts with <other key> (<value>).` | The two belong together. Change the other one first |
| `Settings file changed. …` | Somebody changed the file while the world ran. Load the world again to use that file, or put the earlier file back and repeat the command |
| `Settings file missing. …` | Put the earlier file back and repeat the command. Without a copy, load the world again, which writes a new file with the defaults |
| `Fix settings XML while stopped and reload the world.` | The file has a mistake. `/sy errors` names it |
| `Keep one example for <key> while stopped and reload.` | The comment with the example of this setting stands twice in the file, word for word. Stop the world and delete one of the two |
| `Settings would exceed 64 KiB. …` | Stop the world and shorten the file, for example by comments you don't need |
| `Settings write failed. Original unchanged.` or `… Backup restored.` | Your settings are as before. Check the free space on the disk and the rights on the folder, then repeat the command |
| `Backup unverified. …` | The same, but `ScrapyardSettings.xml.bak` may now be incomplete. Don't use that file as a backup |
| `Settings writes blocked. …` | See [Repair the settings](#repair-the-settings) |

## Repair the settings

While a change in chat is saved, there are three files: `ScrapyardSettings.xml`, `ScrapyardSettings.xml.bak` with the
settings from before, and `ScrapyardSettings.xml.pending` with the new ones. `.pending` is removed when the new file is
checked. If it is still there, a save was interrupted, for example by a crash.

**In most cases you have nothing to do.** At the next load Scrapyard uses `ScrapyardSettings.xml` if it is complete, and
restores the settings from before if the file was clearly cut off in the middle of a save.

**If changes are still blocked:**

1. Stop the world.
2. Copy those of the three files that are there to another place.
3. Correct `ScrapyardSettings.xml`, or replace it by a file you know to be good. Look into `.bak` before you use it, as
   it can be incomplete too.
4. Remove `ScrapyardSettings.xml.pending`.
5. Start the world.

**To start with a fresh file,** remove `ScrapyardSettings.xml` and `ScrapyardSettings.xml.pending` while the world is
stopped. All settings are back at their defaults then.

**Lines in the log about this.** `settings: restored verified backup` means that the settings from before the change
were put back, so make the change again. `settings: cleared stale pending file` means that your settings file was fine
and only the leftover was removed.

If the server can't remove `ScrapyardSettings.xml.pending`, changes in chat stay blocked. Remove it by hand while the
world is stopped.

## Settings worth knowing

The settings file describes each setting. For some it helps to know what they cost or change.

- **`Director.MaxCandidatesPerJob` (96)** is how many places are looked at for a cluster. Raise it, for example to 200,
  if clusters often find [no place](#messages-about-the-search-for-a-place). The search then takes longer but is no
  heavier for the server. Until it ends no other cluster is started.
- **`Director.PlansPerJob` (4)** is how many good places are compared when some grids of a cluster find no room. Raise
  it to 8 if grids of long lines, such as the wagons of a train, are often missing. With 1 the first good place is
  taken, which saves some work and leaves more gaps.
- **`Spawn.StaticBurial` (0.5 m)** is how deep buildings are sunk at least under the lowest ground below them. A higher
  value hides more of a building, and the ground can then come up through its floor. Keep it well below 2.5 m, the
  height of one large block.
- **`Spawn.PieceTimeoutTicks` (600)** is how long a grid may take to appear. Raise it on a slow server if the log often
  says `gave up on the spawn of …`, or `it was not created in time`. The second one comes only [with debug on](#logs).

## Commands

You type commands into the game's chat. All of them start with `/sy`. `/sy help` or `/sy` alone lists them with all
their words. A command and its answer are private: nobody else sees them in the chat. Only an admin can use them.

| Command | What it is for |
| --- | --- |
| `/sy content` | Lists the content mods, with the ids of all themes and structures |
| `/sy theme`, `/sy structure` | [Place a cluster](#place-a-cluster) |
| `/sy clusters`, `/sy repeat` | [List the clusters](#list-and-repeat-clusters) near you, or place one of them again |
| `/sy director` | [See how you stand](#read-the-directors-status), or switch the director on and off |
| `/sy settings` | [Read and change the settings](#change-settings-in-chat) |
| `/sy errors` | Lists what is wrong with the content and the settings |
| `/sy diagnostics` | A report on the running server, with all players and themes |
| `/sy debug` | [More detail in the log](#logs) |
| `/sy show`, `/sy measure`, `/sy ground`, `/sy loot`, `/sy tool` | Only for [authors of content](Content-XML.md#try-your-content) |

- Others get one refusal, and after that no answer in the same session of the server, also when they join again.
- Whoever is made an admin can use the commands at once.
- `the Scrapyard engine is not running in this session; the server's log says why` means that Scrapyard failed to start.
  Look for `Scrapyard: error:` in the log of the server. If the reason is a missing file or a script that didn't load,
  download the mod again. If it is about the settings, [repair them](#repair-the-settings). Anything else is a fault in
  Scrapyard: report it on its Workshop page, with these lines.

**Errors and warnings.** An answer that starts with `ERROR` means that the command failed. `WARNING` means that it
worked, but that something needs your attention. In both cases a red or yellow line in the lower half of the screen
points to the chat for 3 seconds. It doesn't show while you have hidden the HUD (Tab). The answer in chat is there all
the same.

**Ids.** You name a theme or a structure by its id. `/sy content` puts a list of them into your clipboard. Paste it into
an editor. Each line begins with the id of the mod, a `/` and the id of the item, such as `ScrapyardExample/Farm`.

- The part behind the `/` is enough, unless two mods have the same: `/sy theme Farm` or
  `/sy theme ScrapyardExample/Farm`.
- Capitals matter.
- Put an id with spaces in double quotes, `/sy structure "My Hangar"`, and with the mod
  `/sy structure "MyMod/My Hangar"`. Do the same with an id that is a word of the commands, such as `here`, `seed` or
  `at`.

An id that has both a space and a double quote in it, or begins with a double quote, can't be typed. Only the author of
the mod can change that.

If no theme or structure has the id, the answer lists up to ten that are there. If it was left out because of a mistake
in the content, the answer says which.

**Long answers.** An answer that is too long for one message comes in several. If a single line is still too long, it
ends in `…`. A command that gets no answer at all may be too long itself. That only happens with about 2000 letters.

**The time in front of an answer** is a setting of the game for all chat. `/timestamp off` and `/timestamp on` change
it, for you only.

## Place a cluster

```text
/sy theme <id> [seed <number>] [here | at <place>]
/sy structure <id> [seed <number>] [here | at <place>]
```

`/sy theme` places a whole cluster, `/sy structure` a single structure with what belongs to it. What stands in square
brackets can be left out.

- **`here`** is ahead of you, in the direction your character or your seat faces, so far that its main grid stays 10 m
  away from you. It is the same as naming no place.
- **`at <place>`** is a place on a planet, see below.
- **`seed <number>`** repeats the choices made by chance, such as which shed comes and where. Without it they are new
  each time.

**A command looks only at the ground.** Unlike the director it doesn't keep away from players, bases or safe zones, and
grids that come up inside something can damage it. Other grids of a theme can also land around you. So choose a place
with a few hundred metres of free ground.

- From the cockpit of a large ship "ahead" counts from the cockpit, so the main grid can come inside the ship. Give a
  place instead, or get out first.
- The camera of a spectator doesn't count, only the character or the seat does.

**A place** follows the word `at`. It is three numbers, `at <x> <y> <z>`, or a GPS entry as the game copies it: press
the copy button in the GPS screen and paste it behind `at`.

```text
/sy theme Farm at GPS:My old base:-45123.5:14700.25:-2160.125:#FF75C9F1:
```

- The name of the entry can have spaces and up to 32 characters. The colour at the end isn't needed.
- Leave a space behind the entry before you write on. Whatever is glued to it is ignored.
- The place must be on a planet, at most 1000 m over its highest ground. Its height doesn't matter otherwise, as the
  grids are set on the ground.

**The answers.** The first one comes at once and has everything that is needed to place the same cluster again: the id,
the seed and the place with all its digits. Keep it if you want to do that later. The second one comes when the cluster
stands:

| Answer | Meaning |
| --- | --- |
| `Cluster #7 spawned (16 grids)` | All grids that found room are there. 7 is the id of the cluster |
| `Cluster #7 spawned (15 of 16 grids)`, as a warning | The game didn't create one of them, though it had room. The next line has the first reason. Try again, and see [the messages about grids](#messages-about-grids) if it happens often |
| `3 left out` | Three grids found no room on this ground. The answer is a warning then. Try another place or another seed |
| `Spawned 0 of 16 grids`, as an error | Nothing was placed. The next line has the reason |
| `not placed: …` | This place doesn't suit the cluster, for the reason given. Try another place |

**When `/sy structure` is refused** and the answer says that no owner is named, the mod of the structure names no
faction for grids that are placed alone. Place a theme that uses the structure. If the faction isn't in the world, see
[Factions and block limits](#factions-and-block-limits).

**The same seed, theme and place give the same cluster** as long as the content mods and the ground are the same. The
place must have all its digits. A GPS entry rounds them, and a grid that only just had room can then stand elsewhere or
be missing. Its loot is drawn anew each time.

## List and repeat clusters

`/sy clusters` lists the clusters around you, the nearest first and at most ten. Without `within <metres>` it looks
10,000 m far. `/sy clusters within 200000` looks over a whole planet, but still shows the ten nearest only. To see
further ones, go nearer to them and ask again. A line looks like this:

```text
#3: Farm (ScrapyardExample), seed 110, 19 grids with subgrids, 12 counting, 523 m NE
```

- **`#3`** is the id of the cluster, for `/sy repeat`.
- **`19 grids with subgrids`** counts every subgrid too, as players claim each one by itself. So it can be more than the
  number that `/sy theme` gave for the same cluster.
- **`counting`** is how many of them still keep the cluster alive. One that a player has claimed doesn't count any more.
  When none counts, the cluster has ended and leaves the list.
- **`523 m NE`** is the straight distance to its centre and the direction along the ground. The directions are those of
  the mod HUD Compass from the Workshop, as the game itself has no compass. Without it, go some way in one direction and
  ask again. If the distance falls, you are on the right way.
- **`[loot due]`** means that its containers are not filled yet. That usually takes a few ticks.
- **`spawning`** means that its grids are still being built.

The first line of the answer counts the live clusters in this distance, and the ended ones whose place is still
remembered. If you have no place in the world, for example while you are dead, you get the ten oldest without distances.
A line `… omitted (invalid centre)` names clusters whose data in the save is damaged. They can't be listed or repeated.
Nothing needs doing about them.

**Repeat a cluster.** `/sy repeat <cluster id>` places the same cluster again, with the same seed. Without a place it
goes to the place of the old one, and into it if the old one still stands. So add [`here` or `at` with a
place](#place-a-cluster) to get a second one. The loot is drawn anew.

**Place an ended cluster again.** `/sy repeat` knows only clusters from the list. For an ended one use `/sy theme` or
`/sy structure` with the id, the seed and the place:

```text
/sy theme Farm seed 110 at <x> <y> <z>
/sy structure "<id>" seed 110 at <x> <y> <z>
```

If you placed it with a command, all of that is in the first answer you got. Otherwise it is in the [world log](#logs),
but only if `/sy debug on` was set before the cluster came. Turning it on later helps for new clusters only.

## Remove a cluster

There is no command for it. Remove its grids yourself:

1. Find it with `/sy clusters` and go there. If you placed it by command, the place is in the first answer you got.
2. Turn on the creative tools on the admin screen (Alt + F10).
3. Aim at one grid after the other and press Ctrl + X, which cuts it out of the world. The grids of a cluster have the
   faction of the content mod as their owner. Fences and other parts without a terminal have no owner.
4. Ask `/sy clusters` again. The line of the cluster shows how many of its grids still count. When the last one that
   counts is gone, the cluster leaves the list. To go through a whole planet, take `/sy clusters within 200000`, remove
   the nearest, and ask again from there until none is left.

You can also delete grids in the list on the admin screen. It shows the names that the grids got in the prefabs, which
often aren't the ids of the structures, and one click also removes what is connected to the grid. Don't use "Remove
owner" there, see [Factions and block limits](#factions-and-block-limits).

## Read the director's status

`/sy director` says whether the director is on and how you stand with it. `/sy diagnostics` has the same for all
players, and how often the director has placed and tried each theme since the start. `/sy director off` and
`/sy director on` switch it until the next restart. To keep it switched, use `/sy settings Director.Enabled false`. That
also counts at once.

```text
Director on, 0 active jobs
You: 4210/6000 m, cooldown 87 s
```

- **`0 active jobs`** means that no cluster is being placed by the director at the moment.
- **`4210/6000 m`** is how far you are, along the ground, from where you were when the last cluster came for you or the
  chance last said no. It is not the way you went, so it falls when you turn back. If it starts again from 0 and no
  cluster came, the chance said no.
- **`new to the director`** or **`no travel point`**, with **`first attempt free`**, stands there until your first
  cluster came. That one needs no travel and no chance roll. **`travel point on another planet`** counts as far enough.
- **`looking for a place`** is about your next cluster. **`spawning`** means that its grids are being built. Both often
  take less than a second.
- **`cooldown 87 s`** is the pause after a cluster of yours. **`retry not before 42 s`** is the pause after a failed
  attempt. Both give the earliest time, not the time a cluster comes. The director looks at each player only every 15
  seconds.
- **`attempt open`** together with a retry is normal. No place was found on this ground, and the director tries again
  without more travel and without a new chance roll.
- **`waiting for a placement slot`** means that a cluster for somebody else is being placed. Yours comes afterwards.
- **`in a safe zone`**, **`not on a planet`** and **`dead`** say why no cluster comes at the moment.
- **`last: …`** stands only in `/sy diagnostics` and says how the last attempt ended. It can be older than the rest of
  the line.

All of these numbers can be changed under `Director` in the settings. The ones here are the defaults.

**What to expect.** With the director on, a player on a planet gets a first result within about half a minute after the
start: a cluster, or an open attempt with a retry. If the area is full already, for example after a restart, nothing
comes until there is room. What comes after that is under [Where and when clusters
appear](#where-and-when-clusters-appear).

**`last: the area is full (12 of 10)`** in `/sy diagnostics` counts live clusters and also those that ended a short time
ago, whoever placed them. So it can show in a place where hardly any cluster is left. The first line of
`/sy clusters within 15000` tells both numbers. An ended one counts for ten minutes, so wait if most of them have ended.
If they are live, travel on, or remove some, which then also count for ten minutes more. Or raise
`Director.MaxClustersPerArea`, which counts from the next load.

**After `off`** a cluster whose grids are already being built is finished. One that is still looking for a place is
given up. The pauses run on. **After `on`** nothing comes at once. Each player's turn comes within 15 seconds.

`the director is not running in this session` means that it failed to start. The log of the server [says
why](#commands).

## Reports in the clipboard

Some commands put a longer text into your clipboard instead of the chat, such as `/sy diagnostics`, `/sy errors`,
`/sy content`, `/sy show` and `/sy settings` without a key. When the line `Sent to clipboard. Paste to verify.` shows on
the screen, paste the text into an editor. The game doesn't tell whether the copy worked, so look whether it is the new
text.

- **A new copy command replaces one that is still on its way.** So does a mistake in a command.
- **After an error or `Report timed out`** repeat the command.
- **`Reports busy`** means that the server has other reports to do. Repeat the command a little later.
- **`Reports unavailable. Retry once connected.`** can come right after joining. Wait a few seconds. If it stays,
  Scrapyard failed to start. The log of the server [says why](#commands).
- **`/sy errors` with nothing to list** says `No errors or warnings.` in the chat and copies nothing.
- **`Report exceeds 240 KiB`** means that you get nothing of it. Of the settings, ask for one group with
  `/sy settings <group>`, such as `/sy settings Director`. The errors and warnings are also in the log of the server,
  from the start of the world. The ids of a mod's content are in its files. If `/sy diagnostics` is too long, only
  `/sy director` is left, which shows how you stand yourself.

**Before you post a report in public:** `/sy diagnostics` has the names of the players, and for those who are offline
the number of their identity in this world. Take the names out if your players don't want them there. No report has
Steam ids. A value that looks like a path on a disk or a web address shows as `[path withheld]`. The log of the server
has the full text.

**`Errors found. /sy errors for details, /sy content for mods.`** shows when an admin joins a world whose content or
settings had errors at the load. Mere warnings don't cause it. `/sy errors` lists each one with its mod, its file and
what to do.

For content and for measuring your own builds see the guide for authors: [Inspect a loaded
world](Content-XML.md#inspect-a-loaded-world), [the SY Authoring Tool](Content-XML.md#use-the-sy-authoring-tool), [loot
rules](Content-XML.md#check-loot-rules) and [the ground under a grid](Content-XML.md#preview-a-groundoffset).

## Who can use the SY Authoring Tool

The tool is for authors who measure builds for their content. You don't need it to run a world. How to use it is in the
[guide for authors](Content-XML.md#use-the-sy-authoring-tool).

- **Only admins find it** in the game's item menu (G). After you gave somebody admin rights or took them away, they have
  to close the menu and open it again. Just after joining, it can take a moment to appear.
- **Without admin rights it does nothing.** Somebody can still hold one, from before or because an admin handed it over.
  The server checks the rights at every use. Whoever loses them also loses what they had selected.
- `/sy tool` puts one into your inventory. You need a living character with room in the inventory, and you don't get a
  second one. It can't be crafted.
- **A missing icon or a pale model** means that files of Scrapyard are missing or old. Download the mod again and
  restart the game, as it loads such files only once.
- **It costs the server** nothing while nobody uses it, and too little to notice when somebody does.

## Logs

Scrapyard writes into two logs on the server. Only a few lines about signals can also be in the log of a player's own
game.

- **The game's log** gets the start, the commands that place a cluster or change something, and all warnings and errors.
  To find its lines, search for `Scrapyard`.
- **The world log** gets the same, and more detail when debug is on. It is in the folder of the settings file. A number
  stands in front of each line there, the count of ticks since the world was loaded. To get the time of day, look for
  the same line in the game's log, which has the time, and count 60 ticks for a second from there.

**The two files of the world log,** `Scrapyard-A.log` and `Scrapyard-B.log`, take turns, one for each load of the world.
The older one is overwritten. So a log is gone after two more loads. Copy it before if you need it. The game's backups
of the world leave them out. `/sy diagnostics` names the file in use, how full it is and how many lines were left out.

**`/sy debug on`** writes the details of each placement: the player, the theme, the seed, the place, why other places
were rejected, and how it ended. It counts at once, is saved and stays on after a restart until `/sy debug off`. It is
off by default. Turn it on before the thing you want to look into, as it doesn't work backwards.

**When the world log has a problem,** the clusters are not affected, and the game's log still gets the warnings and
errors. One of these lines then stands in the game's log and in `/sy diagnostics`:

| Message | Meaning | What to do |
| --- | --- | --- |
| `World log limited to errors` | The file is nearly at its limit of 4 MiB. Only errors still go in, commands and warnings only into the game's log | Load the world again for the next file. Turn debug off if you don't need it |
| `World log full` | Nothing more goes in | The same |
| `World log unavailable` | The two files can't be read or written, or both are damaged, so Scrapyard overwrites neither | Stop the world, move both files to another place and start again. Check the rights on the folder if it comes back |

### Messages about content

When a world starts, the log gets one line for each error and warning in the content of the mods, and one line that sums
up, such as `Scrapyard content: 2 mods, 12 structures, … 0 errors, 1 warning, 0 disabled`. *Disabled* counts definitions
that are not used because of an error. `… left out` at the end counts mods whose content is not used at all. If a theme
names a faction that is missing or can't own grids, the line comes a second time a little later. Only the second one is
valid then. `/sy errors` has the same errors and warnings for reading in the game. Most of them are for the author of
the content.

**`this mod has the same manifest Id as the mod '…', which is loaded before it`:** the id that a content mod gives
itself stands in two mods. Only the first of the two in the world's mod list is used. Often the same mod is there twice,
as a local copy and from the Workshop. Take one of them out. If they are different mods, one of the authors has to
change the id.

### Messages about grids

`… not spawned: …` and the reasons in it come only with debug on, in the world log. For a cluster placed by command the
first reason is also in the answer. The other messages always come.

| Message | What it means | What to do |
| --- | --- | --- |
| `… not spawned: …` | A grid of a cluster is missing, with what would have stood on it. The rest of the cluster stands | Read the reason behind it. If it is `it was not created in time`, see the next row. Any other is about the grid itself: tell the author of the content |
| `it was not created in time` | The grid was not in the world within `Spawn.PieceTimeoutTicks` | Nothing, if it is rare. If it comes often, the server is overloaded. Raise the setting |
| `gave up on the spawn of …` | The same as in the row above, and the game was still busy creating the grid. It is removed as soon as it comes | As above. If grids go on missing afterwards, restart the server |
| `… placeholder prefabs are missing (…)`, at the start | Files of the Scrapyard mod are missing | Download the mod again |
| `let go of … though no ground was found under all of it` | The ground under a dynamic grid was not there after a second. It may sink in or fall | Nothing. Only that grid is affected |
| `clearing trees for cluster … failed and is given up` | The trees at this cluster stay | Nothing. Only that cluster is affected |

### Messages about the search for a place

In the log they come only with debug on. The first also stands behind `last:` in `/sy diagnostics`.

- `no site in 96 candidates: players 2, clusters 0, grids 5, safezones 0, the ground 89`: no place was good. Each number
  is how many places were refused for that reason. A single line like this is normal. If a theme never finds a place,
  look at the highest number:
  - `the ground`: the terrain is too rough for that theme. Raise `Director.MaxCandidatesPerJob`. If that doesn't help,
    the theme needs flatter land than there is, and only its author can change that.
  - `players` or `grids`: many players or much building around the player. It gets better when they travel on. Else
    lower `Director.MinPlayerDistance` or `Director.MinGridClearance`.
  - `clusters`: the ground around is full of clusters. [Remove some](#remove-a-cluster), whose places are free again
    after ten minutes, or let the player travel on.
  - `safezones`: large safe zones lie around the player. Nothing helps but to travel on.
- `earlier rejections: …, the ground 5, less complete 2`: a place was found, so nothing needs doing. Before it, 5 places
  failed for the ground, and 2 had room for no more grids than the one that was built.

### Messages about loot

With debug on, each cluster gets a line when its containers are done:

`Scrapyard: loot: cluster 12: 5 filled, 1 left, 2 datapads`

- **filled:** containers that were chosen and got something.
- **left:** containers that were chosen and got nothing. They were already full or stocked, are gone, were claimed by a
  player, have a container type that can't be used, failed, or were not reached before the cluster ended. One that
  failed can still have some items.
- Containers that were not chosen are in no number. If none was chosen, there is no line.
- **`, 1 datapads left out`**: a datapad was drawn, but mostly its container got nothing. It isn't put into another one.
- **`, ended before its loot was done`**: the cluster was removed or claimed first.

Errors about loot are in the log without debug too. `no usable container type '<name>'` comes once for each cluster and
name. A mod with this container type is missing, or the type has no items. Look at the required items on the Workshop
page of the content mod and add what is missing, or tell its author. An error that names one block concerns only that
block. The others are still filled.

### The list of clusters can't be read

`Scrapyard: error:` with `the saved cluster table can't be read` means that the list of the clusters in the save is
damaged. The world loads, but Scrapyard starts with an empty list and places no clusters by itself in this session. The
grids of the old clusters stay in the world and Scrapyard no longer knows them: they show no signal and count toward no
limit.

- **To get the list back,** load a backup of the world, which has its own list.
- **To go on without it,** save and load the world again. New clusters come as before. Remove or keep the old grids as
  you like.
