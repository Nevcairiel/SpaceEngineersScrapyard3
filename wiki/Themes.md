# Themes

A [theme](Content-elements.md#theme) is a whole cluster, with an anchor in the middle and slots around it:

```xml
<Theme Id="Farm" Weight="2">                        <!-- twice as often as a theme with 1 -->
  <Anchor Ref="FarmAnchors" />                      <!-- always spawns -->
  <Slot Ref="Clutter" Required="true"><Scatter Distance="5-10" /></Slot>
  <Slot Ref="Clutter" Count="0-3" Spacing="4"><Scatter Distance="15-30" /></Slot>
</Theme>
```

Its `Owner` and `Loot` are mostly in `Defaults`. [Slots](Pools-and-slots.md#slots) explains the rest. The anchor faces a
random direction, and you can't choose it.

Because the anchor always spawns, its pool can't have a `NothingWeight`, its `Chance` can't be below 1 and its `Count`
can't start at 0.

An anchor can also be a [line](Pools-and-slots.md#line-a-row-of-grids), such as a train or a row of pylons:

```xml
<Theme Id="Railway">
  <Anchor Ref="Tracks" Count="10-20"><Line /></Anchor>
</Theme>
```

Other slots are then placed around the first grid of the line. Here, a `NothingWeight` is allowed and leaves holes.

## Where a theme may appear

With `Conditions` you choose the planets. They can be in `Defaults`, a theme, an anchor, a slot or an entry of a pool:

```xml
<Conditions>
  <Atmosphere>Required</Atmosphere>
  <Planets Allowed="EarthLike, Mars" />
</Conditions>
```

- `Atmosphere` is `Required`, `Forbidden` or `Any`. An atmosphere that nobody can breathe, as on Mars, also counts.
- `Planets` can have `Allowed` and `Blocked`. The planets of the game are `EarthLike`, `Mars`, `Alien`, `Pertam`,
  `Triton`, `Moon`, `Europa` and `Titan`. For a planet from a mod, use the `SubtypeId` of its
  `PlanetGeneratorDefinition`. **You get no warning for a mistyped name.**

`Conditions` in a theme replace all of those in `Defaults`. If you still need the atmosphere, write it again:

```xml
<Theme Id="Mars base">
  <Conditions>
    <Atmosphere>Required</Atmosphere>
    <Planets Allowed="Mars" />
  </Conditions>
  <Anchor Ref="My Silo" />
</Theme>
```

`<Conditions />` allows every planet. Conditions of a slot or an entry are added to those of the theme. On another
planet, the slot stays empty, even with `Required`, and the entry isn't picked.

## The marker of a theme

If the admin has turned [signals](Signals.md) on, clusters show a marker on the HUD until somebody visits them. You
choose how it looks:

```xml
<Signal Enabled="true" Label="Old yard" Colour="#C98B4A" />
```

- The values here can also be in `Defaults`. The built-in ones are `true`, `Salvage` and `#FFC341`.
- With `Enabled="false"` the theme has no marker.
- The label has at most 64 bytes. A plain letter is one byte, `é` and `ü` are two.

To see your marker, turn signals on with `/sy settings Signals.Enabled true`. Then place the theme 2 to 8 km away from
you, with a GPS entry: `/sy theme Farm at GPS:Field:-45123.5:14700.25:-2160.125:`. It shows for 5 seconds, once every 15
seconds.

A beacon in the prefab still sends after the visit. To prevent this, switch it off in the prefab or remove it with a
[processing rule](Processing-rules.md).
