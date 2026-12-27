# Try your content

## Inspect a loaded world

After the world has loaded, two commands show what Scrapyard has read:

- `/sy errors` lists what is wrong. If there is nothing to list, it answers `No errors or warnings.` in the chat.
- `/sy content` lists everything that is in use, together with what other mods have added. A pool that is an entry
  counts as one entry. A slot with a range as its `Count` counts as one slot.

Both are for admins. They put their text into the clipboard, so paste it into a text editor.

How to read the errors:

- **Each error names the mod, the file and what to do.** If you add something to a pool of another mod, the error names
  your mod.
- **Begin with the first error.** If something isn't used, everything that needs it isn't used either, and each has its
  own message. So one mistake can cause several errors. Only missing loot and missing datapads don't affect anything
  else: the structure is still used, but it gets none.
- **With an unknown name, only the smallest part around it isn't used,** such as the entry, the slot or the rule.
  Correct this name first and load the world again. Scrapyard doesn't tell you what else is missing in that part,
  because you may have written it under the wrong name.
- **Some mistakes affect much more:**
  - If the `Profile` of a slot can't be found, the slot counts as `Required`, because the profile might say so. Its
    parent then isn't used either, and this can go up to the whole theme. If the parent can do without the slot, write
    `Required="false"` on the slot itself to avoid this.
  - With a mistake in a set of [processing rules](Processing-rules.md), the whole set isn't used, and neither is any
    structure that needs it.
  - With a mistake in `Defaults` or in the first element of the manifest, nothing from your mod is used. A mistake in
    the `Signal` of `Defaults` doesn't have this effect.
- **With a warning, only the thing that it names is affected.** Read the warnings too. Mostly they mean that something
  of yours never spawns or does nothing.

**`/sy show theme Farm`** shows a theme with all its values, and where each value is from. You can also use it for a
`structure`, a `pool` or a single slot. A line looks like this:

```text
MaxHeightVariation  3 m  [Direct MyMod/Station]  replaces 2 m
```

Here, the structure itself has 3 m. This replaces the 2 m from its profile. If you change the profile, this structure
still has its 3 m. The brackets show where a value is from:

| In the brackets | Where the value is |
| --- | --- |
| `Direct` | In the item itself |
| `Profile` | In the profile that the item names |
| `PoolProfile` | In the profile that its pool names |
| `ModDefaults` | In `Defaults` of the manifest |
| `Extension` | In something that another mod adds, or that you add |
| `built-in` | In none of your files. It is the built-in value |

- `/sy show slot theme Farm anchor` shows only the anchor. `/sy show slot structure "My Hangar" 1` shows the first slot
  of a structure. Only slots that are in use are counted. So if one isn't used because of a mistake, the numbers change.
- A weight with `[sum of the pool]` belongs to [an entry for a pool, without a `Weight` of its
  own](Pools-and-slots.md#pools). It is lower on a planet where some entries of that pool aren't allowed.
- **`[path withheld]`** is shown instead of a text of yours that looks like a path on a disk or a web address, such as a
  label like `Fuel / Water`. The report hides such texts, because people post reports in public. In the game, your text
  is used as you wrote it.
- You can't show profiles, loot rules, processing rules and datapads in this way. `/sy content` lists them with the
  number of their rules or texts. The report of a structure names those that it uses.

## Place it

`/sy theme Farm` places a whole cluster ahead of you. `/sy structure "My Hangar"` places a single structure with
everything that belongs to it. You can add a seed and a place to both:

```text
/sy theme <id> [seed <number>] [at <place>]
/sy theme Farm seed 110 at GPS:Field:-45123.5:14700.25:-2160.125:
```

The place must be on a planet. Write three numbers, `<x> <y> <z>`, or paste a GPS entry that you copied in the game.
[Place a cluster](Commands.md#place-a-cluster) explains both commands.

- **For `/sy structure`, your mod needs an `Owner` in `Defaults`.** Without a theme, Scrapyard can't find the faction in
  any other place.
- The answer has the seed. This is a number that decides all random choices. With `seed <number>` you get the same
  choices again, for example to look at a mistake once more.
- **To try again,** remove what you placed. Turn on the creative tools on the admin screen (Alt + F10), aim at each grid
  and press Ctrl + X. You can also go a few hundred metres further. If you test a lot, it is faster to load a save from
  before.
- **`not placed: …`** says why this place doesn't work:

| The answer has | What to do |
| --- | --- |
| `the theme '…' is not for this planet (…), or its anchor has nothing to give here` | The [conditions](Themes.md#where-a-theme-may-appear) of the theme, or of everything its anchor can be, don't allow this planet. Commands follow the conditions too. Go to another planet, or change them |
| `height variation … m over MaxHeightVariation … m` | The ground is too uneven there. Try a flatter place. Or raise the limit if the grid allows it |
| `slope …° over MaxSlope …°` | The ground is too steep. Try a flatter place, or raise `MaxSlope` |
| `the ground under it would take … terrain samples, more than the 100000 …` | The grid is far too large. Mostly there is a wrong number in its `Footprint` |
| `the spacing of … m to its parent is over its largest Distance of … m` | The grid can never stand there. Lower the `Spacing`, or raise the upper end of `Distance` |

You can also get such an answer if a `Required` slot of the anchor found no room. The numbers are from the last try.

## See it spawn by itself

A command places the theme you name, no matter what its `Weight` is. To check that it also spawns by itself:

1. Make a new world with only your content mod, and go to a planet that your
   [conditions](Themes.md#where-a-theme-may-appear) allow. `/sy director` must answer `Director on`. If it doesn't, use
   `/sy director on`.
2. The first cluster spawns within about a minute. `/sy clusters` lists it with its theme, distance and direction.
3. To get the next one, travel 6 km. It spawns with a chance of 60 %, and at least two minutes after the last one. In
   your test world you can make this faster: type `/sy settings Director.SpawnChancePerTrigger 1` and
   `/sy settings Director.TravelDistanceTrigger 1000`, and load the world again.
4. You don't have to wait at all with [`/sy spawn`](Commands.md#place-a-cluster-around-a-random-player). It picks a
   theme and a place as the director does, but without travel and chance. Type it again as soon as the cluster is
   complete.
5. `/sy diagnostics` shows how often Scrapyard has tried and placed each theme. If yours is tried but rarely or never
   placed, its anchor [finds no even ground](Structures.md#how-even-the-ground-must-be).

## When a changed prefab is ignored

The game keeps a copy of each prefab file next to it, with the ending `.sbcB5`. From then on it only reads this copy,
and doesn't notice that you changed the `.sbc` file. So after you edit a prefab file, delete the `.sbcB5` file beside it
and load the world again.

If a grid doesn't spawn, you can find this reason in the answer or in the [world log](Logs-and-messages.md#logs):

| Reason | What it means and what to do |
| --- | --- |
| `the prefab '…' is not as it was measured at load` | The prefab now has other grids, or another number of blocks, than when the world was loaded. So the structure isn't placed. Either somebody changed the file while the world was running, or another mod changed the prefab. Load the world again. If it happens again, use a copy of the prefab with another name |

## What loads without a warning and still doesn't work

You get no warning for these mistakes:

- a `MaxSlope` of [30° or more](Structures.md#how-even-the-ground-must-be),
- a scattered slot with a [`Spacing` that is larger than its largest `Distance`](Pools-and-slots.md#keep-grids-apart),
- a scattered slot on a grid that is itself pinned inside a building, unless its `Distance` reaches outside,
- a `Required` slot after optional ones, which can take its room,
- a mistyped name of a planet in [`Conditions`](Themes.md#where-a-theme-may-appear),
- a [loot rule](Loot-and-datapads.md#what-ends-up-in-a-container) for a block that has no inventory,
- a wrong `Name` in a [processing rule](Processing-rules.md).
