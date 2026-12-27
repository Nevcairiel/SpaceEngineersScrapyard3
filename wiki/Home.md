# Home

Scrapyard is a mod for Space Engineers. It places abandoned farms, yards, hangars and wrecks on planets, around players
who travel there. The buildings and vehicles are in content mods, and anyone can make one.

## Where to begin

- **You run a world, or play alone:** [Install and set up](Install-and-set-up.md) shows how to add Scrapyard to your
  world and check that it works. [Clusters](Clusters.md) explains where clusters appear and how long they stay.
  [Commands](Commands.md) shows how to place one yourself.
- **You want to make your own content:** you need your prefabs and a few XML files that describe how they stand
  together. You don't have to write any scripts. [Start a content mod](Start-a-content-mod.md) begins with a small farm.
  [Try your content](Try-your-content.md) shows how to see it in the game. [Content elements](Content-elements.md) lists
  everything that you can write in a file.
- **Something looks wrong:** [Logs and messages](Logs-and-messages.md) explains Scrapyard's messages and what to do
  about them.

## Words

These pages use some words again and again:

- **A cluster** is one place that Scrapyard has put on a planet, with all its buildings and vehicles.
- **A grid** is one building or vehicle of a cluster, with everything on it. The parts that are joined to it by rotors,
  hinges, pistons or wheels are its **subgrids**.
- **A static grid** is a station, such as a building. All other grids, such as vehicles, are **dynamic grids**.
- **To spawn** means to appear in the world. Scrapyard spawns clusters and their grids.
- **A theme** and **a structure** are what a content mod describes. A theme is a whole cluster. A structure is one
  building or vehicle, together with everything that belongs to it.
- **The director** is the part of Scrapyard that places clusters by itself while players travel.
- **`Farm`** in the examples stands for the id of one of your themes, and `ScrapyardExample` for the id of its content
  mod.
- **A seed** is a number that decides everything random about a cluster, except its loot. The same seed gives the same
  choices again.
- **The server** is the computer that runs the world. This is a dedicated server, or the game of the player who hosts
  the world. If you play alone, it is your own game.
- **An admin** is a player with the rank Admin or Owner in the game. If you play alone or host the world, you are the
  Owner. Everything that starts with `/sy` is a command that an admin types into the game's chat.
- **A tick** is one step of the game. There are 60 ticks in a second at full simulation speed. On a slower server, a
  time in ticks takes longer.

Authors of content need a few more:

- **A prefab** is a file of the game with one or more grids. You make it in the game. A structure is a prefab with rules
  for how it stands on the ground.
- **A pool** is a list of structures. One of them is picked at random.
- **A slot** is a place for something else, inside or beside a structure. The grid that has the slot is the **parent**
  of what spawns there.
- **An anchor** is the main grid in the middle of a theme. The slots are around it.
