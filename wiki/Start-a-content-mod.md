# Start a content mod

A content mod is a normal mod with a `Scrapyard` folder:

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

This makes a farm on every planet with an atmosphere: a silo with one to three sheds around it, 15 to 30 m away.

To see it in the game:

1. Replace the prefab names with yours. The name is the `SubtypeId` in the prefab file, not the file name.
2. Copy [the faction](#ship-a-faction-for-your-clusters) below into `Data/Factions.sbc`. Without it, the theme is
   disabled.
3. Load a world with Scrapyard and your mod, and look for mistakes with `/sy errors`.
4. Place the farm with `/sy theme Farm`. [Try your content](Try-your-content.md) has more about testing.

Some things to know:

- Changes count from the next load of the world.
- Don't put your Scrapyard files into `Data`. But keep the `Data` folder even if it is empty, or the game skips parts of
  your mod.
- The `Id` of your mod can only have letters without accents, digits, `_` and `-`. Don't change it later, because other
  mods and admins use it. If two mods in a world have the same one, only the first is used.
- A small mod can have everything in the manifest, below `Defaults`.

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

- Choose a tag that players won't use. If the faction in the world has a player as its founder, your themes are
  disabled.
- With a `StartingReputation` of -1500 the faction is hostile to all players. With 0 it is neutral, with 1500 friendly.
- Keep `IsDefault`, `Founder`, `Type` and `StaticReputation`. The game needs them to create the faction, also in
  existing worlds, and to keep its reputation.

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

- You can't change what is already there, such as its `Weight` or `Loot`.
- Ids without a `/`, defaults and profiles are those of your own mod.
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
mistakes. For this it needs the file `Scrapyard.xsd` from the Scrapyard mod. You find it in
`<Steam>\steamapps\workshop\content\244850\<number>\Scrapyard`, where `<number>` is the one in the address of
Scrapyard's Workshop page.

Copy it into your `Scrapyard` folder and name it in the first element of each file:

```xml
<ScrapyardManifest SchemaVersion="1" Id="MyMod"
    xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xsi:noNamespaceSchemaLocation="Scrapyard.xsd">
```

```xml
<ScrapyardContent xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance"
    xsi:noNamespaceSchemaLocation="Scrapyard.xsd">
```

Don't list it in a `File` element. The editor doesn't find every mistake, so also check `/sy errors`.

Don't put comments inside elements with text, such as `File`, `Atmosphere` and `Datapad`.
