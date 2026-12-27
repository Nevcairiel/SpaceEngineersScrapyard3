# Settings

## The settings file

Scrapyard keeps its settings for a world in the file `ScrapyardSettings.xml`. It writes this file when the world is
loaded for the first time. The file has every setting as an example inside a comment, with a description, the default
and the values it accepts. As long as a setting is inside a comment, its default is used. [All
settings](All-settings.md) has the same list.

**Where it is.** For a world called `My World`:

```text
Dedicated server   <folder of the server's data>\Saves\My World\Storage\<number>.sbm_Scrapyard\ScrapyardSettings.xml
On your own PC     %AppData%\SpaceEngineers\Saves\<your Steam id>\My World\Storage\<number>.sbm_Scrapyard\ScrapyardSettings.xml
```

- The folder of the server's data is the one with `SpaceEngineers-Dedicated.cfg` in it.
- `<number>` is the number of Scrapyard's Workshop item. You find it at the end of the address of its Workshop page. For
  a local copy of the mod, the folder is called `ScrapyardCore_Scrapyard`.
- **`My World` is the name of the world as the game shows it,** with `-` instead of `:`. If the world is saved in a
  folder with another name, the settings aren't in that folder.

**To change it by hand:**

1. Stop the world. If you change the file while the world runs, the change only counts from the next load. Until then
   you can't change settings in chat.
2. Take the example out of its comment and change the value. For example, `<Enabled>true</Enabled>` inside `<Signals>`
   turns the markers of the clusters on.
3. Save the file as UTF-8 and start the world. The file can have at most 64 KiB.
4. Look for `Scrapyard: settings:` in the game's log. It says whether the file was read. The number after
   `world overrides=` is how many settings are taken from it. A setting that has the same value as its default is
   counted too.

**What you can write:**

- A switch is `true` or `false`, in lower case only.
- A whole number has only digits, without a sign.
- A decimal number can have a point with digits on both sides, and an exponent such as `1e3`. It can't have a sign in
  front or separators such as spaces or commas. A number so small that it would become 0 isn't accepted.
- Spaces and line breaks around a value don't matter.
- Many times are in ticks. 60 ticks are one second at full simulation speed. On a slower server they take longer.
- A value is plain text. With an attribute, a comment, another element or anything like `&…;` inside, the setting is
  invalid.
- Write the names of groups and settings exactly as in the file, with the same upper and lower case. In chat, upper and
  lower case don't matter.
- Keep `Version="1"` in the first element, and don't add other attributes to it.
- Don't write `<!DOCTYPE` anywhere, not even in a comment. The whole file can't be read then.

**What happens with a mistake.** The log and `/sy errors` name each mistake.

- A setting that can't be used gets its default. The others aren't affected.
- If a setting or a group is in the file twice, neither of the two is used.
- Two pairs belong together: `Director.MinSpawnDistance` with `Director.MaxSpawnDistance`, and `Signals.IntervalSeconds`
  with `Signals.VisibleSeconds`. The minimum can't be larger than the maximum, and a marker can't show longer than its
  interval. If one of a pair can't be used, both get their defaults.
- If the whole file can't be read, all settings get their defaults. This can also happen while another program has the
  file open, even if nothing is wrong with it. Close that program and load the world again.
- **While there is a mistake, you can't change settings in chat.** Stop the world, correct the file and load the world
  again. A warning about an unusual value doesn't have this effect.

**Make your own backup.** "Save As" and the game's own backups don't include the file. After you restore a backup of a
world, the settings are still the current ones.

**To use it in another world,** stop that world and copy the file unchanged into its folder.

- Scrapyard starts with a new file if you rename the world, or if you change between a local copy of the mod and the
  Workshop. Copy the old file to the new place in the same way.
- Two worlds with the same name share one file. Give them different names if each should have its own settings.

**After an update of the mod,** an old file still shows the old descriptions and defaults, and new settings are missing
in it. A setting inside a comment uses the new default anyway. If you change a setting in chat and its default is
different now, Scrapyard adds a second block with the new text. The old one stays as a comment and does no harm.

To get a fresh file:

1. Copy your file to another place.
2. Stop the world, remove the file and load the world.
3. Put your values back in chat. Or stop the world again and write them into the new file.

## Change settings in chat

The full name of a setting is its group and its name, such as `Director.Enabled`.

- `/sy settings <key>` shows the value of a setting, what it does and what it accepts.
- `/sy settings <key> <value>` saves a new value.
- `/sy settings reset <key>` takes the setting out of the file, so that its default is used again.

All your other values and comments in the file stay as they are.

**When a change counts.** The answer tells you. Most settings are saved at once and count from the next load of the
world. The answer then ends with the value that is still in use, such as `saved for next world load (active 500)`. These
settings are faster:

- `Director.Enabled`, `Signals.Enabled` and `Logging.Debug` count at once.
- The two ranges and the two durations under `Signals` count within about 2 seconds.

**You can't undo a larger `Signals.DiscoveryRange`.** Every cluster with a player within the new range counts as visited
from then on, even while signals are off. It never shows its marker again. Raise the range only if you want that. The
only way back is a backup of the world from before:

1. Stop the world.
2. Set the range back in the settings file, because the backup doesn't include it.
3. Restore the backup and start the world.

**How to read a setting.** The value in use is first. The brackets say where it is from:

| Shown | Meaning |
| --- | --- |
| `true (world)` | It is set in the file of this world. Also shown when it is the same as the default |
| `false (default)` | It isn't set in the file |
| `60 ticks (default, invalid override)` | The value in the file can't be used, so the default is used. Stop the world and correct the file |
| `60 ticks (default, pending 120 from world)` | 60 is in use. 120 is saved and counts from the next load of the world |
| `60 ticks (default, pending source world)` | The value stays the same. From the next load, it is taken from another place |
| `false (temporary, saved true from world)` | A command has switched the director until the next restart. After that, the saved value counts again |
| `true (temporary, matches world)` | Switched by a command, and the same as the saved value |
| `true (saved false from world)`, as a warning | The switch was saved, but it didn't work. Repeat the command |
| `unavailable this session (saved true …)` | This part of Scrapyard didn't start. The log says why. The saved value counts from the next load |

**When a change isn't accepted,** nothing is saved. These are the most common answers:

| Answer | What to do |
| --- | --- |
| `<key> conflicts with <other key> (<value>).` | The two belong together. Change the other one first |
| `Settings file changed. …` | Somebody changed the file while the world was running. To use that file, load the world again. Otherwise put the earlier file back and repeat the command |
| `Settings file missing. …` | Put the earlier file back and repeat the command. If you have no copy, load the world again. Scrapyard then writes a new file with the defaults |
| `Fix settings XML while stopped and reload the world.` | The file has a mistake. `/sy errors` names it |
| `Keep one example for <key> while stopped and reload.` | The comment with the example of this setting is in the file twice, word for word. Stop the world and delete one of the two |
| `Settings would exceed 64 KiB. …` | Stop the world and shorten the file. For example, remove comments you don't need |
| `Settings write failed. Original unchanged.` or `… Backup restored.` | Your settings are as before. Check the free space on the disk and the permissions of the folder. Then repeat the command |
| `Backup unverified. …` | The same, but `ScrapyardSettings.xml.bak` may now be incomplete. Don't use that file as a backup |
| `Settings writes blocked. …` | See [Repair the settings](#repair-the-settings) |

## Repair the settings

While Scrapyard saves a change from chat, there are three files:

- `ScrapyardSettings.xml`, the settings file,
- `ScrapyardSettings.xml.bak` with the settings from before the change,
- `ScrapyardSettings.xml.pending` with the new settings. Scrapyard removes it once it has checked the new settings file.
  If it is still there, something interrupted the save, for example a crash.

**In most cases you don't have to do anything.** At the next load, Scrapyard uses `ScrapyardSettings.xml` if it is
complete. If the file was clearly cut off in the middle of a save, Scrapyard restores the settings from before.

**If you still can't change settings in chat:**

1. Stop the world.
2. Copy the three files to another place, or those of them that exist.
3. Correct `ScrapyardSettings.xml`, or replace it with a file that you know is good. Check `.bak` before you use it,
   because it can be incomplete too.
4. Remove `ScrapyardSettings.xml.pending`. The server may have been unable to do that itself.
5. Start the world.

**To start with a fresh file,** stop the world and remove `ScrapyardSettings.xml` and `ScrapyardSettings.xml.pending`.
All settings then have their defaults again.

**The log can have these lines about it:**

| Message | What it means and what to do |
| --- | --- |
| `settings: restored verified backup` | Scrapyard has restored the settings from before the change. Make the change again |
| `settings: cleared stale pending file` | Your settings file was fine, and only the leftover file was removed. You don't have to do anything |

## Settings worth knowing

The settings file and [All settings](All-settings.md) describe each setting. For these, it helps to know more:

- **`Director.MaxCandidatesPerJob` (96)** is how many places Scrapyard looks at for one cluster. Raise it, for example
  to 200, if clusters often find [no place](Logs-and-messages.md#messages-about-the-search-for-a-place). The search then
  takes longer, but the load on the server stays the same. No other cluster is started until the search ends.
- **`Director.PlansPerJob` (4)** is how many good places Scrapyard compares when some grids of a cluster find no room.
  Raise it to 8 if grids of long lines are often missing, such as the wagons of a train. With 1, it uses the first good
  place. That saves some work, but more grids are missing.
- **`Spawn.StaticBurial` (0.5 m)** is how deep buildings sink, at least, under the lowest ground below them. A higher
  value hides more of a building, and the ground can then come up through its floor. Keep it well below 2.5 m, the
  height of one large block.
- **`Spawn.PieceTimeoutTicks` (600)** is how long a grid may take to spawn. Raise it on a slow server if the log often
  has `gave up on the spawn of …` or `it was not created in time`. The second message is only written [with debug
  on](Logs-and-messages.md#logs).
