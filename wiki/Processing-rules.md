# Processing rules

[Processing rules](Content-elements.md#processingrules) change a prefab when it spawns, without a change to its file:

```xml
<ProcessingRules Id="Harmless">
  <RemoveBlocks Type="Warhead" />                               <!-- all warheads -->
  <RemoveBlocks Type="CargoContainer" Subtype="LargeBlockLockers" />
  <RemoveBlocks Name="DeleteThisBlock" />                       <!-- by its name in the terminal -->
  <ClearInventories Type="CargoContainer" />                    <!-- empties all cargo containers -->
</ProcessingRules>

<Structure Prefab="Old Fort" Processing="Harmless" />
```

- `Processing` can be on a structure, a profile or `Defaults`. It can name several sets, with commas between them. A
  structure with its own doesn't get those from its profile or `Defaults`.
- For `Type` and `Subtype`, look at the block in the prefab file. `xsi:type="MyObjectBuilder_Warhead"` is
  `Type="Warhead"`, and the subtype is its `<SubtypeName>`. Upper and lower case matter. For a block with an inventory,
  the [authoring tool](Loot-and-datapads.md#copy-a-block-selector) copies both.
- `Name` only works for blocks that you have renamed.
- `<ClearInventories />` empties all containers of the grid, and also turrets, reactors and gas generators.

A mistake in a set also affects the structures that use it. They don't spawn, because they would still have the blocks
that you wanted to remove. If only a `Type` or `Name` is mistyped, the grid spawns with the block. You get a warning for
a wrong `Type`, but none for a wrong `Name`.

If you remove a block that held a part of the grid, this part breaks off when the grid spawns. Parts in the air fall
down.

## Check what a prefab still does

Everything in a prefab works as soon as it spawns: turrets, armed warheads, timers and sensors. Remove what you don't
want, or switch it off before you save the prefab.

Projectors ignore the block limits of a player who takes the grid over. Remove them if limits matter:

```xml
<ProcessingRules Id="NoProjectors">
  <RemoveBlocks Type="Projector" />
</ProcessingRules>
```
