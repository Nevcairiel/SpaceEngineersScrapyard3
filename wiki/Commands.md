# Commands

You type commands into the game's chat. All of them start with `/sy`, and only players with the rank Admin or Owner can
use them. If you play alone or host the world, you are the Owner. Nobody else sees your command or its answer.

`/sy help`, or just `/sy`, lists all commands with their options. [All commands](All-commands.md) also explains each
option.

| Command | What it is for |
| --- | --- |
| `/sy content` | Lists the content mods, with the ids of all themes and structures |
| `/sy spawn` | [Places a cluster around a random player](#place-a-cluster-around-a-random-player) |
| `/sy theme`, `/sy structure` | [Place a cluster](#place-a-cluster) of your choice |
| `/sy clusters`, `/sy repeat` | [List the clusters](#list-and-repeat-clusters) near you, or place one of them again |
| `/sy director` | [Shows your status](#read-the-directors-status), or switches the director on and off |
| `/sy settings` | [Shows and changes the settings](Settings.md#change-settings-in-chat) |
| `/sy errors` | Lists what is wrong with the content and the settings |
| `/sy diagnostics` | A report on the running server, with all players and themes |
| `/sy debug` | [More detail in the log](Logs-and-messages.md#logs) |
| `/sy show`, `/sy measure`, `/sy ground`, `/sy loot`, `/sy tool` | Only for [authors of content](Try-your-content.md) |

- A player who isn't an admin is told so once. After that they get no answer until the server restarts, even if they
  join again.
- A player who becomes an admin can use the commands at once.

**Ids.** You name a theme or a structure by its id. `/sy content` puts a list of all ids into your clipboard. Paste it
into a text editor. Each line begins with the id of the mod, a `/` and the id of the item, such as
`ScrapyardExample/Farm`.

- The part after the `/` is enough, unless two mods have the same id. So you can write `/sy theme Farm` or
  `/sy theme ScrapyardExample/Farm`.
- The ids on these pages, such as `Farm` or `My Hangar`, are only examples. Use the ids from your own list.
- Upper and lower case matter.
- If an id has spaces, put it in double quotes: `/sy structure "My Hangar"`, or with the mod
  `/sy structure "MyMod/My Hangar"`. Do the same if the id is a word that the commands use, such as `here`, `seed` or
  `at`.
- You can't type an id that begins with a double quote, or that has both a space and a double quote in it. Only the
  author of the mod can change that.

If no theme or structure has the id, the answer lists up to ten that exist. If there is one with this id, but it isn't
used because of a mistake in the content, the answer tells you.

**Long answers.** If an answer is too long for one message, you get several. If a single line is still too long, it ends
in `…`.

**No answer.** `/sy spawn` gives no answer when it works. For an admin, all other commands answer. If you still get
none, your command may be too long, but that only happens with about 2000 letters.

**The time in front of an answer** is a setting of the game for the whole chat. `/timestamp off` and `/timestamp on`
change it, only for you.

## Errors and warnings

If an answer starts with `ERROR`, the command failed. If it starts with `WARNING`, the command worked, but you should
look at something. In both cases, a red or yellow line in the lower half of the screen points to the chat for 3 seconds.
You don't see this line while the HUD is hidden (Tab), but the answer is always in the chat.

These messages are about Scrapyard itself:

| Message | What it means and what to do |
| --- | --- |
| `the Scrapyard engine is not running in this session; the server's log says why` | Scrapyard failed to start. Look for `Scrapyard: error:` in the log of the server. If the reason is a missing file or a script that didn't load, download the mod again. If it is about the settings, [repair them](Settings.md#repair-the-settings). Anything else is a fault in Scrapyard. Report it on its Workshop page, with these lines |
| `the director is not running in this session` | Only the director failed to start. The log of the server says why, as above |
| `Errors found. /sy errors for details, /sy content for mods.` | You see this when you join as an admin, and the content or the settings had errors when the world loaded. Warnings alone don't cause it. `/sy errors` lists each error with its mod, its file and what to do |

## Place a cluster around a random player

`/sy spawn` places one cluster in the same way as the director. The theme is random and suits the planet. The cluster is
between 2.5 km and 10 km away, and clear of players, grids and safe zones. See [Where and when clusters
appear](Clusters.md#where-and-when-clusters-appear). This is useful for a test, or to fill a new world. If you are
alone, the cluster is always around you.

- Nobody has to travel first, the chance doesn't matter, and there is no pause. It also works while the director is off.
- **You get no answer when it works.** `/sy clusters` shows what has spawned near you. With several players, the cluster
  can be around another one. `/sy clusters within 200000` looks further, and `/sy diagnostics` has the last cluster of
  each player.
- You can type it again as soon as the cluster is complete.
- The limit of clusters in an area also counts here. To fill a planet, travel on in between.
- For the player who gets it, it counts like a cluster from the director. They have to travel again for the next one.

| Answer | What it means and what to do |
| --- | --- |
| `a cluster is still being placed. Try again when it stands` | Only one cluster is placed at a time, also when the director has started it. Wait some seconds |
| `no player is alive on a planet and outside a safe zone` | Only such a player can get a cluster |
| `the area is full: 10 clusters within 15000 m are the limit. Travel on to place more`, or `the area around every player is full: …` | There are enough clusters around the player. You get the second answer if there are several players and the area around each of them is full. The limit is `Director.MaxClustersPerArea` |
| `not placed: …` | No place was found, or the cluster couldn't be built. The answer has [the reason](Logs-and-messages.md#messages-about-the-search-for-a-place). Try again: the next attempt looks at other places, mostly with another theme |

## Place a cluster

```text
/sy theme <id> [seed <number>] [here | at <place>]
/sy structure <id> [seed <number>] [here | at <place>]
```

`/sy theme` places a whole cluster. `/sy structure` places a single structure with everything that belongs to it. You
can leave out the parts in square brackets.

- **`here`** is ahead of you, in the direction your character or your seat faces. The main grid stays 10 m away from
  you. If you name no place, `here` is used.
- **`at <place>`** is a place on a planet, see below.
- **`seed <number>`** repeats the random choices, such as which shed spawns and where. Without a seed, they are new each
  time.

**These two commands only check the ground.** The director and `/sy spawn` keep away from players, bases and safe zones,
but these two don't. A grid that spawns inside something can damage it, and the grids of a theme can also spawn around
you. So choose a place with a few hundred metres of free ground.

- In a large ship, "ahead" is measured from the cockpit, so the main grid can spawn inside the ship. Name a place
  instead, or get out first.
- The camera of a spectator doesn't count, only your character or your seat.

**A place** is written after the word `at`. You can write three numbers, `at <x> <y> <z>`. Or press the copy button of a
GPS entry in the GPS screen and paste it after `at`:

```text
/sy theme Farm at GPS:My old base:-45123.5:14700.25:-2160.125:#FF75C9F1:
```

- The name of the entry can have spaces and up to 32 characters. The colour at the end isn't needed.
- Leave a space after the entry before you write more. Text directly behind it is ignored.
- The place must be on a planet, at most 1000 m above its highest ground. Otherwise its height doesn't matter, because
  the grids are placed on the ground.

**The answers.** You get the first answer at once. It has everything you need to place the same cluster again: the id,
the seed and the place with all its digits. Keep it if you want to do that later. You get the second answer when the
cluster is complete:

| Answer | Meaning |
| --- | --- |
| `Cluster #7 spawned (16 grids)` | All grids that found room are there. 7 is the id of the cluster |
| `Cluster #7 spawned (15 of 16 grids)`, as a warning | One grid had room, but the game didn't create it. The next line has the first reason. Try again. If it happens often, see [the messages about grids](Logs-and-messages.md#messages-about-grids) |
| `3 left out` | Three grids found no room on this ground. The answer is a warning then. Try another place or another seed |
| `Spawned 0 of 16 grids`, as an error | Nothing was placed. The next line has the reason |
| `not placed: …` | This place doesn't suit the cluster. The answer has the reason. Try another place |

**If `/sy structure` fails because no owner is named,** the mod of the structure names no faction for structures that
are placed alone. Place a theme that uses the structure instead. If the faction isn't in the world, see [Factions and
block limits](Clusters.md#factions-and-block-limits).

**The same theme, seed and place give the same cluster,** as long as the content mods and the ground don't change. The
place must have all its digits. A GPS entry rounds them, so a grid that only just had room can then be in another spot
or be missing. The loot is random each time.

## List and repeat clusters

`/sy clusters` lists the clusters around you, the nearest first and at most ten. It looks 10,000 m far.
`/sy clusters within 200000` looks over a whole planet, but still shows only the ten nearest. To see others, go nearer
to them and use the command again. A line looks like this:

```text
#3: Farm (ScrapyardExample), seed 110, 19 grids with subgrids, 12 counting, 523 m NE
```

- **`#3`** is the id of the cluster, for `/sy repeat`.
- **`19 grids with subgrids`** also counts every subgrid, because players claim each one by itself. So it can be more
  than the number that `/sy theme` gave for the same cluster.
- **`12 counting`** is how many of them still keep the cluster alive. A grid that a player has claimed doesn't count any
  more. When no grid counts, the cluster has ended and leaves the list.
- **`523 m NE`** is the straight distance to its centre, and the direction along the ground. The game itself has no
  compass. The directions are the same as in the mod HUD Compass from the Workshop. Without that mod, go some way in one
  direction and use the command again. If the distance is smaller, you are on the right way.
- **`[loot due]`** means that its containers aren't filled yet. That usually takes a few ticks.
- **`spawning`** means that some of its grids haven't spawned yet.

The first line of the answer counts the clusters within this distance. It also counts the ended ones whose place is
still remembered. If you have no position in the world, for example while you are dead, you get the ten oldest clusters
without distances. A line `… omitted (invalid centre)` counts clusters whose data in the save is damaged. They can't be
listed or repeated, and you don't have to do anything about them.

**Repeat a cluster.** `/sy repeat <cluster id>` places the same cluster again, with the same seed. Without a place, it
uses the place of the old cluster, even if that is still there. The new grids then spawn inside the old ones. So add
[`here`, or `at` with a place](#place-a-cluster), to get a second one. The loot is random each time.

**Place an ended cluster again.** `/sy repeat` only works for clusters in the list. For an ended one, use `/sy theme` or
`/sy structure` with the id, the seed and the place:

```text
/sy theme Farm seed 110 at <x> <y> <z>
/sy structure "<id>" seed 110 at <x> <y> <z>
```

If you placed it with one of these two commands or with `/sy repeat`, you find all of that in the first answer you got.
Otherwise it is in the [world log](Logs-and-messages.md#logs), but only if `/sy debug on` was set before the cluster
spawned. If you turn it on later, it only helps for new clusters.

## Remove a cluster

There is no command for this. Remove its grids yourself:

1. Find it with `/sy clusters` and go there. If you placed it with `/sy theme`, `/sy structure` or `/sy repeat`, the
   place is in the first answer you got.
2. Turn on the creative tools on the admin screen (Alt + F10).
3. Aim at one grid after the other and press Ctrl + X. This cuts the grid out of the world. The grids of a cluster
   belong to the faction of the content mod. Fences and other parts without a terminal have no owner.
4. Use `/sy clusters` again. The line of the cluster shows how many of its grids still count. When the last one of them
   is gone, the cluster leaves the list.

To clear a whole planet, use `/sy clusters within 200000` and remove the nearest cluster. Repeat this from there until
none is left.

You can also delete grids in the list on the admin screen. This list shows the names of the grids in the prefabs, which
often aren't the ids of the structures. One click also removes everything that is connected to the grid. Don't use
"Remove owner" there, see [Factions and block limits](Clusters.md#factions-and-block-limits).

## Read the director's status

`/sy director` shows whether the director is on, and what your own status is. `/sy diagnostics` shows the same for all
players. It also shows how often the director has tried and placed each theme since the start.

`/sy director off` and `/sy director on` switch the director until the next restart. To switch it off for good, use
`/sy settings Director.Enabled false`. That also works at once.

```text
Director on, 0 active jobs
You: 4210/6000 m, cooldown 87 s
```

- **`0 active jobs`** means that the director isn't placing a cluster at the moment.
- **`4210/6000 m`** is how far you have got, along the ground, from your starting point. That is where you were when
  your last cluster spawned, or when the chance last said no. It isn't the length of your way, so it gets smaller when
  you turn back. If it starts again from 0 and no cluster spawned, the chance said no.
- **`new to the director`** or **`no travel point`**, together with **`first attempt free`**, is shown until your first
  cluster spawns. That one needs no travel, and it doesn't depend on chance. **`travel point on another planet`** counts
  as far enough.
- **`looking for a place`** means that the director looks for a place for your next cluster. **`spawning`** means that
  its grids are being created. Both often take less than a second.
- **`cooldown 87 s`** is the pause after your last cluster. **`retry not before 42 s`** is the pause after a failed
  attempt. Your next cluster can't spawn earlier, but it can take longer, because the director checks each player only
  every 15 seconds.
- **`attempt open`** together with a retry is normal. The director found no place on this ground. It tries again, and
  you don't have to travel or pass the chance again.
- **`waiting for a placement slot`** means that the director is placing a cluster for somebody else. It checks you again
  afterwards.
- **`in a safe zone`**, **`not on a planet`** and **`dead`** are reasons why you get no cluster at the moment.
- **`last: …`** is only in `/sy diagnostics`. It says how the last attempt ended. It can be older than the rest of the
  line.

All numbers here are the defaults. You can change them under `Director` in the settings.

**What to expect.** With the director on, a player on a planet gets a first result within about half a minute after the
start. This is a cluster, or an open attempt with a retry. If the area is already full, for example after a restart, no
cluster spawns until there is room. [Where and when clusters appear](Clusters.md#where-and-when-clusters-appear)
explains what happens after that.

**If `/sy diagnostics` shows `last: the area is full (12 of 10)`,** the number also includes clusters that have ended in
the last ten minutes, no matter who placed them. So you can see it in a place where hardly any cluster is left. The
first line of `/sy clusters within 15000` shows both numbers.

- If most of them have ended, wait.
- If most of them still exist, travel on. Or remove some of them, which then also count for ten more minutes.
- Or raise `Director.MaxClustersPerArea`, which counts from the next load.

**After `off`,** a cluster whose grids are already spawning is finished. If the director is still looking for a place,
it stops. The pauses keep running. **After `on`,** nothing spawns at once. The director checks each player within 15
seconds.

## Reports in the clipboard

Some commands put a longer text into your clipboard instead of the chat, such as `/sy diagnostics`, `/sy errors`,
`/sy content`, `/sy show` and `/sy settings` without a key. Wait until the line `Sent to clipboard. Paste to verify.`
shows on the screen. Then paste the text into a text editor. The game doesn't say whether the copy worked, so check that
you see the new text.

- **A new copy command replaces one that isn't finished yet.** A command with a mistake does the same.
- **If there is nothing to list,** `/sy errors` answers `No errors or warnings.` in the chat and copies nothing.

| Message | What it means and what to do |
| --- | --- |
| `Report timed out` | Repeat the command. Do the same after any other error |
| `Reports busy` | The server is working on other reports. Repeat the command a little later |
| `Reports unavailable. Retry once connected.` | You can see this just after you join. Wait a few seconds. If it stays, Scrapyard failed to start, and [the log of the server says why](#errors-and-warnings) |
| `Report exceeds 240 KiB` | The report is too long, so you get nothing. For the settings, ask for one group with `/sy settings <group>`, such as `/sy settings Director`. The errors and warnings are also in the log of the server, from the start of the world. The ids of a mod's content are in its files. If `/sy diagnostics` is too long, you can only use `/sy director`, which shows your own status |

**Before you post a report in public:** `/sy diagnostics` has the names of the players. For players who are offline, it
has the number of their identity in this world. Remove the names if your players don't want them there. No report has
Steam ids. A value that looks like a path on a disk or a web address is shown as `[path withheld]`. The log of the
server has the full text.

Authors find more about the commands for content and for measuring builds here:

- [Inspect a loaded world](Try-your-content.md#inspect-a-loaded-world)
- [The SY Authoring Tool](Measure-a-build.md#use-the-sy-authoring-tool)
- [Loot rules](Loot-and-datapads.md#check-loot-rules)
- [The ground under a grid](Measure-a-build.md#preview-a-groundoffset)

## Who can use the SY Authoring Tool

Authors use this tool to measure builds for their content. You don't need it to run a world. [Use the SY Authoring
Tool](Measure-a-build.md#use-the-sy-authoring-tool) explains how it works.

- **Only admins see it** in the game's item menu (G). If you make somebody an admin, or remove their rights, they have
  to close the menu and open it again. Just after joining, it can take a moment to appear.
- **Without admin rights it does nothing.** Somebody can still have one, from before or from an admin. But the server
  checks the rights at every use. A player who loses the rights also loses what they had selected.
- `/sy tool` puts one into your inventory. Your character must be alive and have room in the inventory. You don't get a
  second one. The tool can't be crafted.
- **If the icon is missing or the model is pale,** files of Scrapyard are missing or old. Download the mod again and
  restart the game, because it loads such files only once.
- **It hardly affects the server.** While nobody uses it, it causes no load. While somebody does, the load is too small
  to notice.
