# Start a content mod

Your mod is a normal mod of the game with one more folder:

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

`Scrapyard/Manifest.xml` must have exactly this name and place. It lists your other files. It also has the values that
are used in the whole mod (see [`ScrapyardManifest`](Content-elements.md#scrapyardmanifest)):

```xml
<?xml version="1.0" encoding="utf-8"?>
<ScrapyardManifest SchemaVersion="1" Id="MyMod">
  <File>Scrapyard/Farm.xml</File>

  <Defaults Owner="SCRAP">
    <Conditions><Atmosphere>Required</Atmosphere></Conditions>
  </Defaults>
</ScrapyardManifest>
```

`Scrapyard/Farm.xml` has the content. Its first element is [`ScrapyardContent`](Content-elements.md#scrapyardcontent):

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

This makes a farm on every planet with an atmosphere: a silo with one to three sheds around it, 15 to 30 m away. Replace
the prefab names with yours. The name of a prefab is the `SubtypeId` in the prefab file, not the name of the file.

If your mod is small, you don't need a second file. Write your structures, pools and themes into the manifest, below
`Defaults`.

To see your farm in the game:

1. Add the faction `SCRAP` to your mod. Copy the file under [Ship a faction](#ship-a-faction-for-your-clusters) to
   `Data/Factions.sbc`. Without the faction, the theme is disabled.
2. Load a world with Scrapyard and your mod. Look for mistakes with `/sy errors`.
3. Place the farm with `/sy theme Farm`. See [Try your content](Try-your-content.md).

Some rules to remember:

- **Keep the `Data` folder,** even if it is empty. Without it, the game logs `MOD_CRITICAL_ERROR` with the name of your
  mod and "MOD PARTIALLY SKIPPED".
- **Don't put your Scrapyard files into `Data`.** The game reads every `.sbc` file there as its own, and doesn't accept
  elements it doesn't know. Scrapyard can't read files under `Data/Scripts` at all.
- A path in [`File`](Content-elements.md#file) starts at the folder of your mod.
- **The `Id` in the first element** can only have letters without accents, digits, `_` and `-`. It can't have spaces.
  Write `SchemaVersion="1"` as shown. With a mistake in one of these two, nothing from your mod is used.
- **Changes count from the next load of the world.**
- **Don't write `<Settings>` into a manifest.** It is an error, because the settings of a world are up to its admin. You
  can only set values on your own themes and structures.

## Ship a faction for your clusters

The grids of a cluster belong to a faction. You write its tag in `Owner`. Scrapyard doesn't create this faction, so your
mod has to include it in `Data/Factions.sbc`:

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

- `IsDefault` tells the game to create the faction in every world with your mod, also in worlds that already exist.
- `Founder` is the name of a character. The game creates it as the founder of the faction, and the grids belong to it.
- `StaticReputation` with a `StartingReputation` of -1500 makes the faction hostile to every player for good. Write `0`
  for a neutral faction, or `1500` for a friendly one.
- Write `None` as the `Type`. If you leave out both `Type` and `StaticReputation`, the faction is neutral to new players
  until the world is saved and loaded again.
- `DefaultRelation` is only about other factions. It has no effect on players.
- Upper and lower case don't matter in the tag.
- **A theme is disabled if its faction is missing, has no founder or has a player as its founder.** You get an error
  when the world starts. Check the tag and `IsDefault`. If players of that world have a faction with your tag, one of
  you has to use another tag.

## Ids and other mods

**Everything you define has an id.** Your other content uses this id as its name. If you give a structure no `Id`, its
id is the name of its prefab, the `SubtypeId` in the prefab file. So most structures need no `Id`. An id can have spaces
inside, but not at the start or end. It can't have `/` or `,` in it.

- A structure and a pool in the same mod can't have the same id, because `Ref` can name either of them.
- Two structures can't have the same id either. If they do, neither of them is used. So if you need the same prefab
  twice with different settings, give one of them an `Id` of its own.
- **Don't change the `Id` in your manifest later.** Other mods use it to name your content, and admins see it. If two
  mods in a world have the same one, only the first is used. So choose a name that nobody else will use.

**An id without a `/` means something in your own mod.** To use something from another mod, write that mod's id and a
`/` in front: `Ref="OtherMod/Sheds"`, `Loot="OtherMod/BasicLoot"`, `Profile="OtherMod/Building"`. So two mods can both
have a pool called `Sheds` without a problem.

- An id in a profile or in `Defaults` belongs to the mod that wrote it, even if another mod uses that profile.
- To use a structure of another mod with other settings, define your own structure for the same prefab.

`/sy errors` can list this:

| Error or warning | What it means and what to do |
| --- | --- |
| **Error:** `this mod uses content of mod 'X', which is not loaded` | Whatever needs that mod isn't used. There is one exception: a structure or loot rule that only takes its loot or datapads from that mod is still used, but gets none. Load that mod, or remove what needs it. If you didn't mean another mod, look for a `/` in the name. You get this error once for each missing mod, even if many places need it |
| **Error:** `this mod uses content of mod 'X', whose content is not used (see its error)` | The mod is there, but because of an error nothing from it is used. Correct that error first |

**You can add to a pool or theme of another mod** with `Mode="Extend"`. For example, an add-on can bring one more shed
without a copy of the whole pool:

```xml
<Pool Id="OtherMod/Sheds" Mode="Extend">
  <Entry Prefab="My Shed" />
</Pool>
```

- You can only add entries to a pool, or slots to a theme. You can't change what is already there. If you write a
  setting of the pool or theme, such as `NothingWeight`, `Weight`, `Owner`, `Loot`, `Conditions`, `Signal` or an anchor,
  you get an error and your addition isn't used.
- What you add uses your own defaults and profiles, and an id without a `/` means your mod. The `Profile` of the other
  mod's pool isn't used for it.
- If the other mod isn't there, you only get a warning. You also get a warning if there are no entries or slots in your
  addition.
- With a mistake, only your own part isn't used. The pool or theme of the other mod stays as it was.
- An entry also isn't used if it would break a theme that uses the pool. This happens in two cases:
  - The pool is used for an anchor, and your entry leads to a pool with a `NothingWeight`.
  - The pool is used for a plain [pin](Pools-and-slots.md#pinned-at-a-fixed-spot), and your entry has a static grid.
- An entry that names a pool with many structures gets [a lot of weight](Pools-and-slots.md#pools) in the other pool. If
  you don't want that, give it a `Weight`.
- You can't add to loot rules, datapad sets and processing rules.

## Values that hold for many

If many structures or slots share a value, write it only once.

- **[`Defaults`](Content-elements.md#defaults) in the manifest** are used in your whole mod. You can set `Owner`,
  `Loot`, `Processing`, `Conditions`, `Signal`, `GroundOffset`, `MaxSlope`, `MaxHeightVariation`, and `Spacing` for
  slots.
- **A profile** is a set of values with a name. An item uses it with `Profile`. There are two kinds:
  - A [`StructureProfile`](Content-elements.md#structureprofile) is for structures. It can have `GroundOffset`,
    `MaxSlope`, `MaxHeightVariation`, `Processing`, `Loot` and `Pose` elements. A pool can also name one. It is then
    used for all entries that you write in this pool with `Prefab`.
  - A [`SlotProfile`](Content-elements.md#slotprofile) is for slots. It can have a placement and `Count`, `Chance`,
    `Spacing`, `Required` and `Poses`.

```xml
<StructureProfile Id="Building" MaxSlope="8" MaxHeightVariation="2" />
<SlotProfile Id="NearAnchor"><Scatter Distance="5-10" /></SlotProfile>
```

**Which value is used:** Scrapyard looks in these places and uses the first value it finds.

1. The item itself.
2. The profile of the item. A profile can't take values from another profile.
3. `Defaults`.
4. The built-in value.

More about values:

- **A list replaces the other list, it doesn't add to it.** If a structure has its own `Processing`, the sets from
  `Defaults` aren't used for it. So name every set you still need, with commas between them.
- `Loot=""` and `Processing=""` mean none. Don't leave any other value empty.
- For `Loot`, the theme is used before `Defaults`. See [which loot a grid
  gets](Loot-and-datapads.md#which-loot-a-grid-gets).
- **A range includes both of its numbers.** `Count="3-4"` gives 3 or 4. Write the smaller number first.
- Write numbers with a point and in full: `2.5` and not `2,5`, `0.0000001` and not `1E-7`.

## Connect an editor

An XML editor can help you write your files. It suggests names, explains them and marks mistakes. For this it needs the
file `Scrapyard.xsd`, which is in the `Scrapyard` folder of the Scrapyard mod. One such editor is Visual Studio Code
with the extension "XML" by Red Hat. Both are free. The page [Content elements](Content-elements.md) has the same
explanations.

1. Subscribe to Scrapyard and load a world with it. The file is then in
   `<Steam>\steamapps\workshop\content\244850\<number>\Scrapyard`. `<Steam>` is the Steam library with the game.
   `<number>` is at the end of the address of Scrapyard's Workshop page.
2. Copy the file into the `Scrapyard` folder of your mod.
3. Name it in the first element of each of your files. In the manifest, keep `SchemaVersion` and `Id` as they are:

```xml
<ScrapyardManifest SchemaVersion="1" Id="MyMod"
    xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xsi:noNamespaceSchemaLocation="Scrapyard.xsd">
```

```xml
<ScrapyardContent xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance"
    xsi:noNamespaceSchemaLocation="Scrapyard.xsd">
```

- Write `xsi` exactly like this. With another prefix, `/sy errors` lists the attribute as unknown.
- For a file in a subfolder, write the path to the schema, such as `../Scrapyard.xsd`.
- Don't list the schema in a `File` element.
- If your editor adds anything else that begins with `xmlns` or `xsi:`, such as `xsi:nil="true"` on an empty element,
  remove it.
- Don't put comments inside elements with text, such as `File`, `Atmosphere` and `Datapad`. With a comment inside, a
  datapad may not be used. With the other two, it can be the whole file.

You don't need any of this for your content to work.

**The editor doesn't find every mistake.** It doesn't know whether a prefab, another mod or an id exists, or what is in
a profile. You only see that when the world loads. It also doesn't know every limit: it accepts `Count="5-2"`,
`MaxSlope="200"` and `Chance="5"`, but `/sy errors` lists them. The opposite can also happen: the editor marks something
as a mistake, but the game only gives a warning.
