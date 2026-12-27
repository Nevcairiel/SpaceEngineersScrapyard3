# All commands

<!-- Made from the catalogue of the commands by projects/ContentSchema. Don't edit it here. -->

Every command with all its options, in the order of `/sy help`. Only admins can use them. [Commands](Commands.md) explains what you use them for.

- You can leave out everything in `[ ]`. If there is a `|`, choose one of the words beside it. Don't type the brackets `[ ]` and `( )` or the `|`. Replace everything in `< >` with your own value, also a word in `[ ]` that the table shows in `< >`.
- Leave a space after `/sy`. Upper and lower case don't matter in the words of a command, but they matter in ids. Put a value with spaces in double quotes. A word in quotes is always a value, never a word of the command.
- **A place as numbers:** Three numbers x y z with spaces between them. They can have a decimal point and an exponent, such as 3e3.
- **A place as a GPS entry:** A GPS entry as the game copies it: `GPS:name:x:y:z:` with GPS in capitals. The name can have spaces. The numbers can't have an exponent. The colour at the end isn't needed.

## /sy help

Lists all commands. Only you see the list.

```text
/sy [help]
```

Examples:

```text
/sy
/sy help
```

## /sy spawn

Places a cluster around a random player, as the director would. Nobody has to travel or wait for it, and it also works while the director is off. You only get an answer if something goes wrong.

```text
/sy spawn
```

Examples:

```text
/sy spawn
```

## /sy theme

Places a whole cluster from a theme. The answer has everything you need to place the same cluster again.

```text
/sy theme <id> [seed <n>] [here | at <place>]
```

- You can write everything after the first value in any order.

| Word or value | What it does | If left out |
| --- | --- | --- |
| `<id>` | The id from the list of `/sy content`. The part after the / is enough, unless two mods have the same id. Put it in double quotes if it has a space or is a word that the commands use, such as seed, here or at. | Required. |
| `seed <n>` | Repeats the random choices, such as which shed spawns and where. A whole number, which can be negative. | The choices are new each time. |
| `here` | Ahead of you, in the direction your character or your seat faces. | Ahead of you, the same as here. |
| `at <place>` | A place on a planet: three numbers, or a GPS entry that you copied in the game. | Ahead of you, the same as here. |

Examples:

```text
/sy theme Farm
/sy theme ScrapyardExample/Farm seed +110 here
/sy theme Farm at 1.5 -2 3e3 seed -7
/sy theme Farm at GPS:Field:1:2:3:
```

## /sy structure

Places a single structure with everything that belongs to it. Its owner is the faction in Defaults of its mod.

```text
/sy structure <id> [seed <n>] [here | at <place>]
```

- You can write everything after the first value in any order.

| Word or value | What it does | If left out |
| --- | --- | --- |
| `<id>` | The id from the list of `/sy content`. The part after the / is enough, unless two mods have the same id. Put it in double quotes if it has a space or is a word that the commands use, such as seed, here or at. | Required. |
| `seed <n>` | Repeats the random choices, such as which shed spawns and where. A whole number, which can be negative. | The choices are new each time. |
| `here` | Ahead of you, in the direction your character or your seat faces. | Ahead of you, the same as here. |
| `at <place>` | A place on a planet: three numbers, or a GPS entry that you copied in the game. | Ahead of you, the same as here. |

Examples:

```text
/sy structure "(NPC-SY) Hangar #01"
/sy structure Shed here seed 5
/sy structure Shed at 1 2 3
/sy structure Shed seed 0 at GPS:Site:1:2:3:
```

## /sy repeat

Places a cluster from the list again. It uses the same theme or structure and the same seed. The loot is random each time.

```text
/sy repeat <cluster id> [here | at <place>]
```

| Word or value | What it does | If left out |
| --- | --- | --- |
| `<cluster id>` | The number of the cluster in `/sy clusters`, without the #. | Required. |
| `here` | Ahead of you, in the direction your character or your seat faces. | The place of the old cluster, even if that is still there. |
| `at <place>` | A place on a planet: three numbers, or a GPS entry that you copied in the game. | The place of the old cluster, even if that is still there. |

Examples:

```text
/sy repeat 7
/sy repeat 7 here
/sy repeat 7 at 1 2 3
/sy repeat 7 at GPS:Site:1:2:3:
```

## /sy clusters

Lists the clusters around you, the nearest first and at most ten. The first line counts all clusters within this distance. If you have no position in the world, for example while you are dead, you get the oldest ones without distances.

```text
/sy clusters [within <metres>]
```

| Word or value | What it does | If left out |
| --- | --- | --- |
| `within <metres>` | How far to look. More than 0. | 10000 m. |

Examples:

```text
/sy clusters
/sy clusters within 2500.5
```

## /sy director

Shows your status with the director, or switches it on or off. The switch counts until the next restart. The saved setting Director.Enabled doesn't change.

```text
/sy director [on | off]
```

| Word or value | What it does | If left out |
| --- | --- | --- |
| `on` | Switches the director on until the next restart. | It shows the status. |
| `off` | Switches the director off until the next restart. | It shows the status. |

Examples:

```text
/sy director
/sy director on
/sy director off
```

## /sy settings

Shows the settings of the world, or changes one. The answer tells you from when a new value counts.

```text
/sy settings [group]
/sy settings <key> [value]
/sy settings reset <key>
```

- The answer goes into your clipboard for `/sy settings [group]`.

| Word or value | What it does | If left out |
| --- | --- | --- |
| `<group>` | A group of settings, such as Director. Upper and lower case don't matter. | All groups. |
| `<key>` | The full name of a setting, such as Director.Enabled. Upper and lower case don't matter. | Required. |
| `<value>` | The new value. The setting says what it accepts. | It shows the setting. |
| `reset` | Takes the setting out of the file, so that its default is used again. | Required. |

Examples:

```text
/sy settings
/sy settings Director
/sy settings Director.Enabled
/sy settings Spawn.SamplesPerTick 497
/sy settings reset Director.Enabled
```

## /sy diagnostics

Copies a report on the running server, with all players and themes.

```text
/sy diagnostics
```

- `/sy diag` does the same.
- The answer goes into your clipboard.

Examples:

```text
/sy diagnostics
/sy diag
```

## /sy content

Copies a list of the content mods, with the ids of everything they define. What isn't used because of a mistake is marked with REJECTED.

```text
/sy content
```

- The answer goes into your clipboard.

Examples:

```text
/sy content
```

## /sy errors

Copies what is wrong with the content and the settings, if there is anything.

```text
/sy errors
```

- The answer goes into your clipboard.

Examples:

```text
/sy errors
```

## /sy debug

Switches more detail in the log on or off. It works at once and is saved as Logging.Debug.

```text
/sy debug (on | off)
```

| Word or value | What it does | If left out |
| --- | --- | --- |
| `on` | Writes more detail into the log. | Required. |
| `off` | Goes back to the normal log. | Required. |

Examples:

```text
/sy debug on
/sy debug off
```

## /sy show

Copies a theme, a structure, a pool or a single slot, as Scrapyard uses it. The report has all its values, and where each value is from. For authors of content.

```text
/sy show (theme | structure | pool) <id>
/sy show slot theme <id> (anchor | <number>)
/sy show slot structure <id> <number>
```

- The answer goes into your clipboard.

| Word or value | What it does | If left out |
| --- | --- | --- |
| `theme` | A theme. | Required. |
| `structure` | A structure. | Required. |
| `pool` | A named pool. | Required. |
| `<id>` | The id from the list of `/sy content`. The part after the / is enough, unless two mods have the same id. Put it in double quotes if it has a space or is a word that the commands use, such as seed, here or at. | Required. |
| `slot` | A single slot of a theme or a structure. | Required. |
| `anchor` | The anchor of the theme. | Required. |
| `<number>` | The number of the slot. The first slot is 1. Only slots that are in use are counted. | Required. |

Examples:

```text
/sy show theme Farm
/sy show structure Shed
/sy show pool Clutter
/sy show slot theme Farm anchor
/sy show slot theme Farm 1
/sy show slot structure Shed 1
```

## /sy tool

Gives you the SY Authoring Tool. It is put into the inventory of your character, which needs room for it. For authors of content.

```text
/sy tool
```

Examples:

```text
/sy tool
```

## /sy measure

Measures where one build stands beside another. First aim at the parent and select it. Then aim at the other build and measure it. If a pin is possible, it is copied. For authors of content.

```text
/sy measure parent [as <structure>]
/sy measure [ground | fixed] [as <structure>]
/sy measure clear
```

- The answer goes into your clipboard for `/sy measure [ground | fixed] [as <structure>]`.

| Word or value | What it does | If left out |
| --- | --- | --- |
| `parent` | Selects the build you aim at as the parent. | Required. |
| `as <structure>` | Uses the pivot and the facing of this structure. | A grid that Scrapyard has placed uses its own structure. Any other build is measured as it stands. |
| `ground` | Gives a pin to the ground. | It depends on what the build stands on. |
| `fixed` | Gives a plain pin with the full position. A tilt of up to 1 degree is left out. | It depends on what the build stands on. |
| `clear` | Forgets the parent. | Required. |

Examples:

```text
/sy measure parent
/sy measure
/sy measure fixed as A/B
/sy measure ground
/sy measure clear
```

## /sy ground

Shows how a grid would stand on the ground with another GroundOffset. Aim at the grid. Nothing in the world changes. For authors of content.

```text
/sy ground [metres]
/sy ground copy
/sy ground clear
```

- The answer goes into your clipboard for `/sy ground copy`.

| Word or value | What it does | If left out |
| --- | --- | --- |
| `<metres>` | The GroundOffset to try. | The offset in use now. |
| `copy` | Checks the offset you see and copies it. | Required. |
| `clear` | Ends the preview. | Required. |

Examples:

```text
/sy ground
/sy ground -1.75
/sy ground copy
/sy ground clear
```

## /sy loot

Shows which blocks loot rules would fill. Aim at the build. The inventories don't change. For authors of content.

```text
/sy loot inspect
/sy loot preview [rules]
/sy loot overlaps [rules]
/sy loot clear
```

- The answer goes into your clipboard for `/sy loot inspect`.

| Word or value | What it does | If left out |
| --- | --- | --- |
| `inspect` | Copies the Block element for the block you aim at. | Required. |
| `preview` | Shows all blocks with an inventory, and which rules match them. | Required. |
| `<rules>` | The id of a set of loot rules. Only for a build that Scrapyard hasn't placed. | A grid that Scrapyard has placed uses its own rules. For any other build you must name a set. |
| `overlaps` | Shows only the blocks that two or more rules match. | Required. |
| `clear` | Ends the preview. | Required. |

Examples:

```text
/sy loot inspect
/sy loot preview A/B
/sy loot overlaps
/sy loot clear
```
