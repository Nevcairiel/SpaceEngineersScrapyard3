# Themes

A [theme](Content-elements.md#theme) is a whole place, with an anchor in the middle and slots around it:

```xml
<Theme Id="Farm" Weight="2">
  <Anchor Ref="FarmAnchors" />
  <Slot Ref="Clutter" Required="true"><Scatter Distance="5-10" /></Slot>
  <Slot Ref="Clutter" Count="0-3" Spacing="4"><Scatter Distance="15-30" /></Slot>
</Theme>
```

- **`Weight`** is how often the theme spawns, compared with all other themes that fit the planet. This includes the
  themes of other mods.
- **`Owner`** is the tag of [the faction](Start-a-content-mod.md#ship-a-faction-for-your-clusters). Mostly you write it
  in `Defaults`.
- **`Loot`** is the loot for its grids. You can also write it in `Defaults`.
- **[`Anchor`](Content-elements.md#anchor)** is like a slot, but without a placement and without a `Yaw`. It stands at
  the chosen place and faces a random direction.
  - It must always spawn. So its pool can't have a `NothingWeight`, and neither can a pool inside that pool.
  - For the same reason, its `Chance` can't be below 1 and its `Count` can't start at 0. This is also true for values
    from a profile.
- **An anchor can be a line,** such as `<Anchor Ref="Tracks" Count="10-20"><Line /></Anchor>`.
  - This `Line` can't have a `Distance`, `Offset`, `Yaw` or `FaceParent`.
  - The first grid is the middle of the cluster, so the other slots are placed around that end of the line.
  - Here a `NothingWeight` is allowed. It leaves holes in the line.

## Where a theme may appear

With [`Conditions`](Content-elements.md#conditions) you choose the planets. You can write them in `Defaults`, a theme,
an anchor, a slot or an entry of a pool:

```xml
<Conditions>
  <Atmosphere>Required</Atmosphere>
  <Planets Allowed="EarthLike, Mars" />
</Conditions>
```

- **[`Atmosphere`](Content-elements.md#atmosphere)** is `Required`, `Forbidden` or `Any`.
- **[`Planets`](Content-elements.md#planets)** has `Allowed`, `Blocked` or both, with commas between the names. If a
  planet is in both, it is blocked.
- **The name of a planet** is the name of its kind, not the one that a player gave it.
  - The planets of the game are `EarthLike`, `Mars`, `Alien`, `Pertam`, `Triton`, `Moon`, `Europa` and `Titan`.
  - For a planet from a mod, it is the `SubtypeId` of its `PlanetGeneratorDefinition`. You find it in an `.sbc` file in
    the `Data` folder of that mod.
  - **You get no warning for a mistyped name.** It just fits no planet.
- Without conditions, a theme can spawn on every planet. Clusters only spawn on planets, never in space.
- **`Conditions` in a theme replace all of those in `Defaults`.** For example, `Defaults` require an atmosphere, and
  your theme only names planets. Then the atmosphere isn't required for this theme any more, so write it again.
  `<Conditions />` allows every planet.
- Conditions of a slot or an entry don't replace those of the theme. Both must fit the planet.

## The marker of a theme

If the admin has turned signals on, a cluster that nobody has visited yet shows a marker on the HUD. With
[`Signal`](Content-elements.md#signal) you choose whether the clusters of a theme have a marker, and how it looks:

```xml
<Signal Enabled="true" Label="Old yard" Colour="#C98B4A" />
```

- `Enabled` is `true` or `false`. With `false`, the theme spawns without a marker.
- `Label` is the name that a player reads near the crosshair. It is one line of at most 64 bytes. A plain letter is one
  byte, and letters such as `é` or `ü` are two. Line breaks, tabs and invisible characters aren't allowed.
- `Colour` is `#` and six hexadecimal digits for red, green and blue.
- You can leave out each of the three. Its value is then taken from `Signal` in `Defaults`. If it isn't there either,
  the built-in value is used: `true`, `Salvage` or `#FFC341`.
- You can't set how far away a marker shows and how often. The admin sets that for all themes.
- A structure that an admin places alone has no marker.

**To see your marker:**

1. Turn signals on with `/sy settings Signals.Enabled true`. This works at once.
2. Make a GPS entry in the game where you stand, and copy it. Then go at least 3 km away from it.
3. Type `/sy theme Farm at` with a space behind it, paste the entry and send the command.
4. Stay within 8 km. The marker shows for 3 seconds, once every 15 seconds. When somebody gets within 2 km, the cluster
   counts as visited, and the marker is gone for good.

**A beacon in the prefab** still sends its signal after the visit. If players shouldn't find it, remove the block with a
[processing rule](Processing-rules.md), or save the prefab with the beacon switched off.

**With a mistake in `Signal`, the theme is still used.** You get a warning, and the value from `Defaults` or the
built-in value is used instead of the wrong one. An unknown attribute, or an element or text inside `Signal`, is
ignored. If a theme has two `Signal` elements, neither of them is used.
