# Start a content mod

You go through these steps, and [Measure a build](Measure-a-build.md) helps with the fourth:

1. Build something in the game and [make a prefab of it](#from-a-build-to-a-prefab).
2. Write a [structure](Structures.md) for each prefab, which says how it stands on the ground.
3. Place it with [`/sy structure`](Try-your-content.md#place-it) and correct it.
4. Write a [theme](Themes.md) with [slots](Pools-and-slots.md#slots), and measure where fixed things stand.
5. Add [loot](Loot-and-datapads.md) and a [marker](Themes.md#the-marker-of-a-theme).

## A first mod

A content mod is a normal mod with a `Scrapyard` folder. Make it in `%AppData%\SpaceEngineers\Mods`. The game then lists
it for worlds that you play alone:

```text
MyMod
├─ Data
│  ├─ Prefabs\…          your prefabs
│  ├─ Factions.sbc       the faction that owns the clusters
│  └─ ContainerTypes.sbc what can be in the containers
└─ Scrapyard
   ├─ Manifest.xml       Scrapyard starts here
   └─ Farm.xml           further files, named in the manifest
```

`Scrapyard/Manifest.xml` must have exactly this name. It lists your other files and has the values for your whole mod:

```xml
<?xml version="1.0" encoding="utf-8"?>
<ScrapyardManifest SchemaVersion="1" Id="MyMod">
  <File>Scrapyard/Farm.xml</File>

  <Defaults Owner="SCRAP">
    <Conditions><Atmosphere>Required</Atmosphere></Conditions>
  </Defaults>
</ScrapyardManifest>
```

`Scrapyard/Farm.xml` has the content:

```xml
<?xml version="1.0" encoding="utf-8"?>
<ScrapyardContent>
  <Structure Prefab="My Silo" MaxSlope="8" MaxHeightVariation="2" />

  <Pool Id="Sheds">
    <Entry Prefab="Shed Long" Weight="2" />
    <Entry Prefab="Shed Short" />
  </Pool>

  <Theme Id="Farm">
    <Anchor Ref="My Silo" />
    <Slot Ref="Sheds" Count="1-3"><Scatter Distance="15-30" /></Slot>
  </Theme>
</ScrapyardContent>
```

This farm can appear on every planet with an atmosphere: a silo with one to three sheds around it, 15 to 30 m away.

To see it in the game:

1. Replace the prefab names with [yours](#from-a-build-to-a-prefab).
2. Copy [the faction](#ship-a-faction-for-your-clusters) below into `Data/Factions.sbc`. Without it, the theme is
   disabled.
3. Load a world with Scrapyard and your mod, and look for mistakes with `/sy errors`.
4. Place the farm with `/sy theme Farm`. [Try your content](Try-your-content.md) has more about testing.

Some things to know:

- Changes count from the next load of the world.
- The order of your definitions doesn't matter. A `Ref` can name something that is further down or in another file.
- In a text or a value, write `&amp;` for `&` and `&lt;` for `<`.
- Don't put comments inside elements with text, such as `File`, `Atmosphere` and `Datapad`.
- Don't put your Scrapyard files into `Data`. But keep the `Data` folder even if it is empty, or the game skips parts of
  your mod.
- The `Id` of your mod can only have letters without accents, digits, `_` and `-`. Don't change it later, because other
  mods and admins use it. If two mods in a world have the same one, only the first is used.
- A small mod can have everything in the manifest, below `Defaults`.
- A dedicated server only accepts mods from the Workshop. When you publish yours, add Scrapyard as a required item, and
  every other mod that you use. Also [include the `.sbcB5` files](#include-the-sbcb5-files) of your prefabs.

## From a build to a prefab

The game can export a build as a prefab. Do this in a creative world that you play alone:

1. Give the grid the name that the prefab should have, such as `My Silo`. You can change it in the terminal under Info.
2. Aim at the grid and copy it, mostly with Ctrl + C. The keys decide what comes along:
   - Ctrl + C copies the grid with its wheels and everything on rotors, hinges and pistons, and also what is docked to a
     connector.
   - Ctrl + Alt + C also copies what is only held by landing gear or a magnetic plate.
   - Ctrl + Shift + C copies only the grid you aim at, without any subgrids. A vehicle then has no wheels.
3. Press F11 and choose "Export clipboard to file".
4. Move the file from `%AppData%\SpaceEngineers\Export` into the `Data\Prefabs` folder of your mod.

- Save buildings, fences and roads as stations. Save vehicles, wrecks and barrels as ships.
- Undock a parked vehicle before you copy the building, and make a prefab of its own from it.
- If you change the build later, export it again and replace the file in your mod. Then [delete the `.sbcB5` beside
  it](Try-your-content.md#when-a-changed-prefab-is-ignored).

### Include the `.sbcB5` files

When the game reads a prefab for the first time, it writes a `.sbcB5` file beside it. From then on it takes the build
from that file. An update of your mod doesn't remove it, so whoever already has your mod would keep the old prefab. If
your mod includes these files, Steam replaces them with the update.

Do this each time before you publish:

1. Delete all `.sbcB5` files in the `Data\Prefabs` folder of your mod.
2. Load a world that you play alone, with Scrapyard and the local copy of your mod. Scrapyard reads every prefab that a
   structure uses, and the game writes the files again.
3. Check that each of these prefabs has its `.sbcB5` file, and publish them with the mod.

## Ship a faction for your clusters

The clusters belong to the faction whose tag you write in `Owner`. Your mod has to bring this faction in
`Data/Factions.sbc`:

```xml
<?xml version="1.0"?>
<Definitions xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xmlns:xsd="http://www.w3.org/2001/XMLSchema">
  <Factions>
    <Faction Tag="SCRAP" Founder="Haircut">
      <Id>
        <TypeId>MyObjectBuilder_FactionDefinition</TypeId>
        <SubtypeId>ScrapyardWreckers</SubtypeId>
      </Id>
      <DisplayName>Scrapyard Wreckers</DisplayName>
      <IsDefault>true</IsDefault>
      <Type>None</Type>
      <DefaultRelation>Enemies</DefaultRelation>
      <AcceptHumans>false</AcceptHumans>
      <AutoAcceptMember>false</AutoAcceptMember>
      <StaticReputation>true</StaticReputation>
      <StartingReputation>-1500</StartingReputation>
    </Faction>
  </Factions>
</Definitions>
```

- Choose your own `Tag`, `SubtypeId` and `DisplayName`, so that your faction isn't mixed up with that of another mod.
  `Founder` can be any name. The same tag goes into `Owner`.
- Choose a tag that players won't use. If the faction in the world has a player as its founder, your themes are
  disabled.
- With a `StartingReputation` of -1500 the faction is hostile to all players. With 0 it is neutral, with 1500 friendly.
- Keep `IsDefault`, `Founder`, `Type` and `StaticReputation`. The game needs them to create the faction, also in
  existing worlds, and to keep its reputation.
- A mod that only [adds to another mod](#add-to-another-mod) needs no faction. The one of the theme owns everything.

## Ids and other mods

Everything you define has an id. A structure uses the name of its prefab if you give it no other. An id can't have `/`
or `,` in it. A structure and a pool can't have the same one, because `Ref` can name either.

To use something from another mod, write the id of that mod in front, such as `Ref="OtherMod/Sheds"` or
`Loot="OtherMod/BasicLoot"`.

You can use the same prefab twice with different settings. Then one of them needs an `Id` of its own:

```xml
<Structure Prefab="My Silo" />
<Structure Prefab="My Silo" Id="Sunken Silo" MaxSlope="4" />
```

| Error | What it means and what to do |
| --- | --- |
| `this mod uses content of mod 'X', which is not loaded` | What needs that mod isn't used. Only loot and datapads can be missing without other effects. Load the mod, or remove what needs it |
| `this mod uses content of mod 'X', whose content is not used (see its error)` | Correct the error of that mod first |

### Add to another mod

With `Mode="Extend"` you add entries to a pool of another mod, or slots to its theme:

```xml
<Pool Id="OtherMod/Sheds" Mode="Extend">
  <Entry Prefab="My Shed" />
</Pool>
```

```xml
<Theme Id="OtherMod/Farm" Mode="Extend">
  <Slot Ref="My Truck"><Scatter Distance="20-40" /></Slot>
</Theme>
```

- `/sy content` lists the ids of the other mod. What you have added is listed below your own mod, as `Extension` with
  the id and the word `applied`.
- You can't change what is already there, such as its `Weight` or `Loot`.
- In what you add, an id without a `/` is from your own mod, and your own profiles and `Defaults` are used. But the
  owner, the conditions and the loot of the theme stay those of the other mod. If you need your own, write `Loot` on the
  structure, or `Conditions` on the slot or entry.
- If the other mod isn't loaded, you only get a warning.
- An entry isn't used if it doesn't fit all uses of the pool, for example a static grid where the pool is
  [pinned](Pools-and-slots.md#pinned-at-a-fixed-spot).
- You can't add to loot rules, datapad sets or processing rules.

## Values that hold for many

`Defaults` in the manifest are for your whole mod. A profile is for everything that names it:

```xml
<StructureProfile Id="Building" MaxSlope="8" MaxHeightVariation="2" />

<Structure Prefab="Shed Long" Profile="Building" />
<Structure Prefab="Shed Short" Profile="Building" MaxSlope="12" />  <!-- 12 instead of 8 -->
```

A `SlotProfile` does the same for slots:

```xml
<SlotProfile Id="Nearby" Chance="0.5"><Scatter Distance="5-10" /></SlotProfile>

<Theme Id="Farm">
  <Anchor Ref="My Silo" />
  <Slot Ref="Sheds" Profile="Nearby" />
  <Slot Ref="Barrels" Profile="Nearby" Chance="1" />  <!-- always -->
</Theme>
```

A value on the item itself is used first, then the one from its profile, then `Defaults`.
[Loot](Loot-and-datapads.md#which-loot-a-grid-gets) is a little different.

- A value replaces the other one completely. If a structure has its own `Processing`, it doesn't get the sets from
  `Defaults`.
- `Loot=""` and `Processing=""` mean none.
- `Count="3-4"` gives 3 or 4. Write numbers with a point: `2.5`.

## Connect an editor

An editor such as Visual Studio Code with the extension "XML" by Red Hat can suggest names, explain them and mark
mistakes. For this, name the schema of Scrapyard in the first element of each file:

```xml
<ScrapyardManifest SchemaVersion="1" Id="MyMod"
    xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance"
    xsi:noNamespaceSchemaLocation="https://scrapyard3.1f0.de/v1/Scrapyard.xsd">
```

```xml
<ScrapyardContent xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance"
    xsi:noNamespaceSchemaLocation="https://scrapyard3.1f0.de/v1/Scrapyard.xsd">
```

- The extension downloads the schema once and keeps it. After an update of Scrapyard, close the editor, delete the
  folder `%UserProfile%\.lemminx` and open your files again.
- To work without the internet, copy the file `Scrapyard.xsd` into your `Scrapyard` folder and write `Scrapyard.xsd` in
  place of the address. You find it in `<Steam>\steamapps\workshop\content\244850\<number>\Scrapyard`, where `<number>`
  is the one in the address of Scrapyard's Workshop page. Don't list it in a `File` element.

The editor doesn't find every mistake, so also check `/sy errors`.
