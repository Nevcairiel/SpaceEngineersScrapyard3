# Install and set up

## Install it

Add Scrapyard and at least one content mod to the mod list of your world. Scrapyard alone places nothing. You can also
add them to an existing world.

- The server and the players need the same version of Scrapyard. After an update, restart the server and the game.
- A dedicated server only accepts mods from the Workshop. Local mods work in a world you play alone.

To check that it works, load the world and go to a planet:

1. `/sy errors` should answer `No errors or warnings.` If it lists any, most are for the author of the content.
2. A cluster should spawn within a minute or two, at least 2.5 km away. `/sy clusters` shows where. You can also [place
   one yourself](Commands.md#place-a-cluster).

If the commands don't work, search the game's log for `MOD_ERROR` and `MOD_CRITICAL_ERROR`. Download the mod that is
named there again. If that doesn't help, report these lines on its Workshop page.

If no cluster spawns, search the log for the line `Scrapyard content: 2 mods, 12 structures, …`. If it counts no mods,
the content mod is missing. `/sy director` shows [what the director is waiting
for](Commands.md#read-the-directors-status).

## Set up the world

Turn these settings of the game off. When the world loads, Scrapyard writes a warning into the log for each one that is
on.

- Trash removal (`TrashRemovalEnabled`): the game can delete small dynamic grids of the clusters, such as wheelbarrows
  and barrels. You can leave it on if you accept that.
- Unsupported stations (`StationVoxelSupport`): a part that is cut off a building stays in the air.
- Selective physics updates (`EnableSelectivePhysicsUpdates`): dynamic grids only settle when a player gets near.
- Reset ownership (`ResetOwnership`): all clusters lose their owner while the world loads. The game then turns it off by
  itself, but only a backup brings the owners back.
