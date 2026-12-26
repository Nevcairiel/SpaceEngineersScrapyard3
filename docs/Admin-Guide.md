# Running a world with Scrapyard

This guide is for whoever runs a world with Scrapyard: how to set up the world, change the settings, use the commands
and read the logs.

Some words come up again and again:

- **The server** is the machine that runs the world: a dedicated server, or the game of the player who hosts it. In a
  world that you play alone it is your own game.
- **An admin** is a player whose rank in the game is Admin or Owner. If you play alone or host the world, you are the
  Owner.
- **A cluster** is one place that Scrapyard has put on a planet, with all its buildings and vehicles. **A piece** is one
  building or vehicle of it.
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
- [Read the director's status](#read-the-directors-status)
- [Reports in the clipboard](#reports-in-the-clipboard)
- [Use the SY Authoring Tool](#use-the-sy-authoring-tool)
- [Logs](#logs)

## Install it

Scrapyard needs two kinds of mods in the world's list: Scrapyard itself, once, and at least one content mod made for it.
Scrapyard alone places nothing, as the buildings and vehicles come with the content mods.

- **Use the same version on the server and the players' games.** They download it from the Workshop when they join.
- **A dedicated server takes no local mods.** The game refuses every mod that has no Workshop id ("Local mods are not
  allowed in multiplayer"). So Scrapyard and each content mod must be in the world's list as items of the Workshop. In a
  world you play alone, a mod in the folder `%AppData%\SpaceEngineers\Mods` works too.
- **If changes to a world seem to have no effect,** look at `IgnoreLastSession` in `SpaceEngineers-Dedicated.cfg`.
  Unless it is `true`, a dedicated server loads the world it ran last and not the one in `LoadWorld`.
- **If a mod's scripts don't compile or load,** the game's log has `MOD_ERROR: <mod name>` or
  `MOD_CRITICAL_ERROR: <mod name>`, with the reason after it. Scrapyard can't report this itself, as none of it runs
  then. Download the mod again. If that doesn't help, report it with these lines.

## Set up the world

Four settings of the game matter. Scrapyard looks at them when the world loads and writes a warning into the log for
each one that is wrong.

| Setting of the game | Set it to | Otherwise |
| --- | --- | --- |
| Trash removal (`TrashRemovalEnabled`) | off | The game may delete pieces of the clusters. With its default values it takes the small loose ones, such as wheelbarrows and barrels: not static, without power, under 20 blocks and more than 500 m from every player |
| Unsupported stations (`StationVoxelSupport`) | off | A part that is cut off a building stays hanging in the air |
| Selective physics updates (`EnableSelectivePhysicsUpdates`) | off | A dedicated server doesn't move grids far from every player. Loose pieces settle only when somebody comes near |
| Reset ownership (`ResetOwnership`) | off | The world loses the owner of every grid while it loads, also of the clusters |

"Reset ownership" works for one load. The game then turns it off by itself, so the warning only tells you what has
happened. Clusters that are placed afterwards are not touched. Only a backup of the world brings the owners back. A
cluster that lost its owners this way stays in the list until its grids are claimed, broken apart or removed.

**While nobody is on a dedicated server** with `PauseGameWhenEmpty` on, the game stops the world, and Scrapyard stands
still with it: no cluster appears, no container is filled, and no time runs. All of it goes on when somebody joins.

## Where and when clusters appear

Clusters come by themselves around players who travel on a planet. All numbers here are the defaults, and you can change
them under `Director` in [the settings](#the-settings-file).

- **The first one is free.** After each start of the server every player gets one attempt as soon as they are on a
  planet. Leaving and joining again gives no new one.
- **After that they have to travel** 6 km along the ground, away from where the last count began
  (`Director.TravelDistanceTrigger`). An attempt then brings a cluster with a chance of 60 %
  (`Director.SpawnChancePerTrigger`). If the chance says no, the count begins anew. Going to another planet counts as
  far enough.
- **Where it comes:** mostly ahead of a player who travels, at most 10 km away, and at least 2.5 km from every player
  and 300 m from other grids. It keeps out of safe zones.
- **How many:** no new one comes for a player with 10 clusters within 15 km (`Director.MaxClustersPerArea` and
  `Director.AreaRadius`). Players who travel together share this number, and each gets attempts until the area is full.
- **Who doesn't get one:** a player who is dead, off the planet or in a safe zone. Sitting in a seat makes no
  difference.
- **After a cluster came for a player they get no new one for two minutes** (`Director.SpawnCooldownTicks`). This is for
  servers with a raised speed limit, where players soon travel far. Raise it if clusters come too fast.
- **Only the player's own body counts,** not a ship they steer from afar.
- **A player whom the game gives a new identity counts as new** and gets a free attempt again. That happens at each
  respawn in a world with permanent death. It also happens when the game removes the identity of a player who was away
  for long (`RemoveOldIdentitiesH`, off by default) and who has no block in the world.

**When no cluster comes.** For each attempt Scrapyard looks at up to 96 places around the player. On rough ground none
of them may do. With the content made for Scrapyard that happened in about 3 % of the attempts on the EarthLike planet,
always for uneven or steep ground. Other planets were not measured. The next attempt comes a little over a minute later
without more travel, and with a theme drawn anew. Small themes find a place more easily, so they are more frequent on
rough ground. `/sy director` shows [how a player stands](#read-the-directors-status).

**How it appears.** The main piece of a cluster comes first and the others follow, mostly within a second. The first use
of a piece after a start of the server takes longest, and the first cluster can hold the server up for some tens of
milliseconds once. That is normal. The containers are filled a few ticks after the last piece.

**What a save interrupts isn't continued after the load.** If the server stops while a cluster is being placed, the
missing pieces don't come later. If it stops in the short time before the containers are filled, those that are left
stay as the author saved them. `Loot.ContainersPerTick` set to 0 turns loot off.

### Trees at a cluster

A loose piece that comes down on a tree is thrown and loses blocks. So Scrapyard clears the trees where the pieces of a
cluster stand, up to 2.5 m beside them. `Spawn.ClearTrees` turns that off.

- They stay gone, also after a save. Turning the setting off doesn't bring them back.
- Only trees go. Bushes, wild crops and boulders stay.
- A building without a loose piece near it can keep a tree inside, as trees are cleared only where the server has loaded
  the ground. You can only cut it down.
- **A player who is close by when a cluster appears may still see a cleared tree** and walk through it. It is gone after
  they join again. This happens mostly with clusters placed by command.

### Before you delete a planet

Switch the director off with `/sy director off` and wait a few seconds. A cluster that is being placed at that moment
can otherwise end up in the middle of the world. Then delete the planet and turn the director on again. The same holds
for clusters you place by command.

## How long clusters stay

A cluster stays until players have taken it apart or taken it over. Scrapyard never removes one. It only keeps a list of
which grids belong to it. When none of them counts any more, the cluster has *ended*: it leaves the list, its
[signal](#signals) goes, and the grids that are left stay in the world.

- **One block that a player owns is enough** for a grid to count no more, also while that player is offline. If that
  block is ground off while the cluster still lives, the grid counts again, as long as another block of it has an owner.
- **A grid that has lost its last block with an owner** counts no more either, for good. A block with a terminal loses
  its owner already when it is ground down below its hacking line, or badly damaged. Welding it back gives it to the
  welder and doesn't bring the cluster back.
- **A grid that breaks in two counts no more,** neither of its parts, and for good, even if only a small part comes off.
  A pasted copy of a grid belongs to no cluster.
- Grids that nobody can own, such as fences and road pieces, count only in a cluster that has nothing else. Such a
  cluster can't be claimed. It ends when its grids are removed or cut apart.
- Blocks of a player whom the game has given a new identity since count as nobody's.
- **Admins who remove grids by the game's admin list:** the game removes grids that are connected together, so one click
  can take several grids of a cluster. The list shows the name of the grid, which can differ from what Scrapyard calls
  it.

**The place of an ended cluster is remembered for ten minutes** (`Tracking.EndedClusterMemoryTicks`). For that time no
new cluster comes to the same place, and the old one still counts toward the limit of the area. The time runs only while
the world runs, and at half simulation speed it takes twice as long.

## Signals

A signal is a marker on the HUD that leads players to a cluster nobody has visited yet. Signals are off by default.
`/sy settings Signals.Enabled true` turns them on, `false` turns them off. Both count at once, are saved and hold after
a restart. Nobody has to join again: the markers appear within about 2 seconds, and they go at once.

**What a player sees.** Every such cluster within 8 km shows a marker for 3 seconds in every 15: a coloured dot, the
distance below it, and the name above it when the player looks near it. A cluster outside the picture shows as an arrow
at the edge of the screen, with the distance only. The markers are no GPS entries.

- They show with the full and the light HUD, and not with the hidden one (Tab). They stay behind the terminal and the
  Esc menu.
- The distance counts from the camera in use. With the camera of a ship steered from afar a marker can show that is more
  than 8 km from the character.
- A dead player sees none. They come back after the respawn.
- A cluster has none if its author turned the signal off, and neither has a structure that was placed alone.

**What removes a marker.** When a player comes within 2 km of the edge of the cluster, it counts as visited. The marker
is then gone for everybody and for good, also after a restart.

- It counts for a player who stands still, sits in a cockpit or is in a safe zone. **It also counts while signals are
  off,** so such a cluster shows no marker when they are turned on later.
- A ship steered from afar doesn't count, and neither does an admin's spectator camera.
- The players are checked every 2 seconds. Whoever flies through the range in between isn't noticed.
- The marker also goes when the cluster ends.
- **A cluster that you place near yourself shows no marker,** as it counts as visited at once. To see one, place a theme
  at least 3 km away from every player, and look at it from within 8 km.
- A marker that is missing can also mean that the cluster is too far away or gone. `/sy clusters` lists those that are
  there.

**A signal that stays after the visit** can be a beacon that belongs to the cluster. The game shows it, with a text of
its own, as long as the beacon works.

**Markers beside their place.** If a player set the game's option "UI scale" below 100 %, the markers stand closer to
the middle of the screen than they should: at 70 % by 30 % of their distance from the middle. Straight ahead they are
right. A mod can't correct this. Setting the option to 100 % does.

**No markers at all,** though signals are on:

- The player's game may have another version of Scrapyard than the server. The log then has
  `incompatible signal protocol from server` (player) or `from client` (server). Update the mod on both and join again.
- There can be too many clusters that nobody has visited within 16 km of the player: more than 2560 to 6975, by the
  length of their names. The log says `signal set exceeds 64 messages`. The markers come back when there are fewer.
- With 256 players on the server further ones get no markers until a place is free. The log says
  `signal registration capacity reached`.

## Factions and block limits

**The faction that owns the clusters** comes with the content mod, and the game creates it when the world loads. If it
is missing, has no founder, or has a player as its founder, the themes of this faction are disabled with an error in the
log, and nothing of them is placed.

- **Missing:** a world with a limit on factions (`MaxFactionsCount`) that already has that many factions which players
  can join gets no further one, and the game says nothing about it. Raise the limit or remove a faction, and load the
  world again.
- **Don't remove its founder.** "Remove owner" on the admin screen deletes an identity that has built no block. The
  founder of this faction can be such an identity.
- **A player as its founder:** a faction of players has the same tag, or a player joined the faction and became its
  founder when the old one was removed. Give the faction of the players another tag, or remove the faction, and load the
  world again. The game then creates the faction of the mod anew.

**Block limits.** The blocks of a cluster have an owner but no builder.

- They count against nobody's limits, and not against the budget that all NPCs of the world share (`PiratePCU`). So
  clusters don't stop the game's own cargo ships and encounters. A player who takes over a wreck gets nothing added
  either.
- The PCU figure that the game shows for a damaged or repaired wreck can be wrong until the world is loaded again.
  Nobody is charged by it.
- A projector on a wreck projects without the check of block limits, also for a player who has taken it over. The author
  of the content can remove projectors.

## The settings file

Scrapyard keeps its settings for a world in the file `ScrapyardSettings.xml`. It writes the file when the world is
loaded for the first time. Every setting stands in it as an example inside a comment, with a description, its default
and the values it accepts. While it is a comment, the default counts.

**Where it is.** In the folder that holds your worlds, under `<name of the world>\Storage\<folder of the mod>\`. The
first folder has the name of the world as the game shows it, with `-` in place of `:`. That can be another folder than
the one the world itself is saved in. The folder of the mod is `<item number>.sbm_Scrapyard` for the mod from the
Workshop, with the number of its Workshop item, and `ScrapyardCore_Scrapyard` for a local copy.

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
has changed since, a second block with the new text is added. To see a fresh file, copy yours, stop the world, remove
the file and load the world. Then put your values back.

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
visited from then on, also while signals are off, and never shows its marker again. Raise it only if you want that. A
backup of the world from before is the only way back.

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
| `Settings file missing. …` | Put the earlier file back and repeat the command |
| `Fix settings XML while stopped and reload the world.` | The file has a mistake. `/sy errors` names it |
| `Keep one example for <key> while stopped and reload.` | The example of this setting stands twice in the file. Stop the world and delete one of the two |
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
2. Copy all three files to another place.
3. Correct `ScrapyardSettings.xml`, or replace it by a file you know to be good. Look into `.bak` before you use it, as
   it can be incomplete too.
4. Remove `ScrapyardSettings.xml.pending`.
5. Start the world.

**To start with a fresh file,** remove `ScrapyardSettings.xml` and `ScrapyardSettings.xml.pending` while the world is
stopped. All settings are back at their defaults then.

**What the server does at a start.** The first row that fits counts:

| `ScrapyardSettings.xml` | `.pending` | What happens |
| --- | --- | --- |
| Any | Not there | A normal load. If there is no settings file, a new one is written. `.bak` alone is never restored |
| Any | Can't be read, or it isn't clear whether it is there | Nothing is written or repaired. The settings file is used if it can be read, else the defaults. Changes in chat are blocked |
| Complete, also one you put there yourself | Can be read | The settings file counts. `.pending` is removed, `.bak` stays. The log says `settings: cleared stale pending file` |
| Missing or can't be read | There | Nothing is written or repaired. The defaults count, changes in chat are blocked |
| Cut off, and exactly the beginning of `.pending` or `.bak`, both of which are whole and without mistakes | There | The settings from `.bak` are written back. The log says `settings: restored verified backup`. `.pending` is removed, and changes in chat work again |
| Damaged in another way | There | Nothing is touched. The defaults count, changes in chat are blocked |

If the server can't remove `.pending`, changes in chat stay blocked in the third and the fifth row too. Remove it by
hand while the world is stopped.

## Settings worth knowing

The settings file describes each setting. For some it helps to know what they cost or change.

- **`Director.MaxCandidatesPerJob` (96)** is how many places are looked at for a cluster. On the EarthLike planet, with
  a small content mod whose themes needed even ground, a place was found in 74 % of the attempts with 24, 85 % with 48,
  90 % with 96 and 95 % with 240. The content made for Scrapyard finds one more often, in about 97 % with 96. More
  places make the search longer, not heavier. Until it ends no other cluster is started.
- **`Director.PlansPerJob` (4)** is how many good places are compared when some pieces of a cluster find no room. Of the
  pieces that stand in lines, such as the wagons of a train, this share found no room: 28 % with 1, 13 % with 2, 7 %
  with 4 and 4 % with 8. The search takes about half as much work again with 4 as with 1.
- **`Spawn.StaticBurial` (0.5 m)** is how deep buildings are sunk at least under the lowest ground below them. A higher
  value hides more of a building, and the ground can then come up through its floor.
- **`Spawn.PieceTimeoutTicks`:** raise it if the log often says `gave up on the spawn of …`.
- **`Director.MaxSpawnsInFlight`** can only be 1.

## Commands

All commands start with `/sy`. `/sy help` or `/sy` alone lists them. A command and its answer are private: nobody else
sees them in the chat. Only an admin can use them.

- Others get one refusal, and after that no answer in the same session of the server, also when they join again.
- Whoever is made an admin can use the commands at once.
- `the Scrapyard engine is not running in this session; the server's log says why` means that Scrapyard failed to start.
  Look for `Scrapyard: error:` in the log of the server.

**Errors and warnings.** An answer that starts with `ERROR` means that the command failed. `WARNING` means that it
worked, but that something needs your attention. In both cases a red or yellow line in the lower half of the screen
points to the chat for 3 seconds. It doesn't show while you have hidden the HUD (Tab). The answer in chat is there all
the same.

**Names.** Give a theme or a structure by its id. If two mods have the same id, write `Mod/Id`. Capitals matter. Put an
id with spaces in double quotes, and also one that is a word of the commands, such as `here`, `seed` or `at`. An id that
has both a space and a double quote in it, or begins with a double quote, can't be typed. Only the author of the mod can
change that.

If no theme or structure has the id, the answer lists up to ten that are there. If it was left out because of a mistake
in the content, the answer says which.

**Long commands.** A command of more than 1983 bytes gets no answer at all. That is as many plain letters, fewer with
accents or other scripts. Shorten it. An answer that is too long for one message comes in several. If a single line is
still too long, it ends in `…`.

**The time in front of an answer** is a setting of the game for all chat. `/timestamp off` and `/timestamp on` change
it, for you only.

## Place a cluster

`/sy theme <id>` places a whole cluster and `/sy structure <id>` a single structure with what belongs to it. Both place
it ahead of you if you don't say where: in the direction your character or your seat faces, so far that its main piece
stays 10 m away from you. Other pieces of a theme can still land around you.

- From the cockpit of a large ship "ahead" counts from the cockpit, so the main piece can come inside the ship. Give a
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
  pieces are set on the ground.

**The answers.** The first one comes at once and has everything that is needed to place the same cluster again: the id,
the seed and the place with all its digits. Keep it if you want to do that later. The second one comes when the cluster
stands:

| Answer | Meaning |
| --- | --- |
| `Cluster #7 spawned (16 pieces)` | All pieces that found room are there. 7 is the id of the cluster |
| `Cluster #7 spawned (15 of 16 pieces)`, as a warning | Some are missing. The next lines give the first reason |
| `3 left out` | Three pieces found no room on this ground. The answer is a warning then. Try another place or another seed |
| `Spawned 0 of 16 pieces`, as an error | Nothing was placed. The next line has the reason |
| `not placed: …` | This place doesn't suit the cluster, for the reason given. Try another place |

**When `/sy structure` is refused** and the answer says that no owner is named, the mod of the structure names no
faction for pieces that are placed alone. Place a theme that uses the structure. If the faction isn't in the world, see
[Factions and block limits](#factions-and-block-limits).

**The same seed, theme and place give the same cluster** as long as the content mods and the ground are the same. The
place must have all its digits. A GPS entry rounds them, and a piece that only just had room can then stand elsewhere or
be missing. Its loot is drawn anew each time.

## List and repeat clusters

`/sy clusters` lists the clusters around you, the nearest first and at most ten. Without `within <metres>` it looks
10,000 m far. A line looks like this:

```text
#3: Farm (ScrapyardExample), seed 110, 16 grids, 12 counting, 523 m NE
```

- **`#3`** is the id of the cluster, for `/sy repeat`.
- **`counting`** is how many of its grids still keep the cluster alive. One that a player has claimed doesn't count any
  more. When none counts, the cluster has ended and leaves the list.
- **`523 m NE`** is the straight distance to its centre and the direction along the ground. The directions are those of
  the mod HUD Compass. The game itself has no compass.
- **`[loot due]`** means that its containers are not filled yet. That usually takes a few ticks.
- **`placing`** means that its pieces are still being built.

The first line of the answer counts the live clusters in this distance, and the ended ones whose place is still
remembered. If you have no place in the world, for example while you are dead, you get the ten oldest without distances.
A line `… omitted (invalid centre)` names clusters whose data in the save is damaged. They can't be listed or repeated.

**Repeat a cluster.** `/sy repeat <cluster id>` places the same cluster again, with the same seed. Without a place it
goes to the place of the old one, and into it if the old one still stands. So add `here` or `at` with a place to get a
second one. The loot is drawn anew.

**Place an ended cluster again.** `/sy repeat` knows only clusters from the list. For an ended one use `/sy theme` or
`/sy structure` with the id, the seed and the place:

```text
/sy theme Farm seed 110 at <x> <y> <z>
/sy structure "<id>" seed 110 at <x> <y> <z>
```

If you placed it with a command, all of that is in the first answer you got. Otherwise it is in the [world log](#logs),
but only if `/sy debug on` was set before the cluster came. Turning it on later helps for new clusters only.

## Read the director's status

`/sy director` says whether the director is on and how you stand with it. `/sy diagnostics` has the same for all
players, and how often the director has placed and tried each theme since the start. `/sy director off` and
`/sy director on` switch it until the next restart. To keep it switched, use `/sy settings Director.Enabled false`. That
also counts at once.

```text
Director on, 0 active jobs
You: 4210/6000 m, cooldown 87 s
```

- **`4210/6000 m`** is how far you are from the point where the director last started to count, along the ground. It is
  not the way you went, so it falls when you turn back.
- **`new to the director`** or **`no travel point`**, with **`first attempt free`**, stands there until your first
  cluster came. That one needs no travel and no chance roll. **`travel point on another planet`** counts as far enough.
- **`placing`** or **`spawning`** means that a cluster is being placed for you right now. That often takes less than a
  second.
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
start: a cluster, or an open attempt with a retry. What comes after that is under [Where and when clusters
appear](#where-and-when-clusters-appear).

**`last: the area is full (12 of 10)`** in `/sy diagnostics` counts live clusters and also those that ended a short time
ago, whoever placed them. So it can show in a place where hardly any cluster is left. An ended one counts for ten
minutes. Wait, or raise `Director.MaxClustersPerArea`, which counts from the next load.

**After `off`** a cluster whose pieces are already being built is finished. One that is still looking for a place is
given up. The pauses run on. **After `on`** nothing comes at once. Each player's turn comes within 15 seconds.

`the director is not running in this session` means that it failed to start. The log of the server says why.

## Reports in the clipboard

Some commands put a longer text into your clipboard instead of the chat, such as `/sy diagnostics`, `/sy errors`,
`/sy content`, `/sy show` and `/sy settings` without a key. When the line `Sent to clipboard. Paste to verify.` shows on
the screen, paste the text into an editor. The game doesn't tell whether the copy worked, so look whether it is the new
text.

- **A new copy command replaces one that is still on its way.** So does a mistake in a command.
- **After an error or `Report timed out`** repeat the command.
- **`Reports busy`** means that the server has other reports to do. Repeat the command a little later.
- **`Reports unavailable. Retry once connected.`** can come right after joining. Wait a few seconds. If it stays,
  Scrapyard failed to start. The log of the server says why.
- **`/sy errors` with nothing to list** says `No errors or warnings.` in the chat and copies nothing.
- **`Report exceeds 240 KiB`** means that you get nothing of it. Ask for less, for example one group of settings, or
  look into the log of the server.

You can post a report in public. It has the names of players, and for those who are offline the number of their identity
in this world. `/sy diagnostics` also has the last 32 warnings of the log. It has no Steam ids. A value that looks like
a path on a disk or a web address shows as `[path withheld]`. The log of the server has the full text.

**`Errors found. /sy errors for details, /sy content for mods.`** shows when an admin joins a world whose content or
settings had errors at the load. Mere warnings don't cause it. `/sy errors` lists each one with its mod, its file and
what to do.

For content and for measuring your own builds see the guide for authors: [Inspect a loaded
world](Content-XML.md#inspect-a-loaded-world), [the SY Authoring Tool](Content-XML.md#use-the-sy-authoring-tool), [loot
rules](Content-XML.md#check-loot-rules) and [the ground under a piece](Content-XML.md#preview-a-groundoffset).

## Use the SY Authoring Tool

The tool is for authors who measure builds for their content. What it does is in the [guide for
authors](Content-XML.md#use-the-sy-authoring-tool).

- **Only admins find it** in the game's item menu (G). After you gave somebody admin rights or took them away, they have
  to close the menu and open it again. Just after joining, it can take a moment to appear.
- **Without admin rights it does nothing.** Somebody can still hold one, from before or because an admin handed it over.
  The server checks the rights at every use. Whoever loses them also loses what they had selected.
- `/sy tool` puts one into your inventory. You need a living character with room in the inventory, and you don't get a
  second one. It can't be crafted.
- **A missing icon or a pale model** means that files of Scrapyard are missing or old. Download the mod again and
  restart the game, as it loads such files only once.
- **What it costs:** nothing while nobody uses it. A click on a very large station made one frame about 2 ms longer.
- **In-game scripts:** if a content mod removes programmable blocks by name, measuring a build can run the `Save()` of
  the scripts in such blocks.

## Logs

Scrapyard writes into two logs, always on the server:

- **The game's log** gets the start, the commands that place a cluster or change something, and all warnings and errors.
  Its lines start with `Scrapyard`.
- **The world log** gets the same, and more detail when debug is on. It is in the folder of the settings file. A number
  stands in front of each line there, the count of ticks.

**The two files of the world log,** `Scrapyard-A.log` and `Scrapyard-B.log`, take turns, one for each load of the world.
The older one is overwritten. So a log is gone after two more loads. Copy it before if you need it. The game's backups
of the world leave them out. `/sy diagnostics` names the file in use, how full it is and how many lines were left out.

**`/sy debug on`** writes the details of each placement: the player, the theme, the seed, the place, why other places
were rejected, and how it ended. It counts at once, is saved and stays on after a restart until `/sy debug off`. It is
off by default. Turn it on before the thing you want to look into, as it doesn't work backwards.

**When the world log has a problem,** the clusters are not affected, and the game's log still gets the warnings and
errors.

| Shown | Meaning | What to do |
| --- | --- | --- |
| `World log limited to errors` | The file is nearly at its limit of 4 MiB. Only errors still go in, commands and warnings only into the game's log | Load the world again for the next file. Turn debug off if you don't need it |
| `World log full` | Nothing more goes in | The same |
| `World log unavailable` | The two files can't be read or written, or both are damaged, so Scrapyard overwrites neither | Stop the world, move both files to another place and start again. Check the rights on the folder if it comes back |

### Messages about content

When a world starts, the log gets one line for each error and warning in the content of the mods, and one line that sums
up, such as `Scrapyard content: 2 mods, 12 structures, … 0 errors, 1 warning, 0 disabled`. *Disabled* counts definitions
that are not used because of an error. `… left out` at the end counts mods whose content is not used at all. If a theme
names a faction that is missing or can't own grids, the line comes a second time a little later. The second one holds.
`/sy errors` has the same errors and warnings for reading in the game. Most of them are for the author of the content.

**`this mod has the same manifest Id as the mod '…', which is loaded before it`:** only the first of the two in the
world's mod list is used. Often the same mod is there twice, as a local copy and from the Workshop. Take one of them
out. If they are different mods, one of the authors has to change the id.

### Messages about pieces

`… not spawned: …` and the reasons in it come only with debug on, in the world log. For a cluster placed by command the
first reason is also in the answer. The other messages always come.

| Message | What it means | What to do |
| --- | --- | --- |
| `… not spawned: …` | A piece of a cluster is missing, with what would have stood on it. The rest of the cluster stands | Read the reason behind it. It is one of those below, or one about the prefab, which is for the author of the content |
| `it was not created in time` | The piece was not in the world within `Spawn.PieceTimeoutTicks` | If it comes often, the server is overloaded. Raise the setting |
| `gave up on the spawn of …` | The game did not finish a piece in time. One of 30 places for pieces that are being created stays taken until the game has finished it | Nothing, if it is rare. If it comes often, restart the server |
| `… of the engine's 30 placeholder prefabs are missing (…)`, at the start | Files of the Scrapyard mod are missing | Download the mod again |
| `let go of … though no ground was found under all of it` | The ground under a loose piece was not there after a second. It may sink in or fall | Nothing. Only that piece is affected |
| `clearing trees for cluster … failed and is given up` | The trees at this cluster stay | Nothing. Only that cluster is affected |

### Messages about the search for a place

In the log they come only with debug on. The first also stands behind `last:` in `/sy diagnostics`.

- `no site in 96 candidates: players 2, clusters 0, grids 5, safezones 0, the ground 89`: no place was good. Each number
  is how many places were refused for that reason. If `the ground` is high, the terrain is too rough for that theme. If
  `grids` or `safezones` are high, much is built around the player.
- `earlier rejections: …, the ground 5, less complete 2`: a place was found. Before it, 5 places failed for the ground,
  and 2 had room for no more pieces than the one that was built.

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
name. A mod with this container type is missing, or the type has no items. Add the mod, or tell the author of the
content. An error that names one block concerns only that block. The others are still filled.

### The list of clusters can't be read

`Scrapyard: error:` with `the saved cluster table can't be read` means that the list of the clusters in the save is
damaged. The world loads, but Scrapyard starts with an empty list and places no clusters by itself in this session. The
grids of the old clusters stay in the world and Scrapyard no longer knows them: they show no signal and count toward no
limit.

- **To get the list back,** load a backup of the world, which has its own list.
- **To go on without it,** save and load the world again. New clusters come as before. Remove or keep the old grids as
  you like.
