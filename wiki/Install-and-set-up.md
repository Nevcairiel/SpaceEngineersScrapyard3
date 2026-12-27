# Install and set up

## Install it

Add Scrapyard and at least one content mod to the mod list of your world. Scrapyard alone places nothing. You can also
add them to an existing world.

- The server and the players need the same version of Scrapyard. After an update, restart the server, and all players
  restart their game.
- A dedicated server only accepts mods from the Workshop. Local mods work in a world you play alone.

If you remove a content mod, its clusters stay in the world, but they have no signal any more.

## Set up the world

Turn these settings of the game off before you load the world with Scrapyard. When the world loads, Scrapyard writes a
warning into the log for each one that is on.

- Trash removal (`TrashRemovalEnabled`): the game can delete small loose grids of the clusters, such as wheelbarrows and
  barrels. You can leave it on if you accept that.
- Unsupported stations (`StationVoxelSupport`): a part that is cut off a building stays in the air.
- Selective physics updates (`EnableSelectivePhysicsUpdates`): vehicles and loose parts only settle when a player gets
  near.
- Reset ownership (`ResetOwnership`): all clusters lose their owner while the world loads. The game then turns it off by
  itself, but only a backup brings the owners back.

## Check that it works

Load the world and go to a planet. The Earth-like planet suits most content.

1. Type `/sy errors` into the chat. It should answer `No errors or warnings.` Otherwise the list goes into your
   clipboard. Most of it is for the author of the content.
2. A cluster should spawn within a minute or two, at least 2.5 km away. `/sy clusters` shows where. You can also [place
   one yourself](Commands.md#place-a-cluster).

If the commands don't work, search [the game's log](Logs-and-messages.md#logs) for `MOD_ERROR` and `MOD_CRITICAL_ERROR`.
Download the mod that is named there again. If that doesn't help, report these lines on its Workshop page.

If no cluster spawns, use `/sy content`. If it lists no mod, the content mod is missing. `/sy director` shows [what the
director is waiting for](Commands.md#read-the-directors-status), and `/sy diagnostics` why the last attempt failed. The
content may also have nothing for this planet.
