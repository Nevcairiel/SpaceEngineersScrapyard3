# Try your content

## Inspect a loaded world

`/sy errors` lists what is wrong in your files, with the file and what to do. `/sy content` lists everything that you
have defined, and marks what isn't used with `REJECTED`. Both go into your clipboard.

Begin with the first error, because one mistake can cause others:

- Mostly only the smallest part around a mistake isn't used, such as an entry, a slot or a rule. Everything that needs
  it isn't used either.
- With a mistake in `Defaults` or in the first element of the manifest, nothing from your mod is used.
- With a mistake in a set of [processing rules](Processing-rules.md), no structure that uses the set spawns.
- If a slot names a profile that isn't there, its parent isn't used either. With `Required="false"` on the slot itself,
  the parent stays.
- Missing loot or datapads affect nothing else.

`/sy show theme Farm` shows a theme with all its values, and where each is from. It also works for a `structure`, a
`pool` and a single slot, such as `/sy show slot structure "My Hangar" 1`.

```text
MaxHeightVariation  3 m  [Direct MyMod/Station]  replaces 2 m
```

Here the structure itself has 3 m, instead of the 2 m from its profile.

| In the brackets | Where the value is from |
| --- | --- |
| `Direct` | The item itself |
| `Profile` | Its profile |
| `PoolProfile` | The profile of its pool |
| `ModDefaults` | `Defaults` in the manifest |
| `Extension` | Something that was added with `Mode="Extend"` |
| `built-in` | None of your files |

`[path withheld]` hides a text that looks like a path, such as `Fuel / Water`. Your content isn't affected.

## Place it

- `/sy theme Farm` places a whole cluster ahead of you.
- `/sy theme Farm seed 110` repeats the random choices of an earlier one. The seed is in its answer. For the same
  cluster, also use the place from the answer, after you have removed the old one.
- `/sy structure "My Hangar"` places a single structure.

[Place a cluster](Commands.md#place-a-cluster) explains more. For `/sy structure`, your mod needs an `Owner` in
`Defaults`.

`not placed: …` says why the place doesn't work:

| The answer has | What to do |
| --- | --- |
| `the theme '…' is not for this planet (…), or its anchor has nothing to give here` | The [conditions](Themes.md#where-a-theme-may-appear) don't allow this planet. Commands follow them too |
| `height variation … m over MaxHeightVariation … m` | Try a flatter place, or [raise the limit](Structures.md#how-even-the-ground-must-be) if the grid allows it |
| `slope …° over MaxSlope …°` | Try a flatter place, or raise `MaxSlope` |
| `the ground under it would take … terrain samples, more than the 100000 …` | Mostly there is a wrong number in the `Footprint` |
| `the spacing of … m to its parent is over its largest Distance of … m` | Lower the `Spacing` or raise the `Distance` |

The reason can also be a `Required` slot that found no room.

## See it spawn by itself

`/sy spawn` picks a random theme and place, like the director. Repeat it in a world with only your content mod, on a
planet that fits. If the area is full, travel on. `/sy diagnostics` then shows for each theme how often it was placed
and tried since the world was loaded:

```text
Themes (spawns/attempts): Farm (MyMod) 1 of 6
```

If yours is rarely placed, look at the [reasons](Logs-and-messages.md#messages-about-the-search-for-a-place). Mostly its
anchor [finds no even ground](Structures.md#how-even-the-ground-must-be), or a `Required` slot finds no room.

## When a changed prefab is ignored

The game reads the `.sbcB5` file beside a prefab, not the `.sbc` file. Delete the `.sbcB5` after you edit a prefab file,
and load the world again.

| Reason in the answer | What to do |
| --- | --- |
| `the prefab '…' is not as it was measured at load` | The prefab was changed while the world was running, or by another mod. Load the world again. If it stays, use a copy of the prefab with another name |

## What loads without a warning and still doesn't work

- a `MaxSlope` of [30° or more](Structures.md#how-even-the-ground-must-be),
- a [`Spacing` that is larger than the largest `Distance`](Pools-and-slots.md#keep-grids-apart),
- a scattered slot on a grid inside a building,
- a `Required` slot after optional ones, which can take its room,
- a mistyped planet in [`Conditions`](Themes.md#where-a-theme-may-appear),
- a [loot rule](Loot-and-datapads.md#what-ends-up-in-a-container) for a block without an inventory,
- a wrong `Name` in a [processing rule](Processing-rules.md).
