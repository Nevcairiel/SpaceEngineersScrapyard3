# Settings

You can change the settings in chat or in a file. Each world has its own. [All settings](All-settings.md) lists them.

## Change settings in chat

- `/sy settings Director` copies a group of settings into your clipboard.
- `/sy settings Director.Enabled` shows one setting.
- `/sy settings Director.Enabled false` changes it.
- `/sy settings reset Director.Enabled` goes back to the default.

The answer says when the change counts. Mostly this is the next load of the world. `Director.Enabled`, `Signals.Enabled`
and `Logging.Debug` count at once, the other `Signals` settings after about 2 seconds.

**You can't undo a larger `Signals.DiscoveryRange`.** Every cluster with a player within the new range counts as
visited, and never shows its marker again. Only a backup of the world brings them back. Set the range back in the
settings file before you load it, because the backup doesn't include that file.

The brackets after a value say where it is from:

| Shown | Meaning |
| --- | --- |
| `true (world)` | It is set in the file |
| `false (default)` | It isn't set in the file |
| `60 ticks (default, invalid override)` | The value in the file can't be used. Stop the world and correct the file |
| `60 ticks (default, pending 120 from world)` | 60 is in use. 120 counts from the next load |
| `60 ticks (default, pending source world)` | The value stays the same after the next load, only its source changes |
| `false (temporary, saved true from world)` | `/sy director` has switched it until the next restart |
| `true (temporary, matches world)` | The same, but the saved value is equal |
| `true (saved false from world)`, as a warning | The switch was saved, but it didn't work. Repeat the command |
| `unavailable this session (saved true …)` | This part of Scrapyard didn't start. The log says why |

If a change isn't accepted, nothing is saved:

| Answer | What to do |
| --- | --- |
| `<key> conflicts with <other key> (<value>).` | `Director.MinSpawnDistance` can't be above `Director.MaxSpawnDistance`, and `Signals.VisibleSeconds` not above `Signals.IntervalSeconds`. Change the other one first |
| `Settings file changed. …` | Somebody changed the file while the world was running. Load the world again to use that file, or put the earlier one back |
| `Settings file missing. …` | Put the file back, or load the world again to get a new one with the defaults |
| `Fix settings XML while stopped and reload the world.` | The file has a mistake. `/sy errors` names it |
| `Keep one example for <key> while stopped and reload.` | The comment with the example of this setting is in the file twice. Stop the world and delete one |
| `Settings would exceed 64 KiB. …` | Stop the world and remove comments you don't need from the file |
| `Settings write failed. Original unchanged.` or `… Backup restored.` | Check the free space on the disk and the permissions of the folder. Then repeat the command |
| `Backup unverified. …` | The same. Also, `ScrapyardSettings.xml.bak` may be incomplete, so don't use it |
| `Settings writes blocked. …` | See [Repair the settings](#repair-the-settings) |

## The settings file

Scrapyard writes `ScrapyardSettings.xml` when the world is loaded for the first time. For a world called `My World`:

```text
Dedicated server   <folder of the server's data>\Saves\My World\Storage\<number>.sbm_Scrapyard\ScrapyardSettings.xml
On your own PC     %AppData%\SpaceEngineers\Saves\<your Steam id>\My World\Storage\<number>.sbm_Scrapyard\ScrapyardSettings.xml
```

`<number>` is the number in the address of Scrapyard's Workshop page. For a local copy of the mod, the folder is
`ScrapyardCore_Scrapyard`.

`My World` is the name of the world in the game. If the world is saved in a folder with another name, look for a second
folder with the name of the world. Two worlds with the same name share one settings file, so give a copy of a world
another name.

The file has every setting as an example in a comment, which shows the default. To change one, stop the world, take its
example out of the comment and write your value. To turn signals on, for example, `<!-- <Enabled>false</Enabled> -->`
below `<Signals>` becomes `<Enabled>true</Enabled>`.

- Write `true` or `false` in lower case, and numbers with a point: `0.5`. Many durations are in ticks: 60 ticks are one
  second.
- Keep the names and `Version="1"` as they are. Save the file as UTF-8.
- A setting with a mistake gets its default. `/sy errors` names it. Until you correct the file and load the world again,
  you can't change settings in chat.
- `Director.MinSpawnDistance` and `Director.MaxSpawnDistance` belong together, and so do `Signals.IntervalSeconds` and
  `Signals.VisibleSeconds`. If one of a pair can't be used, both get their defaults. After an update, this can also happen
  if you have set only one of them and it doesn't fit the new default of the other. Then set both.
- **"Save As" in the pause menu takes the settings along,** with your changes in chat. If you save over another world,
  its settings are replaced too. The new world can't keep a colon in its name, as its folder has none: `Mars: Base`
  becomes `Mars Base`.
- **The game's backups and "Save As" in the Load Game menu don't include the file.** If you rename the world, or change
  between a local copy of the mod and the Workshop, Scrapyard also starts with a new file. Copy the old one into the new
  folder while the world is stopped. Do the same after "Save As" if your worlds are in subfolders of `Saves`.
- After an update, an old file still shows the old descriptions and defaults. A setting that you haven't set has the new
  default all the same, and `/sy settings` shows it. To get a fresh file, stop the world, move the old one away and load
  the world once. Then stop it again and put your values into the new file.

## Repair the settings

If Scrapyard was interrupted while it saved a change, `ScrapyardSettings.xml.bak` and `ScrapyardSettings.xml.pending`
can be left beside `ScrapyardSettings.xml`. Mostly Scrapyard repairs this by itself at the next load. If you still can't
change settings in chat:

1. Stop the world and make a copy of the files.
2. Correct `ScrapyardSettings.xml`. `ScrapyardSettings.xml.bak` has the settings from before the change, but it can be
   incomplete.
3. Remove `ScrapyardSettings.xml.pending`, and start the world.

If you remove both `ScrapyardSettings.xml` and `ScrapyardSettings.xml.pending` while the world is stopped, all settings
have their defaults again.

| Message in the log | What it means |
| --- | --- |
| `settings: restored verified backup` | The settings from before the change are back. Make the change again |
| `settings: cleared stale pending file` | Your settings are fine. Only a leftover file was removed |

## Settings worth knowing

- `Director.MaxCandidatesPerJob` (96): raise it, for example to 200, if clusters often find [no
  place](Logs-and-messages.md#messages-about-the-search-for-a-place). The search then takes longer, but it does no more
  work at once.
- `Director.PlansPerJob` (4): raise it to 8 if parts of clusters are often missing, such as the wagons of a train.
- `Spawn.StaticBurial` (0.5 m): raise it to sink buildings deeper. Keep it well below 2.5 m, or the ground comes up
  through the floors.
- `Spawn.PieceTimeoutTicks` (600): raise it on a slow server if the log often has `gave up on the spawn of …`.
- `Loot.ContainersPerTick` (25): set it to 0 to add no loot. What is already in the containers of a prefab stays.

If the server lags when a cluster appears, lower one of these. Everything then takes longer:

- `Spawn.SamplesPerTick` (500), if it lags during the search for a place, before the cluster is there.
- `Spawn.BlocksPerTick` (1000), if it lags while the grids spawn.
- `Loot.ContainersPerTick` (25), if it lags just after that. Don't go down to 0.
