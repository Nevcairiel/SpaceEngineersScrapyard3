# Install and set up

## Install it

Your world needs two kinds of mods: Scrapyard itself, and at least one content mod made for it. The buildings and
vehicles are in the content mods, so Scrapyard alone places nothing.

- **The server and the players need the same version.** Players download it from the Workshop when they join. A
  dedicated server gets a new version when it restarts. If a player still has the old version, they leave, restart the
  game and join again. The game doesn't show the version of a mod, so restart both if you aren't sure.
- **You can add it to an existing world.** The first cluster spawns just as in a new world. The order of the mods in the
  list only matters if the same content mod is [there twice](Logs-and-messages.md#messages-about-content).
- **A dedicated server can't use local mods.** These are mods that are only on your own disk. The game refuses every mod
  without a Workshop id ("Local mods are not allowed in multiplayer"). So Scrapyard and each content mod must be in the
  world's mod list as Workshop items. In a world you play alone, you can also use mods from the folder
  `%AppData%\SpaceEngineers\Mods`.
- **If changes to a world seem to do nothing,** look at `IgnoreLastSession` in `SpaceEngineers-Dedicated.cfg`. Unless it
  is `true`, a dedicated server loads the world it ran last, not the one in `LoadWorld`.
- **If the scripts of a mod don't compile or load,** the game's log has `MOD_ERROR: <mod name>` or
  `MOD_CRITICAL_ERROR: <mod name>`, followed by the reason. Scrapyard can't report this itself, because it isn't running
  then. Download the mod again. If that doesn't help, report it with these lines on the Workshop page of that mod.

**Check that it works:**

1. Load the world. Look in the game's log for a line such as `Scrapyard content: 2 mods, 12 structures, … 0 errors`. It
   counts the content mods that were found, without Scrapyard itself. If it counts none, check the mod list of the
   world. If the line is missing, look for `MOD_ERROR` as described above.
2. As an admin, type `/sy errors` into the chat. The answer should be `No errors or warnings.` If it lists any, most of
   them are for the author of the content.
3. Go to a planet. A cluster should spawn [within a minute or two](Commands.md#read-the-directors-status). It is at
   least 2.5 km away, so you don't see it from where you stand. `/sy clusters` shows its distance and direction.
4. You can also [place one yourself](Commands.md#place-a-cluster). `/sy content` gives you the ids of the themes.

## Set up the world

Four settings of the game matter. Scrapyard checks them when the world loads, and writes a warning into the log for each
one that is wrong.

| Setting of the game | Set it to | What happens otherwise |
| --- | --- | --- |
| Trash removal (`TrashRemovalEnabled`) | off | The game may delete grids of the clusters. With its default values it deletes small dynamic grids, such as wheelbarrows and barrels. These are grids without power that have fewer than 20 blocks and are more than 500 m from every player. If you need trash removal for what players leave behind, you can leave it on and accept that loss |
| Unsupported stations (`StationVoxelSupport`) | off | A part that is cut off a building stays in the air |
| Selective physics updates (`EnableSelectivePhysicsUpdates`) | off | A dedicated server doesn't move grids that are far from every player. Dynamic grids settle only when somebody gets near |
| Reset ownership (`ResetOwnership`) | off | Every grid loses its owner while the world loads, also the grids of the clusters |

"Reset ownership" works for one load, and the game then turns it off by itself. So this warning only tells you that it
has already happened. Clusters that spawn later keep their owners. Only a backup of the world brings the lost owners
back. A cluster that lost its owners stays in the list until its grids are claimed, broken apart or removed.

**While nobody is on a dedicated server,** the game stops the world if `PauseGameWhenEmpty` is on. Scrapyard stops with
it: no cluster spawns, no container is filled, and no time passes. Everything continues when somebody joins.
