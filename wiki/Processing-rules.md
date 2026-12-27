# Processing rules

A [processing rule](Content-elements.md#processingrules) changes a prefab when it spawns. The file of the prefab stays
as it is:

```xml
<ProcessingRules Id="Harmless">
  <RemoveBlocks Type="Warhead" />
  <RemoveBlocks Name="DeleteThisBlock" />
  <ClearInventories Type="CargoContainer" />
</ProcessingRules>
```

This set removes all warheads and every block with the name `DeleteThisBlock`. It also empties all cargo containers.

- **To use a set,** write its id in `Processing` on a structure, a profile or `Defaults`. You can write several ids,
  with commas between them.
- **A structure with its own `Processing` doesn't get the sets of its profile or of `Defaults`.** So also list those
  that it still needs.
- **There are two kinds of rule,** [`RemoveBlocks`](Content-elements.md#removeblocks) and
  [`ClearInventories`](Content-elements.md#clearinventories). Both choose blocks by `Name`, `Type` and `Subtype`.
  Everything you write must match exactly, including upper and lower case.
- **`Type` and `Subtype`** are in the prefab file, in the element of the block. For example,
  `xsi:type="MyObjectBuilder_Warhead"` is `Type="Warhead"`, without `MyObjectBuilder_`. The subtype is its
  `<SubtypeName>`, which can be empty. For a block with an inventory, the [authoring
  tool](Loot-and-datapads.md#copy-a-block-selector) copies both.
- **`Name`** is the custom name that is saved in the prefab. A block that was never renamed has none. Use `Type` or
  `Subtype` for it.
- `<ClearInventories />` without any of the three empties every container of the grid, and also turrets, reactors and
  gas generators. The ammunition that is loaded in a gun stays in it.

**What happens with a mistake:**

- **With a mistake in a set, the whole set isn't used, and neither is any structure that needs it.** Otherwise the grids
  would keep blocks that they shouldn't have. These are the mistakes:
  - an unknown element or attribute,
  - a `RemoveBlocks` without `Name`, `Type` and `Subtype`,
  - a `ClearInventories` with one or more of the three, but all of them empty.
- **With a mistyped block type or name, only that rule does nothing.** The grid spawns with the block. For a type or
  subtype that the game doesn't have, you get a warning, so also read the warnings in `/sy errors`. For a wrong `Name`,
  you get none.

**Parts that nothing holds.** A removed block may be the only thing that holds a part of the grid. This part comes loose
as soon as the grid spawns:

- The largest part stays as the grid that was placed. Every other part becomes a grid of its own and keeps its owner.
- A part of a building stays static if it touches the ground, or ends at most about 10 cm above it. A part that hangs in
  the air falls and takes damage.
- The box and the height are still those of the whole grid, before anything comes loose.
- To keep the grid in one piece, don't remove that block. Or connect the part with another block in the prefab.

## Check what a prefab still does

A grid spawns with its devices as you saved them. Scrapyard doesn't stop or disarm anything. With power, an armed
warhead, a sensor, a timer or a turret works as soon as the grid spawns. If the owner is hostile, turrets shoot at
players. So a prefab can be a trap. Switch off or disarm such devices before you save the prefab, or remove them with a
rule.

**Projectors:** nobody counts as the player who built the blocks of a cluster, so they don't count for any block limits.
A projector on a wreck therefore ignores the block limits, even after a player has taken it over. If limits matter,
remove projectors with `<RemoveBlocks Type="Projector" />`.
