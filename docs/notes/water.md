# Water

What the water mod does and how other mods reach it. What Scrapyard is to do with it is in the design, under [Not
built](../Design.md#12-not-built).

*Read* means read in the source of the mod (Workshop item 2200451495, API version 22). Nothing here was tested in the
game.

- [The API file](#the-api-file)
- [Where the water is](#where-the-water-is)
- [What it does to a grid](#what-it-does-to-a-grid)

## The API file

[`WaterModAPI.cs`](../../mods/ScrapyardCore/Data/Scripts/Scrapyard/Vendor/WaterModAPI.cs) is the client that the
water mod offers to other mods, copied unchanged from
[SE-Water](https://github.com/jakariamods/SE-Water/blob/master/API/WaterModAPI.cs). Update it by copying it again. It is
not under Scrapyard's license, and its repository names none.

All of this is read:

- **It is a session component of its own** and registers itself in `LoadData`, on the server and on clients. Nothing
  has to start it.
- **The methods come once,** in `BeforeStart` of the water mod. They can come after our own `BeforeStart`. The water of
  a saved world is also set up there, so ask when the answer is needed and not at the start.
- **Ask `Registered` before anything else.** The end of a session clears it, but not the methods. They are static, so
  after a session with the water mod they would still answer from that one.
- **Ask `HasWater` before anything about a planet.** Of a planet without water most other methods throw, among them
  `GetPhysical`, `GetDepth` and `GetClosestSurfacePoint`. An admin can add and remove water at any time (`/wcreate`).
- **`GetDepth` is negative under water** and positive above it, though its comment says "the depth the position is
  underwater".

## Where the water is

All of this is read.

- **The water of a planet is a ball around its centre.** Its radius is `MyPlanet.MinimumRadius` times the setting
  `Radius`, which is 1 by default and which an admin can set from 0.1 to 1.75 (`/wradius`). So the mod knows no lakes at
  different heights, and all ground below that radius counts as under water, also a dry pit.
- **`GetPhysical` gives the centre, the radius, and the radius less and plus the waves and the tide.** So the height of
  the water needs one call for a planet and not one for each point.
- **`IsUnderwater`, `GetDepth` and `GetClosestSurfacePoint` have the waves and the tide of the moment in them.** By
  default that is 1 m of waves and 2 m of tide to each side. So the surface can be 6 m higher later than it is now.
- **Weather makes the waves higher,** up to 5 times in a thunderstorm. The limits of `GetPhysical` leave that out.

## What it does to a grid

All of this is read.

- **Only a dynamic grid floats or drifts.** Buoyancy comes from the volume of its blocks, so whether it floats depends
  on its build.
- **It lifts whatever displaces more than it weighs.** That goes by the volume of each block below the surface, so a
  wreck with empty containers or tanks can rise from the sea floor.
- **Blocks can be crushed from a depth on,** also those of a static grid. Plain blocks take 4014 kPa and heavy armour
  6021 kPa, which is about 400 and 600 m at 1 g. The mod gives these limits to blocks that its `WaterConfig.xml` doesn't
  name, but none to blocks with a function.
- **Some blocks are switched off under water,** such as solar panels, most thrusters and turrets.
